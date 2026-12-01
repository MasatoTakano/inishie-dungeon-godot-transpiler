using System.Collections.Concurrent;
using System.Reflection;

namespace As3Transpiler.Runtime;

// AS3 のクラスの値（Class 型の値・`x.constructor`・値として使うクラス名）。型ごとに1つだけ作るので、参照の一致で比べられる
// （`myparent.constructor == PlayScreen`。設計 §4.4）。
[As3Package("", Name = "Class")]
public sealed class AsClass
{
    private static readonly ConcurrentDictionary<Type, AsClass> Classes = new();

    private AsClass(Type type)
    {
        Type = type;
        Name = NameOf(type);
    }

    // Type・Name・Of は C# 側の補助で、AS3 の Class のメンバーではない。
    [As3Hidden]
    public Type Type { get; }

    // AS3 の単純名。
    [As3Hidden]
    public string Name { get; }

    [As3Hidden]
    public static AsClass Of(Type type) => Classes.GetOrAdd(type, static t => new AsClass(t));
    [As3Hidden]
    public static AsClass Of<T>() => Of(typeof(T));

    // AS3 の Class の文字列化は "[class 名前]"。
    public string toString() => "[class " + Name + "]";
    public override string ToString() => toString();

    private static string NameOf(Type type)
    {
        if (type == typeof(double)) return "Number";
        if (type == typeof(int)) return "int";
        if (type == typeof(uint)) return "uint";
        if (type == typeof(bool)) return "Boolean";
        if (type == typeof(string)) return "String";
        if (type == typeof(object)) return "Object";
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(AsVector<>)) return "Vector.<" + NameOf(type.GetGenericArguments()[0]) + ">";
        return type.GetCustomAttribute<As3PackageAttribute>(false)?.Name ?? type.Name;
    }
}
