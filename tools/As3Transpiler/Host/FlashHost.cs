using System.Reflection;
using As3Transpiler.Runtime;

namespace As3Transpiler.Host;

// Host の設定（plan §3 の契約 1・2）。口は FlashEnvironment の同じ名前の口へそのまま入れる。
public sealed class FlashHostOptions
{
    // Math.random の種（R4: Godot は起動の時刻、テストは固定。0 は Runtime の部分の印）。
    public uint RandomSeed { get; init; } = 1;
    // 起動の時刻（1970-01-01 UTC からのミリ秒）。今の時刻の口（new Date()）は、これ + getTimer。null なら口を置かない（new Date() は未実装で
    // 止まる）。Godot は起動の時刻を遊びの記録に書き、Host/Run は再生でその値を受け取る（--start-time）。
    public double? StartTime { get; init; }
    // 時間帯（FlashEnvironment.TimeZone。Date の地方時の読み: 墓の文の時刻）。既定はその機械の時間帯。
    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Local;
    public IFlashAssets? Assets { get; init; }
    public IFlashSave? Save { get; init; }
    public IFlashData? Data { get; init; }
    // 通信の口（FlashEnvironment.Net にも置く。着いた応答は RunFrame の Idle の段で配る）。
    public IHostNet? Net { get; init; }
    public IFlashAudio? Audio { get; init; }
    // SWF の値（大きさ・起動の引数・フレームレート・ステージ）。既定は原作の SWF（SwfMovieInfo）。
    public FlashMovie Movie { get; init; } = SwfMovieInfo.Movie;
    public int FrameRate { get; init; } = SwfMovieInfo.FrameRate;
    public int StageWidth { get; init; } = SwfMovieInfo.StageWidth;
    public int StageHeight { get; init; } = SwfMovieInfo.StageHeight;
    public uint BackgroundRgb { get; init; } = SwfMovieInfo.BackgroundRgb;
    // 記録（FlashRecord）を残して、フレームごとに FrameResult.Records へ渡すか。既定は残さない（設計 §4.1「記録」）。
    public bool KeepRecords { get; init; }
    // trace の出力先（FrameResult.Traces にも入る）。
    public Action<string>? Trace { get; init; }
    // 入力欄の Copy・Cut がクリップボードを書いたとき（FlashEnvironment.ClipboardWritten。GodotHost が OS のクリップボードへ写す）。
    public Action<string>? ClipboardWritten { get; init; }
    // navigateToURL が渡す URL（FlashEnvironment.NavigateToUrl。Host/Run はログに書き、GodotHost は OS のブラウザで開く）。
    public Action<string>? NavigateToUrl { get; init; }
    // 描画の記録の口（FlashEnvironment.DrawRecorder。表示の補間 DisplayInterpolation。無ければ渡さない）。
    public IFlashDrawRecorder? DrawRecorder { get; init; }
}

// 1 フレームの結果。
public sealed record FrameResult(int Frame, IReadOnlyList<FlashUncaughtError> UncaughtErrors, IReadOnlyList<string> Traces, IReadOnlyList<FlashRecord> Records);

// Flash Player の役（Godot での起動の設計 §3・§4.1。plan §3 の契約 1）。文書クラスの割当て・フレームの進行（Idle の段の入力と非同期の完了 →
// Runtime の FrameLifecycle の 4 つの段 → 音の更新）・画面の合成。Godot のホストとヘッドレスの台本が同じものを使う。
// RunFrame の中で、Runtime の未実装（AsNotImplementedException）と AS3 でない例外が出たら、そのまま外へ出して止まる（以後の RunFrame は
// InvalidOperationException）。AS3 の Error は、Runtime が捕まえて UncaughtErrors へ記録し、フレームを続ける。
public sealed class FlashHost
{
    private readonly FlashHostOptions _options;
    private readonly List<FlashUncaughtError> _allErrors = new();
    private List<FlashUncaughtError> _frameErrors = new();
    private List<string> _frameTraces = new();

    public FlashHost(FlashHostOptions options)
    {
        _options = options;
        Environment = new FlashEnvironment
        {
            RandomSeed = options.RandomSeed,
            Assets = options.Assets,
            Save = options.Save,
            Data = options.Data,
            Net = options.Net,
            Audio = options.Audio,
            Movie = options.Movie,
            RecordsEnabled = options.KeepRecords,
            ClipboardWritten = options.ClipboardWritten,
            NavigateToUrl = options.NavigateToUrl,
            DrawRecorder = options.DrawRecorder,
            TimeZone = options.TimeZone,
        };
        // getTimer はフレームから（R4: int(フレーム × 1000 / フレームレート)）。
        Environment.Timer = () => (int)(Frame * 1000L / options.FrameRate);
        if (options.StartTime is double start) Environment.Clock = () => start + Environment.Timer();
        Environment.Trace = line =>
        {
            _frameTraces.Add(line);
            options.Trace?.Invoke(line);
        };
        Environment.UncaughtError = error =>
        {
            _frameErrors.Add(error);
            _allErrors.Add(error);
        };
    }

    public FlashEnvironment Environment { get; }

    // 実行した RunFrame の数（getTimer の元）。RunFrame の中では、そのフレームの番号（1 始まり）。
    public int Frame { get; private set; }

    // 文書クラスの実体（LoadDocument の後）。
    public MovieClip? Document { get; private set; }

    // 未実装か AS3 でない例外で止まったか。
    public bool Stopped { get; private set; }

    // これまでに記録した、捕まえられなかった AS3 の Error。
    public IReadOnlyList<FlashUncaughtError> UncaughtErrors => _allErrors;

    // 文書クラスを割り当てて stage の子（深さ 0）にする（設計 §4.1）。AS3 の構築は、最初の RunFrame の Construct の段で行う。
    // 文書クラスは、生成物の形（割当て専用の `T(FlashEnvironment)` と構築の本体 `__as3_construct_T()`）を持つ MovieClip の派生。
    public MovieClip LoadDocument(Type documentClass)
    {
        if (Document is not null) throw new InvalidOperationException("文書クラスは 1 つです。");
        if (!typeof(MovieClip).IsAssignableFrom(documentClass)) throw new ArgumentException($"文書クラスが MovieClip の派生でありません: {documentClass}");
        var allocate = documentClass.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [typeof(FlashEnvironment)])
            ?? throw new ArgumentException($"文書クラスに割当て専用の {documentClass.Name}(FlashEnvironment) がありません。");
        var construct = documentClass.GetMethod("__as3_construct_" + documentClass.Name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, Type.EmptyTypes)
            ?? throw new ArgumentException($"文書クラスに引数のない __as3_construct_{documentClass.Name}() がありません。");
        var document = (MovieClip)allocate.Invoke(BindingFlags.DoNotWrapExceptions, null, [Environment], null);
        Environment.__as3_SetRoot(document, () => construct.Invoke(document, BindingFlags.DoNotWrapExceptions, null, null, null));
        Document = document;
        return document;
    }

    // 1 フレーム（設計 §4.1「1 フレームの中の順」）: Idle（入力を渡された順に → 通信の口の着いた応答〔送った順。plan「オンラインサーバ
    // Phase 0」§1.2〕→ データの口の完了）→ Enter・Construct・FrameScripts・Exit（Runtime の FrameLifecycle）→ 音の更新
    // （SoundChannel.__as3_UpdateSounds。SOUND_COMPLETE）。画面の合成は CaptureScreen。
    public FrameResult RunFrame(IReadOnlyList<HostInput>? inputs = null)
    {
        if (Stopped) throw new InvalidOperationException("Host は止まっています（前のフレームで未実装か AS3 でない例外）。");
        Frame++;
        _frameErrors = new();
        _frameTraces = new();
        try
        {
            foreach (var input in inputs ?? []) Deliver(input);
            foreach (var response in _options.Net?.TakeArrived() ?? []) Environment.__as3_CompleteNet(response);
            Environment.__as3_DeliverCompletions();
            FrameLifecycle.RunAllPhases(Environment);
            SoundChannel.__as3_UpdateSounds(Environment);
        }
        catch
        {
            Stopped = true;
            throw;
        }
        var records = _options.KeepRecords ? Environment.TakeRecords() : [];
        return new FrameResult(Frame, _frameErrors, _frameTraces, records);
    }

    // 画面の画素（乗算済み ARGB。行優先。StageWidth × StageHeight）。表示リストの合成は Runtime の DisplayComposition（plan の Task 4）。
    public uint[] CaptureScreen() => Compose().Pixels;

    // 画面の合成（画素・文字・表示した画像）。replacements は表示の補間の中間の絵（設計 §6「表示の補間」）。
    public ComposedStage Compose(IReadOnlyDictionary<BitmapData, uint[]>? replacements = null) =>
        DisplayComposition.ComposeStageWithTexts(Environment.Stage, _options.StageWidth, _options.StageHeight, _options.BackgroundRgb, replacements);

    private void Deliver(HostInput input)
    {
        var stage = Environment.Stage;
        switch (input)
        {
            case KeyInput key:
                // stage.focus があればそこ（表示リストに無い物も。Ruffle f442d833 core/src/player.rs:1229-1241）、無ければ stage（設計 §4.1）。
                InteractiveObject target = stage.focus ?? (InteractiveObject)stage;
                target.dispatchEvent(new KeyboardEvent(key.Down ? KeyboardEvent.KEY_DOWN : KeyboardEvent.KEY_UP, true, false, key.CharCode, key.KeyCode, 0,
                    key.CtrlKey, key.AltKey, key.ShiftKey));
                if (key.Down) TypeIntoFocus(stage, key);
                break;
            case PointerMoveInput move:
                // 押したままの TextField の範囲を広げてから位置を変える（Ruffle は MouseMove の clip event を位置の更新の前に配る:
                // player.rs:1316-1319・:1402-1410。Stage.__as3_MoveMouse）。
                stage.__as3_MoveMouse();
                Environment.SetStageMouse(move.X, move.Y);
                break;
            case PointerButtonInput button:
                // 押下はフォーカスを動かしてから MOUSE_DOWN を配る（player.rs:1890-1910。Stage.__as3_PressMouse）。離しは押したままの物を外す
                // （:1891）。MOUSE_DOWN・MOUSE_UP は stage へ配る（原作のマウスのリスナーは stage だけ: Main.as:1739-1740。押した物から bubbles で
                // 配っても、届くリスナーと順は同じ）。
                if (button.Down) stage.__as3_PressMouse();
                else stage.__as3_ReleaseMouse();
                stage.dispatchEvent(new MouseEvent(button.Down ? MouseEvent.MOUSE_DOWN : MouseEvent.MOUSE_UP));
                break;
            case ClipboardInput clipboard:
                Environment.Clipboard = clipboard.Text;
                break;
            case PointerPresenceInput presence:
                stage.dispatchEvent(new MouseEvent(presence.Inside ? MouseEvent.MOUSE_OVER : MouseEvent.MOUSE_OUT));
                break;
            case ActivationInput activation:
                stage.dispatchEvent(new Event(activation.Active ? Event.ACTIVATE : Event.DEACTIVATE));
                break;
            default:
                throw new ArgumentException($"知らない入力: {input}");
        }
    }

    // キーの押下の後の、フォーカスと入力欄の操作（KEY_DOWN を配った後: Ruffle player.rs:1347-1373）。Tab はフォーカスを回す（Shift で逆）。
    // フォーカスのある TextField へ、操作のキー（TextControlOf）は TextControl、ほかは charCode の字（Ctrl・Alt を押していないとき。制御の文字は
    // TextField が除く）を入れる。
    private static void TypeIntoFocus(Stage stage, KeyInput key)
    {
        if (key.KeyCode == 9)
        {
            stage.__as3_CycleFocus(key.ShiftKey);
            return;
        }
        if (stage.focus is not TextField field) return;
        if (TextControlOf(key) is { } control) field.__as3_TextControl(control);
        else if (key.CharCode != 0 && !key.CtrlKey && !key.AltKey) field.__as3_TextInput(char.ConvertFromUtf32((int)key.CharCode));
    }

    // キーから入力欄の操作（Ruffle desktop/src/util.rs:19-61 winit_to_ruffle_text_control を Flash の keyCode で書く。押しのときだけ）。Ctrl と
    // A・C・V・X は、論理のキーが小文字の字のときだけ（Shift で大文字になると当たらない）。Alt は見ない。GodotHost の InputQueue も、これで
    // 貼り付けのキーを見分ける（OS のクリップボードを読む）。
    public static TextControl? TextControlOf(KeyInput key)
    {
        if (!key.Down) return null;
        bool ctrl = key.CtrlKey, shift = key.ShiftKey;
        TextControl Pick(TextControl both, TextControl ctrlOnly, TextControl shiftOnly, TextControl neither) =>
            ctrl ? shift ? both : ctrlOnly : shift ? shiftOnly : neither;
        return key.KeyCode switch
        {
            13 => TextControl.Enter,
            65 when ctrl && !shift => TextControl.SelectAll,
            67 when ctrl && !shift => TextControl.Copy,
            86 when ctrl && !shift => TextControl.Paste,
            88 when ctrl && !shift => TextControl.Cut,
            8 => ctrl ? TextControl.BackspaceWord : TextControl.Backspace,
            46 => ctrl ? TextControl.DeleteWord : TextControl.Delete,
            37 => Pick(TextControl.SelectLeftWord, TextControl.MoveLeftWord, TextControl.SelectLeft, TextControl.MoveLeft),
            39 => Pick(TextControl.SelectRightWord, TextControl.MoveRightWord, TextControl.SelectRight, TextControl.MoveRight),
            36 => Pick(TextControl.SelectLeftDocument, TextControl.MoveLeftDocument, TextControl.SelectLeftLine, TextControl.MoveLeftLine),
            35 => Pick(TextControl.SelectRightDocument, TextControl.MoveRightDocument, TextControl.SelectRightLine, TextControl.MoveRightLine),
            _ => null,
        };
    }
}
