namespace As3Transpiler.Runtime;

// flash.text（テキスト）。
// 原作が使う型とメンバーを宣言する（集計 §3）。ホストへの反映・ホストからの値が要るメンバーは [As3Stub]（呼ぶと
// AsNotImplementedException）。「値を持つだけ」のメンバーは実装してある: AS3 が書いた値をそのまま持ち、ホストが読む（原作が
// 読み返さないものは、Flash Player の読取りの値の正規化を確かめていない。各メンバーのコメント）。

// flash.text.TextField。描画はホスト（合成の文字の一覧: Display.cs）。原作の使い方は、ひみつのコード・ログイン・新規登録・パスワードの変更の
// 窓の入力欄（CodeWindow.as:92-119・LoginWindow.as:132-180・RegistWindow.as:45-124・PasswordWindow.as:54-116）で、書式とプロパティを書いて
// addChild し、text と width を読み、stage.focus を読む（集計 §3）。x・y は DisplayObject のもの（twips の格納）。width・height は枠（下の
// __as3_bounds）。
// 入力欄の編集と選択の規則は Ruffle f442d833 core/src/display_object/edit_text.rs（text_input :2029-2095・text_control_input :1670-1833・
// find_new_position と語の境 :1920-1998・押下と押したままの移動 :2514-2552・:3043-3068・screen_position_to_index :1599-1652・
// TextSelection :3276-3393・EditTextRestrict :3395-3597）と core/src/html/text_format.rs:1541-1585（replace_text）。原作は選択を読み書き
// しない（setSelection・selectionBeginIndex ほかを使わない）ので、作るのは利用者の操作の側だけ（plan「実機プレイで B10 まで」の Task 6）。
// 書式は 1 つ（文字の全部が同じ書式）: 原作は文字の無いときに defaultTextFormat を書き、text の書込みは既定の書式の文字にし
// （text_format.rs:699-707 from_text）、textColor は全部の文字と既定の書式の色を変える（text_field.rs:593-617）。
[As3Package("flash.text")]
public class TextField : InteractiveObject
{
    private string _text = "";
    private string _type = TextFieldType.DYNAMIC;

    // 選択（from は選び始めの端、to はキャレットの端。文字の位置。AS3 の TextField は必ず選択を持ち、作ったときは文字の終わり:
    // edit_text.rs:309-313）。text の書込みでは変えず（set_text は選択に触れない: :443-462）、選択を置くときだけ文字の長さへ収める
    // （SetSelection）。文字の外に残った選択への置き換えは Ruffle のとおり（ReplaceText。plan「実機プレイで B10 まで」§6 の Task 6 で Task 4 の
    // レビューの (1) を閉じた）。語の境と範囲の文字は、Ruffle は panic し Flash Player は観測していないので、ユーザーの決定（2026-12-05。
    // plan B110 §6 の Task 6）で文字の外の位置を文字の終わりとして求める（InText）。
    private int _selectionFrom, _selectionTo;

    // 最後の押下（edit_text.rs:2514-2529 の last_click: 押した位置とクリックの数）。押したままの移動が読む。
    private (int Position, int ClickIndex)? _lastClick;

    public TextField(FlashEnvironment environment) : base(environment) { }

    // 枠（twips。DefineEditText の RECT と同じ形）。AS3 が作った物は (0, 0)-(100, 100)（Ruffle f442d833 core/src/avm2/globals/flash/text/
    // text_field.rs:24 → core/src/display_object/edit_text.rs:363-394）、タイムラインの物は DefineEditText の枠（Timeline.cs）。合成の文字の
    // 一覧の枠（ComposedText）もこの値。
    public TwipsRect __as3_bounds { get; internal set; } = new(0, 2000, 0, 2000);

    // edit_text.rs:2648-2662・:2664-2678: 読みは行列で写した枠の幅（render/src/matrix.rs:202-212・:226-245。線形部が単位の行列は、辺を
    // f32 へ丸めて偶数丸めの int へ戻し、移動を wrapping で足す。拡大・回転・z のある物は原作が通らないので部分の印）。書きは行列によらず、
    // 右・下の辺を左・上の辺 + Twips::from_pixels(値)（swf/src/types/twips.rs:102-104 の零方向の切捨て）にする。autoSize は原作が書かない
    // ので持たない（apply_autosize_bounds は何もしない）。文字の配置（relayout）はホストが枠から行う。
    private protected override double ScriptSize(bool horizontal)
    {
        if (__as3_is3D || __as3_linear != (1f, 0f, 0f, 1f))
            throw new AsNotImplementedException("拡大・回転のある TextField・z を書いた TextField の寸法");
        var (min, max, offset) = horizontal
            ? (__as3_bounds.XMin, __as3_bounds.XMax, LocalMatrix.Tx)
            : (__as3_bounds.YMin, __as3_bounds.YMax, LocalMatrix.Ty);
        int from = unchecked(RenderMatrix.RoundToI32(min) + offset), to = unchecked(RenderMatrix.RoundToI32(max) + offset);
        return Twips.ToPixels(unchecked(Math.Max(from, to) - Math.Min(from, to)));
    }

    private protected override void SetScriptSize(double value, bool horizontal)
    {
        // 負・NaN は Ruffle が捨てる（DisplayObject.width のコメント）が、原作は書かないので部分の印。範囲外・無限大は Twips.FromPixels の印。
        if (!(value >= 0)) throw new AsNotImplementedException($"TextField の寸法への負・NaN の書込み: {value}");
        int size = Twips.FromPixels(value);
        var bounds = __as3_bounds;
        __as3_bounds = horizontal ? bounds with { XMax = unchecked(bounds.XMin + size) } : bounds with { YMax = unchecked(bounds.YMin + size) };
    }

    // 次のプロパティは値を持つだけ（合成と入力欄の編集が読む）。既定値は ActionScript 3.0 Reference の TextField（background=false・
    // backgroundColor=0xFFFFFF・border=false・displayAsPassword=false・maxChars=0・restrict=null・selectable=true・textColor=0x000000）。
    // textColor は文字の全部の色（上の注）。restrict は編集で読む（__as3_Restrict）。
    public bool background { get; set; }
    public uint backgroundColor { get; set; } = 0xFFFFFF;
    public bool border { get; set; }
    public bool displayAsPassword { get; set; }
    public int maxChars { get; set; }
    public string? restrict { get; set; }
    public bool selectable { get; set; } = true;
    public uint textColor { get; set; }

    // 書いた書式の値を写して持つ（Flash Player は TextFormat を写す。後でその TextFormat を変えても欄は変わらない）。null の値は前の値のまま
    // （TextFormat::mix_with: text_format.rs:1218-1225）。文字のある欄への書込みは、既にある文字の書式を変えない（同 :1221-1224 は空の文字の
    // ときだけ書式の区切りを作り直す）ので書式が 2 つになる。原作は文字の無いときにしか書かないので部分の印。読取りは写しを返す規則が要り、
    // 原作は読まないので未実装。
    public TextFormat defaultTextFormat
    {
        [As3Stub("TextField.defaultTextFormat の読取り: 写しを返す規則が未実装（原作は読まない）")]
        get => throw new AsNotImplementedException("TextField.defaultTextFormat の読取り");
        [As3PartialStub("文字のある TextField への defaultTextFormat の書込み（既にある文字の書式は変わらない）")]
        set
        {
            if (value is null) throw new AsTypeError("Error #2007: Parameter format must be non-null.", 2007);
            if (_text.Length > 0) throw new AsNotImplementedException("文字のある TextField への defaultTextFormat の書込み（書式が 2 つになる）");
            __as3_format = __as3_format.Mix(TextFieldFormat.From(value));
        }
    }

    // AS3 が書いた既定の書式（書いていない値は null。合成が読む）。
    public TextFieldFormat __as3_format { get; private set; } = TextFieldFormat.Unset;

    // 中身の文字列。null の書込みは TypeError #2007（ActionScript 3.0 Reference の text）。
    // 読取りの行の区切りは `\r`（同 Reference: 「Lines are separated by the carriage return character ('\r', ASCII 13)」）。`\r` を
    // 含む文字列は書いたとおりに持つ。`\n` を書いたときに読める文字（`\r` へ直るか）は確かめていない: Reference は書込みの変換を
    // 書いていず、Ruffle f442d833 は書いた文字列をそのまま持つ（core/src/display_object/edit_text.rs:443-462 set_text →
    // core/src/html/text_format.rs:699-707 from_text。読取りは avm2/globals/flash/text/text_field.rs:536-551）。確かめる手段は、
    // Flash Player で `t.text = "a\nb"; t.text.charCodeAt(1)` を観測すること。原作が書くのは改行のない定数で、入力欄は 1 行。
    public string text
    {
        get => _text;
        [As3PartialStub("`\\n` を含む文字列の書込み（読取りの改行の正規化が未確定）")]
        set
        {
            if (value is null) throw new AsTypeError("Error #2007: Parameter text must be non-null.", 2007);
            if (value.Contains('\n')) throw new AsNotImplementedException("TextField.text への \\n を含む文字列の書込み");
            _text = value;
        }
    }

    // "dynamic" か "input"。ほかの値は ArgumentError #2008（ActionScript 3.0 Reference の type）。
    public string type
    {
        get => _type;
        set => _type = value is TextFieldType.DYNAMIC or TextFieldType.INPUT
            ? value
            : throw new AsArgumentError("Error #2008: Parameter type must be one of the accepted values.", 2008);
    }

    // ---- 入力欄の編集と選択（Host が、フォーカスのある欄へキーの入力を回し、押下と押したままの移動を回す: Ruffle player.rs:1347-1360・
    // Focus.cs）

    // ホスト用: 選択（from は選び始めの端、to はキャレットの端。文字の長さへ収めていない値）。
    public (int From, int To) __as3_selection => (_selectionFrom, _selectionTo);

    private int SelectionStart => Math.Min(_selectionFrom, _selectionTo);
    private int SelectionEnd => Math.Max(_selectionFrom, _selectionTo);

    // 表示する文字（displayAsPassword なら文字の数の `*`: text_format.rs:1227-1229 hide_text・edit_text.rs:877-883）。
    public string __as3_displayedText => displayAsPassword ? new string('*', _text.Length) : _text;

    // 文字の入力（edit_text.rs:2029-2095 text_input）: 編集できない（type が input でない）か入る数が 0 なら何もしない。1 行なので改行を除き
    // （:2034-2038。原作は multiline を書かない）、制御の文字を除き（:2043-2046）、空なら何もしない。restrict で通す字へ直し（:2058
    // filter_allowed。通る字が無ければ、選択の範囲を空の文字で置き換える）、入る数で切り（:2079-2081）、選択の範囲を置き換えてキャレットを
    // 入れた字の後ろへ（:2083-2085）。TextEvent（textInput）と Event.CHANGE は配らない（原作はリスナーを足さない）。
    public void __as3_TextInput(string input)
    {
        if (_type != TextFieldType.INPUT || AvailableChars() == 0) return;
        string typed = new(input.Where(c => c is not ('\n' or '\r') && !char.IsControl(c)).ToArray());
        if (typed.Length == 0) return;
        string allowed = __as3_Restrict(restrict, typed);
        int available = AvailableChars();
        if (allowed.Length > available) allowed = allowed[..available];
        int start = SelectionStart;
        ReplaceText(start, SelectionEnd, allowed);
        Select(start + allowed.Length);
    }

    // 編集のキー（edit_text.rs:1701-1833 text_control_input）。当てはまらない操作は何もしない（:1670-1699 is_text_control_applicable）。
    // 移動は、範囲なら ← 側が前の端・→ 側が後ろの端へ畳み、キャレットなら新しい位置へ（→ 側は文字の終わりでは動かない）。範囲の選択は
    // キャレットの端（to）を新しい位置へ動かす（← 側は 0、→ 側は文字の終わりでは動かない）。Copy・Cut は範囲の文字をクリップボード（環境の
    // Clipboard。Host の値）へ書いて Host へ知らせ（ClipboardWritten。GodotHost が OS へ写す）、Cut は範囲を消してキャレットを前の端へ
    // （選べない欄は文字の終わりへ）。Paste はクリップボードの文字の入力。範囲の Backspace・Delete（語の単位も）は範囲を消す。キャレットの
    // Backspace は前の境から、Delete は次の境まで消す（Delete はキャレットを動かさない）。Enter は改行の入力で、1 行の欄では何も入らない。
    public void __as3_TextControl(TextControl control)
    {
        if (!IsTextControlApplicable(control)) return;
        int from = _selectionFrom, to = _selectionTo, start = SelectionStart, end = SelectionEnd;
        bool caret = from == to;
        switch (control)
        {
            case TextControl.Enter:
                __as3_TextInput("\r");
                break;
            case TextControl.MoveLeft or TextControl.MoveLeftWord or TextControl.MoveLeftLine or TextControl.MoveLeftDocument:
                Select(caret ? NewPosition(control, to) : start);
                break;
            case TextControl.MoveRight or TextControl.MoveRightWord or TextControl.MoveRightLine or TextControl.MoveRightDocument:
                Select(caret && to < _text.Length ? NewPosition(control, to) : end);
                break;
            case TextControl.SelectLeft or TextControl.SelectLeftWord or TextControl.SelectLeftLine or TextControl.SelectLeftDocument:
                if (to > 0) SetSelection(from, NewPosition(control, to));
                break;
            case TextControl.SelectRight or TextControl.SelectRightWord or TextControl.SelectRightLine or TextControl.SelectRightDocument:
                if (to < _text.Length) SetSelection(from, NewPosition(control, to));
                break;
            case TextControl.SelectAll:
                SetSelection(0, _text.Length);
                break;
            case TextControl.Copy:
                WriteClipboard(Slice(start, end));
                break;
            case TextControl.Paste:
                __as3_TextInput(__as3_environment.Clipboard);
                break;
            case TextControl.Cut:
                WriteClipboard(Slice(start, end));
                ReplaceText(start, end, "");
                Select(selectable ? start : _text.Length);
                break;
            case TextControl.Backspace or TextControl.BackspaceWord or TextControl.Delete or TextControl.DeleteWord when !caret:
                ReplaceText(start, end, "");
                Select(start);
                break;
            case TextControl.Backspace or TextControl.BackspaceWord:
                if (start > 0)
                {
                    int previous = NewPosition(control, start);
                    ReplaceText(previous, start, "");
                    Select(previous);
                }
                break;
            case TextControl.Delete or TextControl.DeleteWord:
                if (end < _text.Length) ReplaceText(start, NewPosition(control, start), "");
                break;
        }
    }

    // :1670-1699: 編集の操作（Paste・Cut・Enter・Backspace・Delete と語の単位: events.rs:489-500 is_edit_input）は編集できる欄だけ、範囲の
    // 選択と全選択は選べる欄だけ、Copy・Cut は範囲があり displayAsPassword でない欄だけ、Paste はクリップボードが空でないときだけ
    // （backend/ui.rs:117-120 clipboard_available）。
    private bool IsTextControlApplicable(TextControl control)
    {
        if (_type != TextFieldType.INPUT && control is TextControl.Paste or TextControl.Cut or TextControl.Enter or TextControl.Backspace
                or TextControl.BackspaceWord or TextControl.Delete or TextControl.DeleteWord)
            return false;
        return control switch
        {
            TextControl.SelectLeft or TextControl.SelectLeftWord or TextControl.SelectLeftLine or TextControl.SelectLeftDocument or TextControl.SelectRight
                or TextControl.SelectRightWord or TextControl.SelectRightLine or TextControl.SelectRightDocument or TextControl.SelectAll => selectable,
            TextControl.Copy or TextControl.Cut => !displayAsPassword && _selectionFrom != _selectionTo,
            TextControl.Paste => __as3_environment.Clipboard.Length > 0,
            _ => true,
        };
    }

    private void WriteClipboard(string text)
    {
        __as3_environment.Clipboard = text;
        __as3_environment.ClipboardWritten?.Invoke(text);
    }

    // 操作の新しい位置（edit_text.rs:1920-1948 find_new_position）: 字の単位は前後の字の境、語の単位は前後の語の境（空白で止まらない）、行と
    // 文書は 0 と文字の長さ（行の境 :1996-2025 は `\n` で切り、text は `\n` を持たない〔text の書込みの部分の印〕ので 1 行）。
    private int NewPosition(TextControl control, int position) => control switch
    {
        TextControl.SelectRight or TextControl.MoveRight or TextControl.Delete => NextCharBoundary(position),
        TextControl.SelectLeft or TextControl.MoveLeft or TextControl.Backspace => PreviousCharBoundary(position),
        TextControl.SelectRightWord or TextControl.MoveRightWord or TextControl.DeleteWord => NextWordBoundary(position, stopOnSpace: false),
        TextControl.SelectLeftWord or TextControl.MoveLeftWord or TextControl.BackspaceWord => PreviousWordBoundary(position, stopOnSpace: false),
        TextControl.SelectRightLine or TextControl.MoveRightLine or TextControl.SelectRightDocument or TextControl.MoveRightDocument => _text.Length,
        TextControl.SelectLeftLine or TextControl.MoveLeftLine or TextControl.SelectLeftDocument or TextControl.MoveLeftDocument => 0,
        _ => throw new System.Diagnostics.UnreachableException(control.ToString()),
    };

    // 押下（edit_text.rs:3043-3048 event_dispatch の Press → :2514-2529 handle_click）。選べない欄は何もしない。押した位置をクリックの数の
    // 選び方で選び、押した位置とクリックの数を覚える（押したままの移動が読む）。
    internal void Press(int clickIndex, int layoutXTwips)
    {
        if (!selectable) return;
        int position = PositionAt(layoutXTwips);
        _lastClick = (position, clickIndex);
        var (from, to) = SelectionAt(position, clickIndex);
        SetSelection(from, to);
    }

    // 押したままの移動（edit_text.rs:3061-3068 → :2531-2552 handle_drag）: 最後の押下の位置と今の位置を、押下のクリックの数の選び方で選び、
    // 2 つの範囲をまたぐ（:3312-3325 span_across: 今の範囲が後ろなら前の範囲の頭から今の範囲の終わりへ、前なら前の範囲の終わりから今の範囲の
    // 頭へ、重なれば両方を覆う）。選べない欄・押下の無い欄は何もしない。
    internal void Drag(int layoutXTwips)
    {
        if (!selectable || _lastClick is not { } last) return;
        var (firstStart, firstEnd) = SelectionAt(last.Position, last.ClickIndex);
        var (currentStart, currentEnd) = SelectionAt(PositionAt(layoutXTwips), last.ClickIndex);
        if (firstStart < currentStart && firstEnd < currentEnd) SetSelection(firstStart, currentEnd);
        else if (currentStart < firstStart && currentEnd < firstEnd) SetSelection(firstEnd, currentStart);
        else SetSelection(Math.Min(firstStart, currentStart), Math.Max(firstEnd, currentEnd));
    }

    // クリックの数の選び方（edit_text.rs:1509-1523 calculate_selection_at・:3266-3274 from_click_index）: 0 は位置、1 は前後の語の境（空白で
    // 止まる）、2 以上は行（1 行なので文字の全部。NewPosition の注）。戻りは (頭, 終わり)。
    private (int Start, int End) SelectionAt(int position, int clickIndex) => clickIndex switch
    {
        0 => (position, position),
        1 => (PreviousWordBoundary(position, stopOnSpace: true), NextWordBoundary(position, stopOnSpace: true)),
        _ => (0, _text.Length),
    };

    // 押した所の位置（edit_text.rs:1599-1652 screen_position_to_index）。x は欄の文字の置き場の座標（枠の左の辺 + 余白 2 px: :779-807
    // layout_to_local_matrix）。字ごとに、x が字の左の辺以上なら、字の幅の半分（twips の整数の割り算）より右で次の境、そうでなければその字の前
    // （最後に当てはまった字の値）。文字が空なら 0（入力欄の空の行の箱: html/layout.rs:284-295）。y は見ない（1 行の欄は、行の外の y もその行:
    // html/layout.rs:881-904 find_line_index_by_y は最後の行を返す）。
    private int PositionAt(int layoutXTwips)
    {
        if (_text.Length == 0) return 0;
        var advances = __as3_layout.AdvancesTwips(_text);
        int result = 0, x = 0;
        for (int i = 0; i < advances.Count; i++)
        {
            if (layoutXTwips >= x) result = layoutXTwips > x + advances[i] / 2 ? i + 1 : i;
            x += advances[i];
        }
        return result;
    }

    // ホスト用: 文字の置き方（字の幅。機器のフォント）。AS3 が作った欄は defaultTextFormat、タイムラインの欄は DefineEditText の書式から。
    public TextLayout __as3_layout => __as3_timelineCharacter is TimelineEditTextCharacter character
        ? TextLayout.FromTimeline(character)
        : TextLayout.FromFormat(__as3_format);

    // 入る数（edit_text.rs:1655-1668 available_chars: maxChars が 0 なら無限。選択の範囲の長さは置き換わるので足す）。
    private int AvailableChars() =>
        maxChars == 0 ? int.MaxValue : Math.Max(0, Math.Max(maxChars, 0) - (_text.Length - (SelectionEnd - SelectionStart)));

    // 選択を置く（edit_text.rs:1493-1505 set_selection → :3354-3361 clamp: 両端を文字の長さへ収める）。
    private void SetSelection(int from, int to)
    {
        _selectionFrom = Math.Min(from, _text.Length);
        _selectionTo = Math.Min(to, _text.Length);
    }

    private void Select(int position) => SetSelection(position, position);

    // 文字の置き換え（html/text_format.rs:1541-1585 replace_text）: 逆の範囲は何もしない。from が文字の外なら文字の全部の後へ足し、to が文字の
    // 外なら to から後ろの文字は無い。
    private void ReplaceText(int from, int to, string with)
    {
        if (to < from) return;
        _text = (from <= _text.Length ? _text[..from] : _text) + with + (to <= _text.Length ? _text[to..] : "");
    }

    // 前後の字の境（wstr/src/utils.rs:17-43 prev_char_boundary・next_char_boundary: サロゲートの組は 1 字。文字の外の位置も読む）。
    private int PreviousCharBoundary(int position) => position <= 1 ? 0 : IsSurrogatePairAt(position - 2) ? position - 2 : position - 1;

    private int NextCharBoundary(int position) => position >= _text.Length ? _text.Length : IsSurrogatePairAt(position) ? position + 2 : position + 1;

    private bool IsSurrogatePairAt(int position) =>
        position + 2 <= _text.Length && char.IsHighSurrogate(_text[position]) && char.IsLowSurrogate(_text[position + 1]);

    // 語の境（edit_text.rs:1950-1998 find_prev_word_boundary・find_next_word_boundary）。前の境は、位置までの文字を語に分け（WordStarts）、
    // 空白だけでない最後の語の頭（無ければ 0）。後ろの境は、位置からの文字を語に分け、空白だけの語を飛ばした最初の語の次の語の頭（無ければ文字の
    // 終わり）。stopOnSpace（押下の語の選び方）なら、位置の前（後ろの境は後）の字が swf の空白（空白・タブ・改行: wstr/src/utils.rs:45-50）の
    // とき位置のまま。「空白だけ」は Rust の str::trim が空にする語（White_Space。ASCII は \t〜\r と空白）。
    private int PreviousWordBoundary(int position, bool stopOnSpace)
    {
        string head = _text[..InText(position)];
        if (stopOnSpace && head.Length > 0 && IsSwfWhitespace(head[^1])) return position;
        var starts = WordStarts(head);
        for (int i = starts.Count - 1; i >= 0; i--)
            if (!IsBlank(head, starts[i], i + 1 < starts.Count ? starts[i + 1] : head.Length)) return starts[i];
        return 0;
    }

    private int NextWordBoundary(int position, bool stopOnSpace)
    {
        string tail = _text[InText(position)..];
        if (stopOnSpace && tail.Length > 0 && IsSwfWhitespace(tail[0])) return position;
        var starts = WordStarts(tail);
        int first = 0;
        while (first < starts.Count && IsBlank(tail, starts[first], first + 1 < starts.Count ? starts[first + 1] : tail.Length)) first++;
        return first + 1 < starts.Count ? position + starts[first + 1] : _text.Length;
    }

    private static bool IsSwfWhitespace(char c) => c is ' ' or '\t' or '\n' or '\r';

    private static bool IsBlank(string text, int from, int to) => text[from..to].All(c => c is '\t' or '\n' or '\v' or '\f' or '\r' or ' ');

    // 範囲の文字（Copy・Cut: edit_text.rs:1764・:1780）。
    private string Slice(int start, int end) => _text[InText(start)..InText(end)];

    // 語の境と範囲の文字を求める位置。文字の外の位置（text の書込みで文字が短くなった後に残った選択）は文字の終わりとして扱う。Ruffle は
    // 文字の外の位置をそのまま添字にして panic し（WStr の添字）、Flash Player は観測していないので、ユーザーの決定（2026-12-05。plan B110
    // §6 の Task 6）で決めた。
    private int InText(int position) => Math.Min(position, _text.Length);

    // UAX #29 の語の区切り（unicode-segmentation の split_word_bound_indices。edit_text.rs は文字を UTF-8 へ直して分ける）の、語の頭の位置。
    // ASCII の字の Word_Break の値（WordBreakOf）と、ASCII で働く規則（WB3・WB3a・WB3b・WB3d・WB5〜WB13b。WB4 の Extend・Format・ZWJ、
    // WB7a〜WB7c の Hebrew_Letter、WB13 の Katakana、WB15・WB16 の Regional_Indicator は ASCII に無い）。
    private static List<int> WordStarts(string text)
    {
        var kinds = text.Select(WordBreakOf).ToArray();
        var starts = new List<int>();
        for (int i = 0; i < kinds.Length; i++)
            if (i == 0 || IsWordBreak(kinds, i)) starts.Add(i);
        return starts;
    }

    // kinds[i - 1] と kinds[i] の間で切るか。
    private static bool IsWordBreak(WordBreak[] kinds, int i)
    {
        WordBreak before = kinds[i - 1], after = kinds[i];
        WordBreak? beforeBefore = i >= 2 ? kinds[i - 2] : null, afterAfter = i + 1 < kinds.Length ? kinds[i + 1] : null;
        static bool MidLetterQ(WordBreak kind) => kind is WordBreak.MidLetter or WordBreak.MidNumLet or WordBreak.SingleQuote;
        static bool MidNumQ(WordBreak kind) => kind is WordBreak.MidNum or WordBreak.MidNumLet or WordBreak.SingleQuote;
        if (before == WordBreak.CR && after == WordBreak.LF) return false;                                                 // WB3
        if (before is WordBreak.CR or WordBreak.LF or WordBreak.Newline) return true;                                      // WB3a
        if (after is WordBreak.CR or WordBreak.LF or WordBreak.Newline) return true;                                       // WB3b
        if (before == WordBreak.WSegSpace && after == WordBreak.WSegSpace) return false;                                   // WB3d
        if (before is WordBreak.ALetter or WordBreak.Numeric && after is WordBreak.ALetter or WordBreak.Numeric) return false; // WB5・WB8〜WB10
        if (before == WordBreak.ALetter && MidLetterQ(after) && afterAfter == WordBreak.ALetter) return false;            // WB6
        if (beforeBefore == WordBreak.ALetter && MidLetterQ(before) && after == WordBreak.ALetter) return false;           // WB7
        if (beforeBefore == WordBreak.Numeric && MidNumQ(before) && after == WordBreak.Numeric) return false;             // WB11
        if (before == WordBreak.Numeric && MidNumQ(after) && afterAfter == WordBreak.Numeric) return false;               // WB12
        if (before is WordBreak.ALetter or WordBreak.Numeric or WordBreak.ExtendNumLet && after == WordBreak.ExtendNumLet) return false; // WB13a
        if (before == WordBreak.ExtendNumLet && after is WordBreak.ALetter or WordBreak.Numeric) return false;            // WB13b
        return true;                                                                                                       // WB999
    }

    private enum WordBreak { Other, CR, LF, Newline, WSegSpace, DoubleQuote, SingleQuote, MidNum, MidNumLet, MidLetter, Numeric, ALetter, ExtendNumLet }

    // ASCII の字の Word_Break（Unicode の WordBreakProperty.txt: 000A LF・000B〜000C Newline・000D CR・0020 WSegSpace・0022 Double_Quote・
    // 0027 Single_Quote・002C と 003B MidNum・002E MidNumLet・0030〜0039 Numeric・003A MidLetter・0041〜005A と 0061〜007A ALetter・
    // 005F ExtendNumLet・ほかは Other）。ASCII でない字は表を持たない（原作の入力欄は restrict で英数字だけ。置き字の漢字・かなは、フォーカスを
    // 移したフレームで原作が消す: LoginWindow.as:250-281 ほか）。
    [As3PartialStub("ASCII でない字を含む文字の語の境（Ctrl と移動・消去のキー・ダブルクリック）")]
    private static WordBreak WordBreakOf(char c) => c switch
    {
        '\r' => WordBreak.CR,
        '\n' => WordBreak.LF,
        '\v' or '\f' => WordBreak.Newline,
        ' ' => WordBreak.WSegSpace,
        '"' => WordBreak.DoubleQuote,
        '\'' => WordBreak.SingleQuote,
        ',' or ';' => WordBreak.MidNum,
        '.' => WordBreak.MidNumLet,
        ':' => WordBreak.MidLetter,
        >= '0' and <= '9' => WordBreak.Numeric,
        >= 'A' and <= 'Z' or >= 'a' and <= 'z' => WordBreak.ALetter,
        '_' => WordBreak.ExtendNumLet,
        < '\x80' => WordBreak.Other,
        _ => throw new AsNotImplementedException($"ASCII でない字の語の境: U+{(int)c:X4}"),
    };

    // restrict（edit_text.rs:3424-3597 EditTextRestrict）: null は全部を通し、空は何も通さない。字と範囲（`a-z`）を並べた形だけを読む（原作は
    // "a-zA-Z0-9" と "a-z0-9"）。`^`（通さない字への切り替え）と `\`（後ろの字をそのまま）は部分の印。範囲の左の欠け（`-z` は \0-z）・右の欠け
    // （`a-` は a）・逆の範囲（`z-a` は z）は Ruffle のとおり。字は通るならそのまま、通らなければ ASCII の大文字・小文字に直して通る方へ
    // （:3571-3581 to_allowed）、どちらも通らなければ捨てる。
    [As3PartialStub("restrict の `^` と `\\`")]
    public static string __as3_Restrict(string? restrict, string text)
    {
        if (restrict is null) return text;
        if (restrict.Contains('^') || restrict.Contains('\\')) throw new AsNotImplementedException($"restrict の ^ と \\ の形: {restrict}");
        var allowed = new List<(char From, char To)>();
        char? last = null;
        for (int i = 0; i < restrict.Length; i++)
        {
            if (restrict[i] != '-')
            {
                allowed.Add((restrict[i], restrict[i]));
                last = restrict[i];
                continue;
            }
            char from = '\0';
            if (last is { } previous)
            {
                allowed.RemoveAt(allowed.Count - 1);
                from = previous;
            }
            char to = from;
            if (i + 1 < restrict.Length && restrict[i + 1] != '-') to = restrict[++i];
            allowed.Add((from, to < from ? from : to));
            last = null;
        }
        bool Allowed(char c) => allowed.Any(range => c >= range.From && c <= range.To);
        var result = new System.Text.StringBuilder();
        foreach (char c in text)
        {
            char upper = c is >= 'a' and <= 'z' ? (char)(c - 32) : c, lower = c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
            if (Allowed(c)) result.Append(c);
            else if (Allowed(upper)) result.Append(upper);
            else if (Allowed(lower)) result.Append(lower);
        }
        return result.ToString();
    }
}

// 入力欄の編集の操作（Ruffle f442d833 core/src/events.rs:459-485 TextControlCode。Host がキーから決める: FlashHost.TextControlOf）。
public enum TextControl
{
    MoveLeft, MoveLeftWord, MoveLeftLine, MoveLeftDocument, MoveRight, MoveRightWord, MoveRightLine, MoveRightDocument,
    SelectLeft, SelectLeftWord, SelectLeftLine, SelectLeftDocument, SelectRight, SelectRightWord, SelectRightLine, SelectRightDocument,
    SelectAll, Copy, Paste, Cut, Backspace, BackspaceWord, Enter, Delete, DeleteWord,
}

// TextField の既定の書式（AS3 が書いた値。書いていない値は null）。
public sealed record TextFieldFormat(string? Font, double? Size, bool? Bold, double? LetterSpacing, string? Align)
{
    public static readonly TextFieldFormat Unset = new(null, null, null, null, null);

    // AVM2 の TextFormat の値から（size・letterSpacing は数、bold は真偽: Ruffle の TextFormat の変換と同じ coerce）。
    internal static TextFieldFormat From(TextFormat format) => new(format.font, format.size is null ? null : AsOps.ToNumber(format.size),
        format.bold is null ? null : AsOps.ToBoolean(format.bold), format.letterSpacing is null ? null : AsOps.ToNumber(format.letterSpacing), format.align);

    internal TextFieldFormat Mix(TextFieldFormat newer) => new(newer.Font ?? Font, newer.Size ?? Size, newer.Bold ?? Bold,
        newer.LetterSpacing ?? LetterSpacing, newer.Align ?? Align);
}

// 1 行の文字の置き方（字の幅）。Ruffle f442d833 core/src/font/font_like.rs:91-158 evaluate の機器のフォント: 字の幅 = round_to_pixel（字形の
// advance × 大きさ ÷ em を twips へ切り捨て）+ round_to_pixel_ties_even(letterSpacing)（足した幅が 0 以下なら足さない幅）。字形の advance は
// 機器のフォント（DeviceFont）。揃えは左だけ（原作の欄は左揃え）。
public sealed record TextLayout(string Font, double Size, bool Bold, double LetterSpacing)
{
    [As3PartialStub("書式（font・size・bold・letterSpacing・align）を書いていない AS3 の TextField の文字・左揃えでない文字")]
    internal static TextLayout FromFormat(TextFieldFormat format)
    {
        if (format is not { Font: { } font, Size: { } size, Bold: { } bold, LetterSpacing: { } spacing, Align: TextFormatAlign.LEFT })
            throw new AsNotImplementedException($"書式を書いていないか左揃えでない AS3 の TextField の文字: {format}");
        return new(font, size, bold, spacing);
    }

    // タイムラインの欄（原作はフォント 6 =「ＭＳ ゴシック」の機器のフォント: Host/SwfTimeline.cs）。1 行・左揃えだけ。
    [As3PartialStub("タイムラインの欄の、複数行・左揃えでない文字の置き方")]
    internal static TextLayout FromTimeline(TimelineEditTextCharacter character)
    {
        if (character.Multiline || character.WordWrap || character.Align != 0 || character.FontId != 6)
            throw new AsNotImplementedException($"タイムラインの欄の複数行・左揃えでない・フォント 6 でない文字の置き方（DefineEditText {character.Id}）");
        return new(DeviceFont.TimelineMsGothic, character.FontHeightTwips / 20.0, false, 0);
    }

    // 字ごとの幅（twips）。
    public IReadOnlyList<int> AdvancesTwips(string text)
    {
        int sizeTwips = Twips.FromPixels(Size);
        int spacing = RoundToPixel(Twips.FromPixels(LetterSpacing), tiesEven: true);
        var advances = new int[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            int unspaced = RoundToPixel((int)(float)(DeviceFont.AdvanceEm(Font, text[i]) * sizeTwips), tiesEven: false);
            advances[i] = unspaced + spacing > 0 ? unspaced + spacing : unspaced;
        }
        return advances;
    }

    // swf/src/types/twips.rs:163-165 round_to_pixel_ties_even・font_like.rs:172-174 round_to_pixel（f64::round は 0 から遠い方）。
    private static int RoundToPixel(int twips, bool tiesEven) =>
        Twips.FromPixels(Math.Round(Twips.ToPixels(twips), tiesEven ? MidpointRounding.ToEven : MidpointRounding.AwayFromZero));
}

// 機器のフォントの字形の advance（em に対する比）。原作の機器のフォントは「ＭＳ ゴシック」だけ（AS3 の書式は "ＭＳ　ゴシック"〔全角の空白〕:
// CodeWindow.as:98 ほか。タイムラインは DefineFont3 のフォント 6）。値は Windows の msgothic.ttc の最初のフォント（MS Gothic。unitsPerEm 256）の
// hmtx を cmap で引いて数えたもの（plan §6 の Task 4）: 半角（U+0020–007E・U+FF61–FF9F）は 128、全角の記号・かな（U+3000–30FF）・CJK 統合漢字
// （U+4E00–9FFF）・全角の英数と記号（U+FF01–FF60）は 256。ほかの字（ラテン文字の拡張などは字ごとに 128 か 256）と、ほかのフォントは部分の印。
// Flash Player が "ＭＳ　ゴシック"（全角の空白）の名前を Windows の MS Gothic（日本語の名前は半角の空白）に結ぶかは観測していない。
public static class DeviceFont
{
    public const string ScriptMsGothic = "ＭＳ　ゴシック";
    public const string TimelineMsGothic = "ＭＳ ゴシック";

    [As3PartialStub("ＭＳ ゴシックでない機器のフォント・表に無い字")]
    public static double AdvanceEm(string font, char c)
    {
        if (font is not (ScriptMsGothic or TimelineMsGothic)) throw new AsNotImplementedException($"ＭＳ ゴシックでない機器のフォント: {font}");
        return c switch
        {
            >= ' ' and <= '~' or >= '｡' and <= 'ﾟ' => 0.5,
            >= '　' and <= 'ヿ' or >= '一' and <= '鿿' or >= '！' and <= '｠' => 1,
            _ => throw new AsNotImplementedException($"ＭＳ ゴシックの字の幅の表に無い字: U+{(int)c:X4}"),
        };
    }
}

[As3Package("flash.text")]
public static class TextFieldType
{
    public const string DYNAMIC = "dynamic";
    public const string INPUT = "input";
}

// flash.text.TextFormat。値を持つだけ（TextField.defaultTextFormat の書込みが写す）。原作は引数なしで構築し、5 つのプロパティを書くだけで
// 読まない。宣言型は ActionScript 3.0 Reference のとおり（size・bold・letterSpacing は Object、font・align は String。
// Ruffle f442d833 core/src/avm2/globals/flash/text/TextFormat.as:33-66）。読取りの値の正規化は確かめていない。
[As3Package("flash.text")]
public class TextFormat
{
    public string? align { get; set; }
    public object? bold { get; set; }
    public string? font { get; set; }
    public object? letterSpacing { get; set; }
    public object? size { get; set; }
}

[As3Package("flash.text")]
public static class TextFormatAlign
{
    public const string LEFT = "left";
}
