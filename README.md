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

## 原作の素材（リポジトリに入れない）

原作の AS3・画像・データ・BGM・SWF・SE は原作の著作物なので、このリポジトリには入れない（`.gitignore`）。利用者が自分の持つ原作の配布物から取り出して、次の場所に置く。道具とテストは、この場所から読む。

| 場所 | 中身 | 取り出し方 |
|---|---|---|
| `inishie.swf` | 原作の SWF | 原作の配布物から写す |
| `data/` | 原作のデータ（`inishie*.xml`） | 原作の配布物から写す |
| `bgm/` | 原作の BGM（mp3） | 原作の配布物から写す |
| `ffdec_export/script/scripts/` | 原作の AS3 | FFDec で `inishie.swf` のスクリプトをエクスポートする |
| `ffdec_export/assets/images/`・`sounds/` | 原作の画像・音 | FFDec で `inishie.swf` の画像・音をエクスポートする |
| `audio/se/` | 原作の SE（wav・mp3） | `ffdec_export/assets/sounds` から `AGENTS.md`「原作の素材」の 2 段の道具で作る |

**worktree での作業:** 素材は追跡しないので、`git worktree add` で作った worktree には無い。道具とテストは worktree のルートから読むので、worktree のルートに main の作業ツリーの素材へのジャンクションを置く（`audio/se` は `prepare_assets.py` が main の作業ツリーから読む）。worktree を消す前に、ジャンクションを `rmdir`（`/s` を付けない）で外す（中身は main の作業ツリーの物）。

```bat
cd .worktrees\<ブランチ名>
for %d in (ffdec_export data bgm) do mklink /J %d ..\..\%d
```

ブランチ名に `/` があるときは、`..\..\` を深さに合わせる（例 `chore/x` は `..\..\..\%d`）。

## 始め方（Windows・cmd）

1. 上の「原作の素材」を置く。
2. 生成物を作り、GodotHost を準備して起動する。

```bat
py tools/As3Transpiler/diagnose.py
py tools/As3Transpiler/GodotHost/prepare_assets.py
godot --headless --path tools/As3Transpiler/GodotHost --import
dotnet build tools/As3Transpiler/GodotHost/As3Transpiler.GodotHost.csproj
godot --path tools/As3Transpiler/GodotHost -- --save-dir=%TEMP%\as3t-save --seed=1
```

遊ぶときは、ルートの起動のバッチを使う（GodotHost をビルドしてから窓で起動する。引数は GodotHost へ渡る。例 `run.cmd --seed=1`）。

| バッチ | 中身 |
|---|---|
| `run.cmd` | 保存は `%LOCALAPPDATA%\as3t-play\save`（毎回同じ）。起動ごとの場所 `%LOCALAPPDATA%\as3t-play\<日時>\` に、ログ `godot.log` と遊びの記録 `record\`（`--record`。再生は `tools/As3Transpiler/README.md`）を残す |
| `run-movie.cmd` | `run.cmd` に、Godot の Movie Maker の録画（画面と音。起動したときのフォルダの `movie-<日時>.avi`。30 fps・実時間）を足す |

## 来歴

手書きの移植版のリポジトリ（`inishie-dungeon-godot-cs`）の `tools/As3Transpiler/` で作り、2026-12-02 に分けた。分ける前の履歴は、元のリポジトリのブランチ `feature/as3-transpiler-complete`（`ace35f9ba`）にある。
