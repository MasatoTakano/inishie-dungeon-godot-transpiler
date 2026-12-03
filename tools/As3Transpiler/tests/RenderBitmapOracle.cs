using System;
using System.Linq;
using As3Transpiler.Runtime;

namespace As3Transpiler.Tests;

// 合成の画像の描き方の正解（画素の手順と合成の最適化の plan Task 2 のテスト）: main の ed934ee の tools/As3Transpiler/Runtime/Display.cs の
// DisplayComposition.RenderBitmap の、行列の値を決めた後の画素の手順（:583-591・:596-598・:602-617: 反対角に近い行列の a・d を 0 とみなす所・
// 面積 0・外接矩形・top-left の規則・逆の写し・texel の選び）と、それが使う Canvas の Columns・Rows・Span・Blend（:524-534）・Unmap（:625-637）・
// QuarterTurnEpsilon（:433）・BitmapData.BlendOver（BitmapData.cs:368-373）・Channel（:355）を写しただけの物。式・画素の順・飛ばす条件は写した元の
// まま。入力は、PixelSnapping の寄せの後の行列の値（a・b・c・d と px の移動 tx・ty。:583）・画像の列と寸法・先の列と寸法・先が不透明か・clip。
// 写していないのは、画素を変えない所（draw の先の画像を表示する Bitmap・縮小・文字との重なり・MSAA の覆いの部分の印: :573・:594-595・:599-601）と、
// PixelSnapping の寄せ（:576-582）。xunit に依らない（ほかの道具からもこのファイルを直接コンパイルして使う）。
public static class RenderBitmapOracle
{
    private const double QuarterTurnEpsilon = 1.0 / (1L << 40);

    private static uint Channel(uint argb, int shift) => (argb >> shift) & 0xFF;

    private static uint BlendOver(uint target, uint source, bool opaque)
    {
        uint inverse = 256 - (source >> 24);
        uint Blend(int shift) => Channel(source, shift) + ((Channel(target, shift) * inverse) >> 8);
        return (opaque ? 255 : Blend(24)) << 24 | Blend(16) << 16 | Blend(8) << 8 | Blend(0);
    }

    public static void RenderBitmap(uint[] target, int targetWidth, int targetHeight, bool opaque, PixelRegion? clip,
        uint[] pixels, int w, int h, double a, double b, double c, double d, double tx, double ty)
    {
        bool diagonal = b == 0 && c == 0;
        if (!diagonal && b != 0 && c != 0 && Math.Abs(a) <= Math.Abs(b) * QuarterTurnEpsilon && Math.Abs(d) <= Math.Abs(c) * QuarterTurnEpsilon)
            (a, d) = (0, 0);
        double det = a * d - b * c;
        if (det == 0) return;
        double[] xs = [tx, tx + a * w, tx + c * h, tx + a * w + c * h], ys = [ty, ty + b * w, ty + d * h, ty + b * w + d * h];
        double x0 = xs.Min(), x1 = xs.Max(), y0 = ys.Min(), y1 = ys.Max();
        static bool OpensAtZero(double gx, double gy) => gx > 0 || gx == 0 && gy > 0;
        bool uFromZero = OpensAtZero(d / det, -c / det), vFromZero = OpensAtZero(-b / det, a / det);
        static bool Inside(double t, int size, bool fromZero) => fromZero ? t >= 0 && t < size : t > 0 && t <= size;
        var (rowFrom, rowTo) = Span(y0, y1, clip?.YMin ?? 0, Math.Min(targetHeight, clip?.YMax ?? targetHeight));
        var (columnFrom, columnTo) = Span(x0, x1, clip?.XMin ?? 0, Math.Min(targetWidth, clip?.XMax ?? targetWidth));
        for (long py = rowFrom; py < rowTo; py++)
            for (long px = columnFrom; px < columnTo; px++)
            {
                var (u, v) = Unmap(a, b, c, d, px + 0.5 - tx, py + 0.5 - ty);
                if (!Inside(u, w, uFromZero) || !Inside(v, h, vFromZero)) continue;
                long iu = Math.Clamp((long)Math.Floor(u), 0, w - 1), iv = Math.Clamp((long)Math.Floor(v), 0, h - 1);
                long index = py * targetWidth + px;
                target[index] = BlendOver(target[index], pixels[iv * w + iu], opaque);
            }
    }

    private static (long, long) Span(double from, double to, int min, int max) =>
        (Math.Max(Math.Max(min, 0), (long)Math.Ceiling(from - 0.5)), Math.Min(max, (long)Math.Ceiling(to - 0.5)));

    private static (double U, double V) Unmap(double a, double b, double c, double d, double x, double y)
    {
        if (Math.Abs(a) >= Math.Abs(b))
        {
            double m = b / a, v = (y - m * x) / (d - m * c);
            return ((x - c * v) / a, v);
        }
        else
        {
            double m = a / b, v = (x - m * y) / (c - m * d);
            return ((y - d * v) / b, v);
        }
    }
}
