namespace As3Transpiler.GodotHost;

// 基準の場所（assets/・bgm/・data/ を読む所。plan「配布物」§1.1・§1.5、plan「Linux・macOS 対応」§1.3・§1.10。Godot に依らない）: 書き出した
// 実行ファイル（Godot の機能 template）では実行ファイルのフォルダ（配布物を展開したフォルダ）。ただし macOS の .app の中
// （<名前>.app/Contents/MacOS/<実行ファイル>）なら、その .app のあるフォルダ。godot --path で動かすときは res://（tools/As3Transpiler/GodotHost）
// から 3 つ上（リポジトリのルート）。HostMain が OS.HasFeature("template")・OS.GetExecutablePath()・res:// の絶対パスを渡す。macOS が .app を
// 写して動かしているとき（App Translocation）は、HostMain が実行ファイルのパスを元の .app の中の物（InApp）へ戻してから渡す。写されているかは
// 公開でない関数で調べるので、見かけの基準の場所に資産が無いとき（HasAssets が偽）だけ調べる。
public static class BaseLocation
{
    // 基準の場所に資産（抽出の道具が書く assets/images と assets/sounds）があるか。
    public static bool HasAssets(string root) =>
        Directory.Exists(Path.Combine(root, "assets", "images")) && Directory.Exists(Path.Combine(root, "assets", "sounds"));

    public static string Resolve(bool exported, string executablePath, string projectPath)
    {
        if (!exported) return Path.GetFullPath(Path.Combine(projectPath, "../../.."));
        return Path.GetDirectoryName(AppBundle(executablePath) ?? Path.GetFullPath(executablePath))!;
    }

    // 実行ファイルが <名前>.app/Contents/MacOS/<実行ファイル> なら、その .app のパス。ほかは null。
    public static string? AppBundle(string executablePath)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(executablePath))!);
        return directory is { Name: "MacOS", Parent: { Name: "Contents", Parent: { } app } } && app.Name.EndsWith(".app", StringComparison.Ordinal)
            ? app.FullName
            : null;
    }

    // .app の中の実行ファイル（AppBundle が null でない物）を、別の .app（写した元）の中の同じ実行ファイルへ置き換えたパス。
    public static string InApp(string executablePath, string app) =>
        Path.GetFullPath(Path.Combine(app, "Contents", "MacOS", Path.GetFileName(executablePath)));
}
