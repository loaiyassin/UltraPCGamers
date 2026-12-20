using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Text.RegularExpressions;
using GamingPCDoctor.Models;

namespace GamingPCDoctor.Services
{
    public class ErrorDiagnosticsService
    {
        public List<DiagnosticErrorEntry> CollectAllDiagnosticErrors(int daysBack)
        {
            List<DiagnosticErrorEntry> entries = new List<DiagnosticErrorEntry>();
            DateTime cutoff = DateTime.Now.AddDays(-daysBack);

            // 1. Application Crashes & Hangs (Event ID 1000, 1002 in Application log)
            ScanApplicationLog(entries, cutoff);

            // 2. System Hardware, GPU TDR, RAM/CPU WHEA, BSOD, Kernel-Power, Disk Errors
            ScanSystemLog(entries, cutoff);

            // 3. Active Device Manager Hardware/Driver Errors (Code 43, Code 28, etc.)
            ScanDeviceManagerErrors(entries);

            // Sort newest first
            entries.Sort(delegate(DiagnosticErrorEntry a, DiagnosticErrorEntry b)
            {
                return b.Timestamp.CompareTo(a.Timestamp);
            });

            return entries;
        }

        private void ScanApplicationLog(List<DiagnosticErrorEntry> entries, DateTime cutoff)
        {
            try
            {
                using (EventLog appLog = new EventLog("Application"))
                {
                    int inspected = 0;
                    int added = 0;
                    for (int i = appLog.Entries.Count - 1; i >= 0 && inspected < 2500 && added < 60; i--)
                    {
                        EventLogEntry e = appLog.Entries[i];
                        inspected++;
                        if (e.TimeGenerated < cutoff) break;

                        long eid = e.InstanceId & 0xFFFF;
                        string src = e.Source ?? "";

                        if (eid == 1000 && src.IndexOf("Application Error", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            DiagnosticErrorEntry item = ParseAppCrashEvent(e);
                            entries.Add(item);
                            added++;
                        }
                        else if (eid == 1002 && src.IndexOf("Application Hang", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            DiagnosticErrorEntry item = new DiagnosticErrorEntry();
                            item.Timestamp = e.TimeGenerated;
                            item.Category = "كراش/تجمد لعبة أو برنامج";
                            item.Severity = "تحذير";
                            item.Source = src;
                            item.EventId = 1002;
                            item.ComponentOrApp = ExtractFirstReplacement(e, "Application Hang");
                            item.FaultModuleOrCode = "AppHang (تجمد)";
                            item.DiagnosisArabic = "تجمد البرنامج/اللعبة وتوقف عن الاستجابة.";
                            item.RecommendedFixArabic = "افحص حرارة الكرت/المعالج، مساحة القرص، وتعريف كرت الشاشة وملفات DirectX.";
                            item.RawDetails = e.Message;
                            entries.Add(item);
                            added++;
                        }
                    }
                }
            }
            catch { }
        }

        private DiagnosticErrorEntry ParseAppCrashEvent(EventLogEntry e)
        {
            string appName = "Unknown App";
            string modName = "Unknown Module";
            string excCode = "";

            if (e.ReplacementStrings != null && e.ReplacementStrings.Length >= 7)
            {
                appName = e.ReplacementStrings[0];
                modName = e.ReplacementStrings[3];
                excCode = e.ReplacementStrings[6];
            }
            else if (!string.IsNullOrEmpty(e.Message))
            {
                Match mApp = Regex.Match(e.Message, @"application name:\s*([^\s,]+)", RegexOptions.IgnoreCase);
                if (mApp.Success) appName = mApp.Groups[1].Value;
                Match mMod = Regex.Match(e.Message, @"module name:\s*([^\s,]+)", RegexOptions.IgnoreCase);
                if (mMod.Success) modName = mMod.Groups[1].Value;
                Match mExc = Regex.Match(e.Message, @"0x[0-9a-fA-F]{8}");
                if (mExc.Success) excCode = mExc.Value;
            }

            DiagnosticErrorEntry item = new DiagnosticErrorEntry();
            item.Timestamp = e.TimeGenerated;
            item.Category = "كراش لعبة / برنامج";
            item.Severity = "خطأ";
            item.Source = e.Source;
            item.EventId = 1000;
            item.ComponentOrApp = appName;
            item.FaultModuleOrCode = string.Format("{0} ({1})", modName, excCode);
            item.RawDetails = e.Message;

            DiagnoseCrashSignature(modName, excCode, item);
            return item;
        }

        private void DiagnoseCrashSignature(string modName, string excCode, DiagnosticErrorEntry item)
        {
            string mod = (modName ?? "").ToLowerInvariant();
            string code = (excCode ?? "").ToLowerInvariant();

            if (mod.Contains("nv") && (mod.Contains("d3d") || mod.Contains("wgf") || mod.Contains("lddmkm") || mod.Contains("cuda") || mod.Contains("oglv")))
            {
                item.Category = "كرت الشاشة (GPU)";
                item.Severity = "حرج";
                item.DiagnosisArabic = "كراش مباشر في ملفات تعريف كرت الشاشة NVIDIA (" + modName + ").";
                item.RecommendedFixArabic = "أزل التعريف بأداة DDU وثبّت أحدث تعريف رسمي من NVIDIA، وافحص حرارة الكرت والباور سبلاي.";
            }
            else if (mod.Contains("amd") || mod.Contains("ati") || mod.Contains("radeon"))
            {
                item.Category = "كرت الشاشة (GPU)";
                item.Severity = "حرج";
                item.DiagnosisArabic = "كراش مباشر في ملفات تعريف كرت الشاشة AMD (" + modName + ").";
                item.RecommendedFixArabic = "استخدم DDU لإزالة التعريف وثبّت أحدث AMD Adrenalin، وتأكد من عدم وجود كسر سرعة غير مستقر.";
            }
            else if (mod.Contains("vcruntime") || mod.Contains("msvcp") || mod.Contains("msvcr") || mod.Contains("ucrtbase"))
            {
                item.DiagnosisArabic = "كراش بسبب نقص أو تلف مكتبات Microsoft Visual C++ Runtime.";
                item.RecommendedFixArabic = "من تبويب 'برامج الألعاب' ثبّت حزمة Visual C++ 2015-2022 (x64 & x86) وباقي الإصدارات الناقصة.";
            }
            else if (mod.Contains("d3d") || mod.Contains("dxgi") || mod.Contains("xinput") || mod.Contains("xaudio") || mod.Contains("vulkan"))
            {
                item.Category = "كرت الشاشة (GPU)";
                item.DiagnosisArabic = "كراش في مكتبات الرسوميات DirectX / Vulkan (" + modName + ").";
                item.RecommendedFixArabic = "ثبّت DirectX End-User Runtime (June 2010) وحدّث تعريف كرت الشاشة.";
            }
            else if (code == "0xc000007b")
            {
                item.DiagnosisArabic = "خطأ 0xc000007b الشهير: تعارض ملفات 32-bit/64-bit أو نقص Visual C++ / DirectX.";
                item.RecommendedFixArabic = "ثبّت جميع حزم Visual C++ (x86 + x64) و DirectX Runtime من تبويب 'برامج الألعاب'.";
            }
            else if (code == "0xc0000142")
            {
                item.DiagnosisArabic = "خطأ 0xc0000142: فشل تهيئة ملف DLL (غالباً ملف محذوف بواسطة مضاد الفيروسات أو نقص Visual C++).";
                item.RecommendedFixArabic = "افحص الحجر الصحي في Windows Defender + ثبّت حزم Visual C++ و DirectX.";
            }
            else if (code == "0xc0000005")
            {
                item.DiagnosisArabic = "خطأ Access Violation (0xc0000005): فشل وصول للذاكرة — شائع بسبب عدم استقرار الرام (XMP)، تعريف GPU، أو معالج Intel الجيل 13/14.";
                item.RecommendedFixArabic = "1) افحص استقرار الرام (جرب تعطيل XMP للاختبار) 2) حدّث تعريف كرت الشاشة والـ BIOS 3) تحقق من ملفات اللعبة.";
            }
            else if (code == "0x887a0005" || code == "0x887a0006" || code == "0x887a0007")
            {
                item.Category = "كرت الشاشة (GPU)";
                item.Severity = "حرج";
                item.DiagnosisArabic = "خطأ DXGI_ERROR_DEVICE_HUNG/REMOVED: توقف كرت الشاشة فجأة أثناء التشغيل.";
                item.RecommendedFixArabic = "افحص حرارة الكرت، كابلات الباور PCIe، أعد تثبيت تعريف GPU نظيف، وتأكد من عدم كسر السرعة.";
            }
            else if (code == "0xe0434352" || mod.Contains("clr.dll") || mod.Contains("coreclr"))
            {
                item.DiagnosisArabic = "كراش في بيئة .NET Runtime.";
                item.RecommendedFixArabic = "ثبّت .NET Desktop Runtime 6/8 وفعّل .NET Framework 3.5 من تبويب 'برامج الألعاب'.";
            }
            else
            {
                item.DiagnosisArabic = string.Format("توقف غير متوقع للتطبيق في الوحدة {0} برمز {1}.", modName, excCode);
                item.RecommendedFixArabic = "تأكد من اكتمال برامج الألعاب (VC++ / DirectX) وتحديث تعريف كرت الشاشة وسلامة ملفات اللعبة.";
            }
        }

        private void ScanSystemLog(List<DiagnosticErrorEntry> entries, DateTime cutoff)
        {
            try
            {
                using (EventLog sysLog = new EventLog("System"))
                {
                    int inspected = 0;
                    int added = 0;
                    for (int i = sysLog.Entries.Count - 1; i >= 0 && inspected < 3000 && added < 60; i--)
                    {
                        EventLogEntry e = sysLog.Entries[i];
                        inspected++;
                        if (e.TimeGenerated < cutoff) break;

                        long eid = e.InstanceId & 0xFFFF;
                        string src = e.Source ?? "";

                        // GPU Display Driver Reset (TDR - Event 4101)
                        if (eid == 4101 && src.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            DiagnosticErrorEntry item = new DiagnosticErrorEntry();
                            item.Timestamp = e.TimeGenerated;
                            item.Category = "كرت الشاشة (GPU)";
                            item.Severity = "حرج";
                            item.Source = src;
                            item.EventId = 4101;
                            item.ComponentOrApp = "Display Driver TDR Reset";
                            item.FaultModuleOrCode = ExtractFirstReplacement(e, "nvlddmkm / amdkmdag");
                            item.DiagnosisArabic = "توقف تعريف كرت الشاشة عن الاستجابة وتمت إعادة تشغيله (TDR) — سبب مباشر لإغلاق الألعاب فجأة!";
                            item.RecommendedFixArabic = "افحص حرارة كرت الشاشة، كابلات الطاقة (PCIe)، أعد تثبيت التعريف بـ DDU، واختبر الكرت تحت الضغط.";
                            item.RawDetails = e.Message;
                            entries.Add(item);
                            added++;
                        }
                        // WHEA-Logger Hardware Errors (CPU / RAM / Motherboard PCIe!)
                        else if (src.IndexOf("WHEA-Logger", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                 (eid == 18 || eid == 19 || eid == 20 || eid == 47 || eid == 17))
                        {
                            DiagnosticErrorEntry item = new DiagnosticErrorEntry();
                            item.Timestamp = e.TimeGenerated;
                            item.Category = "الرام / المعالج / اللوحة الأم (WHEA)";
                            item.Severity = "حرج";
                            item.Source = src;
                            item.EventId = (int)eid;
                            item.ComponentOrApp = (eid == 47) ? "RAM Memory Hardware Error" : (eid == 17 ? "PCIe / Motherboard Bus Error" : "CPU / RAM Hardware Error");
                            item.FaultModuleOrCode = "WHEA Event " + eid;
                            item.DiagnosisArabic = (eid == 47)
                                ? "خطأ هاردوير في الرامات (Memory Error)! يسبب كراش الألعاب والشاشة الزرقاء."
                                : (eid == 17
                                    ? "خطأ في ناقل PCIe على اللوحة الأم أو كرت الشاشة/NVMe."
                                    : "خطأ هاردوير WHEA في المعالج أو الرامات أو اللوحة الأم (فولتية/حرارة/XMP/تحديث BIOS).");
                            item.RecommendedFixArabic = "1) اختبر الرامات (شريحة واحدة في كل مرة + mdsched) 2) أوقف XMP/Overclock للاختبار 3) حدّث الـ BIOS 4) افحص حرارة المعالج واللوحة.";
                            item.RawDetails = e.Message;
                            entries.Add(item);
                            added++;
                        }
                        // Kernel-Power 41 (Unexpected Shutdown / PSU / Overheat / Crash)
                        else if (eid == 41 && src.IndexOf("Kernel-Power", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            DiagnosticErrorEntry item = new DiagnosticErrorEntry();
                            item.Timestamp = e.TimeGenerated;
                            item.Category = "اللوحة الأم / الطاقة (Power)";
                            item.Severity = "حرج";
                            item.Source = src;
                            item.EventId = 41;
                            item.ComponentOrApp = "Unexpected Reboot / Power Loss";
                            item.FaultModuleOrCode = "Kernel-Power 41";
                            item.DiagnosisArabic = "أُغلق الجهاز أو أعاد التشغيل فجأة بدون إيقاف سليم (باور سبلاي، حرارة زائدة، أو انهيار رام/كرت شاشة).";
                            item.RecommendedFixArabic = "افحص قدرة وجودة الباور سبلاي (PSU)، درجات الحرارة تحت الضغط، وثبات كابلات 24-pin و 8-pin CPU و PCIe.";
                            item.RawDetails = e.Message;
                            entries.Add(item);
                            added++;
                        }
                        // BugCheck / Blue Screen of Death (BSOD)
                        else if (eid == 1001 && src.IndexOf("BugCheck", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            DiagnosticErrorEntry item = new DiagnosticErrorEntry();
                            item.Timestamp = e.TimeGenerated;
                            item.Category = "الشاشة الزرقاء (BSOD)";
                            item.Severity = "حرج";
                            item.Source = src;
                            item.EventId = 1001;
                            item.ComponentOrApp = "Windows Blue Screen (BSOD)";
                            Match mCode = Regex.Match(e.Message ?? "", @"0x[0-9a-fA-F]{8}");
                            string stopCode = mCode.Success ? mCode.Value : "BugCheck";
                            item.FaultModuleOrCode = stopCode;
                            item.DiagnosisArabic = "حدثت شاشة زرقاء (BSOD) برمز " + stopCode + " — غالباً بسبب الرامات أو تعريف كرت الشاشة أو القرص أو الـ BIOS.";
                            item.RecommendedFixArabic = "افحص الرامات (Windows Memory Diagnostic)، حدّث تعريفات الشيبست وكرت الشاشة، وتأكد من آخر BIOS.";
                            item.RawDetails = e.Message;
                            entries.Add(item);
                            added++;
                        }
                        // Storage / NVMe / Disk I/O Errors
                        else if ((src.Equals("disk", StringComparison.OrdinalIgnoreCase) || src.IndexOf("stornvme", StringComparison.OrdinalIgnoreCase) >= 0 || src.Equals("nvme", StringComparison.OrdinalIgnoreCase)) &&
                                 (eid == 7 || eid == 11 || eid == 51 || eid == 129 || eid == 153))
                        {
                            DiagnosticErrorEntry item = new DiagnosticErrorEntry();
                            item.Timestamp = e.TimeGenerated;
                            item.Category = "التخزين (SSD/HDD)";
                            item.Severity = "تحذير";
                            item.Source = src;
                            item.EventId = (int)eid;
                            item.ComponentOrApp = "Storage Controller / Disk Error";
                            item.FaultModuleOrCode = src + " Event " + eid;
                            item.DiagnosisArabic = "خطأ قراءة/كتابة أو باد سيكتور في القرص الصلب أو NVMe — يسبب تلف ملفات الألعاب وكراش أثناء التحميل.";
                            item.RecommendedFixArabic = "افحص صحة القرص وحرارته، وتأكد من تثبيت كابل SATA أو شريحة M.2 جيداً، وجرب نقل اللعبة لقرص سليم.";
                            item.RawDetails = e.Message;
                            entries.Add(item);
                            added++;
                        }
                    }
                }
            }
            catch { }
        }

        private void ScanDeviceManagerErrors(List<DiagnosticErrorEntry> entries)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode, PNPDeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        int code = SystemInfoService.SafeInt(obj["ConfigManagerErrorCode"]);
                        if (code == 22) continue; // disabled intentionally
                        string name = SystemInfoService.SafeStr(obj["Name"]).Trim();
                        if (string.IsNullOrEmpty(name)) name = "Unknown Device";

                        DiagnosticErrorEntry item = new DiagnosticErrorEntry();
                        item.Timestamp = DateTime.Now;
                        item.Category = (name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         name.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0)
                                        ? "كرت الشاشة (GPU)" : "مدير الأجهزة (Device Manager)";
                        item.Severity = (code == 43) ? "حرج" : "خطأ";
                        item.Source = "Device Manager";
                        item.EventId = code;
                        item.ComponentOrApp = name;
                        item.FaultModuleOrCode = "Error Code " + code;
                        item.DiagnosisArabic = DriverScannerService.DecodeDeviceManagerError(code);
                        item.RecommendedFixArabic = "اذهب إلى تبويب 'التعريفات' واضغط بحث Windows Update أو ثبّت التعريف الرسمي للقطعة.";
                        item.RawDetails = "PNPDeviceID: " + SystemInfoService.SafeStr(obj["PNPDeviceID"]);
                        entries.Add(item);
                    }
                }
            }
            catch { }
        }

        private static string ExtractFirstReplacement(EventLogEntry e, string fallback)
        {
            if (e.ReplacementStrings != null && e.ReplacementStrings.Length > 0 && !string.IsNullOrWhiteSpace(e.ReplacementStrings[0]))
                return e.ReplacementStrings[0];
            return fallback;
        }
    }
}
