using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using As3Transpiler.Runtime;

namespace As3Transpiler.Host;

// 1 Tick の補間の結果。表示した画像が 2 つ以上なら、値の大きい方（検算 > 補った > 原点の跳び > 手順なし）が Tick の結果。
public enum InterpolationOutcome
{
    NoProcedure,   // 手順なし（今か前の Tick に、区切りからの手順が無い）
    OriginJump,    // 画面の原点の差が T を超えた（階の移動・ワープ）
    Interpolated,  // 補った
    Mismatch,      // 検算が合わない（区切りの後に記録しない書込みがあった、など）
}

// 表示の補間（Godot での起動の設計 §6「表示の補間（Host の分）」。plan「GodotHost の 60fps 表示」§2 の 1〜6・8）。描画の記録の口として、前の Tick の
// 合成が表示した画像への copyPixels・fillRect を区切りから記録し、Tick の終わり（EndTick）に前と今の手順を突き合わせて（InterpolationMatching）、
// 中間の置き場所で今の手順を描き直した絵を合成する。生成物を呼ばず、Runtime の状態（BitmapData の Id の払出し・中身・Records・乱数）を変えない:
// 描き直しは写した画素と自分の列へ Runtime の画素の手順（BitmapPixels）で行い、中間の絵は合成の差し替えで出す。
public sealed class DisplayInterpolation(Action<string>? log) : IFlashDrawRecorder
{
    // T（補う動きの上限。px。plan §2）。
    public const int Limit = 32;

    private readonly int[] _counts = new int[4];
    // 記録する画像（前の Tick の合成が表示した画像）と、この Tick の区切りからの記録（区切りがまだ無い画像は無い）。
    private HashSet<BitmapData> _watched = new();
    private readonly Dictionary<BitmapData, List<Step>> _recording = new();
    // 前の Tick の手順（写しの列は返してあり、置き場所・元・寸法だけを読む）。
    private Dictionary<BitmapData, List<Step>> _previous = new();
    // 検算と中間の絵の列（画像ごと。ちょうどの寸法で、手順のあった画像の分を次の Tick へ持ち越す）。
    private Dictionary<BitmapData, uint[]> _buffers = new();
    private bool _matched = true;
    private long _elapsed;

    // 写した画素（元の画像の (X, Y) からの矩形を、画像の範囲で切った物）。列は ArrayPool から借り（寸法より長いことがある。BitmapPixels は寸法の
    // 範囲だけを読む）、Tick の終わりか区切りのやり直しで返す。
    private readonly record struct Snapshot(PixelSurface Surface, int X, int Y);

    private abstract record Step;

    // Covers: alpha の画像が無く、先へ実際に書く範囲が先の全体（全体を覆う写し。背景と地図の層）。
    private sealed record CopyStep(BitmapData Source, PixelRegion SourceRect, int DestX, int DestY, Snapshot Pixels, Snapshot? Alpha, int AlphaX, int AlphaY,
        bool MergeAlpha, bool Covers) : Step;

    private sealed record FillStep(PixelRegion Rect, uint Color) : Step;

    public void CopyPixels(BitmapData target, BitmapData source, PixelRegion sourceRect, int destX, int destY, BitmapData? alpha, int alphaX, int alphaY,
        bool mergeAlpha)
    {
        if (!_watched.Contains(target)) return;
        long start = Stopwatch.GetTimestamp();
        long width = (long)sourceRect.XMax - sourceRect.XMin, height = (long)sourceRect.YMax - sourceRect.YMin;
        // 先へ実際に書く範囲（元の画像の寸法で縮むことがある: Task 1 のレビューの M-1）。
        var (written, _) = BitmapPixels.ClampWithIntersection(target.width, target.height, (destX, destY), source.width, source.height,
            (sourceRect.XMin, sourceRect.YMin), (width, height));
        bool covers = alpha is null && written == new PixelRegion(0, 0, target.width, target.height);
        // 区切り: 全体を覆って合成しない写し（mergeAlpha が偽で、元が不透明か先が透過）。
        if (covers && !mergeAlpha && (!source.Transparent || target.Transparent)) Restart(target);
        if (_recording.TryGetValue(target, out var steps))
        {
            // 全体を覆う写しは、中間の左上（元の矩形の左上の差の半分まで動く）のために周りの T も写す。
            long margin = covers ? Limit : 0;
            var pixels = Take(source, sourceRect.XMin - margin, sourceRect.YMin - margin, sourceRect.XMax + margin, sourceRect.YMax + margin);
            Snapshot? alphaPixels = alpha is null ? null : Take(alpha, alphaX, alphaY, alphaX + width, alphaY + height);
            steps.Add(new CopyStep(source, sourceRect, destX, destY, pixels, alphaPixels, alphaX, alphaY, mergeAlpha, covers));
        }
        _elapsed += Stopwatch.GetTimestamp() - start;
    }

    public void FillRect(BitmapData target, PixelRegion rect, uint color)
    {
        if (!_watched.Contains(target)) return;
        long start = Stopwatch.GetTimestamp();
        if (rect.XMin <= 0 && rect.YMin <= 0 && rect.XMax >= target.width && rect.YMax >= target.height) Restart(target);
        if (_recording.TryGetValue(target, out var steps)) steps.Add(new FillStep(rect, color));
        _elapsed += Stopwatch.GetTimestamp() - start;
    }

    // Tick の終わり（RunFrame と今の絵の合成の後）。表示した画像ごとに検算し、前の手順と突き合わせて中間の絵を描き直し、補った画像を差し替えて合成し直した
    // 絵を返す（補わなかった Tick は今の絵の合成そのもの）。compose は、差し替えを受けて今の絵と同じ設定で合成する関数。
    public ComposedStage EndTick(int frame, ComposedStage current, Func<IReadOnlyDictionary<BitmapData, uint[]>, ComposedStage> compose)
    {
        long start = Stopwatch.GetTimestamp();
        var outcome = InterpolationOutcome.NoProcedure;
        bool? matched = null;
        var procedures = new Dictionary<BitmapData, List<Step>>();
        var buffers = new Dictionary<BitmapData, uint[]>();
        var intermediates = new Dictionary<BitmapData, uint[]>();
        foreach (var image in current.Bitmaps)
        {
            if (!_recording.TryGetValue(image, out var steps)) continue;
            procedures[image] = steps;
            uint[] buffer = buffers[image] = _buffers.GetValueOrDefault(image) ?? new uint[image.width * image.height];
            // 検算: 置き場所を変えずに描き直すと、画像の画素と全部同じか。
            Replay(buffer, image, steps, null);
            bool same = buffer.AsSpan().SequenceEqual(image.Surface.Pixels);
            matched = (matched ?? true) && same;
            InterpolationOutcome result;
            if (!same) result = InterpolationOutcome.Mismatch;
            else if (!_previous.TryGetValue(image, out var before)) result = InterpolationOutcome.NoProcedure;
            else if (InterpolationMatching.Distance(Origin(steps[0]), Origin(before[0])) > Limit) result = InterpolationOutcome.OriginJump;
            else
            {
                Replay(buffer, image, steps, InterpolationMatching.Match(Shapes(before), Shapes(steps), Origin(before[0]), Origin(steps[0])));
                intermediates[image] = buffer;
                result = InterpolationOutcome.Interpolated;
            }
            outcome = (InterpolationOutcome)Math.Max((int)outcome, (int)result);
        }
        if (matched is bool now && now != _matched)
        {
            _matched = now;
            log?.Invoke($"[補間] F{frame} 検算が{(now ? "合う" : "合わない")}");
        }
        var shown = outcome == InterpolationOutcome.Interpolated ? compose(intermediates) : current;
        _counts[(int)outcome]++;
        foreach (var steps in _recording.Values) Return(steps);
        _recording.Clear();
        _previous = procedures;
        _buffers = buffers;
        _watched = current.Bitmaps.ToHashSet();
        _elapsed += Stopwatch.GetTimestamp() - start;
        return shown;
    }

    public int Count(InterpolationOutcome outcome) => _counts[(int)outcome];

    // 終わりのログの行（plan §2 の 8）。平均の時間は、記録の口の写しと EndTick（検算・描き直し・合成し直し）の時間の和 ÷ Tick（EndTick の回数）。
    public string Summary()
    {
        int ticks = _counts.Sum();
        int interpolated = Count(InterpolationOutcome.Interpolated);
        double average = _elapsed * 1000.0 / Stopwatch.Frequency / ticks;
        return string.Create(CultureInfo.InvariantCulture,
            $"[補間] 補った Tick {interpolated}・今の絵で代えた Tick {ticks - interpolated}（手順なし {Count(InterpolationOutcome.NoProcedure)}・原点の跳び " +
            $"{Count(InterpolationOutcome.OriginJump)}・検算 {Count(InterpolationOutcome.Mismatch)}）・補間の 1 Tick の平均 {average:F2} ms");
    }

    // 区切り: その画像の記録をやり直す（1 Tick に 2 回なら後だけが残る）。
    private void Restart(BitmapData target)
    {
        if (_recording.TryGetValue(target, out var steps)) Return(steps);
        _recording[target] = new List<Step>();
    }

    private static Snapshot Take(BitmapData image, long x0, long y0, long x1, long y1)
    {
        var surface = image.Surface;
        int left = (int)Math.Clamp(x0, 0, surface.Width), top = (int)Math.Clamp(y0, 0, surface.Height);
        int width = (int)Math.Clamp(x1, left, surface.Width) - left, height = (int)Math.Clamp(y1, top, surface.Height) - top;
        uint[] pixels = ArrayPool<uint>.Shared.Rent(width * height);
        for (int row = 0; row < height; row++) Array.Copy(surface.Pixels, (top + row) * surface.Width + left, pixels, row * width, width);
        return new Snapshot(new PixelSurface(pixels, width, height, surface.Transparent), left, top);
    }

    private static void Return(List<Step> steps)
    {
        foreach (var step in steps)
            if (step is CopyStep copy)
            {
                ArrayPool<uint>.Shared.Return(copy.Pixels.Surface.Pixels);
                if (copy.Alpha is { } alpha) ArrayPool<uint>.Shared.Return(alpha.Surface.Pixels);
            }
    }

    // 画面の原点 F（plan §2 の 3）: 区切りが copyPixels なら元の矩形の左上、fillRect なら (0, 0)。
    private static (long X, long Y) Origin(Step boundary) => boundary is CopyStep copy ? (copy.SourceRect.XMin, copy.SourceRect.YMin) : (0, 0);

    // 突き合わせ（InterpolationMatching）の入力: copyPixels の元・寸法・置き場所（fillRect は空き）。
    private static MatchStep?[] Shapes(List<Step> steps) =>
        steps.Select(step => step is CopyStep copy ? new MatchStep(copy.Source, copy.SourceRect, copy.DestX, copy.DestY, copy.Covers) : (MatchStep?)null)
            .ToArray();

    // 画像の今の画素から始めて、手順を写した画素で描き直す（placements が null なら記録した置き場所のまま）。元の矩形は写しの座標へ移す（写しは元の
    // 画像の範囲で切ってあり、中間の左上の元の矩形も写しの中にあるので、範囲の外へ出る所の扱いは元の画像で描くのと同じ）。
    private static void Replay(uint[] buffer, BitmapData image, List<Step> steps, MatchPlacement?[]? placements)
    {
        var surface = image.Surface;
        surface.Pixels.CopyTo(buffer, 0);
        var target = surface with { Pixels = buffer };
        for (int index = 0; index < steps.Count; index++)
            switch (steps[index])
            {
                case FillStep fill:
                    BitmapPixels.FillRect(target, fill.Rect, fill.Color);
                    break;
                case CopyStep copy:
                    var (sx, sy, dx, dy) = placements?[index] ?? new MatchPlacement(copy.SourceRect.XMin, copy.SourceRect.YMin, copy.DestX, copy.DestY);
                    int x = sx - copy.Pixels.X, y = sy - copy.Pixels.Y;
                    BitmapPixels.CopyPixels(target, copy.Pixels.Surface, new PixelRegion(x, y, x + copy.SourceRect.Width, y + copy.SourceRect.Height), dx, dy,
                        copy.Alpha?.Surface, copy.AlphaX - (copy.Alpha?.X ?? 0), copy.AlphaY - (copy.Alpha?.Y ?? 0), copy.MergeAlpha);
                    break;
            }
    }
}
