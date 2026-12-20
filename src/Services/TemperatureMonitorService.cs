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
using Microsoft.Win32;
using GamingPCDoctor.Models;
using GamingPCDoctor.UI;

namespace GamingPCDoctor.Services
{
    public class TemperatureMonitorService : IDisposable
    {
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

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr ADL_Main_Memory_Alloc(int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLTemperature
        {
            public int Size;
            public int Temperature;
        }

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL_Main_Control_Create(ADL_Main_Memory_Alloc callback, int enumConnectedAdapters);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL_Main_Control_Destroy();
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL_Adapter_NumberOfAdapters_Get(ref int numAdapters);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL_Overdrive5_Temperature_Get(int adapterIndex, int thermalControllerIndex, ref ADLTemperature temperature);

        private static IntPtr AdlAlloc(int size) { return Marshal.AllocCoTaskMem(size); }

        private static bool _resolverHooked;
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

        public bool IsAdvancedSensorEngineActive { get { return _lhmLoaded; } }

        public bool IsPawnIoInstalled
        {
            get
            {
                try
                {
                    using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO"))
                    {
                        if (rk != null) return true;
                    }
                }
                catch { }
                return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO", "PawnIO.sys"));
            }
        }

        private static string AppDir
        {
            get
            {
                try
                {
                    string loc = Assembly.GetExecutingAssembly().Location;
                    if (!string.IsNullOrEmpty(loc)) return Path.GetDirectoryName(loc);
                }
                catch { }
                return AppDomain.CurrentDomain.BaseDirectory;
            }
        }

        public string LibsFolder
        {
            get { return Path.Combine(AppDir, "Libs"); }
        }

        public string LhmDllPath
        {
            get
            {
                string inLibs = Path.Combine(LibsFolder, "LibreHardwareMonitorLib.dll");
                if (File.Exists(inLibs)) return inLibs;
                return Path.Combine(AppDir, "LibreHardwareMonitorLib.dll");
            }
        }

        public TemperatureMonitorService()
        {
            HookLibsResolver();
            try
            {
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                _cpuCounter.NextValue();
            }
            catch { }

            LocateNvidiaSmi();
            TryLoadLibreHardwareMonitor();
        }

        private void HookLibsResolver()
        {
            if (_resolverHooked) return;
            _resolverHooked = true;
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args)
            {
                try
                {
                    string shortName = new AssemblyName(args.Name).Name + ".dll";
                    string candidate = Path.Combine(LibsFolder, shortName);
                    if (File.Exists(candidate)) return Assembly.LoadFrom(candidate);
                    string rootCand = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, shortName);
                    if (File.Exists(rootCand)) return Assembly.LoadFrom(rootCand);
                }
                catch { }
                return null;
            };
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
                    _cachedRamSummary = string.Format("{0} GB {1} ({2}x @ {3} MHz)",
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
            CloseLhm();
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

        private void CloseLhm()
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
            _lhmComputer = null;
            _lhmLoaded = false;
        }

        /// <summary>
        /// Downloads and installs the official Microsoft-signed PawnIO kernel driver required by LibreHardwareMonitorLib
        /// to read real AMD Ryzen / Intel CPU temperatures, Motherboard SuperIO VRM/Chipset/Fans, and DDR4/DDR5 RAM sensors.
        /// Also downloads LibreHardwareMonitorLib (.NET 4.7.2) into Libs\ if missing.
        /// </summary>
        public bool InstallSignedSensorDriverAndEnable(Action<string> log)
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

                // 1. Ensure LibreHardwareMonitorLib.dll (.NET 4.7.2) is present
                if (!File.Exists(LhmDllPath))
                {
                    if (log != null) log(L.T("جاري تحميل مكتبة المستشعرات LibreHardwareMonitorLib (.NET 4.7.2)...", "Downloading LibreHardwareMonitorLib (.NET 4.7.2)..."));
                    string releaseJson = "";
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "UltraPCGamers/2.5");
                        releaseJson = wc.DownloadString("https://api.github.com/repos/LibreHardwareMonitor/LibreHardwareMonitor/releases/latest");
                    }

                    MatchCollection matches = Regex.Matches(releaseJson, "\"browser_download_url\"\\s*:\\s*\"([^\"]+\\.zip)\"", RegexOptions.IgnoreCase);
                    string zipUrl = null;
                    foreach (Match m in matches)
                    {
                        string u = m.Groups[1].Value;
                        if (u.EndsWith("/LibreHardwareMonitor.zip", StringComparison.OrdinalIgnoreCase))
                        {
                            zipUrl = u;
                            break;
                        }
                        if (zipUrl == null && u.IndexOf("NET.10", StringComparison.OrdinalIgnoreCase) < 0) zipUrl = u;
                    }

                    if (!string.IsNullOrEmpty(zipUrl))
                    {
                        string tmpZip = Path.Combine(Path.GetTempPath(), "LHM_net472.zip");
                        using (WebClient wc = new WebClient())
                        {
                            wc.Headers.Add("User-Agent", "UltraPCGamers/2.5");
                            wc.DownloadFile(zipUrl, tmpZip);
                        }
                        Directory.CreateDirectory(LibsFolder);
                        using (ZipArchive archive = ZipFile.OpenRead(tmpZip))
                        {
                            foreach (ZipArchiveEntry entry in archive.Entries)
                            {
                                if (entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                                    !entry.Name.StartsWith("OxyPlot", StringComparison.OrdinalIgnoreCase) &&
                                    !entry.Name.StartsWith("Aga.", StringComparison.OrdinalIgnoreCase) &&
                                    !entry.Name.StartsWith("Microsoft.Win32.TaskScheduler", StringComparison.OrdinalIgnoreCase))
                                {
                                    entry.ExtractToFile(Path.Combine(LibsFolder, entry.Name), true);
                                }
                            }
                        }
                        try { File.Delete(tmpZip); } catch { }
                    }
                }

                // 2. Install Microsoft-signed PawnIO driver if not installed (unlocks real CPU Tctl/Tdie + Motherboard SuperIO + RAM SPD!)
                if (!IsPawnIoInstalled)
                {
                    if (log != null) log(L.T("جاري تحميل تعريف مستشعرات المعالج واللوحة الرسمي المعتمد (PawnIO)...", "Downloading official signed CPU/Board sensor driver (PawnIO)..."));
                    string pawnJson = "";
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "UltraPCGamers/2.5");
                        pawnJson = wc.DownloadString("https://api.github.com/repos/namazso/PawnIO.Setup/releases/latest");
                    }

                    Match mExe = Regex.Match(pawnJson, "\"browser_download_url\"\\s*:\\s*\"([^\"]+PawnIO_setup\\.exe)\"", RegexOptions.IgnoreCase);
                    if (mExe.Success)
                    {
                        string exeUrl = mExe.Groups[1].Value;
                        string localInstaller = Path.Combine(Path.GetTempPath(), "PawnIO_setup.exe");
                        using (WebClient wc = new WebClient())
                        {
                            wc.Headers.Add("User-Agent", "UltraPCGamers/2.5");
                            wc.DownloadFile(exeUrl, localInstaller);
                        }

                        if (log != null) log(L.T("جاري تثبيت PawnIO بصمت...", "Installing PawnIO silently..."));
                        int code = PackageInstallerService.RunProcess(localInstaller, "-install -silent", log, 60000);
                        if (log != null) log("PawnIO installer exit code: " + code);
                        try { File.Delete(localInstaller); } catch { }
                    }
                }

                bool ok = TryLoadLibreHardwareMonitor();
                if (log != null) log(ok
                    ? L.T("تم تفعيل مستشعرات المعالج واللوحة والرام بنجاح!", "CPU, Motherboard, and RAM hardware sensors activated!")
                    : L.T("تعذر تفعيل محرك المستشعرات.", "Failed to initialize hardware sensor engine."));
                return ok;
            }
            catch (Exception ex)
            {
                if (log != null) log("Error: " + ex.Message);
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
            snap.UsingAdvancedSensors = _lhmLoaded && IsPawnIoInstalled;

            ReadOsMemoryAndCpu(snap);

            if (_lhmLoaded && _lhmComputer != null)
            {
                ReadFromLibreHardwareMonitor(snap);
            }
            else
            {
                ReadExternalMonitorWmi(snap);
            }

            if (!snap.GpuTempC.HasValue && _hasNvidiaSmi) ReadNvidiaSmi(snap);
            if (!snap.GpuTempC.HasValue) ReadAmdAdl(snap);
            if (!snap.MotherboardTempC.HasValue) ReadAcpiThermalZones(snap);
            if (!snap.MaxStorageTempC.HasValue) ReadStorageTempsWmi(snap);

            if (snap.CpuTempC.HasValue)
            {
                snap.UsingAdvancedSensors = true;
                snap.SensorEngineNote = L.T(
                    "محرك المستشعرات المتقدم نشط — قراءة حقيقية لحرارة المعالج وكرت الشاشة واللوحة الأم والرام والأقراص.",
                    "Advanced Hardware Sensor Engine Active — Real-time CPU, GPU, Motherboard, RAM & NVMe telemetry.");
            }
            else if (!IsPawnIoInstalled)
            {
                snap.SensorEngineNote = L.T(
                    "لإظهار حرارة المعالج (CPU) واللوحة الأم (VRM/Chipset) وحساسات الرام اضغط زر 'تفعيل مستشعرات المعالج واللوحة (PawnIO)' بالأعلى (تثبيت مرة واحدة، معتمد من مايكروسوفت).",
                    "To display real CPU, Motherboard VRM/Chipset & RAM DIMM temps, click 'Enable CPU/Board Sensors (Signed PawnIO)' above (one-time signed driver).");
            }
            else
            {
                snap.SensorEngineNote = L.T(
                    "تأكد من تشغيل البرنامج كمسؤول (Run as Administrator) لقراءة حساسات المعالج واللوحة الأم.",
                    "Make sure the app is running as Administrator to read CPU & Motherboard sensors.");
            }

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
                if (_cpuCounter != null) snap.CpuLoadPercent = Math.Round(_cpuCounter.NextValue(), 1);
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
                foreach (object hw in hardwareList) UpdateAndCollectLhmHardware(hw, snap, null);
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

                        // Ignore 0°C uninitialized/non-privileged temperature readings
                        if (sType == "Temperature" && (val <= 1.5 || val > 130)) continue;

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
                        r.Source = "LibreHardwareMonitor";
                        r.Status = ClassifySensorStatus(comp, sType, val);
                        snap.AllReadings.Add(r);

                        string snLower = (sName ?? "").ToLowerInvariant();
                        if (comp == "GPU")
                        {
                            if (!string.IsNullOrEmpty(hwName)) snap.GpuName = hwName;
                            if (sType == "Temperature")
                            {
                                if (snLower.Contains("hot spot") || snLower.Contains("hotspot")) snap.GpuHotspotC = Math.Round(val, 1);
                                else if (!snap.GpuTempC.HasValue || snLower.Contains("core")) snap.GpuTempC = Math.Round(val, 1);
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
                            if (sType == "Temperature")
                            {
                                if (snLower.Contains("vrm") || snLower.Contains("mos")) snap.VrmTempC = Math.Round(val, 1);
                                else if (snLower.Contains("chipset") || snLower.Contains("pch")) snap.ChipsetTempC = Math.Round(val, 1);
                                else if (!snap.MotherboardTempC.HasValue || snLower.Contains("motherboard") || snLower.Contains("system") || snLower.Contains("mainboard") || snLower.Contains("temperature #1"))
                                    snap.MotherboardTempC = Math.Round(val, 1);
                            }
                        }
                        else if (comp == "RAM")
                        {
                            if (sType == "Temperature" && (!snap.RamTempC.HasValue || val > snap.RamTempC.Value))
                                snap.RamTempC = Math.Round(val, 1);
                        }
                        else if (comp == "Storage")
                        {
                            if (sType == "Temperature" && (!snap.MaxStorageTempC.HasValue || val > snap.MaxStorageTempC.Value))
                            {
                                snap.MaxStorageTempC = Math.Round(val, 1);
                                snap.HottestDriveName = hwName;
                            }
                        }
                    }
                }

                IEnumerable subHw = GetProp(hw, "SubHardware") as IEnumerable;
                if (subHw != null)
                {
                    foreach (object sub in subHw) UpdateAndCollectLhmHardware(sub, snap, effectiveType);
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
                            snap.GpuTempC = Math.Round(temp, 1);
                            snap.AllReadings.Add(MakeReading("GPU", name, "GPU Core Temperature", "Temperature", Math.Round(temp, 1), "°C", "NVIDIA NVML"));
                        }
                        if (TryParseDouble(parts[2], out fan))
                        {
                            snap.GpuFanPercent = Math.Round(fan, 0);
                            snap.AllReadings.Add(MakeReading("GPU", name, "GPU Fan Speed", "Fan", Math.Round(fan, 0), "%", "NVIDIA NVML"));
                        }
                        if (TryParseDouble(parts[3], out load))
                        {
                            snap.GpuLoadPercent = Math.Round(load, 0);
                            snap.AllReadings.Add(MakeReading("GPU", name, "GPU Core Load", "Load", Math.Round(load, 0), "%", "NVIDIA NVML"));
                        }
                        if (TryParseDouble(parts[4], out memUsed) && TryParseDouble(parts[5], out memTotal))
                        {
                            snap.GpuVramUsedMB = Math.Round(memUsed, 0);
                            snap.GpuVramTotalMB = Math.Round(memTotal, 0);
                            snap.AllReadings.Add(MakeReading("GPU", name, "VRAM Used", "Memory", Math.Round(memUsed, 0), "MB", "NVIDIA NVML"));
                        }
                        if (parts.Length >= 7 && TryParseDouble(parts[6], out power))
                        {
                            snap.GpuPowerW = Math.Round(power, 1);
                            snap.AllReadings.Add(MakeReading("GPU", name, "GPU Power Draw", "Power", Math.Round(power, 1), "W", "NVIDIA NVML"));
                        }
                        break;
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
                finally { try { ADL_Main_Control_Destroy(); } catch { } }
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
                            if (!double.TryParse(SystemInfoService.SafeStr(obj["Value"]), out val) || val <= 1.5 || val > 130) continue;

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
                                if (!snap.MotherboardTempC.HasValue && c >= 20.0) snap.MotherboardTempC = c;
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
                    foreach (ManagementObject obj in s.Get()) diskNames[SystemInfoService.SafeStr(obj["DeviceId"])] = SystemInfoService.SafeStr(obj["FriendlyName"]).Trim();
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
                            snap.AllReadings.Add(MakeReading("Storage", dName, "Drive Temperature", "Temperature", temp, "°C", "Storage SMART"));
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
                snap.ThermalAlertsArabic.Add(L.T(
                    string.Format("تحذير حرارة كرت الشاشة ({0}°C)! حرارة خطرة قد تسبب كراش الألعاب — افحص المراوح وتهوية الكيس ومعجون الكرت.", snap.GpuTempC.Value),
                    string.Format("GPU Overheating ({0}°C)! High risk of game crashes — check GPU fans, airflow & thermal paste.", snap.GpuTempC.Value)));
            else if (snap.GpuTempC.HasValue && snap.GpuTempC.Value >= 78)
                snap.ThermalAlertsArabic.Add(L.T(
                    string.Format("حرارة كرت الشاشة مرتفعة نسبياً ({0}°C) — راقبها تحت الضغط.", snap.GpuTempC.Value),
                    string.Format("GPU temperature elevated ({0}°C) — monitor under load.", snap.GpuTempC.Value)));

            if (snap.GpuHotspotC.HasValue && snap.GpuHotspotC.Value >= 100)
                snap.ThermalAlertsArabic.Add(L.T(
                    string.Format("حرارة GPU Hotspot عالية جداً ({0}°C)! يحتاج تغيير معجون أو Thermal Pads.", snap.GpuHotspotC.Value),
                    string.Format("GPU Hot Spot critical ({0}°C)! Repaste / thermal pads recommended.", snap.GpuHotspotC.Value)));

            if (snap.CpuTempC.HasValue && snap.CpuTempC.Value >= 88)
                snap.ThermalAlertsArabic.Add(L.T(
                    string.Format("تحذير حرارة المعالج ({0}°C)! اختناق حراري — افحص المبرد والمعجون والمضخة.", snap.CpuTempC.Value),
                    string.Format("CPU Overheating ({0}°C)! Thermal throttling — check cooler, paste & AIO pump.", snap.CpuTempC.Value)));

            if (snap.MotherboardTempC.HasValue && snap.MotherboardTempC.Value >= 75)
                snap.ThermalAlertsArabic.Add(L.T(
                    string.Format("حرارة اللوحة الأم مرتفعة ({0}°C) — افحص تهوية الكيس.", snap.MotherboardTempC.Value),
                    string.Format("Motherboard temperature high ({0}°C) — check case airflow.", snap.MotherboardTempC.Value)));

            if (snap.VrmTempC.HasValue && snap.VrmTempC.Value >= 90)
                snap.ThermalAlertsArabic.Add(L.T(
                    string.Format("حرارة دوائر الطاقة VRM مرتفعة جداً ({0}°C)!", snap.VrmTempC.Value),
                    string.Format("VRM MOS temperature critical ({0}°C)!", snap.VrmTempC.Value)));

            if (snap.RamTempC.HasValue && snap.RamTempC.Value >= 55)
                snap.ThermalAlertsArabic.Add(L.T(
                    string.Format("حرارة الرامات مرتفعة ({0}°C)! قد تسبب كراش عشوائي مع XMP/EXPO.", snap.RamTempC.Value),
                    string.Format("RAM DIMM temperature high ({0}°C)! May cause random XMP/EXPO crashes.", snap.RamTempC.Value)));

            if (snap.MaxStorageTempC.HasValue && snap.MaxStorageTempC.Value >= 68)
                snap.ThermalAlertsArabic.Add(L.T(
                    string.Format("حرارة القرص {0} مرتفعة ({1}°C) — يفضل مشتت NVMe.", snap.HottestDriveName ?? "", snap.MaxStorageTempC.Value),
                    string.Format("Storage drive {0} running hot ({1}°C) — NVMe heatsink recommended.", snap.HottestDriveName ?? "", snap.MaxStorageTempC.Value)));

            if (snap.ThermalAlertsArabic.Count == 0)
                snap.ThermalAlertsArabic.Add(L.T(
                    "درجات الحرارة المقروءة ضمن النطاق الطبيعي والآمن.",
                    "All detected temperatures are within safe normal operating limits."));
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
            if (comp == "RAM") return val >= 58 ? CheckStatus.Error : (val >= 48 ? CheckStatus.Warning : CheckStatus.Ok);
            if (comp == "Storage") return val >= 70 ? CheckStatus.Error : (val >= 58 ? CheckStatus.Warning : CheckStatus.Ok);
            return val >= 85 ? CheckStatus.Error : (val >= 72 ? CheckStatus.Warning : CheckStatus.Ok);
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
            CloseLhm();
            try { if (_cpuCounter != null) _cpuCounter.Dispose(); } catch { }
        }
    }
}
