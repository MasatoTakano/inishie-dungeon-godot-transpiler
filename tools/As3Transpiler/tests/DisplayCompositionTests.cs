using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Godot での起動の設計 §4.4 の表示物の行（scaleX・z・表示リストの合成・draw(DisplayObject)）。期待値は、読んだ Ruffle f442d833 の式
// （cache_scale_rotation・set_scale_x・Matrix の積・PixelSnapping・shape_utils の塗り・render_base）と、手書き版が Flash Player 32 で
// 観測した x・y・z の格納（Scripts/Core/As3/FlashCoord.cs）を、Runtime と別に Python で書いたもの（…\as3t-godot\task4\tools\
// expected.py。追跡しない）と、画素の中心の手計算。読込み画面は原作の SWF の値（Host の SwfTimeline）で作る。
public sealed class DisplayCompositionTests
{
    // ---- 文書クラス（生成物の形: 割当て専用の T(FlashEnvironment)・構築の本体・`super()` の位置の __as3_construct_MovieClip）
    private sealed class Doc : MovieClip
    {
        public MovieClip? loading = null;
        public TextField? load_size = null;
        public TextField? error_text = null;

        private Doc(FlashEnvironment environment) : base(environment) { }

        private void __as3_construct_Doc()
        {
            __as3_construct_MovieClip();
            addFrameScript(0d, AsFunction.Bind(this, "frame1"));
        }

        public object? frame1()
        {
            stop();
            return AsUndefined.Value;
        }
    }

    // 画像のクラスの代わり（生成物の img_door・img_loading と同じ形。資産の口が画素を返す）。
    private sealed class img_door : BitmapData
    {
        private img_door(FlashEnvironment environment) : base(environment) { }
        public static img_door __as3_new_img_door(FlashEnvironment environment, int param1 = 160, int param2 = 120)
        {
            var instance = new img_door(environment);
            instance.__as3_construct_BitmapData(param1, param2);
            return instance;
        }
    }

    private sealed class img_loading : BitmapData
    {
        private img_loading(FlashEnvironment environment) : base(environment) { }
        public static img_loading __as3_new_img_loading(FlashEnvironment environment, int param1 = 144, int param2 = 16)
        {
            var instance = new img_loading(environment);
            instance.__as3_construct_BitmapData(param1, param2);
            return instance;
        }
    }

    private static Type? Classes(string name) => name switch { "img_door" => typeof(img_door), "img_loading" => typeof(img_loading), _ => null };

    private sealed class Assets(TimelineSymbol document) : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => className switch
        {
            "img_door" => new BitmapAsset(2, 2, [0xFF000001, 0xFF000002, 0xFF000003, 0xFF000004]),
            "img_loading" => new BitmapAsset(2, 2, [0xFF0000A1, 0xFF0000A2, 0xFF0000A3, 0x80000000]),
            _ => null,
        };
        public object? Sound(string className) => null;
        public TimelineSymbol? MovieClip(string className) => className == "Doc" ? document : null;
    }

    private static (FlashHost Host, Doc Doc) Start(TimelineSymbol timeline)
    {
        var host = new FlashHost(new FlashHostOptions { Assets = new Assets(timeline) });
        var doc = (Doc)host.LoadDocument(typeof(Doc));
        host.RunFrame();
        host.Environment.Stage.quality = StageQuality.LOW;   // Main.as:212
        return (host, doc);
    }

    private static uint At(uint[] pixels, int x, int y) => pixels[y * 480 + x];

    private const uint Background = 0xFF222222;

    // ---- 表示リストの合成（読込み画面: SWF の主タイムラインのフレーム 1）
    [Fact]
    public void 読込み画面はSWFの行列で画像を最近傍に引きバーと背景を合成する()
    {
        var (host, doc) = Start(SwfTimeline.Symbol("Main", Classes)!);
        var bar = (MovieClip)AsOps.Get(doc.loading!, "load_bar")!;
        uint[] screen = host.CaptureScreen();
        Assert.Equal(480 * 360, screen.Length);
        // img_door（2×2）は 196604/65536 倍: 中心 (x + 0.5) ÷ 2.99993896484375 の floor。覆うのは [0, 5.9998779296875)。
        Assert.Equal(new[] { 0xFF000001u, 0xFF000001u, 0xFF000001u, 0xFF000002u, 0xFF000002u, 0xFF000002u, Background }, Enumerable.Range(0, 7).Select(x => At(screen, x, 0)));
        Assert.Equal((0xFF000003u, 0xFF000004u, Background), (At(screen, 2, 3), At(screen, 5, 5), At(screen, 0, 6)));
        // img_loading（2×2）は loading (150, 139) の中の (30, 13) に 131070/65536 倍: [180, 183.9999) × [152, 155.9999)。半透明の画素は背景へ blend_over。
        Assert.Equal((Background, 0xFF0000A1u, 0xFF0000A1u, 0xFF0000A2u, 0xFF0000A2u, Background),
            (At(screen, 179, 152), At(screen, 180, 152), At(screen, 181, 153), At(screen, 182, 152), At(screen, 183, 153), At(screen, 184, 152)));
        Assert.Equal((0xFF0000A3u, 0xFF111111u, Background), (At(screen, 180, 155), At(screen, 183, 155), At(screen, 180, 156)));
        // バー（DefineShape 3: 0〜1760 × −80〜40 twips の白）は load_bar の a = 745/65536 で、x は [196, 197.0003)・y は [188, 194)。
        Assert.Equal((0xFFFFFFFFu, 0xFFFFFFFFu, Background, Background, Background), (At(screen, 196, 188), At(screen, 196, 193), At(screen, 197, 188), At(screen, 196, 187), At(screen, 196, 194)));
        // scaleX を 0.5 にすると [196, 240)。0 にすると描かない。
        bar.scaleX = 0.5;
        screen = host.CaptureScreen();
        Assert.Equal((0xFFFFFFFFu, 0xFFFFFFFFu, Background, Background), (At(screen, 196, 188), At(screen, 239, 193), At(screen, 240, 188), At(screen, 195, 190)));
        bar.scaleX = 0;
        Assert.Equal(Background, At(host.CaptureScreen(), 196, 188));
        bar.scaleX = double.NaN;
        Assert.Equal(Background, At(host.CaptureScreen(), 196, 188));
    }

    [Fact]
    public void TextFieldの文字は描かずstageの位置と書式を一覧で返す()
    {
        var (_, doc) = Start(SwfTimeline.Symbol("Main", Classes)!);
        var stage = doc.stage!;
        // 空の文字は一覧に入らない。
        Assert.Empty(DisplayComposition.ComposeStageWithTexts(stage, 480, 360, 0x222222).Texts);
        doc.load_size!.text = "3690372/3681000";   // Main.as:227 の形
        var composed = DisplayComposition.ComposeStageWithTexts(stage, 480, 360, 0x222222);
        Assert.Equal(DisplayComposition.ComposeStage(stage, 480, 360, 0x222222), composed.Pixels);
        // load_size は (2040, 521) twips、DefineEditText 7 の枠は (−40, 5499, −40, 2139)、フォント 6・240 twips・青・左揃え・行間 40 twips。
        var text = Assert.Single(composed.Texts);
        Assert.Equal(new ComposedText(100, 24.05, 276.95, 108.95, "3690372/3681000", 6, 12, 0xFF0000FF, 0, 2, WordWrap: false, Multiline: false), text);
    }

    // タイムラインの TextField の枠は DefineEditText の枠（Ruffle edit_text.rs:2648-2678 の枠。文字の一覧の枠と同じ値）。width・height の
    // 書込みは右・下の辺を動かし、文字の一覧の枠も変わる。
    [Fact]
    public void タイムラインのTextFieldの寸法はDefineEditTextの枠で書込みは文字の一覧の枠を変える()
    {
        var (_, doc) = Start(SwfTimeline.Symbol("Main", Classes)!);
        var field = doc.load_size!;
        Assert.Equal((276.95, 108.95), (field.width, field.height));   // 枠 (−40, 5499, −40, 2139)
        field.width = 300.5;
        field.height = 20;
        field.text = "1/2";
        var text = Assert.Single(DisplayComposition.ComposeStageWithTexts(doc.stage!, 480, 360, 0x222222).Texts);
        Assert.Equal((100d, 24.05, 300.5, 20d), (text.X, text.Y, text.Width, text.Height));
        Assert.Equal((300.5, 20d), (field.width, field.height));
    }

    // 原作が書くのは text だけ。AS3 が書式（defaultTextFormat・textColor・displayAsPassword）を書いたタイムラインの TextField は、一覧の
    // 書式（タイムラインの DefineEditText）と違う見た目になるので部分の印（defaultTextFormat は文字の無いときに書く: 文字のある欄への書込みは
    // 書込みの部分の印）。
    [Fact]
    public void AS3が書式を書いたタイムラインのTextFieldの文字の合成は明示的に失敗する()
    {
        foreach (Action<TextField> write in new Action<TextField>[]
                 {
                     field => field.defaultTextFormat = new TextFormat { size = 12d },
                     field => field.textColor = 0xFF0000,
                     field => field.displayAsPassword = true,
                 })
        {
            var (_, doc) = Start(SwfTimeline.Symbol("Main", Classes)!);
            var field = doc.load_size!;
            write(field);
            field.text = "1/2";
            Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStageWithTexts(doc.stage!, 480, 360, 0x222222));
        }
    }

    // 縮小する画像は mip-mapping（ActionScript 3.0 Reference の StageQuality.LOW）を写していないので部分の印。PixelSnapping auto で拡大が
    // 1 になる 0.999〜1.001 は縮小でない。
    [Fact]
    public void 縮小する画像の合成は明示的に失敗する()
    {
        var environment = new FlashEnvironment();
        environment.Stage.quality = StageQuality.LOW;
        var holder = new Sprite(environment) { scaleX = 0.5 };
        holder.addChild(new Bitmap(environment, BitmapData.FromEmbeddedSymbol(environment, 2, 1, [0xFF0000AA, 0xFF0000BB])));
        environment.Stage.addChild(holder);
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStage(environment.Stage, 480, 360, 0x222222));
        holder.scaleX = 0.9995;
        uint[] screen = DisplayComposition.ComposeStage(environment.Stage, 480, 360, 0x222222);
        Assert.Equal((0xFF0000AAu, 0xFF0000BBu, Background), (At(screen, 0, 0), At(screen, 1, 0), At(screen, 2, 0)));
    }

    [Fact]
    public void AS3が作った木の画像はPixelSnappingのautoで移動をpxへ丸める()
    {
        var environment = new FlashEnvironment();
        environment.Stage.quality = "LOW";   // 大文字・小文字を区別しない（Ruffle render/src/quality.rs の from_wstr）
        var holder = new Sprite(environment) { x = 10.25 };
        var image = new Bitmap(environment, BitmapData.FromEmbeddedSymbol(environment, 2, 1, [0xFF0000AA, 0xFF0000BB])) { x = 1.25 };
        holder.addChild(image);
        environment.Stage.addChild(holder);
        holder.addChild(new Bitmap(environment));   // 画像の無い Bitmap は描かない
        uint[] screen = DisplayComposition.ComposeStage(environment.Stage, 480, 360, 0x222222);
        // 移動は 230 twips = 11.5 px → auto で 12（0.5 は 0 から遠い方）。丸めなければ 11 から覆う。
        Assert.Equal((Background, 0xFF0000AAu, 0xFF0000BBu, Background), (At(screen, 11, 0), At(screen, 12, 0), At(screen, 13, 0), At(screen, 14, 0)));
    }

    [Fact]
    public void 図形は塗りの番号の順に左右どちらかに番号を持つ辺のevenoddで画素の中心を塗る()
    {
        // 外の矩形（塗り 1 が内側）と内の矩形（外側が塗り 1・内側が塗り 2）。塗り 1 は輪、塗り 2 は内側（DefineShape3 1017 の形の直線版）。
        var shape = new TimelineShapeCharacter(30, new TwipsRect(0, 200, 0, 200), [0xFFFFFFFF, 0x99000000],
        [
            new(TimelineShapeRecordKind.Move, 200, 0, Fill0: 1, Fill1: 0),
            new(TimelineShapeRecordKind.Line, 0, 0),
            new(TimelineShapeRecordKind.Line, 0, 200),
            new(TimelineShapeRecordKind.Line, 200, 200),
            new(TimelineShapeRecordKind.Line, 200, 0),
            new(TimelineShapeRecordKind.Move, 140, 60, Fill0: 1, Fill1: 2),
            new(TimelineShapeRecordKind.Line, 140, 140),
            new(TimelineShapeRecordKind.Line, 60, 140),
            new(TimelineShapeRecordKind.Line, 60, 60),
            new(TimelineShapeRecordKind.Line, 140, 60),
        ]);
        var (host, _) = Start(new TimelineSymbol(0, [[new TimelinePlace(1, shape, null, new TimelineMatrix(1, 0, 0, 1, 0, 0))]]));
        uint[] screen = host.CaptureScreen();
        // 0x99 の黒は背景 0x222222 へ blend_over: 0x22 × 103 >> 8 = 0x0D。
        Assert.Equal((0xFFFFFFFFu, 0xFFFFFFFFu, 0xFF0D0D0Du, 0xFF0D0D0Du, 0xFFFFFFFFu, 0xFFFFFFFFu, Background, Background),
            (At(screen, 0, 0), At(screen, 2, 2), At(screen, 3, 3), At(screen, 6, 6), At(screen, 7, 7), At(screen, 9, 9), At(screen, 10, 0), At(screen, 0, 10)));
    }

    [Fact]
    public void 合成の対象外の形は明示的に失敗する()
    {
        var curve = new TimelineShapeCharacter(31, new TwipsRect(0, 200, 0, 200), [0xFFFFFFFF],
        [
            new(TimelineShapeRecordKind.Move, 0, 0, Fill1: 1),
            new(TimelineShapeRecordKind.Curve, 200, 200, 200, 0),
            new(TimelineShapeRecordKind.Line, 0, 0),
        ]);
        var (curved, _) = Start(new TimelineSymbol(0, [[new TimelinePlace(1, curve, null, TimelineMatrix.Identity)]]));
        Assert.Throws<AsNotImplementedException>(() => curved.CaptureScreen());

        // 文字の後に描く物があると、文字を上に描けない。
        var text = new TimelineEditTextCharacter(40, new TwipsRect(0, 400, 0, 400), 6, 240, 0xFF000000, 0, 40, false, false, false, true, false, false, "abc");
        var picture = new TimelineBitmapCharacter(41, "img_door", environment => BitmapData.FromEmbeddedSymbol(environment, 1, 1, [0xFFFFFFFF]));
        var (covered, _) = Start(new TimelineSymbol(0, [[new TimelinePlace(1, text, null, TimelineMatrix.Identity), new TimelinePlace(2, picture, null, TimelineMatrix.Identity)]]));
        Assert.Throws<AsNotImplementedException>(() => covered.CaptureScreen());
        var (underneath, _) = Start(new TimelineSymbol(0, [[new TimelinePlace(1, picture, null, TimelineMatrix.Identity), new TimelinePlace(2, text, null, TimelineMatrix.Identity)]]));
        Assert.Equal("abc", Assert.Single(DisplayComposition.ComposeStageWithTexts(underneath.Environment.Stage, 480, 360, 0x222222).Texts).Text);
        // フォーカスのあるタイムラインの欄の範囲の選択は、置き方を作っていないので部分の印（plan「実機プレイで B10 まで」の Task 6）。
        var timelineField = underneath.Environment.Root!.__as3_children.OfType<TextField>().Single();
        underneath.Environment.Stage.focus = timelineField;
        timelineField.__as3_TextControl(TextControl.SelectAll);
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStageWithTexts(underneath.Environment.Stage, 480, 360, 0x222222));

        // stage.quality が low でない・AS3 が作った TextField の文字・z を書いた物。
        var environment = new FlashEnvironment();
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStage(environment.Stage, 4, 4, 0));
        environment.Stage.quality = StageQuality.LOW;
        var field = new TextField(environment);
        environment.Stage.addChild(field);
        Assert.Equal(16, DisplayComposition.ComposeStage(environment.Stage, 4, 4, 0).Length);   // 空の文字は描く物が無い
        field.text = "名前";
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStage(environment.Stage, 4, 4, 0));
        environment.Stage.removeChild(field);
        var lifted = new Sprite(environment) { z = 1 };
        environment.Stage.addChild(lifted);
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStage(environment.Stage, 4, 4, 0));
    }

    // ---- draw(DisplayObject)（operations.rs:1513-1518: 根の自分の行列は使わず、子は自分の行列で重ねる。TitleScreen.as:2740 の形）
    [Fact]
    public void DisplayObjectのdrawは根の行列を使わず子を重ねる()
    {
        var environment = new FlashEnvironment();
        environment.Stage.quality = StageQuality.LOW;
        var title = new Sprite(environment) { x = 5, y = 7 };
        var screenImage = new BitmapData(environment, 3, 2, false, 0);
        screenImage.fillRect(new Rectangle(0, 0, 3, 1), 0xFF102030);
        screenImage.fillRect(new Rectangle(0, 1, 3, 1), 0xFF405060);
        title.addChild(new Bitmap(environment, screenImage));
        title.addChild(new Bitmap(environment, BitmapData.FromEmbeddedSymbol(environment, 1, 1, [0x80800000])) { x = 1, y = 1 });
        var tempImage = new BitmapData(environment, 3, 2, false);
        tempImage.draw(title);
        // (1, 1) は 0xFF405060 へ 0x80800000 を blend_over（0x40 × 128 >> 8 = 0x20 …）。
        Assert.Equal(new[] { 0xFF102030u, 0xFF102030u, 0xFF102030u, 0xFF405060u, 0xFFA02830u, 0xFF405060u },
            Enumerable.Range(0, 6).Select(i => tempImage.ReadStored(i % 3, i / 3)));
    }

    [Fact]
    public void DisplayObjectのdrawの対象外の形は明示的に失敗する()
    {
        var environment = new FlashEnvironment();
        var holder = new Sprite(environment);
        holder.addChild(new Bitmap(environment, BitmapData.FromEmbeddedSymbol(environment, 1, 1, [0xFFFFFFFF])));
        var target = new BitmapData(environment, 2, 2, true, 0);
        Assert.Throws<AsNotImplementedException>(() => target.draw(holder));   // stage.quality が low でない
        environment.Stage.quality = StageQuality.LOW;
        var field = new TextField(environment) { text = "x" };
        holder.addChild(field);
        Assert.Throws<AsNotImplementedException>(() => target.draw(holder));   // 文字のある TextField
        Assert.All(Enumerable.Range(0, 4), i => Assert.Equal(0u, target.ReadStored(i % 2, i / 2)));
    }

    // ---- scaleX（display_object.rs:486-520 cache_scale_rotation・:560-595 set_scale_x。百分率で持つ）
    [Fact]
    public void scaleXは行列から百分率で取り込み書いた値は百分率を経て読む()
    {
        var (_, doc) = Start(SwfTimeline.Symbol("Main", Classes)!);
        var bar = (MovieClip)AsOps.Get(doc.loading!, "load_bar")!;
        Assert.Equal(745d / 65536, bar.scaleX);   // 置いたときの a（f32 で 0.0113677978515625）
        var sprite = new Sprite(new FlashEnvironment());
        Assert.Equal(1d, sprite.scaleX);
        sprite.scaleX = 0.007;
        Assert.Equal(0.007000000000000001, sprite.scaleX);   // (0.007 × 100) ÷ 100
        sprite.scaleX = double.NaN;
        Assert.True(double.IsNaN(sprite.scaleX));
        Assert.Equal(1d, (double)AsOps.Get(new Sprite(new FlashEnvironment()), "scaleX")!);
    }

    [Fact]
    public void 読込みのバーのscaleXに0_1を10回足すとちょうど1になる()
    {
        // Main.as:229-239（`scaleX += 0.1` を毎フレーム）。百分率を経るので 10 回で 1.0（double の和なら 0.9999999999999999）。
        var bar = new MovieClip(new FlashEnvironment()) { scaleX = 0 };
        var read = new List<double>();
        for (int i = 0; i < 10; i++)
        {
            bar.scaleX += 0.1;
            read.Add(bar.scaleX);
        }
        Assert.Equal(new[] { 0.1, 0.2, 0.30000000000000004, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1.0 }, read);
    }

    // ---- z（手書き版の観測 FlashCoord.cs: z を書いた物は以後 x・y・z を f32(v × 20) ÷ 20 で持つ）
    [Fact]
    public void zを書くまではtwipsの切り捨てで書いた後はf32の格納になる()
    {
        var sprite = new Sprite(new FlashEnvironment());
        Assert.Equal(0d, sprite.z);
        sprite.x = 0.123;
        sprite.y = 100000.123;
        Assert.Equal((0.1, 100000.1), (sprite.x, sprite.y));
        sprite.z = 1.234;
        Assert.Equal(1.234000015258789, sprite.z);
        Assert.Equal((0.1, 100000.1), (sprite.x, sprite.y));   // 切り替えで置き直さない
        sprite.x = 0.123;
        sprite.y = 100000.123;
        Assert.Equal((0.12300000190734864, 100000.125), (sprite.x, sprite.y));
        sprite.z = 0;
        sprite.x = -0.07;
        Assert.Equal((0d, -0.06999999880790711), (sprite.z, sprite.x));   // z を 0 へ戻しても 3D の格納のまま
    }

    [Fact]
    public void zの対象外の値と3Dの物の局所マウスは明示的に失敗する()
    {
        var environment = new FlashEnvironment();
        var sprite = new Sprite(environment);
        Assert.Throws<AsNotImplementedException>(() => sprite.z = double.NaN);
        Assert.Throws<AsNotImplementedException>(() => sprite.z = double.PositiveInfinity);
        sprite.z = 2;
        Assert.Throws<AsNotImplementedException>(() => sprite.x = 1e9);
        environment.Stage.addChild(sprite);
        Assert.Throws<AsNotImplementedException>(() => sprite.mouseX);
        // 拡大のある物の局所マウスも、平行移動だけの式では求められない。
        var scaled = new Sprite(environment) { scaleX = 2 };
        Assert.Throws<AsNotImplementedException>(() => scaled.mouseX);
        Assert.Equal(0d, new Sprite(environment).mouseX);
    }
}
