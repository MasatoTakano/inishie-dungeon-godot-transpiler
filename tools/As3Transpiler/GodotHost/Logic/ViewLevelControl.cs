using As3Transpiler.Host;
using As3Transpiler.Runtime;

namespace As3Transpiler.GodotHost;

// マップの表示範囲の段の持ち方と、ゲームへ段のキーを送る規則（plan 2026-12-03-wide-map-view §1.2・§1.3、plan 2026-12-05-original-replay §1.4。
// Godot に依らない）。好みの段（F9 で選ぶ。ホストの設定へ書く）と、今の段（好みの段を今の窓の倍率で選べる段へ下げた物。好みの段は変えないので、
// 窓の倍率が戻れば今の段も戻る）を持つ。ゲームの側の段（意図差分の Main.view_level）は、毎フレームの頭に KeyAt で今の段へ合わせる。原作の
// リプレイの再生中は合わせず（RePlay.rePlaying がログの段の字で Main.view_level を変え、広い絵は層の印の段で出る）、F9 も効かない。
public sealed class ViewLevelControl(int preferred)
{
    public int Preferred { get; private set; } = preferred;

    public int Current { get; private set; }

    // 窓の倍率が決まった・変わった（起動・F10・Alt+Enter）: 今の段を決め直す。
    public void Fit(int windowScale) => Current = ViewRange.FallbackFor(Preferred, windowScale);

    // F9: 今の窓の倍率で選べる次の段を好みの段にする。再生中は何もしない。
    public void Next(int windowScale, bool replaying)
    {
        if (replaying) return;
        Preferred = ViewRange.NextSelectable(Current, windowScale);
        Fit(windowScale);
    }

    // これから回す RunFrame（frame）の頭に送る段のキーの段（送らなければ null）。キーのリスナーが付くのは最初の RunFrame の構築の中
    // （Main.as:215）なので 2 フレーム目から。再生中でなく、ゲームの段が今の段と違うとき。ゲームの段が段のキーの外で変わるのは再生だけなので、
    // 送るのは起動の後・F9・窓の倍率での下げ・再生の後の 1 回ずつ（送ったキーは同じ RunFrame の入力の段で効く）。
    public int? KeyAt(int frame, GameView game) => frame >= 2 && !game.Replaying && game.Level != Current ? Current : null;

    // ゲームの側の値: 文書クラス Main の view_level（意図差分 Main.as:81）と、再生中か（myPlayScreen が null でなく、その replay_flag が真。
    // 意図差分 Main.as:458 の KeyDownFunc と同じ判定）。
    public static GameView Read(object main)
    {
        var screen = AsOps.Get(main, "myPlayScreen");
        return new(screen is not null && AsOps.ToBoolean(AsOps.Get(screen, "replay_flag")), AsOps.ToInt32(AsOps.Get(main, "view_level")));
    }
}

// ゲームの側の段の値（ViewLevelControl.Read）。
public readonly record struct GameView(bool Replaying, int Level);
