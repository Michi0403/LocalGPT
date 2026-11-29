@echo off
setlocal
chcp 65001 >nul
powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%~dp0Clean-Build.ps1" %*
exit /b %ERRORLEVEL%
