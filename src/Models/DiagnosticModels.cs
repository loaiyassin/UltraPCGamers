using System;
using System.Collections.Generic;

namespace GamingPCDoctor.Models
{
    public enum CheckStatus
    {
        Ok,
        Warning,
        Missing,
        Error,
        Info
    }

    public class RamModuleInfo
    {
        public string Slot { get; set; }
        public string Manufacturer { get; set; }
        public string PartNumber { get; set; }
        public double CapacityGB { get; set; }
        public int RatedSpeedMHz { get; set; }
        public int ConfiguredSpeedMHz { get; set; }
        public string MemoryType { get; set; }
    }

    public class StorageDriveInfo
    {
        public string Model { get; set; }
        public string InterfaceType { get; set; }
        public double SizeGB { get; set; }
        public double? TemperatureC { get; set; }
        public int? WearPercent { get; set; }
        public ulong ReadErrors { get; set; }
        public ulong WriteErrors { get; set; }
        public string HealthStatus { get; set; }
    }

    public class SystemSpecs
    {
        public string OsName { get; set; }
        public string OsVersion { get; set; }
        public int OsBuild { get; set; }
        public string CpuName { get; set; }
        public int CpuCores { get; set; }
        public int CpuThreads { get; set; }
        public int CpuMaxClockMHz { get; set; }
        public string MotherboardManufacturer { get; set; }
        public string MotherboardModel { get; set; }
        public string MotherboardVersion { get; set; }
        public double TotalRamGB { get; set; }
        public List<RamModuleInfo> RamModules { get; set; }
        public bool IsXmpLikelyDisabled { get; set; }
        public string RamWarning { get; set; }
        public double SystemDriveFreeGB { get; set; }
        public double SystemDriveTotalGB { get; set; }
        public double PagefileTotalMB { get; set; }
        public bool IsUefiMode { get; set; }
        public string SecureBootStatus { get; set; }
        public string TpmStatus { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsWingetAvailable { get; set; }
        public List<StorageDriveInfo> Drives { get; set; }

        public SystemSpecs()
        {
            RamModules = new List<RamModuleInfo>();
            Drives = new List<StorageDriveInfo>();
        }
    }

    public class RuntimeItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string PurposeArabic { get; set; }
        public bool IsInstalled { get; set; }
        public string InstalledVersion { get; set; }
        public CheckStatus Status { get; set; }
        public bool IsCriticalForGaming { get; set; }
        public string DirectUrl { get; set; }
        public string WingetId { get; set; }
        public string OfflineFileName { get; set; }
        public string SilentArgs { get; set; }
        public bool IsZipInstaller { get; set; }
        public string ZipExeName { get; set; }
        public bool IsDismFeature { get; set; }
        public string DismFeatureName { get; set; }
        public string Details { get; set; }
    }

    public class DriverItem
    {
        public string Category { get; set; }
        public string DeviceName { get; set; }
        public string Vendor { get; set; }
        public string DriverVersion { get; set; }
        public DateTime? DriverDate { get; set; }
        public int ErrorCode { get; set; }
        public CheckStatus Status { get; set; }
        public string DiagnosisArabic { get; set; }
        public string OfficialDownloadUrl { get; set; }
        public string WingetId { get; set; }
        public string PnpDeviceId { get; set; }
    }

    public class BiosInfo
    {
        public string Manufacturer { get; set; }
        public string MotherboardModel { get; set; }
        public string MotherboardVersion { get; set; }
        public string BiosVendor { get; set; }
        public string BiosVersion { get; set; }
        public string SmbiosVersion { get; set; }
        public DateTime? ReleaseDate { get; set; }
        public int AgeDays { get; set; }
        public bool IsUefi { get; set; }
        public string SecureBootState { get; set; }
        public string TpmState { get; set; }
        public bool IsBitLockerEnabled { get; set; }
        public string BitLockerDetails { get; set; }
        public bool HasIntel1314GenRisk { get; set; }
        public bool HasAmdAgesaWarning { get; set; }
        public CheckStatus OverallStatus { get; set; }
        public List<string> WarningsArabic { get; set; }
        public string OfficialSupportUrl { get; set; }
        public string FlashToolName { get; set; }
        public string FlashKeyHint { get; set; }
        public string FlashStepsArabic { get; set; }

        public BiosInfo()
        {
            WarningsArabic = new List<string>();
        }
    }

    public class WindowsUpdateDriverItem
    {
        public string Title { get; set; }
        public string DriverClass { get; set; }
        public string DriverManufacturer { get; set; }
        public string DriverVersion { get; set; }
        public bool IsFirmwareUpdate { get; set; }
        public double SizeMB { get; set; }
        public string UpdateId { get; set; }
    }

    public class SensorReading
    {
        public string Component { get; set; }     // GPU, CPU, Motherboard, RAM, Storage
        public string HardwareName { get; set; }
        public string SensorName { get; set; }
        public string SensorType { get; set; }    // Temperature, Load, Fan, Voltage, Clock, Power, Memory
        public double Value { get; set; }
        public string Unit { get; set; }
        public CheckStatus Status { get; set; }
        public string Source { get; set; }
    }

    public class HardwareTempSnapshot
    {
        public DateTime Timestamp { get; set; }
        public bool UsingAdvancedSensors { get; set; }
        public string SensorEngineNote { get; set; }

        // Summary primary temperatures for cards & chart
        public double? GpuTempC { get; set; }
        public double? GpuHotspotC { get; set; }
        public double? GpuLoadPercent { get; set; }
        public double? GpuFanPercent { get; set; }
        public double? GpuVramUsedMB { get; set; }
        public double? GpuVramTotalMB { get; set; }
        public double? GpuPowerW { get; set; }
        public string GpuName { get; set; }

        public double? CpuTempC { get; set; }
        public double? CpuLoadPercent { get; set; }
        public string CpuName { get; set; }

        public double? MotherboardTempC { get; set; }
        public double? VrmTempC { get; set; }
        public double? ChipsetTempC { get; set; }
        public string MotherboardName { get; set; }

        public double? RamTempC { get; set; }
        public double? RamUsagePercent { get; set; }
        public double RamUsedGB { get; set; }
        public double RamTotalGB { get; set; }
        public string RamSummary { get; set; }

        public double? MaxStorageTempC { get; set; }
        public string HottestDriveName { get; set; }

        public List<SensorReading> AllReadings { get; set; }
        public List<string> ThermalAlertsArabic { get; set; }

        public HardwareTempSnapshot()
        {
            Timestamp = DateTime.Now;
            AllReadings = new List<SensorReading>();
            ThermalAlertsArabic = new List<string>();
        }
    }

    public class DiagnosticErrorEntry
    {
        public DateTime Timestamp { get; set; }
        public string Category { get; set; }      // كراش لعبة, كرت الشاشة, الرام/المعالج, الشاشة الزرقاء, اللوحة/الطاقة, التخزين, مدير الأجهزة
        public string Severity { get; set; }      // حرج, تحذير, خطأ
        public string Source { get; set; }
        public int EventId { get; set; }
        public string ComponentOrApp { get; set; }
        public string FaultModuleOrCode { get; set; }
        public string DiagnosisArabic { get; set; }
        public string RecommendedFixArabic { get; set; }
        public string RawDetails { get; set; }
    }

    public class FullScanResult
    {
        public DateTime ScanTime { get; set; }
        public SystemSpecs Specs { get; set; }
        public List<RuntimeItem> Runtimes { get; set; }
        public List<DriverItem> Drivers { get; set; }
        public BiosInfo Bios { get; set; }
        public List<DiagnosticErrorEntry> Errors { get; set; }
        public int HealthScore { get; set; }

        public FullScanResult()
        {
            ScanTime = DateTime.Now;
            Runtimes = new List<RuntimeItem>();
            Drivers = new List<DriverItem>();
            Errors = new List<DiagnosticErrorEntry>();
        }
    }
}
