namespace As3Transpiler.Runtime;

// avmplus の Math.random の手順（GitHub adobe/avmplus の master。2026-12-01 Godot での起動の plan Task 1 で raw を読んだ）。
//   core/MathClass.cpp:112-115 random → core/MathUtils.cpp:1729-1732 `GenerateRandomNumber(seed) / (kRandomPureMax + 1.0)`
//   core/MathUtils.cpp:1700-1713 GenerateRandomNumber: `aNum = RandomFastNext(seed); aNum = RandomPureHasher(aNum * 71L); return aNum & kRandomPureMax`
//   core/MathUtils.cpp:1630-1635 RandomFastNext: 下の位が 1 なら `(uValue >> 1) ^ uXorMask`、0 なら `uValue >> 1`（uValue は uint32_t）
//   core/MathUtils.cpp:1596-1607 RandomFastInit: n = 31 で uXorMask = Random_Xor_Masks[29] = 0x48000000（:1550-1566）
//   core/MathUtils.cpp:1672-1697 RandomPureHasher（int32_t の計算。c3 = 15731・c2 = 789221・c1 = 1376312589、kRandomPureMax = 0x7FFFFFFF）
// C の `long` の幅（Windows は 32 ビット、ほかの 64 ビットの環境は 64 ビット）で途中の計算の幅が変わるが、`aNum * 71L` の int32_t の引数への
// 変換は下位 32 ビット、`& kRandomPureMax` は下位 31 ビットで、加算と乗算の下位のビットは上位のビットに依らないので、結果は同じ。
// int32 の左シフトの溢れと負の数の右シフト（算術シフト）は、MSVC・GCC と C# の unchecked の int が同じ。
// 種が 0 のとき、avmplus は GenerateRandomNumber の中で性能カウンターから初期化し直す（:1703-1705）。決定的にできないので未実装にする。
internal sealed class AvmRandom
{
    private const uint XorMask = 0x48000000;
    private uint _value;

    public AvmRandom(uint seed) =>
        _value = seed != 0 ? seed : throw new AsNotImplementedException("乱数の種 0（avmplus は性能カウンターで初期化し直す）");

    public double Next()
    {
        _value = (_value & 1) != 0 ? (_value >> 1) ^ XorMask : _value >> 1;
        int hashed = PureHasher(unchecked((int)(_value * 71u)));
        return (hashed & 0x7FFFFFFF) / 2147483648.0;
    }

    internal static int PureHasher(int seed)
    {
        unchecked
        {
            seed = ((seed << 13) ^ seed) - (seed >> 21);
            int result = (seed * (seed * seed * 15731 + 789221) + 1376312589) & 0x7FFFFFFF;
            result += seed;
            result = ((result << 13) ^ result) - (result >> 21);
            return result;
        }
    }
}
