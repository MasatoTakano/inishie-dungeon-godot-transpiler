"""配布の zip を作る（plan「配布物」§1.1・§1.5。開発の側の道具）。順に、Godot の export テンプレートを確かめ（無ければ入れ方を出して止まる）→
生成（diagnose.py）→ 抽出の道具の publish（extract.exe。自己完結の単一ファイル）→ GodotHost の書き出し（InishieDungeon.exe と
data_As3Transpiler.GodotHost_windows_x86_64/。export_presets.cfg）→ data/*.xml・README.txt（原本は release-README.txt）・licenses/
（Godot は release_licenses.gd、.NET は dotnet の LICENSE.txt・ThirdPartyNotices.txt）を足して zip にする。どこかで失敗したら止まる（終了 1）。

出力はリポジトリのルートの release/（追跡しない）: inishie-dungeon-<日付>.zip（中はフォルダ inishie-dungeon-<日付>/）と、zip の中身の一覧
inishie-dungeon-<日付>.txt（大きさと名前）。作業の場所は release/build/ と release/inishie-dungeon-<日付>/（実行のたびに作り直す）。zip の
中身に原作の素材（original_material）があれば、zip を消して止まる。

    py tools/As3Transpiler/release.py [--godot <Godot 4.6.3 .NET 版のエディターの実行ファイル>]
"""

import argparse
import datetime
import os
import re
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUTPUT = ROOT / "release"
GODOT_TEMPLATES = Path(os.environ.get("APPDATA", "")) / "Godot/export_templates/4.6.3.stable.mono"
PRESET = "Windows Desktop"
EXE = "InishieDungeon.exe"
DATA = "data_As3Transpiler.GodotHost_windows_x86_64"   # C# の publish の出力（project.godot の dotnet/project/assembly_name）

# 原作の素材（配布物に入れない。plan §1.5・AGENTS.md「原作の素材」）: 拡張子、置き場（項目のパスのどこかの名前）、ファイルの名前の頭（BGM の
# audiostock_・SE の Snd<数字>）。大文字と小文字は区別しない。
ORIGINAL_SUFFIXES = {".swf", ".as", ".png", ".wav", ".mp3", ".flv"}
ORIGINAL_DIRECTORIES = {"assets", "bgm", "ffdec_export", "audio"}
ORIGINAL_NAME = re.compile(r"audiostock_|snd\d", re.IGNORECASE)


def original_material(names):
    """zip の項目の名前（/ 区切り。ディレクトリは / で終わる）のうち、原作の素材に当たる物を元の順で返す。"""
    found = []
    for name in names:
        parts = [part.lower() for part in name.split("/") if part]
        if Path(parts[-1]).suffix in ORIGINAL_SUFFIXES or ORIGINAL_DIRECTORIES & set(parts) or ORIGINAL_NAME.match(parts[-1]):
            found.append(name)
    return found


def fail(message):
    print(f"[止] {message}", flush=True)
    sys.exit(1)


def run(step, command, **options):
    command = [str(part) for part in command]
    print(f"[{step}] {subprocess.list2cmdline(command)}", flush=True)
    code = subprocess.run(command, **options).returncode
    if code != 0:
        fail(f"{step}が失敗しました（終了コード {code}）。")


def main():
    parser = argparse.ArgumentParser(description="配布の zip を作る（release/inishie-dungeon-<日付>.zip）。")
    parser.add_argument("--godot", help="Godot 4.6.3 .NET 版のエディターの実行ファイル（既定は PATH の godot。godot.cmd でもよい）")
    args = parser.parse_args()

    if not (GODOT_TEMPLATES / "windows_release_x86_64.exe").is_file():
        fail(f"Godot 4.6.3 .NET 版の export テンプレートがありません: {GODOT_TEMPLATES}\n"
             "Godot のエディターの「エディター → エクスポートテンプレートを管理」で 4.6.3.stable.mono をダウンロードしてインストールするか、"
             "Godot の公式の配布の Godot_v4.6.3-stable_mono_export_templates.tpz を同じ画面の「ファイルからインストール」で入れてください。")
    # subprocess は PATHEXT を見ないので、godot.cmd は shutil.which で探してフルパスで呼ぶ。
    godot = args.godot or shutil.which("godot")
    if godot is None:
        fail("Godot が見つかりません。--godot で Godot 4.6.3 .NET 版のエディターの実行ファイルを指定してください。")
    dotnet = shutil.which("dotnet")
    if dotnet is None:
        fail("dotnet が見つかりません（.NET SDK を入れてください）。")

    name = "inishie-dungeon-" + datetime.date.today().strftime("%Y%m%d")
    build, stage = OUTPUT / "build", OUTPUT / name
    archive, listing = OUTPUT / f"{name}.zip", OUTPUT / f"{name}.txt"
    for directory in (build, stage):
        if directory.exists():
            shutil.rmtree(directory)
        directory.mkdir(parents=True)
    for file in (archive, listing):
        file.unlink(missing_ok=True)
    # MSBuild のノードを使い回させない（残ったノードが出力の管を持ったままになり、呼んだ側が終わらない。Godot の書き出しの dotnet publish の
    # ノードで、Godot の console 版が終わらなかった: 2026-12-04）。
    env = {**os.environ, "PYTHONIOENCODING": "utf-8", "MSBUILDDISABLENODEREUSE": "1"}

    run("生成", [sys.executable, HERE / "diagnose.py"], cwd=ROOT, env=env)
    run("抽出の道具の publish", [dotnet, "publish", HERE / "Extract", "-c", "Release", "-r", "win-x64", "--self-contained",
                                "-p:PublishSingleFile=true", "-p:PublishTrimmed=true", "-o", build / "extract"], cwd=ROOT, env=env)
    shutil.copy2(build / "extract/extract.exe", stage / "extract.exe")
    # Godot は書き出しの前に import を済ませ、C# を dotnet publish（自己完結）でビルドする。C# を書き出せなくても（sln が無いときほか）警告の
    # 扱いで終了 0 になるので、出力に exe と GodotHost の DLL と .NET のランタイムがあることを確かめる。
    run("GodotHost の書き出し", [godot, "--headless", "--path", HERE / "GodotHost", "--export-release", PRESET, stage / EXE], cwd=ROOT, env=env)
    for output in (EXE, *(f"{DATA}/{file}" for file in ("As3Transpiler.GodotHost.dll", "hostfxr.dll", "coreclr.dll"))):
        if not (stage / output).is_file():
            fail(f"書き出しの出力がありません: {stage / output}（Godot のログの ERROR を見てください）")

    (stage / "data").mkdir()
    for xml in sorted((ROOT / "data").glob("*.xml")):
        shutil.copy2(xml, stage / "data" / xml.name)
    shutil.copy2(HERE / "release-README.txt", stage / "README.txt")
    licenses = stage / "licenses"
    licenses.mkdir()
    run("Godot のライセンスの表記", [godot, "--headless", "--script", HERE / "release_licenses.gd", "--", licenses], cwd=build, env=env)
    for file in ("Godot-LICENSE.txt", "Godot-COPYRIGHT.txt"):
        if not (licenses / file).is_file():
            fail(f"Godot のライセンスの表記を書けませんでした: {licenses / file}")
    for file in ("LICENSE.txt", "ThirdPartyNotices.txt"):
        shutil.copy2(Path(dotnet).resolve().parent / file, licenses / f"dotnet-{file}")

    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as package:
        for path in sorted(stage.rglob("*")):
            package.write(path, path.relative_to(OUTPUT).as_posix())
    with zipfile.ZipFile(archive) as package:
        entries = package.infolist()
    listing.write_text("".join(f"{entry.file_size:>12} {entry.filename}\n" for entry in entries), encoding="utf-8")
    found = original_material([entry.filename for entry in entries])
    if found:
        archive.unlink()
        fail("zip に原作の素材があります（zip を消しました）:\n" + "\n".join(found))
    print(f"[完了] {archive}（{archive.stat().st_size:,} バイト・項目 {len(entries)} 個・原作の素材なし）。中身の一覧 {listing}")


if __name__ == "__main__":
    main()
