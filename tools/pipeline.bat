@echo off
setlocal
rem MC-20261223-04: check / build / dist in one command. See docs/DEVELOPMENT.md section 4.1
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0dev\pipeline.ps1" %*
set "EC=%ERRORLEVEL%"
echo PIPELINE_FINISHED EXIT=%EC%
timeout /t 8
exit /b %EC%
