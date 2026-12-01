using System.Text.Json;

namespace As3Transpiler.Translation;

// 1 AS3 ファイルの AST（frontend の schemaVersion=1）と、このファイルの診断。診断の元位置は source と行・列。
internal sealed class SourceFile
{
    // AST の JSON の入れ子の上限（入れ物の段数）。frontend の AST は1段ごとにノードのオブジェクトと children の配列の2段を使う。
    // 原作の最大は Chara.as の117（AST の深さ58。2026-10-07 に保存済み AST 1035件で計測し、既定の64を超えるのは124件）。
    // 2倍以上の余裕を持たせて256（AST の深さ約127まで）とする。生成器の再帰（AstNode の構築・Walk・文と式の生成）はこの範囲で
    // スタックを溢れさせない（JSON の深さ約219の小入力を読込み・生成・診断するテストで確認）。超えた入力は JsonException（読めない JSON と同じ）。
    public const int MaxJsonDepth = 256;
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = MaxJsonDepth };

    private readonly List<Diagnostic> _diagnostics = new();

    public SourceFile(string json)
    {
        using var parsed = JsonDocument.Parse(json, Options);
        Document = parsed.RootElement.Clone();
        Source = Document.GetProperty("source").GetString()!;
        Root = new AstNode(Document.GetProperty("ast"));
    }

    public JsonElement Document { get; }
    public AstNode Root { get; }
    public string Source { get; }
    // 生成物ヘッダの再生成指紋（CRLFだけをLFにしたテキストのSHA256）。CheckContract で検査して設定する。
    public string Hash { get; private set; } = "";
    // 原文の行数（frontend の sourceLineCount）。CheckContract で検査して設定する（進捗表の集計用。生成物には出さない）。
    public int Lines { get; private set; }
    // 取り出したクラス（取り出せなかったファイルと Flex は null）。
    public ClassDecl? Class { get; set; }
    // ファイルの分類（Classification.Of。宣言表を作るときに決める）。
    public FileClassification Classification { get; set; }

    // 相対パス・AST契約・診断の有無・原文の指紋。入力の誤りなので即時失敗にする。復旧ASTや診断付きASTからは生成しない。
    public void CheckContract()
    {
        if (Source.Contains('\\') || Source.StartsWith('/') || Source.Contains(':') || Source.Split('/').Any(p => p is ".." or ""))
            throw Error(Root, DiagnosticCodes.SourcePath, "sourceには相対パスが必要です。", Source);
        if (Source.Any(c => c is '"' or '\n' or '\r')) throw Error(Root, DiagnosticCodes.SourcePath, "sourceの文字を扱えません。", Source);
        if (Document.GetProperty("schemaVersion").GetInt32() != 1 || Document.GetProperty("functionBodies").GetString() != "eager"
            || !Document.TryGetProperty("sourceLineCount", out var lines) || lines.ValueKind != JsonValueKind.Number || !lines.TryGetInt32(out var count) || count < 0)
            throw Error(Root, DiagnosticCodes.AstContract, "AST契約が異なります。");
        Lines = count;
        var parser = Document.GetProperty("diagnostics").EnumerateArray().Select(diagnostic =>
        {
            var position = diagnostic.GetProperty("position");
            return new Diagnostic(DiagnosticCodes.ParserDiagnostic, Source, Math.Max(1, position.GetProperty("line").GetInt32()),
                Math.Max(1, position.GetProperty("column").GetInt32()), diagnostic.GetProperty("code").GetString() ?? "", diagnostic.GetProperty("message").GetString() ?? "");
        }).ToArray();
        if (parser.Length > 0) throw new TranslationException(parser);
        if (!Document.GetProperty("success").GetBoolean()) throw Error(Root, DiagnosticCodes.ParserDiagnostic, "診断付きASTは生成できません。");
        Hash = TextHash();
    }

    // 旧ASTの sourceSha256 へフォールバックしない。
    private string TextHash()
    {
        var rawHash = Document.GetProperty("sourceSha256").GetString()!;
        if (rawHash.Length != 64 || !rawHash.All(Uri.IsHexDigit)) throw Error(Root, DiagnosticCodes.SourceHash, "原文SHA256が不正です。", "sourceSha256");
        if (!Document.TryGetProperty("sourceTextSha256", out var fingerprint)
            || fingerprint.ValueKind != JsonValueKind.String
            || fingerprint.GetString() is not { Length: 64 } hash || !hash.All(Uri.IsHexDigit))
            throw Error(Root, DiagnosticCodes.SourceHash, "sourceTextSha256が欠落または不正です。原文を再解析してください。", "sourceTextSha256");
        return hash;
    }

    public Diagnostic Diagnose(AstNode node, DiagnosticCode code, string message, string detail = "") =>
        new(code, Source, Math.Max(1, node.Line), Math.Max(1, node.Column), detail, message);

    public TranslationException Error(AstNode node, DiagnosticCode code, string message, string detail = "") =>
        new(new[] { Diagnose(node, code, message, detail) });

    public void Report(Diagnostic diagnostic) => _diagnostics.Add(diagnostic);

    // 回復点（宣言・メンバー・ローカル・文・条件式の単位で共通）。即時失敗でない失敗は診断として記録し、その単位を捨てる。
    // 戻り値は失敗の診断（成功なら null）。受理できなかった宣言の参照の元の診断に使う。捨てた単位の出力の断片は、
    // 診断のあるファイルが生成物を返さない（Result）ので外へ出ない。
    public Diagnostic? Recover(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (TranslationException failure) when (!failure.Fatal)
        {
            _diagnostics.AddRange(failure.Diagnostics);
            return failure.Diagnostics[0];
        }
    }

    // 診断が0件のときだけ生成物を持つ。診断は原文の位置順。Embed メタデータ（tagName が Embed のメタタグ。AST の children だけを辿るので、
    // 宣言の metadata の別名を二重に数えない）の数と、そのうち symbol 属性を持つもの（FFDec が SWF のシンボルと結び付けた形）を数える。
    public FileResult Result(string? code, IReadOnlyList<string>? scriptGlobals = null)
    {
        var embeds = Root.Walk().Where(n => n.Text("tagName") == "Embed").ToArray();
        var symbols = embeds.Count(n => n.Data.TryGetProperty("attributes", out var attributes)
            && attributes.EnumerateArray().Any(a => a.GetProperty("key").GetString() == "symbol"));
        return new(Source, Classification, Class != null ? Class.Name + ".g.cs" : null, _diagnostics.Count == 0 ? code : null, _diagnostics.Order().ToArray(),
            Lines, embeds.Length, symbols, scriptGlobals ?? Array.Empty<string>());
    }
}
