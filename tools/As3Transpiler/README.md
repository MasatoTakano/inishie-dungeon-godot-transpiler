# AS3 機械変換（`tools/As3Transpiler`）

原作 AS3（`ffdec_export/script/scripts/`）を、構文解析（frontend）→ AST JSON → C# の生成（生成器）で `*.g.cs` へ変換し、互換ランタイム（Runtime）と一緒にコンパイルする道具。動的型は A2（動的オブジェクトモデル）: `*` は動的な値のまま残し、実行時に名前でメンバーを解決する。

- 目標は、生成物を Godot（GodotHost）で動かして原作のゲームを最後まで再現すること。手書きの C# 移植版は別のリポジトリ（`inishie-dungeon-godot-cs`）。
- 設計は [AS3機械変換の完成・設計](../../docs/superpowers/specs/2026-11-30-as3-transpiler-completion-design.md)（以下「設計」）、段1の実行と記録は [段1の plan](../../docs/superpowers/plans/2026-11-30-as3-transpiler-stage1.md)、現在の数値は [進捗表](../../docs/coverage/As3Transpiler.md)。
- 段1（全ファイルの生成とコンパイル）まで終わっている。原作の全クラス（Logic 766・AccessClass 1・資産 246）を手編集 0 で生成し、Runtime と一緒に 1 回のビルドでエラー 0。**生成成立・コンパイル成立は、原作との意味の一致を示さない**（実行時の検証は段2。「限界」）。続く [Godot での起動の plan](../../docs/superpowers/plans/2026-12-01-as3-transpiler-godot-launch.md)（G3: タイトル → 新規開始 → B1F → 街で PC を動かし NPC と話す所まで）も終わった（2026-12-02 に実機で確認）。G3 の経路はヘッドレスの台本 `Host/Run/scripts/g3-town.txt` で回せる（「Host のヘッドレスの実行」）。
- この README は今の作りだけを書く。試作（2026-10-05〜10-07）からの経緯は git の履歴と、Historical の plan・設計にある。

## 構成

```
原作 AS3 ──frontend（Royale）──▶ AST JSON ──生成器（Translation/）──▶ <クラス名>.g.cs
                                                                 │
                        Runtime（値モデル・動的な解決・コレクション・Flash API）◀─┘
```

| 場所 | 内容 |
|---|---|
| `frontend/` | Apache Royale Compiler 0.9.12 の構文解析器を呼ぶ Java ブリッジ（`RoyaleAstBridge.java`）と駆動（`frontend.py`）。依存の正本は `dependencies.json`。テストは `test_frontend.py` |
| `Translation/` | 生成器。`Translator.cs`（入口とクラス）・`Declarations.cs`（宣言表）・`Emitter.Statements.cs`・`Emitter.Expressions.cs`・`RuntimeApi.cs`（Runtime の反射）・`TypeRef.cs`・`ScriptGlobals.cs`（宣言のない裸の名前の一覧）・`Diagnostics.cs`・`SourceFile.cs`・`Classification.cs`・`AstNode.cs` |
| `Cli.cs`・`Program.cs`・`As3Transpiler.csproj` | 生成器の CLI（`generate-set`・`diagnose`・`stubs`） |
| `Runtime/` | 互換ランタイム（純粋 .NET。`As3Transpiler.Runtime.csproj`）。`Core/` は値モデル（`AsUndefined`・`AsObject`・`AsClass`・`AsFunction`）・`AsOps`（変換・演算子・動的な解決・スクリプトのグローバル・E4X のフィルター・`@名前`・等価と for-in〔`AsOps.E4X.cs`〕）・`AsArray`・`AsVector<T>`・`AsError` と派生・属性。直下は Flash API と組込み（`Display.cs`・`Events.cs`・`BitmapData.cs`・`Geometry.cs`・`ByteArray.cs`・`RegExp.cs`・`Text.cs`・`Focus.cs`・`Sound.cs`・`Net.cs`・`Save.cs`・`System.cs`・`Date.cs`・`Xml.cs`・`AsString.cs`・`AsNumber.cs`・`AsGlobal.cs`・`AvmRandom.cs`・`Mouse.cs`・`FlashEnvironment.cs`・`FlashRecord.cs`・`Twips.cs`）と駆動（`Timeline.cs`・`FrameLifecycle.cs`・`LoaderInfo.cs`）。構成によらず最適化してビルドする（Godot は Debug の構成の DLL を読み、最適化なしだと約 10 倍遅く 30Hz の予算を超える。生成物は止まった所の原作の位置のために最適化しない） |
| `script-globals.txt` | 宣言のない裸の名前の確認済みの一覧（生成器の入力。原作の全ソースと対） |
| `source-fixes.txt`・`source_fixes.py` | 入力の差分の一覧（FFDec の文を原作の命令に直す `fix` と、ユーザーが決めた意図差分 `intent`）と、それを解析の前の AS3 の写しへ当てる道具（「入力の差分の一覧」） |
| `diagnose.py`・`GeneratedAll/` | 全ソースの生成・1 回のビルド・進捗表。全ファイルの生成物の置き場（`*.g.cs` と `outside-closure.txt` は git で追跡しない。追跡するのは csproj と `.gitignore`） |
| `regenerate.py`・`Generated/` | 追跡生成物 `MTrandom.g.cs` と、fresh 再生成との一致の確認 |
| `usage_survey.py` | 原作の使用の集計（Flash・組込みの型とメンバー、NodeID ほか）。出力は `docs/superpowers/references/2026-11-30-as3-usage-survey.md`・`.json` |
| `Host/` | Flash Player の役（純粋 .NET。`As3Transpiler.Host.csproj`。Runtime だけを参照する）: 文書クラスの割当て・フレームの進行・入力・非同期の完了・SWF のタイムラインの値（`SwfTimeline.cs`）・ファイルの口（資産・データ・保存・音〔`Audio.cs`: 音の値 `HostSound`・`./bgm/` の mp3 の解決と長さ・ヘッドレスの `RecordingAudio`。埋込みの音の長さは SWF の DefineSound の表 `SwfSounds.cs`〕）・ヘッドレスの台本（`Headless.cs`）・表示の補間（`DisplayInterpolation.cs`。描画の記録の口で中間の絵を描き直す。前と今の手順の突き合わせは `InterpolationMatching.cs`）・マップの表示範囲の段の式（`ViewRange.cs`。段ごとの見える大きさ・窓の倍率で選べる段・表示の左上・マップ用のマウス・段のキーの番号。[plan「マップの表示範囲を広げる（F9）」](../../docs/superpowers/plans/2026-12-03-wide-map-view.md) §1.2）。`Host/Run/` は全ファイルの生成物の `Main` を回すコマンド（[Godot での起動の plan](../../docs/superpowers/plans/2026-12-01-as3-transpiler-godot-launch.md) §3 の契約）。Runtime と同じく構成によらず最適化してビルドする（最適化なしだと、表示の補間の突き合わせがエフェクトの多い場面で 1 Tick 100 ms を超える。B30 plan Task 1） |
| `Probe/` | 共通検証ホスト（原作3クラス Effect・CloseButton・WindowBase の生成物の意味の回帰。純粋 .NET） |
| `GodotHost/` | 全ファイルの生成物の `Main` を Godot 4.7.2 .NET で動かすホスト（「GodotHost（Godot）」） |
| `Extract/` | 抽出の道具（`As3Transpiler.Extract.csproj`。出力の exe は `extract`。純粋 .NET で、Runtime・Host に依らず反射を使わない）: `inishie.swf` から画像・SE を、OST.zip から BGM を取り出す。SWF の読込みは `Swf.cs`、PNG の書き出しは `PngWriter.cs`（「抽出の道具」） |
| `release.py`・`release_licenses.gd`・`release-README.txt` | 配布の zip を作る道具（「配布の zip」）・Godot のライセンスの表記を書くスクリプト・利用者向けの `README.txt` の原本 |
| `tests/` | xUnit（`As3Transpiler.Tests.csproj`）と Python のテスト（`test_diagnose.py`・`test_regenerate.py`・`test_source_fixes.py`・`test_release.py`）。`tests/diagnose/` は `diagnose.py` の小コーパスと期待ファイル |

## 環境

Windows、OpenJDK / javac 25、Python 3.13、.NET SDK 11（対象 net11.0。リポジトリのルートの `global.json` が SDK 11 を選ぶ）。Python の追加パッケージ・Maven は不要。Godot（4.7.2 .NET）は GodotHost の起動にだけ要る。道具の一覧と素材の置き方は、リポジトリのルートの `README.md`（「素材の扱い」と「開発」の「必要なツールの導入」・「必要なファイルの配置」）。コマンドはリポジトリ（worktree）のルートで実行する。

```powershell
$env:PYTHONIOENCODING = 'utf-8'
$env:PYTHONDONTWRITEBYTECODE = '1'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
```

frontend のキャッシュ（取得した JAR・コンパイルしたブリッジ・一時の出力）の既定は `%TEMP%\opencode\as3-transpiler-poc`。`--cache` か環境変数 `AS3_FRONTEND_CACHE` で変えられる。テストの一時入力は `%TEMP%\opencode` に置く（無ければテストが作る）。

## コマンド

### 検証の一式（各 1 回。反復しない）

```powershell
dotnet test tools/As3Transpiler/tests/As3Transpiler.Tests.csproj   # 生成器・Runtime・Host・Probe・抽出の道具・GodotHost の Godot に依らない部分
py tools/As3Transpiler/frontend/test_frontend.py                   # frontend
py tools/As3Transpiler/tests/test_diagnose.py                      # diagnose.py（小コーパス）
py tools/As3Transpiler/tests/test_regenerate.py                    # regenerate.py
py tools/As3Transpiler/tests/test_source_fixes.py                  # 入力の差分の一覧と当てる道具
py tools/As3Transpiler/tests/test_release.py                       # 配布の zip の中身の確かめ（原作の素材が無いこと・権限・macOS の署名）
py tools/As3Transpiler/regenerate.py check                         # 追跡生成物と fresh 再生成の一致
py tools/As3Transpiler/diagnose.py                                 # 全ソースの生成・ビルド・進捗表
```

### frontend（`frontend/frontend.py`）

```powershell
py tools/As3Transpiler/frontend/frontend.py prepare                                  # 依存の取得・検証とブリッジのコンパイル
py tools/As3Transpiler/frontend/frontend.py parse <AS3 ファイル> --output <AST JSON>   # 1 ファイル
py tools/As3Transpiler/frontend/frontend.py survey <入力ディレクトリ> --output <出力>   # 全ファイル（1 回の JVM の起動）
py tools/As3Transpiler/frontend/frontend.py summarize <survey の出力>                 # 保存済み AST の再集計（再解析しない）
```

- 依存の座標・取得 URL・SHA256 の正本は `frontend/dependencies.json`。全 JAR を毎回 SHA256 で検証し、不一致は終了する。Java クラスのキャッシュのキーは、ブリッジのソースと依存マニフェストの SHA256。
- `parse` は診断なしで終了 0、診断ありで 1。`survey`・`summarize` は失敗ファイルがあれば 1。欠落・空の入力、依存の取得・検証・コンパイル・JVM の失敗は非ゼロで止まる。失敗のとき、過去の出力を成功として使わない。
- `survey` の出力: `ast/<相対パス>.json`（ファイルごとの AST・原文の指紋・全診断）、`source-manifest.json`（全入力の相対パス・SHA256・バイト数・行数）、`survey.json`（成否・診断・NodeID の頻度・入力と依存の指紋）。
- 解析の範囲: `ASParser.parseFile` を `CALCULATE_OFFSETS` だけで使う。プロジェクト・SWC・playerglobal・外部定義の読込み、意味検査、式の型解決はしない（`typeResolution = declarations-only`）。include と条件付きコンパイルは無効（原作に該当の記述は無い）。

### 生成器の CLI（`dotnet run --project tools/As3Transpiler -- <コマンド>`）

```
generate-set [--script-globals <一覧>] --output-dir <既存の出力ディレクトリ> <AST JSON> [<AST JSON> ...]
diagnose     [--script-globals <一覧>] --output <結果JSON> --code-dir <既存の出力ディレクトリ> <ASTディレクトリ>
stubs        --output <結果JSON>
```

- **`generate-set`:** 渡した AST の全体から宣言表を 1 つ作り、1 AS3 ファイル → 1 `<クラス名>.g.cs` を書く。診断が 1 件でもあれば、全診断を原文の位置順（source → 行 → 列）に表示して何も書かない。書込みは一時ファイル `<出力名>.tmp` を経る。
- **`diagnose`:** AST ディレクトリ（frontend の `survey` の `ast/`）の全 AST を 1 つの宣言表で診断し、結果 JSON（下）を書き、生成に成功したファイルの C# を `--code-dir` へ書く。診断があっても、結果を書ければ終了 0。
- **`stubs`:** Runtime のアセンブリを反射で読み、未実装の印の一覧を JSON（`schemaVersion = 2`。`stubs` = 完全な印・`partialStubs` = 部分の印）へ書く。
- **`--script-globals <一覧>`:** コマンドの直後に置く任意の引数。宣言のない裸の名前の確認済みの一覧（「宣言のない裸の名前の一覧」）。渡さなければ一覧は空で、宣言のない裸の名前は診断になる。
- 終了コード: 成功 0、未対応の入力（診断）・入力の誤り・入出力の失敗 1、引数の誤り 2。

`diagnose` の結果（`schemaVersion = 2`）は `files` の配列で、source の序数順。ファイルごとの項目:

| 項目 | 内容 |
|---|---|
| `source`・`classification`・`lines` | 入力ルートからの相対パス、分類（`Logic`・`Asset`・`Deferred`・`Flex`）、原文の行数 |
| `embeds`・`symbolEmbeds` | クラスの Embed の数と、そのうち symbol 形式の数 |
| `scriptGlobals` | スクリプトのグローバルとして生成した宣言のない裸の名前（一覧にあって、生成物が読み書きした名前） |
| `success`・`generated` | 生成器の診断が 0 件か。生成物のファイル名（無ければ null） |
| `references` | 生成物が参照する入力クラスのファイル（コンパイル閉包の判定に使う） |
| `diagnostics` | 全診断（`code`・`line`・`column`・`detail`・`message`） |

### `diagnose.py`（全ソースの診断と進捗表）

```powershell
py tools/As3Transpiler/diagnose.py [--source-dir <dir>] [--output <進捗表>] [--result <結果JSON>] [--cache <dir>] [--script-globals <一覧>] [--source-fixes <一覧>] [--code-dir <dir>]
```

既定は、入力 `ffdec_export/script/scripts`、進捗表 `docs/coverage/As3Transpiler.md`、結果 `<cache>/diagnose-result.json`、一覧 `tools/As3Transpiler/script-globals.txt`・`tools/As3Transpiler/source-fixes.txt`、生成物の置き場 `tools/As3Transpiler/GeneratedAll`。内容は「全ソースの診断と進捗表」。終了コードは成功 0、入力の差分の一覧の誤り・構文解析・生成器・ビルド・入出力の失敗 1、引数の誤り（存在しない入力ディレクトリ・一覧）2。

### `regenerate.py`（追跡生成物の確認）

```powershell
py tools/As3Transpiler/regenerate.py check [--source-dir <dir>] [--expected-dir <dir>] [--cache <dir>] [--source-fixes <一覧>]
```

`MTrandom.as` の写しに入力の差分の一覧（既定は `source-fixes.txt`）のうち `MTrandom.as` の差分を当て（今は無い）、fresh に解析して `generate-set`（宣言のない裸の名前の一覧なし）で生成し、`Generated/MTrandom.g.cs` とバイトで比べる（上書きしない）。不一致・比較対象の欠落・生成元の登録がない `*.g.cs`・入力の差分の一覧の誤り（形・当てる文が無い）は終了 1、存在しない一覧は終了 2。追跡生成物を更新するときは、同じ `generate-set` の出力で置き換えてから `check` を通す（手で編集しない）。

### `usage_survey.py`（原作の使用の集計）

```powershell
py tools/As3Transpiler/usage_survey.py [--corpus <保存済みの survey>] [--cache <dir>] [--output-md <md>] [--output-json <json>]
```

frontend の全ソースの AST から、Flash・組込みの型ごとのメンバーとコンストラクターの引数の数、`Array`・`Vector`・`String` ほかのメンバー、最上位の関数、NodeID の件数、原作が継承する Flash の型、匿名関数の `this`・`for-in`・try/catch ほかを数える。`RuntimeContractTests` が、この JSON と Runtime の宣言を突き合わせる。

### Host のヘッドレスの実行（`Host/Run/`）

```powershell
py tools/As3Transpiler/diagnose.py                                  # GeneratedAll/ の生成物（追跡しない）を作る
dotnet run --project tools/As3Transpiler/Host/Run -- [--script <台本>] [--frames <N>] [--seed <種>] [--start-time <ミリ秒>] [--save-dir <dir>] [--log <ファイル>] [--interpolate]
```

全ファイルの生成物の `Main` を、Host（原作の資産 `assets/`〔抽出の道具が書く〕・データ `data/`・保存はメモリ〔新規開始〕か `--save-dir` のファイル・音は要求の記録〔`RecordingAudio`。BGM の `./bgm/` は `bgm/` の mp3 へ解決する〔無ければ読込みの失敗で、鳴らさずに進む〕。再生の終わり〔SOUND_COMPLETE〕は Runtime が音の長さとフレームから決める〕）で、台本の入力を配りながら N フレーム（既定は台本の `end N`〔無ければ最後の入力のフレーム〕と 300 の大きい方）回し、止まった所（例外・原作の行・フレーム）と表示リストを書く（リスナーの中の AS3 の Error は止まらずに記録されるが、同じく原作の位置と Runtime の位置を書く）。`navigateToURL` の URL は `[navigateToURL] F<フレーム> <URL>` の 1 行をログに書く（ブラウザは開かない）。各フレームの後に GodotHost と同じく画面を合成し（`HeadlessRunner` の `compose`）、合成の中の未実装も止まりにする。`--start-time` は起動の時刻（1970-01-01 UTC からのミリ秒）で、今の時刻（`new Date()`）は、これ + `getTimer`（無ければ `new Date()` は未実装で止まる。死亡〔墓の文の時刻: milkyway の意図差分〕のある台本は付ける。時刻の語はその機械の時間帯の地方時）。終了コードは、最後まで回った 0、止まった 1、生成物が無い・引数の誤り 2。台本の形は `Host/Headless.cs` の先頭（1 行に「フレーム 命令 [引数…]」。命令は move・down・up・enter・leave・key・keyup・activate・deactivate・clipboard。キーは `key keyCode [charCode] [alt] [ctrl] [shift]` で、修飾の旗は語があれば真。`clipboard [中身]` は OS のクリップボードの中身〔GodotHost が貼り付け先のある Ctrl+V のときに読んだ値。UTF-8 の百分率の符号で、空なら語を書かない〕で、入力欄の貼り付けがこの値を使う。終わりは `end N` の 1 行で、フレームを前に置かない）。

GodotHost の遊びの記録（`--record=D`。「GodotHost（Godot）」の節）は、保存の写しから再生する（再生は保存を書き換えるので、`save-start` は写して使う。種と起動の時刻は `D\inputs.txt` の先頭のコメント）:

```bat
xcopy /e /i /q D\save-start <新しいディレクトリ>
dotnet run --project tools/As3Transpiler/Host/Run -- --script D\inputs.txt --seed <種> --start-time <起動の時刻> --save-dir <新しいディレクトリ>
```

同じ `FlashHost`・データと保存の口・合成で、時計・今の時刻・SOUND_COMPLETE はフレームから決まるので、GodotHost と同じフレームに同じ所で止まる（GodotHost の側の音の口・カーソル・`TextLayer` の例外は再生に出ない）。

`--interpolate` は表示の補間（`Host/DisplayInterpolation.cs`。[Godot での起動の設計](../../docs/superpowers/specs/2026-12-01-as3-transpiler-godot-launch-design.md) §6「表示の補間」）を付け、各フレームの合成の後に中間の絵も作り、検算が合う・合わないの変わったフレーム（`[補間] F<N> 検算が合わない`・`検算が合う`）と、終わりに数え（補った Tick・今の絵で代えた Tick の数〔手順なし・原点の跳び・検算〕と補間の 1 Tick の平均の時間）を書く。マップの表示範囲の段が 0 でない Tick（台本の `key 241`〜`243` の後のダンジョンと街）は、同じ記録から広い絵（世界の層と画面の層と、床の品のドラッグ中の絵・乗せた絵・白枠のある Tick は上の世界の層。設計 §6「広い絵（Host の分）」）も作る。

台本は `Host/Run/scripts/` に置く。`g3-town.txt`（種 1・メモリの保存）は G3 の経路（タイトル → 新規開始 → B1F → 上り階段 → 街 → NPC と話す）で、最後まで回り（終了 0）、捕まえられなかった AS3 の Error が 0 件、F704 に B1F・F906 に街の `mapload` の trace が出る。会話の窓は PlayScreen の画像に描かれ、表示リストと記録には出ない。

### 抽出の道具（`Extract/`）

```bat
dotnet run --project tools/As3Transpiler/Extract -- --root <基準の場所> [--no-wait]
```

基準の場所（既定は exe のフォルダ）の `inishie.swf` から画像（`assets/images/<文字の ID>_<クラス名>.png`。非乗算の PNG で、`FileAssets` が格納値へ戻す）と SE（`assets/sounds/Snd<N>.wav|.mp3`）を、`Inishie-Dungeon OST.zip` があれば BGM（ルートの `audiostock_*.mp3` の 31 曲。個数と名前の指紋で確かめ、名前の一覧は持たない）を `bgm/` へ取り出す（[plan「配布物」](../../docs/superpowers/plans/2026-12-04-release-package.md) §1.2）。SWF の SHA256 が開発に使った物と違う・扱わない形・zip の名前が揃わない・zip を読めないときは、何も書かずに終了 1（引数の誤りは 2）。入力を全部確かめてから `assets/images/`・`assets/sounds/` の中を消して書く。`--no-wait` が無ければ終わりに Enter を待つ。配布物の `extract.exe`（Windows）・`extract`（Linux・macOS）は `dotnet publish tools/As3Transpiler/Extract -c Release -r <win-x64|linux-x64|osx-arm64> --self-contained -p:PublishSingleFile=true -p:PublishTrimmed=true -o <出力>`（約 12 MB。[plan「Linux・macOS 対応」](../../docs/superpowers/plans/2026-12-04-release-linux-macos.md) §1.4）。`osx-arm64` の物には、.NET SDK 10 が Windows でも ad-hoc の署名（Mach-O の `LC_CODE_SIGNATURE`）を付ける（SDK 9 は macOS の上でだけ付けた）。Host（`Host/Run`）・GodotHost・テストは、基準の場所（開発ではリポジトリのルート）の `assets/`・`bgm/` を読む。

### 配布の zip（`release.py`）

```bat
py tools/As3Transpiler/release.py [--godot <Godot 4.7.2 .NET 版のエディターの実行ファイル>] [--rcodesign <rcodesign の実行ファイル>]
```

利用者向けの配布物（[plan「配布物」](../../docs/superpowers/plans/2026-12-04-release-package.md) §1.1・§1.5、[plan「Linux・macOS 対応」](../../docs/superpowers/plans/2026-12-04-release-linux-macos.md) §1.2〜§1.6）を、リポジトリのルートの `release/`（追跡しない）に、1 回の実行で Windows・Linux・macOS の 3 つ作る。順に、Godot 4.7.2 .NET 版の export テンプレート（`%APPDATA%\Godot\export_templates\4.7.2.stable.mono` の `windows_release_x86_64.exe`・`linux_release.x86_64`・`macos.zip`。無ければ入れ方を出して止まる）・Godot の版（`godot --version` が `4.7.2.stable.mono` で始まる）・`GodotHost/` の下（`.godot`・`bin`・`obj` を除く。書き出すと pck に入る）に原作の素材が無いこと（`godot_project_material`。`export_presets.cfg` の `exclude_filter` も同じ拡張子と置き場を除く）と rcodesign（`--rcodesign` か PATH の `rcodesign`。無ければ入れ方と `--rcodesign` を出して止まる: `find_rcodesign`）を確かめ → 生成（`diagnose.py`）→ Godot のライセンスの表記（`release_licenses.gd` を `godot --headless --script` で動かしてエディターの持つ文を書く）→ OS ごとに（`TARGETS`）、抽出の道具の publish（「抽出の道具」。macOS の `extract` に署名が無ければ止まる: `require_code_signature`）→ GodotHost の書き出し（「GodotHost（Godot）」の「書き出し」。出力に実行ファイル・GodotHost の DLL・.NET のランタイムがあることを確かめる。macOS は書き出しの zip を展開し、`.app` を `rcodesign sign <.app>` で ad-hoc で署名し直して〔中の Mach-O を全部。Hardened Runtime・entitlements は引き継ぐ。識別子は、実行ファイルは Info.plist の CFBundleIdentifier、dylib と `createdump` はファイルの名前。Godot 4.7.2 の署名は DER の entitlements が DER でなく、macOS 26 が起動を止める: godotengine/godot#124317。Godot を直った版に上げたら外す〕、`.app` の中の全部の Mach-O〔thin と fat〕の署名の DER の entitlements の長さが最小の形でないか、実行ファイルのどれかのスライスに DER の entitlements が無ければ〔落ちると Hardened Runtime の下で .NET の JIT が止まる〕止まる: `require_der_entitlements`・`require_minimal_der`。plan「Linux・macOS 対応」§1.5 の「署名し直し」）→ `data/*.xml`・`README.txt`（原本 `release-README.txt`。3 つの zip で同じ）・`LICENSE`（リポジトリのルートの物）・`licenses/`（Godot の表記、Runtime の DLL が含む Ruffle の表の MIT の表記 `Ruffle-LICENSE.txt`〔原本 `Runtime/Ruffle-LICENSE.txt`〕、.NET は書き出しの `runtimeconfig.json` の `includedFrameworks` の版の、その OS の RID のランタイムパック〔`%NUGET_PACKAGES%` か `%USERPROFILE%\.nuget\packages` の `microsoft.netcore.app.runtime.<RID>\<版>\`〕の `LICENSE.TXT`・`THIRD-PARTY-NOTICES.TXT`。無ければ止まる）を足して（OS によらない物は `add_documents`）`inishie-dungeon-<日付>-<windows|linux|macos>.zip`（中はフォルダ `inishie-dungeon-<日付>/`）にする（`package`）。zip の項目には Unix の権限を書く（作った OS は Unix。フォルダ 755、Linux の `InishieDungeon.x86_64`・`extract` と macOS の `extract` は 755、ほかは 644。Windows の Python の `zipfile` は書かないので）。macOS は署名し直した `.app` の中身を `InishieDungeon.app` の名前のフォルダの下に入れ、ファイルには Godot が書き出した zip の同じパスの項目の権限（実行ファイル・dylib・`createdump` は 755）を付ける（Godot の zip に無い項目はファイル 644・フォルダ 755）。どこかで失敗したら止まる（終了 1）。Godot は `--godot` か PATH の `godot`（`godot.cmd` は `shutil.which` で探す）。zip の中身の一覧（大きさと名前）を `inishie-dungeon-<日付>-<OS>.txt` に書き、原作の素材（`.swf`・`.as`・`.png`・`.wav`・`.mp3`・`.flv`・`.zip`、`assets/`・`bgm/`・`ffdec_export/`・`audio/` の下、`audiostock_`・`Snd<数字>` で始まる名前）があれば zip を消して止まる（`check_package`・`original_material`。テストは `tests/test_release.py`）。MSBuild のノードは使い回させない（`MSBUILDDISABLENODEREUSE=1`。残ったノードが出力の管を持ち、Godot の console 版が終わらなかった）。作業の場所 `release/build/`（OS ごとに `release/build/<OS>/`）は実行のたびに作り直す。

## AST JSON 契約（`schemaVersion = 1`）

frontend が出し、生成器・`usage_survey.py` が読む（手書き版のリポジトリの全数一覧 `tools/As3Inventory` も同じ契約を読む）。既存の項目は変えない（足すときは、既存の項目を変えずに足す。設計 §1）。

### ファイル

| キー | 意味 |
|---|---|
| `source` | `parse` はファイル名、`survey` は入力ルートからの `/` 区切り相対パス |
| `sourceSha256`・`sourceByteCount`・`sourceLineCount` | BOM・改行を含む原文のバイト列の SHA256・長さ・Java の `String.lines()` による行数 |
| `sourceTextSha256` | UTF-8 の原文を復号し、**CRLF だけを LF にして**再符号化したテキストの SHA256（単独 CR・BOM・空白は変えない）。生成物のヘッダの指紋に使う。欠落・不正は入力の誤り |
| `parser` | `Apache Royale Compiler 0.9.12` |
| `typeResolution` | `declarations-only`（意味的な型解決をしていない） |
| `functionBodies` | `eager`（関数の本体まで解析する） |
| `success`・`diagnostics` | `FileNode.getProblems()` が空のときだけ成功。診断は `code`（Royale の問題クラス名）・`id`・`message`・`position`。警告を含め 1 件でもあれば成功にしない。生成器は診断付きの AST を受理しない |
| `ast` | `FileID` を根とする木 |

### 全ノード共通

- `nodeId`: Royale の `ASTNodeID.name()` を大文字・小文字を変えずに保存する（代入は `Op_AssignId`）。
- `javaClass`: 実装クラスの短い名前。
- `children`: パーサーの子の順のままの配列。未知のノードも省かない。
- `position`: `start`・`end` は原文の UTF-16 コード単位の 0 始まり・半開区間、行と列は 1 始まり（`endLine`・`endColumn` も持つ）。位置のない合成ノードは `-1`。

### ノード別の付加情報

| 対象 | キー |
|---|---|
| 識別子 | `name`（`TypedExpressionID` の例は `Vector.<uint>`） |
| 宣言 | `name`・`namespace`・`modifiers`・`nameIndex`・任意の `metadata` |
| 変数・引数 | `declaredType`・`explicitType`・`typeIndex`・`initializerIndex`・`const`。引数には `rest` も付く |
| 関数・getter/setter | `declaredType`・`explicitType`・`typeIndex`・`parametersIndex`・`bodyIndex`・`hasBody`・`constructor` |
| クラス | `baseClassIndex` |
| 呼び出し | `newExpression`・`calleeIndex`・`argumentsIndex` |
| リテラル | `value`（文字列の形）・`literalType`。数値を Java の浮動小数点へ変換しない |
| 正規表現リテラル（`LiteralRegexID`） | 上に加えて `regexFlags`（2026-11-30 に足した項目）。`value` はパターンだけ（区切りの `/` とフラグを含まない。エスケープは原文のまま）、`regexFlags` はフラグの文字（フラグなしは空文字列） |
| 演算子 | `operator`（記号）・`operatorKind`・`expressionType`。前置・後置は NodeID と併せて決まる |
| 式・コンテナ | `parenthesized`・`containerType` |
| import | `importName`（ワイルドカードは展開しない） |
| メタタグ | `tagName`・`attributes`（`key`・`value` の配列） |

`*Index` はそのノードの `children` の 0 始まりの添字（無ければ `-1`）。関数の戻りの型なし（コンストラクターほか）は `declaredType = ""`・`explicitType = false` で、明示の `*` と区別する。`metadata` は `children` の `MetaTagsID` と同じ内容の別名（二度処理しない）。

## 生成の規則（要点。正本は設計 §4.2〜§4.7）

規則と根拠（ECMA-262 第3版・AS3 の言語仕様・avmplus・Ruffle `f442d833`・原作 SWF の命令）は設計の表にある。規則を足す・変えるときは、設計の表と規則のテストを先に直す。ここは形の要点だけを書く。

**分類（設計 §4.7）:** Logic（766）・資産（246。`BitmapData`・`Sound`・`MovieClip` を直接継承する空のクラス）・Deferred（`AccessClass.as`。SWF 内の疑似サーバ）は同じ経路で生成する。Flex（`mx/`）は対象外で、生成も診断もしない（ゲームが使う Base64 の 2 クラスは Runtime に手書きしてある）。

**型の写し（設計 §4.2）:**

| AS3 の宣言型 | C# | 既定値 |
|---|---|---|
| `int`・`uint`・`Number`・`Boolean` | `int`・`uint`・`double`・`bool` | 0・0・NaN・false |
| `String` | `string` | null |
| `*`・型注釈なし | `object`（動的な値） | undefined（`AsUndefined.Value`） |
| `Object` | `object` | null |
| `Array`・`Vector.<T>` | `AsArray`・`AsVector<T>` | null |
| `Function`・`Class` | `AsFunction`・`AsClass` | null |
| 入力のクラス | `global::As3Transpiler.Generated.@名前` | null |
| Flash の型 | Runtime の同名の型（`[As3Package]` で引く） | null |

動的な値は、undefined が `AsUndefined.Value`、null が C# の null、数値が箱に入れた `double`（Runtime は `int`・`uint` の箱も同じ数として受ける）、Boolean が箱の `bool`、String が `string`、ほかは参照。

**生成物の形:**

- ヘッダ: 「原文: `<source>` / LF正規化テキストSHA256」「宣言表の入力: N ファイル / 入力集合指紋SHA256」、除いたクラスの Embed（source・symbol）、宣言のない裸の名前（あれば）。位置は `#line` で原文の行に対応する。
- クラスは `namespace As3Transpiler.Generated` の `public class @名前 : 基底`。private は `private`、ほかは `public`。private でないメソッドは `virtual`、`override` は `override`。関数の本体は `unchecked` のブロックに入る。
- 構築の分離（設計 §4.5）: 割当て専用の `protected @名前(FlashEnvironment)`（既定値と、定数のフィールド初期化式の値）、初期化の本体 `__as3_construct_<クラス>(引数)`（`super()` の位置で基底の `__as3_construct_<基底>`）、入口 `public static __as3_new_<クラス>(FlashEnvironment, 引数)`（割当て → 初期化）。C# から作るときは `X.__as3_new_X(environment, 引数)` か `AsOps.Construct(AsClass.Of<X>(), environment, 引数)`。
- 環境: 生成物は `this.__as3_environment`（`FlashEnvironment`）を、環境の要る構築・静的メンバー・最上位の関数へ渡す。プレイヤー単位の状態を持つ静的プロパティ（`Mouse.cursor` ほか）は `this.__as3_environment.Mouse.cursor`。
- 型の決まる式は静的に、動的な値を通る式は `AsOps`（`Get`・`Set`・`Call`・`GetIndex`・`SetIndex`・`CallIndex`・`Construct`、変換・等価・大小・算術）で出す。String・数値・Boolean の受け手のメンバーは静的クラス `AsString`・`AsNumber`・`AsBoolean`、最上位の関数は `AsGlobal`、`Math` は `AsMath`。
- 匿名関数は C# のラムダを包んだ `AsFunction`、メソッドを値として読む式は受け手に束縛した `AsFunction`（同じ受け手と同じメソッドは等しい）。
- `try`・`catch`・`finally` は C# の同じ文。`catch (e:Error)` は `catch (Exception x) when (AsError.TryWrap(x, out var e))` で、AS3 の Error に当たるものだけを受ける。Runtime の未実装の例外は受けない。
- 裸の名前は、ローカル → 自クラスと基底のメンバー（Flash の基底を含む）→ クラス名・最上位の名前の順に解決する。どれでもない名前は、確認済みの一覧にあればスクリプトのグローバル（`AsOps.GetLex`・`SetLex`）、無ければ診断。
- E4X（AccessClass だけ）は、フィルター `対象.(述語)` → `AsOps.Filter(対象, 要素 => 述語)`、述語の中の `@名前` → `AsOps.FilterAttribute(要素, "名前")`。ほかは動的な解決を通る（`==` は `AsOps.Eq` で、片方が XML・XMLList なら E4X の等価へ回る）。正規表現リテラルは `new RegExp(パターン, フラグ)`。

原作に無く規則を置いていない形（`static`・getter/setter・`switch`・`for each`・`with`・`const`・`super.メソッド()`・`...rest`・定数でないフィールド初期化式 ほか）は診断になる。

## Runtime

公開面の形は plan §3 の契約（1〜16）。要点:

- Flash・組込みの型は、`[As3Package("パッケージ")]`（最上位は `""`。C# の名前が AS3 の単純名と違う型は `Name`）を付けた公開の型。メンバーは C# の名前 = AS3 の名前。生成器は、この印と公開メンバーを反射で読んで外部 API の表にする（別の表を持たない）。
- AS3 の API でない公開の補助には `[As3Hidden]`（動的な解決と生成器から見えない）。`__as3_` で始まる名前も AS3 から見えない。dynamic な型には `[As3Dynamic]`（継承されない）。添字を自分で受ける型は `IAsIndexed`、宣言のない名前を自分で受ける型（`XML`・`XMLList`）は `IAsNamed`。
- 原作が継承する Flash の型（`Sprite`・`MovieClip`・`BitmapData`・`Sound`）は、割当て専用の `T(FlashEnvironment)` と初期化の本体 `__as3_construct_T(引数)` を持つ。
- `FlashEnvironment` は 1 プレイヤー分の環境（stage・stage マウス・`Mouse`・`IME`・`Capabilities`・スクリプトのグローバル・記録・文書クラス）で、静的な状態にしない。ホストの口は `RandomSeed`（`Math.random` の種。手順は avmplus: `AvmRandom.cs`）・`Timer`（`getTimer`）・`Trace`・`Assets`（資産のクラスの中身とタイムラインのシンボル）・`Save`（`SharedObject`）・`Data`（`URLLoader`）・`Audio`（音。鳴らすことと音の長さ）・`Movie`（`LoaderInfo`）・`UncaughtError`（捕まえられなかった AS3 の Error）・`Clock`（今の時刻。`new Date()`）・`TimeZone`（時間帯。`Date` の地方時の読み〔`getMonth` ほか〕。Host は既定でその機械の時間帯）・`Clipboard`（クリップボードの中身。Host の値で、入力欄の Copy・Cut が書き Paste が読む）と `ClipboardWritten`（Copy・Cut が書いたとき。GodotHost が OS へ写す）・`NavigateToUrl`（ブラウザの遷移の口。`navigateToURL` が要求の url を渡す。window は渡さない: desktop の player は見ない）・`DrawRecorder`（描画の記録の口。`copyPixels`・`fillRect` が描いた後に解決した引数と画像を渡す。画素の手順は `BitmapPixels` の関数で、口の側が写した画素で同じ関数で描き直せる）。口が未設定のまま使われると未実装の例外（`Trace` は捨て、`UncaughtError` が無ければ例外を外へ出す。`ClipboardWritten`・`DrawRecorder` は無ければ渡さない）。形は Godot での起動の plan §3 の契約。
- 駆動（Godot での起動の設計 §4.1）: フレームの段は `FrameLifecycle.cs`（Enter・Construct・FrameScripts・Exit。Ruffle の AVM2 の段）、タイムライン（`MovieClip` のフレーム・フレームスクリプト・goto、タイムラインの子の置き・外し・構築、名前の付いた子のプロパティ）は `Timeline.cs`、enterFrame の broadcast と リスナーの中の例外は `Events.cs`、`loaderInfo` は `LoaderInfo.cs`。
- E4X（Godot での起動の設計 §4.3。`Xml.cs`・`Core/AsOps.E4X.cs`）: 原作の `AccessClass`・`Main.accessEnd` が使う部分集合（文字列からの構築・子の [[Get]]・原始値の [[Put]]・`child`・`length`・XMLList の数の添字・フィルター・文字列化・E4X の等価）と、`AsObject`・`URLVariables` の for-in（足した順）。ほかの形は形ごとに部分の印。
- 描画と表示物（同 §4.4。`BitmapData.cs`・`Display.cs`）: `BitmapData` の中間αの格納・SWF 13 の寸法の上限・`copyPixels` の alpha の画像・`draw`（線形部が単位なら CPU の複写、ほかは一般の回転・傾きも含めて、先の画素の中心を逆の行列で元へ写した最近傍）・`threshold`、`scaleX`（Ruffle の百分率）・`z`（書くと f32 の 1/20 で持つ）、2^31 以上の添字を持つ長い配列（`AsArray`）、Vector の数値の文字列の添字（`AsVector`）。表示リストの合成は `DisplayComposition.ComposeStage`（画素。乗算済み ARGB）と `ComposeStageWithTexts`（画素と、TextField の文字の一覧 `ComposedText`〔Runtime は文字を描かず、ホストが上に描く〕と、描いた画像の一覧 `Bitmaps`。任意の引数で、指定の画像の格納値を別の列に代えて合成する）で、`stage.quality` が low のときだけ（原作は `Main.as:212` で最初のフレームに low）。曲線・縮小・文字に重なる後の描画ほかは部分の印。AS3 が作った TextField（入力欄）は、background を画素へ塗り、文字は書式・字の幅（`TextLayout`。機器のフォント ＭＳ ゴシックの字の幅の表 `DeviceFont`）・キャレットと一緒に一覧へ入れる。入力欄の編集・範囲の選択（Shift と移動のキー・押したままの移動・ダブルクリックの語・3 回の押下の行）・語の単位（Ctrl と移動・消去のキー。語の境は UAX #29 の ASCII の字だけ）・Ctrl+A・C・X・V（クリップボードは環境の `Clipboard`。Host の値）とフォーカスの移動（押下・Tab）は `Text.cs`・`Focus.cs`（Host が入力を配るときに呼ぶ）。
- 音（同 §4.5。`Sound.cs`）: `Sound.play`・`SoundChannel`（`position`・`soundTransform`・`stop`）・`new Sound(URLRequest)` と `load`（音の口の `Load` で同期に読む。BGM の意図差分。ファイルが無いときは読込みの失敗: ioError だけを配り、`play` は始まらない `SoundChannel` を返す〔Ruffle に従う〕ので、`bgm/` が無くても BGM が鳴らないだけで進む）。再生の終わりと位置は、Runtime が音の口の `Length` と時計（`Timer`）から決め（実時間の再生を見ない。決定性のため）、Host が毎フレームの Exit の段の後に呼ぶ `SoundChannel.__as3_UpdateSounds` が、再生を始めた順に SOUND_COMPLETE を配る。
- 記録（`FlashRecord`）: `Mouse.cursor` の書込み・`fillRect`・`copyPixels`・`draw` を、環境の 1 列に発生順で持つ（`Records`・`TakeRecords`）。Probe が照合に使う。`RecordsEnabled = false` で記録しない（Host の既定）。

### 未実装の印

段1は、原作が使う型とメンバーを全部 Runtime に**宣言**し、意味を確かめたものだけを実装している。実装していない所は印で数える（進捗表の「未実装の印」。設計 §4.6）。

| 印 | 意味 |
|---|---|
| `[As3Stub("理由")]`（完全な印） | メンバーの全体が未実装。呼ばれると `AsNotImplementedException` |
| `[As3PartialStub("形")]`（部分の印。1 メンバーに複数） | メンバーの中の一部の形（引数の形・値の範囲・ホストの口が未設定のとき）だけが未実装。その形で呼ばれると `AsNotImplementedException` |

- 未実装の形は AS3 の Error にしない。`AsNotImplementedException` は `AsError.TryWrap` が包まないので、生成物の `catch (e:Error)` が吸収しない（未実装に気付ける）。Runtime のメソッドの仮引数の型は AS3 の宣言と同じにし、狭い型にして未実装の形を引数の変換の TypeError #1034 にしない。
- 逆に、AS3 の Error と決まる形は `AsError` の派生（`AsTypeError`・`AsRangeError`・`AsReferenceError`・`AsArgumentError`。AS3 のエラー番号を持つ）で投げる。
- 部分の印は手で付けていて、メンバーの中の未実装の枝との対応を機械的には確かめていない。RegExp の「受理しない形」は、照合の時点の未実装（印の文言に書いてある）。
- 根拠を確かめられない規則は、推測で決めずに印（Runtime）か診断（生成器）にする。

## 宣言のない裸の名前の一覧（`script-globals.txt`）

AS3 の裸の名前のうち、ローカル・自クラスと基底のメンバー・型・最上位の名前のどれにも解決できないものは、ABC ではスクリプトのグローバルオブジェクトの動的なプロパティになる（設計 §4.7）。生成器は、それを Runtime に足りない Flash のメンバーと見分けられないので、原作 SWF の命令で確かめた名前だけを一覧に書いて入力にする。

- 形: 1 行に「ファイル 名前」（空白区切り。ファイルは入力ルートからの相対パス）。`#` から行末はコメント。行を足す条件と p-code の書き出し方は、ファイルの先頭に書いてある。
- 中身: `AccessClass.as` の `temp0`・`temp1`・`temp2`・`temp3`・`areaNL`・`flag` の 6 行（原作 SWF の p-code で、代入 22・読取り 141）。
- 一覧にある名前は `AsOps.GetLex(グローバル, "名前")`・`AsOps.SetLex(グローバル, "名前", 値)`（グローバルは `this.__as3_environment.__as3_global("クラス名")`）。一覧に無い名前は、代入があっても診断。
- 一覧と入力が合わない行は、入力の誤り `Input.ScriptGlobals`（全体が失敗）: 行の形の誤りと重複、一覧のファイルが入力に無い（または変換の対象外）、生成に成功したファイルで一覧の名前が宣言のない裸の名前として 1 回も使われない。
- `diagnose.py` は既定でこのファイルを渡し、指紋（`scriptGlobalsSha256`）を結果と進捗表に出す。`regenerate.py` は渡さない（MTrandom に該当の名前は無い）。テストは自分の一覧を渡す（`tests/diagnose/script-globals.txt`）。

## 入力の差分の一覧（`source-fixes.txt`）

FFDec の逆コンパイルの文が原作 SWF の命令と違う所と、ユーザーが決めた意図差分を、入力（`ffdec_export`）を変えずに、機械変換の側だけで当てる（[Godot での起動の設計](../../docs/superpowers/specs/2026-12-01-as3-transpiler-godot-launch-design.md) §5）。道具は `source_fixes.py`。

- 形（1 件。行頭〔空白の後〕が `#` の行と空行は読まない）:

  ```
  <種類> <ファイル>:<行>
  根拠: <文>
  - <FFDec の文>      … <行> から続く入力の行（前後の空白を除いて一致すること）。1 行以上
  + <直した文>        … - と同じ数の行
  ```

  種類は `fix`（FFDec の文の差。直した文は原作の命令の意味。根拠は p-code の命令の行）か `intent`（ユーザーが決めた意図差分。根拠はユーザーの決定）。ファイルは入力ルートからの相対パス（`/` 区切り）、行は FFDec の文の最初の行。p-code の書き出し方はファイルの先頭に書いてある。
- 当て方: `diagnose.py` は入力の全部の `*.as` を Temp の写しへ写して全部の差分を当て、その写しを frontend で解析する（原文マニフェストは写しのもの。一覧の指紋 `sourceFixesSha256` と差分の表を、結果と進捗表に出す）。`regenerate.py` は生成元のファイル（`MTrandom.as`）を写して、そのファイルの差分だけを当てる。当てた行は、入力の行の字下げと行末（CRLF・LF）を保ち、行の数を変えない（生成物の `#line` と診断の位置は入力の行を指したまま）。差分の無いファイルはバイトのまま写す。
- 生成物のヘッダの指紋（「原文: … / LF正規化テキストSHA256」と全ファイルの「入力集合指紋SHA256」）と進捗表の原文マニフェストは、差分を当てた写しの値になる（差分のあるファイルの指紋は、入力〔`ffdec_export`〕の原文の指紋と違う。例 `FontClass.g.cs`）。生成物の指紋を入力の原文と照らす道具は、差分を当てた写しと照らす。
- 入力の誤り（解析の前に止まり、何も書かない。`diagnose.py`・`regenerate.py` とも終了 1。文言は「一覧の名前:行: …（入力の差分の一覧の誤り）」で、行は差分の全体の誤り〔`-`・`+` の数・重なり・入力と合わない〕では見出しの行、1 行の形の誤りではその行）: 形の誤り（見出し・根拠・`-`・`+` の順と数、直した文が FFDec の文と同じ、行が ASCII の数字でない）、同じファイルの行の重なり（同じ行の重複）、一覧のファイルが入力に無い（`diagnose.py`。`regenerate.py` は生成元のファイルの差分だけを見る）、当てる文が入力に無い（文が違う・行が入力の外。FFDec の出力が変わった）、UTF-8 で読めない一覧・当てる入力。存在しない一覧は引数の誤り（終了 2）。
- 中身: `fix` 15 件（段1 plan §6 の Task 5 の未決 6: FFDec が複合代入の文を 2 回出す 13 か所と、`EndingImage.sepiaTone` の `_loc5_`〜`_loc7_` の宣言の型。Godot での起動の plan の Task 6 で見つけた、`PlayScreen.mainFunc` の `while(true)` の本体の終わりの `return` の落ち〔設計 §5〕）と、`intent` 88 件（`Sounds.bgmLoad` の 2 つの `new BGM0()` を、作った URL を読む `new Sound(url)` にする〔設計 §4.5〕。疑似サーバの `gamestart` が quest の初期値を、初期化〔`gameclear`〕の入れた `""` のときも入れる〔`AccessClass.as:439`。設計 §5〕。アカウントの疑似サーバの 3 件〔[実機プレイで B10 まで の plan](../../docs/superpowers/plans/2026-12-02-as3-transpiler-play-b10.md) の決定 P4・§4 の Task 5 の表〕: `AccessClass.newloaderCompleteFunc` の最後の枝〔`:1184-1185`〕で `logout`・`login`・`regist`・`newpass`・`loginlog` を扱い〔保存 `mso` に今のアカウント `acc_id`・`acc_pass` とログアウトしたアカウントの退避 `st_*` を足す。失敗は窓の `errorSet` と名前の無いモードの `accessEnd`〕、ほかの要求は原作のまま `accessError`。`newFirstLCFunc`〔`:368`〕で記録の無い保存をデータの有無によらず `testid` にし `regularflag` を記録から、`charamake`〔`:396-397`〕の `id`・`pass` を記録から。マップの表示範囲の段の 2 件〔[plan「マップの表示範囲を広げる（F9）」](../../docs/superpowers/plans/2026-12-03-wide-map-view.md) の W4・§1.3〕: `Main.as:81` の宣言の行へ段の変数 `view_level` を足し、`Main.KeyDownFunc`〔`:458`〕で段のキー〔keyCode 240〜243〕のとき `view_level = keyCode − 240` にする〔原作のリプレイの再生中〔`myPlayScreen.replay_flag`〕は受けない: [plan「原作のリプレイ」](../../docs/superpowers/plans/2026-12-05-original-replay.md) の R6・§1.4〕。マウスの切り替えの 15 件〔同 plan の W4・§1.4〕: `PlayScreen.as:211` の宣言の行へ変数〔`ui_mx`・`ui_my`・`fm_x`・`fm_y`・`pc_ui_x`・`pc_ui_y`・`keep_mx`・`keep_my`〕とマップ用のマウスの式 `viewMouse`〔`Host/ViewRange.cs` の `FieldMouse` と同じ値〕を足し、段が 0 でないとき、`mainFunc` の区間の頭〔`:1327-1328`・`:1468`・`:1846`〕・ドラッグの離し〔`:1355`・`:1357`〕・死亡画面〔`:1494`・`:2315`〕・`slotOverCheck`〔`:6202`・`:6208`・`:6236`・`:6294`〕・クリックの攻撃の関門〔`PlayerChara.as:149`〕・投げの照準〔`ThrowItem.as:87-88`・`:92-93`〕で、UI 用とマップ用のマウスを切り替える。層の印の 24 件〔同 plan の W4・§1.5・§1.6。覆いと HUD へ飛ぶ効果は [plan「疑似サーバの仮の応答・配布物の名前とライセンス・F9 の積み残し」](../../docs/superpowers/plans/2026-12-05-server-release-wide-fixes.md) の D6・E6・§3.1・§3.2〕: 段が 0 でないとき、画面の絵への描画の境目に、空の矩形の `fillRect`〔色 = `0xF90000 + 層 × 16 + 段`。層 0 = 世界、1 = 画面、2 = 覆い、3 = 上の世界〕を置く〔`PlayScreen.as:1868`・`:1872` の PC の HP バー・`FadeIn.as:27` の階の頭のフェード〔覆い〕・`DeadEffect.as:61`・`:72`・`:76` の死亡画面の暗転〔覆い〕と `:93`・`:114` の OK と文字〔画面〕・`LocateItemSlot.as:180`・`:188` の床の品に乗せたときの白枠と品の絵〔上の世界〕・`PlayScreen.as:2106` のドラッグ中の床の品の白枠〔上の世界〕・状態異常の画面の縁〔`PoisonEffectBall.as:72`、`StunEffect.as:47`・`:63`、`ColdEffect.as`・`FreezeEffect.as`・`StiffEffect.as` の `:74`・`:90`、`StunSC.as:112`・`:118`〕・HUD へ飛ぶ効果〔`MagicKompas.as:36`・`BagGet.as:36`。画面〕。区間の頭 `:1468`・`:1846` と `deadAction` の `soulView` `:2315` の印は、マウスの切り替えの同じ行に足してある〕。Host がこの印で、描画の記録を世界の層・画面の層・上の世界の層へ分ける（覆いは世界の層の全体へ 480×360 ずつずらして並べる。上の世界は世界の層と同じ倍率で画面の層の上に重ねる）。段 0 では原作の文だけが動く。HUD へ飛ぶ効果の始点の 2 件〔同 plan の D6・§3.2〕: 段が 0 でないとき、魔法のコンパスと袋〔`MagicKompas.as:13-14`・`BagGet.as:13-14`〕の始点を、広い表示で PC が出ている所の UI の座標〔`PlayScreen.as:211` の宣言の行へ足す `viewMouse` の逆の式 `viewUi`。`Host/ViewRange.cs` の `DisplayTopLeft`・`VisibleSize` で表示の位置を UI の倍率へ戻した値〕にし、画面の層で窓の隅の HUD へ飛ばす。ドラッグ中の品の絵の 3 件〔同 plan の D6・E7・§3.3〕: 段が 0 でないとき、床の品のドラッグ中にカーソルへ付く品の絵〔`LocateItemSlot.as:195`〕と属性の絵の置き場所〔`:200-201`。`:203-204` で元へ戻る〕をマップ用のマウス〔`fm_x`・`fm_y`〕− 12 にし、前に上の世界の印、属性の絵の `if` の閉じ〔`:205`〕の後に画面の印を置く〔床の品と同じ大きさでカーソルの所に、HUD の上に出る〕。うしの会話の 1 件〔[実機プレイで真エンディング（B110）まで の plan](../../docs/superpowers/plans/2026-12-03-as3-transpiler-play-b110.md) §6 の Task 3〕: `Cow.talkGet` の終わり〔`Cow.as:305`〕で、会話データ〔`talkData[100]`。`inishieFirst.xml` に行が無い〕を読んだ null を空の文にする〔うしの姿で話しかけても会話を開かず鳴き声だけ〕。ザイーガの品の 1 件〔同 plan §6 の Task 4〕: 疑似サーバの zaeega の枝〔`AccessClass.as:777-778`〕で、品をいつもの `"1,,"` でなく、種 `seedAC` の `MTrandom` で手書き版と同じプールと割合から選び〔装備と契約書は `ItemOption.optionSet` で OP 4〜5 個〕、`zcnt` を今の `zaeega_cnt` + 1 にする〔10 回の上限が効く〕。リプレイのログの 8 件〔[plan「原作のリプレイ」](../../docs/superpowers/plans/2026-12-05-original-replay.md) の R1〜R4・§1.2 の 1〜6〕: 疑似サーバが、別の SharedObject `InishieReplayLog` に、mapload〔`AccessClass.as:1440`〕で階の写しを置き、savelog・milkyway の振り分けの前〔`:393`〕でログを番号で置き〔milkyway は死んだキャラの欄 11 `LOG_NAME` に番号。ログが空でも、死んだキャラが保存にあれば番号を取る〔墓の文〕。練習とチャレンジは、置く写しの party を要求の練習の形 + "<>" + 写しの隊にする〕、graveload〔`:1089`〕と再生の mapload でそのログを返し〔再生の mapload は今の保存でなくログの写しの party・quest を読む: `:1214`・`:1216`・`:1405`〕。ぼうけんしゃ の ログの窓の loadlog〔`:1182`〕に番号のログを返し、起動〔first: `:378`〕とログを置いたときに `Main.log_id` を最新のログの番号にする。小さい地図のユニークの品の色の 5 件〔[plan「小さい地図のユニークの品の色」](../../docs/superpowers/plans/2026-12-05-minimap-unique-color.md) の U1〜U4〕: 魔法のコンパスの小さい地図〔`MapIcon`〕で、床の品の点のうちユニークの品〔`ItemInfo.rare`〕の点だけを赤紫の巡り `colors5` で塗る〔宣言 `MapIcon.as:26`・構築 `:45`・塗る `:149`・`viewSet` で作り直して積む `:214`・`:220`。表示だけで、点の大きさ・順・取り直す間隔は原作のまま〕。リプレイの段の字の 4 件〔[plan「原作のリプレイ」](../../docs/superpowers/plans/2026-12-05-original-replay.md) の R6・§1.4〕: 原作のリプレイのログ〔`RePlay.recording`〕に、段〔`Main.view_level`〕が前のフレームと違うときと階の頭のフレームに段の字 w〜z〔段 0〜3。原作の字と当たらない〕を足し〔宣言 `RePlay.as:17`・`reSet` で前の段を −1 `:68`・`",,"` を `""` にする行の前で足す `:147`〕、再生〔`rePlaying` `:240`〕でその段に `Main.view_level` を戻す〕。milkyway の種と時刻の 1 件〔[実機プレイで真エンディング（B110）まで の plan](../../docs/superpowers/plans/2026-12-03-as3-transpiler-play-b110.md) §6 の Task 5〕: 疑似サーバの milkyway の枝〔`AccessClass.as:1009`〕で、保存の party の種と時刻の欄 4・5 を今の保存の値のまま残す〔原作は要求の 4 欄で上書きし、保存を挟まない次の milkyway の `:937-938` が TypeError #1010〕。墓の文の 2 件〔[plan「墓の文」](../../docs/superpowers/plans/2026-12-05-grave-text.md) の G1〜G5・§1.2・§1.3。ほかに `:393`・`:1089` を直す〕: milkyway のゾンビの判定の後〔`AccessClass.as:1000`〕で、死んだときの文「時刻|Lv 行|階 で|相手 に|死因。」を要求の欄と表〔敵と NPC の名前・階のかなの名前・死因のかなの語 `mesA`〕から作って項目の `text` に置き、graveload〔`:1089`〕が墓の文〔`LOG_TEXT2`〕で返す〔仮の文を返さない〕。行のボタンの graveload2 を graveload の枝で受ける〔`:1071`〕。Twitter のボタンの 2 件〔[plan「Twitter への導線を出さない」](../../docs/superpowers/plans/2026-12-05-no-twitter.md) の T1・§1.2〕: ログのある墓の窓〔`GraveWindow.as:230`〕と知らせの窓の種類 2〔`MesDialog.as:344`〕で、Twitter のボタンを回す文を注釈にする〔ボタンを描かず、押下も受けない。`navigateToURL` の実装は変えない〕。閉じきらなかったコードの窓の入力欄の 1 件〔[実機プレイで真エンディング（B110）まで の plan](../../docs/superpowers/plans/2026-12-03-as3-transpiler-play-b110.md) §6 の Task 7〕: `TitleScreen.RemoveTitle` の画面の写し〔`TitleScreen.as:2740` の `Main.temp_img.draw(this)`〕の前で、閉じる動きの途中のコードの窓が残っていれば `closeSet` で入力欄を外して窓を null にする〔ぼうけんしゃ の ログの窓を開くときの片付け `:1291-1295` と同じ形。遊びの画面の最初の絵に残った欄の文字が写らない〕。ひみつのコードと贈り物の 6 件〔[plan「疑似サーバの仮の応答・配布物の名前とライセンス・F9 の積み残し」](../../docs/superpowers/plans/2026-12-05-server-release-wide-fixes.md) の D1・D2・E1・E2・§1.1〕: 疑似サーバの `setCode` の宣言の行〔`AccessClass.as:1706`〕に、受け取ってから 30 日〔30 × 86400 秒〕たった贈り物を除いて書き戻す `giftKeep` を足し、codesend〔`:1158-1164`〕・giftcount〔`:1168`〕・giftload〔`:1174-1175`〕がそれで読む。正しいコードは応答の `mes` を品の名前だけにし、贈り物の 5 つ目の欄に受け取った秒の時刻を足す。違うコードは保存を変えず、オンライン版の誤りと同じ窓〔コードの窓の `sendEnd(1,"")`〕へ直接出して名前の無いモードの `accessEnd` で片付ける。受け取り〔giftget の `:796`〕は時刻の欄も外して倉庫の品にする。窓の行の残りの日数〔`GiftLog.as:66`〕は今の秒の時刻から数える。練習とチャレンジの savelog の 1 件〔[plan「疑似サーバの仮の応答・配布物の名前とライセンス・F9 の積み残し」](../../docs/superpowers/plans/2026-12-05-server-release-wide-fixes.md) の D1・E3・§1.2〕: 疑似サーバの保存の枝の前〔`AccessClass.as:449`〕で、練習とチャレンジ〔要求の partydata の AREA が 998・999〕の savelog を受け、保存の処理をせず mso を変えず、応答のキャラ・パーティー・quest・持ち物を今の mso の値にする〔原作は `:453` で TypeError #1010〕。街のログの 5 件〔同 plan の D1・§1.3。ほかにリプレイのログの `:1089`・`:1182`・`:1440` を直す〕: リプレイのログの階の写しに、階の中でザイーガが売った品の列 `zitem` を足し〔mapload の写しは `""`〕、疑似サーバの zaeega の枝の終わり〔`AccessClass.as:779`〕が応答の品を今の階の写しの列の後ろへ足し、graveload・loadlog の応答の `zitem` をログの写しの列にする〔再生の街のザイーガが同じ順に落とす〕。街の地図をもう読んだ後に mapload を送らずに作り直す 2 か所〔`PlayScreen.as:677` の街の階・`:704` の倉庫へ下りる道〕で、`mapLoad` の宣言の行〔`:616`〕に足した `replayFloorSet` が、mapload の写しと同じ形・同じ出どころの写し〔`getSaveData` の chara・party・quest・item・PC のキャラ・`map_name`。地図の欄は前の写しの物〕を置き場へ直接書く〔`PlayScreen.as:8` の import の行へ `flash.net.SharedObject` を足す〕）。1 か所ずつの確かめは [Godot での起動の plan](../../docs/superpowers/plans/2026-12-01-as3-transpiler-godot-launch.md) §6 の Task 2 の記録（15 件目は Task 6 ラウンド1 の記録。アカウントは上の plan §6 の Task 5 の記録）。`new Sound(url)` は、Runtime の `Sound` の `URLRequest` を取る構築（同 plan の Task 5）で生成する。
- CLI（写しを見るとき）: `py tools/As3Transpiler/source_fixes.py apply --fixes <一覧> --source-dir <入力> --output <無い置き場> [<ファイル> ...]`（ファイルを渡すと、そのファイルの差分だけを当てる）。
- テストは自分の一覧を渡す（`tests/diagnose/source-fixes.txt`）。当てた生成物の意味は `SourceFixTests`（原作の一覧を当てた原作の関数を小さいクラスへ入れて、生成・コンパイル・実行する）。

## 診断

- 診断は、コード・原文の位置（source・行・列）・詳細・文言を持つ（`Translation/Diagnostics.cs`）。生成器は、未対応の構文・解決できない名前・Runtime に無い Flash のメンバーを診断にし、文の単位で回復して残りの診断を集める。診断のあるファイルは生成物を持たない。
- 入力の誤り（`Input.*`）は回復せず、全体を失敗にする（即時失敗）。
- Runtime に無い型は、使った箇所（宣言型・基底・`new`）だけを `ExternalApi.UnregisteredType` で診断し、その宣言を動的な値として扱う（その先のメンバーを 1 つずつ診断しない）。

### 診断コードの一覧

設計 §4.8 の表と同じ（正本は `Translation/Diagnostics.cs` の `DiagnosticCodes`。`DiagnosticCodeTests` が設計の表との一致を確かめる）。「※即時」は、回復せずに全体を失敗にするコード。

| 大分類 | コード | 文言（X は名前） | 詳細 | 備考 |
|---|---|---|---|---|
| 入力の誤り | `Input.SourcePath` | ※即時。sourceには相対パスが必要です。／sourceの文字を扱えません。 | source | — |
| 入力の誤り | `Input.AstContract` | ※即時。AST契約が異なります。（`schemaVersion`・`functionBodies`・`sourceLineCount`） | — | — |
| 入力の誤り | `Input.ParserDiagnostic` | ※即時。frontend（Royale）の診断の文言（全件）／診断付きASTは生成できません。 | Royale の問題クラス名 | — |
| 入力の誤り | `Input.SourceHash` | ※即時。原文SHA256が不正です。／sourceTextSha256が欠落または不正です。原文を再解析してください。 | 項目名 | — |
| 入力の誤り | `Input.DuplicateClass` | ※即時。クラス名が重複しています: X | クラス名 | — |
| 入力の誤り | `Input.DuplicateOutputName` | ※即時。出力ファイル名が大文字小文字を区別せずに重複します: X.g.cs | 出力名 | — |
| 入力の誤り | `Input.InheritanceCycle` | ※即時。継承が循環しています: X | クラス名 | — |
| 入力の誤り | `Input.ScriptGlobals` | ※即時。宣言のない裸の名前の一覧の行は「ファイル 名前」の 2 語です。／…一覧に同じ行が重複しています: F X／…一覧のファイルが、入力（変換の対象）にありません: F／…一覧の名前が、宣言のない裸の名前として使われていません: F の X | 行の語・`ファイル`・`ファイル 名前` | 位置は一覧のファイル名と行（§4.7。段1 Task 4 ラウンド5） |
| 宣言 | `Declaration.SingleClass` | 単一クラスが必要です。 | クラスの数 | クラスを取り出せないファイルは生成物を持たない |
| 宣言 | `Declaration.NamedPackage` | 名前付きpackageは未対応です。 | package 名 | 原作では `mx/` だけ（分類 Flex は診断しない） |
| 宣言 | `Declaration.PackageItem` | import 以外のパッケージ直下の宣言は未対応です。 | NodeID | — |
| 宣言 | `Declaration.Inheritance` | 未対応の基底指定です。（基底が識別子でない） | NodeID | — |
| 宣言 | `Declaration.NonPublicClass` | publicクラスだけ対応します。 | 名前空間 | — |
| 宣言 | `Declaration.FileName` | クラス名とファイル名が一致しません: X（ファイル名） | クラス名 | — |
| 宣言 | `Declaration.Metadata` | Embed 以外のメタデータは未対応です。／メンバーのメタデータは未対応です。 | タグ名 | クラスの Embed は生成物へ含めず、ヘッダに記録する |
| 宣言 | `Declaration.NameConflict` | クラス名と同名のメンバーは未対応です: X | 名前 | C# は、型と同じ名前のメンバーを持てない |
| 宣言 | `Declaration.Const` | constは未対応です。 | 名前 | 原作に 0 件 |
| 宣言 | `Declaration.DuplicateMember` | 同名のメンバーが重複しています: X | 名前 | — |
| 宣言 | `Declaration.DuplicateLocal` | 同じ名前のローカルの宣言型が違います: X（A と B）／引数の名前が重複しています: X | 名前 | 同じ宣言型の同名の var は1つにする |
| 宣言 | `Declaration.UnsupportedMember` | 未対応のメンバーです。 | NodeID | — |
| 宣言 | `Declaration.NoBody` | 本体のない関数は未対応です。 | 名前 | — |
| 宣言 | `Declaration.Access` | 未対応のアクセス修飾です。 | 名前空間 | public・private・protected・internal 以外 |
| 宣言 | `Declaration.Override` | overrideする基底メソッドがありません: X | 名前 | 基底が Runtime の型のときは、上書きできる（virtual の）公開のメソッドが要る |
| 言語規則 | `LanguageRule.UnsupportedNode` | 未対応ノード: X | NodeID | 受理する NodeID は、原作の集計の全種（E4X の `E4XFilterID`・`Op_AtID` を含む。段1 Task 4 ラウンド3）に、`FinallyID` を足したもの（可変長の引数 `ArgumentRestID` は入らない）。出現ごとに報告し、それを含む文は追加の診断なしに捨てる |
| 言語規則 | `LanguageRule.AstShape` | 未対応のAST形状: X（期待: Y）／式の位置では未対応のノードです: X ほか | NodeID・宣言型 | 受理する NodeID の、想定していない形 |
| 言語規則 | `LanguageRule.Identifier` | 未対応の識別名: X | 名前 | 文字・数字・下線以外を含む名前、`__as3_` で始まる名前、`_` だけの名前（生成物は式文の値を C# の破棄 `_ = 式;` へ捨てる。同じ名前の変数があると代入になる） |
| 言語規則 | `LanguageRule.OptionalParameter` | 引数の既定値は、C# の定数にできるリテラルだけ対応します。／省略できる引数の後の必須の引数は未対応です。／override の引数の既定値が基底と違います: X | `宣言型 NodeID`・引数名・メソッド名 | 原作の既定値は int の引数の整数リテラルだけ。既定値の違う override は原作に 0 件（§4.5） |
| 言語規則 | `LanguageRule.SuperCall` | super() はコンストラクターの本体だけ対応します。／super.メソッド() の呼出しは未対応です。 | 名前 | 原作に 0 件 |
| 言語規則 | `LanguageRule.FieldInitializer` | 定数リテラル以外のフィールド初期化式は未対応です。 | `宣言型 NodeID` | 原作は定数だけ（§4.5） |
| 言語規則 | `LanguageRule.AssignmentTarget` | 代入できる左辺が必要です。／メソッドへは代入できません: X／型・最上位の名前へは代入できません: X | NodeID・名前 | 型・最上位の名前への代入は、宣言のない裸の名前の一覧に同じ名前があっても診断（代入先は読取りと同じ順で引く。§4.7。段1 Task 5 修正ラウンド1） |
| 言語規則 | `LanguageRule.Literal` | 不正な数値です。／不正なBooleanです。 | リテラルの値 | — |
| 言語規則 | `LanguageRule.ArgumentCount` | 引数の個数が一致しません（X: a〜b個に c個）。／変換の関数は引数1個だけ対応します: X ほか | 呼出し先の名前 | 入力のクラスのメソッド・コンストラクター |
| 言語規則 | `LanguageRule.ClassCast` | この型の名前の呼出し（変換）は未対応です: X | 型名 | 最上位の型（Array・Date・XML ほか）の呼出しは型ごとに意味が違う。原作のキャストは数値・String・Boolean・入力のクラスだけ |
| 言語規則 | `LanguageRule.UnsupportedExpression` | 原作に無く、規則を置いていない式の形（入力のクラスの静的アクセス・静的メソッドの値・数値でない型の増減・値として使う int と uint の格納先の前置の増減〔§4.3〕・is の右辺がクラスでない・フィルターの述語の中のローカルでない名前と匿名関数・入れ子のフィルター・述語の外の `@名前`・宣言のない裸の名前の増減と呼出しと for-in の変数 ほか） | 形の名前 | — |
| 外部 API | `ExternalApi.UnregisteredType` | Runtime に無い型です: X | AS3 の単純名 | 使った箇所（宣言型・基底・new）で数える |
| 外部 API | `ExternalApi.UnregisteredMember` | Runtime に無いメンバーです: T.X／Runtime に無い静的メンバーです: T.X／Runtime に、この引数の数で呼べるものがありません: T.X（引数 n 個） | `型.名前`（引数の数が合わないときは `型.名前/n`） | 解決できない裸の名前（Runtime の `AsGlobal` に無い最上位の関数・別の関数で `var` 宣言された名前を含む。宣言のない裸の名前の確認済みの一覧にある名前は、診断にせずスクリプトのグローバルとして生成する。一覧に無い名前は、代入があっても診断で、代入先の診断は詳細の末尾に「（裸の名前への代入）」が付く。dynamic なクラスの裸の名前も同じ。§4.5・§4.7）と、dynamic でない入力のクラスの実体の宣言のない名前は、継承の鎖の先に Runtime の型があれば、その型のメンバーとして数える（段1 Task 4 ラウンド2 で、名前の一覧と「ファイルのどこかに `var` があるか」による分類をやめた） |
| 外部 API | `ExternalApi.UnregisteredConstructor` | Runtime に、この引数の数で呼べるものがありません: T（引数 n 個）／継承する Runtime の型に初期化の本体がありません ほか | `型/n`・`型.__as3_construct/n`・`型(FlashEnvironment)` | 構築の分離（plan §3 の契約 6・7）を含む |
| 外部 API | `ExternalApi.AmbiguousMember` | Runtime の同じ名前のメンバーから選べません: T.X | `型.名前` | 引数の数が同じ多重定義 |
| 外部 API | `ExternalApi.WriteOnly` | 書込み専用のメンバーは読み取れません: X | `型.名前` | — |
| 外部 API | `ExternalApi.ReadOnly` | 読取り専用のメンバーへは代入できません: T.X | `型.名前` | — |
| 外部 API | `ExternalApi.UnresolvedIdentifier` | 解決できない名前です: X／解決できないメンバーです: T.X | 名前（代入先は末尾に「（裸の名前への代入）」） | ローカル・メンバー・型・最上位の名前のどれでもなく、宣言のない裸の名前の確認済みの一覧にも無く、継承の鎖の先に Runtime の型もない（鎖の先に Runtime の型があるクラスの、一覧に無い宣言のない裸の名前は、`UnregisteredMember` の `基底.名前` に出る） |

## 全ソースの診断と進捗表（`diagnose.py`）

1. 原作の全ソースの写しに入力の差分の一覧を当て（「入力の差分の一覧」）、写しを fresh に解析する（frontend の `survey`）。
2. 生成器の `diagnose`（一覧つき）で全ファイルの全診断を集め、生成に成功したファイルの C# を `GeneratedAll/` へ書く。
3. **コンパイル閉包**（生成成立のうち、参照する入力クラスのファイルが推移的に全部生成成立のもの）だけを、Runtime と一緒に 1 回ビルドする（`GeneratedAll/As3Transpiler.GeneratedAll.csproj`。閉包の外の生成物の一覧 `outside-closure.txt` を csproj が読んでビルドから外す）。C# のコンパイラーは、宣言の段階のエラーが 1 件でもあるとメソッドの本体のエラーを報告しないので、閉包の外を入れない。
4. 生成器の `stubs` で未実装の印を集める。
5. 機械可読の結果（`schemaVersion = 2`）と進捗表を書く（失敗したときは、どちらも書かない）。

結果の JSON:

| 項目 | 内容 |
|---|---|
| `fingerprints` | 入力の指紋: `sourceManifestSha256`・`sourceFileCount`・`sourceLineCount`（差分を当てた写しのもの）、`frontendBridgeSha256`・`frontendDependenciesSha256`・`frontendDriverSha256`、`generatorSourceSha256`・`runtimeSourceSha256`・`aggregationSourceSha256`（`diagnose.py`・`source_fixes.py`・生成物の csproj）、`scriptGlobalsSha256`（生成器へ渡した一覧）、`sourceFixesSha256`（当てた入力の差分の一覧） |
| `sourceFixes` | 当てた差分（一覧の順）: `kind`・`source`・`line`・`lines`（行の数） |
| `files` | 生成器の `diagnose` のファイルごとの項目（`scriptGlobals` を含む）に、`closure`（コンパイル閉包か）・`compiled`（コンパイル成立か）を足したもの。`diagnostics` には、ビルドのエラー（コード `Compile.Error`）が生成器の診断の後に続く |
| `stubs`・`partialStubs` | 生成器の `stubs` の結果（完全な印: 型・メンバー・理由、部分の印: 型・メンバー・形） |

進捗表（`docs/coverage/As3Transpiler.md`。手編集しない）の節: 入力の指紋、分類ごとの集計（Logic・資産・AccessClass を別の行）、診断コードごとの集計と詳細の上位、コンパイルのエラー（閉包の外の生成物・CS の番号ごと・文言の上位）、未実装の印（完全・部分。型ごと）、Embed、宣言のない裸の名前、入力の差分、定義、限界。同じ入力と同じ版から同じ内容になる（日付・時間は入れない）。

- **生成成立:** 生成器の診断が 0 件で、生成物がある。
- **コンパイル成立:** コンパイル閉包のうち、自分と推移的な参照先にビルドのエラーがない。

## 追跡生成物（`Generated/`）

git で追跡する生成物は `Generated/MTrandom.g.cs` だけ（設計 §4.1）。`As3Transpiler.Generated.csproj` が、Runtime（`As3Transpiler.Runtime`）を参照する別のアセンブリ `As3Transpiler.Generated` へコンパイルし（`ProjectLayoutTests`。テストのプロジェクトが参照する）。分ける前は、手書き版のテストが原作の MTrandom と手書きの `Mt19937MapRandom` を比べるのに使っていた。手で編集しない（`regenerate.py check` が fresh 再生成とのバイトの一致を確かめる）。

## Probe

原作3クラス（`Effect`・`CloseButton`・`WindowBase`）の生成物を、原作の所有者（`PlayScreen.mainFunc`）の順で駆動して意味を確かめる回帰（試作の設計書 `specs/2026-10-06-as3-window-poc-design.md`・経路調査 `references/2026-10-06-as3-window-poc-route.md`。どちらも手書き版のリポジトリの `docs/superpowers/` にある）。期待値（座標列・記録の順・画素の指紋）は、原作の式と経路調査の格納規則を別実装（Python）で計算したもの。

### 生成物と親

- 3クラスの生成物は追跡しない。テストは、原文を fresh に解析 → 生成 → メモリ上でコンパイルする（`tests/WindowProbeFixture.cs`）。3クラスが参照する入力クラスは、互いのほかは `PlayScreen` だけ（クラスの値 `myparent.constructor == PlayScreen`）なので、Probe の代わりの型 `As3Transpiler.Generated.PlayScreen`（`[As3Package("")]`）を、生成器へ Runtime より先に渡して解決する（`new Translator(Probe のアセンブリ, Runtime のアセンブリ)`）。
- 親（`ProbeParent`）は動的な値として生成物へ渡す。生成物は名前でメンバーを解決する（`img`・`mouse_flag`・`Main.imgs.effect`・`myPC.mouse_x`・`myPC.die_flag`・`myPC.button_flag`・`snds.sndPlay`・`myFont.TextBmp`）。親が PlayScreen かどうかは、実体の型のクラスの値で決まる（代わりの型 `PlayScreen` か、別親 `ProbeOtherParent`）。
- ホスト（`WindowProbe`）は生成物を静的に参照しない。`WindowProbeOptions.WindowClass` で WindowBase のクラスの値を受け取り、`AsOps.Construct`・`Set`・`Call` で駆動する（構築は `MenuWindow.as:18-25` の順: 構築 → `myparent` → `windowSet`）。

### 所有者契約（1 ロジックフレーム。`WindowProbe.RunFrame`）

原作 `PlayScreen.mainFunc` の 1 反復（play_speed = 1）のうち、共通窓の所有者に必要な順序だけを持つ。

| 順 | ホストの処理 | 原作 | 記録 |
|---|---|---|---|
| 1 | フレーム番号を進める | — | `FrameBegan` |
| 2 | `mouse_x:int = stage.mouseX`・`mouse_y`、over = false、`mouse_flag = ms_flag` | `PlayScreen.as:1289-1292` | `InputCaptured` |
| 3 | 親 img を固定色で塗る（ホスト独自） | マップ描画 `:1469`・`:1489` の位置 | `FillRectCall` |
| 4 | PC へ座標を転記 → `button_flag = true` | `PlayerChara.as:62-63` → `PlayScreen.as:1647` | `PcInputTransferred`・`ButtonFlagWritten(true)` |
| 5 | 先行 UI の over を加算 | `:2151` | `OverAggregated(PrecedingUi, …)` |
| 6 | 窓が無ければ要求で生成（その回は更新しない）。有れば `moveBase` を呼び、true なら窓の over を加算、false ならその回に参照を外す | `:2153-2165`、menuFrame `:2236-2249` | `WindowCreated`、または（`WindowRequestIgnored`）→ `MoveBaseCalled` → 生成物の描画ほか → `MoveBaseReturned` →（`OverAggregated(Window, …)`・`WindowReleased`） |
| 7 | 生成要求を消す | `:2166-2168` | — |
| 8 | over なら `button_flag = false` | `:2196-2199` | `ButtonFlagWritten(false)` |
| 9 | カーソルを over なら BUTTON、そうでなければ AUTO | `:2211-2220` | `CursorWrite` |
| 10 | — | — | `FrameEnded` |

所有者は `moveBase` の戻り値だけで窓の継続と参照の解除を決め、押離判定・移動・閉鎖条件・描画は生成物に任せる。記録（`Probe/ProbeRecords.cs`）は、Runtime の記録と同じ環境の 1 列に発生順で並び、フレームごとに `TakeRecords` で取り出す。

ホスト独自の処理: 描画前の親 img の固定色塗り（`0xFF204060`。原作ではマップ描画が先行する位置）、存在中の窓への生成要求の無視、素材の格納値への戻し（非乗算 RGBA8 から `ceil(p*a/255)`）、`snds` は要求の記録だけ、`myFont` は供給した固定画像から呼出しごとに新しい画像を返す。持たないもの: リプレイによる入力の上書き、`deadEffect` による窓処理の停止、`Main.out_flag`、MenuWindow の項目。

## GodotHost（Godot）

`GodotHost/` は、全ファイルの生成物（`GeneratedAll/`）の `Main` を、Host（Flash Player の役。純粋 .NET）で Godot 4.7.2 .NET の上に動かすプロジェクト（[Godot での起動の設計](../../docs/superpowers/specs/2026-12-01-as3-transpiler-godot-launch-design.md) §6・[plan](../../docs/superpowers/plans/2026-12-01-as3-transpiler-godot-launch.md) の Task 7）。

| 場所 | 内容 |
|---|---|
| `project.godot`・`Main.tscn`・`As3Transpiler.GodotHost.csproj` | 名前 Inishie Dungeon Godot（`config/name`。窓の題・`user://` の場所・書き出した macOS の `.app` の中の名前と表示名）・アイコン `icon.svg`（`config/icon`）・窓 960×720（ステージ 480×360 の 2 倍。手で大きさを変えられない）・物理 30Hz・画素の拡大は最近傍・描画は垂直同期（Tick の後の描画で中間の絵をはさむ: 「表示の補間」）。C# は Host・Runtime・`GeneratedAll` をプロジェクトで参照する（生成物は静的に参照せず、`Main` を名前で引く: 生成物が無くてもビルドでき、起動で案内して止まる） |
| `HostMain.cs` | 時計（物理の 1 回 = `HostTick.Run` 1 回）・Godot の入力と窓の信号の取り込み（`InputQueue` へ）・画面（合成の画素の Texture〔描画ごとに今の絵か中間の絵を選ぶ。広い絵は世界の層・画面の層・上の世界の層〕・文字・カーソル・止まった所）・保存（`FileSave`）・終わり方・遊びの記録の配線（`PlayRecord` へ） |
| `GodotAudio.cs` | 音の口の Godot の側（`AudioSchedule` の更新を `AudioStreamPlayer` へ写す） |
| `TextLayer.cs` | `ComposedText`（Runtime が描かない TextField の文字）を画素の上に描く。AS3 が作った入力欄は字の幅の位置に 1 字ずつと範囲の選択・キャレット |
| `AppTranslocation.cs` | macOS が写して動かしている `.app`（App Translocation）の元の `.app` のパスを、Security.framework の `SecTranslocate…` で取る（P/Invoke。書き出した macOS でだけ呼ぶ。「基準の場所」） |
| `Logic/*.cs` | Godot に依らない部分（`StageView`・`HostKeys`・`HostSettings`・`FlashKeys`・`InputQueue`・`HostTick`・`HostArgs`・`AudioSchedule`・`StageOutput`・`StageReport`・`PlayRecord`・`DisplayPacing`・`InterpolationIndicator`・`BaseLocation`・`ExternalUrl`）。tests も同じソースをコンパイルする |
| `icon.svg` | アイコン（原作に由来しない。16×16 の升の暗い地に、白のドット絵の字「ID」。字は矩形のパス。256 px で描く）。窓・タスクバー（実行中）と、書き出しの exe・`.app` のアイコン（「書き出し」）。Godot が作る `icon.svg.import` は追跡しない（既定の import） |
| `export_presets.cfg`・`As3Transpiler.GodotHost.sln` | 書き出しのプリセット `Windows Desktop`・`Linux`（x86_64・.NET。pck を実行ファイルに埋め込む）・`macOS`（universal・ad-hoc の署名。zip へ）（「書き出し」）と、Godot の C# の書き出しが要求する sln（無いと C# を書き出さず、警告の扱いで終了 0 になる） |

```powershell
py tools/As3Transpiler/diagnose.py                                           # GeneratedAll/ の生成物（追跡しない）を作る
dotnet run --project tools/As3Transpiler/Extract -- --root . --no-wait       # 資産（assets/・bgm/）を書く（「抽出の道具」）
dotnet build tools/As3Transpiler/GodotHost/As3Transpiler.GodotHost.csproj    # C#・生成物の変更の後に 1 回
godot --path tools/As3Transpiler/GodotHost                                   # 窓で起動（× で閉じる）
godot --headless --path tools/As3Transpiler/GodotHost -- --quit-at=400 --shot-at=300   # ヘッドレスの判定
godot --path tools/As3Transpiler/GodotHost -- --save-dir=<保存> --record=<記録>        # 遊びの記録をつけて窓で起動（記録の場所は起動ごとに新しく）
godot --path tools/As3Transpiler/GodotHost -- --interpolate=off                     # 表示の補間を切で窓で起動（設定の値に依らない。F8 で入り切り）
```

- **基準の場所（`BaseLocation`。plan「配布物」§1.1、plan「Linux・macOS 対応」§1.3）:** 資産・BGM・データを読む所。書き出した実行ファイル（`OS.HasFeature("template")`）では実行ファイルのフォルダ（配布物を展開したフォルダ。macOS は `<名前>.app/Contents/MacOS` なので、その `.app` のあるフォルダ）、`godot --path` で動かすときは `res://` から 3 つ上（リポジトリのルート）。書き出した macOS で、見かけの基準の場所に資産（`assets/images` と `assets/sounds`。`BaseLocation.HasAssets`）が無いときだけ、隔離の印の付いた `.app` を macOS が読み取り専用の別の場所へ写して動かしているか（App Translocation）を `AppTranslocation`（Security.framework の `SecTranslocateIsTranslocatedURL`・`SecTranslocateCreateOriginalPathForURL`。公開の API でないので要るときだけ呼ぶ）で調べ、写されていれば元の `.app` の中の実行ファイルのパス（`BaseLocation.InApp`）で決める（基準の場所は元の `.app` のあるフォルダ。関数の失敗と、関数・ライブラリが見つからないときは起動の誤りで止まる。plan「Linux・macOS 対応」§1.10）。起動のログの `[起動] … 基準の場所 <場所>` に出る（関数を呼んだときは、写されていたかと元の `.app` も）。
- **書き出し（`export_presets.cfg`。plan「配布物」§1.5、plan「Linux・macOS 対応」§1.5）:** `release.py`（「配布の zip」）が `godot --headless --path tools/As3Transpiler/GodotHost --export-release <プリセット> <出力>` で書き出す（Godot 4.7.2 .NET 版の export テンプレートが要る）。C# は自己完結の publish（.NET のランタイム・GodotSharp・Host・Runtime・生成物の DLL と pdb）。`Windows Desktop`（x86_64）は `InishieDungeon.exe`（pck を埋め込む）と `data_As3Transpiler.GodotHost_windows_x86_64/`、`Linux`（x86_64）は `InishieDungeon.x86_64`（pck を埋め込む）と `data_As3Transpiler.GodotHost_linuxbsd_x86_64/`。`macOS` は zip（`InishieDungeon.zip`。Windows からは `.app` のままでは実行の権限が付かない）へ書き出し、中は `Inishie Dungeon Godot.app/`（名前は `config/name`。表示名〔`CFBundleName`〕も）の `Contents/MacOS/Inishie Dungeon Godot`・`Contents/Resources/Inishie Dungeon Godot.pck`・`Contents/Resources/icon.icns`・`Contents/Resources/data_As3Transpiler.GodotHost_macos_arm64/`・`_macos_x86_64/`。macOS は universal（公式のテンプレートは universal だけ。C# も arm64 と x86_64 の 2 つ）・Built-in の ad-hoc の署名（`codesign/codesign=1`・`disable_library_validation`。`release.py` が rcodesign で署名し直す: 「配布の zip」）・公証なし・bundle identifier `local.inishiedungeon.godothost`。macOS の書き出しには `project.godot` の `textures/vram_compression/import_etc2_astc=true` が要る。**名前とアイコン（[plan「疑似サーバの仮の応答・配布物の名前とライセンス・F9 の積み残し」](../../docs/superpowers/plans/2026-12-05-server-release-wide-fixes.md) §2）:** Windows の exe の製品名・説明は `application/product_name`・`application/file_description`（Inishie Dungeon Godot。版は 1.0.0.0）、アイコンは `config/icon`（`icon.svg`）から Godot が作る（Windows は exe の資源の ICO〔16〜256〕。Godot 4.7.2 は外の道具〔rcedit〕を使わず自分で書く: `platform/windows/export/template_modifier.cpp`。macOS は `.app` の `icon.icns`〔16〜1024〕）。大きさを変えるのは最近傍（`application/icon_interpolation=0`。ドット絵なので）。窓のアイコンは、Godot が `config/icon` のファイルそのものを `exclude_filter` に依らず pck に入れ（`get_forced_export_files`）、起動で読む。書き出した exe も同じ引数（`--headless`・`-- --quit-at=N` ほか）で動く。書き出した exe は GUI の exe でログが見えないので、起動の誤り（終了コード 2）は、窓のあるとき（ヘッドレスでないとき）同じ案内を `OS.Alert` でも出してから終える。`user://` は Windows `%APPDATA%\Godot\app_userdata\Inishie Dungeon Godot\`（`godot --path` と同じ）・Linux `~/.local/share/godot/app_userdata/Inishie Dungeon Godot/`・macOS `~/Library/Application Support/Godot/app_userdata/Inishie Dungeon Godot/`。
- **資産:** 基準の場所の `assets/images/`・`assets/sounds/`（抽出の道具が書く。追跡しない）を Host の `FileAssets` が読む。`res://` の外なので Godot の import を通らない（import の手順は要らない）。無ければ起動で抽出の道具を案内して止まる（終了コード 2）。BGM は基準の場所の `bgm/audiostock_*.mp3`（抽出の道具が OST.zip から書く。追跡しない）を読む（無くても動く。BGM が鳴らないだけ）。データは基準の場所の `data/`（追跡する）。
- **毎 Tick（物理 30Hz の 1 回。`HostTick`）:** 溜めた入力の列で `RunFrame` → そのフレームの Error・trace をログへ → 音の口の更新 → カーソル（`Mouse.cursor` の auto は矢印、button は手）→ 表示リストの変化をログへ → `DisplayComposition.ComposeStageWithTexts`（今の絵）→ 中間の絵（補間が切の Tick は無い）と広い絵。HostMain が音の再生・カーソル・文字を写し、画素の `ImageTexture` は描画で今の絵か中間の絵を選んで写す（「表示の補間」）。Runtime の合成は `stage.quality` が low のときだけ実装してあるので、low になる前（`Main` の構築が `Main.as:212` より前で AS3 の Error で抜けたとき）は、その部分の印で止まる（ホストで飛ばさない）。AS3 の delta を掛けない。
- **窓:** 窓に収まる最大の整数倍で中央に置き、余白は黒。窓の大きさは手で変えられない（遊びの最中に誤って変わらないように）。**F10** で窓を次の整数倍にして画面の中央へ置き（1 倍 → 2 倍 → … → 画面の使える範囲に枠ごと収まる最大 → 1 倍）、**Alt+Enter** で全画面と窓を切り替える（全画面も最大の整数倍で中央。全画面の間の F10 は何もしない）。広い絵（F9）は、マップの絵（世界の層）だけを同じ置き場へ引き伸ばし（マップの絵の倍率 = 窓の倍率 ÷ 範囲の倍率。整数ならくっきり、整数でなければなめらか）、UI（画面の層）と文字は窓の倍率のまま上に重ねる（床の品のドラッグ中の絵・乗せた絵・白枠〔上の世界の層〕は、マップの絵と同じ置き場・倍率で画面の層の上）。（設計 §6「窓の拡大」）
- **ホストのキー（`HostKeys`。設計 §6「ホストのキー」）:** F8（表示の補間の入り切り）・F9（マップの表示範囲の次の段）・F10（窓の次の整数倍）・F11 と F12（fps の表示。F12 は macOS のため: F11 は macOS の「デスクトップを表示」が取る）・Alt+Enter（全画面）はホストが取り、Host へ渡さず、遊びの記録にも入らない。**F8**（[plan「補間の F8 の切り替えと AOT の検討」](../../docs/superpowers/plans/2026-12-06-interp-toggle-aot.md)）は、表示の補間を入り切りし（次の Tick から。「表示の補間」）、ステージの上の中央に「補間 入」・「補間 切」を 2 秒出す（続けて押すと最後の状態を出し直す。`Logic/InterpolationIndicator.cs` の `InterpolationNotice`）。ログに `[ホスト] F<n> 表示の補間 入・切（F8）`（n は新しい状態で回す最初の Tick）を書く。**F9** は、今の窓の倍率で選べる段（`Host/ViewRange.cs`。段 0〜3 = 1・4/3・3/2・2 倍の範囲。2 倍の窓では段 0 と段 3）を大きい方へ循環し、窓の倍率が変わって今の段が選べなくなったら選べる段へ下げる（`Logic/ViewLevelControl.cs`）。毎フレームの頭に、ゲームの側の `Main.view_level`（意図差分）が今の段と違えば、段のキー（keyCode `240 + 段` の KEY_DOWN）を入力の列へ足す（2 フレーム目から。これは遊びの記録に `key` の行で残る）。原作のリプレイの再生中（`myPlayScreen.replay_flag`）は足さず F9 も効かない: 段はログの段の字で決まり、表示もその段（今の窓の倍率で選べない段でも、その段の広い絵を引き伸ばして出す。照準と再生のカーソルが合う）。再生が終わると今の段を送り直す（[plan「原作のリプレイ」](../../docs/superpowers/plans/2026-12-05-original-replay.md) §1.4）。段が 0 でないダンジョン・街の Tick は、UI は今の大きさのまま、マップの見える範囲を広げて出す（広い絵。「表示の補間」。[plan「マップの表示範囲を広げる（F9）」](../../docs/superpowers/plans/2026-12-03-wide-map-view.md)。タイトル・図鑑・プレイログほかは今の表示）。**F11**・**F12** は、ステージの左上に fps（1 秒に新しい絵を Texture へ写した回数。`_Process` で前と違う絵を出した回数を 1 秒の区切りごとに数え直した値: `PictureRate`。補間が入なら 60Hz の画面で約 60、切なら約 30）を出す・消す。
- **ホストの設定（`HostSettings`。設計 §6「ホストの設定」）:** 窓の倍率・全画面か・マップの表示範囲の好みの段・fps の表示・表示の補間（既定は入）を、変えるたびに `user://host-settings.json`（Windows では `%APPDATA%\Godot\app_userdata\Inishie Dungeon Godot\`）へ書き、次の起動で戻す（起動の引数 `--interpolate=off` があれば補間は切で始めるが、設定の補間を書き換えるのは F8 だけ）。ヘッドレスでは読まない・書かない。
- **表示の補間（[plan「GodotHost の 60fps 表示」](../../docs/superpowers/plans/2026-12-02-godot-host-60fps.md)。設計 §6「表示の補間（GodotHost の分）」）:** 既定は補間が入。Host の `DisplayInterpolation` を記録の口に付け、`HostTick` が今の絵と中間の絵（前と今の Tick の間）を返す。描画ごとに `DisplayPacing` が選び、Tick の後の最初の ⌊R ÷ 60⌋ 回（R は起動のときの画面のリフレッシュレートを整数の Hz にした物。取れなければ 60。60Hz で 1 回）の描画は中間の絵、残りは今の絵を出す（今の絵は半 Tick 遅れて出る）。文字・カーソルは今の Tick の値、`--shot-at` は今の絵。起動のときは、`--interpolate=off`（`run.cmd --interpolate=off`）があれば切、無ければ設定の値（ヘッドレスは入）。F8 で入り切りし、HostMain が Tick の前に `DisplayInterpolation.Interpolate` へ渡す（次の Tick から効く）。切は、中間の絵を作らず、層の印の無い間（段 0）は記録も検算もしない（段 1〜3 は記録して検算し、広い絵の今を作る。入に戻した最初の Tick は補わない）。記録の口は入り切りによらず付けたまま。起動のログの `[起動] 表示の補間` に、入・切とそれを決めた物（設定・引数・ヘッドレスの既定）が出る。ロジック・乱数・フレームの数・音・入力・遊びの記録は補間の入り切りで変わらない。マップの表示範囲の段が 0 でない Tick は、`HostTick` が広い絵（`TickOutput.Wide`・`WideIntermediate`。設計 §6「広い絵（Host の分）」）も返し、HostMain が今の絵・中間の絵の代わりに同じ選び方で出す（補間の切は広い絵の今だけ）: 世界の層（W×H。階の頭のフェードと死亡画面の暗転は全体に掛かる）を下に、ステージの置き場へ引き伸ばして（`ViewRange.IsCrisp` なら最近傍、ほかは線形）、画面の層（480×360。乗算済みの α を `PremultAlpha` の材質で重ねる）と文字を上に、今と同じ倍率で出す。上の世界の層（W×H。ある Tick だけ）は、画面の層の上・文字の下に、世界の層と同じ置き場・倍率・フィルタで、画面の層と同じ材質で重ねる。`--shot-at` は広い絵の Tick でも今の絵（480×360）。
- **入力（`InputQueue`）:** マウスの位置は窓の座標を拡大の逆の floor でステージの整数へ戻して `PointerMoveInput`（ステージの外も寄せない。前に溜めた位置と同じなら足さない）、左ボタンの押離はその位置を先に足してから `PointerButtonInput`、窓へ入る・出るを `PointerPresenceInput`、キーを Flash の keyCode の `KeyInput`（`FlashKeys`。原作が見るキーは原作の keyCode、ほかは 0〔手書き版の表と同じく Shift・Ctrl・Enter・Tab も写すが、原作は見ない。入力欄の編集の Home・End も写す〕。OS の自動リピートも KEY_DOWN。charCode は Godot の `InputEventKey.Unicode`〔打った字。字の無いキーは 0〕。貼り付けのキー〔Ctrl+V〕は、編集できる欄にフォーカスがあるか、同じ Tick に溜めた列に左の押下か Tab の押しがあるときだけ OS のクリップボードを読み、その中身の `ClipboardInput` をキーの前に足す）、窓のフォーカスを `ActivationInput`、マップの表示範囲の段の変更を段のキーの `KeyInput`（`ViewLevel`。keyCode `240 + 段` の KEY_DOWN だけ）。届いた順に溜め、次の `RunFrame` の Idle の段で Host が配る。
- **文字:** `ComposedText` を、枠の内側の余白 2 px（Ruffle `edit_text.rs` の GUTTER）・揃え・行の間・折り返しで描く。改行は `\n`・`\r` の 1 文字ずつ（`\r\n` は 2 つ。Ruffle の配置と同じ）。原作のフォント 6（ＭＳ ゴシック。機器のフォント）は Windows の `MS Gothic` を `SystemFont` で引き（字形の埋込みのビットマップを使う）、1 倍の大きさの字形を最近傍で拡大する。無ければ起動のログに書き、Godot の既定のフォントで描く。AS3 が作った入力欄（ひみつのコードほか。書式の font "ＭＳ　ゴシック" も `MS Gothic`）は、Runtime の字の幅（`ComposedText.Advances`。押した所のキャレットの位置と同じ置き方）の位置に 1 字ずつ置き（太字は 1 px 右へずらして重ねる）、フォーカスのある欄に範囲の選択（範囲の字の幅・高さ ascent + descent の黒の背景と白の字。Ruffle の `edit_text.rs` の選択の色）かキャレット（字の色の 1 px の縦の線。1000 ms の周期の前半だけ見せる）を描く。
- **入力欄（[plan「実機プレイで B10 まで」](../../docs/superpowers/plans/2026-12-02-as3-transpiler-play-b10.md) §6 の Task 4・Task 6）:** 押下で当たった入力欄へフォーカスが移り（押した所へキャレット）、欄の外を押すと外れる。フォーカスのある欄へ、字（Ctrl・Alt なし。`restrict`・`maxChars` のとおり）・Backspace・Delete・←・→・Home・End が効き、Tab は欄の間を回す。範囲の選択（押したままの移動・ダブルクリックの語・3 回の押下の行・Shift と移動のキー）・語の単位（Ctrl と移動・消去のキー）・Ctrl+A・C・X・V は Ruffle のとおり（plan の Task 6）。Copy・Cut は OS のクリップボードへも写し、Ctrl+V は OS のクリップボードを読んで貼る（読むのは貼り付け先があるときだけ: 「入力」）（`displayAsPassword` の欄は Copy・Cut をしない）。IME は使わない（原作は `IME.enabled = false`）。
- **音（`AudioSchedule`）:** `Length` は `HostSound.LengthMilliseconds`（Godot の流れの長さを使わない。ヘッドレスの口と SOUND_COMPLETE のフレームを同じにする）、`Load` は `./bgm/` をリポジトリの `bgm/` の mp3 へ（`RecordingAudio` と同じ。無ければ null で、Runtime はその音の `Play` を口へ渡さない）。Godot の再生は、`Play` を受けたフレームの後に、そのフレームの最後の音量で始める。終わりは Runtime と同じ時計と式（`始めた時刻 + 回数 × (長さ − 開始)`）で口が持ち、時計がそこに達したフレームで止める（Runtime が SOUND_COMPLETE を配るフレーム。Tick が実時間より進んでも口の再生が残らず、遅れても回数を超えて鳴らし直さない）。繰り返し（BGM の `play(50,99)`）は開始の位置からの繰り返しの流れで鳴らす。`BGM0`（ADPCM。抽出の道具は書かない）は鳴らさない（無音）。左右（pan）は鳴らし分けない（「限界」）。
- **保存:** `FileSave(user://save)`（`--save-dir` で変えられる）。
- **外のサイト（`navigateToURL`。[plan「原作のリプレイ」](../../docs/superpowers/plans/2026-12-05-original-replay.md) §1.3）:** 渡された URL を `[navigateToURL] F<フレーム> <URL>` の 1 行でログに書き、http・https の絶対 URL（`ExternalUrl`）だけ `OS.ShellOpen` で OS のブラウザで開く。ほかは開かない旨をログに書く。遊びの記録には足さない（ゲームの状態を変えないので、再生は同じフレームで同じ URL をログに書く）。
- **種と今の時刻:** `Math.random` の種は起動の時刻（`--seed` で固定できる）。今の時刻（`new Date()`）は起動の時刻（UTC のミリ秒。`[起動]` のログと記録に書く）+ `getTimer`。墓の文の時刻は、その機械の時間帯の地方時。
- **遊びの記録（`--record=D`。`PlayRecord`。[plan「実機プレイで B10 まで」](../../docs/superpowers/plans/2026-12-02-as3-transpiler-play-b10.md) §3）:** D は無いか空のディレクトリ（中身があれば起動の誤り）。起動のときに保存の場所の直下のファイルを `D/save-start/` へ写し、各フレームの `RunFrame` へ渡す入力を `D/inputs.txt` へ Host/Run の台本の形で書き（貼り付け先のある Ctrl+V で読んだ OS のクリップボードの中身も `clipboard` の行で残る。入力の無いフレームは書かない。先頭のコメントに種・起動の時刻〔今の時刻の口。再生の `--start-time`〕・保存の場所）、終わり（`--quit-at`・窓の ×・止まり）に `end N`（最後に回したフレーム。止まったときは止まったフレーム）を足す。ログはコンソールと同じ行を `D/log.txt` へ。どちらも書くたびに書き出す（強制終了でも残る）。再生は「Host のヘッドレスの実行」。入力欄に打った字と貼った字（パスワードの欄を含む）は記録の `inputs.txt` に残る。原作の trace も要求の値（アカウントの ID・パスワードほか）を `log.txt` に書く（記録を人に渡すときは中身に気を付ける）。
- **ヘッドレスの判定（`godot --headless … -- <引数>`）:** `--quit-at=N`（フレーム N の後に音を止めて自前で終える。`--quit-after` で代えない）・`--shot-at=N`（フレーム N の合成の画素を PNG へ書く。Godot の描画を通さないので文字は入らず、文字の一覧をログに書く）・`--shot-path=P`（既定 `user://shot-F<N>.png`）・`--seed=N`・`--save-dir=D`・`--record=D`・`--interpolate=off`。ログ（標準出力。PowerShell では先に `[Console]::OutputEncoding = [System.Text.Encoding]::UTF8`）は、`[起動]`（資産・フォント・表示の補間の入・切とそれを決めた物〔設定・引数・ヘッドレスの既定〕とリフレッシュレート・種・保存・記録）、`[画面] F<n> <表示リストの上の 2 段>`（変わったときだけ）、`[trace]`、`[AS3 の Error]`（捕まえられなかった AS3 の Error。Host のヘッドレスの実行と同じく、原作の位置と Runtime の位置の行を続ける）、`[写し]`、`[終了]`（画面の型〔TitleScreen・PlayScreen〕・表示リスト・Error の数）、`[補間]`（検算が合う・合わないの変わったフレームと、終わり〔`--quit-at`・窓の ×〕の数え: 補った Tick・今の絵で代えた Tick の数〔手順なし・原点の跳び・検算〕・補間の 1 Tick の平均の時間。補間が切でも書く。`--interpolate=off` は補った Tick 0）。止まった（未実装か AS3 でない例外）ときは `[止] F<n>` と原作の位置・Runtime の位置を書き、画面にも出す（`--quit-at` があれば終了コード 1 で終える）。終了コードは、最後まで回った 0、止まった 1、起動の誤り（生成物・資産が無い・引数の誤り）2。
- **限界:** 左右（pan。原作の `sndPlay2` の `(x − 480) / 480`）を鳴らし分けない（Godot の `AudioStreamPlayer` に左右が無い）。TextField の枠での切り取りをしない。窓へ入る・出るは窓の全体で決める（ステージの外の余白を含む）。ヘッドレスの判定で確かめるのは、表示リスト・Error・止まり・合成の画素で、Godot の描画（Texture・文字）・音・入力の配線は実機確認（plan の Task 8）。

## テスト

- 生成器の規則: 小さい AS3 の入力（`tests/GeneratorCorpus.cs`）を、1 回の frontend の起動で fresh に解析 → 生成 → 実コンパイル（あふれの検査を有効・警告 0）→ 実行して期待値と比べる（`GeneratorRuleTests`・`GeneratorDiagnosticTests`・`GenerationTests`〔原作の MTrandom・MyMath〕）。Flash の型の代わり（`GeneratorStandIn.cs`）を Runtime より先に渡す。期待値は ES3 の節・AS3 の言語仕様・読んだ avmplus の行から作る。
- Runtime: 値の変換・演算子・動的な解決・`AsArray`・`AsVector<T>`・例外と印（`Core*Tests`）、Flash API（`BitmapDataTests`・`GeometryTests`・`DisplayListTests`・`SpriteTests`・`ByteArrayTests`・`RegExpTests`・`HostTypeTests`・`RuntimeBuiltinTests`・`EnvironmentTests`）、集計との突き合わせ（`RuntimeContractTests`: 集計の JSON の型・メンバー・引数の数を反射で比べ、全部の完全な印が未実装の例外になることを確かめる）。
- CLI と診断コード: `DiagnoseCommandTests`・`DiagnosticCodeTests`（設計 §4.8 の表との一致）。
- 入力の差分の一覧（Godot での起動の設計 §5）: `SourceFixTests`（一覧の 15 か所の `fix` と `AccessClass.as:439` の `intent` を当てた原作の関数の意味〔期待値は p-code の命令と原作の行から〕と、アカウントの `intent` の要求ごとの保存と応答〔期待値は plan「実機プレイで B10 まで」§4 の Task 5 の表〕、段のキーの `intent` を当てた `Main.KeyDownFunc`〔240〜243 で `view_level` が変わり、ほかのキーと元の動きは変わらない。原作のリプレイの再生中は変わらない〕、マウスの切り替えの `intent`〔`viewMouse` が `ViewRange.FieldMouse` と同じ値・当てた行と `slotOverCheck` が段 0 で原作の変数を変えず、段 3 で区間ごとの値を読む〕、層の印の `intent`〔段 0 で `fillRect` を足さず、段 3 で区間の頭・HP バー・フェードの前後と、`DeadEffect.moveAction` の mode ごとの暗転・OK・文字の前後へ印を置く〕、HUD へ飛ぶ効果の `intent` を当てた原作の `MagicKompas`・`BagGet`〔`viewUi` が `ViewRange` の表示の位置を UI の座標へ戻した値で `viewMouse` の逆・段 0 は原作の始点と描画のまま・段 1 と 3 は PC の表示の位置から、同じ始点の段 0 と同じに飛び、描画の前に画面・後に世界の印。描画は記録の口で見る〕、ドラッグ中の品の絵の `intent` を当てた `LocateItemSlot.dragView`・`tipView` と `PlayScreen.as:2106` の行〔段 0 は原作の描画のまま・段 1 と 3 は品の絵と属性の絵が `ViewRange.FieldMouse` − 12 へ、前に上の世界・後に画面の印で、xx・yy は元へ戻る。乗せた絵と白枠も上の世界〕、うしの会話の `intent` を当てた `Cow.talkGet`〔うしの姿で会話データが無ければ空の文、あればその文〕、ザイーガの品の `intent` を当てた疑似サーバの zaeega の枝〔種ごとの品が、手書き版の Wiki 由来のプールと割合を MT19937 の写し `Mt19937MapRandom` で引いた値と同じ・`zcnt` は今の回数 + 1〕、小さい地図のユニークの品の色の `intent` を当てた `MapIcon.moveAction`・`viewSet`〔乗せた F の品の点が、原作と同じ矩形と `drops` の添字の順で、`rare` の品は plan U3 の色、ほかは原作の `colors4` の色。`viewSet` で作り直す〕、リプレイの段の字の `intent` を当てた `RePlay.recording`・`reSet`・`rePlaying`〔段が変わったフレームと階の頭に段の字を原作の字の後へ足し、再生でその段に戻す。段の字と原作の字は当たらない〕、milkyway の種と時刻の `intent` を当てた疑似サーバの milkyway の枝〔保存の party の欄 4・5 が残り、保存の無いまま来る 2 回目の milkyway も応答を返す〕、墓の文の `intent` を当てた milkyway・graveload・graveload2〔死亡の要求ごとの文・番号・応答。敵と NPC と階の名前・死因の語は、原作の表のクラスの生成物と `data/inishieFirst.xml` から読む〕、閉じきらなかったコードの窓の入力欄の `intent` を当てた `TitleScreen.RemoveTitle` の行〔コードの窓が残っていれば、描く前に原作の `CodeWindow.closeSet` で入力欄を外して窓を null にし、窓が無ければ描くだけ〕、ひみつのコードと贈り物の `intent` を当てた codesend・giftcount・giftload・giftget と窓の行〔正しいコードと品は原作の `setCode` から読み、時刻は時計の口で決める: 応答・保存・書き出し・コードの窓・30 日の境目・残りの日数と日時の語〕、練習とチャレンジの `intent` を当てた savelog と loadlog〔応答は今の mso の値で mso を変えない・置くログの party は要求の練習の形 + 写しの隊・loadlog の応答を原作の `PlayData.logPartySet` で読むと練習とチャレンジの階になり、練習は元の `practiceDataSet` の隊・quest・袋と同じ〕、街のログの `intent` を当てた zaeega の枝と当てた `PlayScreen.mapLoad`〔売った品が今の階の写しの列へ順に入り、loadlog・graveload の `zitem` で返り、次の階の写しは空の列。旗が真の街の階と倉庫への作り直しは、`getSaveData` の値・PC のキャラ・`map_name` と前の写しの地図の欄の写しを書いて mapload を送らず、ログはその写しから始まる。旗が偽と再生は mapload を送り、写しを書かない〕。BGM の `intent` は `SoundGenerationTests`）と `test_source_fixes.py`（一覧の形・当て方・入力の誤り・原作の一覧が原作の全ソースに当たること）。
- Host と駆動・環境の口（Godot での起動の設計 §4.1・§4.2）: `HostDrivingTests`（文書クラスの構築・1 フレームの中の順・enterFrame の broadcast・タイムライン・リスナーの中の例外・記録・入力）・`EnvironmentPortTests`（`SharedObject`・`URLLoader`・`Security`・`Capabilities`・`IME`・`loaderInfo`・`Math.random`・`getTimer`・`navigateToURL`）・`HostPortTests`（SWF の表・ファイルの口・ヘッドレスの台本）・`ViewRangeTests`（マップの表示範囲の段の式と、世界の層がくっきりかの表。期待値は plan「マップの表示範囲を広げる（F9）」§1.2 の式から手で計算）。
- E4X と for-in（同 §4.3）: `E4XTests`（形ごとの規則と、原作の `data/inishie*.xml` を原作の式で読む値）。
- 描画と表示物（同 §4.4）: `DrawingTests`（中間αの格納・寸法・`copyPixels` の alpha の画像・`draw`・`threshold`）・`DisplayCompositionTests`（原作の SWF の値の読込み画面の合成と文字の一覧・`scaleX`・`z`）・`SparseIndexTests`（長い配列・Vector の文字列の添字）。
- 入力欄と Date（plan「実機プレイで B10 まで」の Task 4・Task 6、plan「実機プレイで真エンディング（B110）まで」の Task 6）: `TextInputTests`（押下のフォーカスとキャレット・当たり判定の順・外した欄のフォーカス・字の入力と restrict・maxChars・編集のキー・文字の外に残った選択〔語の境と範囲の文字は文字の終わりから〕・Tab・キーから操作の表・範囲の選択・範囲の置き換え・語の境・Ctrl+A・C・X・V とクリップボード・押したままの移動とクリックの数・AS3 が作った欄の合成〔範囲とキャレット〕・字の幅・台本の実行の合成・`Date` と今の時刻の口と時間帯の口と `getTime`・`setTime`）。
- 音（同 §4.5）: `SoundTests`（再生・停止・音量・SOUND_COMPLETE の時機・URL からの読込みと読込みの失敗・Host の音の口）・`SoundGenerationTests`（BGM の意図差分を当てた `bgmLoad` を生成・実行）。
- Probe: `WindowProbeTests`・`WindowProbeDrawingTests`。
- GodotHost の Godot に依らない部分: `GodotHostLogicTests`（窓の拡大と座標の戻し・ホストのキー〔F8・F9・F10・F11・F12・Alt+Enter〕と次の整数倍・マップの表示範囲の段の規則〔ゲームの段と再生中かの読み方・段のキーを送るフレーム・再生中は送らず F9 が効かない〕・ホストの設定の読み書き・キーの表・入力の列〔段のキーを含む〕・毎 Tick の順〔low でない合成は部分の印で止まる・補間が入は今の絵と中間の絵を返し、切は記録の口を付けたまま中間の絵を作らない・広い絵は補間が切でも今を返す・広い絵の 3 枚目〔上の世界の層〕は上の世界の手順のある Tick だけで、世界の層と同じずらす量〕・表示の選び方〔Tick の後の描画の最初の ⌊R ÷ 60⌋ 回は中間の絵〕・入り切りの表示〔fps の数は 1 秒の区切りごとの新しい絵の数・F8 の状態の字は 2 秒〕・引数・音の口の段取り〔Runtime が SOUND_COMPLETE を配るフレームで止める・終わった再生の音量は渡さない・BGM0 は止める再生に入れない・`bgm/` の無い基準の場所では再生を出さない〕・画面への出し方〔広い絵の画面の層は乗算済みの値のまま並べる〕・判定ログ・基準の場所〔書き出した実行ファイルはそのフォルダ・macOS は `.app` のあるフォルダ〔実行ファイルの `.app` の取り出しと、写した先の実行ファイルを元の `.app` の中の物へ置き換えた形と、関数を呼ぶかを決める資産の有無。`AppTranslocation` の P/Invoke は Windows で呼べないのでテストしない〕、`godot --path` は `res://` から 3 つ上〕・ブラウザで開く URL〔http・https の絶対 URL だけ〕）。
- 配布の zip: `test_release.py`（`release.py` の `original_material` が原作の素材の拡張子・置き場・名前の項目を見つけ、3 つの OS の配布物の項目を通すこと。`godot_project_material` が Godot のプロジェクトの下の原作の素材を見つけ、`.godot`・`bin`・`obj` の下は見ないこと。`package` が zip の項目に Unix の権限〔実行ファイル 755・ほか 644・フォルダ 755〕を書き、署名し直した macOS の `.app` の中身に Godot の zip の権限を付けて名前を変えること。`check_package` が中身の一覧を書き、原作の素材があれば zip を消して止まること。`require_code_signature` が署名の無い macOS の `extract`〔Mach-O〕で止まること。`require_minimal_der` が長さの最小の形でない DER〔Godot の `82 00 xx`（xx が 0x80 以上も）・`81 xx`・不定長の `80`。入れ子の要素も〕と外に収まらない DER で止まり、最小の形で通ること。`require_der_entitlements` が thin と fat の Mach-O の DER の entitlements を確かめ、blob の無い Mach-O と Mach-O でないファイルを通し、`required`〔.app の実行ファイル〕ならどれかのスライスに DER の entitlements が無いと止まること。`find_rcodesign` が rcodesign が無ければ入れ方と `--rcodesign` を案内して止まること）。
- 抽出の道具: `ExtractTests`（テストの中で組み立てた小さい SWF〔FWS・CWS、Lossless・Lossless2・DefineSound の 3 形式〕から書いた PNG を `FileAssets` で格納値へ戻して比べる〔α と色の全部の組〕・WAV と MP3 のバイト・OST.zip の任意の 31 曲〔名前の指紋を渡す〕・入力の誤り〔壊れた zip を含む〕では何も書かないこと・引数と終了コード。本物の `inishie.swf` から 66 枚・176 個を書き、画像は `FileAssets` で戻した値、SE はバイトの指紋を固定の値と比べる。原作の置き場の `bgm/` の名前が道具の BGM の個数と指紋に合う）。
- frontend を起動するテストクラスは、同じコレクション（`FrontendCollection`）で直列に実行する。

## 限界

- **意味の一致は未検証。** 生成成立・コンパイル成立は、原作との意味の一致を示さない。自動テストが確かめているのは、規則ごとの小さい入力と、原作の MTrandom・MyMath・3クラス（Probe）だけ。全体の実行時の検証は段2（ヘッドレス実行と手書き版との比較）。原作 Flash との実機の比較はしていない。
- **未実装の印が残っている**（進捗表）。テキスト（TextField の文字の描画はホスト）・音の原作に無い形・`Loader`・描画の曲線・縮小・E4X の部分集合の外の形（Godot での起動の設計 §4.3 の部分の印）・`Date` の有限の値の `setTime`・for-in の整数の名前ほか。実行して印を踏むと `AsNotImplementedException`。Host のヘッドレスの実行（`dotnet run --project tools/As3Transpiler/Host/Run -- --frames N`）で、生成物の `Main` が最初に止まる所は Godot での起動の plan §6 の記録にある。
- **原作に無い形は規則を置いていない**（診断）。入力を原作のほかの AS3 へ広げると診断になる形がある（「生成の規則」の末尾・設計 §4.8 の表）。
- **avmplus の手順を移していない所**（Number の文字列化〔1e21 以上は 15 桁までで切り捨て、末尾の 0 を残す・ちょうど中間の最後の桁は切り上げ〕・16 桁以上か 10 の 23 乗以上の指数の文字列の数値化・整数の指数の `Math.pow`〔`powInt`〕・2^32 以上の deleteCount の `splice`〔部分の印〕・RegExp の split・replace の結果の対にならないサロゲート〔avmplus は U+FFFD〕）は、印の無い所も含めて、Runtime の結果が Flash Player と違いうる。読んだ avmplus の行と違いうる形は plan §6 の「Task 5 修正ラウンド1」の記録（「観測でなく、読めば決まるもの」）。移すのは段2。
- **根拠が Flash Player の観測に依る所**（`Math.sin`・`cos` と整数でない指数の `Math.pow` の最下位の桁・エラーの文言・`deflate` のバイト列・イベントのリスナーの中の例外ほか）は、仕様か avmplus・Ruffle の実装で決めていて、観測していない。一覧は plan §6 の「Task 5」の記録の観測の表。
- `ByteArray.deflate` のバイト列は、実行する .NET の `System.IO.Compression` が使う zlib の実装に依る（Runtime の対象は net11.0。手元の .NET 11.0.0〔Windows〕の `DeflateStream`〔`SmallestSize`〕は、3 つの入力で zlib 1.3.1 の `compressobj(9, DEFLATED, -15, 8)` と同じバイト列だった。11.0.0 の `System.IO.Compression.Native.dll` は zlib-ng 2.2.5 を持つ。空の入力には .NET 11 の `DeflateStream` も zlib と同じ最終ブロック `03 00` を書くが、`ByteArray.deflate` は空の中身では何もしない）。原作は結果を inflate するだけで、ゲームの挙動はバイト列に依らない。
- 入力は FFDec の逆コンパイルの文で、原作 SWF の命令と違う文がある。見つけた 15 か所（値を使う複合代入を 2 回出す 13 か所と `EndingImage.sepiaTone` の宣言の型〔段1 plan §6 の「Task 5 修正ラウンド1」・段2 の入口の未決 6〕と、`PlayScreen.mainFunc` の `while(true)` の本体の終わりの `return` の落ち〔Godot での起動の設計 §5。原作のほかの `while(true)` 3 つは同じ落ちでない〕）は、入力の差分の一覧で原作の命令の意味に直して解析する。値を使わない代入・増減ほか、ほかの形に FFDec の文が命令と違う所があるかは調べていない（調べるには、FFDec の文と p-code を全クラスで突き合わせる道具が要る）。生成器は入力の文を AS3 として訳すので、そういう所の生成物は原作と違う結果になる。
- 反射の経路では `Object` と `*` を区別できない（設計 §4.2）。関数の値の追加の名前（`Function` の dynamic）、受け手なしで呼んだ匿名関数の `this`（グローバルオブジェクト）は未対応（原作の露出は 0。設計 §4.4・§4.5）。
- 生成物のヘッダは Runtime の公開面の指紋を持たない（同じ AST でも Runtime が変わると生成物が変わりうる。進捗表の指紋は Runtime のソースの指紋を持つ）。
- 実行の速さは測っていない（動的な解決は反射で、型と名前ごとに結果を覚える）。
- frontend は構文解析だけで、意味検査をしない。診断がないことは、未解決のシンボルがないことを意味しない（解決は生成器が行う）。
