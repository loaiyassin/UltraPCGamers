using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace GamingPCDoctor.UI
{
    public static class BrandAssets
    {
        public const string BrandName = "ULTRA PC GAMERS";
        public const string BrandTaglineArabic = "منظومة الفحص واختبار الأداء والإنقاذ لأجهزة الألعاب";
        public const string BrandTaglineEnglish = "Gaming PC Diagnostics, Benchmark & Boot Rescue Suite";
        public const string BrandWebsiteUrl = "https://ultrapcgamers.com/";
        public const string BrandWebsite = "ultrapcgamers.com";
        public const string BrandPhone = "+971 56 510 4010";
        public const string AppVersion = "v2.5 Portable & Boot Edition";

        private static Image _cachedLogo;
        private static Icon _cachedIcon;
        private static string _cachedLogoBase64;

        public static Image GetLogoMark()
        {
            if (_cachedLogo != null) return _cachedLogo;
            try
            {
                byte[] bytes = ReadEmbeddedResource("ultra_logo_mark.png");
                if (bytes != null && bytes.Length > 0)
                {
                    MemoryStream ms = new MemoryStream(bytes);
                    _cachedLogo = Image.FromStream(ms);
                    return _cachedLogo;
                }
            }
            catch { }
            return null;
        }

        public static Icon GetAppIcon()
        {
            if (_cachedIcon != null) return _cachedIcon;
            try
            {
                byte[] bytes = ReadEmbeddedResource("ultra_icon.ico");
                if (bytes != null && bytes.Length > 0)
                {
                    using (MemoryStream ms = new MemoryStream(bytes))
                    {
                        _cachedIcon = new Icon(ms);
                        return _cachedIcon;
                    }
                }
            }
            catch { }
            return null;
        }

        public static string GetLogoBase64DataUri()
        {
            if (!string.IsNullOrEmpty(_cachedLogoBase64)) return _cachedLogoBase64;
            try
            {
                byte[] bytes = ReadEmbeddedResource("ultra_logo_mark.png");
                if (bytes != null && bytes.Length > 0)
                {
                    _cachedLogoBase64 = "data:image/png;base64," + Convert.ToBase64String(bytes);
                    return _cachedLogoBase64;
                }
            }
            catch { }
            return "";
        }

        private static byte[] ReadEmbeddedResource(string fileName)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string[] names = asm.GetManifestResourceNames();
            foreach (string n in names)
            {
                if (n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
                {
                    using (Stream s = asm.GetManifestResourceStream(n))
                    {
                        if (s == null) return null;
                        using (MemoryStream ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            return ms.ToArray();
                        }
                    }
                }
            }
            return null;
        }
    }
}
