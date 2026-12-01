using System.Reflection;
using As3Transpiler.Runtime;

namespace As3Transpiler.Translation;

// 外部 API の表（設計 §4.1: Runtime そのもの）。Runtime のアセンブリの公開の型とメンバーを反射で読む（plan §3 の契約）。
//  - Flash・組込みの型: [As3Package] の付いた公開の型。AS3 の名前は「パッケージ.単純名」（単純名は印の Name、無ければ C# の名前）。
//  - メンバー: 公開のインスタンス・静的メンバー。C# の名前 = AS3 の名前。
//  - String・Number・Boolean の受け手のメンバーは静的クラス AsString・AsNumber・AsBoolean、最上位の関数は静的クラス AsGlobal（C# の単純名で引く）。
//  - [As3Hidden] の付いたメンバーと `__as3_` で始まる名前は、AS3 のメンバーとして扱わない。
// アセンブリは渡した順に引き、同じ名前は先のものを使う（テストが、Runtime にまだ無い Flash の型の代わりを先に渡せる）。
internal sealed class RuntimeApi
{
    private readonly Dictionary<string, Type> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Type> _hosts = new(StringComparer.Ordinal);

    public RuntimeApi(IReadOnlyList<Assembly> assemblies)
    {
        foreach (var assembly in assemblies)
            foreach (var type in assembly.GetExportedTypes().Where(t => !t.IsNested).OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                if (type.GetCustomAttribute<As3PackageAttribute>(false) is { } package)
                    _types.TryAdd(Qualified(package.Package, package.Name ?? type.Name), type);
                else if (type.IsAbstract && type.IsSealed) _hosts.TryAdd(type.Name, type);
            }
    }

    public static string Qualified(string package, string name) => package.Length == 0 ? name : package + "." + name;

    // AS3 の修飾名（最上位は単純名）の型。
    public Type? Find(string qualified) => _types.GetValueOrDefault(qualified);

    // 静的クラス（AsString・AsNumber・AsBoolean・AsGlobal）。
    public Type? Host(string name) => _hosts.GetValueOrDefault(name);

    // AS3 の単純名（診断の詳細に使う）。
    public static string As3Name(Type type)
    {
        if (type == typeof(string)) return "String";
        if (type == typeof(double)) return "Number";
        if (type == typeof(bool)) return "Boolean";
        return type.GetCustomAttribute<As3PackageAttribute>(false)?.Name ?? (type.IsGenericType ? type.Name[..type.Name.IndexOf('`')] : type.Name);
    }

    // AS3 で dynamic な型か。その型自身の印だけを見る（dynamic は継承されない。設計 §4.4）。
    public static bool IsDynamic(Type type) => type.IsDefined(typeof(As3DynamicAttribute), inherit: false);

    public static bool IsEnvironment(Type type) => type == typeof(FlashEnvironment);

    // 公開のインスタンスメンバー（継承したものを含む。派生の宣言を先に見る）。`__as3_` で始まる名前は AS3 から見えない。
    public static MemberInfo[] Instance(Type type, string name) => Members(type, name, BindingFlags.Instance, inherited: true);

    // 公開の静的メンバー（その型が宣言したものだけ。AS3 の静的メンバーは継承されない）。
    public static MemberInfo[] Static(Type type, string name) => Members(type, name, BindingFlags.Static, inherited: false);

    private static MemberInfo[] Members(Type type, string name, BindingFlags scope, bool inherited)
    {
        if (name.StartsWith("__as3_", StringComparison.Ordinal)) return Array.Empty<MemberInfo>();
        for (Type? current = type; current != null && current != typeof(object) && current != typeof(Exception); current = inherited ? current.BaseType : null)
        {
            var found = current.GetMember(name, MemberTypes.Field | MemberTypes.Property | MemberTypes.Method, BindingFlags.Public | BindingFlags.DeclaredOnly | scope)
                .Where(m => m is not MethodInfo { IsSpecialName: true } && !(m is PropertyInfo indexed && indexed.GetIndexParameters().Length > 0) && !IsHidden(m)).ToArray();
            if (found.Length > 0) return found;
        }
        return Array.Empty<MemberInfo>();
    }

    // AS3 から見せない補助メンバーの印 [As3Hidden]（plan §3 の契約 10）。
    private static bool IsHidden(MemberInfo member) => member.IsDefined(typeof(As3HiddenAttribute), false);

    // 組込みの値の受け手の静的クラスのメソッドのうち、AS3 のプロパティに当たるものの印 [As3Property]（plan §3 の契約 4）。
    public static bool IsProperty(MemberInfo member) => member.IsDefined(typeof(As3PropertyAttribute), false);

    // 公開のコンストラクター（`new T(引数)`）。
    public static MethodBase[] Constructors(Type type) => type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Where(c => !IsHidden(c)).ToArray<MethodBase>();

    // 構築の分離の初期化の本体 `__as3_construct_<AS3 の単純名>`（plan §3 の契約 7。公開でなくてよい）。
    public static MethodBase[] ConstructHooks(Type type) =>
        type.GetMember("__as3_construct_" + As3Name(type), MemberTypes.Method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Cast<MethodBase>().Where(m => !m.IsPrivate).ToArray();

    // 割当て専用のコンストラクター `T(FlashEnvironment)`（派生から呼べるもの）。
    public static bool HasAllocator(Type type) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Any(c => !c.IsPrivate && !c.IsAssembly && c.GetParameters() is [{ } only] && IsEnvironment(only.ParameterType));

    // プレイヤー単位の状態を持つ静的メンバー（Mouse.cursor・IME.enabled ほか）の持ち主: FlashEnvironment の、型と同じ名前の公開プロパティ。
    // 生成物は `this.__as3_environment.型名.メンバー` で読み書きする（plan §3 の契約 6 の読み替え）。
    public static PropertyInfo? EnvironmentOwner(Type type) =>
        typeof(FlashEnvironment).GetProperty(As3Name(type), BindingFlags.Public | BindingFlags.Instance) is { GetMethod.IsPublic: true } property ? property : null;

    // 公開の読取り `__as3_environment`（plan §3 の契約 6）。
    public static bool HasEnvironment(Type type) =>
        type.GetProperty(Names.Environment, BindingFlags.Public | BindingFlags.Instance)?.GetMethod?.IsPublic == true
        || type.GetField(Names.Environment, BindingFlags.Public | BindingFlags.Instance) != null;

    // 呼出し・構築の対象。Leading は AS3 の引数の前に置く C# の引数の数（環境・組込みの値の受け手）。
    public sealed record Callable(MethodBase Method, ParameterInfo[] Parameters, bool Environment, bool Expanded)
    {
        public Type ReturnType => Method is MethodInfo method ? method.ReturnType : typeof(void);
    }

    // AS3 の引数の数で候補を選ぶ。receiver は、組込みの値の受け手を最初の引数に取る静的メソッド（AsString ほか）のとき真。
    // 戻りは、合う候補が1つならその候補、無ければ null、複数なら ambiguous が真（`params` を広げない形を先に選ぶ）。
    public static Callable? Select(IEnumerable<MethodBase> candidates, int count, bool receiver, out bool ambiguous)
    {
        var matches = new List<Callable>();
        foreach (var candidate in candidates)
        {
            var parameters = candidate.GetParameters();
            bool environment = parameters.Length > 0 && IsEnvironment(parameters[0].ParameterType);
            int leading = (environment ? 1 : 0) + (receiver ? 1 : 0);
            if (parameters.Length < leading) continue;
            var formal = parameters[leading..];
            bool rest = formal.Length > 0 && formal[^1].IsDefined(typeof(ParamArrayAttribute), false);
            int fixedCount = formal.Length - (rest ? 1 : 0);
            int required = formal.Take(fixedCount).Count(p => !p.HasDefaultValue);
            if (count < required || !rest && count > fixedCount) continue;
            matches.Add(new Callable(candidate, formal, environment, rest));
        }
        ambiguous = false;
        if (matches.Count > 1 && matches.Count(m => !m.Expanded) == 1) return matches.Single(m => !m.Expanded);
        if (matches.Count > 1) ambiguous = true;
        return matches.Count == 1 ? matches[0] : null;
    }
}
