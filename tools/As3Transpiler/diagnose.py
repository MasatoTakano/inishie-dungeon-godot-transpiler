"""全ソース一括診断（設計 2026-11-30 §4.8）: 原作の全ソースを fresh に解析し、生成器の diagnose で全ファイルの全診断を集め、全ファイルの
生成物を GeneratedAll/ へ出して Runtime と一緒に1回ビルドし、機械可読の結果（Temp）と進捗表 docs/coverage/As3Transpiler.md を作る。

宣言のない裸の名前の確認済みの一覧（設計 §4.7。既定は script-globals.txt。原作の全ソースと対）を、生成器の diagnose へ渡す。一覧が入力と
合わない（入力に無いファイル・使われない名前）ときは、生成器が入力の誤りで失敗する（終了1）。

入力の差分の一覧（Godot での起動の設計 2026-12-01 §5。既定は source-fixes.txt。原作の全ソースと対）を、解析の前に入力の全部の写し（Temp）へ
当て、その写しを解析する（入力は変えない）。一覧が入力と合わない（入力に無いファイル・当てる文が無い）・形の誤りは、解析の前に入力の誤りで
止まる（終了1）。原文マニフェストは差分を当てた写しのもの。

進捗表と結果は同じ入力・同じ版から同じ内容になる（日付・時間・メモリは入れず、時間とメモリは標準出力にだけ出す）。終了コードは成功0、
入出力の失敗（構文解析・生成器・ビルドの失敗を含む）1、引数の誤り（存在しない・AS3 のない入力ディレクトリ、存在しない一覧を含む）2。出力先のディレクトリは
解析の前に確かめ、失敗したときは進捗表も結果も書かない（両方を作り終えてから結果 → 進捗表の順に書くので、残るのはその間の書込みの失敗
だけ。生成物の置き場は、生成器の診断まで進んだ時点で書き換わる）。集計の定義と限界は進捗表の「定義」「限界」。
"""

import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
import time
from collections import Counter, defaultdict
from pathlib import Path

import source_fixes
from frontend.frontend import DEFAULT_CACHE

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
# 指紋を取るソースのプロジェクト（生成器・Runtime は csproj と、それがコンパイルする *.cs）と、集計のソース。
GENERATOR_PROJECT = HERE / "As3Transpiler.csproj"
RUNTIME_PROJECT = HERE / "Runtime/As3Transpiler.Runtime.csproj"
# 全ファイルの生成物の置き場（*.g.cs は git で追跡しない。csproj だけ追跡する。設計 §4.1）。
GENERATED_ALL = HERE / "GeneratedAll"
GENERATED_PROJECT = GENERATED_ALL / "As3Transpiler.GeneratedAll.csproj"
AGGREGATION = [HERE / "diagnose.py", HERE / "source_fixes.py", GENERATED_PROJECT]
# 宣言のない裸の名前の確認済みの一覧（設計 §4.7）。原作の全ソース（既定の入力）と対。
SCRIPT_GLOBALS = HERE / "script-globals.txt"
# 入力の差分の一覧（Godot での起動の設計 §5）。原作の全ソース（既定の入力）と対。
SOURCE_FIXES = HERE / "source-fixes.txt"
# 追跡する csproj の中の Runtime への参照（既定でない置き場へ写すときに絶対パスへ置き換える）。
RUNTIME_REFERENCE = "../Runtime/As3Transpiler.Runtime.csproj"
# コンパイル閉包の外の生成物の一覧（csproj が読んでビルドから外す。`;` 区切り）。
OUTSIDE_CLOSURE = "outside-closure.txt"

COMPILE = "Compile.Error"
TOP_DETAILS = 50
TOP_MESSAGES = 30
# 大分類の表示名（設計 §4.8「診断コードの一覧」の大分類の列と同じ）。
CATEGORY_NAMES = {"Input": "入力の誤り", "Declaration": "宣言", "LanguageRule": "言語規則", "ExternalApi": "外部 API"}
# 分類（生成器の FileResult.Classification）と表示名。進捗の対象（生成してコンパイルするもの。設計 §4.7）は Flex 以外。
CLASSIFICATIONS = [("Logic", "Logic"), ("Asset", "資産（Asset）"), ("Deferred", "AccessClass（Deferred）"), ("Flex", "Flex（`mx/`。対象外）")]
TARGETS = ("Logic", "Asset", "Deferred")

# MSBuild の正準形式のエラー（位置あり）。ファイルログの行頭のノードの印（`1:7>`）と、末尾の [プロジェクト] は除く。
ERROR = re.compile(r"^(?:\d+(?::\d+)?>)?(?P<path>.+?)\((?P<line>\d+),(?P<column>\d+)\): error (?P<id>\w+): (?P<message>.*?)(?: \[[^\]]*\])?$")
# エラーの文言の中の引用（'名前'）。文言ごとの集計では、名前の違いをまとめるために `'…'` へ置き換える。
QUOTED = re.compile(r"'[^']*'")


class Failure(Exception):
    """一連の処理の失敗（入出力・構文解析・生成器・ビルド）。終了1。"""


class BuildFailure(Failure):
    """ビルドの失敗のうち、生成物（原文）の診断として記録できないもの。"""


def text_sha256(path):
    """CRLF だけを LF にしたテキストの SHA256（frontend の sourceTextSha256 と同じ定義。単独の CR は変えない）。"""
    return hashlib.sha256(path.read_bytes().replace(b"\r\n", b"\n")).hexdigest()


def source_fingerprint(base, paths):
    """ファイルの組の指紋: 「base からの相対パス（`/` 区切り）TAB テキストSHA256 LF」を序数順に連ねた UTF-8 の SHA256（入力の順に依らない）。"""
    lines = sorted(f"{path.relative_to(base).as_posix()}\t{text_sha256(path)}\n" for path in paths)
    return hashlib.sha256("".join(lines).encode("utf-8")).hexdigest()


def excluded_directories(project):
    """csproj の既定の glob が除くディレクトリ（プロジェクトの直下）: DefaultItemExcludes の `名前/**` と、SDK の既定の bin・obj。"""
    found = re.search(r"<DefaultItemExcludes>(.*?)</DefaultItemExcludes>", project.read_text(encoding="utf-8"), re.DOTALL)
    items = found[1].split(";") if found else []
    return [item.strip()[:-3] for item in items if item.strip().endswith("/**") and not item.strip().startswith("$(")] + ["bin", "obj"]


def project_sources(project):
    """csproj が既定の glob（`**/*.cs`）でコンパイルするソース: 除くディレクトリと、SDK の既定で除く `.` で始まるディレクトリの下を除く。"""
    excluded = set(excluded_directories(project))
    sources = []
    for path in project.parent.rglob("*.cs"):
        parts = path.relative_to(project.parent).parts
        if parts[0] not in excluded and not any(part.startswith(".") for part in parts[:-1]):
            sources.append(path)
    return sorted(sources)


def generator_sources():
    """生成器の csproj がコンパイルするソース（指紋の対象。csproj 自身は含めない）。"""
    return project_sources(GENERATOR_PROJECT)


def fingerprints(survey, script_globals, fixes_path):
    return {
        "sourceManifestSha256": survey["sourceManifestSha256"],
        "sourceFileCount": survey["fileCount"],
        "sourceLineCount": survey["lineCount"],
        "frontendBridgeSha256": survey["bridgeSha256"],
        "frontendDependenciesSha256": survey["dependenciesManifestSha256"],
        "frontendDriverSha256": survey["driverSha256"],
        "generatorSourceSha256": source_fingerprint(HERE, [GENERATOR_PROJECT, *generator_sources()]),
        "runtimeSourceSha256": source_fingerprint(HERE, [RUNTIME_PROJECT, *project_sources(RUNTIME_PROJECT)]),
        "aggregationSourceSha256": source_fingerprint(HERE, AGGREGATION),
        "scriptGlobalsSha256": text_sha256(script_globals),
        "sourceFixesSha256": text_sha256(fixes_path),
    }


def shrink(files, members):
    """members から、参照先に members の外のファイルを持つものを外すことを、外れるものがなくなるまで繰り返す（推移的）。"""
    members = set(members)
    while True:
        dropped = {f["source"] for f in files if f["source"] in members and any(r not in members for r in f["references"])}
        if not dropped:
            return members
        members -= dropped


def closure(files):
    """コンパイル閉包: 生成成立（生成物がある）で、生成物が参照する入力クラスのファイルがすべて閉包に入るもの（推移的）。"""
    return shrink(files, {f["source"] for f in files if f["generated"] is not None})


def merge(files, members, errors):
    """閉包と、同じ1回のビルドのエラー（source → Compile.Error の一覧）を結果のファイルへ加える。コンパイル成立は、閉包のうち自ファイルと
    推移的な参照先のどれにもエラーがないもの。エラーは生成器の診断の後に加え、生成成立（success）は生成器の診断だけで決めた値のまま。"""
    compiled = shrink(files, members - set(errors))
    return [{**{key: value for key, value in f.items() if key != "diagnostics"}, "closure": f["source"] in members,
             "compiled": f["source"] in compiled, "diagnostics": f["diagnostics"] + errors.get(f["source"], [])} for f in files]


def build_errors(text, code, files):
    """ビルドの出力のエラーを、該当ファイル（source）の診断 Compile.Error にする（source → 位置順の診断の一覧）。

    位置は、生成物の #line で原文へ対応付けたもの（Roslyn は #line の相対パスを生成物のディレクトリから解決する）か、対応のない区間の
    生成物のもの（文言に生成物の名前を付ける）。どのファイルにも対応しないエラーは BuildFailure。警告は記録しない。重複は1件にする。
    """
    targets = {}
    for f in files:
        if f["generated"] is not None:
            targets[os.path.normcase(str(code / f["generated"]))] = (f["source"], f["generated"])
            targets[os.path.normcase(str(code / f["source"]))] = (f["source"], None)
    found = defaultdict(set)
    for line in text.splitlines():
        if ": error " not in line:
            continue
        match = ERROR.match(line.strip())
        target = match and targets.get(os.path.normcase(os.path.normpath(match["path"])))
        if not target:
            raise BuildFailure(f"生成物に対応しないビルドのエラーです: {line.strip()}")
        source, generated = target
        message = match["message"] + (f"（位置は生成物 {generated}）" if generated else "")
        found[source].add((int(match["line"]), int(match["column"]), match["id"], message))
    return {source: [{"code": COMPILE, "line": line, "column": column, "detail": detail, "message": message}
                     for line, column, detail, message in sorted(errors)]
            for source, errors in sorted(found.items())}


def build(files, members, code, work, environment):
    """閉包の生成物を Runtime と一緒に1回ビルドし、エラーを該当ファイルの診断にする。閉包の外の生成物は、置き場に残すがビルドに入れない
    （生成に失敗したクラスへの参照は宣言の段階のエラーになり、C# のコンパイラーはその先のメソッド本体のエラーを報告しなくなるため）。"""
    project = code / GENERATED_PROJECT.name
    if code != GENERATED_ALL:
        text = GENERATED_PROJECT.read_text(encoding="utf-8")
        if RUNTIME_REFERENCE not in text:
            raise BuildFailure(f"{GENERATED_PROJECT.name} に Runtime への参照（{RUNTIME_REFERENCE}）がありません。")
        project.write_text(text.replace(RUNTIME_REFERENCE, str(RUNTIME_PROJECT)), encoding="utf-8", newline="\n")
    outside = sorted(f["generated"] for f in files if f["generated"] is not None and f["source"] not in members)
    (code / OUTSIDE_CLOSURE).write_text(";".join(outside), encoding="utf-8", newline="\n")
    # エラーは UTF-8 のファイルログ（エラーだけ）から読む（コンソールの符号化・端末向けの表示に依らない）。文言は英語に固定する
    # （環境の言語で結果が変わらないように）。
    log = work / "build.log"
    result = subprocess.run(
        ["dotnet", "build", str(project), "-nologo", "-v:q", "-clp:NoSummary", "-tl:off", "-nodeReuse:false",
         f"-flp:LogFile={log};Encoding=UTF-8;ErrorsOnly", "-p:PreferredUILang=en-US"],
        cwd=work, capture_output=True, encoding="utf-8", errors="replace", env={**environment, "DOTNET_CLI_UI_LANGUAGE": "en"},
    )
    errors = build_errors(log.read_text(encoding="utf-8-sig"), code, files)
    if result.returncode != 0 and not errors:
        raise BuildFailure(f"生成物のビルドに失敗しました（終了コード{result.returncode}）。\n{result.stdout}{result.stderr}")
    return errors


def run(command, failure, environment):
    result = subprocess.run(command, cwd=ROOT, env=environment)
    if result.returncode != 0:
        raise Failure(f"{failure}（終了コード{result.returncode}）。")


def diagnose(sources, script_globals, fixes_path, cache, code, environment, times):
    """入力の差分を当てた写し → survey → diagnose（生成物は code へ）→ 閉包のビルド → 未実装の印の一覧を行い、機械可読の結果を返す。"""
    with tempfile.TemporaryDirectory(prefix="diagnose-", dir=cache) as directory:
        work = Path(directory)
        started = time.monotonic()
        # 入力の差分の一覧を、入力の全部の写しへ当てる（解析の前。一覧が入力と合わなければ、ここで入力の誤りで止まる）。
        try:
            fixes = source_fixes.apply_list(sources, source_fixes.input_files(sources), fixes_path, work / "source")
        except source_fixes.SourceFixError as error:
            raise Failure(str(error)) from error
        run([sys.executable, str(HERE / "frontend/frontend.py"), "survey", str(work / "source"), "--output", str(work / "survey"), "--cache", str(cache)],
            "構文解析に失敗しました", environment)
        times["構文解析（survey）"] = time.monotonic() - started
        started = time.monotonic()
        # 前回の生成物を消してから書く（今回は生成に失敗したファイルの古い生成物を残さない）。
        code.mkdir(exist_ok=True)
        for stale in code.glob("*.g.cs"):
            stale.unlink()
        run(["dotnet", "run", "--project", str(GENERATOR_PROJECT), "--", "diagnose", "--script-globals", str(script_globals),
             "--output", str(work / "diagnose.json"), "--code-dir", str(code), str(work / "survey/ast")], "C#生成器の診断に失敗しました", environment)
        run(["dotnet", "run", "--no-build", "--project", str(GENERATOR_PROJECT), "--", "stubs", "--output", str(work / "stubs.json")],
            "未実装の印の一覧に失敗しました", environment)
        times["診断（diagnose。生成器のビルドを含む）"] = time.monotonic() - started
        started = time.monotonic()
        diagnosed = json.loads((work / "diagnose.json").read_text(encoding="utf-8"))
        if diagnosed["schemaVersion"] != 2:
            raise Failure(f"diagnose の結果の schemaVersion が 2 ではありません: {diagnosed['schemaVersion']}")
        members = closure(diagnosed["files"])
        errors = build(diagnosed["files"], members, code, work, environment)
        times["生成物のビルド"] = time.monotonic() - started
        survey = json.loads((work / "survey/survey.json").read_text(encoding="utf-8"))
        stubs = json.loads((work / "stubs.json").read_text(encoding="utf-8"))
        if stubs["schemaVersion"] != 2:
            raise Failure(f"stubs の結果の schemaVersion が 2 ではありません: {stubs['schemaVersion']}")
    return {"schemaVersion": 2, "fingerprints": fingerprints(survey, script_globals, fixes_path),
            "sourceFixes": [{"kind": f.kind, "source": f.source, "line": f.line, "lines": len(f.before)} for f in fixes],
            "files": merge(diagnosed["files"], members, errors), "stubs": stubs["stubs"], "partialStubs": stubs["partialStubs"]}


# ---- 進捗表 ----

def number(value):
    return f"{value:,}"


def percent(part, whole):
    return f"{100 * part / whole:.1f}%" if whole else "—"


def cell(text):
    """表のセルに入れる文字列（`|` と改行を表の区切りにしない）。"""
    return text.replace("|", "\\|").replace("\n", " ")


def generator_diagnostics(f):
    return [d for d in f["diagnostics"] if d["code"] != COMPILE]


def compile_errors(f):
    return [d for d in f["diagnostics"] if d["code"] == COMPILE]


def summary_table(files):
    rows = ["| 分類 | ファイル | 行 | 生成成立 | 生成成立の行 | コンパイル閉包 | コンパイル成立 | コンパイル成立の行 | 生成器の診断 | ビルドのエラー |",
            "|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|"]

    def row(label, group):
        success = [f for f in group if f["success"] and f["generated"] is not None]
        compiled = [f for f in group if f["compiled"]]
        return (f"| {label} | {number(len(group))} | {number(sum(f['lines'] for f in group))} | {number(len(success))} | "
                f"{number(sum(f['lines'] for f in success))} | {number(sum(f['closure'] for f in group))} | {number(len(compiled))} | "
                f"{number(sum(f['lines'] for f in compiled))} | {number(sum(len(generator_diagnostics(f)) for f in group))} | "
                f"{number(sum(len(compile_errors(f)) for f in group))} |")
    for name, label in CLASSIFICATIONS:
        group = [f for f in files if f["classification"] == name]
        if name in TARGETS:
            rows.append(row(label, group))
        else:
            rows.append(f"| {label} | {number(len(group))} | {number(sum(f['lines'] for f in group))} | — | — | — | — | — | — | — |")
    rows.append(row("**対象の計**（Logic・資産・AccessClass）", [f for f in files if f["classification"] in TARGETS]))
    return rows


def code_table(files):
    """生成器の診断のコードごとの集計（対象の全ファイル）。分類ごとの件数を添える。"""
    count, file_count, line_count, by_class = Counter(), Counter(), Counter(), defaultdict(Counter)
    for f in files:
        for code, n in Counter(d["code"] for d in generator_diagnostics(f)).items():
            count[code] += n
            file_count[code] += 1
            line_count[code] += f["lines"]
            by_class[code][f["classification"]] += n
    rows = ["| コード | 大分類 | 件数 | 影響ファイル | 影響行 | Logic | 資産 | AccessClass |", "|---|---|---:|---:|---:|---:|---:|---:|"]
    for code in sorted(count, key=lambda c: (-count[c], c)):
        rows.append(f"| `{code}` | {CATEGORY_NAMES[code.split('.')[0]]} | {number(count[code])} | {number(file_count[code])} | {number(line_count[code])} | "
                    + " | ".join(number(by_class[code][name]) for name in TARGETS) + " |")
    if not count:
        rows.append("| （診断なし） | | | | | | | |")
    return rows


def detail_table(files):
    """生成器の診断の「コード・詳細」ごとの上位（直す対象の名前・型・ノードが分かる）。"""
    count, file_count = Counter(), Counter()
    for f in files:
        for key, n in Counter((d["code"], d["detail"]) for d in generator_diagnostics(f)).items():
            count[key] += n
            file_count[key] += 1
    keys = sorted(count, key=lambda k: (-count[k], k))
    rows = [f"全 {number(len(keys))} 種・{number(sum(count.values()))} 件のうち、件数の上位 {number(min(TOP_DETAILS, len(keys)))} 種。", "",
            "| コード | 詳細 | 件数 | 影響ファイル |", "|---|---|---:|---:|"]
    for key in keys[:TOP_DETAILS]:
        code, detail = key
        rows.append(f"| `{code}` | {('`' + cell(detail) + '`') if detail else '—'} | {number(count[key])} | {number(file_count[key])} |")
    if not keys:
        rows.append("| （診断なし） | | | |")
    return rows


def example(source, diagnostic):
    return f"`{source}:{diagnostic['line']}` {cell(diagnostic['message'])}"


def error_table(files):
    """ビルドのエラーの、CS の番号ごとの集計（件数の多い順）。代表例は、source・行・列の順で最初のもの。"""
    count, sources, first = Counter(), defaultdict(set), {}
    for f in files:
        for d in compile_errors(f):
            count[d["detail"]] += 1
            sources[d["detail"]].add(f["source"])
            first.setdefault(d["detail"], example(f["source"], d))
    rows = ["| CS の番号 | 件数 | 影響ファイル | 代表例 |", "|---|---:|---:|---|"]
    for key in sorted(count, key=lambda k: (-count[k], k)):
        rows.append(f"| `{key}` | {number(count[key])} | {number(len(sources[key]))} | {first[key]} |")
    if not count:
        rows.append("| （エラーなし） | | | |")
    return rows


def message_table(files):
    """ビルドのエラーの、文言ごとの上位（引用の中の名前を `'…'` にまとめる。同じ文言は同じ原因のことが多い）。"""
    count, sources, first = Counter(), defaultdict(set), {}
    for f in files:
        for d in compile_errors(f):
            key = (d["detail"], QUOTED.sub("'…'", d["message"]))
            count[key] += 1
            sources[key].add(f["source"])
            first.setdefault(key, example(f["source"], d))
    keys = sorted(count, key=lambda k: (-count[k], k))
    rows = [f"全 {number(len(keys))} 種のうち、件数の上位 {number(min(TOP_MESSAGES, len(keys)))} 種。", "",
            "| CS の番号 | 文言（名前は `'…'`） | 件数 | 影響ファイル | 代表例 |", "|---|---|---:|---:|---|"]
    for key in keys[:TOP_MESSAGES]:
        rows.append(f"| `{key[0]}` | {cell(key[1])} | {number(count[key])} | {number(len(sources[key]))} | {first[key]} |")
    if not keys:
        rows.append("| （エラーなし） | | | | |")
    return rows


def stub_table(stubs):
    """未実装の印（[As3Stub]）の型ごとの数（多い順）。アクセサーに付いた印も1つずつ数える。"""
    by_type = defaultdict(list)
    for stub in stubs:
        by_type[stub["type"]].append(stub["member"])
    rows = ["| 型 | 印の数 | メンバー |", "|---|---:|---|"]
    for name in sorted(by_type, key=lambda t: (-len(by_type[t]), t)):
        rows.append(f"| `{name}` | {number(len(by_type[name]))} | {'・'.join(f'`{cell(member)}`' for member in by_type[name])} |")
    if not stubs:
        rows.append("| （印なし） | | |")
    return rows


def partial_stub_table(partial):
    """部分の印（[As3PartialStub]）の型ごとの数（多い順）と、メンバーごとの未実装の形。"""
    by_type = defaultdict(lambda: defaultdict(list))
    for stub in partial:
        by_type[stub["type"]][stub["member"]].append(stub["shape"])
    rows = ["| 型 | 印の数 | メンバーと未実装の形 |", "|---|---:|---|"]
    for name in sorted(by_type, key=lambda t: (-sum(len(shapes) for shapes in by_type[t].values()), t)):
        members = "<br>".join(f"`{cell(member)}`: {'／'.join(cell(shape) for shape in shapes)}" for member, shapes in by_type[name].items())
        rows.append(f"| `{name}` | {number(sum(len(shapes) for shapes in by_type[name].values()))} | {members} |")
    if not partial:
        rows.append("| （印なし） | | |")
    return rows


def embed_table(files):
    rows = ["| 分類 | Embed メタデータ | うち symbol 形式 |", "|---|---:|---:|"]
    for name, label in CLASSIFICATIONS:
        group = [f for f in files if f["classification"] == name]
        rows.append(f"| {label} | {number(sum(f['embeds'] for f in group))} | {number(sum(f['symbolEmbeds'] for f in group))} |")
    rows.append(f"| 計 | {number(sum(f['embeds'] for f in files))} | {number(sum(f['symbolEmbeds'] for f in files))} |")
    return rows


def script_global_table(files):
    """宣言のない裸の名前（スクリプトのグローバルオブジェクトの動的なプロパティとして生成した名前。設計 §4.7）。"""
    rows = ["| ファイル | 名前の数 | 名前 |", "|---|---:|---|"]
    for f in files:
        if f["scriptGlobals"]:
            rows.append(f"| `{f['source']}` | {number(len(f['scriptGlobals']))} | {' '.join(f'`{cell(name)}`' for name in f['scriptGlobals'])} |")
    if len(rows) == 2:
        rows.append("| （なし） | | |")
    return rows


def source_fix_table(fixes):
    """入力の差分の一覧（Godot での起動の設計 §5）の差分: 種類・ファイル・行の範囲（一覧の順）。"""
    rows = ["| 種類 | ファイル | 行 |", "|---|---|---|"]
    for fix in fixes:
        lines = str(fix["line"]) if fix["lines"] == 1 else f"{fix['line']}-{fix['line'] + fix['lines'] - 1}"
        rows.append(f"| `{fix['kind']}` | `{cell(fix['source'])}` | {lines} |")
    if not fixes:
        rows.append("| （なし） | | |")
    return rows


def outside_rows(files):
    """コンパイル閉包の外（ビルドに入れなかった生成物）と、その理由の参照先。"""
    members = {f["source"] for f in files if f["closure"]}
    outside = [f for f in files if f["generated"] is not None and not f["closure"]]
    if not outside:
        return ["コンパイル閉包の外の生成物はない（生成成立のファイルを全部ビルドした）。"]
    rows = [f"コンパイル閉包の外の生成物（ビルドに入れていない）: {number(len(outside))} ファイル。", "",
            "| ファイル | 閉包の外の参照先 |", "|---|---|"]
    for f in outside:
        rows.append(f"| {f['source']} | {'・'.join(r for r in f['references'] if r not in members)} |")
    return rows


def render(result):
    files = result["files"]
    targets = [f for f in files if f["classification"] in TARGETS]
    logic = [f for f in files if f["classification"] == "Logic"]
    prints = result["fingerprints"]
    excluded = "・".join(excluded_directories(GENERATOR_PROJECT))
    runtime_excluded = "・".join(excluded_directories(RUNTIME_PROJECT))

    def progress(label, group):
        lines = sum(f["lines"] for f in group)
        success = [f for f in group if f["success"] and f["generated"] is not None]
        compiled = [f for f in group if f["compiled"]]
        return (f"**進捗（{label}）**: 生成成立 {number(len(success))} / {number(len(group))} ファイル（{percent(len(success), len(group))}）・"
                f"{number(sum(f['lines'] for f in success))} / {number(lines)} 行（{percent(sum(f['lines'] for f in success), lines)}）、"
                f"コンパイル成立 {number(len(compiled))} / {number(len(group))} ファイル（{percent(len(compiled), len(group))}）・"
                f"{number(sum(f['lines'] for f in compiled))} 行（{percent(sum(f['lines'] for f in compiled), lines)}）。")
    errors = sum(len(compile_errors(f)) for f in files)
    error_files = sum(bool(compile_errors(f)) for f in files)
    stubs = result["stubs"]
    partial = result["partialStubs"]
    out = [
        "# AS3 機械変換の進捗表（全ソース一括診断）",
        "",
        "`py tools/As3Transpiler/diagnose.py` が生成する（手編集しない）。原作 AS3 を fresh に解析し、生成器の `diagnose` で全ファイルの全診断を"
        "集め、全ファイルの生成物を `tools/As3Transpiler/GeneratedAll/`（git で追跡しない）へ出して、Runtime と一緒に1回ビルドした結果。"
        "日付は入れず、同じ入力・同じ版からは同じ表になる。数え方は「定義」、読むときの注意は「限界」。設計は "
        "[AS3機械変換の完成・設計](../superpowers/specs/2026-11-30-as3-transpiler-completion-design.md) §4.8。",
        "",
        "## 入力の指紋",
        "",
        "| 項目 | SHA256 |",
        "|---|---|",
        f"| 原文マニフェスト（{number(prints['sourceFileCount'])} ファイル・{number(prints['sourceLineCount'])} 行。frontend の source-manifest.json。入力の差分を当てた写しのもの） | `{prints['sourceManifestSha256']}` |",
        f"| frontend: RoyaleAstBridge.java | `{prints['frontendBridgeSha256']}` |",
        f"| frontend: dependencies.json | `{prints['frontendDependenciesSha256']}` |",
        f"| frontend: frontend.py | `{prints['frontendDriverSha256']}` |",
        f"| 生成器のソース（As3Transpiler.csproj と、それがコンパイルする *.cs。{excluded} と `.` で始まるディレクトリの下を除く） | `{prints['generatorSourceSha256']}` |",
        f"| Runtime のソース（Runtime/As3Transpiler.Runtime.csproj と、それがコンパイルする *.cs。{runtime_excluded} と `.` で始まるディレクトリの下を除く） | `{prints['runtimeSourceSha256']}` |",
        f"| 集計のソース（diagnose.py・source_fixes.py・GeneratedAll/{GENERATED_PROJECT.name}） | `{prints['aggregationSourceSha256']}` |",
        f"| 宣言のない裸の名前の確認済みの一覧（生成器へ渡したもの。既定は {SCRIPT_GLOBALS.name}。CRLF だけを LF にしたテキスト） | `{prints['scriptGlobalsSha256']}` |",
        f"| 入力の差分の一覧（解析の前に当てたもの。既定は {SOURCE_FIXES.name}。CRLF だけを LF にしたテキスト） | `{prints['sourceFixesSha256']}` |",
        "",
        "ソースの指紋は、`tools/As3Transpiler` からの相対パスと CRLF だけを LF にしたテキストの SHA256 の組を序数順に連ねた SHA256。"
        "frontend の3行は survey が記録した値（原文バイトの SHA256）。",
        "",
        "## 分類ごとの集計",
        "",
        *summary_table(files),
        "",
        progress("対象 = Logic・資産・AccessClass", targets),
        "",
        progress("Logic", logic),
        "",
        "- 段1の終わりの基準は、対象の全ファイルの生成成立とコンパイル成立（ビルドのエラー 0）。資産（Asset）は空のクラスとして生成し、"
        "AccessClass（Deferred。SWF 内の疑似サーバ）は生成とコンパイルまで行う（設計 §4.7）。",
        "- Flex（`mx/`）は変換対象外で、診断も生成もしない（ゲームが使う Base64 の2クラスは Runtime に手書きしてある）。",
        "",
        "## 診断コードごとの集計（生成器の診断）",
        "",
        *code_table(targets),
        "",
        "- 件数は診断の数。未対応ノード（`LanguageRule.UnsupportedNode`）は出現ごと、解決できない名前・Runtime に無いメンバーは使った箇所ごとに"
        "数えるので、直す箇所の数より多くなりうる。影響ファイル・影響行は、そのコードの診断が1件以上あるファイルの数と行数の合計。",
        "- コードの意味は設計 §4.8「診断コードの一覧」。",
        "",
        "### 診断の詳細の上位",
        "",
        *detail_table(targets),
        "",
        "## コンパイルのエラー（1回のビルド）",
        "",
        f"ビルドに入れた生成物（コンパイル閉包）: {number(sum(f['closure'] for f in files))} ファイル。エラー {number(errors)} 件"
        f"（{number(error_files)} ファイル）。",
        "",
        *outside_rows(files),
        "",
        "### CS の番号ごと",
        "",
        *error_table(files),
        "",
        "### 文言ごとの上位",
        "",
        *message_table(files),
        "",
        "## 未実装の印（`[As3Stub]`・`[As3PartialStub]`）",
        "",
        f"Runtime の未実装の印は {number(len(stubs))} 個（{number(len({s['type'] for s in stubs}))} 型）。印の付いたメンバーは、呼ばれると "
        "`AsNotImplementedException` を投げる（設計 §4.6）。",
        "",
        *stub_table(stubs),
        "",
        "- 型は AS3 の単純名（`AsOps` は Runtime の動的な解決の入口）。アクセサーに付いた印は「名前（読取り）」「名前（書込み）」、"
        "コンストラクターの印は「（構築）」。同じ名前の多重定義は1つずつ数える。",
        "",
        "### 部分の印（`[As3PartialStub]`）",
        "",
        f"メンバーの中の一部の形だけが未実装の印は {number(len(partial))} 個（{number(len({(s['type'], s['member']) for s in partial}))} メンバー・"
        f"{number(len({s['type'] for s in partial}))} 型）。その形（引数の形・値の範囲・ホストの口が未設定のとき）で呼ばれると "
        "`AsNotImplementedException` を投げる。ほかの形は実装してある。",
        "",
        *partial_stub_table(partial),
        "",
        "- 1 メンバーに複数付く（形ごとに 1 つ）。完全な印の数には入らない。",
        "",
        "## Embed",
        "",
        *embed_table(files),
        "",
        "- Embed メタデータは AST のメタタグのうち `tagName` が `Embed` のものの数、symbol 形式はそのうち `symbol` 属性を持つもの"
        "（`[Embed(source=…, symbol=…)]`。FFDec が SWF のシンボルとクラスを結び付けた形）。",
        "- クラスの Embed は生成物へ含めず、生成物のヘッダに source・symbol を記録する（設計 §4.5。Logic のシンボルはすべて空の DefineSprite）。"
        "資産のクラスの中身は、構築のときに環境の資産の口から受け取る（供給は段2・段3）。",
        "",
        "## 宣言のない裸の名前",
        "",
        *script_global_table(files),
        "",
        "- ローカル・自クラスと基底のメンバー・型・最上位の名前のどれでもない裸の名前のうち、確認済みの一覧（原作 SWF の命令 findproperty・"
        f"getlex で確かめた「ファイル → 名前」。既定は `tools/As3Transpiler/{SCRIPT_GLOBALS.name}`）にあるもの。スクリプトのグローバル"
        "オブジェクトの動的なプロパティとして生成する（設計 §4.7）。表は、生成物が実際にその形で読み書きした名前。",
        "- 一覧に無い解決できない裸の名前は、代入があっても診断（`ExternalApi.UnregisteredMember`・`UnresolvedIdentifier`。代入先の診断は、"
        "詳細の末尾が「（裸の名前への代入）」）。Runtime に足りない Flash のメンバーと、生成器には見分けられないため。一覧にあるのに入力に"
        "無いファイル・生成物で 1 回も使われない名前があると、生成器が入力の誤り（`Input.ScriptGlobals`）で失敗し、この表は作られない。",
        "",
        "## 入力の差分",
        "",
        *source_fix_table(result["sourceFixes"]),
        "",
        "- FFDec の文が原作 SWF の命令と違う所（`fix`。直した文は命令の意味）と、ユーザーが決めた意図差分（`intent`）を、解析の前に入力の写し"
        f"へ当てた（入力 `ffdec_export` は変えない）。一覧は `tools/As3Transpiler/{SOURCE_FIXES.name}`（根拠と直した文はそこ）。当てた行の生成物は、"
        "入力の文と違う。当てる文が入力に無い・一覧の形の誤りは、解析の前に入力の誤りで止まり、この表は作られない（Godot での起動の設計 §5）。",
        "",
        "## 定義",
        "",
        "- 分類: 生成器の `FileResult.Classification`（Logic・Asset・Deferred・Flex）。対象は Flex 以外。",
        "- 行: frontend の `sourceLineCount`（原文の行数）。",
        "- 生成成立: 生成器の診断が0件で、生成物（`<クラス名>.g.cs`）があるファイル。診断のあるファイルは生成物を持たない。",
        "- コンパイル閉包: 生成成立のうち、生成物が参照する入力クラス（生成物の `global::As3Transpiler.Generated.@名前`。基底・宣言型・new）の"
        "ファイルがすべて閉包に入るもの（推移的。参照先が生成に失敗したファイルは外れ、それを参照するファイルも外れる）。閉包の生成物を、"
        f"Runtime と一緒に `GeneratedAll/{GENERATED_PROJECT.name}` で1回ビルドする。閉包の外の生成物は `GeneratedAll/` に残すが、"
        f"ビルドに入れない（`GeneratedAll/{OUTSIDE_CLOSURE}` の一覧を csproj が読む）。",
        "- コンパイル成立: 閉包のうち、自ファイルと推移的な参照先のどれにもビルドのエラーがないファイル（同じ1回のビルドのエラーから求める）。",
        "- ビルドのエラー: C# のコンパイラーのエラー（`Compile.Error`。詳細は CS の番号）。生成器か Runtime の不具合を示す。機械可読の結果では、"
        "そのファイルの診断の後ろに加える。警告は記録しない。",
        "- 未実装の印: 生成器の `stubs` コマンドが、Runtime のアセンブリの全部の型から反射で集めた `[As3Stub]`（完全な印）と "
        "`[As3PartialStub]`（部分の印）の数。別々に数える。",
        "",
        "## 限界",
        "",
        "- 文単位の回復で捨てた範囲の診断は出ない（文の2件目以降、未対応ノードを含む文・宣言、取り出せなかったクラス）。診断を直すと、"
        "新しい診断が現れうる。",
        "- C# のコンパイラーは、宣言の段階のエラー（型の解決・override の不一致ほか）が1件でもあると、メソッドの本体のエラーを報告しない。"
        "宣言の段階のエラーを直すと、本体のエラーが新しく現れうる（エラーの件数は、残りの量の下限）。",
        "- 閉包の外の生成物はビルドしていないので、そのファイルのビルドのエラーは分からない。",
        "- ビルドのエラーの位置は、行が生成物の `#line` で対応付けた原文の行（`#line hidden` の区間は直前の対応から数えた行。`#line default` の後は"
        "生成物の行で、文言に生成物の名前を付ける）、列が生成物の C# の列（原文の列ではない）。",
        "- 生成成立・コンパイル成立は原作との意味の一致を示さない（実行時の検証は段2）。部分の印は手で付けていて、メンバーの中の未実装の"
        "枝との対応を機械的には確かめていない（付け忘れた枝は数に入らない）。",
        "",
    ]
    return "\n".join(out)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="全ソース一括診断と進捗表の生成")
    parser.add_argument("--source-dir", type=Path, default=ROOT / "ffdec_export/script/scripts")
    parser.add_argument("--output", type=Path, default=ROOT / "docs/coverage/As3Transpiler.md")
    parser.add_argument("--result", type=Path, help="機械可読の結果（既定は --cache の diagnose-result.json）")
    parser.add_argument("--cache", type=Path, default=DEFAULT_CACHE)
    parser.add_argument("--script-globals", type=Path, default=SCRIPT_GLOBALS, help="宣言のない裸の名前の確認済みの一覧（既定は原作の全ソースのもの）")
    parser.add_argument("--source-fixes", type=Path, default=SOURCE_FIXES, help="入力の差分の一覧（既定は原作の全ソースのもの）")
    parser.add_argument("--code-dir", type=Path, default=GENERATED_ALL, help="全ファイルの生成物の置き場（既定は GeneratedAll。なければ作る）")
    args = parser.parse_args()
    sources, output, cache, code = args.source_dir.resolve(), args.output.resolve(), args.cache.resolve(), args.code_dir.resolve()
    script_globals, fixes_path = args.script_globals.resolve(), args.source_fixes.resolve()
    result_path = (args.result or cache / "diagnose-result.json").resolve()
    if not sources.is_dir():
        print(f"入力ディレクトリが存在しません: {sources}", file=sys.stderr)
        return 2
    if not any(path.is_file() for path in sources.rglob("*.as")):
        print(f"入力ディレクトリにAS3ファイルがありません: {sources}", file=sys.stderr)
        return 2
    if not script_globals.is_file():
        print(f"宣言のない裸の名前の一覧が存在しません: {script_globals}", file=sys.stderr)
        return 2
    if not fixes_path.is_file():
        print(f"入力の差分の一覧が存在しません: {fixes_path}", file=sys.stderr)
        return 2
    try:
        cache.mkdir(parents=True, exist_ok=True)
        for path in (output, result_path, code):
            if not path.parent.is_dir():
                raise Failure(f"出力先のディレクトリが存在しません: {path.parent}")
        environment = {**os.environ, "PYTHONIOENCODING": "utf-8", "PYTHONDONTWRITEBYTECODE": "1"}
        times = {}
        started = time.monotonic()
        result = diagnose(sources, script_globals, fixes_path, cache, code, environment, times)
        table = render(result)
        result_path.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
        output.write_text(table, encoding="utf-8", newline="\n")
        times["合計"] = time.monotonic() - started
    except (Failure, OSError) as error:
        print(error, file=sys.stderr)
        return 1
    files = result["files"]
    print(f"生成物のビルド: {sum(f['closure'] for f in files)}ファイル、エラー{sum(len(compile_errors(f)) for f in files)}件"
          f"（{sum(bool(compile_errors(f)) for f in files)}ファイル）、コンパイル成立{sum(f['compiled'] for f in files)}ファイル")
    print("所要時間: " + "、".join(f"{name} {seconds:.1f}秒" for name, seconds in times.items()))
    print(f"機械可読の結果: {result_path}")
    print(f"進捗表: {output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
