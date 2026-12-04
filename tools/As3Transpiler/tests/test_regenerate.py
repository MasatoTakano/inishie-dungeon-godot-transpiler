"""実CLIでfresh解析・生成・バイト比較と失敗時の非上書きを確認する（追跡生成物は MTrandom だけ）。入力の差分の一覧（Godot での起動の
設計 §5）は、生成元のファイルの差分だけを解析の前の写しへ当てる（既定の一覧に MTrandom の差分は無いので、追跡生成物は一致する）。"""

import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL = Path(__file__).resolve().parents[1]
ROOT = TOOL.parents[1]
TEMP = Path(tempfile.gettempdir()) / "opencode"
TEMP.mkdir(exist_ok=True)
ORIGINALS = ROOT / "ffdec_export/script/scripts"
GENERATED = TOOL / "Generated"
SOURCES = ["MTrandom.as"]
OUTPUTS = ["MTrandom.g.cs"]


class RegenerationTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory(dir=TEMP)
        self.addCleanup(self.directory.cleanup)
        self.temp = Path(self.directory.name)
        # 原文と比較対象の複製（Temp 上で改変する。追跡側には触れない）。
        self.sources = self.temp / "原作"
        self.expected = self.temp / "生成物"
        self.sources.mkdir()
        self.expected.mkdir()
        for name in SOURCES:
            shutil.copyfile(ORIGINALS / name, self.sources / name)
        for name in OUTPUTS:
            shutil.copyfile(GENERATED / name, self.expected / name)

    def check(self, *arguments):
        # ルート以外の作業ディレクトリ・日本語パスでも実プロセスを通す。
        result = subprocess.run(
            [sys.executable, str(TOOL / "regenerate.py"), "check", *map(str, arguments)],
            cwd=self.temp, capture_output=True, encoding="utf-8",
            env={**os.environ, "PYTHONIOENCODING": "utf-8", "PYTHONDONTWRITEBYTECODE": "1"},
        )
        return result.returncode, result.stdout + result.stderr

    def copies(self):
        return ("--source-dir", self.sources, "--expected-dir", self.expected)

    def assertLine(self, output, prefix, name):
        self.assertTrue(any(line.startswith(prefix) and line.split("（")[0].endswith(name) for line in output.splitlines()),
                        f"{prefix}…{name} の行がありません:\n{output}")

    def test_既定原作を現在パースして追跡済み生成物と一致する(self):
        before = {name: (GENERATED / name).read_bytes() for name in OUTPUTS}
        code, output = self.check()
        self.assertEqual(0, code, output)
        for name in OUTPUTS:
            self.assertLine(output, "再生成一致: ", name)
        for name in SOURCES:
            self.assertIn(f"解析成功: {name}", output)
        self.assertEqual(before, {name: (GENERATED / name).read_bytes() for name in OUTPUTS})

    def test_Tempで改変した生成物の不一致を拒否して上書きしない(self):
        target = self.expected / "MTrandom.g.cs"
        changed = target.read_bytes() + "// 意図的な改変\n".encode("utf-8")
        target.write_bytes(changed)
        # 相対パス指定（呼出し元の作業ディレクトリ基準）。
        code, output = self.check("--expected-dir", self.expected.name)
        self.assertEqual(1, code, output)
        self.assertLine(output, "再生成不一致: ", "MTrandom.g.cs")
        self.assertIn("追跡側 SHA256", output)
        self.assertIn("再生成側 SHA256", output)
        self.assertIn("比較対象は上書きしていません。", output)
        self.assertEqual(changed, target.read_bytes())

    def test_CRLFの原文もLFの追跡生成物と一致する(self):
        source = self.sources / "MTrandom.as"
        crlf = source.read_bytes().replace(b"\r\n", b"\n").replace(b"\n", b"\r\n")
        source.write_bytes(crlf)
        before = (self.expected / "MTrandom.g.cs").read_bytes()
        code, output = self.check(*self.copies())
        self.assertEqual(0, code, output)
        self.assertLine(output, "再生成一致: ", "MTrandom.g.cs")
        self.assertEqual(before, (self.expected / "MTrandom.g.cs").read_bytes())
        self.assertEqual(crlf, source.read_bytes())

    def test_比較対象の欠落を拒否して新規作成しない(self):
        missing = self.expected / "MTrandom.g.cs"
        missing.unlink()
        code, output = self.check(*self.copies())
        self.assertEqual(1, code, output)
        self.assertIn(f"比較対象が存在しません: {missing}", output)
        self.assertFalse(missing.exists())

    def test_ソース構文不正を拒否して過去の生成物を成功扱いしない(self):
        (self.sources / "MTrandom.as").write_text("package { public class MTrandom { public function f():void { var x:int = ; } } }", encoding="utf-8")
        before = (self.expected / "MTrandom.g.cs").read_bytes()
        code, output = self.check(*self.copies())
        self.assertEqual(1, code, output)
        self.assertIn("構文解析に失敗", output)
        self.assertIn("解析失敗: MTrandom.as", output)
        self.assertEqual(before, (self.expected / "MTrandom.g.cs").read_bytes())

    def test_解析成功でも未対応構文による生成失敗を拒否する(self):
        # static は未対応ノード（LanguageRule.UnsupportedNode の StaticID。原作に 0 件）。
        (self.sources / "MTrandom.as").write_text("package { public class MTrandom { public static var shared:int; public function MTrandom() {} } }", encoding="utf-8")
        before = (self.expected / "MTrandom.g.cs").read_bytes()
        code, output = self.check(*self.copies())
        self.assertEqual(1, code, output)
        self.assertIn("解析成功: MTrandom.as", output)
        self.assertIn("C#生成に失敗", output)
        self.assertIn("MTrandom.as:1", output)
        self.assertEqual(before, (self.expected / "MTrandom.g.cs").read_bytes())

    def test_原文変更は古いASTで隠さず再生成不一致になる(self):
        source = self.sources / "MTrandom.as"
        source.write_bytes(source.read_bytes().replace(b"1812433253", b"1812433251"))
        before = (self.expected / "MTrandom.g.cs").read_bytes()
        code, output = self.check(*self.copies())
        self.assertEqual(1, code, output)
        self.assertIn("解析成功: MTrandom.as", output)
        self.assertLine(output, "再生成不一致: ", "MTrandom.g.cs")
        self.assertEqual(before, (self.expected / "MTrandom.g.cs").read_bytes())

    def fixes(self, text):
        path = self.temp / "一覧.txt"
        path.write_text(text, encoding="utf-8")
        return path

    def test_入力の差分の一覧の生成元のファイルの差分を解析の前の写しへ当てる(self):
        # 一覧の差分（MTrandom の定数を変える意図差分）が当たると、生成物が追跡生成物と違う。原文は変えない。
        source = self.sources / "MTrandom.as"
        original = source.read_bytes()
        before = (self.expected / "MTrandom.g.cs").read_bytes()
        fixes = self.fixes("intent MTrandom.as:50\n根拠: テストの例\n- _loc2_ = 1812433253;\n+ _loc2_ = 1812433251;\n")
        code, output = self.check(*self.copies(), "--source-fixes", fixes)
        self.assertEqual(1, code, output)
        self.assertIn("解析成功: MTrandom.as", output)
        self.assertLine(output, "再生成不一致: ", "MTrandom.g.cs")
        self.assertEqual(original, source.read_bytes())
        self.assertEqual(before, (self.expected / "MTrandom.g.cs").read_bytes())

    def test_入力の差分の一覧の当てる文が無いと解析の前に止まり生成元のほかのファイルの差分は当てない(self):
        # 生成元（MTrandom.as）の差分で、当てる文が無い: 入力の誤り（終了 1）。解析しない。
        fixes = self.fixes("fix MTrandom.as:50\n根拠: テストの例\n- _loc2_ = 1;\n+ _loc2_ = 2;\n")
        code, output = self.check(*self.copies(), "--source-fixes", fixes)
        self.assertEqual(1, code, output)
        self.assertIn("一覧.txt:1: 当てる文が入力にありません: MTrandom.as:50 は「_loc2_ = 1812433253;」です", output)
        self.assertNotIn("解析成功", output)
        # 生成元でないファイルの差分は当てない（入力にそのファイルが無くてもよい）: 一致する。
        fixes = self.fixes("fix Gone.as:1\n根拠: テストの例\n- a\n+ b\n")
        code, output = self.check(*self.copies(), "--source-fixes", fixes)
        self.assertEqual(0, code, output)
        self.assertLine(output, "再生成一致: ", "MTrandom.g.cs")
        # 一覧の形の誤りは、生成元のファイルの差分が無くても入力の誤り（終了 1）。存在しない一覧は引数の誤り（終了 2）。
        code, output = self.check(*self.copies(), "--source-fixes", self.fixes("fix Gone.as:1\n- a\n+ b\n"))
        self.assertEqual(1, code, output)
        self.assertIn("一覧.txt:2: ", output)
        code, output = self.check(*self.copies(), "--source-fixes", self.temp / "ない.txt")
        self.assertEqual(2, code, output)
        self.assertIn("入力の差分の一覧が存在しません", output)

    def test_生成元の登録がない生成物を拒否する(self):
        extra = self.expected / "Extra.g.cs"
        extra.write_text("// 生成元のない生成物\n", encoding="utf-8")
        code, output = self.check(*self.copies())
        self.assertEqual(1, code, output)
        self.assertIn(f"生成元の登録がない生成物です: {extra}", output)


if __name__ == "__main__":
    unittest.main(verbosity=2)
