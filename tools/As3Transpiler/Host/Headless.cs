using System.Diagnostics;
using System.Globalization;
using As3Transpiler.Runtime;

namespace As3Transpiler.Host;

// ヘッドレスの台本（入力の列。plan §3 の契約 1）。1 行に「フレーム 命令 [引数…]」（`#` から行末はコメント）。フレームは RunFrame の
// 番号（1 始まり）で、そのフレームの Idle の段で行の順に配る。命令: move x y・down・up・enter・leave・key keyCode [charCode] [alt] [ctrl]
// [shift]・keyup（key と同じ）・activate・deactivate・clipboard [中身]。キーの修飾の旗は語があれば真（GodotHost の遊びの記録の行: plan
// 「実機プレイで B10 まで」§3）。クリップボードの中身は UTF-8 の百分率の符号（Uri.EscapeDataString。空白・#・改行も 1 語になる）で、空なら
// 語を書かない（Task 6）。`end N` は N フレームまで回す（無ければ最後の入力のフレーム）。
// 座標とフレームは、生成物の状態（階段・NPC の位置）を読んで決めた値を書く（設計 §7。台本が状態を読む命令は持たない）。
public sealed class HeadlessScript
{
    private readonly Dictionary<int, List<HostInput>> _inputs;

    private HeadlessScript(Dictionary<int, List<HostInput>> inputs, int endFrame)
    {
        _inputs = inputs;
        EndFrame = endFrame;
    }

    public int EndFrame { get; }

    public IReadOnlyList<HostInput> InputsAt(int frame) => _inputs.TryGetValue(frame, out var list) ? list : [];

    public static HeadlessScript Parse(string text)
    {
        var inputs = new Dictionary<int, List<HostInput>>();
        int? end = null;
        int last = 0;
        int lineNumber = 0;
        foreach (string rawLine in text.Split('\n'))
        {
            lineNumber++;
            string line = rawLine;
            int comment = line.IndexOf('#');
            if (comment >= 0) line = line[..comment];
            var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            FormatException Error(string message) => new($"台本の {lineNumber} 行: {message}（{rawLine.Trim()}）");
            int Number(int index) => index < words.Length && int.TryParse(words[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? value : throw Error($"{index + 1} 語目が整数でありません");
            // keyCode の後は、整数なら charCode、残りは修飾の旗の語（alt・ctrl・shift）。
            KeyInput Key(bool down)
            {
                int flags = words.Length > 3 && int.TryParse(words[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ? 4 : 3;
                var names = words[flags..];
                if (names.Any(name => name is not ("alt" or "ctrl" or "shift"))) throw Error("キーの修飾の旗は alt・ctrl・shift");
                return new KeyInput(down, (uint)Number(2), flags == 4 ? (uint)Number(3) : 0, names.Contains("alt"), names.Contains("ctrl"), names.Contains("shift"));
            }
            if (words[0] == "end")
            {
                if (words.Length != 2) throw Error("end は「end フレーム」");
                end = Number(1);
                continue;
            }
            int frame = Number(0);
            if (frame < 1) throw Error("フレームは 1 以上");
            HostInput input = (words.Length > 1 ? words[1] : "") switch
            {
                "move" when words.Length == 4 => new PointerMoveInput(Number(2), Number(3)),
                "down" when words.Length == 2 => new PointerButtonInput(true),
                "up" when words.Length == 2 => new PointerButtonInput(false),
                "enter" when words.Length == 2 => new PointerPresenceInput(true),
                "leave" when words.Length == 2 => new PointerPresenceInput(false),
                "key" when words.Length >= 3 => Key(true),
                "keyup" when words.Length >= 3 => Key(false),
                "activate" when words.Length == 2 => new ActivationInput(true),
                "deactivate" when words.Length == 2 => new ActivationInput(false),
                "clipboard" when words.Length is 2 or 3 => new ClipboardInput(words.Length == 3 ? Uri.UnescapeDataString(words[2]) : ""),
                _ => throw Error("知らない命令か引数の数の誤り"),
            };
            if (!inputs.TryGetValue(frame, out var list)) inputs[frame] = list = new();
            list.Add(input);
            last = Math.Max(last, frame);
        }
        return new HeadlessScript(inputs, end ?? last);
    }
}

// 止まった所（例外・原作の位置・フレーム）。As3Frames は生成物の #line から取った原作の行（内 → 外）、RuntimeFrames は Runtime と Host
// （Flash Player の役。入力の配送で投げた例外は Host の中: plan「実機プレイで B10 まで」の Task 6）の位置。
public sealed record HostStop(int Frame, string Kind, string Message, IReadOnlyList<string> As3Frames, IReadOnlyList<string> RuntimeFrames, Exception Exception);

// 台本の実行の結果。FramesRun は Host が実行したフレームの数（止まったフレームを含む）。
public sealed record HeadlessReport(int FramesRun, HostStop? Stop, IReadOnlyList<FlashUncaughtError> UncaughtErrors);

// 台本でヘッドレスに回す（テストとコマンドラインが使う）。止まったら、そこで終える（Host は止まったまま）。compose なら、GodotHost と同じく
// 各フレームの後に画面を合成し（FlashHost.Compose。GodotHost の HostTick と同じ DisplayComposition）、合成の中の未実装も止まりにする
// （遊びの記録の再生が GodotHost と同じ所で止まる: plan「実機プレイで B10 まで」§6 の Task 1 の差）。interpolation（記録の口として Host に付けた物）が
// あれば、合成の後に中間の絵も作る（設計 §6「表示の補間」）。
public static class HeadlessRunner
{
    public static HeadlessReport Run(FlashHost host, HeadlessScript script, int? untilFrame = null, Action<string>? log = null, bool compose = false,
        DisplayInterpolation? interpolation = null)
    {
        int last = untilFrame ?? script.EndFrame;
        int errorsBefore = host.UncaughtErrors.Count;
        while (host.Frame < last)
        {
            int frame = host.Frame + 1;
            try
            {
                var result = host.RunFrame(script.InputsAt(frame));
                foreach (var error in result.UncaughtErrors)
                {
                    // 止まらないが、止まりと同じく原作の位置と Runtime の位置を書く（Task 6 が次に直す所を記録から決める）。位置は投げられた
                    // 例外から読む（包んだ Error は投げていないのでスタックトレースを持たない: FlashUncaughtError）。
                    var where = Describe(frame, error.Thrown);
                    log?.Invoke($"[AS3 の Error] F{frame} {error.Context}: {error.Error.name} #{error.Error.errorID} {error.Error.message}");
                    log?.Invoke($"      原作の位置（内→外）: {string.Join(" ← ", where.As3Frames.Take(12))}");
                    log?.Invoke($"      Runtime の位置: {string.Join(" ← ", where.RuntimeFrames.Take(4))}");
                }
                foreach (string line in result.Traces) log?.Invoke($"[trace] F{frame} {line}");
                if (compose)
                {
                    var current = host.Compose();
                    interpolation?.EndTick(frame, current, host.Compose);
                }
            }
            catch (Exception exception)
            {
                var stop = Describe(frame, exception);
                log?.Invoke($"[止] F{stop.Frame} {stop.Kind}: {stop.Message}");
                log?.Invoke($"      原作の位置（内→外）: {string.Join(" ← ", stop.As3Frames.Take(12))}");
                log?.Invoke($"      Runtime の位置: {string.Join(" ← ", stop.RuntimeFrames.Take(4))}");
                return new HeadlessReport(host.Frame, stop, host.UncaughtErrors.Skip(errorsBefore).ToArray());
            }
        }
        return new HeadlessReport(host.Frame, null, host.UncaughtErrors.Skip(errorsBefore).ToArray());
    }

    // 例外の種類と、スタックトレースの原作の行（生成物の #line。PDB が要る）・Runtime と Host の位置。
    public static HostStop Describe(int frame, Exception exception)
    {
        string kind = exception switch
        {
            AsNotImplementedException => "Runtime の未実装（AsNotImplementedException）",
            AsError error => $"AS3 の Error（{error.name} #{error.errorID}）",
            _ => $".NET の例外（{exception.GetType().Name}）",
        };
        var as3 = new List<string>();
        var runtime = new List<string>();
        foreach (var stackFrame in new StackTrace(exception, true).GetFrames())
        {
            var method = stackFrame.GetMethod();
            string? file = stackFrame.GetFileName();
            string where = $"{method?.DeclaringType?.Name}.{method?.Name}";
            if (file is not null && file.EndsWith(".as", StringComparison.Ordinal))
                as3.Add($"{Path.GetFileName(file)}:{stackFrame.GetFileLineNumber()}（{where}）");
            else if (method?.DeclaringType?.Assembly is { } assembly && (assembly == typeof(AsOps).Assembly || assembly == typeof(HeadlessRunner).Assembly))
                runtime.Add(file is null ? where : $"{where} {Path.GetFileName(file)}:{stackFrame.GetFileLineNumber()}");
        }
        return new HostStop(frame, kind, exception.Message, as3, runtime, exception);
    }
}
