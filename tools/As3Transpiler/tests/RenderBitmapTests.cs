using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 合成の、等倍で平行移動だけの画像の速いやり方（画素の手順と合成の最適化の plan Task 2）が、前の 1 画素ずつのループの写し（RenderBitmapOracle）と、
// 先の列の全部で同じ結果を出すこと。入口は公開の DisplayComposition.ComposeStage・ComposeStageWithTexts と BitmapData.draw。期待値は、描く順に
// 正解を呼んで組み立てる（行列の値はテストが場面から決める）。境目の場面は、正解の結果が場面の狙いどおりかも見る（コメントの手計算）。
public sealed class RenderBitmapTests
{
    private const uint BackgroundRgb = 0x224466;
    private const uint Background = 0xFF000000 | BackgroundRgb;

    // 1 枚の描画: 画像と、PixelSnapping の寄せの後の行列の値（移動は px）。
    private sealed record Layer(BitmapData Data, double Tx, double Ty, double A = 1, double B = 0, double C = 0, double D = 1);

    private static FlashEnvironment Low()
    {
        var environment = new FlashEnvironment();
        environment.Stage.quality = StageQuality.LOW;   // Main.as:212
        return environment;
    }

    // 透過の画像（格納値 = 乗算済みの ARGB をそのまま持つ）。
    private static BitmapData Transparent(FlashEnvironment environment, int width, params uint[] premultiplied) =>
        BitmapData.FromEmbeddedSymbol(environment, width, premultiplied.Length / width, premultiplied);

    // 不透明の画像（格納値 = α 255 と色）。
    private static BitmapData Opaque(FlashEnvironment environment, int width, params uint[] rgb)
    {
        var data = new BitmapData(environment, width, rgb.Length / width, false, 0);
        for (int i = 0; i < rgb.Length; i++) data.setPixel(i % width, i / width, rgb[i]);
        return data;
    }

    private static void Render(uint[] target, int width, int height, bool opaque, PixelRegion? clip, Layer layer, uint[] pixels) =>
        RenderBitmapOracle.RenderBitmap(target, width, height, opaque, clip, pixels, layer.Data.width, layer.Data.height,
            layer.A, layer.B, layer.C, layer.D, layer.Tx, layer.Ty);

    private static void AssertPixels(uint[] expected, uint[] actual, int width, string scene)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; i++)
            if (expected[i] != actual[i])
                Assert.Fail($"{scene} 画素 {i}（{i % width}, {i / width}）: 正解 {expected[i]:X8}・新しい {actual[i]:X8}");
    }

    // stage の合成が、背景へ layers を描く順に正解で重ねた物と全画素で同じか。画像の中身が変わらないことも見る。正解の結果の列を返す。
    private static uint[] AssertComposed(Stage stage, int width, int height, IReadOnlyList<Layer> layers,
        IReadOnlyDictionary<BitmapData, uint[]>? replacements = null, string scene = "")
    {
        var before = layers.Select(layer => layer.Data).Distinct().ToDictionary(data => data, data => (uint[])data.Surface.Pixels.Clone());
        var expected = new uint[width * height];
        Array.Fill(expected, Background);
        foreach (var layer in layers)
            Render(expected, width, height, opaque: true, clip: null, layer, replacements?.GetValueOrDefault(layer.Data) ?? layer.Data.Surface.Pixels);
        AssertPixels(expected, DisplayComposition.ComposeStageWithTexts(stage, width, height, BackgroundRgb, replacements).Pixels, width, scene);
        foreach (var (data, pixels) in before) Assert.Equal(pixels, data.Surface.Pixels);
        return expected;
    }

    // target.draw(source, matrix, clipRect) の結果が、先の今の画素へ layers を正解で重ねた物と全画素で同じか。正解の結果の列を返す。
    private static uint[] AssertDrawn(BitmapData target, IBitmapDrawable source, Matrix? matrix, Rectangle? clipRect, IReadOnlyList<Layer> layers, string scene = "")
    {
        var before = layers.Select(layer => layer.Data).Distinct().ToDictionary(data => data, data => (uint[])data.Surface.Pixels.Clone());
        var expected = (uint[])target.Surface.Pixels.Clone();
        // clipRect は整数の px（draw は偶数丸め）。
        PixelRegion? clip = clipRect is null
            ? null
            : new PixelRegion((int)clipRect.x, (int)clipRect.y, (int)(clipRect.x + clipRect.width), (int)(clipRect.y + clipRect.height));
        foreach (var layer in layers) Render(expected, target.width, target.height, opaque: !target.Transparent, clip, layer, layer.Data.Surface.Pixels);
        target.draw(source, matrix, null, null, clipRect);
        AssertPixels(expected, target.Surface.Pixels, target.width, scene);
        foreach (var (data, pixels) in before) Assert.Equal(pixels, data.Surface.Pixels);
        return expected;
    }

    // ---- 生成した場面

    // 格納値: 不透明な画像は α 255 と色。透過の画像は、0・α 255・α 254・α 1・中間の α（どれも乗算済み）。
    private static uint GeneratePixel(Random random, bool transparent)
    {
        uint color = (uint)random.Next(1 << 24);
        if (!transparent) return 0xFF000000 | color;
        uint Premultiplied(uint alpha) =>
            alpha << 24 | (uint)random.Next((int)alpha + 1) << 16 | (uint)random.Next((int)alpha + 1) << 8 | (uint)random.Next((int)alpha + 1);
        return random.Next(8) switch
        {
            0 or 1 => 0,
            2 or 3 => 0xFF000000 | color,
            4 => Premultiplied(254),
            5 => Premultiplied(1),
            _ => Premultiplied((uint)random.Next(1, 255)),
        };
    }

    // 画像: 1〜10 × 1〜8。3 つに 1 つは不透明、ほかは透過。
    private static BitmapData GenerateImage(FlashEnvironment environment, Random random)
    {
        int width = random.Next(1, 11), height = random.Next(1, 9);
        bool transparent = random.Next(3) != 0;
        var pixels = new uint[width * height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = GeneratePixel(random, transparent);
        return transparent ? Transparent(environment, width, pixels) : Opaque(environment, width, pixels);
    }

    // 差し替えの列: 画像と同じ寸法（列は寸法より長いことがある）。2 つに 1 つは、不変条件（成分が α 以下・α が 0 なら 0）に依らない全くの乱数の格納値
    // （α 0 で色が 0 でない・α より大きい成分を含む）。
    private static uint[] GenerateReplacement(BitmapData data, Random random)
    {
        bool wild = random.Next(2) == 0;
        var pixels = new uint[data.width * data.height + random.Next(4)];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = wild ? (uint)random.NextInt64(1L << 32) : GeneratePixel(random, transparent: true);
        return pixels;
    }

    // root の下へ、整数の位置の Bitmap を 1〜4 枚置く（描く順に返す）。親は、3 つに 1 つは前の画像と同じ容器、ほかは root から 0〜2 段の新しい容器
    // （整数の位置）。画像は、4 つに 1 つは前の画像と同じ物。置く先（root から見た整数の px）は、軸ごとに、10 に 1 つは遠くまで、10 に 2 つは範囲
    // （幅 × 高さ）の端に接するか 1 px 離れた外、ほかは範囲と重なる所。
    private static List<(BitmapData Data, int X, int Y, bool Nested)> PlaceBitmaps(FlashEnvironment environment, Random random, DisplayObjectContainer root,
        int width, int height)
    {
        var placed = new List<(BitmapData Data, int X, int Y, bool Nested)>();
        DisplayObjectContainer parent = root;
        int originX = 0, originY = 0;
        int count = random.Next(1, 5);
        for (int i = 0; i < count; i++)
        {
            if (i == 0 || random.Next(3) != 0)
            {
                (parent, originX, originY) = (root, 0, 0);
                for (int depth = random.Next(3); depth > 0; depth--)
                {
                    int cx = random.Next(-6, 7), cy = random.Next(-6, 7);
                    var container = new Sprite(environment) { x = cx, y = cy };
                    parent.addChild(container);
                    (parent, originX, originY) = (container, originX + cx, originY + cy);
                }
            }
            var data = placed.Count > 0 && random.Next(4) == 0 ? placed[random.Next(placed.Count)].Data : GenerateImage(environment, random);
            int Coordinate(int size, int imageSize) => random.Next(10) switch
            {
                0 => random.Next(-40, 41),
                1 => -imageSize - random.Next(2),
                2 => size + random.Next(2),
                _ => random.Next(-imageSize + 1, size),
            };
            int x = Coordinate(width, data.width), y = Coordinate(height, data.height);
            parent.addChild(new Bitmap(environment, data) { x = x - originX, y = y - originY });
            placed.Add((data, x, y, !ReferenceEquals(parent, root)));
        }
        return placed;
    }

    [Fact]
    public void 生成した合成の場面で正解と同じ()
    {
        var random = new Random(20261203);
        // 描いた画像の数（生成が偏っていないことを見る）: 画面の中に収まる・はみ出す・完全に外・容器の中・差し替えの列・透過・不透明。
        int inside = 0, clipped = 0, outside = 0, nested = 0, replaced = 0, transparent = 0, opaque = 0;
        for (int scene = 0; scene < 20000; scene++)
        {
            var environment = Low();
            int width = random.Next(1, 17), height = random.Next(1, 13);
            var placed = PlaceBitmaps(environment, random, environment.Stage, width, height);
            var replacements = new Dictionary<BitmapData, uint[]>();
            foreach (var (data, _, _, _) in placed)
                if (!replacements.ContainsKey(data) && random.Next(4) == 0) replacements[data] = GenerateReplacement(data, random);
            AssertComposed(environment.Stage, width, height, placed.Select(p => new Layer(p.Data, p.X, p.Y)).ToList(),
                replacements.Count > 0 ? replacements : null,
                $"場面 {scene}（画面 {width}×{height}・" + string.Join("・", placed.Select(p =>
                    $"{p.Data.width}×{p.Data.height} 透過 {p.Data.Transparent} ({p.X}, {p.Y}){(replacements.ContainsKey(p.Data) ? " 差し替え" : "")}")) + "）");
            foreach (var (data, x, y, inContainer) in placed)
            {
                if (x >= width || y >= height || x + data.width <= 0 || y + data.height <= 0) outside++;
                else if (x >= 0 && y >= 0 && x + data.width <= width && y + data.height <= height) inside++;
                else clipped++;
                if (inContainer) nested++;
                if (replacements.ContainsKey(data)) replaced++;
                _ = data.Transparent ? transparent++ : opaque++;
            }
        }
        Assert.True(inside > 500 && clipped > 500 && outside > 500 && nested > 500 && replaced > 500 && transparent > 500 && opaque > 500,
            $"中 {inside}・はみ出す {clipped}・外 {outside}・容器の中 {nested}・差し替え {replaced}・透過 {transparent}・不透明 {opaque}");
    }

    [Fact]
    public void 生成したDisplayObjectのdrawの場面で正解と同じ()
    {
        var random = new Random(20261204);
        // 場面の数: 先が透過で変わった・先が不透明で変わった・clipRect ありで変わった・行列ありで変わった・変わらない。
        int transparentTarget = 0, opaqueTarget = 0, clippedChange = 0, movedChange = 0, unchanged = 0;
        for (int scene = 0; scene < 20000; scene++)
        {
            var environment = Low();
            var target = GenerateImage(environment, random);
            // 根の自分の行列は使わない（operations.rs:1513-1518）ので、根の位置は結果に関わらない。
            var root = new Sprite(environment) { x = random.Next(-5, 6), y = random.Next(-5, 6) };
            // 行列: 3 つに 1 つは無し、ほかは整数の px の移動。
            int moveX = 0, moveY = 0;
            Matrix? matrix = null;
            if (random.Next(3) != 0)
            {
                (moveX, moveY) = (random.Next(-6, 7), random.Next(-6, 7));
                matrix = new Matrix(1, 0, 0, 1, moveX, moveY);
            }
            var placed = PlaceBitmaps(environment, random, root, target.width, target.height);
            // clipRect: 2 つに 1 つは無し、ほかは先の範囲の周りの矩形（幅か高さが 0・先の外へ出る物も）。
            Rectangle? clipRect = random.Next(2) == 0
                ? null
                : new Rectangle(random.Next(-3, target.width + 2), random.Next(-3, target.height + 2), random.Next(0, target.width + 4), random.Next(0, target.height + 4));
            var before = (uint[])target.Surface.Pixels.Clone();
            // 置く先（PlaceBitmaps の X・Y）は根から見た位置なので、行列の移動を足す。
            var expected = AssertDrawn(target, root, matrix, clipRect, placed.Select(p => new Layer(p.Data, p.X + moveX, p.Y + moveY)).ToList(),
                $"場面 {scene}（先 {target.width}×{target.height} 透過 {target.Transparent}・移動 ({moveX}, {moveY})・" +
                $"clipRect {(clipRect is null ? "なし" : $"({clipRect.x}, {clipRect.y}, {clipRect.width}, {clipRect.height})")}・" +
                string.Join("・", placed.Select(p => $"{p.Data.width}×{p.Data.height} 透過 {p.Data.Transparent} ({p.X}, {p.Y})")) + "）");
            if (expected.AsSpan().SequenceEqual(before))
            {
                unchanged++;
                continue;
            }
            _ = target.Transparent ? transparentTarget++ : opaqueTarget++;
            if (clipRect is not null) clippedChange++;
            if (matrix is not null) movedChange++;
        }
        Assert.True(transparentTarget > 500 && opaqueTarget > 500 && clippedChange > 500 && movedChange > 500 && unchanged > 500,
            $"透過の先 {transparentTarget}・不透明の先 {opaqueTarget}・clipRect あり {clippedChange}・行列あり {movedChange}・変わらない {unchanged}");
    }

    // ---- 境目の場面（合成）

    [Fact]
    public void 画面の端をまたぐ位置と画面の外の位置で正解と同じ()
    {
        // 3×2 の画像を 5×4 の画面の周りの全部の整数の位置へ置く。
        uint[] image = [0xFF000011, 0xFF000012, 0xFF000013, 0xFF000021, 0xFF000022, 0xFF000023];
        foreach (bool transparent in new[] { true, false })
            for (int y = -4; y <= 6; y++)
                for (int x = -5; x <= 7; x++)
                {
                    var environment = Low();
                    var data = transparent ? Transparent(environment, 3, image) : Opaque(environment, 3, image);
                    environment.Stage.addChild(new Bitmap(environment, data) { x = x, y = y });
                    var expected = AssertComposed(environment.Stage, 5, 4, [new Layer(data, x, y)], scene: $"透過 {transparent}・位置 ({x}, {y})");
                    // 覆う画素の数は、画像の範囲と画面の範囲の交わり。
                    int covered = Math.Max(0, Math.Min(5, x + 3) - Math.Max(0, x)) * Math.Max(0, Math.Min(4, y + 2) - Math.Max(0, y));
                    Assert.Equal(covered, expected.Count(pixel => pixel != Background));
                    switch (x, y)
                    {
                        case (-2, -1):   // 右下の texel だけが画面の左上に乗る
                            Assert.Equal(0xFF000023u, expected[0]);
                            break;
                        case (4, 3):   // 左上の texel だけが画面の右下に乗る
                            Assert.Equal(0xFF000011u, expected[3 * 5 + 4]);
                            break;
                        case (-3, 0) or (5, 0) or (0, -2) or (0, 4):   // 辺が画面の端に接するだけ
                            Assert.Equal(0, covered);
                            break;
                        case (1, 1):   // 中に収まる: (2, 2) は texel (1, 1)
                            Assert.Equal((0xFF000011u, 0xFF000022u, 0xFF000023u), (expected[1 * 5 + 1], expected[2 * 5 + 2], expected[2 * 5 + 3]));
                            break;
                    }
                }
    }

    [Fact]
    public void 遠い位置の画像は描かない()
    {
        // twips が int32 に収まる端の近く（±1e8 px）と、f32 の積で twips が偶数へ丸まる遠さ（±1e6 px）。
        foreach (var (x, y) in new[] { (1e8, 0d), (-1e8, 0d), (0d, 1e8), (0d, -1e8), (1e6, 1e6), (-1e6, -1e6), (100000d, 1d), (2d, -100000d) })
        {
            var environment = Low();
            var data = Opaque(environment, 2, 0x111111, 0x222222, 0x333333, 0x444444);
            environment.Stage.addChild(new Bitmap(environment, data) { x = x, y = y });
            var expected = AssertComposed(environment.Stage, 6, 5, [new Layer(data, x, y)], scene: $"位置 ({x}, {y})");
            Assert.All(expected, pixel => Assert.Equal(Background, pixel));
        }
    }

    [Fact]
    public void 透過の画像は元の画素ごとにblend_overで重なる()
    {
        // 下: 不透明の 4×1（0x405060）。上: 透過の 4×1 = 格納値 0・α 255・α 0x80 の赤・α 1 の黒。
        var environment = Low();
        var below = Opaque(environment, 4, 0x405060, 0x405060, 0x405060, 0x405060);
        var above = Transparent(environment, 4, 0x00000000, 0xFF112233, 0x80800000, 0x01000000);
        environment.Stage.addChild(new Bitmap(environment, below) { x = 1, y = 1 });
        environment.Stage.addChild(new Bitmap(environment, above) { x = 1, y = 1 });
        // 背景の上にも同じ透過の画像。
        environment.Stage.addChild(new Bitmap(environment, above) { x = 1, y = 3 });
        var expected = AssertComposed(environment.Stage, 6, 5, [new Layer(below, 1, 1), new Layer(above, 1, 1), new Layer(above, 1, 3)]);
        // 格納値 0 は先のまま、α 255 は元の格納値、α 0x80 は 0x80 + (0x40 × 128 >> 8) = 0xA0・0x50 × 128 >> 8 = 0x28・0x60 × 128 >> 8 = 0x30、
        // α 1 は 0x40 × 255 >> 8 = 0x3F・0x50 × 255 >> 8 = 0x4F・0x60 × 255 >> 8 = 0x5F。
        Assert.Equal(new[] { Background, 0xFF405060u, 0xFF112233u, 0xFFA02830u, 0xFF3F4F5Fu, Background }, expected[6..12]);
        // 背景 0x224466 の上: 0x80 + (0x22 × 128 >> 8) = 0x91・0x44 × 128 >> 8 = 0x22・0x66 × 128 >> 8 = 0x33、α 1 は 0x21・0x43・0x65。
        Assert.Equal(new[] { Background, Background, 0xFF112233u, 0xFF912233u, 0xFF214365u, Background }, expected[18..24]);
    }

    [Fact]
    public void 入れ子の容器の移動の和の位置へ描き後の画像が前の画像へ重なる()
    {
        var environment = Low();
        var outer = new Sprite(environment) { x = 3, y = 2 };
        var inner = new Sprite(environment) { x = -1, y = 4 };
        var first = Opaque(environment, 2, 0x0000A1, 0x0000A2, 0x0000A3, 0x0000A4);
        var second = Transparent(environment, 2, 0xFF0000B1, 0x00000000, 0x00000000, 0xFF0000B4);
        environment.Stage.addChild(outer);
        outer.addChild(inner);
        inner.addChild(new Bitmap(environment, first) { x = 2, y = -3 });   // (3 − 1 + 2, 2 + 4 − 3) = (4, 3)
        outer.addChild(new Bitmap(environment, second) { x = 2, y = 2 });   // (5, 4): first の右下の画素へ重なる
        var expected = AssertComposed(environment.Stage, 8, 6, [new Layer(first, 4, 3), new Layer(second, 5, 4)]);
        Assert.Equal((0xFF0000A1u, 0xFF0000A2u, 0xFF0000A3u, 0xFF0000B1u, Background, 0xFF0000B4u),
            (expected[3 * 8 + 4], expected[3 * 8 + 5], expected[4 * 8 + 4], expected[4 * 8 + 5], expected[5 * 8 + 5], expected[5 * 8 + 6]));
    }

    [Fact]
    public void 差し替えの列は格納値の代わりに描き画像を変えない()
    {
        var environment = Low();
        var swapped = Opaque(environment, 2, 0x111111, 0x222222);
        var kept = Opaque(environment, 1, 0x333333);
        environment.Stage.addChild(new Bitmap(environment, swapped) { x = 0, y = 0 });
        environment.Stage.addChild(new Bitmap(environment, kept) { x = 2, y = 0 });
        environment.Stage.addChild(new Bitmap(environment, swapped) { x = 3, y = 1 });   // 同じ画像を表示する 2 つ目（右の画素は画面の外）
        // 差し替えの列: α 255 と、α 0 で色のある格納値（blend_over は元の成分を足す: 0x22 + 0x10・0x44 + 0x20・0x66 + 0x30）。
        var replacements = new Dictionary<BitmapData, uint[]> { [swapped] = [0xFFABCDEF, 0x00102030] };
        Layer[] layers = [new Layer(swapped, 0, 0), new Layer(kept, 2, 0), new Layer(swapped, 3, 1)];
        var expected = AssertComposed(environment.Stage, 4, 2, layers, replacements);
        Assert.Equal(new[] { 0xFFABCDEFu, 0xFF326496u, 0xFF333333u, Background, Background, Background, Background, 0xFFABCDEFu }, expected);
        // 差し替えなしは格納値で描く。
        expected = AssertComposed(environment.Stage, 4, 2, layers);
        Assert.Equal(new[] { 0xFF111111u, 0xFF222222u, 0xFF333333u, Background, Background, Background, Background, 0xFF111111u }, expected);
        Assert.Equal(expected, DisplayComposition.ComposeStage(environment.Stage, 4, 2, BackgroundRgb));
    }

    // PixelSnapping auto（render/src/bitmap.rs:102-113）: 拡大が 0.999〜1.001 で回転・傾きが無ければ、拡大を 1 にし、移動を px で丸める（0.5 は 0 から
    // 遠い方）。寄せた後は整数の位置なので、速い道を通る。期待の位置は手計算（twips は 0 の方へ切り捨て）。
    [Fact]
    public void 小数の位置の画像は寄せた整数の位置で正解と同じ()
    {
        foreach (var (x, y, snappedX, snappedY) in new[]
                 {
                     (1.5, 0.5, 2, 1), (-0.5, -1.5, -1, -2), (1.25, 2.75, 1, 3), (0.45, -0.45, 0, 0), (2.55, -2.55, 3, -3), (-3.5, 1.49, -4, 1),
                 })
        {
            var environment = Low();
            var data = Transparent(environment, 2, 0xFF0000C1, 0x80404040, 0x00000000, 0xFF0000C4);
            environment.Stage.addChild(new Bitmap(environment, data) { x = x, y = y });
            AssertComposed(environment.Stage, 6, 5, [new Layer(data, snappedX, snappedY)], scene: $"位置 ({x}, {y})");
        }
        // 容器の拡大 0.9995（寄せて 1）: 容器 (1.25, 0) の中の (3, 2) は、twips で round(0.9995 × 60) + 25 = 85 → 4.25 px → 4、y は 40 → 2。
        {
            var environment = Low();
            var holder = new Sprite(environment) { x = 1.25, scaleX = 0.9995 };
            var data = Opaque(environment, 2, 0x0000D1, 0x0000D2);
            holder.addChild(new Bitmap(environment, data) { x = 3, y = 2 });
            environment.Stage.addChild(holder);
            var expected = AssertComposed(environment.Stage, 8, 4, [new Layer(data, 4, 2)]);
            Assert.Equal((Background, 0xFF0000D1u, 0xFF0000D2u, Background), (expected[2 * 8 + 3], expected[2 * 8 + 4], expected[2 * 8 + 5], expected[2 * 8 + 6]));
        }
        // draw の行列の小数の移動も、中の Bitmap で寄せる: (0.5, −0.5) + (1, 1) は twips で (30, 10) → (1.5, 0.5) px → (2, 1)。
        {
            var environment = Low();
            var root = new Sprite(environment);
            var data = Opaque(environment, 2, 0x0000E1, 0x0000E2);
            root.addChild(new Bitmap(environment, data) { x = 1, y = 1 });
            var target = new BitmapData(environment, 5, 3, true, 0);
            var expected = AssertDrawn(target, root, new Matrix(1, 0, 0, 1, 0.5, -0.5), null, [new Layer(data, 2, 1)]);
            Assert.Equal(new[] { 0u, 0u, 0xFF0000E1u, 0xFF0000E2u, 0u }, expected[5..10]);
        }
    }

    // 元が Bitmap そのものの draw は、draw の行列がそのまま画像の行列になる（根の自分の行列は使わない）。b・c が負の 0 でも (1, 0, 0, 1) と同じ結果。
    [Fact]
    public void 負の0のbとcの行列も整数の位置の画像として正解と同じ()
    {
        foreach (bool transparentTarget in new[] { true, false })
        {
            var environment = Low();
            var source = Transparent(environment, 2, 0xFF0000C1, 0x80404040, 0x00000000, 0xFF0000C4);
            var target = new BitmapData(environment, 4, 3, transparentTarget, 0xFF224466);
            var expected = AssertDrawn(target, new Bitmap(environment, source) { x = 7, y = 7 }, new Matrix(1, -0.0, -0.0, 1, 2, -1), null,
                [new Layer(source, 2, -1, B: -0.0, C: -0.0)], $"先の透過 {transparentTarget}");
            // 画像の下の行だけが先の上の行の右の 2 画素に乗る: 格納値 0 は先のまま、α 255 は元の格納値。
            Assert.Equal(new[] { 0xFF224466u, 0xFF224466u, 0xFF224466u, 0xFF0000C4u }, expected[..4]);
            Assert.All(expected[4..], pixel => Assert.Equal(0xFF224466u, pixel));
        }
    }

    // ---- 速い道に入らない行列（前のループのまま）

    [Fact]
    public void 拡大した画像は整数の位置でも小数の位置でも正解と同じ()
    {
        foreach (var (holderX, holderY, x, y, tx, ty) in new[]
                 {
                     (4d, 1d, 0d, 0d, 4d, 1d),   // 整数の位置
                     (3d, 1d, 1.25, 0.25, 5.5, 1.25),   // 拡大があるので寄せない: twips で 2 × 25 + 60 = 110・5 + 20 = 25
                     (-2d, 1d, 0.5, 0.5, -1d, 1.5),   // 左へはみ出す: twips で 2 × 10 − 40 = −20・10 + 20 = 30
                 })
        {
            var environment = Low();
            var holder = new Sprite(environment) { x = holderX, y = holderY, scaleX = 2 };
            var data = Transparent(environment, 3, 0xFF0000F1, 0x80404040, 0xFF0000F3, 0x00000000, 0xFF0000F5, 0x40102030);
            holder.addChild(new Bitmap(environment, data) { x = x, y = y });
            environment.Stage.addChild(holder);
            var expected = AssertComposed(environment.Stage, 12, 5, [new Layer(data, tx, ty, A: 2)], scene: $"容器 ({holderX}, {holderY})・位置 ({x}, {y})");
            Assert.Contains(0xFF0000F1u, expected);
        }
    }

    [Fact]
    public void 回転と拡大の行列のdrawは正解と同じ()
    {
        uint[] image = [0xFF000011, 0x80404040, 0xFF000013, 0x00000000, 0xFF000022, 0x40102030];
        double cos = Math.Cos(Math.PI / 6) * 1.5, sin = Math.Sin(Math.PI / 6) * 1.5;
        foreach (bool transparentTarget in new[] { true, false })
            foreach (var clipRect in new Rectangle?[] { null, new Rectangle(1, 1, 5, 4) })
            {
                string scene = $"先の透過 {transparentTarget}・clipRect {(clipRect is null ? "なし" : "あり")}";
                // 元が BitmapData（画素へ寄せない）: 90 度の回転・拡大と小数の移動・30 度の回転と 1.5 倍。行列の a〜d は f32、移動は twips へ 0 の方へ切り捨て。
                foreach (var matrix in new[] { new Matrix(0, 1, -1, 0, 5, 1), new Matrix(2, 0, 0, 3, 0.5, 0.25), new Matrix(cos, sin, -sin, cos, 3.3, 0.7) })
                {
                    var environment = Low();
                    var source = Transparent(environment, 3, image);
                    var target = new BitmapData(environment, 8, 7, transparentTarget, 0xFF224466);
                    var before = (uint[])target.Surface.Pixels.Clone();
                    var layer = new Layer(source, Math.Truncate(matrix.tx * 20) / 20, Math.Truncate(matrix.ty * 20) / 20,
                        (float)matrix.a, (float)matrix.b, (float)matrix.c, (float)matrix.d);
                    var expected = AssertDrawn(target, source, matrix, clipRect, [layer], $"{scene}・行列 ({matrix.a}, {matrix.b}, {matrix.c}, {matrix.d}, {matrix.tx}, {matrix.ty})");
                    Assert.NotEqual(before, expected);
                }
                // 元が DisplayObject: 中の Bitmap (2, 1) を 90 度に回す。子の行列は (0, 1, −1, 0) で、移動は 0 × 2 − 1 × 1 + 5 = 4・1 × 2 + 0 × 1 + 0 = 2。
                {
                    var environment = Low();
                    var root = new Sprite(environment);
                    var source = Transparent(environment, 3, image);
                    root.addChild(new Bitmap(environment, source) { x = 2, y = 1 });
                    var target = new BitmapData(environment, 8, 7, transparentTarget, 0xFF224466);
                    var expected = AssertDrawn(target, root, new Matrix(0, 1, -1, 0, 5, 0), clipRect, [new Layer(source, 4, 2, A: 0, B: 1, C: -1, D: 0)], scene);
                    // texel (0, 0) は (4, 2) から左下へ: 画素 (3, 2)。texel (2, 0) は画素 (3, 4)。
                    Assert.Equal((0xFF000011u, 0xFF000013u), (expected[2 * 8 + 3], expected[4 * 8 + 3]));
                }
            }
    }

    // ---- 境目の場面（draw）

    [Fact]
    public void 整数の位置のDisplayObjectのdrawはclipRectの中だけを先の透過に合わせて重ねる()
    {
        foreach (bool transparentTarget in new[] { true, false })
        {
            var environment = Low();
            var root = new Sprite(environment) { x = 9, y = 9 };   // 根の位置は使わない
            var holder = new Sprite(environment) { x = 1, y = 0 };
            var source = Transparent(environment, 3, 0xFF112233, 0x80800000, 0x00000000, 0x01000000, 0xFF445566, 0x80000080);
            root.addChild(holder);
            holder.addChild(new Bitmap(environment, source) { x = -2, y = 1 });   // 行列 (2, −1) を足して (1, 0)
            // 先 5×3: 透過は格納値 0x80404040（α 0x80）、不透明は 0x405060。
            BitmapData NewTarget() => new(environment, 5, 3, transparentTarget, transparentTarget ? 0x80808080 : 0xFF405060);
            var target = NewTarget();
            uint fill = target.ReadStored(0, 0);
            Assert.Equal(transparentTarget ? 0x80404040u : 0xFF405060u, fill);
            var matrix = new Matrix(1, 0, 0, 1, 2, -1);
            // clipRect なし: 画像の 3×2 が (1, 0) から。
            var expected = AssertDrawn(target, root, matrix, null, [new Layer(source, 1, 0)], $"先の透過 {transparentTarget}");
            if (transparentTarget)
                // 透過の先は α も合成する: α 0x80 の赤は 0x80 + (0x80 × 128 >> 8) = 0xC0・0x80 + 0x20・0x20・0x20、格納値 0 は先のまま、
                // α 1 は 0x01 + (0x80 × 255 >> 8) = 0x80・0x40 × 255 >> 8 = 0x3F。
                Assert.Equal(new[] { fill, 0xFF112233u, 0xC0A02020u, fill, fill, fill, 0x803F3F3Fu, 0xFF445566u, 0xC02020A0u, fill, fill, fill, fill, fill, fill }, expected);
            else
                // 不透明の先は α を 255 にする（格納値 0 を重ねた所も）。
                Assert.Equal(new[] { fill, 0xFF112233u, 0xFFA02830u, fill, fill, fill, 0xFF3F4F5Fu, 0xFF445566u, 0xFF2028B0u, fill, fill, fill, fill, fill, fill }, expected);
            // clipRect あり（新しい先）: 中心が (2, 1)〜(4, 3) の中の画素だけ = 画素 (2, 1)・(3, 1)。
            target = NewTarget();
            expected = AssertDrawn(target, root, matrix, new Rectangle(2, 1, 2, 2), [new Layer(source, 1, 0)], $"先の透過 {transparentTarget}・clipRect");
            Assert.Equal(new[] { 7, 8 }, Enumerable.Range(0, 15).Where(i => expected[i] != fill));
            // 幅 0 の clipRect と、先の外の clipRect は何も描かない。
            foreach (var empty in new[] { new Rectangle(2, 1, 0, 2), new Rectangle(5, 0, 3, 3), new Rectangle(-4, -4, 4, 4) })
                Assert.Equal(expected, AssertDrawn(target, root, matrix, empty, [new Layer(source, 1, 0)], $"先の透過 {transparentTarget}・空の clipRect"));
        }
    }
}
