using System.Net.Http.Headers;
using As3Transpiler.Runtime;

namespace As3Transpiler.Host;

// Host の通信の口（plan「オンラインサーバ Phase 0」§1.2）。Runtime の通信の口に、着いた応答を取り出す口を足した物。FlashHost が Idle の段で
// TakeArrived の応答を FlashEnvironment.__as3_CompleteNet へ渡す。Send・Cancel・TakeArrived は、フレームを回すスレッドから呼ぶ。
public interface IHostNet : IFlashNet
{
    // 着いた応答を、送った順に返す（Cancel した要求の応答は返さない）。
    IReadOnlyList<FlashNetResponse> TakeArrived();
}

// 通信の口を HttpClient で持つ（設計 §5.3。Godot に依らない）。送りは別のスレッド（スレッドプール）で、着いた応答は要求ごとの Task の結果に
// たまる（Task がスレッドの間の受け渡し。送っている要求の表はフレームを回すスレッドだけが触る）。要求の番号は 1 から送った順。
// wait なら、TakeArrived は送っている要求が全部着くまで待つ（Host/Run: 応答はいつも送った次のフレームで配る。plan の P3）。
// HTTP の状態と本文はそのまま返し、成功と失敗は分けない（Runtime の仕事: plan §1.1 の決定 3）。つながらない・途中で切れたは本文を null にする
// （状態は 0）。リダイレクトは HttpClient が追う。時間切れは置かない（クライアントの 30 秒の仕組み: AccessClass.as:1777-1800）。
// handler はテストが偽の HTTP を渡す（無ければ既定の HttpClientHandler）。
public sealed class HttpNet : IHostNet
{
    private readonly bool _wait;
    private readonly HttpClient _client;
    private readonly SortedDictionary<int, Task<FlashNetResponse>> _sending = new();
    private int _lastId;

    public HttpNet(bool wait, HttpMessageHandler? handler = null)
    {
        _wait = wait;
        _client = new HttpClient(handler ?? new HttpClientHandler()) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public int Send(FlashNetRequest request)
    {
        int id = ++_lastId;
        _sending.Add(id, Task.Run(() => PostAsync(id, request)));
        return id;
    }

    // 送っている要求の表から外す（HTTP は止めず、後で着いた応答を捨てる）。
    public void Cancel(int id) => _sending.Remove(id);

    public IReadOnlyList<FlashNetResponse> TakeArrived()
    {
        var arrived = _sending.Values.Where(sending => _wait || sending.IsCompleted).Select(sending => sending.GetAwaiter().GetResult()).ToList();
        foreach (var response in arrived) _sending.Remove(response.Id);
        return arrived;
    }

    private async Task<FlashNetResponse> PostAsync(int id, FlashNetRequest request)
    {
        var content = new ByteArrayContent(request.Body);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(request.ContentType);
        using var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url) { Content = content };
        try
        {
            // 本文を読み終えてから返る（途中で切れた IOException も HttpRequestException になる）。
            using var response = await _client.SendAsync(message);
            return new FlashNetResponse(id, (int)response.StatusCode, await response.Content.ReadAsByteArrayAsync());
        }
        catch (HttpRequestException)
        {
            return new FlashNetResponse(id, 0, null);
        }
    }
}
