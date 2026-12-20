using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using GamingPCDoctor.Models;

namespace GamingPCDoctor.Services
{
    public class OfflineWindowsTarget
    {
        public string DriveRoot { get; set; }     // e.g. "C:\" or "D:\"
        public string Label { get; set; }
        public double FreeGB { get; set; }
        public double TotalGB { get; set; }
        public int MinidumpCount { get; set; }
        public bool HasSystemEvtx { get; set; }
        public bool IsCurrentLiveOs { get; set; }

        public override string ToString()
        {
            return string.Format("{0} ({1}) — متاح {2}GB | ملفات Minidump: {3}{4}",
                DriveRoot,
                string.IsNullOrEmpty(Label) ? "Windows" : Label,
                FreeGB,
                MinidumpCount,
                IsCurrentLiveOs ? " [النظام الحالي]" : " [نظام أوفلاين / مستهدف للإنقاذ]");
        }
    }

    public class BsodFinding
    {
        public DateTime Timestamp { get; set; }
        public string SourceType { get; set; }    // Minidump File / Offline System.evtx
        public string StopCode { get; set; }
        public string StopName { get; set; }
        public string FileOrEvent { get; set; }
        public string DiagnosisArabic { get; set; }
        public string FixStepsArabic { get; set; }
        public string RawText { get; set; }
    }

    public class OfflineDriverFile
    {
        public string FileName { get; set; }
        public string FullPath { get; set; }
        public string Company { get; set; }
        public string Description { get; set; }
        public DateTime LastModified { get; set; }
        public bool IsDisabled { get; set; }
    }

    public class BootRescueService
    {
        public static bool ForceBootModeFlag { get; set; }

        public static bool IsRunningInWinPE()
        {
            if (ForceBootModeFlag) return true;
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\MiniNT"))
                {
                    if (rk != null) return true;
                }
            }
            catch { }

            try
            {
                string sysDir = Environment.SystemDirectory ?? "";
                if (sysDir.StartsWith("X:\\", StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }

            return false;
        }

        public List<OfflineWindowsTarget> DetectWindowsTargets()
        {
            List<OfflineWindowsTarget> list = new List<OfflineWindowsTarget>();
            string currentRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            bool inPe = IsRunningInWinPE();

            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (!d.IsReady) continue;
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                    string root = d.RootDirectory.FullName;

                    // In WinPE, skip X:\ RAM drive as repair target
                    if (inPe && root.StartsWith("X:\\", StringComparison.OrdinalIgnoreCase)) continue;

                    string kernel = Path.Combine(root, "Windows", "System32", "ntoskrnl.exe");
                    if (!File.Exists(kernel)) continue;

                    OfflineWindowsTarget t = new OfflineWindowsTarget();
                    t.DriveRoot = root;
                    t.Label = d.VolumeLabel;
                    t.FreeGB = Math.Round(d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 1);
                    t.TotalGB = Math.Round(d.TotalSize / (1024.0 * 1024.0 * 1024.0), 1);
                    t.IsCurrentLiveOs = !inPe && string.Equals(root, currentRoot, StringComparison.OrdinalIgnoreCase);

                    string mdDir = Path.Combine(root, "Windows", "Minidump");
                    if (Directory.Exists(mdDir))
                    {
                        try { t.MinidumpCount = Directory.GetFiles(mdDir, "*.dmp").Length; } catch { }
                    }
                    if (File.Exists(Path.Combine(root, "Windows", "MEMORY.DMP"))) t.MinidumpCount++;

                    t.HasSystemEvtx = File.Exists(Path.Combine(root, "Windows", "System32", "winevt", "Logs", "System.evtx"));
                    list.Add(t);
                }
            }
            catch { }

            return list;
        }

        public List<BsodFinding> AnalyzeTargetBsods(string targetDriveRoot)
        {
            List<BsodFinding> results = new List<BsodFinding>();
            if (string.IsNullOrEmpty(targetDriveRoot)) return results;

            // 1. Parse Offline System.evtx (works even on dead/unbootable Windows inside WinPE!)
            string evtxPath = Path.Combine(targetDriveRoot, "Windows", "System32", "winevt", "Logs", "System.evtx");
            if (File.Exists(evtxPath))
            {
                ReadOfflineEvtxBsods(evtxPath, results);
            }

            // 2. Inspect Minidump (*.dmp) and MEMORY.DMP files
            string mdDir = Path.Combine(targetDriveRoot, "Windows", "Minidump");
            if (Directory.Exists(mdDir))
            {
                try
                {
                    string[] dmps = Directory.GetFiles(mdDir, "*.dmp");
                    foreach (string f in dmps)
                    {
                        results.Add(InspectDumpFile(f));
                    }
                }
                catch { }
            }

            string memDmp = Path.Combine(targetDriveRoot, "Windows", "MEMORY.DMP");
            if (File.Exists(memDmp))
            {
                results.Add(InspectDumpFile(memDmp));
            }

            results.Sort(delegate(BsodFinding a, BsodFinding b)
            {
                return b.Timestamp.CompareTo(a.Timestamp);
            });

            return results;
        }

        private void ReadOfflineEvtxBsods(string evtxPath, List<BsodFinding> results)
        {
            try
            {
                // XPath query targeting BSOD BugCheck (1001), Kernel-Power (41), WHEA (17,18,19,20,47), Display TDR (4101)
                string xpath = "*[System[(EventID=1001 and Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting' or @Name='BugCheck']) or (EventID=41 and Provider[@Name='Microsoft-Windows-Kernel-Power']) or (EventID=4101 and Provider[@Name='Display']) or (Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=17 or EventID=18 or EventID=19 or EventID=20 or EventID=47))]]";
                EventLogQuery q = new EventLogQuery(evtxPath, PathType.FilePath, xpath);
                q.ReverseDirection = true;

                using (EventLogReader reader = new EventLogReader(q))
                {
                    int max = 45;
                    int count = 0;
                    EventRecord rec;
                    while ((rec = reader.ReadEvent()) != null && count < max)
                    {
                        using (rec)
                        {
                            count++;
                            string desc = "";
                            try { desc = rec.FormatDescription() ?? ""; } catch { desc = rec.ToXml(); }
                            DateTime ts = rec.TimeCreated.HasValue ? rec.TimeCreated.Value : DateTime.Now;
                            int eid = rec.Id;
                            string prov = rec.ProviderName ?? "";

                            BsodFinding f = new BsodFinding();
                            f.Timestamp = ts;
                            f.SourceType = "Offline System.evtx";
                            f.FileOrEvent = string.Format("{0} (Event {1})", prov, eid);
                            f.RawText = desc;

                            if (eid == 1001)
                            {
                                Match m = Regex.Match(desc, @"0x[0-9a-fA-F]{8}");
                                string code = m.Success ? m.Value.ToLowerInvariant() : "0x00000000";
                                f.StopCode = code;
                                TranslateStopCode(code, f);
                            }
                            else if (eid == 41)
                            {
                                f.StopCode = "Kernel-Power 41";
                                f.StopName = "UNEXPECTED_SHUTDOWN";
                                f.DiagnosisArabic = "انطفاء أو إعادة تشغيل مفاجئة للجهاز قبل إغلاق النظام (باور سبلاي، حرارة، أو شاشة زرقاء فورية).";
                                f.FixStepsArabic = "افحص الباور سبلاي (PSU)، حرارة المعالج وكرت الشاشة، واستقرار الرامات (أوقف XMP للاختبار).";
                            }
                            else if (eid == 4101)
                            {
                                f.StopCode = "GPU TDR 4101";
                                f.StopName = "DISPLAY_DRIVER_RESET";
                                f.DiagnosisArabic = "توقف تعريف كرت الشاشة عن الاستجابة وتمت إعادة تعيينه.";
                                f.FixStepsArabic = "فعّل الوضع الآمن (Safe Mode) ثم استخدم DDU لإزالة تعريف كرت الشاشة وإعادة تثبيته + افحص حرارة الكرت.";
                            }
                            else
                            {
                                f.StopCode = "WHEA " + eid;
                                f.StopName = "HARDWARE_ERROR";
                                f.DiagnosisArabic = "خطأ هاردوير WHEA مسجل على القرص في المعالج أو الرام أو اللوحة الأم!";
                                f.FixStepsArabic = "1) أوقف XMP/Overclock من الـ BIOS 2) اختبر شريحة رام واحدة في كل مرة 3) حدّث الـ BIOS.";
                            }

                            results.Add(f);
                        }
                    }
                }
            }
            catch { }
        }

        private BsodFinding InspectDumpFile(string filePath)
        {
            FileInfo fi = new FileInfo(filePath);
            BsodFinding f = new BsodFinding();
            f.Timestamp = fi.LastWriteTime;
            f.SourceType = "BSOD Dump File";
            f.FileOrEvent = fi.Name + string.Format(" ({0} KB)", Math.Round(fi.Length / 1024.0, 0));
            f.StopCode = "Minidump";
            f.StopName = "CRASH_DUMP";
            f.RawText = "Path: " + filePath;

            // Try reading standard 64-bit Kernel Dump Header (PAGEDU64 -> BugCheckCode at offset 0x38)
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length >= 0x40)
                    {
                        byte[] hdr = new byte[0x40];
                        fs.Read(hdr, 0, hdr.Length);
                        string sig = Encoding.ASCII.GetString(hdr, 0, 8);
                        if (sig == "PAGEDU64")
                        {
                            uint bugCode = BitConverter.ToUInt32(hdr, 0x38);
                            if (bugCode > 0 && bugCode < 0x1000000)
                            {
                                string hex = string.Format("0x{0:x8}", bugCode);
                                f.StopCode = hex;
                                TranslateStopCode(hex, f);
                                return f;
                            }
                        }
                        else if (sig.StartsWith("MDMP"))
                        {
                            f.StopName = "MINIDUMP (MDMP)";
                        }
                    }
                }
            }
            catch { }

            f.DiagnosisArabic = "ملف كراش شاشة زرقاء (BSOD Dump) مسجل على القرص — راجع سطر BugCheck المطابق بالتاريخ في الجدول لمعرفة رمز الخطأ الدقيق.";
            f.FixStepsArabic = "تحقق من رمز BugCheck بالتاريخ نفسه أو افحص آخر تعريفات .sys المثبتة بالأسفل.";
            return f;
        }

        public static void TranslateStopCode(string hexCode, BsodFinding target)
        {
            string c = (hexCode ?? "").ToLowerInvariant();
            if (c.EndsWith("0116"))
            {
                target.StopName = "VIDEO_TDR_FAILURE";
                target.DiagnosisArabic = "شاشة زرقاء بسبب كرت الشاشة (GPU) — فشل الكرت في الاستجابة للتعريف.";
                target.FixStepsArabic = "1) اضغط 'تفعيل الوضع الآمن' وأعد التشغيل 2) أزل التعريف بـ DDU 3) افحص حرارة الكرت وكابل PCIe.";
            }
            else if (c.EndsWith("0119"))
            {
                target.StopName = "VIDEO_SCHEDULER_INTERNAL_ERROR";
                target.DiagnosisArabic = "خطأ داخلي في جدولة كرت الشاشة أو تلف تعريف GPU / VRAM.";
                target.FixStepsArabic = "أعد تثبيت تعريف كرت الشاشة نظيفاً عبر DDU واختبر الكرت.";
            }
            else if (c.EndsWith("001a"))
            {
                target.StopName = "MEMORY_MANAGEMENT";
                target.DiagnosisArabic = "شاشة زرقاء بسبب الرامات (RAM) أو عدم استقرار XMP/EXPO أو عطل في شريحة رام.";
                target.FixStepsArabic = "1) أطفئ XMP من الـ BIOS 2) اختبر شريحة رام واحدة في كل مرة 3) نظف مداخل الرام وافحصها بـ MemTest / mdsched.";
            }
            else if (c.EndsWith("0124"))
            {
                target.StopName = "WHEA_UNCORRECTABLE_ERROR";
                target.DiagnosisArabic = "خطأ هاردوير حرج في المعالج (CPU) أو الرام أو اللوحة الأم (غالباً حرارة أو فولتية أو BIOS قديم).";
                target.FixStepsArabic = "1) أرجع الـ BIOS للإعدادات الافتراضية (Load Defaults) 2) حدّث الـ BIOS 3) افحص حرارة المعالج والباور.";
            }
            else if (c.EndsWith("007b"))
            {
                target.StopName = "INACCESSIBLE_BOOT_DEVICE";
                target.DiagnosisArabic = "ويندوز غير قادر على قراءة قرص الإقلاع (إعداد AHCI/VMD في الـ BIOS أو تلف ملفات Boot BCD أو تعريف NVMe).";
                target.FixStepsArabic = "1) اضغط 'إصلاح ملفات الإقلاع UEFI/BCD' بالأسفل 2) تأكد من وضع SATA/NVMe (AHCI vs Intel VMD/RAID) في الـ BIOS.";
            }
            else if (c.EndsWith("00ef"))
            {
                target.StopName = "CRITICAL_PROCESS_DIED";
                target.DiagnosisArabic = "توقف عملية أساسية لويندوز (تلف ملفات النظام، تحديث ويندوز فاشل، أو تلف SSD/NVMe).";
                target.FixStepsArabic = "1) اضغط 'التراجع عن آخر تحديثات ويندوز (DISM Revert)' 2) نفّذ 'إصلاح ملفات النظام أوفلاين (SFC)' 3) افحص صحة SSD.";
            }
            else if (c.EndsWith("003b"))
            {
                target.StopName = "SYSTEM_SERVICE_EXCEPTION";
                target.DiagnosisArabic = "استثناء في خدمة النظام — شائع جداً بسبب تعريف كرت الشاشة أو برامج الحماية (Anti-Cheat) أو تلف ملفات النظام.";
                target.FixStepsArabic = "نفّذ SFC أوفلاين، أو ادخل الوضع الآمن وأزل آخر تعريف GPU/Anti-Cheat.";
            }
            else if (c.EndsWith("00d1") || c.EndsWith("000a"))
            {
                target.StopName = "DRIVER_IRQL_NOT_LESS_OR_EQUAL";
                target.DiagnosisArabic = "تعريف غير مستقر أو تالف (شبكة، كرت شاشة، صوت، أو Vanguard/Anti-Cheat) أو رام غير مستقرة.";
                target.FixStepsArabic = "راجع جدول 'آخر التعريفات المثبتة (.sys)' وعطّل التعريف المشتبه به أو فعّل الوضع الآمن.";
            }
            else if (c.EndsWith("0050"))
            {
                target.StopName = "PAGE_FAULT_IN_NONPAGED_AREA";
                target.DiagnosisArabic = "فشل قراءة ذاكرة — غالباً شريحة رام تالفة، أو مضاد فيروسات، أو قطاع تالف في القرص.";
                target.FixStepsArabic = "1) اختبر الرامات شريحة بشريحة 2) نفّذ CHKDSK لإصلاح أخطاء القرص.";
            }
            else if (c.EndsWith("0133"))
            {
                target.StopName = "DPC_WATCHDOG_VIOLATION";
                target.DiagnosisArabic = "تجمد تعريف لفترة طويلة (شائع مع SSD Firmware قديم أو تعريف GPU أو كرت Wi-Fi).";
                target.FixStepsArabic = "حدّث تعريف كرت الشاشة والـ SSD والشيبست، وتأكد من عدم وجود تعارض تعريفات في الوضع الآمن.";
            }
            else if (c.EndsWith("0101"))
            {
                target.StopName = "CLOCK_WATCHDOG_TIMEOUT";
                target.DiagnosisArabic = "توقف نواة من المعالج عن الاستجابة (كسر سرعة غير مستقر / فولتية / معالج Intel الجيل 13-14 بدون BIOS حديث).";
                target.FixStepsArabic = "أوقف أي Overclock، حدّث الـ BIOS لآخر Microcode، وافحص حرارة المعالج.";
            }
            else if (c.EndsWith("0139"))
            {
                target.StopName = "KERNEL_SECURITY_CHECK_FAILURE";
                target.DiagnosisArabic = "فشل فحص أمان النواة — بسبب رام غير مستقرة أو تعريف حماية ألعاب أو ملفات نظام تالفة.";
                target.FixStepsArabic = "نفّذ SFC أوفلاين + اختبر استقرار الرامات + راجع آخر تعريفات .sys.";
            }
            else
            {
                target.StopName = "BUGCHECK_" + c.ToUpperInvariant();
                target.DiagnosisArabic = "شاشة زرقاء (BSOD) برمز " + c.ToUpperInvariant() + " — غالباً تعارض تعريف، عدم استقرار رام، أو ملفات نظام تالفة.";
                target.FixStepsArabic = "جرّب التراجع عن آخر تحديثات ويندوز (DISM Revert) + إصلاح SFC أوفلاين + اختبار الرام والوضع الآمن.";
            }
        }

        public List<OfflineDriverFile> ListRecentThirdPartyDrivers(string targetDriveRoot)
        {
            List<OfflineDriverFile> list = new List<OfflineDriverFile>();
            if (string.IsNullOrEmpty(targetDriveRoot)) return list;
            string drvDir = Path.Combine(targetDriveRoot, "Windows", "System32", "drivers");
            if (!Directory.Exists(drvDir)) return list;

            try
            {
                List<string> files = new List<string>();
                files.AddRange(Directory.GetFiles(drvDir, "*.sys"));
                files.AddRange(Directory.GetFiles(drvDir, "*.sys.ultra_disabled"));

                foreach (string f in files)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(f);
                        string company = (fvi.CompanyName ?? "").Trim();

                        // Filter out core inbox Microsoft Windows drivers to focus on 3rd-party GPU/RGB/AntiCheat/AV drivers
                        if (company.IndexOf("Microsoft Corporation", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            !fi.Name.EndsWith(".ultra_disabled", StringComparison.OrdinalIgnoreCase))
                            continue;

                        OfflineDriverFile item = new OfflineDriverFile();
                        item.FileName = fi.Name;
                        item.FullPath = fi.FullName;
                        item.Company = string.IsNullOrEmpty(company) ? "Unknown / Third-Party" : company;
                        item.Description = (fvi.FileDescription ?? "").Trim();
                        item.LastModified = fi.LastWriteTime;
                        item.IsDisabled = fi.Name.EndsWith(".ultra_disabled", StringComparison.OrdinalIgnoreCase);
                        list.Add(item);
                    }
                    catch { }
                }
            }
            catch { }

            list.Sort(delegate(OfflineDriverFile a, OfflineDriverFile b)
            {
                return b.LastModified.CompareTo(a.LastModified);
            });

            if (list.Count > 60) list.RemoveRange(60, list.Count - 60);
            return list;
        }

        public string ToggleDriverDisabled(OfflineDriverFile drv)
        {
            if (drv == null || !File.Exists(drv.FullPath)) return "الملف غير موجود.";
            try
            {
                if (drv.IsDisabled)
                {
                    string restored = drv.FullPath.Substring(0, drv.FullPath.Length - ".ultra_disabled".Length);
                    File.Move(drv.FullPath, restored);
                    return "تم إعادة تفعيل التعريف بنجاح: " + Path.GetFileName(restored);
                }
                else
                {
                    string disabled = drv.FullPath + ".ultra_disabled";
                    File.Move(drv.FullPath, disabled);
                    return "تم تعطيل التعريف بأمان (أعيدت تسميته إلى .ultra_disabled): " + drv.FileName;
                }
            }
            catch (Exception ex)
            {
                return "تعذر تعديل التعريف (قد يكون قيد الاستخدام في النظام الحي — شغّل من نسخة البوت لتعديله): " + ex.Message;
            }
        }

        public bool RepairBootloader(string targetDriveRoot, Action<string> log)
        {
            string winDir = Path.Combine(targetDriveRoot, "Windows");
            Log(log, "=== بدء إصلاح ملفات الإقلاع (UEFI / Legacy BCD) للقرص " + targetDriveRoot + " ===");

            int c1 = PackageInstallerService.RunProcess("bcdboot.exe", string.Format("\"{0}\" /f ALL", winDir), log, 60000);
            Log(log, "نتيجة BCDBoot: ExitCode=" + c1);

            if (IsRunningInWinPE())
            {
                Log(log, "تشغيل bootrec /fixmbr و /rebuildbcd...");
                PackageInstallerService.RunProcess("bootrec.exe", "/fixmbr", log, 30000);
                PackageInstallerService.RunProcess("bootrec.exe", "/rebuildbcd", log, 60000);
            }
            return c1 == 0;
        }

        public bool RepairOfflineSfc(string targetDriveRoot, Action<string> log)
        {
            string cleanRoot = targetDriveRoot.TrimEnd('\\') + "\\";
            string winDir = Path.Combine(cleanRoot, "Windows");
            Log(log, "=== بدء فحص وإصلاح ملفات النظام أوفلاين (Offline SFC) ===");
            string args = IsRunningInWinPE()
                ? string.Format("/scannow /offbootdir={0} /offwindir={1}", cleanRoot, winDir)
                : "/scannow";
            int code = PackageInstallerService.RunProcess("sfc.exe", args, log, 900000);
            Log(log, "انتهى SFC (ExitCode=" + code + ").");
            return code == 0;
        }

        public bool RevertPendingUpdates(string targetDriveRoot, Action<string> log)
        {
            string cleanRoot = targetDriveRoot.TrimEnd('\\') + "\\";
            Log(log, "=== التراجع عن التحديثات المعلّقة المسببة للشاشة الزرقاء (DISM RevertPendingActions) ===");
            string args = string.Format("/Image:{0} /Cleanup-Image /RevertPendingActions", cleanRoot);
            int code = PackageInstallerService.RunProcess("dism.exe", args, log, 300000);
            Log(log, "انتهى DISM RevertPendingActions (ExitCode=" + code + ").");
            return code == 0;
        }

        public bool RunChkdsk(string targetDriveRoot, Action<string> log)
        {
            string driveLetter = targetDriveRoot.Substring(0, 2);
            Log(log, "=== فحص وإصلاح أخطاء القرص (CHKDSK " + driveLetter + " /f) ===");
            int code = PackageInstallerService.RunProcess("chkdsk.exe", driveLetter + " /f", log, 600000);
            Log(log, "انتهى CHKDSK (ExitCode=" + code + ").");
            return code == 0;
        }

        public bool SetSafeMode(bool enable, Action<string> log)
        {
            Log(log, enable ? "=== تفعيل الإقلاع في الوضع الآمن (Safe Mode Minimal) ===" : "=== إلغاء الوضع الآمن والعودة للإقلاع الطبيعي ===");
            string args = enable ? "/set {default} safeboot minimal" : "/deletevalue {default} safeboot";
            int code = PackageInstallerService.RunProcess("bcdedit.exe", args, log, 30000);
            Log(log, "نتيجة BCDEdit: ExitCode=" + code);
            return code == 0;
        }

        private static void Log(Action<string> log, string msg)
        {
            if (log != null) log(msg);
        }
    }
}
