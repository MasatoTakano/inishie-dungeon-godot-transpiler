namespace As3Transpiler.Translation;

// ファイルの分類（設計 2026-11-30 §4.7・見積もり §4.1）。Flex のほかは同じ経路で生成・診断し、進捗表は分類ごとの行で数える。
public enum FileClassification
{
    Logic,      // (1) 変換対象のロジック（下記以外）
    Asset,      // (2) 資産のクラス。空のクラスとして生成する（中身の供給はホスト）
    Flex,       // (3) Flex ライブラリ（mx/ 配下）。変換対象外（生成も診断もしない）
    Deferred,   // (4) サーバ・通信（AccessClass）。生成とコンパイルまで行う。実行時に使うかは段2の入口で決める
}

// 分類の判定。mx/ と後工程は入力ルートからの相対パス（AST の source）で、資産バインドは AST の形で決める。
internal static class Classification
{
    // 分類 Deferred のファイル。AccessClass は SWF 内の疑似サーバ（見積もり §4.6）。
    private static readonly HashSet<string> DeferredSources = new(StringComparer.Ordinal) { "AccessClass.as" };

    // 資産の基底になる Flash の型（単純名 → パッケージ）。見積もり §4.1 の資産バインド（画像・音・MovieClip）。
    private static readonly Dictionary<string, string> AssetBases = new(StringComparer.Ordinal)
    {
        ["BitmapData"] = "flash.display", ["MovieClip"] = "flash.display", ["Sound"] = "flash.media",
    };

    // asset は Asset(file) の結果が資産か（呼ぶ側が1回だけ評価する）。
    public static FileClassification Of(string source, bool asset) =>
        source.StartsWith("mx/", StringComparison.Ordinal) ? FileClassification.Flex
        : DeferredSources.Contains(source) ? FileClassification.Deferred
        : asset ? FileClassification.Asset
        : FileClassification.Logic;

    // 資産バインドならクラスの宣言と基底の単純名。基準（見積もり §4.1 と同じ）: 無名 package の単一クラスで、Embed メタデータを持ち、
    // BitmapData・Sound・MovieClip を直接継承し（その型を import している。明示またはパッケージのワイルドカード）、本体はコンストラクター
    // だけ（フィールド0・メソッド0）で、コンストラクターの本体が super(コンストラクターの引数を順に) の1文だけ。
    public static (AstNode Class, string Base)? Asset(SourceFile file)
    {
        if (file.Root.Children is not [{ Id: "PackageID", Name: "" } package] || package.Children is not [_, { Id: "BlockID" } items]) return null;
        if (items.Children.Where(n => n.Id == "ClassID").ToArray() is not [var node]) return null;
        if (!node.Children.Where(n => n.Id == "MetaTagsID").SelectMany(n => n.Children).Any(m => m.Text("tagName") == "Embed")) return null;
        if (node.At("baseClassIndex") is not { Id: "IdentifierID" } baseNode || !AssetBases.TryGetValue(baseNode.Name, out var basePackage)) return null;
        var imports = items.Children.Where(n => n.Id == "ImportID").Select(n => n.Text("importName"));
        if (!imports.Any(name => name == basePackage + "." + baseNode.Name || name == basePackage + ".*")) return null;
        if (node.Children.FirstOrDefault(n => n.Id == "BlockID")?.Children is not [{ Id: "FunctionID" } constructor] || !constructor.Flag("constructor")) return null;
        if (constructor.At("bodyIndex")?.Children is not [{ Id: "FunctionCallID" } call] || call.At("calleeIndex")?.Id != "SuperID") return null;
        var parameters = constructor.At("parametersIndex")!.Children.Select(p => p.Name);
        var arguments = call.At("argumentsIndex")!.Children.Select(a => a.Id == "IdentifierID" ? a.Name : null);
        return arguments.SequenceEqual(parameters) ? (node, baseNode.Name) : null;
    }
}
