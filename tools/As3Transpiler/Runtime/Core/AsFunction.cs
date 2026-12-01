using System.Reflection;
using System.Runtime.CompilerServices;

namespace As3Transpiler.Runtime;

// AS3 の関数の値。2種類ある。
//  - 関数クロージャ（匿名関数）: 本体は (this に当たる受け手, 引数) を受け取る。受け手は呼び方で決まる（ES3 11.2.3:
//    `o.f(…)`・`a[i](…)` は o・a、裸の `f(…)` は受け手なし）。avmplus core/FunctionClass.cpp:174-179 callFunction は、渡された
//    受け手をそのまま使い、null・undefined のときだけグローバルオブジェクトに置き換える。Runtime はグローバルオブジェクトを
//    持たないので、受け手なしの呼出しでは null を渡す。
//  - メソッドクロージャ（メソッドを値として読んだもの）: 受け手は読んだ時の実体に束縛され、呼び方で変わらない（AS3 の言語仕様）。
//    同じ受け手と同じメソッドのメソッドクロージャは等しい。
[As3Package("", Name = "Function")]
public sealed class AsFunction
{
    private readonly Func<object?, object?[], object?>? _body;
    private readonly object? _receiver;
    private readonly MethodInfo[]? _methods;
    private readonly string? _name;
    private readonly object?[]? _leading;

    // 関数クロージャ。body は (受け手, 引数) → 戻り値（戻り値のない関数は AsOps.Undefined を返す）。
    public AsFunction(Func<object?, object?[], object?> body) => _body = body;

    private AsFunction(object? receiver, MethodInfo[] methods, string name, object?[]? leading)
    {
        _receiver = receiver;
        _methods = methods;
        _name = name;
        _leading = leading;
    }

    // メソッドクロージャ。receiver の AS3 の名前 name のメソッドを束縛する（生成物が `this.f` を値として渡す所）。
    [As3Hidden]
    public static AsFunction Bind(object receiver, string name) =>
        AsMembers.Find(receiver.GetType(), name) is { Methods: { } methods }
            ? new AsFunction(receiver, methods, name, null)
            : throw AsErrors.NotFound(name, AsMembers.TypeName(receiver.GetType()));

    internal static AsFunction Bound(object? receiver, MethodInfo[] methods, string name, object?[]? leading = null) => new(receiver, methods, name, leading);

    // 呼ぶ。thisArg は関数クロージャの受け手（メソッドクロージャは無視する）。
    [As3Hidden]
    public object? Invoke(object? thisArg, params object?[]? arguments)
    {
        arguments = AsOps.Rest(arguments);
        return _body is not null ? AsOps.Normalize(_body(thisArg, arguments)) : AsMembers.Invoke(_methods!, _receiver, _name!, arguments, _leading);
    }

    // 文字列化。avmplus core/Function.as:54-59 `prototype.toLocaleString = prototype.toString = function():String { … return
    // "function Function() {}" }`（関数クロージャもメソッドクロージャも Function の実体で、同じ文字列）。
    public string toString() => "function Function() {}";

    // 関数クロージャの本体の先頭で、引数の数を確かめる（AS3 は、宣言より多い・必須より少ない引数で ArgumentError #1063）。
    [As3Hidden]
    public static void CheckArguments(object?[] arguments, int required, int declared)
    {
        if (arguments.Length < required || arguments.Length > declared) throw AsErrors.ArgumentCount("Function/<anonymous>()", required, arguments.Length);
    }

    internal bool SameBinding(AsFunction other) =>
        _methods is not null && other._methods is not null && _methods[0] == other._methods[0] && ReferenceEquals(_receiver, other._receiver)
        && (_leading is null ? other._leading is null : other._leading is not null && AsOps.StrictEq(_leading[0], other._leading[0]));

    public override bool Equals(object? obj) => ReferenceEquals(this, obj) || (obj is AsFunction other && SameBinding(other));
    public override int GetHashCode() =>
        _methods is null ? RuntimeHelpers.GetHashCode(this) : HashCode.Combine(_methods[0], _receiver is null ? 0 : RuntimeHelpers.GetHashCode(_receiver));
}
