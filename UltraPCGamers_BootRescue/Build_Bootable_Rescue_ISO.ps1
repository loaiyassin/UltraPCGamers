param(
    [string]$TargetUsbDrive = ""
)

$ErrorActionPreference = 'Stop'

# Verify Administrator
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Host "ERROR: Please run this builder as Administrator (Right-click -> Run as Administrator)." -ForegroundColor Red
    exit 1
}

$bootDir     = Split-Path -Parent $MyInvocation.MyCommand.Path
$workspace   = Split-Path -Parent $bootDir
$portableDir = Join-Path $workspace 'UltraPCGamers_Portable'
$assetsDir   = Join-Path $workspace 'assets'
$outputIso   = Join-Path $bootDir 'UltraPCGamers_Rescue_x64.iso'
$workDir     = Join-Path $env:TEMP 'UltraPCGamers_WinPE_Build'

Write-Host "=====================================================================" -ForegroundColor Cyan
Write-Host "   ULTRA PC GAMERS - BOOTABLE WINPE RESCUE ISO / USB BUILDER" -ForegroundColor White
Write-Host "   www.ultrapcgamers.com  |  +971 56 510 4010" -ForegroundColor Gray
Write-Host "=====================================================================" -ForegroundColor Cyan

if (-not (Test-Path (Join-Path $portableDir 'UltraPCGamers_Doctor.exe'))) {
    Write-Host "Portable build not found. Building UltraPCGamers_Doctor.exe first..." -ForegroundColor Yellow
    & (Join-Path $workspace 'build.ps1')
}

# Locate Windows ADK + WinPE Add-on
$adkRoot = 'C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit'
$winpeRoot = Join-Path $adkRoot 'Windows Preinstallation Environment'
$dandiset  = Join-Path $adkRoot 'Deployment Tools\DandISetEnv.bat'
$ocRoot    = Join-Path $winpeRoot 'amd64\WinPE_OCs'

if (-not (Test-Path $winpeRoot) -or -not (Test-Path $dandiset)) {
    Write-Host ""
    Write-Host "Windows ADK + WinPE Add-on are required ONCE to create a bootable ISO." -ForegroundColor Yellow
    Write-Host "Both are official free Microsoft tools." -ForegroundColor Gray
    Write-Host ""
    $ans = Read-Host "Install Microsoft Windows ADK + WinPE Add-on automatically via winget now? (Y/N)"
    if ($ans -match '^[Yy]') {
        Write-Host "Installing Microsoft.WindowsADK..." -ForegroundColor Cyan
        winget install --id Microsoft.WindowsADK --exact --accept-package-agreements --accept-source-agreements
        Write-Host "Installing Microsoft.WindowsADK.WinPEAddon..." -ForegroundColor Cyan
        winget install --id Microsoft.WindowsADK.WinPEAddon --exact --accept-package-agreements --accept-source-agreements
    } else {
        Write-Host "Opening official Microsoft ADK download page..." -ForegroundColor Cyan
        Start-Process "https://learn.microsoft.com/en-us/windows-hardware/get-started/adk-install"
        Write-Host "After installing Windows ADK + Windows PE Add-on, run 1_Build_Bootable_ISO.bat again." -ForegroundColor Yellow
        exit 0
    }
}

if (-not (Test-Path $winpeRoot) -or -not (Test-Path $dandiset)) {
    throw "Windows ADK / WinPE Add-on still not detected at $winpeRoot. Please install both and re-run."
}

# Clean previous staging
if (Test-Path $workDir) {
    Write-Host "Cleaning previous WinPE build directory..." -ForegroundColor Gray
    try { dism /Unmount-Image /MountDir:"$workDir\mount" /Discard | Out-Null } catch {}
    Remove-Item $workDir -Recurse -Force
}

Write-Host "[1/6] Creating WinPE amd64 base image via copype..." -ForegroundColor Cyan
cmd.exe /c "`"$dandiset`" && copype amd64 `"$workDir`""
if ($LASTEXITCODE -ne 0) { throw "copype failed." }

$bootWim = Join-Path $workDir 'media\sources\boot.wim'
$mountDir = Join-Path $workDir 'mount'

Write-Host "[2/6] Mounting boot.wim..." -ForegroundColor Cyan
dism /Mount-Image /ImageFile:"$bootWim" /Index:1 /MountDir:"$mountDir"
if ($LASTEXITCODE -ne 0) { throw "Failed to mount boot.wim" }

try {
    Write-Host "[3/6] Injecting .NET Framework, WMI, PowerShell, StorageWMI, BitLocker & Arabic support..." -ForegroundColor Cyan
    $packages = @(
        'WinPE-WMI.cab',
        'en-us\WinPE-WMI_en-us.cab',
        'WinPE-NetFx.cab',
        'en-us\WinPE-NetFx_en-us.cab',
        'WinPE-Scripting.cab',
        'en-us\WinPE-Scripting_en-us.cab',
        'WinPE-PowerShell.cab',
        'en-us\WinPE-PowerShell_en-us.cab',
        'WinPE-StorageWMI.cab',
        'en-us\WinPE-StorageWMI_en-us.cab',
        'WinPE-SecureStartup.cab',
        'en-us\WinPE-SecureStartup_en-us.cab'
    )

    foreach ($pkg in $packages) {
        $fullPkg = Join-Path $ocRoot $pkg
        if (Test-Path $fullPkg) {
            Write-Host "  + Adding $pkg" -ForegroundColor DarkCyan
            dism /Image:"$mountDir" /Add-Package /PackagePath:"$fullPkg" | Out-Null
        }
    }

    # Inject Arabic-capable Segoe UI & Tahoma fonts from host Windows so Arabic UI renders crisply in WinPE!
    Write-Host "[4/6] Injecting Arabic UI fonts, Ultra PC Gamers branding & Portable Suite..." -ForegroundColor Cyan
    $winFonts = 'C:\Windows\Fonts'
    $peFonts  = Join-Path $mountDir 'Windows\Fonts'
    foreach ($f in @('segoeui.ttf','segoeuib.ttf','tahoma.ttf','tahomabd.ttf','consola.ttf')) {
        $srcF = Join-Path $winFonts $f
        if (Test-Path $srcF) {
            Copy-Item $srcF -Destination $peFonts -Force
        }
    }

    # Copy Ultra PC Gamers Portable Suite into X:\UltraPCGamers
    $peAppDir = Join-Path $mountDir 'UltraPCGamers'
    New-Item -ItemType Directory -Path $peAppDir -Force | Out-Null
    Copy-Item (Join-Path $portableDir 'UltraPCGamers_Doctor.exe') -Destination $peAppDir -Force
    Copy-Item (Join-Path $bootDir 'UltraRescue_CLI.bat') -Destination $peAppDir -Force

    # Copy bundled sensor Libs\ (LibreHardwareMonitorLib + RAM/Disk toolkits) into WinPE
    $peLibsSrc = Join-Path $portableDir 'Libs'
    if (Test-Path $peLibsSrc) {
        Copy-Item $peLibsSrc -Destination (Join-Path $peAppDir 'Libs') -Recurse -Force
    }

    # Set Ultra PC Gamers Branded Boot Wallpaper
    $wallSrc = Join-Path $assetsDir 'winpe_wallpaper.jpg'
    $wallDst = Join-Path $mountDir 'Windows\System32\winpe.jpg'
    if (Test-Path $wallSrc) {
        try {
            takeown /f "$wallDst" /a | Out-Null
            icacls "$wallDst" /grant Administrators:F | Out-Null
            Copy-Item $wallSrc -Destination $wallDst -Force
        } catch {
            Write-Host "  Note: Could not replace default winpe.jpg ($($_.Exception.Message))" -ForegroundColor DarkYellow
        }
    }

    # Configure startnet.cmd to initialize WinPE & auto-launch Ultra PC Gamers Rescue Suite in Boot Mode!
    $startnet = Join-Path $mountDir 'Windows\System32\startnet.cmd'
    $startnetContent = @"
@echo off
wpeinit
title ULTRA PC GAMERS - Boot Rescue Environment
echo Starting ULTRA PC GAMERS Diagnostic & Boot Rescue Suite...
start "" "X:\UltraPCGamers\UltraPCGamers_Doctor.exe" --bootmode
"@
    Set-Content -Path $startnet -Value $startnetContent -Encoding ASCII

    Write-Host "[5/6] Committing and unmounting boot.wim..." -ForegroundColor Cyan
    dism /Unmount-Image /MountDir:"$mountDir" /Commit
    if ($LASTEXITCODE -ne 0) { throw "Failed to commit boot.wim" }
}
catch {
    Write-Host "Error during WIM customization — discarding mount..." -ForegroundColor Red
    dism /Unmount-Image /MountDir:"$mountDir" /Discard | Out-Null
    throw
}

# Build ISO or write directly to USB
Write-Host "[6/6] Generating Bootable UEFI + Legacy ISO: $outputIso" -ForegroundColor Cyan
if (Test-Path $outputIso) { Remove-Item $outputIso -Force }
cmd.exe /c "`"$dandiset`" && MakeWinPEMedia /ISO /F `"$workDir`" `"$outputIso`""
if ($LASTEXITCODE -ne 0) { throw "MakeWinPEMedia /ISO failed." }

if (-not [string]::IsNullOrWhiteSpace($TargetUsbDrive)) {
    Write-Host "Writing Bootable WinPE directly to USB Drive $TargetUsbDrive ..." -ForegroundColor Yellow
    cmd.exe /c "`"$dandiset`" && MakeWinPEMedia /UFD /F `"$workDir`" $TargetUsbDrive"
}

Write-Host ""
Write-Host "=====================================================================" -ForegroundColor Green
Write-Host "  SUCCESS! Bootable Rescue ISO created:" -ForegroundColor Green
Write-Host "  $outputIso" -ForegroundColor White
Write-Host "  -> Drop this ISO into Ventoy OR flash it to USB using Rufus!" -ForegroundColor Cyan
Write-Host "=====================================================================" -ForegroundColor Green
