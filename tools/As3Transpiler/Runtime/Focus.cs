namespace As3Transpiler.Runtime;

// キーボードのフォーカスの移動（マウスの押下・Tab）と、押下・押したままの移動の入力欄の選択。Host が入力を配るときに呼ぶ
// （Host/FlashHost.cs）。規則は Ruffle f442d833 の core/src/player.rs（押下と移動の配送）・core/src/input.rs（クリックの数）・
// core/src/focus_tracker.rs・core/src/display_object/edit_text.rs。原作は stage.focus を読むだけで書かず
// （LoginWindow.as:250-281 ほか）、tabEnabled・buttonMode・mouseEnabled・mouseChildren・visible を書かないので、フォーカスを取れる物
// （is_focusable_by_mouse・is_tabbable）は TextField だけ（Sprite・MovieClip は tab_enabled の既定が偽: interactive.rs:614-617・:716-718・
// movie_clip.rs:3309-3317）。FocusEvent（mouseFocusChange・keyFocusChange・focusIn・focusOut）は配らない（原作はリスナーを足さない）。
public sealed partial class Stage
{
    // 文字の置き場の、枠の左の辺からの余白（edit_text.rs:253-258 GUTTER = 40 twips）。
    private const int GutterTwips = 40;

    // 最後の押下（クリックの数: Ruffle core/src/input.rs:283-301 update_last_click）。位置はステージの px（Ruffle はプレイヤーの窓の px。Host
    // が持つのはステージの整数の位置）、時刻は Host の時計 getTimer（Ruffle は実時間 Utc::now。決定性のため）。
    private (double X, double Y, int Time, int Index)? _lastClick;

    // 押したままの TextField（player.rs:1810-1815 の pressed: 押下で当たった物。離すと None: :1891）。押したままの移動が読む。
    private TextField? _pressedField;

    // マウスの押下（Host が MOUSE_DOWN を配る前に呼ぶ）。player.rs:1795-1812・:1890-1910: クリックの数を数え、押した物（当たり判定の結果）へ
    // Press を配り（TextField は選択を置く: edit_text.rs:3043-3048 → TextField.Press）、フォーカスを動かしてから（:1949-1972
    // update_focus_on_mouse_press → focus_tracker.rs:99-121 set_by_mouse）、AS3 の MOUSE_DOWN を配る。押した物が TextField ならそこへ
    // （AVM2 の TextField はどれも押下でフォーカスを取る: edit_text.rs:3167-3169）、そうでなければフォーカスを外す（押した物がフォーカスを
    // 取れない物か stage なら None）。同じ物を押したときも、選択は置き直す。
    [As3PartialStub("選べないタイムラインの TextField・図形・回転か傾きか z のある Bitmap・拡大か回転か z のある TextField の押下の当たり判定")]
    public void __as3_PressMouse()
    {
        var environment = __as3_environment;
        int x = environment.StageMouseXTwips, y = environment.StageMouseYTwips;
        int clickIndex = CountClick(environment);
        var field = PickTextField(x, y);
        field?.Press(clickIndex, LayoutX(field, x));
        _pressedField = field;
        focus = field;
    }

    // マウスの離し（player.rs:1891: 押したままの物を None にする）。
    public void __as3_ReleaseMouse() => _pressedField = null;

    // マウスの移動（Host が、ステージのマウスの位置を変える前に呼ぶ。MouseMove の clip event は位置の更新の前に配られるので、1 つ前の移動の
    // 位置で選ぶ: player.rs:1316-1319・:1402-1410）。押したままの TextField が stage の表示リストにあれば、その位置まで範囲を広げる
    // （MouseMove は stage から子へ配る clip event: interactive.rs:229-256・events.rs:365-375 → edit_text.rs:3061-3068）。
    public void __as3_MoveMouse()
    {
        if (_pressedField is not { } field || !IsOnStage(field)) return;
        field.Drag(LayoutX(field, __as3_environment.StageMouseXTwips));
    }

    // input.rs:283-301: 前の押下から 500 ms 未満で、位置の差の 2 乗が 4 未満なら、前の数 + 1。ほかは 0。
    private int CountClick(FlashEnvironment environment)
    {
        double x = environment.StageMouseX, y = environment.StageMouseY;
        int time = AsGlobal.getTimer(environment);
        int index = _lastClick is { } last && Math.Abs(time - last.Time) < 500 && (last.X - x) * (last.X - x) + (last.Y - y) * (last.Y - y) < 4
            ? last.Index + 1
            : 0;
        _lastClick = (x, y, time, index);
        return index;
    }

    // stage の x（twips）を、欄の文字の置き場の x（枠の左の辺 + 余白: edit_text.rs:779-807 layout_to_local_matrix）へ。
    private static int LayoutX(TextField field, int stageXTwips) => stageXTwips - (WorldTranslation(field).X + field.__as3_bounds.XMin + GutterTwips);

    private bool IsOnStage(DisplayObject node)
    {
        for (DisplayObject? at = node; at is not null; at = at.parent)
            if (ReferenceEquals(at, this)) return true;
        return false;
    }

    // Tab（player.rs:1362-1371 → focus_tracker.rs:309-338 cycle）: 表示リストの順（container.rs:527-549 fill_tab_order: 子を順に、Tab で
    // 移れる物なら足してから、容器なら中へ）に、Tab で移れる物（編集できる TextField: edit_text.rs:3176-3186）を集める。枠の左上の 6y + x
    // （twips）の順に並べ、同じ値は最初の物だけ残し（focus_tracker.rs:440-461 sort_with・:505-534 AutomaticTabOrdering）、今のフォーカスの次
    // （Shift で前。終わりの次は最初）か、フォーカスが列に無ければ最初へ移す。AVM2 は選択を変えない（:252-268 update_edittext_selection）。
    [As3PartialStub("拡大・回転・z のある TextField の Tab の順")]
    public void __as3_CycleFocus(bool reverse)
    {
        var order = new List<(TextField Field, long Key)>();
        CollectTabbable(this, RenderMatrix.Identity, order);
        var sorted = order.OrderBy(entry => entry.Key).ToList();   // 安定（Rust の sort_by_cached_key も安定）
        var fields = sorted.Where((entry, i) => i == 0 || entry.Key != sorted[i - 1].Key).Select(entry => entry.Field).ToList();
        if (reverse) fields.Reverse();
        if (fields.Count == 0) return;
        int current = focus is TextField focused ? fields.IndexOf(focused) : -1;
        focus = current >= 0 && current + 1 < fields.Count ? fields[current + 1] : fields[0];
    }

    private static void CollectTabbable(DisplayObjectContainer container, RenderMatrix matrix, List<(TextField, long)> order)
    {
        foreach (var child in container.__as3_children)
        {
            var childMatrix = matrix.Times(child.LocalMatrix);
            if (child is TextField { type: TextFieldType.INPUT } field)
            {
                var (x, y) = Translation(field, childMatrix);
                order.Add((field, (long)(y + field.__as3_bounds.YMin) * 6 + x + field.__as3_bounds.XMin));
            }
            if (child is DisplayObjectContainer inner) CollectTabbable(inner, childMatrix, order);
        }
    }

    // 押した所の物が TextField ならその欄。当たる TextField が表示リストに 1 つも無ければ、押した物は TextField でないので、当たり判定の要る
    // ほかの形（図形）を調べずに null にする。
    private TextField? PickTextField(int x, int y) => AnyTextFieldAt(this, RenderMatrix.Identity, x, y) ? Pick(this, RenderMatrix.Identity, x, y) as TextField : null;

    private static bool AnyTextFieldAt(DisplayObjectContainer container, RenderMatrix matrix, int x, int y) => container.__as3_children.Any(child =>
    {
        var childMatrix = matrix.Times(child.LocalMatrix);
        return child switch
        {
            TextField field => Contains(field.__as3_bounds, Translation(field, childMatrix), x, y),
            DisplayObjectContainer inner => AnyTextFieldAt(inner, childMatrix, x, y),
            _ => false,
        };
    });

    // 当たり判定（movie_clip.rs:3120-3260 mouse_pick_avm2。stage は player.rs:3251-3278 run_mouse_pick: 子を上から）: 子を、InteractiveObject を
    // 先に、それぞれ上から見る。TextField は枠（edit_text.rs:3096-3123 → display_object.rs:2645-2668 の枠の判定。辺を含む: swf の
    // Rectangle::contains）で当たり、容器は中を見る。InteractiveObject でない子（Bitmap・図形）が当たれば、その容器が当たる。戻りは当たった
    // InteractiveObject（無ければ null）。
    private static InteractiveObject? Pick(DisplayObjectContainer container, RenderMatrix matrix, int x, int y)
    {
        var children = container.__as3_children;
        for (int i = children.Count - 1; i >= 0; i--)
        {
            if (children[i] is not InteractiveObject child) continue;
            var childMatrix = matrix.Times(child.LocalMatrix);
            switch (child)
            {
                case TextField field when Contains(field.__as3_bounds, Translation(field, childMatrix), x, y):
                    // 選べる物か、静的でない物（AS3 が作った物）が当たる。タイムラインの選べない欄は、DefineEditText の WAS_STATIC の旗で決まる。
                    if (field.selectable || field.__as3_timelineCharacter is null) return field;
                    throw new AsNotImplementedException("選べないタイムラインの TextField の押下の当たり判定（WAS_STATIC の旗）");
                case DisplayObjectContainer inner when Pick(inner, childMatrix, x, y) is { } hit:
                    return hit;
            }
        }
        for (int i = children.Count - 1; i >= 0; i--)
        {
            var child = children[i];
            if (child is InteractiveObject) continue;
            var childMatrix = matrix.Times(child.LocalMatrix);
            bool hit = child switch
            {
                Bitmap bitmap => Contains(BitmapBounds(bitmap, childMatrix), (0, 0), x, y),
                _ => throw new AsNotImplementedException($"{child.GetType().Name} の押下の当たり判定"),
            };
            if (hit) return container;
        }
        return null;
    }

    // Bitmap の枠（bitmap.rs:304-311 self_bounds = (0, 0)-(幅, 高さ)。画像が無ければ 0×0）を行列で写す（render/src/matrix.rs:226-245: 角を
    // f32 で写して偶数丸めの int にし、移動を足す）。拡大・縮小（対角の線形部）だけ。
    private static TwipsRect BitmapBounds(Bitmap bitmap, RenderMatrix matrix)
    {
        if (bitmap.__as3_is3D || matrix.B != 0 || matrix.C != 0) throw new AsNotImplementedException("回転・傾き・z のある Bitmap の押下の当たり判定");
        int width = Twips.FromPixels(bitmap.bitmapData?.width ?? 0), height = Twips.FromPixels(bitmap.bitmapData?.height ?? 0);
        int x0 = matrix.Tx, x1 = unchecked(RenderMatrix.RoundToI32(matrix.A * width) + matrix.Tx);
        int y0 = matrix.Ty, y1 = unchecked(RenderMatrix.RoundToI32(matrix.D * height) + matrix.Ty);
        return new TwipsRect(Math.Min(x0, x1), Math.Max(x0, x1), Math.Min(y0, y1), Math.Max(y0, y1));
    }

    private static bool Contains(TwipsRect bounds, (int X, int Y) offset, int x, int y) =>
        x >= bounds.XMin + offset.X && x <= bounds.XMax + offset.X && y >= bounds.YMin + offset.Y && y <= bounds.YMax + offset.Y;

    // TextField の位置（線形部が単位の行列の移動。拡大・回転・z のある物は部分の印）。
    private static (int X, int Y) Translation(TextField field, RenderMatrix matrix) =>
        !field.__as3_is3D && matrix is { A: 1, B: 0, C: 0, D: 1 } ? (matrix.Tx, matrix.Ty)
            : throw new AsNotImplementedException("拡大・回転・z のある TextField の押下・Tab");

    private static (int X, int Y) WorldTranslation(DisplayObject node)
    {
        var chain = new List<DisplayObject>();
        for (DisplayObject? at = node; at is not null; at = at.parent) chain.Add(at);
        var matrix = RenderMatrix.Identity;
        for (int i = chain.Count - 1; i >= 0; i--) matrix = matrix.Times(chain[i].LocalMatrix);
        return Translation((TextField)node, matrix);
    }
}
