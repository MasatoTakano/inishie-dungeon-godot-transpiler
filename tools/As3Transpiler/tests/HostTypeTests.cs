using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// ホストが要る Flash の型（Runtime/Text.cs・Sound.cs・Net.cs・Save.cs・System.cs・Date.cs・Xml.cs）のうち、値を持つだけのメンバー。既定値と失敗の番号は ActionScript 3.0 Reference。
// 未実装の印のメンバーが例外になることは RuntimeContractTests が全部の印について確かめる。
public sealed class HostTypeTests
{
    [Fact]
    public void TextFieldは書いた値を持ち既定値はAS3のとおり()
    {
        var environment = new FlashEnvironment();
        var field = new TextField(environment);
        Assert.Equal((false, 0xFFFFFFu, false, false, 0, null, true, 0u), (field.background, field.backgroundColor, field.border,
            field.displayAsPassword, field.maxChars, field.restrict, field.selectable, field.textColor));
        Assert.Equal(("", "dynamic"), (field.text, field.type));

        // 書式は値を写す（後で TextFormat を変えても欄は変わらない）。null の値は前の値のまま。
        var format = new TextFormat { size = 14d, font = "ＭＳ　ゴシック", align = TextFormatAlign.LEFT, bold = true, letterSpacing = 1d };
        field.defaultTextFormat = format;
        format.size = 20d;
        field.defaultTextFormat = new TextFormat { bold = false };
        Assert.Equal(new TextFieldFormat("ＭＳ　ゴシック", 14, false, 1, "left"), field.__as3_format);

        field.background = true;
        field.backgroundColor = 0x112233;
        field.border = true;
        field.displayAsPassword = true;
        field.maxChars = 12;
        field.restrict = "0-9";
        field.selectable = false;
        field.textColor = 0xFF0000;
        field.text = "abc";
        field.type = TextFieldType.INPUT;
        field.x = 10.26;
        Assert.Equal((true, 0x112233u, true, true, 12, "0-9", false, 0xFF0000u), (field.background, field.backgroundColor, field.border,
            field.displayAsPassword, field.maxChars, field.restrict, field.selectable, field.textColor));
        Assert.Equal(("abc", "input", 10.25), (field.text, field.type, field.x));

        // 文字のある欄への書込みは、既にある文字の書式が変わらず書式が 2 つになるので部分の印（原作は文字の無いときに書く）。
        Assert.Throws<AsNotImplementedException>(() => field.defaultTextFormat = new TextFormat());
        // 動的な受け手からの書込み（原作の `x.displayAsPassword = …` 12 件・`x.textColor = …` 16 件）。宣言型へ変換して格納する。
        AsOps.Set(field, "textColor", 255d);
        AsOps.Set(field, "displayAsPassword", false);
        Assert.Equal((255u, false), (field.textColor, field.displayAsPassword));
        // 表示リストへ入る（原作は addChild する）。
        environment.Stage.addChild(field);
        Assert.Same(environment.Stage, field.stage);
    }

    // ActionScript 3.0 Reference: text へ null は TypeError #2007、type へ "dynamic"・"input" 以外は ArgumentError #2008。
    [Fact]
    public void TextFieldのtextへのnullとtypeの誤った値はエラーで値を変えない()
    {
        var field = new TextField(new FlashEnvironment()) { text = "a" };
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => field.text = null!).errorID);
        Assert.Equal(2008, Assert.Throws<AsArgumentError>(() => field.type = "password").errorID);
        Assert.Equal(("a", "dynamic"), (field.text, field.type));
        Assert.Equal(("dynamic", "input", "left"), (TextFieldType.DYNAMIC, TextFieldType.INPUT, TextFormatAlign.LEFT));
    }

    // ActionScript 3.0 Reference の TextField.text: 「Lines are separated by the carriage return character ('\r', ASCII 13)」。
    // `\r` を含む文字列は書いたとおりに読める。`\n` を書いたときに読める文字（`\r` へ直るか）は、Reference に書いてなく、
    // Ruffle f442d833 は書いた文字列をそのまま持つ（edit_text.rs:443-462・text_format.rs:699-707）ので、未実装（部分の印）。
    [Fact]
    public void TextFieldのtextは復帰の改行をそのまま持ち改行文字の書込みは未実装()
    {
        var field = new TextField(new FlashEnvironment()) { text = "a\rb" };
        Assert.Equal("a\rb", field.text);
        Assert.Throws<AsNotImplementedException>(() => field.text = "a\nb");
        Assert.Throws<AsNotImplementedException>(() => field.text = "a\r\nb");
        Assert.Equal("a\rb", field.text);
    }

    [Fact]
    public void TextFormatは書いた値を持ち既定はnull()
    {
        var format = new TextFormat();
        Assert.Equal((null, null, null, null, null), (format.align, format.bold, format.font, format.letterSpacing, format.size));
        format.align = TextFormatAlign.LEFT;
        format.bold = true;
        format.font = "_sans";
        format.letterSpacing = 1.5;
        format.size = 12;
        Assert.Equal(("left", true, "_sans", 1.5, 12), (format.align, format.bold, format.font, format.letterSpacing, format.size));
        AsOps.Set(format, "size", 14);
        Assert.Equal(14d, format.size); // Object の宣言型へは、数値の箱を double にそろえて格納する（設計 §4.2）
    }

    [Fact]
    public void 音と通信の値を持つだけのメンバー()
    {
        var transform = new SoundTransform();
        Assert.Equal((1d, 0d), (transform.volume, transform.__as3_pan));
        transform.volume = 0.5;
        transform.pan = -0.25;
        Assert.Equal((0.5, -0.25), (transform.volume, transform.__as3_pan));
        Assert.Equal((0.3, 1d), (new SoundTransform(0.3, 1).volume, new SoundTransform(0.3, 1).__as3_pan));

        var request = new URLRequest("http://example.invalid/a");
        Assert.Equal(("http://example.invalid/a", null, "GET"), (request.url, request.data, request.method));
        var variables = new URLVariables();
        request.data = variables;
        request.method = URLRequestMethod.POST;
        Assert.Same(variables, request.data);
        Assert.Equal("POST", request.method);
        Assert.Null(new URLRequest().url);

        var loader = new URLLoader(new FlashEnvironment());
        Assert.Null(loader.data);
        loader.data = variables;
        Assert.Same(variables, AsOps.Get(loader, "data"));
    }

    // URLVariables は dynamic（原作は 41 種の名前を書く。集計 §3）。文字列からの構築は decode（規則は NetPortTests）。
    [Fact]
    public void URLVariablesは宣言のない名前を実体ごとに持つ()
    {
        var variables = new URLVariables();
        Assert.Same(AsUndefined.Value, AsOps.Get(variables, "mode"));
        AsOps.Set(variables, "mode", "login");
        AsOps.Set(variables, "slot", 2);
        Assert.Equal(("login", 2d), (AsOps.Get(variables, "mode"), AsOps.Get(variables, "slot")));
        Assert.Same(AsUndefined.Value, AsOps.Get(new URLVariables(), "mode"));
        Assert.Equal("1", AsOps.Get(new URLVariables("a=1"), "a"));
        Assert.Same(AsUndefined.Value, AsOps.Get(new URLVariables(""), "a"));
    }

    // AS3 で静的だがプレイヤー単位の状態を持つ型は、環境ごとの実体（FlashEnvironment の同名のプロパティ）。
    [Fact]
    public void 静的な状態の型は環境ごとの実体で持つ()
    {
        var first = new FlashEnvironment();
        var second = new FlashEnvironment();
        Assert.NotSame(first.IME, second.IME);
        Assert.NotSame(first.Capabilities, second.Capabilities);
        Assert.NotSame(first.Stage, second.Stage);
        Assert.Same(first, first.Stage.__as3_environment);
        Assert.Null(first.Assets);
        Assert.Null(first.RandomSeed);
        Assert.Null(first.Timer);
        Assert.Null(first.Trace);
        Assert.Null(first.Save);
        Assert.Null(first.Data);
        Assert.Null(first.Audio);
        Assert.Null(first.Movie);
        Assert.Null(first.UncaughtError);
        Assert.Null(first.Root);
    }
}
