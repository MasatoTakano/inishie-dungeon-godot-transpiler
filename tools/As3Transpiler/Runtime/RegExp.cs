using System.Text;
using System.Text.RegularExpressions;

namespace As3Transpiler.Runtime;

// RegExp（設計 §4.6）。原作は正規表現リテラル（31 件）を String.split・String.replace へ渡すだけで、RegExp のメンバー（exec・test・
// lastIndex ほか）を使わない（集計 §3）ので、メンバーは置いていない。
//
// 再現する対象は Flash Player（avmplus。正規表現は同梱の PCRE 7.3 の UTF-8 モード: pcre/pcre.h:46-47・core/RegExpObject.cpp:71）。
// 照合は .NET の Regex に任せるが、パターンをそのまま渡さない。PCRE と .NET の両方で意味が同じと言える形だけを受理して、.NET の
// パターンへ写す（RegExpSubset）。受理しない形・フラグは、照合の時点で AsNotImplementedException にする（構築は失敗しない。
// avmplus は PCRE のコンパイルの失敗を例外にしない: core/RegExpObject.cpp:187。原作 Main.as:1773 の `/+/g` は作るだけで照合しない）。
[As3Package("")]
[As3Dynamic]
public sealed class RegExp
{
    private readonly bool _global;
    private readonly string? _unsupported;
    private Regex? _compiled;

    public RegExp(string? pattern = null, string? flags = null)
    {
        __as3_pattern = pattern;
        __as3_flags = flags;
        // フラグの文字（core/RegExpObject.cpp:118-135）: g・i・m・s・x。ほかの文字は読み飛ばす。原作のフラグは g だけ（7 件）なので、
        // i・m・s・x の意味は実装していない。
        foreach (char flag in flags ?? "")
        {
            if (flag == 'g') _global = true;
            else if (flag is 'i' or 'm' or 's' or 'x') _unsupported ??= $"フラグ {flag}";
        }
        if (pattern is null) _unsupported ??= "パターンなしの構築";
        // フラグなしの構築（`new RegExp(s)`）は、パターンの中のエスケープしていない 2 つ目の `/` から後ろをフラグとして読む
        // （`new RegExp(regex.toString())` の形。core/RegExpObject.cpp:89-108。条件は :102）。そのときに照合するパターンを確かめていない。
        else if (flags is null && UnescapedSlashes(pattern) >= 2) _unsupported ??= "フラグなしの構築で、パターンに / が 2 つ以上ある形";
    }

    // ホスト用: 構築のときのパターンとフラグ。
    public string? __as3_pattern { get; }
    public string? __as3_flags { get; }

    private static int UnescapedSlashes(string pattern)
    {
        int count = 0;
        for (int i = 0; i < pattern.Length; i++)
            if (pattern[i] == '/' && (i == 0 || pattern[i - 1] != '\\')) count++;
        return count;
    }

    private Regex Compiled()
    {
        if (_unsupported is not null) throw new AsNotImplementedException($"RegExp の{_unsupported}");
        return _compiled ??= new Regex(RegExpSubset.Translate(__as3_pattern!), RegexOptions.CultureInvariant);
    }

    // 一致の捕捉の数。捕捉のグループが照合に参加しない一致は未実装: avmplus の同梱の PCRE 7.3 の枝は「値の入った最後のグループ」までを
    // 数え、PCRE2 の枝はグループの全部を数える（core/RegExp.cpp:98-128 の :126 と :118）。Flash Player がどちらの枝かを確かめていないので、
    // split に足す捕捉の数と、置換の `$n` の扱いが決まらない。
    private static int CaptureCount(Match match)
    {
        for (int i = 1; i < match.Groups.Count; i++)
            if (!match.Groups[i].Success) throw new AsNotImplementedException("RegExp の、照合に参加しない捕捉のグループのある一致");
        return match.Groups.Count - 1;
    }

    // String.split(RegExp)。avmplus core/RegExpObject.cpp:264-322: 一致ごとに、一致の前の部分と捕捉の値を足し（:303-310）、
    // 最後に残りを足す（:317-319）。空の文字列に一致したときの扱い（:283-292）は、受理するパターンが空の文字列に一致しないので
    // 通らない。limit は原作が渡さないので置いていない。
    internal AsArray Split(string subject)
    {
        var regex = Compiled();
        var parts = new List<object?>();
        int start = 0;
        for (var match = regex.Match(subject, start); match.Success; match = regex.Match(subject, start))
        {
            int captures = CaptureCount(match);
            parts.Add(subject[start..match.Index]);
            for (int i = 1; i <= captures; i++) parts.Add(match.Groups[i].Value);
            start = match.Index + match.Length;
        }
        parts.Add(subject[start..]);
        return AsArray.Of(parts.ToArray());
    }

    // String.replace(RegExp, 文字列)。avmplus core/RegExpObject.cpp:503-618。g のフラグがなければ最初の一致だけ（:606）。
    // 置換の文字列の `$` の並び（:533-592）: `$$` は `$`、`$&` は一致、`` $` `` は一致の前、`$'` は一致の後、`$n`・`$nn` は捕捉
    // （2 桁の番号が捕捉の数を超えるときは 1 桁だけ読む。番号が 0・捕捉の数を超えるときは `$` を文字として出す）。
    // 空の文字列に一致したときの進め方（fixReplaceLastIndex :698-722）は、受理するパターンが空の文字列に一致しないので通らない。
    internal string Replace(string subject, string replacement)
    {
        var regex = Compiled();
        // avmplus は置換の文字列（:534 `while (*ptr)`）と `$'`（:550）を C の文字列として読む（U+0000 で止まる）。その形は移していない。
        if (subject.Contains('\0') || replacement.Contains('\0')) throw new AsNotImplementedException("U+0000 を含む文字列の RegExp の置換");
        var result = new StringBuilder();
        int lastIndex = 0;
        while (lastIndex <= subject.Length)
        {
            var match = regex.Match(subject, lastIndex);
            if (!match.Success) break;
            int captures = CaptureCount(match);
            int end = match.Index + match.Length;
            result.Append(subject, lastIndex, match.Index - lastIndex);
            for (int at = 0; at < replacement.Length;)
            {
                char next = at + 1 < replacement.Length ? replacement[at + 1] : '\0';
                if (replacement[at] != '$') result.Append(replacement[at++]);
                else if (next == '$') { result.Append('$'); at += 2; }
                else if (next == '&') { result.Append(match.Value); at += 2; }
                else if (next == '`') { result.Append(subject, 0, match.Index); at += 2; }
                else if (next == '\'') { result.Append(subject, end, subject.Length - end); at += 2; }
                else if (next is >= '0' and <= '9')
                {
                    int number = next - '0';
                    if (at + 2 < replacement.Length && replacement[at + 2] is >= '0' and <= '9' && 10 * number + (replacement[at + 2] - '0') is var two && two <= captures)
                        number = two;
                    if (number >= 1 && number <= captures)
                    {
                        result.Append(match.Groups[number].Value);
                        // :580 `ptr += (i >= 10) ? 3 : 2`（`$01` は捕捉 1 の後、3 文字目の "1" が文字として残る）。
                        at += number >= 10 ? 3 : 2;
                    }
                    else result.Append(replacement[at++]);
                }
                else result.Append(replacement[at++]);
            }
            lastIndex = end;
            if (!_global) break;
        }
        if (lastIndex < subject.Length) result.Append(subject, lastIndex, subject.Length - lastIndex);
        return result.ToString();
    }
}

// RegExp のパターンのうち、Runtime が受理する形と、.NET のパターンへの写し。受理するのは、原作の正規表現リテラルが使う形だけ:
//
//   選択肢 `a|b`、捕捉のグループ `(…)`、先読み `(?=…)`・`(?!…)`、量指定子 `+`・`{n}`（貪欲。n は 1 以上）、
//   エスケープ `\n`・`\r`・`\/`・`\d`、ほかの文字（構文の文字 `^ $ \ . * + ? ( ) [ ] |` を除く）。
//
// 意味の根拠: ECMA-262 第3版 15.10.2（15.10.2.3 選択肢は左から、15.10.2.5 量指定子は貪欲で後戻りする、15.10.2.8 先読み、
// 15.10.2.10 `\n`・`\r`・同一のエスケープ）。PCRE（Perl の規則）と .NET の Regex も同じ後戻りの照合で、この形の範囲では最初に見つかる
// 一致が同じになる。ES3 と PCRE で扱いが違う点は PCRE に合わせる:
//   - 量指定子の形（`{n}`・`{n,}`・`{n,m}`）でない `{` は文字（avmplus pcre/pcre_compile.cpp:990-1012 is_counted_repeat・:2890-2892・
//     :3785-3786）。ES3 の文法は `{` を文字として許さない。.NET へは `\{` で写す。
//   - `\d` は ASCII の数字だけ（pcre/pcre_exec.cpp:1643-1654。pcre/config.h:218 で SUPPORT_UCP なし）。.NET の `\d` は Unicode の数字に
//     一致するので、`[0-9]` で写す。
// 受理しない形（根拠を確かめていない。照合の時点で未実装）:
//   - `*`・`?`・`{n,}`・`{n,m}`・最短（`+?`）・所有（`++`）の量指定子、文字クラス、`^`・`$`・`.`、`\n` `\r` `\/` `\d` 以外のエスケープ、
//     後方参照、`(?` で始まるほかのグループ（原作にない）。
//   - 量指定子の付いたグループのうち、中に選択肢・グループを持つもの（繰返しの中の捕捉の残り方は ES3〔回ごとに消す。15.10.2.5〕と
//     PCRE で違い、.NET との一致を確かめていない）。先読みへの量指定子。
//   - 空の文字列に一致しうるパターン（空のパターン・空の選択肢・先読みだけの選択肢）。avmplus の split・replace は、空の一致で
//     UTF-8 の 1 文字ぶん進める特別な扱いを持つ（core/RegExpObject.cpp:283-292・:698-722）。それを移していない。
//   - サロゲートの文字（PCRE は UTF-8 の符号位置、.NET は UTF-16 の符号単位で照合する）。
internal static class RegExpSubset
{
    private readonly record struct Part(string Pattern, bool Nullable, bool Plain);

    public static string Translate(string source)
    {
        int at = 0;
        var whole = Disjunction(source, ref at);
        if (at != source.Length) throw Unsupported(source, "対応のない )");
        if (whole.Nullable) throw Unsupported(source, "空の文字列に一致しうるパターン");
        return whole.Pattern;
    }

    private static AsNotImplementedException Unsupported(string source, string what) => new($"RegExp のパターンの形（{what}）: {source}");

    // 選択肢。Plain は「選択肢・グループを持たない」こと（量指定子の付いたグループの中身の条件）。
    private static Part Disjunction(string source, ref int at)
    {
        var first = Alternative(source, ref at);
        if (at >= source.Length || source[at] != '|') return first;
        var pattern = new StringBuilder(first.Pattern);
        bool nullable = first.Nullable;
        while (at < source.Length && source[at] == '|')
        {
            at++;
            var next = Alternative(source, ref at);
            pattern.Append('|').Append(next.Pattern);
            nullable |= next.Nullable;
        }
        return new Part(pattern.ToString(), nullable, Plain: false);
    }

    private static Part Alternative(string source, ref int at)
    {
        var pattern = new StringBuilder();
        bool nullable = true, plain = true, any = false;
        while (at < source.Length && source[at] is not ('|' or ')'))
        {
            var term = Term(source, ref at);
            pattern.Append(term.Pattern);
            nullable &= term.Nullable;
            plain &= term.Plain;
            any = true;
        }
        if (!any) throw Unsupported(source, "空のパターン・空の選択肢");
        return new Part(pattern.ToString(), nullable, plain);
    }

    private static Part Term(string source, ref int at)
    {
        char current = source[at];
        if (current == '(')
        {
            bool lookahead = at + 2 < source.Length && source[at + 1] == '?' && source[at + 2] is '=' or '!';
            if (!lookahead && at + 1 < source.Length && source[at + 1] == '?') throw Unsupported(source, "(? で始まるグループ");
            string open = lookahead ? source.Substring(at, 3) : "(";
            at += open.Length;
            var inner = Disjunction(source, ref at);
            if (at >= source.Length || source[at] != ')') throw Unsupported(source, "閉じていないグループ");
            at++;
            string quantifier = Quantifier(source, ref at);
            if (quantifier.Length != 0 && (lookahead || !inner.Plain || inner.Nullable))
                throw Unsupported(source, "先読み・選択肢やグループを持つグループへの量指定子");
            return new Part(open + inner.Pattern + ")" + quantifier, Nullable: lookahead || inner.Nullable, Plain: false);
        }
        string atom;
        if (current == '\\')
        {
            char escaped = at + 1 < source.Length ? source[at + 1] : '\0';
            atom = escaped switch
            {
                'n' => "\\n",
                'r' => "\\r",
                '/' => "/",
                'd' => "[0-9]",
                _ => throw Unsupported(source, $"エスケープ \\{escaped}"),
            };
            at += 2;
        }
        else
        {
            if (current is '^' or '$' or '.' or '*' or '+' or '?' or '[' or ']' || char.IsSurrogate(current) || current == '{' && CountedRepeat(source, at) > 0)
                throw Unsupported(source, $"文字 {current}");
            atom = Regex.Escape(current.ToString());
            at++;
        }
        return new Part(atom + Quantifier(source, ref at), Nullable: false, Plain: true);
    }

    // 量指定子（なければ空）。受理するのは `+` と `{n}`（n は 1 以上、PCRE の上限の 65535 以下: pcre_compile.cpp:1039-1041）で、後ろに `?`・`+` の付かないもの。
    private static string Quantifier(string source, ref int at)
    {
        if (at >= source.Length) return "";
        string quantifier;
        if (source[at] == '+') quantifier = "+";
        else if (source[at] is '*' or '?') throw Unsupported(source, $"量指定子 {source[at]}");
        else if (source[at] == '{' && CountedRepeat(source, at) is var length and > 0)
        {
            quantifier = source.Substring(at, length);
            if (!int.TryParse(quantifier.AsSpan(1, length - 2), out int count) || count < 1 || count > 65535)
                throw Unsupported(source, $"量指定子 {quantifier}");
        }
        else return "";
        at += quantifier.Length;
        if (at < source.Length && source[at] is '?' or '+') throw Unsupported(source, "最短・所有の量指定子");
        return quantifier;
    }

    // `{` が量指定子の形（`{n}`・`{n,}`・`{n,m}`）ならその長さ、違えば 0（pcre_compile.cpp:990-1012 is_counted_repeat と同じ判定）。
    private static int CountedRepeat(string source, int at)
    {
        int i = at + 1, digits = i;
        while (i < source.Length && char.IsAsciiDigit(source[i])) i++;
        if (i == digits) return 0;
        if (i < source.Length && source[i] == '}') return i - at + 1;
        if (i >= source.Length || source[i] != ',') return 0;
        i++;
        while (i < source.Length && char.IsAsciiDigit(source[i])) i++;
        return i < source.Length && source[i] == '}' ? i - at + 1 : 0;
    }
}
