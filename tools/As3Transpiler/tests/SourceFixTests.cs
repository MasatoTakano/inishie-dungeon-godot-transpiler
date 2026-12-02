using System.Diagnostics;
using System.Reflection;
using As3Transpiler.Runtime;
using As3Transpiler.Translation;
using Xunit;

namespace As3Transpiler.Tests;

// 入力の差分の一覧（tools/As3Transpiler/source-fixes.txt。Godot での起動の設計 §5）を当てた生成物の意味を、1 か所ずつ確かめる。
// 原作の一覧を、原作の入力（ffdec_export/script/scripts）の写しへ差分の道具（source_fixes.py apply）で当て、当てた関数（原作の行のまま）を
// 小さいクラス（関数が読むフィールドと、相手の代わりの記録係）へ入れて、fresh に解析 → 生成 → 実コンパイル → 実行する。
// 期待値は、一覧の根拠の p-code の命令から手で計算した値。FFDec の文のままなら違う値になる（段1 plan §6 の Task 5 の未決 6 の影響の表。
// 値は括弧の中）。意図差分は、初期化の後の quest（AccessClass.as:439。期待値は当てた原作の行から）をここで確かめる。BGM の意図差分
// （Sounds.as）は SoundGenerationTests（当てた文の形は tests/test_source_fixes.py）。
[Collection(FrontendCollection.Name)]
public sealed class SourceFixTests
{
    private static readonly string[] Files =
        { "Chara.as", "FontClass.as", "KrakenParts.as", "PlayScreen.as", "PutLightningSC.as", "PutMeteorSC.as", "StrongHold.as", "Summon.as", "EndingImage.as",
          "AccessClass.as" };

    // 一覧を当てた原作のファイル（ファイル名 → 行）。
    private static readonly Lazy<IReadOnlyDictionary<string, string[]>> Patched = new(() =>
    {
        var output = Path.Combine(@"%TEMP%\opencode", "as3-source-fix-tests", Guid.NewGuid().ToString("N"));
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
    };

    private static readonly Lazy<Assembly> Compiled = new(() =>
    {
        var sources = Sources();
        var asts = GenerationTests.Survey(sources);
        var results = new Translator(typeof(AsOps).Assembly).TranslateSet(sources.Keys.Select(key => asts[key]).ToArray());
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
}
