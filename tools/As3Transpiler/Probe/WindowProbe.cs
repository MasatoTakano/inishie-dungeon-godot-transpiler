using As3Transpiler.Runtime;

namespace As3Transpiler.Probe;

public sealed class WindowProbeOptions
{
    // ホスト独自: 各フレームの描画前に親 img を塗る固定色（原作ではマップ描画が先行する位置の代替）。
    public const uint DefaultBackdropColor = 0xFF204060;

    // 窓背景の生画像（原作 img_menu_dialog = cid 204、100×80）。窓の生成ごとに新しい画像として渡す（MenuWindow.as:25 new img_menu_dialog(0,0)）。
    public required StraightRgbaImage Background { get; init; }
    // effect の生画像（原作 img_effect = cid 235、288×328）。ホストが Images.as:84-86 と同じ API 呼出しで3倍化して Main.imgs.effect にする。
    public required StraightRgbaImage Effect { get; init; }
    // windowSet の第2引数。Preview の初回は ""（設計書§5.1）。
    public string Title { get; init; } = "";
    // myFont.TextBmp が返す固定文字画像（タイトルあり・titleNameSet の自動検証用）。null のまま TextBmp が呼ばれると明示的に失敗する。
    public StraightRgbaImage? TitleText { get; init; }
    // 生成物の WindowBase のクラスの値。ホストは生成物を静的に参照しない（3クラスの生成物は追跡しない。テストは fresh に生成して
    // メモリ上でコンパイルしたものを、Preview は自分のアセンブリへコンパイルしたものを渡す）。
    public required AsClass WindowClass { get; init; }
    // 親の作り方（PlayScreen か別親か。構築時に固定）。既定は PlayScreen の代わりの型（Preview。設計書§6.2）。
    public Func<FlashEnvironment, BitmapData, StraightRgbaImage?, ProbeParent> NewParent { get; init; } =
        (environment, effect, titleText) => new Generated.PlayScreen(environment, effect, titleText);
}

// 1ロジックフレームの結果: そのフレームの記録（環境から取り出して消費済み）、SE 要求の番号（発生順・重複を含む。番号での抑制はしない）、
// フレーム末尾のカーソル。
public sealed record ProbeFrame(int Number, IReadOnlyList<FlashRecord> Records, IReadOnlyList<int> Sounds, string Cursor);

// 共通検証ホスト（plan 2026-10-06-as3-window-poc Task 4・設計書§5.3）。原作 PlayScreen.mainFunc の1反復（play_speed=1）のうち、共通窓の所有者として
// 必要な順序だけを持つ。生成メソッドの戻り値だけで窓の継続・参照解除を決め、押離判定・移動・閉鎖条件・描画は生成コードに任せる。
// 生成物（窓）と親は動的な値として扱い、メンバーは Runtime の動的な解決（AsOps.Get・Set・Call・Construct）で読み書きする。
// テストと Godot Preview が同じホストを使う（Godot 非依存）。単一スレッド（Godot のメインスレッド）からだけ呼ぶ（排他制御を持たない）。
public sealed class WindowProbe
{
    public const int Width = 480;
    public const int Height = 360;

    private readonly WindowProbeOptions _options;
    private readonly uint[] _background;
    private bool _requested;

    public WindowProbe(WindowProbeOptions options)
    {
        _options = options;
        _background = options.Background.ToPremultipliedArgb();
        Environment = new FlashEnvironment();
        Parent = options.NewParent(Environment, TripledEffect(Environment, options.Effect), options.TitleText);
        SetupRecords = Environment.TakeRecords();
    }

    public FlashEnvironment Environment { get; }
    public ProbeParent Parent { get; }
    // 構築時の記録（effect の3倍化の DrawCall）。
    public IReadOnlyList<FlashRecord> SetupRecords { get; }
    // 完了したフレーム数（最後のフレーム番号。1始まり）。
    public int Frame { get; private set; }
    // 所有している窓（生成物 WindowBase の実体。参照解除後は null。GC の時刻は扱わない）。
    public object? Window { get; private set; }
    // 生成した窓の数（= 最後の窓の識別子）と、その窓の生成・最後の継続更新・参照解除のフレーム番号。
    public int WindowSerial { get; private set; }
    public int? CreatedFrame { get; private set; }
    public int? LastUpdatedFrame { get; private set; }
    public int? ReleasedFrame { get; private set; }
    public int SoundRequestCount { get; private set; }
    // PlayScreen.ms_flag（:209）。MouseDown/MouseUp（:7012-7019）に相当する入力が書き、フレーム先頭で取り込まれる。
    public bool MsFlag { get; set; }
    // 先行UI（PlayScreen.as:2151 の menuIcon の位置）の over_flag。窓の前に PlayScreen.over_flag へ加算する。
    public bool PrecedingUiOver { get; set; }
    public string Cursor => Environment.Mouse.cursor;

    // stage.mouseX/mouseY（論理 480×360 の整数ピクセル。表示拡大の逆変換は呼出し側）。
    public void SetStageMouse(int x, int y) => Environment.SetStageMouse(x, y);

    // 次のフレームでの窓の生成要求（原作の生成条件 esc_key + menuIcon.click_flag != false（:2155）の代わり。設計書§6.2 の起動時の操作と R）。
    // 要求はそのフレームの末尾で消える（:2166-2168）。
    public void RequestWindow() => _requested = true;

    public ProbeFrame RunFrame()
    {
        int frame = ++Frame;
        var player = Parent.myPC;
        Environment.Record(new FrameBegan(frame));

        // PlayScreen.as:1289-1292: mouse_x:int = stage.mouseX、mouse_y、over_flag=false、mouse_flag=ms_flag。
        Parent.mouse_x = AsNumber.ToInt32(Environment.StageMouseX);
        Parent.mouse_y = AsNumber.ToInt32(Environment.StageMouseY);
        bool over = false;
        Parent.mouse_flag = MsFlag;
        Environment.Record(new InputCaptured(Parent.mouse_x, Parent.mouse_y, Parent.mouse_flag));

        // ホスト独自: マップ描画（:1469 back_img・:1489 myMap.img の copyPixels）の位置で親 img を固定色で塗る。
        Parent.img.fillRect(Parent.img.rect, WindowProbeOptions.DefaultBackdropColor);

        // :1643 myPC.moveAction() の PlayerChara.as:62-63（座標の転記）→ :1647 button_flag=true。
        player.mouse_x = Parent.mouse_x;
        player.mouse_y = Parent.mouse_y;
        Environment.Record(new PcInputTransferred(player.mouse_x, player.mouse_y));
        player.button_flag = true;

        // :2151 先行UI の over 集約 → :2153-2165 窓が無ければ要求で生成（その回は更新しない）、有れば menuFrame（:2236-2249）。
        over = Aggregate(OverSource.PrecedingUi, over, PrecedingUiOver);
        if (Window is null)
        {
            if (_requested) Create(frame);
        }
        else
        {
            // ホスト独自: 存在中の要求は既存窓を書き換えない（所有者側の閉鎖経路、menuFrame の esc・アイコン :2241-2244 と
            // space キー :1509-1535 は持たない）。
            if (_requested) Environment.Record(new WindowRequestIgnored(WindowSerial));
            Environment.Record(new MoveBaseCalled(WindowSerial));
            // 生成 moveBase を呼ぶだけ（WindowBase.moveAction は原作どおり常に true で moveBase を呼ばないため使わない）。
            bool alive = AsOps.ToBoolean(AsOps.Call(Window, "moveBase"));
            Environment.Record(new MoveBaseReturned(WindowSerial, alive));
            if (alive)
            {
                LastUpdatedFrame = frame;
                over = Aggregate(OverSource.Window, over, AsOps.ToBoolean(AsOps.Get(Window, "over_flag")));
            }
            else
            {
                Window = null;
                ReleasedFrame = frame;
                Environment.Record(new WindowReleased(WindowSerial));
            }
        }
        _requested = false;

        // :2196-2199 over なら button_flag=false。:2212-2220 最後にカーソル（:2211 の Main.out_flag は常に偽＝ポインタは stage 内として扱う）。
        if (over) player.button_flag = false;
        Environment.Mouse.cursor = over ? MouseCursor.BUTTON : MouseCursor.AUTO;
        Environment.Record(new FrameEnded(frame));

        var records = Environment.TakeRecords();
        var sounds = records.OfType<SoundRequested>().Select(r => r.Number).ToArray();
        SoundRequestCount += sounds.Length;
        return new ProbeFrame(frame, records, sounds, Cursor);
    }

    // 完成画像（親 img、不透明 480×360）を RGBA8（行優先）で写す。Preview の Texture 更新用。
    public void CopyScreenRgba(Span<byte> destination)
    {
        if (destination.Length != Width * Height * 4)
            throw new ArgumentException($"RGBA8 の {Width}x{Height} 画像の長さではありません: {destination.Length}", nameof(destination));
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                uint stored = Parent.img.ReadStored(x, y);
                int i = (y * Width + x) * 4;
                destination[i] = (byte)(stored >> 16);
                destination[i + 1] = (byte)(stored >> 8);
                destination[i + 2] = (byte)stored;
                destination[i + 3] = (byte)(stored >> 24);
            }
    }

    // PlayScreen.over_flag += 子.over_flag（Boolean の加算＝両辺を数値化して加算し Boolean へ。右辺は常に評価する）。
    private bool Aggregate(OverSource source, bool over, bool added)
    {
        bool result = ((over ? 1 : 0) + (added ? 1 : 0)) != 0;
        Environment.Record(new OverAggregated(source, added, result));
        return result;
    }

    // :2159 new MenuWindow(this) の位置。背景は生成ごとに新しい埋込み画像（MenuWindow.as:25）。構築は MenuWindow.as:18-25 の順で、
    // 割当てと AS3 のコンストラクターの本体（:21 super() に当たる WindowBase の構築）→ myparent（:22）→ windowSet（:25）。
    // MenuWindow 固有の menus（:20）・項目・言語別タイトルは持たない。
    private void Create(int frame)
    {
        var background = BitmapData.FromEmbeddedSymbol(Environment, _options.Background.Width, _options.Background.Height, _background);
        var window = AsOps.Construct(_options.WindowClass, Environment)!;
        AsOps.Set(window, "myparent", Parent);
        AsOps.Call(window, "windowSet", background, _options.Title);
        Window = window;
        WindowSerial++;
        (CreatedFrame, LastUpdatedFrame, ReleasedFrame) = (frame, null, null);
        Environment.Record(new WindowCreated(WindowSerial));
    }

    // ホスト独自: 原作 Images のコンストラクター（Images.as:57-59 と :84-86）と同じ API 呼出しで effect を3倍化する。
    private static BitmapData TripledEffect(FlashEnvironment environment, StraightRgbaImage effect)
    {
        var colorTransform = new ColorTransform(1, 1, 1, 1, 0, 0, 0, 0);
        var matrix = new Matrix(1, 0, 0, 1, 0, 0);
        matrix.scale(3, 3);
        var raw = BitmapData.FromEmbeddedSymbol(environment, effect.Width, effect.Height, effect.ToPremultipliedArgb());   // new img_effect(0,0)
        var tripled = new BitmapData(environment, raw.width * 3, raw.height * 3, true, 0);
        tripled.draw(raw, matrix, colorTransform, BlendMode.NORMAL, new Rectangle(0, 0, raw.width * 3, raw.height * 3), false);
        return tripled;
    }
}
