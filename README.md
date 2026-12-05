# inishie-dungeon-godot-transpiler

Flash ゲーム「イニシエダンジョン」の原作のプログラム（AS3）を C# へ機械変換するトランスコンパイラと、その生成物を Godot 4.7.2 .NET で動かすホスト（GodotHost）。

- **今の状態:** B40F のエンディング 0 まで、実機で遊べることを確かめた（2026-12-03。Godot 4.6.3・.NET 8 のとき）。今は真エンディング（B110）までを進めている。
- **配布物:** 名前は Inishie Dungeon Godot（窓の題・製品名）。Windows・Linux・macOS の 3 つの zip（macOS は非公式）。原作の素材は入っていない（「素材の扱い」）。
- **ライセンス:** このリポジトリの作者が書いた物は PolyForm Noncommercial License 1.0.0（「ライセンス」）。
- **文書:** 遊ぶ人は「遊ぶ」、開発する人は「開発する」から読む。リポジトリの中身と文書の場所は「構成と文書」。

## 遊ぶ

遊ぶだけなら、開発の道具（.NET・Godot・Java・Python・FFDec）は要らない。

1. OS に合う配布の zip を展開する。
2. 自分の持つ原作の `inishie.swf` を、展開したフォルダに置く。
3. 任意で、別に手に入れた `Inishie-Dungeon OST.zip` を、zip のまま同じフォルダに置く（無ければ BGM が鳴らないだけ）。
4. `extract` を 1 回動かす。`inishie.swf` から画像・SE を、OST.zip から BGM を取り出す。
5. ゲームを起動する。

| OS | 配布の zip | `extract` の動かし方 | 起動 |
|---|---|---|---|
| Windows 10・11（x64） | `inishie-dungeon-<日付>-windows.zip` | `extract.exe` をダブルクリック | `InishieDungeon.exe` |
| Linux（x86_64） | `inishie-dungeon-<日付>-linux.zip` | 端末で `./extract` | `./InishieDungeon.x86_64` |
| macOS 15 以上（Apple Silicon。非公式） | `inishie-dungeon-<日付>-macos.zip` | `extract` をダブルクリック | `InishieDungeon.app` |

- **Linux:** 実行の権限を保つ道具（`unzip` ほか）で展開する。日本語のフォントが要る。
- **macOS:** 非公式（動作は保証しない）。Apple の有料の署名と公証を受けていないので、`extract` と `InishieDungeon.app` は初めて開くときに macOS が止める。システム設定の「プライバシーとセキュリティ」で「このまま開く」を押して許可する（ターミナルは使わない）。Safari が展開したフォルダのままで使える。`InishieDungeon.app` は、macOS が別の場所へ写して動かしても、展開したフォルダを読む。

詳しい手順と、止まるときの見方は zip の中の `README.txt`（3 つの zip で同じ。原本は [`tools/As3Transpiler/release-README.txt`](tools/As3Transpiler/release-README.txt)）。

## 素材の扱い

原作の SWF と、そこから取り出す物（画像・SE・AS3）は原作の著作物なので、リポジトリにも配布の zip にも入れない。利用者が自分の持つ `inishie.swf` から取り出す。BGM は原作の SWF に入っていない物で、利用者が別に手に入れる。

| 物 | 中身 | リポジトリ | 配布の zip | 用意の仕方 |
|---|---|---|---|---|
| `inishie.swf` | 原作の SWF | 入れない | 入れない | 利用者が自分の持つ物を置く |
| `assets/` | 原作の SWF の中の画像 66 枚と SE 176 個 | 入れない | 入れない | 抽出の道具（`extract`。Windows は `extract.exe`）が `inishie.swf` から書く |
| `bgm/` | `Inishie-Dungeon OST.zip` の mp3 31 曲 | 入れない | 入れない | 利用者が別に手に入れた OST.zip を置き、抽出の道具が書く。無くても動く |
| `ffdec_export/script/scripts/` | 原作の AS3 | 入れない | 入れない | 開発で生成物を作るときだけ、FFDec で書き出す（「素材を置く」） |
| 生成物（ゲームのロジック） | 原作の AS3 を機械変換した C#（`*.g.cs`）と、その DLL | 入れない | 入れる（DLL） | 開発の側で作ってビルドする |
| `data/*.xml` | ゲームのデータ 19 個 | 入れる | 入れる | 置かなくてよい |

- **BGM:** 原作の SWF は BGM を鳴らさない。`bgm/` の mp3 を鳴らすのは意図差分（2026-12-01 ユーザー決定）。
- **生成物の DLL:** 配布の zip に入れる（2026-12-04 ユーザー決定）。
- **`data/*.xml`:** 原作者の著作物でなく、有志の Wiki のデータを元にした物（2026-12-04 ユーザー決定）。
- **抽出の道具:** `inishie.swf` の SHA256 が開発に使った物と違えば、何も書かずに止まる。配る DLL はその SWF の AS3 から作った物なので、別の版の画像・音と組み合わせない。作りは [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md) の「抽出の道具」。

## 開発する

生成物は原作の AS3 を機械変換した物なのでリポジトリに入れず、開発の PC で原作の AS3 から作る。そのため開発には、原作の AS3 を書き出す FFDec と、構文解析をする JDK が要る。開発は Windows だけ。

道具の構成・コマンド・検証の一式は [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md)、作業の規則は [`AGENTS.md`](AGENTS.md)。

### 道具

| 道具 | 版 | 使う所 |
|---|---|---|
| Git | — | クローン |
| Python（`py`） | 3.13 | 道具とテスト。追加のパッケージは要らない |
| JDK（`java`・`javac` を PATH に置く） | 25 | 生成: 原作の AS3 の構文解析（Royale の構文解析器のブリッジをコンパイルして動かす） |
| FFDec（JPEXS Free Flash Decompiler） | 21.0.5 | 生成: 原作の AS3 の書き出し |
| .NET SDK | 10.0.100 以上 | 全部のプロジェクト（対象は net10.0。ルートの `global.json` が SDK 10 を選ぶ） |
| Godot .NET 版 | 4.7.2-stable mono | GodotHost。`godot` の名前で呼べるようにする |
| rcodesign（apple-codesign） | 0.29.0 | 配布の zip を作るときだけ（「配布の zip を作る」） |

- 版は、クローンしたばかりの作業ツリーで「始め方」を最後まで通したときの物（2026-12-04）。Godot と .NET は、その後に 4.7.2 と 10 へ上げた。
- テストと Godot は、SDK 10 に含まれる 10.x のランタイムで動く。
- `godot` の名前で呼ぶには、例えば console 版の exe を呼ぶ `godot.cmd` を PATH に置く（`run.cmd` も `godot` を呼ぶ）。
- 初回はネットに繋ぐ。frontend が Maven Central から JAR を 7 個取って SHA256 で確かめ（`tools/As3Transpiler/frontend/dependencies.json`。キャッシュは `%TEMP%\opencode\as3-transpiler-poc`）、NuGet が nuget.org から Godot.NET.Sdk ほかを取る。
- 文字は原作のフォント（ＭＳ ゴシック）を Windows の `MS Gothic` で描く。無ければ Godot の既定のフォントで描く。

### 素材を置く

リポジトリのルートに `inishie.swf` と `Inishie-Dungeon OST.zip` を置き、ルートで次を実行する。開発では OST.zip も要る（テストが `bgm/` を読む）。

```bat
java -jar "C:\Program Files (x86)\FFDec\ffdec.jar" -export script ffdec_export\script inishie.swf
py -c "import pathlib; [p.write_bytes(p.read_bytes().replace(b'\r\n', b'\n')) for p in pathlib.Path('ffdec_export/script/scripts').rglob('*.as')]"
dotnet run --project tools/As3Transpiler/Extract -- --root . --no-wait
```

1. **FFDec の書き出し:** スクリプトだけを書き出す（形式は既定の AS）。FFDec の場所はインストール先に合わせる。
2. **AS3 の改行:** FFDec は AS3 を CRLF で書き出すので、LF に直す。進捗表（`docs/coverage/As3Transpiler.md`）は LF の AS3 から作ったので、LF なら `diagnose.py` の後に `git status` が空になり、書き出しが同じだと確かめられる。CRLF のままでも生成物は同じで、進捗表の原文マニフェストの指紋の 1 行だけが変わる。
3. **抽出の道具:** `assets/`（画像・SE）と `bgm/`（BGM）を書く。配布の zip の `extract`（Windows は `extract.exe`）と同じ物。

#### worktree での作業

素材は追跡しないので、`git worktree add` で作った worktree には無い。道具とテストは worktree のルートから読むので、worktree のルートに、main の作業ツリーの素材へのジャンクション（`ffdec_export`・`assets`・`bgm`）と、`inishie.swf` のハードリンクを置く（`data/` は追跡しているので要らない）。

置く（main の作業ツリーのルートから）:

```bat
cd .worktrees\<ブランチ名>
for %d in (ffdec_export assets bgm) do mklink /J %d ..\..\%d
mklink /H inishie.swf ..\..\inishie.swf
```

外す（worktree を消す前に。置くときと同じく main の作業ツリーのルートから）:

```bat
cd .worktrees\<ブランチ名>
for %d in (ffdec_export assets bgm) do rmdir %d
del inishie.swf
```

- ブランチ名に `/` があるときは、`..\..\` を深さに合わせる（例 `chore/x` は `..\..\..\%d`・`..\..\..\inishie.swf`）。
- worktree で抽出の道具を動かすと、ジャンクションの先（main の作業ツリーの `assets/`・`bgm/`）へ書く。
- ジャンクションの `rmdir` に `/s` を付けない（中身は main の作業ツリーの物）。
- ハードリンクの `del` は worktree のリンクだけを消す。main の作業ツリーで実行すると main の `inishie.swf` を消すので、先頭の `cd` を飛ばさない。

### 始め方（cmd）

1. 「道具」を入れる。
2. クローンし、「素材を置く」のコマンドを実行する。
3. 生成物を作り、GodotHost をビルドし、ヘッドレスで起動を確かめる。

   ```bat
   chcp 65001
   set PYTHONIOENCODING=utf-8
   py tools/As3Transpiler/diagnose.py
   dotnet build tools/As3Transpiler/GodotHost/As3Transpiler.GodotHost.csproj
   godot --headless --path tools/As3Transpiler/GodotHost -- --quit-at=300 --seed=1 --save-dir=%TEMP%\as3t-check
   ```

   ログに `[画面] F13 Main[TitleScreen]` と `[終了] … 捕まえられなかった AS3 の Error 0 件・止まり なし` が出れば、起動できている。
4. `run.cmd` で窓で起動する（「開発で遊ぶ」）。

### 開発で遊ぶ

ルートの起動のバッチを使う。どちらも GodotHost をビルドしてから窓で起動し、引数は GodotHost へ渡る（例 `run.cmd --seed=1`）。

| バッチ | 中身 |
|---|---|
| `run.cmd` | 保存は `%LOCALAPPDATA%\as3t-play\save`（毎回同じ）。起動ごとの場所 `%LOCALAPPDATA%\as3t-play\<日時>\` に、ログ `godot.log` と遊びの記録 `record\`（`--record`）を残す |
| `run-movie.cmd` | `run.cmd` に、Godot の Movie Maker の録画（画面と音。起動したときのフォルダの `movie-<日時>.avi`。30 fps・実時間）を足す |

遊びの記録の再生は [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md) の「Host のヘッドレスの実行」。

### 配布の zip を作る

利用者向けの配布物（`release/inishie-dungeon-<日付>-windows.zip`・`-linux.zip`・`-macos.zip`）を、リポジトリのルートで 1 回で作る。

```bat
py tools/As3Transpiler/release.py --rcodesign C:\tools\rcodesign\rcodesign.exe
```

要る物（無ければ道具が案内して止まる）:

- 「道具」の全部と、「素材を置く」の素材（生成に使う）。
- **rcodesign:** GitHub の indygreg/apple-platform-rs のリリースの `apple-codesign-0.29.0-x86_64-pc-windows-msvc.zip` を展開して置き（例 `C:\tools\rcodesign\rcodesign.exe`）、`--rcodesign` で指定する（PATH に置けば要らない）。macOS の `.app` の署名し直しに使う（Godot 4.7.2 の署名の不具合の回避。Godot が直るまで）。
- **Godot 4.7.2 .NET 版の export テンプレート:** `%APPDATA%\Godot\export_templates\4.7.2.stable.mono` の `windows_release_x86_64.exe`・`linux_release.x86_64`・`macos.zip`。Godot のエディターの「エディター → エクスポートテンプレートを管理」で入れる。
- macOS の `extract` の ad-hoc の署名は、.NET SDK 10 が Windows で付ける。
- exe のアイコンと製品名は、Godot 4.7.2 が書き出しのときに自分で書き込む（rcedit ほかの道具は要らない）。

道具の流れ:

1. 生成する（`diagnose.py`）。
2. OS ごとに `extract` を publish する。
3. GodotHost を .NET のランタイムごと書き出す。macOS は `.app` を rcodesign で署名し直す。
4. `data/*.xml`・`README.txt`・`LICENSE`・`licenses/` を足して zip にする（Linux・macOS の実行ファイルは Unix の権限 755）。
5. 中身の一覧（`release/inishie-dungeon-<日付>-<OS>.txt`）を書き、原作の素材が無いことを確かめる。

作りは [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md) の「配布の zip」。

## 構成と文書

| 場所 | 中身 |
|---|---|
| `tools/As3Transpiler/` | 生成器・Runtime・Host（純粋 .NET）・GodotHost（Godot）・抽出の道具・配布の zip の道具・Probe・テスト。構成とコマンドは [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md) |
| `data/` | ゲームのデータ（`inishie*.xml` の 19 個。「素材の扱い」） |
| `docs/superpowers/` | 計画・設計。状態は [`docs/superpowers/DOCUMENT_STATUS.md`](docs/superpowers/DOCUMENT_STATUS.md) |
| `docs/coverage/` | 生成の進捗表 [`docs/coverage/As3Transpiler.md`](docs/coverage/As3Transpiler.md) |
| `run.cmd`・`run-movie.cmd` | 開発で遊ぶときの起動のバッチ（「開発で遊ぶ」） |
| `LICENSE` | このリポジトリのライセンス（「ライセンス」） |
| `AGENTS.md` | 作業の規則 |
| `global.json` | .NET SDK 10 を選ぶ |

## ライセンス

- このリポジトリの作者が書いた物のライセンスは [PolyForm Noncommercial License 1.0.0](LICENSE)（Required Notice: Copyright (c) 2026 Masato Takano）。非商用の目的に限って、使う・変える・配ることができる（収益を得る目的には使えない）。オープンソースのライセンスではない。
- 及ぶのは、このリポジトリの作者が書いた物だけ。原作に由来する物（原作の AS3 から作った生成物〔`tools/As3Transpiler/Generated/MTrandom.g.cs`、開発の PC で作る `*.g.cs`、配布の zip の生成物の DLL〕、`tools/As3Transpiler/source-fixes.txt` と文書の原作の文の引用ほか）の権利は、原作者のまま（「素材の扱い」）。
- 原作『イニシエダンジョン』の作者には、別の許可で商用の利用も許す。
- Ruffle から写した表（`tools/As3Transpiler/Runtime/BitmapData.cs` の `FlashPremulFactor`）は MIT のまま。表記は [`tools/As3Transpiler/Runtime/Ruffle-LICENSE.txt`](tools/As3Transpiler/Runtime/Ruffle-LICENSE.txt)（配布の zip では `licenses/Ruffle-LICENSE.txt`）。
- プルリクエストは受け付けない。

## 来歴

手書きの移植版のリポジトリ（`inishie-dungeon-godot-cs`）の `tools/As3Transpiler/` で作り、2026-12-02 に分けた。分ける前の履歴は、元のリポジトリのブランチ `feature/as3-transpiler-complete`（`ace35f9ba`）にある。
