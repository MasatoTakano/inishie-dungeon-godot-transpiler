using System.Text;

namespace As3Transpiler.Runtime;

// 最上位の組込みの XML・XMLList（E4X の部分集合。Godot での起動の設計 §4.3）。AccessClass だけが使う（受け手は動的な値）。
// 根拠は avmplus（GitHub adobe/avmplus の master 858d034a）の core/XMLClass.cpp・XMLObject.cpp・XMLListObject.cpp・XMLParser16.cpp・
// E4XNode.cpp・AvmCore.cpp・XML.as（行は設計 §4.3 の表）。原作が G3 の経路で通る形だけを実装し、ほかの形は部分の印（未実装の例外）。
//
// 値の模型: 節（E4XNode）は要素・テキスト・属性の 3 種。コメントと処理命令は、XML の既定の設定（ignoreComments・
// ignoreProcessingInstructions。XMLClass.cpp:27。原作は設定を変えない）で節を作らない。CDATA・名前空間は部分の印。XML は節 1 つを
// 包み、XMLList は節の列。avmplus の XMLList が持つ「対象の XML と名前」（targetObject・targetProperty。XMLList への [[Put]] と
// 空の XMLList の _resolveValue が使う）は、その形を部分の印にしたので持たない。節の親も、使う形が無いので持たない。
// C# だけの構造: 節ごとに XML の包みを 1 つだけ作る（avmplus は同じ節に複数の XMLObject を作りうるが、=== は節で比べる〔AvmCore.cpp
// stricteq :1572-1578〕ので、包みを 1 つにすると AsOps.StrictEq の参照の比較が節の比較と同じになる）。
// 宣言のない名前（`xml.mapdata`・`xml.seed = v`）は IAsNamed、添字（`list[i]`）は IAsIndexed で受ける。型が宣言するメソッドは、原作が
// 呼ぶ child・length・toString。メソッドと同じ名前でも、呼出しでない読取り（`xml.length`）と書込み（`xml.child = v`）は IAsNamed へ
// 回る（E4X の [[Get]]・[[Put]] が宣言のメソッドを隠す。AsOps.Dynamic.cs の Named の注）。
[As3Package("")]
public sealed class XML : IAsNamed, IAsIndexed
{
    internal XML(E4XNode node) => Node = node;

    // new XML(値)（XMLClass.cpp construct :47-82）: 引数なし・null・undefined は ToXML("")。XML・XMLList は深い写し（未実装）。ほかは
    // ToXML（:99-191）: core->string で文字列にして読む（E4XParser）。
    [As3PartialStub("XML・XMLList の値からの構築（深い写し）")]
    [As3PartialStub("CDATA・DOCTYPE・名前空間（xmlns・接頭辞）・重複した属性・NUL 文字を含む文字列")]
    [As3PartialStub("XML の構文の誤り（avmplus は TypeError。番号を確かめていない）")]
    public XML(object? value = null)
    {
        if (value is XML or XMLList) throw new AsNotImplementedException("XML・XMLList の値からの XML の構築（深い写し）");
        Node = E4XParser.ToXml(value is null or AsUndefined ? "" : AsOps.ToString(value));
        Node.Wrap(this);
    }

    internal E4XNode Node { get; }

    // XMLObject.cpp AS3_child :1609-1626: 添字の名前はその位置の子、ほかは [[Get]]。
    [As3PartialStub("文字列でない名前・添字・*・@ で始まる名前")]
    public XMLList child(object? propertyName) => new(E4X.ElementsNamed(Node, E4X.ChildName(propertyName)));

    // XML.as:110 `AS3 function length():int { return 1; }`
    public int length() => 1;

    // XMLObject.cpp toString :2444-2477
    [As3PartialStub("複雑な内容（子に要素を持つ要素。toXMLString の書式）")]
    public string toString() => Node.ToAsString();

    // [[Get]]（XMLObject.cpp getMultinameProperty :436-528）: 名前の一致する子の要素の列（孫・テキストは含まない）。
    [As3Hidden, As3PartialStub("添字の形の名前・*（XML の [[Get]]）")]
    public object? GetNamed(string name) => new XMLList(E4X.ElementsNamed(Node, E4X.PropertyName(name)));

    // [[Put]]（XMLObject.cpp setMultinameProperty :530-801）。原作の形は、要素への原始値の代入（AccessClass.as:368・:371-376）。
    [As3Hidden]
    [As3PartialStub("添字の形の名前・*（XML の [[Put]]）")]
    [As3PartialStub("XML・XMLList の値の代入（テキスト・属性 1 つなら文字列、ほかは深い写し: XMLObject.cpp:554-579）")]
    [As3PartialStub("ASCII でない文字を含む名前（AvmCore::isXMLName の文字の表）")]
    public void SetNamed(string name, object? value)
    {
        E4X.PropertyName(name);                                  // :538-548（添字の名前は TypeError）
        if (Node.Kind != E4XKind.Element) return;                // :550-552（テキスト・属性は何もしない）
        if (value is XML or XMLList) throw new AsNotImplementedException("XML・XMLList の値の XML への代入（テキスト・属性 1 つなら文字列、ほかは深い写し）");
        string text = AsOps.ToString(value);                     // :554-586（XML・XMLList でない値は core->string）
        if (!E4X.IsXmlName(name)) return;                        // :676-683
        // :688-721: 名前の一致する子の要素のうち、最初（添字の最小）を残し、ほかを消す。
        var children = Node.Children;
        int found = -1;
        for (int k = children.Count - 1; k >= 0; k--)
        {
            if (children[k].Kind != E4XKind.Element || children[k].Name != name) continue;
            if (found != -1) children.RemoveAt(found);
            found = k;
        }
        // :723-746: 無ければ末尾に要素を足す。
        if (found == -1)
        {
            found = children.Count;
            children.Add(E4XNode.Element(name));
        }
        // :748-783: 子を消し、空でない文字列ならテキストの子にする（E4XNode.cpp _replace :1010-1075 の文字列の枝）。
        var target = children[found];
        target.Children.Clear();
        if (text.Length != 0) target.Children.Add(E4XNode.Text(text));
    }

    // callProperty（XMLObject.cpp:402-425）: プロトタイプが先（XML.as:162 prototype.valueOf = Object.prototype.valueOf: 自分）。
    // AsOps.Call は、型が宣言したメソッド（child・length・toString）を先に呼ぶので、ここへ来るのは宣言の無い名前だけ。
    [As3Hidden, As3PartialStub("valueOf のほかの宣言のない名前の呼出し（プロトタイプの関数・単純な内容の文字列のメソッド）")]
    public object? CallNamed(string name, object?[] arguments) =>
        name == "valueOf" ? this : throw new AsNotImplementedException("XML の宣言のない名前の呼出し: " + name);

    [As3Hidden, As3Stub("XML の添字の読取り")]
    public object? GetIndex(object? key) => throw new AsNotImplementedException("XML の添字の読取り");

    [As3Hidden, As3Stub("XML の添字への代入")]
    public void SetIndex(object? key, object? value) => throw new AsNotImplementedException("XML の添字への代入");
}

[As3Package("")]
public sealed class XMLList : IAsNamed, IAsIndexed
{
    internal XMLList() : this(new List<E4XNode>()) { }
    internal XMLList(List<E4XNode> nodes) => Nodes = nodes;

    internal List<E4XNode> Nodes { get; }

    // XMLListObject.cpp AS3_child :940-957: 要素ごとの child を順に連ねる。
    [As3PartialStub("文字列でない名前・添字・*・@ で始まる名前")]
    public XMLList child(object? propertyName)
    {
        string name = E4X.ChildName(propertyName);
        var result = new List<E4XNode>();
        foreach (var node in Nodes) result.AddRange(E4X.ElementsNamed(node, name));
        return new XMLList(result);
    }

    // XMLListObject.cpp AS3_length :1104-1107
    public int length() => Nodes.Count;

    // XMLListObject.cpp toString :1220-1249: 単純な内容（hasSimpleContent :1080-1102: 空・単純な内容の節 1 つ・要素を含まない列）なら、
    // 節の文字列を連ねる。
    [As3PartialStub("複雑な内容（要素を 2 つ以上含む列・子に要素を持つ要素 1 つ。toXMLString の書式）")]
    public string toString()
    {
        bool simple = Nodes.Count == 1 ? Nodes[0].HasSimpleContent : Nodes.TrueForAll(node => node.Kind != E4XKind.Element);
        if (!simple) throw new AsNotImplementedException("複雑な内容の XMLList の文字列化（toXMLString の書式）");
        var text = new StringBuilder();
        foreach (var node in Nodes) text.Append(node.ToAsString());
        return text.ToString();
    }

    // [[Get]]（XMLListObject.cpp getMultinameProperty :68-114）: 要素ごとの [[Get]] を順に連ねる。
    [As3Hidden, As3PartialStub("添字の形の名前・*（XMLList の [[Get]]）")]
    public object? GetNamed(string name)
    {
        name = E4X.PropertyName(name);
        var result = new List<E4XNode>();
        foreach (var node in Nodes) result.AddRange(E4X.ElementsNamed(node, name));
        return new XMLList(result);
    }

    [As3Hidden, As3Stub("XMLList の宣言のない名前への代入（E4X の [[Put]]。対象の XML と名前を持たない）")]
    public void SetNamed(string name, object? value) => throw new AsNotImplementedException("XMLList の宣言のない名前への代入: " + name);

    // callProperty（XMLListObject.cpp:43-66）: プロトタイプが先（XML.as:446 prototype.valueOf = Object.prototype.valueOf: 自分）。
    [As3Hidden, As3PartialStub("valueOf のほかの宣言のない名前の呼出し（プロトタイプの関数・長さ 1 の列の要素の呼出し）")]
    public object? CallNamed(string name, object?[] arguments) =>
        name == "valueOf" ? this : throw new AsNotImplementedException("XMLList の宣言のない名前の呼出し: " + name);

    // getUintProperty（XMLListObject.cpp:226-236）: 長さより小さい添字はその節の XML、ほかは undefined。0 以上の整数の数の添字だけを受ける。
    // 整数の atom の添字は getUintProperty へ行き（Interpreter.cpp:2246-2250 の getproperty の IS_INTEGER の枝・jit-calls.h:868-883 の
    // getprop_index）、整数の値の double は名前の経路を通るが、XMLListObject.cpp:72-79 の parseIndex で同じ getUintProperty になる。
    [As3Hidden, As3PartialStub("0 以上の整数の数のほかの添字（E4X の名前の [[Get]]）")]
    public object? GetIndex(object? key)
    {
        if (AsOps.TryNumber(key, out double index) && index >= 0 && index < uint.MaxValue && index == Math.Floor(index))
            return index < Nodes.Count ? Nodes[(int)index].Xml : AsUndefined.Value;
        throw new AsNotImplementedException("XMLList の添字の読取り（0 以上の整数の数のほかの添字）");
    }

    [As3Hidden, As3Stub("XMLList の添字への代入")]
    public void SetIndex(object? key, object? value) => throw new AsNotImplementedException("XMLList の添字への代入");
}

internal enum E4XKind { Element, Text, Attribute }

// E4X の節（avmplus の E4XNode の要素・テキスト・属性）。名前は名前空間を持たない（名前空間の形は部分の印）。
internal sealed class E4XNode
{
    private XML? _xml;

    private E4XNode(E4XKind kind, string? name, string? value)
    {
        Kind = kind;
        Name = name;
        Value = value;
    }

    public static E4XNode Element(string name) => new(E4XKind.Element, name, null);
    public static E4XNode Text(string value) => new(E4XKind.Text, null, value);
    public static E4XNode Attribute(string name, string value) => new(E4XKind.Attribute, name, value);

    public E4XKind Kind { get; }
    public string? Name { get; }
    public string? Value { get; }
    public List<E4XNode> Attributes { get; } = new();
    public List<E4XNode> Children { get; } = new();

    // この節の XML（節ごとに 1 つ）。
    public XML Xml => _xml ??= new XML(this);
    public void Wrap(XML xml) => _xml = xml;

    // E4XNode.cpp hasSimpleContent :1124-1141（コメント・処理命令の節は無い）。
    public bool HasSimpleContent => Children.TrueForAll(child => child.Kind != E4XKind.Element);

    // XMLObject.cpp toString :2444-2477: テキスト・属性は値、単純な内容の要素は子（テキストだけ）の値を連ねる。
    public string ToAsString()
    {
        if (Kind != E4XKind.Element) return Value!;
        if (!HasSimpleContent) throw new AsNotImplementedException("複雑な内容の XML の文字列化（toXMLString の書式）");
        var text = new StringBuilder();
        foreach (var child in Children) text.Append(child.Value);
        return text.ToString();
    }

    // E4XNode.cpp _equals :833-927: 種類・名前・属性の数・子の数・値が同じで、属性は順によらず対になり、子は順に等しい。
    public bool ContentEquals(E4XNode other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (Kind != other.Kind || Name != other.Name || Value != other.Value || Attributes.Count != other.Attributes.Count || Children.Count != other.Children.Count)
            return false;
        foreach (var attribute in Attributes)
            if (!other.Attributes.Exists(attribute.ContentEquals)) return false;
        for (int i = 0; i < Children.Count; i++)
            if (!Children[i].ContentEquals(other.Children[i])) return false;
        return true;
    }
}

// 名前の扱い（XML・XMLList の共通）。
internal static class E4X
{
    // 子の要素のうち、名前の一致するもの（XMLObject.cpp getMultinameProperty :507-527。テキストは名前を持たないので一致しない）。
    public static List<E4XNode> ElementsNamed(E4XNode parent, string name) =>
        parent.Children.FindAll(child => child.Kind == E4XKind.Element && child.Name == name);

    // [[Get]]・[[Put]] の名前（生成物の静的な名前）。添字の名前（XMLObject.cpp:448-464・:538-548）と * （どの名前とも一致）は未実装。
    public static string PropertyName(string name)
    {
        if (name == "*" || ParseIndex(name)) throw new AsNotImplementedException("E4X の添字の形の名前・* の読み書き: " + name);
        return name;
    }

    // child の引数（XMLObject.cpp AS3_child :1609-1626 の core->string(P)->parseIndex と、getAtomProperty の ToXMLName）。原作は文字列だけ。
    public static string ChildName(object? propertyName)
    {
        if (propertyName is not string name) throw new AsNotImplementedException("E4X の child の文字列でない名前");
        if (name.StartsWith('@')) throw new AsNotImplementedException("E4X の child の属性の名前: " + name);
        return PropertyName(name);
    }

    // String::parseIndex（StringObject.cpp:1388-1430）: 1〜10 桁の数字で、先頭の 0 は "0" だけ、2^32−1 未満。
    public static bool ParseIndex(string text)
    {
        if (text.Length is 0 or > 10 || (text.Length > 1 && text[0] == '0')) return false;
        long value = 0;
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c)) return false;
            value = value * 10 + (c - '0');
        }
        return value < uint.MaxValue;
    }

    // AvmCore::isXMLName（AvmCore.cpp:3478-3511）の ASCII の範囲: 先頭は文字か _、続きは文字・数字・.・-・_。ASCII でない文字は
    // 文字の表（isLetter・isDigit・isCombiningChar・isExtender :3306-3476）を移していないので未実装。
    public static bool IsXmlName(string name)
    {
        if (!name.All(char.IsAscii)) throw new AsNotImplementedException("ASCII でない文字を含む XML の名前の判定: " + name);
        if (name.Length == 0 || !(char.IsAsciiLetter(name[0]) || name[0] == '_')) return false;
        return name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
    }
}

// XML の文字列の読取り。XMLParser16.cpp の getNext（:47-288）・unescape（:290-397）・_condenseWhitespace（:33-45）と、XMLObject.cpp の
// 構築（:81-365）を、XML の既定の設定（空白を無視・コメントと処理命令を捨てる。XMLClass.cpp:27）で移した。最上位の節は
// XMLClass::ToXML（:130-190）。
internal static class E4XParser
{
    public static E4XNode ToXml(string source)
    {
        // XMLParser16.cpp:413-429: NUL 文字で切る扱いは、互換の版（bugzilla526662）で変わる。
        if (source.Contains('\0')) throw new AsNotImplementedException("NUL 文字を含む文字列からの XML の構築");
        // XMLObject.cpp:121-137: 既定の名前空間で包んだ <parent> の子として読む。
        var top = E4XNode.Element("parent");
        var open = new Stack<E4XNode>();
        int pos = 0;
        while (true)
        {
            SkipSpaces(source, ref pos);                                    // getNext :61-65
            if (pos >= source.Length) break;
            var parent = open.Count == 0 ? top : open.Peek();
            if (source[pos] != '<')
            {
                // :72-87: 次の < までのテキスト。実体を戻してから前後の空白を削る。
                int end = source.IndexOf('<', pos + 1);
                if (end < 0) end = source.Length;
                parent.Children.Add(E4XNode.Text(Condense(Unescape(source, pos, end))));
                pos = end;
                continue;
            }
            if (Matches(source, pos, "<?xml ", ignoreCase: true))             // :91-104（XML 宣言。XMLObject.cpp:150-155 で捨てる）
            {
                pos = After(source, pos + 6, "?>");
                continue;
            }
            if (Matches(source, pos, "<!DOCTYP", ignoreCase: true)) throw new AsNotImplementedException("DOCTYPE を含む XML"); // :107（8 文字）
            if (Matches(source, pos, "<![CDATA[", ignoreCase: true)) throw new AsNotImplementedException("CDATA を含む XML");  // :135
            if (Matches(source, pos, "<?", ignoreCase: false))               // :151-165（処理命令。XMLObject.cpp:272-295 で捨てる）
            {
                pos = After(source, pos + 2, "?>");
                continue;
            }
            pos++;
            if (Matches(source, pos, "!--", ignoreCase: false))              // :171-185（コメント。XMLObject.cpp:236-243 で捨てる）
            {
                pos = After(source, pos + 3, "-->");
                continue;
            }
            var (name, attributes, empty) = ReadTag(source, ref pos);
            if (name[0] == '/')
            {
                // XMLObject.cpp:160-196: 閉じタグは開いている要素の名前と一致する。最上位（<parent>）の閉じタグは誤り。
                if (open.Count == 0 || name[1..] != open.Peek().Name) throw Malformed();
                open.Pop();
                continue;
            }
            var element = NewElement(name, attributes);                     // XMLObject.cpp:197-226
            parent.Children.Add(element);
            if (!empty) open.Push(element);
        }
        if (open.Count != 0) throw Malformed();                             // XMLObject.cpp:353-362
        // XMLClass.cpp:139-188: 子が 0 なら空のテキスト、1 ならその子、2 以上なら空白だけのテキストを除いた要素 1 つ。
        if (top.Children.Count == 0) return E4XNode.Text("");
        if (top.Children.Count == 1) return top.Children[0];
        E4XNode? valid = null;
        foreach (var node in top.Children)
        {
            if (node.Kind == E4XKind.Element)
            {
                if (valid != null) throw Malformed();
                valid = node;
            }
            else if (!node.Value!.All(IsSpace)) throw Malformed();
        }
        return valid ?? throw Malformed();
    }

    // 要素の名前と属性（E4XNode.cpp CopyAttributesAndNamespaces :526-619）。名前空間の宣言（xmlns・xmlns:接頭辞）と接頭辞は未実装。
    private static E4XNode NewElement(string name, List<(string Name, string Value)> attributes)
    {
        if (name.Contains(':')) throw new AsNotImplementedException("名前空間の接頭辞を持つ XML の要素の名前: " + name);
        var element = E4XNode.Element(name);
        foreach (var (attributeName, value) in attributes)
        {
            if (string.Equals(attributeName, "xmlns", StringComparison.OrdinalIgnoreCase) || attributeName.Contains(':'))
                throw new AsNotImplementedException("XML の名前空間の宣言・接頭辞を持つ属性: " + attributeName);
            // :604-613: 重複した属性は TypeError（kXMLDuplicateAttribute。番号を確かめていない）。
            if (element.Attributes.Exists(known => known.Name == attributeName))
                throw new AsNotImplementedException("XML の重複した属性: " + attributeName);
            element.Attributes.Add(E4XNode.Attribute(attributeName, value));
        }
        return element;
    }

    // XMLParser16.cpp:188-287: タグの名前（> か空白か /> まで）と属性（名前・= の前後の空白・" か ' で囲んだ値）。
    private static (string Name, List<(string Name, string Value)> Attributes, bool Empty) ReadTag(string s, ref int pos)
    {
        int start = pos;
        while (pos < s.Length)
        {
            char ch = s[pos];
            if (ch == '>' || IsSpace(ch) || (ch == '/' && pos < s.Length - 1 && s[pos + 1] == '>')) break;
            pos++;
        }
        if (pos >= s.Length || pos == start) throw Malformed();
        string name = Unescape(s, start, pos);
        var attributes = new List<(string, string)>();
        bool empty = false;
        char c;
        while (true)
        {
            SkipSpaces(s, ref pos);
            if (pos >= s.Length) throw Malformed();
            c = s[pos];
            if (c == '>') break;
            if (c == '/' && pos < s.Length - 1 && s[pos + 1] == '>')
            {
                empty = true;
                c = s[++pos];
                break;
            }
            start = pos;
            while (!IsSpace(c) && c != '=' && c != '>')
            {
                if (++pos >= s.Length) throw Malformed();
                c = s[pos];
            }
            if (start == pos) throw Malformed();
            string attributeName = Unescape(s, start, pos);
            SkipSpaces(s, ref pos);
            if (pos >= s.Length || s[pos++] != '=') throw Malformed();
            SkipSpaces(s, ref pos);
            if (pos >= s.Length) throw Malformed();
            char delimiter = s[pos++];
            if (delimiter is not ('"' or '\'')) throw Malformed();
            start = pos;
            c = '\0';
            while (c != delimiter)
            {
                if (pos >= s.Length || c == '<') throw Malformed();       // :266-274（値の中の < は誤り）
                c = s[pos++];
            }
            attributes.Add((attributeName, Unescape(s, start, pos - 1)));
        }
        if (c == '>') pos++;
        return (name, attributes, empty);
    }

    // XMLParser16.cpp unescape :290-397。実体の表は amp・quot・apos・lt・gt・nbsp（:440）、数値参照は 10 進と小文字の x の 16 進で
    // 0xFFFF まで。戻せない参照（表に無い名前・空の名前・セミコロンの無い &・範囲の外）は、そのまま残す。
    private static string Unescape(string s, int start, int last)
    {
        if (start == last) return "";
        int bgn = s.IndexOf('&', start, last - start);
        if (bgn < 0) return s[start..last];
        var dest = new StringBuilder();
        int end = start;
        while (bgn >= start && bgn < last)
        {
            int ampBgn = bgn;
            int ampEnd = s.IndexOf(';', ++bgn, last - bgn);
            if (ampEnd < 0) break;
            dest.Append(s, end, bgn - 1 - end);
            end = ampEnd;
            int len = end - bgn;
            bool ok = true;
            if (len >= 2)
            {
                int ch = s[bgn];
                if (ch == '#')
                {
                    ch = s[++bgn];
                    len--;
                    int radix = 10;
                    if (len >= 2 && ch == 'x')
                    {
                        radix = 16;
                        bgn++;
                        len--;
                    }
                    int value = 0;
                    while (len-- > 0 && ok)
                    {
                        ch = s[bgn++];
                        if (ch is >= 'A' and <= 'F') ch -= 7;
                        else if (ch is >= 'a' and <= 'f') ch -= 'a' - 'A' + 7;
                        ch -= '0';
                        if (ch >= 0 && ch < radix) value = value * radix + ch;
                        else ok = false;
                        if (value > 0xFFFF) ok = false;
                    }
                    if (ok)
                    {
                        dest.Append((char)value);
                        bgn = ++end;
                    }
                }
                else if (len <= 4)
                {
                    char? entity = s.Substring(bgn, end - bgn) switch
                    {
                        "amp" => '&', "quot" => '"', "apos" => '\'', "lt" => '<', "gt" => '>', "nbsp" => '\u00A0', _ => null,
                    };
                    if (entity is { } replacement)
                    {
                        dest.Append(replacement);
                        bgn = ++end;
                    }
                    else ok = false;
                }
                else ok = false;
            }
            else ok = false;
            if (!ok)
            {
                bgn = end + 1;
                if (ampBgn < end) dest.Append(s, ampBgn, end - ampBgn);
            }
            bgn = bgn < last ? s.IndexOf('&', bgn, last - bgn) : -1;
        }
        if (end < last) dest.Append(s, end, last - end);
        return dest.ToString();
    }

    // _condenseWhitespace（XMLParser16.cpp:33-45）: 前後の空白を削る。
    private static string Condense(string text)
    {
        int start = 0;
        while (start < text.Length && IsSpace(text[start])) start++;
        int end = text.Length - 1;
        while (end > start && IsSpace(text[end])) end--;
        return text[start..(end + 1)];
    }

    // String::isSpace（StringObject.h:617-628）: 空白・タブ・LF・CR。
    private static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r';

    private static void SkipSpaces(string s, ref int pos)
    {
        while (pos < s.Length && IsSpace(s[pos])) pos++;
    }

    private static bool Matches(string s, int pos, string literal, bool ignoreCase) =>
        pos + literal.Length <= s.Length
        && string.Compare(s, pos, literal, 0, literal.Length, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) == 0;

    // 終わりの印の後の位置。無ければ誤り（XML 宣言・処理命令・コメントの終わりが無い）。
    private static int After(string s, int from, string terminator)
    {
        int end = s.IndexOf(terminator, from, StringComparison.Ordinal);
        return end < 0 ? throw Malformed() : end + terminator.Length;
    }

    private static AsNotImplementedException Malformed() => new("XML の構文の誤り（avmplus は TypeError。番号を確かめていない）");
}
