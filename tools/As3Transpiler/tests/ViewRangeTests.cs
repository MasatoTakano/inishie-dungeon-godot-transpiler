using As3Transpiler.Host;
using Xunit;

namespace As3Transpiler.Tests;

// マップの表示範囲の段の式（Host/ViewRange.cs。plan 2026-12-03-wide-map-view §1.2）。期待値は式から手で計算した値:
// 段 0〜3 の倍率 r = 1・4/3・3/2・2、見える大きさ (W, H) = (480r, 360r)、表示の左上 = clamp(field + 240 − W/2, 0, 1296 − W)・
// clamp(field + 180 − H/2, 0, 1296 − H)、マップ用のマウス = 左上 + stage × num / den（0 方向へ切り捨て）− field。
public sealed class ViewRangeTests
{
    [Theory]
    [InlineData(0, 480, 360)]
    [InlineData(1, 640, 480)]
    [InlineData(2, 720, 540)]
    [InlineData(3, 960, 720)]
    public void 段ごとの見える大きさは480x360の倍率倍(int level, int width, int height)
    {
        Assert.Equal(4, ViewRange.LevelCount);
        Assert.Equal((width, height), ViewRange.VisibleSize(level));
    }

    // マップの絵の倍率 m = n ÷ r が整数の段だけ選べる（段 1 は n が 4 の倍数、段 2 は 3 の倍数）。いちばん広い段は n ≥ 2 ならいつも。
    [Theory]
    [InlineData(1, true, false, false, false)]
    [InlineData(2, true, false, false, true)]
    [InlineData(3, true, false, true, true)]    // 段 3 は m = 1.5（なめらかに引き伸ばす）
    [InlineData(4, true, true, false, true)]
    [InlineData(5, true, false, false, true)]
    [InlineData(6, true, false, true, true)]
    [InlineData(12, true, true, true, true)]
    public void 窓の倍率ごとの選べる段(int windowFactor, bool level0, bool level1, bool level2, bool level3)
    {
        Assert.Equal(new[] { level0, level1, level2, level3 },
            Enumerable.Range(0, ViewRange.LevelCount).Select(level => ViewRange.IsSelectable(level, windowFactor)));
    }

    // 世界の層がくっきりか（m = n ÷ r が整数）: 段 0 はいつも、段 1（r = 4/3）は n が 4 の倍数、段 2（r = 3/2）は 3 の倍数、段 3（r = 2）は偶数。
    // ほかはなめらかに引き伸ばす（選べるのは段 3 の奇数の n ≥ 3 だけ。窓の倍率が変わった直後の 1 Tick はほかの組も通る）。
    [Theory]
    [InlineData(1, true, false, false, false)]   // 段 3 の m = 0.5
    [InlineData(2, true, false, false, true)]
    [InlineData(3, true, false, true, false)]    // 段 3 の m = 1.5
    [InlineData(4, true, true, false, true)]
    [InlineData(5, true, false, false, false)]   // 段 3 の m = 2.5
    [InlineData(6, true, false, true, true)]
    [InlineData(8, true, true, false, true)]
    [InlineData(9, true, false, true, false)]
    [InlineData(12, true, true, true, true)]
    public void 世界の層はマップの絵の倍率が整数のときだけくっきり(int windowFactor, bool level0, bool level1, bool level2, bool level3)
    {
        Assert.Equal(new[] { level0, level1, level2, level3 },
            Enumerable.Range(0, ViewRange.LevelCount).Select(level => ViewRange.IsCrisp(level, windowFactor)));
    }

    [Theory]
    [InlineData(1, 0, 0)]     // 1 倍の窓は段 0 だけ
    [InlineData(2, 0, 3)]
    [InlineData(2, 3, 0)]
    [InlineData(3, 0, 2)]
    [InlineData(3, 2, 3)]
    [InlineData(3, 3, 0)]
    [InlineData(4, 0, 1)]
    [InlineData(4, 1, 3)]
    [InlineData(4, 3, 0)]
    [InlineData(12, 0, 1)]
    [InlineData(12, 1, 2)]
    [InlineData(12, 2, 3)]
    [InlineData(12, 3, 0)]
    [InlineData(2, 1, 3)]     // 今の段が選べなくても、その次から探す
    [InlineData(2, 2, 3)]
    public void F9は選べる段を大きい方へ循環し最後の次は段0(int windowFactor, int current, int next)
    {
        Assert.Equal(next, ViewRange.NextSelectable(current, windowFactor));
    }

    [Theory]
    [InlineData(3, 2, 3)]     // 選べる段はそのまま
    [InlineData(3, 3, 3)]
    [InlineData(3, 1, 0)]     // 1 倍へ戻ると段 0
    [InlineData(2, 2, 0)]     // 段 2 は 2 倍で選べず、今以下で選べるのは段 0
    [InlineData(2, 3, 2)]
    [InlineData(1, 3, 0)]     // 段 1 は 3 倍で選べない
    [InlineData(2, 4, 1)]     // 段 2 は 4 倍で選べず、段 1 へ下げる
    [InlineData(1, 4, 1)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 4, 0)]
    public void 窓の倍率が変わって選べなくなった段は今以下で最大の選べる段へ下げる(int current, int windowFactor, int level)
    {
        Assert.Equal(level, ViewRange.FallbackFor(current, windowFactor));
    }

    // 段 0 は field そのもの（原作のカメラは 0..816・0..936: PlayScreen.as:1828-1843）。段 1 は clamp(fx − 80, 0, 656)・clamp(fy − 60, 0, 816)、
    // 段 2 は clamp(fx − 120, 0, 576)・clamp(fy − 90, 0, 756)、段 3 は clamp(fx − 240, 0, 336)・clamp(fy − 180, 0, 576)。
    [Theory]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(0, 400, 400, 400, 400)]
    [InlineData(0, 816, 936, 816, 936)]
    [InlineData(1, 400, 400, 320, 340)]
    [InlineData(1, 0, 0, 0, 0)]             // マップの左上の端で止まる（−80・−60 → 0）
    [InlineData(1, 816, 936, 656, 816)]     // 右下の端で止まる（736 → 656・876 → 816）
    [InlineData(2, 400, 400, 280, 310)]
    [InlineData(2, 816, 936, 576, 756)]     // 696 → 576・846 → 756
    [InlineData(3, 400, 400, 160, 220)]
    [InlineData(3, 0, 0, 0, 0)]             // −240・−180 → 0
    [InlineData(3, 240, 180, 0, 0)]         // ちょうど端
    [InlineData(3, 576, 756, 336, 576)]     // ちょうど端
    [InlineData(3, 577, 757, 336, 576)]     // 337・577 → 336・576
    [InlineData(3, 816, 936, 336, 576)]
    public void 表示の左上は画面の中心へ合わせマップの端で止める(int level, int fieldX, int fieldY, int left, int top)
    {
        Assert.Equal(1296, ViewRange.MapSize);
        Assert.Equal((left, top), ViewRange.DisplayTopLeft(fieldX, fieldY, level));
    }

    [Theory]
    [InlineData(123, 45, 400, 400)]
    [InlineData(0, 0, 0, 0)]
    [InlineData(479, 359, 816, 936)]
    [InlineData(480, 360, 816, 936)]
    [InlineData(-5, -7, 400, 400)]          // ステージの外（負の値）も同じ値
    public void 段0のマップ用のマウスはUI用と同じ値(int stageX, int stageY, int fieldX, int fieldY)
    {
        Assert.Equal((stageX, stageY), ViewRange.FieldMouse(stageX, stageY, fieldX, fieldY, 0));
    }

    // 段 3（r = 2）。field (400, 400) の左上は (160, 220): 値 = (160 + 2x − 400, 220 + 2y − 400)。
    // マップの端（field (0, 0) の左上は (0, 0)、field (816, 936) の左上は (336, 576)）では中央が中央に写らない。
    [Theory]
    [InlineData(240, 180, 400, 400, 240, 180)]      // 中央は中央
    [InlineData(0, 0, 400, 400, -240, -180)]        // 四隅
    [InlineData(479, 0, 400, 400, 718, -180)]
    [InlineData(0, 359, 400, 400, -240, 538)]
    [InlineData(479, 359, 400, 400, 718, 538)]
    [InlineData(240, 180, 0, 0, 480, 360)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(240, 180, 816, 936, 0, 0)]          // 336 + 480 − 816・576 + 360 − 936
    [InlineData(479, 359, 816, 936, 478, 358)]      // 336 + 958 − 816・576 + 718 − 936
    public void 段3のマップ用のマウスは表示の左上からステージの2倍(int stageX, int stageY, int fieldX, int fieldY, int x, int y)
    {
        Assert.Equal((x, y), ViewRange.FieldMouse(stageX, stageY, fieldX, fieldY, 3));
    }

    // stage × num / den は C# の整数の割り算（0 方向へ切り捨て）。段 1（4/3）の field (400, 400) の左上は (320, 340)、段 2（3/2）は (280, 310)。
    [Theory]
    [InlineData(1, 240, 180, 240, 180)]     // 320 + 320 − 400・340 + 240 − 400
    [InlineData(1, 1, 2, -79, -58)]         // 4/3 → 1・8/3 → 2
    [InlineData(1, -1, -1, -81, -61)]       // −4/3 → −1（floor なら −2）
    [InlineData(1, -2, -4, -82, -65)]       // −8/3 → −2・−16/3 → −5
    [InlineData(2, 240, 180, 240, 180)]     // 280 + 360 − 400・310 + 270 − 400
    [InlineData(2, 1, 3, -119, -86)]        // 3/2 → 1・9/2 → 4
    [InlineData(2, -1, -3, -121, -94)]      // −3/2 → −1・−9/2 → −4（floor なら −2・−5）
    public void マップ用のマウスの端数は0方向へ切り捨てる(int level, int stageX, int stageY, int x, int y)
    {
        Assert.Equal((x, y), ViewRange.FieldMouse(stageX, stageY, 400, 400, level));
    }

    [Fact]
    public void 段のキーの番号は240に段を足した値()
    {
        Assert.Equal(240, ViewRange.LevelKeyBase);
        Assert.Equal(new uint[] { 240, 241, 242, 243 }, Enumerable.Range(0, ViewRange.LevelCount).Select(ViewRange.LevelKeyCode));
    }
}
