using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using GamingPCDoctor.Models;
using GamingPCDoctor.Services;

namespace GamingPCDoctor.UI
{
    public class MainForm : Form
    {
        // Services
        private readonly SystemInfoService _sysService = new SystemInfoService();
        private readonly RuntimeScannerService _runtimeService = new RuntimeScannerService();
        private readonly PackageInstallerService _installerService = new PackageInstallerService();
        private readonly DriverScannerService _driverService = new DriverScannerService();
        private readonly BiosService _biosService = new BiosService();
        private readonly ErrorDiagnosticsService _errorService = new ErrorDiagnosticsService();
        private readonly TemperatureMonitorService _tempService = new TemperatureMonitorService();
        private readonly ReportExportService _reportService = new ReportExportService();
        private readonly BootRescueService _bootService = new BootRescueService();
        private readonly CpuBenchmarkService _cpuBench = new CpuBenchmarkService();
        private readonly bool _isBootMode = BootRescueService.IsRunningInWinPE();

        // State
        private FullScanResult _lastScan;
        private HardwareTempSnapshot _lastTemps;
        private bool _isBusy;
        private bool _tempPaused;
        private bool _tempUpdating;
        private string _activeErrorFilter = "ALL";
        private int _activePageIndex;
        private Timer _tempTimer;
        private double _peakCpuTempC;
        private double _peakGpuTempC;

        // Shell Controls
        private Panel _sidebar;
        private Panel _contentHost;
        private readonly List<Button> _navButtons = new List<Button>();
        private readonly List<Control> _pages = new List<Control>();
        private Label _lblGlobalStatus;
        private ProgressBar _globalProgress;

        // Dashboard Controls
        private Label _lblHeroScore;
        private Label _lblMissingRuntimesVal;
        private Label _lblDriverIssuesVal;
        private Label _lblErrorsCountVal;
        private Label _lblQuickTempVal;
        private DataGridView _dgvSpecs;
        private TextBox _txtDashboardSummary;

        // Temperature & Sensors Controls (5 dedicated cards: CPU, GPU, Motherboard, RAM, Storage)
        private Label _lblCpuTempBig, _lblCpuSub;
        private Label _lblGpuTempBig, _lblGpuSub;
        private Label _lblMoboTempBig, _lblMoboSub;
        private Label _lblRamTempBig, _lblRamSub;
        private Label _lblDiskTempBig, _lblDiskSub;
        private Label _lblSensorEngineNote;
        private TextBox _txtThermalAlerts;
        private LiveTempChart _tempChart;
        private DataGridView _dgvSensors;
        private Button _btnToggleTempPause;
        private Button _btnEnablePawnIo;

        // Benchmark Controls (NEW!)
        private GpuBenchmarkCanvas _gpuCanvas;
        private ComboBox _cmbGpuQuality;
        private ComboBox _cmbGpuDuration;
        private Label _lblGpuBenchFps, _lblGpuBenchAvg, _lblGpuBenchScore, _lblGpuBenchThermal;
        private ProgressBar _pbGpuBench;
        private ComboBox _cmbCpuDuration;
        private Label _lblCpuBenchSingle, _lblCpuBenchMulti, _lblCpuBenchThermal, _lblCpuBenchStatus;
        private ProgressBar _pbCpuBench;

        // Errors Controls
        private Label _lblErrGameVal, _lblErrGpuVal, _lblErrRamMoboVal, _lblErrBsodVal;
        private DataGridView _dgvErrors;
        private TextBox _txtErrorDetail;
        private TextBox _txtRepairLog;

        // Runtimes Controls
        private DataGridView _dgvRuntimes;
        private TextBox _txtRuntimeLog;
        private ProgressBar _pbRuntime;

        // Drivers Controls
        private DataGridView _dgvDrivers;
        private TextBox _txtDriverLog;

        // BIOS Controls
        private DataGridView _dgvBiosInfo;
        private TextBox _txtBiosWarnings;
        private TextBox _txtBiosGuide;
        private TextBox _txtBiosLog;
        private ComboBox _cmbUsbDrives;
        private TextBox _txtBiosFile;

        // Boot Rescue Controls
        private ComboBox _cmbOfflineTargets;
        private DataGridView _dgvBsods;
        private DataGridView _dgvOfflineDrivers;
        private TextBox _txtBootRescueLog;
        private TextBox _txtBsodDetail;

        public MainForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(1440, 900);
            MinimumSize = new Size(1180, 740);
            StartPosition = FormStartPosition.CenterScreen;
            WindowState = FormWindowState.Maximized;
            BackColor = Theme.BgCanvas;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            Icon appIcon = BrandAssets.GetAppIcon();
            if (appIcon != null) Icon = appIcon;

            _activePageIndex = _isBootMode ? 7 : 0;
            BuildEntireUI();

            _tempTimer = new Timer();
            _tempTimer.Interval = 2000;
            _tempTimer.Tick += delegate { RefreshTemperaturesAsync(); };

            Load += delegate
            {
                RefreshOfflineWindowsTargets();
                RunFullScanAsync();
                _tempTimer.Start();
            };

            FormClosing += delegate
            {
                if (_tempTimer != null) _tempTimer.Stop();
                try { _cpuBench.Stop(); } catch { }
                try { if (_gpuCanvas != null) _gpuCanvas.StopBenchmark(); } catch { }
                _tempService.Dispose();
            };
        }

        private void ToggleLanguage()
        {
            try { _cpuBench.Stop(); } catch { }
            try { if (_gpuCanvas != null) _gpuCanvas.StopBenchmark(); } catch { }
            L.IsArabic = !L.IsArabic;
            BuildEntireUI();
            if (_lastScan != null)
            {
                BindDashboard();
                BindRuntimesGrid();
                BindDriversGrid();
                BindBiosPanel();
                BindErrorsGrid();
            }
            if (_lastTemps != null) BindTemperatureUI(_lastTemps);
            RefreshOfflineWindowsTargets();
        }

        private void BuildEntireUI()
        {
            SuspendLayout();
            Controls.Clear();
            _navButtons.Clear();
            _pages.Clear();

            RightToLeft = L.IsArabic ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = false;
            Text = _isBootMode
                ? L.T("ULTRA PC GAMERS — وضع الإنقاذ من البوت والشاشة الزرقاء (WinPE Boot Mode)",
                      "ULTRA PC GAMERS — WinPE Boot & BSOD Rescue Mode")
                : L.T("ULTRA PC GAMERS — منظومة الفحص واختبار الأداء والإنقاذ (Portable Edition)",
                      "ULTRA PC GAMERS — Gaming PC Diagnostic, Benchmark & Rescue Suite (Portable)");

            BuildShell();
            BuildDashboardPage();        // 0
            BuildTemperaturePage();      // 1
            BuildBenchmarkPage();        // 2
            BuildErrorsPage();           // 3
            BuildRuntimesPage();         // 4
            BuildDriversPage();          // 5
            BuildBiosPage();             // 6
            BuildBootRescuePage();       // 7

            ShowPage(_activePageIndex);
            ResumeLayout(true);
        }

        private ContentAlignment AlignStart { get { return L.IsArabic ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft; } }
        private ContentAlignment AlignTopStart { get { return L.IsArabic ? ContentAlignment.TopRight : ContentAlignment.TopLeft; } }
        private FlowDirection FlowDir { get { return L.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; } }

        private void BuildShell()
        {
            // Bottom status bar
            Panel statusBar = new Panel();
            statusBar.Dock = DockStyle.Bottom;
            statusBar.Height = 34;
            statusBar.BackColor = Theme.BgSidebar;
            statusBar.Padding = new Padding(14, 4, 14, 4);

            _globalProgress = new ProgressBar();
            _globalProgress.Dock = L.IsArabic ? DockStyle.Left : DockStyle.Right;
            _globalProgress.Width = 220;
            _globalProgress.Style = ProgressBarStyle.Marquee;
            _globalProgress.Visible = false;

            _lblGlobalStatus = new Label();
            _lblGlobalStatus.Dock = DockStyle.Fill;
            _lblGlobalStatus.TextAlign = AlignStart;
            _lblGlobalStatus.ForeColor = Theme.TextMuted;
            _lblGlobalStatus.Text = L.T("جاهز — اضغط فحص شامل لبدء التشخيص", "Ready — Click Full Scan to begin diagnostics");

            statusBar.Controls.Add(_lblGlobalStatus);
            statusBar.Controls.Add(_globalProgress);

            // Sidebar (Right in Arabic, Left in English, generous 276px width so NO text ever truncates!)
            _sidebar = new Panel();
            _sidebar.Dock = L.IsArabic ? DockStyle.Right : DockStyle.Left;
            _sidebar.Width = 276;
            _sidebar.BackColor = Theme.BgSidebar;
            _sidebar.Padding = new Padding(12);
            _sidebar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.BorderColor, 1))
                {
                    int x = L.IsArabic ? 0 : (_sidebar.Width - 1);
                    e.Graphics.DrawLine(p, x, 0, x, _sidebar.Height);
                }
            };

            // Use clean vertical TableLayoutPanel inside Sidebar (0% overlap risk!)
            TableLayoutPanel sideLayout = new TableLayoutPanel();
            sideLayout.Dock = DockStyle.Fill;
            sideLayout.ColumnCount = 1;
            sideLayout.RowCount = 4;
            sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 186)); // Brand header
            sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));  // Language switch
            sideLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Nav buttons
            sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));  // Bottom Full Scan button

            // Row 0: Brand Header
            TableLayoutPanel brandGrid = new TableLayoutPanel();
            brandGrid.Dock = DockStyle.Fill;
            brandGrid.ColumnCount = 1;
            brandGrid.RowCount = 5;
            brandGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
            brandGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            brandGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            brandGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            brandGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));

            PictureBox picLogo = new PictureBox();
            picLogo.Image = BrandAssets.GetLogoMark();
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            picLogo.Dock = DockStyle.Fill;
            picLogo.BackColor = Color.Transparent;

            Label lblBrand = new Label();
            lblBrand.Text = BrandAssets.BrandName;
            lblBrand.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold);
            lblBrand.ForeColor = Theme.AccentCyan;
            lblBrand.Dock = DockStyle.Fill;
            lblBrand.TextAlign = ContentAlignment.MiddleCenter;

            LinkLabel lnkSite = new LinkLabel();
            lnkSite.Text = BrandAssets.BrandWebsiteUrl;
            lnkSite.Font = Theme.FontSmall;
            lnkSite.LinkColor = Theme.AccentIce;
            lnkSite.ActiveLinkColor = Theme.AccentCyan;
            lnkSite.VisitedLinkColor = Theme.AccentIce;
            lnkSite.Dock = DockStyle.Fill;
            lnkSite.TextAlign = ContentAlignment.MiddleCenter;
            lnkSite.LinkClicked += delegate { OpenUrl(BrandAssets.BrandWebsiteUrl); };

            Label lblMode = new Label();
            lblMode.Text = _isBootMode
                ? L.T("● وضع البوت والإنقاذ (WinPE)", "● WinPE Boot Rescue Mode")
                : L.T("● نسخة محمولة (Portable)", "● Portable Zero-Install");
            lblMode.Font = Theme.FontSmall;
            lblMode.ForeColor = _isBootMode ? Theme.StatusWarn : Theme.AccentIce;
            lblMode.Dock = DockStyle.Fill;
            lblMode.TextAlign = ContentAlignment.MiddleCenter;

            bool isAdm = SystemInfoService.IsRunningAsAdministrator();
            Label lblAdmin = new Label();
            lblAdmin.Text = isAdm
                ? L.T("● صلاحية المسؤول: مفعّلة", "● Administrator: Active")
                : L.T("▲ شغّل كمسؤول (Admin)", "▲ Run as Administrator");
            lblAdmin.Font = Theme.FontSmall;
            lblAdmin.ForeColor = isAdm ? Theme.StatusOk : Theme.StatusWarn;
            lblAdmin.Dock = DockStyle.Fill;
            lblAdmin.TextAlign = ContentAlignment.MiddleCenter;

            brandGrid.Controls.Add(picLogo, 0, 0);
            brandGrid.Controls.Add(lblBrand, 0, 1);
            brandGrid.Controls.Add(lnkSite, 0, 2);
            brandGrid.Controls.Add(lblMode, 0, 3);
            brandGrid.Controls.Add(lblAdmin, 0, 4);

            // Row 1: Language Toggle Button (AR <-> EN)
            Button btnLang = Theme.CreateActionButton(
                L.IsArabic ? "Switch to English (EN)" : "التبديل إلى العربية (AR)",
                Theme.BgElevated, 248, 34);
            btnLang.Dock = DockStyle.Fill;
            btnLang.Margin = new Padding(0, 4, 0, 4);
            btnLang.ForeColor = Theme.AccentCyan;
            btnLang.FlatAppearance.BorderSize = 1;
            btnLang.FlatAppearance.BorderColor = Theme.AccentTeal;
            btnLang.Click += delegate { ToggleLanguage(); };

            // Row 2: Nav Buttons Stack
            Panel navScroll = new Panel();
            navScroll.Dock = DockStyle.Fill;
            navScroll.AutoScroll = true;
            navScroll.Padding = new Padding(0, 6, 0, 6);

            TableLayoutPanel navGrid = new TableLayoutPanel();
            navGrid.Dock = DockStyle.Top;
            navGrid.AutoSize = true;
            navGrid.ColumnCount = 1;

            string[] navTitles = new string[] {
                L.T("لوحة التحكم والفحص الشامل", "Dashboard & Overview"),
                L.T("الحرارة والمستشعرات (Live)", "Live Temperatures & Sensors"),
                L.T("اختبار الأداء (CPU & GPU Benchmark)", "CPU & GPU Benchmark"),
                L.T("الأخطاء وكراش الألعاب", "Errors & Crash Analyzer"),
                L.T("برامج الألعاب الأساسية", "Gaming Runtimes"),
                L.T("التعريفات الأساسية", "Essential Gaming Drivers"),
                L.T("فحص وتحديث الـ BIOS", "BIOS Inspector & Updater"),
                L.T("إنقاذ البوت والشاشة الزرقاء", "Boot & BSOD Rescue")
            };

            navGrid.RowCount = navTitles.Length;
            for (int i = 0; i < navTitles.Length; i++)
            {
                int idx = i;
                navGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
                Button b = new Button();
                b.UseMnemonic = false;
                b.Text = navTitles[i];
                b.Dock = DockStyle.Fill;
                b.Margin = new Padding(0, 0, 0, 6);
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.Font = Theme.FontBodyBold;
                b.TextAlign = AlignStart;
                b.Padding = L.IsArabic ? new Padding(6, 0, 12, 0) : new Padding(12, 0, 6, 0);
                b.Cursor = Cursors.Hand;
                b.Click += delegate { ShowPage(idx); };
                _navButtons.Add(b);
                navGrid.Controls.Add(b, 0, i);
            }
            navScroll.Controls.Add(navGrid);

            // Row 3: Quick Scan Button
            Button btnSideScan = Theme.CreateActionButton(L.T("فحص شامل الآن", "Run Full Scan"), Theme.AccentCyan, 248, 42);
            btnSideScan.Dock = DockStyle.Fill;
            btnSideScan.Margin = new Padding(0, 4, 0, 0);
            btnSideScan.Click += delegate { RunFullScanAsync(); };

            sideLayout.Controls.Add(brandGrid, 0, 0);
            sideLayout.Controls.Add(btnLang, 0, 1);
            sideLayout.Controls.Add(navScroll, 0, 2);
            sideLayout.Controls.Add(btnSideScan, 0, 3);
            _sidebar.Controls.Add(sideLayout);

            // Content Area
            _contentHost = new Panel();
            _contentHost.Dock = DockStyle.Fill;
            _contentHost.BackColor = Theme.BgCanvas;
            _contentHost.Padding = new Padding(18, 14, 18, 14);

            Controls.Add(_contentHost);
            Controls.Add(_sidebar);
            Controls.Add(statusBar);
        }

        private void ShowPage(int index)
        {
            _activePageIndex = index;
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visible = (i == index);
                if (i == index) _pages[i].BringToFront();
            }
            for (int i = 0; i < _navButtons.Count; i++)
            {
                bool active = (i == index);
                _navButtons[i].BackColor = active ? Theme.AccentCyan : Theme.BgCard;
                _navButtons[i].ForeColor = active ? Color.FromArgb(10, 15, 22) : Theme.TextPrimary;
            }
        }

        /// <summary>
        /// Creates a strictly non-overlapping vertical TableLayoutPanel page shell.
        /// Row 0 is ALWAYS the Header so titles can NEVER overlap buttons or cards!
        /// </summary>
        private TableLayoutPanel CreateStructuredPage(string title, string subtitle, int extraRows)
        {
            TableLayoutPanel page = new TableLayoutPanel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.BgCanvas;
            page.ColumnCount = 1;
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            page.RowCount = 1 + extraRows;
            page.Visible = false;

            if (!string.IsNullOrEmpty(title))
            {
                page.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
                TableLayoutPanel hdr = new TableLayoutPanel();
                hdr.Dock = DockStyle.Fill;
                hdr.ColumnCount = 1;
                hdr.RowCount = 2;
                hdr.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
                hdr.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
                hdr.Margin = new Padding(0, 0, 0, 4);

                Label lblT = new Label();
                lblT.UseMnemonic = false;
                lblT.Text = title;
                lblT.Font = Theme.FontTitle;
                lblT.ForeColor = Theme.TextPrimary;
                lblT.Dock = DockStyle.Fill;
                lblT.TextAlign = AlignStart;

                Label lblS = new Label();
                lblS.UseMnemonic = false;
                lblS.Text = subtitle;
                lblS.Font = Theme.FontSmall;
                lblS.ForeColor = Theme.TextMuted;
                lblS.Dock = DockStyle.Fill;
                lblS.TextAlign = AlignStart;

                hdr.Controls.Add(lblT, 0, 0);
                hdr.Controls.Add(lblS, 0, 1);
                page.Controls.Add(hdr, 0, 0);
            }
            else
            {
                page.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            }

            _pages.Add(page);
            _contentHost.Controls.Add(page);
            return page;
        }

        private Panel CreateStatCard(string title, out Label valueLabel, Color accent)
        {
            Panel card = Theme.CreateCardPanel();
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(12, 8, 12, 8);
            card.Margin = new Padding(5, 0, 5, 0);

            TableLayoutPanel inner = new TableLayoutPanel();
            inner.Dock = DockStyle.Fill;
            inner.ColumnCount = 1;
            inner.RowCount = 3;
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 4));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Panel bar = new Panel();
            bar.Dock = DockStyle.Fill;
            bar.BackColor = accent;

            Label lblTitle = new Label();
            lblTitle.Text = title;
            lblTitle.Font = Theme.FontSmall;
            lblTitle.ForeColor = Theme.TextMuted;
            lblTitle.Dock = DockStyle.Fill;
            lblTitle.TextAlign = AlignStart;

            valueLabel = new Label();
            valueLabel.Text = "--";
            valueLabel.Font = new Font("Segoe UI", 21f, FontStyle.Bold);
            valueLabel.ForeColor = accent;
            valueLabel.Dock = DockStyle.Fill;
            valueLabel.TextAlign = AlignStart;

            inner.Controls.Add(bar, 0, 0);
            inner.Controls.Add(lblTitle, 0, 1);
            inner.Controls.Add(valueLabel, 0, 2);
            card.Controls.Add(inner);
            return card;
        }

        private Panel CreateThermalCard(string title, Color accent, out Label bigVal, out Label subVal)
        {
            Panel card = Theme.CreateCardPanel();
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(12, 8, 12, 8);
            card.Margin = new Padding(5, 0, 5, 0);

            TableLayoutPanel inner = new TableLayoutPanel();
            inner.Dock = DockStyle.Fill;
            inner.ColumnCount = 1;
            inner.RowCount = 4;
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 4));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Panel bar = new Panel();
            bar.Dock = DockStyle.Fill;
            bar.BackColor = accent;

            Label lblT = new Label();
            lblT.Text = title;
            lblT.Font = Theme.FontBodyBold;
            lblT.ForeColor = Theme.TextPrimary;
            lblT.Dock = DockStyle.Fill;
            lblT.TextAlign = AlignStart;

            bigVal = new Label();
            bigVal.Text = "-- °C";
            bigVal.Font = new Font("Segoe UI", 20f, FontStyle.Bold);
            bigVal.ForeColor = accent;
            bigVal.Dock = DockStyle.Fill;
            bigVal.TextAlign = AlignStart;

            subVal = new Label();
            subVal.Text = L.T("جاري القراءة...", "Reading...");
            subVal.Font = Theme.FontSmall;
            subVal.ForeColor = Theme.TextMuted;
            subVal.Dock = DockStyle.Fill;
            subVal.TextAlign = AlignTopStart;

            inner.Controls.Add(bar, 0, 0);
            inner.Controls.Add(lblT, 0, 1);
            inner.Controls.Add(bigVal, 0, 2);
            inner.Controls.Add(subVal, 0, 3);
            card.Controls.Add(inner);
            return card;
        }

        private void ApplyGridAlignment(DataGridView dgv)
        {
            DataGridViewContentAlignment a = L.IsArabic ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.MiddleLeft;
            dgv.ColumnHeadersDefaultCellStyle.Alignment = a;
            dgv.DefaultCellStyle.Alignment = a;
        }

        // =====================================================================
        // PAGE 0: DASHBOARD WITH SLEEK LARGE HERO BRAND BANNER
        // =====================================================================
        private void BuildDashboardPage()
        {
            TableLayoutPanel page = CreateStructuredPage(null, null, 5);
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 132)); // Row 1: Hero Brand Banner
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));  // Row 2: Quick Actions
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 102)); // Row 3: 4 KPI Cards
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Row 4: Hardware Specs Grid
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 140)); // Row 5: Technician Recommendations

            // --- Row 1: Large Sleek ULTRA PC GAMERS Hero Brand Banner ---
            Panel hero = new Panel();
            hero.Dock = DockStyle.Fill;
            hero.Margin = new Padding(0, 0, 0, 8);
            hero.Padding = new Padding(18, 12, 18, 12);
            hero.Paint += delegate(object s, PaintEventArgs e)
            {
                Rectangle r = hero.ClientRectangle;
                if (r.Width <= 0 || r.Height <= 0) return;
                using (LinearGradientBrush bg = new LinearGradientBrush(r, Color.FromArgb(14, 22, 32), Color.FromArgb(10, 44, 56), 15f))
                {
                    e.Graphics.FillRectangle(bg, r);
                }
                using (Pen border = new Pen(Theme.AccentCyan, 1.5f))
                {
                    e.Graphics.DrawRectangle(border, 0, 0, r.Width - 1, r.Height - 1);
                }
            };

            TableLayoutPanel heroGrid = new TableLayoutPanel();
            heroGrid.Dock = DockStyle.Fill;
            heroGrid.BackColor = Color.Transparent;
            heroGrid.ColumnCount = 3;
            heroGrid.RowCount = 1;
            if (L.IsArabic)
            {
                heroGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210)); // Score badge on left
                heroGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f)); // Big Brand Name + Website center/right
                heroGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112)); // Big Logo on right
            }
            else
            {
                heroGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112)); // Big Logo on left
                heroGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f)); // Big Brand Name + Website
                heroGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210)); // Score badge on right
            }

            PictureBox heroLogo = new PictureBox();
            heroLogo.Image = BrandAssets.GetLogoMark();
            heroLogo.SizeMode = PictureBoxSizeMode.Zoom;
            heroLogo.Dock = DockStyle.Fill;
            heroLogo.BackColor = Color.Transparent;

            TableLayoutPanel heroText = new TableLayoutPanel();
            heroText.Dock = DockStyle.Fill;
            heroText.BackColor = Color.Transparent;
            heroText.ColumnCount = 1;
            heroText.RowCount = 3;
            heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            heroText.Padding = new Padding(12, 0, 12, 0);

            Label lblHeroName = new Label();
            lblHeroName.Text = BrandAssets.BrandName;
            lblHeroName.Font = new Font("Segoe UI", 23f, FontStyle.Bold);
            lblHeroName.ForeColor = Theme.AccentCyan;
            lblHeroName.BackColor = Color.Transparent;
            lblHeroName.Dock = DockStyle.Fill;
            lblHeroName.TextAlign = AlignStart;

            Label lblHeroSub = new Label();
            lblHeroSub.UseMnemonic = false;
            lblHeroSub.Text = L.T(BrandAssets.BrandTaglineArabic, BrandAssets.BrandTaglineEnglish);
            lblHeroSub.Font = Theme.FontSection;
            lblHeroSub.ForeColor = Theme.TextPrimary;
            lblHeroSub.BackColor = Color.Transparent;
            lblHeroSub.Dock = DockStyle.Fill;
            lblHeroSub.TextAlign = AlignStart;

            FlowLayoutPanel linkRow = new FlowLayoutPanel();
            linkRow.Dock = DockStyle.Fill;
            linkRow.BackColor = Color.Transparent;
            linkRow.FlowDirection = FlowDir;
            linkRow.Margin = new Padding(0);

            LinkLabel lnkHeroSite = new LinkLabel();
            lnkHeroSite.Text = BrandAssets.BrandWebsiteUrl;
            lnkHeroSite.Font = Theme.FontBodyBold;
            lnkHeroSite.LinkColor = Theme.AccentIce;
            lnkHeroSite.ActiveLinkColor = Theme.AccentCyan;
            lnkHeroSite.VisitedLinkColor = Theme.AccentIce;
            lnkHeroSite.BackColor = Color.Transparent;
            lnkHeroSite.AutoSize = true;
            lnkHeroSite.LinkClicked += delegate { OpenUrl(BrandAssets.BrandWebsiteUrl); };

            Label lblPhone = new Label();
            lblPhone.Text = "   |   " + BrandAssets.BrandPhone;
            lblPhone.Font = Theme.FontBody;
            lblPhone.ForeColor = Theme.TextMuted;
            lblPhone.BackColor = Color.Transparent;
            lblPhone.AutoSize = true;

            linkRow.Controls.Add(lnkHeroSite);
            linkRow.Controls.Add(lblPhone);

            heroText.Controls.Add(lblHeroName, 0, 0);
            heroText.Controls.Add(lblHeroSub, 0, 1);
            heroText.Controls.Add(linkRow, 0, 2);

            // Hero Score Badge
            Panel scoreBox = new Panel();
            scoreBox.Dock = DockStyle.Fill;
            scoreBox.BackColor = Color.FromArgb(16, 26, 36);
            scoreBox.Padding = new Padding(8);
            scoreBox.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.AccentTeal, 1)) e.Graphics.DrawRectangle(p, 0, 0, scoreBox.Width - 1, scoreBox.Height - 1);
            };
            TableLayoutPanel scGrid = new TableLayoutPanel();
            scGrid.Dock = DockStyle.Fill;
            scGrid.ColumnCount = 1;
            scGrid.RowCount = 2;
            scGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            scGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Label lblScT = new Label();
            lblScT.Text = L.T("جاهزية الجهاز للألعاب", "Gaming Readiness");
            lblScT.Font = Theme.FontSmall;
            lblScT.ForeColor = Theme.TextMuted;
            lblScT.Dock = DockStyle.Fill;
            lblScT.TextAlign = ContentAlignment.MiddleCenter;

            _lblHeroScore = new Label();
            _lblHeroScore.Text = "--%";
            _lblHeroScore.Font = new Font("Segoe UI", 28f, FontStyle.Bold);
            _lblHeroScore.ForeColor = Theme.StatusOk;
            _lblHeroScore.Dock = DockStyle.Fill;
            _lblHeroScore.TextAlign = ContentAlignment.MiddleCenter;

            scGrid.Controls.Add(lblScT, 0, 0);
            scGrid.Controls.Add(_lblHeroScore, 0, 1);
            scoreBox.Controls.Add(scGrid);

            if (L.IsArabic)
            {
                heroGrid.Controls.Add(scoreBox, 0, 0);
                heroGrid.Controls.Add(heroText, 1, 0);
                heroGrid.Controls.Add(heroLogo, 2, 0);
            }
            else
            {
                heroGrid.Controls.Add(heroLogo, 0, 0);
                heroGrid.Controls.Add(heroText, 1, 0);
                heroGrid.Controls.Add(scoreBox, 2, 0);
            }
            hero.Controls.Add(heroGrid);
            page.Controls.Add(hero, 0, 1);

            // --- Row 2: Quick Action Bar ---
            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.Dock = DockStyle.Fill;
            actions.FlowDirection = FlowDir;
            actions.Padding = new Padding(0, 2, 0, 4);

            Button btnScan = Theme.CreateActionButton(L.T("إعادة الفحص الشامل", "Full System Scan"), Theme.AccentCyan, 160, 38);
            btnScan.Click += delegate { RunFullScanAsync(); };

            Button btnFixMissing = Theme.CreateActionButton(L.T("تثبيت برامج الألعاب الناقصة", "Install Missing Gaming Apps"), Theme.StatusOk, 215, 38);
            btnFixMissing.Click += delegate { ShowPage(4); InstallMissingRuntimesAsync(); };

            Button btnGoBench = Theme.CreateActionButton(L.T("اختبار الأداء Benchmark", "CPU & GPU Benchmark"), Theme.AccentTeal, 185, 38);
            btnGoBench.Click += delegate { ShowPage(2); };

            Button btnGoTemps = Theme.CreateActionButton(L.T("الحرارة والمستشعرات", "Live Temperatures"), Theme.AccentPurple, 165, 38);
            btnGoTemps.Click += delegate { ShowPage(1); };

            Button btnExport = Theme.CreateActionButton(L.T("تصدير تقرير HTML للعميل", "Export HTML Report"), Theme.BgElevated, 185, 38);
            btnExport.Click += delegate { ExportReport(); };

            actions.Controls.Add(btnScan);
            actions.Controls.Add(btnFixMissing);
            actions.Controls.Add(btnGoBench);
            actions.Controls.Add(btnGoTemps);
            actions.Controls.Add(btnExport);
            page.Controls.Add(actions, 0, 2);

            // --- Row 3: 4 KPI Cards ---
            TableLayoutPanel kpis = new TableLayoutPanel();
            kpis.Dock = DockStyle.Fill;
            kpis.ColumnCount = 4;
            kpis.RowCount = 1;
            kpis.Margin = new Padding(0, 0, 0, 8);
            for (int i = 0; i < 4; i++) kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            kpis.Controls.Add(CreateStatCard(L.T("برامج الألعاب الناقصة", "Missing Gaming Runtimes"), out _lblMissingRuntimesVal, Theme.AccentOrange), 0, 0);
            kpis.Controls.Add(CreateStatCard(L.T("مشاكل التعريفات", "Driver Warnings / Errors"), out _lblDriverIssuesVal, Theme.StatusWarn), 1, 0);
            kpis.Controls.Add(CreateStatCard(L.T("الأخطاء والكراش المرصودة", "Detected Crashes & Errors"), out _lblErrorsCountVal, Theme.StatusErr), 2, 0);
            kpis.Controls.Add(CreateStatCard(L.T("حرارة المعالج / كرت الشاشة", "Live CPU / GPU Temp"), out _lblQuickTempVal, Theme.AccentCyan), 3, 0);
            page.Controls.Add(kpis, 0, 3);

            // --- Row 4: Specs Grid ---
            _dgvSpecs = new DataGridView();
            _dgvSpecs.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvSpecs);
            ApplyGridAlignment(_dgvSpecs);
            _dgvSpecs.ReadOnly = true;
            _dgvSpecs.Columns.Add("colItem", L.T("المكوّن / الفحص", "Component / Check"));
            _dgvSpecs.Columns.Add("colVal", L.T("القيمة المكتشفة", "Detected Value"));
            _dgvSpecs.Columns.Add("colNote", L.T("ملاحظات الجاهزية للألعاب", "Gaming Readiness Status"));
            _dgvSpecs.Columns[0].FillWeight = 22;
            _dgvSpecs.Columns[1].FillWeight = 44;
            _dgvSpecs.Columns[2].FillWeight = 34;
            page.Controls.Add(_dgvSpecs, 0, 4);

            // --- Row 5: Technician Recommendations ---
            Panel sumCard = Theme.CreateCardPanel();
            sumCard.Dock = DockStyle.Fill;
            sumCard.Margin = new Padding(0, 8, 0, 0);
            TableLayoutPanel sumLayout = new TableLayoutPanel();
            sumLayout.Dock = DockStyle.Fill;
            sumLayout.ColumnCount = 1;
            sumLayout.RowCount = 2;
            sumLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            sumLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Label lblSumT = new Label();
            lblSumT.Text = L.T("ملخص التشخيص وأهم التوصيات لفني الصيانة:", "Technician Diagnostic Summary & Recommendations:");
            lblSumT.Font = Theme.FontSection;
            lblSumT.ForeColor = Theme.AccentCyan;
            lblSumT.Dock = DockStyle.Fill;
            lblSumT.TextAlign = AlignStart;

            _txtDashboardSummary = new TextBox();
            _txtDashboardSummary.Multiline = true;
            _txtDashboardSummary.ReadOnly = true;
            _txtDashboardSummary.ScrollBars = ScrollBars.Vertical;
            _txtDashboardSummary.Dock = DockStyle.Fill;
            _txtDashboardSummary.BackColor = Theme.BgElevated;
            _txtDashboardSummary.ForeColor = Theme.TextPrimary;
            _txtDashboardSummary.BorderStyle = BorderStyle.None;
            _txtDashboardSummary.Font = Theme.FontBody;

            sumLayout.Controls.Add(lblSumT, 0, 0);
            sumLayout.Controls.Add(_txtDashboardSummary, 0, 1);
            sumCard.Controls.Add(sumLayout);
            page.Controls.Add(sumCard, 0, 5);
        }

        // =====================================================================
        // PAGE 1: LIVE TEMPERATURES (5 CARDS: CPU, GPU, MOTHERBOARD, RAM, NVME)
        // =====================================================================
        private void BuildTemperaturePage()
        {
            TableLayoutPanel page = CreateStructuredPage(
                L.T("مراقبة الحرارة والمستشعرات (Live)", "Live Hardware Temperatures & Sensors"),
                L.T("قراءة مباشرة لحرارة المعالج (CPU)، كرت الشاشة (GPU)، اللوحة الأم، الرامات، والأقراص مع رسم بياني وتنبيهات السخونة",
                    "Real-time CPU, GPU, Motherboard, RAM & NVMe thermal monitoring with live trend chart and overheating alerts"),
                5);

            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));  // Row 1: Toolbar
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));  // Row 2: Sensor Engine Note
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 152)); // Row 3: 5 Thermal Cards
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 195)); // Row 4: Live Chart + Alerts
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Row 5: All Sensors Grid

            // Row 1: Toolbar
            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDir;

            _btnEnablePawnIo = Theme.CreateActionButton(
                L.T("تفعيل مستشعرات المعالج واللوحة والرام (PawnIO الرسمي)", "Enable CPU / Board / RAM Sensors (Signed PawnIO)"),
                Theme.AccentPurple, 380, 36);
            _btnEnablePawnIo.Click += delegate { EnablePawnIoSensorsAsync(); };

            _btnToggleTempPause = Theme.CreateActionButton(L.T("إيقاف مؤقت", "Pause"), Theme.BgElevated, 115, 36);
            _btnToggleTempPause.Click += delegate
            {
                _tempPaused = !_tempPaused;
                _btnToggleTempPause.Text = _tempPaused ? L.T("استئناف", "Resume") : L.T("إيقاف مؤقت", "Pause");
                _btnToggleTempPause.BackColor = _tempPaused ? Theme.StatusWarn : Theme.BgElevated;
            };

            Button btnRefreshTemp = Theme.CreateActionButton(L.T("تحديث الآن", "Refresh Now"), Theme.AccentCyan, 115, 36);
            btnRefreshTemp.Click += delegate { RefreshTemperaturesAsync(); };

            bar.Controls.Add(_btnEnablePawnIo);
            bar.Controls.Add(_btnToggleTempPause);
            bar.Controls.Add(btnRefreshTemp);
            page.Controls.Add(bar, 0, 1);

            // Row 2: Engine status note
            _lblSensorEngineNote = new Label();
            _lblSensorEngineNote.Dock = DockStyle.Fill;
            _lblSensorEngineNote.ForeColor = Theme.AccentIce;
            _lblSensorEngineNote.Font = Theme.FontSmall;
            _lblSensorEngineNote.TextAlign = AlignStart;
            page.Controls.Add(_lblSensorEngineNote, 0, 2);

            // Row 3: 5 Spacious Thermal Cards (CPU, GPU, Motherboard, RAM, NVMe/Storage)
            TableLayoutPanel tempCards = new TableLayoutPanel();
            tempCards.Dock = DockStyle.Fill;
            tempCards.ColumnCount = 5;
            tempCards.RowCount = 1;
            tempCards.Margin = new Padding(0, 2, 0, 8);
            for (int i = 0; i < 5; i++) tempCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));

            tempCards.Controls.Add(CreateThermalCard(L.T("المعالج (CPU)", "CPU Processor"), Theme.AccentOrange, out _lblCpuTempBig, out _lblCpuSub), 0, 0);
            tempCards.Controls.Add(CreateThermalCard(L.T("كرت الشاشة (GPU)", "Graphics (GPU)"), Theme.AccentCyan, out _lblGpuTempBig, out _lblGpuSub), 1, 0);
            tempCards.Controls.Add(CreateThermalCard(L.T("اللوحة الأم (Board)", "Motherboard"), Theme.AccentPurple, out _lblMoboTempBig, out _lblMoboSub), 2, 0);
            tempCards.Controls.Add(CreateThermalCard(L.T("الرامات (RAM)", "Memory (RAM)"), Theme.StatusOk, out _lblRamTempBig, out _lblRamSub), 3, 0);
            tempCards.Controls.Add(CreateThermalCard(L.T("التخزين (NVMe/SSD)", "Storage Drive"), Theme.AccentIce, out _lblDiskTempBig, out _lblDiskSub), 4, 0);
            page.Controls.Add(tempCards, 0, 3);

            // Row 4: Live Chart + Alerts Card
            TableLayoutPanel midPanel = new TableLayoutPanel();
            midPanel.Dock = DockStyle.Fill;
            midPanel.ColumnCount = 2;
            midPanel.RowCount = 1;
            midPanel.Margin = new Padding(0, 0, 0, 8);
            midPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65f));
            midPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35f));

            _tempChart = new LiveTempChart();
            _tempChart.Dock = DockStyle.Fill;
            _tempChart.Margin = new Padding(0, 0, 8, 0);

            Panel alertCard = Theme.CreateCardPanel();
            alertCard.Dock = DockStyle.Fill;
            TableLayoutPanel alertInner = new TableLayoutPanel();
            alertInner.Dock = DockStyle.Fill;
            alertInner.ColumnCount = 1;
            alertInner.RowCount = 2;
            alertInner.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            alertInner.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Label lblAlertT = new Label();
            lblAlertT.Text = L.T("تنبيهات الحرارة والأمان:", "Thermal Health & Alerts:");
            lblAlertT.Font = Theme.FontSection;
            lblAlertT.ForeColor = Theme.StatusWarn;
            lblAlertT.Dock = DockStyle.Fill;
            lblAlertT.TextAlign = AlignStart;

            _txtThermalAlerts = new TextBox();
            _txtThermalAlerts.Multiline = true;
            _txtThermalAlerts.ReadOnly = true;
            _txtThermalAlerts.ScrollBars = ScrollBars.Vertical;
            _txtThermalAlerts.Dock = DockStyle.Fill;
            _txtThermalAlerts.BackColor = Theme.BgElevated;
            _txtThermalAlerts.ForeColor = Theme.TextPrimary;
            _txtThermalAlerts.BorderStyle = BorderStyle.None;
            _txtThermalAlerts.Font = Theme.FontBody;

            alertInner.Controls.Add(lblAlertT, 0, 0);
            alertInner.Controls.Add(_txtThermalAlerts, 0, 1);
            alertCard.Controls.Add(alertInner);

            midPanel.Controls.Add(_tempChart, 0, 0);
            midPanel.Controls.Add(alertCard, 1, 0);
            page.Controls.Add(midPanel, 0, 4);

            // Row 5: Detailed Sensors Grid
            _dgvSensors = new DataGridView();
            _dgvSensors.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvSensors);
            ApplyGridAlignment(_dgvSensors);
            _dgvSensors.ReadOnly = true;
            _dgvSensors.Columns.Add("cComp", L.T("القطعة", "Component"));
            _dgvSensors.Columns.Add("cHw", L.T("الهاردوير", "Hardware"));
            _dgvSensors.Columns.Add("cSens", L.T("المستشعر", "Sensor"));
            _dgvSensors.Columns.Add("cType", L.T("النوع", "Type"));
            _dgvSensors.Columns.Add("cVal", L.T("القراءة", "Value"));
            _dgvSensors.Columns.Add("cSrc", L.T("المصدر", "Source"));
            _dgvSensors.Columns[0].FillWeight = 13;
            _dgvSensors.Columns[1].FillWeight = 24;
            _dgvSensors.Columns[2].FillWeight = 25;
            _dgvSensors.Columns[3].FillWeight = 13;
            _dgvSensors.Columns[4].FillWeight = 12;
            _dgvSensors.Columns[5].FillWeight = 13;
            page.Controls.Add(_dgvSensors, 0, 5);
        }

        // =====================================================================
        // PAGE 2: REAL GPU BENCHMARK (OpenGL 3D SHADER) + MULTI-CORE CPU BENCHMARK
        // =====================================================================
        private void BuildBenchmarkPage()
        {
            TableLayoutPanel page = CreateStructuredPage(
                L.T("اختبار الأداء والضغط (GPU & CPU Benchmark)", "GPU & CPU Benchmark & Thermal Stress Suite"),
                L.T("اختبار حقيقي لقوة وثبات كرت الشاشة (OpenGL 3D Shader) والمعالج (Single & Multi-Core) مع مراقبة الحرارة لحظياً",
                    "Real hardware-accelerated OpenGL 3D GPU shader benchmark & Multi-Core CPU benchmark with live thermal telemetry"),
                1);
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            TableLayoutPanel split = new TableLayoutPanel();
            split.Dock = DockStyle.Fill;
            split.ColumnCount = 2;
            split.RowCount = 1;
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f)); // GPU 3D Benchmark
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f)); // CPU Benchmark + Combined Stress

            // --- LEFT: GPU 3D BENCHMARK CARD ---
            Panel gpuCard = Theme.CreateCardPanel();
            gpuCard.Dock = DockStyle.Fill;
            gpuCard.Margin = new Padding(0, 0, 10, 0);

            TableLayoutPanel gpuGrid = new TableLayoutPanel();
            gpuGrid.Dock = DockStyle.Fill;
            gpuGrid.ColumnCount = 1;
            gpuGrid.RowCount = 5;
            gpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));  // Title
            gpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));  // Controls
            gpuGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Live OpenGL 3D Viewport
            gpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));  // Progress
            gpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));  // Live Stats

            Label lblGpuT = new Label();
            lblGpuT.Text = L.T("اختبار كرت الشاشة ثلاثي الأبعاد (GPU 3D Shader Benchmark)", "GPU 3D Raymarching Shader Benchmark");
            lblGpuT.Font = Theme.FontSection;
            lblGpuT.ForeColor = Theme.AccentCyan;
            lblGpuT.Dock = DockStyle.Fill;
            lblGpuT.TextAlign = AlignStart;

            FlowLayoutPanel gpuCtrl = new FlowLayoutPanel();
            gpuCtrl.Dock = DockStyle.Fill;
            gpuCtrl.FlowDirection = FlowDir;

            _cmbGpuQuality = new ComboBox();
            _cmbGpuQuality.Width = 155;
            _cmbGpuQuality.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbGpuQuality.BackColor = Theme.BgElevated;
            _cmbGpuQuality.ForeColor = Theme.TextPrimary;
            _cmbGpuQuality.Items.AddRange(new object[] { "1080p High", "1440p Ultra", "4K Extreme Stress" });
            _cmbGpuQuality.SelectedIndex = 1;

            _cmbGpuDuration = new ComboBox();
            _cmbGpuDuration.Width = 140;
            _cmbGpuDuration.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbGpuDuration.BackColor = Theme.BgElevated;
            _cmbGpuDuration.ForeColor = Theme.TextPrimary;
            _cmbGpuDuration.Items.AddRange(new object[] { "30s Benchmark", "60s Benchmark", "Stress (Continuous)" });
            _cmbGpuDuration.SelectedIndex = 0;

            Button btnStartGpu = Theme.CreateActionButton(L.T("بدء اختبار GPU", "Start GPU Test"), Theme.AccentCyan, 130, 34);
            btnStartGpu.Click += delegate { StartGpuBenchmark(); };

            Button btnStopGpu = Theme.CreateActionButton(L.T("إيقاف", "Stop"), Theme.StatusErr, 80, 34);
            btnStopGpu.Click += delegate { if (_gpuCanvas != null) _gpuCanvas.StopBenchmark(); };

            gpuCtrl.Controls.Add(_cmbGpuQuality);
            gpuCtrl.Controls.Add(_cmbGpuDuration);
            gpuCtrl.Controls.Add(btnStartGpu);
            gpuCtrl.Controls.Add(btnStopGpu);

            _gpuCanvas = new GpuBenchmarkCanvas();
            _gpuCanvas.Dock = DockStyle.Fill;
            _gpuCanvas.Margin = new Padding(0, 6, 0, 6);
            _gpuCanvas.SetIdleMessage(L.T(
                "ULTRA PC GAMERS — اختبار كرت الشاشة 3D\r\nاضغط (بدء اختبار GPU) لقياس الفريمات FPS والحرارة تحت الضغط الكامل",
                "ULTRA PC GAMERS — 3D GPU BENCHMARK VIEWPORT\r\nClick 'Start GPU Test' to benchmark real FPS, 1% Low & GPU thermals"));

            _pbGpuBench = new ProgressBar();
            _pbGpuBench.Dock = DockStyle.Fill;

            TableLayoutPanel gpuStats = new TableLayoutPanel();
            gpuStats.Dock = DockStyle.Fill;
            gpuStats.ColumnCount = 4;
            gpuStats.RowCount = 1;
            gpuStats.Margin = new Padding(0, 6, 0, 0);
            for (int i = 0; i < 4; i++) gpuStats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            gpuStats.Controls.Add(CreateMiniMetric(L.T("الفريمات FPS", "Live FPS"), out _lblGpuBenchFps, Theme.AccentCyan), 0, 0);
            gpuStats.Controls.Add(CreateMiniMetric(L.T("المتوسط / 1% Low", "Avg / 1% Low"), out _lblGpuBenchAvg, Theme.AccentIce), 1, 0);
            gpuStats.Controls.Add(CreateMiniMetric(L.T("نقاط كرت الشاشة", "GPU Score"), out _lblGpuBenchScore, Theme.StatusOk), 2, 0);
            gpuStats.Controls.Add(CreateMiniMetric(L.T("الحرارة / الذروة", "GPU Temp / Peak"), out _lblGpuBenchThermal, Theme.AccentOrange), 3, 0);

            gpuGrid.Controls.Add(lblGpuT, 0, 0);
            gpuGrid.Controls.Add(gpuCtrl, 0, 1);
            gpuGrid.Controls.Add(_gpuCanvas, 0, 2);
            gpuGrid.Controls.Add(_pbGpuBench, 0, 3);
            gpuGrid.Controls.Add(gpuStats, 0, 4);
            gpuCard.Controls.Add(gpuGrid);

            // --- RIGHT: CPU BENCHMARK + COMBINED PSU/THERMAL STRESS CARD ---
            Panel cpuCard = Theme.CreateCardPanel();
            cpuCard.Dock = DockStyle.Fill;

            TableLayoutPanel cpuGrid = new TableLayoutPanel();
            cpuGrid.Dock = DockStyle.Fill;
            cpuGrid.ColumnCount = 1;
            cpuGrid.RowCount = 6;
            cpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));  // Title
            cpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));  // Controls
            cpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));  // Progress
            cpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 118)); // Single & Multi Score cards
            cpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 118)); // CPU Temp & Status card
            cpuGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Combined PSU/Thermal Stress Box

            Label lblCpuT = new Label();
            lblCpuT.UseMnemonic = false;
            lblCpuT.Text = L.T("اختبار المعالج (CPU Single & Multi-Core Benchmark)", "CPU Single-Core & Multi-Core Benchmark");
            lblCpuT.Font = Theme.FontSection;
            lblCpuT.ForeColor = Theme.AccentOrange;
            lblCpuT.Dock = DockStyle.Fill;
            lblCpuT.TextAlign = AlignStart;

            FlowLayoutPanel cpuCtrl = new FlowLayoutPanel();
            cpuCtrl.Dock = DockStyle.Fill;
            cpuCtrl.FlowDirection = FlowDir;

            _cmbCpuDuration = new ComboBox();
            _cmbCpuDuration.Width = 155;
            _cmbCpuDuration.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbCpuDuration.BackColor = Theme.BgElevated;
            _cmbCpuDuration.ForeColor = Theme.TextPrimary;
            _cmbCpuDuration.Items.AddRange(new object[] { "30s Quick Bench", "60s Standard Bench", "Thermal Stress (Continuous)" });
            _cmbCpuDuration.SelectedIndex = 0;

            Button btnStartCpu = Theme.CreateActionButton(L.T("بدء اختبار CPU", "Start CPU Test"), Theme.AccentOrange, 130, 34);
            btnStartCpu.Click += delegate { StartCpuBenchmark(); };

            Button btnStopCpu = Theme.CreateActionButton(L.T("إيقاف", "Stop"), Theme.StatusErr, 80, 34);
            btnStopCpu.Click += delegate { _cpuBench.Stop(); };

            cpuCtrl.Controls.Add(_cmbCpuDuration);
            cpuCtrl.Controls.Add(btnStartCpu);
            cpuCtrl.Controls.Add(btnStopCpu);

            _pbCpuBench = new ProgressBar();
            _pbCpuBench.Dock = DockStyle.Fill;

            TableLayoutPanel cpuScoresRow = new TableLayoutPanel();
            cpuScoresRow.Dock = DockStyle.Fill;
            cpuScoresRow.ColumnCount = 2;
            cpuScoresRow.RowCount = 1;
            cpuScoresRow.Margin = new Padding(0, 8, 0, 6);
            cpuScoresRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            cpuScoresRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            cpuScoresRow.Controls.Add(CreateMiniMetric(L.T("نقاط النواة الواحدة (Single)", "Single-Core Score"), out _lblCpuBenchSingle, Theme.AccentIce), 0, 0);
            cpuScoresRow.Controls.Add(CreateMiniMetric(L.T("نقاط جميع الأنوية (Multi)", "Multi-Core Score"), out _lblCpuBenchMulti, Theme.StatusOk), 1, 0);

            TableLayoutPanel cpuThermRow = new TableLayoutPanel();
            cpuThermRow.Dock = DockStyle.Fill;
            cpuThermRow.ColumnCount = 2;
            cpuThermRow.RowCount = 1;
            cpuThermRow.Margin = new Padding(0, 4, 0, 8);
            cpuThermRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            cpuThermRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            cpuThermRow.Controls.Add(CreateMiniMetric(L.T("حرارة المعالج / الذروة", "CPU Temp / Peak"), out _lblCpuBenchThermal, Theme.AccentOrange), 0, 0);
            cpuThermRow.Controls.Add(CreateMiniMetric(L.T("حالة الاختبار والتقييم", "Status / Tier"), out _lblCpuBenchStatus, Theme.AccentCyan), 1, 0);

            // Combined Stress Test box (CPU + GPU together to verify Power Supply & Cooling!)
            Panel comboBox = new Panel();
            comboBox.Dock = DockStyle.Fill;
            comboBox.BackColor = Theme.BgElevated;
            comboBox.Padding = new Padding(14);
            comboBox.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.AccentTeal, 1)) e.Graphics.DrawRectangle(p, 0, 0, comboBox.Width - 1, comboBox.Height - 1);
            };
            TableLayoutPanel comboGrid = new TableLayoutPanel();
            comboGrid.Dock = DockStyle.Fill;
            comboGrid.ColumnCount = 1;
            comboGrid.RowCount = 3;
            comboGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            comboGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            comboGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

            Label lblComboT = new Label();
            lblComboT.Text = L.T("اختبار الثبات المزدوج (CPU + GPU Full Load Stress)", "Combined Stability Test (CPU + GPU Power & Cooling Stress)");
            lblComboT.Font = Theme.FontBodyBold;
            lblComboT.ForeColor = Theme.StatusWarn;
            lblComboT.Dock = DockStyle.Fill;
            lblComboT.TextAlign = AlignStart;

            Label lblComboDesc = new Label();
            lblComboDesc.Text = L.T(
                "يشغّل ضغط المعالج وكرت الشاشة معاً في نفس الوقت لفحص كفاءة الباور سبلاي (PSU) والتبريد وتهوية الكيس وكشف أي ريستارت مفاجئ قبل تسليم الجهاز للعميل.",
                "Runs simultaneous full CPU + GPU 3D load to verify Power Supply (PSU) stability, case airflow, and thermal limits before handing the PC to the customer.");
            lblComboDesc.Font = Theme.FontSmall;
            lblComboDesc.ForeColor = Theme.TextMuted;
            lblComboDesc.Dock = DockStyle.Fill;
            lblComboDesc.TextAlign = AlignTopStart;

            FlowLayoutPanel comboBtns = new FlowLayoutPanel();
            comboBtns.Dock = DockStyle.Fill;
            comboBtns.FlowDirection = FlowDir;

            Button btnComboStart = Theme.CreateActionButton(L.T("بدء الضغط المزدوج (CPU+GPU)", "Start Combined Stress"), Theme.StatusWarn, 215, 36);
            btnComboStart.Click += delegate
            {
                _cmbGpuDuration.SelectedIndex = 2;
                _cmbCpuDuration.SelectedIndex = 2;
                StartGpuBenchmark();
                StartCpuBenchmark();
            };

            Button btnComboStop = Theme.CreateActionButton(L.T("إيقاف الكل", "Stop All Tests"), Theme.StatusErr, 120, 36);
            btnComboStop.Click += delegate
            {
                _cpuBench.Stop();
                if (_gpuCanvas != null) _gpuCanvas.StopBenchmark();
            };

            comboBtns.Controls.Add(btnComboStart);
            comboBtns.Controls.Add(btnComboStop);

            comboGrid.Controls.Add(lblComboT, 0, 0);
            comboGrid.Controls.Add(lblComboDesc, 0, 1);
            comboGrid.Controls.Add(comboBtns, 0, 2);
            comboBox.Controls.Add(comboGrid);

            cpuGrid.Controls.Add(lblCpuT, 0, 0);
            cpuGrid.Controls.Add(cpuCtrl, 0, 1);
            cpuGrid.Controls.Add(_pbCpuBench, 0, 2);
            cpuGrid.Controls.Add(cpuScoresRow, 0, 3);
            cpuGrid.Controls.Add(cpuThermRow, 0, 4);
            cpuGrid.Controls.Add(comboBox, 0, 5);
            cpuCard.Controls.Add(cpuGrid);

            split.Controls.Add(gpuCard, 0, 0);
            split.Controls.Add(cpuCard, 1, 0);
            page.Controls.Add(split, 0, 1);
        }

        private Panel CreateMiniMetric(string title, out Label valLbl, Color accent)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.BackColor = Theme.BgElevated;
            p.Margin = new Padding(4, 0, 4, 0);
            p.Padding = new Padding(8, 6, 8, 6);

            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 1;
            t.RowCount = 2;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Label lblT = new Label();
            lblT.Text = title;
            lblT.Font = Theme.FontSmall;
            lblT.ForeColor = Theme.TextMuted;
            lblT.Dock = DockStyle.Fill;
            lblT.TextAlign = ContentAlignment.MiddleCenter;

            valLbl = new Label();
            valLbl.Text = "--";
            valLbl.Font = new Font("Segoe UI", 13.5f, FontStyle.Bold);
            valLbl.ForeColor = accent;
            valLbl.Dock = DockStyle.Fill;
            valLbl.TextAlign = ContentAlignment.MiddleCenter;

            t.Controls.Add(lblT, 0, 0);
            t.Controls.Add(valLbl, 0, 1);
            p.Controls.Add(t);
            return p;
        }

        private void StartGpuBenchmark()
        {
            _peakGpuTempC = (_lastTemps != null && _lastTemps.GpuTempC.HasValue) ? _lastTemps.GpuTempC.Value : 0;
            int quality = _cmbGpuQuality.SelectedIndex + 1;
            int dur = _cmbGpuDuration.SelectedIndex == 0 ? 30 : (_cmbGpuDuration.SelectedIndex == 1 ? 60 : 0);
            _pbGpuBench.Value = 0;

            _gpuCanvas.StartBenchmark(dur, quality, delegate(GpuBenchStats st)
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(delegate
                {
                    _lblGpuBenchFps.Text = st.CurrentFps.ToString("0.0");
                    _lblGpuBenchAvg.Text = string.Format("{0:0} / {1:0}", st.AverageFps, st.Min1PercentFps);
                    _lblGpuBenchScore.Text = string.Format("{0:N0}", st.UltraGpuScore);
                    _pbGpuBench.Value = Math.Max(0, Math.Min(100, st.Percent));

                    double curT = (_lastTemps != null && _lastTemps.GpuTempC.HasValue) ? _lastTemps.GpuTempC.Value : 0;
                    if (curT > _peakGpuTempC) _peakGpuTempC = curT;
                    _lblGpuBenchThermal.Text = curT > 0 ? string.Format("{0:0}°C / {1:0}°C", curT, _peakGpuTempC) : "--";
                    _lblGpuBenchThermal.ForeColor = Theme.ColorForTemp(curT > 0 ? (double?)curT : null, false);

                    if (st.IsFinished)
                    {
                        _lblGlobalStatus.Text = string.Format("GPU Benchmark ({0}): Score {1:N0} | Avg {2:0.0} FPS | {3}",
                            st.RendererName, st.UltraGpuScore, st.AverageFps, st.Rating);
                    }
                }));
            });
        }

        private void StartCpuBenchmark()
        {
            _peakCpuTempC = (_lastTemps != null && _lastTemps.CpuTempC.HasValue) ? _lastTemps.CpuTempC.Value : 0;
            int dur = _cmbCpuDuration.SelectedIndex == 0 ? 30 : (_cmbCpuDuration.SelectedIndex == 1 ? 60 : 0);
            _pbCpuBench.Value = 0;
            _lblCpuBenchSingle.Text = "--";
            _lblCpuBenchMulti.Text = "--";
            _lblCpuBenchStatus.Text = L.T("قيد التشغيل...", "Running...");

            _cpuBench.StartAsync(dur, delegate(CpuBenchProgress pr)
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(delegate
                {
                    if (pr.SingleCoreScore > 0) _lblCpuBenchSingle.Text = string.Format("{0:N0}", pr.SingleCoreScore);
                    if (pr.MultiCoreScore > 0) _lblCpuBenchMulti.Text = string.Format("{0:N0}", pr.MultiCoreScore);
                    _pbCpuBench.Value = Math.Max(0, Math.Min(100, pr.Percent));

                    double curT = (_lastTemps != null && _lastTemps.CpuTempC.HasValue) ? _lastTemps.CpuTempC.Value : 0;
                    if (curT > _peakCpuTempC) _peakCpuTempC = curT;
                    _lblCpuBenchThermal.Text = curT > 0 ? string.Format("{0:0}°C / {1:0}°C", curT, _peakCpuTempC) : L.T("فعّل PawnIO", "Enable PawnIO");
                    _lblCpuBenchThermal.ForeColor = Theme.ColorForTemp(curT > 0 ? (double?)curT : null, false);

                    _lblCpuBenchStatus.Text = pr.IsFinished
                        ? (string.IsNullOrEmpty(pr.Rating) ? L.T("مكتمل", "Done") : pr.Rating)
                        : string.Format("{0} ({1:0}s)", pr.Phase, pr.ElapsedSeconds);

                    if (pr.IsFinished)
                    {
                        _lblGlobalStatus.Text = string.Format("CPU Benchmark Finished — Single: {0:N0} | Multi: {1:N0} ({2}x)",
                            pr.SingleCoreScore, pr.MultiCoreScore, pr.ScalingRatio);
                    }
                }));
            });
        }

        // =====================================================================
        // PAGE 3: ERRORS & GAME CRASH DIAGNOSTICS
        // =====================================================================
        private void BuildErrorsPage()
        {
            TableLayoutPanel page = CreateStructuredPage(
                L.T("عارض الأخطاء وكراش الألعاب والهاردوير", "Errors & Game Crash Diagnostics"),
                L.T("تحليل ذكي لسجل أخطاء الويندوز (كراش الألعاب، كرت الشاشة TDR، أخطاء الرام واللوحة WHEA، الشاشة الزرقاء، ومدير الأجهزة)",
                    "Smart Windows Event Log & Hardware Fault analyzer (Game crashes, GPU TDR, RAM/CPU WHEA, BSOD & Device Manager)"),
                4);

            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));  // Row 1: 4 Counter Cards
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));  // Row 2: Filter buttons
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Row 3: Errors Grid
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 200)); // Row 4: Repair bar + Details

            TableLayoutPanel errKpis = new TableLayoutPanel();
            errKpis.Dock = DockStyle.Fill;
            errKpis.ColumnCount = 4;
            errKpis.RowCount = 1;
            errKpis.Margin = new Padding(0, 0, 0, 6);
            for (int i = 0; i < 4; i++) errKpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            errKpis.Controls.Add(CreateStatCard(L.T("كراش الألعاب والبرامج", "Game / App Crashes"), out _lblErrGameVal, Theme.AccentOrange), 0, 0);
            errKpis.Controls.Add(CreateStatCard(L.T("أخطاء كرت الشاشة (GPU/TDR)", "GPU / TDR Errors"), out _lblErrGpuVal, Theme.AccentCyan), 1, 0);
            errKpis.Controls.Add(CreateStatCard(L.T("أخطاء الرام واللوحة (WHEA)", "RAM / CPU / Board WHEA"), out _lblErrRamMoboVal, Theme.AccentPurple), 2, 0);
            errKpis.Controls.Add(CreateStatCard(L.T("شاشة زرقاء / طاقة (BSOD/PSU)", "BSOD / Power Loss"), out _lblErrBsodVal, Theme.StatusErr), 3, 0);
            page.Controls.Add(errKpis, 0, 1);

            FlowLayoutPanel filters = new FlowLayoutPanel();
            filters.Dock = DockStyle.Fill;
            filters.FlowDirection = FlowDir;
            AddFilterBtn(filters, L.T("الكل", "All"), "ALL", Theme.AccentCyan);
            AddFilterBtn(filters, L.T("كراش الألعاب", "Game Crashes"), "GAME", Theme.AccentOrange);
            AddFilterBtn(filters, L.T("كرت الشاشة GPU", "GPU Errors"), "GPU", Theme.AccentTeal);
            AddFilterBtn(filters, L.T("الرام واللوحة الأم", "RAM & Board"), "RAM_MOBO", Theme.AccentPurple);
            AddFilterBtn(filters, L.T("BSOD والطاقة", "BSOD & Power"), "BSOD", Theme.StatusErr);
            AddFilterBtn(filters, L.T("مدير الأجهزة", "Devices / Disk"), "DEV", Theme.StatusWarn);
            Button btnRescanErr = Theme.CreateActionButton(L.T("تحديث الأخطاء", "Rescan"), Theme.BgElevated, 115, 32);
            btnRescanErr.Click += delegate { RefreshErrorsOnlyAsync(); };
            filters.Controls.Add(btnRescanErr);
            page.Controls.Add(filters, 0, 2);

            _dgvErrors = new DataGridView();
            _dgvErrors.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvErrors);
            ApplyGridAlignment(_dgvErrors);
            _dgvErrors.ReadOnly = true;
            _dgvErrors.Columns.Add("eTime", L.T("الوقت", "Time"));
            _dgvErrors.Columns.Add("eCat", L.T("الفئة", "Category"));
            _dgvErrors.Columns.Add("eSev", L.T("الخطورة", "Severity"));
            _dgvErrors.Columns.Add("eComp", L.T("اللعبة / القطعة", "App / Component"));
            _dgvErrors.Columns.Add("eCode", L.T("الكود / الملف", "Code / Module"));
            _dgvErrors.Columns.Add("eDiag", L.T("التشخيص السريع", "Quick Diagnosis"));
            _dgvErrors.Columns[0].FillWeight = 13;
            _dgvErrors.Columns[1].FillWeight = 16;
            _dgvErrors.Columns[2].FillWeight = 8;
            _dgvErrors.Columns[3].FillWeight = 18;
            _dgvErrors.Columns[4].FillWeight = 15;
            _dgvErrors.Columns[5].FillWeight = 30;
            _dgvErrors.SelectionChanged += delegate { ShowSelectedErrorDetails(); };
            page.Controls.Add(_dgvErrors, 0, 3);

            TableLayoutPanel bot = new TableLayoutPanel();
            bot.Dock = DockStyle.Fill;
            bot.ColumnCount = 1;
            bot.RowCount = 2;
            bot.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            bot.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            bot.Margin = new Padding(0, 6, 0, 0);

            FlowLayoutPanel repairBar = new FlowLayoutPanel();
            repairBar.Dock = DockStyle.Fill;
            repairBar.FlowDirection = FlowDir;

            Button btnRamTest = Theme.CreateActionButton(L.T("اختبار الرام (mdsched)", "RAM Test (mdsched)"), Theme.AccentPurple, 175, 32);
            btnRamTest.Click += delegate { try { Process.Start("mdsched.exe"); } catch { } };
            Button btnSfc = Theme.CreateActionButton(L.T("إصلاح ملفات النظام (SFC)", "System Repair (SFC)"), Theme.AccentTeal, 185, 32);
            btnSfc.Click += delegate { RunRepairCommandAsync("sfc.exe", "/scannow", "SFC /scannow"); };
            Button btnDism = Theme.CreateActionButton(L.T("إصلاح الويندوز (DISM)", "DISM RestoreHealth"), Theme.AccentCyan, 175, 32);
            btnDism.Click += delegate { RunRepairCommandAsync("dism.exe", "/online /cleanup-image /restorehealth", "DISM RestoreHealth"); };
            Button btnShaderClean = Theme.CreateActionButton(L.T("مسح كاش DirectX Shader", "Clear Shader Cache"), Theme.StatusWarn, 185, 32);
            btnShaderClean.Click += delegate { ClearDirectXShaderCache(); };

            repairBar.Controls.Add(btnRamTest);
            repairBar.Controls.Add(btnSfc);
            repairBar.Controls.Add(btnDism);
            repairBar.Controls.Add(btnShaderClean);

            TableLayoutPanel detGrid = new TableLayoutPanel();
            detGrid.Dock = DockStyle.Fill;
            detGrid.ColumnCount = 2;
            detGrid.RowCount = 1;
            detGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
            detGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));

            _txtErrorDetail = new TextBox();
            _txtErrorDetail.Multiline = true;
            _txtErrorDetail.ReadOnly = true;
            _txtErrorDetail.ScrollBars = ScrollBars.Vertical;
            _txtErrorDetail.Dock = DockStyle.Fill;
            _txtErrorDetail.BackColor = Theme.BgCard;
            _txtErrorDetail.ForeColor = Theme.TextPrimary;
            _txtErrorDetail.Font = Theme.FontBody;

            _txtRepairLog = new TextBox();
            _txtRepairLog.Multiline = true;
            _txtRepairLog.ReadOnly = true;
            _txtRepairLog.ScrollBars = ScrollBars.Vertical;
            _txtRepairLog.Dock = DockStyle.Fill;
            _txtRepairLog.BackColor = Color.FromArgb(9, 13, 20);
            _txtRepairLog.ForeColor = Theme.StatusOk;
            _txtRepairLog.Font = Theme.FontMono;

            detGrid.Controls.Add(_txtErrorDetail, 0, 0);
            detGrid.Controls.Add(_txtRepairLog, 1, 0);
            bot.Controls.Add(repairBar, 0, 0);
            bot.Controls.Add(detGrid, 0, 1);
            page.Controls.Add(bot, 0, 4);
        }

        private void AddFilterBtn(FlowLayoutPanel panel, string text, string key, Color color)
        {
            Button b = Theme.CreateActionButton(text, color, 125, 32);
            b.Click += delegate { _activeErrorFilter = key; BindErrorsGrid(); };
            panel.Controls.Add(b);
        }

        // =====================================================================
        // PAGE 4: GAMING RUNTIMES
        // =====================================================================
        private void BuildRuntimesPage()
        {
            TableLayoutPanel page = CreateStructuredPage(
                L.T("برامج ومكتبات الألعاب الضرورية فقط", "Essential Gaming Runtimes Only"),
                L.T("فحص وتثبيت DirectX و Visual C++ 2005-2022 و .NET و OpenAL و PhysX و Vulkan و WebView2 — يدعم التثبيت الأوفلاين من الفلاشة",
                    "Scan & silently install DirectX, Visual C++ 2005-2022, .NET, OpenAL, PhysX, Vulkan & WebView2 — supports Offline USB Pack"),
                3);
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 155));

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDir;

            Button btnInstallMissing = Theme.CreateActionButton(L.T("تثبيت جميع الناقص للألعاب", "Install All Missing"), Theme.StatusOk, 205, 36);
            btnInstallMissing.Click += delegate { InstallMissingRuntimesAsync(); };
            Button btnInstallSelected = Theme.CreateActionButton(L.T("تثبيت المحدد فقط", "Install Selected"), Theme.AccentCyan, 145, 36);
            btnInstallSelected.Click += delegate { InstallSelectedRuntimesAsync(); };
            Button btnDownloadUsb = Theme.CreateActionButton(L.T("تحميل حزمة أوفلاين للفلاشة (USB)", "Download Offline USB Pack"), Theme.AccentPurple, 225, 36);
            btnDownloadUsb.Click += delegate { DownloadOfflineUsbPackAsync(); };
            Button btnOpenOffline = Theme.CreateActionButton(L.T("مجلد OfflinePackages", "Open OfflinePackages"), Theme.BgElevated, 165, 36);
            btnOpenOffline.Click += delegate { try { Directory.CreateDirectory(_installerService.OfflineFolderPath); Process.Start("explorer.exe", _installerService.OfflineFolderPath); } catch { } };

            bar.Controls.Add(btnInstallMissing);
            bar.Controls.Add(btnInstallSelected);
            bar.Controls.Add(btnDownloadUsb);
            bar.Controls.Add(btnOpenOffline);
            page.Controls.Add(bar, 0, 1);

            _dgvRuntimes = new DataGridView();
            _dgvRuntimes.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvRuntimes);
            ApplyGridAlignment(_dgvRuntimes);

            DataGridViewCheckBoxColumn chkCol = new DataGridViewCheckBoxColumn();
            chkCol.Name = "rSel";
            chkCol.HeaderText = L.T("تثبيت", "Install");
            chkCol.FillWeight = 7;
            _dgvRuntimes.Columns.Add(chkCol);
            _dgvRuntimes.Columns.Add("rName", L.T("البرنامج / المكتبة", "Runtime / Library"));
            _dgvRuntimes.Columns.Add("rCat", L.T("الفئة", "Category"));
            _dgvRuntimes.Columns.Add("rStatus", L.T("الحالة", "Status"));
            _dgvRuntimes.Columns.Add("rVer", L.T("الإصدار", "Version"));
            _dgvRuntimes.Columns.Add("rDesc", L.T("الأهمية للألعاب", "Purpose for Gaming"));
            _dgvRuntimes.Columns[1].FillWeight = 24;
            _dgvRuntimes.Columns[2].FillWeight = 11;
            _dgvRuntimes.Columns[3].FillWeight = 11;
            _dgvRuntimes.Columns[4].FillWeight = 16;
            _dgvRuntimes.Columns[5].FillWeight = 31;
            for (int i = 1; i < _dgvRuntimes.Columns.Count; i++) _dgvRuntimes.Columns[i].ReadOnly = true;
            page.Controls.Add(_dgvRuntimes, 0, 2);

            TableLayoutPanel logGrid = new TableLayoutPanel();
            logGrid.Dock = DockStyle.Fill;
            logGrid.ColumnCount = 1;
            logGrid.RowCount = 2;
            logGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
            logGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            logGrid.Margin = new Padding(0, 8, 0, 0);

            _pbRuntime = new ProgressBar();
            _pbRuntime.Dock = DockStyle.Fill;

            _txtRuntimeLog = new TextBox();
            _txtRuntimeLog.Multiline = true;
            _txtRuntimeLog.ReadOnly = true;
            _txtRuntimeLog.ScrollBars = ScrollBars.Vertical;
            _txtRuntimeLog.Dock = DockStyle.Fill;
            _txtRuntimeLog.BackColor = Color.FromArgb(9, 13, 20);
            _txtRuntimeLog.ForeColor = Theme.TextPrimary;
            _txtRuntimeLog.Font = Theme.FontMono;

            logGrid.Controls.Add(_pbRuntime, 0, 0);
            logGrid.Controls.Add(_txtRuntimeLog, 0, 1);
            page.Controls.Add(logGrid, 0, 3);
        }

        // =====================================================================
        // PAGE 5: ESSENTIAL DRIVERS
        // =====================================================================
        private void BuildDriversPage()
        {
            TableLayoutPanel page = CreateStructuredPage(
                L.T("التعريفات الأساسية للألعاب فقط", "Essential Gaming Drivers Only"),
                L.T("فحص كرت الشاشة (GPU) والشيبست والصوت والشبكة وأخطاء مدير الأجهزة عبر المصادر الرسمية فقط",
                    "Inspect GPU, Chipset, Audio, Network & Device Manager faults — official vendor & Windows Update sources only"),
                3);
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 160));

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDir;

            Button btnWuScan = Theme.CreateActionButton(L.T("بحث تعريفات Windows Update", "Search Windows Update"), Theme.AccentCyan, 210, 36);
            btnWuScan.Click += delegate { SearchWindowsUpdateDriversAsync(false); };
            Button btnWuInstall = Theme.CreateActionButton(L.T("تثبيت التعريفات الناقصة", "Install Missing Drivers"), Theme.StatusOk, 190, 36);
            btnWuInstall.Click += delegate { InstallWindowsUpdateDriversAsync(false); };
            Button btnOpenGpuUrl = Theme.CreateActionButton(L.T("تعريف كرت الشاشة الرسمي", "Official GPU Driver"), Theme.AccentTeal, 185, 36);
            btnOpenGpuUrl.Click += delegate { OpenDetectedDriverUrl("GPU"); };
            Button btnOpenChipsetUrl = Theme.CreateActionButton(L.T("تعريف الشيبست الرسمي", "Official Chipset Driver"), Theme.AccentPurple, 180, 36);
            btnOpenChipsetUrl.Click += delegate { OpenDetectedDriverUrl("الشيبست"); };
            Button btnDevMgmt = Theme.CreateActionButton(L.T("مدير الأجهزة", "Device Manager"), Theme.BgElevated, 125, 36);
            btnDevMgmt.Click += delegate { try { Process.Start("devmgmt.msc"); } catch { } };

            bar.Controls.Add(btnWuScan);
            bar.Controls.Add(btnWuInstall);
            bar.Controls.Add(btnOpenGpuUrl);
            bar.Controls.Add(btnOpenChipsetUrl);
            bar.Controls.Add(btnDevMgmt);
            page.Controls.Add(bar, 0, 1);

            _dgvDrivers = new DataGridView();
            _dgvDrivers.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvDrivers);
            ApplyGridAlignment(_dgvDrivers);
            _dgvDrivers.ReadOnly = true;
            _dgvDrivers.Columns.Add("dCat", L.T("الفئة", "Category"));
            _dgvDrivers.Columns.Add("dDev", L.T("القطعة / الجهاز", "Device"));
            _dgvDrivers.Columns.Add("dVer", L.T("الإصدار", "Version"));
            _dgvDrivers.Columns.Add("dDate", L.T("التاريخ", "Date"));
            _dgvDrivers.Columns.Add("dStat", L.T("الحالة", "Status"));
            _dgvDrivers.Columns.Add("dDiag", L.T("التشخيص والتوصية", "Diagnosis"));
            _dgvDrivers.Columns[0].FillWeight = 14;
            _dgvDrivers.Columns[1].FillWeight = 23;
            _dgvDrivers.Columns[2].FillWeight = 13;
            _dgvDrivers.Columns[3].FillWeight = 10;
            _dgvDrivers.Columns[4].FillWeight = 10;
            _dgvDrivers.Columns[5].FillWeight = 30;
            page.Controls.Add(_dgvDrivers, 0, 2);

            _txtDriverLog = new TextBox();
            _txtDriverLog.Multiline = true;
            _txtDriverLog.ReadOnly = true;
            _txtDriverLog.ScrollBars = ScrollBars.Vertical;
            _txtDriverLog.Dock = DockStyle.Fill;
            _txtDriverLog.Margin = new Padding(0, 8, 0, 0);
            _txtDriverLog.BackColor = Color.FromArgb(9, 13, 20);
            _txtDriverLog.ForeColor = Theme.TextPrimary;
            _txtDriverLog.Font = Theme.FontMono;
            page.Controls.Add(_txtDriverLog, 0, 3);
        }

        // =====================================================================
        // PAGE 6: BIOS INSPECTOR & SAFE UPDATER
        // =====================================================================
        private void BuildBiosPage()
        {
            TableLayoutPanel page = CreateStructuredPage(
                L.T("فحص وتحديث الـ BIOS بأمان", "BIOS Inspector & Safe Update Toolkit"),
                L.T("قراءة دقيقة للوحة الأم وإصدار الـ BIOS، فحص مخاطر Intel 13/14 Gen و BitLocker، تحديث UEFI الرسمي، وأداة تجهيز فلاشة FAT32",
                    "Motherboard & SMBIOS analysis, Intel 13/14th Gen microcode & BitLocker safety check, UEFI Windows Update & FAT32 USB flash prep"),
                4);
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 250));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDir;

            Button btnCheckUefiWu = Theme.CreateActionButton(L.T("فحص تحديث UEFI عبر Windows Update", "Check UEFI Firmware Update"), Theme.AccentCyan, 255, 36);
            btnCheckUefiWu.Click += delegate { SearchWindowsUpdateDriversAsync(true); };
            Button btnInstallUefiWu = Theme.CreateActionButton(L.T("تثبيت تحديث UEFI الرسمي", "Install Official UEFI Update"), Theme.StatusOk, 195, 36);
            btnInstallUefiWu.Click += delegate
            {
                if (_lastScan != null && _lastScan.Bios != null && _lastScan.Bios.IsBitLockerEnabled)
                {
                    MessageBox.Show(L.T("تحذير حرج! BitLocker مفعل — أوقفه مؤقتاً قبل تحديث الـ BIOS!", "Critical: BitLocker is active — suspend it before updating BIOS!"),
                        BrandAssets.BrandName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (MessageBox.Show(L.T("تأكد من استقرار الكهرباء (يفضل UPS). متابعة التحديث الرسمي عبر Windows Update؟", "Ensure stable AC/UPS power. Proceed with official Windows Update UEFI check/install?"),
                    BrandAssets.BrandName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    InstallWindowsUpdateDriversAsync(true);
                }
            };
            Button btnOpenBoardPage = Theme.CreateActionButton(L.T("فتح صفحة BIOS الرسمية للوحة الأم", "Open Official Board BIOS Page"), Theme.AccentTeal, 235, 36);
            btnOpenBoardPage.Click += delegate
            {
                if (_lastScan != null && _lastScan.Bios != null && !string.IsNullOrEmpty(_lastScan.Bios.OfficialSupportUrl))
                    OpenUrl(_lastScan.Bios.OfficialSupportUrl);
            };
            bar.Controls.Add(btnCheckUefiWu);
            bar.Controls.Add(btnInstallUefiWu);
            bar.Controls.Add(btnOpenBoardPage);
            page.Controls.Add(bar, 0, 1);

            TableLayoutPanel topSplit = new TableLayoutPanel();
            topSplit.Dock = DockStyle.Fill;
            topSplit.ColumnCount = 2;
            topSplit.RowCount = 1;
            topSplit.Margin = new Padding(0, 0, 0, 8);
            topSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            topSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

            _dgvBiosInfo = new DataGridView();
            _dgvBiosInfo.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvBiosInfo);
            ApplyGridAlignment(_dgvBiosInfo);
            _dgvBiosInfo.ReadOnly = true;
            _dgvBiosInfo.Columns.Add("bKey", L.T("المعلومة", "Field"));
            _dgvBiosInfo.Columns.Add("bVal", L.T("القيمة", "Value"));
            _dgvBiosInfo.Columns[0].FillWeight = 36;
            _dgvBiosInfo.Columns[1].FillWeight = 64;

            Panel warnCard = Theme.CreateCardPanel();
            warnCard.Dock = DockStyle.Fill;
            warnCard.Margin = new Padding(8, 0, 0, 0);
            TableLayoutPanel wGrid = new TableLayoutPanel();
            wGrid.Dock = DockStyle.Fill;
            wGrid.ColumnCount = 1;
            wGrid.RowCount = 2;
            wGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            wGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Label lblW = new Label();
            lblW.Text = L.T("التنبيهات والمخاطر المكتشفة للـ BIOS:", "BIOS Risk Analysis & Safety Warnings:");
            lblW.Font = Theme.FontSection;
            lblW.ForeColor = Theme.StatusWarn;
            lblW.Dock = DockStyle.Fill;
            lblW.TextAlign = AlignStart;
            _txtBiosWarnings = new TextBox();
            _txtBiosWarnings.Multiline = true;
            _txtBiosWarnings.ReadOnly = true;
            _txtBiosWarnings.ScrollBars = ScrollBars.Vertical;
            _txtBiosWarnings.Dock = DockStyle.Fill;
            _txtBiosWarnings.BackColor = Theme.BgElevated;
            _txtBiosWarnings.ForeColor = Theme.TextPrimary;
            _txtBiosWarnings.BorderStyle = BorderStyle.None;
            wGrid.Controls.Add(lblW, 0, 0);
            wGrid.Controls.Add(_txtBiosWarnings, 0, 1);
            warnCard.Controls.Add(wGrid);

            topSplit.Controls.Add(_dgvBiosInfo, 0, 0);
            topSplit.Controls.Add(warnCard, 1, 0);
            page.Controls.Add(topSplit, 0, 2);

            // USB Flash Prep
            Panel usbCard = Theme.CreateCardPanel();
            usbCard.Dock = DockStyle.Fill;
            usbCard.Margin = new Padding(0, 0, 0, 8);
            TableLayoutPanel usbGrid = new TableLayoutPanel();
            usbGrid.Dock = DockStyle.Fill;
            usbGrid.ColumnCount = 1;
            usbGrid.RowCount = 2;
            usbGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            usbGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Label lblUsbT = new Label();
            lblUsbT.Text = L.T("أداة تجهيز فلاشة الـ BIOS (فك ضغط ملف الـ BIOS مباشرة إلى جذر الفلاشة FAT32):",
                               "BIOS USB Flash Prep Tool (Extract BIOS file directly to FAT32 USB root):");
            lblUsbT.Font = Theme.FontBodyBold;
            lblUsbT.ForeColor = Theme.AccentCyan;
            lblUsbT.Dock = DockStyle.Fill;
            lblUsbT.TextAlign = AlignStart;

            FlowLayoutPanel usbRow = new FlowLayoutPanel();
            usbRow.Dock = DockStyle.Fill;
            usbRow.FlowDirection = FlowDir;

            Button btnBrowseBios = Theme.CreateActionButton(L.T("اختيار ملف BIOS", "Browse BIOS File"), Theme.BgElevated, 155, 32);
            btnBrowseBios.Click += delegate
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Filter = "BIOS Files (*.zip;*.cap;*.rom;*.bin;*.bio;*.f*)|*.zip;*.cap;*.rom;*.bin;*.bio;*.f*|All Files (*.*)|*.*";
                    if (ofd.ShowDialog() == DialogResult.OK) _txtBiosFile.Text = ofd.FileName;
                }
            };
            _txtBiosFile = new TextBox();
            _txtBiosFile.Width = 260;
            _txtBiosFile.BackColor = Theme.BgElevated;
            _txtBiosFile.ForeColor = Theme.TextPrimary;
            _txtBiosFile.ReadOnly = true;

            _cmbUsbDrives = new ComboBox();
            _cmbUsbDrives.Width = 210;
            _cmbUsbDrives.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbUsbDrives.BackColor = Theme.BgElevated;
            _cmbUsbDrives.ForeColor = Theme.TextPrimary;

            Button btnRefreshUsb = Theme.CreateActionButton(L.T("تحديث الفلاشات", "Refresh USB"), Theme.BgElevated, 115, 32);
            btnRefreshUsb.Click += delegate { PopulateUsbDrives(); };
            Button btnPrepUsb = Theme.CreateActionButton(L.T("تجهيز الفلاشة الآن", "Prepare USB"), Theme.StatusOk, 140, 32);
            btnPrepUsb.Click += delegate { RunPrepareBiosUsb(); };

            usbRow.Controls.Add(btnBrowseBios);
            usbRow.Controls.Add(_txtBiosFile);
            usbRow.Controls.Add(_cmbUsbDrives);
            usbRow.Controls.Add(btnRefreshUsb);
            usbRow.Controls.Add(btnPrepUsb);

            usbGrid.Controls.Add(lblUsbT, 0, 0);
            usbGrid.Controls.Add(usbRow, 0, 1);
            usbCard.Controls.Add(usbGrid);
            page.Controls.Add(usbCard, 0, 3);

            TableLayoutPanel botSplit = new TableLayoutPanel();
            botSplit.Dock = DockStyle.Fill;
            botSplit.ColumnCount = 2;
            botSplit.RowCount = 1;
            botSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            botSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

            Panel guideCard = Theme.CreateCardPanel();
            guideCard.Dock = DockStyle.Fill;
            TableLayoutPanel gGrid = new TableLayoutPanel();
            gGrid.Dock = DockStyle.Fill;
            gGrid.ColumnCount = 1;
            gGrid.RowCount = 2;
            gGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            gGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Label lblG = new Label();
            lblG.Text = L.T("خطوات التحديث الآمن المخصصة لهذه اللوحة:", "Board-Specific Safe Flash Guide:");
            lblG.Font = Theme.FontSection;
            lblG.ForeColor = Theme.StatusOk;
            lblG.Dock = DockStyle.Fill;
            lblG.TextAlign = AlignStart;
            _txtBiosGuide = new TextBox();
            _txtBiosGuide.Multiline = true;
            _txtBiosGuide.ReadOnly = true;
            _txtBiosGuide.ScrollBars = ScrollBars.Vertical;
            _txtBiosGuide.Dock = DockStyle.Fill;
            _txtBiosGuide.BackColor = Theme.BgElevated;
            _txtBiosGuide.ForeColor = Theme.TextPrimary;
            _txtBiosGuide.BorderStyle = BorderStyle.None;
            gGrid.Controls.Add(lblG, 0, 0);
            gGrid.Controls.Add(_txtBiosGuide, 0, 1);
            guideCard.Controls.Add(gGrid);

            _txtBiosLog = new TextBox();
            _txtBiosLog.Multiline = true;
            _txtBiosLog.ReadOnly = true;
            _txtBiosLog.ScrollBars = ScrollBars.Vertical;
            _txtBiosLog.Dock = DockStyle.Fill;
            _txtBiosLog.BackColor = Color.FromArgb(9, 13, 20);
            _txtBiosLog.ForeColor = Theme.TextPrimary;
            _txtBiosLog.Font = Theme.FontMono;
            _txtBiosLog.Margin = new Padding(8, 0, 0, 0);

            botSplit.Controls.Add(guideCard, 0, 0);
            botSplit.Controls.Add(_txtBiosLog, 1, 0);
            page.Controls.Add(botSplit, 0, 4);
            PopulateUsbDrives();
        }

        // =====================================================================
        // PAGE 7: BOOT & BSOD RESCUE
        // =====================================================================
        private void BuildBootRescuePage()
        {
            TableLayoutPanel page = CreateStructuredPage(
                L.T("إنقاذ البوت والشاشة الزرقاء (Boot & BSOD Rescue)", "Bootable Unbootable PC & BSOD Rescue"),
                L.T("فحص أسباب الشاشة الزرقاء أوفلاين من قرص الويندوز المتوقف، تعطيل التعريفات المسببة للكراش، وإصلاح ملفات الإقلاع UEFI/BCD",
                    "Offline Minidump & System.evtx BSOD analyzer, 3rd-party .sys driver disabler, and 1-click UEFI/BCD/DISM/SFC recovery"),
                4);
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 165));

            FlowLayoutPanel targetBar = new FlowLayoutPanel();
            targetBar.Dock = DockStyle.Fill;
            targetBar.FlowDirection = FlowDir;

            Label lblTgt = new Label();
            lblTgt.Text = L.T("قرص الويندوز المستهدف:", "Target Windows Drive:");
            lblTgt.Font = Theme.FontBodyBold;
            lblTgt.ForeColor = Theme.AccentCyan;
            lblTgt.AutoSize = true;
            lblTgt.Padding = new Padding(4, 8, 4, 0);

            _cmbOfflineTargets = new ComboBox();
            _cmbOfflineTargets.Width = 420;
            _cmbOfflineTargets.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbOfflineTargets.BackColor = Theme.BgElevated;
            _cmbOfflineTargets.ForeColor = Theme.TextPrimary;
            _cmbOfflineTargets.SelectedIndexChanged += delegate { ScanSelectedTargetBsodsAsync(); };

            Button btnRescanDrives = Theme.CreateActionButton(L.T("تحديث الأقراص", "Rescan Drives"), Theme.BgElevated, 120, 32);
            btnRescanDrives.Click += delegate { RefreshOfflineWindowsTargets(); };
            Button btnOpenCmd = Theme.CreateActionButton("CMD (Admin)", Theme.BgElevated, 115, 32);
            btnOpenCmd.Click += delegate { try { Process.Start("cmd.exe"); } catch { } };
            Button btnReboot = Theme.CreateActionButton(L.T("إعادة تشغيل", "Reboot PC"), Theme.StatusErr, 120, 32);
            btnReboot.Click += delegate
            {
                if (MessageBox.Show(L.T("إعادة تشغيل الجهاز الآن؟", "Reboot PC now?"), BrandAssets.BrandName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    try { Process.Start("wpeutil.exe", "reboot"); } catch { try { Process.Start("shutdown.exe", "/r /t 0"); } catch { } }
                }
            };

            targetBar.Controls.Add(lblTgt);
            targetBar.Controls.Add(_cmbOfflineTargets);
            targetBar.Controls.Add(btnRescanDrives);
            targetBar.Controls.Add(btnOpenCmd);
            targetBar.Controls.Add(btnReboot);
            page.Controls.Add(targetBar, 0, 1);

            FlowLayoutPanel repairActions = new FlowLayoutPanel();
            repairActions.Dock = DockStyle.Fill;
            repairActions.FlowDirection = FlowDir;

            Button btnFixBcd = Theme.CreateActionButton(L.T("إصلاح الإقلاع (UEFI/BCD)", "Repair Boot (UEFI/BCD)"), Theme.AccentCyan, 180, 34);
            btnFixBcd.Click += delegate { RunBootRepairActionAsync("BCD"); };
            Button btnRevertUpd = Theme.CreateActionButton(L.T("إلغاء تحديثات ويندوز المعلّقة", "Revert Bad Updates (DISM)"), Theme.AccentOrange, 200, 34);
            btnRevertUpd.Click += delegate { RunBootRepairActionAsync("REVERT"); };
            Button btnOffSfc = Theme.CreateActionButton(L.T("إصلاح النظام أوفلاين (SFC)", "Offline SFC Repair"), Theme.AccentTeal, 185, 34);
            btnOffSfc.Click += delegate { RunBootRepairActionAsync("SFC"); };
            Button btnChkdsk = Theme.CreateActionButton(L.T("إصلاح القرص (CHKDSK)", "Disk Repair (CHKDSK)"), Theme.AccentPurple, 165, 34);
            btnChkdsk.Click += delegate { RunBootRepairActionAsync("CHKDSK"); };
            Button btnSafeOn = Theme.CreateActionButton(L.T("تفعيل الوضع الآمن", "Enable Safe Mode"), Theme.StatusWarn, 135, 34);
            btnSafeOn.Click += delegate { RunBootRepairActionAsync("SAFE_ON"); };
            Button btnSafeOff = Theme.CreateActionButton(L.T("إلغاء الوضع الآمن", "Normal Boot"), Theme.StatusOk, 125, 34);
            btnSafeOff.Click += delegate { RunBootRepairActionAsync("SAFE_OFF"); };

            repairActions.Controls.Add(btnFixBcd);
            repairActions.Controls.Add(btnRevertUpd);
            repairActions.Controls.Add(btnOffSfc);
            repairActions.Controls.Add(btnChkdsk);
            repairActions.Controls.Add(btnSafeOn);
            repairActions.Controls.Add(btnSafeOff);
            page.Controls.Add(repairActions, 0, 2);

            TableLayoutPanel midSplit = new TableLayoutPanel();
            midSplit.Dock = DockStyle.Fill;
            midSplit.ColumnCount = 2;
            midSplit.RowCount = 1;
            midSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
            midSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));

            Panel drvPanel = Theme.CreateCardPanel();
            drvPanel.Dock = DockStyle.Fill;
            drvPanel.Margin = new Padding(0, 0, 8, 0);
            TableLayoutPanel dpGrid = new TableLayoutPanel();
            dpGrid.Dock = DockStyle.Fill;
            dpGrid.ColumnCount = 1;
            dpGrid.RowCount = 2;
            dpGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            dpGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Panel drvHdr = new Panel();
            drvHdr.Dock = DockStyle.Fill;
            Label lblDrvT = new Label();
            lblDrvT.Text = L.T("أحدث تعريفات الطرف الثالث (.sys):", "Recent 3rd-Party Drivers (.sys):");
            lblDrvT.Font = Theme.FontBodyBold;
            lblDrvT.ForeColor = Theme.StatusWarn;
            lblDrvT.Dock = DockStyle.Fill;
            lblDrvT.TextAlign = AlignStart;
            Button btnToggleSys = Theme.CreateActionButton(L.T("تعطيل / تفعيل", "Disable / Enable"), Theme.StatusErr, 125, 28);
            btnToggleSys.Dock = L.IsArabic ? DockStyle.Left : DockStyle.Right;
            btnToggleSys.Click += delegate { ToggleSelectedOfflineDriver(); };
            drvHdr.Controls.Add(lblDrvT);
            drvHdr.Controls.Add(btnToggleSys);

            _dgvOfflineDrivers = new DataGridView();
            _dgvOfflineDrivers.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvOfflineDrivers);
            ApplyGridAlignment(_dgvOfflineDrivers);
            _dgvOfflineDrivers.ReadOnly = true;
            _dgvOfflineDrivers.Columns.Add("odFile", L.T("الملف", "File"));
            _dgvOfflineDrivers.Columns.Add("odComp", L.T("الشركة", "Company"));
            _dgvOfflineDrivers.Columns.Add("odDate", L.T("التاريخ", "Date"));
            _dgvOfflineDrivers.Columns.Add("odSt", L.T("الحالة", "State"));
            _dgvOfflineDrivers.Columns[0].FillWeight = 32;
            _dgvOfflineDrivers.Columns[1].FillWeight = 30;
            _dgvOfflineDrivers.Columns[2].FillWeight = 22;
            _dgvOfflineDrivers.Columns[3].FillWeight = 16;
            dpGrid.Controls.Add(drvHdr, 0, 0);
            dpGrid.Controls.Add(_dgvOfflineDrivers, 0, 1);
            drvPanel.Controls.Add(dpGrid);

            Panel bsodPanel = Theme.CreateCardPanel();
            bsodPanel.Dock = DockStyle.Fill;
            TableLayoutPanel bpGrid = new TableLayoutPanel();
            bpGrid.Dock = DockStyle.Fill;
            bpGrid.ColumnCount = 1;
            bpGrid.RowCount = 2;
            bpGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            bpGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Label lblBsodT = new Label();
            lblBsodT.Text = L.T("سجل الشاشة الزرقاء (Minidump & Offline System.evtx):", "Offline BSOD Findings (Minidump & System.evtx):");
            lblBsodT.Font = Theme.FontBodyBold;
            lblBsodT.ForeColor = Theme.AccentCyan;
            lblBsodT.Dock = DockStyle.Fill;
            lblBsodT.TextAlign = AlignStart;

            _dgvBsods = new DataGridView();
            _dgvBsods.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvBsods);
            ApplyGridAlignment(_dgvBsods);
            _dgvBsods.ReadOnly = true;
            _dgvBsods.Columns.Add("bsTime", L.T("الوقت", "Time"));
            _dgvBsods.Columns.Add("bsCode", "Stop Code");
            _dgvBsods.Columns.Add("bsName", L.T("اسم الخطأ", "Error Name"));
            _dgvBsods.Columns.Add("bsDiag", L.T("التشخيص", "Diagnosis"));
            _dgvBsods.Columns[0].FillWeight = 16;
            _dgvBsods.Columns[1].FillWeight = 16;
            _dgvBsods.Columns[2].FillWeight = 24;
            _dgvBsods.Columns[3].FillWeight = 44;
            _dgvBsods.SelectionChanged += delegate { ShowSelectedBsodDetail(); };
            bpGrid.Controls.Add(lblBsodT, 0, 0);
            bpGrid.Controls.Add(_dgvBsods, 0, 1);
            bsodPanel.Controls.Add(bpGrid);

            midSplit.Controls.Add(drvPanel, 0, 0);
            midSplit.Controls.Add(bsodPanel, 1, 0);
            page.Controls.Add(midSplit, 0, 3);

            TableLayoutPanel botSplit = new TableLayoutPanel();
            botSplit.Dock = DockStyle.Fill;
            botSplit.ColumnCount = 2;
            botSplit.RowCount = 1;
            botSplit.Margin = new Padding(0, 8, 0, 0);
            botSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            botSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

            _txtBsodDetail = new TextBox();
            _txtBsodDetail.Multiline = true;
            _txtBsodDetail.ReadOnly = true;
            _txtBsodDetail.ScrollBars = ScrollBars.Vertical;
            _txtBsodDetail.Dock = DockStyle.Fill;
            _txtBsodDetail.BackColor = Theme.BgCard;
            _txtBsodDetail.ForeColor = Theme.TextPrimary;

            _txtBootRescueLog = new TextBox();
            _txtBootRescueLog.Multiline = true;
            _txtBootRescueLog.ReadOnly = true;
            _txtBootRescueLog.ScrollBars = ScrollBars.Vertical;
            _txtBootRescueLog.Dock = DockStyle.Fill;
            _txtBootRescueLog.BackColor = Color.FromArgb(9, 13, 20);
            _txtBootRescueLog.ForeColor = Theme.AccentCyan;
            _txtBootRescueLog.Font = Theme.FontMono;

            botSplit.Controls.Add(_txtBsodDetail, 0, 0);
            botSplit.Controls.Add(_txtBootRescueLog, 1, 0);
            page.Controls.Add(botSplit, 0, 4);
        }

        // =====================================================================
        // ASYNC DATA & ACTION HANDLERS
        // =====================================================================
        private void SetBusy(bool busy, string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action(delegate { SetBusy(busy, message); })); return; }
            _isBusy = busy;
            _globalProgress.Visible = busy;
            _lblGlobalStatus.Text = message;
        }

        private void RunFullScanAsync()
        {
            if (_isBusy) return;
            SetBusy(true, L.T("جاري الفحص الشامل للجهاز...", "Running full hardware, software, BIOS & error scan..."));
            Task.Run(delegate
            {
                FullScanResult result = new FullScanResult();
                result.Specs = _sysService.CollectSpecs();
                result.Runtimes = _runtimeService.ScanGamingRuntimes();
                result.Drivers = _driverService.ScanEssentialGamingDrivers();
                result.Bios = _biosService.InspectBios(result.Specs);
                result.Errors = _errorService.CollectAllDiagnosticErrors(14);
                result.HealthScore = CalculateHealthScore(result);
                _tempService.SetCachedHardwareNames(result.Specs, result.Drivers);

                BeginInvoke(new Action(delegate
                {
                    _lastScan = result;
                    BindDashboard();
                    BindRuntimesGrid();
                    BindDriversGrid();
                    BindBiosPanel();
                    BindErrorsGrid();
                    PopulateUsbDrives();
                    SetBusy(false, L.T(
                        string.Format("اكتمل الفحص الشامل ({0}) — جاهزية الألعاب: {1}%", DateTime.Now.ToString("HH:mm:ss"), result.HealthScore),
                        string.Format("Full scan completed ({0}) — Gaming Readiness: {1}%", DateTime.Now.ToString("HH:mm:ss"), result.HealthScore)));
                    RefreshTemperaturesAsync();
                }));
            });
        }

        private int CalculateHealthScore(FullScanResult r)
        {
            int score = 100;
            foreach (RuntimeItem rt in r.Runtimes) if (!rt.IsInstalled) score -= rt.IsCriticalForGaming ? 5 : 2;
            foreach (DriverItem d in r.Drivers)
            {
                if (d.Status == CheckStatus.Error) score -= 18;
                else if (d.Status == CheckStatus.Missing) score -= 10;
                else if (d.Status == CheckStatus.Warning) score -= 5;
            }
            if (r.Bios != null)
            {
                if (r.Bios.HasIntel1314GenRisk) score -= 15;
                else if (r.Bios.OverallStatus == CheckStatus.Warning) score -= 5;
            }
            if (r.Specs != null && r.Specs.SystemDriveFreeGB > 0 && r.Specs.SystemDriveFreeGB < 15) score -= 8;
            int criticalErrors = 0;
            foreach (DiagnosticErrorEntry e in r.Errors) if (e.Severity == "حرج") criticalErrors++;
            score -= Math.Min(20, criticalErrors * 4);
            return Math.Max(10, Math.Min(100, score));
        }

        private void BindDashboard()
        {
            if (_lastScan == null) return;
            int missingRuntimes = 0;
            foreach (RuntimeItem rt in _lastScan.Runtimes) if (!rt.IsInstalled && rt.IsCriticalForGaming) missingRuntimes++;
            int driverIssues = 0;
            foreach (DriverItem d in _lastScan.Drivers) if (d.Status == CheckStatus.Error || d.Status == CheckStatus.Missing || d.Status == CheckStatus.Warning) driverIssues++;

            _lblHeroScore.Text = _lastScan.HealthScore + "%";
            _lblHeroScore.ForeColor = _lastScan.HealthScore >= 85 ? Theme.StatusOk : (_lastScan.HealthScore >= 60 ? Theme.StatusWarn : Theme.StatusErr);
            _lblMissingRuntimesVal.Text = missingRuntimes.ToString();
            _lblMissingRuntimesVal.ForeColor = missingRuntimes == 0 ? Theme.StatusOk : Theme.StatusErr;
            _lblDriverIssuesVal.Text = driverIssues.ToString();
            _lblDriverIssuesVal.ForeColor = driverIssues == 0 ? Theme.StatusOk : Theme.StatusWarn;
            _lblErrorsCountVal.Text = _lastScan.Errors.Count.ToString();
            _lblErrorsCountVal.ForeColor = _lastScan.Errors.Count == 0 ? Theme.StatusOk : Theme.StatusErr;

            _dgvSpecs.Rows.Clear();
            SystemSpecs sp = _lastScan.Specs;
            if (sp != null)
            {
                AddSpecRow(L.T("نظام التشغيل (OS)", "Operating System"), string.Format("{0} (Build {1})", sp.OsName, sp.OsBuild),
                    sp.OsBuild > 0 && sp.OsBuild < 19044 ? L.T("تحذير: نسخة ويندوز قديمة", "Warning: Outdated Windows Build") : L.T("إصدار مناسب للألعاب", "Gaming Ready"),
                    sp.OsBuild > 0 && sp.OsBuild < 19044 ? Theme.StatusWarn : Theme.StatusOk);

                AddSpecRow(L.T("المعالج (CPU)", "Processor (CPU)"), string.Format("{0} ({1}C / {2}T)", sp.CpuName, sp.CpuCores, sp.CpuThreads),
                    (_lastScan.Bios != null && _lastScan.Bios.HasIntel1314GenRisk) ? L.T("تحذير: معالج الجيل 13/14 يحتاج تحديث BIOS!", "CRITICAL: Intel 13/14th Gen needs BIOS Microcode!") : L.T("سليم", "Healthy"),
                    (_lastScan.Bios != null && _lastScan.Bios.HasIntel1314GenRisk) ? Theme.StatusErr : Theme.StatusOk);

                AddSpecRow(L.T("اللوحة الأم والـ BIOS", "Motherboard & BIOS"),
                    string.Format("{0} {1} | BIOS: {2}", sp.MotherboardManufacturer, sp.MotherboardModel, _lastScan.Bios != null ? _lastScan.Bios.BiosVersion : "-"),
                    _lastScan.Bios != null && _lastScan.Bios.ReleaseDate.HasValue
                        ? string.Format("BIOS Date: {0} ({1}d)", _lastScan.Bios.ReleaseDate.Value.ToString("yyyy-MM-dd"), _lastScan.Bios.AgeDays) : "-",
                    _lastScan.Bios != null ? Theme.ColorForStatus(_lastScan.Bios.OverallStatus) : Theme.TextPrimary);

                string ramDetail = string.Format("{0} GB ({1} DIMMs)", sp.TotalRamGB, sp.RamModules.Count);
                if (sp.RamModules.Count > 0) ramDetail += string.Format(" — {0} @ {1} MHz", sp.RamModules[0].MemoryType, sp.RamModules[0].ConfiguredSpeedMHz);
                AddSpecRow(L.T("الرامات (RAM)", "Memory (RAM)"), ramDetail,
                    string.IsNullOrEmpty(sp.RamWarning) ? L.T("إعداد الرام سليم", "RAM Configuration OK") : sp.RamWarning,
                    string.IsNullOrEmpty(sp.RamWarning) ? Theme.StatusOk : Theme.StatusWarn);

                string gpuDesc = "-", gpuNote = ""; Color gpuCol = Theme.StatusWarn;
                foreach (DriverItem d in _lastScan.Drivers)
                {
                    if (d.Category != null && d.Category.Contains("GPU"))
                    {
                        gpuDesc = string.Format("{0} (v{1})", d.DeviceName, d.DriverVersion);
                        gpuNote = d.DiagnosisArabic;
                        gpuCol = Theme.ColorForStatus(d.Status);
                        if (d.DeviceName.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || d.DeviceName.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0) break;
                    }
                }
                AddSpecRow(L.T("كرت الشاشة (GPU)", "Graphics Card (GPU)"), gpuDesc, gpuNote, gpuCol);

                AddSpecRow(L.T("قرص النظام و Pagefile", "System Drive & Pagefile"),
                    string.Format("{0} GB Free / {1} GB | Pagefile: {2} MB", sp.SystemDriveFreeGB, sp.SystemDriveTotalGB, sp.PagefileTotalMB),
                    (sp.SystemDriveFreeGB < 15 || sp.PagefileTotalMB < 1024) ? L.T("تحذير: نقص المساحة يسبب كراش الألعاب!", "Warning: Low space / pagefile!") : L.T("سليم", "OK"),
                    (sp.SystemDriveFreeGB < 15 || sp.PagefileTotalMB < 1024) ? Theme.StatusErr : Theme.StatusOk);

                AddSpecRow(L.T("جاهزية الحماية (Anti-Cheat)", "Anti-Cheat Readiness"),
                    string.Format("UEFI: {0} | Secure Boot: {1} | TPM: {2}", sp.IsUefiMode ? "Yes" : "No", sp.SecureBootStatus, sp.TpmStatus),
                    (!sp.IsUefiMode || (sp.SecureBootStatus != null && sp.SecureBootStatus.Contains("معطل"))) ? L.T("مطلوب لألعاب Valorant و EA", "Required for Valorant / EA Anti-Cheat") : L.T("جاهز", "Ready"),
                    (!sp.IsUefiMode || (sp.SecureBootStatus != null && sp.SecureBootStatus.Contains("معطل"))) ? Theme.StatusWarn : Theme.StatusOk);
            }

            StringBuilder sb = new StringBuilder();
            if (missingRuntimes > 0) sb.AppendLine(L.T(string.Format("• يوجد {0} برامج/مكتبات ألعاب أساسية ناقصة — اضغط 'تثبيت برامج الألعاب الناقصة'.", missingRuntimes), string.Format("• {0} critical gaming runtimes are missing — click 'Install Missing Gaming Apps'.", missingRuntimes)));
            if (driverIssues > 0) sb.AppendLine(L.T(string.Format("• يوجد {0} ملاحظات في التعريفات — راجع تبويب 'التعريفات الأساسية'.", driverIssues), string.Format("• {0} driver issue(s) found — check 'Essential Gaming Drivers'.", driverIssues)));
            if (_lastScan.Bios != null && _lastScan.Bios.HasIntel1314GenRisk) sb.AppendLine(L.T("• تحذير عاجل: معالج Intel الجيل 13/14 على BIOS قديم — حدّث الـ BIOS فوراً!", "• URGENT: Intel 13th/14th Gen CPU on outdated BIOS — update BIOS microcode immediately!"));
            if (_lastScan.Errors.Count > 0) sb.AppendLine(L.T(string.Format("• تم رصد {0} خطأ/كراش خلال آخر 14 يوم — راجع تبويب 'الأخطاء وكراش الألعاب'.", _lastScan.Errors.Count), string.Format("• {0} crash/hardware error(s) detected in last 14 days — check 'Errors & Crash Analyzer'.", _lastScan.Errors.Count)));
            if (sb.Length == 0) sb.AppendLine(L.T("• ممتاز! جميع الفحوصات سليمة — يمكنك الآن تشغيل اختبار الأداء Benchmark للتأكد من الثبات تحت الضغط.", "• Excellent! All checks passed — run the CPU & GPU Benchmark to verify thermal stability under load."));
            _txtDashboardSummary.Text = sb.ToString();
        }

        private void AddSpecRow(string item, string val, string note, Color noteColor)
        {
            int idx = _dgvSpecs.Rows.Add(item, val, note);
            _dgvSpecs.Rows[idx].Cells[2].Style.ForeColor = noteColor;
        }

        private void RefreshTemperaturesAsync()
        {
            if (_tempPaused || _tempUpdating) return;
            _tempUpdating = true;
            Task.Run(delegate
            {
                HardwareTempSnapshot snap = _tempService.CaptureSnapshot();
                if (IsDisposed) return;
                BeginInvoke(new Action(delegate
                {
                    _lastTemps = snap;
                    _tempUpdating = false;
                    BindTemperatureUI(snap);
                }));
            });
        }

        private void BindTemperatureUI(HardwareTempSnapshot s)
        {
            if (s == null) return;
            _lblSensorEngineNote.Text = s.SensorEngineNote;
            _btnEnablePawnIo.Visible = !s.CpuTempC.HasValue;

            // Dashboard Quick Temp KPI
            if (_lblQuickTempVal != null)
            {
                string cStr = s.CpuTempC.HasValue ? string.Format("{0:0}°C", s.CpuTempC.Value) : "--";
                string gStr = s.GpuTempC.HasValue ? string.Format("{0:0}°C", s.GpuTempC.Value) : "--";
                _lblQuickTempVal.Text = string.Format("CPU {0} | GPU {1}", cStr, gStr);
                _lblQuickTempVal.Font = new Font("Segoe UI", 14.5f, FontStyle.Bold);
            }

            // 1. CPU Card (Dedicated!)
            _lblCpuTempBig.Text = s.CpuTempC.HasValue ? string.Format("{0:0.0} °C", s.CpuTempC.Value) : L.T("يتطلب PawnIO", "Needs PawnIO");
            _lblCpuTempBig.ForeColor = s.CpuTempC.HasValue ? Theme.ColorForTemp(s.CpuTempC, false) : Theme.StatusWarn;
            List<string> cpuL = new List<string>();
            if (!string.IsNullOrEmpty(s.CpuName)) cpuL.Add(s.CpuName);
            cpuL.Add(string.Format(L.T("حمل المعالج: {0}%", "CPU Load: {0}%"), s.CpuLoadPercent.HasValue ? s.CpuLoadPercent.Value.ToString("0") : "-"));
            if (!s.CpuTempC.HasValue) cpuL.Add(L.T("اضغط زر PawnIO بالأعلى", "Click PawnIO button above"));
            _lblCpuSub.Text = string.Join("\r\n", cpuL.ToArray());

            // 2. GPU Card
            _lblGpuTempBig.Text = s.GpuTempC.HasValue ? string.Format("{0:0.0} °C", s.GpuTempC.Value) : "-- °C";
            _lblGpuTempBig.ForeColor = Theme.ColorForTemp(s.GpuTempC, false);
            List<string> gpuL = new List<string>();
            if (!string.IsNullOrEmpty(s.GpuName)) gpuL.Add(s.GpuName);
            if (s.GpuHotspotC.HasValue) gpuL.Add("Hot Spot: " + s.GpuHotspotC.Value + "°C");
            gpuL.Add(string.Format("Load: {0}% | Fan: {1}% | {2}W",
                s.GpuLoadPercent.HasValue ? s.GpuLoadPercent.Value.ToString("0") : "-",
                s.GpuFanPercent.HasValue ? s.GpuFanPercent.Value.ToString("0") : "-",
                s.GpuPowerW.HasValue ? s.GpuPowerW.Value.ToString("0") : "-"));
            _lblGpuSub.Text = string.Join("\r\n", gpuL.ToArray());

            // 3. Motherboard Card
            _lblMoboTempBig.Text = s.MotherboardTempC.HasValue ? string.Format("{0:0.0} °C", s.MotherboardTempC.Value) : "-- °C";
            _lblMoboTempBig.ForeColor = Theme.ColorForTemp(s.MotherboardTempC, false);
            List<string> moboL = new List<string>();
            if (!string.IsNullOrEmpty(s.MotherboardName)) moboL.Add(s.MotherboardName);
            if (s.VrmTempC.HasValue) moboL.Add("VRM: " + s.VrmTempC.Value + "°C");
            if (s.ChipsetTempC.HasValue) moboL.Add("Chipset: " + s.ChipsetTempC.Value + "°C");
            if (!s.MotherboardTempC.HasValue) moboL.Add(L.T("اضغط PawnIO لقراءة SuperIO", "Enable PawnIO for SuperIO"));
            _lblMoboSub.Text = string.Join("\r\n", moboL.ToArray());

            // 4. RAM Card
            _lblRamTempBig.Text = s.RamTempC.HasValue ? string.Format("{0:0.0} °C", s.RamTempC.Value) : string.Format("{0:0}%", s.RamUsagePercent ?? 0);
            _lblRamTempBig.ForeColor = s.RamTempC.HasValue ? Theme.ColorForTemp(s.RamTempC, true) : Theme.StatusOk;
            List<string> ramL = new List<string>();
            if (!string.IsNullOrEmpty(s.RamSummary)) ramL.Add(s.RamSummary);
            ramL.Add(string.Format("{0} / {1} GB ({2}%)", s.RamUsedGB, s.RamTotalGB, s.RamUsagePercent ?? 0));
            if (!s.RamTempC.HasValue) ramL.Add(L.T("حساس DIMM متاح للرامات الداعمة", "DIMM temp on TSOD RAM"));
            _lblRamSub.Text = string.Join("\r\n", ramL.ToArray());

            // 5. Storage Card
            _lblDiskTempBig.Text = s.MaxStorageTempC.HasValue ? string.Format("{0:0.0} °C", s.MaxStorageTempC.Value) : "-- °C";
            _lblDiskTempBig.ForeColor = Theme.ColorForTemp(s.MaxStorageTempC, false);
            _lblDiskSub.Text = !string.IsNullOrEmpty(s.HottestDriveName)
                ? s.HottestDriveName
                : L.T("أقراص NVMe / SSD", "NVMe / SSD SMART Temp");

            _tempChart.AddSample(s.GpuTempC, s.CpuTempC, s.MotherboardTempC, s.RamTempC);
            _txtThermalAlerts.Text = string.Join("\r\n\r\n", s.ThermalAlertsArabic.ToArray());

            _dgvSensors.Rows.Clear();
            foreach (SensorReading r in s.AllReadings)
            {
                int rowIdx = _dgvSensors.Rows.Add(r.Component, r.HardwareName, r.SensorName, r.SensorType, string.Format("{0} {1}", r.Value, r.Unit), r.Source);
                if (r.SensorType == "Temperature")
                {
                    _dgvSensors.Rows[rowIdx].Cells[4].Style.ForeColor = Theme.ColorForStatus(r.Status);
                    _dgvSensors.Rows[rowIdx].Cells[4].Style.Font = Theme.FontBodyBold;
                }
            }
        }

        private void EnablePawnIoSensorsAsync()
        {
            if (_isBusy) return;
            SetBusy(true, L.T("جاري تثبيت تعريف مستشعرات المعالج واللوحة الرسمي (PawnIO)...", "Installing signed PawnIO CPU/Motherboard sensor driver..."));
            Task.Run(delegate
            {
                StringBuilder log = new StringBuilder();
                bool ok = _tempService.InstallSignedSensorDriverAndEnable(delegate(string msg)
                {
                    log.AppendLine(msg);
                    BeginInvoke(new Action(delegate { _lblGlobalStatus.Text = msg; }));
                });
                BeginInvoke(new Action(delegate
                {
                    SetBusy(false, ok ? L.T("تم تفعيل مستشعرات المعالج واللوحة بنجاح!", "CPU & Motherboard sensors enabled!") : L.T("تعذر التفعيل التلقائي.", "Automatic setup failed."));
                    MessageBox.Show(ok
                        ? L.T("تم تثبيت تعريف PawnIO الرسمي وتفعيل قراءة حرارة المعالج (CPU) واللوحة الأم والرام بنجاح!", "Signed PawnIO sensor driver installed! Real CPU, Motherboard & RAM temperatures are now active.")
                        : L.T("تعذر التثبيت تلقائياً:\r\n", "Setup log:\r\n") + log.ToString(),
                        BrandAssets.BrandName, MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    RefreshTemperaturesAsync();
                }));
            });
        }

        private void BindErrorsGrid()
        {
            if (_lastScan == null) return;
            int cGame = 0, cGpu = 0, cRamMobo = 0, cBsod = 0;
            foreach (DiagnosticErrorEntry e in _lastScan.Errors)
            {
                if (e.Category.Contains("كراش")) cGame++;
                else if (e.Category.Contains("GPU") || e.Category.Contains("الشاشة")) cGpu++;
                else if (e.Category.Contains("الرام") || e.Category.Contains("WHEA")) cRamMobo++;
                else if (e.Category.Contains("الزرقاء") || e.Category.Contains("الطاقة")) cBsod++;
            }
            _lblErrGameVal.Text = cGame.ToString();
            _lblErrGpuVal.Text = cGpu.ToString();
            _lblErrRamMoboVal.Text = cRamMobo.ToString();
            _lblErrBsodVal.Text = cBsod.ToString();

            _dgvErrors.Rows.Clear();
            foreach (DiagnosticErrorEntry e in _lastScan.Errors)
            {
                if (!MatchesErrorFilter(e, _activeErrorFilter)) continue;
                int idx = _dgvErrors.Rows.Add(e.Timestamp.ToString("MM-dd HH:mm"), e.Category, e.Severity, e.ComponentOrApp, e.FaultModuleOrCode, e.DiagnosisArabic);
                _dgvErrors.Rows[idx].Tag = e;
                _dgvErrors.Rows[idx].Cells[2].Style.ForeColor = e.Severity == "حرج" ? Theme.StatusErr : Theme.StatusWarn;
                _dgvErrors.Rows[idx].Cells[2].Style.Font = Theme.FontBodyBold;
            }
            if (_dgvErrors.Rows.Count > 0) { _dgvErrors.Rows[0].Selected = true; ShowSelectedErrorDetails(); }
            else _txtErrorDetail.Text = L.T("لا توجد أخطاء مطابقة خلال آخر 14 يوم.", "No matching errors found in the last 14 days.");
        }

        private static bool MatchesErrorFilter(DiagnosticErrorEntry e, string key)
        {
            if (key == "ALL") return true;
            if (key == "GAME") return e.Category.Contains("كراش");
            if (key == "GPU") return e.Category.Contains("GPU") || e.Category.Contains("كرت الشاشة");
            if (key == "RAM_MOBO") return e.Category.Contains("الرام") || e.Category.Contains("اللوحة") || e.Category.Contains("WHEA");
            if (key == "BSOD") return e.Category.Contains("الزرقاء") || e.Category.Contains("الطاقة");
            if (key == "DEV") return e.Category.Contains("التخزين") || e.Category.Contains("مدير الأجهزة");
            return true;
        }

        private void ShowSelectedErrorDetails()
        {
            if (_dgvErrors.SelectedRows.Count == 0) return;
            DiagnosticErrorEntry e = _dgvErrors.SelectedRows[0].Tag as DiagnosticErrorEntry;
            if (e == null) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("{0}  |  {1}  |  {2}\r\n", e.ComponentOrApp, e.Category, e.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendFormat("Code/Module: {0} (Event {1} - {2})\r\n", e.FaultModuleOrCode, e.EventId, e.Source);
            sb.AppendLine("----------------------------------------------------------------");
            sb.AppendLine(L.T("التشخيص: ", "Diagnosis: ") + e.DiagnosisArabic);
            sb.AppendLine(L.T("الحل المقترح: ", "Recommended Fix: ") + e.RecommendedFixArabic);
            _txtErrorDetail.Text = sb.ToString();
        }

        private void RefreshErrorsOnlyAsync()
        {
            if (_isBusy) return;
            SetBusy(true, L.T("جاري تحديث سجل الأخطاء...", "Rescanning error logs..."));
            Task.Run(delegate
            {
                List<DiagnosticErrorEntry> errs = _errorService.CollectAllDiagnosticErrors(14);
                BeginInvoke(new Action(delegate
                {
                    if (_lastScan == null) _lastScan = new FullScanResult();
                    _lastScan.Errors = errs;
                    BindErrorsGrid();
                    SetBusy(false, string.Format("Errors updated ({0}).", errs.Count));
                }));
            });
        }

        private void RunRepairCommandAsync(string exe, string args, string label)
        {
            if (_isBusy) return;
            SetBusy(true, "Running " + label + "...");
            _txtRepairLog.Clear();
            AppendLog(_txtRepairLog, "=== " + label + " ===");
            Task.Run(delegate
            {
                int code = PackageInstallerService.RunProcess(exe, args, delegate(string line) { AppendLog(_txtRepairLog, line); }, 900000);
                AppendLog(_txtRepairLog, "=== Finished (ExitCode=" + code + ") ===");
                SetBusy(false, label + " finished.");
            });
        }

        private void ClearDirectXShaderCache()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string[] dirs = new string[] { Path.Combine(local, "D3DSCache"), Path.Combine(local, "NVIDIA", "DXCache"), Path.Combine(local, "NVIDIA", "GLCache"), Path.Combine(local, "AMD", "DxCache") };
                int deleted = 0;
                foreach (string d in dirs)
                {
                    if (!Directory.Exists(d)) continue;
                    foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories)) { try { File.Delete(f); deleted++; } catch { } }
                }
                AppendLog(_txtRepairLog, string.Format("Cleared {0} GPU/DirectX shader cache files.", deleted));
                MessageBox.Show(L.T(string.Format("تم تنظيف {0} ملف كاش Shader بنجاح!", deleted), string.Format("Cleared {0} shader cache files!", deleted)), BrandAssets.BrandName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { AppendLog(_txtRepairLog, ex.Message); }
        }

        private void BindRuntimesGrid()
        {
            if (_lastScan == null) return;
            _dgvRuntimes.Rows.Clear();
            foreach (RuntimeItem r in _lastScan.Runtimes)
            {
                bool shouldCheck = !r.IsInstalled && r.IsCriticalForGaming;
                int idx = _dgvRuntimes.Rows.Add(shouldCheck, r.Name, r.Category, r.IsInstalled ? L.T("مثبت ✓", "Installed ✓") : L.T("ناقص ✗", "Missing ✗"), r.InstalledVersion, r.PurposeArabic);
                _dgvRuntimes.Rows[idx].Tag = r;
                _dgvRuntimes.Rows[idx].Cells[3].Style.ForeColor = Theme.ColorForStatus(r.Status);
                _dgvRuntimes.Rows[idx].Cells[3].Style.Font = Theme.FontBodyBold;
            }
        }

        private void InstallMissingRuntimesAsync()
        {
            if (_isBusy || _lastScan == null) return;
            List<RuntimeItem> queue = new List<RuntimeItem>();
            foreach (RuntimeItem r in _lastScan.Runtimes) if (!r.IsInstalled && r.IsCriticalForGaming) queue.Add(r);
            if (queue.Count == 0) { MessageBox.Show(L.T("جميع برامج الألعاب الضرورية مثبتة بالفعل!", "All critical gaming runtimes are already installed!"), BrandAssets.BrandName, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            ExecuteRuntimeQueueAsync(queue);
        }

        private void InstallSelectedRuntimesAsync()
        {
            if (_isBusy || _lastScan == null) return;
            List<RuntimeItem> queue = new List<RuntimeItem>();
            foreach (DataGridViewRow row in _dgvRuntimes.Rows)
            {
                bool sel = row.Cells[0].Value != null && Convert.ToBoolean(row.Cells[0].Value);
                RuntimeItem r = row.Tag as RuntimeItem;
                if (sel && r != null) queue.Add(r);
            }
            if (queue.Count == 0) return;
            ExecuteRuntimeQueueAsync(queue);
        }

        private void ExecuteRuntimeQueueAsync(List<RuntimeItem> queue)
        {
            SetBusy(true, string.Format("Installing {0} gaming runtimes...", queue.Count));
            _txtRuntimeLog.Clear();
            _pbRuntime.Maximum = queue.Count;
            _pbRuntime.Value = 0;
            Task.Run(delegate
            {
                int okCount = 0;
                for (int i = 0; i < queue.Count; i++)
                {
                    int step = i + 1;
                    RuntimeItem item = queue[i];
                    BeginInvoke(new Action(delegate { _lblGlobalStatus.Text = string.Format("({0}/{1}) {2}", step, queue.Count, item.Name); }));
                    if (_installerService.InstallRuntime(item, delegate(string msg) { AppendLog(_txtRuntimeLog, msg); })) okCount++;
                    BeginInvoke(new Action(delegate { _pbRuntime.Value = step; }));
                }
                List<RuntimeItem> updated = _runtimeService.ScanGamingRuntimes();
                BeginInvoke(new Action(delegate
                {
                    if (_lastScan != null) { _lastScan.Runtimes = updated; _lastScan.HealthScore = CalculateHealthScore(_lastScan); BindDashboard(); BindRuntimesGrid(); }
                    SetBusy(false, string.Format("Installed {0}/{1} runtimes.", okCount, queue.Count));
                }));
            });
        }

        private void DownloadOfflineUsbPackAsync()
        {
            if (_isBusy || _lastScan == null) return;
            SetBusy(true, L.T("جاري تحميل حزمة الأوفلاين للفلاشة...", "Downloading Offline USB Pack..."));
            _txtRuntimeLog.Clear();
            Task.Run(delegate
            {
                int count = _installerService.DownloadOfflinePack(_lastScan.Runtimes,
                    delegate(string msg) { AppendLog(_txtRuntimeLog, msg); },
                    delegate(int cur, int tot) { BeginInvoke(new Action(delegate { _pbRuntime.Maximum = tot; _pbRuntime.Value = Math.Min(cur, tot); })); });
                BeginInvoke(new Action(delegate { SetBusy(false, string.Format("Offline USB Pack ready ({0} files).", count)); }));
            });
        }

        private void BindDriversGrid()
        {
            if (_lastScan == null) return;
            _dgvDrivers.Rows.Clear();
            foreach (DriverItem d in _lastScan.Drivers)
            {
                string dtStr = d.DriverDate.HasValue ? d.DriverDate.Value.ToString("yyyy-MM-dd") : "-";
                string stStr = d.Status == CheckStatus.Ok ? L.T("سليم ✓", "OK ✓") : (d.Status == CheckStatus.Warning ? L.T("تحديث مقترح", "Update") : (d.Status == CheckStatus.Info ? L.T("ملاحظة", "Info") : L.T("خطأ ✗", "Error ✗")));
                int idx = _dgvDrivers.Rows.Add(d.Category, d.DeviceName, d.DriverVersion, dtStr, stStr, d.DiagnosisArabic);
                _dgvDrivers.Rows[idx].Tag = d;
                _dgvDrivers.Rows[idx].Cells[4].Style.ForeColor = Theme.ColorForStatus(d.Status);
                _dgvDrivers.Rows[idx].Cells[4].Style.Font = Theme.FontBodyBold;
            }
        }

        private void OpenDetectedDriverUrl(string categoryKeyword)
        {
            if (_lastScan == null) return;
            foreach (DriverItem d in _lastScan.Drivers)
            {
                if (d.Category != null && d.Category.Contains(categoryKeyword) && !string.IsNullOrEmpty(d.OfficialDownloadUrl))
                {
                    OpenUrl(d.OfficialDownloadUrl);
                    return;
                }
            }
        }

        private void SearchWindowsUpdateDriversAsync(bool firmwareOnly)
        {
            if (_isBusy) return;
            TextBox targetLog = firmwareOnly ? _txtBiosLog : _txtDriverLog;
            targetLog.Clear();
            SetBusy(true, "Searching Windows Update...");
            Task.Run(delegate
            {
                List<WindowsUpdateDriverItem> list = _driverService.SearchWindowsUpdateDrivers(firmwareOnly, delegate(string m) { AppendLog(targetLog, m); });
                foreach (WindowsUpdateDriverItem u in list) AppendLog(targetLog, string.Format("  • [{0}] {1} ({2} MB)", u.DriverClass, u.Title, u.SizeMB));
                SetBusy(false, string.Format("Windows Update search done ({0} items).", list.Count));
            });
        }

        private void InstallWindowsUpdateDriversAsync(bool firmwareOnly)
        {
            if (_isBusy) return;
            TextBox targetLog = firmwareOnly ? _txtBiosLog : _txtDriverLog;
            targetLog.Clear();
            SetBusy(true, "Installing via Windows Update...");
            Task.Run(delegate
            {
                bool ok = _driverService.InstallWindowsUpdateDrivers(firmwareOnly, delegate(string m) { AppendLog(targetLog, m); });
                BeginInvoke(new Action(delegate { SetBusy(false, ok ? "Windows Update complete." : "Windows Update finished with issues."); if (!firmwareOnly) RunFullScanAsync(); }));
            });
        }

        private void BindBiosPanel()
        {
            if (_lastScan == null || _lastScan.Bios == null) return;
            BiosInfo b = _lastScan.Bios;
            _dgvBiosInfo.Rows.Clear();
            _dgvBiosInfo.Rows.Add(L.T("الشركة المصنعة", "Manufacturer"), b.Manufacturer);
            _dgvBiosInfo.Rows.Add(L.T("موديل اللوحة الأم", "Motherboard Model"), b.MotherboardModel);
            _dgvBiosInfo.Rows.Add(L.T("إصدار اللوحة", "Revision"), b.MotherboardVersion);
            _dgvBiosInfo.Rows.Add(L.T("إصدار الـ BIOS", "BIOS Version"), b.BiosVersion);
            _dgvBiosInfo.Rows.Add(L.T("تاريخ الإصدار", "Release Date"), b.ReleaseDate.HasValue ? string.Format("{0} ({1} days)", b.ReleaseDate.Value.ToString("yyyy-MM-dd"), b.AgeDays) : "-");
            _dgvBiosInfo.Rows.Add(L.T("وضع الإقلاع", "Boot Mode"), b.IsUefi ? "UEFI" : "Legacy BIOS");
            _dgvBiosInfo.Rows.Add("Secure Boot", b.SecureBootState);
            _dgvBiosInfo.Rows.Add("TPM 2.0", b.TpmState);
            int blRow = _dgvBiosInfo.Rows.Add("BitLocker", b.BitLockerDetails);
            _dgvBiosInfo.Rows[blRow].Cells[1].Style.ForeColor = b.IsBitLockerEnabled ? Theme.StatusErr : Theme.StatusOk;

            _txtBiosWarnings.Text = string.Join("\r\n\r\n", b.WarningsArabic.ToArray());
            _txtBiosGuide.Text = string.Format("{0}\r\n{1}\r\n\r\n{2}", b.FlashToolName, b.FlashKeyHint, b.FlashStepsArabic);
        }

        private void PopulateUsbDrives()
        {
            if (_cmbUsbDrives == null) return;
            _cmbUsbDrives.Items.Clear();
            List<DriveInfo> drives = _biosService.GetRemovableUsbDrives();
            foreach (DriveInfo d in drives)
            {
                double gb = Math.Round(d.TotalSize / (1024.0 * 1024.0 * 1024.0), 1);
                _cmbUsbDrives.Items.Add(string.Format("{0} ({1} - {2} GB - {3})", d.RootDirectory.FullName, string.IsNullOrEmpty(d.VolumeLabel) ? "USB" : d.VolumeLabel, gb, d.DriveFormat));
            }
            if (_cmbUsbDrives.Items.Count > 0) _cmbUsbDrives.SelectedIndex = 0;
            else _cmbUsbDrives.Items.Add(L.T("لا توجد فلاشة USB", "No USB Drive Detected"));
            if (_cmbUsbDrives.SelectedIndex < 0) _cmbUsbDrives.SelectedIndex = 0;
        }

        private void RunPrepareBiosUsb()
        {
            if (string.IsNullOrEmpty(_txtBiosFile.Text)) return;
            string sel = _cmbUsbDrives.SelectedItem as string;
            if (string.IsNullOrEmpty(sel) || sel.Length < 3 || sel[1] != ':') return;
            string msg = _biosService.PrepareBiosUsb(_txtBiosFile.Text, sel.Substring(0, 3));
            AppendLog(_txtBiosLog, msg);
            MessageBox.Show(msg, BrandAssets.BrandName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void RefreshOfflineWindowsTargets()
        {
            if (_cmbOfflineTargets == null) return;
            _cmbOfflineTargets.Items.Clear();
            foreach (OfflineWindowsTarget t in _bootService.DetectWindowsTargets()) _cmbOfflineTargets.Items.Add(t);
            if (_cmbOfflineTargets.Items.Count > 0) _cmbOfflineTargets.SelectedIndex = 0;
        }

        private void ScanSelectedTargetBsodsAsync()
        {
            OfflineWindowsTarget t = _cmbOfflineTargets.SelectedItem as OfflineWindowsTarget;
            if (t == null) return;
            Task.Run(delegate
            {
                List<BsodFinding> bsods = _bootService.AnalyzeTargetBsods(t.DriveRoot);
                List<OfflineDriverFile> drivers = _bootService.ListRecentThirdPartyDrivers(t.DriveRoot);
                BeginInvoke(new Action(delegate
                {
                    _dgvBsods.Rows.Clear();
                    foreach (BsodFinding b in bsods)
                    {
                        int idx = _dgvBsods.Rows.Add(b.Timestamp.ToString("MM-dd HH:mm"), b.StopCode, b.StopName, b.DiagnosisArabic);
                        _dgvBsods.Rows[idx].Tag = b;
                        _dgvBsods.Rows[idx].Cells[1].Style.ForeColor = Theme.StatusErr;
                    }
                    if (_dgvBsods.Rows.Count > 0) { _dgvBsods.Rows[0].Selected = true; ShowSelectedBsodDetail(); }
                    else _txtBsodDetail.Text = L.T("لا توجد ملفات شاشة زرقاء (BSOD) على القرص " + t.DriveRoot, "No BSOD minidumps or crash events found on " + t.DriveRoot);

                    _dgvOfflineDrivers.Rows.Clear();
                    foreach (OfflineDriverFile d in drivers)
                    {
                        int idx = _dgvOfflineDrivers.Rows.Add(d.FileName, d.Company, d.LastModified.ToString("yyyy-MM-dd"), d.IsDisabled ? L.T("معطّل", "Disabled") : L.T("نشط", "Active"));
                        _dgvOfflineDrivers.Rows[idx].Tag = d;
                        _dgvOfflineDrivers.Rows[idx].Cells[3].Style.ForeColor = d.IsDisabled ? Theme.StatusWarn : Theme.StatusOk;
                    }
                }));
            });
        }

        private void ShowSelectedBsodDetail()
        {
            if (_dgvBsods.SelectedRows.Count == 0) return;
            BsodFinding b = _dgvBsods.SelectedRows[0].Tag as BsodFinding;
            if (b == null) return;
            _txtBsodDetail.Text = string.Format("Stop Code: {0} ({1}) | {2}\r\n{3}\r\n\r\n{4}\r\n{5}",
                b.StopCode, b.StopName, b.Timestamp.ToString("yyyy-MM-dd HH:mm"), b.FileOrEvent, b.DiagnosisArabic, b.FixStepsArabic);
        }

        private void ToggleSelectedOfflineDriver()
        {
            if (_dgvOfflineDrivers.SelectedRows.Count == 0) return;
            OfflineDriverFile d = _dgvOfflineDrivers.SelectedRows[0].Tag as OfflineDriverFile;
            if (d == null) return;
            if (MessageBox.Show("Toggle driver " + d.FileName + "?", BrandAssets.BrandName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            AppendLog(_txtBootRescueLog, _bootService.ToggleDriverDisabled(d));
            ScanSelectedTargetBsodsAsync();
        }

        private void RunBootRepairActionAsync(string mode)
        {
            if (_isBusy) return;
            OfflineWindowsTarget t = _cmbOfflineTargets.SelectedItem as OfflineWindowsTarget;
            if (t == null && mode != "SAFE_ON" && mode != "SAFE_OFF") return;
            SetBusy(true, "Running Boot Rescue action: " + mode + "...");
            _txtBootRescueLog.Clear();
            Task.Run(delegate
            {
                Action<string> log = delegate(string line) { AppendLog(_txtBootRescueLog, line); };
                if (mode == "BCD") _bootService.RepairBootloader(t.DriveRoot, log);
                else if (mode == "REVERT") _bootService.RevertPendingUpdates(t.DriveRoot, log);
                else if (mode == "SFC") _bootService.RepairOfflineSfc(t.DriveRoot, log);
                else if (mode == "CHKDSK") _bootService.RunChkdsk(t.DriveRoot, log);
                else if (mode == "SAFE_ON") _bootService.SetSafeMode(true, log);
                else if (mode == "SAFE_OFF") _bootService.SetSafeMode(false, log);
                SetBusy(false, "Boot Rescue action completed.");
            });
        }

        private void ExportReport()
        {
            if (_lastScan == null) return;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "ULTRA PC GAMERS — Export Customer HTML Report";
                sfd.Filter = "HTML Report (*.html)|*.html";
                sfd.InitialDirectory = _reportService.DefaultReportsFolder;
                sfd.FileName = string.Format("UltraPCGamers_Report_{0}.html", DateTime.Now.ToString("yyyyMMdd_HHmm"));
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try { Process.Start(_reportService.ExportHtmlReport(_lastScan, _lastTemps, sfd.FileName)); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                }
            }
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(url); } catch { }
        }

        private void AppendLog(TextBox box, string line)
        {
            if (box == null || box.IsDisposed) return;
            if (box.InvokeRequired) { box.BeginInvoke(new Action(delegate { AppendLog(box, line); })); return; }
            box.AppendText(string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), line));
        }
    }
}
