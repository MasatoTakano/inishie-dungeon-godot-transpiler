using System.Diagnostics;
using System.Reflection;
using System.Text;
using As3Transpiler.Host;
using As3Transpiler.Runtime;
using As3Transpiler.Translation;
using InishieDungeon.Map;
using Xunit;

namespace As3Transpiler.Tests;

// 入力の差分の一覧（tools/As3Transpiler/source-fixes.txt。Godot での起動の設計 §5）を当てた生成物の意味を、1 か所ずつ確かめる。
// 原作の一覧を、原作の入力（ffdec_export/script/scripts）の写しへ差分の道具（source_fixes.py apply）で当て、当てた関数（原作の行のまま）を
// 小さいクラス（関数が読むフィールドと、相手の代わりの記録係）へ入れて、fresh に解析 → 生成 → 実コンパイル → 実行する。
// 期待値は、一覧の根拠の p-code の命令から手で計算した値。FFDec の文のままなら違う値になる（段1 plan §6 の Task 5 の未決 6 の影響の表。
// 値は括弧の中）。意図差分は、初期化の後の quest（AccessClass.as:439。期待値は当てた原作の行から）と、アカウントの疑似サーバ（AccessClass.as
// :368・:396-397・:1184-1185。plan 2026-12-02-as3-transpiler-play-b10 の決定 P4・§4 の Task 5。要求ごとの保存〔mso〕と応答〔accessEnd へ
// 渡す値〕を表の値と比べる）と、マップの表示範囲の段のキー（Main.as:81・:458。plan 2026-12-03-wide-map-view の W4・§1.3）と、マウスの切り替え
// （PlayScreen.as・PlayerChara.as:149・ThrowItem.as:87-93。同 plan §1.4）と、層の印（PlayScreen.as・FadeIn.as:27・DeadEffect.as。同 plan §1.5・§1.6、
// plan 2026-12-05-server-release-wide-fixes §3.1）と、HUD へ飛ぶ効果（MagicKompas.as・BagGet.as の :13-14・:36 と PlayScreen.as:211 の viewUi。
// 同 plan §3.2。置き場の原作のクラスを当てて生成し、始点を Host の ViewRange の式と、画面の絵への描画を描画の記録の口で比べる）と、ドラッグ中の
// 品の絵と床の品の乗せた絵・白枠（LocateItemSlot.as:180・:188・:195・:200-201・:205 と PlayScreen.as:2106。同 plan §3.3・E7。品の絵の位置を Host の
// ViewRange の式と、印の順を当てた行で比べる）と、
// うしの会話（Cow.as:305。plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 3）と、ザイーガの品（AccessClass.as:777-778。同 plan §6 の Task 4）と、
// リプレイのログ（AccessClass.as:378・:393・:1089・:1182・:1214・:1216・:1405・:1440。plan 2026-12-05-original-replay §1.2 の 1〜6。要求ごとの InishieReplayLog・mso・log_id・応答を
// 表の値と比べる）と、小さい地図のユニークの品の色（MapIcon.as:26・:45・:149・:214・:220。plan 2026-12-05-minimap-unique-color の U1〜U4。
// 乗せた F の品の点の fillRect の矩形・順・色を、原作の行と置き場の色の表と plan U3 の色と比べる）と、原作のリプレイの段の字（RePlay.as:17・
// :68・:147・:240 と Main.as:458 の再生中。plan 2026-12-05-original-replay §1.4。記録したログの形と、再生の段・原作の字との当たり）と、
// milkyway の種と時刻（AccessClass.as:1009。plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 5。要求ごとの mso と応答）と、墓の文（AccessClass.as
// :393・:1000・:1071・:1089。plan 2026-12-05-grave-text §1.2・§1.3。死亡の要求ごとの文・番号・graveload と graveload2 の応答。敵・NPC・階の
// 名前と死因の語は、置き場の原作の表のクラスの生成物と data/inishieFirst.xml から読む）と、Twitter のボタンを出さないこと（GraveWindow.as:230・
// MesDialog.as:344。plan 2026-12-05-no-twitter の T1・§1.2。ボタンは置き場の原作のクラスの生成物）と、タイトルを外す前のコードの窓の片付け
// （TitleScreen.as:2740。plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 7。窓の closeSet は置き場の原作の関数）と、ひみつのコードと贈り物
// （AccessClass.as:796・:1158-1164・:1168・:1174-1175・:1706 と GiftLog.as:66。plan 2026-12-05-server-release-wide-fixes §1.1。要求ごとの mso・応答・
// コードの窓と、窓の行の日時と残りの日数。時刻は時計の口で決める。正しいコードと品は置き場の原作の setCode から読む）と、練習とチャレンジの
// ログ（AccessClass.as:393・:449。同 plan §1.2。要求ごとの mso・応答・InishieReplayLog と、loadlog の応答を置き場の原作の PlayData の読み方で
// 読んだ値）と、街のログ（AccessClass.as:779・:1089・:1182・:1440 と PlayScreen.as:8・:616・:677・:704。同 plan §1.3。ザイーガの品の列と
// loadlog・graveload の zitem、当てた PlayScreen.mapLoad が mapload を送らずに作り直すときの写しの中身）と、オンラインの経路（Main.as:27・:252 と
// AccessClass.as:41・:333。plan 2026-12-06-online-server-phase0 §1.3。偽の通信の口で、送る要求・応答の受け手・時間切れの送り直しと、server_url が
// 空なら今の疑似サーバのまま）をここで確かめる。
// BGM の意図差分（Sounds.as）は SoundGenerationTests（当てた文の形は tests/test_source_fixes.py）。
[Collection(FrontendCollection.Name)]
public sealed class SourceFixTests
{
    private static readonly string[] Files =
        { "Chara.as", "FontClass.as", "KrakenParts.as", "PlayScreen.as", "PutLightningSC.as", "PutMeteorSC.as", "StrongHold.as", "Summon.as", "EndingImage.as",
          "AccessClass.as", "Main.as", "PlayerChara.as", "ThrowItem.as", "FadeIn.as", "Cow.as", "MTrandom.as", "MapIcon.as", "RePlay.as",
          "CharaData.as", "CharaDatas.as", "FloorName.as", "DyingMessage.as", "GraveWindow.as", "MesDialog.as", "TwitterButton.as", "Effect.as",
          "TitleScreen.as", "CodeWindow.as", "GiftLog.as", "PlayData.as", "DataClass.as", "PartyData.as", "CharaPlayData.as", "DeadEffect.as",
          "MagicKompas.as", "BagGet.as", "LocateItemSlot.as" };

    // 一覧を当てた原作のファイル（ファイル名 → 行）。
    private static readonly Lazy<IReadOnlyDictionary<string, string[]>> Patched = new(() =>
    {
        var output = Path.Combine(Path.GetTempPath(), "opencode", "as3-source-fix-tests", Guid.NewGuid().ToString("N"));
        var start = new ProcessStartInfo("py") { WorkingDirectory = GenerationTests.Root, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in new[] { "tools/As3Transpiler/source_fixes.py", "apply", "--fixes", "tools/As3Transpiler/source-fixes.txt",
                     "--source-dir", "ffdec_export/script/scripts", "--output", output }.Concat(Files))
            start.ArgumentList.Add(argument);
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        start.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException("差分を当てられません:\n" + stdout.Result + stderr.Result);
        return Files.ToDictionary(name => name, name => File.ReadAllText(Path.Combine(output, name)).Split('\n'), StringComparer.Ordinal);
    });

    // 当てたファイルの関数（見出しの行から、同じ字下げの閉じ括弧まで）。
    private static string Function(string file, string header)
    {
        var lines = Patched.Value[file];
        int first = Array.FindIndex(lines, line => line.TrimStart().StartsWith(header, StringComparison.Ordinal));
        if (first < 0) throw new InvalidOperationException($"{file} に {header} がありません。");
        var close = lines[first][..(lines[first].Length - lines[first].TrimStart().Length)] + "}";
        int last = Array.FindIndex(lines, first, line => line.TrimEnd('\r') == close);
        return string.Join("\n", lines[first..(last + 1)]);
    }

    // 当てたファイルの行（1 から。両端を含む）。
    private static string Lines(string file, int from, int to) => string.Join("\n", Patched.Value[file][(from - 1)..to]);

    private static IReadOnlyDictionary<string, string> Sources() => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // ---- 相手の代わり（記録係） ----
        ["RandProbe.as"] = """
            package
            {
               public class RandProbe
               {
                  public var calls:int = 0;

                  public function nextInt(param1:int) : int
                  {
                     this.calls++;
                     return 0;
                  }
               }
            }
            """,
        ["MathProbe.as"] = """
            package
            {
               public class MathProbe
               {
                  public var angles:Array;

                  public function MathProbe()
                  {
                     this.angles = [];
                  }

                  public function cos(param1:int) : Number
                  {
                     this.angles.push(param1);
                     return 0;
                  }

                  public function sin(param1:int) : Number
                  {
                     return 0;
                  }
               }
            }
            """,
        ["SoundProbe.as"] = """
            package
            {
               public class SoundProbe
               {
                  public var delays:Array;

                  public function SoundProbe()
                  {
                     this.delays = [];
                  }

                  public function sndDelayPlay(param1:int, param2:int) : void
                  {
                     this.delays.push(param2);
                  }
               }
            }
            """,
        ["MapProbe.as"] = """
            package
            {
               import flash.display.BitmapData;

               public class MapProbe
               {
                  public var floor_img:BitmapData;

                  public function MapProbe()
                  {
                     this.floor_img = new BitmapData(54,54,false,0);
                  }
               }
            }
            """,
        ["CellProbe.as"] = """
            package
            {
               public class CellProbe
               {
                  public var free:Boolean;
                  public var calls:int = 0;
                  public var blockType:int = 0;

                  public function CellProbe(param1:Boolean)
                  {
                     this.free = param1;
                  }

                  public function wallCheck(param1:int) : Boolean
                  {
                     this.calls++;
                     return !this.free;
                  }

                  public function putCheck(param1:int) : Boolean
                  {
                     this.calls++;
                     return this.free;
                  }
               }
            }
            """,
        // 54×54 の升（全部が空きか、全部が塞がり）と、壁・置き場の確かめの回数の合計。
        ["GridProbe.as"] = """
            package
            {
               public class GridProbe
               {
                  public var rows:Array;

                  public function GridProbe(param1:Boolean)
                  {
                     var _loc2_:int = 0;
                     var _loc3_:int = 0;
                     var _loc4_:Array = null;
                     this.rows = [];
                     while(_loc2_ < 54)
                     {
                        _loc4_ = [];
                        _loc3_ = 0;
                        while(_loc3_ < 54)
                        {
                           _loc4_.push(new CellProbe(param1));
                           _loc3_++;
                        }
                        this.rows.push(_loc4_);
                        _loc2_++;
                     }
                  }

                  public function calls() : int
                  {
                     var _loc1_:int = 0;
                     var _loc2_:int = 0;
                     var _loc3_:int = 0;
                     while(_loc2_ < 54)
                     {
                        _loc3_ = 0;
                        while(_loc3_ < 54)
                        {
                           _loc1_ += this.rows[_loc2_][_loc3_].calls;
                           _loc3_++;
                        }
                        _loc2_++;
                     }
                     return _loc1_;
                  }
               }
            }
            """,
        // PlayScreen の代わり（敵の配置の表・乱数・角度の表・床の画像・音・弾と効果の表）。
        ["ParentProbe.as"] = """
            package
            {
               public class ParentProbe
               {
                  public var emap:Array;
                  public var MTrand:RandProbe;
                  public var myMath:MathProbe;
                  public var myMap:MapProbe;
                  public var snds:SoundProbe;
                  public var bullets:Array;
                  public var effects:Array;

                  public function ParentProbe()
                  {
                     var _loc1_:int = 0;
                     var _loc2_:int = 0;
                     var _loc3_:Array = null;
                     this.emap = [];
                     while(_loc1_ < 54)
                     {
                        _loc3_ = [];
                        _loc2_ = 0;
                        while(_loc2_ < 54)
                        {
                           _loc3_.push(-1);
                           _loc2_++;
                        }
                        this.emap.push(_loc3_);
                        _loc1_++;
                     }
                     this.MTrand = new RandProbe();
                     this.myMath = new MathProbe();
                     this.myMap = new MapProbe();
                     this.snds = new SoundProbe();
                     this.bullets = [];
                     this.effects = [];
                  }

                  public function bulletNo() : int
                  {
                     return this.bullets.length;
                  }

                  public function effectNo() : int
                  {
                     return this.effects.length;
                  }

                  public function getBullets() : Array
                  {
                     return this.bullets;
                  }

                  public function getEffects() : Array
                  {
                     return this.effects;
                  }
               }
            }
            """,
        ["LegProbe.as"] = """
            package
            {
               public class LegProbe
               {
                  public var x:Number = 0;
                  public var y:Number = 0;
                  public var xx:int;
                  public var yy:int;
               }
            }
            """,
        ["StatProbe.as"] = """
            package
            {
               public class StatProbe
               {
                  public var REFLECT:int;
                  public var REFLECTbase:int;
                  public var HP:int;

                  public function StatProbe(param1:int, param2:int, param3:int)
                  {
                     this.REFLECT = param1;
                     this.REFLECTbase = param2;
                     this.HP = param3;
                  }
               }
            }
            """,
        ["OpProbe.as"] = """
            package
            {
               public class OpProbe
               {
                  public var DRAIN:int;
               }
            }
            """,
        ["ShotProbe.as"] = """
            package
            {
               public class ShotProbe
               {
                  public var OP:OpProbe;

                  public function ShotProbe(param1:int)
                  {
                     this.OP = new OpProbe();
                     this.OP.DRAIN = param1;
                  }
               }
            }
            """,
        ["UserProbe.as"] = """
            package
            {
               public class UserProbe
               {
                  public var xx:int = 100;
                  public var yy:int = 100;
                  public var rect_width:int = 24;
                  public var rect_height:int = 24;
                  public var move_mode:int = 0;
               }
            }
            """,
        ["Lightning.as"] = """
            package
            {
               public class Lightning
               {
                  public function Lightning(param1:*, param2:*, param3:int, param4:int, param5:int, param6:*)
                  {
                  }
               }
            }
            """,
        ["Meteor.as"] = """
            package
            {
               public class Meteor
               {
                  public function Meteor(param1:*, param2:*, param3:int, param4:int, param5:int, param6:*)
                  {
                  }
               }
            }
            """,
        ["ScrollEffect.as"] = """
            package
            {
               public class ScrollEffect
               {
                  public function ScrollEffect(param1:*, param2:int, param3:int, param4:String)
                  {
                  }
               }
            }
            """,
        // ActionPut・Chara の上書きされるメソッドの代わり（override の相手）。
        ["PutBase.as"] = """
            package
            {
               public class PutBase
               {
                  public var myparent:*;
                  public var user:*;
                  public var weaponInfo:*;
                  public var bullets:*;
                  public var effects:*;

                  public function put() : Boolean
                  {
                     return false;
                  }
               }
            }
            """,
        ["HoldBase.as"] = """
            package
            {
               public class HoldBase
               {
                  public function setCheck() : Boolean
                  {
                     return false;
                  }
               }
            }
            """,

        // ---- 当てた関数を入れたクラス ----
        // Chara.as:938-939（wallEscape。Chara の欄の型のまま）。
        ["WallProbe.as"] = $$"""
            package
            {
               public class WallProbe
               {
                  public var rect_width:int = 24;
                  public var rect_height:int = 24;
                  public var die_flag:Boolean = false;
                  public var move_category:int = 1;
                  public var xx:int;
                  public var yy:int;
                  public var mx:int;
                  public var my:int;
                  public var x:Number = 0;
                  public var y:Number = 0;
                  public var myparent:*;
                  public var map:Array;
                  public var grid:GridProbe;

                  public function WallProbe(param1:Boolean)
                  {
                     this.myparent = new ParentProbe();
                     this.grid = new GridProbe(param1);
                     this.map = this.grid.rows;
                     this.mx = 10;
                     this.my = 10;
                  }

                  public function run() : void
                  {
                     this.wallEscape();
                  }

            {{Function("Chara.as", "protected function wallEscape()")}}
               }
            }
            """,
        // StrongHold.as:183-184（setCheck）。
        ["HoldProbe.as"] = $$"""
            package
            {
               public class HoldProbe extends HoldBase
               {
                  public var rect_width:int = 24;
                  public var rect_height:int = 24;
                  public var move_category:int = 1;
                  public var mx:int = 10;
                  public var my:int = 10;
                  public var map:Array;
                  public var grid:GridProbe;

                  public function HoldProbe(param1:Boolean)
                  {
                     super();
                     this.grid = new GridProbe(param1);
                     this.map = this.grid.rows;
                  }

            {{Function("StrongHold.as", "override public function setCheck()")}}
               }
            }
            """,
        // FontClass.as:158-159（TextBmp）。行 0 の文字 "AB" の幅は 12・10。
        ["FontProbe.as"] = $$"""
            package
            {
               import flash.display.*;
               import flash.geom.*;

               public class FontProbe
               {
                  public var image:BitmapData;
                  public var fonts:*;
                  public var word:*;
                  public var ypos:*;
                  public var xp:*;

                  public function FontProbe()
                  {
                     this.fonts = [new BitmapData(40,20,true,0)];
                     this.word = ["AB","","","","","","","","","","","","",""];
                     this.ypos = [0,0,0,0,0,0,0,0,0,0,0,0,0,0];
                     this.xp = [[12,10],[],[],[],[],[],[],[],[],[],[],[],[],[]];
                  }

            {{Function("FontClass.as", "public function TextBmp(")}}
               }
            }
            """,
        // KrakenParts.as:827-828（handMove2）。足 3〜11 は count 以上で、角度を ±45 ずつ回す。
        ["KrakenProbe.as"] = $$"""
            package
            {
               public class KrakenProbe
               {
                  public var legs:Array;
                  public var trad:Number = 1;
                  public var trot:Number = 300;
                  public var base_rot:int = 0;
                  public var count:int = 0;
                  public var bx:Number = 0;
                  public var by:Number = 0;
                  public var myparent:*;

                  public function KrakenProbe(param1:int)
                  {
                     var _loc2_:int = 0;
                     this.base_rot = param1;
                     this.myparent = new ParentProbe();
                     this.legs = [];
                     while(_loc2_ < 12)
                     {
                        this.legs.push(new LegProbe());
                        _loc2_++;
                     }
                  }

                  public function run() : void
                  {
                     this.handMove2();
                  }

            {{Function("KrakenParts.as", "private function handMove2()")}}
               }
            }
            """,
        // PlayScreen.as:3603-3604（damageSet の反射の率。:3594 の宣言から）。
        ["ReflectProbe.as"] = $$"""
            package
            {
               public class ReflectProbe
               {
                  public function reflect(param1:StatProbe, _loc10_:StatProbe) : Array
                  {
            {{Lines("PlayScreen.as", 3594, 3594)}}
            {{Lines("PlayScreen.as", 3603, 3604)}}
                     {
                        return [true,_loc23_];
                     }
                     return [false,_loc23_];
                  }
               }
            }
            """,
        // PlayScreen.as:3703-3704（damageSet の吸収の量。:3698-3702 の量から）。
        ["DrainProbe.as"] = $$"""
            package
            {
               public class DrainProbe
               {
                  public function drain(_loc3_:int, param1:StatProbe, param2:ShotProbe) : Array
                  {
                     var _loc42_:Number = NaN;
            {{Lines("PlayScreen.as", 3698, 3704)}}
                     {
                        return [true,_loc42_];
                     }
                     return [false,_loc42_];
                  }
               }
            }
            """,
        // PlayScreen.as:4702-4705・:4758-4761（goldGet・goldGet2 の桁の分解）。
        ["GoldProbe.as"] = $$"""
            package
            {
               public class GoldProbe
               {
                  public var snds:SoundProbe;
                  public var quest_point:Array;

                  public function GoldProbe()
                  {
                     this.snds = new SoundProbe();
                     this.quest_point = [];
                     this.quest_point[27] = 0;
                  }

            {{Function("PlayScreen.as", "public function goldGet(")}}

            {{Function("PlayScreen.as", "public function goldGet2(")}}
               }
            }
            """,
        // Summon.as:325-326（setCheck の探す広さ）。
        ["SummonProbe.as"] = $$"""
            package
            {
               public class SummonProbe
               {
                  public var sum_width:int = 24;
                  public var sum_height:int = 24;
                  public var move_category:int = 7;
                  public var mx:int = 10;
                  public var my:int = 10;
                  public var count:int = 5;
                  public var myparent:*;
                  public var map:*;
                  public var grid:GridProbe;

                  public function SummonProbe(param1:Boolean)
                  {
                     this.myparent = new ParentProbe();
                     this.grid = new GridProbe(param1);
                     this.map = this.grid.rows;
                  }

                  public function run() : void
                  {
                     this.setCheck();
                  }

            {{Function("Summon.as", "private function setCheck()")}}
               }
            }
            """,
        // EndingImage.as:953-955（sepiaTone の _loc5_〜_loc7_ の型）。
        ["SepiaProbe.as"] = $$"""
            package
            {
               import flash.display.BitmapData;

               public class SepiaProbe
               {
                  public function run(param1:BitmapData) : BitmapData
                  {
                     return this.sepiaTone(param1);
                  }

            {{Function("EndingImage.as", "private function sepiaTone(")}}
               }
            }
            """,
        // PutLightningSC.as:41-42・PutMeteorSC.as:41-42（put の角度）。
        ["LightningProbe.as"] = $$"""
            package
            {
               public class LightningProbe extends PutBase
               {
                  public function LightningProbe()
                  {
                     super();
                     this.myparent = new ParentProbe();
                     this.user = new UserProbe();
                  }

            {{Function("PutLightningSC.as", "override public function put()")}}
               }
            }
            """,
        ["MeteorProbe.as"] = $$"""
            package
            {
               public class MeteorProbe extends PutBase
               {
                  public function MeteorProbe()
                  {
                     super();
                     this.myparent = new ParentProbe();
                     this.user = new UserProbe();
                  }

            {{Function("PutMeteorSC.as", "override public function put()")}}
               }
            }
            """,
        // PlayScreen.as:2207-2226（mainFunc の while(true) の、繰り返しの後の文と kaidan_flag の break の後の文）。繰り返しの本体
        // （:1286-2206）は、数えて p を進めて continue する形に置き換える。画像の代わりは 3 回目の unlock で null の受け手の TypeError #1009 になる（FFDec の文の
        // まま〔本体の終わりから繰り返しへ戻る〕だと止まらないので）。
        ["ImageProbe.as"] = """
            package
            {
               public class ImageProbe
               {
                  public var unlocks:int = 0;
                  public var none:ImageProbe = null;

                  public function unlock() : void
                  {
                     this.unlocks++;
                     if(this.unlocks > 2)
                     {
                        this.none.unlock();
                     }
                  }
               }
            }
            """,
        ["RePlayProbe.as"] = """
            package
            {
               public class RePlayProbe
               {
                  public var views:int = 0;

                  public function rePlayView() : Boolean
                  {
                     this.views++;
                     return true;
                  }
               }
            }
            """,
        ["LoopProbe.as"] = $$"""
            package
            {
               import flash.ui.Mouse;
               import flash.ui.MouseCursor;

               public class LoopProbe
               {
                  public var Main:*;
                  public var img:ImageProbe;
                  public var myRePlay:RePlayProbe;
                  public var over_flag:Boolean;
                  public var replay_flag:Boolean = false;
                  public var kaidan_flag:Boolean = false;
                  public var steps:int = 0;

                  public function LoopProbe(param1:Boolean)
                  {
                     this.Main = new Object();
                     this.Main.out_flag = true;
                     this.img = new ImageProbe();
                     this.myRePlay = new RePlayProbe();
                     this.replay_flag = param1;
                     this.kaidan_flag = true;
                  }

                  public function run(param1:int) : void
                  {
                     var pmax:int = param1;
                     var p:int = 0;
                     while(true)
                     {
                        if(p < pmax)
                        {
                           this.steps++;
                           p++;
                           continue;
                        }
            {{Lines("PlayScreen.as", 2207, 2226)}}
                  }
               }
            }
            """,
        // AccessClass.as:439-442（疑似サーバの gamestart の quest の初期値）。main は * 型なので、mso.data の代わりは Object。
        ["QuestProbe.as"] = $$"""
            package
            {
               public class QuestProbe
               {
                  public var main:*;

                  public function QuestProbe()
                  {
                     this.main = new Object();
                     this.main.mso = new Object();
                     this.main.mso.data = new Object();
                  }

                  public function gamestart() : *
                  {
            {{Lines("AccessClass.as", 439, 442)}}
                     return this.main.mso.data.quest;
                  }
               }
            }
            """,
        // ---- うしの会話（Cow.as:305 の intent） ----
        // 当てた Cow.talkGet（:273-306）。読む物は Chara・Cow のフィールドの代わり（head・bx・by・talk_data・myparent）。myparent は * 型なので
        // Object で、主人公のアバター（myPC.avatar_str）・乱数（MTrand.nextInt は決めた値を返す）・音（snds.sndPlay）を持つ。頭（head_cry）と
        // 音は同じ記録係へ順に残す。
        ["CowProbe.as"] = $$"""
            package
            {
               public class CowProbe
               {
                  public var myparent:*;
                  public var head:CowSpy;
                  public var bx:int;
                  public var by:int;
                  public var talk_data:Array;

                  public function CowProbe(param1:String, param2:int, param3:int, param4:int)
                  {
                     this.head = new CowSpy(param2);
                     this.myparent = new Object();
                     this.myparent.myPC = new Object();
                     this.myparent.myPC.avatar_str = param1;
                     this.myparent.MTrand = this.head;
                     this.myparent.snds = this.head;
                     this.bx = param3;
                     this.by = param4;
                     this.talk_data = [];
                  }

            {{Function("Cow.as", "public function talkGet(")}}
               }
            }
            """,
        ["CowSpy.as"] = """
            package
            {
               public class CowSpy
               {
                  public var calls:Array;
                  public var roll:int;

                  public function CowSpy(param1:int)
                  {
                     this.calls = [];
                     this.roll = param1;
                  }

                  public function head_cry() : void
                  {
                     this.calls.push("cry");
                  }

                  public function nextInt(param1:int) : int
                  {
                     return this.roll;
                  }

                  public function sndPlay(param1:int) : void
                  {
                     this.calls.push(param1);
                  }
               }
            }
            """,
        // ---- マップの表示範囲の段のキー（Main.as:81・:458 の intent） ----
        // Main のキーの変数の宣言（:81-101・:105-111。:81 は当てた行で view_level を含む。:103 の ContextMenu は要らない）と、当てた KeyDownFunc。
        // myPlayScreen（:45 は PlayScreen 型。既定は null）の代わりは Object 型（既定は null。再生中かは replay_flag を読む: plan 原作のリプレイ §1.4）。
        ["KeyProbe.as"] = $$"""
            package
            {
               import flash.events.KeyboardEvent;

               public class KeyProbe
               {
                  public var myPlayScreen:Object;
            {{Lines("Main.as", 81, 101)}}
            {{Lines("Main.as", 105, 111)}}
            {{Function("Main.as", "public function KeyDownFunc(")}}
               }
            }
            """,
        // ---- 原作のリプレイの段の字（RePlay.as:17・:68・:147・:240 の intent。plan 2026-12-05-original-replay §1.4） ----
        // RePlay の宣言（:9-41・:45-51。:43 の ReplayMenu は要らない。:17 は当てた行で level_word・old_view_level を含む）と、当てた reSet・
        // recording・rePlaying。myparent（* 型。PlayScreen）の代わりは Object で、記録と再生が読み書きするマウス・キー・frame と Main.view_level を
        // 持つ（playlogWindow・partyWindow は null）。load は rePlaySet（:158-166）のログの分け方（:160）だけ。
        ["RePlayLevelProbe.as"] = $$"""
            package
            {
               import flash.display.BitmapData;

               public class RePlayLevelProbe
               {
            {{Lines("RePlay.as", 9, 41)}}
            {{Lines("RePlay.as", 45, 51)}}

                  public function RePlayLevelProbe()
                  {
                     this.myparent = new Object();
                     this.myparent.Main = new Object();
                     this.myparent.Main.view_level = 0;
                     this.myparent.frame = 0;
                     this.myparent.mouse_x = 0;
                     this.myparent.mouse_y = 0;
                     this.myparent.mouse_flag = false;
                     this.myparent.playlogWindow = null;
                     this.myparent.partyWindow = null;
                     this.myparent.arrow_key = 0;
                     this.myparent.num_key = -1;
                     this.myparent.shift_key = false;
                     this.myparent.space_key = false;
                     this.myparent.Q_key = false;
                     this.myparent.E_key = false;
                     this.myparent.delete_key = false;
                     this.myparent.backspace_key = false;
                     this.myparent.esc_key = false;
                     this.reSet();
                  }

                  public function load(param1:String) : void
                  {
            {{Lines("RePlay.as", 160, 160)}}
                  }

            {{Function("RePlay.as", "public function reSet(")}}

            {{Function("RePlay.as", "public function recording(")}}

            {{Function("RePlay.as", "public function rePlaying(")}}
               }
            }
            """,
        // ---- マップの表示範囲のマウスの切り替え（PlayScreen.as・PlayerChara.as:149・ThrowItem.as:87-93 の intent。plan §1.4） ----
        // 呼ばれた時の PlayScreen のマウスと PC の写しを控える係（deadEffect・soulView の代わり）。呼ばれた順は画面の絵の代わり（ImgSpy）へも残す。
        ["MouseSpy.as"] = """
            package
            {
               public class MouseSpy
               {
                  public var owner:*;
                  public var seen:Array;

                  public function MouseSpy(param1:*)
                  {
                     this.owner = param1;
                     this.seen = [];
                  }

                  public function moveAction() : Boolean
                  {
                     this.seen.push(this.owner.mouse_x,this.owner.mouse_y,this.owner.myPC.mouse_x,this.owner.myPC.mouse_y);
                     this.owner.img.calls.push("move");
                     return true;
                  }
               }
            }
            """,
        // 画面の絵（PlayScreen.img）の代わり: fillRect・copyPixels の引数を順に控える（層の印の intent。plan §1.5・§1.6）。
        ["ImgSpy.as"] = """
            package
            {
               import flash.geom.Point;
               import flash.geom.Rectangle;

               public class ImgSpy
               {
                  public var calls:Array;

                  public function ImgSpy()
                  {
                     this.calls = [];
                  }

                  public function fillRect(param1:Rectangle, param2:uint) : void
                  {
                     this.calls.push("fill",param1.x,param1.y,param1.width,param1.height,param2);
                  }

                  public function copyPixels(param1:*, param2:Rectangle, param3:Point) : void
                  {
                     this.calls.push("copy",param2.x,param2.y,param2.width,param2.height,param3.x,param3.y);
                  }
               }
            }
            """,
        // スロットの矩形の代わり（slotOverCheck とドラッグの離しが読む xx・yy・rect_width・rect_height・slot_no）。
        ["SlotRectProbe.as"] = """
            package
            {
               public class SlotRectProbe
               {
                  public var xx:int;
                  public var yy:int;
                  public var rect_width:int = 30;
                  public var rect_height:int = 30;
                  public var slot_no:int;

                  public function SlotRectProbe(param1:int, param2:int, param3:int)
                  {
                     this.xx = param1;
                     this.yy = param2;
                     this.slot_no = param3;
                  }
               }
            }
            """,
        // PlayScreen の代わり: 当てた宣言の行（:211。足した変数と viewMouse を含む）〜 :217（mouse_y・field_x・field_y）と、当てた行
        // （:1327-1328・:1355-1358・:1468・:1494・:1846・:1868・:1872・:2315。:1650 は原作の行）と、当てた slotOverCheck。HUD のスロットは 4 つ
        // （272 + 32i, 320）、床の枠は (100, 100)、雇用窓の枠は (40, 200)、袋の枠は (400, 60)。どれも 30×30。画面の絵は ImgSpy。
        ["ViewMouseProbe.as"] = $$"""
            package
            {
               import flash.geom.Point;
               import flash.geom.Rectangle;

               public class ViewMouseProbe
               {
                  public var img:ImgSpy;
                  public var Main:*;
                  public var myPC:*;
                  public var mx:int;
                  public var my:int;
                  public var slot_num:int = 4;
                  public var myItemSlots:Array;
                  public var mySelectItemSlot:*;
                  public var partyWindow:*;
                  public var myInventory:*;
                  public var dragItem:*;
                  public var deadEffect:MouseSpy;
                  public var soulView:MouseSpy;
                  public var talkDialog:* = null;
                  public var itemInfoImg:* = "品の説明";
            {{Lines("PlayScreen.as", 211, 217)}}

                  public function ViewMouseProbe(param1:int)
                  {
                     var i:int = 0;
                     this.Main = new Object();
                     this.Main.view_level = param1;
                     this.Main.imgs = new Object();
                     this.Main.imgs.interfaceimg = "棒";
                     this.img = new ImgSpy();
                     this.myPC = new Object();
                     this.myPC.xx = 300;
                     this.myPC.yy = 250;
                     this.myPC.mouse_x = 0;
                     this.myPC.mouse_y = 0;
                     this.myPC.die_flag = false;
                     this.myItemSlots = [];
                     while(i < 4)
                     {
                        this.myItemSlots.push(new SlotRectProbe(272 + i * 32,320,i));
                        i++;
                     }
                     this.mySelectItemSlot = new SlotRectProbe(100,100,9);
                     this.partyWindow = new Object();
                     this.partyWindow.hireWindow = new Object();
                     this.partyWindow.hireWindow.move_mode = 2;
                     this.partyWindow.hireWindow.myItemSlots = [new SlotRectProbe(40,200,0)];
                     this.myInventory = new Object();
                     this.myInventory.open_flag = true;
                     this.myInventory.myItemSlots = [new SlotRectProbe(400,60,10)];
                     this.deadEffect = new MouseSpy(this);
                     this.soulView = new MouseSpy(this);
                  }

                  public function aim() : void
                  {
            {{Lines("PlayScreen.as", 1327, 1328)}}
                  }

                  public function dragRange() : Array
                  {
                     var n:* = this.dragItem;
                     var rx:int = 0;
                     var ry:int = 0;
            {{Lines("PlayScreen.as", 1355, 1358)}}
                     return [rx,ry];
                  }

                  public function worldHead() : void
                  {
                     var myrect:Rectangle = null;
            {{Lines("PlayScreen.as", 1468, 1468)}}
                  }

                  public function dead() : void
                  {
            {{Lines("PlayScreen.as", 1494, 1494)}}
                  }

                  public function fading() : void
                  {
            {{Lines("PlayScreen.as", 1650, 1650)}}
                  }

                  public function hpBar(param1:int) : void
                  {
                     var imgs:* = this.Main.imgs;
                     var z:int = 0;
                     var hp_bar:int = param1;
            {{Lines("PlayScreen.as", 1868, 1868)}}
            {{Lines("PlayScreen.as", 1872, 1872)}}
                  }

                  public function uiHead() : Boolean
                  {
            {{Lines("PlayScreen.as", 1846, 1846)}}
                     {
                        return true;
                     }
                     return false;
                  }

                  public function soul() : void
                  {
            {{Lines("PlayScreen.as", 2315, 2315)}}
                  }

                  public function dragFrame() : void
                  {
                     var imgs:* = this.Main.imgs;
                     var n:* = this.dragItem;
            {{Lines("PlayScreen.as", 2106, 2106)}}
                  }

            {{Function("PlayScreen.as", "public function slotOverCheck(")}}
               }
            }
            """,
        // FadeIn の代わり: 当てた moveAction の本体（:23-34。:27 が当てた行）。色の表は場面の値（11 個）。effect_img も ImgSpy。
        ["FadeProbe.as"] = $$"""
            package
            {
               import flash.geom.*;

               public class FadeProbe
               {
                  public var myparent:*;
                  public var img:*;
                  public var effect_img:*;
                  public var count:int;
                  private var color_list:*;

                  public function FadeProbe(param1:*)
                  {
                     this.color_list = [11,22,33,44,55,66,77,88,99,110,121];
                     this.myparent = param1;
                     img = param1.img;
                     effect_img = new ImgSpy();
                     count = 0;
                  }

                  public function moveAction() : Boolean
                  {
            {{Lines("FadeIn.as", 23, 34)}}
                  }
               }
            }
            """,
        // DeadEffect の代わり（plan 2026-12-05-server-release-wide-fixes §3.1）: 当てた moveAction の本体（:48-115。:61・:72・:76・:93・:114 が
        // 当てた行）。色の表は場面の値（3 個）。effect_img も ImgSpy。倒れた物（myMc）は PC の位置 (300, 250)・24×30、文字の絵は 60×12。
        // die_effect は null（倒れた物の絵 :112 を描く）。親は DeadParentSpy。
        ["DeadProbe.as"] = $$"""
            package
            {
               import flash.geom.*;

               public class DeadProbe
               {
                  public var myparent:*;
                  public var myMc:*;
                  public var img:*;
                  public var effect_img:*;
                  public var count:int;
                  public var move_mode:int;
                  public var over_flag:Boolean = false;
                  public var xx:int;
                  public var yy:int;
                  public var field_x:int;
                  public var field_y:int;
                  private var color_list:*;
                  private var text_img:*;
                  private var ok_button:SelectText;
                  private var die_effect:*;

                  public function DeadProbe(param1:*, param2:int)
                  {
                     this.color_list = [11,22,33];
                     this.myparent = param1;
                     this.myMc = new Object();
                     this.myMc.myImage = "倒れた物";
                     this.myMc.rect_width = 24;
                     this.myMc.rect_height = 30;
                     this.myMc.xx = 300;
                     this.myMc.yy = 250;
                     img = param1.img;
                     effect_img = new ImgSpy();
                     this.text_img = new Object();
                     this.text_img.width = 60;
                     this.text_img.height = 12;
                     xx = 216;
                     yy = 80;
                     count = 1;
                     move_mode = param2;
                  }

                  public function moveAction() : Boolean
                  {
            {{Lines("DeadEffect.as", 48, 115)}}
                  }
               }
            }
            """,
        // DeadEffect の親（PlayScreen）と Main を兼ねる係: 画面の絵（ImgSpy）・段・accessCheck（いつも偽: 応答を受けた後）・practice_flag・
        // replay_flag・load_flag（OK を出す: DeadEffect.as:78-89）・カメラ (240, 120)。
        ["DeadParentSpy.as"] = """
            package
            {
               public class DeadParentSpy
               {
                  public var img:ImgSpy;
                  public var Main:*;
                  public var view_level:int;
                  public var practice_flag:Boolean = false;
                  public var replay_flag:Boolean = false;
                  public var load_flag:Boolean = true;
                  public var field_x:int = 240;
                  public var field_y:int = 120;

                  public function DeadParentSpy(param1:int)
                  {
                     this.img = new ImgSpy();
                     this.Main = this;
                     this.view_level = param1;
                  }

                  public function accessCheck() : Boolean
                  {
                     return false;
                  }

                  public function endAction() : void
                  {
                  }
               }
            }
            """,
        // SelectText の代わり（DeadEffect の OK。:68-70・:91-94 が読む物）: 40×16 の絵、押されていない。
        ["SelectText.as"] = """
            package
            {
               public class SelectText
               {
                  public var x:int;
                  public var y:int;
                  public var rect_width:int = 40;
                  public var rect_height:int = 16;
                  public var over_flag:Boolean = false;
                  public var click_flag:Boolean = false;
                  public var text_use_img:* = "OK の絵";

                  public function SelectText(param1:*, param2:String)
                  {
                  }

                  public function moveAction() : void
                  {
                  }
               }
            }
            """,
        // ---- HUD へ飛ぶ効果（MagicKompas.as・BagGet.as の intent。plan 2026-12-05-server-release-wide-fixes §3.2） ----
        // 効果は原作のクラス（当てた写しをそのまま生成する。img・effect_img は BitmapData の型なので、画面の絵は本物の画像で、描画は記録の口で見る）。
        ["MagicKompas.as"] = string.Join("\n", Patched.Value["MagicKompas.as"]),
        ["BagGet.as"] = string.Join("\n", Patched.Value["BagGet.as"]),
        // 効果の親（PlayScreen）の代わり: 当てた宣言の行（:211。viewMouse・viewUi を含む）〜 :217（mouse_y・field_x・field_y）と、画面の絵（480×360）・
        // 段・UI の画像（Main.imgs.interfaceimg）・PC の位置・quest_point と quest_lv（どれも 0）・questClass（cardCheck の回数を数える）。
        ["FlyParentProbe.as"] = $$"""
            package
            {
               import flash.display.BitmapData;

               public class FlyParentProbe
               {
                  public var img:BitmapData;
                  public var Main:*;
                  public var myPC:*;
                  public var quest_point:Array;
                  public var quest_lv:Array;
                  public var questClass:*;
                  public var cards:int = 0;
            {{Lines("PlayScreen.as", 211, 217)}}

                  public function FlyParentProbe(param1:int, param2:int, param3:int, param4:int, param5:int)
                  {
                     var i:int = 0;
                     this.Main = new Object();
                     this.Main.view_level = param1;
                     this.Main.imgs = new Object();
                     this.Main.imgs.interfaceimg = new BitmapData(600,300,true,0);
                     this.img = new BitmapData(480,360,false,0);
                     this.field_x = param2;
                     this.field_y = param3;
                     this.myPC = new Object();
                     this.myPC.xx = param4;
                     this.myPC.yy = param5;
                     this.quest_point = [];
                     this.quest_lv = [];
                     while(i < 40)
                     {
                        this.quest_point.push(0);
                        this.quest_lv.push(0);
                        i++;
                     }
                     this.questClass = this;
                  }

                  public function cardCheck() : void
                  {
                     this.cards++;
                  }
               }
            }
            """,
        // ---- ドラッグ中の品の絵と床の品の乗せた絵（LocateItemSlot.as の intent。plan 2026-12-05-server-release-wide-fixes §3.3・E7） ----
        // LocateItemSlot の代わり: 当てた tipView の本体（:169-188。:180・:188 が当てた行）と dragView の本体（:193-205。:195・:200-201・:205 が
        // 当てた行）。床の品の xx・yy は (37, 41)、乗せた枠の矩形は (296, 0, 38, 38)、品の説明は 50×20。属性の数は param2（brandView は描く位置と
        // その時の xx・yy を画面の絵の代わり〔ImgSpy〕へ控える）。親は ViewMouseProbe（talkDialog は null）。
        ["DragProbe.as"] = $$"""
            package
            {
               import flash.geom.*;

               public class DragProbe
               {
                  public var myparent:*;
                  public var myMc:*;
                  public var img:*;
                  public var interfaceimg:* = "枠";
                  public var myItem_img:* = "品";
                  public var slot_use_rect:Rectangle;
                  public var drag_flag:Boolean = false;
                  public var tip_width:int = 50;
                  public var tip_height:int = 20;
                  public var xx:int = 37;
                  public var yy:int = 41;

                  public function DragProbe(param1:*, param2:int)
                  {
                     this.myparent = param1;
                     img = param1.img;
                     this.slot_use_rect = new Rectangle(296,0,38,38);
                     this.myMc = new Object();
                     this.myMc.myItemInfo = new Object();
                     this.myMc.myItemInfo.brand = new BrandProbe(param2);
                  }

                  public function tipView() : void
                  {
            {{Lines("LocateItemSlot.as", 169, 188)}}
                  }

                  public function dragView() : void
                  {
            {{Lines("LocateItemSlot.as", 193, 205)}}
                  }

                  protected function brandView(param1:int, param2:int) : void
                  {
                     img.calls.push("brand",param1,param2,xx,yy);
                  }
               }
            }
            """,
        // 品の属性（ItemBrand）の代わり: 属性の数だけを返す。
        ["BrandProbe.as"] = """
            package
            {
               public class BrandProbe
               {
                  private var count:int;

                  public function BrandProbe(param1:int)
                  {
                     this.count = param1;
                  }

                  public function brandNum() : int
                  {
                     return this.count;
                  }
               }
            }
            """,
        // PlayerChara の代わり: 当てたクリックの攻撃の画面内の関門（:149 の if の行）。
        ["GateProbe.as"] = $$"""
            package
            {
               public class GateProbe
               {
                  public var mouse_x:int;
                  public var mouse_y:int;
                  public var myparent:*;

                  public function GateProbe(param1:*)
                  {
                     this.myparent = param1;
                  }

                  public function gate() : Boolean
                  {
            {{Lines("PlayerChara.as", 149, 149)}}
                     {
                        return true;
                     }
                     return false;
                  }
               }
            }
            """,
        // ThrowItem の代わり: 当てた構築の照準の行（:87-88 の向きの元・:92-93 の狙いの升）。
        ["ThrowProbe.as"] = $$"""
            package
            {
               public class ThrowProbe
               {
                  public var mtx:int;
                  public var mty:int;
                  public var aimed:Array;

                  public function aim(param1:*) : void
                  {
                     var _loc6_:int = 0;
                     var _loc7_:int = 0;
            {{Lines("ThrowItem.as", 87, 88)}}
            {{Lines("ThrowItem.as", 92, 93)}}
                     this.aimed = [_loc6_,_loc7_];
                  }
               }
            }
            """,
        // ---- アカウントの疑似サーバ（AccessClass.as:368・:396-397・:1184-1185 の intent） ----
        // Main の代わり: 保存（mso）・言語・タイトルの窓・log_id・accessEnd と accessError の記録。first の regularflag は Main.as:790-797 の読み方。
        ["AccountMainProbe.as"] = """
            package
            {
               public class AccountMainProbe
               {
                  public var mso:AccountSaveProbe;
                  public var language_no:int;
                  public var myTitleScreen:AccountTitleProbe;
                  public var modes:Array;
                  public var ends:Array;
                  public var errors:Array;
                  public var regular_flag:Boolean = false;
                  public var log_id:String = "";

                  public function AccountMainProbe(param1:int)
                  {
                     this.mso = new AccountSaveProbe();
                     this.language_no = param1;
                     this.myTitleScreen = new AccountTitleProbe();
                     this.modes = [];
                     this.ends = [];
                     this.errors = [];
                  }

                  public function accessEnd(param1:String, param2:*) : void
                  {
                     this.modes.push(param1);
                     this.ends.push(param2);
                     if(param1 == "first")
                     {
                        if(param2.regularflag == "1")
                        {
                           this.regular_flag = true;
                        }
                        else
                        {
                           this.regular_flag = false;
                        }
                     }
                  }

                  public function accessError(param1:String, param2:String) : void
                  {
                     this.errors.push(param1);
                  }
               }
            }
            """,
        // SharedObject の代わり（data と flush の回数）。
        ["AccountSaveProbe.as"] = """
            package
            {
               public class AccountSaveProbe
               {
                  public var data:Object;
                  public var flushes:int = 0;

                  public function AccountSaveProbe()
                  {
                     this.data = new Object();
                  }

                  public function flush() : void
                  {
                     this.flushes++;
                  }
               }
            }
            """,
        // TitleScreen の代わり（loading_flag と、アカウントの窓 LoginWindow・その中の RegistWindow・PasswordWindow）。
        ["AccountTitleProbe.as"] = """
            package
            {
               public class AccountTitleProbe
               {
                  public var loading_flag:Boolean = true;
                  public var loginWindow:AccountWindowProbe;

                  public function AccountTitleProbe()
                  {
                     this.loginWindow = new AccountWindowProbe();
                     this.loginWindow.registWindow = new AccountWindowProbe();
                     this.loginWindow.passwordWindow = new AccountWindowProbe();
                  }
               }
            }
            """,
        ["AccountWindowProbe.as"] = """
            package
            {
               public class AccountWindowProbe
               {
                  public var messages:Array;
                  public var registWindow:AccountWindowProbe;
                  public var passwordWindow:AccountWindowProbe;

                  public function AccountWindowProbe()
                  {
                     this.messages = [];
                  }

                  public function errorSet(param1:String) : *
                  {
                     this.messages.push(param1);
                  }
               }
            }
            """,
        // AccessClass の代わり。complete は newloaderCompleteFunc の初めと charamake の枝（:382-425）と最後の枝（:1182-1187）、first は
        // newFirstLCFunc の本体（:357-379）。run は access の読込みの完了（:335-345 の振り分け。param1.target.data は読んだ XML の文字列）。
        ["AccountProbe.as"] = $$"""
            package
            {
               import flash.net.*;

               public class AccountProbe
               {
                  public var loader:URLLoader;
                  public var main:*;

                  public function AccountProbe(param1:int)
                  {
                     this.main = new AccountMainProbe(param1);
                  }

                  public function request(param1:String) : void
                  {
                     this.loader = new URLLoader();
                     this.loader.data = new URLVariables();
                     this.loader.data.mode = param1;
                  }

                  public function run(param1:String) : void
                  {
                     var _loc2_:Object = new Object();
                     _loc2_.target = new Object();
                     _loc2_.target.data = param1;
                     if(this.loader.data.mode == "first")
                     {
                        this.first(_loc2_);
                     }
                     else
                     {
                        this.complete(_loc2_);
                     }
                  }

                  public function avatarSetNL(param1:*, param2:*) : String
                  {
                     return "kNo0";
                  }

                  public function getEquip(param1:*, param2:*, param3:*, param4:*, param5:Boolean) : String
                  {
                     return "100,eq,," + param3 + ",0,0";
                  }

                  public function complete(param1:*) : *
            {{Lines("AccessClass.as", 382, 425)}}
            {{Lines("AccessClass.as", 1182, 1187)}}

                  public function first(param1:*) : *
            {{Lines("AccessClass.as", 357, 379)}}
               }
            }
            """,
        // ---- ザイーガの品（AccessClass.as:777 の intent） ----
        // 当てた疑似サーバの zaeega の枝（AccessClass.as:774-779）。前の枝の代わりに空の if を置く。seedAC は newloaderCompleteFunc の局所の
        // 変数（:384）の代わりの引数。main は * 型なので Object で、PlayScreen の代わり（town_data.zaeega_cnt と myItemOption）を持つ。MTrandom は
        // 原作のクラス（置き場から読む）。optionSet の代わりの記録係は、品番・OP の数と、渡された MTrandom の次の nextInt(1000) を返す。
        ["ZaeegaProbe.as"] = $$"""
            package
            {
               import flash.net.*;

               public class ZaeegaProbe
               {
                  public var loader:URLLoader;
                  public var main:*;

                  public function ZaeegaProbe(param1:int)
                  {
                     this.main = new Object();
                     this.main.myPlayScreen = new Object();
                     this.main.myPlayScreen.town_data = new Object();
                     this.main.myPlayScreen.town_data.zaeega_cnt = param1;
                     this.main.myPlayScreen.myItemOption = new ZaeegaOptionSpy();
                     this.loader = new URLLoader();
                     this.loader.data = new URLVariables();
                     this.loader.data.mode = "eventsave";
                     this.loader.data.eventtype = "zaeega";
                  }

                  public function run(seedAC:*) : *
                  {
                     if(this.loader.data.eventtype == "")
                     {
                     }
            {{Lines("AccessClass.as", 774, 779)}}
                     return this.loader.data;
                  }
               }
            }
            """,
        ["ZaeegaOptionSpy.as"] = """
            package
            {
               public class ZaeegaOptionSpy
               {
                  public function optionSet(param1:int, param2:int, param3:MTrandom) : String
                  {
                     return "," + param1 + ":" + param2 + ":" + param3.nextInt(1000);
                  }
               }
            }
            """,
        // ---- リプレイのログ（intent AccessClass.as:393・:1089・:1440。plan 2026-12-05-original-replay §1.2 の 1〜4） ----
        // AccessClass の代わり。complete は newloaderCompleteFunc の本体（:382-1187）、mapload は loaderComp_mapload の本体（:1190-1441）、first は
        // newFirstLCFunc の本体（:357-379）で、呼ぶ関数（mergeChar・mergeItems・setZukanData・emergeConv・setCode）も当てた原作のまま入れる。
        // 宣言のない裸の名前は原作の一覧と同じ 6 つ。
        ["ReplayLogProbe.as"] = $$"""
            package
            {
               import flash.net.*;

               public class ReplayLogProbe
               {
                  public var loader:URLLoader;
                  public var main:*;

                  public function ReplayLogProbe()
                  {
                     this.main = new ReplayMainProbe();
                  }

                  public function request(param1:String) : void
                  {
                     this.loader = new URLLoader();
                     this.loader.data = new URLVariables();
                     this.loader.data.mode = param1;
                  }

                  public function run(param1:String) : void
                  {
                     var _loc2_:Object = new Object();
                     _loc2_.target = new Object();
                     _loc2_.target.data = param1;
                     if(this.loader.data.mode == "mapload" || this.loader.data.mode == "mapload2")
                     {
                        this.mapload(_loc2_);
                     }
                     else if(this.loader.data.mode == "first")
                     {
                        this.first(_loc2_);
                     }
                     else
                     {
                        this.complete(_loc2_);
                     }
                  }

                  public function avatarSetNL(param1:*, param2:*) : String
                  {
                     return "kNo0";
                  }

                  public function getEquip(param1:*, param2:*, param3:*, param4:*, param5:Boolean) : String
                  {
                     return "100,eq,," + param3 + ",0,0";
                  }

                  public function complete(param1:*) : *
            {{Lines("AccessClass.as", 382, 1187)}}

                  public function mapload(param1:*) : *
            {{Lines("AccessClass.as", 1190, 1441)}}

                  public function first(param1:*) : *
            {{Lines("AccessClass.as", 357, 379)}}

            {{Function("AccessClass.as", "private function mergeItems")}}

            {{Function("AccessClass.as", "private function setZukanData")}}

            {{Function("AccessClass.as", "private function mergeChar")}}

            {{Function("AccessClass.as", "private function emergeConv")}}

            {{Lines("AccessClass.as", 1706, 1737)}}
               }
            }
            """,
        // Main の代わり: 保存（mso）・版・log_id・PlayData（getSaveData）・PlayScreen（map_name・myPC・職業の名前）・タイトルの墓の窓と職業の名前・
        // compressData（印を付けるだけ）・accessEnd と accessError の記録。墓の文の表（敵と NPC の名前・階の名前・死因の語）は原作のクラス
        // （Main.as:195-198 と同じ構築）で、tables が起動の応答（Main.as:812-813）と同じに data/inishieFirst.xml から入れる。
        ["ReplayMainProbe.as"] = """
            package
            {
               public class ReplayMainProbe
               {
                  public var mso:AccountSaveProbe;
                  public var version:String = "9.99999";
                  public var log_id:String = "";
                  public var playData:ReplayDataProbe;
                  public var myPlayScreen:Object;
                  public var myTitleScreen:Object;
                  public var modes:Array;
                  public var ends:Array;
                  public var errors:Array;
                  public var language_no:int = 0;
                  public var myCharaData:CharaData;
                  public var myDyingMessage:DyingMessage;
                  public var floorName:FloorName;

                  public function ReplayMainProbe()
                  {
                     this.mso = new AccountSaveProbe();
                     this.playData = new ReplayDataProbe();
                     this.myCharaData = new CharaData();
                     this.myDyingMessage = new DyingMessage();
                     this.floorName = new FloorName(this);
                     this.myPlayScreen = new Object();
                     this.myPlayScreen.JOBnames = ["P0","P1"];
                     this.myPlayScreen.map_name = "";
                     this.myPlayScreen.myPC = new Object();
                     this.myPlayScreen.myPC.slotNo = 0;
                     this.myTitleScreen = new Object();
                     this.myTitleScreen.graveWindow = new Object();
                     this.myTitleScreen.graveWindow.myslot = 0;
                     this.myTitleScreen.JOBnames = ["J0","J1"];
                     this.modes = [];
                     this.ends = [];
                     this.errors = [];
                  }

                  public function tables(param1:String) : void
                  {
                     var _loc2_:* = new XML(param1);
                     this.myCharaData.dataSet(_loc2_.chalist,_loc2_.enelist,_loc2_.droplist);
                     this.floorName.nameSet(_loc2_.floorname);
                  }

                  public function accessEnd(param1:String, param2:*) : void
                  {
                     this.modes.push(param1);
                     this.ends.push(param2);
                  }

                  public function accessError(param1:String, param2:String) : void
                  {
                     this.errors.push(param1);
                  }

                  public function compressData(param1:String) : String
                  {
                     return "Z" + param1;
                  }
               }
            }
            """,
        // 墓の文の表の原作のクラス（差分は無い。置き場の写しをそのまま生成する）。
        ["CharaData.as"] = string.Join("\n", Patched.Value["CharaData.as"]),
        ["CharaDatas.as"] = string.Join("\n", Patched.Value["CharaDatas.as"]),
        ["FloorName.as"] = string.Join("\n", Patched.Value["FloorName.as"]),
        ["DyingMessage.as"] = string.Join("\n", Patched.Value["DyingMessage.as"]),
        ["ReplayDataProbe.as"] = """
            package
            {
               public class ReplayDataProbe
               {
                  public var saveData:Array;

                  public function getSaveData() : Array
                  {
                     return this.saveData.concat();
                  }
               }
            }
            """,
        // ---- 街の地図の作り直しの後の写し（PlayScreen.as:8・:616・:677・:704 の intent。plan 2026-12-05-server-release-wide-fixes §1.3） ----
        // PlayScreen の代わり: 当てた mapLoad（:616-720。:616 の行に足した replayFloorSet を含む）と、それが読むフィールド。Main・snds・myMap は
        // 記録係（TownCallSpy）、town_data と myPC は Object。accessFrameSet は呼ばれた種類を記録する。
        ["TownMapProbe.as"] = $$"""
            package
            {
               import flash.net.*;

               public class TownMapProbe
               {
                  public var Main:*;
                  public var snds:*;
                  public var myMap:*;
                  public var language_no:int = 0;
                  public var rescue_flag:Boolean = false;
                  public var area:int = 0;
                  public var myPC:*;
                  public var map_name:String = "";
                  public var bgm_no:int = 2;
                  public var town_data:*;
                  public var replay_flag:Boolean = false;
                  public var EnterFrame:Function;
                  public var frames:Array;

                  public function TownMapProbe()
                  {
                     this.Main = new TownCallSpy();
                     this.snds = new TownCallSpy();
                     this.myMap = new TownCallSpy();
                     this.myPC = new Object();
                     this.myPC.slotNo = 0;
                     this.town_data = new Object();
                     this.town_data.data_flag = true;
                     this.town_data.town_map1 = "T1";
                     this.frames = [];
                  }

                  public function accessFrameSet(param1:String, param2:String) : *
                  {
                     this.frames.push(param2);
                  }

            {{Lines("PlayScreen.as", 616, 720)}}
               }
            }
            """,
        // Main・Sounds・Maps の代わり: 呼ばれた関数と引数を calls に記録する。playData は getSaveData を返す（buy_items は mapLoad が入れる）。
        ["TownCallSpy.as"] = """
            package
            {
               public class TownCallSpy
               {
                  public var calls:Array;
                  public var playing_bgm:int = 2;
                  public var loaded_log:String = "";
                  public var playData:TownDataSpy;

                  public function TownCallSpy()
                  {
                     this.calls = [];
                     this.playData = new TownDataSpy();
                  }

                  public function sndPlay(param1:int) : void
                  {
                     this.calls.push("sndPlay " + param1);
                  }

                  public function bgmEnd(param1:int) : void
                  {
                     this.calls.push("bgmEnd " + param1);
                  }

                  public function town_mapCreate(param1:String) : void
                  {
                     this.calls.push("town_mapCreate " + param1);
                  }

                  public function accessSet(param1:Array) : void
                  {
                     this.calls.push("accessSet " + param1.join("|"));
                  }

                  public function accessCheck() : Boolean
                  {
                     this.calls.push("accessCheck");
                     return true;
                  }
               }
            }
            """,
        ["TownDataSpy.as"] = """
            package
            {
               public class TownDataSpy
               {
                  public var saveData:Array;
                  public var buy_items:*;

                  public function getSaveData() : Array
                  {
                     return this.saveData.concat();
                  }
               }
            }
            """,
        ["MTrandom.as"] = string.Join("\n", Patched.Value["MTrandom.as"]),
        // ---- 練習とチャレンジのログ（AccessClass.as:393・:449 の intent。plan 2026-12-05-server-release-wide-fixes §1.2） ----
        // PlayData の代わり: 原作の PlayData の読み方（DataLoad・練習の隊 practiceDataSet・getSaveData・ログの logPartySet）をそのまま入れ、
        // 読むフィールド（Main の zombie_index・save_data・myData・logData・otherData・控え・消した品と地図）だけを持つ。
        ["PlayDataReadProbe.as"] = $$"""
            package
            {
               public class PlayDataReadProbe
               {
                  public var Main:Object;
                  public var save_data:Object;
                  public var myData:DataClass;
                  public var logData:DataClass;
                  public var otherData:DataClass;
                  private var backup_charadata:String;
                  private var backup_partydata:String;
                  private var backup_myquest:String;
                  private var backup_itemData:String;
                  public var del_items:Vector.<String>;
                  public var del_maps:Vector.<String>;

                  public function PlayDataReadProbe()
                  {
                     this.Main = new Object();
                     this.Main.zombie_index = 0;
                     this.save_data = new Object();
                     this.save_data.chara = [];
                     this.myData = new DataClass();
                     this.logData = new DataClass();
                     this.otherData = new DataClass();
                  }

            {{Function("PlayData.as", "public function getSaveData")}}

            {{Function("PlayData.as", "public function DataLoad")}}

            {{Function("PlayData.as", "public function itemDataSet")}}

            {{Function("PlayData.as", "public function practiceDataSet")}}

            {{Function("PlayData.as", "public function charaPlayDataSet")}}

            {{Function("PlayData.as", "public function partyDataSet")}}

            {{Function("PlayData.as", "public function backupDataSet")}}

            {{Function("PlayData.as", "public function logPartySet")}}
               }
            }
            """,
        ["DataClass.as"] = string.Join("\n", Patched.Value["DataClass.as"]),
        ["PartyData.as"] = string.Join("\n", Patched.Value["PartyData.as"]),
        ["CharaPlayData.as"] = string.Join("\n", Patched.Value["CharaPlayData.as"]),
        // ---- 小さい地図のユニークの品の色（MapIcon.as:26・:45・:149・:214・:220 の intent。plan 2026-12-05-minimap-unique-color） ----
        // 床の品（DropItem）の代わり: viewSet が読む升 mx・my と、品の印 myItemInfo.rare。
        ["MiniMapDropProbe.as"] = """
            package
            {
               public class MiniMapDropProbe
               {
                  public var mx:int;
                  public var my:int;
                  public var myItemInfo:Object;

                  public function MiniMapDropProbe(param1:int, param2:int, param3:Boolean)
                  {
                     this.mx = param1;
                     this.my = param2;
                     this.myItemInfo = new Object();
                     this.myItemInfo.rare = param3;
                  }
               }
            }
            """,
        // MapIcon の代わり（Effect を継がない）: 当てた宣言（:10-36。:26 が当てた行）と構築の色の表と点の列（:42-48。:45 が当てた行）、
        // 当てた moveAction・viewSet と MouseOver・MouseOut。Effect の欄は宣言で足す。構築の残り（:50-66）は、PC の升を (param1, param2)、
        // マウスを (0, 0)、地図を全部が空きの升と床の無い floor_img、画面の絵とアイコンの絵を ImgSpy と印の文字、窓の絵を 160×160、
        // drops を 500 の空きにしたもの。map_img は mapReset（:228）の絵（markSet は呼ばない: 階段の点は無い）。
        ["MapIconProbe.as"] = $$"""
            package
            {
               import flash.display.*;
               import flash.geom.*;

               public class MapIconProbe
               {
                  public var myparent:*;
                  public var img:*;
                  public var effect_img:*;
                  public var over_flag:Boolean = false;
                  public var count:int;
                  public var rect_x:int = 0;
                  public var rect_y:int = 0;
                  public var rect_width:int;
                  public var rect_height:int;
                  public var x:int;
                  public var y:int;
                  private var drops:Vector.<MiniMapDropProbe>;
            {{Lines("MapIcon.as", 10, 36)}}

                  public function MapIconProbe(param1:int, param2:int)
                  {
            {{Lines("MapIcon.as", 42, 48)}}
                     this.myparent = new Object();
                     this.myparent.myPC = new Object();
                     this.myparent.myPC.mx = param1;
                     this.myparent.myPC.my = param2;
                     this.myparent.myPC.mouse_x = 0;
                     this.myparent.myPC.mouse_y = 0;
                     this.myparent.myMap = new Object();
                     this.myparent.myMap.map = new GridProbe(true).rows;
                     this.myparent.myMap.floor_img = new BitmapData(54,54,false,0);
                     effect_img = "アイコン";
                     img = new ImgSpy();
                     this.window_img = new BitmapData(160,160,true,0);
                     rect_x = 448;
                     rect_y = 138;
                     rect_width = 22;
                     rect_height = 22;
                     x = 426;
                     y = 3;
                     count = 30;
                     this.drops = new Vector.<MiniMapDropProbe>(500,true);
                     this.map_img = new BitmapData(150,150,false,0);
                  }

                  public function drop(param1:int, param2:int, param3:int, param4:Boolean) : void
                  {
                     this.drops[param1] = new MiniMapDropProbe(param2,param3,param4);
                  }

            {{Function("MapIcon.as", "override public function moveAction(").Replace("override public function", "public function")}}

            {{Function("MapIcon.as", "private function viewSet(")}}

            {{Function("MapIcon.as", "private function MouseOver(")}}

            {{Function("MapIcon.as", "private function MouseOut(")}}
               }
            }
            """,
        // ---- Twitter のボタンを出さない（GraveWindow.as:230・MesDialog.as:344 の intent。plan 2026-12-05-no-twitter の T1・§1.2） ----
        // ボタンは原作のクラス（差分は無い。置き場の写しをそのまま生成する）。ボタンの絵のクラスの代わりは、資産の口の画像になる。
        ["Effect.as"] = string.Join("\n", Patched.Value["Effect.as"]),
        ["TwitterButton.as"] = string.Join("\n", Patched.Value["TwitterButton.as"]),
        ["img_interface2.as"] = """
            package
            {
               import flash.display.BitmapData;

               public class img_interface2 extends BitmapData
               {
                  public function img_interface2(param1:int, param2:int)
                  {
                     super(param1,param2);
                  }
               }
            }
            """,
        // 窓（墓の窓・知らせの窓）と、その親（ボタンが読む画面の絵・mouse_flag・language_no・Main.url）の代わりを 1 つで兼ねる。窓の欄は
        // ボタンを回す条件が真の値（ログのある墓の窓・種類 2）。grave は当てた GraveWindow.moveAction の :225-236、notice は当てた
        // MesDialog.moveAction の :341-345。画面の絵は 480×360 の黒、墓の窓の位置は (36, 10)、知らせの窓のボタンは (60, 110)。
        ["TwitterWindowProbe.as"] = $$"""
            package
            {
               import flash.display.BitmapData;

               public class TwitterWindowProbe
               {
                  public var img:BitmapData;
                  public var mouse_flag:Boolean = false;
                  public var language_no:int = 0;
                  public var Main:Object;
                  public var myTwitterButton:TwitterButton;
                  public var myLoadingEffect:* = null;
                  public var mes:String = "L";
                  public var logname:String = "1";
                  public var load_flag:Boolean = true;
                  public var error_flag:Boolean = false;
                  public var log_time:int = 10;
                  public var type:int = 2;
                  public var xx:int = 36;
                  public var yy:int = 10;
                  public var over_flag:Boolean = false;

                  public function TwitterWindowProbe()
                  {
                     this.img = new BitmapData(480,360,false,0);
                     this.Main = new Object();
                     this.Main.url = "http://a.invalid/";
                     this.myTwitterButton = new TwitterButton(this,this);
                     this.myTwitterButton.x = 60;
                     this.myTwitterButton.y = 110;
                  }

                  public function grave() : void
                  {
            {{Lines("GraveWindow.as", 225, 236)}}
                  }

                  public function notice() : void
                  {
            {{Lines("MesDialog.as", 341, 345)}}
                  }
               }
            }
            """,
        // ---- タイトルを外す前のコードの窓の片付け（TitleScreen.as:2740 の intent。plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 7） ----
        // TitleScreen の代わり（Sprite。TitleScreen.as:10）: 入力欄 myTexts[5]（文字のある TextField。CodeWindow.as:102-118 が足す）を子に持ち、
        // remove は当てた RemoveTitle の :2740 の行。Main（* 型: :12）の temp_img は描画の記録係。窓の代わりは、置き場の原作の closeSet
        // （CodeWindow.as:209-216）を入れた小さいクラスで、欄を足した後の text_flag（:95）は真。
        ["TitleDrawProbe.as"] = $$"""
            package
            {
               import flash.display.Sprite;
               import flash.text.TextField;

               public class TitleDrawProbe extends Sprite
               {
                  public var Main:*;
                  public var codeWindow:CodeCloseProbe;
                  public var myTexts:Array;

                  public function TitleDrawProbe(param1:Boolean)
                  {
                     super();
                     this.myTexts = [];
                     this.myTexts[5] = new TextField();
                     this.myTexts[5].text = "a";
                     addChild(this.myTexts[5]);
                     this.Main = new Object();
                     this.Main.temp_img = new DrawSpy();
                     if(param1)
                     {
                        this.codeWindow = new CodeCloseProbe(this);
                     }
                  }

                  public function remove() : void
                  {
            {{Lines("TitleScreen.as", 2740, 2740)}}
                  }
               }
            }
            """,
        ["CodeCloseProbe.as"] = $$"""
            package
            {
               public class CodeCloseProbe
               {
                  public var myparent:*;
                  public var text_flag:Boolean = true;

                  public function CodeCloseProbe(param1:*)
                  {
                     this.myparent = param1;
                  }

            {{Function("CodeWindow.as", "public function closeSet(")}}
               }
            }
            """,
        // draw の回数・描いた物・描いたときに入力欄が描く物の子だったかを残す。
        ["DrawSpy.as"] = """
            package
            {
               public class DrawSpy
               {
                  public var count:int = 0;
                  public var target:*;
                  public var held:Boolean = false;

                  public function draw(param1:*) : void
                  {
                     this.count++;
                     this.target = param1;
                     this.held = param1.myTexts[5].parent == param1;
                  }
               }
            }
            """,
        // ---- ひみつのコードと贈り物（intent AccessClass.as:796・:1158-1164・:1168・:1174-1175・:1706 と GiftLog.as:66） ----
        // 疑似サーバは ReplayLogProbe（当てた newloaderCompleteFunc と setCode の行）。コードの窓の代わりは sendEnd の引数を残す。
        ["GiftCodeWindowSpy.as"] = """
            package
            {
               public class GiftCodeWindowSpy
               {
                  public var ends:Array;

                  public function GiftCodeWindowSpy()
                  {
                     this.ends = [];
                  }

                  public function sendEnd(param1:int, param2:String) : *
                  {
                     this.ends.push([param1,param2]);
                  }
               }
            }
            """,
        // GiftLog の構築のうち、贈り物の文字列から日時の語と残りの日数を作る行（当てた :63-80）。param1 は窓の親の代わりで、Main.server_time は
        // 疑似サーバの起動の応答の固定の値（data/inishieFirst.xml の time）。
        ["GiftLogProbe.as"] = $$"""
            package
            {
               public class GiftLogProbe
               {
                  public var Main:Object;

                  public function GiftLogProbe()
                  {
                     this.Main = new Object();
                     this.Main.server_time = 86400;
                  }

                  public function row(param1:*, param3:String) : Array
                  {
            {{Lines("GiftLog.as", 63, 80)}}
                     return [_loc9_,_loc15_];
                  }
               }
            }
            """,
        // ---- オンラインの経路（intent Main.as:27・:252 と AccessClass.as:41・:333。plan 2026-12-06-online-server-phase0 §1.3） ----
        // Main の代わり: 当てた url の宣言の行（:27）と FlashVars を読む行（:252。_loc1_ は loaderInfo.parameters の代わりの引数）、access が
        // 読む欄、accessEnd と accessError の記録（[モード, 欄か文]）。
        ["NetMainProbe.as"] = $$"""
            package
            {
               public class NetMainProbe
               {
            {{Lines("Main.as", 27, 27)}}
                  public var myID:String = "";
                  public var language_no:int = 0;
                  public var trial_flag:Boolean = false;
                  public var version:String = "9.99999";
                  public var ends:Array;
                  public var errors:Array;

                  public function NetMainProbe()
                  {
                     this.ends = [];
                     this.errors = [];
                  }

                  public function flashVars(param1:Object) : void
                  {
                     var _loc1_:Object = param1;
            {{Lines("Main.as", 252, 252)}}
                  }

                  public function accessEnd(param1:String, param2:*) : void
                  {
                     this.ends.push([param1,param2]);
                  }

                  public function accessError(param1:String, param2:String) : void
                  {
                     this.errors.push([param1,param2]);
                  }
               }
            }
            """,
        // AccessClass の代わり: 欄の宣言（:11-27）・当てた access（:36-354）・応答の受け手と後片付け（:1739-1816。オフライン版の SWF に残る関数）。
        // 疑似サーバの 3 つの完了（access の xmlLoader のリスナー）は、読んだ文字列を reads へ残す代わり。
        ["NetAccessProbe.as"] = $$"""
            package
            {
               import flash.display.*;
               import flash.events.*;
               import flash.net.*;
               import flash.utils.getTimer;

               public class NetAccessProbe extends Sprite
               {
            {{Lines("AccessClass.as", 11, 27)}}

                  public var reads:Array;

                  public function NetAccessProbe(param1:*)
                  {
                     super();
                     this.local_para = [];
                     this.reads = [];
                     this.main = param1;
                  }

            {{Function("AccessClass.as", "public function access(")}}

                  private function newFirstLCFunc(param1:Event) : *
                  {
                     this.reads.push(param1.target.data);
                  }

                  private function loaderComp_mapload(param1:Event) : *
                  {
                     this.reads.push(param1.target.data);
                  }

                  private function newloaderCompleteFunc(param1:Event) : *
                  {
                     this.reads.push(param1.target.data);
                  }

            {{Lines("AccessClass.as", 1739, 1816)}}
               }
            }
            """,
    };

    private static readonly Lazy<Assembly> Compiled = new(() =>
    {
        var sources = Sources();
        var asts = GenerationTests.Survey(sources);
        // ReplayLogProbe は当てた AccessClass の関数を入れるので、原作の一覧（script-globals.txt の AccessClass.as の 6 つ）と同じ名前を渡す。
        var globals = ScriptGlobalList.Parse("globals.txt", string.Join("\n",
            new[] { "temp0", "temp1", "temp2", "temp3", "areaNL", "flag" }.Select(name => "ReplayLogProbe.as " + name)));
        var results = new Translator(typeof(AsOps).Assembly).TranslateSet(sources.Keys.Select(key => asts[key]).ToArray(), globals);
        var failed = results.Where(r => !r.Success).SelectMany(r => r.Diagnostics).ToArray();
        if (failed.Length > 0) throw new InvalidOperationException("生成に失敗しました:\n" + string.Join("\n", failed.Select(d => d.ToString())));
        return GenerationTests.CompileSet(results.Select(r => r.Code!));
    });

    private static object New(string className, params object?[] arguments) =>
        AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated." + className, throwOnError: true)!), new FlashEnvironment(), arguments)!;

    private static object? Path3(object? value, params string[] names) => names.Aggregate(value, AsOps.Get);

    [Fact]
    public void FontClassのTextBmpは空でない文字列で文字の幅と2の画像を返す()
    {
        // FontClass.pcode 1258-1265: _loc7_ + 2 → convert_i → dup → setlocal 7 → 0 と比べる（ifne）。幅 12 + 10 + 2 = 24（FFDec の文は 2×20）。
        var font = New("FontProbe");
        var image = (BitmapData)AsOps.Call(font, "TextBmp", "AB", 0)!;
        Assert.Equal((24, 20), (image.width, image.height));
        // 行に無い文字だけなら幅 0 + 2。空の文字列は別の枝の 2×20。
        var none = (BitmapData)AsOps.Call(font, "TextBmp", "Z", 0)!;
        Assert.Equal((2, 20), (none.width, none.height));
        var empty = (BitmapData)AsOps.Call(font, "TextBmp", "", 0)!;
        Assert.Equal((2, 20), (empty.width, empty.height));
    }

    [Fact]
    public void goldGetとgoldGet2は桁ごとの数だけ音を待たせ支払いでは待たせない()
    {
        // PlayScreen.pcode 15974-15997・16149-16172: 引いた値を格納してから 100・10 で割る。1234 は 4・3・2・1 回で計 10 回
        // （FFDec の文は 219,969 回）。−100 は桁がどれも 0 以下で 0 回（同 10,900 回）。
        foreach (var name in new[] { "goldGet", "goldGet2" })
        {
            var gold = New("GoldProbe");
            AsOps.Call(gold, name, 1234);
            Assert.Equal(Enumerable.Range(0, 10).Select(i => (object?)(double)i), GeneratorCorpus.Elements(Path3(gold, "snds", "delays")));
            Assert.Equal(1234d, ((AsArray)AsOps.Get(gold, "quest_point")!)[27]);
            var pay = New("GoldProbe");
            AsOps.Call(pay, name, -100);
            Assert.Empty(GeneratorCorpus.Elements(Path3(pay, "snds", "delays")));
        }
    }

    [Fact]
    public void Summonの置き場所の探索は塞がっていると広さを9から50へ広げて43回試す()
    {
        // Summon.pcode 1060-1067: _loc11_ + 1 → convert_i → dup → setlocal 11 → 50 と比べる（ifngt）。8 から始めて 51 で止めるので 43 回の試しで
        // 乱数を 86 回引き、count を 0 にする（FFDec の文は 1 回の試し・2 回）。
        var summon = New("SummonProbe", false);
        AsOps.Call(summon, "run");
        Assert.Equal(86d, Path3(summon, "myparent", "MTrand", "calls"));
        Assert.Equal(0d, AsOps.Get(summon, "count"));
        Assert.Equal((10d, 10d), (AsOps.Get(summon, "mx"), AsOps.Get(summon, "my")));
        // 空いていれば、最初の場所で決まり、乱数を引かない。
        var free = New("SummonProbe", true);
        AsOps.Call(free, "run");
        Assert.Equal(0d, Path3(free, "myparent", "MTrand", "calls"));
        Assert.Equal(5d, AsOps.Get(free, "count"));
    }

    [Fact]
    public void KrakenPartsのhandMove2は足3から11の角度を0から359に保つ()
    {
        // KrakenParts.pcode 3089-3096: _loc5_ + _loc4_ → convert_i → dup → setlocal 5 → 360 と比べる（ifnge）。足 0 は trot（300）。
        // FFDec の文は 300 の次に −15 を読む（原作の MyMath では RangeError #1125）。
        var forward = New("KrakenProbe", 150);
        AsOps.Call(forward, "run");
        Assert.Equal(new object?[] { 300d, 345d, 30d, 75d, 120d, 165d, 210d, 255d, 300d, 345d },
            GeneratorCorpus.Elements(Path3(forward, "myparent", "myMath", "angles")));
        var backward = New("KrakenProbe", 0);
        AsOps.Call(backward, "run");
        Assert.Equal(new object?[] { 300d, 255d, 210d, 165d, 120d, 75d, 30d, 345d, 300d, 255d },
            GeneratorCorpus.Elements(Path3(backward, "myparent", "myMath", "angles")));
    }

    [Fact]
    public void PutLightningSCとPutMeteorSCのputは角度を50ずつ回して0から359に保つ()
    {
        // PutLightningSC.pcode 182-189（subtract → 0 と比べる ifnlt）・PutMeteorSC.pcode 182-189（add → 360 と比べる ifnge）。
        // FFDec の文は 2 本目から 580（Lightning）・−220（Meteor）を読む（原作の MyMath では RangeError #1125）。
        var lightning = New("LightningProbe");
        Assert.Equal(true, AsOps.Call(lightning, "put"));
        Assert.Equal(new object?[] { 270d, 220d, 170d, 120d, 70d, 20d, 330d, 280d, 230d, 180d },
            GeneratorCorpus.Elements(Path3(lightning, "myparent", "myMath", "angles")));
        var meteor = New("MeteorProbe");
        Assert.Equal(true, AsOps.Call(meteor, "put"));
        Assert.Equal(new object?[] { 90d, 140d, 190d, 240d, 290d, 340d, 30d, 80d, 130d, 180d },
            GeneratorCorpus.Elements(Path3(meteor, "myparent", "myMath", "angles")));
        Assert.Equal(1d, Path3(meteor, "user", "move_mode"));
    }

    [Fact]
    public void damageSetの反射の率は攻撃側の反射の基礎を1回引いて正のときだけ入る()
    {
        // PlayScreen.pcode 12498-12507: _loc23_ − REFLECTbase → convert_i → dup → setlocal 23 → 0 と比べる（ifnle）。
        // 30 − 10 = 20 で入る（FFDec の文は 19）。30 − 30 = 0 で入らない（同 −1 で入る）。
        var probe = New("ReflectProbe");
        Assert.Equal(new object?[] { true, 20d }, GeneratorCorpus.Elements(AsOps.Call(probe, "reflect", New("StatProbe", 0, 30, 0), New("StatProbe", 0, 10, 0))));
        Assert.Equal(new object?[] { false, 0d }, GeneratorCorpus.Elements(AsOps.Call(probe, "reflect", New("StatProbe", 0, 30, 0), New("StatProbe", 0, 30, 0))));
    }

    [Fact]
    public void damageSetの吸収の量は率を1回掛けて正のときだけ入る()
    {
        // PlayScreen.pcode 12741-12752: _loc42_ × (DRAIN / 100) → convert_d → dup → setlocal 42 → 0 と比べる（ifngt）。
        // 100 × 0.5 = 50 で入る。量が負（−10 × 0.5）なら入らない（FFDec の文は ×(0.5 > 0) で −10 のまま入る）。
        var probe = New("DrainProbe");
        Assert.Equal(new object?[] { true, 50d }, GeneratorCorpus.Elements(AsOps.Call(probe, "drain", 100, New("StatProbe", 0, 0, 5), New("ShotProbe", 50))));
        Assert.Equal(new object?[] { false, -5d }, GeneratorCorpus.Elements(AsOps.Call(probe, "drain", -10, New("StatProbe", 0, 0, 5), New("ShotProbe", 50))));
    }

    [Fact]
    public void CharaのwallEscapeとStrongHoldのsetCheckは升ごとに1回だけ確かめる()
    {
        // Chara.pcode 1965-1980・StrongHold.pcode 625-639: 確かめの結果を Boolean へ足して（convert_b → dup → setlocal）false と比べる（ifne）。
        // 呼出しは 1 回（FFDec の文は 2 回。結果の真偽は同じ）。
        var wall = New("WallProbe", true);
        AsOps.Call(wall, "run");
        Assert.Equal(1d, AsOps.Call(AsOps.Get(wall, "grid"), "calls"));
        Assert.Equal((216d, 216d, false), (AsOps.Get(wall, "x"), AsOps.Get(wall, "y"), AsOps.Get(wall, "die_flag")));
        var hold = New("HoldProbe", true);
        Assert.Equal(true, AsOps.Call(hold, "setCheck"));
        Assert.Equal(1d, AsOps.Call(AsOps.Get(hold, "grid"), "calls"));
        var blocked = New("HoldProbe", false);
        Assert.Equal(false, AsOps.Call(blocked, "setCheck"));
        Assert.Equal(1d, AsOps.Call(AsOps.Get(blocked, "grid"), "calls"));
    }

    [Fact]
    public void PlayScreenのmainFuncは繰り返しの後に画像を1回unlockして返る()
    {
        // PlayScreen.pcode 8044-8049（ofs2008: p < pmax なら本体 ofs015f へ）→ 8050-8084（リプレイの表示・カーソル・unlock）→ 8086
        // （jump ofs2087）→ 8105-8106（returnvoid）。kaidan_flag の break の道（6220-6237: kaidan_flag = false・unlock・returnvoid）は
        // 通らないので、kaidan_flag は立ったまま。FFDec の文は本体の終わりから繰り返しへ戻り、unlock を止まらずに呼ぶ。
        foreach (bool replay in new[] { false, true })
        {
            var loop = New("LoopProbe", replay);
            AsOps.Call(loop, "run", 3);
            Assert.Equal((3d, 1d, true), (AsOps.Get(loop, "steps"), Path3(loop, "img", "unlocks"), AsOps.Get(loop, "kaidan_flag")));
            Assert.Equal(replay ? 1d : 0d, Path3(loop, "myRePlay", "views"));
        }
    }

    [Fact]
    public void EndingImageのsepiaToneは輝度をintにしてから色を作る()
    {
        // EndingImage.pcode 5078-5126: 輝度の式 → convert_i → _loc8_・_loc7_・_loc6_・_loc5_（どれも convert_i）→ 各色も convert_i。
        // (0,3,0) の輝度 1.759833 は 1 になり (60,50,30)（FFDec の * の宣言では (61,51,30)）。3×3 の全部の画素へ書く。
        var environment = new FlashEnvironment();
        var image = new BitmapData(environment, 3, 3, false, 0x000300u);
        var sepia = AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.SepiaProbe", throwOnError: true)!), environment)!;
        var result = (BitmapData)AsOps.Call(sepia, "run", image)!;
        Assert.Same(image, result);
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++)
                Assert.Equal(0x3C321Eu, result.getPixel(x, y));
    }

    [Fact]
    public void AccessClassのgamestartはquestが空かundefinedなら初期値の40件を入れる()
    {
        // 意図差分（2026-12-02 ユーザー決定）: 初期化（gameclear。AccessClass.as:1139-1149）は quest を "" にし、続く mapload（:1216-1224）は
        // quest を "/" で 40 件に分けて読む。初期値は当てた :441 の文字列（原作の文を写さない）。空でない quest は入れ替えない。
        string initial = Lines("AccessClass.as", 441, 441).Split('"')[1];
        Assert.Equal(40, initial.Split('/').Length);
        Assert.Equal(initial, AsOps.Call(New("QuestProbe"), "gamestart"));
        var cleared = New("QuestProbe");
        AsOps.Set(Path3(cleared, "main", "mso", "data"), "quest", "");
        Assert.Equal(initial, AsOps.Call(cleared, "gamestart"));
        var kept = New("QuestProbe");
        AsOps.Set(Path3(kept, "main", "mso", "data"), "quest", "1,0/0,0");
        Assert.Equal("1,0/0,0", AsOps.Call(kept, "gamestart"));
    }

    // ---- うしの会話（intent Cow.as:305。plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 3） ----

    private static object Cow(string avatar, int roll, int x = 0, int y = 0) => New("CowProbe", avatar, roll, x, y);

    [Fact]
    public void CowのtalkGetはうしの姿で会話データが無ければ空の文を返し鳴き声だけにする()
    {
        // 意図差分（2026-12-04 ユーザー決定）: うしの会話データ talkData[100] は、inishieFirst.xml の talkdata に 100 番の行が無く空の配列
        // （Language.as:25-51）。うしの姿（avatar_str の 5 文字目が "2"。AvatarChange.as:37-40）の talkGet は undefined を String の変数へ
        // 入れた null を返し（差分の前）、PlayScreen.talkSet（:4624-4633）が TalkDialog を開いて :103 の substr で TypeError #1009 になる。
        // 空の文なら talkSet は会話を開かない。頭の動き（head_cry）と鳴き声（nextInt(500) が 0 でなければ 121、0 なら 122）は原作のまま。
        var cow = Cow("Nw0y2", 1);
        Assert.Equal("", AsOps.Call(cow, "talkGet"));
        Assert.Equal(new object?[] { "cry", 121d }, GeneratorCorpus.Elements(Path3(cow, "head", "calls")));
        var rare = Cow("Nw0y2", 0);
        Assert.Equal("", AsOps.Call(rare, "talkGet"));
        Assert.Equal(new object?[] { "cry", 122d }, GeneratorCorpus.Elements(Path3(rare, "head", "calls")));
        // 文があればその文（(1080,288) のうしは talk_data[1]、ほかは [2]、1/500 は [3]）。うしの姿でないときは原作のまま空の文。
        foreach (var (roll, x, y, index) in new[] { (1, 1080, 288, 1), (1, 1080, 312, 2), (0, 0, 0, 3) })
        {
            var talking = Cow("Nw0y2", roll, x, y);
            AsOps.SetIndex(AsOps.Get(talking, "talk_data"), index, "もー");
            Assert.Equal("もー", AsOps.Call(talking, "talkGet"));
        }
        var person = Cow("Nw0y", 1);
        AsOps.SetIndex(AsOps.Get(person, "talk_data"), 2, "もー");
        Assert.Equal("", AsOps.Call(person, "talkGet"));
    }

    // ---- ザイーガの品（intent AccessClass.as:777。plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 4） ----

    // 手書き版（C:\Game\inishieClon の Scripts/Items/ZaeegaItemGenerator.cs）のプール。Wiki の値段表の記録からの推定（原作の素材でない）。
    // 装備（ノーマル帯。RP の付くレア帯は除く）・契約書・巻物・タウンポータル・こころえの順。割合は 100 のうち 70・10・12・3・5。
    private static readonly int[][] ZaeegaPools =
    [
        [800, 820, .. Enumerable.Range(900, 12), .. Enumerable.Range(1000, 16), .. Enumerable.Range(1100, 12), .. Enumerable.Range(1200, 12),
         .. Enumerable.Range(1300, 15), .. Enumerable.Range(1400, 18), .. Enumerable.Range(1500, 14)],
        [1610, 1631, 1632, 1660, 1680, 1690, 1710, 1740],
        [.. Enumerable.Range(500, 7)],
        [400],
        [.. Enumerable.Range(420, 5)],
    ];

    private static readonly int[] ZaeegaBounds = [70, 80, 92, 95, 100];

    // 今の回数 count の zaeega の枝を種 seed で回す。枝の終わり（AccessClass.as:779 の intent）が今の階の写しへ品を足すので、写し（zitem が ""）の
    // ある置き場を持たせる。
    private static object? ZaeegaRun(int count, double seed)
    {
        var environment = new FlashEnvironment { Save = new MemorySave() };
        var floor = new AsObject();
        AsOps.Set(floor, "zitem", "");
        AsOps.Set(SharedObject.getLocal(environment, "InishieReplayLog", "/").data, "floor", floor);
        var probe = AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.ZaeegaProbe", throwOnError: true)!), environment, count)!;
        return AsOps.Call(probe, "run", seed);
    }

    [Fact]
    public void ザイーガの品は種ごとに手書き版のプールと割合から選び装備と契約書にOPを4か5個付け回数を1足す()
    {
        // 意図差分（2026-12-04 ユーザー決定「手動移植版を参考にして同様に修正」）: 原作の疑似サーバは品をいつも "1,,"（スモールライフポーション）、
        // zcnt をいつも 1 で返す。当てた枝は、種 seedAC の MTrandom で割合（nextInt(100)）→ プールの品（nextInt(長さ)）を引き、装備と契約書は
        // OP の数（nextInt(2) + 4）を引いて optionSet へ同じ MTrandom を渡す（"品番," + optionSet の戻り ",OP" = "品番,,OP"）。ほかは "品番,,"。
        // 記録係の optionSet は ",品番:OP の数:次の nextInt(1000)" を返す。
        // 期待値は MT19937 の写し（Mt19937MapRandom。原作 MTrandom と一致することは GenerationTests が確かめる）で同じ順に引いた値。
        var counts = new int[ZaeegaBounds.Length];
        for (int seed = 0; seed < 1000; seed++)
        {
            var random = new Mt19937MapRandom(seed);
            int roll = random.NextInt(100);
            int category = Array.FindIndex(ZaeegaBounds, bound => roll < bound);
            int[] pool = ZaeegaPools[category];
            int no = pool[random.NextInt(pool.Length)];
            string expected = category <= 1 ? $"{no},,{no}:{random.NextInt(2) + 4}:{random.NextInt(1000)}" : $"{no},,";
            var data = ZaeegaRun(3, seed);
            Assert.Equal(expected, AsOps.Get(data, "item"));
            Assert.Equal("zaeega", AsOps.Get(data, "mode"));
            counts[category]++;
        }
        // 1000 の種で 5 つの区分を全部通る。
        Assert.All(counts, count => Assert.True(count > 0));
        // zcnt は今の zaeega_cnt + 1（Main.accessEnd :776 が zaeega_cnt へ入れ、Zaeega.talkGet :44 の 10 回の上限が効く）。
        Assert.Equal(4d, AsOps.ToNumber(AsOps.Get(ZaeegaRun(3, 7d), "zcnt")));
        Assert.Equal(10d, AsOps.ToNumber(AsOps.Get(ZaeegaRun(9, 7d), "zcnt")));
    }

    // ---- マップの表示範囲の段のキー（intent Main.as:81・:458。plan 2026-12-03-wide-map-view の W4・§1.3） ----

    private static void KeyDown(object probe, uint keyCode, bool alt = false) =>
        AsOps.Call(probe, "KeyDownFunc", new KeyboardEvent(KeyboardEvent.KEY_DOWN, keyCode: keyCode, altKey: alt));

    [Fact]
    public void KeyDownFuncは段のキー240から243でview_levelを変えほかのキーでは変えない()
    {
        // 意図差分（plan の W4）: view_level は起動のとき 0 で、keyCode 240 + 段 の KEY_DOWN で段になる。範囲の外（239・244）と原作が見るキーでは変わらない。
        var probe = New("KeyProbe");
        Assert.Equal(0d, AsOps.Get(probe, "view_level"));
        foreach (int level in new[] { 3, 1, 2, 0, 2 })
        {
            KeyDown(probe, (uint)(240 + level));
            Assert.Equal((double)level, AsOps.Get(probe, "view_level"));
        }
        foreach (uint other in new uint[] { 239, 244, 0, 38, 49, 18, 32, 27 })
        {
            KeyDown(probe, other);
            Assert.Equal(2d, AsOps.Get(probe, "view_level"));
        }
        KeyDown(probe, 0, alt: true);
        Assert.Equal(2d, AsOps.Get(probe, "view_level"));
    }

    [Fact]
    public void 段のキーはKeyDownFuncの元の動きを変えない()
    {
        // 原作 Main.as:378-462: 上（38）・右（39）は arrow_key へ 1・2 を足し（:381-394・:409-412）、数字 1〜4（49〜52）は num_key（:413-416）、
        // Esc（27）は esc_key（:417-420）、Alt（altKey か 18）は arrow_key = 0（:458-461）。段のキーは、これらの値を変えない（押したままの
        // 移動を止めない）。
        var probe = New("KeyProbe");
        KeyDown(probe, 38);
        KeyDown(probe, 39);
        KeyDown(probe, 38);   // 押したままの自動リピートは足さない
        KeyDown(probe, 50);
        Assert.Equal((3d, 2d, false), (AsOps.Get(probe, "arrow_key"), AsOps.Get(probe, "num_key"), AsOps.Get(probe, "esc_key")));
        KeyDown(probe, 243);
        Assert.Equal((3d, 2d, false, 3d), (AsOps.Get(probe, "arrow_key"), AsOps.Get(probe, "num_key"), AsOps.Get(probe, "esc_key"), AsOps.Get(probe, "view_level")));
        KeyDown(probe, 27);
        Assert.Equal((3d, true), (AsOps.Get(probe, "arrow_key"), AsOps.Get(probe, "esc_key")));
        // Alt の旗のある段のキー（Host は旗なしで足すが、同じ行の 2 つの文はどちらも働く）と、Alt のキー。
        KeyDown(probe, 241, alt: true);
        Assert.Equal((0d, 1d), (AsOps.Get(probe, "arrow_key"), AsOps.Get(probe, "view_level")));
        KeyDown(probe, 40);
        KeyDown(probe, 18);
        Assert.Equal((0d, 1d, 2d), (AsOps.Get(probe, "arrow_key"), AsOps.Get(probe, "view_level"), AsOps.Get(probe, "num_key")));
    }

    [Fact]
    public void KeyDownFuncは原作のリプレイの再生中は段のキーを受けない()
    {
        // 意図差分（plan 2026-12-05-original-replay §1.4）: 再生中 = myPlayScreen が null でなく、その replay_flag が真。段はログの段の字が決める。
        // ほかのキーの動きは再生中も変わらない。
        var probe = New("KeyProbe");
        var screen = new AsObject();
        AsOps.Set(screen, "replay_flag", true);
        AsOps.Set(probe, "myPlayScreen", screen);
        KeyDown(probe, 242);
        KeyDown(probe, 38);
        Assert.Equal((0d, 1d), (AsOps.Get(probe, "view_level"), AsOps.Get(probe, "arrow_key")));
        AsOps.Set(screen, "replay_flag", false);
        KeyDown(probe, 242);
        Assert.Equal(2d, AsOps.Get(probe, "view_level"));
        AsOps.Set(screen, "replay_flag", true);
        KeyDown(probe, 240);
        Assert.Equal(2d, AsOps.Get(probe, "view_level"));
        AsOps.Set(probe, "myPlayScreen", null);
        KeyDown(probe, 241);
        Assert.Equal(1d, AsOps.Get(probe, "view_level"));
    }

    // ---- 原作のリプレイの段の字（intent RePlay.as:17・:68・:147・:240。plan 2026-12-05-original-replay §1.4） ----
    // 期待値は原作の recording（RePlay.as:76-156）・rePlaying（:168-292）の行と、段 0〜3 = w〜z から手で作った。

    // 1 フレームを記録する: PlayScreen の代わりへ frame・マウス・段と、ほかの値（キー・mouse_flag）を入れてから recording。
    private static void Record(object probe, int frame, int mouseX, int mouseY, int level, params (string Name, object? Value)[] values)
    {
        var parent = AsOps.Get(probe, "myparent")!;
        Put(parent, ("frame", frame), ("mouse_x", mouseX), ("mouse_y", mouseY));
        AsOps.Set(AsOps.Get(parent, "Main"), "view_level", level);
        Put(parent, values);
        AsOps.Call(probe, "recording");
    }

    // 送るログの形（PlayScreen.as:5726・:5892 の playlog.join(">")）。
    private static string PlayLog(object probe) => (string)AsOps.Call(AsOps.Get(probe, "playlog"), "join", ">")!;

    // 1 フレームを再生する: frame を入れて rePlaying。戻りは PlayScreen の代わり。
    private static object Replayed(object probe, int frame)
    {
        var parent = AsOps.Get(probe, "myparent")!;
        AsOps.Set(parent, "frame", frame);
        AsOps.Call(probe, "rePlaying");
        return parent;
    }

    private static object? Level(object parent) => Path3(parent, "Main", "view_level");

    [Fact]
    public void recordingは段が前のフレームと違うときと階の頭のフレームに段の字を足す()
    {
        // 段 0〜3 は w〜z。原作の字（矢印・数字・M: RePlay.as:97-146）の後に足し、段だけが変わったフレームも ",,y" の形に保つ（:147 で "" に
        // しない。後に足すと "y" になり、再生の split(",") の 1 つ目〔mouse_x〕が int("y") = 0 になる: :177・:185-188）。
        var probe = New("RePlayLevelProbe");
        Record(probe, 0, 100, 50, 0);                                          // 階の頭: 前の段は −1（reSet）なので段 0 も書く
        Record(probe, 1, 100, 50, 0);                                          // 変わらない: ",," → ""
        Record(probe, 2, 100, 50, 2);                                          // 段だけ
        Record(probe, 3, 100, 50, 2, ("arrow_key", 1));                        // 矢印だけ（段は書かない）
        Record(probe, 4, 120, 50, 3, ("num_key", 2));                          // マウス・数字・段
        Record(probe, 5, 120, 50, 1, ("num_key", -1), ("mouse_flag", true));   // M・段
        Record(probe, 6, 120, 50, 1);
        Assert.Equal("100,50,w>>,,y>,,b>120,,2z>,,Mx>", PlayLog(probe));
        // 次の階（reSet の後の frame 0）は、段が前の階の終わりと同じでも書く。
        AsOps.Call(probe, "reSet");
        Record(probe, 0, 120, 50, 1, ("arrow_key", 0), ("mouse_flag", false));
        Record(probe, 1, 120, 50, 1);
        Assert.Equal("120,50,x>", PlayLog(probe));
    }

    [Fact]
    public void rePlayingはログの段の字でMainのview_levelを記録したフレームの段にする()
    {
        // 記録したログを、別の段（タイトルで選んだ段 2）から再生する。各フレームのマウス・矢印・mouse_flag・段が記録の時と同じ。
        var states = new (int X, int Y, int Level, int Arrow, bool Mouse)[]
        {
            (100, 50, 0, 0, false), (100, 50, 0, 0, false), (100, 50, 2, 0, false), (130, 70, 2, 3, false), (130, 70, 3, 3, true),
            (140, 70, 1, 3, true), (140, 70, 1, 0, false), (140, 70, 0, 0, false),
        };
        var recorder = New("RePlayLevelProbe");
        for (int frame = 0; frame < states.Length; frame++)
            Record(recorder, frame, states[frame].X, states[frame].Y, states[frame].Level, ("arrow_key", states[frame].Arrow), ("mouse_flag", states[frame].Mouse));
        var player = New("RePlayLevelProbe");
        AsOps.Set(AsOps.Get(AsOps.Get(player, "myparent"), "Main"), "view_level", 2);
        AsOps.Call(player, "load", PlayLog(recorder));
        for (int frame = 0; frame < states.Length; frame++)
        {
            var parent = Replayed(player, frame);
            var (x, y, level, arrow, mouse) = states[frame];
            Assert.Equal(((double)x, (double)y, (double)level, (double)arrow, mouse),
                (AsOps.Get(parent, "mouse_x"), AsOps.Get(parent, "mouse_y"), Level(parent), AsOps.Get(parent, "arrow_key"), AsOps.Get(parent, "mouse_flag")));
        }
    }

    [Fact]
    public void 段の字は原作の字と当たらず原作の字は段を変えない()
    {
        // w〜z は int(字) が 0（NaN）で数字キーにならず（RePlay.as:240-244）、arrow_word.indexOf が −1 で矢印にならない（:245-249）。S・空白・Q・
        // E・D・#・M でもない（:198-239）。原作の字だけのフレーム（矢印 c・数字 3・S・空白・Q・E・D・#・M）は段を変えず、今のとおり効く。
        for (int level = 0; level < 4; level++)
        {
            var probe = New("RePlayLevelProbe");
            var parent = AsOps.Get(probe, "myparent")!;
            AsOps.Set(AsOps.Get(parent, "Main"), "view_level", 7);
            AsOps.Call(probe, "load", ",," + "wxyz"[level] + ">,,c3S QED#M");
            Replayed(probe, 0);
            Assert.Equal((double)level, Level(parent));
            Assert.Equal((-1d, 0d, false, false, false, false, false, false, false, -1d, -1d),
                (AsOps.Get(parent, "num_key"), AsOps.Get(parent, "arrow_key"), AsOps.Get(parent, "shift_key"), AsOps.Get(parent, "space_key"),
                    AsOps.Get(parent, "Q_key"), AsOps.Get(parent, "E_key"), AsOps.Get(parent, "delete_key"), AsOps.Get(parent, "esc_key"),
                    AsOps.Get(parent, "mouse_flag"), AsOps.Get(parent, "mouse_x"), AsOps.Get(parent, "mouse_y")));
            Replayed(probe, 1);
            Assert.Equal((double)level, Level(parent));
            Assert.Equal((3d, 2d, true, true, true, true, true, true, true),
                (AsOps.Get(parent, "num_key"), AsOps.Get(parent, "arrow_key"), AsOps.Get(parent, "shift_key"), AsOps.Get(parent, "space_key"),
                    AsOps.Get(parent, "Q_key"), AsOps.Get(parent, "E_key"), AsOps.Get(parent, "delete_key"), AsOps.Get(parent, "esc_key"),
                    AsOps.Get(parent, "mouse_flag")));
        }
    }

    // ---- マップの表示範囲のマウスの切り替え（intent PlayScreen.as・PlayerChara.as:149・ThrowItem.as:87-93。plan 2026-12-03-wide-map-view §1.4） ----
    // 期待値は Host の式（ViewRange.FieldMouse。表示と同じ式であることの確かめ）と、手で計算した値。

    // 段 level の PlayScreen の代わり。カメラ (240, 120)・マウス (200, 100) で :1327-1328 を通した後（ui_m = (200, 100)。段 3 の fm は
    // 表示の左上 (0, 0) + (400, 200) − (240, 120) = (160, 80)）。
    private static object ViewMouse(int level)
    {
        var probe = New("ViewMouseProbe", level);
        Put(probe, ("field_x", 240), ("field_y", 120), ("mouse_x", 200), ("mouse_y", 100));
        AsOps.Call(probe, "aim");
        return probe;
    }

    private static void Put(object target, params (string Name, object? Value)[] values)
    {
        foreach (var (name, value) in values) AsOps.Set(target, name, value);
    }

    private static (object?, object?) Pair(object? target, string x, string y) => (AsOps.Get(target, x), AsOps.Get(target, y));

    [Fact]
    public void viewMouseはHostのFieldMouseと同じ値を返す()
    {
        // plan §1.2 の式: 段 0 は p、ほかは 表示の左上（マップの端で止める）+ int(p × num / den) − f。x は half 240、y は 180。
        // カメラは原作の止めの中（x は 0..816、y は 0..936: PlayScreen.as:1828-1843）。マウスは窓の外（負・480 以上）も含める。
        var cameras = new[] { (0, 0), (1, 1), (100, 100), (240, 120), (500, 700), (815, 935), (816, 936), (0, 936), (816, 0) };
        foreach (int level in new[] { 0, 1, 2, 3 })
        {
            var probe = New("ViewMouseProbe", level);
            foreach (var (fx, fy) in cameras)
                foreach (int p in new[] { -50, -3, -1, 0, 1, 2, 7, 239, 240, 359, 360, 479, 480, 600 })
                {
                    var expected = ViewRange.FieldMouse(p, p, fx, fy, level);
                    Assert.Equal((double)expected.X, AsOps.Call(probe, "viewMouse", p, fx, 240));
                    Assert.Equal((double)expected.Y, AsOps.Call(probe, "viewMouse", p, fy, 180));
                }
        }
    }

    [Fact]
    public void マウスの升は段0では元の式で段3ではマップ用のマウスで決まる()
    {
        // :1327-1328。段 0: mx = (200 + 240) / 24 = 18、my = (100 + 120) / 24 = 9。ui_m と fm はどちらもマウスの値。
        var plain = ViewMouse(0);
        Assert.Equal((18d, 9d), Pair(plain, "mx", "my"));
        Assert.Equal((200d, 100d), Pair(plain, "ui_mx", "ui_my"));
        Assert.Equal((200d, 100d), Pair(plain, "fm_x", "fm_y"));
        // 段 3: fm = (160, 80)（Host の式）。mx = (160 + 240) / 24 = 16、my = (80 + 120) / 24 = 8。mouse_x・mouse_y はそのまま。
        var wide = ViewMouse(3);
        Assert.Equal((160, 80), ViewRange.FieldMouse(200, 100, 240, 120, 3));
        Assert.Equal((160d, 80d), Pair(wide, "fm_x", "fm_y"));
        Assert.Equal((200d, 100d), Pair(wide, "ui_mx", "ui_my"));
        Assert.Equal((16d, 8d), Pair(wide, "mx", "my"));
        Assert.Equal((200d, 100d), Pair(wide, "mouse_x", "mouse_y"));
    }

    [Fact]
    public void ドラッグの離しの範囲は段3の床の枠だけマップ用のマウスで測る()
    {
        // :1355-1358。枠の中心は (xx + 15, yy + 15)。床の枠 (100, 100): 段 0 は |200 − 115|・|100 − 115|、段 3 は fm (160, 80) から。
        // 袋の枠 (400, 60) は段 3 でも mouse_x・mouse_y（UI 用）から。
        var plain = ViewMouse(0);
        Put(plain, ("dragItem", AsOps.Get(plain, "mySelectItemSlot")));
        Assert.Equal(new object?[] { 85d, 15d }, GeneratorCorpus.Elements(AsOps.Call(plain, "dragRange")));
        var wide = ViewMouse(3);
        Put(wide, ("dragItem", AsOps.Get(wide, "mySelectItemSlot")));
        Assert.Equal(new object?[] { 45d, 35d }, GeneratorCorpus.Elements(AsOps.Call(wide, "dragRange")));
        Put(wide, ("dragItem", GeneratorCorpus.Elements(Path3(wide, "myInventory", "myItemSlots"))[0]));
        Assert.Equal(new object?[] { 215d, 25d }, GeneratorCorpus.Elements(AsOps.Call(wide, "dragRange")));
    }

    [Fact]
    public void 段0では区間の頭と死亡画面の行が原作の変数を変えない()
    {
        // 段 0 では、足した変数（pc_ui）への代入だけが動く。mouse_x・mouse_y・PC の写しは、どの行を通っても元の値のまま。
        var probe = ViewMouse(0);
        Put(probe, ("pc_ui_x", 10), ("pc_ui_y", 20), ("ui_mx", 301), ("ui_my", 302), ("fm_x", 401), ("fm_y", 402));
        Put(AsOps.Get(probe, "myPC")!, ("mouse_x", 7), ("mouse_y", 8));
        AsOps.Call(probe, "worldHead");
        AsOps.Call(probe, "dead");
        AsOps.Call(probe, "soul");
        Assert.Equal(true, AsOps.Call(probe, "uiHead"));
        Assert.Equal((200d, 100d), Pair(probe, "mouse_x", "mouse_y"));
        Assert.Equal((7d, 8d), Pair(AsOps.Get(probe, "myPC"), "mouse_x", "mouse_y"));
        Assert.Equal(new object?[] { 200d, 100d, 7d, 8d }, GeneratorCorpus.Elements(Path3(probe, "deadEffect", "seen")));
        Assert.Equal(new object?[] { 200d, 100d, 7d, 8d }, GeneratorCorpus.Elements(Path3(probe, "soulView", "seen")));
        // UI の区間の頭は、段によらず pc_ui へ ui_m を入れる。
        Assert.Equal((301d, 302d), Pair(probe, "pc_ui_x", "pc_ui_y"));
    }

    [Fact]
    public void 段3では世界の区間の頭でマップ用にしUIの区間の頭でUI用へ戻す()
    {
        var probe = ViewMouse(3);
        Put(probe, ("pc_ui_x", 10), ("pc_ui_y", 20));
        Put(AsOps.Get(probe, "myPC")!, ("mouse_x", 7), ("mouse_y", 8));
        // :1468 世界の区間の頭: mouse_x・mouse_y = fm (160, 80)。PC の写し = viewMouse(pc_ui)（前のフレームの UI 用を今のカメラで）。
        AsOps.Call(probe, "worldHead");
        var copy = ViewRange.FieldMouse(10, 20, 240, 120, 3);
        Assert.Equal((-220, -80), copy);
        Assert.Equal((160d, 80d), Pair(probe, "mouse_x", "mouse_y"));
        Assert.Equal(((double)copy.X, (double)copy.Y), Pair(AsOps.Get(probe, "myPC"), "mouse_x", "mouse_y"));
        // :1494 死亡画面（OK のボタンは画面の位置）: PC の写しを UI 用にしてから呼ぶ。mouse_x・mouse_y はマップ用のまま（続く金貨・魂が読む）。
        AsOps.Call(probe, "dead");
        Assert.Equal(new object?[] { 160d, 80d, 200d, 100d }, GeneratorCorpus.Elements(Path3(probe, "deadEffect", "seen")));
        // :2315 deadAction の soulView（画面の位置）: mouse_x・mouse_y を UI 用にしてから呼ぶ。
        AsOps.Call(probe, "soul");
        Assert.Equal(new object?[] { 200d, 100d, 200d, 100d }, GeneratorCorpus.Elements(Path3(probe, "soulView", "seen")));
        // :1846 UI の区間の頭: mouse_x・mouse_y と PC の写しを UI 用へ。pc_ui = ui_m。
        var next = ViewMouse(3);
        AsOps.Call(next, "worldHead");
        Assert.Equal(true, AsOps.Call(next, "uiHead"));
        Assert.Equal((200d, 100d), Pair(next, "mouse_x", "mouse_y"));
        Assert.Equal((200d, 100d), Pair(AsOps.Get(next, "myPC"), "mouse_x", "mouse_y"));
        Assert.Equal((200d, 100d), Pair(next, "pc_ui_x", "pc_ui_y"));
    }

    // ---- 層の印（intent PlayScreen.as:1468・:1846・:1868・:1872・:2315・FadeIn.as:27・DeadEffect.as:61・:72・:76・:93・:114。plan 2026-12-03-wide-map-view
    // §1.5・§1.6、plan 2026-12-05-server-release-wide-fixes §3.1） ----
    // 印 = 空の矩形の fillRect。色 = 0xF90000 + 層 × 16 + 段（層 0 = 世界、1 = 画面、2 = 覆い、3 = 上の世界）。

    private static object?[] Drawn(object? holder) => GeneratorCorpus.Elements(Path3(holder, "img", "calls"));

    private static object?[] Mark(int layer, int level) => ["fill", 0d, 0d, 0d, 0d, (double)(0xF90000 + layer * 16 + level)];

    [Fact]
    public void 段0では層の印を置かず画面の絵への描画は原作の文だけ()
    {
        var probe = ViewMouse(0);
        AsOps.Call(probe, "worldHead");
        AsOps.Call(probe, "dead");
        AsOps.Call(probe, "fading");
        AsOps.Call(probe, "soul");
        AsOps.Call(probe, "uiHead");
        Assert.Equal(new object?[] { "move", "move", "move" }, Drawn(probe));
        // HP バーの 2 行は copyPixels を 1 回ずつ（置き場所は PC の位置 (300, 250) − カメラ (240, 120) から: (56, 112)・(60, 116)）。
        AsOps.Call(probe, "hpBar", 12);
        var bar = Drawn(probe)[3..];
        Assert.Equal(14, bar.Length);
        Assert.Equal(("copy", 56d, 112d), (bar[0], bar[5], bar[6]));
        Assert.Equal(("copy", 12d, 60d, 116d), (bar[7], bar[10], bar[12], bar[13]));
        // フェード: effect_img を塗り（場面の色の表の 1 つ目）、画面の絵へ 480×360 を (0, 0) へ写すだけ。
        var fade = New("FadeProbe", ViewMouse(0));
        Assert.Equal(true, AsOps.Call(fade, "moveAction"));
        Assert.Equal(new object?[] { "fill", 0d, 0d, 480d, 360d, 11d }, GeneratorCorpus.Elements(Path3(fade, "effect_img", "calls")));
        Assert.Equal(new object?[] { "copy", 0d, 0d, 480d, 360d, 0d, 0d }, Drawn(fade));
    }

    [Fact]
    public void 段3では区間の頭とHPバーとフェードへ層の印を置き死亡画面を呼ぶ行には置かない()
    {
        object?[] world = Mark(0, 3), screen = Mark(1, 3);
        // :1468 世界の区間の頭は世界、:1846 UI の区間の頭は画面。
        var probe = ViewMouse(3);
        AsOps.Call(probe, "worldHead");
        AsOps.Call(probe, "uiHead");
        Assert.Equal([.. world, .. screen], Drawn(probe));
        // :1868・:1872 PC の HP バー（UI の区間にある世界の位置の描画）: 行ごとに、前に世界・後に画面。写しの引数は段 0 と同じ。
        var plain = ViewMouse(0);
        AsOps.Call(plain, "hpBar", 12);
        var copies = Drawn(plain);
        probe = ViewMouse(3);
        AsOps.Call(probe, "hpBar", 12);
        Assert.Equal([.. world, .. copies[..7], .. screen, .. world, .. copies[7..], .. screen], Drawn(probe));
        // :1494 死亡画面（move_mode が 0 でない）と :1650（0 のフェード）: 印を置かない（印は DeadEffect.moveAction の中。世界の区間のまま呼ぶ）。
        probe = ViewMouse(3);
        AsOps.Call(probe, "dead");
        Assert.Equal(["move"], Drawn(probe));
        probe = ViewMouse(3);
        AsOps.Call(probe, "fading");
        Assert.Equal(["move"], Drawn(probe));
        // :2315 deadAction の soulView の前で画面。
        probe = ViewMouse(3);
        AsOps.Call(probe, "soul");
        Assert.Equal([.. screen, "move"], Drawn(probe));
        // FadeIn.as:27 階の頭のフェード（世界の区間の effects の中）: 前に覆い、後に世界。段は myparent.Main.view_level（段 1 でも見る）。
        foreach (int level in new[] { 1, 3 })
        {
            var fade = New("FadeProbe", ViewMouse(level));
            Assert.Equal(true, AsOps.Call(fade, "moveAction"));
            Assert.Equal([.. Mark(2, level), "copy", 0d, 0d, 480d, 360d, 0d, 0d, .. Mark(0, level)], Drawn(fade));
            Assert.Equal(new object?[] { "fill", 0d, 0d, 480d, 360d, 11d }, GeneratorCorpus.Elements(Path3(fade, "effect_img", "calls")));
        }
    }

    // DeadEffect.moveAction を mode 0 の 1 回と、mode 1 の 1 回（OK を作って mode 2 へ）・続く mode 2 の 1 回で回し、画面の絵への描画の列を返す。
    private static (object?[] Fade, object?[] Dark, object?[] Ok, object?[] FadeFill) DeadDrawn(int level)
    {
        var fade = New("DeadProbe", New("DeadParentSpy", level), 0);
        Assert.Equal(true, AsOps.Call(fade, "moveAction"));
        var dark = New("DeadProbe", New("DeadParentSpy", level), 1);
        Assert.Equal(true, AsOps.Call(dark, "moveAction"));
        var first = Drawn(dark);
        Assert.Equal(2d, AsOps.Get(dark, "move_mode"));
        Assert.Equal(true, AsOps.Call(dark, "moveAction"));
        return (Drawn(fade), first, Drawn(dark)[first.Length..], GeneratorCorpus.Elements(Path3(fade, "effect_img", "calls")));
    }

    [Fact]
    public void DeadEffectは段0では層の印を置かず画面の絵への描画は原作の文だけ()
    {
        // 暗転は 480×360 を (0, 0) へ。倒れた物は (288, 0) から 24×30 を PC の位置 (300, 250) − カメラ (240, 120) = (60, 130) へ。文字は 60×12 を
        // (216, yy) へ（yy は呼ぶたびに 1 増える: :102-105）。OK は 40×16 を (240 − 40 / 2, 220) = (220, 220) へ（:69-70・:93）。
        var (fade, dark, ok, fill) = DeadDrawn(0);
        Assert.Equal(new object?[] { "fill", 0d, 0d, 480d, 360d, 22d }, fill);
        object?[] veil = ["copy", 0d, 0d, 480d, 360d, 0d, 0d], body = ["copy", 288d, 0d, 24d, 30d, 60d, 130d];
        Assert.Equal([.. veil, .. body, "copy", 0d, 0d, 60d, 12d, 216d, 81d], fade);
        Assert.Equal([.. veil, .. body, "copy", 0d, 0d, 60d, 12d, 216d, 81d], dark);
        Assert.Equal([.. veil, "copy", 0d, 0d, 40d, 16d, 220d, 220d, .. body, "copy", 0d, 0d, 60d, 12d, 216d, 82d], ok);
    }

    [Fact]
    public void DeadEffectは段3で暗転の前に覆いとOKと文字の前に画面の印を置き後に世界へ戻す()
    {
        // 暗転（:61・:72・:76）は覆い、OK（:93）と文字（:114）は画面、倒れた物（:112）は世界。写しの引数は段 0 と同じ。段 1 でも見る。
        var (fade0, dark0, ok0, fill0) = DeadDrawn(0);
        foreach (int level in new[] { 1, 3 })
        {
            object?[] world = Mark(0, level), screen = Mark(1, level), cover = Mark(2, level);
            var (fade, dark, ok, fill) = DeadDrawn(level);
            Assert.Equal(fill0, fill);
            Assert.Equal([.. cover, .. fade0[..7], .. world, .. fade0[7..14], .. screen, .. fade0[14..], .. world], fade);
            Assert.Equal([.. cover, .. dark0[..7], .. world, .. dark0[7..14], .. screen, .. dark0[14..], .. world], dark);
            Assert.Equal([.. cover, .. ok0[..7], .. world, .. screen, .. ok0[7..14], .. world, .. ok0[14..21], .. screen, .. ok0[21..], .. world], ok);
        }
    }

    // ---- HUD へ飛ぶ効果（intent MagicKompas.as・BagGet.as の :13-14・:36 と PlayScreen.as:211 の viewUi。plan 2026-12-05-server-release-wide-fixes §3.2） ----
    // 期待値は Host の式（ViewRange.DisplayTopLeft・VisibleSize。表示と同じ式であることの確かめ）と、手で計算した値。

    // 広い表示でマップの位置 (mapX, mapY) が出ている所の UI の座標: (マップの位置 − 表示の左上) × 480 ÷ 見える幅（高さは 360 ÷ 見える高さ。
    // C# の整数の割り算で 0 方向へ切り捨てる）。段 0 では マップの位置 − カメラ。
    private static (int X, int Y) UiPosition(int mapX, int mapY, int fieldX, int fieldY, int level)
    {
        var (width, height) = ViewRange.VisibleSize(level);
        var (left, top) = ViewRange.DisplayTopLeft(fieldX, fieldY, level);
        return ((mapX - left) * 480 / width, (mapY - top) * 360 / height);
    }

    [Fact]
    public void viewUiはHostの表示の位置をUIの座標へ戻しviewMouseの逆になる()
    {
        // 段 0 は q、ほかは int((q + f − 表示の左上) × den ÷ num)（q は field からの相対）。カメラは viewMouse のテストと同じ（マップの端を含む）。
        var cameras = new[] { (0, 0), (1, 1), (100, 100), (240, 120), (500, 700), (815, 935), (816, 936), (0, 936), (816, 0) };
        Assert.Equal((220, 165), UiPosition(600, 650, 400, 500, 3));
        Assert.Equal((407, 312), UiPosition(1150, 1200, 816, 936, 3));
        foreach (int level in new[] { 0, 1, 2, 3 })
        {
            var probe = New("ViewMouseProbe", level);
            var (width, _) = ViewRange.VisibleSize(level);
            foreach (var (fx, fy) in cameras)
            {
                foreach (int q in new[] { -50, -3, -1, 0, 1, 2, 7, 239, 240, 359, 360, 479, 480, 600 })
                {
                    var ui = UiPosition(q + fx, q + fy, fx, fy, level);
                    Assert.Equal((double)ui.X, AsOps.Call(probe, "viewUi", q, fx, 240));
                    Assert.Equal((double)ui.Y, AsOps.Call(probe, "viewUi", q, fy, 180));
                }
                // 逆: ロジックの画面の中（q が 0〜479・0〜359）の位置を UI の座標へ戻し、その下のマップの位置（viewMouse。Host の FieldMouse）を
                // 読むと q か、その手前の r（= 見える幅 ÷ 480）未満の所。
                foreach (int q in new[] { 0, 1, 2, 7, 239, 240, 359 })
                {
                    var back = ViewRange.FieldMouse((int)(double)AsOps.Call(probe, "viewUi", q, fx, 240)!,
                        (int)(double)AsOps.Call(probe, "viewUi", q, fy, 180)!, fx, fy, level);
                    Assert.InRange((q - back.X) * 480, 0, width - 1);
                    Assert.InRange((q - back.Y) * 480, 0, width - 1);
                }
            }
        }
    }

    // 画面の絵への描画の記録（効果の img は BitmapData の型なので ImgSpy を使えない）: fillRect は矩形と色、copyPixels は元の矩形と置き場所。
    private sealed class DrawLog : IFlashDrawRecorder
    {
        public List<(BitmapData Target, string Call)> Calls { get; } = new();

        public void CopyPixels(BitmapData target, BitmapData source, PixelRegion sourceRect, int destX, int destY, BitmapData? alpha, int alphaX, int alphaY,
            bool mergeAlpha) =>
            Calls.Add((target, $"copy {sourceRect.XMin},{sourceRect.YMin},{sourceRect.XMax - sourceRect.XMin},{sourceRect.YMax - sourceRect.YMin} → {destX},{destY}"));

        public void FillRect(BitmapData target, PixelRegion rect, uint color) =>
            Calls.Add((target, $"fill {rect.XMin},{rect.YMin},{rect.XMax},{rect.YMax} {color:X6}"));
    }

    private static string FlyMark(int layer, int level) => $"fill 0,0,0,0 {0xF90000 + layer * 16 + level:X6}";

    // 段 level・カメラ・PC の位置で効果（ItemName.as:613・:623 と同じく親と PC を渡す）を作り、moveAction を frames 回まわす。始点（構築の後の
    // x・y）と、回ごとの戻りと画面の絵への描画の列を返す。
    private static ((object? X, object? Y) Start, List<(object? Alive, string[] Drawn)> Frames) Fly(string effect, int level, (int X, int Y) camera,
        (int X, int Y) pc, int frames)
    {
        var log = new DrawLog();
        var environment = new FlashEnvironment { DrawRecorder = log };
        object Construct(string name, params object?[] arguments) =>
            AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated." + name, throwOnError: true)!), environment, arguments)!;
        var parent = Construct("FlyParentProbe", level, camera.X, camera.Y, pc.X, pc.Y);
        var fly = Construct(effect, parent, AsOps.Get(parent, "myPC"));
        var image = AsOps.Get(parent, "img");
        var start = Pair(fly, "x", "y");
        var result = new List<(object?, string[])>();
        for (int i = 0; i < frames; i++)
        {
            log.Calls.Clear();
            var alive = AsOps.Call(fly, "moveAction");
            result.Add((alive, log.Calls.Where(call => ReferenceEquals(call.Target, image)).Select(call => call.Call).ToArray()));
        }
        return (start, result);
    }

    [Theory]
    [InlineData("MagicKompas", "copy 448,138,22,22 → 228,131")]
    [InlineData("BagGet", "copy 512,256,32,32 → 227,171")]
    public void HUDへ飛ぶ効果は段0では原作の始点から飛び描画は原作の文だけ(string effect, string first)
    {
        // 始点は PC の位置 (600, 650) − カメラ (400, 500) = (200, 150)（:13-14）。1 回目は 1/8 だけ行き先（MagicKompas (426, 3)・BagGet (420, 320)）へ
        // 寄せ（x は twips へ 0 の方へ切る）、xx・yy（int）へ写す: MagicKompas は 200 + 28.25・150 − 18.375 → (228, 131)、BagGet は 200 + 27.5・
        // 150 + 21.25 → (227, 171)。
        var (start, frames) = Fly(effect, 0, (400, 500), (600, 650), 1);
        Assert.Equal((200d, 150d), start);
        Assert.Equal(true, frames[0].Alive);
        Assert.Equal(new[] { first }, frames[0].Drawn);
    }

    [Theory]
    [InlineData("MagicKompas")]
    [InlineData("BagGet")]
    public void HUDへ飛ぶ効果は段1と3でPCの表示の位置から画面の層で飛ぶ(string effect)
    {
        // 始点は広い表示で PC が出ている所の UI の座標（Host の式）。飛び方（行き先・置き場所・戻り・終わりの回）は、同じ始点から飛ぶ段 0 と同じで、
        // 描画の前に画面の印・後に世界の印を置く。MagicKompas は 41 回目（count が 0 未満）で quest_point[20] を奇数にして偽を返す（BagGet は
        // quest_lv[14] が 0 のまま真）。カメラは中央・マップの右下の端（段 3 で表示の左上が止まる）・左上の端。
        foreach (int level in new[] { 1, 3 })
            foreach (var (camera, pc) in new[] { ((400, 500), (600, 650)), ((816, 936), (1150, 1200)), ((0, 0), (100, 80)) })
            {
                var ui = UiPosition(pc.Item1, pc.Item2, camera.Item1, camera.Item2, level);
                var (start, frames) = Fly(effect, level, camera, pc, 42);
                Assert.Equal(((double)ui.X, (double)ui.Y), start);
                var (_, plain) = Fly(effect, 0, (0, 0), ui, 42);
                Assert.Equal(plain.Select(frame => frame.Alive), frames.Select(frame => frame.Alive));
                Assert.Equal(plain.Select(frame => frame.Drawn.Prepend(FlyMark(1, level)).Append(FlyMark(0, level)).ToArray()),
                    frames.Select(frame => frame.Drawn));
            }
        Assert.Equal((210, 157), UiPosition(600, 650, 400, 500, 1));
        Assert.Equal((50, 40), UiPosition(100, 80, 0, 0, 3));
        var (_, ends) = Fly(effect, 3, (400, 500), (600, 650), 42);
        Assert.Equal(effect == "MagicKompas" ? 40 : 42, ends.TakeWhile(frame => Equals(frame.Alive, true)).Count());
    }

    // ---- ドラッグ中の品の絵と床の品の乗せた絵・白枠（intent LocateItemSlot.as:180・:188・:195・:200-201・:205 と PlayScreen.as:2106。
    // plan 2026-12-05-server-release-wide-fixes §3.3・E7） ----
    // 床の品の枠（DragProbe。xx・yy は (37, 41)）を ViewMouse(level) の親（カメラ (240, 120)・UI 用のマウス (200, 100)）で描く。期待値は Host の式
    // （ViewRange.FieldMouse）と、手で計算した値。

    private static object Drag(int level, int brands) => New("DragProbe", ViewMouse(level), brands);

    // tipView の段 0 の描画: 品の説明（xx が 240 未満なので右下 (480 − 50, 321 − 20 − 16)）→ 白枠（38×38 を (37 + (24 − 38) / 2, 41 − 7)）→
    // 品の絵 (37, 41) → 属性の絵（その時の xx・yy は (37, 41)）。
    private static object?[] TipDrawn() =>
        ["copy", 0d, 0d, 50d, 20d, 430d, 285d, "copy", 296d, 0d, 38d, 38d, 30d, 34d, "copy", 0d, 0d, 24d, 24d, 37d, 41d, "brand", 37d, 41d, 37d, 41d];

    [Fact]
    public void ドラッグ中の品の絵と乗せた絵と白枠は段0では層の印を置かず描画は原作の文だけ()
    {
        // dragView: 品の絵は UI 用のマウス − 12 = (188, 88) へ。属性の絵も同じ所で、描く間だけ xx・yy をそこへ置き、後で (37, 41) へ戻す（:198-204）。
        foreach (int brands in new[] { 0, 1 })
        {
            var slot = Drag(0, brands);
            AsOps.Call(slot, "dragView");
            object?[] brand = brands == 0 ? [] : ["brand", 188d, 88d, 188d, 88d];
            Assert.Equal(["copy", 0d, 0d, 24d, 24d, 188d, 88d, .. brand], Drawn(slot));
            Assert.Equal((37d, 41d), Pair(slot, "xx", "yy"));
        }
        var tip = Drag(0, 1);
        AsOps.Call(tip, "tipView");
        Assert.Equal(TipDrawn(), Drawn(tip));
        // PlayScreen.as:2106 ドラッグ中の床の品の白枠: 38×38 を (30, 34) へ。
        var probe = ViewMouse(0);
        Put(probe, ("dragItem", Drag(0, 0)));
        AsOps.Call(probe, "dragFrame");
        Assert.Equal(new object?[] { "copy", 296d, 0d, 38d, 38d, 30d, 34d }, Drawn(probe));
    }

    [Fact]
    public void ドラッグ中の品の絵は段1と3でマップ用のマウスの所へ上の世界の層で描き乗せた絵と白枠も上の世界の層()
    {
        // 品の絵と属性の絵の位置は fm − 12（fm は :1327 の viewMouse。Host の ViewRange.FieldMouse と同じ値）。段 3 の fm は (160, 80)、段 1 は
        // (160 + int(200 × 4 / 3) − 240, 60 + int(100 × 4 / 3) − 120) = (186, 73)。
        Assert.Equal((160, 80), ViewRange.FieldMouse(200, 100, 240, 120, 3));
        Assert.Equal((186, 73), ViewRange.FieldMouse(200, 100, 240, 120, 1));
        foreach (int level in new[] { 1, 3 })
        {
            object?[] upper = Mark(3, level), screen = Mark(1, level);
            var (fx, fy) = ViewRange.FieldMouse(200, 100, 240, 120, level);
            double x = fx - 12, y = fy - 12;
            // dragView: 前に上の世界、属性の絵の if の閉じの後に画面。xx・yy は (37, 41) へ戻る。
            foreach (int brands in new[] { 0, 1 })
            {
                var slot = Drag(level, brands);
                AsOps.Call(slot, "dragView");
                object?[] brand = brands == 0 ? [] : ["brand", x, y, x, y];
                Assert.Equal([.. upper, "copy", 0d, 0d, 24d, 24d, x, y, .. brand, .. screen], Drawn(slot));
                Assert.Equal((37d, 41d), Pair(slot, "xx", "yy"));
            }
            // tipView: 品の説明は画面の層のまま、白枠・品の絵・属性の絵の前に上の世界、後に画面。置き場所は段 0 と同じ。
            var tip = Drag(level, 1);
            AsOps.Call(tip, "tipView");
            var plain = TipDrawn();
            Assert.Equal([.. plain[..7], .. upper, .. plain[7..], .. screen], Drawn(tip));
            // PlayScreen.as:2106: 前に上の世界、後に画面。
            var probe = ViewMouse(level);
            Put(probe, ("dragItem", Drag(level, 0)));
            AsOps.Call(probe, "dragFrame");
            Assert.Equal([.. upper, "copy", 296d, 0d, 38d, 38d, 30d, 34d, .. screen], Drawn(probe));
        }
    }

    // slotOverCheck を呼び、当たった枠の slot_no（無ければ null）を返す。呼ぶ前の mouse_x・mouse_y が終わりに戻っていることも見る。
    private static object? SlotOver(object probe, (int X, int Y) mouse, (int X, int Y) ui, (int X, int Y) field)
    {
        Put(probe, ("mouse_x", mouse.X), ("mouse_y", mouse.Y), ("ui_mx", ui.X), ("ui_my", ui.Y), ("fm_x", field.X), ("fm_y", field.Y));
        var hit = AsOps.Call(probe, "slotOverCheck");
        Assert.Equal(((double)mouse.X, (double)mouse.Y), Pair(probe, "mouse_x", "mouse_y"));
        return hit is null ? null : AsOps.Get(hit, "slot_no");
    }

    [Fact]
    public void slotOverCheckは段0ではmouse_xだけを読む()
    {
        // 当たり: HUD の 0 番 (280, 330)・床の枠 (110, 110)・雇用窓の枠 (50, 210)・袋の枠 (410, 70)・どこでもない (5, 5)。
        // ui_m・fm にほかの枠の位置を入れても、段 0 では読まない。
        var probe = New("ViewMouseProbe", 0);
        Assert.Equal(0d, SlotOver(probe, (280, 330), (110, 110), (410, 70)));
        Assert.Equal(2d, SlotOver(probe, (344, 330), (110, 110), (410, 70)));
        Assert.Equal(9d, SlotOver(probe, (110, 110), (280, 330), (410, 70)));
        Assert.Equal(10d, SlotOver(probe, (410, 70), (280, 330), (110, 110)));
        Assert.Null(SlotOver(probe, (5, 5), (280, 330), (110, 110)));
        // 雇用窓の枠（slot_no 0）は HUD の 0 番と別の物。
        Assert.Same(GeneratorCorpus.Elements(Path3(probe, "partyWindow", "hireWindow", "myItemSlots"))[0], Hit(probe, (50, 210), (5, 5), (5, 5)));
    }

    private static object? Hit(object probe, (int X, int Y) mouse, (int X, int Y) ui, (int X, int Y) field)
    {
        Put(probe, ("mouse_x", mouse.X), ("mouse_y", mouse.Y), ("ui_mx", ui.X), ("ui_my", ui.Y), ("fm_x", field.X), ("fm_y", field.Y));
        return AsOps.Call(probe, "slotOverCheck");
    }

    [Fact]
    public void slotOverCheckは段3でHUDと雇用窓と袋をUI用で床の枠をマップ用で判定し終わりにマウスを戻す()
    {
        var probe = New("ViewMouseProbe", 3);
        var hire = GeneratorCorpus.Elements(Path3(probe, "partyWindow", "hireWindow", "myItemSlots"))[0]!;
        var nowhere = (5, 5);
        // 呼ぶ前の mouse_x・mouse_y（世界の区間ではマップ用）は読まない: HUD の 0 番の上にあっても当たらない。
        Assert.Null(SlotOver(probe, (280, 330), nowhere, nowhere));
        // 添字 0〜8（HUD）は ui_m。fm が HUD の上にあっても当たらない。
        Assert.Equal(0d, SlotOver(probe, nowhere, (280, 330), nowhere));
        Assert.Equal(3d, SlotOver(probe, nowhere, (376, 330), nowhere));
        Assert.Null(SlotOver(probe, nowhere, nowhere, (280, 330)));
        // 添字 9（床の枠）は fm。ui_m が床の枠の位置にあっても当たらない。
        Assert.Equal(9d, SlotOver(probe, nowhere, nowhere, (110, 110)));
        Assert.Null(SlotOver(probe, nowhere, (110, 110), nowhere));
        // 雇用窓と袋は ui_m。
        Assert.Same(hire, Hit(probe, nowhere, (50, 210), nowhere));
        Assert.Null(SlotOver(probe, nowhere, nowhere, (50, 210)));
        Assert.Equal(10d, SlotOver(probe, nowhere, (410, 70), nowhere));
        Assert.Null(SlotOver(probe, nowhere, nowhere, (410, 70)));
        // 床の枠に当たって添字 9 で抜けた後も、雇用窓の判定は ui_m: 雇用窓の枠を床の枠と同じ位置にしても、fm では雇用窓に当たらず、
        // ui_m では床の枠に当たらない。
        Put(hire, ("xx", 100), ("yy", 100));
        Assert.Same(AsOps.Get(probe, "mySelectItemSlot"), Hit(probe, nowhere, nowhere, (110, 110)));
        Assert.Same(hire, Hit(probe, nowhere, (110, 110), nowhere));
        Assert.Equal((5d, 5d), Pair(probe, "mouse_x", "mouse_y"));
    }

    [Fact]
    public void クリックの攻撃の画面内の関門は段0ではPCの写しで段3ではUI用のマウスで判定する()
    {
        // PlayerChara.as:149（0 < x < 480・0 < y < 360）。段 0 は PC の写し（this.mouse_x）だけ。
        var plain = New("GateProbe", New("ViewMouseProbe", 0));
        Put(AsOps.Get(plain, "myparent")!, ("ui_mx", 0), ("ui_my", 0));
        Put(plain, ("mouse_x", 10), ("mouse_y", 10));
        Assert.Equal(true, AsOps.Call(plain, "gate"));
        Put(plain, ("mouse_x", 480), ("mouse_y", 10));
        Assert.Equal(false, AsOps.Call(plain, "gate"));
        // 段 3: PC の写しはマップ用（広げた所は 480×360 の外）。関門は UI 用（窓の中か）で判定する。
        var wide = New("GateProbe", New("ViewMouseProbe", 3));
        Put(wide, ("mouse_x", 700), ("mouse_y", -100));
        Put(AsOps.Get(wide, "myparent")!, ("ui_mx", 479), ("ui_my", 1));
        Assert.Equal(true, AsOps.Call(wide, "gate"));
        Put(wide, ("mouse_x", 100), ("mouse_y", 100));
        foreach (var (x, y) in new[] { (0, 100), (480, 100), (100, 0), (100, 360) })
        {
            Put(AsOps.Get(wide, "myparent")!, ("ui_mx", x), ("ui_my", y));
            Assert.Equal(false, AsOps.Call(wide, "gate"));
        }
    }

    [Fact]
    public void 投げの照準は段0ではPCの写しで段3ではマップ用のマウスから決まる()
    {
        // ThrowItem.as:87-88（向きの元 = 値 − 12）・:92-93（狙いの升 = (値 + カメラ) / 24）。カメラ (240, 120)。
        var plain = ViewMouse(0);
        Put(AsOps.Get(plain, "myPC")!, ("mouse_x", 60), ("mouse_y", 30));
        Put(plain, ("fm_x", 401), ("fm_y", 402));
        var before = New("ThrowProbe");
        AsOps.Call(before, "aim", plain);
        Assert.Equal(new object?[] { 48d, 18d }, GeneratorCorpus.Elements(AsOps.Get(before, "aimed")));
        Assert.Equal((12d, 6d), Pair(before, "mtx", "mty"));
        // 段 3: fm (160, 80)。向きの元 (148, 68)、升 ((160 + 240) / 24, (80 + 120) / 24) = (16, 8)。
        var wide = ViewMouse(3);
        Put(AsOps.Get(wide, "myPC")!, ("mouse_x", 60), ("mouse_y", 30));
        var after = New("ThrowProbe");
        AsOps.Call(after, "aim", wide);
        Assert.Equal(new object?[] { 148d, 68d }, GeneratorCorpus.Elements(AsOps.Get(after, "aimed")));
        Assert.Equal((16d, 8d), Pair(after, "mtx", "mty"));
    }

    // ---- アカウントの疑似サーバ（intent AccessClass.as:368・:396-397・:1184-1185。plan 2026-12-02-as3-transpiler-play-b10 §4 の Task 5 の表） ----

    private static object Account(int language = 0) =>
        AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.AccountProbe", throwOnError: true)!),
            new FlashEnvironment { RandomSeed = 1, Save = new MemorySave() }, language)!;

    private static void Store(object probe, params (string Name, object? Value)[] values)
    {
        var data = Path3(probe, "main", "mso", "data");
        foreach (var (name, value) in values) AsOps.Set(data, name, value);
    }

    private static object? Stored(object probe, string name) => Path3(probe, "main", "mso", "data", name);

    // 要求（AccessClass.access が URLVariables へ入れる名前と値）を作り、読んだ XML の完了を呼ぶ。first は原作の inishieFirst.xml（置き場から）、
    // ほかは inishieXML.xml の代わりの空の XML（ここで通る枝は読まない）。
    private static void Send(object probe, string mode, params (string Name, object? Value)[] request)
    {
        AsOps.Call(probe, "request", mode);
        var data = Path3(probe, "loader", "data");
        foreach (var (name, value) in request) AsOps.Set(data, name, value);
        AsOps.Call(probe, "run", mode == "first" ? File.ReadAllText(Path.Combine(GenerationTests.Root, "data", "inishieFirst.xml")) : "<data></data>");
    }

    private static object?[] Modes(object probe) => GeneratorCorpus.Elements(Path3(probe, "main", "modes"));

    private static object? Response(object probe, string name) => AsOps.Get(GeneratorCorpus.Elements(Path3(probe, "main", "ends"))[^1], name);

    private static object? Flushes(object probe) => Path3(probe, "main", "mso", "flushes");

    // 失敗は窓に出す: 窓の errorSet へ文言、loading_flag を false、名前の無いモードの accessEnd（Main.as:1162-1258 は何もせず myAccess を
    // null にする）。accessError（最後の this.loader.close() が invalid stream error）は呼ばない。保存は書かない。
    private static void AssertRefused(object probe, object? window, string message)
    {
        Assert.Equal(new object?[] { message }, GeneratorCorpus.Elements(AsOps.Get(window, "messages")));
        Assert.Equal(false, Path3(probe, "main", "myTitleScreen", "loading_flag"));
        Assert.Equal(new object?[] { "" }, Modes(probe));
        Assert.Empty(GeneratorCorpus.Elements(Path3(probe, "main", "errors")));
        Assert.Equal(0d, Flushes(probe));
    }

    private static readonly string[] AccountData = { "chara", "party", "quest", "item", "ezukan", "izukan", "gift" };

    [Fact]
    public void firstは記録の無い保存をデータの有無によらずtestidにしログアウトの後はゲストのまま()
    {
        // 記録が無い（acc_id が undefined）: 今の保存（データあり）も空の保存（新規）も testid・testPass（ユーザーの決定 2026-12-02: 原作のオフライン版は
        // 誰でも登録済み）。regularflag は "1"（Main.as:790-797 で regular_flag が true）。flush しない。
        var old = Account();
        Store(old, ("chara", "C"), ("quest", "Q"));
        Send(old, "first");
        Assert.Equal(("testid", "testPass", true, 0d), (Stored(old, "acc_id"), Stored(old, "acc_pass"), Path3(old, "main", "regular_flag"), Flushes(old)));
        var fresh = Account();
        Send(fresh, "first");
        Assert.Equal(("testid", "testPass", true, 0d), (Stored(fresh, "acc_id"), Stored(fresh, "acc_pass"), Path3(fresh, "main", "regular_flag"), Flushes(fresh)));
        // ログアウトの後（acc_id が ""・退避あり。データは undefined）はゲストのまま（"" は記録が無いのと違う）。
        var guest = Account();
        Store(guest, ("acc_id", ""), ("acc_pass", ""), ("st_id", "testid"), ("st_pass", "testPass"), ("chara", AsUndefined.Value));
        Send(guest, "first");
        Assert.Equal(("", "", false), (Stored(guest, "acc_id"), Stored(guest, "acc_pass"), Path3(guest, "main", "regular_flag")));
        var member = Account();
        Store(member, ("acc_id", "abcd"), ("acc_pass", "abcdef"));
        Send(member, "first");
        Assert.Equal(("abcd", "abcdef", true), (Stored(member, "acc_id"), Stored(member, "acc_pass"), Path3(member, "main", "regular_flag")));
        Assert.Equal(new object?[] { "first" }, Modes(member));
    }

    [Fact]
    public void charamakeの応答のidとpassは今のアカウントでゲストは空()
    {
        foreach (var (id, pass) in new[] { ("testid", "testPass"), ("", "") })
        {
            var probe = Account();
            Store(probe, ("acc_id", id), ("acc_pass", pass));
            Send(probe, "charamake", ("slot", 0d), ("name", "あ"), ("job", 0d), ("seed", 1d), ("index", 0d));
            Assert.Equal((id, pass, "testLK"), (Response(probe, "id"), Response(probe, "pass"), Response(probe, "loginkey")));
            Assert.Equal(new object?[] { "charamake" }, Modes(probe));
        }
        // 空の保存からの新規開始（first → charamake）は testid・testPass。
        var fresh = Account();
        Send(fresh, "first");
        Send(fresh, "charamake", ("slot", 0d), ("name", "あ"), ("job", 0d), ("seed", 1d), ("index", 0d));
        Assert.Equal(("testid", "testPass"), (Response(fresh, "id"), Response(fresh, "pass")));
        Assert.Equal(new object?[] { "first", "charamake" }, Modes(fresh));
    }

    [Fact]
    public void logoutは今のデータと記録を退避してゲストの保存にしloginで元に戻す()
    {
        var probe = Account();
        Store(probe, ("acc_id", "testid"), ("acc_pass", "testPass"), ("chara", "C"), ("party", "P"), ("quest", "Q"), ("item", "I"),
            ("ezukan", "E"), ("izukan", "Z"), ("gift", "G"), ("dropRandIndex", 5d));
        Send(probe, "logout", ("account", "null<>testid<>testPass"));
        // 退避（st_*）と、ゲストの保存: データ 4 つは undefined（gamestart の初期化は quest が undefined のとき: AccessClass.as:439）、図鑑と gift は ""。
        Assert.Equal(new object?[] { "testid", "testPass", "C", "P", "Q", "I", "E", "Z", "G" },
            new[] { "id", "pass" }.Concat(AccountData).Select(name => Stored(probe, "st_" + name)).ToArray());
        Assert.Equal(new object?[] { "", "", AsUndefined.Value, AsUndefined.Value, AsUndefined.Value, AsUndefined.Value, "", "", "", 0d },
            new[] { "acc_id", "acc_pass" }.Concat(AccountData).Append("dropRandIndex").Select(name => Stored(probe, name)).ToArray());
        // 応答は無し（Main.as:1048-1062 の DataLoad は既定の空のデータ）。
        Assert.Equal((AsUndefined.Value, AsUndefined.Value, 1d), (Response(probe, "charaData"), Response(probe, "questData"), Flushes(probe)));
        Assert.Equal(new object?[] { "logout" }, Modes(probe));

        // ゲストのデータは捨てて、退避を戻す。応答は Main.as:1063-1096 が読む値（wait は -1: 0 以上だと順番待ち）。
        Store(probe, ("chara", "guest"));
        Send(probe, "login", ("account", "null<><>"), ("id", "testid"), ("pass", "testPass"));
        Assert.Equal(new object?[] { "testid", "testPass", "C", "P", "Q", "I", "E", "Z", "G" },
            new[] { "acc_id", "acc_pass" }.Concat(AccountData).Select(name => Stored(probe, name)).ToArray());
        Assert.All(new[] { "id", "pass" }.Concat(AccountData), name => Assert.Equal("", Stored(probe, "st_" + name)));
        Assert.Equal(new object?[] { -1d, 0d, "testid", "testPass", "testLK", "C", "P", "Q", "I", "E", "Z", 200d, 100d },
            new[] { "wait", "upresettime", "id", "pass", "loginkey", "charaData", "partyData", "questData", "itemData", "ezukan", "izukan", "playcount", "counttime" }
                .Select(name => Response(probe, name)).ToArray());
        Assert.IsType<double>(Response(probe, "seed"));
        // 成功では窓に触れない（loading_flag は Main.accessEnd の reSet が下ろす: TitleScreen.as:2552-2560）。
        Assert.Equal((2d, true), (Flushes(probe), Path3(probe, "main", "myTitleScreen", "loading_flag")));
        Assert.Equal(new object?[] { "logout", "login" }, Modes(probe));
    }

    [Fact]
    public void loginはIDかパスワードが退避と違えば窓に出して保存を変えない()
    {
        foreach (var (language, id, pass, message) in new[]
                 {
                     (0, "testid", "wrongPass", "IDか パスワードが ちがいます"), (1, "abcd", "testPass", "Wrong ID or password."),
                 })
        {
            var probe = Account(language);
            Store(probe, ("acc_id", ""), ("st_id", "testid"), ("st_pass", "testPass"), ("st_chara", "C"));
            Send(probe, "login", ("id", id), ("pass", pass));
            AssertRefused(probe, Path3(probe, "main", "myTitleScreen", "loginWindow"), message);
            Assert.Equal(("", "testid", "C"), (Stored(probe, "acc_id"), Stored(probe, "st_id"), Stored(probe, "st_chara")));
        }
        // 退避が無い（空の ID の入力でも入れない）。
        var empty = Account();
        Store(empty, ("acc_id", ""), ("st_id", ""), ("st_pass", ""));
        Send(empty, "login", ("id", ""), ("pass", ""));
        AssertRefused(empty, Path3(empty, "main", "myTitleScreen", "loginWindow"), "IDか パスワードが ちがいます");
    }

    [Fact]
    public void registはゲストで退避が無ければ登録し退避があれば窓に出して断る()
    {
        // 応答は Main.as:1038-1047 が読む id・pass・loginkey。ゲストのデータはそのまま。
        var probe = Account();
        Store(probe, ("acc_id", ""), ("acc_pass", ""), ("chara", "C"));
        Send(probe, "regist", ("rid", "abcd"), ("rpass", "abcdef"));
        Assert.Equal(("abcd", "abcdef", "C", 1d), (Stored(probe, "acc_id"), Stored(probe, "acc_pass"), Stored(probe, "chara"), Flushes(probe)));
        Assert.Equal(("abcd", "abcdef", "testLK"), (Response(probe, "id"), Response(probe, "pass"), Response(probe, "loginkey")));
        Assert.Equal(new object?[] { "regist" }, Modes(probe));
        // 退避がある（アカウントは 1 つ）: 退避を消さない。
        foreach (var (language, message) in new[]
                 {
                     (0, "アカウントは 1つしか つくれません,ログアウトした アカウントに,ログインしてください"),
                     (1, "Only one account can be made.,Please login to the account,that was logged out."),
                 })
        {
            var refused = Account(language);
            Store(refused, ("acc_id", ""), ("st_id", "testid"), ("st_pass", "testPass"));
            Send(refused, "regist", ("rid", "abcd"), ("rpass", "abcdef"));
            AssertRefused(refused, Path3(refused, "main", "myTitleScreen", "loginWindow", "registWindow"), message);
            Assert.Equal(("", "testid", "testPass"), (Stored(refused, "acc_id"), Stored(refused, "st_id"), Stored(refused, "st_pass")));
        }
    }

    [Fact]
    public void newpassは今のパスワードが合えば変え違えば窓に出す()
    {
        // 応答は Main.as:1097-1104 が保存する id・pass（新しいパスワード）。
        var probe = Account();
        Store(probe, ("acc_id", "testid"), ("acc_pass", "testPass"));
        Send(probe, "newpass", ("pass", "testPass"), ("pass2", "newPass1"));
        Assert.Equal(("testid", "newPass1", 1d), (Stored(probe, "acc_id"), Stored(probe, "acc_pass"), Flushes(probe)));
        Assert.Equal(("testid", "newPass1"), (Response(probe, "id"), Response(probe, "pass")));
        Assert.Equal(new object?[] { "newpass" }, Modes(probe));
        foreach (var (language, message) in new[] { (0, "パスワードが ちがいます"), (1, "Wrong password.") })
        {
            var refused = Account(language);
            Store(refused, ("acc_id", "testid"), ("acc_pass", "testPass"));
            Send(refused, "newpass", ("pass", "wrongPass"), ("pass2", "newPass1"));
            AssertRefused(refused, Path3(refused, "main", "myTitleScreen", "loginWindow", "passwordWindow"), message);
            Assert.Equal("testPass", Stored(refused, "acc_pass"));
        }
    }

    [Fact]
    public void loginlogは空の一覧を返しほかの要求は今のままaccessErrorへ行く()
    {
        // LoginlogWindow.as:127-138 の loadEnd("") は空の一覧。
        var probe = Account();
        Send(probe, "loginlog", ("account", "x"));
        Assert.Equal(("", 0d), (Response(probe, "loginlog"), Flushes(probe)));
        Assert.Equal(new object?[] { "loginlog" }, Modes(probe));
        // 疑似サーバが扱わない要求（first2 ほか）は原作のまま accessError。
        var other = Account();
        Send(other, "first2");
        Assert.Equal(new object?[] { "first2" }, GeneratorCorpus.Elements(Path3(other, "main", "errors")));
        Assert.Empty(Modes(other));
    }

    // ---- リプレイのログ（intent AccessClass.as:393・:1089・:1440。plan 2026-12-05-original-replay §1.2 の 1〜4） ----

    private static readonly string Quest40 = string.Join("/", Enumerable.Repeat("0,0", 40));
    private static readonly string Empty10 = string.Concat(Enumerable.Repeat("/", 10));

    // 保存（mso）のキャラ（欄 11 が LOG_NAME: PlayData.as:441）と、クライアントが送るキャラ（欄 0〜10）。どれも 12 枠。
    private static readonly string MsoChara = "cID0,0,あ,0,kNo0,5,100,40,-1,-1,-1,,0,0,3/cID1,1,い,1,kNo1,4,80,30,-1,-1,-1,,0,0,2" + Empty10;
    private static readonly string SentChara = "cID0,0,あ,0,kNo0,5,120,35,-1,-1,-1/cID1,1,い,1,kNo1,4,90,28,-1,-1,-1" + Empty10;
    // mapload の時の getSaveData（PlayData.as:131-160）の chara・party・quest・item。PC は slotNo 1 なので mainchara は 2 つ目。
    private const string FloorMain = "cID1,1,い,1,kNo1,4,85,30,-1,-1,-1,,0,0,2";
    private static readonly string FloorChara = "cID0,0,あ,0,kNo0,5,110,40,-1,-1,-1,,0,0,3/" + FloorMain + Empty10;
    private const string FloorParty = "1,2,10,12,777,0000012345,0,0,0,3<>cID1,,0/cID0,,1";
    private const string FloorItem = "100,a,,cID0,0,0/200,b,,cID1,0,0";
    private const string DungeonXml =
        "<data><mapdata map_no=\"1\">M1</mapdata><mapdata map_no=\"2\">M2</mapdata><emerge>1,2,3,4,5,10</emerge><no_variation>1</no_variation></data>";

    // zitem は階の中でザイーガが売った品の列（plan 2026-12-05-server-release-wide-fixes §1.3）。写しを書いたときは ""。
    private static readonly string[] FloorNames =
        { "chara", "party", "quest", "item", "mainchara", "mapdata", "mapdata1", "mapdata2", "mapdata3", "soukomap", "emerge", "rescue", "encount", "map_name",
          "zitem" };

    // エリア 1 の地図 1_2 の写し（応答の emerge は emergeConv の結果。no_variation が map_name を 1_1001 にする: AccessClass.as:1417-1420）。
    private static readonly object?[] DungeonFloor =
        { FloorChara, FloorParty, Quest40, FloorItem, FloorMain, "M2", null, null, null, null, "1,2,3,4,5,10", 0d, "", "1_1001", "" };

    private sealed record ReplaySetup(object Probe, FlashEnvironment Environment, MemorySave Save);

    // 今の時刻の口（墓の文の時刻: milkyway の new Date()）は 2027-01-02 18:07 UTC で、時間帯の口は +9:00。地方時は 1 月 3 日 3 時 7 分
    // （月と日は詰めず、時と分は 2 桁: plan 2026-12-05-grave-text §1.2）。
    private static readonly double GraveClock = new DateTimeOffset(2027, 1, 2, 18, 7, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    private const string GraveTime = "1/3 03:07";

    // save を渡すと、その保存の次の起動（新しい環境。SharedObject は保存から読み直す）。
    private static ReplaySetup Replay(MemorySave? save = null)
    {
        save ??= new MemorySave();
        var environment = new FlashEnvironment
        {
            RandomSeed = 1, Save = save, Clock = () => GraveClock, TimeZone = TimeZoneInfo.CreateCustomTimeZone("+9", TimeSpan.FromHours(9), "+9", "+9"),
        };
        var probe = AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.ReplayLogProbe", throwOnError: true)!), environment)!;
        var data = Path3(probe, "main", "mso", "data");
        foreach (var (name, value) in new (string, object?)[]
                 {
                     ("chara", MsoChara), ("party", "1,1,0,0,555,0000054321<>cID0,,0/cID1,,1"), ("quest", Quest40), ("item", FloorItem), ("dropRandIndex", 0d),
                 })
            AsOps.Set(data, name, value);
        var saved = new AsArray();
        saved.push("datasave", "acc", FloorChara, FloorParty, Quest40, FloorItem);
        AsOps.Set(Path3(probe, "main", "playData"), "saveData", saved);
        AsOps.Set(Path3(probe, "main", "myPlayScreen", "myPC"), "slotNo", 1d);
        return new ReplaySetup(probe, environment, save);
    }

    private static void SendReplay(ReplaySetup setup, string mode, string xml, params (string Name, object? Value)[] request)
    {
        AsOps.Call(setup.Probe, "request", mode);
        var data = Path3(setup.Probe, "loader", "data");
        foreach (var (name, value) in request) AsOps.Set(data, name, value);
        AsOps.Call(setup.Probe, "run", xml);
    }

    // mapload の要求（AccessClass.access :44-50）。map_name は PlayScreen.mapNameSet が先に入れた値。
    private static void MapLoad(ReplaySetup setup, string mapName, object replay, string xml)
    {
        AsOps.Set(Path3(setup.Probe, "main", "myPlayScreen"), "map_name", mapName);
        SendReplay(setup, "mapload", xml, ("mapname", mapName), ("replay", replay));
    }

    // savelog の要求（AccessClass.access :66-90）。
    private static void SaveLog(ReplaySetup setup, string logData, double logType, double logFrame, string delItem, string delMap) =>
        SendReplay(setup, "savelog", "<data></data>", ("charadata", SentChara), ("partydata", "1,3,5,6<>cID0,,0/cID1,,1"), ("questdata", Quest40),
            ("itemdata", FloorItem), ("mydata", "cID0,0,あ,0,kNo0,5,120,35,-1,-1,-1"), ("logtype", logType), ("logdata", logData), ("logframe", logFrame),
            ("delitem", delItem), ("delmap", delMap), ("selldata", ""), ("killdata", ""), ("pickupdata", ""));

    // deadsave の要求（疑似サーバのモードは milkyway: AccessClass.access :91-115）。gameover は PC が死んだとき 1。mydata は死んだキャラ
    // （名前 い・職業 1・LV 4: PlayScreen.as:5709）、party は partydata の "<>" の前（AREA,FLOOR,…）、dieinfo は「倒した相手,死因の番号」（:5767）。
    private static void MilkyWay(ReplaySetup setup, string dieId, double gameOver, string logData, double logFrame, string party = "1,2,8,9",
        string dieInfo = ",-1") =>
        SendReplay(setup, "milkyway", "<data></data>", ("charadata", SentChara), ("partydata", party + "<>cID0,,0"), ("questdata", Quest40),
            ("itemdata", FloorItem), ("mydata", dieId + ",1,い,1,kNo1,4,90,0,-1,-1,-1<>200,b,,cID1,0,0"), ("logtype", 1d), ("logdata", logData),
            ("logframe", logFrame), ("dieinfo", dieInfo), ("dieid", dieId), ("gameover", gameOver), ("delitem", ""), ("delmap", ""), ("selldata", ""),
            ("killdata", ""), ("pickupdata", ""));

    // ---- 墓の文の期待値の材料（原作の名前と語をテストへ写さない。表は ReplayMainProbe の原作のクラスの生成物から読む） ----

    // 起動の応答（Main.as:812-813）と同じに、敵と NPC の表・階の名前を data/inishieFirst.xml から入れる。
    private static void GraveTables(ReplaySetup setup) =>
        AsOps.Call(Path3(setup.Probe, "main"), "tables", File.ReadAllText(Path.Combine(GenerationTests.Root, "data", "inishieFirst.xml")));

    private static string TableName(ReplaySetup setup, string list, int number) =>
        AsOps.ToString(AsOps.Get(AsOps.GetIndex(Path3(setup.Probe, "main", "myCharaData", list), (double)number), "NAME"));

    // 階のかなの名前（FloorName.nameGet の [0]）と、階ごとの名前（name2。無ければ undefined）。
    private static string FloorWord(ReplaySetup setup, int area, int floor) =>
        AsOps.ToString(AsOps.GetIndex(AsOps.Call(Path3(setup.Probe, "main", "floorName"), "nameGet", (double)area, (double)floor), 0d));

    private static object? FloorOwnName(ReplaySetup setup, int area, int floor) =>
        AsOps.GetIndex(AsOps.GetIndex(Path3(setup.Probe, "main", "floorName", "name2"), (double)area), (double)floor);

    // 死因のかなの語（DyingMessage.mesA）。
    private static string CauseWord(ReplaySetup setup, int number) =>
        AsOps.ToString(AsOps.GetIndex(Path3(setup.Probe, "main", "myDyingMessage", "mesA"), (double)number));

    // 墓の文（plan 2026-12-05-grave-text §1.2）: 時刻|Lv 行|階 で|相手 に|死因。 死んだキャラは MilkyWay の mydata（LV 4・職業 1・名前 い）で、
    // 職業の名前は PlayScreen.JOBnames（ReplayMainProbe の "P1"）。killer が null なら相手の語は無い。
    private static string GraveText(string floor, string? killer, string cause) =>
        GraveTime + "|Lv4 P1 の い は|" + floor + " で|" + (killer == null ? "" : killer + " に|") + cause;

    // 番号の項目の文。
    private static object? StoredText(ReplaySetup setup, string number) => Path3(ReplayLog(setup), "logs", number, "text");

    private static object ReplayLog(ReplaySetup setup) => SharedObject.getLocal(setup.Environment, "InishieReplayLog", "/").data;

    private static object?[] Fields(object? target, IEnumerable<string> names) => names.Select(name => AsOps.Get(target, name)).ToArray();

    // キャラの文字列の並び（"/" 区切り）の、ID ごとの欄 11。
    private static string?[] LogNames(object? charas) =>
        AsOps.ToString(charas).Split('/').Where(chara => chara != "").Select(chara => chara.Split(',').ElementAtOrDefault(11)).ToArray();

    [Fact]
    public void replayが0のmaploadは応答の前に階の写しを書きflushしない()
    {
        // 写しは getSaveData の chara・party・quest・item と PC のキャラ（myPC.slotNo 番目）、応答の地図の欄（XMLList は文字列。無い欄は null）、
        // 応答の後の map_name。応答は今のまま（mapdata は XMLList）。
        var setup = Replay();
        MapLoad(setup, "1_2", 0d, DungeonXml);
        Assert.Equal(DungeonFloor, Fields(AsOps.Get(ReplayLog(setup), "floor"), FloorNames));
        Assert.Null(setup.Save.Read("InishieReplayLog", "/"));
        Assert.Equal(new object?[] { "mapload" }, GeneratorCorpus.Elements(Path3(setup.Probe, "main", "modes")));
        Assert.Equal(("M2", "1,2,3,4,5,10"), (AsOps.ToString(ReplayResponse(setup, "mapdata")), ReplayResponse(setup, "emerge")));
        // 街（0_0）は mapdata が無く、mapdata1〜3・soukomap。次の mapload は新しい写しに替える。
        MapLoad(setup, "0_0", 0d, "<data><mapdata1>T1</mapdata1><mapdata2>T2</mapdata2><mapdata3>T3</mapdata3><soukomap>S</soukomap><emerge></emerge></data>");
        Assert.Equal(new object?[] { null, "T1", "T2", "T3", "S", "", "0_0" },
            Fields(AsOps.Get(ReplayLog(setup), "floor"), new[] { "mapdata", "mapdata1", "mapdata2", "mapdata3", "soukomap", "emerge", "map_name" }));
        Assert.Null(setup.Save.Read("InishieReplayLog", "/"));
    }

    private static object? ReplayResponse(ReplaySetup setup, string name) =>
        AsOps.Get(GeneratorCorpus.Elements(Path3(setup.Probe, "main", "ends"))[^1], name);

    private static readonly string[] LogNamesOfLog = { "logdata", "playframe", "logtype", "logver", "delitem", "delmap" };

    // ReplayMainProbe の版（Main.version の代わり）。
    private const string ReplayVersion = "9.99999";

    [Fact]
    public void savelogとmilkywayはlogdataが空でなければ写しと要求のログを番号で置き死んだキャラの欄11に番号を書く()
    {
        var setup = Replay();
        MapLoad(setup, "1_2", 0d, DungeonXml);
        var floor1 = AsOps.Get(ReplayLog(setup), "floor");
        // savelog（階段の下り。logtype 0）: 番号 1 から。キャラの欄 11 は変えない。log_id は同じ番号。
        SaveLog(setup, "L1", 0d, 1176d, "D1", "M1");
        var log = ReplayLog(setup);
        Assert.Same(floor1, Path3(log, "logs", "1", "floor"));
        Assert.Equal(new object?[] { "L1", 1176d, 0d, ReplayVersion, "D1", "M1" }, Fields(Path3(log, "logs", "1"), LogNamesOfLog));
        Assert.Equal(("1", 2d), (AsOps.Get(log, "last"), AsOps.Get(log, "next")));
        Assert.Equal(new[] { "", "" }, LogNames(Path3(setup.Probe, "main", "mso", "data", "chara")));
        Assert.Equal(("1", "savelog"), (Path3(setup.Probe, "main", "log_id"), ReplayResponse(setup, "mode")));
        Assert.NotNull(setup.Save.Read("InishieReplayLog", "/"));
        // 空の logdata（ゲスト・長すぎるログ・logtype −1: PlayScreen.as:5893-5913）は置かない。
        SaveLog(setup, "", 0d, 1300d, "", "");
        Assert.Equal(("1", 2d, "savelog"), (AsOps.Get(log, "last"), AsOps.Get(log, "next"), ReplayResponse(setup, "mode")));
        Assert.Equal(AsUndefined.Value, Path3(log, "logs", "2"));
        // 仲間（cID1）の死（gameover 0）: 欄 11 に 2。mergeChar が mso から写すので、応答の charaData も同じ。最新でも欄 11 でもない 1 は消す（R3）。
        MilkyWay(setup, "cID1", 0d, "L2", 1500d);
        Assert.Same(floor1, Path3(log, "logs", "2", "floor"));
        Assert.Equal(new object?[] { "L2", 1500d, 1d, ReplayVersion, "", "" }, Fields(Path3(log, "logs", "2"), LogNamesOfLog));
        Assert.Equal(new[] { "", "2" }, LogNames(Path3(setup.Probe, "main", "mso", "data", "chara")));
        Assert.Equal(new[] { "", "2" }, LogNames(ReplayResponse(setup, "charaData")));
        Assert.Equal(("2", 3d, "savelog"), (AsOps.Get(log, "last"), AsOps.Get(log, "next"), ReplayResponse(setup, "mode")));
        Assert.Equal(AsUndefined.Value, Path3(log, "logs", "1"));
        // 階段の下り（ログの無い savelog。疑似サーバが party に種と時刻を戻す: AccessClass.as:689-692）の後の次の階の写しは新しい Object で、
        // 置いたログの写しは変わらない。PC（cID0）の死（gameover 1）: 欄 11 に 3。2 は cID1 が指すので残る。
        SaveLog(setup, "", 0d, 1600d, "", "");
        MapLoad(setup, "1_3", 0d, DungeonXml);
        var floor2 = AsOps.Get(ReplayLog(setup), "floor");
        Assert.NotSame(floor1, floor2);
        MilkyWay(setup, "cID0", 1d, "L3", 2000d);
        Assert.Equal(DungeonFloor, Fields(Path3(log, "logs", "2", "floor"), FloorNames));
        Assert.Same(floor2, Path3(log, "logs", "3", "floor"));
        Assert.Equal(new[] { "3", "2" }, LogNames(Path3(setup.Probe, "main", "mso", "data", "chara")));
        Assert.Equal(new[] { "3", "2" }, LogNames(ReplayResponse(setup, "charaData")));
        Assert.Equal(("3", 4d, "deadsave"), (AsOps.Get(log, "last"), AsOps.Get(log, "next"), ReplayResponse(setup, "mode")));
        Assert.Equal("L2", Path3(log, "logs", "2", "logdata"));
        // 保存の中身（flush した物）を読み直しても同じ。
        var stored = SharedObject.getLocal(new FlashEnvironment { Save = setup.Save }, "InishieReplayLog", "/").data;
        Assert.Equal(new object?[] { "L2", "L3", AsUndefined.Value, "3", 4d },
            new[] { Path3(stored, "logs", "2", "logdata"), Path3(stored, "logs", "3", "logdata"), Path3(stored, "logs", "1"), AsOps.Get(stored, "last"), AsOps.Get(stored, "next") });
        Assert.Equal(DungeonFloor, Fields(Path3(stored, "logs", "2", "floor"), FloorNames));
        Assert.Equal("M1", Path3(stored, "logs", "3", "floor", "mapdata"));
        Assert.Equal("3", Path3(setup.Probe, "main", "log_id"));
    }

    // ---- 練習とチャレンジのログ（intent AccessClass.as:393・:449。plan 2026-12-05-server-release-wide-fixes の E3・§1.2） ----

    // 練習の隊（図鑑の編成の窓の pt_mem_str）。PC は slotNo 1 の cID1（Replay の myPC.slotNo）。
    private const string PracticeMembers = "cID1,,0/cID0,,1";
    private const string PracticeXml = "<data><mapdata map_no=\"501_1\">P1</mapdata></data>";
    private const string ChallengeXml = "<data><mapdata map_no=\"601_5\">C5</mapdata></data>";
    // 練習の日誌の要求の quest・持ち物（送る前の playSave〔MenuWindow.as:141-145 → PlayScreen.as:5638-5684〕が入れた、練習の今の値）。
    private static readonly string PracticeQuest = "1,0/" + string.Join("/", Enumerable.Repeat("0,0", 39));
    private const string PracticeItem = "300,c,,cID1,0,0";

    // 練習とチャレンジの savelog の要求（PlayScreen.accessSet :5929-5944 が logtype 3・4・6 の partydata を "<>" の無い形にする。チャレンジは
    // chara・quest・item も ""）。killdata・pickupdata は練習とチャレンジでは空（PlayScreen.killListGet :6150・pickUpListGet :6178）。
    // エラーの報告（logtype 6）は error も送る（AccessClass.access :83-86）。
    private static void PracticeLog(ReplaySetup setup, string party, string chara, string quest, string item, double logType, string logData, double logFrame)
    {
        (string, object?)[] request =
        {
            ("charadata", chara), ("partydata", party), ("questdata", quest), ("itemdata", item), ("mydata", "cID1,1,い,1,kNo1,4,90,28,-1,-1,-1"),
            ("logtype", logType), ("logdata", logData), ("logframe", logFrame), ("delitem", ""), ("delmap", ""), ("selldata", ""), ("killdata", ""),
            ("pickupdata", ""),
        };
        SendReplay(setup, "savelog", "<data></data>", logType == 6d ? request.Append(("error", (object?)"E")).ToArray() : request);
    }

    // mapload の時の getSaveData（PlayData.as:131-160）の値。
    private static void SaveData(ReplaySetup setup, object saved) => AsOps.Set(Path3(setup.Probe, "main", "playData"), "saveData", saved);

    private static AsArray SaveArray(string chara, string party, string quest, string item)
    {
        var saved = new AsArray();
        saved.push("datasave", "acc", chara, party, quest, item);
        return saved;
    }

    // 保存（mso）の chara・party・quest・item・図鑑・贈り物・dropRandIndex と flush の数。
    private static object?[] MsoState(ReplaySetup setup) =>
        AccountData.Append("dropRandIndex").Select(name => Stored(setup.Probe, name)).Append(Flushes(setup.Probe)).ToArray();

    [Fact]
    public void 練習とチャレンジのsavelogは保存を変えずに今の保存の値を返し要求の練習の形と写しの隊のpartyでログを置く()
    {
        // 原作の疑似サーバは、partydata に "<>" の無い練習とチャレンジの savelog（logtype 3・4・6）で :453 の split("<>")[1].split が TypeError
        // #1010 になる。:449 は保存の処理をせず、応答のキャラ・パーティー・quest・持ち物を今の mso の値にする（Main.accessEnd の savelog が
        // DataLoad で myData へ入れる: Main.as:709-745。練習の日誌は送る前の playSave が myData と save_data を練習の値にしている）。:393 は
        // ログを置き、写しの party を要求の partydata + "<>" + 写しの隊にする（再生の firstSet・playSet が AREA・FLOOR・XX を読む: PlayScreen.as:437-445・
        // :539-549。PlayData.partyDataSet は "<>" が無いと TypeError: PlayData.as:480-484）。キャラ・quest・持ち物は写しの値（遊びの始まりの値）。
        var setup = Replay();
        MapLoad(setup, "1_2", 0d, DungeonXml);
        SaveLog(setup, "L1", 0d, 1176d, "", "");
        // 練習（図鑑の番号 5・数 20）: mapload の時の save_data.party は、practiceDataSet の DataLoad（BookWindow.as:939 → PlayData.as:398-401・:195）が
        // 入れた "<>" + 隊。
        SaveData(setup, SaveArray(FloorChara, "<>" + PracticeMembers, Quest40, FloorItem));
        MapLoad(setup, "501_1", 0d, PracticeXml);
        var before = MsoState(setup);
        PracticeLog(setup, "998,5,20", SentChara, PracticeQuest, PracticeItem, 3d, "LP", 900d);
        Assert.Equal(new object?[] { "savelog" }.Concat(before[..4]).ToArray(),
            Fields(ReplayEnd(setup), new[] { "mode", "charaData", "partyData", "questData", "itemData" }));
        Assert.Equal(before, MsoState(setup));
        Assert.Empty(GeneratorCorpus.Elements(Path3(setup.Probe, "main", "errors")));
        var log = ReplayLog(setup);
        object?[] practiceFloor =
            { FloorChara, "998,5,20<>" + PracticeMembers, Quest40, FloorItem, FloorMain, "P1", null, null, null, null, "", 0d, "", "501_1", "" };
        Assert.Equal(new object?[] { "LP", 900d, 3d, ReplayVersion, "", "" }, Fields(Path3(log, "logs", "2"), LogNamesOfLog));
        Assert.Equal(practiceFloor, Fields(Path3(log, "logs", "2", "floor"), FloorNames));
        Assert.Equal(new object?[] { "2", 3d, "2", AsUndefined.Value },
            new[] { AsOps.Get(log, "last"), AsOps.Get(log, "next"), Path3(setup.Probe, "main", "log_id"), Path3(log, "logs", "1") });
        // ログの空の要求（18,000 フレーム以上・120,000 字超: PlayScreen.as:5893）は置かず、応答は同じ。
        PracticeLog(setup, "998,5,20", SentChara, PracticeQuest, PracticeItem, 3d, "", 18000d);
        Assert.Equal(before[..4], Fields(ReplayEnd(setup), new[] { "charaData", "partyData", "questData", "itemData" }));
        Assert.Equal(new object?[] { "2", 3d }, new[] { AsOps.Get(log, "last"), AsOps.Get(log, "next") });
        // チャレンジ（図鑑の番号 5。エラーの報告 logtype 6）: practiceDataSet を通らない（BookWindow.as:933-945）ので、写しの party は今の保存の物。
        SaveData(setup, SaveArray(FloorChara, FloorParty, Quest40, FloorItem));
        MapLoad(setup, "601_5", 0d, ChallengeXml);
        before = MsoState(setup);
        PracticeLog(setup, "999,5", "", "", "", 6d, "LC", 450d);
        Assert.Equal(new object?[] { "savelog" }.Concat(before[..4]).ToArray(),
            Fields(ReplayEnd(setup), new[] { "mode", "charaData", "partyData", "questData", "itemData" }));
        Assert.Equal(before, MsoState(setup));
        log = ReplayLog(setup);
        Assert.Equal(new object?[] { "LC", 450d, 6d, ReplayVersion, "", "" }, Fields(Path3(log, "logs", "3"), LogNamesOfLog));
        Assert.Equal(new object?[] { FloorChara, "999,5<>cID1,,0/cID0,,1", Quest40, FloorItem, FloorMain, "C5", "", "601_5" },
            Fields(Path3(log, "logs", "3", "floor"), new[] { "chara", "party", "quest", "item", "mainchara", "mapdata", "emerge", "map_name" }));
        Assert.Equal(new object?[] { "3", 4d, "3", AsUndefined.Value },
            new[] { AsOps.Get(log, "last"), AsOps.Get(log, "next"), Path3(setup.Probe, "main", "log_id"), Path3(log, "logs", "2") });
        // 保存の中身（flush した物）を読み直しても同じ。
        var stored = SharedObject.getLocal(new FlashEnvironment { Save = setup.Save }, "InishieReplayLog", "/").data;
        Assert.Equal(new object?[] { "LC", "999,5<>cID1,,0/cID0,,1", "3" },
            new[] { Path3(stored, "logs", "3", "logdata"), Path3(stored, "logs", "3", "floor", "party"), AsOps.Get(stored, "last") });
    }

    // DataClass（PlayData の myData・logData・otherData）は MovieClip で、構築がタイムラインを資産の口から引く。絵の無い口を渡す
    // （空の 1 フレームのタイムライン）。
    private sealed class NoAssets : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) => null;
        public object? Sound(string className) => null;
        public TimelineSymbol? MovieClip(string className) => null;
    }

    private static object PlayDataRead() =>
        AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.PlayDataReadProbe", throwOnError: true)!),
            new FlashEnvironment { Assets = new NoAssets() })!;

    private static object?[] VectorItems(object? vector) =>
        Enumerable.Range(0, (int)AsOps.ToNumber(AsOps.Get(vector, "length"))).Select(i => AsOps.GetIndex(vector, (double)i)).ToArray();

    private static readonly string[] MemberNames =
        { "ID", "NAME", "NO", "JOB", "AVATAR", "LV", "EXP", "HP", "EQUIP_WEAPON", "EQUIP_SHIELD", "EQUIP_RING", "ZOMBIE_TIME", "UNDEAD" };

    // 隊のキャラごとの欄と持ち物（playSet・PlayerChara.statSet2 が読む: PlayScreen.as:539・PlayerChara.as:1277-1323）。
    private static object?[][] Members(object? data) =>
        VectorItems(Path3(data, "party_data", "memData"))
            .Select(member => Fields(member, MemberNames).Append(AsOps.Call(AsOps.Get(member, "ITEM"), "join", "/")).ToArray()).ToArray();

    private static object?[] PartyHead(object? data) =>
        new[] { "AREA", "FLOOR", "XX", "YY", "SEED", "TIME" }.Select(name => (object?)AsOps.ToNumber(Path3(data, "party_data", name))).ToArray();

    [Fact]
    public void 練習とチャレンジのログのloadlogは原作のlogPartySetが練習とチャレンジの階として読み練習は元の隊と同じ値で始まる()
    {
        // 元の練習: 保存の応答の DataLoad（myData と控え）の後、図鑑の編成で practiceDataSet（BookWindow.as:939）が控えの値と "<>" + 隊で
        // otherData を作り、遊び（playSet の practice の枝: PlayScreen.as:513-521）は otherData から始まる。mapload の写しは getSaveData の値。
        var original = PlayDataRead();
        AsOps.Call(original, "DataLoad", FloorChara, FloorParty, Quest40, FloorItem + "/300,c,,,1,0", AsOps.Get(original, "myData"));
        AsOps.Call(original, "practiceDataSet", "<>" + PracticeMembers);
        var setup = Replay();
        // ぼうけんしゃ の ログの窓の loadlog（最新のログ。次のログを置くと消える: R3）の応答を、原作の logPartySet（Main.accessEnd の loadlog:
        // Main.as:635-639）で読む。再生の firstSet（PlayScreen.as:437-445）は AREA が 999 ならチャレンジ、998 なら練習で、FLOOR を図鑑の番号、
        // playSet（:539-549）は XX を数にする。
        object ReadLog(string number, object?[] head)
        {
            SendReplay(setup, "loadlog", "<data></data>", ("mydata", number), ("logtype", 0d));
            Assert.Equal("loadlog", GeneratorCorpus.Elements(Path3(setup.Probe, "main", "modes"))[^1]);
            var read = PlayDataRead();
            AsOps.Call(read, "logPartySet", Fields(ReplayEnd(setup), new[] { "infodata", "mainchara", "charadata", "partydata", "questdata", "itemdata" })
                .Append("LOG").ToArray());
            Assert.Equal(head, PartyHead(AsOps.Get(read, "logData")));
            return AsOps.Get(read, "logData")!;
        }
        SaveData(setup, AsOps.Call(original, "getSaveData")!);
        MapLoad(setup, "501_1", 0d, PracticeXml);
        PracticeLog(setup, "998,5,20", SentChara, PracticeQuest, PracticeItem, 3d, "LP", 900d);
        var played = ReadLog("1", new object?[] { 998d, 5d, 20d, 0d, 0d, 0d });
        SaveData(setup, SaveArray(FloorChara, FloorParty, Quest40, FloorItem));
        MapLoad(setup, "601_5", 0d, ChallengeXml);
        PracticeLog(setup, "999,5", "", "", "", 3d, "LC", 450d);
        ReadLog("2", new object?[] { 999d, 5d, 0d, 0d, 0d, 0d });
        Assert.Empty(GeneratorCorpus.Elements(Path3(setup.Probe, "main", "errors")));
        // 練習の再生（playSet の practice と replay の枝: :513-517 は logData を読む）は、元の otherData と同じ隊（slotNo は logPartySet が詰め直す:
        // PlayData.as:605-616。原作の再生と同じ）・SEED・TIME・YY・quest・袋で始まる。
        var practiced = AsOps.Get(original, "otherData");
        Assert.Equal(new object?[] { 0d, 0d, 0d, 0d, 0d, 0d }, PartyHead(practiced));
        Assert.Equal(PartyHead(practiced)[3..], PartyHead(played)[3..]);
        Assert.Equal(new object?[] { "cID1", "cID0" }, Members(practiced).Select(member => member[0]).ToArray());
        Assert.Equal(Members(practiced), Members(played));
        foreach (var name in new[] { "quest_lv", "quest_point", "inventory_data" })
            Assert.Equal(VectorItems(AsOps.Get(practiced, name)), VectorItems(AsOps.Get(played, name)));
        Assert.Equal("300,c,", VectorItems(AsOps.Get(played, "inventory_data"))[0]);
    }

    [Fact]
    public void ログの空の死亡も番号を取り欄11と文を置きlastとlog_idは再生できるログのままで雇ったNPCの死は何も置かない()
    {
        // G3（plan 2026-12-05-grave-text）: ログの空になる階（18,000 フレーム以上・120,000 字超: PlayScreen.as:5727）の死亡も、next の番号で項目
        // （logdata は ""）を置き、死んだキャラの欄 11 をその番号にする（墓の窓が文を読む）。last と Main.log_id は再生できる最新のログのまま。
        var setup = Replay();
        MapLoad(setup, "1_2", 0d, DungeonXml);
        SaveLog(setup, "L1", 0d, 1176d, "", "");
        MilkyWay(setup, "cID1", 0d, "", 18000d);
        var log = ReplayLog(setup);
        Assert.Equal(new[] { "", "2" }, LogNames(Path3(setup.Probe, "main", "mso", "data", "chara")));
        Assert.Equal(new[] { "", "2" }, LogNames(ReplayResponse(setup, "charaData")));
        Assert.Equal(new object?[] { "", 18000d, 1d, ReplayVersion, "", "" }, Fields(Path3(log, "logs", "2"), LogNamesOfLog));
        Assert.Equal(GraveText(FloorWord(setup, 1, 2), null, "たおれた。"), StoredText(setup, "2"));
        // 最新のログ（1。どのキャラの欄 11 も指さない）は last の指す物として残る。
        Assert.Equal(("1", 3d, "1", "L1"), (AsOps.Get(log, "last"), AsOps.Get(log, "next"), Path3(setup.Probe, "main", "log_id"), Path3(log, "logs", "1", "logdata")));
        // 保存の中身（flush した物）にも文が入っている。
        var stored = SharedObject.getLocal(new FlashEnvironment { Save = setup.Save }, "InishieReplayLog", "/").data;
        Assert.Equal(new[] { StoredText(setup, "2"), "L1", "1", 3d }, new[] { Path3(stored, "logs", "2", "text"), Path3(stored, "logs", "1", "logdata"), AsOps.Get(stored, "last"), AsOps.Get(stored, "next") });
        // 雇った NPC の死（PlayScreen.as:4004。dieid は保存のキャラに無く、logdata は ""）は何も置かない（番号も進めない）。
        string? saved = setup.Save.Read("InishieReplayLog", "/");
        MilkyWay(setup, "NPC-150", 0d, "", 18100d);
        Assert.Equal(saved, setup.Save.Read("InishieReplayLog", "/"));
        Assert.Equal(("1", 3d, "1", "savelog"), (AsOps.Get(log, "last"), AsOps.Get(log, "next"), Path3(setup.Probe, "main", "log_id"), ReplayResponse(setup, "mode")));
        Assert.Equal(new[] { "", "2" }, LogNames(Path3(setup.Probe, "main", "mso", "data", "chara")));
        // 次にログを置く（savelog）と last が替わり、前の最新（1）は消える。cID1 の欄 11 が指す 2 は文ごと残る。
        SaveLog(setup, "L3", 0d, 1300d, "", "");
        log = ReplayLog(setup);
        Assert.Equal(new object?[] { AsUndefined.Value, GraveText(FloorWord(setup, 1, 2), null, "たおれた。"), "L3", "3", 4d, "3" },
            new[] { Path3(log, "logs", "1"), StoredText(setup, "2"), Path3(log, "logs", "3", "logdata"), AsOps.Get(log, "last"), AsOps.Get(log, "next"), Path3(setup.Probe, "main", "log_id") });
    }

    [Fact]
    public void milkywayは死んだときの文を要求の欄と表から作り項目のtextに置く()
    {
        // plan 2026-12-05-grave-text §1.2: 時刻|Lv 行|階 で|相手 に|死因。 材料は要求の mydata・partydata・dieinfo と、表（敵と NPC の名前・
        // 階の名前・死因のかなの語）と、判定の後の欄 12（ゾンビ）。gameover 1 は zombieRate が 0（AccessClass.as:951）で、欄 13 が 0 ならゾンビにならない。
        var setup = Replay();
        GraveTables(setup);
        MapLoad(setup, "1_2", 0d, DungeonXml);
        // 敵（ENE-1）に倒された死・ゾンビにならない・階ごとの名前のある階（B<階> の後に名前を続ける）。
        Assert.NotEqual(AsUndefined.Value, FloorOwnName(setup, 1, 2));
        string named = FloorWord(setup, 1, 2) + " " + AsOps.ToString(FloorOwnName(setup, 1, 2));
        MilkyWay(setup, "cID0", 1d, "L1", 2000d, dieInfo: "ENE-1,3");
        Assert.Equal(GraveText(named, TableName(setup, "enemyList", 1), CauseWord(setup, 3) + "。"), StoredText(setup, "1"));
        Assert.NotEqual("1", AsOps.ToString(ReplayResponse(setup, "charaData")).Split('/')[0].Split(',')[12]);
        // 保存の中身（flush した物）にも文が入っている。
        Assert.Equal(StoredText(setup, "1"),
            Path3(SharedObject.getLocal(new FlashEnvironment { Save = setup.Save }, "InishieReplayLog", "/").data, "logs", "1", "text"));
        // 相手なし（dieinfo の "," の前が ""）: 相手の語は無く、死因は番号によらず「たおれた」。
        MilkyWay(setup, "cID0", 1d, "L2", 2000d, dieInfo: ",5");
        Assert.Equal(GraveText(named, null, "たおれた。"), StoredText(setup, "2"));
        // 相手が NPC（NPC-<NO>。CharaDatas.as:96-100）。
        MilkyWay(setup, "cID0", 1d, "L3", 2000d, dieInfo: "NPC-101,7");
        Assert.Equal(GraveText(named, TableName(setup, "charaList", 101), CauseWord(setup, 7) + "。"), StoredText(setup, "3"));
        // 相手が PC（PC-<ID>）: 要求と保存のキャラ（:965 の charaList）の同じ ID の名前。死んだキャラより前（:995 が文字列に戻した物）と後（配列のまま）。
        MilkyWay(setup, "cID1", 1d, "L4", 2000d, dieInfo: "PC-cID0,2");
        Assert.Equal(GraveText(named, "あ", CauseWord(setup, 2) + "。"), StoredText(setup, "4"));
        MilkyWay(setup, "cID0", 1d, "L5", 2000d, dieInfo: "PC-cID1,2");
        Assert.Equal(GraveText(named, "い", CauseWord(setup, 2) + "。"), StoredText(setup, "5"));
        // 表に無い死因の番号（kill_mes の 40・41）は 0 番の語。階ごとの名前の無い階は B<階> だけ。
        Assert.Equal(AsUndefined.Value, FloorOwnName(setup, 19, 5));
        MilkyWay(setup, "cID0", 1d, "L6", 2000d, party: "19,5,8,9", dieInfo: "ENE-1,40");
        Assert.Equal(GraveText(FloorWord(setup, 19, 5), TableName(setup, "enemyList", 1), CauseWord(setup, 0) + "。"), StoredText(setup, "6"));
        // アンデッドの階（3,1: AccessClass.as:964）はゾンビになる（欄 12 が 1）: 死因の語の最後の「た」を「て」に替えて「、ゾンビになった。」を続ける。
        // B<階> の形でない階（nameGet の固有の名前）は、階ごとの名前があっても続けない。
        Assert.NotEqual(AsUndefined.Value, FloorOwnName(setup, 3, 1));
        MilkyWay(setup, "cID1", 0d, "L7", 2000d, party: "3,1,8,9", dieInfo: "ENE-1,3");
        Assert.Equal("1", AsOps.ToString(ReplayResponse(setup, "charaData")).Split('/')[1].Split(',')[12]);
        Assert.EndsWith("た", CauseWord(setup, 3));
        Assert.Equal(GraveText(FloorWord(setup, 3, 1), TableName(setup, "enemyList", 1), CauseWord(setup, 3)[..^1] + "て、ゾンビになった。"), StoredText(setup, "7"));
        // 相手なしのゾンビ。
        MilkyWay(setup, "cID1", 0d, "L8", 2000d, party: "3,1,8,9", dieInfo: ",3");
        Assert.Equal(GraveText(FloorWord(setup, 3, 1), null, "たおれて、ゾンビになった。"), StoredText(setup, "8"));
    }

    [Fact]
    public void ログを置くときはアカウントの退避のキャラの欄11が指すログも残す()
    {
        // ログアウトで退避したキャラ（st_chara: 意図差分 AccessClass.as:1184）の LOG_NAME も墓の窓から読むので残す（R3）。
        var setup = Replay();
        MapLoad(setup, "1_2", 0d, DungeonXml);
        SaveLog(setup, "L1", 0d, 1176d, "", "");
        SaveLog(setup, "L2", 0d, 1177d, "", "");
        AsOps.Set(Path3(setup.Probe, "main", "mso", "data"), "st_chara", "sID0,0,う,0,kNo2,9,0,50,-1,-1,-1,2,0,0,1" + Empty10);
        SaveLog(setup, "L3", 0d, 1178d, "", "");
        var log = ReplayLog(setup);
        Assert.Equal(new object?[] { AsUndefined.Value, "L2", "L3" },
            new[] { Path3(log, "logs", "1"), Path3(log, "logs", "2", "logdata"), Path3(log, "logs", "3", "logdata") });
    }

    // graveload の意図差分が、ログのある項目のときだけ埋める欄（原作の文は入れない）。
    private static readonly string[] GraveFilled = { "playframe", "logid", "rescue0", "zitem", "zindex" };

    // 項目の文を返す infodata（PlayData.logPartySet :597-604 が "," で分ける。欄 3 = LOG_TEXT2 は "|" + 文、欄 6・7 は項目の logtype と版）。
    private static string GraveInfo(ReplaySetup setup, string number) =>
        "ID,IP,LOG_TEXT,|" + AsOps.ToString(StoredText(setup, number)) + ",,,1," + ReplayVersion + ",HELP_ID";

    [Fact]
    public void graveloadとgraveload2はLOG_NAMEの項目の文を返しログがあれば再生の欄を埋め項目が無ければ今のまま()
    {
        // 項目の無いうち（InishieReplayLog が空）と、0 番（番号の無いキャラの LOG_NAME）・無い番号は今のまま（原作の文と空のログで、log_time は 0）:
        // 意図差分の欄は無く、logver・logdata・infodata は項目が置かれた後も同じ値。
        var setup = Replay();
        SendReplay(setup, "graveload", "<data></data>", ("mydata", "0"), ("logtype", 0d));
        var empty = Fields(ReplayEnd(setup), new[] { "logver", "logdata", "infodata" });
        Assert.All(Fields(ReplayEnd(setup), GraveFilled), value => Assert.Equal(AsUndefined.Value, value));
        Assert.Equal(new object?[] { "cID0,0,あ,0,kNo0,5,100,40,-1,-1,-1,,0,0,3", MsoChara }, Fields(ReplayEnd(setup), new[] { "mainchara", "charadata" }));
        MapLoad(setup, "1_2", 0d, DungeonXml);
        MilkyWay(setup, "cID0", 1d, "L1", 2000d);
        foreach (var missing in new[] { "0", "9" })
        {
            SendReplay(setup, "graveload", "<data></data>", ("mydata", missing), ("logtype", 0d));
            Assert.Equal(empty, Fields(ReplayEnd(setup), new[] { "logver", "logdata", "infodata" }));
            Assert.All(Fields(ReplayEnd(setup), GraveFilled), value => Assert.Equal(AsUndefined.Value, value));
        }
        // 1 番（ログのある項目）: Main.accessEnd の graveload（Main.as:936-967）が読む欄をログと写しで埋め、infodata は項目の文。先頭の語
        // （行のログの名前: GraveLog.as:89-93）は ""。行のボタンの graveload2（GraveWindow.as:509-513）も同じ応答で、モードは要求のまま。
        Assert.Equal(GraveText(FloorWord(setup, 1, 2), null, "たおれた。"), StoredText(setup, "1"));
        foreach (var mode in new[] { "graveload", "graveload2" })
        {
            SendReplay(setup, mode, "<data></data>", ("mydata", "1"), ("logtype", 0d));
            Assert.Equal(new object?[]
                {
                    ReplayVersion, 2000d, "L1", "1", 0d, "", "", "", "", "", "3", FloorMain, FloorChara, FloorParty, Quest40, FloorItem, GraveInfo(setup, "1"),
                },
                Fields(ReplayEnd(setup), new[]
                {
                    "logver", "playframe", "logdata", "logid", "rescue", "rescue0", "delitem", "delmap", "encount", "zitem", "zindex", "mainchara",
                    "charadata", "partydata", "questdata", "itemdata", "infodata",
                }));
            Assert.Equal(mode, ReplayResponse(setup, "mode"));
            Assert.Equal(mode, GeneratorCorpus.Elements(Path3(setup.Probe, "main", "modes"))[^1]);
        }
        Assert.Empty(GeneratorCorpus.Elements(Path3(setup.Probe, "main", "errors")));
        // 2 番（ログの空の項目）: infodata は項目の文で、再生の欄は原作の空のログのまま（log_time は 0 で、「リプレイ」も行のボタンも出ない）。
        MilkyWay(setup, "cID1", 0d, "", 18000d);
        SendReplay(setup, "graveload", "<data></data>", ("mydata", "2"), ("logtype", 0d));
        Assert.Equal(new[] { empty[0], empty[1], GraveInfo(setup, "2") }, Fields(ReplayEnd(setup), new[] { "logver", "logdata", "infodata" }));
        Assert.All(Fields(ReplayEnd(setup), GraveFilled), value => Assert.Equal(AsUndefined.Value, value));
        Assert.Equal(AsOps.ToString(Path3(setup.Probe, "main", "mso", "data", "chara")).Split('/')[0], ReplayResponse(setup, "mainchara"));
    }

    private static object? ReplayEnd(ReplaySetup setup) => GeneratorCorpus.Elements(Path3(setup.Probe, "main", "ends"))[^1];

    // 起動の要求（Main.firstSet の ["first", …]。疑似サーバは原作の inishieFirst.xml を読む）。
    private static void FirstReplay(ReplaySetup setup) =>
        SendReplay(setup, "first", File.ReadAllText(Path.Combine(GenerationTests.Root, "data", "inishieFirst.xml")), ("account", "null<>testid<>testPass"));

    [Fact]
    public void 起動のfirstはlog_idを最新のログの番号にしログを置くとその番号にする()
    {
        // 起動（newFirstLCFunc の応答の前: AccessClass.as:378）は last（ログが無ければ ""）。タイトルのアイコン（PlaylogIcon.as:63）と
        // 窓（PlaylogWindow.as:94-97）が読む。保存（InishieReplayLog）は書かない。
        var setup = Replay();
        AsOps.Set(Path3(setup.Probe, "main"), "log_id", "X");
        FirstReplay(setup);
        Assert.Equal(("", "first"), (Path3(setup.Probe, "main", "log_id"), GeneratorCorpus.Elements(Path3(setup.Probe, "main", "modes"))[^1]));
        Assert.Null(setup.Save.Read("InishieReplayLog", "/"));
        // ログを置く（:393）と同じ番号。置かない要求（空の logdata）は変えない（ログの無い死亡と練習・チャレンジは、その意図差分のテストで見る）。
        MapLoad(setup, "1_2", 0d, DungeonXml);
        SaveLog(setup, "L1", 0d, 1176d, "", "");
        Assert.Equal("1", Path3(setup.Probe, "main", "log_id"));
        SaveLog(setup, "", 0d, 1300d, "", "");
        Assert.Equal("1", Path3(setup.Probe, "main", "log_id"));
        MilkyWay(setup, "cID1", 0d, "L2", 1500d);
        Assert.Equal("2", Path3(setup.Probe, "main", "log_id"));
        // 次の起動（同じ保存）: 最新の番号。
        var next = Replay(setup.Save);
        FirstReplay(next);
        Assert.Equal(("2", "first"), (Path3(next.Probe, "main", "log_id"), GeneratorCorpus.Elements(Path3(next.Probe, "main", "modes"))[^1]));
    }

    // loadlog の意図差分が埋める欄（Main.accessEnd の loadlog: Main.as:604-645 が読む）。
    private static readonly string[] LoadlogFilled =
    {
        "logver", "playframe", "logdata", "logid", "ip", "rescue", "rescue0", "delitem", "delmap", "encount", "zitem", "zindex", "mainchara", "charadata",
        "partydata", "questdata", "itemdata", "infodata",
    };

    [Fact]
    public void loadlogは番号のログを墓の文の無いinfodataとipの空で返し無い番号は今のまま()
    {
        // ぼうけんしゃ の ログの窓の要求（PlaylogWindow.as:328-332 の ["loadlog",logname,0]。access の最後の枝で mydata・logtype に入る:
        // AccessClass.as:315-320）。graveload と同じく、版・delitem・delmap・logtype は置いたときのログの値、キャラ・パーティー・quest・持ち物は
        // 写しの値（今の mso でない）。infodata は墓の文（graveWindow を読む）の無い形で、タイトルの墓の窓は無くてよい（move10Set が null にする:
        // TitleScreen.as:1288）。
        var setup = Replay();
        MapLoad(setup, "1_2", 0d, DungeonXml);
        SaveLog(setup, "L1", 4d, 1176d, "D1", "M1");
        AsOps.Set(Path3(setup.Probe, "main"), "version", "9.99998");
        Store(setup.Probe, ("quest", "MQ"), ("item", "MI"));
        AsOps.Set(Path3(setup.Probe, "main", "myTitleScreen"), "graveWindow", null);
        SendReplay(setup, "loadlog", "<data></data>", ("mydata", "1"), ("logtype", 0d));
        Assert.Equal(new object?[]
            {
                ReplayVersion, 1176d, "L1", "1", "", 0d, "", "D1", "M1", "", "", "3", FloorMain, FloorChara, FloorParty, Quest40, FloorItem,
                "ID,IP,LOG_TEXT,LOG_TEXT2,,,4," + ReplayVersion + ",HELP_ID",
            },
            Fields(ReplayEnd(setup), LoadlogFilled));
        Assert.Equal(new object?[] { "mapload", "savelog", "loadlog" }, GeneratorCorpus.Elements(Path3(setup.Probe, "main", "modes")));
        Assert.Empty(GeneratorCorpus.Elements(Path3(setup.Probe, "main", "errors")));
        // 無い番号は今のまま: 原作の最後の枝の trace と accessError で、accessEnd は無い。
        SendReplay(setup, "loadlog", "<data></data>", ("mydata", "9"), ("logtype", 0d));
        Assert.Equal(new object?[] { "loadlog" }, GeneratorCorpus.Elements(Path3(setup.Probe, "main", "errors")));
        Assert.Equal(new object?[] { "mapload", "savelog", "loadlog" }, GeneratorCorpus.Elements(Path3(setup.Probe, "main", "modes")));
    }

    [Fact]
    public void replayが0でないmaploadはログの地図の欄とmap_nameを返し写しを替えない()
    {
        // 再生の mapLoad（PlayScreen.as:637-648）は replay に Main.loaded_log（graveload の logid）を入れる。今の XML と保存の種で作った地図でなく、
        // 置いたときの地図を返す。
        var setup = Replay();
        MapLoad(setup, "1_2", 0d, DungeonXml);
        MilkyWay(setup, "cID0", 1d, "L1", 2000d);
        MapLoad(setup, "0_0", 0d, "<data><mapdata1>T1</mapdata1><mapdata2>T2</mapdata2><mapdata3>T3</mapdata3><soukomap>S</soukomap><emerge></emerge></data>");
        var floor = AsOps.Get(ReplayLog(setup), "floor");
        MapLoad(setup, "1_2", "1", "<data><mapdata map_no=\"2\">OTHER</mapdata><emerge>9,9,9,9,9,9</emerge></data>");
        Assert.Equal(new object?[] { "M2", null, null, null, null, "1,2,3,4,5,10", 0d, "" },
            Fields(ReplayEnd(setup), new[] { "mapdata", "mapdata1", "mapdata2", "mapdata3", "soukomap", "emerge", "rescue", "encount" }));
        Assert.Equal("1_1001", Path3(setup.Probe, "main", "myPlayScreen", "map_name"));
        Assert.Same(floor, AsOps.Get(ReplayLog(setup), "floor"));
    }

    [Fact]
    public void replayが0でないmaploadは今の保存でなく写しのpartyとquestを読み初期化とログアウトの後も止まらない()
    {
        // loaderComp_mapload は地図の欄を選ぶ前に party（:1214 の種・:1405 のエリア 9〜15 の emerge の組）と quest（:1216・:1223-1224 の 40 件）を
        // 読む。ぼうけんしゃ の ログは保存の中身に依らず残るので、初期化（gameclear: AccessClass.as:1142-1147 が "" にする）とログアウト（意図差分
        // :1184 が undefined にする）の後にも再生が届く。再生ではログの写しの party・quest を読み、写しの地図の欄と map_name を返す。
        const string AreaXml =
            "<data><mapdata map_no=\"5\">M5</mapdata><emergesA><emerge>1,2,3,4,5,10</emerge></emergesA><emergesB><emerge>6,7,8,9,10,11</emerge></emergesB></data>";
        var setup = Replay();
        MapLoad(setup, "9_5", 0d, AreaXml);
        SaveLog(setup, "L1", 0d, 1176d, "", "");
        foreach (var cleared in new object?[] { "", AsUndefined.Value })
        {
            Store(setup.Probe, ("party", cleared), ("quest", cleared));
            MapLoad(setup, "9_5", "1", "<data><mapdata map_no=\"5\">OTHER</mapdata><emergesA><emerge>9,9,9,9,9,9</emerge></emergesA></data>");
            Assert.Equal(new object?[] { "M5", "1,2,3,4,5,10", "9_5" },
                new[] { ReplayResponse(setup, "mapdata"), ReplayResponse(setup, "emerge"), Path3(setup.Probe, "main", "myPlayScreen", "map_name") });
            Assert.Equal("mapload", GeneratorCorpus.Elements(Path3(setup.Probe, "main", "modes"))[^1]);
        }
    }

    // ---- 街のログ（intent AccessClass.as:779・:1089・:1182・:1440 と PlayScreen.as:8・:616・:677・:704。plan 2026-12-05-server-release-wide-fixes の D1・§1.3） ----

    // 街の地図の mapload の応答の XML（地図は mapdata1〜3・soukomap: AccessClass.as:1228-1235）。
    private const string TownXml =
        "<data><mapdata1>T1</mapdata1><mapdata2>T2</mapdata2><mapdata3>T3</mapdata3><soukomap>S</soukomap><emerge>1,2,3,4,5,10</emerge></data>";

    // ザイーガの要求（PlayScreen.eventAccess :6008-6018 の ["eventsave", account, PC のキャラ, "zaeega"]: AccessClass.access :291-299）。応答の品。
    private static object? ZaeegaSale(ReplaySetup setup)
    {
        SendReplay(setup, "eventsave", "<data></data>", ("account", "acc"), ("mydata", "cID1,1,い,1,kNo1,4,90,28,-1,-1,-1"), ("eventtype", "zaeega"));
        Assert.Equal("zaeega", ReplayResponse(setup, "mode"));
        return ReplayResponse(setup, "item");
    }

    [Fact]
    public void ザイーガの品は今の階の写しの列へ売った順に足しloadlogとgraveloadのzitemで返し次の階の写しは空の列から始まる()
    {
        // 再生の街のザイーガは、loadlog・graveload の応答の zitem（Main.accessEnd が etcDataGet で控え、再生の mapload の後に "/" で分けて
        // zaeega_item_list へ入れる: Main.as:622・:686-689）を、売るたびに頭から落とす（Zaeega.as:95-101）。zaeega の枝の終わり（:779）は、応答の品
        // （Main.accessEnd の zaeega が itemDropSet で落とす文字列: Main.as:769-777）を今の階の写しの列の後ろへ足す（flush しない）。枝が読む
        // PlayScreen の zaeega_cnt と myItemOption は、PlayScreen の代わりの Object と記録係。
        var setup = Replay();
        var screen = Path3(setup.Probe, "main", "myPlayScreen")!;
        var town = new AsObject();
        AsOps.Set(town, "zaeega_cnt", 0d);
        AsOps.Set(screen, "town_data", town);
        AsOps.Set(screen, "myItemOption", New("ZaeegaOptionSpy"));
        MapLoad(setup, "0_-1", 0d, TownXml);
        var floor = AsOps.Get(ReplayLog(setup), "floor");
        Assert.Equal("", AsOps.Get(floor, "zitem"));
        string first = AsOps.ToString(ZaeegaSale(setup));
        Assert.Equal(first, AsOps.Get(floor, "zitem"));
        string second = AsOps.ToString(ZaeegaSale(setup));
        Assert.NotEqual(first, second);
        string sold = first + "/" + second;
        Assert.Equal(sold, AsOps.Get(floor, "zitem"));
        Assert.Null(setup.Save.Read("InishieReplayLog", "/"));
        // 日誌（logtype 3）でログを置く。loadlog と graveload（番号の項目）の応答の zitem は、ログの写しの列（置いた保存の中身も同じ）。
        SaveLog(setup, "LZ", 3d, 700d, "", "");
        foreach (var mode in new[] { "loadlog", "graveload" })
        {
            SendReplay(setup, mode, "<data></data>", ("mydata", "1"), ("logtype", 0d));
            Assert.Equal((mode, sold, "LZ"), (ReplayResponse(setup, "mode"), ReplayResponse(setup, "zitem"), ReplayResponse(setup, "logdata")));
        }
        var stored = SharedObject.getLocal(new FlashEnvironment { Save = setup.Save }, "InishieReplayLog", "/").data;
        Assert.Equal(sold, Path3(stored, "logs", "1", "floor", "zitem"));
        // 次の階の写し（mapload）は空の列から始まり、置いたログの列は変わらない。
        MapLoad(setup, "0_0", 0d, TownXml);
        Assert.Equal(("", sold), (Path3(ReplayLog(setup), "floor", "zitem"), Path3(ReplayLog(setup), "logs", "1", "floor", "zitem")));
        Assert.Empty(GeneratorCorpus.Elements(Path3(setup.Probe, "main", "errors")));
    }

    // PlayScreen の代わり（当てた mapLoad）。置き場は疑似サーバの代わりと同じ環境の物。
    private static object TownMap(ReplaySetup setup) =>
        AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.TownMapProbe", throwOnError: true)!), setup.Environment)!;

    private static object?[] Calls(object town, string spy) => GeneratorCorpus.Elements(Path3(town, spy, "calls"));

    [Fact]
    public void maploadを送らずに街の地図を作り直すと今の値の写しを書き地図の欄は前の写しの物でログはその写しから始まる()
    {
        // 街の地図をもう読んだ後（town_data.data_flag が真）の街の階の移動（PlayScreen.as:655-679）と倉庫へ下りる道（:681-706）は、mapload を
        // 送らずに town_mapCreate("") で作り直す。作り直す前（:677・:704）に、mapload の写し（AccessClass.as:1440）と同じ形で、getSaveData の
        // chara・party・quest・item（移動の datasave の応答を DataLoad した値: Main.as:973-995）・PC のキャラ（myPC.slotNo 番目）・map_name を書き、
        // 地図の欄（作り直しが使う、前の mapload の街の地図と emerge_backup: Main.as:698-702・Maps.as:4843-4851）は前の写しの物、zitem は ""
        // にする（flush しない）。
        var setup = Replay();
        MapLoad(setup, "0_0", 0d, TownXml);
        var before = AsOps.Get(ReplayLog(setup), "floor");
        var emerge = AsOps.Get(before, "emerge");
        Assert.NotEqual("", emerge);
        // 1F → 2F（up1。datasave の応答の party は 2F の位置と疑似サーバの新しい種・時刻: AccessClass.as:689-692）。PC は slotNo 1。
        const string Party2 = "0,-1,42,39,999,0000000000<>cID1,,0/cID0,,1";
        const string Item2 = "300,c,,cID1,0,0";
        var town = TownMap(setup);
        AsOps.Set(Path3(town, "Main", "playData"), "saveData", SaveArray(FloorChara, Party2, Quest40, Item2));
        Put(Path3(town, "myPC")!, ("slotNo", 1d));
        Put(town, ("map_name", "0_-1"));
        AsOps.Call(town, "mapLoad", "0_-1");
        var floor = AsOps.Get(ReplayLog(setup), "floor");
        Assert.NotSame(before, floor);
        Assert.Equal(new object?[] { FloorChara, Party2, Quest40, Item2, FloorMain, null, "T1", "T2", "T3", "S", emerge, 0d, "", "0_-1", "" },
            Fields(floor, FloorNames));
        Assert.Equal(new object?[] { "sndPlay 36" }, Calls(town, "snds"));
        Assert.Equal(new object?[] { "town_mapCreate " }, Calls(town, "myMap"));
        Assert.Empty(Calls(town, "Main"));
        Assert.Empty(GeneratorCorpus.Elements(AsOps.Get(town, "frames")));
        Assert.Null(setup.Save.Read("InishieReplayLog", "/"));
        // 日誌（logtype 3）のログは作り直しの写しから始まる: loadlog の応答は 2F の party・持ち物。
        SaveLog(setup, "LT", 3d, 600d, "", "");
        Assert.Same(floor, Path3(ReplayLog(setup), "logs", "1", "floor"));
        SendReplay(setup, "loadlog", "<data></data>", ("mydata", "1"), ("logtype", 0d));
        Assert.Equal(new object?[] { FloorMain, FloorChara, Party2, Quest40, Item2, "" },
            Fields(ReplayEnd(setup), new[] { "mainchara", "charadata", "partydata", "questdata", "itemdata", "zitem" }));
        // 1F の (37,27) から倉庫へ下りる道（down3。map_name は kaidanDown が "-1_1" にする: :5021。倉庫の datasave の応答の AREA は −1: AccessClass.as:564-567）
        // も同じ。地図の欄は前の写し（作り直しの写し）の物。
        const string Party3 = "-1,1,37,27,888,0000000000<>cID1,,0/cID0,,1";
        AsOps.Set(Path3(town, "Main", "playData"), "saveData", SaveArray(FloorChara, Party3, Quest40, Item2));
        Put(town, ("area", -1d), ("map_name", "-1_1"));
        AsOps.Call(town, "mapLoad", "-1_1");
        var souko = AsOps.Get(ReplayLog(setup), "floor");
        Assert.NotSame(floor, souko);
        Assert.Equal(new object?[] { FloorChara, Party3, Quest40, Item2, FloorMain, null, "T1", "T2", "T3", "S", emerge, 0d, "", "-1_1", "" },
            Fields(souko, FloorNames));
        Assert.Equal(new object?[] { "sndPlay 36", "sndPlay 36" }, Calls(town, "snds"));
        Assert.Equal(new object?[] { "town_mapCreate ", "town_mapCreate " }, Calls(town, "myMap"));
        Assert.Empty(Calls(town, "Main"));
        // 旗が偽（遊びの始まり・ダンジョンと宿の後）は今のまま mapload を送り（街の地図を持つので mapload2）、写しは疑似サーバの応答の前（:1440）
        // まで替えない。
        Put(Path3(town, "town_data")!, ("data_flag", false));
        Put(town, ("area", 0d), ("map_name", "0_0"));
        AsOps.Call(town, "mapLoad", "0_0");
        Assert.Equal(new object?[] { "accessSet " + string.Join("|", "mapload2", "acc", "0_0", "0", Quest40, Item2), "accessCheck" }, Calls(town, "Main"));
        Assert.Equal(new object?[] { "mapload" }, GeneratorCorpus.Elements(AsOps.Get(town, "frames")));
        Assert.Same(souko, AsOps.Get(ReplayLog(setup), "floor"));
        // 再生（replay_flag）は旗によらず mapload（replay は Main.loaded_log）を送り、写しを書かない（:637-653）。
        Put(Path3(town, "town_data")!, ("data_flag", true));
        Put(Path3(town, "Main")!, ("loaded_log", "1"));
        Put(town, ("replay_flag", true), ("map_name", "0_-1"));
        AsOps.Call(town, "mapLoad", "0_-1");
        Assert.Equal("accessSet " + string.Join("|", "mapload2", "acc", "0_-1", "1", Quest40, Item2), Calls(town, "Main")[^2]);
        Assert.Same(souko, AsOps.Get(ReplayLog(setup), "floor"));
        Assert.Equal(new object?[] { "town_mapCreate ", "town_mapCreate " }, Calls(town, "myMap"));
    }

    // ---- milkyway の種と時刻（intent AccessClass.as:1009。plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 5） ----

    [Fact]
    public void milkywayは保存のpartyの種と時刻を保ち保存の無いまま同じ階の2回目の死亡も受ける()
    {
        // 意図差分（2026-12-05 ユーザー決定「種と時刻を保つ」）: 原作の milkyway は保存の party を要求の partydata（先頭 4 欄: PlayScreen.getPartyStr
        // :5800）のまま書き（:1009）、datasave・gamestart が書いた種と時刻の欄 4・5 を消すので、保存の無いまま来る次の milkyway の :937-938 の
        // pTIME.substr が TypeError #1010 になる。当てた行は欄 4・5 を今の保存の値（:936-937 の pSEED・pTIME）のまま残す。応答の partyData は原作のまま。
        var setup = Replay();
        var data = Path3(setup.Probe, "main", "mso", "data");
        // 仲間（cID1）の死（gameover 0）。
        MilkyWay(setup, "cID1", 0d, "", 1500d);
        Assert.Equal(("1,2,8,9,555,0000054321<>cID0,,0", "1,2,8,9<>cID0,,0", "savelog"),
            (AsOps.Get(data, "party"), ReplayResponse(setup, "partyData"), ReplayResponse(setup, "mode")));
        var index = AsOps.ToNumber(AsOps.Get(data, "dropRandIndex"));
        // 保存の無いまま同じ階で PC（cID0）の死（gameover 1。街 0,0 へ）: 同じ種と時刻で、dropRandIndex の続きから 1 回引いて 4 つ飛ばす（:943-989）。
        MilkyWay(setup, "cID0", 1d, "", 1600d);
        Assert.Equal(("0,0,8,9,555,0000054321<>cID0,,0", "0,0,8,9<>cID0,,0", "deadsave"),
            (AsOps.Get(data, "party"), ReplayResponse(setup, "partyData"), ReplayResponse(setup, "mode")));
        Assert.Equal(index + 5, AsOps.ToNumber(AsOps.Get(data, "dropRandIndex")));
    }

    // ---- 小さい地図のユニークの品の色（intent MapIcon.as:26・:45・:149・:214・:220。plan 2026-12-05-minimap-unique-color の U1〜U4） ----
    // 期待値は、原作の行の矩形（:149 の品の点・:152 の PC）と、置き場の原作の色の表（:42 の colors1・:45 の colors4。原作の色をテストへ
    // 写さない）と、plan の U3 の色から作る。

    // plan U3: ユニークの品の点の赤紫の巡り（明るさの巡りは colors4 と同じ 12 段）。
    private static readonly double[] RareDotColors =
        [0x440044, 0x660066, 0x880088, 0xAA00AA, 0xCC00CC, 0xEE00EE, 0xFF00FF, 0xEE00EE, 0xCC00CC, 0xAA00AA, 0x880088, 0x660066];

    // 置き場の原作の MapIcon.as の構築の色の表（name は colors1 か colors4）。
    private static double[] OriginalMapIconColors(string name)
    {
        var line = File.ReadLines(Path.Combine(GenerationTests.Root, "ffdec_export/script/scripts", "MapIcon.as"))
            .First(text => text.Contains("this." + name + " = Vector.<uint>([", StringComparison.Ordinal));
        var start = line.IndexOf("([", StringComparison.Ordinal) + 2;
        return line[start..line.IndexOf("])", start, StringComparison.Ordinal)].Split(',').Select(double.Parse).ToArray();
    }

    // 1 F 回し（マウスは乗せるなら (430, 10)、乗せないなら (0, 0)）、その F の画面の絵への fillRect を (x, y, 幅, 高さ, 色) の順で返す。
    private static (double, double, double, double, double)[] MiniMapFrame(object icon, bool over)
    {
        Put(Path3(icon, "myparent", "myPC")!, ("mouse_x", over ? 430d : 0d), ("mouse_y", over ? 10d : 0d));
        AsOps.Set(icon, "img", New("ImgSpy"));
        AsOps.Call(icon, "moveAction");
        var calls = Drawn(icon);
        var fills = new List<(double, double, double, double, double)>();
        for (int i = 0; i < calls.Length; i += calls[i] is "fill" ? 6 : 7)
            if (calls[i] is "fill") fills.Add(((double)calls[i + 1]!, (double)calls[i + 2]!, (double)calls[i + 3]!, (double)calls[i + 4]!, (double)calls[i + 5]!));
        return fills.ToArray();
    }

    // 乗せた F の fillRect: 品の点（drops の添字の順。:149 の矩形）を色の index 番目で、終わりに PC（(20, 30)。:152）を colors1 で。
    private static (double, double, double, double, double)[] MiniMapDots(int index, params (int Mx, int My, bool Rare)[] items)
    {
        var plain = OriginalMapIconColors("colors4");
        return items.Select(item => (314d + item.Mx * 3 - 6, 44d + item.My * 3 - 6, 3d, 3d, item.Rare ? RareDotColors[index] : plain[index]))
            .Append((314d + 20 * 3 - 7, 44d + 30 * 3 - 7, 5d, 5d, OriginalMapIconColors("colors1")[index])).ToArray();
    }

    [Fact]
    public void 小さい地図はrareの品の点を赤紫の巡りでほかの品の点を原作の黄の巡りでdropsの添字の順に塗る()
    {
        // PC は (20, 30)。床の品は drops の添字 3（rare。(10, 12)）・7（通常。(25, 40)）・12（rare。(51, 2)）・40（通常。(2, 51)）で、
        // 間の添字は空き。置く順は添字の順と違えておく。
        var icon = New("MapIconProbe", 20, 30);
        AsOps.Call(icon, "drop", 40, 2, 51, false);
        AsOps.Call(icon, "drop", 3, 10, 12, true);
        AsOps.Call(icon, "drop", 12, 51, 2, true);
        AsOps.Call(icon, "drop", 7, 25, 40, false);
        // 1 F 目は乗せない: viewSet（count 30 → 31。:104-108）が点の位置を取り、窓と点は描かない。
        Assert.Empty(MiniMapFrame(icon, over: false));
        // 2 F 目に乗せる: color_cnt 2 → 色の 1 番目。
        var items = new[] { (10, 12, true), (25, 40, false), (51, 2, true), (2, 51, false) };
        Assert.Equal(MiniMapDots(1, items), MiniMapFrame(icon, over: true));
        // 14 F 目（3〜13 F も乗せたまま）: color_cnt 14 → 7 番目。
        for (int frame = 3; frame < 14; frame++) MiniMapFrame(icon, over: true);
        Assert.Equal(MiniMapDots(7, items), MiniMapFrame(icon, over: true));
        // 次の viewSet（31 F 目。:214・:220）は点と rare を作り直す: 添字 3 を通常の品、7 を rare の品に替えると、31 F 目（color_cnt 7 → 3 番目）
        // から色が入れ替わる。
        AsOps.Call(icon, "drop", 3, 10, 12, false);
        AsOps.Call(icon, "drop", 7, 25, 40, true);
        for (int frame = 15; frame < 31; frame++) MiniMapFrame(icon, over: true);
        Assert.Equal(MiniMapDots(3, (10, 12, false), (25, 40, true), (51, 2, true), (2, 51, false)), MiniMapFrame(icon, over: true));
    }

    [Fact]
    public void 小さい地図はrareの品が無ければ品の点を全部原作の黄の巡りで塗る()
    {
        var icon = New("MapIconProbe", 20, 30);
        AsOps.Call(icon, "drop", 499, 51, 51, false);
        AsOps.Call(icon, "drop", 0, 2, 2, false);
        Assert.Empty(MiniMapFrame(icon, over: false));
        Assert.Equal(MiniMapDots(1, (2, 2, false), (51, 51, false)), MiniMapFrame(icon, over: true));
    }

    // ---- Twitter のボタンを出さない（intent GraveWindow.as:230・MesDialog.as:344。plan 2026-12-05-no-twitter の T1・§1.2） ----

    // ボタンの絵（3 コマ × 36×36: TwitterButton.as:27-31・:93）の代わり: 不透明な 1 色。
    private sealed class ButtonAssets : IFlashAssets
    {
        public BitmapAsset? Bitmap(string className) =>
            className == "img_interface2" ? new BitmapAsset(108, 36, Enumerable.Repeat(0xFF336699u, 108 * 36).ToArray()) : null;

        public object? Sound(string className) => null;
        public TimelineSymbol? MovieClip(string className) => null;
    }

    [Theory]
    [InlineData("grave", 60, 22)]     // 墓の窓: ボタンは窓の位置 + (24, 12)（GraveWindow.as:227-228）
    [InlineData("notice", 60, 110)]   // 知らせの窓の種類 2: ボタンは (60, 110)（MesDialog.as:276-277）
    public void 墓の窓と種類2の知らせの窓はTwitterのボタンを回さず押しても描かずブラウザの遷移の口を呼ばない(string window, int x, int y)
    {
        var urls = new List<string>();
        var environment = new FlashEnvironment { Assets = new ButtonAssets(), NavigateToUrl = urls.Add };
        var probe = AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.TwitterWindowProbe", throwOnError: true)!), environment)!;
        var image = (BitmapData)AsOps.Get(probe, "img")!;
        // ボタンの上で、重ねる → 押す → 離す（TwitterButton.as:43-73: 離しで MouseClick → navigateToURL）を 1 F ずつ。
        environment.SetStageMouse(x + 10, y + 10);
        void Press(Action frame)
        {
            foreach (var down in new[] { false, true, false })
            {
                AsOps.Set(probe, "mouse_flag", down);
                frame();
            }
        }
        // 窓を回す: ボタンは回らない（絵は黒のまま・口は呼ばれない・窓の over_flag へ足す値は偽のまま）。ボタンの位置の行は原作のまま。
        Press(() => AsOps.Call(probe, window));
        Assert.Empty(urls);
        Assert.Equal(0u, image.getPixel(x + 10, y + 10));
        Assert.Equal(false, AsOps.Get(probe, "over_flag"));
        Assert.Equal(((double)x, (double)y), (Path3(probe, "myTwitterButton", "x"), Path3(probe, "myTwitterButton", "y")));
        // 同じ押し方でボタンを直に回すと、絵を描いて口を 1 回呼ぶ（上の 3 F でボタンが回っていれば、こうなる）。
        var button = AsOps.Get(probe, "myTwitterButton");
        Press(() => AsOps.Call(button, "moveAction"));
        Assert.Single(urls);
        Assert.Equal(0x336699u, image.getPixel(x + 10, y + 10));
    }

    // ---- タイトルを外す前のコードの窓の片付け（intent TitleScreen.as:2740。plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 7） ----

    [Fact]
    public void RemoveTitleはコードの窓が残っていれば入力欄を外して窓をnullにしてから描き窓が無ければ描くだけ()
    {
        // 意図差分（2026-12-05 ユーザー決定）: コードの窓の閉じる動きの途中（close_flag が真で windowCheck が偽: TitleScreen.as:2606-2611）に
        // スタートを押すと、move14 が回らず（StartIcon.as:148 の move_mode = -1）欄が残ったまま RemoveTitle の画面の写し（:2740）へ進み、
        // 文字のある TextField を含む draw で止まる（Runtime の部分の印）。描く前に、:1291-1295 と同じ片付けで欄を外し、窓を null にする。
        var open = New("TitleDrawProbe", true);
        var window = AsOps.Get(open, "codeWindow");
        AsOps.Call(open, "remove");
        var drawn = Path3(open, "Main", "temp_img");
        Assert.Equal((1d, false), (AsOps.Get(drawn, "count"), AsOps.Get(drawn, "held")));
        Assert.Same(open, AsOps.Get(drawn, "target"));
        Assert.Equal(false, AsOps.Get(window, "text_flag"));
        Assert.Empty(((Sprite)open).__as3_children);
        Assert.Null(AsOps.Get(open, "codeWindow"));
        // 窓が無いとき（閉じ終わった・開いていない）は原作のまま描くだけ（子はそのまま）。
        var closed = New("TitleDrawProbe", false);
        AsOps.Call(closed, "remove");
        drawn = Path3(closed, "Main", "temp_img");
        Assert.Equal((1d, true), (AsOps.Get(drawn, "count"), AsOps.Get(drawn, "held")));
        Assert.Same(closed, AsOps.Get(drawn, "target"));
        Assert.Single(((Sprite)closed).__as3_children);
        Assert.Null(AsOps.Get(closed, "codeWindow"));
    }

    // ---- ひみつのコードと贈り物（intent AccessClass.as:796・:1158-1164・:1168・:1174-1175・:1706 と GiftLog.as:66。plan 2026-12-05-server-release-wide-fixes §1.1） ----

    // 今の時刻の口は 2027-01-02 18:07:30.750 UTC（秒の時刻はミリ秒の端を切る）で、時間帯の口は +9:00（地方時は 1 月 3 日 3 時 7 分）。
    private static readonly double GiftClock = new DateTimeOffset(2027, 1, 2, 18, 7, 30, 750, TimeSpan.Zero).ToUnixTimeMilliseconds();
    private static readonly long GiftSecond = (long)Math.Floor(GiftClock / 1000);
    private const long Day = 86400;

    private sealed class GiftTime
    {
        public double Now = GiftClock;
    }

    private static FlashEnvironment GiftEnvironment(GiftTime time) => new()
    {
        RandomSeed = 1, Save = new MemorySave(), Clock = () => time.Now,
        TimeZone = TimeZoneInfo.CreateCustomTimeZone("+9", TimeSpan.FromHours(9), "+9", "+9"),
    };

    // 疑似サーバ（当てた newloaderCompleteFunc。ReplayLogProbe）と、タイトルのコードの窓の代わり（送信の後の loading_flag は真）。
    private static (object Probe, GiftTime Time, object Window) Gift()
    {
        var time = new GiftTime();
        var environment = GiftEnvironment(time);
        var probe = AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.ReplayLogProbe", throwOnError: true)!), environment)!;
        var window = AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.GiftCodeWindowSpy", throwOnError: true)!), environment)!;
        var title = Path3(probe, "main", "myTitleScreen");
        AsOps.Set(title, "codeWindow", window);
        AsOps.Set(title, "loading_flag", true);
        return (probe, time, window);
    }

    // 贈り物の文字列（品番/ID//文/受け取った秒の時刻）。中身は原作の品でなくてよい（読むのは欄 1 と欄 4 と、受け取りの欄 0〜2）。
    private static string GiftRow(int number, long second) => $"{number}/g{number}//X/{second}";

    // 原作の 1 つ目の正しいコードと、その贈り物の文字列と品の名前（setCode の最初の枝。置き場の当てた行から読み、テストへ写さない）。
    private static (string Code, string Gift, string Name) OriginalCode()
    {
        var match = System.Text.RegularExpressions.Regex.Match(Lines("AccessClass.as", 1706, 1737),
            "if\\(code == \"([^\"]+)\"\\)\\s*\\{\\s*return \\[\\[\"([^\"]+)\"\\],\"([^\"]+)\"\\];");
        Assert.True(match.Success);
        return (match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value);
    }

    [Fact]
    public void codesendは正しいコードなら品の名前を返し時刻を足した贈り物を足し違うコードなら保存を変えずに誤りの窓へ出す()
    {
        var (probe, _, window) = Gift();
        var (code, gift, name) = OriginalCode();
        var expired = GiftRow(1, GiftSecond - 30 * Day);
        var kept = GiftRow(2, GiftSecond - 30 * Day + 1);
        Store(probe, ("gift", expired + "<>" + kept));
        Send(probe, "codesend", ("mycode", code));
        // 応答の mes は品の名前だけ（窓は Main.as:1231-1241 の sendEnd(0,mes)）。保存は 30 日たった物を除き、5 つ目に受け取った秒の時刻を
        // 足した贈り物を足す。数は足した後の数。書き出しは除いた物の書き戻しと、足した後の 2 回。疑似サーバは窓に触れない。
        Assert.Equal(new object?[] { "codesend" }, Modes(probe));
        Assert.Equal((name, 2d), (Response(probe, "mes"), AsOps.ToNumber(Response(probe, "giftcount"))));
        Assert.Equal(kept + "<>" + gift + "/" + GiftSecond, Stored(probe, "gift"));
        Assert.Equal(2d, Flushes(probe));
        Assert.Empty(GeneratorCorpus.Elements(AsOps.Get(window, "ends")));
        Assert.Equal(true, Path3(probe, "main", "myTitleScreen", "loading_flag"));

        // 違うコード: オンライン版の誤りの応答（Main.as:1605-1612・:1619）と同じく、窓の sendEnd(1,"") と loading_flag を下ろすことだけをし、
        // 名前の無いモードの accessEnd で片付ける（accessError は呼ばない）。贈り物は読まず、保存を変えず書き出さない（30 日たった物も残る）。
        Store(probe, ("gift", expired + "<>" + kept));
        Send(probe, "codesend", ("mycode", "wrong0"));
        Assert.Equal(new object?[] { "codesend", "" }, Modes(probe));
        var ends = GeneratorCorpus.Elements(AsOps.Get(window, "ends"));
        Assert.Single(ends);
        var end = GeneratorCorpus.Elements(ends[0]);
        Assert.Equal((1d, (object?)""), (AsOps.ToNumber(end[0]), end[1]));
        Assert.Equal(false, Path3(probe, "main", "myTitleScreen", "loading_flag"));
        Assert.Empty(GeneratorCorpus.Elements(Path3(probe, "main", "errors")));
        Assert.Equal(expired + "<>" + kept, Stored(probe, "gift"));
        Assert.Equal(2d, Flushes(probe));
    }

    [Fact]
    public void giftcountとgiftloadは受け取ってから30日たった物を除いて書き戻し残した物の数と列を返す()
    {
        var (probe, time, _) = Gift();
        // 境目: ちょうど 30 × 86400 秒たった物は除き、1 秒前の物は残す（GiftLog.as:66 の残りの日数は、残す物では 0 より大きい）。
        var over = GiftRow(1, GiftSecond - 40 * Day);
        var edge = GiftRow(2, GiftSecond - 30 * Day);
        var last = GiftRow(3, GiftSecond - 30 * Day + 1);
        var fresh = GiftRow(4, GiftSecond);
        Store(probe, ("gift", string.Join("<>", over, edge, last, fresh)));
        Send(probe, "giftcount");
        Assert.Equal(2d, AsOps.ToNumber(Response(probe, "giftcount")));
        Assert.Equal(last + "<>" + fresh, Stored(probe, "gift"));
        Assert.Equal(1d, Flushes(probe));
        // 除く物が無ければ書き出さない。
        Send(probe, "giftcount");
        Assert.Equal(2d, AsOps.ToNumber(Response(probe, "giftcount")));
        Assert.Equal(1d, Flushes(probe));
        // 1 秒進むと last がちょうど 30 日: giftload の応答（GiftWindow.loadEnd と giftIcon.countSet: Main.as:997-1007）も残した物だけ。
        time.Now += 1000;
        Send(probe, "giftload");
        Assert.Equal((fresh, 1d), (Response(probe, "gift"), AsOps.ToNumber(Response(probe, "giftcount"))));
        Assert.Equal(fresh, Stored(probe, "gift"));
        Assert.Equal(2d, Flushes(probe));
        // 全部除くと空（窓は空の一覧: GiftWindow.as:324-327。アイコンは隠れる: GiftIcon.as:167-171）。
        time.Now += 30 * Day * 1000;
        Send(probe, "giftload");
        Assert.Equal(("", 0d), (Response(probe, "gift"), AsOps.ToNumber(Response(probe, "giftcount"))));
        Assert.Equal("", Stored(probe, "gift"));
        Assert.Equal(3d, Flushes(probe));
        Assert.Equal(new object?[] { "giftcount", "giftcount", "giftload", "giftload" }, Modes(probe));
        // 贈り物の無い保存（gift が undefined）は 0 で、書き出さない。
        var (empty, _, _) = Gift();
        Send(empty, "giftcount");
        Assert.Equal((0d, 0d), (AsOps.ToNumber(Response(empty, "giftcount")), Flushes(empty)));
        Assert.Equal(AsUndefined.Value, Stored(empty, "gift"));
    }

    [Fact]
    public void 受け取りは時刻の欄も外して倉庫へ入れる()
    {
        // eventsave の giftget（AccessClass.as:780-834）: 名前の欄（:796）と時刻の欄を外した 3 欄 + ",0,2," + 倉庫の位置。倉庫の段 0
        // （quest の 16 番目の 0）の最初の空きは 55（:800-822）。保存の品の欄 4 が 2 なので倉庫に入る（PlayData.as:253-256）。
        var (probe, _, _) = Gift();
        var get = GiftRow(1, GiftSecond);
        var other = GiftRow(2, GiftSecond);
        Store(probe, ("gift", get + "<>" + other), ("quest", Quest40), ("item", FloorItem));
        Send(probe, "eventsave", ("eventtype", "giftget_g1"), ("mydata", ""));
        Assert.Equal(new object?[] { "giftget" }, Modes(probe));
        Assert.Equal(FloorItem + "/1,g1,,0,2,55", Stored(probe, "item"));
        Assert.Equal(other, Stored(probe, "gift"));
    }

    [Fact]
    public void 贈り物の窓の行は受け取った日時と今の時刻から数えた残りの日数を出す()
    {
        // GiftLog.as:66 の意図差分（plan E2）: 残りの日数は疑似サーバの固定の server_time（86400）でなく今の秒の時刻から数える。日時の語は
        // 受け取った時刻の地方時の M/D HH:MM（GiftLog.as:64-80）。
        var time = new GiftTime();
        var probe = AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated.GiftLogProbe", throwOnError: true)!), GiftEnvironment(time))!;
        var row = GiftRow(1, GiftSecond);
        (double, object?) Row()
        {
            var values = GeneratorCorpus.Elements(AsOps.Call(probe, "row", probe, row));
            return (AsOps.ToNumber(values[0]), values[1]);
        }
        Assert.Equal((30d, (object?)"1/3 03:07"), Row());
        time.Now = (GiftSecond + Day + 1) * 1000d;
        Assert.Equal((28d, (object?)"1/3 03:07"), Row());
        time.Now = (GiftSecond + 26 * Day) * 1000d;
        Assert.Equal((4d, (object?)"1/3 03:07"), Row());
        // 消える 1 秒前（最後の 1 日）は 0（int は 0 の方へ切る）。
        time.Now = (GiftSecond + 30 * Day - 1) * 1000d;
        Assert.Equal((0d, (object?)"1/3 03:07"), Row());
    }

    // ---- オンラインの経路（intent Main.as:27・:252 と AccessClass.as:41・:333。plan 2026-12-06-online-server-phase0 §1.3） ----

    private const string Server = "http://127.0.0.1:8080/";

    // データの口の代わり（読んだ URL を残し、空の XML を返す）。
    private sealed class NetData : IFlashData
    {
        public readonly List<string> Urls = new();

        public byte[]? Read(string url)
        {
            Urls.Add(url);
            return Encoding.UTF8.GetBytes("<data></data>");
        }
    }

    private sealed record NetSetup(FlashEnvironment Environment, FakeNet Net, NetData Data, object Main, object Access);

    private static object NewNet(string className, FlashEnvironment environment, params object?[] arguments) =>
        AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated." + className, throwOnError: true)!), environment, arguments)!;

    // Main の代わりの server_url を server にして、当てた access で first を送る（account は Main.as:265 の形）。
    private static NetSetup SendFirst(string server, Func<int> timer)
    {
        var net = new FakeNet();
        var data = new NetData();
        var environment = new FlashEnvironment { Net = net, Data = data, Timer = timer };
        var main = NewNet("NetMainProbe", environment);
        AsOps.Set(main, "server_url", server);
        var access = NewNet("NetAccessProbe", environment, main);
        AsOps.Call(access, "access", AsArray.Of("first", "1<>id<>pw"));
        return new NetSetup(environment, net, data, main, access);
    }

    // Main の代わりの記録（accessEnd・accessError の [モード, 欄か文]）。
    private static (object? Mode, object? Value)[] NetCalls(object main, string name) =>
        GeneratorCorpus.Elements(AsOps.Get(main, name)).Select(call => GeneratorCorpus.Elements(call)).Select(pair => (pair[0], pair[1])).ToArray();

    // 受け手の関数の最初の文字列（language_no 0 の文。置き場の原作から読み、テストへ写さない）。
    private static string FirstText(string header) => Function("AccessClass.as", header).Split('"')[1];

    [Fact]
    public void server_urlがあるとdataのXMLを読まずにinishie_cgiへmodeとaccountとtrialとversionをPOSTする()
    {
        var setup = SendFirst(Server, () => 1000);
        var sent = Assert.Single(setup.Net.Sent);
        Assert.Equal((Server + "inishie.cgi", "POST"), (sent.Url, sent.Method));
        var fields = new URLVariables(Encoding.UTF8.GetString(sent.Body));
        Assert.Equal(new object?[] { "mode", "account", "trial", "version" }, AsOps.ForInKeys(fields));
        Assert.Equal(new object?[] { "first", "1<>id<>pw", "", "9.99999" }, AsOps.ForInKeys(fields).Select(name => AsOps.Get(fields, (string)name!)));
        Assert.Empty(setup.Data.Urls);
        Assert.Equal(0, setup.Environment.__as3_PendingCompletions);
        Assert.Empty(NetCalls(setup.Main, "ends"));
    }

    [Fact]
    public void 応答のerrorが無いか空ならaccessEndへ応答のモードと欄を渡しerrorがあればaccessErrorへ文を渡す()
    {
        // loaderCompleteFunc（AccessClass.as:1743-1753）。応答は VARIABLES で decode した欄。
        foreach (string body in new[] { "mode=first&time=86400", "mode=first&error=&time=86400" })
        {
            var setup = SendFirst(Server, () => 1000);
            setup.Environment.__as3_CompleteNet(new FlashNetResponse(101, 200, Encoding.UTF8.GetBytes(body)));
            var end = Assert.Single(NetCalls(setup.Main, "ends"));
            Assert.Equal(("first", "86400"), (end.Mode, AsOps.Get(end.Value, "time")));
            Assert.Empty(NetCalls(setup.Main, "errors"));
        }
        var failed = SendFirst(Server, () => 1000);
        failed.Environment.__as3_CompleteNet(new FlashNetResponse(101, 200,
            Encoding.UTF8.GetBytes("mode=first&error=" + AsGlobal.escapeMultiByte("テストの もんだい"))));
        Assert.Equal(new[] { ((object?)"first", (object?)"テストの もんだい") }, NetCalls(failed.Main, "errors"));
        Assert.Empty(NetCalls(failed.Main, "ends"));
    }

    [Fact]
    public void 通信の失敗は送ったモードと原作の文でaccessErrorを呼ぶ()
    {
        // URLLoaderIOErrorFunc（AccessClass.as:1755-1765）。
        var setup = SendFirst(Server, () => 1000);
        setup.Environment.__as3_CompleteNet(new FlashNetResponse(101, 0, null));
        Assert.Equal(new[] { ((object?)"first", (object?)FirstText("private function URLLoaderIOErrorFunc")) }, NetCalls(setup.Main, "errors"));
        Assert.Empty(NetCalls(setup.Main, "ends"));
    }

    [Fact]
    public void 応答が無いまま30秒を過ぎると1回目はやめて同じ要求を送り直し2回目はタイムアウトのaccessErrorを呼ぶ()
    {
        // loadEnterFrameFunc（AccessClass.as:1777-1800）: int(getTimer() / 1000) が access_time + 30 を超えたフレームで数える。access_time は
        // 送ったときの int(getTimer() / 1000)（:333 の意図差分）。送り直しは access（:36）からで、access_time も入れ直す。
        int now = 1000;
        var setup = SendFirst(Server, () => now);
        void Frame(int milliseconds)
        {
            now = milliseconds;
            FrameLifecycle.RunAllPhases(setup.Environment);
        }
        Frame(31999);
        Assert.Equal((1, 0), (setup.Net.Sent.Count, setup.Net.Cancelled.Count));
        Frame(32000);
        Assert.Equal(new[] { 101 }, setup.Net.Cancelled);
        Assert.Equal(2, setup.Net.Sent.Count);
        Assert.Equal((setup.Net.Sent[0].Url, Encoding.UTF8.GetString(setup.Net.Sent[0].Body)),
            (setup.Net.Sent[1].Url, Encoding.UTF8.GetString(setup.Net.Sent[1].Body)));
        Frame(62999);
        Assert.Empty(NetCalls(setup.Main, "errors"));
        Frame(63000);
        Assert.Equal(new[] { ((object?)"first", (object?)FirstText("private function loadEnterFrameFunc")) }, NetCalls(setup.Main, "errors"));
        Assert.Equal((2, 1), (setup.Net.Sent.Count, setup.Net.Cancelled.Count));
        Assert.Empty(NetCalls(setup.Main, "ends"));
    }

    [Fact]
    public void server_urlが空ならdataのXMLを読み送らず時間切れも数えない()
    {
        int now = 1000;
        var setup = SendFirst("", () => now);
        Assert.Empty(setup.Net.Sent);
        Assert.Equal(new[] { "data\\inishieFirst.xml" }, setup.Data.Urls);
        Assert.Equal(1, setup.Environment.__as3_DeliverCompletions());
        Assert.Equal(new object?[] { "<data></data>" }, GeneratorCorpus.Elements(AsOps.Get(setup.Access, "reads")));
        now = 63000;
        FrameLifecycle.RunAllPhases(setup.Environment);
        Assert.Empty(setup.Net.Sent);
        Assert.Empty(NetCalls(setup.Main, "errors"));
    }

    [Fact]
    public void FlashVarsのserverがあればserver_urlへ入れ無ければ空のまま()
    {
        foreach (var (server, expected) in new[] { ((object?)Server, Server), (null, "") })
        {
            var main = NewNet("NetMainProbe", new FlashEnvironment());
            var parameters = new AsObject();
            parameters["myid"] = "7";
            if (server is not null) parameters["server"] = server;
            AsOps.Call(main, "flashVars", parameters);
            Assert.Equal(("7", expected), (AsOps.Get(main, "myID"), AsOps.Get(main, "server_url")));
        }
    }
}
