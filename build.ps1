$ErrorActionPreference = 'Stop'

$root        = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc         = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$assetsDir   = Join-Path $root 'assets'
$portableDir = Join-Path $root 'UltraPCGamers_Portable'
$bootDir     = Join-Path $root 'UltraPCGamers_BootRescue'

if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

# Ensure brand assets exist
$iconFile = Join-Path $assetsDir 'ultra_icon.ico'
$logoFile = Join-Path $assetsDir 'ultra_logo_mark.png'
if (-not (Test-Path $iconFile) -or -not (Test-Path $logoFile)) {
    Write-Host "Preparing Ultra PC Gamers brand assets..." -ForegroundColor Cyan
    & (Join-Path $root 'scripts\prepare_brand_assets.ps1')
}

# Create Portable USB directory structure
foreach ($sub in @('', 'Libs', 'OfflinePackages', 'Reports', 'BiosFiles', 'Drivers')) {
    $d = if ($sub -eq '') { $portableDir } else { Join-Path $portableDir $sub }
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d | Out-Null }
}

# Copy bundled LibreHardwareMonitorLib + RAM/Disk sensor DLLs into Portable Libs\
$srcLibs = Join-Path $assetsDir 'libs'
if (Test-Path $srcLibs) {
    Copy-Item (Join-Path $srcLibs '*.dll') -Destination (Join-Path $portableDir 'Libs') -Force
}

$outExe   = Join-Path $portableDir 'UltraPCGamers_Doctor.exe'
$manifest = Join-Path $root 'app.manifest'
$srcFiles = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' -Recurse | ForEach-Object { $_.FullName }

Write-Host "Compiling UltraPCGamers_Doctor.exe ($($srcFiles.Count) source files, branded icon + embedded logo)..." -ForegroundColor Cyan

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    "/win32manifest:$manifest",
    "/win32icon:$iconFile",
    "/resource:$logoFile,ultra_logo_mark.png",
    "/resource:$iconFile,ultra_icon.ico",
    "/out:$outExe",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Management.dll',
    '/reference:System.IO.Compression.dll',
    '/reference:System.IO.Compression.FileSystem.dll',
    '/reference:Microsoft.CSharp.dll'
) + $srcFiles

& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

# Copy CLI Rescue fallback into Portable folder too
$cliSrc = Join-Path $bootDir 'UltraRescue_CLI.bat'
if (Test-Path $cliSrc) {
    Copy-Item $cliSrc -Destination (Join-Path $portableDir 'UltraRescue_CLI.bat') -Force
}

# Create portable launcher helpers
Set-Content -Path (Join-Path $portableDir 'Launch_UltraPCGamers.bat') -Encoding ASCII -Value @"
@echo off
start "" "%~dp0UltraPCGamers_Doctor.exe"
"@

Set-Content -Path (Join-Path $portableDir 'Launch_BootRescue_Mode.bat') -Encoding ASCII -Value @"
@echo off
start "" "%~dp0UltraPCGamers_Doctor.exe" --bootmode
"@

Set-Content -Path (Join-Path $portableDir 'README_PORTABLE.txt') -Encoding UTF8 -Value @"
========================================================================
   ULTRA PC GAMERS — النسخة المحمولة (Portable USB Edition)
   www.ultrapcgamers.com  |  +971 56 510 4010
========================================================================

طريقة الاستخدام:
1. انسخ هذا المجلد بالكامل (UltraPCGamers_Portable) على الفلاشة (USB).
2. وصّل الفلاشة بجهاز العميل وشغّل: UltraPCGamers_Doctor.exe (بدون أي تثبيت).
3. لتجهيز التثبيت الأوفلاين على الفلاشة مرة واحدة:
   افتح تبويب "برامج الألعاب الأساسية" واضغط "تحميل حزمة أوفلاين للفلاشة (USB)"
   ليتم حفظ جميع ملفات DirectX و Visual C++ داخل مجلد OfflinePackages\.
4. تقارير العملاء (HTML) تُحفظ تلقائياً داخل مجلد Reports\ على الفلاشة بشعار ULTRA PC GAMERS.
5. إذا كان جهاز العميل لا يفتح أو يعاني من الشاشة الزرقاء (BSOD)،
   راجع مجلد UltraPCGamers_BootRescue لإنشاء فلاشة الإقلاع WinPE Bootable USB.
========================================================================
"@

# Remove legacy unbranded executable if present
$legacyExe = Join-Path $root 'GamingPCDoctor.exe'
if (Test-Path $legacyExe) { Remove-Item $legacyExe -Force }

$info = Get-Item $outExe
Write-Host "Build succeeded: $($info.FullName) ($([math]::Round($info.Length / 1KB, 1)) KB)" -ForegroundColor Green
