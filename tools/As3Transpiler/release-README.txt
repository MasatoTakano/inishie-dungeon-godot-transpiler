Inishie Dungeon Godot（イニシエダンジョンの AS3 機械変換の版）
==============================================================

Flash ゲーム「イニシエダンジョン」の原作のプログラム（AS3）を C# へ機械変換し、Godot で動かす版です。

配布の zip は Windows・Linux・macOS の 3 つがあり、この README.txt はどれも同じです。OS ごとに違う所は、
「Windows」「Linux」「macOS」の見出しの所を読んでください。


■ 原作の素材と BGM は入っていません

この配布物には、原作の SWF とその中の画像・効果音、BGM は入っていません。画像・効果音は遊ぶ人が自分の持つ原作の
SWF（inishie.swf）から、BGM は別に手に入れる zip（Inishie-Dungeon OST.zip。原作の SWF には BGM は入っていません）から、
同梱の extract（Windows は extract.exe）で取り出します。


■ 動く環境

.NET・Godot・Java を入れる必要はありません（動かすのに要る物は同梱しています）。

Windows: Windows 10・Windows 11 の 64 bit 版（x64）

Linux:   x86_64 の Linux（デスクトップのある物）。ICU（libicu）が要ります（無いと起動の時点で止まります。Ubuntu 24.04 は libicu74）。
         日本語のフォントが要ります。無いと日本語の文字が出ません（例: Noto CJK。Ubuntu は fonts-noto-cjk）。

macOS:   非公式です（動作は保証しません）。Apple の有料の署名と公証を受けていないので、初めて開くときに許可の手順が
         要ります。macOS 15 以上の Apple Silicon（M1 ほか）の Mac 向けです。Intel の Mac は対象外です（動かしていません）。


■ 遊び方

1. zip を展開します。展開したフォルダ（InishieDungeon と extract のあるフォルダ）を、以下「このフォルダ」と書きます。
2. 自分の持つ原作の inishie.swf を、このフォルダに置きます。
3. （任意）BGM を鳴らすときは、Inishie-Dungeon OST.zip を、zip のまま このフォルダに置きます。
4. extract を 1 回動かします（動かし方は下の OS ごとの所）。画像 66 枚・効果音 176 個（zip があれば BGM 31 曲も）を
   取り出し、結果を出して Enter を待ちます。このフォルダに assets フォルダ（画像・効果音）と bgm フォルダ（BGM）ができます。
5. ゲームを起動して遊びます（起動の仕方は下の OS ごとの所）。

extract は 1 回動かせば足ります（もう一度動かすと、取り出し直します）。
このフォルダの data フォルダと、Windows・Linux の data_As3Transpiler.GodotHost_… フォルダは、動かすのに要ります（消さないでください）。

Windows:
- 4. は extract.exe を、5. は InishieDungeon.exe をダブルクリックします。
- 署名の無い exe なので、初めて開くときに Windows の SmartScreen の確認が出ることがあります（「詳細情報」→「実行」で開きます）。

Linux:
- 1. は、実行の権限を保つ道具（端末の unzip ほか）で展開します。権限が落ちたときは、端末でこのフォルダへ移って
    chmod +x extract InishieDungeon.x86_64
  を打ちます。
- 4. は、端末でこのフォルダへ移って ./extract を打ちます（ファイルマネージャーのダブルクリックでは、端末が開かず結果が
  見えないことがあります）。
- 5. は ./InishieDungeon.x86_64 を打ちます。

macOS（非公式）:
- 1. は、Safari で落とすと zip が自動で展開されることがあります（Safari の設定「ダウンロード後、"安全な"ファイルを開く」）。
  この配布物は、展開されたフォルダのままで使えます。
- 3. の Inishie-Dungeon OST.zip は zip のまま要ります。Safari が展開してしまったときは、ゴミ箱に入った zip を戻すか、
  上の Safari の設定を外して落とし直します。
- 4. は extract をダブルクリックします（ターミナルが開いて動きます）。
- 5. は InishieDungeon.app をダブルクリックします。
- extract と InishieDungeon.app は、初めて開くときに macOS が止めます（Apple の確認を受けていない物なので、「Apple は、
  "extract" に Mac に損害を与えたり、…検証できませんでした」の窓が出ます）。この窓には開くボタンはありません
  （「ゴミ箱に入れる」は押さないでください）。窓を閉じてから、システム設定の「プライバシーとセキュリティ」を開き、
  いちばん下の「セキュリティ」の所にある、止められた物の名前の横の「このまま開く」を押して、パスワードを入れます。
  それから、もう一度ダブルクリックします（もう一度確かめの窓が出たら、開く方を選びます）。ボタンが見当たらないときは、
  もう一度ダブルクリックして止められてから見ます。許可は初めの 1 回だけで、次からはそのまま開きます。
- このフォルダが「ダウンロード」などにあると、extract やゲームがファイルを読むときに、macOS がアクセスの許可を求めることが
  あります。許可してください（許可しないと、ゲームは起動できない理由を窓で出して閉じます）。
- 「このまま開く」が出ないなど、うまくいかないときは、代わりにターミナル（アプリケーション → ユーティリティ）で次を打ってから、
  もう一度開きます。ダウンロードした物に付く印（隔離の印）を、このフォルダの全部から外します（「このフォルダ」の所は、
  このフォルダを Finder からターミナルの窓へドラッグすると入ります）。
    xattr -dr com.apple.quarantine このフォルダ


■ ゲームがすぐ閉じるとき

起動できないときは、理由を窓で出してから閉じます。多いのは、先に extract を動かしていない（assets フォルダが無い）ときと、
macOS でこのフォルダへのアクセスを許可しなかったときです。理由は次のログにも出ます。

Windows: %APPDATA%\Godot\app_userdata\Inishie Dungeon Godot\logs\godot.log
Linux:   ~/.local/share/godot/app_userdata/Inishie Dungeon Godot/logs/godot.log
macOS:   ~/Library/Application Support/Godot/app_userdata/Inishie Dungeon Godot/logs/godot.log


■ extract が止まるとき

次のときは、何も書かずに止まります。直してから、もう一度 extract を動かします。

- 「inishie.swf がありません」: このフォルダに inishie.swf を置きます。
- 「inishie.swf の SHA256 が開発に使った物と違います」: この版を作るのに使った inishie.swf と違う版の SWF です。
  この版のプログラムはその SWF から作ったので、別の版の SWF の画像・音とは組み合わせられません。
- 「… audiostock_*.mp3 が … 曲と揃いません」: Inishie-Dungeon OST.zip の中の曲が、期待する 31 曲と合いません。
- 「Inishie-Dungeon OST.zip を読めません」: zip が壊れています。手に入れ直してください。


■ BGM なしでも動きます

Inishie-Dungeon OST.zip を置かずに extract を動かすと、「BGM なしで動きます」と出て、画像と効果音だけを取り出します。
ゲームは止まらずに動き、BGM が鳴らないだけです。後で zip を置いて extract をもう一度動かせば、BGM が鳴ります。


■ 保存の場所

Windows: %APPDATA%\Godot\app_userdata\Inishie Dungeon Godot\save
Linux:   ~/.local/share/godot/app_userdata/Inishie Dungeon Godot/save
macOS:   ~/Library/Application Support/Godot/app_userdata/Inishie Dungeon Godot/save

save の 1 つ上（Inishie Dungeon Godot のフォルダ）に、ウィンドウの大きさなどの設定（host-settings.json）と
ログ（logs フォルダ）があります。


■ 文字のフォント

文字は原作と同じく ＭＳ ゴシック（Windows の MS Gothic）で描きます。MS Gothic が無いとき（Linux・macOS ほか）は、
OS の別のフォントで描きます（字の形は原作と違います）。


■ キー

ゲームの操作は原作と同じです。ほかに、次のキーが使えます（設定は次の起動でも戻ります）。

- F8        表示の補間（60fps のなめらかな表示）を入り切りする（押すと画面の上に「補間 入」・「補間 切」が 2 秒出ます）
- F9        マップの表示範囲を広げる（今のウィンドウの大きさで選べる次の段へ）
- F10       ウィンドウの大きさを次の整数倍にする
- F11・F12  fps（1 秒に新しい絵を出した回数）を出す・消す（macOS は Fn+F12。F11 は macOS の「デスクトップを表示」が取ります）
- Alt+Enter 全画面とウィンドウを切り替える（macOS は Option+Return）

Mac のキーボードでは、F8〜F12 は fn キーを押しながら押します（macOS の設定が既定のとき）。


■ このソフトのライセンス

このソフトのうち、このソフトの作者が書いた物のライセンスは PolyForm Noncommercial License 1.0.0 です（全文は LICENSE）。
非商用の目的に限って、使う・変える・配ることができます（収益を得る目的には使えません）。
原作「イニシエダンジョン」に由来する物（原作の AS3 から作ったゲームのロジックほか）は、このライセンスに入りません。
その権利は原作の作者のものです。


■ 同梱物のライセンス

licenses フォルダに、同梱している物のライセンスの表記があります。

- Godot-LICENSE.txt・Godot-COPYRIGHT.txt   Godot Engine と、Godot が含む物
- dotnet-LICENSE.txt・dotnet-THIRD-PARTY-NOTICES.txt   .NET 11 のランタイム（ゲームと extract が同梱）
- Ruffle-LICENSE.txt   Ruffle（MIT）。ゲームの As3Transpiler.Runtime.dll（Windows・Linux は data_As3Transpiler.GodotHost_… フォルダ、
                       macOS は InishieDungeon.app の中）が含む、Ruffle から写した表
