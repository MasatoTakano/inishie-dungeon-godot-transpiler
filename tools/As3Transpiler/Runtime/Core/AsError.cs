using System.Diagnostics.CodeAnalysis;

namespace As3Transpiler.Runtime;

// AS3 の Error。message・name・errorID は AS3 の公開メンバー（C# の名前 = AS3 の名前）。
// 番号は AS3 の実行時エラーの番号（ActionScript 3.0 の「実行時エラー」の一覧）。メッセージの文面は Flash Player と合わせていない
// （番号と種類だけを合わせる。文面を読む原作のコードは、集計の範囲では catch した e.message を表示に使う3か所だけ）。
[As3Package("", Name = "Error")]
[As3Dynamic]
public class AsError : Exception
{
    public AsError(string message = "", int id = 0) : base(message)
    {
        this.message = message;
        errorID = id;
        name = "Error";
    }

    public string message { get; set; }
    public string name { get; set; }
    public int errorID { get; }

    // avmplus core/Error.as:38-42 `return e.message !== "" ? e.name + ": " + e.message : e.name;`
    public string toString() => message != "" ? name + ": " + message : name;
    public override string ToString() => toString();

    // avmplus core/Error.as:45-46「works in debugger builds only」。リリース版の Flash Player が返す値（null か）を確かめていない。
    [As3Stub("Error.getStackTrace: リリース版の Flash Player の戻り値が未確定")]
    public string? getStackTrace() => throw new AsNotImplementedException("Error.getStackTrace");

    // C# の実行時の例外のうち AS3 の Error に当たるものを AsError に包む（設計 §4.5 の「例外」）。生成物の catch (e:Error) は
    // `catch (Exception x) when (AsError.TryWrap(x, out var e))` の形で使う。
    //  - AsError とその派生: そのまま。
    //  - NullReferenceException: null の受け手（型の決まるメンバーアクセスを C# のメンバーアクセスで出した所）→ TypeError #1009。
    //  - InvalidCastException: 型の不一致（C# のキャストで出した所）→ TypeError #1034。
    //  - AsNotImplementedException とほかの例外: 包まない（false）。未実装と Runtime の不具合を catch が吸収しない。
    [As3Hidden]
    public static bool TryWrap(Exception exception, [NotNullWhen(true)] out AsError? error)
    {
        error = exception switch
        {
            AsError already => already,
            NullReferenceException => AsErrors.NullReceiver(),
            InvalidCastException cast => new AsTypeError($"Error #1034: Type Coercion failed: {cast.Message}", 1034),
            _ => null,
        };
        return error is not null;
    }
}

// Error の派生は、どれも `public dynamic class`（avmplus core/Error.as:125・:139・:181・:237）。dynamic の印は派生へ及ばないので、型ごとに付ける。
[As3Package("", Name = "TypeError")]
[As3Dynamic]
public class AsTypeError : AsError
{
    public AsTypeError(string message = "", int id = 0) : base(message, id) => name = "TypeError";
}

[As3Package("", Name = "RangeError")]
[As3Dynamic]
public class AsRangeError : AsError
{
    public AsRangeError(string message = "", int id = 0) : base(message, id) => name = "RangeError";
}

[As3Package("", Name = "ReferenceError")]
[As3Dynamic]
public class AsReferenceError : AsError
{
    public AsReferenceError(string message = "", int id = 0) : base(message, id) => name = "ReferenceError";
}

[As3Package("", Name = "ArgumentError")]
[As3Dynamic]
public class AsArgumentError : AsError
{
    public AsArgumentError(string message = "", int id = 0) : base(message, id) => name = "ArgumentError";
}

// flash.errors.IOError（URLLoader.close の Error #2029。name は Ruffle f442d833 core/src/avm2/globals/flash/errors/IOError.as:2-3 の dynamic・"IOError"）。
[As3Package("flash.errors")]
[As3Dynamic]
public class IOError : AsError
{
    public IOError(string message = "", int id = 0) : base(message, id) => name = "IOError";
}

// Runtime が投げる AS3 のエラーの組立て。番号は AS3 の実行時エラーの一覧のもの。
internal static class AsErrors
{
    public static AsTypeError NotAFunction() => new("Error #1006: value is not a function.", 1006);
    public static AsTypeError NullReceiver() => new("Error #1009: Cannot access a property or method of a null object reference.", 1009);
    public static AsTypeError UndefinedReceiver() => new("Error #1010: A term is undefined and has no properties.", 1010);
    public static AsTypeError Coercion(object? value, string type) =>
        new($"Error #1034: Type Coercion failed: cannot convert {AsOps.ToString(value)} to {type}.", 1034);
    public static AsTypeError ConvertToPrimitive(string type) => new($"Error #1050: Cannot convert {type} to primitive.", 1050);
    public static AsReferenceError CannotCreate(string name, string type) => new($"Error #1056: Cannot create property {name} on {type}.", 1056);
    public static AsArgumentError ArgumentCount(string method, int expected, int got) =>
        new($"Error #1063: Argument count mismatch on {method}. Expected {expected}, got {got}.", 1063);
    public static AsReferenceError NotFound(string name, string type) =>
        new($"Error #1069: Property {name} not found on {type} and there is no default value.", 1069);
    public static AsReferenceError ReadOnly(string name, string type) => new($"Error #1074: Illegal write to read-only property {name} on {type}.", 1074);
    public static AsReferenceError WriteOnly(string name, string type) => new($"Error #1077: Illegal read of write-only property {name} on {type}.", 1077);
    public static AsRangeError IndexOutOfRange(double index, uint length) =>
        new($"Error #1125: The index {AsOps.ToString(index)} is out of range {length}.", 1125);
    public static AsRangeError FixedVector() => new("Error #1126: Cannot change the length of a fixed Vector.", 1126);
}
