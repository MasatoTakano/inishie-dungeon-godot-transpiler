using System.Reflection;
using As3Transpiler.Runtime;
using As3Transpiler.Translation;

namespace As3Transpiler.Tests;

// 生成器の規則のテストの入力（小さい AS3）。全部を1回の frontend の起動（survey）で fresh に解析し、成功する組は1回で生成・実コンパイルする
// （Java の起動の数を抑える）。名前・定数・式は原作から変えてある。原作のファイル（MTrandom・MyMath）も同じ起動で解析する。
internal static class GeneratorCorpus
{
    // 生成・実コンパイル・実行する組（診断 0 件）。
    public static readonly IReadOnlyDictionary<string, string> Sources = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Values.as"] = """
            package
            {
               public class Values
               {
                  public var i:int;
                  public var u:uint;
                  public var n:Number;
                  public var b:Boolean;
                  public var s:String;
                  public var a:*;
                  public var o:Object;
                  public var later:Values;
                  public var seven:int = 7;
                  public var mask:uint = 4294967295;
                  public var ratio:Number = 0.25;
                  public var minus:int = -3;
                  public var on:Boolean = true;
                  public var word:String = "w\"q";
                  public var any:* = false;
                  public var none:Values = null;

                  public function defaults() : Array
                  {
                     return [i,u,n,b,s,a,o,later,seven,mask,ratio,minus,on,word,any,none];
                  }

                  public function store(x:*) : Array
                  {
                     i = x;
                     u = x;
                     n = x;
                     b = x;
                     s = x;
                     o = x;
                     a = x;
                     return [i,u,n,b,s,o,a];
                  }

                  public function arithmetic(p:int, q:int) : Array
                  {
                     var wide:Number = p + q;
                     var narrow:int = p + q;
                     var product:Number = p * q;
                     var wrapped:int = p * q;
                     return [wide,narrow,product,wrapped,p - q,p / q,p % q,-p];
                  }

                  public function bits(p:int, q:int, m:uint) : Array
                  {
                     return [p & q,p | q,p ^ q,p << q,p >> q,p >>> q,m & 255,m >>> 28,m << 4,p & m];
                  }

                  public function compare(x:*, y:*) : Array
                  {
                     return [x < y,x > y,x <= y,x >= y,x == y,x != y];
                  }

                  public function typedEquality(p:int, q:Number, s1:String, s2:String, f:Boolean, m:uint) : Array
                  {
                     var same:Values = this;
                     var other:Values = null;
                     return [p == q,s1 == s2,f == p,s1 == null,p == s1,same == this,other == null,same != other,p < m,p == m,f < q];
                  }

                  public function plus(t:String, k:int, x:*) : Array
                  {
                     return ["a" + k,k + "a",t + k,x + k,k + k,"v" + x,String(t) + k,k + 0.5 + "z",t + t];
                  }

                  public function logic(x:*, y:*) : Array
                  {
                     var both:Boolean = x && y;
                     var first:int = 0;
                     if(x && !y)
                     {
                        first = 1;
                     }
                     else if(x || y)
                     {
                        first = 2;
                     }
                     else
                     {
                        first = 3;
                     }
                     return [x && y,x || y,!x,both,first,(first > 0 && first < 3)];
                  }

                  public function pick(c:*, k:int, r:Number) : Array
                  {
                     return [c ? k : r,c ? "s" : null,c ? k : "s",c ? this : null];
                  }

                  public function assignments(x:Number) : Array
                  {
                     var k:int = 0;
                     var r:Number = NaN;
                     var v:Vector.<uint> = new Vector.<uint>(1);
                     var list:Array = [];
                     r = k = x;
                     var stored:Number = v[0] = -1;
                     var compound:Number = k += 2.5;
                     var element:* = list[0] = 5;
                     this.a = this;
                     var viaDynamic:* = this.a.i = 3.9;
                     return [k,r,v[0],stored,compound,element,list[0],viaDynamic,i];
                  }

                  public function chained() : Array
                  {
                     var x:*;
                     var typed:Values;
                     (x = this).seven = 9;
                     var same:Boolean = (typed = this) == this;
                     var one:Array = [null];
                     one.push(null);
                     return [seven,same,one.length,one[0],(x = later) == null];
                  }

                  public function increments() : Array
                  {
                     var k:int = 5;
                     var x:* = "4";
                     var w:uint = 4294967295;
                     var top:int = 2147483647;
                     var r:Number = 1.5;
                     var q:Number = 5;
                     var result:Array = [k++,++q,k--,--q,x++,++x,x];
                     w++;
                     top++;
                     r--;
                     this.i = 10;
                     this.i++;
                     ++i;
                     this.a = this;
                     this.a.i++;
                     var old:* = a.i--;
                     var list:Array = [1];
                     list[0]++;
                     var v:Vector.<int> = new Vector.<int>(2);
                     v[1]++;
                     --v[1];
                     v[1]--;
                     result.push(w,top,r,i,old,list[0],v[1]);
                     return result;
                  }

                  public function compounds() : Array
                  {
                     var k:int = 7;
                     var r:Number = 1;
                     var t:String = null;
                     var named:String = "a";
                     var f:Boolean = true;
                     var x:* = "1";
                     k /= 2;
                     k *= 5;
                     k -= 4;
                     k &= 14;
                     k ^= 5;
                     r += 0.5;
                     t += 1;
                     named += 1;
                     f += true;
                     x += 1;
                     this.n = 2;
                     this.n *= 4;
                     this.a = this;
                     a.n -= 1;
                     var list:Array = [10,20,30];
                     var at:int = 0;
                     list[at++] += at * 5;
                     var v:Vector.<Number> = new Vector.<Number>(2);
                     v[1] += 2.5;
                     a["seven"] += 3;
                     return [k,r,t,named,f,x,n,list[0],at,v[1],seven];
                  }

                  public function noValue() : *
                  {
                     return;
                  }

                  public function missingNumber() : Number
                  {
                  }

                  public function missingInt(x:*) : int
                  {
                     if(x)
                     {
                        return 5;
                     }
                  }

                  public function missingString() : String
                  {
                     var unused:int = 0;
                  }

                  public function silent() : void
                  {
                     i = 99;
                  }

                  public function useVoid() : Array
                  {
                     var x:* = silent();
                     return [x,i,silent() == undefined];
                  }

                  public function conversions(x:*) : Array
                  {
                     var t:String = null;
                     return [int("12"),uint(-1),Number("0x10"),Boolean(""),String(null),String(t),int(3.9),String(1.5),Boolean(x),Number(x),int(x)];
                  }

                  public function literals() : Array
                  {
                     return [0xFF,1e3,.5,-0.5,2147483648,4294967296,-2147483648,"é\n",true,null,undefined,NaN];
                  }
               }
            }
            """,
        ["Animal.as"] = """
            package
            {
               public class Animal
               {
                  public var log:String = "";
                  protected var legs:int = 4;
                  private var secret:int = 7;

                  public function Animal(kind:String, count:int = 4)
                  {
                     log += "A(" + kind + "," + count + ")";
                     this.legs = count;
                     init();
                  }

                  public function init() : void
                  {
                     log += "Ai";
                  }

                  public function speak(times:int = 1) : String
                  {
                     return "..." + times;
                  }

                  public function describe() : String
                  {
                     return speak() + legs + secret + whisper(2);
                  }

                  private function whisper(times:int) : String
                  {
                     return "(" + times + ")";
                  }
               }
            }
            """,
        ["Dog.as"] = """
            package
            {
               public class Dog extends Animal
               {
                  public var tricks:int = 2;
                  public var friend:Animal;

                  public function Dog()
                  {
                     log += "D0[" + tricks + legs + "]";
                     super("dog");
                     log += "D1";
                  }

                  override public function init() : void
                  {
                     log += "Di" + tricks;
                  }

                  override public function speak(times:int = 1) : String
                  {
                     return "wan" + times;
                  }

                  public function meet() : Array
                  {
                     friend = new Animal("cat",3);
                     var puppy:Puppy = new Puppy();
                     var plain:Animal = puppy;
                     return [friend.log,friend.speak(),friend.speak(2),puppy.log,plain.speak(),puppy.describe(),plain is Dog,friend is Dog,this is Animal];
                  }

                  public function casts(x:*) : Array
                  {
                     var plain:Animal = this;
                     var back:Dog = Dog(plain);
                     var none:Dog = Dog(null);
                     var message:String = "ok";
                     try
                     {
                        back = Dog(x);
                     }
                     catch(e:Error)
                     {
                        message = e.name + e.errorID;
                     }
                     return [back == this,none,message,x.constructor == Dog,this.constructor == Dog];
                  }

                  public function assignedType() : Array
                  {
                     var plain:Animal;
                     var mine:Dog = this;
                     var viaBase:int = (plain = mine).tricks;
                     var none:Animal;
                     var isNull:Boolean = (none = null) == null;
                     return [viaBase,plain == this,isNull,none];
                  }

                  public function herd() : Array
                  {
                     var all:Vector.<Animal> = new Vector.<Animal>();
                     all.push(this);
                     var pups:Vector.<Puppy> = new Vector.<Puppy>();
                     pups.push(new Puppy(),null);
                     all = all.concat(pups);
                     var narrow:String = "ok";
                     try
                     {
                        pups = pups.concat(all);
                     }
                     catch(e:Error)
                     {
                        narrow = e.name + e.errorID;
                     }
                     var numbers:Vector.<int> = new Vector.<int>();
                     var other:String = "ok";
                     try
                     {
                        all.concat(numbers);
                     }
                     catch(e2:Error)
                     {
                        other = e2.name + e2.errorID;
                     }
                     return [all.length,all[0] == this,all[1] is Puppy,all[2],narrow,other,pups.length];
                  }
               }
            }
            """,
        ["Puppy.as"] = """
            package
            {
               public class Puppy extends Dog
               {
                  override public function speak(times:int = 1) : String
                  {
                     return "kyan";
                  }
               }
            }
            """,
        ["Flow.as"] = """
            package
            {
               public class Flow
               {
                  public var steps:String = "";

                  public function loops(limit:int) : Array
                  {
                     var total:int = 0;
                     var k:int = 0;
                     while(k < limit)
                     {
                        k++;
                        if(k == 2)
                        {
                           continue;
                        }
                        if(k > 4)
                        {
                           break;
                        }
                        total += k;
                     }
                     var count:int = 0;
                     var j:int = 0;
                     for(; j < limit; j++)
                     {
                        if(j % 2 == 0)
                        {
                           continue;
                        }
                        count += j;
                     }
                     for(var m:int = 0; m < 3; m++)
                     {
                        count += 100;
                     }
                     return [total,k,count,j,m];
                  }

                  public function hoisted(flag:Boolean) : Array
                  {
                     if(flag)
                     {
                        var inner:int = 5;
                        var text:String = "t";
                     }
                     else
                     {
                        var inner:int = 6;
                     }
                     var late:Number;
                     var anything:*;
                     return [inner,text,late,anything];
                  }

                  public function guarded(mode:int) : String
                  {
                     var none:Flow = null;
                     var loose:*;
                     var list:Vector.<int> = new Vector.<int>(1,true);
                     try
                     {
                        steps += "t";
                        if(mode == 1)
                        {
                           return none.steps;
                        }
                        if(mode == 2)
                        {
                           return loose.steps;
                        }
                        if(mode == 3)
                        {
                           list[3] = 1;
                        }
                        if(mode == 4)
                        {
                           list.push(1);
                        }
                        if(mode == 5)
                        {
                           return this["absent"];
                        }
                        return "none";
                     }
                     catch(e:Error)
                     {
                        steps += "c";
                        return e.name + "#" + e.errorID;
                     }
                     finally
                     {
                        steps += "f";
                     }
                     return "after";
                  }

                  public function enumerate(source:Object) : String
                  {
                     var names:String = "";
                     try
                     {
                        for(var key:String in source)
                        {
                           names += key;
                        }
                     }
                     catch(e:Error)
                     {
                        names = "caught";
                     }
                     return names;
                  }
               }
            }
            """,
        ["Dyn.as"] = """
            package
            {
               public class Dyn
               {
                  public var count:int = 3;
                  public var title:String = "n";
                  private var hidden:Number = 1.5;
                  public var fn:Function;
                  public var list:Array;
                  public var vec:Vector.<int>;
                  public var jobs:Vector.<Function>;

                  public function twice(x:int) : int
                  {
                     return x * 2;
                  }

                  public function probe(target:*) : Array
                  {
                     var key:String = "count";
                     return [target.count,target.twice(4),target[key],target["twice"](5),target.constructor == Dyn,target.hidden,this[key],this["twice"](6)];
                  }

                  public function mutate(target:*) : Array
                  {
                     target.count = "9";
                     target["title"] = 5;
                     target.count += 1;
                     target.count++;
                     target["count"] -= 2;
                     var before:* = target.count--;
                     return [target.count,target.title,before];
                  }

                  public function indexes(position:Number, place:uint, any:*) : Array
                  {
                     list = [10,"b",null];
                     vec = Vector.<int>([7,8,9]);
                     var holder:* = list;
                     var numbers:* = vec;
                     list[4] = 1;
                     vec[position] = 80;
                     vec[place] += 1;
                     holder[1] = "c";
                     numbers[0] = "70";
                     return [list[0],list[position],list[3],list.length,vec[1],vec[position],vec[place],vec.length,holder[1],numbers[0],list[any],vec[any],holder.length];
                  }

                  public function functions() : Array
                  {
                     fn = this.twice;
                     var local:Function = twice;
                     var bonus:int = 100;
                     var add:Function = function(a:int, b:int = 10):int
                     {
                        var sum:int = a + b + count + bonus;
                        return sum;
                     };
                     var nothing:Function = function():void
                     {
                        count = 50;
                     };
                     var same:Boolean = this.twice == twice;
                     var result:Array = [fn(3),local(4),this.fn(5),add(1),add(1,2),nothing(),count,same,fn == add];
                     jobs = new Vector.<Function>();
                     jobs.push(function():*
                     {
                        return this;
                     });
                     list = [function(k:int):*
                     {
                        return this.length + k;
                     }];
                     result.push(jobs[0]() == jobs,list[0](5));
                     return result;
                  }

                  public function objects() : Array
                  {
                     var bag:Object = new Object();
                     bag.x = 1;
                     bag.x += 2;
                     bag["y"] = bag.x;
                     bag.x++;
                     var kind:Class = Dyn;
                     return [bag.x,bag.y,bag.absent,kind == Dyn,kind];
                  }

                  public function vectors() : Array
                  {
                     var plain:Vector.<Number> = Vector.<Number>([1,2.5]);
                     var fixed:Vector.<int> = new Vector.<int>(3,true);
                     var empty:Vector.<String> = new Vector.<String>();
                     var nested:Vector.<Vector.<int>> = new Vector.<Vector.<int>>();
                     var things:Vector.<Dyn> = new Vector.<Dyn>(2);
                     var copy:Vector.<int> = Vector.<int>(fixed);
                     plain.push(4);
                     empty.push("p","q");
                     nested.push(fixed);
                     nested[0][2] = 6;
                     things[1] = this;
                     return [plain.length,plain[1],plain[2],fixed.length,fixed[2],empty.join("-"),things[0],things[1].count,copy == fixed,plain.pop()];
                  }
               }
            }
            """,
        ["Mover.as"] = """
            package
            {
               import flash.display.Sprite;
               import flash.display.BlendMode;
               import flash.geom.*;
               import flash.utils.Stamp;
               import flash.ui.Mouse;

               [Embed(source="/_assets/assets.swf", symbol="symbol9")]
               public class Mover extends Sprite
               {
                  public var before:int;
                  public var after:int;
                  public var point:Point;

                  public function Mover(dx:Number)
                  {
                     before = constructed;
                     super();
                     after = constructed;
                     x = dx;
                     y += 2;
                     this.x++;
                  }

                  override public function describe(depth:int = 0) : String
                  {
                     return "Mover" + depth;
                  }

                  public function where() : Array
                  {
                     return [before,after,x,this.y,label,tag,describe(),describe(2)];
                  }

                  override public function tuneMask(mask:uint = 7) : uint
                  {
                     return mask;
                  }

                  override public function tuneRatio(ratio:Number = 0.5) : Number
                  {
                     return ratio;
                  }

                  override public function tuneOn(on:Boolean = true) : Boolean
                  {
                     return on;
                  }

                  override public function tuneWord(word:String = "w") : String
                  {
                     return word;
                  }

                  override public function tuneNone(word:String = null) : String
                  {
                     return word;
                  }

                  public function tuned() : Array
                  {
                     return [tuneMask(),tuneRatio(),tuneOn(),tuneWord(),tuneNone()];
                  }

                  public function drawn(value:*) : Array
                  {
                     var canvas:img_tin = new img_tin(2,2);
                     var out:Array = [canvas.draw(canvas),canvas.draw(this),canvas.draw(null)];
                     try
                     {
                        out.push(canvas.draw(value));
                     }
                     catch(e:Error)
                     {
                        out.push(e.errorID);
                     }
                     return out;
                  }

                  public function cursor(value:String) : String
                  {
                     Mouse.cursor = value;
                     return Mouse.cursor;
                  }

                  public function regex(text:String) : Array
                  {
                     var digits:RegExp = /(\d)(?=(\d{3})+(?!\d))/g;
                     var any:* = text;
                     var unused:RegExp = /+/g;
                     return [text.replace(digits,"$1,"),"a\rb\nc".split(/\n|\r/),any.split(/_|,/).length,"{n}/{n}".replace(/{n}/g,"x").split(/\//)];
                  }

                  public function textMembers(text:String) : Array
                  {
                     var reader:* = text.toString;
                     return [text.length,reader(),text.toString()];
                  }

                  public function api(text:String) : Array
                  {
                     point = new Point(3,4);
                     var origin:Point = new Point();
                     var sum:Point = point.add(origin);
                     var stamp:Stamp = new Stamp(5);
                     var other:Mover = new Mover(10);
                     point.x += 1;
                     tag = point;
                     BlendMode.current = "set";
                     trace("moved",x);
                     return [sum.x,point.length,stamp.value,Stamp.same(stamp),Stamp.twice(4),BlendMode.NORMAL,BlendMode.current,
                        envIs(stamp.environment),half(5),Math2.floor(2.7),Math2.HALF,text.length,text.indexOf("c"),text.substr(1,2),
                        distance(other),other.distance(this),tag == point,stamp.only];
                  }
               }
            }
            """,
        ["img_tin.as"] = """
            package
            {
               import flash.display.BitmapData;

               [Embed(source="/_assets/assets.swf", symbol="symbol7")]
               public dynamic class img_tin extends BitmapData
               {
                  public function img_tin(param1:int, param2:int)
                  {
                     super(param1,param2);
                  }
               }
            }
            """,
        ["Clip.as"] = """
            package
            {
               import flash.display.MovieClip;

               public dynamic class Clip extends MovieClip
               {
                  public function Clip()
                  {
                     super();
                     this.extra = 5;
                     this.more = this.extra + 1;
                  }

                  public function read() : Array
                  {
                     this.extra += 1;
                     return [this.extra,this.more,this.absent,currentFrame,constructed];
                  }
               }
            }
            """,
        ["Rules.as"] = """
            package
            {
               import flash.display.Sprite;

               public class Rules
               {
                  public var hits:int;
                  public var n:Number = 1;
                  public var count:int = 3;
                  public var list:Array;
                  public var log:String = "";

                  public function truthy(i:int, x:Number, s:String, r:Rules, u:uint, b:Boolean) : Array
                  {
                     var out:Array = [];
                     if(i)
                     {
                        out.push("i");
                     }
                     if(x)
                     {
                        out.push("x");
                     }
                     if(s)
                     {
                        out.push("s");
                     }
                     if(r)
                     {
                        out.push("r");
                     }
                     if(u)
                     {
                        out.push("u");
                     }
                     if(!s)
                     {
                        out.push("!s");
                     }
                     return [out.join(""),i ? 1 : 2,x ? 1 : 2,s ? 1 : 2,r ? 1 : 2,b ? 1 : 2];
                  }

                  public function hit(v:*) : *
                  {
                     hits++;
                     return v;
                  }

                  public function yes() : Boolean
                  {
                     hits++;
                     return true;
                  }

                  public function no() : Boolean
                  {
                     hits++;
                     return false;
                  }

                  public function lazy() : Array
                  {
                     hits = 0;
                     var a:* = hit(0) && hit(1);
                     var h1:int = hits;
                     var b:* = hit("k") || hit(2);
                     var h2:int = hits;
                     var c:* = hit(true) ? hit("y") : hit("n");
                     var h3:int = hits;
                     var d:Boolean = no() && yes();
                     var h4:int = hits;
                     var e:Boolean = yes() || no();
                     var h5:int = hits;
                     if(no() && yes())
                     {
                        hits += 100;
                     }
                     if(yes() || no())
                     {
                        hits += 10;
                     }
                     return [a,h1,b,h2,c,h3,d,h4,e,h5,hits];
                  }

                  public function self() : Rules
                  {
                     hits++;
                     return this;
                  }

                  public function slot() : int
                  {
                     hits++;
                     return 0;
                  }

                  public function mark(tag:String) : String
                  {
                     log += tag;
                     return tag;
                  }

                  public function pair(a:String, b:String) : String
                  {
                     return a + b;
                  }

                  public function once() : Array
                  {
                     hits = 0;
                     n = 1;
                     self().n += 1;
                     var h1:int = hits;
                     self().count++;
                     var h2:int = hits;
                     list = [10,20];
                     self().list[slot()] += 5;
                     var h3:int = hits;
                     log = "";
                     var joined:String = self().pair(mark("a"),mark("b"));
                     return [n,h1,count,h2,list[0],h3,log,joined,hits];
                  }

                  public function closures() : Array
                  {
                     var fs:Array = [];
                     var total:int = 0;
                     for(var i:int = 0; i < 3; i++)
                     {
                        fs.push(function():int
                        {
                           return i;
                        });
                     }
                     var count:String = "local";
                     var a:int = 1;
                     var shadow:Function = function(a:int):int
                     {
                        var total:int = a * 2;
                        return total;
                     };
                     var nested:Function = function(k:int):Function
                     {
                        return function(m:int):int
                        {
                           return k * 10 + m + a;
                        };
                     };
                     var guarded:Function = function():String
                     {
                        var none:Rules = null;
                        try
                        {
                           return none.log;
                        }
                        catch(e:Error)
                        {
                           return "c" + e.errorID;
                        }
                        return "x";
                     };
                     var bare:Function = function():*
                     {
                        total = 7;
                        return;
                     };
                     return [fs[0](),fs[1](),fs[2](),shadow(5),a,total,nested(2)(3),guarded(),bare(),total,count];
                  }

                  public function shadows(a:int, Dog:int) : Array
                  {
                     var a:int;
                     var before:int = a;
                     var a:int = a + 1;
                     var Animal:String = "local";
                     return [before,a,Dog + 1,Animal];
                  }

                  public function loopVars() : Array
                  {
                     var out:Array = [];
                     for(var k:int = 0; k < 3; k++)
                     {
                        var x:int;
                        var y:int = 0;
                        x++;
                        y++;
                        out.push(x,y);
                     }
                     var j:int = 0;
                     for(;;)
                     {
                        if(j++ > 3)
                        {
                           break;
                        }
                     }
                     out.push(j);
                     return out;
                  }

                  public function typed(s1:String, s2:String, u:uint, k:int) : Array
                  {
                     var w:uint = 0;
                     w--;
                     var z:uint = 0;
                     --z;
                     return [s1 < s2,s1 > s2,s1 <= s2,s1 >= s2,-u,-s1,w,z,k < u,-k];
                  }

                  public function preValues() : Array
                  {
                     var r:Number = 1.5;
                     var x:* = "4";
                     var o:* = this;
                     var v:Vector.<Number> = new Vector.<Number>(1);
                     var items:Array = [2147483647];
                     hits = 2147483647;
                     return [++r,--r,++n,--this.n,++x,++o.hits,hits,++v[0],++items[0],--o.n];
                  }

                  public function lambdaHidesMember() : Array
                  {
                     var byParam:Function = function(count:int):int
                     {
                        count = count + 1;
                        return count;
                     };
                     var byLocal:Function = function():String
                     {
                        var log:String = "inner";
                        log = log + "!";
                        return log;
                     };
                     return [byParam(10),byLocal(),count,log];
                  }

                  public function takes(a:int, b:uint, c:String, d:Boolean, e:Number) : Array
                  {
                     return [a,b,c,d,e];
                  }

                  public function asInt(x:Number) : int
                  {
                     return x;
                  }

                  public function asUint(x:int) : uint
                  {
                     return x;
                  }

                  public function asString(x:int) : String
                  {
                     return x;
                  }

                  public function asBoolean(x:String) : Boolean
                  {
                     return x;
                  }

                  public function asNumber(x:String) : Number
                  {
                     return x;
                  }

                  public function quiet(x:int) : void
                  {
                     return mark("q" + x);
                  }

                  public function boundaries(x:*) : Array
                  {
                     log = "";
                     var args:Array = takes(3.9,-1,5,"x","2.5");
                     var r:* = quiet(1);
                     return [args[0],args[1],args[2],args[3],args[4],asInt(-3.9),asUint(-1),asString(12),asBoolean(""),asNumber("0x10"),takes(x,x,x,x,x)[0],log,r];
                  }

                  public function runtimeCast(x:*) : String
                  {
                     try
                     {
                        var s:Sprite = Sprite(x);
                        return s == null ? "null" : "sprite" + s.x;
                     }
                     catch(e:TypeError)
                     {
                        return "T" + e.errorID;
                     }
                     return "none";
                  }

                  public function catches(mode:int) : String
                  {
                     var none:Rules = null;
                     var v:Vector.<int> = new Vector.<int>(1,true);
                     try
                     {
                        if(mode == 1)
                        {
                           return none.log;
                        }
                        if(mode == 2)
                        {
                           v[5] = 1;
                        }
                        return "ok";
                     }
                     catch(r:RangeError)
                     {
                        return "R" + r.errorID;
                     }
                     catch(t:TypeError)
                     {
                        return "T" + t.errorID;
                     }
                     return "end";
                  }

                  public function construct() : Array
                  {
                     var kind:Class = Rules;
                     var made:* = new kind();
                     return [made is Rules,made.constructor == Rules,made.count,made == this];
                  }
               }
            }
            """,
        ["Sealed.as"] = """
            package
            {
               import flash.display.MovieClip;

               public class Sealed extends MovieClip
               {
                  public function read() : Array
                  {
                     var self:* = this;
                     var holder:MovieClip = this;
                     var codes:Array = [];
                     try
                     {
                        codes.push(self.absent);
                     }
                     catch(e:Error)
                     {
                        codes.push(e.errorID);
                     }
                     try
                     {
                        self.absent = 1;
                     }
                     catch(e:Error)
                     {
                        codes.push(e.errorID);
                     }
                     try
                     {
                        codes.push(holder.absent);
                     }
                     catch(e:Error)
                     {
                        codes.push(e.errorID);
                     }
                     return codes;
                  }
               }
            }
            """,
        // 宣言のない裸の名前（設計 §4.7）: 確認済みの一覧（下の ScriptGlobals）にある名前は、スクリプトのグローバルオブジェクトの
        // 動的なプロパティ。同じ名前の var のある関数（と、その中の匿名関数）ではローカル。
        ["Lexical.as"] = """
            package
            {
               public class Lexical
               {
                  public function write(v:*) : *
                  {
                     loose = v;
                     return loose;
                  }

                  public function read() : *
                  {
                     return loose;
                  }

                  public function local() : *
                  {
                     var loose:* = "local";
                     return loose;
                  }

                  public function update() : Array
                  {
                     tally = 2;
                     tally *= 4;
                     var r:* = tally += 1;
                     return [tally,r,other = "x",other];
                  }

                  public function early() : *
                  {
                     return unset;
                  }

                  public function late() : void
                  {
                     unset = 1;
                  }

                  public function inner() : *
                  {
                     var f:Function = function():*
                     {
                        nested = 7;
                        return nested;
                     };
                     return f();
                  }

                  public function typed() : int
                  {
                     count = "12";
                     var n:int = count;
                     return n + 1;
                  }

                  public function capture() : *
                  {
                     var loose:* = "outer";
                     var f:Function = function():void
                     {
                        loose = "inner";
                     };
                     f();
                     return loose;
                  }

                  public function never() : *
                  {
                     return phantom;
                  }
               }
            }
            """,
        // E4X のフィルターと、述語の中の @名前（設計 §4.6）。述語の中のローカルと this は、述語の外の束縛。
        ["Sift.as"] = """
            package
            {
               public class Sift
               {
                  public var want:String = "A";

                  public function pick(source:*, no:int) : *
                  {
                     var local:* = no;
                     return source.item.(@id == local && @kind == this.want);
                  }

                  public function plain(source:*) : *
                  {
                     return source.(@id == 1);
                  }

                  public function put(doc:XML) : void
                  {
                     doc.seed = 1;
                     doc.child = 2;
                  }

                  public function method(doc:XML) : *
                  {
                     return doc.length;
                  }

                  public function named(doc:XML) : *
                  {
                     return doc.mapdata;
                  }

                  public function count(doc:XML) : int
                  {
                     return doc.length();
                  }
               }
            }
            """,
        // 通信の型とメンバー（plan 2026-12-06-online-server-phase0 §1.1。意図差分が AccessClass に書く形: dataFormat・URLLoaderDataFormat・4 つの事象）。
        ["Wire.as"] = """
            package
            {
               import flash.display.Sprite;
               import flash.events.*;
               import flash.net.*;

               public class Wire extends Sprite
               {
                  public var link:URLLoader;
                  public var seen:Array;

                  public function Wire()
                  {
                     this.seen = [];
                     super();
                  }

                  public function send(base:String, kind:String) : void
                  {
                     this.link = new URLLoader();
                     var ask:URLRequest = new URLRequest(base + "wire.cgi");
                     var fields:URLVariables = new URLVariables();
                     fields.kind = kind;
                     fields.note = "a b";
                     ask.data = fields;
                     ask.method = URLRequestMethod.POST;
                     this.link.dataFormat = URLLoaderDataFormat.VARIABLES;
                     this.link.addEventListener(Event.OPEN,this.onOpen);
                     this.link.addEventListener(Event.COMPLETE,this.onDone);
                     this.link.addEventListener(IOErrorEvent.IO_ERROR,this.onFail);
                     this.link.addEventListener(SecurityErrorEvent.SECURITY_ERROR,this.onDenied);
                     this.link.load(ask);
                  }

                  public function stop() : void
                  {
                     this.link.close();
                  }

                  private function onOpen(param1:Event) : *
                  {
                     this.seen.push("open");
                  }

                  private function onDone(param1:Event) : *
                  {
                     this.seen.push("done " + this.link.data.kind + " " + this.link.data.reply);
                  }

                  private function onFail(param1:IOErrorEvent) : *
                  {
                     this.seen.push("fail");
                  }

                  private function onDenied(param1:SecurityErrorEvent) : *
                  {
                     this.seen.push("denied");
                  }
               }
            }
            """,
    };

    // Sources の組の、宣言のない裸の名前の確認済みの一覧（設計 §4.7。ScriptGlobalList の形）。
    public const string ScriptGlobals = """
        # Lexical の宣言のない裸の名前。phantom は読取りだけ（代入が無い。読めば必ず #1065）。
        Lexical.as count
        Lexical.as loose
        Lexical.as nested   # 匿名関数の中
        Lexical.as other
        Lexical.as phantom
        Lexical.as tally
        Lexical.as unset
        """;

    // 原作のファイル（Runtime の Flash API に依らないもの。Sprite は代わりの型で足りる）。
    public static readonly string[] Originals = { "MTrandom.as", "MyMath.as" };

    // 診断を確かめる入力（1つの入力に、文ごとに別の診断になる形を並べる）。
    public static readonly IReadOnlyDictionary<string, string> Rejected = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Broken.as"] = """
            package
            {
               import flash.display.Sprite;
               import flash.display.BlendMode;
               import flash.display.Gizmo;

               public class Broken extends Sprite
               {
                  public var gone:Unknown;
                  public var gizmo:Gizmo;
                  public var computed:int = 1 + 2;
                  public static var shared:int;

                  public function Broken()
                  {
                     super();
                  }

                  public function run(text:String) : *
                  {
                     var pattern:* = /a+/g;
                     gone.x = new Missing();
                     rotation = 1;
                     vanish(2);
                     parseInt("1");
                     text.toUpperCase();
                     BlendMode.MISSING;
                     BlendMode.NORMAL = "x";
                     undeclared = 3;
                     describe(1,2);
                     new Sprite();
                     do
                     {
                     }
                     while(false);
                     Array(text);
                     Broken.run(text);
                     return text;
                  }

                  public function clash() : void
                  {
                     var twin:int = 0;
                     var twin:String = "";
                     var undeclared:int = 0;
                  }

                  override public function nothing() : void
                  {
                  }
               }
            }
            """,
        ["Orphan.as"] = """
            package
            {
               import flash.filters.GlowFilter;

               public class Orphan extends GlowFilter
               {
                  public function touch() : *
                  {
                     strength = 2;
                     return blurX + missing(1);
                  }
               }
            }
            """,
        ["Shell.as"] = """
            package
            {
               import flash.display.MovieClip;

               public class Shell extends MovieClip
               {
                  public var _:int;

                  public function probe(first:int, ...rest) : *
                  {
                     return first;
                  }

                  public function leak() : *
                  {
                     other = 3;
                     ghost(1);
                     this.more = 2;
                     var f:Function = function(...args):int
                     {
                        return 1;
                     };
                     return missing;
                  }

                  override public function describe(depth:int = 3) : String
                  {
                     return "s";
                  }
               }
            }
            """,
        ["Stray.as"] = """
            package
            {
               public class Stray extends Dog
               {
                  override public function speak(times:int = 2) : String
                  {
                     return "s";
                  }

                  override public function init() : void
                  {
                  }
               }
            }
            """,
        // 値として使う前置の増減（設計 §4.3）: int・uint の格納先（ローカル・フィールド・Vector の要素）は診断。文としての増減・後置・
        // Number と動的な格納先の前置は診断にならない。
        ["Steps.as"] = """
            package
            {
               public class Steps
               {
                  public var count:int;
                  public var mask:uint;
                  public var ratio:Number;
                  public var loose:*;

                  public function run(v:Vector.<int>) : Array
                  {
                     var k:int = 0;
                     var w:uint = 0;
                     var r:Number = 0;
                     var x:* = 0;
                     var a:Number = ++k;
                     var b:Number = --w;
                     var c:Number = ++count;
                     var d:Number = --this.mask;
                     var e:Number = ++v[0];
                     ++k;
                     --w;
                     ++count;
                     --v[0];
                     for(k = 0; k < 2; ++k)
                     {
                     }
                     return [a,b,c,d,e,++r,--ratio,++x,--loose,k++,w--,count++,this.mask--,v[0]++];
                  }
               }
            }
            """,
        // override の引数の既定値が、基底の Runtime のメソッドの既定値と違う（uint・Number・Boolean・String・null の既定値）。
        ["Detune.as"] = """
            package
            {
               import flash.display.Sprite;

               public class Detune extends Sprite
               {
                  override public function tuneMask(mask:uint = 8) : uint
                  {
                     return mask;
                  }

                  override public function tuneRatio(ratio:Number = 0.25) : Number
                  {
                     return ratio;
                  }

                  override public function tuneOn(on:Boolean = false) : Boolean
                  {
                     return on;
                  }

                  override public function tuneWord(word:String = "v") : String
                  {
                     return word;
                  }

                  override public function tuneNone(word:String = "w") : String
                  {
                     return word;
                  }
               }
            }
            """,
        ["Caller.as"] = """
            package
            {
               public class Caller
               {
                  public function count(text:String) : int
                  {
                     return text.length();
                  }
               }
            }
            """,
        // E4X と宣言のない裸の名前のうち、規則を置いていない形（原作に 0 件）。loose は一覧にある名前、stray・unknown は一覧に無い名前。
        ["Sieve.as"] = """
            package
            {
               public class Sieve
               {
                  public var limit:int;

                  public function run(source:*) : *
                  {
                     var a:* = source.(@id == limit);
                     var b:* = source.(@id == String(1));
                     var c:* = source.(source.(@x == 1) == 2);
                     var d:* = @id;
                     var e:* = source.(@id == Math.floor(1.5));
                     var f:* = source.(@id == Math.PI);
                     var g:* = source.(@id is Sieve);
                     var h:* = source.(@id == new Vector.<int>());
                     var i:* = source.(@id == Vector.<int>([1]));
                     var j:* = source.(@id == function():int { return 1; });
                     var k:* = source.(@id == /a/);
                     loose++;
                     loose = 1;
                     loose(2);
                     for(loose in source)
                     {
                     }
                     stray = 2;
                     stray += 1;
                     return unknown;
                  }
               }
            }
            """,
        // dynamic なクラスの裸の宣言のない名前（設計 §4.5）: 実体の追加の名前を引かない。一覧に無ければ診断。`this.名前` は実体の追加の名前。
        ["Drift.as"] = """
            package
            {
               import flash.display.MovieClip;

               public dynamic class Drift extends MovieClip
               {
                  public function touch() : *
                  {
                     extra = 5;
                     extra += 1;
                     ghost(1);
                     this.more = 2;
                     return absent + this.other;
                  }
               }
            }
            """,
        // 型・最上位の名前への代入（原作に 0 件）。読取りと同じく、宣言のない裸の名前の一覧の名前より型・最上位の名前が先（設計 §4.7）。
        ["Rebind.as"] = """
            package
            {
               public class Rebind
               {
                  public function run() : *
                  {
                     trace = 1;
                     trace += 1;
                     trace++;
                     Rebind = null;
                     Math = null;
                     NaN = 0;
                     return 0;
                  }
               }
            }
            """,
    };

    // 分類を確かめる入力: Flex（mx/ 配下。変換対象外）・後工程（AccessClass）・クラスを取り出せない入力。
    public static readonly IReadOnlyDictionary<string, string> Others = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["mx/pack/Zip.as"] = """
            package mx.pack
            {
               public class Zip
               {
                  public static function pull() : void
                  {
                  }
               }
            }
            """,
        ["AccessClass.as"] = """
            package
            {
               public class AccessClass
               {
                  public var tries:int = 2;
               }
            }
            """,
        ["Pair.as"] = """
            package
            {
               public class Pair
               {
               }

               public class Second
               {
               }
            }
            """,
    };

    public static readonly Lazy<IReadOnlyDictionary<string, string>> Asts = new(() =>
    {
        var files = Sources.Concat(Rejected).Concat(Others).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        // 検証ホスト（Probe）のテストが使う原作3クラスも、同じ1回の frontend の起動で解析する（生成は WindowProbeFixture）。
        foreach (var original in Originals.Concat(WindowProbeFixture.Originals))
            files.Add(original, File.ReadAllText(Path.Combine(GenerationTests.Root, "ffdec_export/script/scripts", original)));
        return GenerationTests.Survey(files);
    });

    // 外部 API は、代わりの型（テストのアセンブリ）を Runtime より先に引く。
    public static Translator Translator() => new(typeof(StandIn.AsSprite).Assembly, typeof(AsOps).Assembly);

    // テストの一覧（表示名は globals.txt）。
    public static ScriptGlobalList Globals(string text) => ScriptGlobalList.Parse("globals.txt", text);

    public static readonly Lazy<IReadOnlyDictionary<string, FileResult>> Results = new(() =>
    {
        var keys = Sources.Keys.Concat(Originals).ToArray();
        return keys.Zip(Translator().TranslateSet(keys.Select(k => Asts.Value[k]).ToArray(), Globals(ScriptGlobals))).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal);
    });

    public static readonly Lazy<Assembly> Compiled = new(() =>
    {
        var failed = Results.Value.Values.Where(r => !r.Success).SelectMany(r => r.Diagnostics).ToArray();
        if (failed.Length > 0) throw new InvalidOperationException("生成に失敗しました:\n" + string.Join("\n", failed.Select(d => d.ToString())));
        return GenerationTests.CompileSet(Results.Value.Values.Select(r => r.Code!), noWarnings: true);
    });

    // 生成物の実体を作って呼ぶ（Runtime の動的な解決を通す。数値の戻りは double にそろう）。
    public static object New(FlashEnvironment environment, string className, params object?[] arguments) =>
        AsOps.Construct(AsClass.Of(Compiled.Value.GetType("As3Transpiler.Generated." + className, throwOnError: true)!), environment, arguments)!;

    public static object?[] Elements(object? array) => Enumerable.Range(0, (int)((AsArray)array!).length).Select(i => ((AsArray)array)[i]).ToArray();
}
