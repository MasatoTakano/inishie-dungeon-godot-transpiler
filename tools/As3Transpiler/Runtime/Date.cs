namespace As3Transpiler.Runtime;

// 最上位の組込みの Date。原作は `new Date()`（引数なし）の後に setTime を呼び、getFullYear・getMonth・getDate・getHours・getMinutes を読む
// （GiftLog.as:64-71・LoginLog.as:52-57）か、構築だけをする（PlaylogWindow.as:340。値を読まない）。墓の文の意図差分（AccessClass.as:1000。
// plan 2026-12-05-grave-text §1.2）は、`new Date()` の今の時刻の getMonth・getDate・getHours・getMinutes を読む。
// 時刻の値はミリ秒（1970-01-01 UTC から。無効は NaN）。今の時刻はホストの口（FlashEnvironment.Clock）から取る（Host は起動の時刻 + getTimer:
// 遊びの記録の再生で同じ値になる）。
// 原作が通る経路で読むのは無効の時刻だけ: 贈り物の文字列は 4 つの欄（AccessClass.as:1706-1740 setCode の "13/milk//モーモーミルク" ほか）なので、
// GiftLog.as:65 の `_loc7_[4] * 1000` は NaN で、setTime(NaN) の後の読みは NaN（Ruffle f442d833 core/src/avm2/globals/date.rs:280-297
// set_time: 有限でなければ値を無くし NaN を返す。:377-395 ほかの読みは値が無ければ NaN）。ログインのりれき（LoginLog）は、疑似サーバの応答が
// 空の一覧（plan の Task 5）なので作られない。
// 有効な時刻の読みは地方時（ActionScript 3.0 Reference の Date: getMonth は 0〜11、getDate は 1〜31、getHours は 0〜23、getMinutes は 0〜59、
// getFullYear は 4 桁の年。Ruffle の読みは locale.get_timezone の時間帯へ直した時刻の欄）。時間帯はホストの口（FlashEnvironment.TimeZone）。
// 有効な時刻の setTime と、.NET の暦の外（年 1〜9999 の外）の時刻の読みは部分の印。
[As3Package("")]
[As3Dynamic]
public sealed class Date : IAsStringHint
{
    private readonly FlashEnvironment _environment;
    private double _time;

    // Ruffle date.rs:201-249 init（引数なし: 今の時刻）。
    public Date(FlashEnvironment environment)
    {
        _environment = environment;
        _time = (environment.Clock ?? throw new AsNotImplementedException("今の時刻の口（FlashEnvironment.Clock）が未設定"))();
    }

    [As3PartialStub("年 1〜9999 の外の時刻の Date の地方時の読み")]
    public double getDate() => Local("getDate", local => local.Day);

    [As3PartialStub("年 1〜9999 の外の時刻の Date の地方時の読み")]
    public double getFullYear() => Local("getFullYear", local => local.Year);

    [As3PartialStub("年 1〜9999 の外の時刻の Date の地方時の読み")]
    public double getHours() => Local("getHours", local => local.Hour);

    [As3PartialStub("年 1〜9999 の外の時刻の Date の地方時の読み")]
    public double getMinutes() => Local("getMinutes", local => local.Minute);

    [As3PartialStub("年 1〜9999 の外の時刻の Date の地方時の読み")]
    public double getMonth() => Local("getMonth", local => local.Month - 1);

    [As3PartialStub("有限の値の setTime")]
    public double setTime(double millisecond)
    {
        if (double.IsFinite(millisecond)) throw new AsNotImplementedException($"有限の値の Date.setTime: {millisecond}");
        return _time = double.NaN;
    }

    // ホスト用: 時刻の値（ミリ秒。無効は NaN）。
    public double __as3_time => _time;

    // 地方時の欄。無効の時刻は NaN。時刻の値を時間帯の口の時差で地方時へ直す。
    private double Local(string member, Func<DateTimeOffset, int> field)
    {
        if (double.IsNaN(_time)) return double.NaN;
        var zone = _environment.TimeZone ?? throw new AsNotImplementedException("時間帯の口（FlashEnvironment.TimeZone）が未設定");
        double millisecond = Math.Floor(_time);
        if (millisecond < DateTimeOffset.MinValue.ToUnixTimeMilliseconds() || millisecond > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
            throw new AsNotImplementedException($"年 1〜9999 の外の時刻の Date.{member}: {_time}");
        return field(TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds((long)millisecond), zone));
    }
}
