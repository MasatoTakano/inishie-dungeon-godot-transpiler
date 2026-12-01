using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 設計 §4.4 の動的な解決（Runtime/Core の AsOps.Get・Set・Call・GetIndex・SetIndex・CallIndex・Invoke・Construct）。
// 受け手の型は、生成物と同じ形（公開のフィールド・メソッド、private のフィールド）の、このテストの中のクラス。
public sealed class CoreDynamicTests
{
    private static readonly object U = AsUndefined.Value;

    // ---- 読取り
    [Fact]
    public void 読取りはフィールドを名前で引き数値をdoubleの箱で返す()
    {
        var target = new DynDerived { count = 3, label = "x" };
        Assert.Equal(3d, AsOps.Get(target, "count"));
        Assert.IsType<double>(AsOps.Get(target, "count"));
        Assert.True(double.IsNaN((double)AsOps.Get(target, "ratio")!));
        Assert.Equal("x", AsOps.Get(target, "label"));
        Assert.Same(U, AsOps.Get(target, "any"));
        Assert.Equal(5d, AsOps.Get(target, "readOnly"));
    }

    [Fact]
    public void 生成物のprivateのメンバーは動的なアクセスから見える()
    {
        // AS3 の private はクラスの中の動的なアクセスから見える。鎖の中の private の重なりは原作に 0（集計 §6.1）。
        Assert.Equal(7d, AsOps.Get(new DynDerived(), "secret"));
    }

    [Fact]
    public void nullとundefinedの受け手はTypeError1009と1010()
    {
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => AsOps.Get(null, "x")).errorID);
        Assert.Equal(1010, Assert.Throws<AsTypeError>(() => AsOps.Get(U, "x")).errorID);
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => AsOps.Set(null, "x", 1d)).errorID);
        Assert.Equal(1010, Assert.Throws<AsTypeError>(() => AsOps.Call(U, "x")).errorID);
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => AsOps.GetIndex(null, 0d)).errorID);
        Assert.Equal(1010, Assert.Throws<AsTypeError>(() => AsOps.SetIndex(U, 0d, 1d)).errorID);
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => AsOps.CallIndex(null, 0d)).errorID);
    }

    [Fact]
    public void 見つからない名前はdynamicでないクラスではReferenceError1069でdynamicではundefined()
    {
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(new DynDerived(), "missing")).errorID);
        Assert.Same(U, AsOps.Get(new DynBag(), "missing"));
        Assert.Same(U, AsOps.Get(new AsObject(), "missing"));
    }

    // AS3 の dynamic はクラスごとの印（ABC の instance_info の CONSTANT_ClassSealed が付かないこと。AVM2 overview 4.7）で、
    // `dynamic` を付けていない派生は sealed。原作の SWF でも、MovieClip（dynamic）を継承する Main・DataClass ほか 5 クラスは
    // ClassSealed が付いている（plan の記録「Task 4 ラウンド2」）。
    [Fact]
    public void dynamicは派生へ継承されない()
    {
        var child = new DynBagChild();
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(child, "missing")).errorID);
        Assert.Equal(1056, Assert.Throws<AsReferenceError>(() => AsOps.Set(child, "missing", 1d)).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(child, "missing")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.GetIndex(child, "missing")).errorID);
        // 基底が宣言したメンバーは見える。
        AsOps.Set(child, "declared", 3d);
        Assert.Equal(3d, AsOps.Get(child, "declared"));
        // 派生が自分で dynamic と宣言していれば、実体ごとの表を持つ。
        var marked = new DynBagMarkedChild();
        AsOps.Set(marked, "extra", 4d);
        Assert.Equal(4d, AsOps.Get(marked, "extra"));
        Assert.Same(U, AsOps.Get(marked, "missing"));
    }

    [Fact]
    public void 予約の接頭辞とdotnetの基底のメンバーはAS3から見えない()
    {
        var target = new DynDerived();
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(target, "__as3_hidden")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(target, "GetHashCode")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(target, "ToString")).errorID);
        // Error は dynamic なので、見えない名前の読取りは undefined（Exception.Message は AS3 の名前ではない）。
        Assert.Same(U, AsOps.Get(new AsError("m"), "Message"));
        Assert.Equal("m", AsOps.Get(new AsError("m"), "message"));
    }

    [Fact]
    public void constructorは実行時の型のクラスの値で参照の一致で比べられる()
    {
        var target = new DynDerived();
        Assert.Same(AsClass.Of<DynDerived>(), AsOps.Get(target, "constructor"));
        Assert.True(AsOps.Eq(AsOps.Get(target, "constructor"), AsClass.Of(typeof(DynDerived))));
        // 基底のクラスの値とは一致しない（派生型・構造の判定にしない）。
        Assert.False(AsOps.Eq(AsOps.Get(target, "constructor"), AsClass.Of<DynBase>()));
        Assert.Same(AsClass.Of<AsArray>(), AsOps.Get(new AsArray(), "constructor"));
        Assert.Same(AsClass.Of<string>(), AsOps.Get("abc", "constructor"));
    }

    // ---- 書込み
    [Fact]
    public void 書込みは宣言型へ変換して代入式の値として右辺を返す()
    {
        var target = new DynDerived();
        Assert.Equal("12", AsOps.Set(target, "count", "12"));
        Assert.Equal(12, target.count);
        AsOps.Set(target, "count", 3.7);
        Assert.Equal(3, target.count);
        AsOps.Set(target, "ratio", U);
        Assert.True(double.IsNaN(target.ratio));
        AsOps.Set(target, "label", 5d);
        Assert.Equal("5", target.label);
        AsOps.Set(target, "label", U);
        Assert.Null(target.label);
        AsOps.Set(target, "any", U);
        Assert.Same(U, target.any);
        AsOps.Set(target, "any", 4);
        Assert.IsType<double>(target.any);
        AsOps.Set(target, "secret", 9d);
        Assert.Equal(9d, AsOps.Get(target, "secret"));
    }

    [Fact]
    public void クラス型のフィールドへ別の型を書くとTypeError1034()
    {
        var target = new DynDerived();
        var list = new AsArray();
        AsOps.Set(target, "list", list);
        Assert.Same(list, target.list);
        AsOps.Set(target, "list", U);
        Assert.Null(target.list);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Set(target, "list", new AsObject())).errorID);
    }

    [Fact]
    public void 読取り専用への書込みは1074で宣言のない名前はdynamicでなければ1056()
    {
        var target = new DynDerived();
        Assert.Equal(1074, Assert.Throws<AsReferenceError>(() => AsOps.Set(target, "readOnly", 1d)).errorID);
        Assert.Equal(1074, Assert.Throws<AsReferenceError>(() => AsOps.Set(target, "who", 1d)).errorID);
        Assert.Equal(1056, Assert.Throws<AsReferenceError>(() => AsOps.Set(target, "missing", 1d)).errorID);
        Assert.Equal(1056, Assert.Throws<AsReferenceError>(() => AsOps.Set("abc", "x", 1d)).errorID);
    }

    [Fact]
    public void Runtimeの型は公開のメンバーだけが見え書込み専用の読取りは1077()
    {
        // Error.errorID は読取り専用（setter がない）。Runtime の private は見えない。
        Assert.Equal(1074, Assert.Throws<AsReferenceError>(() => AsOps.Set(new AsError("m", 5), "errorID", 1d)).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(new AsVector<int>(), "_items")).errorID);
        Assert.Same(U, AsOps.Get(new AsArray(), "_items")); // Array は dynamic なので、見えない名前は undefined
        var target = new DynDerived();
        AsOps.Set(target, "writeOnly", 3d);
        Assert.Equal(3d, AsOps.Get(target, "count"));
        Assert.Equal(1077, Assert.Throws<AsReferenceError>(() => AsOps.Get(target, "writeOnly")).errorID);
    }

    [Fact]
    public void dynamicな実体は宣言のない名前を実体ごとの表で持つ()
    {
        var first = new DynBag();
        var second = new DynBag();
        AsOps.Set(first, "extra", 4);
        Assert.Equal(4d, AsOps.Get(first, "extra"));
        Assert.IsType<double>(AsOps.Get(first, "extra"));
        Assert.Same(U, AsOps.Get(second, "extra"));
        // 宣言したメンバーは表より先。
        AsOps.Set(first, "declared", "8");
        Assert.Equal(8, first.declared);
        var literal = new AsObject { ["a"] = 1, ["b"] = "x" };
        Assert.Equal(1d, AsOps.Get(literal, "a"));
        Assert.Equal("x", literal["b"]);
        Assert.Same(U, literal["c"]);
    }

    // ---- 呼出し
    [Fact]
    public void 呼出しは引数を仮引数の型へ変換し省略できる引数を補う()
    {
        var target = new DynDerived();
        Assert.Equal(12d, AsOps.Call(target, "add", "2"));
        Assert.Equal(3d, AsOps.Call(target, "add", 1d, 2d));
        Assert.Equal("a|2:1,x", AsOps.Call(target, "rest", "a", 1d, "x"));
        Assert.Equal("a|0:", AsOps.Call(target, "rest", "a"));
        Assert.Same(U, AsOps.Call(target, "nothing"));
        // AS3 のメソッドは遅延束縛。
        Assert.Equal("derived", AsOps.Call(target, "who"));
    }

    [Fact]
    public void 引数の数が合わない呼出しはArgumentError1063()
    {
        var target = new DynDerived();
        Assert.Equal(1063, Assert.Throws<AsArgumentError>(() => AsOps.Call(target, "add")).errorID);
        Assert.Equal(1063, Assert.Throws<AsArgumentError>(() => AsOps.Call(target, "add", 1d, 2d, 3d)).errorID);
        Assert.Equal(1063, Assert.Throws<AsArgumentError>(() => AsOps.Call(target, "rest")).errorID);
    }

    [Fact]
    public void フィールドと追加の名前に入った関数値は受け手を渡して呼ぶ()
    {
        var target = new DynDerived();
        object? seen = null;
        target.callback = new AsFunction((self, arguments) => { seen = self; return arguments.Length; });
        Assert.Equal(2d, AsOps.Call(target, "callback", 1d, 2d));
        Assert.Same(target, seen);
        var bag = new AsObject { ["f"] = new AsFunction((self, _) => self) };
        Assert.Same(bag, AsOps.Call(bag, "f"));
    }

    [Fact]
    public void 関数でない値の呼出しはTypeError1006で宣言のないメソッドは1069()
    {
        var target = new DynDerived();
        Assert.Equal(1006, Assert.Throws<AsTypeError>(() => AsOps.Call(target, "count")).errorID);
        Assert.Equal(1006, Assert.Throws<AsTypeError>(() => AsOps.Call(new AsObject(), "missing")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(target, "missing")).errorID);
        Assert.Equal(1006, Assert.Throws<AsTypeError>(() => AsOps.Invoke(5d)).errorID);
        Assert.Equal(1006, Assert.Throws<AsTypeError>(() => AsOps.Invoke(null)).errorID);
    }

    // ---- 関数値
    [Fact]
    public void メソッドを値として読むと受け手に束縛した関数値になる()
    {
        var target = new DynDerived();
        var method = Assert.IsType<AsFunction>(AsOps.Get(target, "add"));
        Assert.Equal(11d, AsOps.Invoke(method, 1d));
        // 束縛した受け手は呼び方で変わらない。
        Assert.Equal("derived", Assert.IsType<AsFunction>(AsOps.Get(target, "who")).Invoke(new DynBase()));
        Assert.Equal("derived", AsFunction.Bind(target, "who").Invoke(null));
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsFunction.Bind(target, "missing")).errorID);
    }

    [Fact]
    public void 同じ受け手の同じメソッドの関数値は等しい()
    {
        var target = new DynDerived();
        var other = new DynDerived();
        object? first = AsOps.Get(target, "who"), second = AsOps.Get(target, "who");
        Assert.NotSame(first, second);
        Assert.True(AsOps.Eq(first, second));
        Assert.True(AsOps.StrictEq(first, AsFunction.Bind(target, "who")));
        Assert.Equal(first, second);
        Assert.Equal(first!.GetHashCode(), second!.GetHashCode());
        Assert.False(AsOps.Eq(first, AsOps.Get(other, "who")));
        Assert.False(AsOps.Eq(first, AsOps.Get(target, "add")));
        // 関数クロージャは参照の一致。
        var closure = new AsFunction((_, _) => U);
        Assert.True(AsOps.StrictEq(closure, closure));
        Assert.False(AsOps.StrictEq(closure, new AsFunction((_, _) => U)));
    }

    [Fact]
    public void 関数クロージャの受け手は呼び方で決まる_ES3_11_2_3()
    {
        // 原作 EnemySet.as:3438-3441 の匿名関数は `this` を使い、`this.enePut[n](…)` の形で呼ばれる。受け手は enePut。
        object? seen = "unset";
        var closure = new AsFunction((self, arguments) => { seen = self; return arguments.Length == 0 ? U : arguments[0]; });
        Assert.Equal(7d, AsOps.Invoke(closure, 7));     // 裸の呼出し: 受け手なし。戻りの数値は double の箱
        Assert.Null(seen);
        var array = AsArray.Of(closure);
        Assert.Same(U, AsOps.CallIndex(array, 0d));      // a[i](…): 受け手は a
        Assert.Same(array, seen);
        var vector = AsVector<AsFunction>.Of(closure);
        AsOps.CallIndex(vector, 0d);
        Assert.Same(vector, seen);
        var bag = new AsObject { ["f"] = closure };
        AsOps.CallIndex(bag, "f");                       // o["f"](…): 受け手は o
        Assert.Same(bag, seen);
    }

    [Fact]
    public void 関数クロージャの引数の数の検査はArgumentError1063()
    {
        AsFunction.CheckArguments([1d, 2d], required: 1, declared: 2);
        Assert.Equal(1063, Assert.Throws<AsArgumentError>(() => AsFunction.CheckArguments([], required: 1, declared: 2)).errorID);
        Assert.Equal(1063, Assert.Throws<AsArgumentError>(() => AsFunction.CheckArguments([1d, 2d, 3d], required: 1, declared: 2)).errorID);
    }

    // ---- 添字
    [Fact]
    public void 添字はES3_11_2_1のとおりToStringしたキーの名前のプロパティ()
    {
        var target = new DynDerived { count = 4 };
        Assert.Equal(4d, AsOps.GetIndex(target, "count"));
        Assert.Equal(9d, AsOps.SetIndex(target, "count", 9d));
        Assert.Equal(9, target.count);
        Assert.Equal("derived", AsOps.CallIndex(target, "who"));
        var bag = new AsObject();
        AsOps.SetIndex(bag, 5d, "five");
        Assert.Equal("five", AsOps.Get(bag, "5"));
        Assert.Equal("five", AsOps.GetIndex(bag, "5"));
        AsOps.SetIndex(bag, 1.5, "half");
        Assert.Equal("half", bag["1.5"]);
    }

    [Fact]
    public void Vectorへの動的な添字は要素型へ変換し範囲外はRangeError1125()
    {
        var vector = new AsVector<int>(2);
        Assert.Equal("7", AsOps.SetIndex(vector, 0d, "7"));
        Assert.Equal(7, vector[0]);
        Assert.Equal(7d, AsOps.GetIndex(vector, 0));
        Assert.IsType<double>(AsOps.GetIndex(vector, 0));
        Assert.Equal(2d, AsOps.GetIndex(vector, "length"));
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => AsOps.GetIndex(vector, 2d)).errorID);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => AsOps.GetIndex(vector, 0.5)).errorID);
        Assert.Equal(3d, AsOps.Call(vector, "push", "9"));
        Assert.Equal(9, vector[2]);
    }

    [Fact]
    public void 根拠を確かめていない添字は未実装の印にする()
    {
        Assert.Throws<AsNotImplementedException>(() => AsOps.GetIndex("abc", 0d));
        Assert.Throws<AsNotImplementedException>(() => AsOps.ForInKeys(new AsArray()));
    }

    // ---- クラスの値
    [Fact]
    public void クラスの値は型ごとに1つでAS3の名前を持つ()
    {
        Assert.Same(AsClass.Of<AsArray>(), AsClass.Of(typeof(AsArray)));
        Assert.Equal("Array", AsClass.Of<AsArray>().Name);
        Assert.Equal("Object", AsClass.Of<AsObject>().Name);
        Assert.Equal("Function", AsClass.Of<AsFunction>().Name);
        Assert.Equal("Class", AsClass.Of<AsClass>().Name);
        Assert.Equal("Error", AsClass.Of<AsError>().Name);
        Assert.Equal("Number", AsClass.Of<double>().Name);
        Assert.Equal("int", AsClass.Of<int>().Name);
        Assert.Equal("uint", AsClass.Of<uint>().Name);
        Assert.Equal("Boolean", AsClass.Of<bool>().Name);
        Assert.Equal("String", AsClass.Of<string>().Name);
        Assert.Equal("Vector.<int>", AsClass.Of<AsVector<int>>().Name);
        Assert.Equal("Vector.<Array>", AsClass.Of<AsVector<AsArray>>().Name);
        Assert.Equal("DynDerived", AsClass.Of<DynDerived>().Name);
        Assert.Equal("[class DynDerived]", AsClass.Of<DynDerived>().toString());
    }

    [Fact]
    public void クラスの値を受け手にすると静的メンバーを引く()
    {
        var statics = AsClass.Of<DynStatic>();
        Assert.Equal("normal", AsOps.Get(statics, "NORMAL"));
        AsOps.Set(statics, "counter", "4");
        Assert.Equal(4, DynStatic.counter);
        Assert.Equal(4d, AsOps.Get(statics, "counter"));
        Assert.Equal(6d, AsOps.Call(statics, "twice", 3d));
        Assert.Equal(1074, Assert.Throws<AsReferenceError>(() => AsOps.Set(statics, "NORMAL", "x")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(statics, "missing")).errorID);
        Assert.Throws<AsNotImplementedException>(() => AsOps.Call(statics, "needsEnvironment", 1d));
    }

    [Fact]
    public void Constructは生成物の形の構築と環境つきのコンストラクターを呼ぶ()
    {
        var environment = new FlashEnvironment();
        var generated = Assert.IsType<DynGenerated>(AsOps.Construct(AsClass.Of<DynGenerated>(), environment, "5"));
        Assert.Equal(5, generated.a);
        Assert.Equal("x", generated.b);
        Assert.Same(environment, generated.environment);
        var runtime = Assert.IsType<DynStatic>(AsOps.Construct(AsClass.Of<DynStatic>(), environment, 2d, 3d));
        Assert.Equal(2, runtime.first);
        Assert.Equal("3", runtime.second);
        Assert.IsType<AsArray>(AsOps.Construct(AsClass.Of<AsArray>(), environment));
        Assert.Equal(1063, Assert.Throws<AsArgumentError>(() => AsOps.Construct(AsClass.Of<DynGenerated>(), environment)).errorID);
        Assert.Equal(1007, Assert.Throws<AsTypeError>(() => AsOps.Construct(new AsObject(), environment)).errorID);
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => AsOps.Construct(null, environment)).errorID);
    }

    // ---- 組込みの値の受け手（plan §3 の契約 4）
    [Fact]
    public void 組込みの値の受け手のtoStringとvalueOfはその値の文字列とその値_ES3_15_5_4と15_6_4と15_7_4()
    {
        // 静的クラス（AsString・AsNumber・AsBoolean）が同名のメソッドを持てばそこへ回す（メンバーは Task 3）。持たない
        // toString・valueOf は、ES3 15.5.4.2・15.5.4.3（String）・15.6.4.2・15.6.4.3（Boolean）・15.7.4.2・15.7.4.4（Number）。
        Assert.Equal("5", AsOps.Call(5d, "toString"));
        Assert.Equal("5", AsOps.Call(5, "toString"));
        Assert.Equal("1.5", AsOps.Call(1.5, "toString"));
        Assert.Equal("abc", AsOps.Call("abc", "toString"));
        Assert.Equal("true", AsOps.Call(true, "toString"));
        Assert.Equal(5d, AsOps.Call(5, "valueOf"));
        Assert.Equal("abc", AsOps.Call("abc", "valueOf"));
        Assert.Equal(false, AsOps.Call(false, "valueOf"));
        Assert.IsType<AsFunction>(AsOps.Get("abc", "toString"));
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(1d, "missing")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(true, "missing")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get("abc", "missing")).errorID);
    }

    // 静的クラスの AS3 の名前のメソッド（AsString。Task 3）へ回す経路（plan §3 の契約 4）。期待値は ES3 15.5.4.7（indexOf）・
    // B.2.3（substr）・15.5.4.15（substring）・15.5.5.1（length）。
    [Fact]
    public void 組込みの値の受け手のメソッドは静的クラスの同名のメソッドへ受け手を最初の引数にして回す()
    {
        Assert.Equal(2d, AsOps.Call("abcabc", "indexOf", "c"));
        Assert.Equal(5d, AsOps.Call("abcabc", "indexOf", "c", 3));
        Assert.Equal("bc", AsOps.Call("abcd", "substr", 1, 2));
        Assert.Equal("cd", AsOps.Call("abcd", "substring", 2));
        Assert.Equal("5", AsOps.Call(5, "toString"));
        // 引数は仮引数の型へ変換する（"1" → 1）。引数の数が合わなければ ArgumentError #1063。
        Assert.Equal("bcd", AsOps.Call("abcd", "substr", "1"));
        Assert.Equal(1063, Assert.Throws<AsArgumentError>(() => AsOps.Call("abcd", "substr")).errorID);
        // メソッドを値として読むと、受け手に束縛した関数値。同じ受け手と同じメソッドの関数値は等しい。
        var indexOf = Assert.IsType<AsFunction>(AsOps.Get("abcabc", "indexOf"));
        Assert.Equal(1d, AsOps.Invoke(indexOf, "b"));
        Assert.Equal(indexOf, AsOps.Get("abcabc", "indexOf"));
    }

    // プロパティ（[As3Property]）とメソッドの区別。引数が受け手だけの静的メソッドでも、印がなければメソッド（toString）。
    [Fact]
    public void 組込みの値の受け手のプロパティは印の付いた静的メソッドだけで印のないものは関数値を返す()
    {
        Assert.Equal(3d, AsOps.Get("abc", "length"));
        Assert.Equal(0d, AsOps.Get("", "length"));
        var toString = Assert.IsType<AsFunction>(AsOps.Get("abc", "toString"));
        Assert.Equal("abc", AsOps.Invoke(toString));
        Assert.Equal("1.5", AsOps.Invoke(Assert.IsType<AsFunction>(AsOps.Get(1.5, "toString"))));
        Assert.Equal("true", AsOps.Invoke(Assert.IsType<AsFunction>(AsOps.Get(true, "toString"))));
        // プロパティの値の呼出しは、関数でない値の呼出し（TypeError #1006）。
        Assert.Equal(1006, Assert.Throws<AsTypeError>(() => AsOps.Call("abc", "length")).errorID);
        // AS3 の API でない補助（[As3Hidden]: AsNumber.ToInt32 ほか）は、数値の受け手から見えない（#1069）。
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(1.5, "ToInt32")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(1.5, "ToUInt32")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(1.5, "UnsignedRightShift", 1)).errorID);
    }

    // ---- Object.prototype 由来のメンバー
    [Fact]
    public void 型が宣言していないtoStringはobjectクラス名でvalueOfは自分を返す_avmplus_Object_as_90から99()
    {
        var target = new DynDerived();
        Assert.Equal("[object DynDerived]", AsOps.Call(target, "toString"));
        Assert.Same(target, AsOps.Call(target, "valueOf"));
        Assert.Equal("[object Object]", AsOps.Call(new AsObject(), "toString"));
        Assert.Equal("[object DynDerived]", AsOps.CallIndex(target, "toString"));
        // 読取りはプロトタイプの関数（1つ）。this は呼び方で決まる。
        var function = Assert.IsType<AsFunction>(AsOps.Get(target, "toString"));
        Assert.Same(function, AsOps.Get(new AsObject(), "toString"));
        Assert.Equal("[object DynDerived]", function.Invoke(target));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Invoke(function));
        // 型が宣言した toString と、実体に足した toString が先。
        Assert.Equal("1,2", AsOps.Call(AsArray.Of(1d, 2d), "toString"));
        var bag = new AsObject { ["toString"] = new AsFunction((_, _) => "own") };
        Assert.Equal("own", AsOps.Call(bag, "toString"));
        Assert.Equal("own", AsOps.ToString(bag));
    }

    [Fact]
    public void 根拠を確かめていないObject_prototypeのメンバーは未実装の印にする()
    {
        foreach (string name in new[] { "hasOwnProperty", "propertyIsEnumerable", "isPrototypeOf", "toLocaleString" })
        {
            Assert.Throws<AsNotImplementedException>(() => AsOps.Call(new DynDerived(), name, "x"));
            Assert.Throws<AsNotImplementedException>(() => AsOps.Get(new AsObject(), name));
        }
    }

    [Fact]
    public void 関数の文字列化はavmplusのFunction_asのとおり()
    {
        // avmplus core/Function.as:54-59 `return "function Function() {}"`
        var closure = new AsFunction((_, _) => U);
        Assert.Equal("function Function() {}", AsOps.ToString(closure));
        Assert.Equal("function Function() {}", AsOps.Call(closure, "toString"));
        Assert.Equal("f=function Function() {}", AsOps.Add("f=", AsOps.Get(new DynDerived(), "who")));
    }

    // ---- params の入口
    [Fact]
    public void paramsの入口は単独のnullをnullの引数1個として受ける()
    {
        // C# は f(null) を「配列そのものが null」に束縛する。AS3 の呼出しにその形はない（plan §3 の契約 12）。
        var target = new DynDerived();
        Assert.Equal(10d, AsOps.Call(target, "add", null));                 // add(null) → 0 + 10
        Assert.Equal("a|1:null", AsOps.Call(target, "rest", "a", null));
        object?[]? seen = null;
        var closure = new AsFunction((_, arguments) => { seen = arguments; return U; });
        AsOps.Invoke(closure, null);
        Assert.Equal(new object?[] { null }, seen);
        seen = null;
        closure.Invoke(null, null);
        Assert.Equal(new object?[] { null }, seen);
        seen = null;
        AsOps.CallIndex(AsArray.Of(closure), 0d, null);
        Assert.Equal(new object?[] { null }, seen);
        var generated = Assert.IsType<DynGenerated>(AsOps.Construct(AsClass.Of<DynGenerated>(), new FlashEnvironment(), null));
        Assert.Equal(0, generated.a);
    }

    // ---- 見えるメンバー
    [Fact]
    public void インデクサーはAS3の名前として見えない()
    {
        // AsVector<T> は同じ名前（Item）のインデクサーを 2 つ持つ。
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(new AsVector<int>(1), "Item")).errorID);
        Assert.Same(U, AsOps.Get(new AsObject(), "Item"));
        Assert.Same(U, AsOps.Get(new AsArray(), "Item"));
    }

    [Fact]
    public void 派生がアクセサーの片方や多重定義の一部だけを宣言しても基底の分が見える()
    {
        var target = new PartialDerived();
        Assert.Equal(10d, AsOps.Get(target, "both"));        // 派生の getter
        AsOps.Set(target, "both", 3d);                       // 基底の setter
        Assert.Equal(3d, target.stored);
        Assert.Equal("derived1", AsOps.Call(target, "over", 1d));
        Assert.Equal("base2", AsOps.Call(target, "over", 1d, 2d));
        Assert.Equal(1063, Assert.Throws<AsArgumentError>(() => AsOps.Call(target, "over")).errorID);
    }

    [Fact]
    public void CSharp側の補助の公開メンバーはAS3の名前として見えない()
    {
        // [As3Hidden] の付いたメンバーと、object・Exception のメンバーの override。
        var array = AsArray.Of(1d);
        Assert.Same(U, AsOps.Get(array, "GetElement"));      // Array は dynamic なので、見えない名前は undefined
        Assert.Same(U, AsOps.Get(array, "ToString"));
        var classValue = AsClass.Of<AsArray>();
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(classValue, "Name")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(classValue, "Type")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(classValue, "Of")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(classValue, "Of", 1d)).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(AsClass.Of<AsVector<int>>(), "From")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(AsClass.Of<AsFunction>(), "Bind")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(AsClass.Of<AsError>(), "TryWrap")).errorID);
        var function = new AsFunction((_, _) => U);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(function, "Invoke")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(function, "Equals", function)).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(function, "GetHashCode")).errorID);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Call(new AsVector<int>(), "ToString")).errorID);
        // AS3 の名前のメンバーは見える。
        Assert.Equal("[class Array]", AsOps.Call(classValue, "toString"));
        Assert.Equal("1", AsOps.Call(array, "toString"));
    }

    // ---- 返す数値の箱
    [Fact]
    public void SetとSetIndexが返す数値の箱はdouble()
    {
        var bag = new AsObject();
        Assert.IsType<double>(AsOps.Set(bag, "n", 4));
        Assert.IsType<double>(AsOps.SetIndex(bag, "m", 4u));
        Assert.IsType<double>(AsOps.SetIndex(new AsArray(), 0, 7));
        Assert.Equal("x", AsOps.Set(bag, "s", "x"));
    }

    // ---- 添字を自分で受ける型
    [Fact]
    public void IAsIndexedを実装した型は添字のキーをそのまま受ける()
    {
        var target = new IndexedProbe();
        Assert.Equal("got:2", AsOps.GetIndex(target, 2d));
        Assert.Equal("got:name", AsOps.GetIndex(target, "name"));
        Assert.Equal("v", AsOps.SetIndex(target, 3d, "v"));
        Assert.Equal(3d, target.lastKey);
        Assert.Equal("v", target.lastValue);
        // x[k](…) は、読んだ値を x を受け手にして呼ぶ。
        target.function = new AsFunction((self, arguments) => ReferenceEquals(self, target) ? arguments.Length : -1);
        Assert.Equal(2d, AsOps.CallIndex(target, "f", 1d, 2d));
        // 数値の戻りは double の箱にそろえる。
        target.function = 7;
        Assert.IsType<double>(AsOps.GetIndex(target, "f"));
    }

    [Fact]
    public void Constructは組込みの値の型のクラスの値を未実装の印にする()
    {
        var environment = new FlashEnvironment();
        Assert.Throws<AsNotImplementedException>(() => AsOps.Construct(AsClass.Of<double>(), environment, 5d));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Construct(AsClass.Of<string>(), environment, "a"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Construct(AsClass.Of<object>(), environment));
    }

    public class PartialBase
    {
        public double stored = 1;
        public virtual double both { get => stored; set => stored = value; }
        public virtual string over(double a) => "base1";
        public string over(double a, double b) => "base2";
    }

    public class PartialDerived : PartialBase
    {
        public override double both { get => stored * 10; }
        public override string over(double a) => "derived1";
    }

    public sealed class IndexedProbe : IAsIndexed
    {
        public object? lastKey;
        public object? lastValue;
        public object? function;

        object? IAsIndexed.GetIndex(object? key) => key is "f" ? function : "got:" + AsOps.ToString(key);

        void IAsIndexed.SetIndex(object? key, object? value)
        {
            lastKey = key;
            lastValue = value;
        }
    }

    public class DynBase
    {
        public int count;
        public double ratio = double.NaN;
        public string? label;
        public object? any = AsUndefined.Value;
        public AsArray? list;
        public AsFunction? callback;
        public int __as3_hidden = 1;
        private int secret = 7;

        public double readOnly => 5;
        public int writeOnly { set => count = value; }
        public virtual string who() => "base";
        public double add(double a, double b = 10) => a + b;
        public string rest(string head, params object?[] tail) => head + "|" + tail.Length + ":" + string.Join(",", tail.Select(AsOps.ToString));
        public void nothing() => secret += 0;
    }

    public class DynDerived : DynBase
    {
        public override string who() => "derived";
    }

    [As3Dynamic]
    public class DynBag
    {
        public int declared;
    }

    public class DynBagChild : DynBag;

    [As3Dynamic]
    public class DynBagMarkedChild : DynBag;

    public class DynStatic
    {
        public const string NORMAL = "normal";
        public static int counter;
        public readonly int first;
        public readonly string second;

        public DynStatic(FlashEnvironment environment, int first, string second = "d")
        {
            this.first = first;
            this.second = second;
        }

        public static double twice(double x) => x * 2;
        public static double needsEnvironment(FlashEnvironment environment, double x) => x;
    }

    public class DynGenerated
    {
        public int a;
        public string? b;
        public FlashEnvironment environment;

        private DynGenerated(FlashEnvironment environment) => this.environment = environment;

        public static DynGenerated __as3_new_DynGenerated(FlashEnvironment environment, int a, string b = "x") => new(environment) { a = a, b = b };
    }
}
