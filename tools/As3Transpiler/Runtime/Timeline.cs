using System.Text.RegularExpressions;

namespace As3Transpiler.Runtime;

// タイムライン（Godot での起動の設計 §4.1 の「文書クラスの構築」「タイムライン」）。SWF のタイムラインのタグの値は Host が持ち
// （Host/SwfTimeline.cs。設計 §2）、Runtime はその値で子を置き・外し・構築し、フレームのスクリプトを走らせる。
// 規則の根拠は Ruffle f442d833（行は各所のコメント。core/src/display_object/movie_clip.rs は以下 movie_clip.rs）。
// 原作に無い形（逆向きの goto・ラベル・2 フレーム以上の最後のフレームからの戻り・FrameScripts の段の中の今のフレームへの登録）は部分の印。

// ---- タイムラインのシンボル（DefineSprite・主タイムライン）
public sealed class TimelineSymbol
{
    // frames[0] がフレーム 1 のタグ（タグの順）。
    public TimelineSymbol(int id, IReadOnlyList<IReadOnlyList<TimelineTag>> frames)
    {
        if (frames.Count == 0) throw new ArgumentException("フレームが 1 つも無いタイムラインは作れません。", nameof(frames));
        Id = id;
        Frames = frames;
    }

    public int Id { get; }
    public IReadOnlyList<IReadOnlyList<TimelineTag>> Frames { get; }
    public int FrameCount => Frames.Count;

    // シンボルの無い MovieClip（AS3 の `new MovieClip()`・シンボルの無いクラス）と、子を置かない 1 フレームのシンボル。
    public static TimelineSymbol Empty(int id = -1) => new(id, [Array.Empty<TimelineTag>()]);
}

public abstract record TimelineTag(int Depth);

// PlaceObject（新しい子を置く形だけ。原作の SWF に、置いてある子を動かす・置き換える形は無い）。
public sealed record TimelinePlace(int Depth, TimelineCharacter Character, string? Name, TimelineMatrix Matrix) : TimelineTag(Depth);

// RemoveObject。
public sealed record TimelineRemove(int Depth) : TimelineTag(Depth);

// PlaceObject の行列（a・b・c・d は拡大と回転〔SWF の 16.16 の固定小数点を数にしたもの〕、移動は twips）。
public readonly record struct TimelineMatrix(double A, double B, double C, double D, int TxTwips, int TyTwips)
{
    public static TimelineMatrix Identity => new(1, 0, 0, 1, 0, 0);
}

// twips の矩形（SWF の RECT）。
public readonly record struct TwipsRect(int XMin, int XMax, int YMin, int YMax);

// タイムラインの子の中身。Create は、割り当てただけ（AS3 の構築の前）の表示物を作る。
public abstract record TimelineCharacter(int Id)
{
    internal abstract DisplayObject Create(FlashEnvironment environment);
}

// クラスの無い DefineSprite（`loading`・`load_bar`）。MovieClip になる。
public sealed record TimelineSpriteCharacter(int Id, TimelineSymbol Symbol) : TimelineCharacter(Id)
{
    internal override DisplayObject Create(FlashEnvironment environment) => MovieClip.FromTimeline(environment, Symbol);
}

// DefineBitsLossless（`img_door`・`img_loading`）。Bitmap になる。画像は、結び付いたクラス（BitmapData の派生）の実体（Host が作る）。
// 構築は置いたとき（Enter の段か goto の中）。構築の AS3 の Error は記録して続ける（Ruffle f442d833 core/src/display_object/bitmap.rs:313-389
// post_instantiation: "Error running AVM2 construction for bitmap data" を記録し、寸法 0 の破棄済みの BitmapData〔BitmapData::dummy〕のまま
// 続ける）。Runtime は構築に失敗した物を持てない（AsOps.Construct は割当てと構築を一緒に行う）ので、画像の無い Bitmap にする。描かないのは
// 同じで、AS3 から読む bitmapData は違う（原作のタイムラインの画像は名前が無く、AS3 から読まない）。
public sealed record TimelineBitmapCharacter(int Id, string ClassName, Func<FlashEnvironment, BitmapData> CreateBitmapData) : TimelineCharacter(Id)
{
    internal override DisplayObject Create(FlashEnvironment environment)
    {
        BitmapData? bitmapData = null;
        try
        {
            bitmapData = CreateBitmapData(environment);
        }
        catch (Exception exception)
        {
            if (!environment.ReportUncaught(exception, "Error running AVM2 construction for bitmap data")) throw;
        }
        return new Bitmap(environment, bitmapData);
    }
}

// DefineShape（読込みのバー・エラーの枠）。TimelineShape になる。図形の記録は SWF の SHAPERECORD の順（座標は twips の絶対値）。
// 塗りの色は 0xAARRGGBB（乗算していない）。描くのは表示リストの合成（設計 §4.4。Task 4）。
public sealed record TimelineShapeCharacter(int Id, TwipsRect Bounds, IReadOnlyList<uint> FillColors, IReadOnlyList<TimelineShapeRecord> Records)
    : TimelineCharacter(Id)
{
    internal override DisplayObject Create(FlashEnvironment environment) => new TimelineShape(environment, this);
}

public enum TimelineShapeRecordKind
{
    // 塗りの指定と筆の移動（Fill0・Fill1 は 1 始まりの塗りの番号。0 は塗らない）。
    Move,
    Line,
    Curve,
}

public readonly record struct TimelineShapeRecord(TimelineShapeRecordKind Kind, int X, int Y, int ControlX = 0, int ControlY = 0, int Fill0 = 0, int Fill1 = 0);

// DefineEditText（`load_size`・`error_text`・エラーの見出し）。TextField になる。色は 0xAARRGGBB。Align は SWF の値（0 左・1 右・2 中・3 両端）。
// HTML の初期テキストは、空の段落（`<p …></p>`）だけを受ける（原作の SWF の形。ほかは部分の印）。
public sealed record TimelineEditTextCharacter(int Id, TwipsRect Bounds, int FontId, int FontHeightTwips, uint ColorArgb, int Align, int LeadingTwips,
    bool Html, bool WordWrap, bool Multiline, bool ReadOnly, bool NoSelect, bool UseOutlines, string? InitialText) : TimelineCharacter(Id)
{
    private static readonly Regex EmptyParagraph = new("^<p( [^>]*)?></p>$", RegexOptions.CultureInvariant);

    internal override DisplayObject Create(FlashEnvironment environment)
    {
        var field = new TextField(environment) { __as3_bounds = Bounds };
        if (InitialText is { } text)
        {
            if (Html && !EmptyParagraph.IsMatch(text)) throw new AsNotImplementedException($"空の段落でない HTML の初期テキスト（DefineEditText {Id}）");
            field.text = Html ? "" : text;
        }
        return field;
    }
}

// タイムラインが置いた図形。AS3 の flash.display.Shape に当たるが、原作は Shape の型を使わないので、AS3 から見えない型にする。
public sealed class TimelineShape : DisplayObject
{
    internal TimelineShape(FlashEnvironment environment, TimelineShapeCharacter character) : base(environment) => __as3_character = character;

    public TimelineShapeCharacter __as3_character { get; }
}

// ---- DisplayObject のタイムラインの印と段
public abstract partial class DisplayObject
{
    private Action? _constructBody;

    // タイムラインが置いた物の中身・名前・深さ・置いたときの行列（Host と表示リストの合成が読む。AS3 が作った物は null・0・単位行列）。
    // x・y は行列の移動を twips のまま入れる。拡大・回転（a・b・c・d）の格納と scaleX の読み書きは設計 §4.4（Task 4）。
    public TimelineCharacter? __as3_timelineCharacter { get; private set; }
    public string? __as3_timelineName { get; private set; }
    public int __as3_depth { get; private set; }
    public TimelineMatrix __as3_placeMatrix { get; private set; } = TimelineMatrix.Identity;

    // AS3 が作った物・AS3 の addChild・removeChild を受けた物（Ruffle placed_by_avm2_script。
    // core/src/avm2/globals/flash/display/display_object_container.rs:94-114・display_object.rs:34-56）。タイムラインが外しても、親の
    // プロパティを null にしない。
    internal bool PlacedByScript { get; set; } = true;

    // タイムラインが置いて、まだ AS3 の構築をしていない（Ruffle の object2 が無い）。文書クラスも Host が割り当ててから構築するまで。
    public bool __as3_awaitingConstruction { get; private set; }

    // 構築していない親に置かれた子（Ruffle manual_frame_construct。movie_clip.rs:1526-1529）。親の Sprite の構築が構築する。
    internal bool ManualConstruct { get; private set; }

    // 次の Enter の段を 1 回飛ばす（AS3 から作った MovieClip。Ruffle display_object.rs:34-56 の set_skip_next_enter_frame）。
    internal bool SkipNextEnterFrame { get; set; }

    internal void AwaitConstruction(Action? body, bool manual)
    {
        __as3_awaitingConstruction = true;
        ManualConstruct = manual;
        _constructBody = body;
    }

    internal void InitializeFromTimeline(TimelinePlace place)
    {
        __as3_timelineCharacter = place.Character;
        __as3_timelineName = place.Name;
        __as3_depth = place.Depth;
        __as3_placeMatrix = place.Matrix;
        _xTwips = place.Matrix.TxTwips;
        _yTwips = place.Matrix.TyTwips;
        PlacedByScript = false;
    }

    // 構築する（Ruffle movie_clip.rs:2111-2131 construct_as_avm2_object → display_object.rs:2378-2400 on_construction_complete）。
    // 構築の本体の AS3 の Error は記録して続ける（Ruffle は constructor_failed を立て、名前の付いた子のプロパティの書込みへ進む）。
    internal void Construct()
    {
        __as3_awaitingConstruction = false;
        var body = _constructBody;
        _constructBody = null;
        try
        {
            body?.Invoke();
        }
        catch (Exception exception)
        {
            if (!__as3_environment.ReportUncaught(exception, "Error running AVM2 construction for movie clip")) throw;
        }
        if (!PlacedByScript && __as3_timelineName is { } name && parent is { } owner) SetOnParentField(owner, name);
    }

    // 名前の付いた子を、親のプロパティへ入れる（Ruffle display_object.rs:2421-2448 set_on_parent_field。書込みの Error は記録して続ける）。
    private void SetOnParentField(DisplayObjectContainer owner, string name)
    {
        try
        {
            AsOps.Set(owner, name, this);
        }
        catch (Exception exception)
        {
            if (!__as3_environment.ReportUncaught(exception, $"Error setting AVM2 child named \"{name}\"")) throw;
        }
    }

    // ---- フレームの段（FrameLifecycle。既定は何もしない）
    internal virtual void EnterFrame() { }

    internal virtual void ConstructFrame()
    {
        if (__as3_awaitingConstruction) Construct();
    }

    internal virtual void RunFrameScripts() { }
}

// ---- 子の深さとタイムラインの置き・外し
public abstract partial class DisplayObjectContainer
{
    // タイムラインの子の深さ（Ruffle の depth list）。AS3 が置いた子は入らない。
    private readonly SortedDictionary<int, DisplayObject> _depths = new();
    private bool _runningConstructFrame;

    // ホスト用: 深さの子。
    public DisplayObject? __as3_childAtDepth(int depth) => _depths.TryGetValue(depth, out var child) ? child : null;

    // AS3 の removeChild・別の親への addChild（Ruffle display_object_container.rs:94-114: placed_by_avm2_script を立ててから外す）。
    internal void DetachChild(DisplayObject child)
    {
        child.PlacedByScript = true;
        RemoveFromDepths(child);
        _children.Remove(child);
        child.parent = null;
    }

    private void RemoveFromDepths(DisplayObject child)
    {
        if (child.__as3_timelineCharacter is not null && _depths.TryGetValue(child.__as3_depth, out var atDepth) && ReferenceEquals(atDepth, child))
            _depths.Remove(child.__as3_depth);
    }

    // タイムラインの子を置く（Ruffle movie_clip.rs:1499-1579 instantiate_child。深さに子がいれば置かない）。深さの上で一番近い子の前へ入れ、
    // 無ければ末尾（Ruffle container.rs:811-858 replace_at_depth）。置いた MovieClip は、その場でフレーム 1 へ進む（enter_frame）。
    internal void InstantiateTimelineChild(TimelinePlace place)
    {
        if (_depths.ContainsKey(place.Depth)) return;
        var child = place.Character.Create(__as3_environment);
        child.InitializeFromTimeline(place);
        child.AwaitConstruction(child is MovieClip clip ? clip.ConstructFromTimeline : null, manual: __as3_awaitingConstruction);
        var above = _depths.FirstOrDefault(entry => entry.Key > place.Depth).Value;
        int index = above is null ? -1 : _children.IndexOf(above);
        _depths[place.Depth] = child;
        child.parent = this;
        if (index < 0) _children.Add(child);
        else _children.Insert(index, child);
        child.EnterFrame();
    }

    // タイムラインの RemoveObject（Ruffle movie_clip.rs:4524-4545）。AS3 が置いた子は深さの表からだけ外す。タイムラインの子は表示から
    // 外し、名前の付いた子なら、親のプロパティが null・undefined でなければ null にする（Ruffle container.rs:729-797。読取りの
    // Error は握りつぶし、書込みの Error は記録して続ける）。戻りは外した子（無ければ null）。
    internal DisplayObject? RemoveTimelineChildAt(int depth)
    {
        if (!_depths.TryGetValue(depth, out var child)) return null;
        _depths.Remove(depth);
        if (child.PlacedByScript) return child;
        _children.Remove(child);
        if (child.__as3_timelineName is { } name) NullParentField(name);
        child.parent = null;
        return child;
    }

    private void NullParentField(string name)
    {
        object? current;
        try
        {
            current = AsOps.Get(this, name);
        }
        catch (Exception exception) when (AsError.TryWrap(exception, out _))
        {
            return;
        }
        if (current is null or AsUndefined) return;
        try
        {
            AsOps.Set(this, name, null);
        }
        catch (Exception exception)
        {
            if (!__as3_environment.ReportUncaught(exception, $"Error setting AVM2 child named \"{name}\" to null")) throw;
        }
    }

    // AS3 の Sprite の構築の中の constructChildren（Ruffle sprite.rs:56-72）: 子の Construct の段を回す（構築していない子を構築する）。
    private protected void ConstructChildren()
    {
        _runningConstructFrame = true;
        try
        {
            foreach (var child in _children.ToArray()) child.ConstructFrame();
        }
        finally
        {
            _runningConstructFrame = false;
        }
    }

    // Enter の段: 子を後ろから（Ruffle movie_clip.rs:2533-2556。Sprite も Ruffle では MovieClip）。飛ばす印は子へ伝える。
    internal override void EnterFrame()
    {
        bool skip = SkipNextEnterFrame;
        var children = _children.ToArray();
        for (int i = children.Length - 1; i >= 0; i--)
        {
            if (skip) children[i].SkipNextEnterFrame = true;
            children[i].EnterFrame();
        }
        if (skip) SkipNextEnterFrame = false;
        else EnterOwnFrame();
    }

    // 自分のタイムラインを進める（MovieClip）。
    private protected virtual void EnterOwnFrame() { }

    // Construct の段（Ruffle movie_clip.rs:2586-2648）: 構築していなければ自分を構築する（子は自分の Sprite の構築が構築する）。構築済みなら、
    // 子の段を回す（構築していない子のうち、構築していない親に置かれた子と、constructChildren の途中の子は飛ばす）。
    internal override void ConstructFrame()
    {
        if (__as3_awaitingConstruction) Construct();
        else
            foreach (var child in _children.ToArray())
            {
                if (child.__as3_awaitingConstruction && (_runningConstructFrame || child.ManualConstruct)) continue;
                child.ConstructFrame();
            }
    }

    // FrameScripts の段（Ruffle movie_clip.rs:2650-2656・display_object.rs:2450-2457）: 自分のスクリプトの後に子へ。
    internal override void RunFrameScripts()
    {
        foreach (var child in _children.ToArray()) child.RunFrameScripts();
    }
}

// flash.display.MovieClip（dynamic）。タイムラインの状態（フレーム・再生・フレームスクリプト）を持つ。原作は Main（5 フレームの文書クラス）が
// addFrameScript・gotoAndPlay・gotoAndStop・stop を使う（Main.as:203・:242 ほか）。
[As3Package("flash.display")]
[As3Dynamic]
public class MovieClip : Sprite
{
    private TimelineSymbol? _timeline;
    private int _currentFrame;
    private bool _playing = true;
    private readonly Dictionary<int, AsFunction> _frameScripts = new();
    private int _queuedScriptFrame;
    private int? _lastQueuedScriptFrame;
    private bool _hasPendingScript;
    private bool _executingFrameScript;
    private (int Frame, bool Play)? _queuedGoto;
    private List<TimelinePlace>? _queuedPlaces;

    // 割当てと直接の `new MovieClip()`（AS3 の引数は 0 個）。
    public MovieClip(FlashEnvironment environment) : base(environment) { }

    internal static MovieClip FromTimeline(FlashEnvironment environment, TimelineSymbol symbol) => new(environment) { _timeline = symbol };

    // AS3 のコンストラクターの本体（plan §3 の契約 7）。AS3 から作った MovieClip（タイムラインが置いた物と文書クラスでない物）は、ここで
    // フレーム 1 の子を置き、次の Enter の段を 1 回飛ばす（Ruffle display_object.rs:34-56 initialize_for_allocator）。それから Sprite の構築
    // （置いた子の構築）。派生のクラスのタイムラインは資産の口から受け取る。
    // 印は、派生のクラスのタイムラインを資産の口から引く所（下の Timeline）に当たる。AS3 から作った物はこの構築で、文書クラスは最初の Enter の段
    // （EnterOwnFrame）で先に引く。
    [As3PartialStub("資産の口（FlashEnvironment.Assets）が未設定のときの、派生のクラスのタイムライン（文書クラスは最初の Enter の段で引く）")]
    protected void __as3_construct_MovieClip()
    {
        if (_currentFrame == 0)
        {
            EnterOwnFrame();
            SkipNextEnterFrame = true;
        }
        __as3_construct_Sprite();
    }

    // タイムラインが置いた MovieClip の構築（クラスの無い DefineSprite。AS3 の MovieClip のコンストラクター）。
    internal void ConstructFromTimeline() => __as3_construct_MovieClip();

    // ホスト用: タイムライン（派生のクラスは資産の口から。まだ引いていなければ null）・今のフレーム（1 始まり。進む前は 0）・再生中か。
    public TimelineSymbol? __as3_timeline => _timeline;
    public int __as3_currentFrame => _currentFrame;
    public bool __as3_isPlaying => _playing;

    private TimelineSymbol Timeline => _timeline ??= GetType() == typeof(MovieClip)
        ? TimelineSymbol.Empty()
        : __as3_environment.RequireAssets(GetType().Name).MovieClip(GetType().Name) ?? TimelineSymbol.Empty();

    // ---- AS3 のメンバー

    // 引数は「フレームの添字（0 始まり）, 関数」の組の並び（Ruffle core/src/avm2/globals/flash/display/movie_clip.rs:16-47: 添字 + 1 の
    // フレームへ。関数でない値〔null・undefined〕はそのフレームのスクリプトを消す）。今のフレームへの登録は、保留のスクリプトになる
    // （movie_clip.rs:2142-2175）。
    [As3PartialStub("引数が 0 個か奇数個")]
    [As3PartialStub("関数でない物（null・undefined を除く）の登録")]
    [As3PartialStub("FrameScripts の段の中の、今のフレームへの登録")]
    [As3PartialStub("フレームの添字が 65535 以上")]
    public void addFrameScript(params object?[]? arguments)
    {
        var pairs = AsOps.Rest(arguments);
        if (pairs.Length == 0 || pairs.Length % 2 != 0) throw new AsNotImplementedException($"addFrameScript の引数が {pairs.Length} 個");
        for (int i = 0; i < pairs.Length; i += 2)
        {
            uint index = AsOps.ToUInt32(pairs[i]);
            if (index >= ushort.MaxValue) throw new AsNotImplementedException($"addFrameScript のフレームの添字 {index}");
            int frame = (int)index + 1;
            object? callable = pairs[i + 1];
            if (callable is null or AsUndefined)
            {
                _frameScripts.Remove(frame);
                continue;
            }
            if (callable is not AsFunction function) throw new AsNotImplementedException("addFrameScript に関数でない物の登録");
            _frameScripts[frame] = function;
            if (frame != _currentFrame) continue;
            if (__as3_environment.Phase == FramePhase.FrameScripts)
                throw new AsNotImplementedException("FrameScripts の段の中の、今のフレームへの addFrameScript（Ruffle の frame_script_cleanup_queue）");
            _lastQueuedScriptFrame = null;
            _hasPendingScript = true;
        }
    }

    // 再生を止める（Ruffle movie_clip.rs:872-874）。
    public void stop() => _playing = false;

    [As3PartialStub("scene の指定・ラベル（文字列）・整数でない数のフレーム")]
    [As3PartialStub("今のフレームより前のフレームへの移動（逆向きの goto）")]
    public void gotoAndPlay(object? frame, string? scene = null) => Goto(frame, scene, play: true);

    [As3PartialStub("scene の指定・ラベル（文字列）・整数でない数のフレーム")]
    [As3PartialStub("今のフレームより前のフレームへの移動（逆向きの goto）")]
    public void gotoAndStop(object? frame, string? scene = null) => Goto(frame, scene, play: false);

    // ---- goto（Ruffle core/src/avm2/globals/flash/display/movie_clip.rs:392-469 → movie_clip.rs:896-945）
    private void Goto(object? frame, string? scene, bool play)
    {
        if (scene is not null) throw new AsNotImplementedException("goto の scene の指定");
        object normalized = AsOps.Normalize(frame) ?? AsUndefined.Value;
        if (normalized is not double number || number != Math.Truncate(number) || number < int.MinValue || number > int.MaxValue)
            throw new AsNotImplementedException($"goto のフレームが整数でない（ラベル・文字列を含む）: {AsOps.ToString(frame)}");
        int target = (int)number;
        if (target == 0 && _executingFrameScript) return;
        target = Math.Max(target, 1);
        if (target > ushort.MaxValue) throw new AsNotImplementedException($"goto のフレーム {target}");
        // 自分のフレームスクリプトの中の goto は、スクリプトの後に行う（SWF 13。movie_clip.rs:905-923）。
        if (_executingFrameScript) _queuedGoto = (target, play);
        else GotoFrameNow(target, play);
    }

    private void GotoFrameNow(int frame, bool play)
    {
        _playing = play;
        if (frame != _currentFrame) RunGoto(frame);
        else
        {
            // 何もしない goto も、stage の全体で Construct・FrameScripts・Exit の段を回す（movie_clip.rs:947-960 no_op_goto）。
            _queuedGoto = null;
            FrameLifecycle.RunInnerGotoFrame(__as3_environment);
        }
    }

    // 前向きの goto（movie_clip.rs:1644-1907 run_goto）: 途中のフレームの外すをその場で行い、置くを深さごとに集め（後で外される物は捨てる）、
    // 目的のフレームの番号にしてから置き、フレームスクリプトを保留にして、stage の全体で Construct・FrameScripts・Exit の段を回す
    // （frame_lifecycle.rs:124-174 run_inner_goto_frame。enterFrame は配らない）。
    private void RunGoto(int frame)
    {
        if (frame < _currentFrame) throw new AsNotImplementedException($"逆向きの goto（フレーム {_currentFrame} から {frame}）");
        SkipNextEnterFrame = false;
        var timeline = Timeline;
        int clamped = Math.Min(frame, timeline.FrameCount);
        var places = new List<TimelinePlace>();
        while (_currentFrame < clamped)
        {
            _currentFrame++;
            foreach (var tag in timeline.Frames[_currentFrame - 1])
            {
                places.RemoveAll(place => place.Depth == tag.Depth);
                if (tag is TimelinePlace place) places.Add(place);
                else if (RemoveTimelineChildAt(tag.Depth) is MovieClip { _frameScripts.Count: > 0 })
                    throw new AsNotImplementedException("goto で外したフレームスクリプトを持つ MovieClip（Ruffle の removed_frame_scripts）");
            }
        }
        foreach (var place in places) InstantiateTimelineChild(place);
        if (_currentFrame == frame) QueueScriptFrame();
        FrameLifecycle.RunInnerGotoFrame(__as3_environment);
    }

    // ---- Enter の段: 再生中なら次のフレームへ進む（movie_clip.rs:1372-1496 run_frame_internal・:1352-1370 determine_next_frame）。
    // AS3 では外すタグを先に実行してからフレームの番号を進め、置くタグは Enter の段の終わりに実行する（movie_clip.rs:2561-2582）。
    private protected override void EnterOwnFrame()
    {
        var timeline = Timeline;
        if (_playing)
        {
            if (_currentFrame < timeline.FrameCount)
            {
                var tags = timeline.Frames[_currentFrame];
                foreach (var remove in tags.OfType<TimelineRemove>()) RemoveTimelineChildAt(remove.Depth);
                _currentFrame++;
                _queuedPlaces = tags.OfType<TimelinePlace>().ToList();
            }
            else if (timeline.FrameCount <= 1) _playing = false;
            else throw new AsNotImplementedException("2 フレーム以上の MovieClip の最後のフレームからフレーム 1 への戻り（暗黙の goto）");
            QueueScriptFrame();
        }
        var queued = _queuedPlaces;
        _queuedPlaces = null;
        if (queued is not null)
            foreach (var place in queued) InstantiateTimelineChild(place);
    }

    private void QueueScriptFrame()
    {
        _queuedScriptFrame = _currentFrame;
        if (_lastQueuedScriptFrame != _currentFrame) _lastQueuedScriptFrame = null;
    }

    // ---- Construct の段: 構築の後、Construct の段なら今のフレームのスクリプトを保留にする（movie_clip.rs:2643-2647・:2514-2517）。
    internal override void ConstructFrame()
    {
        base.ConstructFrame();
        if (__as3_environment.Phase == FramePhase.Construct) _hasPendingScript = _frameScripts.ContainsKey(_currentFrame);
    }

    // ---- FrameScripts の段（movie_clip.rs:2446-2511 run_local_frame_scripts）: 番号が変わったフレームのスクリプトを 1 回だけ走らせ、
    // その後に、スクリプトの中で頼まれた goto を行う。スクリプトの AS3 の Error は記録して続ける（:2477-2488）。
    internal override void RunFrameScripts()
    {
        RunLocalFrameScripts();
        base.RunFrameScripts();
    }

    private void RunLocalFrameScripts()
    {
        if (!__as3_awaitingConstruction && _hasPendingScript && !_executingFrameScript)
        {
            int frame = _queuedScriptFrame;
            if (_lastQueuedScriptFrame != frame && _frameScripts.TryGetValue(frame, out var script))
            {
                _lastQueuedScriptFrame = frame;
                _hasPendingScript = false;
                _executingFrameScript = true;
                try
                {
                    script.Invoke(this);
                }
                catch (Exception exception)
                {
                    if (!__as3_environment.ReportUncaught(exception, "Error running AVM2 frame script")) throw;
                }
                finally
                {
                    _executingFrameScript = false;
                }
            }
        }
        if (_queuedGoto is { } goTo)
        {
            _queuedGoto = null;
            GotoFrameNow(goTo.Frame, goTo.Play);
        }
    }
}
