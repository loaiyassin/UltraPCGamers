using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using GamingPCDoctor.Models;

namespace GamingPCDoctor.Services
{
    public class BiosService
    {
        public BiosInfo InspectBios(SystemSpecs specs)
        {
            BiosInfo info = new BiosInfo();
            info.IsUefi = specs != null ? specs.IsUefiMode : SystemInfoService.CheckUefiMode();
            info.SecureBootState = specs != null ? specs.SecureBootStatus : SystemInfoService.CheckSecureBootStatus(info.IsUefi);
            info.TpmState = specs != null ? specs.TpmStatus : SystemInfoService.CheckTpmStatus();

            // BaseBoard Info
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Manufacturer, Product, Version FROM Win32_BaseBoard"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        info.Manufacturer = SystemInfoService.SafeStr(obj["Manufacturer"]).Trim();
                        info.MotherboardModel = SystemInfoService.SafeStr(obj["Product"]).Trim();
                        info.MotherboardVersion = SystemInfoService.SafeStr(obj["Version"]).Trim();
                        break;
                    }
                }
            }
            catch { }

            // BIOS Info (WMI + Registry fallback)
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate, SMBIOSMajorVersion, SMBIOSMinorVersion FROM Win32_BIOS"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        info.BiosVendor = SystemInfoService.SafeStr(obj["Manufacturer"]).Trim();
                        info.BiosVersion = SystemInfoService.SafeStr(obj["SMBIOSBIOSVersion"]).Trim();
                        info.ReleaseDate = DriverScannerService.ParseWmiDate(SystemInfoService.SafeStr(obj["ReleaseDate"]));
                        int maj = SystemInfoService.SafeInt(obj["SMBIOSMajorVersion"]);
                        int min = SystemInfoService.SafeInt(obj["SMBIOSMinorVersion"]);
                        info.SmbiosVersion = string.Format("{0}.{1}", maj, min);
                        break;
                    }
                }
            }
            catch { }

            // Registry fallback (works even if WMI repository is corrupted!)
            if (string.IsNullOrEmpty(info.MotherboardModel) || string.IsNullOrEmpty(info.BiosVersion))
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
                    {
                        if (rk != null)
                        {
                            if (string.IsNullOrEmpty(info.Manufacturer)) info.Manufacturer = SystemInfoService.SafeStr(rk.GetValue("BaseBoardManufacturer")).Trim();
                            if (string.IsNullOrEmpty(info.MotherboardModel)) info.MotherboardModel = SystemInfoService.SafeStr(rk.GetValue("BaseBoardProduct")).Trim();
                            if (string.IsNullOrEmpty(info.MotherboardVersion)) info.MotherboardVersion = SystemInfoService.SafeStr(rk.GetValue("BaseBoardVersion")).Trim();
                            if (string.IsNullOrEmpty(info.BiosVendor)) info.BiosVendor = SystemInfoService.SafeStr(rk.GetValue("BIOSVendor")).Trim();
                            if (string.IsNullOrEmpty(info.BiosVersion)) info.BiosVersion = SystemInfoService.SafeStr(rk.GetValue("BIOSVersion")).Trim();
                            if (!info.ReleaseDate.HasValue)
                            {
                                string rd = SystemInfoService.SafeStr(rk.GetValue("BIOSReleaseDate")).Trim();
                                DateTime parsed;
                                if (DateTime.TryParseExact(rd, new string[] { "MM/dd/yyyy", "M/d/yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                                {
                                    info.ReleaseDate = parsed;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            if (info.ReleaseDate.HasValue)
            {
                info.AgeDays = (int)(DateTime.Now - info.ReleaseDate.Value).TotalDays;
            }

            // BitLocker Check (CRITICAL before flashing BIOS!)
            CheckBitLocker(info);

            // Detect Intel 13th/14th Gen Microcode Crash Risk & AMD AGESA Age
            string cpuName = specs != null ? (specs.CpuName ?? "") : "";
            AnalyzeBiosRisks(info, cpuName);

            // Manufacturer Official Support URL & Flash Instructions
            PopulateVendorFlashGuide(info);

            return info;
        }

        private void CheckBitLocker(BiosInfo info)
        {
            info.IsBitLockerEnabled = false;
            info.BitLockerDetails = "غير مفعل (آمن لتحديث البيوس)";
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\CIMV2\Security\MicrosoftVolumeEncryption");
                scope.Connect();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume")))
                {
                    List<string> lockedDrives = new List<string>();
                    foreach (ManagementObject obj in s.Get())
                    {
                        int status = SystemInfoService.SafeInt(obj["ProtectionStatus"]);
                        if (status == 1)
                        {
                            lockedDrives.Add(SystemInfoService.SafeStr(obj["DriveLetter"]));
                        }
                    }
                    if (lockedDrives.Count > 0)
                    {
                        info.IsBitLockerEnabled = true;
                        info.BitLockerDetails = "تحذير حرج! BitLocker مفعل على: " + string.Join(", ", lockedDrives.ToArray()) + " — أوقفه مؤقتاً (Suspend) قبل تحديث الـ BIOS وإلا سيطلب مفتاح الاسترداد!";
                    }
                }
            }
            catch
            {
                info.BitLockerDetails = "تعذر فحص BitLocker (تأكد من إيقاف تشفير القرص قبل التفليش).";
            }
        }

        private void AnalyzeBiosRisks(BiosInfo info, string cpuName)
        {
            info.OverallStatus = CheckStatus.Ok;

            // Check Intel 13th/14th Gen (i5/i7/i9 13xxx or 14xxx)
            bool isIntel1314 = Regex.IsMatch(cpuName, @"(i[579]-1[34]\d{3}|1[34]\d{3}K|1[34]\d{3}F)", RegexOptions.IgnoreCase);
            if (isIntel1314)
            {
                if (!info.ReleaseDate.HasValue || info.ReleaseDate.Value < new DateTime(2024, 10, 1))
                {
                    info.HasIntel1314GenRisk = true;
                    info.OverallStatus = CheckStatus.Error;
                    info.WarningsArabic.Add("تحذير حرج جداً (Intel 13th/14th Gen)! تاريخ الـ BIOS أقدم من أكتوبر 2024 — معالجات الجيل 13 و 14 تعاني من كراش فوري في الألعاب (خاصة Unreal Engine / Out of Video Memory) ويجب تحديث الـ BIOS لآخر Microcode (0x129 / 0x12B+).");
                }
            }

            // Check AMD Ryzen BIOS age
            if (cpuName.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (info.AgeDays > 450)
                {
                    info.HasAmdAgesaWarning = true;
                    if (info.OverallStatus == CheckStatus.Ok) info.OverallStatus = CheckStatus.Warning;
                    info.WarningsArabic.Add(string.Format("تحديث AGESA مقترح: إصدار الـ BIOS قديم ({0} يوم) — تحديثه يحسن توافق الرامات (EXPO/XMP) واستقرار معالجات Ryzen.", info.AgeDays));
                }
            }

            // General old BIOS warning
            if (info.AgeDays > 730)
            {
                if (info.OverallStatus == CheckStatus.Ok) info.OverallStatus = CheckStatus.Warning;
                info.WarningsArabic.Add(string.Format("الـ BIOS قديم جداً ({0} سنة تقريباً) — يفضل التحقق من وجود إصدار أحدث على موقع الشركة المصنعة.", Math.Round(info.AgeDays / 365.0, 1)));
            }

            if (!info.IsUefi)
            {
                if (info.OverallStatus == CheckStatus.Ok) info.OverallStatus = CheckStatus.Warning;
                info.WarningsArabic.Add("النظام يعمل بوضع Legacy BIOS وليس UEFI — هذا يمنع تفعيل Secure Boot و Resizable BAR المطلوبين للألعاب الحديثة.");
            }

            if (info.SecureBootState != null && info.SecureBootState.Contains("معطل"))
            {
                if (info.OverallStatus == CheckStatus.Ok) info.OverallStatus = CheckStatus.Warning;
                info.WarningsArabic.Add("Secure Boot معطل — ألعاب مثل Valorant و EA FC و Battlefield ترفض العمل أو تغلق فوراً بدون Secure Boot و TPM 2.0.");
            }

            if (info.IsBitLockerEnabled)
            {
                info.WarningsArabic.Add(info.BitLockerDetails);
            }

            if (info.WarningsArabic.Count == 0)
            {
                info.WarningsArabic.Add("حالة الـ BIOS جيدة ولا توجد تحذيرات حرجة حالياً.");
            }
        }

        private void PopulateVendorFlashGuide(BiosInfo info)
        {
            string mfg = (info.Manufacturer ?? "").ToLowerInvariant();
            string model = (info.MotherboardModel ?? "").Trim();
            string encodedModel = Uri.EscapeDataString(model);

            if (mfg.Contains("asus") || mfg.Contains("asustek"))
            {
                info.OfficialSupportUrl = "https://www.asus.com/supportonly/" + encodedModel + "/helpdesk_bios/";
                info.FlashToolName = "ASUS EZ Flash 3";
                info.FlashKeyHint = "F2 أو Del لدخول الـ BIOS ثم Advanced Mode (F7) -> Tool -> ASUS EZ Flash";
                info.FlashStepsArabic = "1. حمّل ملف الـ BIOS من صفحة ASUS الرسمية وفك ضغطه على فلاشة FAT32 (شغّل BIOSRenamer.exe إن وُجد).\r\n2. أعد التشغيل واضغط Del أو F2 لدخول الـ BIOS.\r\n3. افتح Tool -> ASUS EZ Flash 3 Utility واختر ملف (.CAP) من الفلاشة.\r\n4. لا تفصل الكهرباء حتى يكتمل التحديث ويعيد الجهاز التشغيل تلقائياً.";
            }
            else if (mfg.Contains("micro-star") || mfg.Contains("msi"))
            {
                info.OfficialSupportUrl = "https://www.msi.com/search/" + encodedModel + "/product";
                info.FlashToolName = "MSI M-Flash";
                info.FlashKeyHint = "Del لدخول الـ BIOS ثم الضغط على M-Flash";
                info.FlashStepsArabic = "1. حمّل أحدث BIOS من صفحة MSI الرسمية وفك ضغطه على فلاشة FAT32.\r\n2. أعد التشغيل واضغط Del لدخول الـ BIOS.\r\n3. اضغط على خيار M-FLASH في القائمة الجانبية (سيعيد الجهاز الدخول لوضع التفليش).\r\n4. اختر ملف الـ BIOS من الفلاشة وانتظر حتى يكتمل 100% دون فصل الكهرباء.";
            }
            else if (mfg.Contains("gigabyte"))
            {
                info.OfficialSupportUrl = "https://www.gigabyte.com/Search?kw=" + encodedModel;
                info.FlashToolName = "Gigabyte Q-Flash";
                info.FlashKeyHint = "End أو Del ثم F8 لفتح Q-Flash";
                info.FlashStepsArabic = "1. انتبه لإصدار اللوحة (Rev 1.0 / 1.1 / 1.2 المطبوع على زاوية اللوحة الأم) قبل تحميل الملف من Gigabyte!\r\n2. فك ضغط ملف الـ BIOS على فلاشة FAT32.\r\n3. أعد التشغيل واضغط End (أو Del ثم F8) لفتح Q-Flash.\r\n4. اختر Update BIOS ثم ملف الفلاشة وانتظر الاكتمال التام.";
            }
            else if (mfg.Contains("asrock"))
            {
                info.OfficialSupportUrl = "https://www.asrock.com/support/index.asp?Model=" + encodedModel;
                info.FlashToolName = "ASRock Instant Flash";
                info.FlashKeyHint = "F2 أو Del ثم Tool -> Instant Flash (أو F6)";
                info.FlashStepsArabic = "1. حمّل ملف Instant Flash من موقع ASRock وفك ضغطه مباشرة على جذر فلاشة FAT32.\r\n2. أعد التشغيل واضغط F2 أو Del لدخول الـ BIOS.\r\n3. اذهب إلى قائمة Tool -> Instant Flash.\r\n4. سيتعرف تلقائياً على الملف في الفلاشة — ابدأ التحديث ولا تفصل الكهرباء.";
            }
            else if (mfg.Contains("dell") || mfg.Contains("alienware"))
            {
                info.OfficialSupportUrl = "https://www.dell.com/support/home/en-us";
                info.FlashToolName = "Dell BIOS Update Utility / F12 BIOS Flash";
                info.FlashKeyHint = "F12 عند التشغيل أو تشغيل ملف التحديث الرسمي EXE من ويندوز";
                info.FlashStepsArabic = "1. استخدم Windows Update UEFI أو حمّل ملف تحديث Dell الرسمي.\r\n2. تأكد من توصيل الشاحن/الكهرباء وإيقاف BitLocker قبل التشغيل.";
            }
            else if (mfg.Contains("hp") || mfg.Contains("hewlett"))
            {
                info.OfficialSupportUrl = "https://support.hp.com/us-en/drivers";
                info.FlashToolName = "HP BIOS Update / UEFI";
                info.FlashKeyHint = "F10 / Esc عند التشغيل";
                info.FlashStepsArabic = "1. تحقق من وجود تحديث UEFI عبر Windows Update أو HP Support Assistant.\r\n2. تأكد من استقرار الكهرباء وإيقاف BitLocker.";
            }
            else if (mfg.Contains("lenovo"))
            {
                info.OfficialSupportUrl = "https://pcsupport.lenovo.com/";
                info.FlashToolName = "Lenovo BIOS Utility / Vantage";
                info.FlashKeyHint = "F1 / F2 عند التشغيل";
                info.FlashStepsArabic = "1. تحقق من تحديث Firmware عبر Windows Update أو موقع Lenovo Support.\r\n2. لا تفصل الكهرباء أثناء التحديث.";
            }
            else
            {
                info.OfficialSupportUrl = "https://www.google.com/search?q=" + Uri.EscapeDataString((info.Manufacturer ?? "") + " " + model + " BIOS download official");
                info.FlashToolName = "Motherboard Built-in BIOS Flash Utility";
                info.FlashKeyHint = "Del أو F2 لدخول الـ BIOS";
                info.FlashStepsArabic = "1. ابحث عن الموديل الدقيق للوحة الأم وحمّل الـ BIOS من الموقع الرسمي فقط.\r\n2. انسخ الملف المفكوك إلى فلاشة FAT32 وحدّث من داخل الـ BIOS مباشرة.";
            }
        }

        public List<DriveInfo> GetRemovableUsbDrives()
        {
            List<DriveInfo> list = new List<DriveInfo>();
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (d.DriveType == DriveType.Removable && d.IsReady)
                    {
                        list.Add(d);
                    }
                }
            }
            catch { }
            return list;
        }

        public string PrepareBiosUsb(string sourceFilePath, string usbRootPath)
        {
            if (string.IsNullOrEmpty(sourceFilePath) || !File.Exists(sourceFilePath))
                return "خطأ: ملف الـ BIOS المحدد غير موجود.";

            DriveInfo usb = new DriveInfo(usbRootPath);
            if (!usb.IsReady)
                return "خطأ: الفلاشة غير جاهزة.";

            string fs = (usb.DriveFormat ?? "").ToUpperInvariant();
            string warning = "";
            if (fs != "FAT32" && fs != "FAT")
            {
                warning = string.Format("تنبيه مهم: نظام ملفات الفلاشة هو {0} وليس FAT32! معظم اللوحات الأم تتطلب فلاشة FAT32 لتقرأ ملف الـ BIOS.\r\n", fs);
            }

            string ext = Path.GetExtension(sourceFilePath).ToLowerInvariant();
            if (ext == ".zip")
            {
                int count = 0;
                using (ZipArchive archive = ZipFile.OpenRead(sourceFilePath))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string dest = Path.Combine(usbRootPath, entry.Name);
                        entry.ExtractToFile(dest, true);
                        count++;
                    }
                }
                return warning + string.Format("تم فك ضغط {0} ملفات مباشرة إلى جذر الفلاشة ({1}) بنجاح! يمكنك الآن إعادة التشغيل والتحديث من الـ BIOS.", count, usbRootPath);
            }
            else
            {
                string dest = Path.Combine(usbRootPath, Path.GetFileName(sourceFilePath));
                File.Copy(sourceFilePath, dest, true);
                return warning + string.Format("تم نسخ ملف الـ BIOS ({0}) إلى جذر الفلاشة ({1}) بنجاح!", Path.GetFileName(sourceFilePath), usbRootPath);
            }
        }
    }
}
