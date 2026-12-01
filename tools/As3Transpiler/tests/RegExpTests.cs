using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// RegExp と、RegExp を受ける String.split・String.replace（設計 §4.6「RegExp」）。原作が使うのは正規表現リテラル 31 件で、
// 区切りの split（フラグなし 23 件: `\n|\r`・`\r`・`_`・`,|_`・`\/`）と、置換の replace（`g` の 7 件: `(\d)(?=(\d{3})+(?!\d))`・`{user}` ほか）、
// 作るだけで照合しないもの 1 件（Main.as:1773 `/+/g`）。
//
// 再現する対象は Flash Player（avmplus。正規表現は同梱の PCRE 7.3 の UTF-8 モード）。期待値は次から手で決めた。
//  - 手順: avmplus core/StringClass.cpp:149-196（_replace）・:213-232（_split）、core/RegExpObject.cpp:264-322（split）・:503-618（replace）。
//  - パターンの意味: ECMA-262 第3版 15.10.2（選択肢は左から・量指定子は貪欲・先読み）。PCRE と ES3 で扱いが違う点は PCRE:
//    量指定子の形でない `{` は文字（avmplus pcre/pcre_compile.cpp:990-1012 is_counted_repeat・:2890-2892・:3785-3786）、
//    `\d` は ASCII の数字だけ（pcre/pcre_exec.cpp:1643-1654。SUPPORT_UCP なし）。
// Runtime が受けるパターンは、根拠を示せる形（リテラルの文字・`\n` `\r` `\/` `\d`・`|`・捕捉のグループ・先読み・`+`・`{n}`）だけで、
// ほかの形は照合の時点で AsNotImplementedException（構築は失敗しない）。
public sealed class RegExpTests
{
    private static object?[] Elements(AsArray array) => Enumerable.Range(0, (int)array.length).Select(i => array[i]).ToArray();
    private static object?[] Split(string subject, string pattern, string? flags = "") => Elements(AsString.split(subject, new RegExp(pattern, flags)));
    private static string Replace(string subject, string pattern, string? flags, object? replacement) =>
        AsString.replace(subject, new RegExp(pattern, flags), replacement);

    // ---- 構築（avmplus core/RegExpObject.cpp:67-142・:162-203。:187 のコンパイルの失敗を例外にしない）
    [Fact]
    public void 構築はパターンとフラグを持つだけで不正なパターンでも失敗しない()
    {
        // 原作 Main.as:1773 `var _loc4_:RegExp = /+/g;`（繰り返す対象のない量指定子。作るだけで照合しない）。
        var unused = new RegExp("+", "g");
        Assert.Equal(("+", "g"), (unused.__as3_pattern, unused.__as3_flags));
        // PCRE のコンパイルに失敗した RegExp の照合（avmplus では一致なしになる: pcre/pcre_exec.cpp:4641-4642）は移していないので未実装。
        Assert.Throws<AsNotImplementedException>(() => AsString.replace("a+b", unused, "_"));
        Assert.Throws<AsNotImplementedException>(() => AsString.split("a+b", unused));
    }

    // ---- split（原作の 5 種のパターン。フラグなし）
    [Theory]
    [InlineData("a\nb\rc", @"\n|\r", new[] { "a", "b", "c" })]
    [InlineData("a\r\nb", @"\n|\r", new[] { "a", "", "b" })]       // CRLF は2つの区切り
    [InlineData("abc", @"\r", new[] { "abc" })]                     // 一致なしは全体1つ
    [InlineData("a\rb\r", @"\r", new[] { "a", "b", "" })]           // 末尾の区切りの後は空の文字列（RegExpObject.cpp:317-319 の残り）
    [InlineData("\ra", @"\r", new[] { "", "a" })]
    [InlineData("あ\rい", @"\r", new[] { "あ", "い" })]
    [InlineData("1_2_3", "_", new[] { "1", "2", "3" })]
    [InlineData("1,2_3", ",|_", new[] { "1", "2", "3" })]
    [InlineData("a/b/c", @"\/", new[] { "a", "b", "c" })]
    public void splitは一致ごとに区切り残りを最後に足す_RegExpObject_cpp_264から322(string subject, string pattern, string[] expected) =>
        Assert.Equal(expected, Split(subject, pattern));

    [Fact]
    public void splitの空の文字列は照合せずに空の文字列1つ_StringClass_cpp_220から225()
    {
        Assert.Equal(new object?[] { "" }, Split("", @"\r"));
        // RegExp の照合より前に決まるので、Runtime が受けない形のパターンでも同じ。
        Assert.Equal(new object?[] { "" }, Split("", "+"));
    }

    [Fact]
    public void splitは捕捉のグループの値を区切りの位置へ足しgのフラグは結果を変えない()
    {
        // RegExpObject.cpp:303-310: 一致の前の部分 → 捕捉 1.. の順に足す。
        Assert.Equal(new object?[] { "a", "1", "b", "2", "", "2", "c" }, Split("a1b22c", @"(\d)"));
        Assert.Equal(new object?[] { "a", "b" }, Split("a_b", "_", "g"));
        // 動的な受け手（`*` に入った文字列）からも同じ入口へ回る。
        Assert.Equal(new object?[] { "x", "y" }, Elements((AsArray)AsOps.Call("x\ry", "split", new RegExp(@"\r", ""))!));
    }

    // ---- replace（原作: BankDialog.as:75-76 の桁区切り、Npc.as:1568-1588 の埋込み）
    [Theory]
    [InlineData("1234567", "1,234,567")]
    [InlineData("12345678", "12,345,678")]
    [InlineData("1234", "1,234")]
    [InlineData("123", "123")]
    [InlineData("0", "0")]
    [InlineData("", "")]
    [InlineData("-1234567", "-1,234,567")]
    public void 桁区切りの置換_BankDialog_as_75(string subject, string expected) =>
        Assert.Equal(expected, Replace(subject, @"(\d)(?=(\d{3})+(?!\d))", "g", "$1,"));

    [Fact]
    public void 先読みの中の捕捉は成功した先読みの値を保つ_ES3_15_10_2_8()
    {
        // "1234567": 位置 0 の "1" は先読みが "234"・"567" と進んで末尾（捕捉 2 は最後の回の "567"）。位置 1・2 は先読みが失敗。
        // 位置 3 の "4" は先読みが "567"。
        Assert.Equal("1[567]234[567]567", Replace("1234567", @"(\d)(?=(\d{3})+(?!\d))", "g", "$1[$2]"));
    }

    [Fact]
    public void 量指定子の形でない波括弧は文字_pcre_compile_cpp_990から1012()
    {
        // 原作 Npc.as:1568 `/{user}/g`。ES3 の文法では `{` は文字にできないが、Flash Player（PCRE）は文字として読む。
        Assert.Equal("こんにちは太郎さん、太郎", Replace("こんにちは{user}さん、{user}", "{user}", "g", "太郎"));
        Assert.Equal("100G で {item} を売る", Replace("{cost} で {item} を売る", "{cost}", "g", "100G"));
        // 量指定子の形（{n}）は回数。
        Assert.Equal("xa", Replace("aaa", "a{2}", "g", "x"));
        Assert.Equal("x", Replace("a{b}", "a{b}", "g", "x"));
    }

    [Fact]
    public void gのフラグがなければ最初の一致だけを置き換える_RegExpObject_cpp_606()
    {
        Assert.Equal("a-b_c", Replace("a_b_c", "_", "", "-"));
        Assert.Equal("a-b-c", Replace("a_b_c", "_", "g", "-"));
        Assert.Equal("abc", Replace("abc", "_", "g", "-"));
        // フラグの文字のうち g・i・m・s・x 以外は読み飛ばす（RegExpObject.cpp:118-135）。
        Assert.Equal("a-b-c", Replace("a_b_c", "_", "gz", "-"));
    }

    [Fact]
    public void 数字はASCIIの数字だけ_pcre_exec_cpp_1643から1654()
    {
        // 全角の数字（U+FF11）は \d に一致しない。
        Assert.Equal("１x", Replace("１2", @"\d", "g", "x"));
    }

    // ---- 置換の文字列の $ の展開（RegExpObject.cpp:533-592）
    [Fact]
    public void 置換の文字列のドルの並びを展開する_RegExpObject_cpp_533から592()
    {
        // 捕捉は 1 つ。$$ は $、$& は一致、$` は一致の前、$' は一致の後、$1 は捕捉。
        Assert.Equal("a[$|b|a|c|b]c", Replace("abc", "(b)", "g", "[$$|$&|$`|$'|$1]"));
        // 捕捉の数を超える番号・$0 は、$ を文字として出す（続く数字もそのまま）。
        Assert.Equal("a[$2|$0]c", Replace("abc", "(b)", "g", "[$2|$0]"));
        // 2 桁: 2 桁の番号が捕捉の数を超えるときは 1 桁だけ読む（$10 → 捕捉 1 と "0"）。2 桁の番号が捕捉の数以下で 10 未満のとき
        // （$01）は、捕捉を出した後 2 文字だけ進む（3 文字目の数字は文字として残る。:580 の `ptr += (i >= 10) ? 3 : 2`）。
        Assert.Equal("a[b0|b1]c", Replace("abc", "(b)", "g", "[$10|$01]"));
        // 末尾の $・ほかの文字の前の $ は文字。
        Assert.Equal("a[$x|$]c", Replace("abc", "b", "g", "[$x|$]"));
        // 置換の値は文字列へ変換する（StringClass.cpp:158 の core->string）。
        Assert.Equal("a5c", Replace("abc", "b", "g", 5));
        Assert.Equal("anullc", Replace("abc", "b", "g", null));
        Assert.Equal("aundefinedc", Replace("abc", "b", "g", AsUndefined.Value));
    }

    // ---- String のパターンの replace（StringClass.cpp:170-195: 最初の出現だけ。$ は展開しない）
    [Fact]
    public void 文字列のパターンのreplaceは最初の出現だけを置き換えドルを展開しない_StringClass_cpp_170から195()
    {
        Assert.Equal("a-b.c", AsString.replace("a.b.c", ".", "-"));
        Assert.Equal("abc", AsString.replace("abc", "x", "-"));
        Assert.Equal("a$&c", AsString.replace("abc", "b", "$&"));
        Assert.Equal("-abc", AsString.replace("abc", "", "-"));
        // パターンは文字列へ変換する（数値の 1 → "1"）。動的な受け手からも同じ入口へ回る。
        Assert.Equal("a_b", AsString.replace("a1b", 1d, "_"));
        Assert.Equal("a_b", AsOps.Call("a1b", "replace", "1", "_"));
    }

    // ---- Runtime が受けない形（根拠を確かめていない。照合の時点で未実装）
    [Theory]
    [InlineData("a*")]              // `*`・`?`（原作にない）
    [InlineData("a?")]
    [InlineData("a+?")]             // 最短の量指定子
    [InlineData("a++")]             // PCRE の所有の量指定子
    [InlineData("a{2,}")]
    [InlineData("a{2,3}")]
    [InlineData("a{0}")]
    [InlineData("[ab]")]            // 文字クラス
    [InlineData("^a")]
    [InlineData("a$")]
    [InlineData("a.")]
    [InlineData(@"\w")]
    [InlineData(@"\s")]
    [InlineData(@"\b")]
    [InlineData(@"(a)\1")]          // 後方参照
    [InlineData("(?:a)")]           // 捕捉しないグループ
    [InlineData("(a|b)+")]          // 選択肢を持つグループの繰返し（捕捉の残り方が実装で違いうる）
    [InlineData("((a)b)+")]         // 入れ子のグループの繰返し
    [InlineData("(?=a)")]           // 空の文字列に一致しうるパターン
    [InlineData("(?=a)+")]          // 先読みへの量指定子
    [InlineData("a|")]              // 空の選択肢
    [InlineData("")]                // 空のパターン
    [InlineData("(a")]
    [InlineData("a)")]
    [InlineData("{2}")]             // 繰り返す対象のない量指定子
    public void 根拠を確かめていないパターンの形は照合の時点で未実装(string pattern)
    {
        var expression = new RegExp(pattern, "g");
        Assert.Throws<AsNotImplementedException>(() => AsString.replace("ab", expression, "x"));
        Assert.Throws<AsNotImplementedException>(() => AsString.split("ab", expression));
    }

    [Fact]
    public void 根拠を確かめていないフラグと呼び方は未実装()
    {
        // i・m・s・x のフラグ（原作は g だけ）。
        foreach (var flags in new[] { "i", "gi", "m", "s", "x" })
            Assert.Throws<AsNotImplementedException>(() => Replace("a_b", "_", flags, "-"));
        // 関数の置換（原作にない）。
        Assert.Throws<AsNotImplementedException>(() => Replace("a_b", "_", "g", new AsFunction((_, _) => "-")));
        Assert.Throws<AsNotImplementedException>(() => AsString.replace("a_b", "_", new AsFunction((_, _) => "-")));
        // パターンなしの構築と、フラグなしの構築でパターンにエスケープしていない `/` が 2 つ以上あるもの（原作にない。パターンの中の 2 つ目の `/` から
        // 後ろをフラグとして読む: RegExpObject.cpp:89-108）。
        Assert.Throws<AsNotImplementedException>(() => AsString.replace("a_b", new RegExp(), "-"));
        Assert.Throws<AsNotImplementedException>(() => AsString.replace("a/b/g", new RegExp("a/b/g"), "-"));
        // フラグなしの構築でも、エスケープしていない `/` が 2 つ未満なら、フラグのない RegExp と同じ（:102 の条件）。
        Assert.Equal("a-b_c", AsString.replace("a_b_c", new RegExp("_"), "-"));
        Assert.Equal(new object?[] { "a", "b" }, Elements(AsString.split("a/b", new RegExp("/"))));
        // 照合に参加しない捕捉のグループのある一致（同梱の PCRE 7.3 の枝と PCRE2 の枝で、捕捉の数の数え方が違う: core/RegExp.cpp:98-128）。
        Assert.Throws<AsNotImplementedException>(() => Replace("b", "(a)|b", "g", "[$1]"));
        Assert.Throws<AsNotImplementedException>(() => Split("xby", "(a)|b"));
        // U+0000 を含む文字列の置換（avmplus は置換の文字列と $' を C の文字列として読む: RegExpObject.cpp:534・:550）。
        Assert.Throws<AsNotImplementedException>(() => Replace("a\0_b", "_", "g", "-"));
        Assert.Throws<AsNotImplementedException>(() => Replace("a_b", "_", "g", "-\0"));
    }
}
