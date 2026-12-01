using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Mouse.cursor はホスト所有の環境へ順序付きで記録する。定数値は AIR の MouseCursor 仕様（"auto"/"button"）。
public sealed class EnvironmentTests
{
    private sealed record HostMark(string Name) : FlashRecord;

    [Fact]
    public void カーソル定数はAIR仕様の文字列()
    {
        Assert.Equal("auto", MouseCursor.AUTO);
        Assert.Equal("button", MouseCursor.BUTTON);
    }

    [Fact]
    public void カーソル書込みは最終値だけでなく順序付きで記録しホスト記録と同じ列に並ぶ()
    {
        var environment = new FlashEnvironment();
        Assert.Equal(MouseCursor.AUTO, environment.Mouse.cursor);
        environment.Mouse.cursor = MouseCursor.BUTTON;
        environment.Record(new HostMark("over集約"));
        environment.Mouse.cursor = MouseCursor.AUTO;
        environment.Mouse.cursor = MouseCursor.AUTO;
        Assert.Equal(MouseCursor.AUTO, environment.Mouse.cursor);
        Assert.Equal(new FlashRecord[]
        {
            new CursorWrite("button"), new HostMark("over集約"), new CursorWrite("auto"), new CursorWrite("auto"),
        }, environment.Records);
    }

    // AS3 で有効だが対象外の値（MouseCursor.HAND・IBEAM・ARROW）は未実装。MouseCursor のメンバーでない文字列は ArgumentError #2008
    // （Ruffle f442d833 core/src/avm2/globals/flash/ui/mouse.rs:60-61 make_error_2008）、null（undefined は String の引数で null）は
    // TypeError #2007（同 :43 get_string_non_null → core/src/avm2/parameters.rs:145-153 → core/src/avm2/error.rs:1016-1022）。
    // ActionScript 3.0 Reference の cursor には Throws の記述が無い（en_US・airsdk.dev。段1 Task 5 修正ラウンド1 で読んだ）。
    [Fact]
    public void 対象外のカーソル値は未実装で無効な値はArgumentErrorの2008とnullはTypeErrorの2007になり記録も値も変えない()
    {
        var environment = new FlashEnvironment();
        environment.Mouse.cursor = MouseCursor.BUTTON;
        Assert.Throws<AsNotImplementedException>(() => environment.Mouse.cursor = "hand");
        Assert.Throws<AsNotImplementedException>(() => environment.Mouse.cursor = "ibeam");
        Assert.Throws<AsNotImplementedException>(() => environment.Mouse.cursor = "arrow");
        Assert.Equal(2008, Assert.Throws<AsArgumentError>(() => environment.Mouse.cursor = "未定義").errorID);
        Assert.Equal(2008, Assert.Throws<AsArgumentError>(() => AsOps.Set(environment.Mouse, "cursor", "未定義")).errorID);
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => environment.Mouse.cursor = null!).errorID);
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => AsOps.Set(environment.Mouse, "cursor", null)).errorID);
        Assert.Equal(2007, Assert.Throws<AsTypeError>(() => AsOps.Set(environment.Mouse, "cursor", AsUndefined.Value)).errorID);
        Assert.Equal(MouseCursor.BUTTON, environment.Mouse.cursor);
        Assert.Single(environment.Records);
    }

    // ホストがフレームごとに記録を消費する（plan Task 4。Preview の長時間の駆動で記録を溜め続けない）。
    [Fact]
    public void 記録は発生順に取り出すと空になり取り出した列は後の記録で変わらない()
    {
        var environment = new FlashEnvironment();
        environment.Mouse.cursor = MouseCursor.BUTTON;
        environment.Record(new HostMark("一"));
        var first = environment.TakeRecords();
        Assert.Equal(new FlashRecord[] { new CursorWrite("button"), new HostMark("一") }, first);
        Assert.Empty(environment.Records);
        environment.Record(new HostMark("二"));
        Assert.Equal(2, first.Count);
        Assert.Equal(new FlashRecord[] { new HostMark("二") }, environment.TakeRecords());
        Assert.Empty(environment.TakeRecords());
    }

    [Fact]
    public void 環境ごとにカーソルと記録は独立する()
    {
        var first = new FlashEnvironment();
        var second = new FlashEnvironment();
        first.Mouse.cursor = MouseCursor.BUTTON;
        Assert.Equal(MouseCursor.AUTO, second.Mouse.cursor);
        Assert.Empty(second.Records);
        Assert.NotSame(first.Mouse, second.Mouse);
    }
}
