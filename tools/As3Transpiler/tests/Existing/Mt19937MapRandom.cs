using InishieDungeon.Core;

namespace InishieDungeon.Map;

// 原作 MTrandom.as（標準MT19937）の忠実なC#移植。
// 定数・生成・tempering は MTrandom.as と完全対応。
// P4-b-4-b-2 Task 5: IRandomSource を実装し Math.random() 置換経路へ対応。
public sealed class Mt19937MapRandom : IMapRandom, IRandomSource
{
    private const int N = 624;
    private const int M = 397;
    private const uint MatrixA = 2567483615u;
    private const uint UpperMask = 2147483648u;
    private const uint LowerMask = 2147483647u;

    private readonly uint[] _mt = new uint[N];
    private int _mti = N + 1;

    // 7-2b-3c-1: RNG 種の保存・復元用（SaveData.Seed へ格納・7-2b-3c-2 で復元時再生成）。
    public int Seed { get; }

    // 原作 MTrandom.as:22 `public var index:uint = 0`（ctor :30 で 0）の逐語。getInt32 の冒頭
    // （:69 `++this.index`。作り直しの判定より前）で 1 増える＝引いた回数。値の列には関わらない。
    // 読み手は A/B 比較の R 欄（登録簿 #478）と乱数源の照合（設計 2026-10-12 §3.2 C2）。
    public uint Index { get; private set; }

    public Mt19937MapRandom(int seed)
    {
        Seed = seed;
        Initialize((uint)seed);
    }

    // 同じ種・同じ位置（MT の状態と Index）から続きを引く別の生成器。サーバー側の dropRandNL（AccessClass.as:938-948）を
    // クライアントの dropRand から分けるために使う。dropRandNL が dropRand と同じ位置にあるというのは D-5 の仮定で
    // （save 系は dropRandIndex を 0 に戻し〔:445・:713〕、milkyway は :944-948 でその回数だけ進める。クライアントの位置と
    // 一致するかは #459 の起点が未確定の範囲）、この複製はその仮定に立つ。複製を引いても元の生成器は進まない。
    public Mt19937MapRandom Clone()
    {
        var copy = new Mt19937MapRandom(Seed);
        System.Array.Copy(_mt, copy._mt, N);
        copy._mti = _mti;
        copy.Index = Index;
        return copy;
    }

    private void Initialize(uint seed)
    {
        _mt[0] = seed;
        for (_mti = 1; _mti < N; _mti++)
            _mt[_mti] = (1812433253u * (_mt[_mti - 1] ^ (_mt[_mti - 1] >> 30)) + (uint)_mti);
    }

    // 原作 getInt32() に相当。標準MT19937の生成＋tempering。
    public uint GetInt32()
    {
        uint[] mag = { 0u, MatrixA };
        Index++;   // 原作 MTrandom.as:69

        if (_mti >= N)
        {
            int kk;
            for (kk = 0; kk < N - M; kk++)
            {
                uint y = (_mt[kk] & UpperMask) | (_mt[kk + 1] & LowerMask);
                _mt[kk] = _mt[kk + M] ^ (y >> 1) ^ mag[y & 1u];
            }
            for (; kk < N - 1; kk++)
            {
                uint y = (_mt[kk] & UpperMask) | (_mt[kk + 1] & LowerMask);
                _mt[kk] = _mt[kk + (M - N)] ^ (y >> 1) ^ mag[y & 1u];
            }
            uint y0 = (_mt[N - 1] & UpperMask) | (_mt[0] & LowerMask);
            _mt[N - 1] = _mt[M - 1] ^ (y0 >> 1) ^ mag[y0 & 1u];
            _mti = 0;
        }

        uint y1 = _mt[_mti++];
        y1 ^= y1 >> 11;
        y1 ^= (y1 << 7) & 2636928640u;
        y1 ^= (y1 << 15) & 4022730752u;
        y1 ^= y1 >> 18;
        return y1;
    }

    // 原作 nextInt(bound) に相当。getInt32()*(1/2^32)*bound。
    public int NextInt(int exclusiveUpperBound)
    {
        double r = GetInt32() * (1.0 / 4294967296.0);
        if (r < 0) r += 1.0;
        return (int)(r * exclusiveUpperBound);
    }

    // P4-b-4-b-2 Task 5: 原作 Math.random() 相当の [0,1) double。DrainPiece が使用。
    public double NextDouble()
    {
        double r = GetInt32() * (1.0 / 4294967296.0);
        if (r < 0) r += 1.0;
        return r;
    }

    // 原作 Math.random の代わりの源（IMapContext.MathRand）の種。原作の Math.random に種は無く（Flash の全体の 1 本）、
    // C# はスナップショット・ログの形を変えずに決定的にするため SEED から作る（設計 R1・rng-source plan Task 2）。
    // SEED そのものだと MTrand と同じ列になる（今までの _effectRand の問題）ので、0 でない定数（"math" の ASCII）と XOR する。
    // XOR なので SEED と必ず違い、TIME=0 で SEED と同じ itemRand・dropRand・zomRand（下の ComputeItemSeed のコメント）とも別の列。
    public const int MathRandomSeedMask = 0x6D617468;

    public static int ComputeMathRandomSeed(int seed) => seed ^ MathRandomSeedMask;

    // 原作 PlayScreen.as:602-607 itemRand の seed 計算。
    // itemRand = new MTrandom(SEED + d(-2)*1e8 + d(-5)*1e7 + d(-3)*1e6 + d(-1)*1e5)
    // （d(-n) は party_data.TIME の末尾から n 桁目の数値）。
    // マップ用 MTrand(SEED) と分離し、TIME 依存でアイテム配置を変化させる。
    // 原作 AccessClass.as:434（新規ゲーム）・:690（保存5モード）のいずれも TIME を
    // "0000000000" へ固定し、原作に TIME のランダム生成経路は無い（登録簿 #412/#413）。
    // よって桁加算は発生せず itemRand の seed は SEED と一致する。
    // dropRand(:608-612) と zomRand(:754-758) は桁位置が本式と全て異なるため、本クラスではなく
    // Mt19937DropRandom が seed 合成を持つ（原作 PlayScreen.as:315-319 の 4 系統独立）。
    public static int ComputeItemSeed(int seed, int time)
    {
        string s = time.ToString();
        return seed
            + DigitFromEnd(s, 2) * 100000000
            + DigitFromEnd(s, 5) * 10000000
            + DigitFromEnd(s, 3) * 1000000
            + DigitFromEnd(s, 1) * 100000;
    }

    // 原作 PlayScreen.as:602-612 / :754-758 の String.substr(-n,1)。dropRand / zomRand の
    // seed 合成（Mt19937DropRandom）でも同じ読み方を共有する。
    internal static int DigitFromEnd(string s, int fromEnd)
    {
        // 原作 PlayScreen.as:602-612 の String.substr(-n,1) は負の開始位置を0へ丸めるため、
        // 末尾から fromEnd 桁目の位置が文字列先頭より前になる場合は先頭桁を参照する。
        if (string.IsNullOrEmpty(s) || fromEnd <= 0) return 0;
        int idx = Math.Max(0, s.Length - fromEnd);
        if (idx >= s.Length) return 0;
        char c = s[idx];
        return c >= '0' && c <= '9' ? c - '0' : 0;
    }
}
