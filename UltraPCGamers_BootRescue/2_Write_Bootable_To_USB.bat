@echo off
title ULTRA PC GAMERS - Build & Write Bootable Rescue to USB Stick
net session >nul 2>&1
if %errorLevel% neq 0 (
    powershell -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
echo WARNING: The selected USB drive will be FORMATTED!
echo Available Removable Drives:
wmic logicaldisk where drivetype=2 get deviceid,volumename,size
echo.
set /p usb=Enter USB drive letter with colon (e.g. E:): 
if "%usb%"=="" exit /b
powershell -ExecutionPolicy Bypass -File "%~dp0Build_Bootable_Rescue_ISO.ps1" -TargetUsbDrive %usb%
pause
