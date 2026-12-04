using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace As3Transpiler.Extract;

// SWF の読込み（SWF File Format Specification 19。2 章の見出しとタグ・SymbolClass〔76〕・DefineBitsLossless〔20〕と
// DefineBitsLossless2〔36〕・DefineSound〔14〕）。原作の SWF に有る形だけを扱い、ほかの形は入力の誤りで止まる
// （2026-12-04 に原作の全タグを数えた: 画像は Lossless 8・Lossless2 58 でどれも形式 5、SE は形式 3 の 16 bit 124・形式 0 の
// 8 bit 28・MP3 24 でどれもモノラル。ほかの DefineSound は BGM0 の ADPCM だけ）。
internal static class Swf
{
    public sealed record Tag(int Code, byte[] Body);

    private static readonly int[] Rates = [5512, 11025, 22050, 44100];

    // 見出しの 8 バイト（署名・版・長さ）の後の本体（CWS は zlib を解く）の、枠・フレームの速さ・フレームの数の後のタグ（End まで）。
    public static List<Tag> Tags(byte[] file)
    {
        string signature = Encoding.ASCII.GetString(file, 0, 3);
        byte[] body = signature switch
        {
            "FWS" => file[8..],
            "CWS" => Inflate(file.AsSpan(8)),
            _ => throw new InputException($"inishie.swf の署名 {signature} は扱いません（FWS・CWS だけ）。"),
        };
        int position = (5 + (body[0] >> 3) * 4 + 7) / 8 + 4;
        var tags = new List<Tag>();
        while (true)
        {
            int header = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(position));
            int code = header >> 6, length = header & 0x3F;
            position += 2;
            if (length == 0x3F)
            {
                length = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(position));
                position += 4;
            }
            if (code == 0) return tags;
            tags.Add(new Tag(code, body[position..(position + length)]));
            position += length;
        }
    }

    // SymbolClass（76。主タイムラインに複数あってよい）の文字の ID → クラス名。
    public static Dictionary<int, string> ClassNames(List<Tag> tags)
    {
        var names = new Dictionary<int, string>();
        foreach (var tag in tags.Where(tag => tag.Code == 76))
        {
            int count = U16(tag.Body, 0), position = 2;
            for (int i = 0; i < count; i++)
            {
                int end = Array.IndexOf(tag.Body, (byte)0, position + 2);
                names.Add(U16(tag.Body, position), Encoding.UTF8.GetString(tag.Body, position + 2, end - position - 2));
                position = end + 1;
            }
        }
        return names;
    }

    // DefineBitsLossless（20）・DefineBitsLossless2（36）の全部を `<文字の ID>_<クラス名>.png` へ（FFDec の書き出しと同じ名前）。
    // 形式 5 だけ（1 画素 4 バイト。20 は PIX24〔予約・R・G・B〕で α 255、36 は乗算済みの ARGB）。PNG は非乗算で、色は
    // floor(255 × 格納値 ÷ α)（α 0 は 0）。Host の FileAssets が ceil(色 × α ÷ 255) で格納値へ戻す（Host/FilePorts.cs）。
    // 20 は α の無い PNG（色の型 2）にする。FFDec の書き出しと同じで、FileAssets の SourceHasAlpha（Runtime/FlashEnvironment.cs の
    // BitmapAsset）が false になる。格納値は 色 ≤ α（乗算済み）なので、255 を超える色は checked の桁あふれで止まる（原作に無い）。
    public static List<(string Name, byte[] Bytes)> Images(List<Tag> tags, Dictionary<int, string> names)
    {
        var images = new List<(string, byte[])>();
        foreach (var tag in tags.Where(tag => tag.Code is 20 or 36))
        {
            int id = U16(tag.Body, 0), format = tag.Body[2], width = U16(tag.Body, 3), height = U16(tag.Body, 5);
            string name = $"{id}_{names[id]}";
            if (format != 5) throw new InputException($"画像 {name} の形式 {format} は扱いません（形式 5 だけ）。");
            byte[] stored = Inflate(tag.Body.AsSpan(7));
            int channels = tag.Code == 20 ? 3 : 4;
            var pixels = new byte[width * height * channels];
            for (int i = 0; i < width * height; i++)
            {
                int alpha = tag.Code == 20 ? 255 : stored[i * 4];
                for (int c = 0; c < 3; c++) pixels[i * channels + c] = alpha == 0 ? (byte)0 : checked((byte)(255 * stored[i * 4 + 1 + c] / alpha));
                if (channels == 4) pixels[i * 4 + 3] = (byte)alpha;
            }
            images.Add((name + ".png", PngWriter.Write(width, height, channels, pixels)));
        }
        return images;
    }

    // DefineSound（14）のうち、クラス名が Snd<N> の音（原作の SE。Snd0〜Snd175）を `Snd<N>.wav|.mp3` へ。ほかは BGM0（ADPCM。
    // 原作 Sounds.as の bgmLoad が BGM の代わりに作る無音。GodotHost は鳴らさない）だけなので書かない。
    // 無圧縮の PCM（形式 3 の 16 bit はそのまま・形式 0 の 8 bit は (v − 128) << 8）は 16 bit のモノラルの WAV、MP3（形式 2）は
    // SoundData の先頭の SeekSamples（2 バイト）を除いた残り。tools/FixSoundAssetFormat.py の write_wav_16bit と同じ形。
    public static List<(string Name, byte[] Bytes)> Sounds(List<Tag> tags, Dictionary<int, string> names)
    {
        var sounds = new List<(string, byte[])>();
        foreach (var tag in tags.Where(tag => tag.Code == 14))
        {
            int id = U16(tag.Body, 0), flags = tag.Body[2];
            if (!names.TryGetValue(id, out string? name) || !IsSoundEffect(name)) continue;
            int format = flags >> 4, rate = Rates[flags >> 2 & 3], bits = (flags & 2) != 0 ? 16 : 8;
            bool stereo = (flags & 1) != 0;
            byte[] data = tag.Body[7..];
            sounds.Add((format, bits, stereo) switch
            {
                (3, 16, false) => (name + ".wav", Wav(rate, data)),
                (0, 8, false) => (name + ".wav", Wav(rate, Widen(data))),
                (2, _, _) => (name + ".mp3", data[2..]),
                _ => throw new InputException(
                    $"SE {name}（ID {id}）の形（形式 {format}・{bits} bit・{(stereo ? "ステレオ" : "モノラル")}）は扱いません（形式 3 の 16 bit・形式 0 の 8 bit のモノラルと、形式 2 の MP3 だけ）。"),
            });
        }
        return sounds;
    }

    private static bool IsSoundEffect(string name) =>
        name.Length > 3 && name.StartsWith("Snd", StringComparison.Ordinal) && name.AsSpan(3).IndexOfAnyExceptInRange('0', '9') < 0;

    private static byte[] Widen(byte[] unsigned8)
    {
        var pcm16 = new byte[unsigned8.Length * 2];
        for (int i = 0; i < unsigned8.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(pcm16.AsSpan(i * 2), (short)((unsigned8[i] - 128) << 8));
        return pcm16;
    }

    // 44 バイトの見出し（RIFF・fmt〔PCM・1 チャンネル・16 bit〕・data）と 16 bit の標本。
    private static byte[] Wav(int rate, byte[] pcm16)
    {
        var wav = new byte[44 + pcm16.Length];
        var span = wav.AsSpan();
        "RIFF"u8.CopyTo(span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], 36 + pcm16.Length);
        "WAVEfmt "u8.CopyTo(span[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);
        "data"u8.CopyTo(span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], pcm16.Length);
        pcm16.CopyTo(span[44..]);
        return wav;
    }

    private static int U16(byte[] bytes, int position) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(position));

    private static byte[] Inflate(ReadOnlySpan<byte> compressed)
    {
        using var input = new MemoryStream(compressed.ToArray());
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }
}
