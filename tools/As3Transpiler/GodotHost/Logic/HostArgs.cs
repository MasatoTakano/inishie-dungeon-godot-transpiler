using System.Globalization;

namespace As3Transpiler.GodotHost;

// GodotHost のコマンドライン（Godot の OS.GetCmdlineArgs と GetCmdlineUserArgs を連結したもの。エンジンの引数も混ざるので、下の 7 つの
// 形のほかは読まない。Godot に依らない）。
//   --quit-at=N    フレーム N（RunFrame の番号。1 始まり）を終えたら、音を止めてから自前で終える（AGENTS.md「検証コマンド」。--quit-after で
//                  代えない）。止まった（未実装か AS3 でない例外）ときは、N を待たずに終了コード 1 で終える。
//   --shot-at=N    フレーム N の合成の画素を PNG に書く（Godot の描画を通さない。文字は入らない）。
//   --shot-path=P  写しの場所（既定 user://shot-F<N>.png）。
//   --seed=N       Math.random の種（1〜4294967295。既定は起動の時刻: 設計 §4.2 の R4。0 は Runtime の部分の印）。
//   --save-dir=D   SharedObject の保存の場所（既定 user://save）。
//   --record=D     遊びの記録の場所（PlayRecord。plan「実機プレイで B10 まで」§3）。無いか空のディレクトリ（中身があれば誤り）。
//   --interpolate=off  表示の補間（設計 §6「表示の補間（GodotHost の分）」）を切で始める（ホストの設定の値に依らない。F8 で入り切りでき、F8 で
//                  変えれば設定へ書く）。無ければ設定の値。off のほかの値は誤り。
public sealed record HostArgs(int? QuitAt, int? ShotAt, string? ShotPath, uint? Seed, string? SaveDir, string? Record, bool Interpolate = true)
{
    public static HostArgs Parse(IEnumerable<string> args)
    {
        int? quitAt = null, shotAt = null;
        string? shotPath = null, saveDir = null, record = null;
        uint? seed = null;
        bool interpolate = true;
        foreach (string arg in args)
        {
            if (Value(arg, "--quit-at=") is { } quit) quitAt = Frame(arg, quit);
            else if (Value(arg, "--shot-at=") is { } shot) shotAt = Frame(arg, shot);
            else if (Value(arg, "--shot-path=") is { } path) shotPath = path.Length > 0 ? path : throw Error(arg, "場所が空です");
            else if (Value(arg, "--save-dir=") is { } dir) saveDir = dir.Length > 0 ? dir : throw Error(arg, "場所が空です");
            else if (Value(arg, "--record=") is { } place)
                record = place.Length == 0 ? throw Error(arg, "場所が空です")
                    : Directory.Exists(place) && Directory.EnumerateFileSystemEntries(place).Any() ? throw Error(arg, "中身のあるディレクトリです（無いか空のディレクトリを指定してください）")
                    : place;
            else if (Value(arg, "--interpolate=") is { } mode) interpolate = mode == "off" ? false : throw Error(arg, "off だけを指定できます（既定は補間あり）");
            else if (Value(arg, "--seed=") is { } text)
                seed = uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint value) && value > 0
                    ? value : throw Error(arg, "種は 1〜4294967295 の整数です");
        }
        if (shotPath is not null && shotAt is null) throw Error("--shot-path", "--shot-at=N と一緒に指定してください");
        if (shotAt > quitAt) throw Error("--shot-at", $"--quit-at={quitAt} より後のフレームは写せません");
        return new HostArgs(quitAt, shotAt, shotPath, seed, saveDir, record, interpolate);
    }

    // 起動の時刻から種を決める（1〜4294967295。0 にしない）。
    public static uint SeedFromClock(long ticks) => (uint)((ulong)ticks % uint.MaxValue) + 1;

    private static string? Value(string arg, string prefix) => arg.StartsWith(prefix, StringComparison.Ordinal) ? arg[prefix.Length..] : null;

    private static int Frame(string arg, string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int frame) && frame >= 1
            ? frame : throw Error(arg, "フレームは 1 以上の整数です");

    private static ArgumentException Error(string arg, string message) => new($"{arg}: {message}");
}
