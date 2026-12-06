using System.Text.Json;
using As3Transpiler.Host;

namespace As3Transpiler.GodotHost;

// ホストの設定（Godot に依らない。tests でも同じソースをコンパイルする。設計 §6「ホストの設定」）: 窓の倍率（F10）・全画面か（Alt+Enter）・
// マップの表示範囲の好みの段（F9）・fps の表示（F11・F12）・表示の補間（F8。既定は入）。HostMain が、変えるたびに書き、起動のときに読む（ゲームの
// 保存とは別のファイル。原作の保存の形は変えない）。
public sealed record HostSettings
{
    public int WindowScale { get; init; } = 2;
    public bool Fullscreen { get; init; }
    public int ViewLevel { get; init; }
    public bool ShowFps { get; init; }
    public bool Interpolate { get; init; } = true;

    // 無ければ既定。人が書き換えられるファイルなので、範囲の外の値は寄せる（窓の倍率は 1 以上・段は 0〜3）。
    public static HostSettings Load(string path)
    {
        if (!File.Exists(path)) return new HostSettings();
        var read = JsonSerializer.Deserialize<HostSettings>(File.ReadAllText(path))
            ?? throw new InvalidDataException($"ホストの設定を読めません: {path}");
        return read with { WindowScale = Math.Max(1, read.WindowScale), ViewLevel = Math.Clamp(read.ViewLevel, 0, ViewRange.LevelCount - 1) };
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this));
    }
}
