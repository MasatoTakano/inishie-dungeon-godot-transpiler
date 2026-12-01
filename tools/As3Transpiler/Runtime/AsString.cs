namespace As3Transpiler.Runtime;

// String のメンバー（plan §3 の契約 4: 静的な `名前(受け手, 引数…)`。動的な受け手は AsOps が同じメソッドへ回す）。
// AS3 でプロパティに当たるもの（length）には [As3Property] を付ける（読むと値。印のないものは、読むと関数値）。
// 置くのは原作が使うメンバーと引数の数だけ（集計 §3: indexOf 1・2、length、replace 2、split 1、substr 1・2、substring 1・2）。
// 規則の根拠は ECMA-262 第3版 15.5.4 と、Flash Player に固有の点の補助に avmplus core/StringClass.cpp・Ruffle f442d833
// core/src/avm2/globals/string.rs。
// 位置と長さは UTF-16 の符号単位、比較は符号単位の一致。
public static class AsString
{
    [As3Property]
    public static int length(string value) => value.Length;

    // 15.5.4.2。
    public static string toString(string value) => value;

    // 15.5.4.7。startIndex は [0, 長さ] へ切り詰める（string.rs:131-150・:567-575 string_index）。null の pattern は -1（同 :138-140）。
    public static int indexOf(string value, string? pattern, double startIndex = 0) =>
        pattern is null ? -1 : value.IndexOf(pattern, Index(startIndex, value.Length), StringComparison.Ordinal);

    // 15.5.4.14。手順は avmplus core/StringClass.cpp:213-267 _split。原作は引数 1 個でしか呼ばないので、limit は置いていない。
    //  - 空の文字列は、区切りを見る前に [""]（:220-225。空の区切りでも [""]。ES3 の [] と違う）。
    //  - RegExp の区切りは RegExp の split（:228-232。RegExp.cs）。
    //  - ほかの区切りは文字列へ変換する（:235 `core->string(delimAtom)`。undefined の区切りは文字列 "undefined"。ES3 15.5.4.14 は
    //    「文字列全体1つ」だが、avmplus に合わせる）。空の区切りは1文字ずつ（:241-250）、ほかは出現ごとに分ける（:254-265）。
    [As3PartialStub("RegExp の区切りのうち、受理しない形のパターン・フラグ（設計 §4.6 の一覧）")]
    [As3PartialStub("RegExp の区切りで、照合に参加しない捕捉のグループのある一致")]
    public static AsArray split(string value, object? delimiter)
    {
        if (value.Length == 0) return AsArray.Of("");
        if (delimiter is RegExp pattern) return pattern.Split(value);
        string separator = AsOps.ToString(delimiter);
        if (separator.Length == 0) return AsArray.Of(value.Select(unit => (object?)unit.ToString()).ToArray());
        return AsArray.Of(value.Split(separator, StringSplitOptions.None).Cast<object?>().ToArray());
    }

    // B.2.3 substr。start が -1 以下なら末尾から数える。len が負のときは Flash Player に固有の扱い（string.rs:465-505:
    // -1 以下は「長さ + len」を長さとして読み、その値 + start が長さ以上なら空）。
    public static string substr(string value, double start, double len = 2147483647)
    {
        int from = WrappingIndex(start, value.Length);
        len = double.IsNaN(len) ? 0 : Math.Min(len, 2147483647);
        if (len < 0)
        {
            if (double.IsNegativeInfinity(len)) len = 0;
            else if (len <= -1)
            {
                double wrapped = value.Length + len;
                if (Saturate(wrapped) + from >= value.Length) return "";
                len = wrapped;
            }
            else len = 0;
        }
        int to = (int)Math.Min(value.Length, from + (long)Saturate(len));
        return value.Substring(from, to - from);
    }

    // 15.5.4.15。両端を [0, 長さ] へ切り詰め、逆なら入れ替える（string.rs:508-529）。
    public static string substring(string value, double start, double end = 2147483647)
    {
        int from = Index(start, value.Length), to = Index(end, value.Length);
        if (to < from) (from, to) = (to, from);
        return value.Substring(from, to - from);
    }

    // 15.5.4.11。手順は avmplus core/StringClass.cpp:149-196 _replace。原作の 7 件は、どれも RegExp の pattern と文字列の置換
    // （BankDialog.as:75-76・Npc.as:1568-1588）。
    //  - 置換の値は、関数でなければ文字列へ変換する（:152-159）。関数の置換は原作になく、実装していない。
    //  - RegExp の pattern は RegExp の replace（:160-168。RegExp.cs）。
    //  - ほかの pattern は文字列へ変換し、最初の出現だけを置換の文字列に置き換える（:170-195。`$` の並びは展開しない）。
    [As3PartialStub("関数の置換")]
    [As3PartialStub("RegExp のパターンのうち、受理しない形のパターン・フラグ（設計 §4.6 の一覧）")]
    [As3PartialStub("RegExp のパターンで、照合に参加しない捕捉のグループのある一致")]
    [As3PartialStub("U+0000 を含む文字列の RegExp の置換")]
    public static string replace(string value, object? pattern, object? replacement)
    {
        if (replacement is AsFunction) throw new AsNotImplementedException("String.replace の関数の置換");
        string text = AsOps.ToString(replacement);
        if (pattern is RegExp expression) return expression.Replace(value, text);
        string search = AsOps.ToString(pattern);
        int index = value.IndexOf(search, StringComparison.Ordinal);
        return index < 0 ? value : string.Concat(value.AsSpan(0, index), text, value.AsSpan(index + search.Length));
    }

    // string.rs:567-575 string_index: +∞ は長さ、負は 0、ほかは 0 方向へ切り捨てて長さまで（NaN は 0）。
    private static int Index(double index, int length) =>
        double.IsPositiveInfinity(index) ? length : index < 0 ? 0 : (int)Math.Min(Saturate(index), length);

    // string.rs:580-593 string_wrapping_index: -1 以下は末尾から（-∞ は 0）、ほかは string_index と同じ。
    private static int WrappingIndex(double index, int length)
    {
        if (index <= -1) return double.IsNegativeInfinity(index) ? 0 : (int)Math.Max(0, length - Math.Min(-Math.Truncate(index), length));
        return double.IsPositiveInfinity(index) ? length : (int)Math.Min(Saturate(index), length);
    }

    // Rust の `as usize`（0 方向へ切り捨て。負と NaN は 0。上は飽和）。長さとの比較にしか使わないので、上は int.MaxValue で足りる。
    private static int Saturate(double value) => double.IsNaN(value) || value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;
}

// Boolean のメンバー（契約 4）。原作に使用はない（集計 §3）。動的な受け手の toString の回し先として置く（ECMA-262 第3版 15.6.4.2）。
public static class AsBoolean
{
    public static string toString(bool value) => value ? "true" : "false";
}
