using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace As3Transpiler.Runtime;

// flash.display.BitmapData の対象限定の純粋.NET画素面。格納は Flash と同じく乗算済み（AIR仕様の
// 「All pixels in a BitmapData object are stored as premultiplied color values」）。
// 規則は Godot での起動の設計 §4.4 の表。根拠は Ruffle f442d833（原作Flashの実測ではない）:
//   格納   core/src/bitmap/bitmap_data.rs:98-110  to_premultiplied_alpha（各成分 (c × α + 127) ÷ 255）
//   合成   core/src/bitmap/bitmap_data.rs:164-175 blend_over: c=src+((dst*(256-srcA))>>8)
//   矩形   core/src/avm2/globals/flash/display/bitmap_data.rs:40-66 x,y,x+width,y+height を round_to_even
//   座標   同 :243-249 destPoint は coerce_to_i32（ToInt32）
//   寸法   core/src/bitmap.rs:26-49 is_size_valid（SWF 13 以上の枝）
//   copyPixels core/src/bitmap/operations.rs:1044-1081（透過元→不透明先は mergeAlpha によらず合成）・:1083-1232（alpha の画像）、
//              core/src/bitmap/operations/copy_on_cpu.rs:6-93
//   draw   core/src/bitmap/operations.rs:1375-1567（行列の線形部が単位なら CPU の複写、ほかは一般の回転も画素の中心の最近傍。DisplayComposition）
//   threshold core/src/bitmap/operations.rs:533-625
//   merge  core/src/bitmap/operations.rs:958-1043（割り算の丸めは Ruffle のテストの Flash の出力で確かめた。メンバーのコメント）
//   getPixel・setPixel・getPixel32・floodFill・lock は、各メンバーのコメント。
//
// 構築の形（plan §3 の契約 6・7）: 割当て専用の `BitmapData(FlashEnvironment)`（画素をまだ持たない）と、AS3 のコンストラクターの
// 本体 `__as3_construct_BitmapData(width, height, transparent, fillColor)`。公開のコンストラクターは両方を続けて行う。
// 原作の資産のクラス 66（`img_*` ほか）が継承し、自分のコンストラクター（既定値つきの 2 引数）から `super(param1,param2)` で呼ぶ。
// 原作が資産のクラスを作る形は `new 資産のクラス(0,0)` が 89 件、`()` が 1 件（寸法は既定値）。資産の口が画像を返さないと、
// 引数の寸法で作るので、(0,0) は ArgumentError #2015 になる（下の Fill）。
//
// 対象の形の外（中間αの読戻し・縮小の draw・同じ画像の中の copyPixels・範囲の重なる同じ画像の merge ほか）は、未実装の例外（AsNotImplementedException。
// 形ごとに [As3PartialStub]）で失敗させる。生成物の catch (e:Error) はこの例外を受けない（AsError.TryWrap。設計 §4.6）。
[As3Package("flash.display")]
public class BitmapData : IBitmapDrawable
{
    // SWF 13 の寸法の上限（core/src/bitmap.rs:42-46: 一辺が 0x6666666 を超えるか、画素の数が 0x20000000 以上は無効）。
    private const int MaxSide = 0x6666666;
    private const long MaxPixels = 0x20000000;
    private uint[] _stored = [];
    private int _width;
    private int _height;

    // 割当て専用（契約 7）。画素は __as3_construct_BitmapData が作る。
    protected BitmapData(FlashEnvironment environment) => __as3_environment = environment;

    // FlashEnvironment 引数はAS3の引数ではなく、生成コードが自身の環境を渡す。
    public BitmapData(FlashEnvironment environment, int width, int height, bool transparent = true, uint fillColor = 0xFFFFFFFF) : this(environment) =>
        __as3_construct_BitmapData(width, height, transparent, fillColor);

    // AS3 のコンストラクターの本体。
    // クラスに埋込み画像のシンボルがあれば、引数を見ずにその画像になる（Ruffle bitmap_data.rs:91-150 init: インスタンスのクラスの
    // シンボルが画像なら fill_bitmap_data_from_symbol、無ければ引数で作る）。シンボルの有無は資産の口に聞く。BitmapData そのものは
    // シンボルを持たない。埋込み画像は、元の画像の α の有無（BitmapAsset.SourceHasAlpha）によらず透過（:73-89 の
    // new_with_pixels(…, true, …)。設計 §4.4）。
    // 引数で作るときの順序は、寸法検査（同 init と同じく先に検査）→ 塗り色の格納値 → 塗り → 識別子の払出し
    // （失敗した構築で環境の連番を進めない）。
    [As3PartialStub("資産の口（FlashEnvironment.Assets）が未設定のときの、派生のクラスの構築")]
    protected void __as3_construct_BitmapData(int width, int height, bool transparent = true, uint fillColor = 0xFFFFFFFF)
    {
        if (GetType() != typeof(BitmapData) && __as3_environment.RequireAssets(GetType().Name).Bitmap(GetType().Name) is { } asset)
        {
            CheckPremultiplied(asset.Width, asset.Height, asset.PremultipliedArgb);
            Fill(asset.Width, asset.Height, transparent: true, fillColor: 0);
            asset.PremultipliedArgb.CopyTo(_stored, 0);
            return;
        }
        Fill(width, height, transparent, fillColor);
    }

    private void Fill(int width, int height, bool transparent, uint fillColor)
    {
        // 無効な寸法は ArgumentError #2015（Ruffle f442d833 core/src/avm2/globals/flash/display/bitmap_data.rs:126-139 → core/src/bitmap.rs:26-49
        // is_size_valid の SWF 13 以上の枝。0 は :30-32「width and height of 0 are invalid in all versions」。負の寸法は引数を u32 で読む
        // 〔:128 get_u32〕ので、2^32 の剰余の大きい数になり一辺の上限を超える）。原作の SWF の版は 13。ActionScript 3.0 Reference の
        // BitmapData() の Throws は「width and/or height exceed the maximum dimensions」の ArgumentError だけで、0 以下の寸法は書いていない。
        if (width < 1 || height < 1 || width > MaxSide || height > MaxSide || (long)width * height >= MaxPixels)
            throw new AsArgumentError("Error #2015: Invalid BitmapData.", 2015);
        uint storedFill = Store(fillColor, transparent);
        _width = width;
        _height = height;
        Transparent = transparent;
        _stored = new uint[width * height];
        Array.Fill(_stored, storedFill);
        Id = __as3_environment.NextBitmapId();
    }

    // 埋込み画像シンボル（`new img_xxx(0,0)`）。SWFの格納値（乗算済みARGB）をそのまま持つ透過画像
    // （Ruffle core/src/avm2/globals/flash/display/bitmap_data.rs:73-89 fill_bitmap_data_from_symbol）。
    [As3Hidden]
    public static BitmapData FromEmbeddedSymbol(FlashEnvironment environment, int width, int height, uint[] premultipliedArgb)
    {
        CheckPremultiplied(width, height, premultipliedArgb);
        var bitmap = new BitmapData(environment, width, height, transparent: true, fillColor: 0);
        premultipliedArgb.CopyTo(bitmap._stored, 0);
        return bitmap;
    }

    private static void CheckPremultiplied(int width, int height, uint[] premultipliedArgb)
    {
        if (premultipliedArgb.Length != (long)width * height) throw new ArgumentException("画素数が寸法と一致しません。", nameof(premultipliedArgb));
        foreach (uint pixel in premultipliedArgb)
            if (Channel(pixel, 16) > pixel >> 24 || Channel(pixel, 8) > pixel >> 24 || Channel(pixel, 0) > pixel >> 24)
                throw new ArgumentException($"乗算済みARGBではありません: 0x{pixel:X8}", nameof(premultipliedArgb));
    }

    // 構築のときに受け取った環境（契約 6）。
    public FlashEnvironment __as3_environment { get; }

    // ホスト・テスト用の補助（AS3 の API ではない。plan §3 の契約 10）。
    [As3Hidden] public int Id { get; private set; }
    [As3Hidden] public bool Transparent { get; private set; }
    public int width => _width;
    public int height => _height;
    public Rectangle rect => new(0, 0, width, height);

    // 表示リストの合成（DisplayComposition）が読み書きする格納値の列（行優先）。
    internal uint[] StoredPixels => _stored;

    // 画素の面（列はこの画像の物そのもの）。画素の手順（BitmapPixels）へ渡す。Host（描画の記録の口の側）は読んで写すだけ（書くと AS3 の画像が変わる）。
    [As3Hidden] public PixelSurface Surface => new(_stored, _width, _height, Transparent);

    // 非乗算の RGB（α を落とす。operations.rs:129-137 get_pixel）。範囲外は 0（座標は u32 で受けるので、負の座標も範囲外）。画像の透過によらず、
    // 格納値を表で非乗算へ戻す（ToUnmultipliedAlpha）。α 0 の画素は 0、α 255 の画素は格納値の RGB。
    public uint getPixel(int x, int y)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return 0;
        return ToUnmultipliedAlpha(_stored[y * width + x]) & 0xFFFFFF;
    }

    [As3PartialStub("負の幅・高さの矩形")]
    [As3PartialStub("非有限・int32 の範囲外の矩形の値")]
    public void fillRect(Rectangle rect, uint color)
    {
        var region = PixelRect(rect);
        if (region.XMax < region.XMin || region.YMax < region.YMin) throw new AsNotImplementedException("負の幅・高さのfillRectは対象外です。");
        BitmapPixels.FillRect(Surface, region, color);
        __as3_environment.Record(new FillRectCall(Id, rect.Snapshot(), color));
        __as3_environment.DrawRecorder?.FillRect(this, region, color);
    }

    [As3PartialStub("同じ画像の中の複写（元か alpha の画像が先と同じ画像）")]
    [As3PartialStub("別の環境の画像")]
    [As3PartialStub("非有限・int32 の範囲外の矩形の値")]
    public void copyPixels(BitmapData sourceBitmapData, Rectangle sourceRect, Point destPoint,
        BitmapData? alphaBitmapData = null, Point? alphaPoint = null, bool mergeAlpha = false)
    {
        var region = PixelRect(sourceRect);
        int dx = AsNumber.ToInt32(destPoint.x);
        int dy = AsNumber.ToInt32(destPoint.y);
        // null・undefined の alphaPoint は (0, 0)（avm2 bitmap_data.rs:254-268）。
        int ax = alphaPoint is null ? 0 : AsNumber.ToInt32(alphaPoint.x);
        int ay = alphaPoint is null ? 0 : AsNumber.ToInt32(alphaPoint.y);
        if (ReferenceEquals(sourceBitmapData, this) || ReferenceEquals(alphaBitmapData, this))
            throw new AsNotImplementedException("同一画像内のcopyPixelsは対象外です。");
        // 識別子と記録は環境ごと。
        if (sourceBitmapData.__as3_environment != __as3_environment || alphaBitmapData is not null && alphaBitmapData.__as3_environment != __as3_environment)
            throw new AsNotImplementedException("別環境の画像からのcopyPixelsは対象外です。");
        // alpha の画像が元と同じ画像で、原点が元の矩形の左上なら通常の形（operations.rs:1093-1105）。画素の手順と記録の口へは alpha を null で渡す。
        var alpha = alphaBitmapData is not null && !(ReferenceEquals(alphaBitmapData, sourceBitmapData) && ax == region.XMin && ay == region.YMin)
            ? alphaBitmapData
            : null;
        BitmapPixels.CopyPixels(Surface, sourceBitmapData.Surface, region, dx, dy, alpha?.Surface, ax, ay, mergeAlpha);
        __as3_environment.Record(new CopyPixelsCall(Id, sourceBitmapData.Id, sourceRect.Snapshot(), destPoint.Snapshot(),
            alphaBitmapData?.Id, alphaPoint?.Snapshot(), mergeAlpha));
        __as3_environment.DrawRecorder?.CopyPixels(this, sourceBitmapData, region, dx, dy, alpha, ax, ay, mergeAlpha);
    }

    // 規則は Godot での起動の設計 §4.4 の draw の行（Ruffle operations.rs:1375-1567）。行列の a・b・c・d は f32、tx・ty は twips へ 0 の方へ
    // 切り捨てる（avm2 geom/transform.rs:240-249・swf/src/types/twips.rs:102-104）。clipRect は偶数丸めの整数の px（avm2 display_object.rs:
    // 919-939 object_to_rectangle）で、行列を掛けない。
    //  (1) 元が BitmapData で a・b・c・d が 1・0・0・1: CPU の複写（:1397-1460。平行移動は px の floor、clip は先の全体の代わり）。
    //  (2) ほか: 元を行列で写して画素の中心で最近傍に引き、blend_over で合成する（DisplayComposition。:1462-1567。一般の回転・傾きも
    //      同じ規則で、Ruffle は GPU の render_offscreen。Ray.as:30-35 の任意の角度）。DisplayObject の元は、
    //      根の自分の行列を使わない（:1513-1518）。最近傍の根拠は ActionScript 3.0 Reference の StageQuality.LOW（Ruffle の wgpu は品質に
    //      よらず smoothing の旗で引く）。Reference の但し書きの mip-mapping を写していないので、縮小は部分の印。
    // 第 1 仮引数は、AS3 の宣言のとおり IBitmapDrawable（ActionScript 3.0 Reference の BitmapData.draw
    // `draw(source:IBitmapDrawable, matrix:Matrix = null, …)`）。IBitmapDrawable でない値（数値ほか）は、呼出しの引数の変換で
    // TypeError #1034（動的な呼出しは AsMembers.Invoke、型付きの呼出しは生成物の AsOps.Coerce<IBitmapDrawable>）。仮引数を BitmapData に
    // すると、DisplayObject を渡した呼出しが TypeError #1034 になり、原作の catch(err:Error) が未実装を受けてしまう（原作 TitleScreen.as:2740
    // `this.Main.temp_img.draw(this)` → :698 の catch。段1 Task 4 ラウンド4）。
    // null の source は、Reference が ArgumentError（「The source is null or not a valid IBitmapDrawable object」）、Ruffle f442d833
    // が TypeError #2007（core/src/avm2/globals/flash/display/bitmap_data.rs:948 `args.get_object(activation, 0, "source")`）で
    // 食い違うので、未実装にする。
    // 記録（DrawCall）の Source は、元の BitmapData の識別子（DisplayObject の元は 0。識別子は 1 から）。
    [As3PartialStub("縮小する Matrix（mip-mapping）")]
    [As3PartialStub("恒等以外の ColorTransform")]
    [As3PartialStub("NORMAL 以外の blendMode")]
    [As3PartialStub("BitmapData の元の smoothing が true")]
    [As3PartialStub("非有限・int32 の範囲外の clipRect の値、行列のある描画の負の幅・高さの clipRect")]
    [As3PartialStub("同じ画像への描画・先の画像を表示する Bitmap を含む元")]
    [As3PartialStub("別の環境の画像・表示物")]
    [As3PartialStub("stage.quality が low でないときの、DisplayObject の元と、回転・傾きのある画像・辺が整数の px に乗らない画像")]
    [As3PartialStub("文字のある TextField を含む DisplayObject の元")]
    [As3PartialStub("null の source（Reference は ArgumentError、Ruffle は TypeError #2007）")]
    public void draw(IBitmapDrawable source, Matrix? matrix = null, ColorTransform? colorTransform = null,
        string? blendMode = null, Rectangle? clipRect = null, bool smoothing = false)
    {
        if (source is null) throw new AsNotImplementedException("null の source の draw は対象外です。");
        if (colorTransform != null && colorTransform.Snapshot() != new ColorTransform().Snapshot())
            throw new AsNotImplementedException("恒等以外のColorTransformは対象外です。");
        if (blendMode is not (null or BlendMode.NORMAL)) throw new AsNotImplementedException($"対象外のblendModeです: {blendMode}");
        var transform = matrix is null ? RenderMatrix.Identity : RenderMatrix.FromAs3(matrix);
        PixelRegion? clip = clipRect is null ? null : ClipRegion(clipRect);
        switch (source)
        {
            case BitmapData bitmap:
                if (smoothing) throw new AsNotImplementedException("smoothing=trueは対象外です。");
                if (ReferenceEquals(bitmap, this)) throw new AsNotImplementedException("同一画像へのdrawは対象外です。");
                if (bitmap.__as3_environment != __as3_environment) throw new AsNotImplementedException("別環境の画像からのdrawは対象外です。");
                if (transform is { A: 1, B: 0, C: 0, D: 1 }) DrawTranslated(bitmap, transform, clip);
                else DisplayComposition.DrawBitmapData(this, bitmap, transform, clip);
                break;
            case DisplayObject displayObject:
                if (displayObject.__as3_environment != __as3_environment) throw new AsNotImplementedException("別環境の表示物からのdrawは対象外です。");
                DisplayComposition.DrawDisplayObject(this, displayObject, transform, clip);
                break;
        }
        __as3_environment.Record(new DrawCall(Id, (source as BitmapData)?.Id ?? 0, matrix?.Snapshot(), colorTransform?.Snapshot(), blendMode,
            clipRect?.Snapshot(), smoothing));
    }

    // clipRect の偶数丸め（avm2 display_object.rs:919-939。twips へ ×20 するので、その範囲に収まる値だけ）。
    private static PixelRegion ClipRegion(Rectangle clipRect)
    {
        var region = PixelRect(clipRect);
        var (x, y, xMax, yMax) = region;
        const int limit = int.MaxValue / 20;
        if (Math.Abs((long)x) > limit || Math.Abs((long)y) > limit || Math.Abs((long)xMax) > limit || Math.Abs((long)yMax) > limit)
            throw new AsNotImplementedException($"twips の範囲外の clipRect です: {x},{y},{xMax},{yMax}");
        return region;
    }

    // operations.rs:1397-1460（a・b・c・d が 1・0・0・1）: 平行移動は px の floor、clip は x・y の floor と幅・高さの ceil（偶数丸めの整数なので
    // そのまま）で、先の全体と元の全体と clip を交わらせ、元が透過なら合成する。
    private void DrawTranslated(BitmapData source, RenderMatrix transform, PixelRegion? clip)
    {
        long tx = (long)Math.Floor(transform.Tx / 20.0), ty = (long)Math.Floor(transform.Ty / 20.0);
        var (cx, cy, cw, ch) = clip is { } c ? (c.XMin, c.YMin, (long)c.XMax - c.XMin, (long)c.YMax - c.YMin) : (0, 0, width, height);
        var (destRegion, sourceRegion) = BitmapPixels.ClampWithIntersection(width, height, (cx, cy), source.width, source.height, (cx - tx, cy - ty), (cw, ch));
        BitmapPixels.CopyOnCpu(Surface, source.Surface, sourceRegion, destRegion, blend: source.Transparent);
    }

    // ARGB（非乗算）。範囲外は0。不透明画像は格納値そのまま（α=255）。透過画像は非乗算へ戻す（operations.rs:93-103 get_pixel32）。
    // 中間αは部分の印（原作の通る値で当たらないので、getPixel の表〔ToUnmultipliedAlpha〕を使う形は後へ回す。plan「真エンディング」§6）。
    // α=0 の画素の格納値は 0 なので 0。
    [As3PartialStub("中間α（1〜254）の画素の読戻し")]
    public uint getPixel32(int x, int y)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return 0;
        uint stored = _stored[y * width + x];
        if (stored >> 24 is not (0 or 255)) throw new AsNotImplementedException($"中間α({stored >> 24})の読戻しは対象外です。");
        return stored;
    }

    // RGB を書き、画素のαは保つ（ActionScript 3.0 Reference の setPixel: 「The current alpha channel value of the image pixel is
    // preserved, and the value of the RGB color parameter is treated as an unmultiplied color value」）。範囲外は何もしない。
    // 透過画像は、今のαで乗算して格納する（operations.rs:105-127 set_pixel → to_premultiplied_alpha）。不透明画像は α=255 と色。
    // 座標は u32 で受ける（bitmap_data.rs:431-453）ので、負の座標は範囲外。
    // 描画要求の記録（FlashRecord）は足していない（記録は検証ホスト〔Probe〕が照合に使う3つの操作だけ）。
    public void setPixel(int x, int y, uint color)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return;
        int index = y * width + x;
        _stored[index] = Store((Transparent ? _stored[index] & 0xFF000000 : 0xFF000000) | (color & 0xFFFFFF), Transparent);
    }

    // 同じ格納値でつながる領域（上下左右）を塗る（operations.rs:139-185 flood_fill）。範囲外の始点と、始点の格納値が塗り色の
    // 格納値と同じときは何もしない。色は透過画像なら乗算して格納する。
    public void floodFill(int x, int y, uint color)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return;
        uint expected = _stored[y * width + x];
        uint replacement = Store(color, Transparent);
        if (expected == replacement) return;
        var pending = new Stack<(int X, int Y)>();
        pending.Push((x, y));
        while (pending.TryPop(out var at))
        {
            if (_stored[at.Y * width + at.X] != expected) continue;
            _stored[at.Y * width + at.X] = replacement;
            if (at.X > 0) pending.Push((at.X - 1, at.Y));
            if (at.Y > 0) pending.Push((at.X, at.Y - 1));
            if (at.X < width - 1) pending.Push((at.X + 1, at.Y));
            if (at.Y < height - 1) pending.Push((at.X, at.Y + 1));
        }
    }

    // lock・unlock は、この画像を表示している Bitmap の再描画を遅らせるだけで、画素の読み書きには影響しない
    // （ActionScript 3.0 Reference の lock。Ruffle bitmap_data.rs:748-774 も何もしない）。
    public void @lock() { }
    public void unlock(Rectangle? changeRect = null) { }

    // operations.rs:958-1043 merge（引数は avm2 bitmap_data.rs:1547-1599）。矩形は round_to_even、置き場所は ToInt32、乗数は int へ読み
    // （get_i32。宣言は uint なので 2^31 以上は負）0〜256 へ切り詰める（:1013-1016）。先の全体と元の全体を clamp_with_intersection で
    // 交わらせ（:971-983。空なら何もしない）、各画素の元・先の格納値を非乗算へ戻し（to_un_multiplied_alpha。検査の後は α 0 か 255 だけで、
    // 表の係数 0・65408 により α 0 は 0、α 255 は格納値のまま）、各成分（α も）を (元 × 乗数 + 先 × (256 − 乗数)) ÷ 256 の整数の割り算
    // （切り捨て。:1018-1029）にして、先の透過で格納する（:1031-1037 → Store）。記録（Records）にも記録の口にも渡さない（setPixel・threshold と同じ）。
    // 切り捨ては、Ruffle のテスト tests/tests/swfs/avm1/bitmap_data_thorough/merge の output.txt（Ruffle の CONTRIBUTING.md の定めで Flash Player
    // の出力）の 80 件と全部合う（偶数丸めは 40 件、四捨五入は 42 件外れる。AVM2 の Flash の観測は無い）。
    // 元が先と同じ画像でも、交わった後の元と先の範囲が重ならなければ、読む画素は書く前の値（原作 EndingImage.as:1365 の形）。重なる形は、Ruffle は
    // その場で行優先に読み書きするが Flash の順が分からず、原作に無いので部分の印。中間αの読戻しは getPixel32 と同じく部分の印（読む画素だけを見る）。
    // 検査は書く前に全部する（止まった呼出しは画素を変えない）。順は copyPixels に合わせる: 矩形 → 置き場所 → 別の環境 → 範囲 → 重なり → 中間α。
    [As3PartialStub("中間α（1〜254）の画素の読戻し")]
    [As3PartialStub("元が先と同じ画像で、元と先の範囲が重なる")]
    [As3PartialStub("別の環境の画像")]
    [As3PartialStub("非有限・int32 の範囲外の矩形の値")]
    public void merge(BitmapData sourceBitmapData, Rectangle sourceRect, Point destPoint, uint redMultiplier, uint greenMultiplier,
        uint blueMultiplier, uint alphaMultiplier)
    {
        var (sx, sy, sxMax, syMax) = PixelRect(sourceRect);
        int dx = AsNumber.ToInt32(destPoint.x), dy = AsNumber.ToInt32(destPoint.y);
        if (sourceBitmapData.__as3_environment != __as3_environment) throw new AsNotImplementedException("別環境の画像からのmergeは対象外です。");
        var (destRegion, sourceRegion) = BitmapPixels.ClampWithIntersection(width, height, (dx, dy), sourceBitmapData.width, sourceBitmapData.height,
            (sx, sy), ((long)sxMax - sx, (long)syMax - sy));
        if (destRegion.Width == 0 || destRegion.Height == 0) return;
        if (ReferenceEquals(sourceBitmapData, this) && destRegion.XMin < sourceRegion.XMax && sourceRegion.XMin < destRegion.XMax
            && destRegion.YMin < sourceRegion.YMax && sourceRegion.YMin < destRegion.YMax)
            throw new AsNotImplementedException("同一画像内で範囲の重なるmergeは対象外です。");
        sourceBitmapData.ThrowOnIntermediateAlpha(sourceRegion);
        ThrowOnIntermediateAlpha(destRegion);
        uint r = Multiplier(redMultiplier), g = Multiplier(greenMultiplier), b = Multiplier(blueMultiplier), a = Multiplier(alphaMultiplier);
        for (int y = 0; y < destRegion.Height; y++)
            for (int x = 0; x < destRegion.Width; x++)
            {
                uint source = Unmultiplied(sourceBitmapData._stored[(sourceRegion.YMin + y) * sourceBitmapData.width + sourceRegion.XMin + x]);
                int index = (destRegion.YMin + y) * width + destRegion.XMin + x;
                uint dest = Unmultiplied(_stored[index]);
                uint Mix(int shift, uint multiplier) => (Channel(source, shift) * multiplier + Channel(dest, shift) * (256 - multiplier)) / 256;
                _stored[index] = Store(Mix(24, a) << 24 | Mix(16, r) << 16 | Mix(8, g) << 8 | Mix(0, b), Transparent);
            }

        static uint Multiplier(uint value) => (uint)Math.Clamp(unchecked((int)value), 0, 256);
        // α 0 か 255 の格納値の非乗算: α 0 は色も 0（表の係数 0）、α 255 は格納値のまま（係数 65408）。
        static uint Unmultiplied(uint stored) => stored >> 24 == 0 ? 0 : stored;
    }

    // 範囲の中に中間α（1〜254）の画素があれば止める（merge の読戻し。getPixel32 と同じく部分の印）。
    private void ThrowOnIntermediateAlpha(PixelRegion region)
    {
        for (int y = region.YMin; y < region.YMax; y++)
            for (int x = region.XMin; x < region.XMax; x++)
            {
                uint alpha = _stored[y * width + x] >> 24;
                if (alpha is not (0 or 255)) throw new AsNotImplementedException($"中間α({alpha})の読戻しは対象外です。");
            }
    }

    // operations.rs:533-625 threshold（引数は avm2 bitmap_data.rs:1361-1420）。元と先の範囲を交わらせ、元の格納値（乗算済みの ARGB）& mask を
    // threshold & mask と比べ、合えば color を透過として乗算した値を置いて数え（不透明な先にも中間αが入る。Ruffle の注記「Yay flash」）、
    // 合わなければ copySource のときだけ元の格納値を置く。元が先と同じ画像なら、書いた後の値を読む。戻りは置いた数。
    [As3PartialStub("6 つの演算子（== != < <= > >=）でない operation")]
    [As3PartialStub("別の環境の画像")]
    [As3PartialStub("非有限・int32 の範囲外の矩形の値")]
    public uint threshold(BitmapData sourceBitmapData, Rectangle sourceRect, Point destPoint, string operation, uint threshold,
        uint color = 0, uint mask = 0xFFFFFFFF, bool copySource = false)
    {
        int dx = AsNumber.ToInt32(destPoint.x), dy = AsNumber.ToInt32(destPoint.y);
        Func<uint, uint, bool> matches = operation switch
        {
            "==" => (value, limit) => value == limit,
            "!=" => (value, limit) => value != limit,
            "<" => (value, limit) => value < limit,
            "<=" => (value, limit) => value <= limit,
            ">" => (value, limit) => value > limit,
            ">=" => (value, limit) => value >= limit,
            // Ruffle は ArgumentError #2005（avm2 bitmap_data.rs:1390-1394。「It's wrong but this is what Flash says」）。原作は "==" だけ。
            _ => throw new AsNotImplementedException($"threshold の operation: {operation}"),
        };
        var (sx, sy, sxMax, syMax) = PixelRect(sourceRect);
        if (sourceBitmapData.__as3_environment != __as3_environment) throw new AsNotImplementedException("別環境の画像からのthresholdは対象外です。");
        uint maskedThreshold = threshold & mask;
        uint replacement = Store(color, transparent: true);
        var (destRegion, sourceRegion) = BitmapPixels.ClampWithIntersection(width, height, (dx, dy), sourceBitmapData.width, sourceBitmapData.height,
            (sx, sy), ((long)sxMax - sx, (long)syMax - sy));
        uint count = 0;
        for (int y = 0; y < destRegion.Height; y++)
            for (int x = 0; x < destRegion.Width; x++)
            {
                uint sourceColor = sourceBitmapData._stored[(sourceRegion.YMin + y) * sourceBitmapData.width + sourceRegion.XMin + x];
                int index = (destRegion.YMin + y) * width + destRegion.XMin + x;
                if (matches(sourceColor & mask, maskedThreshold))
                {
                    count++;
                    _stored[index] = replacement;
                }
                else if (copySource) _stored[index] = sourceColor;
            }
        return count;
    }

    // ホスト・テスト用: 格納値（透過画像は乗算済みARGB、不透明画像はα=255のARGB）。
    [As3Hidden]
    public uint ReadStored(int x, int y) =>
        x < 0 || y < 0 || x >= width || y >= height ? throw new ArgumentOutOfRangeException(nameof(x), $"({x},{y})") : _stored[y * width + x];

    // ホスト・テスト用: UTF-8 "{width}x{height}:{透過1/0}:" に各格納値のbig-endian 4byteを続けたSHA256。
    [As3Hidden]
    public string Fingerprint()
    {
        var bytes = new List<byte>(Encoding.UTF8.GetBytes($"{width}x{height}:{(Transparent ? 1 : 0)}:"));
        foreach (uint pixel in _stored) bytes.AddRange(new[] { (byte)(pixel >> 24), (byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel });
        return Convert.ToHexString(SHA256.HashData(bytes.ToArray())).ToLowerInvariant();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Channel(uint argb, int shift) => (argb >> shift) & 0xFF;

    // Ruffle bitmap_data.rs:98-110 to_premultiplied_alpha: 透過なら α はそのまま、各成分 (c × α + 127) ÷ 255（整数の割り算）。不透明なら
    // α = 255 で色はそのまま（(c × 255 + 127) ÷ 255 = c）。Ruffle 自身が「This has some accuracy issues with some alpha values」と注記する
    // 式で、Flash Player の観測では確かめていない（観測の一覧 #11）。
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Store(uint argb, bool transparent)
    {
        uint alpha = transparent ? argb >> 24 : 255;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        uint Premultiply(int shift) => (Channel(argb, shift) * alpha + 127) / 255;
        return alpha << 24 | Premultiply(16) << 16 | Premultiply(8) << 8 | Premultiply(0);
    }

    // Ruffle bitmap_data.rs:112-152 to_un_multiplied_alpha: 格納値の各成分を (c × 係数[α] + 0x8000) >> 16（as u8）で非乗算へ戻す（α はそのまま）。
    // 係数は α 0 が 0（色は 0）、α 255 が 65408（全部の成分で恒等）。中間αは Flash Player の出力と合う（設計 §4.4 の getPixel の行）。
    private static uint ToUnmultipliedAlpha(uint stored)
    {
        uint factor = FlashPremulFactor[stored >> 24];
        uint Unmultiply(int shift) => ((Channel(stored, shift) * factor + 0x8000) >> 16) & 0xFF;
        return stored & 0xFF000000 | Unmultiply(16) << 16 | Unmultiply(8) << 8 | Unmultiply(0);
    }

    // 非乗算の係数の表（添字は α）。Ruffle の commit f442d8336a0980c4c53a20e1531f04014590fe9a の core/src/bitmap/bitmap_data.rs:118-142
    // FLASH_PREMUL_FACTOR の写し。Ruffle の注: Flash の結果に合わせて、α ごとに総当たりで作った表（生成の原典
    // https://gist.github.com/pdewacht/614b428cd42c2052dc0fd292516c9f9f）。簡単な式で表せないので写す。
    // 許諾: Ruffle は MIT と Apache-2.0 の二重の許諾（どちらかを選べる。Ruffle の LICENSE.md:3-8）。この写しは MIT を選び、同じ commit の
    // LICENSE.md の MIT の節（:12-37）の著作権者の表示と許諾の本文を、そのまま次に写す:
    //   Copyright (c) 2018-2022 Ruffle LLC <ruffle@ruffle.rs> and Ruffle contributors
    //                           (https://github.com/ruffle-rs/ruffle/graphs/contributors)
    //
    //   Permission is hereby granted, free of charge, to any
    //   person obtaining a copy of this software and associated
    //   documentation files (the "Software"), to deal in the
    //   Software without restriction, including without
    //   limitation the rights to use, copy, modify, merge,
    //   publish, distribute, sublicense, and/or sell copies of
    //   the Software, and to permit persons to whom the Software
    //   is furnished to do so, subject to the following
    //   conditions:
    //
    //   The above copyright notice and this permission notice
    //   shall be included in all copies or substantial portions
    //   of the Software.
    //
    //   THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF
    //   ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED
    //   TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A
    //   PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT
    //   SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
    //   CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
    //   OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR
    //   IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
    //   DEALINGS IN THE SOFTWARE.
    private static readonly uint[] FlashPremulFactor =
    [
        0, 16678912, 8339456, 5559638, 4169728, 3335783, 2779819, 2386603, 2086230, 1855488,
        1667892, 1518251, 1391151, 1285234, 1193302, 1111928, 1043895, 981113, 927744, 879275,
        834621, 795535, 759126, 726358, 695839, 668183, 642538, 618737, 596651, 576171,
        555964, 538706, 522104, 506319, 490557, 477321, 464038, 451353, 439544, 428244,
        417582, 407500, 397768, 388535, 379630, 371117, 363179, 355235, 348050, 340965,
        334052, 327038, 321269, 315077, 309159, 303586, 298189, 293092, 287981, 283080,
        278251, 273892, 269268, 265179, 261087, 256971, 253160, 249322, 245508, 242164,
        238575, 235245, 231859, 228848, 225785, 222712, 219616, 216827, 213985, 211432,
        208835, 206075, 203750, 201196, 198895, 196223, 194301, 191987, 189686, 187636,
        185559, 183426, 181453, 179444, 177638, 175855, 174054, 171948, 170489, 168695,
        166889, 165365, 163519, 162045, 160508, 158970, 157429, 156150, 154610, 153081,
        151803, 150511, 148986, 147709, 146420, 145116, 143868, 142586, 141545, 140277,
        139194, 137957, 136954, 135676, 134652, 133621, 132604, 131577, 130552, 129527,
        128508, 127476, 126451, 125432, 124670, 123645, 122818, 121847, 121082, 120060,
        119288, 118263, 117502, 116720, 115967, 115195, 114424, 113655, 112893, 112125,
        111356, 110563, 109811, 109048, 108287, 107766, 107004, 106236, 105724, 104953,
        104434, 103676, 102904, 102375, 101879, 101119, 100604, 99834, 99321, 98813,
        98112, 97533, 97019, 96509, 95994, 95486, 94713, 94185, 93689, 93179,
        92667, 92149, 91643, 91129, 90621, 90068, 89597, 89342, 88829, 88318,
        87804, 87294, 87034, 86523, 85994, 85499, 85245, 84732, 84222, 83956,
        83450, 82937, 82685, 82173, 81840, 81405, 80889, 80638, 80127, 79862,
        79354, 79103, 78590, 78332, 78077, 77565, 77308, 76795, 76541, 76284,
        75766, 75518, 75262, 74748, 74493, 74238, 73691, 73470, 73214, 72959,
        72447, 72189, 71935, 71671, 71166, 70911, 70651, 70399, 70140, 69886,
        69615, 69116, 68861, 68603, 68350, 68093, 67839, 67576, 67326, 67070,
        66813, 66556, 66302, 66046, 65791, 65408,
    ];

    // bitmap_data.rs:164-175 blend_over（先 = target、元 = source。どちらも乗算済み）。opaque なら α を 255 にする（copy_on_cpu.rs:72-75）。
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint BlendOver(uint target, uint source, bool opaque)
    {
        uint inverse = 256 - (source >> 24);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        uint Blend(int shift) => Channel(source, shift) + ((Channel(target, shift) * inverse) >> 8);
        return (opaque ? 255 : Blend(24)) << 24 | Blend(16) << 16 | Blend(8) << 8 | Blend(0);
    }

    private static PixelRegion PixelRect(Rectangle rect) =>
        new(RoundToEven(rect.x), RoundToEven(rect.y), RoundToEven(rect.x + rect.width), RoundToEven(rect.y + rect.height));

    // Ruffle core/src/ecma_conversions.rs:64-72 round_to_even。範囲外の i32::MIN 置換は採らず失敗させる。
    private static int RoundToEven(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.ToEven);
        if (!double.IsFinite(rounded) || rounded < int.MinValue || rounded > int.MaxValue)
            throw new AsNotImplementedException($"矩形の値が非有限またはint32範囲外です: {value}");
        return (int)rounded;
    }
}

// 画素の面: 格納値の列（行優先。透過なら乗算済みの ARGB、不透明なら α = 255 の ARGB）・寸法・透過。BitmapData の中身（BitmapData.Surface。
// 列はその画像の物）と、描画の記録の口の側が写した画素（Host の補間）を、同じ画素の手順（BitmapPixels）で描く。
public readonly record struct PixelSurface(uint[] Pixels, int Width, int Height, bool Transparent);

// 画素の矩形（半開区間）。copyPixels・fillRect の解決した矩形（round_to_even の後。範囲の外へ出ることも、copyPixels では幅・高さが負のことも
// ある）と、clamp_with_intersection の結果。
public readonly record struct PixelRegion(int XMin, int YMin, int XMax, int YMax)
{
    public int Width => XMax - XMin;
    public int Height => YMax - YMin;
}

// copyPixels・fillRect の画素の手順（設計 §4.4）。引数は解決した値で、描画の記録の口（IFlashDrawRecorder）が受ける値と同じ。BitmapData はこれを
// 通し、Host の補間は写した画素で同じ関数を呼んで描き直す（plan「GodotHost の 60fps 表示」§2 の 5。置き場所を変えなければ同じ画素）。検査
// （同じ画像・別の環境・負の幅の fillRect・非有限の値）は呼び手（BitmapData）がする。元・alpha の面は先の面と別の列であること。
// JIT への指示（plan「画素の関数の温まりの遅れ」§1）: 起動の直後の JIT の山で段階的なコンパイルの最適化し直しが遅れ、最適化なしのコードで
// 画素を描いて 1 Tick が重くなっていた。1 画素ごとのループ（FillRect・CopyWithAlphaSource・CopyOnCpu・BlendRow）は最初から最適化し、
// 1 画素ごとに呼ぶ小さい関数（BitmapData.Channel・Store・BlendOver と中のローカル関数、Unmultiply）は呼び元へ入れる。
public static class BitmapPixels
{
    // copyPixels（Ruffle operations.rs:1044-1081）。alpha が null なら通常の形: 先の全体と元の全体と元の矩形の大きさを交わらせて、copy_on_cpu の
    // 合成の条件は `(元透過 && !先透過) || mergeAlpha`（copy_on_cpu.rs:15-18 が不透明元の合成を止める）。alpha の画像が元と同じ画像で原点が元の
    // 矩形の左上の形（:1093-1105）は、呼び手が null にする。
    public static void CopyPixels(PixelSurface target, PixelSurface source, PixelRegion sourceRect, int destX, int destY,
        PixelSurface? alpha, int alphaX, int alphaY, bool mergeAlpha)
    {
        if (alpha is { } alphaSurface)
            CopyWithAlphaSource(target, source, sourceRect.XMin, sourceRect.YMin, sourceRect.Width, sourceRect.Height, destX, destY, alphaSurface,
                alphaX, alphaY, mergeAlpha);
        else
        {
            var (destRegion, sourceRegion) = ClampWithIntersection(target.Width, target.Height, (destX, destY), source.Width, source.Height,
                (sourceRect.XMin, sourceRect.YMin), ((long)sourceRect.XMax - sourceRect.XMin, (long)sourceRect.YMax - sourceRect.YMin));
            CopyOnCpu(target, source, sourceRegion, destRegion, source.Transparent && !target.Transparent || mergeAlpha);
        }
    }

    // fillRect（operations.rs:32-69 fill_rect）: 色を先の透過で格納値にして（設計 §4.4 の中間αの格納）、先の範囲の中を塗る。
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void FillRect(PixelSurface target, PixelRegion rect, uint color)
    {
        uint value = BitmapData.Store(color, target.Transparent);
        for (int row = Math.Max(rect.YMin, 0); row < Math.Min(rect.YMax, target.Height); row++)
            for (int column = Math.Max(rect.XMin, 0); column < Math.Min(rect.XMax, target.Width); column++)
                target.Pixels[row * target.Width + column] = value;
    }

    // operations.rs:1083-1232 copy_pixels_with_alpha_source の画素の手順（設計 §4.4）。元の矩形の各画素を、先・元・alpha の画像の
    // 範囲外は飛ばして、alpha の画像の α で乗算し直してから、mergeAlpha か不透明な先なら blend_over で合成する（α を 255 にしない）。
    // 求め方: 飛ばさない画素は、矩形の中の列と行の範囲（先・元と、透過の alpha の画像の範囲の交わり。不透明な alpha の画像は読まないので入れない）
    // なので、ループの前に 1 回で決める。非乗算へ戻す値は表（Unmultiplied）から引く。
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void CopyWithAlphaSource(PixelSurface target, PixelSurface source, int sx, int sy, long sourceWidth, long sourceHeight, int dx, int dy,
        PixelSurface alpha, int ax, int ay, bool mergeAlpha)
    {
        long columnFrom = Math.Max(Math.Max(0, -(long)sx), -(long)dx), columnTo = Math.Min(Math.Min(sourceWidth, (long)source.Width - sx), (long)target.Width - dx);
        long rowFrom = Math.Max(Math.Max(0, -(long)sy), -(long)dy), rowTo = Math.Min(Math.Min(sourceHeight, (long)source.Height - sy), (long)target.Height - dy);
        if (alpha.Transparent)
        {
            (columnFrom, columnTo) = (Math.Max(columnFrom, -(long)ax), Math.Min(columnTo, (long)alpha.Width - ax));
            (rowFrom, rowTo) = (Math.Max(rowFrom, -(long)ay), Math.Min(rowTo, (long)alpha.Height - ay));
        }
        // 列の範囲が空なら、どの行も書かない（負の長さの行は切り出せない）。
        if (columnFrom >= columnTo) return;
        int count = (int)(columnTo - columnFrom);
        bool blend = mergeAlpha || !target.Transparent;
        for (long row = rowFrom; row < rowTo; row++)
        {
            var sourceRow = source.Pixels.AsSpan((int)((sy + row) * source.Width + sx + columnFrom), count);
            var targetRow = target.Pixels.AsSpan((int)((dy + row) * target.Width + dx + columnFrom), count);
            var alphaRow = alpha.Transparent ? alpha.Pixels.AsSpan((int)((ay + row) * alpha.Width + ax + columnFrom), count) : default;
            for (int i = 0; i < count; i++)
            {
                uint sourceColor = sourceRow[i];
                uint sourceAlpha = sourceColor >> 24;
                uint finalAlpha;
                if (alpha.Transparent)
                {
                    uint a = alphaRow[i] >> 24;
                    finalAlpha = !source.Transparent ? a : a == 255 ? sourceAlpha : (a * sourceAlpha) >> 8;
                }
                else finalAlpha = source.Transparent ? sourceAlpha : 255;
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                uint Unmultiply(int shift) => Unmultiplied[sourceAlpha << 8 | BitmapData.Channel(sourceColor, shift)];
                uint intermediate = BitmapData.Store(finalAlpha << 24 | Unmultiply(16) << 16 | Unmultiply(8) << 8 | Unmultiply(0), transparent: true);
                targetRow[i] = blend ? BitmapData.BlendOver(targetRow[i], intermediate, opaque: false) : intermediate;
            }
        }
    }

    // 非乗算へ戻す値の表（添字は α << 8 | 成分）: (c ÷ (α ÷ 255)).round() as u8（Rust の round は 0.5 を 0 から遠い方へ、as u8 は NaN を 0、範囲外を端へ）。
    private static readonly byte[] Unmultiplied = BuildUnmultiplied();

    private static byte[] BuildUnmultiplied()
    {
        var table = new byte[256 * 256];
        for (int alpha = 0; alpha < 256; alpha++)
        {
            double factor = alpha / 255.0;
            for (int channel = 0; channel < 256; channel++)
            {
                double value = channel / factor;
                table[alpha << 8 | channel] = double.IsNaN(value) ? (byte)0 : (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
            }
        }
        return table;
    }

    // copy_on_cpu.rs:6-93（別の画像どうし）。合成しないなら格納値の複写、合成するなら blend_over（先が不透明なら α を 255）。
    // 不透明な元は合成しない（α = 255 で結果が複写と同じ。:15-18）。透過の元を合成せずに不透明な先へ写す枝（:54-63）は、呼び手
    // （copyPixels・draw）の条件では通らない。範囲は ClampWithIntersection の結果（両方の面の中。空なら幅も高さも 0）。
    // 求め方: 行ごとに、複写か行の合成（BlendRow）。元は先と別の列（頭のコメント）なので、重なりの順は関わらない。
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void CopyOnCpu(PixelSurface target, PixelSurface source, PixelRegion sourceRegion, PixelRegion destRegion, bool blend)
    {
        blend &= source.Transparent;
        int width = destRegion.Width;
        for (int y = 0; y < destRegion.Height; y++)
        {
            var sourceRow = source.Pixels.AsSpan((sourceRegion.YMin + y) * source.Width + sourceRegion.XMin, width);
            var targetRow = target.Pixels.AsSpan((destRegion.YMin + y) * target.Width + destRegion.XMin, width);
            if (blend) BlendRow(targetRow, sourceRow, opaque: !target.Transparent);
            else sourceRow.CopyTo(targetRow);
        }
    }

    // 行の合成: 先の行へ、同じ長さの元の行を blend_over で重ねる（opaque なら α を 255）。元の画素で分ける（結果は BlendOver と同じ）: 格納値が 0 なら
    // inverse = 256 で各成分は (先 × 256) >> 8 = 先なので、先のまま（opaque なら α だけ 255）。α が 255 なら inverse = 1 で (先 × 1) >> 8 = 0 なので、
    // 元の格納値。
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void BlendRow(Span<uint> target, ReadOnlySpan<uint> source, bool opaque)
    {
        for (int x = 0; x < source.Length; x++)
        {
            uint color = source[x];
            if (color == 0)
            {
                if (opaque) target[x] |= 0xFF000000;
            }
            else if (color >> 24 == 255) target[x] = color;
            else target[x] = BitmapData.BlendOver(target[x], color, opaque);
        }
    }

    // Ruffle render/src/bitmap.rs:619-674 clamp_with_intersection（self は先の全体、other は元の全体）。両方を自分の点の座標へ移して交わらせ、
    // さらに (0, 0, size) と交わらせて戻す。空なら両方とも空。Host の補間は、alpha の画像の無い copyPixels が先へ実際に書く範囲（Dest）で区切りを決める。
    public static (PixelRegion Dest, PixelRegion Source) ClampWithIntersection(int destWidth, int destHeight, (long X, long Y) destPoint,
        int sourceWidth, int sourceHeight, (long X, long Y) sourcePoint, (long Width, long Height) size)
    {
        static (long, long, long, long) Intersect((long X0, long Y0, long X1, long Y1) r1, (long X0, long Y0, long X1, long Y1) r2)
        {
            long x0 = Math.Max(Math.Min(r1.X0, r1.X1), Math.Min(r2.X0, r2.X1)), y0 = Math.Max(Math.Min(r1.Y0, r1.Y1), Math.Min(r2.Y0, r2.Y1));
            long x1 = Math.Min(r1.X1, r2.X1), y1 = Math.Min(r1.Y1, r2.Y1);
            return (Math.Min(x0, x1), Math.Min(y0, y1), x1, y1);
        }
        var (x0, y0, x1, y1) = Intersect(Intersect((-destPoint.X, -destPoint.Y, destWidth - destPoint.X, destHeight - destPoint.Y),
            (-sourcePoint.X, -sourcePoint.Y, sourceWidth - sourcePoint.X, sourceHeight - sourcePoint.Y)), (0, 0, size.Width, size.Height));
        if (x0 == x1 || y0 == y1) return (default, default);
        return (new PixelRegion((int)(x0 + destPoint.X), (int)(y0 + destPoint.Y), (int)(x1 + destPoint.X), (int)(y1 + destPoint.Y)),
            new PixelRegion((int)(x0 + sourcePoint.X), (int)(y0 + sourcePoint.Y), (int)(x1 + sourcePoint.X), (int)(y1 + sourcePoint.Y)));
    }
}

// flash.display.IBitmapDrawable（BitmapData.draw の source の型。ActionScript 3.0 Reference: 「The DisplayObject and BitmapData
// classes implement the IBitmapDrawable interface」）。メンバーを持たない。原作は名前で参照しない（draw の仮引数の型としてだけ要る）。
[As3Package("flash.display")]
public interface IBitmapDrawable;

// flash.display.BlendMode の定数（AIR仕様: NORMAL="normal"）。
[As3Package("flash.display")]
public static class BlendMode
{
    public const string NORMAL = "normal";
}
