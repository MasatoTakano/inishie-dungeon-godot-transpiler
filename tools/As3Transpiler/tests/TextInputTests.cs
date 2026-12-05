using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 入力欄（plan「実機プレイで B10 まで」の Task 4・Task 6: ひみつのコードの窓 CodeWindow.as:92-119 ほか）の規則。期待値は、読んだ Ruffle f442d833 の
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
    private static (FlashHost Host, Sprite Screen, TextField Field, List<string> Log) Start(double startTime = 0, Action<string>? clipboardWritten = null)
    {
        var host = new FlashHost(new FlashHostOptions { Assets = new NoAssets(), StartTime = startTime, ClipboardWritten = clipboardWritten });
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
            for (int i = 0; i < 15; i++) host.RunFrame();   // 前の押下から 500 ms（ダブルクリックにしない）
            host.RunFrame(Press(x, 60));
            Assert.Equal((x, (caret, caret)), (x, field.__as3_selection));
        }
        // キャレットの所へ入る。
        host.RunFrame([.. Press(122, 60), .. Type("X")]);
        Assert.Equal(("miXlk", (3, 3)), (field.text, field.__as3_selection));
        // 選べない欄はキャレットを置かない（フォーカスは移る）。
        field.selectable = false;
        host.RunFrame(Press(300, 200));
        host.RunFrame(Press(102, 60));
        Assert.Equal((3, 3), field.__as3_selection);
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
        Assert.Equal(("ab9cdefghijk", (12, 12)), (field.text, field.__as3_selection));   // maxChars 12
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
            Assert.Equal((key, text, (caret, caret)), (key, field.text, field.__as3_selection));
        }
        // 移動は編集できない欄でも動き、消去は動かない（is_text_control_applicable）。
        field.type = TextFieldType.DYNAMIC;
        host.RunFrame([Key(37), Key(8)]);
        Assert.Equal(("ad", (1, 1)), (field.text, field.__as3_selection));
    }

    // text の書込みは選択を変えない（edit_text.rs:443-462 set_text）。文字の外の選択は Ruffle のとおり（Task 4 のレビューの (1)）: 入力は
    // replace_text（html/text_format.rs:1541-1585）が末尾へ足し、Backspace は消さずに選択を文字の長さへ収め（set_selection の clamp:
    // edit_text.rs:1493-1505）、← は前の境を収める。
    [Fact]
    public void textの書込みは選択を変えず文字の外の選択の入力は末尾へ足しBackspaceと左は文字の長さへ収める()
    {
        var (host, _, field, _) = Start();
        host.RunFrame([.. Press(150, 60), .. Type("abcd")]);
        field.text = "ab";
        Assert.Equal((4, 4), field.__as3_selection);
        host.RunFrame([new KeyInput(true, 8)]);
        Assert.Equal(("ab", (2, 2)), (field.text, field.__as3_selection));
        host.RunFrame([new KeyInput(true, 35)]);
        field.text = "a";
        host.RunFrame(Type("X"));
        Assert.Equal(("aX", (2, 2)), (field.text, field.__as3_selection));   // 選択 2 への足しは末尾へ。2 + 1 を 2 へ収める
        field.text = "";
        host.RunFrame([new KeyInput(true, 37)]);
        Assert.Equal((0, 0), field.__as3_selection);                         // 前の境 1 を 0 へ収める
        field.text = "ab";
        host.RunFrame(Type("Y"));
        Assert.Equal(("Yab", (1, 1)), (field.text, field.__as3_selection));
    }

    // 文字の外に残った選択の語の境と範囲の文字（Copy・Cut）。Ruffle は文字の外の位置をそのまま添字にして panic し（edit_text.rs:1950-1998
    // find_prev_word_boundary・find_next_word_boundary・:1764・:1780）、Flash Player は観測していない。ユーザーの決定（2026-12-05。plan B110
    // §6 の Task 6）で、文字の外の位置を文字の終わりとして求める。呼び手の set_selection（:1493-1505 の clamp）と replace_text は今のとおり。
    // 文字 before の後ろ（x 200）を押してキャレットを置き、keys で選び、text を after へ書いてから control を押す。クリップボードは前に "z"。
    private static (string Text, (int From, int To) Selection, string Clipboard) AfterShortText(string before, HostInput[] keys, string after, HostInput control)
    {
        var (host, _, field, _) = Start();
        field.text = before;
        host.RunFrame([new ClipboardInput("z"), .. Press(200, 60), .. keys]);
        field.text = after;
        host.RunFrame([control]);
        return (field.text, field.__as3_selection, host.Environment.Clipboard);
    }

    [Fact]
    public void 文字の外に残った選択の語の境は文字の終わりから求める()
    {
        Assert.Equal(("", (0, 0), "z"), AfterShortText("ab", [], "", Key(37, ctrl: true)));
        Assert.Equal(("", (0, 0), "z"), AfterShortText("ab", [], "", Key(37, ctrl: true, shift: true)));
        Assert.Equal(("", (0, 0), "z"), AfterShortText("ab", [], "", Key(8, ctrl: true)));
        Assert.Equal(("ab cd", (3, 3), "z"), AfterShortText("abcdefgh", [], "ab cd", Key(37, ctrl: true)));
        Assert.Equal(("ab ", (3, 3), "z"), AfterShortText("abcdefgh", [], "ab cd", Key(8, ctrl: true)));
        Assert.Equal(("ab ", (3, 3), "z"), AfterShortText("ab cd", [], "ab cd", Key(8, ctrl: true)));   // 文字の終わりからと同じ
        // 語の境を求めない形（変わらない）: Ctrl+→ は後ろの端へ畳んで収め、Ctrl+Delete は何もしない。
        Assert.Equal(("ab cd", (5, 5), "z"), AfterShortText("abcdefgh", [], "ab cd", Key(39, ctrl: true)));
        Assert.Equal(("ab cd", (8, 8), "z"), AfterShortText("abcdefgh", [], "ab cd", Key(46, ctrl: true)));
    }

    [Fact]
    public void 文字の外に残った範囲のCopyとCutは文字の中の部分だけ()
    {
        HostInput[] range = [Key(37, shift: true), Key(37, shift: true)];   // 6 から 4
        Assert.Equal(("abcde", (6, 4), "e"), AfterShortText("abcdef", range, "abcde", Key(67, ctrl: true)));
        Assert.Equal(("abcd", (4, 4), "e"), AfterShortText("abcdef", range, "abcde", Key(88, ctrl: true)));
        Assert.Equal(("ab", (6, 4), ""), AfterShortText("abcdef", range, "ab", Key(67, ctrl: true)));
    }

    // ---- 範囲の選択と語の単位とクリップボード（plan の Task 6。Ruffle f442d833 の edit_text.rs:1670-1833 text_control_input・:1920-2000
    // find_new_position と語の境・:2029-2095 text_input・html/text_format.rs:1541-1585 replace_text・desktop/src/util.rs:19-61・
    // backend/ui.rs:114-123・desktop/src/backends/ui.rs:239-245）

    private static HostInput Key(uint code, bool ctrl = false, bool shift = false) => new KeyInput(true, code, 0, CtrlKey: ctrl, ShiftKey: shift);

    // desktop/src/util.rs:19-61 winit_to_ruffle_text_control（論理のキー。Ctrl と A・C・V・X は字が小文字のときだけ: Shift で大文字になると
    // 当たらない）を Flash の keyCode で。押しのときだけ。
    [Theory]
    [InlineData(13u, false, false, TextControl.Enter)]
    [InlineData(13u, true, false, TextControl.Enter)]
    [InlineData(65u, true, false, TextControl.SelectAll)]
    [InlineData(65u, true, true, null)]
    [InlineData(65u, false, false, null)]
    [InlineData(67u, true, false, TextControl.Copy)]
    [InlineData(86u, true, false, TextControl.Paste)]
    [InlineData(86u, true, true, null)]
    [InlineData(88u, true, false, TextControl.Cut)]
    [InlineData(8u, false, false, TextControl.Backspace)]
    [InlineData(8u, true, true, TextControl.BackspaceWord)]
    [InlineData(46u, false, true, TextControl.Delete)]
    [InlineData(46u, true, false, TextControl.DeleteWord)]
    [InlineData(37u, false, false, TextControl.MoveLeft)]
    [InlineData(37u, false, true, TextControl.SelectLeft)]
    [InlineData(37u, true, false, TextControl.MoveLeftWord)]
    [InlineData(37u, true, true, TextControl.SelectLeftWord)]
    [InlineData(39u, false, false, TextControl.MoveRight)]
    [InlineData(39u, false, true, TextControl.SelectRight)]
    [InlineData(39u, true, false, TextControl.MoveRightWord)]
    [InlineData(39u, true, true, TextControl.SelectRightWord)]
    [InlineData(36u, false, false, TextControl.MoveLeftLine)]
    [InlineData(36u, false, true, TextControl.SelectLeftLine)]
    [InlineData(36u, true, false, TextControl.MoveLeftDocument)]
    [InlineData(36u, true, true, TextControl.SelectLeftDocument)]
    [InlineData(35u, false, false, TextControl.MoveRightLine)]
    [InlineData(35u, false, true, TextControl.SelectRightLine)]
    [InlineData(35u, true, false, TextControl.MoveRightDocument)]
    [InlineData(35u, true, true, TextControl.SelectRightDocument)]
    [InlineData(9u, false, false, null)]
    [InlineData(77u, true, false, null)]
    public void キーから入力欄の操作はRuffleのデスクトップの表で決める(uint keyCode, bool ctrl, bool shift, TextControl? expected)
    {
        Assert.Equal(expected, FlashHost.TextControlOf(new KeyInput(true, keyCode, 0, CtrlKey: ctrl, ShiftKey: shift)));
        Assert.Null(FlashHost.TextControlOf(new KeyInput(false, keyCode, 0, CtrlKey: ctrl, ShiftKey: shift)));
    }

    // 範囲の選択（:1741-1760）は後ろの端（to）を動かし前の端（from）を残す。範囲での移動（:1719-1740）は、← が前の端へ、→ が後ろの端へ畳む。
    // 行と文書の頭・終わりは 1 行なので 0 と文字の長さ。選べない欄は範囲を作らない（:1683-1691）。
    [Fact]
    public void Shiftと移動のキーは範囲の後ろの端を動かし範囲での移動は端へ畳む()
    {
        var (host, _, field, _) = Start();
        host.RunFrame([.. Press(150, 60), .. Type("abcd")]);
        var steps = new (HostInput Key, int From, int To)[]
        {
            (Key(37, shift: true), 4, 3), (Key(37, shift: true), 4, 2), (Key(36, shift: true), 4, 0), (Key(37, shift: true), 4, 0),
            (Key(39, shift: true), 4, 1), (Key(37), 1, 1), (Key(35, shift: true), 1, 4), (Key(39, shift: true), 1, 4), (Key(39), 4, 4),
            (Key(36, ctrl: true, shift: true), 4, 0), (Key(35, ctrl: true), 4, 4), (Key(36, ctrl: true), 0, 0), (Key(65, ctrl: true), 0, 4),
        };
        foreach (var (key, from, to) in steps)
        {
            host.RunFrame([key]);
            Assert.Equal((key, (from, to)), (key, field.__as3_selection));
        }
        field.selectable = false;
        host.RunFrame([Key(35), Key(37), Key(37, shift: true), Key(65, ctrl: true)]);
        Assert.Equal((3, 3), field.__as3_selection);
    }

    // 範囲への字（text_input）は範囲を置き換え、入る数は範囲の長さを足す（:1655-1668 available_chars）。改行だけの入力（Enter）は何もしない。
    // restrict で通らない字は、範囲を空の文字で置き換える。範囲の Backspace・Delete（語の単位も）は範囲を消す（:1791-1800）。
    [Fact]
    public void 範囲への字とBackspaceとDeleteは範囲を置き換えて消し通らない字も範囲を消す()
    {
        var (host, _, field, _) = Start();
        host.RunFrame([.. Press(150, 60), .. Type("abcdef")]);
        void Step(HostInput[] inputs, string text, int from, int to)
        {
            host.RunFrame(inputs);
            Assert.Equal((text, (from, to)), (field.text, field.__as3_selection));
        }
        Step([Key(37, shift: true), Key(37, shift: true), .. Type("X")], "abcdX", 5, 5);
        Step([Key(36), Key(39, shift: true), Key(39, shift: true), Key(8)], "cdX", 0, 0);
        Step([Key(39, shift: true), Key(46)], "dX", 0, 0);
        Step([Key(39, shift: true), Key(8, ctrl: true)], "X", 0, 0);
        Step([Key(35, shift: true), new KeyInput(true, 13, 13)], "X", 0, 1);
        Step(Type("-"), "", 0, 0);
        Step(Type("abcdefghijkl"), "abcdefghijkl", 12, 12);
        Step(Type("m"), "abcdefghijkl", 12, 12);                                         // maxChars 12
        Step([Key(37, shift: true), Key(37, shift: true), .. Type("mno")], "abcdefghijmn", 12, 12);
    }

    // 語の境（:1950-2000）: 前は文字の頭から位置までの文字を、後ろは位置から終わりまでの文字を UAX #29 の語に分けて、前は空白でない最後の語の
    // 頭、後ろは空白の語を飛ばした最初の語の次の語の頭（無ければ文字の終わり）。ASCII の Word_Break の値（"cd.ef" は 1 語〔WB6・WB7〕、
    // "1,2" は 1 語〔WB11・WB12〕、括弧は 1 字ずつ）。頭までの文字だけを分けるので、"ab cd." の "." は "cd" と別の語。
    [Fact]
    public void Ctrlと移動と消去のキーはASCIIの語の境で動き消しASCIIでない字の語の境は部分の印()
    {
        var (host, _, field, _) = Start();
        host.Environment.Stage.focus = field;
        field.text = "ab cd.ef 1,2 (x)";
        var positions = new List<int>();
        for (int i = 0; i < 7; i++)
        {
            host.RunFrame([Key(39, ctrl: true)]);
            positions.Add(field.__as3_selection.To);
        }
        Assert.Equal(new[] { 2, 8, 12, 14, 15, 16, 16 }, positions);
        positions.Clear();
        for (int i = 0; i < 7; i++)
        {
            host.RunFrame([Key(37, ctrl: true)]);
            positions.Add(field.__as3_selection.To);
        }
        Assert.Equal(new[] { 15, 14, 13, 9, 3, 0, 0 }, positions);
        host.RunFrame([Key(39, ctrl: true), Key(39), Key(39), Key(39), Key(39), Key(37, ctrl: true)]);   // 6 から
        Assert.Equal((5, 5), field.__as3_selection);
        host.RunFrame([Key(39, ctrl: true, shift: true)]);
        Assert.Equal((5, 6), field.__as3_selection);
        host.RunFrame([Key(36), Key(36), Key(39, ctrl: true), Key(39, ctrl: true), Key(8, ctrl: true)]); // 範囲の Home は前の端へ。8 から前の語
        Assert.Equal(("ab  1,2 (x)", (3, 3)), (field.text, field.__as3_selection));
        host.RunFrame([Key(46, ctrl: true)]);
        Assert.Equal(("ab  (x)", (3, 3)), (field.text, field.__as3_selection));
        field.text = "かな";
        host.RunFrame([Key(35)]);
        Assert.Throws<AsNotImplementedException>(() => host.RunFrame([Key(37, ctrl: true)]));
    }

    // Ctrl+A・C・X・V（:1761-1789）。クリップボードは Host の値（FlashEnvironment.Clipboard。GodotHost が貼り付け先のある Ctrl+V のときに OS から読んで
    // ClipboardInput で入れる）。Copy・Cut は範囲があり displayAsPassword でない欄だけで、Host へ知らせる（GodotHost が OS へ写す）。
    // Paste は空でないときだけ（ui.rs:117-120 clipboard_available）で、字の入力と同じ（改行を除き restrict で直し入る数で切る。通る字が無ければ
    // 範囲を消す）。編集できない欄は Cut・Paste をしない（events.rs:489-500 is_edit_input）。
    [Fact]
    public void CtrlのACXVはHostのクリップボードを使いCopyとCutはホストへ知らせる()
    {
        var written = new List<string>();
        var (host, _, field, _) = Start(clipboardWritten: written.Add);
        void Step(HostInput[] inputs, string text, int from, int to, string clipboard)
        {
            host.RunFrame(inputs);
            Assert.Equal((text, (from, to), clipboard), (field.text, field.__as3_selection, host.Environment.Clipboard));
        }
        Step([.. Press(150, 60), .. Type("abc"), Key(65, ctrl: true), Key(67, ctrl: true)], "abc", 0, 3, "abc");
        Step([.. Type("d"), Key(86, ctrl: true)], "dabc", 4, 4, "abc");
        Step([Key(67, ctrl: true), Key(88, ctrl: true)], "dabc", 4, 4, "abc");                       // 範囲が無い
        Step([Key(37, shift: true), Key(37, shift: true), Key(88, ctrl: true)], "da", 2, 2, "bc");
        Assert.Equal(new[] { "abc", "bc" }, written);
        Step([new ClipboardInput("x-Y\r\nz 1234567890"), Key(86, ctrl: true)], "daxYz1234567", 12, 12, "x-Y\r\nz 1234567890");
        Step([Key(36, shift: true), new ClipboardInput(""), Key(86, ctrl: true)], "daxYz1234567", 12, 0, "");
        Step([new ClipboardInput("---"), Key(86, ctrl: true)], "", 0, 0, "---");
        Step([new ClipboardInput("q"), Key(86, ctrl: true, shift: true)], "", 0, 0, "q");               // Ctrl+Shift+V は貼り付けない
        Step([Key(86, ctrl: true)], "q", 1, 1, "q");
        field.displayAsPassword = true;
        Step([new ClipboardInput("zz"), Key(65, ctrl: true), Key(67, ctrl: true), Key(88, ctrl: true)], "q", 0, 1, "zz");
        Step([Key(86, ctrl: true)], "zz", 2, 2, "zz");
        field.displayAsPassword = false;
        field.type = TextFieldType.DYNAMIC;
        Step([Key(65, ctrl: true), Key(67, ctrl: true), Key(88, ctrl: true), new ClipboardInput("w"), Key(86, ctrl: true)], "zz", 0, 2, "w");
        Assert.Equal(new[] { "abc", "bc", "zz" }, written);
    }

    // 押下（edit_text.rs:3043-3048 → :2514-2529 handle_click）はクリックの数で選び方を決め（0 は字・1 は語・2 以上は行: :3242-3274）、押したまま
    // の移動（:3061-3068 → :2531-2552 handle_drag）は、押した所と今の所の選び方の範囲をまたぐ（:3312-3325 span_across）。今の所は、
    // MouseMove の clip event を配るときの位置（Ruffle は位置の更新の前に配る: player.rs:1316-1319・:1402-1410）で、1 つ前の移動の位置。
    // クリックの数（input.rs:283-301 update_last_click）は、前の押下から 500 ms 未満（Host の時計 getTimer）で位置の差の 2 乗が 4 未満
    // （ステージの px）なら前の数 + 1。y は見ない（1 行の欄は、行の外の y も最後の行: html/layout.rs:881-904）。
    [Fact]
    public void 押したままの移動は前の位置で範囲を広げダブルクリックは語を3回目は行を選ぶ()
    {
        var (host, _, field, _) = Start();
        field.text = "ab cd.ef";   // 字の幅 8 px。置き場の左は 102
        static HostInput Move(int x, int y = 60) => new PointerMoveInput(x, y);
        HostInput down = new PointerButtonInput(true), up = new PointerButtonInput(false);
        void Step(HostInput[] inputs, int from, int to)
        {
            host.RunFrame(inputs);
            Assert.Equal((from, to), field.__as3_selection);
        }
        Step([Move(111), down, Move(135), Move(151, 70)], 1, 4);          // 1 を押し、4・6 へ
        Step([Move(104, 90), up, Move(151)], 1, 6);                       // 欄の外でも動かし、離した後は動かさない
        Step([Move(143), down, Move(119), Move(119, 61), up], 5, 2);      // 左へ
        Step([Move(135), down, up], 4, 4);
        Step([down, Move(111), Move(111, 61), up], 8, 0);                 // 2 回目は語（"c" と "d.ef"）。左の語 "ab" へまたぐ
        Step([Move(135), down, up], 0, 8);                                // 前の押下と同じ所の 3 回目は行
        Step([down, up], 0, 8);
        // 500 ms（15 フレーム）で数え直す。位置の差の 2 乗 4 で数え直す。
        Step([Move(119), down, up], 2, 2);
        for (int i = 0; i < 13; i++) host.RunFrame();
        Step([down, up], 0, 2);                                           // 14 フレーム後（466 ms）は 2 回目
        for (int i = 0; i < 14; i++) host.RunFrame();
        Step([down, up], 2, 2);                                           // 15 フレーム後（500 ms）
        Step([Move(120, 61), down, up], 0, 2);
        Step([Move(122, 61), down, up], 2, 2);
        // 選べない欄は押下でも移動でも選ばない。
        field.selectable = false;
        Step([Move(151), down, Move(104), Move(104, 61), up], 2, 2);
    }

    // 合成（edit_text.rs:1053-1071 visible_selection・:1127-1193 の範囲の背景・:1226-1310 のキャレット）: 範囲はフォーカスのある欄だけ
    // （編集できない欄も）で、文字の中へ収める（:1143-1157）。キャレットは範囲が無く、編集できる欄で、文字の長さ以下のときだけ。
    [Fact]
    public void フォーカスのある欄の範囲は文字の中へ収めて一覧に入れキャレットは範囲が無く文字の中のときだけ()
    {
        var (environment, _, field) = Scene();
        environment.Stage.focus = field;
        field.__as3_TextInput("milk");
        field.__as3_TextControl(TextControl.SelectLeft);
        field.__as3_TextControl(TextControl.SelectLeft);
        ComposedText Text() => Assert.Single(DisplayComposition.ComposeStageWithTexts(environment.Stage, 480, 360, 0x222222).Texts);
        Assert.Equal((((int, int)?)(2, 4), (int?)null), (Text().Selection, Text().Caret));
        field.type = TextFieldType.DYNAMIC;
        Assert.Equal((2, 4), Text().Selection);
        environment.Stage.focus = null;
        Assert.Null(Text().Selection);
        environment.Stage.focus = field;
        field.type = TextFieldType.INPUT;
        field.text = "mil";
        Assert.Equal((2, 3), Text().Selection);
        field.text = "mi";
        Assert.Equal((((int, int)?)null, (int?)null, "mi"), (Text().Selection, Text().Caret, Text().Text));
        field.__as3_TextControl(TextControl.MoveRight);
        Assert.Equal((((int, int)?)null, (int?)2), (Text().Selection, Text().Caret));
        field.text = "m";
        Assert.Null(Text().Caret);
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

    // ---- Date（date.rs:201-249 init・get_time・:280-297 set_time・:377-395 ほかの読み）

    [Fact]
    public void newDateは今の時刻の口の値で地方時の読みは時間帯の口の時差でsetTimeは整数のミリ秒にしNaNの後の読みはNaN()
    {
        // 2027-01-02 18:07:00.123 UTC。地方時の読み（getFullYear・getMonth〔0 から〕・getDate・getHours・getMinutes）は時間帯の口の時差で決まる:
        // +9:00 は 2027-01-03 03:07、−5:00 は 2027-01-02 13:07。
        double now = new DateTimeOffset(2027, 1, 2, 18, 7, 0, 123, TimeSpan.Zero).ToUnixTimeMilliseconds();
        static TimeZoneInfo Zone(double hours) => TimeZoneInfo.CreateCustomTimeZone("zone", TimeSpan.FromHours(hours), "zone", "zone");
        static double[] Local(As3Transpiler.Runtime.Date value) =>
            new[] { value.getFullYear(), value.getMonth(), value.getDate(), value.getHours(), value.getMinutes() };
        var environment = new FlashEnvironment { Clock = () => now, TimeZone = Zone(9) };
        var date = new As3Transpiler.Runtime.Date(environment);
        Assert.Equal(now, date.__as3_time);
        Assert.Equal(new[] { 2027d, 0d, 3d, 3d, 7d }, Local(date));
        Assert.Equal(new[] { 2027d, 0d, 2d, 13d, 7d }, Local(new As3Transpiler.Runtime.Date(new FlashEnvironment { Clock = () => now, TimeZone = Zone(-5) })));
        // 時間帯の口が無い環境の有効な時刻の読みと、年 1〜9999 の外の時刻の読みは未実装で止まる。
        Assert.Throws<AsNotImplementedException>(() => new As3Transpiler.Runtime.Date(new FlashEnvironment { Clock = () => now }).getMonth());
        Assert.Throws<AsNotImplementedException>(() => new As3Transpiler.Runtime.Date(new FlashEnvironment { Clock = () => 8.64e15, TimeZone = Zone(9) }).getMonth());
        // getTime は時刻の値（ミリ秒）。setTime は有限の値を 0 の方へ切った整数のミリ秒にして返す（GiftLog.as:65 の受け取った時刻 × 1000。
        // date.rs の set_time は new_time as i64）。年 1〜9999 の外の有限の値は部分の印。
        Assert.Equal(now, date.getTime());
        Assert.Equal(1798913250000d, date.setTime(1798913250000.9));
        Assert.Equal((1798913250000d, 1798913250000d), (date.getTime(), date.__as3_time));
        Assert.Equal(new[] { 2027d, 0d, 3d, 3d, 7d }, Local(date));
        Assert.Equal(-1000d, date.setTime(-1000.9));
        Assert.Throws<AsNotImplementedException>(() => date.setTime(8.64e15));
        Assert.True(double.IsNaN(date.setTime(double.NaN)));
        Assert.True(new[] { date.getMonth(), date.getDate(), date.getHours(), date.getMinutes(), date.getFullYear(), date.getTime(), date.__as3_time }.All(double.IsNaN));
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
        // 時間帯の口（Date の地方時の読み）は、既定でその機械の時間帯。
        Assert.Same(TimeZoneInfo.Local, host.Environment.TimeZone);
    }
}
