using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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
        private readonly bool _isBootMode = BootRescueService.IsRunningInWinPE();

        // State
        private FullScanResult _lastScan;
        private HardwareTempSnapshot _lastTemps;
        private bool _isBusy;
        private bool _tempPaused;
        private bool _tempUpdating;
        private string _activeErrorFilter = "ALL";
        private Timer _tempTimer;

        // Layout
        private Panel _sidebar;
        private Panel _contentHost;
        private readonly List<Button> _navButtons = new List<Button>();
        private readonly List<Panel> _pages = new List<Panel>();
        private Label _lblGlobalStatus;
        private ProgressBar _globalProgress;

        // Dashboard Controls
        private Label _lblScoreVal;
        private Label _lblMissingRuntimesVal;
        private Label _lblDriverIssuesVal;
        private Label _lblErrorsCountVal;
        private DataGridView _dgvSpecs;
        private TextBox _txtDashboardSummary;

        // Temperature & Sensors Controls
        private Label _lblGpuTempBig, _lblGpuSub;
        private Label _lblMoboTempBig, _lblMoboSub;
        private Label _lblRamTempBig, _lblRamSub;
        private Label _lblCpuTempBig, _lblCpuSub;
        private Label _lblSensorEngineNote;
        private TextBox _txtThermalAlerts;
        private LiveTempChart _tempChart;
        private DataGridView _dgvSensors;
        private Button _btnToggleTempPause;
        private Button _btnEnableAdvancedSensors;

        // Errors & Crash Diagnostics Controls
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

        // Boot & BSOD Rescue Controls
        private ComboBox _cmbOfflineTargets;
        private DataGridView _dgvBsods;
        private DataGridView _dgvOfflineDrivers;
        private TextBox _txtBootRescueLog;
        private TextBox _txtBsodDetail;

        public MainForm()
        {
            Text = _isBootMode
                ? "ULTRA PC GAMERS — وضع الإنقاذ من البوت والشاشة الزرقاء (WinPE Boot Mode)"
                : "ULTRA PC GAMERS — منظومة الفحص والصيانة والإنقاذ (Portable Edition)";
            Size = new Size(1360, 860);
            MinimumSize = new Size(1120, 720);
            StartPosition = FormStartPosition.CenterScreen;
            if (_isBootMode) WindowState = FormWindowState.Maximized;
            BackColor = Theme.BgCanvas;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = false; // Manual clean RTL layout for full control over docking
            Icon appIcon = BrandAssets.GetAppIcon();
            if (appIcon != null) Icon = appIcon;

            BuildShell();
            BuildDashboardPage();
            BuildTemperaturePage();
            BuildErrorsPage();
            BuildRuntimesPage();
            BuildDriversPage();
            BuildBiosPage();
            BuildBootRescuePage();

            ShowPage(_isBootMode ? 6 : 0);

            _tempTimer = new Timer();
            _tempTimer.Interval = 2500;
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
                _tempService.Dispose();
            };
        }

        private void BuildShell()
        {
            // Bottom status bar
            Panel statusBar = new Panel();
            statusBar.Dock = DockStyle.Bottom;
            statusBar.Height = 32;
            statusBar.BackColor = Theme.BgSidebar;
            statusBar.Padding = new Padding(12, 4, 12, 4);

            _globalProgress = new ProgressBar();
            _globalProgress.Dock = DockStyle.Left;
            _globalProgress.Width = 220;
            _globalProgress.Style = ProgressBarStyle.Marquee;
            _globalProgress.Visible = false;

            _lblGlobalStatus = new Label();
            _lblGlobalStatus.Dock = DockStyle.Fill;
            _lblGlobalStatus.TextAlign = ContentAlignment.MiddleRight;
            _lblGlobalStatus.ForeColor = Theme.TextMuted;
            _lblGlobalStatus.Text = "جاهز — اضغط فحص شامل لبدء التشخيص";

            statusBar.Controls.Add(_lblGlobalStatus);
            statusBar.Controls.Add(_globalProgress);

            // Right Sidebar (Arabic RTL navigation on the right)
            _sidebar = new Panel();
            _sidebar.Dock = DockStyle.Right;
            _sidebar.Width = 245;
            _sidebar.BackColor = Theme.BgSidebar;
            _sidebar.Padding = new Padding(12);
            _sidebar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.BorderColor, 1))
                {
                    e.Graphics.DrawLine(p, 0, 0, 0, _sidebar.Height);
                }
            };

            // Brand header with embedded ULTRA PC GAMERS circular logo
            Panel brand = new Panel();
            brand.Dock = DockStyle.Top;
            brand.Height = 166;

            PictureBox picLogo = new PictureBox();
            picLogo.Image = BrandAssets.GetLogoMark();
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            picLogo.Dock = DockStyle.Top;
            picLogo.Height = 76;
            picLogo.BackColor = Color.Transparent;

            Label lblLogo = new Label();
            lblLogo.Text = BrandAssets.BrandName;
            lblLogo.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            lblLogo.ForeColor = Theme.AccentCyan;
            lblLogo.Dock = DockStyle.Top;
            lblLogo.Height = 26;
            lblLogo.TextAlign = ContentAlignment.MiddleCenter;

            Label lblSub = new Label();
            lblSub.Text = BrandAssets.BrandWebsite;
            lblSub.Font = Theme.FontSmall;
            lblSub.ForeColor = Theme.TextMuted;
            lblSub.Dock = DockStyle.Top;
            lblSub.Height = 18;
            lblSub.TextAlign = ContentAlignment.MiddleCenter;

            Label lblMode = new Label();
            lblMode.Text = _isBootMode ? "● وضع البوت والإنقاذ (WinPE)" : "● نسخة محمولة (Portable)";
            lblMode.Font = Theme.FontSmall;
            lblMode.ForeColor = _isBootMode ? Theme.StatusWarn : Theme.AccentIce;
            lblMode.Dock = DockStyle.Top;
            lblMode.Height = 20;
            lblMode.TextAlign = ContentAlignment.MiddleCenter;

            Label lblAdmin = new Label();
            bool isAdm = SystemInfoService.IsRunningAsAdministrator();
            lblAdmin.Text = isAdm ? "● صلاحية المسؤول: مفعّلة" : "▲ تنبيه: شغّل كمسؤول (Admin)";
            lblAdmin.Font = Theme.FontSmall;
            lblAdmin.ForeColor = isAdm ? Theme.StatusOk : Theme.StatusWarn;
            lblAdmin.Dock = DockStyle.Top;
            lblAdmin.Height = 20;
            lblAdmin.TextAlign = ContentAlignment.MiddleCenter;

            brand.Controls.Add(lblAdmin);
            brand.Controls.Add(lblMode);
            brand.Controls.Add(lblSub);
            brand.Controls.Add(lblLogo);
            brand.Controls.Add(picLogo);

            // Nav container
            FlowLayoutPanel navStack = new FlowLayoutPanel();
            navStack.Dock = DockStyle.Fill;
            navStack.FlowDirection = FlowDirection.TopDown;
            navStack.WrapContents = false;
            navStack.Padding = new Padding(0, 8, 0, 0);

            string[] navTitles = new string[] {
                "لوحة التحكم والفحص الشامل",
                "الحرارة والمستشعرات (Live)",
                "الأخطاء وكراش الألعاب",
                "برامج الألعاب الأساسية",
                "التعريفات الأساسية",
                "فحص وتحديث الـ BIOS",
                "إنقاذ البوت والشاشة الزرقاء"
            };

            for (int i = 0; i < navTitles.Length; i++)
            {
                int idx = i;
                Button b = new Button();
                b.Text = navTitles[i];
                b.Width = 218;
                b.Height = 42;
                b.Margin = new Padding(0, 0, 0, 6);
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.Font = Theme.FontBodyBold;
                b.TextAlign = ContentAlignment.MiddleRight;
                b.Padding = new Padding(0, 0, 12, 0);
                b.Cursor = Cursors.Hand;
                b.Click += delegate { ShowPage(idx); };
                _navButtons.Add(b);
                navStack.Controls.Add(b);
            }

            // Bottom quick scan button in sidebar
            Button btnSideScan = Theme.CreateActionButton("فحص شامل الآن", Theme.AccentCyan, 218, 42);
            btnSideScan.Dock = DockStyle.Bottom;
            btnSideScan.Click += delegate { RunFullScanAsync(); };

            _sidebar.Controls.Add(navStack);
            _sidebar.Controls.Add(brand);
            _sidebar.Controls.Add(btnSideScan);

            // Content Area
            _contentHost = new Panel();
            _contentHost.Dock = DockStyle.Fill;
            _contentHost.BackColor = Theme.BgCanvas;
            _contentHost.Padding = new Padding(16);

            Controls.Add(_contentHost);
            Controls.Add(_sidebar);
            Controls.Add(statusBar);
        }

        private void ShowPage(int index)
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visible = (i == index);
                if (i == index) _pages[i].BringToFront();
            }
            for (int i = 0; i < _navButtons.Count; i++)
            {
                bool active = (i == index);
                _navButtons[i].BackColor = active ? Theme.AccentCyan : Theme.BgCard;
                _navButtons[i].ForeColor = active ? Color.FromArgb(10, 15, 28) : Theme.TextPrimary;
            }
        }

        private Panel CreatePageContainer(string title, string subtitle)
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.BgCanvas;
            page.Visible = false;

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 60;
            header.Padding = new Padding(0, 0, 0, 8);

            Label lblT = new Label();
            lblT.Text = title;
            lblT.Font = Theme.FontTitle;
            lblT.ForeColor = Theme.TextPrimary;
            lblT.Dock = DockStyle.Top;
            lblT.Height = 32;
            lblT.TextAlign = ContentAlignment.MiddleRight;

            Label lblS = new Label();
            lblS.Text = subtitle;
            lblS.Font = Theme.FontSmall;
            lblS.ForeColor = Theme.TextMuted;
            lblS.Dock = DockStyle.Top;
            lblS.Height = 20;
            lblS.TextAlign = ContentAlignment.MiddleRight;

            header.Controls.Add(lblS);
            header.Controls.Add(lblT);
            page.Controls.Add(header);

            _pages.Add(page);
            _contentHost.Controls.Add(page);
            return page;
        }

        private Panel CreateStatCard(string title, out Label valueLabel, Color accent)
        {
            Panel card = Theme.CreateCardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(6, 0, 6, 0);

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 3;
            bar.BackColor = accent;

            Label lblTitle = new Label();
            lblTitle.Text = title;
            lblTitle.Font = Theme.FontSmall;
            lblTitle.ForeColor = Theme.TextMuted;
            lblTitle.Dock = DockStyle.Top;
            lblTitle.Height = 24;
            lblTitle.TextAlign = ContentAlignment.MiddleRight;

            valueLabel = new Label();
            valueLabel.Text = "--";
            valueLabel.Font = Theme.FontMetric;
            valueLabel.ForeColor = accent;
            valueLabel.Dock = DockStyle.Fill;
            valueLabel.TextAlign = ContentAlignment.MiddleRight;

            card.Controls.Add(valueLabel);
            card.Controls.Add(lblTitle);
            card.Controls.Add(bar);
            return card;
        }

        // =====================================================================
        // PAGE 0: DASHBOARD
        // =====================================================================
        private void BuildDashboardPage()
        {
            Panel page = CreatePageContainer("لوحة التحكم والفحص الشامل", "نظرة سريعة على جاهزية جهاز العميل للألعاب واكتشاف أسباب الكراش");

            // Action toolbar
            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.Dock = DockStyle.Top;
            actions.Height = 50;
            actions.FlowDirection = FlowDirection.RightToLeft;
            actions.Padding = new Padding(0, 4, 0, 6);

            Button btnScan = Theme.CreateActionButton("إعادة الفحص الشامل", Theme.AccentCyan, 165, 38);
            btnScan.Click += delegate { RunFullScanAsync(); };

            Button btnFixMissing = Theme.CreateActionButton("تثبيت برامج الألعاب الناقصة الآن", Theme.StatusOk, 225, 38);
            btnFixMissing.Click += delegate { ShowPage(3); InstallMissingRuntimesAsync(); };

            Button btnGoTemps = Theme.CreateActionButton("عرض الحرارة والمستشعرات", Theme.AccentPurple, 185, 38);
            btnGoTemps.Click += delegate { ShowPage(1); };

            Button btnGoErrors = Theme.CreateActionButton("عرض الأخطاء والكراش", Theme.AccentOrange, 165, 38);
            btnGoErrors.Click += delegate { ShowPage(2); };

            Button btnExport = Theme.CreateActionButton("تصدير تقرير HTML للعميل", Theme.AccentBlue, 185, 38);
            btnExport.Click += delegate { ExportReport(); };

            actions.Controls.Add(btnScan);
            actions.Controls.Add(btnFixMissing);
            actions.Controls.Add(btnGoTemps);
            actions.Controls.Add(btnGoErrors);
            actions.Controls.Add(btnExport);

            // 4 KPI Stat Cards
            TableLayoutPanel kpis = new TableLayoutPanel();
            kpis.Dock = DockStyle.Top;
            kpis.Height = 104;
            kpis.ColumnCount = 4;
            kpis.RowCount = 1;
            kpis.Padding = new Padding(0, 4, 0, 10);
            for (int i = 0; i < 4; i++) kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            kpis.Controls.Add(CreateStatCard("الأخطاء والكراش المرصودة", out _lblErrorsCountVal, Theme.StatusErr), 0, 0);
            kpis.Controls.Add(CreateStatCard("مشاكل التعريفات", out _lblDriverIssuesVal, Theme.StatusWarn), 1, 0);
            kpis.Controls.Add(CreateStatCard("برامج الألعاب الناقصة", out _lblMissingRuntimesVal, Theme.AccentOrange), 2, 0);
            kpis.Controls.Add(CreateStatCard("جاهزية الجهاز للألعاب", out _lblScoreVal, Theme.StatusOk), 3, 0);

            // Bottom quick findings box
            Panel summaryCard = Theme.CreateCardPanel();
            summaryCard.Dock = DockStyle.Bottom;
            summaryCard.Height = 148;
            Label lblSumTitle = new Label();
            lblSumTitle.Text = "ملخص التشخيص وأهم التوصيات لفني الصيانة:";
            lblSumTitle.Font = Theme.FontSection;
            lblSumTitle.ForeColor = Theme.AccentCyan;
            lblSumTitle.Dock = DockStyle.Top;
            lblSumTitle.Height = 26;
            lblSumTitle.TextAlign = ContentAlignment.MiddleRight;

            _txtDashboardSummary = new TextBox();
            _txtDashboardSummary.Multiline = true;
            _txtDashboardSummary.ReadOnly = true;
            _txtDashboardSummary.ScrollBars = ScrollBars.Vertical;
            _txtDashboardSummary.Dock = DockStyle.Fill;
            _txtDashboardSummary.BackColor = Theme.BgElevated;
            _txtDashboardSummary.ForeColor = Theme.TextPrimary;
            _txtDashboardSummary.BorderStyle = BorderStyle.None;
            _txtDashboardSummary.Font = Theme.FontBody;
            summaryCard.Controls.Add(_txtDashboardSummary);
            summaryCard.Controls.Add(lblSumTitle);

            // Specs Grid
            _dgvSpecs = new DataGridView();
            _dgvSpecs.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvSpecs);
            _dgvSpecs.ReadOnly = true;
            _dgvSpecs.Columns.Add("colItem", "المكوّن / الفحص");
            _dgvSpecs.Columns.Add("colVal", "القيمة المكتشفة");
            _dgvSpecs.Columns.Add("colNote", "ملاحظات الجاهزية للألعاب");
            _dgvSpecs.Columns[0].FillWeight = 24;
            _dgvSpecs.Columns[1].FillWeight = 42;
            _dgvSpecs.Columns[2].FillWeight = 34;

            Panel gridWrap = new Panel();
            gridWrap.Dock = DockStyle.Fill;
            gridWrap.Padding = new Padding(0, 6, 0, 10);
            gridWrap.Controls.Add(_dgvSpecs);

            page.Controls.Add(gridWrap);
            page.Controls.Add(summaryCard);
            page.Controls.Add(kpis);
            page.Controls.Add(actions);
            // Keep header at top
            page.Controls.SetChildIndex(gridWrap, 0);
        }

        // =====================================================================
        // PAGE 1: LIVE TEMPERATURES & SENSORS (GPU / RAM / MOTHERBOARD / CPU)
        // =====================================================================
        private void BuildTemperaturePage()
        {
            Panel page = CreatePageContainer("مراقبة الحرارة والمستشعرات (Live)", "عرض مباشر لدرجات حرارة كرت الشاشة، اللوحة الأم، الرامات، المعالج، والأقراص مع رسم بياني وتنبيهات السخونة");

            // Toolbar
            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 48;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.Padding = new Padding(0, 2, 0, 6);

            _btnEnableAdvancedSensors = Theme.CreateActionButton("تفعيل مستشعرات اللوحة والرام المتقدمة (LibreHardwareMonitor)", Theme.AccentPurple, 385, 36);
            _btnEnableAdvancedSensors.Click += delegate { EnableAdvancedSensorsAsync(); };

            _btnToggleTempPause = Theme.CreateActionButton("إيقاف مؤقت", Theme.BgElevated, 115, 36);
            _btnToggleTempPause.Click += delegate
            {
                _tempPaused = !_tempPaused;
                _btnToggleTempPause.Text = _tempPaused ? "استئناف القراءة" : "إيقاف مؤقت";
                _btnToggleTempPause.BackColor = _tempPaused ? Theme.StatusWarn : Theme.BgElevated;
            };

            Button btnRefreshTemp = Theme.CreateActionButton("قراءة الآن", Theme.AccentCyan, 105, 36);
            btnRefreshTemp.Click += delegate { RefreshTemperaturesAsync(); };

            bar.Controls.Add(_btnEnableAdvancedSensors);
            bar.Controls.Add(_btnToggleTempPause);
            bar.Controls.Add(btnRefreshTemp);

            // Engine info banner
            _lblSensorEngineNote = new Label();
            _lblSensorEngineNote.Dock = DockStyle.Top;
            _lblSensorEngineNote.Height = 26;
            _lblSensorEngineNote.ForeColor = Theme.TextMuted;
            _lblSensorEngineNote.Font = Theme.FontSmall;
            _lblSensorEngineNote.TextAlign = ContentAlignment.MiddleRight;

            // 4 Big Thermal Cards: GPU, Motherboard, RAM, CPU
            TableLayoutPanel tempCards = new TableLayoutPanel();
            tempCards.Dock = DockStyle.Top;
            tempCards.Height = 132;
            tempCards.ColumnCount = 4;
            tempCards.RowCount = 1;
            tempCards.Padding = new Padding(0, 4, 0, 8);
            for (int i = 0; i < 4; i++) tempCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            tempCards.Controls.Add(CreateThermalCard("المعالج (CPU) / التخزين", Theme.AccentOrange, out _lblCpuTempBig, out _lblCpuSub), 0, 0);
            tempCards.Controls.Add(CreateThermalCard("الرامات (RAM)", Theme.StatusOk, out _lblRamTempBig, out _lblRamSub), 1, 0);
            tempCards.Controls.Add(CreateThermalCard("اللوحة الأم (Motherboard)", Theme.AccentPurple, out _lblMoboTempBig, out _lblMoboSub), 2, 0);
            tempCards.Controls.Add(CreateThermalCard("كرت الشاشة (GPU)", Theme.AccentCyan, out _lblGpuTempBig, out _lblGpuSub), 3, 0);

            // Middle: Live Chart + Thermal Alerts side-by-side
            TableLayoutPanel midPanel = new TableLayoutPanel();
            midPanel.Dock = DockStyle.Top;
            midPanel.Height = 195;
            midPanel.ColumnCount = 2;
            midPanel.RowCount = 1;
            midPanel.Padding = new Padding(0, 2, 0, 8);
            midPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65f));
            midPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35f));

            _tempChart = new LiveTempChart();
            _tempChart.Dock = DockStyle.Fill;
            _tempChart.Margin = new Padding(0, 0, 8, 0);

            Panel alertCard = Theme.CreateCardPanel();
            alertCard.Dock = DockStyle.Fill;
            Label lblAlertT = new Label();
            lblAlertT.Text = "تنبيهات الحرارة والأمان:";
            lblAlertT.Font = Theme.FontSection;
            lblAlertT.ForeColor = Theme.StatusWarn;
            lblAlertT.Dock = DockStyle.Top;
            lblAlertT.Height = 26;
            lblAlertT.TextAlign = ContentAlignment.MiddleRight;

            _txtThermalAlerts = new TextBox();
            _txtThermalAlerts.Multiline = true;
            _txtThermalAlerts.ReadOnly = true;
            _txtThermalAlerts.ScrollBars = ScrollBars.Vertical;
            _txtThermalAlerts.Dock = DockStyle.Fill;
            _txtThermalAlerts.BackColor = Theme.BgElevated;
            _txtThermalAlerts.ForeColor = Theme.TextPrimary;
            _txtThermalAlerts.BorderStyle = BorderStyle.None;
            _txtThermalAlerts.Font = Theme.FontBody;

            alertCard.Controls.Add(_txtThermalAlerts);
            alertCard.Controls.Add(lblAlertT);

            midPanel.Controls.Add(_tempChart, 0, 0);
            midPanel.Controls.Add(alertCard, 1, 0);

            // Bottom: All Sensors Detailed Table
            _dgvSensors = new DataGridView();
            _dgvSensors.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvSensors);
            _dgvSensors.ReadOnly = true;
            _dgvSensors.Columns.Add("cComp", "القطعة");
            _dgvSensors.Columns.Add("cHw", "الهاردوير");
            _dgvSensors.Columns.Add("cSens", "المستشعر");
            _dgvSensors.Columns.Add("cType", "النوع");
            _dgvSensors.Columns.Add("cVal", "القراءة");
            _dgvSensors.Columns.Add("cSrc", "المصدر");
            _dgvSensors.Columns[0].FillWeight = 13;
            _dgvSensors.Columns[1].FillWeight = 24;
            _dgvSensors.Columns[2].FillWeight = 25;
            _dgvSensors.Columns[3].FillWeight = 13;
            _dgvSensors.Columns[4].FillWeight = 12;
            _dgvSensors.Columns[5].FillWeight = 13;

            Panel sensorGridWrap = new Panel();
            sensorGridWrap.Dock = DockStyle.Fill;
            sensorGridWrap.Controls.Add(_dgvSensors);

            page.Controls.Add(sensorGridWrap);
            page.Controls.Add(midPanel);
            page.Controls.Add(tempCards);
            page.Controls.Add(_lblSensorEngineNote);
            page.Controls.Add(bar);
            page.Controls.SetChildIndex(sensorGridWrap, 0);
        }

        private Panel CreateThermalCard(string title, Color accent, out Label bigVal, out Label subVal)
        {
            Panel card = Theme.CreateCardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(5, 0, 5, 0);

            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 4;
            topBar.BackColor = accent;

            Label lblT = new Label();
            lblT.Text = title;
            lblT.Font = Theme.FontBodyBold;
            lblT.ForeColor = Theme.TextPrimary;
            lblT.Dock = DockStyle.Top;
            lblT.Height = 24;
            lblT.TextAlign = ContentAlignment.MiddleRight;

            bigVal = new Label();
            bigVal.Text = "-- °C";
            bigVal.Font = new Font("Segoe UI", 21f, FontStyle.Bold);
            bigVal.ForeColor = accent;
            bigVal.Dock = DockStyle.Top;
            bigVal.Height = 44;
            bigVal.TextAlign = ContentAlignment.MiddleRight;

            subVal = new Label();
            subVal.Text = "جاري القراءة...";
            subVal.Font = Theme.FontSmall;
            subVal.ForeColor = Theme.TextMuted;
            subVal.Dock = DockStyle.Fill;
            subVal.TextAlign = ContentAlignment.TopRight;

            card.Controls.Add(subVal);
            card.Controls.Add(bigVal);
            card.Controls.Add(lblT);
            card.Controls.Add(topBar);
            return card;
        }

        // =====================================================================
        // PAGE 2: ERRORS & GAME CRASH DIAGNOSTICS
        // =====================================================================
        private void BuildErrorsPage()
        {
            Panel page = CreatePageContainer("عارض الأخطاء وكراش الألعاب والهاردوير", "تحليل فوري لسجل أخطاء الويندوز (كراش الألعاب، كرت الشاشة TDR، أخطاء الرام واللوحة الأم WHEA، الشاشة الزرقاء، ومدير الأجهزة)");

            // Summary counters
            TableLayoutPanel errKpis = new TableLayoutPanel();
            errKpis.Dock = DockStyle.Top;
            errKpis.Height = 86;
            errKpis.ColumnCount = 4;
            errKpis.RowCount = 1;
            errKpis.Padding = new Padding(0, 0, 0, 8);
            for (int i = 0; i < 4; i++) errKpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            errKpis.Controls.Add(CreateStatCard("شاشة زرقاء / طاقة (BSOD/PSU)", out _lblErrBsodVal, Theme.StatusErr), 0, 0);
            errKpis.Controls.Add(CreateStatCard("أخطاء الرام / المعالج / اللوحة (WHEA)", out _lblErrRamMoboVal, Theme.AccentPurple), 1, 0);
            errKpis.Controls.Add(CreateStatCard("أخطاء كرت الشاشة (GPU/TDR)", out _lblErrGpuVal, Theme.AccentCyan), 2, 0);
            errKpis.Controls.Add(CreateStatCard("كراش الألعاب والبرامج", out _lblErrGameVal, Theme.AccentOrange), 3, 0);

            // Filter + Quick Repair Tools
            FlowLayoutPanel filters = new FlowLayoutPanel();
            filters.Dock = DockStyle.Top;
            filters.Height = 44;
            filters.FlowDirection = FlowDirection.RightToLeft;

            AddFilterBtn(filters, "الكل", "ALL", Theme.AccentCyan);
            AddFilterBtn(filters, "كراش الألعاب", "GAME", Theme.AccentOrange);
            AddFilterBtn(filters, "كرت الشاشة (GPU)", "GPU", Theme.AccentBlue);
            AddFilterBtn(filters, "الرام واللوحة الأم", "RAM_MOBO", Theme.AccentPurple);
            AddFilterBtn(filters, "الشاشة الزرقاء والطاقة", "BSOD", Theme.StatusErr);
            AddFilterBtn(filters, "التخزين ومدير الأجهزة", "DEV", Theme.StatusWarn);

            Button btnRescanErr = Theme.CreateActionButton("تحديث الأخطاء", Theme.BgElevated, 118, 32);
            btnRescanErr.Click += delegate { RefreshErrorsOnlyAsync(); };
            filters.Controls.Add(btnRescanErr);

            // Bottom Detail + Quick Fix Tools
            Panel bottomSplit = new Panel();
            bottomSplit.Dock = DockStyle.Bottom;
            bottomSplit.Height = 205;
            bottomSplit.Padding = new Padding(0, 8, 0, 0);

            FlowLayoutPanel repairBar = new FlowLayoutPanel();
            repairBar.Dock = DockStyle.Top;
            repairBar.Height = 40;
            repairBar.FlowDirection = FlowDirection.RightToLeft;

            Button btnRamTest = Theme.CreateActionButton("اختبار الرام (Windows Memory Diagnostic)", Theme.AccentPurple, 265, 32);
            btnRamTest.Click += delegate
            {
                if (MessageBox.Show("سيتم فتح أداة فحص الرام الرسمية من ويندوز (mdsched.exe). متابعة؟", "فحص الرام", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    try { Process.Start("mdsched.exe"); } catch (Exception ex) { MessageBox.Show(ex.Message); }
                }
            };

            Button btnSfc = Theme.CreateActionButton("إصلاح ملفات النظام (SFC /scannow)", Theme.AccentBlue, 225, 32);
            btnSfc.Click += delegate { RunRepairCommandAsync("sfc.exe", "/scannow", "فحص وإصلاح ملفات الويندوز (SFC)"); };

            Button btnDism = Theme.CreateActionButton("إصلاح النظام (DISM RestoreHealth)", Theme.AccentCyan, 230, 32);
            btnDism.Click += delegate { RunRepairCommandAsync("dism.exe", "/online /cleanup-image /restorehealth", "إصلاح صورة الويندوز (DISM)"); };

            Button btnShaderClean = Theme.CreateActionButton("مسح كاش DirectX Shader", Theme.StatusWarn, 185, 32);
            btnShaderClean.Click += delegate { ClearDirectXShaderCache(); };

            repairBar.Controls.Add(btnRamTest);
            repairBar.Controls.Add(btnSfc);
            repairBar.Controls.Add(btnDism);
            repairBar.Controls.Add(btnShaderClean);

            TableLayoutPanel detailGrid = new TableLayoutPanel();
            detailGrid.Dock = DockStyle.Fill;
            detailGrid.ColumnCount = 2;
            detailGrid.RowCount = 1;
            detailGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
            detailGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));

            _txtErrorDetail = new TextBox();
            _txtErrorDetail.Multiline = true;
            _txtErrorDetail.ReadOnly = true;
            _txtErrorDetail.ScrollBars = ScrollBars.Vertical;
            _txtErrorDetail.Dock = DockStyle.Fill;
            _txtErrorDetail.BackColor = Theme.BgCard;
            _txtErrorDetail.ForeColor = Theme.TextPrimary;
            _txtErrorDetail.Font = Theme.FontBody;
            _txtErrorDetail.Text = "اختر أي خطأ من الجدول بالأعلى لعرض التشخيص التفصيلي والحل المقترح...";

            _txtRepairLog = new TextBox();
            _txtRepairLog.Multiline = true;
            _txtRepairLog.ReadOnly = true;
            _txtRepairLog.ScrollBars = ScrollBars.Vertical;
            _txtRepairLog.Dock = DockStyle.Fill;
            _txtRepairLog.BackColor = Color.FromArgb(9, 13, 24);
            _txtRepairLog.ForeColor = Theme.StatusOk;
            _txtRepairLog.Font = Theme.FontMono;
            _txtRepairLog.Text = "سجل أدوات الإصلاح السريع...";

            detailGrid.Controls.Add(_txtErrorDetail, 0, 0);
            detailGrid.Controls.Add(_txtRepairLog, 1, 0);

            bottomSplit.Controls.Add(detailGrid);
            bottomSplit.Controls.Add(repairBar);

            // Errors Grid
            _dgvErrors = new DataGridView();
            _dgvErrors.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvErrors);
            _dgvErrors.ReadOnly = true;
            _dgvErrors.Columns.Add("eTime", "الوقت");
            _dgvErrors.Columns.Add("eCat", "الفئة");
            _dgvErrors.Columns.Add("eSev", "الخطورة");
            _dgvErrors.Columns.Add("eComp", "اللعبة / القطعة");
            _dgvErrors.Columns.Add("eCode", "الكود / الملف");
            _dgvErrors.Columns.Add("eDiag", "التشخيص السريع");
            _dgvErrors.Columns[0].FillWeight = 13;
            _dgvErrors.Columns[1].FillWeight = 16;
            _dgvErrors.Columns[2].FillWeight = 8;
            _dgvErrors.Columns[3].FillWeight = 18;
            _dgvErrors.Columns[4].FillWeight = 15;
            _dgvErrors.Columns[5].FillWeight = 30;
            _dgvErrors.SelectionChanged += delegate { ShowSelectedErrorDetails(); };

            Panel errWrap = new Panel();
            errWrap.Dock = DockStyle.Fill;
            errWrap.Controls.Add(_dgvErrors);

            page.Controls.Add(errWrap);
            page.Controls.Add(bottomSplit);
            page.Controls.Add(filters);
            page.Controls.Add(errKpis);
            page.Controls.SetChildIndex(errWrap, 0);
        }

        private void AddFilterBtn(FlowLayoutPanel panel, string text, string filterKey, Color color)
        {
            Button b = Theme.CreateActionButton(text, color, 135, 32);
            b.Click += delegate
            {
                _activeErrorFilter = filterKey;
                BindErrorsGrid();
            };
            panel.Controls.Add(b);
        }

        // =====================================================================
        // PAGE 3: ESSENTIAL GAMING RUNTIMES
        // =====================================================================
        private void BuildRuntimesPage()
        {
            Panel page = CreatePageContainer("برامج ومكتبات الألعاب الضرورية فقط", "فحص وتثبيت DirectX و Visual C++ 2005-2022 و .NET و OpenAL و PhysX و Vulkan و WebView2 — يدعم التثبيت الأونلاين والأوفلاين من الفلاشة");

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 48;
            bar.FlowDirection = FlowDirection.RightToLeft;

            Button btnInstallMissing = Theme.CreateActionButton("تثبيت جميع البرامج الناقصة للألعاب", Theme.StatusOk, 235, 38);
            btnInstallMissing.Click += delegate { InstallMissingRuntimesAsync(); };

            Button btnInstallSelected = Theme.CreateActionButton("تثبيت المحدد فقط", Theme.AccentCyan, 145, 38);
            btnInstallSelected.Click += delegate { InstallSelectedRuntimesAsync(); };

            Button btnDownloadUsb = Theme.CreateActionButton("تحميل حزمة أوفلاين للفلاشة (USB)", Theme.AccentPurple, 225, 38);
            btnDownloadUsb.Click += delegate { DownloadOfflineUsbPackAsync(); };

            Button btnOpenOffline = Theme.CreateActionButton("فتح مجلد OfflinePackages", Theme.BgElevated, 175, 38);
            btnOpenOffline.Click += delegate
            {
                try
                {
                    Directory.CreateDirectory(_installerService.OfflineFolderPath);
                    Process.Start("explorer.exe", _installerService.OfflineFolderPath);
                }
                catch { }
            };

            bar.Controls.Add(btnInstallMissing);
            bar.Controls.Add(btnInstallSelected);
            bar.Controls.Add(btnDownloadUsb);
            bar.Controls.Add(btnOpenOffline);

            // Log + Progress at bottom
            Panel logPanel = new Panel();
            logPanel.Dock = DockStyle.Bottom;
            logPanel.Height = 160;
            logPanel.Padding = new Padding(0, 8, 0, 0);

            _pbRuntime = new ProgressBar();
            _pbRuntime.Dock = DockStyle.Top;
            _pbRuntime.Height = 16;

            _txtRuntimeLog = new TextBox();
            _txtRuntimeLog.Multiline = true;
            _txtRuntimeLog.ReadOnly = true;
            _txtRuntimeLog.ScrollBars = ScrollBars.Vertical;
            _txtRuntimeLog.Dock = DockStyle.Fill;
            _txtRuntimeLog.BackColor = Color.FromArgb(9, 13, 24);
            _txtRuntimeLog.ForeColor = Theme.TextPrimary;
            _txtRuntimeLog.Font = Theme.FontMono;
            _txtRuntimeLog.Text = "سجل التثبيت المباشر...";

            logPanel.Controls.Add(_txtRuntimeLog);
            logPanel.Controls.Add(_pbRuntime);

            // Runtimes Grid with Checkboxes
            _dgvRuntimes = new DataGridView();
            _dgvRuntimes.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvRuntimes);

            DataGridViewCheckBoxColumn chkCol = new DataGridViewCheckBoxColumn();
            chkCol.Name = "rSel";
            chkCol.HeaderText = "تثبيت";
            chkCol.FillWeight = 7;
            _dgvRuntimes.Columns.Add(chkCol);

            _dgvRuntimes.Columns.Add("rName", "البرنامج / المكتبة");
            _dgvRuntimes.Columns.Add("rCat", "الفئة");
            _dgvRuntimes.Columns.Add("rStatus", "الحالة");
            _dgvRuntimes.Columns.Add("rVer", "الإصدار / الملفات");
            _dgvRuntimes.Columns.Add("rDesc", "الوظيفة للألعاب");

            _dgvRuntimes.Columns[1].FillWeight = 24;
            _dgvRuntimes.Columns[2].FillWeight = 11;
            _dgvRuntimes.Columns[3].FillWeight = 11;
            _dgvRuntimes.Columns[4].FillWeight = 16;
            _dgvRuntimes.Columns[5].FillWeight = 31;

            for (int i = 1; i < _dgvRuntimes.Columns.Count; i++) _dgvRuntimes.Columns[i].ReadOnly = true;

            Panel rWrap = new Panel();
            rWrap.Dock = DockStyle.Fill;
            rWrap.Controls.Add(_dgvRuntimes);

            page.Controls.Add(rWrap);
            page.Controls.Add(logPanel);
            page.Controls.Add(bar);
            page.Controls.SetChildIndex(rWrap, 0);
        }

        // =====================================================================
        // PAGE 4: ESSENTIAL GAMING DRIVERS ONLY
        // =====================================================================
        private void BuildDriversPage()
        {
            Panel page = CreatePageContainer("التعريفات الأساسية للألعاب فقط", "فحص كرت الشاشة (GPU) والشيبست والصوت والشبكة وأخطاء مدير الأجهزة — بدون برامج تعريفات غير موثوقة");

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 48;
            bar.FlowDirection = FlowDirection.RightToLeft;

            Button btnWuScan = Theme.CreateActionButton("بحث تعريفات Windows Update الرسمية", Theme.AccentCyan, 240, 38);
            btnWuScan.Click += delegate { SearchWindowsUpdateDriversAsync(false); };

            Button btnWuInstall = Theme.CreateActionButton("تثبيت التعريفات الناقصة (Windows Update)", Theme.StatusOk, 250, 38);
            btnWuInstall.Click += delegate { InstallWindowsUpdateDriversAsync(false); };

            Button btnOpenGpuUrl = Theme.CreateActionButton("تحميل تعريف كرت الشاشة الرسمي", Theme.AccentBlue, 210, 38);
            btnOpenGpuUrl.Click += delegate { OpenDetectedDriverUrl("GPU"); };

            Button btnOpenChipsetUrl = Theme.CreateActionButton("تحميل تعريف الشيبست الرسمي", Theme.AccentPurple, 195, 38);
            btnOpenChipsetUrl.Click += delegate { OpenDetectedDriverUrl("الشيبست"); };

            Button btnDevMgmt = Theme.CreateActionButton("مدير الأجهزة", Theme.BgElevated, 110, 38);
            btnDevMgmt.Click += delegate { try { Process.Start("devmgmt.msc"); } catch { } };

            bar.Controls.Add(btnWuScan);
            bar.Controls.Add(btnWuInstall);
            bar.Controls.Add(btnOpenGpuUrl);
            bar.Controls.Add(btnOpenChipsetUrl);
            bar.Controls.Add(btnDevMgmt);

            // Driver Log
            Panel logWrap = new Panel();
            logWrap.Dock = DockStyle.Bottom;
            logWrap.Height = 165;
            logWrap.Padding = new Padding(0, 8, 0, 0);

            _txtDriverLog = new TextBox();
            _txtDriverLog.Multiline = true;
            _txtDriverLog.ReadOnly = true;
            _txtDriverLog.ScrollBars = ScrollBars.Vertical;
            _txtDriverLog.Dock = DockStyle.Fill;
            _txtDriverLog.BackColor = Color.FromArgb(9, 13, 24);
            _txtDriverLog.ForeColor = Theme.TextPrimary;
            _txtDriverLog.Font = Theme.FontMono;
            _txtDriverLog.Text = "سجل فحص وتحديث التعريفات الرسمية...";
            logWrap.Controls.Add(_txtDriverLog);

            // Drivers Grid
            _dgvDrivers = new DataGridView();
            _dgvDrivers.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvDrivers);
            _dgvDrivers.ReadOnly = true;
            _dgvDrivers.Columns.Add("dCat", "الفئة");
            _dgvDrivers.Columns.Add("dDev", "القطعة / الجهاز");
            _dgvDrivers.Columns.Add("dVer", "الإصدار");
            _dgvDrivers.Columns.Add("dDate", "التاريخ");
            _dgvDrivers.Columns.Add("dStat", "الحالة");
            _dgvDrivers.Columns.Add("dDiag", "التشخيص والتوصية");
            _dgvDrivers.Columns[0].FillWeight = 14;
            _dgvDrivers.Columns[1].FillWeight = 23;
            _dgvDrivers.Columns[2].FillWeight = 13;
            _dgvDrivers.Columns[3].FillWeight = 10;
            _dgvDrivers.Columns[4].FillWeight = 9;
            _dgvDrivers.Columns[5].FillWeight = 31;

            Panel dWrap = new Panel();
            dWrap.Dock = DockStyle.Fill;
            dWrap.Controls.Add(_dgvDrivers);

            page.Controls.Add(dWrap);
            page.Controls.Add(logWrap);
            page.Controls.Add(bar);
            page.Controls.SetChildIndex(dWrap, 0);
        }

        // =====================================================================
        // PAGE 5: BIOS INSPECTOR & SAFE UPDATER
        // =====================================================================
        private void BuildBiosPage()
        {
            Panel page = CreatePageContainer("فحص وتحديث الـ BIOS بأمان", "قراءة دقيقة للوحة الأم وإصدار الـ BIOS، فحص مخاطر Intel 13/14 Gen و BitLocker، تحديث UEFI الرسمي، وأداة تجهيز فلاشة التفليش");

            // Action Buttons
            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 48;
            bar.FlowDirection = FlowDirection.RightToLeft;

            Button btnCheckUefiWu = Theme.CreateActionButton("فحص تحديث BIOS/UEFI الرسمي (Windows Update)", Theme.AccentCyan, 290, 38);
            btnCheckUefiWu.Click += delegate { SearchWindowsUpdateDriversAsync(true); };

            Button btnInstallUefiWu = Theme.CreateActionButton("تثبيت تحديث UEFI الرسمي (إن وُجد)", Theme.StatusOk, 230, 38);
            btnInstallUefiWu.Click += delegate
            {
                if (_lastScan != null && _lastScan.Bios != null && _lastScan.Bios.IsBitLockerEnabled)
                {
                    MessageBox.Show("تحذير حرج! BitLocker مفعل على هذا الجهاز.\r\nيجب إيقافه مؤقتاً (Suspend BitLocker) قبل أي تحديث للـ BIOS!", "تحذير BitLocker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (MessageBox.Show("تأكد من توصيل الجهاز بالكهرباء (يفضل UPS) وعدم إطفاء الجهاز أثناء إعادة التشغيل.\r\nهل تريد البحث وتثبيت تحديث UEFI Firmware الرسمي من مايكروسوفت؟", "تحديث BIOS عبر Windows Update", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    InstallWindowsUpdateDriversAsync(true);
                }
            };

            Button btnOpenBoardPage = Theme.CreateActionButton("فتح صفحة BIOS الرسمية للوحة الأم", Theme.AccentBlue, 235, 38);
            btnOpenBoardPage.Click += delegate
            {
                if (_lastScan != null && _lastScan.Bios != null && !string.IsNullOrEmpty(_lastScan.Bios.OfficialSupportUrl))
                {
                    try { Process.Start(_lastScan.Bios.OfficialSupportUrl); } catch { }
                }
            };

            bar.Controls.Add(btnCheckUefiWu);
            bar.Controls.Add(btnInstallUefiWu);
            bar.Controls.Add(btnOpenBoardPage);

            // Top Half: BIOS Info Grid + Warnings Card
            TableLayoutPanel topSplit = new TableLayoutPanel();
            topSplit.Dock = DockStyle.Top;
            topSplit.Height = 250;
            topSplit.ColumnCount = 2;
            topSplit.RowCount = 1;
            topSplit.Padding = new Padding(0, 4, 0, 8);
            topSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
            topSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));

            _dgvBiosInfo = new DataGridView();
            _dgvBiosInfo.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvBiosInfo);
            _dgvBiosInfo.ReadOnly = true;
            _dgvBiosInfo.Columns.Add("bKey", "المعلومة");
            _dgvBiosInfo.Columns.Add("bVal", "القيمة");
            _dgvBiosInfo.Columns[0].FillWeight = 36;
            _dgvBiosInfo.Columns[1].FillWeight = 64;

            Panel warnCard = Theme.CreateCardPanel();
            warnCard.Dock = DockStyle.Fill;
            warnCard.Margin = new Padding(8, 0, 0, 0);

            Label lblW = new Label();
            lblW.Text = "التنبيهات والمخاطر المكتشفة للـ BIOS:";
            lblW.Font = Theme.FontSection;
            lblW.ForeColor = Theme.StatusWarn;
            lblW.Dock = DockStyle.Top;
            lblW.Height = 26;
            lblW.TextAlign = ContentAlignment.MiddleRight;

            _txtBiosWarnings = new TextBox();
            _txtBiosWarnings.Multiline = true;
            _txtBiosWarnings.ReadOnly = true;
            _txtBiosWarnings.ScrollBars = ScrollBars.Vertical;
            _txtBiosWarnings.Dock = DockStyle.Fill;
            _txtBiosWarnings.BackColor = Theme.BgElevated;
            _txtBiosWarnings.ForeColor = Theme.TextPrimary;
            _txtBiosWarnings.BorderStyle = BorderStyle.None;
            _txtBiosWarnings.Font = Theme.FontBody;

            warnCard.Controls.Add(_txtBiosWarnings);
            warnCard.Controls.Add(lblW);

            topSplit.Controls.Add(_dgvBiosInfo, 0, 0);
            topSplit.Controls.Add(warnCard, 1, 0);

            // Middle: USB BIOS Flash Prep Card
            Panel usbCard = Theme.CreateCardPanel();
            usbCard.Dock = DockStyle.Top;
            usbCard.Height = 112;

            Label lblUsbTitle = new Label();
            lblUsbTitle.Text = "أداة تجهيز فلاشة تحديث الـ BIOS بأمان (استخراج وفك ضغط ملف الـ BIOS مباشرة لجذر الفلاشة FAT32):";
            lblUsbTitle.Font = Theme.FontBodyBold;
            lblUsbTitle.ForeColor = Theme.AccentCyan;
            lblUsbTitle.Dock = DockStyle.Top;
            lblUsbTitle.Height = 26;
            lblUsbTitle.TextAlign = ContentAlignment.MiddleRight;

            FlowLayoutPanel usbRow = new FlowLayoutPanel();
            usbRow.Dock = DockStyle.Fill;
            usbRow.FlowDirection = FlowDirection.RightToLeft;
            usbRow.Padding = new Padding(0, 8, 0, 0);

            Button btnBrowseBios = Theme.CreateActionButton("اختيار ملف BIOS (.zip/.cap/.rom)", Theme.BgElevated, 215, 34);
            btnBrowseBios.Click += delegate
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = "اختر ملف تحديث الـ BIOS المحمّل من موقع الشركة الأم";
                    ofd.Filter = "BIOS Files (*.zip;*.cap;*.rom;*.bin;*.bio;*.f*)|*.zip;*.cap;*.rom;*.bin;*.bio;*.f*|All Files (*.*)|*.*";
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        _txtBiosFile.Text = ofd.FileName;
                    }
                }
            };

            _txtBiosFile = new TextBox();
            _txtBiosFile.Width = 280;
            _txtBiosFile.Height = 32;
            _txtBiosFile.BackColor = Theme.BgElevated;
            _txtBiosFile.ForeColor = Theme.TextPrimary;
            _txtBiosFile.ReadOnly = true;

            _cmbUsbDrives = new ComboBox();
            _cmbUsbDrives.Width = 210;
            _cmbUsbDrives.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbUsbDrives.BackColor = Theme.BgElevated;
            _cmbUsbDrives.ForeColor = Theme.TextPrimary;

            Button btnRefreshUsb = Theme.CreateActionButton("تحديث الفلاشات", Theme.BgElevated, 110, 34);
            btnRefreshUsb.Click += delegate { PopulateUsbDrives(); };

            Button btnPrepUsb = Theme.CreateActionButton("تجهيز الفلاشة الآن", Theme.StatusOk, 145, 34);
            btnPrepUsb.Click += delegate { RunPrepareBiosUsb(); };

            usbRow.Controls.Add(btnBrowseBios);
            usbRow.Controls.Add(_txtBiosFile);
            usbRow.Controls.Add(_cmbUsbDrives);
            usbRow.Controls.Add(btnRefreshUsb);
            usbRow.Controls.Add(btnPrepUsb);

            usbCard.Controls.Add(usbRow);
            usbCard.Controls.Add(lblUsbTitle);

            // Bottom: Flash Guide + Log
            TableLayoutPanel bottomSplit = new TableLayoutPanel();
            bottomSplit.Dock = DockStyle.Fill;
            bottomSplit.ColumnCount = 2;
            bottomSplit.RowCount = 1;
            bottomSplit.Padding = new Padding(0, 8, 0, 0);
            bottomSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            bottomSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

            Panel guideCard = Theme.CreateCardPanel();
            guideCard.Dock = DockStyle.Fill;
            Label lblG = new Label();
            lblG.Text = "خطوات التحديث الآمن المخصصة لهذه اللوحة الأم:";
            lblG.Font = Theme.FontSection;
            lblG.ForeColor = Theme.StatusOk;
            lblG.Dock = DockStyle.Top;
            lblG.Height = 26;
            lblG.TextAlign = ContentAlignment.MiddleRight;

            _txtBiosGuide = new TextBox();
            _txtBiosGuide.Multiline = true;
            _txtBiosGuide.ReadOnly = true;
            _txtBiosGuide.ScrollBars = ScrollBars.Vertical;
            _txtBiosGuide.Dock = DockStyle.Fill;
            _txtBiosGuide.BackColor = Theme.BgElevated;
            _txtBiosGuide.ForeColor = Theme.TextPrimary;
            _txtBiosGuide.BorderStyle = BorderStyle.None;
            _txtBiosGuide.Font = Theme.FontBody;
            guideCard.Controls.Add(_txtBiosGuide);
            guideCard.Controls.Add(lblG);

            _txtBiosLog = new TextBox();
            _txtBiosLog.Multiline = true;
            _txtBiosLog.ReadOnly = true;
            _txtBiosLog.ScrollBars = ScrollBars.Vertical;
            _txtBiosLog.Dock = DockStyle.Fill;
            _txtBiosLog.BackColor = Color.FromArgb(9, 13, 24);
            _txtBiosLog.ForeColor = Theme.TextPrimary;
            _txtBiosLog.Font = Theme.FontMono;
            _txtBiosLog.Margin = new Padding(8, 0, 0, 0);
            _txtBiosLog.Text = "سجل فحص وتحديث الـ BIOS...";

            bottomSplit.Controls.Add(guideCard, 0, 0);
            bottomSplit.Controls.Add(_txtBiosLog, 1, 0);

            page.Controls.Add(bottomSplit);
            page.Controls.Add(usbCard);
            page.Controls.Add(topSplit);
            page.Controls.Add(bar);
            page.Controls.SetChildIndex(bottomSplit, 0);

            PopulateUsbDrives();
        }

        // =====================================================================
        // ASYNC OPERATIONS & DATA BINDING
        // =====================================================================
        private void SetBusy(bool busy, string message)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(delegate { SetBusy(busy, message); }));
                return;
            }
            _isBusy = busy;
            _globalProgress.Visible = busy;
            _lblGlobalStatus.Text = message;
        }

        private void RunFullScanAsync()
        {
            if (_isBusy) return;
            SetBusy(true, "جاري الفحص الشامل للجهاز (الهاردوير، البرامج، التعريفات، الـ BIOS، وسجل الأخطاء)...");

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
                    SetBusy(false, string.Format("اكتمل الفحص الشامل ({0}) — جاهزية الألعاب: {1}%", DateTime.Now.ToString("HH:mm:ss"), result.HealthScore));
                    RefreshTemperaturesAsync();
                }));
            });
        }

        private int CalculateHealthScore(FullScanResult r)
        {
            int score = 100;
            foreach (RuntimeItem rt in r.Runtimes)
            {
                if (!rt.IsInstalled) score -= rt.IsCriticalForGaming ? 5 : 2;
            }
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
            foreach (DiagnosticErrorEntry e in r.Errors)
            {
                if (e.Severity == "حرج") criticalErrors++;
            }
            score -= Math.Min(20, criticalErrors * 4);
            return Math.Max(10, Math.Min(100, score));
        }

        private void BindDashboard()
        {
            if (_lastScan == null) return;

            int missingRuntimes = 0;
            foreach (RuntimeItem rt in _lastScan.Runtimes)
                if (!rt.IsInstalled && rt.IsCriticalForGaming) missingRuntimes++;

            int driverIssues = 0;
            foreach (DriverItem d in _lastScan.Drivers)
                if (d.Status == CheckStatus.Error || d.Status == CheckStatus.Missing || d.Status == CheckStatus.Warning) driverIssues++;

            _lblScoreVal.Text = _lastScan.HealthScore + "%";
            _lblScoreVal.ForeColor = _lastScan.HealthScore >= 85 ? Theme.StatusOk : (_lastScan.HealthScore >= 60 ? Theme.StatusWarn : Theme.StatusErr);
            _lblMissingRuntimesVal.Text = missingRuntimes.ToString();
            _lblMissingRuntimesVal.ForeColor = missingRuntimes == 0 ? Theme.StatusOk : Theme.StatusErr;
            _lblDriverIssuesVal.Text = driverIssues.ToString();
            _lblDriverIssuesVal.ForeColor = driverIssues == 0 ? Theme.StatusOk : Theme.StatusWarn;
            _lblErrorsCountVal.Text = _lastScan.Errors.Count.ToString();
            _lblErrorsCountVal.ForeColor = _lastScan.Errors.Count == 0 ? Theme.StatusOk : Theme.StatusErr;

            // Populate Specs table
            _dgvSpecs.Rows.Clear();
            SystemSpecs sp = _lastScan.Specs;
            if (sp != null)
            {
                AddSpecRow("نظام التشغيل (OS)", string.Format("{0} (Build {1})", sp.OsName, sp.OsBuild),
                    sp.OsBuild > 0 && sp.OsBuild < 19044 ? "تحذير: نسخة ويندوز قديمة قد تمنع ألعاب DX12 الحديثة" : "إصدار مناسب للألعاب",
                    sp.OsBuild > 0 && sp.OsBuild < 19044 ? Theme.StatusWarn : Theme.StatusOk);

                AddSpecRow("المعالج (CPU)", string.Format("{0} ({1}C / {2}T)", sp.CpuName, sp.CpuCores, sp.CpuThreads),
                    (_lastScan.Bios != null && _lastScan.Bios.HasIntel1314GenRisk) ? "تحذير حرج: معالج الجيل 13/14 يحتاج تحديث BIOS فوراً!" : "سليم",
                    (_lastScan.Bios != null && _lastScan.Bios.HasIntel1314GenRisk) ? Theme.StatusErr : Theme.StatusOk);

                AddSpecRow("اللوحة الأم والـ BIOS",
                    string.Format("{0} {1} | BIOS: {2}", sp.MotherboardManufacturer, sp.MotherboardModel, _lastScan.Bios != null ? _lastScan.Bios.BiosVersion : "-"),
                    _lastScan.Bios != null && _lastScan.Bios.ReleaseDate.HasValue ? string.Format("تاريخ الـ BIOS: {0} ({1} يوم)", _lastScan.Bios.ReleaseDate.Value.ToString("yyyy-MM-dd"), _lastScan.Bios.AgeDays) : "راجع تبويب الـ BIOS",
                    _lastScan.Bios != null ? Theme.ColorForStatus(_lastScan.Bios.OverallStatus) : Theme.TextPrimary);

                string ramDetail = string.Format("{0} GB ({1} شرائح)", sp.TotalRamGB, sp.RamModules.Count);
                if (sp.RamModules.Count > 0)
                    ramDetail += string.Format(" — {0} @ {1} MHz", sp.RamModules[0].MemoryType, sp.RamModules[0].ConfiguredSpeedMHz);

                AddSpecRow("الرامات (RAM)", ramDetail,
                    string.IsNullOrEmpty(sp.RamWarning) ? "إعداد الرام سليم" : sp.RamWarning,
                    string.IsNullOrEmpty(sp.RamWarning) ? Theme.StatusOk : Theme.StatusWarn);

                // Primary GPU row
                string gpuDesc = "غير مكتشف";
                string gpuNote = "";
                Color gpuCol = Theme.StatusWarn;
                foreach (DriverItem d in _lastScan.Drivers)
                {
                    if (d.Category != null && d.Category.Contains("GPU"))
                    {
                        gpuDesc = string.Format("{0} (v{1})", d.DeviceName, d.DriverVersion);
                        gpuNote = d.DiagnosisArabic;
                        gpuCol = Theme.ColorForStatus(d.Status);
                        if (d.DeviceName.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            d.DeviceName.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            d.DeviceName.IndexOf("Microsoft Basic", StringComparison.OrdinalIgnoreCase) >= 0)
                            break;
                    }
                }
                AddSpecRow("كرت الشاشة (GPU)", gpuDesc, gpuNote, gpuCol);

                AddSpecRow("المساحة الحرة (C:) و الذاكرة الافتراضية",
                    string.Format("متاح {0} GB من {1} GB | Pagefile: {2} MB", sp.SystemDriveFreeGB, sp.SystemDriveTotalGB, sp.PagefileTotalMB),
                    (sp.SystemDriveFreeGB < 15 || sp.PagefileTotalMB < 1024) ? "تحذير: نقص المساحة أو تعطيل Pagefile يسبب كراش فوري للألعاب!" : "مساحة كافية للـ Shader Cache والألعاب",
                    (sp.SystemDriveFreeGB < 15 || sp.PagefileTotalMB < 1024) ? Theme.StatusErr : Theme.StatusOk);

                AddSpecRow("جاهزية الحماية (Anti-Cheat)",
                    string.Format("UEFI: {0} | Secure Boot: {1} | TPM: {2}", sp.IsUefiMode ? "نعم" : "لا", sp.SecureBootStatus, sp.TpmStatus),
                    (!sp.IsUefiMode || (sp.SecureBootStatus != null && sp.SecureBootStatus.Contains("معطل"))) ? "قد ترفض ألعاب Valorant و EA العمل" : "جاهز لأنظمة الحماية الحديثة",
                    (!sp.IsUefiMode || (sp.SecureBootStatus != null && sp.SecureBootStatus.Contains("معطل"))) ? Theme.StatusWarn : Theme.StatusOk);
            }

            // Build concise actionable findings summary
            StringBuilder sb = new StringBuilder();
            if (missingRuntimes > 0)
                sb.AppendFormat("• يوجد {0} برامج/مكتبات ألعاب أساسية ناقصة (DirectX / Visual C++ / .NET / PhysX) — اضغط 'تثبيت برامج الألعاب الناقصة الآن'.\r\n", missingRuntimes);
            if (driverIssues > 0)
                sb.AppendFormat("• يوجد {0} ملاحظات في التعريفات الأساسية — راجع تبويب 'التعريفات الأساسية'.\r\n", driverIssues);
            if (_lastScan.Bios != null && _lastScan.Bios.HasIntel1314GenRisk)
                sb.AppendLine("• تحذير عاجل: معالج Intel الجيل 13/14 على BIOS قديم — هذا سبب رئيسي لكراش الألعاب! راجع تبويب الـ BIOS.");
            if (_lastScan.Errors.Count > 0)
                sb.AppendFormat("• تم رصد {0} خطأ/كراش خلال آخر 14 يوم — افتح تبويب 'الأخطاء وكراش الألعاب' لمعرفة السبب الدقيق.\r\n", _lastScan.Errors.Count);
            if (sb.Length == 0)
                sb.AppendLine("• ممتاز! جميع المكتبات والتعريفات الأساسية وفحوصات الاستقرار سليمة. راقب درجات الحرارة تحت الضغط من تبويب 'الحرارة والمستشعرات'.");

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
            _btnEnableAdvancedSensors.Visible = !s.UsingAdvancedSensors;

            // GPU Card
            _lblGpuTempBig.Text = s.GpuTempC.HasValue ? string.Format("{0:0.0} °C", s.GpuTempC.Value) : "غير متاح";
            _lblGpuTempBig.ForeColor = Theme.ColorForTemp(s.GpuTempC, false);
            List<string> gpuLines = new List<string>();
            if (!string.IsNullOrEmpty(s.GpuName)) gpuLines.Add(s.GpuName);
            if (s.GpuHotspotC.HasValue) gpuLines.Add("Hotspot: " + s.GpuHotspotC.Value + "°C");
            if (s.GpuLoadPercent.HasValue || s.GpuFanPercent.HasValue)
                gpuLines.Add(string.Format("الحمل: {0}% | المروحة: {1}%", s.GpuLoadPercent.HasValue ? s.GpuLoadPercent.Value.ToString("0") : "-", s.GpuFanPercent.HasValue ? s.GpuFanPercent.Value.ToString("0") : "-"));
            if (s.GpuVramUsedMB.HasValue && s.GpuVramTotalMB.HasValue)
                gpuLines.Add(string.Format("VRAM: {0}/{1} MB | {2}W", s.GpuVramUsedMB.Value, s.GpuVramTotalMB.Value, s.GpuPowerW.HasValue ? s.GpuPowerW.Value.ToString("0") : "-"));
            _lblGpuSub.Text = gpuLines.Count > 0 ? string.Join("\r\n", gpuLines.ToArray()) : "تأكد من تثبيت تعريف كرت الشاشة";

            // Motherboard Card
            _lblMoboTempBig.Text = s.MotherboardTempC.HasValue ? string.Format("{0:0.0} °C", s.MotherboardTempC.Value) : "غير مقروء";
            _lblMoboTempBig.ForeColor = Theme.ColorForTemp(s.MotherboardTempC, false);
            List<string> moboLines = new List<string>();
            if (!string.IsNullOrEmpty(s.MotherboardName)) moboLines.Add(s.MotherboardName);
            if (s.VrmTempC.HasValue) moboLines.Add("VRM MOS: " + s.VrmTempC.Value + "°C");
            if (s.ChipsetTempC.HasValue) moboLines.Add("Chipset: " + s.ChipsetTempC.Value + "°C");
            if (!s.MotherboardTempC.HasValue && !s.UsingAdvancedSensors)
                moboLines.Add("اضغط 'تفعيل المستشعرات المتقدمة' لقراءة شريحة SuperIO");
            _lblMoboSub.Text = string.Join("\r\n", moboLines.ToArray());

            // RAM Card
            _lblRamTempBig.Text = s.RamTempC.HasValue ? string.Format("{0:0.0} °C", s.RamTempC.Value) : string.Format("{0:0}% مستخدم", s.RamUsagePercent ?? 0);
            _lblRamTempBig.ForeColor = s.RamTempC.HasValue ? Theme.ColorForTemp(s.RamTempC, true) : (s.RamUsagePercent.HasValue && s.RamUsagePercent.Value >= 88 ? Theme.StatusWarn : Theme.StatusOk);
            List<string> ramLines = new List<string>();
            if (!string.IsNullOrEmpty(s.RamSummary)) ramLines.Add(s.RamSummary);
            ramLines.Add(string.Format("المستخدم: {0} / {1} GB ({2}%)", s.RamUsedGB, s.RamTotalGB, s.RamUsagePercent ?? 0));
            if (!s.RamTempC.HasValue)
                ramLines.Add(s.UsingAdvancedSensors ? "شرائح الرام لا تحتوي حساس حرارة SPD/TSOD" : "فعّل المستشعرات المتقدمة لحساس DDR4/DDR5");
            _lblRamSub.Text = string.Join("\r\n", ramLines.ToArray());

            // CPU + Storage Card
            _lblCpuTempBig.Text = s.CpuTempC.HasValue ? string.Format("{0:0.0} °C", s.CpuTempC.Value) : string.Format("{0:0}% حمل", s.CpuLoadPercent ?? 0);
            _lblCpuTempBig.ForeColor = s.CpuTempC.HasValue ? Theme.ColorForTemp(s.CpuTempC, false) : Theme.AccentOrange;
            List<string> cpuLines = new List<string>();
            if (!string.IsNullOrEmpty(s.CpuName)) cpuLines.Add(s.CpuName);
            cpuLines.Add(string.Format("حمل المعالج: {0}%", s.CpuLoadPercent.HasValue ? s.CpuLoadPercent.Value.ToString("0") : "-"));
            if (s.MaxStorageTempC.HasValue)
                cpuLines.Add(string.Format("أعلى حرارة SSD/NVMe: {0}°C", s.MaxStorageTempC.Value));
            _lblCpuSub.Text = string.Join("\r\n", cpuLines.ToArray());

            // Update Live Chart
            _tempChart.AddSample(s.GpuTempC, s.CpuTempC, s.MotherboardTempC, s.RamTempC);

            // Alerts box
            _txtThermalAlerts.Text = string.Join("\r\n\r\n", s.ThermalAlertsArabic.ToArray());

            // Detailed Sensors Grid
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
            if (s.AllReadings.Count == 0)
            {
                _dgvSensors.Rows.Add("النظام", "المستشعرات", "لم يتم اكتشاف مستشعرات WMI قياسية", "Info", "اضغط تفعيل المستشعرات المتقدمة", "System");
            }
        }

        private void EnableAdvancedSensorsAsync()
        {
            if (_isBusy) return;
            SetBusy(true, "جاري تحميل وتفعيل محرك LibreHardwareMonitorLib لمستشعرات اللوحة الأم والرام...");
            Task.Run(delegate
            {
                StringBuilder log = new StringBuilder();
                bool ok = _tempService.DownloadAndEnableAdvancedSensors(delegate(string msg)
                {
                    log.AppendLine(msg);
                    BeginInvoke(new Action(delegate { _lblGlobalStatus.Text = msg; }));
                });

                BeginInvoke(new Action(delegate
                {
                    SetBusy(false, ok ? "تم تفعيل مستشعرات اللوحة الأم والرام المتقدمة بنجاح!" : "تعذر تفعيل المستشعرات المتقدمة.");
                    MessageBox.Show(ok
                        ? "تم تفعيل محرك المستشعرات المتقدم (LibreHardwareMonitorLib) بنجاح!\r\nستظهر الآن قراءات اللوحة الأم (VRM/Chipset/Fans) وحساسات الرام DDR4/DDR5 تلقائياً."
                        : "تعذر التحميل تلقائياً (تحقق من الاتصال بالإنترنت).\r\nيمكنك وضع ملف LibreHardwareMonitorLib.dll يدوياً بجانب البرنامج وسيعمل تلقائياً.\r\n\r\nالتفاصيل:\r\n" + log.ToString(),
                        "محرك المستشعرات المتقدم", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    if (ok) RefreshTemperaturesAsync();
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
                int idx = _dgvErrors.Rows.Add(
                    e.Timestamp.ToString("MM-dd HH:mm"),
                    e.Category,
                    e.Severity,
                    e.ComponentOrApp,
                    e.FaultModuleOrCode,
                    e.DiagnosisArabic);
                _dgvErrors.Rows[idx].Tag = e;
                _dgvErrors.Rows[idx].Cells[2].Style.ForeColor = e.Severity == "حرج" ? Theme.StatusErr : (e.Severity == "تحذير" ? Theme.StatusWarn : Theme.AccentOrange);
                _dgvErrors.Rows[idx].Cells[2].Style.Font = Theme.FontBodyBold;
            }

            if (_dgvErrors.Rows.Count == 0)
            {
                _txtErrorDetail.Text = "ممتاز! لم يتم رصد أخطاء مطابقة لهذا الفلتر خلال آخر 14 يوم.";
            }
            else
            {
                _dgvErrors.Rows[0].Selected = true;
                ShowSelectedErrorDetails();
            }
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
            sb.AppendFormat("القطعة / التطبيق: {0}  |  الفئة: {1}  |  الوقت: {2}\r\n", e.ComponentOrApp, e.Category, e.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendFormat("الكود / الملف المسبب: {0} (Event ID: {1} - {2})\r\n", e.FaultModuleOrCode, e.EventId, e.Source);
            sb.AppendLine("----------------------------------------------------------------");
            sb.AppendLine("التشخيص: " + e.DiagnosisArabic);
            sb.AppendLine("الحل المقترح: " + e.RecommendedFixArabic);
            sb.AppendLine("----------------------------------------------------------------");
            sb.AppendLine("التفاصيل التقنية الخام:");
            string raw = e.RawDetails ?? "";
            if (raw.Length > 700) raw = raw.Substring(0, 700) + "...";
            sb.AppendLine(raw);
            _txtErrorDetail.Text = sb.ToString();
        }

        private void RefreshErrorsOnlyAsync()
        {
            if (_isBusy) return;
            SetBusy(true, "جاري إعادة فحص سجل أخطاء الويندوز والهاردوير...");
            Task.Run(delegate
            {
                List<DiagnosticErrorEntry> errs = _errorService.CollectAllDiagnosticErrors(14);
                BeginInvoke(new Action(delegate
                {
                    if (_lastScan == null) _lastScan = new FullScanResult();
                    _lastScan.Errors = errs;
                    BindErrorsGrid();
                    SetBusy(false, string.Format("تم تحديث سجل الأخطاء ({0} سجل).", errs.Count));
                }));
            });
        }

        private void RunRepairCommandAsync(string exe, string args, string label)
        {
            if (_isBusy) return;
            SetBusy(true, "جاري تشغيل: " + label + " (قد يستغرق عدة دقائق)...");
            _txtRepairLog.Clear();
            AppendLog(_txtRepairLog, "=== بدء " + label + " ===");

            Task.Run(delegate
            {
                int code = PackageInstallerService.RunProcess(exe, args, delegate(string line)
                {
                    AppendLog(_txtRepairLog, line);
                }, 900000);
                AppendLog(_txtRepairLog, string.Format("=== انتهت العملية (ExitCode={0}) ===", code));
                SetBusy(false, "انتهى " + label);
            });
        }

        private void ClearDirectXShaderCache()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string[] dirs = new string[] {
                    Path.Combine(local, "D3DSCache"),
                    Path.Combine(local, "NVIDIA", "DXCache"),
                    Path.Combine(local, "NVIDIA", "GLCache"),
                    Path.Combine(local, "AMD", "DxCache")
                };
                int deleted = 0;
                foreach (string d in dirs)
                {
                    if (!Directory.Exists(d)) continue;
                    foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                    {
                        try { File.Delete(f); deleted++; } catch { }
                    }
                }
                AppendLog(_txtRepairLog, string.Format("تم تنظيف {0} ملف من كاش DirectX / GPU Shaders (يساعد في حل كراش وتقطيع الشيدرز).", deleted));
                MessageBox.Show(string.Format("تم تنظيف {0} ملف كاش Shader بنجاح!", deleted), "تنظيف Shader Cache", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppendLog(_txtRepairLog, "خطأ أثناء التنظيف: " + ex.Message);
            }
        }

        private void BindRuntimesGrid()
        {
            if (_lastScan == null) return;
            _dgvRuntimes.Rows.Clear();
            foreach (RuntimeItem r in _lastScan.Runtimes)
            {
                bool shouldCheck = !r.IsInstalled && r.IsCriticalForGaming;
                int idx = _dgvRuntimes.Rows.Add(shouldCheck, r.Name, r.Category, r.IsInstalled ? "مثبت ✓" : "ناقص ✗", r.InstalledVersion, r.PurposeArabic);
                _dgvRuntimes.Rows[idx].Tag = r;
                _dgvRuntimes.Rows[idx].Cells[3].Style.ForeColor = Theme.ColorForStatus(r.Status);
                _dgvRuntimes.Rows[idx].Cells[3].Style.Font = Theme.FontBodyBold;
            }
        }

        private void InstallMissingRuntimesAsync()
        {
            if (_isBusy || _lastScan == null) return;
            List<RuntimeItem> queue = new List<RuntimeItem>();
            foreach (RuntimeItem r in _lastScan.Runtimes)
            {
                if (!r.IsInstalled && r.IsCriticalForGaming) queue.Add(r);
            }
            if (queue.Count == 0)
            {
                MessageBox.Show("جميع برامج ومكتبات الألعاب الضرورية مثبتة بالفعل على هذا الجهاز!", "مكتمل", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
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
            if (queue.Count == 0)
            {
                MessageBox.Show("قم بتحديد برنامج واحد على الأقل من عمود 'تثبيت'.", "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            ExecuteRuntimeQueueAsync(queue);
        }

        private void ExecuteRuntimeQueueAsync(List<RuntimeItem> queue)
        {
            SetBusy(true, string.Format("جاري تثبيت {0} برامج ألعاب ضرورية...", queue.Count));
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
                    BeginInvoke(new Action(delegate
                    {
                        _lblGlobalStatus.Text = string.Format("جاري تثبيت ({0}/{1}): {2}", step, queue.Count, item.Name);
                    }));

                    bool ok = _installerService.InstallRuntime(item, delegate(string msg) { AppendLog(_txtRuntimeLog, msg); });
                    if (ok) okCount++;

                    BeginInvoke(new Action(delegate { _pbRuntime.Value = step; }));
                }

                // Re-scan runtimes after install
                List<RuntimeItem> updated = _runtimeService.ScanGamingRuntimes();
                BeginInvoke(new Action(delegate
                {
                    if (_lastScan != null)
                    {
                        _lastScan.Runtimes = updated;
                        _lastScan.HealthScore = CalculateHealthScore(_lastScan);
                        BindDashboard();
                        BindRuntimesGrid();
                    }
                    SetBusy(false, string.Format("اكتمل التثبيت: نجح {0} من أصل {1}.", okCount, queue.Count));
                    MessageBox.Show(string.Format("اكتمل تثبيت برامج الألعاب!\r\nنجح: {0} / {1}\r\n(يفضل إعادة تشغيل الجهاز بعد الانتهاء)", okCount, queue.Count),
                        "نتيجة التثبيت", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }));
            });
        }

        private void DownloadOfflineUsbPackAsync()
        {
            if (_isBusy || _lastScan == null) return;
            SetBusy(true, "جاري تحميل حزمة الأوفلاين للألعاب إلى مجلد OfflinePackages على الفلاشة...");
            _txtRuntimeLog.Clear();
            _pbRuntime.Value = 0;

            Task.Run(delegate
            {
                int count = _installerService.DownloadOfflinePack(_lastScan.Runtimes,
                    delegate(string msg) { AppendLog(_txtRuntimeLog, msg); },
                    delegate(int cur, int tot)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _pbRuntime.Maximum = tot;
                            _pbRuntime.Value = Math.Min(cur, tot);
                        }));
                    });

                BeginInvoke(new Action(delegate
                {
                    SetBusy(false, string.Format("تم تجهيز {0} ملفات أوفلاين في OfflinePackages.", count));
                    MessageBox.Show(string.Format("تم تحميل وتجهيز {0} ملفات أوفلاين بنجاح داخل:\r\n{1}\r\nيمكنك الآن نسخ مجلد البرنامج على فلاشتك والتثبيت لأي عميل بدون إنترنت!", count, _installerService.OfflineFolderPath),
                        "حزمة الأوفلاين جاهزة", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }));
            });
        }

        private void BindDriversGrid()
        {
            if (_lastScan == null) return;
            _dgvDrivers.Rows.Clear();
            foreach (DriverItem d in _lastScan.Drivers)
            {
                string dtStr = d.DriverDate.HasValue ? d.DriverDate.Value.ToString("yyyy-MM-dd") : "-";
                string stStr = d.Status == CheckStatus.Ok ? "سليم ✓" : (d.Status == CheckStatus.Warning ? "تحديث مقترح" : (d.Status == CheckStatus.Info ? "ملاحظة" : "خطأ / ناقص ✗"));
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
                    try { Process.Start(d.OfficialDownloadUrl); } catch { }
                    return;
                }
            }
            MessageBox.Show("لم يتم العثور على رابط مباشر لهذه القطعة، يمكنك استخدام بحث Windows Update.", "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void SearchWindowsUpdateDriversAsync(bool firmwareOnly)
        {
            if (_isBusy) return;
            TextBox targetLog = firmwareOnly ? _txtBiosLog : _txtDriverLog;
            targetLog.Clear();
            SetBusy(true, firmwareOnly ? "جاري فحص تحديثات BIOS/UEFI الرسمية عبر Windows Update..." : "جاري البحث عن التعريفات الرسمية في Windows Update...");

            Task.Run(delegate
            {
                List<WindowsUpdateDriverItem> list = _driverService.SearchWindowsUpdateDrivers(firmwareOnly, delegate(string m) { AppendLog(targetLog, m); });
                foreach (WindowsUpdateDriverItem u in list)
                {
                    AppendLog(targetLog, string.Format("  • [{0}] {1} ({2} MB)", u.DriverClass, u.Title, u.SizeMB));
                }
                if (list.Count == 0)
                {
                    AppendLog(targetLog, firmwareOnly
                        ? "لا يوجد تحديث BIOS/UEFI متاح عبر Windows Update لهذه اللوحة — استخدم زر 'فتح صفحة BIOS الرسمية للوحة الأم' لتحميل آخر إصدار وتفليشه بالفلاشة."
                        : "لا توجد تعريفات ناقصة معلّقة في Windows Update.");
                }
                SetBusy(false, string.Format("اكتمل بحث Windows Update ({0} نتائج).", list.Count));
            });
        }

        private void InstallWindowsUpdateDriversAsync(bool firmwareOnly)
        {
            if (_isBusy) return;
            TextBox targetLog = firmwareOnly ? _txtBiosLog : _txtDriverLog;
            targetLog.Clear();
            SetBusy(true, firmwareOnly ? "جاري تثبيت تحديث BIOS/UEFI الرسمي..." : "جاري تحميل وتثبيت التعريفات الرسمية عبر Windows Update...");

            Task.Run(delegate
            {
                bool ok = _driverService.InstallWindowsUpdateDrivers(firmwareOnly, delegate(string m) { AppendLog(targetLog, m); });
                BeginInvoke(new Action(delegate
                {
                    SetBusy(false, ok ? "انتهت عملية التحديث عبر Windows Update." : "لم تكتمل العملية — راجع السجل.");
                    if (!firmwareOnly) RunFullScanAsync();
                }));
            });
        }

        private void BindBiosPanel()
        {
            if (_lastScan == null || _lastScan.Bios == null) return;
            BiosInfo b = _lastScan.Bios;

            _dgvBiosInfo.Rows.Clear();
            _dgvBiosInfo.Rows.Add("الشركة المصنعة للوحة الأم", b.Manufacturer);
            _dgvBiosInfo.Rows.Add("موديل اللوحة الأم (Model)", b.MotherboardModel);
            _dgvBiosInfo.Rows.Add("إصدار اللوحة (Revision)", b.MotherboardVersion);
            _dgvBiosInfo.Rows.Add("إصدار الـ BIOS الحالي", b.BiosVersion);
            _dgvBiosInfo.Rows.Add("تاريخ إصدار الـ BIOS", b.ReleaseDate.HasValue ? string.Format("{0} (عمره {1} يوم)", b.ReleaseDate.Value.ToString("yyyy-MM-dd"), b.AgeDays) : "غير معروف");
            _dgvBiosInfo.Rows.Add("وضع الإقلاع (Boot Mode)", b.IsUefi ? "UEFI (سليم)" : "Legacy BIOS (قديم)");
            _dgvBiosInfo.Rows.Add("Secure Boot", b.SecureBootState);
            _dgvBiosInfo.Rows.Add("TPM 2.0", b.TpmState);

            int blRow = _dgvBiosInfo.Rows.Add("أمان BitLocker قبل التحديث", b.BitLockerDetails);
            _dgvBiosInfo.Rows[blRow].Cells[1].Style.ForeColor = b.IsBitLockerEnabled ? Theme.StatusErr : Theme.StatusOk;

            _txtBiosWarnings.Text = string.Join("\r\n\r\n", b.WarningsArabic.ToArray());
            _txtBiosGuide.Text = string.Format("أداة التفليش الرسمية: {0}\r\nمفتاح الدخول: {1}\r\n\r\n{2}",
                b.FlashToolName, b.FlashKeyHint, b.FlashStepsArabic);
        }

        private void PopulateUsbDrives()
        {
            _cmbUsbDrives.Items.Clear();
            List<DriveInfo> drives = _biosService.GetRemovableUsbDrives();
            foreach (DriveInfo d in drives)
            {
                double gb = Math.Round(d.TotalSize / (1024.0 * 1024.0 * 1024.0), 1);
                _cmbUsbDrives.Items.Add(string.Format("{0} ({1} - {2} GB - {3})", d.RootDirectory.FullName, string.IsNullOrEmpty(d.VolumeLabel) ? "USB" : d.VolumeLabel, gb, d.DriveFormat));
            }
            if (_cmbUsbDrives.Items.Count > 0) _cmbUsbDrives.SelectedIndex = 0;
            else _cmbUsbDrives.Items.Add("لا توجد فلاشة USB متصلة");
            if (_cmbUsbDrives.SelectedIndex < 0) _cmbUsbDrives.SelectedIndex = 0;
        }

        private void RunPrepareBiosUsb()
        {
            if (string.IsNullOrEmpty(_txtBiosFile.Text))
            {
                MessageBox.Show("اختر أولاً ملف الـ BIOS المحمّل من موقع الشركة الأم.", "تجهيز الفلاشة", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string sel = _cmbUsbDrives.SelectedItem as string;
            if (string.IsNullOrEmpty(sel) || sel.StartsWith("لا توجد"))
            {
                MessageBox.Show("قم بتوصيل فلاشة USB (يفضل FAT32) ثم اضغط 'تحديث الفلاشات'.", "تجهيز الفلاشة", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string usbRoot = sel.Substring(0, 3);
            try
            {
                string msg = _biosService.PrepareBiosUsb(_txtBiosFile.Text, usbRoot);
                AppendLog(_txtBiosLog, msg);
                MessageBox.Show(msg, "تجهيز فلاشة الـ BIOS", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppendLog(_txtBiosLog, "فشل تجهيز الفلاشة: " + ex.Message);
                MessageBox.Show("فشل تجهيز الفلاشة: " + ex.Message, "خطأ", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // =====================================================================
        // PAGE 6: BOOT & BSOD RESCUE (WORKS IN WINPE BOOT MODE & LIVE WINDOWS)
        // =====================================================================
        private void BuildBootRescuePage()
        {
            Panel page = CreatePageContainer("إنقاذ البوت والشاشة الزرقاء (Boot & BSOD Rescue)",
                "فحص أسباب الشاشة الزرقاء أوفلاين من قرص الويندوز المتوقف، تعطيل التعريفات المسببة للكراش، وإصلاح ملفات الإقلاع UEFI/BCD والتحديثات");

            // Target Windows Drive Selection Bar
            FlowLayoutPanel targetBar = new FlowLayoutPanel();
            targetBar.Dock = DockStyle.Top;
            targetBar.Height = 46;
            targetBar.FlowDirection = FlowDirection.RightToLeft;

            Label lblTgt = new Label();
            lblTgt.Text = "قرص الويندوز المستهدف:";
            lblTgt.Font = Theme.FontBodyBold;
            lblTgt.ForeColor = Theme.AccentCyan;
            lblTgt.AutoSize = true;
            lblTgt.Padding = new Padding(6, 9, 0, 0);

            _cmbOfflineTargets = new ComboBox();
            _cmbOfflineTargets.Width = 430;
            _cmbOfflineTargets.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbOfflineTargets.BackColor = Theme.BgElevated;
            _cmbOfflineTargets.ForeColor = Theme.TextPrimary;
            _cmbOfflineTargets.SelectedIndexChanged += delegate { ScanSelectedTargetBsodsAsync(); };

            Button btnRescanDrives = Theme.CreateActionButton("تحديث الأقراص", Theme.BgElevated, 120, 34);
            btnRescanDrives.Click += delegate { RefreshOfflineWindowsTargets(); };

            Button btnOpenCmd = Theme.CreateActionButton("موجه الأوامر (CMD)", Theme.BgElevated, 140, 34);
            btnOpenCmd.Click += delegate { try { Process.Start("cmd.exe"); } catch { } };

            Button btnReboot = Theme.CreateActionButton("إعادة تشغيل الجهاز", Theme.StatusErr, 145, 34);
            btnReboot.Click += delegate
            {
                if (MessageBox.Show("هل تريد إعادة تشغيل الجهاز الآن؟", BrandAssets.BrandName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    try { Process.Start("wpeutil.exe", "reboot"); }
                    catch { try { Process.Start("shutdown.exe", "/r /t 0"); } catch { } }
                }
            };

            targetBar.Controls.Add(lblTgt);
            targetBar.Controls.Add(_cmbOfflineTargets);
            targetBar.Controls.Add(btnRescanDrives);
            targetBar.Controls.Add(btnOpenCmd);
            targetBar.Controls.Add(btnReboot);

            // 1-Click Boot & BSOD Repair Toolbar
            FlowLayoutPanel repairActions = new FlowLayoutPanel();
            repairActions.Dock = DockStyle.Top;
            repairActions.Height = 48;
            repairActions.FlowDirection = FlowDirection.RightToLeft;
            repairActions.Padding = new Padding(0, 2, 0, 6);

            Button btnFixBcd = Theme.CreateActionButton("إصلاح الإقلاع (UEFI / BCD)", Theme.AccentCyan, 190, 36);
            btnFixBcd.Click += delegate { RunBootRepairActionAsync("BCD"); };

            Button btnRevertUpd = Theme.CreateActionButton("إلغاء تحديثات ويندوز المعلّقة (DISM)", Theme.AccentOrange, 235, 36);
            btnRevertUpd.Click += delegate { RunBootRepairActionAsync("REVERT"); };

            Button btnOffSfc = Theme.CreateActionButton("إصلاح ملفات النظام أوفلاين (SFC)", Theme.AccentTeal, 215, 36);
            btnOffSfc.Click += delegate { RunBootRepairActionAsync("SFC"); };

            Button btnChkdsk = Theme.CreateActionButton("إصلاح أخطاء القرص (CHKDSK)", Theme.AccentPurple, 195, 36);
            btnChkdsk.Click += delegate { RunBootRepairActionAsync("CHKDSK"); };

            Button btnSafeOn = Theme.CreateActionButton("تفعيل الوضع الآمن", Theme.StatusWarn, 130, 36);
            btnSafeOn.Click += delegate { RunBootRepairActionAsync("SAFE_ON"); };

            Button btnSafeOff = Theme.CreateActionButton("إلغاء الوضع الآمن", Theme.StatusOk, 125, 36);
            btnSafeOff.Click += delegate { RunBootRepairActionAsync("SAFE_OFF"); };

            repairActions.Controls.Add(btnFixBcd);
            repairActions.Controls.Add(btnRevertUpd);
            repairActions.Controls.Add(btnOffSfc);
            repairActions.Controls.Add(btnChkdsk);
            repairActions.Controls.Add(btnSafeOn);
            repairActions.Controls.Add(btnSafeOff);

            // Bottom Split: Selected BSOD Details + Repair Execution Console
            TableLayoutPanel bottomSplit = new TableLayoutPanel();
            bottomSplit.Dock = DockStyle.Bottom;
            bottomSplit.Height = 168;
            bottomSplit.ColumnCount = 2;
            bottomSplit.RowCount = 1;
            bottomSplit.Padding = new Padding(0, 8, 0, 0);
            bottomSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            bottomSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

            _txtBsodDetail = new TextBox();
            _txtBsodDetail.Multiline = true;
            _txtBsodDetail.ReadOnly = true;
            _txtBsodDetail.ScrollBars = ScrollBars.Vertical;
            _txtBsodDetail.Dock = DockStyle.Fill;
            _txtBsodDetail.BackColor = Theme.BgCard;
            _txtBsodDetail.ForeColor = Theme.TextPrimary;
            _txtBsodDetail.Font = Theme.FontBody;
            _txtBsodDetail.Text = "اختر أي سجل شاشة زرقاء (BSOD) من الجدول لعرض التشخيص التفصيلي وخطوات الإصلاح...";

            _txtBootRescueLog = new TextBox();
            _txtBootRescueLog.Multiline = true;
            _txtBootRescueLog.ReadOnly = true;
            _txtBootRescueLog.ScrollBars = ScrollBars.Vertical;
            _txtBootRescueLog.Dock = DockStyle.Fill;
            _txtBootRescueLog.BackColor = Color.FromArgb(9, 13, 20);
            _txtBootRescueLog.ForeColor = Theme.AccentCyan;
            _txtBootRescueLog.Font = Theme.FontMono;
            _txtBootRescueLog.Text = "سجل أدوات الإنقاذ وإصلاح البوت...";

            bottomSplit.Controls.Add(_txtBsodDetail, 0, 0);
            bottomSplit.Controls.Add(_txtBootRescueLog, 1, 0);

            // Middle Split: Left = Recent 3rd-Party .sys Drivers (Disable faulty BSOD driver), Right = Offline BSOD & Minidump Table
            TableLayoutPanel midSplit = new TableLayoutPanel();
            midSplit.Dock = DockStyle.Fill;
            midSplit.ColumnCount = 2;
            midSplit.RowCount = 1;
            midSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
            midSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));

            // Left panel: Offline 3rd-party .sys drivers
            Panel drvPanel = Theme.CreateCardPanel();
            drvPanel.Dock = DockStyle.Fill;
            drvPanel.Margin = new Padding(0, 0, 8, 0);

            Panel drvHeader = new Panel();
            drvHeader.Dock = DockStyle.Top;
            drvHeader.Height = 36;

            Label lblDrvT = new Label();
            lblDrvT.Text = "أحدث تعريفات الطرف الثالث (.sys) — تعطيل المسبب للكراش:";
            lblDrvT.Font = Theme.FontBodyBold;
            lblDrvT.ForeColor = Theme.StatusWarn;
            lblDrvT.Dock = DockStyle.Fill;
            lblDrvT.TextAlign = ContentAlignment.MiddleRight;

            Button btnToggleSys = Theme.CreateActionButton("تعطيل / تفعيل المحدد", Theme.StatusErr, 140, 30);
            btnToggleSys.Dock = DockStyle.Left;
            btnToggleSys.Click += delegate { ToggleSelectedOfflineDriver(); };

            drvHeader.Controls.Add(lblDrvT);
            drvHeader.Controls.Add(btnToggleSys);

            _dgvOfflineDrivers = new DataGridView();
            _dgvOfflineDrivers.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvOfflineDrivers);
            _dgvOfflineDrivers.ReadOnly = true;
            _dgvOfflineDrivers.Columns.Add("odFile", "الملف (.sys)");
            _dgvOfflineDrivers.Columns.Add("odComp", "الشركة");
            _dgvOfflineDrivers.Columns.Add("odDate", "التاريخ");
            _dgvOfflineDrivers.Columns.Add("odSt", "الحالة");
            _dgvOfflineDrivers.Columns[0].FillWeight = 32;
            _dgvOfflineDrivers.Columns[1].FillWeight = 30;
            _dgvOfflineDrivers.Columns[2].FillWeight = 22;
            _dgvOfflineDrivers.Columns[3].FillWeight = 16;

            drvPanel.Controls.Add(_dgvOfflineDrivers);
            drvPanel.Controls.Add(drvHeader);

            // Right panel: BSOD & Offline Evtx findings
            Panel bsodPanel = Theme.CreateCardPanel();
            bsodPanel.Dock = DockStyle.Fill;

            Label lblBsodT = new Label();
            lblBsodT.Text = "سجل الشاشة الزرقاء (Minidump & Offline System.evtx):";
            lblBsodT.Font = Theme.FontBodyBold;
            lblBsodT.ForeColor = Theme.AccentCyan;
            lblBsodT.Dock = DockStyle.Top;
            lblBsodT.Height = 32;
            lblBsodT.TextAlign = ContentAlignment.MiddleRight;

            _dgvBsods = new DataGridView();
            _dgvBsods.Dock = DockStyle.Fill;
            Theme.StyleGrid(_dgvBsods);
            _dgvBsods.ReadOnly = true;
            _dgvBsods.Columns.Add("bsTime", "الوقت");
            _dgvBsods.Columns.Add("bsCode", "Stop Code");
            _dgvBsods.Columns.Add("bsName", "اسم الخطأ");
            _dgvBsods.Columns.Add("bsDiag", "التشخيص السريع");
            _dgvBsods.Columns[0].FillWeight = 16;
            _dgvBsods.Columns[1].FillWeight = 16;
            _dgvBsods.Columns[2].FillWeight = 24;
            _dgvBsods.Columns[3].FillWeight = 44;
            _dgvBsods.SelectionChanged += delegate { ShowSelectedBsodDetail(); };

            bsodPanel.Controls.Add(_dgvBsods);
            bsodPanel.Controls.Add(lblBsodT);

            midSplit.Controls.Add(drvPanel, 0, 0);
            midSplit.Controls.Add(bsodPanel, 1, 0);

            page.Controls.Add(midSplit);
            page.Controls.Add(bottomSplit);
            page.Controls.Add(repairActions);
            page.Controls.Add(targetBar);
            page.Controls.SetChildIndex(midSplit, 0);
        }

        private void RefreshOfflineWindowsTargets()
        {
            _cmbOfflineTargets.Items.Clear();
            List<OfflineWindowsTarget> targets = _bootService.DetectWindowsTargets();
            foreach (OfflineWindowsTarget t in targets)
            {
                _cmbOfflineTargets.Items.Add(t);
            }
            if (_cmbOfflineTargets.Items.Count > 0)
            {
                _cmbOfflineTargets.SelectedIndex = 0;
            }
            else
            {
                _txtBsodDetail.Text = "لم يتم العثور على قرص يحتوي على نظام Windows (تأكد من توصيل القرص أو تحميل تعريف VMD/RAID في حالة عدم ظهوره).";
            }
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
                        _dgvBsods.Rows[idx].Cells[1].Style.Font = Theme.FontBodyBold;
                    }
                    if (_dgvBsods.Rows.Count > 0)
                    {
                        _dgvBsods.Rows[0].Selected = true;
                        ShowSelectedBsodDetail();
                    }
                    else
                    {
                        _txtBsodDetail.Text = "لم يتم رصد ملفات Minidump أو أحداث شاشة زرقاء (BSOD) مسجلة على القرص " + t.DriveRoot;
                    }

                    _dgvOfflineDrivers.Rows.Clear();
                    foreach (OfflineDriverFile d in drivers)
                    {
                        int idx = _dgvOfflineDrivers.Rows.Add(d.FileName, d.Company, d.LastModified.ToString("yyyy-MM-dd"), d.IsDisabled ? "معطّل" : "نشط");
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
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("رمز الشاشة الزرقاء: {0} ({1})  |  المصدر: {2}  |  الوقت: {3}\r\n", b.StopCode, b.StopName, b.SourceType, b.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendFormat("الملف / الحدث: {0}\r\n", b.FileOrEvent);
            sb.AppendLine("----------------------------------------------------------------");
            sb.AppendLine("السبب المحتمل: " + b.DiagnosisArabic);
            sb.AppendLine("خطوات الإصلاح: " + b.FixStepsArabic);
            _txtBsodDetail.Text = sb.ToString();
        }

        private void ToggleSelectedOfflineDriver()
        {
            if (_dgvOfflineDrivers.SelectedRows.Count == 0) return;
            OfflineDriverFile d = _dgvOfflineDrivers.SelectedRows[0].Tag as OfflineDriverFile;
            if (d == null) return;

            string action = d.IsDisabled ? "إعادة تفعيل" : "تعطيل";
            if (MessageBox.Show(string.Format("هل تريد {0} التعريف {1} ({2})؟", action, d.FileName, d.Company),
                BrandAssets.BrandName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            string res = _bootService.ToggleDriverDisabled(d);
            AppendLog(_txtBootRescueLog, res);
            ScanSelectedTargetBsodsAsync();
        }

        private void RunBootRepairActionAsync(string mode)
        {
            if (_isBusy) return;
            OfflineWindowsTarget t = _cmbOfflineTargets.SelectedItem as OfflineWindowsTarget;
            if (t == null && mode != "SAFE_ON" && mode != "SAFE_OFF")
            {
                MessageBox.Show("اختر أولاً قرص الويندوز المستهدف.", BrandAssets.BrandName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SetBusy(true, "جاري تنفيذ عملية الإنقاذ والإصلاح...");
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

                SetBusy(false, "اكتملت عملية الإنقاذ — راجع السجل بالأسفل.");
            });
        }

        private void ExportReport()
        {
            if (_lastScan == null) return;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "حفظ تقرير صيانة جهاز الألعاب — ULTRA PC GAMERS";
                sfd.Filter = "HTML Report (*.html)|*.html";
                sfd.InitialDirectory = _reportService.DefaultReportsFolder;
                sfd.FileName = string.Format("UltraPCGamers_Report_{0}.html", DateTime.Now.ToString("yyyyMMdd_HHmm"));
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        string path = _reportService.ExportHtmlReport(_lastScan, _lastTemps, sfd.FileName);
                        Process.Start(path);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("تعذر حفظ التقرير: " + ex.Message, "خطأ", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void AppendLog(TextBox box, string line)
        {
            if (box.InvokeRequired)
            {
                box.BeginInvoke(new Action(delegate { AppendLog(box, line); }));
                return;
            }
            box.AppendText(string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), line));
        }
    }
}
