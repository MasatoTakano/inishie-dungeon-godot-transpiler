@echo off
chcp 65001 >nul
setlocal
rem GodotHost（機械変換の生成物の版）を窓で起動する。ログと遊びの記録（--record）を、起動ごとの場所へ残す。
rem   run.cmd [GodotHost の引数…]   例: run.cmd --seed=1
rem 保存: %LOCALAPPDATA%\as3t-play\save（毎回同じ。タイトルでパーティを選ぶと続きから遊べる）
rem 起動ごとの場所: %LOCALAPPDATA%\as3t-play\<日時>\（godot.log と record\。止まったら、この場所を伝える）
rem 生成物（GeneratedAll）と資産（assets/）は作ってある前提（README「開発する」の「素材を置く」の抽出の道具と「生成して起動を確かめる」の diagnose.py）。

cd /d "%~dp0"
set "PLAY=%LOCALAPPDATA%\as3t-play"
for /f %%i in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss"') do set "STAMP=%%i"
set "RUN=%PLAY%\%STAMP%"
mkdir "%RUN%"
if %ERRORLEVEL% neq 0 exit /b %ERRORLEVEL%

echo [1/2] GodotHost をビルドする...
dotnet build tools\As3Transpiler\GodotHost\As3Transpiler.GodotHost.csproj -v q -nologo
if %ERRORLEVEL% neq 0 exit /b %ERRORLEVEL%

echo [2/2] 起動する（ログと記録: %RUN%）...
godot --path tools\As3Transpiler\GodotHost --log-file "%RUN%\godot.log" -- "--save-dir=%PLAY%\save" "--record=%RUN%\record" %*
