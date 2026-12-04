using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using As3Transpiler.Extract;
using As3Transpiler.Host;
using Xunit;

namespace As3Transpiler.Tests;

// 抽出の道具（plan 2026-12-04-release-package §1.2）。小さい SWF をテストの中で組み立て、道具が書いた PNG・WAV・MP3 を読み戻す。
// PNG は Host の FileAssets で格納値へ戻し（ceil(色×α÷255)）、SWF の格納値と比べる。本物の inishie.swf は原作の置き場
// （リポジトリのルート）から一時の基準の場所へ写して使い、書いた物は指紋だけで比べる（原作の素材を写さない）。OST.zip は任意の 31 個の
// 名前で組み立て、その名前の指紋を渡す。本物の名前は、原作の置き場の bgm/ から読んで道具の個数と指紋に合うかを確かめる。
public sealed class ExtractTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "opencode", "as3t-extract-" + Guid.NewGuid().ToString("N"));

    public ExtractTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Images => Path.Combine(_root, "assets", "images");
    private string Sounds => Path.Combine(_root, "assets", "sounds");
    private string Bgm => Path.Combine(_root, "bgm");

    // ---- SWF の組み立て（SWF File Format Specification 19 の 2 章〔見出し・タグ〕・SymbolClass・DefineBitsLossless(2)・DefineSound）
    private static byte[] Tag(int code, byte[] body)
    {
        var tag = new MemoryStream();
        var writer = new BinaryWriter(tag);
        if (body.Length < 0x3F) writer.Write((ushort)(code << 6 | body.Length));
        else
        {
            writer.Write((ushort)(code << 6 | 0x3F));
            writer.Write(body.Length);
        }
        writer.Write(body);
        return tag.ToArray();
    }

    private static byte[] Swf(string signature, params byte[][] tags)
    {
        var content = new MemoryStream();
        content.Write([0x00, 0x00, 0x1E, 0x01, 0x00]);   // 枠（RECT。Nbits 0 の 1 バイト）・フレームの速さ 30・フレームの数 1
        foreach (byte[] tag in tags) content.Write(tag);
        content.Write([0x00, 0x00]);                       // End
        byte[] body = content.ToArray();
        var file = new MemoryStream();
        var writer = new BinaryWriter(file);
        writer.Write(Encoding.ASCII.GetBytes(signature));
        writer.Write((byte)13);
        writer.Write(8 + body.Length);
        writer.Write(signature == "CWS" ? Deflate(body) : body);
        return file.ToArray();
    }

    private static byte[] Deflate(byte[] data)
    {
        var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal)) zlib.Write(data);
        return compressed.ToArray();
    }

    private static byte[] SymbolClass(params (int Id, string Name)[] symbols)
    {
        var body = new MemoryStream();
        var writer = new BinaryWriter(body);
        writer.Write((ushort)symbols.Length);
        foreach (var (id, name) in symbols)
        {
            writer.Write((ushort)id);
            writer.Write(Encoding.UTF8.GetBytes(name));
            writer.Write((byte)0);
        }
        return Tag(76, body.ToArray());
    }

    // code 20 の画素は PIX24（予約・R・G・B）、36 は乗算済みの ARGB。どちらも 1 画素 4 バイト（形式 5）。
    private static byte[] Lossless(int code, int id, int format, int width, int height, uint[] argb)
    {
        var body = new MemoryStream();
        var writer = new BinaryWriter(body);
        writer.Write((ushort)id);
        writer.Write((byte)format);
        writer.Write((ushort)width);
        writer.Write((ushort)height);
        var pixels = new byte[argb.Length * 4];
        for (int i = 0; i < argb.Length; i++)
        {
            pixels[i * 4] = code == 20 ? (byte)0 : (byte)(argb[i] >> 24);
            pixels[i * 4 + 1] = (byte)(argb[i] >> 16);
            pixels[i * 4 + 2] = (byte)(argb[i] >> 8);
            pixels[i * 4 + 3] = (byte)argb[i];
        }
        writer.Write(Deflate(pixels));
        return Tag(code, body.ToArray());
    }

    // flags: 形式（4 bit）・周波数の番号（2 bit。0 = 5512・1 = 11025・2 = 22050・3 = 44100）・16 bit か・ステレオか。
    private static byte[] Sound(int id, int format, int rate, bool sixteenBit, byte[] data)
    {
        var body = new MemoryStream();
        var writer = new BinaryWriter(body);
        writer.Write((ushort)id);
        writer.Write((byte)(format << 4 | rate << 2 | (sixteenBit ? 2 : 0)));
        writer.Write((uint)(sixteenBit && format != 2 ? data.Length / 2 : data.Length));   // SampleCount（道具は使わない）
        writer.Write(data);
        return Tag(14, body.ToArray());
    }

    // α と色（色 ≤ α）の全部の組（32896 個）を 256 × 129 の 1 枚に入れる。R は色、G は α − 色、B は色の半分（どれも ≤ α）。残りの画素は 0。
    private static uint[] AllPairs()
    {
        var stored = new uint[256 * 129];
        int i = 0;
        for (uint alpha = 0; alpha < 256; alpha++)
            for (uint color = 0; color <= alpha; color++)
                stored[i++] = alpha << 24 | color << 16 | (alpha - color) << 8 | color / 2;
        return stored;
    }

    private static readonly uint[] Rgb = [0xFF000000, 0xFFFFFFFF, 0xFF102030, 0xFFA0B0C0, 0xFF7F8081, 0xFF010203];

    private static readonly byte[] Pcm16 = [0x01, 0x02, 0xFE, 0xFF, 0x00, 0x80, 0xFF, 0x7F];
    private static readonly byte[] Pcm8 = [0x00, 0x80, 0xFF, 0x01];
    private static readonly byte[] Mp3Frames = [0xFF, 0xFB, 0x90, 0x64, 0x00, 0x01, 0x02, 0x03];

    // 画像 2 枚（Lossless2 の全部の組・Lossless の不透明）・SE 3 個（形式 3 の 16 bit・形式 0 の 8 bit・MP3）と、書かない BGM0（ADPCM）。
    private static byte[] SmallSwf(string signature) => Swf(signature,
        Lossless(36, 3, 5, 256, 129, AllPairs()),
        Lossless(20, 5, 5, 3, 2, Rgb),
        Sound(7, 3, 2, true, Pcm16),
        Sound(8, 0, 1, false, Pcm8),
        Sound(9, 2, 3, true, [0x40, 0x06, .. Mp3Frames]),   // SeekSamples（2 バイト）の後に MP3 のフレーム
        Sound(10, 1, 0, true, [0x00, 0x11, 0x22]),
        SymbolClass((3, "img_all"), (5, "img_rgb"), (7, "Snd1"), (8, "Snd0"), (9, "Snd12"), (10, "BGM0")));

    // FixSoundAssetFormat.py の write_wav_16bit と同じ 44 バイトの見出し（PCM・モノラル・16 bit）。
    private static byte[] Wav(int rate, byte[] pcm16)
    {
        var file = new MemoryStream();
        var writer = new BinaryWriter(file);
        writer.Write("RIFF"u8);
        writer.Write(36 + pcm16.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(pcm16.Length);
        writer.Write(pcm16);
        return file.ToArray();
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string[] Names(string directory) =>
        Directory.GetFiles(directory).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal).ToArray();

    private string BgmZip => Path.Combine(_root, "Inishie-Dungeon OST.zip");

    // 任意の 31 個の BGM の名前と、名前の指紋（序数順に "\n" でつないだ文字列の SHA256。道具の BgmSha256 と同じ作り方）。
    private static readonly string[] AnyBgm = Enumerable.Range(0, 31).Select(i => $"audiostock_{i}.mp3").ToArray();

    private static string BgmFingerprint(IEnumerable<string> names) =>
        Sha256(Encoding.UTF8.GetBytes(string.Join("\n", names.Order(StringComparer.Ordinal))));

    private void WriteZip(IEnumerable<string> entries)
    {
        using var zip = ZipFile.Open(BgmZip, ZipArchiveMode.Create);
        foreach (string name in entries)
        {
            using var stream = zip.CreateEntry(name).Open();
            stream.Write(Encoding.UTF8.GetBytes("曲 " + name));
        }
    }

    // ---- 書く物
    [Fact]
    public void 小さいSWFの画像を非乗算のPNGへ書きFileAssetsの格納値がSWFの格納値に戻る()
    {
        byte[] swf = SmallSwf("FWS");
        File.WriteAllBytes(Path.Combine(_root, "inishie.swf"), swf);
        Directory.CreateDirectory(Images);
        Directory.CreateDirectory(Sounds);
        File.WriteAllText(Path.Combine(Images, "1_img_old.png"), "前の実行");
        File.WriteAllText(Path.Combine(Sounds, "Snd1.mp3"), "前の実行");   // 同じ番号の wav と mp3 を両方残さない
        var output = new StringWriter();

        Assert.Equal(0, Extractor.Run(_root, Sha256(swf), Extractor.BgmSha256, output));

        Assert.Equal(new[] { "3_img_all.png", "5_img_rgb.png" }, Names(Images));
        Assert.Equal(new[] { "Snd0.wav", "Snd1.wav", "Snd12.mp3" }, Names(Sounds));   // 前の実行の Snd1.mp3 は残らない
        var assets = new FileAssets(Path.Combine(_root, "assets"), _ => null);
        var all = assets.Bitmap("img_all")!;
        Assert.Equal((256, 129, true), (all.Width, all.Height, all.SourceHasAlpha));
        Assert.Equal(AllPairs(), all.PremultipliedArgb);
        var rgb = assets.Bitmap("img_rgb")!;
        Assert.Equal((3, 2, false), (rgb.Width, rgb.Height, rgb.SourceHasAlpha));   // Lossless（20）は α の無い PNG（色の型 2）
        Assert.Equal(Rgb, rgb.PremultipliedArgb);
        Assert.Contains("画像 2 枚・SE 3 個", output.ToString());
    }

    [Fact]
    public void 小さいSWFのSEを16bitのWAVとMP3へ書きBGM0は書かない()
    {
        byte[] swf = SmallSwf("FWS");
        File.WriteAllBytes(Path.Combine(_root, "inishie.swf"), swf);
        var output = new StringWriter();

        Assert.Equal(0, Extractor.Run(_root, Sha256(swf), Extractor.BgmSha256, output));

        Assert.Equal(new[] { "Snd0.wav", "Snd1.wav", "Snd12.mp3" }, Names(Sounds));
        Assert.Equal(Wav(22050, Pcm16), File.ReadAllBytes(Path.Combine(Sounds, "Snd1.wav")));                      // 形式 3 の 16 bit はそのまま
        Assert.Equal(Wav(11025, [0x00, 0x80, 0x00, 0x00, 0x00, 0x7F, 0x00, 0x81]), File.ReadAllBytes(Path.Combine(Sounds, "Snd0.wav")));   // (v − 128) << 8
        Assert.Equal(Mp3Frames, File.ReadAllBytes(Path.Combine(Sounds, "Snd12.mp3")));                            // SeekSamples を除く
        Assert.False(Directory.Exists(Bgm));
        Assert.Contains("BGM なしで動きます", output.ToString());
    }

    // 対象は zip のルートの audiostock_*.mp3 だけ（区切りを含む名前は、bgm/ の外へ書かないように対象にしない）。
    [Fact]
    public void CWSのSWFとOSTのzipのルートの31曲を取り出す()
    {
        byte[] swf = SmallSwf("CWS");
        File.WriteAllBytes(Path.Combine(_root, "inishie.swf"), swf);
        WriteZip(AnyBgm.Concat(["readme.txt", "sub/audiostock_1.mp3", "audiostock_\\..\\..\\outside.mp3"]));
        var output = new StringWriter();

        Assert.Equal(0, Extractor.Run(_root, Sha256(swf), BgmFingerprint(AnyBgm), output));

        Assert.Equal(new[] { "3_img_all.png", "5_img_rgb.png" }, Names(Images));
        Assert.Equal(new[] { "Snd0.wav", "Snd1.wav", "Snd12.mp3" }, Names(Sounds));
        Assert.Equal(AnyBgm.Order(StringComparer.Ordinal), Names(Bgm));
        foreach (string name in AnyBgm) Assert.Equal("曲 " + name, File.ReadAllText(Path.Combine(Bgm, name)));
        Assert.False(File.Exists(Path.Combine(_root, "outside.mp3")));
        Assert.Contains("BGM 31 曲", output.ToString());
    }

    // 本物の BGM の名前（原作の置き場の bgm/ の mp3。OST.zip のルートの 31 個と同じ集合）が、道具の個数と指紋に合う。
    [Fact]
    public void 原作の置き場のBGMの名前が道具の個数と指紋に合う()
    {
        var names = Directory.GetFiles(Path.Combine(GenerationTests.Root, "bgm"))
            .Select(file => Path.GetFileName(file))
            .Where(name => name.StartsWith("audiostock_", StringComparison.Ordinal) && name.EndsWith(".mp3", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(Extractor.BgmCount, names.Length);
        Assert.Equal(Extractor.BgmSha256, BgmFingerprint(names));
    }

    // ---- 止まる場合（どの入力の誤りでも何も書かない。前から有る assets も消さない）
    [Theory]
    [InlineData("指紋の違うSWF")]
    [InlineData("扱わない画像の形式")]
    [InlineData("扱わない音の形式")]
    [InlineData("ZWS")]
    [InlineData("名前の揃わないzip")]
    [InlineData("数の揃わないzip")]
    [InlineData("壊れたzip")]
    [InlineData("SWFが無い")]
    public void 入力の誤りでは何も書かずに1で止まる(string kind)
    {
        Directory.CreateDirectory(Images);
        Directory.CreateDirectory(Sounds);
        File.WriteAllText(Path.Combine(Images, "1_img_keep.png"), "前から有る");
        File.WriteAllText(Path.Combine(Sounds, "Snd0.wav"), "前から有る");
        byte[] swf = kind switch
        {
            "扱わない画像の形式" => Swf("FWS", Lossless(36, 3, 3, 1, 1, [0]), SymbolClass((3, "img_x"))),
            "扱わない音の形式" => Swf("FWS", Sound(7, 1, 2, true, [0x00, 0x11]), SymbolClass((7, "Snd3"))),
            "ZWS" => Swf("ZWS"),
            _ => SmallSwf("FWS"),
        };
        if (kind != "SWFが無い") File.WriteAllBytes(Path.Combine(_root, "inishie.swf"), swf);
        string[] bgm = kind == "数の揃わないzip" ? AnyBgm[1..] : AnyBgm;
        if (kind.EndsWith("zip", StringComparison.Ordinal)) WriteZip(bgm);
        if (kind == "壊れたzip")   // 途中で切れたダウンロード（中央ディレクトリが無い）
        {
            byte[] zip = File.ReadAllBytes(BgmZip);
            File.WriteAllBytes(BgmZip, zip[..(zip.Length / 2)]);
        }
        var output = new StringWriter();

        Assert.Equal(1, Extractor.Run(_root, kind == "指紋の違うSWF" ? Extractor.SwfSha256 : Sha256(swf),
            kind == "名前の揃わないzip" ? Extractor.BgmSha256 : BgmFingerprint(bgm), output));

        Assert.Equal(new[] { "1_img_keep.png" }, Names(Images));
        Assert.Equal(new[] { "Snd0.wav" }, Names(Sounds));
        Assert.Equal("前から有る", File.ReadAllText(Path.Combine(Sounds, "Snd0.wav")));
        Assert.False(Directory.Exists(Bgm));
        Assert.Contains("何も書いていません", output.ToString());
        if (kind == "壊れたzip") Assert.Contains("を読めません", output.ToString());
        if (kind == "数の揃わないzip") Assert.Contains("見つかった数 30", output.ToString());
    }

    // ---- 引数と終わり方（成功 0・入力の誤り 1・引数の誤り 2。--no-wait が無ければ Enter を待つ）
    [Fact]
    public void 引数の誤りは2でno_waitが無ければEnterを待つ()
    {
        Assert.Equal(2, Extractor.Command(["--root"], new StringWriter(), new StringReader("")));
        Assert.Equal(2, Extractor.Command(["--x", "--no-wait"], new StringWriter(), new StringReader("")));
        var enter = new StringReader("\n");
        Assert.Equal(1, Extractor.Command(["--root", _root], new StringWriter(), enter));   // inishie.swf が無い
        Assert.Equal(-1, enter.Peek());
        var noWait = new StringReader("\n");
        Assert.Equal(1, Extractor.Command(["--no-wait", "--root", _root], new StringWriter(), noWait));
        Assert.Equal('\n', noWait.Peek());
    }

    // ---- 本物の inishie.swf（2026-12-04 に、書いた物が今の素材〔ffdec_export/assets の画素・audio/se のバイト〕と一致することを 1 回確かめた。
    // plan §5 の Task 1 の記録。今の素材は plan の Task 2 で消すので、ここは固定の指紋で比べる）。指紋は、画像が FileAssets で戻した幅・高さ・
    // SourceHasAlpha・格納値（PNG の圧縮に依らない）、SE がバイトの SHA256 の、名前ごとの行を連ねた文字列の SHA256。
    [Fact]
    public void 原作のSWFから画像66枚とSE176個を書く()
    {
        File.Copy(Path.Combine(GenerationTests.Root, "inishie.swf"), Path.Combine(_root, "inishie.swf"));
        var output = new StringWriter();

        Assert.Equal(0, Extractor.Run(_root, Extractor.SwfSha256, Extractor.BgmSha256, output));

        Assert.Equal(66, Names(Images).Length);
        Assert.Equal(176, Names(Sounds).Length);
        var assets = new FileAssets(Path.Combine(_root, "assets"), _ => null);
        var lines = Names(Images).Select(name =>
        {
            var image = assets.Bitmap(name[(name.IndexOf('_') + 1)..^4])!;
            return $"images/{name} {image.Width} {image.Height} {image.SourceHasAlpha} {Sha256(MemoryMarshal.AsBytes(image.PremultipliedArgb.AsSpan()).ToArray())}\n";
        }).Concat(Names(Sounds).Select(name => $"sounds/{name} {Sha256(File.ReadAllBytes(Path.Combine(Sounds, name)))}\n"));
        Assert.Equal("7ca8081b62deeb83fb534acaf7ae27a7381c5d0c3a6ddf3af7deea8ab2909db7", Sha256(Encoding.UTF8.GetBytes(string.Concat(lines))));
        Assert.Contains("画像 66 枚・SE 176 個", output.ToString());
    }
}
