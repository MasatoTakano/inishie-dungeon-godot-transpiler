"""既存パーサーとの実接続で、原文・診断・調査境界を確認する。"""

import importlib.util
import hashlib
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
TEMP = Path(tempfile.gettempdir()) / "opencode"
TEMP.mkdir(exist_ok=True)
SPEC = importlib.util.find_spec("frontend")
if SPEC:
    import frontend


def nodes(node):
    yield node
    for child in node["children"]:
        yield from nodes(child)


class FrontendTests(unittest.TestCase):
    def setUp(self):
        self.assertIsNotNone(SPEC, "既存AS3パーサーのブリッジが未実装")

    def test_原作の宣言と関数本体と位置を保持する(self):
        source = ROOT / "ffdec_export/script/scripts/MTrandom.as"
        result = frontend.parse_source(source)
        self.assertTrue(result["success"], result["diagnostics"])
        self.assertEqual([], result["diagnostics"])
        self.assertEqual("MTrandom.as", result["source"])
        all_nodes = list(nodes(result["ast"]))
        functions = {n["name"]: n for n in all_nodes if n["nodeId"] == "FunctionID"}
        self.assertEqual({"MTrandom", "initialize", "getInt32", "nextInt", "nextInt2"}, set(functions))
        self.assertEqual("Number", functions["nextInt2"]["declaredType"])
        self.assertEqual("*", functions["getInt32"]["declaredType"])
        self.assertTrue(any(n["nodeId"] == "ReturnStatementID" for n in nodes(functions["nextInt2"])))
        self.assertTrue(any(n.get("name") == "mt" and n.get("declaredType") == "Vector.<uint>" for n in all_nodes))
        literal = next(n for n in all_nodes if n.get("value") == "4294967296")
        text = source.read_bytes().decode("utf-8")
        self.assertEqual("4294967296", text[literal["position"]["start"]:literal["position"]["end"]])
        self.assertEqual(102, literal["position"]["line"])
        self.assertIn(">>>", {n.get("operator") for n in all_nodes})

    def test_不正な関数本体の復旧ASTを成功扱いしない(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as directory:
            source = Path(directory) / "Broken.as"
            source.write_text("package { public class Broken { public function f():void { var x:int = ; } } }", encoding="utf-8")
            result = frontend.parse_source(source)
        self.assertFalse(result["success"])
        self.assertTrue(result["diagnostics"])
        self.assertTrue(result["diagnostics"][0]["code"])
        self.assertGreaterEqual(result["diagnostics"][0]["position"]["line"], 1)

    def test_再生成指紋はCRLFだけをLF化し原文hashと位置を保持する(self):
        text = "package {\n// 単独CRも保持する\rpublic class Probe {\npublic function Probe() {}\npublic function value():int { return 7; }\n} }\n"
        lf = text.encode("utf-8")
        crlf = lf.replace(b"\n", b"\r\n")
        changed = lf.replace(b"return 7", b"return 8")
        with tempfile.TemporaryDirectory(dir=TEMP) as directory:
            source = Path(directory) / "Probe.as"
            results = []
            for data in (lf, crlf, changed):
                source.write_bytes(data)
                result = frontend.parse_source(source)
                self.assertTrue(result["success"], result["diagnostics"])
                self.assertEqual(hashlib.sha256(data).hexdigest(), result["sourceSha256"])
                self.assertEqual(len(data), result["sourceByteCount"])
                original_text = data.decode("utf-8")
                returned = next(n for n in nodes(result["ast"]) if n["nodeId"] == "ReturnStatementID")
                self.assertEqual(original_text.index("return"), returned["position"]["start"])
                results.append(result)
            self.assertNotEqual(results[0]["sourceSha256"], results[1]["sourceSha256"])
            self.assertEqual(hashlib.sha256(lf).hexdigest(), results[0].get("sourceTextSha256"))
            self.assertEqual(results[0]["sourceTextSha256"], results[1]["sourceTextSha256"])
            self.assertEqual(hashlib.sha256(changed).hexdigest(), results[2]["sourceTextSha256"])
            self.assertNotEqual(results[0]["sourceTextSha256"], results[2]["sourceTextSha256"])

    def test_正規表現リテラルはパターンとフラグを保持する(self):
        # schemaVersion = 1 への追加項目 regexFlags（既存の項目 value・literalType は変えない）。value はパターンだけ（区切りの / とフラグを
        # 含まない。エスケープは原文のまま）。regexFlags は Royale の IRegExpLiteralNode.getFlagString()（フラグなしは空文字列）。
        text = (r"package { public class Probe { public function f(s:String):Array { "
                r"var a:RegExp = /{user}/g; var b:Array = s.split(/\n|\r/); var c:RegExp = /(\d)\//gi; return [a,b,c]; } } }")
        with tempfile.TemporaryDirectory(dir=TEMP) as directory:
            source = Path(directory) / "Probe.as"
            source.write_text(text, encoding="utf-8")
            result = frontend.parse_source(source)
        self.assertTrue(result["success"], result["diagnostics"])
        literals = [n for n in nodes(result["ast"]) if n["nodeId"] == "LiteralRegexID"]
        self.assertEqual(["{user}", r"\n|\r", r"(\d)\/"], [n["value"] for n in literals])
        self.assertEqual(["g", ""], [n["regexFlags"] for n in literals[:2]])
        self.assertEqual({"g", "i"}, set(literals[2]["regexFlags"]))
        self.assertEqual(2, len(literals[2]["regexFlags"]))
        self.assertEqual({"REGEXP"}, {n["literalType"] for n in literals})
        # ほかのリテラルには付かない。
        self.assertFalse(any("regexFlags" in n for n in nodes(result["ast"]) if n["nodeId"] != "LiteralRegexID"))

    def test_欠落と空のディレクトリを拒否する(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as directory:
            root = Path(directory)
            with self.assertRaisesRegex(ValueError, "存在"):
                frontend.survey(root / "missing", root / "out")
            with self.assertRaisesRegex(ValueError, "AS3"):
                frontend.survey(root, root / "out")

    def test_調査の実ASTから構文とFlash依存と型を集計する(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as directory:
            root = Path(directory)
            source = root / "Sample.as"
            source.write_text("package { import flash.display.Sprite; [Bindable] public class Sample { public var item:*; public function f():* { return null; } } }", encoding="utf-8")
            result = frontend.survey(root, root / "out")
            self.assertEqual(1, result["fileCount"])
            self.assertEqual(1, result["successCount"])
            self.assertEqual(2, len(result["wildcardDeclarations"]))
            self.assertEqual(1, result["flashImports"]["flash.display.Sprite"])
            self.assertEqual(1, result["nodeKinds"]["ReturnStatementID"])
            self.assertEqual(1, result["nodeKinds"]["MetaTagsID"])
            self.assertEqual(0, result["generatedCSharpCount"])
            self.assertEqual(64, len(result["sourceManifestSha256"]))
            self.assertEqual([], result["files"][0]["diagnostics"])
            self.assertEqual(result, frontend.summarize(root / "out"))


if __name__ == "__main__":
    unittest.main(verbosity=2)
