using System.Reflection;

namespace As3Transpiler.Translation;

// 診断の大分類（設計 §4.8）。A2（動的オブジェクトモデル）で意味のなくなった分類（動的な受け手・値モデル・コレクション・例外・画像 API）は消した。
public enum DiagnosticCategory
{
    Input,          // 入力の誤り（AST の契約違反・診断付き AST・クラス名の重複・継承の循環など）。即時に全体を失敗にする
    Declaration,    // 宣言（クラス・メンバー・ローカルの宣言の形）
    LanguageRule,   // 言語規則（未対応の構文・根拠を確かめていない形）
    ExternalApi,    // Runtime に無い Flash・組込みの型とメンバー、解決できない名前
}

// 安定した診断コード。Id（"大分類.名前"）を集計のキーにする。Fatal のコードは回復せず、即時に全体を失敗にする。
public sealed record DiagnosticCode(DiagnosticCategory Category, string Name, bool Fatal = false)
{
    public string Id => $"{Category}.{Name}";
    public override string ToString() => Id;
}

// 診断コードの一覧（正本）。名前は集計に使う。文言・詳細との対応は README の「診断コードの一覧」。
public static class DiagnosticCodes
{
    // ---- 入力の誤り（即時失敗） ----
    public static readonly DiagnosticCode SourcePath = new(DiagnosticCategory.Input, "SourcePath", true);
    public static readonly DiagnosticCode AstContract = new(DiagnosticCategory.Input, "AstContract", true);
    public static readonly DiagnosticCode ParserDiagnostic = new(DiagnosticCategory.Input, "ParserDiagnostic", true);
    public static readonly DiagnosticCode SourceHash = new(DiagnosticCategory.Input, "SourceHash", true);
    public static readonly DiagnosticCode DuplicateClass = new(DiagnosticCategory.Input, "DuplicateClass", true);
    public static readonly DiagnosticCode DuplicateOutputName = new(DiagnosticCategory.Input, "DuplicateOutputName", true);
    public static readonly DiagnosticCode InheritanceCycle = new(DiagnosticCategory.Input, "InheritanceCycle", true);
    // 宣言のない裸の名前の一覧（ScriptGlobalList。設計 §4.7）の形の誤りと、入力と合わない行（入力に無いファイル・使われない名前）。
    public static readonly DiagnosticCode ScriptGlobals = new(DiagnosticCategory.Input, "ScriptGlobals", true);

    // ---- 宣言 ----
    public static readonly DiagnosticCode SingleClass = new(DiagnosticCategory.Declaration, "SingleClass");
    public static readonly DiagnosticCode NamedPackage = new(DiagnosticCategory.Declaration, "NamedPackage");
    public static readonly DiagnosticCode PackageItem = new(DiagnosticCategory.Declaration, "PackageItem");
    public static readonly DiagnosticCode Inheritance = new(DiagnosticCategory.Declaration, "Inheritance");
    public static readonly DiagnosticCode NonPublicClass = new(DiagnosticCategory.Declaration, "NonPublicClass");
    public static readonly DiagnosticCode FileName = new(DiagnosticCategory.Declaration, "FileName");
    public static readonly DiagnosticCode Metadata = new(DiagnosticCategory.Declaration, "Metadata");
    public static readonly DiagnosticCode NameConflict = new(DiagnosticCategory.Declaration, "NameConflict");
    public static readonly DiagnosticCode Const = new(DiagnosticCategory.Declaration, "Const");
    public static readonly DiagnosticCode DuplicateMember = new(DiagnosticCategory.Declaration, "DuplicateMember");
    public static readonly DiagnosticCode DuplicateLocal = new(DiagnosticCategory.Declaration, "DuplicateLocal");
    public static readonly DiagnosticCode UnsupportedMember = new(DiagnosticCategory.Declaration, "UnsupportedMember");
    public static readonly DiagnosticCode NoBody = new(DiagnosticCategory.Declaration, "NoBody");
    public static readonly DiagnosticCode Access = new(DiagnosticCategory.Declaration, "Access");
    public static readonly DiagnosticCode Override = new(DiagnosticCategory.Declaration, "Override");

    // ---- 言語規則 ----
    public static readonly DiagnosticCode UnsupportedNode = new(DiagnosticCategory.LanguageRule, "UnsupportedNode");
    public static readonly DiagnosticCode AstShape = new(DiagnosticCategory.LanguageRule, "AstShape");
    public static readonly DiagnosticCode Identifier = new(DiagnosticCategory.LanguageRule, "Identifier");
    public static readonly DiagnosticCode OptionalParameter = new(DiagnosticCategory.LanguageRule, "OptionalParameter");
    public static readonly DiagnosticCode SuperCall = new(DiagnosticCategory.LanguageRule, "SuperCall");
    public static readonly DiagnosticCode FieldInitializer = new(DiagnosticCategory.LanguageRule, "FieldInitializer");
    public static readonly DiagnosticCode AssignmentTarget = new(DiagnosticCategory.LanguageRule, "AssignmentTarget");
    public static readonly DiagnosticCode Literal = new(DiagnosticCategory.LanguageRule, "Literal");
    public static readonly DiagnosticCode ArgumentCount = new(DiagnosticCategory.LanguageRule, "ArgumentCount");
    // クラス名・型名の呼出し（キャスト）のうち、意味を確かめていない型（Array・Date・XML ほか。原作のキャストは数値・String・Boolean・入力のクラスだけ）。
    public static readonly DiagnosticCode ClassCast = new(DiagnosticCategory.LanguageRule, "ClassCast");
    // 原作に無く、規則を置いていない式の形（詳細に形の名前）。
    public static readonly DiagnosticCode UnsupportedExpression = new(DiagnosticCategory.LanguageRule, "UnsupportedExpression");

    // ---- Runtime に無い外部 API・解決できない名前 ----
    // 使った箇所で数える（import しただけでは診断しない）。詳細の型は AS3 の単純名、メンバーは `型.名前`（最上位の関数は名前）。
    public static readonly DiagnosticCode UnregisteredType = new(DiagnosticCategory.ExternalApi, "UnregisteredType");
    public static readonly DiagnosticCode UnregisteredMember = new(DiagnosticCategory.ExternalApi, "UnregisteredMember");
    public static readonly DiagnosticCode UnregisteredConstructor = new(DiagnosticCategory.ExternalApi, "UnregisteredConstructor");
    public static readonly DiagnosticCode AmbiguousMember = new(DiagnosticCategory.ExternalApi, "AmbiguousMember");
    public static readonly DiagnosticCode WriteOnly = new(DiagnosticCategory.ExternalApi, "WriteOnly");
    public static readonly DiagnosticCode ReadOnly = new(DiagnosticCategory.ExternalApi, "ReadOnly");
    public static readonly DiagnosticCode UnresolvedIdentifier = new(DiagnosticCategory.ExternalApi, "UnresolvedIdentifier");

    // 全コード（Id の序数順）。静的フィールドの初期化の後に初めて作る（宣言の順に依らない）。
    public static IReadOnlyList<DiagnosticCode> All => AllCodes.Value;

    private static readonly Lazy<IReadOnlyList<DiagnosticCode>> AllCodes = new(() => typeof(DiagnosticCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(DiagnosticCode))
        .Select(f => (DiagnosticCode)f.GetValue(null)!)
        .OrderBy(c => c.Id, StringComparer.Ordinal)
        .ToArray());
}

// 1件の診断。位置は原文（AST の source）の1始まりの行・列。Detail は集計用の値（NodeID 名・未解決の名前・宣言型など）、
// Message は人が読むための文言。並びは原文の位置順（source → 行 → 列 → コード → 詳細 → 文言の序数比較）。
public sealed record Diagnostic(DiagnosticCode Code, string Source, int Line, int Column, string Detail, string Message) : IComparable<Diagnostic>
{
    public int CompareTo(Diagnostic? other)
    {
        if (other is null) return 1;
        var order = string.CompareOrdinal(Source, other.Source);
        if (order == 0) order = Line.CompareTo(other.Line);
        if (order == 0) order = Column.CompareTo(other.Column);
        if (order == 0) order = string.CompareOrdinal(Code.Id, other.Code.Id);
        if (order == 0) order = string.CompareOrdinal(Detail, other.Detail);
        if (order == 0) order = string.CompareOrdinal(Message, other.Message);
        return order;
    }

    public override string ToString() => $"{Source}:{Line}:{Column}: {Code.Id}: {Message}";
}

// 1 AS3 ファイルの生成結果と分類。診断が0件のときだけ生成成功（Success）とし、クラスを取り出せたファイルは Code（生成した C#）を持つ。
// Flex（mx/）は変換対象外で、診断0件で Code も出力名も持たない。FileName はクラスを取り出せたときの出力名。
// Lines は原文の行数（AST の sourceLineCount）、Embeds は Embed メタデータの数、SymbolEmbeds はそのうち symbol 属性を持つもの（進捗表の集計用）。
// ScriptGlobals は、スクリプトのグローバルオブジェクトの動的なプロパティとして生成した宣言のない裸の名前（確認済みの一覧にあって、
// 生成物が GetLex・SetLex で読み書きした名前。設計 §4.7。序数順）。
public sealed record FileResult(string Source, FileClassification Classification, string? FileName, string? Code, IReadOnlyList<Diagnostic> Diagnostics,
    int Lines, int Embeds, int SymbolEmbeds, IReadOnlyList<string> ScriptGlobals)
{
    public bool Success => Diagnostics.Count == 0;
}

// 生成の失敗。Diagnostics は原文の位置順。Message は各診断を1行ずつ並べたもの。
public sealed class TranslationException : Exception
{
    public TranslationException(IEnumerable<Diagnostic> diagnostics) : this(diagnostics.Order().ToArray()) { }

    private TranslationException(Diagnostic[] diagnostics) : base(string.Join("\n", diagnostics.Select(d => d.ToString()))) => Diagnostics = diagnostics;

    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    // 即時失敗のコードを含む（回復点で捕捉しない）。
    public bool Fatal => Diagnostics.Any(d => d.Code.Fatal);
}
