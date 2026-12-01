# 追跡生成物

`MTrandom.g.cs` は、原作 `ffdec_export/script/scripts/MTrandom.as` の AST から生成器の CLI（`generate-set`。入力は MTrandom.as の 1 ファイル）で生成する。手編集禁止。
git で追跡する生成物はこれだけ（[設計](../../../docs/superpowers/specs/2026-11-30-as3-transpiler-completion-design.md) §4.1。全ファイルの生成物は `../GeneratedAll/` に出し、追跡しない）。

- `As3Transpiler.Generated.csproj` が `*.g.cs` だけを、Runtime（`As3Transpiler.Runtime`）を参照する別のアセンブリ `As3Transpiler.Generated` へコンパイルする（`ProjectLayoutTests` が確かめる）。ゲーム本体のテスト `tests/InishieDungeon.Tests/Map/Mt19937MapRandomOriginalParityTests.cs` がこのプロジェクトを参照する。
- 先頭の「LF正規化テキストSHA256」と `#line` が、原文の内容と位置の対応。指紋は、CRLF だけを LF にしたテキストから計算する。
- リポジトリのルートで `py tools/As3Transpiler/regenerate.py check` を実行すると、現在の AS3 から fresh に生成してバイトで比べる（上書きしない。このディレクトリに生成元の登録がない `*.g.cs` があれば失敗する）。更新の手順とコマンドは [ツールの README](../README.md)。
