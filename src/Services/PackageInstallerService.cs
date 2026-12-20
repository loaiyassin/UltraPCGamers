using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using GamingPCDoctor.Models;

namespace GamingPCDoctor.Services
{
    public class PackageInstallerService
    {
        public string OfflineFolderPath { get; private set; }
        public string TempDownloadFolder { get; private set; }

        public PackageInstallerService()
        {
            // Enable TLS 1.2 for official HTTPS downloads on .NET 4.x
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch { }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            OfflineFolderPath = Path.Combine(baseDir, "OfflinePackages");
            string portableTemp = Path.Combine(baseDir, "TempDownloads");
            try
            {
                Directory.CreateDirectory(OfflineFolderPath);
                Directory.CreateDirectory(portableTemp);
                TempDownloadFolder = portableTemp;
            }
            catch
            {
                // Fallback to system temp when running from read-only WinPE / ISO media
                TempDownloadFolder = Path.Combine(Path.GetTempPath(), "UltraPCGamers_Downloads");
                try { Directory.CreateDirectory(TempDownloadFolder); } catch { }
            }
        }

        public bool InstallRuntime(RuntimeItem item, Action<string> log)
        {
            if (item == null) return false;
            Log(log, string.Format("=== بدء تثبيت: {0} ===", item.Name));

            // Case 1: Windows Feature via DISM (.NET Framework 3.5)
            if (item.IsDismFeature && !string.IsNullOrEmpty(item.DismFeatureName))
            {
                Log(log, "جاري تفعيل ميزة ويندوز الرسمية عبر DISM (قد يستغرق 1-3 دقائق)...");
                int code = RunProcess("dism.exe", string.Format("/online /enable-feature /featurename:{0} /all /norestart", item.DismFeatureName), log, 600000);
                if (code == 0 || code == 3010)
                {
                    Log(log, string.Format("تم التفعيل بنجاح (ExitCode={0}).", code));
                    return true;
                }
                Log(log, string.Format("فشل تفعيل الميزة (ExitCode={0}). تأكد من وجود إنترنت أو تفعيل Windows Update.", code));
                return false;
            }

            // Case 2: Check Offline USB folder first (instant offline shop install!)
            string localFile = null;
            if (!string.IsNullOrEmpty(item.OfflineFileName))
            {
                string candidate = Path.Combine(OfflineFolderPath, item.OfflineFileName);
                if (File.Exists(candidate) && new FileInfo(candidate).Length > 10240)
                {
                    localFile = candidate;
                    Log(log, "تم العثور على الملف محلياً في مجلد OfflinePackages (تثبيت أوفلاين سريع).");
                }
            }

            // Case 3: Download from official Direct URL if not present offline
            if (localFile == null && !string.IsNullOrEmpty(item.DirectUrl))
            {
                string targetName = string.IsNullOrEmpty(item.OfflineFileName) ? (item.Id + ".exe") : item.OfflineFileName;
                string downloadPath = Path.Combine(TempDownloadFolder, targetName);
                Log(log, "جاري التحميل من المصدر الرسمي: " + item.DirectUrl);
                if (DownloadFile(item.DirectUrl, downloadPath, log))
                {
                    localFile = downloadPath;
                }
                else
                {
                    Log(log, "تعذر التحميل المباشر، سيتم المحاولة عبر Winget إن وجد...");
                }
            }

            // Execute downloaded or offline installer
            if (localFile != null && File.Exists(localFile))
            {
                bool ok = ExecuteInstallerFile(localFile, item, log);
                if (ok) return true;
            }

            // Case 4: Fallback to Winget official Microsoft package manager
            if (!string.IsNullOrEmpty(item.WingetId) && SystemInfoService.IsWingetInstalled())
            {
                Log(log, "جاري التثبيت الرسمي عبر Winget: " + item.WingetId);
                string args = string.Format("install --id {0} --exact --silent --accept-package-agreements --accept-source-agreements", item.WingetId);
                int code = RunProcess("winget", args, log, 300000);
                if (code == 0 || code == 3010 || code == -1978335189) // already installed
                {
                    Log(log, "تم التثبيت بنجاح عبر Winget.");
                    return true;
                }
                Log(log, string.Format("فشل Winget (ExitCode={0}).", code));
            }

            Log(log, "لم ينجح تثبيت: " + item.Name);
            return false;
        }

        public int DownloadOfflinePack(List<RuntimeItem> items, Action<string> log, Action<int, int> progress)
        {
            int downloaded = 0;
            List<RuntimeItem> downloadable = new List<RuntimeItem>();
            foreach (RuntimeItem it in items)
            {
                if (!it.IsDismFeature && !string.IsNullOrEmpty(it.DirectUrl) && !string.IsNullOrEmpty(it.OfflineFileName))
                {
                    downloadable.Add(it);
                }
            }

            Directory.CreateDirectory(OfflineFolderPath);
            Log(log, "جاري تحميل حزمة الأوفلاين للألعاب إلى: " + OfflineFolderPath);

            for (int i = 0; i < downloadable.Count; i++)
            {
                RuntimeItem it = downloadable[i];
                if (progress != null) progress(i + 1, downloadable.Count);

                string dest = Path.Combine(OfflineFolderPath, it.OfflineFileName);
                if (File.Exists(dest) && new FileInfo(dest).Length > 20480)
                {
                    Log(log, string.Format("[موجود مسبقاً] {0}", it.OfflineFileName));
                    downloaded++;
                    continue;
                }

                Log(log, string.Format("[{0}/{1}] تحميل {2}...", i + 1, downloadable.Count, it.Name));
                if (DownloadFile(it.DirectUrl, dest, log))
                {
                    downloaded++;
                }
            }

            Log(log, string.Format("اكتمل تجهيز حزمة الأوفلاين: {0} / {1} ملفات جاهزة على الفلاشة.", downloaded, downloadable.Count));
            return downloaded;
        }

        private bool ExecuteInstallerFile(string filePath, RuntimeItem item, Action<string> log)
        {
            try
            {
                string exeToRun = filePath;
                if (item.IsZipInstaller)
                {
                    string extractDir = Path.Combine(TempDownloadFolder, item.Id + "_extracted");
                    if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
                    Directory.CreateDirectory(extractDir);
                    ZipFile.ExtractToDirectory(filePath, extractDir);

                    string candidate = Path.Combine(extractDir, item.ZipExeName);
                    if (!File.Exists(candidate))
                    {
                        string[] exes = Directory.GetFiles(extractDir, "*.exe", SearchOption.AllDirectories);
                        if (exes.Length > 0) candidate = exes[0];
                    }
                    exeToRun = candidate;
                }

                if (!File.Exists(exeToRun))
                {
                    Log(log, "ملف المثبت غير موجود: " + exeToRun);
                    return false;
                }

                Log(log, string.Format("تشغيل المثبت بصمت: {0} {1}", Path.GetFileName(exeToRun), item.SilentArgs));
                int code = RunProcess(exeToRun, item.SilentArgs ?? "", log, 300000);
                // Common valid exit codes: 0 (OK), 3010 (OK reboot required), 1638 (newer version already installed), 1641 (reboot initiated)
                if (code == 0 || code == 3010 || code == 1638 || code == 1641)
                {
                    Log(log, string.Format("نجح التثبيت (ExitCode={0}).", code));
                    return true;
                }
                Log(log, string.Format("انتهى المثبت برمز غير متوقع: {0}", code));
                return false;
            }
            catch (Exception ex)
            {
                Log(log, "خطأ أثناء تشغيل المثبت: " + ex.Message);
                return false;
            }
        }

        public bool DownloadFile(string url, string destinationPath, Action<string> log)
        {
            try
            {
                string dir = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string tempPart = destinationPath + ".part";
                if (File.Exists(tempPart)) File.Delete(tempPart);

                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) GamingPCDoctor/1.0");
                    wc.DownloadFile(url, tempPart);
                }

                if (File.Exists(tempPart) && new FileInfo(tempPart).Length > 4096)
                {
                    if (File.Exists(destinationPath)) File.Delete(destinationPath);
                    File.Move(tempPart, destinationPath);
                    double mb = Math.Round(new FileInfo(destinationPath).Length / (1024.0 * 1024.0), 2);
                    Log(log, string.Format("تم التحميل ({0} MB).", mb));
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                Log(log, "فشل التحميل: " + ex.Message);
                return false;
            }
        }

        public static int RunProcess(string fileName, string arguments, Action<string> log, int timeoutMs)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrWhiteSpace(e.Data)) Log(log, "  > " + e.Data.Trim());
                    };
                    p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrWhiteSpace(e.Data)) Log(log, "  ! " + e.Data.Trim());
                    };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();

                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        Log(log, "انتهى الوقت المسموح للعملية.");
                        return -1;
                    }
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Log(log, "خطأ في تشغيل العملية: " + ex.Message);
                return -1;
            }
        }

        private static void Log(Action<string> log, string msg)
        {
            if (log != null) log(msg);
        }
    }
}
