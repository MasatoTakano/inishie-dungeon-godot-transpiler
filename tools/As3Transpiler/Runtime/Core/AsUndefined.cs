namespace As3Transpiler.Runtime;

// AS3 の undefined。動的な値（object）の中で、1つだけの印として使う（設計 §4.2）。null は C# の null。
public sealed class AsUndefined
{
    [As3Hidden]
    public static readonly AsUndefined Value = new();
    private AsUndefined() { }
    public override string ToString() => "undefined";
}
