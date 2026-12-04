"""全ソース一括診断（設計 2026-11-30 §4.8）の diagnose.py を実プロセスで確かめる。

- 固定の小コーパス（tests/diagnose/corpus。名前・定数・式を原作から変えた fresh 入力）の進捗表と機械可読の結果が、固定の期待ファイル
  （tests/diagnose/expected）と一致すること。決定性は2回実行して比べるのではなく、固定の期待出力との一致で確かめる。
- コンパイル閉包とコンパイル成立の判定（参照先が生成に失敗した・ビルドのエラーがあるファイルは、直接にも推移的にも外れる）と、ビルドの
  エラーの対応付け。
- 進捗表の表（分類ごとの集計・コンパイルのエラーの上位・未実装の印・閉包の外の生成物）、ソースの指紋、生成器の指紋の対象、大分類の
  名前と設計の表の対応。
- 引数の誤り・空の入力（終了2）と入出力の失敗（終了1）。宣言のない裸の名前の一覧（設計 §4.7）が入力と合わないときの失敗（終了1）。
- 入力の差分の一覧（Godot での起動の設計 §5）を解析の前の写しへ当てること（生成物が直した文になる）と、一覧が入力と合わないときの失敗
  （終了1。解析の前に止まり、何も書かない）。

期待ファイルの更新: `py tools/As3Transpiler/tests/test_diagnose.py --update-expected`。
"""

import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL = Path(__file__).resolve().parents[1]
ROOT = TOOL.parents[1]
TEMP = Path(tempfile.gettempdir()) / "opencode"
TEMP.mkdir(exist_ok=True)
CORPUS = TOOL / "tests/diagnose/corpus"
EXPECTED = TOOL / "tests/diagnose/expected"
# 小コーパスの、宣言のない裸の名前の確認済みの一覧（diagnose.py の既定の一覧は原作の全ソースのもの）。
GLOBALS = TOOL / "tests/diagnose/script-globals.txt"
# 小コーパスの入力の差分の一覧（diagnose.py の既定の一覧は原作の全ソースのもの）。
FIXES = TOOL / "tests/diagnose/source-fixes.txt"
DESIGN = ROOT / "docs/superpowers/specs/2026-11-30-as3-transpiler-completion-design.md"
SHA256 = re.compile(r"[0-9a-f]{64}")
# 版に依る指紋（生成器・Runtime・集計・frontend のソース）は、コードを変えるたびに変わるので期待ファイルでは `<sha256>` に置き換えて
# 比べる。原文マニフェストの指紋は固定の小コーパスで決まるので置き換えない。未実装の印（完全な印と部分の印）の一覧も Runtime の版で決まる（小コーパスに
# 依らない）ので、期待ファイルでは `<stubs>` に置き換え、表の形は合成の入力のテストで確かめる。
MANIFEST_ROW = "| 原文マニフェスト"
MANIFEST_KEYS = {"sourceManifestSha256"}
STUB_HEADING = "## 未実装の印（`[As3Stub]`・`[As3PartialStub]`）\n\n"

sys.path.insert(0, str(TOOL))
import diagnose  # noqa: E402（TOOL を import の起点にしてから読む）


def mask_table(text):
    start = text.index(STUB_HEADING) + len(STUB_HEADING)
    text = text[:start] + "<stubs>\n\n" + text[text.index("\n## ", start) + 1:]
    return "".join(line if line.startswith(MANIFEST_ROW) else SHA256.sub("<sha256>", line) for line in text.splitlines(keepends=True))


def mask_result(result):
    for key, value in result["fingerprints"].items():
        if key not in MANIFEST_KEYS and isinstance(value, str):
            result["fingerprints"][key] = SHA256.sub("<sha256>", value)
    result["stubs"] = "<stubs>"
    result["partialStubs"] = "<stubs>"
    return result


def run_diagnose(*arguments, cwd):
    return subprocess.run(
        [sys.executable, str(TOOL / "diagnose.py"), *map(str, arguments)],
        cwd=cwd, capture_output=True, encoding="utf-8", errors="replace",
        env={**os.environ, "PYTHONIOENCODING": "utf-8", "PYTHONDONTWRITEBYTECODE": "1"},
    )


def update_expected():
    """期待ファイルを更新する: 小コーパスに diagnose.py を1回通し、版の指紋を `<sha256>` にして書く。数値は入力から手で数えて照合すること。"""
    with tempfile.TemporaryDirectory(dir=TEMP) as directory:
        table, result, code = Path(directory) / "As3Transpiler.md", Path(directory) / "result.json", Path(directory) / "code"
        process = run_diagnose("--source-dir", CORPUS, "--script-globals", GLOBALS, "--source-fixes", FIXES, "--output", table, "--result", result,
                               "--code-dir", code, cwd=directory)
        print(process.stdout + process.stderr)
        if process.returncode != 0:
            return process.returncode
        (EXPECTED / "As3Transpiler.md").write_bytes(mask_table(table.read_bytes().decode("utf-8")).encode("utf-8"))
        masked = mask_result(json.loads(result.read_text(encoding="utf-8")))
        (EXPECTED / "result.json").write_text(json.dumps(masked, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"期待ファイルを更新しました: {EXPECTED}。git diff で変更を確かめ、数値を入力から手で数えて照合してください。")
    return 0


def entry(source, generated=True, references=(), diagnostics=(), classification="Logic"):
    """diagnose コマンドの結果の1ファイル（純粋関数のテスト用）。"""
    return {"source": source, "classification": classification, "lines": 10, "embeds": 0, "symbolEmbeds": 0, "scriptGlobals": [], "success": generated,
            "generated": source.replace(".as", ".g.cs") if generated else None, "references": list(references), "diagnostics": list(diagnostics)}


def diagnostic(code, detail, line=3, message=None):
    return {"code": code, "line": line, "column": 5, "detail": detail, "message": message or f"{code} {detail}"}


def compile_error(number, message, line=3):
    return diagnostic("Compile.Error", number, line, message)


class DiagnoseTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory(dir=TEMP)
        self.addCleanup(self.directory.cleanup)
        self.temp = Path(self.directory.name)
        self.table = self.temp / "進捗表.md"
        self.result = self.temp / "結果.json"
        # 生成物の置き場は一時ディレクトリにする（既定の GeneratedAll は全ソースの生成物の置き場で、テストでは書き換えない）。
        self.code = self.temp / "生成物"

    def diagnose(self, *arguments):
        # ルート以外の作業ディレクトリ・日本語パスでも実プロセスを通す。
        result = run_diagnose(*arguments, "--code-dir", self.code, cwd=self.temp)
        return result.returncode, result.stdout + result.stderr

    def test_固定の小コーパスの進捗表と機械可読の結果は期待ファイルと一致する(self):
        # 置き場に残っていた古い生成物（今回は生成に失敗するファイルのもの）は消える。
        self.code.mkdir()
        (self.code / "Crack.g.cs").write_text("古い生成物", encoding="utf-8")
        code, output = self.diagnose("--source-dir", CORPUS, "--script-globals", GLOBALS, "--source-fixes", FIXES, "--output", self.table,
                                     "--result", self.result)
        self.assertEqual(0, code, output)
        # 進捗表は LF・BOM なしのバイト列まで一致する（指紋の版の値と、未実装の印の節だけを置き換える）。
        self.assertEqual((EXPECTED / "As3Transpiler.md").read_bytes(), mask_table(self.table.read_bytes().decode("utf-8")).encode("utf-8"))
        actual = json.loads(self.result.read_text(encoding="utf-8"))
        self.assertEqual(json.loads((EXPECTED / "result.json").read_text(encoding="utf-8")), mask_result(json.loads(self.result.read_text(encoding="utf-8"))))
        self.assertEqual(2, actual["schemaVersion"])
        self.assertEqual(["files", "fingerprints", "partialStubs", "schemaVersion", "sourceFixes", "stubs"], sorted(actual))

        # 期待ファイルとは別に、閉包の判定を入力から手で決めた値で確かめる。生成に失敗するのは Crack（switch は未対応ノード）と AccessClass
        # （確認済みの一覧に無い、宣言のない名前 temp2 の読取り）。Pebble の宣言のない名前 loose は、一覧（GLOBALS）にあるのでスクリプトの
        # グローバルとして生成する。資産の img_moss は空のクラスとして生成する。Flex（mx/）は診断も生成もしない。
        files = {f["source"]: f for f in actual["files"]}
        generated = sorted(s for s, f in files.items() if f["generated"] is not None)
        self.assertEqual(["Basket.as", "Cairn.as", "Drum.as", "Flag.as", "Gauge.as", "Glow.as", "Lamp.as", "Moss.as", "Pebble.as", "Ridge.as",
                          "Slope.as", "Stick.as", "Tally.as", "Weave.as", "img_moss.as"], generated)
        self.assertEqual({"AccessClass.as": "Deferred", "img_moss.as": "Asset", "mx/codec/Rune.as": "Flex"},
                         {s: f["classification"] for s, f in files.items() if f["classification"] != "Logic"})
        self.assertEqual([False, False], [files[s]["success"] for s in ("Crack.as", "AccessClass.as")])
        self.assertEqual(["LanguageRule.UnsupportedNode"], sorted({d["code"] for d in files["Crack.as"]["diagnostics"]}))
        self.assertEqual([("ExternalApi.UnregisteredMember", "Sprite.temp2")], [(d["code"], d["detail"]) for d in files["AccessClass.as"]["diagnostics"]])
        self.assertEqual({"Pebble.as": ["loose"]}, {s: f["scriptGlobals"] for s, f in files.items() if f["scriptGlobals"]})
        self.assertEqual(hashlib.sha256(GLOBALS.read_bytes().replace(b"\r\n", b"\n")).hexdigest(), actual["fingerprints"]["scriptGlobalsSha256"])
        # 入力の差分の一覧（FIXES）は、解析の前の写しへ当てる: Tally の 2 回目の複合代入は比較だけになり（生成物の 11 行目の条件に代入が
        # 無い）、意図差分の文字列が生成物に入る。入力（コーパス）は変えない。一覧の指紋と差分の一覧（種類・ファイル・行・行の数）を出す。
        self.assertEqual(hashlib.sha256(FIXES.read_bytes().replace(b"\r\n", b"\n")).hexdigest(), actual["fingerprints"]["sourceFixesSha256"])
        self.assertEqual([{"kind": "fix", "source": "Tally.as", "line": 10, "lines": 2}, {"kind": "intent", "source": "Tally.as", "line": 20, "lines": 1}],
                         actual["sourceFixes"])
        tally = (self.code / "Tally.g.cs").read_text(encoding="utf-8")
        condition = tally[tally.index('#line 11 "Tally.as"'):tally.index('#line 13 "Tally.as"')]
        self.assertIn("@limit", condition)
        self.assertNotIn("@_loc2_ =", condition)
        self.assertEqual(1, tally.count('#line 10 "Tally.as"'))
        self.assertIn('"high"', tally)
        self.assertNotIn('"low"', tally)
        self.assertIn(b"_loc2_ += 3 > this.limit", (CORPUS / "Tally.as").read_bytes())
        # Cairn は Pebble、Moss は資産の img_moss、Flag・Stick は Drum（どれも生成成立）だけを参照するので閉包に入る。Slope は生成に失敗した
        # Crack を直接、Ridge は Slope を介して推移的に参照するので外れる。
        self.assertEqual((["Pebble.as"], ["img_moss.as"], ["Drum.as"], ["Drum.as"], ["Crack.as"], ["Slope.as"]),
                         tuple(files[s]["references"] for s in ("Cairn.as", "Moss.as", "Flag.as", "Stick.as", "Slope.as", "Ridge.as")))
        closure = sorted(set(generated) - {"Slope.as", "Ridge.as"})
        self.assertEqual(closure, sorted(s for s, f in files.items() if f["closure"]))
        # 閉包の生成物は Runtime と一緒にビルドが通る（ビルドのエラーなし）ので、閉包の全部がコンパイル成立。
        self.assertEqual(closure, sorted(s for s, f in files.items() if f["compiled"]))
        self.assertEqual([], [d for f in actual["files"] for d in f["diagnostics"] if d["code"] == "Compile.Error"])
        # 生成物は置き場へ書く（生成に失敗したファイルの古い生成物は消す）。閉包の外の一覧は csproj が読む形（`;` 区切り）。
        self.assertEqual(sorted(files[s]["generated"] for s in generated), sorted(p.name for p in self.code.glob("*.g.cs")))
        self.assertEqual("Ridge.g.cs;Slope.g.cs", (self.code / "outside-closure.txt").read_text(encoding="utf-8"))
        # 未実装の印は Runtime の反射の一覧（型・メンバー・理由）。
        self.assertTrue(actual["stubs"])
        self.assertEqual({"type", "member", "reason"}, set(actual["stubs"][0]))
        self.assertTrue(actual["partialStubs"])
        self.assertEqual({"type", "member", "shape"}, set(actual["partialStubs"][0]))
        table = self.table.read_text(encoding="utf-8")
        self.assertIn(f"Runtime の未実装の印は {len(actual['stubs'])} 個", table)
        self.assertIn(f"一部の形だけが未実装の印は {len(actual['partialStubs'])} 個", table)
        # 時間とメモリは標準出力にだけ出す（進捗表・結果には入れない）。
        self.assertIn("生成物のビルド", output)
        self.assertIn("ピークのワーキングセット", output)

    def test_コンパイル成立は閉包のうち自ファイルと推移的な参照先のどれにもビルドのエラーがないもの(self):
        # 閉包: 生成成立の A〜E・G のうち、生成に失敗した F を参照する G は外れる。ビルドのエラーは A にだけある。
        files = [
            entry("A.as"),
            entry("B.as", references=["A.as"]),         # A を参照（A にだけエラー → B も不成立）
            entry("C.as", references=["B.as"]),         # B を介して A を参照（推移の1段）
            entry("D.as"),                              # 参照なし・エラーなし
            entry("E.as", references=["D.as"]),         # 成立した D だけを参照
            entry("F.as", generated=False, diagnostics=[diagnostic("LanguageRule.UnsupportedNode", "SwitchID")]),
            entry("G.as", references=["F.as"]),         # 生成に失敗した F を参照（閉包の外）
        ]
        members = diagnose.closure(files)
        self.assertEqual({"A.as", "B.as", "C.as", "D.as", "E.as"}, members)
        error = compile_error("CS0103", "The name 'missing' does not exist in the current context", 7)
        merged = {f["source"]: f for f in diagnose.merge(files, members, {"A.as": [error]})}
        self.assertEqual(["A.as", "B.as", "C.as", "D.as", "E.as", "F.as", "G.as"], list(merged))
        self.assertEqual({"A.as": (True, False), "B.as": (True, False), "C.as": (True, False), "D.as": (True, True), "E.as": (True, True),
                          "F.as": (False, False), "G.as": (False, False)},
                         {s: (f["closure"], f["compiled"]) for s, f in merged.items()})
        # 閉包に入ってエラーが付く経路: 生成器の診断の後に Compile.Error を加え、生成成立（success）は生成器の診断だけで決めた値のまま。
        self.assertEqual(([error], True), (merged["A.as"]["diagnostics"], merged["A.as"]["success"]))
        self.assertEqual([], merged["B.as"]["diagnostics"])
        self.assertEqual(files[5]["diagnostics"], merged["F.as"]["diagnostics"])
        # 行数・Embed の数・生成物・参照はそのまま引き継ぐ。
        self.assertEqual({k: v for k, v in files[2].items() if k != "diagnostics"},
                         {k: v for k, v in merged["C.as"].items() if k not in ("closure", "compiled", "diagnostics")})

    def test_閉包内の循環参照はエラーがあれば循環全体とそれを参照するファイルが不成立でなければ成立のまま(self):
        # A↔B の循環で B にだけエラー、C は A を参照。D↔E はエラーのない循環で、F は D を参照。
        files = [
            entry("A.as", references=["B.as"]),
            entry("B.as", references=["A.as"]),
            entry("C.as", references=["A.as"]),
            entry("D.as", references=["E.as"]),
            entry("E.as", references=["D.as"]),
            entry("F.as", references=["D.as"]),
        ]
        members = diagnose.closure(files)
        self.assertEqual({"A.as", "B.as", "C.as", "D.as", "E.as", "F.as"}, members)
        error = compile_error("CS0103", "The name 'gone' does not exist in the current context", 4)
        merged = diagnose.merge(files, members, {"B.as": [error]})
        self.assertEqual({"A.as": False, "B.as": False, "C.as": False, "D.as": True, "E.as": True, "F.as": True},
                         {f["source"]: f["compiled"] for f in merged})
        self.assertTrue(all(f["closure"] for f in merged))
        self.assertEqual({"B.as": [error]}, {f["source"]: f["diagnostics"] for f in merged if f["diagnostics"]})

    def merged(self):
        """表のテストの入力: Logic 4（A・B はビルドのエラー、F は生成に失敗、G は F を参照）、資産 1、AccessClass 1（生成に失敗）、Flex 1。"""
        files = [
            entry("A.as"),
            entry("B.as", references=["A.as"]),
            entry("F.as", generated=False, diagnostics=[diagnostic("LanguageRule.UnsupportedNode", "SwitchID"),
                                                        diagnostic("LanguageRule.UnsupportedNode", "SwitchID", 9)]),
            entry("G.as", references=["F.as"]),
            entry("img_a.as", classification="Asset"),
            entry("AccessClass.as", generated=False, classification="Deferred",
                  diagnostics=[diagnostic("ExternalApi.UnresolvedIdentifier", "flag"), diagnostic("LanguageRule.UnsupportedNode", "Op_AtID")]),
            {**entry("mx/Zip.as", generated=False, classification="Flex"), "success": True},
        ]
        errors = {
            "A.as": [compile_error("CS0103", "The name 'one' does not exist in the current context", 4),
                     compile_error("CS0103", "The name 'two' does not exist in the current context", 8),
                     compile_error("CS0029", "Cannot implicitly convert type 'int' to 'string'", 9)],
            "B.as": [compile_error("CS0103", "The name 'three' does not exist in the current context", 2)],
        }
        return diagnose.merge(files, diagnose.closure(files), errors)

    def test_分類ごとの集計は対象の分類を別の行で数え対象外のFlexは数だけを出す(self):
        rows = diagnose.summary_table(self.merged())
        # 列: 分類・ファイル・行・生成成立・その行・閉包・コンパイル成立・その行・生成器の診断・ビルドのエラー。
        self.assertEqual("| Logic | 4 | 40 | 3 | 30 | 2 | 0 | 0 | 2 | 4 |", rows[2])
        self.assertEqual("| 資産（Asset） | 1 | 10 | 1 | 10 | 1 | 1 | 10 | 0 | 0 |", rows[3])
        self.assertEqual("| AccessClass（Deferred） | 1 | 10 | 0 | 0 | 0 | 0 | 0 | 2 | 0 |", rows[4])
        self.assertEqual("| Flex（`mx/`。対象外） | 1 | 10 | — | — | — | — | — | — | — |", rows[5])
        self.assertEqual("| **対象の計**（Logic・資産・AccessClass） | 6 | 60 | 4 | 40 | 3 | 1 | 10 | 4 | 4 |", rows[6])

    def test_診断コードの集計は生成器の診断だけを分類ごとの件数つきで数える(self):
        targets = [f for f in self.merged() if f["classification"] != "Flex"]
        rows = diagnose.code_table(targets)
        # ビルドのエラー（Compile.Error）は入れない。件数の多い順、同数はコードの順。
        self.assertEqual(["| `LanguageRule.UnsupportedNode` | 言語規則 | 3 | 2 | 20 | 2 | 0 | 1 |",
                          "| `ExternalApi.UnresolvedIdentifier` | 外部 API | 1 | 1 | 10 | 0 | 0 | 1 |"], rows[2:])
        details = diagnose.detail_table(targets)
        self.assertEqual("全 3 種・4 件のうち、件数の上位 3 種。", details[0])
        self.assertEqual(["| `LanguageRule.UnsupportedNode` | `SwitchID` | 2 | 1 |", "| `ExternalApi.UnresolvedIdentifier` | `flag` | 1 | 1 |",
                          "| `LanguageRule.UnsupportedNode` | `Op_AtID` | 1 | 1 |"], details[4:])

    def test_コンパイルのエラーの表はCSの番号ごとと文言ごとに件数と影響ファイルと代表例を出す(self):
        files = self.merged()
        # CS の番号ごと: 件数の多い順。代表例は、source・行の順で最初のもの。
        self.assertEqual(["| `CS0103` | 3 | 2 | `A.as:4` The name 'one' does not exist in the current context |",
                          "| `CS0029` | 1 | 1 | `A.as:9` Cannot implicitly convert type 'int' to 'string' |"], diagnose.error_table(files)[2:])
        # 文言ごと: 引用の中の名前を '…' にまとめる。
        messages = diagnose.message_table(files)
        self.assertEqual("全 2 種のうち、件数の上位 2 種。", messages[0])
        self.assertEqual(["| `CS0103` | The name '…' does not exist in the current context | 3 | 2 | `A.as:4` The name 'one' does not exist in the current context |",
                          "| `CS0029` | Cannot implicitly convert type '…' to '…' | 1 | 1 | `A.as:9` Cannot implicitly convert type 'int' to 'string' |"],
                         messages[4:])
        # エラーがないとき。
        clean = diagnose.merge([entry("A.as")], {"A.as"}, {})
        self.assertEqual("| （エラーなし） | | | |", diagnose.error_table(clean)[2])
        self.assertEqual("| （エラーなし） | | | | |", diagnose.message_table(clean)[4])

    def test_閉包の外の生成物は閉包の外の参照先と一緒に出す(self):
        rows = diagnose.outside_rows(self.merged())
        self.assertEqual("コンパイル閉包の外の生成物（ビルドに入れていない）: 1 ファイル。", rows[0])
        self.assertEqual(["| G.as | F.as |"], rows[4:])
        clean = diagnose.merge([entry("A.as")], {"A.as"}, {})
        self.assertEqual(["コンパイル閉包の外の生成物はない（生成成立のファイルを全部ビルドした）。"], diagnose.outside_rows(clean))

    def test_未実装の印の表は型ごとの数の多い順でアクセサーの印も1つずつ数える(self):
        stubs = [
            {"type": "Date", "member": "getTime", "reason": "r"},
            {"type": "Stage", "member": "quality（読取り）", "reason": "r"},
            {"type": "Vector", "member": "splice", "reason": "r"},
            {"type": "Date", "member": "（構築）", "reason": "r"},
            {"type": "Date", "member": "setTime", "reason": "r"},
        ]
        self.assertEqual(["| 型 | 印の数 | メンバー |", "|---|---:|---|", "| `Date` | 3 | `getTime`・`（構築）`・`setTime` |",
                          "| `Stage` | 1 | `quality（読取り）` |", "| `Vector` | 1 | `splice` |"], diagnose.stub_table(stubs))
        self.assertEqual("| （印なし） | | |", diagnose.stub_table([])[2])

    def test_部分の印の表は型ごとの数の多い順でメンバーごとに形を並べる(self):
        partial = [
            {"type": "Math", "member": "pow", "shape": "形A"},
            {"type": "String", "member": "replace", "shape": "形B"},
            {"type": "String", "member": "replace", "shape": "形C|D"},
            {"type": "String", "member": "split", "shape": "形E"},
        ]
        self.assertEqual(["| 型 | 印の数 | メンバーと未実装の形 |", "|---|---:|---|",
                          "| `String` | 3 | `replace`: 形B／形C\\|D<br>`split`: 形E |", "| `Math` | 1 | `pow`: 形A |"],
                         diagnose.partial_stub_table(partial))
        self.assertEqual("| （印なし） | | |", diagnose.partial_stub_table([])[2])

    def test_宣言のない裸の名前の表は名前のあるファイルだけを出す(self):
        files = [entry("甲.as"), {**entry("乙.as"), "scriptGlobals": ["flag", "temp|0"]}]
        self.assertEqual(["| ファイル | 名前の数 | 名前 |", "|---|---:|---|", "| `乙.as` | 2 | `flag` `temp\\|0` |"], diagnose.script_global_table(files))
        self.assertEqual("| （なし） | | |", diagnose.script_global_table([entry("甲.as")])[2])

    def test_ソースの指紋はCRLFとLFと入力の順に依らず定義どおり(self):
        base = self.temp / "基準"
        (base / "サブ").mkdir(parents=True)
        first, second = base / "サブ" / "甲.cs", base / "a.csproj"
        texts = {first: "class 甲 {}\n// 二行目\n", second: "<Project />\n"}
        for path, text in texts.items():
            path.write_bytes(text.encode("utf-8"))
        value = diagnose.source_fingerprint(base, [first, second])
        # 定義: 「基準からの相対パス（`/` 区切り）TAB CRLF だけを LF にしたテキストの SHA256 LF」を序数順に連ねた UTF-8 の SHA256。
        lines = sorted(f"{path.relative_to(base).as_posix()}\t{hashlib.sha256(text.encode('utf-8')).hexdigest()}\n" for path, text in texts.items())
        self.assertEqual(hashlib.sha256("".join(lines).encode("utf-8")).hexdigest(), value)
        self.assertEqual(value, diagnose.source_fingerprint(base, [second, first]))
        first.write_bytes(texts[first].replace("\n", "\r\n").encode("utf-8"))
        self.assertEqual(value, diagnose.source_fingerprint(base, [first, second]))
        # 単独の CR は変えない（内容の違いとして指紋が変わる）。
        first.write_bytes(texts[first].replace("\n", "\r").encode("utf-8"))
        self.assertNotEqual(value, diagnose.source_fingerprint(base, [first, second]))

    def test_生成器の指紋の対象は生成器のcsprojがコンパイルするソースと一致する(self):
        # MSBuild の評価（ビルドはしない）で生成器の csproj の Compile 項目を取り出し、diagnose.py の対象（csproj を除く）と比べる。
        # 全ファイルの生成物の置き場（GeneratedAll）は、生成器の csproj の既定の glob から外してある。
        result = subprocess.run(["dotnet", "msbuild", str(TOOL / "As3Transpiler.csproj"), "-nologo", "-getItem:Compile"],
                                capture_output=True, encoding="utf-8", errors="replace")
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        compiled = sorted(os.path.normcase(item["FullPath"]) for item in json.loads(result.stdout)["Items"]["Compile"])
        self.assertEqual(compiled, sorted(os.path.normcase(str(path)) for path in diagnose.generator_sources()))
        self.assertIn(os.path.normcase(str(TOOL / "Translation/Translator.cs")), compiled)
        self.assertFalse(any(os.path.normcase(str(TOOL / "GeneratedAll")) in path for path in compiled))

    def test_全ファイルの生成物のcsprojはRuntimeへの参照と閉包の外の一覧の読取りを持つ(self):
        # diagnose.py は、既定でない置き場へこの csproj を写すとき、Runtime への相対参照を絶対パスへ置き換える。
        text = diagnose.GENERATED_PROJECT.read_text(encoding="utf-8")
        self.assertEqual(1, text.count(f'<ProjectReference Include="{diagnose.RUNTIME_REFERENCE}" />'))
        self.assertIn(diagnose.OUTSIDE_CLOSURE, text)
        self.assertIn('<Compile Include="*.g.cs" />', text)

    def test_大分類の名前は設計の診断コードの一覧の大分類と一致する(self):
        design = DESIGN.read_text(encoding="utf-8")
        start = design.index("**診断コードの一覧**")
        section = design[start:design.index("\n### ", start)]
        codes = set(re.findall(r"^\| [^|]+ \| `([A-Za-z]+\.[A-Za-z]+)` \|", section, re.MULTILINE))
        self.assertGreater(len(codes), 30)
        self.assertEqual({code.split(".")[0] for code in codes}, set(diagnose.CATEGORY_NAMES))
        # 表の大分類の列の名前も同じ。
        names = dict(re.findall(r"^\| ([^|]+) \| `([A-Za-z]+)\.[A-Za-z]+` \|", section, re.MULTILINE))
        self.assertEqual({category: name for name, category in names.items()}, diagnose.CATEGORY_NAMES)

    def test_ビルドのエラーは原文と生成物の位置から該当ファイルの診断にし対応しないエラーは拒否する(self):
        code = Path(r"C:\work\code")
        files = [{"source": "sub/Brk.as", "generated": "Brk.g.cs"}, {"source": "Ok.as", "generated": "Ok.g.cs"}]
        project = r" [C:\work\code\As3Transpiler.GeneratedAll.csproj]"
        text = "\n".join([
            # #line で原文へ対応付けた位置（Roslyn は #line の相対パスを生成物のディレクトリから解決する）。
            r"C:\work\code\sub\Brk.as(3,29): error CS0103: The name 'missing' does not exist in the current context" + project,
            # #line default の後（生成物の位置）。
            r"C:\work\code\Brk.g.cs(10,29): error CS0103: The name 'missing3' does not exist in the current context" + project,
            # 警告は記録しない。同じエラーの重複（MSBuild の要約、ファイルログの行頭のノードの印 `1:7>` 付き）は1件にする。
            r"C:\work\code\Ok.g.cs(4,5): warning CS0162: Unreachable code detected" + project,
            r"1:7>C:\work\code\sub\Brk.as(3,29): error CS0103: The name 'missing' does not exist in the current context" + project,
        ])
        self.assertEqual({"sub/Brk.as": [
            {"code": "Compile.Error", "line": 3, "column": 29, "detail": "CS0103",
             "message": "The name 'missing' does not exist in the current context"},
            {"code": "Compile.Error", "line": 10, "column": 29, "detail": "CS0103",
             "message": "The name 'missing3' does not exist in the current context（位置は生成物 Brk.g.cs）"},
        ]}, diagnose.build_errors(text, code, files))
        for unattributed in [
            r"CSC : error CS5001: Program does not contain a static 'Main' method suitable for an entry point" + project,
            r"C:\work\other\X.cs(1,1): error CS1002: ; expected" + project,
        ]:
            with self.assertRaises(diagnose.BuildFailure):
                diagnose.build_errors(unattributed, code, files)

    def test_宣言のない裸の名前の一覧が入力と合わなければ終了1で存在しなければ終了2で何も書かない(self):
        # 既定の一覧（原作の全ソースのもの。AccessClass の 6 つの名前）を小コーパスに使う: 小コーパスの AccessClass は temp2 を読むだけで、
        # ほかの 5 つの名前を使わない。生成器が入力の誤り（Input.ScriptGlobals）で失敗し、進捗表も結果も書かない（黙って読み飛ばさない）。
        code, output = self.diagnose("--source-dir", CORPUS, "--source-fixes", FIXES, "--output", self.table, "--result", self.result)
        self.assertEqual(1, code, output)
        self.assertIn("C#生成器の診断に失敗しました", output)
        self.assertIn("script-globals.txt:", output)
        self.assertIn("Input.ScriptGlobals: 宣言のない裸の名前の一覧の名前が、宣言のない裸の名前として使われていません: AccessClass.as の temp0", output)
        self.assertNotIn("AccessClass.as の temp2", output)
        self.assertFalse(self.table.exists() or self.result.exists())
        # 存在しない一覧は引数の誤り（解析の前）。
        code, output = self.diagnose("--source-dir", CORPUS, "--script-globals", self.temp / "ない.txt", "--source-fixes", FIXES, "--output", self.table,
                                     "--result", self.result)
        self.assertEqual(2, code, output)
        self.assertIn("宣言のない裸の名前の一覧が存在しません", output)
        self.assertFalse(self.table.exists() or self.result.exists())

    def test_入力の差分の一覧が入力と合わなければ解析の前に終了1で存在しなければ終了2で何も書かない(self):
        # 既定の一覧（原作の全ソースのもの）は、小コーパスに無いファイル（原作の Chara.as ほか）を持つ: 入力の誤りで止まる。
        code, output = self.diagnose("--source-dir", CORPUS, "--script-globals", GLOBALS, "--output", self.table, "--result", self.result)
        self.assertEqual(1, code, output)
        self.assertIn("source-fixes.txt:", output)
        self.assertIn("一覧のファイルが、入力にありません: ", output)
        self.assertNotIn("調査結果", output)  # survey（解析）を起動していない
        self.assertFalse(self.table.exists() or self.result.exists())
        # 当てる文が無い（FFDec の出力が変わった）・形の誤り: 入力の誤りで止まる。
        for text, message in (("fix Tally.as:10\n根拠: x\n- _loc2_ += 4;\n+ _loc2_ += 5;\n", "当てる文が入力にありません: Tally.as:10 は「_loc2_ += 3;」です"),
                              ("fix Tally.as:10\n根拠: x\n- _loc2_ += 3;\n", "直した文（+ の行）がありません")):
            fixes = self.temp / "一覧.txt"
            fixes.write_text(text, encoding="utf-8")
            code, output = self.diagnose("--source-dir", CORPUS, "--script-globals", GLOBALS, "--source-fixes", fixes, "--output", self.table,
                                         "--result", self.result)
            self.assertEqual(1, code, output)
            self.assertIn("一覧.txt:1: ", output)
            self.assertIn(message, output)
            self.assertNotIn("調査結果", output)
            self.assertFalse(self.table.exists() or self.result.exists())
        # 存在しない一覧は引数の誤り（解析の前）。
        code, output = self.diagnose("--source-dir", CORPUS, "--script-globals", GLOBALS, "--source-fixes", self.temp / "ない.txt", "--output", self.table,
                                     "--result", self.result)
        self.assertEqual(2, code, output)
        self.assertIn("入力の差分の一覧が存在しません", output)
        self.assertFalse(self.table.exists() or self.result.exists())

    def test_入力の差分の表は種類とファイルと行の範囲を一覧の順に出す(self):
        fixes = [{"kind": "fix", "source": "Tally.as", "line": 10, "lines": 2}, {"kind": "intent", "source": "sub/Bell.as", "line": 7, "lines": 1}]
        self.assertEqual(["| 種類 | ファイル | 行 |", "|---|---|---|", "| `fix` | `Tally.as` | 10-11 |", "| `intent` | `sub/Bell.as` | 7 |"],
                         diagnose.source_fix_table(fixes))
        self.assertEqual("| （なし） | | |", diagnose.source_fix_table([])[2])

    def test_AS3ファイルのない入力と存在しない入力ディレクトリは終了2で何も書かない(self):
        empty = self.temp / "空"
        empty.mkdir()
        for source in (empty, self.temp / "ない"):
            code, output = self.diagnose("--source-dir", source, "--output", self.table, "--result", self.result)
            self.assertEqual(2, code, output)
            self.assertIn("入力", output)
        self.assertFalse(self.table.exists() or self.result.exists() or self.code.exists())

    def test_引数の誤りは終了2(self):
        for arguments in (["--unknown"], ["check"], ["--source-dir"], ["--profile", "window-poc"]):
            code, output = self.diagnose(*arguments)
            self.assertEqual(2, code, output)

    def test_出力先のディレクトリがない場合は解析の前に終了1で何も書かない(self):
        for table, result in ((self.temp / "ない" / "進捗表.md", self.result), (self.table, self.temp / "ない" / "結果.json")):
            code, output = self.diagnose("--source-dir", CORPUS, "--output", table, "--result", result)
            self.assertEqual(1, code, output)
            self.assertIn("出力先のディレクトリが存在しません", output)
            self.assertNotIn("調査結果", output)  # survey（解析）を起動していない
            self.assertFalse(table.exists() or result.exists() or self.code.exists())

    def test_構文解析に失敗した入力は終了1で何も書かない(self):
        source = self.temp / "原作"
        source.mkdir()
        (source / "Broken.as").write_text("package { public class Broken { public function f():void { var x:int = ; } } }", encoding="utf-8")
        empty = self.temp / "空の一覧.txt"
        empty.write_text("# 差分なし\n", encoding="utf-8")
        code, output = self.diagnose("--source-dir", source, "--source-fixes", empty, "--output", self.table, "--result", self.result)
        self.assertEqual(1, code, output)
        self.assertIn("構文解析に失敗しました", output)
        self.assertFalse(self.table.exists() or self.result.exists() or self.code.exists())


if __name__ == "__main__":
    if sys.argv[1:] == ["--update-expected"]:
        raise SystemExit(update_expected())
    unittest.main(verbosity=2)
