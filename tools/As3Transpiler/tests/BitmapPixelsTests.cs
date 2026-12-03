using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// copyPixels の画素の手順の速いやり方（画素の手順と合成の最適化の plan Task 1）が、前の 1 画素ずつのループの写し（BitmapPixelsOracle）と、先の列の全部で
// 同じ結果を出すこと。期待値は正解から出す。境目の場面は、正解の結果が場面の狙いどおりかも見る（コメントの手計算）。
public sealed class BitmapPixelsTests
{
    private static PixelSurface Surface(bool transparent, int width, params uint[] pixels) => new(pixels, width, pixels.Length / width, transparent);

    private static PixelRegion Rect(int x, int y, int width, int height) => new(x, y, x + width, y + height);

    // 正解と公開の CopyPixels を同じ入力（先の列はそれぞれの写し）で呼び、先の列の全部（寸法より後ろの余りも）が同じか。元・alpha の列が変わらないことも
    // 見る。正解の結果の列を返す。
    private static uint[] AssertSame(PixelSurface target, PixelSurface source, PixelRegion sourceRect, int destX, int destY,
        PixelSurface? alpha = null, int alphaX = 0, int alphaY = 0, bool mergeAlpha = false, string scene = "")
    {
        var expected = target with { Pixels = (uint[])target.Pixels.Clone() };
        var actual = target with { Pixels = (uint[])target.Pixels.Clone() };
        var sourceBefore = (uint[])source.Pixels.Clone();
        var alphaBefore = (uint[]?)alpha?.Pixels.Clone();
        BitmapPixelsOracle.CopyPixels(expected, source, sourceRect, destX, destY, alpha, alphaX, alphaY, mergeAlpha);
        BitmapPixels.CopyPixels(actual, source, sourceRect, destX, destY, alpha, alphaX, alphaY, mergeAlpha);
        for (int i = 0; i < expected.Pixels.Length; i++)
            if (expected.Pixels[i] != actual.Pixels[i])
                Assert.Fail($"{scene} 画素 {i}（{i % target.Width}, {i / target.Width}）: 正解 {expected.Pixels[i]:X8}・新しい {actual.Pixels[i]:X8}");
        Assert.Equal(sourceBefore, source.Pixels);
        if (alpha is { } alphaSurface) Assert.Equal(alphaBefore, alphaSurface.Pixels);
        return expected.Pixels;
    }

    [Fact]
    public void 生成した場面で正解と同じ()
    {
        var random = new Random(20261203);
        // 場面の種類ごとの、先が変わった場面の数（生成が偏っていないことを見る）: 複写・合成・透過の alpha の画像・不透明な alpha の画像・変わらない。
        int copied = 0, blended = 0, alphaTransparent = 0, alphaOpaque = 0, unchanged = 0;
        for (int scene = 0; scene < 20000; scene++)
        {
            var target = GenerateSurface(random);
            var source = GenerateSurface(random);
            // alpha の画像: なし・透過・不透明・元と同じ面（原点は元の矩形の左上とは限らない）。
            PixelSurface? alpha = random.Next(5) switch
            {
                0 or 1 => null,
                2 => GenerateSurface(random) with { Transparent = true },
                3 => GenerateSurface(random) with { Transparent = false },
                _ => source,
            };
            // 座標（元の矩形の左上・置き場所・alpha の原点）: 6 つに 5 つは範囲の中か 1 つ手前、ほかは範囲の外まで（負の座標を含む）。
            int Coordinate(int size) => random.Next(6) == 0 ? random.Next(-6, size + 4) : random.Next(-1, size);
            // 元の矩形の幅と高さ: 4 つに 1 つは 0 以下か 1、ほかは範囲の外へ出る大きさまで。
            int Size(int size) => random.Next(4) == 0 ? random.Next(-2, 2) : random.Next(1, size + 6);
            var sourceRect = Rect(Coordinate(source.Width), Coordinate(source.Height), Size(source.Width), Size(source.Height));
            int destX = Coordinate(target.Width), destY = Coordinate(target.Height);
            // alpha の原点は、8 つに 1 つは遠い外。
            int Origin(int size) => random.Next(8) == 0 ? random.Next(2) == 0 ? -1000 : 1000 : Coordinate(size);
            int alphaX = alpha is { } a ? Origin(a.Width) : 0, alphaY = alpha is { } b ? Origin(b.Height) : 0;
            bool mergeAlpha = random.Next(2) == 0;

            var before = (uint[])target.Pixels.Clone();
            var expected = AssertSame(target, source, sourceRect, destX, destY, alpha, alphaX, alphaY, mergeAlpha,
                $"場面 {scene}（先 {target.Width}×{target.Height} 透過 {target.Transparent}・元 {source.Width}×{source.Height} 透過 {source.Transparent}・" +
                $"矩形 {sourceRect}・置き場所 ({destX}, {destY})・alpha {(alpha is { } s ? $"{s.Width}×{s.Height} 透過 {s.Transparent} 原点 ({alphaX}, {alphaY})" : "なし")}・" +
                $"mergeAlpha {mergeAlpha}）");
            if (expected.AsSpan().SequenceEqual(before)) unchanged++;
            else if (alpha is { } surface) _ = surface.Transparent ? alphaTransparent++ : alphaOpaque++;
            else if (source.Transparent && (!target.Transparent || mergeAlpha)) blended++;
            else copied++;
        }
        Assert.True(copied > 500 && blended > 500 && alphaTransparent > 500 && alphaOpaque > 500 && unchanged > 500,
            $"複写 {copied}・合成 {blended}・透過の alpha {alphaTransparent}・不透明な alpha {alphaOpaque}・変わらない {unchanged}");
    }

    // 面: 1〜10 × 1〜8、透過か不透明。列は寸法より長いことがある（Host の補間は ArrayPool から借りた列を渡す）。4 つに 1 つは、不変条件（透過は成分が α
    // 以下で α が 0 なら 0、不透明は α が 255）に依らない全くの乱数の格納値。
    private static PixelSurface GenerateSurface(Random random)
    {
        int width = random.Next(1, 11), height = random.Next(1, 9);
        bool transparent = random.Next(2) == 0, wild = random.Next(4) == 0;
        var pixels = new uint[width * height + random.Next(4)];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = wild ? (uint)random.NextInt64(1L << 32) : GeneratePixel(random, transparent);
        return new PixelSurface(pixels, width, height, transparent);
    }

    // 格納値: 不透明な面は α = 255 と色。透過の面は、0・α 255・α 254・α 1・中間の α（乗算済み）・α 0 で色が 0 でない・α より大きい成分。
    private static uint GeneratePixel(Random random, bool transparent)
    {
        uint color = (uint)random.Next(1 << 24);
        if (!transparent) return 0xFF000000 | color;
        uint Premultiplied(uint alpha) =>
            alpha << 24 | (uint)random.Next((int)alpha + 1) << 16 | (uint)random.Next((int)alpha + 1) << 8 | (uint)random.Next((int)alpha + 1);
        return random.Next(10) switch
        {
            0 or 1 => 0,
            2 or 3 => 0xFF000000 | color,
            4 => Premultiplied(254),
            5 => Premultiplied(1),
            6 or 7 => Premultiplied((uint)random.Next(1, 255)),
            8 => color,
            _ => (uint)random.Next(1, 255) << 24 | color,
        };
    }

    [Fact]
    public void 合成する元のαと成分の全部で正解と同じ()
    {
        // 元の画素 (x, y) は α = y・成分 = x（α より大きい成分・α 0 で色が 0 でない格納値を含む）。先は不透明と、透過（mergeAlpha）。
        var source = new uint[256 * 256];
        var opaque = new uint[256 * 256];
        var transparent = new uint[256 * 256];
        var random = new Random(1);
        for (int y = 0; y < 256; y++)
            for (int x = 0; x < 256; x++)
            {
                source[y * 256 + x] = (uint)y << 24 | (uint)x << 16 | (uint)x << 8 | (uint)x;
                opaque[y * 256 + x] = 0xFF000000 | (uint)random.Next(1 << 24);
                transparent[y * 256 + x] = GeneratePixel(random, transparent: true);
            }
        AssertSame(Surface(false, 256, opaque), Surface(true, 256, source), Rect(0, 0, 256, 256), 0, 0);
        AssertSame(Surface(true, 256, transparent), Surface(true, 256, source), Rect(0, 0, 256, 256), 0, 0, mergeAlpha: true);
    }

    [Fact]
    public void 非乗算へ戻す元のαと成分の全部で正解と同じ()
    {
        // 元の画素 (x, y) は α = y・赤 = x・緑 = 255 − x・青 = x と y から作った値。alpha の画像は、不透明（読まない）と、透過で α が画素ごとに違う物。
        var source = new uint[256 * 256];
        var alpha = new uint[256 * 256];
        for (int y = 0; y < 256; y++)
            for (int x = 0; x < 256; x++)
            {
                source[y * 256 + x] = (uint)y << 24 | (uint)x << 16 | (uint)(255 - x) << 8 | (uint)((x * 7 + y * 13) & 0xFF);
                alpha[y * 256 + x] = (uint)((x * 31 + y * 17) & 0xFF) << 24;
            }
        var target = new uint[256 * 256];
        Array.Fill(target, 0xFF336699);
        foreach (bool sourceTransparent in new[] { true, false })
        {
            AssertSame(Surface(true, 256, target), Surface(sourceTransparent, 256, source), Rect(0, 0, 256, 256), 0, 0, Surface(false, 1, 0xFF000000u));
            AssertSame(Surface(true, 256, target), Surface(sourceTransparent, 256, source), Rect(0, 0, 256, 256), 0, 0, Surface(true, 256, alpha));
            AssertSame(Surface(false, 256, target), Surface(sourceTransparent, 256, source), Rect(0, 0, 256, 256), 0, 0, Surface(true, 256, alpha));
        }
    }

    [Fact]
    public void 合成で元の格納値が0なら先はそのままで不透明な先はαだけ255になる()
    {
        var source = Surface(true, 3, 0, 0, 0);
        // 不透明な先（2 つ目・3 つ目は α が 255 でない格納値。α だけが 255 になることを見分ける）。
        var expected = AssertSame(Surface(false, 3, 0xFF112233, 0x00112233, 0x80445566), source, Rect(0, 0, 3, 1), 0, 0);
        Assert.Equal(new uint[] { 0xFF112233, 0xFF112233, 0xFF445566 }, expected);
        // 透過の先（mergeAlpha）はそのまま。
        expected = AssertSame(Surface(true, 3, 0x80402010, 0, 0xFF010203), source, Rect(0, 0, 3, 1), 0, 0, mergeAlpha: true);
        Assert.Equal(new uint[] { 0x80402010, 0, 0xFF010203 }, expected);
    }

    [Fact]
    public void 合成で元のαが255なら元の格納値になる()
    {
        var source = Surface(true, 3, 0xFF102030, 0xFFFFFFFF, 0xFF000000);
        var expected = AssertSame(Surface(false, 3, 0xFFAABBCC, 0xFFAABBCC, 0xFFAABBCC), source, Rect(0, 0, 3, 1), 0, 0);
        Assert.Equal(new uint[] { 0xFF102030, 0xFFFFFFFF, 0xFF000000 }, expected);
        expected = AssertSame(Surface(true, 3, 0x80404040, 0, 0xFFFFFFFF), source, Rect(0, 0, 3, 1), 0, 0, mergeAlpha: true);
        Assert.Equal(new uint[] { 0xFF102030, 0xFFFFFFFF, 0xFF000000 }, expected);
    }

    [Fact]
    public void 合成で元のαが254なら先の成分が残る()
    {
        // inverse = 256 − 254 = 2。不透明な先 FFFFFFFF: 各成分 元 + ((255 × 2) >> 8) = 元 + 1、α は 255。
        var expected = AssertSame(Surface(false, 1, 0xFFFFFFFF), Surface(true, 1, 0xFE102030), Rect(0, 0, 1, 1), 0, 0);
        Assert.Equal(new uint[] { 0xFF112131 }, expected);
        // 透過の先（mergeAlpha）: 40404040 は (64 × 2) >> 8 = 0 で元のまま（α も 254）、80808080 は (128 × 2) >> 8 = 1 で α も成分も + 1。
        expected = AssertSame(Surface(true, 2, 0x40404040, 0x80808080), Surface(true, 2, 0xFE102030, 0xFE102030), Rect(0, 0, 2, 1), 0, 0, mergeAlpha: true);
        Assert.Equal(new uint[] { 0xFE102030, 0xFF112131 }, expected);
    }

    [Fact]
    public void 合成で元のαが0で成分が0でない格納値は先へ足される()
    {
        // inverse = 256。各成分 元 + ((先 × 256) >> 8) = 元 + 先。不透明な先は α が 255、透過の先（mergeAlpha）は α が 0 + 先の α。
        var expected = AssertSame(Surface(false, 1, 0xFF010203), Surface(true, 1, 0x00102030), Rect(0, 0, 1, 1), 0, 0);
        Assert.Equal(new uint[] { 0xFF112233 }, expected);
        expected = AssertSame(Surface(true, 1, 0x40010203), Surface(true, 1, 0x00102030), Rect(0, 0, 1, 1), 0, 0, mergeAlpha: true);
        Assert.Equal(new uint[] { 0x40112233 }, expected);
        // 255 を超える和は上の成分へあふれる（255 + 255 = 0x1FE を 16・8・0 ビットずらして重ねる: FF000000 | 01FE0000 | 0001FE00 | 000001FE）。
        expected = AssertSame(Surface(false, 1, 0xFFFFFFFF), Surface(true, 1, 0x00FFFFFF), Rect(0, 0, 1, 1), 0, 0);
        Assert.Equal(new uint[] { 0xFFFFFFFE }, expected);
    }

    [Fact]
    public void 合成しない写しは範囲の中だけ格納値をそのまま写す()
    {
        const uint T = 0xAAAAAAAA;
        // 元 3×2。0・α が 0 で色が 0 でない値・α より大きい成分もそのまま写る。
        uint[] s = [0x00000000, 0x00123456, 0x40FFFFFF, 0xFF102030, 0x80402010, 0x01010101];
        uint[] Target() => Enumerable.Repeat(T, 12).ToArray();
        // 透過 → 透過（mergeAlpha なし）。矩形 (1, 0) から 4×4 を (2, 1) へ: 元の列 1〜2・行 0〜1 が、先の列 2〜3・行 1〜2 へ。
        var expected = AssertSame(Surface(true, 4, Target()), Surface(true, 3, s), Rect(1, 0, 4, 4), 2, 1);
        Assert.Equal(new uint[] { T, T, T, T, T, T, s[1], s[2], T, T, s[4], s[5] }, expected);
        // 不透明な元は mergeAlpha でも合成しない。矩形 (−1, −1) から 3×2 を (0, 0) へ: 元の (0, 0)・(1, 0) が先の (1, 1)・(2, 1) へ。
        expected = AssertSame(Surface(false, 4, Target()), Surface(false, 3, s), Rect(-1, -1, 3, 2), 0, 0, mergeAlpha: true);
        Assert.Equal(new uint[] { T, T, T, T, T, s[0], s[1], T, T, T, T, T }, expected);
        // 置き場所が負: 矩形の全体 3×2 を (−2, −1) へ。元の (2, 1) だけが先の (0, 0) へ。
        expected = AssertSame(Surface(true, 4, Target()), Surface(true, 3, s), Rect(0, 0, 3, 2), -2, -1);
        Assert.Equal(new uint[] { s[5], T, T, T, T, T, T, T, T, T, T, T }, expected);
    }

    [Fact]
    public void alphaの画像のαで乗算し直して置き換える()
    {
        const uint T = 0x11111111;
        PixelSurface Target() => Surface(true, 1, T);
        var opaqueAlpha = Surface(false, 1, 0xFF000000u);
        // 透過の元 80402010（α 128）を非乗算へ戻すと 128（127.5 の丸め。127 でも乗算の結果は同じ）・64・32。
        // alpha の α が 255: 元の α 128 で乗算し直す → (128 × 128 + 127) ÷ 255 = 64・(64 × 128 + 127) ÷ 255 = 32・(32 × 128 + 127) ÷ 255 = 16。
        var expected = AssertSame(Target(), Surface(true, 1, 0x80402010), Rect(0, 0, 1, 1), 0, 0, Surface(true, 1, 0xFF000000u));
        Assert.Equal(new uint[] { 0x80402010 }, expected);
        // alpha の α が 128: (128 × 128) >> 8 = 64 で乗算し直す → 32・(64 × 64 + 127) ÷ 255 = 16・(32 × 64 + 127) ÷ 255 = 8。
        expected = AssertSame(Target(), Surface(true, 1, 0x80402010), Rect(0, 0, 1, 1), 0, 0, Surface(true, 1, 0x80000000u));
        Assert.Equal(new uint[] { 0x40201008 }, expected);
        // 不透明な元 FF804020 と透過の alpha（α 128）: alpha の α で乗算する → 64・32・16。
        expected = AssertSame(Target(), Surface(false, 1, 0xFF804020), Rect(0, 0, 1, 1), 0, 0, Surface(true, 1, 0x80000000u));
        Assert.Equal(new uint[] { 0x80402010 }, expected);
        // 不透明な alpha の画像: 透過の元は元の α、不透明な元は 255。
        expected = AssertSame(Target(), Surface(true, 1, 0x80402010), Rect(0, 0, 1, 1), 0, 0, opaqueAlpha);
        Assert.Equal(new uint[] { 0x80402010 }, expected);
        expected = AssertSame(Target(), Surface(false, 1, 0xFF804020), Rect(0, 0, 1, 1), 0, 0, opaqueAlpha);
        Assert.Equal(new uint[] { 0xFF804020 }, expected);
    }

    [Fact]
    public void alphaの画像つきで元のαが0や成分がαより大きい格納値()
    {
        const uint T = 0x11111111;
        PixelSurface Target() => Surface(true, 1, T);
        var opaqueAlpha = Surface(false, 1, 0xFF000000u);
        // 透過の元の α 0・色あり: 決めた α は 0 で、乗算すると全部 0（先は 0 に置き換わる）。
        var expected = AssertSame(Target(), Surface(true, 1, 0x00102030), Rect(0, 0, 1, 1), 0, 0, Surface(true, 1, 0xFF000000u));
        Assert.Equal(new uint[] { 0 }, expected);
        // 不透明な元の格納値の α が 0（不変条件の外）と不透明な alpha: 決めた α は 255。非乗算は 0 でない成分 ÷ 0 = 無限大 → 255、0 ÷ 0 = NaN → 0。
        expected = AssertSame(Target(), Surface(false, 1, 0x00102000), Rect(0, 0, 1, 1), 0, 0, opaqueAlpha);
        Assert.Equal(new uint[] { 0xFFFFFF00 }, expected);
        // α 64 より大きい成分: 255 ÷ (64 ÷ 255) と 128 ÷ (64 ÷ 255) は 255 を超えて 255、32 は 128（127.5 の丸め。127 でも同じ）。
        // α 64 で乗算し直す → (255 × 64 + 127) ÷ 255 = 64・64・32。
        expected = AssertSame(Target(), Surface(true, 1, 0x40FF8020), Rect(0, 0, 1, 1), 0, 0, opaqueAlpha);
        Assert.Equal(new uint[] { 0x40404020 }, expected);
    }

    [Fact]
    public void alphaの画像つきはmergeAlphaか不透明な先なら合成する()
    {
        var source = Surface(true, 1, 0x80402010);
        var alpha = Surface(true, 1, 0xFF000000u);
        // 乗算し直した 80402010 を重ねる（inverse = 128）。不透明な先 FF000000: α 128 + ((255 × 128) >> 8) = 255、成分はそのまま。
        var expected = AssertSame(Surface(false, 1, 0xFF000000u), source, Rect(0, 0, 1, 1), 0, 0, alpha);
        Assert.Equal(new uint[] { 0xFF402010 }, expected);
        // 不透明な先 FFFFFFFF: 各成分 + 127。
        expected = AssertSame(Surface(false, 1, 0xFFFFFFFF), source, Rect(0, 0, 1, 1), 0, 0, alpha);
        Assert.Equal(new uint[] { 0xFFBF9F8F }, expected);
        // 透過の先 80808080 と mergeAlpha: α 128 + ((128 × 128) >> 8) = 192、各成分 + 64。mergeAlpha なしは置き換え。
        expected = AssertSame(Surface(true, 1, 0x80808080), source, Rect(0, 0, 1, 1), 0, 0, alpha, mergeAlpha: true);
        Assert.Equal(new uint[] { 0xC0806050 }, expected);
        expected = AssertSame(Surface(true, 1, 0x80808080), source, Rect(0, 0, 1, 1), 0, 0, alpha);
        Assert.Equal(new uint[] { 0x80402010 }, expected);
    }

    [Fact]
    public void alphaの画像つきは先と元と透過のalphaの画像の範囲の外を飛ばす()
    {
        const uint T = 0x11111111;
        PixelSurface Target() => Surface(true, 4, T, T, T, T);
        uint[] s = [0xFF000001, 0xFF000002, 0xFF000003, 0xFF000004];
        var source = Surface(false, 4, s);
        var opaqueAlpha = Surface(false, 2, 0xFF000000u, 0xFF000000u);
        var transparentAlpha = Surface(true, 2, 0xFF000000u, 0xFF000000u);
        // 透過の alpha（2×1）の原点 (−1, 0): 矩形の列 1・2 だけが alpha の範囲の中。
        var expected = AssertSame(Target(), source, Rect(0, 0, 4, 1), 0, 0, transparentAlpha, -1, 0);
        Assert.Equal(new uint[] { T, s[1], s[2], T }, expected);
        // 透過の alpha の原点の行が範囲の外: 何も書かない。
        expected = AssertSame(Target(), source, Rect(0, 0, 4, 1), 0, 0, transparentAlpha, 0, 1);
        Assert.Equal(new uint[] { T, T, T, T }, expected);
        // 不透明な alpha は読まないので、原点が範囲の外でも飛ばさない。
        expected = AssertSame(Target(), source, Rect(0, 0, 4, 1), 0, 0, opaqueAlpha, -100, 50);
        Assert.Equal(s, expected);
        // 先の範囲: 置き場所 (−1, 0) で、矩形の列 1〜3 が先の列 0〜2 へ。
        expected = AssertSame(Target(), source, Rect(0, 0, 4, 1), -1, 0, opaqueAlpha);
        Assert.Equal(new uint[] { s[1], s[2], s[3], T }, expected);
        // 元の範囲: 矩形 (2, 0) から幅 4 は、列 0・1（元の 2・3）だけ。矩形 (−2, 0) から幅 4 は、列 2・3（元の 0・1）だけ。
        expected = AssertSame(Target(), source, Rect(2, 0, 4, 1), 0, 0, opaqueAlpha);
        Assert.Equal(new uint[] { s[2], s[3], T, T }, expected);
        expected = AssertSame(Target(), source, Rect(-2, 0, 4, 1), 0, 0, opaqueAlpha);
        Assert.Equal(new uint[] { T, T, s[0], s[1] }, expected);
    }

    [Fact]
    public void 幅か高さが0以下の矩形は何も書かない()
    {
        const uint T = 0x11111111;
        uint[] unchanged = [T, T, T, T, T, T, T, T];
        var source = Surface(true, 4, 0xFF000001, 0xFF000002, 0xFF000003, 0xFF000004, 0xFF000005, 0xFF000006, 0xFF000007, 0xFF000008);
        PixelSurface?[] alphas = [null, Surface(true, 4, new uint[8]), Surface(false, 4, new uint[8])];
        PixelRegion[] rects = [Rect(1, 0, 0, 2), Rect(2, 0, -1, 2), Rect(0, 1, 4, 0), Rect(0, 1, 4, -1), Rect(3, 1, -2, -1)];
        foreach (var alpha in alphas)
            foreach (var rect in rects)
                foreach (bool mergeAlpha in new[] { false, true })
                    Assert.Equal(unchanged, AssertSame(Surface(false, 4, (uint[])unchanged.Clone()), source, rect, 0, 0, alpha, mergeAlpha: mergeAlpha));
    }
}
