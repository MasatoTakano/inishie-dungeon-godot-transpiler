using As3Transpiler.Host;
using As3Transpiler.Runtime;

namespace As3Transpiler.GodotHost;

// Godot の音の口の段取り（IFlashAudio。Godot に依らない部分で、tests でも同じソースをコンパイルする）。Godot の再生へ写すのは GodotAudio。
// plan §3 の契約 1・2 と Godot での起動の設計 §4.5:
//  - Length は HostSound.LengthMilliseconds（SWF の DefineSound の表・MP3 の Xing/Info）を返す。Godot の流れの長さは使わない（使うと、
//    ヘッドレスの口 RecordingAudio と SOUND_COMPLETE を配るフレームが変わり、決定性が壊れる）。
//  - Load は `./bgm/<名前>.mp3` を、リポジトリの bgm/ へ解決する（RecordingAudio と同じ SoundFiles）。ファイルが無ければ null で、Runtime は
//    読込みの失敗にし、その音の Play を口へ渡さない（BGM を置いていない利用者は、BGM が鳴らないだけ: 配布物の plan §1.4）。
//  - 再生の終わり（Task 5 の M7。Runtime は自分の時計で終わったと決めた再生を口へ知らせない）: 口は、Play を受けたときの時計の値（Runtime の
//    SoundChannel が始めた時刻と同じ値）から、Runtime と同じ式 `始めた時刻 + 回数 × (長さ − 開始)` で終わりの時刻を持ち、毎フレームの
//    RunFrame の後の Update で、時計がそこに達した再生を止める。Runtime が SOUND_COMPLETE を配るのと同じフレームで止まるので、Tick が
//    実時間より進んでも口の再生が残らない（bgmCompFunc の鳴らし直しと重ならない）。実時間で先に鳴り終わった再生（Tick が遅れたとき）は、
//    終わりのフレームまで黙っている（回数を超えて鳴らし直さない）。
//  - Godot の再生を始めるのは、Play を受けたフレームの後の Update（そのフレームの中の SetTransform の音量で始める。原作は play の直後に
//    soundTransform を書く: Sounds.as:296-302。Ruffle も変換をフレームの終わりに口へ渡す: core/src/backend/audio.rs:784-795）。始める前に
//    止めた・終わった再生は鳴らさない。
//  - 左右（pan）は受け取るだけで鳴らし分けない（GodotAudio の注）。
//  - BGM0（ファイルの無い HostSound。FFDec は .flv に書き出す）は鳴らさない（無音。決め方は plan §6 の Task 7 の記録）。ほかの音でファイルが
//    無いのは資産の配置の誤りで、Play で止める（未実装を黙って通さない）。
public sealed class AudioSchedule : IFlashAudio
{
    public const string SilentBgm = "BGM0";

    private readonly Func<int> _clock;
    private readonly string _repositoryRoot;
    private readonly List<Playback> _playing = new();
    private readonly List<int> _stopped = new();
    private readonly Dictionary<int, double> _volumes = new();
    private int _next;

    // clock は Runtime と同じ時計の口（FlashEnvironment.Timer。Host は `int(フレーム × 1000 / 30)`）。
    public AudioSchedule(Func<int> clock, string repositoryRoot)
    {
        _clock = clock;
        _repositoryRoot = repositoryRoot;
    }

    public int Play(object sound, double startTime, int loops, double volume, double pan)
    {
        var host = AsHostSound(sound);
        if (host.File is null && host.Name != SilentBgm)
            throw new InvalidOperationException($"音のファイルがありません: {host.Name}（資産の配置の道具 prepare_assets.py を実行してください）");
        var playback = new Playback(++_next, host, startTime, loops, _clock() + loops * (host.LengthMilliseconds - startTime), volume);
        _playing.Add(playback);
        return playback.Channel;
    }

    public void Stop(int channel)
    {
        var playback = Find(channel);
        _playing.Remove(playback);
        _volumes.Remove(channel);
        if (playback.Started && playback.Audible) _stopped.Add(channel);
    }

    public void SetTransform(int channel, double volume, double pan)
    {
        var playback = Find(channel);
        playback.Volume = volume;
        if (playback.Started && playback.Audible) _volumes[channel] = volume;
    }

    public double Length(object sound) => AsHostSound(sound).LengthMilliseconds;

    public object? Load(string url) => SoundFiles.LoadBgm(_repositoryRoot, url);

    // RunFrame の後に 1 回呼ぶ。止める再生（Stop を受けた物と、時計が終わりの時刻に達した物）・音量を変える再生・始める再生の順。
    // 無音の再生（BGM0）はどれにも入らない。
    public AudioUpdate Update()
    {
        int now = _clock();
        var stops = new List<int>(_stopped);
        _stopped.Clear();
        var starts = new List<AudioStart>();
        for (int i = 0; i < _playing.Count;)
        {
            var playback = _playing[i];
            if (now >= playback.End)
            {
                _playing.RemoveAt(i);
                _volumes.Remove(playback.Channel);
                if (playback.Started && playback.Audible) stops.Add(playback.Channel);
                continue;
            }
            if (!playback.Started)
            {
                playback.Started = true;
                if (playback.Audible) starts.Add(new AudioStart(playback.Channel, playback.Sound, playback.StartTime, playback.Plays, playback.Volume));
            }
            i++;
        }
        var volumes = _volumes.Select(pair => new AudioVolume(pair.Key, pair.Value)).ToArray();
        _volumes.Clear();
        return new AudioUpdate(stops, volumes, starts);
    }

    // 終わるとき・止まったとき: 再生を全部忘れる（Godot の再生は GodotAudio が全部止める）。
    public void StopAll()
    {
        _playing.Clear();
        _stopped.Clear();
        _volumes.Clear();
    }

    private Playback Find(int channel) =>
        _playing.Find(playback => playback.Channel == channel)
        ?? throw new InvalidOperationException($"再生の番号 {channel} は鳴っていません（Runtime と口の終わりの時刻が食い違った）。");

    private static HostSound AsHostSound(object sound) => sound as HostSound ?? throw new ArgumentException($"音の値が HostSound でありません: {sound}");

    private sealed class Playback(int channel, HostSound sound, double startTime, int plays, double end, double volume)
    {
        public int Channel { get; } = channel;
        public HostSound Sound { get; } = sound;
        public double StartTime { get; } = startTime;
        public int Plays { get; } = plays;
        public double End { get; } = end;
        public double Volume { get; set; } = volume;
        public bool Started { get; set; }
        public bool Audible => Sound.File is not null;
    }
}

// 始める再生（StartTime はミリ秒。Plays は再生の回数で、2 以上なら開始の位置から繰り返す）。
public sealed record AudioStart(int Channel, HostSound Sound, double StartTime, int Plays, double Volume);

public sealed record AudioVolume(int Channel, double Volume);

public sealed record AudioUpdate(IReadOnlyList<int> Stops, IReadOnlyList<AudioVolume> Volumes, IReadOnlyList<AudioStart> Starts);
