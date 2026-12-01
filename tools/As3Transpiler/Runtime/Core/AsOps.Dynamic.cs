using System.Collections.Concurrent;
using System.Reflection;

namespace As3Transpiler.Runtime;

// 動的な解決（設計 §4.4）。受け手の型が宣言から決まらないメンバーアクセス・添字・呼出しの入口。
public static partial class AsOps
{
    // ---- `x.name`（読取り）
    [As3PartialStub("Object.prototype の hasOwnProperty・propertyIsEnumerable・isPrototypeOf・toLocaleString（読取り・呼出し）")]
    [As3PartialStub("数値の constructor")]
    public static object? Get(object? receiver, string name)
    {
        object target = Receiver(receiver);
        if (target is AsClass classValue && AsMembers.Find(classValue.Type, name, isStatic: true) is { } staticMember)
            return AsMembers.Read(staticMember, null, name);
        if (IsPrimitive(target)) return GetOfPrimitive(target, name);
        var type = target.GetType();
        var member = AsMembers.Find(type, name);
        // XML・XMLList（IAsNamed）: 宣言の無い名前と、宣言のメソッドと同じ名前の読取りは E4X の [[Get]]（下の Named の注）。
        if (target is IAsNamed named && Named(member)) return Normalize(named.GetNamed(name));
        if (member is not null) return AsMembers.Read(member, target, name);
        // `constructor`: 実行時の型のクラスの値（型ごとに1つ）。
        if (name == "constructor") return AsClass.Of(type);
        bool dynamic = AsMembers.IsDynamic(type);
        if (dynamic && AsMembers.TryGetBagValue(target, name, out object? value)) return value;
        if (ObjectPrototype(name) is { } inherited) return inherited;
        return dynamic ? AsUndefined.Value : throw AsErrors.NotFound(name, AsMembers.TypeName(type));
    }

    // ---- `x.name = v`。戻りは代入式の値（右辺の値。数値の箱は double にそろえる）。
    public static object? Set(object? receiver, string name, object? value)
    {
        object target = Receiver(receiver);
        var type = target.GetType();
        if (target is AsClass classValue && AsMembers.Find(classValue.Type, name, isStatic: true) is { } staticMember)
            AsMembers.Write(staticMember, null, name, value);
        else if (IsPrimitive(target)) throw AsErrors.CannotCreate(name, AsMembers.TypeName(type));
        else if (target is IAsNamed named && Named(AsMembers.Find(type, name))) named.SetNamed(name, value);
        else if (AsMembers.Find(type, name) is { } member) AsMembers.Write(member, target, name, value);
        else if (AsMembers.IsDynamic(type)) AsMembers.Bag(target)[name] = Normalize(value);
        else throw AsErrors.CannotCreate(name, AsMembers.TypeName(type));
        return Normalize(value);
    }

    // 宣言のない名前を自分で受ける型（IAsNamed: XML・XMLList）の受け手で、読取り・書込みを IAsNamed へ回す名前か: 型の束縛が無い
    // 名前と、束縛がメソッドの名前。avmplus core/Toplevel.cpp の getproperty（:627-634）・setproperty_b（:743-751）は、束縛が
    // BKIND_METHOD で、受け手が XML・XMLList、名前が public の名前空間を含むとき、「dynamic props should hide declared methods」として
    // getMultinameProperty・setMultinameProperty（E4X の [[Get]]・[[Put]]）へ行く（`xml.length` は子の要素 length の XMLList。
    // メソッドクロージャではない）。束縛が slot・アクセサーの名前は、宣言が先（同 :640-645・:711-718・:762-778）。束縛の無い名前は
    // 同 :647-652・:785-789。呼出し（Call）は宣言のメソッドが先（core/instr.cpp callprop_b :28-29）。Runtime の名前は名前空間を
    // 持たず、どれも public の名前空間を含む名前として扱う（原作 SWF の AccessClass の名前の名前空間の集合は PackageNamespace("") を含む）。
    private static bool Named(AsMembers.Member? member) => member is null or { Methods: not null };

    // ---- `x.name(a, b)`。メソッドは引数を仮引数の型へ変換して呼ぶ。フィールド・追加の名前に入った関数値は、x を受け手にして呼ぶ。
    [As3PartialStub("環境の要る静的メンバーの動的な呼出し")]
    [As3PartialStub("組込みの値の、型が宣言していない引数つきの toString")]
    public static object? Call(object? receiver, string name, params object?[]? arguments)
    {
        arguments = Rest(arguments);
        object target = Receiver(receiver);
        if (target is AsClass classValue && AsMembers.Find(classValue.Type, name, isStatic: true) is { } staticMember)
            return staticMember.Methods is { } staticMethods
                ? InvokeStatic(staticMethods, name, arguments)
                : InvokeValue(AsMembers.Read(staticMember, null, name), target, arguments);
        if (IsPrimitive(target))
        {
            if (PrimitiveMethods(target, name) is { } hostMethods)
                // プロパティ（[As3Property]。`length`）の呼出しは、読んだ値の呼出し（関数でないので TypeError #1006）。
                return IsProperty(hostMethods) ? InvokeValue(GetOfPrimitive(target, name), target, arguments)
                    : AsMembers.Invoke(hostMethods, null, name, arguments, [Normalize(target)]);
            return ObjectPrototype(name) is { } inheritedByValue
                ? inheritedByValue.Invoke(Normalize(target), arguments)
                : throw AsErrors.NotFound(name, AsMembers.TypeName(target.GetType()));
        }
        var type = target.GetType();
        if (AsMembers.Find(type, name) is { } member)
            return member.Methods is { } methods ? AsMembers.Invoke(methods, target, name, arguments) : InvokeValue(AsMembers.Read(member, target, name), target, arguments);
        if (target is IAsNamed named) return Normalize(named.CallNamed(name, arguments));
        bool dynamic = AsMembers.IsDynamic(type);
        if (dynamic && AsMembers.TryGetBagValue(target, name, out object? value)) return InvokeValue(value, target, arguments);
        if (ObjectPrototype(name) is { } inherited) return inherited.Invoke(target, arguments);
        return dynamic ? InvokeValue(AsUndefined.Value, target, arguments) : throw AsErrors.NotFound(name, AsMembers.TypeName(type));
    }

    // ---- `f(a, b)`（関数値の呼出し。受け手なし）
    [As3PartialStub("クラスの値の呼出し（動的なキャスト。Call・CallIndex からも）")]
    [As3PartialStub("受け手のない Object.prototype の toString・valueOf")]
    public static object? Invoke(object? function, params object?[]? arguments) => InvokeValue(function, null, Rest(arguments));

    // ---- `x[k]`（ES3 11.2.1: x[k] は名前 ToString(k) のプロパティ。添字を自分で受ける型〔IAsIndexed: Array・Vector〕はキーをそのまま渡す）
    [As3PartialStub("String への添字")]
    public static object? GetIndex(object? receiver, object? key)
    {
        object target = Receiver(receiver);
        if (target is IAsIndexed indexed) return Normalize(indexed.GetIndex(key));
        if (target is string) throw new AsNotImplementedException("String への添字（Flash Player の結果が未確定）");
        return Get(target, ToString(key));
    }

    // ---- `x[k] = v`。戻りは代入式の値（右辺の値。数値の箱は double にそろえる）。
    public static object? SetIndex(object? receiver, object? key, object? value)
    {
        object target = Receiver(receiver);
        if (target is IAsIndexed indexed) indexed.SetIndex(key, value);
        else Set(target, ToString(key), value);
        return Normalize(value);
    }

    // ---- `x[k](a, b)`。x を受け手にして呼ぶ（ES3 11.2.3）。
    public static object? CallIndex(object? receiver, object? key, params object?[]? arguments)
    {
        arguments = Rest(arguments);
        object target = Receiver(receiver);
        if (target is IAsIndexed indexed) return InvokeValue(Normalize(indexed.GetIndex(key)), target, arguments);
        return Call(target, ToString(key), arguments);
    }

    // ---- `new C(a)`（C がクラスの値）。environment は生成物が自分の環境を渡す（plan §3 の契約 6）。
    // 生成物のクラスは `__as3_new_<クラス>(environment, 引数)`、Runtime の型は公開のコンストラクター（環境が要るなら最初の引数）。
    [As3PartialStub("組込みの値の型（Number・String ほか）と Object のクラスの値からの構築")]
    public static object? Construct(object? classValue, FlashEnvironment environment, params object?[]? arguments)
    {
        arguments = Rest(arguments);
        if (Receiver(classValue) is not AsClass target) throw new AsTypeError("Error #1007: Instantiation attempted on a non-constructor.", 1007);
        var type = target.Type;
        // 組込みの値の型（Number・int・uint・Boolean・String）と Object のクラスの値: `new Number(5)`・`new Object()` に当たる。
        // C# の型（double・string・object ほか）は構築の形を持たず、AS3 の結果（値の変換・空の Object）を確かめていない。原作に 0 件。
        if (type.Assembly == AsMembers.CoreLibrary) throw new AsNotImplementedException($"組込みの値の型のクラスの値からの構築: {target.Name}");
        var factory = type.GetMethod("__as3_new_" + type.Name, BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        if (factory is not null) return AsMembers.Invoke([factory], null, target.Name, arguments, [environment]);
        var constructors = type.GetConstructors();
        foreach (var constructor in constructors)
        {
            var parameters = AsMembers.ParametersOf(constructor);
            bool wantsEnvironment = parameters.Length > 0 && parameters[0].ParameterType == typeof(FlashEnvironment);
            int declared = parameters.Length - (wantsEnvironment ? 1 : 0);
            int required = parameters.Count(p => !p.HasDefaultValue) - (wantsEnvironment ? 1 : 0);
            if (arguments.Length < required || arguments.Length > declared) continue;
            var actual = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                int source = i - (wantsEnvironment ? 1 : 0);
                actual[i] = wantsEnvironment && i == 0 ? environment
                    : source < arguments.Length ? CoerceTo(parameters[i].ParameterType, arguments[source])
                    : parameters[i].DefaultValue;
            }
            return constructor.Invoke(BindingFlags.DoNotWrapExceptions, null, actual, null);
        }
        throw AsErrors.ArgumentCount(target.Name, constructors.Length == 0 ? 0 : AsMembers.ParametersOf(constructors[0]).Length, arguments.Length);
    }

    // `params` の入口の補助。C# は `f(null)` を「配列そのものが null」に束縛する。AS3 の呼出しに「引数の配列が null」という形は
    // ないので、Runtime の `params` の入口はすべて、配列が null のとき「null の引数 1 個」として受ける（翻訳上の適応。plan §3 の
    // 契約 12。生成器は null の引数にキャストを付けなくてよい）。要素型が数値・Boolean の Vector では、null を要素型へ変換した値
    // （0・false = default）になる。
    internal static T[] Rest<T>(T[]? arguments) => arguments ?? [default!];

    // null・undefined の受け手は TypeError（#1009・#1010）。
    private static object Receiver(object? receiver) => receiver switch
    {
        null => throw AsErrors.NullReceiver(),
        AsUndefined => throw AsErrors.UndefinedReceiver(),
        _ => receiver,
    };

    private static object? InvokeValue(object? function, object? thisArg, object?[] arguments) => function switch
    {
        AsFunction f => f.Invoke(thisArg, arguments),
        AsClass => throw new AsNotImplementedException("クラスの値の呼出し（動的なキャスト）"),
        _ => throw AsErrors.NotAFunction(),
    };

    private static object? InvokeStatic(MethodInfo[] methods, string name, object?[] arguments)
    {
        if (methods.Any(method => AsMembers.ParametersOf(method) is [{ } first, ..] && first.ParameterType == typeof(FlashEnvironment)))
            throw new AsNotImplementedException($"環境の要る静的メンバーの動的な呼出し: {name}");
        return AsMembers.Invoke(methods, null, name, arguments);
    }

    // ---- Object.prototype 由来のメンバー（型が宣言していない名前のうち、どのオブジェクトも持つもの）。
    // avmplus core/Object.as:90-99: `prototype.toString = prototype.toLocaleString = function():String { return _toString(this) }`、
    // `prototype.valueOf = function() { return this }`。_toString（core/ObjectClass.cpp:185-199）は "[object クラス名]"。
    // プロトタイプの関数は1つで、this は呼び方で決まる（メソッドクロージャではない）。組込みの値の受け手では、引数なしの toString は
    // その値の文字列、valueOf はその値（ES3 15.5.4.2・15.5.4.3・15.6.4.2・15.6.4.3・15.7.4.2・15.7.4.4）。
    private static readonly AsFunction ObjectToString = new((self, arguments) => self switch
    {
        // 受け手なしの呼出し（`var f = o.toString; f()`）: AS3 の this はグローバルオブジェクト。Runtime は持たない。
        null or AsUndefined => throw new AsNotImplementedException("受け手のない Object.prototype.toString"),
        // 基数つきの Number.prototype.toString(radix) は、静的クラス AsNumber の toString（Task 3）が受ける。
        _ when IsPrimitive(self) => arguments.Length == 0 ? ToString(self) : throw new AsNotImplementedException("組込みの値の、引数つきの toString"),
        _ => "[object " + AsClass.Of(self.GetType()).Name + "]",
    });

    private static readonly AsFunction ObjectValueOf = new((self, _) =>
        self is null or AsUndefined ? throw new AsNotImplementedException("受け手のない Object.prototype.valueOf") : self);

    private static AsFunction? ObjectPrototype(string name) => name switch
    {
        "toString" => ObjectToString,
        "valueOf" => ObjectValueOf,
        // toLocaleString は Object では toString と同じ関数だが、Array・Number・Date は別の定義を持つ（Runtime に置いていない）。
        // hasOwnProperty・propertyIsEnumerable・isPrototypeOf は、宣言したメンバーとプロトタイプの鎖の扱いを確かめていない。
        "toLocaleString" or "hasOwnProperty" or "propertyIsEnumerable" or "isPrototypeOf" =>
            throw new AsNotImplementedException($"Object.prototype.{name}"),
        _ => null,
    };

    // Vector の添字の判定（AsVector<T> の IAsIndexed の実装が使う。Godot での起動の設計 §4.4）。avmplus（GitHub adobe/avmplus の master）
    // core/VectorClass.cpp:44-96 getVectorIndex と、SWF 11 以降（原作は 13）の扱い core/VectorClass-impl.h:217-263（bugzilla456852b で
    // RangeError）。
    //  - 数値のキーはすべて添字（範囲外・整数でない値は Vector が RangeError #1125 にする）。
    //  - 文字列は、添字の形（core/StringObject.cpp:1388-1434 parseIndex: 1〜10 桁の数字で、2 桁以上なら先頭が 0 でなく、2^32 − 1 未満）なら
    //    その添字。先頭が数字か '-' で、数値に読める（toNumber: StringObject.cpp:2130-2133 → convertStringToNumber。NaN でない）文字列は、
    //    int32 の整数で 0 以上ならその添字（"-0" は 0）、ほか（負・小数・int32 の外）は範囲外（RangeError #1125。throwRangeError_a は
    //    キーの文字列を書く。VectorClass-impl.h:778-781）。
    //  - ほかは名前。
    internal enum VectorKey { Name, Index, OutOfRange }

    internal static VectorKey VectorIndex(object? key, out double index)
    {
        if (TryNumber(key, out index)) return VectorKey.Index;
        if (key is not string text || text.Length == 0) return VectorKey.Name;
        if (ParseIndex(text, out uint parsed))
        {
            index = parsed;
            return VectorKey.Index;
        }
        if (text[0] is (>= '0' and <= '9') or '-')
        {
            double number = StringToNumber(text);
            if (!double.IsNaN(number))
            {
                bool int32 = number == Math.Truncate(number) && number >= int.MinValue && number <= int.MaxValue;
                index = int32 ? (int)number : number;
                return int32 && index >= 0 ? VectorKey.Index : VectorKey.OutOfRange;
            }
        }
        return VectorKey.Name;
    }

    // avmplus core/StringObject.cpp:1388-1434 String::parseIndex。
    private static bool ParseIndex(string text, out uint index)
    {
        index = 0;
        if (text.Length is 0 or > 10) return false;
        long value = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is < '0' or > '9' || i == 1 && value == 0) return false;
            value = value * 10 + text[i] - '0';
        }
        if (value >= 0xFFFFFFFF) return false;
        index = (uint)value;
        return true;
    }

    // ---- 組込みの値（String・Number・int・uint・Boolean）の受け手。メンバーは静的クラスの `名前(受け手, 引数…)`（plan §3 の契約 4）。
    private static readonly Type? StringHost = AsMembers.RuntimeAssembly.GetType("As3Transpiler.Runtime.AsString");
    private static readonly Type? BooleanHost = AsMembers.RuntimeAssembly.GetType("As3Transpiler.Runtime.AsBoolean");
    private static readonly Type? NumberHost = AsMembers.RuntimeAssembly.GetType("As3Transpiler.Runtime.AsNumber");
    private static readonly ConcurrentDictionary<(Type Host, string Name), MethodInfo[]?> PrimitiveMethodCache = new();

    // 最初の引数が受け手の型の静的メソッド（静的クラスと名前ごとに覚える）。
    private static MethodInfo[]? PrimitiveMethods(object value, string name)
    {
        var host = value switch { string => StringHost, bool => BooleanHost, _ => NumberHost };
        if (host is null) return null;
        return PrimitiveMethodCache.GetOrAdd((host, name), static key =>
        {
            if (AsMembers.Find(key.Host, key.Name, isStatic: true) is not { Methods: { } methods }) return null;
            var receiverType = key.Host == StringHost ? typeof(string) : key.Host == BooleanHost ? typeof(bool) : typeof(double);
            var matching = methods.Where(m => AsMembers.ParametersOf(m) is [{ } first, ..] && first.ParameterType.IsAssignableFrom(receiverType)).ToArray();
            return matching.Length == 0 ? null : matching;
        });
    }

    // 読取り。プロパティの印（[As3Property]）の付いた静的メソッドは呼んで値を返す（`length`）。ほかは、受け手に束縛した関数値を返す
    // （`toString` ほか。引数が受け手だけでも、印がなければメソッド）。
    private static object? GetOfPrimitive(object value, string name)
    {
        if (PrimitiveMethods(value, name) is not { } methods)
        {
            // 数値の `constructor`（int・uint・Number のどれになるか）は、箱の中の数値の型を持たないので決められない。
            if (name == "constructor")
                return value is string ? AsClass.Of<string>() : value is bool ? AsClass.Of<bool>() : throw new AsNotImplementedException("数値の constructor");
            return ObjectPrototype(name) ?? throw AsErrors.NotFound(name, AsMembers.TypeName(value.GetType()));
        }
        object receiver = Normalize(value)!;
        return IsProperty(methods) ? AsMembers.Invoke(methods, null, name, [], [receiver]) : AsFunction.Bound(null, methods, name, [receiver]);
    }

    private static bool IsProperty(MethodInfo[] methods) => methods is [{ } only] && only.IsDefined(typeof(As3PropertyAttribute), false);
}
