# inishie-dungeon-godot-transpiler

Flash ゲーム「イニシエダンジョン」を、Flash Player なしで Windows・Linux・macOS 上で遊べるようにするプロジェクトです。原作のプログラム（ActionScript 3）を C# へ機械変換し、Godot で動かします。配布物は「Inishie Dungeon Godot」という名前の zip です。

配布物には、原作の画像・効果音と BGM は含まれていません。遊ぶには、原作の SWF ファイル（`inishie.swf`）を自分で用意してください。BGM を鳴らす場合は、`Inishie-Dungeon OST.zip` も用意してください（なくても遊べます）。

ライセンスは PolyForm Noncommercial License 1.0.0 です（非商用に限ります。詳しくは「[ライセンス](#ライセンス)」）。

## 使い方

遊ぶだけなら、開発用のツール（.NET・Godot・Java・Python・FFDec）は必要ありません。

1. このリポジトリの [Releases](https://github.com/MasatoTakano/inishie-dungeon-godot-transpiler/releases) から、OS に合った zip をダウンロードして展開します。
2. 原作の `inishie.swf` を、展開したフォルダに置きます。
3. （任意）`Inishie-Dungeon OST.zip` を、展開せずに zip のまま同じフォルダに置きます。置かなければ BGM が鳴らないだけです。
4. 同梱の `extract` を 1 回実行します。`inishie.swf` から画像と効果音を、OST.zip から BGM を取り出します。
5. ゲームを起動します。

| OS | zip | `extract` の実行方法 | ゲームの起動 |
|---|---|---|---|
| Windows 10・11（x64） | `inishie-dungeon-<日付>-windows.zip` | `extract.exe` をダブルクリック | `InishieDungeon.exe` |
| Linux（x86_64） | `inishie-dungeon-<日付>-linux.zip` | 端末で `./extract` | `./InishieDungeon.x86_64` |
| macOS 15 以降（Apple Silicon・非公式） | `inishie-dungeon-<日付>-macos.zip` | `extract` をダブルクリック | `InishieDungeon.app` |

- **Linux:** 実行権限を保持できるツール（`unzip` など）で展開してください。日本語フォントが必要です。
- **macOS:** 非公式対応です（動作は保証しません）。Apple の有料の署名・公証を受けていないため、`extract` と `InishieDungeon.app` は初回起動時に macOS にブロックされます。システム設定の「プライバシーとセキュリティ」で「このまま開く」を押して許可してください（ターミナルは不要です）。Safari が自動で展開したフォルダのままでも使えます。

詳しい手順やトラブル時の対処は、zip に同梱の `README.txt` を参照してください（3 つの zip で共通です。原本は [`tools/As3Transpiler/release-README.txt`](tools/As3Transpiler/release-README.txt)）。

## 原作との違い

原作はサーバにつながって遊ぶオンラインゲームでした。このプロジェクトが変換する `inishie.swf` はサーバなしで動く版で、サーバの代わりの処理をゲームの中に持っています。このプロジェクトは、その SWF のゲームの中身をそのまま動かしたうえで、遊びやすくする機能を追加し、SWF の不具合と、サーバの代わりの処理が未完成な所を補っています。一方、サーバにはつながらないので、オンライン版の機能の一部は使えません。

### 追加した機能

ゲームの操作は原作と同じです。ほかに、次のキーが使えます。キーで変えた設定は、次に起動したときにも引き継がれます。

| キー | 機能 |
|---|---|
| F8 | なめらかな表示の入・切を切り替えます（最初は入）。ゲームの進み（1 秒に 30 回）は原作のままで、その間の絵を補って 60fps 相当で表示します。押すと、画面の上に「補間 入」・「補間 切」が 2 秒間表示されます |
| F9 | ダンジョンと街で、マップの見える範囲を原作の 4/3 倍・3/2 倍・2 倍の順に広げ、その次は原作の範囲に戻します。広がるのはマップだけで、メニューや文字の大きさは変わりません。ウィンドウの倍率によっては選べない範囲があり、その範囲は飛ばします（ウィンドウが 1 倍のときは広げられません） |
| F10 | ウィンドウを次の整数倍の大きさにします（1 倍から画面に収まる最大の倍率まで順に大きくし、その次は 1 倍に戻します）。全画面表示の間は効きません。ウィンドウの枠をドラッグして大きさを変えることはできません |
| F11・F12 | fps（1 秒間に新しい絵を表示した回数）を表示・非表示にします |
| Alt+Enter | 全画面表示とウィンドウ表示を切り替えます |

- macOS では、Alt+Enter の代わりに Option+Return を使います。F キーは fn キーを押しながら押します。F11 は macOS が「デスクトップを表示」に使うので、fps の表示には F12 を使ってください。

ゲームの中では、次の点が原作の SWF と違います。

- **BGM:** `Inishie-Dungeon OST.zip` から取り出した曲を BGM として鳴らします。原作の SWF は BGM を鳴らしません。
- **リプレイ:** 墓の画面の「リプレイ」と、タイトル画面のログのアイコン（「ログをひらく」）から、自分の冒険のリプレイを見られます。リプレイは、キャラクターが倒れたときや「にっしを つける」を押したときなどに、この PC の中に保存されます（ログのアイコンで見られるのは最新の 1 件です）。原作の SWF はリプレイを保存しないので、見ることができません。
- **墓の文:** 墓の画面に、倒れたときの時刻・レベル・階・倒した相手・死因を表示します。原作の SWF は、決まった仮の文を表示します。
- **ザイーガから買う品:** 装備・契約書・巻物・タウンポータル・こころえの中から選び、装備と契約書にはオプションが付きます。買った回数も数えます。原作の SWF では、品はいつもスモールライフポーションで、回数も数えません。品の種類と出る割合は、オンライン版の記録から推定したものです。
- **ひみつのコードと贈り物:** 違うコードを入れるとエラーを表示します。贈り物には受け取った日時と残りの日数を表示し、30 日を過ぎた贈り物は消えます（30 日で消えるのは、オンライン版の動きからの推測です）。原作の SWF では、違うコードでも成功と表示され、贈り物の日時と残りの日数は正しく表示されません。
- **アカウント:** ログイン・ログアウト・新規登録・パスワードの変更を、この PC の中で行えます。初めて起動したときは、ID `testid`・パスワード `testPass` の登録済みのアカウントで始まります。ログアウトしたアカウントは 1 つだけ保存され、ログインすると元に戻せます。原作の SWF では、これらの操作はエラーになります。
- **ミニマップのユニークアイテム:** 魔法のコンパスで表示するミニマップで、床に落ちているユニークアイテムを赤紫の点で表示します（ほかのアイテムは原作どおり黄色の点です）。

### 直した不具合

原作の SWF で起きる、次の不具合を直しています。

- 自分がうしの姿のときに、うしに話しかけると、会話のデータがないためエラーで止まる（この版では、会話を開かずに鳴き声だけが鳴ります）。
- データを初期化してから新しく始めると、最初の階を読み込むところでエラーで止まる。
- 同じ階で、仲間や自分のキャラクターが続けて倒れると、そこで止まる。
- れんしゅうモードとチャレンジモードで「にっしを つける」を押したり、エラーを報告したりすると、送信中の表示のまま進まなくなる。

### オンライン版でできて、この版でできないこと

次の機能はサーバが必要なので、この版では使えません。

- ほかのプレイヤーのリプレイを見ること（見られるのは、自分のリプレイだけです）。
- レスキュー（倒れたほかのプレイヤーの隊を、魂を 1 つ使って助けに行くこと）。
- ダンジョンで、ほかのプレイヤーの隊や、ゾンビになったほかのプレイヤーのキャラクターに出会うこと。
- リプレイや日誌を URL で共有すること（墓の画面などにある Twitter のボタンは表示しません）。
- ほかの PC で同じアカウントを使うこと（アカウントとセーブデータは、その PC の中だけにあります）。ログインの履歴も表示されません。
- 原作の SWF が知らないひみつのコードを使うこと。
- エラーの報告を作者に送ること。

## システム構成

原作の AS3 をトランスコンパイラで C# へ機械変換し、その生成コードを Godot の上で動かします。Godot に依存するのは GodotHost だけで、生成コード・Host・Runtime は Godot に依存しない .NET のライブラリです。

```mermaid
flowchart TB
  AS3["原作の AS3"]
  TP["トランス<br>コンパイラ<br>（C# へ変換）"]
  GODOT["Godot"]
  GH["GodotHost"]
  HOST["Host"]
  GC["生成コード（C#）"]
  RT["Runtime"]

  AS3 --> TP --> GC
  GODOT <--> GH --> HOST --> GC --> RT
```

| 部品 | 役割 |
|---|---|
| トランスコンパイラ | 原作の AS3 を C# へ機械変換する。frontend（Java。Apache Royale の構文解析器で AS3 を解析し、AST JSON を出力）と、生成器（C#。AST JSON から `*.g.cs` を生成）からなる |
| 生成コード | 変換した原作のゲームのロジック。リポジトリには含めず、開発用 PC で生成する |
| Runtime | 生成コードが使う Flash の API と AS3 の言語機能を、.NET で再現する |
| Host | Flash Player の役。生成コードの `Main` を起動し、フレームの進行・入力・ファイルと音の入出力を受け持つ |
| GodotHost | Godot のプロジェクト。Godot と Host の間で、入力・画面・音をやりとりする |
| Godot | ゲームエンジン（4.7.2 .NET 版）。ウィンドウ・描画・音・入力を受け持つ |

- 原作の AS3 は、FFDec で `inishie.swf` から書き出します。画像・効果音・BGM は、抽出ツール（`extract`）が `inishie.swf` と OST.zip から取り出します（「[素材の扱い](#素材の扱い)」）。
- Host・生成コード・Runtime は Godot に依存しないので、GodotHost を使わずにヘッドレスで動かすこともできます（検証用。`tools/As3Transpiler/README.md` の「[Host のヘッドレスの実行](tools/As3Transpiler/README.md#host-のヘッドレスの実行hostrun)」）。

生成コードは手で修正しない構成です。原作のバグの修正や機能の追加は次の 2 か所で行うので、原作の AS3 から生成し直しても修正は失われません。

- **変換前の AS3 に当てる差分**（[`tools/As3Transpiler/source-fixes.txt`](tools/As3Transpiler/source-fixes.txt)。詳しくは `tools/As3Transpiler/README.md` の「[入力の差分の一覧](tools/As3Transpiler/README.md#入力の差分の一覧source-fixestxt)」）: ゲームの中身に関わる修正です。例えば、うしの姿で話しかけると会話データがなくエラーになる原作の不具合の修正や、ミニマップでユニークアイテムを色分けする機能の追加です。
- **Host・GodotHost の処理**: ゲームの外側の機能です。例えば、ウィンドウの拡大・全画面表示や、フレームの間を補って滑らかに見せる表示です。

追加した機能と直した不具合の一覧は「[原作との違い](#原作との違い)」にあります。

各部品の詳しい構成は [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md) にあります。

## 開発

生成コードは原作の AS3 を機械変換したものなので、リポジトリには含めず、開発用 PC で原作の AS3 から生成します。そのため、開発には原作の AS3 を書き出す FFDec と、構文解析に使う JDK が必要です。以下の手順とコマンドは、Windows での開発を想定しています。

初めて環境を作るときは、次の 1〜3 を順に行ってください。コマンドは cmd で、リポジトリのルートで実行します。ツールの構成・コマンド・検証方法の詳細は [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md)、作業ルールは [`AGENTS.md`](AGENTS.md) にあります。

### 1. 必要なツールの導入

| ツール | バージョン | 用途 |
|---|---|---|
| Git | — | クローン |
| Python（`py`） | 3.13 | スクリプトとテスト。追加パッケージは不要 |
| JDK（`java`・`javac` に PATH を通す） | 25 | 生成: 原作の AS3 の構文解析（Royale の構文解析器を呼ぶブリッジをコンパイルして実行） |
| FFDec（JPEXS Free Flash Decompiler） | 21.0.5 | 生成: 原作の AS3 の書き出し |
| .NET SDK | 11.0.100 以上 | すべてのプロジェクト（対象は net11.0。ルートの `global.json` で SDK 11 を選択） |
| Godot .NET 版 | 4.7.2-stable mono | GodotHost。`godot` というコマンド名で呼べるようにする |
| rcodesign（apple-codesign） | 0.29.0 | 配布 zip の作成時のみ（「[配布 zip の作成](#配布-zip-の作成)」） |

- テストと Godot は、SDK 11 に含まれる .NET 11 ランタイムで動きます。
- `godot` で呼べるようにするには、たとえば Godot の console 版の exe を呼び出す `godot.cmd` を、PATH の通った場所に置きます（`run.cmd` も `godot` を呼びます）。
- 初回はネットワーク接続が必要です。frontend が Maven Central から JAR を 7 個ダウンロードして SHA256 で検証し（`tools/As3Transpiler/frontend/dependencies.json`。キャッシュは `%TEMP%\opencode\as3-transpiler-poc`）、NuGet が nuget.org から Godot.NET.Sdk などを取得します。
- 文字は、原作と同じＭＳ ゴシック（Windows の `MS Gothic`）で描画します。ない場合は Godot の既定フォントで描画します。

### 2. 必要なファイルの配置

クローンしたリポジトリのルートに `inishie.swf` と `Inishie-Dungeon OST.zip` を置き、ルートで次のコマンドを実行します。開発では OST.zip も必要です（テストが `bgm/` を読むため）。

```bat
java -jar "C:\Program Files (x86)\FFDec\ffdec.jar" -export script ffdec_export\script inishie.swf
py -c "import pathlib; [p.write_bytes(p.read_bytes().replace(b'\r\n', b'\n')) for p in pathlib.Path('ffdec_export/script/scripts').rglob('*.as')]"
dotnet run --project tools/As3Transpiler/Extract -- --root . --no-wait
```

1. **FFDec での書き出し:** スクリプトだけを書き出します（形式は既定の AS）。FFDec のパスはインストール先に合わせてください。
2. **AS3 の改行の変換:** FFDec は AS3 を CRLF で書き出すため、LF に変換します。進捗表（`docs/coverage/As3Transpiler.md`）は LF の AS3 から作ったので、LF にしておけば `diagnose.py` の実行後に `git status` が空になり、書き出し結果が同じであることを確認できます。CRLF のままでも生成コードは同じで、進捗表の原文マニフェストの指紋が 1 行変わるだけです。
3. **抽出ツールの実行:** `assets/`（画像・効果音）と `bgm/`（BGM）を書き出します。配布 zip の `extract`（Windows は `extract.exe`）と同じものです。

### 3. 生成・起動確認

コードを生成し、GodotHost をビルドして、ヘッドレスで起動できることを確認します。

```bat
chcp 65001
set PYTHONIOENCODING=utf-8
py tools/As3Transpiler/diagnose.py
dotnet build tools/As3Transpiler/GodotHost/As3Transpiler.GodotHost.csproj
godot --headless --path tools/As3Transpiler/GodotHost -- --quit-at=300 --seed=1 --save-dir=%TEMP%\as3t-check
```

ログに `[画面] F13 Main[TitleScreen]` と `[終了] … 捕まえられなかった AS3 の Error 0 件・止まり なし` が出れば、正常に起動しています。あとは `run.cmd` でウィンドウを開いて遊べます（「[開発版の動作確認](#開発版の動作確認)」）。

### 開発版の動作確認

ルートにある起動用のバッチファイルを使います。どちらも GodotHost をビルドしてからウィンドウで起動し、引数は GodotHost に渡されます（例: `run.cmd --seed=1`）。

| バッチ | 内容 |
|---|---|
| `run.cmd` | セーブデータは `%LOCALAPPDATA%\as3t-play\save`（毎回同じ場所）。起動ごとに `%LOCALAPPDATA%\as3t-play\<日時>\` を作り、ログ `godot.log` とプレイの記録 `record\`（`--record`）を残す |
| `run-movie.cmd` | `run.cmd` に加えて、Godot の Movie Maker で録画する（画面と音。起動したフォルダの `movie-<日時>.avi`。30 fps・実時間） |

プレイの記録の再生方法は、`tools/As3Transpiler/README.md` の「[Host のヘッドレスの実行](tools/As3Transpiler/README.md#host-のヘッドレスの実行hostrun)」を参照してください。

### 配布 zip の作成

利用者向けの配布物（`release/inishie-dungeon-<日付>-windows.zip`・`-linux.zip`・`-macos.zip`）を、リポジトリのルートで一度に作成します。

```bat
py tools/As3Transpiler/release.py --rcodesign C:\tools\rcodesign\rcodesign.exe
```

必要なもの（足りない場合は、ツールが案内を出して止まります）:

- 「[必要なツールの導入](#1-必要なツールの導入)」のすべてのツールと、「[必要なファイルの配置](#2-必要なファイルの配置)」のファイル（生成に使います）。
- **rcodesign:** GitHub の indygreg/apple-platform-rs のリリースから `apple-codesign-0.29.0-x86_64-pc-windows-msvc.zip` を入手して展開し（例: `C:\tools\rcodesign\rcodesign.exe`）、`--rcodesign` で指定します（PATH に置けば指定は不要です）。macOS の `.app` の再署名に使います（Godot 4.7.2 の署名の不具合を回避するためで、Godot 側で修正されるまでの措置です）。
- **Godot 4.7.2 .NET 版のエクスポートテンプレート:** `%APPDATA%\Godot\export_templates\4.7.2.stable.mono` に `windows_release_x86_64.exe`・`linux_release.x86_64`・`macos.zip` が必要です。Godot エディターの「エディター → エクスポートテンプレートを管理」からインストールします。

次のものは不要です。

- macOS 版 `extract` の ad-hoc 署名のためのツール（.NET SDK 11 が Windows 上で署名します）。
- exe のアイコンと製品名を書き込むツール（rcedit など。Godot 4.7.2 がエクスポート時に書き込みます）。

処理の流れ:

1. コードを生成します（`diagnose.py`）。
2. OS ごとに `extract` を publish します。
3. GodotHost を .NET ランタイムごとエクスポートします。macOS 版は `.app` を rcodesign で再署名します。
4. `data/*.xml`・`README.txt`・`LICENSE`・`licenses/` を加えて zip にします（Linux・macOS の実行ファイルには Unix の実行権限 755 を付けます）。
5. 中身の一覧（`release/inishie-dungeon-<日付>-<OS>.txt`）を書き出し、原作の素材が含まれていないことを確認します。

実装の詳細は `tools/As3Transpiler/README.md` の「[配布の zip](tools/As3Transpiler/README.md#配布の-zipreleasepy)」にあります。

### worktree での作業

素材のファイルは Git で管理していないため、`git worktree add` で作った worktree には存在しません。ツールとテストは worktree のルートからファイルを読むので、worktree のルートに、main の作業ツリーにある素材へのジャンクション（`ffdec_export`・`assets`・`bgm`）と、`inishie.swf` のハードリンクを作ります（`data/` は Git で管理しているので不要です）。

作成（main の作業ツリーのルートで実行）:

```bat
cd .worktrees\<ブランチ名>
for %d in (ffdec_export assets bgm) do mklink /J %d ..\..\%d
mklink /H inishie.swf ..\..\inishie.swf
```

削除（worktree を消す前に、作成時と同じく main の作業ツリーのルートで実行）:

```bat
cd .worktrees\<ブランチ名>
for %d in (ffdec_export assets bgm) do rmdir %d
del inishie.swf
```

- ブランチ名に `/` が含まれる場合は、`..\..\` を階層の深さに合わせてください（例: `chore/x` なら `..\..\..\%d`・`..\..\..\inishie.swf`）。
- worktree で抽出ツールを実行すると、ジャンクションの先（main の作業ツリーの `assets/`・`bgm/`）に書き込みます。
- ジャンクションを `rmdir` で消すときは、`/s` を付けないでください（中身は main の作業ツリーのものです）。
- ハードリンクの `del` は worktree 側のリンクだけを消します。main の作業ツリーで実行すると main の `inishie.swf` が消えるので、先頭の `cd` を省略しないでください。

## 素材の扱い

原作の SWF と、そこから取り出すもの（画像・効果音・AS3）は原作の著作物なので、リポジトリにも配布 zip にも含めません。利用者が自分で持っている `inishie.swf` から取り出します。BGM は原作の SWF には含まれておらず、利用者が別に入手します。

| ファイル | 内容 | 用意の方法 |
|---|---|---|
| `inishie.swf` | 原作の SWF | 利用者が自分で持っているものを置く |
| `assets/` | 原作の SWF に含まれる画像 66 枚と効果音 176 個 | 抽出ツール（`extract`。Windows は `extract.exe`）が `inishie.swf` から書き出す |
| `bgm/` | `Inishie-Dungeon OST.zip` の mp3 31 曲 | 利用者が別に入手した OST.zip を置き、抽出ツールが書き出す。なくても動く |
| `ffdec_export/script/scripts/` | 原作の AS3 | 開発でコードを生成するときだけ、FFDec で書き出す（「[必要なファイルの配置](#2-必要なファイルの配置)」） |
| 生成コード（ゲームのロジック） | 原作の AS3 を機械変換した C#（`*.g.cs`）と、その DLL | 開発側で生成してビルドする |
| `data/*.xml` | ゲームのデータ 19 個 | 用意は不要 |

- **`data/*.xml`:** 原作者の著作物ではなく、有志の Wiki のデータを元に作ったものです。
- **抽出ツール:** `inishie.swf` の SHA256 が開発に使ったものと異なる場合は、何も書き出さずに止まります。配布する DLL はその SWF の AS3 から作ったものなので、別の版の画像・音とは組み合わせられません。実装は `tools/As3Transpiler/README.md` の「[抽出の道具](tools/As3Transpiler/README.md#抽出の道具extract)」にあります。

## ディレクトリ構成

| 場所 | 内容 |
|---|---|
| `tools/As3Transpiler/` | 生成器・Runtime・Host（純粋な .NET）・GodotHost（Godot）・抽出ツール・配布 zip の作成ツール・Probe・テスト。構成とコマンドは [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md) |
| `data/` | ゲームのデータ（`inishie*.xml` の 19 個。「[素材の扱い](#素材の扱い)」） |
| `docs/superpowers/` | 計画・設計の文書。状態の一覧は [`docs/superpowers/DOCUMENT_STATUS.md`](docs/superpowers/DOCUMENT_STATUS.md) |
| `docs/coverage/` | 生成の進捗表 [`docs/coverage/As3Transpiler.md`](docs/coverage/As3Transpiler.md) |
| `run.cmd`・`run-movie.cmd` | 開発版の起動用バッチ（「[開発版の動作確認](#開発版の動作確認)」） |
| `LICENSE` | このリポジトリのライセンス（「[ライセンス](#ライセンス)」） |
| `AGENTS.md` | 作業ルール |
| `global.json` | .NET SDK 11 を選択する設定 |

## ライセンス

- このリポジトリの作者が書いたもののライセンスは [PolyForm Noncommercial License 1.0.0](LICENSE) です（Required Notice: Copyright (c) 2026 Masato Takano）。非商用の目的に限り、使用・改変・再配布ができます（収益を得る目的には使えません）。オープンソースのライセンスではありません。
- このライセンスが及ぶのは、このリポジトリの作者が書いたものだけです。原作に由来するもの（原作の AS3 から作った生成コード〔`tools/As3Transpiler/Generated/MTrandom.g.cs`、開発用 PC で生成する `*.g.cs`、配布 zip に含まれる生成コードの DLL〕、`tools/As3Transpiler/source-fixes.txt` や文書中の原作のコードの引用など）の権利は、原作者にあります（「[素材の扱い](#素材の扱い)」）。
- 原作『イニシエダンジョン』の作者には、別途、商用での利用も許諾します。
- Ruffle から写した表（`tools/As3Transpiler/Runtime/BitmapData.cs` の `FlashPremulFactor`）は MIT ライセンスのままです。表記は [`tools/As3Transpiler/Runtime/Ruffle-LICENSE.txt`](tools/As3Transpiler/Runtime/Ruffle-LICENSE.txt) にあります（配布 zip では `licenses/Ruffle-LICENSE.txt`）。
- プルリクエストは受け付けていません。
