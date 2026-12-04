using As3Transpiler.Runtime;

namespace As3Transpiler.Host;

// 資産の口（plan §3 の契約 2）。抽出の道具（Extract）が基準の場所の assets/ へ書いた物（`images/<id>_<クラス名>.png`・`sounds/Snd<N>.wav|.mp3`）と、
// SWF のタイムラインの値（SwfTimeline）から供給する。画像は PNG（非乗算）を、格納値（乗算済み ARGB）へ ceil(p×a/255) で戻す（非乗算値 p は
// 格納値 s から floor(s×255/a) で作られている。FFDec の書き出しと同じ。Probe の StraightRgbaImage・設計 §6）。音は HostSound（クラス名・
// SWF の DefineSound の長さ〔SwfSounds〕・書いたファイル。設計 §4.5。音の口へそのまま渡す）。
public sealed class FileAssets : IFlashAssets
{
    private readonly Dictionary<string, string> _images = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _sounds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BitmapAsset> _decoded = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TimelineSymbol?> _symbols = new(StringComparer.Ordinal);
    private readonly Func<string, Type?> _classes;

    public FileAssets(string assetsDirectory, Func<string, Type?> classes)
    {
        _classes = classes;
        foreach (string file in Directory.EnumerateFiles(Path.Combine(assetsDirectory, "images"), "*.png")) _images[ClassName(file)] = file;
        foreach (string file in Directory.EnumerateFiles(Path.Combine(assetsDirectory, "sounds")))
            if (file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
                _sounds[ClassName(file)] = file;
    }

    // `<id>_<クラス名>.<拡張子>`（画像）・`<クラス名>.<拡張子>`（音）のクラス名。
    private static string ClassName(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        int underscore = name.IndexOf('_');
        return underscore < 0 ? name : name[(underscore + 1)..];
    }

    public BitmapAsset? Bitmap(string className)
    {
        if (_decoded.TryGetValue(className, out var cached)) return cached;
        if (!_images.TryGetValue(className, out var file)) return null;
        var image = Png.Read(File.ReadAllBytes(file));
        var stored = new uint[image.Width * image.Height];
        for (int i = 0; i < stored.Length; i++)
        {
            uint alpha = image.Rgba[i * 4 + 3];
            stored[i] = alpha << 24 | Premultiply(image.Rgba[i * 4], alpha) << 16 | Premultiply(image.Rgba[i * 4 + 1], alpha) << 8 | Premultiply(image.Rgba[i * 4 + 2], alpha);
        }
        // 画素は資産の口の呼び手（BitmapData）が写すので、同じ配列を何度渡してよい。
        return _decoded[className] = new BitmapAsset(image.Width, image.Height, stored, image.HasAlpha);
    }

    private static uint Premultiply(byte straight, uint alpha) => (straight * alpha + 254) / 255;

    // SWF に DefineSound の無いクラスは null。ファイルは wav・mp3 だけ（BGM0 は抽出の道具が書かないので null）。
    public object? Sound(string className) =>
        SwfSounds.LengthMilliseconds(className) is { } length ? new HostSound(className, length, _sounds.GetValueOrDefault(className)) : null;

    public TimelineSymbol? MovieClip(string className)
    {
        if (!_symbols.TryGetValue(className, out var symbol)) _symbols[className] = symbol = SwfTimeline.Symbol(className, _classes);
        return symbol;
    }
}

// データの口（URLLoader.load）。URL を root の下の相対パスとして読む（`\` と `/` は区切り）。絶対パス・スキーム（`:`）・root の外・無いファイルは null。
public sealed class FileData : IFlashData
{
    private readonly string _root;

    public FileData(string root) => _root = Path.GetFullPath(root);

    public byte[]? Read(string url)
    {
        if (url.Contains(':') || url.StartsWith('/') || url.StartsWith('\\')) return null;
        string path = Path.GetFullPath(Path.Combine(_root, url.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
        string prefix = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
        return File.ReadAllBytes(path);
    }
}

// 保存の口（メモリ。テストと、新規開始のヘッドレスの実行）。
public sealed class MemorySave : IFlashSave
{
    private readonly Dictionary<(string, string), string> _contents = new();

    public string? Read(string name, string localPath) => _contents.GetValueOrDefault((name, localPath));
    public void Write(string name, string localPath, string contents) => _contents[(name, localPath)] = contents;
}

// 保存の口（ディレクトリのファイル。Godot は user:// の下）。ファイルの名前は、パスの `/` を `_` にした前置きと名前（"/" と "" は別のファイル）。
public sealed class FileSave : IFlashSave
{
    private readonly string _directory;

    public FileSave(string directory) => _directory = directory;

    private string PathOf(string name, string localPath) => Path.Combine(_directory, localPath.Replace('/', '_') + name + ".json");

    public string? Read(string name, string localPath)
    {
        string path = PathOf(name, localPath);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public void Write(string name, string localPath, string contents)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(PathOf(name, localPath), contents);
    }
}
