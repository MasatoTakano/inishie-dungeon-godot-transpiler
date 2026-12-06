using System.Buffers;
using System.Text;

namespace As3Transpiler.Runtime;

// flash.net の通信（URLLoader・URLLoaderDataFormat・URLRequest・URLVariables）。
// 原作が使う型とメンバーを宣言する（集計 §3）。ホストへの反映・ホストからの値が要るメンバーは [As3Stub]（呼ぶと
// AsNotImplementedException）。「値を持つだけ」のメンバーは実装してある: AS3 が書いた値をそのまま持ち、ホストが読む（原作が
// 読み返さないものは、Flash Player の読取りの値の正規化を確かめていない。各メンバーのコメント）。
// 通信（URLVariables の POST・VARIABLES・close）の規則は plan「オンラインサーバ Phase 0」§1.1 の決定 1〜4（根拠は Ruffle f442d833 と
// ActionScript 3.0 Reference。行は plan の各項）。

// flash.net.URLLoader。data は値を持つ（原作は AccessClass が読み、2 か所で書く）。load の経路は 2 つ:
//  - データの無い要求: データの口（FlashEnvironment.Data）で読み、要求したフレームの次のフレームの Idle の段で open → data → complete を配る
//    （Godot での起動の設計 §4.1・§4.2）。
//  - URLVariables の POST: 本文を通信の口（FlashEnvironment.Net）へ渡し、ホストが FlashEnvironment.__as3_CompleteNet で応答を返したとき
//    （Idle の段）に配る。
// 配る順は Ruffle core/src/loader.rs:1210-1362 load_data_into_url_loader（progress・httpStatus の型は Runtime に無い）。
[As3Package("flash.net")]
public class URLLoader : EventDispatcher, IAsEnvironmentOwner
{
    // 読込みの段（load と close が見る）。Reading はデータの口、Sending は通信の口で、配ると Done。
    private enum Stream { None, Reading, Sending, Done }

    private Stream _stream;
    private int _request;   // Sending の間の通信の口の番号

    public URLLoader(FlashEnvironment environment) => __as3_environment = environment;

    public FlashEnvironment __as3_environment { get; }

    public object? data { get; set; }

    // 既定は "text"（ActionScript 3.0 Reference の URLLoader.dataFormat。Ruffle core/src/avm2/globals/flash/net/URLLoader.as:12）。
    // 配るときに読む（loader.rs:1247-1250）。
    public string dataFormat { get; set; } = URLLoaderDataFormat.TEXT;

    [As3PartialStub("null の要求・url が null・読込みの間の load")]
    [As3PartialStub("データの口（FlashEnvironment.Data）が未設定か、口に無い URL・データの口の読込みの TEXT でない dataFormat")]
    [As3PartialStub("URLVariables の POST のほかの data（GET の欄・文字列ほか）・空の本文・通信の口（FlashEnvironment.Net）が未設定")]
    [As3PartialStub("UTF-16 の BOM・UTF-8 でないバイト列（TEXT・VARIABLES の文字列化）")]
    [As3PartialStub("通信の口の応答の TEXT・VARIABLES のほかの dataFormat（BINARY ほか）・VARIABLES の空の本文と decode の失敗")]
    [As3PartialStub("progress・httpStatus のリスナー（Runtime に型が無い）")]
    public void load(URLRequest request)
    {
        if (request is null || request.url is null) throw new AsNotImplementedException("URLLoader.load の要求の形（null・url が null）");
        if (_stream is Stream.Reading or Stream.Sending) throw new AsNotImplementedException("読込みの間の URLLoader.load");
        if (request.data is null) Read(request.url);
        else Send(request.url, request);
    }

    private void Read(string url)
    {
        var source = __as3_environment.Data ?? throw new AsNotImplementedException("データの口（FlashEnvironment.Data）が未設定");
        byte[] bytes = source.Read(url) ?? throw new AsNotImplementedException($"データの口に無い URL: {url}");
        string text = DecodeText(bytes);
        _stream = Stream.Reading;
        __as3_environment.QueueCompletion(() =>
        {
            _stream = Stream.Done;
            dispatchEvent(new Event(Event.OPEN));
            if (dataFormat != URLLoaderDataFormat.TEXT) throw new AsNotImplementedException($"データの口の読込みの dataFormat {dataFormat}");
            data = text;
            RefuseProgressListeners();
            dispatchEvent(new Event(Event.COMPLETE));
        });
    }

    // POST の本文は URLVariables の encode の UTF-8（決定 1。Ruffle core/src/avm2/globals/flash/display/loader.rs:200-221）。method は大文字・
    // 小文字を見ない（core/src/backend/navigator.rs:77-88）。Content-Type は URLRequest.contentType の既定（原作は書かない）。空の本文は
    // Flash Player が GET にする（display/loader.rs:224-228）ので未実装。
    private void Send(string url, URLRequest request)
    {
        if (request.data is not URLVariables variables || !string.Equals(request.method, URLRequestMethod.POST, StringComparison.OrdinalIgnoreCase))
            throw new AsNotImplementedException("URLLoader.load の data の形（URLVariables の POST のほか）");
        byte[] body = Encoding.UTF8.GetBytes(variables.toString());
        if (body.Length == 0) throw new AsNotImplementedException("URLLoader.load の空の本文（Flash Player は GET にする）");
        _request = __as3_environment.SendNet(this, new FlashNetRequest(url, URLRequestMethod.POST, "application/x-www-form-urlencoded", body));
        _stream = Stream.Sending;
    }

    // 通信の口の応答を配る（決定 3。loader.rs:1286-1356）。成功は状態 200〜299 で本文のあるもの（desktop の Ruffle の reqwest の is_success:
    // frontend-utils/src/backends/navigator.rs:261-270）で、open → data → complete。失敗は open を配らず、data を TEXT なら "" にし
    // （VARIABLES は変えない: 空の本文の set_data。loader.rs:1332・:1258-1259）、ioError を配る。
    internal void Receive(FlashNetResponse response)
    {
        _stream = Stream.Done;
        bool variables = dataFormat switch
        {
            URLLoaderDataFormat.TEXT => false,
            URLLoaderDataFormat.VARIABLES => true,
            _ => throw new AsNotImplementedException($"通信の口の応答の dataFormat {dataFormat}（TEXT・VARIABLES のほか）"),
        };
        if (response.Body is not { } body || response.Status is < 200 or > 299)
        {
            if (!variables) data = "";
            if (HasListener("httpStatus")) throw new AsNotImplementedException("URLLoader の httpStatus のリスナー（Runtime に型が無い）");
            dispatchEvent(new IOErrorEvent(IOErrorEvent.IO_ERROR));
            return;
        }
        dispatchEvent(new Event(Event.OPEN));
        data = variables ? DecodeVariables(body) : DecodeText(body);
        RefuseProgressListeners();
        dispatchEvent(new Event(Event.COMPLETE));
    }

    // 読込みをやめる（決定 4）。送っている間は通信の口の要求をやめ、以後この URLLoader へ配らない。読込みを始めていなければ IOError #2029
    // （ActionScript 3.0 Reference の URLLoader.close・URLStream.close・実行時エラーの一覧。Ruffle の close は何もしない: URLLoader.as:28-30）。
    // 配った後は何もしない（Flash Player が Error にするかは決まらない。原作のオンラインの経路は配った後に close を呼ぶ: Main.as:1662・:1674）。
    [As3PartialStub("データの口で読んでいる間（完了を配る前）の close")]
    public void close()
    {
        switch (_stream)
        {
            case Stream.None:
                throw new IOError("Error #2029: This URLStream object does not have a stream opened.", 2029);
            case Stream.Reading:
                throw new AsNotImplementedException("データの口で読んでいる間の URLLoader.close");
            case Stream.Sending:
                _stream = Stream.Done;
                __as3_environment.CancelNet(_request);
                break;
        }
    }

    private void RefuseProgressListeners()
    {
        if (HasListener("progress") || HasListener("httpStatus"))
            throw new AsNotImplementedException("URLLoader の progress・httpStatus のリスナー（Runtime に型が無い）");
    }

    // VARIABLES の data（決定 2。loader.rs:1257-1268: TEXT と同じく文字列にして URLVariables を構築する）。空の本文（Ruffle は data を変えない）と
    // decode の Error #2101（Ruffle は捨てて data を変えずに complete を配る）は、Flash Player の結果を確かめていないので未実装。
    private static URLVariables DecodeVariables(byte[] body)
    {
        if (body.Length == 0) throw new AsNotImplementedException("VARIABLES の空の本文");
        try
        {
            return new URLVariables(DecodeText(body));
        }
        catch (AsError error)
        {
            throw new AsNotImplementedException($"VARIABLES の decode の失敗（{error.message}）");
        }
    }

    // TEXT の文字列化（Ruffle f442d833 core/src/avm2/globals/flash/utils/byte_array.rs:207-232 strip_bom）: UTF-8 の BOM を除いて UTF-8 で読む。
    private static string DecodeText(byte[] bytes)
    {
        ReadOnlySpan<byte> span = bytes;
        if (span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) span = span[3..];
        else if (span.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || span.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            throw new AsNotImplementedException("URLLoader の UTF-16 の BOM");
        try
        {
            return StrictUtf8.GetString(span);
        }
        catch (DecoderFallbackException)
        {
            throw new AsNotImplementedException("URLLoader の UTF-8 でないバイト列");
        }
    }

    internal static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);
}

// flash.net.URLLoaderDataFormat（ActionScript 3.0 Reference。Ruffle URLLoaderDataFormat.as:2-6）。BINARY は原作が使わないので置かない
// （dataFormat がほかの値なら配るときに未実装）。
[As3Package("flash.net")]
public static class URLLoaderDataFormat
{
    public const string TEXT = "text";
    public const string VARIABLES = "variables";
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
// （集計 §3 の追加の名前 41 種）。toString は encode（URLLoader の POST の本文。決定 1）、文字列からの構築は decode（URLLoader の VARIABLES。
// 決定 2）。規則は Ruffle core/src/avm2/globals/flash/net/URLVariables.as と core/src/avm2/globals/flash/utils.rs の escapeMultiByte・
// unescapeMultiByte。
[As3Package("flash.net")]
[As3Dynamic]
public class URLVariables
{
    // 空の文字列と null は decode しない（URLVariables.as:75-79 の `if (str)`）。
    [As3PartialStub("生の +・形の誤りの %・UTF-8 でない %XX の列・NUL・対にならないサロゲートを含む文字列")]
    public URLVariables(string? source = null)
    {
        if (!string.IsNullOrEmpty(source)) Decode(source);
    }

    // 欄を for-in の順（足した順）に `escapeMultiByte(名前)=escapeMultiByte(String(値))` で並べて & でつなぐ（URLVariables.as:100-123）。
    // 値の null・undefined は String への変換で null になり escapeMultiByte(null) の印。Array（Ruffle は名前を繰り返す: :106-114）は
    // Flash Player を確かめていないので未実装。
    [As3PartialStub("Array・null・undefined の値と整数の形の名前")]
    public string toString()
    {
        var bag = AsMembers.Bag(this);
        var text = new StringBuilder();
        foreach (string name in AsOps.ForInKeys(this).Cast<string>())
        {
            object? value = bag[name];
            if (value is AsArray) throw new AsNotImplementedException("URLVariables の Array の値の encode");
            if (text.Length > 0) text.Append('&');
            text.Append(AsGlobal.escapeMultiByte(name)).Append('=').Append(AsGlobal.escapeMultiByte(AsOps.CoerceString(value)!));
        }
        return text.ToString();
    }

    // `&` で組に分け、組の最初の `=` で名前と値に分けて戻す。`=` の無い組は Error #2101。同じ名前は Array にまとめる（URLVariables.as:81-98）。
    // 生の + は、Ruffle が組ごとに最初の + だけを空白にし（:87 の String.replace）、Flash Player の扱いが決まらないので未実装。
    private void Decode(string source)
    {
        if (source.Contains('+')) throw new AsNotImplementedException("URLVariables の decode の生の +");
        var bag = AsMembers.Bag(this);
        foreach (string pair in source.Split('&'))
        {
            int split = pair.IndexOf('=');
            if (split < 0)
                throw new AsError("Error #2101: The String passed to URLVariables.decode() must be a URL-encoded query string containing name/value pairs.", 2101);
            string name = Unescape(pair[..split]);
            string value = Unescape(pair[(split + 1)..]);
            if (!bag.TryGetValue(name, out object? previous)) bag[name] = value;
            else if (previous is AsArray values) values.push(value);
            else bag[name] = AsArray.Of(previous, value);
        }
    }

    // unescapeMultiByte（utils.rs:119-163）の形の正しい入力: %XX（大文字・小文字）の続きを 1 つの UTF-8 の列として読み、ほかの字はそのまま。
    // 形の誤りの %（Ruffle は字を捨てる）・UTF-8 でない列（Ruffle は Latin-1 の字にする）・NUL（Ruffle は生の NUL で止まる）・対にならない
    // サロゲート（Ruffle は U+FFFD）は未実装。
    private static string Unescape(string text)
    {
        var result = new StringBuilder();
        var bytes = new List<byte>();
        for (int i = 0; i < text.Length;)
        {
            if (text[i] != '%')
            {
                if (Rune.DecodeFromUtf16(text.AsSpan(i), out _, out int used) != OperationStatus.Done)
                    throw new AsNotImplementedException("URLVariables の decode の対にならないサロゲート");
                result.Append(text, i, used);
                i += used;
                continue;
            }
            bytes.Clear();
            while (i < text.Length && text[i] == '%')
            {
                if (i + 2 >= text.Length || !char.IsAsciiHexDigit(text[i + 1]) || !char.IsAsciiHexDigit(text[i + 2]))
                    throw new AsNotImplementedException("URLVariables の decode の形の誤りの %");
                bytes.Add(Convert.ToByte(text.Substring(i + 1, 2), 16));
                i += 3;
            }
            try
            {
                result.Append(URLLoader.StrictUtf8.GetString(bytes.ToArray()));
            }
            catch (DecoderFallbackException)
            {
                throw new AsNotImplementedException("URLVariables の decode の UTF-8 でない %XX の列");
            }
        }
        string decoded = result.ToString();
        if (decoded.Contains('\0')) throw new AsNotImplementedException("URLVariables の decode の NUL");
        return decoded;
    }
}
