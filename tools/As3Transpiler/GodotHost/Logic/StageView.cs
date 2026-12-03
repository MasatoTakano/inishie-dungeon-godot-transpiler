using As3Transpiler.Host;

namespace As3Transpiler.GodotHost;

// 窓の中のステージ（480×360）の置き方と、窓の座標 → ステージの座標（Godot に依らない。tests でも同じソースをコンパイルする）。
// 拡大は整数倍（窓に収まる最大。1 以上）で、余りは左右・上下に等分して黒で埋める（Godot での起動の設計 §6「窓の拡大は整数倍」）。
// 窓の大きさは整数倍（起動の 2 倍と F10）か全画面で、手では変えられない（project.godot）ので、Offset は 0 以上。
public readonly record struct StageView(int Scale, int OffsetX, int OffsetY)
{
    public const int Width = SwfMovieInfo.StageWidth;
    public const int Height = SwfMovieInfo.StageHeight;

    public static StageView Fit(int windowWidth, int windowHeight)
    {
        int scale = Math.Max(1, Math.Min(windowWidth / Width, windowHeight / Height));
        return new StageView(scale, (windowWidth - Width * scale) / 2, (windowHeight - Height * scale) / 2);
    }

    // 窓の座標 → stage.mouseX・mouseY（ポインターが重なるステージの画素。拡大の逆の floor）。Runtime の SetStageMouse は整数だけを受け、
    // 表示の拡大を整数へ戻すのはホストの役（FlashEnvironment.cs の SetStageMouse の注）。ステージの外（余白・ボタンを押したまま窓の外へ
    // 動かしたとき）も寄せない。
    public (int X, int Y) ToStage(double windowX, double windowY) =>
        ((int)Math.Floor((windowX - OffsetX) / Scale), (int)Math.Floor((windowY - OffsetY) / Scale));
}
