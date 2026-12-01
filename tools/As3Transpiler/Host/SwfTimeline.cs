using As3Transpiler.Runtime;

namespace As3Transpiler.Host;

// 原作の SWF（inishie.swf。リポジトリでは追跡していない）の、Host が使う値（Godot での起動の設計 §2）。ヘッダー: CWS・SWF 13、
// ステージ 0〜9600 × 0〜7200 twips、フレームレート 30（8.8 の 7680）、5 フレーム。SetBackgroundColor 222222。ファイルの大きさ 3,690,372 バイト。
public static class SwfMovieInfo
{
    public const int StageWidth = 480;
    public const int StageHeight = 360;
    public const int FrameRate = 30;
    public const uint BackgroundRgb = 0x222222;
    public const uint BytesTotal = 3_690_372;

    // 起動の引数（FlashVars）は無い（ブラウザーの外で動かす。原作の firstSet は log・myid を読んで、無ければ既定の値: Main.as:247-275）。
    public static FlashMovie Movie { get; } = new(BytesTotal, new Dictionary<string, string>());
}

// 原作の SWF のタイムラインの値（主タイムライン〔SymbolClass 0 = Main〕と、中身のある DefineSprite 3 つ〔4・5・255 = door_mc〕）。
// 2026-12-01 Task 1 に、inishie.swf のタグを読んで書いた（道具 %TEMP%\opencode\as3t-godot\task1\tools\
// swf_timeline_values.py・swf_shapes.py、出力 …\task1\swf-timeline-values.txt・swf-shapes.txt。追跡しない）。PlaceObject はどれも新しく
// 置く形（move なし・色の変換なし・clip depth なし）。行列の拡大は SWF の 16.16 の値 ÷ 65536。
// 画像のキャラクター（DefineBitsLossless の 1 = img_door・2 = img_loading）は、結び付いたクラス（BitmapData の派生。生成物）を classes で引き、
// その構築（引数の既定値の寸法。資産の口が画素を返す）で作る。クラスが無ければ未実装。
public static class SwfTimeline
{
    // クラス名からタイムラインのシンボル（主タイムラインは "Main"）。表に無いクラスは null（空の 1 フレームのタイムラインになる。
    // 原作の MovieClip の派生のうち、中身のあるシンボルは door_mc だけ）。
    public static TimelineSymbol? Symbol(string className, Func<string, Type?> classes) => className switch
    {
        "Main" => Main(classes),
        "door_mc" => Door(classes),
        _ => null,
    };

    private static TimelineMatrix Move(int txTwips, int tyTwips) => new(1, 0, 0, 1, txTwips, tyTwips);
    private static TimelineMatrix Scale(int a16, int d16, int txTwips, int tyTwips) => new(a16 / 65536d, 0, 0, d16 / 65536d, txTwips, tyTwips);

    private static TimelineBitmapCharacter Bitmap(int id, string className, Func<string, Type?> classes) => new(id, className, environment =>
    {
        var type = classes(className) ?? throw new AsNotImplementedException($"タイムラインの画像のクラスが無い: {className}");
        return (BitmapData)AsOps.Construct(AsClass.Of(type), environment)!;
    });

    // 主タイムライン（Main。5 フレーム）。
    private static TimelineSymbol Main(Func<string, Type?> classes)
    {
        var door = Bitmap(1, "img_door", classes);
        return new TimelineSymbol(0,
        [
            [
                new TimelinePlace(1, door, null, Scale(196604, 196604, 0, 0)),
                new TimelinePlace(2, new TimelineSpriteCharacter(5, Loading(classes)), "loading", Move(3000, 2780)),
                new TimelinePlace(5, LoadSize, "load_size", Move(2040, 521)),
            ],
            [new TimelineRemove(2)],
            [new TimelineRemove(1), new TimelineRemove(5)],
            [
                new TimelinePlace(1, ErrorFrame, null, Move(0, 0)),
                new TimelinePlace(2, ErrorText(1018), "error_text", Move(1000, 2083)),
                new TimelinePlace(3, Heading(1019, new TwipsRect(-40, 1701, -40, 400), 0xFFFF0000, align: 2, wordWrap: false, useOutlines: true, "エラー"), null,
                    Move(3970, 1180)),
            ],
            [
                new TimelineRemove(1), new TimelineRemove(2), new TimelineRemove(3),
                new TimelinePlace(1, ErrorText(1020), "error_text", Move(1000, 2323)),
                new TimelinePlace(2, Heading(1021, new TwipsRect(-40, 2924, -40, 400), 0xFFFFFFFF, align: 0, wordWrap: true, useOutlines: false, "ランタイムエラー"),
                    null, Move(3358, 1420)),
            ],
        ]);
    }

    // DefineSprite 5（主タイムラインの `loading`）: 読込みの絵（img_loading）と、バー（DefineSprite 4・名前 load_bar）。
    private static TimelineSymbol Loading(Func<string, Type?> classes) => new(5,
    [[
        new TimelinePlace(1, Bitmap(2, "img_loading", classes), null, Scale(131070, 131070, 600, 260)),
        new TimelinePlace(2, new TimelineSpriteCharacter(4, LoadBar), "load_bar", Scale(745, 65536, 920, 1060)),
    ]]);

    // DefineShape 3: 白の矩形（0,-80）〜（1760,40）twips。
    private static readonly TimelineShapeCharacter BarShape = new(3, new TwipsRect(0, 1760, -80, 40), [0xFFFFFFFF],
    [
        new(TimelineShapeRecordKind.Move, 1760, -80, Fill0: 0, Fill1: 1),
        new(TimelineShapeRecordKind.Line, 1760, 40),
        new(TimelineShapeRecordKind.Line, 0, 40),
        new(TimelineShapeRecordKind.Line, 0, -80),
        new(TimelineShapeRecordKind.Line, 1760, -80),
    ]);

    // DefineSprite 4（読込みのバー）: DefineShape 3 を 1 つ（静的な初期化は宣言の順なので、BarShape の後に置く）。
    private static readonly TimelineSymbol LoadBar = new(4, [[new TimelinePlace(1, BarShape, null, Move(0, 0))]]);

    // DefineShape3 1017（エラーの枠）: 白の角の丸い枠（塗り 1）と、内側の半透明の黒（塗り 2 = 0x99 の黒）。
    private static readonly TimelineShapeCharacter ErrorFrame = new(1017, new TwipsRect(460, 9140, 760, 6440), [0xFFFFFFFF, 0x99000000],
    [
        new(TimelineShapeRecordKind.Move, 8777, 760, Fill0: 1, Fill1: 0),
        new(TimelineShapeRecordKind.Line, 823, 760),
        new(TimelineShapeRecordKind.Curve, 460, 1123, 460, 760),
        new(TimelineShapeRecordKind.Line, 460, 6077),
        new(TimelineShapeRecordKind.Curve, 823, 6440, 460, 6440),
        new(TimelineShapeRecordKind.Line, 8777, 6440),
        new(TimelineShapeRecordKind.Curve, 9140, 6077, 9140, 6440),
        new(TimelineShapeRecordKind.Line, 9140, 1123),
        new(TimelineShapeRecordKind.Curve, 8777, 760, 9140, 760),
        new(TimelineShapeRecordKind.Move, 9060, 1123, Fill0: 1, Fill1: 2),
        new(TimelineShapeRecordKind.Line, 9060, 6077),
        new(TimelineShapeRecordKind.Curve, 8777, 6360, 9060, 6360),
        new(TimelineShapeRecordKind.Line, 823, 6360),
        new(TimelineShapeRecordKind.Curve, 540, 6077, 540, 6360),
        new(TimelineShapeRecordKind.Line, 540, 1123),
        new(TimelineShapeRecordKind.Curve, 823, 840, 540, 840),
        new(TimelineShapeRecordKind.Line, 8777, 840),
        new(TimelineShapeRecordKind.Curve, 9060, 1123, 9060, 840),
    ]);

    // DefineEditText 7（`load_size`）: フォント 6（DefineFont3「ＭＳ ゴシック」）・12px・青・HTML の空の段落。
    private static readonly TimelineEditTextCharacter LoadSize = new(7, new TwipsRect(-40, 5499, -40, 2139), 6, 240, 0xFF0000FF, 0, 40,
        Html: true, WordWrap: false, Multiline: false, ReadOnly: true, NoSelect: false, UseOutlines: false, "<p align=\"left\"></p>");

    // DefineEditText 1018・1020（`error_text`）: 14px・白・折り返し・複数行・初期テキストなし。
    private static TimelineEditTextCharacter ErrorText(int id) => new(id, new TwipsRect(-40, 7641, -40, 4016), 6, 280, 0xFFFFFFFF, 0, 40,
        Html: false, WordWrap: true, Multiline: true, ReadOnly: true, NoSelect: false, UseOutlines: false, null);

    // DefineEditText 1019・1021（エラーの見出し）: 18px・選べない。
    private static TimelineEditTextCharacter Heading(int id, TwipsRect bounds, uint color, int align, bool wordWrap, bool useOutlines, string text) =>
        new(id, bounds, 6, 360, color, align, 40, Html: false, WordWrap: wordWrap, Multiline: wordWrap, ReadOnly: true, NoSelect: true, UseOutlines: useOutlines,
            text);

    // DefineSprite 255（door_mc）: img_door を 1 つ（主タイムラインのフレーム 1 の深さ 1 と同じ行列）。
    private static TimelineSymbol Door(Func<string, Type?> classes) =>
        new(255, [[new TimelinePlace(1, Bitmap(1, "img_door", classes), null, Scale(196604, 196604, 0, 0))]]);
}
