using System.Net;
using System.Text;
using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Host の通信の口（HttpNet。plan「オンラインサーバ Phase 0」§1.2）。HTTP は偽の HttpMessageHandler が返す（実のソケットは使わない。
// 端から端は plan の Task 6）。
public sealed class HttpNetTests
{
    private const string Url = "http://127.0.0.1:8080/inishie.cgi";
    private const string Form = "application/x-www-form-urlencoded";

    private static FlashNetRequest Post(string body) => new(Url, "POST", Form, Encoding.UTF8.GetBytes(body));

    // 偽の HTTP（要求ごとに respond を呼ぶ。送りのスレッドから呼ばれる）。
    private sealed class FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string body) => new(status) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) };

    private static string Describe(FlashNetResponse response) =>
        $"{response.Id} {response.Status} {(response.Body is null ? "null" : Encoding.UTF8.GetString(response.Body))}";

    [Fact]
    public void 要求はPOSTの本文とContentTypeのまま送り応答の状態と本文をそのまま返す()
    {
        var seen = new List<string>();
        var net = new HttpNet(wait: true, new FakeHandler(async request =>
        {
            string body = Encoding.UTF8.GetString(await request.Content!.ReadAsByteArrayAsync());
            lock (seen) seen.Add($"{request.Method} {request.RequestUri} {request.Content.Headers.ContentType} {body}");
            return Reply(body == "mode=bad" ? HttpStatusCode.BadRequest : HttpStatusCode.OK, "mode=first&error=%E3%81%82");
        }));
        Assert.Equal(1, net.Send(Post("mode=first&account=1%3C%3Eid")));
        Assert.Equal(2, net.Send(Post("mode=bad")));
        // 成功と失敗は Runtime が分ける（plan §1.1 の決定 3）ので、400 も本文のまま返す。
        Assert.Equal(new[] { "1 200 mode=first&error=%E3%81%82", "2 400 mode=first&error=%E3%81%82" }, net.TakeArrived().Select(Describe));
        Assert.Equal(new[] { $"POST {Url} {Form} mode=bad", $"POST {Url} {Form} mode=first&account=1%3C%3Eid" }, seen.Order(StringComparer.Ordinal));
        Assert.Empty(net.TakeArrived());
    }

    [Fact]
    public void waitなら送っている要求が全部着くまで待ち着いた順でなく送った順に返す()
    {
        var late = new TaskCompletionSource();
        var net = new HttpNet(wait: true, new FakeHandler(async request =>
        {
            string body = await request.Content!.ReadAsStringAsync();
            if (body == "mode=a") await late.Task;   // a は b の後に着く
            return Reply(HttpStatusCode.OK, body);
        }));
        net.Send(Post("mode=a"));
        net.Send(Post("mode=b"));
        _ = Task.Run(async () =>
        {
            await Task.Delay(100);
            late.SetResult();
        });
        Assert.Equal(new[] { "1 200 mode=a", "2 200 mode=b" }, net.TakeArrived().Select(Describe));
    }

    [Fact]
    public void waitでなければ着いていない応答を待たずに返さず着いた後に返す()
    {
        var release = new TaskCompletionSource();
        var net = new HttpNet(wait: false, new FakeHandler(async _ =>
        {
            await release.Task;
            return Reply(HttpStatusCode.OK, "mode=first");
        }));
        net.Send(Post("mode=first"));
        Assert.Empty(net.TakeArrived());
        release.SetResult();
        IReadOnlyList<FlashNetResponse> arrived = [];
        Assert.True(SpinWait.SpinUntil(() => (arrived = net.TakeArrived()).Count > 0, TimeSpan.FromSeconds(10)));
        Assert.Equal(new[] { "1 200 mode=first" }, arrived.Select(Describe));
    }

    [Fact]
    public async Task Cancelした要求は待たず後で着いた応答を捨てる()
    {
        var release = new TaskCompletionSource();
        var handled = new TaskCompletionSource();
        var net = new HttpNet(wait: true, new FakeHandler(async request =>
        {
            string body = await request.Content!.ReadAsStringAsync();
            if (body == "mode=a")
            {
                await release.Task;
                handled.SetResult();
            }
            return Reply(HttpStatusCode.OK, body);
        }));
        int cancelled = net.Send(Post("mode=a"));
        net.Send(Post("mode=b"));
        net.Cancel(cancelled);
        Assert.Equal(new[] { "2 200 mode=b" }, net.TakeArrived().Select(Describe));   // 着いていない a を待たない
        release.SetResult();
        await handled.Task;
        Assert.Empty(net.TakeArrived());
    }

    [Fact]
    public void つながらないと途中で切れたは本文をnullにする()
    {
        var net = new HttpNet(wait: true, new FakeHandler(async request =>
        {
            string body = await request.Content!.ReadAsStringAsync();
            if (body == "mode=refused") throw new HttpRequestException("接続を拒まれた");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new CutContent() };
        }));
        net.Send(Post("mode=refused"));
        net.Send(Post("mode=cut"));
        Assert.Equal(new[] { "1 0 null", "2 0 null" }, net.TakeArrived().Select(Describe));
    }

    // 本文の頭を書いてから切れる（HttpClient が本文を読む間の IOException）。
    private sealed class CutContent : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync("mode="u8.ToArray());
            throw new IOException("途中で切れた");
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
