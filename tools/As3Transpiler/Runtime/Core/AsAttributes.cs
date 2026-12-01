namespace As3Transpiler.Runtime;

// AS3 のパッケージ（最上位は ""）。生成器は import と型の名前をこの印で解決する（plan §3 の契約 1）。
// 型の C# の名前が AS3 の単純名と違うとき（AsArray = Array ほか）は、Name に AS3 の単純名を書く（契約 3 の「AS3 名の印」）。
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Struct, Inherited = false)]
public sealed class As3PackageAttribute(string package) : Attribute
{
    public string Package { get; } = package;
    public string? Name { get; init; }
}

// AS3 で dynamic な型。実体ごとに、宣言のない名前を追加の表で持てる（設計 §4.4）。派生へは及ばない: AS3 の dynamic はクラスごとの
// 印（ABC の instance_info に CONSTANT_ClassSealed が付かないこと。AVM2 overview 4.7）で、`dynamic` を付けていない派生は sealed。
// 生成器は、原作で `dynamic` と宣言されたクラス（資産のクラス）の生成物にこの印を付ける。
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class As3DynamicAttribute : Attribute;

// 段1で意味を実装していないメンバー。呼ばれると AsNotImplementedException を投げる（設計 §4.6）。進捗表が数える。
[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class As3StubAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}

// メンバーの中の一部の形だけが未実装（引数の形・値の範囲・ホストの口が未設定のとき）。その形で呼ばれると AsNotImplementedException
// を投げる。1 メンバーに複数付けられ、進捗表が、完全な印
// （[As3Stub]）と分けて数える（設計 §4.6）。メンバーの中の未実装の枝は、この印のどれかに対応させる。未実装の形は、必ずこの例外に
// する: 仮引数の型を AS3 の宣言より狭くして、未実装の形を引数の型の変換の TypeError #1034（AS3 の Error）にしない（生成物の
// catch (e:Error) が受けて、未実装に気付けなくなる。BitmapData.draw の source。段1 Task 4 ラウンド4）。印のあるメンバーへ回って
// 同じ未実装を投げる AS3 の入口（多重定義・別名のメソッド）にも、同じ形の印を付ける。
[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = true, Inherited = false)]
public sealed class As3PartialStubAttribute(string shape) : Attribute
{
    public string Shape { get; } = shape;
}

// AS3 の API でない公開のメンバー（C# 側の補助）。動的な解決（AsMembers）は、この印の付いたメンバーを AS3 の名前として見せない
// （plan §3 の契約 10）。`object`・`Exception` のメンバーの override（ToString・Equals・GetHashCode ほか）は、印がなくても見せない。
[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class As3HiddenAttribute : Attribute;

// 組込みの値の受け手（String・数値・Boolean）の静的クラスのメソッドのうち、AS3 でプロパティに当たるもの（`String.length`）。
// 静的クラスは「受け手を最初の引数に取る静的メソッド」しか持てないので、プロパティ（読むと値）と引数なしのメソッド（読むと関数値。
// `toString` ほか）を、この印で区別する（plan §3 の契約 4）。印の付いたメソッドは、動的な読取り（AsOps.Get）と生成器の型付きの読取りが
// 呼び、印のないメソッドは、読取りでは受け手に束縛した関数値になる。
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class As3PropertyAttribute : Attribute;

// Runtime の未実装を表す例外。AS3 の Error ではないので、生成物の catch (e:Error) は受けない（設計 §4.5 の「例外」）。
public sealed class AsNotImplementedException(string what) : Exception($"Runtime の未実装: {what}");

// ToPrimitive の既定のヒントが String の型の印（ECMA-262 第3版 8.6.2.6: ヒントなしは Number。ただし Date は String）。
public interface IAsStringHint;

// 添字 `x[k]` を自分で受ける型（Array・Vector。後の Task で ByteArray・XMLList）。AsOps.GetIndex・SetIndex・CallIndex は、受け手が
// この interface を実装していれば、キーをそのまま渡す（plan §3 の契約 11）。実装は、添字として受けないキー（名前）を
// AsOps.Get・AsOps.Set（名前 ToString(key) のメンバー）へ回す。実装しない型の添字は、名前 ToString(key) のメンバー（ES3 11.2.1）。
public interface IAsIndexed
{
    object? GetIndex(object? key);
    void SetIndex(object? key, object? value);
}

// 型が宣言していない名前のアクセスを自分で受ける型（XML・XMLList。E4X の [[Get]]・[[Put]] と、メソッドでない名前の呼出し）。
// AsOps.Get・Set は、受け手がこの interface を実装していれば、型の宣言に無い名前と、宣言の**メソッド**と同じ名前を、ここへ回す
// （追加の名前の表・Object.prototype・ReferenceError の経路へ進まない）。宣言のフィールド・プロパティの名前は宣言が先。
// AsOps.Call は、宣言のメンバーが先で、宣言に無い名前だけをここへ回す。根拠は avmplus（GitHub adobe/avmplus の master）:
// core/Toplevel.cpp getproperty :627-634・setproperty_b :743-751（束縛がメソッドで、受け手が XML・XMLList、名前が public の
// 名前空間を含むとき「dynamic props should hide declared methods」として getMultinameProperty・setMultinameProperty へ行く。
// 束縛が slot・アクセサーなら宣言が先）、core/instr.cpp callprop_b :28-29（束縛がメソッドなら、そのメソッドを呼ぶ）。
public interface IAsNamed
{
    object? GetNamed(string name);
    void SetNamed(string name, object? value);
    object? CallNamed(string name, object?[] arguments);
}
