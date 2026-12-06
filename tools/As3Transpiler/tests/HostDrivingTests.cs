using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Godot での起動の設計 §4.1（駆動）の規則。期待値は Ruffle f442d833 の読んだ行（設計の表の「根拠・決め方」）から作った。
// 文書クラスは、生成物の形（割当て専用の T(FlashEnvironment)・構築の本体 __as3_construct_T()・`super()` の位置の __as3_construct_MovieClip）
// を手で書いたもの。タイムラインは原作の Main の形（5 フレーム。フレーム 1 に名前の付いた子・2 で外す・3 で外す・4 で置く）。
public sealed class HostDrivingTests
{
    // ---- テストの文書クラスとタイムライン
    private sealed class Doc : MovieClip
    {
        // タイムラインの名前の付いた子（Runtime が AsOps.Set で入れる）。
        public MovieClip? loading = null;
        public TextField? load_size = null;
        public TextField? error_text = null;
        public readonly List<string> Log = new();
        public Action<Doc>? OnFrame1;
        public Action<Doc>? OnFrame2;
        public Action<Doc>? OnFrame3;
        public Action<Doc>? OnFrame4 = null;
        public Action<Doc>? AfterSuper;

        private Doc(FlashEnvironment environment) : base(environment) { }

        private void __as3_construct_Doc()
        {
            Log.Add($"構築の先頭: stage={stage is not null}・子={__as3_children.Count}・loading={loading is not null}");
            __as3_construct_MovieClip();
            Log.Add($"super の後: loading={loading is not null}・load_size={load_size is not null}");
            addFrameScript(0d, AsFunction.Bind(this, "frame1"), 1d, AsFunction.Bind(this, "frame2"), 2d, AsFunction.Bind(this, "frame3"),
                3d, AsFunction.Bind(this, "frame4"));
            AfterSuper?.Invoke(this);
        }

        public object? frame1() { Log.Add($"frame1 getTimer={AsGlobal.getTimer(__as3_environment)}"); OnFrame1?.Invoke(this); return AsUndefined.Value; }
        public object? frame2() { Log.Add($"frame2 getTimer={AsGlobal.getTimer(__as3_environment)}"); OnFrame2?.Invoke(this); return AsUndefined.Value; }
        public object? frame3() { Log.Add("frame3"); OnFrame3?.Invoke(this); return AsUndefined.Value; }
        public object? frame4() { Log.Add($"frame4 error_text={error_text is not null}"); OnFrame4?.Invoke(this); return AsUndefined.Value; }
    }

    // AS3 から作る MovieClip の派生（原作の door_mc の形: 1 フレームに画像を 1 つ）。
    private sealed class Door : MovieClip
    {
        public Door(FlashEnvironment environment) : base(environment) { }
        public void Construct() => __as3_construct_MovieClip();
    }

    private sealed class Assets(Dictionary<string, TimelineSymbol> symbols) : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => null;
        public object? Sound(string className) => null;
        public TimelineSymbol? MovieClip(string className) => symbols.GetValueOrDefault(className);
    }

    private sealed class Data(Dictionary<string, string> files) : IFlashData
    {
        public byte[]? Read(string url) => files.TryGetValue(url, out var text) ? System.Text.Encoding.UTF8.GetBytes(text) : null;
    }

    private static readonly TimelineBitmapCharacter Picture = new(1, "pic", environment => new BitmapData(environment, 2, 2));
    private static readonly TimelineSymbol Bar = new(4, [Array.Empty<TimelineTag>()]);
    private static readonly TimelineSymbol Loading = new(5, [[new TimelinePlace(1, Picture, null, TimelineMatrix.Identity),
        new TimelinePlace(2, new TimelineSpriteCharacter(4, Bar), "load_bar", new TimelineMatrix(0.5, 0, 0, 1, 920, 1060))]]);
    private static TimelineEditTextCharacter Text(int id, string? initial, bool html) =>
        new(id, new TwipsRect(-40, 2000, -40, 400), 6, 240, 0xFF0000FF, 0, 40, html, false, false, true, false, false, initial);

    private static readonly TimelineSymbol MainLike = new(0,
    [
        [
            new TimelinePlace(1, Picture, null, new TimelineMatrix(3, 0, 0, 3, 0, 0)),
            new TimelinePlace(2, new TimelineSpriteCharacter(5, Loading), "loading", new TimelineMatrix(1, 0, 0, 1, 3000, 2780)),
            new TimelinePlace(5, Text(7, "<p align=\"left\"></p>", html: true), "load_size", new TimelineMatrix(1, 0, 0, 1, 2040, 521)),
        ],
        [new TimelineRemove(2)],
        [new TimelineRemove(1), new TimelineRemove(5)],
        [new TimelinePlace(2, Text(1018, null, html: false), "error_text", new TimelineMatrix(1, 0, 0, 1, 1000, 2083))],
        [new TimelineRemove(2)],
    ]);

    private static readonly TimelineSymbol DoorSymbol = new(255, [[new TimelinePlace(1, Picture, null, new TimelineMatrix(3, 0, 0, 3, 0, 0))]]);

    // 2 フレームの MovieClip の派生（表示リストの外のタイムラインの確かめ）。
    private sealed class Two : MovieClip
    {
        public Two(FlashEnvironment environment) : base(environment) { }
        public void Construct() => __as3_construct_MovieClip();
    }

    private static readonly TimelineSymbol TwoSymbol = new(300, [Array.Empty<TimelineTag>(), Array.Empty<TimelineTag>()]);

    // 通信の口（Arrived に入れた応答を、次の TakeArrived で返す）。
    private sealed class Net : IHostNet
    {
        public readonly List<FlashNetRequest> Sent = new();
        public readonly List<FlashNetResponse> Arrived = new();
        public int Takes;

        public int Send(FlashNetRequest request)
        {
            Sent.Add(request);
            return Sent.Count;
        }

        public void Cancel(int id) => throw new InvalidOperationException("このテストは Cancel しない。");

        public IReadOnlyList<FlashNetResponse> TakeArrived()
        {
            Takes++;
            var taken = Arrived.ToArray();
            Arrived.Clear();
            return taken;
        }
    }

    private static (FlashHost Host, Doc Doc) Start(Action<Doc>? setup = null, Dictionary<string, string>? files = null, bool keepRecords = false,
        TimelineSymbol? main = null, IHostNet? net = null)
    {
        var host = new FlashHost(new FlashHostOptions
        {
            Assets = new Assets(new() { ["Doc"] = main ?? MainLike, ["Door"] = DoorSymbol }),
            Data = new Data(files ?? new()),
            Net = net,
            Save = new MemorySave(),
            KeepRecords = keepRecords,
        });
        var doc = (Doc)host.LoadDocument(typeof(Doc));
        setup?.Invoke(doc);
        return (host, doc);
    }

    // ---- 文書クラスの構築（movie_clip.rs:2533-2648・Sprite.as:12-15・display_object.rs:2421-2448・movie_clip.rs:2142-2175）
    [Fact]
    public void 文書クラスはstageに置かれ最初のフレームで子を置いてから構築されsuperの中で名前の付いた子が入りフレーム1のスクリプトが走る()
    {
        var (host, doc) = Start();
        Assert.Same(host.Environment.Stage, doc.parent);
        Assert.True(doc.__as3_awaitingConstruction);
        Assert.Equal(0, doc.__as3_currentFrame);
        Assert.Empty(doc.Log);

        host.RunFrame();
        Assert.Equal(new[] { "構築の先頭: stage=True・子=3・loading=False", "super の後: loading=True・load_size=True", "frame1 getTimer=33" }, doc.Log);
        Assert.False(doc.__as3_awaitingConstruction);
        Assert.Equal(1, doc.__as3_currentFrame);
        // 子は深さの順。名前の付いた子は親のプロパティ、入れ子の子は MovieClip の動的なプロパティ（`loading.load_bar`）。
        Assert.Equal(new[] { typeof(Bitmap), typeof(MovieClip), typeof(TextField) }, doc.__as3_children.Select(child => child.GetType()));
        Assert.Same(doc.__as3_childAtDepth(2), doc.loading);
        Assert.IsType<MovieClip>(AsOps.Get(doc.loading!, "load_bar"));
        Assert.Equal((150d, 139d), (doc.loading!.x, doc.loading.y));
        Assert.Equal((102d, 26.05), (doc.load_size!.x, doc.load_size.y));
        Assert.Equal("", doc.load_size.text);
        Assert.Equal(new TimelineMatrix(0.5, 0, 0, 1, 920, 1060), ((MovieClip)AsOps.Get(doc.loading, "load_bar")!).__as3_placeMatrix);

        // 止めなければ再生を続け、フレームが変わるたびにそのフレームのスクリプトが 1 回だけ走る。
        host.RunFrame();
        Assert.Equal("frame2 getTimer=66", doc.Log[^1]);
        Assert.Null(doc.loading);  // フレーム 2 が深さ 2 を外した
    }

    // ---- 1 フレームの中の順（frame_lifecycle.rs:73-114・stage.rs:855-861・player.rs:2052-2087）
    [Fact]
    public void 一フレームの中は入力と非同期の完了の後にタイムラインを進めてenterFrameを配り構築とフレームスクリプトが続く()
    {
        var (host, doc) = Start(setup: null, files: new() { ["data\\a.xml"] = "<a/>" });
        doc.AfterSuper = _ => { };
        doc.OnFrame1 = d =>
        {
            d.stage!.addEventListener(KeyboardEvent.KEY_DOWN, new AsFunction((_, _) => { d.Log.Add("key"); return AsUndefined.Value; }));
            d.stage.addEventListener(Event.ENTER_FRAME, new AsFunction((_, _) => { d.Log.Add($"enterFrame(フレーム {d.__as3_currentFrame})"); return AsUndefined.Value; }));
            var loader = new URLLoader(d.__as3_environment);
            loader.addEventListener(Event.COMPLETE, new AsFunction((_, _) => { d.Log.Add($"complete {loader.data}"); return AsUndefined.Value; }));
            loader.load(new URLRequest("data\\a.xml"));
        };
        host.RunFrame();
        doc.Log.Clear();
        host.RunFrame([new KeyInput(true, 13)]);
        Assert.Equal(new[] { "key", "complete <a/>", "enterFrame(フレーム 2)", "frame2 getTimer=66" }, doc.Log);
    }

    // 通信の口（plan「オンラインサーバ Phase 0」§1.2）: 着いた応答は Idle の段で、入力の後・データの口の完了の前に Runtime へ渡す。
    [Fact]
    public void 通信の口の着いた応答はIdleの段で入力の後とデータの口の完了の前に配る()
    {
        var net = new Net();
        var (host, doc) = Start(files: new() { ["data\\a.xml"] = "<a/>" }, net: net);
        Assert.Same(net, host.Environment.Net);
        AsFunction Logging(Func<string> line) => new((_, _) => { doc.Log.Add(line()); return AsUndefined.Value; });
        doc.OnFrame1 = d =>
        {
            var environment = d.__as3_environment;
            d.stage!.addEventListener(KeyboardEvent.KEY_DOWN, Logging(() => "key"));
            var data = new URLLoader(environment);
            data.addEventListener(Event.COMPLETE, Logging(() => $"data complete {data.data}"));
            data.load(new URLRequest("data\\a.xml"));
            var post = new URLLoader(environment);
            post.addEventListener(Event.OPEN, Logging(() => "net open"));
            post.addEventListener(Event.COMPLETE, Logging(() => $"net complete {post.data}"));
            var fields = new URLVariables();
            AsOps.Set(fields, "mode", "first");
            post.load(new URLRequest("http://127.0.0.1:8080/inishie.cgi") { data = fields, method = URLRequestMethod.POST });
        };
        host.RunFrame();
        Assert.Equal("mode=first", System.Text.Encoding.UTF8.GetString(Assert.Single(net.Sent).Body));
        doc.Log.Clear();
        net.Arrived.Add(new FlashNetResponse(1, 200, "mode=first&error="u8.ToArray()));
        host.RunFrame([new KeyInput(true, 13)]);
        Assert.Equal(new[] { "key", "net open", "net complete mode=first&error=", "data complete <a/>", "frame2 getTimer=66" }, doc.Log);
        Assert.Equal(2, net.Takes);   // フレームごとに 1 回
    }

    // ---- ENTER_FRAME の配送（avm2.rs:379-455・event_dispatcher.rs:28-50・events.rs:501-513）
    [Fact]
    public void enterFrameは表示リストの外の物にも最初に足した順で配り外して足しても順は変わらず配る間に初めて足した物は次のフレームから()
    {
        var environment = new FlashEnvironment();
        var order = new List<string>();
        var events = new List<Event>();
        var offList = new Sprite(environment);   // 表示リストに載らない（原作の Maps）
        var onList = new Sprite(environment);
        var late = new Sprite(environment);
        environment.Stage.addChild(onList);
        AsFunction Listener(string name) => new((_, arguments) => { order.Add(name); events.Add((Event)arguments[0]!); return AsUndefined.Value; });
        var offListener = Listener("off");
        var lateListener = Listener("late");
        offList.addEventListener(Event.ENTER_FRAME, offListener);
        environment.Stage.addEventListener(Event.ENTER_FRAME, Listener("stage"));
        onList.addEventListener(Event.ENTER_FRAME, new AsFunction((_, _) =>
        {
            order.Add("on");
            late.addEventListener(Event.ENTER_FRAME, lateListener);   // 配る間に初めて足す（2 回目からは同じ関数なので足さない）
            return AsUndefined.Value;
        }));
        // 親の capture のリスナーは、子の broadcast では呼ばれない（AT_TARGET だけ）。親自身へは AT_TARGET で配るので、capture のリスナーは呼ばれない。
        environment.Stage.addEventListener(Event.ENTER_FRAME, new AsFunction((_, _) => { order.Add("capture"); return AsUndefined.Value; }), useCapture: true);
        // 表示物でない EventDispatcher には配らない。
        new URLLoader(environment).addEventListener(Event.ENTER_FRAME, Listener("loader"));
        offList.removeEventListener(Event.ENTER_FRAME, offListener);
        offList.addEventListener(Event.ENTER_FRAME, offListener);   // 外して足しても、最初に足した位置のまま

        FrameLifecycle.RunAllPhases(environment);
        Assert.Equal(new[] { "off", "stage", "on" }, order);
        Assert.All(events, e => Assert.Same(events[0], e));   // 1 つの Event を使い回す
        Assert.Equal(EventPhase.AT_TARGET, events[0].eventPhase);
        order.Clear();
        FrameLifecycle.RunAllPhases(environment);
        Assert.Equal(new[] { "off", "stage", "on", "late" }, order);
    }

    // ---- タイムライン（movie_clip.rs:1372-1496・:2446-2511・:896-945・:1644-1907・frame_lifecycle.rs:124-174・container.rs:729-797）
    [Fact]
    public void enterFrameの中のgotoAndPlayはその場で外して名前の子をnullにし次のフレームで進んでスクリプトを1回だけ走らせる()
    {
        int enterFrames = 0;
        var (host, doc) = Start(setup: d =>
        {
            d.OnFrame1 = clip =>
            {
                clip.stop();
                clip.stage!.addEventListener(Event.ENTER_FRAME, new AsFunction((_, _) =>
                {
                    enterFrames++;
                    if (enterFrames == 2)
                    {
                        clip.gotoAndPlay(2d);
                        clip.Log.Add($"goto の後: フレーム {clip.__as3_currentFrame}・loading={clip.loading is not null}");
                    }
                    return AsUndefined.Value;
                }));
            };
            d.OnFrame3 = clip => clip.stop();
        });
        host.RunFrame();
        host.RunFrame();   // 止まっているので進まない
        Assert.Equal(1, doc.__as3_currentFrame);
        Assert.Equal(new[] { "frame1 getTimer=33" }, doc.Log.Skip(2));
        host.RunFrame();   // enterFrame の中の goto（フレーム 2 にスクリプトがあり、goto の中の段で走る）
        Assert.Equal(new[] { "frame1 getTimer=33", "frame2 getTimer=100", "goto の後: フレーム 2・loading=False" }, doc.Log.Skip(2));
        Assert.Equal(2, enterFrames);   // goto の中の段は enterFrame を配らない
        Assert.Null(doc.__as3_childAtDepth(2));
        host.RunFrame();   // 再生中: フレーム 3 へ。深さ 1・5 を外す
        Assert.Equal(3, doc.__as3_currentFrame);
        Assert.Null(doc.load_size);
        Assert.Empty(doc.__as3_children);
        Assert.Equal("frame3", doc.Log[^1]);
        host.RunFrame();   // frame3 が止めた。スクリプトは走らない
        Assert.Equal("frame3", doc.Log[^1]);
        Assert.False(doc.__as3_isPlaying);
    }

    [Fact]
    public void ハンドラーの中のgotoAndStopは置いた子を構築して名前のプロパティへ入れ目的のフレームのスクリプトをその場で走らせる()
    {
        var (host, doc) = Start(setup: d => d.OnFrame3 = clip => clip.stop());
        host.RunFrame();
        host.RunFrame();
        host.RunFrame();
        Assert.Equal(3, doc.__as3_currentFrame);
        doc.Log.Clear();
        doc.gotoAndStop(4d);
        doc.Log.Add("goto の後");
        Assert.Equal(new[] { "frame4 error_text=True", "goto の後" }, doc.Log);
        Assert.Same(doc.__as3_childAtDepth(2), doc.error_text);
        Assert.False(doc.__as3_isPlaying);
        // 同じフレームへの goto（何もしない goto）はスクリプトを走らせない。
        doc.gotoAndStop(4d);
        Assert.Equal(2, doc.Log.Count);
    }

    [Fact]
    public void フレームスクリプトの中のgotoはスクリプトの後に行う()
    {
        var (host, doc) = Start(setup: d =>
        {
            d.OnFrame1 = clip =>
            {
                clip.gotoAndStop(2d);
                clip.Log.Add($"frame1 の終わり: フレーム {clip.__as3_currentFrame}");
            };
        });
        host.RunFrame();
        Assert.Equal(new[] { "frame1 getTimer=33", "frame1 の終わり: フレーム 1", "frame2 getTimer=33" }, doc.Log.Skip(2));
        Assert.Equal(2, doc.__as3_currentFrame);
    }

    [Fact]
    public void AS3のremoveChildを受けた子はタイムラインが外しても名前のプロパティをnullにしない()
    {
        var (host, doc) = Start(setup: d => d.OnFrame1 = clip =>
        {
            var loading = clip.loading!;
            clip.removeChild(loading);
            clip.addChild(loading);   // AS3 が置き直した（Ruffle placed_by_avm2_script）
        });
        host.RunFrame();
        host.RunFrame();   // AS3 が外して置き直した子は深さの表に無いので、フレーム 2 の RemoveObject は何もしない
        Assert.NotNull(doc.loading);
        Assert.Contains(doc.loading, doc.__as3_children);
        Assert.Null(doc.__as3_childAtDepth(2));
    }

    // 同じ親への addChild・addChildAt も placed_by_avm2_script を立てる（Ruffle display_object_container.rs:104-114 add_child_to_displaylist）。
    // 同じ親の中の移動は深さの表から外さない（container.rs:271-301 insert_at_index）ので、タイムラインの RemoveObject は深さの表からだけ外す
    // （movie_clip.rs:4524-4545 remove_object）。
    [Fact]
    public void 同じ親へのaddChildを受けたタイムラインの子はタイムラインが外しても表示に残り名前のプロパティをnullにしない()
    {
        var (host, doc) = Start(setup: d => d.OnFrame1 = clip => clip.addChild(clip.loading!));   // 同じ親の中で手前へ動かす
        host.RunFrame();
        var loading = doc.loading!;
        Assert.Same(loading, doc.__as3_children[^1]);
        Assert.Same(loading, doc.__as3_childAtDepth(2));
        host.RunFrame();   // フレーム 2 の RemoveObject（深さ 2）は深さの表からだけ外す
        Assert.Same(loading, doc.loading);
        Assert.Contains(loading, doc.__as3_children);
        Assert.Same(doc, loading.parent);
        Assert.Null(doc.__as3_childAtDepth(2));

        var (atHost, atDoc) = Start(setup: d => d.OnFrame1 = clip => clip.addChildAt(clip.loading!, 0));
        atHost.RunFrame();
        atHost.RunFrame();
        Assert.NotNull(atDoc.loading);
        Assert.Same(atDoc.loading, atDoc.__as3_children[0]);
    }

    [Fact]
    public void 原作に無いタイムラインの形は未実装()
    {
        var (host, doc) = Start(setup: d => d.OnFrame3 = clip => clip.stop());
        host.RunFrame();
        host.RunFrame();
        host.RunFrame();
        Assert.Throws<AsNotImplementedException>(() => doc.gotoAndStop(1d));          // 逆向きの goto
        Assert.Throws<AsNotImplementedException>(() => doc.gotoAndStop("label"));     // ラベル
        Assert.Throws<AsNotImplementedException>(() => doc.gotoAndStop(2.5));         // 整数でない数
        Assert.Throws<AsNotImplementedException>(() => doc.gotoAndPlay(4d, "Scene 1"));
        Assert.Throws<AsNotImplementedException>(() => doc.addFrameScript(0d));       // 奇数個
        Assert.Throws<AsNotImplementedException>(() => doc.addFrameScript(0d, "関数でない"));
        // フレームの添字は 65535 以上が印（Ruffle movie_clip.rs:16-47 は添字 + 1 を u16 のフレームにする）。65534 は登録できる。
        var script = new AsFunction((_, _) => AsUndefined.Value);
        Assert.Throws<AsNotImplementedException>(() => doc.addFrameScript(65535d, script));
        doc.addFrameScript(65534d, script);
    }

    [Fact]
    public void FrameScriptsの段の中の今のフレームへのaddFrameScriptは未実装でHostを止める()
    {
        var (host, _) = Start(setup: d => d.OnFrame1 = clip => clip.addFrameScript(0d, new AsFunction((_, _) => AsUndefined.Value)));
        Assert.Throws<AsNotImplementedException>(() => host.RunFrame());
        Assert.True(host.Stopped);
    }

    [Fact]
    public void addFrameScriptのnullとundefinedはそのフレームのスクリプトを消す()
    {
        var (host, doc) = Start(setup: d => d.AfterSuper = clip => clip.addFrameScript(1d, null, 2d, AsUndefined.Value));
        host.RunFrame();
        host.RunFrame();
        host.RunFrame();
        Assert.Equal(new[] { "frame1 getTimer=33" }, doc.Log.Skip(2));
        Assert.Equal(3, doc.__as3_currentFrame);
    }

    // goto の最終フレームを超える番号は最終フレームへ丸め、スクリプトは走らせない（Ruffle movie_clip.rs:1710 clamped_frame・:1765 と :1868-1885
    // の hit_target_frame。「gotoAndStop(9999) displays the final frame, but actions don't run!」）。
    [Fact]
    public void 最終フレームを超えるgotoは最終フレームへ丸めスクリプトを走らせない()
    {
        foreach (var (target, expected) in new[] { (99d, Array.Empty<string>()), (5d, new[] { "frame5" }) })
        {
            var (host, doc) = Start(setup: d => d.OnFrame3 = clip => clip.stop());
            host.RunFrame();
            host.RunFrame();
            host.RunFrame();
            doc.Log.Clear();
            doc.addFrameScript(4d, new AsFunction((_, _) => { doc.Log.Add("frame5"); return AsUndefined.Value; }));
            doc.gotoAndStop(target);
            Assert.Equal(5, doc.__as3_currentFrame);
            Assert.Equal(expected, doc.Log);
        }
    }

    // フレームスクリプトの中の goto(0) は何もしない（stop・play も行わない。Ruffle core/src/avm2/globals/flash/display/movie_clip.rs:454-458）。
    // フレームスクリプトの外は 1 へ丸める（movie_clip.rs:896-900）。
    [Fact]
    public void フレームスクリプトの中のgoto0は何もせず外のgoto0は1へ丸める()
    {
        var (host, doc) = Start(setup: d => d.OnFrame1 = clip => clip.gotoAndStop(0d));
        host.RunFrame();
        Assert.Equal(1, doc.__as3_currentFrame);
        Assert.True(doc.__as3_isPlaying);
        host.RunFrame();
        Assert.Equal(2, doc.__as3_currentFrame);

        var (outside, outsideDoc) = Start();
        outside.RunFrame();
        outsideDoc.gotoAndStop(0d);   // フレーム 1 への何もしない goto と stop
        Assert.Equal(1, outsideDoc.__as3_currentFrame);
        Assert.False(outsideDoc.__as3_isPlaying);
    }

    [Fact]
    public void gotoで外す子がフレームスクリプトを持つMovieClipなら未実装()
    {
        var (host, doc) = Start(setup: d => d.OnFrame1 = clip => clip.stop());
        host.RunFrame();
        doc.loading!.addFrameScript(0d, new AsFunction((_, _) => AsUndefined.Value));
        Assert.Throws<AsNotImplementedException>(() => doc.gotoAndStop(3d));   // フレーム 2 の RemoveObject が loading を外す
    }

    [Fact]
    public void 二フレーム以上のMovieClipの最後のフレームからの戻りは未実装でHostを止める()
    {
        var (host, doc) = Start();
        for (int i = 0; i < 5; i++) host.RunFrame();
        Assert.Equal(5, doc.__as3_currentFrame);
        Assert.True(doc.__as3_isPlaying);
        Assert.Throws<AsNotImplementedException>(() => host.RunFrame());
        Assert.True(host.Stopped);
    }

    [Fact]
    public void 空の段落でないHTMLの初期テキストのTextFieldを置くのは未実装()
    {
        var symbol = new TimelineSymbol(255, [[new TimelinePlace(1, Text(9, "<p>abc</p>", html: true), "field", TimelineMatrix.Identity)]]);
        var environment = new FlashEnvironment { Assets = new Assets(new() { ["Door"] = symbol }) };
        Assert.Throws<AsNotImplementedException>(() => new Door(environment).Construct());
        // 空の段落と HTML でない初期テキストは置ける。
        var plain = new TimelineSymbol(255, [[new TimelinePlace(1, Text(9, "abc", html: false), null, TimelineMatrix.Identity)]]);
        var door = new Door(new FlashEnvironment { Assets = new Assets(new() { ["Door"] = plain }) });
        door.Construct();
        Assert.Equal("abc", Assert.IsType<TextField>(Assert.Single(door.__as3_children)).text);
    }

    // 表示リストの外の MovieClip のタイムラインは進めない（設計 §4.1「1 フレームの中の順」。Ruffle は orphan を進める〔frame_lifecycle.rs:81-97〕が、
    // 原作の表示リストの外の MovieClip は 1 フレームの物だけなので省いた。C# だけの構造）。
    [Fact]
    public void 表示リストの外のMovieClipのタイムラインは進めない()
    {
        var environment = new FlashEnvironment { Assets = new Assets(new() { ["Two"] = TwoSymbol }) };
        var off = new Two(environment);
        off.Construct();
        var on = new Two(environment);
        on.Construct();
        environment.Stage.addChild(on);
        FrameLifecycle.RunAllPhases(environment);   // AS3 から作った物は 1 回飛ばす
        FrameLifecycle.RunAllPhases(environment);
        Assert.Equal((1, 2), (off.__as3_currentFrame, on.__as3_currentFrame));
        Assert.True(off.__as3_isPlaying);
    }

    [Fact]
    public void AS3から作ったMovieClipの派生は構築でフレーム1の子を置いて構築し次のEnterを飛ばし1フレームなら止まる()
    {
        var environment = new FlashEnvironment { Assets = new Assets(new() { ["Door"] = DoorSymbol }) };
        var door = new Door(environment);
        door.Construct();
        Assert.Equal(1, door.__as3_currentFrame);
        var picture = Assert.IsType<Bitmap>(Assert.Single(door.__as3_children));
        Assert.False(picture.__as3_awaitingConstruction);
        Assert.Equal(new TimelineMatrix(3, 0, 0, 3, 0, 0), picture.__as3_placeMatrix);
        environment.Stage.addChild(door);
        FrameLifecycle.RunAllPhases(environment);   // 1 回飛ばす
        Assert.True(door.__as3_isPlaying);
        FrameLifecycle.RunAllPhases(environment);   // 1 フレームの最後: 止まる
        Assert.False(door.__as3_isPlaying);
        Assert.Equal(1, door.__as3_currentFrame);
    }

    // ---- リスナーの中の例外（events.rs:403-422・avm2.rs:687-706・movie_clip.rs:2477-2488）
    [Fact]
    public void リスナーの中のAS3のErrorは記録して次のリスナーへ進み未実装は外へ出て口が無ければErrorも外へ出る()
    {
        var environment = new FlashEnvironment();
        var reported = new List<FlashUncaughtError>();
        var called = new List<string>();
        environment.Stage.addEventListener(KeyboardEvent.KEY_DOWN, new AsFunction((_, _) => throw new AsTypeError("Error #1009: x", 1009)));
        environment.Stage.addEventListener(KeyboardEvent.KEY_DOWN, new AsFunction((_, _) => { called.Add("2 つ目"); return AsUndefined.Value; }));
        Assert.Equal(1009, Assert.Throws<AsTypeError>(() => environment.Stage.dispatchEvent(new KeyboardEvent(KeyboardEvent.KEY_DOWN))).errorID);
        Assert.Empty(called);

        environment.UncaughtError = reported.Add;
        environment.Stage.dispatchEvent(new KeyboardEvent(KeyboardEvent.KEY_DOWN));
        Assert.Equal(new[] { "2 つ目" }, called);
        Assert.Equal((1009, "Error dispatching event \"keyDown\""), (reported.Single().Error.errorID, reported.Single().Context));

        // C# の null の受け手（TypeError #1009 に包める）も AS3 の Error。
        var mouse = new FlashEnvironment { UncaughtError = reported.Add };
        mouse.Stage.addEventListener(MouseEvent.MOUSE_DOWN, new AsFunction((_, _) => ((string)null!).Length));
        mouse.Stage.dispatchEvent(new MouseEvent(MouseEvent.MOUSE_DOWN));
        Assert.Equal(1009, reported[^1].Error.errorID);

        // 未実装は外へ出て、次のリスナーへ進まない。
        var stub = new FlashEnvironment { UncaughtError = reported.Add };
        stub.Stage.addEventListener(KeyboardEvent.KEY_UP, new AsFunction((_, _) => throw new AsNotImplementedException("x")));
        stub.Stage.addEventListener(KeyboardEvent.KEY_UP, new AsFunction((_, _) => { called.Add("届かない"); return AsUndefined.Value; }));
        Assert.Throws<AsNotImplementedException>(() => stub.Stage.dispatchEvent(new KeyboardEvent(KeyboardEvent.KEY_UP)));
        Assert.DoesNotContain("届かない", called);
    }

    [Fact]
    public void フレームスクリプトと構築のAS3のErrorは記録してフレームを続け未実装はHostを止める()
    {
        var (host, doc) = Start(setup: d =>
        {
            d.AfterSuper = _ => throw new AsArgumentError("Error #2025: x", 2025);
            d.OnFrame2 = _ => throw new AsRangeError("Error #1125: x", 1125);
            d.OnFrame3 = _ => throw new AsNotImplementedException("Task の外");
        });
        var first = host.RunFrame();
        // 構築の本体の Error（addFrameScript の後）。名前の付いた子は super の中で入っている。
        Assert.Equal((2025, "Error running AVM2 construction for movie clip"), (first.UncaughtErrors.Single().Error.errorID, first.UncaughtErrors.Single().Context));
        Assert.NotNull(doc.loading);
        Assert.Equal("frame1 getTimer=33", doc.Log[^1]);
        var second = host.RunFrame();
        Assert.Equal((1125, "Error running AVM2 frame script"), (second.UncaughtErrors.Single().Error.errorID, second.UncaughtErrors.Single().Context));
        Assert.Equal(2, host.UncaughtErrors.Count);
        Assert.Throws<AsNotImplementedException>(() => host.RunFrame());
        Assert.True(host.Stopped);
        Assert.Throws<InvalidOperationException>(() => host.RunFrame());
    }

    // タイムラインの画像（Bitmap）の、結び付いたクラス（BitmapData の派生）の構築の AS3 の Error は記録して続ける（Ruffle
    // core/src/display_object/bitmap.rs:313-389 post_instantiation: 置いたときに構築し、"Error running AVM2 construction for bitmap data" を記録して、
    // 寸法 0 の破棄済みの BitmapData のまま続ける）。Runtime は構築に失敗した物を持てないので、画像の無い Bitmap にする（描かない）。
    [Fact]
    public void タイムラインの画像のクラスの構築のAS3のErrorは記録して画像の無いBitmapで続け未実装はHostを止める()
    {
        var bad = new TimelineBitmapCharacter(9, "bad", _ => throw new AsArgumentError("Error #2015: Invalid BitmapData.", 2015));
        var (host, doc) = Start(main: new TimelineSymbol(0, [[new TimelinePlace(1, bad, null, TimelineMatrix.Identity)], []]));
        var first = host.RunFrame();
        Assert.Equal((2015, "Error running AVM2 construction for bitmap data"), (first.UncaughtErrors.Single().Error.errorID, first.UncaughtErrors.Single().Context));
        Assert.Null(Assert.IsType<Bitmap>(Assert.Single(doc.__as3_children)).bitmapData);
        Assert.Equal("frame1 getTimer=33", doc.Log[^1]);

        var stub = new TimelineBitmapCharacter(9, "stub", _ => throw new AsNotImplementedException("x"));
        var (stopped, _) = Start(main: new TimelineSymbol(0, [[new TimelinePlace(1, stub, null, TimelineMatrix.Identity)], []]));
        Assert.Throws<AsNotImplementedException>(() => stopped.RunFrame());
        Assert.True(stopped.Stopped);
    }

    // ---- 記録（設計 §4.1「記録」）
    [Fact]
    public void 記録は既定では残さずKeepRecordsならフレームごとに取り出す()
    {
        var environment = new FlashEnvironment { RecordsEnabled = false };
        environment.Mouse.cursor = MouseCursor.BUTTON;
        Assert.Empty(environment.Records);

        var (quiet, quietDoc) = Start(setup: d => d.OnFrame1 = clip => clip.__as3_environment.Mouse.cursor = MouseCursor.BUTTON);
        Assert.Empty(quiet.RunFrame().Records);
        Assert.Empty(quiet.Environment.Records);
        _ = quietDoc;

        var (kept, _) = Start(setup: d => d.OnFrame1 = clip => clip.__as3_environment.Mouse.cursor = MouseCursor.BUTTON, keepRecords: true);
        Assert.Equal(new FlashRecord[] { new CursorWrite("button") }, kept.RunFrame().Records);
        Assert.Empty(kept.Environment.Records);
        Assert.Empty(kept.RunFrame().Records);
    }

    // ---- 入力のイベント（設計 §4.1「入力のイベント」）
    [Fact]
    public void 入力はstageへ配りキーはfocusがあればそこへ座標はstageのマウスになる()
    {
        var (host, doc) = Start(setup: d => d.OnFrame1 = clip => clip.stop());
        host.RunFrame();
        var stage = host.Environment.Stage;
        var seen = new List<string>();
        foreach (string type in new[] { KeyboardEvent.KEY_DOWN, KeyboardEvent.KEY_UP, MouseEvent.MOUSE_DOWN, MouseEvent.MOUSE_UP, MouseEvent.MOUSE_OVER,
                     MouseEvent.MOUSE_OUT, Event.ACTIVATE, Event.DEACTIVATE })
            stage.addEventListener(type, new AsFunction((_, arguments) =>
            {
                var e = (Event)arguments[0]!;
                seen.Add(e is KeyboardEvent key ? $"{e.type} {key.keyCode} alt={key.altKey} target={(ReferenceEquals(e.target, stage) ? "stage" : "focus")}"
                    : $"{e.type} ({stage.mouseX},{stage.mouseY})");
                return AsUndefined.Value;
            }));
        host.RunFrame([new PointerMoveInput(12, 34), new PointerPresenceInput(true), new PointerButtonInput(true), new PointerButtonInput(false),
            new KeyInput(true, 37, AltKey: true), new KeyInput(false, 37), new ActivationInput(false), new ActivationInput(true), new PointerPresenceInput(false)]);
        Assert.Equal(new[]
        {
            "mouseOver (12,34)", "mouseDown (12,34)", "mouseUp (12,34)", "keyDown 37 alt=True target=stage", "keyUp 37 alt=False target=stage",
            "deactivate (12,34)", "activate (12,34)", "mouseOut (12,34)",
        }, seen);
        // focus があればそこが target（bubbles で stage へ届く）。
        stage.focus = doc.load_size;
        seen.Clear();
        host.RunFrame([new KeyInput(true, 13)]);
        Assert.Equal(new[] { "keyDown 13 alt=False target=focus" }, seen);
        // 表示リストに無い物の focus へも配る（Ruffle player.rs:1229-1241 はフォーカスの物を target にし、stage.focus の書込み〔stage.rs:192-211〕は
        // 表示リストを見ない）。bubble の先に stage が無いので stage のリスナーには届かない。
        var offStage = new TextField(host.Environment);
        var focused = new List<string>();
        offStage.addEventListener(KeyboardEvent.KEY_DOWN, new AsFunction((_, arguments) =>
        {
            focused.Add($"{((Event)arguments[0]!).type} {((KeyboardEvent)arguments[0]!).keyCode}");
            return AsUndefined.Value;
        }));
        stage.focus = offStage;
        seen.Clear();
        host.RunFrame([new KeyInput(true, 65)]);
        Assert.Equal(new[] { "keyDown 65" }, focused);
        Assert.Empty(seen);
    }

    [Fact]
    public void stageでない物へのactivateと表示物へのframeConstructedのリスナーは未実装()
    {
        var environment = new FlashEnvironment();
        var sprite = new Sprite(environment);
        var listener = new AsFunction((_, _) => AsUndefined.Value);
        Assert.Throws<AsNotImplementedException>(() => sprite.addEventListener(Event.ACTIVATE, listener));
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(environment).addEventListener(Event.DEACTIVATE, listener));
        Assert.Throws<AsNotImplementedException>(() => sprite.addEventListener("frameConstructed", listener));
        Assert.Throws<AsNotImplementedException>(() => sprite.addEventListener("exitFrame", listener));
        environment.Stage.addEventListener(Event.ACTIVATE, listener);
    }
}
