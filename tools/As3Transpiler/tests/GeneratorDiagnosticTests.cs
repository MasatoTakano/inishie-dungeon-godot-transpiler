using System.Text.Json.Nodes;
using As3Transpiler.Runtime;
using As3Transpiler.Translation;
using Xunit;

namespace As3Transpiler.Tests;

// 生成器の診断（設計 §4.8）。未対応の構文・解決できない名前・Runtime に無い Flash のメンバーを、文単位で回復しながら全件集める。
// 診断のあるファイルは生成物を持たない。入力は GeneratorCorpus.Rejected（同じ frontend の起動で解析する）。
[Collection(FrontendCollection.Name)]
public sealed class GeneratorDiagnosticTests
{
    private static IReadOnlyList<FileResult> Translate(params string[] keys) => Translate("", keys);

    // globals は、宣言のない裸の名前の一覧（設計 §4.7。ScriptGlobalList の形）。
    private static IReadOnlyList<FileResult> Translate(string globals, string[] keys) =>
        GeneratorCorpus.Translator().TranslateSet(keys.Select(k => GeneratorCorpus.Asts.Value[k]).ToArray(), GeneratorCorpus.Globals(globals));

    [Fact]
    public void 診断は文単位で回復して全件を原文の位置順に集め生成物を持たない()
    {
        var result = Assert.Single(Translate("Broken.as"));
        Assert.False(result.Success);
        Assert.Null(result.Code);
        Assert.Equal("Broken.g.cs", result.FileName);
        Assert.Equal(new[]
        {
            ("ExternalApi.UnregisteredType", "Unknown", 9),                 // Runtime に無い宣言型（その変数の使用は、動的な値として診断しない）
            ("ExternalApi.UnregisteredType", "Gizmo", 10),                 // import しただけでは診断せず、使った箇所で数える
            ("LanguageRule.FieldInitializer", "int Op_AddID", 11),          // 定数リテラルでないフィールド初期化式
            ("LanguageRule.UnsupportedNode", "StaticID", 12),               // static は原作に 0 件
            ("ExternalApi.UnregisteredType", "Missing", 22),
            // 裸の名前は、継承の鎖の先の Runtime の型のメンバー。Runtime に足りないメンバーへの裸の代入は、スクリプトのグローバルに
            // せず診断にする（一覧に無い名前。詳細に「裸の名前への代入」）。
            ("ExternalApi.UnregisteredMember", "Sprite.rotation（裸の名前への代入）", 23),
            ("ExternalApi.UnregisteredMember", "Sprite.vanish", 24),
            ("ExternalApi.UnregisteredMember", "Sprite.parseInt", 25),      // AsGlobal に無い最上位の関数も、解決できない裸の名前
            ("ExternalApi.UnregisteredMember", "String.toUpperCase", 26),   // String の受け手（AsString に無い）
            ("ExternalApi.UnregisteredMember", "BlendMode.MISSING", 27),
            ("ExternalApi.ReadOnly", "BlendMode.NORMAL", 28),
            ("ExternalApi.UnregisteredMember", "Sprite.undeclared（裸の名前への代入）", 29),    // 別の関数の var も、この関数では解決できない裸の名前
            ("ExternalApi.UnregisteredMember", "Sprite.describe/2", 30),    // 引数の数で呼べるものがない
            ("ExternalApi.UnregisteredConstructor", "Sprite/0", 31),
            ("LanguageRule.UnsupportedNode", "DoWhileLoopID", 32),
            ("LanguageRule.ClassCast", "Array", 36),
            ("LanguageRule.UnsupportedExpression", "入力のクラスの静的アクセス", 37),
            ("Declaration.DuplicateLocal", "twin", 44),
            ("Declaration.Override", "nothing", 48),
        }, result.Diagnostics.Select(d => (d.Code.Id, d.Detail, d.Line)));
        Assert.All(result.Diagnostics, d => Assert.Equal("Broken.as", d.Source));
        Assert.All(result.Diagnostics, d => Assert.False(d.Code.Fatal));
        Assert.Equal("Runtime に無いメンバーです: Sprite.rotation（裸の名前への代入。基底のメンバーでなければ、宣言のない裸の名前の一覧〔--script-globals〕に無い名前）",
            result.Diagnostics.Single(d => d.Line == 23).Message);
        Assert.Empty(result.ScriptGlobals);
    }

    [Fact]
    public void 解決できない基底は継承の位置だけを診断しそのメンバーは診断しない()
    {
        var result = Assert.Single(Translate("Orphan.as"));
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(("ExternalApi.UnregisteredType", "GlowFilter", 5), (diagnostic.Code.Id, diagnostic.Detail, diagnostic.Line));
        Assert.Equal("Orphan.as:5:32: ExternalApi.UnregisteredType: Runtime に無い型です: GlowFilter", diagnostic.ToString());
    }

    // dynamic は継承されない（設計 §4.4）: MovieClip（dynamic）を継承する dynamic でないクラスの宣言のない名前は、動的なアクセスに
    // せず診断にする（AS3 では、`this.名前` への代入が ReferenceError #1056、読取りと呼出しが #1069）。裸の名前への代入（16 行の
    // `other = 3`）は、AS3 では this のメンバーではなくスクリプトのグローバルオブジェクトの動的なプロパティを作る式（設計 §4.7）で、
    // 宣言のない裸の名前の確認済みの一覧に無い名前なので診断（Runtime に足りないメンバーへの代入と見分けられない）。同じ入力で、
    // 可変長の引数（frontend は ArgumentRestID で出す。受理する NodeID に無い）、識別名 `_`、基底の Runtime のメソッドと既定値の違う
    // override も確かめる。
    [Fact]
    public void dynamicでないクラスの宣言のない名前と可変長の引数と識別名の下線は診断()
    {
        var result = Assert.Single(Translate("Shell.as"));
        Assert.Null(result.Code);
        Assert.Equal(new[]
        {
            ("LanguageRule.Identifier", "_", 7),
            ("LanguageRule.UnsupportedNode", "ArgumentRestID", 9),
            ("ExternalApi.UnregisteredMember", "MovieClip.other（裸の名前への代入）", 16),
            ("ExternalApi.UnregisteredMember", "MovieClip.ghost", 17),
            ("ExternalApi.UnregisteredMember", "MovieClip.more", 18),
            ("LanguageRule.UnsupportedNode", "ArgumentRestID", 19),
            ("ExternalApi.UnregisteredMember", "MovieClip.missing", 23),
            ("LanguageRule.OptionalParameter", "describe", 26),
        }, result.Diagnostics.Select(d => (d.Code.Id, d.Detail, d.Line)));
    }

    // override の引数の既定値が基底と違うと、C# は呼ぶ側の静的な型の既定値を埋め込むので値が変わる（AS3 は実行時のメソッドの既定値）。
    // 既定値が同じ override（引数なしの init）は診断しない。
    [Fact]
    public void 基底と既定値の違うoverrideは診断()
    {
        var results = Translate("Animal.as", "Dog.as", "Puppy.as", "Stray.as");
        Assert.All(results.Take(3), result => Assert.True(result.Success));
        var diagnostic = Assert.Single(results[3].Diagnostics);
        Assert.Equal(("LanguageRule.OptionalParameter", "speak", 5), (diagnostic.Code.Id, diagnostic.Detail, diagnostic.Line));
        Assert.Equal("override の引数の既定値が基底と違います: speak", diagnostic.Message);
    }

    // 基底の Runtime のメソッドの既定値（Literals.Default）の型ごとの枝: uint・Number・Boolean・String・null の既定値が違う override は、
    // どれも診断（同じ既定値の override は GeneratorRuleTests の Mover）。
    [Fact]
    public void Runtimeのメソッドと既定値の違うoverrideは型ごとに診断()
    {
        var result = Assert.Single(Translate("Detune.as"));
        Assert.Null(result.Code);
        Assert.Equal(new[]
        {
            ("LanguageRule.OptionalParameter", "tuneMask", 7),
            ("LanguageRule.OptionalParameter", "tuneRatio", 12),
            ("LanguageRule.OptionalParameter", "tuneOn", 17),
            ("LanguageRule.OptionalParameter", "tuneWord", 22),
            ("LanguageRule.OptionalParameter", "tuneNone", 27),
        }, result.Diagnostics.Select(d => (d.Code.Id, d.Detail, d.Line)));
    }

    // 値として使う前置の増減（設計 §4.3）: 格納先が int・uint（ローカル・フィールド・Vector の要素）のものは診断。式の値の根拠が割れる
    // （ES3 11.4.4・11.4.5 は格納の前の値。Royale 0.9.12 の ABCGeneratingReducer は、int のローカルが格納した値〔inclocal_i の後の
    // getlocal。:5244-5251〕、uint のローカル〔:5260-5268〕・メンバー〔:5201-5229〕・添字〔:5161-5199〕が格納の前の値）うえ、原作に
    // 0 件で原作の SWF の命令で確かめられない。文としての前置（21〜24 行・for の更新）、後置、Number と動的な格納先の前置（29 行）は
    // 診断にならない。
    [Fact]
    public void 値として使うintとuintの前置の増減は診断()
    {
        var result = Assert.Single(Translate("Steps.as"));
        Assert.Null(result.Code);
        Assert.Equal(new[]
        {
            ("LanguageRule.UnsupportedExpression", "整数の前置の増減の値", 16),   // int のローカル
            ("LanguageRule.UnsupportedExpression", "整数の前置の増減の値", 17),   // uint のローカル
            ("LanguageRule.UnsupportedExpression", "整数の前置の増減の値", 18),   // int のフィールド（裸の名前）
            ("LanguageRule.UnsupportedExpression", "整数の前置の増減の値", 19),   // uint のフィールド（this.）
            ("LanguageRule.UnsupportedExpression", "整数の前置の増減の値", 20),   // int の Vector の要素
        }, result.Diagnostics.Select(d => (d.Code.Id, d.Detail, d.Line)));
        Assert.Equal("値として使う int の前置の増減は未対応です。", result.Diagnostics[0].Message);
        Assert.Equal("値として使う uint の前置の増減は未対応です。", result.Diagnostics[1].Message);
    }

    // E4X のフィルター（設計 §4.6）の述語の中で、ローカルでない名前（ABC では with のスコープを先に引く実行時の検索。avmplus
    // core/MethodEnv.cpp findproperty :1331-1343）・入れ子のフィルター・匿名関数と、述語の外の @名前 は、原作に 0 件で規則を置いて
    // いない。ローカルでない名前は、裸の識別子・裸の呼出しのほか、静的な受け手の型名・is の右辺・Vector.<T> の構築と変換・正規表現
    // リテラル（RegExp）。宣言のない裸の名前（設計 §4.7）は、確認済みの一覧にある名前（loose）だけがスクリプトのグローバルで、その
    // 増減・呼出し・for-in の変数は診断。一覧に無い名前（stray・unknown）は、代入があっても診断（代入先は詳細に「裸の名前への代入」）。
    [Fact]
    public void フィルターの中のローカルでない名前と規則のない宣言のない名前の形は診断()
    {
        var result = Assert.Single(Translate("Sieve.as loose", new[] { "Sieve.as" }));
        Assert.Null(result.Code);
        Assert.Equal(new[]
        {
            ("LanguageRule.UnsupportedExpression", "フィルターの中の裸の名前", 9),    // メンバー
            ("LanguageRule.UnsupportedExpression", "フィルターの中の裸の名前", 10),   // 最上位の名前の呼出し
            ("LanguageRule.UnsupportedExpression", "入れ子のフィルター", 11),
            ("LanguageRule.UnsupportedExpression", "フィルターの外の属性", 12),
            ("LanguageRule.UnsupportedExpression", "フィルターの中の裸の名前", 13),   // 静的な受け手の型名（メソッドの呼出し）
            ("LanguageRule.UnsupportedExpression", "フィルターの中の裸の名前", 14),   // 静的な受け手の型名（定数の読取り）
            ("LanguageRule.UnsupportedExpression", "フィルターの中の裸の名前", 15),   // is の右辺
            ("LanguageRule.UnsupportedExpression", "フィルターの中の裸の名前", 16),   // new Vector.<T>()
            ("LanguageRule.UnsupportedExpression", "フィルターの中の裸の名前", 17),   // Vector.<T>(x)
            ("LanguageRule.UnsupportedExpression", "フィルターの中の匿名関数", 18),
            ("LanguageRule.UnsupportedExpression", "フィルターの中の裸の名前", 19),   // 正規表現リテラル
            ("LanguageRule.UnsupportedExpression", "宣言のない名前の増減", 20),
            ("LanguageRule.UnsupportedExpression", "宣言のない名前の呼出し", 22),
            ("LanguageRule.UnsupportedExpression", "宣言のない名前の for-in の変数", 23),
            ("ExternalApi.UnresolvedIdentifier", "stray（裸の名前への代入）", 26),
            ("ExternalApi.UnresolvedIdentifier", "stray（裸の名前への代入）", 27),
            ("ExternalApi.UnresolvedIdentifier", "unknown", 28),
        }, result.Diagnostics.Select(d => (d.Code.Id, d.Detail, d.Line)));
        Assert.Equal(new[] { "limit", "String", "Math", "Math", "Sieve", "Vector.<int>", "Vector.<int>", "RegExp" },
            result.Diagnostics.Where(d => d.Detail == "フィルターの中の裸の名前").Select(d => d.Message.Split(": ")[1]));
        // 一覧を渡さなければ、loose も一覧に無い名前（代入は診断。増減も代入先の診断）。
        var bare = Assert.Single(Translate("Sieve.as"));
        Assert.Equal(new[] { ("ExternalApi.UnresolvedIdentifier", "loose（裸の名前への代入）", 20), ("ExternalApi.UnresolvedIdentifier", "loose（裸の名前への代入）", 21),
                ("ExternalApi.UnresolvedIdentifier", "loose", 22), ("ExternalApi.UnresolvedIdentifier", "loose（裸の名前への代入）", 23) },
            bare.Diagnostics.Where(d => d.Line is >= 20 and <= 25).Select(d => (d.Code.Id, d.Detail, d.Line)));
    }

    // dynamic なクラスの裸の宣言のない名前（設計 §4.5）: ABC の findproperty は、this のスコープを型の宣言だけで引き、実体の動的な
    // プロパティを引かない（avmplus core/MethodEnv.cpp :1345-1378）ので、dynamic でないクラスと同じくスクリプトのグローバルへ行く。
    // 実体の追加の名前（AsOps.Get・Set(this, 名前)）にせず、一覧に無ければ診断。`this.名前`（12・13 行）は実体の追加の名前で、診断に
    // ならない。一覧にあれば、dynamic でないクラスと同じくスクリプトのグローバル。
    [Fact]
    public void dynamicなクラスの裸の宣言のない名前は実体の追加の名前にせず一覧に無ければ診断()
    {
        var result = Assert.Single(Translate("Drift.as"));
        Assert.Null(result.Code);
        Assert.Equal(new[]
        {
            ("ExternalApi.UnregisteredMember", "MovieClip.extra（裸の名前への代入）", 9),
            ("ExternalApi.UnregisteredMember", "MovieClip.extra（裸の名前への代入）", 10),
            ("ExternalApi.UnregisteredMember", "MovieClip.ghost", 11),
            ("ExternalApi.UnregisteredMember", "MovieClip.absent", 13),
        }, result.Diagnostics.Select(d => (d.Code.Id, d.Detail, d.Line)));
        var listed = Assert.Single(Translate("Drift.as extra\nDrift.as absent", new[] { "Drift.as" }));
        Assert.Equal(("ExternalApi.UnregisteredMember", "MovieClip.ghost", 11), Assert.Single(listed.Diagnostics.Select(d => (d.Code.Id, d.Detail, d.Line))));
        Assert.Equal(new[] { "absent", "extra" }, listed.ScriptGlobals);
    }

    // 代入先の裸の名前も、読取り（Identifier）と同じ順で引く（設計 §4.7）: ローカル → 自クラスと基底のメンバー → 型・最上位の名前 →
    // 宣言のない裸の名前の一覧。型・最上位の名前（入力のクラス・Runtime の型・AsGlobal のメンバー・NaN ほか）への代入・複合代入・増減は、
    // 一覧に同じ名前があっても SetLex にせず診断（LanguageRule.AssignmentTarget。AS3 のコンパイラーが受けない形で、原作に 0 件）。
    // 診断のあるファイルは一覧の名前の確認をしない（生成物を持たない）ので、一覧の行は Input.ScriptGlobals（使われない名前）にならない。
    [Fact]
    public void 型と最上位の名前への代入は一覧に同じ名前があっても診断()
    {
        var result = Assert.Single(Translate("Rebind.as trace\nRebind.as Rebind\nRebind.as NaN", new[] { "Rebind.as" }));
        Assert.Null(result.Code);
        Assert.Equal(new[]
        {
            ("LanguageRule.AssignmentTarget", "trace", 7),
            ("LanguageRule.AssignmentTarget", "trace", 8),
            ("LanguageRule.AssignmentTarget", "trace", 9),
            ("LanguageRule.AssignmentTarget", "Rebind", 10),
            ("LanguageRule.AssignmentTarget", "Math", 11),
            ("LanguageRule.AssignmentTarget", "NaN", 12),
        }, result.Diagnostics.Select(d => (d.Code.Id, d.Detail, d.Line)));
        Assert.All(result.Diagnostics, d => Assert.StartsWith("型・最上位の名前へは代入できません: ", d.Message));
        Assert.Empty(result.ScriptGlobals);
    }

    // 宣言のない裸の名前の確認済みの一覧（設計 §4.7）は入力の組と対で、合わない行は入力の誤り（即時失敗）: 入力に無いファイル・変換
    // 対象外（Flex）のファイル・生成に成功したファイルで宣言のない裸の名前として使われなかった名前（メンバーに解決された・原文に無い）。
    [Fact]
    public void 一覧が入力と合わなければ入力の誤りで即時に全体を失敗にする()
    {
        (string Source, int Line, string Detail, string Message)[] Fail(string globals, params string[] keys)
        {
            var error = Assert.Throws<TranslationException>(() => Translate(globals, keys));
            Assert.True(error.Fatal);
            Assert.All(error.Diagnostics, d => Assert.Equal(("Input.ScriptGlobals", 1), (d.Code.Id, d.Column)));
            return error.Diagnostics.Select(d => (d.Source, d.Line, d.Detail, d.Message)).ToArray();
        }

        // 入力に無いファイルと、変換対象外（Flex）のファイル。位置は一覧の行。
        Assert.Equal(new[]
        {
            ("globals.txt", 2, "Lexical.as", "宣言のない裸の名前の一覧のファイルが、入力（変換の対象）にありません: Lexical.as"),
            ("globals.txt", 4, "mx/pack/Zip.as", "宣言のない裸の名前の一覧のファイルが、入力（変換の対象）にありません: mx/pack/Zip.as"),
        }, Fail("# 見出し\nLexical.as loose\n\nmx/pack/Zip.as pull # 注\nLexical.as tally", "Animal.as", "mx/pack/Zip.as"));
        // 生成に成功したファイルで使われなかった名前: legs はメンバー（裸の legs はメンバーに解決される）、surplus は原文に無い。
        Assert.Equal(new[]
        {
            ("globals.txt", 1, "Animal.as legs", "宣言のない裸の名前の一覧の名前が、宣言のない裸の名前として使われていません: Animal.as の legs"),
            ("globals.txt", 2, "Animal.as surplus", "宣言のない裸の名前の一覧の名前が、宣言のない裸の名前として使われていません: Animal.as の surplus"),
        }, Fail("Animal.as legs\nAnimal.as surplus", "Animal.as"));
        // 診断のあるファイルは、捨てた文の中の使用を数えられないので、名前の確認をしない（生成物は持たない）。
        var result = Assert.Single(Translate("Sieve.as loose\nSieve.as surplus", new[] { "Sieve.as" }));
        Assert.False(result.Success);
        Assert.DoesNotContain(result.Diagnostics, d => d.Code.Id == "Input.ScriptGlobals");
    }

    [Fact]
    public void 一覧の形の誤りは入力の誤り()
    {
        static (int Line, string Detail, string Message) Fail(string text)
        {
            var diagnostic = Assert.Single(Assert.Throws<TranslationException>(() => ScriptGlobalList.Parse("list.txt", text)).Diagnostics);
            Assert.Equal(("Input.ScriptGlobals", "list.txt", 1, true), (diagnostic.Code.Id, diagnostic.Source, diagnostic.Column, diagnostic.Code.Fatal));
            return (diagnostic.Line, diagnostic.Detail, diagnostic.Message);
        }

        Assert.Equal((2, "A.as", "宣言のない裸の名前の一覧の行は「ファイル 名前」の 2 語です。"), Fail("A.as x\nA.as\n"));
        Assert.Equal((1, "A.as x y", "宣言のない裸の名前の一覧の行は「ファイル 名前」の 2 語です。"), Fail("  A.as x y  # 注"));
        Assert.Equal((3, "A.as x", "宣言のない裸の名前の一覧に同じ行が重複しています: A.as x"), Fail("A.as x\r\nB.as x\r\nA.as\tx\r\n"));
        // コメントと空の行だけの一覧・空の一覧は、名前のない一覧。
        Assert.True(Assert.Single(GeneratorCorpus.Translator().TranslateSet(new[] { GeneratorCorpus.Asts.Value["Animal.as"] }, ScriptGlobalList.Parse("list.txt", "# 注\n\n   \n"))).Success);
        Assert.True(Assert.Single(GeneratorCorpus.Translator().TranslateSet(new[] { GeneratorCorpus.Asts.Value["Animal.as"] }, ScriptGlobalList.Empty)).Success);
    }

    // 組込みの値の受け手のプロパティ（[As3Property]。String.length）の呼出しは、呼べるメソッドが無い（plan §3 の契約 4）。
    [Fact]
    public void 組込みの値の受け手のプロパティの呼出しは診断()
    {
        var result = Assert.Single(Translate("Caller.as"));
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(("ExternalApi.UnregisteredMember", "String.length", 7), (diagnostic.Code.Id, diagnostic.Detail, diagnostic.Line));
    }

    [Fact]
    public void Runtimeだけの外部APIでは代わりの型を解決しない()
    {
        // 既定の外部 API は Runtime のアセンブリだけ（[As3Package] の付いた公開の型）。代わりの型（テストのアセンブリ）は渡したときだけ引く。
        var keys = GeneratorCorpus.Sources.Keys.ToArray();
        var results = keys.Zip(new Translator().TranslateSet(keys.Select(k => GeneratorCorpus.Asts.Value[k]).ToArray())).ToDictionary(p => p.First, p => p.Second);
        Assert.True(results["Values.as"].Success);
        Assert.Contains(results["Mover.as"].Diagnostics, d => (d.Code.Id, d.Detail) == ("ExternalApi.UnregisteredType", "Stamp"));
    }

    [Fact]
    public void 分類とクラスを取り出せない入力()
    {
        var results = Translate("Animal.as", "mx/pack/Zip.as", "AccessClass.as", "Pair.as", "img_tin.as");
        Assert.Equal(new[] { FileClassification.Logic, FileClassification.Flex, FileClassification.Deferred, FileClassification.Logic, FileClassification.Asset },
            results.Select(r => r.Classification));
        // Flex（mx/）は変換対象外: 診断も生成物も持たない。AccessClass（後工程の分類）と資産は生成する。
        Assert.Equal(new[] { true, true, true, false, true }, results.Select(r => r.Success));
        Assert.Equal(new[] { "Animal.g.cs", null, "AccessClass.g.cs", null, "img_tin.g.cs" }, results.Select(r => r.Code != null ? r.FileName : null));
        var diagnostic = Assert.Single(results[3].Diagnostics);
        Assert.Equal(("Declaration.SingleClass", "2"), (diagnostic.Code.Id, diagnostic.Detail));
    }

    [Fact]
    public void 入力の誤りは即時に全体を失敗にする()
    {
        // クラス名の重複。
        var error = Assert.Throws<TranslationException>(() => Translate("Animal.as", "Animal.as"));
        Assert.True(error.Fatal);
        Assert.Equal("Input.DuplicateClass", Assert.Single(error.Diagnostics).Code.Id);
        // 診断付き AST。frontend の診断の位置・Royale のコード・文言をそのまま持つ。
        var ast = JsonNode.Parse(GeneratorCorpus.Asts.Value["Animal.as"])!;
        ast["diagnostics"]!.AsArray().Add(new JsonObject
        {
            ["code"] = "SyntaxProblem", ["message"] = "構文エラー", ["position"] = new JsonObject { ["line"] = 7, ["column"] = 3 },
        });
        error = Assert.Throws<TranslationException>(() => new Translator().TranslateSet(new[] { ast.ToJsonString() }));
        var diagnostic = Assert.Single(error.Diagnostics);
        Assert.Equal(("Input.ParserDiagnostic", "SyntaxProblem", "Animal.as", 7, 3, "構文エラー"),
            (diagnostic.Code.Id, diagnostic.Detail, diagnostic.Source, diagnostic.Line, diagnostic.Column, diagnostic.Message));
        Assert.True(error.Fatal);
        // 継承の循環。
        var looped = Extend(JsonNode.Parse(GeneratorCorpus.Asts.Value["Animal.as"])!, "Dog");
        error = Assert.Throws<TranslationException>(() => new Translator().TranslateSet(new[] { GeneratorCorpus.Asts.Value["Dog.as"], looped }));
        Assert.Equal("Input.InheritanceCycle", error.Diagnostics[0].Code.Id);
        // GenerateSet は、1件でも失敗すれば全ファイルの診断を持つ例外にする。
        error = Assert.Throws<TranslationException>(() => GeneratorCorpus.Translator().GenerateSet(new[] { GeneratorCorpus.Asts.Value["Animal.as"], GeneratorCorpus.Asts.Value["Orphan.as"] }));
        Assert.False(error.Fatal);
        Assert.Equal("ExternalApi.UnregisteredType", Assert.Single(error.Diagnostics).Code.Id);
    }

    // Animal に `extends <基底>` を足した AST（Dog extends Animal と合わせて循環にする）。
    private static string Extend(JsonNode ast, string baseName)
    {
        var node = Walk(ast["ast"]!).First(n => (string?)n["nodeId"] == "ClassID");
        var children = node["children"]!.AsArray();
        var identifier = JsonNode.Parse(Walk(node).First(n => (string?)n["nodeId"] == "IdentifierID" && (string?)n["name"] == "Animal").ToJsonString())!;
        identifier["name"] = baseName;
        children.Insert(0, identifier);
        foreach (var key in new[] { "nameIndex" }) node[key] = (int)node[key]! + 1;
        node["baseClassIndex"] = 0;
        return ast.ToJsonString();
    }

    private static IEnumerable<JsonNode> Walk(JsonNode n) => new[] { n }.Concat(n["children"]!.AsArray().SelectMany(c => Walk(c!)));
}
