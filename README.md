# inishie-dungeon-godot-transpiler

Flash ゲーム「イニシエダンジョン」の原作 AS3 を C# へ機械変換するトランスコンパイラと、その生成物を動かすホスト。生成物は Godot 4.6.3 .NET のホスト（GodotHost）で、タイトル → 新規開始 → B1F → 街で PC を動かし NPC と話す所まで動く（2026-12-02 に実機で確認）。

- 道具の構成・コマンド・規則: [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md)
- 作業の規則: [`AGENTS.md`](AGENTS.md)
- 計画・設計の状態: [`docs/superpowers/DOCUMENT_STATUS.md`](docs/superpowers/DOCUMENT_STATUS.md)
- 進捗表: [`docs/coverage/As3Transpiler.md`](docs/coverage/As3Transpiler.md)

## 構成

| 場所 | 中身 |
|---|---|
| `tools/As3Transpiler/` | 生成器・Runtime・Host（純粋 .NET）・GodotHost（Godot）・抽出の道具・Probe・テスト |
| `data/` | ゲームのデータ（`inishie*.xml` の 19 個。追跡する: 「原作の素材」の注） |

## 道具

Windows で使う。版は、クローンしたばかりの作業ツリーで「始め方」を最後まで通したときの物（2026-12-04）。

| 道具 | 版 | 使う所 |
|---|---|---|
| Git | — | クローン |
| Python（`py`） | 3.13 | 道具とテスト。追加のパッケージは要らない |
| JDK（`java`・`javac` を PATH に置く） | 25 | frontend（Royale の構文解析器のブリッジをコンパイルして動かす） |
| .NET SDK 9 と .NET 8 のランタイム | SDK 9.0・ランタイム 8.0 | 全プロジェクトの対象は net8.0。テストと Godot は 8.x のランタイムで動くので、SDK 9 だけでは動かない |
| Godot 4.6.3 の .NET 版 | 4.6.3-stable mono | GodotHost。`godot` の名前で呼べるようにする（例: console 版の exe を呼ぶ `godot.cmd` を PATH に置く。`run.cmd` も `godot` を呼ぶ） |
| FFDec（JPEXS Free Flash Decompiler） | 21.0.5 | 原作の AS3 の書き出し |

- FFDec と JDK は、開発で原作の AS3 を書き出して構文解析する（生成物を作る）ときだけに使う。画像・SE・BGM は抽出の道具（C#）が取り出す。
- 初回はネットに繋ぐ。frontend が Maven Central から JAR を 7 個取って SHA256 で確かめ（`tools/As3Transpiler/frontend/dependencies.json`。キャッシュは `%TEMP%\opencode\as3-transpiler-poc`）、NuGet が nuget.org から Godot.NET.Sdk ほかを取る。
- 文字は原作のフォント（ＭＳ ゴシック）を Windows の `MS Gothic` で描く。無ければ Godot の既定のフォントで描く。

## 原作の素材（リポジトリに入れない）

原作の AS3・画像・BGM・SWF・SE は原作の著作物なので、このリポジトリには入れない（`.gitignore`）。利用者が自分の持つ原作の SWF（と、別に手に入れる OST.zip）をリポジトリのルートに置き、そこから取り出す。道具とテストは、この場所から読む。

| 場所 | 中身 | 置き方 |
|---|---|---|
| `inishie.swf` | 原作の SWF | 原作の配布物から写す |
| `Inishie-Dungeon OST.zip` | BGM（任意。ゲームは無くても動き、BGM が鳴らないだけ。テストは `bgm/` を読むので、開発では要る） | 別に手に入れて写す |
| `ffdec_export/script/scripts/` | 原作の AS3（1,035 ファイル。生成にだけ使う。開発だけ） | FFDec で `inishie.swf` のスクリプトを書き出す |

画像（`assets/images/` の PNG 66 枚）・SE（`assets/sounds/` の `Snd0`〜`Snd175` の wav・mp3 176 個）・BGM（`bgm/` の `audiostock_*.mp3` 31 個）は、抽出の道具が `inishie.swf` と OST.zip から書く。`inishie.swf`（と `Inishie-Dungeon OST.zip`）を置いてから、リポジトリのルートで次を実行する。

```bat
java -jar "C:\Program Files (x86)\FFDec\ffdec.jar" -export script ffdec_export\script inishie.swf
py -c "import pathlib; [p.write_bytes(p.read_bytes().replace(b'\r\n', b'\n')) for p in pathlib.Path('ffdec_export/script/scripts').rglob('*.as')]"
dotnet run --project tools/As3Transpiler/Extract -- --root . --no-wait
```

- **FFDec の書き出し:** スクリプトだけ（形式は既定の AS）。FFDec の場所はインストール先に合わせる。
- **AS3 の改行:** FFDec は AS3 を CRLF で書き出す。2 行目で LF に直す。進捗表（`docs/coverage/As3Transpiler.md`）は LF の AS3 から作ったので、LF なら `diagnose.py` の後に `git status` が空になり、書き出しが同じだと確かめられる。CRLF のままでも生成物は同じで、進捗表の原文マニフェストの指紋の 1 行だけが変わる。
- **抽出の道具（3 行目）:** `inishie.swf` の SHA256 が開発に使った物と違えば、何も書かずに止まる。OST.zip が無ければ「BGM なしで動く」と出して BGM を飛ばす。作りは [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md)「抽出の道具」。
- **データ:** `data/*.xml` は git で追跡する（原作者の著作物でなく、有志の Wiki のデータを元にした物。決定 R4・2026-12-04 ユーザー）。置かなくてよい。

**worktree での作業:** 原作の素材は追跡しないので、`git worktree add` で作った worktree には無い。道具とテストは worktree のルートから読むので、worktree のルートに main の作業ツリーの素材へのジャンクション（`ffdec_export`・`assets`・`bgm`）と、`inishie.swf` のハードリンクを置く（`data/` は追跡しているので要らない）。worktree で抽出の道具を動かすと、ジャンクションの先（main の作業ツリーの `assets/`・`bgm/`）へ書く。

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

## 始め方（Windows・cmd）

1. 上の「道具」を入れる。
2. クローンし、上の「原作の素材」を置いて、書き出しと抽出のコマンドを実行する。
3. 生成物を作り、GodotHost をビルドする。最後の行は起動の確かめで、ログに `[画面] F13 Main[TitleScreen]` と `[終了] … 捕まえられなかった AS3 の Error 0 件・止まり なし` が出る。

```bat
chcp 65001
set PYTHONIOENCODING=utf-8
py tools/As3Transpiler/diagnose.py
dotnet build tools/As3Transpiler/GodotHost/As3Transpiler.GodotHost.csproj
godot --headless --path tools/As3Transpiler/GodotHost -- --quit-at=300 --seed=1 --save-dir=%TEMP%\as3t-check
```

4. `run.cmd` で窓で起動する。

遊ぶときは、ルートの起動のバッチを使う（GodotHost をビルドしてから窓で起動する。引数は GodotHost へ渡る。例 `run.cmd --seed=1`）。

| バッチ | 中身 |
|---|---|
| `run.cmd` | 保存は `%LOCALAPPDATA%\as3t-play\save`（毎回同じ）。起動ごとの場所 `%LOCALAPPDATA%\as3t-play\<日時>\` に、ログ `godot.log` と遊びの記録 `record\`（`--record`。再生は `tools/As3Transpiler/README.md`）を残す |
| `run-movie.cmd` | `run.cmd` に、Godot の Movie Maker の録画（画面と音。起動したときのフォルダの `movie-<日時>.avi`。30 fps・実時間）を足す |

## 配布の zip を作る（開発の側）

利用者向けの配布物（`release/inishie-dungeon-<日付>.zip`。原作の素材は入らない。利用者の手順は zip の中の `README.txt`。原本は `tools/As3Transpiler/release-README.txt`）を、リポジトリのルートで作る。

```bat
py tools/As3Transpiler/release.py
```

- 要る物: 上の「道具」と「原作の素材」（生成に使う）と、Godot 4.6.3 .NET 版の export テンプレート（`%APPDATA%\Godot\export_templates\4.6.3.stable.mono`。Godot のエディターの「エディター → エクスポートテンプレートを管理」で入れる。無ければ道具が案内して止まる）。
- 生成 → `extract.exe` の publish → GodotHost の書き出し（`InishieDungeon.exe`）→ `data/*.xml`・`README.txt`・`licenses/` を足して zip にし、中身の一覧（`release/inishie-dungeon-<日付>.txt`）を書いて原作の素材が無いことを確かめる。作りは [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md)「配布の zip」。

## 来歴

手書きの移植版のリポジトリ（`inishie-dungeon-godot-cs`）の `tools/As3Transpiler/` で作り、2026-12-02 に分けた。分ける前の履歴は、元のリポジトリのブランチ `feature/as3-transpiler-complete`（`ace35f9ba`）にある。
