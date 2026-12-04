using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace As3Transpiler.Extract;

// 抽出の道具（plan 2026-12-04-release-package §1.2）。基準の場所（既定は exe のフォルダ。--root で変える）の inishie.swf から
// 画像（assets/images/<文字の ID>_<クラス名>.png）と SE（assets/sounds/Snd<N>.wav|.mp3）を、Inishie-Dungeon OST.zip があれば
// BGM（bgm/audiostock_*.mp3）を取り出す。入力（SWF と zip）を全部読んで確かめてから書き始め、どの入力の誤りでも何も書かない。
// 終了コードは、成功 0・入力の誤り 1・引数の誤り 2。
public static class Extractor
{
    // 開発に使った SWF の SHA256。生成物の DLL はこの SWF の AS3 から作ったので、別の版の画像・音と組み合わせない。
    public const string SwfSha256 = "555d4a74d1bb4ec64bfad4254fdb9e320f298bc0f1f968b47e33b8f9a2782c23";

    private const string SwfName = "inishie.swf";
    private const string BgmZipName = "Inishie-Dungeon OST.zip";

    // OST.zip のルートの audiostock_*.mp3 の個数と、名前の指紋（名前を序数順に "\n" でつないだ文字列の SHA256）。原作 Sounds.as の
    // bgm_name[1〜31]（:243-273。bgmLoad が "./bgm/" + 名前 + ".mp3" を読む）・開発で使ってきた bgm/ の 31 個と同じ集合（2026-12-04 に
    // 突き合わせた。ExtractTests が原作の置き場の bgm/ から確かめる）。名前そのものは原作の素材の写しなので持たない。
    public const int BgmCount = 31;
    public const string BgmSha256 = "285cb0805d73cebbde8dff3c689f2cbf60515ebd6b4fa2888d4e94f80e60ef86";

    // コマンド行: [--root <基準の場所>] [--no-wait]。--no-wait が無ければ、終わりに Enter を待つ（ダブルクリックで開いた窓がすぐ消えないように）。
    public static int Command(string[] args, TextWriter output, TextReader input)
    {
        int code = Root(args, output) is { } root ? Run(root, SwfSha256, BgmSha256, output) : 2;
        if (!args.Contains("--no-wait"))
        {
            output.WriteLine("Enter を押すと閉じます。");
            input.ReadLine();
        }
        return code;
    }

    // 基準の場所（引数の誤りは null）。
    private static string? Root(string[] args, TextWriter output)
    {
        string root = AppContext.BaseDirectory;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--no-wait") continue;
            if (args[i] == "--root" && i + 1 < args.Length)
            {
                root = args[++i];
                continue;
            }
            output.WriteLine($"引数の誤り: {args[i]}");
            output.WriteLine("使い方: extract [--root <基準の場所>] [--no-wait]");
            return null;
        }
        return root;
    }

    // swfSha256・bgmSha256 は inishie.swf の SHA256 と OST.zip の名前の指紋の期待値（道具は SwfSha256・BgmSha256。テストは組み立てた
    // SWF・zip の値を渡す）。
    public static int Run(string root, string swfSha256, string bgmSha256, TextWriter output)
    {
        root = Path.GetFullPath(root);
        string swfPath = Path.Combine(root, SwfName);
        List<(string Name, byte[] Bytes)> images, sounds;
        List<(string Name, byte[] Bytes)>? bgm;
        try
        {
            if (!File.Exists(swfPath)) throw new InputException($"{SwfName} がありません: {swfPath}");
            byte[] swf = File.ReadAllBytes(swfPath);
            string sha256 = Sha256(swf);
            if (sha256 != swfSha256)
                throw new InputException($"{SwfName} の SHA256 が開発に使った物と違います（{sha256}。期待 {swfSha256}）。別の版の SWF は使えません。");
            var tags = Swf.Tags(swf);
            var names = Swf.ClassNames(tags);
            images = Swf.Images(tags, names);
            sounds = Swf.Sounds(tags, names);
            bgm = ReadBgm(Path.Combine(root, BgmZipName), bgmSha256);
        }
        catch (InputException error)
        {
            output.WriteLine(error.Message);
            output.WriteLine("何も書いていません。");
            return 1;
        }

        string assets = Path.Combine(root, "assets");
        Write(Path.Combine(assets, "images"), images);
        Write(Path.Combine(assets, "sounds"), sounds);
        output.WriteLine($"画像 {images.Count} 枚・SE {sounds.Count} 個を {assets} へ書きました。");
        if (bgm is null)
        {
            output.WriteLine($"{BgmZipName} が無いので、BGM は取り出しませんでした（BGM なしで動きます）。");
            return 0;
        }
        string bgmDirectory = Path.Combine(root, "bgm");
        Directory.CreateDirectory(bgmDirectory);
        foreach (var (name, bytes) in bgm) File.WriteAllBytes(Path.Combine(bgmDirectory, name), bytes);
        output.WriteLine($"BGM {bgm.Count} 曲を {bgmDirectory} へ取り出しました。");
        return 0;
    }

    // zip のルートの audiostock_*.mp3 の個数と名前の指紋が合うときだけ、その中身（zip が無ければ null）。区切り（/・\）を含む名前は
    // 対象にしない（bgm/ の外へ書かない）。ほかの項目は見ない。読めない zip（途中で切れたダウンロードなど）も入力の誤り。
    private static List<(string Name, byte[] Bytes)>? ReadBgm(string path, string bgmSha256)
    {
        if (!File.Exists(path)) return null;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var entries = zip.Entries
                .Where(entry => entry.FullName.IndexOfAny(['/', '\\']) < 0
                    && entry.FullName.StartsWith("audiostock_", StringComparison.Ordinal) && entry.FullName.EndsWith(".mp3", StringComparison.Ordinal))
                .ToList();
            string names = string.Join("\n", entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal));
            if (entries.Count != BgmCount || Sha256(Encoding.UTF8.GetBytes(names)) != bgmSha256)
                throw new InputException($"{BgmZipName} のルートの audiostock_*.mp3 が開発に使った {BgmCount} 曲と揃いません（見つかった数 {entries.Count}）。");
            return entries.Select(entry =>
            {
                using var stream = entry.Open();
                var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                return (entry.FullName, bytes.ToArray());
            }).ToList();
        }
        catch (InvalidDataException error)
        {
            throw new InputException($"{BgmZipName} を読めません（{error.Message}）。ダウンロードし直してください。");
        }
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    // 中のファイルを消してから書く（前の実行の物を残さない: ある番号の SE が wav と mp3 の両方になると、FileAssets が列挙の後の方を取る）。
    // ディレクトリそのものは消さない（worktree のジャンクションの先を壊さない）。
    private static void Write(string directory, List<(string Name, byte[] Bytes)> files)
    {
        Directory.CreateDirectory(directory);
        foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
        foreach (var (name, bytes) in files) File.WriteAllBytes(Path.Combine(directory, name), bytes);
    }
}

// 入力の誤り（SWF が無い・指紋が違う・扱わない形・zip の名前が揃わない）。終了コード 1 で、何も書かない。
internal sealed class InputException(string message) : Exception(message);
