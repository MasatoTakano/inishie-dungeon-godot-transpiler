using System.Reflection;
using As3Transpiler.Probe;
using As3Transpiler.Runtime;
using As3Transpiler.Translation;
using Xunit;

namespace As3Transpiler.Tests;

// 検証ホスト（Probe）のテストが共有する生成物・合成素材・観測の補助・期待値。
// 期待値（座標列・画素・指紋）は、原作の式（WindowBase.as・CloseButton.as・Images.as:84-86）と経路調査§4 の格納規則
// （twips の trunc(v*20)/20、乗算済み格納、blend_over、round_half_even・ToInt32）を tests 外の一時 Python で別実装して計算した
// （C# の Runtime・ホスト・現行 WindowFrame からは作らない）。合成素材は同じ式を Python と下記の C# で作る。
internal static class WindowProbeFixture
{
    // 原作3クラスの生成物: 原文を fresh に解析（GeneratorCorpus と同じ1回の frontend の起動）→ 生成 → メモリ上でコンパイルする。
    // 生成器へは Probe のアセンブリを Runtime より先に渡し、3クラスが参照する PlayScreen を Probe の代わりの型で解決する
    // （ほかの外部 API は Runtime そのもの。Sprite も Runtime の型）。生成物は追跡しない（設計 2026-11-30 §4.1）。
    public static readonly string[] Originals = { "Effect.as", "CloseButton.as", "WindowBase.as" };

    public static readonly Lazy<IReadOnlyList<FileResult>> Generated = new(() =>
        new Translator(typeof(WindowProbe).Assembly, typeof(AsOps).Assembly).TranslateSet(Originals.Select(key => GeneratorCorpus.Asts.Value[key]).ToArray()));

    private static readonly Lazy<Assembly> Compiled = new(() =>
    {
        var failed = Generated.Value.Where(r => !r.Success).SelectMany(r => r.Diagnostics).ToArray();
        if (failed.Length > 0) throw new InvalidOperationException("生成に失敗しました:\n" + string.Join("\n", failed.Select(d => d.ToString())));
        return GenerationTests.CompileSet(Generated.Value.Select(r => r.Code!), noWarnings: true);
    });

    // 生成物のクラスの値（WindowBase・CloseButton・Effect）。
    public static AsClass Class(string name) => AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated." + name, throwOnError: true)!);

    // 窓背景（100×80）: 四隅の12画素は α=0（非乗算の色 (255,0,255)。格納で色を失う）、他は α=255・(40+2x, 3y, 200−x)。
    private static readonly HashSet<(int, int)> Corners = new()
    {
        (0, 0), (1, 0), (0, 1), (99, 0), (98, 0), (99, 1), (0, 79), (1, 79), (0, 78), (99, 79), (98, 79), (99, 78),
    };

    public static StraightRgbaImage Background() =>
        Image(100, 80, (x, y) => Corners.Contains((x, y)) ? (255, 0, 255, 0) : (40 + 2 * x, 3 * y, 200 - x, 255));

    // effect の生画像（116×90）: ×3状態の原寸範囲 x=88..114・y=80..88（3倍で sourceRect 264/291/318・240・27×27）。
    // 通常 x=88..96 は (0x30,0x60,0x90)（ただし (88,80) は α=0、(92,84) は (185,185,185) α=155）、hover x=97..105 は (0x60,0x90,0x30)、
    // 押下 x=106..114 は (0x90,0x30,0x60)。他は α=0 の (10,20,30)。
    public static StraightRgbaImage Effect() => Image(116, 90, (x, y) =>
    {
        if (y is >= 80 and <= 88)
        {
            if (x is >= 88 and <= 96)
                return (x, y) == (88, 80) ? (255, 255, 255, 0) : (x, y) == (92, 84) ? (185, 185, 185, 155) : (0x30, 0x60, 0x90, 255);
            if (x is >= 97 and <= 105) return (0x60, 0x90, 0x30, 255);
            if (x is >= 106 and <= 114) return (0x90, 0x30, 0x60, 255);
        }
        return (10, 20, 30, 0);
    });

    // myFont.TextBmp が返す固定文字画像（31×20、透過。FontClass.as:120-170 の戻りは高さ20の透過画像）:
    // (0,0) は (200,100,50) α=155、x=1..29・y=2..17 は (0xF0,0xE0,0xD0) α=255、他は α=0 の (1,2,3)。
    public static StraightRgbaImage Text() => Image(31, 20, (x, y) =>
        (x, y) == (0, 0) ? (200, 100, 50, 155) : x is >= 1 and <= 29 && y is >= 2 and <= 17 ? (0xF0, 0xE0, 0xD0, 255) : (1, 2, 3, 0));

    public static StraightRgbaImage Image(int width, int height, Func<int, int, (int R, int G, int B, int A)> pixel)
    {
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var (r, g, b, a) = pixel(x, y);
                int i = (y * width + x) * 4;
                (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = ((byte)r, (byte)g, (byte)b, (byte)a);
            }
        return new StraightRgbaImage(width, height, rgba);
    }

    // 親は、既定が PlayScreen の代わりの型（Probe）。別親は parent で渡す。
    public static WindowProbe NewProbe(Func<FlashEnvironment, BitmapData, StraightRgbaImage?, ProbeParent>? parent = null, string title = "") =>
        new(new WindowProbeOptions
        {
            Background = Background(),
            Effect = Effect(),
            Title = title,
            TitleText = Text(),
            WindowClass = Class("WindowBase"),
            NewParent = parent ?? ((environment, effect, text) => new As3Transpiler.Generated.PlayScreen(environment, effect, text)),
        });

    // 開き移動（経路調査§3.1）: 生成の回の後、y += (ty−y)*0.2+1 を twips 格納し y > ty−2 で ty へ吸着。17回目で 60、18回目は静止。
    // 3回目以降は twips 格納で式の値から変わる（例 3回目 −91.16 → −91.15、7回目 1.08 → 1.05、17回目 58.08 → 58.05 → 吸着 60）。
    public static readonly double[] OpenY =
        { -179, -130.2, -91.15, -59.9, -34.9, -14.9, 1.05, 13.8, 24, 32.2, 38.75, 44, 48.2, 51.55, 54.2, 56.35, 60, 60 };
    public static readonly int[] OpenYY = { -179, -130, -91, -59, -34, -14, 1, 13, 24, 32, 38, 44, 48, 51, 54, 56, 60, 60 };

    // 閉鎖（経路調査§3.1）: 閉鎖成立の回は y=60 を保持し、以後 closeMove で ty=−280、y += (ty−y)*0.1−6、y < ty+2 で吸着。
    // 18回目に −279.835 → −279.8 → 吸着 −280 を描画して true、19回目は前回の yy==ty で描画せず false。
    public static readonly double[] CloseY =
        { 20, -16, -48.4, -77.55, -103.75, -127.35, -148.6, -167.7, -184.9, -200.4, -214.35, -226.9, -238.2, -248.35, -257.5, -265.75, -273.15, -280 };
    public static readonly int[] CloseYY =
        { 20, -16, -48, -77, -103, -127, -148, -167, -184, -200, -214, -226, -238, -248, -257, -265, -273, -280 };

    // 画像の指紋（BitmapData.Fingerprint と同じ定義を Python で計算）。
    public const string EffectFingerprint = "b5cbf3649b561a45039b6cfe783135f33f4cfe4f00e2b720e53adb790065d830";
    public const string NoTitleWindowFingerprint = "e47d1203a4d420d5ee7c28ea17996324ac2542370b8638224e09f984a72f6303";
    // 親 img: 背景色の塗り → 窓 (90,yy) → ×（rect_x）の順。
    public const string FirstUpdateScreenFingerprint = "90e630e9b03d52925660ae07a9edffaa2be31dc7d1b89730487d975db70692dd";
    public const string StaticNormalScreenFingerprint = "4d7deffb8575e90b07efb2c0f915f32ade13865f919dea78650b749a3ffef8bd";
    public const string StaticHoverScreenFingerprint = "f644e3f0f69b5b916db37afedd8d14de820cb3d0563ce1b739e0c04c390b6102";
    public const string StaticPressedScreenFingerprint = "6914f21837b23845933390e1af9fbaf8f1b2a8d488893676063a5858cba5fc71";

    // 生成（frame 1）と開き移動・静止（frame 2..19）を駆動する。ポインタは stage (0,0)・非押下（×の外）。
    public static (WindowView Window, ProbeFrame Last) OpenStatic(WindowProbe probe)
    {
        probe.RequestWindow();
        probe.RunFrame();
        var window = View(probe.Window!);
        ProbeFrame last = null!;
        for (int i = 0; i < OpenY.Length; i++) last = probe.RunFrame();
        Assert.Equal((60d, 60, 60), (window.y, window.yy, window.ty));
        return (window, last);
    }

    // サンプル（stage 座標・ms_flag）ごとに1フレーム駆動する。
    public static List<ProbeFrame> Run(WindowProbe probe, params (int X, int Y, bool Down)[] samples)
    {
        var frames = new List<ProbeFrame>();
        foreach (var (x, y, down) in samples)
        {
            probe.SetStageMouse(x, y);
            probe.MsFlag = down;
            frames.Add(probe.RunFrame());
        }
        return frames;
    }

    // ---- 記録の期待値 ----

    // フレーム先頭（PlayScreen.as:1289-1292）→ 背景色の塗り（ホスト独自。マップ描画 :1469/:1489 の位置）→ PC 転記（PlayerChara.as:62-63）
    // → button_flag=true（PlayScreen.as:1647）→ 先行UIの over 集約（:2151 の位置）。
    public static IEnumerable<FlashRecord> Head(WindowProbe probe, int frame, int x, int y, bool down, bool preceding = false) => new FlashRecord[]
    {
        new FrameBegan(frame),
        new InputCaptured(x, y, down),
        new FillRectCall(probe.Parent.img.Id, new RectangleValue(0, 0, 480, 360), WindowProbeOptions.DefaultBackdropColor),
        new PcInputTransferred(x, y),
        new ButtonFlagWritten(true),
        new OverAggregated(OverSource.PrecedingUi, preceding, preceding),
    };

    // 未閉鎖の更新（WindowBase.as:102-123）: 窓を (90,yy) へ描いてから ×（xx+261, yy+9）を描き、継続の true。
    public static IEnumerable<FlashRecord> Update(WindowProbe probe, WindowView window, int serial, int yy, int rectX, bool windowOver, bool preceding = false) =>
        new FlashRecord[]
        {
            new MoveBaseCalled(serial),
            WindowDraw(probe, window, yy),
            ButtonDraw(probe, rectX, yy + 9),
            new MoveBaseReturned(serial, true),
            new OverAggregated(OverSource.Window, windowOver, preceding || windowOver),
        };

    // フレーム末尾: over なら button_flag=false（PlayScreen.as:2196-2199）、最後にカーソル（:2212-2220）。
    public static IEnumerable<FlashRecord> Tail(int frame, bool over) => over
        ? new FlashRecord[] { new ButtonFlagWritten(false), new CursorWrite(MouseCursor.BUTTON), new FrameEnded(frame) }
        : new FlashRecord[] { new CursorWrite(MouseCursor.AUTO), new FrameEnded(frame) };

    public static CopyPixelsCall WindowDraw(WindowProbe probe, WindowView window, int yy) =>
        new(probe.Parent.img.Id, WindowImage(window).Id, new RectangleValue(0, 0, 300, 240), new PointValue(90, yy), null, null, false);

    public static CopyPixelsCall ButtonDraw(WindowProbe probe, int rectX, int yy) =>
        new(probe.Parent.img.Id, probe.Parent.Main.imgs.effect.Id, new RectangleValue(rectX, 240, 27, 27), new PointValue(351, yy), null, null, false);

    // フレームで描いた ×の sourceRect の x（描いていなければ null）。
    public static int? ButtonRect(WindowProbe probe, ProbeFrame frame) =>
        frame.Records.OfType<CopyPixelsCall>().Where(c => c.Source == probe.Parent.Main.imgs.effect.Id).Select(c => (int?)(int)c.SourceRect.X).SingleOrDefault();

    // ---- 生成物の観測（生成物の型はテストのコンパイルの時点に無いので、反射で読み書きする。押離判定・移動・描画は呼び出さない） ----

    public static WindowView View(object window) => new(window);
    public static ButtonView Button(WindowView window) => new(Get(window, "closeBtn")!);
    public static BitmapData WindowImage(WindowView window) => (BitmapData)Get(window, "window_img")!;

    // CloseButton の内部受付状態（private の mouse_flag・down_flag・click_flag）。
    public static (bool Mouse, bool Down, bool Click) Flags(ButtonView button) =>
        ((bool)Get(button, "mouse_flag")!, (bool)Get(button, "down_flag")!, (bool)Get(button, "click_flag")!);

    // 親だけで構築した単独の閉じるボタン（CloseButton.as:16-26。x/y は窓が与える位置の代わりに直接設定する）。
    public static ButtonView NewButton(WindowProbe probe, double x, double y) =>
        new(AsOps.Construct(Class("CloseButton"), probe.Environment, probe.Parent)!) { x = x, y = y };

    public static object? Get(object target, string name) => FieldOf(Unwrap(target), name).GetValue(Unwrap(target));
    public static void Set(object target, string name, object? value) => FieldOf(Unwrap(target), name).SetValue(Unwrap(target), value);

    // 生成物のメソッド（private を含む）を、宣言した型まで継承の鎖をたどって呼ぶ。
    public static object? Call(object target, string name, params object?[] args)
    {
        target = Unwrap(target);
        for (var type = target.GetType(); type != null; type = type.BaseType)
            if (type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } method)
                return method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, args, null);
        throw new MissingMethodException(target.GetType().Name, name);
    }

    private static object Unwrap(object target) => target is GeneratedView view ? view.Target : target;

    private static FieldInfo FieldOf(object target, string name)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
            if (type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } field)
                return field;
        throw new MissingFieldException(target.GetType().Name, name);
    }
}

// 生成物の実体の、型付きの読み書き（テストの式を原作のメンバーの名前のまま書くため）。x・y は Runtime の Sprite のプロパティ、
// ほかは生成物のフィールド（宣言型のまま）。
internal abstract class GeneratedView(object target)
{
    public object Target { get; } = target;
    public double x { get => ((Sprite)Target).x; set => ((Sprite)Target).x = value; }
    public double y { get => ((Sprite)Target).y; set => ((Sprite)Target).y = value; }
    public int xx => Field<int>("xx");
    public int yy { get => Field<int>("yy"); set => WindowProbeFixture.Set(Target, "yy", value); }
    public bool over_flag => Field<bool>("over_flag");
    protected T Field<T>(string name) => (T)WindowProbeFixture.Get(Target, name)!;
}

internal sealed class WindowView(object target) : GeneratedView(target)
{
    public int tx => Field<int>("tx");
    public int ty { get => Field<int>("ty"); set => WindowProbeFixture.Set(Target, "ty", value); }
    public bool close_flag { get => Field<bool>("close_flag"); set => WindowProbeFixture.Set(Target, "close_flag", value); }
    public bool close_btn_flag { get => Field<bool>("close_btn_flag"); set => WindowProbeFixture.Set(Target, "close_btn_flag", value); }
    public bool active_flag => Field<bool>("active_flag");
    public BitmapData? tmp_head => (BitmapData?)WindowProbeFixture.Get(Target, "tmp_head");
}

internal sealed class ButtonView(object target) : GeneratedView(target)
{
    public int rect_x => Field<int>("rect_x");
    public int rect_y { get => Field<int>("rect_y"); set => WindowProbeFixture.Set(Target, "rect_y", value); }
    public int rect_width => Field<int>("rect_width");
    public int rect_height => Field<int>("rect_height");
    public BitmapData img => Field<BitmapData>("img");
    public bool moveAction() => (bool)WindowProbeFixture.Call(Target, "moveAction")!;
    public object? reSet(int param1, int param2) => WindowProbeFixture.Call(Target, "reSet", param1, param2);
}

// PlayScreen と同じ単純名の、別のクラス（クラスの値は型ごとなので、PlayScreen ではない）。
internal static class SameName
{
    public sealed class PlayScreen(FlashEnvironment environment, BitmapData effect, StraightRgbaImage? titleText) : ProbeParent(environment, effect, titleText);
}
