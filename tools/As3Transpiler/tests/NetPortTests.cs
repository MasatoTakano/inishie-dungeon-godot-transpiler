using System.Text;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 偽の通信の口（送った要求を持ち、番号は 101 から）。
internal sealed class FakeNet : IFlashNet
{
    public readonly List<FlashNetRequest> Sent = new();
    public readonly List<int> Cancelled = new();

    public int Send(FlashNetRequest request)
    {
        Sent.Add(request);
        return 100 + Sent.Count;
    }

    public void Cancel(int id) => Cancelled.Add(id);
}

// 通信の口（URLLoader のデータ付きの POST）と URLVariables の encode・decode。期待値は plan 2026-12-06-online-server-phase0 §1.1 の
// 決定 1〜4（Ruffle f442d833 と ActionScript 3.0 Reference から決めた。根拠の行は plan の各項）。
public sealed class NetPortTests
{
    private const string Url = "http://127.0.0.1:8080/inishie.cgi";

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static URLVariables Fields(params (string Name, object? Value)[] fields)
    {
        var variables = new URLVariables();
        foreach (var (name, value) in fields) AsOps.Set(variables, name, value);
        return variables;
    }

    private static URLRequest Post(object? data) => new(Url) { data = data, method = URLRequestMethod.POST };

    private static string Describe(object? data) => data switch
    {
        URLVariables variables => "vars " + variables.toString(),
        string text => "text " + text,
        _ => AsOps.ToString(data),
    };

    // open・complete・ioError を、そのときの data と一緒に控える。
    private static List<string> Listen(URLLoader loader)
    {
        var seen = new List<string>();
        foreach (string type in new[] { Event.OPEN, Event.COMPLETE, IOErrorEvent.IO_ERROR })
            loader.addEventListener(type, new AsFunction((_, arguments) =>
            {
                seen.Add($"{((Event)arguments[0]!).type}: {Describe(loader.data)}");
                return AsUndefined.Value;
            }));
        return seen;
    }

    // ---- 決定 1・3（成功）
    [Fact]
    public void URLVariablesのPOSTは本文を通信の口へ渡し応答を配るとopenの後にdecodeしたdataを入れてcompleteを配る()
    {
        var net = new FakeNet();
        var environment = new FlashEnvironment { Net = net };
        var loader = new URLLoader(environment);
        var request = Fields(("mode", "first"), ("account", "1<>id<>pw"), ("trial", ""), ("version", "1.03501"));
        loader.data = request;
        loader.dataFormat = URLLoaderDataFormat.VARIABLES;
        var seen = Listen(loader);
        loader.load(Post(request));

        var sent = Assert.Single(net.Sent);
        Assert.Equal((Url, "POST", "application/x-www-form-urlencoded"), (sent.Url, sent.Method, sent.ContentType));
        Assert.Equal("mode=first&account=1%3C%3Eid%3C%3Epw&trial=&version=1%2E03501", Encoding.UTF8.GetString(sent.Body));
        // 応答を渡すまで data を変えず、事象も配らない（データの口の待ち行列にも積まない）。
        Assert.Same(request, loader.data);
        Assert.Empty(seen);
        Assert.Equal(0, environment.__as3_PendingCompletions);
        Assert.Equal(0, environment.__as3_DeliverCompletions());
        Assert.Empty(seen);

        environment.__as3_CompleteNet(new FlashNetResponse(101, 200, Bytes("mode=first&error=&name=%E3%81%82%20b")));
        Assert.Equal(new[] { "open: vars mode=first&account=1%3C%3Eid%3C%3Epw&trial=&version=1%2E03501", "complete: vars mode=first&error=&name=%E3%81%82%20b" },
            seen);
        var data = Assert.IsType<URLVariables>(loader.data);
        Assert.NotSame(request, data);
        Assert.Equal(("first", "", "あ b"), (AsOps.Get(data, "mode"), AsOps.Get(data, "error"), AsOps.Get(data, "name")));
        Assert.Same(AsUndefined.Value, AsOps.Get(data, "account"));
        // 同じ番号の応答はもう配らない。
        environment.__as3_CompleteNet(new FlashNetResponse(101, 200, Bytes("mode=again")));
        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public void TEXTの応答はBOMを除いた文字列で状態は200から299を成功にする()
    {
        var net = new FakeNet();
        var environment = new FlashEnvironment { Net = net };
        var loader = new URLLoader(environment);
        Assert.Equal("text", loader.dataFormat);
        var seen = Listen(loader);
        loader.load(Post(Fields(("mode", "first"))));
        environment.__as3_CompleteNet(new FlashNetResponse(101, 299, [0xEF, 0xBB, 0xBF, .. Bytes("mode=first&a=%41")]));
        Assert.Equal(new[] { "open: null", "complete: text mode=first&a=%41" }, seen);
    }

    // ---- 決定 3（失敗）: open を配らず ioError だけ。data は TEXT なら ""、VARIABLES は変えない。
    [Theory]
    [InlineData(0, false)]
    [InlineData(199, true)]
    [InlineData(300, true)]
    [InlineData(400, true)]
    [InlineData(500, true)]
    public void 本文の無い応答と200から299の外の状態はioErrorだけを配る(int status, bool withBody)
    {
        var net = new FakeNet();
        var environment = new FlashEnvironment { Net = net };
        var text = new URLLoader(environment);
        var variables = new URLLoader(environment) { dataFormat = URLLoaderDataFormat.VARIABLES };
        var request = Fields(("mode", "first"));
        variables.data = request;
        var seenText = Listen(text);
        var seenVariables = Listen(variables);
        text.load(Post(request));
        variables.load(Post(request));
        byte[]? body = withBody ? Bytes("mode=first") : null;
        environment.__as3_CompleteNet(new FlashNetResponse(101, status, body));
        environment.__as3_CompleteNet(new FlashNetResponse(102, status, body));
        Assert.Equal(new[] { "ioError: text " }, seenText);
        Assert.Equal(new[] { "ioError: vars mode=first" }, seenVariables);
        Assert.Same(request, variables.data);
        Assert.IsType<IOErrorEvent>(LastEvent(environment, net));
    }

    // ioError の事象は IOErrorEvent（原作のリスナーの仮引数の型: AccessClass.as:1755）。
    private static Event LastEvent(FlashEnvironment environment, FakeNet net)
    {
        Event? got = null;
        var loader = new URLLoader(environment);
        loader.addEventListener(IOErrorEvent.IO_ERROR, new AsFunction((_, arguments) => { got = (Event)arguments[0]!; return AsUndefined.Value; }));
        loader.load(Post(Fields(("mode", "x"))));
        environment.__as3_CompleteNet(new FlashNetResponse(100 + net.Sent.Count, 500, null));
        return got!;
    }

    // ---- 決定 4（close）
    [Fact]
    public void 送っている間のcloseは口の要求をやめ後で着いた応答を配らない()
    {
        var net = new FakeNet();
        var environment = new FlashEnvironment { Net = net };
        var loader = new URLLoader(environment);
        var seen = Listen(loader);
        loader.load(Post(Fields(("mode", "first"))));
        loader.close();
        Assert.Equal(new[] { 101 }, net.Cancelled);
        environment.__as3_CompleteNet(new FlashNetResponse(101, 200, Bytes("mode=first")));
        Assert.Empty(seen);
        Assert.Null(loader.data);
        // やめた後と、配った後の close は何もしない（決定 4。原作は配った後に close を呼ぶ: Main.as:1662・:1674）。
        loader.close();
        loader.load(Post(Fields(("mode", "again"))));
        environment.__as3_CompleteNet(new FlashNetResponse(102, 200, Bytes("mode=again")));
        loader.close();
        var failed = new URLLoader(environment);
        failed.load(Post(Fields(("mode", "x"))));
        environment.__as3_CompleteNet(new FlashNetResponse(103, 0, null));
        failed.close();
        Assert.Equal(new[] { 101 }, net.Cancelled);
        Assert.Equal(new[] { "open: null", "complete: text mode=again" }, seen);
    }

    [Fact]
    public void 読込みを始めていないURLLoaderのcloseはIOErrorの2029()
    {
        var error = Assert.Throws<IOError>(() => new URLLoader(new FlashEnvironment()).close());
        Assert.Equal((2029, "IOError", "Error #2029: This URLStream object does not have a stream opened."), (error.errorID, error.name, error.message));
        Assert.True(AsError.TryWrap(error, out _));
    }

    [Fact]
    public void データの口で読み終えたURLLoaderのcloseは何もせず読んでいる間のcloseは未実装()
    {
        var environment = new FlashEnvironment { Data = new OneFile() };
        var loader = new URLLoader(environment);
        loader.load(new URLRequest("a"));
        Assert.Throws<AsNotImplementedException>(() => loader.close());
        environment.__as3_DeliverCompletions();
        loader.close();
        Assert.Equal("a", loader.data);
    }

    private sealed class OneFile : IFlashData
    {
        public byte[]? Read(string url) => Bytes(url);
    }

    // ---- 決定 1・2: encode と decode
    [Fact]
    public void encodeは英数字のほかをUTF8のXXにし足した順で並べdecodeで戻る()
    {
        var variables = Fields(("a b", "x y"), ("plus", "1+1"), ("amp", "a&b"), ("eq", "a=b"), ("pct", "100%"), ("lf", "1\n2"), ("crlf", "1\r\n2"),
            ("ja", "あいう"), ("sym", "-._~*"), ("empty", ""), ("slot", 2), ("rate", 1.5), ("flag", true));
        string encoded = variables.toString();
        Assert.Equal("a%20b=x%20y&plus=1%2B1&amp=a%26b&eq=a%3Db&pct=100%25&lf=1%0A2&crlf=1%0D%0A2&ja=%E3%81%82%E3%81%84%E3%81%86"
            + "&sym=%2D%2E%5F%7E%2A&empty=&slot=2&rate=1%2E5&flag=true", encoded);
        Assert.Equal(encoded, AsOps.ToString(variables));
        var decoded = new URLVariables(encoded);
        Assert.Equal(new object?[] { "a b", "plus", "amp", "eq", "pct", "lf", "crlf", "ja", "sym", "empty", "slot", "rate", "flag" }, AsOps.ForInKeys(decoded));
        Assert.Equal(new object?[] { "x y", "1+1", "a&b", "a=b", "100%", "1\n2", "1\r\n2", "あいう", "-._~*", "", "2", "1.5", "true" },
            AsOps.ForInKeys(decoded).Select(name => AsOps.Get(decoded, (string)name!)));
        Assert.Equal("", new URLVariables().toString());
    }

    [Fact]
    public void decodeは小文字のXXと生の字を読み同じ名前はArrayで最初のイコールで分ける()
    {
        var decoded = new URLVariables("a=%e3%81%82&b=b=c&c=x&c=y&c=z&d=あ%20\n&=v");
        Assert.Equal("あ", AsOps.Get(decoded, "a"));
        Assert.Equal("b=c", AsOps.Get(decoded, "b"));
        Assert.Equal(new object?[] { "x", "y", "z" }, GeneratorCorpus.Elements(AsOps.Get(decoded, "c")));
        Assert.Equal("あ \n", AsOps.Get(decoded, "d"));
        Assert.Equal("v", AsOps.Get(decoded, ""));
        Assert.Equal(new object?[] { "a", "b", "c", "d", "" }, AsOps.ForInKeys(decoded));
    }

    [Theory]
    [InlineData("a=1&")]
    [InlineData("a=1&&b=2")]
    [InlineData("a")]
    public void イコールの無い組はError2101(string source)
    {
        var error = Assert.Throws<AsError>(() => new URLVariables(source));
        Assert.Equal((2101, "Error #2101: The String passed to URLVariables.decode() must be a URL-encoded query string containing name/value pairs."),
            (error.errorID, error.message));
    }

    // ---- 未実装の印（plan §1.1 の決定 1〜4 の「未実装の印」）
    [Theory]
    [InlineData("a=1+1")]
    [InlineData("a=%")]
    [InlineData("a=%A")]
    [InlineData("a=%G0")]
    [InlineData("a=%E3%81")]
    [InlineData("a=%00")]
    [InlineData("a=\0")]
    public void 決まらないdecodeの形は未実装(string source) =>
        Assert.Throws<AsNotImplementedException>(() => new URLVariables(source));

    [Fact]
    public void 決まらないencodeの形は未実装()
    {
        Assert.Throws<AsNotImplementedException>(() => Fields(("a", AsArray.Of("x", "y"))).toString());
        Assert.Throws<AsNotImplementedException>(() => Fields(("a", null)).toString());
        Assert.Throws<AsNotImplementedException>(() => Fields(("a", AsUndefined.Value)).toString());
        Assert.Throws<AsNotImplementedException>(() => Fields(("1", "x")).toString());
    }

    [Fact]
    public void 原作に無い送り方は未実装で口へ渡さない()
    {
        var net = new FakeNet();
        var environment = new FlashEnvironment { Net = net };
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(new FlashEnvironment()).load(Post(Fields(("mode", "first")))));   // 通信の口が未設定
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(environment).load(Post(new URLVariables())));   // 空の本文（Flash は GET にする）
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(environment).load(Post("mode=first")));
        Assert.Throws<AsNotImplementedException>(() => new URLLoader(environment).load(new URLRequest(Url) { data = Fields(("mode", "first")) }));   // GET
        Assert.Empty(net.Sent);
        var sending = new URLLoader(environment);
        sending.load(Post(Fields(("mode", "first"))));
        Assert.Throws<AsNotImplementedException>(() => sending.load(Post(Fields(("mode", "again")))));
        Assert.Single(net.Sent);
    }

    [Theory]
    [InlineData("variables", "")]
    [InlineData("variables", "mode")]
    [InlineData("variables", "a=1+1")]
    [InlineData("binary", "mode=first")]
    [InlineData("html", "mode=first")]
    public void 決まらない応答の形と原作に無いdataFormatは配るときに未実装(string format, string body)
    {
        var environment = new FlashEnvironment { Net = new FakeNet() };
        var loader = new URLLoader(environment) { dataFormat = format };
        loader.load(Post(Fields(("mode", "first"))));
        Assert.Throws<AsNotImplementedException>(() => environment.__as3_CompleteNet(new FlashNetResponse(101, 200, Bytes(body))));
    }

    [Theory]
    [InlineData("progress", 200)]
    [InlineData("httpStatus", 200)]
    [InlineData("httpStatus", 500)]
    public void progressとhttpStatusのリスナーは配るときに未実装(string type, int status)
    {
        var environment = new FlashEnvironment { Net = new FakeNet() };
        var loader = new URLLoader(environment);
        loader.addEventListener(type, new AsFunction((_, _) => AsUndefined.Value));
        loader.load(Post(Fields(("mode", "first"))));
        Assert.Throws<AsNotImplementedException>(() => environment.__as3_CompleteNet(new FlashNetResponse(101, status, Bytes("mode=first"))));
    }
}
