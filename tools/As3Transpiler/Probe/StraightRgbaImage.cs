namespace As3Transpiler.Probe;

// 素材の非乗算 RGBA8（行優先・1画素 R,G,B,A の4byte。Godot の Image（Rgba8）の GetData と同じ並び）。PNG のデコードは
// ホストに入れない（Preview は Godot の Image で、テストは固定画素で供給する）。
public sealed class StraightRgbaImage
{
    private readonly byte[] _rgba;

    public StraightRgbaImage(int width, int height, byte[] rgba)
    {
        if (width < 1 || height < 1 || rgba.Length != (long)width * height * 4)
            throw new ArgumentException($"寸法と画素列の長さが一致しません: {width}x{height}・{rgba.Length}byte", nameof(rgba));
        Width = width;
        Height = height;
        _rgba = (byte[])rgba.Clone();
    }

    public int Width { get; }
    public int Height { get; }

    // SWF の格納値（乗算済み ARGB）へ戻す。FFDec の書き出した PNG の非乗算値 p は格納値 s から floor(s*255/a) で作られており、
    // s = ceil(p*a/255) で全画素を復元できる（経路調査§3.3。setPixel32 と同じ (p*a+127)/255 では effect の222画素がずれる）。
    public uint[] ToPremultipliedArgb()
    {
        var stored = new uint[Width * Height];
        for (int i = 0; i < stored.Length; i++)
        {
            uint alpha = _rgba[i * 4 + 3];
            stored[i] = alpha << 24 | Premultiply(_rgba[i * 4], alpha) << 16 | Premultiply(_rgba[i * 4 + 1], alpha) << 8 | Premultiply(_rgba[i * 4 + 2], alpha);
        }
        return stored;
    }

    private static uint Premultiply(byte straight, uint alpha) => (straight * alpha + 254) / 255;
}
