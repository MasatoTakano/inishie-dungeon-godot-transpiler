using System.Text.RegularExpressions;
using As3Transpiler.Translation;
using Xunit;

namespace As3Transpiler.Tests;

// 診断コードの体系。コードの Id は集計のキーなので、一覧（DiagnosticCodes）と設計の表（§4.8「診断コードの一覧」）を一致させる。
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

    [Fact]
    public void 設計の診断コード表は全コードを一度ずつ載せ即時失敗の印はFatalと一致する()
    {
        var design = File.ReadAllText(Path.Combine(GenerationTests.Root, "docs/superpowers/specs/2026-11-30-as3-transpiler-completion-design.md"));
        // 「診断コードの一覧」の表（次の見出しまで）の行。2列目がコード、3列目の先頭の「※即時」が即時失敗の印。
        var start = design.IndexOf("**診断コードの一覧**", StringComparison.Ordinal);
        Assert.True(start >= 0, "設計に「診断コードの一覧」の表がありません。");
        var end = design.IndexOf("\n### ", start, StringComparison.Ordinal);
        var section = design[start..(end < 0 ? design.Length : end)];
        var categories = string.Join("|", Enum.GetNames<DiagnosticCategory>());
        var row = new Regex($@"^\| [^|]+ \| `((?:{categories})\.[A-Za-z]+)` \| ([^|]*)\|");
        var listed = section.Split('\n').Select(line => row.Match(line)).Where(m => m.Success)
            .Select(m => (Id: m.Groups[1].Value, Fatal: m.Groups[2].Value.StartsWith("※即時", StringComparison.Ordinal))).ToArray();
        Assert.Equal(DiagnosticCodes.All.Select(c => (c.Id, c.Fatal)), listed.OrderBy(c => c.Id, StringComparer.Ordinal));
    }
}
