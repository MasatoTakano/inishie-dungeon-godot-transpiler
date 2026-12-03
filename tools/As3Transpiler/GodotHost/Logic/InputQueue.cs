using As3Transpiler.Host;
using As3Transpiler.Runtime;

namespace As3Transpiler.GodotHost;

// 入力の列（Godot での起動の設計 §6「入力」。Godot に依らない。tests でも同じソースをコンパイルする）。HostMain が Godot の入力のイベントと
// 窓の信号から値を取り出して呼び、届いた順に HostInput を溜める。次の RunFrame へ Take で渡し、Host が Idle の段で配る（設計 §4.1「入力の
// イベント」）。
public sealed class InputQueue
{
    private readonly List<HostInput> _inputs = new();
    private (int X, int Y)? _pointer;

    // ポインターの位置（窓の座標）。ステージの整数の座標へ戻し（StageView.ToStage）、前に溜めた位置と同じなら足さない（取り出した後も
    // 前の位置を覚える）。
    public void Move(StageView view, double windowX, double windowY)
    {
        var stage = view.ToStage(windowX, windowY);
        if (_pointer == stage) return;
        _pointer = stage;
        _inputs.Add(new PointerMoveInput(stage.X, stage.Y));
    }

    // 左ボタンの押離。押離の位置を先に足す（前と同じなら足さない）。
    public void Button(StageView view, double windowX, double windowY, bool down)
    {
        Move(view, windowX, windowY);
        _inputs.Add(new PointerButtonInput(down));
    }

    // キー。keyCode は FlashKeys の表（原作が見るキーと入力欄の編集のキーのほかは 0）、charCode は Godot の InputEventKey.Unicode（打った字。
    // 字の無いキーは 0。Host が入力欄へ入れる: FlashHost.TypeIntoFocus）、修飾の旗は Godot の旗のまま。押したままのキーの OS の自動リピートも、
    // 届いたまま KEY_DOWN として足す（間引かない。手書き版が 2026-11-25 に Flash Player 32 で観測: 約 0.5 秒の後、約 30 ms ごと。
    // Scripts/Player/LiveInputSource.cs の注）。貼り付けのキー（FlashHost.TextControlOf が Paste）は、貼り付け先があるときだけ clipboard で
    // OS のクリップボードを読み、その中身の ClipboardInput をキーの前に足す（Host はその値で貼る。外から来る値を入力の列に残し、遊びの記録の
    // 再生が同じ値で貼る: plan「実機プレイで B10 まで」§3・Task 6）。貼り付け先は、pasteTarget（呼び手が見た今のフォーカスが編集できる欄。
    // Ruffle が OS のクリップボードを読むのも、編集できる欄にフォーカスがあって Paste を回すときだけ: player.rs:1347-1356・
    // edit_text.rs:1670-1699）か、溜めている列にある左の押下・Tab の押し（配るときにフォーカスが欄へ移りうる）。
    public void Key(string godotKey, bool down, uint charCode, bool alt, bool ctrl, bool shift, bool pasteTarget, Func<string> clipboard)
    {
        var key = new KeyInput(down, FlashKeys.KeyCode(godotKey), charCode, alt, ctrl, shift);
        bool focusMayMove = _inputs.Any(input => input is PointerButtonInput { Down: true } or KeyInput { Down: true, KeyCode: 9 });
        if (FlashHost.TextControlOf(key) == TextControl.Paste && (pasteTarget || focusMayMove)) _inputs.Add(new ClipboardInput(clipboard()));
        _inputs.Add(key);
    }

    // 段のキー（マップの表示範囲の段。plan 2026-12-03-wide-map-view §1.3）: Flash の keyCode 240 + 段（ViewRange.LevelKeyCode）の KEY_DOWN を
    // 足す。意図差分の Main.KeyDownFunc（Main.as:458）が Main.view_level を段にする。KEY_UP は足さない（原作はほかのキーの KEY_UP で
    // arrow_key = 0 にする: Main.as:464-516）。遊びの記録には普通の key の行で残り、再生は記録だけで同じ段になる。
    public void ViewLevel(int level) => _inputs.Add(new KeyInput(true, ViewRange.LevelKeyCode(level)));

    // 窓へ入る・出る（窓の全体で決める）。
    public void Presence(bool inside) => _inputs.Add(new PointerPresenceInput(inside));

    // 窓のフォーカス。
    public void Activation(bool active) => _inputs.Add(new ActivationInput(active));

    // 溜めた列を届いた順に取り出して空にする。
    public HostInput[] Take()
    {
        var inputs = _inputs.ToArray();
        _inputs.Clear();
        return inputs;
    }
}
