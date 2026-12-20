using System;

namespace GamingPCDoctor.UI
{
    public static class L
    {
        public static bool IsArabic = true;

        public static string T(string ar, string en)
        {
            return IsArabic ? ar : en;
        }
    }
}
