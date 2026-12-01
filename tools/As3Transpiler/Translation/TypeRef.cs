using As3Transpiler.Runtime;

namespace As3Transpiler.Translation;

// 式・宣言の静的な型（設計 §4.2 の型の写し）。Any は `*`・型注釈なし（動的な値）、Object は AS3 の Object 型（C# の object。undefined を
// 持たない）、Null は null リテラル、Input は入力のクラス、Runtime は Runtime の型（Flash の型・Error ほか）。
internal enum Kind { Void, Int, UInt, Number, Boolean, String, Any, Object, Null, Array, Vector, Function, Class, Input, Runtime }

internal sealed record TypeRef(Kind Kind, TypeRef? Element = null, ClassDecl? Class = null, Type? Clr = null)
{
    public static readonly TypeRef Void = new(Kind.Void);
    public static readonly TypeRef Int = new(Kind.Int);
    public static readonly TypeRef UInt = new(Kind.UInt);
    public static readonly TypeRef Number = new(Kind.Number);
    public static readonly TypeRef Boolean = new(Kind.Boolean);
    public static readonly TypeRef String = new(Kind.String);
    public static readonly TypeRef Any = new(Kind.Any);
    public static readonly TypeRef Object = new(Kind.Object);
    public static readonly TypeRef Null = new(Kind.Null);
    public static readonly TypeRef Array = new(Kind.Array, Clr: typeof(AsArray));
    public static readonly TypeRef Function = new(Kind.Function, Clr: typeof(AsFunction));
    public static readonly TypeRef ClassValue = new(Kind.Class, Clr: typeof(AsClass));

    public static TypeRef Vector(TypeRef element) => new(Kind.Vector, element, Clr: typeof(AsVector<>));
    public static TypeRef Of(ClassDecl declaration) => new(Kind.Input, Class: declaration);
    public static TypeRef Runtime(Type clr) => new(Kind.Runtime, Clr: clr);

    // Runtime の公開メンバーの C# の型を写す。element は AsVector<T> の T（型引数のまま読むメンバーの型を、受け手の要素型へ置き換える）。
    public static TypeRef FromClr(Type type, TypeRef? element = null)
    {
        if (type == typeof(void)) return Void;
        if (type == typeof(int)) return Int;
        if (type == typeof(uint)) return UInt;
        if (type == typeof(double)) return Number;
        if (type == typeof(bool)) return Boolean;
        if (type == typeof(string)) return String;
        if (type == typeof(object)) return Any;
        if (type.IsGenericParameter && element != null) return element;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(AsVector<>)) return Vector(FromClr(type.GetGenericArguments()[0], element));
        if (type == typeof(AsArray)) return Array;
        if (type == typeof(AsFunction)) return Function;
        if (type == typeof(AsClass)) return ClassValue;
        return Runtime(type);
    }

    // 数値の型（`+` と大小・算術で、両辺の型が決まる側）。
    public bool IsNumeric => Kind is Kind.Int or Kind.UInt or Kind.Number;
    // 変換に副作用のない型（ToNumber・ToString がオブジェクトの valueOf・toString を呼ばない）。
    public bool IsPrimitive => Kind is Kind.Int or Kind.UInt or Kind.Number or Kind.Boolean or Kind.String;
    // 宣言から受け手のメンバーを決められない型（設計 §4.4 の動的なアクセスになる）。
    public bool IsDynamic => Kind is Kind.Any or Kind.Object or Kind.Null;
    // null・undefined を null として持つ参照の型（String は別に扱う）。
    public bool IsClassLike => Kind is Kind.Array or Kind.Vector or Kind.Function or Kind.Class or Kind.Input or Kind.Runtime;

    public string CSharp => Kind switch
    {
        Kind.Void => "void",
        Kind.Int => "int",
        Kind.UInt => "uint",
        Kind.Number => "double",
        Kind.Boolean => "bool",
        Kind.String => "string",
        Kind.Any or Kind.Object or Kind.Null => "object",
        Kind.Array => Names.Runtime + ".AsArray",
        Kind.Vector => $"{Names.Runtime}.AsVector<{Element!.CSharp}>",
        Kind.Function => Names.Runtime + ".AsFunction",
        Kind.Class => Names.Runtime + ".AsClass",
        Kind.Input => Names.Generated(Class!.Name),
        _ => Names.Clr(Clr!),
    };

    // AS3 の宣言の既定値（設計 §4.2）。Number は NaN、`*` は undefined、ほかの参照は null。
    public string Default => Kind switch
    {
        Kind.Int => "0",
        Kind.UInt => "0u",
        Kind.Number => "double.NaN",
        Kind.Boolean => "false",
        Kind.Any => Names.Undefined,
        _ => "null",
    };

    // 診断の詳細・文言に出す AS3 の型の名前。
    public override string ToString() => Kind switch
    {
        Kind.Any => "*",
        Kind.Int => "int",
        Kind.UInt => "uint",
        Kind.Void => "void",
        Kind.Null => "null",
        Kind.Vector => $"Vector.<{Element}>",
        Kind.Input => Class!.Name,
        Kind.Runtime => RuntimeApi.As3Name(Clr!),
        Kind.Class => "Class",
        _ => Kind.ToString(),
    };
}

// 生成物の中の名前。Runtime の型は別名 __as3_R（`using __as3_R = global::As3Transpiler.Runtime;`）で、入力のクラスは修飾名で書く。
internal static class Names
{
    public const string Runtime = "__as3_R";
    public const string Ops = Runtime + ".AsOps";
    public const string Undefined = Ops + ".Undefined";
    public const string Environment = "__as3_environment";

    public static string Generated(string className) => "global::As3Transpiler.Generated.@" + className;

    // Runtime の名前空間の型は別名、ほか（テストが渡す API のアセンブリの型）は完全な名前。
    public static string Clr(Type type) =>
        type.Namespace == "As3Transpiler.Runtime" && !type.IsNested && !type.IsGenericType ? $"{Runtime}.@{type.Name}"
            : "global::" + type.FullName!.Replace('+', '.');
}
