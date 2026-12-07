namespace As3Transpiler.Runtime;

// flash.display の表示リストの構造（親子・stage・座標・行列・寸法）と表示リストの合成（DisplayComposition）。当たり判定はホスト（段2・段3）。
// 規則の根拠は ActionScript 3.0 Reference と、補助に Ruffle f442d833（各メンバーのコメント）。描画・scaleX・z・合成の規則は
// Godot での起動の設計 §4.4 の表。
//
// 型が宣言する公開メンバーは AS3 のメンバーだけにする（生成物のクラスが継承するので、AS3 にない公開の名前は生成物の名前と
// 重なりうる）。ホスト・Runtime の内部の口は `__as3_` で始める（AS3 から見えない。Core の AsMembers）。

// x/y はNumberフィールドではなくtwips格納のネイティブプロパティ（補助根拠: Ruffle f442d833
// core/src/avm2/globals/flash/display/display_object.rs:329-339/:360-370 set_x/set_y、:314-323/:345-354 get_x/get_y）。
// z を一度でも書いた物は、以後 x・y・z を f32(v × 20) ÷ 20 で持つ（手書き版が 2026-11-13 に Flash Player 32 で観測した規則。
// Scripts/Core/As3/FlashCoord.cs。設計 §4.4）。
// mouseX/mouseY は stage マウス − 自位置（同 :687-713 → core/src/display_object.rs:1558-1580 local_mouse_position）。
// 親があるときは、根までの親の位置も引く（変換は平行移動だけ。拡大・回転・z のある物は部分の印）。
[As3Package("flash.display")]
public abstract partial class DisplayObject : EventDispatcher, IBitmapDrawable, IAsEnvironmentOwner
{
    private int _xTwips;
    private int _yTwips;

    // z を書いた物（Flash Player の matrix3D を持つ物）の格納。twips の単位の値を f32 へ丸めて持つ（FlashCoord.Store3D）。
    private bool _is3D;
    private double _x3D;
    private double _y3D;
    private double _z3D;

    // 行列の a・b・c・d（Ruffle の Matrix の f32。render/src/matrix.rs:271-282）。scaleX を書くまでは、タイムラインが置いたときの
    // 行列（__as3_placeMatrix。AS3 が作った物は単位行列）のまま。
    private bool _linearWritten;
    private float _a, _b, _c, _d;

    // scaleX の取り込み（Ruffle core/src/display_object.rs:486-520 cache_scale_rotation。最初の読み書きで一度だけ）。
    private bool _scaleRotationCached;
    private double _rotationDegrees;
    private double _scaleXPercent;

    protected DisplayObject(FlashEnvironment environment) => __as3_environment = environment;

    // 構築のときに受け取った環境（plan §3 の契約 6）。生成物が、同じ環境で BitmapData・子を構築するために読む。
    public FlashEnvironment __as3_environment { get; }

    public double x
    {
        get => _is3D ? _x3D / 20 : Twips.ToPixels(_xTwips);
        [As3PartialStub("NaN・無限大・twips が int32 の範囲を超える値の書込み")]
        set
        {
            if (_is3D) _x3D = Store3D(value);
            else _xTwips = Twips.FromPixels(value);
        }
    }

    public double y
    {
        get => _is3D ? _y3D / 20 : Twips.ToPixels(_yTwips);
        [As3PartialStub("NaN・無限大・twips が int32 の範囲を超える値の書込み")]
        set
        {
            if (_is3D) _y3D = Store3D(value);
            else _yTwips = Twips.FromPixels(value);
        }
    }

    // 書く前は 0。書くと、その物は以後 3D の格納になり、z・x・y を f32(v × 20) ÷ 20 で持つ。切り替えで x・y は置き直さない（twips の
    // 整数 k は f32 でも値が変わらない。2^24 以上も double のまま移すので変わらない）。z を 0 へ戻しても 3D のまま（観測の場合 C）。
    // 3D の変換への切り替えは描画しないので持たない（原作の z を書く物は表示リストに載らない。設計 §2）。Ruffle f442d833 は値を持つだけ
    // （core/src/display_object.rs:470-482・avm2 display_object.rs:375-401）。
    public double z
    {
        get => _z3D / 20;
        [As3PartialStub("NaN・無限大・|v × 20| が int32 を超える値の書込み")]
        set
        {
            double stored = Store3D(value);
            if (!_is3D)
            {
                _x3D = _xTwips;
                _y3D = _yTwips;
                _is3D = true;
            }
            _z3D = stored;
        }
    }

    // 手書き版の FlashCoord.Store3D（twips の単位の値を最近接の f32 へ）。NaN・無限大・int32 の twips を超える値は観測していない。
    private static double Store3D(double value)
    {
        double twips = value * 20;
        if (!double.IsFinite(twips) || Math.Abs(twips) > int.MaxValue)
            throw new AsNotImplementedException($"z を書いた物の座標が非有限または int32 の twips の範囲外です: {value}");
        return (float)twips;
    }

    [As3PartialStub("twips の差が int32 の範囲を超える位置")]
    [As3PartialStub("拡大・回転のある物か z を書いた物（自分か親）の局所マウス")]
    public double mouseX => LocalMouse(__as3_environment.StageMouseXTwips, horizontal: true);

    [As3PartialStub("twips の差が int32 の範囲を超える位置")]
    [As3PartialStub("拡大・回転のある物か z を書いた物（自分か親）の局所マウス")]
    public double mouseY => LocalMouse(__as3_environment.StageMouseYTwips, horizontal: false);

    // 親（表示リストに入っていなければ null）。書くのは DisplayObjectContainer だけ。親から外れた物がフォーカスを持っていれば、フォーカスを
    // 落とす（Ruffle f442d833 core/src/display_object.rs:1928-1940 set_parent → interactive.rs:632-637 drop_focus。祖先が外れたときは落とさない）。
    // 原作は入力欄を removeChild で外す（CodeWindow.as:214 ほか）。落とさないと、キーが表示リストの外の欄へ行き、stage のリスナーへ届かない。
    private DisplayObjectContainer? _parent;

    public DisplayObjectContainer? parent
    {
        get => _parent;
        internal set
        {
            if (_parent is not null && value is null && ReferenceEquals(__as3_environment.Stage.focus, this)) __as3_environment.Stage.focus = null;
            _parent = value;
        }
    }

    // 表示リストの根が Stage ならその Stage、そうでなければ null（ActionScript 3.0 Reference の DisplayObject.stage:
    // 「If a display object is not added to the display list, its stage property is set to null」）。Stage 自身は自分を返す。
    public Stage? stage
    {
        get
        {
            DisplayObject root = this;
            while (root.parent is { } up) root = up;
            return root as Stage;
        }
    }

    // 寸法。原作が通るのは、子の無い Sprite の読取り（Scroll_Bar.as:185・Kamaitati.as:63-64）と、AS3 が作った TextField の書込み
    // （CodeWindow.as:107-108 を含む 22 か所）・書いた後の読取り（MesDialog.as:222・:290）だけ（plan の記録の節「Task 2: 幅と高さ」）。
    // 根拠は ActionScript 3.0 Reference の DisplayObject.width・height（「Except for TextField and Video objects, a display object with no
    // content (such as an empty sprite) has a width of 0, even if you try to set width to a different value」）と Ruffle f442d833:
    //   読取り core/src/display_object.rs:1712-1714・:1760-1762（局所の境界の幅）← :1409-1432 bounds_with_transform（自分の中身の境界と
    //          子の境界の和）。中身も子も無い容器の境界は無効の矩形（movie_clip.rs:2665-2671 の unwrap_or_default → swf/src/types/
    //          rectangle.rs:84-89・:183-187）で、行列で写しても無効のまま（render/src/matrix.rs:229-232）、幅は 0（rectangle.rs:41-43）。
    //          Runtime の容器は graphics を持たない（原作は graphics を使わない）。
    //   書込み core/src/avm2/globals/flash/display/display_object.rs:210-225・:105-120（負・NaN は捨てる）→ core/src/display_object.rs:
    //          1720-1756（TextField でない物は、境界から拡大を決める）。
    //   TextField は枠を直接持つ（Text.cs の TextField）。
    // avmplus は表示物を持たない（Flash Player の側）。
    public double width
    {
        [As3PartialStub("子のある DisplayObjectContainer・Bitmap・タイムラインの図形の寸法")]
        [As3PartialStub("拡大・回転のある TextField・z を書いた TextField の寸法")]
        get => ScriptSize(horizontal: true);
        [As3PartialStub("TextField でない物への寸法の書込み（境界から拡大を決める）")]
        [As3PartialStub("負・NaN・twips が int32 の範囲を超える寸法の書込み")]
        set => SetScriptSize(value, horizontal: true);
    }

    public double height
    {
        [As3PartialStub("子のある DisplayObjectContainer・Bitmap・タイムラインの図形の寸法")]
        [As3PartialStub("拡大・回転のある TextField・z を書いた TextField の寸法")]
        get => ScriptSize(horizontal: false);
        [As3PartialStub("TextField でない物への寸法の書込み（境界から拡大を決める）")]
        [As3PartialStub("負・NaN・twips が int32 の範囲を超える寸法の書込み")]
        set => SetScriptSize(value, horizontal: false);
    }

    private protected virtual double ScriptSize(bool horizontal) =>
        throw new AsNotImplementedException("子のある DisplayObjectContainer・Bitmap・タイムラインの図形の寸法");

    private protected virtual void SetScriptSize(double value, bool horizontal) =>
        throw new AsNotImplementedException("TextField でない物への寸法の書込み（境界から拡大を決める）");

    // 原作は読込み画面のバー（Main.as:229-239・:1812 `loading.load_bar.scaleX`）で読み書きする。Ruffle の格納（設計 §4.4）: 行列から
    // 百分率 √(a² + b²) × 100 と回転 atan2(b, a)（度）を一度だけ取り込み、読みは百分率 ÷ 100。書きは百分率 = 値 × 100 を持ち（NaN も）、
    // 行列の a = f32(cos(回転) × 百分率 ÷ 100)・b = f32(sin(回転) × 百分率 ÷ 100)（NaN の値と回転は 0 として行列を作る）。
    // core/src/display_object.rs:560-595 set_scale_x・core/src/types.rs:1-20 Percent・:38-50 Degrees（Rust の to_degrees は × 180/π、
    // to_radians は × (π/180)）。
    public double scaleX
    {
        get
        {
            CacheScaleRotation();
            return _scaleXPercent / 100;
        }
        set
        {
            CacheScaleRotation();
            _scaleXPercent = value * 100;
            double unit = double.IsNaN(_scaleXPercent) ? 0 : _scaleXPercent / 100;
            double radians = _rotationDegrees * (Math.PI / 180.0);
            if (double.IsNaN(radians)) radians = 0;
            var (_, _, c, d) = __as3_linear;
            (_a, _b, _c, _d) = ((float)(Math.Cos(radians) * unit), (float)(Math.Sin(radians) * unit), c, d);
            _linearWritten = true;
        }
    }

    private void CacheScaleRotation()
    {
        if (_scaleRotationCached) return;
        var (a, b, _, _) = __as3_linear;
        _rotationDegrees = Math.Atan2(b, a) * (180.0 / Math.PI);
        _scaleXPercent = Math.Sqrt((double)a * a + (double)b * b) * 100;
        _scaleRotationCached = true;
    }

    // ホスト用: 行列の a・b・c・d（f32）と、z を書いたか。
    public (float A, float B, float C, float D) __as3_linear => _linearWritten
        ? (_a, _b, _c, _d)
        : ((float)__as3_placeMatrix.A, (float)__as3_placeMatrix.B, (float)__as3_placeMatrix.C, (float)__as3_placeMatrix.D);

    public bool __as3_is3D => _is3D;

    // 合成の行列（a・b・c・d は f32、移動は twips）。z を書いた物は合成しない（呼び手が先に確かめる）。
    internal RenderMatrix LocalMatrix
    {
        get
        {
            var (a, b, c, d) = __as3_linear;
            return new RenderMatrix(a, b, c, d, _xTwips, _yTwips);
        }
    }

    // twips の差が int32 を超える値域は対象外（Ruffle の行列乗算の wrapping_add の結果は原作で確認できない）。拡大・回転・z のある物は、
    // 平行移動だけの式で求められないので対象外（原作が局所マウスを読むのは、拡大の無い PlayScreen・TitleScreen ほか）。
    private double LocalMouse(int stageTwips, bool horizontal)
    {
        long difference = stageTwips;
        for (DisplayObject? node = this; node is not null; node = node.parent)
        {
            if (node._is3D || node.__as3_linear != (1f, 0f, 0f, 1f))
                throw new AsNotImplementedException("拡大・回転のある物か z を書いた物の局所マウス");
            difference -= horizontal ? node._xTwips : node._yTwips;
        }
        if (difference < int.MinValue || difference > int.MaxValue)
            throw new AsNotImplementedException($"局所マウスがint32のtwips範囲外です: {difference}");
        return Twips.ToPixels((int)difference);
    }
}

[As3Package("flash.display")]
public abstract class InteractiveObject : DisplayObject
{
    protected InteractiveObject(FlashEnvironment environment) : base(environment) { }

    // 右クリックのメニュー。値を持つだけ（表示はホスト）。原作は Main.as:312 で書くだけ。
    public ContextMenu? contextMenu { get; set; }
}

// 子の列。規則は Ruffle f442d833 core/src/avm2/globals/flash/display/display_object_container.rs:
//   追加の検査 :31-68 validate_add_operation（自分自身 #2024 → 祖先 #2150 → 添字が子の数を超える #2006。この順）
//   削除の検査 :75-91 validate_remove_operation（子でなければ #2025）
//   addChild :163-187（添字 = 子の数）・addChildAt :190-211・removeChild :214-234（戻りは child）
//   挿入     core/src/display_object/container.rs:271-308 insert_at_index（別の親の子なら先にその親から外す）、
//            :984-1004 insert_at_id（同じ親の子なら、その位置へ動かす。添字が末尾を超えるときは末尾）
// added・removed・addedToStage・removedFromStage のイベントは配送しない（原作にそれらのリスナーがない）。
[As3Package("flash.display")]
public abstract partial class DisplayObjectContainer : InteractiveObject
{
    private readonly List<DisplayObject> _children = new();

    protected DisplayObjectContainer(FlashEnvironment environment) : base(environment) { }

    // ホスト用: 子の列（奥から手前）。
    public IReadOnlyList<DisplayObject> __as3_children => _children;

    // 子の無い容器の寸法は 0（行列・z によらない。DisplayObject.width のコメント）。
    private protected override double ScriptSize(bool horizontal) => _children.Count == 0 ? 0 : base.ScriptSize(horizontal);

    [As3PartialStub("Stage を子にする追加（IllegalOperationError #3783）")]
    public DisplayObject addChild(DisplayObject child) => Insert(child, _children.Count);

    [As3PartialStub("Stage を子にする追加（IllegalOperationError #3783）")]
    public DisplayObject addChildAt(DisplayObject child, int index) => Insert(child, index);

    public DisplayObject removeChild(DisplayObject child)
    {
        if (child is null) throw new AsTypeError("Error #2007: Parameter child must be non-null.", 2007);
        if (!_children.Contains(child))
            throw new AsArgumentError("Error #2025: The supplied DisplayObject must be a child of the caller.", 2025);
        DetachChild(child);
        return child;
    }

    private DisplayObject Insert(DisplayObject child, int index)
    {
        if (child is null) throw new AsTypeError("Error #2007: Parameter child must be non-null.", 2007);
        // Flash Player は IllegalOperationError #3783 にする（同 :41-43）。その型は原作にないので Runtime に置いていない。
        if (child is Stage) throw new AsNotImplementedException("Stage を子にする addChild（IllegalOperationError #3783）");
        if (ReferenceEquals(child, this))
            throw new AsArgumentError("Error #2024: An object cannot be added as a child of itself.", 2024);
        for (DisplayObject? ancestor = this; ancestor is not null; ancestor = ancestor.parent)
            if (ReferenceEquals(ancestor, child))
                throw new AsArgumentError("Error #2150: An object cannot be added as a child to one of it's children (or children's children, etc.).", 2150);
        if (index < 0 || index > _children.Count)
            throw new AsRangeError("Error #2006: The supplied index is out of bounds.", 2006);
        // 同じ親の子なら、その位置へ動かす（深さの表からは外さない）。別の親の子なら、先にその親から外す（DetachChild）。どちらも AS3 が置いた
        // 物になる（Ruffle core/src/avm2/globals/flash/display/display_object_container.rs:104-114 add_child_to_displaylist は、どの追加でも
        // placed_by_avm2_script を立てる。タイムラインが外しても表示に残り、名前の付いた子のプロパティを null にしない）。
        if (child.parent is { } oldParent)
        {
            if (ReferenceEquals(oldParent, this)) _children.Remove(child);
            else oldParent.DetachChild(child);
        }
        child.PlacedByScript = true;
        child.parent = this;
        _children.Insert(Math.Min(index, _children.Count), child);
        return child;
    }
}

// flash.display.Stage。環境に1つ（FlashEnvironment.Stage）。AS3 から構築できない。
[As3Package("flash.display")]
public sealed partial class Stage : DisplayObjectContainer
{
    private string _quality = "high";

    internal Stage(FlashEnvironment environment) : base(environment) { }

    // キーボードのフォーカスを持つ物。原作は読むだけ（LoginWindow.as:250 ほか）。押下と Tab での移動は Focus.cs（Host が呼ぶ）。書込みは値を
    // 持つ（Ruffle stage.rs の focus の書込み → focus_tracker.rs:91-95 set。AVM2 は選択を変えない）。
    public InteractiveObject? focus { get; set; }

    // 描画の品質。書込みは値を持つ（ホストが __as3_quality で読む）。読取りは、Flash Player が大文字の名前を返す
    // （ActionScript 3.0 Reference の Stage.quality）など書いた値と違うので、確かめるまで未実装。原作は書くだけ（Main.as）。
    public string quality
    {
        [As3Stub("Stage.quality の読取り: 書いた値との対応（大文字化・既定値）が未確定")]
        get => throw new AsNotImplementedException("Stage.quality の読取り");
        set => _quality = value;
    }

    public string __as3_quality => _quality;
}

// flash.display.StageQuality の定数（ActionScript 3.0 Reference: LOW="low"）。
[As3Package("flash.display")]
public static class StageQuality
{
    public const string LOW = "low";
}

// flash.display.Bitmap。画像を持つ表示オブジェクト。値を持つだけ（描画はホスト）。原作は `new Bitmap(画像)` を addChild するだけ。
// pixelSnapping・smoothing は原作が渡さないので置いていない。
[As3Package("flash.display")]
public class Bitmap : DisplayObject
{
    public Bitmap(FlashEnvironment environment, BitmapData? bitmapData = null) : base(environment) => this.bitmapData = bitmapData;

    public BitmapData? bitmapData { get; set; }
}

// flash.display.Sprite。座標・マウス・親子・イベントは基底にある。原作のクラスの大半（762）が継承する。
//
// 構築の形（plan §3 の契約 6・7）: AS3 の引数が 0 個なので、公開の `Sprite(FlashEnvironment)` が、割当てと直接の `new Sprite()` を
// 兼ねる。AS3 のコンストラクターの本体は `__as3_construct_Sprite()`（AS3 の名前。することがない）。
[As3Package("flash.display")]
public class Sprite : DisplayObjectContainer
{
    public Sprite(FlashEnvironment environment) : base(environment) { }

    // AS3 の Sprite のコンストラクターは、タイムラインが置いてまだ構築していない子を構築する（Ruffle f442d833
    // core/src/avm2/globals/flash/display/Sprite.as:12-15 `constructChildren` → sprite.rs:56-72。Timeline.cs の ConstructChildren）。
    protected void __as3_construct_Sprite() => ConstructChildren();
}

// flash.display.Loader。外部の SWF の読込み（MapLoader.as:17-24）。ホストが要る。
[As3Package("flash.display")]
public class Loader : DisplayObjectContainer
{
    public Loader(FlashEnvironment environment) : base(environment) { }

    [As3Stub("Loader.content: 外部の SWF の読込みはホスト")]
    public DisplayObject content => throw new AsNotImplementedException("Loader.content");

    [As3Stub("Loader.contentLoaderInfo: 外部の SWF の読込みはホスト")]
    public LoaderInfo contentLoaderInfo => throw new AsNotImplementedException("Loader.contentLoaderInfo");

    [As3Stub("Loader.load: 外部の SWF の読込みはホスト")]
    public void load(URLRequest request, object? context = null) => throw new AsNotImplementedException("Loader.load");
}

// 合成の行列（Ruffle render/src/matrix.rs の Matrix: a・b・c・d は f32、tx・ty は twips の int）。
internal readonly record struct RenderMatrix(float A, float B, float C, float D, int Tx, int Ty)
{
    public static RenderMatrix Identity => new(1, 0, 0, 1, 0, 0);

    // AS3 の flash.geom.Matrix から（avm2 geom/transform.rs:240-249 object_to_matrix: a〜d は f32、tx・ty は Twips::from_pixels で 0 の方へ
    // 切り捨て。swf/src/types/twips.rs:102-104 の `as i32` は範囲外と NaN を飽和させるが、原作で確かめていないので部分の印〔draw の印〕）。
    public static RenderMatrix FromAs3(Matrix matrix)
    {
        static int ToTwips(double pixels)
        {
            double twips = Math.Truncate(pixels * 20);
            if (!double.IsFinite(twips) || twips < int.MinValue || twips > int.MaxValue)
                throw new AsNotImplementedException($"行列の移動が非有限または int32 の twips の範囲外です: {pixels}");
            return (int)twips;
        }
        return new((float)matrix.a, (float)matrix.b, (float)matrix.c, (float)matrix.d, ToTwips(matrix.tx), ToTwips(matrix.ty));
    }

    // render/src/matrix.rs:182-200（self × rhs）: a〜d は f32 の積と和、移動は round_ties_even(f32) の twips に self の移動を足す（wrapping）。
    public RenderMatrix Times(RenderMatrix rhs)
    {
        float rhsTx = rhs.Tx, rhsTy = rhs.Ty;
        int tx = unchecked(RoundToI32((float)((float)(A * rhsTx) + (float)(C * rhsTy))) + Tx);
        int ty = unchecked(RoundToI32((float)((float)(B * rhsTx) + (float)(D * rhsTy))) + Ty);
        return new((float)((float)(A * rhs.A) + (float)(C * rhs.B)), (float)((float)(B * rhs.A) + (float)(D * rhs.B)),
            (float)((float)(A * rhs.C) + (float)(C * rhs.D)), (float)((float)(B * rhs.C) + (float)(D * rhs.D)), tx, ty);
    }

    // render/src/matrix.rs:301-313 round_to_i32: 有限で 2^31 未満は偶数丸め（下は飽和）、2^31 以上は i32::MIN、NaN・無限大は 0。
    internal static int RoundToI32(float value)
    {
        if (!float.IsFinite(value)) return 0;
        if (value >= 2147483648f) return int.MinValue;
        float rounded = MathF.Round(value, MidpointRounding.ToEven);
        return rounded <= int.MinValue ? int.MinValue : (int)rounded;
    }
}

// 表示リストの合成（Godot での起動の設計 §4.4。plan §3 の契約 4）。ステージの表示リスト（Bitmap・Sprite の子・タイムラインの図形と
// TextField）を画素（乗算済み ARGB。行優先）へ合成する。Host の画面（CaptureScreen）と BitmapData.draw の (2) の枝が使う。
// 根拠は Ruffle f442d833: render_base（core/src/display_object.rs:961-）・render_children（core/src/display_object/container.rs:553-593。
// 子の列の順）・TransformStack（render/src/transform.rs:22-34。親の行列 × 自分の行列）・render_bitmap（render/wgpu/src/surface/commands.rs:
// 819-856: PixelSnapping の後に画像の大きさを掛けた四角形）・bitmap.wgsl:15-38（乗算済みの出力）。画素の中心の最近傍（標本 1・補間しない）の
// 根拠は ActionScript 3.0 Reference の StageQuality.LOW（「Graphics are not anti-aliased, and bitmaps are not smoothed, but runtimes still
// use mip-mapping」）。Ruffle f442d833 の wgpu は品質で MSAA の標本の数だけを変え（render/src/quality.rs:65-75・render/wgpu/src/surface.rs:
// 50-52）、画像の補間は品質によらず smoothing の旗で sampler を引く（render/wgpu/src/bitmaps.rs:154-161・surface/commands.rs:208-223。
// タイムラインの画像は core/src/display_object/bitmap.rs:197 で smoothing = true）。Reference の但し書きの mip-mapping（段の選び方・smoothing
// との関係は書かれていない）は写していないので、縮小する画像は部分の印。GPU の合成は Ruffle の CPU の式 blend_over（core/src/bitmap/
// bitmap_data.rs:165-166「verified against Flash Player output across the full 0..255 alpha range」）で代える（wgpu の浮動小数の合成とは丸めが
// 違いうる: 0x99 の黒を 0x222222 へ重ねると wgpu は 0x0E、blend_over は 0x0D）。画素の中心が辺・texel の境にちょうど乗るときの GPU の f32 の
// 計算は写していない（観測の一覧 #11）。
public static class DisplayComposition
{
    // 反対角の行列で 0 とみなす a・d の大きさ（ほかの成分に対する比。Math.cos(±π/2) は 6.1e-17）。
    private const double QuarterTurnEpsilon = 1.0 / (1L << 40);

    [As3PartialStub("stage.quality が low でない合成")]
    [As3PartialStub("z を書いた表示物・拡大が 1 でない曲線のある図形")]
    [As3PartialStub("文字（ホストが上に描く）に重なる後の描画・平行移動でない行列の文字・border・タイムラインの TextField の background")]
    [As3PartialStub("フォーカスのあるタイムラインの TextField の範囲の選択")]
    [As3PartialStub("枠の幅に収まらない AS3 の TextField の文字（横のスクロール）")]
    [As3PartialStub("縮小する画像（mip-mapping）")]
    [As3PartialStub("AS3 が書式（defaultTextFormat・textColor・displayAsPassword）を書いたタイムラインの TextField の文字")]
    public static uint[] ComposeStage(Stage stage, int width, int height, uint backgroundRgb) => ComposeStageWithTexts(stage, width, height, backgroundRgb).Pixels;

    // 合成の画素と、描かなかった TextField の文字の一覧（ホストが上に描く。描く順は一覧の順）と、描いた Bitmap の画像の一覧。replacements の
    // BitmapData は、格納値の代わりにその列（同じ寸法・行優先）で描く（BitmapData は変えない。Host の補間の中間の絵: 設計 §4.4）。
    [As3PartialStub("stage.quality が low でない合成")]
    [As3PartialStub("z を書いた表示物・拡大が 1 でない曲線のある図形")]
    [As3PartialStub("文字（ホストが上に描く）に重なる後の描画・平行移動でない行列の文字・border・タイムラインの TextField の background")]
    [As3PartialStub("フォーカスのあるタイムラインの TextField の範囲の選択")]
    [As3PartialStub("枠の幅に収まらない AS3 の TextField の文字（横のスクロール）")]
    [As3PartialStub("縮小する画像（mip-mapping）")]
    [As3PartialStub("AS3 が書式（defaultTextFormat・textColor・displayAsPassword）を書いたタイムラインの TextField の文字")]
    public static ComposedStage ComposeStageWithTexts(Stage stage, int width, int height, uint backgroundRgb,
        IReadOnlyDictionary<BitmapData, uint[]>? replacements = null)
    {
        RequireLowQuality(stage, "合成");
        var pixels = new uint[width * height];
        Array.Fill(pixels, 0xFF000000 | backgroundRgb);
        var canvas = new Canvas(pixels, width, height, Opaque: true, Clip: null, new List<ComposedText>()) { Replacements = replacements };
        RenderObject(canvas, stage, RenderMatrix.Identity, applyTransform: true);
        return new ComposedStage(pixels, canvas.Texts!, canvas.Bitmaps);
    }

    // BitmapData.draw の (2) の枝（元が BitmapData）。stage.quality が low でなければ、線形部が対角か反対角で写した矩形の辺が整数の px に乗るとき（MSAA の覆いと
    // 中心の標本が同じ）だけ。BitmapData の元は画素へ寄せない（operations.rs:1510 の PixelSnapping::Never）。
    internal static void DrawBitmapData(BitmapData target, BitmapData source, RenderMatrix transform, PixelRegion? clip)
    {
        var canvas = Begin(target, clip);
        RenderBitmap(canvas, source, transform, snap: false, requireIntegerEdges: !IsLowQuality(target.__as3_environment.Stage));
        Commit(target, canvas);
    }

    // BitmapData.draw の (2) の枝（元が DisplayObject。operations.rs:1513-1518: 根の自分の行列は使わない）。
    internal static void DrawDisplayObject(BitmapData target, DisplayObject source, RenderMatrix transform, PixelRegion? clip)
    {
        RequireLowQuality(target.__as3_environment.Stage, "DisplayObject の draw");
        var canvas = Begin(target, clip);
        RenderObject(canvas, source, transform, applyTransform: false);
        Commit(target, canvas);
    }

    // 先の写しへ描いて、全部描けたら先へ戻す（途中の未実装で先を半端に変えない）。
    private static Canvas Begin(BitmapData target, PixelRegion? clip)
    {
        if (clip is { } region && (region.XMax < region.XMin || region.YMax < region.YMin))
            throw new AsNotImplementedException("行列のある draw の負の幅・高さの clipRect（Ruffle は向きの逆の矩形を覆いにする）");
        return new Canvas((uint[])target.StoredPixels.Clone(), target.width, target.height, Opaque: !target.Transparent, clip, Texts: null)
            { Target = target.StoredPixels };
    }

    private static void Commit(BitmapData target, Canvas canvas) => canvas.Pixels.CopyTo(target.StoredPixels, 0);

    private static bool IsLowQuality(Stage stage) => string.Equals(stage.__as3_quality, StageQuality.LOW, StringComparison.OrdinalIgnoreCase);

    private static void RequireLowQuality(Stage stage, string what)
    {
        // LOW 以外は、図形の縁をアンチエイリアスで混ぜ（MEDIUM は 2×2、HIGH・BEST は 4×4 ほか）、画像の補間は Bitmap.smoothing による
        // （ActionScript 3.0 Reference の StageQuality）。
        if (!IsLowQuality(stage)) throw new AsNotImplementedException($"stage.quality が low でない{what}（{stage.__as3_quality}）");
    }

    private sealed record Canvas(uint[] Pixels, int Width, int Height, bool Opaque, PixelRegion? Clip, List<ComposedText>? Texts)
    {
        // draw の先の画像の格納値（元の中の Bitmap が同じ画像を表示していないかを見る）。
        public uint[]? Target { get; init; }

        // 格納値の代わりに描く列（ComposeStageWithTexts の replacements）。
        public IReadOnlyDictionary<BitmapData, uint[]>? Replacements { get; init; }

        // 描いた Bitmap の画像（最初に描いた順・重なりなし）。
        public List<BitmapData> Bitmaps { get; } = new();

        // ホストが上に描く文字の場所（stage の px。描いた順）。後に描く画素がここに重なると、文字の下に入るはずの物が上に見えるので部分の印。
        // タイムラインの欄の文字は枠の外へ出うる（ホストは切り取らない）ので、全体を場所にする。
        public List<(double X0, double Y0, double X1, double Y1)> TextAreas { get; } = new();

        public void RequireNoTextUnder(double x0, double y0, double x1, double y1, string what)
        {
            if (TextAreas.Any(area => x0 < area.X1 && area.X0 < x1 && y0 < area.Y1 && area.Y0 < y1))
                throw new AsNotImplementedException($"文字（ホストが上に描く）に重なる後の{what}");
        }

        // 画素の列の範囲（中心が [x0, x1) の画素。左・上の辺を含み、右・下の辺を含まない）を、先と clip の範囲へ収める。
        public (long From, long To) Columns(double x0, double x1) => Span(x0, x1, Clip?.XMin ?? 0, Math.Min(Width, Clip?.XMax ?? Width));
        public (long From, long To) Rows(double y0, double y1) => Span(y0, y1, Clip?.YMin ?? 0, Math.Min(Height, Clip?.YMax ?? Height));

        private static (long, long) Span(double from, double to, int min, int max) =>
            (Math.Max(Math.Max(min, 0), (long)Math.Ceiling(from - 0.5)), Math.Min(max, (long)Math.Ceiling(to - 0.5)));

        public void Blend(long x, long y, uint color)
        {
            long index = y * Width + x;
            Pixels[index] = BitmapData.BlendOver(Pixels[index], color, Opaque);
        }
    }

    private static void RenderObject(Canvas canvas, DisplayObject node, RenderMatrix parent, bool applyTransform)
    {
        if (node.__as3_is3D) throw new AsNotImplementedException("z を書いた表示物の合成（3D の変換）");
        var matrix = applyTransform ? parent.Times(node.LocalMatrix) : parent;
        switch (node)
        {
            case Bitmap bitmap:
                // 画像の無い Bitmap は描かない（Ruffle の dummy の BitmapData は disposed: bitmap_data.rs:442-461・:665-668）。
                if (bitmap.bitmapData is { } data)
                {
                    if (data.__as3_environment != node.__as3_environment)
                        throw new AsNotImplementedException("別の環境の画像を表示する Bitmap の合成");
                    if (!canvas.Bitmaps.Contains(data)) canvas.Bitmaps.Add(data);
                    // AS3 の Bitmap とタイムラインの画像は PixelSnapping auto（core/src/display_object/bitmap.rs:141-163）。
                    RenderBitmap(canvas, data, matrix, snap: true, requireIntegerEdges: false);
                }
                break;
            case TimelineShape shape:
                RenderShape(canvas, shape.__as3_character, matrix);
                break;
            case TextField field:
                RenderText(canvas, field, matrix);
                break;
            case DisplayObjectContainer container:
                foreach (var child in container.__as3_children.ToArray()) RenderObject(canvas, child, matrix, applyTransform: true);
                break;
        }
    }

    // 画像を行列で写し、先の画素の中心で最近傍に引いて blend_over で重ねる（設計 §4.4 の draw の (2)）。線形部は一般の回転・傾きも
    // 同じ規則: 中心を逆に写した (u, v) が 0〜幅・0〜高さの中の画素を覆い、texel は floor を範囲へ収める。Ruffle の一般の行列は GPU の
    // render_offscreen（operations.rs:1511・:1558）で、写した 4 頂点の uv を補間して LOW では標本 1（quality.rs:65-75・wgpu surface.rs:50-52）、
    // smoothing が偽なら clamp・nearest の sampler（wgpu bitmaps.rs:154-161）で引く。辺に乗る中心の含め方（top-left の規則）と逆の写しの
    // 計算は Host の決めた値（GPU の頂点の固定小数点への寄せと uv の f32 の補間は写していない。観測の一覧 #11）。
    private static void RenderBitmap(Canvas canvas, BitmapData data, RenderMatrix matrix, bool snap, bool requireIntegerEdges)
    {
        if (ReferenceEquals(data.StoredPixels, canvas.Target)) throw new AsNotImplementedException("draw の先の画像を表示する Bitmap を含む元");
        // render/src/bitmap.rs:102-113 PixelSnapping::Auto: 拡大が 0.999〜1.001 で回転・傾きが無ければ、拡大を 1 にし、移動を px で丸める
        // （Rust の f64::round は 0.5 を 0 から遠い方へ。Twips::from_pixels は 0 の方へ切り捨て）。
        if (snap && matrix is { B: 0, C: 0, A: >= 0.999f and <= 1.001f, D: >= 0.999f and <= 1.001f })
            matrix = matrix with
            {
                A = 1, D = 1,
                Tx = (int)Math.Truncate(Math.Round(matrix.Tx / 20.0, MidpointRounding.AwayFromZero) * 20),
                Ty = (int)Math.Truncate(Math.Round(matrix.Ty / 20.0, MidpointRounding.AwayFromZero) * 20),
            };
        double a = matrix.A, b = matrix.B, c = matrix.C, d = matrix.D, tx = matrix.Tx / 20.0, ty = matrix.Ty / 20.0;
        int w = data.width, h = data.height;
        bool diagonal = b == 0 && c == 0;
        if (!diagonal && b != 0 && c != 0 && Math.Abs(a) <= Math.Abs(b) * QuarterTurnEpsilon && Math.Abs(d) <= Math.Abs(c) * QuarterTurnEpsilon)
            (a, d) = (0, 0);
        bool axisAligned = diagonal || a == 0 && d == 0;
        // 写した面積が 0 なら覆う画素が無い。
        double det = a * d - b * c;
        if (det == 0) return;
        // 縮小（写した 1 texel の辺の長さが 1 px より短い軸がある）は mip-mapping（Reference の StageQuality.LOW）を写していない。f32 へ
        // 丸めた回転の長さは 1 を 4e-8 ほど下回る（Ray.as の角度）ので、1 − 2^-20 未満を縮小とする（Host の決めた値）。
        if (Math.Sqrt(a * a + b * b) < MinificationLimit || Math.Sqrt(c * c + d * d) < MinificationLimit)
            throw new AsNotImplementedException($"縮小する画像の描画（mip-mapping。{a}, {b}, {c}, {d}）");
        // 写した四辺形の外接矩形（x = a·u + c·v + tx、y = b·u + d·v + ty の 4 隅）。右・下の端に乗る中心は覆わないので半開区間で足りる。
        double[] xs = [tx, tx + a * w, tx + c * h, tx + a * w + c * h], ys = [ty, ty + b * w, ty + d * h, ty + b * w + d * h];
        double x0 = xs.Min(), x1 = xs.Max(), y0 = ys.Min(), y1 = ys.Max();
        canvas.RequireNoTextUnder(x0, y0, x1, y1, "画像");
        if (requireIntegerEdges && (!axisAligned || x0 != Math.Floor(x0) || x1 != Math.Floor(x1) || y0 != Math.Floor(y0) || y1 != Math.Floor(y1)))
            throw new AsNotImplementedException("stage.quality が low でないときの、回転・傾きのある画像か辺が整数の px に乗らない画像の draw（MSAA の覆い）");
        // 辺に乗る中心は top-left の規則: 先の画素で見た u の勾配 (d, −c) ÷ det が右向き（x 成分が正か、0 で y 成分が正）なら u = 0 の辺が
        // 左か上の辺なので含み、u = 幅の辺を含まない。逆なら u = 幅を含み u = 0 を含まない。v は勾配 (−b, a) ÷ det で同じ。
        static bool OpensAtZero(double gx, double gy) => gx > 0 || gx == 0 && gy > 0;
        bool uFromZero = OpensAtZero(d / det, -c / det), vFromZero = OpensAtZero(-b / det, a / det);
        static bool Inside(double t, int size, bool fromZero) => fromZero ? t >= 0 && t < size : t > 0 && t <= size;
        uint[] pixels = canvas.Replacements?.GetValueOrDefault(data) ?? data.StoredPixels;
        var (rowFrom, rowTo) = canvas.Rows(y0, y1);
        var (columnFrom, columnTo) = canvas.Columns(x0, x1);
        // 求め方（結果は下のループと同じ）: 線形部が (1, 0, 0, 1) で移動が整数の px（left, top）なら、det = 1 で u・v とも 0 の辺を含む向き、
        // Unmap は u = px + 0.5 − left・v = py + 0.5 − top（どれも double で誤差なし: 移動は int32 の twips ÷ 20）を返し、行と列の範囲
        // （Rows・Columns: ceil(整数 − 0.5) = その整数）は、もう画像の範囲 [left, left + 幅)・[top, top + 高さ) との交わりになっている。範囲の中の
        // どの画素も覆われ、texel は (px − left, py − top) なので、行ごとに行の合成（BlendRow。結果は BlendOver と同じ）で重ねる。
        if (matrix is { A: 1, B: 0, C: 0, D: 1 } && matrix.Tx % 20 == 0 && matrix.Ty % 20 == 0)
        {
            // 列の範囲が空なら、どの行も書かない（負の長さの行は切り出せない）。
            if (columnFrom >= columnTo) return;
            int left = matrix.Tx / 20, top = matrix.Ty / 20, count = (int)(columnTo - columnFrom);
            for (long py = rowFrom; py < rowTo; py++)
                BitmapPixels.BlendRow(canvas.Pixels.AsSpan((int)(py * canvas.Width + columnFrom), count),
                    pixels.AsSpan((int)((py - top) * w + columnFrom - left), count), canvas.Opaque);
            return;
        }
        for (long py = rowFrom; py < rowTo; py++)
            for (long px = columnFrom; px < columnTo; px++)
            {
                var (u, v) = Unmap(a, b, c, d, px + 0.5 - tx, py + 0.5 - ty);
                if (!Inside(u, w, uFromZero) || !Inside(v, h, vFromZero)) continue;
                long iu = Math.Clamp((long)Math.Floor(u), 0, w - 1), iv = Math.Clamp((long)Math.Floor(v), 0, h - 1);
                canvas.Blend(px, py, pixels[iv * w + iu]);
            }
    }

    // 縮小とみなす写した 1 texel の辺の長さ（RenderBitmap のコメント）。
    private const double MinificationLimit = 1 - 1.0 / (1 << 20);

    // a·u + c·v = x、b·u + d·v = y を解く。u の係数の大きい方の式を軸にして消去するので、対角（b = c = 0）は u = x ÷ a・v = y ÷ d、
    // 反対角（a = d = 0）は u = y ÷ b・v = x ÷ c と、1 回の割り算と同じ値になる。
    private static (double U, double V) Unmap(double a, double b, double c, double d, double x, double y)
    {
        if (Math.Abs(a) >= Math.Abs(b))
        {
            double m = b / a, v = (y - m * x) / (d - m * c);
            return ((x - c * v) / a, v);
        }
        else
        {
            double m = a / b, v = (x - m * y) / (c - m * d);
            return ((y - d * v) / b, v);
        }
    }

    // タイムラインの図形（render/src/shape_utils.rs: 辺を左右両方の塗りへ足し〔:509-522〕、塗りの番号の順に描き〔:537-560〕、DefineShape 4 の
    // 印が無ければ even-odd〔:420-423〕）。画素の中心を top-left の規則（左・上を含み右・下を含まない）で塗る。色は透過として乗算する。
    // 曲線（2 次ベジェ。原作はエラーの枠〔フレーム 4〕だけ）は、Ruffle が図形の中の px（twips ÷ 20 を f32 へ）のまま lyon へ渡し
    // （render/src/tessellator.rs:385-411）、lyon の塗りが折れ線に分けて三角形にする（FlattenQuadratic）。行列は分けた後の頂点へ掛かるので、
    // 分けた中の点を直線の辺として同じ塗りへ渡す（両端は直線と同じ twips の値）。分けた頂点は、つながらない辺の水平 0.05 px（許容誤差の半分）以内に
    // あると lyon がその辺を頂点へ寄せる（lyon_tessellation 1.0.15 fill.rs:771・:1075・:1319）が、写していない（原作の枠は外と内が 4 px 離れる）。
    // 許容誤差は 0.1 ÷ 拡大（tessellator.rs:168）で、拡大は表示の行列から求め（core/src/display_object/graphic.rs:261-268）、前に分けた拡大との比が
    // 0.5〜2 なら前の物を使い回す（core/src/tessellation_cache.rs:39-63）。1 でない拡大は履歴で変わるので部分の印。
    private static void RenderShape(Canvas canvas, TimelineShapeCharacter shape, RenderMatrix matrix)
    {
        if (shape.Records.Any(record => record.Kind == TimelineShapeRecordKind.Curve))
        {
            float scaleX = MathF.Abs(matrix.A + matrix.C), scaleY = MathF.Abs(matrix.B + matrix.D);
            if (MathF.Sqrt((scaleX * scaleX + scaleY * scaleY) / 2f) != 1f)
                throw new AsNotImplementedException($"拡大が 1 でない曲線のある図形の合成（DefineShape {shape.Id}）");
        }
        var edges = new List<(double X0, double Y0, double X1, double Y1)>[shape.FillColors.Count + 1];
        double a = matrix.A, b = matrix.B, c = matrix.C, d = matrix.D;
        (double X, double Y) Map(double x, double y) => ((a * x + c * y + matrix.Tx) / 20, (b * x + d * y + matrix.Ty) / 20);
        static float Pixels(int twips) => (float)(twips / 20.0);
        int fill0 = 0, fill1 = 0, fromX = 0, fromY = 0;
        foreach (var record in shape.Records)
        {
            if (record.Kind == TimelineShapeRecordKind.Move) (fill0, fill1) = (record.Fill0, record.Fill1);
            else
            {
                var points = new List<(double X, double Y)> { Map(fromX, fromY) };
                if (record.Kind == TimelineShapeRecordKind.Curve)
                    foreach (var (x, y) in FlattenQuadratic(Pixels(fromX), Pixels(fromY), Pixels(record.ControlX), Pixels(record.ControlY), Pixels(record.X),
                                 Pixels(record.Y), FillTolerance))
                        points.Add(Map(x * 20.0, y * 20.0));
                points.Add(Map(record.X, record.Y));
                foreach (int style in new[] { fill1, fill0 })
                    if (style > 0)
                        for (int i = 0; i + 1 < points.Count; i++)
                            (edges[style] ??= new()).Add((points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y));
            }
            (fromX, fromY) = (record.X, record.Y);
        }
        for (int style = 1; style < edges.Length; style++)
        {
            if (edges[style] is not { } list) continue;
            canvas.RequireNoTextUnder(list.Min(e => Math.Min(e.X0, e.X1)), list.Min(e => Math.Min(e.Y0, e.Y1)), list.Max(e => Math.Max(e.X0, e.X1)),
                list.Max(e => Math.Max(e.Y0, e.Y1)), "図形");
            uint color = BitmapData.Store(shape.FillColors[style - 1], transparent: true);
            var (rowFrom, rowTo) = canvas.Rows(list.Min(e => Math.Min(e.Y0, e.Y1)), list.Max(e => Math.Max(e.Y0, e.Y1)));
            var crossings = new List<double>();
            for (long py = rowFrom; py < rowTo; py++)
            {
                double cy = py + 0.5;
                crossings.Clear();
                foreach (var (ex0, ey0, ex1, ey1) in list)
                    if (ey0 <= cy != ey1 <= cy) crossings.Add(ex0 + (cy - ey0) * (ex1 - ex0) / (ey1 - ey0));
                crossings.Sort();
                for (int i = 0; i + 1 < crossings.Count; i += 2)
                {
                    var (columnFrom, columnTo) = canvas.Columns(crossings[i], crossings[i + 1]);
                    for (long px = columnFrom; px < columnTo; px++) canvas.Blend(px, py, color);
                }
            }
        }
    }

    // 塗りの曲線を分ける許容誤差（px）: lyon_tessellation 1.0.15 lib.rs:477 FillOptions::DEFAULT_TOLERANCE ÷ 拡大 1（tessellator.rs:168）。
    private const float FillTolerance = 0.1f;

    // 2 次ベジェを折れ線に分けた中の点（図形の中の px・f32。両端は含めない。from から to の順）。lyon_geom 1.0.6 quadratic_bezier.rs の
    // for_each_flattened_with_t（:357-382）と FlatteningParameters（:885-949: 曲線を放物線 y = x² へ写し、区間の数 count と i 番目の媒介変数を
    // 決める）・sample（:35-41）を、f32 のまま同じ演算の順で写す。区間は count 本（中の点は count − 1。count が 0 なら 1 本の線）。
    // lyon_tessellation 1.0.15 event_queue.rs:764-786 は、曲線を下向き（fill.rs:2122-2124 is_after: y の大きい方、同じなら x の大きい方が後）に
    // そろえてから分ける（同じ曲線を逆向きに持つ塗りでも同じ点になる）。
    public static (float X, float Y)[] FlattenQuadratic(float fromX, float fromY, float ctrlX, float ctrlY, float toX, float toY, float tolerance)
    {
        bool swapped = fromY > toY || fromY == toY && fromX > toX;
        if (swapped) (fromX, fromY, toX, toY) = (toX, toY, fromX, fromY);
        // is_linear（:271-282・line.rs:608-612）: 両端が同じか、制御点から両端を結ぶ直線までの距離の 2 乗が 許容誤差² × 4 以下なら 1 本の線。
        if (fromX == toX && fromY == toY) return [];
        float chordX = toX - fromX, chordY = toY - fromY;
        float offset = chordX * (ctrlY - fromY) - chordY * (ctrlX - fromX);
        if (offset * offset / (chordX * chordX + chordY * chordY) <= tolerance * tolerance * 4f) return [];
        float ddx = 2f * ctrlX - fromX - toX, ddy = 2f * ctrlY - fromY - toY;
        float cross = chordX * ddy - chordY * ddx;
        float invCross = 1f / cross;
        float parabolaFrom = ((ctrlX - fromX) * ddx + (ctrlY - fromY) * ddy) * invCross;
        float parabolaTo = ((toX - ctrlX) * ddx + (toY - ctrlY) * ddy) * invCross;
        float scale = MathF.Abs(cross) / (MathF.Sqrt(ddx * ddx + ddy * ddy) * MathF.Abs(parabolaTo - parabolaFrom));
        float integralFrom = ParabolaIntegral(parabolaFrom), integralTo = ParabolaIntegral(parabolaTo), integralDiff = integralTo - integralFrom;
        float inverseFrom = ParabolaInverseIntegral(integralFrom);
        float divInverseDiff = 1f / (ParabolaInverseIntegral(integralTo) - inverseFrom);
        // 非有限（直線・点）は 0。
        float count = MathF.Ceiling(0.5f * MathF.Abs(integralDiff) * MathF.Sqrt(scale / tolerance));
        if (!float.IsFinite(count)) count = 0;
        float step = integralDiff / count;
        var points = new (float X, float Y)[Math.Max((int)count - 1, 0)];
        for (int i = 1; i <= points.Length; i++)
        {
            float t = (ParabolaInverseIntegral(integralFrom + step * i) - inverseFrom) * divInverseDiff;
            float t2 = t * t, oneT = 1f - t, oneT2 = oneT * oneT;
            points[i - 1] = (fromX * oneT2 + ctrlX * 2f * oneT * t + toX * t2, fromY * oneT2 + ctrlY * 2f * oneT * t + toY * t2);
        }
        if (swapped) Array.Reverse(points);
        return points;
    }

    // quadratic_bezier.rs:952-956 approx_parabola_integral（∫(1 + 4x²)^-0.25 dx の近似）と :959-963 approx_parabola_inv_integral（その逆）。
    // d.powi(4)（d = 0.67）は、Rust が精度を決めていない（f32::powi の文書「Unspecified precision」。乗算の順 (d·d)·(d·d) の 0x1.9cb1eap-3 と、
    // 正しく丸めた 0x1.9cb1ecp-3 が 1 ulp 違う）ので、正しく丸めた値にする（Host の決めた値。原作の枠の曲線は、どちらでも区間の数と画素が同じ）。
    private const float ParabolaD = 0.67f, ParabolaD4 = (float)((double)ParabolaD * ParabolaD * ParabolaD * ParabolaD), ParabolaB = 0.39f;

    private static float ParabolaIntegral(float x) => x / (1f - ParabolaD + MathF.Sqrt(MathF.Sqrt(ParabolaD4 + 0.25f * x * x)));

    private static float ParabolaInverseIntegral(float x) => x * (1f - ParabolaB + MathF.Sqrt(ParabolaB * ParabolaB + 0.25f * x * x));

    // TextField の文字は描かず、文字の一覧へ入れる（ホストが上に描く。設計 §4.4）。border は原作が書かない（false だけ書く）ので部分の印。
    private static void RenderText(Canvas canvas, TextField field, RenderMatrix matrix)
    {
        if (field.border) throw new AsNotImplementedException("border のある TextField の合成");
        if (field.__as3_timelineCharacter is TimelineEditTextCharacter character) RenderTimelineText(canvas, field, character, matrix);
        else RenderScriptText(canvas, field, matrix);
    }

    // タイムラインの欄: DefineEditText の書式と、TextField の枠（置いたときは DefineEditText の枠。width・height の書込みで変わる）を使う。
    private static void RenderTimelineText(Canvas canvas, TextField field, TimelineEditTextCharacter character, RenderMatrix matrix)
    {
        if (field.background) throw new AsNotImplementedException("タイムラインの TextField の background の合成");
        if (field.text.Length == 0) return;
        // 範囲の背景と字の色（ホストの置き方）は AS3 が作った欄の 1 行・左揃えの形だけ作った（plan「実機プレイで B10 まで」の Task 6）。
        if (VisibleRange(field) is not null) throw new AsNotImplementedException("フォーカスのあるタイムラインの TextField の範囲の選択の合成");
        if (canvas.Texts is null) throw new AsNotImplementedException("文字のある TextField を含む DisplayObject の draw");
        // 原作が書くのは text だけ。AS3 が書いた書式は、タイムラインの書式と違う見た目にする。textColor は書いたかを持たないので、既定の 0 と
        // 違う値で見る（0 を書いた形は見分けられない）。
        if (field.__as3_format != TextFieldFormat.Unset || field.textColor != 0 || field.displayAsPassword)
            throw new AsNotImplementedException("AS3 が書式（defaultTextFormat・textColor・displayAsPassword）を書いたタイムラインの TextField の文字の合成");
        if (matrix is not { A: 1, B: 0, C: 0, D: 1 }) throw new AsNotImplementedException("拡大・回転のある TextField の文字の合成");
        var bounds = field.__as3_bounds;
        canvas.Texts.Add(new ComposedText((matrix.Tx + (double)bounds.XMin) / 20, (matrix.Ty + (double)bounds.YMin) / 20,
            ((double)bounds.XMax - bounds.XMin) / 20, ((double)bounds.YMax - bounds.YMin) / 20, field.text, character.FontId,
            character.FontHeightTwips / 20.0, character.ColorArgb, character.Align, character.LeadingTwips / 20.0, character.WordWrap, character.Multiline));
        canvas.TextAreas.Add((double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity));
    }

    // AS3 が作った欄（原作の入力欄: CodeWindow.as:92-119 ほか。1 行・左揃え・機器のフォント「ＭＳ　ゴシック」）。background は枠を画素へ塗る
    // （Ruffle edit_text.rs:2713-2741 → :2854-2880 draw_device_text_box: 写した枠の左・上の辺と幅・高さを偶数丸めの px にした矩形）。文字は
    // 書式（defaultTextFormat）・textColor・表示する文字（displayAsPassword は `*`）・字の幅（TextLayout）・キャレット（フォーカスがあり編集
    // できる欄の範囲でない選択で、文字の長さ以下のとき: :1053-1071 visible_selection・:1235-1251〔行の最後の箱は終わりの次まで〕。点滅は
    // ホスト）・範囲の選択（VisibleRange）を一覧へ入れる。字は枠の内側（左右の余白 2 px を除く幅）に収まる物だけ
    // （収まらない文字は Flash が横に送る〔hscroll〕か切り取るので部分の印。原作の欄は maxChars で収まる）。文字の場所は枠の全体。
    private static void RenderScriptText(Canvas canvas, TextField field, RenderMatrix matrix)
    {
        if (matrix is not { A: 1, B: 0, C: 0, D: 1 }) throw new AsNotImplementedException("拡大・回転のある AS3 の TextField の合成");
        var bounds = field.__as3_bounds;
        double x0 = (matrix.Tx + (double)bounds.XMin) / 20, y0 = (matrix.Ty + (double)bounds.YMin) / 20;
        double width = ((double)bounds.XMax - bounds.XMin) / 20, height = ((double)bounds.YMax - bounds.YMin) / 20;
        if (field.background)
        {
            double left = Math.Round(x0, MidpointRounding.ToEven), top = Math.Round(y0, MidpointRounding.ToEven);
            double right = left + Math.Round(width, MidpointRounding.ToEven), bottom = top + Math.Round(height, MidpointRounding.ToEven);
            canvas.RequireNoTextUnder(left, top, right, bottom, "TextField の background");
            uint color = 0xFF000000 | (field.backgroundColor & 0xFFFFFF);
            var (rowFrom, rowTo) = canvas.Rows(top, bottom);
            var (columnFrom, columnTo) = canvas.Columns(left, right);
            for (long py = rowFrom; py < rowTo; py++)
                for (long px = columnFrom; px < columnTo; px++) canvas.Blend(px, py, color);
        }
        string shown = field.__as3_displayedText;
        var (from, to) = field.__as3_selection;
        int? caret = ReferenceEquals(field.__as3_environment.Stage.focus, field) && field.type == TextFieldType.INPUT && from == to && to <= shown.Length
            ? to
            : null;
        if (shown.Length == 0 && caret is null) return;
        if (canvas.Texts is null) throw new AsNotImplementedException("文字のある TextField を含む DisplayObject の draw");
        var layout = field.__as3_layout;
        var advances = layout.AdvancesTwips(shown).Select(advance => advance / 20.0).ToArray();
        if (advances.Sum() > width - 4) throw new AsNotImplementedException($"枠の幅に収まらない AS3 の TextField の文字（横のスクロール）: {shown}");
        canvas.Texts.Add(new ComposedText(x0, y0, width, height, shown, 0, layout.Size, 0xFF000000 | (field.textColor & 0xFFFFFF), 0, 0, false, false,
            layout.Font, layout.Bold, advances, caret, VisibleRange(field)));
        canvas.TextAreas.Add((x0, y0, x0 + width, y0 + height));
    }

    // 見せる範囲の選択（edit_text.rs:1053-1071 visible_selection: フォーカスのある欄だけ〔編集できない欄も。alwaysShowSelection は原作が
    // 書かない〕・:1143-1157: 文字の中へ収め、空なら描かない）。戻りは (頭, 終わり)。
    private static (int Start, int End)? VisibleRange(TextField field)
    {
        var (from, to) = field.__as3_selection;
        if (!ReferenceEquals(field.__as3_environment.Stage.focus, field) || from == to) return null;
        int length = field.text.Length, start = Math.Min(Math.Min(from, to), length), end = Math.Min(Math.Max(from, to), length);
        return start < end ? (start, end) : null;
    }
}

// 合成の結果: 画素（乗算済み ARGB・行優先・不透明）と、描かなかった文字の一覧（ホストが一覧の順に上に描く）と、描いた Bitmap の画像の一覧
// （画面の外の物も。最初に描いた順・重なりなし）。
public sealed record ComposedStage(uint[] Pixels, IReadOnlyList<ComposedText> Texts, IReadOnlyList<BitmapData> Bitmaps);

// 描かなかった TextField の文字。X・Y・Width・Height は stage の px の枠（DefineEditText の枠を、TextField の位置へ移したもの。Flash の
// 枠の内側の余白 2px は含まない）。FontId は SWF の DefineFont の番号（タイムラインの欄。原作は 6 =「ＭＳ ゴシック」の機器のフォント。AS3 が
// 作った欄は 0）、Size と Leading は px、ColorArgb は 0xAARRGGBB（乗算していない）、Align は SWF の値（0 左・1 右・2 中・3 両端）。
// AS3 が作った欄（1 行・左揃え）は、FontName（AS3 の書式の font。機器のフォントの名前）・Bold・Advances（字ごとの幅の px。letterSpacing を
// 含む。ホストは字をこの位置に置く）・Caret（キャレットを置く文字の位置。フォーカスの無い欄・編集できない欄・範囲の選択のある欄は null）・
// Selection（範囲の選択の頭と終わりの文字の位置。フォーカスのある欄だけ。ホストは背景を黒、範囲の字を白で描く: Ruffle edit_text.rs:1127-1193・
// :1279-1291）も持つ。
public sealed record ComposedText(double X, double Y, double Width, double Height, string Text, int FontId, double Size, uint ColorArgb, int Align,
    double Leading, bool WordWrap, bool Multiline, string? FontName = null, bool Bold = false, IReadOnlyList<double>? Advances = null, int? Caret = null, (int Start, int End)? Selection = null);
