@echo off
title ULTRA PC GAMERS - Build Bootable Rescue ISO
:: Auto-elevate as Administrator
net session >nul 2>&1
if %errorLevel% neq 0 (
    powershell -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
powershell -ExecutionPolicy Bypass -File "%~dp0Build_Bootable_Rescue_ISO.ps1"
pause
