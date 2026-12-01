namespace As3Transpiler.Runtime;

public static class AsNumber
{
    // AS3 の API でない補助（生成物と Runtime が C# として呼ぶ）。動的な受け手の数値から AS3 の名前として見せない（plan §3 の契約 10）。
    [As3Hidden]
    public static int ToInt32(double value) => unchecked((int)ToUInt32(value));

    [As3Hidden]
    public static uint ToUInt32(double value)
    {
        if (!double.IsFinite(value) || value == 0) return 0;
        double modulo = Math.Truncate(value) % 4294967296d;
        if (modulo < 0) modulo += 4294967296d;
        return (uint)modulo;
    }

    [As3Hidden]
    public static uint UnsignedRightShift(double value, double count) => ToUInt32(value) >> (int)(ToUInt32(count) & 31);

    // ---- 数値のメンバー（plan §3 の契約 4: 静的な `名前(受け手, 引数…)`）。原作が使うのは引数なしの toString だけ
    // （BankDialog.as:102 `param1.toString()`。param1 は int）。ECMA-262 第3版 15.7.4.2: 基数 10 は ToString と同じ。
    // 基数つきは原作にないので置いていない。
    public static string toString(double value) => AsOps.ToString(value);
}
