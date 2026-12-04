"""配布の zip の中身の確かめ（plan「配布物」§1.5・§2.1 の Task 4、plan「Linux・macOS 対応」§1.2・§1.4・§1.6・§2.1 の Task 2）: 原作の素材
（SWF・AS3・画像・SE・BGM・OST.zip と、その置き場・名前）の項目を release.py の original_material が見つけ、3 つの OS の配布物の項目は通すこと。
書き出しの前に、GodotHost の下（pck に入る res://）の原作の素材を godot_project_material が見つけること（.godot・bin・obj は見ない）。zip の
項目に Unix の権限（実行ファイルは 755、ほかは 644）を書き、macOS の .app を権限ごと写すこと（package）。zip の中身の一覧を書き、原作の素材が
あれば zip を消して止まること（check_package）。Mach-O の署名（LC_CODE_SIGNATURE）が無ければ止まること（require_code_signature）。"""

import struct
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import release  # noqa: E402

TOP = "inishie-dungeon-20261204/"
TEMP = Path(tempfile.gettempdir()) / "opencode"
TEMP.mkdir(exist_ok=True)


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
            TOP + "licenses/dotnet-THIRD-PARTY-NOTICES.txt",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/hostfxr.dll",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/As3Transpiler.GeneratedAll.dll",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/As3Transpiler.GeneratedAll.pdb",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/System.Text.Json.dll",
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/SndVol.dll",       # Snd の後が数字でない
            TOP + "data_As3Transpiler.GodotHost_windows_x86_64/Microsoft.AspNet.dll",   # .as で終わらない
        ]
        self.assertEqual([], release.original_material(names))

    def test_LinuxとmacOSの配布物の項目は通す(self):
        app = TOP + "InishieDungeon.app/Contents/"
        names = [
            TOP + "InishieDungeon.x86_64",
            TOP + "extract",
            TOP + "data_As3Transpiler.GodotHost_linuxbsd_x86_64/libcoreclr.so",
            TOP + "data_As3Transpiler.GodotHost_linuxbsd_x86_64/createdump",
            app + "Info.plist",
            app + "PkgInfo",
            app + "MacOS/AS3 Transpiler GodotHost",
            app + "Resources/AS3 Transpiler GodotHost.pck",
            app + "Resources/icon.icns",
            app + "Resources/PrivacyInfo.xcprivacy",
            app + "Resources/data_As3Transpiler.GodotHost_macos_arm64/libcoreclr.dylib",
            app + "Resources/data_As3Transpiler.GodotHost_macos_x86_64/As3Transpiler.GeneratedAll.dll",
            app + "_CodeSignature/CodeResources",
        ]
        self.assertEqual([], release.original_material(names))

    def test_原作の素材の拡張子を見つける(self):
        names = [TOP + "inishie.swf", TOP + "scripts/Main.as", TOP + "x/Icon.PNG", TOP + "a.wav", TOP + "b.MP3", TOP + "c.flv",
                 TOP + "Inishie-Dungeon OST.zip"]
        self.assertEqual(names, release.original_material(names))

    def test_原作の素材の置き場を見つける(self):
        names = [TOP + "assets/", TOP + "assets/images/readme.txt", TOP + "bgm/", TOP + "BGM/list.txt",
                 TOP + "ffdec_export/script/x.txt", TOP + "audio/se/x.txt"]
        self.assertEqual(names, release.original_material(names))

    def test_原作の素材の名前を見つける(self):
        names = [TOP + "audiostock_123456.ogg", TOP + "x/Snd0", TOP + "x/snd175.bin"]
        self.assertEqual(names, release.original_material(names))


class GodotProjectMaterialTests(unittest.TestCase):
    def test_GodotHostの下の原作の素材を見つけGodotとビルドの出力は見ない(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            project = Path(name)
            for file in ["project.godot", "Main.tscn", "HostMain.cs", "HostMain.cs.uid", "Logic/HostArgs.cs",
                         "assets/.gdignore", "assets/images/1_img_door.png", "icon.png",
                         ".godot/imported/x.png-0.ctex", "obj/x.png", "bin/Debug/Snd1.wav"]:
                (project / file).parent.mkdir(parents=True, exist_ok=True)
                (project / file).write_bytes(b"")
            self.assertEqual(["assets/.gdignore", "assets/images/1_img_door.png", "icon.png"], release.godot_project_material(project))


def stage_files(root, files):
    """root/inishie-dungeon-20261204/ の下に files（/ 区切りの相対パス）を作り、そのフォルダを返す。"""
    stage = Path(root) / TOP.rstrip("/")
    for file in files:
        (stage / file).parent.mkdir(parents=True, exist_ok=True)
        (stage / file).write_bytes(file.encode())
    return stage


def modes(archive):
    """zip の項目の名前 → (作った OS, Unix の権限)。"""
    with zipfile.ZipFile(archive) as package:
        return {entry.filename: (entry.create_system, entry.external_attr >> 16) for entry in package.infolist()}


class PackageTests(unittest.TestCase):
    def test_Unixの権限を書き実行ファイルは755ほかは644(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            stage = stage_files(name, ["InishieDungeon.x86_64", "extract", "README.txt", "data/inishie.xml",
                                       "data_As3Transpiler.GodotHost_linuxbsd_x86_64/libcoreclr.so"])
            archive = Path(name) / "linux.zip"
            release.package(archive, stage, {"InishieDungeon.x86_64", "extract"})
            self.assertEqual({
                TOP + "InishieDungeon.x86_64": (3, 0o100755),
                TOP + "README.txt": (3, 0o100644),
                TOP + "data/": (3, 0o40755),
                TOP + "data/inishie.xml": (3, 0o100644),
                TOP + "data_As3Transpiler.GodotHost_linuxbsd_x86_64/": (3, 0o40755),
                TOP + "data_As3Transpiler.GodotHost_linuxbsd_x86_64/libcoreclr.so": (3, 0o100644),
                TOP + "extract": (3, 0o100755),
            }, modes(archive))
            with zipfile.ZipFile(archive) as package:
                self.assertEqual(b"extract", package.read(TOP + "extract"))

    def test_macOSのappはGodotのzipの項目を権限ごと写しappの名前を変える(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            stage = stage_files(name, ["extract"])
            godot = Path(name) / "InishieDungeon.zip"
            with zipfile.ZipFile(godot, "w") as export:
                for entry, mode in (("AS3 Transpiler GodotHost.app/Contents/MacOS/AS3 Transpiler GodotHost", 0o100755),
                                    ("AS3 Transpiler GodotHost.app/Contents/Info.plist", 0o100644)):
                    info = zipfile.ZipInfo(entry)
                    info.create_system, info.external_attr = 3, mode << 16
                    export.writestr(info, entry.encode())
            archive = Path(name) / "macos.zip"
            release.package(archive, stage, {"extract"}, app=godot)
            app = TOP + "InishieDungeon.app/Contents/"
            self.assertEqual({
                TOP + "extract": (3, 0o100755),
                app + "MacOS/AS3 Transpiler GodotHost": (3, 0o100755),
                app + "Info.plist": (3, 0o100644),
            }, modes(archive))
            with zipfile.ZipFile(archive) as package:
                self.assertEqual(b"AS3 Transpiler GodotHost.app/Contents/Info.plist", package.read(app + "Info.plist"))


class CheckPackageTests(unittest.TestCase):
    def test_中身の一覧を書き項目の数を返す(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            stage = stage_files(name, ["extract", "data/inishie.xml"])
            archive = Path(name) / "inishie-dungeon-20261204-linux.zip"
            release.package(archive, stage, {"extract"})
            self.assertEqual(3, release.check_package(archive))
            self.assertEqual(f"{0:>12} {TOP}data/\n{16:>12} {TOP}data/inishie.xml\n{7:>12} {TOP}extract\n",
                             (Path(name) / "inishie-dungeon-20261204-linux.txt").read_text(encoding="utf-8"))

    def test_原作の素材があればzipを消して止まる(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            stage = stage_files(name, ["InishieDungeon.exe", "assets/images/1_img_door.png"])
            archive = Path(name) / "inishie-dungeon-20261204-windows.zip"
            release.package(archive, stage, set())
            with self.assertRaises(SystemExit) as stop:
                release.check_package(archive)
            self.assertEqual(1, stop.exception.code)
            self.assertFalse(archive.exists())


LC_UUID, LC_CODE_SIGNATURE = 0x1B, 0x1D


def mach_o(*commands):
    """arm64 の 64 bit の Mach-O（実行ファイル）の頭と、load command（番号）を並べたバイト列。"""
    body = b"".join(struct.pack("<II16s", LC_UUID, 24, b"") if command == LC_UUID else struct.pack("<IIII", command, 16, 0, 0)
                    for command in commands)
    return struct.pack("<IiiIIIII", 0xFEEDFACF, 0x0100000C, 0, 2, len(commands), len(body), 0, 0) + body


def fat(*slices):
    """fat（universal）の Mach-O: 32 bit の fat_arch で slices を並べる。"""
    offset, archs, bodies = 4096, b"", b""
    for body in slices:
        archs += struct.pack(">iiIII", 0x0100000C, 0, offset + len(bodies), len(body), 12)
        bodies += body
    head = struct.pack(">II", 0xCAFEBABE, len(slices)) + archs
    return head + bytes(offset - len(head)) + bodies


class CodeSignatureTests(unittest.TestCase):
    def check(self, data):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            path = Path(name) / "extract"
            path.write_bytes(data)
            release.require_code_signature(path)

    def test_署名のあるMachOは通す(self):
        self.check(mach_o(LC_UUID, LC_CODE_SIGNATURE))
        self.check(fat(mach_o(LC_CODE_SIGNATURE), mach_o(LC_UUID, LC_CODE_SIGNATURE)))

    def test_署名の無いMachOで止まる(self):
        for data in (mach_o(LC_UUID), fat(mach_o(LC_CODE_SIGNATURE), mach_o(LC_UUID))):
            with self.assertRaises(SystemExit) as stop:
                self.check(data)
            self.assertEqual(1, stop.exception.code)


if __name__ == "__main__":
    unittest.main()
