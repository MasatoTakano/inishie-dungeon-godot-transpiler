using System.Runtime.CompilerServices;
using As3Transpiler.Runtime;

namespace As3Transpiler.Tests;

// 生成物の形の試し: 生成物と同じく #line で原作の行を指し（Probe.as は試しの名前で、原作のファイルではない）、リスナーの本体 OnEvent が
// Fail を呼び、Fail が null の受け手の String のメンバーを呼ぶ（生成物の `__as3_R.AsString.substr(@param2, 0d, 5d)` と同じ形。C# の
// NullReferenceException → AS3 の TypeError #1009）。捕まえられなかった Error の記録の位置の試しに使う。
internal static class NullReceiverProbe
{
    // 記録の「原作の位置（内→外）」の期待値。
    public const string As3Frames = "Probe.as:31（NullReceiverProbe.Fail） ← Probe.as:21（NullReceiverProbe.OnEvent）";

    public static AsFunction Listener() => new((_, arguments) =>
    {
        OnEvent((Event)arguments[0]!);
        return AsUndefined.Value;
    });

#line 20 "Probe.as"
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void OnEvent(Event @event)
    {
#line 21 "Probe.as"
        Fail("logout", null);
    }

#line 30 "Probe.as"
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Fail(string param1, string? param2)
    {
#line 31 "Probe.as"
        _ = AsString.substr(param2!, 0d, 5d);
    }
#line default
}
