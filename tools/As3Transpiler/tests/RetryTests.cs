using As3Transpiler.Host;
using As3Transpiler.Retry;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// やり直しの道具（plan 2026-12-06-retry-ticket §1.8）。保存は、ゲームと同じ口（Runtime の SharedObject と Host の FileSave）で合成した最小の値を
// 一時の場所に書いて作り、道具が書いた物も同じ口で読み戻す。
public sealed class RetryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "opencode", "as3t-retry-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    private string SavePath => Path.Combine(_directory, "_InishieCloneSaveData.json");
    private string LogPath => Path.Combine(_directory, "_InishieReplayLog.json");

    // 死亡の後の保存の 4 欄（item はケースごと）と、その死亡の階に入った時点の写し（floor）。
    private const string NowChara = "c0,0,2/c1,9,";
    private const string NowParty = "0,0,,,7<>c1";
    private const string NowQuest = "q,0";
    private const string FloorChara = "c0,9,/c1,9,";
    private const string FloorParty = "10,59,,,7<>c0/c1";
    private const string FloorQuest = "q,25928";

    // 死亡の後の保存と、ログ 1（控えの無い項目）・ログ 2（その死亡。deadsave が真なら控えに今の 4 欄を置く）を書く。
    private void WriteDeath(string floorItem, string nowItem, bool deadsave = true)
    {
        var environment = new FlashEnvironment { Save = new FileSave(_directory) };
        var mso = SharedObject.getLocal(environment, "InishieCloneSaveData", "/");
        AsOps.Set(mso.data, "ezukan", "1,2");
        AsOps.Set(mso.data, "chara", NowChara);
        AsOps.Set(mso.data, "party", NowParty);
        AsOps.Set(mso.data, "quest", NowQuest);
        AsOps.Set(mso.data, "item", nowItem);
        AsOps.Set(mso.data, "dropRandIndex", 7);
        AsOps.Set(mso.data, "izukan", "3");
        mso.flush();

        var log = SharedObject.getLocal(environment, "InishieReplayLog", "/");
        var death = new AsObject { ["floor"] = Floor(FloorChara, FloorParty, FloorQuest, floorItem), ["text"] = "墓" };
        if (deadsave) death["deadsave"] = new AsObject { ["chara"] = NowChara, ["party"] = NowParty, ["quest"] = NowQuest, ["item"] = nowItem };
        AsOps.Set(log.data, "floor", Floor(FloorChara, FloorParty, FloorQuest, floorItem));
        AsOps.Set(log.data, "logs", new AsObject { ["1"] = new AsObject { ["floor"] = Floor("c0,1,", "1,3,,,5<>c0", "q,1", ""), ["text"] = "" }, ["2"] = death });
        AsOps.Set(log.data, "last", "2");
        AsOps.Set(log.data, "next", 3);
        log.flush();
    }

    private static AsObject Floor(string chara, string party, string quest, string item) =>
        new() { ["chara"] = chara, ["party"] = party, ["quest"] = quest, ["item"] = item, ["mapdata"] = null, ["zitem"] = "" };

    private object Saved() => SharedObject.getLocal(new FlashEnvironment { Save = new FileSave(_directory) }, "InishieCloneSaveData", "/").data;

    private int Run(out string output)
    {
        var writer = new StringWriter();
        int code = Rewinder.Run(_directory, writer);
        output = writer.ToString();
        return code;
    }

    // item の欄 4 が "2" の品が倉庫。floor.item の後ろに、今の倉庫の品を元の順で足す（空の側は足さない）。
    [Theory]
    [InlineData("101,,,,0/505,,,,1", "101,,,,0/202,,,,2/303,,,,1/404,,,,2", "101,,,,0/505,,,,1/202,,,,2/404,,,,2")]
    [InlineData("", "202,,,,2/303,,,,1", "202,,,,2")]
    [InlineData("101,,,,0", "303,,,,1", "101,,,,0")]
    public void 控えが今の4欄と同じなら階に入った時点へ戻し倉庫の品を残す(string floorItem, string nowItem, string expectedItem)
    {
        WriteDeath(floorItem, nowItem);
        byte[] log = File.ReadAllBytes(LogPath);

        Assert.Equal(0, Run(out string output));
        Assert.Equal("ログ 2 の階に入った時点へ戻しました（場所 10,59）。" + Environment.NewLine, output);
        var saved = Saved();
        Assert.Equal(FloorChara, AsOps.Get(saved, "chara"));
        Assert.Equal(FloorParty, AsOps.Get(saved, "party"));
        Assert.Equal(FloorQuest, AsOps.Get(saved, "quest"));
        Assert.Equal(expectedItem, AsOps.Get(saved, "item"));
        Assert.Equal(0d, AsOps.Get(saved, "dropRandIndex"));
        Assert.Equal("1,2", AsOps.Get(saved, "ezukan"));
        Assert.Equal("3", AsOps.Get(saved, "izukan"));
        Assert.Equal(new object?[] { "ezukan", "chara", "party", "quest", "item", "dropRandIndex", "izukan" }, AsOps.ForInKeys(saved));
        Assert.Equal(log, File.ReadAllBytes(LogPath));
        Assert.Equal(new[] { SavePath, LogPath }.Order(), Directory.GetFiles(_directory).Order());
    }

    // 死亡の後に 4 欄のどれかを変える保存が入った。
    [Theory]
    [InlineData("chara")]
    [InlineData("party")]
    [InlineData("quest")]
    [InlineData("item")]
    public void 今の4欄のどれかが控えと違えば何も書かずに終了1(string field)
    {
        WriteDeath("101,,,,0", "202,,,,2");
        var environment = new FlashEnvironment { Save = new FileSave(_directory) };
        var mso = SharedObject.getLocal(environment, "InishieCloneSaveData", "/");
        AsOps.Set(mso.data, field, AsOps.Get(mso.data, field) + "/x");
        mso.flush();
        byte[] save = File.ReadAllBytes(SavePath), log = File.ReadAllBytes(LogPath);

        Assert.Equal(1, Run(out _));
        Assert.Equal(save, File.ReadAllBytes(SavePath));
        Assert.Equal(log, File.ReadAllBytes(LogPath));
    }

    [Fact]
    public void 控えの無いログだけなら何も書かずに終了1()
    {
        WriteDeath("101,,,,0", "202,,,,2", deadsave: false);
        byte[] save = File.ReadAllBytes(SavePath);

        Assert.Equal(1, Run(out _));
        Assert.Equal(save, File.ReadAllBytes(SavePath));
    }

    [Fact]
    public void 戻した後の2回目は何も書かずに終了1()
    {
        WriteDeath("101,,,,0", "202,,,,2");
        Assert.Equal(0, Run(out _));
        byte[] save = File.ReadAllBytes(SavePath);

        Assert.Equal(1, Run(out _));
        Assert.Equal(save, File.ReadAllBytes(SavePath));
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
