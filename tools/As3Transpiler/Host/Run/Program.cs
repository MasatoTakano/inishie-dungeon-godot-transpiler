using System.Globalization;
using System.Text;
using As3Transpiler.Host;
using As3Transpiler.Runtime;

// ヘッドレスの台本の実行（Godot での起動の plan §3 の契約 1）。全ファイルの生成物の Main を、原作の資産（assets/。抽出の道具が書く）・データ
// （data/）・メモリの保存（新規開始）の Host で回し、止まった所を書く。各フレームの後に GodotHost と同じく画面を合成する（合成の中の未実装も
// 止まりにする: HeadlessRunner の compose）。
//   dotnet run --project tools/As3Transpiler/Host/Run -- [--script <台本>] [--frames <N>] [--seed <種>] [--start-time <ミリ秒>] [--save-dir <dir>]
//     [--server <URL>] [--log <ファイル>] [--interpolate]
// --server はオンラインのサーバの URL（例 http://127.0.0.1:8080/。末尾の / まで）。起動の引数（FlashVars）の server に入れ、通信の口
// （HttpNet）を持つ。送った要求の応答が着くまで次のフレームへ進まない（plan「オンラインサーバ Phase 0」の P3）。無ければ通信の口を置かない。
// --interpolate は表示の補間（設計 §6「表示の補間」）: 記録の口を付け、各フレームの合成の後に中間の絵も作り、検算が合う・合わないの変わった
// フレームと、終わりに数え（補った・今の絵で代えた Tick の数と 1 Tick の平均の時間）を書く。
// --start-time は起動の時刻（1970-01-01 UTC からのミリ秒。GodotHost の遊びの記録の先頭のコメントの値）。今の時刻（new Date()）は、これ +
// getTimer。無ければ new Date() は未実装で止まる。
// 終了コード: 最後まで回った 0、止まった 1、引数・準備の誤り 2。
Console.OutputEncoding = Encoding.UTF8;
var log = new StringBuilder();
void Log(string line)
{
    Console.WriteLine(line);
    log.AppendLine(line);
}

string? Option(string name)
{
    int index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

string repository = FindRepository();
var script = Option("--script") is { } scriptPath ? HeadlessScript.Parse(File.ReadAllText(scriptPath)) : HeadlessScript.Parse("");
int frames = Option("--frames") is { } frameText ? int.Parse(frameText, CultureInfo.InvariantCulture) : Math.Max(script.EndFrame, 300);
uint seed = Option("--seed") is { } seedText ? uint.Parse(seedText, CultureInfo.InvariantCulture) : 1;
double? startTime = Option("--start-time") is { } startText ? long.Parse(startText, CultureInfo.InvariantCulture) : null;
string? server = Option("--server");
var interpolation = args.Contains("--interpolate") ? new DisplayInterpolation(Log) : null;

// 生成物のアセンブリ（プロジェクトの参照で出力の場所へ写してある。静的には参照しない）。
System.Reflection.Assembly? generated;
try
{
    generated = System.Reflection.Assembly.Load("As3Transpiler.GeneratedAll");
}
catch (FileNotFoundException)
{
    generated = null;
}
var main = generated?.GetType("As3Transpiler.Generated.Main");
if (main is null)
{
    Console.Error.WriteLine("生成物（GeneratedAll）に Main がありません。py tools/As3Transpiler/diagnose.py で作ってください。");
    return 2;
}
Type? Classes(string name) => generated!.GetType("As3Transpiler.Generated." + name);

IFlashSave save = Option("--save-dir") is { } saveDirectory ? new FileSave(saveDirectory) : new MemorySave();
FlashHost? host = null;
host = new FlashHost(new FlashHostOptions
{
    RandomSeed = seed,
    StartTime = startTime,
    Assets = new FileAssets(Path.Combine(repository, "assets"), Classes),
    Data = new FileData(repository),
    Net = server is null ? null : new HttpNet(wait: true),
    Movie = server is null ? SwfMovieInfo.Movie : new FlashMovie(SwfMovieInfo.BytesTotal, new Dictionary<string, string> { ["server"] = server }),
    Save = save,
    Audio = new RecordingAudio(repository),
    DrawRecorder = interpolation,
    // navigateToURL の URL はログに書くだけで、ブラウザは開かない（plan「原作のリプレイ」§1.3）。
    NavigateToUrl = url => Log($"[navigateToURL] F{host!.Frame} {url}"),
});
Log($"== Host のヘッドレスの実行: 文書クラス {main.FullName}・種 {seed}・起動の時刻 {(startTime is double start ? start.ToString(CultureInfo.InvariantCulture) : "（なし）")}・{frames} フレームまで・台本 {Option("--script") ?? "（なし）"}・サーバ {server ?? "（なし）"} ==");
host.LoadDocument(main);
var report = HeadlessRunner.Run(host, script, frames, Log, compose: true, interpolation);
Log($"回したフレーム: {report.FramesRun}・捕まえられなかった AS3 の Error: {report.UncaughtErrors.Count} 件");
if (interpolation is not null) Log(interpolation.Summary());
Log($"表示リスト: {Describe(host.Environment.Stage)}");
Log(report.Stop is null ? "== 最後まで回った ==" : $"== F{report.Stop.Frame} で止まった ==");
if (Option("--log") is { } logPath) File.WriteAllText(logPath, log.ToString(), new UTF8Encoding(false));
return report.Stop is null ? 0 : 1;

static string Describe(DisplayObject node)
{
    string self = node.GetType().Name + (node.__as3_timelineName is { } name ? $"({name})" : "");
    return node is DisplayObjectContainer { __as3_children.Count: > 0 } container
        ? self + "[" + string.Join(", ", container.__as3_children.Select(Describe)) + "]"
        : self;
}

static string FindRepository()
{
    for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        if (File.Exists(Path.Combine(directory.FullName, "tools", "As3Transpiler", "frontend", "frontend.py"))) return directory.FullName;
    throw new InvalidOperationException("リポジトリのルートが見つかりません。");
}
