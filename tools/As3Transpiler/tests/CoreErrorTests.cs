using System.Reflection;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 設計 §4.5 の「例外」と §4.6 の未実装の印（Runtime/Core の AsError・AsNotImplementedException・属性）。
public sealed class CoreErrorTests
{
    [Fact]
    public void ErrorはAS3の名前のmessageとnameとerrorIDを持つ()
    {
        var error = new AsError("boom", 42);
        Assert.Equal("boom", error.message);
        Assert.Equal("Error", error.name);
        Assert.Equal(42, error.errorID);
        Assert.Equal("", new AsError().message);
        Assert.Equal(0, new AsError().errorID);
        Assert.Equal("TypeError", new AsTypeError("m", 1009).name);
        Assert.Equal("RangeError", new AsRangeError().name);
        Assert.Equal("ReferenceError", new AsReferenceError().name);
        Assert.Equal("ArgumentError", new AsArgumentError().name);
        // 派生は Error として受けられる。
        Assert.IsAssignableFrom<AsError>(new AsRangeError());
    }

    [Fact]
    public void ErrorのtoStringはavmplusのError_asのとおり名前とメッセージ()
    {
        // avmplus core/Error.as:38-42 `return e.message !== "" ? e.name + ": " + e.message : e.name;`
        Assert.Equal("Error: boom", new AsError("boom").toString());
        Assert.Equal("Error", new AsError().toString());
        Assert.Equal("TypeError: bad", new AsTypeError("bad").toString());
        Assert.Equal("x: TypeError: bad", AsOps.Add("x: ", new AsTypeError("bad")));
        Assert.Equal("boom", AsOps.Get(new AsError("boom"), "message"));
        Assert.Equal(42d, AsOps.Get(new AsError("boom", 42), "errorID"));
    }

    [Fact]
    public void AS3の型の印はパッケージとAS3の名前を持つ()
    {
        var mark = typeof(AsTypeError).GetCustomAttribute<As3PackageAttribute>(false)!;
        Assert.Equal("", mark.Package);
        Assert.Equal("TypeError", mark.Name);
        Assert.Equal("Error", typeof(AsError).GetCustomAttribute<As3PackageAttribute>(false)!.Name);
        Assert.Equal("Array", typeof(AsArray).GetCustomAttribute<As3PackageAttribute>(false)!.Name);
        Assert.Equal("Vector", typeof(AsVector<>).GetCustomAttribute<As3PackageAttribute>(false)!.Name);
        Assert.Equal("Function", typeof(AsFunction).GetCustomAttribute<As3PackageAttribute>(false)!.Name);
        Assert.Equal("Class", typeof(AsClass).GetCustomAttribute<As3PackageAttribute>(false)!.Name);
        Assert.Equal("Object", typeof(AsObject).GetCustomAttribute<As3PackageAttribute>(false)!.Name);
        // dynamic な型の印（Object・Array・Error と、その派生の 4 つ）。印は派生へ及ばないので、型ごとに付ける
        // （avmplus core/Error.as:10・:125・:139・:181・:237 は、どれも `public dynamic class`）。
        Assert.False(typeof(As3DynamicAttribute).GetCustomAttribute<AttributeUsageAttribute>()!.Inherited);
        foreach (var type in new[] { typeof(AsObject), typeof(AsArray), typeof(AsError), typeof(AsTypeError), typeof(AsRangeError), typeof(AsReferenceError), typeof(AsArgumentError) })
            Assert.True(type.IsDefined(typeof(As3DynamicAttribute), false), type.Name);
        Assert.False(typeof(AsFunction).IsDefined(typeof(As3DynamicAttribute), false));
    }

    [Fact]
    public void Errorはdynamicで実体ごとに追加の名前を持てる()
    {
        var error = new AsError("m");
        AsOps.Set(error, "detail", 3d);
        Assert.Equal(3d, AsOps.Get(error, "detail"));
        AsOps.Set(error, "message", "changed");
        Assert.Equal("changed", error.message);
        // Error の派生も、それぞれ dynamic と宣言されている。
        var range = new AsRangeError("r", 1125);
        AsOps.Set(range, "detail", "d");
        Assert.Equal("d", AsOps.Get(range, "detail"));
    }

    [Fact]
    public void CSharpの実行時の例外のうちAS3のErrorに当たるものだけを包む()
    {
        var own = new AsRangeError("r", 1125);
        Assert.True(AsError.TryWrap(own, out var wrapped));
        Assert.Same(own, wrapped);
        // null の受け手 → TypeError #1009。
        Assert.True(AsError.TryWrap(new NullReferenceException(), out wrapped));
        Assert.Equal(1009, Assert.IsType<AsTypeError>(wrapped).errorID);
        // 型の不一致 → TypeError #1034。
        Assert.True(AsError.TryWrap(new InvalidCastException("x"), out wrapped));
        Assert.Equal(1034, Assert.IsType<AsTypeError>(wrapped).errorID);
        // 未実装と、ほかの例外（Runtime の不具合）は包まない。
        Assert.False(AsError.TryWrap(new AsNotImplementedException("x"), out wrapped));
        Assert.Null(wrapped);
        Assert.False(AsError.TryWrap(new InvalidOperationException(), out _));
        Assert.False(AsError.TryWrap(new NotSupportedException(), out _));
    }

    [Fact]
    public void 生成物のcatchの形はErrorを受け未実装は外へ出す()
    {
        static AsError? Run(Action body)
        {
            try
            {
                body();
                return null;
            }
            catch (Exception exception) when (AsError.TryWrap(exception, out var error))
            {
                return error;
            }
        }

        string? text = null;
        Assert.Equal(1009, Run(() => text!.ToString())!.errorID);
        Assert.Equal(1125, Run(() => _ = new AsVector<int>()[0])!.errorID);
        Assert.Equal(1069, Run(() => AsOps.Get(new AsVector<int>(), "missing"))!.errorID);
        Assert.Null(Run(() => { }));
        Assert.Throws<AsNotImplementedException>(() => Run(() => new AsError().getStackTrace()));
    }

    [Fact]
    public void 未実装の印を付けたメンバーは呼ぶとAsNotImplementedExceptionを投げる()
    {
        var method = typeof(AsError).GetMethod("getStackTrace")!;
        Assert.NotNull(method.GetCustomAttribute<As3StubAttribute>());
        Assert.NotEqual("", method.GetCustomAttribute<As3StubAttribute>()!.Reason);
        Assert.Throws<AsNotImplementedException>(() => new AsError().getStackTrace());
        Assert.Throws<AsNotImplementedException>(() => AsOps.Call(new AsError(), "getStackTrace"));
        // AS3 の Error ではない。
        Assert.False(typeof(AsError).IsAssignableFrom(typeof(AsNotImplementedException)));
    }

    [Fact]
    public void undefinedは1つだけの印()
    {
        Assert.Same(AsUndefined.Value, AsOps.Undefined);
        Assert.Equal("undefined", AsUndefined.Value.ToString());
    }
}
