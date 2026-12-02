using As3Transpiler.Host;
using As3Transpiler.Runtime;

namespace As3Transpiler.GodotHost;

// ヘッドレスの判定ログと、止まった所の表示の文（Godot に依らない。tests でも同じソースをコンパイルする）。
public static class StageReport
{
    // 表示リストの上の 2 段（stage の子と、その子の子）の型の名前。例 `Main[TitleScreen]`。タイムラインの名前の付いた子は `型(名前)`。
    public static string Summary(Stage stage) => string.Join(", ", stage.__as3_children.Select(child =>
        Name(child) + (child is DisplayObjectContainer { __as3_children.Count: > 0 } container
            ? "[" + string.Join(", ", container.__as3_children.Select(Name)) + "]"
            : "")));

    // 画面の型: 文書クラス（stage の最初の子）の子のうち、手前の TitleScreen か PlayScreen（原作 Main は addChildAt で画面を置く:
    // Main.as:281・:311・:322・:373）。無ければ "なし"。
    public static string Screen(Stage stage) =>
        stage.__as3_children.FirstOrDefault() is DisplayObjectContainer document
        && document.__as3_children.LastOrDefault(child => child.GetType().Name is "TitleScreen" or "PlayScreen") is { } screen
            ? screen.GetType().Name
            : "なし";

    // 止まった所（Host の HeadlessRunner と同じ形。原作の位置は生成物の #line から）。
    public static IReadOnlyList<string> StopLines(HostStop stop) =>
    [
        $"[止] F{stop.Frame} {stop.Kind}: {stop.Message}",
        $"      原作の位置（内→外）: {string.Join(" ← ", stop.As3Frames.Take(12))}",
        $"      Runtime の位置: {string.Join(" ← ", stop.RuntimeFrames.Take(4))}",
    ];

    // 捕まえられなかった AS3 の Error（止まらない）。止まりと同じく原作の位置と Runtime の位置を書く（Host の HeadlessRunner と同じ形。
    // 位置は投げられた例外から読む: FlashUncaughtError）。
    public static IReadOnlyList<string> ErrorLines(int frame, FlashUncaughtError error)
    {
        var where = HeadlessRunner.Describe(frame, error.Thrown);
        return
        [
            $"[AS3 の Error] F{frame} {error.Context}: {error.Error.name} #{error.Error.errorID} {error.Error.message}",
            $"      原作の位置（内→外）: {string.Join(" ← ", where.As3Frames.Take(12))}",
            $"      Runtime の位置: {string.Join(" ← ", where.RuntimeFrames.Take(4))}",
        ];
    }

    private static string Name(DisplayObject node) => node.GetType().Name + (node.__as3_timelineName is { } name ? $"({name})" : "");
}
