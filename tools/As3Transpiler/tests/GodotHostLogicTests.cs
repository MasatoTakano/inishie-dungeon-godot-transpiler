using As3Transpiler.GodotHost;
using As3Transpiler.Host;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// GodotHost のうち Godot に依らない部分（GodotHost/Logic/*.cs を tests でも同じソースでコンパイルする。Godot での起動の設計 §6・plan の
// Task 7）。Godot の配線（入力のイベント・Texture・文字・音の再生・終わり方）は、ヘッドレスの判定ログと実機確認（Task 8）で確かめる。
// 期待値は、座標は floor の式、キーは原作 Main.as:378-516 が見る keyCode（Windows の仮想キー）、音の終わりは Runtime の SoundChannel と
// 同じ式と時計（int(フレーム × 1000 / 30)）から手で計算した。
public sealed class GodotHostLogicTests
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tools/As3Transpiler/frontend/frontend.py"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("作業ルートが見つかりません。");
    });

    // ---- 窓の拡大と座標の戻し

    [Theory]
    [InlineData(960, 720, 2, 0, 0)]
    [InlineData(480, 360, 1, 0, 0)]
    [InlineData(1000, 720, 2, 20, 0)]
    [InlineData(1920, 1017, 2, 480, 148)]   // 1920 / 480 = 4、1017 / 360 = 2 → 2 倍（960×720）。余り (960, 297) の半分（297 / 2 = 148）
    [InlineData(1440, 1080, 3, 0, 0)]
    [InlineData(959, 719, 1, 239, 179)]
    public void 窓に収まる最大の整数倍で中央に置く(int width, int height, int scale, int offsetX, int offsetY)
    {
        Assert.Equal(new StageView(scale, offsetX, offsetY), StageView.Fit(width, height));
    }

    [Theory]
    [InlineData(2, 0, 0, 0, 0, 0, 0)]
    [InlineData(2, 0, 0, 1.99, 1.99, 0, 0)]
    [InlineData(2, 0, 0, 2, 2, 1, 1)]
    [InlineData(2, 0, 0, 959.5, 719.5, 479, 359)]
    [InlineData(2, 0, 0, 960, 720, 480, 360)]          // ステージの外も寄せない
    [InlineData(2, 0, 0, -0.5, -3, -1, -2)]
    [InlineData(3, 20, 10, 20, 10, 0, 0)]
    [InlineData(3, 20, 10, 19, 9, -1, -1)]              // 余白（ステージの左上の外）
    [InlineData(3, 20, 10, 22.9, 12.9, 0, 0)]
    [InlineData(3, 20, 10, 23, 13, 1, 1)]
    public void 窓の座標は拡大の逆のfloorでステージの整数へ戻し外も寄せない(int scale, int offsetX, int offsetY, double x, double y, int stageX, int stageY)
    {
        Assert.Equal((stageX, stageY), new StageView(scale, offsetX, offsetY).ToStage(x, y));
    }

    // ---- ホストのキー（F8・F9・F10・F11・F12・Alt+Enter。設計 §6「窓の拡大」「ホストのキー」）

    // 引数は、画面の使える範囲から窓の枠を引いた大きさ。1904×993 は 1920×1032（1080p からタスクバー 48）から枠 16×39 を引いた例で、
    // 1904 / 480 = 3、993 / 360 = 2 → 最大 2 倍。
    [Theory]
    [InlineData(1, 1904, 993, 2)]
    [InlineData(2, 1904, 993, 1)]    // 最大の次は 1 倍へ戻る
    [InlineData(1, 2544, 1353, 2)]   // 2544 / 480 = 5、1353 / 360 = 3 → 最大 3 倍
    [InlineData(2, 2544, 1353, 3)]
    [InlineData(3, 2544, 1353, 1)]
    [InlineData(3, 1904, 993, 1)]    // 小さい画面へ動かした後（今の倍率が最大より大きい）も 1 倍へ戻る
    [InlineData(1, 1440, 1080, 2)]   // ちょうど 3 倍が収まる
    [InlineData(2, 1440, 1080, 3)]
    [InlineData(2, 1439, 1080, 1)]   // 1 px 足りなければ 2 倍が最大
    [InlineData(1, 400, 300, 1)]     // 1 倍も収まらない画面は 1 倍のまま
    public void F10の次の整数倍は収まる最大の次で1倍へ戻る(int current, int roomWidth, int roomHeight, int next)
    {
        Assert.Equal(next, HostKeys.NextScale(current, roomWidth, roomHeight));
    }

    [Theory]
    [InlineData("F8", HostKey.ToggleInterpolation)]   // plan「補間の F8 の切り替えと AOT の検討」§2 の 1
    [InlineData("F9", HostKey.NextViewRange)]
    [InlineData("F10", HostKey.NextScale)]
    [InlineData("F11", HostKey.ToggleFps)]
    [InlineData("F12", HostKey.ToggleFps)]   // macOS は F11 が「デスクトップを表示」に取られる（plan「Linux・macOS 対応」M9）
    public void F8からF12は押しで働きリピートと離しもHostへ渡さない(string key, HostKey command)
    {
        var keys = new HostKeys();
        Assert.Equal(command, keys.Key(key, pressed: true, echo: false, alt: false));
        Assert.Equal(HostKey.Taken, keys.Key(key, pressed: true, echo: true, alt: false));
        Assert.Equal(HostKey.Taken, keys.Key(key, pressed: false, echo: false, alt: false));
        Assert.Equal(command, keys.Key(key, pressed: true, echo: false, alt: true));
    }

    // Alt を先に離しても、取った Enter の離しは渡さない。次の Alt なしの Enter は Host の物。
    [Theory]
    [InlineData("Enter")]
    [InlineData("KpEnter")]
    public void AltとEnterは押しで全画面を切り替えリピートと離しもHostへ渡さない(string enter)
    {
        var keys = new HostKeys();
        Assert.Equal(HostKey.Pass, keys.Key("Alt", pressed: true, echo: false, alt: true));
        Assert.Equal(HostKey.ToggleFullscreen, keys.Key(enter, pressed: true, echo: false, alt: true));
        Assert.Equal(HostKey.Taken, keys.Key(enter, pressed: true, echo: true, alt: true));
        Assert.Equal(HostKey.Pass, keys.Key("Alt", pressed: false, echo: false, alt: false));
        Assert.Equal(HostKey.Taken, keys.Key(enter, pressed: false, echo: false, alt: false));

        Assert.Equal(HostKey.Pass, keys.Key(enter, pressed: true, echo: false, alt: false));
        Assert.Equal(HostKey.Pass, keys.Key(enter, pressed: true, echo: true, alt: false));
        Assert.Equal(HostKey.Pass, keys.Key(enter, pressed: false, echo: false, alt: false));
    }

    // Alt なしで押した Enter は、押している間に Alt を足しても Host の物のまま（押しと離しを対で渡す）。
    [Fact]
    public void AltなしのEnterとほかのキーはHostへ渡す()
    {
        var keys = new HostKeys();
        Assert.Equal(HostKey.Pass, keys.Key("Enter", pressed: true, echo: false, alt: false));
        Assert.Equal(HostKey.Pass, keys.Key("Enter", pressed: true, echo: true, alt: true));
        Assert.Equal(HostKey.Pass, keys.Key("Enter", pressed: false, echo: false, alt: true));
        Assert.Equal(HostKey.Pass, keys.Key("F4", pressed: true, echo: false, alt: true));
        Assert.Equal(HostKey.Pass, keys.Key("F7", pressed: true, echo: false, alt: false));
        Assert.Equal(HostKey.Pass, keys.Key("Space", pressed: false, echo: false, alt: false));
    }

    // ---- マップの表示範囲の段（ViewLevelControl。plan 2026-12-03-wide-map-view §1.2・§1.3、plan 2026-12-05-original-replay §1.4）
    // 期待値の選べる段は ViewRange の表（窓 2 倍は段 0・3、窓 3 倍は段 0・2・3、窓 1 倍は段 0 だけ）。

    [Fact]
    public void 段のキーは2フレーム目から再生中のほかはゲームの段が今の段と違うときだけ送る()
    {
        var levels = new ViewLevelControl(3);
        levels.Fit(2);
        Assert.Equal((3, 3), (levels.Preferred, levels.Current));
        Assert.Null(levels.KeyAt(1, new GameView(false, 0)));   // 1 フレーム目はキーのリスナーが無い（Main.as:215 は構築の中）
        Assert.Equal(3, levels.KeyAt(2, new GameView(false, 0)));   // 起動のときに戻した段
        Assert.Null(levels.KeyAt(3, new GameView(false, 3)));
        // F9（再生中でない）: 選べる次の段（段 3 の次は段 0）。
        levels.Next(2, replaying: false);
        Assert.Equal((0, 0), (levels.Preferred, levels.Current));
        Assert.Equal(0, levels.KeyAt(4, new GameView(false, 3)));
        Assert.Null(levels.KeyAt(5, new GameView(false, 0)));
    }

    [Fact]
    public void 原作のリプレイの再生中は段のキーを送らずF9が効かず終わると今の段を送り直す()
    {
        // 窓 3 倍・好みの段 2。再生のログの段は 1（窓 3 倍では選べない段。表示はゲームの段のまま: plan 原作のリプレイ §1.4）。
        var levels = new ViewLevelControl(2);
        levels.Fit(3);
        Assert.Null(levels.KeyAt(900, new GameView(true, 2)));
        Assert.Null(levels.KeyAt(901, new GameView(true, 1)));
        levels.Next(3, replaying: true);
        Assert.Equal((2, 2), (levels.Preferred, levels.Current));
        // F10 で窓 2 倍: 今の段は選べる段（段 0）へ下げるが、再生中は送らない。
        levels.Fit(2);
        Assert.Equal((2, 0), (levels.Preferred, levels.Current));
        Assert.Null(levels.KeyAt(902, new GameView(true, 1)));
        // 再生が終わる（replay_flag が下りた次のフレーム）と、今の段を送り直し、ゲームの段が今の段になれば送らない。
        Assert.Equal(0, levels.KeyAt(1500, new GameView(false, 1)));
        Assert.Null(levels.KeyAt(1501, new GameView(false, 0)));
        // ログの段が今の段と同じなら、終わっても送らない。
        levels.Fit(3);
        Assert.Null(levels.KeyAt(2000, new GameView(false, 2)));
    }

    [Fact]
    public void ゲームの段と再生中かは文書クラスのview_levelとmyPlayScreenのreplay_flagから読む()
    {
        var main = new AsObject();
        AsOps.Set(main, "view_level", 2);
        AsOps.Set(main, "myPlayScreen", null);
        Assert.Equal(new GameView(false, 2), ViewLevelControl.Read(main));
        var screen = new AsObject();
        AsOps.Set(screen, "replay_flag", true);
        AsOps.Set(main, "myPlayScreen", screen);
        Assert.Equal(new GameView(true, 2), ViewLevelControl.Read(main));
        AsOps.Set(screen, "replay_flag", false);
        AsOps.Set(main, "view_level", 1);
        Assert.Equal(new GameView(false, 1), ViewLevelControl.Read(main));
    }

    // ---- キーの表（原作 Main.as:378-516 が見る keyCode）

    [Theory]
    [InlineData("Up", 38)]
    [InlineData("Right", 39)]
    [InlineData("Down", 40)]
    [InlineData("Left", 37)]
    [InlineData("W", 87)]
    [InlineData("A", 65)]
    [InlineData("S", 83)]
    [InlineData("D", 68)]
    [InlineData("Key1", 49)]
    [InlineData("Key2", 50)]
    [InlineData("Key3", 51)]
    [InlineData("Key4", 52)]
    [InlineData("Key0", 48)]
    [InlineData("Key9", 57)]
    [InlineData("Escape", 27)]
    [InlineData("Q", 81)]
    [InlineData("E", 69)]
    [InlineData("Z", 90)]
    [InlineData("X", 88)]
    [InlineData("Space", 32)]
    [InlineData("L", 76)]
    [InlineData("G", 71)]
    [InlineData("Delete", 46)]
    [InlineData("Backspace", 8)]
    [InlineData("Alt", 18)]
    [InlineData("Shift", 16)]
    [InlineData("Ctrl", 17)]
    [InlineData("Enter", 13)]
    [InlineData("Tab", 9)]
    public void 原作が見るキーはFlashのkeyCodeへ写す(string godotKey, uint keyCode)
    {
        Assert.Equal(keyCode, FlashKeys.KeyCode(godotKey));
    }

    // 原作のほかのキーの扱いは 0 と同じ（KEY_DOWN は Alt の旗のほかに何もしない・KEY_UP は arrow_key = 0）。Godot の句読点の値（Period = 46 ほか）を
    // そのまま通すと Delete（46）になるので通さない。
    [Theory]
    [InlineData("Period")]
    [InlineData("Kp1")]
    [InlineData("F1")]
    [InlineData("None")]
    [InlineData("a")]
    [InlineData("Key10")]
    public void ほかのキーは0にする(string godotKey)
    {
        Assert.Equal(0u, FlashKeys.KeyCode(godotKey));
    }

    // ---- コマンドライン

    // 表示の補間は既定であり、--interpolate=off で切る（plan「GodotHost の 60fps 表示」§2 の 8）。
    [Fact]
    public void 引数は7つの形だけを読みエンジンの引数は読まない()
    {
        string record = TempDirectory();   // 無いディレクトリ
        var args = HostArgs.Parse(["--headless", "--path", "x", "--quit-after", "9", "--quit-at=400", "--shot-at=300", @"--shot-path=C:\t\a.png", "--seed=7", "--save-dir=D", "--record=" + record, "--interpolate=off"]);
        Assert.Equal(new HostArgs(400, 300, @"C:\t\a.png", 7u, "D", record, Interpolate: false), args);
        Assert.Equal(new HostArgs(null, null, null, null, null, null, Interpolate: true), HostArgs.Parse(["--headless"]));
    }

    // --record=D は無いか空のディレクトリ（中身があれば起動の誤り: plan「実機プレイで B10 まで」§3）。
    [Fact]
    public void 記録の場所は無いか空のディレクトリで中身があれば誤り()
    {
        string directory = TempDirectory();
        try
        {
            Assert.Equal(directory, HostArgs.Parse(["--record=" + directory]).Record);
            Directory.CreateDirectory(directory);
            Assert.Equal(directory, HostArgs.Parse(["--record=" + directory]).Record);
            File.WriteAllText(Path.Combine(directory, "inputs.txt"), "");
            Assert.Throws<ArgumentException>(() => HostArgs.Parse(["--record=" + directory]));
            File.Delete(Path.Combine(directory, "inputs.txt"));
            Directory.CreateDirectory(Path.Combine(directory, "save-start"));
            Assert.Throws<ArgumentException>(() => HostArgs.Parse(["--record=" + directory]));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("--quit-at=0")]
    [InlineData("--quit-at=-1")]
    [InlineData("--quit-at=x")]
    [InlineData("--shot-at=")]
    [InlineData("--seed=0")]
    [InlineData("--seed=4294967296")]
    [InlineData("--shot-path=a.png")]
    [InlineData("--save-dir=")]
    [InlineData("--record=")]
    [InlineData("--interpolate=on")]
    [InlineData("--interpolate=")]
    public void 誤った引数は止める(string arg)
    {
        Assert.Throws<ArgumentException>(() => HostArgs.Parse([arg]));
    }

    [Fact]
    public void 終わるフレームより後は写せない()
    {
        Assert.Throws<ArgumentException>(() => HostArgs.Parse(["--quit-at=10", "--shot-at=11"]));
        Assert.Equal(new HostArgs(10, 10, null, null, null, null), HostArgs.Parse(["--quit-at=10", "--shot-at=10"]));
        Assert.Equal(new HostArgs(null, 11, null, null, null, null), HostArgs.Parse(["--shot-at=11"]));
    }

    [Theory]
    [InlineData(0L, 1u)]
    [InlineData(4294967294L, 4294967295u)]
    [InlineData(4294967295L, 1u)]
    [InlineData(639_000_000_000_000_000L, 1_415_032_606u)]   // 639e15 mod 4294967295 = 1415032605（Python で計算）
    public void 起動の時刻の種は1以上(long ticks, uint seed)
    {
        Assert.Equal(seed, HostArgs.SeedFromClock(ticks));
    }

    // ---- 基準の場所（assets/・bgm/・data/ を読む所。plan「配布物」§1.1・§1.5、plan「Linux・macOS 対応」§1.3・§1.10）

    // 書き出した exe（Godot の機能 template）は exe のフォルダ（配布物を展開したフォルダ）。Godot の返すパスは / 区切り。
    [Theory]
    [InlineData("C:/Games/inishie-dungeon/InishieDungeon.exe", @"C:\Games\inishie-dungeon")]
    [InlineData(@"D:\遊び\イニシエ\InishieDungeon.exe", @"D:\遊び\イニシエ")]
    public void 書き出したexeの基準の場所はexeのフォルダ(string executable, string root)
    {
        Assert.Equal(root, BaseLocation.Resolve(exported: true, executable, "res://"));
    }

    // 書き出した macOS の実行ファイル（<名前>.app/Contents/MacOS/<実行ファイル>）は、.app のあるフォルダ（plan「Linux・macOS 対応」§1.3）。
    // .app の中でない MacOS のフォルダは、ほかの OS と同じく実行ファイルのフォルダ。
    [Theory]
    [InlineData("C:/Games/inishie-dungeon/InishieDungeon.app/Contents/MacOS/InishieDungeon", @"C:\Games\inishie-dungeon")]
    [InlineData("C:/Games/inishie-dungeon/Contents/MacOS/InishieDungeon", @"C:\Games\inishie-dungeon\Contents\MacOS")]
    public void 書き出したmacOSの基準の場所はappのあるフォルダ(string executable, string root)
    {
        Assert.Equal(root, BaseLocation.Resolve(exported: true, executable, "res://"));
    }

    // 実行ファイルの .app（plan「Linux・macOS 対応」§1.10）: <名前>.app/Contents/MacOS/<実行ファイル> のときだけ、その .app。
    [Theory]
    [InlineData("C:/Games/inishie-dungeon/InishieDungeon.app/Contents/MacOS/Inishie Dungeon Godot", @"C:\Games\inishie-dungeon\InishieDungeon.app")]
    [InlineData("C:/Games/inishie-dungeon/InishieDungeon.exe", null)]                  // .app の中でない
    [InlineData("C:/Games/inishie-dungeon/Contents/MacOS/InishieDungeon", null)]       // Contents の親が .app でない
    [InlineData("C:/Games/InishieDungeon.app/Contents/Resources/InishieDungeon", null)] // MacOS でない
    [InlineData("C:/Games/InishieDungeon.app/MacOS/InishieDungeon", null)]             // Contents の下でない
    [InlineData("C:/Games/InishieDungeon.app/Contents/MacOS/Helpers/InishieDungeon", null)] // MacOS の直下でない
    public void 実行ファイルのappはContentsのMacOSの直下のときだけ(string executable, string? app)
    {
        Assert.Equal(app, BaseLocation.AppBundle(executable));
    }

    // macOS が写して動かしている .app（App Translocation。plan「Linux・macOS 対応」§1.10）: 写した先の実行ファイルを、元の .app の中の同じ
    // 実行ファイルへ置き換えると、基準の場所は元の .app の 1 つ上（展開したフォルダ）。元の .app のパスの末尾の / があっても同じ。
    [Theory]
    [InlineData("C:/Users/me/Downloads/inishie-dungeon-20261204/InishieDungeon.app")]
    [InlineData("C:/Users/me/Downloads/inishie-dungeon-20261204/InishieDungeon.app/")]
    public void 写して動かしているmacOSの基準の場所は元のappのあるフォルダ(string originalApp)
    {
        const string executable = "C:/private/var/folders/xy/abc/T/AppTranslocation/0A1B2C3D/d/InishieDungeon.app/Contents/MacOS/Inishie Dungeon Godot";
        string original = BaseLocation.InApp(executable, originalApp);
        Assert.Equal(@"C:\Users\me\Downloads\inishie-dungeon-20261204\InishieDungeon.app\Contents\MacOS\Inishie Dungeon Godot", original);
        Assert.Equal(@"C:\Users\me\Downloads\inishie-dungeon-20261204", BaseLocation.Resolve(exported: true, original, "res://"));
        Assert.Equal(@"C:\private\var\folders\xy\abc\T\AppTranslocation\0A1B2C3D\d", BaseLocation.Resolve(exported: true, executable, "res://"));
    }

    // 基準の場所に資産があるか（assets/images と assets/sounds の両方）。書き出した macOS は、見かけの基準の場所に資産が無いときだけ、.app が写されて
    // 動いているかを公開でない関数で調べる（plan「Linux・macOS 対応」§1.10。写した先の …/AppTranslocation/<UUID>/d/ には .app しか無い）。
    [Fact]
    public void 資産があるのはassetsのimagesとsoundsの両方があるときだけ()
    {
        string root = TempDirectory();
        Assert.False(BaseLocation.HasAssets(root));                       // 基準の場所が無い
        Directory.CreateDirectory(Path.Combine(root, "InishieDungeon.app"));
        Assert.False(BaseLocation.HasAssets(root));                       // 写した先の形（.app だけ）
        Directory.CreateDirectory(Path.Combine(root, "assets", "images"));
        Assert.False(BaseLocation.HasAssets(root));                       // sounds が無い
        Directory.CreateDirectory(Path.Combine(root, "assets", "sounds"));
        Assert.True(BaseLocation.HasAssets(root));
        Directory.Delete(Path.Combine(root, "assets", "images"));
        Assert.False(BaseLocation.HasAssets(root));                       // images が無い
        Directory.Delete(root, recursive: true);
    }

    // godot --path で動かすとき（エディターの実行ファイル）は res://（tools/As3Transpiler/GodotHost）から 3 つ上のリポジトリのルート。
    [Theory]
    [InlineData("C:/repo/tools/As3Transpiler/GodotHost/", @"C:\repo")]
    [InlineData(@"C:\Game\x\.worktrees\feat\y\tools\As3Transpiler\GodotHost\", @"C:\Game\x\.worktrees\feat\y")]
    public void godotのpathで動かすときの基準の場所はresから3つ上(string project, string root)
    {
        Assert.Equal(root, BaseLocation.Resolve(exported: false, "C:/tools/Godot_v4.7.2-stable_mono_win64_console.exe", project));
    }

    // ---- navigateToURL の URL（plan「原作のリプレイ」§1.3）。OS のブラウザで開くのは http・https の絶対 URL だけ（Ruffle f442d833 の desktop も
    // javascript: は開かない: frontend-utils/src/backends/navigator.rs:178-183）。原作の URL は TwitterButton.as:123・Main.as:27 の形。

    [Theory]
    [InlineData("http://twitter.com/share?text=%E3%81%82&hashtags=InishieDungeon&url=http%3A%2F%2Finishie%2Ddungeon%2Ecom%2F%3Flog%3D1", true)]
    [InlineData("http://inishie-dungeon.com/", true)]
    [InlineData("HTTPS://example.com/a", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("file:///C:/Windows/notepad.exe", false)]
    [InlineData(@"C:\Windows\notepad.exe", false)]
    [InlineData("mailto:a@example.com", false)]
    [InlineData("inishie.html", false)]
    [InlineData("", false)]
    public void ブラウザで開くのはhttpとhttpsの絶対URLだけ(string url, bool open) => Assert.Equal(open, ExternalUrl.CanOpen(url));

    // ---- 音の口の段取り

    private sealed class Clock
    {
        public int Now;
    }

    private static HostSound Se(double length = 99) => new("Snd1", length, "Snd1.wav");

    [Fact]
    public void 長さはHostSoundの長さを返しGodotの流れの長さを使わない()
    {
        var schedule = new AudioSchedule(() => 0, Root.Value);
        Assert.Equal(108.5, schedule.Length(new HostSound("Snd1", 108.5, "Snd1.wav")));
        Assert.Throws<ArgumentException>(() => schedule.Length("Snd1"));
    }

    [Fact]
    public void LoadはbgmのURLをヘッドレスの口と同じmp3と長さへ解決する()
    {
        var schedule = new AudioSchedule(() => 0, Root.Value);
        var sound = Assert.IsType<HostSound>(schedule.Load("./bgm/audiostock_57979.mp3"));
        Assert.Equal(new RecordingAudio(Root.Value).Load("./bgm/audiostock_57979.mp3"), sound);
        Assert.Equal(4287 * 1152 * 1000d / 44100, sound.LengthMilliseconds);
        Assert.Null(schedule.Load("./bgm/無い.mp3"));
    }

    [Fact]
    public void 再生はPlayを受けたフレームの後の更新でそのフレームの最後の音量で始める()
    {
        var clock = new Clock();
        var schedule = new AudioSchedule(() => clock.Now, Root.Value);
        int channel = schedule.Play(Se(), 0, 1, 1, 0);
        schedule.SetTransform(channel, 0.5, -0.25);
        var update = schedule.Update();
        Assert.Empty(update.Stops);
        Assert.Empty(update.Volumes);
        Assert.Equal(new[] { new AudioStart(channel, Se(), 0, 1, 0.5) }, update.Starts);
        // 始めた後の音量は次の更新で渡す。
        schedule.SetTransform(channel, 0.25, 0);
        Assert.Equal(new[] { new AudioVolume(channel, 0.25) }, schedule.Update().Volumes);
        Assert.Empty(schedule.Update().Volumes);
    }

    [Fact]
    public void 始める前に止めた再生は鳴らさず始めた後に止めた再生は止める()
    {
        var clock = new Clock();
        var schedule = new AudioSchedule(() => clock.Now, Root.Value);
        int first = schedule.Play(Se(), 0, 1, 1, 0);
        schedule.Stop(first);
        var empty = schedule.Update();
        Assert.Empty(empty.Stops);
        Assert.Empty(empty.Starts);
        int second = schedule.Play(Se(), 0, 1, 1, 0);
        Assert.Single(schedule.Update().Starts);
        schedule.SetTransform(second, 0.5, 0);
        schedule.Stop(second);
        var update = schedule.Update();
        Assert.Equal(new[] { second }, update.Stops);
        Assert.Empty(update.Volumes);
        Assert.Throws<InvalidOperationException>(() => schedule.Stop(second));
    }

    // 終わりの時刻は Runtime の SoundChannel と同じ `始めた時刻 + 回数 × (長さ − 開始)`。時計がそこに達した更新で止める。
    [Fact]
    public void 時計が終わりの時刻に達した更新で止めて回数を超えて鳴らさない()
    {
        var clock = new Clock { Now = 33 };
        var schedule = new AudioSchedule(() => clock.Now, Root.Value);
        int channel = schedule.Play(Se(99), 50, 3, 1, 0);   // 33 + 3 × 49 = 180
        Assert.Single(schedule.Update().Starts);
        clock.Now = 179;
        Assert.Empty(schedule.Update().Stops);
        clock.Now = 180;
        Assert.Equal(new[] { channel }, schedule.Update().Stops);
        clock.Now = 200;
        Assert.Empty(schedule.Update().Stops);
        Assert.Throws<InvalidOperationException>(() => schedule.SetTransform(channel, 1, 0));
    }

    [Fact]
    public void 始める前に終わった再生は鳴らさない()
    {
        var clock = new Clock { Now = 100 };
        var schedule = new AudioSchedule(() => clock.Now, Root.Value);
        int channel = schedule.Play(Se(99), 99, 1, 1, 0);   // 開始 = 長さ: 100 + 1 × 0 = 100
        var update = schedule.Update();
        Assert.Empty(update.Starts);
        Assert.Empty(update.Stops);
        Assert.Throws<InvalidOperationException>(() => schedule.Stop(channel));
    }

    [Fact]
    public void BGM0は鳴らさずほかのファイルの無い音は止める()
    {
        var clock = new Clock();
        var schedule = new AudioSchedule(() => clock.Now, Root.Value);
        int bgm0 = schedule.Play(new HostSound("BGM0", 1000, null), 50, 99, 1, 0);
        var update = schedule.Update();
        Assert.Empty(update.Starts);
        schedule.SetTransform(bgm0, 0, 0);
        Assert.Empty(schedule.Update().Volumes);
        schedule.Stop(bgm0);
        Assert.Empty(schedule.Update().Stops);
        Assert.Throws<InvalidOperationException>(() => schedule.Play(new HostSound("Snd1", 99, null), 0, 1, 1, 0));
    }

    // 終わりの枝の規則 (a): 終わりの時刻に達したフレームで音量を変えた再生は、止めるだけで音量を渡さない（GodotAudio は止めた再生の
    // 音量を写せない。原作のフェード Sounds.as:540 の volume *= 0.92 の途中で BGM が終わるフレーム）。
    [Fact]
    public void 終わりの時刻に達したフレームで音量を変えた再生は止めるだけで音量を渡さない()
    {
        var clock = new Clock();
        var schedule = new AudioSchedule(() => clock.Now, Root.Value);
        int channel = schedule.Play(Se(99), 0, 1, 1, 0);   // 0 + 1 × 99 = 99
        Assert.Single(schedule.Update().Starts);
        schedule.SetTransform(channel, 0.5, 0);
        clock.Now = 99;
        var update = schedule.Update();
        Assert.Equal(new[] { channel }, update.Stops);
        Assert.Empty(update.Volumes);
        Assert.Empty(update.Starts);
    }

    // 終わりの枝の規則 (b): 無音の再生（BGM0。Godot の再生が無い）は、時計で終わったフレームでも止める再生に入れない
    // （bgmPlay の 0 番の play(50, 99) が終わるフレーム）。
    [Fact]
    public void BGM0は時計で終わったフレームでも止める再生に入れない()
    {
        var clock = new Clock();
        var schedule = new AudioSchedule(() => clock.Now, Root.Value);
        int bgm0 = schedule.Play(new HostSound("BGM0", 1000, null), 50, 1, 1, 0);   // 0 + 1 × 950 = 950
        Assert.Empty(schedule.Update().Starts);
        clock.Now = 949;
        Assert.Empty(schedule.Update().Stops);
        clock.Now = 950;
        Assert.Empty(schedule.Update().Stops);
        Assert.Throws<InvalidOperationException>(() => schedule.Stop(bgm0));   // 終わって口から外れた
    }

    [Fact]
    public void 終わるときは再生を全部忘れる()
    {
        var schedule = new AudioSchedule(() => 0, Root.Value);
        int first = schedule.Play(Se(), 0, 1, 1, 0);
        schedule.Update();
        schedule.SetTransform(first, 0.5, 0);
        int second = schedule.Play(Se(), 0, 1, 1, 0);   // まだ始めていない
        schedule.StopAll();
        var update = schedule.Update();
        Assert.Empty(update.Stops);
        Assert.Empty(update.Volumes);
        Assert.Empty(update.Starts);
        Assert.Throws<InvalidOperationException>(() => schedule.Stop(first));
        Assert.Throws<InvalidOperationException>(() => schedule.Stop(second));
    }

    // Host のフレームで、口が止めるフレームと Runtime が SOUND_COMPLETE を配るフレームが同じ（Task 5 の M7）。毎 Tick の順（RunFrame → 音の口の
    // 更新）は HostTick のもの。
    private sealed class Sounds(double length) : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => null;
        public object? Sound(string className) => new HostSound(className, length, className + ".wav");
        public TimelineSymbol? MovieClip(string className) => null;
    }

    private sealed class Snd1 : Sound
    {
        private Snd1(FlashEnvironment environment) : base(environment) { }

        public static Snd1 New(FlashEnvironment environment)
        {
            var instance = new Snd1(environment);
            instance.__as3_construct_Sound();
            return instance;
        }
    }

    private static AsFunction Listener(Action<Event> body) => new((_, arguments) =>
    {
        body((Event)arguments[0]!);
        return AsUndefined.Value;
    });

    [Theory]
    [InlineData(99, 0, 1, 4)]    // F1（33 ms）に始めて 99 ms → 132 ms。F4（133 ms）
    [InlineData(99, 50, 3, 6)]   // 33 + 3 × 49 = 180 → F6（200 ms）
    [InlineData(67, 0, 1, 3)]    // 33 + 67 = 100 = F3 の時計（int(3 × 1000 / 30)）ちょうど。時計が終わりの時刻と同じフレームで止める
    public void 口が止めるフレームはRuntimeがSOUND_COMPLETEを配るフレームと同じ(double length, double startTime, int loops, int expected)
    {
        FlashHost? host = null;
        var schedule = new AudioSchedule(() => host!.Environment.Timer!(), Root.Value);
        host = new FlashHost(new FlashHostOptions { Audio = schedule, Assets = new Sounds(length) });
        host.Environment.Stage.quality = StageQuality.LOW;
        var tick = new HostTick(host, schedule, _ => { }, new DisplayInterpolation(null));
        var sound = Snd1.New(host.Environment);
        int completed = 0, started = 0, stopped = 0;
        host.Environment.Stage.addEventListener(Event.ENTER_FRAME, Listener(enterFrame =>
        {
            if (host!.Frame == 1) sound.play(startTime, loops)!.addEventListener(Event.SOUND_COMPLETE, Listener(complete => completed = host.Frame));
        }));
        for (int frame = 1; frame <= 8; frame++)
        {
            var update = tick.Run([]).Sound;
            if (update.Starts.Count > 0) started = frame;
            if (update.Stops.Count > 0) stopped = frame;
        }
        Assert.Equal(1, started);
        Assert.Equal(expected, completed);
        Assert.Equal(expected, stopped);
    }

    // bgm/ の無い基準の場所（BGM を置いていない利用者: plan「配布物」§1.4）: Load は null で、Runtime は読込みの失敗として口の Play を呼ばない
    // （更新に始める再生が出ず、GodotAudio は再生を作らない）。
    [Fact]
    public void bgmの無い基準の場所ではLoadはnullで更新に再生が出ない()
    {
        string root = Path.Combine(Path.GetTempPath(), "opencode", "as3-missing-bgm-tests", Guid.NewGuid().ToString("N"));   // 作らない
        FlashHost? host = null;
        var schedule = new AudioSchedule(() => host!.Environment.Timer!(), root);
        Assert.Null(schedule.Load("./bgm/audiostock_57979.mp3"));
        host = new FlashHost(new FlashHostOptions { Audio = schedule });
        host.Environment.Stage.quality = StageQuality.LOW;
        var tick = new HostTick(host, schedule, _ => { }, new DisplayInterpolation(null));
        SoundChannel? channel = null;
        host.Environment.Stage.addEventListener(Event.ENTER_FRAME, Listener(_ =>
        {
            if (host!.Frame == 1) channel = new Sound(host.Environment, new URLRequest("./bgm/audiostock_57979.mp3")).play(50, 99);
            if (host.Frame == 2) channel!.soundTransform = new SoundTransform(0.5);
            if (host.Frame == 3) channel!.stop();
        }));
        for (int frame = 1; frame <= 4; frame++)
        {
            var update = tick.Run([]).Sound;
            Assert.Empty(update.Stops);
            Assert.Empty(update.Volumes);
            Assert.Empty(update.Starts);
        }
        Assert.NotNull(channel);
        Assert.Empty(host.UncaughtErrors);
    }

    // ---- 毎 Tick（HostTick）

    [Fact]
    public void 毎TickはそのフレームのErrorとtraceと表示リストの変化をログへ書きカーソルと合成を返す()
    {
        var logs = new List<string>();
        var host = new FlashHost(new FlashHostOptions());
        var tick = new HostTick(host, new AudioSchedule(() => host.Environment.Timer!(), Root.Value), logs.Add, new DisplayInterpolation(null));
        var stage = host.Environment.Stage;
        stage.quality = StageQuality.LOW;
        stage.addEventListener(Event.ENTER_FRAME, Listener(_ =>
        {
            if (host.Frame != 1) return;
            AsGlobal.trace(host.Environment, "x");
            stage.addChild(new Sprite(host.Environment));
            host.Environment.Mouse.cursor = MouseCursor.BUTTON;
            throw new AsArgumentError("Error #2025: x", 2025);
        }));
        var first = tick.Run([]);
        string[] expected = [.. StageReport.ErrorLines(1, host.UncaughtErrors.Single()), "[trace] F1 x", "[画面] F1 Sprite"];
        Assert.Equal(expected, logs);
        Assert.Equal(1, first.Frame);
        Assert.Equal("PointingHand", first.Cursor);
        Assert.Equal(Enumerable.Repeat(0xFF222222u, StageView.Width * StageView.Height), first.Stage.Pixels);
        Assert.Empty(first.Stage.Texts);
        Assert.Empty(first.Sound.Starts);
        // 表示リストが変わらなければ書かない。
        var second = tick.Run([]);
        Assert.Equal(2, second.Frame);
        Assert.Equal(expected.Length, logs.Count);
    }

    // 捕まえられなかった AS3 の Error は、Host のヘッドレスの実行と同じく原作の位置と Runtime の位置も書く。生成物の null の受け手への呼出し
    // （C# の NullReferenceException を TypeError #1009 に包む）でも、位置は投げた所の原作の行を指す（遊びの記録 20261202-131339 の F565）。
    [Fact]
    public void 毎TickのErrorの行は投げた所の原作の位置とRuntimeの位置を書く()
    {
        var logs = new List<string>();
        var host = new FlashHost(new FlashHostOptions());
        var tick = new HostTick(host, new AudioSchedule(() => host.Environment.Timer!(), Root.Value), logs.Add, new DisplayInterpolation(null));
        host.Environment.Stage.quality = StageQuality.LOW;
        host.Environment.Stage.addEventListener(Event.ENTER_FRAME, NullReceiverProbe.Listener());
        tick.Run([]);
        Assert.True(logs.Count >= 3, string.Join(" / ", logs));
        Assert.Equal("[AS3 の Error] F1 Error dispatching event \"enterFrame\": TypeError #1009 Error #1009: Cannot access a property or method of a null object reference.", logs[0]);
        Assert.Equal($"      原作の位置（内→外）: {NullReceiverProbe.As3Frames}", logs[1]);
        Assert.StartsWith("      Runtime の位置: AsString.substr AsString.cs:", logs[2]);
    }

    // 合成は stage.quality が low のときだけ実装してある（Runtime の部分の印。原作は Main.as:212 で最初のフレームの構築の中で low にする）。
    // low になる前（Main の構築が :212 より前で AS3 の Error で抜けたとき）は、ホストで飛ばさずにその印で止まる（HostMain が止まった所を
    // 出す）。止まる前に、そのフレームの Error と trace はログへ書いてある。
    [Fact]
    public void stage_qualityがlowでなければ合成の部分の印で止まりそのフレームのErrorとtraceは先にログへ書く()
    {
        var logs = new List<string>();
        var host = new FlashHost(new FlashHostOptions());
        var tick = new HostTick(host, new AudioSchedule(() => host.Environment.Timer!(), Root.Value), logs.Add, new DisplayInterpolation(null));
        host.Environment.Stage.addEventListener(Event.ENTER_FRAME, Listener(_ =>
        {
            AsGlobal.trace(host.Environment, "構築の前半");
            throw new AsArgumentError("Error #2025: x", 2025);
        }));
        var stop = Assert.Throws<AsNotImplementedException>(() => tick.Run([]));
        Assert.Contains("stage.quality が low でない合成", stop.Message);
        string[] expected = [.. StageReport.ErrorLines(1, host.UncaughtErrors.Single()), "[trace] F1 構築の前半"];
        Assert.Equal(expected, logs);
    }

    // 表示の補間（設計 §6「表示の補間（GodotHost の分）」）の小さい場面: 不透明な背景を 1 Tick に 2px ずつ横へ送って、画面の画像へ全体を覆って写す
    // （区切り。原作 PlayScreen.as:1469 の形）。記録の口を付けて HostTick へも渡す（HostMain と同じ。補間の切は Interpolate を偽にした物）。
    private static (HostTick Tick, FlashHost Host, BitmapData Screen, BitmapData Back) Scrolling(DisplayInterpolation interpolation)
    {
        var host = new FlashHost(new FlashHostOptions { DrawRecorder = interpolation });
        var environment = host.Environment;
        environment.Stage.quality = StageQuality.LOW;
        var screen = new BitmapData(environment, 48, 36, false, 0);
        var back = new BitmapData(environment, 128, 36, false, 0);
        for (int y = 0; y < back.height; y++)
            for (int x = 0; x < back.width; x++)
                back.setPixel(x, y, (uint)(x * 2) << 16 | (uint)(y * 7) << 8 | (uint)((x * 5 + y * 3) & 0xFF));
        environment.Stage.addChild(new Bitmap(environment, screen));
        environment.Stage.addEventListener(Event.ENTER_FRAME, Listener(_ =>
            screen.copyPixels(back, new Rectangle(host.Frame * 2, 0, screen.width, screen.height), new Point(0, 0))));
        return (new HostTick(host, new AudioSchedule(() => host.Environment.Timer!(), Root.Value), _ => { }, interpolation), host, screen, back);
    }

    [Fact]
    public void 補間が入は今の絵と中間の絵を返し切は記録の口を付けたまま中間の絵を作らない()
    {
        var interpolation = new DisplayInterpolation(null);
        var none = new DisplayInterpolation(null) { Interpolate = false };
        var (on, onHost, screen, back) = Scrolling(interpolation);
        var (off, offHost, _, _) = Scrolling(none);
        Assert.Same(none, offHost.Environment.DrawRecorder);
        for (int frame = 1; frame <= 3; frame++)
        {
            var with = on.Run([]);
            var without = off.Run([]);
            // 今の絵は補間の入り切りで変わらない。切は中間の絵が無い。
            Assert.Equal(without.Stage.Pixels, with.Stage.Pixels);
            Assert.Null(without.Intermediate);
            // 1 回目は記録する画像が無く（前の合成が無い）、2 回目は前の手順が無いので、中間の絵は今の絵と同じ物。3 回目から補う。
            if (frame < 3) Assert.Same(with.Stage, with.Intermediate);
        }
        var fourth = on.Run([]);
        // 前の原点 6（F3）と今の 8（F4）の中間の 7 で、同じ copyPixels を直接描いた絵。
        var direct = new BitmapData(onHost.Environment, screen.width, screen.height, false, 0);
        direct.copyPixels(back, new Rectangle(7, 0, screen.width, screen.height), new Point(0, 0));
        Assert.Equal(onHost.Compose(new Dictionary<BitmapData, uint[]> { [screen] = direct.Surface.Pixels }).Pixels, fourth.Intermediate!.Pixels);
        Assert.NotEqual(fourth.Stage.Pixels, fourth.Intermediate.Pixels);
        Assert.Equal(2, interpolation.Count(InterpolationOutcome.Interpolated));
        Assert.Equal(2, interpolation.Count(InterpolationOutcome.NoProcedure));
        Assert.Equal(0, none.Count(InterpolationOutcome.Interpolated));
    }

    // 広い絵（plan 2026-12-03-wide-map-view §1.5）の小さい場面: ステージ 480×360 の画面の画像へ、世界の層の印（段 3。空の矩形の fillRect）の後に、
    // マップの絵（1296×1296。画素 (x, y) は 0xFF000000 | x << 8 | y）から全体を覆って写す。原点は (300 + フレーム × 2, 200)。more は、その後に
    // 画面の画像へ描く物（引数はフレーム）。
    private static HostTick Widening(DisplayInterpolation interpolation, Action<BitmapData, int>? more = null)
    {
        var host = new FlashHost(new FlashHostOptions { DrawRecorder = interpolation });
        var environment = host.Environment;
        environment.Stage.quality = StageQuality.LOW;
        var screen = new BitmapData(environment, 480, 360, false, 0);
        var back = new BitmapData(environment, 1296, 1296, false, 0);
        for (int i = 0; i < 1296 * 1296; i++) back.Surface.Pixels[i] = 0xFF000000u | (uint)(i % 1296) << 8 | (uint)(i / 1296);
        environment.Stage.addChild(new Bitmap(environment, screen));
        environment.Stage.addEventListener(Event.ENTER_FRAME, Listener(_ =>
        {
            screen.fillRect(new Rectangle(0, 0, 0, 0), 0xF90003);
            screen.copyPixels(back, new Rectangle(300 + host.Frame * 2, 200, 480, 360), new Point(0, 0));
            more?.Invoke(screen, host.Frame);
        }));
        return new HostTick(host, new AudioSchedule(() => host.Environment.Timer!(), Root.Value), _ => { }, interpolation);
    }

    [Fact]
    public void TickOutputは広い絵の今と中間を通し補間の切は広い絵の今だけを出す()
    {
        var on = Widening(new DisplayInterpolation(null));
        var off = Widening(new DisplayInterpolation(null) { Interpolate = false });
        // 1 回目は記録する画像が無い。2 回目は前の手順が無いので今だけ。
        Assert.Null(on.Run([]).Wide);
        var second = on.Run([]);
        Assert.Equal((3, 960, 720), (second.Wide!.Level, second.Wide.Width, second.Wide.Height));
        Assert.Null(second.WideIntermediate);
        // 3 回目: 原点 (306, 200) の表示の左上は (306 + 240 − 480, 200 + 180 − 360) = (66, 20)、中間の原点 (305, 200) は (65, 20)。
        var third = on.Run([]);
        Assert.Equal(0xFF000000u | 66 << 8 | 20, third.Wide!.World[0]);
        Assert.Equal(0xFF000000u | 65 << 8 | 20, third.WideIntermediate!.World[0]);
        // 補間の切（F8・--interpolate=off。印のある Tick は記録する）: 広い絵の今は入と同じ Tick から出て、中間（今までの物も広い絵の物も）は無い。
        for (int frame = 1; frame <= 3; frame++)
        {
            var only = off.Run([]);
            Assert.Null(only.Intermediate);
            Assert.Null(only.WideIntermediate);
            Assert.Equal(frame >= 2, only.Wide is not null);
            if (frame == 3) Assert.Equal((3, 960, 720, 0xFF000000u | 66 << 8 | 20), (only.Wide!.Level, only.Wide.Width, only.Wide.Height, only.Wide.World[0]));
        }
    }

    [Fact]
    public void TickOutputは上の世界の札の手順のあるTickだけ広い絵の3枚目を世界の層と同じずらす量で出す()
    {
        // 上の世界（plan 2026-12-05-server-release-wide-fixes §3.3。印 0xF90033）は 3 回目の Tick から: 画面の (10, 20) に不透明の 1 画素。
        // 3 回目の原点 (306, 200)・表示の左上 (66, 20) で、ずらす量は (240, 180)。中間の原点 (305, 200)・左上 (65, 20) でも同じ。
        var tick = Widening(new DisplayInterpolation(null), (screen, frame) =>
        {
            if (frame < 3) return;
            screen.fillRect(new Rectangle(0, 0, 0, 0), 0xF90033);
            screen.fillRect(new Rectangle(10, 20, 1, 1), 0xFF00FF00);
        });
        tick.Run([]);
        var second = tick.Run([]);
        Assert.NotNull(second.Wide);
        Assert.Null(second.Wide!.Upper);
        var third = tick.Run([]);
        // 世界の層と画面の層には入らない: 同じ所の世界の層はマップの絵（今は (66 + 250, 20 + 200)、中間は (65 + 250, 20 + 200)）、画面の層は描いていない。
        foreach (var (wide, mapX) in new[] { (third.Wide!, 316), (third.WideIntermediate!, 315) })
        {
            Assert.Equal(960 * 720, wide.Upper!.Length);
            Assert.Equal(0xFF00FF00u, wide.Upper[200 * 960 + 250]);
            Assert.Equal(1, wide.Upper.Count(pixel => pixel != 0));
            Assert.Equal(0xFF000000u | (uint)mapX << 8 | 220, wide.World[200 * 960 + 250]);
            Assert.True(wide.Screen.All(pixel => pixel == 0));
        }
    }

    // ---- 表示の選び方（DisplayPacing。plan「GodotHost の 60fps 表示」§2 の 7）

    // draws は Tick の後の描画の並び（I は中間の絵、S は今の絵）。その後に今の絵がもう 1 回続くことも見る。
    [Theory]
    [InlineData(60.0, 1, "IS")]
    [InlineData(59.94, 1, "IS")]      // Windows の Godot は分数で返す（設計 §6）。整数の Hz へ丸めてから割る
    [InlineData(120.0, 2, "IISS")]
    [InlineData(144.0, 2, "IISSS")]   // 1 Tick に 4.8 回の描画。⌊144 ÷ 60⌋ = 2
    [InlineData(30.0, 0, "S")]
    [InlineData(-1.0, 1, "IS")]       // 取れない（Godot は -1 を返す）→ 60Hz とみなす
    [InlineData(0.0, 1, "IS")]
    public void Tickの後の描画の最初のリフレッシュレート割る60回は中間の絵で残りは今の絵(double refreshRate, int intermediateDraws, string draws)
    {
        var pacing = new DisplayPacing(refreshRate);
        Assert.Equal(intermediateDraws, pacing.IntermediateDraws);
        for (int tick = 0; tick < 2; tick++)
        {
            pacing.Tick();
            Assert.Equal(draws + "S", string.Concat(Enumerable.Range(0, draws.Length + 1).Select(_ => pacing.Draw() ? 'I' : 'S')));
        }
    }

    [Fact]
    public void 描画の前にTickが2回あれば後のTickから数える()
    {
        var pacing = new DisplayPacing(60);
        pacing.Tick();
        Assert.True(pacing.Draw());
        pacing.Tick();
        pacing.Tick();
        Assert.True(pacing.Draw());
        Assert.False(pacing.Draw());
    }

    // ---- 補間の入り切りの表示（plan「補間の F8 の切り替えと AOT の検討」§2 の 6。K3）

    // fps の表示の数: 描画ごとに、新しい絵を Texture へ写したかを渡す。最初の描画から 1 秒（1000 ms）の区切りごとに、その区切りの新しい絵の数を
    // 値にする（最初の区切りが終わるまでは 0）。同じ絵を続けて出した描画は数えない。
    [Fact]
    public void fpsの数は1秒の区切りごとの新しい絵の数で同じ絵を続けて出しても数えない()
    {
        var rate = new PictureRate();
        // 0〜990 ms: 10 ms ごとの描画 100 回のうち、新しい絵は 1 回おき（補間の切の形）。
        for (int i = 0; i < 100; i++)
        {
            rate.Draw(i * 10, fresh: i % 2 == 0);
            Assert.Equal(0, rate.Value);
        }
        // 1000〜1990 ms: 全部が新しい絵。1000 ms の描画で前の区切りの数（50）になる。
        for (int i = 100; i < 200; i++)
        {
            rate.Draw(i * 10, fresh: true);
            Assert.Equal(50, rate.Value);
        }
        rate.Draw(2000, fresh: false);
        Assert.Equal(100, rate.Value);
    }

    // 区切りは最初の描画からの 1 秒ごとの格子で、区切りを過ぎた最初の描画で数え直す（その描画は次の区切りに入る）。描画の無い間が 1 秒を超えても、
    // 区切りは格子のまま。
    [Fact]
    public void fpsの数の区切りは最初の描画から1秒ごとの格子で区切りを過ぎた描画は次の区切りに入る()
    {
        var rate = new PictureRate();
        rate.Draw(500, fresh: true);     // 区切り [500, 1500)
        rate.Draw(900, fresh: true);
        rate.Draw(1200, fresh: false);
        rate.Draw(1600, fresh: true);    // [1500, 2500) の 1 回目。前の区切りの新しい絵は 2 回
        Assert.Equal(2, rate.Value);
        rate.Draw(2000, fresh: true);
        rate.Draw(2499, fresh: true);
        Assert.Equal(2, rate.Value);
        rate.Draw(2500, fresh: false);   // [2500, 3500)。前の区切りは 1600・2000・2499 の 3 回
        Assert.Equal(3, rate.Value);
        rate.Draw(4700, fresh: true);    // [4500, 5500)。前の数は 2500 からの 0 回
        Assert.Equal(0, rate.Value);
        rate.Draw(5499, fresh: true);
        Assert.Equal(0, rate.Value);
        rate.Draw(5500, fresh: false);
        Assert.Equal(2, rate.Value);
    }

    // F8 の状態の字: 押してから 2 秒（2000 ms）だけ出し、続けて押すと最後の状態を出し直して 2 秒。押す前は出さない。
    [Fact]
    public void F8の状態の字は押してから2秒だけ出て続けて押すと最後の状態を出し直す()
    {
        var notice = new InterpolationNotice();
        Assert.Null(notice.Text(0));
        notice.Toggled(interpolate: false, now: 5000);
        Assert.Equal("補間 切", notice.Text(5000));
        Assert.Equal("補間 切", notice.Text(6999));
        Assert.Null(notice.Text(7000));
        notice.Toggled(interpolate: true, now: 8000);
        Assert.Equal("補間 入", notice.Text(9000));
        notice.Toggled(interpolate: false, now: 9500);
        Assert.Equal("補間 切", notice.Text(10000));   // 前に押した 8000 からの 2 秒を過ぎても出す
        Assert.Equal("補間 切", notice.Text(11499));
        Assert.Null(notice.Text(11500));
    }

    // ---- 入力の列（InputQueue）

    [Fact]
    public void 入力は届いた順に溜め同じ位置の移動は足さずボタンの前に位置を足す()
    {
        var view = new StageView(2, 0, 0);
        var queue = new InputQueue();
        queue.Presence(true);
        queue.Move(view, 10, 10);          // (5, 5)
        queue.Move(view, 11.9, 11.9);      // (5, 5) と同じ → 足さない
        queue.Button(view, 11, 11, true);  // 位置は同じ → ボタンだけ
        queue.Button(view, 20, 20, false); // (10, 10) → 位置を先に足す
        queue.Activation(false);
        Assert.Equal(new HostInput[]
        {
            new PointerPresenceInput(true),
            new PointerMoveInput(5, 5),
            new PointerButtonInput(true),
            new PointerMoveInput(10, 10),
            new PointerButtonInput(false),
            new ActivationInput(false),
        }, queue.Take());
        Assert.Empty(queue.Take());
        // 取り出した後も前の位置を覚える（次のフレームでも同じ位置は足さない）。
        queue.Move(view, 21, 21);
        Assert.Empty(queue.Take());
        queue.Move(view, 22, 21);
        Assert.Equal(new HostInput[] { new PointerMoveInput(11, 10) }, queue.Take());
    }

    [Fact]
    public void キーはFlashのkeyCodeとGodotのUnicodeのcharCodeと修飾の旗で足し自動リピートも間引かない()
    {
        var queue = new InputQueue();
        static string NoClipboard() => throw new InvalidOperationException("貼り付けのキーでないのにクリップボードを読んだ");
        queue.Key("Up", true, 0, false, false, false, true, NoClipboard);
        queue.Key("Up", true, 0, false, false, false, true, NoClipboard);    // OS の自動リピート（Godot の Echo。Pressed のまま届く）
        queue.Key("Period", true, 46, true, true, true, true, NoClipboard);  // 原作が見ないキーは 0。charCode は打った字。旗は Godot のまま
        queue.Key("M", true, 109, false, false, false, true, NoClipboard);   // 入力欄へ入れる字（FlashHost.TypeIntoFocus）
        queue.Key("Up", false, 0, false, true, false, true, NoClipboard);
        Assert.Equal(new HostInput[]
        {
            new KeyInput(true, 38, 0, false, false, false),
            new KeyInput(true, 38, 0, false, false, false),
            new KeyInput(true, 0, 46, true, true, true),
            new KeyInput(true, 77, 109, false, false, false),
            new KeyInput(false, 38, 0, false, true, false),
        }, queue.Take());
        // 入力欄の編集のキー（Home・End）は Flash の keyCode。
        Assert.Equal((36u, 35u, 8u, 46u, 37u, 39u), (FlashKeys.KeyCode("Home"), FlashKeys.KeyCode("End"), FlashKeys.KeyCode("Backspace"),
            FlashKeys.KeyCode("Delete"), FlashKeys.KeyCode("Left"), FlashKeys.KeyCode("Right")));
    }

    // 段のキー（マップの表示範囲の段。plan 2026-12-03-wide-map-view §1.3）: Flash の keyCode 240 + 段 の KEY_DOWN だけを、届いた順に足す
    // （KEY_UP は足さない: 原作はほかのキーの KEY_UP で arrow_key = 0 にする。Main.as:464-516）。遊びの記録には普通の key の行で残り、
    // 台本（HeadlessScript）で同じ値に戻る。
    [Fact]
    public void 段のキーは240に段を足したkeyCodeの押しだけを足し記録にkeyの行で残る()
    {
        var queue = new InputQueue();
        static string NoClipboard() => throw new InvalidOperationException("貼り付けのキーでないのにクリップボードを読んだ");
        queue.Key("Up", true, 0, false, false, false, false, NoClipboard);
        queue.ViewLevel(3);
        queue.ViewLevel(0);
        queue.ViewLevel(2);
        var inputs = queue.Take();
        Assert.Equal(new HostInput[] { new KeyInput(true, 38), new KeyInput(true, 243), new KeyInput(true, 240), new KeyInput(true, 242) }, inputs);
        Assert.Empty(queue.Take());
        var lines = inputs.Select(input => PlayRecord.Line(7, input)).ToArray();
        Assert.Equal(new[] { "7 key 38", "7 key 243", "7 key 240", "7 key 242" }, lines);
        Assert.Equal(inputs, HeadlessScript.Parse(string.Join("\n", lines)).InputsAt(7));
    }

    // 貼り付けのキー（FlashHost.TextControlOf が Paste: Ctrl+V の押し。Shift があれば当たらない）で、貼り付け先（フォーカスのある編集できる
    // 欄）があるときだけ、OS のクリップボードを読んで、キーの前に ClipboardInput を足す（Ruffle が読むのは、編集できる欄にフォーカスがあって
    // Paste を回すときだけ: player.rs:1347-1356・edit_text.rs:1670-1699。Host は Host の値で貼り、記録の再生が同じ値で貼る: plan「実機プレイで
    // B10 まで」§3・Task 6）。
    [Fact]
    public void 貼り付けのキーは貼り付け先があればOSのクリップボードを読んでキーの前に足しほかのキーは読まない()
    {
        var queue = new InputQueue();
        int reads = 0;
        string Clipboard()
        {
            reads++;
            return "a b";
        }
        queue.Key("V", true, 0, false, true, false, true, Clipboard);
        queue.Key("V", false, 0, false, true, false, true, Clipboard);
        queue.Key("V", true, 0, false, true, true, true, Clipboard);
        queue.Key("V", true, 118, false, false, false, true, Clipboard);
        queue.Key("C", true, 0, false, true, false, true, Clipboard);
        Assert.Equal(new HostInput[]
        {
            new ClipboardInput("a b"),
            new KeyInput(true, 86, 0, false, true, false),
            new KeyInput(false, 86, 0, false, true, false),
            new KeyInput(true, 86, 0, false, true, true),
            new KeyInput(true, 86, 118),
            new KeyInput(true, 67, 0, false, true, false),
        }, queue.Take());
        Assert.Equal(1, reads);
    }

    // 貼り付け先が無ければ読まない（タイトル画面・遊びの中の Ctrl+V）。同じ Tick に溜めた列に左の押下か Tab の押しがあれば、配るときに
    // フォーカスが欄へ移りうるので読む（読んだ値も列に入るので、再生は同じ）。
    [Fact]
    public void 貼り付け先が無ければ読まず同じ列に左の押下かTabの押しがあれば読む()
    {
        var view = new StageView(2, 0, 0);
        var queue = new InputQueue();
        int reads = 0;
        string Clipboard()
        {
            reads++;
            return "x";
        }
        static string NoClipboard() => throw new InvalidOperationException("貼り付け先が無いのにクリップボードを読んだ");
        var paste = new KeyInput(true, 86, 0, false, true, false);
        queue.Key("V", true, 0, false, true, false, false, NoClipboard);
        Assert.Equal(new HostInput[] { paste }, queue.Take());
        queue.Button(view, 20, 20, false);
        queue.Key("Tab", false, 0, false, false, false, false, NoClipboard);
        queue.Key("V", true, 0, false, true, false, false, NoClipboard);              // 離しと Tab の離しは移さない
        Assert.Equal(new HostInput[] { new PointerMoveInput(10, 10), new PointerButtonInput(false), new KeyInput(false, 9), paste }, queue.Take());
        queue.Button(view, 20, 20, true);
        queue.Key("V", true, 0, false, true, false, false, Clipboard);
        Assert.Equal(new HostInput[] { new PointerButtonInput(true), new ClipboardInput("x"), paste }, queue.Take());
        queue.Key("Tab", true, 0, false, false, false, false, NoClipboard);
        queue.Key("V", true, 0, false, true, false, false, Clipboard);
        Assert.Equal(new HostInput[] { new KeyInput(true, 9), new ClipboardInput("x"), paste }, queue.Take());
        Assert.Equal(2, reads);
    }

    // ---- ホストの設定（HostSettings。設計 §6「ホストの設定」）

    [Fact]
    public void ホストの設定は無ければ既定で書いた値を読み戻す()
    {
        string path = Path.Combine(TempDirectory(), "host-settings.json");   // 無いディレクトリ
        Assert.Equal(new HostSettings { WindowScale = 2, Fullscreen = false, ViewLevel = 0, ShowFps = false, Interpolate = true }, HostSettings.Load(path));
        var settings = new HostSettings { WindowScale = 3, Fullscreen = true, ViewLevel = 2, ShowFps = true, Interpolate = false };
        settings.Save(path);
        Assert.Equal(settings, HostSettings.Load(path));
        // 書き直すと前の値が残らない。
        new HostSettings { WindowScale = 1 }.Save(path);
        Assert.Equal(new HostSettings { WindowScale = 1 }, HostSettings.Load(path));
    }

    // 手で書き換えたファイルの範囲の外の値: 窓の倍率は 1 以上、段は 0〜3 へ寄せる。書いていない項目は既定（補間は入）。
    [Theory]
    [InlineData("""{"WindowScale":0,"ViewLevel":9}""", 1, 3, true)]
    [InlineData("""{"WindowScale":-2,"ViewLevel":-1}""", 1, 0, true)]
    [InlineData("""{"ViewLevel":3}""", 2, 3, true)]
    [InlineData("""{}""", 2, 0, true)]
    [InlineData("""{"Interpolate":false}""", 2, 0, false)]
    public void ホストの設定は範囲の外の値を寄せ書いていない項目は既定にする(string json, int windowScale, int viewLevel, bool interpolate)
    {
        string directory = TempDirectory();
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "host-settings.json");
        File.WriteAllText(path, json);
        Assert.Equal(new HostSettings { WindowScale = windowScale, ViewLevel = viewLevel, Interpolate = interpolate }, HostSettings.Load(path));
    }

    // ---- 遊びの記録（PlayRecord。plan「実機プレイで B10 まで」§3）

    private static string TempDirectory() => Path.Combine(Path.GetTempPath(), "opencode", "as3t-record-" + Guid.NewGuid().ToString("N"));

    // 書き手が閉じる前に読む（フレームごとに書き出してあれば、強制終了でも残る）。
    private static string ReadWhileOpen(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }

    public static TheoryData<HostInput, string> RecordedInputs => new()
    {
        { new PointerMoveInput(10, 20), "7 move 10 20" },
        { new PointerMoveInput(-1, 480), "7 move -1 480" },   // ステージの外も寄せない（InputQueue）
        { new PointerButtonInput(true), "7 down" },
        { new PointerButtonInput(false), "7 up" },
        { new PointerPresenceInput(true), "7 enter" },
        { new PointerPresenceInput(false), "7 leave" },
        { new ActivationInput(true), "7 activate" },
        { new ActivationInput(false), "7 deactivate" },
        { new KeyInput(true, 38), "7 key 38" },
        { new KeyInput(false, 38), "7 keyup 38" },
        { new KeyInput(true, 18, 0, true, false, false), "7 key 18 alt" },
        { new KeyInput(false, 17, 0, false, true, false), "7 keyup 17 ctrl" },
        { new KeyInput(true, 0, 0, true, true, true), "7 key 0 alt ctrl shift" },
        { new KeyInput(false, 65, 97, false, false, true), "7 keyup 65 97 shift" },
        { new ClipboardInput("a b#c\r\nか%"), "7 clipboard a%20b%23c%0D%0A%E3%81%8B%25" },   // 空白・#・改行・かなも 1 語に
        { new ClipboardInput(""), "7 clipboard" },
    };

    [Theory]
    [MemberData(nameof(RecordedInputs))]
    public void 入力は台本の1行に書きHeadlessScriptで同じ値に戻る(HostInput input, string line)
    {
        Assert.Equal(line, PlayRecord.Line(7, input));
        Assert.Equal(new[] { input }, HeadlessScript.Parse(line).InputsAt(7));
    }

    [Fact]
    public void 記録は起動のときの保存の写しと入力の列とログを書き終わりにendを足す()
    {
        string root = TempDirectory();
        string save = Path.Combine(root, "save");
        string directory = Path.Combine(root, "rec");
        try
        {
            Directory.CreateDirectory(save);
            File.WriteAllText(Path.Combine(save, "_InishieCloneSaveData.json"), "{\"v\":1}");
            File.WriteAllText(Path.Combine(save, "InishieCloneSaveData.json"), "{\"v\":2}");
            using (var record = PlayRecord.Start(directory, save, 7, 1764633600123))
            {
                File.WriteAllText(Path.Combine(save, "_InishieCloneSaveData.json"), "{\"v\":3}");   // 起動の後の保存は写しに入らない
                record.Frame(1, []);
                record.Frame(2, [new PointerMoveInput(10, 20), new PointerButtonInput(true)]);
                record.Log("[起動] ログの行");
                record.Frame(5, [new KeyInput(true, 18, 0, true, false, false)]);
                Assert.Equal(new[] { "2 move 10 20", "2 down", "5 key 18 alt" }, ReadWhileOpen(Path.Combine(directory, "inputs.txt")).Split(Environment.NewLine).Where(line => line.Length > 0 && !line.StartsWith('#')));
                Assert.Equal("[起動] ログの行" + Environment.NewLine, ReadWhileOpen(Path.Combine(directory, "log.txt")));
                record.End(6);
                Assert.EndsWith("end 6" + Environment.NewLine, ReadWhileOpen(Path.Combine(directory, "inputs.txt")));
            }
            Assert.Equal(new[] { "InishieCloneSaveData.json", "_InishieCloneSaveData.json" },
                Directory.GetFiles(Path.Combine(directory, "save-start")).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal));
            Assert.Equal("{\"v\":1}", File.ReadAllText(Path.Combine(directory, "save-start", "_InishieCloneSaveData.json")));
            Assert.Equal("{\"v\":2}", File.ReadAllText(Path.Combine(directory, "save-start", "InishieCloneSaveData.json")));

            // 先頭のコメントに種・起動の時刻（今の時刻の口）・保存の場所、再生の行に --start-time。全体が Host/Run の台本として読める。
            string text = File.ReadAllText(Path.Combine(directory, "inputs.txt"));
            string header = text.Split(Environment.NewLine)[0];
            Assert.StartsWith("#", header);
            Assert.Contains("種 7", header);
            Assert.Contains("起動の時刻 1764633600123", header);
            Assert.Contains(Path.GetFullPath(save), header);
            Assert.Contains("--seed 7 --start-time 1764633600123", text.Split(Environment.NewLine)[1]);
            var script = HeadlessScript.Parse(text);
            Assert.Equal(6, script.EndFrame);
            Assert.Empty(script.InputsAt(1));
            Assert.Equal(new HostInput[] { new PointerMoveInput(10, 20), new PointerButtonInput(true) }, script.InputsAt(2));
            Assert.Equal(new HostInput[] { new KeyInput(true, 18, 0, true, false, false) }, script.InputsAt(5));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void 保存の場所が空か無ければ写しは空のディレクトリで保存の場所は作らない()
    {
        string root = TempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "empty"));
            using (PlayRecord.Start(Path.Combine(root, "rec-1"), Path.Combine(root, "empty"), 1, 0)) { }
            Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(root, "rec-1", "save-start")));
            using (PlayRecord.Start(Path.Combine(root, "rec-2"), Path.Combine(root, "missing"), 1, 0)) { }
            Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(root, "rec-2", "save-start")));
            Assert.False(Directory.Exists(Path.Combine(root, "missing")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    // ---- 画面への出し方

    [Fact]
    public void 不透明な合成の画素はそのままRgba8へ並べる()
    {
        var rgba = new byte[8];
        StageOutput.ToRgba8([0xFF223344, 0xFF0000FF], rgba);
        Assert.Equal(new byte[] { 0x22, 0x33, 0x44, 0xFF, 0x00, 0x00, 0xFF, 0xFF }, rgba);
    }

    // 広い絵の画面の層（乗算済み ARGB）は、乗算済みの値のまま並べる（HostMain が乗算済みの α の重ね方で世界の層の上へ出す: 上 + 下 × (1 − α)）。
    // 半透明（α 0x80・色は α 以下）・不透明・描いていない画素（全部 0）。
    [Fact]
    public void 画面の層の乗算済みの画素は値を変えずにRgba8へ並べる()
    {
        var rgba = new byte[12];
        StageOutput.ToRgba8([0x80402010, 0xFFFF8000, 0x00000000], rgba);
        Assert.Equal(new byte[] { 0x40, 0x20, 0x10, 0x80, 0xFF, 0x80, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00 }, rgba);
    }

    // ベクトルの幅（Vector<uint>.Count 語。機械で変わる）ずつの部分と、残りの 1 語ずつの部分をまたぐ長さ（0 語から幅の 2 倍 + 3 語まで）。
    // 決まった種の乱数の語で、各画素の 4 バイトが (p >> 16, p >> 8, p, p >> 24) の下位 8 bit。
    [Fact]
    public void ベクトルの幅をまたぐ長さでも画素を値を変えずにRgba8へ並べる()
    {
        var random = new Random(20261206);
        for (int length = 0; length <= System.Numerics.Vector<uint>.Count * 2 + 3; length++)
        {
            var argb = new uint[length];
            for (int i = 0; i < length; i++) argb[i] = (uint)random.NextInt64(1L << 32);
            var expected = new byte[length * 4];
            for (int i = 0; i < length; i++)
            {
                expected[i * 4] = (byte)(argb[i] >> 16);
                expected[i * 4 + 1] = (byte)(argb[i] >> 8);
                expected[i * 4 + 2] = (byte)argb[i];
                expected[i * 4 + 3] = (byte)(argb[i] >> 24);
            }
            var rgba = new byte[length * 4];
            StageOutput.ToRgba8(argb, rgba);
            Assert.Equal(expected, rgba);
        }
    }

    [Fact]
    public void 文字の色とフォントと改行()
    {
        Assert.Equal(0x0000FFFFu, StageOutput.ToRgba(0xFF0000FF));
        Assert.Equal(0x12345678u, StageOutput.ToRgba(0x78123456));
        Assert.Equal("MS Gothic", StageOutput.FontName(6));
        Assert.Throws<NotSupportedException>(() => StageOutput.FontName(7));
        // AS3 が作った欄の書式の font（CodeWindow.as:98 ほか。全角の空白）。
        Assert.Equal("MS Gothic", StageOutput.DeviceFontName("ＭＳ　ゴシック"));
        Assert.Throws<NotSupportedException>(() => StageOutput.DeviceFontName("Arial"));
        // 改行は Ruffle の配置と同じく \n・\r の 1 文字ずつで段落を切る（\r\n は改行 2 つ。Ruffle f442d833 core/src/html/layout.rs:160-175。
        // AVM2 の text の書込みは文字を変えない: core/src/avm2/globals/flash/text/text_field.rs:553-570）。
        Assert.Equal("a\nb\n\nc\n", StageOutput.Lines("a\rb\r\nc\n"));
    }

    // 文字の置き場は枠の内側の余白 2 px を除く: 原点は枠の左上 + 2、幅は枠の幅 − 4（Ruffle f442d833 core/src/display_object/edit_text.rs
    // :782-783・:874-887）。
    [Fact]
    public void 文字の置き場は枠の左上に2を足し幅から4を引く()
    {
        Assert.Equal((12.0, 22.5, 96.0), StageOutput.TextBox(new ComposedText(10, 20.5, 100, 30, "1", 6, 12, 0xFF0000FF, 0, 0, false, false)));
    }

    // キャレットの点滅（Ruffle f442d833 edit_text.rs:3293・:3376-3384: 周期 1000 ms の前半は見せ、後半は隠す）。
    [Fact]
    public void キャレットは変わった時から1000msの周期の前半だけ見せる()
    {
        Assert.Equal(new[] { true, true, false, false, true }, new long[] { 0, 499, 500, 999, 1000 }.Select(StageOutput.CaretVisible));
    }

    [Fact]
    public void カーソルはautoが矢印でbuttonが手()
    {
        Assert.Equal("Arrow", StageOutput.CursorShape(MouseCursor.AUTO));
        Assert.Equal("PointingHand", StageOutput.CursorShape(MouseCursor.BUTTON));
        Assert.Throws<ArgumentException>(() => StageOutput.CursorShape("hand"));
    }

    // ---- 判定ログ

    private sealed class Main(FlashEnvironment environment) : MovieClip(environment);
    private sealed class TitleScreen(FlashEnvironment environment) : Sprite(environment);
    private sealed class PlayScreen(FlashEnvironment environment) : Sprite(environment);

    [Fact]
    public void 表示リストの上の2段と画面の型()
    {
        var environment = new FlashEnvironment();
        var stage = environment.Stage;
        Assert.Equal("", StageReport.Summary(stage));
        Assert.Equal("なし", StageReport.Screen(stage));
        var main = new Main(environment);
        stage.addChild(main);
        Assert.Equal("Main", StageReport.Summary(stage));
        Assert.Equal("なし", StageReport.Screen(stage));
        var title = new TitleScreen(environment);
        title.addChild(new Bitmap(environment));
        main.addChild(new Bitmap(environment));
        main.addChild(title);
        Assert.Equal("Main[Bitmap, TitleScreen]", StageReport.Summary(stage));
        Assert.Equal("TitleScreen", StageReport.Screen(stage));
        main.addChildAt(new PlayScreen(environment), 0);
        Assert.Equal("Main[PlayScreen, Bitmap, TitleScreen]", StageReport.Summary(stage));
        Assert.Equal("TitleScreen", StageReport.Screen(stage));
        main.removeChild(title);
        Assert.Equal("PlayScreen", StageReport.Screen(stage));
    }

    [Fact]
    public void 止まった所はHostのヘッドレスの実行と同じ形で書く()
    {
        var stop = new HostStop(13, "Runtime の未実装（AsNotImplementedException）", "for-in", ["AccessClass.as:360（AccessClass.newFirstLCFunc）"], ["AsOps.ForInKeys"], new Exception());
        Assert.Equal(new[]
        {
            "[止] F13 Runtime の未実装（AsNotImplementedException）: for-in",
            "      原作の位置（内→外）: AccessClass.as:360（AccessClass.newFirstLCFunc）",
            "      Runtime の位置: AsOps.ForInKeys",
        }, StageReport.StopLines(stop));
    }
}
