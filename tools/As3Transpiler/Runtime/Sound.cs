namespace As3Transpiler.Runtime;

// flash.media（音）。規則と根拠は Godot での起動の設計 §4.5（Ruffle f442d833 の読んだ行と ActionScript 3.0 Reference）。
// Runtime は Flash の意味（いつ鳴らす・止める・いつ終わって SOUND_COMPLETE を配る・AS3 へ何を返す）を持ち、音の口
// （FlashEnvironment.Audio。plan §3 の契約 2）は鳴らすことと音の長さだけを持つ。終わりと位置は、音の長さと時計の口（Timer。Host は
// フレームから `int(フレーム × 1000 / 30)`）から決める（実時間の再生に依らない: 配るフレームが入力の列だけで決まる）。原作に無い形は部分の印。

// flash.media.Sound。原作の資産のクラス 177（`Snd0`〜`Snd175`・`BGM0`）が継承する。BGM は意図差分（設計 §4.5 の R2）で
// `new Sound(new URLRequest("./bgm/…mp3"))` から作る。
// 構築の形（plan §3 の契約 6・7）: 割当て専用の `Sound(FlashEnvironment)`（派生のクラスの `super()` の前）と、AS3 の構築
// `new Sound(stream:URLRequest = null, context:SoundLoaderContext = null)`（環境を最初の引数に置いた公開のコンストラクター。BitmapData と同じ
// 形）。派生のクラスの AS3 の構築の本体 `__as3_construct_Sound()` が、資産の口からこのクラスの音を受け取る（Ruffle
// core/src/avm2/globals/flash/media/sound.rs:22-55 init）。
[As3Package("flash.media")]
public class Sound : EventDispatcher, IAsEnvironmentOwner
{
    private bool _loadCalled;
    private int _queuedPlays;

    protected Sound(FlashEnvironment environment) => __as3_environment = environment;

    // `new Sound(stream, context)`: 要求があれば load する（Ruffle core/src/avm2/globals/flash/media/Sound.as:8-14）。context は load へ渡す。
    public Sound(FlashEnvironment environment, URLRequest? stream = null, SoundLoaderContext? context = null) : this(environment)
    {
        if (stream is not null) load(stream, context);
    }

    public FlashEnvironment __as3_environment { get; }

    [As3PartialStub("資産の口（FlashEnvironment.Assets）が未設定のときの、派生のクラスの構築")]
    protected void __as3_construct_Sound()
    {
        if (GetType() != typeof(Sound)) __as3_asset = __as3_environment.RequireAssets(GetType().Name).Sound(GetType().Name);
    }

    // ホスト用: 鳴らす音（資産の口の音か、音の口の Load の戻り。無ければ null）。音の口へそのまま渡す。
    public object? __as3_asset { get; private set; }

    // 原作は `play()`・`play(50, 99)`・`play(0, 1)`・`play(位置, 1)`（Sounds.as:296・:365・:427・:476）。
    // 口へは、開始（0 以下と NaN は 0）・再生の回数（max(繰返し, 1)）・音量と左右（変換が無ければ 1 と 0）を渡す（Ruffle sound.rs:140-190）。
    // 戻りは新しい SoundChannel。開始が音の長さを超えるとき（Ruffle core/src/avm2/object/sound_object.rs:270-300）と、再生中が 32 のとき
    // （ActionScript 3.0 Reference の Sound.play）は null。
    // 読めなかった URL の音（load の注）は、読込みを待つ再生（Ruffle sound_object.rs:150-162 の queued_plays。読込みに失敗しても始まらない）を
    // 返す。口を呼ばず、再生中の一覧に入らない（SoundChannel.Queued）。1 つの Sound の待つ再生は 32 までで、33 個目からは null（:152-156）。
    [As3PartialStub("load を呼んでいない音（資産の口に無い派生のクラス・URL を渡していない Sound）の play（Ruffle は読込みまで待つ）")]
    [As3PartialStub("繰返しが 65535 を超える（Ruffle は u16 へ切り詰める）")]
    [As3PartialStub("音の口（FlashEnvironment.Audio）か時計の口（FlashEnvironment.Timer）が未設定")]
    public SoundChannel? play(double startTime = 0, int loops = 0, SoundTransform? sndTransform = null)
    {
        if (__as3_asset is null && _loadCalled)
        {
            if (_queuedPlays >= SoundChannel.MaxChannels) return null;
            _queuedPlays++;
            return SoundChannel.Queued(__as3_environment);
        }
        object asset = __as3_asset ?? throw new AsNotImplementedException("load を呼んでいない音の Sound.play");
        if (loops > ushort.MaxValue) throw new AsNotImplementedException("Sound.play の 65535 を超える繰返し");
        var audio = __as3_environment.Audio ?? throw new AsNotImplementedException("音の口（FlashEnvironment.Audio）が未設定");
        return SoundChannel.Start(__as3_environment, audio, asset, startTime, Math.Max(loops, 1), sndTransform);
    }

    // URL の音を、音の口の Load で同期に読む（R2: 原作は読込みの完了を待たずに play する）。事象は、要求の次の RunFrame の Idle の段で
    // open → complete（Ruffle core/src/loader.rs:1467-1537 load_sound_avm2 の順。時機は URLLoader と同じく Host が決めた）。
    // 口が null を返した（ファイルが無い。plan「配布物」§1.4）ときは読込みの失敗: 同じ時機に ioError だけを配り、open・complete は配らない
    // （loader.rs:1517-1534）。リスナーが無ければ配っても何も起きない（Ruffle core/src/avm2/events.rs:359-422 は、リスナーの無い誤りの事象を
    // 報告しない。ActionScript 3.0 Reference の UncaughtErrorEvent は、リスナーの無い ErrorEvent をデバッガー版の窓に出すとだけ書く）。
    // 読込みの状態は読込み中のまま（Ruffle sound.rs:260 で Loading にし、失敗の枝は変えない）なので、2 回目の load は下の印。
    // ActionScript 3.0 Reference の load の Throws の IOError（ネットワークの誤り）は投げる時機を書かず、Ruffle は投げない。
    // 読込みの状態の判定（2 回目・埋込みの音は Ruffle sound.rs:233-235 の Error #2037）が先で、読み込んでいない Sound への load(null) は
    // 何もしない（:237-241「FP ignores calls of load(null)」）。読み込み済み・埋込みの音への load(null) は 2 回目の load と同じ形。context は
    // 使わない（Ruffle sound.rs:247-251 も使わない。SoundLoaderContext は AS3 から作れないので、いつも null）。
    [As3PartialStub("2 回目の load・埋込みの音の load（load(null) を含む。Ruffle は Error #2037）")]
    [As3PartialStub("url が null・data を持つ要求")]
    [As3PartialStub("音の口（FlashEnvironment.Audio）が未設定")]
    [As3PartialStub("progress・id3 のリスナー（Runtime に型が無い）・ioError のリスナー（IOErrorEvent が text・errorID を持たない）")]
    public void load(URLRequest stream, SoundLoaderContext? context = null)
    {
        if (_loadCalled || __as3_asset is not null) throw new AsNotImplementedException("Sound の 2 回目の load・埋込みの音の load");
        if (stream is null) return;
        if (stream.url is null || stream.data is not null) throw new AsNotImplementedException("Sound.load の要求の形（url が null・data あり）");
        var audio = __as3_environment.Audio ?? throw new AsNotImplementedException("音の口（FlashEnvironment.Audio）が未設定");
        __as3_asset = audio.Load(stream.url);
        _loadCalled = true;
        if (__as3_asset is null)
        {
            __as3_environment.QueueCompletion(() =>
            {
                if (HasListener(IOErrorEvent.IO_ERROR)) throw new AsNotImplementedException("Sound の ioError のリスナー（IOErrorEvent が text・errorID を持たない）");
            });
            return;
        }
        __as3_environment.QueueCompletion(() =>
        {
            dispatchEvent(new Event(Event.OPEN));
            if (HasListener("progress") || HasListener("id3") || HasListener("ioError"))
                throw new AsNotImplementedException("Sound の progress・id3・ioError のリスナー（Runtime に型が無い）");
            dispatchEvent(new Event(Event.COMPLETE));
        });
    }
}

// flash.media.SoundChannel。AS3 から構築できない（Sound.play が返す）。1 つの再生（口の番号）を表す。
// 再生中の SoundChannel は環境の一覧（FlashEnvironment.Sounds。始めた順。Ruffle core/src/backend/audio.rs の AudioManager.sounds）にある:
// play で末尾へ足し、stop で外し（swap_remove）、__as3_UpdateSounds で終わった物を外して SOUND_COMPLETE を配る（retain）。
// 再生は、始めた時刻 t0（時計の口）から `回数 × (長さ − 開始)` ミリ秒で終わる（各回は開始の位置から鳴らす: Ruffle
// core/src/backend/audio/mixer.rs:797-837 EventSoundStream）。
[As3Package("flash.media")]
public class SoundChannel : EventDispatcher, IAsEnvironmentOwner
{
    // 同時に鳴らせる数（ActionScript 3.0 Reference の Sound.play。Ruffle audio.rs:367 MAX_SOUNDS も 32）。Ruffle は 1 つの Sound の読込みを
    // 待つ再生の数の上限にも使う（sound_object.rs:152-156）。
    internal const int MaxChannels = 32;

    // null は始まらない再生（Queued）。
    private readonly IFlashAudio? _audio;
    private readonly int _number;
    private readonly int _startedAt;
    private readonly double _offset;
    private readonly double _span;
    private readonly double _end;
    private int _volume;
    private double _pan;
    private double _position;
    private bool _playing = true;

    // 読めなかった URL の音の play が返す、読込みを待ったまま始まらない再生（Ruffle soundchannel_object.rs:16-34・:66-74 の NotLoaded のまま）。
    // 口を呼ばず、再生中の一覧に入らない（32 の数に入らず、SOUND_COMPLETE を配らない）。position は 0（:96-107: 鳴っていなければ覚えた値）。
    // soundTransform は書いた値を持ち（止めた後も: :147-178）、stop は何もしない（:180-193 の should_stop は始まらない再生に効かない）。
    private SoundChannel(FlashEnvironment environment)
    {
        __as3_environment = environment;
        _volume = 100;
        _playing = false;
    }

    internal static SoundChannel Queued(FlashEnvironment environment) => new(environment);

    private bool IsQueued => _audio is null;

    private SoundChannel(FlashEnvironment environment, IFlashAudio audio, int number, int startedAt, double offset, double span, int plays, int volume, double pan)
    {
        __as3_environment = environment;
        _audio = audio;
        _number = number;
        _startedAt = startedAt;
        _offset = offset;
        _span = span;
        _end = startedAt + plays * span;
        _volume = volume;
        _pan = pan;
    }

    public FlashEnvironment __as3_environment { get; }

    // 時計の口（Host は getTimer と同じ `int(フレーム × 1000 / 30)`）。
    private static int Now(FlashEnvironment environment) =>
        (environment.Timer ?? throw new AsNotImplementedException("時計の口（FlashEnvironment.Timer）が未設定"))();

    internal static SoundChannel? Start(FlashEnvironment environment, IFlashAudio audio, object asset, double startTime, int plays, SoundTransform? transform)
    {
        double length = audio.Length(asset);
        if (startTime > length) return null;
        var playing = environment.Sounds;
        if (playing.Count >= MaxChannels) return null;
        int now = Now(environment);
        double offset = startTime > 0 ? startTime : 0;
        int volume = transform is null ? 100 : Percent(transform.volume);
        double pan = transform?.__as3_pan ?? 0;
        int number = audio.Play(asset, offset, plays, volume / 100d, pan);
        var channel = new SoundChannel(environment, audio, number, now, offset, length - offset, plays, volume, pan);
        playing.Add(channel);
        return channel;
    }

    // 音量の百分率（Ruffle core/src/display_object.rs:3214-3226 from_avm2_object の `(volume * 100.0) as i32`: 0 の方へ切り捨て、NaN は 0、
    // 範囲外は int の端）。
    private static int Percent(double value)
    {
        double scaled = value * 100;
        if (double.IsNaN(scaled)) return 0;
        if (scaled >= int.MaxValue) return int.MaxValue;
        if (scaled <= int.MinValue) return int.MinValue;
        return (int)scaled;
    }

    // 鳴っている間は、音の中の位置（開始 + 経過 mod (長さ − 開始)。Ruffle mixer.rs:650-661・:871-874）を読んで覚え、終わった後（配る前を
    // 含む）と止めた後は最後に読んだ値（Ruffle core/src/avm2/object/soundchannel_object.rs:95-107。読んでいなければ 0）。ActionScript 3.0
    // Reference の position の文（繰り返す音は各回の初めに 0 へ戻る・止めた後は最後に鳴らした位置）とは食い違い、Ruffle に従った（設計 §4.5）。
    public double position
    {
        get
        {
            if (_playing && Now(__as3_environment) is var now && now < _end) _position = _offset + (now - _startedAt) % _span;
            return _position;
        }
    }

    // 読むたびに新しい SoundTransform（音量は百分率 ÷ 100。Ruffle display_object.rs:3228-3250 into_avm2_object）。終わった・止めた後は
    // 既定（Ruffle core/src/avm2/globals/flash/media/sound_channel.rs:64-79 の unwrap_or_default・audio.rs:701-716）。
    // 書くと口へ渡す（Ruffle はそのフレームの update_sounds の終わりに渡す: audio.rs:718-733・:784-795。AS3 からは見えない）。終わった・
    // 止めた後は何もしない。pan は書いた値を持つ（AS3 は pan を読めない。設計 §4.5）。null は TypeError #2007（Ruffle sound_channel.rs:90
    // `args.get_object(activation, 0, "soundChannel")` の引数の名前のまま。文言は Flash Player の文面と照合していない: 番号と種類だけ）。
    public SoundTransform soundTransform
    {
        get => _playing || IsQueued ? new SoundTransform(_volume / 100d, _pan) : new SoundTransform();
        set
        {
            if (value is null) throw new AsTypeError("Error #2007: Parameter soundChannel must be non-null.", 2007);
            if (!_playing && !IsQueued) return;
            _volume = Percent(value.volume);
            _pan = value.__as3_pan;
            if (_playing) _audio!.SetTransform(_number, _volume / 100d, _pan);
        }
    }

    // 再生中なら口を止めて一覧から外す（Ruffle soundchannel_object.rs:180-193 → audio.rs:507-517 の swap_remove: 末尾の物を外した位置へ
    // 移す）。止めた再生には SOUND_COMPLETE を配らない。
    public void stop()
    {
        if (!_playing) return;
        _playing = false;
        _audio!.Stop(_number);
        var playing = __as3_environment.Sounds;
        int index = playing.IndexOf(this);
        playing[index] = playing[^1];
        playing.RemoveAt(playing.Count - 1);
    }

    // Host が各フレームの Exit の段の後に呼ぶ（Godot での起動の plan §3 の契約 3。Ruffle core/src/player.rs:2052-2087 → audio.rs:390-452
    // update_sounds）。再生中の一覧を始めた順に回し、終わった再生（時計の口の今 ≥ 終わりの時刻）を外して集め、集めた順に soundComplete
    // （bubbles なし）を配る。終わった順には並べ直さない。
    public static void __as3_UpdateSounds(FlashEnvironment environment)
    {
        var playing = environment.Sounds;
        if (playing.Count == 0) return;
        int now = Now(environment);
        var ended = new List<SoundChannel>();
        for (int i = 0; i < playing.Count;)
        {
            var channel = playing[i];
            if (now < channel._end)
            {
                i++;
                continue;
            }
            playing.RemoveAt(i);
            channel._playing = false;
            ended.Add(channel);
        }
        foreach (var channel in ended) channel.dispatchEvent(new Event(Event.SOUND_COMPLETE));
    }
}

// flash.media.SoundLoaderContext。Sound の構築と load の引数の型だけ（原作は使わない。Ruffle も使わない: sound.rs:247-251）。
// 構築の形（bufferTime・checkPolicyFile）を持たないので、AS3 から作れない（`new SoundLoaderContext()` は生成器の診断）。
[As3Package("flash.media")]
public sealed class SoundLoaderContext
{
    private SoundLoaderContext() { }
}

// flash.media.SoundTransform。volume は値を持つだけ（Number）。pan は、Flash Player が左右の4つの係数へ分けて持ち、読取りは
// その係数から計算する（Ruffle f442d833 core/src/avm2/globals/flash/media/sound_transform.rs:146-186）ので、書いた値を持つだけに
// して、読取りは未実装にしてある。原作は pan を書くだけ（Sounds.as）。SoundChannel は __as3_pan を音の口へ渡す。
[As3Package("flash.media")]
public sealed class SoundTransform
{
    public SoundTransform(double vol = 1, double panning = 0)
    {
        volume = vol;
        __as3_pan = panning;
    }

    public double volume { get; set; }

    public double pan
    {
        [As3Stub("SoundTransform.pan の読取り: 左右の係数からの計算が未実装（原作は読まない）")]
        get => throw new AsNotImplementedException("SoundTransform.pan の読取り");
        set => __as3_pan = value;
    }

    public double __as3_pan { get; private set; }
}
