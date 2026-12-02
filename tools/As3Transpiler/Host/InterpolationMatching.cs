using As3Transpiler.Runtime;

namespace As3Transpiler.Host;

// 突き合わせの入力: copyPixels の 1 手順（元の画像・元の矩形・置き場所・全体を覆う写しか）。fillRect の手順は一覧の中で null の空き。
public readonly record struct MatchStep(BitmapData Source, PixelRegion SourceRect, int DestX, int DestY, bool Covers);

// 突き合わせの出力: 今の手順の中間の元の矩形の左上と置き場所。
public readonly record struct MatchPlacement(int SourceX, int SourceY, int DestX, int DestY);

// 表示の補間の突き合わせ（Godot での起動の設計 §6「表示の補間（Host の分）」。plan「GodotHost の 60fps 表示」§2 の 4・5。求め方は B30 plan Task 2）。
public static class InterpolationMatching
{
    private const int Limit = DisplayInterpolation.Limit;

    // 置き場所の升目の一辺（T + 1）。x・y の差が T 以下の 2 点の升目は、x・y とも同じか隣。
    private const long Cell = Limit + 1;

    // 同じ距離の候補の並び: 元の矩形の左上が違うか・手順の番号の差・今の番号・前の番号の小さい順。
    private readonly record struct Candidate(int OriginDiffers, int Gap, int After, int Before) : IComparable<Candidate>
    {
        public int CompareTo(Candidate other)
        {
            int order = OriginDiffers.CompareTo(other.OriginDiffers);
            if (order == 0) order = Gap.CompareTo(other.Gap);
            if (order == 0) order = After.CompareTo(other.After);
            return order != 0 ? order : Before.CompareTo(other.Before);
        }
    }

    // 突き合わせ（plan「GodotHost の 60fps 表示」§2 の 4）: 元の画像・元の矩形の幅と高さ・全体を覆う写しかが同じ copyPixels どうしで、距離（全体を覆う
    // 写しは元の矩形の左上の差、ほかは画面の差 Ds と世界の差 Dw の小さい方）が T 以下の組を、距離・元の矩形の左上が同じか・手順の番号の差・今と前の番号の
    // 小さい順に決める。返すのは、今の手順の番号ごとの中間の元の矩形の左上と置き場所（同 §2 の 5。組の無い手順は null で、今のまま）。f0・f1 は前と今の
    // 画面の原点。求め方（B30 plan Task 2）: 前の copyPixels を鍵ごとに分け（全体を覆う写しは鍵ごとの一覧、ほかは置き場所の升目）、今の手順ごとに、
    // 全体を覆う写しは同じ鍵の一覧の全部、ほかは今の置き場所と今の置き場所 + (F1 − F0) の周りの 3×3 の升目だけから候補を作り（Ds ≤ T と Dw ≤ T の組を
    // 全部含む）、距離ごとに、組の決まった候補を除いてから並べて先から組にする（全部の候補を並べて先から組にするのと同じ結果）。
    public static MatchPlacement?[] Match(IReadOnlyList<MatchStep?> before, IReadOnlyList<MatchStep?> after, (long X, long Y) f0, (long X, long Y) f1)
    {
        // 前の copyPixels を鍵（元の画像・幅・高さ）で分ける。全体を覆う写しは鍵ごとの一覧、ほかは鍵ごとの置き場所の升目。
        var covering = new Dictionary<(BitmapData, int, int), List<int>>();
        var grids = new Dictionary<(BitmapData, int, int), Dictionary<(long, long), List<int>>>();
        for (int i = 0; i < before.Count; i++)
        {
            if (before[i] is not MatchStep then) continue;
            if (then.Covers) Members(covering, Key(then)).Add(i);
            else
            {
                if (!grids.TryGetValue(Key(then), out var grid)) grids[Key(then)] = grid = new();
                Members(grid, (CellOf(then.DestX), CellOf(then.DestY))).Add(i);
            }
        }

        // 候補（距離が T 以下の組）を距離ごとに分ける。seen[i] は前の手順 i を候補にした今の番号（同じ物を 2 回数えない）。
        var buckets = new List<Candidate>?[Limit + 1];
        var seen = new int[before.Count];
        Array.Fill(seen, -1);
        for (int j = 0; j < after.Count; j++)
        {
            if (after[j] is not MatchStep now) continue;
            if (now.Covers)
            {
                if (covering.TryGetValue(Key(now), out var list))
                    foreach (int i in list) Consider(i, j, now);
            }
            else if (grids.TryGetValue(Key(now), out var grid))
            {
                Around(grid, j, now, now.DestX, now.DestY);
                Around(grid, j, now, now.DestX + f1.X - f0.X, now.DestY + f1.Y - f0.Y);
            }
        }

        // 距離の小さい順に、今か前がもう組になった候補を除いてから並べ、先から組にする。
        var placements = new MatchPlacement?[after.Count];
        var paired = new bool[before.Count];
        foreach (var bucket in buckets)
        {
            if (bucket is null) continue;
            bucket.RemoveAll(c => placements[c.After] is not null || paired[c.Before]);
            bucket.Sort();
            foreach (var c in bucket)
            {
                if (placements[c.After] is not null || paired[c.Before]) continue;
                paired[c.Before] = true;
                placements[c.After] = Placement((MatchStep)before[c.Before]!, (MatchStep)after[c.After]!, f0, f1);
            }
        }
        return placements;

        // (x, y) の升目の周りの 3×3 の升目にある前の手順を候補にする。
        void Around(Dictionary<(long, long), List<int>> grid, int j, MatchStep now, long x, long y)
        {
            long cx = CellOf(x), cy = CellOf(y);
            for (long gy = cy - 1; gy <= cy + 1; gy++)
                for (long gx = cx - 1; gx <= cx + 1; gx++)
                    if (grid.TryGetValue((gx, gy), out var members))
                        foreach (int i in members)
                            if (seen[i] != j)
                            {
                                seen[i] = j;
                                Consider(i, j, now);
                            }
        }

        void Consider(int i, int j, MatchStep now)
        {
            var then = (MatchStep)before[i]!;
            var (screen, world) = Differences(then, now, f0, f1);
            long distance = now.Covers ? Distance(SourceOrigin(now), SourceOrigin(then)) : Math.Min(screen, world);
            if (distance <= Limit)
                (buckets[(int)distance] ??= new()).Add(new Candidate(SourceOrigin(now) == SourceOrigin(then) ? 0 : 1, Math.Abs(i - j), j, i));
        }
    }

    // 差と距離は x と y の差の大きい方。
    internal static long Distance((long X, long Y) a, (long X, long Y) b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private static (BitmapData, int, int) Key(MatchStep copy) => (copy.Source, copy.SourceRect.Width, copy.SourceRect.Height);

    private static List<int> Members<TKey>(Dictionary<TKey, List<int>> groups, TKey key) where TKey : notnull
    {
        if (!groups.TryGetValue(key, out var members)) groups[key] = members = new();
        return members;
    }

    // 升目の番号: ⌊v ÷ (T + 1)⌋（負の座標は下へ切り捨てる）。
    private static long CellOf(long v) => v >= 0 ? v / Cell : (v - Cell + 1) / Cell;

    private static (long X, long Y) SourceOrigin(MatchStep copy) => (copy.SourceRect.XMin, copy.SourceRect.YMin);

    // ⌊(a + b) ÷ 2⌋（負でも下へ切り捨てる）。
    private static long Mid(long a, long b) => (a + b) >> 1;

    // 置き場所の画面の差 Ds と世界の差 Dw（w = s + F。plan「GodotHost の 60fps 表示」§2 の 4）。
    private static (long Screen, long World) Differences(MatchStep before, MatchStep after, (long X, long Y) f0, (long X, long Y) f1) =>
        (Distance((after.DestX, after.DestY), (before.DestX, before.DestY)),
            Distance((after.DestX + f1.X, after.DestY + f1.Y), (before.DestX + f0.X, before.DestY + f0.Y)));

    // 中間の置き場所（plan「GodotHost の 60fps 表示」§2 の 5）: 全体を覆う写しは元の矩形の左上を、ほかは置き場所を中間にする。Ds > Dw なら世界の中間から
    // 画面の原点の中間を引く（世界に止まった物と背景が、奇数の差の切り捨てで 1px ずれないように）。
    private static MatchPlacement Placement(MatchStep then, MatchStep now, (long X, long Y) f0, (long X, long Y) f1)
    {
        var (screen, world) = Differences(then, now, f0, f1);
        return now.Covers
            ? new MatchPlacement((int)Mid(SourceOrigin(then).X, SourceOrigin(now).X), (int)Mid(SourceOrigin(then).Y, SourceOrigin(now).Y), now.DestX, now.DestY)
            : screen <= world
                ? new MatchPlacement(now.SourceRect.XMin, now.SourceRect.YMin, (int)Mid(then.DestX, now.DestX), (int)Mid(then.DestY, now.DestY))
                : new MatchPlacement(now.SourceRect.XMin, now.SourceRect.YMin, (int)(Mid(then.DestX + f0.X, now.DestX + f1.X) - Mid(f0.X, f1.X)),
                    (int)(Mid(then.DestY + f0.Y, now.DestY + f1.Y) - Mid(f0.Y, f1.Y)));
    }
}
