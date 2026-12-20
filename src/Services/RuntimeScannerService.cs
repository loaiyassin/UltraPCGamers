using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;
using GamingPCDoctor.Models;

namespace GamingPCDoctor.Services
{
    public class RuntimeScannerService
    {
        private class InstalledAppRecord
        {
            public string DisplayName;
            public string DisplayVersion;
        }

        public List<RuntimeItem> ScanGamingRuntimes()
        {
            List<InstalledAppRecord> installedApps = GetAllUninstallEntries();
            List<RuntimeItem> items = new List<RuntimeItem>();

            // 1. DirectX End-User Runtime (Legacy DX9/DX10/DX11 D3DX & XInput DLLs)
            items.Add(CheckDirectXLegacy());

            // 2. Visual C++ 2015-2022 (x64 & x86) - CRITICAL #1
            items.Add(CheckVcRedist("vc2022_x64", "Visual C++ 2015-2022 (x64)",
                "أساسي جداً لمعظم الألعاب الحديثة (يحل خطأ vcruntime140.dll و msvcp140.dll)",
                true, true, 14, installedApps,
                "https://aka.ms/vs/17/release/vc_redist.x64.exe",
                "Microsoft.VCRedist.2015+.x64",
                "vc_redist_2015_2022_x64.exe",
                "/install /quiet /norestart"));

            items.Add(CheckVcRedist("vc2022_x86", "Visual C++ 2015-2022 (x86)",
                "مطلوب للألعاب واللانشرات 32-bit (يحل خطأ 0xc000007b)",
                true, false, 14, installedApps,
                "https://aka.ms/vs/17/release/vc_redist.x86.exe",
                "Microsoft.VCRedist.2015+.x86",
                "vc_redist_2015_2022_x86.exe",
                "/install /quiet /norestart"));

            // 3. Visual C++ 2013 (x64 & x86)
            items.Add(CheckVcRedist("vc2013_x64", "Visual C++ 2013 (x64)",
                "مطلوب لألعاب 2014-2019 (مثل GTA V و Witcher 3 و FIFA)",
                true, true, 12, installedApps,
                "https://aka.ms/highdpimfc2013x64enu",
                "Microsoft.VCRedist.2013.x64",
                "vc_redist_2013_x64.exe",
                "/install /quiet /norestart"));

            items.Add(CheckVcRedist("vc2013_x86", "Visual C++ 2013 (x86)",
                "مطلوب لألعاب 32-bit المبنية على C++ 2013 (msvcr120.dll)",
                true, false, 12, installedApps,
                "https://aka.ms/highdpimfc2013x86enu",
                "Microsoft.VCRedist.2013.x86",
                "vc_redist_2013_x86.exe",
                "/install /quiet /norestart"));

            // 4. Visual C++ 2012 (x64 & x86)
            items.Add(CheckVcRedist("vc2012_x64", "Visual C++ 2012 (x64)",
                "مطلوب لعدد كبير من الألعاب الكلاسيكية (msvcr110.dll)",
                true, true, 11, installedApps,
                "https://download.microsoft.com/download/1/6/B/16B06F60-3B20-4FF2-B699-5E9B7962F9AE/VSU_4/vcredist_x64.exe",
                "Microsoft.VCRedist.2012.x64",
                "vc_redist_2012_x64.exe",
                "/install /quiet /norestart"));

            items.Add(CheckVcRedist("vc2012_x86", "Visual C++ 2012 (x86)",
                "مطلوب للألعاب 32-bit المبنية على C++ 2012",
                true, false, 11, installedApps,
                "https://download.microsoft.com/download/1/6/B/16B06F60-3B20-4FF2-B699-5E9B7962F9AE/VSU_4/vcredist_x86.exe",
                "Microsoft.VCRedist.2012.x86",
                "vc_redist_2012_x86.exe",
                "/install /quiet /norestart"));

            // 5. Visual C++ 2010 SP1 (x64 & x86)
            items.Add(CheckVcRedist("vc2010_x64", "Visual C++ 2010 SP1 (x64)",
                "مطلوب للألعاب القديمة والـ Mods (msvcr100.dll)",
                true, true, 10, installedApps,
                "https://download.microsoft.com/download/1/6/5/165255E7-1014-4D0A-B094-B6A430A6BFFC/vcredist_x64.exe",
                "Microsoft.VCRedist.2010.x64",
                "vc_redist_2010_x64.exe",
                "/q /norestart"));

            items.Add(CheckVcRedist("vc2010_x86", "Visual C++ 2010 SP1 (x86)",
                "مطلوب لألعاب 2010-2015 الكلاسيكية (msvcr100.dll x86)",
                true, false, 10, installedApps,
                "https://download.microsoft.com/download/1/6/5/165255E7-1014-4D0A-B094-B6A430A6BFFC/vcredist_x86.exe",
                "Microsoft.VCRedist.2010.x86",
                "vc_redist_2010_x86.exe",
                "/q /norestart"));

            // 6. Visual C++ 2008 SP1 (x64 & x86)
            items.Add(CheckVcRedist("vc2008_x64", "Visual C++ 2008 SP1 (x64)",
                "مطلوب لألعاب قديمة وبعض محركات الألعاب",
                false, true, 9, installedApps,
                "https://download.microsoft.com/download/5/D/8/5D8C65CB-C849-4025-8E95-C3966CAFD8AE/vcredist_x64.exe",
                "Microsoft.VCRedist.2008.x64",
                "vc_redist_2008_x64.exe",
                "/q"));

            items.Add(CheckVcRedist("vc2008_x86", "Visual C++ 2008 SP1 (x86)",
                "مطلوب لألعاب قديمة (مثل PES / Assassin's Creed القديمة)",
                false, false, 9, installedApps,
                "https://download.microsoft.com/download/5/D/8/5D8C65CB-C849-4025-8E95-C3966CAFD8AE/vcredist_x86.exe",
                "Microsoft.VCRedist.2008.x86",
                "vc_redist_2008_x86.exe",
                "/q"));

            // 7. Visual C++ 2005 SP1 (x64 & x86)
            items.Add(CheckVcRedist("vc2005_x64", "Visual C++ 2005 SP1 (x64)",
                "مطلوب لألعاب كلاسيكية نادرة",
                false, true, 8, installedApps,
                "https://download.microsoft.com/download/8/B/4/8B42259F-5D70-43F4-AC2E-4B208FD8D66A/vcredist_x64.EXE",
                "Microsoft.VCRedist.2005.x64",
                "vc_redist_2005_x64.exe",
                "/q"));

            items.Add(CheckVcRedist("vc2005_x86", "Visual C++ 2005 SP1 (x86)",
                "مطلوب لألعاب كلاسيكية 32-bit",
                false, false, 8, installedApps,
                "https://download.microsoft.com/download/8/B/4/8B42259F-5D70-43F4-AC2E-4B208FD8D66A/vcredist_x86.EXE",
                "Microsoft.VCRedist.2005.x86",
                "vc_redist_2005_x86.exe",
                "/q"));

            // 8. .NET Framework 3.5 (Windows Feature)
            items.Add(CheckDotNet35());

            // 9. .NET Desktop Runtime 8.0 (x64)
            items.Add(CheckDotNetDesktop("dotnet8_x64", ".NET Desktop Runtime 8.0 (x64)", "8.",
                "مطلوب لأدوات ولانشرات الألعاب الحديثة والمودات",
                true, installedApps,
                "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe",
                "Microsoft.DotNet.DesktopRuntime.8",
                "windowsdesktop-runtime-8-x64.exe",
                "/install /quiet /norestart"));

            // 10. .NET Desktop Runtime 6.0 (x64)
            items.Add(CheckDotNetDesktop("dotnet6_x64", ".NET Desktop Runtime 6.0 (x64)", "6.",
                "مطلوب للانشرات وبرامج مساعدة الألعاب المبنية على .NET 6",
                false, installedApps,
                "https://aka.ms/dotnet/6.0/windowsdesktop-runtime-win-x64.exe",
                "Microsoft.DotNet.DesktopRuntime.6",
                "windowsdesktop-runtime-6-x64.exe",
                "/install /quiet /norestart"));

            // 11. OpenAL
            items.Add(CheckOpenAL());

            // 12. NVIDIA PhysX System Software
            items.Add(CheckPhysX(installedApps));

            // 13. Vulkan Runtime
            items.Add(CheckVulkan());

            // 14. Microsoft Edge WebView2 Runtime (needed by EA App, Xbox App, Epic, Ubisoft)
            items.Add(CheckWebView2(installedApps));

            return items;
        }

        private RuntimeItem CheckDirectXLegacy()
        {
            string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string sysWow = Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);

            string[] requiredDlls = new string[] {
                "d3dx9_43.dll",
                "d3dx10_43.dll",
                "d3dx11_43.dll",
                "xinput1_3.dll",
                "XAudio2_7.dll",
                "D3DCompiler_43.dll"
            };

            List<string> missing = new List<string>();
            foreach (string dll in requiredDlls)
            {
                bool in64 = File.Exists(Path.Combine(sys32, dll));
                bool in32 = string.IsNullOrEmpty(sysWow) || !Directory.Exists(sysWow) || File.Exists(Path.Combine(sysWow, dll));
                if (!in64 || !in32)
                {
                    missing.Add(dll);
                }
            }

            RuntimeItem item = new RuntimeItem();
            item.Id = "directx_legacy";
            item.Name = "DirectX End-User Runtime (June 2010 / DX9-11 DLLs)";
            item.Category = "DirectX";
            item.PurposeArabic = "أهم حزمة للألعاب! ويندوز 10/11 لا يحتوي ملفات d3dx9_43.dll و xinput1_3.dll ونقصها يسبب كراش فوري";
            item.IsCriticalForGaming = true;
            item.IsInstalled = missing.Count == 0;
            item.InstalledVersion = item.IsInstalled ? "مكتمل (x64 & x86)" : string.Format("ناقص {0} ملفات DLL", missing.Count);
            item.Status = item.IsInstalled ? CheckStatus.Ok : CheckStatus.Missing;
            item.DirectUrl = "https://download.microsoft.com/download/1/7/1/1718CCC4-6315-4D8E-9543-8E28A4E18C4C/dxwebsetup.exe";
            item.WingetId = "Microsoft.DirectX";
            item.OfflineFileName = "dxwebsetup.exe";
            item.SilentArgs = "/Q";
            item.Details = item.IsInstalled ? "جميع ملفات DirectX 9/10/11/XInput موجودة." : "الملفات الناقصة: " + string.Join(", ", missing.ToArray());
            return item;
        }

        private RuntimeItem CheckVcRedist(string id, string name, string purpose, bool critical, bool is64, int majorVer,
            List<InstalledAppRecord> installedApps, string directUrl, string wingetId, string offlineFile, string silentArgs)
        {
            bool found = false;
            string foundVer = "";

            // Check modern registry key for VC++ 2015-2022 (major 14)
            if (majorVer == 14)
            {
                string subKey = is64
                    ? @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64"
                    : @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x86";
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(subKey))
                    {
                        if (rk != null)
                        {
                            object inst = rk.GetValue("Installed");
                            if (inst != null && Convert.ToInt32(inst) == 1)
                            {
                                found = true;
                                foundVer = SystemInfoService.SafeStr(rk.GetValue("Version"));
                                // Verify minimum modern 14.3x+ version
                                object minor = rk.GetValue("Minor");
                                if (minor != null && Convert.ToInt32(minor) < 30)
                                {
                                    found = false; // outdated VC++ 2015/2017/2019 — needs 2022 update!
                                    foundVer += " (قديم - يحتاج تحديث)";
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            // Fallback / standard check via Uninstall entries
            if (!found)
            {
                string yearKeyword = "";
                if (majorVer == 14) yearKeyword = "2015";
                else if (majorVer == 12) yearKeyword = "2013";
                else if (majorVer == 11) yearKeyword = "2012";
                else if (majorVer == 10) yearKeyword = "2010";
                else if (majorVer == 9) yearKeyword = "2008";
                else if (majorVer == 8) yearKeyword = "2005";

                string archKeyword = is64 ? "x64" : "x86";
                foreach (InstalledAppRecord app in installedApps)
                {
                    if (string.IsNullOrEmpty(app.DisplayName)) continue;
                    string dn = app.DisplayName.ToLowerInvariant();
                    if (dn.Contains("visual c++") && dn.Contains(yearKeyword) &&
                        (dn.Contains(archKeyword) || (!is64 && !dn.Contains("x64") && !dn.Contains("64-bit"))))
                    {
                        if (majorVer == 14)
                        {
                            // For 14, require at least 2022 or version >= 14.30
                            if (dn.Contains("2022") || (app.DisplayVersion != null && app.DisplayVersion.StartsWith("14.3")) || (app.DisplayVersion != null && app.DisplayVersion.StartsWith("14.4")))
                            {
                                found = true;
                                foundVer = app.DisplayVersion;
                                break;
                            }
                        }
                        else
                        {
                            found = true;
                            foundVer = app.DisplayVersion;
                            break;
                        }
                    }
                }
            }

            // Extra DLL sanity check for VC++ 2015-2022
            if (found && majorVer == 14)
            {
                string folder = is64
                    ? Environment.GetFolderPath(Environment.SpecialFolder.System)
                    : Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);
                if (!File.Exists(Path.Combine(folder, "vcruntime140.dll")) || !File.Exists(Path.Combine(folder, "msvcp140.dll")))
                {
                    found = false;
                    foundVer = "ملفات DLL تالفة/ناقصة";
                }
            }

            RuntimeItem item = new RuntimeItem();
            item.Id = id;
            item.Name = name;
            item.Category = "Visual C++";
            item.PurposeArabic = purpose;
            item.IsCriticalForGaming = critical;
            item.IsInstalled = found;
            item.InstalledVersion = found ? (string.IsNullOrEmpty(foundVer) ? "مثبت" : foundVer) : (string.IsNullOrEmpty(foundVer) ? "غير مثبت" : foundVer);
            item.Status = found ? CheckStatus.Ok : (critical ? CheckStatus.Missing : CheckStatus.Warning);
            item.DirectUrl = directUrl;
            item.WingetId = wingetId;
            item.OfflineFileName = offlineFile;
            item.SilentArgs = silentArgs;
            item.Details = found ? "مثبت وسليم." : "ينصح بتثبيته لمنع كراش نقص ملفات DLL.";
            return item;
        }

        private RuntimeItem CheckDotNet35()
        {
            bool found = false;
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5"))
                {
                    if (rk != null)
                    {
                        object inst = rk.GetValue("Install");
                        if (inst != null && Convert.ToInt32(inst) == 1) found = true;
                    }
                }
            }
            catch { }

            RuntimeItem item = new RuntimeItem();
            item.Id = "dotnet35";
            item.Name = ".NET Framework 3.5 (Windows Feature)";
            item.Category = ".NET";
            item.PurposeArabic = "مطلوب لتشغيل كثير من الألعاب القديمة والـ Mods والأدوات";
            item.IsCriticalForGaming = true;
            item.IsInstalled = found;
            item.InstalledVersion = found ? "مفعل (3.5)" : "غير مفعل";
            item.Status = found ? CheckStatus.Ok : CheckStatus.Missing;
            item.IsDismFeature = true;
            item.DismFeatureName = "NetFx3";
            item.Details = found ? "مفعل في ميزات ويندوز." : "سيتم تفعيله رسمياً عبر DISM من ويندوز.";
            return item;
        }

        private RuntimeItem CheckDotNetDesktop(string id, string name, string majorPrefix, string purpose, bool critical,
            List<InstalledAppRecord> installedApps, string directUrl, string wingetId, string offlineFile, string silentArgs)
        {
            bool found = false;
            string ver = "";

            // Check filesystem C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App
            try
            {
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                string sharedDir = Path.Combine(pf, "dotnet", "shared", "Microsoft.WindowsDesktop.App");
                if (Directory.Exists(sharedDir))
                {
                    foreach (string dir in Directory.GetDirectories(sharedDir))
                    {
                        string folderName = Path.GetFileName(dir);
                        if (folderName != null && folderName.StartsWith(majorPrefix))
                        {
                            found = true;
                            ver = folderName;
                        }
                    }
                }
            }
            catch { }

            if (!found)
            {
                foreach (InstalledAppRecord app in installedApps)
                {
                    if (string.IsNullOrEmpty(app.DisplayName)) continue;
                    string dn = app.DisplayName.ToLowerInvariant();
                    if (dn.Contains("windows desktop runtime") && dn.Contains(majorPrefix) && dn.Contains("x64"))
                    {
                        found = true;
                        ver = app.DisplayVersion;
                        break;
                    }
                }
            }

            RuntimeItem item = new RuntimeItem();
            item.Id = id;
            item.Name = name;
            item.Category = ".NET";
            item.PurposeArabic = purpose;
            item.IsCriticalForGaming = critical;
            item.IsInstalled = found;
            item.InstalledVersion = found ? ver : "غير مثبت";
            item.Status = found ? CheckStatus.Ok : (critical ? CheckStatus.Missing : CheckStatus.Warning);
            item.DirectUrl = directUrl;
            item.WingetId = wingetId;
            item.OfflineFileName = offlineFile;
            item.SilentArgs = silentArgs;
            item.Details = found ? "مثبت." : "مهم للأدوات واللانشرات الحديثة.";
            return item;
        }

        private RuntimeItem CheckOpenAL()
        {
            string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string sysWow = Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);
            bool found = File.Exists(Path.Combine(sys32, "OpenAL32.dll")) ||
                         (!string.IsNullOrEmpty(sysWow) && File.Exists(Path.Combine(sysWow, "OpenAL32.dll")));

            RuntimeItem item = new RuntimeItem();
            item.Id = "openal";
            item.Name = "OpenAL Audio Runtime";
            item.Category = "Gaming Audio";
            item.PurposeArabic = "مطلوب لصوت ألعاب كثيرة (عدم وجوده يسبب كراش OpenAL32.dll)";
            item.IsCriticalForGaming = true;
            item.IsInstalled = found;
            item.InstalledVersion = found ? "مثبت (OpenAL32.dll)" : "غير مثبت";
            item.Status = found ? CheckStatus.Ok : CheckStatus.Missing;
            item.DirectUrl = "https://www.openal.org/downloads/oalinst.zip";
            item.OfflineFileName = "oalinst.zip";
            item.IsZipInstaller = true;
            item.ZipExeName = "oalinst.exe";
            item.SilentArgs = "/s";
            item.Details = found ? "ملف OpenAL32.dll موجود." : "غير موجود في مجلد النظام.";
            return item;
        }

        private RuntimeItem CheckPhysX(List<InstalledAppRecord> installedApps)
        {
            bool found = false;
            string ver = "";
            foreach (InstalledAppRecord app in installedApps)
            {
                if (string.IsNullOrEmpty(app.DisplayName)) continue;
                if (app.DisplayName.ToLowerInvariant().Contains("nvidia physx"))
                {
                    found = true;
                    ver = app.DisplayVersion;
                    break;
                }
            }

            RuntimeItem item = new RuntimeItem();
            item.Id = "physx";
            item.Name = "NVIDIA PhysX System Software";
            item.Category = "Gaming Physics";
            item.PurposeArabic = "مطلوب لألعاب Unreal Engine (مثل Batman, Metro, Borderlands, Mafia) حتى لو كرت الشاشة AMD";
            item.IsCriticalForGaming = true;
            item.IsInstalled = found;
            item.InstalledVersion = found ? (string.IsNullOrEmpty(ver) ? "مثبت" : ver) : "غير مثبت";
            item.Status = found ? CheckStatus.Ok : CheckStatus.Missing;
            item.DirectUrl = "https://us.download.nvidia.com/Windows/9.23.1019/PhysX_9.23.1019_SystemSoftware.exe";
            item.WingetId = "Nvidia.PhysX";
            item.OfflineFileName = "PhysX_SystemSoftware.exe";
            item.SilentArgs = "/quiet /norestart";
            item.Details = found ? "مثبت." : "مهم لمنع توقف ألعاب Unreal Engine عند الفتح.";
            return item;
        }

        private RuntimeItem CheckVulkan()
        {
            string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            bool found = File.Exists(Path.Combine(sys32, "vulkan-1.dll"));

            RuntimeItem item = new RuntimeItem();
            item.Id = "vulkan";
            item.Name = "Vulkan Runtime (vulkan-1.dll)";
            item.Category = "Graphics API";
            item.PurposeArabic = "مطلوب لألعاب Vulkan مثل RDR2 و Doom و Baldur's Gate 3 و CS2 (يُثبت تلقائياً مع تعريف كرت الشاشة)";
            item.IsCriticalForGaming = true;
            item.IsInstalled = found;
            item.InstalledVersion = found ? "مثبت (vulkan-1.dll)" : "غير موجود";
            item.Status = found ? CheckStatus.Ok : CheckStatus.Missing;
            item.DirectUrl = "https://sdk.lunarg.com/sdk/download/latest/windows/vulkan-runtime.exe";
            item.OfflineFileName = "vulkan-runtime.exe";
            item.SilentArgs = "/S";
            item.Details = found ? "مكتبة Vulkan موجودة." : "نقصها يدل غالباً على أن تعريف كرت الشاشة غير مثبت بشكل صحيح.";
            return item;
        }

        private RuntimeItem CheckWebView2(List<InstalledAppRecord> installedApps)
        {
            bool found = false;
            string ver = "";
            string[] keys = new string[] {
                @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
                @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
            };

            foreach (string k in keys)
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(k))
                    {
                        if (rk != null)
                        {
                            string pv = SystemInfoService.SafeStr(rk.GetValue("pv"));
                            if (!string.IsNullOrEmpty(pv) && pv != "0.0.0.0")
                            {
                                found = true;
                                ver = pv;
                                break;
                            }
                        }
                    }
                }
                catch { }
            }

            if (!found)
            {
                foreach (InstalledAppRecord app in installedApps)
                {
                    if (!string.IsNullOrEmpty(app.DisplayName) && app.DisplayName.ToLowerInvariant().Contains("webview2"))
                    {
                        found = true;
                        ver = app.DisplayVersion;
                        break;
                    }
                }
            }

            RuntimeItem item = new RuntimeItem();
            item.Id = "webview2";
            item.Name = "Microsoft Edge WebView2 Runtime";
            item.Category = "Game Launchers";
            item.PurposeArabic = "مطلوب لتشغيل لانشرات EA App و Xbox و Ubisoft و Epic بدون شاشة سوداء أو كراش";
            item.IsCriticalForGaming = true;
            item.IsInstalled = found;
            item.InstalledVersion = found ? ver : "غير مثبت";
            item.Status = found ? CheckStatus.Ok : CheckStatus.Missing;
            item.DirectUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
            item.WingetId = "Microsoft.EdgeWebView2Runtime";
            item.OfflineFileName = "MicrosoftEdgeWebview2Setup.exe";
            item.SilentArgs = "/silent /install";
            item.Details = found ? "مثبت." : "مهم لمنع تعليق لانشرات الألعاب.";
            return item;
        }

        private List<InstalledAppRecord> GetAllUninstallEntries()
        {
            List<InstalledAppRecord> list = new List<InstalledAppRecord>();
            string[] roots = new string[] {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };

            foreach (string root in roots)
            {
                ReadUninstallHive(Registry.LocalMachine, root, list);
            }
            ReadUninstallHive(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", list);
            return list;
        }

        private void ReadUninstallHive(RegistryKey hive, string path, List<InstalledAppRecord> list)
        {
            try
            {
                using (RegistryKey key = hive.OpenSubKey(path))
                {
                    if (key == null) return;
                    foreach (string subName in key.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey sub = key.OpenSubKey(subName))
                            {
                                if (sub == null) continue;
                                string dn = SystemInfoService.SafeStr(sub.GetValue("DisplayName"));
                                if (!string.IsNullOrEmpty(dn))
                                {
                                    InstalledAppRecord rec = new InstalledAppRecord();
                                    rec.DisplayName = dn;
                                    rec.DisplayVersion = SystemInfoService.SafeStr(sub.GetValue("DisplayVersion"));
                                    list.Add(rec);
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }
    }
}
