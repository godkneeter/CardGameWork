@echo off
setlocal
set "UNITY=D:\Unity\インストール場所\6000.3.29f1\Editor\Unity.exe"
set "ROOT=D:\CardGameWork"
set "PROJ=%ROOT%\MiraesChronicle"
set "LOG=%ROOT%\logs"
if not exist "%LOG%" mkdir "%LOG%"
del /q "%LOG%\build_exitcode.txt" "%LOG%\build_errors.txt" 2>nul
if not exist "%UNITY%" (
  >"%LOG%\build_exitcode.txt" echo 9009
  echo Unity.exe が見つかりません: %UNITY%
  pause
  exit /b 9009
)
if exist "%PROJ%\Temp\UnityLockfile" echo 警告: プロジェクトがエディタで開かれている可能性があります
>"%LOG%\build_status.txt" echo START %date% %time%
echo Unity でビルド中です。数分かかります。このウィンドウは閉じないでください...
start "" /wait "%UNITY%" -batchmode -nographics -quit -projectPath "%PROJ%" -executeMethod EnergyCharge.EditorTools.BuildScript.BuildWindows -logFile "%LOG%\build.log"
set "EC=%ERRORLEVEL%"
>"%LOG%\build_exitcode.txt" echo %EC%
>>"%LOG%\build_status.txt" echo END %date% %time% EXIT=%EC%
findstr /C:"error CS" /C:"Build result" /C:"executeMethod" /C:"[EnergyCharge]" "%LOG%\build.log" >"%LOG%\build_errors.txt"
echo.
echo 終了コード: %EC%（0 = 成功）。詳細は %LOG%\build.log
echo BUILD_FINISHED
timeout /t 8
exit /b %EC%
