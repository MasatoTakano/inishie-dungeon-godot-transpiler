namespace As3Transpiler.Runtime;

// flash.events のイベントの配送。規則の根拠は ActionScript 3.0 Reference の EventDispatcher・Event と、補助に Ruffle f442d833:
//   登録   core/src/avm2/events.rs:211-236 add_event_listener（同じ関数・同じ useCapture の登録が、どの priority にあっても足さない）
//   削除   同 :238-255 remove_event_listener（同じ関数・同じ useCapture のものを、どの priority からも外す）
//   順序   同 :276-290 iter_event_handlers（priority の大きい順。同じ priority は登録順）
//   配送   同 :357-422 dispatch_event_to_target（配送の前にリスナーの列を写す。配送の途中の登録・削除はその回の列を変えない。
//          リスナーが1つ以上あるときだけ target・currentTarget を書く）
//   流れ   同 :424-492 dispatch_event（祖先の列を先に作り、根から親へキャプチャ → ターゲット → bubbles なら親から根へ）
// 関数の一致は AsFunction.Equals（同じ受け手・同じメソッドのメソッドクロージャは等しい。設計 §4.5）。
//
// リスナーの中の例外（Godot での起動の設計 §4.1）: AS3 の Error（AsError.TryWrap で包めるもの）は、そのリスナーだけを止めて環境の口
// （FlashEnvironment.UncaughtError）へ渡し、次のリスナーへ進む（Ruffle 同 :403-422 → core/src/avm2.rs:687-706 uncaught_error）。口が無い
// （環境を持たない受け手・口が未設定）ときと、AS3 の Error でない例外（AsNotImplementedException・Runtime の不具合）は外へ出す。
// enterFrame の broadcast（Godot での起動の設計 §4.1）: DisplayObject に enterFrame のリスナーを足すと、環境の broadcast の一覧へ足す
// （Ruffle core/src/avm2/globals/flash/events/event_dispatcher.rs:28-50 → core/src/avm2.rs:379-401。同じ物は 1 回だけ、外しても残る）。
// 配るのは FrameLifecycle（AT_TARGET だけ。core/src/avm2/events.rs:501-513）。
//
// Flash Player との差（段1では決めない）:
//  - 関数クロージャのリスナーの this は Flash Player ではグローバルオブジェクト。Runtime はグローバルオブジェクトを持たないので
//    null を渡す（AsOps.Invoke と同じ）。原作のリスナーはすべてメソッドクロージャ。
//  - useWeakReference は見ない（到達できなくなったリスナーが呼ばれなくなる時点は GC に依る）。原作は引数 2 個でしか呼ばない。
//  - stopPropagation・preventDefault ほか Event の操作は原作にないので置いていない（dispatchEvent の戻りは常に true）。
[As3Package("flash.events")]
public class EventDispatcher
{
    private sealed record Listener(AsFunction Function, bool UseCapture, int Priority);

    private Dictionary<string, List<Listener>>? _listeners;

    [As3PartialStub("DisplayObject への exitFrame・frameConstructed・render のリスナー（Host は配らない）")]
    [As3PartialStub("stage でない物への activate・deactivate のリスナー（Host は stage だけへ配る）")]
    public void addEventListener(string type, AsFunction listener, bool useCapture = false, int priority = 0, bool useWeakReference = false)
    {
        if (listener is null) throw new AsTypeError("Error #2007: Parameter listener must be non-null.", 2007);
        if (this is DisplayObject && type is "exitFrame" or "frameConstructed" or "render")
            throw new AsNotImplementedException($"DisplayObject への {type} のリスナー（Host は broadcast しない）");
        if (this is not Stage && type is Event.ACTIVATE or Event.DEACTIVATE)
            throw new AsNotImplementedException($"stage でない物への {type} のリスナー（Host は stage だけへ配る）");
        if (this is DisplayObject display && type == Event.ENTER_FRAME) display.__as3_environment.RegisterEnterFrame(display);
        _listeners ??= new();
        if (!_listeners.TryGetValue(type, out var list)) _listeners[type] = list = new();
        if (list.Any(entry => entry.UseCapture == useCapture && entry.Function.Equals(listener))) return;
        // priority の大きい順・同じ priority は登録順に保つ。
        int index = list.FindIndex(entry => entry.Priority < priority);
        list.Insert(index < 0 ? list.Count : index, new Listener(listener, useCapture, priority));
    }

    public void removeEventListener(string type, AsFunction listener, bool useCapture = false)
    {
        if (listener is null) throw new AsTypeError("Error #2007: Parameter listener must be non-null.", 2007);
        if (_listeners is not null && _listeners.TryGetValue(type, out var list))
            list.RemoveAll(entry => entry.UseCapture == useCapture && entry.Function.Equals(listener));
    }

    // イベントを流す。原作は呼ばない（ホストが呼ぶ）。
    public bool dispatchEvent(Event @event)
    {
        if (@event is null) throw new AsTypeError("Error #2007: Parameter event must be non-null.", 2007);
        // 祖先（親から根へ）。表示リストの物だけが親を持つ。
        var ancestors = new List<EventDispatcher>();
        for (var parent = (this as DisplayObject)?.parent; parent is not null; parent = parent.parent) ancestors.Add(parent);

        @event.eventPhase = EventPhase.CAPTURING_PHASE;
        for (int i = ancestors.Count - 1; i >= 0; i--) ancestors[i].Deliver(@event, this, useCapture: true);
        @event.eventPhase = EventPhase.AT_TARGET;
        Deliver(@event, this, useCapture: false);
        @event.eventPhase = EventPhase.BUBBLING_PHASE;
        if (@event.bubbles)
            foreach (var ancestor in ancestors) ancestor.Deliver(@event, this, useCapture: false);
        return true;
    }

    // broadcast（enterFrame）の配送: AT_TARGET だけ（FrameLifecycle が呼ぶ）。
    internal void DispatchAtTarget(Event @event)
    {
        @event.eventPhase = EventPhase.AT_TARGET;
        Deliver(@event, this, useCapture: false);
    }

    // その種類のリスナー（capture を含む）があるか。
    internal bool HasListener(string type) => _listeners is not null && _listeners.TryGetValue(type, out var list) && list.Count > 0;

    private void Deliver(Event @event, EventDispatcher target, bool useCapture)
    {
        if (_listeners is null || !_listeners.TryGetValue(@event.type, out var list)) return;
        var snapshot = list.Where(entry => entry.UseCapture == useCapture).ToArray();
        if (snapshot.Length == 0) return;
        @event.target = target;
        @event.currentTarget = this;
        foreach (var entry in snapshot)
        {
            try
            {
                entry.Function.Invoke(null, @event);
            }
            catch (Exception exception)
            {
                var environment = (this as IAsEnvironmentOwner ?? target as IAsEnvironmentOwner)?.__as3_environment;
                if (environment is null || !environment.ReportUncaught(exception, $"Error dispatching event \"{@event.type}\"")) throw;
            }
        }
    }
}

// 環境を持つ受け手（リスナーの中の AS3 の Error を環境の口へ渡すため）。DisplayObject・URLLoader・Sound が持つ。
internal interface IAsEnvironmentOwner
{
    FlashEnvironment __as3_environment { get; }
}

// flash.events.EventPhase の値（ActionScript 3.0 Reference: CAPTURING_PHASE=1・AT_TARGET=2・BUBBLING_PHASE=3）。
[As3Package("flash.events")]
public static class EventPhase
{
    public const uint CAPTURING_PHASE = 1;
    public const uint AT_TARGET = 2;
    public const uint BUBBLING_PHASE = 3;
}

// flash.events.Event。定数の値は ActionScript 3.0 Reference（Ruffle f442d833 core/src/avm2/globals/flash/events/Event.as:4-33 と同じ）。
// 原作が使うメンバーは target と定数 6 つ。type・bubbles・cancelable・currentTarget・eventPhase は配送が使う。
[As3Package("flash.events")]
public class Event
{
    public const string ACTIVATE = "activate";
    public const string COMPLETE = "complete";
    public const string DEACTIVATE = "deactivate";
    public const string ENTER_FRAME = "enterFrame";
    public const string OPEN = "open";
    public const string SOUND_COMPLETE = "soundComplete";

    public Event(string type, bool bubbles = false, bool cancelable = false)
    {
        this.type = type;
        this.bubbles = bubbles;
        this.cancelable = cancelable;
    }

    public string type { get; }
    public bool bubbles { get; }
    public bool cancelable { get; }
    public object? target { get; internal set; }
    public object? currentTarget { get; internal set; }
    public uint eventPhase { get; internal set; } = EventPhase.AT_TARGET;
}

// flash.events.MouseEvent。bubbles の既定は true（ActionScript 3.0 Reference の MouseEvent のコンストラクター）。
// 座標・ボタンの状態のメンバーは原作が読まないので置いていない。
[As3Package("flash.events")]
public class MouseEvent : Event
{
    public const string MOUSE_DOWN = "mouseDown";
    public const string MOUSE_OUT = "mouseOut";
    public const string MOUSE_OVER = "mouseOver";
    public const string MOUSE_UP = "mouseUp";

    public MouseEvent(string type, bool bubbles = true, bool cancelable = false) : base(type, bubbles, cancelable) { }
}

// flash.events.KeyboardEvent。引数の順と既定値は ActionScript 3.0 Reference のコンストラクター
// （type, bubbles=true, cancelable=false, charCode=0, keyCode=0, keyLocation=0, ctrlKey=false, altKey=false, shiftKey=false）。
// 原作が読むのは keyCode と altKey。
[As3Package("flash.events")]
public class KeyboardEvent : Event
{
    public const string KEY_DOWN = "keyDown";
    public const string KEY_UP = "keyUp";

    public KeyboardEvent(string type, bool bubbles = true, bool cancelable = false, uint charCode = 0, uint keyCode = 0, uint keyLocation = 0,
        bool ctrlKey = false, bool altKey = false, bool shiftKey = false) : base(type, bubbles, cancelable)
    {
        this.charCode = charCode;
        this.keyCode = keyCode;
        this.keyLocation = keyLocation;
        this.ctrlKey = ctrlKey;
        this.altKey = altKey;
        this.shiftKey = shiftKey;
    }

    public uint charCode { get; set; }
    public uint keyCode { get; set; }
    public uint keyLocation { get; set; }
    public bool ctrlKey { get; set; }
    public bool altKey { get; set; }
    public bool shiftKey { get; set; }
}

// 次の3つは、原作が定数と引数の宣言型にだけ使う。Flash の継承（IOErrorEvent・SecurityErrorEvent は ErrorEvent → TextEvent → Event）の
// 途中の型は原作にないので置いていない。text ほかのメンバーも原作が読まないので置いていない。
[As3Package("flash.events")]
public class IOErrorEvent : Event
{
    public const string IO_ERROR = "ioError";
    public IOErrorEvent(string type, bool bubbles = false, bool cancelable = false) : base(type, bubbles, cancelable) { }
}

[As3Package("flash.events")]
public class SecurityErrorEvent : Event
{
    public const string SECURITY_ERROR = "securityError";
    public SecurityErrorEvent(string type, bool bubbles = false, bool cancelable = false) : base(type, bubbles, cancelable) { }
}

[As3Package("flash.events")]
public class ContextMenuEvent : Event
{
    public const string MENU_SELECT = "menuSelect";
    public ContextMenuEvent(string type, bool bubbles = false, bool cancelable = false) : base(type, bubbles, cancelable) { }
}
