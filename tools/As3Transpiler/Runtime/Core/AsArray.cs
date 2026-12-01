using System.Globalization;

namespace As3Transpiler.Runtime;

// AS3 の Array（設計 §4.6）。穴のある配列で、範囲外と穴の読取りは undefined。添字でないキー（負の数・小数・文字列）は、実体ごとの
// 追加の名前の表へ入る（ES3 15.4: 配列の添字は ToString(ToUint32(P)) == P で 2^32-1 でない名前）。メンバーは、原作が使うもの
// （集計 §3 の Array と §7.2 の動的な受け手の名前）に pop・splice を加えたもの。意味の補助の根拠は Ruffle f442d833
// core/src/avm2/globals/array.rs と core/src/avm2/array.rs。数値の要素は箱に入れた double にそろえる。
[As3Package("", Name = "Array")]
[As3Dynamic]
public sealed class AsArray : IAsIndexed
{
    // 穴の印。要素の表の中だけで使い、外へは undefined として出す。
    private static readonly object Hole = new();
    private readonly List<object?> _items = new();

    // 長い配列（Godot での起動の設計 §4.4 の「Array の 2^31 以上の添字」）。添字は 0〜2^32 − 2（ES3 15.4）で、2^31 − 1 以上の添字の要素は
    // _sparse に持つ（avmplus core/ArrayObject.cpp:114-120 shouldBeSparse: int32 で負になる長さは密の格納にしない・:607-626 の疎の表）。
    // length が 2^31 − 1 を超えると長い配列になり、length は _longLength（2^32 − 1 まで）。length を 2^31 − 1 以下へ縮めると、穴の
    // 配列（_items の長さ = length）へ戻る。長い配列で使えるのは、要素と length の読み書きだけ（ほかのメソッドは部分の印）。
    private const uint DenseLimit = int.MaxValue;
    private SortedDictionary<uint, object?>? _sparse;
    private uint _longLength;

    // AS3 の Array の並べ替えの定数。
    public const uint CASEINSENSITIVE = 1;
    public const uint DESCENDING = 2;
    public const uint UNIQUESORT = 4;
    public const uint RETURNINDEXEDARRAY = 8;
    public const uint NUMERIC = 16;

    // `new Array()`・`[]`。
    public AsArray() { }

    // 配列リテラル `[a, b, c]`。
    [As3Hidden]
    public static AsArray Of(params object?[]? elements)
    {
        var array = new AsArray();
        foreach (object? element in AsOps.Rest(elements)) array._items.Add(AsOps.Normalize(element));
        return array;
    }

    // ---- length（ES3 15.4.5.2）: 読み書き。縮めると要素を捨て（長い配列は、新しい length 以上の疎の要素も消す。avmplus
    // ArrayObject.cpp:842-936 setLength）、伸ばすと穴が増える（2^31 − 1 を超えると長い配列）。
    // avmplus は疎の格納を密へ戻さない（setLength の isSparse の枝 :919-936 は消すだけ）。このランタイムは 2^31 − 1 以下へ縮めると穴の
    // 配列へ戻すので、穴を密に作る数が大きくなる長さ（avmplus が密の格納を疎にする目安 shouldBeSparse〔:114-120〕）へ縮める書込みは
    // 部分の印（配列は変えない）。
    public uint length
    {
        get => _sparse is null ? (uint)_items.Count : _longLength;
        [As3PartialStub("length が 2^31 以上の配列を、avmplus が疎の格納にする長さ（shouldBeSparse）へ縮める書込み")]
        set
        {
            if (_sparse is null && value <= DenseLimit)
            {
                if (value < _items.Count) _items.RemoveRange((int)value, _items.Count - (int)value);
                else Grow(value);
                return;
            }
            if (value <= DenseLimit)
            {
                uint used = (uint)_items.Take((int)Math.Min(value, (uint)_items.Count)).Count(item => !ReferenceEquals(item, Hole));
                if (ShouldBeSparse(value, used))
                    throw new AsNotImplementedException($"length が 2^31 以上の Array を、穴を密に作ると大きい長さへ縮める書込み（{value}）");
            }
            var sparse = EnterLong();
            foreach (uint index in sparse.Keys.Where(index => index >= value).ToArray()) sparse.Remove(index);
            if (value < _items.Count) _items.RemoveRange((int)value, _items.Count - (int)value);
            _longLength = value;
            if (value > DenseLimit) return;
            // 2^31 − 1 以下へ縮めた: 疎の要素は全部消えている（添字は DenseLimit 以上）。穴の配列へ戻す。
            _sparse = null;
            Grow(value);
        }
    }

    // ---- 添字（整数）。範囲外と穴は undefined。負の整数は添字ではなく名前（"-1"）。int.MaxValue（2^31 − 1）は疎の表の添字。
    public object? this[int index]
    {
        get => index < 0 ? GetElement((double)index)
            : index < _items.Count ? ReferenceEquals(_items[index], Hole) ? AsUndefined.Value : _items[index]
            : (uint)index >= DenseLimit ? SparseElement((uint)index)
            : AsUndefined.Value;
        set
        {
            if (index < 0) SetElement((double)index, value);
            else if ((uint)index >= DenseLimit) SetSparse((uint)index, value);
            else
            {
                if (index >= _items.Count) Grow((uint)index + 1);
                _items[index] = AsOps.Normalize(value);
            }
        }
    }

    // ---- 添字（任意のキー）。配列の添字になるキーは要素、ほかは名前（宣言したメンバー → 追加の名前）。
    [As3Hidden]
    public object? GetElement(object? key) => ArrayIndex(key, out uint index, out string name)
        ? index < DenseLimit ? this[(int)index] : SparseElement(index)
        : AsOps.Get(this, name);

    [As3Hidden]
    public void SetElement(object? key, object? value)
    {
        if (!ArrayIndex(key, out uint index, out string name)) AsOps.Set(this, name, value);
        else if (index < DenseLimit) this[(int)index] = value;
        else SetSparse(index, value);
    }

    private object? SparseElement(uint index) => _sparse is { } sparse && sparse.TryGetValue(index, out object? value) ? value : AsUndefined.Value;

    // 2^31 − 1 以上の添字への書込み（avmplus ArrayObject.cpp:607-626。length は添字 + 1 へ伸びる。2^32 − 1 は ArrayIndex が名前にする）。
    private void SetSparse(uint index, object? value)
    {
        EnterLong()[index] = AsOps.Normalize(value);
        if (index >= _longLength) _longLength = index + 1;
    }

    private SortedDictionary<uint, object?> EnterLong()
    {
        if (_sparse is null)
        {
            _sparse = new();
            _longLength = (uint)_items.Count;
        }
        return _sparse;
    }

    // avmplus ArrayObject.cpp:114-120 shouldBeSparse（MIN_SPARSE_INDEX = 32〔:80〕。uint32 の演算）。
    private static bool ShouldBeSparse(uint denseLength, uint denseUsed) =>
        denseLength > 32 && denseLength > unchecked((denseUsed + 1) << 2) || (int)denseLength < 0;

    // 長い配列で、要素と length の読み書きのほかのメソッド（設計 §4.4）。
    private void RequireShort(string member)
    {
        if (_sparse is not null) throw new AsNotImplementedException($"length が 2^31 以上の Array の {member}");
    }

    object? IAsIndexed.GetIndex(object? key) => GetElement(key);
    void IAsIndexed.SetIndex(object? key, object? value) => SetElement(key, value);

    // ---- push（ES3 15.4.4.7）: 末尾へ足して、新しい length を返す。
    [As3PartialStub("length が 2^31 以上の配列")]
    public uint push(params object?[]? values)
    {
        RequireShort("push");
        foreach (object? value in AsOps.Rest(values)) _items.Add(AsOps.Normalize(value));
        return length;
    }

    // ---- pop（ES3 15.4.4.6）: 末尾を外して返す。空は undefined。
    [As3PartialStub("末尾が穴の配列")]
    [As3PartialStub("length が 2^31 以上の配列")]
    public object? pop()
    {
        RequireShort("pop");
        if (_items.Count == 0) return AsUndefined.Value;
        object? last = _items[^1];
        // 末尾が穴の配列: Ruffle は密な格納で「最後の穴でない要素」を外し、疎な格納では末尾を外す（core/src/avm2/array.rs の pop）。
        // 格納の形で結果が変わる実装で、Flash Player の結果を確かめていない。
        if (ReferenceEquals(last, Hole)) throw new AsNotImplementedException("末尾が穴の Array の pop");
        _items.RemoveAt(_items.Count - 1);
        return last;
    }

    // ---- shift（ES3 15.4.4.9）: 先頭を外して返す。空と穴は undefined。
    [As3PartialStub("length が 2^31 以上の配列")]
    public object? shift()
    {
        RequireShort("shift");
        if (_items.Count == 0) return AsUndefined.Value;
        object? first = _items[0];
        _items.RemoveAt(0);
        return ReferenceEquals(first, Hole) ? AsUndefined.Value : first;
    }

    // ---- unshift（ES3 15.4.4.13）: 先頭へ、引数の並びのまま入れて、新しい length を返す。
    [As3PartialStub("length が 2^31 以上の配列")]
    public uint unshift(params object?[]? values)
    {
        RequireShort("unshift");
        _items.InsertRange(0, AsOps.Rest(values).Select(AsOps.Normalize));
        return length;
    }

    // ---- concat（ES3 15.4.4.4）: 新しい配列。Array の引数は要素を（穴も）並べ、ほかの値はそのまま足す。
    [As3PartialStub("length が 2^31 以上の配列")]
    public AsArray concat(params object?[]? items)
    {
        RequireShort("concat");
        var result = new AsArray();
        result._items.AddRange(_items);
        foreach (object? item in AsOps.Rest(items))
        {
            if (item is AsArray other)
            {
                other.RequireShort("concat の引数");
                result._items.AddRange(other._items);
            }
            else result._items.Add(AsOps.Normalize(item));
        }
        return result;
    }

    // ---- join（ES3 15.4.4.5）: 区切りは省略・undefined で ","。undefined・null・穴の要素は空文字列。
    public string join() => join(AsUndefined.Value);
    [As3PartialStub("length が 2^31 以上の配列")]
    public string join(object? separator)
    {
        RequireShort("join");
        string text = separator is AsUndefined ? "," : AsOps.ToString(separator);
        return string.Join(text, _items.Select(item => item is null or AsUndefined || ReferenceEquals(item, Hole) ? "" : AsOps.ToString(item)));
    }

    // ---- toString（ES3 15.4.4.2）: join() と同じ。
    public string toString() => join();
    public override string ToString() => join();

    // ---- indexOf（AS3 の Array.indexOf）: 厳密等価（===）で探す。負の fromIndex は末尾から。無ければ -1。
    [As3PartialStub("length が 2^31 以上の配列")]
    public int indexOf(object? searchElement, int fromIndex = 0)
    {
        RequireShort("indexOf");
        int start = fromIndex >= 0 ? fromIndex : Math.Max(0, _items.Count + fromIndex);
        for (int i = start; i < _items.Count; i++)
            if (AsOps.StrictEq(this[i], searchElement)) return i;
        return -1;
    }

    // ---- reverse（ES3 15.4.4.8）: その場で逆順にして、自分を返す。
    [As3PartialStub("穴のある配列")]
    [As3PartialStub("length が 2^31 以上の配列")]
    public AsArray reverse()
    {
        RequireShort("reverse");
        // 穴のある配列: Ruffle（globals/array.rs の reverse）は末尾の穴を末尾に残し、ES3 の手順は先頭へ移す。Flash Player の
        // 結果を確かめていない。
        if (_items.Any(item => ReferenceEquals(item, Hole))) throw new AsNotImplementedException("穴のある Array の reverse");
        _items.Reverse();
        return this;
    }

    // ---- splice（ES3 15.4.4.12。avmplus core/ArrayClass.cpp:1227-1297 generic_splice）: start から deleteCount 個を外して values を
    // 入れ、外した要素の配列を返す。負の start は末尾から（ClampIndex）。deleteCount の省略は末尾まで（:1242 `len - insertPoint`）。
    // deleteCount は ToInteger（ES3 手順 6・avmplus :1242 toInteger。NaN は 0、負は 0）で、残りの数へ収める。
    [As3PartialStub("start 以降に穴のある配列")]
    [As3PartialStub("length が 2^31 以上の配列")]
    public AsArray splice(object? startIndex)
    {
        RequireShort("splice");
        return splice(startIndex, (double)_items.Count);
    }
    [As3PartialStub("2^32 以上・無限大の deleteCount")]
    [As3PartialStub("start 以降に穴のある配列")]
    [As3PartialStub("length が 2^31 以上の配列")]
    public AsArray splice(object? startIndex, object? deleteCount, params object?[]? values)
    {
        RequireShort("splice");
        int start = ResolveIndex(AsOps.ToNumber(startIndex));
        double requested = AsOps.ToNumber(deleteCount);
        requested = double.IsNaN(requested) ? 0 : Math.Truncate(requested);
        // 2^32 以上（無限大を含む）: ES3 は残りの全部を外す。avmplus（:1243 integer_d）は 2^32 の剰余を取り、2^32 と無限大は 0 個に
        // なる。食い違うので、Flash Player の結果を確かめるまで未実装にする。2^32 未満は、どちらも同じ結果。
        if (requested >= 4294967296d) throw new AsNotImplementedException("2^32 以上の deleteCount の Array.splice");
        int count = (int)Math.Min(Math.Max(requested, 0), _items.Count - start);
        // start 以降に穴のある配列: Ruffle（globals/array.rs:690-696）は穴を undefined の要素に変えてから外すが、同じ箇所に
        // 「FIXME Flash does not iterate over those elements like we do」と書いている。ES3 の手順は穴を穴のまま移す。reverse・pop と
        // 同じく、Flash Player の結果を確かめていない。
        for (int i = start; i < _items.Count; i++)
            if (ReferenceEquals(_items[i], Hole)) throw new AsNotImplementedException("穴のある Array の splice");
        var removed = new AsArray();
        removed._items.AddRange(_items.GetRange(start, count));
        _items.RemoveRange(start, count);
        _items.InsertRange(start, AsOps.Rest(values).Select(AsOps.Normalize));
        return removed;
    }

    // ---- insertAt・removeAt（AS3 の Array。Flash Player 19 以降）。Ruffle globals/array.rs: insertAt は splice(index, 0, element)、
    // removeAt は負の添字を末尾から数え（0 で止める）、範囲外は undefined。
    [As3PartialStub("index 以降に穴のある配列")]
    [As3PartialStub("length が 2^31 以上の配列")]
    public void insertAt(int index, object? element) => splice((double)index, 0d, element);

    [As3PartialStub("length が 2^31 以上の配列")]
    public object? removeAt(int index)
    {
        RequireShort("removeAt");
        int position = index < 0 ? Math.Max(index + _items.Count, 0) : index;
        if (position >= _items.Count) return AsUndefined.Value;
        object? removed = _items[position];
        _items.RemoveAt(position);
        return ReferenceEquals(removed, Hole) ? AsUndefined.Value : removed;
    }

    // ---- sortOn（AS3 の Array.sortOn）: 要素の名前 fieldName のプロパティで、その場で並べ替えて自分を返す。
    // options は NUMERIC（ToNumber で比べる。NaN は最後）・CASEINSENSITIVE・DESCENDING。既定は文字列（UTF-16 の符号単位の順）。
    // 同値の順は avmplus の QuickSort（AsSort）。根拠は avmplus core/ArrayClass.cpp:1144-1216 generic_sortOn・:453-506（フィールドが
    // 1 つのときは、要素のフィールドの値を先に読み、その値を数値・文字列として並べ替える。値が undefined のフィールドは、そのまま
    // "undefined"・NaN として比べる）・:793-919 の比較と、Ruffle f442d833 globals/array.rs:1205-1275 sort_on・:937-969
    // compare_numeric（SWF 11 以降の枝。原作の SWF のヘッダの版は 13）。原作の 5 件は、名前が文字列 1 つ（設計 §4.6）。
    [As3PartialStub("文字列でも空でない Array でもない fieldName")]
    [As3PartialStub("名前と数の違う options の Array")]
    [As3PartialStub("UNIQUESORT・RETURNINDEXEDARRAY")]
    [As3PartialStub("オブジェクトでない要素（undefined・穴・null・原始値）を持つ配列")]
    [As3PartialStub("複数のフィールド名での undefined のフィールド")]
    [As3PartialStub("NUMERIC での同じ符号の無限大どうしの比較")]
    [As3PartialStub("CASEINSENSITIVE での ASCII 以外の大文字・小文字")]
    [As3PartialStub("length が 2^31 以上の配列")]
    public AsArray sortOn(object? fieldName, object? options = null)
    {
        RequireShort("sortOn");
        string[] names = fieldName switch
        {
            AsArray { length: > 0 } many => many.Elements().Select(AsOps.ToString).ToArray(),
            string one => [one],
            // 文字列でも Array でもない名前と空の Array: avmplus（:1167-1206）はフィールド 0 個の並べ替えになる。その先の手順を
            // 確かめていない。
            _ => throw new AsNotImplementedException("フィールド名のない（文字列でも、空でない Array でもない fieldName の）Array.sortOn"),
        };
        // options が Array で数が名前と違うとき、avmplus（:1188-1198）は全部 0 にし、Ruffle（:1228-1233）は最後の値で埋める。
        // 食い違うので印にする。
        if (options is AsArray optionList && optionList.length != names.Length)
            throw new AsNotImplementedException("名前と数の違う options の Array の Array.sortOn");
        var flags = (options is AsArray list ? list.Elements() : Enumerable.Repeat(options, Math.Max(names.Length, 1))).Select(AsOps.ToUInt32).ToList();
        // UNIQUESORT・RETURNINDEXEDARRAY は原作にない（集計 §3）。戻り値の形が変わるので、段1では実装しない。
        if (flags.Count > 0 && (flags[0] & (UNIQUESORT | RETURNINDEXEDARRAY)) != 0)
            throw new AsNotImplementedException("Array.sortOn の UNIQUESORT・RETURNINDEXEDARRAY");
        // オブジェクトでない要素（undefined・穴・null・数値・文字列・Boolean）: avmplus（:458-493）は並べ替えの前に、こうした要素を
        // 末尾へ寄せる（寄せる手順が、残りの要素の順も入れ替える）。Ruffle（:1239-1246）は null・undefined で TypeError にし、
        // 「TODO: verify this and fix it」と書いている。寄せる手順を移していないので、未実装にする。
        if (_items.Any(item => ReferenceEquals(item, Hole) || AsOps.IsPrimitive(item)))
            throw new AsNotImplementedException("オブジェクトでない要素（undefined・穴・null・原始値）を持つ Array の sortOn");
        var values = _items.ToArray();
        AsSort.QuickSort<object?>(values, (a, b) =>
        {
            for (int i = 0; i < names.Length; i++)
            {
                object? x = AsOps.Get(a, names[i]), y = AsOps.Get(b, names[i]);
                // フィールドが 1 つでないとき、avmplus は FieldCompare（:946-1047）で比べ、undefined のフィールドを「値がある →
                // undefined → プロパティがない」の順に置く。この順を移していない。
                if (names.Length != 1 && (x is AsUndefined || y is AsUndefined))
                    throw new AsNotImplementedException("複数のフィールド名の Array.sortOn での undefined のフィールド");
                int order = (flags[i] & NUMERIC) != 0 ? CompareNumeric(x, y)
                    : (flags[i] & CASEINSENSITIVE) != 0 ? CompareCaseInsensitive(AsOps.ToString(x), AsOps.ToString(y))
                    : Math.Sign(string.CompareOrdinal(AsOps.ToString(x), AsOps.ToString(y)));
                if (order != 0) return (flags[i] & DESCENDING) != 0 ? -order : order;
            }
            return 0;
        });
        _items.Clear();
        _items.AddRange(values);
        return this;
    }

    private static int CompareNumeric(object? a, object? b)
    {
        double x = AsOps.ToNumber(a), y = AsOps.ToNumber(b);
        if (double.IsNaN(x) && double.IsNaN(y)) return 0;
        if (double.IsNaN(x)) return 1;
        if (double.IsNaN(y)) return -1;
        // 同じ符号の無限大どうし: avmplus（:887-919 NumericCompareCorrect）は差が NaN になり、どちらの向きでも 1 を返す。Ruffle は同値。
        // 食い違うので未実装にする。
        if (double.IsInfinity(x) && x == y) throw new AsNotImplementedException("同じ符号の無限大どうしの NUMERIC の比較");
        return x.CompareTo(y);
    }

    // 大文字と小文字を区別しない比較。Flash Player は独自の小文字化の表を使う（Ruffle wstr/src/utils.rs:87-98 swf_to_lowercase。
    // 0x80 未満は ASCII の小文字化、0x80 以上は表）。表を移していないので、大文字・小文字のある ASCII 以外の文字は未実装にする。
    private static int CompareCaseInsensitive(string a, string b)
    {
        static char Lower(char c)
        {
            if (c < 0x80) return char.ToLowerInvariant(c);
            if (char.ToLowerInvariant(c) != c || char.ToUpperInvariant(c) != c)
                throw new AsNotImplementedException($"ASCII 以外の大文字・小文字の比較（U+{(int)c:X4}）");
            return c;
        }
        int common = Math.Min(a.Length, b.Length);
        for (int i = 0; i < common; i++)
        {
            int order = Lower(a[i]).CompareTo(Lower(b[i]));
            if (order != 0) return Math.Sign(order);
        }
        return Math.Sign(a.Length.CompareTo(b.Length));
    }

    // 要素を先頭から（穴は undefined として）。長い配列は部分の印（Vector への変換・for-in ほかの呼び手）。
    internal IEnumerable<object?> Elements()
    {
        RequireShort("要素の列挙");
        return _items.Select(item => ReferenceEquals(item, Hole) ? AsUndefined.Value : item);
    }

    // 穴があるか（SharedObject の直列化が、穴のある配列を未実装にするため）。長い配列は穴がある。
    internal bool HasHoles => _sparse is not null || _items.Exists(item => ReferenceEquals(item, Hole));

    // 穴で伸ばす（newLength は DenseLimit 以下。超える長さは疎の表へ回る）。
    private void Grow(uint newLength)
    {
        while (_items.Count < newLength) _items.Add(Hole);
    }

    // 負の添字は末尾から数え、範囲へ収める（Ruffle globals/array.rs:611-625 resolve_index）。
    private int ResolveIndex(double index) =>
        double.IsNaN(index) ? 0 : index < 0 ? (int)Math.Max(0, _items.Count + Math.Max(Math.Truncate(index), -_items.Count)) : (int)Math.Min(Math.Truncate(index), _items.Count);

    // 配列の添字になるキーか（ES3 15.4）。数値は 0 以上 2^32-1 未満の整数、文字列は ToString(ToUint32(P)) == P。ほかは名前。
    private static bool ArrayIndex(object? key, out uint index, out string name)
    {
        if (AsOps.TryNumber(key, out double number))
        {
            if (number >= 0 && number < uint.MaxValue && number == Math.Truncate(number))
            {
                index = (uint)number;
                name = "";
                return true;
            }
            index = 0;
            name = AsOps.ToString(number);
            return false;
        }
        name = AsOps.ToString(key);
        return uint.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out index) && index != uint.MaxValue
            && index.ToString(CultureInfo.InvariantCulture) == name;
    }
}
