using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 表示の補間の突き合わせの速いやり方（B30 plan Task 2）が、今の総当たりの写し（InterpolationMatchingOracle）と全部同じ結果を出すこと。期待値は正解から
// 出す。境目の場面は、正解の結果が場面の狙い（組になる・ならない、どちらの式か）どおりかも見る（コメントの手計算）。
public sealed class InterpolationMatchingTests
{
    private const int T = DisplayInterpolation.Limit;

    // 鍵を分けるための元の画像（突き合わせは画像を鍵にだけ使う）。
    private readonly BitmapData[] _images;

    public InterpolationMatchingTests()
    {
        var environment = new FlashEnvironment();
        _images = Enumerable.Range(0, 4).Select(_ => new BitmapData(environment, 1, 1)).ToArray();
    }

    private MatchStep Copy(int x, int y, int image = 0, int width = 8, int height = 8, int sourceX = 0, int sourceY = 0, bool covers = false) =>
        new(_images[image], new PixelRegion(sourceX, sourceY, sourceX + width, sourceY + height), x, y, covers);

    // 全体を覆う写し（48×36。元の矩形の左上 (sourceX, sourceY)）。
    private MatchStep Cover(int sourceX, int sourceY, int image, int x = 0, int y = 0) => Copy(x, y, image, 48, 36, sourceX, sourceY, covers: true);

    // 正解と新しい関数を同じ入力で呼び、今の手順ごとに全部同じか。正解の結果を返す。
    private static MatchPlacement?[] AssertSame(IReadOnlyList<MatchStep?> before, IReadOnlyList<MatchStep?> after, (long X, long Y) f0, (long X, long Y) f1,
        string scene = "")
    {
        var expected = InterpolationMatchingOracle.Match(before, after, f0, f1);
        var actual = InterpolationMatching.Match(before, after, f0, f1);
        Assert.Equal(expected.Length, actual.Length);
        for (int j = 0; j < expected.Length; j++)
            if (expected[j] != actual[j])
                Assert.Fail($"{scene} 今の手順 {j}: 正解 {expected[j]?.ToString() ?? "null"}・新しい {actual[j]?.ToString() ?? "null"}");
        return expected;
    }

    [Fact]
    public void 生成した場面で正解と同じ()
    {
        var random = new Random(20261203);
        int paired = 0, unpaired = 0;
        for (int scene = 0; scene < 500; scene++)
        {
            var (before, after, f0, f1) = Generate(random);
            var expected = AssertSame(before, after, f0, f1, $"場面 {scene}");
            paired += expected.Count(p => p is not null);
            unpaired += Enumerable.Range(0, after.Count).Count(j => after[j] is not null && expected[j] is null);
        }
        // 生成が偏っていない（組になる手順も、組の無い手順もある）。
        Assert.True(paired > 0 && unpaired > 0, $"組 {paired}・組なし {unpaired}");
    }

    // 1 つの場面: 鍵（元の画像 1〜4 個 × 幅と高さ 2〜3 種 × 全体を覆う写しか）・密集（1〜4 個の中心と半径 0〜100 px。負の座標を含む）・fillRect の空き・
    // F0 と F1（x・y の差は 0〜T と T を少し超える所）。今の手順は、前の手順を動かした物（画面に止まる・世界に止まる・コマが変わる・消える・増える・
    // 並びが入れ替わる）か、前と別に作った物。
    private (List<MatchStep?> Before, List<MatchStep?> After, (long X, long Y) F0, (long X, long Y) F1) Generate(Random random)
    {
        int images = random.Next(1, 5), sizes = random.Next(2, 4);
        var clusters = Enumerable.Range(0, random.Next(1, 5))
            .Select(_ => (X: random.Next(-150, 500), Y: random.Next(-150, 400), Radius: random.Next(0, 101))).ToArray();
        double gaps = random.Next(3) * 0.15, covering = random.Next(3) * 0.04;
        int count = random.Next(4) switch
        {
            0 => random.Next(0, 5),
            1 => random.Next(5, 40),
            2 => random.Next(40, 150),
            _ => random.Next(150, 400),
        };
        int Shift() => random.Next(4) == 0 ? 0 : random.Next(-T - 3, T + 4);
        (long X, long Y) f0 = (random.Next(-100, 1000), random.Next(-100, 1000));
        (long X, long Y) f1 = (f0.X + Shift(), f0.Y + Shift());
        int motion = random.Next(4) switch { 0 => 0, 1 => 3, 2 => 12, _ => 40 };

        MatchStep? Fresh((long X, long Y) f)
        {
            if (random.NextDouble() < gaps) return null;
            int image = random.Next(images), size = random.Next(sizes);
            if (random.NextDouble() < covering)
                return Copy(0, 0, image, 48 * (size + 1), 36 * (size + 1), (int)f.X + random.Next(-40, 41), (int)f.Y + random.Next(-40, 41), covers: true);
            var (x, y, radius) = clusters[random.Next(clusters.Length)];
            int width = 8 * (size + 1), height = 6 * (size + 1);
            return Copy(x + random.Next(-radius, radius + 1), y + random.Next(-radius, radius + 1), image, width, height, width * random.Next(3), 0);
        }

        MatchStep? Moved(MatchStep? step)
        {
            if (step is not MatchStep then) return random.NextDouble() < 0.5 ? null : Fresh(f1);
            int Jitter() => random.Next(-motion, motion + 1);
            if (then.Covers)
            {
                int sx = then.SourceRect.XMin + (int)(f1.X - f0.X) + Jitter(), sy = then.SourceRect.YMin + (int)(f1.Y - f0.Y) + Jitter();
                return then with { SourceRect = new PixelRegion(sx, sy, sx + then.SourceRect.Width, sy + then.SourceRect.Height) };
            }
            // 画面に止まる物（置き場所の差が小さい）と世界に止まる物（置き場所 + F の差が小さい）。
            bool world = random.Next(2) == 0;
            int x = then.DestX + Jitter() - (world ? (int)(f1.X - f0.X) : 0), y = then.DestY + Jitter() - (world ? (int)(f1.Y - f0.Y) : 0);
            var source = then.SourceRect;
            if (random.Next(5) == 0)
            {
                int frame = random.Next(3) * source.Width;
                source = new PixelRegion(frame, source.YMin, frame + source.Width, source.YMax);
            }
            return then with { DestX = x, DestY = y, SourceRect = source };
        }

        var before = Enumerable.Range(0, count).Select(_ => Fresh(f0)).ToList();
        List<MatchStep?> after;
        if (random.Next(3) == 0) after = Enumerable.Range(0, random.Next(0, count + 5)).Select(_ => Fresh(f1)).ToList();
        else
        {
            after = new List<MatchStep?>();
            foreach (var step in before)
            {
                if (random.NextDouble() < 0.1) continue;
                if (random.NextDouble() < 0.1) after.Add(Fresh(f1));
                after.Add(Moved(step));
            }
            for (int k = 0; k + 1 < after.Count; k++)
                if (random.NextDouble() < 0.05) (after[k], after[k + 1]) = (after[k + 1], after[k]);
        }
        return (before, after, f0, f1);
    }

    [Fact]
    public void 画面の差がちょうどTなら組になりT足す1なら組にならない()
    {
        // F の差 (20, −15)。どれも世界の差は T より大きい。鍵（元の画像）は組ごとに別。
        (long X, long Y) f0 = (0, 0), f1 = (20, -15);
        MatchStep?[] before = [Copy(0, 0, image: 0), Copy(0, 0, image: 1), Copy(0, 0, image: 2), Copy(0, 0, image: 3)];
        MatchStep?[] after = [Copy(T, 0, image: 0), Copy(T + 1, 0, image: 1), Copy(0, -T, image: 2), Copy(0, -T - 1, image: 3)];
        var expected = AssertSame(before, after, f0, f1);
        // 0: Ds 32・Dw 52 → 画面の式 (⌊32/2⌋, 0)。1: Ds 33・Dw 53。2: Ds 32・Dw 47 → (0, ⌊−32/2⌋)。3: Ds 33・Dw 48。
        Assert.Equal(new MatchPlacement?[] { new(0, 0, 16, 0), null, new(0, 0, 0, -16), null }, expected);
    }

    [Fact]
    public void 世界の差がちょうどTなら組になりT足す1なら組にならない()
    {
        // F の差 (20, 15)。今の置き場所は前の置き場所から 2 升目離れ（-52 と -47 は升目 -2）、今の置き場所 + F の差の周りの升目でだけ見つかる。
        (long X, long Y) f0 = (0, 0), f1 = (20, 15);
        MatchStep?[] before = [Copy(0, 0, image: 0), Copy(0, 0, image: 1), Copy(0, 0, image: 2), Copy(0, 0, image: 3)];
        MatchStep?[] after = [Copy(-52, 0, image: 0), Copy(-53, 0, image: 1), Copy(0, -47, image: 2), Copy(0, -48, image: 3)];
        var expected = AssertSame(before, after, f0, f1);
        // 0: Ds 52・Dw 32 → 世界の式 (⌊(0 − 32)/2⌋ − ⌊20/2⌋, ⌊15/2⌋ − ⌊15/2⌋) = (−26, 0)。1: Dw 33。
        // 2: Ds 47・Dw 32 → (⌊20/2⌋ − ⌊20/2⌋, ⌊(0 − 32)/2⌋ − ⌊15/2⌋) = (0, −23)。3: Dw 33。
        Assert.Equal(new MatchPlacement?[] { new(0, 0, -26, 0), null, new(0, 0, 0, -23), null }, expected);
    }

    [Fact]
    public void 画面の差と世界の差の小さい方で置き場所の式を選び奇数の差は下へ切り捨てる()
    {
        // F0 (3, −7)・F1 (10, −2)（差は奇数の (7, 5)）。
        (long X, long Y) f0 = (3, -7), f1 = (10, -2);
        MatchStep?[] before = [Copy(5, 5, image: 0), Copy(5, 5, image: 1), Copy(0, 0, image: 2), Copy(-3, -9, image: 3)];
        MatchStep?[] after = [Copy(8, 6, image: 0), Copy(-2, 0, image: 1), Copy(-4, -1, image: 2), Copy(-11, -13, image: 3)];
        var expected = AssertSame(before, after, f0, f1);
        // 0: Ds 3 < Dw 10 → 画面の式 (⌊13/2⌋, ⌊11/2⌋) = (6, 5)。
        // 1: Ds 7 > Dw 0 → 世界の式 (⌊(8 + 8)/2⌋ − ⌊13/2⌋, ⌊(−2 − 2)/2⌋ − ⌊−9/2⌋) = (2, 3)。
        // 2: Ds 4 = Dw 4 → 画面の式 (⌊−4/2⌋, ⌊−1/2⌋) = (−2, −1)。
        // 3: Ds 8 > Dw 1 → 世界の式 (⌊(0 − 1)/2⌋ − 6, ⌊(−16 − 15)/2⌋ − (−5)) = (−7, −11)。
        Assert.Equal(new MatchPlacement?[] { new(0, 0, 6, 5), new(0, 0, 2, 3), new(0, 0, -2, -1), new(0, 0, -7, -11) }, expected);
    }

    [Fact]
    public void 升目の境をまたぐ負の座標でも正解と同じ()
    {
        // 同じ鍵の組を、別の軸で 200 px ずつ離して並べる（組どうしは T より遠い）。升目は一辺 33: −1・−33 は −1、−34・−66 は −2、−67 は −3。
        int[][] pairs = [[-1, 31], [-34, -2], [-33, -1], [-66, -34], [-67, -34], [-34, -1], [-1, -34], [31, -2]];
        var before = new List<MatchStep?>();
        var after = new List<MatchStep?>();
        for (int k = 0; k < pairs.Length; k++)
        {
            before.Add(Copy(pairs[k][0], 200 * k));
            after.Add(Copy(pairs[k][1], 200 * k));
            before.Add(Copy(2000 + 200 * k, pairs[k][0]));
            after.Add(Copy(2000 + 200 * k, pairs[k][1]));
        }
        var expected = AssertSame(before, after, (0, 0), (0, 0));
        // 差が 32 の組（前の 4 つ）は組になり、33 の組（後の 4 つ）はならない。
        Assert.Equal(Enumerable.Range(0, pairs.Length).SelectMany(k => new[] { k < 4, k < 4 }), expected.Select(p => p is not null));
        // 世界の差の升目も境をまたぐ（F の差 (−1, 1)）。
        AssertSame(before, after, (5, 5), (4, 6));
    }

    [Fact]
    public void 全体を覆う写しは元の矩形の左上の差で組にする()
    {
        (long X, long Y) f0 = (100, 50), f1 = (132, 50);
        MatchStep?[] before =
        [
            Cover(100, 50, image: 0), Cover(-5, 0, image: 1), Cover(0, 0, image: 2),
            Copy(0, 0, image: 0, width: 48, height: 36, sourceX: 100, sourceY: 50), Cover(0, 0, image: 3), Cover(20, 0, image: 3),
        ];
        MatchStep?[] after =
        [
            Cover(132, 50, image: 0, x: 300, y: -400), Cover(0, 0, image: 1), Cover(33, 0, image: 2),
            Copy(0, 0, image: 0, width: 48, height: 36, sourceX: 132, sourceY: 50), Cover(15, 0, image: 3),
        ];
        var expected = AssertSame(before, after, f0, f1);
        // 0: 左上の差 32（置き場所は見ない）→ (⌊232/2⌋, 50) と今の置き場所。1: (⌊−5/2⌋, 0)。2: 左上の差 33。
        // 3: 全体を覆わない写しは全体を覆う写しと組にならず、同じ形の 3 と Ds 0 で組。4: 近い方（左上 (20, 0)・差 5）→ (⌊35/2⌋, 0)。
        Assert.Equal(new MatchPlacement?[] { new(116, 50, 300, -400), new(-3, 0, 0, 0), null, new(132, 50, 0, 0), new(17, 0, 0, 0) }, expected);
    }

    [Fact]
    public void 全体を覆う写しかだけが違う同じ形は組にしない()
    {
        // 前の 0 と今の 1（画像 0）、前の 1 と今の 2（画像 1）は、元の画像・幅・高さが同じで全体を覆う写しかだけが違う。鍵に全体を覆う写しかが無いと、
        // 今の 1 が前の 0 を置き場所の差 0 で取り（今の 0 は組なし）、今の 2 が前の 1 と元の矩形の左上の差 10 で組になる。
        (long X, long Y) f0 = (100, 50), f1 = (132, 50);
        MatchStep?[] before = [Cover(100, 50, image: 0), Copy(0, 0, image: 1, width: 48, height: 36)];
        MatchStep?[] after =
            [Cover(132, 50, image: 0, x: 300, y: -400), Copy(0, 0, image: 0, width: 48, height: 36, sourceX: 132, sourceY: 50), Cover(10, 0, image: 1)];
        var expected = AssertSame(before, after, f0, f1);
        // 0: 前の 0 と左上の差 32 → (⌊232/2⌋, 50) と今の置き場所。1・2: 同じ形の前の手順は全体を覆う写しかが違う物だけで、組なし。
        Assert.Equal(new MatchPlacement?[] { new(116, 50, 300, -400), null, null }, expected);
    }

    [Fact]
    public void 同じ距離なら元の矩形の左上が同じ組が先で距離が先に効く()
    {
        // 前の 0（左上 (0, 0)）と 1（左上 (8, 0)）は今の 0（左上 (8, 0)）から同じ距離 4。左上が同じ 1 が、番号の差が大きくても先。
        var expected = AssertSame([Copy(0, 0, sourceX: 0), Copy(8, 0, sourceX: 8)], [Copy(4, 0, sourceX: 8)], (0, 0), (0, 0));
        Assert.Equal(new MatchPlacement?[] { new(8, 0, 6, 0) }, expected);
        // 距離が先: 左上が違い番号の差 3 の距離 2 の組が、左上が同じ距離 5 の組より先。
        expected = AssertSame([Copy(0, 0, sourceX: 0), null, null, Copy(3, 0, sourceX: 8)], [Copy(5, 0, sourceX: 0)], (0, 0), (0, 0));
        Assert.Equal(new MatchPlacement?[] { new(0, 0, 4, 0) }, expected);
    }

    [Fact]
    public void fillRectの空きで番号の差が変わり番号の差の小さい組が先()
    {
        // 前の (0, 0) と (8, 0) は今の (4, 0) から同じ距離 4。空きが無いと前の 0（番号の差 0）、空きで前の 3 が今の 3 と番号の差 0 になる。
        var expected = AssertSame([Copy(0, 0), Copy(8, 0)], [Copy(4, 0)], (0, 0), (0, 0));
        Assert.Equal(new MatchPlacement?[] { new(0, 0, 2, 0) }, expected);
        expected = AssertSame([Copy(0, 0), null, null, Copy(8, 0)], [null, null, null, Copy(4, 0)], (0, 0), (0, 0));
        Assert.Equal(new MatchPlacement?[] { null, null, null, new(0, 0, 6, 0) }, expected);
    }

    [Fact]
    public void 同じ距離と番号の差なら今の番号の小さい組が先()
    {
        // 前の 2 を、今の 1 と 3 が同じ距離 4・同じ番号の差 1 で取り合う。
        var expected = AssertSame([null, null, Copy(0, 0)], [null, Copy(4, 0), null, Copy(-4, 0)], (0, 0), (0, 0));
        Assert.Equal(new MatchPlacement?[] { null, new(0, 0, 2, 0), null, null }, expected);
    }

    [Fact]
    public void 同じ距離と番号の差なら前の番号の小さい組が先()
    {
        // 今の 1 を、前の 0 と 2 が同じ距離 4・同じ番号の差 1 で取り合う。
        var expected = AssertSame([Copy(0, 0), null, Copy(8, 0)], [null, Copy(4, 0)], (0, 0), (0, 0));
        Assert.Equal(new MatchPlacement?[] { null, new(0, 0, 2, 0) }, expected);
    }

    [Fact]
    public void 同じ鍵の千五百個の密集で正解と同じ()
    {
        // B32 のエフェクトの嵐の形: 同じ鍵の 1,500 個が 1 か所（半径 40）に密集し、コマ（元の矩形の左上）は 3 種。
        var random = new Random(32);
        MatchStep Spark() => Copy(200 + random.Next(-40, 41), 150 + random.Next(-40, 41), sourceX: 8 * random.Next(3));
        var before = Enumerable.Range(0, 1500).Select(_ => (MatchStep?)Spark()).ToList();
        var after = Enumerable.Range(0, 1500).Select(_ => (MatchStep?)Spark()).ToList();
        var expected = AssertSame(before, after, (100, 50), (104, 47));
        Assert.Contains(expected, p => p is not null);
    }
}
