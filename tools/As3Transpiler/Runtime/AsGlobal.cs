using System.Text;

namespace As3Transpiler.Runtime;

// AS3 の Math。C# の名前が AS3 の単純名と違う（System.Math と重なり、Runtime の中の `Math.` の参照がすべてこの型へ向くため）。
// AS3 の名前は印の Name。置くのは原作が使うメンバーだけ（集計 §3: PI・floor・max 2・pow・random・sqrt）。
// 規則の根拠は ECMA-262 第3版 15.8 と、補助に Ruffle f442d833 core/src/avm2/globals/math.rs。
[As3Package("", Name = "Math")]
public static class AsMath
{
    public const double PI = Math.PI;

    // 15.8.2.9・15.8.2.17（IEEE 754 の演算そのもの。math.rs:25-35 も f64 の floor・sqrt）。
    public static double floor(double x) => Math.Floor(x);
    public static double sqrt(double x) => Math.Sqrt(x);

    // 15.8.2.11。どちらかが NaN なら NaN。+0 は -0 より大きい（math.rs:78-93 の total_cmp）。原作は引数 2 個でしか呼ばない。
    public static double max(double a, double b)
    {
        if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
        if (a == 0 && b == 0) return double.IsNegative(a) ? b : a;
        return a > b ? a : b;
    }

    // 15.8.2.13。IEEE 754 の pow と違う点（math.rs:112-146）: y が NaN なら NaN（x が 1 でも）。|x| が 1 で y が ±∞ なら NaN。
    // x が -∞ で y が負の偶数の整数なら -0（Flash Player の結果。同 :133-136。ES3 は +0）。x が -∞ で y が負の整数でない有限の数の
    // ときは、Ruffle が y を整数へ切り捨てて偶奇を見ていて（同 :134 の to_i64）、Flash Player の結果か Ruffle の粗さかを
    // 確かめられないので未実装にする。
    // ほかは .NET の Math.Pow。ES3 は結果を「実装依存の近似」とするので、最下位の桁が Flash Player と一致するかは確かめていない。
    [As3PartialStub("x が -Infinity で y が負の整数でない有限の数")]
    public static double pow(double x, double y)
    {
        if (double.IsNaN(y)) return double.NaN;
        if (Math.Abs(x) == 1 && double.IsInfinity(y)) return double.NaN;
        if (double.IsNegativeInfinity(x) && y < 0 && double.IsFinite(y))
        {
            if (y != Math.Truncate(y)) throw new AsNotImplementedException("Math.pow(-Infinity, 負の整数でない数)");
            if (y % 2 == 0) return -0d;
        }
        return Math.Pow(x, y);
    }

    // 15.8.2.14。avmplus の手順（AvmRandom.cs）で、種は環境の口（FlashEnvironment.RandomSeed。ホストが決める。R4）。環境ごとに 1 つの列。
    [As3PartialStub("乱数の種（FlashEnvironment.RandomSeed）が未設定か 0 のとき")]
    public static double random(FlashEnvironment environment) => environment.NextRandom();
}

// 最上位の関数と定数（plan §3 の契約 5）。パッケージの関数（flash.utils.getTimer・flash.utils.escapeMultiByte・
// flash.net.navigateToURL）もここに置く。置くのは原作が使うものだけ（集計 §4: NaN・undefined・trace 0・1・getTimer・
// escapeMultiByte・navigateToURL 1）。最初の引数が FlashEnvironment のものには、生成器が環境を差し込む（契約 6）。
public static class AsGlobal
{
    public const double NaN = double.NaN;
    public static readonly object undefined = AsUndefined.Value;

    // 引数を文字列にして空白でつなぐ（ActionScript 3.0 Reference の trace: 「For multiple expressions, a space is inserted between
    // each expression in the output」）。出力先は環境の口（FlashEnvironment.Trace）。リリース版の Flash Player は表示しないので、
    // 口が未設定なら捨てる。
    // `params` の入口は、単独の null を null の引数 1 個として受ける（plan §3 の契約 12）。
    public static void trace(FlashEnvironment environment, params object?[]? arguments) =>
        environment.Trace?.Invoke(string.Join(" ", AsOps.Rest(arguments).Select(AsOps.ToString)));

    // プレイヤーの起動からのミリ秒。環境の時計の口（FlashEnvironment.Timer）から取る。
    [As3PartialStub("時計の口（FlashEnvironment.Timer）が未設定のとき")]
    public static int getTimer(FlashEnvironment environment) =>
        (environment.Timer ?? throw new AsNotImplementedException("時計の口（FlashEnvironment.Timer）が未設定"))();

    // UTF-8 の各バイトを、英数字はそのまま・ほかは %XX（大文字の16進）にする。NUL のバイトで止まる。
    // Ruffle f442d833 core/src/avm2/globals/flash/utils.rs:97-117 escape_multi_byte。System.useCodePage が false（既定）のときの
    // 形で、原作は useCodePage を書かない。対にならないサロゲートは U+FFFD のバイトになる（to_utf8_lossy と .NET の UTF8 が同じ）。
    // null の引数: Ruffle（同 :102 `args.get_string`）は文字列へ変換して "null" を符号化する。Flash Player の結果を確かめていないので
    // 未実装（原作は null を渡さない）。確かめる手段は、Flash Player で `escapeMultiByte(null)` を観測すること。
    [As3PartialStub("null の引数")]
    public static string escapeMultiByte(string value)
    {
        if (value is null) throw new AsNotImplementedException("escapeMultiByte(null)");
        var result = new StringBuilder();
        foreach (byte unit in Encoding.UTF8.GetBytes(value))
        {
            if (unit == 0) break;
            if (unit is >= (byte)'0' and <= (byte)'9' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z') result.Append((char)unit);
            else result.Append('%').Append(unit.ToString("X2"));
        }
        return result.ToString();
    }

    // 要求の url を、ブラウザの遷移の口（FlashEnvironment.NavigateToUrl）へ渡す。Ruffle f442d833 core/src/avm2/globals/flash/net.rs:76-105
    // navigate_to_url は url・method（大文字・小文字を見ない: core/src/backend/navigator.rs:77-88）・data を navigator へ渡し、desktop の navigator
    // （frontend-utils/src/backends/navigator.rs:140-186）は window を見ずに OS のブラウザで開く。原作（TwitterButton.as:123-124・MesDialog.as:454-455・
    // HomeIcon.as:100-101）は url だけを持つ GET の要求を window を省いて渡す。原作が使わない形は未実装: null の要求・url（Ruffle は Error #2007）、
    // data（URLVariables は名前と値の組、ほかは文字列で ? の後へ足す: net.rs:46-73）、POST、window（desktop の player は _layer のほか見ない:
    // navigator.rs:148-149。window の既定は null: net.as:6）。
    [As3PartialStub("null の要求・url が null・data を持つ要求・GET でない method・window の引数")]
    [As3PartialStub("ブラウザの遷移の口（FlashEnvironment.NavigateToUrl）が未設定のとき")]
    public static void navigateToURL(FlashEnvironment environment, URLRequest request, string? window = null)
    {
        if (request is null || request.url is null || request.data is not null || !string.Equals(request.method, "GET", StringComparison.OrdinalIgnoreCase)
            || window is not null)
            throw new AsNotImplementedException("navigateToURL の形（null の要求・url が null・data・GET でない method・window）");
        var navigate = environment.NavigateToUrl ?? throw new AsNotImplementedException("ブラウザの遷移の口（FlashEnvironment.NavigateToUrl）が未設定");
        navigate(request.url);
    }
}
