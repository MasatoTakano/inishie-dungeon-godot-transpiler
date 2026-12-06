namespace As3Transpiler.GodotHost;

// ホストのキーの行き先。Pass は Host へ渡す。ほかはホストが取り、Host へ渡さない（Taken は取るだけ）。
public enum HostKey { Pass, Taken, ToggleInterpolation, NextViewRange, NextScale, ToggleFps, ToggleFullscreen }

// ホストのキー（Godot に依らない。tests でも同じソースをコンパイルする。設計 §6「ホストのキー」）: F8 は表示の補間の入り切り（plan「補間の F8 の
// 切り替えと AOT の検討」§2 の 1）、F9 はマップの表示範囲を次の段へ（Host の ViewRange。plan 2026-12-03-wide-map-view）、F10 は窓を次の整数倍へ、
// F11 と F12 は fps の表示の入り切り（F12 は macOS のため。macOS は F11 に初めの設定で「デスクトップを表示」が割り当てられ、ゲームに届かない:
// plan「Linux・macOS 対応」M9）、Alt+Enter は全画面と窓の切り替え。取ったキーは、押し・OS の自動リピート・離しとも Host へ渡さない（原作は
// ほかのキーの KEY_UP で arrow_key = 0 にする: Main.as:464-516。離しだけ渡すと移動が止まる）。引数のキーは Godot.Key の列挙の名前（FlashKeys と
// 同じ）。
public sealed class HostKeys
{
    // 今押している Enter を Alt+Enter として取ったか（Alt を先に離しても、その Enter の離しまで取る）。
    private bool _enterTaken;

    public HostKey Key(string godotKey, bool pressed, bool echo, bool alt)
    {
        switch (godotKey)
        {
            case "F8":
                return pressed && !echo ? HostKey.ToggleInterpolation : HostKey.Taken;
            case "F9":
                return pressed && !echo ? HostKey.NextViewRange : HostKey.Taken;
            case "F10":
                return pressed && !echo ? HostKey.NextScale : HostKey.Taken;
            case "F11" or "F12":
                return pressed && !echo ? HostKey.ToggleFps : HostKey.Taken;
            case "Enter" or "KpEnter":
                if (pressed && !echo)
                {
                    _enterTaken = alt;
                    return alt ? HostKey.ToggleFullscreen : HostKey.Pass;
                }
                bool taken = _enterTaken;
                if (!pressed) _enterTaken = false;
                return taken ? HostKey.Taken : HostKey.Pass;
            default:
                return HostKey.Pass;
        }
    }

    // F10 の次の倍率: 収まる最大までは 1 つ上、その次は 1 倍。room は、画面の使える範囲から窓の枠を引いた大きさ。
    public static int NextScale(int current, int roomWidth, int roomHeight) =>
        current < StageView.Fit(roomWidth, roomHeight).Scale ? current + 1 : 1;
}
