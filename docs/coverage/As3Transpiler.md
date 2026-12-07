# AS3 機械変換の進捗表（全ソース一括診断）

`py tools/As3Transpiler/diagnose.py` が生成する（手編集しない）。原作 AS3 を fresh に解析し、生成器の `diagnose` で全ファイルの全診断を集め、全ファイルの生成物を `tools/As3Transpiler/GeneratedAll/`（git で追跡しない）へ出して、Runtime と一緒に1回ビルドした結果。日付は入れず、同じ入力・同じ版からは同じ表になる。数え方は「定義」、読むときの注意は「限界」。設計は [AS3機械変換の完成・設計](../superpowers/specs/2026-11-30-as3-transpiler-completion-design.md) §4.8。

## 入力の指紋

| 項目 | SHA256 |
|---|---|
| 原文マニフェスト（1,035 ファイル・209,642 行。frontend の source-manifest.json。入力の差分を当てた写しのもの） | `87132dd334ef0e89741ad7c298adcfe84a6d66a439912135acba4e12483da0ae` |
| frontend: RoyaleAstBridge.java | `4e2f41974a534d9d4d34df46a81cd777df37a8c373f16da1cd6ed73aacf3961c` |
| frontend: dependencies.json | `778465d08313224c489fa3a6aa841db88189ba5d7ad85d2cc9375c7fb3c62a8a` |
| frontend: frontend.py | `cfd8b7156db1cec3bf9df2a6da9b2d3de7f2fd7f12bb69549481fb069ebb7c26` |
| 生成器のソース（As3Transpiler.csproj と、それがコンパイルする *.cs。Runtime・Generated・GeneratedAll・tests・Probe・GodotHost・Host・Extract・bin・obj と `.` で始まるディレクトリの下を除く） | `834aed869207688fb762dd787a373cd0649eb2d4e62db87b76182fe1b259c6c9` |
| Runtime のソース（Runtime/As3Transpiler.Runtime.csproj と、それがコンパイルする *.cs。bin・obj と `.` で始まるディレクトリの下を除く） | `711413a6aad350131142d09dcabc861d9ecdc3ca5a6341b092bff514350fbf87` |
| 集計のソース（diagnose.py・source_fixes.py・GeneratedAll/As3Transpiler.GeneratedAll.csproj） | `f2e6f70c23d74eac5d5d90ad8902b565d580c6916fe0b9c39d37bd20f195a5c2` |
| 宣言のない裸の名前の確認済みの一覧（生成器へ渡したもの。既定は script-globals.txt。CRLF だけを LF にしたテキスト） | `7dd79c4f9843154818fe6f94e7b1919f16d62815b44b74fe21a64a695f343f61` |
| 入力の差分の一覧（解析の前に当てたもの。既定は source-fixes.txt。CRLF だけを LF にしたテキスト） | `d50ffe7a3811fc2bbd925973f0a78245d40f1b96d1e4ab42a45c0c8aaadb6532` |

ソースの指紋は、`tools/As3Transpiler` からの相対パスと CRLF だけを LF にしたテキストの SHA256 の組を序数順に連ねた SHA256。frontend の3行は survey が記録した値（原文バイトの SHA256）。

## 分類ごとの集計

| 分類 | ファイル | 行 | 生成成立 | 生成成立の行 | コンパイル閉包 | コンパイル成立 | コンパイル成立の行 | 生成器の診断 | ビルドのエラー |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Logic | 766 | 201,168 | 766 | 201,168 | 766 | 766 | 201,168 | 0 | 0 |
| 資産（Asset） | 246 | 3,444 | 246 | 3,444 | 246 | 246 | 3,444 | 0 | 0 |
| AccessClass（Deferred） | 1 | 1,819 | 1 | 1,819 | 1 | 1 | 1,819 | 0 | 0 |
| Flex（`mx/`。対象外） | 22 | 3,211 | — | — | — | — | — | — | — |
| **対象の計**（Logic・資産・AccessClass） | 1,013 | 206,431 | 1,013 | 206,431 | 1,013 | 1,013 | 206,431 | 0 | 0 |

**進捗（対象 = Logic・資産・AccessClass）**: 生成成立 1,013 / 1,013 ファイル（100.0%）・206,431 / 206,431 行（100.0%）、コンパイル成立 1,013 / 1,013 ファイル（100.0%）・206,431 行（100.0%）。

**進捗（Logic）**: 生成成立 766 / 766 ファイル（100.0%）・201,168 / 201,168 行（100.0%）、コンパイル成立 766 / 766 ファイル（100.0%）・201,168 行（100.0%）。

- 段1の終わりの基準は、対象の全ファイルの生成成立とコンパイル成立（ビルドのエラー 0）。資産（Asset）は空のクラスとして生成し、AccessClass（Deferred。SWF 内の疑似サーバ）は生成とコンパイルまで行う（設計 §4.7）。
- Flex（`mx/`）は変換対象外で、診断も生成もしない（ゲームが使う Base64 の2クラスは Runtime に手書きしてある）。

## 診断コードごとの集計（生成器の診断）

| コード | 大分類 | 件数 | 影響ファイル | 影響行 | Logic | 資産 | AccessClass |
|---|---|---:|---:|---:|---:|---:|---:|
| （診断なし） | | | | | | | |

- 件数は診断の数。未対応ノード（`LanguageRule.UnsupportedNode`）は出現ごと、解決できない名前・Runtime に無いメンバーは使った箇所ごとに数えるので、直す箇所の数より多くなりうる。影響ファイル・影響行は、そのコードの診断が1件以上あるファイルの数と行数の合計。
- コードの意味は設計 §4.8「診断コードの一覧」。

### 診断の詳細の上位

全 0 種・0 件のうち、件数の上位 0 種。

| コード | 詳細 | 件数 | 影響ファイル |
|---|---|---:|---:|
| （診断なし） | | | |

## コンパイルのエラー（1回のビルド）

ビルドに入れた生成物（コンパイル閉包）: 1,013 ファイル。エラー 0 件（0 ファイル）。

コンパイル閉包の外の生成物はない（生成成立のファイルを全部ビルドした）。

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

Runtime の未実装の印は 12 個（8 型）。印の付いたメンバーは、呼ばれると `AsNotImplementedException` を投げる（設計 §4.6）。

| 型 | 印の数 | メンバー |
|---|---:|---|
| `Loader` | 3 | `content`・`contentLoaderInfo`・`load` |
| `XML` | 2 | `GetIndex`・`SetIndex` |
| `XMLList` | 2 | `SetIndex`・`SetNamed` |
| `Error` | 1 | `getStackTrace` |
| `SoundTransform` | 1 | `pan（読取り）` |
| `Stage` | 1 | `quality（読取り）` |
| `TextField` | 1 | `defaultTextFormat（読取り）` |
| `Vector` | 1 | `splice` |

- 型は AS3 の単純名（`AsOps` は Runtime の動的な解決の入口）。アクセサーに付いた印は「名前（読取り）」「名前（書込み）」、コンストラクターの印は「（構築）」。同じ名前の多重定義は1つずつ数える。

### 部分の印（`[As3PartialStub]`）

メンバーの中の一部の形だけが未実装の印は 180 個（96 メンバー・27 型）。その形（引数の形・値の範囲・ホストの口が未設定のとき）で呼ばれると `AsNotImplementedException` を投げる。ほかの形は実装してある。

| 型 | 印の数 | メンバーと未実装の形 |
|---|---:|---|
| `Array` | 27 | `concat`: length が 2^31 以上の配列<br>`indexOf`: length が 2^31 以上の配列<br>`insertAt`: index 以降に穴のある配列／length が 2^31 以上の配列<br>`join`: length が 2^31 以上の配列<br>`length（書込み）`: length が 2^31 以上の配列を、avmplus が疎の格納にする長さ（shouldBeSparse）へ縮める書込み<br>`pop`: length が 2^31 以上の配列／末尾が穴の配列<br>`push`: length が 2^31 以上の配列<br>`removeAt`: length が 2^31 以上の配列<br>`reverse`: length が 2^31 以上の配列／穴のある配列<br>`shift`: length が 2^31 以上の配列<br>`sortOn`: CASEINSENSITIVE での ASCII 以外の大文字・小文字／NUMERIC での同じ符号の無限大どうしの比較／UNIQUESORT・RETURNINDEXEDARRAY／length が 2^31 以上の配列／オブジェクトでない要素（undefined・穴・null・原始値）を持つ配列／名前と数の違う options の Array／文字列でも空でない Array でもない fieldName／複数のフィールド名での undefined のフィールド<br>`splice`: 2^32 以上・無限大の deleteCount／length が 2^31 以上の配列／length が 2^31 以上の配列／start 以降に穴のある配列／start 以降に穴のある配列<br>`unshift`: length が 2^31 以上の配列 |
| `BitmapData` | 24 | `__as3_construct_BitmapData`: 資産の口（FlashEnvironment.Assets）が未設定のときの、派生のクラスの構築<br>`copyPixels`: 別の環境の画像／同じ画像の中の複写（元か alpha の画像が先と同じ画像）／非有限・int32 の範囲外の矩形の値<br>`draw`: BitmapData の元の smoothing が true／NORMAL 以外の blendMode／null の source（Reference は ArgumentError、Ruffle は TypeError #2007）／stage.quality が low でないときの、DisplayObject の元と、回転・傾きのある画像・辺が整数の px に乗らない画像／別の環境の画像・表示物／同じ画像への描画・先の画像を表示する Bitmap を含む元／恒等以外の ColorTransform／文字のある TextField を含む DisplayObject の元／縮小する Matrix（mip-mapping）／非有限・int32 の範囲外の clipRect の値、行列のある描画の負の幅・高さの clipRect<br>`fillRect`: 負の幅・高さの矩形／非有限・int32 の範囲外の矩形の値<br>`getPixel32`: 中間α（1〜254）の画素の読戻し<br>`merge`: 中間α（1〜254）の画素の読戻し／元が先と同じ画像で、元と先の範囲が重なる／別の環境の画像／非有限・int32 の範囲外の矩形の値<br>`threshold`: 6 つの演算子（== != < <= > >=）でない operation／別の環境の画像／非有限・int32 の範囲外の矩形の値 |
| `AsOps` | 16 | `Add`: 両辺が XML・XMLList の +（XMLList の連結）<br>`Call`: 環境の要る静的メンバーの動的な呼出し／組込みの値の、型が宣言していない引数つきの toString<br>`Construct`: 組込みの値の型（Number・String ほか）と Object のクラスの値からの構築<br>`Filter`: 要素でない値（テキスト・属性）が述語を満たすフィルター（結果へ足すとき文字列から XML を作り直す）<br>`FilterAttribute`: * の属性の名前<br>`ForInKeys`: Object・URLVariables のほかの値の for-in／列挙の間の名前の追加／整数の形の名前（avmplus は String::getIntAtom の受ける名前を整数のキーで持ち、for-in は数を返す）<br>`Get`: Object.prototype の hasOwnProperty・propertyIsEnumerable・isPrototypeOf・toLocaleString（読取り・呼出し）／数値の constructor<br>`GetIndex`: String への添字<br>`GetLex`: Object.prototype にある名前（toString・valueOf ほか）の、代入の前の裸の読取り<br>`Invoke`: クラスの値の呼出し（動的なキャスト。Call・CallIndex からも）／受け手のない Object.prototype の toString・valueOf<br>`StringToNumber`: 2^53 以上の16進の文字列 |
| `DisplayObject` | 15 | `height（書込み）`: TextField でない物への寸法の書込み（境界から拡大を決める）／負・NaN・twips が int32 の範囲を超える寸法の書込み<br>`height（読取り）`: 子のある DisplayObjectContainer・Bitmap・タイムラインの図形の寸法／拡大・回転のある TextField・z を書いた TextField の寸法<br>`mouseX`: twips の差が int32 の範囲を超える位置／拡大・回転のある物か z を書いた物（自分か親）の局所マウス<br>`mouseY`: twips の差が int32 の範囲を超える位置／拡大・回転のある物か z を書いた物（自分か親）の局所マウス<br>`width（書込み）`: TextField でない物への寸法の書込み（境界から拡大を決める）／負・NaN・twips が int32 の範囲を超える寸法の書込み<br>`width（読取り）`: 子のある DisplayObjectContainer・Bitmap・タイムラインの図形の寸法／拡大・回転のある TextField・z を書いた TextField の寸法<br>`x（書込み）`: NaN・無限大・twips が int32 の範囲を超える値の書込み<br>`y（書込み）`: NaN・無限大・twips が int32 の範囲を超える値の書込み<br>`z（書込み）`: NaN・無限大・\|v × 20\| が int32 を超える値の書込み |
| `DisplayComposition` | 14 | `ComposeStage`: AS3 が書式（defaultTextFormat・textColor・displayAsPassword）を書いたタイムラインの TextField の文字／stage.quality が low でない合成／z を書いた表示物・拡大が 1 でない曲線のある図形／フォーカスのあるタイムラインの TextField の範囲の選択／文字（ホストが上に描く）に重なる後の描画・平行移動でない行列の文字・border・タイムラインの TextField の background／枠の幅に収まらない AS3 の TextField の文字（横のスクロール）／縮小する画像（mip-mapping）<br>`ComposeStageWithTexts`: AS3 が書式（defaultTextFormat・textColor・displayAsPassword）を書いたタイムラインの TextField の文字／stage.quality が low でない合成／z を書いた表示物・拡大が 1 でない曲線のある図形／フォーカスのあるタイムラインの TextField の範囲の選択／文字（ホストが上に描く）に重なる後の描画・平行移動でない行列の文字・border・タイムラインの TextField の background／枠の幅に収まらない AS3 の TextField の文字（横のスクロール）／縮小する画像（mip-mapping） |
| `MovieClip` | 9 | `__as3_construct_MovieClip`: 資産の口（FlashEnvironment.Assets）が未設定のときの、派生のクラスのタイムライン（文書クラスは最初の Enter の段で引く）<br>`addFrameScript`: FrameScripts の段の中の、今のフレームへの登録／フレームの添字が 65535 以上／引数が 0 個か奇数個／関数でない物（null・undefined を除く）の登録<br>`gotoAndPlay`: scene の指定・ラベル（文字列）・整数でない数のフレーム／今のフレームより前のフレームへの移動（逆向きの goto）<br>`gotoAndStop`: scene の指定・ラベル（文字列）・整数でない数のフレーム／今のフレームより前のフレームへの移動（逆向きの goto） |
| `XML` | 9 | `CallNamed`: valueOf のほかの宣言のない名前の呼出し（プロトタイプの関数・単純な内容の文字列のメソッド）<br>`GetNamed`: 添字の形の名前・*（XML の [[Get]]）<br>`SetNamed`: ASCII でない文字を含む名前（AvmCore::isXMLName の文字の表）／XML・XMLList の値の代入（テキスト・属性 1 つなら文字列、ほかは深い写し: XMLObject.cpp:554-579）／添字の形の名前・*（XML の [[Put]]）<br>`child`: 文字列でない名前・添字・*・@ で始まる名前<br>`（構築）`: CDATA・DOCTYPE・名前空間（xmlns・接頭辞）・重複した属性・NUL 文字を含む文字列／XML の構文の誤り（avmplus は TypeError。番号を確かめていない）／XML・XMLList の値からの構築（深い写し） |
| `Sound` | 8 | `__as3_construct_Sound`: 資産の口（FlashEnvironment.Assets）が未設定のときの、派生のクラスの構築<br>`load`: 2 回目の load・埋込みの音の load（load(null) を含む。Ruffle は Error #2037）／progress・id3 のリスナー（Runtime に型が無い）・ioError のリスナー（IOErrorEvent が text・errorID を持たない）／url が null・data を持つ要求／音の口（FlashEnvironment.Audio）が未設定<br>`play`: load を呼んでいない音（資産の口に無い派生のクラス・URL を渡していない Sound）の play（Ruffle は読込みまで待つ）／繰返しが 65535 を超える（Ruffle は u16 へ切り詰める）／音の口（FlashEnvironment.Audio）か時計の口（FlashEnvironment.Timer）が未設定 |
| `URLLoader` | 7 | `close`: データの口で読んでいる間（完了を配る前）の close<br>`load`: URLVariables の POST のほかの data（GET の欄・文字列ほか）・空の本文・通信の口（FlashEnvironment.Net）が未設定／UTF-16 の BOM・UTF-8 でないバイト列（TEXT・VARIABLES の文字列化）／null の要求・url が null・読込みの間の load／progress・httpStatus のリスナー（Runtime に型が無い）／データの口（FlashEnvironment.Data）が未設定か、口に無い URL・データの口の読込みの TEXT でない dataFormat／通信の口の応答の TEXT・VARIABLES のほかの dataFormat（BINARY ほか）・VARIABLES の空の本文と decode の失敗 |
| `AsString` | 6 | `replace`: RegExp のパターンで、照合に参加しない捕捉のグループのある一致／RegExp のパターンのうち、受理しない形のパターン・フラグ（設計 §4.6 の一覧）／U+0000 を含む文字列の RegExp の置換／関数の置換<br>`split`: RegExp の区切りで、照合に参加しない捕捉のグループのある一致／RegExp の区切りのうち、受理しない形のパターン・フラグ（設計 §4.6 の一覧） |
| `Date` | 6 | `getDate`: 年 1〜9999 の外の時刻の Date の地方時の読み<br>`getFullYear`: 年 1〜9999 の外の時刻の Date の地方時の読み<br>`getHours`: 年 1〜9999 の外の時刻の Date の地方時の読み<br>`getMinutes`: 年 1〜9999 の外の時刻の Date の地方時の読み<br>`getMonth`: 年 1〜9999 の外の時刻の Date の地方時の読み<br>`setTime`: 年 1〜9999 の外の有限の値の setTime |
| `SharedObject` | 6 | `flush`: 対にならないサロゲートを含む文字列（値・名前）／直列化の規則を置いていない値（String・Number・Boolean・null・undefined・Array・Object のほか、穴か名前の付いたプロパティを持つ Array、循環）<br>`getLocal`: "/" のほかの localPath（null を含む）／secure が true／保存の口（FlashEnvironment.Save）が未設定のとき／英数字と _ のほかの文字を含む名前・null の名前 |
| `AsGlobal` | 4 | `escapeMultiByte`: null の引数<br>`getTimer`: 時計の口（FlashEnvironment.Timer）が未設定のとき<br>`navigateToURL`: null の要求・url が null・data を持つ要求・GET でない method・window の引数／ブラウザの遷移の口（FlashEnvironment.NavigateToUrl）が未設定のとき |
| `TextField` | 4 | `WordBreakOf`: ASCII でない字を含む文字の語の境（Ctrl と移動・消去のキー・ダブルクリック）<br>`__as3_Restrict`: restrict の `^` と `\`<br>`defaultTextFormat（書込み）`: 文字のある TextField への defaultTextFormat の書込み（既にある文字の書式は変わらない）<br>`text（書込み）`: `\n` を含む文字列の書込み（読取りの改行の正規化が未確定） |
| `XMLList` | 4 | `CallNamed`: valueOf のほかの宣言のない名前の呼出し（プロトタイプの関数・長さ 1 の列の要素の呼出し）<br>`GetIndex`: 0 以上の整数の数のほかの添字（E4X の名前の [[Get]]）<br>`GetNamed`: 添字の形の名前・*（XMLList の [[Get]]）<br>`child`: 文字列でない名前・添字・*・@ で始まる名前 |
| `ByteArray` | 3 | `toString`: BOM（UTF-8・UTF-16）で始まる中身／UTF-8 として正しくない中身<br>`writeMultiByte`: utf-8 以外の charSet |
| `DisplayObjectContainer` | 2 | `addChild`: Stage を子にする追加（IllegalOperationError #3783）<br>`addChildAt`: Stage を子にする追加（IllegalOperationError #3783） |
| `EventDispatcher` | 2 | `addEventListener`: DisplayObject への exitFrame・frameConstructed・render のリスナー（Host は配らない）／stage でない物への activate・deactivate のリスナー（Host は stage だけへ配る） |
| `LoaderInfo` | 2 | `bytesLoaded`: 読込みの情報（FlashEnvironment.Movie）が未設定のとき<br>`parameters`: 読込みの情報（FlashEnvironment.Movie）が未設定のとき |
| `Math` | 2 | `pow`: x が -Infinity で y が負の整数でない有限の数<br>`random`: 乱数の種（FlashEnvironment.RandomSeed）が未設定か 0 のとき |
| `Stage` | 2 | `__as3_CycleFocus`: 拡大・回転・z のある TextField の Tab の順<br>`__as3_PressMouse`: 選べないタイムラインの TextField・図形・回転か傾きか z のある Bitmap・拡大か回転か z のある TextField の押下の当たり判定 |
| `TextLayout` | 2 | `FromFormat`: 書式（font・size・bold・letterSpacing・align）を書いていない AS3 の TextField の文字・左揃えでない文字<br>`FromTimeline`: タイムラインの欄の、複数行・左揃えでない文字の置き方 |
| `URLVariables` | 2 | `toString`: Array・null・undefined の値と整数の形の名前<br>`（構築）`: 生の +・形の誤りの %・UTF-8 でない %XX の列・NUL・対にならないサロゲートを含む文字列 |
| `DeviceFont` | 1 | `AdvanceEm`: ＭＳ ゴシックでない機器のフォント・表に無い字 |
| `IME` | 1 | `enabled（読取り）`: 書く前の読取り |
| `Mouse` | 1 | `cursor（書込み）`: hand・ibeam・arrow の書込み（受理は auto と button だけ） |
| `Vector` | 1 | `From`: length が 2^31 以上の Array からの変換 |

- 1 メンバーに複数付く（形ごとに 1 つ）。完全な印の数には入らない。

## Embed

| 分類 | Embed メタデータ | うち symbol 形式 |
|---|---:|---:|
| Logic | 764 | 764 |
| 資産（Asset） | 246 | 156 |
| AccessClass（Deferred） | 1 | 1 |
| Flex（`mx/`。対象外） | 0 | 0 |
| 計 | 1,011 | 921 |

- Embed メタデータは AST のメタタグのうち `tagName` が `Embed` のものの数、symbol 形式はそのうち `symbol` 属性を持つもの（`[Embed(source=…, symbol=…)]`。FFDec が SWF のシンボルとクラスを結び付けた形）。
- クラスの Embed は生成物へ含めず、生成物のヘッダに source・symbol を記録する（設計 §4.5。Logic のシンボルはすべて空の DefineSprite）。資産のクラスの中身は、構築のときに環境の資産の口から受け取る（供給は段2・段3）。

## 宣言のない裸の名前

| ファイル | 名前の数 | 名前 |
|---|---:|---|
| `AccessClass.as` | 6 | `areaNL` `flag` `temp0` `temp1` `temp2` `temp3` |

- ローカル・自クラスと基底のメンバー・型・最上位の名前のどれでもない裸の名前のうち、確認済みの一覧（原作 SWF の命令 findproperty・getlex で確かめた「ファイル → 名前」。既定は `tools/As3Transpiler/script-globals.txt`）にあるもの。スクリプトのグローバルオブジェクトの動的なプロパティとして生成する（設計 §4.7）。表は、生成物が実際にその形で読み書きした名前。
- 一覧に無い解決できない裸の名前は、代入があっても診断（`ExternalApi.UnregisteredMember`・`UnresolvedIdentifier`。代入先の診断は、詳細の末尾が「（裸の名前への代入）」）。Runtime に足りない Flash のメンバーと、生成器には見分けられないため。一覧にあるのに入力に無いファイル・生成物で 1 回も使われない名前があると、生成器が入力の誤り（`Input.ScriptGlobals`）で失敗し、この表は作られない。

## 入力の差分

| 種類 | ファイル | 行 |
|---|---|---|
| `fix` | `Chara.as` | 938-939 |
| `fix` | `EndingImage.as` | 953-955 |
| `fix` | `FontClass.as` | 158-159 |
| `fix` | `KrakenParts.as` | 827-828 |
| `fix` | `PlayScreen.as` | 2222 |
| `fix` | `PlayScreen.as` | 3603-3604 |
| `fix` | `PlayScreen.as` | 3703-3704 |
| `fix` | `PlayScreen.as` | 4702-4703 |
| `fix` | `PlayScreen.as` | 4704-4705 |
| `fix` | `PlayScreen.as` | 4758-4759 |
| `fix` | `PlayScreen.as` | 4760-4761 |
| `fix` | `PutLightningSC.as` | 41-42 |
| `fix` | `PutMeteorSC.as` | 41-42 |
| `fix` | `StrongHold.as` | 183-184 |
| `fix` | `Summon.as` | 325-326 |
| `intent` | `Sounds.as` | 619-624 |
| `intent` | `AccessClass.as` | 439 |
| `intent` | `AccessClass.as` | 368 |
| `intent` | `AccessClass.as` | 396-397 |
| `intent` | `AccessClass.as` | 1184-1185 |
| `intent` | `Main.as` | 81 |
| `intent` | `Main.as` | 458 |
| `intent` | `PlayScreen.as` | 211 |
| `intent` | `PlayScreen.as` | 1327-1328 |
| `intent` | `PlayScreen.as` | 1355 |
| `intent` | `PlayScreen.as` | 1357 |
| `intent` | `PlayScreen.as` | 1468 |
| `intent` | `PlayScreen.as` | 1494 |
| `intent` | `PlayScreen.as` | 1846 |
| `intent` | `PlayScreen.as` | 2315 |
| `intent` | `PlayScreen.as` | 6202 |
| `intent` | `PlayScreen.as` | 6208 |
| `intent` | `PlayScreen.as` | 6236 |
| `intent` | `PlayScreen.as` | 6294 |
| `intent` | `PlayerChara.as` | 149 |
| `intent` | `ThrowItem.as` | 87-88 |
| `intent` | `ThrowItem.as` | 92-93 |
| `intent` | `PlayScreen.as` | 1868 |
| `intent` | `PlayScreen.as` | 1872 |
| `intent` | `FadeIn.as` | 27 |
| `intent` | `LocateItemSlot.as` | 180 |
| `intent` | `LocateItemSlot.as` | 188 |
| `intent` | `PlayScreen.as` | 2106 |
| `intent` | `PoisonEffectBall.as` | 72 |
| `intent` | `StunEffect.as` | 47 |
| `intent` | `StunEffect.as` | 63 |
| `intent` | `ColdEffect.as` | 74 |
| `intent` | `ColdEffect.as` | 90 |
| `intent` | `FreezeEffect.as` | 74 |
| `intent` | `FreezeEffect.as` | 90 |
| `intent` | `StiffEffect.as` | 74 |
| `intent` | `StiffEffect.as` | 90 |
| `intent` | `StunSC.as` | 112 |
| `intent` | `StunSC.as` | 118 |
| `intent` | `Cow.as` | 305 |
| `intent` | `AccessClass.as` | 777-778 |
| `intent` | `AccessClass.as` | 393 |
| `intent` | `AccessClass.as` | 1089 |
| `intent` | `AccessClass.as` | 1440 |
| `intent` | `AccessClass.as` | 1182 |
| `intent` | `AccessClass.as` | 378 |
| `intent` | `AccessClass.as` | 1214 |
| `intent` | `AccessClass.as` | 1216 |
| `intent` | `AccessClass.as` | 1405 |
| `intent` | `MapIcon.as` | 26 |
| `intent` | `MapIcon.as` | 45 |
| `intent` | `MapIcon.as` | 149 |
| `intent` | `MapIcon.as` | 214 |
| `intent` | `MapIcon.as` | 220 |
| `intent` | `RePlay.as` | 17 |
| `intent` | `RePlay.as` | 68 |
| `intent` | `RePlay.as` | 147 |
| `intent` | `RePlay.as` | 240 |
| `intent` | `AccessClass.as` | 1009 |
| `intent` | `AccessClass.as` | 1000 |
| `intent` | `AccessClass.as` | 1071 |
| `intent` | `GraveWindow.as` | 230 |
| `intent` | `MesDialog.as` | 344 |
| `intent` | `TitleScreen.as` | 2740 |
| `intent` | `AccessClass.as` | 1706 |
| `intent` | `AccessClass.as` | 1158-1164 |
| `intent` | `AccessClass.as` | 1168 |
| `intent` | `AccessClass.as` | 1174-1175 |
| `intent` | `AccessClass.as` | 796 |
| `intent` | `GiftLog.as` | 66 |
| `intent` | `AccessClass.as` | 449 |
| `intent` | `AccessClass.as` | 779 |
| `intent` | `PlayScreen.as` | 8 |
| `intent` | `PlayScreen.as` | 616 |
| `intent` | `PlayScreen.as` | 677 |
| `intent` | `PlayScreen.as` | 704 |
| `intent` | `DeadEffect.as` | 61 |
| `intent` | `DeadEffect.as` | 72 |
| `intent` | `DeadEffect.as` | 76 |
| `intent` | `DeadEffect.as` | 93 |
| `intent` | `DeadEffect.as` | 114 |
| `intent` | `MagicKompas.as` | 13-14 |
| `intent` | `MagicKompas.as` | 36 |
| `intent` | `BagGet.as` | 13-14 |
| `intent` | `BagGet.as` | 36 |
| `intent` | `LocateItemSlot.as` | 195 |
| `intent` | `LocateItemSlot.as` | 200-201 |
| `intent` | `LocateItemSlot.as` | 205 |
| `intent` | `Main.as` | 27 |
| `intent` | `Main.as` | 252 |
| `intent` | `AccessClass.as` | 41 |
| `intent` | `AccessClass.as` | 333 |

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
