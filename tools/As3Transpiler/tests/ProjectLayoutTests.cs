using System.Reflection;
using As3Transpiler.Runtime;
using As3Transpiler.Translation;
using Xunit;

namespace As3Transpiler.Tests;

// Runtime・生成物・生成器・テストの各アセンブリが互いのソースを二重に取り込まないこと。
public sealed class ProjectLayoutTests
{
    [Fact]
    public void Runtimeは独立アセンブリで生成器とテストに二重定義されない()
    {
        Assert.Equal("As3Transpiler.Runtime", typeof(AsNumber).Assembly.GetName().Name);
        Assert.Null(typeof(Translator).Assembly.GetType("As3Transpiler.Runtime.AsNumber"));
        Assert.Null(typeof(ProjectLayoutTests).Assembly.GetType("As3Transpiler.Runtime.AsNumber"));
    }

    // 追跡する生成物は MTrandom だけ（設計 2026-11-30 §4.1）。
    [Fact]
    public void 追跡生成物は生成物アセンブリだけに含まれMTrandomのほかの型を持たない()
    {
        var generated = typeof(As3Transpiler.Generated.MTrandom).Assembly;
        Assert.Equal("As3Transpiler.Generated", generated.GetName().Name);
        Assert.Equal(new[] { "As3Transpiler.Generated.MTrandom" }, generated.GetExportedTypes().Select(type => type.FullName));
        Assert.Contains(generated.GetReferencedAssemblies(), assembly => assembly.Name == "As3Transpiler.Runtime");
        Assert.Null(typeof(Translator).Assembly.GetType("As3Transpiler.Generated.MTrandom"));
        Assert.Null(typeof(ProjectLayoutTests).Assembly.GetType("As3Transpiler.Generated.MTrandom"));
    }

    // 検証ホスト（Probe）は Runtime だけをプロジェクト参照し、生成物を静的に持たない（3クラスの生成物は WindowProbeOptions.WindowClass で受け取る）。
    // 持つのは、3クラスが参照する PlayScreen の代わりの型だけ。
    [Fact]
    public void 検証ホストはRuntimeだけを参照し生成物を持たない()
    {
        var probe = typeof(As3Transpiler.Probe.WindowProbe).Assembly;
        Assert.Equal("WindowProbe", probe.GetName().Name);
        Assert.Contains(probe.GetReferencedAssemblies(), assembly => assembly.Name == "As3Transpiler.Runtime");
        Assert.DoesNotContain(probe.GetReferencedAssemblies(), assembly => assembly.Name == "As3Transpiler.Generated");
        Assert.Equal(new[] { "As3Transpiler.Generated.PlayScreen" },
            probe.GetExportedTypes().Where(type => type.Namespace == "As3Transpiler.Generated").Select(type => type.FullName));
        Assert.Null(probe.GetType("As3Transpiler.Runtime.Sprite"));
        Assert.Null(typeof(Translator).Assembly.GetType("As3Transpiler.Probe.WindowProbe"));
        Assert.Null(typeof(ProjectLayoutTests).Assembly.GetType("As3Transpiler.Probe.WindowProbe"));
    }

    // frontend（Java/Python）を起動するテストクラスは同じコレクションに入れて直列に実行する。キャッシュが空のとき、
    // 並行する frontend.py prepare が同じ JAR の取得・ブリッジのコンパイルを同時に行わないようにする。
    [Fact]
    public void frontendを起動するテストクラスは同じコレクションで直列に実行する()
    {
        static object? CollectionOf(Type type) =>
            type.GetCustomAttributesData().SingleOrDefault(a => a.AttributeType == typeof(CollectionAttribute))?.ConstructorArguments.Single().Value;
        Assert.Equal(FrontendCollection.Name, CollectionOf(typeof(GenerationTests)));
        Assert.Equal(FrontendCollection.Name, CollectionOf(typeof(GeneratorRuleTests)));
        Assert.Equal(FrontendCollection.Name, CollectionOf(typeof(GeneratorDiagnosticTests)));
        Assert.Equal(FrontendCollection.Name, CollectionOf(typeof(DiagnoseCommandTests)));
        Assert.Equal(FrontendCollection.Name, CollectionOf(typeof(WindowProbeTests)));
        Assert.Equal(FrontendCollection.Name, CollectionOf(typeof(WindowProbeDrawingTests)));
    }

    // GodotHost（Godot での起動の plan の Task 7）の Godot に依らない部分（GodotHost/Logic/*.cs）は、テストのアセンブリへ同じソースを
    // コンパイルする。生成器のアセンブリは GodotHost の下を取り込まない（As3Transpiler.csproj の DefaultItemExcludes）。
    [Fact]
    public void GodotHostのGodotに依らない部分はテストに入り生成器に入らない()
    {
        Assert.Equal(typeof(ProjectLayoutTests).Assembly, typeof(As3Transpiler.GodotHost.StageView).Assembly);
        Assert.Null(typeof(Translator).Assembly.GetType("As3Transpiler.GodotHost.StageView"));
        Assert.Null(typeof(Translator).Assembly.GetType("As3Transpiler.GodotHost.HostMain"));
    }

    // 抽出の道具（plan 2026-12-04-release-package §1.2）は Runtime・Host に依らない（切り詰めた自己完結の単一ファイルで配る）。
    // 生成器のアセンブリは Extract の下を取り込まない（As3Transpiler.csproj の DefaultItemExcludes）。
    [Fact]
    public void 抽出の道具はほかのアセンブリに依らず生成器に入らない()
    {
        var extract = typeof(As3Transpiler.Extract.Extractor).Assembly;
        Assert.Equal("extract", extract.GetName().Name);
        Assert.DoesNotContain(extract.GetReferencedAssemblies(), assembly => assembly.Name!.StartsWith("As3Transpiler", StringComparison.Ordinal));
        Assert.Null(typeof(Translator).Assembly.GetType("As3Transpiler.Extract.Extractor"));
    }

    // やり直しの道具（plan 2026-12-06-retry-ticket §1.8）も Runtime・Host に依らない（段 2 で単体の exe にできる形）。
    // 生成器のアセンブリは Retry の下を取り込まない（As3Transpiler.csproj の DefaultItemExcludes）。
    [Fact]
    public void やり直しの道具はほかのアセンブリに依らず生成器に入らない()
    {
        var retry = typeof(As3Transpiler.Retry.Rewinder).Assembly;
        Assert.Equal("retry", retry.GetName().Name);
        Assert.DoesNotContain(retry.GetReferencedAssemblies(), assembly => assembly.Name!.StartsWith("As3Transpiler", StringComparison.Ordinal));
        Assert.Null(typeof(Translator).Assembly.GetType("As3Transpiler.Retry.Rewinder"));
    }

    // Runtime は構成によらず最適化してビルドする（B20 plan Task 3）。Godot は Debug の構成の DLL を読み、最適化なしの Runtime は
    // 画素の合成と動的な解決が約 10 倍遅く、30Hz の予算（33 ms）を超える。
    [Fact]
    public void RuntimeはJITの最適化を切らずにビルドされる()
    {
        var debuggable = typeof(AsOps).Assembly.GetCustomAttribute<System.Diagnostics.DebuggableAttribute>();
        Assert.False(debuggable?.IsJITOptimizerDisabled ?? false);
    }

    // Host も構成によらず最適化してビルドする（B30 plan Task 1）。Godot は Debug の構成の DLL を読み、最適化なしの Host は
    // 表示の補間の突き合わせがエフェクトの多い場面で 1 Tick 100 ms を超え、30Hz の予算（33 ms）を超える。
    [Fact]
    public void HostはJITの最適化を切らずにビルドされる()
    {
        var debuggable = typeof(As3Transpiler.Host.FlashHost).Assembly.GetCustomAttribute<System.Diagnostics.DebuggableAttribute>();
        Assert.False(debuggable?.IsJITOptimizerDisabled ?? false);
    }
}

[CollectionDefinition(Name)]
public sealed class FrontendCollection
{
    public const string Name = "frontendを起動するテスト";
}
