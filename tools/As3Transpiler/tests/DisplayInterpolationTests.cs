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

        // 1 Tick: 画面へ描く → 今の絵の合成 → Tick の終わり。Shown は補間が返した絵（記録の口が無ければ今の絵。補間が切の Tick は null）。
        public (ComposedStage Current, ComposedStage Shown) Tick(Action<BitmapData> draw)
        {
            draw(Screen);
            _frame++;
            var current = Compose(null);
            return (current, Interpolation is null ? current : Interpolation.EndTick(_frame, current, Compose).Intermediate!);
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

    // ---- 入り切り（plan「補間の F8 の切り替えと AOT の検討」§2 の 3・4） ----
    // Tick の間に Interpolate を変えると、次の Tick から効く。切の Tick は中間の絵を作らず（null）、層の印の無い間（段 0）は記録しない。

    [Fact]
    public void 入から切から入へ変えると中間の絵は切のTickだけ無く入に戻した最初のTickは手順なし()
    {
        var scene = new Scene();
        var interpolation = scene.Interpolation!;
        scene.Tick(img => scene.Full(img, 10, 4));
        scene.Tick(img => scene.Full(img, 10, 4));
        var shown = scene.Tick(img => scene.Full(img, 13, 7)).Shown;
        Assert.Equal(scene.Expected(img => scene.Full(img, 11, 5)), shown.Pixels);
        interpolation.Interpolate = false;
        Assert.Null(scene.Tick(img => scene.Full(img, 16, 10)).Shown);
        Assert.Null(scene.Tick(img => scene.Full(img, 19, 13)).Shown);
        interpolation.Interpolate = true;
        var (current, first) = scene.Tick(img => scene.Full(img, 22, 16));
        Assert.Same(current, first);
        // 入の 2 回目から補う: 中間の原点 (⌊47/2⌋, ⌊35/2⌋) = (23, 17)。
        shown = scene.Tick(img => scene.Full(img, 25, 19)).Shown;
        Assert.Equal(scene.Expected(img => scene.Full(img, 23, 17)), shown.Pixels);
        Assert.Equal((2, 5, 0, 0), scene.Counts());
        Assert.StartsWith("[補間] 補った Tick 2・今の絵で代えた Tick 5（手順なし 5・原点の跳び 0・検算 0）・補間の 1 Tick の平均 ", interpolation.Summary());
        Assert.Empty(scene.Log);
    }

    // 切の印の無い Tick は copyPixels・fillRect を記録しない（写しを取らない）ので、記録の手順では作れない書込み（区切りの後の setPixel。入なら
    // 検算が合わない: 区切りの後のsetPixelは検算で外れて… のテスト）があっても検算しない（手順なし。検算のログも無い）。
    [Fact]
    public void 切で印の無いTickは記録しないので記録の手順で作れない書込みがあっても検算にならない()
    {
        var scene = new Scene();
        scene.Interpolation!.Interpolate = false;
        scene.Tick(img => scene.Full(img, 10, 4));
        scene.Tick(img => scene.Full(img, 10, 4));
        var shown = scene.Tick(img =>
        {
            scene.Full(img, 13, 7);
            img.setPixel(1, 1, 0xFF00FF);
        }).Shown;
        Assert.Null(shown);
        Assert.Equal((0, 3, 0, 0), scene.Counts());
        Assert.Empty(scene.Log);
    }

    // ---- 広い絵（plan 2026-12-03-wide-map-view §1.5。Task 3。覆い・上の世界は plan 2026-12-05-server-release-wide-fixes §3.1・§3.3） ----
    // ステージ 480×360・マップ 1296×1296（ViewRange の式の大きさ）の場面を Runtime の BitmapData で描き、世界の層を「手で計算した表示の左上と
    // 置き場所で、同じ copyPixels・fillRect を W×H の画像へ直接描いた絵」と、画面の層・上の世界の層を手で計算した画素と比べる。層の印は空の矩形の
    // fillRect（色 = 0xF90000 + 層 × 16 + 段。層 0 = 世界、1 = 画面、2 = 覆い、3 = 上の世界）。1 回目の Tick は記録する画像が無いので、広い絵は 2 回目から。

    private sealed class WideScene
    {
        public const int Width = 480, Height = 360, MapSize = 1296;
        private int _frame;

        public WideScene(bool interpolate = true)
        {
            Environment = new FlashEnvironment { RandomSeed = 7 };
            Environment.Stage.quality = StageQuality.LOW;
            Screen = new BitmapData(Environment, Width, Height, false, 0);
            Environment.Stage.addChild(new Bitmap(Environment, Screen));
            // 不透明なマップの絵（座標ごとに違う色）と、透過の地図の層（半透明の点）。画素は列へ直に入れる（場面の準備）。
            Back = new BitmapData(Environment, MapSize, MapSize, false, 0);
            Map = new BitmapData(Environment, MapSize, MapSize, true, 0);
            for (int y = 0; y < MapSize; y++)
                for (int x = 0; x < MapSize; x++)
                {
                    Back.Surface.Pixels[y * MapSize + x] = BackPixel(x, y);
                    Map.Surface.Pixels[y * MapSize + x] = x % 5 == 0 && y % 3 == 0 ? 0x80402010u : 0u;
                }
            // 動く物（4×4。半透明の穴つき）・不透明の窓（6×4）・透過の文字（4×2）。
            Chars = BitmapData.FromEmbeddedSymbol(Environment, 4, 4, Enumerable.Range(0, 16).Select(i =>
                (i % 4 + i / 4) % 3 == 0 ? 0x80200040u : 0xFF000000u | (uint)(0xC0 + i % 4 * 4) << 16 | (uint)(i / 4 * 20)).ToArray());
            Window = new BitmapData(Environment, 6, 4, false, 0xFF3060A0);
            Window.setPixel(0, 0, 0xFFFFFF);
            Text = BitmapData.FromEmbeddedSymbol(Environment, 4, 2, TextPixels);
            // 暗転の代わり（透過の 480×360。原作 FadeIn.as:17・DeadEffect.as:26 の形）: 半透明の黒に、並べた位置が画素に出るよう左上と右下の点。
            Veil = BitmapData.FromEmbeddedSymbol(Environment, Width, Height, Enumerable.Range(0, Width * Height).Select(i =>
                i == 0 ? 0xFF00FF00u : i == Width * Height - 1 ? 0xFFFF0000u : 0x80000000u).ToArray());
            Interpolation = new DisplayInterpolation(Log.Add) { Interpolate = interpolate };
            Environment.DrawRecorder = Interpolation;
        }

        public static readonly uint[] TextPixels = [0xFFFFFFFF, 0, 0x80808080, 0xFF000000, 0, 0xFFFFFFFF, 0x40404040, 0xFFFF0000];

        public static uint BackPixel(int x, int y) => 0xFF000000u | (uint)(x & 255) << 16 | (uint)(y & 255) << 8 | (uint)(x >> 8) << 4 | (uint)(y >> 8);

        public FlashEnvironment Environment { get; }
        public BitmapData Screen { get; }
        public BitmapData Back { get; }
        public BitmapData Map { get; }
        public BitmapData Chars { get; }
        public BitmapData Window { get; }
        public BitmapData Text { get; }
        public BitmapData Veil { get; }
        public DisplayInterpolation Interpolation { get; }
        public List<string> Log { get; } = new();

        // 層の印（世界・画面・覆い・上の世界）。
        public static void World(BitmapData img, int level) => img.fillRect(new Rectangle(0, 0, 0, 0), (uint)(0xF90000 + level));

        public static void Ui(BitmapData img, int level) => img.fillRect(new Rectangle(0, 0, 0, 0), (uint)(0xF90010 + level));

        public static void Cover(BitmapData img, int level) => img.fillRect(new Rectangle(0, 0, 0, 0), (uint)(0xF90020 + level));

        public static void Upper(BitmapData img, int level) => img.fillRect(new Rectangle(0, 0, 0, 0), (uint)(0xF90030 + level));

        // マップの絵と地図の層の写し（原作 PlayScreen.as:1469・:1489 の形）。元の矩形は (x, y) から先の大きさ（画面なら 480×360、期待値の画像なら W×H）。
        public void Ground(BitmapData img, int x, int y)
        {
            img.copyPixels(Back, new Rectangle(x, y, img.width, img.height), new Point(0, 0));
            img.copyPixels(Map, new Rectangle(x, y, img.width, img.height), new Point(0, 0));
        }

        // 世界の区間の頭（世界の印 → マップの絵と地図の層。原点は (fx, fy)）。
        public void Head(BitmapData img, int level, int fx, int fy)
        {
            World(img, level);
            Ground(img, fx, fy);
        }

        public void Thing(BitmapData img, int x, int y) => img.copyPixels(Chars, Chars.rect, new Point(x, y));

        public void Pane(BitmapData img, int x, int y) => img.copyPixels(Window, Window.rect, new Point(x, y));

        // 1 Tick: 画面へ描く → 今の絵の合成 → Tick の終わり。
        public TickDisplay Tick(Action<BitmapData> draw)
        {
            draw(Screen);
            _frame++;
            return Interpolation.EndTick(_frame, Compose(null), Compose);
        }

        public ComposedStage Compose(IReadOnlyDictionary<BitmapData, uint[]>? replacements) =>
            DisplayComposition.ComposeStageWithTexts(Environment.Stage, Width, Height, 0x222222, replacements);

        // 期待値: width × height の不透明の画像へ直接描いた画素。
        public uint[] Direct(int width, int height, Action<BitmapData> draw)
        {
            var image = new BitmapData(Environment, width, height, false, 0);
            draw(image);
            return image.Surface.Pixels;
        }
    }

    private static void AssertPixels(uint[] expected, uint[] actual, int width)
    {
        Assert.Equal(expected.Length, actual.Length);
        int at = expected.AsSpan().CommonPrefixLength(actual);
        if (at < expected.Length) Assert.Fail($"画素 {at}（{at % width}, {at / width}）: 期待 {expected[at]:X8}・実際 {actual[at]:X8}");
    }

    // 画面の層の期待値: 何も描かない画素は 0。
    private static uint[] ScreenLayer(params (int X, int Y, uint Pixel)[] pixels)
    {
        var layer = new uint[WideScene.Width * WideScene.Height];
        foreach (var (x, y, pixel) in pixels) layer[y * WideScene.Width + x] = pixel;
        return layer;
    }

    [Fact]
    public void 世界の層は覆う写しを表示の左上から広げほかの手順の置き場所をずらす()
    {
        var scene = new WideScene();
        // 段 3（960×720）・原点 (300, 200): 表示の左上 = (300 + 240 − 480, 200 + 180 − 360) = (60, 20)。ずらす量 = 原点 − 左上 = (240, 180)。
        void Draw(BitmapData img)
        {
            scene.Head(img, 3, 300, 200);
            scene.Thing(img, 100, 50);
            img.fillRect(new Rectangle(10, 20, 30, 4), 0xFF20C040);
        }
        Assert.Null(scene.Tick(Draw).Wide);   // 1 回目は記録する画像が無い
        var wide = scene.Tick(Draw).Wide!;
        Assert.Equal((3, 960, 720), (wide.Level, wide.Width, wide.Height));
        // 物は (100 + 240, 50 + 180)、塗りは (10 + 240, 20 + 180) から 30×4。
        AssertPixels(scene.Direct(960, 720, img =>
        {
            scene.Ground(img, 60, 20);
            scene.Thing(img, 340, 230);
            img.fillRect(new Rectangle(250, 200, 30, 4), 0xFF20C040);
        }), wide.World, 960);
        // 画面の札の手順が無いので、画面の層は全部 α 0。上の世界の札の手順が無いので、3 枚目は無い。
        AssertPixels(ScreenLayer(), wide.Screen, WideScene.Width);
        Assert.Null(wide.Upper);
        Assert.Empty(scene.Log);
    }

    [Theory]
    // 段 1（640×480）: (300 + 240 − 320, 200 + 180 − 240) = (220, 140)。ずらす量 (80, 60)。
    [InlineData(1, 300, 200, 640, 480, 220, 140)]
    // 段 2（720×540）: (300 + 240 − 360, 200 + 180 − 270) = (180, 110)。ずらす量 (120, 90)。
    [InlineData(2, 300, 200, 720, 540, 180, 110)]
    // マップの端（段 3）: 原点 (0, 0) は (−240, −180) を 0 で止めて (0, 0)。原点 (816, 936) は (576, 756) を (1296 − 960, 1296 − 720) = (336, 576) で止める。
    [InlineData(3, 0, 0, 960, 720, 0, 0)]
    [InlineData(3, 816, 936, 960, 720, 336, 576)]
    // 片方だけ止まる: 原点 (100, 900) は (−140, 720) → (0, 576)。
    [InlineData(3, 100, 900, 960, 720, 0, 576)]
    public void 世界の層の表示の左上は段ごとの大きさでマップの端に止まる(int level, int fx, int fy, int width, int height, int left, int top)
    {
        var scene = new WideScene();
        void Draw(BitmapData img)
        {
            scene.Head(img, level, fx, fy);
            scene.Thing(img, 100, 50);
        }
        scene.Tick(Draw);
        var wide = scene.Tick(Draw).Wide!;
        Assert.Equal((level, width, height), (wide.Level, wide.Width, wide.Height));
        AssertPixels(scene.Direct(width, height, img =>
        {
            scene.Ground(img, left, top);
            scene.Thing(img, 100 + fx - left, 50 + fy - top);
        }), wide.World, width);
    }

    [Fact]
    public void 広げた所は記録のときの元の画素で描く()
    {
        var scene = new WideScene();
        // 段 3・原点 (300, 200)・表示の左上 (60, 20)。マップの (71, 31) は今の絵の範囲（300〜780, 200〜560）の外で、広げた範囲の中
        // （地図の層の点は x が 5 の倍数・y が 3 の倍数だけなので重ならない）。
        void Draw(BitmapData img)
        {
            scene.Head(img, 3, 300, 200);
            scene.Back.setPixel(71, 31, 0x123456);   // 写しの後の書込み
        }
        scene.Tick(img => scene.Head(img, 3, 300, 200));
        var wide = scene.Tick(Draw).Wide!;
        Assert.Equal(0xFF123456u, scene.Back.Surface.Pixels[31 * WideScene.MapSize + 71]);
        // 世界の層の (71 − 60, 31 − 20) = (11, 11) は、書込みの前の画素 0xFF000000 | 71 << 16 | 31 << 8 = 0xFF471F00。
        Assert.Equal(0xFF471F00u, wide.World[11 * 960 + 11]);
        scene.Back.Surface.Pixels[31 * WideScene.MapSize + 71] = WideScene.BackPixel(71, 31);
        AssertPixels(scene.Direct(960, 720, img => scene.Ground(img, 60, 20)), wide.World, 960);
    }

    [Fact]
    public void 画面の層は黒と白の下地の差からαを作る()
    {
        var scene = new WideScene();
        void Draw(BitmapData img)
        {
            scene.Head(img, 3, 300, 200);
            WideScene.Ui(img, 3);
            img.copyPixels(scene.Text, scene.Text.rect, new Point(3, 3));      // 透過の元の 3 引数の copyPixels（不透明の先へは合成）
            img.fillRect(new Rectangle(0, 32, 2, 1), 0x20C040);                // 24 bit の色
            img.fillRect(new Rectangle(20, 32, 2, 1), 0);                      // 色 0
            scene.Pane(img, 30, 40);                                           // 不透明の元
        }
        scene.Tick(Draw);
        var wide = scene.Tick(Draw).Wide!;
        // 文字: 不透明の画素は α 255、半透明は元の乗算済みの値のまま（α 128 は 黒 0x80・白 127 + 128 = 255 で 255 − 127 = 128。α 64 は
        // 黒 0x40・白 191 + 64 = 255 で 255 − 191 = 64）、α 0 の画素は描かない（0）。fillRect は不透明（24 bit の色も色 0 も α 255）。
        var expected = ScreenLayer(
            (3, 3, 0xFFFFFFFF), (5, 3, 0x80808080), (6, 3, 0xFF000000), (4, 4, 0xFFFFFFFF), (5, 4, 0x40404040), (6, 4, 0xFFFF0000),
            (0, 32, 0xFF20C040), (1, 32, 0xFF20C040), (20, 32, 0xFF000000), (21, 32, 0xFF000000));
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 6; x++)
                expected[(40 + y) * WideScene.Width + 30 + x] = x == 0 && y == 0 ? 0xFFFFFFFF : 0xFF3060A0;
        AssertPixels(expected, wide.Screen, WideScene.Width);
        // 画面の札の手順は世界の層に入らない。
        AssertPixels(scene.Direct(960, 720, img => scene.Ground(img, 60, 20)), wide.World, 960);
    }

    [Fact]
    public void 層の印の順に手順がそれぞれの層へ入りTickの終わりで層は無しへ戻る()
    {
        var scene = new WideScene();
        // 世界 → 物 A → 画面 → 窓 → 世界 → 物 B → 画面 → 塗り（原作の UI の区間の HP バーと、世界の区間のフェードの形）。
        void Draw(BitmapData img)
        {
            scene.Head(img, 3, 300, 200);
            scene.Thing(img, 100, 50);
            WideScene.Ui(img, 3);
            scene.Pane(img, 2, 2);
            WideScene.World(img, 3);
            scene.Thing(img, 200, 60);
            WideScene.Ui(img, 3);
            img.fillRect(new Rectangle(0, 32, 2, 1), 0x20C040);
        }
        scene.Tick(Draw);
        var wide = scene.Tick(Draw).Wide!;
        AssertPixels(scene.Direct(960, 720, img =>
        {
            scene.Ground(img, 60, 20);
            scene.Thing(img, 340, 230);
            scene.Thing(img, 440, 240);
        }), wide.World, 960);
        var expected = ScreenLayer((0, 32, 0xFF20C040), (1, 32, 0xFF20C040));
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 6; x++)
                expected[(2 + y) * WideScene.Width + 2 + x] = x == 0 && y == 0 ? 0xFFFFFFFF : 0xFF3060A0;
        AssertPixels(expected, wide.Screen, WideScene.Width);

        // 世界の印で終わった Tick の次の、印の無い Tick は広い絵を作らない（今の層は Tick の終わりで無しへ戻る）。
        Assert.NotNull(scene.Tick(img =>
        {
            Draw(img);
            WideScene.World(img, 3);
        }).Wide);
        Assert.Null(scene.Tick(img => scene.Ground(img, 300, 200)).Wide);
    }

    [Fact]
    public void 印は空の矩形で色の上位がF900のfillRectだけ()
    {
        var scene = new WideScene();
        // 色の上位が違う空の fillRect と、印の色の空でない fillRect は印でない: 層は世界のままで、窓は世界の層へ入る。空でない方は塗る。
        void Draw(BitmapData img)
        {
            scene.Head(img, 3, 300, 200);
            img.fillRect(new Rectangle(0, 0, 0, 0), 0xF80013);
            img.fillRect(new Rectangle(5, 6, 1, 1), 0xF90013);
            scene.Pane(img, 2, 2);
        }
        scene.Tick(Draw);
        var wide = scene.Tick(Draw).Wide!;
        AssertPixels(scene.Direct(960, 720, img =>
        {
            scene.Ground(img, 60, 20);
            img.fillRect(new Rectangle(245, 186, 1, 1), 0xF90013);
            scene.Pane(img, 242, 182);
        }), wide.World, 960);
        AssertPixels(ScreenLayer(), wide.Screen, WideScene.Width);
        Assert.Equal(0, scene.Interpolation.Count(InterpolationOutcome.Mismatch));
    }

    // 画面の層の期待値: (x, y) に不透明の窓（6×4。左上だけ白）。
    private static uint[] PaneLayer(int x, int y)
    {
        var layer = ScreenLayer();
        PaneAt(layer, WideScene.Width, x, y);
        return layer;
    }

    // 透過の層（幅 width）の (x, y) へ、不透明の窓（6×4。左上だけ白）の画素を置く。
    private static void PaneAt(uint[] layer, int width, int x, int y)
    {
        for (int row = 0; row < 4; row++)
            for (int column = 0; column < 6; column++)
                layer[(y + row) * width + x + column] = column == 0 && row == 0 ? 0xFFFFFFFF : 0xFF3060A0;
    }

    // 透過の層（幅 width）の (x, y) へ、透過の文字（4×2）を不透明の先へ合成して黒と白の下地の差から戻した画素を置く: 乗算済みの値のまま
    // （不透明は α 255・半透明は元の値・α 0 は描かない〔0〕。画面の層は黒と白の下地の差からαを作る のテストと同じ値）。
    private static void TextAt(uint[] layer, int width, int x, int y)
    {
        for (int i = 0; i < WideScene.TextPixels.Length; i++) layer[(y + i / 4) * width + x + i % 4] = WideScene.TextPixels[i];
    }

    // 覆い（plan 2026-12-05-server-release-wide-fixes §3.1）: 覆いの札の手順は、世界の層の全体へ、画面の (0, 0) が世界の層の (ずらす量) に来る
    // 並びで画面の大きさ（480×360）ずつずらして描く。並べる位置 = ずらす量 + 480i・+ 360j のうち、世界の層に掛かる物。
    [Theory]
    // 段 3・原点 (300, 200): 左上 (60, 20)・ずらす量 (240, 180)。x は −240・240・720、y は −180・180・540。
    [InlineData(3, 300, 200, 960, 720, 60, 20, new[] { -240, 240, 720 }, new[] { -180, 180, 540 })]
    // 段 1（640×480）・原点 (300, 200): 左上 (220, 140)・ずらす量 (80, 60)。x は −400・80・560、y は −300・60・420。
    [InlineData(1, 300, 200, 640, 480, 220, 140, new[] { -400, 80, 560 }, new[] { -300, 60, 420 })]
    // マップの端（段 3・原点 (0, 0)）: 左上 (0, 0)・ずらす量 (0, 0)。x は 0・480、y は 0・360。
    [InlineData(3, 0, 0, 960, 720, 0, 0, new[] { 0, 480 }, new[] { 0, 360 })]
    public void 覆いの手順は世界の層の全体へ画面の大きさずつずらして並べ後の世界の手順がその上に乗る(int level, int fx, int fy, int width, int height,
        int left, int top, int[] xs, int[] ys)
    {
        var scene = new WideScene();
        // 世界 → 物 A → 覆い → 暗転（透過の 480×360 を (0, 0) へ。区切りにならない）→ 世界 → 物 B → 画面 → 窓（原作の FadeIn・DeadEffect の形）。
        void Draw(BitmapData img)
        {
            scene.Head(img, level, fx, fy);
            scene.Thing(img, 100, 50);
            WideScene.Cover(img, level);
            img.copyPixels(scene.Veil, scene.Veil.rect, new Point(0, 0));
            WideScene.World(img, level);
            scene.Thing(img, 200, 60);
            WideScene.Ui(img, level);
            scene.Pane(img, 2, 2);
        }
        scene.Tick(Draw);
        var wide = scene.Tick(Draw).Wide!;
        Assert.Equal((level, width, height), (wide.Level, wide.Width, wide.Height));
        int shiftX = fx - left, shiftY = fy - top;
        // 物 A は覆いの下、物 B は覆いの上。
        AssertPixels(scene.Direct(width, height, img =>
        {
            scene.Ground(img, left, top);
            scene.Thing(img, 100 + shiftX, 50 + shiftY);
            foreach (int y in ys)
                foreach (int x in xs)
                    img.copyPixels(scene.Veil, scene.Veil.rect, new Point(x, y));
            scene.Thing(img, 200 + shiftX, 60 + shiftY);
        }), wide.World, width);
        // 覆いは画面の層に入らない（画面の層は窓だけ）。
        AssertPixels(PaneLayer(2, 2), wide.Screen, WideScene.Width);
        Assert.Equal(0, scene.Interpolation.Count(InterpolationOutcome.Mismatch));
    }

    [Fact]
    public void 覆いは検算と今までの中間の絵を変えず広い絵の中間は中間のずらす量で並べる()
    {
        // マップの端（段 3）: 原点 (0, 0) → (10, 0)。表示の左上は (0, 0) のままで、ずらす量は今 (10, 0)・中間 (5, 0)。
        TickDisplay Run(bool marks)
        {
            var scene = new WideScene();
            void Draw(BitmapData img, int fx)
            {
                if (marks) WideScene.World(img, 3);
                scene.Ground(img, fx, 0);
                if (marks) WideScene.Cover(img, 3);
                img.copyPixels(scene.Veil, scene.Veil.rect, new Point(0, 0));
                if (marks) WideScene.World(img, 3);
                scene.Thing(img, 100 - fx, 50);
            }
            scene.Tick(img => Draw(img, 0));
            scene.Tick(img => Draw(img, 0));
            var moved = scene.Tick(img => Draw(img, 10));
            Assert.Equal((1, 2, 0, 0), (scene.Interpolation.Count(InterpolationOutcome.Interpolated), scene.Interpolation.Count(InterpolationOutcome.NoProcedure),
                scene.Interpolation.Count(InterpolationOutcome.OriginJump), scene.Interpolation.Count(InterpolationOutcome.Mismatch)));
            return moved;
        }
        var plain = Run(false);
        var marked = Run(true);
        Assert.Null(plain.Wide);
        // 今までの中間の絵（480×360）は印の無い場面と同じ（覆いは画面の画像の (0, 0) へ 1 枚）。
        Assert.Equal(plain.Intermediate!.Pixels, marked.Intermediate!.Pixels);
        var scene = new WideScene();
        // 今: x は 10 − 480 = −470・10・490、y は 0・360。世界の (100, 50) に止まった物は (100, 50)。
        AssertPixels(scene.Direct(960, 720, img =>
        {
            scene.Ground(img, 0, 0);
            foreach (int y in new[] { 0, 360 })
                foreach (int x in new[] { -470, 10, 490 })
                    img.copyPixels(scene.Veil, scene.Veil.rect, new Point(x, y));
            scene.Thing(img, 100, 50);
        }), marked.Wide!.World, 960);
        // 中間: x は 5 − 480 = −475・5・485。
        AssertPixels(scene.Direct(960, 720, img =>
        {
            scene.Ground(img, 0, 0);
            foreach (int y in new[] { 0, 360 })
                foreach (int x in new[] { -475, 5, 485 })
                    img.copyPixels(scene.Veil, scene.Veil.rect, new Point(x, y));
            scene.Thing(img, 100, 50);
        }), marked.WideIntermediate!.World, 960);
    }

    // 上の世界（plan 2026-12-05-server-release-wide-fixes §3.3）: 上の世界の札の手順は、W×H の黒と白の下地へ世界の層と同じずらす量で描き、
    // 画面の層と同じ式で α を作る（広い絵の 3 枚目。世界の層・画面の層には入らない）。上の世界の札の手順の無い Tick は 3 枚目が無い。
    [Theory]
    // 段 3・原点 (300, 200): 左上 (60, 20)・ずらす量 (240, 180)。
    [InlineData(3, 300, 200, 960, 720, 60, 20)]
    // 段 1（640×480）・原点 (300, 200): 左上 (220, 140)・ずらす量 (80, 60)。
    [InlineData(1, 300, 200, 640, 480, 220, 140)]
    // マップの端（段 3・原点 (816, 936)）: 左上 (336, 576)・ずらす量 (480, 360)。
    [InlineData(3, 816, 936, 960, 720, 336, 576)]
    public void 上の世界の札の手順は世界のずらす量で透過の3枚目へ描き世界の層と画面の層に入らない(int level, int fx, int fy, int width, int height,
        int left, int top)
    {
        var scene = new WideScene();
        // 世界 → 物 → 画面 → 窓 A → 上の世界 → 文字（透過の元の 3 引数の copyPixels）・塗り（24 bit の色）・窓 B（不透明の元）→ 画面 → 窓 C
        // （原作の UI の区間のドラッグの白枠 PlayScreen.as:2106 とカーソルに付く品の絵 LocateItemSlot.as:195 の形）。
        void Draw(BitmapData img)
        {
            scene.Head(img, level, fx, fy);
            scene.Thing(img, 100, 50);
            WideScene.Ui(img, level);
            scene.Pane(img, 2, 2);
            WideScene.Upper(img, level);
            img.copyPixels(scene.Text, scene.Text.rect, new Point(120, 70));
            img.fillRect(new Rectangle(10, 20, 2, 1), 0x20C040);
            scene.Pane(img, 30, 40);
            WideScene.Ui(img, level);
            scene.Pane(img, 200, 100);
        }
        scene.Tick(Draw);
        var wide = scene.Tick(Draw).Wide!;
        Assert.Equal((level, width, height), (wide.Level, wide.Width, wide.Height));
        int shiftX = fx - left, shiftY = fy - top;
        AssertPixels(scene.Direct(width, height, img =>
        {
            scene.Ground(img, left, top);
            scene.Thing(img, 100 + shiftX, 50 + shiftY);
        }), wide.World, width);
        var screen = PaneLayer(2, 2);
        PaneAt(screen, WideScene.Width, 200, 100);
        AssertPixels(screen, wide.Screen, WideScene.Width);
        // 上の世界の層（W×H）: 文字・塗り・窓 B を、置き場所 + ずらす量へ。塗りは不透明（24 bit の色も α 255）。
        var upper = new uint[width * height];
        TextAt(upper, width, 120 + shiftX, 70 + shiftY);
        upper[(20 + shiftY) * width + 10 + shiftX] = upper[(20 + shiftY) * width + 11 + shiftX] = 0xFF20C040;
        PaneAt(upper, width, 30 + shiftX, 40 + shiftY);
        AssertPixels(upper, wide.Upper!, width);
        Assert.Equal(0, scene.Interpolation.Count(InterpolationOutcome.Mismatch));
        // 上の世界の札の手順の無い Tick は 3 枚目が無い（世界の層と画面の層はある）。
        Assert.Null(scene.Tick(img =>
        {
            scene.Head(img, level, fx, fy);
            WideScene.Ui(img, level);
            scene.Pane(img, 2, 2);
        }).Wide!.Upper);
    }

    [Fact]
    public void 上の世界は検算と今までの中間の絵を変えず広い絵の中間は中間のずらす量で描く()
    {
        // マップの端（段 3）: 原点 (0, 0) → (10, 0)。表示の左上は (0, 0) のままで、ずらす量は今 (10, 0)・中間 (5, 0)。世界の (100, 50) に止まった物と、
        // 画面の (200, 100) に止まる上の世界の文字（カーソルに付く品の絵の形）。
        TickDisplay Run(bool marks)
        {
            var scene = new WideScene();
            void Draw(BitmapData img, int fx)
            {
                if (marks) WideScene.World(img, 3);
                scene.Ground(img, fx, 0);
                scene.Thing(img, 100 - fx, 50);
                if (marks) WideScene.Upper(img, 3);
                img.copyPixels(scene.Text, scene.Text.rect, new Point(200, 100));
                if (marks) WideScene.Ui(img, 3);
            }
            scene.Tick(img => Draw(img, 0));
            scene.Tick(img => Draw(img, 0));
            var moved = scene.Tick(img => Draw(img, 10));
            Assert.Equal((1, 2, 0, 0), (scene.Interpolation.Count(InterpolationOutcome.Interpolated), scene.Interpolation.Count(InterpolationOutcome.NoProcedure),
                scene.Interpolation.Count(InterpolationOutcome.OriginJump), scene.Interpolation.Count(InterpolationOutcome.Mismatch)));
            return moved;
        }
        var plain = Run(false);
        var marked = Run(true);
        Assert.Null(plain.Wide);
        // 今までの中間の絵（480×360）は印の無い場面と同じ。
        Assert.Equal(plain.Intermediate!.Pixels, marked.Intermediate!.Pixels);
        // 世界の層は、今も中間も世界の (100, 50) に止まった物だけ（文字は入らない）。
        var scene = new WideScene();
        var world = scene.Direct(960, 720, img =>
        {
            scene.Ground(img, 0, 0);
            scene.Thing(img, 100, 50);
        });
        AssertPixels(world, marked.Wide!.World, 960);
        AssertPixels(world, marked.WideIntermediate!.World, 960);
        // 上の世界の層: 文字は今 (200 + 10, 100)、中間 (200 + 5, 100)。
        var now = new uint[960 * 720];
        TextAt(now, 960, 210, 100);
        AssertPixels(now, marked.Wide.Upper!, 960);
        var middle = new uint[960 * 720];
        TextAt(middle, 960, 205, 100);
        AssertPixels(middle, marked.WideIntermediate.Upper!, 960);
    }

    [Fact]
    public void 条件に当たらないTickは広い絵を作らない()
    {
        // 作る Tick（比べる元）。
        var scene = new WideScene();
        scene.Tick(img => scene.Head(img, 3, 300, 200));
        Assert.NotNull(scene.Tick(img => scene.Head(img, 3, 300, 200)).Wide);
        // 印なし（段 0 の遊び）。
        Assert.Null(scene.Tick(img => scene.Ground(img, 300, 200)).Wide);
        // 段 0 の印。
        Assert.Null(scene.Tick(img => scene.Head(img, 0, 300, 200)).Wide);
        // 区切りが画面の札。
        Assert.Null(scene.Tick(img =>
        {
            WideScene.Ui(img, 3);
            scene.Ground(img, 300, 200);
        }).Wide);
        // 区切りが札なし（世界の印が区切りの後）。
        Assert.Null(scene.Tick(img =>
        {
            scene.Ground(img, 300, 200);
            WideScene.World(img, 3);
            scene.Thing(img, 100, 50);
        }).Wide);
        // 区切りが覆う写しでない（全体を覆う fillRect）。
        Assert.Null(scene.Tick(img =>
        {
            WideScene.World(img, 3);
            img.fillRect(new Rectangle(0, 0, WideScene.Width, WideScene.Height), 0xFF102030);
            scene.Thing(img, 100, 50);
        }).Wide);
        // 区切りの元が先より大きくない（480×360 の不透明の画像から全体を覆う写し）。
        var flat = new BitmapData(scene.Environment, WideScene.Width, WideScene.Height, false, 0xFF405060);
        Assert.Null(scene.Tick(img =>
        {
            WideScene.World(img, 3);
            img.copyPixels(flat, flat.rect, new Point(0, 0));
            scene.Thing(img, 100, 50);
        }).Wide);
        // 検算が合わない（区切りの後の記録しない書込み）。
        Assert.Null(scene.Tick(img =>
        {
            scene.Head(img, 3, 300, 200);
            img.setPixel(1, 1, 0xFF00FF);
        }).Wide);
        Assert.Equal(1, scene.Interpolation.Count(InterpolationOutcome.Mismatch));
        // 条件に当たる Tick に戻ると、また作る。
        Assert.NotNull(scene.Tick(img => scene.Head(img, 3, 300, 200)).Wide);
        // 合成が表示した画像が 2 枚。
        var second = new BitmapData(scene.Environment, 8, 8, false, 0xFF708090);
        scene.Environment.Stage.addChild(new Bitmap(scene.Environment, second));
        Assert.Null(scene.Tick(img => scene.Head(img, 3, 300, 200)).Wide);
    }

    [Fact]
    public void 広い絵の中間は中間の原点と置き場所で作る()
    {
        var scene = new WideScene();
        // 世界の (500, 300) に止まった物と、画面の (2, 2) に止まる窓。原点は (300, 200) から (306, 204) へ。
        void Draw(BitmapData img, int fx, int fy)
        {
            scene.Head(img, 3, fx, fy);
            scene.Thing(img, 500 - fx, 300 - fy);
            WideScene.Ui(img, 3);
            scene.Pane(img, 2, 2);
        }
        scene.Tick(img => Draw(img, 300, 200));
        var still = scene.Tick(img => Draw(img, 300, 200));
        Assert.Null(still.WideIntermediate);   // 前の手順が無い Tick は中間を作らない
        var moved = scene.Tick(img => Draw(img, 306, 204));
        var screen = ScreenLayer();
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 6; x++)
                screen[(2 + y) * WideScene.Width + 2 + x] = x == 0 && y == 0 ? 0xFFFFFFFF : 0xFF3060A0;
        // 今: 表示の左上 (306 + 240 − 480, 204 + 180 − 360) = (66, 24)。物は世界の (500, 300) − 左上 = (434, 276)。
        AssertPixels(scene.Direct(960, 720, img =>
        {
            scene.Ground(img, 66, 24);
            scene.Thing(img, 434, 276);
        }), moved.Wide!.World, 960);
        AssertPixels(screen, moved.Wide.Screen, WideScene.Width);
        // 中間: 原点 (303, 202)・表示の左上 (63, 22)。物は世界に止まったまま (500 − 63, 300 − 22) = (437, 278)。窓は動かない。
        var middle = moved.WideIntermediate!;
        Assert.Equal((3, 960, 720), (middle.Level, middle.Width, middle.Height));
        AssertPixels(scene.Direct(960, 720, img =>
        {
            scene.Ground(img, 63, 22);
            scene.Thing(img, 437, 278);
        }), middle.World, 960);
        AssertPixels(screen, middle.Screen, WideScene.Width);
        // 今までの中間の絵（480×360）も同じ中間の値: 原点 (303, 202)、物は (500 − 303, 300 − 202) = (197, 98)。
        var direct = scene.Direct(WideScene.Width, WideScene.Height, img =>
        {
            scene.Ground(img, 303, 202);
            scene.Thing(img, 197, 98);
            scene.Pane(img, 2, 2);
        });
        Assert.Equal(scene.Compose(new Dictionary<BitmapData, uint[]> { [scene.Screen] = direct }).Pixels, moved.Intermediate!.Pixels);

        // マップの端: 原点 (0, 0) → (10, 0) は表示の左上が (0, 0) のまま。中間の原点 (5, 0) で、世界の (100, 50) に止まった物は広い絵の (100, 50) のまま。
        var edge = new WideScene();
        void Edge(BitmapData img, int fx)
        {
            edge.Head(img, 3, fx, 0);
            edge.Thing(img, 100 - fx, 50);
        }
        edge.Tick(img => Edge(img, 0));
        edge.Tick(img => Edge(img, 0));
        var edged = edge.Tick(img => Edge(img, 10));
        var expected = edge.Direct(960, 720, img =>
        {
            edge.Ground(img, 0, 0);
            edge.Thing(img, 100, 50);
        });
        AssertPixels(expected, edged.Wide!.World, 960);
        AssertPixels(expected, edged.WideIntermediate!.World, 960);
    }

    [Fact]
    public void 補間の切は広い絵の今だけを返す()
    {
        var scene = new WideScene(interpolate: false);
        void Draw(BitmapData img, int fx, int fy)
        {
            scene.Head(img, 3, fx, fy);
            scene.Thing(img, 500 - fx, 300 - fy);
        }
        var first = scene.Tick(img => Draw(img, 300, 200));
        Assert.Null(first.Intermediate);
        Assert.Null(first.Wide);
        Assert.Null(first.WideIntermediate);
        scene.Tick(img => Draw(img, 300, 200));
        var moved = scene.Tick(img => Draw(img, 306, 204));
        Assert.Null(moved.Intermediate);
        Assert.Null(moved.WideIntermediate);
        AssertPixels(scene.Direct(960, 720, img =>
        {
            scene.Ground(img, 66, 24);
            scene.Thing(img, 434, 276);
        }), moved.Wide!.World, 960);
        Assert.Equal(0, scene.Interpolation.Count(InterpolationOutcome.Interpolated));
        Assert.Equal(0, scene.Interpolation.Count(InterpolationOutcome.Mismatch));
    }

    // 切の印のある Tick（段 1〜3）は、印の後を入と同じく記録して検算し、広い絵の今（世界・画面・上の世界の層）が入と同じ（印より前の全体を覆う
    // fillRect は、入では区切りの前で記録に残らず、切では記録しない）。入に戻した最初の Tick は、切の Tick の手順を前の手順にせず補わない。
    [Fact]
    public void 切で印のあるTickは広い絵の今が入と同じで入に戻した最初のTickは補わない()
    {
        var on = new WideScene();
        var off = new WideScene(interpolate: false);
        void Draw(WideScene scene, BitmapData img, int fx)
        {
            img.fillRect(new Rectangle(0, 0, WideScene.Width, WideScene.Height), 0xFF102030);
            scene.Head(img, 3, fx, 200);
            scene.Thing(img, 500 - fx, 100);
            WideScene.Ui(img, 3);
            scene.Pane(img, 2, 2);
            WideScene.Upper(img, 3);
            img.copyPixels(scene.Text, scene.Text.rect, new Point(120, 70));
        }
        for (int fx = 300; fx <= 306; fx += 2)
        {
            var now = on.Tick(img => Draw(on, img, fx));
            var only = off.Tick(img => Draw(off, img, fx));
            Assert.Null(only.Intermediate);
            Assert.Null(only.WideIntermediate);
            Assert.Equal(now.Wide is null, only.Wide is null);
            if (now.Wide is not { } wide) continue;
            Assert.Equal((wide.Level, wide.Width, wide.Height), (only.Wide!.Level, only.Wide.Width, only.Wide.Height));
            AssertPixels(wide.World, only.Wide.World, wide.Width);
            AssertPixels(wide.Screen, only.Wide.Screen, WideScene.Width);
            AssertPixels(wide.Upper!, only.Wide.Upper!, wide.Width);
        }
        Assert.Equal(2, on.Interpolation.Count(InterpolationOutcome.Interpolated));
        Assert.Equal((0, 4, 0, 0), (off.Interpolation.Count(InterpolationOutcome.Interpolated), off.Interpolation.Count(InterpolationOutcome.NoProcedure),
            off.Interpolation.Count(InterpolationOutcome.OriginJump), off.Interpolation.Count(InterpolationOutcome.Mismatch)));
        off.Interpolation.Interpolate = true;
        var first = off.Tick(img => Draw(off, img, 308));
        Assert.NotNull(first.Wide);
        Assert.Null(first.WideIntermediate);
        Assert.NotNull(off.Tick(img => Draw(off, img, 310)).WideIntermediate);
        Assert.Equal((1, 5), (off.Interpolation.Count(InterpolationOutcome.Interpolated), off.Interpolation.Count(InterpolationOutcome.NoProcedure)));
        Assert.Empty(off.Log);
    }

    [Fact]
    public void 広い絵はRuntimeの状態を変えず印のあるTickの今の絵と中間の絵も変えない()
    {
        // 層の印（画素を変えない fillRect）のある場面を、記録の口なし・ありで回す: 記録・Id の払出し・乱数・画像の中身が同じ。
        (FlashRecord[] Records, int NextId, double Random, string[] Prints) Run(bool record)
        {
            var scene = new WideScene();
            if (!record) scene.Environment.DrawRecorder = null;
            void Draw(BitmapData img, int fx)
            {
                scene.Head(img, 3, fx, 200);
                scene.Thing(img, 500 - fx, 100);
                WideScene.Ui(img, 3);
                scene.Pane(img, 2, 2);
            }
            scene.Tick(img => Draw(img, 300));
            scene.Tick(img => Draw(img, 300));
            var last = scene.Tick(img => Draw(img, 306));
            Assert.Equal(record, last.Wide is not null);
            Assert.Equal(record, last.WideIntermediate is not null);
            var images = new[] { scene.Screen, scene.Back, scene.Map, scene.Chars, scene.Window, scene.Text };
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

        // 印は手順に入らず、今までの中間の絵（480×360）は印の無い場面と同じ。
        ComposedStage Middle(bool marks)
        {
            var scene = new WideScene();
            void Draw(BitmapData img, int fx)
            {
                if (marks) WideScene.World(img, 3);
                scene.Ground(img, fx, 200);
                scene.Thing(img, 500 - fx, 100);
                if (marks) WideScene.Ui(img, 3);
                scene.Pane(img, 2, 2);
            }
            scene.Tick(img => Draw(img, 300));
            scene.Tick(img => Draw(img, 300));
            var last = scene.Tick(img => Draw(img, 306));
            Assert.Equal((1, 2, 0, 0), (scene.Interpolation.Count(InterpolationOutcome.Interpolated), scene.Interpolation.Count(InterpolationOutcome.NoProcedure),
                scene.Interpolation.Count(InterpolationOutcome.OriginJump), scene.Interpolation.Count(InterpolationOutcome.Mismatch)));
            return last.Intermediate!;
        }
        Assert.Equal(Middle(false).Pixels, Middle(true).Pixels);
    }
}
