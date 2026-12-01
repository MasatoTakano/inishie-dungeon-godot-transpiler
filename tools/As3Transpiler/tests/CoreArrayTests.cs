using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 設計 §4.6 の AsArray。期待値は ECMA-262 第3版（ES3）15.4 と、AS3 に固有の点は Ruffle f442d833 の実装（補助の根拠）から作る。
public sealed class CoreArrayTests
{
    private static readonly object U = AsUndefined.Value;

    private static object?[] Items(AsArray array) => Enumerable.Range(0, (int)array.length).Select(i => array[i]).ToArray();

    [Fact]
    public void 引数なしの構築は空で配列リテラルは要素を並べ数値をdoubleの箱にそろえる()
    {
        Assert.Equal(0u, new AsArray().length);
        var array = AsArray.Of(1, "a", null, U, 2.5);
        Assert.Equal(5u, array.length);
        Assert.IsType<double>(array[0]);
        Assert.Equal(new object?[] { 1d, "a", null, U, 2.5 }, Items(array));
    }

    [Fact]
    public void 範囲外と穴の読取りはundefinedで書込みは穴を作って伸びる_ES3_15_4_5_1()
    {
        var array = new AsArray();
        Assert.Same(U, array[0]);
        array[3] = "x";
        Assert.Equal(4u, array.length);
        Assert.Same(U, array[1]);
        Assert.Equal("x", array[3]);
        Assert.Same(U, array[10]);
        array[0] = 7;
        Assert.IsType<double>(array[0]);
    }

    [Fact]
    public void lengthの書込みは縮めると要素を捨て伸ばすと穴が増える_ES3_15_4_5_2()
    {
        var array = AsArray.Of(1d, 2d, 3d);
        array.length = 1;
        Assert.Equal(new object?[] { 1d }, Items(array));
        array.length = 3;
        Assert.Equal(new object?[] { 1d, U, U }, Items(array));
        Assert.Equal("1,,", array.join());
    }

    [Fact]
    public void 添字でないキーは名前の表へ入りlengthを変えない_ES3_15_4()
    {
        var array = AsArray.Of("zero");
        array.SetElement(-1d, "negative");
        array.SetElement(1.5, "half");
        array.SetElement("name", "named");
        array.SetElement("01", "padded"); // ToString(ToUint32("01")) != "01" なので添字ではない
        Assert.Equal(1u, array.length);
        Assert.Equal("negative", array.GetElement(-1d));
        Assert.Equal("negative", AsOps.Get(array, "-1"));
        Assert.Equal("negative", array[-1]);
        Assert.Equal("half", array.GetElement(1.5));
        Assert.Equal("named", array.GetElement("name"));
        Assert.Equal("padded", array.GetElement("01"));
        Assert.Same(U, array.GetElement("other"));
        // 添字の形の文字列は要素。
        array.SetElement("2", "two");
        Assert.Equal(3u, array.length);
        Assert.Equal("two", array[2]);
        Assert.Equal("zero", array.GetElement("0"));
        // 宣言したメンバーは名前で読める。
        Assert.Equal(3d, array.GetElement("length"));
    }

    [Fact]
    public void pushは末尾へ足して新しいlengthを返す_ES3_15_4_4_7()
    {
        var array = new AsArray();
        Assert.Equal(1u, array.push("a"));
        Assert.Equal(3u, array.push(1, U));
        Assert.Equal(3u, array.push());
        Assert.Equal(new object?[] { "a", 1d, U }, Items(array));
        Assert.IsType<double>(array[1]);
    }

    [Fact]
    public void popとshiftは端を外して返し空ではundefined_ES3_15_4_4_6と15_4_4_9()
    {
        var array = AsArray.Of(1d, 2d, 3d);
        Assert.Equal(3d, array.pop());
        Assert.Equal(1d, array.shift());
        Assert.Equal(new object?[] { 2d }, Items(array));
        Assert.Equal(2d, array.pop());
        Assert.Same(U, array.pop());
        Assert.Same(U, array.shift());
        Assert.Equal(0u, array.length);
        // 先頭の穴の shift は undefined を返して詰める。
        var holed = new AsArray();
        holed[1] = "b";
        Assert.Same(U, holed.shift());
        Assert.Equal(new object?[] { "b" }, Items(holed));
    }

    [Fact]
    public void unshiftは引数の並びのまま先頭へ入れて新しいlengthを返す_ES3_15_4_4_13()
    {
        var array = AsArray.Of(3d);
        Assert.Equal(3u, array.unshift(1d, 2d));
        Assert.Equal(new object?[] { 1d, 2d, 3d }, Items(array));
    }

    [Fact]
    public void concatは新しい配列でArrayの引数は要素を並べほかの値はそのまま足す_ES3_15_4_4_4()
    {
        var array = AsArray.Of(1d);
        var inner = AsArray.Of(2d, 3d);
        var result = array.concat(inner, 4d, "x");
        Assert.NotSame(array, result);
        Assert.Equal(new object?[] { 1d, 2d, 3d, 4d, "x" }, Items(result));
        Assert.Equal(new object?[] { 1d }, Items(array));
        var copy = array.concat();
        Assert.NotSame(array, copy);
        Assert.Equal(new object?[] { 1d }, Items(copy));
    }

    [Fact]
    public void joinの区切りは省略でカンマでundefinedとnullと穴の要素は空文字列_ES3_15_4_4_5()
    {
        var array = AsArray.Of(1d, null, U, "a", 0.5, true);
        array[7] = "end";
        Assert.Equal("1,,,a,0.5,true,,end", array.join());
        Assert.Equal("1---a-0.5-true--end", array.join("-"));
        Assert.Equal("1,,,a,0.5,true,,end", array.join(U));
        Assert.Equal("1nullnull", AsArray.Of(1d, null, U).join(null) + "");
        Assert.Equal("1,2,3", AsArray.Of(1d, AsArray.Of(2d, 3d)).join());
        Assert.Equal("1,,,a,0.5,true,,end", array.toString());
        Assert.Equal("", new AsArray().join());
    }

    [Fact]
    public void indexOfは厳密等価で探し負の開始は末尾から数える()
    {
        var array = AsArray.Of(1d, "1", null, U, double.NaN, 1d);
        Assert.Equal(0, array.indexOf(1));
        Assert.Equal(1, array.indexOf("1"));
        Assert.Equal(2, array.indexOf(null));
        Assert.Equal(3, array.indexOf(U));
        Assert.Equal(-1, array.indexOf(double.NaN));
        Assert.Equal(-1, array.indexOf("x"));
        Assert.Equal(5, array.indexOf(1d, 1));
        Assert.Equal(5, array.indexOf(1d, -1));
        Assert.Equal(0, array.indexOf(1d, -100));
    }

    [Fact]
    public void reverseはその場で逆順にして自分を返す_ES3_15_4_4_8()
    {
        var array = AsArray.Of(1d, 2d, 3d);
        Assert.Same(array, array.reverse());
        Assert.Equal(new object?[] { 3d, 2d, 1d }, Items(array));
    }

    [Fact]
    public void spliceは外した要素の配列を返し値を差し込む_ES3_15_4_4_12()
    {
        var array = AsArray.Of(0d, 1d, 2d, 3d, 4d);
        Assert.Equal(new object?[] { 1d, 2d }, Items(array.splice(1d, 2d)));
        Assert.Equal(new object?[] { 0d, 3d, 4d }, Items(array));
        Assert.Empty(Items(array.splice(1d, 0d, "a", "b")));
        Assert.Equal(new object?[] { 0d, "a", "b", 3d, 4d }, Items(array));
        // 負の開始は末尾から。削除の数は残りへ収める。
        Assert.Equal(new object?[] { 3d, 4d }, Items(array.splice(-2d, 99d)));
        // 削除の数の省略は末尾まで。
        Assert.Equal(new object?[] { "a", "b" }, Items(array.splice(1d)));
        Assert.Equal(new object?[] { 0d }, Items(array));
        // 負の削除の数は 0。
        Assert.Empty(Items(array.splice(0d, -1d)));
    }

    [Fact]
    public void spliceの削除の数はToIntegerで残りの数へ収める_ES3_15_4_4_12の手順6()
    {
        // ToInteger: NaN は 0、小数は切り捨て。ToInt32 のように 2^31・2^32-1 で折り返さない。
        Assert.Empty(Items(AsArray.Of(0d, 1d).splice(0d, double.NaN)));
        Assert.Empty(Items(AsArray.Of(0d, 1d).splice(0d, U)));
        Assert.Equal(new object?[] { 0d }, Items(AsArray.Of(0d, 1d).splice(0d, 1.9)));
        Assert.Equal(new object?[] { 0d, 1d, 2d }, Items(AsArray.Of(0d, 1d, 2d).splice(0d, 2147483648d)));
        var array = AsArray.Of(0d, 1d, 2d);
        Assert.Equal(new object?[] { 1d, 2d }, Items(array.splice(1d, 4294967295d)));
        Assert.Equal(new object?[] { 0d }, Items(array));
        Assert.Equal(new object?[] { 0d }, Items(array.splice(0d, "5")));
        // 2^32 以上と無限大は、ES3（残りの全部）と avmplus core/ArrayClass.cpp:1243（integer_d で 2^32 の剰余。0 個）が食い違う。
        Assert.Throws<AsNotImplementedException>(() => AsArray.Of(0d, 1d).splice(0d, 4294967296d));
        Assert.Throws<AsNotImplementedException>(() => AsArray.Of(0d, 1d).splice(0d, double.PositiveInfinity));
    }

    [Fact]
    public void paramsの入口は単独のnullをnullの要素1個として受ける()
    {
        // C# は f(null) を「配列そのものが null」に束縛する（plan §3 の契約 12）。
        Assert.Equal(new object?[] { null }, Items(AsArray.Of(null)));
        var array = new AsArray();
        Assert.Equal(1u, array.push(null));
        Assert.Equal(2u, array.unshift(null));
        Assert.Equal(new object?[] { null, null }, Items(array));
        Assert.Equal(new object?[] { null, null, null }, Items(array.concat(null)));
        Assert.Empty(Items(array.splice(1d, 0d, null)));
        Assert.Equal(3u, array.length);
        object dynamic = array;
        Assert.Equal(4d, AsOps.Call(dynamic, "push", null));
    }

    [Fact]
    public void insertAtとremoveAtは位置へ入れ位置から外す()
    {
        var array = AsArray.Of("a", "c");
        array.insertAt(1, "b");
        Assert.Equal(new object?[] { "a", "b", "c" }, Items(array));
        Assert.Equal("c", array.removeAt(-1));
        Assert.Equal("a", array.removeAt(0));
        Assert.Same(U, array.removeAt(5));
        Assert.Equal(new object?[] { "b" }, Items(array));
        array.insertAt(99, "z");
        Assert.Equal(new object?[] { "b", "z" }, Items(array));
    }

    private static AsArray Scored(params (double Id, object? Score)[] rows)
    {
        var array = new AsArray();
        foreach (var (id, score) in rows) array.push(new AsObject { ["id"] = id, ["score"] = score });
        return array;
    }

    private static object?[] Ids(AsArray array) => Items(array).Select(item => AsOps.Get(item, "id")).ToArray();

    [Fact]
    public void sortOnのNUMERICは数値で比べ既定は文字列で比べて自分を返す()
    {
        var array = Scored((0, 10d), (1, 9d), (2, 100d));
        Assert.Same(array, array.sortOn("score", AsArray.NUMERIC));
        Assert.Equal(new object?[] { 1d, 0d, 2d }, Ids(array));
        // 既定は文字列（"10" < "100" < "9"）。
        array.sortOn("score");
        Assert.Equal(new object?[] { 0d, 2d, 1d }, Ids(array));
        // 降順。
        array.sortOn("score", AsArray.NUMERIC | AsArray.DESCENDING);
        Assert.Equal(new object?[] { 2d, 0d, 1d }, Ids(array));
        // 文字列の数値も NUMERIC では数値。NaN は最後。
        var mixed = Scored((0, "10"), (1, "abc"), (2, "9"));
        mixed.sortOn("score", AsArray.NUMERIC);
        Assert.Equal(new object?[] { 2d, 0d, 1d }, Ids(mixed));
    }

    [Fact]
    public void sortOnのCASEINSENSITIVEはASCIIの大文字と小文字を区別しない()
    {
        var array = Scored((0, "c"), (1, "a"), (2, "B"));
        array.sortOn("score", AsArray.CASEINSENSITIVE);
        Assert.Equal(new object?[] { 1d, 2d, 0d }, Ids(array));
        array.sortOn("score");   // 区別する: "B"(0x42) < "a"(0x61) < "c"
        Assert.Equal(new object?[] { 2d, 1d, 0d }, Ids(array));
        // 大文字・小文字のない文字（かな）は符号単位の順のまま比べる。
        var kana = Scored((0, "い"), (1, "あ"));
        kana.sortOn("score", AsArray.CASEINSENSITIVE);
        Assert.Equal(new object?[] { 1d, 0d }, Ids(kana));
    }

    [Fact]
    public void sortOnの同値の順はavmplusのQuickSortで決まる()
    {
        // Ruffle f442d833 globals/array.rs:812-893 qsort（avmplus core/ArrayClass.cpp の QuickSort の移植）を手で追った期待値。
        // 5 要素・全部同値: 中央（添字 2）を先頭と入れ替え、左右の走査は何も動かさない → 2,1,0,3,4。
        var equal = Scored((0, 1d), (1, 1d), (2, 1d), (3, 1d), (4, 1d));
        equal.sortOn("score", AsArray.NUMERIC);
        Assert.Equal(new object?[] { 2d, 1d, 0d, 3d, 4d }, Ids(equal));
        // 2・3 要素の同値は動かない（専用の枝）。
        var three = Scored((0, 1d), (1, 1d), (2, 1d));
        three.sortOn("score", AsArray.NUMERIC);
        Assert.Equal(new object?[] { 0d, 1d, 2d }, Ids(three));
        // スコア 2,1,2,1,2: 軸は添字 2。右から軸より小さい要素（添字 3）を見つけて軸と入れ替え、小さい側 [3,1,0] は 3 要素の枝で
        // 動かない → 3,1,0,2,4。
        var mixed = Scored((0, 2d), (1, 1d), (2, 2d), (3, 1d), (4, 2d));
        mixed.sortOn("score", AsArray.NUMERIC);
        Assert.Equal(new object?[] { 3d, 1d, 0d, 2d, 4d }, Ids(mixed));
        Assert.Equal(new object?[] { 1d, 1d, 2d, 2d, 2d }, Items(mixed).Select(item => AsOps.Get(item, "score")).ToArray());
    }

    [Fact]
    public void sortOnはundefinedのフィールドをそのまま文字列と数値として比べる_avmplus_ArrayClass_cpp_453から478()
    {
        // フィールドが 1 つのとき、avmplus は要素のフィールドの値を先に読み（「An undefined prop just becomes undefined in our
        // sort」）、その値を StringCompare・NumericCompare で比べる。文字列では "undefined"、数値では NaN（最後）。
        var text = Scored((0, U), (1, "z"), (2, "a"));
        text.sortOn("score");
        Assert.Equal(new object?[] { 2d, 0d, 1d }, Ids(text));
        var numeric = Scored((0, U), (1, 5d), (2, 3d));
        numeric.sortOn("score", AsArray.NUMERIC);
        Assert.Equal(new object?[] { 2d, 1d, 0d }, Ids(numeric));
        // dynamic でない型の要素に名前がなければ ReferenceError #1069（avmplus の getproperty も同じ）。
        var plain = AsArray.Of(new AsVector<int>(), new AsVector<int>());
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => plain.sortOn("score")).errorID);
    }

    [Fact]
    public void sortOnは複数のフィールド名とフィールドごとのoptionsを受ける()
    {
        // avmplus core/ArrayClass.cpp:1181-1206（名前の Array と、同じ数の options の Array か、全フィールドに使う options）。
        var array = Scored((0, 2d), (1, 1d), (2, 1d));
        array.sortOn(AsArray.Of("score", "id"), AsArray.Of(AsArray.NUMERIC, AsArray.NUMERIC | AsArray.DESCENDING));
        Assert.Equal(new object?[] { 2d, 1d, 0d }, Ids(array));
        array.sortOn(AsArray.Of("score", "id"), AsArray.NUMERIC);
        Assert.Equal(new object?[] { 1d, 2d, 0d }, Ids(array));
    }

    // 未実装を投げる入口は、どれも部分の印 [As3PartialStub] を持つ（進捗表が数える。設計 §4.6）。印のあるメンバーへ回って同じ未実装を
    // 投げる入口（deleteCount を省略した splice・insertAt）にも付ける。length が 2^31 以上の配列（Godot での起動の設計 §4.4）は、要素と
    // length の読み書きを実装したので、インデクサーの書込み・SetElement・length は印を持たない。
    [Fact]
    public void 未実装を投げるArrayの入口はどれも部分の印を持つ()
    {
        static int Marks(System.Reflection.MemberInfo member) => member.GetCustomAttributes(typeof(As3PartialStubAttribute), false).Length;
        Assert.Equal(2, Marks(typeof(AsArray).GetMethod("splice", [typeof(object)])!));
        Assert.Equal(3, Marks(typeof(AsArray).GetMethod("splice", [typeof(object), typeof(object), typeof(object[])])!));
        Assert.Equal(2, Marks(typeof(AsArray).GetMethod("insertAt")!));
        Assert.Equal(0, Marks(typeof(AsArray).GetProperty("Item", [typeof(int)])!.SetMethod!));
        Assert.Equal(0, Marks(typeof(AsArray).GetMethod("SetElement")!));
        Assert.Equal(0, Marks(typeof(AsArray).GetProperty("length")!));
    }

    [Fact]
    public void 根拠を確かめていないArrayの形は未実装の印にする()
    {
        var holed = new AsArray();
        holed[2] = 1d;
        Assert.Throws<AsNotImplementedException>(() => holed.reverse());
        holed.length = 4;
        Assert.Throws<AsNotImplementedException>(() => holed.pop());
        Assert.Throws<AsNotImplementedException>(() => Scored((0, 1d), (1, 2d)).sortOn("score", AsArray.UNIQUESORT));
        Assert.Throws<AsNotImplementedException>(() => Scored((0, 1d), (1, 2d)).sortOn("score", AsArray.RETURNINDEXEDARRAY));
        Assert.Throws<AsNotImplementedException>(() => AsArray.Of(new AsObject(), null).sortOn("score"));
        // オブジェクトでない要素（undefined・穴・原始値）: avmplus は並べ替えの前に末尾へ寄せる（ArrayClass.cpp:458-493）。移していない。
        Assert.Throws<AsNotImplementedException>(() => AsArray.Of(new AsObject(), U).sortOn("score"));
        Assert.Throws<AsNotImplementedException>(() => AsArray.Of(new AsObject(), 5d).sortOn("score"));
        Assert.Throws<AsNotImplementedException>(() => AsArray.Of(new AsObject(), "x").sortOn("score"));
        var holedObjects = Scored((0, 1d));
        holedObjects.length = 2;
        Assert.Throws<AsNotImplementedException>(() => holedObjects.sortOn("score"));
        // フィールド名が文字列でも空でない Array でもない。options の Array の数が名前と違う。
        Assert.Throws<AsNotImplementedException>(() => Scored((0, 1d), (1, 2d)).sortOn(5d));
        Assert.Throws<AsNotImplementedException>(() => Scored((0, 1d), (1, 2d)).sortOn(null));
        Assert.Throws<AsNotImplementedException>(() => Scored((0, 1d), (1, 2d)).sortOn(new AsArray()));
        Assert.Throws<AsNotImplementedException>(() => Scored((0, 1d), (1, 2d)).sortOn(AsArray.Of("score", "id"), AsArray.Of(AsArray.NUMERIC)));
        // 複数のフィールド名での undefined のフィールド（avmplus の FieldCompare の順を移していない）。
        Assert.Throws<AsNotImplementedException>(() => Scored((0, U), (1, 2d)).sortOn(AsArray.Of("score", "id")));
        // 同じ符号の無限大どうしの NUMERIC の比較（avmplus は 1、Ruffle は同値）。
        Assert.Throws<AsNotImplementedException>(() => Scored((0, double.PositiveInfinity), (1, double.PositiveInfinity)).sortOn("score", AsArray.NUMERIC));
        // start 以降に穴のある配列の splice。
        var spliced = new AsArray();
        spliced[2] = 1d;
        Assert.Throws<AsNotImplementedException>(() => spliced.splice(0d, 1d));
        Assert.Empty(Items(spliced.splice(3d, 0d, "x")));   // start より前の穴には触れない
        Assert.Equal(4u, spliced.length);
        // 同じ未実装へ回る入口（deleteCount を省略した splice・insertAt）も、同じ形で未実装。
        Assert.Throws<AsNotImplementedException>(() => spliced.splice(0d));
        Assert.Throws<AsNotImplementedException>(() => spliced.insertAt(0, "x"));
        Assert.Equal(4u, spliced.length);
        // ASCII 以外の大文字・小文字（全角の A）は、Flash Player の小文字化の表を移していない。
        string fullwidthA = ((char)0xFF21).ToString();
        Assert.Throws<AsNotImplementedException>(() => Scored((0, fullwidthA), (1, "a")).sortOn("score", AsArray.CASEINSENSITIVE));
    }

    [Fact]
    public void 並べ替えの定数はAS3のArrayの値()
    {
        Assert.Equal(1u, AsArray.CASEINSENSITIVE);
        Assert.Equal(2u, AsArray.DESCENDING);
        Assert.Equal(4u, AsArray.UNIQUESORT);
        Assert.Equal(8u, AsArray.RETURNINDEXEDARRAY);
        Assert.Equal(16u, AsArray.NUMERIC);
        Assert.Equal(16d, AsOps.Get(AsClass.Of<AsArray>(), "NUMERIC"));
    }

    [Fact]
    public void 動的な受け手としてのArrayは添字とメンバーを名前で引ける()
    {
        object array = AsArray.Of("a");
        Assert.Equal(2d, AsOps.Call(array, "push", 5));
        Assert.Equal(2d, AsOps.Get(array, "length"));
        Assert.Equal("a", AsOps.GetIndex(array, 0d));
        Assert.Equal("a", AsOps.GetIndex(array, 0));
        Assert.Equal("a", AsOps.GetIndex(array, "0"));
        Assert.Same(U, AsOps.GetIndex(array, 9d));
        AsOps.SetIndex(array, 3d, "d");
        Assert.Equal(4d, AsOps.Get(array, "length"));
        Assert.Equal("a,5,,d", AsOps.Call(array, "join"));
        Assert.Equal("a-5--d", AsOps.Call(array, "join", "-"));
        Assert.Equal("a,5,,d", AsOps.ToString(array));
        AsOps.Set(array, "length", 1d);
        Assert.Equal("a", AsOps.Call(array, "toString"));
        AsOps.Set(array, "tag", "t");
        Assert.Equal("t", AsOps.Get(array, "tag"));
        Assert.Equal("t", AsOps.GetIndex(array, "tag"));
    }
}
