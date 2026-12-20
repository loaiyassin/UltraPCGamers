using System;
using System.Net;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using GamingPCDoctor.Services;
using GamingPCDoctor.UI;

namespace GamingPCDoctor
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch { }

            if (args != null)
            {
                foreach (string a in args)
                {
                    if (string.Equals(a, "--bootmode", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "/boot", StringComparison.OrdinalIgnoreCase))
                    {
                        BootRescueService.ForceBootModeFlag = true;
                    }
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show("حدث خطأ غير متوقع:\r\n" + e.Exception.Message, BrandAssets.BrandName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            Application.Run(new MainForm());
        }
    }
}
