using System;
using System.Collections.Generic;
using System.Linq;
using As3Transpiler.Host;
using As3Transpiler.Runtime;

namespace As3Transpiler.Tests;

// 突き合わせの正解（B30 plan Task 2 のテスト）: main の bf3fe7a の tools/As3Transpiler/Host/DisplayInterpolation.cs の総当たりの Match（:183-222）と、
// それが使う SourceOrigin（:171）・Distance（:173）・Mid（:175-176）・Differences（:178-181）を、InterpolationMatching.Match の入力の形（MatchStep? の
// 一覧と F0・F1）へ写しただけの物。写した元の F0・F1 は Origin(before[0])・Origin(after[0])（:188）で、ここでは引数。式・比べの順・組の決め方は写した元の
// まま。xunit に依らない（ほかの道具からもこのファイルを直接コンパイルして使う）。
public static class InterpolationMatchingOracle
{
    private const int Limit = DisplayInterpolation.Limit;

    private static (long X, long Y) SourceOrigin(MatchStep copy) => (copy.SourceRect.XMin, copy.SourceRect.YMin);

    private static long Distance((long X, long Y) a, (long X, long Y) b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    // ⌊(a + b) ÷ 2⌋（負でも下へ切り捨てる）。
    private static long Mid(long a, long b) => (a + b) >> 1;

    // 置き場所の画面の差 Ds と世界の差 Dw（w = s + F。plan §2 の 4）。
    private static (long Screen, long World) Differences(MatchStep before, MatchStep after, (long X, long Y) f0, (long X, long Y) f1) =>
        (Distance((after.DestX, after.DestY), (before.DestX, before.DestY)),
            Distance((after.DestX + f1.X, after.DestY + f1.Y), (before.DestX + f0.X, before.DestY + f0.Y)));

    // 突き合わせ（plan §2 の 4）: 元の画像・元の矩形の幅と高さ・全体を覆う写しかが同じ copyPixels どうしで、距離（全体を覆う写しは元の矩形の左上の差、
    // ほかは Ds と Dw の小さい方）が T 以下の組を、距離・元の矩形の左上が同じか・手順の番号の差・今と前の番号の小さい順に決める。返すのは、今の手順の
    // 番号ごとの中間の元の矩形の左上と置き場所（plan §2 の 5。組の無い手順は null で、今のまま）。
    public static MatchPlacement?[] Match(IReadOnlyList<MatchStep?> before, IReadOnlyList<MatchStep?> after, (long X, long Y) f0, (long X, long Y) f1)
    {
        static (BitmapData, int, int, bool) Key(MatchStep copy) => (copy.Source, copy.SourceRect.Width, copy.SourceRect.Height, copy.Covers);
        var groups = Enumerable.Range(0, before.Count).Where(i => before[i] is MatchStep).ToLookup(i => Key((MatchStep)before[i]!));
        var candidates = new List<(long Distance, int OriginDiffers, int Gap, int After, int Before)>();
        for (int j = 0; j < after.Count; j++)
        {
            if (after[j] is not MatchStep now) continue;
            foreach (int i in groups[Key(now)])
            {
                var then = (MatchStep)before[i]!;
                var (screen, world) = Differences(then, now, f0, f1);
                long distance = now.Covers ? Distance(SourceOrigin(now), SourceOrigin(then)) : Math.Min(screen, world);
                if (distance <= Limit) candidates.Add((distance, SourceOrigin(now) == SourceOrigin(then) ? 0 : 1, Math.Abs(i - j), j, i));
            }
        }
        candidates.Sort();
        var placements = new MatchPlacement?[after.Count];
        var paired = new bool[before.Count];
        foreach (var (_, _, _, j, i) in candidates)
        {
            if (placements[j] is not null || paired[i]) continue;
            paired[i] = true;
            var (then, now) = ((MatchStep)before[i]!, (MatchStep)after[j]!);
            var (screen, world) = Differences(then, now, f0, f1);
            // 全体を覆う写しは元の矩形の左上を、ほかは置き場所を中間にする。Ds > Dw なら世界の中間から画面の原点の中間を引く（世界に止まった物と背景が、
            // 奇数の差の切り捨てで 1px ずれないように）。
            placements[j] = now.Covers
                ? new MatchPlacement((int)Mid(SourceOrigin(then).X, SourceOrigin(now).X), (int)Mid(SourceOrigin(then).Y, SourceOrigin(now).Y), now.DestX, now.DestY)
                : screen <= world
                    ? new MatchPlacement(now.SourceRect.XMin, now.SourceRect.YMin, (int)Mid(then.DestX, now.DestX), (int)Mid(then.DestY, now.DestY))
                    : new MatchPlacement(now.SourceRect.XMin, now.SourceRect.YMin, (int)(Mid(then.DestX + f0.X, now.DestX + f1.X) - Mid(f0.X, f1.X)),
                        (int)(Mid(then.DestY + f0.Y, now.DestY + f1.Y) - Mid(f0.Y, f1.Y)));
        }
        return placements;
    }
}
