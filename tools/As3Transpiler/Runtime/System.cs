namespace As3Transpiler.Runtime;

// flash.system・flash.ui（実行環境・IME・セキュリティ・右クリックのメニュー）。
// 原作が使う型とメンバーを宣言する（集計 §3）。ホストへの反映・ホストからの値が要るメンバーは [As3Stub]（呼ぶと
// AsNotImplementedException）。「値を持つだけ」のメンバーは実装してある: AS3 が書いた値をそのまま持ち、ホストが読む（原作が
// 読み返さないものは、Flash Player の読取りの値の正規化を確かめていない。各メンバーのコメント）。

// flash.system.Capabilities。AS3 では静的。プレイヤーの状態なので環境ごとの実体で持つ（FlashEnvironment.Capabilities。Mouse と同じ形）。
[As3Package("flash.system")]
public sealed class Capabilities
{
    internal Capabilities() { }

    // IME を持たない環境（Godot での起動の設計 §4.2: 名前の入力は画面の文字盤で、Host は IME を通さない）。Ruffle f442d833 の
    // core/src/avm2/globals/flash/system/Capabilities.as:38-41 は true の仮置き。原作は true のときだけ IME.enabled = false を書く（Main.as:208-211）。
    public bool hasIME => false;
}

// flash.system.IME。AS3 では静的。環境ごとの実体で持つ（FlashEnvironment.IME）。
[As3Package("flash.system")]
public sealed class IME
{
    internal IME() { }

    private bool? _enabled;

    // 書いた値を持つ（Ruffle f442d833 core/src/avm2/globals/flash/system/IME.as:33-41 も値を持つだけ。IME を持たない環境なので、ホストへ
    // 反映するものは無い）。書く前の読取りの値（IME の有無と OS で決まる）は確かめていないので未実装。原作は読まない（書くのは Main.as:210・:533）。
    public bool enabled
    {
        [As3PartialStub("書く前の読取り")]
        get => _enabled ?? throw new AsNotImplementedException("IME.enabled の書く前の読取り");
        set => _enabled = value;
    }
}

[As3Package("flash.system")]
public static class Security
{
    // 何もしない（Ruffle f442d833 core/src/avm2/globals/flash/system/security.rs:74-81。Host は外への通信をしない。原作は Main.as:204 で
    // 1 回呼ぶだけ）。
    public static void loadPolicyFile(FlashEnvironment environment, string url) { }
}

// flash.ui.ContextMenu。右クリックのメニュー。原作は構築してリスナーを足し、contextMenu へ書くだけ（Main.as:192-219・:312）。
// 表示と menuSelect の配送はホスト。項目のメンバーは原作にないので置いていない。
[As3Package("flash.ui")]
public class ContextMenu : EventDispatcher;
