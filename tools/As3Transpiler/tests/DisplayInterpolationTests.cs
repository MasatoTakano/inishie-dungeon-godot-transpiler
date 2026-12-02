using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Godot での起動の設計 §6「表示の補間（Host の分）」（plan「GodotHost の 60fps 表示」§2 の 1〜6・8。Task 2）。小さい場面を Runtime の BitmapData
// で描き、中間の絵を「中間の値（コメントの手計算）で同じ copyPixels・fillRect を別の画像へ直接描いた絵」の合成と画素で比べる。
// 1 回目の Tick は記録する画像が無く（前の合成が無い）、2 回目は前の手順が無いので、補うのは 3 回目から。
public sealed class DisplayInterpolationTests
{
    private const int Width = 48, Height = 36;

    private sealed class Scene
    {
        private int _frame;

        public Scene(bool interpolate = true)
        {
            Environment = new FlashEnvironment { RandomSeed = 7 };
            Environment.Stage.quality = StageQuality.LOW;
            Screen = new BitmapData(Environment, Width, Height, false, 0);
            Environment.Stage.addChild(new Bitmap(Environment, Screen));
            // 不透明な背景（座標ごとに違う色。1px のずれが画素に出る）。
            Back = new BitmapData(Environment, 128, 96, false, 0);
            for (int y = 0; y < Back.height; y++)
                for (int x = 0; x < Back.width; x++)
                    Back.setPixel(x, y, (uint)(x * 2) << 16 | (uint)(y * 2) << 8 | (uint)((x * 7 + y * 13) & 0xFF));
            // 透過の地図の層（半透明の点）。
            Map = BitmapData.FromEmbeddedSymbol(Environment, 128, 96,
                Enumerable.Range(0, 128 * 96).Select(i => (i % 128 + 2 * (i / 128)) % 7 == 0 ? 0x80402010u : 0u).ToArray());
            // 動く物のコマ 2 つ（4×4。左がコマ 0、右がコマ 1）。
            Chars = BitmapData.FromEmbeddedSymbol(Environment, 8, 4, Enumerable.Range(0, 32).Select(i =>
            {
                int x = i % 8, y = i / 8;
                bool hole = (x + y) % 3 == 0;
                return x < 4
                    ? hole ? 0x80200040u : 0xFF000000u | (uint)(0xC0 + x * 4) << 16 | (uint)(y * 20)
                    : hole ? 0u : 0xFF0000FFu | (uint)(x * 10) << 8;
            }).ToArray());
            Window = new BitmapData(Environment, 6, 4, false, 0xFF3060A0);
            Window.setPixel(0, 0, 0xFFFFFF);
            Text = BitmapData.FromEmbeddedSymbol(Environment, 4, 2, [0xFFFFFFFF, 0, 0x80808080, 0xFF000000, 0, 0xFFFFFFFF, 0x40404040, 0xFFFF0000]);
            Shade = BitmapData.FromEmbeddedSymbol(Environment, 4, 2, [0xFF000000, 0x80000000, 0x40000000, 0xFF000000, 0, 0xC0000000, 0xFF000000, 0x20000000]);
            if (interpolate)
            {
                Interpolation = new DisplayInterpolation(Log.Add);
                Environment.DrawRecorder = Interpolation;
            }
        }

        public FlashEnvironment Environment { get; }
        public BitmapData Screen { get; }
        public BitmapData Back { get; }
        public BitmapData Map { get; }
        public BitmapData Chars { get; }
        public BitmapData Window { get; }
        public BitmapData Text { get; }
        public BitmapData Shade { get; }
        public DisplayInterpolation? Interpolation { get; }
        public List<string> Log { get; } = new();

        // 不透明な背景の写し（区切り）と透過の地図の層（原作 PlayScreen.as:1469・:1489 の形）。原点は (fx, fy)。
        public void Ground(BitmapData img, int fx, int fy)
        {
            img.copyPixels(Back, new Rectangle(fx, fy, Width, Height), new Point(0, 0));
            img.copyPixels(Map, new Rectangle(fx, fy, Width, Height), new Point(0, 0));
        }

        public void Thing(BitmapData img, int frame, int x, int y) => img.copyPixels(Chars, new Rectangle(frame * 4, 0, 4, 4), new Point(x, y));

        // 画面に止まる窓・文字（alpha の画像つき）・棒。
        public void Ui(BitmapData img)
        {
            img.copyPixels(Window, Window.rect, new Point(2, 2));
            img.copyPixels(Text, Text.rect, new Point(3, 3), Shade, new Point(0, 0), true);
            img.fillRect(new Rectangle(0, 32, 10, 2), 0xFF20C040);
        }

        // 原点 (fx, fy) の背景と、世界の (40, 10) に止まった物と、画面に止まる物。
        public void Full(BitmapData img, int fx, int fy)
        {
            Ground(img, fx, fy);
            Thing(img, 0, 40 - fx, 10 - fy);
            Ui(img);
        }

        public ComposedStage Compose(IReadOnlyDictionary<BitmapData, uint[]>? replacements) =>
            DisplayComposition.ComposeStageWithTexts(Environment.Stage, Width, Height, 0x222222, replacements);

        // 1 Tick: 画面へ描く → 今の絵の合成 → Tick の終わり。Shown は補間が返した絵（補間なしなら今の絵）。
        public (ComposedStage Current, ComposedStage Shown) Tick(Action<BitmapData> draw)
        {
            draw(Screen);
            _frame++;
            var current = Compose(null);
            return (current, Interpolation is null ? current : Interpolation.EndTick(_frame, current, Compose));
        }

        // 期待値: 別の画像へ直接描き、画面の画像の代わりにして合成する。
        public uint[] Expected(Action<BitmapData> draw)
        {
            var image = new BitmapData(Environment, Width, Height, false, 0);
            draw(image);
            return Compose(new Dictionary<BitmapData, uint[]> { [Screen] = image.Surface.Pixels }).Pixels;
        }

        public (int Interpolated, int NoProcedure, int OriginJump, int Mismatch) Counts() =>
            (Interpolation!.Count(InterpolationOutcome.Interpolated), Interpolation.Count(InterpolationOutcome.NoProcedure),
                Interpolation.Count(InterpolationOutcome.OriginJump), Interpolation.Count(InterpolationOutcome.Mismatch));
    }

    [Fact]
    public void 中間の絵は中間の値で同じcopyPixelsを直接描いた絵と同じ()
    {
        var scene = new Scene();
        // 前: 原点 (10, 4)。A はコマ 0 で世界 (30, 20)、B は世界 (24, 30)、C は世界 (40, 10) に止まる（3 つとも同じ元の 4×4）。
        void Before(BitmapData img)
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 30 - 10, 20 - 4);
            scene.Thing(img, 0, 24 - 10, 30 - 4);
            scene.Thing(img, 0, 40 - 10, 10 - 4);
            scene.Ui(img);
        }
        // 今: 原点 (13, 7)。A はコマ 1 で世界 (36, 21)、B は世界 (22, 32)、C は止まったまま。
        void After(BitmapData img)
        {
            scene.Ground(img, 13, 7);
            scene.Thing(img, 1, 36 - 13, 21 - 7);
            scene.Thing(img, 0, 22 - 13, 32 - 7);
            scene.Thing(img, 0, 40 - 13, 10 - 7);
            scene.Ui(img);
        }
        scene.Tick(Before);
        scene.Tick(Before);
        var (current, shown) = scene.Tick(After);
        // 中間の原点 (⌊23/2⌋, ⌊11/2⌋) = (11, 5)。背景と地図の層は元の矩形の左上 (11, 5)。
        // A: 画面の差 3 ≤ 世界の差 6 → (⌊(20 + 23)/2⌋, ⌊(16 + 14)/2⌋) = (21, 15)。コマは今の 1。
        // B: 画面の差 5 > 世界の差 2 → (⌊(24 + 22)/2⌋ − 11, ⌊(30 + 32)/2⌋ − 5) = (12, 26)。
        // C: 世界の差 0 → (40 − 11, 10 − 5) = (29, 5)。窓・文字・棒は動かない。
        uint[] expected = scene.Expected(img =>
        {
            scene.Ground(img, 11, 5);
            scene.Thing(img, 1, 21, 15);
            scene.Thing(img, 0, 12, 26);
            scene.Thing(img, 0, 29, 5);
            scene.Ui(img);
        });
        Assert.Equal(expected, shown.Pixels);
        Assert.NotEqual(current.Pixels, shown.Pixels);
        Assert.Equal((1, 2, 0, 0), scene.Counts());
        Assert.StartsWith("[補間] 補った Tick 1・今の絵で代えた Tick 2（手順なし 2・原点の跳び 0・検算 0）・補間の 1 Tick の平均 ", scene.Interpolation!.Summary());
        Assert.Empty(scene.Log);
    }

    [Fact]
    public void 原点が止まっていると動く物は置き場所の和の半分の切り捨て()
    {
        var moving = new Scene();
        moving.Tick(img => moving.Ground(img, 10, 4));
        moving.Tick(img =>
        {
            moving.Ground(img, 10, 4);
            moving.Thing(img, 0, -3, 1);
            moving.Thing(img, 0, 20, 20);
        });
        var moved = moving.Tick(img =>
        {
            moving.Ground(img, 10, 4);
            moving.Thing(img, 0, 0, 1);
            moving.Thing(img, 0, 25, 24);
        }).Shown;
        // (⌊(−3 + 0)/2⌋, 1) = (−2, 1)（0 の方への切り捨てなら −1）・(⌊45/2⌋, ⌊44/2⌋) = (22, 22)。背景は動かない。
        Assert.Equal(moving.Expected(img =>
        {
            moving.Ground(img, 10, 4);
            moving.Thing(img, 0, -2, 1);
            moving.Thing(img, 0, 22, 22);
        }), moved.Pixels);
        Assert.Equal((1, 2, 0, 0), moving.Counts());
    }

    [Fact]
    public void 原点が奇数だけ戻っても世界に止まった物は背景からずれず画面に止まった物は動かない()
    {
        var scene = new Scene();
        scene.Tick(img => scene.Full(img, 13, 7));
        scene.Tick(img => scene.Full(img, 13, 7));
        var shown = scene.Tick(img => scene.Full(img, 10, 4)).Shown;
        // 中間の原点 (⌊23/2⌋, ⌊11/2⌋) = (11, 5)。世界の (40, 10) の物は (29, 5)（画面の置き場所 (27, 3)・(30, 6) の和の半分の切り捨てなら
        // (28, 4) で、背景から 1px ずれる）。窓・文字・棒は (2, 2) ほかのまま。
        Assert.Equal(scene.Expected(img => scene.Full(img, 11, 5)), shown.Pixels);
        Assert.NotEqual(scene.Expected(img =>
        {
            scene.Ground(img, 11, 5);
            scene.Thing(img, 0, 28, 4);
            scene.Ui(img);
        }), shown.Pixels);
        Assert.Equal((1, 2, 0, 0), scene.Counts());
    }

    [Fact]
    public void 前だけにある物は描かず今だけにある物は今の置き場所に描く()
    {
        var scene = new Scene();
        scene.Tick(img => scene.Ground(img, 10, 4));
        scene.Tick(img =>
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 5, 5);
            img.copyPixels(scene.Text, scene.Text.rect, new Point(2, 2));
        });
        // 文字は (2, 2) から (40, 30) へ（差 38 > T）: 組にならず、前の物は描かず、今の物は今の置き場所。
        var shown = scene.Tick(img =>
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 9, 5);
            img.copyPixels(scene.Text, scene.Text.rect, new Point(40, 30));
        }).Shown;
        Assert.Equal(scene.Expected(img =>
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 7, 5);
            img.copyPixels(scene.Text, scene.Text.rect, new Point(40, 30));
        }), shown.Pixels);
        Assert.Equal((1, 2, 0, 0), scene.Counts());
    }

    [Fact]
    public void 距離がTまでの組だけを補う()
    {
        var scene = new Scene();
        scene.Tick(img => scene.Ground(img, 10, 4));
        scene.Tick(img =>
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 2, 2);
            img.copyPixels(scene.Text, scene.Text.rect, new Point(2, 20));
        });
        var shown = scene.Tick(img =>
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 2 + DisplayInterpolation.Limit, 2);
            img.copyPixels(scene.Text, scene.Text.rect, new Point(2 + DisplayInterpolation.Limit + 1, 20));
        }).Shown;
        // 差 32 の物は (18, 2)、差 33 の文字は今の (35, 20)。
        Assert.Equal(32, DisplayInterpolation.Limit);
        Assert.Equal(scene.Expected(img =>
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 18, 2);
            img.copyPixels(scene.Text, scene.Text.rect, new Point(35, 20));
        }), shown.Pixels);
    }

    [Fact]
    public void 同じ元の物どうしは距離の小さい組から突き合わせて取り違えない()
    {
        var scene = new Scene();
        scene.Tick(img => scene.Ground(img, 10, 4));
        // 前: P (0, 10)・Q (20, 10)・R (10, 20) コマ 0。
        scene.Tick(img =>
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 0, 10);
            scene.Thing(img, 0, 20, 10);
            scene.Thing(img, 0, 10, 20);
        });
        // 今: 手順の順を入れ替えて Q (24, 10)・P (6, 10)。R の近くに、コマ 1 の (14, 20) とコマ 0 の (6, 20)（どちらも距離 4）。
        var shown = scene.Tick(img =>
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 24, 10);
            scene.Thing(img, 0, 6, 10);
            scene.Thing(img, 1, 14, 20);
            scene.Thing(img, 0, 6, 20);
        }).Shown;
        // 手順の番号の順なら P と (24, 10)（距離 24）・Q と (6, 10) を組にするが、距離の小さい順で Q と (24, 10)（4）・P と (6, 10)（6）。
        // R と同じ距離の 2 つは、元の矩形の左上が同じコマ 0 の (6, 20) と組になり (8, 20)、コマ 1 は今の (14, 20)。
        Assert.Equal(scene.Expected(img =>
        {
            scene.Ground(img, 10, 4);
            scene.Thing(img, 0, 22, 10);
            scene.Thing(img, 0, 3, 10);
            scene.Thing(img, 1, 14, 20);
            scene.Thing(img, 0, 8, 20);
        }), shown.Pixels);
    }

    [Fact]
    public void 区切りの無いTickは今の絵で次のTickの前の手順も無い()
    {
        var scene = new Scene();
        scene.Tick(img => scene.Full(img, 10, 4));
        scene.Tick(img => scene.Full(img, 10, 4));
        var (current, shown) = scene.Tick(img => scene.Thing(img, 0, 5, 5));
        Assert.Same(current, shown);
        (current, shown) = scene.Tick(img => scene.Full(img, 10, 4));
        Assert.Same(current, shown);
        Assert.Equal((0, 4, 0, 0), scene.Counts());
        shown = scene.Tick(img => scene.Full(img, 13, 7)).Shown;
        Assert.Equal(scene.Expected(img => scene.Full(img, 11, 5)), shown.Pixels);
        Assert.Equal((1, 4, 0, 0), scene.Counts());
    }

    [Fact]
    public void 原点の跳びがTを超えると今の絵()
    {
        var scene = new Scene();
        scene.Tick(img => scene.Full(img, 0, 0));
        scene.Tick(img => scene.Full(img, 0, 0));
        var (current, shown) = scene.Tick(img => scene.Full(img, 33, 0));
        Assert.Same(current, shown);
        Assert.Equal((0, 2, 1, 0), scene.Counts());
        // 差 32 は補う: 原点 (⌊(33 + 65)/2⌋, 0) = (49, 0)。
        shown = scene.Tick(img => scene.Full(img, 65, 0)).Shown;
        Assert.Equal(scene.Expected(img => scene.Full(img, 49, 0)), shown.Pixels);
        Assert.Equal((1, 2, 1, 0), scene.Counts());
    }

    [Fact]
    public void 区切りの後のsetPixelは検算で外れて今の絵になり合う合わないが変わったTickでログを書く()
    {
        var scene = new Scene();
        void Full(BitmapData img, int fx, int fy)
        {
            img.setPixel(1, 1, 0xFF00FF);   // 区切りの前の書込みは区切りが覆う
            scene.Full(img, fx, fy);
        }
        scene.Tick(img => Full(img, 10, 4));
        scene.Tick(img => Full(img, 10, 4));
        var (current, shown) = scene.Tick(img =>
        {
            Full(img, 13, 7);
            img.setPixel(1, 1, 0xFF00FF);
        });
        Assert.Same(current, shown);
        Assert.Equal((0, 2, 0, 1), scene.Counts());
        var (_, next) = scene.Tick(img => Full(img, 16, 10));
        Assert.Equal(scene.Expected(img => scene.Full(img, 14, 8)), next.Pixels);
        scene.Tick(img => Full(img, 16, 10));
        Assert.Equal((2, 2, 0, 1), scene.Counts());
        Assert.Equal(new[] { "[補間] F3 検算が合わない", "[補間] F4 検算が合う" }, scene.Log);
    }

    [Fact]
    public void 一つのTickに区切りが二回あれば後の区切りからの手順だけが残る()
    {
        var scene = new Scene();
        // 前の区切り（原点が 0 から 60 へ跳ぶ）と物 X の後に、後の区切り（原点の差 3）と世界に止まった物と画面に止まる物。
        void Twice(BitmapData img, int gx, int fx, int fy)
        {
            scene.Ground(img, gx, 0);
            scene.Thing(img, 0, 5, 5);
            scene.Full(img, fx, fy);
        }
        scene.Tick(img => Twice(img, 0, 10, 4));
        scene.Tick(img => Twice(img, 0, 10, 4));
        var shown = scene.Tick(img => Twice(img, 60, 13, 7)).Shown;
        Assert.Equal(scene.Expected(img => scene.Full(img, 11, 5)), shown.Pixels);
        Assert.Equal((1, 2, 0, 0), scene.Counts());
    }

    [Fact]
    public void 先へ書く範囲が元の画像の寸法で縮むcopyPixelsは区切りにしない()
    {
        // 元 128×96 の元の矩形 (100, 0, 48, 36) は先 48×36 の [0, 28) だけを書く（Task 1 のレビューの M-1）。全体を覆わない fillRect も区切りでない。
        var scene = new Scene();
        scene.Tick(img => scene.Full(img, 70, 0));
        scene.Tick(img => scene.Full(img, 70, 0));
        var (current, shown) = scene.Tick(img =>
        {
            img.fillRect(new Rectangle(0, 0, Width - 1, Height), 0xFF000000);
            img.copyPixels(scene.Back, new Rectangle(100, 0, Width, Height), new Point(0, 0));
            scene.Ui(img);
        });
        Assert.Same(current, shown);
        Assert.Equal((0, 3, 0, 0), scene.Counts());

        // 元の矩形 (80, 0, 48, 36) は先の全体を書くので区切り（原点の差 10 を補う）。
        var covering = new Scene();
        covering.Tick(img => covering.Full(img, 70, 0));
        covering.Tick(img => covering.Full(img, 70, 0));
        var interpolated = covering.Tick(img => covering.Full(img, 80, 0)).Shown;
        Assert.Equal(covering.Expected(img => covering.Full(img, 75, 0)), interpolated.Pixels);
        Assert.Equal((1, 2, 0, 0), covering.Counts());
    }

    [Fact]
    public void 補間はRuntimeの状態を変えない()
    {
        (FlashRecord[] Records, int NextId, double Random, string[] Prints) Run(bool interpolate)
        {
            var scene = new Scene(interpolate);
            scene.Tick(img => scene.Full(img, 10, 4));
            scene.Tick(img => scene.Full(img, 10, 4));
            scene.Tick(img => scene.Full(img, 13, 7));
            if (interpolate) Assert.Equal((1, 2, 0, 0), scene.Counts());
            var images = new[] { scene.Screen, scene.Back, scene.Map, scene.Chars, scene.Window, scene.Text, scene.Shade };
            return (scene.Environment.Records.ToArray(), new BitmapData(scene.Environment, 1, 1).Id, AsMath.random(scene.Environment),
                images.Select(image => image.Fingerprint()).ToArray());
        }
        var without = Run(false);
        var with = Run(true);
        Assert.NotEmpty(without.Records);
        Assert.Equal(without.Records, with.Records);
        Assert.Equal(without.NextId, with.NextId);
        Assert.Equal(without.Random, with.Random);
        Assert.Equal(without.Prints, with.Prints);
    }
}
