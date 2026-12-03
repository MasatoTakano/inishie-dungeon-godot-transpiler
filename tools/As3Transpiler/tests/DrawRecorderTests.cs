using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Godot での起動の設計 §4.4 の「描画の記録の口」「合成の差し替えと表示した画像」の行（plan「GodotHost の 60fps 表示」Task 1）。
// 画素の期待値は、今の copyPixels・fillRect（BitmapDataTests・DrawingTests が Ruffle の式で確かめた物）の結果と、blend_over の手計算。
public sealed class DrawRecorderTests
{
    private static BitmapData Pixels(FlashEnvironment environment, int width, int height, params uint[] premultiplied) =>
        BitmapData.FromEmbeddedSymbol(environment, width, height, premultiplied);

    private static uint[] Stored(BitmapData bitmap) => (uint[])bitmap.Surface.Pixels.Clone();

    private sealed record Copy(BitmapData Target, BitmapData Source, PixelRegion SourceRect, int DestX, int DestY, BitmapData? Alpha, int AlphaX, int AlphaY,
        bool MergeAlpha);

    private sealed record Fill(BitmapData Target, PixelRegion Rect, uint Color);

    // 受けた値と、受けたときの先の指紋（描いた後に渡すかを見る）。
    private sealed class Recorder : IFlashDrawRecorder
    {
        public List<(object Call, string TargetAtCall)> Calls { get; } = new();

        public void CopyPixels(BitmapData target, BitmapData source, PixelRegion sourceRect, int destX, int destY, BitmapData? alpha, int alphaX, int alphaY,
            bool mergeAlpha) =>
            Calls.Add((new Copy(target, source, sourceRect, destX, destY, alpha, alphaX, alphaY, mergeAlpha), target.Fingerprint()));

        public void FillRect(BitmapData target, PixelRegion rect, uint color) => Calls.Add((new Fill(target, rect, color), target.Fingerprint()));
    }

    // 受けた値と、そのときに写した元・alpha の画素で、先の控え（描く前の画素から始める）を分けた関数で描き直す（Host の補間と同じ使い方）。
    private sealed class Replayer(Dictionary<BitmapData, uint[]> shadows) : IFlashDrawRecorder
    {
        public void CopyPixels(BitmapData target, BitmapData source, PixelRegion sourceRect, int destX, int destY, BitmapData? alpha, int alphaX, int alphaY,
            bool mergeAlpha) =>
            BitmapPixels.CopyPixels(Shadow(target), Snapshot(source), sourceRect, destX, destY, alpha is null ? null : Snapshot(alpha), alphaX, alphaY, mergeAlpha);

        public void FillRect(BitmapData target, PixelRegion rect, uint color) => BitmapPixels.FillRect(Shadow(target), rect, color);

        private PixelSurface Shadow(BitmapData target) => new(shadows[target], target.width, target.height, target.Transparent);

        private static PixelSurface Snapshot(BitmapData bitmap) => bitmap.Surface with { Pixels = Stored(bitmap) };
    }

    [Fact]
    public void 口はcopyPixelsとfillRectの描いた後に解決した引数と画像を受ける()
    {
        var environment = new FlashEnvironment();
        var recorder = new Recorder();
        environment.DrawRecorder = recorder;
        var target = new BitmapData(environment, 4, 3, false, 0);
        var source = Pixels(environment, 3, 1, 0xFF0000AA, 0x80800000, 0xFF0000CC);
        var alpha = Pixels(environment, 3, 1, 0x80000000, 0xFF000000, 0x40000000);
        string initial = target.Fingerprint();
        var after = new List<string>();
        void Draw(Action draw)
        {
            draw();
            after.Add(target.Fingerprint());
        }
        // 小数の矩形は round_to_even（0.5 → 0・2.5 → 2）。色は AS3 の値のまま。
        Draw(() => target.fillRect(new Rectangle(0.5, 0.5, 2, 1.5), 0x80FF0000));
        // 小数・負の置き場所は ToInt32（0 の方へ切り捨て）。範囲の外へ出る矩形・置き場所もそのまま渡す。
        Draw(() => target.copyPixels(source, new Rectangle(0.5, 0, 2, 1), new Point(-1.9, 2.7)));
        Draw(() => target.copyPixels(source, new Rectangle(2, -1, 5, 3), new Point(3, -1)));
        // alpha の画像のある形: 原点は ToInt32、mergeAlpha はそのまま。null の alphaPoint は (0, 0)。
        Draw(() => target.copyPixels(source, new Rectangle(0, 0, 3, 1), new Point(1, 0), alpha, new Point(0.9, -1.2), true));
        Draw(() => target.copyPixels(source, new Rectangle(1, 0, 2, 1), new Point(0, 1), alpha, null, false));
        // alpha の画像が元と同じで原点が元の矩形の左上の形（通常の形）は alpha を null で渡す。原点が違えば alpha の画像の形。
        Draw(() => target.copyPixels(source, new Rectangle(1, 0, 2, 1), new Point(0, 2), source, new Point(1, 0), true));
        Draw(() => target.copyPixels(source, new Rectangle(1, 0, 2, 1), new Point(0, 2), source, new Point(0, 0), true));
        Assert.Equal(new object[]
        {
            new Fill(target, new PixelRegion(0, 0, 2, 2), 0x80FF0000),
            new Copy(target, source, new PixelRegion(0, 0, 2, 1), -1, 2, null, 0, 0, false),
            new Copy(target, source, new PixelRegion(2, -1, 7, 2), 3, -1, null, 0, 0, false),
            new Copy(target, source, new PixelRegion(0, 0, 3, 1), 1, 0, alpha, 0, -1, true),
            new Copy(target, source, new PixelRegion(1, 0, 3, 1), 0, 1, alpha, 0, 0, false),
            new Copy(target, source, new PixelRegion(1, 0, 3, 1), 0, 2, null, 1, 0, true),
            new Copy(target, source, new PixelRegion(1, 0, 3, 1), 0, 2, source, 0, 0, true),
        }, recorder.Calls.Select(call => call.Call));
        // 描いた後に渡す（受けたときの先は、その呼出しの後の画素）。
        Assert.NotEqual(initial, recorder.Calls[0].TargetAtCall);
        Assert.Equal(after, recorder.Calls.Select(call => call.TargetAtCall));

        // 止まった呼出し（部分の印）と、ほかの書込みは渡さない。
        Assert.Throws<AsNotImplementedException>(() => target.copyPixels(target, target.rect, new Point()));
        Assert.Throws<AsNotImplementedException>(() => target.fillRect(new Rectangle(0, 0, -1, 1), 0));
        target.setPixel(0, 0, 0x123456);
        target.floodFill(3, 2, 0x654321);
        target.draw(source);
        target.threshold(source, source.rect, new Point(), "==", 0xFF0000AA, 0xFF00FF00);
        string beforeMerge = target.Fingerprint();
        target.merge(source, new Rectangle(0, 0, 1, 1), new Point(), 128, 128, 128, 128);
        Assert.NotEqual(beforeMerge, target.Fingerprint());
        Assert.Equal(7, recorder.Calls.Count);
    }

    [Fact]
    public void 口が受けた値と写した画素を分けた関数で描くとcopyPixelsとfillRectと同じ画素になる()
    {
        var environment = new FlashEnvironment();
        var opaque = new BitmapData(environment, 5, 4, false, 0xFF336699);
        var transparent = Pixels(environment, 5, 4, Enumerable.Repeat(0x40404040u, 20).ToArray());
        var source = Pixels(environment, 4, 2, 0x00000000, 0x9B717171, 0xFF808080, 0x80800000, 0x80400000, 0x02010000, 0x06010000, 0xFFFF0000);
        var opaqueSource = new BitmapData(environment, 3, 2, false, 0xFF102030);
        opaqueSource.fillRect(new Rectangle(1, 1, 1, 1), 0xFFA0B0C0);
        var alpha = Pixels(environment, 4, 2, 0x80000000, 0xFF000000, 0xC8000000, 0x00000000, 0xFF000000, 0x40000000, 0x80000000, 0xFF000000);
        var opaqueAlpha = new BitmapData(environment, 1, 1, false, 0);
        var shadows = new Dictionary<BitmapData, uint[]> { [opaque] = Stored(opaque), [transparent] = Stored(transparent) };
        environment.DrawRecorder = new Replayer(shadows);
        foreach (var target in new[] { opaque, transparent })
        {
            target.fillRect(new Rectangle(0.5, 0.5, 2, 1.5), 0x80FF8040);
            target.fillRect(new Rectangle(-2, 3, 10, 9), 0xFF00FF00);
            foreach (bool merge in new[] { false, true })
            {
                target.copyPixels(source, new Rectangle(0.5, 0, 3, 2), new Point(-1.9, 1.5), null, null, merge);
                target.copyPixels(source, new Rectangle(1, -1, 9, 9), new Point(2, 2), null, null, merge);
                target.copyPixels(opaqueSource, opaqueSource.rect, new Point(3.7, -0.2), null, null, merge);
                target.copyPixels(source, source.rect, new Point(1, 0), alpha, new Point(0.9, -0.5), merge);
                target.copyPixels(source, new Rectangle(1, 0, 3, 2), new Point(0, 2), alpha, new Point(2, 1), merge);
                target.copyPixels(source, source.rect, new Point(0, 1), opaqueAlpha, null, merge);
                target.copyPixels(source, new Rectangle(1, 0, 2, 2), new Point(2, 0), source, new Point(1, 0), merge);
            }
            Assert.Equal(Stored(target), shadows[target]);
        }
        // 描き直しは控えだけを変え、元・alpha の画像は変えない。
        Assert.Equal(new uint[] { 0x00000000, 0x9B717171, 0xFF808080, 0x80800000, 0x80400000, 0x02010000, 0x06010000, 0xFFFF0000 }, Stored(source));
    }

    [Fact]
    public void 合成は指定の画像の格納値を別の列に代えて描き画像は変えない()
    {
        var environment = new FlashEnvironment();
        environment.Stage.quality = StageQuality.LOW;
        var screen = new BitmapData(environment, 2, 1, false, 0xFF102030);
        var shade = Pixels(environment, 1, 1, 0x80800000);
        var unshown = new BitmapData(environment, 1, 1, false, 0xFFFFFFFF);
        environment.Stage.addChild(new Bitmap(environment, screen) { x = 1 });
        environment.Stage.addChild(new Bitmap(environment, shade) { x = 2 });
        uint[] replacement = [0xFFAABBCC, 0xFF000010];
        var replaced = DisplayComposition.ComposeStageWithTexts(environment.Stage, 4, 1, 0x222222,
            new Dictionary<BitmapData, uint[]> { [screen] = replacement, [unshown] = [0xFF000000] });
        // x = 2 は半透明の赤（0x80800000）を、差し替えた 0xFF000010 へ blend_over（B: 0x10 × 128 >> 8 = 0x08）。
        Assert.Equal(new[] { 0xFF222222u, 0xFFAABBCC, 0xFF800008, 0xFF222222 }, replaced.Pixels);
        Assert.Equal(new[] { 0xFF102030u, 0xFF102030 }, Stored(screen));
        Assert.Equal(new[] { 0xFFAABBCCu, 0xFF000010 }, replacement);
        // 差し替えなし（0xFF102030 へ blend_over: R 0x80 + 0x08・G 0x10・B 0x18）。
        Assert.Equal(new[] { 0xFF222222u, 0xFF102030, 0xFF881018, 0xFF222222 },
            DisplayComposition.ComposeStageWithTexts(environment.Stage, 4, 1, 0x222222).Pixels);
    }

    [Fact]
    public void 合成は描いたBitmapの画像を最初に描いた順に重なりなく返す()
    {
        var environment = new FlashEnvironment();
        environment.Stage.quality = StageQuality.LOW;
        var a = new BitmapData(environment, 1, 1, false, 0xFF0000AA);
        var b = new BitmapData(environment, 1, 1, false, 0xFF0000BB);
        var unshown = new BitmapData(environment, 1, 1, false, 0xFF0000CC);
        var holder = new Sprite(environment);
        holder.addChild(new Bitmap(environment, b));
        holder.addChild(new Bitmap(environment));   // 画像の無い Bitmap
        environment.Stage.addChild(holder);
        environment.Stage.addChild(new Bitmap(environment, a) { x = 1000 });   // 画面の外
        environment.Stage.addChild(new Bitmap(environment, b) { x = 1 });
        _ = new Bitmap(environment, unshown);   // 表示リストの外
        Assert.Equal(new[] { b, a }, DisplayComposition.ComposeStageWithTexts(environment.Stage, 4, 1, 0x222222).Bitmaps);
        environment.Stage.removeChild(holder);
        Assert.Equal(new[] { a, b }, DisplayComposition.ComposeStageWithTexts(environment.Stage, 4, 1, 0x222222).Bitmaps);
    }

    [Fact]
    public void 口の有無でRecordsとBitmapDataのIdは変わらず口はRecordsEnabledによらず受ける()
    {
        (IReadOnlyList<FlashRecord> Records, int[] Ids) Run(IFlashDrawRecorder? recorder, bool recordsEnabled = true)
        {
            var environment = new FlashEnvironment { DrawRecorder = recorder, RecordsEnabled = recordsEnabled };
            var target = new BitmapData(environment, 3, 2, false, 0);
            var source = Pixels(environment, 2, 1, 0x80800000, 0xFF0000FF);
            var alpha = Pixels(environment, 2, 1, 0x80000000, 0xFF000000);
            target.fillRect(new Rectangle(0, 0, 2, 1), 0xFF102030);
            target.copyPixels(source, source.rect, new Point(1, 1), alpha, null, true);
            target.draw(source);
            var later = new BitmapData(environment, 1, 1);
            return (environment.Records, [target.Id, source.Id, alpha.Id, later.Id]);
        }
        var without = Run(null);
        Assert.Equal(new FlashRecord[]
        {
            new FillRectCall(1, new RectangleValue(0, 0, 2, 1), 0xFF102030),
            new CopyPixelsCall(1, 2, new RectangleValue(0, 0, 2, 1), new PointValue(1, 1), 3, null, true),
            new DrawCall(1, 2, null, null, null, null, false),
        }, without.Records);
        Assert.Equal(new[] { 1, 2, 3, 4 }, without.Ids);
        var recorder = new Recorder();
        var with = Run(recorder);
        Assert.Equal(without.Records, with.Records);
        Assert.Equal(without.Ids, with.Ids);
        Assert.Equal(2, recorder.Calls.Count);
        var quiet = new Recorder();
        Assert.Empty(Run(quiet, recordsEnabled: false).Records);
        Assert.Equal(2, quiet.Calls.Count);
    }
}
