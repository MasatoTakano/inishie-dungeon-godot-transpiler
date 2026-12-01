using static As3Transpiler.Translation.DiagnosticCodes;

namespace As3Transpiler.Translation;

// 宣言のない裸の名前の確認済みの一覧（設計 §4.7）。生成器は、どれにも解決できない裸の名前のうち、この一覧にある名前だけを
// スクリプトのグローバルオブジェクトの動的なプロパティ（AsOps.GetLex・SetLex）として生成する。一覧に無い名前は診断のまま
// （Runtime に足りないメンバー〔FFDec は継承したメンバーに this. を付けない〕と、生成器には見分けられないため）。
// 一覧は、原作 SWF の命令（findproperty + setproperty・getlex）で確かめた名前だけを人が書く。生成器の本体はファイル名・名前を持たない。
//
// 形（テキスト）: 1 行に「ファイル 名前」の 2 語（空白区切り。ファイルは AST の source = 入力ルートからの相対パス）。`#` から行末は
// コメント、空の行は読み飛ばす。同じ行の重複・2 語でない行は入力の誤り（Input.ScriptGlobals。即時失敗）。
public sealed class ScriptGlobalList
{
    public static readonly ScriptGlobalList Empty = new("", new Dictionary<(string, string), int>());

    // 一覧の表示名（診断の source）と、(ファイル, 名前) → 一覧の行。
    private readonly string _name;
    private readonly IReadOnlyDictionary<(string Source, string Name), int> _lines;

    private ScriptGlobalList(string name, IReadOnlyDictionary<(string, string), int> lines) => (_name, _lines) = (name, lines);

    public static ScriptGlobalList Parse(string name, string text)
    {
        var lines = new Dictionary<(string, string), int>();
        var list = new ScriptGlobalList(name, lines);
        var number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            var words = raw.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            if (words.Length != 2) throw list.Error(number, "宣言のない裸の名前の一覧の行は「ファイル 名前」の 2 語です。", string.Join(" ", words));
            if (!lines.TryAdd((words[0], words[1]), number)) throw list.Error(number, $"宣言のない裸の名前の一覧に同じ行が重複しています: {words[0]} {words[1]}", $"{words[0]} {words[1]}");
        }
        return list;
    }

    // 一覧にあるファイル（序数順）と、ファイルごとの名前。
    internal IEnumerable<string> Sources => _lines.Keys.Select(key => key.Source).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
    internal IReadOnlySet<string> Names(string source) => _lines.Keys.Where(key => key.Source == source).Select(key => key.Name).ToHashSet(StringComparer.Ordinal);

    // 入力と合わない行の診断（一覧の行の位置で出す）。
    internal Diagnostic Mismatch(string source, string? name, string message)
    {
        var line = _lines.Where(entry => entry.Key.Source == source && (name == null || entry.Key.Name == name)).Min(entry => entry.Value);
        return new Diagnostic(ScriptGlobals, _name, line, 1, name == null ? source : $"{source} {name}", message);
    }

    private TranslationException Error(int line, string message, string detail) =>
        new(new[] { new Diagnostic(ScriptGlobals, _name, line, 1, detail, message) });
}
