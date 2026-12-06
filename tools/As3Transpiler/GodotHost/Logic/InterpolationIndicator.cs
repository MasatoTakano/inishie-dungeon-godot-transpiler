namespace As3Transpiler.GodotHost;

// 補間の入り切りの表示（Godot に依らない。tests でも同じソースをコンパイルする。設計 §6「ホストのキー」。plan「補間の F8 の切り替えと AOT の検討」
// §2 の 6・K3）。時刻はミリ秒（HostMain は Godot の Time.GetTicksMsec を渡す）。

// fps の表示の数（F11・F12）: 1 秒に新しい絵を Texture へ写した回数。描画（_Process）ごとに、前と違う絵を写したかを渡す。最初の描画から 1 秒の
// 区切りの格子で数え、区切りを過ぎた最初の描画で、終わった区切りの数を値にして数え直す（その描画は次の区切りに入る。最初の区切りが終わるまでは 0）。
// Godot の描画の回数（Engine.GetFramesPerSecond）は画面のリフレッシュレートのまま変わらず、補間の入り切りが見えないので、こちらを出す。
public sealed class PictureRate
{
    private const long Second = 1000;

    private long? _start;
    private int _count;

    public int Value { get; private set; }

    public void Draw(long now, bool fresh)
    {
        _start ??= now;
        long elapsed = now - _start.Value;
        if (elapsed >= Second)
        {
            Value = _count;
            _count = 0;
            _start = now - elapsed % Second;
        }
        if (fresh) _count++;
    }
}

// F8 の状態の字: 押してから 2 秒だけ「補間 入」・「補間 切」を出す。続けて押すと、最後の状態を出し直して 2 秒。押す前は出さない（null）。
public sealed class InterpolationNotice
{
    private const long Duration = 2000;

    private string? _text;
    private long _until;

    public void Toggled(bool interpolate, long now)
    {
        _text = interpolate ? "補間 入" : "補間 切";
        _until = now + Duration;
    }

    public string? Text(long now) => now < _until ? _text : null;
}
