using System.Numerics;
using System.Runtime.InteropServices;
using As3Transpiler.Runtime;

namespace As3Transpiler.GodotHost;

// 画面への出し方のうち Godot に依らない部分（tests でも同じソースをコンパイルする）: 画素の並べ替え・文字の描き方・カーソル。
public static class StageOutput
{
    // 画素（乗算済み ARGB・行優先）→ Godot の Rgba8 のバイト列（値は変えない）。合成の結果（plan §3 の契約 4）と広い絵の世界の層は不透明なので、
    // 乗算済みの値がそのまま非乗算の値になる。広い絵の画面の層は乗算済みのまま並べ、HostMain が乗算済みの α の重ね方（PremultAlpha）で出す。
    // 語 p（A << 24 | R << 16 | G << 8 | B）を語 q（A << 24 | B << 16 | G << 8 | R。リトルエンディアンのバイトが R・G・B・A）にして語のまま書く。
    public static void ToRgba8(uint[] argb, byte[] rgba)
    {
        Span<uint> target = MemoryMarshal.Cast<byte, uint>(rgba.AsSpan(0, argb.Length * 4));
        ref uint from = ref MemoryMarshal.GetArrayDataReference(argb);
        ref uint to = ref MemoryMarshal.GetReference(target);
        var keep = new Vector<uint>(0xFF00FF00);
        var low = new Vector<uint>(0xFF);
        int at = 0;
        for (; at + Vector<uint>.Count <= argb.Length; at += Vector<uint>.Count)
        {
            var p = Vector.LoadUnsafe(ref from, (nuint)at);
            ((p & keep) | ((p >> 16) & low) | ((p & low) << 16)).StoreUnsafe(ref to, (nuint)at);
        }
        for (; at < argb.Length; at++)
        {
            uint p = argb[at];
            target[at] = (p & 0xFF00FF00) | ((p >> 16) & 0xFF) | ((p & 0xFF) << 16);
        }
    }

    // TextField の枠の内側の余白（各辺 2 px。Ruffle f442d833 core/src/display_object/edit_text.rs:253-258 の GUTTER = 40 twips、文字の置き場の
    // 原点は枠の左上 + GUTTER: :782-783、置き場の幅は枠の幅 − 2 × GUTTER: :874-887）。ComposedText の枠は余白を含まない（Display.cs）。
    public const int Gutter = 2;

    // 文字の置き場（stage の px）: 原点は枠の左上 + Gutter、幅は枠の幅 − 2 × Gutter（TextLayer が使う）。
    public static (double X, double Y, double Width) TextBox(ComposedText text) =>
        (text.X + Gutter, text.Y + Gutter, text.Width - Gutter * 2);

    // SWF の DefineFont の番号 → Godot の SystemFont で引く名前。原作の SWF のフォントは 6（DefineFont3「ＭＳ ゴシック」。UseOutlines なしの
    // 機器のフォント: Host/SwfTimeline.cs）だけで、Windows の英語の名前は "MS Gothic"。
    public static string FontName(int fontId) =>
        fontId == 6 ? "MS Gothic" : throw new NotSupportedException($"SWF のフォント {fontId} は原作に無い（原作は 6 だけ）。");

    // AS3 の書式の font（機器のフォントの名前）→ Godot の SystemFont で引く名前。原作の AS3 の欄は "ＭＳ　ゴシック"（全角の空白: CodeWindow.as:98
    // ほか）だけで、Windows の MS Gothic（Runtime の DeviceFont の字の幅もこのフォント）。
    public static string DeviceFontName(string font) =>
        font == DeviceFont.ScriptMsGothic ? "MS Gothic" : throw new NotSupportedException($"機器のフォント {font} は原作の AS3 の欄に無い。");

    // キャレットの点滅（Ruffle f442d833 edit_text.rs:3293・:3376-3384: 周期 1000 ms。キャレットか文字が変わった時から、周期の前半は見せ、
    // 後半は隠す）。
    public static bool CaretVisible(long millisecondsSinceChange) => 2 * (millisecondsSinceChange % 1000) < 1000;

    // 0xAARRGGBB（非乗算）→ Godot の Color(uint) の 0xRRGGBBAA。
    public static uint ToRgba(uint argb) => argb << 8 | argb >> 24;

    // TextField の改行を \n にする。Ruffle f442d833 の配置（core/src/html/layout.rs:160-175）は \n・\r の 1 文字ずつで段落を切る（\r\n は改行
    // 2 つ）。AVM2 の text の書込みは文字を変えない（core/src/avm2/globals/flash/text/text_field.rs:553-570 → display_object/edit_text.rs の
    // set_text）。
    public static string Lines(string text) => text.Replace('\r', '\n');

    // Mouse.cursor（原作が書くのは auto と button だけ。PlayScreen.as:2215・:2219 ほか）→ Godot の Input.CursorShape の名前。画面は 1 枚の
    // Bitmap なので、auto は矢印。
    public static string CursorShape(string cursor) => cursor switch
    {
        MouseCursor.AUTO => "Arrow",
        MouseCursor.BUTTON => "PointingHand",
        _ => throw new ArgumentException($"対象外のカーソルです: {cursor}", nameof(cursor)),
    };
}
