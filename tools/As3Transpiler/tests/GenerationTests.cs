using System.Diagnostics;
using System.Reflection;
using As3Transpiler.Runtime;
using InishieDungeon.Map;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace As3Transpiler.Tests;

// 原作のファイルを fresh に解析 → 生成 → 実コンパイル → 実行する（Runtime の Flash API に依らないもの。Sprite は代わりの型）。
// 期待値は、MTrandom が MT19937 の既知の先頭の値（種 5489）と手書き版 Mt19937MapRandom とサーバと共有の系列の表、MyMath が原文の表の値（MyMath.as:212・:546・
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

    // 系列の表（plan 2026-12-06-online-server-phase0 §1.6）。サーバの server/internal/mt19937 の Go のテストが同じ表を照らす（両側の固定）。
    // getInt32 は 32 ビットを符号なしで書いた（戻りは符号つきなので ToUInt32 で読み替える）。各列は新しい生成器から。最後は nextInt(1) を
    // 4 回の後の nextInt(100)。
    public static TheoryData<int, uint[], int[], int[], int> サーバと共有の系列の表 => new()
    {
        { 0, new uint[] { 2357136044, 2546248239, 3071714933, 3626093760, 2588848963, 3684848379, 2340255427, 3638918503 }, new[] { 54, 59, 71, 84, 60, 85, 54, 84 }, new[] { 3, 3, 4, 5, 3, 5, 3, 5 }, 60 },
        { 1, new uint[] { 1791095845, 4282876139, 3093770124, 4005303368, 491263, 550290313, 1298508491, 4290846341 }, new[] { 41, 99, 72, 93, 0, 12, 30, 99 }, new[] { 2, 5, 4, 5, 0, 0, 1, 5 }, 0 },
        { 5489, new uint[] { 3499211612, 581869302, 3890346734, 3586334585, 545404204, 4161255391, 3922919429, 949333985 }, new[] { 81, 13, 90, 83, 12, 96, 91, 22 }, new[] { 4, 0, 5, 5, 0, 5, 5, 1 }, 12 },
        { 123456789, new uint[] { 2288500408, 4254805660, 2294099250, 56498137, 2188513626, 3108979485, 3064734188, 580305671 }, new[] { 53, 99, 53, 1, 50, 72, 71, 13 }, new[] { 3, 5, 3, 0, 3, 4, 4, 0 }, 50 },
        { 2147483647, new uint[] { 1689602031, 3831148394, 2820341149, 2744746572, 370616153, 3004629480, 4141996784, 3942456616 }, new[] { 39, 89, 65, 63, 8, 69, 96, 91 }, new[] { 2, 5, 3, 3, 0, 4, 5, 5 }, 8 },
        { -1, new uint[] { 419326371, 479346978, 3918654476, 2416749639, 3388880820, 2260532800, 3350089942, 3309765114 }, new[] { 9, 11, 91, 56, 78, 52, 78, 77 }, new[] { 0, 0, 5, 3, 4, 3, 4, 4 }, 78 },
    };

    [Theory]
    [MemberData(nameof(サーバと共有の系列の表))]
    public void 原作MTrandomはサーバと共有の系列の表と一致する(int seed, uint[] int32s, int[] percent, int[] dice, int afterFour)
    {
        var rng = Random(seed);
        Assert.Equal(int32s, Enumerable.Range(0, 8).Select(_ => AsOps.ToUInt32(AsOps.Call(rng, "getInt32"))).ToArray());
        Assert.Equal(8d, AsOps.Get(rng, "index"));
        Assert.Equal(percent.Select(v => (double)v).ToArray(), Draw(Random(seed), 100));
        Assert.Equal(dice.Select(v => (double)v).ToArray(), Draw(Random(seed), 6));
        rng = Random(seed);
        for (int i = 0; i < 4; i++) AsOps.Call(rng, "nextInt", 1);
        Assert.Equal((double)afterFour, AsOps.Call(rng, "nextInt", 100));
        Assert.Equal(5d, AsOps.Get(rng, "index"));
    }

    private static double[] Draw(object rng, int n) => Enumerable.Range(0, 8).Select(_ => (double)AsOps.Call(rng, "nextInt", n)!).ToArray();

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
