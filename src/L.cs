using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace RobloxHub
{
    // La langue de l'app. Les textes sont écrits en français dans le code ; English.txt donne, pour chacun, sa traduction.
    // Un texte coupé par une valeur est traduit morceau par morceau : « "« " + nom + " » est déjà ouvert." » a deux lignes.
    static class L
    {
        static Dictionary<string, string> words;
        public static bool En { get { return words != null; } }

        public static void Set(string lang) { words = lang == "en" ? words ?? Read() : null; }

        // Le texte dans la langue choisie. Un texte sans traduction reste en français.
        public static string T(string s) { var w = words; string r; return w != null && w.TryGetValue(s, out r) ? r : s; }

        // « il y a 5 min », « 5 min ago » : l'ordre change d'une langue à l'autre.
        public static string Ago(string span) { return En ? span + " ago" : "il y a " + span; }

        // Première ouverture : la langue de Windows. Tout sauf le français passe en anglais.
        public static string Usual { get { return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en"; } }

        public static Dictionary<string, string> Read()
        {
            var d = new Dictionary<string, string>();
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("English.txt"), Encoding.UTF8))
                for (string l; (l = r.ReadLine()) != null;) { int i = l.IndexOf('\t'); if (i > 0) d[Plain(l.Substring(0, i))] = Plain(l.Substring(i + 1)); }
            return d;
        }

        public static System.Globalization.CultureInfo Culture { get { return System.Globalization.CultureInfo.GetCultureInfo(En ? "en-US" : "fr-FR"); } }

        static string Plain(string s) { return s.Replace("\\n", "\n").Replace("\\\"", "\""); }
    }
}
