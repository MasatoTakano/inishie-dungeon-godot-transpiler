イニシエダンジョン（AS3 機械変換の版）
======================================

Flash ゲーム「イニシエダンジョン」の原作のプログラム（AS3）を C# へ機械変換し、Godot で動かす版です。


■ 原作の素材と BGM は入っていません

この配布物には、原作の SWF とその中の画像・効果音、BGM は入っていません。画像・効果音は遊ぶ人が自分の持つ原作の
SWF（inishie.swf）から、BGM は別に手に入れる zip（Inishie-Dungeon OST.zip。原作の SWF には BGM は入っていません）から、
同梱の extract.exe で取り出します。


■ 動く環境

- Windows 10・Windows 11 の 64 bit 版（x64）
- .NET・Godot・Java を入れる必要はありません（動かすのに要る物は同梱しています）。


■ 遊び方

1. この zip を展開します。展開したフォルダ（InishieDungeon.exe と extract.exe のあるフォルダ）を、以下「このフォルダ」と書きます。
2. 自分の持つ原作の inishie.swf を、このフォルダに置きます。
3. （任意）BGM を鳴らすときは、Inishie-Dungeon OST.zip を、zip のまま このフォルダに置きます。
4. extract.exe を 1 回ダブルクリックします。画像 66 枚・効果音 176 個（zip があれば BGM 31 曲も）を取り出し、
   結果を出して Enter を待ちます。このフォルダに assets フォルダ（画像・効果音）と bgm フォルダ（BGM）ができます。
5. InishieDungeon.exe をダブルクリックして遊びます。

extract.exe は 1 回動かせば足ります（もう一度動かすと、取り出し直します）。
このフォルダの data フォルダと data_As3Transpiler.GodotHost_windows_x86_64 フォルダは、動かすのに要ります（消さないでください）。

署名の無い exe なので、初めて開くときに Windows の SmartScreen の確認が出ることがあります（「詳細情報」→「実行」で開きます）。


■ InishieDungeon.exe がすぐ閉じるとき

起動できないときは、理由を窓で出してから閉じます。多いのは、先に extract.exe を動かしていない（assets フォルダが無い）ときです。
理由は %APPDATA%\Godot\app_userdata\AS3 Transpiler GodotHost\logs\godot.log にも出ます。


■ extract.exe が止まるとき

次のときは、何も書かずに止まります。直してから、もう一度 extract.exe を動かします。

- 「inishie.swf がありません」: このフォルダに inishie.swf を置きます。
- 「inishie.swf の SHA256 が開発に使った物と違います」: この版を作るのに使った inishie.swf と違う版の SWF です。
  この版のプログラムはその SWF から作ったので、別の版の SWF の画像・音とは組み合わせられません。
- 「… audiostock_*.mp3 が … 曲と揃いません」: Inishie-Dungeon OST.zip の中の曲が、期待する 31 曲と合いません。
- 「Inishie-Dungeon OST.zip を読めません」: zip が壊れています。手に入れ直してください。


■ BGM なしでも動きます

Inishie-Dungeon OST.zip を置かずに extract.exe を動かすと、「BGM なしで動きます」と出て、画像と効果音だけを取り出します。
ゲームは止まらずに動き、BGM が鳴らないだけです。後で zip を置いて extract.exe をもう一度動かせば、BGM が鳴ります。


■ 保存の場所

%APPDATA%\Godot\app_userdata\AS3 Transpiler GodotHost\save

save の 1 つ上（%APPDATA%\Godot\app_userdata\AS3 Transpiler GodotHost）に、ウィンドウの大きさなどの設定（host-settings.json）と
ログ（logs フォルダ）があります。


■ 文字のフォント

文字は原作と同じく ＭＳ ゴシック（Windows の MS Gothic）で描きます。MS Gothic が無い Windows では、別のフォントで描きます。


■ キー

ゲームの操作は原作と同じです。ほかに、次のキーが使えます（設定は次の起動でも戻ります）。

- F9        マップの表示範囲を広げる（今のウィンドウの大きさで選べる次の段へ）
- F10       ウィンドウの大きさを次の整数倍にする
- F11       fps（1 秒の描画の回数）を出す・消す
- Alt+Enter 全画面とウィンドウを切り替える


■ 同梱物のライセンス

licenses フォルダに、同梱している物のライセンスの表記があります。

- Godot-LICENSE.txt・Godot-COPYRIGHT.txt   Godot Engine と、Godot が含む物
- dotnet-LICENSE.txt・dotnet-THIRD-PARTY-NOTICES.txt   .NET 10 のランタイム（InishieDungeon.exe と extract.exe が同梱）
