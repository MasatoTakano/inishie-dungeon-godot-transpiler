using System.Reflection;
using System.Runtime.CompilerServices;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Runtime の宣言の契約（plan §3）: 動的な受け手から使う Flash・組込みの API の名前が Runtime の型にあること、AS3 の型の印が
// 重ならないこと、[As3Stub] のメンバーが呼ぶと AsNotImplementedException になること。意味は確かめない（規則ごとのテストが確かめる）。
public sealed class RuntimeContractTests
{
    private static readonly Assembly Runtime = typeof(AsOps).Assembly;

    private static Type? Resolve(string name, string package)
    {
        var found = Runtime.GetExportedTypes().Where(type => type.GetCustomAttribute<As3PackageAttribute>(false) is { } mark
            && mark.Package == package && (mark.Name ?? (type.IsGenericTypeDefinition ? type.Name[..type.Name.IndexOf('`')] : type.Name)) == name).ToArray();
        return found.Length == 1 ? found[0] : found.Length == 0 ? null : throw new InvalidOperationException($"AS3 の型 {package}.{name} に当たる Runtime の型が複数あります。");
    }

    // ---- 動的な受け手（`*` 型の myparent・param1 ほか）から読む・呼ぶ名前のうち、入力のどのクラスにも宣言のない、Flash・組込みの
    // API に当たる名前と、その名前を宣言している Runtime の型。`constructor` は型のメンバーではなく、AsOps.Get が返す。
    private static readonly Dictionary<string, Type[]> ApiNames = new()
    {
        ["addChild"] = [typeof(DisplayObjectContainer)], ["removeChild"] = [typeof(DisplayObjectContainer)],
        ["addEventListener"] = [typeof(EventDispatcher)],
        ["child"] = [typeof(XML), typeof(XMLList)],
        ["concat"] = [typeof(AsArray), typeof(AsVector<>)], ["join"] = [typeof(AsArray), typeof(AsVector<>)], ["push"] = [typeof(AsArray), typeof(AsVector<>)],
        ["reverse"] = [typeof(AsArray), typeof(AsVector<>)], ["shift"] = [typeof(AsArray), typeof(AsVector<>)], ["unshift"] = [typeof(AsArray), typeof(AsVector<>)],
        ["insertAt"] = [typeof(AsArray)], ["removeAt"] = [typeof(AsArray)],
        ["indexOf"] = [typeof(AsArray), typeof(AsString)], ["split"] = [typeof(AsString)], ["substr"] = [typeof(AsString)],
        ["length"] = [typeof(AsArray), typeof(AsVector<>), typeof(AsString), typeof(XMLList)],
        ["toString"] = [typeof(AsArray), typeof(AsString), typeof(AsNumber), typeof(XML), typeof(XMLList), typeof(ByteArray), typeof(Base64Encoder)],
        ["copyPixels"] = [typeof(BitmapData)], ["draw"] = [typeof(BitmapData)], ["fillRect"] = [typeof(BitmapData)], ["floodFill"] = [typeof(BitmapData)],
        ["getPixel"] = [typeof(BitmapData)], ["setPixel"] = [typeof(BitmapData)],
        ["width"] = [typeof(BitmapData), typeof(Rectangle), typeof(DisplayObject)], ["height"] = [typeof(BitmapData), typeof(Rectangle), typeof(DisplayObject)],
        ["x"] = [typeof(DisplayObject), typeof(Point), typeof(Rectangle)], ["y"] = [typeof(DisplayObject), typeof(Point), typeof(Rectangle)],
        ["z"] = [typeof(DisplayObject)], ["scaleX"] = [typeof(DisplayObject)], ["mouseX"] = [typeof(DisplayObject)], ["mouseY"] = [typeof(DisplayObject)],
        ["stage"] = [typeof(DisplayObject)], ["focus"] = [typeof(Stage)], ["gotoAndStop"] = [typeof(MovieClip)],
        ["displayAsPassword"] = [typeof(TextField)], ["textColor"] = [typeof(TextField)],
        ["data"] = [typeof(URLLoader), typeof(SharedObject)], ["flush"] = [typeof(SharedObject)], ["load"] = [typeof(URLLoader), typeof(Loader)],
        ["play"] = [typeof(Sound)],
        ["constructor"] = [],
    };

    [Fact]
    public void 動的な受け手から使うFlashのAPIの名前はRuntimeの型にある()
    {
        foreach (var (name, types) in ApiNames)
            foreach (var type in types)
                Assert.True(type.GetMember(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static).Length > 0, $"{type.Name}.{name}");
        // `constructor` は実行時の型のクラスの値（設計 §4.4）。
        Assert.Same(AsClass.Of<AsObject>(), AsOps.Get(new AsObject(), "constructor"));
    }

    // ---- 契約 1・8
    [Fact]
    public void AS3の型の印はパッケージと名前の組で重ならない()
    {
        var marked = Runtime.GetExportedTypes().Select(type => (Type: type, Mark: type.GetCustomAttribute<As3PackageAttribute>(false))).Where(pair => pair.Mark is not null);
        var duplicated = marked.GroupBy(pair => pair.Mark!.Package + "." + (pair.Mark.Name ?? pair.Type.Name)).Where(group => group.Count() > 1).Select(group => group.Key);
        Assert.Empty(duplicated);
        Assert.Same(typeof(Sprite), Resolve("Sprite", "flash.display"));
        Assert.Same(typeof(AsMath), Resolve("Math", ""));
    }

    // 契約 8: [As3Stub] のメンバーは、呼ぶと AsNotImplementedException。Runtime の全部の印を反射で呼んで確かめる。
    // プロパティに付いた印は読み書きの両方、アクセサーに付いた印はその側だけ。
    [Fact]
    public void 未実装の印のメンバーはすべて呼ぶとAsNotImplementedExceptionになる()
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var environment = new FlashEnvironment();
        var called = new List<string>();
        var wrong = new List<string>();

        void Call(MethodBase method, string label)
        {
            var arguments = method.GetParameters().Select(p => p.ParameterType == typeof(FlashEnvironment) ? environment
                : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType)
                : p.IsDefined(typeof(ParamArrayAttribute), false) ? Array.CreateInstance(p.ParameterType.GetElementType()!, 0) : null).ToArray();
            // 受け手は、構築を通さない空の実体（抽象の型は、Runtime の中の具体の派生）。印のメンバーは実体の状態を読まずに例外にする。
            object? target = null;
            if (!method.IsStatic && method is not ConstructorInfo)
                target = RuntimeHelpers.GetUninitializedObject(method.DeclaringType!.IsAbstract
                    ? Runtime.GetExportedTypes().First(type => !type.IsAbstract && type.IsSubclassOf(method.DeclaringType))
                    : method.DeclaringType);
            called.Add(label);
            try
            {
                if (method is ConstructorInfo constructor) constructor.Invoke(BindingFlags.DoNotWrapExceptions, null, arguments, null);
                else method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, arguments, null);
                wrong.Add($"{label}: 例外にならない");
            }
            catch (AsNotImplementedException) { }
            catch (Exception other) { wrong.Add($"{label}: {other.GetType().Name}"); }
        }

        foreach (var type in Runtime.GetTypes().Where(type => !type.IsGenericTypeDefinition))
            foreach (var member in type.GetMembers(All))
            {
                string label = $"{type.Name}.{member.Name}";
                bool marked = member.IsDefined(typeof(As3StubAttribute), false);
                switch (member)
                {
                    case PropertyInfo property when marked:
                        if (property.GetMethod is { } getter) Call(getter, label + " の読取り");
                        if (property.SetMethod is { } setter) Call(setter, label + " の書込み");
                        break;
                    case MethodBase method when marked:
                        Call(method, label);
                        break;
                }
            }
        Assert.Empty(wrong);
        // 型ごとに1つ以上（集計にある、ホストか未確定の規則が要る型）。
        foreach (string expected in new[]
        {
            "Stage.get_quality", "Loader.load",
            "TextField.get_defaultTextFormat", "SoundTransform.get_pan", "URLLoader.close",
            "XML.GetIndex", "XMLList.SetNamed",
        })
            Assert.Contains(called, label => label.StartsWith(expected, StringComparison.Ordinal));
    }
}
