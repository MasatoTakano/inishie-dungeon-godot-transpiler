"""原作をfresh解析・生成し、追跡生成物（Generated/MTrandom.g.cs）を上書きせずバイト比較する。

入力の差分の一覧（Godot での起動の設計 2026-12-01 §5。既定は source-fixes.txt）のうち、生成元のファイルの差分を、解析の前の写し（Temp）へ
当てる（入力は変えない。今の一覧に MTrandom の差分は無い）。一覧の形の誤り・当てる文が無いときは、解析の前に入力の誤りで止まる（終了1）。
"""

import argparse
import hashlib
import os
import subprocess
import sys
import tempfile
from pathlib import Path

import source_fixes
from frontend.frontend import DEFAULT_CACHE

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]

# 追跡生成物の正本: (原作ファイルの組, 生成物)。組ごとに、生成器の generate-set を 1 回呼ぶ（宣言表と生成物ヘッダの
# 入力集合指紋は、組の入力の全体で決まる）。宣言のない裸の名前の一覧（--script-globals）は渡さない（MTrandom に該当の名前は無い）。
# 追跡するのは、ゲーム本体のテスト（Mt19937MapRandomOriginalParityTests）が使う MTrandom だけ（設計 2026-11-30 §4.1）。
TARGETS = [
    (["MTrandom.as"], ["MTrandom.g.cs"]),
]


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="追跡生成物のfresh再生成一致check（上書きなし）")
    parser.add_argument("command", choices=["check"])
    parser.add_argument("--source-dir", type=Path, default=ROOT / "ffdec_export/script/scripts")
    parser.add_argument("--expected-dir", type=Path, default=HERE / "Generated")
    parser.add_argument("--cache", type=Path, default=DEFAULT_CACHE)
    parser.add_argument("--source-fixes", type=Path, default=HERE / "source-fixes.txt", help="入力の差分の一覧（生成元のファイルの差分だけを当てる）")
    args = parser.parse_args()
    sources, expected, cache = args.source_dir.resolve(), args.expected_dir.resolve(), args.cache.resolve()
    fixes = args.source_fixes.resolve()
    if not fixes.is_file():
        print(f"入力の差分の一覧が存在しません: {fixes}", file=sys.stderr)
        return 2

    try:
        # 比較対象の欠落と、生成元の登録がない生成物を先に検出する（どちらも新規作成・削除しない）。
        registered = [name for _, outputs in TARGETS for name in outputs]
        missing = [expected / name for name in registered if not (expected / name).is_file()]
        unregistered = sorted(path for path in expected.glob("*.g.cs") if path.name not in registered)
        for path in missing:
            print(f"比較対象が存在しません: {path}", file=sys.stderr)
        for path in unregistered:
            print(f"生成元の登録がない生成物です: {path}", file=sys.stderr)
        if missing or unregistered:
            return 1
        cache.mkdir(parents=True, exist_ok=True)
        mismatched = False
        with tempfile.TemporaryDirectory(prefix="regenerate-", dir=cache) as directory:
            output = Path(directory) / "generated"
            output.mkdir()
            environment = {**os.environ, "PYTHONIOENCODING": "utf-8", "PYTHONDONTWRITEBYTECODE": "1"}
            for index, (names, outputs) in enumerate(TARGETS):
                # 生成元のファイルを写し、その差分を当てる（解析の前）。
                copy = Path(directory) / f"source{index}"
                try:
                    source_fixes.apply_list(sources, names, fixes, copy, only_names=True)
                except source_fixes.SourceFixError as error:
                    print(error, file=sys.stderr)
                    return 1
                asts = []
                for name in names:
                    ast = Path(directory) / (name + ".json")
                    result = subprocess.run(
                        [sys.executable, str(HERE / "frontend/frontend.py"), "parse", str(copy / name),
                         "--output", str(ast), "--cache", str(cache)],
                        cwd=ROOT, env=environment,
                    )
                    if result.returncode != 0:
                        print(f"構文解析に失敗しました（終了コード{result.returncode}）。", file=sys.stderr)
                        return 1
                    asts.append(ast)
                result = subprocess.run(
                    ["dotnet", "run", "--project", str(HERE / "As3Transpiler.csproj"), "--",
                     "generate-set", "--output-dir", str(output), *map(str, asts)],
                    cwd=ROOT, env=environment,
                )
                if result.returncode != 0:
                    print(f"C#生成に失敗しました（終了コード{result.returncode}）。", file=sys.stderr)
                    return 1
                for name in outputs:
                    actual_bytes, expected_bytes = (output / name).read_bytes(), (expected / name).read_bytes()
                    actual_hash = hashlib.sha256(actual_bytes).hexdigest()
                    if actual_bytes != expected_bytes:
                        print(f"再生成不一致: {expected / name}", file=sys.stderr)
                        print(f"追跡側 SHA256: {hashlib.sha256(expected_bytes).hexdigest()}", file=sys.stderr)
                        print(f"再生成側 SHA256: {actual_hash}", file=sys.stderr)
                        mismatched = True
                    else:
                        print(f"再生成一致: {expected / name}（{len(actual_bytes)}バイト、SHA256: {actual_hash}）")
        if mismatched:
            print("比較対象は上書きしていません。", file=sys.stderr)
            return 1
        return 0
    except OSError as error:
        print(f"再生成checkの入出力・起動失敗: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
