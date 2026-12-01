using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace As3Transpiler.Runtime;

// 反射による動的な解決（設計 §4.4）。受け手の実行時の型のメンバーを AS3 の名前（= C# の名前）で引き、型と名前ごとに結果を覚える。
//
// AS3 から見えるメンバー:
//  - Runtime の型は、公開のメンバーだけ（C# の名前 = AS3 の名前。plan §3 の契約 2）。
//  - Runtime の外の型（生成物）は、private も含める。AS3 の private はクラスの中の動的なアクセスから見える。継承の鎖の中で
//    private の名前が重なるクラスは原作に 0（集計 §6.1）なので、アクセスする側のクラスで引き分ける経路は作らない（設計 §4.4）。
//  - 見えないもの: `__as3_` で始まる名前（生成物と Runtime の内部）、[As3Hidden] の付いたメンバー（C# 側の補助）、インデクサー、
//    .NET の基底（object・Exception）のメンバーとその override（ToString・Equals・GetHashCode ほか）。
internal static class AsMembers
{
    internal sealed class Member
    {
        public FieldInfo? Field;
        // プロパティ。Getter・Setter は AS3 から見えるものだけ（見えない側は null）。派生が片方だけを宣言したときは、基底の分を補う。
        public PropertyInfo? Property;
        public MethodInfo? Getter;
        public MethodInfo? Setter;
        // メソッド。派生が多重定義の一部だけを宣言したときは、基底の分（override されていないもの）を補う。
        public MethodInfo[]? Methods;
    }

    private static readonly ConcurrentDictionary<(Type Type, string Name, bool Static), Member?> Cache = new();
    private static readonly ConcurrentDictionary<MethodBase, ParameterInfo[]> ParameterCache = new();
    internal static readonly Assembly RuntimeAssembly = typeof(AsMembers).Assembly;
    internal static readonly Assembly CoreLibrary = typeof(object).Assembly;

    public static Member? Find(Type type, string name, bool isStatic = false) =>
        Cache.GetOrAdd((type, name, isStatic), static key => Resolve(key.Type, key.Name, key.Static));

    // 仮引数の表（MethodBase.GetParameters は呼ぶたびに配列を写すので、メソッドごとに覚える）。
    public static ParameterInfo[] ParametersOf(MethodBase method) => ParameterCache.GetOrAdd(method, static m => m.GetParameters());

    private static Member? Resolve(Type type, string name, bool isStatic)
    {
        if (name.StartsWith("__as3_", StringComparison.Ordinal)) return null;
        var flags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | (isStatic ? BindingFlags.Static : BindingFlags.Instance);
        Member? property = null;
        List<MethodInfo>? methods = null;
        // 派生から基底へ。最初に名前を宣言している型で種類（フィールド・プロパティ・メソッド）が決まり、その先の基底は、同じ種類の
        // 足りない分（アクセサーの片方・多重定義の残り）だけを補う。
        for (Type? current = type; current is not null && current.Assembly != CoreLibrary; current = current.BaseType)
        {
            bool runtime = current.Assembly == RuntimeAssembly;
            bool Visible(MethodBase? method) => method is not null && (method.IsPublic || !runtime) && !Hidden(method)
                && !(method is MethodInfo info && info.GetBaseDefinition().DeclaringType!.Assembly == CoreLibrary);
            if (property is null && methods is null)
            {
                var field = current.GetField(name, flags);
                if (field is not null && (field.IsPublic || !runtime) && !Hidden(field)) return new Member { Field = field };
            }
            if (methods is null)
            {
                // インデクサー（C# の名前 Item ほか）は除く。同じ名前のインデクサーが複数ある型（AsVector<T>）でも選べる。
                foreach (var declared in current.GetMember(name, MemberTypes.Property, flags).Cast<PropertyInfo>())
                {
                    if (declared.GetIndexParameters().Length != 0 || Hidden(declared)) continue;
                    var getter = Visible(declared.GetMethod) ? declared.GetMethod : null;
                    var setter = Visible(declared.SetMethod) ? declared.SetMethod : null;
                    if (getter is null && setter is null) continue;
                    property ??= new Member { Property = declared };
                    property.Getter ??= getter;
                    property.Setter ??= setter;
                }
                if (property is { Getter: not null, Setter: not null }) return property;
            }
            if (property is null)
            {
                foreach (var declared in current.GetMember(name, MemberTypes.Method, flags).Cast<MethodInfo>())
                {
                    if (!Visible(declared) || declared.IsSpecialName) continue;
                    methods ??= new List<MethodInfo>();
                    // 派生が override した基底のメソッドは足さない。
                    if (!methods.Exists(known => known.GetBaseDefinition() == declared.GetBaseDefinition())) methods.Add(declared);
                }
            }
            if (isStatic) break; // 静的メンバーは、その型が宣言したものだけ（AS3 の静的メンバーは継承されない）
        }
        return property ?? (methods is null ? null : new Member { Methods = methods.ToArray() });
    }

    private static bool Hidden(MemberInfo member) => member.IsDefined(typeof(As3HiddenAttribute), false);

    public static object? Read(Member member, object? target, string name)
    {
        if (member.Field is { } field) return AsOps.Normalize(field.GetValue(target));
        if (member.Property is { } property)
        {
            if (member.Getter is null) throw AsErrors.WriteOnly(name, TypeName(property.DeclaringType!));
            return AsOps.Normalize(member.Getter.Invoke(target, BindingFlags.DoNotWrapExceptions, null, null, null));
        }
        // メソッドを値として読むと、受け手に束縛した関数値（AS3 のメソッドクロージャ）。
        return AsFunction.Bound(target, member.Methods!, name);
    }

    public static void Write(Member member, object? target, string name, object? value)
    {
        if (member.Field is { } field)
        {
            if (field.IsInitOnly || field.IsLiteral) throw AsErrors.ReadOnly(name, TypeName(field.DeclaringType!));
            field.SetValue(target, AsOps.CoerceTo(field.FieldType, value));
            return;
        }
        if (member is { Property: { } property, Setter: { } setter })
        {
            setter.Invoke(target, BindingFlags.DoNotWrapExceptions, null, [AsOps.CoerceTo(property.PropertyType, value)], null);
            return;
        }
        // 読取り専用のプロパティとメソッドへの書込み（AS3 の ReferenceError #1074）。
        throw AsErrors.ReadOnly(name, TypeName((member.Property?.DeclaringType ?? member.Methods![0].DeclaringType)!));
    }

    // メソッドを呼ぶ。引数を仮引数の型へ変換し、省略できる引数は既定値を補い、`params` は残りを詰める。
    // 引数の数が合わなければ ArgumentError #1063。leading は AS3 の引数の前に置く値（組込みの値の受け手）。
    public static object? Invoke(MethodInfo[] candidates, object? target, string name, object?[] arguments, object?[]? leading = null)
    {
        int skip = leading?.Length ?? 0;
        MethodInfo? chosen = null;
        foreach (var candidate in candidates)
        {
            if (!Accepts(ParametersOf(candidate), skip, arguments.Length)) continue;
            if (chosen is not null) throw new InvalidOperationException($"Runtime の定義の誤り: 動的な呼出しで多重定義を選べません: {TypeName(candidate.DeclaringType!)}.{name}");
            chosen = candidate;
        }
        if (chosen is null)
        {
            var first = ParametersOf(candidates[0]);
            throw AsErrors.ArgumentCount(TypeName(candidates[0].DeclaringType!) + "/" + name + "()", first.Length - skip, arguments.Length);
        }
        var formal = ParametersOf(chosen);
        var actual = new object?[formal.Length];
        for (int i = 0; i < formal.Length; i++)
        {
            int source = i - skip;
            if (i < skip) actual[i] = leading![i];
            else if (IsRest(formal[i]))
            {
                var elementType = formal[i].ParameterType.GetElementType()!;
                var rest = Array.CreateInstance(elementType, Math.Max(0, arguments.Length - source));
                for (int j = 0; j < rest.Length; j++) rest.SetValue(AsOps.CoerceTo(elementType, arguments[source + j]), j);
                actual[i] = rest;
            }
            else if (source < arguments.Length) actual[i] = AsOps.CoerceTo(formal[i].ParameterType, arguments[source]);
            else actual[i] = formal[i].DefaultValue;
        }
        object? result = chosen.Invoke(target, BindingFlags.DoNotWrapExceptions, null, actual, null);
        return chosen.ReturnType == typeof(void) ? AsUndefined.Value : AsOps.Normalize(result);
    }

    private static bool Accepts(ParameterInfo[] parameters, int skip, int argumentCount)
    {
        if (parameters.Length < skip) return false;
        int required = 0, maximum = parameters.Length - skip;
        bool rest = parameters.Length > skip && IsRest(parameters[^1]);
        for (int i = skip; i < parameters.Length; i++)
            if (!parameters[i].HasDefaultValue && !(rest && i == parameters.Length - 1)) required++;
        return argumentCount >= required && (rest || argumentCount <= maximum);
    }

    private static bool IsRest(ParameterInfo parameter) => parameter.IsDefined(typeof(ParamArrayAttribute), false);

    public static string TypeName(Type type) => AsClass.Of(type).Name;

    // ---- dynamic な実体の追加の名前の表（設計 §4.4「見つからない名前」）
    private static readonly ConcurrentDictionary<Type, bool> DynamicTypes = new();
    private static readonly ConditionalWeakTable<object, Dictionary<string, object?>> Bags = new();

    // その型自身の印だけを見る（dynamic は継承されない）。
    public static bool IsDynamic(Type type) => DynamicTypes.GetOrAdd(type, static t => t.IsDefined(typeof(As3DynamicAttribute), inherit: false));
    public static Dictionary<string, object?> Bag(object instance) => Bags.GetOrCreateValue(instance);
    public static bool TryGetBagValue(object instance, string name, out object? value)
    {
        value = null;
        return Bags.TryGetValue(instance, out var bag) && bag.TryGetValue(name, out value);
    }
}
