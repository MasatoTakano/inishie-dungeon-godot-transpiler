namespace As3Transpiler.Runtime;

// E4X のフィルター・等価と for-in の列挙（Godot での起動の設計 §4.3）。根拠は avmplus（GitHub adobe/avmplus の master 858d034a）の
// core/MethodEnv.cpp（checkfilter・findproperty）・AvmCore.cpp（equals）・XMLListObject.cpp・E4XNode.cpp・ScriptObject.cpp（行は各注）。
public static partial class AsOps
{
    // ---- E4X のフィルター `x.(式)`。ABC の形（原作 SWF の AccessClass の 16 か所で同じ）:
    //   対象 → checkfilter → new XMLList("") → 対象を hasnext2・nextvalue で回し、要素ごとに pushwith → 述語 → 真なら
    //   `結果[hasnext2 の添字] = 要素`（setproperty。添字はいつも結果の長さ以上なので末尾に足す）→ popscope。
    // predicate は要素（with のスコープの対象）を受け取る。述語の中の `@名前` は FilterAttribute（with のスコープの検索）、ローカルと
    // this はコンパイラーが決めた束縛（生成器が、述語のラムダの外の変数として出す）。
    // checkfilter（MethodEnv.cpp :1511-1518）: XML・XMLList でない値は TypeError #1123（kFilterError）。null・undefined は、エラーの
    // 型の名前を作る toTraits が先に TypeError #1009・#1010 を投げる（core/Toplevel.cpp toTraits :70-110）。型の名前は toTraits の型
    // （数値は、整数の値でも number_itraits = Number。:84-87）。生成物が渡す数値の箱は double（動的な値の中の数値。設計 §4.2）で、
    // ほかの C# の呼出しが int・uint の箱を渡しても同じ名前になるよう、箱を先にそろえる。
    // 回す順（XMLListObject.cpp nextValue・nextNameIndex :869-891）は列の先頭から、XML は自分 1 つ（XMLObject.cpp :1478-1512）。
    // 結果へ足す setproperty（XMLListObject.cpp setUintProperty :238-515）は、要素ならその節をそのまま入れる（:505-508）。要素でない
    // 値は文字列にして XML を作り直す（:360-376）ので未実装。
    [As3PartialStub("要素でない値（テキスト・属性）が述語を満たすフィルター（結果へ足すとき文字列から XML を作り直す）")]
    public static object? Filter(object? source, Func<object?, bool> predicate)
    {
        object target = Receiver(Normalize(source));
        if (target is not (XML or XMLList))
            throw new AsTypeError($"Error #1123: Filter operator not supported on type {AsMembers.TypeName(target.GetType())}.", 1123);
        var result = new XMLList();
        if (target is XML xml) Collect(xml.Node);
        else
        {
            var nodes = ((XMLList)target).Nodes;
            for (int i = 0; i < nodes.Count; i++) Collect(nodes[i]);
        }
        return result;

        void Collect(E4XNode node)
        {
            if (!predicate(node.Xml)) return;
            if (node.Kind != E4XKind.Element) throw new AsNotImplementedException("E4X のフィルターの要素でない値");
            result.Nodes.Add(node);
        }
    }

    // フィルターの述語の中の `@名前`（ABC の getlex = findpropstrict + getproperty。属性の名前を with のスコープ〔要素〕から引く）。
    // findWithProperty（MethodEnv.cpp :1261-1320）は要素の hasMultinameProperty（XMLObject.cpp :1001-1050: 名前の一致する属性があるか）
    // で決める。属性の名前は型の束縛にもグローバルにも無い（Multiname::isBinding・isValidDynamicName は属性を除く）ので、要素に無い
    // 属性は findproperty の :1402-1409「Using filter operator with non existent attribute」で ReferenceError #1065（kUndefinedVarError）。
    // 見つかれば getproperty（XMLObject.cpp getMultinameProperty :470-496）で、名前の一致する属性の列。要素は Filter が渡す XML だけ。
    [As3PartialStub("* の属性の名前")]
    public static object? FilterAttribute(object? item, string name)
    {
        if (name == "*") throw new AsNotImplementedException("E4X のフィルターの @*");
        var attributes = ((XML)item!).Node.Attributes.FindAll(attribute => attribute.Name == name);
        if (attributes.Count == 0) throw new AsReferenceError($"Error #1065: Variable @{name} is not defined.", 1065);
        return new XMLList(attributes);
    }

    // ---- `==` の、片方が XML・XMLList のとき（AvmCore.cpp equals :1324-1337・E4X 11.5.1）。Eq がここへ回す。
    //  - XMLList は _equals（XMLListObject.cpp :717-748）: 空の列と undefined は等しい。XMLList どうしは長さと要素ごと。長さ 1 なら、
    //    その要素と比べる。ほかは等しくない（空の列と null・""・0 は等しくない。null は equals の入口で 0 に置き換わり :1326-1327、
    //    undefined でない）。
    //  - XML どうし（:1378-1396）: 同じ節なら等しい。片方がテキスト・属性で相手が単純な内容なら文字列で比べ、ほかは内容（E4XNode.cpp
    //    _equals :833-927）。
    //  - XML と XML でないオブジェクト: 等しくない（:1397-1408）。
    //  - XML と原始値: XML が単純な内容なら、文字列にして比べる（E4X 11.5.1 の手順 4。:1467-1474。Boolean の数への変換 :1476-1482 より
    //    先。null は "null"・undefined は "undefined"〔:3027-3060〕）。複雑な内容なら、Boolean は数にし、null・undefined は等しくなく、
    //    文字列・数は ToPrimitive（valueOf は自分 → toString。toXMLString の書式は未実装）と比べる（:1484-1492）。
    private static bool E4XEquals(object? left, object? right)
    {
        if (left is XMLList list) return ListEquals(list, right);
        if (right is XMLList other) return ListEquals(other, left);
        if (left is XML x && right is XML y) return XmlEquals(x.Node, y.Node);
        return left is XML xml ? XmlEqualsValue(xml.Node, right) : XmlEqualsValue(((XML)right!).Node, left);
    }

    private static bool ListEquals(XMLList list, object? value)
    {
        var nodes = list.Nodes;
        if (value is AsUndefined && nodes.Count == 0) return true;
        if (value is XMLList other)
        {
            if (nodes.Count != other.Nodes.Count) return false;
            for (int i = 0; i < nodes.Count; i++)
                if (!E4XEquals(nodes[i].Xml, other.Nodes[i].Xml)) return false;
            return true;
        }
        return nodes.Count == 1 && E4XEquals(nodes[0].Xml, value);
    }

    private static bool XmlEquals(E4XNode x, E4XNode y)
    {
        if (ReferenceEquals(x, y)) return true;
        if ((x.Kind != E4XKind.Element && y.HasSimpleContent) || (y.Kind != E4XKind.Element && x.HasSimpleContent))
            return x.ToAsString() == y.ToAsString();
        return x.ContentEquals(y);
    }

    private static bool XmlEqualsValue(E4XNode xml, object? value)
    {
        value = Normalize(value);
        if (!IsPrimitive(value)) return false;
        if (xml.HasSimpleContent) return xml.ToAsString() == ToString(value);
        return value switch
        {
            null or AsUndefined => false,
            bool b => XmlEqualsValue(xml, b ? 1d : 0d),
            _ => Eq(xml.ToAsString(), value),
        };
    }

    // ---- for-in の列挙。原作の for-in は 13 か所で、G3 の経路の 3 か所（AccessClass.as:360・:386・:1206。URLVariables）は trace の出力だけに使う
    // （残りの 10 か所は mx/ の ModuleManager・LocaleSorter・ResourceManagerImpl で、Flex は変換の対象外なので生成物では走らない。設計 §4.3）。avmplus の順は
    // ハッシュ表の格納の順（ScriptObject.cpp nextName・nextNameIndex :848-882）で、名前を足した順ではない。Runtime は足した順にする
    // （Host が決めた値。設計 §4.3。追加の名前の表は消さないので、Dictionary の列挙の順が足した順）。
    // 整数の形の名前は avmplus が整数のキーで持ち、for-in が数を返す（ScriptObject.cpp setAtomProperty :305-324）ので未実装。整数のキーになる
    // のは String::getIntAtom（StringObject.cpp:1438-1478）が受ける名前だけ（IntegerName）。列挙の間に名前を足したときの扱いも確かめていない
    // （C# の Dictionary は列挙の間の変更で例外になるので、名前の写しを回す）。
    [As3PartialStub("Object・URLVariables のほかの値の for-in")]
    [As3PartialStub("整数の形の名前（avmplus は String::getIntAtom の受ける名前を整数のキーで持ち、for-in は数を返す）")]
    [As3PartialStub("列挙の間の名前の追加")]
    public static IEnumerable<object?> ForInKeys(object? value)
    {
        if (value is not (AsObject or URLVariables))
            throw new AsNotImplementedException("Object・URLVariables のほかの値の for-in: " + (value is null or AsUndefined ? ToString(value) : AsMembers.TypeName(value.GetType())));
        var bag = AsMembers.Bag(value);
        string[] names = bag.Keys.ToArray();
        if (Array.Exists(names, IntegerName)) throw new AsNotImplementedException("for-in の整数の形の名前");
        return Enumerate(bag, names);
    }

    private static IEnumerable<object?> Enumerate(Dictionary<string, object?> bag, string[] names)
    {
        foreach (string name in names)
        {
            if (bag.Count != names.Length) throw new AsNotImplementedException("for-in の列挙の間の名前の追加");
            yield return name;
        }
        if (bag.Count != names.Length) throw new AsNotImplementedException("for-in の列挙の間の名前の追加");
    }

    // avmplus String::getIntAtom（StringObject.cpp:1438-1478）: 1〜10 文字の ASCII の数字で、先頭の 0 が無く（"0" だけは受ける）、値が 2^28 未満
    // （ScriptObject.h:162 MAX_INTEGER_MASK = 0xF0000000）。負号・先頭の 0・2^28 以上の名前は文字列のキーのまま。
    private static bool IntegerName(string name)
    {
        if (name.Length is 0 or > 10 || (name.Length > 1 && name[0] == '0')) return false;
        long value = 0;
        foreach (char c in name)
        {
            if (!char.IsAsciiDigit(c)) return false;
            value = value * 10 + (c - '0');
            if (value >= 1 << 28) return false;
        }
        return true;
    }
}
