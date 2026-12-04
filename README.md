# inishie-dungeon-godot-transpiler

Flash ゲーム「イニシエダンジョン」の原作 AS3 を C# へ機械変換するトランスコンパイラと、その生成物を動かすホスト。生成物は Godot 4.7.2 .NET のホスト（GodotHost）で動き、B40F のエンディング 0 まで実機で遊べた（2026-12-03。Godot 4.6.3・.NET 8 のとき）。今は真エンディング（B110）までを進めている（[`docs/superpowers/DOCUMENT_STATUS.md`](docs/superpowers/DOCUMENT_STATUS.md)）。

- 道具の構成・コマンド・規則: [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md)
- 作業の規則: [`AGENTS.md`](AGENTS.md)
- 計画・設計の状態: [`docs/superpowers/DOCUMENT_STATUS.md`](docs/superpowers/DOCUMENT_STATUS.md)
- 進捗表: [`docs/coverage/As3Transpiler.md`](docs/coverage/As3Transpiler.md)

## 構成

| 場所 | 中身 |
|---|---|
| `tools/As3Transpiler/` | 生成器・Runtime・Host（純粋 .NET）・GodotHost（Godot）・抽出の道具・配布の zip の道具・Probe・テスト |
| `data/` | ゲームのデータ（`inishie*.xml` の 19 個。「素材の扱い」） |

## 遊ぶ（配布の zip）

遊ぶだけなら、道具は要らない（.NET・Godot・Java・Python・FFDec を入れない）。配布の zip は OS ごとに 3 つ（作り方は下の「配布の zip を作る」）。macOS の版は非公式（動作は保証しない。Apple の有料の署名と公証が無いので、利用者に初めの許可の手順が要る）。

| OS | zip | extract | 起動 |
|---|---|---|---|
| Windows 10・11（x64） | `inishie-dungeon-<日付>-windows.zip` | `extract.exe` をダブルクリック | `InishieDungeon.exe` |
| Linux（x86_64。日本語のフォントが要る） | `inishie-dungeon-<日付>-linux.zip`（`unzip` ほか権限を保つ道具で展開） | 端末で `./extract` | `./InishieDungeon.x86_64` |
| macOS 15 以上（Apple Silicon。非公式） | `inishie-dungeon-<日付>-macos.zip`（Safari が展開したフォルダのままでよい） | `extract` をダブルクリック（初めは macOS が止めるので、システム設定のプライバシーとセキュリティで「このまま開く」。ターミナルは打たない） | `InishieDungeon.app`（初めは `extract` と同じに許可する。写されて動いても展開したフォルダを読む） |

1. 配布の zip を展開する。
2. 自分の持つ原作の `inishie.swf` を、展開したフォルダに置く。
3. 任意で、別に手に入れた `Inishie-Dungeon OST.zip` を zip のまま同じフォルダに置く（無ければ BGM が鳴らないだけ）。
4. `extract` を 1 回動かす（`inishie.swf` から画像・SE を、OST.zip から BGM を取り出す）。
5. 起動して遊ぶ。

詳しい手順と、止まるときの見方は zip の中の `README.txt`（3 つの zip で同じ。原本は [`tools/As3Transpiler/release-README.txt`](tools/As3Transpiler/release-README.txt)）。

## 素材の扱い

原作の SWF と、そこから取り出す物（画像・SE・AS3）は原作の著作物なので、リポジトリにも配布の zip にも入れない。利用者が自分の持つ `inishie.swf` から取り出す。BGM は原作の SWF に入っていない物で、利用者が別に手に入れる。

| 物 | 何か | リポジトリ | 配布の zip | 置き方 |
|---|---|---|---|---|
| `inishie.swf` | 原作の SWF | 入れない | 入れない | 利用者が自分の持つ物を置く |
| 画像・SE（`assets/`） | 原作の SWF の中の画像 66 枚と SE 176 個 | 入れない | 入れない | 抽出の道具（`extract`。Windows は `extract.exe`）が `inishie.swf` から書く |
| BGM（`bgm/`） | `Inishie-Dungeon OST.zip` の mp3 31 曲。原作の SWF には入っていない（原作の SWF は BGM を鳴らさない。鳴らすのは意図差分。2026-12-01 ユーザー決定） | 入れない | 入れない | 利用者が別に手に入れた OST.zip を置き、抽出の道具が書く。無くても動く |
| 原作の AS3（`ffdec_export/script/scripts/`） | 原作の SWF の中のプログラム | 入れない | 入れない | 開発で生成物を作るときだけ、FFDec で書き出す（下の「開発する」） |
| ゲームのロジック（生成物） | 原作の AS3 を機械変換した C#（`*.g.cs`）とその DLL | 入れない（`*.g.cs` は追跡しない） | 入れる（DLL。2026-12-04 ユーザー決定） | 開発の側で作ってビルドする |
| `data/*.xml` | ゲームのデータ 19 個。原作者の著作物でなく、有志の Wiki のデータを元にした物（2026-12-04 ユーザー決定） | 入れる | 入れる | 置かなくてよい |

抽出の道具は、`inishie.swf` の SHA256 が開発に使った物と違えば、何も書かずに止まる（配る DLL がその SWF の AS3 から作った物なので、別の版の画像・音と組み合わせない）。作りは [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md)「抽出の道具」。

## 開発する

生成物（ゲームのロジック）は原作の AS3 を機械変換した物なのでリポジトリに入れず、開発の PC で原作の AS3 から作る。そのため開発には、原作の AS3 を書き出す FFDec と、構文解析をする JDK が要る（遊ぶ人には要らない）。

### 道具

Windows で使う。版は、クローンしたばかりの作業ツリーで下の「始め方」を最後まで通したときの物（2026-12-04。Godot と .NET は、その後に 4.7.2 と 10 へ上げた）。

| 道具 | 版 | 使う所 |
|---|---|---|
| Git | — | クローン |
| Python（`py`） | 3.13 | 道具とテスト。追加のパッケージは要らない |
| JDK（`java`・`javac` を PATH に置く） | 25 | 生成: 原作の AS3 の構文解析（frontend。Royale の構文解析器のブリッジをコンパイルして動かす） |
| FFDec（JPEXS Free Flash Decompiler） | 21.0.5 | 生成: 原作の AS3 の書き出し |
| .NET SDK 10 | 10.0.100 以上 | 全プロジェクトの対象は net10.0（ルートの `global.json` が SDK 10 を選ぶ）。テストと Godot は SDK 10 に含まれる 10.x のランタイムで動く |
| Godot 4.7.2 の .NET 版 | 4.7.2-stable mono | GodotHost。`godot` の名前で呼べるようにする（例: console 版の exe を呼ぶ `godot.cmd` を PATH に置く。`run.cmd` も `godot` を呼ぶ） |
| rcodesign（apple-codesign） | 0.29.0 | 配布の zip を作るときだけ: macOS の `.app` の署名し直し（Godot 4.7.2 の署名の不具合の回避。Godot が直るまで）。GitHub の indygreg/apple-platform-rs のリリースの `apple-codesign-0.29.0-x86_64-pc-windows-msvc.zip` を展開して置き（例 `C:\tools\rcodesign\rcodesign.exe`）、`release.py` の `--rcodesign` で指定する（PATH に置けば要らない） |

- 初回はネットに繋ぐ。frontend が Maven Central から JAR を 7 個取って SHA256 で確かめ（`tools/As3Transpiler/frontend/dependencies.json`。キャッシュは `%TEMP%\opencode\as3-transpiler-poc`）、NuGet が nuget.org から Godot.NET.Sdk ほかを取る。
- 文字は原作のフォント（ＭＳ ゴシック）を Windows の `MS Gothic` で描く。無ければ Godot の既定のフォントで描く。

### 素材を置く

リポジトリのルートに `inishie.swf` と `Inishie-Dungeon OST.zip` を置き（開発では OST.zip も要る: テストが `bgm/` を読む）、ルートで次を実行する。

```bat
java -jar "C:\Program Files (x86)\FFDec\ffdec.jar" -export script ffdec_export\script inishie.swf
py -c "import pathlib; [p.write_bytes(p.read_bytes().replace(b'\r\n', b'\n')) for p in pathlib.Path('ffdec_export/script/scripts').rglob('*.as')]"
dotnet run --project tools/As3Transpiler/Extract -- --root . --no-wait
```

- **1 行目（FFDec の書き出し）:** スクリプトだけ（形式は既定の AS）。FFDec の場所はインストール先に合わせる。
- **2 行目（AS3 の改行）:** FFDec は AS3 を CRLF で書き出すので、LF に直す。進捗表（`docs/coverage/As3Transpiler.md`）は LF の AS3 から作ったので、LF なら `diagnose.py` の後に `git status` が空になり、書き出しが同じだと確かめられる。CRLF のままでも生成物は同じで、進捗表の原文マニフェストの指紋の 1 行だけが変わる。
- **3 行目（抽出の道具）:** `assets/`（画像・SE）と `bgm/`（BGM）を書く。配布の zip の `extract`（Windows は `extract.exe`）と同じ物。

**worktree での作業:** 素材は追跡しないので、`git worktree add` で作った worktree には無い。道具とテストは worktree のルートから読むので、worktree のルートに main の作業ツリーの素材へのジャンクション（`ffdec_export`・`assets`・`bgm`）と、`inishie.swf` のハードリンクを置く（`data/` は追跡しているので要らない）。worktree で抽出の道具を動かすと、ジャンクションの先（main の作業ツリーの `assets/`・`bgm/`）へ書く。

```bat
cd .worktrees\<ブランチ名>
for %d in (ffdec_export assets bgm) do mklink /J %d ..\..\%d
mklink /H inishie.swf ..\..\inishie.swf
```

ブランチ名に `/` があるときは、`..\..\` を深さに合わせる（例 `chore/x` は `..\..\..\%d`・`..\..\..\inishie.swf`）。worktree を消す前に、作るときと同じく main の作業ツリーのルートから worktree へ入って、次で外す（ジャンクションは `rmdir` に `/s` を付けない。中身は main の作業ツリーの物。ハードリンクの `del` は worktree のリンクだけを消す。main の作業ツリーで実行すると main の `inishie.swf` を消すので、先頭の `cd` を飛ばさない）。

```bat
cd .worktrees\<ブランチ名>
for %d in (ffdec_export assets bgm) do rmdir %d
del inishie.swf
```

### 始め方（cmd）

1. 上の「道具」を入れる。
2. クローンし、上の「素材を置く」のコマンドを実行する。
3. 生成物を作り、GodotHost をビルドする。最後の行は起動の確かめで、ログに `[画面] F13 Main[TitleScreen]` と `[終了] … 捕まえられなかった AS3 の Error 0 件・止まり なし` が出る。

```bat
chcp 65001
set PYTHONIOENCODING=utf-8
py tools/As3Transpiler/diagnose.py
dotnet build tools/As3Transpiler/GodotHost/As3Transpiler.GodotHost.csproj
godot --headless --path tools/As3Transpiler/GodotHost -- --quit-at=300 --seed=1 --save-dir=%TEMP%\as3t-check
```

4. `run.cmd` で窓で起動する。

開発で遊ぶときは、ルートの起動のバッチを使う（GodotHost をビルドしてから窓で起動する。引数は GodotHost へ渡る。例 `run.cmd --seed=1`）。

| バッチ | 中身 |
|---|---|
| `run.cmd` | 保存は `%LOCALAPPDATA%\as3t-play\save`（毎回同じ）。起動ごとの場所 `%LOCALAPPDATA%\as3t-play\<日時>\` に、ログ `godot.log` と遊びの記録 `record\`（`--record`。再生は `tools/As3Transpiler/README.md`）を残す |
| `run-movie.cmd` | `run.cmd` に、Godot の Movie Maker の録画（画面と音。起動したときのフォルダの `movie-<日時>.avi`。30 fps・実時間）を足す |

### 配布の zip を作る

利用者向けの配布物（`release/inishie-dungeon-<日付>-windows.zip`・`-linux.zip`・`-macos.zip`）を、リポジトリのルートで 1 回で作る（開発は Windows だけ）。

```bat
py tools/As3Transpiler/release.py --rcodesign C:\tools\rcodesign\rcodesign.exe
```

- 要る物: 上の「道具」（rcodesign を含む。無ければ道具が案内して止まる）と「素材を置く」（生成に使う）と、Godot 4.7.2 .NET 版の export テンプレート（`%APPDATA%\Godot\export_templates\4.7.2.stable.mono` の `windows_release_x86_64.exe`・`linux_release.x86_64`・`macos.zip`。Godot のエディターの「エディター → エクスポートテンプレートを管理」で入れる。無ければ道具が案内して止まる）。.NET SDK は 10（macOS の `extract` の ad-hoc の署名を Windows で付ける）。
- 生成 → OS ごとに `extract` の publish → GodotHost の書き出し（.NET のランタイムごと。macOS は `.app` を rcodesign で署名し直す）→ `data/*.xml`・`README.txt`・`licenses/` を足して zip にし（Linux・macOS の実行ファイルは Unix の権限 755）、中身の一覧（`release/inishie-dungeon-<日付>-<OS>.txt`）を書いて原作の素材が無いことを確かめる。作りは [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md)「配布の zip」。

## 来歴

手書きの移植版のリポジトリ（`inishie-dungeon-godot-cs`）の `tools/As3Transpiler/` で作り、2026-12-02 に分けた。分ける前の履歴は、元のリポジトリのブランチ `feature/as3-transpiler-complete`（`ace35f9ba`）にある。
