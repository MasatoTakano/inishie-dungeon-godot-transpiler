namespace As3Transpiler.Runtime;

// ホストが所有する1プレイヤー分の環境（stage・stageマウス・Mouse.cursor・記録・乱数・時計・資産ほかホストの口）。
// プロセス全体の静的可変状態にしないため、Sprite等は構築時に受け取った環境だけを参照する。
//
// AS3 で静的だがプレイヤー単位の状態を持つ型（Mouse・IME・Capabilities）は、型と同じ名前の公開プロパティに実体を持つ
// （AS3 の `Mouse.cursor = v` は、生成物では `this.__as3_environment.Mouse.cursor = v`）。
//
// ホストの口と駆動の口の形は、Godot での起動の plan（docs/superpowers/plans/2026-12-01-as3-transpiler-godot-launch.md）§3 の契約。
public sealed class FlashEnvironment
{
    private readonly List<FlashRecord> _records = new();
    private int _bitmapCount;

    public FlashEnvironment()
    {
        Mouse = new Mouse(this);
        IME = new IME();
        Capabilities = new Capabilities();
        Stage = new Stage(this);
    }

    // スクリプトのグローバルオブジェクト（設計 §4.7）。AS3 のグローバルオブジェクトはスクリプトごとに1つで dynamic。原作の SWF は
    // 1 クラス = 1 スクリプトなので、生成物はクラス名で引く。宣言のない裸の名前への代入がここに動的なプロパティを作り、プレイヤーの
    // 寿命の間（実体・呼出しをまたいで）残る。AsOps.GetLex・SetLex が読み書きする。
    private readonly Dictionary<string, AsObject> _globals = new(StringComparer.Ordinal);
    public AsObject __as3_global(string script) => _globals.TryGetValue(script, out var global) ? global : _globals[script] = new AsObject();

    public Mouse Mouse { get; }
    public IME IME { get; }
    public Capabilities Capabilities { get; }

    // 表示リストの根（AS3 の stage）。環境に1つ。
    public Stage Stage { get; }

    // ---- ホストの口（ホストが供給する。未設定のまま使われると AsNotImplementedException。Trace と UncaughtError は下の注）

    // 乱数の種。Math.random（avmplus の手順。AvmRandom）の最初の呼出しで使う。avmplus は Math のクラスの構築のときに性能カウンターで
    // 初期化する（core/MathClass.cpp:27-33）。決定的にするため、種はホストが決める（Godot は起動の時刻、テストは固定。R4）。
    public uint? RandomSeed { get; set; }

    // 時計の口。getTimer が呼ぶ（プレイヤーの起動からのミリ秒）。Host はフレームから決める（int(フレーム × 1000 / 30)。R4）。
    public Func<int>? Timer { get; set; }

    // 今の時刻の口（1970-01-01 UTC からのミリ秒）。`new Date()` が呼ぶ。Host は起動の時刻 + getTimer（遊びの記録が起動の時刻を残し、再生で
    // 同じ値になる: plan「実機プレイで B10 まで」§3）。
    public Func<double>? Clock { get; set; }

    // 時間帯の口。Date の地方時の読み（getMonth ほか）が、今の時刻の時差を決めるのに使う（Flash Player は OS の時間帯。Ruffle は
    // locale.get_timezone）。Host は既定でその機械の時間帯。
    public TimeZoneInfo? TimeZone { get; set; }

    // trace の出力先。リリース版の Flash Player は trace を表示しないので、未設定なら捨てる。
    public Action<string>? Trace { get; set; }

    // 資産の口。資産のクラス（BitmapData・Sound・MovieClip を継承するクラス）の構築が、クラス名を渡して中身を受け取る。
    public IFlashAssets? Assets { get; set; }

    // 保存の口（SharedObject）。
    public IFlashSave? Save { get; set; }

    // データの口（URLLoader.load）。
    public IFlashData? Data { get; set; }

    // 通信の口（URLLoader.load のデータ付きの POST）。
    public IFlashNet? Net { get; set; }

    // 音の口（Sound・SoundChannel。Godot での起動の設計 §4.5）。
    public IFlashAudio? Audio { get; set; }

    // 読込みの情報（SWF の大きさと起動の引数。LoaderInfo が読む）。
    public FlashMovie? Movie { get; set; }

    // AS3 の Error が、リスナー・フレームスクリプト・タイムラインの構築の外へ出たとき（Flash Player は記録して次へ進む。Ruffle f442d833
    // core/src/avm2.rs:687-706 uncaught_error）。未設定なら、その例外を外へ出す（Runtime だけのテストは例外で気付く）。
    public Action<FlashUncaughtError>? UncaughtError { get; set; }

    // クリップボード（Flash Player の UI の口の clipboard_content・set_clipboard_content: Ruffle f442d833 core/src/backend/ui.rs:114-123）。
    // 入力欄の Copy・Cut が書き、Paste が読む（Text.cs）。中身は Host が持つ値で、外から来る値は Host が入力として入れる（GodotHost は貼り付け
    // 先のある Ctrl+V のときに OS のクリップボードを読んで入力の列に足し、遊びの記録の再生も同じ値になる: plan「実機プレイで B10 まで」§3・Task 6）。
    public string Clipboard { get; set; } = "";

    // Copy・Cut がクリップボードを書いたとき（GodotHost が OS のクリップボードへ写す。Host/Run は置かない）。
    public Action<string>? ClipboardWritten { get; set; }

    // ブラウザの遷移の口（navigateToURL が要求の url を渡す。Flash Player の navigator の navigate_to_url: Ruffle f442d833
    // core/src/backend/navigator.rs:288-306）。window は渡さない（desktop の player は見ない: frontend-utils/src/backends/navigator.rs:148-149）。
    // Host/Run はログに書き、GodotHost は OS のブラウザで開く（plan「原作のリプレイ」§1.3）。
    public Action<string>? NavigateToUrl { get; set; }

    // 描画の記録の口（設計 §4.4。plan「GodotHost の 60fps 表示」§2 の 1）。copyPixels・fillRect が描いた後に、解決した引数と画像を渡す。
    // 未設定なら渡さない（今と同じ）。Records・RecordsEnabled とは別（長い実行で記録を止めても渡す）。
    public IFlashDrawRecorder? DrawRecorder { get; set; }

    // ---- 記録

    // 記録するか（既定は記録する）。Host は長く動かすとき false にして、記録をためない（1 フレームに約 80 件。設計 §4.1）。
    public bool RecordsEnabled { get; set; } = true;

    // カーソル書込み・描画要求・ホスト独自の記録を発生順に1列で保持する（前回の TakeRecords 以後の分）。
    public IReadOnlyList<FlashRecord> Records => _records;

    public void Record(FlashRecord record)
    {
        if (RecordsEnabled) _records.Add(record);
    }

    // 保持している記録を発生順に取り出して空にする。ホストがフレームごとに消費し、長時間の駆動（Preview）で記録を溜め続けない。
    // 戻り値は取り出した時点の複製で、後の記録で変わらない。
    public IReadOnlyList<FlashRecord> TakeRecords()
    {
        var taken = _records.ToArray();
        _records.Clear();
        return taken;
    }

    // 画像識別子は環境内の構築順（1始まり）。
    internal int NextBitmapId() => ++_bitmapCount;

    internal int StageMouseXTwips { get; private set; }
    internal int StageMouseYTwips { get; private set; }

    // AS3の stage.mouseX/mouseY に相当する、等倍表示の整数device pixel。mouseXの導出は整数device pixelへ丸めた
    // stage位置から行う（補助根拠: Ruffle f442d833 core/src/display_object.rs:1558-1580 local_mouse_position、
    // render/src/matrix.rs:202-212,301-313 round_to_i32）。非整数は表示倍率と丸めに依存し確定できないため、引数を
    // 整数に限る。表示拡大を論理座標の整数へ戻すのはホストの入力変換の責務。読取りはAS3と同じNumber。
    public double StageMouseX => Twips.ToPixels(StageMouseXTwips);
    public double StageMouseY => Twips.ToPixels(StageMouseYTwips);

    public void SetStageMouse(int x, int y)
    {
        int xTwips = Twips.FromPixels(x);
        int yTwips = Twips.FromPixels(y);
        StageMouseXTwips = xTwips;
        StageMouseYTwips = yTwips;
    }

    // 資産の口を引く。未設定は、ホストがまだ無いことを表す未実装。
    internal IFlashAssets RequireAssets(string className) =>
        Assets ?? throw new AsNotImplementedException($"資産の口（FlashEnvironment.Assets）が未設定: {className}");

    // ---- 乱数（avmplus の Math.random。AvmRandom.cs）
    private AvmRandom? _random;

    internal double NextRandom()
    {
        if (_random is null)
        {
            uint seed = RandomSeed ?? throw new AsNotImplementedException("乱数の種（FlashEnvironment.RandomSeed）が未設定");
            _random = new AvmRandom(seed);
        }
        return _random.Next();
    }

    // ---- 文書クラス（タイムラインの根。LoaderInfo の根）と LoaderInfo
    private LoaderInfo? _rootLoaderInfo;
    private LoaderInfo? _stageLoaderInfo;

    // 文書クラスの実体（Host が割り当てて stage へ置いたもの）。無ければ null。
    public MovieClip? Root { get; private set; }

    // Host が文書クラスを割り当てたときに呼ぶ。stage の子（深さ 0）にし、根の LoaderInfo の持ち主にする。最初のフレームの Construct の段で、
    // construct を呼ぶ（AS3 の構築の本体。Ruffle f442d833 core/src/context.rs:359-443・movie_clip.rs:2586-2648）。
    public void __as3_SetRoot(MovieClip root, Action construct)
    {
        if (Root is not null) throw new InvalidOperationException("文書クラスは環境に 1 つです。");
        Root = root;
        root.AwaitConstruction(construct, manual: false);
        Stage.addChild(root);
    }

    internal LoaderInfo RootLoaderInfo => _rootLoaderInfo ??= new LoaderInfo(this);
    internal LoaderInfo StageLoaderInfo => _stageLoaderInfo ??= new LoaderInfo(this);

    // ---- SharedObject（名前とパスごとに 1 つ。Save.cs）
    internal Dictionary<string, SharedObject> SharedObjects { get; } = new(StringComparer.Ordinal);

    // ---- フレームの段（FrameLifecycle.cs）と enterFrame の broadcast の一覧（Events.cs）
    internal FramePhase Phase { get; set; } = FramePhase.Idle;

    // enterFrame のリスナーを足したことのある DisplayObject（最初に足した順。強い参照。設計 §4.1）。
    private readonly List<DisplayObject> _enterFrameBroadcast = new();
    private readonly HashSet<DisplayObject> _enterFrameBroadcastSet = new(ReferenceEqualityComparer.Instance);

    internal void RegisterEnterFrame(DisplayObject target)
    {
        if (_enterFrameBroadcastSet.Add(target)) _enterFrameBroadcast.Add(target);
    }

    internal IReadOnlyList<DisplayObject> EnterFrameBroadcast => _enterFrameBroadcast;

    // ---- 再生中の SoundChannel（始めた順。Ruffle f442d833 core/src/backend/audio.rs の AudioManager.sounds。Sound.cs）。play で末尾へ足し、
    // stop で外し（swap_remove）、SoundChannel.__as3_UpdateSounds が終わった物を外す（retain）。
    internal List<SoundChannel> Sounds { get; } = new();

    // ---- 非同期の完了の待ち行列（§3 の契約 3）。URLLoader.load が積み、Host が次のフレームの Idle の段で、積まれた順に配る。
    private List<Action> _pendingCompletions = new();

    internal void QueueCompletion(Action deliver) => _pendingCompletions.Add(deliver);

    // 今までに積まれた完了を、積まれた順に配る（配る間に積まれたものは、次の呼出しで配る）。戻りは配った数。
    public int __as3_DeliverCompletions()
    {
        var pending = _pendingCompletions;
        _pendingCompletions = new();
        foreach (var deliver in pending) deliver();
        return pending.Count;
    }

    public int __as3_PendingCompletions => _pendingCompletions.Count;

    // ---- 通信の口の要求（番号 → 送った URLLoader。plan「オンラインサーバ Phase 0」§1.1）。URLLoader.load が足し、close と __as3_CompleteNet が外す。
    private readonly Dictionary<int, URLLoader> _netRequests = new();

    internal int SendNet(URLLoader loader, FlashNetRequest request)
    {
        var net = Net ?? throw new AsNotImplementedException("通信の口（FlashEnvironment.Net）が未設定");
        int id = net.Send(request);
        _netRequests.Add(id, loader);
        return id;
    }

    internal void CancelNet(int id)
    {
        _netRequests.Remove(id);
        Net!.Cancel(id);
    }

    // ホストが着いた応答を渡す（フレームの Idle の段。データの口の完了と同じ段の考え）。送った URLLoader へ配る。close でやめた要求と、配った後の
    // 同じ番号は配らない。
    public void __as3_CompleteNet(FlashNetResponse response)
    {
        if (_netRequests.Remove(response.Id, out var loader)) loader.Receive(response);
    }

    // AS3 の Error を、捕まえられなかった Error として口へ渡す。口が無ければ false（呼び手が外へ出す）。
    internal bool ReportUncaught(Exception exception, string context)
    {
        if (UncaughtError is null || !AsError.TryWrap(exception, out var error)) return false;
        UncaughtError(new FlashUncaughtError(error, context, exception));
        return true;
    }
}

// 捕まえられなかった AS3 の Error（Context は Ruffle の uncaught_error の付記に当たる、どこで起きたかの文）。Thrown は投げられた例外
// そのもの（スタックトレースが投げた所を指す）。C# の実行時の例外を AsError.TryWrap が包んだときの Error は、投げていないのでスタック
// トレースを持たない（ホストは位置を Thrown から読む）。
public sealed record FlashUncaughtError(AsError Error, string Context, Exception Thrown);

// 資産の口（設計 §4.5）。クラス名は AS3 の単純名（`img_title`・`Snd34`・`door_mc`）。供給は段2・段3のホスト。
public interface IFlashAssets
{
    // 埋込み画像。そのクラスに画像のシンボルが無ければ null（BitmapData の通常の構築になる）。
    BitmapAsset? Bitmap(string className);

    // 埋込み音。中身はホストだけが読む不透明な値（無ければ null）。音の口（IFlashAudio）へそのまま渡す。
    object? Sound(string className);

    // タイムラインのシンボル（文書クラス Main は SWF の主タイムライン）。無ければ null（空の 1 フレームのタイムライン）。
    TimelineSymbol? MovieClip(string className);
}

// 埋込み画像の中身。SWF の格納値（乗算済み ARGB。行優先）。SourceHasAlpha は、元のタグが α を持つ形か（DefineBitsLossless の
// format 5 の不透明な画像は false。PNG の色の型 2〔RGB〕）。透過かどうか（transparent）の決め方は、設計 §4.4（Task 4）。
public sealed record BitmapAsset(int Width, int Height, uint[] PremultipliedArgb, bool SourceHasAlpha = true);

// 保存の口（SharedObject）。中身は Runtime が直列化した文字列（Save.cs の形）。名前とパスは getLocal の引数のまま。
public interface IFlashSave
{
    string? Read(string name, string localPath);
    void Write(string name, string localPath, string contents);
}

// データの口（URLLoader.load）。URL は URLRequest.url のまま（原作は `data\inishieFirst.xml`）。無ければ null。
public interface IFlashData
{
    byte[]? Read(string url);
}

// 通信の口（URLLoader.load のデータ付きの POST。plan「オンラインサーバ Phase 0」§1.1）。応答は、ホストが FlashEnvironment.__as3_CompleteNet で返す
// （フレームの Idle の段）。
public interface IFlashNet
{
    int Send(FlashNetRequest request);   // 送る。戻りは要求の番号（ホストが決める）
    void Cancel(int id);                 // 送っている要求をやめる（後で着いた応答はホストが捨てる）
}

// 送る要求。Url は URLRequest.url のまま、Body は本文の byte 列。
public sealed record FlashNetRequest(string Url, string Method, string ContentType, byte[] Body);

// 着いた応答。Status は HTTP の状態、Body が null は通信の失敗（つながらない・途中で切れた）。
public sealed record FlashNetResponse(int Id, int Status, byte[]? Body);

// 音の口（§3 の契約 2。Godot での起動の設計 §4.5）。口は鳴らすことと音の長さだけを持つ。再生の終わり（SOUND_COMPLETE）と位置は、Runtime が
// 音の長さと時計の口（Timer。Host はフレームから決める）から決める（実時間の再生に依らず、入力の列だけで配るフレームが決まる）。
//  - Play: 再生を始めて、再生の番号（ホストが決める）を返す。sound は資産の口の音か Load の戻り。startTime はミリ秒（0 以上で、音の長さ以下）、
//    loops は再生の回数（1 以上。各回は startTime から鳴らす）。volume・pan は SoundChannel の変換（volume は百分率 ÷ 100）。
//  - Stop・SetTransform: 番号の再生を止める・音量と左右を変える。
//  - Length: 音の長さ（ミリ秒。標本の数 × 1000 / 周波数。Ruffle f442d833 core/src/backend/audio/mixer.rs:674-684）。ホストが違っても同じ値を
//    返す（Host は HostSound の長さ: SWF の DefineSound・MP3 の Xing/Info）。
//  - Load: URL（`./bgm/xxx.mp3`）の音を読む（同期。ホストが `bgm/` のファイルへ解決する）。ファイルが無ければ null（Runtime は読込みの
//    失敗にし、その音の Play を口へ渡さない）。ホストが扱わない形の URL は未実装の印（AsNotImplementedException）。
public interface IFlashAudio
{
    int Play(object sound, double startTime, int loops, double volume, double pan);
    void Stop(int channel);
    void SetTransform(int channel, double volume, double pan);
    double Length(object sound);
    object? Load(string url);
}

// 描画の記録の口（設計 §4.4）。観測だけで、戻りは無く、Runtime の状態（Records・BitmapData の Id・乱数）に触れない。AS3 の Error・部分の印で
// 止まった呼出しと、ほかの書込み（draw・setPixel・floodFill・threshold・merge）は渡さない。画像は渡した時点の画素で、口の側が要る分を写して
// 持つ（同じフレームの後の書込みで変わる）。値は画素の手順（BitmapPixels.CopyPixels・FillRect）の引数と同じ:
//  - sourceRect・rect は round_to_even の後（半開区間。範囲の外へ出ることも、copyPixels では幅・高さが負のこともある）。
//  - destX・destY・alphaX・alphaY は ToInt32 の後（alphaPoint の null は (0, 0)）。
//  - alpha は、元と同じ画像で原点が元の矩形の左上の形（通常の形。画素の手順が alpha の無い形と同じ）なら null。
//  - color は AS3 の値（格納値は先の透過で決まる）。
public interface IFlashDrawRecorder
{
    void CopyPixels(BitmapData target, BitmapData source, PixelRegion sourceRect, int destX, int destY, BitmapData? alpha, int alphaX, int alphaY,
        bool mergeAlpha);

    void FillRect(BitmapData target, PixelRegion rect, uint color);
}

// 読込みの情報（Host が SWF の値で作る）。BytesTotal は SWF のファイルの大きさ（圧縮したまま）。Parameters は起動の引数（FlashVars）。
public sealed record FlashMovie(uint BytesTotal, IReadOnlyDictionary<string, string> Parameters);
