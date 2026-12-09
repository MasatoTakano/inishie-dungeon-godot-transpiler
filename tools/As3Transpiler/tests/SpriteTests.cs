using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Sprite の x/y は 1/20px（twips）格納のネイティブプロパティ。期待値は trunc(v*20)/20 を Python で独立計算した値。
public sealed class SpriteTests
{
    [Theory]
    [InlineData(1.26, 1.25)]
    [InlineData(-1.26, -1.25)]
    [InlineData(-0.06, -0.05)]
    [InlineData(0.07, 0.05)]
    [InlineData(90d, 90d)]
    [InlineData(-240d, -240d)]
    [InlineData(107374182d, 107374182d)]
    [InlineData(-107374182d, -107374182d)]
    public void 座標は二十分の一ピクセルへ零方向切捨てで格納する(double written, double read)
    {
        var sprite = new Sprite(new FlashEnvironment());
        sprite.x = written;
        sprite.y = written;
        Assert.Equal(read, sprite.x);
        Assert.Equal(read, sprite.y);
    }

    [Fact]
    public void 零へ切り捨てた負の座標は正の零になる()
    {
        var sprite = new Sprite(new FlashEnvironment()) { x = -0.04 };
        Assert.Equal(0d, sprite.x);
        Assert.True(double.IsPositiveInfinity(1 / sprite.x));
    }

    // 2026-12-10 に Flash Player 32 で観測した値（plan「実機プレイで真エンディングまで」Task 8）。NaN は 0、無限大と twips が int32 を
    // 超える値（正も負も）は int32 の最小の twips（-2147483648 / 20）。
    [Theory]
    [InlineData(double.NaN, 0d)]
    [InlineData(double.PositiveInfinity, -107374182.4)]
    [InlineData(double.NegativeInfinity, -107374182.4)]
    [InlineData(2e8, -107374182.4)]
    [InlineData(-2e8, -107374182.4)]
    [InlineData(1e300, -107374182.4)]
    [InlineData(107374182.4, -107374182.4)]
    [InlineData(-107374182.45, -107374182.4)]
    [InlineData(107374182.35, 107374182.35)]
    public void 非有限とint32の二十分の一範囲外はFlashの格納の値になる(double written, double read)
    {
        var sprite = new Sprite(new FlashEnvironment()) { x = 5, y = 7 };
        sprite.x = written;
        sprite.y = written;
        Assert.Equal(read, sprite.x);
        Assert.Equal(read, sprite.y);
    }

    [Fact]
    public void 親のない局所マウスは注入環境のstageマウスから自位置だけを引く()
    {
        var environment = new FlashEnvironment();
        environment.SetStageMouse(100, -3);
        var window = new Sprite(environment) { x = 90, y = -179 };
        var button = new Sprite(environment) { x = 351, y = -170 };
        Assert.Equal(100d, environment.StageMouseX);
        Assert.Equal(-3d, environment.StageMouseY);
        Assert.Equal(10d, window.mouseX);
        Assert.Equal(176d, window.mouseY);
        // ボタンは窓の表示リスト子ではないため、窓位置を二重に引かない。
        Assert.Equal(-251d, button.mouseX);
        Assert.Equal(167d, button.mouseY);
        // 自位置はtwips格納後の値（1.26→1.25）を引く。
        button.x = 1.26;
        Assert.Equal(98.75, button.mouseX);
    }

    [Fact]
    public void 環境ごとにstageマウスは独立しプロセス全体で共有しない()
    {
        var first = new FlashEnvironment();
        var second = new FlashEnvironment();
        first.SetStageMouse(10, 20);
        second.SetStageMouse(200, 300);
        Assert.Equal(10d, new Sprite(first).mouseX);
        Assert.Equal(300d, new Sprite(second).mouseY);
        Assert.Equal(0d, new FlashEnvironment().StageMouseX);
    }

    // 等倍表示のstageマウスは整数のdevice pixel。非整数は表示倍率と丸めに依存し確定できないため、引数を整数に限る。
    [Fact]
    public void stageマウスは整数ピクセルの引数だけを受け取る() =>
        Assert.Equal(new[] { typeof(int), typeof(int) },
            typeof(FlashEnvironment).GetMethod(nameof(FlashEnvironment.SetStageMouse))!.GetParameters().Select(p => p.ParameterType));

    [Theory]
    [InlineData(107374183, 0)]
    [InlineData(0, -107374183)]
    public void twips範囲外のstageマウスは明示的に失敗し値を変えない(int x, int y)
    {
        var environment = new FlashEnvironment();
        environment.SetStageMouse(10, 20);
        Assert.Throws<AsNotImplementedException>(() => environment.SetStageMouse(x, y));
        Assert.Equal((10d, 20d), (environment.StageMouseX, environment.StageMouseY));
    }

    [Fact]
    public void 局所マウスの差がint32のtwipsを超えると明示的に失敗する()
    {
        var environment = new FlashEnvironment();
        environment.SetStageMouse(107374182, -107374182);
        var sprite = new Sprite(environment) { x = -107374182, y = 107374182 };
        Assert.Throws<AsNotImplementedException>(() => sprite.mouseX);
        Assert.Throws<AsNotImplementedException>(() => sprite.mouseY);
    }
}
