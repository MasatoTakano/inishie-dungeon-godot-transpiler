namespace As3Transpiler.Runtime;

// AS3 の Object の実体（オブジェクトリテラル `{a: 1}`・`new Object()`）。宣言したメンバーを持たず、名前はすべて実体ごとの
// 追加の名前の表にある。生成物は `new AsObject { ["a"] = 1 }` の形で作れる。表は、ほかの dynamic な型（[As3Dynamic]）と同じ仕組み。
[As3Package("", Name = "Object")]
[As3Dynamic]
public sealed class AsObject
{
    // 追加の名前の読み書き。無い名前の読取りは undefined。数値の箱は double にそろえる。
    public object? this[string name]
    {
        get => AsMembers.TryGetBagValue(this, name, out object? value) ? value : AsUndefined.Value;
        set => AsMembers.Bag(this)[name] = AsOps.Normalize(value);
    }
}
