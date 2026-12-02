using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 入力欄（plan「実機プレイで B10 まで」の Task 4: ひみつのコードの窓 CodeWindow.as:92-119 ほか）の規則。期待値は、読んだ Ruffle f442d833 の
// 行（core/src/player.rs の押下とキーの配送・core/src/focus_tracker.rs・core/src/display_object/edit_text.rs の編集と restrict と
// screen_position_to_index・core/src/font/font_like.rs の字の幅・core/src/avm2/globals/date.rs）と、Windows の msgothic.ttc の hmtx（MS Gothic の
// 半角は em の半分）から手で計算したもの。欄は CodeWindow.as:96-118 の形（14 px・太字・字間 1・幅 114・高さ 21・背景 0xEEEEEE・
// restrict "a-zA-Z0-9"・maxChars 12）。
public sealed class TextInputTests
{
    private sealed class Doc : MovieClip
    {
        private Doc(FlashEnvironment environment) : base(environment) { }
        private void __as3_construct_Doc() => __as3_construct_MovieClip();
    }

    private sealed class NoAssets : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => null;
        public object? Sound(string className) => null;
        public TimelineSymbol? MovieClip(string className) => null;
    }

    // 文書クラス → 画面の Sprite（480×360 の Bitmap を 1 枚。TitleScreen.as:340 の形）→ 入力欄。stage の KEY_DOWN と MOUSE_DOWN を記録する
    // （Main.as:215・:1739 の形。MOUSE_DOWN のときのフォーカスも書く）。
    private static (FlashHost Host, Sprite Screen, TextField Field, List<string> Log) Start(double startTime = 0)
    {
        var host = new FlashHost(new FlashHostOptions { Assets = new NoAssets(), StartTime = startTime });
        var doc = host.LoadDocument(typeof(Doc));
        host.RunFrame();
        var environment = host.Environment;
        environment.Stage.quality = StageQuality.LOW;
        var screen = new Sprite(environment);
        screen.addChild(Picture(environment));
        doc.addChild(screen);
        var field = CodeField(environment, 100, 50);
        screen.addChild(field);
        var log = new List<string>();
        var stage = environment.Stage;
        string Focus() => stage.focus is null ? "null" : ReferenceEquals(stage.focus, field) ? "field" : "other";
        stage.addEventListener(MouseEvent.MOUSE_DOWN, new AsFunction((_, _) =>
        {
            log.Add($"down focus={Focus()}");
            return AsUndefined.Value;
        }));
        stage.addEventListener(KeyboardEvent.KEY_DOWN, new AsFunction((_, arguments) =>
        {
            var e = (KeyboardEvent)arguments[0]!;
            log.Add($"key {e.keyCode} {e.charCode} target={(ReferenceEquals(e.target, field) ? "field" : ReferenceEquals(e.target, stage) ? "stage" : "other")}");
            return AsUndefined.Value;
        }));
        return (host, screen, field, log);
    }

    private static Bitmap Picture(FlashEnvironment environment) =>
        new(environment, BitmapData.FromEmbeddedSymbol(environment, 480, 360, Enumerable.Repeat(0xFF000000u, 480 * 360).ToArray()));

    private static TextField CodeField(FlashEnvironment environment, double x, double y) => new(environment)
    {
        defaultTextFormat = new TextFormat { size = 14d, font = "ＭＳ　ゴシック", align = TextFormatAlign.LEFT, bold = true, letterSpacing = 1d },
        x = x, y = y, width = 114, height = 21, text = "", textColor = 0, border = false, type = TextFieldType.INPUT, selectable = true,
        background = true, backgroundColor = 15658734, restrict = "a-zA-Z0-9", maxChars = 12,
    };

    private static HostInput[] Press(int x, int y) => [new PointerMoveInput(x, y), new PointerButtonInput(true), new PointerButtonInput(false)];

    // 打った字（英字は keyCode が大文字の番号、charCode が字）。
    private static HostInput[] Type(string text) => text.Select(c => (HostInput)new KeyInput(true, char.ToUpperInvariant(c), c)).ToArray();

    // ---- 押下とフォーカス（player.rs:1890-1972・focus_tracker.rs:99-121・edit_text.rs:3043-3048 → :1599-1652）

    [Fact]
    public void 押下は当たった欄へフォーカスを移してからMOUSE_DOWNを配り外を押すとフォーカスを外す()
    {
        var (host, _, field, log) = Start();
        host.RunFrame([.. Press(150, 60), .. Type("milk")]);
        Assert.Equal("milk", field.text);
        Assert.Same(field, host.Environment.Stage.focus);
        // KEY_DOWN はフォーカスの欄へ配って bubbles で stage へ届き（Main の KeyDownFunc が今どおり動く）、字はその後に入る。
        Assert.Equal(new[] { "down focus=field", "key 77 109 target=field", "key 73 105 target=field", "key 76 108 target=field", "key 75 107 target=field" }, log);
        log.Clear();
        // 欄の外（画面の Bitmap: 画面の Sprite が当たる。フォーカスを取れない）を押すと外れ、キーは stage へ行って字は入らない。
        host.RunFrame([.. Press(300, 200), .. Type("a")]);
        Assert.Null(host.Environment.Stage.focus);
        Assert.Equal("milk", field.text);
        Assert.Equal(new[] { "down focus=null", "key 65 97 target=stage" }, log);
    }

    // 字の幅は 8 px（MS Gothic 14 px の半角 7 px + 字間 1 px）。押した x − (欄の左 100 + 余白 2) が字の左の辺以上で、字の幅の半分（4 px）より
    // 右なら次の境。
    [Fact]
    public void 押した所のキャレットは字の幅の半分で前後に分け左の余白は0で文字の後ろは文字の終わり()
    {
        var (host, _, field, _) = Start();
        host.RunFrame([.. Press(150, 60), .. Type("milk")]);
        foreach (var (x, caret) in new[] { (122, 2), (123, 3), (100, 0), (104, 0), (107, 1), (200, 4), (214, 4) })
        {
            host.RunFrame(Press(x, 60));
            Assert.Equal((x, caret), (x, field.__as3_caret));
        }
        // キャレットの所へ入る。
        host.RunFrame([.. Press(122, 60), .. Type("X")]);
        Assert.Equal(("miXlk", 3), (field.text, field.__as3_caret));
        // 選べない欄はキャレットを置かない（フォーカスは移る）。
        field.selectable = false;
        host.RunFrame(Press(300, 200));
        host.RunFrame(Press(102, 60));
        Assert.Equal(3, field.__as3_caret);
        Assert.Same(field, host.Environment.Stage.focus);
    }

    // 当たり判定は、子を InteractiveObject を先に、それぞれ上から見る（movie_clip.rs:3170-3260）。
    [Fact]
    public void 当たり判定は容器の中で欄を先に見て上の容器の画像が当たれば欄は当たらない()
    {
        var (host, screen, field, _) = Start();
        screen.addChild(Picture(host.Environment));   // 同じ容器の、欄より上の Bitmap
        host.RunFrame(Press(150, 60));
        Assert.Same(field, host.Environment.Stage.focus);
        var cover = new Sprite(host.Environment);      // 上の容器の Bitmap
        cover.addChild(Picture(host.Environment));
        host.Environment.Root!.addChild(cover);
        host.RunFrame(Press(150, 60));
        Assert.Null(host.Environment.Stage.focus);
        // 枠の辺を含む（swf の Rectangle::contains）。
        host.Environment.Root.removeChild(cover);
        host.RunFrame(Press(214, 71));
        Assert.Same(field, host.Environment.Stage.focus);
        host.RunFrame(Press(215, 71));
        Assert.Null(host.Environment.Stage.focus);
    }

    [Fact]
    public void 表示リストから外した欄はフォーカスを落としキーはstageへ届く()
    {
        var (host, screen, field, log) = Start();
        host.Environment.Stage.focus = field;
        screen.removeChild(field);   // CodeWindow.as:214 closeSet
        Assert.Null(host.Environment.Stage.focus);
        log.Clear();
        host.RunFrame(Type("a"));
        Assert.Equal(new[] { "key 65 97 target=stage" }, log);
    }

    // ---- 文字の入力と編集のキー（edit_text.rs:2029-2095 text_input・:1701-1833 text_control_input・desktop/src/util.rs:19-61）

    [Fact]
    public void 字はrestrictの字へ直してmaxCharsで切り制御の字とCtrlとAltの字と編集できない欄には入れない()
    {
        var (host, _, field, _) = Start();
        field.restrict = "a-z0-9";   // LoginWindow.as:151 の形: 大文字は小文字へ直る
        host.RunFrame([.. Press(150, 60), .. Type("Ab-9"), new KeyInput(true, 13, 13), new KeyInput(true, 77, 109, CtrlKey: true),
            new KeyInput(true, 77, 109, AltKey: true), new KeyInput(true, 16, 0)]);
        Assert.Equal("ab9", field.text);
        host.RunFrame(Type("cdefghijklmnop"));
        Assert.Equal(("ab9cdefghijk", 12), (field.text, field.__as3_caret));   // maxChars 12
        field.type = TextFieldType.DYNAMIC;
        field.text = "";
        host.RunFrame([.. Type("a"), new KeyInput(true, 8)]);
        Assert.Equal("", field.text);
    }

    [Fact]
    public void restrictは字と範囲を読み欠けた範囲と逆の範囲はRuffleのとおりで大文字と小文字を直す()
    {
        Assert.Equal("aZ09", TextField.__as3_Restrict("a-zA-Z0-9", "aZ-09!"));
        Assert.Equal("az09", TextField.__as3_Restrict("a-z0-9", "aZ-09"));
        Assert.Equal("AB", TextField.__as3_Restrict("A-Z", "ab"));
        Assert.Equal("a-z!", TextField.__as3_Restrict(null, "a-z!"));
        Assert.Equal("", TextField.__as3_Restrict("", "abc"));
        Assert.Equal("!-", TextField.__as3_Restrict("-0", "!-a"));     // `-0` は \0-0
        Assert.Equal("aa", TextField.__as3_Restrict("a-", "abaB"));    // `a-` は a（B は b へ直っても通らない。A へ直す前の小文字 b も通らない）
        Assert.Equal("z", TextField.__as3_Restrict("z-a", "azm"));     // `z-a` は z
        Assert.Throws<AsNotImplementedException>(() => TextField.__as3_Restrict("^a", "b"));
        Assert.Throws<AsNotImplementedException>(() => TextField.__as3_Restrict("\\-", "-"));
    }

    [Fact]
    public void 編集のキーはキャレットの前後を消し左右と行の頭と終わりへ動かす()
    {
        var (host, _, field, _) = Start();
        host.RunFrame([.. Press(150, 60), .. Type("abcd")]);
        HostInput Key(uint code) => new KeyInput(true, code);
        var steps = new (uint Key, string Text, int Caret)[]
        {
            (37, "abcd", 3), (37, "abcd", 2), (8, "acd", 1), (46, "ad", 1), (36, "ad", 0), (37, "ad", 0), (8, "ad", 0), (35, "ad", 2), (39, "ad", 2),
            (46, "ad", 2), (13, "ad", 2),
        };
        foreach (var (key, text, caret) in steps)
        {
            host.RunFrame([Key(key)]);
            Assert.Equal((key, text, caret), (key, field.text, field.__as3_caret));
        }
        // 移動は編集できない欄でも動き、消去は動かない（is_text_control_applicable）。
        field.type = TextFieldType.DYNAMIC;
        host.RunFrame([Key(37), Key(8)]);
        Assert.Equal(("ad", 1), (field.text, field.__as3_caret));
        // text の書込みはキャレットを変えず、使うときに文字の長さへ収める。
        field.type = TextFieldType.INPUT;
        host.RunFrame([Key(35)]);
        field.text = "";
        Assert.Equal(0, field.__as3_caret);
        host.RunFrame(Type("q"));
        Assert.Equal(("q", 1), (field.text, field.__as3_caret));
    }

    [Theory]
    [InlineData(37u, false, true)]   // Shift+← は範囲の選択
    [InlineData(36u, false, true)]
    [InlineData(37u, true, false)]   // Ctrl+← は語の移動
    [InlineData(8u, true, false)]    // Ctrl+Backspace は語の消去
    [InlineData(86u, true, false)]   // Ctrl+V は貼り付け
    [InlineData(65u, true, false)]   // Ctrl+A は全選択
    public void 範囲の選択と語の単位とクリップボードのキーは部分の印(uint keyCode, bool ctrl, bool shift)
    {
        var (host, _, field, _) = Start();
        host.RunFrame([.. Press(150, 60), .. Type("ab")]);
        Assert.Throws<AsNotImplementedException>(() => host.RunFrame([new KeyInput(true, keyCode, 0, CtrlKey: ctrl, ShiftKey: shift)]));
        Assert.Equal("ab", field.text);
    }

    // Tab（player.rs:1362-1371 → focus_tracker.rs:309-338・:505-534）: 編集できる欄を、枠の左上の 6y + x（twips）の順に回す。
    [Fact]
    public void Tabは編集できる欄を枠の左上の6y足すxの順に回しShiftで逆へ回す()
    {
        var (host, screen, first, log) = Start();             // (100, 50): 6 × 1000 + 2000 = 8000
        var below = CodeField(host.Environment, 100, 80);     // 6 × 1600 + 2000 = 11600
        var right = CodeField(host.Environment, 300, 40);     // 6 × 800 + 6000 = 10800
        var shown = CodeField(host.Environment, 10, 10);      // 編集できない欄は入らない
        shown.type = TextFieldType.DYNAMIC;
        screen.addChild(below);
        screen.addChild(right);
        screen.addChild(shown);
        var stage = host.Environment.Stage;
        var seen = new List<object?>();
        foreach (bool shift in new[] { false, false, false, false, true, true })
        {
            host.RunFrame([new KeyInput(true, 9, 0, ShiftKey: shift)]);
            seen.Add(stage.focus);
        }
        Assert.Equal(new object?[] { first, right, below, first, below, right }, seen);
        Assert.Contains("key 9 0 target=stage", log);   // KEY_DOWN は今のフォーカスへ配ってから回す
        Assert.Contains("key 9 0 target=field", log);
    }

    // ---- 合成（edit_text.rs:2713-2741 → :2854-2880 draw_device_text_box・:1053-1071 visible_selection）

    private static uint At(uint[] pixels, int x, int y) => pixels[y * 480 + x];

    private static (FlashEnvironment Environment, Sprite Screen, TextField Field) Scene()
    {
        var environment = new FlashEnvironment();
        environment.Stage.quality = StageQuality.LOW;
        var screen = new Sprite(environment) { x = 10, y = 5 };
        var field = CodeField(environment, 100, 50);
        screen.addChild(field);
        environment.Stage.addChild(screen);
        return (environment, screen, field);
    }

    [Fact]
    public void AS3が作った欄はbackgroundを枠に塗り文字とキャレットと字の幅を一覧で返す()
    {
        var (environment, _, field) = Scene();
        var composed = DisplayComposition.ComposeStageWithTexts(environment.Stage, 480, 360, 0x222222);
        // 枠は (110, 55)-(224, 76)。フォーカスの無い空の欄は文字が無い。
        Assert.Equal((0xFFEEEEEEu, 0xFFEEEEEEu, 0xFF222222u, 0xFF222222u, 0xFF222222u),
            (At(composed.Pixels, 110, 55), At(composed.Pixels, 223, 75), At(composed.Pixels, 224, 55), At(composed.Pixels, 110, 76), At(composed.Pixels, 109, 60)));
        Assert.Empty(composed.Texts);
        // フォーカスのある編集できる欄はキャレットを持つ（空の文字でも）。
        environment.Stage.focus = field;
        var empty = Assert.Single(DisplayComposition.ComposeStageWithTexts(environment.Stage, 480, 360, 0x222222).Texts);
        Assert.Equal((110d, 55d, 114d, 21d, "", "ＭＳ　ゴシック", 14d, true, 0xFF000000u, 0), (empty.X, empty.Y, empty.Width, empty.Height, empty.Text,
            empty.FontName, empty.Size, empty.Bold, empty.ColorArgb, empty.Caret));
        Assert.Empty(empty.Advances!);
        field.__as3_TextInput("milk");
        field.textColor = 0x888888;
        var typed = Assert.Single(DisplayComposition.ComposeStageWithTexts(environment.Stage, 480, 360, 0x222222).Texts);
        Assert.Equal(("milk", 4, 0xFF888888u), (typed.Text, typed.Caret, typed.ColorArgb));
        Assert.Equal(new[] { 8d, 8d, 8d, 8d }, typed.Advances);
        // displayAsPassword は `*`。フォーカスが無いか編集できない欄はキャレットが無い。
        field.displayAsPassword = true;
        Assert.Equal("****", Assert.Single(DisplayComposition.ComposeStageWithTexts(environment.Stage, 480, 360, 0x222222).Texts).Text);
        field.type = TextFieldType.DYNAMIC;
        Assert.Null(Assert.Single(DisplayComposition.ComposeStageWithTexts(environment.Stage, 480, 360, 0x222222).Texts).Caret);
        environment.Stage.focus = null;
        field.type = TextFieldType.INPUT;
        Assert.Null(Assert.Single(DisplayComposition.ComposeStageWithTexts(environment.Stage, 480, 360, 0x222222).Texts).Caret);
    }

    [Fact]
    public void AS3が作った欄の対象外の形は明示的に失敗する()
    {
        // 枠の内側（114 − 4 = 110 px）に収まらない文字（14 字 × 8 px = 112 px）は、Flash が横に送るので部分の印。
        var (wide, _, wideField) = Scene();
        wideField.maxChars = 0;
        wideField.__as3_TextInput("abcdefghijklm");   // 13 字 × 8 = 104 px は収まる
        DisplayComposition.ComposeStageWithTexts(wide.Stage, 480, 360, 0x222222);
        wideField.__as3_TextInput("n");
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStageWithTexts(wide.Stage, 480, 360, 0x222222));
        // border・書式を書いていない欄・拡大のある欄。
        var (bordered, _, borderedField) = Scene();
        borderedField.border = true;
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStage(bordered.Stage, 480, 360, 0x222222));
        var (plain, _, _) = Scene();
        var unformatted = new TextField(plain) { text = "a" };
        plain.Stage.addChild(unformatted);
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStageWithTexts(plain.Stage, 480, 360, 0x222222));
        var (scaled, screen, _) = Scene();
        screen.scaleX = 2;
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStageWithTexts(scaled.Stage, 480, 360, 0x222222));
    }

    // ホストは文字を画素の上に描くので、後の描画が文字の場所（欄の枠）に重なると部分の印。重ならない後の欄の背景は塗る（LoginWindow.as の
    // 2 つの欄の形）。
    [Fact]
    public void 文字に重なる後の描画は部分の印で重ならない後の欄の背景は塗る()
    {
        var (environment, screen, field) = Scene();
        field.text = "ID";
        var second = CodeField(environment, 100, 80);
        screen.addChild(second);
        var composed = DisplayComposition.ComposeStageWithTexts(environment.Stage, 480, 360, 0x222222);
        Assert.Equal(0xFFEEEEEEu, At(composed.Pixels, 110, 85));
        Assert.Equal("ID", Assert.Single(composed.Texts).Text);
        screen.addChild(Picture(environment));
        Assert.Throws<AsNotImplementedException>(() => DisplayComposition.ComposeStageWithTexts(environment.Stage, 480, 360, 0x222222));
    }

    // 字の幅（font_like.rs:91-158 の機器のフォント: round_to_pixel(advance × 大きさ) + round_to_pixel_ties_even(letterSpacing)。足して 0 以下なら
    // 足さない）。MS Gothic は半角 128・全角 256（unitsPerEm 256）。
    [Fact]
    public void 字の幅はMSゴシックのemの比をRuffleの機器のフォントの丸めで足しletterSpacingを足す()
    {
        Assert.Equal(new[] { 160, 300, 160, 300 }, new TextLayout("ＭＳ　ゴシック", 14, true, 1).AdvancesTwips("a文ｱ（"));
        Assert.Equal(new[] { 140, 260 }, new TextLayout("ＭＳ　ゴシック", 13, false, 0).AdvancesTwips("aあ"));   // 6.5 px は 7 px（0 から遠い方）
        Assert.Equal(new[] { 140 }, new TextLayout("ＭＳ　ゴシック", 14, false, 0.5).AdvancesTwips("a"));        // 字間 0.5 px は 0 px（偶数丸め）
        Assert.Equal(new[] { 140 }, new TextLayout("ＭＳ　ゴシック", 14, false, -10).AdvancesTwips("a"));        // 足して 0 以下は足さない
        Assert.Equal(new[] { 120 }, new TextLayout("ＭＳ ゴシック", 12, false, 0).AdvancesTwips("3"));          // タイムラインのフォント 6
        Assert.Throws<AsNotImplementedException>(() => new TextLayout("Arial", 14, false, 0).AdvancesTwips("a"));
        Assert.Throws<AsNotImplementedException>(() => new TextLayout("ＭＳ　ゴシック", 14, false, 0).AdvancesTwips("é"));
    }

    // 台本の実行は、compose なら GodotHost と同じく各フレームの後に合成し、合成の中の未実装も止まりにする（Host/Run は compose で回す）。
    [Fact]
    public void 台本の実行はcomposeなら各フレームの後に合成し合成の未実装で止まる()
    {
        var (quiet, _, quietField, _) = Start();
        quietField.border = true;
        Assert.Null(HeadlessRunner.Run(quiet, HeadlessScript.Parse("end 3")).Stop);
        var (host, _, field, _) = Start();
        field.border = true;
        var log = new List<string>();
        var stop = HeadlessRunner.Run(host, HeadlessScript.Parse("end 3"), log: log.Add, compose: true).Stop;
        Assert.Equal((2, "Runtime の未実装（AsNotImplementedException）"), (stop?.Frame, stop?.Kind));
        Assert.Contains("[止] F2 Runtime の未実装（AsNotImplementedException）: Runtime の未実装: border のある TextField の合成", log);
    }

    // ---- Date（date.rs:201-249 init・:280-297 set_time・:377-395 ほかの読み）

    [Fact]
    public void newDateは今の時刻の口の値でsetTimeのNaNの後の読みはNaNで有効な時刻の読みと有限のsetTimeは部分の印()
    {
        var environment = new FlashEnvironment { Clock = () => 1764633600123 };
        var date = new As3Transpiler.Runtime.Date(environment);
        Assert.Equal(1764633600123, date.__as3_time);
        Assert.Throws<AsNotImplementedException>(() => date.getMonth());
        Assert.Throws<AsNotImplementedException>(() => date.setTime(1000));
        Assert.True(double.IsNaN(date.setTime(double.NaN)));   // GiftLog.as:65（贈り物の 5 番目の欄は無い）
        Assert.True(new[] { date.getMonth(), date.getDate(), date.getHours(), date.getMinutes(), date.getFullYear(), date.__as3_time }.All(double.IsNaN));
        Assert.True(double.IsNaN(new As3Transpiler.Runtime.Date(environment).setTime(double.PositiveInfinity)));
        Assert.Throws<AsNotImplementedException>(() => new As3Transpiler.Runtime.Date(new FlashEnvironment()));
    }

    [Fact]
    public void Hostの今の時刻は起動の時刻にgetTimerを足す()
    {
        var (host, _, _, _) = Start(startTime: 1764633600000);
        host.RunFrame();
        host.RunFrame();   // 3 フレーム目の後: getTimer = int(3 × 1000 / 30) = 100
        Assert.Equal(1764633600100, new As3Transpiler.Runtime.Date(host.Environment).__as3_time);
        Assert.Null(new FlashHost(new FlashHostOptions()).Environment.Clock);
    }
}
