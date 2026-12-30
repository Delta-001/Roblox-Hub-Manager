using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace RobloxHub
{
    class Stay { public string Universe, Place; public DateTime At; }

    // Suit le journal local de Roblox pour repérer une déconnexion, le compte connecté et le jeu rejoint. Lecture seule, hors de la boucle principale.
    class LogWatch
    {
        const string Reason = "setting replicator disconnect reason to ";
        const string Accepted = "[DFLog::NetworkClient] Connection accepted from";
        const string Join = "[FLog::GameJoinLoadTime] Report game_join_loadtime:";
        const int Tail = 2000000;

        readonly uint pid;
        readonly string handle;
        string path;
        long pos;
        int tries, busy;
        string news; volatile string account; volatile Stay stay;

        // Numéro du compte Roblox, null tant qu'il est inconnu.
        public string Account { get { return account; } }
        // Le jeu où est ce Roblox, et depuis quand. null tant qu'il est inconnu.
        public Stay Where { get { return stay; } }

        LogWatch(uint p, IntPtr h) { pid = p; handle = "windowHandle=0x" + h.ToInt64().ToString("x"); }

        public static LogWatch For(uint pid, IntPtr h) { return new LogWatch(pid, h); }

        static FileStream OpenShared(string f) { return new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }

        // Lecture par blocs de 32 Ko : ces journaux dépassent vite 10 Mo. Renvoie les octets lus, arrêtés à une fin de ligne.
        static long Scan(FileStream s, long from, long max, Func<string, bool> stop)
        {
            s.Position = Math.Max(0, from);
            var buf = new byte[32768]; int keep = 0; long done = 0;
            while (done < max)
            {
                int n = s.Read(buf, keep, buf.Length - keep);
                if (n <= 0) break;
                int len = keep + n, end = len;
                while (end > 0 && buf[end - 1] != 10) end--;
                if (end == 0) { if (len < buf.Length) { keep = len; continue; } end = len; }
                done += end;
                if (stop(Encoding.UTF8.GetString(buf, 0, end))) return done;
                keep = len - end;
                Buffer.BlockCopy(buf, end, buf, 0, keep);
            }
            return done;
        }

        bool Mine(FileStream s)
        {
            bool found = false;
            Func<string, bool> look = x => found = x.IndexOf(handle, StringComparison.Ordinal) >= 0;
            Scan(s, 0, 3000000, look);
            if (!found) Scan(s, s.Length - Tail, Tail, look);
            if (!found) Scan(s, 3000000, s.Length, look);
            return found;
        }

        void Locate()
        {
            DateTime start;
            using (var p = Process.GetProcessById((int)pid)) start = p.StartTime.ToUniversalTime();
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");
            var near = new List<KeyValuePair<double, string>>();
            foreach (string f in Directory.GetFiles(dir, "*_Player_*_last.log"))
            {
                string n = Path.GetFileName(f); string[] q = n.Split('_'); DateTime t;
                if (n.Contains("CrashHandler") || q.Length < 2) continue;
                if (!DateTime.TryParseExact(q[1], "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) continue;
                double d = Math.Abs((t - start).TotalSeconds);
                if (d < 90) near.Add(new KeyValuePair<double, string>(d, f));
            }
            near.Sort((a, b) => a.Key.CompareTo(b.Key));
            // Plusieurs instances lancées ensemble : seul l'identifiant de fenêtre les départage.
            foreach (var c in near)
                using (var s = OpenShared(c.Value))
                {
                    if (!Mine(s)) continue;
                    // La taille donnée par le dossier est périmée tant que Roblox garde le fichier ouvert : seul le flux dit vrai.
                    path = c.Value; pos = Math.Max(0, s.Length - Tail);
                    Scan(s, 0, pos, x => { account = Player(x) ?? account; stay = Place(x) ?? stay; return false; });
                    return;
                }
        }

        // null : rien de neuf. "ok" : connectée à un serveur. Autre : complément de phrase sur la déconnexion.
        public string Poll()
        {
            if (Interlocked.Exchange(ref busy, 1) == 0)
                ThreadPool.QueueUserWorkItem(delegate { try { string e = Read(); if (e != null) Interlocked.Exchange(ref news, e); } finally { Interlocked.Exchange(ref busy, 0); } });
            return Interlocked.Exchange(ref news, null);
        }

        string Read()
        {
            try
            {
                if (path == null) { if (tries < 15) { tries++; Locate(); } if (path == null) return null; }
                using (var s = OpenShared(path))
                {
                    if (s.Length < pos) pos = 0;
                    if (s.Length == pos) return null;
                    if (s.Length - pos > 2 * Tail) pos = s.Length - 2 * Tail;
                    string last = null;
                    pos += Scan(s, pos, long.MaxValue, x => { last = Judge(x) ?? last; account = Player(x) ?? account; stay = Place(x) ?? stay; return false; });
                    return last;
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
        }

        // Seule la ligne écrite par Roblox lui-même compte : un jeu peut écrire ce qu'il veut dans ses propres messages.
        public static string Player(string text) { string id = null; Joins(text, l => { var m = System.Text.RegularExpressions.Regex.Match(l, "\\buserid:([0-9]{1,15})\\b"); if (m.Success) id = m.Groups[1].Value; }); return id; }

        // Le dernier jeu rejoint, avec l'heure écrite en tête de ligne.
        public static Stay Place(string text)
        {
            Stay s = null;
            Joins(text, l =>
            {
                var u = System.Text.RegularExpressions.Regex.Match(l, "\\buniverseid:([1-9][0-9]{0,17})\\b"); var p = System.Text.RegularExpressions.Regex.Match(l, "\\bplaceid:([1-9][0-9]{0,17})\\b"); if (!u.Success || !p.Success) return;
                DateTime t; if (l.Length < 19 || !DateTime.TryParseExact(l.Substring(0, 19), "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) t = DateTime.UtcNow;
                s = new Stay { Universe = u.Groups[1].Value, Place = p.Groups[1].Value, At = t };
            });
            return s;
        }

        static void Joins(string text, Action<string> line)
        {
            for (int at = text.IndexOf(Join, StringComparison.Ordinal); at >= 0; at = text.IndexOf(Join, at + 1, StringComparison.Ordinal))
            {
                int start = text.LastIndexOf('\n', at) + 1, end = text.IndexOf('\n', at); if (end < 0) end = text.Length;
                if (text.IndexOf('[', start) != at) continue;
                line(text.Substring(start, end - start));
            }
        }

        public static string Judge(string text)
        {
            string last = null;
            foreach (string l in text.Split('\n'))
            {
                // Les messages écrits par les jeux eux-mêmes passent par d'autres canaux : on ne croit que le réseau.
                int at = l.IndexOf(Reason, StringComparison.Ordinal);
                if (at > 0 && l.Contains("[DFLog::NetworkClient]"))
                {
                    string code = l.Substring(at + Reason.Length).Trim();
                    last = code == "278" ? L.T(" pour inactivité (code 278)") : L.T(" (code ") + Cfg.Clean(code, 8) + ")";
                }
                else if (l.Contains(Accepted)) last = "ok";
            }
            return last;
        }
    }
}
