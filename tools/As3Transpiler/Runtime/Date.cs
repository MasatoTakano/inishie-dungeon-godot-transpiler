namespace As3Transpiler.Runtime;

// 最上位の組込みの Date。原作は `new Date()`（引数なし）の後に setTime を呼び、getFullYear・getMonth・getDate・getHours・getMinutes を読む
// （GiftLog.as:64-71・LoginLog.as:52-57）か、構築だけをする（PlaylogWindow.as:340。値を読まない）。
// 時刻の値はミリ秒（1970-01-01 UTC から。無効は NaN）。今の時刻はホストの口（FlashEnvironment.Clock）から取る（Host は起動の時刻 + getTimer:
// 遊びの記録の再生で同じ値になる）。
// 原作が通る経路で読むのは無効の時刻だけ: 贈り物の文字列は 4 つの欄（AccessClass.as:1706-1740 setCode の "13/milk//モーモーミルク" ほか）なので、
// GiftLog.as:65 の `_loc7_[4] * 1000` は NaN で、setTime(NaN) の後の読みは NaN（Ruffle f442d833 core/src/avm2/globals/date.rs:280-297
// set_time: 有限でなければ値を無くし NaN を返す。:377-395 ほかの読みは値が無ければ NaN）。ログインのりれき（LoginLog）は、疑似サーバの応答が
// 空の一覧（plan の Task 5）なので作られない。有効な時刻の setTime と地方時の読み（時差はホストが決める: Ruffle は locale.get_timezone）は
// 部分の印。
[As3Package("")]
[As3Dynamic]
public sealed class Date : IAsStringHint
{
    private double _time;

    // Ruffle date.rs:201-249 init（引数なし: 今の時刻）。
    public Date(FlashEnvironment environment) =>
        _time = (environment.Clock ?? throw new AsNotImplementedException("今の時刻の口（FlashEnvironment.Clock）が未設定"))();

    [As3PartialStub("有効な時刻の Date の地方時の読み（時差）")]
    public double getDate() => Local("getDate");

    [As3PartialStub("有効な時刻の Date の地方時の読み（時差）")]
    public double getFullYear() => Local("getFullYear");

    [As3PartialStub("有効な時刻の Date の地方時の読み（時差）")]
    public double getHours() => Local("getHours");

    [As3PartialStub("有効な時刻の Date の地方時の読み（時差）")]
    public double getMinutes() => Local("getMinutes");

    [As3PartialStub("有効な時刻の Date の地方時の読み（時差）")]
    public double getMonth() => Local("getMonth");

    [As3PartialStub("有限の値の setTime")]
    public double setTime(double millisecond)
    {
        if (double.IsFinite(millisecond)) throw new AsNotImplementedException($"有限の値の Date.setTime: {millisecond}");
        return _time = double.NaN;
    }

    // ホスト用: 時刻の値（ミリ秒。無効は NaN）。
    public double __as3_time => _time;

    private double Local(string member) =>
        double.IsNaN(_time) ? double.NaN : throw new AsNotImplementedException($"有効な時刻の Date.{member}（地方時。時差はホスト）");
}
