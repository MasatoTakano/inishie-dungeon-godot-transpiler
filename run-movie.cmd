@echo off
chcp 65001 >nul
setlocal
rem run.cmd と同じ起動に、Godot の Movie Maker の録画を足す（画面と音を、起動したときのフォルダの movie-<日時>.avi へ）。
rem ログと遊びの記録は run.cmd と同じく %LOCALAPPDATA%\as3t-play\<日時>\（同じ日時）。
rem   run-movie.cmd [GodotHost の引数…]   例: run-movie.cmd --seed=1
rem Godot の MovieWriter が書けるのは .avi（MJPEG と PCM）・.ogv・.png だけ（.mp4 は書けない）。AVI は大きくなる。
rem --fixed-fps 30 は原作の 30 fps（物理の 1 回 = Host の RunFrame 1 回と同じ間隔）。--write-movie は垂直同期の速さで 1 枚ずつ進めるので、
rem --max-fps 30 で実時間に合わせる（無いと 60Hz の画面では 2 倍の速さで進む）。

set "HERE=%CD%"
cd /d "%~dp0"
set "PLAY=%LOCALAPPDATA%\as3t-play"
for /f %%i in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss"') do set "STAMP=%%i"
set "RUN=%PLAY%\%STAMP%"
set "MOVIE=%HERE%\movie-%STAMP%.avi"
mkdir "%RUN%"
if %ERRORLEVEL% neq 0 exit /b %ERRORLEVEL%

echo [1/2] GodotHost をビルドする...
dotnet build tools\As3Transpiler\GodotHost\As3Transpiler.GodotHost.csproj -v q -nologo
if %ERRORLEVEL% neq 0 exit /b %ERRORLEVEL%

echo [2/2] 録画して起動する（動画: %MOVIE%・ログと記録: %RUN%）...
godot --path tools\As3Transpiler\GodotHost --log-file "%RUN%\godot.log" --write-movie "%MOVIE%" --fixed-fps 30 --max-fps 30 -- "--save-dir=%PLAY%\save" "--record=%RUN%\record" %*
