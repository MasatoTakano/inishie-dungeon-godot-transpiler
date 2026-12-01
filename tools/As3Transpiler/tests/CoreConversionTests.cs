using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 設計 §4.3 の値の変換（Runtime/Core の AsOps）。期待値は ECMA-262 第3版（ES3）の節と AS3 の言語仕様から作る。
public sealed class CoreConversionTests
{
    private static readonly object U = AsUndefined.Value;

    [Fact]
    public void ToBoolean_ES3_9_2_undefined_null_0_NaN_空文字列が偽でほかは真()
    {
        foreach (object? value in new object?[] { U, null, 0d, -0d, double.NaN, "", false, 0, 0u })
            Assert.False(AsOps.ToBoolean(value));
        foreach (object? value in new object?[] { 1d, -1d, double.PositiveInfinity, "0", "false", " ", true, 1, 3u, new AsObject(), new AsArray() })
            Assert.True(AsOps.ToBoolean(value));
        Assert.False(AsOps.ToBoolean((string?)null));
        Assert.False(AsOps.ToBoolean(double.NaN));
        Assert.True(AsOps.ToBoolean(0.5));
    }

    [Fact]
    public void ToNumber_ES3_9_3_undefinedはNaN_nullは0_Booleanは1か0()
    {
        Assert.True(double.IsNaN(AsOps.ToNumber(U)));
        Assert.Equal(0d, AsOps.ToNumber((object?)null));
        Assert.Equal(1d, AsOps.ToNumber((object)true));
        Assert.Equal(0d, AsOps.ToNumber((object)false));
        Assert.Equal(3.5, AsOps.ToNumber((object)3.5));
        // int・uint の箱も同じ数として受ける（設計 §4.2）。
        Assert.Equal(7d, AsOps.ToNumber((object)7));
        Assert.Equal(4000000000d, AsOps.ToNumber((object)4000000000u));
        // 宣言型 String の null は null → 0。
        Assert.Equal(0d, AsOps.ToNumber((string?)null));
    }

    [Theory]
    [InlineData("", 0d)]
    [InlineData("   ", 0d)]
    [InlineData(" 12 ", 12d)]
    [InlineData("\t\n12\r", 12d)]
    [InlineData("1.5e3", 1500d)]
    [InlineData("1E-2", 0.01)]
    [InlineData(".5", 0.5)]
    [InlineData("5.", 5d)]
    [InlineData("-3", -3d)]
    [InlineData("+3", 3d)]
    [InlineData("0x1F", 31d)]
    [InlineData("0XfF", 255d)]
    [InlineData("007", 7d)]
    [InlineData("Infinity", double.PositiveInfinity)]
    [InlineData("-Infinity", double.NegativeInfinity)]
    [InlineData("+Infinity", double.PositiveInfinity)]
    [InlineData(" Infinity ", double.PositiveInfinity)]
    // avmplus core/MathUtils.cpp:454-466 convertStringToNumber が ES3 9.3.1 より広く受ける形。
    [InlineData("1e", 1d)]        // :1294-1322 指数の数字は無くてもよい
    [InlineData("1e+", 1d)]
    [InlineData("-0x10", -16d)]   // :301-310 parseInt は符号の後に 0x を受ける
    [InlineData("+0xff", 255d)]
    [InlineData(" 0x1F ", 31d)]
    public void 文字列の数値化_ES3_9_3_1_読める形(string text, double expected) => Assert.Equal(expected, AsOps.ToNumber((object)text));

    [Theory]
    [InlineData("abc")]
    [InlineData("12px")]
    [InlineData("1e-")]   // avmplus core/MathUtils.cpp:1299-1300「e-」で終わる形は読めない
    [InlineData("e5")]
    [InlineData(".")]
    [InlineData("-")]
    [InlineData("1 2")]
    [InlineData("infinity")]
    [InlineData("0x")]    // :313・:450 0x の後に数字がない
    [InlineData("0xG")]
    [InlineData("0x1 2")]
    [InlineData("1,5")]
    public void 文字列の数値化_ES3_9_3_1_読めなければNaN(string text) => Assert.True(double.IsNaN(AsOps.ToNumber((object)text)));

    [Fact]
    public void 文字列の数値化の空白はavmplusのskipSpacesの集合_MathUtils_cpp_32から43()
    {
        // 空白・タブ・改行・U+2000〜U+200B・U+2028・U+2029・U+205F・U+3000。ES3 7.2 の U+00A0（NBSP）は入っていない。
        string text = (char)0x3000 + "12" + (char)0x2028 + (char)0x2029 + (char)0x200B + (char)0x205F + (char)0x000B + (char)0x000C;
        Assert.Equal(12d, AsOps.ToNumber((object)text));
        Assert.True(double.IsNaN(AsOps.ToNumber((object)((char)0x00A0 + "12"))));
        Assert.True(double.IsNaN(AsOps.ToNumber((object)("12" + (char)0x1680))));
        Assert.Equal(0d, AsOps.ToNumber((object)((char)0x3000).ToString()));
    }

    [Fact]
    public void 丸めの手順を移していない2の53乗以上の16進の文字列は未実装の印()
    {
        Assert.Equal(9007199254740991d, AsOps.ToNumber((object)"0x1FFFFFFFFFFFFF"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.ToNumber((object)"0x20000000000000"));
    }

    [Fact]
    public void オブジェクトのToNumberはToPrimitiveの後_ES3_9_3と8_6_2_6()
    {
        // Array の valueOf は自分を返すので toString（join）の結果を数値化する。
        Assert.Equal(0d, AsOps.ToNumber(new AsArray()));
        Assert.Equal(5d, AsOps.ToNumber(AsArray.Of(5d)));
        Assert.True(double.IsNaN(AsOps.ToNumber(AsArray.Of(1d, 2d))));
        // Object の toString は "[object Object]"。
        Assert.True(double.IsNaN(AsOps.ToNumber(new AsObject())));
    }

    [Fact]
    public void ToInt32とToUInt32_ES3_9_5と9_6_は2の32乗の剰余でNaNと無限大は0()
    {
        Assert.Equal(5, AsOps.ToInt32(4294967296d + 5));
        Assert.Equal(-2147483648, AsOps.ToInt32(2147483648d));
        Assert.Equal(-1, AsOps.ToInt32(4294967295d));
        Assert.Equal(4294967295u, AsOps.ToUInt32(-1d));
        Assert.Equal(3, AsOps.ToInt32(3.9));
        Assert.Equal(-3, AsOps.ToInt32(-3.9));
        Assert.Equal(0, AsOps.ToInt32(double.NaN));
        Assert.Equal(0u, AsOps.ToUInt32(double.PositiveInfinity));
        Assert.Equal(12, AsOps.ToInt32((object)"12"));
        Assert.Equal(0, AsOps.ToInt32(U));
        Assert.Equal(0u, AsOps.ToUInt32((object?)null));
        Assert.Equal(1u, AsOps.ToUInt32((object)true));
    }

    [Fact]
    public void ToString_ES3_9_8_nullはnull_undefinedはundefined()
    {
        Assert.Equal("null", AsOps.ToString((object?)null));
        Assert.Equal("undefined", AsOps.ToString(U));
        Assert.Equal("true", AsOps.ToString((object)true));
        Assert.Equal("false", AsOps.ToString(false));
        Assert.Equal("abc", AsOps.ToString((object)"abc"));
        Assert.Equal("7", AsOps.ToString((object)7));
        Assert.Equal("4294967295", AsOps.ToString((object)4294967295u));
        Assert.Equal("-12", AsOps.ToString(-12));
    }

    [Theory]
    [InlineData(0d, "0")]
    [InlineData(-0d, "0")]
    [InlineData(double.NaN, "NaN")]
    [InlineData(double.PositiveInfinity, "Infinity")]
    [InlineData(double.NegativeInfinity, "-Infinity")]
    [InlineData(1d, "1")]
    [InlineData(-1.5, "-1.5")]
    [InlineData(100d, "100")]
    [InlineData(100000d, "100000")]
    [InlineData(1234.5678, "1234.5678")]
    [InlineData(0.5, "0.5")]
    [InlineData(9007199254740992d, "9007199254740992")]
    [InlineData(1e20, "100000000000000000000")]
    [InlineData(123456789012345680000d, "123456789012345680000")]
    [InlineData(1e21, "1e+21")]                     // 9.8.1 手順 6〜9: n > 21 は指数表記
    [InlineData(1.2e21, "1.2e+21")]
    [InlineData(1.7976931348623157e308, "1.7976931348623157e+308")]
    [InlineData(0.000001, "0.000001")]              // 手順 8: -6 < n <= 0
    [InlineData(0.0000001, "1e-7")]                 // 手順 9: n = -6 は指数表記
    [InlineData(1.5e-7, "1.5e-7")]
    [InlineData(1.23e-18, "1.23e-18")]
    [InlineData(5e-324, "5e-324")]
    [InlineData(0.1, "0.1")]
    [InlineData(0.30000000000000004, "0.30000000000000004")] // 最短で往復する桁（k が最小）
    [InlineData(0.3333333333333333, "0.3333333333333333")]
    [InlineData(-123.456e-10, "-1.23456e-8")]
    public void Numberの文字列化_ES3_9_8_1(double value, string expected) => Assert.Equal(expected, AsOps.ToString(value));

    [Fact]
    public void オブジェクトのToStringはToPrimitiveの後()
    {
        Assert.Equal("1,a,", AsOps.ToString(AsArray.Of(1d, "a", null)));
        Assert.Equal("[object Object]", AsOps.ToString(new AsObject()));
        Assert.Equal("[class Array]", AsOps.ToString(AsClass.Of<AsArray>()));
        Assert.Equal("[object PlainThing]", AsOps.ToString(new PlainThing()));
    }

    [Fact]
    public void ToPrimitive_ES3_8_6_2_6_ヒントNumberはvalueOfが先でStringはtoStringが先()
    {
        var thing = new ValueThing();
        Assert.Equal(42d, AsOps.ToNumber(thing));
        Assert.Equal("text", AsOps.ToString(thing));
        // ヒントなし（`+`）は Number。IAsStringHint の型（Date に当たる）は String。
        Assert.Equal(43d, AsOps.Add(thing, 1d));
        Assert.Equal("text1", AsOps.Add(new StringHintThing(), 1d));
    }

    [Fact]
    public void 宣言型への格納_Stringはnullとundefinedがnullでほかは文字列化()
    {
        Assert.Null(AsOps.CoerceString(null));
        Assert.Null(AsOps.CoerceString(U));
        Assert.Equal("5", AsOps.CoerceString(5d));
        Assert.Equal("true", AsOps.CoerceString(true));
        Assert.Equal("", AsOps.CoerceString(""));
        Assert.Null(AsOps.Coerce<string>(U));
        Assert.Equal("1.5", AsOps.Coerce<string>(1.5));
    }

    [Fact]
    public void 宣言型への格納_数値とBooleanは値の変換()
    {
        Assert.Equal(12, AsOps.Coerce<int>("12"));
        Assert.Equal(3, AsOps.Coerce<int>(3.9));
        Assert.Equal(4294967295u, AsOps.Coerce<uint>(-1d));
        Assert.True(double.IsNaN(AsOps.Coerce<double>(U)));
        Assert.Equal(0d, AsOps.Coerce<double>(null));
        Assert.False(AsOps.Coerce<bool>(""));
        Assert.True(AsOps.Coerce<bool>("a"));
        Assert.Equal(12, AsOps.CoerceTo(typeof(int), "12"));
        Assert.Equal(4294967295u, AsOps.CoerceTo(typeof(uint), -1d));
        Assert.Equal(false, AsOps.CoerceTo(typeof(bool), U));
    }

    [Fact]
    public void 宣言型への格納_Objectはundefinedがnullで型なしはundefinedのまま()
    {
        Assert.Null(AsOps.CoerceObject(U));
        Assert.Same(U, AsOps.CoerceAny(U));
        Assert.Same(U, AsOps.Coerce<object>(U));
        // 数値の箱は double にそろえる（設計 §4.2）。
        Assert.IsType<double>(AsOps.CoerceAny(5));
        Assert.IsType<double>(AsOps.CoerceObject(5u));
        Assert.IsType<double>(AsOps.Coerce<object>(5));
    }

    [Fact]
    public void 宣言型への格納_クラス型はnullとundefinedがnullで別の型はTypeError1034()
    {
        var array = new AsArray();
        Assert.Null(AsOps.Coerce<AsArray>(null));
        Assert.Null(AsOps.Coerce<AsArray>(U));
        Assert.Same(array, AsOps.Coerce<AsArray>(array));
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Coerce<AsArray>(new AsObject())).errorID);
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.Coerce<AsArray>("x")).errorID);
        Assert.Null(AsOps.CoerceTo(typeof(AsArray), U));
        Assert.Same(array, AsOps.CoerceTo(typeof(AsArray), array));
        Assert.Equal(1034, Assert.Throws<AsTypeError>(() => AsOps.CoerceTo(typeof(AsArray), 5d)).errorID);
        // 派生の実体は基底の型へ入る。
        Assert.IsType<AsTypeError>(AsOps.Coerce<AsError>(new AsTypeError("m", 1)));
    }

    private sealed class PlainThing;

    private sealed class ValueThing
    {
        public double valueOf() => 42;
        public string toString() => "text";
    }

    private sealed class StringHintThing : IAsStringHint
    {
        public double valueOf() => 42;
        public string toString() => "text";
    }
}
