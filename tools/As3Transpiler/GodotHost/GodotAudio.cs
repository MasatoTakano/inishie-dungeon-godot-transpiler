using Godot;

namespace As3Transpiler.GodotHost;

// 音の口の Godot の側（Godot での起動の設計 §4.5・§6）。段取り（いつ始める・止める・音量。終わりは Runtime と同じ時計と式）は AudioSchedule
// （Godot に依らない）が決め、ここは毎 Tick の AudioSchedule.Update の結果（HostTick が返す）を Godot の再生（1 つの再生に 1 つの
// AudioStreamPlayer）へ写すだけ。
// - 音のファイルは import を通さずに読む（SE は資産の配置の道具が assets/sounds へ写した audio/se の直した WAV・MP3、BGM はリポジトリの
//   bgm/ の MP3）。読んだ流れはファイルごとに覚える。
// - 繰り返し（回数が 2 以上。原作は BGM の play(50,99)）は、流れの写しを開始の位置から繰り返す形にして鳴らし、AudioSchedule が終わりの
//   フレームで止める。
// - 音量は直線の倍率（Flash の SoundTransform の volume。0 は無音）。左右（pan）は鳴らし分けない: Godot の AudioStreamPlayer に左右が無く、
//   AS3 の左右の式の口が Godot に無いため。AS3 の SoundTransform.pan の書込みは、左右の係数を leftToLeft = √(1 − pan)・
//   rightToRight = √(1 + pan)・交差は 0 にし（Ruffle f442d833 core/src/avm2/globals/flash/media/sound_transform.rs:168-186 の set_pan。
//   片側は 1 を超えうる）、鳴らすときに整数の百分率になる（core/src/display_object.rs:3214-3226 の from_avm2_object）。原作で左右を書くのは
//   sndPlay2 の (x − 480) / 480（Sounds.as:325-341）。
public sealed class GodotAudio
{
    private readonly Node _owner;
    private readonly Dictionary<string, AudioStream> _streams = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, AudioStreamPlayer> _players = new();
    private readonly AudioSchedule _schedule;

    public GodotAudio(Node owner, AudioSchedule schedule)
    {
        _owner = owner;
        _schedule = schedule;
    }

    // 毎 Tick に 1 回、HostTick が返した音の更新を写す（止める → 音量 → 始める）。
    public void Apply(AudioUpdate update)
    {
        foreach (int channel in update.Stops) Release(channel);
        foreach (var volume in update.Volumes) _players[volume.Channel].VolumeLinear = (float)volume.Volume;
        foreach (var start in update.Starts) Start(start);
    }

    // 終わるとき・止まったとき: Godot の再生を全部止める（更新の途中で止まったときも、作った再生を残さない）。
    public void StopAll()
    {
        _schedule.StopAll();
        foreach (var player in _players.Values)
        {
            player.Stop();
            player.QueueFree();
        }
        _players.Clear();
    }

    private void Start(AudioStart start)
    {
        double from = start.StartTime / 1000;
        var stream = Stream(start.Sound.File!);
        if (start.Plays > 1) stream = Looping(stream, from);
        var player = new AudioStreamPlayer { Stream = stream, VolumeLinear = (float)start.Volume };
        _owner.AddChild(player);
        player.Play((float)from);
        _players[start.Channel] = player;
    }

    private void Release(int channel)
    {
        if (!_players.Remove(channel, out var player)) throw new InvalidOperationException($"再生の番号 {channel} の Godot の再生がありません。");
        player.Stop();
        player.QueueFree();
    }

    private AudioStream Stream(string file)
    {
        if (_streams.TryGetValue(file, out var cached)) return cached;
        AudioStream stream = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".wav" => AudioStreamWav.LoadFromFile(file),
            ".mp3" => AudioStreamMP3.LoadFromFile(file),
            _ => throw new NotSupportedException($"鳴らせない音のファイルです: {file}"),
        };
        return _streams[file] = stream ?? throw new InvalidOperationException($"音のファイルを読めません: {file}");
    }

    // 開始の位置（秒）から終わりまでを繰り返す流れの写し（元の流れは 1 回の再生で使い回すので変えない）。
    private static AudioStream Looping(AudioStream stream, double from)
    {
        switch (stream.Duplicate())
        {
            case AudioStreamMP3 mp3:
                mp3.Loop = true;
                mp3.LoopOffset = from;
                return mp3;
            case AudioStreamWav wav:
                int bytes = wav.Format switch
                {
                    AudioStreamWav.FormatEnum.Format8Bits => 1,
                    AudioStreamWav.FormatEnum.Format16Bits => 2,
                    _ => throw new NotSupportedException($"繰り返せない WAV の形です: {wav.Format}"),
                };
                wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                wav.LoopBegin = (int)Math.Round(from * wav.MixRate);
                wav.LoopEnd = wav.Data.Length / (bytes * (wav.Stereo ? 2 : 1));
                return wav;
            default:
                throw new NotSupportedException($"繰り返せない流れです: {stream.GetType().Name}");
        }
    }
}
