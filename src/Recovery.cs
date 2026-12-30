using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace RobloxHub
{
    // Après une erreur imprévue : on la note, puis on relance l'app plutôt que de laisser les instances sans protection.
    static class Recovery
    {
        public const string Arg = "--reprise";
        const int MaxInRow = 3;
        static readonly Stopwatch life = Stopwatch.StartNew();
        static readonly object gate = new object();
        static int inRow, recent; static double firstRecent; static bool gone;

        public static string File { get { return Path.Combine(Cfg.Dir, "erreurs.txt"); } }
        // Arguments à redonner à l'app relancée (pause, fenêtre ouverte ou non).
        public static Func<string> Keep = () => "--tray";
        public static Action Before = delegate { };

        public static void Note(string where, Exception e)
        {
            lock (gate)
                try
                {
                    Directory.CreateDirectory(Cfg.Dir);
                    if (System.IO.File.Exists(File) && new FileInfo(File).Length > 200000) System.IO.File.Delete(File);
                    System.IO.File.AppendAllText(File, DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss") + "  version " + Updater.Name(Updater.Mine) + "  " + where + "\r\n" + e + "\r\n\r\n", new UTF8Encoding(false));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
        }

        // previous : combien de relances d'affilée ont déjà eu lieu (0 au démarrage normal).
        public static void Guard(bool core, int previous)
        {
            inRow = previous;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Note(L.T("erreur fatale"), e.ExceptionObject as Exception); if (core) Again(); Process.GetCurrentProcess().Kill(); };
        }

        // Erreur dans une action isolée : l'app continue. Si elles s'enchaînent, c'est qu'elle est cassée : on relance.
        public static bool Minor(string where, Exception e)
        {
            double now = life.Elapsed.TotalSeconds;
            if (now - firstRecent > 60) { firstRecent = now; recent = 0; }
            if (++recent <= 3) Note(where, e);
            return recent <= 20;
        }

        public static void Again()
        {
            lock (gate)
            {
                if (gone) return;
                gone = true;
                try { Before(); } catch (Exception) { }
                int n = life.Elapsed.TotalSeconds > 60 ? 1 : inRow + 1;
                if (n > MaxInRow) return; // plante dès le démarrage : inutile d'insister
                try { Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, Arg + " " + n + " " + Keep()) { UseShellExecute = false }); }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
    }
}
