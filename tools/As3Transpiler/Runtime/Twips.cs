namespace As3Transpiler.Runtime;

// 表示座標の1/20px格納。補助根拠: Ruffle f442d833 swf/src/types/twips.rs:102-103 `from_pixels`
// = `(pixels * 20.0) as i32`、:130-131 `to_pixels` = `f64::from(twips) / 20.0`。
// Rustの `as i32` は非有限・範囲外を飽和させるが、原作Flashでの値は未確認のため対象外として明示的に失敗させる。
internal static class Twips
{
    public static int FromPixels(double pixels)
    {
        double twips = Math.Truncate(pixels * 20d);
        if (!double.IsFinite(twips) || twips < int.MinValue || twips > int.MaxValue)
            throw new AsNotImplementedException($"座標がint32のtwips範囲外または非有限です: {pixels}");
        return (int)twips;
    }

    public static double ToPixels(int twips) => twips / 20d;
}
