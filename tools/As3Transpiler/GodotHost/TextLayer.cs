using As3Transpiler.Runtime;
using Godot;

namespace As3Transpiler.GodotHost;

// 合成の画素の上に描く TextField の文字（Runtime は文字を描かず、ComposeStageWithTexts の ComposedText で渡す: plan §3 の契約 4）。
// ステージの px の座標で描き、HostMain が窓の拡大（整数倍）を Scale で掛ける。文字は 1 倍の大きさで作った字形を最近傍で拡大する（原作は
// 1 倍のステージの機器のフォントの文字）。フォントは SWF の番号から StageOutput.FontName の名前を SystemFont で引く（原作は FontId 6 =
// 「ＭＳ ゴシック」の機器のフォントで、Windows の "MS Gothic"。字形の埋込みのビットマップを使う。無ければ Godot の SystemFont が既定の
// フォントへ落とす。有無は HostMain が起動のログに書く）。
// 置き方は Flash の TextField に合わせる: 枠の内側の余白 2 px（StageOutput.Gutter）・揃え・行の間（leading）・折り返し（wordWrap）。
// 枠での切り取り（Flash は枠の外の文字を描かない）はしない。
public partial class TextLayer : Control
{
    private readonly Dictionary<int, Font> _fonts = new();
    private IReadOnlyList<ComposedText> _texts = [];

    public static SystemFont CreateFont(string name) => new() { FontNames = [name], DisableEmbeddedBitmaps = false };

    public void SetTexts(IReadOnlyList<ComposedText> texts)
    {
        if (_texts.Count == 0 && texts.Count == 0) return;
        _texts = texts;
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var text in _texts)
        {
            if (!_fonts.TryGetValue(text.FontId, out var font)) _fonts[text.FontId] = font = CreateFont(StageOutput.FontName(text.FontId));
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
            paragraph.Draw(GetCanvasItem(), new Vector2((float)box.X, (float)box.Y),
                new Color(StageOutput.ToRgba(text.ColorArgb)), null, 1f);
        }
    }
}
