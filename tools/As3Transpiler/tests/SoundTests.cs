using System.Globalization;
using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 音（Godot での起動の設計 §4.5）。期待値は、Ruffle f442d833 の読んだ行と ActionScript 3.0 Reference（設計の表の「根拠・決め方」）、
// 原作 Sounds.as の呼び方（`play()`・`play(50,99)`・`play(0,1)`・`:540` の `volume *= 0.92`・`volumeSet`・`bgmCompFunc`）から作った。
// 再生の終わりと位置は Runtime が、音の長さ（口の Length）と時計の口（Timer。Host は int(フレーム × 1000 / 30)）から決める。
// SWF の音の表の期待値は、inishie.swf のタグを読んだ出力（%TEMP%\opencode\as3t-godot\task5\swf-sounds.txt。
// 道具は同じ場所の tools\swf_sounds.py）、bgm の MP3 の Info のフレームの数は tools\mp3_heads.py の出力から写した（2026-12-01）。
public sealed class SoundTests
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tools/As3Transpiler/frontend/frontend.py"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("作業ルートが見つかりません。");
    });

    // ---- 口の代わり: 呼ばれた順に記録する。音の長さは既定 1000 ms。
    private sealed class FakeAudio : IFlashAudio
    {
        public readonly List<string> Calls = new();
        public readonly Dictionary<string, object> Urls = new();
        private int _next;

        public int Play(object sound, double startTime, int loops, double volume, double pan)
        {
            Calls.Add(Format($"play {sound} {startTime} {loops} {volume} {pan}"));
            return ++_next;
        }

        public void Stop(int channel) => Calls.Add($"stop {channel}");
        public void SetTransform(int channel, double volume, double pan) => Calls.Add(Format($"transform {channel} {volume} {pan}"));
        public double Length(object sound) => 1000;

        public object? Load(string url)
        {
            Calls.Add($"load {url}");
            return Urls.GetValueOrDefault(url);
        }

        public int LastChannel => _next;
    }

    // 時計の口（テストが進める）。
    private sealed class Clock
    {
        public int Now;
    }

    private static string Format(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    // 資産の音のクラス（生成物の Snd* と同じ形: 割当て専用の T(FlashEnvironment) と `super()` の位置の __as3_construct_Sound）。
    private sealed class Snd1 : Sound
    {
        private Snd1(FlashEnvironment environment) : base(environment) { }
        public static Snd1 __as3_new_Snd1(FlashEnvironment environment)
        {
            var instance = new Snd1(environment);
            instance.__as3_construct_Sound();
            return instance;
        }
    }

    private sealed class Missing : Sound
    {
        private Missing(FlashEnvironment environment) : base(environment) { }
        public static Missing __as3_new_Missing(FlashEnvironment environment)
        {
            var instance = new Missing(environment);
            instance.__as3_construct_Sound();
            return instance;
        }
    }

    private sealed class Assets : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => null;
        public object? Sound(string className) => className == "Missing" ? null : "音:" + className;
        public TimelineSymbol? MovieClip(string className) => null;
    }

    private static (FlashEnvironment Environment, FakeAudio Audio, Clock Clock) Make()
    {
        var audio = new FakeAudio();
        var clock = new Clock();
        return (new FlashEnvironment { Assets = new Assets(), Audio = audio, Timer = () => clock.Now }, audio, clock);
    }

    private static SoundChannel Play(Sound sound, params object?[] arguments) => Assert.IsType<SoundChannel>(AsOps.Call(sound, "play", arguments));

    private static AsFunction Listener(Action<Event> body) => new((_, arguments) =>
    {
        body((Event)arguments[0]!);
        return AsUndefined.Value;
    });

    // ---- play（Sounds.as の呼び方は、生成物と同じく動的な呼出し: `this.snd[n].play()`・`this.bgm[n].play(50,99)`）
    [Fact]
    public void playは口へ開始と再生の回数と音量と左右を渡して新しいSoundChannelを返す()
    {
        var (environment, audio, _) = Make();
        var sound = Snd1.__as3_new_Snd1(environment);
        var first = Play(sound);                 // Sounds.as:296 sndPlay
        var second = Play(sound, 50, 99);        // :365 bgmPlay
        var third = Play(sound, 0, 1);           // :427 bgmPlay2 の前奏
        Assert.NotSame(first, second);
        Assert.NotSame(second, third);
        sound.play(-5, -3);                      // 0 以下の開始は 0、繰返しの 1 未満は 1 回（Ruffle sound.rs:153-163）
        sound.play(double.NaN, 0);
        sound.play(10, 2, new SoundTransform(0.5, -0.25));
        Assert.Equal(new[]
        {
            "play 音:Snd1 0 1 1 0", "play 音:Snd1 50 99 1 0", "play 音:Snd1 0 1 1 0", "play 音:Snd1 0 1 1 0", "play 音:Snd1 0 1 1 0",
            "play 音:Snd1 10 2 0.5 -0.25",
        }, audio.Calls);
    }

    [Fact]
    public void 開始が音の長さを超えるplayと再生中が32のときのplayはnullで口を呼ばない()
    {
        var (environment, audio, clock) = Make();
        var sound = Snd1.__as3_new_Snd1(environment);
        Assert.Null(sound.play(1000.5));         // 長さ 1000 ms（Ruffle sound_object.rs:276-285）
        Assert.Empty(audio.Calls);
        Assert.NotNull(sound.play(1000));        // 長さちょうどは鳴らす（長さ 0 の再生。このフレームの更新で終わる）
        SoundChannel.__as3_UpdateSounds(environment);

        audio.Calls.Clear();
        var channels = Enumerable.Range(0, 32).Select(_ => sound.play()!).ToList();
        Assert.All(channels, Assert.NotNull);
        Assert.Null(sound.play());               // ActionScript 3.0 Reference の Sound.play: 同時に 32 まで
        Assert.Equal(32, audio.Calls.Count);     // 33 個目は口を呼ばない
        channels[0].stop();
        Assert.NotNull(sound.play());
        Assert.Null(sound.play());
        clock.Now = 1000;
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.NotNull(sound.play());
    }

    [Fact]
    public void 読み込んでいない音と口の無い環境と大きすぎる繰返しのplayは部分の印()
    {
        var (environment, _, _) = Make();
        Assert.Throws<AsNotImplementedException>(() => new Sound(environment).play());
        Assert.Throws<AsNotImplementedException>(() => Missing.__as3_new_Missing(environment).play());
        Assert.Throws<AsNotImplementedException>(() => Snd1.__as3_new_Snd1(environment).play(0, 65536));
        var silent = new FlashEnvironment { Assets = new Assets(), Timer = () => 0 };
        Assert.Throws<AsNotImplementedException>(() => Snd1.__as3_new_Snd1(silent).play());
        var timeless = new FlashEnvironment { Assets = new Assets(), Audio = new FakeAudio() };
        Assert.Throws<AsNotImplementedException>(() => Snd1.__as3_new_Snd1(timeless).play());
    }

    // ---- soundTransform（Ruffle display_object.rs:3142-3262 の整数の百分率・sound_channel.rs:64-97）
    [Fact]
    public void soundTransformは読むたびに新しい物で音量は整数の百分率で持ち書くと口へ渡す()
    {
        var (environment, audio, _) = Make();
        var channel = Play(Snd1.__as3_new_Snd1(environment));
        int number = audio.LastChannel;
        var transform = channel.soundTransform;
        Assert.NotSame(transform, channel.soundTransform);
        Assert.Equal((1d, 0d), (transform.volume, transform.__as3_pan));

        // Sounds.as:587-590 volumeSet(29) の se_lv = 0.29 → sndPlay2 :338-341（0.29 × 100 は 28.999… なので 28）
        transform.volume = 29 * 0.01;
        transform.pan = -0.5;
        channel.soundTransform = transform;
        Assert.Equal(Format($"transform {number} 0.28 -0.5"), audio.Calls[^1]);
        Assert.Equal((0.28, -0.5), (channel.soundTransform.volume, channel.soundTransform.__as3_pan));

        // Sounds.as:539-541（bgmEnd の後の毎フレームの音量の 0.92 倍）
        var other = Play(Snd1.__as3_new_Snd1(environment));
        var volumes = new List<double>();
        for (int i = 0; i < 4; i++)
        {
            var fade = other.soundTransform;
            fade.volume *= 0.92;
            other.soundTransform = fade;
            volumes.Add(other.soundTransform.volume);
        }
        Assert.Equal(new[] { 0.92, 0.84, 0.77, 0.7 }, volumes);

        transform.volume = double.NaN;
        channel.soundTransform = transform;
        Assert.Equal(0d, channel.soundTransform.volume);
        transform.volume = 1e12;
        channel.soundTransform = transform;
        Assert.Equal(int.MaxValue / 100d, channel.soundTransform.volume);
        transform.volume = -0.5;
        channel.soundTransform = transform;
        Assert.Equal(-0.5, channel.soundTransform.volume);
        var error = Assert.Throws<AsTypeError>(() => channel.soundTransform = null!);
        Assert.Equal(2007, error.errorID);
    }

    // ---- stop（Ruffle soundchannel_object.rs:180-193・audio.rs:507-517・:701-733）
    [Fact]
    public void stopは口を止めて一覧から外しSOUND_COMPLETEを配らず変換は既定になる()
    {
        var (environment, audio, clock) = Make();
        var sound = Snd1.__as3_new_Snd1(environment);
        var first = Play(sound);
        int firstNumber = audio.LastChannel;
        var second = Play(sound);
        int secondNumber = audio.LastChannel;
        var log = new List<string>();
        first.addEventListener(Event.SOUND_COMPLETE, Listener(_ => log.Add("first")));
        second.addEventListener(Event.SOUND_COMPLETE, Listener(_ => log.Add("second")));
        var half = first.soundTransform;
        half.volume = 0.5;
        first.soundTransform = half;

        first.stop();
        first.stop();
        Assert.Equal(1, audio.Calls.Count(call => call == $"stop {firstNumber}"));
        Assert.Equal(1d, first.soundTransform.volume);
        int calls = audio.Calls.Count;
        first.soundTransform = half;
        Assert.Equal(calls, audio.Calls.Count);

        clock.Now = 1000;
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal(new[] { "second" }, log);
        second.stop();                           // 終わった後の stop は口を呼ばない
        Assert.DoesNotContain($"stop {secondNumber}", audio.Calls);
    }

    // ---- 終わった（SOUND_COMPLETE の後の）再生の soundTransform（Ruffle sound_channel.rs:64-79 の unwrap_or_default・audio.rs:701-733:
    // 一覧から外れた再生の変換は None、書込みは何もしない）
    [Fact]
    public void 終わった再生のsoundTransformは読むと既定()
    {
        var (environment, _, clock) = Make();
        var channel = Play(Snd1.__as3_new_Snd1(environment));
        channel.soundTransform = new SoundTransform(0.5, -0.5);
        clock.Now = 1000;
        SoundChannel.__as3_UpdateSounds(environment);
        var after = channel.soundTransform;
        Assert.Equal((1d, 0d), (after.volume, after.__as3_pan));
    }

    [Fact]
    public void 終わった再生のsoundTransformへの書込みは何もしない()
    {
        var (environment, audio, clock) = Make();
        var channel = Play(Snd1.__as3_new_Snd1(environment));
        clock.Now = 1000;
        SoundChannel.__as3_UpdateSounds(environment);
        int calls = audio.Calls.Count;
        channel.soundTransform = new SoundTransform(0.5, -0.5);
        Assert.Equal(calls, audio.Calls.Count);
        Assert.Equal((1d, 0d), (channel.soundTransform.volume, channel.soundTransform.__as3_pan));
    }

    // ---- SOUND_COMPLETE（Ruffle audio.rs:390-452: 始めた順の一覧を retain で回し、外した順に配る。stop は swap_remove）
    [Fact]
    public void SOUND_COMPLETEは終わりの時刻の後のUpdateSoundsで始めた順の一覧の順に1回だけ配る()
    {
        var (environment, _, clock) = Make();
        var sound = Snd1.__as3_new_Snd1(environment);
        var log = new List<string>();
        SoundChannel Start(string name, double startTime)
        {
            var channel = Play(sound, startTime);
            channel.addEventListener(Event.SOUND_COMPLETE, Listener(e =>
                log.Add($"{name} {e.type} {ReferenceEquals(e.target, channel)} {e.bubbles}")));
            return channel;
        }
        Start("a", 100);                         // 長さ 1000 ms・開始 100 → 900 ms で終わる
        Start("b", 500);                         // 500 ms
        Start("c", 900);                         // 100 ms
        clock.Now = 99;
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Empty(log);
        clock.Now = 100;
        Assert.Empty(log);                       // 配るのは UpdateSounds の中だけ
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal(new[] { "c soundComplete True False" }, log);
        clock.Now = 1000;                        // b（500 ms）が a（900 ms）より先に終わっていても、始めた順に配る
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal(new[] { "c soundComplete True False", "a soundComplete True False", "b soundComplete True False" }, log);
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal(3, log.Count);

        log.Clear();
        var first = Start("d", 0);
        Start("e", 0);
        Start("f", 0);
        Start("g", 0);
        first.stop();                            // 一覧は d・e・f・g → g・e・f
        clock.Now = 2000;
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal(new[] { "g", "e", "f" }, log.Select(line => line[..1]));

        SoundChannel.__as3_UpdateSounds(new FlashEnvironment());   // 再生の無い環境（口も時計も無い）
    }

    // 原作 Sounds.as:382-404 bgmCompFunc の形: 終わった再生の stop（何もしない）とリスナーを外し、同じ音を play(50,99) で鳴らし直す。
    // :427 の前奏（play(0,1)）は、長さ 1000 ms の音なら 1000 ms の後の最初の更新で終わる。
    [Fact]
    public void SOUND_COMPLETEのリスナーの中で止めて鳴らし直した再生は次の終わりまで一覧に残る()
    {
        var (environment, audio, clock) = Make();
        var bgm = Snd1.__as3_new_Snd1(environment);
        SoundChannel channel = null!;
        AsFunction complete = null!;
        complete = Listener(_ =>
        {
            channel.stop();
            channel.removeEventListener(Event.SOUND_COMPLETE, complete);
            channel = bgm.play(50, 99)!;
            channel.addEventListener(Event.SOUND_COMPLETE, complete);
        });
        channel = bgm.play(0, 1)!;
        channel.addEventListener(Event.SOUND_COMPLETE, complete);
        clock.Now = 999;
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal(new[] { "play 音:Snd1 0 1 1 0" }, audio.Calls);
        clock.Now = 1000;
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal(new[] { "play 音:Snd1 0 1 1 0", "play 音:Snd1 50 99 1 0" }, audio.Calls);
        clock.Now = 1000 + 99 * 950 - 1;         // 99 回 × (1000 − 50) ms
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal(2, audio.Calls.Count);
        clock.Now = 1000 + 99 * 950;
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal("play 音:Snd1 50 99 1 0", audio.Calls[^1]);
        Assert.Equal(3, audio.Calls.Count);
    }

    [Fact]
    public void SOUND_COMPLETEのリスナーの中のAS3のErrorは環境の口へ渡し次の再生へ進む()
    {
        var (environment, _, clock) = Make();
        var errors = new List<FlashUncaughtError>();
        environment.UncaughtError = errors.Add;
        var sound = Snd1.__as3_new_Snd1(environment);
        var log = new List<string>();
        Play(sound).addEventListener(Event.SOUND_COMPLETE, Listener(_ => throw new AsTypeError("Error #1009: null", 1009)));
        Play(sound).addEventListener(Event.SOUND_COMPLETE, Listener(_ => log.Add("次")));
        clock.Now = 1000;
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal(1009, Assert.Single(errors).Error.errorID);
        Assert.Equal(new[] { "次" }, log);
    }

    // ---- position（Ruffle soundchannel_object.rs:95-107: 読んだときに覚え、鳴っていなければ覚えた値。mixer.rs:797-837: 各回は開始から）
    [Fact]
    public void positionは鳴っている間は音の中の位置を覚え終わった後と止めた後は最後に読んだ値()
    {
        var (environment, _, clock) = Make();
        var sound = Snd1.__as3_new_Snd1(environment);
        var looping = Play(sound, 50, 2);        // 950 ms × 2 → 1900 ms で終わる
        var unread = Play(sound);
        var stopped = Play(sound);
        clock.Now = 100;
        Assert.Equal((150d, 100d), (looping.position, stopped.position));
        clock.Now = 999;
        Assert.Equal(99d, looping.position);     // 2 回目は開始の位置から（50 + 999 mod 950）
        stopped.stop();
        Assert.Equal(100d, stopped.position);
        clock.Now = 1900;                        // 終わった（まだ配っていない）
        Assert.Equal(99d, looping.position);
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Equal((99d, 0d, 100d), (looping.position, unread.position, stopped.position));
    }

    // ---- new Sound(URLRequest)・load（R2。Ruffle Sound.as:8-14・sound.rs:224-263・loader.rs:1467-1537）
    [Fact]
    public void URLRequestからの構築は口のLoadで同期に読み次のIdleでopenとcompleteを配る()
    {
        var (environment, audio, _) = Make();
        audio.Urls["./bgm/audiostock_57979.mp3"] = "曲1";
        var bgm = new Sound(environment, new URLRequest("./bgm/audiostock_57979.mp3"));
        var log = new List<string>();
        bgm.addEventListener(Event.OPEN, Listener(e => log.Add(e.type)));
        bgm.addEventListener(Event.COMPLETE, Listener(e => log.Add(e.type)));
        Assert.NotNull(bgm.play(50, 99));        // 原作は読込みを待たずに play する（Sounds.as:363-365）
        Assert.Equal(new[] { "load ./bgm/audiostock_57979.mp3", "play 曲1 50 99 1 0" }, audio.Calls);
        Assert.Empty(log);
        environment.__as3_DeliverCompletions();
        Assert.Equal(new[] { "open", "complete" }, log);

        _ = new Sound(environment, null);        // 要求が null なら読まない
        var later = new Sound(environment);
        later.load(null!);                       // load(null) は何もしない
        Assert.Equal(2, audio.Calls.Count);
        audio.Urls["./bgm/b.mp3"] = "曲B";
        later.load(new URLRequest("./bgm/b.mp3"));
        Assert.NotNull(later.play());
    }

    // ---- 読めない URL（ファイルが無い。BGM を置いていない利用者: plan「配布物」§1.4）。Ruffle loader.rs:1517-1534 は ioError だけを配り
    // （open・complete は配らない）、リスナーの無い配送は何もしない（events.rs:359-380。ActionScript 3.0 Reference の UncaughtErrorEvent は
    // デバッガー版の窓だけを書く）。読込みの状態は読込み中のまま（sound.rs:260・loader.rs:1483-1486）で、play は読込みを待つ再生
    // （sound_object.rs:150-162）を返し、それは始まらない: 口を呼ばず、再生中の 32 の数に入らず、SOUND_COMPLETE を配らず、position は 0
    // （soundchannel_object.rs:96-107）、soundTransform は書いた値を持ち（止めた後も: :147-178）、stop は何もしない（:180-193 の should_stop は
    // 始まらない再生に効かない）。1 つの Sound の待つ再生は 32 まで（sound_object.rs:152-156。33 個目は null）。
    [Fact]
    public void 読めないURLのSoundはioErrorだけを配りplayは始まらないSoundChannelを返す()
    {
        var (environment, audio, clock) = Make();
        var bgm = new Sound(environment, new URLRequest("./bgm/無い.mp3"));   // Sounds.as:618-619（意図差分）。例外は無い（:628 の catch へ行かない）
        var log = new List<string>();
        bgm.addEventListener(Event.OPEN, Listener(e => log.Add(e.type)));
        bgm.addEventListener(Event.COMPLETE, Listener(e => log.Add(e.type)));
        var channel = Play(bgm, 50, 99);                                    // :365 bgmPlay
        channel.addEventListener(Event.SOUND_COMPLETE, Listener(e => log.Add(e.type)));   // :378
        Assert.Equal(1, environment.__as3_DeliverCompletions());
        Assert.Empty(log);

        // 変換（:368-377 の書込み・:539-541 のフェード）は書いた値を整数の百分率で持ち、口へは渡さない。
        var transform = channel.soundTransform;
        Assert.Equal((1d, 0d), (transform.volume, transform.__as3_pan));
        transform.volume = 29 * 0.01;
        transform.pan = 0;
        channel.soundTransform = transform;
        var fade = channel.soundTransform;
        fade.volume *= 0.92;
        channel.soundTransform = fade;
        Assert.Equal(0.25, channel.soundTransform.volume);

        clock.Now = 100_000;
        SoundChannel.__as3_UpdateSounds(environment);
        Assert.Empty(log);
        Assert.Equal(0d, channel.position);                                 // :462 bgmPause
        channel.stop();                                                     // :463
        channel.stop();
        Assert.Equal(0.25, channel.soundTransform.volume);
        Assert.Equal(new[] { "load ./bgm/無い.mp3" }, audio.Calls);

        // 再生中の 32 の数に入らない（32 の音が鳴っていても待つ再生を返す）。1 つの Sound の待つ再生は 32 まで。
        var se = Snd1.__as3_new_Snd1(environment);
        Assert.All(Enumerable.Range(0, 32).Select(_ => se.play()), Assert.NotNull);
        Assert.Null(se.play());
        Assert.All(Enumerable.Range(0, 31).Select(_ => bgm.play(0, 1)), Assert.NotNull);   // :427・:476
        Assert.Null(bgm.play(50, 99));

        // 2 回目の load は部分の印（Ruffle は読込み中のままなので #2037: sound.rs:233-235）。
        Assert.Throws<AsNotImplementedException>(() => bgm.load(new URLRequest("./bgm/無い.mp3")));
    }

    [Fact]
    public void 読めないURLのSoundのioErrorのリスナーは部分の印()
    {
        var (environment, _, _) = Make();
        var bgm = new Sound(environment, new URLRequest("./bgm/無い.mp3"));
        bgm.addEventListener(IOErrorEvent.IO_ERROR, Listener(_ => { }));
        Assert.Throws<AsNotImplementedException>(() => environment.__as3_DeliverCompletions());
    }

    [Fact]
    public void loadの原作に無い形は部分の印()
    {
        var (environment, audio, _) = Make();
        audio.Urls["./bgm/a.mp3"] = "曲A";
        var loaded = new Sound(environment, new URLRequest("./bgm/a.mp3"));
        Assert.Throws<AsNotImplementedException>(() => loaded.load(new URLRequest("./bgm/a.mp3")));            // 2 回目（Ruffle は #2037）
        Assert.Throws<AsNotImplementedException>(() => Snd1.__as3_new_Snd1(environment).load(new URLRequest("./bgm/a.mp3")));
        // load(null) も、読込みの状態の判定（Ruffle sound.rs:233-235 の #2037）が null の判定（:237-241）より先なので、同じ形。
        Assert.Throws<AsNotImplementedException>(() => loaded.load(null!));
        Assert.Throws<AsNotImplementedException>(() => Snd1.__as3_new_Snd1(environment).load(null!));
        Assert.Throws<AsNotImplementedException>(() => new Sound(environment, new URLRequest()));
        Assert.Throws<AsNotImplementedException>(() => new Sound(environment, new URLRequest("./bgm/a.mp3") { data = new URLVariables() }));
        Assert.Throws<AsNotImplementedException>(() => new Sound(new FlashEnvironment(), new URLRequest("./bgm/a.mp3")));
        environment.__as3_DeliverCompletions();
        var progress = new Sound(environment, new URLRequest("./bgm/a.mp3"));
        progress.addEventListener("progress", Listener(_ => { }));
        Assert.Throws<AsNotImplementedException>(() => environment.__as3_DeliverCompletions());
    }

    // ---- Host の音の口（ヘッドレス）
    [Fact]
    public void ヘッドレスの音の口は要求を記録し音の長さはHostSoundの長さ()
    {
        var audio = new RecordingAudio(Root.Value);
        var se = new HostSound("Snd1", 108.5, null);
        int first = audio.Play(se, 0, 1, 1, 0);
        int second = audio.Play(se, 50, 99, 0.5, -1);
        audio.SetTransform(second, 0.25, 0.5);
        audio.Stop(first);
        Assert.Equal(108.5, audio.Length(se));
        Assert.Throws<ArgumentException>(() => audio.Length("Snd1"));
        Assert.Equal(new[]
        {
            Format($"play {first} Snd1 0 1 1 0"), Format($"play {second} Snd1 50 99 0.5 -1"), Format($"transform {second} 0.25 0.5"), $"stop {first}",
        }, audio.Requests);
    }

    [Fact]
    public void ヘッドレスの音の口はbgmのURLをリポジトリのmp3へ解決しInfoのフレームの数から長さを決める()
    {
        var audio = new RecordingAudio(Root.Value);
        var sound = Assert.IsType<HostSound>(audio.Load("./bgm/audiostock_57979.mp3"));
        Assert.Equal("./bgm/audiostock_57979.mp3", sound.Name);
        Assert.Equal(Path.Combine(Root.Value, "bgm", "audiostock_57979.mp3"), sound.File);
        Assert.Equal(4287 * 1152 * 1000d / 44100, sound.LengthMilliseconds);
        // 形の合う URL のファイルが無ければ null（Runtime は読込みの失敗にする）。形の違う URL（原作は作らない）は未実装の印。
        Assert.Null(audio.Load("./bgm/無い.mp3"));
        Assert.Throws<AsNotImplementedException>(() => audio.Load("bgm/audiostock_57979.mp3"));
        Assert.Throws<AsNotImplementedException>(() => audio.Load("./bgm/../data/inishieFirst.xml"));
        Assert.Throws<AsNotImplementedException>(() => audio.Load("http://inishie-dungeon.com/bgm/audiostock_57979.mp3"));
        Assert.Equal(new[]
        {
            "load ./bgm/audiostock_57979.mp3", "load ./bgm/無い.mp3", "load bgm/audiostock_57979.mp3", "load ./bgm/../data/inishieFirst.xml",
            "load http://inishie-dungeon.com/bgm/audiostock_57979.mp3",
        }, audio.Requests);
    }

    // MP3 の長さ（symphonia 0.5.5 demuxer.rs:95-155: 最初のフレームの Xing/Info のフレームの数 × 1 フレームの標本の数）。
    [Fact]
    public void MP3の長さは最初のフレームのXingかInfoのフレームの数から決め無ければHostの誤り()
    {
        static byte[] Frame(byte[] header, int sideInfo, int size, string? tag, uint frames)
        {
            var bytes = new byte[size];
            header.CopyTo(bytes, 0);
            if (tag is not null)
            {
                System.Text.Encoding.ASCII.GetBytes(tag).CopyTo(bytes, 4 + sideInfo);
                bytes[4 + sideInfo + 7] = 1;                                     // flags: フレームの数あり
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4 + sideInfo + 8), frames);
            }
            return bytes;
        }
        byte[] id3 = [(byte)'I', (byte)'D', (byte)'3', 3, 0, 0, 0, 0, 0, 5, 1, 2, 3, 4, 5];   // ID3v2（大きさ 5）
        byte[] mpeg1 = [0xFF, 0xFB, 0x90, 0x40];                                           // MPEG-1 Layer III・128 kbps・44100 Hz・joint stereo
        byte[] mpeg2 = [0xFF, 0xF3, 0x80, 0xC0];                                           // MPEG-2 Layer III・64 kbps・22050 Hz・mono
        Assert.Equal(6341 * 1152 * 1000d / 44100, SoundFiles.Mp3LengthMilliseconds([.. id3, .. Frame(mpeg1, 32, 417, "Info", 6341)]));
        Assert.Equal(100 * 1152 * 1000d / 44100, SoundFiles.Mp3LengthMilliseconds(Frame(mpeg1, 32, 417, "Xing", 100)));
        Assert.Equal(40 * 576 * 1000d / 22050, SoundFiles.Mp3LengthMilliseconds(Frame(mpeg2, 9, 208, "Info", 40)));
        Assert.Throws<NotSupportedException>(() => SoundFiles.Mp3LengthMilliseconds([.. Frame(mpeg1, 32, 417, null, 0), .. Frame(mpeg1, 32, 417, null, 0)]));
    }

    // ---- SWF の音の表（Ruffle mixer.rs:513-531・:674-684: DefineSound の標本の数 × 1000 / 周波数）とファイルの口
    [Fact]
    public void 埋込みの音の長さはSWFのDefineSoundの標本の数と周波数から決める()
    {
        Assert.Equal(177, SwfSounds.ClassNames.Count);
        Assert.Equal(55 * 1000d / 5512, SwfSounds.LengthMilliseconds("Snd0"));
        Assert.Equal(441 * 1000d / 22050, SwfSounds.LengthMilliseconds("Snd34"));       // 8 ビットの音（FFDec の WAV は 16 ビットの宣言で長さが半分）
        Assert.Equal(19495 * 1000d / 44100, SwfSounds.LengthMilliseconds("Snd22"));     // MP3（遅延の標本は引かない）
        Assert.Equal(1000d, SwfSounds.LengthMilliseconds("BGM0"));                      // ADPCM・5512 Hz・5512 標本
        Assert.Null(SwfSounds.LengthMilliseconds("img_door"));

        var assets = new FileAssets(Path.Combine(Root.Value, "assets"), _ => null);
        var snd = Assert.IsType<HostSound>(assets.Sound("Snd34"));
        Assert.Equal("Snd34", snd.Name);
        Assert.Equal(Path.Combine(Root.Value, "assets", "sounds", "Snd34.wav"), snd.File);
        Assert.Equal(20d, snd.LengthMilliseconds);
        var bgm0 = Assert.IsType<HostSound>(assets.Sound("BGM0"));
        Assert.Equal((1000d, (string?)null), (bgm0.LengthMilliseconds, bgm0.File));   // 抽出の道具は BGM0（ADPCM）を書かない
        Assert.Null(assets.Sound("無い"));
    }

    // ---- Host の 1 フレームの中の時機（設計 §4.1「1 フレームの中の順」: Exit の段の後の音の更新。時計は int(フレーム × 1000 / 30)）
    private sealed class ShortSounds : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => null;
        public object? Sound(string className) => new HostSound(className, 99, null);
        public TimelineSymbol? MovieClip(string className) => null;
    }

    [Fact]
    public void HostのフレームではSOUND_COMPLETEを再生が終わった最初のフレームのExitの段の後に配る()
    {
        var audio = new RecordingAudio(Root.Value);
        var host = new FlashHost(new FlashHostOptions { Audio = audio, Assets = new ShortSounds() });
        var environment = host.Environment;
        var log = new List<string>();
        var sound = Snd1.__as3_new_Snd1(environment);
        environment.Stage.addEventListener(Event.ENTER_FRAME, Listener(_ =>
        {
            log.Add($"enterFrame {host.Frame}");
            if (host.Frame != 1) return;
            // F1（33 ms）に始めて 99 ms → 132 ms で終わる。F3（100 ms）ではまだ、F4（133 ms）の音の更新で配る。
            sound.play()!.addEventListener(Event.SOUND_COMPLETE, Listener(e => log.Add($"{e.type} {host.Frame}")));
        }));
        for (int i = 0; i < 5; i++) host.RunFrame();
        Assert.Equal(new[] { "enterFrame 1", "enterFrame 2", "enterFrame 3", "enterFrame 4", "soundComplete 4", "enterFrame 5" }, log);
        Assert.Equal(new[] { "play 1 Snd1 0 1 1 0" }, audio.Requests);
    }
}

// BGM の意図差分（設計 §4.5 の R2・§5。Task 2 の一覧 tools/As3Transpiler/source-fixes.txt の `intent Sounds.as:619`）を当てた形の AS3 を、
// fresh に解析 → 生成 → 実コンパイル → 実行する。bgmLoad は原作 Sounds.as:608-632 の文に、一覧の `+` の 2 行（:619・:624 の
// `this.bgm[bgm_no] = new Sound(url);`）を当てたもの。Main は相手の代わり（trial_flag・url・errorCall）。makeEmpty・makeWithContext は
// AS3 の構築の形の残りの引数の数（0 個・2 個。原作には無い）。
[Collection(FrontendCollection.Name)]
public sealed class SoundGenerationTests
{
    private static readonly IReadOnlyDictionary<string, string> Sources = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["MainProbe.as"] = """
            package
            {
               public class MainProbe
               {
                  public var url:String = "http://inishie-dungeon.com/";

                  public var trial_flag:Boolean = false;

                  public var errors:int = 0;

                  public function errorCall(param1:Error) : void
                  {
                     this.errors++;
                  }
               }
            }
            """,
        ["BgmProbe.as"] = """
            package
            {
               import flash.display.*;
               import flash.events.*;
               import flash.media.*;
               import flash.net.*;

               public class BgmProbe extends Sprite
               {
                  public var bgm:*;

                  private var bgm_name:Vector.<String>;

                  private var Main:*;

                  public function BgmProbe(param1:*)
                  {
                     this.bgm = new Array();
                     this.bgm_name = new Vector.<String>();
                     super();
                     this.Main = param1;
                     this.bgm_name[0] = "";
                     this.bgm_name[1] = "audiostock_57979";
                     this.bgm_name[2] = "audiostock_none";
                  }

                  public function bgmLoad(param1:int) : void
                  {
                     var url:URLRequest = null;
                     var bgm_no:int = param1;
                     try
                     {
                        if(this.bgm[bgm_no] == null)
                        {
                           if(this.Main.trial_flag == false)
                           {
                              url = new URLRequest("./bgm/" + this.bgm_name[bgm_no] + ".mp3");
                              this.bgm[bgm_no] = new Sound(url);
                           }
                           else
                           {
                              url = new URLRequest(this.Main.url + "bgm/" + this.bgm_name[bgm_no] + ".mp3");
                              this.bgm[bgm_no] = new Sound(url);
                           }
                        }
                     }
                     catch(err:Error)
                     {
                        Main.errorCall(err);
                     }
                  }

                  public function makeEmpty() : Sound
                  {
                     return new Sound();
                  }

                  public function makeWithContext(param1:URLRequest) : Sound
                  {
                     return new Sound(param1,null);
                  }
               }
            }
            """,
    };

    private static readonly Lazy<System.Reflection.Assembly> Compiled = new(() =>
    {
        var asts = GenerationTests.Survey(Sources);
        var results = new As3Transpiler.Translation.Translator(typeof(AsOps).Assembly).TranslateSet(Sources.Keys.Select(key => asts[key]).ToArray());
        var failed = results.Where(r => !r.Success).SelectMany(r => r.Diagnostics).ToArray();
        if (failed.Length > 0) throw new InvalidOperationException("生成に失敗しました:\n" + string.Join("\n", failed.Select(d => d.ToString())));
        return GenerationTests.CompileSet(results.Select(r => r.Code!));
    });

    private static object New(FlashEnvironment environment, string className, params object?[] arguments) =>
        AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated." + className, throwOnError: true)!), environment, arguments)!;

    [Fact]
    public void BGMの意図差分のnew_Sound_urlは生成とコンパイルができ音の口のLoadで読む()
    {
        var audio = new RecordingAudio(GenerationTests.Root);
        var environment = new FlashEnvironment { Audio = audio, Timer = () => 0 };
        var main = New(environment, "MainProbe");
        var probe = New(environment, "BgmProbe", main);
        AsOps.Call(probe, "bgmLoad", 1);
        var bgm = Assert.IsType<Sound>(AsOps.GetIndex(AsOps.Get(probe, "bgm"), 1));
        Assert.Equal("./bgm/audiostock_57979.mp3", Assert.IsType<HostSound>(bgm.__as3_asset).Name);
        AsOps.Call(probe, "bgmLoad", 1);         // 読んだ番号は :614 の null の判定が通さない
        Assert.IsType<SoundChannel>(AsOps.Call(bgm, "play", 50, 99));   // Sounds.as:365
        Assert.Equal(new[] { "load ./bgm/audiostock_57979.mp3", "play 1 ./bgm/audiostock_57979.mp3 50 99 1 0" }, audio.Requests);

        // ファイルの無い番号（bgm/ を置いていない利用者）: 読込みの失敗は例外でない（catch へ行かない）。play は始まらない SoundChannel を返す。
        AsOps.Call(probe, "bgmLoad", 2);
        var missing = Assert.IsType<Sound>(AsOps.GetIndex(AsOps.Get(probe, "bgm"), 2));
        Assert.Null(missing.__as3_asset);
        Assert.IsType<SoundChannel>(AsOps.Call(missing, "play", 50, 99));
        Assert.Equal("load ./bgm/audiostock_none.mp3", audio.Requests[^1]);

        // trial_flag が true の枝（原作で通らない: trial_flag は書かれない）の URL は口が扱わない形なので、部分の印（catch の Error に包まれない）。
        Assert.Equal(0d, AsOps.Get(main, "errors"));
        AsOps.Set(main, "trial_flag", true);
        var trial = New(environment, "BgmProbe", main);
        Assert.Throws<AsNotImplementedException>(() => AsOps.Call(trial, "bgmLoad", 1));
        Assert.Equal("load http://inishie-dungeon.com/bgm/audiostock_57979.mp3", audio.Requests[^1]);

        // AS3 の構築の形 `Sound(stream:URLRequest = null, context:SoundLoaderContext = null)`（Ruffle Sound.as:8）の 0 個と 2 個の引数。
        var empty = Assert.IsType<Sound>(AsOps.Call(probe, "makeEmpty"));
        Assert.Null(empty.__as3_asset);
        Assert.Throws<AsNotImplementedException>(() => empty.play());
        var withContext = Assert.IsType<Sound>(AsOps.Call(probe, "makeWithContext", new URLRequest("./bgm/audiostock_81450.mp3")));
        Assert.Equal("./bgm/audiostock_81450.mp3", Assert.IsType<HostSound>(withContext.__as3_asset).Name);
    }
}
