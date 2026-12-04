namespace As3Transpiler.GodotHost;

// 基準の場所（assets/・bgm/・data/ を読む所。plan「配布物」§1.1・§1.5。Godot に依らない）: 書き出した exe（Godot の機能 template）では
// exe のフォルダ（配布物を展開したフォルダ）、godot --path で動かすときは res://（tools/As3Transpiler/GodotHost）から 3 つ上（リポジトリの
// ルート）。HostMain が OS.HasFeature("template")・OS.GetExecutablePath()・res:// の絶対パスを渡す。
public static class BaseLocation
{
    public static string Resolve(bool exported, string executablePath, string projectPath) =>
        exported ? Path.GetDirectoryName(Path.GetFullPath(executablePath))! : Path.GetFullPath(Path.Combine(projectPath, "../../.."));
}
