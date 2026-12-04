using System.Buffers.Binary;
using System.IO.Compression;

namespace As3Transpiler.Host;

// PNG の読込み（抽出の道具の書き出しの形〔FFDec と同じ〕だけ:ビット深度 8・色の型 2〔RGB〕と 6〔RGBA〕・インターレースなし）。Godot に依らないヘッドレスの
// 資産の口のため。ほかの形は NotSupportedException（資産の誤り）。PNG の仕様（W3C Portable Network Graphics 第 2 版）の 5〜9 節。
internal static class Png
{
    internal sealed record Image(int Width, int Height, byte[] Rgba, bool HasAlpha);

    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static Image Read(byte[] bytes)
    {
        if (bytes.Length < 8 || !bytes.AsSpan(0, 8).SequenceEqual(Signature)) throw new NotSupportedException("PNG の署名がありません。");
        int width = 0, height = 0, colorType = -1;
        using var compressed = new MemoryStream();
        int position = 8;
        while (position + 12 <= bytes.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(position));
            string type = System.Text.Encoding.ASCII.GetString(bytes, position + 4, 4);
            var data = bytes.AsSpan(position + 8, length);
            position += 12 + length;
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                int depth = data[8];
                colorType = data[9];
                if (depth != 8 || colorType is not (2 or 6) || data[10] != 0 || data[11] != 0 || data[12] != 0)
                    throw new NotSupportedException($"PNG の形（深度 {depth}・色の型 {colorType}・インターレース {data[12]}）は読みません。");
            }
            else if (type == "IDAT") compressed.Write(data);
            else if (type == "IEND") break;
        }
        if (colorType < 0) throw new NotSupportedException("PNG に IHDR がありません。");
        int channels = colorType == 6 ? 4 : 3;
        int stride = width * channels;
        var raw = new byte[(stride + 1) * height];
        compressed.Position = 0;
        using (var inflater = new ZLibStream(compressed, CompressionMode.Decompress)) inflater.ReadExactly(raw);
        var pixels = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            int filter = raw[y * (stride + 1)];
            var line = raw.AsSpan(y * (stride + 1) + 1, stride);
            var output = pixels.AsSpan(y * stride, stride);
            var previous = y == 0 ? Span<byte>.Empty : pixels.AsSpan((y - 1) * stride, stride);
            for (int x = 0; x < stride; x++)
            {
                int left = x >= channels ? output[x - channels] : 0;
                int up = y > 0 ? previous[x] : 0;
                int upLeft = x >= channels && y > 0 ? previous[x - channels] : 0;
                int predictor = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, upLeft),
                    _ => throw new NotSupportedException($"PNG のフィルター {filter} は読みません。"),
                };
                output[x] = (byte)(line[x] + predictor);
            }
        }
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            rgba[i * 4] = pixels[i * channels];
            rgba[i * 4 + 1] = pixels[i * channels + 1];
            rgba[i * 4 + 2] = pixels[i * channels + 2];
            rgba[i * 4 + 3] = channels == 4 ? pixels[i * channels + 3] : (byte)255;
        }
        return new Image(width, height, rgba, colorType == 6);
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
