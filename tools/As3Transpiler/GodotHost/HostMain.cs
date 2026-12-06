using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Godot;

namespace As3Transpiler.GodotHost;

// 機械変換の生成物（原作の全クラス）を Godot で動かすホスト（Godot での起動の設計 §6・plan の Task 7）。Flash Player の役（文書クラスの構築・
// フレームの進行・入力のイベント・非同期の完了・表示リストの合成）は Host（FlashHost。純粋 .NET）が持ち、この Node は次だけを持つ:
// 時計（物理 30Hz の 1 回 = RunFrame 1 回。AS3 の式へ delta を掛けない）、入力の取り込み（HostInput の列）、画面（合成した画素の Texture と
// 文字・カーソル・止まった所。Texture は描画ごとに今の絵か中間の絵を選ぶ: 表示の補間。F8 と --interpolate=off で切る。マップの表示範囲の段が 0 で
// ない Tick は、広い絵の世界の層と画面の層と上の世界の層を重ねる: ShowWorld・SetWideLevel）、音（GodotAudio）、
// 保存の場所（user://）、資産・データの場所、終わり方（--quit-at・--shot-at）、遊びの記録（--record。PlayRecord）、ホストのキー（表示の補間の
// 入り切り F8・マップの表示範囲の段 F9・窓の大きさ F10・fps の表示 F11 と F12・全画面 Alt+Enter。HostKeys）と、その設定の保存（HostSettings）。
// Godot に依らない部分（入力の列 InputQueue・毎 Tick の順 HostTick ほか）は Logic/（tests でも同じソースをコンパイルする）。生成物は静的に
// 参照しない（GeneratedAll をプロジェクトで参照し、Main を名前で引く。生成物が無いときは空のアセンブリで、起動で案内して止まる）。
public partial class HostMain : Control
{
    private const int ShutdownDelayPhysicsFrames = 15;   // 音を止めた後、15 回目の物理フレームで終える（30Hz で 0.5 秒）
    private const string GeneratedAssembly = "As3Transpiler.GeneratedAll";

    private readonly InputQueue _inputs = new();
    private readonly HostKeys _hostKeys = new();
    private readonly byte[] _rgba = new byte[StageView.Width * StageView.Height * 4];
    private HostArgs _args = new(null, null, null, null, null, null);
    private FlashHost _host = null!;
    private PlayRecord? _record;
    private HostTick _tick = null!;
    // 表示の補間（設計 §6「表示の補間（GodotHost の分）」）と、描画ごとの選び方・最後の Tick・Texture へ写した絵（ComposedStage か WideStage。
    // 同じ物かで比べる: WideStage は列を使い回す record で、別の Tick の物が値として等しい）。
    private DisplayInterpolation _interpolation = null!;
    // 補間の入り切り（F8。plan「補間の F8 の切り替えと AOT の検討」§2）: 今の状態（Tick の前に _interpolation へ渡す: Step）と、設定へ書く値
    // （設定の値か、F8 で変えた後の状態。--interpolate=off で始めても、F8 を押すまでは設定の値のまま書く）。
    private bool _interpolate = true;
    private bool _interpolateSetting = true;
    private DisplayPacing _pacing = null!;
    private TickOutput? _last;
    private object? _shown;
    private GodotAudio _audio = null!;
    // 広い絵（plan 2026-12-03-wide-map-view §1.5）の世界の層（_screen の下。広い絵のときだけ見せる）と上の世界の層（_screen の上・文字の下。
    // 広い絵で上の世界の手順のある Tick だけ見せる: plan 2026-12-05-server-release-wide-fixes §3.3）、画面の層と上の世界の層を乗算済みの α で
    // 重ねる材質、今出している広い絵の段（広い絵でなければ 0）。
    private TextureRect _world = null!;
    private readonly Image _worldImage = new();
    private readonly ImageTexture _worldTexture = new();
    private byte[] _worldRgba = [];
    private TextureRect _upper = null!;
    private readonly Image _upperImage = new();
    private readonly ImageTexture _upperTexture = new();
    private byte[] _upperRgba = [];
    private readonly CanvasItemMaterial _premultiplied = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
    private int _wideLevel;
    private TextureRect _screen = null!;
    private TextLayer _textLayer = null!;
    private Label _notice = null!;
    private Label _fps = null!;
    private int _fpsShown = -1;
    // 入り切りの表示（plan「補間の F8 の切り替えと AOT の検討」§2 の 6）: fps の数（1 秒に新しい絵を Texture へ写した回数）と、F8 の状態の字
    // （ステージの上の中央に 2 秒。CenterContainer で中央に置く）。
    private readonly PictureRate _rate = new();
    private readonly InterpolationNotice _toggleNotice = new();
    private CenterContainer _toggleBox = null!;
    private Label _toggle = null!;
    private Image _image = null!;
    private ImageTexture _texture = null!;
    private StageView _view = StageView.Fit(StageView.Width, StageView.Height);
    // マップの表示範囲の段（plan 2026-12-03-wide-map-view §1.2・§1.3、plan 2026-12-05-original-replay §1.4）: 好みの段（F9 で選んだ段。設定へ
    // 書く）と、今の段（好みの段を今の窓の倍率で選べる段へ下げた物。原作のリプレイの再生中のほかは、ゲームの側の Main.view_level を毎フレームの
    // 頭にこの段へ合わせる: Step）。
    private ViewLevelControl _levels = new(0);
    // ホストの設定（設計 §6「ホストの設定」）: 書く先（表示がヘッドレスのときは null で、読まない・書かない）と、窓のときの倍率。
    private string? _settingsPath;
    private int _windowScale = 2;
    private string _cursor = "";
    private RunState _state = RunState.Starting;
    private int _shutdownFramesLeft;
    private int _exitCode;

    // 起動中 → 駆動中 →（止まった: 画面に止まった所を出して待つ）→ 終了待ち（音を止めた後、ShutdownDelayPhysicsFrames 回目で quit）→ 終了済み。
    private enum RunState { Starting, Running, Halted, Stopping, Quit }

    public override void _Ready()
    {
        // 終わりは音を止める自前の手順で行う（窓の × も同じ。AGENTS.md「検証コマンド」）。
        GetTree().AutoAcceptQuit = false;
        GetWindow().CloseRequested += () => BeginShutdown(_state == RunState.Halted ? 1 : 0);
        try
        {
            Start();
        }
        catch (Exception exception)
        {
            LogError("[起動失敗] " + exception.Message);
            // 書き出した exe は GUI の exe で、ログが見えない（user://logs には残る）。窓のあるときは同じ案内を窓で出してから終える。
            if (DisplayServer.GetName() != "headless") OS.Alert(exception.Message, "起動できません");
            _state = RunState.Quit;
            GetTree().Quit(2);
        }
    }

    private void Start()
    {
        _args = HostArgs.Parse(OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs()));
        uint seed = _args.Seed ?? HostArgs.SeedFromClock(DateTime.UtcNow.Ticks);
        // 起動の時刻（今の時刻の口 new Date() は、これ + getTimer。記録に書き、再生が同じ値を使う）。
        long startTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string saveDir = _args.SaveDir ?? ProjectSettings.GlobalizePath("user://save");
        // 記録は保存の場所を読む前（最初の RunFrame の前）に始め、起動のログから書く。
        if (_args.Record is { } record) _record = PlayRecord.Start(record, saveDir, seed, startTime);
        // 基準の場所（BaseLocation）: 書き出した実行ファイルはそのフォルダ（macOS は .app のあるフォルダ）、godot --path は res:// から 3 つ上（リポジトリのルート）。
        // 書き出した macOS で、見かけの基準の場所に資産が無いときだけ、macOS が .app を写して動かしているか（App Translocation）を調べ、写されていれば
        // 元の .app の中の実行ファイルのパスで決める（公開でない関数は要るときだけ呼ぶ。plan「Linux・macOS 対応」§1.10）。
        bool exported = OS.HasFeature("template");
        string executable = OS.GetExecutablePath();
        string project = ProjectSettings.GlobalizePath("res://");
        string root = BaseLocation.Resolve(exported, executable, project);
        string translocation = "";
        if (exported && OS.HasFeature("macos") && !BaseLocation.HasAssets(root) && BaseLocation.AppBundle(executable) is { } app)
        {
            string? originalApp = AppTranslocation.OriginalPath(app);
            translocation = originalApp is null ? "（.app は写されていない）" : $"（.app は macOS が写して動かしている。写した先 {app}・元 {originalApp}）";
            if (originalApp is not null) root = BaseLocation.Resolve(exported, BaseLocation.InApp(executable, originalApp), project);
        }
        string assets = Path.Combine(root, "assets");
        Log($"[起動] GodotHost（Godot {Engine.GetVersionInfo()["string"].AsString()}・表示 {DisplayServer.GetName()}）基準の場所 {root}{translocation}");

        // 生成物（GeneratedAll。追跡しない。py tools/As3Transpiler/diagnose.py が作る）。Godot がこのアセンブリを読んだ読込みの文脈で引く。
        // プロジェクトの参照なので、出力に DLL がいつもある（生成物が無いときは空のアセンブリで、Main が無い）。
        var generated = AssemblyLoadContext.GetLoadContext(typeof(HostMain).Assembly)!.LoadFromAssemblyName(new AssemblyName(GeneratedAssembly));
        var main = generated.GetType("As3Transpiler.Generated.Main")
            ?? throw new InvalidOperationException("生成物（GeneratedAll）に Main がありません。py tools/As3Transpiler/diagnose.py の後に GodotHost をビルドしてください。");

        // 資産（抽出の道具が基準の場所の assets/ へ書く。res:// の外なので Godot の import を通さず、Host の FileAssets が読む）。
        if (!BaseLocation.HasAssets(root))
            throw new InvalidOperationException($"資産がありません: {assets}。抽出の道具を実行してください（配布物は同じフォルダの extract〔Windows は extract.exe〕。macOS で extract の後もこの案内が出るときは、README.txt の macOS の所〔フォルダへのアクセスの許可・うまくいかないときの手順〕を見てください。開発はリポジトリのルートで dotnet run --project tools/As3Transpiler/Extract -- --root .）。");
        Log($"[起動] 資産 {assets}（画像 {Directory.GetFiles(Path.Combine(assets, "images"), "*.png").Length} 枚・音 {Directory.GetFiles(Path.Combine(assets, "sounds")).Length} 個）");

        string fontName = StageOutput.FontName(6);
        string fontPath = OS.GetSystemFontPath(fontName);
        Log(fontPath.Length > 0
            ? $"[起動] フォント: SWF のフォント 6（ＭＳ ゴシック）→ {fontName}（{fontPath}）"
            : $"[起動] フォント: SWF のフォント 6（ＭＳ ゴシック）の {fontName} が見つからない（Godot の SystemFont の既定のフォントで描く）");

        // ホストの設定（設計 §6「ホストの設定」）を読む（表示がヘッドレスのときは読まない・書かない）。窓・fps の表示・段は画面を作った後に戻す（下）。
        _settingsPath = DisplayServer.GetName() != "headless" ? ProjectSettings.GlobalizePath("user://host-settings.json") : null;
        var settings = _settingsPath is null ? null : HostSettings.Load(_settingsPath);

        // 表示の補間は記録の口（Host）と HostTick へ渡す（広い絵は同じ記録から作るので、記録の口は入り切りによらず付ける）。起動のときの入り切りは、
        // --interpolate=off があれば切、無ければ設定の値（ヘッドレスは設定を読まないので入）。リフレッシュレートは起動のときに 1 回読む（取れなければ
        // -1 で、60Hz とみなす）。
        _interpolateSetting = settings?.Interpolate ?? true;
        _interpolate = _args.Interpolate && _interpolateSetting;
        _interpolation = new DisplayInterpolation(Log) { Interpolate = _interpolate };
        float refreshRate = DisplayServer.ScreenGetRefreshRate();
        _pacing = new DisplayPacing(refreshRate);
        string rate = refreshRate > 0 ? refreshRate.ToString("0.###", CultureInfo.InvariantCulture) + " Hz" : "取れない（60 Hz とみなす）";
        string decidedBy = !_args.Interpolate ? "引数 --interpolate=off" : settings is null ? "既定。ヘッドレスは設定を読まない" : "設定";
        Log($"[起動] 表示の補間 {OnOff(_interpolate)}（{decidedBy}）・リフレッシュレート {rate}（入のときは Tick の後の最初の "
            + $"{_pacing.IntermediateDraws} 回の描画が中間の絵）");

        BuildScreen();

        FlashHost? host = null;
        var schedule = new AudioSchedule(() => host!.Environment.Timer!(), root);
        _audio = new GodotAudio(this, schedule);
        host = new FlashHost(new FlashHostOptions
        {
            RandomSeed = seed,
            StartTime = startTime,
            Assets = new FileAssets(assets, name => generated.GetType("As3Transpiler.Generated." + name)),
            Data = new FileData(root),
            Save = new FileSave(saveDir),
            Audio = schedule,
            // 入力欄の Copy・Cut は OS のクリップボードへも写す（Host の値は Host が持つ。plan「実機プレイで B10 まで」の Task 6）。
            ClipboardWritten = DisplayServer.ClipboardSet,
            NavigateToUrl = OpenUrl,
            DrawRecorder = _interpolation,
        });
        _host = host;
        _tick = new HostTick(host, schedule, Log, _interpolation);
        _host.LoadDocument(main);
        Log($"[起動] 文書クラス {main.FullName}・種 {seed}・起動の時刻 {startTime}・保存 {saveDir}・"
            + (_args.QuitAt is int quitAt ? $"--quit-at={quitAt}" : "自動で終えない") + (_args.ShotAt is int shotAt ? $"・--shot-at={shotAt}" : "")
            + (_args.Record is { } recordDir ? $"・記録 {Path.GetFullPath(recordDir)}" : ""));

        var window = GetWindow();
        // ホストの設定を戻す（窓の倍率 → 全画面 → fps の表示 → 好みの段。段をゲームへ送るのは 2 フレーム目から: Step。補間は上で戻した）。
        if (settings is not null)
        {
            Log($"[起動] ホストの設定 {_settingsPath}（窓 {settings.WindowScale} 倍・{(settings.Fullscreen ? "全画面" : "窓")}・マップの表示範囲の段 "
                + $"{settings.ViewLevel}・fps の表示 {(settings.ShowFps ? "あり" : "なし")}・表示の補間 {OnOff(settings.Interpolate)}）");
            ResizeWindow(settings.WindowScale);
            if (settings.Fullscreen) window.Mode = Window.ModeEnum.ExclusiveFullscreen;
            _fps.Visible = settings.ShowFps;
            _levels = new ViewLevelControl(settings.ViewLevel);
        }
        window.MouseEntered += () => _inputs.Presence(true);
        window.MouseExited += () => _inputs.Presence(false);
        window.FocusEntered += () => _inputs.Activation(true);
        window.FocusExited += () => _inputs.Activation(false);
        GetViewport().SizeChanged += Layout;
        Layout();
        _state = RunState.Running;
    }

    private void BuildScreen()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        // 下から: 世界の層（広い絵のときだけ）→ 画面（今の合成か、広い絵の画面の層）→ 上の世界の層（広い絵で上の世界の手順のある Tick だけ。
        // 世界の層と同じ置き場・倍率・フィルタ）→ 文字 → 止まった所 → fps → F8 の状態の字。
        _world = new TextureRect
        {
            Texture = _worldTexture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_world);
        _image = Image.CreateEmpty(StageView.Width, StageView.Height, false, Image.Format.Rgba8);
        _texture = ImageTexture.CreateFromImage(_image);
        _screen = new TextureRect
        {
            Texture = _texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_screen);
        _upper = new TextureRect
        {
            Texture = _upperTexture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Material = _premultiplied,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_upper);
        _textLayer = new TextLayer
        {
            Size = new Vector2(StageView.Width, StageView.Height),
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_textLayer);
        _notice = new Label
        {
            Visible = false,
            Position = new Vector2(8, 8),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _notice.AddThemeColorOverride("font_color", Colors.White);
        _notice.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0.5f, 0, 0, 0.85f) });
        AddChild(_notice);
        // fps の表示（F11・F12。起動のときは出さない）。ステージの左上に置く（Layout）。
        _fps = OverlayLabel();
        AddChild(_fps);
        // F8 の状態の字（押してから 2 秒）。ステージの上の幅の CenterContainer の中で、上の中央に置く（Layout）。
        _toggle = OverlayLabel();
        _toggleBox = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _toggleBox.AddChild(_toggle);
        AddChild(_toggleBox);
    }

    // fps の表示と F8 の状態の字の Label（白い字・黒の半透明の地。初めは隠す）。
    private static Label OverlayLabel()
    {
        var label = new Label { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeColorOverride("font_color", Colors.White);
        label.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.6f) });
        return label;
    }

    // 窓の大きさから整数倍の拡大と置き場を決める（StageView）。
    private void Layout()
    {
        var size = GetViewportRect().Size;
        _view = StageView.Fit((int)size.X, (int)size.Y);
        var origin = new Vector2(_view.OffsetX, _view.OffsetY);
        _world.Position = _screen.Position = _upper.Position = origin;
        _world.Size = _screen.Size = _upper.Size = new Vector2(StageView.Width * _view.Scale, StageView.Height * _view.Scale);
        FilterWorld();
        _textLayer.Position = origin;
        _textLayer.Scale = new Vector2(_view.Scale, _view.Scale);
        _notice.Size = new Vector2(size.X - 16, 0);
        _fps.Position = origin;
        _toggleBox.Position = origin;
        _toggleBox.Size = new Vector2(StageView.Width * _view.Scale, 0);
        // 窓の倍率が変わると（F10・Alt+Enter）、選べる段が変わる（ゲームへ送るのは次の Step の頭）。
        _levels.Fit(_view.Scale);
    }

    // 窓を整数倍の大きさにし、画面の使える範囲（タスクバーを除く）の中央へ置く。倍率は、枠ごと収まる最大までに切る。全画面の間は何もしない。
    private void ResizeWindow(int scale)
    {
        var window = GetWindow();
        if (window.Mode != Window.ModeEnum.Windowed) return;
        var (usable, frame, frameOrigin) = WindowRoom(window);
        _windowScale = Math.Min(scale, StageView.Fit(usable.Size.X - frame.X, usable.Size.Y - frame.Y).Scale);
        var size = new Vector2I(StageView.Width * _windowScale, StageView.Height * _windowScale);
        window.Size = size;
        window.Position = usable.Position + (usable.Size - size - frame) / 2 + frameOrigin;
    }

    // F10: 窓を次の整数倍にする。枠ごと収まる最大の次は 1 倍（HostKeys.NextScale）。全画面の間は何もしない。
    private void NextWindowScale()
    {
        var window = GetWindow();
        if (window.Mode != Window.ModeEnum.Windowed) return;
        var (usable, frame, _) = WindowRoom(window);
        ResizeWindow(HostKeys.NextScale(_windowScale, usable.Size.X - frame.X, usable.Size.Y - frame.Y));
    }

    // 窓のある画面の使える範囲と、窓の枠の大きさ・枠の左上から中身の左上まで。
    private static (Rect2I Usable, Vector2I Frame, Vector2I FrameOrigin) WindowRoom(Window window) =>
        (DisplayServer.ScreenGetUsableRect(window.CurrentScreen), window.GetSizeWithDecorations() - window.Size,
            window.Position - window.GetPositionWithDecorations());

    // Alt+Enter: 全画面と窓の切り替え。全画面は枠の無い ExclusiveFullscreen（画面の大きさがそのまま描ける大きさ。設計 §6「窓の拡大」）で、
    // 拡大と置き場は Layout が決める（窓へ戻ると Godot が前の大きさと位置へ戻す）。
    private void ToggleFullscreen()
    {
        var window = GetWindow();
        window.Mode = window.Mode == Window.ModeEnum.Windowed ? Window.ModeEnum.ExclusiveFullscreen : Window.ModeEnum.Windowed;
    }

    // ホストの設定を書く（F8・F9・F10・F11・F12・Alt+Enter のたび。ヘッドレスでは書かない）。
    private void SaveSettings()
    {
        if (_settingsPath is null) return;
        new HostSettings
        {
            WindowScale = _windowScale,
            Fullscreen = GetWindow().Mode != Window.ModeEnum.Windowed,
            ViewLevel = _levels.Preferred,
            ShowFps = _fps.Visible,
            Interpolate = _interpolateSetting,
        }.Save(_settingsPath);
    }

    // F8: 表示の補間の入り切り（次の Tick の前に _interpolation へ渡す: Step）。設定へ書く値もこの状態にし、ステージの上の中央に状態を 2 秒出し、
    // ログに新しい状態で回す最初の Tick と状態を書く。
    private void ToggleInterpolation()
    {
        _interpolate = _interpolateSetting = !_interpolate;
        _toggleNotice.Toggled(_interpolate, (long)Time.GetTicksMsec());
        Log($"[ホスト] F{_host.Frame + 1} 表示の補間 {OnOff(_interpolate)}（F8）");
    }

    private static string OnOff(bool on) => on ? "入" : "切";

    // ホストのキー（F8・F9・F10・F11・F12・Alt+Enter）はホストが取り、Host へ渡さない（止まった後も効く）。F9 は今の窓の倍率で選べる次の段へ（原作のリプレイの再生中は効かない）。ほかの入力は届いた順に溜め（InputQueue）、
    // 次の RunFrame の Idle の段で Host が配る（設計 §4.1「入力のイベント」）。
    public override void _Input(InputEvent @event)
    {
        if (_state is not (RunState.Running or RunState.Halted)) return;
        if (@event is InputEventKey hostKey)
        {
            var taken = _hostKeys.Key(hostKey.Keycode.ToString(), hostKey.Pressed, hostKey.Echo, hostKey.AltPressed);
            if (taken == HostKey.ToggleInterpolation) ToggleInterpolation();
            if (taken == HostKey.NextViewRange) _levels.Next(_view.Scale, ViewLevelControl.Read(_host.Document!).Replaying);
            if (taken == HostKey.NextScale) NextWindowScale();
            if (taken == HostKey.ToggleFps) _fps.Visible = !_fps.Visible;
            if (taken == HostKey.ToggleFullscreen) ToggleFullscreen();
            if (taken is not (HostKey.Pass or HostKey.Taken)) SaveSettings();
            if (taken != HostKey.Pass) return;
        }
        if (_state != RunState.Running) return;
        switch (@event)
        {
            case InputEventMouseMotion motion:
                _inputs.Move(_view, motion.Position.X, motion.Position.Y);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _inputs.Button(_view, button.Position.X, button.Position.Y, button.Pressed);
                break;
            case InputEventKey key:
                // 押し続けたキーの OS の自動リピート（Echo）も Pressed のまま届き、KEY_DOWN として足す（InputQueue.Key の注）。OS のクリップボードを
                // 読むのは、貼り付けのキーで、貼り付け先があるときだけ（今のフォーカスが編集できる欄。直前の RunFrame の後の状態）。
                bool pasteTarget = _host.Environment.Stage.focus is TextField { type: TextFieldType.INPUT };
                _inputs.Key(key.Keycode.ToString(), key.Pressed, (uint)key.Unicode, key.AltPressed, key.CtrlPressed, key.ShiftPressed, pasteTarget,
                    DisplayServer.ClipboardGet);
                break;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        switch (_state)
        {
            case RunState.Running:
                Step();
                break;
            case RunState.Stopping when --_shutdownFramesLeft == 0:
                _state = RunState.Quit;
                _record?.Dispose();
                GetTree().Quit(_exitCode);
                break;
        }
    }

    // 1 フレーム: 補間の入り切り → 段のキー → 記録（入力）→ HostTick（RunFrame → ログ → 音の口の更新 → カーソル → 合成 → 中間の絵）→ 音の再生 →
    // カーソル → 文字 → 写し → 終わり。画素の Texture は描画（_Process）で写す。
    private void Step()
    {
        int frame = _host.Frame + 1;
        try
        {
            // 補間の入り切り（F8）は Tick の前に渡し、この Tick から効く。
            _interpolation.Interpolate = _interpolate;
            // ゲームの段が今の段と違えば、段のキーを入力の列へ足す（2 フレーム目から。原作のリプレイの再生中は足さない: ViewLevelControl.KeyAt）。
            // 同じ RunFrame の入力の段で Main.view_level が変わり、遊びの記録にも key の行で残る。
            if (_levels.KeyAt(frame, ViewLevelControl.Read(_host.Document!)) is int level) _inputs.ViewLevel(level);
            var inputs = _inputs.Take();
            _record?.Frame(frame, inputs);
            var tick = _tick.Run(inputs);
            _audio.Apply(tick.Sound);
            Present(tick);
        }
        catch (Exception exception)
        {
            Halt(HeadlessRunner.Describe(frame, exception));
            return;
        }
        if (_args.QuitAt == frame) Finish(frame);
    }

    private void Present(TickOutput tick)
    {
        if (tick.Cursor != _cursor)
        {
            _cursor = tick.Cursor;
            Input.SetDefaultCursorShape(Enum.Parse<Input.CursorShape>(tick.Cursor));
        }
        _textLayer.SetTexts(tick.Stage.Texts);
        if (_args.ShotAt == tick.Frame) Shot(tick.Frame, tick.Stage);
        _last = tick;
        _pacing.Tick();
    }

    // 描画の 1 回（その前の物理の後）: 絵 → fps の数と表示 → F8 の状態の字。
    public override void _Process(double delta)
    {
        long now = (long)Time.GetTicksMsec();
        _rate.Draw(now, ShowPicture());
        ShowFps();
        ShowToggle(now);
    }

    // 最後の Tick の今の絵か中間の絵を選び（DisplayPacing。plan「GodotHost の 60fps 表示」§2 の 7）、前に写した絵と違う物のときだけ Texture へ写す
    // （補わない Tick は中間の絵が今の絵と同じ物で、1 回）。広い絵のある Tick は、広い絵の今か中間（世界の層と画面の層と、あれば上の世界の層）を、
    // 無い Tick は今までの 480×360 の 1 枚を出す。新しい絵を写したら true（fps の数: PictureRate）。
    private bool ShowPicture()
    {
        if (_last is not { } tick) return false;
        bool intermediate = _pacing.Draw();
        object picture = tick.Wide is { } wide ? intermediate ? tick.WideIntermediate ?? wide : wide
            : intermediate ? tick.Intermediate ?? tick.Stage : tick.Stage;
        if (ReferenceEquals(picture, _shown)) return false;
        _shown = picture;
        var layers = picture as WideStage;
        if (layers is not null) ShowWorld(layers);
        _upper.Visible = layers?.Upper is not null;
        SetWideLevel(layers?.Level ?? 0);
        StageOutput.ToRgba8(layers?.Screen ?? ((ComposedStage)picture).Pixels, _rgba);
        _image.SetData(StageView.Width, StageView.Height, false, Image.Format.Rgba8, _rgba);
        _texture.Update(_image);
        return true;
    }

    // 広い絵の W×H の層（世界の層。不透明。上の世界の層があれば、それも。乗算済み）を Texture へ写す。
    private void ShowWorld(WideStage wide)
    {
        ShowLayer(_worldImage, _worldTexture, ref _worldRgba, wide.World, wide.Width, wide.Height);
        if (wide.Upper is { } upper) ShowLayer(_upperImage, _upperTexture, ref _upperRgba, upper, wide.Width, wide.Height);
    }

    // W×H の層を Texture へ写す（値を変えずに並べる）。段が変わると W×H が変わるので、Texture を作り直す（段ごとに画素の数が違う）。
    private static void ShowLayer(Image image, ImageTexture texture, ref byte[] rgba, uint[] pixels, int width, int height)
    {
        bool resized = rgba.Length != pixels.Length * 4;
        if (resized) rgba = new byte[pixels.Length * 4];
        StageOutput.ToRgba8(pixels, rgba);
        image.SetData(width, height, false, Image.Format.Rgba8, rgba);
        if (resized) texture.SetImage(image);
        else texture.Update(image);
    }

    // 広い絵と今までの絵の切り替え（level は出す広い絵の段。広い絵でなければ 0）: 世界の層を見せる・隠す。画面の Texture は、広い絵では画面の層
    // （乗算済み ARGB。描いていない所は α 0）なので、乗算済みの α の重ね方（上 + 下 × (1 − α)）で世界の層の上に出し、今までの絵（不透明）では
    // 材質を外す。乗算済みのまま重ねるのは、Host が黒と白の下地から作った値をそのまま使えて、非乗算へ戻す割り算の丸めで半透明の色が変わらないため
    // （上の世界の層も同じ材質でいつも重ねる。見せるかは _Process が Tick ごとに決める）。
    private void SetWideLevel(int level)
    {
        if (level == _wideLevel) return;
        _wideLevel = level;
        _world.Visible = level != 0;
        _screen.Material = level != 0 ? _premultiplied : null;
        FilterWorld();
    }

    // 世界の層と上の世界の層の引き伸ばし（ステージの置き場 480n × 360n へ。マップの絵の倍率 m = n ÷ r）: m が整数なら最近傍（くっきり）、整数で
    // なければ線形（なめらか。段 3 の窓 3 倍の m = 1.5 ほか）。窓の倍率が変わったとき（Layout）も決め直す。
    private void FilterWorld() =>
        _world.TextureFilter = _upper.TextureFilter = ViewRange.IsCrisp(_wideLevel, _view.Scale) ? TextureFilterEnum.Nearest : TextureFilterEnum.Linear;

    // fps の表示: 1 秒に新しい絵を Texture へ写した回数（PictureRate。1 秒の区切りごとの値）。値が変わったときだけ字を書き換える。
    private void ShowFps()
    {
        if (!_fps.Visible) return;
        int fps = _rate.Value;
        if (fps == _fpsShown) return;
        _fpsShown = fps;
        _fps.Text = $" {fps} fps ";
    }

    // F8 の状態の字（InterpolationNotice。押してから 2 秒だけ出す）。
    private void ShowToggle(long now)
    {
        string? text = _toggleNotice.Text(now);
        _toggle.Visible = text is not null;
        if (text is not null) _toggle.Text = $" {text} ";
    }

    // 今の絵の合成の画素を PNG に書く（Godot の描画を通さない。中間の絵でない。文字は入らないので、文字の一覧をログに書く）。
    private void Shot(int frame, ComposedStage stage)
    {
        string path = ProjectSettings.GlobalizePath(_args.ShotPath ?? $"user://shot-F{frame}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var rgba = new byte[_rgba.Length];
        StageOutput.ToRgba8(stage.Pixels, rgba);
        var texts = stage.Texts;
        var error = Image.CreateFromData(StageView.Width, StageView.Height, false, Image.Format.Rgba8, rgba).SavePng(path);
        if (error != Error.Ok) throw new IOException($"写しを書けません（{error}）: {path}");
        Log($"[写し] F{frame} {path}（画素だけ。文字 {texts.Count} 個）");
        foreach (var text in texts)
            Log($"[写しの文字] ({text.X}, {text.Y}) {text.Width}×{text.Height} フォント {text.FontName ?? text.FontId.ToString()}・{text.Size}px・色 {text.ColorArgb:X8}"
                + (text.Caret is int caret ? $"・キャレット {caret}" : "") + (text.Selection is { } range ? $"・範囲 {range.Start}-{range.End}" : "") + $": {text.Text}");
    }

    // 止まった（未実装か AS3 でない例外）: 止まった所をログと画面に出し、音を止める。--quit-at の実行（ヘッドレスの判定）は終了コード 1 で終える。
    private void Halt(HostStop stop)
    {
        _state = RunState.Halted;
        var lines = StageReport.StopLines(stop);
        foreach (string line in lines) LogError(line);
        _audio.StopAll();
        _notice.Text = string.Join("\n", lines.Prepend("Host が止まりました（窓を閉じると終わります）"));
        _notice.Visible = true;
        if (_args.QuitAt is not null) BeginShutdown(1);
    }

    private void Finish(int frame)
    {
        var stage = _host.Environment.Stage;
        Log($"[終了] --quit-at={frame}: 画面 {StageReport.Screen(stage)}・表示リスト {StageReport.Summary(stage)}・捕まえられなかった AS3 の Error {_host.UncaughtErrors.Count} 件・止まり なし。音を止めて終える");
        BeginShutdown(0);
    }

    // 終わり: 表示の補間の数え（plan「GodotHost の 60fps 表示」§2 の 8）→ 記録に end（最後に回したフレーム。止まったときは止まったフレーム）→
    // 音を止める → 待ってから quit（AGENTS.md「検証コマンド」）。
    private void BeginShutdown(int code)
    {
        if (_state is RunState.Stopping or RunState.Quit) return;
        Log(_interpolation.Summary());
        _record?.End(_host.Frame);
        _exitCode = code;
        _audio.StopAll();
        _shutdownFramesLeft = ShutdownDelayPhysicsFrames;
        _state = RunState.Stopping;
    }

    // navigateToURL の URL（plan「原作のリプレイ」§1.3）: ログに書き、http・https の絶対 URL だけ OS のブラウザで開く（ExternalUrl）。
    private void OpenUrl(string url)
    {
        bool open = ExternalUrl.CanOpen(url);
        Log($"[navigateToURL] F{_host.Frame} {url}" + (open ? "" : "（http・https の絶対 URL でないので開かない）"));
        if (!open) return;
        var error = OS.ShellOpen(url);
        if (error != Error.Ok) LogError($"[navigateToURL] ブラウザで開けない（{error}）: {url}");
    }

    // ログはコンソールと記録の log.txt へ。
    private void Log(string line)
    {
        GD.Print(line);
        _record?.Log(line);
    }

    private void LogError(string line)
    {
        GD.PrintErr(line);
        _record?.Log(line);
    }
}
