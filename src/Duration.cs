using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace RobloxHub
{
    // Durées tapées à la main : « 15 », « 12:30 », « 90 s », « 1h30 »… Tout est exprimé en minutes.
    static class Duration
    {
        // clockHours : « 1:30 » vaut 1 h 30 (rappel) au lieu de 1 min 30 (minuteur).
        public static double? Parse(string text, bool clockHours)
        {
            string s = Regex.Replace((text ?? "").ToLowerInvariant().Replace(',', '.'), @"\s+", "");
            s = Regex.Replace(s, "heures?", "h");
            s = Regex.Replace(s, "minutes?|min|mn", "m");
            s = Regex.Replace(s, "secondes?|sec", "s");
            const string n = @"(\d{1,5}(?:\.\d{1,4})?)", two = @"([0-5]?\d)";
            double[] v;
            if (Match(s, "^" + n + "m?$", out v)) return v[0];
            if (Match(s, "^" + n + "s$", out v)) return v[0] / 60;
            if (Match(s, "^" + n + "h$", out v)) return v[0] * 60;
            if (Match(s, @"^(\d{1,3})h" + two + "m?$", out v)) return v[0] * 60 + v[1];
            if (Match(s, @"^(\d{1,5})m" + two + "s?$", out v)) return v[0] + v[1] / 60;
            if (Match(s, @"^(\d{1,3})h" + two + "m" + two + "s?$", out v)) return v[0] * 60 + v[1] + v[2] / 60;
            if (Match(s, @"^(\d{1,3}):" + two + ":" + two + "$", out v)) return v[0] * 60 + v[1] + v[2] / 60;
            if (Match(s, @"^(\d{1,5}):" + two + "$", out v)) return clockHours ? v[0] * 60 + v[1] : v[0] + v[1] / 60;
            return null;
        }

        static bool Match(string s, string pattern, out double[] v)
        {
            // ECMAScript : \d ne reconnaît que 0 à 9, pas les chiffres des autres écritures.
            var m = Regex.Match(s, pattern, RegexOptions.ECMAScript); v = new double[3];
            for (int i = 1; i < m.Groups.Count && m.Success; i++) v[i - 1] = double.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
            return m.Success;
        }

        // À la seconde près sous une heure, à la minute au-delà : ce qui est affiché est toujours ce qui est réglé.
        public static double Snap(double min, double lo, double hi)
        {
            if (!(min >= lo)) min = lo;
            if (min > hi) min = hi;
            return min >= 60 ? Math.Round(min) : Math.Round(Math.Round(min * 60) / 60, 4);
        }

        public static string Text(double min)
        {
            int s = (int)Math.Round(min * 60), m = s / 60, r = s % 60;
            if (m >= 60) return m / 60 + " h" + (m % 60 == 0 ? "" : " " + (m % 60).ToString("00"));
            return r == 0 ? m + " min" : m == 0 ? r + " s" : m + " min " + r.ToString("00");
        }

        public static string Wire(double min) { return min.ToString("0.####", CultureInfo.InvariantCulture); }
        public static double Unwire(string s, double fallback) { double v; return double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : fallback; }
    }
}
