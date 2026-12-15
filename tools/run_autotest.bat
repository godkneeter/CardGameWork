@echo off
setlocal
set "ROOT=D:\CardGameWork"
set "LOG=%ROOT%\logs"
set "SHOT=%LOG%\autotest"
if not exist "%SHOT%" mkdir "%SHOT%"
del /q "%SHOT%\*.png" "%SHOT%\autotest_exitcode.txt" 2>nul
echo 自動テスト実行中（CPU同士の対戦を表示します。操作しないでください）...
start "" /wait "%ROOT%\Build_Unity6\ミラエス・クロニクル.exe" -autotest -games 2 -shotdir "%SHOT%" -screen-width 1600 -screen-height 900 -screen-fullscreen 0 -logFile "%LOG%\player.log"
set "EC=%ERRORLEVEL%"
>"%LOG%\autotest_exit_bat.txt" echo %EC%
echo 終了コード: %EC%（0 = 成功）
echo AUTOTEST_FINISHED
timeout /t 8
exit /b %EC%
