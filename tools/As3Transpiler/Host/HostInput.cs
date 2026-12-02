namespace As3Transpiler.Host;

// Host へ渡す入力（Godot での起動の設計 §4.1「入力のイベント」。plan §3 の契約 1）。RunFrame が、フレームの Idle の段で渡された順に配る。
public abstract record HostInput;

// キーの押し・離し。keyCode・charCode は Flash の値（原作が見るのは keyCode と altKey: Main.as:378-516）。配る先は stage.focus があれば
// そこ、無ければ stage（bubbles）。
public sealed record KeyInput(bool Down, uint KeyCode, uint CharCode = 0, bool AltKey = false, bool CtrlKey = false, bool ShiftKey = false) : HostInput;

// ポインターの位置（ステージの整数の座標。イベントは無い。原作は毎フレーム stage.mouseX・mouseY を読む）。
public sealed record PointerMoveInput(int X, int Y) : HostInput;

// ボタンの押し・離し（MOUSE_DOWN・MOUSE_UP を stage へ）。
public sealed record PointerButtonInput(bool Down) : HostInput;

// 窓へ入る・出る（MOUSE_OVER・MOUSE_OUT を stage へ）。
public sealed record PointerPresenceInput(bool Inside) : HostInput;

// 窓の活性（ACTIVATE・DEACTIVATE を stage へ）。
public sealed record ActivationInput(bool Active) : HostInput;

// ホストが読んだ OS のクリップボードの中身（環境の Clipboard へ入れる。入力欄の Paste が読む）。GodotHost は、貼り付け先のある貼り付けのキー
// （Ctrl+V）の前に足す（plan「実機プレイで B10 まで」§3・Task 6。InputQueue.Key）。
public sealed record ClipboardInput(string Text) : HostInput;
