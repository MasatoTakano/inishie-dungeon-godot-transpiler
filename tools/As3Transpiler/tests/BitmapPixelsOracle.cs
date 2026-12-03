using System;
using As3Transpiler.Runtime;

namespace As3Transpiler.Tests;

// copyPixels の画素の手順の正解（画素の手順と合成の最適化の plan Task 1 のテスト）: main の 784dd3c の tools/As3Transpiler/Runtime/BitmapData.cs の
// BitmapPixels.CopyPixels（:408-420）・CopyWithAlphaSource（:433-463）・InBounds（:465）・CopyOnCpu（:470-480）と、それが使う BitmapData.Channel（:355）・
// Store（:360-365）・BlendOver（:368-373）を写しただけの物。式・画素の順・飛ばす条件は写した元のまま。範囲の交わり（BitmapPixels.ClampWithIntersection。
// :484-498）は Task 1 が変えないので、公開の関数を呼ぶ。xunit に依らない（ほかの道具からもこのファイルを直接コンパイルして使う）。
public static class BitmapPixelsOracle
{
    private static uint Channel(uint argb, int shift) => (argb >> shift) & 0xFF;

    private static uint Store(uint argb, bool transparent)
    {
        uint alpha = transparent ? argb >> 24 : 255;
        uint Premultiply(int shift) => (Channel(argb, shift) * alpha + 127) / 255;
        return alpha << 24 | Premultiply(16) << 16 | Premultiply(8) << 8 | Premultiply(0);
    }

    private static uint BlendOver(uint target, uint source, bool opaque)
    {
        uint inverse = 256 - (source >> 24);
        uint Blend(int shift) => Channel(source, shift) + ((Channel(target, shift) * inverse) >> 8);
        return (opaque ? 255 : Blend(24)) << 24 | Blend(16) << 16 | Blend(8) << 8 | Blend(0);
    }

    public static void CopyPixels(PixelSurface target, PixelSurface source, PixelRegion sourceRect, int destX, int destY,
        PixelSurface? alpha, int alphaX, int alphaY, bool mergeAlpha)
    {
        if (alpha is { } alphaSurface)
            CopyWithAlphaSource(target, source, sourceRect.XMin, sourceRect.YMin, sourceRect.Width, sourceRect.Height, destX, destY, alphaSurface,
                alphaX, alphaY, mergeAlpha);
        else
        {
            var (destRegion, sourceRegion) = BitmapPixels.ClampWithIntersection(target.Width, target.Height, (destX, destY), source.Width, source.Height,
                (sourceRect.XMin, sourceRect.YMin), ((long)sourceRect.XMax - sourceRect.XMin, (long)sourceRect.YMax - sourceRect.YMin));
            CopyOnCpu(target, source, sourceRegion, destRegion, source.Transparent && !target.Transparent || mergeAlpha);
        }
    }

    private static void CopyWithAlphaSource(PixelSurface target, PixelSurface source, int sx, int sy, long sourceWidth, long sourceHeight, int dx, int dy,
        PixelSurface alpha, int ax, int ay, bool mergeAlpha)
    {
        for (long sourceY = sy; sourceY < sy + sourceHeight; sourceY++)
            for (long sourceX = sx; sourceX < sx + sourceWidth; sourceX++)
            {
                long destX = sourceX - sx + dx, destY = sourceY - sy + dy;
                if (!InBounds(target, destX, destY) || !InBounds(source, sourceX, sourceY)) continue;
                uint sourceColor = source.Pixels[sourceY * source.Width + sourceX];
                uint sourceAlpha = sourceColor >> 24;
                uint finalAlpha;
                if (alpha.Transparent)
                {
                    long alphaX = sourceX - sx + ax, alphaY = sourceY - sy + ay;
                    if (!InBounds(alpha, alphaX, alphaY)) continue;
                    uint a = alpha.Pixels[alphaY * alpha.Width + alphaX] >> 24;
                    finalAlpha = !source.Transparent ? a : a == 255 ? sourceAlpha : (a * sourceAlpha) >> 8;
                }
                else finalAlpha = source.Transparent ? sourceAlpha : 255;
                double factor = sourceAlpha / 255.0;
                uint Unmultiply(int shift)
                {
                    double value = Channel(sourceColor, shift) / factor;
                    return double.IsNaN(value) ? 0 : (uint)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
                }
                uint intermediate = Store(finalAlpha << 24 | Unmultiply(16) << 16 | Unmultiply(8) << 8 | Unmultiply(0), transparent: true);
                long index = destY * target.Width + destX;
                target.Pixels[index] = mergeAlpha || !target.Transparent ? BlendOver(target.Pixels[index], intermediate, opaque: false) : intermediate;
            }
    }

    private static bool InBounds(PixelSurface surface, long x, long y) => x >= 0 && x < surface.Width && y >= 0 && y < surface.Height;

    private static void CopyOnCpu(PixelSurface target, PixelSurface source, PixelRegion sourceRegion, PixelRegion destRegion, bool blend)
    {
        blend &= source.Transparent;
        for (int y = 0; y < destRegion.Height; y++)
            for (int x = 0; x < destRegion.Width; x++)
            {
                uint color = source.Pixels[(sourceRegion.YMin + y) * source.Width + sourceRegion.XMin + x];
                int index = (destRegion.YMin + y) * target.Width + destRegion.XMin + x;
                target.Pixels[index] = blend ? BlendOver(target.Pixels[index], color, opaque: !target.Transparent) : color;
            }
    }
}
