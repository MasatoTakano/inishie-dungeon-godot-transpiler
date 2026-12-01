using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// Godot での起動の設計 §4.4 の「Array の 2^31 以上の添字」「Vector の数値の文字列の添字」。期待値は avmplus（GitHub adobe/avmplus の master）の
// core/ArrayObject.cpp（_setUintProperty・setLength・_setDoubleProperty）・core/StringObject.cpp（parseIndex）・core/VectorClass.cpp
// （getVectorIndex）・core/VectorClass-impl.h（SWF 11 以降の RangeError）の手順から作った。
public sealed class SparseIndexTests
{
    private static readonly object U = AsUndefined.Value;

    // FloorName.as:41 の形: `this.name1[_loc3_[0]][_loc3_[1]] = _loc3_[2]`（data/inishieFirst.xml の「0,4294967294,街,まち」）。
    [Fact]
    public void Arrayの2の32乗マイナス2までの添字は要素でlengthは最大の添字足す1()
    {
        var name1 = new AsArray();
        name1[0] = new AsArray();
        AsOps.SetIndex(AsOps.GetIndex(name1, 0d), "4294967294", "街");
        var inner = (AsArray)name1[0]!;
        Assert.Equal(4294967295u, inner.length);
        Assert.Equal("街", AsOps.GetIndex(inner, "4294967294"));
        Assert.Equal("街", inner.GetElement(4294967294d));
        Assert.Same(U, inner[0]);
        Assert.Same(U, inner.GetElement(3000000000d));
        Assert.Equal(4294967295d, AsOps.Get(inner, "length"));
        // 2^32 − 1 は添字でなく名前（length を変えない。ArrayObject.cpp:607-626）。
        inner.SetElement(4294967295d, "名前");
        Assert.Equal(4294967295u, inner.length);
        Assert.Equal("名前", AsOps.Get(inner, "4294967295"));
    }

    [Fact]
    public void 長い配列のlengthを縮めるとその先の要素が消え2の31乗未満へ戻ると穴の配列になる()
    {
        var array = AsArray.Of("a");
        array[int.MaxValue] = "b";   // 添字 2^31 − 1 → length 2^31
        Assert.Equal(2147483648u, array.length);
        Assert.Equal("b", array[int.MaxValue]);
        array.SetElement(3000000000d, "c");
        Assert.Equal(3000000001u, array.length);
        array.length = 3000000000;
        Assert.Same(U, array.GetElement(3000000000d));
        Assert.Equal("b", array[int.MaxValue]);
        array.length = 3;
        Assert.Equal(3u, array.length);
        Assert.Same(U, array[int.MaxValue]);
        Assert.Equal("a,,", array.join());
        array.push("d");
        Assert.Equal("a,,,d", array.join());
        // length の書込みで 2^31 以上へ伸ばすと、要素の無い長い配列になる。
        var grown = new AsArray { length = 4000000000 };
        Assert.Equal(4000000000u, grown.length);
        Assert.Same(U, grown[5]);
        grown[5] = "e";
        Assert.Equal((4000000000u, "e"), (grown.length, grown[5]));
    }

    [Fact]
    public void 長い配列の要素とlengthのほかのメソッドは明示的に失敗する()
    {
        var array = new AsArray();
        array.SetElement(4294967294d, "x");
        Assert.Throws<AsNotImplementedException>(() => array.push(1d));
        Assert.Throws<AsNotImplementedException>(() => array.pop());
        Assert.Throws<AsNotImplementedException>(() => array.join());
        Assert.Throws<AsNotImplementedException>(() => array.indexOf("x"));
        Assert.Throws<AsNotImplementedException>(() => array.splice(0d, 1d));
        Assert.Throws<AsNotImplementedException>(() => new AsArray().concat(array));
        Assert.Throws<AsNotImplementedException>(() => AsVector<string>.From(array));
        // 変換 `Vector.<T>(長い配列)` の入口（生成物が呼ぶ AsVector<T>.From）にも部分の印がある（進捗表が数える）。
        Assert.Contains(typeof(AsVector<>).GetMethod(nameof(AsVector<string>.From))!.GetCustomAttributes(typeof(As3PartialStubAttribute), false),
            mark => ((As3PartialStubAttribute)mark).Shape.Contains("2^31", StringComparison.Ordinal));
    }

    // avmplus は疎の格納の配列を密へ戻さない（ArrayObject.cpp:842-936 setLength の isSparse の枝 :919-936 は消すだけ）。このランタイムは 2^31 − 1 以下へ
    // 縮めると穴の配列へ戻すので、穴を密に作る数が大きくなる長さ（avmplus が密の格納を疎にする目安 shouldBeSparse〔:114-120〕: 長さが 32 を
    // 超え、かつ使っている要素の数 + 1 の 4 倍を超える）へ縮める書込みは部分の印で、配列を変えない。
    [Fact]
    public void 長い配列をavmplusが疎にする長さへ縮める書込みは明示的に失敗し配列を変えない()
    {
        var empty = new AsArray();
        empty.SetElement(4294967294d, "x");
        Assert.Throws<AsNotImplementedException>(() => empty.length = 33);   // 33 > 32 かつ 33 > (0 + 1) × 4
        Assert.Equal(4294967295u, empty.length);
        Assert.Equal("x", empty.GetElement(4294967294d));
        empty.length = 32;
        Assert.Equal(32u, empty.length);
        // 使っている要素 10 個: 44 = (10 + 1) × 4 は縮められ、45 は印。
        var filled = new AsArray();
        for (int i = 0; i < 10; i++) filled[i] = i;
        filled.SetElement(4294967294d, "x");
        Assert.Throws<AsNotImplementedException>(() => filled.length = 45);
        filled.length = 44;
        Assert.Equal(44u, filled.length);
        Assert.Equal(9d, filled[9]);
        Assert.Same(U, filled[43]);
    }

    // Language.as:70 の形: `this.skillData[_loc5_[0]] = new SkillData()`（split の文字列の添字。skillData は Vector.<SkillData>(200, true)）。
    [Fact]
    public void Vectorの添字の形の文字列はその添字()
    {
        var skillData = new AsVector<object?>(200, true);
        var skill = new AsObject();
        AsOps.SetIndex(skillData, "12", skill);
        Assert.Same(skill, skillData[12]);
        Assert.Same(skill, AsOps.GetIndex(skillData, "12"));
        Assert.Null(AsOps.GetIndex(skillData, "0"));
        AsOps.Set(AsOps.GetIndex(skillData, "12"), "skill_name", "斬撃");
        Assert.Equal("斬撃", AsOps.Get(skill, "skill_name"));
        // 添字の形で範囲の外は、数の添字と同じ RangeError #1125。
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => AsOps.GetIndex(skillData, "200")).errorID);
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => AsOps.SetIndex(skillData, "4294967294", skill)).errorID);
    }

    [Theory]
    [InlineData("007", 7)]   // 先頭の 0 は添字の形でないが、数値に読めて int32 の整数
    [InlineData("1e1", 10)]
    [InlineData("-0", 0)]
    [InlineData("0x10", 16)]
    [InlineData("3 ", 3)]
    public void 数字か負の符号で始まり数値に読めるint32の整数の文字列はその添字(string key, int index)
    {
        var vector = new AsVector<int>(20);
        AsOps.SetIndex(vector, key, 5);
        Assert.Equal(5, vector[index]);
        Assert.Equal(5d, AsOps.GetIndex(vector, key));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("3000000000")]
    [InlineData("-Infinity")]
    public void 負と小数とint32の外の数値の文字列はRangeError1125(string key)
    {
        var vector = new AsVector<int>(2);
        var read = Assert.Throws<AsRangeError>(() => AsOps.GetIndex(vector, key));
        Assert.Equal((1125, $"Error #1125: The index {key} is out of range 2."), (read.errorID, read.message));
        Assert.Equal(1125, Assert.Throws<AsRangeError>(() => AsOps.SetIndex(vector, key, 1)).errorID);
    }

    [Fact]
    public void 数字でも負の符号でも始まらない文字列は名前()
    {
        var vector = new AsVector<int>(3);
        Assert.Equal(3d, AsOps.GetIndex(vector, "length"));
        Assert.Throws<AsReferenceError>(() => AsOps.GetIndex(vector, " 1"));
        Assert.Throws<AsReferenceError>(() => AsOps.GetIndex(vector, "x1"));
    }
}
