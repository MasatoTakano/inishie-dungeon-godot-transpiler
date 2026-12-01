using System.Text.Json;

namespace As3Transpiler.Translation;

internal sealed class AstNode(JsonElement data)
{
    public JsonElement Data { get; } = data;
    public string Id => Text("nodeId");
    public string Name => Text("name");
    public int Line => Data.GetProperty("position").GetProperty("line").GetInt32();
    public int Column => Data.GetProperty("position").GetProperty("column").GetInt32();
    public AstNode[] Children { get; } = data.GetProperty("children").EnumerateArray().Select(e => new AstNode(e)).ToArray();
    public string Text(string key) => Data.TryGetProperty(key, out var value) ? value.GetString() ?? "" : "";
    public bool Flag(string key) => Data.TryGetProperty(key, out var value) && value.GetBoolean();
    public int Index(string key) => Data.TryGetProperty(key, out var value) ? value.GetInt32() : -1;
    public AstNode? At(string key) => Index(key) < 0 ? null : Children[Index(key)];
    public IEnumerable<AstNode> Walk() => new[] { this }.Concat(Children.SelectMany(c => c.Walk()));
    // prune が真のノードは部分木ごと除く（回復の単位の「自部分」を取り出すのに使う）。
    public IEnumerable<AstNode> Walk(Func<AstNode, bool> prune) =>
        prune(this) ? Enumerable.Empty<AstNode>() : new[] { this }.Concat(Children.SelectMany(c => c.Walk(prune)));
}
