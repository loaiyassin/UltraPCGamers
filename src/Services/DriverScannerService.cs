using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Reflection;
using GamingPCDoctor.Models;

namespace GamingPCDoctor.Services
{
    public class DriverScannerService
    {
        public List<DriverItem> ScanEssentialGamingDrivers()
        {
            List<DriverItem> items = new List<DriverItem>();

            // 1. GPU Drivers (Most critical for Gaming)
            ScanGpus(items);

            // 2. Chipset Driver (AMD / Intel)
            ScanChipset(items);

            // 3. Audio Drivers (Missing audio causes instant launch crash in many games)
            ScanAudio(items);

            // 4. Physical Network Adapters (LAN / Wi-Fi)
            ScanNetwork(items);

            // 5. Any Broken / Unknown PnP Devices (Device Manager Errors)
            ScanBrokenDevices(items);

            return items;
        }

        private void ScanGpus(List<DriverItem> items)
        {
            int discreteCount = 0;
            int integratedCount = 0;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, AdapterCompatibility, DriverVersion, DriverDate, ConfigManagerErrorCode, PNPDeviceID FROM Win32_VideoController"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string name = SystemInfoService.SafeStr(obj["Name"]).Trim();
                        if (string.IsNullOrEmpty(name)) continue;
                        string lower = name.ToLowerInvariant();
                        // Skip virtual remote display drivers
                        if (lower.Contains("parsec") || lower.Contains("idd") || lower.Contains("remote") || lower.Contains("virtual"))
                            continue;

                        DriverItem d = new DriverItem();
                        d.Category = "كرت الشاشة (GPU)";
                        d.DeviceName = name;
                        d.Vendor = SystemInfoService.SafeStr(obj["AdapterCompatibility"]);
                        d.DriverVersion = SystemInfoService.SafeStr(obj["DriverVersion"]);
                        d.DriverDate = ParseWmiDate(SystemInfoService.SafeStr(obj["DriverDate"]));
                        d.ErrorCode = SystemInfoService.SafeInt(obj["ConfigManagerErrorCode"]);
                        d.PnpDeviceId = SystemInfoService.SafeStr(obj["PNPDeviceID"]);

                        if (lower.Contains("nvidia") || lower.Contains("geforce") || lower.Contains("rtx") || lower.Contains("gtx"))
                        {
                            discreteCount++;
                            d.OfficialDownloadUrl = "https://www.nvidia.com/en-us/geforce/drivers/";
                            d.WingetId = "Nvidia.GeForceExperience";
                        }
                        else if (lower.Contains("radeon") || lower.Contains("amd"))
                        {
                            if (lower.Contains("rx ") || lower.Contains("xt") || lower.Contains("pro ")) discreteCount++;
                            else integratedCount++;
                            d.OfficialDownloadUrl = "https://www.amd.com/en/support/download/drivers.html";
                        }
                        else if (lower.Contains("intel"))
                        {
                            if (lower.Contains("arc")) discreteCount++;
                            else integratedCount++;
                            d.OfficialDownloadUrl = "https://www.intel.com/content/www/us/en/download-center/home.html";
                        }

                        if (lower.Contains("microsoft basic"))
                        {
                            d.Status = CheckStatus.Error;
                            d.DiagnosisArabic = "خطر! يعمل على تعريف ويندوز الأساسي (Microsoft Basic) — لن تعمل أي لعبة! يجب تثبيت تعريف كرت الشاشة فوراً.";
                        }
                        else if (d.ErrorCode == 43)
                        {
                            d.Status = CheckStatus.Error;
                            d.DiagnosisArabic = "خطأ حرج Code 43 في كرت الشاشة! إما التعريف تالف (جرب DDU وإعادة التثبيت) أو عطل هاردوير/طاقة في الكرت.";
                        }
                        else if (d.ErrorCode != 0)
                        {
                            d.Status = CheckStatus.Error;
                            d.DiagnosisArabic = string.Format("خطأ في مدير الأجهزة (Code {0}) — يجب إعادة تثبيت التعريف الرسمي.", d.ErrorCode);
                        }
                        else if (d.DriverDate.HasValue && (DateTime.Now - d.DriverDate.Value).TotalDays > 180)
                        {
                            int days = (int)(DateTime.Now - d.DriverDate.Value).TotalDays;
                            d.Status = CheckStatus.Warning;
                            d.DiagnosisArabic = string.Format("تعريف كرت الشاشة قديم ({0} يوم) — يفضل تحديثه لحل كراش الألعاب الجديدة.", days);
                        }
                        else
                        {
                            d.Status = CheckStatus.Ok;
                            d.DiagnosisArabic = "تعريف كرت الشاشة مثبت وحديث.";
                        }

                        items.Add(d);
                    }
                }
            }
            catch { }

            if (discreteCount > 0 && integratedCount > 0)
            {
                DriverItem tip = new DriverItem();
                tip.Category = "تنبيه توصيل الشاشة";
                tip.DeviceName = "يوجد كرت مدمج + كرت خارجي (Dual GPU)";
                tip.Vendor = "System";
                tip.DriverVersion = "-";
                tip.Status = CheckStatus.Info;
                tip.DiagnosisArabic = "تأكد أن كابل الشاشة (HDMI/DP) موصل في كرت الشاشة الخارجي وليس اللوحة الأم، واضبط الألعاب على High Performance GPU.";
                items.Add(tip);
            }
        }

        private void ScanChipset(List<DriverItem> items)
        {
            string cpuName = "";
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        cpuName = SystemInfoService.SafeStr(obj["Name"]);
                        break;
                    }
                }
            }
            catch { }

            bool isAmd = cpuName.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isIntel = cpuName.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0;

            DriverItem chipset = new DriverItem();
            chipset.Category = "الشيبست (Chipset)";
            chipset.DeviceName = isAmd ? "AMD Chipset Platform" : (isIntel ? "Intel Chipset Platform" : "Motherboard Chipset");
            chipset.Vendor = isAmd ? "AMD" : (isIntel ? "Intel" : "System");
            chipset.OfficialDownloadUrl = isAmd
                ? "https://www.amd.com/en/support/download/drivers.html"
                : "https://www.intel.com/content/www/us/en/download/19347/chipset-inf-utility.html";

            bool foundVendorChipsetDriver = false;
            DateTime? newestDate = null;
            string foundVer = "";
            string foundName = "";

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceName, DriverProviderName, DriverVersion, DriverDate FROM Win32_PnPSignedDriver WHERE DeviceClass = 'System'"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string dev = SystemInfoService.SafeStr(obj["DeviceName"]);
                        string prov = SystemInfoService.SafeStr(obj["DriverProviderName"]);
                        string dl = dev.ToLowerInvariant();
                        string pl = prov.ToLowerInvariant();

                        bool matchesVendor = (isAmd && (pl.Contains("amd") || pl.Contains("advanced micro")) && (dl.Contains("smbus") || dl.Contains("gpio") || dl.Contains("psp") || dl.Contains("pci") || dl.Contains("ppm"))) ||
                                             (isIntel && pl.Contains("intel") && (dl.Contains("chipset") || dl.Contains("smbus") || dl.Contains("lpc") || dl.Contains("pci") || dl.Contains("management engine") || dl.Contains("serial io")));

                        if (matchesVendor)
                        {
                            foundVendorChipsetDriver = true;
                            DateTime? dt = ParseWmiDate(SystemInfoService.SafeStr(obj["DriverDate"]));
                            if (!newestDate.HasValue || (dt.HasValue && dt.Value > newestDate.Value))
                            {
                                newestDate = dt;
                                foundVer = SystemInfoService.SafeStr(obj["DriverVersion"]);
                                foundName = dev;
                            }
                        }
                    }
                }
            }
            catch { }

            if (foundVendorChipsetDriver)
            {
                chipset.DeviceName = foundName;
                chipset.DriverVersion = foundVer;
                chipset.DriverDate = newestDate;
                if (newestDate.HasValue && (DateTime.Now - newestDate.Value).TotalDays > 540)
                {
                    chipset.Status = CheckStatus.Warning;
                    chipset.DiagnosisArabic = "تعريف الشيبست قديم نسبياً — تحديثه يحسن استقرار المعالج والرامات و PCIe.";
                }
                else
                {
                    chipset.Status = CheckStatus.Ok;
                    chipset.DiagnosisArabic = "تعريف الشيبست الرسمي مثبت.";
                }
            }
            else
            {
                chipset.DriverVersion = "تعريف ويندوز الافتراضي";
                chipset.Status = CheckStatus.Warning;
                chipset.DiagnosisArabic = "لم يُعثر على حزمة تعريف الشيبست الرسمية — يوصى بتثبيت AMD/Intel Chipset Driver لمنع التقطيع والكراش.";
            }

            items.Add(chipset);
        }

        private void ScanAudio(List<DriverItem> items)
        {
            int audioCount = 0;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, Manufacturer, ConfigManagerErrorCode, PNPDeviceID FROM Win32_SoundDevice"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string name = SystemInfoService.SafeStr(obj["Name"]).Trim();
                        if (string.IsNullOrEmpty(name)) continue;
                        audioCount++;

                        DriverItem d = new DriverItem();
                        d.Category = "الصوت (Audio)";
                        d.DeviceName = name;
                        d.Vendor = SystemInfoService.SafeStr(obj["Manufacturer"]);
                        d.ErrorCode = SystemInfoService.SafeInt(obj["ConfigManagerErrorCode"]);
                        d.PnpDeviceId = SystemInfoService.SafeStr(obj["PNPDeviceID"]);
                        d.DriverVersion = "مثبت";

                        if (d.ErrorCode != 0)
                        {
                            d.Status = CheckStatus.Error;
                            d.DiagnosisArabic = string.Format("خطأ في تعريف الصوت (Code {0}) — بعض الألعاب تغلق فوراً عند عدم وجود جهاز صوت فعال.", d.ErrorCode);
                        }
                        else
                        {
                            d.Status = CheckStatus.Ok;
                            d.DiagnosisArabic = "جهاز الصوت يعمل بشكل سليم.";
                        }
                        items.Add(d);
                    }
                }
            }
            catch { }

            if (audioCount == 0)
            {
                DriverItem miss = new DriverItem();
                miss.Category = "الصوت (Audio)";
                miss.DeviceName = "لا يوجد جهاز صوت مثبت!";
                miss.Status = CheckStatus.Error;
                miss.DiagnosisArabic = "لم يتم اكتشاف أي تعريف صوت — هذا سبب شائع لكراش الألعاب عند التشغيل.";
                items.Add(miss);
            }
        }

        private void ScanNetwork(List<DriverItem> items)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, Manufacturer, ConfigManagerErrorCode, PNPDeviceID FROM Win32_NetworkAdapter WHERE PhysicalAdapter = True"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string name = SystemInfoService.SafeStr(obj["Name"]).Trim();
                        if (string.IsNullOrEmpty(name)) continue;
                        string lower = name.ToLowerInvariant();
                        if (lower.Contains("bluetooth") || lower.Contains("virtual") || lower.Contains("tap-")) continue;

                        DriverItem d = new DriverItem();
                        d.Category = "الشبكة (LAN / Wi-Fi)";
                        d.DeviceName = name;
                        d.Vendor = SystemInfoService.SafeStr(obj["Manufacturer"]);
                        d.ErrorCode = SystemInfoService.SafeInt(obj["ConfigManagerErrorCode"]);
                        d.PnpDeviceId = SystemInfoService.SafeStr(obj["PNPDeviceID"]);
                        d.DriverVersion = "مثبت";
                        if (d.ErrorCode != 0)
                        {
                            d.Status = CheckStatus.Error;
                            d.DiagnosisArabic = string.Format("خطأ في كرت الشبكة (Code {0}) — قد يمنع تشغيل ألعاب الأونلاين.", d.ErrorCode);
                        }
                        else
                        {
                            d.Status = CheckStatus.Ok;
                            d.DiagnosisArabic = "كرت الشبكة يعمل بشكل سليم.";
                        }
                        items.Add(d);
                    }
                }
            }
            catch { }
        }

        private void ScanBrokenDevices(List<DriverItem> items)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, Manufacturer, ConfigManagerErrorCode, PNPDeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        int code = SystemInfoService.SafeInt(obj["ConfigManagerErrorCode"]);
                        if (code == 22) continue; // 22 = manually disabled by user
                        string name = SystemInfoService.SafeStr(obj["Name"]).Trim();
                        string pnp = SystemInfoService.SafeStr(obj["PNPDeviceID"]);

                        // Avoid duplicating GPU/Audio already added
                        bool exists = false;
                        foreach (DriverItem ex in items)
                        {
                            if (!string.IsNullOrEmpty(ex.PnpDeviceId) && ex.PnpDeviceId == pnp)
                            {
                                exists = true;
                                break;
                            }
                        }
                        if (exists) continue;

                        DriverItem d = new DriverItem();
                        d.Category = "تعريف ناقص / خطأ (Device Manager)";
                        d.DeviceName = string.IsNullOrEmpty(name) ? "Unknown Device" : name;
                        d.Vendor = SystemInfoService.SafeStr(obj["Manufacturer"]);
                        d.ErrorCode = code;
                        d.PnpDeviceId = pnp;
                        d.DriverVersion = "ناقص / تالف";
                        d.Status = CheckStatus.Missing;
                        d.DiagnosisArabic = DecodeDeviceManagerError(code);
                        items.Add(d);
                    }
                }
            }
            catch { }
        }

        public static string DecodeDeviceManagerError(int code)
        {
            switch (code)
            {
                case 1: return "Code 1: الجهاز غير مهيأ بشكل صحيح — يحتاج تثبيت التعريف.";
                case 10: return "Code 10: تعذر بدء تشغيل الجهاز — مشكلة تعريف أو توافق.";
                case 18: return "Code 18: يجب إعادة تثبيت تعريف هذا الجهاز.";
                case 28: return "Code 28: التعريف غير مثبت إطلاقاً (Unknown Device) — اضغط بحث Windows Update لتثبيته.";
                case 31: return "Code 31: فشل ويندوز في تحميل تعريف الجهاز.";
                case 43: return "Code 43: أبلغ الجهاز عن عطل وتوقف (غالباً تعريف تالف أو عطل هاردوير).";
                default: return string.Format("خطأ مدير الأجهزة (Code {0}) — يحتاج فحص وتحديث التعريف.", code);
            }
        }

        /// <summary>
        /// Scans official Microsoft Windows Update catalog for missing signed drivers and UEFI firmware updates.
        /// Uses late-bound COM Microsoft.Update.Session (zero external references).
        /// </summary>
        public List<WindowsUpdateDriverItem> SearchWindowsUpdateDrivers(bool firmwareOnly, Action<string> log)
        {
            List<WindowsUpdateDriverItem> results = new List<WindowsUpdateDriverItem>();
            try
            {
                if (log != null) log("جاري الاتصال بـ Windows Update للبحث عن التعريفات الرسمية المعتمدة...");
                Type sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (sessionType == null)
                {
                    if (log != null) log("خدمة Windows Update غير متاحة على هذا النظام.");
                    return results;
                }

                dynamic session = Activator.CreateInstance(sessionType);
                dynamic searcher = session.CreateUpdateSearcher();
                string query = "IsInstalled=0 and Type='Driver' and IsHidden=0";
                dynamic searchResult = searcher.Search(query);

                int count = searchResult.Updates.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic u = searchResult.Updates.Item(i);
                    string title = Convert.ToString(u.Title);
                    string dClass = "";
                    string dMfg = "";
                    string dVer = "";
                    try { dClass = Convert.ToString(u.DriverClass); } catch { }
                    try { dMfg = Convert.ToString(u.DriverManufacturer); } catch { }
                    try { dVer = Convert.ToString(u.DriverVerDate); } catch { }

                    bool isFw = (!string.IsNullOrEmpty(dClass) && dClass.IndexOf("Firmware", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (!string.IsNullOrEmpty(title) && (title.IndexOf("Firmware", StringComparison.OrdinalIgnoreCase) >= 0 || title.IndexOf("BIOS", StringComparison.OrdinalIgnoreCase) >= 0));

                    if (firmwareOnly && !isFw) continue;

                    WindowsUpdateDriverItem item = new WindowsUpdateDriverItem();
                    item.Title = title;
                    item.DriverClass = string.IsNullOrEmpty(dClass) ? "Driver" : dClass;
                    item.DriverManufacturer = dMfg;
                    item.DriverVersion = dVer;
                    item.IsFirmwareUpdate = isFw;
                    try { item.SizeMB = Math.Round(Convert.ToDouble(u.MaxDownloadSize) / (1024.0 * 1024.0), 1); } catch { }
                    try { item.UpdateId = Convert.ToString(u.Identity.UpdateID); } catch { }
                    results.Add(item);
                }

                if (log != null) log(string.Format("تم العثور على {0} تحديث رسمي متاح عبر Windows Update.", results.Count));
            }
            catch (Exception ex)
            {
                if (log != null) log("تعذر البحث في Windows Update: " + ex.Message);
            }
            return results;
        }

        public bool InstallWindowsUpdateDrivers(bool firmwareOnly, Action<string> log)
        {
            try
            {
                Type sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (sessionType == null) return false;

                dynamic session = Activator.CreateInstance(sessionType);
                dynamic searcher = session.CreateUpdateSearcher();
                if (log != null) log("جاري جلب قائمة التحديثات الرسمية...");
                dynamic searchResult = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");

                Type collType = Type.GetTypeFromProgID("Microsoft.Update.UpdateColl");
                dynamic toInstall = Activator.CreateInstance(collType);

                int count = searchResult.Updates.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic u = searchResult.Updates.Item(i);
                    string title = Convert.ToString(u.Title);
                    string dClass = "";
                    try { dClass = Convert.ToString(u.DriverClass); } catch { }
                    bool isFw = (!string.IsNullOrEmpty(dClass) && dClass.IndexOf("Firmware", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (!string.IsNullOrEmpty(title) && (title.IndexOf("Firmware", StringComparison.OrdinalIgnoreCase) >= 0 || title.IndexOf("BIOS", StringComparison.OrdinalIgnoreCase) >= 0));

                    if (firmwareOnly && !isFw) continue;
                    // Skip non-gaming printer/scanner drivers when doing general gaming driver install
                    if (!firmwareOnly && !string.IsNullOrEmpty(dClass) &&
                        (dClass.IndexOf("Printer", StringComparison.OrdinalIgnoreCase) >= 0 || dClass.IndexOf("Image", StringComparison.OrdinalIgnoreCase) >= 0))
                        continue;

                    if (u.EulaAccepted == false) u.AcceptEula();
                    toInstall.Add(u);
                    if (log != null) log("  + تم اختيار: " + title);
                }

                if (toInstall.Count == 0)
                {
                    if (log != null) log("لا توجد تعريفات جديدة مطلوبة للتثبيت حالياً.");
                    return true;
                }

                if (log != null) log(string.Format("جاري تحميل {0} تعريف/تحديث رسمي من سيرفرات مايكروسوفت...", toInstall.Count));
                dynamic downloader = session.CreateUpdateDownloader();
                downloader.Updates = toInstall;
                downloader.Download();

                if (log != null) log("جاري التثبيت...");
                dynamic installer = session.CreateUpdateInstaller();
                installer.Updates = toInstall;
                dynamic res = installer.Install();

                int resultCode = Convert.ToInt32(res.ResultCode);
                bool rebootReq = Convert.ToBoolean(res.RebootRequired);
                if (log != null)
                {
                    log(string.Format("انتهى التثبيت (ResultCode={0}). إعادة التشغيل مطلوبة: {1}", resultCode, rebootReq ? "نعم" : "لا"));
                }
                return resultCode == 2 || resultCode == 3;
            }
            catch (Exception ex)
            {
                if (log != null) log("فشل التثبيت عبر Windows Update: " + ex.Message);
                return false;
            }
        }

        public static DateTime? ParseWmiDate(string wmiDate)
        {
            if (string.IsNullOrEmpty(wmiDate) || wmiDate.Length < 8) return null;
            try
            {
                string ymd = wmiDate.Substring(0, 8);
                DateTime dt;
                if (DateTime.TryParseExact(ymd, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                    return dt;
            }
            catch { }
            return null;
        }
    }
}
