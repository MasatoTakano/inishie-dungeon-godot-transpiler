# inishie-dungeon-godot-transpiler

Flash ゲーム「イニシエダンジョン」の原作 AS3 を C# へ機械変換するトランスコンパイラと、その生成物を動かすホスト。生成物は Godot 4.6.3 .NET のホスト（GodotHost）で、タイトル → 新規開始 → B1F → 街で PC を動かし NPC と話す所まで動く（2026-12-02 に実機で確認）。

- 道具の構成・コマンド・規則: [`tools/As3Transpiler/README.md`](tools/As3Transpiler/README.md)
- 作業の規則: [`AGENTS.md`](AGENTS.md)
- 計画・設計の状態: [`docs/superpowers/DOCUMENT_STATUS.md`](docs/superpowers/DOCUMENT_STATUS.md)
- 進捗表: [`docs/coverage/As3Transpiler.md`](docs/coverage/As3Transpiler.md)

## 構成

| 場所 | 中身 |
|---|---|
| `tools/As3Transpiler/` | 生成器・Runtime・Host（純粋 .NET）・GodotHost（Godot）・Probe・テスト |
| `tools/*Sound*` | SWF から SE を作り直す道具 |

## 道具

Windows で使う。版は、クローンしたばかりの作業ツリーで「始め方」を最後まで通したときの物（2026-12-04）。

| 道具 | 版 | 使う所 |
|---|---|---|
| Git | — | クローン・`prepare_assets.py`（worktree から main の作業ツリーを探す） |
| Python（`py`） | 3.13 | 道具とテスト。追加のパッケージは要らない |
| JDK（`java`・`javac` を PATH に置く） | 25 | frontend（Royale の構文解析器のブリッジをコンパイルして動かす） |
| .NET SDK 9 と .NET 8 のランタイム | SDK 9.0・ランタイム 8.0 | 全プロジェクトの対象は net8.0。テストと Godot は 8.x のランタイムで動くので、SDK 9 だけでは動かない |
| Godot 4.6.3 の .NET 版 | 4.6.3-stable mono | GodotHost。`godot` の名前で呼べるようにする（例: console 版の exe を呼ぶ `godot.cmd` を PATH に置く。`run.cmd` も `godot` を呼ぶ） |
| PowerShell 7（`pwsh`） | — | SE を作る 1 段目 |
| FFDec（JPEXS Free Flash Decompiler） | 21.0.5 | 原作の素材の書き出し |

- 初回はネットに繋ぐ。frontend が Maven Central から JAR を 7 個取って SHA256 で確かめ（`tools/As3Transpiler/frontend/dependencies.json`。キャッシュは `%TEMP%\opencode\as3-transpiler-poc`）、NuGet が nuget.org から Godot.NET.Sdk ほかを取る。
- 文字は原作のフォント（ＭＳ ゴシック）を Windows の `MS Gothic` で描く。無ければ Godot の既定のフォントで描く。

## 原作の素材（リポジトリに入れない）

原作の AS3・画像・データ・BGM・SWF・SE は原作の著作物なので、このリポジトリには入れない（`.gitignore`）。利用者が自分の持つ原作の配布物から取り出して、次の場所に置く。道具とテストは、この場所から読む。

| 場所 | 中身 | 取り出し方 |
|---|---|---|
| `inishie.swf` | 原作の SWF | 原作の配布物から写す |
| `data/` | 原作のデータ（`inishie*.xml` の 19 個） | 原作の配布物から写す |
| `bgm/` | 原作の BGM（`audiostock_*.mp3` の 31 個） | 原作の配布物から写す |
| `ffdec_export/script/scripts/` | 原作の AS3（1,035 ファイル） | FFDec で `inishie.swf` のスクリプトを書き出す |
| `ffdec_export/assets/images/`・`sounds/` | 原作の画像（PNG 66 枚）・音（178 個） | FFDec で `inishie.swf` の画像・音を書き出す |
| `audio/se/` | 原作の SE（`Snd0`〜`Snd175` の wav・mp3） | `ffdec_export/assets/sounds` と `inishie.swf` から 2 段の道具で作る |

`inishie.swf`・`data/`・`bgm/` を置いてから、リポジトリのルートで次を実行する。

```bat
java -jar "C:\Program Files (x86)\FFDec\ffdec.jar" -export script ffdec_export\script inishie.swf
java -jar "C:\Program Files (x86)\FFDec\ffdec.jar" -export image,sound ffdec_export\assets inishie.swf
py -c "import pathlib; [p.write_bytes(p.read_bytes().replace(b'\r\n', b'\n')) for p in pathlib.Path('ffdec_export/script/scripts').rglob('*.as')]"
pwsh tools/RenameSoundAssets.ps1
py tools/FixSoundAssetFormat.py
```

- **FFDec の書き出し:** 形式は既定のまま（スクリプトは AS、画像は PNG/JPEG、音は MP3/WAV/FLV）。FFDec の場所はインストール先に合わせる。
- **AS3 の改行:** FFDec は AS3 を CRLF で書き出す。3 行目で LF に直す。進捗表（`docs/coverage/As3Transpiler.md`）は LF の AS3 から作ったので、LF なら `diagnose.py` の後に `git status` が空になり、書き出しが同じだと確かめられる。CRLF のままでも生成物は同じで、進捗表の原文マニフェストの指紋の 1 行だけが変わる。
- **SE:** 2 段とも要る（`AGENTS.md`「原作の素材」）。`RenameSoundAssets.ps1` が `ffdec_export/assets/sounds` の `<ID>_Snd<N>` を `audio/se/Snd<N>` へ写し（あれば写さない）、`FixSoundAssetFormat.py` が、FFDec の壊れた 8bit の WAV を `inishie.swf` から作り直して上書きする。

**worktree での作業:** 素材は追跡しないので、`git worktree add` で作った worktree には無い。道具とテストは worktree のルートから読むので、worktree のルートに main の作業ツリーの素材へのジャンクションを置く（`audio/se` は `prepare_assets.py` が main の作業ツリーから読む）。worktree を消す前に、ジャンクションを `rmdir`（`/s` を付けない）で外す（中身は main の作業ツリーの物）。

```bat
cd .worktrees\<ブランチ名>
for %d in (ffdec_export data bgm) do mklink /J %d ..\..\%d
```

ブランチ名に `/` があるときは、`..\..\` を深さに合わせる（例 `chore/x` は `..\..\..\%d`）。

## 始め方（Windows・cmd）

1. 上の「道具」を入れる。
2. クローンし、上の「原作の素材」を置く。
3. 生成物を作り、GodotHost を準備する。最後の行は起動の確かめで、ログに `[画面] F13 Main[TitleScreen]` と `[終了] … 捕まえられなかった AS3 の Error 0 件・止まり なし` が出る。

```bat
chcp 65001
set PYTHONIOENCODING=utf-8
py tools/As3Transpiler/diagnose.py
py tools/As3Transpiler/GodotHost/prepare_assets.py
godot --headless --path tools/As3Transpiler/GodotHost --import
dotnet build tools/As3Transpiler/GodotHost/As3Transpiler.GodotHost.csproj
godot --headless --path tools/As3Transpiler/GodotHost -- --quit-at=300 --seed=1 --save-dir=%TEMP%\as3t-check
```

4. `run.cmd` で窓で起動する。

遊ぶときは、ルートの起動のバッチを使う（GodotHost をビルドしてから窓で起動する。引数は GodotHost へ渡る。例 `run.cmd --seed=1`）。

| バッチ | 中身 |
|---|---|
| `run.cmd` | 保存は `%LOCALAPPDATA%\as3t-play\save`（毎回同じ）。起動ごとの場所 `%LOCALAPPDATA%\as3t-play\<日時>\` に、ログ `godot.log` と遊びの記録 `record\`（`--record`。再生は `tools/As3Transpiler/README.md`）を残す |
| `run-movie.cmd` | `run.cmd` に、Godot の Movie Maker の録画（画面と音。起動したときのフォルダの `movie-<日時>.avi`。30 fps・実時間）を足す |

## 来歴

手書きの移植版のリポジトリ（`inishie-dungeon-godot-cs`）の `tools/As3Transpiler/` で作り、2026-12-02 に分けた。分ける前の履歴は、元のリポジトリのブランチ `feature/as3-transpiler-complete`（`ace35f9ba`）にある。
