using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 設計 §4.6 の AsVector<T>。期待値の根拠は avmplus core/VectorImpl.as と Ruffle f442d833 core/src/avm2/vector.rs・
// globals/vector.rs・object/vector_object.rs（原作の SWF の版は 13 なので SWF 11 以降の枝）。
public sealed class CoreVectorTests
{
    private static readonly object U = AsUndefined.Value;

    private static T[] Items<T>(AsVector<T> vector) => Enumerable.Range(0, (int)vector.length).Select(i => vector[i]).ToArray();

    [Fact]
    public void 構築は引数0から2個で要素の既定値は数値の型が0でほかはnull()
    {
        // 既定値の根拠: Ruffle vector.rs:108-118 default（is_builtin_numeric なら 0、ほかは null）。Number も NaN ではなく 0。
        Assert.Equal(0u, new AsVector<int>().length);
        Assert.False(new AsVector<int>().@fixed);
        Assert.Equal(new[] { 0, 0, 0 }, Items(new AsVector<int>(3)));
        Assert.Equal(new[] { 0u, 0u }, Items(new AsVector<uint>(2)));
        Assert.Equal(new[] { 0d, 0d }, Items(new AsVector<double>(2)));
        Assert.Equal(new[] { false }, Items(new AsVector<bool>(1)));
        Assert.Equal(new string?[] { null, null }, Items(new AsVector<string>(2)));
        Assert.Equal(new AsArray?[] { null }, Items(new AsVector<AsArray>(1)));
        Assert.Equal(new object?[] { null }, Items(new AsVector<object>(1)));
        var fixedVector = new AsVector<string>(9, true);
        Assert.True(fixedVector.@fixed);
        Assert.Equal(9u, fixedVector.length);
        Assert.Equal(new[] { 1, 2, 3 }, Items(AsVector<int>.Of(1, 2, 3)));
    }

    [Fact]
    public void 範囲外と負と整数でない添字の読み書きはRangeError1125()
    {
        var vector = AsVector<int>.Of(1, 2);
        Assert.Equal(2, vector[1]);
        Assert.Equal(2, vector[1d]);
        Assert.Equal(2, vector[1u]);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => vector[2]).errorID);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => vector[-1]).errorID);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => vector[0.5]).errorID);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => vector[double.NaN]).errorID);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => vector[3] = 1).errorID);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => vector[-1] = 1).errorID);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => vector[1.5] = 1).errorID);
    }

    [Fact]
    public void 固定でないVectorのlengthの位置への書込みは1つ伸びる()
    {
        // Ruffle vector.rs set: `if !self.is_fixed && pos == self.length() { resize(pos + 1) }`
        var vector = AsVector<int>.Of(1);
        vector[1] = 5;
        vector[2d] = 6;
        Assert.Equal(new[] { 1, 5, 6 }, Items(vector));
        var fixedVector = new AsVector<int>(1, true);
        fixedVector[0] = 9;
        Assert.Equal(9, fixedVector[0]);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => fixedVector[1] = 1).errorID);
    }

    [Fact]
    public void 固定のVectorの長さの変更はRangeError1126でspliceだけは確かめない()
    {
        var vector = new AsVector<int>(2, true);
        Assert.Equal(1126, Assert.Throws<AsRangeError>(() => vector.push(1)).errorID);
        Assert.Equal(1126, Assert.Throws<AsRangeError>(() => vector.push()).errorID); // 引数なしでも投げる
        Assert.Equal(1126, Assert.Throws<AsRangeError>(() => vector.pop()).errorID);
        Assert.Equal(1126, Assert.Throws<AsRangeError>(() => vector.shift()).errorID);
        Assert.Equal(1126, Assert.Throws<AsRangeError>(() => vector.unshift(1)).errorID);
        Assert.Equal(1126, Assert.Throws<AsRangeError>(() => vector.length = 5).errorID);
        Assert.Equal(1126, Assert.Throws<AsRangeError>(() => vector.insertAt(0, 1)).errorID);
        Assert.Equal(1126, Assert.Throws<AsRangeError>(() => vector.removeAt(0)).errorID);
        // Ruffle vector.rs splice「no fixed check here for bug compatibility」
        Assert.Equal(new[] { 0 }, Items(vector.splice(0, 1)));
        Assert.Equal(1u, vector.length);
        vector.@fixed = false;
        Assert.Equal(2u, vector.push(4));
    }

    [Fact]
    public void lengthの書込みは縮めると要素を捨て伸ばすと既定値で埋める()
    {
        var vector = AsVector<double>.Of(1, 2, 3);
        vector.length = 1;
        Assert.Equal(new[] { 1d }, Items(vector));
        vector.length = 3;
        Assert.Equal(new[] { 1d, 0d, 0d }, Items(vector));
    }

    [Fact]
    public void pushとunshiftは引数の並びのまま足して新しいlengthを返す()
    {
        var vector = new AsVector<string>();
        Assert.Equal(2u, vector.push("c", "d"));
        Assert.Equal(4u, vector.unshift("a", "b"));
        Assert.Equal(new[] { "a", "b", "c", "d" }, Items(vector));
    }

    [Fact]
    public void popとshiftは端を外して返し空では数値の型が0でほかはundefinedを要素型へ変換した値()
    {
        var vector = AsVector<int>.Of(1, 2, 3);
        Assert.Equal(3, vector.pop());
        Assert.Equal(1, vector.shift());
        Assert.Equal(new[] { 2 }, Items(vector));
        // 空（Ruffle vector.rs pop・shift: 数値の型は 0、ほかは undefined）。
        Assert.Equal(0, new AsVector<int>().pop());
        Assert.Equal(0u, new AsVector<uint>().shift());
        Assert.Equal(0d, new AsVector<double>().pop());
        Assert.Null(new AsVector<string>().pop());
        Assert.Null(new AsVector<AsArray>().shift());
        Assert.False(new AsVector<bool>().pop());
        Assert.Same(U, new AsVector<object>().pop());
    }

    [Fact]
    public void concatは固定でない新しいVectorで引数のVectorの要素を順に足す()
    {
        // avmplus core/VectorImpl.as:56-67 _concat（newThisType の新しい Vector へ写す）。
        var vector = new AsVector<int>(2, true);
        vector[0] = 1;
        vector[1] = 2;
        var copy = vector.concat();
        Assert.NotSame(vector, copy);
        Assert.False(copy.@fixed);
        Assert.Equal(new[] { 1, 2 }, Items(copy));
        var joined = vector.concat(AsVector<int>.Of(3), AsVector<int>.Of(4, 5));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, Items(joined));
        Assert.Equal(2u, vector.length);
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => vector.concat((AsVector<int>)null!)).errorID);
    }

    [Fact]
    public void concatの引数は型の無い残りの引数で要素を受け手の要素型へ変換する()
    {
        // Godot での起動の設計 §4.6。avmplus core/Vector.as:24-26（Vector$object の castToThisType は基底の Vector$object）・:146-148
        // （Vector$int は同じ型）・core/VectorImpl.as:56-67・core/VectorClass-inlines.h:177-182（要素は要素型へ coerce）、Ruffle
        // vector.rs:163-205（null_check → 基底の型へ coerce → 要素ごとに要素型へ coerce）。動的な呼出し（生成物の `*` の受け手と同じ）で呼ぶ。
        var basis = new AsVector<AsError>();
        basis.push(new AsError("a"));
        var derived = new AsVector<AsTypeError>();
        derived.push(new AsTypeError("t"), null!);
        var joined = (AsVector<AsError>)AsOps.Call(basis, "concat", derived)!;
        Assert.Equal(new[] { "a", "t", null }, Items(joined).Select(e => e?.message));
        Assert.Equal(1u, basis.length);

        // 参照の型の Vector の間は、要素ごとに要素型へ変換する（String へは文字列に、変換できない要素は #1034）。
        var texts = (AsVector<string>)AsOps.Call(new AsVector<string>(), "concat", AsVector<object>.Of(1d, null!))!;
        Assert.Equal(new string?[] { "1", null }, Items(texts));
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Call(derived, "concat", basis)).errorID);

        // 引数の型: null・undefined は #1009、Array・数値の型の Vector（要素型が参照の型の受け手）・別の数値の型の Vector は #1034。
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => AsOps.Call(basis, "concat", AsUndefined.Value)).errorID);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Call(basis, "concat", new AsArray())).errorID);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Call(basis, "concat", AsVector<int>.Of(1))).errorID);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Call(AsVector<int>.Of(1), "concat", AsVector<uint>.Of(2))).errorID);
        Assert.Equal(new[] { 1, 2 }, Items((AsVector<int>)AsOps.Call(AsVector<int>.Of(1), "concat", AsVector<int>.Of(2))!));
    }

    [Fact]
    public void joinは要素と区切りを文字列として連結しnullはnullと出る()
    {
        // avmplus core/VectorImpl.as:39-54（`s += this[i]`・`s += separator`）。Array の join とは違い、null は "null"。
        Assert.Equal("1,2,3", AsVector<int>.Of(1, 2, 3).join());
        Assert.Equal("0.5-1e+21", AsVector<double>.Of(0.5, 1e21).join("-"));
        Assert.Equal("a,null,b", AsVector<string>.Of("a", null!, "b").join());
        Assert.Equal("1null2", AsVector<int>.Of(1, 2).join(null));
        Assert.Equal("", new AsVector<int>().join());
        Assert.Equal("true,false", AsVector<bool>.Of(true, false).toString());
        Assert.Equal("1,2", AsOps.ToString(AsVector<int>.Of(1, 2)));
    }

    [Fact]
    public void reverseはその場で逆順にして自分を返す()
    {
        var vector = AsVector<int>.Of(1, 2, 3);
        Assert.Same(vector, vector.reverse());
        Assert.Equal(new[] { 3, 2, 1 }, Items(vector));
    }

    [Fact]
    public void spliceは外した要素の新しいVectorを返し値を差し込む()
    {
        var vector = AsVector<int>.Of(0, 1, 2, 3, 4);
        var removed = vector.splice(1, 2);
        Assert.Equal(new[] { 1, 2 }, Items(removed));
        Assert.False(removed.@fixed);
        Assert.Equal(new[] { 0, 3, 4 }, Items(vector));
        Assert.Empty(Items(vector.splice(1, 0, 8, 9)));
        Assert.Equal(new[] { 0, 8, 9, 3, 4 }, Items(vector));
        // 負の開始は末尾から。削除の数は残りへ収める。
        Assert.Equal(new[] { 3, 4 }, Items(vector.splice(-2, 99)));
        // 負の削除の数: 開始からの残り 2 個に -1 を足した 1 個（avmplus の clamp(deleteCount, length - first)）。
        Assert.Equal(new[] { 8 }, Items(vector.splice(1, -1)));
        Assert.Equal(new[] { 0, 9 }, Items(vector));
    }

    [Fact]
    public void spliceのdeleteCountの省略は未実装の印()
    {
        // avmplus core/Vector.as:96 は deleteCount に既定値がなく、Flash の API リファレンスは既定値 4294967295 と書く。
        var vector = AsVector<int>.Of(0, 1, 2);
        Assert.Throws<AsNotImplementedException>(() => vector.splice(1));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Call(vector, "splice", 1d));
        Assert.NotNull(typeof(AsVector<int>).GetMethod("splice", [typeof(int)])!.GetCustomAttributes(typeof(As3StubAttribute), false).Single());
        Assert.Equal(new[] { 1, 2 }, Items(Assert.IsType<AsVector<int>>(AsOps.Call(vector, "splice", 1d, 5d))));
    }

    [Fact]
    public void paramsの入口は単独のnullをnullの要素1個として受ける()
    {
        // C# は f(null) を「配列そのものが null」に束縛する（plan §3 の契約 12）。数値の要素型では null → 0。
        var text = new AsVector<string>();
        Assert.Equal(1u, text.push(null));
        Assert.Equal(2u, text.unshift(null));
        Assert.Equal(new string?[] { null, null }, Items(text));
        Assert.Empty(Items(text.splice(0, 0, null)));
        Assert.Equal(3u, text.length);
        Assert.Equal(new string?[] { null }, Items(AsVector<string>.Of(null)));
        var numbers = new AsVector<int>();
        Assert.Equal(1u, numbers.push(null));
        Assert.Equal(new[] { 0 }, Items(numbers));
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => numbers.concat(null)).errorID);
        Assert.Equal(4d, AsOps.Call(text, "push", null));
    }

    [Fact]
    public void indexOfは厳密等価で探し負の開始は末尾から数える()
    {
        var vector = AsVector<double>.Of(1, 2, double.NaN, 2);
        Assert.Equal(1, vector.indexOf(2));
        Assert.Equal(3, vector.indexOf(2, 2));
        Assert.Equal(3, vector.indexOf(2, -1));
        Assert.Equal(-1, vector.indexOf(double.NaN));
        Assert.Equal(-1, vector.indexOf(9));
        Assert.Equal(1, AsVector<string>.Of("a", "b").indexOf("b"));
    }

    [Fact]
    public void insertAtは位置を範囲へ収めremoveAtの範囲外はRangeError1125()
    {
        var vector = AsVector<string>.Of("a", "c");
        vector.insertAt(1, "b");
        vector.insertAt(99, "z");
        vector.insertAt(-1, "y");
        Assert.Equal(new[] { "a", "b", "c", "y", "z" }, Items(vector));
        Assert.Equal("z", vector.removeAt(-1));
        Assert.Equal("a", vector.removeAt(0));
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => vector.removeAt(3)).errorID);
        Assert.Equal(new[] { "b", "c", "y" }, Items(vector));
    }

    [Fact]
    public void 変換は同じ型のVectorをそのまま返しArrayとほかのVectorは要素を変換する()
    {
        // Ruffle globals/vector.rs:47-96 call_handler。
        var same = AsVector<int>.Of(1);
        Assert.Same(same, AsVector<int>.From(same));
        var fromArray = AsVector<int>.From(AsArray.Of("3", 4.9, null, true));
        Assert.Equal(new[] { 3, 4, 0, 1 }, Items(fromArray));
        Assert.False(fromArray.@fixed);
        Assert.Equal(new string?[] { "1", null, "x" }, Items(AsVector<string>.From(AsArray.Of(1d, null, "x"))));
        Assert.Equal(new[] { 1, 2 }, Items(AsVector<int>.From(AsVector<double>.Of(1.9, 2.1))));
        var holed = new AsArray();
        holed[1] = 5d;
        // 穴は undefined として変換する（Number は NaN）。
        var fromHoled = AsVector<double>.From(holed);
        Assert.True(double.IsNaN(fromHoled[0]));
        Assert.Equal(5d, fromHoled[1]);
        // オブジェクトでない値は TypeError #1034。クラス型の要素に別の型があっても #1034。
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsVector<int>.From("x")).errorID);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsVector<int>.From(null)).errorID);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsVector<AsArray>.From(AsArray.Of(new AsObject()))).errorID);
    }
}
