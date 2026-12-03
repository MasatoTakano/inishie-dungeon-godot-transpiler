namespace As3Transpiler.Host;

// マップの表示範囲の段（原作に無い追加の機能。plan 2026-12-03-wide-map-view §1.2・§1.3。手書き版 Scripts/Player/ViewRange.cs と同じ式。
// リンクしない）。ロジックのカメラ（原作の field_x・field_y。480×360）は変えず、表示だけを r 倍の範囲へ広げる。ここは段の表と整数の式だけを
// 持つ純粋関数。段はゲームの側の状態（意図差分の Main.view_level）で、段のキー（LevelKeyCode）の KEY_DOWN で変わる。
public static class ViewRange
{
    public const int LevelCount = 4;

    // マップの大きさ（原作 back_img 1296×1296: PlayScreen.as:352）。表示の左上をこの中に止める。
    public const int MapSize = 1296;

    // 段のキーの番号（Flash の keyCode）の初め。原作の Main.KeyDownFunc（Main.as:378-462）が見ない番号。
    public const int LevelKeyBase = 240;

    // 段ごとの表示範囲の倍率 r = Num / Den（小さい順）。見える範囲は 480r × 360r（どれも割り切れる）で、マップ以下。
    private static readonly (int Num, int Den)[] Ratios = { (1, 1), (4, 3), (3, 2), (2, 1) };

    public static (int Width, int Height) VisibleSize(int level)
    {
        var (num, den) = Ratios[level];
        return (SwfMovieInfo.StageWidth * num / den, SwfMovieInfo.StageHeight * num / den);
    }

    // 窓の倍率 n で世界の層がくっきりか: マップの絵の倍率 m = n ÷ r が整数（GodotHost は、くっきりなら最近傍、ほかは線形で引き伸ばす: §1.5）。
    public static bool IsCrisp(int level, int windowFactor)
    {
        var (num, den) = Ratios[level];
        return windowFactor * den % num == 0;
    }

    // 窓の倍率 n で選べるか: くっきり（m が整数）。いちばん広い段は m ≥ 1（窓 2 倍以上）ならいつも選べる（m が整数でない窓 3 倍は、なめらかに
    // 引き伸ばす。plan の W2）。
    public static bool IsSelectable(int level, int windowFactor)
    {
        var (num, den) = Ratios[level];
        return IsCrisp(level, windowFactor) || (level == LevelCount - 1 && windowFactor * den >= num);
    }

    // F9: 今の窓の倍率で選べる段を、大きい方へ循環する（最後の次は段 0）。
    public static int NextSelectable(int current, int windowFactor)
    {
        for (int i = 1; i <= LevelCount; i++)
        {
            int level = (current + i) % LevelCount;
            if (IsSelectable(level, windowFactor)) return level;
        }
        return 0;
    }

    // 窓の倍率が変わったとき: 今の段が選べなければ、選べる段のうち今以下で最大の段（段 0 はいつも選べる）。
    public static int FallbackFor(int current, int windowFactor)
    {
        for (int level = current; level > 0; level--)
            if (IsSelectable(level, windowFactor)) return level;
        return 0;
    }

    // 表示の左上（マップの座標）: ロジックの画面の中心（field_x + 240・field_y + 180）へ中心を合わせ、マップの外を見せないよう止める。
    // 段 0 では field_x・field_y そのもの（原作のカメラの止めは 0..816・0..936: PlayScreen.as:1828-1843）。
    public static (int X, int Y) DisplayTopLeft(int fieldX, int fieldY, int level)
    {
        var (width, height) = VisibleSize(level);
        return (Math.Clamp(fieldX + SwfMovieInfo.StageWidth / 2 - width / 2, 0, MapSize - width),
            Math.Clamp(fieldY + SwfMovieInfo.StageHeight / 2 - height / 2, 0, MapSize - height));
    }

    // マップ用のマウス（field_x・field_y からの相対。原作の mouse_x・mouse_y をマップの側で読む値）: UI 用のマウス（ステージの座標）の下の
    // マップの位置 = 表示の左上 + stage × r（C# の整数の割り算で 0 方向へ切り捨てる）から field_x・field_y を引く。段 0 では stage と同じ値。
    public static (int X, int Y) FieldMouse(int stageX, int stageY, int fieldX, int fieldY, int level)
    {
        var (num, den) = Ratios[level];
        var (left, top) = DisplayTopLeft(fieldX, fieldY, level);
        return (left + stageX * num / den - fieldX, top + stageY * num / den - fieldY);
    }

    // 段のキー（Flash の keyCode）。Host は KEY_DOWN だけを配る（原作はほかのキーの KEY_UP で arrow_key = 0 にする: Main.as:464-516）。
    public static uint LevelKeyCode(int level) => (uint)(LevelKeyBase + level);
}
