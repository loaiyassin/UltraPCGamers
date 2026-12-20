using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Management;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using GamingPCDoctor.Models;

namespace GamingPCDoctor.Services
{
    public class TemperatureMonitorService : IDisposable
    {
        // --- Win32 Memory API ---
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        // --- AMD ADL Native Fallback (for AMD GPUs when LibreHardwareMonitorLib is not installed) ---
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr ADL_Main_Memory_Alloc(int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLTemperature
        {
            public int Size;
            public int Temperature; // millidegrees Celsius
        }

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL_Main_Control_Create(ADL_Main_Memory_Alloc callback, int enumConnectedAdapters);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL_Main_Control_Destroy();
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL_Adapter_NumberOfAdapters_Get(ref int numAdapters);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL_Overdrive5_Temperature_Get(int adapterIndex, int thermalControllerIndex, ref ADLTemperature temperature);

        private static IntPtr AdlAlloc(int size)
        {
            return Marshal.AllocCoTaskMem(size);
        }

        // --- Dynamic LibreHardwareMonitorLib (Optional Tier-1 Ring0 SuperIO/SMBus Engine) ---
        private object _lhmComputer;
        private Type _lhmComputerType;
        private bool _lhmLoaded;
        private PerformanceCounter _cpuCounter;
        private bool _hasNvidiaSmi;
        private string _nvidiaSmiPath;
        private string _cachedCpuName = "";
        private string _cachedBoardName = "";
        private string _cachedGpuName = "";
        private string _cachedRamSummary = "";

        public bool IsAdvancedSensorEngineActive
        {
            get { return _lhmLoaded; }
        }

        public string LhmDllPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LibreHardwareMonitorLib.dll"); }
        }

        public TemperatureMonitorService()
        {
            try
            {
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                _cpuCounter.NextValue();
            }
            catch { }

            LocateNvidiaSmi();
            TryLoadLibreHardwareMonitor();
        }

        public void SetCachedHardwareNames(SystemSpecs specs, List<DriverItem> drivers)
        {
            if (specs != null)
            {
                _cachedCpuName = specs.CpuName ?? "";
                _cachedBoardName = string.Format("{0} {1}", specs.MotherboardManufacturer ?? "", specs.MotherboardModel ?? "").Trim();
                if (specs.RamModules != null && specs.RamModules.Count > 0)
                {
                    RamModuleInfo r0 = specs.RamModules[0];
                    _cachedRamSummary = string.Format("{0} GB {1} ({2}x, {3} MHz)",
                        specs.TotalRamGB, r0.MemoryType, specs.RamModules.Count, r0.ConfiguredSpeedMHz);
                }
                else
                {
                    _cachedRamSummary = string.Format("{0} GB RAM", specs.TotalRamGB);
                }
            }
            if (drivers != null)
            {
                foreach (DriverItem d in drivers)
                {
                    if (d.Category != null && d.Category.Contains("GPU") && !string.IsNullOrEmpty(d.DeviceName))
                    {
                        _cachedGpuName = d.DeviceName;
                        if (d.DeviceName.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            d.DeviceName.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            d.DeviceName.IndexOf("RX ", StringComparison.OrdinalIgnoreCase) >= 0)
                            break;
                    }
                }
            }
        }

        private void LocateNvidiaSmi()
        {
            string[] candidates = new string[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe")
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c))
                {
                    _hasNvidiaSmi = true;
                    _nvidiaSmiPath = c;
                    break;
                }
            }
        }

        public bool TryLoadLibreHardwareMonitor()
        {
            if (_lhmLoaded) return true;
            try
            {
                string dllPath = LhmDllPath;
                if (!File.Exists(dllPath)) return false;

                Assembly asm = Assembly.LoadFrom(dllPath);
                Type compType = asm.GetType("LibreHardwareMonitor.Hardware.Computer");
                if (compType == null) return false;

                object comp = Activator.CreateInstance(compType);
                SetProp(comp, "IsCpuEnabled", true);
                SetProp(comp, "IsGpuEnabled", true);
                SetProp(comp, "IsMotherboardEnabled", true);
                SetProp(comp, "IsMemoryEnabled", true);
                SetProp(comp, "IsStorageEnabled", true);
                SetProp(comp, "IsControllerEnabled", true);

                MethodInfo openMethod = compType.GetMethod("Open");
                if (openMethod != null) openMethod.Invoke(comp, null);

                _lhmComputer = comp;
                _lhmComputerType = compType;
                _lhmLoaded = true;
                return true;
            }
            catch
            {
                _lhmLoaded = false;
                return false;
            }
        }

        /// <summary>
        /// Downloads the official LibreHardwareMonitor release from GitHub and extracts LibreHardwareMonitorLib.dll
        /// next to GamingPCDoctor.exe to unlock full Motherboard SuperIO (VRM/Chipset/Fans) & DDR4/DDR5 RAM DIMM sensors.
        /// </summary>
        public bool DownloadAndEnableAdvancedSensors(Action<string> log)
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                if (log != null) log("جاري الاتصال بـ GitHub الرسمي لتحميل مكتبة LibreHardwareMonitorLib...");

                string releaseJson = "";
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "GamingPCDoctor/1.0");
                    releaseJson = wc.DownloadString("https://api.github.com/repos/LibreHardwareMonitor/LibreHardwareMonitor/releases/latest");
                }

                // Extract .zip download URL (prefer net472 or standard zip)
                MatchCollection matches = Regex.Matches(releaseJson, "\"browser_download_url\"\\s*:\\s*\"([^\"]+\\.zip)\"", RegexOptions.IgnoreCase);
                string zipUrl = null;
                foreach (Match m in matches)
                {
                    string u = m.Groups[1].Value;
                    if (u.IndexOf("net472", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        zipUrl = u;
                        break;
                    }
                    if (zipUrl == null) zipUrl = u;
                }

                if (string.IsNullOrEmpty(zipUrl))
                {
                    if (log != null) log("تعذر العثور على رابط التحميل في إصدارات GitHub.");
                    return false;
                }

                string tempZip = Path.Combine(Path.GetTempPath(), "LibreHardwareMonitor_latest.zip");
                if (log != null) log("جاري تحميل: " + zipUrl);
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "GamingPCDoctor/1.0");
                    wc.DownloadFile(zipUrl, tempZip);
                }

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                bool extractedDll = false;
                using (ZipArchive archive = ZipFile.OpenRead(tempZip))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string fn = entry.Name;
                        if (string.Equals(fn, "LibreHardwareMonitorLib.dll", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "HidSharp.dll", StringComparison.OrdinalIgnoreCase))
                        {
                            string dest = Path.Combine(baseDir, fn);
                            entry.ExtractToFile(dest, true);
                            if (fn.IndexOf("LibreHardwareMonitorLib", StringComparison.OrdinalIgnoreCase) >= 0)
                                extractedDll = true;
                        }
                    }
                }

                try { File.Delete(tempZip); } catch { }

                if (extractedDll)
                {
                    if (log != null) log("تم تثبيت LibreHardwareMonitorLib.dll بنجاح! جاري تفعيل مستشعرات اللوحة الأم والرام...");
                    return TryLoadLibreHardwareMonitor();
                }

                if (log != null) log("لم يتم العثور على LibreHardwareMonitorLib.dll داخل الأرشيف.");
                return false;
            }
            catch (Exception ex)
            {
                if (log != null) log("فشل تحميل محرك المستشعرات المتقدم: " + ex.Message);
                return false;
            }
        }

        public HardwareTempSnapshot CaptureSnapshot()
        {
            HardwareTempSnapshot snap = new HardwareTempSnapshot();
            snap.Timestamp = DateTime.Now;
            snap.CpuName = _cachedCpuName;
            snap.MotherboardName = _cachedBoardName;
            snap.GpuName = _cachedGpuName;
            snap.RamSummary = _cachedRamSummary;
            snap.UsingAdvancedSensors = _lhmLoaded;

            // Always read accurate RAM Used/Total & CPU Load via OS APIs
            ReadOsMemoryAndCpu(snap);

            // Tier 1: Full Ring-0 Sensors via LibreHardwareMonitorLib (if loaded)
            if (_lhmLoaded && _lhmComputer != null)
            {
                snap.SensorEngineNote = "محرك المستشعرات المتقدم نشط (LibreHardwareMonitorLib — قراءة مباشرة للوحة الأم والرام والمعالج وكرت الشاشة)";
                ReadFromLibreHardwareMonitor(snap);
            }
            else
            {
                snap.SensorEngineNote = "الوضع القياسي (Native Windows/NVIDIA/AMD) — للحصول على حرارة اللوحة الأم (VRM/Chipset) وحساسات شرائح الرام DDR4/DDR5 اضغط زر 'تفعيل المستشعرات المتقدمة'.";
                // Also try WMI if OpenHardwareMonitor / LibreHardwareMonitor app is already running on the PC
                ReadExternalMonitorWmi(snap);
            }

            // Tier 2 Native Fallbacks (fills any missing GPU / Motherboard / Storage readings)
            if (!snap.GpuTempC.HasValue && _hasNvidiaSmi)
            {
                ReadNvidiaSmi(snap);
            }
            if (!snap.GpuTempC.HasValue)
            {
                ReadAmdAdl(snap);
            }
            if (!snap.MotherboardTempC.HasValue)
            {
                ReadAcpiThermalZones(snap);
            }
            if (!snap.MaxStorageTempC.HasValue)
            {
                ReadStorageTempsWmi(snap);
            }

            // Generate Thermal Health Alerts
            EvaluateThermalAlerts(snap);
            return snap;
        }

        private void ReadOsMemoryAndCpu(HardwareTempSnapshot snap)
        {
            try
            {
                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem))
                {
                    snap.RamTotalGB = Math.Round(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 1);
                    double availGB = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                    snap.RamUsedGB = Math.Round(snap.RamTotalGB - availGB, 1);
                    snap.RamUsagePercent = mem.dwMemoryLoad;
                }
            }
            catch { }

            try
            {
                if (_cpuCounter != null)
                {
                    snap.CpuLoadPercent = Math.Round(_cpuCounter.NextValue(), 1);
                }
            }
            catch { }
        }

        private void ReadFromLibreHardwareMonitor(HardwareTempSnapshot snap)
        {
            try
            {
                PropertyInfo hwProp = _lhmComputerType.GetProperty("Hardware");
                IEnumerable hardwareList = hwProp.GetValue(_lhmComputer, null) as IEnumerable;
                if (hardwareList == null) return;

                foreach (object hw in hardwareList)
                {
                    UpdateAndCollectLhmHardware(hw, snap, null);
                }
            }
            catch { }
        }

        private void UpdateAndCollectLhmHardware(object hw, HardwareTempSnapshot snap, string parentType)
        {
            try
            {
                Type t = hw.GetType();
                MethodInfo upd = t.GetMethod("Update");
                if (upd != null) upd.Invoke(hw, null);

                string hwName = Convert.ToString(GetProp(hw, "Name"));
                string hwType = Convert.ToString(GetProp(hw, "HardwareType"));
                string effectiveType = string.IsNullOrEmpty(parentType) ? hwType : parentType;

                IEnumerable sensors = GetProp(hw, "Sensors") as IEnumerable;
                if (sensors != null)
                {
                    foreach (object sensor in sensors)
                    {
                        object rawVal = GetProp(sensor, "Value");
                        if (rawVal == null) continue;
                        double val = Convert.ToDouble(rawVal);
                        if (double.IsNaN(val) || double.IsInfinity(val)) continue;

                        string sName = Convert.ToString(GetProp(sensor, "Name"));
                        string sType = Convert.ToString(GetProp(sensor, "SensorType"));

                        string comp = MapLhmComponent(effectiveType, sName);
                        string unit = MapSensorUnit(sType);
                        if (string.IsNullOrEmpty(unit)) continue;

                        SensorReading r = new SensorReading();
                        r.Component = comp;
                        r.HardwareName = hwName;
                        r.SensorName = sName;
                        r.SensorType = sType;
                        r.Value = Math.Round(val, 1);
                        r.Unit = unit;
                        r.Source = "LibreHardwareMonitorLib";
                        r.Status = ClassifySensorStatus(comp, sType, val);
                        snap.AllReadings.Add(r);

                        // Map primary dashboard values
                        string snLower = (sName ?? "").ToLowerInvariant();
                        if (comp == "GPU")
                        {
                            if (!string.IsNullOrEmpty(hwName)) snap.GpuName = hwName;
                            if (sType == "Temperature")
                            {
                                if (snLower.Contains("hot spot") || snLower.Contains("hotspot"))
                                    snap.GpuHotspotC = Math.Round(val, 1);
                                else if (!snap.GpuTempC.HasValue || snLower.Contains("core"))
                                    snap.GpuTempC = Math.Round(val, 1);
                            }
                            else if (sType == "Load" && snLower.Contains("core")) snap.GpuLoadPercent = Math.Round(val, 1);
                            else if (sType == "Control" || (sType == "Load" && snLower.Contains("fan"))) snap.GpuFanPercent = Math.Round(val, 0);
                            else if (sType == "Power") snap.GpuPowerW = Math.Round(val, 1);
                            else if (sType == "SmallData" && snLower.Contains("memory used")) snap.GpuVramUsedMB = Math.Round(val, 0);
                            else if (sType == "SmallData" && snLower.Contains("memory total")) snap.GpuVramTotalMB = Math.Round(val, 0);
                        }
                        else if (comp == "CPU")
                        {
                            if (!string.IsNullOrEmpty(hwName)) snap.CpuName = hwName;
                            if (sType == "Temperature")
                            {
                                if (snLower.Contains("package") || snLower.Contains("tctl") || snLower.Contains("tdie") || snLower.Contains("core average") || !snap.CpuTempC.HasValue)
                                    snap.CpuTempC = Math.Round(val, 1);
                            }
                            else if (sType == "Load" && snLower.Contains("total"))
                                snap.CpuLoadPercent = Math.Round(val, 1);
                        }
                        else if (comp == "Motherboard")
                        {
                            if (!string.IsNullOrEmpty(hwName) && effectiveType == "Motherboard" && string.IsNullOrEmpty(snap.MotherboardName))
                                snap.MotherboardName = hwName;
                            if (sType == "Temperature" && val > 5 && val < 130)
                            {
                                if (snLower.Contains("vrm") || snLower.Contains("mos"))
                                    snap.VrmTempC = Math.Round(val, 1);
                                else if (snLower.Contains("chipset") || snLower.Contains("pch"))
                                    snap.ChipsetTempC = Math.Round(val, 1);
                                else if (!snap.MotherboardTempC.HasValue || snLower.Contains("motherboard") || snLower.Contains("system") || snLower.Contains("mainboard"))
                                    snap.MotherboardTempC = Math.Round(val, 1);
                            }
                        }
                        else if (comp == "RAM")
                        {
                            if (sType == "Temperature" && val > 5 && val < 110)
                            {
                                if (!snap.RamTempC.HasValue || val > snap.RamTempC.Value)
                                    snap.RamTempC = Math.Round(val, 1);
                            }
                        }
                        else if (comp == "Storage")
                        {
                            if (sType == "Temperature" && val > 5 && val < 110)
                            {
                                if (!snap.MaxStorageTempC.HasValue || val > snap.MaxStorageTempC.Value)
                                {
                                    snap.MaxStorageTempC = Math.Round(val, 1);
                                    snap.HottestDriveName = hwName;
                                }
                            }
                        }
                    }
                }

                // Recurse SubHardware (SuperIO chips live inside Motherboard SubHardware!)
                IEnumerable subHw = GetProp(hw, "SubHardware") as IEnumerable;
                if (subHw != null)
                {
                    foreach (object sub in subHw)
                    {
                        UpdateAndCollectLhmHardware(sub, snap, effectiveType);
                    }
                }
            }
            catch { }
        }

        private void ReadNvidiaSmi(HardwareTempSnapshot snap)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = _nvidiaSmiPath;
                psi.Arguments = "--query-gpu=name,temperature.gpu,fan.speed,utilization.gpu,memory.used,memory.total,power.draw --format=csv,noheader,nounits";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    if (string.IsNullOrWhiteSpace(output)) return;

                    string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string line in lines)
                    {
                        string[] parts = line.Split(',');
                        if (parts.Length < 6) continue;
                        string name = parts[0].Trim();
                        snap.GpuName = name;

                        double temp, fan, load, memUsed, memTotal, power;
                        if (TryParseDouble(parts[1], out temp))
                        {
                            snap.GpuTempC = temp;
                            snap.AllReadings.Add(MakeReading("GPU", name, "GPU Core Temperature", "Temperature", temp, "°C", "NVIDIA NVML"));
                        }
                        if (TryParseDouble(parts[2], out fan))
                        {
                            snap.GpuFanPercent = fan;
                            snap.AllReadings.Add(MakeReading("GPU", name, "GPU Fan Speed", "Fan", fan, "%", "NVIDIA NVML"));
                        }
                        if (TryParseDouble(parts[3], out load))
                        {
                            snap.GpuLoadPercent = load;
                            snap.AllReadings.Add(MakeReading("GPU", name, "GPU Core Load", "Load", load, "%", "NVIDIA NVML"));
                        }
                        if (TryParseDouble(parts[4], out memUsed) && TryParseDouble(parts[5], out memTotal))
                        {
                            snap.GpuVramUsedMB = memUsed;
                            snap.GpuVramTotalMB = memTotal;
                            snap.AllReadings.Add(MakeReading("GPU", name, "VRAM Used", "Memory", memUsed, "MB", "NVIDIA NVML"));
                        }
                        if (parts.Length >= 7 && TryParseDouble(parts[6], out power))
                        {
                            snap.GpuPowerW = Math.Round(power, 1);
                            snap.AllReadings.Add(MakeReading("GPU", name, "GPU Power Draw", "Power", Math.Round(power, 1), "W", "NVIDIA NVML"));
                        }
                        break; // primary NVIDIA GPU
                    }
                }
            }
            catch { }
        }

        private void ReadAmdAdl(HardwareTempSnapshot snap)
        {
            try
            {
                ADL_Main_Memory_Alloc alloc = new ADL_Main_Memory_Alloc(AdlAlloc);
                if (ADL_Main_Control_Create(alloc, 1) != 0) return;
                try
                {
                    int numAdapters = 0;
                    if (ADL_Adapter_NumberOfAdapters_Get(ref numAdapters) == 0 && numAdapters > 0)
                    {
                        for (int i = 0; i < numAdapters; i++)
                        {
                            ADLTemperature temp = new ADLTemperature();
                            temp.Size = Marshal.SizeOf(typeof(ADLTemperature));
                            if (ADL_Overdrive5_Temperature_Get(i, 0, ref temp) == 0 && temp.Temperature > 0)
                            {
                                double c = Math.Round(temp.Temperature / 1000.0, 1);
                                if (c > 10 && c < 125)
                                {
                                    snap.GpuTempC = c;
                                    snap.AllReadings.Add(MakeReading("GPU", string.IsNullOrEmpty(snap.GpuName) ? "AMD Radeon GPU" : snap.GpuName,
                                        "GPU Temperature", "Temperature", c, "°C", "AMD ADL"));
                                    break;
                                }
                            }
                        }
                    }
                }
                finally
                {
                    try { ADL_Main_Control_Destroy(); } catch { }
                }
            }
            catch { }
        }

        private void ReadExternalMonitorWmi(HardwareTempSnapshot snap)
        {
            string[] namespaces = new string[] { @"\\.\root\LibreHardwareMonitor", @"\\.\root\OpenHardwareMonitor" };
            foreach (string ns in namespaces)
            {
                try
                {
                    ManagementScope scope = new ManagementScope(ns);
                    scope.Connect();
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Name, SensorType, Value, Parent FROM Sensor WHERE SensorType='Temperature'")))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            string name = SystemInfoService.SafeStr(obj["Name"]);
                            string parent = SystemInfoService.SafeStr(obj["Parent"]).ToLowerInvariant();
                            double val = 0;
                            if (!double.TryParse(SystemInfoService.SafeStr(obj["Value"]), out val) || val <= 0 || val > 130) continue;

                            string comp = "Motherboard";
                            if (parent.Contains("gpu")) comp = "GPU";
                            else if (parent.Contains("cpu")) comp = "CPU";
                            else if (parent.Contains("ram") || name.ToLowerInvariant().Contains("dimm")) comp = "RAM";
                            else if (parent.Contains("nvme") || parent.Contains("hdd")) comp = "Storage";

                            snap.AllReadings.Add(MakeReading(comp, parent, name, "Temperature", Math.Round(val, 1), "°C", "External WMI"));
                            if (comp == "GPU" && !snap.GpuTempC.HasValue) snap.GpuTempC = Math.Round(val, 1);
                            else if (comp == "CPU" && !snap.CpuTempC.HasValue) snap.CpuTempC = Math.Round(val, 1);
                            else if (comp == "Motherboard" && !snap.MotherboardTempC.HasValue) snap.MotherboardTempC = Math.Round(val, 1);
                            else if (comp == "RAM" && !snap.RamTempC.HasValue) snap.RamTempC = Math.Round(val, 1);
                        }
                    }
                    if (snap.AllReadings.Count > 0) return;
                }
                catch { }
            }
        }

        private void ReadAcpiThermalZones(HardwareTempSnapshot snap)
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\WMI");
                scope.Connect();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature")))
                {
                    int idx = 1;
                    foreach (ManagementObject obj in s.Get())
                    {
                        double raw = 0;
                        if (double.TryParse(SystemInfoService.SafeStr(obj["CurrentTemperature"]), out raw) && raw > 2732)
                        {
                            double c = Math.Round((raw / 10.0) - 273.15, 1);
                            if (c > 10 && c < 120)
                            {
                                string zoneName = "ACPI Thermal Zone #" + idx;
                                snap.AllReadings.Add(MakeReading("Motherboard", snap.MotherboardName, zoneName, "Temperature", c, "°C", "ACPI WMI"));
                                if (!snap.MotherboardTempC.HasValue) snap.MotherboardTempC = c;
                                idx++;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void ReadStorageTempsWmi(HardwareTempSnapshot snap)
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                scope.Connect();
                Dictionary<string, string> diskNames = new Dictionary<string, string>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DeviceId, FriendlyName FROM MSFT_PhysicalDisk")))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        diskNames[SystemInfoService.SafeStr(obj["DeviceId"])] = SystemInfoService.SafeStr(obj["FriendlyName"]).Trim();
                    }
                }
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DeviceId, Temperature FROM MSFT_StorageReliabilityCounter")))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        int temp = SystemInfoService.SafeInt(obj["Temperature"]);
                        if (temp > 5 && temp < 115)
                        {
                            string id = SystemInfoService.SafeStr(obj["DeviceId"]);
                            string dName = diskNames.ContainsKey(id) ? diskNames[id] : ("Disk #" + id);
                            snap.AllReadings.Add(MakeReading("Storage", dName, "Drive Temperature", "Temperature", temp, "°C", "Windows Storage SMART"));
                            if (!snap.MaxStorageTempC.HasValue || temp > snap.MaxStorageTempC.Value)
                            {
                                snap.MaxStorageTempC = temp;
                                snap.HottestDriveName = dName;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void EvaluateThermalAlerts(HardwareTempSnapshot snap)
        {
            if (snap.GpuTempC.HasValue && snap.GpuTempC.Value >= 85)
                snap.ThermalAlertsArabic.Add(string.Format("تحذير حرارة كرت الشاشة ({0}°C)! حرارة خطرة قد تسبب كراش الألعاب — افحص المراوح وتهوية الكيس ومعجون الكرت.", snap.GpuTempC.Value));
            else if (snap.GpuTempC.HasValue && snap.GpuTempC.Value >= 78)
                snap.ThermalAlertsArabic.Add(string.Format("حرارة كرت الشاشة مرتفعة نسبياً ({0}°C) — راقبها تحت الضغط.", snap.GpuTempC.Value));

            if (snap.GpuHotspotC.HasValue && snap.GpuHotspotC.Value >= 100)
                snap.ThermalAlertsArabic.Add(string.Format("حرارة GPU Hotspot عالية جداً ({0}°C)! غالباً المعجون الحراري أو الـ Thermal Pads تحتاج تغيير.", snap.GpuHotspotC.Value));

            if (snap.CpuTempC.HasValue && snap.CpuTempC.Value >= 88)
                snap.ThermalAlertsArabic.Add(string.Format("تحذير حرارة المعالج ({0}°C)! المعالج يصل للاختناق الحراري — افحص المبرد والمعجون الحراري.", snap.CpuTempC.Value));

            if (snap.MotherboardTempC.HasValue && snap.MotherboardTempC.Value >= 75)
                snap.ThermalAlertsArabic.Add(string.Format("حرارة اللوحة الأم مرتفعة ({0}°C) — افحص تدفق الهواء داخل الكيس.", snap.MotherboardTempC.Value));

            if (snap.VrmTempC.HasValue && snap.VrmTempC.Value >= 90)
                snap.ThermalAlertsArabic.Add(string.Format("حرارة دوائر الطاقة VRM مرتفعة جداً ({0}°C)! قد تسبب انخفاض فريمات أو ريستارت.", snap.VrmTempC.Value));

            if (snap.RamTempC.HasValue && snap.RamTempC.Value >= 55)
                snap.ThermalAlertsArabic.Add(string.Format("حرارة الرامات مرتفعة ({0}°C)! قد تسبب أخطاء ذاكرة وكراش مفاجئ للألعاب خاصة عند تفعيل XMP/EXPO.", snap.RamTempC.Value));

            if (snap.MaxStorageTempC.HasValue && snap.MaxStorageTempC.Value >= 68)
                snap.ThermalAlertsArabic.Add(string.Format("حرارة قرص التخزين {0} مرتفعة ({1}°C) — ينصح بتركيب مشتت NVMe.", snap.HottestDriveName ?? "", snap.MaxStorageTempC.Value));

            if (snap.RamUsagePercent.HasValue && snap.RamUsagePercent.Value >= 90)
                snap.ThermalAlertsArabic.Add(string.Format("استهلاك الرام مرتفع جداً ({0}%) — قد تغلق الألعاب بسبب نفاد الذاكرة.", snap.RamUsagePercent.Value));

            if (snap.ThermalAlertsArabic.Count == 0)
                snap.ThermalAlertsArabic.Add("درجات الحرارة المقروءة ضمن النطاق الطبيعي والآمن.");
        }

        private SensorReading MakeReading(string comp, string hw, string name, string type, double val, string unit, string source)
        {
            SensorReading r = new SensorReading();
            r.Component = comp;
            r.HardwareName = hw;
            r.SensorName = name;
            r.SensorType = type;
            r.Value = val;
            r.Unit = unit;
            r.Source = source;
            r.Status = ClassifySensorStatus(comp, type, val);
            return r;
        }

        private static CheckStatus ClassifySensorStatus(string comp, string type, double val)
        {
            if (type != "Temperature") return CheckStatus.Info;
            if (comp == "RAM")
            {
                if (val >= 58) return CheckStatus.Error;
                if (val >= 48) return CheckStatus.Warning;
                return CheckStatus.Ok;
            }
            if (comp == "Storage")
            {
                if (val >= 70) return CheckStatus.Error;
                if (val >= 58) return CheckStatus.Warning;
                return CheckStatus.Ok;
            }
            if (val >= 85) return CheckStatus.Error;
            if (val >= 72) return CheckStatus.Warning;
            return CheckStatus.Ok;
        }

        private static string MapLhmComponent(string hwType, string sensorName)
        {
            string t = (hwType ?? "").ToLowerInvariant();
            string s = (sensorName ?? "").ToLowerInvariant();
            if (t.Contains("gpu")) return "GPU";
            if (t.Contains("cpu")) return "CPU";
            if (t.Contains("memory") || s.Contains("dimm") || s.Contains("spd")) return "RAM";
            if (t.Contains("motherboard") || t.Contains("superio") || t.Contains("embedded")) return "Motherboard";
            if (t.Contains("storage")) return "Storage";
            return "Motherboard";
        }

        private static string MapSensorUnit(string sType)
        {
            switch (sType)
            {
                case "Temperature": return "°C";
                case "Load": return "%";
                case "Control": return "%";
                case "Fan": return "RPM";
                case "Power": return "W";
                case "Voltage": return "V";
                case "Clock": return "MHz";
                case "SmallData": return "MB";
                case "Data": return "GB";
                default: return "";
            }
        }

        private static bool TryParseDouble(string s, out double val)
        {
            return double.TryParse((s ?? "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out val);
        }

        private static void SetProp(object obj, string propName, object val)
        {
            PropertyInfo p = obj.GetType().GetProperty(propName);
            if (p != null && p.CanWrite) p.SetValue(obj, val, null);
        }

        private static object GetProp(object obj, string propName)
        {
            PropertyInfo p = obj.GetType().GetProperty(propName);
            return p != null ? p.GetValue(obj, null) : null;
        }

        public void Dispose()
        {
            try
            {
                if (_lhmLoaded && _lhmComputer != null && _lhmComputerType != null)
                {
                    MethodInfo closeMethod = _lhmComputerType.GetMethod("Close");
                    if (closeMethod != null) closeMethod.Invoke(_lhmComputer, null);
                }
            }
            catch { }
            try { if (_cpuCounter != null) _cpuCounter.Dispose(); } catch { }
        }
    }
}
