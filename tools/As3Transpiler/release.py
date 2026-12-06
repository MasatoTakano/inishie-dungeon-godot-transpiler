"""配布の zip を作る（plan「配布物」§1.1・§1.5、plan「Linux・macOS 対応」§1.2〜§1.6。開発の側の道具）。1 回の実行で Windows・Linux・macOS
（Apple Silicon）の 3 つの zip を作る。順に、Godot の export テンプレート（3 つの OS の物。無ければ入れ方を出して止まる）・Godot の版・GodotHost の
下に原作の素材が無いこと（godot_project_material。pck に入るので）を確かめ → 生成（diagnose.py）→ Godot のライセンスの表記（release_licenses.gd）
→ OS ごとに、抽出の道具の publish（extract.exe・extract。自己完結の単一ファイル。macOS の物は署名を確かめる）→ GodotHost の書き出し
（export_presets.cfg。Windows・Linux は実行ファイルと data_…/、macOS は .app の入った zip。macOS は .app を展開して rcodesign で署名し直し、DER の
entitlements を確かめる: plan「Linux・macOS 対応」§1.5 の「署名し直し」）→ data/*.xml・README.txt（原本は release-README.txt）・LICENSE（この
リポジトリのライセンス）・licenses/（Godot、Runtime の DLL が含む Ruffle の表の MIT の表記 Ruffle-LICENSE.txt、.NET は同梱した版の RID の
ランタイムパックの LICENSE.TXT・THIRD-PARTY-NOTICES.TXT）を足して zip にする（package。Unix の権限つき）→ 中身の一覧と原作の素材の確かめ
（check_package）。どこかで失敗したら止まる（終了 1）。

出力はリポジトリのルートの release/（追跡しない）: inishie-dungeon-<日付>-<OS>.zip（OS は windows・linux・macos。中はフォルダ
inishie-dungeon-<日付>/）と、zip の中身の一覧 inishie-dungeon-<日付>-<OS>.txt（大きさと名前）。作業の場所は release/build/（実行のたびに作り直す）。

    py tools/As3Transpiler/release.py [--godot <Godot 4.7.2 .NET 版のエディターの実行ファイル>] [--rcodesign <rcodesign の実行ファイル>]
"""

import argparse
import datetime
import json
import os
import plistlib
import re
import shutil
import struct
import subprocess
import sys
import zipfile
from dataclasses import dataclass
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUTPUT = ROOT / "release"
GODOT_VERSION = "4.7.2.stable.mono"
GODOT_TEMPLATES = Path(os.environ.get("APPDATA", "")) / "Godot/export_templates" / GODOT_VERSION
ASSEMBLY = "As3Transpiler.GodotHost"   # C# の publish の名前（project.godot の dotnet/project/assembly_name）
APP = "InishieDungeon.app"             # 配布物の macOS の .app（Godot は config/name の名前〔Inishie Dungeon Godot.app〕で書き出す。署名は .app の
                                       # フォルダの名前を含まない）


@dataclass(frozen=True)
class Target:
    """1 つの OS の配布物（plan「Linux・macOS 対応」§1.2。名前は 4.7.2 で書き出して確かめた物）。"""
    name: str                   # zip の名前の OS
    preset: str                 # export_presets.cfg のプリセット
    template: str               # export テンプレートのファイル
    rid: str                    # extract の RID（.NET のライセンスの表記のランタイムパックも）
    extract: str                # extract の名前
    export: str                 # 書き出しの出力（Windows・Linux は配布物のフォルダの実行ファイル、macOS は作業の場所の zip）
    data: str                   # C# の data のフォルダ（実行ファイルのフォルダか .app からのパス）
    native: tuple[str, ...]     # data の .NET のランタイム（C# が書き出された確かめ）
    executables: frozenset[str]  # zip で 755 にする物（配布物のフォルダからのパス）

    @property
    def app(self):
        return self.export.endswith(".zip")


TARGETS = (
    Target("windows", "Windows Desktop", "windows_release_x86_64.exe", "win-x64", "extract.exe", "InishieDungeon.exe",
           f"data_{ASSEMBLY}_windows_x86_64", ("hostfxr.dll", "coreclr.dll"), frozenset()),
    Target("linux", "Linux", "linux_release.x86_64", "linux-x64", "extract", "InishieDungeon.x86_64",
           f"data_{ASSEMBLY}_linuxbsd_x86_64", ("libhostfxr.so", "libcoreclr.so"), frozenset({"InishieDungeon.x86_64", "extract"})),
    # 公式のテンプレートは universal だけなので universal で書き出す（C# は arm64 と x86_64 の 2 つが .app に入る。plan §1.5）。
    Target("macos", "macOS", "macos.zip", "osx-arm64", "extract", "InishieDungeon.zip",
           f"Contents/Resources/data_{ASSEMBLY}_macos_arm64", ("libhostfxr.dylib", "libcoreclr.dylib"), frozenset({"extract"})),
)

# 原作の素材（配布物に入れない。plan §1.5・AGENTS.md「原作の素材と BGM」）: 拡張子、置き場（項目のパスのどこかの名前）、ファイルの名前の頭（BGM の
# audiostock_・SE の Snd<数字>）。大文字と小文字は区別しない。
ORIGINAL_SUFFIXES = {".swf", ".as", ".png", ".wav", ".mp3", ".flv", ".zip"}
ORIGINAL_DIRECTORIES = {"assets", "bgm", "ffdec_export", "audio"}
ORIGINAL_NAME = re.compile(r"audiostock_|snd\d", re.IGNORECASE)
# GodotHost の下で pck に入らない物: Godot の作業物と C# のビルドの出力。
GODOT_OUTPUTS = {".godot", "bin", "obj"}
MH_MAGIC_64, FAT_MAGIC = b"\xcf\xfa\xed\xfe", b"\xca\xfe\xba\xbe"   # 64 bit の Mach-O（小さい端）・fat（大きい端）の頭
LC_CODE_SIGNATURE = 0x1D
DER_ENTITLEMENTS = 0xFADE7172


def original_material(names):
    """zip の項目の名前（/ 区切り。ディレクトリは / で終わる）のうち、原作の素材に当たる物を元の順で返す。"""
    found = []
    for name in names:
        parts = [part.lower() for part in name.split("/") if part]
        if Path(parts[-1]).suffix in ORIGINAL_SUFFIXES or ORIGINAL_DIRECTORIES & set(parts) or ORIGINAL_NAME.match(parts[-1]):
            found.append(name)
    return found


def godot_project_material(directory):
    """Godot のプロジェクト（書き出すと exe の pck に入る res://）の下のファイルのうち、原作の素材に当たる物の相対パス（/ 区切り。名前の順）を
    返す。.godot・bin・obj の下は見ない。zip の項目の名前だけでは pck の中を見られないので、書き出しの前に確かめる。"""
    names = sorted(path.relative_to(directory).as_posix() for path in directory.rglob("*")
                   if path.is_file() and path.relative_to(directory).parts[0] not in GODOT_OUTPUTS)
    return original_material(names)


def add_documents(stage, licenses):
    """stage（配布物のフォルダ）に OS によらない物を足す: data/*.xml・README.txt（原本は release-README.txt）・LICENSE（このリポジトリの
    ライセンス。リポジトリのルートの物）・licenses/（licenses〔Godot の表記〕の写しと、Runtime の DLL が含む Ruffle の表〔Runtime/BitmapData.cs の
    FlashPremulFactor〕の MIT の表記 Ruffle-LICENSE.txt）。"""
    (stage / "data").mkdir()
    for xml in sorted((ROOT / "data").glob("*.xml")):
        shutil.copy2(xml, stage / "data" / xml.name)
    shutil.copy2(HERE / "release-README.txt", stage / "README.txt")
    shutil.copy2(ROOT / "LICENSE", stage / "LICENSE")
    shutil.copytree(licenses, stage / "licenses")
    shutil.copy2(HERE / "Runtime" / "Ruffle-LICENSE.txt", stage / "licenses" / "Ruffle-LICENSE.txt")


def package(archive, stage, executables, app=None):
    """stage（配布物のフォルダ）を zip にする。項目は stage の名前のフォルダの下で、Unix の権限を書く（作った OS は Unix。フォルダは 755、
    executables〔stage からの / 区切りのパス〕は 755、ほかは 644。Windows の Python の zipfile は書かないので、書かないと Linux の unzip が実行の
    権限を付けない）。app（Godot が書き出した macOS の zip と、それを展開して署名し直した .app のフォルダの組）があれば、.app のフォルダの中身を
    APP の名前のフォルダの下に入れ、ファイルには Godot の zip の同じパスの項目の権限を付ける（無い項目は 644）。"""
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as output:
        write_tree(output, stage, stage.name, {relative: 0o100755 for relative in executables})
        if app is None:
            return
        export, folder = app
        with zipfile.ZipFile(export) as godot:
            modes = {entry.filename.split("/", 1)[1]: entry.external_attr >> 16 for entry in godot.infolist()}
        write_tree(output, folder, f"{stage.name}/{APP}", modes)


def write_tree(output, folder, top, modes):
    """folder の下を top の下の項目として zip（output）に書く。フォルダは 755、ファイルは modes（folder からの / 区切りのパス → 権限）か 644。"""
    for path in sorted(folder.rglob("*")):
        relative = path.relative_to(folder).as_posix()
        entry = zipfile.ZipInfo.from_file(path, f"{top}/{relative}")
        entry.create_system = 3
        if path.is_dir():
            entry.external_attr = 0o40755 << 16 | 0x10
            output.writestr(entry, b"")
            continue
        entry.external_attr = modes.get(relative, 0o100644) << 16
        entry.compress_type = zipfile.ZIP_DEFLATED
        with open(path, "rb") as source, output.open(entry, "w") as target:
            shutil.copyfileobj(source, target)


def check_package(archive):
    """zip の中身の一覧（大きさと名前）を archive の横の .txt に書き、原作の素材があれば zip を消して止まる。項目の数を返す。"""
    with zipfile.ZipFile(archive) as output:
        entries = output.infolist()
    archive.with_suffix(".txt").write_text("".join(f"{entry.file_size:>12} {entry.filename}\n" for entry in entries), encoding="utf-8")
    found = original_material([entry.filename for entry in entries])
    if found:
        archive.unlink()
        fail(f"zip に原作の素材があります（zip を消しました）: {archive}\n" + "\n".join(found))
    return len(entries)


def require_code_signature(path):
    """64 bit の Mach-O（publish した macOS の extract。thin）に署名（load command の LC_CODE_SIGNATURE）が無ければ止まる（plan「Linux・macOS
    対応」§1.4。Apple Silicon は署名の無い arm64 のコードを動かさない。.NET SDK 9 は macOS の上でだけ extract に署名を付けた）。"""
    data = path.read_bytes()
    if data[:4] != MH_MAGIC_64:
        fail(f"64 bit の Mach-O でありません: {path}")
    if LC_CODE_SIGNATURE not in {command for command, _ in load_commands(data)}:
        fail(f"macOS の extract に署名（Mach-O の LC_CODE_SIGNATURE）がありません: {path}（.NET SDK 11 で publish してください）")


def load_commands(piece):
    """64 bit の Mach-O（1 つのスライス）の load command の番号と、その頭の位置。"""
    position = 32
    for _ in range(struct.unpack_from("<I", piece, 16)[0]):
        command, size = struct.unpack_from("<II", piece, position)
        yield command, position
        position += size


def mach_o_slices(data):
    """64 bit の Mach-O のスライス（thin はそれ自身、fat は中の各スライス）。Mach-O でなければ空。"""
    if data[:4] == MH_MAGIC_64:
        return [data]
    if data[:4] != FAT_MAGIC:
        return []
    table = (struct.unpack_from(">iiIII", data, 8 + 20 * index) for index in range(struct.unpack_from(">I", data, 4)[0]))
    return [data[offset:offset + size] for _, _, offset, size, _ in table]


def require_der_entitlements(path, required=False):
    """path が Mach-O なら、各スライスの署名の DER の entitlements（SuperBlob の中の magic 0xFADE7172 の blob）の長さが最小の形でなければ止まる
    （plan「Linux・macOS 対応」§1.5 の「署名し直し」）。確かめた blob の数を返す（Mach-O でない・署名や blob が無いときは 0）。required（.app の
    実行ファイル）なら、Mach-O でないか、どれかのスライスに DER の entitlements が無ければ止まる（entitlements が落ちると、Hardened Runtime の下で
    .NET の JIT が止まる）。"""
    slices = mach_o_slices(path.read_bytes())
    if required and not slices:
        fail(f"Mach-O でありません: {path}")
    count = 0
    for piece in slices:
        found = 0
        for command, position in load_commands(piece):
            if command != LC_CODE_SIGNATURE:
                continue
            offset, size = struct.unpack_from("<II", piece, position + 8)
            signature = piece[offset:offset + size]   # SuperBlob（大きい端）: magic・長さ・blob の数・index（番号・位置）
            for index in range(struct.unpack_from(">I", signature, 8)[0]):
                blob = struct.unpack_from(">I", signature, 16 + 8 * index)[0]
                magic, length = struct.unpack_from(">II", signature, blob)
                if magic == DER_ENTITLEMENTS:
                    require_minimal_der(signature[blob + 8:blob + length], path)
                    found += 1
        if required and not found:
            fail(f"署名に DER の entitlements が無いスライスがあります: {path}")
        count += found
    return count


def require_minimal_der(data, where):
    """DER（ASN.1）のバイト列を入れ子まで読み、長さが最小の形でない（128 未満を長い形で書く・長い形の頭が 0・不定長）か、中身が外に収まらなければ
    止まる。Godot 4.7.2 の署名は DER の entitlements の長さを全部 82 hi lo で書き、macOS 26 は起動を止める（godotengine/godot#124317）。"""
    def walk(start, end):
        position = start
        while position < end:
            if data[position] & 0x1F == 0x1F or position + 2 > end:
                fail(f"DER を読めません（位置 {position}）: {where}")
            first = data[position + 1]
            head, length = 2, first
            if first >= 0x80:
                digits = data[position + 2:position + 2 + (first & 0x7F)]
                head, length = 2 + len(digits), int.from_bytes(digits, "big")
                if not digits or digits[0] == 0 or length < 0x80:
                    fail(f"DER の長さが最小の形でありません（位置 {position}・{data[position + 1:position + head].hex(' ')}）: {where}")
            if position + head + length > end:
                fail(f"DER の中身が外に収まりません（位置 {position}）: {where}")
            if data[position] & 0x20:
                walk(position + head, position + head + length)
            position += head + length

    walk(0, len(data))


def find_rcodesign(path):
    """rcodesign の実行ファイル（path〔--rcodesign〕か PATH の rcodesign）。無ければ入れ方を案内して止まる（plan「Linux・macOS 対応」§1.5 の
    「署名し直し」）。"""
    rcodesign = shutil.which(path or "rcodesign")
    if rcodesign is None:
        fail(f"rcodesign が見つかりません（{path or 'PATH の rcodesign'}）。macOS の .app の署名し直しに使います（Godot 4.7.2 の署名の不具合の"
             "回避）。GitHub の indygreg/apple-platform-rs のリリースの apple-codesign-0.29.0-x86_64-pc-windows-msvc.zip を展開し、"
             "--rcodesign で rcodesign.exe を指定するか、PATH に置いてください。")
    return rcodesign


def fail(message):
    print(f"[止] {message}", flush=True)
    sys.exit(1)


def run(step, command, **options):
    command = [str(part) for part in command]
    print(f"[{step}] {subprocess.list2cmdline(command)}", flush=True)
    code = subprocess.run(command, **options).returncode
    if code != 0:
        fail(f"{step}が失敗しました（終了コード {code}）。")


def release(target, name, godot, dotnet, rcodesign, licenses, env):
    """1 つの OS の zip（release/inishie-dungeon-<日付>-<OS>.zip）と中身の一覧を作る。"""
    work = OUTPUT / "build" / target.name
    stage = work / name
    stage.mkdir(parents=True)
    run(f"{target.name} の抽出の道具の publish", [dotnet, "publish", HERE / "Extract", "-c", "Release", "-r", target.rid, "--self-contained",
                                                "-p:PublishSingleFile=true", "-p:PublishTrimmed=true", "-o", work / "extract"],
        cwd=ROOT, env=env)
    shutil.copy2(work / "extract" / target.extract, stage / target.extract)
    if target.app:
        require_code_signature(stage / target.extract)
    # Godot は書き出しの前に import を済ませ、C# を dotnet publish（自己完結）でビルドする。C# を書き出せなくても（sln が無いときほか）警告の
    # 扱いで終了 0 になるので、出力に実行ファイルと GodotHost の DLL と .NET のランタイムがあることを確かめる。
    exported = work / target.export if target.app else stage / target.export
    run(f"{target.name} の GodotHost の書き出し", [godot, "--headless", "--path", HERE / "GodotHost", "--export-release", target.preset, exported],
        cwd=ROOT, env=env)
    if target.app:
        if not exported.is_file():
            fail(f"書き出しの出力がありません: {exported}（Godot のログの ERROR を見てください）")
        with zipfile.ZipFile(exported) as export:
            export.extractall(work / "app")
        apps = list((work / "app").glob("*.app"))
        if len(apps) != 1:
            fail(f"書き出しの zip に .app が 1 つでありません: {exported}")
        folder = apps[0]
        # Godot 4.7.2 の署名は DER の entitlements が DER でなく、macOS 26 が起動を止める（godotengine/godot#124317）。rcodesign で ad-hoc で
        # 署名し直す（中の Mach-O を全部。Hardened Runtime・entitlements は引き継ぐ。識別子は、実行ファイルは Info.plist の CFBundleIdentifier、
        # dylib と createdump はファイルの名前）。直った Godot（4.7.3 か 4.8）に上げたら外す。
        run("macos の .app の署名し直し", [rcodesign, "sign", folder], cwd=ROOT, env=env)
        executable = folder / "Contents/MacOS" / plistlib.loads((folder / "Contents/Info.plist").read_bytes())["CFBundleExecutable"]
        count = sum(require_der_entitlements(path, required=path == executable) for path in sorted(folder.rglob("*")) if path.is_file())
        print(f"[macos の .app の署名の確かめ] DER の entitlements {count} 個の長さが最小の形（実行ファイルのどのスライスにもある）", flush=True)
    else:
        folder, executable = stage, exported
    for output in (executable, *(folder / target.data / file for file in (f"{ASSEMBLY}.dll", *target.native))):
        if not output.is_file():
            fail(f"書き出しの出力がありません: {output}（Godot のログの ERROR を見てください）")

    add_documents(stage, licenses)
    # .NET は同梱したランタイム（書き出しの runtimeconfig の includedFrameworks の版。extract も同じ net11.0 の自己完結）のランタイムパックの物。
    runtime = json.loads((folder / target.data / f"{ASSEMBLY}.runtimeconfig.json").read_text(encoding="utf-8"))
    runtime_version = next(framework["version"] for framework in runtime["runtimeOptions"]["includedFrameworks"]
                           if framework["name"] == "Microsoft.NETCore.App")
    pack = Path(os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget/packages") / f"microsoft.netcore.app.runtime.{target.rid}" / runtime_version
    for file, copy in (("LICENSE.TXT", "dotnet-LICENSE.txt"), ("THIRD-PARTY-NOTICES.TXT", "dotnet-THIRD-PARTY-NOTICES.txt")):
        if not (pack / file).is_file():
            fail(f"同梱した .NET のランタイムパックのライセンスの表記がありません: {pack / file}")
        shutil.copy2(pack / file, stage / "licenses" / copy)

    archive = OUTPUT / f"{name}-{target.name}.zip"
    package(archive, stage, target.executables, app=(exported, folder) if target.app else None)
    count = check_package(archive)
    print(f"[完了] {archive}（{archive.stat().st_size:,} バイト・項目 {count} 個・原作の素材なし）。中身の一覧 {archive.with_suffix('.txt')}",
          flush=True)


def main():
    parser = argparse.ArgumentParser(description="配布の zip を作る（release/inishie-dungeon-<日付>-<windows|linux|macos>.zip）。")
    parser.add_argument("--godot", help="Godot 4.7.2 .NET 版のエディターの実行ファイル（既定は PATH の godot。godot.cmd でもよい）")
    parser.add_argument("--rcodesign", help="rcodesign（apple-codesign 0.29.0）の実行ファイル（既定は PATH の rcodesign。macOS の .app の署名し直し）")
    args = parser.parse_args()

    missing = [target.template for target in TARGETS if not (GODOT_TEMPLATES / target.template).is_file()]
    if missing:
        fail(f"Godot 4.7.2 .NET 版の export テンプレートがありません: {GODOT_TEMPLATES}（{'・'.join(missing)}）\n"
             "Godot のエディターの「エディター → エクスポートテンプレートを管理」で 4.7.2.stable.mono をダウンロードしてインストールするか、"
             "Godot の公式の配布の Godot_v4.7.2-stable_mono_export_templates.tpz を同じ画面の「ファイルからインストール」で入れてください。")
    # subprocess は PATHEXT を見ないので、godot.cmd は shutil.which で探してフルパスで呼ぶ。
    godot = args.godot or shutil.which("godot")
    if godot is None:
        fail("Godot が見つかりません。--godot で Godot 4.7.2 .NET 版のエディターの実行ファイルを指定してください。")
    # エンジン（export テンプレート）と GodotSharp（エディターの版の NuGet）の版を揃える。
    version = subprocess.run([godot, "--version"], capture_output=True, text=True).stdout.strip()
    if not version.startswith(GODOT_VERSION):
        fail(f"Godot の版が {GODOT_VERSION} でありません（{version or '版を読めない'}）: {godot}")
    found = godot_project_material(HERE / "GodotHost")
    if found:
        fail("tools/As3Transpiler/GodotHost の下に原作の素材があります（書き出すと pck に入ります。消してから実行してください）:\n"
             + "\n".join(found))
    dotnet = shutil.which("dotnet")
    if dotnet is None:
        fail("dotnet が見つかりません（.NET SDK を入れてください）。")
    rcodesign = find_rcodesign(args.rcodesign)

    name = "inishie-dungeon-" + datetime.date.today().strftime("%Y%m%d")
    build = OUTPUT / "build"
    if build.exists():
        shutil.rmtree(build)
    build.mkdir(parents=True)
    for target in TARGETS:
        for file in (OUTPUT / f"{name}-{target.name}.zip", OUTPUT / f"{name}-{target.name}.txt"):
            file.unlink(missing_ok=True)
    # MSBuild のノードを使い回させない（残ったノードが出力の管を持ったままになり、呼んだ側が終わらない。Godot の書き出しの dotnet publish の
    # ノードで、Godot の console 版が終わらなかった: 2026-12-04）。
    env = {**os.environ, "PYTHONIOENCODING": "utf-8", "MSBUILDDISABLENODEREUSE": "1"}

    run("生成", [sys.executable, HERE / "diagnose.py"], cwd=ROOT, env=env)
    licenses = build / "licenses"
    licenses.mkdir()
    run("Godot のライセンスの表記", [godot, "--headless", "--script", HERE / "release_licenses.gd", "--", licenses], cwd=build, env=env)
    for target in TARGETS:
        release(target, name, godot, dotnet, rcodesign, licenses, env)


if __name__ == "__main__":
    main()
