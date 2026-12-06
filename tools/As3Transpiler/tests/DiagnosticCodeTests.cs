using As3Transpiler.Translation;
using Xunit;

namespace As3Transpiler.Tests;

// 診断コードの体系。コードの Id は集計のキーなので、一覧（DiagnosticCodes）の Id を一意にする。
public sealed class DiagnosticCodeTests
{
    [Fact]
    public void 診断コードは大分類と名前の一意なIdを持ち即時失敗は入力の誤りだけ()
    {
        var codes = DiagnosticCodes.All;
        Assert.Equal(codes.Count, codes.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(codes, c => Assert.Matches("^[A-Z][A-Za-z]*$", c.Name));
        Assert.All(codes, c => Assert.Equal($"{c.Category}.{c.Name}", c.Id));
        // 全大分類にコードがある。
        Assert.Equal(Enum.GetValues<DiagnosticCategory>(), codes.Select(c => c.Category).Distinct().Order());
        Assert.Equal(new[]
        {
            "Input.AstContract", "Input.DuplicateClass", "Input.DuplicateOutputName", "Input.InheritanceCycle",
            "Input.ParserDiagnostic", "Input.ScriptGlobals", "Input.SourceHash", "Input.SourcePath",
        }, codes.Where(c => c.Fatal).Select(c => c.Id));
        Assert.All(codes, c => Assert.Equal(c.Category == DiagnosticCategory.Input, c.Fatal));
    }

}
