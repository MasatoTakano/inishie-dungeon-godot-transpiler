"""固定依存の検証、Royale ASTブリッジの駆動、コーパス集計。AS3は解析しない。"""

import argparse
import hashlib
import json
import os
import subprocess
import tempfile
import urllib.request
from collections import Counter
from pathlib import Path

HERE = Path(__file__).resolve().parent
DEFAULT_CACHE = Path(os.environ.get("AS3_FRONTEND_CACHE", str(Path(os.environ.get("TEMP", tempfile.gettempdir())) / "opencode/as3-transpiler-poc")))


def digest(data):
    return hashlib.sha256(data).hexdigest()


def write_json(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")


def prepare(cache=DEFAULT_CACHE):
    """取得済みJARも毎回検証する。変更されたブリッジだけ再コンパイルする。"""
    cache = Path(cache)
    jars = cache / "jars"
    jars.mkdir(parents=True, exist_ok=True)
    manifest = (HERE / "dependencies.json").read_bytes()
    classpath = []
    for entry in json.loads(manifest):
        destination = jars / entry["file"]
        if not destination.exists():
            data = urllib.request.urlopen(entry["url"], timeout=60).read()
            if digest(data) != entry["sha256"]:
                raise ValueError(f"依存のSHA256不一致: {entry['coordinate']}")
            destination.write_bytes(data)
        if digest(destination.read_bytes()) != entry["sha256"]:
            raise ValueError(f"キャッシュのSHA256不一致: {destination}")
        classpath.append(str(destination))
    source = HERE / "RoyaleAstBridge.java"
    key = digest(source.read_bytes() + manifest)
    classes = cache / "classes" / key
    if not (classes / "RoyaleAstBridge.class").exists():
        classes.mkdir(parents=True, exist_ok=True)
        subprocess.run(["javac", "-J-Dfile.encoding=UTF-8", "-J-Dstderr.encoding=UTF-8", "-encoding", "UTF-8", "-cp", os.pathsep.join(classpath), "-d", str(classes), str(source)], check=True)
    return os.pathsep.join([str(classes), *classpath])


def parse_files(root, sources, output, cache=DEFAULT_CACHE):
    """一つのJVM内で入力を順に一回ずつ解析し、ファイルごとのASTを保存する。"""
    root, output = Path(root).resolve(), Path(output).resolve()
    if not sources:
        raise ValueError("AS3入力がありません")
    classpath = prepare(cache)
    output.mkdir(parents=True, exist_ok=True)
    request = {"root": str(root), "output": str(output), "sources": sources}
    with tempfile.TemporaryDirectory(dir=cache) as directory:
        request_path = Path(directory) / "request.json"
        write_json(request_path, request)
        subprocess.run(["java", "-Dfile.encoding=UTF-8", "-cp", classpath, "RoyaleAstBridge", str(request_path)], check=True)


def parse_source(source, cache=DEFAULT_CACHE):
    source = Path(source).resolve()
    if not source.is_file():
        raise ValueError(f"AS3入力が存在しません: {source}")
    Path(cache).mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=cache) as directory:
        output = Path(directory)
        parse_files(source.parent, [source.name], output, cache)
        return json.loads((output / (source.name + ".json")).read_text(encoding="utf-8"))


def walk(node):
    yield node
    for child in node["children"]:
        yield from walk(child)
    # metadata は通常children中の装飾の別名。同一の木を二重に計上しない。
    if "metadata" in node and node["metadata"] not in node["children"]:
        yield from walk(node["metadata"])


def survey(root, output, cache=DEFAULT_CACHE):
    root, output = Path(root).resolve(), Path(output).resolve()
    if not root.is_dir():
        raise ValueError(f"入力ディレクトリが存在しません: {root}")
    sources = sorted(path.relative_to(root).as_posix() for path in root.rglob("*.as") if path.is_file())
    if not sources:
        raise ValueError("AS3ファイルがありません")
    parse_files(root, sources, output / "ast", cache)
    return summarize(output, sources)


def summarize(output, sources=None):
    """保存済みASTを集計する。元AS3とパーサーを再実行しない。"""
    output = Path(output).resolve()
    if sources is None:
        sources = [entry["source"] for entry in json.loads((output / "source-manifest.json").read_text(encoding="utf-8"))]
    if not sources:
        raise ValueError("AS3解析結果がありません")
    kinds, imports = Counter(), Counter()
    wildcards, files, manifest = [], [], []
    for source in sources:
        ast_path = output / "ast" / (source + ".json")
        ast_bytes = ast_path.read_bytes()
        result = json.loads(ast_bytes)
        file_imports = []
        for node in walk(result["ast"]):
            kinds[node["nodeId"]] += 1
            if node.get("importName", "").startswith("flash."):
                name = node["importName"]
                imports[name] += 1
                file_imports.append(name)
            if node.get("declaredType") == "*":
                wildcards.append({"source": source, "name": node["name"], "nodeId": node["nodeId"], "explicitType": node["explicitType"], "position": node["position"]})
        manifest.append({"source": source, "sha256": result["sourceSha256"], "bytes": result["sourceByteCount"], "lines": result["sourceLineCount"]})
        files.append({"source": source, "success": result["success"], "diagnostics": result["diagnostics"], "flashImports": file_imports, "astSha256": digest(ast_bytes)})
    manifest_path = output / "source-manifest.json"
    write_json(manifest_path, manifest)
    report = {
        "schemaVersion": 1,
        "parser": "Apache Royale Compiler 0.9.12",
        "typeResolution": "declarations-only",
        "fileCount": len(files),
        "lineCount": sum(item["lines"] for item in manifest),
        "successCount": sum(item["success"] for item in files),
        "failureCount": sum(not item["success"] for item in files),
        "generatedCSharpCount": 0,
        "sourceManifestSha256": digest(manifest_path.read_bytes()),
        "dependenciesManifestSha256": digest((HERE / "dependencies.json").read_bytes()),
        "bridgeSha256": digest((HERE / "RoyaleAstBridge.java").read_bytes()),
        "driverSha256": digest(Path(__file__).read_bytes()),
        "files": files,
        "nodeKinds": dict(sorted(kinds.items())),
        "flashImports": dict(sorted(imports.items())),
        "wildcardDeclarations": wildcards,
    }
    write_json(output / "survey.json", report)
    return report


def main():
    parser = argparse.ArgumentParser(description="既存Royale AS3解析器の駆動と調査")
    parser.add_argument("command", choices=["prepare", "parse", "survey", "summarize"])
    parser.add_argument("source", nargs="?")
    parser.add_argument("--output", type=Path)
    parser.add_argument("--cache", type=Path, default=DEFAULT_CACHE)
    args = parser.parse_args()
    if args.command == "prepare":
        prepare(args.cache)
        print("固定依存の検証とJavaブリッジの準備が完了しました。")
        return 0
    if args.command == "summarize":
        if args.source is None:
            parser.error("summarize には保存済み調査ディレクトリが必要です")
        result = summarize(args.source)
        print(f"保存済み{result['fileCount']}件のASTを再集計しました。AS3再解析は実施していません。")
        return 0 if result["failureCount"] == 0 else 1
    if args.source is None or args.output is None:
        parser.error("parse / survey には入力と --output が必要です")
    if args.command == "parse":
        result = parse_source(args.source, args.cache)
        write_json(args.output, result)
        print(f"解析{'成功' if result['success'] else '失敗'}: {result['source']}、診断{len(result['diagnostics'])}件")
        return 0 if result["success"] else 1
    result = survey(args.source, args.output, args.cache)
    print(f"対象{result['fileCount']}件／{result['lineCount']}行、成功{result['successCount']}件、失敗{result['failureCount']}件、C#生成0件")
    print(f"調査結果: {args.output / 'survey.json'}")
    return 0 if result["failureCount"] == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
