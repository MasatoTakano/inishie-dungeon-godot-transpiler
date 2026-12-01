namespace As3Transpiler.Runtime;

// flash.net の通信（URLLoader・URLRequest・URLVariables）。
// 原作が使う型とメンバーを宣言する（集計 §3）。ホストへの反映・ホストからの値が要るメンバーは [As3Stub]（呼ぶと
// AsNotImplementedException）。「値を持つだけ」のメンバーは実装してある: AS3 が書いた値をそのまま持ち、ホストが読む（原作が
// 読み返さないものは、Flash Player の読取りの値の正規化を確かめていない。各メンバーのコメント）。

// flash.net.URLLoader。data は値を持つ（原作は AccessClass が読み、2 か所で書く）。load はデータの口（FlashEnvironment.Data）で読み、
// 要求したフレームの次のフレームの Idle の段で、open → data → complete を配る（Godot での起動の設計 §4.1・§4.2。Ruffle f442d833
// core/src/loader.rs:1210-1362 load_data_into_url_loader の順。progress・httpStatus の型は Runtime に無い）。
[As3Package("flash.net")]
public class URLLoader : EventDispatcher, IAsEnvironmentOwner
{
    public URLLoader(FlashEnvironment environment) => __as3_environment = environment;

    public FlashEnvironment __as3_environment { get; }

    public object? data { get; set; }

    [As3PartialStub("null の要求・url が null・data を持つ要求")]
    [As3PartialStub("データの口（FlashEnvironment.Data）が未設定か、口に無い URL")]
    [As3PartialStub("UTF-16 の BOM・UTF-8 でないバイト列（TEXT の文字列化）")]
    [As3PartialStub("progress・httpStatus のリスナー（Runtime に型が無い）")]
    public void load(URLRequest request)
    {
        if (request is null || request.url is null || request.data is not null)
            throw new AsNotImplementedException("URLLoader.load の要求の形（null・url が null・data あり）");
        var source = __as3_environment.Data ?? throw new AsNotImplementedException("データの口（FlashEnvironment.Data）が未設定");
        byte[] bytes = source.Read(request.url) ?? throw new AsNotImplementedException($"データの口に無い URL: {request.url}");
        string text = DecodeText(bytes);
        __as3_environment.QueueCompletion(() =>
        {
            dispatchEvent(new Event(Event.OPEN));
            data = text;
            if (HasListener("progress") || HasListener("httpStatus"))
                throw new AsNotImplementedException("URLLoader の progress・httpStatus のリスナー（Runtime に型が無い）");
            dispatchEvent(new Event(Event.COMPLETE));
        });
    }

    [As3Stub("URLLoader.close: 通信はホスト")]
    public void close() => throw new AsNotImplementedException("URLLoader.close");

    // TEXT の文字列化（Ruffle core/src/avm2/globals/flash/utils/byte_array.rs:207-232 strip_bom）: UTF-8 の BOM を除いて UTF-8 で読む。
    private static string DecodeText(byte[] bytes)
    {
        ReadOnlySpan<byte> span = bytes;
        if (span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) span = span[3..];
        else if (span.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || span.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            throw new AsNotImplementedException("URLLoader の UTF-16 の BOM");
        try
        {
            return new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true).GetString(span);
        }
        catch (System.Text.DecoderFallbackException)
        {
            throw new AsNotImplementedException("URLLoader の UTF-8 でないバイト列");
        }
    }
}

// flash.net.URLRequest。値を持つだけ（ホストが読む）。原作は url を渡して構築し、data と method を書く。
// method の既定値は "GET"（ActionScript 3.0 Reference の URLRequest.method）。method の読取りの正規化は確かめていない。
[As3Package("flash.net")]
public sealed class URLRequest
{
    public URLRequest(string? url = null) => this.url = url;

    public string? url { get; set; }
    public object? data { get; set; }
    public string method { get; set; } = "GET";
}

[As3Package("flash.net")]
public static class URLRequestMethod
{
    public const string POST = "POST";
}

// flash.net.URLVariables（dynamic）。名前と値は実体ごとの追加の名前の表にある（設計 §4.4）。原作は引数なしで構築して名前を書く
// （集計 §3 の追加の名前 41 種）。文字列からの構築（decode）は原作にないので未実装。
[As3Package("flash.net")]
[As3Dynamic]
public class URLVariables
{
    [As3PartialStub("空でない文字列からの構築（decode）")]
    public URLVariables(string? source = null)
    {
        if (!string.IsNullOrEmpty(source)) throw new AsNotImplementedException("URLVariables の文字列からの構築（decode）");
    }
}
