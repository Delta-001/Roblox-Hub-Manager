using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace RobloxHub
{
    // Temps de jeu, touches envoyées et déconnexions, par heure, compte et jeu. Tout reste en mémoire ; le disque n'est touché que de loin en loin.
    class Stats
    {
        // When : heure locale du début de la case. Hourly : une heure, sinon une journée entière.
        class Row { public DateTime When; public bool Hourly; public string Account = "", Universe = ""; public double Seconds; public long Keys; public int Lost; }
        class Drop { public DateTime At; public string Account = "", Name = ""; }
        class Last { public int Flashes; public bool Lost; }

        const int FineDays = 3, KeptDays = 400, MaxDrops = 200;
        const string Header = "[stats1]";

        readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
        readonly Dictionary<string, string> accounts = new Dictionary<string, string>(), games = new Dictionary<string, string>();
        readonly List<Drop> drops = new List<Drop>();
        readonly Dictionary<int, Last> last = new Dictionary<int, Last>();
        readonly Func<DateTime> utc;
        DateTime compacted, saved;
        // blocked : le fichier est illisible et n'a pas pu être mis de côté. On ne l'écrase pas.
        bool dirty, blocked;

        static string FilePath { get { return Path.Combine(Cfg.Dir, "stats.dat"); } }

        public Stats() : this(() => DateTime.UtcNow) { }
        // L'horloge n'est remplacée que par les essais.
        internal Stats(Func<DateTime> clock) { utc = clock; saved = utc(); Load(); Compact(); }

        DateTime Local(DateTime t) { return t.ToLocalTime(); }

        public void Tick(List<Instance> items, double dt, Func<string, string> gameName)
        {
            if (!(dt > 0)) dt = 0; else if (dt > 5) dt = 5;
            DateTime now = utc(), here = Local(now), hour = here.Date.AddHours(here.Hour);
            Compact();
            foreach (var i in items)
            {
                // À la première vue on prend seulement un repère : une fenêtre déjà coupée ne compte pas deux fois après un redémarrage.
                Last was; if (!last.TryGetValue(i.Id, out was)) last[i.Id] = was = new Last { Flashes = i.Flashes, Lost = i.Lost };
                int keys = Math.Max(0, i.Flashes - was.Flashes); bool cut = i.Lost && !was.Lost;
                was.Flashes = i.Flashes; was.Lost = i.Lost;
                if (i.Account == null || i.Manual) continue;
                double add = i.Lost ? 0 : dt;
                if (add == 0 && keys == 0 && !cut) continue;

                var at = i.Log == null ? null : i.Log.Where; string universe = Clean(at == null ? "" : at.Universe, 20), account = Clean(i.Account, 20);
                string name = Clean(i.AccountName, 40); if (name != "") accounts[account] = name;
                if (universe != "" && gameName != null) { string g = Clean(gameName(universe), 80); if (g != "") games[universe] = g; }

                var r = At(hour, true, account, universe); r.Seconds += add; r.Keys += keys; dirty = true;
                if (!cut) continue;
                r.Lost++; drops.Add(new Drop { At = now, Account = account, Name = Name(account) });
                if (drops.Count > MaxDrops) drops.RemoveRange(0, drops.Count - MaxDrops);
            }
            // Les fenêtres fermées sont oubliées.
            if (last.Count > items.Count)
            {
                var gone = new List<int>(); foreach (int id in last.Keys) if (!items.Exists(x => x.Id == id)) gone.Add(id);
                foreach (int id in gone) last.Remove(id);
            }
            if (dirty && (now - saved).Duration().TotalMinutes >= 2) Save();
        }

        static string Clean(string s, int max) { return Cfg.Clean(s, max); }
        string Name(string account) { string n; return accounts.TryGetValue(account, out n) ? n : account; }
        string Game(string universe) { string n; return games.TryGetValue(universe, out n) ? n : ""; }

        static string Stamp(DateTime when, bool hourly) { return when.ToString(hourly ? "yyyyMMddHH" : "yyyyMMdd", CultureInfo.InvariantCulture); }

        Row At(DateTime when, bool hourly, string account, string universe)
        {
            string k = Stamp(when, hourly) + "\t" + account + "\t" + universe; Row r;
            if (!rows.TryGetValue(k, out r)) rows[k] = r = new Row { When = when, Hourly = hourly, Account = account, Universe = universe };
            return r;
        }

        // Une fois par jour : les heures de plus de 3 jours deviennent des journées, et le trop vieux s'efface.
        void Compact()
        {
            DateTime today = Local(utc()).Date; if (today == compacted) return; compacted = today;
            DateTime fine = today.AddDays(1 - FineDays), old = today.AddDays(-KeptDays);
            var move = new List<KeyValuePair<string, Row>>(); foreach (var p in rows) if (p.Value.When < old || p.Value.Hourly && p.Value.When < fine) move.Add(p);
            foreach (var p in move)
            {
                var r = p.Value; rows.Remove(p.Key); dirty = true; if (r.When < old) continue;
                var d = At(r.When.Date, false, r.Account, r.Universe); d.Seconds += r.Seconds; d.Keys += r.Keys; d.Lost += r.Lost;
            }
            if (drops.RemoveAll(x => Local(x.At) < old) > 0) dirty = true;
        }

        // ------------------------------------------------------------ réponse à l'interface

        class Sum { public string Key, Name; public double Seconds; public int Lost; }

        static Sum Of(Dictionary<string, Sum> d, string key, string name) { Sum s; if (!d.TryGetValue(key, out s)) d[key] = s = new Sum { Key = key, Name = name }; return s; }
        static int Longest(Sum a, Sum b) { int c = b.Seconds.CompareTo(a.Seconds); if (c == 0) c = b.Lost.CompareTo(a.Lost); return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name); }
        static string N(double s) { return Math.Round(s).ToString("0", CultureInfo.InvariantCulture); }

        public string Answer(string period)
        {
            Compact();
            DateTime here = Local(utc()), today = here.Date, from, to = today.AddDays(1);
            var bars = new List<string>(); string format = "yyyyMMdd";
            var inv = CultureInfo.InvariantCulture;
            if (period == "night")
            {
                // De 22 h à 10 h : la nuit en cours, sinon la dernière.
                from = (here.Hour >= 22 ? today : today.AddDays(-1)).AddHours(22); to = from.AddHours(12); format = "yyyyMMddHH";
                for (int i = 0; i < 12; i++) bars.Add(from.AddHours(i).ToString(format, inv));
            }
            else if (period == "week" || period == "month")
            {
                int n = period == "week" ? 7 : 30; from = today.AddDays(1 - n);
                for (int i = 0; i < n; i++) bars.Add(from.AddDays(i).ToString(format, inv));
            }
            else if (period == "all")
            {
                from = DateTime.MinValue; to = DateTime.MaxValue; format = "yyyyMM";
                DateTime month = new DateTime(today.Year, today.Month, 1), first = month;
                foreach (var r in rows.Values) if (r.When < first) first = new DateTime(r.When.Year, r.When.Month, 1);
                if (first < month.AddMonths(-11)) first = month.AddMonths(-11);
                for (; first <= month; first = first.AddMonths(1)) bars.Add(first.ToString(format, inv));
            }
            else
            {
                period = "day"; from = today; format = "yyyyMMddHH";
                for (int i = 0; i < 24; i++) bars.Add(from.AddHours(i).ToString(format, inv));
            }

            var sums = new Dictionary<string, double>(); foreach (string k in bars) sums[k] = 0;
            var who = new Dictionary<string, Sum>(); var what = new Dictionary<string, Sum>();
            double total = 0; long keys = 0; int lost = 0;
            foreach (var r in rows.Values)
            {
                if (r.When < from || r.When >= to) continue;
                total += r.Seconds; keys += r.Keys; lost += r.Lost;
                string k = r.When.ToString(format, inv); if (sums.ContainsKey(k)) sums[k] += r.Seconds;
                var a = Of(who, r.Account, Name(r.Account)); a.Seconds += r.Seconds; a.Lost += r.Lost;
                if (r.Seconds > 0) Of(what, r.Universe, Game(r.Universe)).Seconds += r.Seconds;
            }
            var people = new List<Sum>(who.Values); people.RemoveAll(x => x.Seconds <= 0 && x.Lost == 0); people.Sort(Longest);
            var played = new List<Sum>(what.Values); played.Sort(Longest);

            var b = new StringBuilder();
            b.Append("QS\t").Append(period).Append('\t').Append(N(total)).Append('\t').Append(lost).Append('\t').Append(keys).Append('\t').Append(people.FindAll(x => x.Seconds > 0).Count).Append('\n');
            foreach (string k in bars) b.Append("QD\t").Append(k).Append('\t').Append(N(sums[k])).Append('\n');
            foreach (var a in people) b.Append("QA\t").Append(a.Key).Append('\t').Append(a.Name).Append('\t').Append(N(a.Seconds)).Append('\t').Append(a.Lost).Append('\n');
            for (int i = 0; i < played.Count && i < 30; i++) b.Append("QG\t").Append(played[i].Key).Append('\t').Append(played[i].Name).Append('\t').Append(N(played[i].Seconds)).Append('\n');
            int shown = 0;
            for (int i = drops.Count - 1; i >= 0 && shown < 30; i--)
            {
                DateTime at = Local(drops[i].At); if (at < from || at >= to) continue;
                b.Append("QL\t").Append(drops[i].At.ToFileTimeUtc()).Append('\t').Append(drops[i].Name).Append('\n'); shown++;
            }
            return b.Append("QE\n").ToString();
        }

        // ------------------------------------------------------------ fichier

        public void Clear()
        {
            rows.Clear(); accounts.Clear(); games.Clear(); drops.Clear(); dirty = blocked = false;
            // Effacer veut dire effacer : la sauvegarde et les copies partent aussi.
            foreach (string f in new[] { FilePath, FilePath + ".bak", FilePath + ".tmp", FilePath + ".illisible" })
                try { File.Delete(f); }
                catch (IOException e) { Recovery.Note("effacement des statistiques", e); dirty = true; }
                catch (UnauthorizedAccessException e) { Recovery.Note("effacement des statistiques", e); dirty = true; }
        }

        public void Save()
        {
            saved = utc(); if (blocked || !dirty) return;
            var inv = CultureInfo.InvariantCulture; var b = new StringBuilder(Header + "\n");
            // Les noms qui ne servent plus à rien ne sont pas réécrits.
            var ids = new HashSet<string>(); var seen = new HashSet<string>(); foreach (var r in rows.Values) { ids.Add(r.Account); seen.Add(r.Universe); }
            foreach (var a in accounts) if (ids.Contains(a.Key)) b.Append("A\t").Append(a.Key).Append('\t').Append(a.Value).Append('\n');
            foreach (var g in games) if (seen.Contains(g.Key)) b.Append("G\t").Append(g.Key).Append('\t').Append(g.Value).Append('\n');
            foreach (var r in rows.Values) b.Append("R\t").Append(Stamp(r.When, r.Hourly)).Append('\t').Append(r.Account).Append('\t').Append(r.Universe).Append('\t').Append(r.Seconds.ToString("0.#", inv)).Append('\t').Append(r.Keys).Append('\t').Append(r.Lost).Append('\n');
            foreach (var d in drops) b.Append("E\t").Append(d.At.ToFileTimeUtc()).Append('\t').Append(d.Account).Append('\t').Append(d.Name).Append('\n');
            try
            {
                Directory.CreateDirectory(Cfg.Dir); string tmp = FilePath + ".tmp";
                File.WriteAllBytes(tmp, Vault.Seal(b.ToString()));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak"); else File.Move(tmp, FilePath);
                dirty = false;
            }
            catch (IOException e) { Recovery.Note("enregistrement des statistiques", e); }
            catch (UnauthorizedAccessException e) { Recovery.Note("enregistrement des statistiques", e); }
            catch (CryptographicException e) { Recovery.Note("enregistrement des statistiques", e); }
        }

        static string Read(string f)
        {
            try
            {
                if (!File.Exists(f)) return null;
                string s = Vault.Open(File.ReadAllBytes(f)); return s.StartsWith(Header, StringComparison.Ordinal) ? s : null;
            }
            catch (CryptographicException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        void Load()
        {
            if (!File.Exists(FilePath) && !File.Exists(FilePath + ".bak")) return;
            string text = Read(FilePath);
            if (text == null)
            {
                // Illisible : on en garde une copie, puis on reprend la sauvegarde d'avant, ou de zéro.
                try { if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".illisible", true); }
                catch (IOException e) { Recovery.Note("lecture des statistiques", e); blocked = true; }
                catch (UnauthorizedAccessException e) { Recovery.Note("lecture des statistiques", e); blocked = true; }
                text = Read(FilePath + ".bak");
            }
            if (text == null) return;
            var inv = CultureInfo.InvariantCulture;
            foreach (string l in text.Split('\n'))
            {
                var q = l.Split('\t'); long ticks, keys; int lost; double sec; DateTime when;
                if (q[0] == "A" && q.Length == 3) accounts[q[1]] = q[2];
                else if (q[0] == "G" && q.Length == 3) games[q[1]] = q[2];
                else if (q[0] == "R" && q.Length == 7 && DateTime.TryParseExact(q[1], q[1].Length == 10 ? "yyyyMMddHH" : "yyyyMMdd", inv, DateTimeStyles.None, out when)
                    && double.TryParse(q[4], NumberStyles.AllowDecimalPoint, inv, out sec) && long.TryParse(q[5], out keys) && int.TryParse(q[6], out lost))
                { var r = At(when, q[1].Length == 10, q[2], q[3]); r.Seconds += sec; r.Keys += keys; r.Lost += lost; }
                else if (q[0] == "E" && q.Length == 4 && long.TryParse(q[1], out ticks) && ticks > 0 && ticks < 2000000000000000000L && drops.Count < MaxDrops)
                    drops.Add(new Drop { At = DateTime.FromFileTimeUtc(ticks), Account = q[2], Name = q[3] });
            }
        }
    }
}
