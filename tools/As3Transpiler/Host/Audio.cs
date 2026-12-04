using System.Buffers.Binary;
using System.Globalization;
using As3Transpiler.Runtime;

namespace As3Transpiler.Host;

// Host の音（Godot での起動の設計 §4.5・plan §3 の契約 2）。資産の口と音の口がやり取りする音の値・BGM の URL の解決と MP3 の長さ・
// ヘッドレスの音の口。

// 音の値（資産の口の Sound と、音の口の Load が返す。Runtime からは不透明で、音の口へそのまま戻る）。Name は記録の名前（クラス名か URL）、
// LengthMilliseconds は音の長さ（Ruffle の get_sound_duration に当たる）、File は鳴らすファイル（無ければ null）。
public sealed record HostSound(string Name, double LengthMilliseconds, string? File);

public static class SoundFiles
{
    private const string BgmPrefix = "./bgm/";

    // 原作の bgmLoad（Sounds.as:618）の URL `./bgm/<名前>.mp3` を、リポジトリの `bgm/<名前>.mp3` へ解決する（設計 §4.5）。形の違う URL・
    // 名前に区切りを含む URL は Host が扱わない（原作は作らない: trial_flag の枝の :623 は通らない）ので未実装の印。
    public static string ResolveBgm(string repositoryRoot, string url)
    {
        string name = url.StartsWith(BgmPrefix, StringComparison.Ordinal) && url.EndsWith(".mp3", StringComparison.Ordinal) ? url[BgmPrefix.Length..] : "";
        if (name.Length == 0 || name.IndexOfAny(['/', '\\', ':']) >= 0 || name.StartsWith('.'))
            throw new AsNotImplementedException($"音の口が扱わない URL: {url}");
        return Path.Combine(repositoryRoot, "bgm", name);
    }

    // URL の BGM（音の値）。長さは MP3 の最初のフレームの Xing/Info から。ファイルが無ければ null（BGM を置いていない利用者。Runtime は
    // 読込みの失敗にする: 設計 §4.5）。
    public static HostSound? LoadBgm(string repositoryRoot, string url) =>
        ResolveBgm(repositoryRoot, url) is var path && File.Exists(path) ? new HostSound(url, Mp3LengthMilliseconds(File.ReadAllBytes(path)), path) : null;

    // MP3 の長さ（Ruffle f442d833 core/src/backend/audio/decoders/mp3.rs:187-201 mp3_metadata → symphonia 0.5.5
    // symphonia-bundle-mp3/src/demuxer.rs:95-155）: 最初のフレームの Xing/Info のフレームの数 × 1 フレームの標本の数（Layer III は
    // MPEG-1 で 1152、MPEG-2・2.5 で 576。common.rs:148-154）÷ 周波数。gapless は既定で切（symphonia-core/src/formats.rs:90-98）なので、
    // 遅延と詰め物は引かない。Xing/Info の無い形（VBRI・ビットレートからの見積り: demuxer.rs:134-155・:561-611）は、原作の bgm の 31 曲に
    // 無いので持たない（NotSupportedException）。
    public static double Mp3LengthMilliseconds(byte[] data)
    {
        int position = 0;
        // ID3v2（先頭 10 バイトの大きさは 7 ビットずつ。フッターの旗があれば 10 バイト足す）。
        if (data.Length >= 10 && data[0] == 'I' && data[1] == 'D' && data[2] == '3')
            position = 10 + (data[6] << 21 | data[7] << 14 | data[8] << 7 | data[9]) + ((data[5] & 0x10) != 0 ? 10 : 0);
        if (data.Length < position + 4 || data[position] != 0xFF || (data[position + 1] & 0xE0) != 0xE0)
            throw new NotSupportedException("MP3 の最初のフレームが ID3v2 の直後にありません。");
        uint header = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position));
        int version = (int)(header >> 19) & 3;   // 3: MPEG-1・2: MPEG-2・0: MPEG-2.5
        int layer = (int)(header >> 17) & 3;     // 1: Layer III
        int rateIndex = (int)(header >> 10) & 3;
        bool mono = ((header >> 6) & 3) == 3;
        if (version == 1 || layer != 1 || rateIndex == 3) throw new NotSupportedException("Layer III でない MP3 のフレームです。");
        int rate = new[] { 44100, 48000, 32000 }[rateIndex] >> (version == 3 ? 0 : version == 2 ? 1 : 2);
        int sideInfo = version == 3 ? (mono ? 17 : 32) : (mono ? 9 : 17);
        int samplesPerFrame = version == 3 ? 1152 : 576;
        // Xing/Info（demuxer.rs:639-690・:819-845）: サイド情報が全部 0 で、その直後に "Xing" か "Info"、旗の 1 ビット目があればフレームの数。
        var frame = data.AsSpan(position);
        if (frame.Length >= 4 + sideInfo + 12 && !frame[4..(4 + sideInfo)].ContainsAnyExcept((byte)0)
            && frame.Slice(4 + sideInfo, 4) is var tag && (tag.SequenceEqual("Xing"u8) || tag.SequenceEqual("Info"u8))
            && (BinaryPrimitives.ReadUInt32BigEndian(frame[(8 + sideInfo)..]) & 1) != 0)
            return BinaryPrimitives.ReadUInt32BigEndian(frame[(12 + sideInfo)..]) * (double)samplesPerFrame * 1000 / rate;
        throw new NotSupportedException("Xing/Info のフレームの数の無い MP3 です（Host は長さを決めない）。");
    }
}

// 音の口（ヘッドレス。鳴らさずに要求を記録する）。終わりと位置は Runtime が、音の長さ（Length）と時計の口から決める（設計 §4.5）。
// 音は HostSound（資産の口・Load の戻り）で、長さはその値（SWF の DefineSound・MP3 の Xing/Info）。Godot のホストの口も同じ長さを返す
// （ホストが違っても SOUND_COMPLETE を配るフレームが同じになる）。Load は `./bgm/` の URL をリポジトリの mp3 へ解決する（SoundFiles。
// ファイルが無ければ null）。
public sealed class RecordingAudio : IFlashAudio
{
    private readonly string _repositoryRoot;
    private readonly List<string> _requests = new();
    private int _next;

    public RecordingAudio(string repositoryRoot) => _repositoryRoot = repositoryRoot;

    public IReadOnlyList<string> Requests => _requests;

    public int Play(object sound, double startTime, int loops, double volume, double pan)
    {
        int channel = ++_next;
        Record($"play {channel} {Host(sound).Name} {startTime} {loops} {volume} {pan}");
        return channel;
    }

    public void Stop(int channel) => Record($"stop {channel}");

    public void SetTransform(int channel, double volume, double pan) => Record($"transform {channel} {volume} {pan}");

    public double Length(object sound) => Host(sound).LengthMilliseconds;

    public object? Load(string url)
    {
        Record($"load {url}");
        return SoundFiles.LoadBgm(_repositoryRoot, url);
    }

    private static HostSound Host(object sound) => sound as HostSound ?? throw new ArgumentException($"音の値が HostSound でありません: {sound}");

    private void Record(FormattableString request) => _requests.Add(request.ToString(CultureInfo.InvariantCulture));
}
