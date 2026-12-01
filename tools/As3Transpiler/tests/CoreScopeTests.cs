using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// スコープの鎖の実行時の検索（設計 §4.7 の「宣言のない裸の名前」・§4.6 の E4X のフィルター）。
// 期待値の根拠は avmplus（GitHub adobe/avmplus の master）: core/MethodEnv.cpp の findproperty・findglobalproperty・checkfilter、
// core/AbcParser.cpp の parseScriptInfos（「global object, make it dynamic」）、core/Toplevel.cpp の toTraits。
public sealed class CoreScopeTests
{
    // ---- スクリプトのグローバルオブジェクト
    [Fact]
    public void スクリプトのグローバルは環境とスクリプトごとに1つ()
    {
        var environment = new FlashEnvironment();
        var first = environment.__as3_global("AccessClass");
        Assert.Same(first, environment.__as3_global("AccessClass"));
        Assert.NotSame(first, environment.__as3_global("Main"));
        Assert.NotSame(first, new FlashEnvironment().__as3_global("AccessClass"));
    }

    // findproperty（strict でない）は、見つからない名前でグローバルオブジェクトを返し、setproperty が動的なプロパティを作る
    // （グローバルオブジェクトは dynamic）。値は変換しない（数値の箱は double にそろえる）。式の値は右辺の値。
    [Fact]
    public void 宣言のない名前への代入はグローバルの動的なプロパティを作り呼出しをまたいで残る()
    {
        var global = new FlashEnvironment().__as3_global("S");
        Assert.Equal(3d, AsOps.SetLex(global, "temp0", 3));
        Assert.Equal(3d, AsOps.GetLex(global, "temp0"));
        Assert.Equal("a", AsOps.SetLex(global, "temp0", "a"));
        Assert.Equal("a", AsOps.GetLex(global, "temp0"));
        Assert.Same(AsUndefined.Value, AsOps.SetLex(global, "temp1", AsUndefined.Value));
        Assert.Same(AsUndefined.Value, AsOps.GetLex(global, "temp1"));
        Assert.Null(AsOps.SetLex(global, "temp1", null));
        Assert.Null(AsOps.GetLex(global, "temp1"));
    }

    // getlex（findpropstrict）は、グローバルオブジェクトの動的なプロパティにも無い名前で ReferenceError #1065（kUndefinedVarError）。
    [Fact]
    public void 代入の前の宣言のない名前の読取りはReferenceError1065()
    {
        var environment = new FlashEnvironment();
        var error = Assert.Throws<AsReferenceError>(() => AsOps.GetLex(environment.__as3_global("S"), "temp2"));
        Assert.Equal(1065, error.errorID);
        Assert.Equal("Error #1065: Variable temp2 is not defined.", error.message);
        // ほかのスクリプトのグローバルへの代入は見えない（findglobalproperty は自分のスクリプトのグローバルだけを引く）。
        AsOps.SetLex(environment.__as3_global("T"), "temp2", 1);
        Assert.Throws<AsReferenceError>(() => AsOps.GetLex(environment.__as3_global("S"), "temp2"));
    }

    // findglobalproperty は、グローバルオブジェクトの delegate の鎖（Object.prototype）も引く。Runtime はグローバルオブジェクトの
    // プロトタイプを持たないので、Object.prototype にある名前の代入の前の読取りは未実装（#1065 にしない）。代入の後は自分の値。
    [Fact]
    public void ObjectPrototypeにある名前の代入の前の読取りは未実装()
    {
        var global = new FlashEnvironment().__as3_global("S");
        Assert.Throws<AsNotImplementedException>(() => AsOps.GetLex(global, "toString"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.GetLex(global, "hasOwnProperty"));
        AsOps.SetLex(global, "toString", 1);
        Assert.Equal(1d, AsOps.GetLex(global, "toString"));
    }

    // ---- E4X のフィルター `x.(式)`
    // checkfilter: XML・XMLList でない値は TypeError #1123（kFilterError）。null・undefined は、型の名前を作る toTraits が先に
    // TypeError #1009・#1010 を投げる。述語は呼ばれない。
    [Fact]
    public void フィルターの対象がXMLでなければTypeError()
    {
        bool called = false;
        bool Predicate(object? item) => called = true;
        Assert.Equal(1123, Assert.Throws<AsTypeError>(() => AsOps.Filter("text", Predicate)).errorID);
        Assert.Equal("Error #1123: Filter operator not supported on type String.", Assert.Throws<AsTypeError>(() => AsOps.Filter("text", Predicate)).message);
        // 型の名前は toTraits の型（core/Toplevel.cpp :70-110）: 数値は、整数の値でも number_itraits（Number。:84-87）。生成物が渡す箱は
        // double で、C# の呼出しが int・uint の箱を渡しても同じ名前。
        foreach (object number in new object[] { 5, 5u, 5d, 1.5 })
            Assert.Equal("Error #1123: Filter operator not supported on type Number.", Assert.Throws<AsTypeError>(() => AsOps.Filter(number, Predicate)).message);
        Assert.Equal("Error #1123: Filter operator not supported on type Boolean.", Assert.Throws<AsTypeError>(() => AsOps.Filter(true, Predicate)).message);
        Assert.Equal("Error #1123: Filter operator not supported on type Array.", Assert.Throws<AsTypeError>(() => AsOps.Filter(new AsArray(), Predicate)).message);
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => AsOps.Filter(null, Predicate)).errorID);
        Assert.Equal(1010, Assert.Throws<AsTypeError>(() => AsOps.Filter(AsUndefined.Value, Predicate)).errorID);
        Assert.False(called);
    }

    // 宣言のない名前を自分で受ける型（IAsNamed: XML・XMLList）の名前の解決の順。avmplus core/Toplevel.cpp の getproperty（:627-634）と
    // setproperty_b（:743-751）は、束縛がメソッドで、受け手が XML・XMLList、名前が public の名前空間を含むとき、「dynamic props should
    // hide declared methods」として E4X の [[Get]]・[[Put]]（getMultinameProperty・setMultinameProperty）へ行く。束縛が slot・
    // アクセサーの名前は宣言が先（:640-645・:711-718・:762-778）、束縛の無い名前は [[Get]]・[[Put]]（:647-652・:785-789）。呼出しは、
    // 束縛がメソッドならそのメソッド（core/instr.cpp callprop_b :28-29）、slot・アクセサーなら読んだ値の呼出し（:31-37）、束縛が
    // 無ければ動的な呼出し（:44-46）。
    private sealed class Named : IAsNamed
    {
        public object? slot = "slot";
        public object? accessor { get; set; } = "accessor";
        public string method(int a = 0) => "method" + a;
        public List<string> Log { get; } = new();

        object? IAsNamed.GetNamed(string name) { Log.Add("get " + name); return "named " + name; }
        void IAsNamed.SetNamed(string name, object? value) => Log.Add($"set {name}={value}");
        object? IAsNamed.CallNamed(string name, object?[] arguments) { Log.Add($"call {name}/{arguments.Length}"); return "called " + name; }
    }

    [Fact]
    public void 宣言のない名前を自分で受ける型は宣言のメソッドと同じ名前の読み書きも自分で受け呼出しは宣言のメソッド()
    {
        var named = new Named();
        // 読取り: 宣言の無い名前とメソッドの名前は [[Get]]。slot・アクセサーは宣言が先。
        Assert.Equal("named absent", AsOps.Get(named, "absent"));
        Assert.Equal("named method", AsOps.Get(named, "method"));
        Assert.Equal("slot", AsOps.Get(named, "slot"));
        Assert.Equal("accessor", AsOps.Get(named, "accessor"));
        // 書込み: 同じ振り分け（メソッドへの代入の ReferenceError #1037 にならない）。
        Assert.Equal(1d, AsOps.Set(named, "absent", 1));
        Assert.Equal(2d, AsOps.Set(named, "method", 2));
        AsOps.Set(named, "slot", "s2");
        AsOps.Set(named, "accessor", "a2");
        Assert.Equal(("s2", "a2"), (named.slot, named.accessor));
        // 呼出し: 宣言のメソッドが先。宣言の無い名前は自分で受ける。
        Assert.Equal("method3", AsOps.Call(named, "method", 3));
        Assert.Equal("called absent", AsOps.Call(named, "absent", 1, 2));
        Assert.Equal(new[] { "get absent", "get method", "set absent=1", "set method=2", "call absent/2" }, named.Log);
    }
}
