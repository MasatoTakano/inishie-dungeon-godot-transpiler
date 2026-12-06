using As3Transpiler.Host;
using As3Transpiler.Runtime;

namespace As3Transpiler.GodotHost;

// 毎 Tick（物理 30Hz の 1 回）の Godot に依らない部分（Godot での起動の設計 §6「毎 Tick」。tests でも同じソースをコンパイルする）。
// HostMain は物理の 1 回ごとに Run を 1 回呼び、返った値を Godot へ写す（音の再生 → カーソル → 文字 → 写し。Texture は描画ごとに今の絵か中間の絵を
// 選んで写す: DisplayPacing）。interpolation は表示の補間（設計 §6「表示の補間（GodotHost の分）」。Host の記録の口に付けた物。入り切りは HostMain が
// Tick の前に変える。切の Tick は中間の絵を作らず、広い絵の今は出る）。
public sealed class HostTick(FlashHost host, AudioSchedule audio, Action<string> log, DisplayInterpolation interpolation)
{
    private string _summary = "";

    // 溜めた入力で RunFrame（入力 → 完了 → 段 → SOUND_COMPLETE）→ そのフレームの捕まえられなかった AS3 の Error（位置も）と trace をログへ → 音の口の
    // 更新（Runtime が SOUND_COMPLETE を配ったのと同じフレームで、口の再生を止める: AudioSchedule）→ カーソル → 表示リストの上の 2 段
    // （変わったとき）をログへ → 合成（今の絵）→ Tick の終わり（中間の絵〔補わない Tick は今の絵と同じ物。補間が切の Tick は null〕と広い絵）。止まった
    // （未実装か AS3 でない例外）ときは例外が外へ出る（HostMain が止まった所にする）。
    // 合成は stage.quality が low のときだけ実装してある（Runtime の部分の印。原作は Main.as:212 で最初のフレームの構築の中で low にする）。
    // low になる前（Main の構築が :212 より前で AS3 の Error で抜けたとき）は、飛ばさずにその印で止まる（未実装を黙って通さない: plan §1）。
    public TickOutput Run(IReadOnlyList<HostInput> inputs)
    {
        var result = host.RunFrame(inputs);
        foreach (var error in result.UncaughtErrors)
            foreach (string line in StageReport.ErrorLines(result.Frame, error)) log(line);
        foreach (string line in result.Traces) log($"[trace] F{result.Frame} {line}");
        var sound = audio.Update();
        var stage = host.Environment.Stage;
        string cursor = StageOutput.CursorShape(host.Environment.Mouse.cursor);
        string summary = StageReport.Summary(stage);
        if (summary != _summary)
        {
            _summary = summary;
            log($"[画面] F{result.Frame} {summary}");
        }
        var composed = host.Compose();
        var display = interpolation.EndTick(result.Frame, composed, host.Compose);
        return new TickOutput(result.Frame, sound, cursor, composed, display.Intermediate, display.Wide, display.WideIntermediate);
    }
}

// 1 回の Tick の結果（Cursor は Godot の Input.CursorShape の名前。Stage は今の絵、Intermediate は前と今の Tick の中間の絵で、補間が切の Tick は null。
// Wide・WideIntermediate は広い絵の今と中間で、作らない Tick〔段 0・タイトルほか〕は null: plan 2026-12-03-wide-map-view §1.5）。
public sealed record TickOutput(int Frame, AudioUpdate Sound, string Cursor, ComposedStage Stage, ComposedStage? Intermediate, WideStage? Wide,
    WideStage? WideIntermediate);
