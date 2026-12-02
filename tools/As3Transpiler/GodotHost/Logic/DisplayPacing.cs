namespace As3Transpiler.GodotHost;

// 表示の選び方（Godot での起動の設計 §6「表示の補間（GodotHost の分）」。plan「GodotHost の 60fps 表示」§2 の 7。tests でも同じソースをコンパイル
// する）。物理の 1 回（Tick）の後の描画を数え、最初の IntermediateDraws 回は中間の絵、残りは今の絵を出す（1 回の描画の前に Tick が 2 回あれば、
// 後の Tick から数える）。refreshRate は画面のリフレッシュレート（Godot の DisplayServer.ScreenGetRefreshRate。取れないときは -1）。
public sealed class DisplayPacing(double refreshRate)
{
    // ⌊R ÷ 60⌋（1 Tick の描画の回数の半分。60Hz で 1、30Hz で 0）。R は一番近い整数の Hz にする（Windows の Godot は 59.94 などの分数を返す）。
    // 取れない（0 以下）なら 60Hz とみなす。
    public int IntermediateDraws { get; } = refreshRate > 0 ? (int)Math.Round(refreshRate) / 60 : 1;

    private int _draws;

    // 物理の 1 回（HostTick.Run）の後。
    public void Tick() => _draws = 0;

    // 描画の 1 回: 中間の絵を出すなら true。
    public bool Draw()
    {
        if (_draws >= IntermediateDraws) return false;
        _draws++;
        return true;
    }
}
