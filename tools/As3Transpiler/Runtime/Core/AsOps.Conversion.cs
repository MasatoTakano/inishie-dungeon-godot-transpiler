using System.Globalization;
using System.Text;

namespace As3Transpiler.Runtime;

// AS3 の値の意味（設計 §4.3）。根拠は ECMA-262 第3版（以下 ES3）と AS3 の言語仕様。
// 動的な値は object（undefined = AsUndefined.Value、null = C# の null、Boolean = bool、String = string、数値 = 箱に入れた double）。
// 生成物が int・uint の値を object の引数へそのまま渡すと、箱の中身は int・uint になる。AS3 の `*` の中の数値は Number として
// 比べられるので、Runtime は double・int・uint のどの箱も同じ数として受ける。Runtime が返す数値の箱は double にそろえる。
public static partial class AsOps
{
    public static object Undefined => AsUndefined.Value;

    // 箱の中の数値。double・int・uint。ほかの数値の型は Runtime の境界（反射の戻り）だけに現れ、Normalize が double にそろえる。
    internal static bool TryNumber(object? value, out double number)
    {
        switch (value)
        {
            case double d: number = d; return true;
            case int i: number = i; return true;
            case uint u: number = u; return true;
            default: number = 0; return false;
        }
    }

    // 反射で読んだ値・戻り値を動的な値の表現にそろえる（数値は double）。
    internal static object? Normalize(object? value) => value switch
    {
        null or double or string or bool => value,
        int i => (double)i,
        uint u => (double)u,
        float f => (double)f,
        long l => (double)l,
        ulong ul => (double)ul,
        short s => (double)s,
        ushort us => (double)us,
        byte b => (double)b,
        sbyte sb => (double)sb,
        _ => value,
    };

    // ---- ToBoolean（ES3 9.2）: undefined・null・0・NaN・空文字列が偽。ほかは真。
    public static bool ToBoolean(object? value) => value switch
    {
        null or AsUndefined => false,
        bool b => b,
        string s => s.Length != 0,
        _ => !TryNumber(value, out double number) || ToBoolean(number),
    };

    public static bool ToBoolean(double value) => value != 0 && !double.IsNaN(value);
    public static bool ToBoolean(string? value) => !string.IsNullOrEmpty(value);

    // ---- ToNumber（ES3 9.3）: undefined → NaN、null → 0、true → 1、文字列は StringToNumber、オブジェクトは ToPrimitive（ヒント Number）の後。
    public static double ToNumber(object? value)
    {
        switch (value)
        {
            case null: return 0;
            case AsUndefined: return double.NaN;
            case bool b: return b ? 1 : 0;
            case string s: return StringToNumber(s);
        }
        return TryNumber(value, out double number) ? number : ToNumber(ToPrimitive(value, PrimitiveHint.Number));
    }

    // 宣言型 String の値（null でありうる）の数値化。AS3 の String 型の null は ToNumber で 0（null → 0）。
    public static double ToNumber(string? value) => value is null ? 0 : StringToNumber(value);
    public static double ToNumber(bool value) => value ? 1 : 0;

    // ---- ToInt32・ToUInt32（ES3 9.5・9.6）: 2^32 の剰余。NaN・無限大は 0。
    public static int ToInt32(object? value) => AsNumber.ToInt32(ToNumber(value));
    public static uint ToUInt32(object? value) => AsNumber.ToUInt32(ToNumber(value));
    public static int ToInt32(double value) => AsNumber.ToInt32(value);
    public static uint ToUInt32(double value) => AsNumber.ToUInt32(value);

    // ---- ToString（ES3 9.8）: null → "null"、undefined → "undefined"、Number は 9.8.1、オブジェクトは ToPrimitive（ヒント String）の後。
    public static string ToString(object? value)
    {
        switch (value)
        {
            case null: return "null";
            case AsUndefined: return "undefined";
            case bool b: return b ? "true" : "false";
            case string s: return s;
        }
        return TryNumber(value, out double number) ? ToString(number) : ToString(ToPrimitive(value, PrimitiveHint.String));
    }

    public static string ToString(bool value) => value ? "true" : "false";
    public static string ToString(int value) => value.ToString(CultureInfo.InvariantCulture);
    public static string ToString(uint value) => value.ToString(CultureInfo.InvariantCulture);

    // Number の文字列化（ES3 9.8.1）。最短で往復する桁（k が最小）を使い、10^21 以上と 10^-6 未満は指数表記。
    // .NET（Core 3.0 以降）の "R" は最短で往復する桁を返す。その桁と指数を取り出して、9.8.1 の書式に並べ直す。
    public static string ToString(double value)
    {
        if (double.IsNaN(value)) return "NaN";
        if (value == 0) return "0";
        if (double.IsInfinity(value)) return value > 0 ? "Infinity" : "-Infinity";
        string shortest = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        int exponentAt = shortest.IndexOf('E');
        string mantissa = exponentAt < 0 ? shortest : shortest[..exponentAt];
        int exponent = exponentAt < 0 ? 0 : int.Parse(shortest[(exponentAt + 1)..], CultureInfo.InvariantCulture);
        int point = mantissa.IndexOf('.');
        string digits = point < 0 ? mantissa : mantissa[..point] + mantissa[(point + 1)..];
        // n: 値 = 0.digits × 10^n（9.8.1 の n）。先頭の 0 と末尾の 0 を除いて、k 桁の s にする。
        int n = (point < 0 ? mantissa.Length : point) + exponent;
        int leading = 0;
        while (leading < digits.Length - 1 && digits[leading] == '0') leading++;
        digits = digits[leading..];
        n -= leading;
        digits = digits.TrimEnd('0');
        int k = digits.Length;
        var text = new StringBuilder(value < 0 ? "-" : "");
        if (k <= n && n <= 21) text.Append(digits).Append('0', n - k);
        else if (0 < n && n <= 21) text.Append(digits, 0, n).Append('.').Append(digits, n, k - n);
        else if (-6 < n && n <= 0) text.Append("0.").Append('0', -n).Append(digits);
        else
        {
            text.Append(digits[0]);
            if (k > 1) text.Append('.').Append(digits, 1, k - 1);
            text.Append('e').Append(n - 1 >= 0 ? '+' : '-').Append(Math.Abs(n - 1).ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    // 文字列の数値化。ES3 9.3.1 の形を、avmplus core/MathUtils.cpp:454-466 convertStringToNumber の読み方で受ける
    // （ES3 と違う点は avmplus に合わせる）:
    //  - 空と空白だけは 0。前後の空白は skipSpaces（:32-43）の集合（ES3 の Zs 全部ではない。U+00A0 は空白ではない）。
    //  - 10進（convertStringToDouble の strict。:1233-1439）: 符号、数字、小数点、指数。指数の数字は無くてもよい（"1e"・"1e+" は 1）。
    //    "e-" で終わる形だけは読めない（:1299-1300）。数字が 1 つも無いときは "Infinity" だけを受ける。
    //  - 10進で読めなければ 16進（parseInt の radix 0・strict。:294-310・:450）: 符号の後の "0x"・"0X" と 1 桁以上の16進の数字
    //    （"-0x10" は -16。"0x" は NaN）。
    // 移していない点: 2^53 以上の16進（:334-438 の丸めの手順）は未実装の印。16 桁以上の10進と大きい指数は、avmplus が近似の手順
    // （:1359-1438。:1389「at most off by 1」）で、.NET の正確な丸めと最後の桁が違いうる。NUL 文字で読取りを止める扱い（:1264-1270 ほか）。
    [As3PartialStub("2^53 以上の16進の文字列")]
    public static double StringToNumber(string text)
    {
        int index = SkipSpaces(text, 0);
        if (index == text.Length) return 0;
        bool negative = text[index] == '-';
        if (text[index] is '+' or '-') index++;
        int start = index, digits = 0;
        while (index < text.Length && char.IsAsciiDigit(text[index])) { index++; digits++; }
        if (index < text.Length && text[index] == '.')
        {
            index++;
            while (index < text.Length && char.IsAsciiDigit(text[index])) { index++; digits++; }
        }
        int mantissaEnd = index;
        string exponent = "";
        bool readable = true;
        if (index < text.Length && text[index] is 'e' or 'E')
        {
            index++;
            bool negativeExponent = index < text.Length && text[index] == '-';
            if (index < text.Length && text[index] is '+' or '-') index++;
            if (negativeExponent && index == text.Length) readable = false;
            int exponentStart = index;
            while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
            if (index > exponentStart) exponent = (negativeExponent ? "E-" : "E") + text[exponentStart..index];
        }
        if (readable)
        {
            index = SkipSpaces(text, index);
            if (digits == 0)
            {
                // "Infinity" の後は、末尾か空白（:1326-1337）。
                if (string.CompareOrdinal(text, index, "Infinity", 0, 8) == 0 && (index + 8 == text.Length || SkipSpaces(text, index + 8) != index + 8))
                    return negative ? double.NegativeInfinity : double.PositiveInfinity;
            }
            else if (index == text.Length)
            {
                double parsed = double.Parse(text[start..mantissaEnd] + exponent, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture);
                return negative ? -parsed : parsed;
            }
        }
        // 16進。符号の後に "0x"。
        if (start + 1 < text.Length && text[start] == '0' && text[start + 1] is 'x' or 'X')
        {
            double hex = 0;
            bool gotDigits = false;
            for (index = start + 2; index < text.Length; index++)
            {
                char c = text[index];
                int digit = c is >= '0' and <= '9' ? c - '0' : c is >= 'a' and <= 'f' ? c - 'a' + 10 : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
                if (digit < 0) break;
                hex = hex * 16 + digit;
                gotDigits = true;
            }
            if (SkipSpaces(text, index) != text.Length || !gotDigits) return double.NaN;
            if (hex >= 9007199254740992d) throw new AsNotImplementedException("2^53 以上の16進の文字列の数値化");
            return negative ? -hex : hex;
        }
        return double.NaN;
    }

    // avmplus core/MathUtils.cpp:32-43 skipSpaces の空白の集合。
    private static int SkipSpaces(string text, int index)
    {
        while (index < text.Length && (text[index] is ' ' or '\t' or '\r' or '\n' or '\f' or '\v' or (>= '\u2000' and <= '\u200B') or '\u2028' or '\u2029' or '\u205F' or '\u3000')) index++;
        return index;
    }

    // ---- ToPrimitive（ES3 9.1・8.6.2.6 [[DefaultValue]]）。ヒント Number は valueOf → toString、String は toString → valueOf。
    // ヒントなしは Number（Date に当たる IAsStringHint の型は String）。valueOf・toString は、AS3 の呼出し `x.valueOf()`・`x.toString()`
    // と同じ解決（型が宣言したメソッド → 追加の名前 → Object.prototype: valueOf は自分、toString は "[object クラス名]"）。
    // どちらも原始値を返さなければ TypeError #1050（avmplus core/ScriptObject.cpp:589-618 defaultValue・:625-653 toString の
    // kConvertToPrimitiveError）。
    internal enum PrimitiveHint { None, Number, String }

    internal static object? ToPrimitive(object? value, PrimitiveHint hint = PrimitiveHint.None)
    {
        if (IsPrimitive(value)) return value;
        if (hint == PrimitiveHint.None) hint = value is IAsStringHint ? PrimitiveHint.String : PrimitiveHint.Number;
        object? result = Call(value, hint == PrimitiveHint.String ? "toString" : "valueOf");
        if (IsPrimitive(result)) return result;
        result = Call(value, hint == PrimitiveHint.String ? "valueOf" : "toString");
        if (IsPrimitive(result)) return result;
        throw AsErrors.ConvertToPrimitive(AsClass.Of(value!.GetType()).Name);
    }

    internal static bool IsPrimitive(object? value) => value is null or AsUndefined or bool or string or double or int or uint;

    // ---- 宣言型への格納の変換（AS3 の coerce。設計 §4.3「宣言型への格納」）
    // String: null・undefined は null、ほかは ToString。
    public static string? CoerceString(object? value) => value is null or AsUndefined ? null : ToString(value);

    // Object: undefined は null。ほかはそのまま（数値の箱は double にそろえる）。
    public static object? CoerceObject(object? value) => value is AsUndefined ? null : Normalize(value);

    // `*`: そのまま（数値の箱は double にそろえる）。
    public static object? CoerceAny(object? value) => Normalize(value);

    // int・uint・Number・Boolean は上の変換。クラス型は null・undefined を null、その型の実体でなければ TypeError #1034。
    public static T Coerce<T>(object? value)
    {
        if (typeof(T) == typeof(int)) return (T)(object)ToInt32(value);
        if (typeof(T) == typeof(uint)) return (T)(object)ToUInt32(value);
        if (typeof(T) == typeof(double)) return (T)(object)ToNumber(value);
        if (typeof(T) == typeof(bool)) return (T)(object)ToBoolean(value);
        if (typeof(T) == typeof(string)) return (T)(object?)CoerceString(value)!;
        if (typeof(T) == typeof(object)) return (T)CoerceAny(value)!;
        if (value is null or AsUndefined) return default!;
        return value is T typed ? typed : throw AsErrors.Coercion(value, AsClass.Of(typeof(T)).Name);
    }

    // 反射の経路（引数・フィールドへの格納）のための、型を値で渡す形。意味は Coerce<T> と同じ。
    public static object? CoerceTo(Type type, object? value)
    {
        if (type == typeof(int)) return ToInt32(value);
        if (type == typeof(uint)) return ToUInt32(value);
        if (type == typeof(double)) return ToNumber(value);
        if (type == typeof(bool)) return ToBoolean(value);
        if (type == typeof(string)) return CoerceString(value);
        if (type == typeof(object)) return CoerceAny(value);
        if (value is null or AsUndefined) return null;
        return type.IsInstanceOfType(value) ? value : throw AsErrors.Coercion(value, AsClass.Of(type).Name);
    }
}
