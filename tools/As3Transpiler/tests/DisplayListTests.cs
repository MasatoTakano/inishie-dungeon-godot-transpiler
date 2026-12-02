using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// イベントの配送（flash.events）と表示リストの構造（flash.display）。期待値は ActionScript 3.0 Reference と、補助に
// Ruffle f442d833（core/src/avm2/events.rs・core/src/avm2/globals/flash/display/display_object_container.rs・
// core/src/display_object/container.rs）の規則から手で作った。
public sealed class DisplayListTests
{
    private static AsFunction Log(List<string> log, string name) =>
        new((_, arguments) =>
        {
            var e = (Event)arguments[0]!;
            log.Add($"{name}:{e.eventPhase}");
            return AsUndefined.Value;
        });

    // 生成物のクラスに当たるもの（Runtime の外の型）。メソッドクロージャの束縛に使う。
    private sealed class Listener
    {
        public int Calls;
        public object? Target;
        public void onEvent(Event e)
        {
            Calls++;
            Target = e.target;
        }
    }

    // ---- イベント
    // events.rs:276-290: priority の大きい順。同じ priority は登録順。
    [Fact]
    public void リスナーはpriorityの大きい順で同じpriorityは登録順に呼ばれる()
    {
        var dispatcher = new EventDispatcher();
        var log = new List<string>();
        dispatcher.addEventListener("go", Log(log, "a"));
        dispatcher.addEventListener("go", Log(log, "b"), false, 5);
        dispatcher.addEventListener("go", Log(log, "c"));
        dispatcher.addEventListener("go", Log(log, "d"), false, 5);
        dispatcher.addEventListener("other", Log(log, "x"));
        Assert.True(dispatcher.dispatchEvent(new Event("go")));
        Assert.Equal(new[] { "b:2", "d:2", "a:2", "c:2" }, log);
    }

    // events.rs:211-236・:238-255: 同じ関数・同じ useCapture の登録は1つ。removeEventListener は同じ関数のものを外す。
    // 設計 §4.5: 同じ受け手と同じメソッドのメソッドクロージャは等しい（`removeEventListener(type, this.f)` で外せる）。
    [Fact]
    public void 同じメソッドクロージャの登録は一つで同じメソッドクロージャで外せる()
    {
        var dispatcher = new EventDispatcher();
        var listener = new Listener();
        dispatcher.addEventListener(Event.ENTER_FRAME, AsFunction.Bind(listener, "onEvent"));
        dispatcher.addEventListener(Event.ENTER_FRAME, AsFunction.Bind(listener, "onEvent"), false, 9);
        dispatcher.dispatchEvent(new Event(Event.ENTER_FRAME));
        Assert.Equal(1, listener.Calls);
        Assert.Same(dispatcher, listener.Target);
        dispatcher.removeEventListener(Event.ENTER_FRAME, AsFunction.Bind(listener, "onEvent"));
        dispatcher.dispatchEvent(new Event(Event.ENTER_FRAME));
        Assert.Equal(1, listener.Calls);
        // 無いものを外しても何も起きない。動的な受け手からも同じメンバー（原作の `x.addEventListener(…)` 3 件）。
        dispatcher.removeEventListener("none", AsFunction.Bind(listener, "onEvent"));
        AsOps.Call(dispatcher, "addEventListener", Event.COMPLETE, AsFunction.Bind(listener, "onEvent"));
        dispatcher.dispatchEvent(new Event(Event.COMPLETE));
        Assert.Equal(2, listener.Calls);
    }

    // events.rs:211-236・:238-255: 登録の同一は「同じ関数・同じ useCapture」。同じ関数を capture と非 capture の両方へ登録でき、
    // removeEventListener は useCapture の合う側だけを外す。
    [Fact]
    public void 同じ関数はcaptureと非captureの両方へ登録でき解除はuseCaptureの合う側だけ()
    {
        var environment = new FlashEnvironment();
        var parent = new Sprite(environment);
        var child = new Sprite(environment);
        parent.addChild(child);
        var log = new List<string>();
        var both = Log(log, "p");
        parent.addEventListener("go", both, true);
        parent.addEventListener("go", both, false);
        parent.addEventListener("go", both, true, 3);       // 同じ関数・同じ useCapture は足さない
        child.dispatchEvent(new Event("go", bubbles: true));
        Assert.Equal(new[] { "p:1", "p:3" }, log);           // キャプチャ（1）とバブル（3）で 1 回ずつ

        log.Clear();
        parent.removeEventListener("go", both);              // useCapture = false の側だけ外れる
        child.dispatchEvent(new Event("go", bubbles: true));
        Assert.Equal(new[] { "p:1" }, log);

        log.Clear();
        parent.removeEventListener("go", both, true);
        child.dispatchEvent(new Event("go", bubbles: true));
        Assert.Empty(log);
    }

    // events.rs:379-383: 配送の前にリスナーの列を写す。配送の途中の登録・削除は、その回の列を変えない。
    [Fact]
    public void 配送の途中の登録と削除はその回の配送を変えない()
    {
        var dispatcher = new EventDispatcher();
        var log = new List<string>();
        var second = Log(log, "second");
        var added = Log(log, "added");
        dispatcher.addEventListener("go", new AsFunction((_, _) =>
        {
            log.Add("first");
            dispatcher.removeEventListener("go", second);
            dispatcher.addEventListener("go", added);
            return AsUndefined.Value;
        }));
        dispatcher.addEventListener("go", second);
        dispatcher.dispatchEvent(new Event("go"));
        Assert.Equal(new[] { "first", "second:2" }, log);
        log.Clear();
        dispatcher.dispatchEvent(new Event("go"));
        Assert.Equal(new[] { "first", "added:2" }, log);
    }

    // events.rs:424-492: 根から親へキャプチャ（useCapture のリスナー）→ ターゲット → bubbles なら親から根へ。
    // target は配送の起点、currentTarget は今のリスナーの持ち主。
    [Fact]
    public void 表示リストではキャプチャとターゲットとバブルの順に流れる()
    {
        var environment = new FlashEnvironment();
        var parent = new Sprite(environment);
        var child = new Sprite(environment);
        environment.Stage.addChild(parent);
        parent.addChild(child);
        var log = new List<string>();
        var targets = new List<(object? Target, object? Current)>();
        environment.Stage.addEventListener("go", Log(log, "stage-capture"), true);
        parent.addEventListener("go", Log(log, "parent-capture"), true);
        child.addEventListener("go", Log(log, "child-capture"), true);   // ターゲットでは useCapture のリスナーを呼ばない
        child.addEventListener("go", Log(log, "child"));
        parent.addEventListener("go", new AsFunction((_, arguments) =>
        {
            var e = (Event)arguments[0]!;
            log.Add("parent:" + e.eventPhase);
            targets.Add((e.target, e.currentTarget));
            return AsUndefined.Value;
        }));
        environment.Stage.addEventListener("go", Log(log, "stage"));

        child.dispatchEvent(new Event("go", bubbles: true));
        Assert.Equal(new[] { "stage-capture:1", "parent-capture:1", "child:2", "parent:3", "stage:3" }, log);
        Assert.Same(child, targets[0].Target);
        Assert.Same(parent, targets[0].Current);

        log.Clear();
        child.dispatchEvent(new Event("go"));   // bubbles=false はバブルしない
        Assert.Equal(new[] { "stage-capture:1", "parent-capture:1", "child:2" }, log);
    }

    // ActionScript 3.0 Reference のイベントの定数と既定値。
    [Fact]
    public void イベントの定数と既定値()
    {
        Assert.Equal(("activate", "complete", "deactivate", "enterFrame", "open", "soundComplete"),
            (Event.ACTIVATE, Event.COMPLETE, Event.DEACTIVATE, Event.ENTER_FRAME, Event.OPEN, Event.SOUND_COMPLETE));
        Assert.Equal(("mouseDown", "mouseOut", "mouseOver", "mouseUp"),
            (MouseEvent.MOUSE_DOWN, MouseEvent.MOUSE_OUT, MouseEvent.MOUSE_OVER, MouseEvent.MOUSE_UP));
        Assert.Equal(("keyDown", "keyUp", "ioError", "securityError", "menuSelect"),
            (KeyboardEvent.KEY_DOWN, KeyboardEvent.KEY_UP, IOErrorEvent.IO_ERROR, SecurityErrorEvent.SECURITY_ERROR, ContextMenuEvent.MENU_SELECT));
        var plain = new Event("t");
        Assert.Equal(("t", false, false), (plain.type, plain.bubbles, plain.cancelable));
        Assert.Null(plain.target);
        Assert.Null(plain.currentTarget);
        Assert.True(new MouseEvent(MouseEvent.MOUSE_DOWN).bubbles);
        var key = new KeyboardEvent(KeyboardEvent.KEY_DOWN, keyCode: 65, altKey: true);
        Assert.Equal((true, 65u, true, false), (key.bubbles, key.keyCode, key.altKey, key.ctrlKey));
        Assert.Equal(65d, AsOps.Get(key, "keyCode"));
        Assert.IsAssignableFrom<Event>(new IOErrorEvent(IOErrorEvent.IO_ERROR));
    }

    [Fact]
    public void nullのリスナーとイベントはTypeError2007()
    {
        var dispatcher = new EventDispatcher();
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => dispatcher.addEventListener("go", null!)).errorID);
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => dispatcher.dispatchEvent(null!)).errorID);
    }

    // ---- 表示リスト
    // DisplayObject の座標は 1/20px の格納（SpriteTests と同じ期待値）。
    [Theory]
    [InlineData(1.26, 1.25)]
    [InlineData(-1.26, -1.25)]
    [InlineData(0.07, 0.05)]
    [InlineData(-240d, -240d)]
    public void 座標は二十分の一ピクセルへ零方向切捨てで格納する(double written, double read)
    {
        var sprite = new Sprite(new FlashEnvironment()) { x = written, y = written };
        Assert.Equal((read, read), (sprite.x, sprite.y));
        Assert.Throws<AsNotImplementedException>(() => sprite.x = double.NaN);
        Assert.Equal(read, sprite.x);
    }

    // display_object_container.rs:163-234。addChild は末尾へ足して child を返す。別の親の子は先にその親から外れる。
    [Fact]
    public void addChildは末尾へ足し親を付け替えremoveChildは外す()
    {
        var environment = new FlashEnvironment();
        var first = new Sprite(environment);
        var second = new Sprite(environment);
        var a = new Sprite(environment);
        var b = new Bitmap(environment);
        Assert.Null(a.parent);
        Assert.Same(a, first.addChild(a));
        first.addChild(b);
        Assert.Equal(new DisplayObject[] { a, b }, first.__as3_children);
        Assert.Same(first, a.parent);
        second.addChild(a);
        Assert.Equal(new DisplayObject[] { b }, first.__as3_children);
        Assert.Same(second, a.parent);
        Assert.Same(a, second.removeChild(a));
        Assert.Null(a.parent);
        Assert.Empty(second.__as3_children);
        // 動的な受け手からも同じメンバー（原作の `x.addChild(…)` 21 件・`x.removeChild(…)` 33 件）。
        Assert.Same(a, AsOps.Call(second, "addChild", a));
        Assert.Same(a, AsOps.Call(second, "removeChild", a));
    }

    // container.rs:984-1004 insert_at_id: 同じ親の子を足すと、その位置へ動く（addChild は末尾）。
    [Fact]
    public void 同じ親への追加は位置を動かしaddChildAtは添字へ入れる()
    {
        var environment = new FlashEnvironment();
        var parent = new Sprite(environment);
        var a = new Sprite(environment);
        var b = new Sprite(environment);
        var c = new Sprite(environment);
        parent.addChild(a);
        parent.addChild(b);
        parent.addChildAt(c, 0);
        Assert.Equal(new DisplayObject[] { c, a, b }, parent.__as3_children);
        parent.addChild(c);
        Assert.Equal(new DisplayObject[] { a, b, c }, parent.__as3_children);
        parent.addChildAt(c, 1);
        Assert.Equal(new DisplayObject[] { a, c, b }, parent.__as3_children);
        parent.addChildAt(a, 3);   // 添字 = 子の数は末尾
        Assert.Equal(new DisplayObject[] { c, b, a }, parent.__as3_children);
        parent.addChildAt(c, 1);
        Assert.Equal(new DisplayObject[] { b, c, a }, parent.__as3_children);
    }

    // display_object_container.rs:31-91: 自分自身 #2024・祖先 #2150・添字 #2006・子でない削除 #2025。null は #2007。
    [Fact]
    public void 親子の誤りはAS3の番号のエラー()
    {
        var environment = new FlashEnvironment();
        var parent = new Sprite(environment);
        var child = new Sprite(environment);
        parent.addChild(child);
        Assert.Equal(2024, Assert.Throws<AsArgumentError>(() => parent.addChild(parent)).errorID);
        Assert.Equal(2150, Assert.Throws<AsArgumentError>(() => child.addChild(parent)).errorID);
        Assert.Equal(2006, Assert.Throws<AsRangeError>(() => parent.addChildAt(new Sprite(environment), 2)).errorID);
        Assert.Equal(2006, Assert.Throws<AsRangeError>(() => parent.addChildAt(new Sprite(environment), -1)).errorID);
        Assert.Equal(2025, Assert.Throws<AsArgumentError>(() => parent.removeChild(new Sprite(environment))).errorID);
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => parent.addChild(null!)).errorID);
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => parent.removeChild(null!)).errorID);
        Assert.Throws<AsNotImplementedException>(() => parent.addChild(environment.Stage));
        // 失敗した操作は列を変えない。
        Assert.Equal(new DisplayObject[] { child }, parent.__as3_children);
    }

    // ActionScript 3.0 Reference の DisplayObject.stage: 表示リストに入っていなければ null。
    [Fact]
    public void stageは表示リストの根がStageのときだけ返る()
    {
        var environment = new FlashEnvironment();
        var parent = new Sprite(environment);
        var child = new Sprite(environment);
        parent.addChild(child);
        Assert.Null(child.stage);
        environment.Stage.addChild(parent);
        Assert.Same(environment.Stage, child.stage);
        Assert.Same(environment.Stage, environment.Stage.stage);
        Assert.Same(environment.Stage, AsOps.Get(child, "stage"));
        environment.Stage.removeChild(parent);
        Assert.Null(child.stage);
        Assert.NotSame(environment.Stage, new FlashEnvironment().Stage);
        Assert.Same(environment, child.__as3_environment);
    }

    // 局所マウスは stage マウスから、自分と根までの親の位置を引く（拡大・回転なし）。
    [Fact]
    public void 局所マウスは親の位置も引く()
    {
        var environment = new FlashEnvironment();
        environment.SetStageMouse(100, 50);
        var parent = new Sprite(environment) { x = 10, y = 20 };
        var child = new Sprite(environment) { x = 5.26, y = -1 };
        Assert.Equal((94.75, 51d), (child.mouseX, child.mouseY));     // 親なし: 100 − 5.25、50 − (−1)
        parent.addChild(child);
        environment.Stage.addChild(parent);
        Assert.Equal((84.75, 31d), (child.mouseX, child.mouseY));
        Assert.Equal((90d, 30d), (parent.mouseX, parent.mouseY));
        Assert.Equal((100d, 50d), (environment.Stage.mouseX, environment.Stage.mouseY));
        Assert.Equal(84.75, AsOps.Get(child, "mouseX"));
    }

    [Fact]
    public void 値を持つだけの表示のメンバーは書いた値を返す()
    {
        var environment = new FlashEnvironment();
        var sprite = new Sprite(environment);
        var menu = new ContextMenu();
        sprite.contextMenu = menu;
        Assert.Same(menu, sprite.contextMenu);
        var field = new TextField(environment);
        Assert.Null(environment.Stage.focus);
        environment.Stage.focus = field;
        Assert.Same(field, environment.Stage.focus);
        environment.Stage.quality = StageQuality.LOW;
        Assert.Equal("low", environment.Stage.__as3_quality);
        var image = new BitmapData(environment, 1, 1);
        var bitmap = new Bitmap(environment, image);
        Assert.Same(image, bitmap.bitmapData);
        Assert.Null(new Bitmap(environment).bitmapData);
    }

    // ---- 寸法（width・height）
    // ActionScript 3.0 Reference の DisplayObject.width: 「Except for TextField and Video objects, a display object with no content (such as
    // an empty sprite) has a width of 0」。Ruffle f442d833: 読取りは局所の境界の幅（core/src/display_object.rs:1712-1714・:1760-1762）で、
    // 中身も子も無い物の境界は無効の矩形（movie_clip.rs:2665-2671 → swf/src/types/rectangle.rs:84-89・:183-187）、行列で写しても無効のまま
    // （render/src/matrix.rs:229-232）、幅は 0（rectangle.rs:41-43）。原作は Scroll_Bar.as:185（子の無い Effect）・Kamaitati.as:63-64
    // （動的な受け手の Chara。z を書く）。
    [Fact]
    public void 子の無いSpriteの幅と高さは位置とzによらず0()
    {
        var environment = new FlashEnvironment();
        var empty = new Sprite(environment) { x = 3, y = 4 };
        Assert.Equal((0d, 0d), (empty.width, empty.height));
        var lifted = new Sprite(environment) { z = -3 };
        Assert.Equal(0d, AsOps.Get(lifted, "width"));
        Assert.Equal(0d, AsOps.Get(lifted, "height"));
        Assert.Equal(0d, new MovieClip(environment).height);
    }

    // TextField は枠を持つ（Ruffle core/src/display_object/edit_text.rs:2648-2678: 読みは行列で写した枠の幅、書きは右・下の辺を
    // 左・上の辺 + Twips::from_pixels(値)〔swf/src/types/twips.rs:102-104 の零方向の切捨て〕）。AS3 が作った物の枠は (0, 0)-(100, 100)
    // （core/src/avm2/globals/flash/text/text_field.rs:24 → edit_text.rs:363-394）。原作は CodeWindow.as:107-108 ほか 11 か所で書き、
    // MesDialog.as:222・:290 で書いた後に読む。
    [Fact]
    public void AS3が作ったTextFieldの幅と高さは枠を読み書きし既定は100()
    {
        var field = new TextField(new FlashEnvironment()) { x = 51, y = 63 };
        Assert.Equal((100d, 100d), (field.width, field.height));
        field.width = 114;
        field.height = 21;
        Assert.Equal((114d, 21d), (field.width, field.height));
        field.width = 10.26;   // 205.2 twips → 205
        Assert.Equal(10.25, field.width);
        AsOps.Set(field, "width", 340d);
        Assert.Equal(340d, AsOps.Get(field, "width"));
        Assert.Equal((51d, 63d, 21d), (field.x, field.y, field.height));
    }

    // 原作が通らない形は部分の印: 子のある容器・Bitmap の寸法（子の境界の和）、TextField でない物への書込み（境界から拡大を決める:
    // core/src/display_object.rs:1720-1756）、負・NaN の書込み（Ruffle は捨てる: core/src/avm2/globals/flash/display/display_object.rs:210-225）、
    // 拡大・z のある TextField の読取り。
    [Fact]
    public void 寸法の対象外の形は明示的に失敗する()
    {
        var environment = new FlashEnvironment();
        var holder = new Sprite(environment);
        holder.addChild(new Sprite(environment));
        Assert.Throws<AsNotImplementedException>(() => holder.width);
        Assert.Throws<AsNotImplementedException>(() => new Bitmap(environment).height);
        Assert.Throws<AsNotImplementedException>(() => new Sprite(environment).width = 10);
        var field = new TextField(environment);
        Assert.Throws<AsNotImplementedException>(() => field.width = -1);
        Assert.Throws<AsNotImplementedException>(() => field.height = double.NaN);
        Assert.Equal((100d, 100d), (field.width, field.height));
        field.scaleX = 2;
        Assert.Throws<AsNotImplementedException>(() => field.width);
        Assert.Throws<AsNotImplementedException>(() => new TextField(environment) { z = 1 }.height);
    }

    // MovieClip は dynamic（宣言のない名前を実体ごとに持てる。原作の `loading.load_bar`）。
    [Fact]
    public void MovieClipは宣言のない名前を実体ごとに持つ()
    {
        var environment = new FlashEnvironment();
        var clip = new MovieClip(environment);
        Assert.Same(AsUndefined.Value, AsOps.Get(clip, "load_bar"));
        var bar = new Sprite(environment);
        AsOps.Set(clip, "load_bar", bar);
        Assert.Same(bar, AsOps.Get(clip, "load_bar"));
        Assert.Same(AsUndefined.Value, AsOps.Get(new MovieClip(environment), "load_bar"));
        // Sprite は dynamic でない（ReferenceError #1069）。
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(bar, "load_bar")).errorID);
        // dynamic と宣言していない MovieClip の派生（原作の Main ほか 5 クラス）は、宣言のない名前を持てない。
        var main = new SealedClip(environment);
        Assert.Equal(1069, Assert.Throws<AsReferenceError>(() => AsOps.Get(main, "load_bar")).errorID);
        Assert.Equal(1056, Assert.Throws<AsReferenceError>(() => AsOps.Set(main, "load_bar", bar)).errorID);
    }

    // ---- 原作が継承する型の構築の形（plan §3 の契約 6・7）と資産の口（設計 §4.5）
    private sealed class GameSprite : Sprite
    {
        public GameSprite(FlashEnvironment environment) : base(environment) { }
        public void Construct() => __as3_construct_Sprite();
    }

    private sealed class SealedClip : MovieClip
    {
        public SealedClip(FlashEnvironment environment) : base(environment) { }
    }

    private sealed class door_mc : MovieClip
    {
        public door_mc(FlashEnvironment environment) : base(environment) { }
        public void Construct() => __as3_construct_MovieClip();
    }

    private sealed class Snd1 : Sound
    {
        public Snd1(FlashEnvironment environment) : base(environment) { }
        public void Construct() => __as3_construct_Sound();
    }

    private sealed class img_test : BitmapData
    {
        public img_test(FlashEnvironment environment) : base(environment) { }
        public void Construct(int width, int height) => __as3_construct_BitmapData(width, height);
    }

    private sealed class Assets : IFlashAssets
    {
        public readonly List<string> Asked = new();
        public BitmapAsset? Image;
        public BitmapAsset? Bitmap(string className) { Asked.Add("bitmap:" + className); return Image; }
        public object? Sound(string className) { Asked.Add("sound:" + className); return "音:" + className; }
        public readonly TimelineSymbol Door = TimelineSymbol.Empty(255);
        public TimelineSymbol? MovieClip(string className) { Asked.Add("clip:" + className); return Door; }
    }

    [Fact]
    public void 継承した型は割当ての後に構築の本体を呼び資産の口へクラス名を渡す()
    {
        var assets = new Assets();
        var environment = new FlashEnvironment { Assets = assets };
        var sprite = new GameSprite(environment);
        sprite.Construct();
        Assert.Same(environment, sprite.__as3_environment);

        var clip = new door_mc(environment);
        Assert.Null(clip.__as3_timeline);
        clip.Construct();
        Assert.Same(assets.Door, clip.__as3_timeline);

        var sound = new Snd1(environment);
        Assert.Same(environment, sound.__as3_environment);
        sound.Construct();
        Assert.Equal("音:Snd1", sound.__as3_asset);
        // Sprite は資産を引かない。基底そのものの構築も引かない。
        Assert.Equal(new[] { "clip:door_mc", "sound:Snd1" }, assets.Asked);
        _ = new MovieClip(environment);
        _ = new Sound(environment);
        _ = new BitmapData(environment, 1, 1);
        Assert.Equal(2, assets.Asked.Count);
    }

    // Ruffle bitmap_data.rs:91-150 init: クラスに画像のシンボルがあれば引数を見ずにその画像、無ければ引数で作る。
    [Fact]
    public void 資産の画像のクラスは引数を見ずに資産の画素になる()
    {
        var assets = new Assets { Image = new BitmapAsset(2, 1, new uint[] { 0xFF112233, 0x00000000 }) };
        var environment = new FlashEnvironment { Assets = assets };
        var image = new img_test(environment);
        image.Construct(0, 0);   // 原作の資産のクラスは `super(0, 0)` の形
        Assert.Equal((2, 1, true, 1), (image.width, image.height, image.Transparent, image.Id));
        Assert.Equal((0xFF112233u, 0u), (image.ReadStored(0, 0), image.ReadStored(1, 0)));
        Assert.Equal(new[] { "bitmap:img_test" }, assets.Asked);
        Assert.Same(environment, image.__as3_environment);
        // 画素は資産の写し（資産の配列を後で変えても変わらない）。
        assets.Image.PremultipliedArgb[0] = 0;
        Assert.Equal(0xFF112233u, image.ReadStored(0, 0));

        // シンボルが無ければ、引数で作る通常の BitmapData。
        assets.Image = null;
        var plain = new img_test(environment);
        plain.Construct(2, 2);
        Assert.Equal((2, 2, 0xFFFFFFFFu, 2), (plain.width, plain.height, plain.ReadStored(1, 1), plain.Id));
        Assert.Equal(2015, Assert.Throws<AsArgumentError>(() => new img_test(environment).Construct(0, 0)).errorID);
    }

    [Fact]
    public void 資産の口が未設定なら資産のクラスの構築は未実装()
    {
        var environment = new FlashEnvironment();
        Assert.Throws<AsNotImplementedException>(() => new img_test(environment).Construct(0, 0));
        Assert.Throws<AsNotImplementedException>(() => new Snd1(environment).Construct());
        Assert.Throws<AsNotImplementedException>(() => new door_mc(environment).Construct());
        new GameSprite(environment).Construct();
    }
}
