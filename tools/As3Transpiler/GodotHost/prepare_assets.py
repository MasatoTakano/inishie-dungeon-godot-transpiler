"""GodotHost の資産を原本から配置する（Godot での起動の設計 §6・plan 2026-12-01-as3-transpiler-godot-launch の Task 7）。

配置先（既定 tools/As3Transpiler/GodotHost/assets。git で追跡しない）の形は、Host の FileAssets が読む形:
  images/<ID>_<クラス名>.png … ffdec_export/assets/images の PNG の全部（FFDec の書き出しのまま。非乗算は FileAssets が格納値へ戻す）
  sounds/Snd<N>.wav|.mp3     … audio/se の SE（Snd0〜Snd175。AGENTS.md「SE音声アセットの再生成」で直した WAV と MP3）
配置先には .gdignore を置き、Godot の import（画像の圧縮・α の乗算、音の変換）を通さない。GodotHost は import を通さずに読む。
images/・sounds/ は写す前に空にする（前の実行の写しを残さない）。
BGM（bgm/audiostock_*.mp3。追跡している）と BGM0（FFDec は .flv に書き出す。GodotHost は鳴らさない）は写さない。

SE の原本（audio/se は git で追跡しない）は、この worktree の audio/se に全部があればそれを、無ければ main の作業ツリーの audio/se を使う
（--se-source で指定もできる）。どれにも全部が無ければ、AGENTS.md の再生成の 2 段階を示して失敗し、何も配置しない（別の音・無音で成功に
しない）。
"""

import argparse
import hashlib
import shutil
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
IMAGES = ROOT / "ffdec_export/assets/images"
SOUND_COUNT = 176   # 原作の SE のクラス Snd0〜Snd175（SWF の DefineSound 177 のうち BGM0 のほか。設計 §2）
SOUND_SUFFIXES = (".wav", ".mp3")
REGENERATE_SOUND = [
    "pwsh tools/RenameSoundAssets.ps1",
    "py tools/FixSoundAssetFormat.py",
]


def sound_files(directory):
    """directory の Snd0〜Snd175（それぞれ .wav か .mp3 の 1 つ）。欠けがあれば (None, 欠けた名前の一覧)。"""
    found, missing = [], []
    for number in range(SOUND_COUNT):
        candidates = [directory / f"Snd{number}{suffix}" for suffix in SOUND_SUFFIXES]
        present = [path for path in candidates if path.is_file()]
        if len(present) == 1:
            found.append(present[0])
        else:
            missing.append(f"Snd{number}" + ("（.wav と .mp3 の両方）" if present else ""))
    return (found, []) if not missing else (None, missing)


def main_worktree(repository):
    """git の共通のディレクトリ（.git）の親 = main の作業ツリー。git が無い・失敗したときは None。"""
    try:
        result = subprocess.run(["git", "-C", str(repository), "rev-parse", "--path-format=absolute", "--git-common-dir"],
                                capture_output=True, encoding="utf-8", check=True)
    except (OSError, subprocess.CalledProcessError):
        return None
    return Path(result.stdout.strip()).parent


def choose_se_source(candidates):
    """候補（順に）のうち、Snd0〜Snd175 が全部ある最初のディレクトリと、そのファイルの一覧。無ければ (None, None)。"""
    for directory in candidates:
        files, _ = sound_files(directory)
        if files is not None:
            return directory, files
    return None, None


def place(sources, destination):
    """destination を空にしてから sources を写し、(件数, 写した名前と SHA256 の一覧の SHA256) を返す。

    前の実行の写しを残さない（ある番号の SE が wav と mp3 の間で替わると両方が残り、Host の FileAssets が列挙の後の方を取る）。"""
    if destination.exists():
        shutil.rmtree(destination)
    destination.mkdir(parents=True)
    manifest = hashlib.sha256()
    for source in sources:
        data = source.read_bytes()
        (destination / source.name).write_bytes(data)
        manifest.update(f"{source.name} {hashlib.sha256(data).hexdigest()}\n".encode("utf-8"))
    return len(sources), manifest.hexdigest()


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="GodotHost の資産を原本から配置する")
    parser.add_argument("--images-source", type=Path, default=IMAGES, help="画像の原本（既定: ffdec_export/assets/images）")
    parser.add_argument("--se-source", type=Path, help="SE の原本のディレクトリ（既定: この worktree の audio/se、無ければ main の作業ツリーの audio/se）")
    parser.add_argument("--dest", type=Path, default=HERE / "assets", help="配置先（既定: GodotHost/assets）")
    args = parser.parse_args()

    if args.se_source is not None:
        candidates = [args.se_source.resolve()]
    else:
        candidates = [ROOT / "audio/se"]
        main_tree = main_worktree(ROOT)
        if main_tree is not None and main_tree.resolve() != ROOT.resolve():
            candidates.append(main_tree / "audio/se")
    se_source, sounds = choose_se_source(candidates)
    if se_source is None:
        for directory in candidates:
            _, missing = sound_files(directory)
            shown = "・".join(missing[:5]) + (f" ほか {len(missing) - 5} 個" if len(missing) > 5 else "")
            print(f"SE の原本が足りません: {directory}（無い: {shown}）", file=sys.stderr)
        print("audio/se/*.wav・*.mp3 は git 管理外です。リポジトリのルートで次の 2 段階を実行してから再実行してください"
              "（AGENTS.md「SE音声アセットの再生成」）:", file=sys.stderr)
        for command in REGENERATE_SOUND:
            print(f"  {command}", file=sys.stderr)
        return 1
    images = sorted(args.images_source.resolve().glob("*.png"))
    if not images:
        print(f"画像の原本がありません: {args.images_source.resolve()}", file=sys.stderr)
        return 1

    destination = args.dest.resolve()
    destination.mkdir(parents=True, exist_ok=True)
    (destination / ".gdignore").touch()
    count, digest = place(images, destination / "images")
    print(f"画像 {count} 枚: {args.images_source.resolve()} → {destination / 'images'}（名前と SHA256 の一覧の SHA256 {digest}）")
    count, digest = place(sounds, destination / "sounds")
    print(f"SE {count} 個: {se_source} → {destination / 'sounds'}（名前と SHA256 の一覧の SHA256 {digest}）")
    print("次に Godot の import を実行してください: godot --headless --path tools/As3Transpiler/GodotHost --import")
    return 0


if __name__ == "__main__":
    sys.exit(main())
