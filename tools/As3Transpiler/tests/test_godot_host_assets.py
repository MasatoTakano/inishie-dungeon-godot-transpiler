"""GodotHost の資産の配置（GodotHost/prepare_assets.py。Godot での起動の plan の Task 7）を確かめる: Host の FileAssets が読む形
（images/・sounds/）への配置と .gdignore、写す前に配置先を空にすること、SE の原本の選び方（この worktree → main の作業ツリー）、SE が
足りないときの手順の提示と非配置。"""

import hashlib
import importlib.util
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL = Path(__file__).resolve().parents[1]
SCRIPT = TOOL / "GodotHost/prepare_assets.py"
TEMP = Path(r"%TEMP%\opencode")


def load_tool():
    spec = importlib.util.spec_from_file_location("prepare_assets", SCRIPT)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def make_sounds(directory, skip=(), mp3=(5,)):
    directory.mkdir(parents=True, exist_ok=True)
    for number in range(176):
        if number in skip:
            continue
        suffix = ".mp3" if number in mp3 else ".wav"
        (directory / f"Snd{number}{suffix}").write_bytes(f"音{number}".encode("utf-8"))


class PrepareAssetsTests(unittest.TestCase):
    def setUp(self):
        TEMP.mkdir(parents=True, exist_ok=True)
        self.directory = tempfile.TemporaryDirectory(dir=TEMP)
        self.addCleanup(self.directory.cleanup)
        self.temp = Path(self.directory.name)
        self.images = self.temp / "画像"
        self.images.mkdir()
        (self.images / "1_img_a.png").write_bytes(b"png-a")
        (self.images / "2_img_b.png").write_bytes(b"png-b")
        (self.images / "2_img_b.png.import").write_bytes(b"import")
        self.dest = self.temp / "配置先"

    def prepare(self, *arguments):
        # ルート以外の作業ディレクトリ・日本語のパスでも実プロセスを通す。
        result = subprocess.run(
            [sys.executable, str(SCRIPT), "--images-source", str(self.images), "--dest", str(self.dest), *map(str, arguments)],
            cwd=self.temp, capture_output=True, encoding="utf-8",
            env={**os.environ, "PYTHONIOENCODING": "utf-8", "PYTHONDONTWRITEBYTECODE": "1"},
        )
        return result.returncode, result.stdout + result.stderr

    def test_画像とSEをFileAssetsが読む形へ写しgdignoreを置く(self):
        se = self.temp / "se"
        make_sounds(se)
        (se / "Snd0.wav.import").write_bytes(b"import")
        code, output = self.prepare("--se-source", se)
        self.assertEqual(0, code, output)
        self.assertEqual(["1_img_a.png", "2_img_b.png"], sorted(path.name for path in (self.dest / "images").iterdir()))
        self.assertEqual(b"png-b", (self.dest / "images/2_img_b.png").read_bytes())
        sounds = sorted(path.name for path in (self.dest / "sounds").iterdir())
        self.assertEqual(176, len(sounds))
        self.assertIn("Snd5.mp3", sounds)
        self.assertIn("Snd175.wav", sounds)
        self.assertEqual("音42".encode("utf-8"), (self.dest / "sounds/Snd42.wav").read_bytes())
        # Godot の import を通さない（.gdignore のあるディレクトリは Godot が取り込まない）。
        self.assertTrue((self.dest / ".gdignore").is_file())
        manifest = hashlib.sha256(b"".join(f"{name} {hashlib.sha256(data).hexdigest()}\n".encode("utf-8")
                                           for name, data in [("1_img_a.png", b"png-a"), ("2_img_b.png", b"png-b")])).hexdigest()
        self.assertIn(f"画像 2 枚: {self.images.resolve()} → {self.dest.resolve() / 'images'}（名前と SHA256 の一覧の SHA256 {manifest}）", output)
        self.assertIn(f"SE 176 個: {se.resolve()} → {self.dest.resolve() / 'sounds'}", output)

    def test_写す前に配置先の画像と音を空にする(self):
        # 前の実行の写しを残さない（ある番号の SE が wav と mp3 の間で替わると両方が残り、FileAssets が列挙の後の方を取る）。
        se = self.temp / "se"
        make_sounds(se, mp3=(5,))
        for directory, name in (("images", "9_img_old.png"), ("sounds", "Snd5.wav")):
            (self.dest / directory).mkdir(parents=True, exist_ok=True)
            (self.dest / directory / name).write_bytes(b"old")
        code, output = self.prepare("--se-source", se)
        self.assertEqual(0, code, output)
        self.assertEqual(["1_img_a.png", "2_img_b.png"], sorted(path.name for path in (self.dest / "images").iterdir()))
        sounds = sorted(path.name for path in (self.dest / "sounds").iterdir())
        self.assertEqual(176, len(sounds))
        self.assertIn("Snd5.mp3", sounds)
        self.assertNotIn("Snd5.wav", sounds)

    def test_SEが足りなければ再生成の手順を示して失敗し何も配置しない(self):
        se = self.temp / "se"
        make_sounds(se, skip=(3, 100))
        code, output = self.prepare("--se-source", se)
        self.assertEqual(1, code, output)
        self.assertIn(f"SE の原本が足りません: {se.resolve()}（無い: Snd3・Snd100）", output)
        self.assertIn("pwsh tools/RenameSoundAssets.ps1", output)
        self.assertIn("py tools/FixSoundAssetFormat.py", output)
        self.assertLess(output.index("RenameSoundAssets"), output.index("FixSoundAssetFormat"))
        self.assertFalse(self.dest.exists())

    def test_同じ番号のwavとmp3が両方あるのは足りないのと同じ(self):
        se = self.temp / "se"
        make_sounds(se)
        (se / "Snd7.mp3").write_bytes(b"dup")
        code, output = self.prepare("--se-source", se)
        self.assertEqual(1, code, output)
        self.assertIn("Snd7（.wav と .mp3 の両方）", output)
        self.assertFalse(self.dest.exists())

    def test_SEの原本は全部がある最初の候補(self):
        tool = load_tool()
        worktree, main = self.temp / "worktree/audio/se", self.temp / "main/audio/se"
        make_sounds(worktree, skip=(0,))
        make_sounds(main)
        chosen, files = tool.choose_se_source([worktree, main])
        self.assertEqual(main, chosen)
        self.assertEqual(176, len(files))
        make_sounds(worktree)
        chosen, _ = tool.choose_se_source([worktree, main])
        self.assertEqual(worktree, chosen)
        self.assertEqual((None, None), tool.choose_se_source([self.temp / "無い"]))

    def test_mainの作業ツリーはgitの共通のディレクトリの親(self):
        # Temp に main の作業ツリーと別の worktree を作り、どちらからも main の作業ツリーを求められること（期待値は作った場所）。
        tool = load_tool()
        main, worktree = self.temp / "main", self.temp / "wt"
        subprocess.run(["git", "init", "-q", str(main)], check=True)
        subprocess.run(["git", "-C", str(main), "worktree", "add", "-q", "--orphan", "-b", "b", str(worktree)], check=True)
        self.assertEqual(main.resolve(), tool.main_worktree(worktree).resolve())
        self.assertEqual(main.resolve(), tool.main_worktree(main).resolve())
        self.assertIsNone(tool.main_worktree(self.temp))


if __name__ == "__main__":
    unittest.main()
