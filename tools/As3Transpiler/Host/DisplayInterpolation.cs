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

// 広い絵（マップの表示範囲の段が 0 でない Tick の表示。plan 2026-12-03-wide-map-view §1.5）: 世界の層（Width × Height = ViewRange.VisibleSize(Level)。
// 不透明の ARGB。行優先）と、その上に重ねる画面の層（画面の画像の大きさ = ステージ 480×360。乗算済み ARGB）と、さらにその上に重ねる上の世界の層
// （Width × Height。乗算済み ARGB。上の世界の札の手順の無い Tick は null: plan 2026-12-05-server-release-wide-fixes §3.3）。列は DisplayInterpolation が
// 使い回す（次の EndTick まで有効）。
public sealed record WideStage(int Level, int Width, int Height, uint[] World, uint[] Screen, uint[]? Upper);

// Tick の終わりの結果。Intermediate は前と今の Tick の中間の絵（補わない Tick は今の絵そのもの。補間が切の Tick は null）。Wide・WideIntermediate は
// 広い絵の今と中間（作らない Tick は null）。
public sealed record TickDisplay(ComposedStage? Intermediate, WideStage? Wide, WideStage? WideIntermediate);

// 表示の補間（Godot での起動の設計 §6「表示の補間（Host の分）」。plan「GodotHost の 60fps 表示」§2 の 1〜6・8）。描画の記録の口として、前の Tick の
// 合成が表示した画像への copyPixels・fillRect を区切りから記録し、Tick の終わり（EndTick）に前と今の手順を突き合わせて（InterpolationMatching）、
// 中間の置き場所で今の手順を描き直した絵を合成する。生成物を呼ばず、Runtime の状態（BitmapData の Id の払出し・中身・Records・乱数）を変えない:
// 描き直しは写した画素と自分の列へ Runtime の画素の手順（BitmapPixels）で行い、中間の絵は合成の差し替えで出す。
// 広い絵（plan 2026-12-03-wide-map-view §1.5）: 層の印（意図差分の空の矩形の fillRect）で手順を世界・画面・覆い・上の世界に分け、同じ手順を広い
// キャンバスへ描き直す（Widen）。
// 入り切り（Interpolate。plan「補間の F8 の切り替えと AOT の検討」§2 の 3・4）: Tick の間（EndTick の後、次の Tick の描画の前）に変え、次の Tick から
// 効く。切の Tick は、中間の絵（今までの物も広い絵の中間も）を作らず、層の印を読む前（段 0 の Tick の全部。印は view_level != 0 のときだけで、区間の
// 頭では背景の写しより前に置かれる: source-fixes.txt の層の印の意図差分）の copyPixels・fillRect を記録しない（写しを取らない。記録の無い画像は
// 検算もしない）。印の後（段 1〜3）は入と同じく記録して検算し、広い絵の今を作る。切の Tick の手順は次の Tick の前の手順にしない（入に戻した最初の
// Tick は手順なし）。
public sealed class DisplayInterpolation(Action<string>? log) : IFlashDrawRecorder
{
    // 補間の入り切り（既定は入）。
    public bool Interpolate { get; set; } = true;

    // T（補う動きの上限。px。plan §2）。
    public const int Limit = 32;

    // 層の印の色（下の 8 bit は 層 × 16 + 段。層 0 = 世界、1 = 画面、2 = 覆い、3 = 上の世界）と、印を見分ける桁。
    private const uint MarkColor = 0xF90000, MarkMask = 0xFFFF00;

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
    // 今の層の札（最後に読んだ層の印。Tick の終わりで無しへ戻す）。
    private Mark _mark;
    // 広い絵の列（今・中間）と、透過の層（画面の層・上の世界の層）の α を出す黒と白の下地。
    private (uint[]? World, uint[]? Screen, uint[]? Upper) _wide, _wideIntermediate;
    private (uint[]? Black, uint[]? White) _screenBase, _upperBase;

    // 写した画素（元の画像の (X, Y) からの矩形を、画像の範囲で切った物）。列は ArrayPool から借り（寸法より長いことがある。BitmapPixels は寸法の
    // 範囲だけを読む）、Tick の終わりか区切りのやり直しで返す。
    private readonly record struct Snapshot(PixelSurface Surface, int X, int Y);

    // 広い絵の層。None は印の無い Tick の手順。Cover（覆い。plan 2026-12-05-server-release-wide-fixes §3.1）は世界の層の全体へ並べる暗転
    // （原作の暗転はどれも 1 色: FadeIn.as:23・DeadEffect.as:54・:59。並べても原作の 1 枚と同じ色）。Upper（上の世界。同 plan §3.3）は世界の位置の
    // 物を画面の層の上へ出す層（床の品のドラッグ中の絵・乗せた絵・白枠）。
    private enum Layer { None, World, Screen, Cover, Upper }

    // 層の札（手順を記録したときの今の層と段）。
    private readonly record struct Mark(Layer Layer, int Level);

    private abstract record Step(Mark Mark);

    // Covers: alpha の画像が無く、先へ実際に書く範囲が先の全体（全体を覆う写し。背景と地図の層）。
    // Wide: 広い絵で広げる写し（世界の札・段 1〜3 の全体を覆う写しで、先が不透明で、元が先より縦横とも大きい。マップの絵と地図の層）。
    private sealed record CopyStep(BitmapData Source, PixelRegion SourceRect, int DestX, int DestY, Snapshot Pixels, Snapshot? Alpha, int AlphaX, int AlphaY,
        bool MergeAlpha, bool Covers, bool Wide, Mark Mark) : Step(Mark);

    private sealed record FillStep(PixelRegion Rect, uint Color, Mark Mark) : Step(Mark);

    // 世界の層の描き方: 広げる写しの元の矩形（表示の左上から Width × Height）と、ほかの手順の置き場所へ足す量（原点 − 表示の左上）と、覆いを並べる
    // 間（画面の画像の大きさ）。
    private readonly record struct View(int Left, int Top, int Width, int Height, int ShiftX, int ShiftY, int TileWidth, int TileHeight);

    public void CopyPixels(BitmapData target, BitmapData source, PixelRegion sourceRect, int destX, int destY, BitmapData? alpha, int alphaX, int alphaY,
        bool mergeAlpha)
    {
        if (!_watched.Contains(target) || !Recording) return;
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
            bool wide = covers && _mark is { Layer: Layer.World, Level: >= 1 and < ViewRange.LevelCount } && !target.Transparent
                && source.width > target.width && source.height > target.height;
            // 全体を覆う写しは、中間の左上（元の矩形の左上の差の半分まで動く）のために周りの T も写す。
            long margin = covers ? Limit : 0;
            long x0 = sourceRect.XMin - margin, y0 = sourceRect.YMin - margin, x1 = sourceRect.XMax + margin, y1 = sourceRect.YMax + margin;
            if (wide)
            {
                // 広げる写しは、広げた矩形（表示の左上から見える大きさ）の周りの T も合わせて写す（表示の左上は原点より多くは動かない）。
                var (visibleWidth, visibleHeight) = ViewRange.VisibleSize(_mark.Level);
                var (left, top) = ViewRange.DisplayTopLeft(sourceRect.XMin, sourceRect.YMin, _mark.Level);
                (x0, y0) = (Math.Min(x0, left - margin), Math.Min(y0, top - margin));
                (x1, y1) = (Math.Max(x1, left + visibleWidth + margin), Math.Max(y1, top + visibleHeight + margin));
            }
            var pixels = Take(source, x0, y0, x1, y1);
            Snapshot? alphaPixels = alpha is null ? null : Take(alpha, alphaX, alphaY, alphaX + width, alphaY + height);
            steps.Add(new CopyStep(source, sourceRect, destX, destY, pixels, alphaPixels, alphaX, alphaY, mergeAlpha, covers, wide, _mark));
        }
        _elapsed += Stopwatch.GetTimestamp() - start;
    }

    public void FillRect(BitmapData target, PixelRegion rect, uint color)
    {
        if (!_watched.Contains(target)) return;
        long start = Stopwatch.GetTimestamp();
        // 層の印（空の矩形 (0, 0, 0, 0) で、色の上位が印の色）: 今の層と段を変えるだけで、手順には入れない。区切りを越えて持ち越す。切でも読む。
        if (rect == default && (color & MarkMask) == MarkColor)
            _mark = new Mark((color & 0xF0) switch { 0x10 => Layer.Screen, 0x20 => Layer.Cover, 0x30 => Layer.Upper, _ => Layer.World }, (int)(color & 0xF));
        else if (Recording)
        {
            if (rect.XMin <= 0 && rect.YMin <= 0 && rect.XMax >= target.width && rect.YMax >= target.height) Restart(target);
            if (_recording.TryGetValue(target, out var steps)) steps.Add(new FillStep(rect, color, _mark));
        }
        _elapsed += Stopwatch.GetTimestamp() - start;
    }

    // Tick の終わり（RunFrame と今の絵の合成の後）。表示した画像ごとに検算し、前の手順と突き合わせて中間の絵を描き直し、補った画像を差し替えて合成し直した
    // 絵を返す（補わなかった Tick は今の絵の合成そのもの。切の Tick は返さない）。compose は、差し替えを受けて今の絵と同じ設定で合成する関数。
    // 広い絵を作る Tick（plan 2026-12-03-wide-map-view §1.5）: 表示した画像が 1 枚で、その区切りが広げる写し（CopyStep.Wide）で、検算が合う。
    // 広い絵の中間は、そのうち補った Tick だけ。
    public TickDisplay EndTick(int frame, ComposedStage current, Func<IReadOnlyDictionary<BitmapData, uint[]>, ComposedStage> compose)
    {
        long start = Stopwatch.GetTimestamp();
        var outcome = InterpolationOutcome.NoProcedure;
        bool? matched = null;
        WideStage? wide = null, wideIntermediate = null;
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
            bool widen = same && current.Bitmaps.Count == 1 && steps[0] is CopyStep { Wide: true };
            if (widen) wide = Widen(ref _wide, image, steps, null);
            InterpolationOutcome result;
            if (!same) result = InterpolationOutcome.Mismatch;
            else if (!Interpolate || !_previous.TryGetValue(image, out var before)) result = InterpolationOutcome.NoProcedure;
            else if (InterpolationMatching.Distance(Origin(steps[0]), Origin(before[0])) > Limit) result = InterpolationOutcome.OriginJump;
            else
            {
                var placements = InterpolationMatching.Match(Shapes(before), Shapes(steps), Origin(before[0]), Origin(steps[0]));
                Replay(buffer, image, steps, placements);
                intermediates[image] = buffer;
                if (widen) wideIntermediate = Widen(ref _wideIntermediate, image, steps, placements);
                result = InterpolationOutcome.Interpolated;
            }
            outcome = (InterpolationOutcome)Math.Max((int)outcome, (int)result);
        }
        if (matched is bool now && now != _matched)
        {
            _matched = now;
            log?.Invoke($"[補間] F{frame} 検算が{(now ? "合う" : "合わない")}");
        }
        var shown = !Interpolate ? null : outcome == InterpolationOutcome.Interpolated ? compose(intermediates) : current;
        _counts[(int)outcome]++;
        foreach (var steps in _recording.Values) Return(steps);
        _recording.Clear();
        _previous = Interpolate ? procedures : new();
        _buffers = buffers;
        _watched = current.Bitmaps.ToHashSet();
        _mark = default;
        _elapsed += Stopwatch.GetTimestamp() - start;
        return new TickDisplay(shown, wide, wideIntermediate);
    }

    public int Count(InterpolationOutcome outcome) => _counts[(int)outcome];

    // 記録するか: 入か、この Tick に層の印を読んだ後（切の段 0 は記録しない）。
    private bool Recording => Interpolate || _mark.Layer != Layer.None;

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

    // 画像の今の画素から始めて、手順を写した画素で描き直す（placements が null なら記録した置き場所のまま）。
    private static void Replay(uint[] buffer, BitmapData image, List<Step> steps, MatchPlacement?[]? placements)
    {
        var surface = image.Surface;
        surface.Pixels.CopyTo(buffer, 0);
        Draw(surface with { Pixels = buffer }, steps, placements);
    }

    // 広い絵（plan 2026-12-03-wide-map-view §1.5）を、手順の描き直しで作る（placements が null なら今、あれば中間）。原点 F = 区切りの元の矩形の
    // 左上（中間なら中間の値）、表示の左上 = ViewRange.DisplayTopLeft(F, 段)。
    //  - 世界の層: 画面の札・上の世界の札でない手順を、見える大きさの不透明の面へ描く（広げる写しは表示の左上から、ほかは置き場所に
    //    F − 表示の左上 を足す。覆いの札の手順は、それを画面の大きさずつずらして全体へ並べる）。
    //  - 画面の層: 画面の札の手順を、画面の画像の大きさの透過の層へ置き場所のまま描く（Transparent）。
    //  - 上の世界の層（plan 2026-12-05-server-release-wide-fixes §3.3）: 上の世界の札の手順を、見える大きさの透過の層へ、置き場所に F − 表示の左上 を
    //    足して描く（Transparent）。上の世界の札の手順が無ければ作らない（null）。
    private WideStage Widen(ref (uint[]? World, uint[]? Screen, uint[]? Upper) buffers, BitmapData image, List<Step> steps, MatchPlacement?[]? placements)
    {
        var boundary = (CopyStep)steps[0];
        int level = boundary.Mark.Level;
        var (width, height) = ViewRange.VisibleSize(level);
        var (fx, fy) = placements?[0] is { } middle ? (middle.SourceX, middle.SourceY) : (boundary.SourceRect.XMin, boundary.SourceRect.YMin);
        var (left, top) = ViewRange.DisplayTopLeft(fx, fy, level);
        var view = new View(left, top, width, height, fx - left, fy - top, image.width, image.height);

        uint[] world = Sized(ref buffers.World, width * height);
        Array.Fill(world, 0xFF000000);
        Draw(new PixelSurface(world, width, height, false), steps, placements, Layer.World, view);
        uint[] screen = Transparent(ref buffers.Screen, ref _screenBase, image.width, image.height, steps, placements, Layer.Screen, default);
        uint[]? upper = steps.Exists(step => step.Mark.Layer == Layer.Upper)
            ? Transparent(ref buffers.Upper, ref _upperBase, width, height, steps, placements, Layer.Upper, view)
            : null;
        return new WideStage(level, width, height, world, screen, upper);
    }

    // 透過の層（乗算済み ARGB）: layer の札の手順を、黒と白の不透明の下地へ同じ順で描き（不透明の先への描き方は画面の画像と同じ）、画素ごとに
    // α = 255 − (白の G − 黒の G)、色 = 黒の下地の RGB（乗算済み）にする。
    private static uint[] Transparent(ref uint[]? buffer, ref (uint[]? Black, uint[]? White) bases, int width, int height, List<Step> steps,
        MatchPlacement?[]? placements, Layer layer, View view)
    {
        int count = width * height;
        uint[] result = Sized(ref buffer, count), black = Sized(ref bases.Black, count), white = Sized(ref bases.White, count);
        Array.Fill(black, 0xFF000000);
        Array.Fill(white, 0xFFFFFFFF);
        Draw(new PixelSurface(black, width, height, false), steps, placements, layer, view);
        Draw(new PixelSurface(white, width, height, false), steps, placements, layer, view);
        for (int i = 0; i < count; i++) result[i] = (255 - ((white[i] >> 8 & 0xFF) - (black[i] >> 8 & 0xFF))) << 24 | black[i] & 0xFFFFFF;
        return result;
    }

    private static uint[] Sized(ref uint[]? buffer, int length) => buffer is { } sized && sized.Length == length ? sized : buffer = new uint[length];

    // 手順を描く広い絵の層: 画面の札は画面の層、上の世界の札は上の世界の層、ほか（世界・覆い）は世界の層。
    private static Layer Into(Layer mark) => mark is Layer.Screen or Layer.Upper ? mark : Layer.World;

    // 手順を写した画素で面へ描く（placements が null なら記録した置き場所）。元の矩形は写しの座標へ移す（写しは元の画像の範囲で切ってあり、中間の
    // 左上の元の矩形と広げた矩形も写しの中にあるので、範囲の外へ出る所の扱いは元の画像で描くのと同じ）。layer が None なら全部の手順を置き場所の
    // まま（検算と中間の絵）、ほかは Into がその層の手順を、置き場所を (ShiftX, ShiftY) ずらして描く（World は view で広げる写しを広げ、覆いの札の
    // 手順は、画面の (0, 0) が (ShiftX, ShiftY) に来る並びで画面の大きさずつずらして、世界の層に掛かる所の全部へ。Screen は view が既定でずらさない）。
    private static void Draw(PixelSurface target, List<Step> steps, MatchPlacement?[]? placements, Layer layer = Layer.None, View view = default)
    {
        for (int index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            if (layer != Layer.None && Into(step.Mark.Layer) != layer) continue;
            var placement = placements?[index];
            if (layer == Layer.World && step.Mark.Layer == Layer.Cover)
            {
                for (int y = Before(view.ShiftY, view.TileHeight); y < view.Height; y += view.TileHeight)
                    for (int x = Before(view.ShiftX, view.TileWidth); x < view.Width; x += view.TileWidth)
                        Put(target, step, placement, x, y, null);
            }
            else Put(target, step, placement, view.ShiftX, view.ShiftY, layer == Layer.World ? view : null);
        }
    }

    // 1 つの手順を、置き場所を (shiftX, shiftY) ずらして描く。wide があれば、広げる写しはその矩形を (0, 0) へ。
    private static void Put(PixelSurface target, Step step, MatchPlacement? placement, int shiftX, int shiftY, View? wide)
    {
        switch (step)
        {
            case FillStep fill:
                var rect = fill.Rect;
                BitmapPixels.FillRect(target, new PixelRegion(Shift(rect.XMin, shiftX), Shift(rect.YMin, shiftY), Shift(rect.XMax, shiftX),
                    Shift(rect.YMax, shiftY)), fill.Color);
                break;
            case CopyStep copy:
                var (sx, sy, dx, dy) = placement ?? new MatchPlacement(copy.SourceRect.XMin, copy.SourceRect.YMin, copy.DestX, copy.DestY);
                int width = copy.SourceRect.Width, height = copy.SourceRect.Height;
                if (copy.Wide && wide is { } view) (sx, sy, width, height, dx, dy) = (view.Left, view.Top, view.Width, view.Height, 0, 0);
                else (dx, dy) = (Shift(dx, shiftX), Shift(dy, shiftY));
                int x = sx - copy.Pixels.X, y = sy - copy.Pixels.Y;
                BitmapPixels.CopyPixels(target, copy.Pixels.Surface, new PixelRegion(x, y, x + width, y + height), dx, dy,
                    copy.Alpha?.Surface, copy.AlphaX - (copy.Alpha?.X ?? 0), copy.AlphaY - (copy.Alpha?.Y ?? 0), copy.MergeAlpha);
                break;
        }
    }

    // 覆いを並べる最初の位置: shift と間 size ずつ違う値のうち、0 以下で最大の物（そこから size ずつ並べると 0 からの全体に掛かる）。
    private static int Before(int shift, int size)
    {
        int rest = (shift % size + size) % size;
        return rest == 0 ? 0 : rest - size;
    }

    // 置き場所をずらす（int の範囲に止める）。
    private static int Shift(int value, int by) => (int)Math.Clamp((long)value + by, int.MinValue, int.MaxValue);
}
