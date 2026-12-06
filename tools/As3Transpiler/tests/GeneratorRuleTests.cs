using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// 生成器の規則（設計 2026-11-30-as3-transpiler-completion-design.md §4.2〜§4.5）ごとの意味のテスト。小さい AS3 を fresh に解析 → 生成 →
// 実コンパイル → 実行し、期待値と比べる。期待値は ECMA-262 第3版（ES3）と AS3 の言語仕様から手で決めた（節はテストのコメント）。
// 入力は GeneratorCorpus（全部を1回の frontend の起動で解析し、1回で実コンパイルする）。
[Collection(FrontendCollection.Name)]
public sealed class GeneratorRuleTests
{
    private static readonly object Undefined = AsUndefined.Value;
    private readonly FlashEnvironment _environment = new();

    private object New(string name, params object?[] arguments) => GeneratorCorpus.New(_environment, name, arguments);
    private static object?[] Call(object target, string name, params object?[] arguments) => GeneratorCorpus.Elements(AsOps.Call(target, name, arguments));

    // ---- 型の写しと既定値（設計 §4.2）・定数のフィールド初期化式（§4.5）
    [Fact]
    public void 宣言型の既定値と定数のフィールド初期化式()
    {
        Assert.Equal(new object?[] { 0d, 0d, double.NaN, false, null, Undefined, null, null, 7d, 4294967295d, 0.25, -3d, true, "w\"q", false, null },
            Call(New("Values"), "defaults"));
    }

    // ---- 宣言型への格納（設計 §4.3。ES3 9.2〜9.8）
    [Fact]
    public void 宣言型への格納は型ごとに変換する()
    {
        // 並びは int・uint・Number・Boolean・String・Object・`*`。
        Assert.Equal(new object?[] { 12d, 12d, 12.7, true, "12.7", "12.7", "12.7" }, Call(New("Values"), "store", "12.7"));
        Assert.Equal(new object?[] { -1d, 4294967295d, -1d, true, "-1", -1d, -1d }, Call(New("Values"), "store", -1));
        // undefined: 数値は 0（Number は NaN）、Boolean は false、String・Object は null、`*` は undefined のまま。
        Assert.Equal(new object?[] { 0d, 0d, double.NaN, false, null, null, Undefined }, Call(New("Values"), "store", Undefined));
        Assert.Equal(new object?[] { 0d, 0d, 0d, false, null, null, null }, Call(New("Values"), "store", (object?)null));
    }

    // ---- 算術（設計 §4.3: double で計算し、格納のときに宣言型へ変換する。int どうしも途中であふれさせない）
    [Fact]
    public void 算術はdoubleで計算し格納のときに宣言型へ変換する()
    {
        // 並びは Number へ格納した和・int へ格納した和・Number へ格納した積・int へ格納した積・差・商・剰余・符号反転。
        Assert.Equal(new object?[] { 9d, 9d, 14d, 14d, 5d, 3.5, 1d, -7d }, Call(New("Values"), "arithmetic", 7, 2));
        Assert.Equal(new object?[] { 2147483648d, -2147483648d, 2147483647d, 2147483647d, 2147483646d, 2147483647d, 0d, -2147483647d },
            Call(New("Values"), "arithmetic", 2147483647, 1));
        Assert.Equal(new object?[] { 131072d, 131072d, 4294967296d, 0d, 0d, 1d, 0d, -65536d }, Call(New("Values"), "arithmetic", 65536, 65536));
    }

    // ---- ビット演算（ES3 11.7・11.10: ToInt32。`>>>` は ToUInt32。シフトの数は下位5ビット）
    [Fact]
    public void ビット演算はToInt32で符号なし右シフトはToUInt32()
    {
        // 並びは p&q・p|q・p^q・p<<q・p>>q・p>>>q・m&255・m>>>28・m<<4・p&m（m は uint の 4294967295）。
        Assert.Equal(new object?[] { 0d, -7d, -7d, -16d, -4d, 2147483644d, 255d, 15d, -16d, -8d }, Call(New("Values"), "bits", -8, 1, 4294967295u));
        // シフトの数 33 は下位5ビットで 1。
        Assert.Equal(new object?[] { 1d, 33d, 32d, 2d, 0d, 0d, 7d, 0d, 112d, 1d }, Call(New("Values"), "bits", 1, 33, 7u));
    }

    // ---- 大小と等価（動的な値。ES3 11.8.5・11.9.3）
    [Fact]
    public void 動的な値の大小と等価()
    {
        // 並びは <・>・<=・>=・==・!=。
        Assert.Equal(new object?[] { true, false, true, false, false, true }, Call(New("Values"), "compare", "a", "b"));
        Assert.Equal(new object?[] { false, true, false, true, false, true }, Call(New("Values"), "compare", "10", 9));
        Assert.Equal(new object?[] { false, false, false, false, false, true }, Call(New("Values"), "compare", double.NaN, 1));
        Assert.Equal(new object?[] { false, false, false, false, true, false }, Call(New("Values"), "compare", (object?)null, Undefined));
        Assert.Equal(new object?[] { false, false, true, true, true, false }, Call(New("Values"), "compare", "5", 5));
    }

    // ---- 等価と大小（両辺の型が決まるとき）
    [Fact]
    public void 型の決まる等価と大小()
    {
        // 並びは int==Number・String==String・Boolean==int・String==null・int==String・参照==this・参照==null・参照!=参照・int<uint・int==uint・Boolean<Number。
        Assert.Equal(new object?[] { true, true, false, false, true, true, true, true, false, true, true },
            Call(New("Values"), "typedEquality", 5, 5d, "5", "5", true, 5u));
        Assert.Equal(new object?[] { false, true, true, true, false, true, true, true, true, false, true },
            Call(New("Values"), "typedEquality", 1, 1.5, (object?)null, (object?)null, true, 4294967295u));
        // 負の int と uint は数として比べる（-1 < 4294967295。C の符号なしへの変換をしない）。
        Assert.Equal(new object?[] { true, false, false, false, false, true, true, true, true, false, false },
            Call(New("Values"), "typedEquality", -1, -1d, "a", "b", false, 4294967295u));
    }

    // ---- `+`（ES3 11.6.1）。連結にするのは、片方が null でないと決まる文字列の式のときだけ。宣言型 String の null は数値の加算になる。
    [Fact]
    public void 加算は文字列なら連結で宣言型Stringのnullは数値になる()
    {
        // 並びは "a"+k・k+"a"・t+k・x+k・k+k・"v"+x・String(t)+k・k+0.5+"z"・t+t（t は宣言型 String、x は `*`）。
        Assert.Equal(new object?[] { "a1", "1a", 1d, double.NaN, 2d, "vundefined", "null1", "1.5z", 0d },
            Call(New("Values"), "plus", (object?)null, 1, Undefined));
        Assert.Equal(new object?[] { "a1", "1a", "x1", "y1", 2d, "vy", "x1", "1.5z", "xx" }, Call(New("Values"), "plus", "x", 1, "y"));
    }

    // ---- `&&`・`||`・`!`（ES3 11.11・11.4.9）。値として使うときは、ToBoolean で選んだ側の値。
    [Fact]
    public void 論理演算は短絡し値としては選んだ側の値を返す()
    {
        // 並びは x&&y・x||y・!x・Boolean へ格納した x&&y・if の分岐・Boolean どうしの &&。
        Assert.Equal(new object?[] { 0d, "k", true, false, 2d, true }, Call(New("Values"), "logic", 0, "k"));
        Assert.Equal(new object?[] { "", "a", false, false, 1d, true }, Call(New("Values"), "logic", "a", ""));
        Assert.Equal(new object?[] { null, Undefined, true, false, 3d, false }, Call(New("Values"), "logic", (object?)null, Undefined));
    }

    [Fact]
    public void 条件演算子は条件をToBooleanで選ぶ()
    {
        var values = New("Values");
        Assert.Equal(new object?[] { 2d, "s", 2d, values }, Call(values, "pick", true, 2, 0.5));
        Assert.Equal(new object?[] { 0.5, null, "s", null }, Call(values, "pick", 0, 2, 0.5));
    }

    // ---- 代入式の値（設計 §4.3）: 格納先の型へ変換する前の右辺の値（複合代入は演算の結果）。
    [Fact]
    public void 代入式の値は格納先の型へ変換する前の値()
    {
        // r = k = 3.7（k は int）: k は 3、r は 3.7。v[0] = -1（uint の Vector）: 格納は 4294967295、式の値は -1。
        // k += 2.5（k は 3）: 格納は 5、式の値は 5.5。list[0] = 5・this.a.i = 3.9（動的な受け手。i は int）: 式の値は右辺の値。
        Assert.Equal(new object?[] { 5d, 3.7, 4294967295d, -1d, 5.5, 5d, 5d, 3.9, 3d }, Call(New("Values"), "assignments", 3.7));
    }

    // `*` の格納先への代入式は、式の型も動的な値（FFDec は `x = 式; x.名前 = …` を `(x = 式).名前 = …` にまとめる。原作 Centipede.as:236 ほか）。
    // 単独の null の要素・引数は、null 1 個（Runtime の params の入口）。
    [Fact]
    public void 動的な格納先への代入式を受け手にするメンバーは実行時の型で解決する()
    {
        Assert.Equal(new object?[] { 9d, true, 2d, null, true }, Call(New("Values"), "chained"));
    }

    // ---- 増減（ES3 11.3・11.4.4・11.4.5）
    [Fact]
    public void 増減は後置が旧値で前置が新しい値でintとuintは回る()
    {
        // 前半: k++・++q・k--・--q（int の k と Number の q は 5 から。後置の値は旧値）、x++・++x・x（x は `*` の "4"。旧値は ToNumber）。
        // 後半: uint の 4294967295 の ++、int の 2147483647 の ++、Number の --、フィールド（this.i++・++i・動的な a.i++）、
        // 動的な a.i-- の旧値、Array の要素の ++、Vector の要素の ++・--・--（どれも文。格納した値は 2^32 の剰余で回る）。
        Assert.Equal(new object?[] { 5d, 6d, 6d, 5d, 4d, 6d, 6d, 0d, -2147483648d, 0.5, 12d, 13d, 2d, -1d }, Call(New("Values"), "increments"));
    }

    // 値として使う前置の増減（設計 §4.3）: 式の値は、格納の前の新しい値（ES3 11.4.4・11.4.5 の手順 4 の値。Royale 0.9.12 の
    // ABCGeneratingReducer.reduce_preIncMemberExpr :5201-5229・reduce_preIncBracketExpr :5161-5199 は、setproperty の前に dup する）。
    // 受理するのは、格納の変換が値を変えない Number の格納先と、動的な格納先（AsOps が格納の前の値を返す）。
    [Fact]
    public void 値として使う前置の増減はNumberと動的な格納先で格納の前の値()
    {
        var rules = New("Rules");
        // 並びは Number のローカルの ++・--、Number のフィールドの ++・--（裸の名前と this.）、`*` のローカル（"4"）の ++、
        // 動的な受け手の int のフィールド（2147483647）の ++（式の値は 2147483648。格納は int へ変換して -2147483648）・その後の値、
        // Number の Vector の要素の ++、Array の要素（2147483647）の ++、動的な受け手の Number のフィールドの --。
        Assert.Equal(new object?[] { 2.5, 1.5, 2d, 1d, 5d, 2147483648d, -2147483648d, 1d, 2147483648d, 0d }, Call(rules, "preValues"));
    }

    // ---- 複合代入（ES3 11.13.2）: 受け手と添字を1回だけ評価し、旧値 → 右辺 → 演算 → 書戻し。
    [Fact]
    public void 複合代入は受け手と添字を一回だけ評価し宣言型へ格納する()
    {
        // k: 7 → /=2 で 3（3.5 を int へ）→ *=5 で 15 → -=4 で 11 → &=14 で 10 → ^=5 で 15。
        // t（String の null）+= 1 は "1"（null + 1 = 1 を String へ）、"a" += 1 は "a1"、Boolean += true は true、`*` の "1" += 1 は "11"。
        // list[at++] += at * 5: 添字は 0、右辺は増えた後の at（1）で 5、list[0] は 15、at は 1。a["seven"] += 3 は名前のメンバー。
        Assert.Equal(new object?[] { 15d, 1.5, "1", "a1", true, "11", 7d, 15d, 1d, 2.5, 10d }, Call(New("Values"), "compounds"));
    }

    // ---- return と本体の終端（ES3 13.2.1: 戻りの値がなければ undefined。宣言型へ変換する）
    [Fact]
    public void 値のないreturnと本体の終端は戻りの型の既定値を返す()
    {
        var values = New("Values");
        Assert.Same(Undefined, AsOps.Call(values, "noValue"));
        Assert.Equal(double.NaN, AsOps.Call(values, "missingNumber"));
        Assert.Equal(0d, AsOps.Call(values, "missingInt", false));
        Assert.Equal(5d, AsOps.Call(values, "missingInt", true));
        Assert.Null(AsOps.Call(values, "missingString"));
        // 戻りのない関数の呼出しの値は undefined（呼出しは実行される）。
        Assert.Equal(new object?[] { Undefined, 99d, true }, Call(values, "useVoid"));
    }

    // ---- 変換の関数（ES3 9.2〜9.8）。String(x) は ToString（null は "null"）で、宣言型 String への格納（null のまま）と違う。
    [Fact]
    public void 変換の関数とリテラル()
    {
        var values = New("Values");
        Assert.Equal(new object?[] { 12d, 4294967295d, 16d, false, "null", "null", 3d, "1.5", true, 7.9, 7d }, Call(values, "conversions", "7.9"));
        Assert.Equal(new object?[] { 255d, 1000d, 0.5, -0.5, 2147483648d, 4294967296d, -2147483648d, "é\n", true, null, Undefined, double.NaN },
            Call(values, "literals"));
    }

    // ---- 構築の分離・暗黙の super・virtual と override・省略できる引数・private（設計 §4.5）
    [Fact]
    public void 構築は本体を記述順に実行しsuperの位置で基底を初期化する()
    {
        var dog = New("Dog");
        // super() より前の文（D0）は、自クラスと基底の定数の初期化式の値（tricks 2・legs 4）を読む。基底の本体の init() は派生の上書きを呼ぶ。
        Assert.Equal("D0[24]A(dog,4)Di2D1", AsOps.Get(dog, "log"));
        Assert.Equal("wan147(2)", AsOps.Call(dog, "describe"));
        // 並びは new Animal("cat",3) の log・speak()・speak(2)・コンストラクターのない Puppy の log（暗黙の super()）・基底型の変数からの呼出し・
        // 継承した describe・is の3つ。
        Assert.Equal(new object?[] { "A(cat,3)Ai", "...1", "...2", "D0[24]A(dog,4)Di2D1", "kyan", "kyan47(2)", true, false, true }, Call(dog, "meet"));
    }

    // ---- クラス名の呼出し（型の変換）とクラスの値（設計 §4.3・§4.4）
    [Fact]
    public void クラス名の呼出しは型を確かめconstructorはクラスの値と比べられる()
    {
        var dog = New("Dog");
        Assert.Equal(new object?[] { true, null, "ok", true, true }, Call(dog, "casts", dog));
        // Dog でない実体の変換は TypeError（#1034）。
        Assert.Equal(new object?[] { true, null, "TypeError1034", false, true }, Call(dog, "casts", New("Animal", "cat")));
    }

    // 代入式の型は右辺の型（設計 §4.3「代入式の値」: 式の値は右辺の値）。基底の型の格納先へ派生の実体を入れた代入式から、派生の
    // メンバーを読める。null の代入式の値は null。
    [Fact]
    public void 代入式の型は右辺の型()
    {
        Assert.Equal(new object?[] { 2d, true, true, null }, Call(New("Dog"), "assignedType"));
    }

    // Vector の concat の引数は型の無い残りの引数（Godot での起動の設計 §4.6。avmplus core/Vector.as:24-26・:69-71、Ruffle
    // VectorObject.as:153・vector.rs:163-205）。生成器は引数を受け手の Vector の型へ変換しない（原作 PlayScreen.as:1048 の
    // Vector.<Chara> へ Vector.<Npc> を足す形）。要素は受け手の要素型へ変換し、変換できない要素・参照の型でない Vector は TypeError #1034。
    [Fact]
    public void Vectorのconcatは派生の型のVectorを受けて要素を受け手の要素型へ変換する()
    {
        // 並びは length・[0] が自分・[1] が Puppy・[2] の null・Puppy の Vector へ Dog を足す誤り・int の Vector を足す誤り・pups の length。
        Assert.Equal(new object?[] { 3d, true, true, null, "TypeError1034", "TypeError1034", 2d }, Call(New("Dog"), "herd"));
    }

    // ---- 型の決まる条件の ToBoolean（ES3 9.2: 0・NaN・空文字列・null が偽）
    [Fact]
    public void 型の決まる条件はその型のToBoolean()
    {
        var rules = New("Rules");
        // 並びは if で真だった名前・条件演算子の int・Number・String・参照・Boolean（真なら 1）。
        Assert.Equal(new object?[] { "ixsru", 1d, 1d, 1d, 1d, 1d }, Call(rules, "truthy", 1, 0.5, "0", rules, 1u, true));
        Assert.Equal(new object?[] { "!s", 2d, 2d, 2d, 2d, 2d }, Call(rules, "truthy", 0, double.NaN, "", null, 0u, false));
        Assert.Equal(new object?[] { "i!s", 1d, 2d, 2d, 2d, 2d }, Call(rules, "truthy", -1, 0d, null, null, 0u, false));
    }

    // ---- 短絡と遅延（ES3 11.11・11.12）: 選ばれない側の式は評価しない。副作用（呼出しの回数）で確かめる。
    [Fact]
    public void 論理演算と条件演算子は選ばれない側を評価しない()
    {
        // 並びは hit(0)&&hit(1) の値・呼出しの数、hit("k")||hit(2)、hit(true)?hit("y"):hit("n")、Boolean どうしの no()&&yes()・yes()||no()、
        // 最後は条件の中の no()&&yes()（1 回）と yes()||no()（1 回。本体で +10）の後の数。
        Assert.Equal(new object?[] { 0d, 1d, "k", 2d, "y", 4d, false, 5d, true, 6d, 18d }, Call(New("Rules"), "lazy"));
    }

    // ---- 複合代入の受け手・添字は 1 回だけ評価し、呼出しは受け手 → 引数の左から（ES3 11.13.2・11.2.3・11.2.4）
    [Fact]
    public void 副作用のある受け手と添字は一回だけ評価し引数は左から評価する()
    {
        // 並びは self().n += 1 の後の n・呼出しの数、self().count++ の後の count・数、self().list[slot()] += 5 の後の要素・数、
        // self().pair(mark("a"),mark("b")) の評価の記録・結果・呼出しの数。
        Assert.Equal(new object?[] { 2d, 1d, 4d, 2d, 15d, 4d, "ab", "ab", 5d }, Call(New("Rules"), "once"));
    }

    // ---- 匿名関数（設計 §4.5）: 外側のローカルは同じ変数を見る（ループの中で作った関数も）。匿名関数のローカル・引数は外側の
    // ローカル・メンバーを隠す。入れ子は外の外のローカルも見える。匿名関数の中の try/catch。値のない return は undefined。
    [Fact]
    public void 匿名関数は外側の変数を共有しローカルと引数は外側を隠す()
    {
        var rules = New("Rules");
        // 並びは ループで作った 3 つの関数（同じ i。ループの後の 3）・引数 a とローカル total が外側を隠す関数・外側の a・外側の total（隠した
        // 関数は変えない）・入れ子（2*10+3+外側の a）・中の try/catch（null の受け手）・値のない return・外側の total へ書いた後・メンバーを隠すローカル。
        Assert.Equal(new object?[] { 3d, 3d, 3d, 10d, 1d, 0d, 24d, "c1009", Undefined, 7d, "local" }, Call(rules, "closures"));
        // ローカルがメンバーを隠した関数は、メンバーを変えない。
        Assert.Equal(3d, AsOps.Get(rules, "count"));
    }

    // 匿名関数の引数・ローカルが、クラスのメンバーと同じ名前のとき、匿名関数の中の名前は引数・ローカル（設計 §4.5「裸の名前の解決」:
    // ローカル → メンバーの順。ES3 10.1.4 のスコープの鎖）。メンバーは変わらない。
    [Fact]
    public void 匿名関数の引数とローカルはメンバーを隠す()
    {
        var rules = New("Rules");
        // 並びは 引数 count（メンバー count:int = 3 と同じ名前）へ書いて返す関数・ローカル log（メンバー log:String と同じ名前）へ書いて
        // 返す関数・メンバー count・メンバー log。
        Assert.Equal(new object?[] { 11d, "inner!", 3d, "" }, Call(rules, "lambdaHidesMember"));
        Assert.Equal(3d, AsOps.Get(rules, "count"));
        Assert.Equal("", AsOps.Get(rules, "log"));
    }

    // ---- ローカルの解決（設計 §4.5「裸の名前の解決」: ローカルが先）と var の巻き上げ
    [Fact]
    public void ローカルは型の名前を隠し引数と同名のvarは同じ変数()
    {
        // 並びは 初期化式のない同名の var の後の引数の値・初期化式のある再宣言の後・型の名前と同じ引数・型の名前と同じローカル。
        Assert.Equal(new object?[] { 5d, 6d, 5d, "local" }, Call(New("Rules"), "shadows", 5, 4));
        // ループの中の `var x:int;` は再初期化しない（1・2・3）。`var y:int = 0;` は毎回代入する（1・1・1）。最後は条件を省いた for を break で抜けた j。
        Assert.Equal(new object?[] { 1d, 1d, 2d, 1d, 3d, 1d, 5d }, Call(New("Rules"), "loopVars"));
    }

    // ---- 型の決まる String どうしの大小（ES3 11.8.5: 両方が文字列なら符号単位の順）・単項マイナス（ToNumber）・uint の折り返し
    [Fact]
    public void 型の決まるStringの大小と単項マイナスとuintの減算の折り返し()
    {
        // 並びは s1<s2・>・<=・>=（"10" と "9" は文字列の順で "10" が小さい）・-u（uint の 1 は -1。回らない）・-s1（"10" は -10）・
        // 0 の uint の w--（後置の文）・--z（前置の文）の後の値・負の int と uint の大小・-k。
        Assert.Equal(new object?[] { true, false, true, false, -1d, -10d, 4294967295d, 4294967295d, true, 1d },
            Call(New("Rules"), "typed", "10", "9", 1u, -1));
        Assert.Equal(new object?[] { false, true, false, true }, Call(New("Rules"), "typed", "b", "B", 0u, 0)[..4]);
    }

    // ---- 呼出しの引数と return は宣言型へ変換する（設計 §4.3「宣言型への格納」）
    [Fact]
    public void 引数とreturnは宣言型へ変換する()
    {
        // 並びは 引数（3.9 → int の 3、-1 → uint、5 → String、"x" → Boolean、"2.5" → Number）、return（-3.9 → int、-1 → uint、12 → String、
        // "" → Boolean、"0x10" → Number）、動的な値の引数（"7.9" → int の 7）、戻りのない関数の `return 式;` が評価した式の記録、その呼出しの値。
        Assert.Equal(new object?[] { 3d, 4294967295d, "5", true, 2.5, -3d, 4294967295d, "12", false, 16d, 7d, "q1", Undefined },
            Call(New("Rules"), "boundaries", "7.9"));
    }

    // ---- Runtime の型へのキャスト（その型の実体でなければ TypeError #1034。null はそのまま）と、Error の派生の catch
    [Fact]
    public void Runtimeの型へのキャストとErrorの派生のcatch()
    {
        var rules = New("Rules");
        Assert.Equal("sprite6", AsOps.Call(rules, "runtimeCast", New("Mover", 5d)));
        Assert.Equal("T1034", AsOps.Call(rules, "runtimeCast", rules));
        Assert.Equal("null", AsOps.Call(rules, "runtimeCast", (object?)null));
        // catch の節は宣言型で選ぶ: null の受け手は TypeError の節、Vector の範囲外は RangeError の節。
        Assert.Equal("ok", AsOps.Call(rules, "catches", 0));
        Assert.Equal("T1009", AsOps.Call(rules, "catches", 1));
        Assert.Equal("R1125", AsOps.Call(rules, "catches", 2));
    }

    // ---- クラスの値からの new（設計 §4.4: AsOps.Construct）
    [Fact]
    public void クラスの値からのnewはそのクラスの実体を作る()
    {
        Assert.Equal(new object?[] { true, true, 3d, false }, Call(New("Rules"), "construct"));
    }

    // ---- 文（while・for・break・continue・var の巻き上げ）
    [Fact]
    public void ループとbreakとcontinueとvarの巻き上げ()
    {
        var flow = New("Flow");
        Assert.Equal(new object?[] { 8d, 5d, 325d, 10d, 3d }, Call(flow, "loops", 10));
        Assert.Equal(new object?[] { 5d, "t", double.NaN, Undefined }, Call(flow, "hoisted", true));
        Assert.Equal(new object?[] { 6d, null, double.NaN, Undefined }, Call(flow, "hoisted", false));
    }

    // ---- 例外（設計 §4.5）: catch (e:Error) は AsError と、AS3 の Error に当たる C# の実行時の例外を受ける。finally は必ず通る。
    [Theory]
    [InlineData(0, "none", "tf")]
    [InlineData(1, "TypeError#1009", "tcf")]       // 型の決まる受け手が null（C# の NullReferenceException を包む）
    [InlineData(2, "TypeError#1010", "tcf")]       // 動的な受け手が undefined
    [InlineData(3, "RangeError#1125", "tcf")]      // Vector の範囲外
    [InlineData(4, "RangeError#1126", "tcf")]      // 固定長の Vector の push
    [InlineData(5, "ReferenceError#1069", "tcf")]  // dynamic でないクラスの宣言のない名前
    public void tryとcatchとfinally(int mode, string expected, string steps)
    {
        var flow = New("Flow");
        Assert.Equal(expected, AsOps.Call(flow, "guarded", mode));
        Assert.Equal(steps, AsOps.Get(flow, "steps"));
    }

    [Fact]
    public void forinはRuntimeの未実装の印を通しcatchはそれを受けない()
    {
        Assert.Throws<AsNotImplementedException>(() => AsOps.Call(New("Flow"), "enumerate", new AsArray()));
        Assert.Equal("ba", AsOps.Call(New("Flow"), "enumerate", new AsObject { ["b"] = 1, ["a"] = 2 }));
    }

    // ---- 動的な解決（設計 §4.4）
    [Fact]
    public void 動的な受け手のメンバーと添字と呼出し()
    {
        var target = New("Dyn");
        // 並びは x.count・x.twice(4)・x[key]・x["twice"](5)・x.constructor == Dyn・private の読取り・this[key]・this["twice"](6)。
        Assert.Equal(new object?[] { 3d, 8d, 3d, 10d, true, 1.5, 3d, 12d }, Call(New("Dyn"), "probe", target));
        // 書込みは宣言型へ変換する。複合代入・増減は読取りと書込み。
        Assert.Equal(new object?[] { 8d, "5", 9d }, Call(New("Dyn"), "mutate", target));
        Assert.Equal(8d, AsOps.Get(target, "count"));
    }

    [Fact]
    public void ArrayとVectorの添字は型の決まる受け手も動的な受け手も同じ要素を読み書きする()
    {
        // 並びは list[0]・list[Number の 2]・穴の list[3]・list.length・vec[1]・vec[Number]・vec[uint]・vec.length・動的な受け手の [1]・[0]・
        // list[`*` の 0]・vec[`*` の 0]・動的な受け手の length。
        Assert.Equal(new object?[] { 10d, null, Undefined, 5d, 9d, 80d, 9d, 3d, "c", 70d, 10d, 70d, 5d }, Call(New("Dyn"), "indexes", 2d, 1u, 0));
    }

    // ---- 関数の値（設計 §4.5）: メソッドクロージャ・匿名関数（外側のローカルとメンバーの捕捉・省略できる引数）・this は呼出しの受け手。
    [Fact]
    public void メソッドクロージャと匿名関数()
    {
        // 並びは fn(3)（フィールドの関数値）・local(4)・this.fn(5)・add(1)（既定値 10 と捕捉）・add(1,2)・戻りのない匿名関数・書き換えた count・
        // 同じ受け手と同じメソッドのクロージャの等しさ・別の関数との等しさ・jobs[0]() の this（Vector）・list[0](5) の this（Array）。
        Assert.Equal(new object?[] { 6d, 8d, 10d, 114d, 106d, Undefined, 50d, true, false, true, 6d }, Call(New("Dyn"), "functions"));
    }

    [Fact]
    public void Objectの実体とクラスの値とVector()
    {
        var dyn = New("Dyn");
        var objects = Call(dyn, "objects");
        Assert.Equal(new object?[] { 4d, 3d, Undefined, true }, objects[..4]);
        Assert.Same(AsClass.Of(dyn.GetType()), objects[4]);
        // 並びは length・[1]・push した [2]・固定長の length・入れ子から書いた要素・join・参照の要素の既定値・要素のメンバー・同じ型の変換は同じ実体・pop。
        Assert.Equal(new object?[] { 3d, 2.5, 4d, 3d, 6d, "p-q", null, 3d, true, 4d }, Call(dyn, "vectors"));
    }

    // ---- Runtime の型（plan §3 の契約）: 継承・構築・環境の差込み・静的メンバー・最上位の関数・String の受け手
    [Fact]
    public void Runtimeの型を継承したクラスは基底のメンバーを裸の名前で読み書きする()
    {
        // 並びは super() の前後の初期化の回数・x（5 を入れて ++）・y（+= 2）・読取り専用のプロパティ・`*` のプロパティ・上書きしたメソッド（既定値・引数）。
        Assert.Equal(new object?[] { 0d, 1d, 6d, 2d, "sprite", Undefined, "Mover0", "Mover2" }, Call(New("Mover", 5d), "where"));
    }

    // override の引数の既定値が基底の Runtime のメソッドと同じなら診断にならず（設計 §4.5。違うものは GeneratorDiagnosticTests の
    // Detune）、省略した引数は既定値になる。既定値の型は uint・Number・Boolean・String・null。
    [Fact]
    public void Runtimeのメソッドと同じ既定値のoverrideは型ごとに受理する()
    {
        Assert.Equal(new object?[] { 7d, 0.5, true, "w", null }, Call(New("Mover", 5d), "tuned"));
    }

    // 仮引数の型がインターフェースの Runtime のメソッド（BitmapData.draw の source: IBitmapDrawable の形）: 宣言から代入できる型
    // （基底の Runtime の型がそのインターフェースを実装する入力のクラス・this・null）はそのまま渡し、`*` は AsOps.Coerce で変換して渡す
    // （そのインターフェースの実体でなければ TypeError #1034。設計 §4.3「宣言型への格納」）。
    [Fact]
    public void インターフェースの仮引数は代入できる型をそのまま渡し動的な値は変換する()
    {
        var mover = New("Mover", 5d);
        Assert.Equal(new object?[] { "img_tin", "Mover", "null", 1034d }, Call(mover, "drawn", 5d));
        Assert.Equal(new object?[] { "img_tin", "Mover", "null", "Mover" }, Call(mover, "drawn", mover));
        var code = GeneratorCorpus.Results.Value["Mover.as"].Code!;
        Assert.Contains("@canvas.@draw(@canvas)", code);
        Assert.Contains("@canvas.@draw(this)", code);
        Assert.Contains("@canvas.@draw(null)", code);
        Assert.Contains("@canvas.@draw(__as3_R.AsOps.Coerce<global::As3Transpiler.Tests.StandIn.IBitmapDrawable>(@value))", code);
    }

    [Fact]
    public void Runtimeの型の構築と静的メンバーと最上位の関数は契約の形で解決する()
    {
        var mover = New("Mover", 5d);
        // 並びは Point のメソッドの結果・プロパティ・環境を差し込む構築・環境を差し込む静的メソッド・静的メソッド・定数・静的フィールドの書込み・
        // 環境を差し込む最上位の関数・最上位の関数・最上位の静的クラスのメソッドと定数・String の length・indexOf・substr・基底のメソッド（引数は派生）・
        // 派生の実体のメソッド・`*` のプロパティとの等価・読取り専用のプロパティ。
        Assert.Equal(new object?[]
        {
            3d, Math.Sqrt(32), 5d, true, 8d, "normal", "set", true, 2.5, 2d, 0.5, 4d, 2d, "bc", 5d, -5d, true, 5d,
        }, Call(mover, "api", "abcd"));
        Assert.Contains("moved 6", StandIn.AsGlobal.Traced);
    }

    // 組込みの値の受け手（plan §3 の契約 4）: プロパティ（[As3Property]）は静的クラスの `名前(受け手)`、メソッドを値として読む式は
    // 受け手に束縛した関数値（AsOps.Get）、メソッドの呼出しは静的クラスの `名前(受け手, 引数)`。
    [Fact]
    public void 組込みの値の受け手のプロパティは静的メソッドの呼出しでメソッドの値は束縛した関数値()
    {
        // 並びは text.length・`*` へ入れた text.toString の呼出し・text.toString()。
        Assert.Equal(new object?[] { 4d, "abcd", "abcd" }, Call(New("Mover", 5d), "textMembers", "abcd"));
        var code = GeneratorCorpus.Results.Value["Mover.as"].Code!;
        Assert.Contains(".AsString.@length(@text)", code);
        Assert.Matches(@"\.AsOps\.Get\([^;]*@text[^;]*, ""toString""\)", code);
        Assert.Contains(".AsString.@toString(@text)", code);
    }

    // ---- 正規表現リテラル（設計 §4.6）: Runtime の RegExp の構築（パターンは原文のまま、フラグは frontend の regexFlags）。
    // 期待値は RegExpTests と同じ根拠（avmplus の split・replace の手順）。
    [Fact]
    public void 正規表現リテラルはRuntimeのRegExpをパターンとフラグで構築する()
    {
        // 並びは 桁区切りの置換（BankDialog.as:75 の形）・`\n|\r` の split・動的な受け手の split の要素の数・`{n}` の置換の後の `\/` の split。
        // `/+/g`（Main.as:1773 の形。作るだけで照合しない）は構築できる。
        var result = Call(New("Mover", 5d), "regex", "1234567_8,9");
        Assert.Equal("1,234,567_8,9", result[0]);
        Assert.Equal(new object?[] { "a", "b", "c" }, GeneratorCorpus.Elements(result[1]));
        Assert.Equal(3d, result[2]);
        Assert.Equal(new object?[] { "x", "x" }, GeneratorCorpus.Elements(result[3]));
        var code = GeneratorCorpus.Results.Value["Mover.as"].Code!;
        Assert.Contains(@"new __as3_R.@RegExp(""(\\d)(?=(\\d{3})+(?!\\d))"", ""g"")", code);
        Assert.Contains(@"new __as3_R.@RegExp(""\\n|\\r"", """")", code);
        Assert.Contains(@"new __as3_R.@RegExp(""+"", ""g"")", code);
    }

    // プレイヤー単位の状態を持つ静的メンバー（plan §3 の契約 6 の読み替え）は、環境の同じ名前のプロパティの実体で読み書きする。
    [Fact]
    public void プレイヤー単位の静的メンバーは環境の同じ名前のプロパティで読み書きする()
    {
        Assert.Equal("auto", AsOps.Call(New("Mover", 5d), "cursor", "auto"));
        Assert.Contains(new CursorWrite("auto"), _environment.Records);
        Assert.Contains("this.__as3_environment.@Mouse.@cursor = @value", GeneratorCorpus.Results.Value["Mover.as"].Code);
    }

    // 実体の追加の名前は `this.名前`（getproperty・setproperty）。裸の名前は実体の追加の名前を引かない（ABC の findproperty は this の
    // スコープを型の宣言だけで引く。avmplus core/MethodEnv.cpp :1345-1378。設計 §4.5）ので、dynamic なクラスの裸の宣言のない名前は
    // 一覧に無ければ診断（GeneratorDiagnosticTests の Drift）。
    [Fact]
    public void dynamicなクラスは宣言のない名前を実体ごとの表で持つ()
    {
        // 並びは this.extra（5 に += 1）・this.more・無い名前・基底のフィールド・基底の初期化の回数。
        Assert.Equal(new object?[] { 6d, 6d, Undefined, 1d, 1d }, Call(New("Clip"), "read"));
        Assert.Contains("__as3_R.AsOps.Set(this, \"extra\", (object)5d)", GeneratorCorpus.Results.Value["Clip.as"].Code);
        Assert.Contains("[__as3_R.As3Dynamic]\npublic class @Clip", GeneratorCorpus.Results.Value["Clip.as"].Code);
    }

    // dynamic は継承されない（設計 §4.4）: MovieClip（dynamic）を継承する dynamic でないクラスの実体は、宣言のない名前を持てない。
    // 動的な受け手からの読取りは ReferenceError #1069、書込みは #1056。宣言型が MovieClip の受け手は動的なアクセスになり（MovieClip
    // 自身は dynamic）、実体の型で同じ結果になる。
    [Fact]
    public void dynamicでない派生の実体は宣言のない名前を持てない()
    {
        Assert.Equal(new object?[] { 1069d, 1056d, 1069d }, Call(New("Sealed"), "read"));
        Assert.DoesNotContain("As3Dynamic", GeneratorCorpus.Results.Value["Sealed.as"].Code);
    }

    // ---- 資産のクラス（設計 §4.5・§4.7）: 空のクラスとして生成し、dynamic の印を付け、Embed をヘッダに記録する。
    [Fact]
    public void 資産のクラスは基底の初期化の本体へ引数を渡す空のクラスとして生成する()
    {
        var result = GeneratorCorpus.Results.Value["img_tin.as"];
        Assert.Equal(Translation.FileClassification.Asset, result.Classification);
        Assert.Contains("[__as3_R.As3Dynamic]\npublic class @img_tin : global::As3Transpiler.Tests.StandIn.BitmapData", result.Code);
        Assert.Contains("// クラスEmbed（img_tin.as:5）を生成物へ含めない: source=\"/_assets/assets.swf\" symbol=\"symbol7\"", result.Code);
        var image = (StandIn.BitmapData)New("img_tin", 4, 3);
        Assert.Equal((4, 3), (image.width, image.height));
        Assert.Same(_environment, image.__as3_environment);
        // 宣言のない名前は実体ごとの表へ入る。
        AsOps.Set(image, "note", "n");
        Assert.Equal("n", AsOps.Get(image, "note"));
    }

    // ---- 宣言のない裸の名前（設計 §4.7）。原作 SWF の AccessClass の命令: 代入は findproperty + setproperty、読取りは getlex
    // （findpropstrict + getproperty）。行き着くのはスクリプトのグローバルオブジェクトの動的なプロパティ（avmplus core/MethodEnv.cpp
    // findproperty・findglobalproperty）で、呼出し・実体をまたいで残り、代入の前の読取りは ReferenceError #1065。この扱いにするのは、
    // 確認済みの一覧（GeneratorCorpus.ScriptGlobals）にある名前だけ。
    [Fact]
    public void 一覧にある宣言のない裸の名前はスクリプトのグローバルで実体と呼出しをまたいで残る()
    {
        var first = New("Lexical");
        Assert.Equal(3d, AsOps.Call(first, "write", 3));
        Assert.Equal(3d, AsOps.Call(New("Lexical"), "read"));                 // 同じ環境の別の実体
        Assert.Equal("local", AsOps.Call(first, "local"));                    // 同じ名前の var のある関数ではローカル
        Assert.Equal(3d, AsOps.Call(first, "read"));
        // 外側の関数の var を、内側の匿名関数が代入する: 外側のローカルへの代入で、グローバルは変わらない。
        Assert.Equal("inner", AsOps.Call(first, "capture"));
        Assert.Equal(3d, AsOps.Call(first, "read"));
        // 別の環境（別のプレイヤー）のグローバルは別。代入の前の読取りは #1065。
        var other = GeneratorCorpus.New(new FlashEnvironment(), "Lexical");
        Assert.Equal(1065, Assert.Throws<AsReferenceError>(() => AsOps.Call(other, "read")).errorID);
        // 複合代入は、旧値の読取り → 演算 → 代入。代入式の値は右辺の値。
        Assert.Equal(new object?[] { 9d, 9d, "x", "x" }, Call(first, "update"));
        Assert.Equal(1065, Assert.Throws<AsReferenceError>(() => AsOps.Call(first, "early")).errorID);
        AsOps.Call(first, "late");
        Assert.Equal(1d, AsOps.Call(first, "early"));
        // 匿名関数の中の宣言のない名前も、同じスクリプトのグローバル。値は動的な値で、型の決まる格納先へは変換する。
        Assert.Equal(7d, AsOps.Call(first, "inner"));
        Assert.Equal(13d, AsOps.Call(first, "typed"));
        // 一覧にあって、どこにも代入のない名前の読取りも、スクリプトのグローバルの読取り（必ず #1065）。線引きは代入の有無ではなく一覧。
        Assert.Equal(1065, Assert.Throws<AsReferenceError>(() => AsOps.Call(first, "never")).errorID);
        var result = GeneratorCorpus.Results.Value["Lexical.as"];
        Assert.Contains("// 宣言のない裸の名前（スクリプトのグローバルオブジェクトの動的なプロパティ。設計 §4.7）: count loose nested other phantom tally unset",
            result.Code!);
        Assert.Equal(new[] { "count", "loose", "nested", "other", "phantom", "tally", "unset" }, result.ScriptGlobals);
        // capture の中の loose は、外側の関数のローカル（匿名関数の中の代入も、捕捉したローカルへの代入）。
        Assert.Contains("@loose = (object)(\"inner\");", result.Code!);
        // ほかのファイルは、一覧に名前が無い。
        Assert.Empty(GeneratorCorpus.Results.Value["Values.as"].ScriptGlobals);
    }

    // ---- E4X のフィルター（設計 §4.6・Godot での起動の設計 §4.3）。対象が XML・XMLList でなければ TypeError #1123（checkfilter）。
    // 述語は要素を受け取るラムダで、@名前 は要素からの検索、ローカルと this はラムダの外の束縛。
    [Fact]
    public void フィルターは対象を確かめ述語を要素ごとのラムダにする()
    {
        var sift = New("Sift");
        Assert.Equal(1123, Assert.Throws<AsTypeError>(() => AsOps.Call(sift, "plain", "text")).errorID);
        // 生成物が渡す数値の箱は double で、型の名前は Number（avmplus の toTraits は、整数の値も number_itraits）。
        Assert.Equal("Error #1123: Filter operator not supported on type Number.", Assert.Throws<AsTypeError>(() => AsOps.Call(sift, "plain", 5)).message);
        Assert.Equal(1010, Assert.Throws<AsTypeError>(() => AsOps.Call(sift, "pick", new AsObject(), 1)).errorID);   // source.item が undefined
        var doc = new XML("<r><item id='1' kind='A'/><item id='2' kind='A'/><item id='1' kind='B'/></r>");
        Assert.Equal(2d, AsOps.Call(AsOps.Call(sift, "plain", AsOps.Get(doc, "item")), "length"));
        var picked = AsOps.Call(sift, "pick", doc, 1);
        Assert.Equal(1d, AsOps.Call(picked, "length"));
        Assert.Same(AsOps.GetIndex(AsOps.Get(doc, "item"), 0d), AsOps.GetIndex(picked, 0d));
        var code = GeneratorCorpus.Results.Value["Sift.as"].Code!;
        // 述語は、要素（__as3_eN）を受け取るラムダ。@名前 は要素からの検索、ローカル（@local）と this（this.@want）はラムダの外の束縛で、
        // 要素を通さない。
        var lambda = System.Text.RegularExpressions.Regex.Match(code, @"__as3_R\.AsOps\.Filter\(__as3_R\.AsOps\.Get\(@source, ""item""\), (__as3_e\d+) => (.*)\);\n");
        Assert.True(lambda.Success, code);
        var item = lambda.Groups[1].Value;
        Assert.Equal($"(__as3_R.AsOps.Eq(__as3_R.AsOps.FilterAttribute({item}, \"id\"), @local) && "
            + $"__as3_R.AsOps.Eq(__as3_R.AsOps.FilterAttribute({item}, \"kind\"), (object)(this.@want)))", lambda.Groups[2].Value);
    }

    // 型 XML の受け手（設計 §4.4「宣言のない名前を自分で受ける型」）: メンバーの読取りと書込みは、宣言のメソッドと同じ名前でも動的な解決へ
    // 回す（E4X の [[Get]]・[[Put]] が先。avmplus core/Toplevel.cpp getproperty :627-634・setproperty_b :743-751）。呼出しは宣言の
    // メソッド（core/instr.cpp callprop_b :28-29）。
    [Fact]
    public void 型XMLの受け手の読取りと書込みは動的な解決へ回し呼出しは宣言のメソッド()
    {
        var sift = New("Sift");
        var xml = new XML("<r><length>L</length><mapdata>M</mapdata></r>");
        AsOps.Call(sift, "put", xml);
        Assert.Equal(("1", "2"), (AsOps.CoerceString(AsOps.Get(xml, "seed")), AsOps.CoerceString(AsOps.Get(xml, "child"))));
        Assert.Equal("L", AsOps.CoerceString(AsOps.Call(sift, "method", xml)));
        Assert.Equal("M", AsOps.CoerceString(AsOps.Call(sift, "named", xml)));
        Assert.Equal(1d, AsOps.Call(sift, "count", xml));
        var code = GeneratorCorpus.Results.Value["Sift.as"].Code!;
        Assert.Contains("__as3_R.AsOps.Set((object)(@doc), \"seed\", (object)1d);", code);
        Assert.Contains("__as3_R.AsOps.Set((object)(@doc), \"child\", (object)2d);", code);
        Assert.Contains("return __as3_R.AsOps.Get((object)(@doc), \"length\");", code);
        Assert.Contains("return __as3_R.AsOps.Get((object)(@doc), \"mapdata\");", code);
        Assert.Contains("return @doc.@length();", code);
    }

    // ---- 通信の型（plan 2026-12-06-online-server-phase0 §1.1）: URLLoaderDataFormat・dataFormat・4 つの事象を生成物が引き、偽の通信の口で
    // POST の本文・応答の decode・失敗・close が届く（規則の値は NetPortTests）。
    [Fact]
    public void 通信の型とメンバーを生成物が引きPOSTの応答と失敗とcloseが届く()
    {
        var net = new FakeNet();
        var environment = new FlashEnvironment { Net = net };
        var wire = GeneratorCorpus.New(environment, "Wire");
        AsOps.Call(wire, "send", "http://127.0.0.1:8080/", "ping");
        var sent = Assert.Single(net.Sent);
        Assert.Equal(("http://127.0.0.1:8080/wire.cgi", "POST", "kind=ping&note=a%20b"), (sent.Url, sent.Method, System.Text.Encoding.UTF8.GetString(sent.Body)));
        environment.__as3_CompleteNet(new FlashNetResponse(101, 200, System.Text.Encoding.UTF8.GetBytes("kind=ping&reply=%E3%81%8A")));
        AsOps.Call(wire, "send", "http://127.0.0.1:8080/", "again");
        environment.__as3_CompleteNet(new FlashNetResponse(102, 0, null));
        AsOps.Call(wire, "send", "http://127.0.0.1:8080/", "late");
        AsOps.Call(wire, "stop");
        environment.__as3_CompleteNet(new FlashNetResponse(103, 200, System.Text.Encoding.UTF8.GetBytes("kind=late")));
        Assert.Equal(new object?[] { "open", "done ping お", "fail" }, GeneratorCorpus.Elements(AsOps.Get(wire, "seen")));
        Assert.Equal(new[] { 103 }, net.Cancelled);
    }

    // ---- 生成物の形（設計 §4.5）
    [Fact]
    public void 生成物はprivate以外をpublicにしメソッドをvirtualとoverrideにする()
    {
        var animal = GeneratorCorpus.Results.Value["Animal.as"].Code!;
        Assert.Contains("public string @log = \"\";", animal);
        Assert.Contains("public int @legs = 4;", animal);          // protected は public
        Assert.Contains("private int @secret = 7;", animal);
        Assert.Contains("public virtual string @speak(int @times = 1)", animal);
        Assert.Contains("private string @whisper(int @times)", animal);
        Assert.Contains("public static @Animal __as3_new_Animal(__as3_R.FlashEnvironment __as3_environment, string @kind, int @count = 4)", animal);
        Assert.Contains("protected void __as3_construct_Animal(string @kind, int @count = 4)", animal);
        var dog = GeneratorCorpus.Results.Value["Dog.as"].Code!;
        Assert.Contains("public class @Dog : global::As3Transpiler.Generated.@Animal", dog);
        Assert.Contains("public override string @speak(int @times = 1)", dog);
        Assert.Contains("this.__as3_construct_Animal(\"dog\");", dog);
        // コンストラクターのないクラスは、引数なしの初期化の本体を補い、基底の初期化を呼ぶ。
        var puppy = GeneratorCorpus.Results.Value["Puppy.as"].Code!;
        Assert.Contains("protected void __as3_construct_Puppy()", puppy);
        Assert.Contains("this.__as3_construct_Dog();", puppy);
        // 生成物は入力ごとに決定的（同じ入力から同じ出力）。
        var again = GeneratorCorpus.Translator().TranslateSet(GeneratorCorpus.Results.Value.Keys.Select(k => GeneratorCorpus.Asts.Value[k]).ToArray(),
            GeneratorCorpus.Globals(GeneratorCorpus.ScriptGlobals));
        Assert.Equal(GeneratorCorpus.Results.Value.Values.Select(r => r.Code), again.Select(r => r.Code));
    }
}
