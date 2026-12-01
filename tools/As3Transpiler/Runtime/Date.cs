namespace As3Transpiler.Runtime;

// 最上位の組込みの Date（ホストか未確定の規則が要るもの）。
// 原作が使う型とメンバーを宣言する（集計 §3）。ホストへの反映・ホストからの値が要るメンバーは [As3Stub]（呼ぶと
// AsNotImplementedException）。「値を持つだけ」のメンバーは実装してある: AS3 が書いた値をそのまま持ち、ホストが読む（原作が
// 読み返さないものは、Flash Player の読取りの値の正規化を確かめていない。各メンバーのコメント）。

// Date（dynamic）。今の時刻・タイムゾーンはホスト。原作は `new Date()`（引数なし）と setTime・getFullYear ほかを使う
// （GiftLog.as:64-69・LoginLog.as:52-56・PlaylogWindow.as:340・TitleSlot.as:43）。
[As3Package("")]
[As3Dynamic]
public sealed class Date : IAsStringHint
{
    [As3Stub("Date の構築: 今の時刻はホスト")]
    public Date() => throw new AsNotImplementedException("Date の構築");

    [As3Stub("Date.getDate: タイムゾーンはホスト")]
    public double getDate() => throw new AsNotImplementedException("Date.getDate");

    [As3Stub("Date.getFullYear: タイムゾーンはホスト")]
    public double getFullYear() => throw new AsNotImplementedException("Date.getFullYear");

    [As3Stub("Date.getHours: タイムゾーンはホスト")]
    public double getHours() => throw new AsNotImplementedException("Date.getHours");

    [As3Stub("Date.getMinutes: タイムゾーンはホスト")]
    public double getMinutes() => throw new AsNotImplementedException("Date.getMinutes");

    [As3Stub("Date.getMonth: タイムゾーンはホスト")]
    public double getMonth() => throw new AsNotImplementedException("Date.getMonth");

    [As3Stub("Date.setTime: Date の値の表現が未実装")]
    public double setTime(double millisecond) => throw new AsNotImplementedException("Date.setTime");
}
