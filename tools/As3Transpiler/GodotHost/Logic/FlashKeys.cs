namespace As3Transpiler.GodotHost;

// Godot のキー → Flash の keyCode（Windows の仮想キーの番号。Godot に依らない。tests でも同じソースをコンパイルする）。
// 引数は Godot.Key の列挙の名前（`InputEventKey.Keycode.ToString()`。英字は "A"〜"Z"、数字は "Key0"〜"Key9"）。
// 原作が keyCode で見分けるのは、矢印（37〜40）・WASD・数字 1〜4・Esc・Q・E・Z・X・Space・L・G・Delete・Backspace・Alt（Main.as:378-462 の
// KeyDownFunc）と、KEY_UP で何もしない Delete・数字 0〜8・Space・Q・E（:464-516 の KeyUpFunc）。ほかのキーは、KEY_DOWN では Alt の旗の
// ほかに何もせず、KEY_UP では arrow_key = 0 にするだけなので、0 でも原作の keyCode でも同じ結果になる（Godot の句読点の値〔Period = 46
// ほか〕は Flash の keyCode と違うので通さない）。表は手書き版（Scripts/Player/LiveInputSource.cs の FlashKeyCode。リンクしない）と同じに、
// 入力欄の編集のキー Home（36）・End（35）を足した（Host の FlashHost.TypeIntoFocus が読む。原作の 2 つの関数は何もしない）。
// 文字の番号（charCode）は Godot の Unicode を HostMain が渡す（入力欄へ入れる字。原作の 2 つの関数は読まない）。
public static class FlashKeys
{
    public static uint KeyCode(string godotKey) => godotKey switch
    {
        [var letter] when letter is >= 'A' and <= 'Z' => letter,
        ['K', 'e', 'y', var digit] when digit is >= '0' and <= '9' => digit,
        "Space" => 32,
        "Left" => 37,
        "Up" => 38,
        "Right" => 39,
        "Down" => 40,
        "Delete" => 46,
        "Backspace" => 8,
        "Escape" => 27,
        "Alt" => 18,
        "Shift" => 16,
        "Ctrl" => 17,
        "Enter" => 13,
        "Tab" => 9,
        "Home" => 36,
        "End" => 35,
        _ => 0,
    };
}
