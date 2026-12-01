using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using As3Transpiler.Runtime;
using As3Transpiler.Translation;

namespace As3Transpiler;

// 生成器のコマンド（generate-set・diagnose・stubs）。generate-set と diagnose は、コマンドの直後に任意の
// `--script-globals <一覧>`（宣言のない裸の名前の確認済みの一覧。設計 §4.7。ScriptGlobalList の形のテキスト）を取る。渡さなければ一覧は空で、
// 宣言のない裸の名前は診断になる。一覧の形の誤りと、入力と合わない行（入力に無いファイル・使われない名前）は入力の誤りで終了1。成功0、未対応入力/IOエラー1、引数誤り2。generate-set は失敗時に何も書かない（過去の出力を今回の成功として
// 扱わないため）。diagnose は診断の結果を成功として書き、生成物 → 結果の順に書くので、生成物を書いた後に結果の書込みに失敗すると生成物だけが
// 残る（結果がないので成功として扱わない）。生成の失敗は全ファイルの全診断を原文の位置順（source → 行 → 列）に1行ずつ表示する。
public static class Cli
{
    public const string Usage = "使用法: generate-set [--script-globals <宣言のない裸の名前の一覧>] --output-dir <既存の出力ディレクトリ> <AST JSON> [<AST JSON> ...]\n"
        + "       diagnose [--script-globals <宣言のない裸の名前の一覧>] --output <結果JSON> --code-dir <既存の出力ディレクトリ> <ASTディレクトリ>\n"
        + "       stubs --output <結果JSON>";

    // 生成物が入力クラスを参照する形（Names.Generated）。基底・宣言型・new のすべてがこの形で出る。名前は Syntax.Name が検査した
    // 文字・数字・下線だけなので、\w（Unicode の文字・数字・下線を含む）で名前の全体を取る。
    private static readonly Regex GeneratedReference = new(@"global::As3Transpiler\.Generated\.@(\w+)", RegexOptions.CultureInvariant);

    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string? list = null;
        if (args.Count >= 3 && args[0] is "generate-set" or "diagnose" && args[1] == "--script-globals")
            (list, args) = (args[2], args.Take(1).Concat(args.Skip(3)).ToArray());
        if (args.Count > 0 && args[0] == "generate-set") return GenerateSet(args, list, output, error);
        if (args.Count > 0 && args[0] == "diagnose") return Diagnose(args, list, output, error);
        if (args.Count > 0 && args[0] == "stubs") return Stubs(args, output, error);
        error.WriteLine(Usage);
        return 2;
    }

    // 複数 AST の宣言表から 1 AS3 ファイル → 1 `<クラス名>.g.cs`。全件の生成が成功した後にだけ書き込む。
    // 書込みは全件を出力先と同じディレクトリの一時ファイル `<出力名>.tmp` へ書いてから置き換える。一時ファイルの書込み中の
    // 失敗では既存の生成物を変えない。置換（File.Move）の途中の失敗では置換済みと未置換が混在しうる。
    private static int GenerateSet(IReadOnlyList<string> args, string? list, TextWriter output, TextWriter error)
    {
        if (args.Count < 4 || args[1] != "--output-dir")
        {
            error.WriteLine(Usage);
            return 2;
        }
        var directory = args[2];
        var pending = new List<(string Temporary, string Path)>();
        try
        {
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException($"出力ディレクトリが存在しません: {directory}");
            var files = new Translator().GenerateSet(args.Skip(3).Select(File.ReadAllText).ToArray(), ScriptGlobals(list));
            foreach (var file in files)
            {
                var path = Path.Combine(directory, file.FileName);
                pending.Add((path + ".tmp", path));
                File.WriteAllText(path + ".tmp", file.Code, new UTF8Encoding(false));
            }
            foreach (var (temporary, path) in pending)
            {
                File.Move(temporary, path, overwrite: true);
                output.WriteLine($"生成しました: {path}");
            }
            return 0;
        }
        catch (TranslationException failure)
        {
            Report(error, failure);
            return 1;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
        {
            error.WriteLine(failure.Message);
            return 1;
        }
        finally
        {
            // 置換していない一時ファイルを消す（同名のディレクトリ等、ファイルでないものには触れない）。
            foreach (var (temporary, _) in pending)
                if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    // 全ソース一括診断: AST ディレクトリ（frontend survey の ast/）の全 AST を1つの宣言表で診断し、ファイルごとの分類・行数・
    // Embed の数・成否・全診断と、生成した C# が参照する入力クラスのファイル（コンパイル閉包の判定に使う）を JSON へ書く。生成成功したファイルの
    // C# は code-dir へ書く。診断があっても結果を書ければ成功（0）。存在しない・空の AST ディレクトリは引数の誤り（2）。即時失敗（入力の誤り）・
    // 読めない AST・入出力の失敗は1で、結果を書かない（生成物を書いた後の結果の書込みの失敗では生成物だけが残る）。
    private static int Diagnose(IReadOnlyList<string> args, string? list, TextWriter output, TextWriter error)
    {
        if (args.Count != 6 || args[1] != "--output" || args[3] != "--code-dir")
        {
            error.WriteLine(Usage);
            return 2;
        }
        var (result, code, directory) = (args[2], args[4], args[5]);
        if (!Directory.Exists(directory))
        {
            error.WriteLine($"ASTディレクトリが存在しません: {directory}");
            return 2;
        }
        // survey の配置（入力ルートからの相対パス + ".json"）。読む順は序数順で決める（結果の並びは source の序数順）。
        var paths = Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();
        if (paths.Length == 0)
        {
            error.WriteLine($"ASTディレクトリにAST JSONがありません: {directory}");
            return 2;
        }
        var clock = Stopwatch.StartNew();
        try
        {
            if (!Directory.Exists(code)) throw new DirectoryNotFoundException($"出力ディレクトリが存在しません: {code}");
            var results = new Translator().TranslateSet(paths.Select(File.ReadAllText).ToArray(), ScriptGlobals(list));
            // 生成物の名前（クラス名.g.cs）→ source。クラス名・出力名の重複は TranslateSet が入力の誤りとして拒否済み。
            var sources = results.Where(r => r.FileName != null).ToDictionary(r => r.FileName!, r => r.Source, StringComparer.Ordinal);
            var files = results.Select(r => new
            {
                source = r.Source,
                classification = r.Classification.ToString(),
                lines = r.Lines,
                embeds = r.Embeds,
                symbolEmbeds = r.SymbolEmbeds,
                scriptGlobals = r.ScriptGlobals,
                success = r.Success,
                generated = r.Code != null ? r.FileName : null,
                references = r.Code == null ? Array.Empty<string>()
                    : GeneratedReference.Matches(r.Code).Select(m => sources.GetValueOrDefault(m.Groups[1].Value + ".g.cs")).Where(s => s != null && s != r.Source)
                        .Select(s => s!).Distinct().Order(StringComparer.Ordinal).ToArray(),
                diagnostics = r.Diagnostics.Select(d => new { code = d.Code.Id, line = d.Line, column = d.Column, detail = d.Detail, message = d.Message }).ToArray(),
            }).OrderBy(f => f.source, StringComparer.Ordinal).ToArray();
            foreach (var file in results.Where(r => r.Code != null))
                File.WriteAllText(Path.Combine(code, file.FileName!), file.Code, new UTF8Encoding(false));
            // schemaVersion 2: 外部 API のプロファイル（profile・profileFingerprint・embedAllowances）を持たない（外部 API の表は Runtime の反射）。
            File.WriteAllText(result, JsonSerializer.Serialize(new { schemaVersion = 2, files }), new UTF8Encoding(false));
            // 時間とメモリは決定的でないので結果へ入れず、表示だけにする（一括実行の記録用）。
            output.WriteLine($"診断しました: {files.Length}ファイル、診断{files.Sum(f => f.diagnostics.Length)}件、生成成功{results.Count(r => r.Code != null)}ファイル。"
                + $"{clock.Elapsed.TotalSeconds:F1}秒、ピークのワーキングセット {Process.GetCurrentProcess().PeakWorkingSet64 / (1024 * 1024)} MiB");
            return 0;
        }
        catch (TranslationException failure)
        {
            Report(error, failure);
            return 1;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
        {
            error.WriteLine(failure.Message);
            return 1;
        }
    }

    // 宣言のない裸の名前の一覧を読む（渡されなければ空）。診断の source は一覧のファイル名。
    private static ScriptGlobalList ScriptGlobals(string? path) =>
        path == null ? ScriptGlobalList.Empty : ScriptGlobalList.Parse(Path.GetFileName(path), File.ReadAllText(path));

    // 未実装の印（設計 §4.6）の一覧: Runtime のアセンブリの全部の型の、印の付いたメンバー（コンストラクター・メソッド・プロパティ・
    // フィールドと、プロパティのアクセサー）を JSON へ書く。完全な印（[As3Stub]。メンバーの全体が未実装）は stubs、部分の印
    // （[As3PartialStub]。メンバーの中の一部の形だけが未実装。1 メンバーに複数付く）は partialStubs。進捗表（diagnose.py）が別々に
    // 型ごとに数える。型の名前は AS3 の単純名（[As3Package] の Name。無ければ C# の名前から総称の引数の数を除いたもの）、並びは
    // 型 → メンバー → 理由（部分の印は形）の序数順。
    private static int Stubs(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        if (args.Count != 3 || args[1] != "--output")
        {
            error.WriteLine(Usage);
            return 2;
        }
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var members = typeof(AsOps).Assembly.GetTypes().SelectMany(type => type.GetMembers(all).Select(member => (type, member))).ToArray();
        var stubs = members.Select(found => (found.type, found.member, stub: found.member.GetCustomAttribute<As3StubAttribute>(false)))
            .Where(found => found.stub != null)
            .Select(found => new { type = RuntimeApi.As3Name(found.type), member = StubMember(found.member), reason = found.stub!.Reason })
            .OrderBy(s => s.type, StringComparer.Ordinal).ThenBy(s => s.member, StringComparer.Ordinal).ThenBy(s => s.reason, StringComparer.Ordinal).ToArray();
        var partialStubs = members.SelectMany(found => found.member.GetCustomAttributes<As3PartialStubAttribute>(false)
                .Select(partial => new { type = RuntimeApi.As3Name(found.type), member = StubMember(found.member), shape = partial.Shape }))
            .OrderBy(s => s.type, StringComparer.Ordinal).ThenBy(s => s.member, StringComparer.Ordinal).ThenBy(s => s.shape, StringComparer.Ordinal).ToArray();
        try
        {
            File.WriteAllText(args[2], JsonSerializer.Serialize(new { schemaVersion = 2, stubs, partialStubs }), new UTF8Encoding(false));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            error.WriteLine(failure.Message);
            return 1;
        }
        output.WriteLine($"未実装の印: {stubs.Length}件（{stubs.Select(s => s.type).Distinct(StringComparer.Ordinal).Count()}型）。"
            + $"部分の印: {partialStubs.Length}件（{partialStubs.Select(s => (s.type, s.member)).Distinct().Count()}メンバー）。");
        return 0;
    }

    // 印の付いたメンバーの表示名。アクセサー（get_x・set_x）は名前に向きを付け、コンストラクターは「（構築）」。
    private static string StubMember(MemberInfo member) => member switch
    {
        ConstructorInfo => "（構築）",
        MethodInfo { IsSpecialName: true } accessor when accessor.Name.StartsWith("get_", StringComparison.Ordinal) => Accessor(accessor) + "（読取り）",
        MethodInfo { IsSpecialName: true } accessor when accessor.Name.StartsWith("set_", StringComparison.Ordinal) => Accessor(accessor) + "（書込み）",
        _ => member.Name,
    };

    // アクセサーの名前。C# のインデクサー（Item）は、AS3 の添字。
    private static string Accessor(MethodInfo accessor) => accessor.Name[4..] == "Item" ? "添字" : accessor.Name[4..];

    // 全診断（原文の位置順）と件数。生成物は書いていない。
    private static void Report(TextWriter error, TranslationException failure)
    {
        foreach (var diagnostic in failure.Diagnostics) error.WriteLine(diagnostic);
        var files = failure.Diagnostics.Select(d => d.Source).Distinct(StringComparer.Ordinal).Count();
        error.WriteLine($"診断 {failure.Diagnostics.Count}件（{files}ファイル）。生成物を書き込んでいません。");
    }
}
