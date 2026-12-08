using As3Transpiler.Host;
using As3Transpiler.Retry;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// やり直しの道具（plan 2026-12-06-retry-ticket の T5・§1.2・§1.8）。保存は、ゲームと同じ口（Runtime の SharedObject と Host の FileSave）で合成した
// 最小の値を一時の場所に書いて作り、道具が書いた物も同じ口で読み戻す。
public sealed class RetryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "opencode", "as3t-retry-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    private string SavePath => Path.Combine(_directory, "_InishieCloneSaveData.json");
    private string LogPath => Path.Combine(_directory, "_InishieReplayLog.json");

    private FlashEnvironment Files() => new() { Save = new FileSave(_directory) };

    // 今の保存（階に入った後に、品を拾い・PC が死んで町へ戻り・倉庫の品を出し・図鑑が増え・写しに無い欄 st_chara が入った）。
    // izukan が偽なら izukan の欄が無い。
    private void WriteNow(bool izukan = true)
    {
        var mso = SharedObject.getLocal(Files(), "InishieCloneSaveData", "/");
        AsOps.Set(mso.data, "ezukan", "1,2,3");
        AsOps.Set(mso.data, "chara", "c0,0,2/c1,0,");
        AsOps.Set(mso.data, "party", "0,0,,,8<>c0");
        AsOps.Set(mso.data, "quest", "q,0");
        AsOps.Set(mso.data, "item", "101,,,,1/303,,,,1");
        AsOps.Set(mso.data, "st_chara", "s0");
        if (izukan) AsOps.Set(mso.data, "izukan", "4,5");
        mso.flush();
    }

    // 最後に入った階（場所 10,59）の写し entrysave（その時点の mso の全部の欄。図鑑は入った時点の値で、写しの途中にある）と、ログの欄。
    // entry が偽なら写しが無い。
    private void WriteLog(bool entry = true)
    {
        var log = SharedObject.getLocal(Files(), "InishieReplayLog", "/");
        AsOps.Set(log.data, "floor", new AsObject { ["party"] = "10,59,,,7<>c0/c1", ["mapdata"] = null, ["zitem"] = "" });
        if (entry)
        {
            AsOps.Set(log.data, "entrysave", new AsObject
            {
                ["chara"] = "c0,9,/c1,9,", ["izukan"] = "4", ["party"] = "10,59,,,7<>c0/c1", ["quest"] = "q,25928",
                ["item"] = "101,,,,0/202,,,,2/404,,,,2", ["ezukan"] = "1", ["dropRandIndex"] = 3, ["gift"] = "",
            });
        }
        AsOps.Set(log.data, "logs", new AsObject { ["1"] = new AsObject { ["text"] = "" } });
        AsOps.Set(log.data, "last", "1");
        AsOps.Set(log.data, "next", 2);
        log.flush();
    }

    private object Saved() => SharedObject.getLocal(Files(), "InishieCloneSaveData", "/").data;

    // 欄の名前と値の組（for-in の順）。
    private static (object? Name, object? Value)[] Members(object bag) =>
        AsOps.ForInKeys(bag).Select(name => (name, AsOps.Get(bag, AsOps.ToString(name)))).ToArray();

    private int Run(out string output)
    {
        var writer = new StringWriter();
        int code = Rewinder.Run(_directory, writer);
        output = writer.ToString();
        return code;
    }

    // 写しの欄を元の順に（図鑑を除く。倉庫の品〔item の欄 4 が 2〕も写しのまま）、その後ろに今の図鑑（今に無ければ置かない）。今にだけある欄は消える。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 写しがあれば写しの欄に戻し図鑑だけ今の値を後ろに置く(bool izukan)
    {
        WriteNow(izukan);
        WriteLog();
        byte[] log = File.ReadAllBytes(LogPath);

        Assert.Equal(0, Run(out string output));
        Assert.Equal("最後に入った階（場所 10,59）の入った時点へ戻しました。" + Environment.NewLine, output);
        (object?, object?)[] expected =
        [
            ("chara", "c0,9,/c1,9,"), ("party", "10,59,,,7<>c0/c1"), ("quest", "q,25928"), ("item", "101,,,,0/202,,,,2/404,,,,2"),
            ("dropRandIndex", 3d), ("gift", ""), ("ezukan", "1,2,3"),
        ];
        if (izukan) expected = [.. expected, ("izukan", "4,5")];
        Assert.Equal(expected, Members(Saved()));
        Assert.Equal(log, File.ReadAllBytes(LogPath));
        Assert.Equal(new[] { SavePath, LogPath }.Order(), Directory.GetFiles(_directory).Order());
    }

    [Fact]
    public void 二回目も同じ保存で終了0()
    {
        WriteNow();
        WriteLog();
        Assert.Equal(0, Run(out _));
        byte[] save = File.ReadAllBytes(SavePath);

        Assert.Equal(0, Run(out _));
        Assert.Equal(save, File.ReadAllBytes(SavePath));
    }

    [Fact]
    public void 写しが無ければ何も書かずに終了1()
    {
        WriteNow();
        WriteLog(entry: false);
        byte[] save = File.ReadAllBytes(SavePath), log = File.ReadAllBytes(LogPath);

        Assert.Equal(1, Run(out string output));
        Assert.Equal("戻せる階がありません（ダンジョンの階に入った写しが無い）。何も書いていません。" + Environment.NewLine, output);
        Assert.Equal(save, File.ReadAllBytes(SavePath));
        Assert.Equal(log, File.ReadAllBytes(LogPath));
    }

    [Fact]
    public void ログのファイルが無ければ何も書かずに終了1()
    {
        WriteNow();
        byte[] save = File.ReadAllBytes(SavePath);

        Assert.Equal(1, Run(out _));
        Assert.Equal(save, File.ReadAllBytes(SavePath));
        Assert.Equal(new[] { SavePath }, Directory.GetFiles(_directory));
    }

    [Fact]
    public void 引数の誤りは終了2でファイルが無ければ終了1()
    {
        Assert.Equal(2, Rewinder.Command([], TextWriter.Null));
        Assert.Equal(2, Rewinder.Command(["--save-dir"], TextWriter.Null));
        Assert.Equal(2, Rewinder.Command(["--root", _directory], TextWriter.Null));
        Assert.Equal(1, Rewinder.Command(["--save-dir", _directory], TextWriter.Null));
    }
}
