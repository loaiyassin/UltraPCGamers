@echo off
title ULTRA PC GAMERS - Emergency CLI Rescue Menu (No-.NET Fallback)
color 0B
cls
:menu
echo ===========================================================================
echo                  ULTRA PC GAMERS - BOOT RESCUE CLI TOOLKIT
echo               www.ultrapcgamers.com  ^|  +971 56 510 4010
echo ===========================================================================
echo   Works from WinPE, Hiren's PE, or any Windows Install USB (Shift + F10)
echo ===========================================================================
echo.
echo   [1] List Drives & Detect Windows Partition (DiskPart)
echo   [2] Repair UEFI / Legacy Bootloader (BCDBoot + Bootrec)
echo   [3] Revert Pending Bad Windows Updates (Fix BSOD after Update)
echo   [4] Run Offline System File Repair (SFC /scannow)
echo   [5] Run Disk Repair (CHKDSK /f)
echo   [6] Enable Safe Mode (Fix GPU Driver BSOD with DDU)
echo   [7] Disable Safe Mode (Return to Normal Boot)
echo   [8] List BSOD Minidump Files on Windows Drive
echo   [9] Launch Full GUI Suite (UltraPCGamers_Doctor.exe --bootmode)
echo   [0] Reboot PC
echo.
set /p choice=Select option [0-9]: 

if "%choice%"=="1" goto listdrives
if "%choice%"=="2" goto fixboot
if "%choice%"=="3" goto revertupd
if "%choice%"=="4" goto offsfc
if "%choice%"=="5" goto chkdsk
if "%choice%"=="6" goto safeon
if "%choice%"=="7" goto safeoff
if "%choice%"=="8" goto listdumps
if "%choice%"=="9" goto launchgui
if "%choice%"=="0" goto reboot
goto menu

:listdrives
echo list volume | diskpart
pause
cls
goto menu

:fixboot
set /p drv=Enter target Windows drive letter (e.g. C or D): 
echo Running bcdboot %drv%:\Windows /f ALL ...
bcdboot %drv%:\Windows /f ALL
bootrec /fixmbr
bootrec /rebuildbcd
pause
cls
goto menu

:revertupd
set /p drv=Enter target Windows drive letter (e.g. C or D): 
echo Running DISM RevertPendingActions on %drv%:\ ...
dism /Image:%drv%:\ /Cleanup-Image /RevertPendingActions
pause
cls
goto menu

:offsfc
set /p drv=Enter target Windows drive letter (e.g. C or D): 
echo Running Offline SFC on %drv%:\Windows ...
sfc /scannow /offbootdir=%drv%:\ /offwindir=%drv%:\Windows
pause
cls
goto menu

:chkdsk
set /p drv=Enter target Windows drive letter (e.g. C or D): 
chkdsk %drv%: /f
pause
cls
goto menu

:safeon
bcdedit /set {default} safeboot minimal
echo Safe Mode ENABLED. Reboot to enter Safe Mode.
pause
cls
goto menu

:safeoff
bcdedit /deletevalue {default} safeboot
echo Safe Mode DISABLED. Normal boot restored.
pause
cls
goto menu

:listdumps
set /p drv=Enter target Windows drive letter (e.g. C or D): 
dir /o-d "%drv%:\Windows\Minidump\*.dmp" 2>nul
dir "%drv%:\Windows\MEMORY.DMP" 2>nul
pause
cls
goto menu

:launchgui
if exist "%~dp0UltraPCGamers_Doctor.exe" (
    start "" "%~dp0UltraPCGamers_Doctor.exe" --bootmode
) else if exist "%~dp0..\UltraPCGamers_Portable\UltraPCGamers_Doctor.exe" (
    start "" "%~dp0..\UltraPCGamers_Portable\UltraPCGamers_Doctor.exe" --bootmode
) else (
    echo UltraPCGamers_Doctor.exe not found next to script!
    pause
)
cls
goto menu

:reboot
wpeutil reboot 2>nul || shutdown /r /t 0
exit
