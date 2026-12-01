using As3Transpiler.Runtime;

namespace As3Transpiler.Probe;

// ホスト（所有者契約・親状態）の記録。Runtime の記録（CursorWrite・FillRectCall・CopyPixelsCall・DrawCall）と同じ
// FlashEnvironment の記録列へ発生順に並ぶ。窓は所有者が生成順に振る識別子（1始まり）で表す。

// 1ロジックフレームの開始と終了（PlayScreen.mainFunc の while の1反復。play_speed=1）。
public sealed record FrameBegan(int Frame) : FlashRecord;
public sealed record FrameEnded(int Frame) : FlashRecord;

// フレーム先頭の取込み（PlayScreen.as:1289-1292 mouse_x:int = stage.mouseX、mouse_y、over_flag=false、mouse_flag=ms_flag）。
public sealed record InputCaptured(int MouseX, int MouseY, bool MouseFlag) : FlashRecord;

// PC への座標転記（PlayerChara.moveAction の PlayerChara.as:62-63。PlayScreen.as:1643 から呼ばれる）。
public sealed record PcInputTransferred(int MouseX, int MouseY) : FlashRecord;

// PC.button_flag への書込み（書いた側によらず、所有者の PlayScreen.as:1647/:2198 と WindowBase.as:119 の全て）。
public sealed record ButtonFlagWritten(bool Value) : FlashRecord;

// PlayScreen.over_flag への集約（`over_flag += 子.over_flag`）。先行UIは PlayScreen.as:2151 の menuIcon の位置、窓は menuFrame の :2238。
public enum OverSource { PrecedingUi, Window }
public sealed record OverAggregated(OverSource Source, bool Added, bool Result) : FlashRecord;

// 窓の生成（PlayScreen.as:2159 の位置。その回は更新しない）・存在中の要求の無視（ホスト独自）・更新・参照解除（menuFrame :2249 の null 代入）。
public sealed record WindowCreated(int Window) : FlashRecord;
public sealed record WindowRequestIgnored(int Window) : FlashRecord;
public sealed record MoveBaseCalled(int Window) : FlashRecord;
public sealed record MoveBaseReturned(int Window, bool Result) : FlashRecord;
public sealed record WindowReleased(int Window) : FlashRecord;

// 親契約の外部サービスへの要求: snds.sndPlay(番号)（W13）と myFont.TextBmp(文字列, スタイル)（戻り画像の識別子）。
public sealed record SoundRequested(int Number) : FlashRecord;
public sealed record TextBmpCalled(string Text, int Style, int Result) : FlashRecord;
