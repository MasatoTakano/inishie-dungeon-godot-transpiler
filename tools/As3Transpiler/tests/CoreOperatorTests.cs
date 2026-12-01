using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 設計 §4.3 の演算子（Runtime/Core の AsOps）。期待値は ECMA-262 第3版（ES3）の節から作る。
public sealed class CoreOperatorTests
{
    private static readonly object U = AsUndefined.Value;

    [Fact]
    public void 抽象等価_ES3_11_9_3_nullとundefinedは等しくほかの値とは等しくない()
    {
        Assert.True(AsOps.Eq(U, null));
        Assert.True(AsOps.Eq(null, U));
        Assert.True(AsOps.Eq(null, null));
        Assert.True(AsOps.Eq(U, U));
        Assert.False(AsOps.Eq(null, 0d));
        Assert.False(AsOps.Eq(U, 0d));
        Assert.False(AsOps.Eq(null, false));
        Assert.False(AsOps.Eq(U, ""));
        Assert.False(AsOps.Eq(new AsObject(), null));
    }

    [Fact]
    public void 抽象等価_ES3_11_9_3_数値と文字列とBooleanはToNumberで比べる()
    {
        Assert.False(AsOps.Eq(double.NaN, double.NaN));
        Assert.True(AsOps.Eq(0d, -0d));
        Assert.True(AsOps.Eq(1d, "1"));
        Assert.True(AsOps.Eq("1", 1d));
        Assert.True(AsOps.Eq(0d, ""));
        Assert.False(AsOps.Eq(1d, "a"));
        Assert.True(AsOps.Eq(true, 1d));
        Assert.True(AsOps.Eq(true, "1"));
        Assert.True(AsOps.Eq(false, ""));
        Assert.False(AsOps.Eq(true, 2d));
        Assert.False(AsOps.Eq(true, "true"));
        Assert.True(AsOps.Eq("a", "a"));
        Assert.False(AsOps.Eq("a", "A"));
        Assert.True(AsOps.Eq(true, true));
        Assert.False(AsOps.Eq(true, false));
        // int・uint・Number は同じ数値として比べる（箱の型によらない）。
        Assert.True(AsOps.Eq(1, 1d));
        Assert.True(AsOps.Eq(5u, 5));
    }

    [Fact]
    public void 抽象等価_ES3_11_9_3_オブジェクトは参照で文字列と数値に対してはToPrimitive()
    {
        var array = AsArray.Of(1d);
        Assert.True(AsOps.Eq(array, array));
        Assert.False(AsOps.Eq(array, AsArray.Of(1d)));
        Assert.True(AsOps.Eq(array, "1"));
        Assert.True(AsOps.Eq(1d, array));
        Assert.True(AsOps.Eq(array, true)); // 手順 19: true → 1、その後 手順 21
        Assert.False(AsOps.Eq(new AsObject(), new AsObject()));
    }

    [Fact]
    public void 厳密等価_ES3_11_9_6_型と値が一致するときだけ真()
    {
        Assert.False(AsOps.StrictEq(1d, "1"));
        Assert.False(AsOps.StrictEq(U, null));
        Assert.True(AsOps.StrictEq(null, null));
        Assert.True(AsOps.StrictEq(U, U));
        Assert.False(AsOps.StrictEq(double.NaN, double.NaN));
        Assert.True(AsOps.StrictEq(0d, -0d));
        Assert.True(AsOps.StrictEq("a", "a"));
        Assert.False(AsOps.StrictEq("a", "b"));
        Assert.True(AsOps.StrictEq(true, true));
        Assert.False(AsOps.StrictEq(true, 1d));
        Assert.False(AsOps.StrictEq(null, 0d));
        Assert.False(AsOps.StrictEq("", false));
        // int・uint・Number は同じ数値型として比べる（設計 §4.3）。
        Assert.True(AsOps.StrictEq(1, 1d));
        Assert.True(AsOps.StrictEq(3u, 3));
        var array = new AsArray();
        Assert.True(AsOps.StrictEq(array, array));
        Assert.False(AsOps.StrictEq(array, new AsArray()));
        Assert.False(AsOps.StrictEq(array, "")); // ToPrimitive しない
    }

    [Fact]
    public void 大小_ES3_11_8_5_両辺が文字列ならUTF16の符号単位の順でほかはToNumber()
    {
        Assert.True(AsOps.Lt(1d, 2d));
        Assert.False(AsOps.Lt(2d, 1d));
        Assert.False(AsOps.Lt(1d, 1d));
        Assert.True(AsOps.Le(1d, 1d));
        Assert.True(AsOps.Ge(1d, 1d));
        Assert.True(AsOps.Gt(2d, 1d));
        Assert.True(AsOps.Lt("a", "b"));
        Assert.True(AsOps.Lt("B", "a"));
        Assert.True(AsOps.Lt("abc", "abcd"));
        Assert.True(AsOps.Lt("10", "9"));   // 文字列どうし
        Assert.False(AsOps.Lt("10", 9d));   // 片方が数値なら数値
        Assert.True(AsOps.Lt(true, 2d));
        Assert.True(AsOps.Lt(null, 1d));    // null → 0
        Assert.True(AsOps.Le(null, 0d));
        Assert.True(AsOps.Ge(null, 0d));
        // 符号単位の順: U+D800（サロゲート）は U+FF5E より小さい（符号位置の順とは逆）。
        string surrogate = new(new[] { (char)0xD800, (char)0xDC00 });
        string fullwidth = ((char)0xFF5E).ToString();
        Assert.True(AsOps.Lt(surrogate, fullwidth));
        Assert.True(AsOps.Gt(fullwidth, surrogate));
    }

    [Fact]
    public void 大小_ES3_11_8_5_NaNを含む比較はすべて偽()
    {
        Assert.False(AsOps.Lt(double.NaN, 1d));
        Assert.False(AsOps.Lt(1d, double.NaN));
        Assert.False(AsOps.Gt(double.NaN, 1d));
        Assert.False(AsOps.Le(double.NaN, double.NaN));
        Assert.False(AsOps.Ge(double.NaN, double.NaN));
        Assert.False(AsOps.Lt(U, 1d));          // undefined → NaN
        Assert.False(AsOps.Le(U, U));
        Assert.False(AsOps.Ge("a", 1d));        // "a" → NaN
    }

    [Fact]
    public void 加算_ES3_11_6_1_どちらかが文字列なら連結でほかは数値の加算()
    {
        Assert.Equal(3d, AsOps.Add(1d, 2d));
        Assert.IsType<double>(AsOps.Add(1, 2));
        Assert.Equal("a1", AsOps.Add("a", 1d));
        Assert.Equal("1a", AsOps.Add(1d, "a"));
        Assert.Equal("12", AsOps.Add("1", "2"));
        Assert.Equal("anull", AsOps.Add("a", null));
        Assert.Equal("aundefined", AsOps.Add("a", U));
        Assert.Equal("atrue", AsOps.Add("a", true));
        Assert.Equal("1.5", AsOps.Add(1.5, ""));
        Assert.Equal("0.30000000000000004", AsOps.Add(0.1 + 0.2, ""));
        Assert.Equal(1d, AsOps.Add(null, 1d));
        Assert.Equal(0d, AsOps.Add(null, null));
        Assert.Equal(2d, AsOps.Add(true, 1d));
        Assert.True(double.IsNaN((double)AsOps.Add(U, 1d)));
        // オブジェクトは ToPrimitive の後（Array は join の文字列）。
        Assert.Equal("1,21", AsOps.Add(AsArray.Of(1d, 2d), 1d));
        Assert.Equal("[object Object]", AsOps.Add(new AsObject(), ""));
        // 実行時の値で決まる。String 型の変数に入った null は文字列ではない。
        Assert.Equal(1d, AsOps.Add((string?)null, 1d));
        Assert.Equal(0d, AsOps.Add((string?)null, (string?)null));
    }

    [Fact]
    public void Concatは片方がnullでないと決まる文字列のときの入口で結果はAddと同じ()
    {
        var array = AsArray.Of(1d, 2d);
        var bag = new AsObject();
        foreach (object? other in new object?[] { null, U, 1d, 2, 0.5, true, "b", "", array, bag })
        {
            Assert.Equal(AsOps.Add("a", other), AsOps.Concat("a", other));
            Assert.Equal(AsOps.Add(other, "a"), AsOps.Concat(other, "a"));
        }
        Assert.Equal("anull", AsOps.Concat("a", null));
        Assert.Equal("nulla", AsOps.Concat((string?)null, "a"));
        Assert.Equal("1a", AsOps.Concat(1d, "a"));
        Assert.Equal("ab", AsOps.Concat("a", "b"));
        Assert.Equal("a1,2", AsOps.Concat("a", array));
    }

    [Fact]
    public void 加算で片方が文字列のときオブジェクトはtoStringが先_avmplus_instr_cpp_539から584()
    {
        // ES3 11.6.1 は両辺を ToPrimitive（ヒントなし = valueOf が先）するが、avmplus の op_add は、どちらかが文字列なら
        // core->string（ScriptObject::toString: toString が先）で連結する。
        var both = new ValueAndText();
        Assert.Equal("xtext", AsOps.Add("x", both));
        Assert.Equal("textx", AsOps.Add(both, "x"));
        Assert.Equal("xtext", AsOps.Concat("x", both));
        // どちらも文字列でなければ ToPrimitive（valueOf が先）。
        Assert.Equal(43d, AsOps.Add(both, 1d));
        Assert.Equal(84d, AsOps.Add(both, both));
        // valueOf だけを持つ型は、toString が Object.prototype（"[object クラス名]"）。
        Assert.Equal("x[object ValueOnly]", AsOps.Add("x", new ValueOnly(42)));
    }

    [Fact]
    public void valueOfを持つオブジェクトの大小と等価はToPrimitiveの後_ES3_11_8_5と11_9_3()
    {
        var low = new ValueOnly(41);
        var high = new ValueOnly(42);
        Assert.True(AsOps.Lt(low, high));
        Assert.True(AsOps.Lt(low, 42d));
        Assert.True(AsOps.Gt(high, "41.5"));
        Assert.True(AsOps.Le(high, 42d));
        Assert.True(AsOps.Ge(high, new ValueOnly(42)));
        Assert.False(AsOps.Lt(high, low));
        // 等価: オブジェクトどうしは参照、数値・文字列に対しては ToPrimitive。
        Assert.True(AsOps.Eq(high, 42d));
        Assert.True(AsOps.Eq("42", high));
        Assert.False(AsOps.Eq(high, new ValueOnly(42)));
        Assert.False(AsOps.Eq(high, 41d));
        Assert.False(AsOps.StrictEq(high, 42d));
    }

    [Fact]
    public void valueOfもtoStringも原始値を返さないオブジェクトの変換はTypeError1050_avmplus_ScriptObject_cpp_589から653()
    {
        var stubborn = new NeverPrimitive();
        Assert.Equal(1050, Assert.Throws<AsTypeError>(() => AsOps.ToNumber(stubborn)).errorID);
        Assert.Equal(1050, Assert.Throws<AsTypeError>(() => AsOps.ToString(stubborn)).errorID);
        Assert.Equal(1050, Assert.Throws<AsTypeError>(() => AsOps.Add(stubborn, 1d)).errorID);
        Assert.Equal(1050, Assert.Throws<AsTypeError>(() => AsOps.Lt(stubborn, 1d)).errorID);
    }

    [Fact]
    public void 算術_ES3_11_5と11_6_2_はdoubleで計算しintどうしでもあふれない()
    {
        Assert.Equal(3d, AsOps.Subtract("5", 2d));
        Assert.Equal(12d, AsOps.Multiply("3", "4"));
        Assert.Equal(4294967294d, AsOps.Multiply(2147483647, 2));
        Assert.Equal(double.PositiveInfinity, AsOps.Divide(1d, 0d));
        Assert.True(double.IsNaN(AsOps.Divide(0d, 0d)));
        Assert.Equal(2.5, AsOps.Divide(5, 2));
        Assert.Equal(-3d, AsOps.Negate("3"));
        Assert.True(double.IsNaN(AsOps.Subtract(U, 1d)));
        Assert.Equal(-1d, AsOps.Subtract(null, true));
    }

    [Fact]
    public void 剰余_ES3_11_5_3_は被除数の符号で0で割るとNaN()
    {
        Assert.Equal(-1d, AsOps.Modulo(-7d, 3d));
        Assert.Equal(1d, AsOps.Modulo(7d, -3d));
        Assert.Equal(1.5, AsOps.Modulo(5.5, 2d));
        Assert.True(double.IsNaN(AsOps.Modulo(1d, 0d)));
        Assert.Equal(5d, AsOps.Modulo(5d, double.PositiveInfinity));
    }

    [Fact]
    public void ビット演算_ES3_11_7と11_10_はToInt32でシフトの数は下位5ビット()
    {
        Assert.Equal(255, AsOps.BitAnd(-1d, 255d));
        Assert.Equal(3, AsOps.BitOr(4294967296d + 1, 2d));
        Assert.Equal(6, AsOps.BitXor(5d, 3d));
        Assert.Equal(-1, AsOps.BitNot(0d));
        Assert.Equal(0, AsOps.BitNot(4294967295d));
        Assert.Equal(int.MinValue, AsOps.ShiftLeft(1d, 31d));
        Assert.Equal(1, AsOps.ShiftLeft(1d, 32d));
        Assert.Equal(2, AsOps.ShiftLeft(1d, 33d));
        Assert.Equal(-4, AsOps.ShiftRight(-8d, 1d));
        Assert.Equal(4294967295u, AsOps.UnsignedShiftRight(-1d, 0d));
        Assert.Equal(15u, AsOps.UnsignedShiftRight(-1d, 28d));
        Assert.Equal(0, AsOps.BitAnd(double.NaN, 255d));
        // 動的な値の入口。
        Assert.Equal(2, AsOps.BitAnd((object)"6", (object)3d));
        Assert.Equal(7, AsOps.BitOr((object)"6", (object)true));
        Assert.Equal(-1, AsOps.BitNot(U));
        Assert.Equal(8, AsOps.ShiftLeft((object)"1", (object)3d));
        Assert.Equal(4294967295u, AsOps.UnsignedShiftRight((object)(-1d), null));
    }

    [Fact]
    public void 論理_ES3_11_11_は短絡でToBooleanで選んだ側の値を返す()
    {
        int evaluated = 0;
        object? Right() { evaluated++; return 5d; }
        Assert.Equal(0d, AsOps.LogicalAnd(0d, Right));
        Assert.Equal(0, evaluated);
        Assert.Equal(5d, AsOps.LogicalAnd("a", Right));
        Assert.Equal(1, evaluated);
        Assert.Equal("a", AsOps.LogicalOr("a", Right));
        Assert.Equal(1, evaluated);
        Assert.Equal(5d, AsOps.LogicalOr("", Right));
        Assert.Equal(2, evaluated);
        Assert.Same(U, AsOps.LogicalOr(null, () => U));
        Assert.Null(AsOps.LogicalAnd(null, Right));
        // 返す数値の箱は double（設計 §4.2）。
        Assert.IsType<double>(AsOps.LogicalAnd(1, () => 5));
        Assert.IsType<double>(AsOps.LogicalAnd(0, () => 5));
        Assert.IsType<double>(AsOps.LogicalOr(3u, () => 5));
        Assert.IsType<double>(AsOps.LogicalOr(0, () => 5));
    }

    [Fact]
    public void 動的なローカルの増減_ES3_11_3と11_4_は数値化してから書き戻す()
    {
        object? slot = U;
        Assert.True(double.IsNaN((double)AsOps.Increment(ref slot, 1, postfix: true)));
        Assert.True(double.IsNaN((double)slot!));
        slot = "5";
        Assert.Equal(6d, AsOps.Increment(ref slot, 1, postfix: false));
        Assert.Equal(6d, slot);
        Assert.Equal(6d, AsOps.Increment(ref slot, -1, postfix: true)); // 後置は旧値
        Assert.Equal(5d, slot);
        slot = null;
        Assert.Equal(0d, AsOps.Increment(ref slot, 1, postfix: true));  // null → 0
        Assert.Equal(1d, slot);
    }

    [Fact]
    public void 動的な受け手のメンバーと添字の増減は旧値を読んで書き戻す()
    {
        var bag = new AsObject { ["n"] = 1d };
        Assert.Equal(1d, AsOps.IncrementMember(bag, "n", 1, postfix: true));
        Assert.Equal(2d, bag["n"]);
        Assert.Equal(1d, AsOps.IncrementMember(bag, "n", -1, postfix: false));
        Assert.Equal(1d, bag["n"]);
        var array = AsArray.Of("2");
        Assert.Equal(1d, AsOps.IncrementIndex(array, 0d, -1, postfix: false));
        Assert.Equal(1d, array[0]);
        Assert.Equal(1d, AsOps.IncrementIndex(array, 0d, 1, postfix: true));
        Assert.Equal(2d, array[0]);
    }

    [Fact]
    public void 動的な受け手の複合代入_ES3_11_13_2_は旧値の読取り_右辺_書戻しの順()
    {
        var target = new OrderProbe();
        object? result = AsOps.UpdateMember(target, "value", previous =>
        {
            target.Log.Add("rhs");
            return AsOps.Add(previous, 5d);
        });
        Assert.Equal(new[] { "get", "rhs", "set" }, target.Log);
        Assert.Equal(15d, result);
        Assert.Equal(15d, target.Stored);

        var array = AsArray.Of("a");
        Assert.Equal("ab", AsOps.UpdateIndex(array, 0d, previous => AsOps.Add(previous, "b")));
        Assert.Equal("ab", array[0]);
        var bag = new AsObject { ["k"] = 6d };
        Assert.Equal(3d, AsOps.UpdateIndex(bag, "k", previous => AsOps.Divide(previous, 2d)));
        Assert.Equal(3d, bag["k"]);
        // 返す数値の箱は double（設計 §4.2）。
        Assert.IsType<double>(AsOps.UpdateMember(bag, "k", _ => 7));
        Assert.IsType<double>(AsOps.UpdateIndex(array, 0d, _ => 7u));
    }

    public sealed class ValueOnly(double value)
    {
        public double valueOf() => value;
    }

    public sealed class ValueAndText
    {
        public double valueOf() => 42;
        public string toString() => "text";
    }

    public sealed class NeverPrimitive
    {
        public object valueOf() => this;
        public object toString() => this;
    }

    private sealed class OrderProbe
    {
        public readonly List<string> Log = new();
        public double Stored = 10;

        public double value
        {
            get { Log.Add("get"); return Stored; }
            set { Log.Add("set"); Stored = value; }
        }
    }
}
