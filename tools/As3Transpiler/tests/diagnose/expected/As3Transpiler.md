# AS3 機械変換の進捗表（全ソース一括診断）

`py tools/As3Transpiler/diagnose.py` が生成する（手編集しない）。原作 AS3 を fresh に解析し、生成器の `diagnose` で全ファイルの全診断を集め、全ファイルの生成物を `tools/As3Transpiler/GeneratedAll/`（git で追跡しない）へ出して、Runtime と一緒に1回ビルドした結果。日付は入れず、同じ入力・同じ版からは同じ表になる。数え方は「定義」、読むときの注意は「限界」。設計は [AS3機械変換の完成・設計](../superpowers/specs/2026-11-30-as3-transpiler-completion-design.md) §4.8。

## 入力の指紋

| 項目 | SHA256 |
|---|---|
| 原文マニフェスト（18 ファイル・337 行。frontend の source-manifest.json。入力の差分を当てた写しのもの） | `06f6f239d6381a44d94ba86db6782caef097899fbf1facfbd1ec8c9dfab17bea` |
| frontend: RoyaleAstBridge.java | `<sha256>` |
| frontend: dependencies.json | `<sha256>` |
| frontend: frontend.py | `<sha256>` |
| 生成器のソース（As3Transpiler.csproj と、それがコンパイルする *.cs。Runtime・Generated・GeneratedAll・tests・Probe・GodotHost・Host・Extract・Retry・bin・obj と `.` で始まるディレクトリの下を除く） | `<sha256>` |
| Runtime のソース（Runtime/As3Transpiler.Runtime.csproj と、それがコンパイルする *.cs。bin・obj と `.` で始まるディレクトリの下を除く） | `<sha256>` |
| 集計のソース（diagnose.py・source_fixes.py・GeneratedAll/As3Transpiler.GeneratedAll.csproj） | `<sha256>` |
| 宣言のない裸の名前の確認済みの一覧（生成器へ渡したもの。既定は script-globals.txt。CRLF だけを LF にしたテキスト） | `<sha256>` |
| 入力の差分の一覧（解析の前に当てたもの。既定は source-fixes.txt。CRLF だけを LF にしたテキスト） | `<sha256>` |

ソースの指紋は、`tools/As3Transpiler` からの相対パスと CRLF だけを LF にしたテキストの SHA256 の組を序数順に連ねた SHA256。frontend の3行は survey が記録した値（原文バイトの SHA256）。

## 分類ごとの集計

| 分類 | ファイル | 行 | 生成成立 | 生成成立の行 | コンパイル閉包 | コンパイル成立 | コンパイル成立の行 | 生成器の診断 | ビルドのエラー |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Logic | 15 | 287 | 14 | 264 | 12 | 12 | 236 | 1 | 0 |
| 資産（Asset） | 1 | 13 | 1 | 13 | 1 | 1 | 13 | 0 | 0 |
| AccessClass（Deferred） | 1 | 22 | 0 | 0 | 0 | 0 | 0 | 1 | 0 |
| Flex（`mx/`。対象外） | 1 | 15 | — | — | — | — | — | — | — |
| **対象の計**（Logic・資産・AccessClass） | 17 | 322 | 15 | 277 | 13 | 13 | 249 | 2 | 0 |

**進捗（対象 = Logic・資産・AccessClass）**: 生成成立 15 / 17 ファイル（88.2%）・277 / 322 行（86.0%）、コンパイル成立 13 / 17 ファイル（76.5%）・249 行（77.3%）。

**進捗（Logic）**: 生成成立 14 / 15 ファイル（93.3%）・264 / 287 行（92.0%）、コンパイル成立 12 / 15 ファイル（80.0%）・236 行（82.2%）。

- 段1の終わりの基準は、対象の全ファイルの生成成立とコンパイル成立（ビルドのエラー 0）。資産（Asset）は空のクラスとして生成し、AccessClass（Deferred。SWF 内の疑似サーバ）は生成とコンパイルまで行う（設計 §4.7）。
- Flex（`mx/`）は変換対象外で、診断も生成もしない（ゲームが使う Base64 の2クラスは Runtime に手書きしてある）。

## 診断コードごとの集計（生成器の診断）

| コード | 大分類 | 件数 | 影響ファイル | 影響行 | Logic | 資産 | AccessClass |
|---|---|---:|---:|---:|---:|---:|---:|
| `ExternalApi.UnregisteredMember` | 外部 API | 1 | 1 | 22 | 0 | 0 | 1 |
| `LanguageRule.UnsupportedNode` | 言語規則 | 1 | 1 | 23 | 1 | 0 | 0 |

- 件数は診断の数。未対応ノード（`LanguageRule.UnsupportedNode`）は出現ごと、解決できない名前・Runtime に無いメンバーは使った箇所ごとに数えるので、直す箇所の数より多くなりうる。影響ファイル・影響行は、そのコードの診断が1件以上あるファイルの数と行数の合計。
- コードの意味は設計 §4.8「診断コードの一覧」。

### 診断の詳細の上位

全 2 種・2 件のうち、件数の上位 2 種。

| コード | 詳細 | 件数 | 影響ファイル |
|---|---|---:|---:|
| `ExternalApi.UnregisteredMember` | `Sprite.temp2` | 1 | 1 |
| `LanguageRule.UnsupportedNode` | `SwitchID` | 1 | 1 |

## コンパイルのエラー（1回のビルド）

ビルドに入れた生成物（コンパイル閉包）: 13 ファイル。エラー 0 件（0 ファイル）。

コンパイル閉包の外の生成物（ビルドに入れていない）: 2 ファイル。

| ファイル | 閉包の外の参照先 |
|---|---|
| Ridge.as | Slope.as |
| Slope.as | Crack.as |

### CS の番号ごと

| CS の番号 | 件数 | 影響ファイル | 代表例 |
|---|---:|---:|---|
| （エラーなし） | | | |

### 文言ごとの上位

全 0 種のうち、件数の上位 0 種。

| CS の番号 | 文言（名前は `'…'`） | 件数 | 影響ファイル | 代表例 |
|---|---|---:|---:|---|
| （エラーなし） | | | | |

## 未実装の印（`[As3Stub]`・`[As3PartialStub]`）

<stubs>

## Embed

| 分類 | Embed メタデータ | うち symbol 形式 |
|---|---:|---:|
| Logic | 3 | 3 |
| 資産（Asset） | 1 | 0 |
| AccessClass（Deferred） | 0 | 0 |
| Flex（`mx/`。対象外） | 0 | 0 |
| 計 | 4 | 3 |

- Embed メタデータは AST のメタタグのうち `tagName` が `Embed` のものの数、symbol 形式はそのうち `symbol` 属性を持つもの（`[Embed(source=…, symbol=…)]`。FFDec が SWF のシンボルとクラスを結び付けた形）。
- クラスの Embed は生成物へ含めず、生成物のヘッダに source・symbol を記録する（設計 §4.5。Logic のシンボルはすべて空の DefineSprite）。資産のクラスの中身は、構築のときに環境の資産の口から受け取る（供給は段2・段3）。

## 宣言のない裸の名前

| ファイル | 名前の数 | 名前 |
|---|---:|---|
| `Pebble.as` | 1 | `loose` |

- ローカル・自クラスと基底のメンバー・型・最上位の名前のどれでもない裸の名前のうち、確認済みの一覧（原作 SWF の命令 findproperty・getlex で確かめた「ファイル → 名前」。既定は `tools/As3Transpiler/script-globals.txt`）にあるもの。スクリプトのグローバルオブジェクトの動的なプロパティとして生成する（設計 §4.7）。表は、生成物が実際にその形で読み書きした名前。
- 一覧に無い解決できない裸の名前は、代入があっても診断（`ExternalApi.UnregisteredMember`・`UnresolvedIdentifier`。代入先の診断は、詳細の末尾が「（裸の名前への代入）」）。Runtime に足りない Flash のメンバーと、生成器には見分けられないため。一覧にあるのに入力に無いファイル・生成物で 1 回も使われない名前があると、生成器が入力の誤り（`Input.ScriptGlobals`）で失敗し、この表は作られない。

## 入力の差分

| 種類 | ファイル | 行 |
|---|---|---|
| `fix` | `Tally.as` | 10-11 |
| `intent` | `Tally.as` | 20 |

- FFDec の文が原作 SWF の命令と違う所（`fix`。直した文は命令の意味）と、ユーザーが決めた意図差分（`intent`）を、解析の前に入力の写しへ当てた（入力 `ffdec_export` は変えない）。一覧は `tools/As3Transpiler/source-fixes.txt`（根拠と直した文はそこ）。当てた行の生成物は、入力の文と違う。当てる文が入力に無い・一覧の形の誤りは、解析の前に入力の誤りで止まり、この表は作られない（Godot での起動の設計 §5）。

## 定義

- 分類: 生成器の `FileResult.Classification`（Logic・Asset・Deferred・Flex）。対象は Flex 以外。
- 行: frontend の `sourceLineCount`（原文の行数）。
- 生成成立: 生成器の診断が0件で、生成物（`<クラス名>.g.cs`）があるファイル。診断のあるファイルは生成物を持たない。
- コンパイル閉包: 生成成立のうち、生成物が参照する入力クラス（生成物の `global::As3Transpiler.Generated.@名前`。基底・宣言型・new）のファイルがすべて閉包に入るもの（推移的。参照先が生成に失敗したファイルは外れ、それを参照するファイルも外れる）。閉包の生成物を、Runtime と一緒に `GeneratedAll/As3Transpiler.GeneratedAll.csproj` で1回ビルドする。閉包の外の生成物は `GeneratedAll/` に残すが、ビルドに入れない（`GeneratedAll/outside-closure.txt` の一覧を csproj が読む）。
- コンパイル成立: 閉包のうち、自ファイルと推移的な参照先のどれにもビルドのエラーがないファイル（同じ1回のビルドのエラーから求める）。
- ビルドのエラー: C# のコンパイラーのエラー（`Compile.Error`。詳細は CS の番号）。生成器か Runtime の不具合を示す。機械可読の結果では、そのファイルの診断の後ろに加える。警告は記録しない。
- 未実装の印: 生成器の `stubs` コマンドが、Runtime のアセンブリの全部の型から反射で集めた `[As3Stub]`（完全な印）と `[As3PartialStub]`（部分の印）の数。別々に数える。

## 限界

- 文単位の回復で捨てた範囲の診断は出ない（文の2件目以降、未対応ノードを含む文・宣言、取り出せなかったクラス）。診断を直すと、新しい診断が現れうる。
- C# のコンパイラーは、宣言の段階のエラー（型の解決・override の不一致ほか）が1件でもあると、メソッドの本体のエラーを報告しない。宣言の段階のエラーを直すと、本体のエラーが新しく現れうる（エラーの件数は、残りの量の下限）。
- 閉包の外の生成物はビルドしていないので、そのファイルのビルドのエラーは分からない。
- ビルドのエラーの位置は、行が生成物の `#line` で対応付けた原文の行（`#line hidden` の区間は直前の対応から数えた行。`#line default` の後は生成物の行で、文言に生成物の名前を付ける）、列が生成物の C# の列（原文の列ではない）。
- 生成成立・コンパイル成立は原作との意味の一致を示さない（実行時の検証は段2）。部分の印は手で付けていて、メンバーの中の未実装の枝との対応を機械的には確かめていない（付け忘れた枝は数に入らない）。
