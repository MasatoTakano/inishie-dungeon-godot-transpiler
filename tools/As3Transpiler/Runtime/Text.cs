namespace As3Transpiler.Runtime;

// flash.text（テキスト）。
// 原作が使う型とメンバーを宣言する（集計 §3）。ホストへの反映・ホストからの値が要るメンバーは [As3Stub]（呼ぶと
// AsNotImplementedException）。「値を持つだけ」のメンバーは実装してある: AS3 が書いた値をそのまま持ち、ホストが読む（原作が
// 読み返さないものは、Flash Player の読取りの値の正規化を確かめていない。各メンバーのコメント）。

// flash.text.TextField。描画・入力・寸法はホスト。原作の使い方は LoginWindow ほかの入力欄で、プロパティを書いて addChild し、
// text と width を読む（集計 §3）。x・y は DisplayObject のもの（twips の格納）。width・height は DisplayObject の未実装の印のまま
// （TextField の寸法の格納の丸めを確かめていない）。
[As3Package("flash.text")]
public class TextField : InteractiveObject
{
    private string _text = "";
    private string _type = TextFieldType.DYNAMIC;

    public TextField(FlashEnvironment environment) : base(environment) { }

    // 次のプロパティは値を持つだけ。原作は書くだけで読まない。既定値は ActionScript 3.0 Reference の TextField
    // （background=false・backgroundColor=0xFFFFFF・border=false・displayAsPassword=false・maxChars=0・restrict=null・
    // selectable=true・textColor=0x000000）。
    public bool background { get; set; }
    public uint backgroundColor { get; set; } = 0xFFFFFF;
    public bool border { get; set; }
    public bool displayAsPassword { get; set; }
    public int maxChars { get; set; }
    public string? restrict { get; set; }
    public bool selectable { get; set; } = true;
    public uint textColor { get; set; }

    // 書いた書式を持つ（ホストが読む）。Flash Player の読取りは写しを返す。原作は読まないので、読取りは未実装にしてある。
    public TextFormat defaultTextFormat
    {
        [As3Stub("TextField.defaultTextFormat の読取り: 写しを返す規則が未実装（原作は読まない）")]
        get => throw new AsNotImplementedException("TextField.defaultTextFormat の読取り");
        set => __as3_defaultTextFormat = value;
    }

    public TextFormat? __as3_defaultTextFormat { get; private set; }

    // 中身の文字列。値を持つだけ（入力はホストが書く）。null の書込みは TypeError #2007（ActionScript 3.0 Reference の text）。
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
}

[As3Package("flash.text")]
public static class TextFieldType
{
    public const string DYNAMIC = "dynamic";
    public const string INPUT = "input";
}

// flash.text.TextFormat。値を持つだけ（ホストが読む）。原作は引数なしで構築し、5 つのプロパティを書くだけで読まない。
// 宣言型は ActionScript 3.0 Reference のとおり（size・bold・letterSpacing は Object、font・align は String。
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
