namespace As3Transpiler.Runtime;

// flash.text（テキスト）。
// 原作が使う型とメンバーを宣言する（集計 §3）。ホストへの反映・ホストからの値が要るメンバーは [As3Stub]（呼ぶと
// AsNotImplementedException）。「値を持つだけ」のメンバーは実装してある: AS3 が書いた値をそのまま持ち、ホストが読む（原作が
// 読み返さないものは、Flash Player の読取りの値の正規化を確かめていない。各メンバーのコメント）。

// flash.text.TextField。描画はホスト（合成の文字の一覧: Display.cs）。原作の使い方は、ひみつのコード・ログイン・新規登録・パスワードの変更の
// 窓の入力欄（CodeWindow.as:92-119・LoginWindow.as:132-180・RegistWindow.as:45-124・PasswordWindow.as:54-116）で、書式とプロパティを書いて
// addChild し、text と width を読み、stage.focus を読む（集計 §3）。x・y は DisplayObject のもの（twips の格納）。width・height は枠（下の
// __as3_bounds）。
// 入力欄の編集の規則は Ruffle f442d833 core/src/display_object/edit_text.rs（text_input :2029-2095・text_control_input :1701-1833・
// screen_position_to_index :1599-1652・EditTextRestrict :3395-3597）。選択は、原作の経路では常にキャレット（範囲を作るのは、ドラッグ・
// ダブルクリック・Shift と移動のキー・Ctrl+A で、Host が作らないか部分の印にする）なので、キャレットの位置だけを持つ。
// 書式は 1 つ（文字の全部が同じ書式）: 原作は文字の無いときに defaultTextFormat を書き、text の書込みは既定の書式の文字にし
// （text_format.rs:699-707 from_text）、textColor は全部の文字と既定の書式の色を変える（text_field.rs:593-617）。
[As3Package("flash.text")]
public class TextField : InteractiveObject
{
    private string _text = "";
    private string _type = TextFieldType.DYNAMIC;

    // キャレット（文字の位置。AS3 の TextField は必ず選択を持ち、作ったときは文字の終わり: edit_text.rs:309-313）。text の書込みでは
    // 変えない（Ruffle の set_text は選択に触れない: :443-462）。使うときに文字の長さへ収める（Ruffle は文字より後ろの選択への挿入で前の
    // 文字を捨てる〔text_format.rs:1541-1580 の slice が None〕が、原作は、フォーカスの無い欄の文字を書き換え、キャレットを置くのは
    // フォーカスを移す押下なので、その差は通らない）。
    private int _caret;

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

    // ---- 入力欄の編集（Host が、フォーカスのある欄へキーの入力を回す。Ruffle player.rs:1347-1360）

    // ホスト用: キャレットの位置（文字の長さへ収めた値）。
    public int __as3_caret => Math.Min(_caret, _text.Length);

    // 表示する文字（displayAsPassword なら文字の数の `*`: text_format.rs:1227-1229 hide_text・edit_text.rs:877-883）。
    public string __as3_displayedText => displayAsPassword ? new string('*', _text.Length) : _text;

    // 文字の入力（edit_text.rs:2029-2095 text_input）: 編集できない（type が input でない）か、maxChars で入る数が 0 なら何もしない。1 行なので
    // 改行を除き（:2034-2038。原作は multiline を書かない）、制御の文字を除き（:2043-2046）、restrict で通す字へ直し（:2058 filter_allowed）、
    // 入る数で切り（:2079-2081）、キャレットの所へ入れてキャレットを後ろへ動かす（:2083-2085）。TextEvent（textInput）と Event.CHANGE は
    // 配らない（原作はリスナーを足さない）。
    public void __as3_TextInput(string input)
    {
        if (_type != TextFieldType.INPUT || AvailableChars() == 0) return;
        string typed = new(input.Where(c => c is not ('\n' or '\r') && !char.IsControl(c)).ToArray());
        if (typed.Length == 0) return;
        string allowed = __as3_Restrict(restrict, typed);
        int available = AvailableChars();
        if (allowed.Length > available) allowed = allowed[..available];
        int caret = __as3_caret;
        _text = _text[..caret] + allowed + _text[caret..];
        _caret = caret + allowed.Length;
    }

    // 編集のキー（edit_text.rs:1701-1833 text_control_input。キャレットだけの形）。編集の操作（Backspace・Delete・Enter）は編集できる欄だけ
    // （:1670-1699 is_text_control_applicable）。左右は前後の字の境（サロゲートの組は 1 字: ruffle_wstr の prev/next_char_boundary）、
    // 行の頭・終わりは 1 行なので 0 と文字の長さ。Enter は改行の入力で、1 行の欄では何も入らない（:1717-1719 → text_input）。
    public void __as3_TextControl(TextControl control)
    {
        if ((control is TextControl.Backspace or TextControl.Delete or TextControl.Enter) && _type != TextFieldType.INPUT) return;
        int caret = __as3_caret;
        switch (control)
        {
            case TextControl.MoveLeft:
                _caret = PreviousBoundary(caret);
                break;
            case TextControl.MoveRight:
                _caret = caret < _text.Length ? NextBoundary(caret) : caret;
                break;
            case TextControl.MoveLeftLine:
                _caret = 0;
                break;
            case TextControl.MoveRightLine:
                _caret = _text.Length;
                break;
            case TextControl.Backspace when caret > 0:
                int start = PreviousBoundary(caret);
                _text = _text[..start] + _text[caret..];
                _caret = start;
                break;
            case TextControl.Delete when caret < _text.Length:
                _text = _text[..caret] + _text[NextBoundary(caret)..];
                _caret = caret;
                break;
            case TextControl.Enter:
                __as3_TextInput("\r");
                break;
        }
    }

    // 押した所へキャレットを置く（edit_text.rs:3043-3048 event_dispatch の Press → :2514-2529 handle_click → :1599-1652
    // screen_position_to_index）。選べない欄は何もしない。文字の箱が無い（文字が空）ときは文字の終わり。字ごとに、押した x が字の左の辺以上なら、
    // 字の幅の半分（twips の整数の割り算）より右で次の境、そうでなければその字の前（最後に当てはまった字の値）。x は欄の文字の置き場の座標
    // （枠の左の辺 + 余白 2 px: edit_text.rs:779-807 layout_to_local_matrix）。
    // y は見ない（1 行の欄の中を押したときだけ呼ぶ）。Ruffle は行の高さ（字の ascent + descent）より下を押すと文字の終わりにする
    // （find_line_index_by_y が行の外）が、Flash の機器のフォントの行の高さは観測していない（plan §6 の Task 4）。
    internal void PlaceCaret(int layoutXTwips)
    {
        if (!selectable) return;
        if (_text.Length == 0)
        {
            _caret = 0;
            return;
        }
        var advances = __as3_layout.AdvancesTwips(_text);
        int result = 0, x = 0;
        for (int i = 0; i < advances.Count; i++)
        {
            if (layoutXTwips >= x) result = layoutXTwips > x + advances[i] / 2 ? i + 1 : i;
            x += advances[i];
        }
        _caret = result;
    }

    // ホスト用: 文字の置き方（字の幅。機器のフォント）。AS3 が作った欄は defaultTextFormat、タイムラインの欄は DefineEditText の書式から。
    public TextLayout __as3_layout => __as3_timelineCharacter is TimelineEditTextCharacter character
        ? TextLayout.FromTimeline(character)
        : TextLayout.FromFormat(__as3_format);

    // 入る数（edit_text.rs:1655-1668 available_chars: maxChars が 0 なら無限。選択はキャレットなので選んだ長さは 0）。
    private int AvailableChars() => maxChars == 0 ? int.MaxValue : Math.Max(0, Math.Max(maxChars, 0) - _text.Length);

    private int PreviousBoundary(int position) =>
        position >= 2 && char.IsLowSurrogate(_text[position - 1]) && char.IsHighSurrogate(_text[position - 2]) ? position - 2 : Math.Max(0, position - 1);

    private int NextBoundary(int position) =>
        position + 1 < _text.Length && char.IsHighSurrogate(_text[position]) && char.IsLowSurrogate(_text[position + 1]) ? position + 2 : position + 1;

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

// 入力欄の編集の操作（Ruffle f442d833 core/src/events.rs:459-485 TextControlCode のうち、キャレットだけで行うもの。Host がキーから決める）。
public enum TextControl { MoveLeft, MoveRight, MoveLeftLine, MoveRightLine, Backspace, Delete, Enter }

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
