using System.Text;
using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Godot での起動の設計 §4.2（環境の口）の規則。期待値は Ruffle f442d833・avmplus の読んだ行（設計の表の「根拠・試し」）から作った。
public sealed class EnvironmentPortTests
{
    private sealed class Store : IFlashSave
    {
        public readonly Dictionary<(string, string), string> Files = new();
        public readonly List<string> Reads = new();
        public string? Read(string name, string localPath)
        {
            Reads.Add(name + "@" + localPath);
            return Files.GetValueOrDefault((name, localPath));
        }
        public void Write(string name, string localPath, string contents) => Files[(name, localPath)] = contents;
    }

    // ---- SharedObject（shared_object.rs:38-175・:203-223）
    [Fact]
    public void getLocalは同じ名前で同じ物を返し保存の口から読み無ければ空のObjectでflushは空なら書かずflushedを返す()
    {
        var store = new Store();
        var environment = new FlashEnvironment { Save = store };
        var first = SharedObject.getLocal(environment, "InishieCloneSaveData", "/");
        Assert.Same(first, SharedObject.getLocal(environment, "InishieCloneSaveData", "/"));
        Assert.NotSame(first, SharedObject.getLocal(environment, "InishieData", "/"));
        Assert.Equal(new[] { "InishieCloneSaveData@/", "InishieData@/" }, store.Reads);
        Assert.IsType<AsObject>(first.data);
        Assert.Same(AsUndefined.Value, AsOps.Get(first.data, "quest"));
        Assert.Equal("flushed", first.flush());
        Assert.Empty(store.Files);
    }

    [Fact]
    public void flushした中身は別の環境のgetLocalで値の型を保って読める()
    {
        var store = new Store();
        var environment = new FlashEnvironment { Save = store };
        var saved = SharedObject.getLocal(environment, "InishieCloneSaveData", "/");
        var inner = new AsObject { ["n"] = -0d };
        AsOps.Set(saved.data, "chara", "あ/い");
        AsOps.Set(saved.data, "dropRandIndex", 0);
        AsOps.Set(saved.data, "rate", 1.5);
        AsOps.Set(saved.data, "nan", double.NaN);
        AsOps.Set(saved.data, "flag", true);
        AsOps.Set(saved.data, "none", null);
        AsOps.Set(saved.data, "missing", AsUndefined.Value);
        AsOps.Set(saved.data, "item", AsArray.Of("a", 2, AsArray.Of(true), inner));
        Assert.Equal("flushed", saved.flush());
        Assert.Single(store.Files);

        var loaded = SharedObject.getLocal(new FlashEnvironment { Save = store }, "InishieCloneSaveData", "/").data;
        Assert.Equal("あ/い", AsOps.Get(loaded, "chara"));
        Assert.Equal(0d, AsOps.Get(loaded, "dropRandIndex"));
        Assert.Equal(1.5, AsOps.Get(loaded, "rate"));
        Assert.True(double.IsNaN((double)AsOps.Get(loaded, "nan")!));
        Assert.Equal(true, AsOps.Get(loaded, "flag"));
        Assert.Null(AsOps.Get(loaded, "none"));
        Assert.Same(AsUndefined.Value, AsOps.Get(loaded, "missing"));
        var item = Assert.IsType<AsArray>(AsOps.Get(loaded, "item"));
        Assert.Equal(4u, item.length);
        Assert.Equal(("a", 2d), (item[0], item[1]));
        Assert.Equal(true, Assert.IsType<AsArray>(item[2])[0]);
        Assert.True(double.IsNegative((double)AsOps.Get(Assert.IsType<AsObject>(item[3]), "n")!));
        // 名前は足した順（for-in の順は観測の表 #6 のまま）。
        Assert.Equal(new[] { "chara", "dropRandIndex", "rate", "nan", "flag", "none", "missing", "item" }, AsMembersOf(loaded));
    }

    private static IEnumerable<string> AsMembersOf(object bag) =>
        typeof(AsOps).Assembly.GetType("As3Transpiler.Runtime.AsMembers")!.GetMethod("Bag")!.Invoke(null, [bag]) is Dictionary<string, object?> names
            ? names.Keys : throw new InvalidOperationException();

    [Fact]
    public void 原作に無いgetLocalとflushの形は未実装()
    {
        var environment = new FlashEnvironment { Save = new Store() };
        Assert.Throws<AsNotImplementedException>(() => SharedObject.getLocal(new FlashEnvironment(), "a", "/"));   // 保存の口が未設定
        Assert.Throws<AsNotImplementedException>(() => SharedObject.getLocal(environment, "a b", "/"));
        Assert.Throws<AsNotImplementedException>(() => SharedObject.getLocal(environment, null!, "/"));
        Assert.Throws<AsNotImplementedException>(() => SharedObject.getLocal(environment, "a", "/game"));
        // null の localPath は Ruffle では SWF のパス（"/" と別の保存。shared_object.rs:91-130）で、Host は SWF のパスを持たない。
        Assert.Throws<AsNotImplementedException>(() => SharedObject.getLocal(environment, "a", null));
        Assert.Throws<AsNotImplementedException>(() => SharedObject.getLocal(environment, "a", "/", secure: true));
        var so = SharedObject.getLocal(environment, "a", "/");
        AsOps.Set(so.data, "sprite", new Sprite(environment));
        Assert.Throws<AsNotImplementedException>(() => so.flush());
        AsOps.Set(so.data, "sprite", null);
        var holed = new AsArray();
        holed[2] = "x";
        AsOps.Set(so.data, "holed", holed);
        Assert.Throws<AsNotImplementedException>(() => so.flush());
        var cycle = new AsObject();
        cycle["self"] = cycle;
        AsOps.Set(so.data, "holed", cycle);
        Assert.Throws<AsNotImplementedException>(() => so.flush());
        // 対にならないサロゲートを含む文字列（値と名前）。JSON の書き手は黙って U+FFFD に置き換えるので、書く前に止める（Flash Player の AMF3 の
        // 形は確かめていない）。対になったサロゲートは書ける。
        AsOps.Set(so.data, "holed", "a\uD800");
        Assert.Throws<AsNotImplementedException>(() => so.flush());
        AsOps.Set(so.data, "holed", null);
        AsOps.Set(so.data, "\uDC00", 1);
        Assert.Throws<AsNotImplementedException>(() => so.flush());
        var pair = SharedObject.getLocal(environment, "pair", "/");
        AsOps.Set(pair.data, "s", "😀");
        Assert.Equal("flushed", pair.flush());
    }

    // ---- URLLoader（loader.rs:1210-1362・byte_array.rs:207-232）
    private sealed class Files(Dictionary<string, byte[]> files) : IFlashData
    {
        public readonly List<string> Asked = new();
        public byte[]? Read(string url)
        {
            Asked.Add(url);
            return files.GetValueOrDefault(url);
        }
    }

    [Fact]
    public void URLLoaderのloadはデータの口で読み完了を配るまでdataを変えず配るときopenの後にdataを入れてcompleteを配る()
    {
        var files = new Files(new() { ["data\\inishieFirst.xml"] = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("<x>あ</x>")] });
        var environment = new FlashEnvironment { Data = files };
        var loader = new URLLoader(environment);
        var seen = new List<string>();
        loader.addEventListener(Event.OPEN, new AsFunction((_, _) => { seen.Add($"open data={AsOps.ToString(loader.data)}"); return AsUndefined.Value; }));
        loader.addEventListener(Event.COMPLETE, new AsFunction((_, _) => { seen.Add($"complete data={loader.data}"); return AsUndefined.Value; }));
        loader.load(new URLRequest("data\\inishieFirst.xml"));
        Assert.Equal(new[] { "data\\inishieFirst.xml" }, files.Asked);
        Assert.Null(loader.data);
        Assert.Empty(seen);
        Assert.Equal(1, environment.__as3_PendingCompletions);
        Assert.Equal(1, environment.__as3_DeliverCompletions());
        Assert.Equal(new[] { "open data=null", "complete data=<x>あ</x>" }, seen);
        Assert.Equal(0, environment.__as3_DeliverCompletions());
    }

    // 配る間に積まれた完了は、その回には配らず次の回に配る（plan §3 の契約 3。Host では次のフレームの Idle の段）。
    [Fact]
    public void 完了を配る間に積まれた完了は次の回に配る()
    {
        var files = new Files(new() { ["a"] = [0x61], ["b"] = [0x62] });
        var environment = new FlashEnvironment { Data = files };
        var first = new URLLoader(environment);
        var second = new URLLoader(environment);
        var seen = new List<string>();
        first.addEventListener(Event.COMPLETE, new AsFunction((_, _) =>
        {
            seen.Add("a");
            second.load(new URLRequest("b"));
            return AsUndefined.Value;
        }));
        second.addEventListener(Event.COMPLETE, new AsFunction((_, _) => { seen.Add("b"); return AsUndefined.Value; }));
        first.load(new URLRequest("a"));
        Assert.Equal(1, environment.__as3_DeliverCompletions());
        Assert.Equal(new[] { "a" }, seen);
        Assert.Equal(1, environment.__as3_PendingCompletions);
        Assert.Equal(1, environment.__as3_DeliverCompletions());
        Assert.Equal(new[] { "a", "b" }, seen);
    }

    [Fact]
    public void 原作に無いURLLoaderの形は未実装()
    {
        var environment = new FlashEnvironment { Data = new Files(new() { ["a"] = [0x61], ["utf16"] = [0xFF, 0xFE, 0x61, 0x00], ["bad"] = [0xC3] }) };
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(new FlashEnvironment()).load(new URLRequest("a")));   // データの口が未設定
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(environment).load(new URLRequest("無い")));
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(environment).load(new URLRequest("utf16")));
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(environment).load(new URLRequest("bad")));
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(environment).load(new URLRequest("a") { data = new URLVariables() }));
        var progress = new URLLoader(environment);
        progress.addEventListener("progress", new AsFunction((_, _) => AsUndefined.Value));
        progress.load(new URLRequest("a"));
        Assert.Throws<AsNotImplementedException>(() => environment.__as3_DeliverCompletions());
    }

    // ---- Security・Capabilities・IME（security.rs:74-81・Capabilities.as:38-41・IME.as:33-41）
    [Fact]
    public void loadPolicyFileは何もせずhasIMEはfalseでIMEのenabledは書いた値を持ち書く前の読取りは未実装()
    {
        var environment = new FlashEnvironment();
        Security.loadPolicyFile(environment, "http://inishie-dungeon.com/crossdomain.xml");
        Assert.False(environment.Capabilities.hasIME);
        Assert.Throws<AsNotImplementedException>(() => environment.IME.enabled);
        environment.IME.enabled = false;
        Assert.False(environment.IME.enabled);
        AsOps.Set(environment.IME, "enabled", true);
        Assert.Equal(true, AsOps.Get(environment.IME, "enabled"));
    }

    // ---- loaderInfo（display_object.rs:786-806・display_object.rs:2764-2779・loader_info.rs:81-130・:522-548）
    private sealed class Root : MovieClip
    {
        private Root(FlashEnvironment environment) : base(environment) { }
        private void __as3_construct_Root() => __as3_construct_MovieClip();
    }

    [Fact]
    public void loaderInfoは根と子孫で根のLoaderInfoでstageはstageのLoaderInfoで表示リストの外はnull()
    {
        var host = new FlashHost(new FlashHostOptions { Assets = new EmptyAssets(),
            Movie = new FlashMovie(3_690_372, new Dictionary<string, string> { ["log"] = "x" }) });
        var root = host.LoadDocument(typeof(Root));
        var child = new Sprite(host.Environment);
        root.addChild(child);
        var stageInfo = host.Environment.Stage.loaderInfo!;
        Assert.Same(root.loaderInfo, child.loaderInfo);
        Assert.NotSame(stageInfo, root.loaderInfo);
        Assert.Null(new Sprite(host.Environment).loaderInfo);
        Assert.Equal(3_690_372u, stageInfo.bytesLoaded);
        Assert.Equal(3_690_372u, root.loaderInfo!.bytesLoaded);
        var parameters = root.loaderInfo.parameters;
        Assert.NotSame(parameters, root.loaderInfo.parameters);
        Assert.Equal("x", AsOps.Get(parameters, "log"));
        Assert.Same(AsUndefined.Value, AsOps.Get(parameters, "myid"));
        // 読込みの情報が無ければ未実装。
        Assert.Throws<AsNotImplementedException>(() => new FlashEnvironment().Stage.loaderInfo!.bytesLoaded);
        // Host の既定は原作の SWF の値（3,690,372 バイト・起動の引数なし）。
        Assert.Equal(3_690_372u, SwfMovieInfo.Movie.BytesTotal);
        Assert.Empty(SwfMovieInfo.Movie.Parameters);
    }

    private sealed class EmptyAssets : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => null;
        public object? Sound(string className) => null;
        public TimelineSymbol? MovieClip(string className) => null;
    }

    // ---- Math.random（avmplus core/MathUtils.cpp:1596-1732）。期待値は、C の long が 64 ビットの計算の幅で写した別の実装（Python）で出した
    // 値（%TEMP%\opencode\as3t-godot\task1\tools\avm_random_expected.py。Runtime は 32 ビットの int で計算する）。
    [Theory]
    [InlineData(1u, new[] { 0.8126895087771118, 0.35528838401660323, 0.23282183334231377, 0.5046430486254394, 0.45788082107901573 })]
    [InlineData(0x12345678u, new[] { 0.04338208353146911, 0.7209327584132552, 0.3004122097045183, 0.39107494708150625, 0.9859317694790661 })]
    [InlineData(4294967295u, new[] { 0.04864023486152291, 0.26980096148326993, 0.42553416220471263, 0.5310536921024323, 0.3411428015679121 })]
    public void Mathのrandomはavmplusの手順で種から決まる(uint seed, double[] expected)
    {
        var environment = new FlashEnvironment { RandomSeed = seed };
        Assert.Equal(expected, Enumerable.Range(0, 5).Select(_ => AsMath.random(environment)));
        // 環境ごとの列。
        var other = new FlashEnvironment { RandomSeed = seed };
        Assert.Equal(expected[0], AsMath.random(other));
    }

    [Fact]
    public void Mathのrandomの種が未設定か0なら未実装()
    {
        Assert.Throws<AsNotImplementedException>(() => AsMath.random(new FlashEnvironment()));
        Assert.Throws<AsNotImplementedException>(() => AsMath.random(new FlashEnvironment { RandomSeed = 0 }));
    }

    // ---- getTimer（R4: int(フレーム × 1000 / 30)）
    [Fact]
    public void getTimerはHostのフレームから決まる()
    {
        var host = new FlashHost(new FlashHostOptions { Assets = new EmptyAssets() });
        host.LoadDocument(typeof(Root));
        Assert.Equal(0, AsGlobal.getTimer(host.Environment));
        var times = new List<int>();
        for (int i = 0; i < 31; i++)
        {
            host.RunFrame();
            times.Add(AsGlobal.getTimer(host.Environment));
        }
        Assert.Equal((33, 66, 1000, 1033), (times[0], times[1], times[29], times[30]));
    }

    // ---- navigateToURL（Ruffle f442d833 core/src/avm2/globals/flash/net.rs:76-105・net.as:6・core/src/backend/navigator.rs:77-88、desktop の
    // navigator frontend-utils/src/backends/navigator.rs:140-186〔window を見ない〕。plan「原作のリプレイ」§1.3）。URL は原作の形（TwitterButton.as:123・
    // Main.as:27）。
    [Fact]
    public void navigateToURLは要求のurlをHostのブラウザの遷移の口へ渡しmethodの大文字小文字を見ない()
    {
        const string twitter = "http://twitter.com/share?text=%E3%81%82&hashtags=InishieDungeon&url=http%3A%2F%2Finishie%2Ddungeon%2Ecom%2F%3Flog%3D1";
        var urls = new List<string>();
        var host = new FlashHost(new FlashHostOptions { Assets = new EmptyAssets(), NavigateToUrl = urls.Add });
        AsGlobal.navigateToURL(host.Environment, new URLRequest(twitter));
        AsGlobal.navigateToURL(host.Environment, new URLRequest("http://inishie-dungeon.com/") { method = "get" });
        Assert.Equal(new[] { twitter, "http://inishie-dungeon.com/" }, urls);
    }

    [Fact]
    public void 口が未設定か原作に無いnavigateToURLの形は未実装で口へ渡さない()
    {
        var urls = new List<string>();
        var environment = new FlashEnvironment { NavigateToUrl = urls.Add };
        Assert.Throws<AsNotImplementedException>(() => AsGlobal.navigateToURL(new FlashEnvironment(), new URLRequest("http://inishie-dungeon.com/")));
        Assert.Throws<AsNotImplementedException>(() => AsGlobal.navigateToURL(environment, null!));
        Assert.Throws<AsNotImplementedException>(() => AsGlobal.navigateToURL(environment, new URLRequest()));
        Assert.Throws<AsNotImplementedException>(() => AsGlobal.navigateToURL(environment, new URLRequest("http://a.invalid/") { data = new URLVariables() }));
        Assert.Throws<AsNotImplementedException>(() => AsGlobal.navigateToURL(environment, new URLRequest("http://a.invalid/") { data = "a=1" }));
        Assert.Throws<AsNotImplementedException>(() => AsGlobal.navigateToURL(environment, new URLRequest("http://a.invalid/") { method = URLRequestMethod.POST }));
        Assert.Throws<AsNotImplementedException>(() => AsGlobal.navigateToURL(environment, new URLRequest("http://a.invalid/"), "_blank"));
        Assert.Empty(urls);
    }
}
