namespace As3Transpiler.GodotHost;

// 窓のキーの行き先。Pass は Host へ渡す。ほかはホストが取り、Host へ渡さない（Taken は取るだけ）。
public enum WindowKey { Pass, Taken, NextScale, ToggleFullscreen }

// ホストの窓のキー（Godot に依らない。tests でも同じソースをコンパイルする。設計 §6「窓の拡大」）: F10 は窓を次の整数倍へ、Alt+Enter は
// 全画面と窓の切り替え。取ったキーは、押し・OS の自動リピート・離しとも Host へ渡さない（原作はほかのキーの KEY_UP で arrow_key = 0 に
// する: Main.as:464-516。離しだけ渡すと移動が止まる）。引数のキーは Godot.Key の列挙の名前（FlashKeys と同じ）。
public sealed class WindowKeys
{
    // 今押している Enter を Alt+Enter として取ったか（Alt を先に離しても、その Enter の離しまで取る）。
    private bool _enterTaken;

    public WindowKey Key(string godotKey, bool pressed, bool echo, bool alt)
    {
        switch (godotKey)
        {
            case "F10":
                return pressed && !echo ? WindowKey.NextScale : WindowKey.Taken;
            case "Enter" or "KpEnter":
                if (pressed && !echo)
                {
                    _enterTaken = alt;
                    return alt ? WindowKey.ToggleFullscreen : WindowKey.Pass;
                }
                bool taken = _enterTaken;
                if (!pressed) _enterTaken = false;
                return taken ? WindowKey.Taken : WindowKey.Pass;
            default:
                return WindowKey.Pass;
        }
    }

    // F10 の次の倍率: 収まる最大までは 1 つ上、その次は 1 倍。room は、画面の使える範囲から窓の枠を引いた大きさ。
    public static int NextScale(int current, int roomWidth, int roomHeight) =>
        current < StageView.Fit(roomWidth, roomHeight).Scale ? current + 1 : 1;
}
