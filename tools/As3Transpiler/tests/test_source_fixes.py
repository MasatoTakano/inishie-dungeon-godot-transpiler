"""入力の差分の一覧（source_fixes.py・source-fixes.txt。Godot での起動の設計 §5）を確かめる。

- 一覧の形（種類・ファイル・行・FFDec の文・直した文・根拠）を読むことと、形の誤り・同じ行の重複を入力の誤りで止めること。
- 解析の前の AS3 の写しへ当てること: 当てた行だけを変え、字下げと行末（CRLF・LF）と行の数を保つ。当てる文が無い（行が違う・行の外・
  ファイルが入力に無い）ときは入力の誤りで止め、何も書かない。
- CLI（apply）: ファイルを渡すと、そのファイルの差分だけを当てる（regenerate.py と同じ）。
- 原作の一覧（source-fixes.txt）が、原作の全ソース（ffdec_export/script/scripts）に当たり、15 か所の fix と 92 件の intent（BGM・初期化の後の
  quest・アカウントの疑似サーバの 3 件・マップの表示範囲の段の 2 件とマウスの切り替えの 15 件と層の印の 24 件〔ほかにマウスの切り替えの
  3 行へ印を足す〕と HUD へ飛ぶ効果の始点の 2 件とドラッグ中の品の絵の 3 件・うしの会話・ザイーガの品・リプレイのログの 8 件・小さい地図のユニークの品の色の 5 件・リプレイの段の字の 4 件・
  milkyway の種と時刻・墓の文の 2 件・Twitter のボタンの 2 件・タイトルを外す前のコードの窓の片付け・ひみつのコードと贈り物の 6 件・練習と
  チャレンジの savelog の 1 件・街のログの 5 件・オンラインの経路の 4 件）を持つこと。当てた生成物の意味は xUnit の SourceFixTests が確かめる（ここでは当てた文の形だけ）。
"""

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
ORIGINALS = ROOT / "ffdec_export/script/scripts"
FIXES = TOOL / "source-fixes.txt"

sys.path.insert(0, str(TOOL))
import source_fixes  # noqa: E402（TOOL を import の起点にしてから読む）

SAMPLE = """\
# 先頭のコメント
fix Tally.as:3
根拠: p-code Tally.pcode 10-17: getlocal 2; pushbyte 3; add; convert_i; dup; setlocal 2; pushbyte 40; ifngt
- _loc2_ += 3;
- if(_loc2_ += 3 > 40)
+ _loc2_ += 3;
+ if(_loc2_ > 40)

   # 字下げしたコメント
intent sub/Bell.as:2
根拠: ユーザーの決定（例）
- return 1;
+ return 2;
"""


class SourceFixTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory(dir=TEMP)
        self.addCleanup(self.directory.cleanup)
        self.temp = Path(self.directory.name)

    def write(self, name, text, newline="\n"):
        path = self.temp / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(text.replace("\n", newline).encode("utf-8"))
        return path

    def source(self):
        """Tally.as（3〜4 行目が FFDec の 2 回の複合代入の形）と sub/Bell.as と、差分の無い Other.as。"""
        root = self.temp / "原作"
        self.write("原作/Tally.as", "package\n{\n      _loc2_ += 3;\n      if(_loc2_ += 3 > 40)\n      {\n}\n")
        self.write("原作/sub/Bell.as", "function\n\treturn 1;   \n", newline="\r\n")
        self.write("原作/Other.as", "class Other {}\n")
        return root

    def errors(self, text):
        with self.assertRaises(source_fixes.SourceFixError) as caught:
            source_fixes.load(self.write("一覧.txt", text))
        return str(caught.exception)

    def test_一覧の形を読み行は見出しの行から続く(self):
        fixes = source_fixes.load(self.write("一覧.txt", SAMPLE))
        self.assertEqual(2, len(fixes))
        first, second = fixes
        self.assertEqual(("fix", "Tally.as", 3, 4), (first.kind, first.source, first.line, first.last))
        self.assertEqual(("_loc2_ += 3;", "if(_loc2_ += 3 > 40)"), first.before)
        self.assertEqual(("_loc2_ += 3;", "if(_loc2_ > 40)"), first.after)
        self.assertTrue(first.basis.startswith("p-code Tally.pcode 10-17"))
        self.assertEqual(2, first.origin)
        self.assertEqual(("intent", "sub/Bell.as", 2, 2, ("return 2;",), "ユーザーの決定（例）"),
                         (second.kind, second.source, second.line, second.last, second.after, second.basis))
        # 空の一覧（コメントだけ）は差分 0 件。
        self.assertEqual([], source_fixes.load(self.write("空.txt", "# なし\n\n")))

    def test_形の誤りは一覧の名前と行を添えた入力の誤り(self):
        cases = {
            "patch Tally.as:3\n根拠: x\n- a\n+ b\n": "1: 見出しは「種類 ファイル:行」",
            "fix Tally.as\n根拠: x\n- a\n+ b\n": "1: 見出しは「種類 ファイル:行」",
            "fix Tally.as:0\n根拠: x\n- a\n+ b\n": "1: 見出しは「種類 ファイル:行」",
            # 行は ASCII の数字だけ（str.isdigit が受ける上付きの数字・全角の数字は行でない）。
            "fix Tally.as:²\n根拠: x\n- a\n+ b\n": "1: 見出しは「種類 ファイル:行」",
            "fix Tally.as:３\n根拠: x\n- a\n+ b\n": "1: 見出しは「種類 ファイル:行」",
            "fix ../Tally.as:3\n根拠: x\n- a\n+ b\n": "1: ファイルは入力ルートからの相対パス",
            "fix Tally.as:3\n- a\n+ b\n": "2: 見出しの次は「根拠: 」の行",
            "fix Tally.as:3\n根拠:   \n- a\n+ b\n": "2: 根拠が空",
            "fix Tally.as:3\n根拠: x\n+ b\n": "3: FFDec の文（- の行）の前に直した文",
            "fix Tally.as:3\n根拠: x\n- a\n": "1: 直した文（+ の行）がありません",
            "fix Tally.as:3\n根拠: x\n": "1: FFDec の文（- の行）がありません",
            "fix Tally.as:3\n根拠: x\n- a\n- b\n+ c\n": "1: 直した文（+ の行）の数が FFDec の文（- の行）の数と違います: 2 と 1",
            "fix Tally.as:3\n根拠: x\n- a\n+ a\n": "1: 直した文が FFDec の文と同じ",
            "fix Tally.as:3\n根拠: x\n-\n+ b\n": "3: 文が空",
            "fix Tally.as:3\n根拠: x\n- a\n+ b\n- c\n": "5: 直した文（+ の行）の後に FFDec の文",
            "fix Tally.as:3\n根拠: x\n- a\n+ b\n根拠: y\n": "5: 読めない行",
            "根拠: x\n": "1: 読めない行",
        }
        for text, message in cases.items():
            with self.subTest(text=text):
                error = self.errors(text)
                self.assertIn("一覧.txt:" + message, error)
                self.assertIn("入力の差分の一覧", error)

    def test_UTF8で読めない一覧と入力は入力の誤り(self):
        listing = self.temp / "壊れた一覧.txt"
        listing.write_bytes(b"fix Tally.as:3\n\xc3\n")
        with self.assertRaises(source_fixes.SourceFixError) as caught:
            source_fixes.load(listing)
        self.assertIn("壊れた一覧.txt: UTF-8 で読めません", str(caught.exception))
        root = self.source()
        (root / "Tally.as").write_bytes(b"package\n{\n      _loc2_ += 3;\xff\n")
        fixes = source_fixes.load(self.write("一覧.txt", SAMPLE))
        output = self.temp / "写し"
        with self.assertRaises(source_fixes.SourceFixError) as caught:
            source_fixes.apply(root, source_fixes.input_files(root), fixes, output)
        self.assertIn("一覧.txt:2: 当てる文の入力を UTF-8 で読めません: Tally.as", str(caught.exception))
        self.assertFalse(output.exists())

    def test_同じファイルの行の重なりは入力の誤り(self):
        text = SAMPLE + "fix Tally.as:4\n根拠: x\n- if(_loc2_ += 3 > 40)\n+ if(_loc2_ > 41)\n"
        error = self.errors(text)
        self.assertIn("一覧.txt:14: 同じ行の差分が重なっています: Tally.as:4（一覧の 2 行目の差分と）", error)
        # 別のファイルの同じ行番号は重ならない。
        other = SAMPLE + "fix Other.as:3\n根拠: x\n- a\n+ b\n"
        self.assertEqual(3, len(source_fixes.load(self.write("別.txt", other))))

    def test_当てた写しは当てた行だけを変え字下げと行末と行の数を保つ(self):
        root = self.source()
        fixes = source_fixes.load(self.write("一覧.txt", SAMPLE))
        output = self.temp / "写し"
        names = source_fixes.input_files(root)
        self.assertEqual(["Other.as", "Tally.as", "sub/Bell.as"], names)
        source_fixes.apply(root, names, fixes, output)
        self.assertEqual(b"package\n{\n      _loc2_ += 3;\n      if(_loc2_ > 40)\n      {\n}\n", (output / "Tally.as").read_bytes())
        # CRLF の行は CRLF のまま、字下げ（タブ）を保ち、行末の空白は落とす。
        self.assertEqual(b"function\r\n\treturn 2;\r\n", (output / "sub/Bell.as").read_bytes())
        # 差分の無いファイルはバイトのまま写す。入力は変えない。
        self.assertEqual((root / "Other.as").read_bytes(), (output / "Other.as").read_bytes())
        self.assertEqual(b"function\r\n\treturn 1;   \r\n", (root / "sub/Bell.as").read_bytes())

    def test_当てる文が無いと入力の誤りで何も書かない(self):
        root = self.source()
        cases = {
            # 文が違う（FFDec の出力が変わった）。
            "fix Tally.as:3\n根拠: x\n- _loc2_ += 4;\n+ _loc2_ += 5;\n":
                "一覧.txt:1: 当てる文が入力にありません: Tally.as:3 は「_loc2_ += 3;」です（一覧は「_loc2_ += 4;」）",
            # 行の外。
            "fix Tally.as:6\n根拠: x\n- }\n- }\n+ }\n+ };\n": "一覧.txt:1: 当てる文が入力にありません: Tally.as:7 は入力の外です（6 行）",
            # ファイルが入力に無い。
            "fix Gone.as:1\n根拠: x\n- a\n+ b\n": "一覧.txt:1: 一覧のファイルが、入力にありません: Gone.as",
        }
        for text, message in cases.items():
            with self.subTest(text=text):
                output = self.temp / "写し"
                fixes = source_fixes.load(self.write("一覧.txt", text))
                with self.assertRaises(source_fixes.SourceFixError) as caught:
                    source_fixes.apply(root, source_fixes.input_files(root), fixes, output)
                self.assertIn(message, str(caught.exception))
                self.assertFalse(output.exists())

    def test_選んだファイルの差分だけを残す(self):
        fixes = source_fixes.load(self.write("一覧.txt", SAMPLE))
        self.assertEqual(["sub/Bell.as"], [f.source for f in source_fixes.select(fixes, ["sub/Bell.as", "Other.as"])])
        self.assertEqual([], source_fixes.select(fixes, ["Other.as"]))

    def cli(self, *arguments):
        result = subprocess.run([sys.executable, str(TOOL / "source_fixes.py"), *map(str, arguments)], cwd=self.temp,
                                capture_output=True, encoding="utf-8", env={**os.environ, "PYTHONIOENCODING": "utf-8", "PYTHONDONTWRITEBYTECODE": "1"})
        return result.returncode, result.stdout + result.stderr

    def test_CLIはファイルを渡すとそのファイルの差分だけを当て誤りは終了1と2(self):
        root = self.source()
        fixes = self.write("一覧.txt", SAMPLE)
        output = self.temp / "写し"
        code, out = self.cli("apply", "--fixes", fixes, "--source-dir", root, "--output", output, "Tally.as")
        self.assertEqual(0, code, out)
        self.assertIn("差分を当てた写し: 1 ファイル（当てた差分 1 件）", out)
        self.assertEqual(["Tally.as"], sorted(p.name for p in output.rglob("*.as")))
        self.assertIn(b"if(_loc2_ > 40)", (output / "Tally.as").read_bytes())
        # ファイルを渡さないと入力の全部（全部の差分が当たること）。
        everything = self.temp / "全部"
        code, out = self.cli("apply", "--fixes", fixes, "--source-dir", root, "--output", everything)
        self.assertEqual(0, code, out)
        self.assertIn("差分を当てた写し: 3 ファイル（当てた差分 2 件）", out)
        # 当てる文が無い: 終了 1。
        wrong = self.write("違う.txt", "fix Tally.as:3\n根拠: x\n- _loc2_ += 4;\n+ _loc2_ += 5;\n")
        code, out = self.cli("apply", "--fixes", wrong, "--source-dir", root, "--output", self.temp / "違う写し")
        self.assertEqual(1, code, out)
        self.assertIn("当てる文が入力にありません", out)
        # 入力に無いファイルを渡す・一覧が無い・入力ディレクトリが無い: 引数の誤り（終了 2）。
        for arguments in (("--fixes", fixes, "--source-dir", root, "--output", self.temp / "a", "Gone.as"),
                          ("--fixes", self.temp / "ない.txt", "--source-dir", root, "--output", self.temp / "b"),
                          ("--fixes", fixes, "--source-dir", self.temp / "ない", "--output", self.temp / "c")):
            code, out = self.cli("apply", *arguments)
            self.assertEqual(2, code, out)

    def test_原作の一覧は原作の全ソースに当たり15か所のfixと92件のintentを持つ(self):
        fixes = source_fixes.load(FIXES)
        self.assertEqual(15, sum(f.kind == "fix" for f in fixes))
        self.assertEqual([("Sounds.as", 619, 624), ("AccessClass.as", 439, 439), ("AccessClass.as", 368, 368), ("AccessClass.as", 396, 397),
                          ("AccessClass.as", 1184, 1185), ("Main.as", 81, 81), ("Main.as", 458, 458),
                          ("PlayScreen.as", 211, 211), ("PlayScreen.as", 1327, 1328), ("PlayScreen.as", 1355, 1355), ("PlayScreen.as", 1357, 1357),
                          ("PlayScreen.as", 1468, 1468), ("PlayScreen.as", 1494, 1494), ("PlayScreen.as", 1846, 1846), ("PlayScreen.as", 2315, 2315),
                          ("PlayScreen.as", 6202, 6202), ("PlayScreen.as", 6208, 6208), ("PlayScreen.as", 6236, 6236), ("PlayScreen.as", 6294, 6294),
                          ("PlayerChara.as", 149, 149), ("ThrowItem.as", 87, 88), ("ThrowItem.as", 92, 93),
                          ("PlayScreen.as", 1868, 1868), ("PlayScreen.as", 1872, 1872), ("FadeIn.as", 27, 27),
                          ("LocateItemSlot.as", 180, 180), ("LocateItemSlot.as", 188, 188), ("PlayScreen.as", 2106, 2106),
                          ("PoisonEffectBall.as", 72, 72), ("StunEffect.as", 47, 47), ("StunEffect.as", 63, 63),
                          ("ColdEffect.as", 74, 74), ("ColdEffect.as", 90, 90), ("FreezeEffect.as", 74, 74), ("FreezeEffect.as", 90, 90),
                          ("StiffEffect.as", 74, 74), ("StiffEffect.as", 90, 90), ("StunSC.as", 112, 112), ("StunSC.as", 118, 118),
                          ("Cow.as", 305, 305), ("AccessClass.as", 777, 778),
                          ("AccessClass.as", 393, 393), ("AccessClass.as", 1089, 1089), ("AccessClass.as", 1440, 1440),
                          ("AccessClass.as", 1182, 1182), ("AccessClass.as", 378, 378),
                          ("AccessClass.as", 1214, 1214), ("AccessClass.as", 1216, 1216), ("AccessClass.as", 1405, 1405),
                          ("MapIcon.as", 26, 26), ("MapIcon.as", 45, 45), ("MapIcon.as", 149, 149), ("MapIcon.as", 214, 214),
                          ("MapIcon.as", 220, 220),
                          ("RePlay.as", 17, 17), ("RePlay.as", 68, 68), ("RePlay.as", 147, 147), ("RePlay.as", 240, 240),
                          ("AccessClass.as", 1009, 1009),
                          ("AccessClass.as", 1000, 1000), ("AccessClass.as", 1071, 1071),
                          ("GraveWindow.as", 230, 230), ("MesDialog.as", 344, 344),
                          ("TitleScreen.as", 2740, 2740),
                          ("AccessClass.as", 1706, 1706), ("AccessClass.as", 1158, 1164), ("AccessClass.as", 1168, 1168),
                          ("AccessClass.as", 1174, 1175), ("AccessClass.as", 796, 796), ("GiftLog.as", 66, 66),
                          ("AccessClass.as", 449, 449),
                          ("AccessClass.as", 779, 779), ("PlayScreen.as", 8, 8), ("PlayScreen.as", 616, 616), ("PlayScreen.as", 677, 677),
                          ("PlayScreen.as", 704, 704),
                          ("DeadEffect.as", 61, 61), ("DeadEffect.as", 72, 72), ("DeadEffect.as", 76, 76), ("DeadEffect.as", 93, 93),
                          ("DeadEffect.as", 114, 114),
                          ("MagicKompas.as", 13, 14), ("MagicKompas.as", 36, 36), ("BagGet.as", 13, 14), ("BagGet.as", 36, 36),
                          ("LocateItemSlot.as", 195, 195), ("LocateItemSlot.as", 200, 201), ("LocateItemSlot.as", 205, 205),
                          ("Main.as", 27, 27), ("Main.as", 252, 252), ("AccessClass.as", 41, 41), ("AccessClass.as", 333, 333)],
                         [(f.source, f.line, f.last) for f in fixes if f.kind == "intent"])
        self.assertEqual({"Chara.as:938", "FontClass.as:158", "KrakenParts.as:827", "PlayScreen.as:3603", "PlayScreen.as:3703",
                          "PutLightningSC.as:41", "PutMeteorSC.as:41", "StrongHold.as:183", "Summon.as:325", "PlayScreen.as:4702",
                          "PlayScreen.as:4704", "PlayScreen.as:4758", "PlayScreen.as:4760", "EndingImage.as:953", "PlayScreen.as:2222"},
                         {f"{f.source}:{f.line}" for f in fixes if f.kind == "fix"})
        self.assertTrue(all(f.basis.startswith("p-code ") for f in fixes if f.kind == "fix"))
        output = self.temp / "写し"
        names = source_fixes.input_files(ORIGINALS)
        source_fixes.apply(ORIGINALS, names, fixes, output)
        self.assertEqual(len(names), len(list(output.rglob("*.as"))))

        def line(name, number):
            return (output / name).read_text(encoding="utf-8").split("\n")[number - 1]

        # 2 回出した複合代入の 2 回目は、格納した値の比較・割り算になる（1 回目の文は残す）。
        self.assertEqual("               _loc7_ += 2;", line("FontClass.as", 158))
        self.assertEqual("               if(_loc7_ == 0)", line("FontClass.as", 159))
        self.assertEqual("                  if(_loc11_ > 50)", line("Summon.as", 326))
        self.assertEqual("            _loc6_ = _loc4_ / 100;", line("PlayScreen.as", 4703))
        self.assertEqual("            _loc7_ = _loc4_ / 10;", line("PlayScreen.as", 4705))
        self.assertEqual("         var _loc5_:int = 0;", line("EndingImage.as", 953))
        # mainFunc の while(true) の本体の終わり（繰り返しの後の unlock）から返る（Godot での起動の plan Task 6 ラウンド1）。
        self.assertEqual("               this.img.unlock(); return;", line("PlayScreen.as", 2222))
        # BGM の意図差分: 作った URL を読む（0 番は Sounds.as:241 の構築で入り、:614 が通さない）。
        self.assertEqual("                  this.bgm[bgm_no] = new Sound(url);", line("Sounds.as", 619))
        self.assertEqual("                  this.bgm[bgm_no] = new Sound(url);", line("Sounds.as", 624))
        # 初期化（gameclear。AccessClass.as:1139-1149）が quest を "" にした後の gamestart も、quest の初期値を入れる。
        # 期待値は置き場の原作の行の字下げと一覧の + の行から作る（原作の文をテストへ写さない）。
        original = (ORIGINALS / "AccessClass.as").read_text(encoding="utf-8").split("\n")[438]
        quest = next(f for f in fixes if f.source == "AccessClass.as" and f.line == 439)
        self.assertEqual(original[:len(original) - len(original.lstrip())] + quest.after[0], line("AccessClass.as", 439))
        # アカウントの意図差分（plan 2026-12-02-as3-transpiler-play-b10 の P4）: 疑似サーバが扱う要求は窓か accessEnd、ほかは原作の accessError。
        self.assertTrue(line("AccessClass.as", 368).startswith("         xmlF.seed = seedAC; if(this.main.mso.data.acc_id == undefined)"))
        self.assertEqual("            this.loader.data.id = this.main.mso.data.acc_id;", line("AccessClass.as", 396))
        self.assertTrue(line("AccessClass.as", 1184).startswith("            var accSO:* = this.main.mso.data;"))
        self.assertTrue(line("AccessClass.as", 1185).startswith("            if(accWin != null) { accWin.errorSet(accMes);"))
        # うしの会話の意図差分（plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 3）: talkGet の終わりで、会話データの無い null を空の文にする。
        original = (ORIGINALS / "Cow.as").read_text(encoding="utf-8").split("\n")[304].rstrip("\r")
        cow = next(f for f in fixes if f.source == "Cow.as" and f.line == 305)
        self.assertEqual(original[:len(original) - len(original.lstrip())] + cow.after[0], line("Cow.as", 305).rstrip("\r"))
        self.assertEqual('return _loc1_ == null ? "" : _loc1_;', cow.after[0])
        # ザイーガの品の意図差分（同 plan §6 の Task 4）: 品は種 seedAC の MTrandom で選び、装備と契約書は optionSet で OP を付ける。zcnt は今の回数 + 1。
        self.assertTrue(line("AccessClass.as", 777).startswith("               var zaeegaRand:MTrandom = new MTrandom(int(seedAC));"))
        self.assertIn("this.main.myPlayScreen.myItemOption.optionSet(zaeegaNo,zaeegaRand.nextInt(2) + 4,zaeegaRand)", line("AccessClass.as", 777))
        self.assertEqual("               this.loader.data.zcnt = this.main.myPlayScreen.town_data.zaeega_cnt + 1;", line("AccessClass.as", 778).rstrip("\r"))
        # milkyway の種と時刻の意図差分（同 plan §6 の Task 5）: 保存の party の欄 4・5 を今の保存の値（:936-937 の pSEED・pTIME）のまま残す。
        original = (ORIGINALS / "AccessClass.as").read_text(encoding="utf-8").split("\n")[1008].rstrip("\r")
        milky = next(f for f in fixes if f.source == "AccessClass.as" and f.line == 1009)
        self.assertEqual(original[:len(original) - len(original.lstrip())] + milky.after[0], line("AccessClass.as", 1009).rstrip("\r"))
        self.assertIn("partydata0[4] = pSEED; partydata0[5] = pTIME;", milky.after[0])
        # リプレイのログの意図差分（plan 2026-12-05-original-replay §1.2 の 1〜6）: 原作の文は行の終わり（:393 は頭）に残し、置き場は InishieReplayLog。
        # 起動（:378）とログを置くとき（:393）は Main.log_id を書く。
        for number in (378, 393, 1089, 1182, 1440):
            original = (ORIGINALS / "AccessClass.as").read_text(encoding="utf-8").split("\n")[number - 1].rstrip("\r")
            replay = next(f for f in fixes if f.source == "AccessClass.as" and f.line == number)
            self.assertEqual(original[:len(original) - len(original.lstrip())] + replay.after[0], line("AccessClass.as", number).rstrip("\r"))
            kept = original.strip()
            self.assertTrue(replay.after[0].startswith(kept) if number == 393 else replay.after[0].endswith(kept), number)
            self.assertIn('SharedObject.getLocal("InishieReplayLog","/")', replay.after[0])
            self.assertIn("plan 2026-12-05-original-replay", replay.basis)
            self.assertEqual(number in (378, 393), "this.main.log_id = " in replay.after[0], number)
        # 墓の文の意図差分（plan 2026-12-05-grave-text §1.3）: :393 は番号を取り（logdata が "" でも、死んだキャラが保存にあれば）、:1000 は
        # ゾンビの判定の後に文を項目の text へ置いて flush し（原作の文は行の終わりに残る）、:1071 は graveload の枝で graveload2 も受け、
        # :1089 は項目の文を LOG_TEXT2（"|" + 文）で返す。
        for number in (393, 1000, 1071, 1089):
            original = (ORIGINALS / "AccessClass.as").read_text(encoding="utf-8").split("\n")[number - 1].rstrip("\r")
            grave = next(f for f in fixes if f.source == "AccessClass.as" and f.line == number)
            self.assertEqual(original[:len(original) - len(original.lstrip())] + grave.after[0], line("AccessClass.as", number).rstrip("\r"))
            self.assertIn("plan 2026-12-05-grave-text", grave.basis)
        grave = {number: next(f for f in fixes if f.source == "AccessClass.as" and f.line == number).after[0] for number in (393, 1000, 1071, 1089)}
        self.assertIn('var replayNo:String = "";', grave[393])
        self.assertTrue(grave[1000].endswith((ORIGINALS / "AccessClass.as").read_text(encoding="utf-8").split("\n")[999].strip()))
        self.assertIn("var graveDate:Date = new Date();", grave[1000])
        self.assertIn("replaySO.data.logs[replayNo].text = ", grave[1000])
        self.assertIn("replaySO.flush();", grave[1000])
        self.assertEqual('else if(inmode == "graveload" || inmode == "graveload2")', grave[1071])
        self.assertIn('"|" + graveLog.text', grave[1089])
        # Twitter のボタンを出さない意図差分（plan 2026-12-05-no-twitter の T1・§1.2）: ボタンを回す文を注釈にして行に残す（何もしない行）。
        for name, number in (("GraveWindow.as", 230), ("MesDialog.as", 344)):
            original = (ORIGINALS / name).read_text(encoding="utf-8").split("\n")[number - 1].rstrip("\r")
            twitter = next(f for f in fixes if f.source == name and f.line == number)
            self.assertEqual(("// " + original.strip(),), twitter.after)
            self.assertEqual(original[:len(original) - len(original.lstrip())] + twitter.after[0], line(name, number).rstrip("\r"))
            self.assertIn("myTwitterButton.moveAction()", twitter.after[0])
            self.assertIn("plan 2026-12-05-no-twitter の T1", twitter.basis)
        # タイトルを外す前のコードの窓の片付けの意図差分（plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 7）: RemoveTitle の画面の写し（:2740）の
        # 前に、ぼうけんしゃ の ログの窓を開くときの片付け（:1291-1295）と同じ文を置く（原作の文は行の終わりに残る）。
        title = (ORIGINALS / "TitleScreen.as").read_text(encoding="utf-8").split("\n")
        original = title[2739].rstrip("\r")
        code = next(f for f in fixes if f.source == "TitleScreen.as" and f.line == 2740)
        self.assertEqual((" ".join(text.strip() for text in title[1290:1295]) + " " + original.strip(),), code.after)
        self.assertEqual(original[:len(original) - len(original.lstrip())] + code.after[0], line("TitleScreen.as", 2740).rstrip("\r"))
        self.assertIn("codeWindow.closeSet()", code.after[0])
        self.assertIn("plan 2026-12-03-as3-transpiler-play-b110 §6 の Task 7", code.basis)
        # ひみつのコードと贈り物の意図差分（plan 2026-12-05-server-release-wide-fixes §1.1）: setCode の宣言の行の頭に贈り物を読む関数 giftKeep を
        # 足し（30 日たった物を除き、除いた物があれば書き戻す）、codesend・giftcount・giftload がそれで読む。codesend の違うコードは窓へ直接出して
        # 名前の無いモードの accessEnd で片付け、正しいコードは品の名前を返して時刻の欄を足す。受け取りは時刻の欄も外す。窓の行の残りの日数は今の
        # 秒の時刻から数える。原作の文は、残す行ではそのまま（字下げ + 一覧の + の行）。
        access = (ORIGINALS / "AccessClass.as").read_text(encoding="utf-8").split("\n")
        gift = {(f.source, f.line): f for f in fixes if "plan 2026-12-05-server-release-wide-fixes" in f.basis and "§1.1" in f.basis}
        self.assertEqual({("AccessClass.as", 1706), ("AccessClass.as", 1158), ("AccessClass.as", 1168), ("AccessClass.as", 1174),
                          ("AccessClass.as", 796), ("GiftLog.as", 66)}, set(gift))
        for (name, number), fix in gift.items():
            source = (ORIGINALS / name).read_text(encoding="utf-8").split("\n")
            for offset, after in enumerate(fix.after):
                original = source[number - 1 + offset].rstrip("\r")
                self.assertEqual(original[:len(original) - len(original.lstrip())] + after, line(name, number + offset).rstrip("\r"))
        now = "int(new Date().getTime() / 1000)"
        keep = gift[("AccessClass.as", 1706)].after[0]
        self.assertTrue(keep.startswith("private function giftKeep() : Array { "))
        self.assertTrue(keep.endswith(" " + access[1705].strip()))
        self.assertIn(access[1157].strip().split(" = ", 1)[1].rstrip(";"), keep)
        self.assertIn(f"var giftNow:int = {now};", keep)
        self.assertIn('giftNow - giftAll[giftIndex].split("/")[4] < 30 * 86400', keep)
        self.assertIn("this.main.mso.flush();", keep)
        send = gift[("AccessClass.as", 1158)].after
        self.assertTrue(send[0].startswith('if(coderesult[0].length == 0) { this.main.myTitleScreen.codeWindow.sendEnd(1,""); '
                                           'this.main.myTitleScreen.loading_flag = false; this.main.accessEnd("",this.loader.data); } else { '))
        self.assertTrue(send[0].endswith("giftlist = this.giftKeep();"))
        self.assertEqual(f'giftlist = giftlist.concat(coderesult[0][0] + "/" + {now});', send[1])
        self.assertEqual("this.loader.data.mes = coderesult[1];", send[3])
        self.assertEqual((access[1159].strip(), access[1161].strip(), access[1162].strip(), access[1163].strip() + " }"),
                         (send[2], send[4], send[5], send[6]))
        self.assertEqual(("giftlist = this.giftKeep();",), gift[("AccessClass.as", 1168)].after)
        self.assertEqual(('giftlist = this.giftKeep(); this.loader.data.gift = giftlist.join("<>");', "this.loader.data.giftcount = giftlist.length;"),
                         gift[("AccessClass.as", 1174)].after)
        self.assertEqual(("gift.removeAt(4); " + access[795].strip(),), gift[("AccessClass.as", 796)].after)
        log = (ORIGINALS / "GiftLog.as").read_text(encoding="utf-8").split("\n")[65].strip()
        self.assertEqual((log.replace("param1.Main.server_time", now),), gift[("GiftLog.as", 66)].after)
        # 練習とチャレンジのログ（plan 2026-12-05-server-release-wide-fixes の E3・§1.2）: :393 は練習とチャレンジ（要求の AREA が 998・999）も
        # ログを置き、置く写しの party を要求の partydata + "<>" + 写しの隊にする。:449 は練習とチャレンジの savelog を、保存の処理の枝（原作の行は
        # 行の終わりに残る）の前で受け、今の mso の値を返す（mso を書かず flush しない）。
        practice = {number: next(f for f in fixes if f.source == "AccessClass.as" and f.line == number) for number in (393, 449)}
        for number, fix in practice.items():
            original = access[number - 1].rstrip("\r")
            self.assertEqual(original[:len(original) - len(original.lstrip())] + fix.after[0], line("AccessClass.as", number).rstrip("\r"))
            self.assertIn("plan 2026-12-05-server-release-wide-fixes の D1・E3・§1.2", fix.basis, number)
        self.assertNotIn("replayArea != 998", practice[393].after[0])
        party = ('if(replayArea == 998 || replayArea == 999) { replaySO.data.floor.party = this.loader.data.partydata + "<>" + '
                 'replaySO.data.floor.party.split("<>")[1]; } var replayLog:Object = new Object(); replayLog.floor = replaySO.data.floor;')
        self.assertIn("if(replayNo != \"\") { " + party, practice[393].after[0])
        self.assertEqual(('else if(inmode == "savelog" && (replayArea == 998 || replayArea == 999)) { this.loader.data.charaData = this.main.mso.data.chara; '
                          'this.loader.data.partyData = this.main.mso.data.party; this.loader.data.questData = this.main.mso.data.quest; '
                          'this.loader.data.itemData = this.main.mso.data.item; this.main.accessEnd(this.loader.data.mode,this.loader.data); } '
                          + access[448].strip(),), practice[449].after)
        # 街のログ（plan 2026-12-05-server-release-wide-fixes の D1・§1.3）: 写しに zitem（ザイーガが売った品の列）を足し、mapload の写し（:1440）は ""、
        # zaeega の枝の終わり（:779。原作の閉じ括弧は行の終わりに残る）が応答の品を今の階の写しの列の後ろへ足し、graveload（:1089）・loadlog
        # （:1182）はログの写しの列を返す。PlayScreen は import の行（:8）の頭に SharedObject を足し、mapLoad の宣言の行（:616）の頭に写しを書く関数
        # replayFloorSet を足し、mapload を送らずに作り直す 2 か所（:677・:704。原作の sndPlay は行の終わりに残る）で呼ぶ。
        town = {(f.source, f.line): f for f in fixes if f.basis.startswith("ユーザーの決定（plan 2026-12-05-server-release-wide-fixes の D1・§1.3）")}
        self.assertEqual({("AccessClass.as", 779), ("PlayScreen.as", 8), ("PlayScreen.as", 616), ("PlayScreen.as", 677), ("PlayScreen.as", 704)},
                         set(town))
        screen = (ORIGINALS / "PlayScreen.as").read_text(encoding="utf-8").split("\n")
        for (name, number), fix in town.items():
            original = (access if name == "AccessClass.as" else screen)[number - 1].rstrip("\r")
            self.assertEqual(original[:len(original) - len(original.lstrip())] + fix.after[0], line(name, number).rstrip("\r"))
            self.assertTrue(fix.after[0].endswith(original.strip()), (name, number))
        self.assertEqual(('var zaeegaSO:* = SharedObject.getLocal("InishieReplayLog","/"); zaeegaSO.data.floor.zitem = zaeegaSO.data.floor.zitem == "" ? '
                          'this.loader.data.item : zaeegaSO.data.floor.zitem + "/" + this.loader.data.item; }',), town[("AccessClass.as", 779)].after)
        self.assertEqual(("import flash.net.SharedObject; import flash.utils.*;",), town[("PlayScreen.as", 8)].after)
        floor = town[("PlayScreen.as", 616)].after[0]
        self.assertTrue(floor.startswith('private function replayFloorSet() : void { var floorSO:* = SharedObject.getLocal("InishieReplayLog","/"); '
                                         'var floorSave:Array = this.Main.playData.getSaveData();'), floor)
        for name in ("chara", "party", "quest", "item"):
            self.assertIn(f"floorNew.{name} = floorSave[{('chara', 'party', 'quest', 'item').index(name) + 2}];", floor)
        self.assertIn('floorNew.mainchara = floorSave[2].split("/")[this.myPC.slotNo];', floor)
        for name in ("mapdata", "mapdata1", "mapdata2", "mapdata3", "soukomap", "emerge", "rescue", "encount"):
            self.assertIn(f"floorNew.{name} = floorSO.data.floor.{name};", floor)
        self.assertIn('floorNew.map_name = this.map_name; floorNew.zitem = ""; floorSO.data.floor = floorNew; }', floor)
        self.assertNotIn("flush", floor)
        for number in (677, 704):
            self.assertEqual(("this.replayFloorSet(); this.snds.sndPlay(36);",), town[("PlayScreen.as", number)].after)
        replays = {number: next(f for f in fixes if f.source == "AccessClass.as" and f.line == number) for number in (1089, 1182, 1440)}
        for number, fix in replays.items():
            self.assertIn("plan 2026-12-05-server-release-wide-fixes の D1・§1.3", fix.basis, number)
        replays = {number: fix.after[0] for number, fix in replays.items()}
        self.assertIn("this.loader.data.zitem = graveLog.floor.zitem;", replays[1089])
        self.assertIn("this.loader.data.zitem = playLog.floor.zitem;", replays[1182])
        self.assertIn('mapFloor.map_name = this.main.myPlayScreen.map_name; mapFloor.zitem = ""; mapSO.data.floor = mapFloor;', replays[1440])
        self.assertNotIn('zitem = ""', replays[1089] + replays[1182])
        # 再生の mapload の party・quest（§1.2 の 4）: 原作の文の this.main.mso.data を mapStore に替え、:1214 の頭で mapStore を決める
        # （replay が 0 なら今の保存、でなければログの写し）。
        for number in (1214, 1216, 1405):
            kept = (ORIGINALS / "AccessClass.as").read_text(encoding="utf-8").split("\n")[number - 1].strip()
            replay = next(f for f in fixes if f.source == "AccessClass.as" and f.line == number)
            head = ('var mapStore:* = this.loader.data.replay == 0 ? this.main.mso.data : '
                    'SharedObject.getLocal("InishieReplayLog","/").data.logs[this.loader.data.replay].floor; ' if number == 1214 else "")
            self.assertEqual(head + kept.replace("this.main.mso.data", "mapStore"), replay.after[0], number)
            self.assertIn("plan 2026-12-05-original-replay", replay.basis)
        # マップの表示範囲の段の意図差分（plan 2026-12-03-wide-map-view の W4）: 宣言の行と KeyDownFunc の行へ、同じ行に文を足す
        # （原作の文は行の中に残る。期待値は置き場の原作の行と一覧の + の行から作る）。
        for number in (81, 458):
            original = (ORIGINALS / "Main.as").read_text(encoding="utf-8").split("\n")[number - 1].rstrip("\r")
            level = next(f for f in fixes if f.source == "Main.as" and f.line == number)
            self.assertEqual(original[:len(original) - len(original.lstrip())] + level.after[0], line("Main.as", number).rstrip("\r"))
            self.assertIn(original.strip(), level.after[0])
            self.assertIn("view_level", level.after[0])
        # 原作のリプレイの段の字（plan 2026-12-05-original-replay §1.4）: KeyDownFunc は再生中（myPlayScreen の replay_flag）の段のキーを受けず、
        # RePlay の 4 行は原作の文を行の中に残したまま、段の字（level_word）と前の段（old_view_level）の文を足す。
        self.assertIn("!(this.myPlayScreen != null && this.myPlayScreen.replay_flag)", line("Main.as", 458))
        for number in (17, 68, 147, 240):
            original = (ORIGINALS / "RePlay.as").read_text(encoding="utf-8").split("\n")[number - 1].rstrip("\r")
            letter = next(f for f in fixes if f.source == "RePlay.as" and f.line == number)
            self.assertEqual(original[:len(original) - len(original.lstrip())] + letter.after[0], line("RePlay.as", number).rstrip("\r"))
            self.assertIn(original.strip(), letter.after[0], number)
            self.assertIn("view_level" if number != 17 else 'level_word:String = "wxyz"', letter.after[0], number)
            self.assertIn("plan 2026-12-05-original-replay", letter.basis)
        # マウスの切り替え（同 plan の W4・§1.4）と層の印（§1.5・§1.6。覆いと上の世界は plan 2026-12-05-server-release-wide-fixes の D6・E6・E7・§3.1・§3.3）の
        # 意図差分: 当てた行は、原作の行の字下げ + 一覧の + の行。原作の変数に効く文と印は段の関門（view_level）の中。文を足すだけの行
        # （区間の頭・死亡画面・slotOverCheck・宣言・印）は、原作の文が行の中にそのまま残る。
        mouse = [f for f in fixes if f.kind == "intent" and f.source != "Main.as"
                 and ("plan 2026-12-03-wide-map-view の W4" in f.basis or "plan 2026-12-05-server-release-wide-fixes の D6" in f.basis)]
        self.assertEqual(44, len(mouse))
        for fix in mouse:
            source = (ORIGINALS / fix.source).read_text(encoding="utf-8").split("\n")
            for offset, after in enumerate(fix.after):
                original = source[fix.line - 1 + offset].rstrip("\r")
                self.assertEqual(original[:len(original) - len(original.lstrip())] + after, line(fix.source, fix.line + offset).rstrip("\r"))
                if (fix.source, fix.line) != ("PlayScreen.as", 211):
                    self.assertIn("view_level != 0", after, f"{fix.source}:{fix.line + offset}")
                if fix.source not in ("PlayerChara.as", "ThrowItem.as") and fix.line not in (1327, 1355, 1357):
                    self.assertIn(original.strip(), after, f"{fix.source}:{fix.line + offset}")
        declared = next(f for f in mouse if (f.source, f.line) == ("PlayScreen.as", 211)).after[0]
        for name in ("ui_mx", "ui_my", "fm_x", "fm_y", "pc_ui_x", "pc_ui_y", "function viewMouse(p:int, f:int, half:int) : int",
                     "function viewUi(q:int, f:int, half:int) : int"):
            self.assertIn(name, declared)
        # 層の印（plan §1.5・§1.6）: 空の矩形の fillRect。色は 0xF90000（世界）・0xF90010（画面）・0xF90020（覆い）・0xF90030（上の世界）+ 段。
        # 行ごとの印の順（世 = 世界、画 = 画面、覆 = 覆い、上 = 上の世界）。死亡画面を呼ぶ行（PlayScreen.as:1494）には置かない（印は DeadEffect の中）。
        marks = {("PlayScreen.as", 1468): "世", ("PlayScreen.as", 1846): "画",
                 ("PlayScreen.as", 1868): "世画", ("PlayScreen.as", 1872): "世画", ("PlayScreen.as", 2315): "画",
                 # 暗転（階の頭のフェード・死亡画面）は前に覆い・後に世界。死亡画面の OK と文字は前に画面・後に世界。
                 ("FadeIn.as", 27): "覆世", ("DeadEffect.as", 61): "覆世", ("DeadEffect.as", 72): "覆世", ("DeadEffect.as", 76): "覆世",
                 ("DeadEffect.as", 93): "画世", ("DeadEffect.as", 114): "画世",
                 # 床の品に乗せたときの白枠と品の絵（tipView）と、ドラッグ中の床の品の白枠とカーソルに付く品の絵（dragView。属性の絵の if の
                 # 閉じ :205 の後に画面）。UI の区間にある世界の位置の描画で、HUD の上に出す上の世界（plan 2026-12-05-server-release-wide-fixes の E7・§3.3）。
                 ("LocateItemSlot.as", 180): "上", ("LocateItemSlot.as", 188): "画", ("PlayScreen.as", 2106): "上画",
                 ("LocateItemSlot.as", 195): "上", ("LocateItemSlot.as", 205): "画",
                 # 状態異常の画面の縁（世界の区間にある画面の位置の描画）: 描画の前に画面、後に世界。
                 ("PoisonEffectBall.as", 72): "画世", ("StunEffect.as", 47): "画", ("StunEffect.as", 63): "世",
                 ("ColdEffect.as", 74): "画", ("ColdEffect.as", 90): "世", ("FreezeEffect.as", 74): "画", ("FreezeEffect.as", 90): "世",
                 ("StiffEffect.as", 74): "画", ("StiffEffect.as", 90): "世", ("StunSC.as", 112): "画", ("StunSC.as", 118): "世",
                 # HUD へ飛ぶ効果（世界の区間の effects で、画面の HUD の位置へ飛ぶ。plan 2026-12-05-server-release-wide-fixes §3.2）: 前に画面、後に世界。
                 ("MagicKompas.as", 36): "画世", ("BagGet.as", 36): "画世"}
        for fix in mouse:
            owner = "this.Main" if fix.source == "PlayScreen.as" else "myparent.Main"
            image = "this.img" if fix.source == "PlayScreen.as" else "img"
            found = re.findall(re.escape(image + ".fillRect(new Rectangle(0,0,0,0),0xF900") + "([0123])" + re.escape("0 + " + owner + ".view_level);"),
                               fix.after[0])
            self.assertEqual(marks.get((fix.source, fix.line), ""), "".join("世画覆上"[int(layer)] for layer in found), f"{fix.source}:{fix.line}")
            self.assertEqual(len(found), fix.after[0].count("fillRect"), f"{fix.source}:{fix.line}")
        # オンラインの経路の意図差分（plan 2026-12-06-online-server-phase0 §1.3）: url の宣言の行（Main.as:27）に server_url を、FlashVars の myid を
        # 読む行（:252）に server を読む文を足し（原作の文は行の頭に残る）、要求の URL（AccessClass.as:41）は server_url から作り、:333 の頭で
        # server_url があれば受け手を足して送り、返る（原作の文は行の終わりに残る）。
        online = {(f.source, f.line): f for f in fixes if "plan 2026-12-06-online-server-phase0" in f.basis}
        self.assertEqual({("Main.as", 27), ("Main.as", 252), ("AccessClass.as", 41), ("AccessClass.as", 333)}, set(online))
        main = (ORIGINALS / "Main.as").read_text(encoding="utf-8").split("\n")
        for (name, number), fix in online.items():
            original = (access if name == "AccessClass.as" else main)[number - 1].rstrip("\r")
            self.assertEqual(original[:len(original) - len(original.lstrip())] + fix.after[0], line(name, number).rstrip("\r"))
        self.assertEqual((main[26].strip() + ' public var server_url:String = "";',), online[("Main.as", 27)].after)
        self.assertEqual((main[251].strip() + ' if(_loc1_["server"] != undefined) { this.server_url = _loc1_["server"]; }',), online[("Main.as", 252)].after)
        self.assertEqual((access[40].strip().replace("this.main.url + ", "this.main.server_url + "),), online[("AccessClass.as", 41)].after)
        self.assertNotEqual(access[40].strip(), online[("AccessClass.as", 41)].after[0])
        self.assertEqual(('if(this.main.server_url != "") { this.loader.dataFormat = URLLoaderDataFormat.VARIABLES; '
                          'this.loader.addEventListener(Event.OPEN,this.loaderOpenFunc); this.loader.addEventListener(Event.COMPLETE,this.loaderCompleteFunc); '
                          'this.loader.addEventListener(IOErrorEvent.IO_ERROR,this.URLLoaderIOErrorFunc); '
                          'this.loader.addEventListener(SecurityErrorEvent.SECURITY_ERROR,this.loaderSecurityErrorFunc); '
                          'addEventListener(Event.ENTER_FRAME,this.loadEnterFrameFunc); this.access_time = getTimer() / 1000; this.loader.load(_loc2_); return; } '
                          + access[332].strip(),), online[("AccessClass.as", 333)].after)
        # 差分の無いファイルと、当てたファイルの行の数は変わらない。
        self.assertEqual((ORIGINALS / "CodeWindow.as").read_bytes(), (output / "CodeWindow.as").read_bytes())
        for name in {f.source for f in fixes}:
            self.assertEqual((ORIGINALS / name).read_bytes().count(b"\n"), (output / name).read_bytes().count(b"\n"), name)


if __name__ == "__main__":
    unittest.main(verbosity=2)
