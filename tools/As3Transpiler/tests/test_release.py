"""配布の zip の中身の確かめ（plan「配布物」§1.5・§2.1 の Task 4、plan「Linux・macOS 対応」§1.2・§1.4・§1.6・§2.1 の Task 2）: 原作の素材
（SWF・AS3・画像・SE・BGM・OST.zip と、その置き場・名前）の項目を release.py の original_material が見つけ、3 つの OS の配布物の項目は通すこと。
書き出しの前に、GodotHost の下（pck に入る res://）の原作の素材を godot_project_material が見つけること（.godot・bin・obj は見ない）。zip の
項目に Unix の権限（実行ファイルは 755、ほかは 644）を書き、署名し直した macOS の .app に Godot の zip の権限を付けて入れること（package）。zip の
中身の一覧を書き、原作の素材があれば zip を消して止まること（check_package）。macOS の extract（Mach-O）に署名（LC_CODE_SIGNATURE）が無ければ止まる
こと（require_code_signature）。plan「Linux・macOS 対応」§1.5 の「署名し直し」: DER の長さが最小の形でなければ止まること（require_minimal_der）、
thin と fat の Mach-O の DER の entitlements を確かめ、.app の実行ファイルはどのスライスにも要ること（require_der_entitlements）、rcodesign が
無ければ案内して止まること（find_rcodesign）。plan「疑似サーバの仮の応答・配布物の名前とライセンス・F9 の積み残し」§2: 配布物のフォルダに
OS によらない物（data/*.xml・README.txt・LICENSE・licenses/ と Ruffle の MIT の表記）を足すこと（add_documents）、名前とアイコンの書き出しの設定。"""

import configparser
import contextlib
import io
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
            app + "MacOS/Inishie Dungeon Godot",
            app + "Resources/Inishie Dungeon Godot.pck",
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

    def test_macOSのappは署名し直した中身にGodotのzipの権限を付けappの名前を変える(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            stage = stage_files(name, ["extract"])
            godot = Path(name) / "InishieDungeon.zip"
            with zipfile.ZipFile(godot, "w") as export:
                for entry, mode in (("Inishie Dungeon Godot.app/Contents/MacOS/Inishie Dungeon Godot", 0o100755),
                                    ("Inishie Dungeon Godot.app/Contents/Info.plist", 0o100644)):
                    info = zipfile.ZipInfo(entry)
                    info.create_system, info.external_attr = 3, mode << 16
                    export.writestr(info, b"godot")
            # 署名し直した .app（Godot の zip を展開して rcodesign で署名した物）。Contents/new は Godot の zip に無い項目。
            folder = Path(name) / "app" / "Inishie Dungeon Godot.app"
            for file in ("Contents/MacOS/Inishie Dungeon Godot", "Contents/Info.plist", "Contents/new"):
                (folder / file).parent.mkdir(parents=True, exist_ok=True)
                (folder / file).write_bytes(b"signed " + file.encode())
            archive = Path(name) / "macos.zip"
            release.package(archive, stage, {"extract"}, app=(godot, folder))
            app = TOP + "InishieDungeon.app/Contents/"
            self.assertEqual({
                TOP + "extract": (3, 0o100755),
                app: (3, 0o40755),
                app + "Info.plist": (3, 0o100644),
                app + "MacOS/": (3, 0o40755),
                app + "MacOS/Inishie Dungeon Godot": (3, 0o100755),
                app + "new": (3, 0o100644),
            }, modes(archive))
            with zipfile.ZipFile(archive) as package:
                self.assertEqual(b"signed Contents/MacOS/Inishie Dungeon Godot", package.read(app + "MacOS/Inishie Dungeon Godot"))


class DocumentsTests(unittest.TestCase):
    def test_データとREADMEとLICENSEとライセンスの表記を足す(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            licenses = Path(name) / "licenses"
            licenses.mkdir()
            (licenses / "Godot-LICENSE.txt").write_bytes(b"godot")
            stage = Path(name) / TOP.rstrip("/")
            stage.mkdir()
            release.add_documents(stage, licenses)
            xml = [f"data/{path.name}" for path in (release.ROOT / "data").glob("*.xml")]
            self.assertEqual(19, len(xml))
            self.assertEqual(sorted(["LICENSE", "README.txt", "licenses/Godot-LICENSE.txt", "licenses/Ruffle-LICENSE.txt", *xml]),
                             sorted(path.relative_to(stage).as_posix() for path in stage.rglob("*") if path.is_file()))
            license = (stage / "LICENSE").read_text(encoding="utf-8")
            self.assertTrue(license.startswith("Required Notice: Copyright (c) 2026 Masato Takano\n\n# PolyForm Noncommercial License 1.0.0\n"))
            ruffle = (stage / "licenses/Ruffle-LICENSE.txt").read_text(encoding="utf-8")
            self.assertTrue(ruffle.startswith("Copyright (c) 2018-2022 Ruffle LLC <ruffle@ruffle.rs> and Ruffle contributors\n"))
            self.assertTrue(ruffle.endswith("IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER\nDEALINGS IN THE SOFTWARE.\n"))
            self.assertEqual((release.HERE / "release-README.txt").read_bytes(), (stage / "README.txt").read_bytes())


def godot_config(path):
    """Godot の設定のファイル（project.godot・export_presets.cfg）の 節 → 項目 → 値（引用の "…" は外す）。"""
    parser = configparser.ConfigParser(interpolation=None, comment_prefixes=(";",), strict=False)
    parser.optionxform = str
    parser.read_string("[_]\n" + path.read_text(encoding="utf-8"))
    return {section: {key: value.strip('"') for key, value in parser[section].items()} for section in parser.sections()}


class ExportSettingsTests(unittest.TestCase):
    def test_窓の題とWindowsの製品名と説明は同じ名前でアイコンは最近傍で広げる(self):
        project = godot_config(release.HERE / "GodotHost/project.godot")["application"]
        presets = godot_config(release.HERE / "GodotHost/export_presets.cfg")
        options = {presets[section]["platform"]: presets[f"{section}.options"] for section in presets if f"{section}.options" in presets}
        self.assertEqual("Inishie Dungeon Godot", project["config/name"])
        self.assertEqual(project["config/name"], options["Windows Desktop"]["application/product_name"])
        self.assertEqual(project["config/name"], options["Windows Desktop"]["application/file_description"])
        self.assertTrue((release.HERE / "GodotHost" / project["config/icon"].removeprefix("res://")).is_file())
        # ドット絵の字なので、exe・.app のアイコンの大きさへは最近傍で広げる（既定の Lanczos はぼやける）。
        self.assertEqual("0", options["Windows Desktop"]["application/icon_interpolation"])
        self.assertEqual("0", options["macOS"]["application/icon_interpolation"])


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


class CodeSignatureTests(unittest.TestCase):
    def check(self, data):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            path = Path(name) / "extract"
            path.write_bytes(data)
            release.require_code_signature(path)

    def test_署名のあるMachOは通す(self):
        self.check(mach_o(LC_UUID, LC_CODE_SIGNATURE))

    def test_署名の無いMachOで止まる(self):
        with self.assertRaises(SystemExit) as stop:
            self.check(mach_o(LC_UUID))
        self.assertEqual(1, stop.exception.code)


def minimal(size):
    """DER の最小の形の長さ。"""
    if size < 0x80:
        return bytes([size])
    digits = size.to_bytes((size.bit_length() + 7) // 8, "big")
    return bytes([0x80 | len(digits)]) + digits


def godot(size):
    """Godot 4.7.2 の署名の DER の長さの形（長さによらず 82 hi lo。plan §1.5 の「署名し直し」）。"""
    return b"\x82" + size.to_bytes(2, "big")


def tlv(tag, *children, form=minimal):
    return bytes([tag]) + form(len(b"".join(children))) + b"".join(children)


def entitlements(form=minimal, key=b"com.apple.security.cs.allow-jit"):
    """Apple の形の DER の entitlements（[APPLICATION 16] { INTEGER 1, [CONTEXT 16] { SEQUENCE { UTF8String キー, BOOLEAN 真 } } }）。"""
    return tlv(0x70, tlv(0x02, b"\x01", form=form),
               tlv(0xB0, tlv(0x30, tlv(0x0C, key, form=form), tlv(0x01, b"\xff", form=form), form=form), form=form), form=form)


class MinimalDerTests(unittest.TestCase):
    def check(self, data):
        with self.assertRaises(SystemExit) as stop:
            release.require_minimal_der(data, "x")
        self.assertEqual(1, stop.exception.code)

    def test_最小の形は通す(self):
        release.require_minimal_der(entitlements(), "x")
        long = entitlements(key=b"k" * 200)     # 128 以上の長さは長い形（81 c8 ほか）が最小
        self.assertIn(b"\x0c\x81\xc8", long)
        release.require_minimal_der(long, "x")

    def test_Godotの長い形の長さで止まる(self):
        self.check(entitlements(form=godot))

    def test_128未満の長さを81の形で書くと止まる(self):
        self.check(entitlements(form=lambda size: bytes([0x81, size])))

    def test_入れ子の要素の長さも見る(self):
        inner = tlv(0x30, tlv(0x0C, b"com.apple.security.cs.allow-jit", form=lambda size: bytes([0x81, size])), tlv(0x01, b"\xff"))
        self.check(tlv(0x70, tlv(0x02, b"\x01"), tlv(0xB0, inner)))

    def test_128以上の長さを82_00_xxの形で書くと止まる(self):
        # 本物の Godot の外側（31 82 00 ef）と同じく、長さは 128 以上で頭が 0。中は最小の形にし、この 1 つだけで止まることを見る。
        data = tlv(0x70, tlv(0x02, b"\x01"), tlv(0xB0, tlv(0x30, tlv(0x0C, b"k" * 200), tlv(0x01, b"\xff"))), form=godot)
        self.assertEqual(b"\x70\x82\x00\xd7", data[:4])
        self.check(data)

    def test_不定長の80で止まる(self):
        self.check(b"\x70\x80" + tlv(0x02, b"\x01") + b"\x00\x00")

    def test_中身が外に収まらなければ止まる(self):
        self.check(entitlements()[:-1])


CD, DER = (0, 0xFADE0C02), (7, 0xFADE7172)


def signed_mach_o(*blobs):
    """署名（SuperBlob に blobs〔(index の番号, magic, 中身)〕を並べた物）のある arm64 の 64 bit の Mach-O。"""
    index, body, offset = b"", b"", 12 + 8 * len(blobs)
    for kind, magic, content in blobs:
        index += struct.pack(">II", kind, offset + len(body))
        body += struct.pack(">II", magic, 8 + len(content)) + content
    signature = struct.pack(">III", 0xFADE0CC0, offset + len(body), len(blobs)) + index + body
    return (struct.pack("<IiiIIIII", 0xFEEDFACF, 0x0100000C, 0, 2, 1, 16, 0, 0)
            + struct.pack("<IIII", LC_CODE_SIGNATURE, 16, 48, len(signature)) + signature)


def fat(*slices):
    """slices（64 bit の Mach-O）を並べた fat の Mach-O。"""
    offset, table = 8 + 20 * len(slices), b""
    for piece in slices:
        table += struct.pack(">iiIII", 0x0100000C, 0, offset, len(piece), 0)
        offset += len(piece)
    return struct.pack(">II", 0xCAFEBABE, len(slices)) + table + b"".join(slices)


class DerEntitlementsTests(unittest.TestCase):
    def check(self, data, required=False):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            path = Path(name) / "Inishie Dungeon Godot"
            path.write_bytes(data)
            return release.require_der_entitlements(path, required)

    def stops(self, data, required=False):
        with self.assertRaises(SystemExit) as stop:
            self.check(data, required)
        self.assertEqual(1, stop.exception.code)

    def test_thinのMachOのDERのentitlementsを確かめる(self):
        self.assertEqual(1, self.check(signed_mach_o((*CD, b"cd"), (*DER, entitlements()))))
        self.stops(signed_mach_o((*CD, b"cd"), (*DER, entitlements(form=godot))))

    def test_fatのMachOは全部のスライスを確かめる(self):
        good = signed_mach_o((*CD, b"cd"), (*DER, entitlements()))
        self.assertEqual(2, self.check(fat(good, good)))
        self.stops(fat(good, signed_mach_o((*CD, b"cd"), (*DER, entitlements(form=godot)))))

    def test_blobの無いMachOとMachOでないファイルは通す(self):
        self.assertEqual(0, self.check(signed_mach_o((*CD, b"cd"))))
        self.assertEqual(0, self.check(mach_o(LC_UUID)))
        self.assertEqual(0, self.check(b"GDPC" + bytes(60)))

    def test_実行ファイルはどのスライスにもDERのentitlementsが無ければ止まる(self):
        good = signed_mach_o((*CD, b"cd"), (*DER, entitlements()))
        self.assertEqual(2, self.check(fat(good, good), required=True))
        self.stops(fat(good, signed_mach_o((*CD, b"cd"))), required=True)
        self.stops(mach_o(LC_UUID), required=True)
        self.stops(b"GDPC" + bytes(60), required=True)


class RcodesignTests(unittest.TestCase):
    def test_見つからなければ入れ方と引数を案内して止まる(self):
        output = io.StringIO()
        with self.assertRaises(SystemExit) as stop, contextlib.redirect_stdout(output):
            release.find_rcodesign(str(TEMP / "no-such-folder" / "rcodesign.exe"))
        self.assertEqual(1, stop.exception.code)
        self.assertIn("--rcodesign", output.getvalue())
        self.assertIn("apple-codesign-0.29.0", output.getvalue())

    def test_指定した実行ファイルを返す(self):
        with tempfile.TemporaryDirectory(dir=TEMP) as name:
            path = Path(name) / "rcodesign.exe"
            path.write_bytes(b"")
            self.assertEqual(str(path), release.find_rcodesign(str(path)))


if __name__ == "__main__":
    unittest.main()
