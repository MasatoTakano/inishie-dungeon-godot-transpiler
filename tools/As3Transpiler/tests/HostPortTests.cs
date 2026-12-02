using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Host の SWF の表・ファイルの口・ヘッドレスの台本（plan §3 の契約 1・2）。SWF の表の期待値は、inishie.swf のタグを読んだ出力
// （%TEMP%\opencode\as3t-godot\task1\swf-timeline-values.txt・swf-shapes.txt。2026-12-01）から写した。
public sealed class HostPortTests
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tools/As3Transpiler/frontend/frontend.py"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("作業ルートが見つかりません。");
    });

    // 画像のクラスの代わり（生成物の img_door・img_loading と同じ形: 引数の既定値の寸法で構築し、資産の口が画素を返す）。
    private sealed class img_door : BitmapData
    {
        private img_door(FlashEnvironment environment) : base(environment) { }
        public static img_door __as3_new_img_door(FlashEnvironment environment, int param1 = 160, int param2 = 120)
        {
            var instance = new img_door(environment);
            instance.__as3_construct_BitmapData(param1, param2);
            return instance;
        }
    }

    private static Type? Classes(string name) => name == "img_door" ? typeof(img_door) : null;

    // ---- SWF の表（設計 §2）
    [Fact]
    public void SWFの値は原作のSWFのヘッダーとタグのとおり()
    {
        Assert.Equal((480, 360, 30, 0x222222u, 3_690_372u),
            (SwfMovieInfo.StageWidth, SwfMovieInfo.StageHeight, SwfMovieInfo.FrameRate, SwfMovieInfo.BackgroundRgb, SwfMovieInfo.BytesTotal));
        var main = SwfTimeline.Symbol("Main", Classes)!;
        Assert.Equal((0, 5), (main.Id, main.FrameCount));
        string Describe(TimelineTag tag) => tag switch
        {
            TimelinePlace place => $"置く {place.Depth} {place.Character.GetType().Name}#{place.Character.Id} {place.Name ?? "-"} {place.Matrix.A},{place.Matrix.D} {place.Matrix.TxTwips},{place.Matrix.TyTwips}",
            _ => $"外す {tag.Depth}",
        };
        Assert.Equal(new[]
        {
            "置く 1 TimelineBitmapCharacter#1 - 2.99993896484375,2.99993896484375 0,0",
            "置く 2 TimelineSpriteCharacter#5 loading 1,1 3000,2780",
            "置く 5 TimelineEditTextCharacter#7 load_size 1,1 2040,521",
        }, main.Frames[0].Select(Describe));
        Assert.Equal(new[] { "外す 2" }, main.Frames[1].Select(Describe));
        Assert.Equal(new[] { "外す 1", "外す 5" }, main.Frames[2].Select(Describe));
        Assert.Equal(new[]
        {
            "置く 1 TimelineShapeCharacter#1017 - 1,1 0,0",
            "置く 2 TimelineEditTextCharacter#1018 error_text 1,1 1000,2083",
            "置く 3 TimelineEditTextCharacter#1019 - 1,1 3970,1180",
        }, main.Frames[3].Select(Describe));
        Assert.Equal(new[]
        {
            "外す 1", "外す 2", "外す 3",
            "置く 1 TimelineEditTextCharacter#1020 error_text 1,1 1000,2323",
            "置く 2 TimelineEditTextCharacter#1021 - 1,1 3358,1420",
        }, main.Frames[4].Select(Describe));

        var loading = Assert.IsType<TimelineSpriteCharacter>(((TimelinePlace)main.Frames[0][1]).Character).Symbol;
        Assert.Equal(new[]
        {
            "置く 1 TimelineBitmapCharacter#2 - 1.999969482421875,1.999969482421875 600,260",
            "置く 2 TimelineSpriteCharacter#4 load_bar 0.0113677978515625,1 920,1060",
        }, loading.Frames.Single().Select(Describe));
        var bar = Assert.IsType<TimelineSpriteCharacter>(((TimelinePlace)loading.Frames[0][1]).Character).Symbol;
        var shape = Assert.IsType<TimelineShapeCharacter>(((TimelinePlace)bar.Frames.Single().Single()).Character);
        Assert.Equal((3, new TwipsRect(0, 1760, -80, 40)), (shape.Id, shape.Bounds));
        Assert.Equal(new[] { 0xFFFFFFFFu }, shape.FillColors);
        Assert.Equal(new TimelineShapeRecord[]
        {
            new(TimelineShapeRecordKind.Move, 1760, -80, Fill0: 0, Fill1: 1), new(TimelineShapeRecordKind.Line, 1760, 40),
            new(TimelineShapeRecordKind.Line, 0, 40), new(TimelineShapeRecordKind.Line, 0, -80), new(TimelineShapeRecordKind.Line, 1760, -80),
        }, shape.Records);
        var frame = Assert.IsType<TimelineShapeCharacter>(((TimelinePlace)main.Frames[3][0]).Character);
        Assert.Equal((new TwipsRect(460, 9140, 760, 6440), 18), (frame.Bounds, frame.Records.Count));
        Assert.Equal(new[] { 0xFFFFFFFFu, 0x99000000u }, frame.FillColors);
        Assert.Equal(new TimelineShapeRecord(TimelineShapeRecordKind.Curve, 460, 1123, 460, 760), frame.Records[2]);

        var loadSize = Assert.IsType<TimelineEditTextCharacter>(((TimelinePlace)main.Frames[0][2]).Character);
        Assert.Equal(new TimelineEditTextCharacter(7, new TwipsRect(-40, 5499, -40, 2139), 6, 240, 0xFF0000FF, 0, 40, Html: true, WordWrap: false,
            Multiline: false, ReadOnly: true, NoSelect: false, UseOutlines: false, "<p align=\"left\"></p>"), loadSize);
        var title = Assert.IsType<TimelineEditTextCharacter>(((TimelinePlace)main.Frames[3][2]).Character);
        Assert.Equal(("エラー", 360, 0xFFFF0000u, 2, true), (title.InitialText, title.FontHeightTwips, title.ColorArgb, title.Align, title.UseOutlines));
        Assert.Equal("ランタイムエラー", ((TimelineEditTextCharacter)((TimelinePlace)main.Frames[4][4]).Character).InitialText);
        var errorText = (TimelineEditTextCharacter)((TimelinePlace)main.Frames[3][1]).Character;
        Assert.Equal((new TwipsRect(-40, 7641, -40, 4016), 280, 0xFFFFFFFFu, true, true, (string?)null),
            (errorText.Bounds, errorText.FontHeightTwips, errorText.ColorArgb, errorText.WordWrap, errorText.Multiline, errorText.InitialText));

        var door = SwfTimeline.Symbol("door_mc", Classes)!;
        Assert.Equal(255, door.Id);
        Assert.Equal(new[] { "置く 1 TimelineBitmapCharacter#1 - 2.99993896484375,2.99993896484375 0,0" }, door.Frames.Single().Select(Describe));
        Assert.Null(SwfTimeline.Symbol("MapName", Classes));
    }

    [Fact]
    public void タイムラインの画像は結び付いたクラスの構築で作る()
    {
        var environment = new FlashEnvironment { Assets = new FileAssets(Path.Combine(Root.Value, "ffdec_export/assets"), Classes) };
        var door = Assert.IsType<TimelineBitmapCharacter>(((TimelinePlace)SwfTimeline.Symbol("Main", Classes)!.Frames[0][0]).Character);
        var image = Assert.IsType<img_door>(door.CreateBitmapData(environment));
        Assert.Equal((160, 120, 0xFFB5B2A7u), (image.width, image.height, image.ReadStored(0, 0)));
        // 結び付いたクラスが無ければ、タイムラインの画像を作れない（未実装）。
        Assert.Throws<AsNotImplementedException>(() => door.CreateBitmapData(new FlashEnvironment()));
        var loadingPicture = Assert.IsType<TimelineBitmapCharacter>(((TimelinePlace)((TimelineSpriteCharacter)((TimelinePlace)SwfTimeline.Symbol("Main", Classes)!.Frames[0][1]).Character).Symbol.Frames[0][0]).Character);
        Assert.Throws<AsNotImplementedException>(() => loadingPicture.CreateBitmapData(environment));   // img_loading は Classes に無い
    }

    // ---- 資産の口（ffdec_export/assets。PNG は非乗算で、格納値へは ceil(p×a/255)。Probe の StraightRgbaImage と同じ）
    [Fact]
    public void ファイルの資産の口はPNGを乗算済みの格納値で返しα無しの画像を区別する()
    {
        var assets = new FileAssets(Path.Combine(Root.Value, "ffdec_export/assets"), Classes);
        var door = assets.Bitmap("img_door")!;
        Assert.Equal((160, 120, false, 0xFFB5B2A7u, 0xFF070707u), (door.Width, door.Height, door.SourceHasAlpha, door.PremultipliedArgb[0], door.PremultipliedArgb[60 * 160 + 80]));
        var loading = assets.Bitmap("img_loading")!;
        Assert.Equal((60, 28, true, 0u, 0xFF000000u), (loading.Width, loading.Height, loading.SourceHasAlpha, loading.PremultipliedArgb[0], loading.PremultipliedArgb[3]));
        var yurugushia = assets.Bitmap("img_yurugushia")!;
        Assert.Equal(0xFEE4BD48u, yurugushia.PremultipliedArgb[218 * 600 + 35]);
        Assert.Null(assets.Bitmap("無い"));
        Assert.EndsWith("Snd34.wav", ((HostSound)assets.Sound("Snd34")!).File);
        Assert.Null(assets.Sound("無い"));
        Assert.Equal(5, assets.MovieClip("Main")!.FrameCount);
        Assert.Null(assets.MovieClip("MapName"));
    }

    // ---- データの口・保存の口・音の口
    [Fact]
    public void ファイルのデータの口はURLをルートの下の相対パスとして読みルートの外と無いファイルはnull()
    {
        var data = new FileData(Root.Value);
        Assert.Equal(File.ReadAllBytes(Path.Combine(Root.Value, "data/inishieFirst.xml")), data.Read("data\\inishieFirst.xml"));
        Assert.Equal(File.ReadAllBytes(Path.Combine(Root.Value, "data/inishieMapTown.xml")), data.Read("data/inishieMapTown.xml"));
        Assert.Null(data.Read("data\\無い.xml"));
        Assert.Null(data.Read("..\\..\\x"));
        Assert.Null(data.Read("http://inishie-dungeon.com/inishie.cgi"));
        Assert.Null(data.Read("C:\\Windows\\win.ini"));
    }

    [Fact]
    public void 保存の口はメモリとファイルで名前とパスごとに持つ()
    {
        var memory = new MemorySave();
        Assert.Null(memory.Read("a", "/"));
        memory.Write("a", "/", "x");
        Assert.Equal(("x", (string?)null), (memory.Read("a", "/"), memory.Read("a", "")));

        string directory = Path.Combine(Path.GetTempPath(), "opencode", "as3t-host-save-" + Guid.NewGuid().ToString("N"));
        try
        {
            var files = new FileSave(directory);
            Assert.Null(files.Read("InishieCloneSaveData", "/"));
            files.Write("InishieCloneSaveData", "/", "{\"v\":1}");
            Assert.Equal("{\"v\":1}", new FileSave(directory).Read("InishieCloneSaveData", "/"));
            Assert.Null(files.Read("InishieCloneSaveData", ""));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    // ---- ヘッドレスの台本
    [Fact]
    public void 台本はフレームごとの入力の列でendまで回し止まった所を記録する()
    {
        var script = HeadlessScript.Parse("""
            # コメント
            2 move 10 20
            2 down
            3 up       # 行末のコメント
            3 key 37
            4 keyup 37 0
            4 enter
            4 leave
            4 activate
            4 deactivate
            end 6
            """);
        Assert.Equal(6, script.EndFrame);
        Assert.Equal(new HostInput[] { new PointerMoveInput(10, 20), new PointerButtonInput(true) }, script.InputsAt(2));
        Assert.Equal(new HostInput[] { new PointerButtonInput(false), new KeyInput(true, 37) }, script.InputsAt(3));
        Assert.Equal(new HostInput[] { new KeyInput(false, 37), new PointerPresenceInput(true), new PointerPresenceInput(false), new ActivationInput(true),
            new ActivationInput(false) }, script.InputsAt(4));
        Assert.Empty(script.InputsAt(1));
        Assert.Equal(3, HeadlessScript.Parse("3 down").EndFrame);
        Assert.Throws<FormatException>(() => HeadlessScript.Parse("2 jump"));
        Assert.Throws<FormatException>(() => HeadlessScript.Parse("x down"));
        Assert.Throws<FormatException>(() => HeadlessScript.Parse("0 down"));

        var host = new FlashHost(new FlashHostOptions { Assets = new NoAssets() });
        var doc = (Stepper)host.LoadDocument(typeof(Stepper));
        var log = new List<string>();
        var report = HeadlessRunner.Run(host, script, log: log.Add);
        Assert.Null(report.Stop);
        Assert.Equal(6, report.FramesRun);
        Assert.Equal(new[] { "2 mouseDown (10,20)", "3 mouseUp (10,20)", "3 keyDown 37" }, doc.Seen);

        // 止まる所: 未実装の例外・フレーム・Runtime の位置。以後は回さない。
        doc.FailAt = 8;
        var stopped = HeadlessRunner.Run(host, HeadlessScript.Parse("end 10"), log: log.Add);
        Assert.Equal(8, stopped.FramesRun);
        Assert.Equal((8, "Runtime の未実装（AsNotImplementedException）"), (stopped.Stop!.Frame, stopped.Stop.Kind));
        Assert.Contains("Stepper の試しの未実装", stopped.Stop.Message);
        Assert.Contains(log, line => line.Contains("[止]") && line.Contains("F8"));
    }

    // キーの行は key keyCode [charCode] [alt] [ctrl] [shift]（keyup も同じ。修飾の旗は語があれば真: plan「実機プレイで B10 まで」§3）。
    // 原作は Main.as:458 で altKey を読む。
    [Fact]
    public void 台本のキーの行は修飾の旗の語を読む()
    {
        var script = HeadlessScript.Parse("""
            1 key 38 alt
            1 key 38 0 ctrl shift
            1 keyup 18 alt ctrl shift
            1 key 65 97
            1 keyup 0 shift alt
            """);
        Assert.Equal(new HostInput[]
        {
            new KeyInput(true, 38, 0, true, false, false),
            new KeyInput(true, 38, 0, false, true, true),
            new KeyInput(false, 18, 0, true, true, true),
            new KeyInput(true, 65, 97),
            new KeyInput(false, 0, 0, true, false, true),
        }, script.InputsAt(1));
        Assert.Throws<FormatException>(() => HeadlessScript.Parse("1 key 38 meta"));
        Assert.Throws<FormatException>(() => HeadlessScript.Parse("1 key 38 alt 0"));
        Assert.Throws<FormatException>(() => HeadlessScript.Parse("1 key 38 0 0"));
        Assert.Throws<FormatException>(() => HeadlessScript.Parse("1 keyup alt"));
        Assert.Throws<FormatException>(() => HeadlessScript.Parse("1 key"));
    }

    // クリップボードの行は clipboard [中身]（中身は UTF-8 の百分率の符号。空なら語を書かない: plan「実機プレイで B10 まで」§3・Task 6）。
    [Fact]
    public void 台本のクリップボードの行は百分率の符号を読む()
    {
        Assert.Equal(new HostInput[] { new ClipboardInput(""), new ClipboardInput("A b") }, HeadlessScript.Parse("2 clipboard\n2 clipboard %41%20b").InputsAt(2));
        Assert.Throws<FormatException>(() => HeadlessScript.Parse("2 clipboard a b"));
    }

    // Host の入力の配送で投げた例外（AS3 の外）も、位置の行に Host のフレームを書く（遊びの記録 20261202-154213 の F234 は、Host の
    // TypeIntoFocus が投げた未実装で、原作の位置と Runtime の位置の両方が空だった）。
    [Fact]
    public void 止まりの位置はHostのフレームも書く()
    {
        var host = new FlashHost(new FlashHostOptions());
        var exception = Assert.Throws<ArgumentException>(() => host.RunFrame([new UnknownInput()]));
        var stop = HeadlessRunner.Describe(1, exception);
        Assert.Empty(stop.As3Frames);
        Assert.StartsWith("FlashHost.Deliver FlashHost.cs:", stop.RuntimeFrames[0]);
    }

    private sealed record UnknownInput : HostInput;

    // リスナーの中の AS3 の Error は止まらずに記録される（設計 §4.1）ので、台本の記録に、止まりと同じく原作の位置と Runtime の位置を書く
    // （Task 6: 次に直す所を記録から決めるため）。
    [Fact]
    public void 台本の記録は捕まえられなかったAS3のErrorの位置を書く()
    {
        var host = new FlashHost(new FlashHostOptions { Assets = new NoAssets() });
        var doc = (Stepper)host.LoadDocument(typeof(Stepper));
        doc.ErrorAt = 2;
        var log = new List<string>();
        var report = HeadlessRunner.Run(host, HeadlessScript.Parse("end 2"), log: log.Add);
        Assert.Null(report.Stop);
        var error = Assert.Single(report.UncaughtErrors);
        Assert.Equal(1034, error.Error.errorID);
        int at = log.FindIndex(line => line.StartsWith("[AS3 の Error] F2 ", StringComparison.Ordinal));
        Assert.True(at >= 0, string.Join(" / ", log));
        Assert.StartsWith("      原作の位置（内→外）:", log[at + 1]);
        Assert.StartsWith("      Runtime の位置:", log[at + 2]);
        Assert.Contains("AsFunction", log[at + 2]);
    }

    // 生成物の null の受け手への呼出し（C# の NullReferenceException を TypeError #1009 に包む）でも、位置は投げた所の原作の行を指す
    // （包んだ AsError は投げていないのでスタックトレースを持たない。遊びの記録 20261202-131339 の F565 で位置が空だった）。
    [Fact]
    public void 台本の記録はnullの受け手のTypeErrorの位置を投げた所の原作の行で書く()
    {
        var host = new FlashHost(new FlashHostOptions());
        host.Environment.Stage.addEventListener(Event.ENTER_FRAME, NullReceiverProbe.Listener());
        var log = new List<string>();
        var report = HeadlessRunner.Run(host, HeadlessScript.Parse("end 1"), log: log.Add);
        var error = Assert.Single(report.UncaughtErrors);
        Assert.Equal(("TypeError", 1009), (error.Error.name, error.Error.errorID));
        int at = log.FindIndex(line => line.StartsWith("[AS3 の Error] F1 ", StringComparison.Ordinal));
        Assert.True(at >= 0, string.Join(" / ", log));
        Assert.Equal($"      原作の位置（内→外）: {NullReceiverProbe.As3Frames}", log[at + 1]);
        Assert.StartsWith("      Runtime の位置: AsString.substr AsString.cs:", log[at + 2]);
    }

    private sealed class NoAssets : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => null;
        public object? Sound(string className) => null;
        public TimelineSymbol? MovieClip(string className) => null;
    }

    private sealed class Stepper : MovieClip
    {
        public readonly List<string> Seen = new();
        public int FailAt;
        public int ErrorAt;

        private Stepper(FlashEnvironment environment) : base(environment) { }

        private void __as3_construct_Stepper()
        {
            __as3_construct_MovieClip();
            // フレームの番号は getTimer（int(フレーム × 1000 / 30)）から戻す。
            int Frame() => (AsGlobal.getTimer(__as3_environment) * 30 + 999) / 1000;
            AsFunction Record(string prefix) => new((_, arguments) =>
            {
                var e = (Event)arguments[0]!;
                Seen.Add(e is KeyboardEvent key ? $"{Frame()} {e.type} {key.keyCode}" : $"{Frame()} {e.type} ({stage!.mouseX},{stage.mouseY})");
                return AsUndefined.Value;
            });
            stage!.addEventListener(MouseEvent.MOUSE_DOWN, Record("down"));
            stage.addEventListener(MouseEvent.MOUSE_UP, Record("up"));
            stage.addEventListener(KeyboardEvent.KEY_DOWN, Record("key"));
            stage.addEventListener(Event.ENTER_FRAME, new AsFunction((_, _) =>
            {
                if (FailAt != 0 && Frame() >= FailAt)
                    throw new AsNotImplementedException("Stepper の試しの未実装");
                if (ErrorAt != 0 && Frame() == ErrorAt)
                    throw new AsTypeError("Error #1034: Stepper の試しの誤り", 1034);
                return AsUndefined.Value;
            }));
        }
    }
}
