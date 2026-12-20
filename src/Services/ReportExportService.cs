using System;
using System.IO;
using System.Text;
using GamingPCDoctor.Models;
using GamingPCDoctor.UI;

namespace GamingPCDoctor.Services
{
    public class ReportExportService
    {
        public string DefaultReportsFolder
        {
            get
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports");
                try { Directory.CreateDirectory(dir); return dir; }
                catch { return Environment.GetFolderPath(Environment.SpecialFolder.Desktop); }
            }
        }

        public string ExportHtmlReport(FullScanResult scan, HardwareTempSnapshot temps, string outputPath)
        {
            string logoUri = BrandAssets.GetLogoBase64DataUri();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang='ar' dir='rtl'>");
            sb.AppendLine("<head><meta charset='utf-8'><title>تقرير فحص وصيانة - ULTRA PC GAMERS</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("body{font-family:'Segoe UI',Tahoma,sans-serif;background:#0b0f14;color:#eef4f8;margin:24px;line-height:1.6}");
            sb.AppendLine(".hero{display:flex;align-items:center;justify-content:space-between;background:linear-gradient(135deg,#10161e,#0c2833);border:1px solid #16dccc;border-radius:14px;padding:18px 24px;margin-bottom:20px}");
            sb.AppendLine(".hero-brand{display:flex;align-items:center;gap:16px} .hero img{width:68px;height:68px;border-radius:50%}");
            sb.AppendLine(".brand-title{font-size:22px;font-weight:800;color:#16dccc;letter-spacing:1px} .brand-sub{font-size:13px;color:#94a3b8}");
            sb.AppendLine(".card{background:#141b24;border:1px solid #283848;border-radius:12px;padding:18px;margin-bottom:18px}");
            sb.AppendLine("h2{color:#16dccc;margin-top:0;border-bottom:1px solid #283848;padding-bottom:8px;font-size:16px}");
            sb.AppendLine("table{width:100%;border-collapse:collapse;margin-top:8px}");
            sb.AppendLine("th,td{border:1px solid #283848;padding:8px 10px;text-align:right;font-size:13px}");
            sb.AppendLine("th{background:#1c2632;color:#76cfea} .ok{color:#22c55e;font-weight:bold} .warn{color:#f59e0b;font-weight:bold} .err{color:#ef4444;font-weight:bold}");
            sb.AppendLine(".badge{display:inline-block;padding:6px 14px;border-radius:8px;background:linear-gradient(90deg,#16dccc,#0082a8);color:#0b0f14;font-weight:800;font-size:16px}");
            sb.AppendLine(".footer{text-align:center;color:#94a3b8;font-size:12px;margin-top:24px;padding-top:12px;border-top:1px solid #283848}");
            sb.AppendLine("</style></head><body>");

            sb.AppendLine("<div class='hero'><div class='hero-brand'>");
            if (!string.IsNullOrEmpty(logoUri))
                sb.AppendFormat("<img src='{0}' alt='ULTRA PC GAMERS'/>", logoUri);
            sb.AppendFormat("<div><div class='brand-title'>{0}</div><div class='brand-sub'>تقرير الفحص والصيانة الاحترافي لأجهزة الألعاب | <a href='{1}' style='color:#76cfea;text-decoration:none'>{1}</a> | {2}</div></div></div>",
                BrandAssets.BrandName, BrandAssets.BrandWebsiteUrl, BrandAssets.BrandPhone);
            sb.AppendFormat("<div style='text-align:left'><div style='font-size:12px;color:#94a3b8'>تاريخ الفحص: {0}</div><div style='margin-top:6px'>جاهزية الجهاز: <span class='badge'>{1}%</span></div></div></div>",
                scan.ScanTime.ToString("yyyy-MM-dd HH:mm"), scan.HealthScore);

            if (scan.Specs != null)
            {
                sb.AppendLine("<div class='card'><h2>1. مواصفات الجهاز الأساسية</h2><table>");
                AppendRow(sb, "النظام (OS)", string.Format("{0} (Build {1})", scan.Specs.OsName, scan.Specs.OsBuild));
                AppendRow(sb, "المعالج (CPU)", string.Format("{0} ({1}C/{2}T)", scan.Specs.CpuName, scan.Specs.CpuCores, scan.Specs.CpuThreads));
                AppendRow(sb, "اللوحة الأم", string.Format("{0} {1} ({2})", scan.Specs.MotherboardManufacturer, scan.Specs.MotherboardModel, scan.Specs.MotherboardVersion));
                AppendRow(sb, "الرامات (RAM)", string.Format("{0} GB ({1} شرائح) — {2}", scan.Specs.TotalRamGB, scan.Specs.RamModules.Count, string.IsNullOrEmpty(scan.Specs.RamWarning) ? "سليمة" : scan.Specs.RamWarning));
                AppendRow(sb, "المساحة الحرة بقرص C", string.Format("{0} GB / {1} GB", scan.Specs.SystemDriveFreeGB, scan.Specs.SystemDriveTotalGB));
                AppendRow(sb, "جاهزية الحماية (Anti-Cheat)", string.Format("UEFI: {0} | Secure Boot: {1} | TPM: {2}", scan.Specs.IsUefiMode ? "نعم" : "لا", scan.Specs.SecureBootStatus, scan.Specs.TpmStatus));
                sb.AppendLine("</table></div>");
            }

            if (temps != null)
            {
                sb.AppendLine("<div class='card'><h2>2. درجات الحرارة والمستشعرات</h2><table>");
                AppendRow(sb, "كرت الشاشة (GPU)", temps.GpuTempC.HasValue ? temps.GpuTempC.Value + " °C" : "غير متوفر");
                AppendRow(sb, "المعالج (CPU)", temps.CpuTempC.HasValue ? temps.CpuTempC.Value + " °C" : "غير متوفر");
                AppendRow(sb, "اللوحة الأم (Motherboard)", temps.MotherboardTempC.HasValue ? temps.MotherboardTempC.Value + " °C" : "غير متوفر");
                AppendRow(sb, "الرامات (RAM)", temps.RamTempC.HasValue ? temps.RamTempC.Value + " °C" : string.Format("استهلاك {0}% ({1}/{2} GB)", temps.RamUsagePercent ?? 0, temps.RamUsedGB, temps.RamTotalGB));
                AppendRow(sb, "أعلى حرارة قرص تخزين", temps.MaxStorageTempC.HasValue ? string.Format("{0} °C ({1})", temps.MaxStorageTempC.Value, temps.HottestDriveName) : "غير متوفر");
                sb.AppendLine("</table></div>");
            }

            if (scan.Bios != null)
            {
                sb.AppendLine("<div class='card'><h2>3. حالة الـ BIOS</h2><table>");
                AppendRow(sb, "إصدار الـ BIOS", string.Format("{0} ({1})", scan.Bios.BiosVersion, scan.Bios.ReleaseDate.HasValue ? scan.Bios.ReleaseDate.Value.ToString("yyyy-MM-dd") : "غير معروف"));
                AppendRow(sb, "حالة BitLocker", scan.Bios.BitLockerDetails);
                AppendRow(sb, "التنبيهات", string.Join("<br/>", scan.Bios.WarningsArabic.ToArray()));
                sb.AppendLine("</table></div>");
            }

            sb.AppendLine("<div class='card'><h2>4. برامج ومكتبات الألعاب الأساسية</h2><table><tr><th>البرنامج</th><th>الحالة</th><th>الإصدار / التفاصيل</th></tr>");
            foreach (RuntimeItem r in scan.Runtimes)
            {
                string cls = r.IsInstalled ? "ok" : "err";
                sb.AppendFormat("<tr><td>{0}</td><td class='{1}'>{2}</td><td>{3}</td></tr>",
                    Esc(r.Name), cls, r.IsInstalled ? "مثبت" : "ناقص", Esc(r.InstalledVersion));
            }
            sb.AppendLine("</table></div>");

            sb.AppendLine("<div class='card'><h2>5. التعريفات الأساسية للألعاب</h2><table><tr><th>الفئة</th><th>القطعة</th><th>الإصدار</th><th>التشخيص</th></tr>");
            foreach (DriverItem d in scan.Drivers)
            {
                string cls = d.Status == CheckStatus.Ok ? "ok" : (d.Status == CheckStatus.Warning ? "warn" : "err");
                sb.AppendFormat("<tr><td>{0}</td><td>{1}</td><td>{2}</td><td class='{3}'>{4}</td></tr>",
                    Esc(d.Category), Esc(d.DeviceName), Esc(d.DriverVersion), cls, Esc(d.DiagnosisArabic));
            }
            sb.AppendLine("</table></div>");

            sb.AppendLine("<div class='card'><h2>6. سجل الأخطاء وكراش الألعاب والهاردوير</h2><table><tr><th>الوقت</th><th>الفئة</th><th>القطعة / اللعبة</th><th>الكود</th><th>التشخيص والحل</th></tr>");
            int count = 0;
            foreach (DiagnosticErrorEntry err in scan.Errors)
            {
                if (count >= 30) break;
                sb.AppendFormat("<tr><td>{0}</td><td>{1}</td><td>{2}</td><td>{3}</td><td>{4}<br/><b>الحل:</b> {5}</td></tr>",
                    err.Timestamp.ToString("yyyy-MM-dd HH:mm"), Esc(err.Category), Esc(err.ComponentOrApp),
                    Esc(err.FaultModuleOrCode), Esc(err.DiagnosisArabic), Esc(err.RecommendedFixArabic));
                count++;
            }
            if (count == 0)
            {
                sb.AppendLine("<tr><td colspan='5' class='ok'>لم يتم رصد أخطاء كراش أو هاردوير خلال الفترة الأخيرة.</td></tr>");
            }
            sb.AppendLine("</table></div>");

            sb.AppendFormat("<div class='footer'>تم إنشاء التقرير بواسطة <b>{0} Diagnostic &amp; Rescue Suite</b> — {1} | {2}</div>",
                BrandAssets.BrandName, BrandAssets.BrandWebsite, BrandAssets.BrandPhone);
            sb.AppendLine("</body></html>");
            File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
            return outputPath;
        }

        private static void AppendRow(StringBuilder sb, string k, string v)
        {
            sb.AppendFormat("<tr><th style='width:240px'>{0}</th><td>{1}</td></tr>", Esc(k), Esc(v));
        }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }
    }
}
