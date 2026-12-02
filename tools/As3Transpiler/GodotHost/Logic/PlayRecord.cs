using System.Text;
using As3Transpiler.Host;
using static System.FormattableString;

namespace As3Transpiler.GodotHost;

// 遊びの記録（--record=D。plan「実機プレイで B10 まで」§3。Godot に依らない）。D に、起動のときの保存の場所の中身の写し（save-start/）、
// 各 RunFrame へ渡した入力の列（inputs.txt。Host/Run の台本の形: Host/Headless.cs）、コンソールと同じログ（log.txt）を書く。
// 強制終了でも残るよう、書くたびに書き出す。再生は save-start を新しいディレクトリへ写し、Host/Run に --script D/inputs.txt・--seed・
// --start-time・--save-dir <写し> を渡す（生成物の進みは、種・起動の時刻・保存の中身・各フレームの入力で決まる）。
public sealed class PlayRecord : IDisposable
{
    private readonly StreamWriter _inputs;
    private readonly StreamWriter _log;

    private PlayRecord(StreamWriter inputs, StreamWriter log)
    {
        _inputs = inputs;
        _log = log;
    }

    // D を作り、保存の場所の直下のファイル（FileSave が読み書きするのは直下のファイルだけ）を save-start/ へ写す。保存の場所が無ければ
    // 写しは空。inputs.txt の先頭のコメントに種・起動の時刻（1970-01-01 UTC からのミリ秒。今の時刻の口: FlashHostOptions.StartTime）・保存の
    // 場所を書く。
    public static PlayRecord Start(string directory, string saveDirectory, uint seed, long startTime)
    {
        string saveStart = Path.Combine(directory, "save-start");
        Directory.CreateDirectory(saveStart);
        if (Directory.Exists(saveDirectory))
            foreach (string file in Directory.GetFiles(saveDirectory)) File.Copy(file, Path.Combine(saveStart, Path.GetFileName(file)));
        var inputs = Open(Path.Combine(directory, "inputs.txt"));
        inputs.WriteLine(Invariant($"# GodotHost の遊びの記録: 種 {seed}・起動の時刻 {startTime}・保存の場所 {Path.GetFullPath(saveDirectory)}（起動のときの中身は save-start/）"));
        inputs.WriteLine(Invariant($"# 再生: save-start を新しいディレクトリへ写し、dotnet run --project tools/As3Transpiler/Host/Run -- --script <この台本> --seed {seed} --start-time {startTime} --save-dir <写し>"));
        inputs.Flush();
        return new PlayRecord(inputs, Open(Path.Combine(directory, "log.txt")));
    }

    private static StreamWriter Open(string path) => new(path, append: false, new UTF8Encoding(false));

    // フレームの番号と、そのフレームの RunFrame へ渡す入力（渡す前に書く: そのフレームの途中で止まっても残る）。入力の無いフレームは書かない。
    public void Frame(int frame, IReadOnlyList<HostInput> inputs)
    {
        if (inputs.Count == 0) return;
        foreach (var input in inputs) _inputs.WriteLine(Line(frame, input));
        _inputs.Flush();
    }

    public void Log(string line)
    {
        _log.WriteLine(line);
        _log.Flush();
    }

    // 終わり（--quit-at・窓の ×・止まり）。N は最後に回したフレーム（止まったときは止まったフレーム）。
    public void End(int frame)
    {
        _inputs.WriteLine(Invariant($"end {frame}"));
        _inputs.Flush();
    }

    public void Dispose()
    {
        _inputs.Dispose();
        _log.Dispose();
    }

    // HostInput を台本の 1 行にする（HeadlessScript.Parse で同じ値に戻る形。charCode は 0 なら書かず、修飾の旗は真のものだけ語を書く。
    // クリップボードの中身は UTF-8 の百分率の符号で、空なら語を書かない）。
    public static string Line(int frame, HostInput input) => input switch
    {
        PointerMoveInput move => Invariant($"{frame} move {move.X} {move.Y}"),
        PointerButtonInput button => Invariant($"{frame} {(button.Down ? "down" : "up")}"),
        PointerPresenceInput presence => Invariant($"{frame} {(presence.Inside ? "enter" : "leave")}"),
        ActivationInput activation => Invariant($"{frame} {(activation.Active ? "activate" : "deactivate")}"),
        KeyInput key => Invariant($"{frame} {(key.Down ? "key" : "keyup")} {key.KeyCode}") + (key.CharCode != 0 ? Invariant($" {key.CharCode}") : "")
            + (key.AltKey ? " alt" : "") + (key.CtrlKey ? " ctrl" : "") + (key.ShiftKey ? " shift" : ""),
        ClipboardInput clipboard => Invariant($"{frame} clipboard") + (clipboard.Text.Length > 0 ? " " + Uri.EscapeDataString(clipboard.Text) : ""),
        _ => throw new ArgumentException($"台本に書けない入力: {input}"),
    };
}
