using System.Diagnostics;
using System.Reflection;
using As3Transpiler.Runtime;
using InishieDungeon.Map;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace As3Transpiler.Tests;

// 原作のファイルを fresh に解析 → 生成 → 実コンパイル → 実行する（Runtime の Flash API に依らないもの。Sprite は代わりの型）。
// 期待値は、MTrandom が MT19937 の既知の先頭の値（種 5489）と手書き版 Mt19937MapRandom、MyMath が原文の表の値（MyMath.as:212・:546・
// :1008・:2216・:3068・:4546）。frontend の起動・実コンパイルの補助もここに置く。
[Collection(FrontendCollection.Name)]
public sealed class GenerationTests
{
    internal static string Root => FindRoot();
    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tools/As3Transpiler/frontend/frontend.py"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("作業ルートが見つかりません。");
    }

    private static object Random(int seed) => GeneratorCorpus.New(new FlashEnvironment(), "MTrandom", seed);

    [Fact]
    public void 原作MTrandomは符号付きの先頭三値と種と消費回数を保つ()
    {
        var rng = Random(5489);
        Assert.Equal(5489d, AsOps.Get(rng, "seed"));
        Assert.Equal(0d, AsOps.Get(rng, "index"));
        Assert.Equal(-795755684d, AsOps.Call(rng, "getInt32"));
        Assert.Equal(581869302d, AsOps.Call(rng, "getInt32"));
        Assert.Equal(-404620562d, AsOps.Call(rng, "getInt32"));
        Assert.Equal(3d, AsOps.Get(rng, "index"));
    }

    [Fact]
    public void 原作MTrandomの整数範囲は零と負値でも一回消費しNumberの戻りは小数を保つ()
    {
        var rng = Random(5489);
        Assert.Equal(81d, AsOps.Call(rng, "nextInt", 100));
        Assert.Equal(13d, AsOps.Call(rng, "nextInt", 100));
        var zero = Random(5489);
        Assert.Equal(0d, AsOps.Call(zero, "nextInt", 0));
        Assert.Equal(1d, AsOps.Get(zero, "index"));
        Assert.Equal(581869302d, AsOps.Call(zero, "getInt32"));
        var negative = Random(5489);
        Assert.Equal(-81d, AsOps.Call(negative, "nextInt", -100));
        var fraction = Random(5489);
        Assert.Equal(3499211612d / 4294967296d * 100d, AsOps.Call(fraction, "nextInt2", 100));
        Assert.Equal(1d, AsOps.Get(fraction, "index"));
    }

    [Fact]
    public void 原作MTrandomは負の種のビットパターンが手書き版と一致する()
    {
        var rng = Random(-1);
        var existing = new Mt19937MapRandom(-1);
        Assert.Equal(-1d, AsOps.Get(rng, "seed"));
        Assert.Equal(existing.GetInt32(), AsOps.ToUInt32(AsOps.Call(rng, "getInt32")));
        Assert.Equal(existing.GetInt32(), AsOps.ToUInt32(AsOps.Call(rng, "getInt32")));
    }

    [Fact]
    public void 原作MTrandomの生成物はSpriteを継承しEmbedをヘッダに記録して含めない()
    {
        var result = GeneratorCorpus.Results.Value["MTrandom.as"];
        Assert.True(result.Success, string.Join("\n", result.Diagnostics));
        Assert.Equal("MTrandom.g.cs", result.FileName);
        Assert.Contains("// クラスEmbed（MTrandom.as:5）を生成物へ含めない: source=\"/_assets/assets.swf\" symbol=\"symbol318\"", result.Code);
        Assert.Contains("public class @MTrandom : global::As3Transpiler.Tests.StandIn.AsSprite", result.Code);
        Assert.Contains("this.__as3_construct_Sprite();", result.Code);
        Assert.DoesNotContain("[Embed", result.Code);
        // 定数のフィールド初期化式は割当ての時点の値（C# のフィールド初期化子）。
        Assert.Contains("private uint @MATRIX_A = 2567483615u;", result.Code);
        var rng = Random(1);
        Assert.Equal(1, ((StandIn.AsSprite)rng).constructed);
    }

    [Fact]
    public void 原作MyMathは原文の表の値を返す()
    {
        var math = GeneratorCorpus.New(new FlashEnvironment(), "MyMath");
        Assert.Equal(3.141592d, AsOps.Get(math, "PI"));
        Assert.Equal(0.5000000000000001d, AsOps.Call(math, "cos", 60));
        Assert.Equal(0.49999999999999994d, AsOps.Call(math, "sin", 30));
        // atan2(x, y): 象限と |y| <= |x| で表を選び、添字は int((小さい方 << 8) / 大きい方)。
        Assert.Equal(1.1043811971844726d, AsOps.Call(math, "atan2", 10, 5));
        Assert.Equal(-2.9441970937399127d, AsOps.Call(math, "atan2", -1, -5));
        Assert.Equal(63d, AsOps.Call(math, "rotGet", 10, 5));
        Assert.Equal(285d, AsOps.Call(math, "rotGet", -8, 2));
        // 範囲外の添字は固定長の Vector の RangeError（#1125）。
        var error = Assert.Throws<AsRangeError>(() => AsOps.Call(math, "cos", 360));
        Assert.Equal(1125, error.errorID);
    }

    // 複数の小入力を一つのJVMでfresh解析する（frontend survey）。キーは入力ルートからの `/` 区切り相対パスで、AST の source と同じ。
    internal static IReadOnlyDictionary<string, string> Survey(IReadOnlyDictionary<string, string> files)
    {
        var dir = Path.Combine(Path.GetTempPath(), "opencode", "as3-task2-tests", Guid.NewGuid().ToString("N"));
        var input = Path.Combine(dir, "input");
        var output = Path.Combine(dir, "survey");
        foreach (var (path, text) in files)
        {
            var full = Path.Combine(input, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
        RunFrontend(Path.Combine(output, "survey.json"), "survey", input, "--output", output);
        return files.Keys.ToDictionary(key => key, key => File.ReadAllText(Path.Combine(output, "ast", key + ".json")), StringComparer.Ordinal);
    }

    private static void RunFrontend(string report, params string[] arguments)
    {
        var start = new ProcessStartInfo("py") { WorkingDirectory = Root, RedirectStandardError = true, RedirectStandardOutput = true };
        start.ArgumentList.Add("tools/As3Transpiler/frontend/frontend.py");
        foreach (var arg in arguments) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, stdout.Result + stderr.Result + (File.Exists(report) ? File.ReadAllText(report) : ""));
    }

    // fresh 生成物は、自身と Runtime と代わりの型（テストのアセンブリ）だけで閉じる。追跡生成物（As3Transpiler.Generated。テストが参照するため
    // 信頼済みアセンブリに含まれる）は参照に渡さず、同名のクラス（MTrandom ほか）の型の衝突（CS0436）で片方を黙って選ばせない。
    // noWarnings は警告0を確かめる。あふれの検査を既定で有効にしてコンパイルする: 生成物の int・uint の増減とキャスト（2^32 の剰余）が、
    // ビルドの設定（CheckForOverflowUnderflow）に依らないことを、規則のテストの折り返しの期待値で確かめる。
    internal static Assembly CompileSet(IEnumerable<string> codes, bool noWarnings = false)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => !string.Equals(Path.GetFileName(p), "As3Transpiler.Generated.dll", StringComparison.OrdinalIgnoreCase))
            .Append(typeof(AsNumber).Assembly.Location).Append(typeof(GenerationTests).Assembly.Location).Distinct().Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create("生成検証" + Guid.NewGuid().ToString("N"),
            codes.Select(code => CSharpSyntaxTree.ParseText(code)), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithOverflowChecks(true));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(40)));
        Assert.DoesNotContain(result.Diagnostics, d => d.Id == "CS0436");
        if (noWarnings) Assert.Empty(result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Warning));
        return Assembly.Load(stream.ToArray());
    }
}
