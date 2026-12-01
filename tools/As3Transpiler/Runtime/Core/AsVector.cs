namespace As3Transpiler.Runtime;

// 要素型によらない Vector の口（別の要素型の Vector からの変換のため）。添字は IAsIndexed。
public interface IAsVector : IAsIndexed
{
    uint length { get; set; }
    IEnumerable<object?> Elements();
}

// AS3 の Vector.<T>（設計 §4.6）。T は設計 §4.2 の型の写し（int・uint・double・bool・string・object・クラス型）。
// 補助の根拠は Ruffle f442d833 core/src/avm2/vector.rs・globals/vector.rs・object/vector_object.rs（原作の SWF の版は 13 なので、
// SWF 11 以降の枝）。
//  - 要素の既定値: 数値の型（int・uint・Number）は 0、ほかは null（vector.rs:108-118 default。C# の default(T) と同じ）。
//  - 範囲外・負・整数でない添字の読み書きは RangeError #1125（vector_object.rs fail_read_error・fail_write_error）。固定でない
//    ときの length の位置への書込みは 1 つ伸びる（vector.rs set）。
//  - 固定（fixed）のときの長さの変更（length・push・pop・shift・unshift・insertAt・removeAt）は RangeError #1126。splice は
//    固定を確かめない（vector.rs splice「no fixed check here for bug compatibility」）。
//  - 格納する値は要素型へ変換する（AsOps.Coerce<T>）。
[As3Package("", Name = "Vector")]
public sealed class AsVector<T> : IAsVector
{
    private readonly List<T> _items;

    // `new Vector.<T>()`・`new Vector.<T>(length)`・`new Vector.<T>(length, fixed)`。
    public AsVector(uint length = 0, bool @fixed = false)
    {
        _items = new List<T>((int)length);
        for (uint i = 0; i < length; i++) _items.Add(default!);
        this.@fixed = @fixed;
    }

    // 要素を並べて作る（生成物が、配列リテラルからの変換 `Vector.<T>([a, b])` を直接出すとき）。
    [As3Hidden]
    public static AsVector<T> Of(params T[]? elements)
    {
        var vector = new AsVector<T>();
        vector._items.AddRange(AsOps.Rest(elements));
        return vector;
    }

    // 変換 `Vector.<T>(x)`（globals/vector.rs:47-96 call_handler）。同じ型の Vector はそのまま返し、Array・ほかの Vector は要素を
    // T へ変換した新しい Vector（固定でない）にする。オブジェクトでない値は TypeError #1034。生成物が `Vector.<T>(x)` を呼ぶ入口なので、
    // 長い配列（AsArray.Elements の未実装）の形の印もここに付ける（進捗表が数える）。
    [As3Hidden]
    [As3PartialStub("length が 2^31 以上の Array からの変換")]
    public static AsVector<T> From(object? source) => source switch
    {
        AsVector<T> same => same,
        AsArray array => FromElements(array.Elements()),
        IAsVector other => FromElements(other.Elements()),
        _ => throw AsErrors.Coercion(source, AsClass.Of<AsVector<T>>().Name),
    };

    private static AsVector<T> FromElements(IEnumerable<object?> elements)
    {
        var vector = new AsVector<T>();
        foreach (object? element in elements) vector._items.Add(AsOps.Coerce<T>(element));
        return vector;
    }

    public bool @fixed { get; set; }

    public uint length
    {
        get => (uint)_items.Count;
        set
        {
            CheckFixed();
            if (value < _items.Count) _items.RemoveRange((int)value, _items.Count - (int)value);
            else while (_items.Count < value) _items.Add(default!);
        }
    }

    // ---- 添字
    public T this[int index]
    {
        get => (uint)index < (uint)_items.Count ? _items[index] : throw AsErrors.IndexOutOfRange(index, length);
        set
        {
            if (index == _items.Count && !@fixed) _items.Add(value);
            else if ((uint)index < (uint)_items.Count) _items[index] = value;
            else throw AsErrors.IndexOutOfRange(index, length);
        }
    }

    // Number・uint の添字。整数でない値と範囲外は RangeError #1125。
    public T this[double index]
    {
        get => this[Whole(index)];
        set => this[Whole(index)] = value;
    }

    private int Whole(double index) =>
        index >= 0 && index <= int.MaxValue && index == Math.Truncate(index) ? (int)index : throw AsErrors.IndexOutOfRange(index, length);

    // 動的な受け手の添字（AsOps.VectorIndex。avmplus の getVectorIndex）。添字のキーは要素（格納は要素型へ変換する）、範囲外のキー
    // （負・小数・int32 の外の数値の文字列）は RangeError #1125、ほかは名前のメンバー（`v["length"]`）。Language.as:70 の
    // `this.skillData[_loc5_[0]]`（split の文字列）は添字の形の文字列。
    object? IAsIndexed.GetIndex(object? key) => AsOps.VectorIndex(key, out double index) switch
    {
        AsOps.VectorKey.Index => this[index],
        AsOps.VectorKey.OutOfRange => throw OutOfRange(key),
        _ => AsOps.Get(this, AsOps.ToString(key)),
    };

    void IAsIndexed.SetIndex(object? key, object? value)
    {
        switch (AsOps.VectorIndex(key, out double index))
        {
            case AsOps.VectorKey.Index:
                this[index] = AsOps.Coerce<T>(value);
                break;
            case AsOps.VectorKey.OutOfRange:
                throw OutOfRange(key);
            default:
                AsOps.Set(this, AsOps.ToString(key), value);
                break;
        }
    }

    // avmplus core/VectorClass-impl.h:778-781 throwRangeError_a（キーの文字列と長さ）。
    private AsRangeError OutOfRange(object? key) => new($"Error #1125: The index {AsOps.ToString(key)} is out of range {length}.", 1125);

    IEnumerable<object?> IAsVector.Elements() => _items.Select(item => (object?)item);

    // ---- push: 末尾へ足して、新しい length を返す。引数なしでも、固定なら RangeError #1126（globals/vector.rs push）。
    public uint push(params T[]? values)
    {
        CheckFixed();
        _items.AddRange(AsOps.Rest(values));
        return length;
    }

    // ---- pop・shift: 空のとき、数値の型は 0、ほかは undefined（vector.rs pop・shift。T へ変換すると null・false）。
    public T pop()
    {
        CheckFixed();
        if (_items.Count == 0) return Empty();
        T last = _items[^1];
        _items.RemoveAt(_items.Count - 1);
        return last;
    }

    public T shift()
    {
        CheckFixed();
        if (_items.Count == 0) return Empty();
        T first = _items[0];
        _items.RemoveAt(0);
        return first;
    }

    private static T Empty() => typeof(T) == typeof(double) ? default! : AsOps.Coerce<T>(AsUndefined.Value);

    // ---- unshift: 先頭へ、引数の並びのまま入れて、新しい length を返す。
    public uint unshift(params T[]? values)
    {
        CheckFixed();
        _items.InsertRange(0, AsOps.Rest(values));
        return length;
    }

    // ---- concat（avmplus core/VectorImpl.as:56-67 _concat。Godot での起動の設計 §4.6）: 新しい Vector（newThisType。固定でない）へ
    // 自分の要素を写し、引数ごとに順に足す。引数は型の無い残りの引数（core/Vector.as:69-71 `concat(...items)`）なので、宣言を
    // `params object?[]` にして、生成器が引数を Vector.<T> へ変換しないようにする。引数の型は castToThisType（core/Vector.as:24-26・
    // :146-148）: 要素型が参照の型の受け手は、要素型が参照の型のどの Vector も受け、int・uint・Number の受け手は同じ型だけ（ほかは
    // TypeError #1034）。null・undefined は TypeError #1009（item.length の読取り。Ruffle vector.rs:183-185 の null_check）。要素は
    // 受け手の要素型へ変換する（core/VectorClass-inlines.h:177-182 の coerce。Ruffle vector.rs:192）。
    public AsVector<T> concat(params object?[]? items)
    {
        var result = new AsVector<T>();
        result._items.AddRange(_items);
        foreach (object? item in AsOps.Rest(items))
        {
            if (item is null or AsUndefined) throw AsErrors.NullReceiver();
            bool accepted = item is AsVector<T>
                || !IsNumeric(typeof(T)) && item is IAsVector && !IsNumeric(item.GetType().GetGenericArguments()[0]);
            if (!accepted) throw AsErrors.Coercion(item, IsNumeric(typeof(T)) ? AsClass.Of<AsVector<T>>().Name : AsClass.Of<AsVector<object>>().Name);
            foreach (object? element in ((IAsVector)item).Elements()) result._items.Add(AsOps.Coerce<T>(element));
        }
        return result;
    }

    // avmplus の型ごとの Vector（Vector$int・Vector$uint・Vector$double）になる要素型。ほかは Vector$object（core/Vector.as）。
    private static bool IsNumeric(Type element) => element == typeof(int) || element == typeof(uint) || element == typeof(double);

    // ---- join（avmplus core/VectorImpl.as:39-54）: `s += this[i]` と `s += separator` の連結。null の要素と null の区切りは "null"
    // （Array の join とは違う）。
    public string join(string? separator = ",") => string.Join(AsOps.ToString((object?)separator), _items.Select(item => AsOps.ToString((object?)item)));

    public string toString() => join();
    public override string ToString() => join();

    // ---- reverse: その場で逆順にして、自分を返す。
    public AsVector<T> reverse()
    {
        _items.Reverse();
        return this;
    }

    // ---- indexOf: 厳密等価（===）で探す。負の fromIndex は末尾から。無ければ -1。
    public int indexOf(T searchElement, int fromIndex = 0)
    {
        int start = fromIndex >= 0 ? fromIndex : Math.Max(0, _items.Count + fromIndex);
        for (int i = start; i < _items.Count; i++)
            if (AsOps.StrictEq(_items[i], searchElement)) return i;
        return -1;
    }

    // ---- splice（globals/vector.rs:673-723・avmplus core/VectorImpl.as:101-111 _splice と :203-221 clamp）: 負の start は末尾から。
    // 負の deleteCount は末尾から数えた位置まで。外した要素の新しい Vector（固定でない）を返す。
    public AsVector<T> splice(int startIndex, int deleteCount, params T[]? values)
    {
        values = AsOps.Rest(values);
        int start = Clamp(startIndex);
        int end = Math.Max(start, Math.Min(deleteCount < 0 ? Clamp(deleteCount) : (int)Math.Min((long)start + deleteCount, int.MaxValue), _items.Count));
        var removed = new AsVector<T>();
        removed._items.AddRange(_items.GetRange(start, end - start));
        _items.RemoveRange(start, end - start);
        _items.InsertRange(start, values);
        return removed;
    }

    // deleteCount の省略。avmplus core/Vector.as:96 は `AS3 function splice(start: Number, deleteCount: Number, ...items)` で既定値が
    // なく（省略は引数の数の不一致）、Adobe の API リファレンス（Vector.html）は `deleteCount:uint = 4294967295`（末尾まで）と書く。食い違うので、
    // Flash Player の結果を確かめるまで未実装にする。原作の Vector の splice は 1 件（PlayData.as:522）で、2 引数。
    [As3Stub("Vector.splice の deleteCount の省略: avmplus の宣言（既定値なし）と Flash の API リファレンス（既定値 4294967295）が食い違う")]
    public AsVector<T> splice(int startIndex) => throw new AsNotImplementedException("deleteCount を省略した Vector.splice");

    // ---- insertAt・removeAt（vector.rs insert・remove）
    public void insertAt(int index, T element)
    {
        CheckFixed();
        _items.Insert(Clamp(index), element);
    }

    public T removeAt(int index)
    {
        CheckFixed();
        int position = index < 0 ? Math.Max(index + _items.Count, 0) : index;
        if (position >= _items.Count) throw AsErrors.IndexOutOfRange(position, length);
        T removed = _items[position];
        _items.RemoveAt(position);
        return removed;
    }

    // 負の位置は末尾から数え、範囲へ収める（vector.rs clamp_parameter_index）。
    private int Clamp(int position) => position < 0 ? Math.Max(position + _items.Count, 0) : Math.Min(position, _items.Count);

    private void CheckFixed()
    {
        if (@fixed) throw AsErrors.FixedVector();
    }
}
