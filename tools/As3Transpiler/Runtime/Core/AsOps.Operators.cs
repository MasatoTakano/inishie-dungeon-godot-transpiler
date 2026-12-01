namespace As3Transpiler.Runtime;

// 演算子（設計 §4.3）。両辺の型が宣言から決まるとき、生成器は C# の演算を直接出す。ここは動的な値（object）を含むときの入口。
public static partial class AsOps
{
    // ---- `==`（ES3 11.9.3 抽象等価）。null と undefined は等しい。数値と文字列は ToNumber、Boolean は ToNumber、オブジェクトは参照。
    // 片方が XML・XMLList なら E4X の規則（AvmCore.cpp equals :1331-1335 ほか。AsOps.E4X.cs の E4XEquals）。
    public static bool Eq(object? left, object? right)
    {
        if (left is XML or XMLList || right is XML or XMLList) return E4XEquals(left, right);
        bool leftNumber = TryNumber(left, out double x), rightNumber = TryNumber(right, out double y);
        if (leftNumber && rightNumber) return x == y;                                     // 手順 5〜7（NaN は等しくない）
        if (left is null or AsUndefined) return right is null or AsUndefined;             // 手順 2・3・14・15
        if (right is null or AsUndefined) return false;
        if (left is string a && right is string b) return string.Equals(a, b, StringComparison.Ordinal); // 手順 11
        if (left is bool p && right is bool q) return p == q;                             // 手順 12
        if (leftNumber && right is string) return x == ToNumber(right);                   // 手順 16
        if (left is string && rightNumber) return ToNumber(left) == y;                    // 手順 17
        if (left is bool) return Eq(ToNumber(left), right);                               // 手順 18
        if (right is bool) return Eq(left, ToNumber(right));                              // 手順 19
        bool leftPrimitive = left is string || leftNumber, rightPrimitive = right is string || rightNumber;
        if (leftPrimitive && !rightPrimitive) return Eq(left, ToPrimitive(right));        // 手順 20
        if (!leftPrimitive && rightPrimitive) return Eq(ToPrimitive(left), right);        // 手順 21
        return SameObject(left, right);                                                   // 手順 13
    }

    // ---- `===`（ES3 11.9.6 厳密等価）。型と値の一致。int・uint・Number は同じ数値型として比べる（AS3 の言語仕様）。
    public static bool StrictEq(object? left, object? right)
    {
        bool leftNumber = TryNumber(left, out double x), rightNumber = TryNumber(right, out double y);
        if (leftNumber || rightNumber) return leftNumber && rightNumber && x == y;
        if (left is null || right is null) return left is null && right is null;
        if (left is AsUndefined || right is AsUndefined) return left is AsUndefined && right is AsUndefined;
        if (left is string a) return right is string b && string.Equals(a, b, StringComparison.Ordinal);
        if (left is bool p) return right is bool q && p == q;
        if (right is string or bool) return false;
        return SameObject(left, right);
    }

    // オブジェクトの同一性。束縛したメソッド値（AS3 のメソッドクロージャ）は、同じ受け手と同じメソッドなら等しい
    // （removeEventListener が addEventListener と同じ `this.f` を渡して外せるのは、この規則による）。
    private static bool SameObject(object left, object right) =>
        ReferenceEquals(left, right) || (left is AsFunction f && right is AsFunction g && f.SameBinding(g));

    // ---- 大小（ES3 11.8.5）。両辺が文字列（ToPrimitive の後）なら UTF-16 の符号単位の順、ほかは ToNumber。NaN は偽。
    // 戻りは true・false・null（未定義 = どちらかが NaN）。
    private static bool? Compare(object? left, object? right)
    {
        left = ToPrimitive(left, PrimitiveHint.Number);
        right = ToPrimitive(right, PrimitiveHint.Number);
        if (left is string a && right is string b) return string.CompareOrdinal(a, b) < 0;
        double x = ToNumber(left), y = ToNumber(right);
        if (double.IsNaN(x) || double.IsNaN(y)) return null;
        return x < y;
    }

    public static bool Lt(object? left, object? right) => Compare(left, right) == true;       // 11.8.1
    public static bool Gt(object? left, object? right) => Compare(right, left) == true;       // 11.8.2
    public static bool Le(object? left, object? right) => Compare(right, left) == false;      // 11.8.3: 右 < 左 が偽のときだけ真
    public static bool Ge(object? left, object? right) => Compare(left, right) == false;      // 11.8.4

    // ---- `+`（ES3 11.6.1）。実行時の値で決まる（String 型の変数に入った null は Null 型で、文字列ではない: `null + 1` は 1）。
    // 手順は avmplus core/instr.cpp:496-604 op_add のとおり:
    //  1. 両辺が数値なら加算（:532-537）。
    //  2. どちらかが文字列（null でない）か Date（IAsStringHint）なら、両辺を文字列化して連結（:539-542・:583-584 の core->string）。
    //     このとき相手がオブジェクトなら、文字列化は toString が先（core/ScriptObject.cpp:625-653。ES3 11.6.1 の ToPrimitive
    //     〔ヒントなし = valueOf が先〕とは向きが違う。avmplus に合わせる）。
    //  3. 両辺が XML・XMLList なら、2 つを連ねた XMLList（E4X 11.4.1。:548-554）。未実装。
    //  4. ほかは ToPrimitive（valueOf → toString。:574-575）の後、どちらかが文字列なら連結、ほかは数値の加算（:577-603）。
    [As3PartialStub("両辺が XML・XMLList の +（XMLList の連結）")]
    public static object Add(object? left, object? right)
    {
        if (TryNumber(left, out double x) && TryNumber(right, out double y)) return x + y;
        if (left is string or IAsStringHint || right is string or IAsStringHint) return ToString(left) + ToString(right);
        if (left is XML or XMLList && right is XML or XMLList) throw new AsNotImplementedException("両辺が XML・XMLList の +（XMLList の連結）");
        left = ToPrimitive(left, PrimitiveHint.Number);
        right = ToPrimitive(right, PrimitiveHint.Number);
        if (left is string || right is string) return ToString(left) + ToString(right);
        return ToNumber(left) + ToNumber(right);
    }

    // 文字列の連結。少なくとも片方が「null でないと決まる文字列」（文字列リテラル・連結の結果・`String(x)` ほか）のときだけ、生成器が
    // 出す入口（設計 §4.3 の `+` の行）。その条件では、結果は Add（上の手順 2）と同じになる。条件を満たさない式（String 型の変数ほか、
    // null でありうる文字列）は Add を使う。string で受ける側が、null でないと決まる文字列。両辺とも string の形は、どちらか片方。
    public static string Concat(string left, object? right) => ToString((object?)left) + ToString(right);
    public static string Concat(object? left, string right) => ToString(left) + ToString((object?)right);
    public static string Concat(string? left, string? right) => ToString((object?)left) + ToString((object?)right);

    // ---- 算術（ES3 11.5・11.6.2・11.4.6・11.4.7）。double で計算する。`%` は被除数の符号（C# の double の % と同じ）。
    public static double Subtract(object? left, object? right) => ToNumber(left) - ToNumber(right);
    public static double Multiply(object? left, object? right) => ToNumber(left) * ToNumber(right);
    public static double Divide(object? left, object? right) => ToNumber(left) / ToNumber(right);
    public static double Modulo(object? left, object? right) => ToNumber(left) % ToNumber(right);
    public static double Negate(object? value) => -ToNumber(value);

    // ---- ビット演算（ES3 11.4.8・11.7・11.10）。ToInt32。`>>>` は ToUInt32。シフトの数は下位5ビット。
    public static int BitAnd(double left, double right) => ToInt32(left) & ToInt32(right);
    public static int BitOr(double left, double right) => ToInt32(left) | ToInt32(right);
    public static int BitXor(double left, double right) => ToInt32(left) ^ ToInt32(right);
    public static int BitNot(double value) => ~ToInt32(value);
    public static int ShiftLeft(double value, double count) => ToInt32(value) << (int)(ToUInt32(count) & 31);
    public static int ShiftRight(double value, double count) => ToInt32(value) >> (int)(ToUInt32(count) & 31);
    public static uint UnsignedShiftRight(double value, double count) => ToUInt32(value) >> (int)(ToUInt32(count) & 31);

    public static int BitAnd(object? left, object? right) => BitAnd(ToNumber(left), ToNumber(right));
    public static int BitOr(object? left, object? right) => BitOr(ToNumber(left), ToNumber(right));
    public static int BitXor(object? left, object? right) => BitXor(ToNumber(left), ToNumber(right));
    public static int BitNot(object? value) => BitNot(ToNumber(value));
    public static int ShiftLeft(object? value, object? count) => ShiftLeft(ToNumber(value), ToNumber(count));
    public static int ShiftRight(object? value, object? count) => ShiftRight(ToNumber(value), ToNumber(count));
    public static uint UnsignedShiftRight(object? value, object? count) => UnsignedShiftRight(ToNumber(value), ToNumber(count));

    // ---- `&&`・`||`（ES3 11.11）。短絡。値として使うとき、ToBoolean で選んだ側の値を返す。右辺は要るときだけ評価する。
    // 返す数値の箱は double にそろえる（設計 §4.2）。
    public static object? LogicalAnd(object? left, Func<object?> right) => Normalize(ToBoolean(left) ? right() : left);
    public static object? LogicalOr(object? left, Func<object?> right) => Normalize(ToBoolean(left) ? left : right());

    // ---- 増減・複合代入（ES3 11.3・11.4.4・11.4.5・11.13.2）。受け手と添字は呼ぶ側が1回だけ評価して渡す。
    // 順は、旧値の読取り → 右辺（operation の中で評価）→ 演算 → 書戻し。戻りは式の値（複合代入は新しい値、後置の増減は旧値の数値）。
    // 返す数値の箱は double にそろえる（設計 §4.2）。

    // 動的な値のローカル（`*`）の増減。delta は +1 か -1。
    public static object Increment(ref object? location, double delta, bool postfix)
    {
        double previous = ToNumber(location);
        double next = previous + delta;
        location = next;
        return postfix ? previous : next;
    }

    // 動的な受け手のメンバーの増減: `x.name++`。
    public static object IncrementMember(object? receiver, string name, double delta, bool postfix)
    {
        double previous = ToNumber(Get(receiver, name));
        double next = previous + delta;
        Set(receiver, name, next);
        return postfix ? previous : next;
    }

    // 動的な受け手の添字の増減: `x[k]++`。
    public static object IncrementIndex(object? receiver, object? key, double delta, bool postfix)
    {
        double previous = ToNumber(GetIndex(receiver, key));
        double next = previous + delta;
        SetIndex(receiver, key, next);
        return postfix ? previous : next;
    }

    // 動的な受け手のメンバーの複合代入: `x.name op= 右辺`。operation は旧値を受け取り、右辺を評価して新しい値を返す。
    public static object? UpdateMember(object? receiver, string name, Func<object?, object?> operation)
    {
        object? next = Normalize(operation(Get(receiver, name)));
        Set(receiver, name, next);
        return next;
    }

    // 動的な受け手の添字の複合代入: `x[k] op= 右辺`。
    public static object? UpdateIndex(object? receiver, object? key, Func<object?, object?> operation)
    {
        object? next = Normalize(operation(GetIndex(receiver, key)));
        SetIndex(receiver, key, next);
        return next;
    }
}
