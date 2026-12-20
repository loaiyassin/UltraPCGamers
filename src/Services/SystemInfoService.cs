using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using GamingPCDoctor.Models;

namespace GamingPCDoctor.Services
{
    public class SystemInfoService
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetFirmwareEnvironmentVariableA(string lpName, string lpGuid, IntPtr pBuffer, uint nSize);

        private const int ERROR_INVALID_FUNCTION = 1;

        public static bool IsRunningAsAdministrator()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsWingetInstalled()
        {
            try
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string wingetPath = Path.Combine(localAppData, "Microsoft", "WindowsApps", "winget.exe");
                if (File.Exists(wingetPath)) return true;

                ProcessStartInfo psi = new ProcessStartInfo("where", "winget");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(3000);
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public SystemSpecs CollectSpecs()
        {
            SystemSpecs specs = new SystemSpecs();
            specs.IsAdmin = IsRunningAsAdministrator();
            specs.IsWingetAvailable = IsWingetInstalled();

            // OS Info
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        specs.OsName = SafeStr(obj["Caption"]);
                        specs.OsVersion = SafeStr(obj["Version"]);
                        int build = 0;
                        int.TryParse(SafeStr(obj["BuildNumber"]), out build);
                        specs.OsBuild = build;
                        break;
                    }
                }
            }
            catch
            {
                specs.OsName = Environment.OSVersion.VersionString;
                specs.OsBuild = Environment.OSVersion.Version.Build;
            }

            // CPU Info (WMI + Registry fallback)
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        specs.CpuName = SafeStr(obj["Name"]).Trim();
                        specs.CpuCores = SafeInt(obj["NumberOfCores"]);
                        specs.CpuThreads = SafeInt(obj["NumberOfLogicalProcessors"]);
                        specs.CpuMaxClockMHz = SafeInt(obj["MaxClockSpeed"]);
                        break;
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(specs.CpuName))
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    {
                        if (rk != null)
                        {
                            specs.CpuName = SafeStr(rk.GetValue("ProcessorNameString")).Trim();
                            specs.CpuMaxClockMHz = SafeInt(rk.GetValue("~MHz"));
                        }
                    }
                    specs.CpuThreads = Environment.ProcessorCount;
                    if (specs.CpuCores == 0) specs.CpuCores = Math.Max(1, Environment.ProcessorCount / 2);
                }
                catch { specs.CpuName = "Unknown CPU"; }
            }

            // Motherboard Info (WMI + Registry fallback)
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Manufacturer, Product, Version FROM Win32_BaseBoard"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        specs.MotherboardManufacturer = SafeStr(obj["Manufacturer"]).Trim();
                        specs.MotherboardModel = SafeStr(obj["Product"]).Trim();
                        specs.MotherboardVersion = SafeStr(obj["Version"]).Trim();
                        break;
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(specs.MotherboardModel))
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
                    {
                        if (rk != null)
                        {
                            specs.MotherboardManufacturer = SafeStr(rk.GetValue("BaseBoardManufacturer")).Trim();
                            specs.MotherboardModel = SafeStr(rk.GetValue("BaseBoardProduct")).Trim();
                            specs.MotherboardVersion = SafeStr(rk.GetValue("BaseBoardVersion")).Trim();
                        }
                    }
                }
                catch { }
            }

            // RAM Modules & XMP/EXPO Detection
            double totalBytes = 0;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceLocator, Manufacturer, PartNumber, Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        RamModuleInfo ram = new RamModuleInfo();
                        ram.Slot = SafeStr(obj["DeviceLocator"]);
                        ram.Manufacturer = SafeStr(obj["Manufacturer"]).Trim();
                        ram.PartNumber = SafeStr(obj["PartNumber"]).Trim();
                        double cap = 0;
                        double.TryParse(SafeStr(obj["Capacity"]), out cap);
                        totalBytes += cap;
                        ram.CapacityGB = Math.Round(cap / (1024.0 * 1024.0 * 1024.0), 1);
                        ram.RatedSpeedMHz = SafeInt(obj["Speed"]);
                        ram.ConfiguredSpeedMHz = SafeInt(obj["ConfiguredClockSpeed"]);
                        if (ram.ConfiguredSpeedMHz == 0) ram.ConfiguredSpeedMHz = ram.RatedSpeedMHz;
                        ram.MemoryType = DecodeMemoryType(SafeInt(obj["SMBIOSMemoryType"]));
                        specs.RamModules.Add(ram);
                    }
                }
            }
            catch { }

            specs.TotalRamGB = Math.Round(totalBytes / (1024.0 * 1024.0 * 1024.0), 1);
            AnalyzeRamConfiguration(specs);

            // System Drive Space
            try
            {
                string sysDrive = Path.GetPathRoot(Environment.SystemDirectory);
                DriveInfo di = new DriveInfo(sysDrive);
                if (di.IsReady)
                {
                    specs.SystemDriveFreeGB = Math.Round(di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 1);
                    specs.SystemDriveTotalGB = Math.Round(di.TotalSize / (1024.0 * 1024.0 * 1024.0), 1);
                }
            }
            catch { }

            // Pagefile Size
            try
            {
                double pfTotal = 0;
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT AllocatedBaseSize FROM Win32_PageFileUsage"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        pfTotal += SafeInt(obj["AllocatedBaseSize"]);
                    }
                }
                specs.PagefileTotalMB = pfTotal;
            }
            catch { }

            // UEFI, Secure Boot, TPM
            specs.IsUefiMode = CheckUefiMode();
            specs.SecureBootStatus = CheckSecureBootStatus(specs.IsUefiMode);
            specs.TpmStatus = CheckTpmStatus();

            // Storage Drives + SMART Reliability
            CollectStorageInfo(specs);

            return specs;
        }

        private void AnalyzeRamConfiguration(SystemSpecs specs)
        {
            if (specs.RamModules.Count == 0) return;

            List<string> notes = new List<string>();
            if (specs.RamModules.Count == 1)
            {
                notes.Add("رام واحدة فقط (Single Channel) — إضافة شريحة ثانية يرفع الأداء ويقلل التقطيع في الألعاب.");
            }

            foreach (RamModuleInfo m in specs.RamModules)
            {
                if (m.MemoryType == "DDR4" && m.ConfiguredSpeedMHz > 0 && m.ConfiguredSpeedMHz <= 2400)
                {
                    specs.IsXmpLikelyDisabled = true;
                }
                else if (m.MemoryType == "DDR5" && m.ConfiguredSpeedMHz > 0 && m.ConfiguredSpeedMHz <= 4800)
                {
                    specs.IsXmpLikelyDisabled = true;
                }
                else if (m.RatedSpeedMHz > 0 && m.ConfiguredSpeedMHz > 0 && m.ConfiguredSpeedMHz < m.RatedSpeedMHz)
                {
                    specs.IsXmpLikelyDisabled = true;
                }
            }

            if (specs.IsXmpLikelyDisabled)
            {
                notes.Add("الرام تعمل على السرعة الافتراضية — تأكد من تفعيل XMP / EXPO من الـ BIOS (إلا في حالة عدم استقرار الجهاز).");
            }

            if (specs.TotalRamGB > 0 && specs.TotalRamGB < 16)
            {
                notes.Add(string.Format("حجم الرام ({0} GB) أقل من 16GB الموصى به للألعاب الحديثة وقد يسبب كراش نفاد الذاكرة.", specs.TotalRamGB));
            }

            specs.RamWarning = string.Join(" | ", notes.ToArray());
        }

        private void CollectStorageInfo(SystemSpecs specs)
        {
            Dictionary<string, StorageDriveInfo> map = new Dictionary<string, StorageDriveInfo>();
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                scope.Connect();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DeviceId, FriendlyName, BusType, Size, HealthStatus FROM MSFT_PhysicalDisk")))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string id = SafeStr(obj["DeviceId"]);
                        StorageDriveInfo d = new StorageDriveInfo();
                        d.Model = SafeStr(obj["FriendlyName"]).Trim();
                        d.InterfaceType = DecodeBusType(SafeInt(obj["BusType"]));
                        double sz = 0;
                        double.TryParse(SafeStr(obj["Size"]), out sz);
                        d.SizeGB = Math.Round(sz / (1024.0 * 1024.0 * 1024.0), 0);
                        d.HealthStatus = DecodeHealthStatus(SafeInt(obj["HealthStatus"]));
                        map[id] = d;
                        specs.Drives.Add(d);
                    }
                }

                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DeviceId, Temperature, Wear, ReadErrorsTotal, WriteErrorsTotal FROM MSFT_StorageReliabilityCounter")))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string id = SafeStr(obj["DeviceId"]);
                        StorageDriveInfo d;
                        if (map.TryGetValue(id, out d))
                        {
                            int temp = SafeInt(obj["Temperature"]);
                            if (temp > 0 && temp < 120) d.TemperatureC = temp;
                            if (obj["Wear"] != null) d.WearPercent = SafeInt(obj["Wear"]);
                            ulong re = 0, we = 0;
                            ulong.TryParse(SafeStr(obj["ReadErrorsTotal"]), out re);
                            ulong.TryParse(SafeStr(obj["WriteErrorsTotal"]), out we);
                            d.ReadErrors = re;
                            d.WriteErrors = we;
                        }
                    }
                }
            }
            catch
            {
                // Fallback to Win32_DiskDrive
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Model, InterfaceType, Size, Status FROM Win32_DiskDrive"))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            StorageDriveInfo d = new StorageDriveInfo();
                            d.Model = SafeStr(obj["Model"]).Trim();
                            d.InterfaceType = SafeStr(obj["InterfaceType"]);
                            double sz = 0;
                            double.TryParse(SafeStr(obj["Size"]), out sz);
                            d.SizeGB = Math.Round(sz / (1024.0 * 1024.0 * 1024.0), 0);
                            d.HealthStatus = SafeStr(obj["Status"]);
                            specs.Drives.Add(d);
                        }
                    }
                }
                catch { }
            }
        }

        public static bool CheckUefiMode()
        {
            try
            {
                GetFirmwareEnvironmentVariableA("", "{00000000-0000-0000-0000-000000000000}", IntPtr.Zero, 0);
                int err = Marshal.GetLastWin32Error();
                return err != ERROR_INVALID_FUNCTION;
            }
            catch
            {
                return false;
            }
        }

        public static string CheckSecureBootStatus(bool isUefi)
        {
            if (!isUefi) return "غير مدعوم (Legacy BIOS)";
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("UEFISecureBootEnabled");
                        if (val != null)
                        {
                            int enabled = Convert.ToInt32(val);
                            return enabled == 1 ? "مفعل (Enabled)" : "معطل (Disabled) — مطلوب لألعاب مثل Valorant و EA";
                        }
                    }
                }
            }
            catch { }
            return "غير معروف";
        }

        public static string CheckTpmStatus()
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\CIMV2\Security\MicrosoftTpm");
                scope.Connect();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT SpecVersion, IsEnabled_InitialValue, IsActivated_InitialValue FROM Win32_Tpm")))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string ver = SafeStr(obj["SpecVersion"]);
                        bool enabled = obj["IsEnabled_InitialValue"] != null && Convert.ToBoolean(obj["IsEnabled_InitialValue"]);
                        bool activated = obj["IsActivated_InitialValue"] != null && Convert.ToBoolean(obj["IsActivated_InitialValue"]);
                        string shortVer = ver.Contains("2.0") ? "TPM 2.0" : ("TPM " + ver);
                        if (enabled && activated) return shortVer + " — مفعل وجاهز";
                        return shortVer + " — موجود لكنه غير مفعل";
                    }
                }
                return "غير موجود أو معطل من الـ BIOS";
            }
            catch
            {
                return "يتطلب صلاحية المسؤول للفحص أو غير مفعل";
            }
        }

        private static string DecodeMemoryType(int smbiosType)
        {
            switch (smbiosType)
            {
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 34: return "DDR5";
                case 29: return "LPDDR4";
                case 35: return "LPDDR5";
                default: return "RAM";
            }
        }

        private static string DecodeBusType(int busType)
        {
            switch (busType)
            {
                case 17: return "NVMe";
                case 11: return "SATA";
                case 7: return "USB";
                case 8: return "RAID";
                default: return "Disk";
            }
        }

        private static string DecodeHealthStatus(int status)
        {
            switch (status)
            {
                case 0: return "سليم (Healthy)";
                case 1: return "تحذير (Warning)";
                case 2: return "تالف/خطر (Unhealthy)";
                default: return "غير معروف";
            }
        }

        public static string SafeStr(object obj)
        {
            return obj == null ? "" : obj.ToString();
        }

        public static int SafeInt(object obj)
        {
            if (obj == null) return 0;
            int val = 0;
            int.TryParse(obj.ToString(), out val);
            return val;
        }
    }
}
