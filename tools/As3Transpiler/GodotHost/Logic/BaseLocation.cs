namespace As3Transpiler.GodotHost;

// 基準の場所（assets/・bgm/・data/ を読む所。plan「配布物」§1.1・§1.5、plan「Linux・macOS 対応」§1.3。Godot に依らない）: 書き出した
// 実行ファイル（Godot の機能 template）では実行ファイルのフォルダ（配布物を展開したフォルダ）。ただし macOS の .app の中
// （<名前>.app/Contents/MacOS/<実行ファイル>）なら、その .app のあるフォルダ。godot --path で動かすときは res://（tools/As3Transpiler/GodotHost）
// から 3 つ上（リポジトリのルート）。HostMain が OS.HasFeature("template")・OS.GetExecutablePath()・res:// の絶対パスを渡す。
public static class BaseLocation
{
    public static string Resolve(bool exported, string executablePath, string projectPath)
    {
        if (!exported) return Path.GetFullPath(Path.Combine(projectPath, "../../.."));
        var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(executablePath))!);
        return directory is { Name: "MacOS", Parent: { Name: "Contents", Parent: { } app } } && app.Name.EndsWith(".app", StringComparison.Ordinal)
            ? app.Parent!.FullName
            : directory.FullName;
    }
}
