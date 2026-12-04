"""配布の zip の中身の確かめ（plan「配布物」§1.5・§2.1 の Task 4）: 原作の素材（SWF・AS3・画像・SE・BGM と、その置き場・名前）の項目を
release.py の original_material が見つけ、配布物の項目は通すこと。"""

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import release  # noqa: E402

TOP = "inishie-dungeon-20261204/"


class OriginalMaterialTests(unittest.TestCase):
    def test_配布物の項目は通す(self):
        names = [
            TOP,
            TOP + "InishieDungeon.exe",
            TOP + "extract.exe",
            TOP + "README.txt",
            TOP + "data/",
            TOP + "data/inishie.xml",
            TOP + "licenses/Godot-LICENSE.txt",
            TOP + "licenses/dotnet-ThirdPartyNotices.txt",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/hostfxr.dll",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/As3Transpiler.GeneratedAll.dll",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/As3Transpiler.GeneratedAll.pdb",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/System.Text.Json.dll",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/SndVol.dll",       # Snd の後が数字でない
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/Microsoft.AspNet.dll",   # .as で終わらない
        ]
        self.assertEqual([], release.original_material(names))

    def test_原作の素材の拡張子を見つける(self):
        names = [TOP + "inishie.swf", TOP + "scripts/Main.as", TOP + "x/Icon.PNG", TOP + "a.wav", TOP + "b.MP3", TOP + "c.flv"]
        self.assertEqual(names, release.original_material(names))

    def test_原作の素材の置き場を見つける(self):
        names = [TOP + "assets/", TOP + "assets/images/readme.txt", TOP + "bgm/", TOP + "BGM/list.txt",
                 TOP + "ffdec_export/script/x.txt", TOP + "audio/se/x.txt"]
        self.assertEqual(names, release.original_material(names))

    def test_原作の素材の名前を見つける(self):
        names = [TOP + "audiostock_123456.ogg", TOP + "x/Snd0", TOP + "x/snd175.bin"]
        self.assertEqual(names, release.original_material(names))


if __name__ == "__main__":
    unittest.main()
