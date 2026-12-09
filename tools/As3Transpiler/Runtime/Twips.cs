namespace As3Transpiler.Runtime;

// 表示座標の1/20px格納。補助根拠: Ruffle f442d833 swf/src/types/twips.rs:102-103 `from_pixels`
// = `(pixels * 20.0) as i32`、:130-131 `to_pixels` = `f64::from(twips) / 20.0`。
// Rustの `as i32` は非有限・範囲外を飽和させる。FromPixels（ステージのマウス・文字の大きさ）は、原作Flashでの値は未確認のため
// 対象外として明示的に失敗させる。DisplayObject の x・y は観測した値で持つ（FromCoordinate）。
internal static class Twips
{
    public static int FromPixels(double pixels)
    {
        double twips = Math.Truncate(pixels * 20d);
        if (!double.IsFinite(twips) || twips < int.MinValue || twips > int.MaxValue)
            throw new AsNotImplementedException($"座標がint32のtwips範囲外または非有限です: {pixels}");
        return (int)twips;
    }

    // DisplayObject の x・y の格納。範囲の中は FromPixels と同じ 0 の方への切り捨て。NaN は 0、無限大と int32 を超える値（正も負も）は
    // int.MinValue（2026-12-10 に Flash Player 32 で観測。plan「実機プレイで真エンディングまで」Task 8。Ruffle の飽和と違う）。
    public static int FromCoordinate(double pixels)
    {
        double twips = Math.Truncate(pixels * 20d);
        if (double.IsNaN(twips)) return 0;
        if (twips < int.MinValue || twips > int.MaxValue) return int.MinValue;
        return (int)twips;
    }

    public static double ToPixels(int twips) => twips / 20d;
}
