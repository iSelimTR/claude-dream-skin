@echo off
chcp 65001 >nul
cd /d "%TEMP%"
(powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0scripts\uninstall.ps1" & pause & exit /b)
