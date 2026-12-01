using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// String・Number・Boolean のメンバー（AsString・AsNumber・AsBoolean）、Math（AsMath）、最上位の関数（AsGlobal）。
// 期待値は ECMA-262 第3版の節と、Flash Player に固有の点は Ruffle f442d833 の行から手で作った（各テストのコメント）。
public sealed class RuntimeBuiltinTests
{
    // ---- String
    [Fact]
    public void Stringのlengthは符号単位の数()
    {
        Assert.Equal(0, AsString.length(""));
        Assert.Equal(2, AsString.length("あい"));
        Assert.Equal(2, AsString.length("𝄞")); // サロゲートの対は 2
        Assert.Equal(3d, AsOps.Get("abc", "length"));     // 動的な受け手は同じメソッドへ回る（契約 4）
    }

    // ES3 15.5.4.7。位置は [0, 長さ] へ切り詰める（Ruffle string.rs:131-150・:567-575）。
    [Theory]
    [InlineData("abcabc", "c", 0d, 2)]
    [InlineData("abcabc", "c", 3d, 5)]
    [InlineData("abcabc", "c", 6d, -1)]
    [InlineData("abc", "z", 0d, -1)]
    [InlineData("abc", "", 0d, 0)]
    [InlineData("abc", "", 5d, 3)]
    [InlineData("abc", "a", -5d, 0)]
    [InlineData("abc", "a", double.NaN, 0)]
    [InlineData("abc", "c", double.PositiveInfinity, -1)]
    [InlineData("abc", "bc", 1.9, 1)]
    public void StringのindexOfは符号単位の一致を位置から探す(string value, string pattern, double start, int expected) =>
        Assert.Equal(expected, AsString.indexOf(value, pattern, start));

    [Fact]
    public void StringのindexOfは位置を省くと先頭からでnullのpatternは負一()
    {
        Assert.Equal(1, AsString.indexOf("abc", "b"));
        Assert.Equal(-1, AsString.indexOf("null", null)); // string.rs:138-140
        Assert.Equal(2d, AsOps.Call("abc", "indexOf", "c"));
    }

    // ES3 15.5.4.14（区切りが文字列）。空の区切りは1文字ずつ。空の文字列を空の区切りで分けると [""]（Ruffle string.rs:442-454 の
    // Flash Player に合わせた枝）。
    [Theory]
    [InlineData("a,b,,c", ",", new[] { "a", "b", "", "c" })]
    [InlineData("abc", ",", new[] { "abc" })]
    [InlineData("", ",", new[] { "" })]
    [InlineData("a,", ",", new[] { "a", "" })]
    [InlineData("abc", "", new[] { "a", "b", "c" })]
    [InlineData("", "", new[] { "" })]
    [InlineData("a::b", "::", new[] { "a", "b" })]
    public void Stringのsplitは文字列の区切りで分けたArrayを返す(string value, string delimiter, string[] expected)
    {
        var result = AsString.split(value, delimiter);
        Assert.Equal(expected, Enumerable.Range(0, (int)result.length).Select(i => result[i]));
    }

    [Fact]
    public void Stringのsplitは区切りを文字列へ変換しundefinedの区切りは文字列のundefined_StringClass_cpp_235()
    {
        var result = AsString.split("a1b", 1d); // ToString(1) = "1"
        Assert.Equal(new object?[] { "a", "b" }, new[] { result[0], result[1] });
        Assert.Equal(2u, ((AsArray)AsOps.Call("x,y", "split", ",")!).length);
        // avmplus core/StringClass.cpp:235 `core->string(delimAtom)`: undefined の区切りは文字列 "undefined"（ES3 15.5.4.14 の「文字列全体1つ」と違う）。
        var parts = AsString.split("aundefinedb", AsUndefined.Value);
        Assert.Equal((2u, "a", "b"), (parts.length, parts[0], parts[1]));
        Assert.Equal(1u, AsString.split("a,b", AsUndefined.Value).length);
        // 空の文字列は、区切りを見る前に [""]（:220-225）。RegExp の区切りは RegExpTests。
        Assert.Equal((1u, ""), (AsString.split("", AsUndefined.Value).length, AsString.split("", AsUndefined.Value)[0]));
    }

    // ES3 B.2.3。start が負なら末尾から数える。len を省くと末尾まで。
    [Theory]
    [InlineData("abcdef", 2d, 2147483647d, "cdef")]
    [InlineData("abcdef", 2d, 3d, "cde")]
    [InlineData("abcdef", -2d, 2147483647d, "ef")]
    [InlineData("abcdef", -10d, 2147483647d, "abcdef")]
    [InlineData("abcdef", 2d, 100d, "cdef")]
    [InlineData("abcdef", 10d, 2147483647d, "")]
    [InlineData("abcdef", 1d, 0d, "")]
    [InlineData("abcdef", 1d, double.NaN, "")]
    [InlineData("abcdef", double.NaN, 2d, "ab")]
    [InlineData("abcdef", 1.9, 2.9, "bc")]
    // len が負のときは Flash Player に固有（Ruffle string.rs:483-497: -1 以下は「長さ + len」を長さとして読む）。
    [InlineData("abcdef", 1d, -2d, "bcde")]
    [InlineData("abcdef", 4d, -2d, "")]
    [InlineData("abcdef", 0d, -6d, "")]
    [InlineData("abcdef", 1d, -0.5, "")]
    [InlineData("abcdef", 1d, double.NegativeInfinity, "")]
    public void Stringのsubstrは位置と長さで切り出す(string value, double start, double len, string expected) =>
        Assert.Equal(expected, AsString.substr(value, start, len));

    // 原作 BankDialog.as:102 `("00000000" + param1.toString()).substr(-param2)`。
    [Fact]
    public void Stringのsubstrは原作の桁揃えの形で末尾の桁を返す()
    {
        Assert.Equal("00000123", AsString.substr("00000000" + AsNumber.toString(123), -8));
        Assert.Equal("bc", AsOps.Call("abc", "substr", 1d, 5d));
    }

    // ES3 15.5.4.15。両端を [0, 長さ] へ切り詰め、逆なら入れ替える。
    [Theory]
    [InlineData("abcdef", 1d, 3d, "bc")]
    [InlineData("abcdef", 3d, 1d, "bc")]
    [InlineData("abcdef", 2d, 2147483647d, "cdef")]
    [InlineData("abcdef", -1d, 2d, "ab")]
    [InlineData("abcdef", double.NaN, 2d, "ab")]
    [InlineData("abcdef", 0d, 100d, "abcdef")]
    [InlineData("abcdef", 4d, 4d, "")]
    public void Stringのsubstringは両端で切り出す(string value, double start, double end, string expected) =>
        Assert.Equal(expected, AsString.substring(value, start, end));

    [Fact]
    public void StringのtoStringは自分自身()
    {
        // replace は RegExpTests。
        Assert.Equal("abc", AsString.toString("abc"));
    }

    // ---- Number・Boolean
    // ES3 15.7.4.2（基数 10 は ToString）・15.6.4.2。
    [Fact]
    public void 数値と真偽値のtoStringはToStringと同じ()
    {
        Assert.Equal("123", AsNumber.toString(123));
        Assert.Equal("1.5", AsNumber.toString(1.5));
        Assert.Equal("NaN", AsNumber.toString(double.NaN));
        Assert.Equal("123", AsOps.Call(123, "toString")); // int の箱の受け手（原作 BankDialog.as:102）
        Assert.Equal("true", AsBoolean.toString(true));
        Assert.Equal("false", AsOps.Call(false, "toString"));
    }

    // ---- Math
    // ES3 15.8.1.6・15.8.2.9・15.8.2.17。
    [Fact]
    public void MathのPIとfloorとsqrt()
    {
        Assert.Equal(3.141592653589793, AsMath.PI);
        Assert.Equal(-2d, AsMath.floor(-1.5));
        Assert.Equal(1d, AsMath.floor(1.9));
        Assert.True(double.IsNaN(AsMath.floor(double.NaN)));
        Assert.Equal(3d, AsMath.sqrt(9));
        Assert.True(double.IsNaN(AsMath.sqrt(-1)));
    }

    // ES3 15.8.2.11: どちらかが NaN なら NaN。+0 は -0 より大きい。
    [Fact]
    public void MathのmaxはNaNを伝え正の零を負の零より大きいとする()
    {
        Assert.Equal(2d, AsMath.max(1, 2));
        Assert.Equal(2d, AsMath.max(2, 1));
        Assert.Equal(-1d, AsMath.max(-1, double.NegativeInfinity));
        Assert.True(double.IsNaN(AsMath.max(double.NaN, 1)));
        Assert.True(double.IsNaN(AsMath.max(1, double.NaN)));
        Assert.True(double.IsPositiveInfinity(1 / AsMath.max(-0d, 0d)));
        Assert.True(double.IsPositiveInfinity(1 / AsMath.max(0d, -0d)));
        Assert.True(double.IsNegativeInfinity(1 / AsMath.max(-0d, -0d)));
    }

    // ES3 15.8.2.13 の特例（IEEE 754 の pow と違う所）と、Flash Player に固有の -∞ の偶数乗（Ruffle math.rs:112-146）。
    [Fact]
    public void Mathのpowは特例でNaNを返しほかは通常の累乗()
    {
        Assert.Equal(1024d, AsMath.pow(2, 10));
        Assert.Equal(0.25, AsMath.pow(2, -2));
        Assert.Equal(1d, AsMath.pow(double.NaN, 0));               // y が ±0 なら、x が NaN でも 1
        Assert.True(double.IsNaN(AsMath.pow(2, double.NaN)));
        Assert.True(double.IsNaN(AsMath.pow(1, double.NaN)));       // IEEE 754 は 1
        Assert.True(double.IsNaN(AsMath.pow(1, double.PositiveInfinity)));
        Assert.True(double.IsNaN(AsMath.pow(-1, double.NegativeInfinity)));
        Assert.True(double.IsNegativeInfinity(1 / AsMath.pow(double.NegativeInfinity, -3))); // 負の奇数の整数は -0
        Assert.True(double.IsNegativeInfinity(1 / AsMath.pow(double.NegativeInfinity, -2))); // Flash Player は負の偶数の整数も -0
        Assert.True(double.IsPositiveInfinity(AsMath.pow(double.NegativeInfinity, 2)));
        Assert.Throws<AsNotImplementedException>(() => AsMath.pow(double.NegativeInfinity, -2.5));
    }

    // Math.random の手順（avmplus）と種の口は EnvironmentPortTests（Godot での起動の設計 §4.2）。ここは環境ごとの列であることだけ。
    [Fact]
    public void Mathのrandomの列は環境ごと()
    {
        var first = new FlashEnvironment { RandomSeed = 7 };
        var second = new FlashEnvironment { RandomSeed = 7 };
        double a = AsMath.random(first);
        Assert.NotEqual(a, AsMath.random(first));
        Assert.Equal(a, AsMath.random(second));
        Assert.InRange(a, 0, 1 - 1d / 2147483648);
    }

    // ---- 最上位の関数と定数
    [Fact]
    public void 最上位の定数はNaNとundefined()
    {
        Assert.True(double.IsNaN(AsGlobal.NaN));
        Assert.Same(AsUndefined.Value, AsGlobal.undefined);
    }

    // ActionScript 3.0 Reference の trace: 複数の式は空白で区切る。
    [Fact]
    public void traceは引数を文字列にして空白でつなぎ環境の口へ渡す()
    {
        var environment = new FlashEnvironment();
        AsGlobal.trace(environment, "口なしは捨てる");
        var lines = new List<string>();
        environment.Trace = lines.Add;
        AsGlobal.trace(environment, "a", 1, null, AsUndefined.Value, 1.5, true);
        AsGlobal.trace(environment);
        // 単独の null は、null の引数 1 個（plan §3 の契約 12。C# は `f(null)` を配列そのものの null に束縛する）。
        AsGlobal.trace(environment, null);
        Assert.Equal(new[] { "a 1 null undefined 1.5 true", "", "null" }, lines);
    }

    [Fact]
    public void getTimerは環境の時計の口の値を返し口が未設定なら未実装()
    {
        var environment = new FlashEnvironment();
        Assert.Throws<AsNotImplementedException>(() => AsGlobal.getTimer(environment));
        environment.Timer = () => 1234;
        Assert.Equal(1234, AsGlobal.getTimer(environment));
    }

    // Ruffle f442d833 core/src/avm2/globals/flash/utils.rs:97-117: UTF-8 のバイトごと。英数字はそのまま、ほかは %XX（大文字）。NUL で止まる。
    [Theory]
    [InlineData("aZ09", "aZ09")]
    [InlineData("a b", "a%20b")]
    [InlineData("a_b-c.d~", "a%5Fb%2Dc%2Ed%7E")]
    [InlineData("あ", "%E3%81%82")]
    [InlineData("𝄞", "%F0%9D%84%9E")]
    [InlineData("a\0b", "a")]
    [InlineData("", "")]
    public void escapeMultiByteはUTF8のバイトを英数字以外パーセント符号化する(string value, string expected) =>
        Assert.Equal(expected, AsGlobal.escapeMultiByte(value));

    // null の引数の結果は確かめていない（Ruffle f442d833 utils.rs:97-117 は文字列へ変換して "null" を符号化する。Flash Player は未確認）。
    [Fact]
    public void escapeMultiByteのnullは未実装() => Assert.Throws<AsNotImplementedException>(() => AsGlobal.escapeMultiByte(null!));

    [Fact]
    public void navigateToURLは未実装の印() =>
        Assert.Throws<AsNotImplementedException>(() => AsGlobal.navigateToURL(new FlashEnvironment(), new URLRequest("http://example.invalid/")));
}
