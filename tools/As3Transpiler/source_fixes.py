"""入力の差分の一覧（source-fixes.txt。Godot での起動の設計 2026-12-01 §5）を読み、frontend で解析する前の AS3 の写しへ当てる。

入力（ffdec_export）は変えない。diagnose.py は入力の全部の写しへ、regenerate.py は生成元のファイルの写しへ当てる。全数一覧
（tools/As3Inventory）は当てない（手書き版と FFDec の文を比べる道具なので）。

一覧の形（1 件 = 見出し・根拠・FFDec の文・直した文。行頭〔空白の後〕が # の行と空行は読まない）:

    <種類> <ファイル>:<行>
    根拠: <文>
    - <FFDec の文>      … <行> から続く入力の行（前後の空白を除いて一致すること）。1 行以上
    + <直した文>        … - と同じ数の行

- 種類は fix（FFDec の文が原作 SWF の命令と違う所。直した文は命令の意味。根拠は p-code の命令）か intent（ユーザーが決めた意図差分。
  根拠はユーザーの決定）。ファイルは入力ルートからの相対パス（/ 区切り）、行は FFDec の文の最初の行（1 から）。
- 直した文の行の数は FFDec の文と同じにする（行番号をずらさない。生成物の #line と診断の位置が入力の行を指したままになる）。当てた行は、
  入力の行の字下げと行末（CRLF か LF）を保つ（行末の空白は落とす）。差分の無いファイルはバイトのまま写す。

入力の誤り（SourceFixError。全体を失敗にし、写しを残さない）: 形の誤り、同じファイルの行の重なり（同じ行の重複）、直した文が FFDec の文と
同じ、一覧のファイルが入力に無い、当てる文が入力に無い（文が違う・行が入力の外。FFDec の出力が変わった）、UTF-8 で読めない一覧・当てる入力。
文言は「一覧の名前:行: …」で、行は差分の全体の誤り（数・重なり・入力と合わない）では見出しの行、1 行の形の誤りではその行。

CLI: py source_fixes.py apply --fixes <一覧> --source-dir <入力> --output <写しの置き場> [<ファイル> ...]
     ファイルを渡すとそのファイルだけを写し、そのファイルの差分だけを当てる（regenerate.py と同じ）。渡さないと入力の全部の *.as。
     終了コードは成功 0、入力の誤り・入出力の失敗 1、引数の誤り（一覧・入力ディレクトリが無い・入力に無いファイル）2。
"""

import argparse
import shutil
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path, PurePosixPath

KINDS = ("fix", "intent")
BASIS = "根拠:"


class SourceFixError(Exception):
    """入力の差分の一覧の誤り（形・重複・入力と合わない）。"""


@dataclass(frozen=True)
class SourceFix:
    kind: str
    source: str            # 入力ルートからの相対パス（/ 区切り）
    line: int              # FFDec の文の最初の行（1 から）
    before: tuple          # FFDec の文（前後の空白を除いた行）
    after: tuple           # 直した文（同じ数の行）
    basis: str
    listing: str           # 一覧のファイルの名前（誤りの位置）
    origin: int            # 一覧の見出しの行（誤りの位置）

    @property
    def last(self):
        return self.line + len(self.before) - 1


def _error(listing, number, message):
    return SourceFixError(f"{listing}:{number}: {message}（入力の差分の一覧の誤り）")


def _header(listing, number, text):
    words = text.split()
    target = words[1].rsplit(":", 1) if len(words) == 2 else []
    # 行は ASCII の数字だけ（str.isdigit は上付き・全角の数字も受け、int() が誤りか別の数にする）。
    line = target[1] if len(target) == 2 else ""
    if len(words) != 2 or words[0] not in KINDS or not (line.isascii() and line.isdigit()) or int(line) < 1 or not target[0]:
        raise _error(listing, number, f"見出しは「種類 ファイル:行」です（種類は {' か '.join(KINDS)}、行は 1 から）: {text}")
    source = PurePosixPath(target[0])
    if source.is_absolute() or "\\" in target[0] or ".." in source.parts or source.as_posix() != target[0]:
        raise _error(listing, number, f"ファイルは入力ルートからの相対パス（/ 区切り）です: {target[0]}")
    return words[0], target[0], int(target[1])


def _statement(listing, number, raw):
    text = raw[1:].strip()
    if not text:
        raise _error(listing, number, "文が空です")
    return text


def load(path):
    """一覧を読む（形と、同じファイルの行の重なりを確かめる）。入力とは照合しない（apply が照合する）。"""
    path = Path(path)
    listing = path.name
    fixes, current = [], None

    def finish():
        if current is None:
            return
        header, basis, before, after = current
        if basis is None:
            raise _error(listing, header[3], "根拠がありません")
        if not before:
            raise _error(listing, header[3], "FFDec の文（- の行）がありません")
        if not after:
            raise _error(listing, header[3], "直した文（+ の行）がありません")
        if len(after) != len(before):
            raise _error(listing, header[3], f"直した文（+ の行）の数が FFDec の文（- の行）の数と違います: {len(before)} と {len(after)}")
        if before == after:
            raise _error(listing, header[3], "直した文が FFDec の文と同じです")
        fixes.append(SourceFix(header[0], header[1], header[2], tuple(before), tuple(after), basis, listing, header[3]))

    try:
        text_lines = path.read_bytes().decode("utf-8").splitlines()
    except UnicodeDecodeError as error:
        raise SourceFixError(f"{listing}: UTF-8 で読めません（{error.start} バイト目。入力の差分の一覧の誤り）") from error
    for number, raw in enumerate(text_lines, 1):
        text = raw.strip()
        if not text or text.startswith("#"):
            continue
        if not (text.startswith(BASIS) or text.startswith("-") or text.startswith("+")):
            # 根拠・FFDec の文・直した文の行でなければ、次の差分の見出し。
            finish()
            current = [(*_header(listing, number, text), number), None, [], []]
        elif current is None:
            raise _error(listing, number, f"読めない行です（見出しの前）: {text}")
        elif current[1] is None:
            if not text.startswith(BASIS):
                raise _error(listing, number, f"見出しの次は「{BASIS} 」の行です: {text}")
            current[1] = text[len(BASIS):].strip()
            if not current[1]:
                raise _error(listing, number, "根拠が空です")
        elif text == "-" or text.startswith("- "):
            if current[3]:
                raise _error(listing, number, f"直した文（+ の行）の後に FFDec の文（- の行）があります: {text}")
            current[2].append(_statement(listing, number, text))
        elif text == "+" or text.startswith("+ "):
            if not current[2]:
                raise _error(listing, number, f"FFDec の文（- の行）の前に直した文（+ の行）があります: {text}")
            current[3].append(_statement(listing, number, text))
        else:
            raise _error(listing, number, f"読めない行です: {text}")
    finish()

    for i, fix in enumerate(fixes):
        for other in fixes[:i]:
            if other.source == fix.source and other.line <= fix.last and fix.line <= other.last:
                raise _error(listing, fix.origin, f"同じ行の差分が重なっています: {fix.source}:{max(fix.line, other.line)}（一覧の {other.origin} 行目の差分と）")
    return fixes


def input_files(root):
    """入力の *.as（入力ルートからの相対パス。/ 区切りの序数順。frontend の survey と同じ集め方）。"""
    root = Path(root)
    return sorted(path.relative_to(root).as_posix() for path in root.rglob("*.as") if path.is_file())


def select(fixes, names):
    """names のファイルの差分だけ（一覧の順）。"""
    names = set(names)
    return [fix for fix in fixes if fix.source in names]


def _patched(root, fixes, name):
    """name の入力に、そのファイルの差分を当てたバイト列。"""
    data = (Path(root) / name).read_bytes()
    try:
        lines = data.decode("utf-8").split("\n")
    except UnicodeDecodeError as error:
        raise _error(fixes[0].listing, fixes[0].origin, f"当てる文の入力を UTF-8 で読めません: {name}（{error.start} バイト目）") from error
    count = len(lines) - 1 if lines[-1] == "" else len(lines)
    for fix in fixes:
        for offset, (before, after) in enumerate(zip(fix.before, fix.after)):
            number = fix.line + offset
            if number > count:
                raise _error(fix.listing, fix.origin, f"当てる文が入力にありません: {fix.source}:{number} は入力の外です（{count} 行）")
            line = lines[number - 1]
            if line.strip() != before:
                raise _error(fix.listing, fix.origin, f"当てる文が入力にありません: {fix.source}:{number} は「{line.strip()}」です（一覧は「{before}」）")
            indent = line[:len(line) - len(line.lstrip(" \t"))]
            lines[number - 1] = indent + after + ("\r" if line.endswith("\r") else "")
    return "\n".join(lines).encode("utf-8")


def apply(root, names, fixes, destination):
    """入力（root）の names を destination へ写し、差分を当てる。差分のファイルが names に無い・当てる文が無いときは SourceFixError で、
    destination を作らない（全部を一時の置き場で作ってから移す）。"""
    root, destination = Path(root), Path(destination)
    names = list(names)
    known = set(names)
    by_file = {}
    for fix in fixes:
        if fix.source not in known:
            raise _error(fix.listing, fix.origin, f"一覧のファイルが、入力にありません: {fix.source}")
        by_file.setdefault(fix.source, []).append(fix)
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=destination.name + "-", dir=destination.parent) as directory:
        work = Path(directory) / "copy"
        for name in names:
            target = work / name
            target.parent.mkdir(parents=True, exist_ok=True)
            if name in by_file:
                target.write_bytes(_patched(root, by_file[name], name))
            else:
                shutil.copyfile(root / name, target)
        work.rename(destination)


def apply_list(root, names, fixes_path, destination, only_names=False):
    """一覧（fixes_path）を読んで当てる。only_names なら names のファイルの差分だけを当てる（regenerate.py）。当てた差分の一覧を返す。"""
    fixes = load(fixes_path)
    if only_names:
        fixes = select(fixes, names)
    apply(root, names, fixes, destination)
    return fixes


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="入力の差分の一覧を、解析の前の AS3 の写しへ当てる")
    parser.add_argument("command", choices=["apply"])
    parser.add_argument("--fixes", type=Path, required=True, help="入力の差分の一覧")
    parser.add_argument("--source-dir", type=Path, required=True, help="入力ルート（変えない）")
    parser.add_argument("--output", type=Path, required=True, help="写しの置き場（無いこと）")
    parser.add_argument("files", nargs="*", help="写すファイル（入力ルートからの相対パス。省くと入力の全部の *.as）")
    args = parser.parse_args()
    root, fixes, output = args.source_dir.resolve(), args.fixes.resolve(), args.output.resolve()
    if not fixes.is_file():
        print(f"入力の差分の一覧が存在しません: {fixes}", file=sys.stderr)
        return 2
    if not root.is_dir():
        print(f"入力ディレクトリが存在しません: {root}", file=sys.stderr)
        return 2
    names = [PurePosixPath(name.replace("\\", "/")).as_posix() for name in args.files] or input_files(root)
    missing = [name for name in names if not (root / name).is_file()]
    if missing:
        print(f"入力にないファイルです: {'・'.join(missing)}", file=sys.stderr)
        return 2
    try:
        if output.exists():
            raise OSError(f"写しの置き場が既にあります: {output}")
        applied = apply_list(root, names, fixes, output, only_names=bool(args.files))
    except (SourceFixError, OSError) as error:
        print(error, file=sys.stderr)
        return 1
    print(f"差分を当てた写し: {len(names)} ファイル（当てた差分 {len(applied)} 件）: {output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
