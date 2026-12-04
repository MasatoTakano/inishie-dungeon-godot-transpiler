using System.Text.Json;
using System.Text.Json.Nodes;
using As3Transpiler.Translation;
using Xunit;

namespace As3Transpiler.Tests;

// コマンド（generate-set・diagnose）。入力は GeneratorCorpus の小入力（同じ frontend の起動で fresh に解析したもの）。コマンドの外部 API は
// Runtime のアセンブリだけなので、Flash の型に依らない入力（Animal・Dog・Puppy）が生成成功し、代わりの型だけにある型を使う入力（Mover の
// flash.utils.Stamp）と Runtime に無い基底の入力（Orphan の flash.filters.GlowFilter）が診断になる。期待値は TranslateSet の結果と、
// 参照・分類・行数を入力から手で決めたもの。
[Collection(FrontendCollection.Name)]
public sealed class DiagnoseCommandTests
{
    private static readonly string[] Keys = { "AccessClass.as", "Animal.as", "Dog.as", "Mover.as", "Orphan.as", "Pair.as", "Puppy.as", "mx/pack/Zip.as" };

    private static string Source(string key) =>
        GeneratorCorpus.Sources.TryGetValue(key, out var text) || GeneratorCorpus.Rejected.TryGetValue(key, out text) ? text : GeneratorCorpus.Others[key];

    [Fact]
    public void diagnoseは全ファイルの分類と行数と成否と全診断と生成物の参照を出力し生成成功のCシャープだけを書く()
    {
        var (asts, code, result) = Directories();
        var (exit, stdout, stderr) = RunCli("diagnose", "--output", result, "--code-dir", code, asts);
        Assert.True(exit == 0, stdout + stderr);
        Assert.Contains("診断しました: 8ファイル", stdout);

        using var document = JsonDocument.Parse(File.ReadAllText(result));
        var root = document.RootElement;
        Assert.Equal(2, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(new[] { "files", "schemaVersion" }, root.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));

        // ファイルは source の序数順（入力の列挙順に依らない）。
        var files = root.GetProperty("files").EnumerateArray().ToArray();
        Assert.Equal(Keys, files.Select(f => f.GetProperty("source").GetString()));
        var expected = Keys.Zip(new Translator().TranslateSet(Keys.Select(k => GeneratorCorpus.Asts.Value[k]).ToArray())).ToDictionary(p => p.First, p => p.Second);
        foreach (var actual in files)
        {
            var source = actual.GetProperty("source").GetString()!;
            var translated = expected[source];
            Assert.Equal(translated.Classification.ToString(), actual.GetProperty("classification").GetString());
            // 行数は frontend の sourceLineCount（Java の String.lines()。末尾の改行のない小入力では改行の数＋1）。
            Assert.Equal(Source(source).Split('\n').Length, translated.Lines);
            Assert.Equal(translated.Lines, actual.GetProperty("lines").GetInt32());
            Assert.Equal(translated.Success, actual.GetProperty("success").GetBoolean());
            // 全診断（コード・位置・詳細・文言）を位置順に持つ。source はファイルの source と同じなので持たない。
            Assert.Equal(translated.Diagnostics.Select(d => (d.Code.Id, d.Line, d.Column, d.Detail, d.Message)),
                actual.GetProperty("diagnostics").EnumerateArray().Select(d => (d.GetProperty("code").GetString()!, d.GetProperty("line").GetInt32(),
                    d.GetProperty("column").GetInt32(), d.GetProperty("detail").GetString()!, d.GetProperty("message").GetString()!)));
            // 生成物は生成成功したファイルだけ。中身は TranslateSet の生成物とバイト単位で同じ。
            var generated = actual.GetProperty("generated");
            if (translated.Code == null)
            {
                Assert.Equal(JsonValueKind.Null, generated.ValueKind);
                continue;
            }
            Assert.Equal(translated.FileName, generated.GetString());
            Assert.Equal(translated.Code, File.ReadAllText(Path.Combine(code, translated.FileName!)));
        }
        Assert.Equal(new[] { "AccessClass.g.cs", "Animal.g.cs", "Dog.g.cs", "Puppy.g.cs" }, Directory.EnumerateFiles(code).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { true, true, true, false, false, false, true, true }, files.Select(f => f.GetProperty("success").GetBoolean()));
        Assert.Equal(new[] { "Deferred", "Logic", "Logic", "Logic", "Logic", "Logic", "Logic", "Flex" }, files.Select(f => f.GetProperty("classification").GetString()));
        // 生成した C# が参照する入力クラスのファイル（コンパイル閉包の判定に使う）。Dog は基底の Animal と、本体で使う Puppy を、Puppy は Dog を参照する。
        Assert.Equal(new[]
        {
            new string[0], new string[0], new[] { "Animal.as", "Puppy.as" }, new string[0], new string[0], new string[0], new[] { "Dog.as" }, new string[0],
        }, files.Select(f => f.GetProperty("references").EnumerateArray().Select(r => r.GetString()!).ToArray()));
        // Embed は Mover（symbol 形式）の1つ。
        Assert.Equal(new[] { (0, 0), (0, 0), (0, 0), (1, 1), (0, 0), (0, 0), (0, 0), (0, 0) },
            files.Select(f => (f.GetProperty("embeds").GetInt32(), f.GetProperty("symbolEmbeds").GetInt32())));
        // 宣言のない裸の名前（スクリプトのグローバルとして生成した名前。設計 §4.7）は、確認済みの一覧（--script-globals）にある名前だけ。
        // 一覧を渡していないので、どのファイルにも無い。Mover は、代わりの型（テストのアセンブリ）にだけあるプロパティ tag へ裸の名前で
        // 代入している。Runtime だけの外部 API では tag が解決できず、Runtime に足りないメンバーへの裸の代入として診断になる
        // （スクリプトのグローバルにしない）。
        Assert.All(files, f => Assert.Empty(f.GetProperty("scriptGlobals").EnumerateArray()));
        Assert.Contains(("ExternalApi.UnregisteredMember", "Sprite.tag（裸の名前への代入）"), expected["Mover.as"].Diagnostics.Select(d => (d.Code.Id, d.Detail)));
    }

    // 宣言のない裸の名前の確認済みの一覧（設計 §4.7）は、generate-set と diagnose が同じ形（コマンドの直後の --script-globals <一覧>）で
    // 読む。一覧を渡さなければ、宣言のない裸の名前は診断。一覧が入力と合わなければ、入力の誤りで終了1（何も書かない）。
    [Fact]
    public void 宣言のない裸の名前の一覧はgeneratesetとdiagnoseが同じ形で読み入力と合わなければ終了1()
    {
        var (asts, code, result) = Directories();
        var directory = Path.GetDirectoryName(result)!;
        var lexical = Path.Combine(asts, "Lexical.as.json");
        File.WriteAllText(lexical, GeneratorCorpus.Asts.Value["Lexical.as"]);
        var list = Path.Combine(directory, "一覧.txt");
        File.WriteAllText(list, GeneratorCorpus.ScriptGlobals);

        // generate-set: 一覧を渡すと生成成功。ヘッダに一覧の名前を出す。
        var (exit, stdout, stderr) = RunCli("generate-set", "--script-globals", list, "--output-dir", code, lexical);
        Assert.True(exit == 0, stdout + stderr);
        Assert.Contains("// 宣言のない裸の名前（スクリプトのグローバルオブジェクトの動的なプロパティ。設計 §4.7）: count loose nested other phantom tally unset\n",
            File.ReadAllText(Path.Combine(code, "Lexical.g.cs")));
        File.Delete(Path.Combine(code, "Lexical.g.cs"));
        // 一覧を渡さなければ、宣言のない裸の名前は診断（代入先は「裸の名前への代入」）で、何も書かない。
        (exit, stdout, stderr) = RunCli("generate-set", "--output-dir", code, lexical);
        Assert.True(exit == 1, stdout + stderr);
        Assert.Contains(": ExternalApi.UnresolvedIdentifier: 解決できない名前です: loose（裸の名前への代入。", stderr);
        Assert.Empty(Directory.EnumerateFileSystemEntries(code));
        // 一覧のファイルが入力に無い（Lexical を渡さない）・一覧の形の誤り・一覧が読めない: 終了1で何も書かない。
        (exit, stdout, stderr) = RunCli("generate-set", "--script-globals", list, "--output-dir", code, Path.Combine(asts, "Animal.as.json"));
        Assert.True(exit == 1, stdout + stderr);
        Assert.Contains("一覧.txt:2:1: Input.ScriptGlobals: 宣言のない裸の名前の一覧のファイルが、入力（変換の対象）にありません: Lexical.as", stderr);
        var broken = Path.Combine(directory, "壊れた一覧.txt");
        File.WriteAllText(broken, "Lexical.as\n");
        (exit, stdout, stderr) = RunCli("generate-set", "--script-globals", broken, "--output-dir", code, lexical);
        Assert.True(exit == 1, stdout + stderr);
        Assert.Contains("壊れた一覧.txt:1:1: Input.ScriptGlobals: 宣言のない裸の名前の一覧の行は「ファイル 名前」の 2 語です。", stderr);
        (exit, stdout, stderr) = RunCli("generate-set", "--script-globals", Path.Combine(directory, "ない.txt"), "--output-dir", code, lexical);
        Assert.True(exit == 1, stdout + stderr);
        Assert.Empty(Directory.EnumerateFileSystemEntries(code));

        // diagnose: 同じ一覧で、結果の scriptGlobals に、生成物が読み書きした名前を出す。
        (exit, stdout, stderr) = RunCli("diagnose", "--script-globals", list, "--output", result, "--code-dir", code, asts);
        Assert.True(exit == 0, stdout + stderr);
        using (var document = JsonDocument.Parse(File.ReadAllText(result)))
        {
            var file = document.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("source").GetString() == "Lexical.as");
            Assert.True(file.GetProperty("success").GetBoolean());
            Assert.Equal(new[] { "count", "loose", "nested", "other", "phantom", "tally", "unset" },
                file.GetProperty("scriptGlobals").EnumerateArray().Select(n => n.GetString()));
        }
        // 一覧が入力と合わない（余分な名前）: 終了1で結果を書かない。
        File.Delete(result);
        File.AppendAllText(list, "\nLexical.as surplus\n");
        (exit, stdout, stderr) = RunCli("diagnose", "--script-globals", list, "--output", result, "--code-dir", code, asts);
        Assert.True(exit == 1, stdout + stderr);
        Assert.Contains("Input.ScriptGlobals: 宣言のない裸の名前の一覧の名前が、宣言のない裸の名前として使われていません: Lexical.as の surplus", stderr);
        Assert.False(File.Exists(result));
        // 一覧の指定だけで、ほかの引数が足りないものは引数の誤り（終了2）。
        (exit, stdout, stderr) = RunCli("diagnose", "--script-globals", list);
        Assert.True(exit == 2, stdout + stderr);
        (exit, stdout, stderr) = RunCli("stubs", "--script-globals", list, "--output", result);
        Assert.True(exit == 2, stdout + stderr);
    }

    [Fact]
    public void generatesetは全件の生成が成功したときだけ書き失敗では全診断を表示して何も書かない()
    {
        var (asts, code, _) = Directories();
        string Ast(string key) => Path.Combine(asts, key + ".json");
        var (exit, stdout, stderr) = RunCli("generate-set", "--output-dir", code, Ast("Animal.as"), Ast("Dog.as"), Ast("Puppy.as"));
        Assert.True(exit == 0, stdout + stderr);
        Assert.Equal(new[] { "Animal.g.cs", "Dog.g.cs", "Puppy.g.cs" }, Directory.EnumerateFiles(code).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.StartsWith("// ASTからの自動生成。手編集禁止。\n// 原文: Dog.as / LF正規化テキストSHA256: ", File.ReadAllText(Path.Combine(code, "Dog.g.cs")));

        // 1件でも診断があれば、全ファイルの診断を原文の位置順に表示して、何も書かない（既存の生成物も変えない）。
        var before = File.ReadAllText(Path.Combine(code, "Animal.g.cs"));
        (exit, stdout, stderr) = RunCli("generate-set", "--output-dir", code, Ast("Animal.as"), Ast("Orphan.as"));
        Assert.True(exit == 1, stdout + stderr);
        Assert.Contains("Orphan.as:5:32: ExternalApi.UnregisteredType: Runtime に無い型です: GlowFilter", stderr);
        Assert.Contains("診断 1件（1ファイル）。生成物を書き込んでいません。", stderr);
        Assert.Equal(before, File.ReadAllText(Path.Combine(code, "Animal.g.cs")));
        Assert.False(File.Exists(Path.Combine(code, "Orphan.g.cs")));
        Assert.Empty(Directory.EnumerateFiles(code, "*.tmp"));

        // 引数の誤り（廃止した単一クラス経路・プロファイルの指定を含む）は終了2、出力ディレクトリがなければ終了1。
        foreach (var args in new[]
                 {
                     new[] { "generate", Ast("Animal.as"), Path.Combine(code, "x.g.cs") },
                     new[] { "generate-set", "--profile", "window-poc", "--output-dir", code, Ast("Animal.as") },
                     new[] { "generate-set", "--output-dir", code },
                     Array.Empty<string>(),
                 })
        {
            (exit, stdout, stderr) = RunCli(args);
            Assert.True(exit == 2, string.Join(" ", args) + "\n" + stdout + stderr);
            Assert.Contains("使用法", stderr);
        }
        (exit, stdout, stderr) = RunCli("generate-set", "--output-dir", Path.Combine(code, "ない"), Ast("Animal.as"));
        Assert.True(exit == 1, stdout + stderr);
        Assert.Contains("出力ディレクトリが存在しません", stderr);
    }

    [Fact]
    public void sourceLineCountのないASTはAST契約の誤りで即時失敗しdiagnoseは終了1で結果を書かない()
    {
        // 行数は生成器の読込みで AST 契約として検査する。欠落と、整数でない値。
        foreach (var broken in new Action<JsonObject>[] { ast => ast.Remove("sourceLineCount"), ast => ast["sourceLineCount"] = "19" })
        {
            var ast = JsonNode.Parse(GeneratorCorpus.Asts.Value["Animal.as"])!.AsObject();
            broken(ast);
            var json = ast.ToJsonString();
            var error = Assert.Throws<TranslationException>(() => new Translator().TranslateSet(new[] { json, GeneratorCorpus.Asts.Value["Dog.as"] }));
            Assert.True(error.Fatal);
            var diagnostic = Assert.Single(error.Diagnostics);
            Assert.Equal(("Input.AstContract", "Animal.as"), (diagnostic.Code.Id, diagnostic.Source));

            var (asts, code, result) = Directories();
            File.WriteAllText(Path.Combine(asts, "Animal.as.json"), json);
            var (exit, stdout, stderr) = RunCli("diagnose", "--output", result, "--code-dir", code, asts);
            Assert.True(exit == 1, stdout + stderr);
            Assert.Contains("Input.AstContract", stderr);
            Assert.False(File.Exists(result));
        }
    }

    [Fact]
    public void diagnoseの引数の誤りと存在しないまたは空のASTディレクトリは終了2で何も書かない()
    {
        var (asts, code, result) = Directories();
        var empty = Path.Combine(Path.GetDirectoryName(result)!, "空のAST");
        Directory.CreateDirectory(empty);
        var cases = new[]
        {
            new[] { "diagnose", "--output", result, "--code-dir", code },
            new[] { "diagnose", "--code-dir", code, "--output", result, asts },
            new[] { "diagnose", "--output", result, "--code-dir", code, asts, asts },
            new[] { "diagnose", "--profile", "window-poc", "--output", result, "--code-dir", code, asts },
            new[] { "diagnose", "--output", result, "--code-dir", code, Path.Combine(asts, "ない") },
            new[] { "diagnose", "--output", result, "--code-dir", code, empty },
        };
        var messages = cases.Select(args =>
        {
            var (exit, stdout, stderr) = RunCli(args);
            Assert.True(exit == 2, string.Join(" ", args) + "\n" + stdout + stderr);
            return stderr;
        }).ToArray();
        Assert.All(messages[..4], message => Assert.Contains("使用法", message));
        Assert.Contains("ASTディレクトリが存在しません", messages[4]);
        Assert.Contains("ASTディレクトリにAST JSONがありません", messages[5]);
        Assert.False(File.Exists(result));
        Assert.Empty(Directory.EnumerateFileSystemEntries(code));
    }

    [Fact]
    public void diagnoseの入出力の失敗と読めないASTは終了1で結果を書かない()
    {
        var (asts, code, result) = Directories();
        // 生成物の出力ディレクトリがない（generate-set の出力ディレクトリと同じく入出力の失敗）。
        var (exit, stdout, stderr) = RunCli("diagnose", "--output", result, "--code-dir", Path.Combine(code, "ない"), asts);
        Assert.True(exit == 1, stdout + stderr);
        Assert.Contains("出力ディレクトリが存在しません", stderr);
        Assert.False(File.Exists(result));

        // JSON として読めない AST（1ファイルでも全体を失敗にする）。
        File.WriteAllText(Path.Combine(asts, "Broken.as.json"), "{");
        (exit, stdout, stderr) = RunCli("diagnose", "--output", result, "--code-dir", code, asts);
        Assert.True(exit == 1, stdout + stderr);
        Assert.False(File.Exists(result));

        // 結果の出力先の親ディレクトリがない（書込みの失敗）。
        File.Delete(Path.Combine(asts, "Broken.as.json"));
        var missing = Path.Combine(Path.GetDirectoryName(result)!, "ない", "result.json");
        (exit, stdout, stderr) = RunCli("diagnose", "--output", missing, "--code-dir", code, asts);
        Assert.True(exit == 1, stdout + stderr);
        Assert.False(File.Exists(missing));
    }

    // 未実装の印（[As3Stub]。設計 §4.6）の一覧。Runtime のアセンブリの全部の型の、印の付いたメンバー（コンストラクター・メソッド・
    // プロパティ・フィールド・アクセサー）を、AS3 の型の名前とメンバーの名前の序数順に出す。進捗表が型ごとに数える。
    [Fact]
    public void stubsはRuntimeの未実装の印をアクセサーに付いたものも含めて型とメンバーの順に出力する()
    {
        var (_, _, result) = Directories();
        var (exit, stdout, stderr) = RunCli("stubs", "--output", result);
        Assert.True(exit == 0, stdout + stderr);
        using var document = JsonDocument.Parse(File.ReadAllText(result));
        var root = document.RootElement;
        Assert.Equal(2, root.GetProperty("schemaVersion").GetInt32());
        var stubs = root.GetProperty("stubs").EnumerateArray()
            .Select(s => (Type: s.GetProperty("type").GetString()!, Member: s.GetProperty("member").GetString()!, Reason: s.GetProperty("reason").GetString()!)).ToArray();
        Assert.Contains($"未実装の印: {stubs.Length}件", stdout);

        // 数は、反射で数えた印（メンバーと、プロパティのアクセサー）の数と同じ。
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
        int expected = typeof(As3Transpiler.Runtime.AsOps).Assembly.GetTypes().SelectMany(t => t.GetMembers(all))
            .Count(m => m.IsDefined(typeof(As3Transpiler.Runtime.As3StubAttribute), false));
        Assert.Equal(expected, stubs.Length);
        Assert.True(stubs.Length > 0);
        // 部分の印（[As3PartialStub]。メンバーの中の一部の形だけが未実装）は、完全な印と分けて出す。1 メンバーに複数付く。
        var partial = root.GetProperty("partialStubs").EnumerateArray()
            .Select(s => (Type: s.GetProperty("type").GetString()!, Member: s.GetProperty("member").GetString()!, Shape: s.GetProperty("shape").GetString()!)).ToArray();
        Assert.Contains($"部分の印: {partial.Length}件", stdout);
        Assert.Equal(typeof(As3Transpiler.Runtime.AsOps).Assembly.GetTypes().SelectMany(t => t.GetMembers(all))
            .Sum(m => m.GetCustomAttributes(typeof(As3Transpiler.Runtime.As3PartialStubAttribute), false).Length), partial.Length);
        // 組込みの値の受け手の静的クラス（AsString ほか）は [As3Package] を持たないので、型の名前は C# の名前。
        Assert.Contains(partial, s => s is { Type: "AsString", Member: "replace" } && s.Shape.Contains("関数の置換"));
        Assert.True(partial.Count(s => s is { Type: "AsString", Member: "replace" }) > 1);
        Assert.Contains(partial, s => s is { Type: "TextField", Member: "text（書込み）" });
        Assert.Contains(partial, s => s is { Type: "Math", Member: "pow" });
        Assert.Contains(partial, s => s is { Type: "Array", Member: "sortOn" });
        Assert.Contains(partial, s => s is { Type: "BitmapData", Member: "draw" } && s.Shape.StartsWith("null の source", StringComparison.Ordinal));
        // 未実装の形の文言に、AS3 の Error になる（TypeError #1034）と書いたものはない（未実装は AS3 の Error にしない。設計 §4.6）。
        Assert.DoesNotContain(partial, s => s.Shape.Contains("#1034", StringComparison.Ordinal));
        // 印のあるメンバーへ回って同じ未実装を投げる入口にも印がある（多重定義は 1 つずつ数える）。C# のインデクサーの印は「添字」と書くが、
        // Array の添字の書込みの印（2^31 以上の添字）は、Godot での起動の設計 §4.4 で実装したので無い。
        Assert.Equal(5, partial.Count(s => s is { Type: "Array", Member: "splice" }));
        Assert.Contains(partial, s => s is { Type: "Array", Member: "insertAt" });
        Assert.DoesNotContain(partial, s => s is { Type: "Array", Member: "添字（書込み）" });
        Assert.All(partial, s => Assert.False(string.IsNullOrWhiteSpace(s.Shape)));
        Assert.Equal(partial.OrderBy(s => s.Type, StringComparer.Ordinal).ThenBy(s => s.Member, StringComparer.Ordinal).ThenBy(s => s.Shape, StringComparer.Ordinal), partial);
        // 同じメンバーが、完全な印と部分の印の両方を持つことはない。
        Assert.Empty(partial.Select(s => (s.Type, s.Member)).Intersect(stubs.Select(s => (s.Type, s.Member))));

        // 型の名前は AS3 の単純名（印の Name。Error = AsError、Vector = AsVector<T>）。アクセサーの印は向きを付ける。コンストラクターは「（構築）」。
        Assert.Contains(stubs, s => s is { Type: "Error", Member: "getStackTrace" } && s.Reason.StartsWith("Error.getStackTrace", StringComparison.Ordinal));
        Assert.Contains(stubs, s => s is { Type: "Stage", Member: "quality（読取り）" });
        Assert.Contains(stubs, s => s is { Type: "Vector", Member: "splice" });
        Assert.Contains(stubs, s => s is { Type: "XML", Member: "GetIndex" });
        Assert.DoesNotContain(stubs, s => s.Member.StartsWith("get_", StringComparison.Ordinal) || s.Member.StartsWith("set_", StringComparison.Ordinal) || s.Member == ".ctor");
        // 並びは型 → メンバー → 理由の序数順（同じ入力から同じ出力）。
        Assert.Equal(stubs.OrderBy(s => s.Type, StringComparer.Ordinal).ThenBy(s => s.Member, StringComparer.Ordinal).ThenBy(s => s.Reason, StringComparer.Ordinal), stubs);

        // 引数の誤りは終了2、出力先の親ディレクトリがなければ終了1。
        foreach (var args in new[] { new[] { "stubs" }, new[] { "stubs", "--output" }, new[] { "stubs", "--output", result, "余分" } })
        {
            (exit, stdout, stderr) = RunCli(args);
            Assert.True(exit == 2, string.Join(" ", args) + "\n" + stdout + stderr);
            Assert.Contains("使用法", stderr);
        }
        (exit, stdout, stderr) = RunCli("stubs", "--output", Path.Combine(Path.GetDirectoryName(result)!, "ない", "stubs.json"));
        Assert.True(exit == 1, stdout + stderr);
    }

    // 小入力の AST を survey と同じ配置（入力ルートからの相対パス + ".json"）で一時ディレクトリへ置き、生成物の出力ディレクトリ（空）と
    // 結果の出力先を返す。
    private static (string Asts, string Code, string Result) Directories()
    {
        var directory = Path.Combine(Path.GetTempPath(), "opencode", "as3-task3-tests", Guid.NewGuid().ToString("N"));
        var asts = Path.Combine(directory, "ast");
        foreach (var key in Keys)
        {
            var path = Path.Combine(asts, key + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, GeneratorCorpus.Asts.Value[key]);
        }
        var code = Path.Combine(directory, "code");
        Directory.CreateDirectory(code);
        return (asts, code, Path.Combine(directory, "result.json"));
    }

    private static (int Code, string Stdout, string Stderr) RunCli(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        int code = Cli.Run(args, stdout, stderr);
        return (code, stdout.ToString(), stderr.ToString());
    }
}
