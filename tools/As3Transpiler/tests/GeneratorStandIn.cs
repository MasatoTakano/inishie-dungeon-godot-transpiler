using As3Transpiler.Runtime;

namespace As3Transpiler.Tests.StandIn;

// 生成器のテストのための、Flash・組込みの型の代わり（plan 2026-11-30-as3-transpiler-stage1.md §3 の契約の形）。
// Runtime の Flash API（段1 Task 3）と並行して生成器を作るための最小の型で、意味は Flash と合わせていない（契約の形だけを確かめる）。
// 生成器へは、このアセンブリを Runtime より先に渡す（同じ AS3 の名前は先のものを使う）。

// 継承される Flash の型（契約 6・7）: 割当て専用のコンストラクター、初期化の本体、環境の公開の読取り。
// C# の名前が AS3 の単純名と違う型は、印の Name で引く（契約 1 の読み替え）。初期化の本体の名前は AS3 の単純名。
[As3Package("flash.display", Name = "Sprite")]
public class AsSprite : IBitmapDrawable
{
    protected AsSprite(FlashEnvironment environment) => __as3_environment = environment;

    public FlashEnvironment __as3_environment { get; }

    // 初期化の本体が呼ばれた回数（super() の位置を確かめる）。
    public int constructed;

    protected void __as3_construct_Sprite() => constructed++;

    public double x { get; set; }
    public double y;
    public object tag { get; set; } = AsUndefined.Value;
    public string label => "sprite";

    public virtual string describe(int depth = 0) => "Sprite" + depth;
    public double distance(AsSprite other) => other.x - x;

    // 既定値の型ごとの、上書きできるメソッド（override の既定値の比較。uint・Number・Boolean・String・null）。
    public virtual uint tuneMask(uint mask = 7) => mask;
    public virtual double tuneRatio(double ratio = 0.5) => ratio;
    public virtual bool tuneOn(bool on = true) => on;
    public virtual string? tuneWord(string? word = "w") => word;
    public virtual string? tuneNone(string? word = null) => word;
}

// メンバーのないインターフェース（Runtime の flash.display.IBitmapDrawable の形）。仮引数の型に使う。
[As3Package("flash.display")]
public interface IBitmapDrawable;

// dynamic な Flash の型（契約 9）。
[As3Package("flash.display")]
[As3Dynamic]
public class MovieClip : AsSprite
{
    protected MovieClip(FlashEnvironment environment) : base(environment) { }

    protected void __as3_construct_MovieClip() => __as3_construct_Sprite();

    public int currentFrame = 1;
}

// 直接構築する型（環境なし）。
[As3Package("flash.geom")]
public sealed class Point
{
    public double x;
    public double y;

    public Point(double x = 0, double y = 0)
    {
        this.x = x;
        this.y = y;
    }

    public double length => Math.Sqrt(x * x + y * y);
    public Point add(Point other) => new(x + other.x, y + other.y);
}

// 直接構築する型（環境を最初の引数に取る）と、環境の要る静的メンバー（契約 6）。
[As3Package("flash.utils")]
public sealed class Stamp
{
    public Stamp(FlashEnvironment environment, int value = 1)
    {
        this.environment = environment;
        this.value = value;
    }

    public readonly FlashEnvironment environment;
    public int value;
    public int only => value;

    public static bool same(FlashEnvironment environment, Stamp stamp) => ReferenceEquals(stamp.environment, environment);
    public static int twice(int value) => value * 2;
}

// プレイヤー単位の状態を持つ静的メンバーの型（契約 6 の読み替え）。静的メンバーを持たず、FlashEnvironment の同じ名前のプロパティ
// （今の Runtime では FlashEnvironment.Mouse）が持ち主になる。
[As3Package("flash.ui")]
public static class Mouse;

// 静的な定数だけの型（契約 2）。
[As3Package("flash.display")]
public static class BlendMode
{
    public const string NORMAL = "normal";
    public static string current = "none";
}

// 最上位の関数（契約 5）。
public static class AsGlobal
{
    public static readonly List<string> Traced = new();

    public static void trace(params object?[] values) => Traced.Add(string.Join(" ", values.Select(AsOps.ToString)));
    public static bool envIs(FlashEnvironment environment, object? other) => ReferenceEquals(environment, other);
    public static double half(double value) => value / 2;
}

// String の受け手のメンバー（契約 4）。
public static class AsString
{
    [As3Property] public static int length(string value) => value.Length;
    public static string toString(string value) => value;
    // RegExp を受けるメンバーは Runtime の AsString へ回す（正規表現リテラルの規則のテスト用）。
    public static string replace(string value, object? pattern, object? replacement) => As3Transpiler.Runtime.AsString.replace(value, pattern, replacement);
    public static AsArray split(string value, object? delimiter) => As3Transpiler.Runtime.AsString.split(value, delimiter);
    public static int indexOf(string value, string search, int start = 0) => value.IndexOf(search, start, StringComparison.Ordinal);
    public static string substr(string value, int start, int count) => value.Substring(start, count);
}

// 最上位の静的クラス（契約 5 の Math の形）。
[As3Package("")]
public static class Math2
{
    public const double HALF = 0.5;
    public static double floor(double value) => Math.Floor(value);
}

// 資産のクラスの基底（設計 §4.5。初期化の本体が AS3 のコンストラクターの引数を取る）。
[As3Package("flash.display")]
public class BitmapData : IBitmapDrawable
{
    protected BitmapData(FlashEnvironment environment) => __as3_environment = environment;

    // 仮引数の型がインターフェースのメソッド。渡された実体の型の名前を返す（null は "null"）。
    public string draw(IBitmapDrawable? source) => source?.GetType().Name ?? "null";

    public FlashEnvironment __as3_environment { get; }
    public int width { get; private set; }
    public int height { get; private set; }

    protected void __as3_construct_BitmapData(int width, int height, bool transparent = true, uint fillColor = 0xFFFFFFFF)
    {
        this.width = width;
        this.height = height;
    }
}
