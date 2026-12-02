using System.Text.RegularExpressions;
using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// E4X の部分集合（Godot での起動の設計 §4.3。Runtime/Xml.cs・Core/AsOps.E4X.cs）と for-in（AsOps.ForInKeys）。
// 期待値は avmplus（GitHub adobe/avmplus の master 858d034a）の行（設計 §4.3 の表）と、原作の data/*.xml を原作の式
// （Main.accessEnd・AccessClass の newFirstLCFunc・loaderComp_mapload）で読んだ値。data の値は、ファイルの文字列を正規表現で
// 切り出して前後の空白（空白・タブ・LF・CR）を削り、実体を戻した別の計算と比べる。
public sealed class E4XTests
{
    private static XML Parse(string text) => new(text);
    private static string Text(object? value) => AsOps.CoerceString(value)!;
    private static double Length(object? list) => (double)AsOps.Call(list, "length")!;
    private static object? At(object? list, double index) => AsOps.GetIndex(list, index);

    // ---- 1. new XML(文字列)（XMLClass.cpp:47-82・:99-191、XMLObject.cpp:81-365、XMLParser16.cpp:47-397）
    [Fact]
    public void 構築はXML宣言とコメントと処理命令を捨て空白だけのテキストを作らずテキストの前後の空白を削る()
    {
        var xml = Parse("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!-- 頭 -->\n<data>\n  <a>  x\n y  </a>\n  <?pi z?>\n  <b>\t\r\n</b>\n"
            + "  <c>　x\f</c>\n  <d> p <!-- 間 --> q </d>\n</data>\n<!-- 尾 -->\n");
        // 中の改行は残す。前後の空白は空白・タブ・LF・CR だけ（String::isSpace。StringObject.h:617-628）で、全角空白・改ページは残す。
        Assert.Equal("x\n y", Text(AsOps.Get(xml, "a")));
        Assert.Equal(1d, Length(AsOps.Get(xml, "b")));
        Assert.Equal("", Text(AsOps.Get(xml, "b")));
        Assert.Equal("　x\f", Text(AsOps.Get(xml, "c")));
        // コメントで分かれたテキストは 2 つの節で、それぞれの前後を削る（_condenseWhitespace は節ごと）。
        Assert.Equal("pq", Text(AsOps.Get(xml, "d")));
        Assert.Equal(1, xml.length());
    }

    [Fact]
    public void 構築は実体と数値参照を戻し戻せない参照はそのまま残す()
    {
        // 実体の表は amp・quot・apos・lt・gt・nbsp（XMLParser16.cpp:440）。数値参照は10進と小文字の x の16進（:322-357）。
        Assert.Equal("&\"'<>\u00A0ABJ", Parse("<a>&amp;&quot;&apos;&lt;&gt;&nbsp;&#65;&#x42;&#x4a;</a>").toString());
        // 大文字の X・0xFFFF を超える値・表に無い名前・空の名前・セミコロンの無い & は、そのまま（:379-386・:310-312）。
        Assert.Equal("&#X43;", Parse("<a>&#X43;</a>").toString());
        Assert.Equal("&#65536;", Parse("<a>&#65536;</a>").toString());
        Assert.Equal("&foo;", Parse("<a>&foo;</a>").toString());
        Assert.Equal("&;", Parse("<a>&;</a>").toString());
        Assert.Equal("x &amp y", Parse("<a>x &amp y</a>").toString());
        // 参照を戻した後で前後の空白を削る。
        Assert.Equal("z", Parse("<a>&#32;z&#10;</a>").toString());
    }

    [Fact]
    public void 属性は引用符の種類と等号の前後の空白を受け値の前後の空白を削らない()
    {
        var item = Parse("<a v='&lt;1&gt;' w = \"  sp  \" n=\"\"/>");
        Assert.Equal("<1>", Text(AsOps.FilterAttribute(item, "v")));
        Assert.Equal("  sp  ", Text(AsOps.FilterAttribute(item, "w")));
        Assert.Equal("", Text(AsOps.FilterAttribute(item, "n")));
    }

    [Fact]
    public void 空の文字列とnullとundefinedは空のテキストで単独のテキストはテキストのXML()
    {
        // construct（XMLClass.cpp:67-70）: 引数なし・null・undefined は ToXML("")。子が 0 なら空のテキスト（:139-142）。
        foreach (object? value in new object?[] { "", "  \n ", null, AsUndefined.Value })
        {
            var xml = new XML(value);
            Assert.Equal(("", 1), (xml.toString(), xml.length()));
            Assert.Equal(0d, Length(AsOps.Get(xml, "a")));
        }
        Assert.Equal("", new XML().toString());
        // 子が 1 つならその子（:146-150）。文字列でない値は core->string で文字列にしてから読む（:134）。
        Assert.Equal("abc", Parse("  abc  ").toString());
        Assert.Equal("5", new XML(5d).toString());
        // 子が 2 つ以上: 空白だけのテキストを除いて要素がちょうど 1 つならその要素（:152-188。&#32; は空白を飛ばした後に戻るので節になる）。
        Assert.Equal("v", Text(AsOps.Get(Parse("&#32;<r><a>v</a></r>"), "a")));
    }

    [Fact]
    public void 経路の外の構築の形は未実装の印()
    {
        foreach (string text in new[]
        {
            "<a><![CDATA[x]]></a>", "<!DOCTYPE a><a/>", "<a xmlns='u'/>", "<a XMLNS:p='u'/>", "<p:a/>", "<a p:b='1'/>", "<a b='1' b='2'/>", "<a>\0</a>",
            // 構文の誤り（avmplus は TypeError。番号を確かめていない）。
            "<a>", "<a></b>", "<a/><b/>", "abc<a/>", "</a>", "<a b=1/>", "<a", "<a b/>", "<?xml version='1.0'", "<!-- x", "<?pi",
        })
            Assert.Throws<AsNotImplementedException>(() => new XML(text));
        Assert.Throws<AsNotImplementedException>(() => new XML(Parse("<a/>")));
        Assert.Throws<AsNotImplementedException>(() => new XML(AsOps.Get(Parse("<r><a/></r>"), "a")));
    }

    // ---- 2. 子の [[Get]]（XMLObject.cpp:436-528・XMLListObject.cpp:68-114。Toplevel.cpp getproperty :627-634 で宣言のメソッドを隠す）
    [Fact]
    public void 子の読取りは名前の一致する子の要素の列で孫とテキストを含まない()
    {
        var xml = Parse("<r><a>1</a><b><a>nested</a></b>text<a>2</a><length>L</length><child>C</child></r>");
        var list = AsOps.Get(xml, "a");
        Assert.IsType<XMLList>(list);
        Assert.Equal(2d, Length(list));
        Assert.Equal(("1", "2"), (Text(At(list, 0)), Text(At(list, 1))));
        Assert.Equal(0d, Length(AsOps.Get(xml, "missing")));
        // 宣言のメソッドと同じ名前の読取りは子の要素（メソッドクロージャではない）。
        Assert.Equal("L", Text(AsOps.Get(xml, "length")));
        Assert.Equal("C", Text(AsOps.Get(xml, "child")));
        // XMLList の読取りは、要素ごとの読取りを順に連ねる。
        Assert.Equal("nested", Text(AsOps.Get(AsOps.Get(xml, "b"), "a")));
        Assert.Equal(0d, Length(AsOps.Get(list, "x")));
        // 同じ節の XML は 1 つ（=== は節で比べる: AvmCore.cpp stricteq :1572-1578）。
        Assert.Same(At(list, 0), At(AsOps.Get(xml, "a"), 0));
        Assert.True(AsOps.StrictEq(At(list, 1), At(AsOps.Get(xml, "a"), 1)));
        // テキストの XML には子が無い。
        Assert.Equal(0d, Length(AsOps.Get(Parse("abc"), "a")));
    }

    [Fact]
    public void 経路の外の読取りの形は未実装の印()
    {
        var xml = Parse("<r><a/></r>");
        foreach (object? receiver in new object?[] { xml, AsOps.Get(xml, "a") })
        {
            Assert.Throws<AsNotImplementedException>(() => AsOps.Get(receiver, "0"));
            Assert.Throws<AsNotImplementedException>(() => AsOps.Get(receiver, "*"));
        }
    }

    // ---- 3. [[Put]]（XMLObject.cpp:530-801。E4XNode.cpp:1010-1075 _replace）
    [Fact]
    public void 代入は無い名前なら要素を足しあれば最初の要素の中身を置き換え同じ名前のほかの要素を消す()
    {
        var xml = Parse("<r><a>1</a><b/><a>2</a><c><d>x</d></c></r>");
        Assert.Equal("x", AsOps.Set(xml, "a", "x"));
        Assert.Equal(1d, Length(AsOps.Get(xml, "a")));
        Assert.Equal("x", Text(AsOps.Get(xml, "a")));
        // 値は core->string（数は AS3 の文字列、null・undefined・Boolean も文字列）。
        AsOps.Set(xml, "seed", 12345d);
        AsOps.Set(xml, "half", 0.5);
        AsOps.Set(xml, "n", null);
        AsOps.Set(xml, "u", AsUndefined.Value);
        AsOps.Set(xml, "t", true);
        Assert.Equal(("12345", "0.5", "null", "undefined", "true"),
            (Text(AsOps.Get(xml, "seed")), Text(AsOps.Get(xml, "half")), Text(AsOps.Get(xml, "n")), Text(AsOps.Get(xml, "u")), Text(AsOps.Get(xml, "t"))));
        Assert.Equal(12345, AsOps.ToInt32(AsOps.Get(xml, "seed")));
        // 子の要素を持つ要素も、子を消してテキストにする。空の文字列なら子を持たない（:776-783）。
        AsOps.Set(xml, "c", "y");
        Assert.Equal(("y", 0d), (Text(AsOps.Get(xml, "c")), Length(AsOps.Get(AsOps.Get(xml, "c"), "d"))));
        AsOps.Set(xml, "b", "");
        Assert.Equal((1d, ""), (Length(AsOps.Get(xml, "b")), Text(AsOps.Get(xml, "b"))));
        // 2 回目の代入は同じ要素を置き換える。
        AsOps.Set(xml, "seed", 7d);
        Assert.Equal((1d, "7"), (Length(AsOps.Get(xml, "seed")), Text(AsOps.Get(xml, "seed"))));
    }

    [Fact]
    public void XMLの名前でない名前とテキストへの代入は何もしない()
    {
        var xml = Parse("<r/>");
        // AvmCore::isXMLName（AvmCore.cpp:3478-3511）: 先頭は文字か _、続きは文字・数字・. ・- ・_。
        AsOps.Set(xml, "1a", "v");
        AsOps.Set(xml, "a b", "v");
        Assert.Equal(0d, Length(AsOps.Get(xml, "1a")));
        Assert.Equal(0d, Length(AsOps.Get(xml, "a b")));
        AsOps.Set(xml, "_a-b.c9", "v");
        Assert.Equal("v", Text(AsOps.Get(xml, "_a-b.c9")));
        // 受け手が要素でなければ何もしない（XMLObject.cpp:550-552。値の形を見る前）。
        var text = Parse("abc");
        AsOps.Set(text, "a", "v");
        AsOps.Set(text, "a", Parse("<z/>"));
        Assert.Equal(("abc", 0d), (text.toString(), Length(AsOps.Get(text, "a"))));
    }

    [Fact]
    public void 経路の外の代入の形は未実装の印()
    {
        var xml = Parse("<r><a/></r>");
        Assert.Throws<AsNotImplementedException>(() => AsOps.Set(xml, "a", Parse("<z/>")));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Set(xml, "a", AsOps.Get(xml, "a")));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Set(xml, "0", "v"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Set(xml, "*", "v"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Set(xml, "名前", "v"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Set(AsOps.Get(xml, "a"), "c", "v"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.SetIndex(AsOps.Get(xml, "a"), 0d, "v"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.SetIndex(xml, 0d, "v"));
    }

    // ---- 4. child・length・添字（XMLObject.cpp:1609-1626・XML.as:110・XMLListObject.cpp:940-957・:1104-1107・:226-236）
    [Fact]
    public void childとlengthと添字()
    {
        var xml = Parse("<r><e>A</e><e>B</e><f/></r>");
        // 呼出しは宣言のメソッド（core/instr.cpp callprop_b :28-29）。
        var es = AsOps.Call(xml, "child", "e");
        Assert.IsType<XMLList>(es);
        Assert.Equal(2d, Length(es));
        Assert.Equal(1d, AsOps.Call(xml, "length"));
        Assert.Equal(1, Parse("abc").length());
        Assert.Equal("B", Text(At(es, 1)));
        Assert.Same(At(AsOps.Get(xml, "e"), 1), At(es, 1));
        Assert.Same(AsUndefined.Value, At(es, 2));
        Assert.Equal("A", Text(At(es, -0d)));
        Assert.Equal(0d, Length(AsOps.Call(xml, "child", "missing")));
        // XMLList の child は、要素ごとの child を順に連ねる。
        var rs = AsOps.Get(Parse("<w><r><e>1</e></r><r/><r><e>2</e><e>3</e></r></w>"), "r");
        Assert.Equal(3d, Length(AsOps.Call(rs, "child", "e")));
        Assert.Equal("3", Text(At(AsOps.Call(rs, "child", "e"), 2)));
        Assert.Equal(3d, Length(rs));
    }

    [Fact]
    public void 経路の外のchildと添字の形は未実装の印()
    {
        var xml = Parse("<r><e/></r>");
        foreach (object? receiver in new object?[] { xml, AsOps.Get(xml, "e") })
            foreach (object? name in new object?[] { 0d, "0", "*", "@e", null })
                Assert.Throws<AsNotImplementedException>(() => AsOps.Call(receiver, "child", name));
        var es = AsOps.Get(xml, "e");
        foreach (object? key in new object?[] { 0.5, -1d, "0", "e", null })
            Assert.Throws<AsNotImplementedException>(() => AsOps.GetIndex(es, key));
        Assert.Throws<AsNotImplementedException>(() => AsOps.GetIndex(xml, 0d));
    }

    // ---- 5. フィルター（AccessClass の p-code の形・MethodEnv.cpp checkfilter :1511-1518・findWithProperty :1261-1320・
    // findproperty :1402-1409・XMLObject.cpp hasMultinameProperty :1001-1050・XMLListObject.cpp setUintProperty :238-515）
    [Fact]
    public void フィルターは述語を満たす要素の節をそのまま順に集める()
    {
        var xml = Parse("<d><m map_no = \"1\" ene='A'>one</m><m map_no=\"2\" ene='N'>two</m><m map_no='2' ene='M'>two2</m><n/></d>");
        var ms = AsOps.Get(xml, "m");
        var result = AsOps.Filter(ms, e => AsOps.Eq(AsOps.FilterAttribute(e, "map_no"), 2d));
        Assert.IsType<XMLList>(result);
        Assert.Equal(2d, Length(result));
        Assert.Same(At(ms, 1), At(result, 0));
        Assert.Same(At(ms, 2), At(result, 1));
        var both = AsOps.Filter(ms, e => AsOps.Eq(AsOps.FilterAttribute(e, "map_no"), 2d) && AsOps.Eq(AsOps.FilterAttribute(e, "ene"), "M"));
        Assert.Equal("two2", Text(both));
        // 一致が無ければ空の列（文字列は ""）。
        Assert.Equal("", Text(AsOps.Filter(ms, e => AsOps.Eq(AsOps.FilterAttribute(e, "map_no"), 31d))));
        // 文字列との比較。
        Assert.Equal("one", Text(AsOps.Filter(ms, e => AsOps.Eq(AsOps.FilterAttribute(e, "map_no"), "1"))));
        // 対象が XML なら、その XML 1 つを回す（XMLObject.cpp nextName・nextValue・nextNameIndex :1478-1512）。
        var single = At(ms, 0);
        var seen = new List<object?>();
        Assert.Same(single, At(AsOps.Filter(single, e => { seen.Add(e); return true; }), 0));
        Assert.Equal(new[] { single }, seen);
        // 述語は要素ごとに順に呼ぶ。
        seen.Clear();
        AsOps.Filter(ms, e => { seen.Add(e); return false; });
        Assert.Equal(new[] { At(ms, 0), At(ms, 1), At(ms, 2) }, seen);
    }

    [Fact]
    public void フィルターの属性の検索は属性の列で無い属性はReferenceError()
    {
        var item = Parse("<m map_no='2' ene='M'/>");
        var attributes = AsOps.FilterAttribute(item, "map_no");
        Assert.IsType<XMLList>(attributes);
        Assert.Equal((1d, "2"), (Length(attributes), Text(attributes)));
        // with のスコープ（要素）に無い属性は、どのスコープにも無く ReferenceError #1065（MethodEnv.cpp:1402-1409）。
        Assert.Equal(1065, Assert.Throws<AsReferenceError>(() => AsOps.FilterAttribute(item, "missing")).errorID);
        var xml = Parse("<d><m map_no='1'/><n/></d>");
        Assert.Equal(1065, Assert.Throws<AsReferenceError>(() =>
            AsOps.Filter(AsOps.Get(xml, "n"), e => AsOps.Eq(AsOps.FilterAttribute(e, "map_no"), 1d))).errorID);
    }

    [Fact]
    public void 経路の外のフィルターの形は未実装の印()
    {
        var item = Parse("<m map_no='2'/>");
        // 要素でない値（属性）が述語を満たすと、結果へ足すときに文字列から XML を作り直す（setUintProperty :360-376・:505-508）。
        Assert.Throws<AsNotImplementedException>(() => AsOps.Filter(AsOps.FilterAttribute(item, "map_no"), _ => true));
        Assert.Equal(0d, Length(AsOps.Filter(AsOps.FilterAttribute(item, "map_no"), _ => false)));
        Assert.Throws<AsNotImplementedException>(() => AsOps.FilterAttribute(item, "*"));
    }

    // ---- 6. 文字列化・数への変換（XMLObject.cpp toString :2444-2477・XMLListObject.cpp toString :1220-1249・hasSimpleContent
    // :1080-1102・E4XNode.cpp:1124-1141。数は AvmCore.cpp number :2157-2195 → ScriptObject.cpp defaultValue :589-618 →
    // XML.as:162・:446 prototype.valueOf = Object.prototype.valueOf（自分）→ toString）
    [Fact]
    public void 単純な内容の文字列化はテキストで数への変換は文字列から()
    {
        var xml = Parse("<r><n>86400</n><e></e><s> 01 </s><a x='7'/></r>");
        Assert.Equal("86400", AsOps.CoerceString(AsOps.Get(xml, "n")));
        Assert.Equal(86400, AsOps.ToInt32(AsOps.Get(xml, "n")));
        Assert.Equal(0, AsOps.ToInt32(AsOps.Get(xml, "e")));
        Assert.Equal(0, AsOps.ToInt32(AsOps.Get(xml, "missing")));
        Assert.Equal(1d, AsOps.ToNumber(AsOps.Get(xml, "s")));
        Assert.Equal("", AsOps.CoerceString(AsOps.Get(xml, "missing")));
        Assert.Equal("7", AsOps.CoerceString(AsOps.FilterAttribute(At(AsOps.Get(xml, "a"), 0), "x")));
        Assert.Equal("86400", AsOps.Call(AsOps.Get(xml, "n"), "toString"));
        Assert.Equal("86400", AsOps.Call(At(AsOps.Get(xml, "n"), 0), "toString"));
        Assert.Equal("[86400]", AsOps.Concat("[", AsOps.Concat(AsOps.Get(xml, "n"), "]")));
        // valueOf は自分（プロトタイプの Object.prototype.valueOf。XMLObject.cpp callProperty :402-425・XMLListObject.cpp :43-66）。
        var n = AsOps.Get(xml, "n");
        Assert.Same(n, AsOps.Call(n, "valueOf"));
        Assert.Same(xml, AsOps.Call(xml, "valueOf"));
    }

    // 複雑な内容は toXMLString の書式（XMLObject.cpp toString :2444-2477・XMLListObject.cpp toString :1220-1249 → __toXMLString）。
    // XML の既定の設定（XMLClass.cpp:27-28: prettyPrinting は真・prettyIndent は 2）で、XMLList は節ごとに段 0 から書いて "\n" で
    // つなぐ（XMLListObject.cpp:893-918）。要素（XMLObject.cpp __toXMLString :1147-1474）: 段の数の空白・`<名前`・属性ごとに
    // ` 名前="値"`・子が無ければ `/>`。子が 2 つ以上か最初の子がテキストでなければ、子ごとに "\n" と段 +2 で書き、"\n" と自分の段の
    // 空白の後に `</名前>`。そうでなければ（テキストの子 1 つ）段 0 でつなげて書く。テキストは前後の空白を削って `<`・`>`・`&`・NUL を
    // 戻し、属性の値は `"`・`<`・`&`・タブ・LF・CR を戻す（AvmCore.cpp EscapeElementValue :3557-3612・EscapeAttributeValue :3614-3651）。
    [Fact]
    public void 複雑な内容の文字列化はtoXMLStringの書式()
    {
        var xml = Parse("<r><e a=\"1\" b='x'>  t1 </e><e>t2</e><f/></r>");
        Assert.Equal("<e a=\"1\" b=\"x\">t1</e>\n<e>t2</e>", Text(AsOps.Get(xml, "e")));
        Assert.Equal("<e a=\"1\" b=\"x\">t1</e>\n<e>t2</e>", AsOps.Call(AsOps.Get(xml, "e"), "toString"));
        // 入れ子・空の要素・要素の子 1 つ。XMLList の節は段 0 から。
        var nested = Parse("<r><a x=\"1\"><b>v</b><c/></a><d></d><p><q>z</q></p></r>");
        Assert.Equal("<r>\n  <a x=\"1\">\n    <b>v</b>\n    <c/>\n  </a>\n  <d/>\n  <p>\n    <q>z</q>\n  </p>\n</r>", nested.toString());
        Assert.Equal("<a x=\"1\">\n  <b>v</b>\n  <c/>\n</a>", Text(AsOps.Get(nested, "a")));
        Assert.Equal("<p>\n  <q>z</q>\n</p>", Text(At(AsOps.Get(nested, "p"), 0)));
        // テキストと要素の混ざった子は、テキストも段をつけて行ごと。
        Assert.Equal("<r>\n  t\n  <b>v</b>\n  u\n</r>", Parse("<r>t<b>v</b>u</r>").toString());
        // 戻し（テキストは < > &、属性の値は " < & タブ LF CR。> と ' はそのまま）。
        Assert.Equal("<r>\n  <t>&lt;&gt;&amp;\"'</t>\n  <a v=\"&quot;&lt;>&amp;'&#x9;&#xA;&#xD;\"/>\n</r>",
            Parse("<r><t>&lt;&gt;&amp;\"'</t><a v='&quot;&lt;&gt;&amp;&apos;&#9;&#10;&#13;'/></r>").toString());
        // テキストの前後の空白は書くときに削る（単純な内容の文字列化は削らない）。空白だけなら空。NUL は &#x0;。
        var put = Parse("<r><a/></r>");
        AsOps.Set(put, "b", "  v  ");
        AsOps.Set(put, "c", "   ");
        AsOps.Set(put, "n", "<\0>");
        Assert.Equal("  v  ", Text(AsOps.Get(put, "b")));
        Assert.Equal("<r>\n  <a/>\n  <b>v</b>\n  <c></c>\n  <n>&lt;&#x0;&gt;</n>\n</r>", put.toString());
    }

    [Fact]
    public void 経路の外の呼出しの形は未実装の印()
    {
        var xml = Parse("<r><a>1</a><a>2</a><c><d>x</d></c></r>");
        // valueOf のほかの宣言のない名前の呼出し（プロトタイプの関数・単純な内容の文字列のメソッド）。
        Assert.Throws<AsNotImplementedException>(() => AsOps.Call(AsOps.Get(xml, "c"), "split", "_"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Call(At(AsOps.Get(xml, "a"), 0), "split", "_"));
        Assert.Throws<AsNotImplementedException>(() => AsOps.Call(xml, "hasOwnProperty", "a"));
    }

    // ---- 7. 等価（AvmCore.cpp equals :1324-1337・:1378-1408・:1467-1492・XMLListObject.cpp _equals :717-748・E4XNode.cpp _equals
    // :833-927。null は 0 に置き換えてから比べ、文字列にすると "null"〔:1326-1327・:3027-3060〕）。AsOps.Eq は片方が XML・XMLList の
    // ときこの規則へ回る。
    [Fact]
    public void 空のXMLListはundefinedと等しくnullと空文字列と0とfalseとは等しくない()
    {
        var empty = AsOps.Get(Parse("<r/>"), "missing");
        Assert.True(AsOps.Eq(empty, AsUndefined.Value));
        Assert.True(AsOps.Eq(AsUndefined.Value, empty));
        Assert.False(AsOps.Eq(empty, null));
        Assert.False(AsOps.Eq(empty, ""));
        Assert.False(AsOps.Eq(empty, 0d));
        Assert.False(AsOps.Eq(empty, false));
        Assert.True(AsOps.Eq(empty, AsOps.Get(Parse("<q/>"), "none")));
    }

    [Fact]
    public void 長さ1のXMLListはその要素と比べ単純な内容は文字列で比べる()
    {
        var xml = Parse("<r><a>1</a><z>01</z><b></b><t>true</t><u>null</u><v>undefined</v><c><d/></c><a2>1</a2></r>");
        var a = AsOps.Get(xml, "a");
        Assert.True(AsOps.Eq(a, 1d));
        Assert.True(AsOps.Eq(1, a));
        Assert.True(AsOps.Eq(a, "1"));
        Assert.False(AsOps.Eq(AsOps.Get(xml, "z"), 1d));       // "01" と "1"
        Assert.False(AsOps.Eq(a, true));                         // "1" と "true"（Boolean の数への変換より先）
        Assert.True(AsOps.Eq(AsOps.Get(xml, "t"), true));
        Assert.True(AsOps.Eq(AsOps.Get(xml, "u"), null));
        Assert.True(AsOps.Eq(AsOps.Get(xml, "v"), AsUndefined.Value));
        Assert.False(AsOps.Eq(AsOps.Get(xml, "b"), null));       // "" と "null"
        Assert.False(AsOps.Eq(AsOps.Get(xml, "b"), AsUndefined.Value));
        Assert.True(AsOps.Eq(At(a, 0), "1"));
        Assert.False(AsOps.Eq(At(a, 0), new AsObject()));
        // 長さ 2 以上は XMLList とだけ比べる。
        var two = AsOps.Get(Parse("<r><a>1</a><a>1</a></r>"), "a");
        Assert.False(AsOps.Eq(two, "1"));
        Assert.False(AsOps.Eq(two, AsUndefined.Value));
        Assert.True(AsOps.Eq(two, AsOps.Get(Parse("<q><a>1</a><a>1</a></q>"), "a")));
        Assert.False(AsOps.Eq(two, a));
        // 複雑な内容と文字列・数の比較は ToPrimitive（toString は toXMLString の書式）と比べる（AvmCore.cpp:1484-1492）。
        Assert.False(AsOps.Eq(AsOps.Get(xml, "c"), "x"));
        Assert.True(AsOps.Eq(AsOps.Get(xml, "c"), "<c>\n  <d/>\n</c>"));
        Assert.False(AsOps.Eq(AsOps.Get(xml, "c"), null));
        // 両方が XML の + は XMLList の連結（instr.cpp op_add の E4X の枝）で、未実装。片方が文字列なら文字列の連結。
        Assert.Throws<AsNotImplementedException>(() => AsOps.Add(a, a));
        Assert.Equal("1x", AsOps.Add(a, "x"));
    }

    [Fact]
    public void XMLどうしは同じ節か内容で比べる()
    {
        var xml = Parse("<r><a>1</a><a2>1</a2></r>");
        var a = AsOps.Get(xml, "a");
        Assert.True(AsOps.Eq(a, AsOps.Get(xml, "a")));
        Assert.True(AsOps.Eq(a, AsOps.Get(Parse("<q><a>1</a></q>"), "a")));
        Assert.False(AsOps.Eq(a, AsOps.Get(xml, "a2")));         // 名前が違う
        Assert.True(AsOps.Eq(Parse("<a x='1' y='2'><b>t</b></a>"), Parse("<a y='2' x='1'><b>t</b></a>")));
        Assert.False(AsOps.Eq(Parse("<a x='1'/>"), Parse("<a x='2'/>")));
        Assert.False(AsOps.Eq(Parse("<a><b/></a>"), Parse("<a><b/><b/></a>")));
        // テキスト・属性と単純な内容の要素は文字列で比べる（AvmCore.cpp:1387-1391）。
        Assert.True(AsOps.Eq(Parse("1"), At(a, 0)));
        Assert.True(AsOps.Eq(AsOps.FilterAttribute(Parse("<m n='1'/>"), "n"), a));
    }

    // ---- 8. XMLList を動的なオブジェクトに入れて後で変換する（AccessClass.as:1230-1233・:1426 → Main.as:650-659）
    [Fact]
    public void 動的なオブジェクトに入れたXMLListは後で文字列と数に変換できる()
    {
        var town = Parse("<data><mapdata1>\n  abc  \n</mapdata1><n>42</n></data>");
        var variables = new URLVariables();
        AsOps.Set(variables, "mapdata1", AsOps.Get(town, "mapdata1"));
        AsOps.Set(variables, "n", AsOps.Get(town, "n"));
        Assert.IsType<XMLList>(AsOps.Get(variables, "mapdata1"));
        Assert.True(!AsOps.Eq(AsOps.Get(variables, "mapdata1"), null));
        Assert.False(!AsOps.Eq(AsOps.Get(variables, "mapdata"), null));
        Assert.Equal("abc", AsOps.CoerceString(AsOps.Get(variables, "mapdata1")));
        Assert.Equal(42, AsOps.ToInt32(AsOps.Get(variables, "n")));
        var bag = new AsObject { ["v"] = AsOps.Get(town, "n") };
        Assert.Equal("42", AsOps.CoerceString(bag["v"]));
    }

    // ---- 動的な解決の振り分け（AsOps.Dynamic.cs の Named。Toplevel.cpp getproperty :627-634・setproperty_b :743-751・instr.cpp
    // callprop_b :28-29）: 宣言のメソッドと同じ名前の読取り・書込みは [[Get]]・[[Put]]、呼出しは宣言のメソッド。
    [Fact]
    public void XMLの受け手の読み書きはE4Xへ回し呼出しは宣言のメソッド()
    {
        var xml = Parse("<r><length>L</length></r>");
        Assert.Equal("L", Text(AsOps.Get(xml, "length")));
        Assert.Equal(1d, AsOps.Call(xml, "length"));
        AsOps.Set(xml, "child", 2d);
        Assert.Equal("2", Text(AsOps.Get(xml, "child")));
        Assert.Equal(1d, Length(AsOps.Call(xml, "child", "child")));
        var list = AsOps.Get(xml, "length");
        Assert.Equal(0d, Length(AsOps.Get(list, "length")));
        Assert.Equal(1d, AsOps.Call(list, "length"));
    }

    // ---- for-in（AsOps.ForInKeys）。avmplus はハッシュ表の格納の順（ScriptObject.cpp nextName・nextNameIndex :848-882）で、
    // 足した順は Host が決めた値（原作の 3 か所は trace の出力だけ。設計 §4.3）。
    [Fact]
    public void forinはAsObjectとURLVariablesの名前を足した順に列挙する()
    {
        // AccessClass.access の mapload（AccessClass.as:44-50）の順。上書きは位置を変えない。
        var variables = new URLVariables();
        foreach (var (name, value) in new[] { ("mode", "mapload"), ("account", "a"), ("mapname", "1_1"), ("replay", "0"), ("mode", "x") })
            AsOps.Set(variables, name, value);
        Assert.Equal(new object?[] { "mode", "account", "mapname", "replay" }, AsOps.ForInKeys(variables).ToArray());
        Assert.Equal(new object?[] { "b", "a" }, AsOps.ForInKeys(new AsObject { ["b"] = 1, ["a"] = 2 }).ToArray());
        Assert.Empty(AsOps.ForInKeys(new AsObject()));
        Assert.Empty(AsOps.ForInKeys(new URLVariables()));
    }

    [Fact]
    public void 経路の外のforinの形は未実装の印()
    {
        foreach (object? value in new object?[] { new AsArray(), null, AsUndefined.Value, Parse("<a/>"), "abc", 1d })
            Assert.Throws<AsNotImplementedException>(() => AsOps.ForInKeys(value));
        // 整数の形の名前（avmplus は整数のキーで持ち、for-in は数を返す: ScriptObject.cpp setAtomProperty :305-324）。整数のキーになるのは
        // String::getIntAtom（StringObject.cpp:1438-1478）が受ける名前だけ: 1〜10 文字の数字で、先頭の 0 が無く（"0" は受ける）、2^28 未満
        // （ScriptObject.h:162 の MAX_INTEGER_MASK = 0xF0000000）。
        foreach (string name in new[] { "1", "0", "268435455" })
            Assert.Throws<AsNotImplementedException>(() => AsOps.ForInKeys(new AsObject { [name] = 1 }));
        // 負号・先頭の 0・2^28 以上・11 文字以上・空は文字列のキーのまま（for-in は文字列を返す）。
        string[] strings = ["-2", "01", "00", "268435456", "4294967295", "12345678901", "", "1a"];
        var named = new AsObject();
        foreach (string name in strings) named[name] = 1;
        Assert.Equal(strings, AsOps.ForInKeys(named).ToArray());
        // 列挙の間の名前の追加。
        var growing = new AsObject { ["a"] = 1 };
        Assert.Throws<AsNotImplementedException>(() => { foreach (var _ in AsOps.ForInKeys(growing)) growing["b"] = 2; });
    }

    // ---- 原作の data（G3 の経路で読む 4 つ）を、原作の式で読む
    private static string Read(string name) => File.ReadAllText(Path.Combine(GenerationTests.Root, "data", name));

    // 別の計算: 前後の空白（空白・タブ・LF・CR）を削り、実体（data に現れる &lt;・&gt; だけ）を戻す。
    private static string Expected(string body) => body.Trim(' ', '\t', '\n', '\r').Replace("&lt;", "<").Replace("&gt;", ">");

    private static string Body(string raw, string name)
    {
        var match = Regex.Match(raw, $"<{name}>(.*?)</{name}>", RegexOptions.Singleline);
        Assert.True(match.Success, name);
        return match.Groups[1].Value;
    }

    [Fact]
    public void 原作のinishieFirstをMainのaccessEndの式で読める()
    {
        string raw = Read("inishieFirst.xml");
        // 実体は &lt;・&gt; だけ（別の計算の前提）。
        Assert.Equal(raw.Split('&').Length - 1, Regex.Matches(raw, "&(lt|gt);").Count);
        // AccessClass.as:367-368（newFirstLCFunc）: xmlF = new XML(data); xmlF.seed = seedAC。
        var xml = new XML(raw);
        AsOps.Set(xml, "seed", 123456789d);
        // 子の要素の全部を、別の計算と比べる（Main.as:811-817 の文字列の引数・:597 の mydata ほか）。
        string[] names =
        [
            "mode", "time", "playcount", "counttime", "regularflag", "registflag", "loginkey", "upresettime", "chalist", "enelist", "droplist", "itemlist",
            "floorname", "talkdata", "skilldata", "challengedata", "ezukan", "izukan", "questData", "charaData", "partyData", "itemData", "mydata",
        ];
        foreach (string name in names)
            Assert.Equal(Expected(Body(raw, name)), AsOps.CoerceString(AsOps.Get(xml, name)));
        Assert.StartsWith("0/ニュートラル/0//0/-1/\n1/ファイター/1//0/-1/", AsOps.CoerceString(AsOps.Get(xml, "chalist")));
        Assert.Contains('<', AsOps.CoerceString(AsOps.Get(xml, "talkdata")) + AsOps.CoerceString(AsOps.Get(xml, "itemlist"))
            + AsOps.CoerceString(AsOps.Get(xml, "skilldata")) + AsOps.CoerceString(AsOps.Get(xml, "challengedata")) + AsOps.CoerceString(AsOps.Get(xml, "enelist")));

        // Main.as:600: if(!(param2.accesskey == "" || param2.accesskey == undefined)) — 空の XMLList は "" と等しくなく undefined と
        // 等しいので、条件は偽（access_key を書かない）。
        var accesskey = AsOps.Get(xml, "accesskey");
        Assert.False(AsOps.Eq(accesskey, ""));
        Assert.True(AsOps.Eq(accesskey, AsUndefined.Value));
        // :780・:787-788・:798・:810
        Assert.Equal((86400, 200, 0, 0, 0), (AsOps.ToInt32(AsOps.Get(xml, "time")), AsOps.ToInt32(AsOps.Get(xml, "playcount")),
            AsOps.ToInt32(AsOps.Get(xml, "counttime")), AsOps.ToInt32(AsOps.Get(xml, "registflag")), AsOps.ToInt32(AsOps.Get(xml, "upresettime"))));
        // :783: param2.ano != null は真（空の XMLList は null と等しくない）。announce は ""。
        Assert.True(!AsOps.Eq(AsOps.Get(xml, "ano"), null));
        Assert.Equal("", AsOps.CoerceString(AsOps.Get(xml, "ano")));
        // :790
        Assert.True(AsOps.Eq(AsOps.Get(xml, "regularflag"), "1"));
        // :799-802: param2.seed != null は真。first_seed・login_key。
        Assert.True(!AsOps.Eq(AsOps.Get(xml, "seed"), null));
        Assert.Equal(123456789, AsOps.ToInt32(AsOps.Get(xml, "seed")));
        Assert.Equal("testLK", AsOps.CoerceString(AsOps.Get(xml, "loginkey")));
        // :818: param2.questData == null は偽（空の要素 1 つの XMLList。"" と "null"）。
        Assert.False(AsOps.Eq(AsOps.Get(xml, "questData"), null));
    }

    [Fact]
    public void 原作のinishieXMLを構築できる()
    {
        // AccessClass.as:383（newloaderCompleteFunc。charamake・gamestart・datasave で構築だけをする）。
        var xml = new XML(Read("inishieXML.xml"));
        var item = AsOps.Get(xml, "item");
        Assert.Equal(1d, Length(item));
        Assert.Equal("1", Text(AsOps.FilterAttribute(At(item, 0), "id")));
        Assert.Equal(("first", "200", ""), (Text(AsOps.Get(item, "mode")), Text(AsOps.Get(item, "playcount")), Text(AsOps.Get(item, "registflag"))));
    }

    [Fact]
    public void 原作のinishieMapA1をloaderComp_maploadの式で読める()
    {
        string raw = Read("inishieMapA1.xml");
        var maps = Regex.Matches(raw, "<mapdata map_no = \"(\\d+)\">(.*?)</mapdata>", RegexOptions.Singleline);
        Assert.Equal(33, maps.Count);
        // AccessClass.as:1215: xml = new XML(data)。
        var xml = new XML(raw);
        // :1381: randMT.nextInt(xml.child("mapdata").length())
        Assert.Equal(33, AsOps.ToInt32(AsOps.Call(AsOps.Call(xml, "child", "mapdata"), "length")));
        // :1382: md0 = xml.mapdata.(@map_no == mapNoNL)。全部の map_no で、別の計算と比べる。
        foreach (Match map in maps)
        {
            int mapNo = int.Parse(map.Groups[1].Value);
            var md0 = AsOps.Filter(AsOps.Get(xml, "mapdata"), e => AsOps.Eq(AsOps.FilterAttribute(e, "map_no"), (object)(double)mapNo));
            Assert.Equal(1d, Length(md0));
            Assert.False(AsOps.Eq(AsOps.Call(md0, "toString"), ""));
            Assert.Equal(Expected(map.Groups[2].Value), Text(md0));
        }
        // :1422-1425: 無い map_no は "" で、"1" の文字列のフィルターへ戻る。
        var missing = AsOps.Filter(AsOps.Get(xml, "mapdata"), e => AsOps.Eq(AsOps.FilterAttribute(e, "map_no"), (object)31d));
        Assert.True(AsOps.Eq(AsOps.Call(missing, "toString"), ""));
        var first = AsOps.Filter(AsOps.Get(xml, "mapdata"), e => AsOps.Eq(AsOps.FilterAttribute(e, "map_no"), "1"));
        Assert.Equal(Expected(maps[0].Groups[2].Value), Text(first));
        // :1385-1386: xml.child("emerge") は子だけ（emerges_yaneura の中の emerge を含まない）。
        var emerges = Regex.Matches(raw, "^    <emerge emerge_no=\"([^\"]*)\">(.*?)</emerge>", RegexOptions.Singleline | RegexOptions.Multiline);
        Assert.Equal(3, emerges.Count);
        Assert.Equal(3, AsOps.ToInt32(AsOps.Call(AsOps.Call(xml, "child", "emerge"), "length")));
        for (int i = 0; i < emerges.Count; i++)
            Assert.Equal(Expected(emerges[i].Groups[2].Value), AsOps.CoerceString(AsOps.GetIndex(AsOps.Call(xml, "child", "emerge"), (object)(double)i)));
        // :1417: xml.no_variation == 1 は偽（A1 に無い）。ある地図（`<no_variation>1</no_variation>`）では真。
        Assert.False(AsOps.Eq(AsOps.Get(xml, "no_variation"), 1d));
        Assert.True(AsOps.Eq(AsOps.Get(new XML("<map><no_variation>1</no_variation></map>"), "no_variation"), 1d));
        // :1426 → Main.as:650-653: loader.data.mapdata に入れた XMLList は null と等しくなく、unCompressData(param1:String) の文字列。
        var variables = new URLVariables();
        AsOps.Set(variables, "mapdata", first);
        Assert.True(!AsOps.Eq(AsOps.Get(variables, "mapdata"), null));
        Assert.Equal(Expected(maps[0].Groups[2].Value), AsOps.CoerceString(AsOps.Get(variables, "mapdata")));
    }

    [Fact]
    public void 原作のinishieMapTownをloaderComp_maploadの式で読める()
    {
        string raw = Read("inishieMapTown.xml");
        var xml = new XML(raw);
        // AccessClass.as:1230-1234 → Main.as:650-659。
        var variables = new URLVariables();
        foreach (string name in new[] { "mapdata1", "mapdata2", "mapdata3", "soukomap" })
            AsOps.Set(variables, name, AsOps.Get(xml, name));
        string? emerge = AsOps.CoerceString(AsOps.Get(xml, "emerge"));
        Assert.Equal(Expected(Body(raw, "emerge")), emerge);
        Assert.False(!AsOps.Eq(AsOps.Get(variables, "mapdata"), null));
        Assert.True(!AsOps.Eq(AsOps.Get(variables, "mapdata1"), null));
        foreach (string name in new[] { "mapdata1", "mapdata2", "mapdata3", "soukomap" })
            Assert.Equal(Expected(Body(raw, name)), AsOps.CoerceString(AsOps.Get(variables, name)));
    }

    // AccessClass.as:1241（emergeX を emerge_no で絞り込んで String の変数へ）と :1276（emerge の全部を String の変数へ）。B20（4_1000）・B40
    // （8_1000）・area 14 の 1000 の絞り込みと、B10 の再訪（2_1000）の emerge は 2 件以上の列で、文字列は toXMLString の書式。A4・A8・A14 の
    // 値は :1286-1296・:1318-1331・:1354-1373 で上書きされるが、A2 の :1276 の値は :1437 の emergeConv へ渡る（Flash でも要素のつなぎ目で
    // 率が NaN の表になる）。全部の地図（A1〜A15）の全部の emerge_no と emerge を、別の計算と比べる。別の計算: コメントを
    // 除いて <data> の直下の要素を正規表現で切り出し、1 件なら中身の前後の空白を削った文字列、2 件以上なら要素ごとに
    // `<名前 属性="値">中身</名前>`（中身が空なら `<名前 属性="値"/>`）を "\n" でつなぐ。
    [Fact]
    public void 原作の地図のemergeXとemergeをloaderComp_maploadの式で文字列にできる()
    {
        var counts = new Dictionary<(int Area, string Name, string No), int>();
        for (int area = 1; area <= 15; area++)
        {
            string raw = Read($"inishieMapA{area}.xml");
            Assert.DoesNotContain('&', raw);     // 別の計算の前提（実体が無い）
            string live = Regex.Replace(raw, "<!--.*?-->", "", RegexOptions.Singleline);
            var xml = new XML(raw);
            var emergeXs = Children(live, "emergeX");
            foreach (string no in emergeXs.Select(e => e.Attribute("emerge_no")).Distinct())
            {
                var expected = emergeXs.FindAll(e => e.Attribute("emerge_no") == no);
                counts[(area, "emergeX", no)] = expected.Count;
                var filtered = AsOps.Filter(AsOps.Get(xml, "emergeX"), e => AsOps.Eq(AsOps.FilterAttribute(e, "emerge_no"), (object)(double)int.Parse(no)));
                Assert.Equal(ListString("emergeX", expected), AsOps.CoerceString(filtered));
            }
            var emerges = Children(live, "emerge");
            counts[(area, "emerge", "")] = emerges.Count;
            Assert.Equal(ListString("emerge", emerges), AsOps.CoerceString(AsOps.Get(xml, "emerge")));
        }
        Assert.Equal((2, 2, 3, 3), (counts[(4, "emergeX", "1000")], counts[(8, "emergeX", "1000")], counts[(14, "emergeX", "1000")], counts[(2, "emerge", "")]));
    }

    private sealed record DataChild(List<(string Name, string Value)> Attributes, string Body)
    {
        public string Attribute(string name) => Attributes.Find(a => a.Name == name).Value;
    }

    private static List<DataChild> Children(string live, string name) =>
        Regex.Matches(live, $"^    <{name} ([^>]*)>(.*?)</{name}>", RegexOptions.Singleline | RegexOptions.Multiline)
            .Select(m => new DataChild(
                Regex.Matches(m.Groups[1].Value, "(\\w+)\\s*=\\s*\"([^\"]*)\"").Select(a => (a.Groups[1].Value, a.Groups[2].Value)).ToList(),
                m.Groups[2].Value.Trim(' ', '\t', '\n', '\r')))
            .ToList();

    private static string ListString(string name, List<DataChild> elements) =>
        elements.Count == 1
            ? elements[0].Body
            : string.Join("\n", elements.Select(e => $"<{name}" + string.Concat(e.Attributes.Select(a => $" {a.Name}=\"{a.Value}\""))
                + (e.Body.Length == 0 ? "/>" : $">{e.Body}</{name}>")));
}
