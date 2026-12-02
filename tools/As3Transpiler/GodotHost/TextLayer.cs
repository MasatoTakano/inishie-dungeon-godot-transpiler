using As3Transpiler.Runtime;
using Godot;

namespace As3Transpiler.GodotHost;

// 合成の画素の上に描く TextField の文字（Runtime は文字を描かず、ComposeStageWithTexts の ComposedText で渡す: plan §3 の契約 4）。
// ステージの px の座標で描き、HostMain が窓の拡大（整数倍）を Scale で掛ける。文字は 1 倍の大きさで作った字形を最近傍で拡大する（原作は
// 1 倍のステージの機器のフォントの文字）。フォントは、タイムラインの欄は SWF の番号から StageOutput.FontName、AS3 が作った欄は書式の名前から
// StageOutput.DeviceFontName の名前を SystemFont で引く（原作はどちらも「ＭＳ ゴシック」の機器のフォントで、Windows の "MS Gothic"。字形の
// 埋込みのビットマップを使う。無ければ Godot の SystemFont が既定のフォントへ落とす。有無は HostMain が起動のログに書く）。
// タイムラインの欄の置き方は Flash の TextField に合わせる: 枠の内側の余白 2 px（StageOutput.Gutter）・揃え・行の間（leading）・折り返し
// （wordWrap）。枠での切り取り（Flash は枠の外の文字を描かない）はしない。
// AS3 が作った欄（入力欄。1 行・左揃え）は、字を Runtime の字の幅（ComposedText.Advances。Runtime がキャレットと押した所の字の位置を決める
// のと同じ置き方）の位置に 1 字ずつ置き、範囲の選択（黒の背景と白の字）とキャレットを描く（Runtime が字を枠に収まる物だけにする）。
public partial class TextLayer : Control
{
    private readonly Dictionary<string, Font> _fonts = new();
    private IReadOnlyList<ComposedText> _texts = [];
    private string _caretState = "";
    private ulong _caretChanged;

    public static SystemFont CreateFont(string name) => new() { FontNames = [name], DisableEmbeddedBitmaps = false };

    public void SetTexts(IReadOnlyList<ComposedText> texts)
    {
        if (_texts.Count == 0 && texts.Count == 0) return;
        _texts = texts;
        // キャレットの点滅は、キャレットのある欄の位置・文字・キャレットが変わった時から数える（StageOutput.CaretVisible）。
        string caretState = string.Join("\n", texts.Where(text => text.Caret is not null).Select(text => $"{text.X},{text.Y},{text.Caret},{text.Text}"));
        if (caretState != _caretState)
        {
            _caretState = caretState;
            _caretChanged = Time.GetTicksMsec();
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var text in _texts)
        {
            if (text.Advances is { } advances) DrawLine(text, advances);
            else DrawParagraph(text);
        }
    }

    private Font FontNamed(string name) => _fonts.TryGetValue(name, out var font) ? font : _fonts[name] = CreateFont(name);

    private void DrawParagraph(ComposedText text)
    {
        var font = FontNamed(StageOutput.FontName(text.FontId));
        var box = StageOutput.TextBox(text);
        var paragraph = new TextParagraph
        {
            Width = (float)box.Width,
            Alignment = text.Align switch
            {
                0 => HorizontalAlignment.Left,
                1 => HorizontalAlignment.Right,
                2 => HorizontalAlignment.Center,
                3 => HorizontalAlignment.Fill,
                _ => throw new NotSupportedException($"SWF の揃えの値 {text.Align} は無い。"),
            },
            BreakFlags = text.WordWrap ? TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound : TextServer.LineBreakFlag.Mandatory,
            LineSpacing = (float)text.Leading,
        };
        paragraph.AddString(StageOutput.Lines(text.Text), font, (int)Math.Round(text.Size));
        paragraph.Draw(GetCanvasItem(), new Vector2((float)box.X, (float)box.Y), new Color(StageOutput.ToRgba(text.ColorArgb)), null, 1f);
    }

    // AS3 が作った欄: 基線は置き場の上 + フォントの ascent。太字は 1 px 右へずらして重ねる（Windows の GDI が字形を太くする形の代わり。見た目は
    // 実機で確かめる）。範囲の選択は、範囲の字の左の辺から右の辺まで・高さ ascent + descent の黒の背景を字の前に塗り、範囲の字を白で描く
    // （Ruffle f442d833 edit_text.rs:1127-1193 render_selection_background〔フォーカスのある欄は Color::BLACK。範囲の幅は :1166-1173 の
    // char_x_bounds: 前の字の幅の和〕・:1279-1291〔範囲の字は色の変換を外して白〕）。キャレットは字の色の幅 1 px・高さ ascent + descent の縦の線
    // （:1330-1355 render_caret・:1270-1310 の caret_x: キャレットの前の字の幅の和）。
    private void DrawLine(ComposedText text, IReadOnlyList<double> advances)
    {
        var font = FontNamed(StageOutput.DeviceFontName(text.FontName!));
        int size = (int)Math.Round(text.Size);
        var box = StageOutput.TextBox(text);
        var color = new Color(StageOutput.ToRgba(text.ColorArgb));
        float ascent = font.GetAscent(size), top = (float)box.Y;
        if (text.Selection is { } selection)
            DrawRect(new Rect2((float)(box.X + advances.Take(selection.Start).Sum()), top,
                (float)advances.Skip(selection.Start).Take(selection.End - selection.Start).Sum(), ascent + font.GetDescent(size)), Colors.Black);
        double x = box.X;
        for (int i = 0; i < text.Text.Length; i++)
        {
            var glyph = text.Selection is { } range && i >= range.Start && i < range.End ? Colors.White : color;
            font.DrawChar(GetCanvasItem(), new Vector2((float)x, top + ascent), text.Text[i], size, glyph);
            if (text.Bold) font.DrawChar(GetCanvasItem(), new Vector2((float)x + 1, top + ascent), text.Text[i], size, glyph);
            x += advances[i];
        }
        if (text.Caret is int caret && StageOutput.CaretVisible((long)(Time.GetTicksMsec() - _caretChanged)))
            DrawRect(new Rect2((float)(box.X + advances.Take(caret).Sum()), top, 1, ascent + font.GetDescent(size)), color);
    }
}
