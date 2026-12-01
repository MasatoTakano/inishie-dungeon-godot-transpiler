using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Godot での起動の設計 §4.4 の BitmapData の行（中間αの格納・copyPixels の alpha の画像・draw・threshold・寸法の上限・埋込み画像の
// transparent）。期待値は、読んだ Ruffle f442d833 の式（to_premultiplied_alpha・blend_over・copy_pixels_with_alpha_source・draw の 2 つの枝・
// threshold・is_size_valid）を Runtime と別に Python で書いたもの（%TEMP%\opencode\as3t-godot\task4\tools\
// expected.py。追跡しない）と、行列の写しの手計算。
public sealed class DrawingTests
{
    private static BitmapData Pixels(FlashEnvironment environment, int width, int height, params uint[] premultiplied) =>
        BitmapData.FromEmbeddedSymbol(environment, width, height, premultiplied);

    private static BitmapData Opaque(FlashEnvironment environment, int width, int height, params uint[] argb)
    {
        var bitmap = new BitmapData(environment, width, height, false, 0);
        for (int i = 0; i < argb.Length; i++) bitmap.fillRect(new Rectangle(i % width, i / width, 1, 1), argb[i]);
        return bitmap;
    }

    private static uint[] All(BitmapData bitmap) =>
        Enumerable.Range(0, bitmap.height).SelectMany(y => Enumerable.Range(0, bitmap.width).Select(x => bitmap.ReadStored(x, y))).ToArray();

    // ---- 透過画像の中間αの格納（bitmap_data.rs:98-110 to_premultiplied_alpha: (c × α + 127) ÷ 255）
    [Theory]
    [InlineData(0x80FF8040u, 0x80804020u)]
    [InlineData(0x9BB9B9B9u, 0x9B707070u)]
    [InlineData(0x01FFFFFFu, 0x01010101u)]
    [InlineData(0xFE000000u, 0xFE000000u)]
    public void 透過画像の中間αは構築とfillRectでRuffleの式で乗算して格納する(uint color, uint stored)
    {
        var environment = new FlashEnvironment();
        Assert.Equal(stored, new BitmapData(environment, 1, 1, true, color).ReadStored(0, 0));
        var filled = new BitmapData(environment, 2, 1, true, 0);
        filled.fillRect(new Rectangle(1, 0, 1, 1), color);
        Assert.Equal(new[] { 0u, stored }, All(filled));
    }

    // set_pixel（operations.rs:105-127）は今の α で、flood_fill（:139-185）は塗りの色の α で、同じ式。
    [Fact]
    public void setPixelとfloodFillも中間αをRuffleの式で格納する()
    {
        var environment = new FlashEnvironment();
        var bitmap = new BitmapData(environment, 2, 1, true, 0x80FF8040);
        bitmap.setPixel(0, 0, 0xFFFFFF);
        Assert.Equal(0x80808080u, bitmap.ReadStored(0, 0));
        bitmap.floodFill(1, 0, 0x80FFFFFF);
        Assert.Equal(new[] { 0x80808080u, 0x80808080u }, All(bitmap));
    }

    // ---- 寸法の上限（bitmap.rs:26-49 の SWF 13 以上の枝）
    [Fact]
    public void 寸法はSWF13の上限で決まり3240x4320は作れる()
    {
        var environment = new FlashEnvironment();
        var large = new BitmapData(environment, 3240, 4320, true, 0);   // Images.as:91 の 3240×4320
        Assert.Equal((3240, 4320, 0u), (large.width, large.height, large.ReadStored(3239, 4319)));
        // 一辺が 0x6666666 を超える・画素の数が 0x20000000 以上は ArgumentError #2015（画素を作る前に検査する）。
        Assert.Equal(2015, Assert.Throws<AsArgumentError>(() => new BitmapData(environment, 0x6666667, 1)).errorID);
        Assert.Equal(2015, Assert.Throws<AsArgumentError>(() => new BitmapData(environment, 1, 0x6666667)).errorID);
        Assert.Equal(2015, Assert.Throws<AsArgumentError>(() => new BitmapData(environment, 23171, 23171)).errorID);
        Assert.Equal(2015, Assert.Throws<AsArgumentError>(() => new BitmapData(environment, 16384, 32768)).errorID);
    }

    // ---- 埋込み画像の transparent（avm2 bitmap_data.rs:73-89 fill_bitmap_data_from_symbol は new_with_pixels(…, true, …)）
    private sealed class img_rgb : BitmapData
    {
        public img_rgb(FlashEnvironment environment) : base(environment) => __as3_construct_BitmapData(0, 0, false, 0);
    }

    private sealed class RgbAssets : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => className == "img_rgb" ? new BitmapAsset(2, 1, [0xFF102030, 0xFF405060], SourceHasAlpha: false) : null;
        public object? Sound(string className) => null;
        public TimelineSymbol? MovieClip(string className) => null;
    }

    [Fact]
    public void αの無い埋込み画像も資産のクラスの構築では透過になる()
    {
        var image = new img_rgb(new FlashEnvironment { Assets = new RgbAssets() });
        Assert.True(image.Transparent);
        Assert.Equal(new[] { 0xFF102030u, 0xFF405060u }, All(image));
    }

    // ---- copyPixels の alpha の画像（operations.rs:1083-1232。DrawNormal.as:56-59 の名前の縁取りの形）
    private static readonly uint[] OverSource = [0xFFFF0000, 0x80800000, 0x80400000, 0x02010000];
    private static readonly uint[] OverAlpha = [0x80000000, 0xFF000000, 0xC8000000, 0xFF000000];

    [Fact]
    public void alpha画像のαで元の色を乗算し直しmergeAlphaか不透明な先なら合成する()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 4, 1, OverSource);
        var alpha = Pixels(environment, 4, 1, OverAlpha);
        var merged = new BitmapData(environment, 4, 1, true, 0);
        merged.copyPixels(source, new Rectangle(0, 0, 4, 1), new Point(0, 0), alpha, new Point(0, 0), true);
        Assert.Equal(new[] { 0x7F7F0000u, 0x80800000u, 0x64320000u, 0x02010000u }, All(merged));
        // 透過の先で mergeAlpha が偽なら、合成せずに置き換える。
        var replaced = Pixels(environment, 4, 1, 0x40404040, 0x40404040, 0x40404040, 0x40404040);
        replaced.copyPixels(source, new Rectangle(0, 0, 4, 1), new Point(0, 0), alpha, new Point(0, 0), false);
        Assert.Equal(new[] { 0x7F7F0000u, 0x80800000u, 0x64320000u, 0x02010000u }, All(replaced));
        // 不透明な先は mergeAlpha によらず合成する（結果の α は 255）。
        var opaque = Opaque(environment, 4, 1, 0xFF0000FF, 0xFF0000FF, 0xFF0000FF, 0xFF0000FF);
        opaque.copyPixels(source, new Rectangle(0, 0, 4, 1), new Point(0, 0), alpha, new Point(0, 0), false);
        Assert.Equal(new[] { 0xFF7F0080u, 0xFF80007Fu, 0xFF32009Bu, 0xFF0100FDu }, All(opaque));
    }

    [Fact]
    public void 不透明なalpha画像は元のαを使い範囲外の画素は飛ばしalphaPointのnullは原点()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 4, 1, OverSource);
        var opaqueAlpha = Opaque(environment, 1, 1, 0xFF000000);
        var target = new BitmapData(environment, 4, 1, true, 0);
        // 不透明な alpha の画像は範囲を見ない（1×1 でも 4 画素とも描く）。
        target.copyPixels(source, new Rectangle(0, 0, 4, 1), new Point(0, 0), opaqueAlpha, null, true);
        Assert.Equal(new[] { 0xFFFF0000u, 0x80800000u, 0x80400000u, 0x02010000u }, All(target));
        // 透過の alpha の画像の範囲外（alphaPoint (2,0) から 2 画素目以降）は飛ばす。先の範囲外も飛ばす。
        var alpha = Pixels(environment, 4, 1, OverAlpha);
        var partial = new BitmapData(environment, 4, 1, true, 0);
        partial.copyPixels(source, new Rectangle(0, 0, 4, 1), new Point(1, 0), alpha, new Point(2, 0), true);
        // 先 1 ← 元 0（alpha の α 0xC8）、先 2 ← 元 1（alpha の α 0xFF）、先 3 ← 元 2（alpha の範囲外で飛ばす）。
        Assert.Equal(new[] { 0u, 0xC7C70000u, 0x80800000u, 0u }, All(partial));
    }

    // 非乗算へ戻す丸めは 0.5 を 0 から遠い方へ（operations.rs の copy_pixels_with_alpha_source の `(c as f64 / a).round()`。Rust の f64::round）。
    // 元 0x06010000 の赤は 1 ÷ (6 ÷ 255) = 42.5（double でちょうど）→ 43（偶数への丸めなら 42）。alpha の α 0x80 で α は (128 × 6) >> 8 = 3、
    // 赤は (43 × 3 + 127) ÷ 255 = 1（42 なら 253 ÷ 255 = 0）。
    [Fact]
    public void alpha画像のcopyPixelsは非乗算へ戻す丸めで0_5を0から遠い方へ丸める()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 1, 1, 0x06010000);
        var alpha = Pixels(environment, 1, 1, 0x80000000);
        var target = new BitmapData(environment, 1, 1, true, 0);
        target.copyPixels(source, new Rectangle(0, 0, 1, 1), new Point(0, 0), alpha, new Point(0, 0), false);
        Assert.Equal(0x03010000u, target.ReadStored(0, 0));
    }

    [Fact]
    public void alpha画像のcopyPixelsの対象外の形は明示的に失敗する()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 2, 1, 0xFFFFFFFF, 0xFFFFFFFF);
        var target = new BitmapData(environment, 2, 1, true, 0);
        Assert.Throws<AsNotImplementedException>(() => target.copyPixels(source, source.rect, new Point(), target, new Point(), true));
        Assert.Throws<AsNotImplementedException>(() => target.copyPixels(target, target.rect, new Point(), source, new Point(), true));
        var foreign = Pixels(new FlashEnvironment(), 2, 1, 0xFFFFFFFF, 0xFFFFFFFF);
        Assert.Throws<AsNotImplementedException>(() => target.copyPixels(source, source.rect, new Point(), foreign, new Point(), true));
    }

    // ---- draw の (1) の枝（operations.rs:1397-1460: a・b・c・d が 1・0・0・1 の BitmapData は CPU の複写。TitleScreen.as:1916 の形）
    [Fact]
    public void 平行移動だけの行列のdrawはfloorの移動で透過の元を合成し不透明な先のαは255()
    {
        var environment = new FlashEnvironment();
        // 2×4 の元を (0, -2) へ写す（TitleScreen.as:1915-1916 の translate(0,-back_rect_y)）。
        var source = Pixels(environment, 2, 4, 0xFF000001, 0xFF000002, 0xFF000003, 0xFF000004, 0xFF112233, 0x80402010, 0x00000000, 0xFF445566);
        var target = new BitmapData(environment, 2, 2, false, 0);
        var matrix = new Matrix(1, 0, 0, 1, 0, 0);
        matrix.translate(0, -2);
        target.draw(source, matrix, new ColorTransform(1, 1, 1, 1, 0, 0, 0, 0), BlendMode.NORMAL, new Rectangle(0, 0, 144, 28), false);
        Assert.Equal(new[] { 0xFF112233u, 0xFF402010u, 0xFF000000u, 0xFF445566u }, All(target));
    }

    [Theory]
    [InlineData(0.7, new uint[] { 0xFF000001, 0xFF000002, 0xFF000003 })]    // twips 14 → 0.7 px → floor 0
    [InlineData(-0.01, new uint[] { 0xFF000001, 0xFF000002, 0xFF000003 })]  // twips 0（−0.2 を 0 の方へ）→ floor 0（px の floor なら −1）
    [InlineData(-0.3, new uint[] { 0xFF000002, 0xFF000003, 0xFF000000 })]   // twips -6 → -0.3 px → floor -1
    [InlineData(1.99, new uint[] { 0xFF000000, 0xFF000001, 0xFF000002 })]   // twips 39 → 1.95 px → floor 1
    public void 平行移動の端数はtwipsへ切り捨ててからfloorする(double tx, uint[] expected)
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 3, 1, 0xFF000001, 0xFF000002, 0xFF000003);
        var target = new BitmapData(environment, 3, 1, false, 0);
        target.draw(source, new Matrix(1, 0, 0, 1, tx, 0));
        Assert.Equal(expected, All(target));
    }

    [Fact]
    public void clipRectは偶数丸めの矩形で平行移動の枝も切り取る()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 3, 1, 0xFF000001, 0xFF000002, 0xFF000003);
        var target = new BitmapData(environment, 3, 1, true, 0);
        // x = 0.5 → 0（偶数丸め）、x + width = 2.5 → 2。
        target.draw(source, null, null, null, new Rectangle(0.5, 0, 2, 1));
        Assert.Equal(new[] { 0xFF000001u, 0xFF000002u, 0u }, All(target));
    }

    // ---- draw の (2) の枝（operations.rs:1462-1567。拡大・90 度の回転は画素の中心で最近傍に引く）
    [Fact]
    public void 整数倍の拡大と平行移動のdrawは不透明な黒の先へ画素の中心で引いて合成する()
    {
        // BackDoor.as:27-34 の形: 3 倍に拡大した扉の左半分と、translate(-幅×3/2, 0) した右半分を、不透明な黒へ描く。
        var environment = new FlashEnvironment();
        var door = Pixels(environment, 4, 2,
            0xFF000001, 0xFF000002, 0xFF000003, 0xFF000004,
            0xFF000005, 0xFF000006, 0xFF000007, 0x80402010);
        var color = new ColorTransform(1, 1, 1, 1, 0, 0, 0, 0);
        var matrix = new Matrix(3, 0, 0, 3, 0, 0);
        var left = new BitmapData(environment, door.width * 3 / 2, door.height * 3, false, 0);
        left.draw(door, matrix, color, BlendMode.NORMAL, new Rectangle(0, 0, door.width * 3 / 2, door.height * 3), false);
        matrix.translate(-door.width * 3 / 2, 0);
        var right = new BitmapData(environment, door.width * 3 / 2, door.height * 3, false, 0);
        right.draw(door, matrix, color, BlendMode.NORMAL, new Rectangle(0, 0, door.width * 3 / 2, door.height * 3), false);
        // 先の x の中心 (x + 0.5) ÷ 3 の floor（左: 0,0,0,1,1,1、右: 2,2,2,3,3,3）。
        Assert.Equal(new[] { 0xFF000001u, 0xFF000001u, 0xFF000001u, 0xFF000002u, 0xFF000002u, 0xFF000002u }, Enumerable.Range(0, 6).Select(x => left.ReadStored(x, 0)));
        Assert.Equal(new[] { 0xFF000003u, 0xFF000003u, 0xFF000003u, 0xFF000004u, 0xFF000004u, 0xFF000004u }, Enumerable.Range(0, 6).Select(x => right.ReadStored(x, 2)));
        // 半透明の画素は黒へ blend_over（α は 255）。
        Assert.Equal(0xFF402010u, right.ReadStored(5, 5));
        Assert.Equal(0xFF000007u, right.ReadStored(0, 3));
    }

    [Fact]
    public void マイナス90度の回転のdrawは行と列を入れ替えて引く()
    {
        // Avatar.as:516-522 の形: rotate(π/180 × −90) → translate(0, 幅) で透過の先へ。cos(−π/2) は 6.1e-17 で 0 とみなす。
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 3, 3,
            0xFF000000, 0xFF000001, 0xFF000002,
            0xFF000010, 0xFF000011, 0xFF000012,
            0xFF000020, 0xFF000021, 0xFF000022);
        var target = new BitmapData(environment, 3, 3, true, 0);
        var matrix = new Matrix(1, 0, 0, 1, 0, 0);
        matrix.rotate(Math.PI / 180 * -90);
        matrix.translate(0, 3);
        target.draw(source, matrix, new ColorTransform(1, 1, 1, 1, 0, 0, 0, 0), BlendMode.NORMAL, new Rectangle(0, 0, 3, 3), false);
        // 先 (x, y) の中心を逆に写すと元の (u, v) = (2.5 − y, x + 0.5) → 元の画素 (2 − y, x)。
        Assert.Equal(new uint[]
        {
            0xFF000002, 0xFF000012, 0xFF000022,
            0xFF000001, 0xFF000011, 0xFF000021,
            0xFF000000, 0xFF000010, 0xFF000020,
        }, All(target));
    }

    [Fact]
    public void 整数でない拡大は画素の中心の最近傍で左上の辺を含み右下の辺を含まない()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 3, 1, 0xFF000001, 0xFF000002, 0xFF000003);
        var target = new BitmapData(environment, 5, 1, true, 0);
        // stage.quality が low でないと、辺が整数の px に乗らない画像は縁をアンチエイリアスで混ぜるので対象外（ActionScript 3.0 Reference の
        // StageQuality: LOW のほかは 2×2 から 16×16 の格子でアンチエイリアス）。
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, new Matrix(4d / 3, 0, 0, 4d / 3, 0, 0)));
        environment.Stage.quality = StageQuality.LOW;
        // 4/3 倍（JobWindow.as:126 の形）: 写した矩形は [0, 4)。中心 (x + 0.5) × 3/4 の floor = 0,1,1,2。x = 4 は覆わない。
        target.draw(source, new Matrix(4d / 3, 0, 0, 4d / 3, 0, 0));
        Assert.Equal(new[] { 0xFF000001u, 0xFF000002u, 0xFF000002u, 0xFF000003u, 0u }, All(target));
        // 中心がちょうど左の辺に乗る（移動 0.5）画素は覆い、右の辺（3.5）に乗る画素は覆わない。
        var shifted = new BitmapData(environment, 5, 1, true, 0);
        shifted.draw(source, new Matrix(1, 0, 0, 2, 0.5, 0));
        Assert.Equal(new[] { 0xFF000001u, 0xFF000002u, 0xFF000003u, 0u, 0u }, All(shifted));
    }

    // 縮小（写した画像の 1 texel が 1 px より小さくなる軸がある）は、ActionScript 3.0 Reference の StageQuality.LOW の「bitmaps are not
    // smoothed, but runtimes still use mip-mapping」の mip-mapping（段の選び方・smoothing との関係は書かれていない）を写していないので
    // 部分の印。倍率 0 の軸があると覆う画素が無いので、何も描かない（失敗しない）。
    [Fact]
    public void 縮小するdrawは明示的に失敗し何も描かない()
    {
        var environment = new FlashEnvironment();
        environment.Stage.quality = StageQuality.LOW;
        var source = Pixels(environment, 2, 2, 0xFFFFFFFF, 0xFFFFFFFF, 0xFFFFFFFF, 0xFFFFFFFF);
        var target = new BitmapData(environment, 4, 4, true, 0);
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, new Matrix(0.5, 0, 0, 0.5, 0, 0)));
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, new Matrix(2, 0, 0, -0.5, 0, 2)));
        // 反対角（−90° の回転）で、元の横の軸（先の y）が 0.5 倍。
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, new Matrix(0, -0.5, 2, 0, 0, 2)));
        target.draw(source, new Matrix(0, 0, 0, 0.5, 0, 0));
        Assert.All(All(target), pixel => Assert.Equal(0u, pixel));
    }

    [Fact]
    public void 拡大のdrawの合成先が空でなければblend_overで重ねる()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 1, 1, 0x80800000);
        var target = new BitmapData(environment, 2, 2, true, 0xFFFFFFFF);
        target.draw(source, new Matrix(2, 0, 0, 2, 0, 0));
        Assert.All(All(target), pixel => Assert.Equal(0xFFFF7F7Fu, pixel));
    }

    [Fact]
    public void 一般の回転と傾きと対象外の引数のdrawは失敗し何も描かない()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 2, 2, 0xFFFFFFFF, 0xFFFFFFFF, 0xFFFFFFFF, 0xFFFFFFFF);
        var target = new BitmapData(environment, 4, 4, true, 0);
        var rotated = new Matrix();
        rotated.rotate(Math.PI / 6);
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, rotated));
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, new Matrix(1, 0.5, 0, 1, 0, 0)));
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, new Matrix(2, 0, 0, 2), new ColorTransform(0.5)));
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, null, null, "add"));
        Assert.Throws<AsNotImplementedException>(() => target.draw(source, new Matrix(2, 0, 0, 2), null, null, null, true));
        Assert.Throws<AsNotImplementedException>(() => target.draw(target));
        Assert.All(All(target), pixel => Assert.Equal(0u, pixel));
    }

    // ---- threshold（operations.rs:533-625。PlayScreen.as:1658 のバフの描画の形）
    [Fact]
    public void 同じ画像のthresholdは一致した画素を色で置き数を返す()
    {
        var environment = new FlashEnvironment();
        var buff = Pixels(environment, 3, 1, 0xFF000001, 0x80000000, 0xFF000001);
        uint count = buff.threshold(buff, new Rectangle(0, 0, 3, 1), new Point(0, 0), "==", 4278190081, 0, 4294967295, false);
        Assert.Equal(2u, count);
        Assert.Equal(new[] { 0u, 0x80000000u, 0u }, All(buff));
    }

    [Fact]
    public void thresholdはmaskの後の格納値を比べ不透明な先にも乗算した色を置きcopySourceで元を写す()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 3, 1, 0xFF112233, 0x80402010, 0x00000000);
        var target = new BitmapData(environment, 3, 1, false, 0);
        uint count = target.threshold(source, new Rectangle(0, 0, 3, 1), new Point(0, 0), "<", 0x80000000, 0x40FF0000, 0xFF000000, true);
        Assert.Equal(1u, count);
        Assert.Equal(new[] { 0xFF112233u, 0x80402010u, 0x40400000u }, All(target));
    }

    [Fact]
    public void thresholdの範囲は元と先の交わりで6つでない演算子は対象外()
    {
        var environment = new FlashEnvironment();
        var source = Pixels(environment, 2, 1, 0xFF000001, 0xFF000001);
        var target = new BitmapData(environment, 3, 1, true, 0xFFFFFFFF);
        Assert.Equal(1u, target.threshold(source, new Rectangle(0, 0, 2, 1), new Point(2, 0), "==", 0xFF000001, 0xFF00FF00));
        Assert.Equal(new[] { 0xFFFFFFFFu, 0xFFFFFFFFu, 0xFF00FF00u }, All(target));
        Assert.Equal(2u, target.threshold(source, new Rectangle(0, 0, 2, 1), new Point(0, 0), ">=", 0, 0xFF000000, 0));
        Assert.Throws<AsNotImplementedException>(() => target.threshold(source, source.rect, new Point(), "=", 0));
        Assert.Throws<AsNotImplementedException>(() => target.threshold(Pixels(new FlashEnvironment(), 1, 1, 0), source.rect, new Point(), "==", 0));
    }
}
