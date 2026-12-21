using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RobloxHub
{
    // Relie les comptes aux fenêtres : connexion, import, lancement. Tout ce qui touche au coffre se fait sur le fil principal.
    class Hub
    {
        class Job { public string Id, Tracker; public byte[] Secret; public Target Where; public string Text; }

        readonly Engine eng; readonly Vault vault = new Vault(); readonly Action<Action> main; readonly Action changed; readonly Func<string> pickFile;
        readonly Queue<Job> jobs = new Queue<Job>(); readonly HashSet<string> checking = new HashSet<string>();
        bool running, logging, dirty; volatile bool stop; Mutex multi; bool owned; string note = ""; int faces;

        public Hub(Engine e, Action<Action> onMain, Action onChange, Func<string> choose)
        {
            eng = e; main = onMain; changed = onChange; pickFile = choose;
            vault.Load();
            if (vault.Unread) { Say("Le fichier des comptes est illisible sur cette session Windows. Il n'a pas été touché."); }
            eng.AccountOf = t => { var a = vault.Accounts.Find(x => x.Tracker == t); return a == null ? null : a.Id; };
            eng.NameOf = id => { var a = vault.Find(id); return a == null ? null : a.Name; };
            Multi(); Faces();
        }

        void Say(string s) { note = s; eng.Log(s); }
        void Touch() { dirty = true; changed(); }

        public void Tick() { if (dirty) { dirty = false; vault.Save(); } }
        public void Close() { stop = true; if (dirty) vault.Save(); }

        // ------------------------------------------------------------ plusieurs Roblox à la fois

        // Roblox refuse de s'ouvrir deux fois en réservant ce nom. S'il est déjà réservé par nous, chaque Roblox s'ouvre à part.
        public void Multi()
        {
            if (!eng.Cfg.Multi) { if (multi != null) { if (owned) multi.ReleaseMutex(); multi.Dispose(); } multi = null; owned = false; return; }
            try
            {
                if (multi == null) multi = new Mutex(true, "ROBLOX_singletonMutex", out owned);
                if (!owned) owned = multi.WaitOne(0);
            }
            catch (AbandonedMutexException) { owned = true; }
            catch (UnauthorizedAccessException) { owned = false; }
        }

        static int Open()
        {
            int n = 0; foreach (var p in Process.GetProcessesByName(Engine.Exe)) using (p) { if (p.MainWindowHandle != IntPtr.Zero) n++; }
            return n;
        }

        // ------------------------------------------------------------ commandes de l'interface

        public bool Command(string[] q)
        {
            Func<int, string> T = k => q.Length > k ? q[k] : "";
            switch (q[0])
            {
                case "acclogin": AddByLogin(); break;
                case "accimport": ImportFrom(Import.Guess() ?? pickFile()); break;
                case "accdel": Remove(T(1)); break;
                case "accset":
                    var a = vault.Find(T(1)); if (a == null) break;
                    if (T(2) == "group") a.Group = Cfg.Clean(T(3), 30); else if (T(2) == "note") a.Note = Cfg.Clean(T(3), 200);
                    Touch(); break;
                case "launch": Launch(T(1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), T(2)); break;
                case "launchstop": Cancel(); break;
                case "accshow": var i = Instance(T(1)); if (i != null) eng.Open(i); break;
                case "gamestar": var g = vault.Games.Find(x => x.Target == T(1)); if (g != null) { g.Star = !g.Star; Touch(); } break;
                case "gamedel": if (vault.Games.RemoveAll(x => x.Target == T(1)) > 0) Touch(); break;
                default: return false;
            }
            return true;
        }

        Instance Instance(string id) { return eng.Items.Find(i => i.Account == id); }

        // ------------------------------------------------------------ ajout de comptes

        void AddByLogin()
        {
            if (logging) { Say("Une fenêtre de connexion est déjà ouverte."); changed(); return; }
            logging = true; Say("Connecte-toi dans la fenêtre Roblox qui s'ouvre. Elle se ferme toute seule ensuite."); changed();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error, id = null, name = null, display = null, fresh = null; string c = Login.Run(out error); Answer r = Answer.Ok;
                if (c != null) r = Import.Sane(c) ? Roblox.Who(c, out id, out name, out display, out fresh) : Answer.Refused;
                main(() =>
                {
                    logging = false;
                    if (c == null) Say(error ?? "Connexion annulée.");
                    else if (r != Answer.Ok) Say("Roblox n'a pas confirmé le compte : " + Reason(r));
                    else
                    {
                        bool known = vault.Find(id) != null; vault.Put(id, name, display, Import.Sane(fresh) ? fresh : c);
                        Say(known ? "Session de « " + name + " » renouvelée." : "Compte « " + name + " » ajouté."); dirty = true; Faces();
                    }
                    changed();
                });
            });
        }

        void ImportFrom(string file)
        {
            if (file == null) return;
            string error; var list = Import.Read(file, out error); int add = 0, up = 0;
            foreach (var f in list)
            {
                var a = vault.Find(f.Id); bool known = a != null;
                // Un compte déjà là et en état de marche n'est pas remplacé par une copie peut-être plus ancienne.
                if (known && !a.Expired) continue;
                a = vault.Put(f.Id, f.Name, null, f.Cookie); if (known) up++; else add++;
                if (a.Group == "") a.Group = f.Group; if (a.Note == "") a.Note = f.Note != "" ? f.Note : f.Alias;
            }
            Say(error ?? (list.Count == 0 ? "Aucun compte dans ce fichier." : add + (add > 1 ? " comptes importés" : " compte importé") + (up > 0 ? ", " + up + " renouvelé(s)" : "") + (list.Count > add + up ? ", " + (list.Count - add - up) + " déjà là" : "") + "."));
            if (add + up > 0) { dirty = true; Verify(); Faces(); }
            changed();
        }

        void Remove(string id)
        {
            var a = vault.Find(id); if (a == null) return;
            vault.Accounts.Remove(a); Say("« " + a.Name + " » retiré de la liste. Le compte Roblox, lui, n'est pas touché."); Touch();
            string f = Roblox.FacePath(id); try { if (File.Exists(f)) File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // Après un import : vérifie sans se presser que chaque session marche encore.
        void Verify()
        {
            var todo = new List<Account>(); foreach (var a in vault.Accounts) if (a.Display == "" && checking.Add(a.Id)) todo.Add(a);
            if (todo.Count == 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (var a in todo)
                {
                    if (stop) return;
                    string id, name, display, fresh; string c; try { c = Vault.Open(a.Secret); } catch (System.Security.Cryptography.CryptographicException) { continue; }
                    var r = Roblox.Who(c, out id, out name, out display, out fresh);
                    main(() =>
                    {
                        checking.Remove(a.Id);
                        if (r == Answer.Ok && id == a.Id) { a.Name = name; a.Display = display; a.Expired = false; if (Import.Sane(fresh)) a.Secret = Vault.Seal(fresh); Touch(); }
                        else if (r == Answer.Expired) { a.Expired = true; Touch(); }
                    });
                    Thread.Sleep(700);
                }
            });
        }

        // Les visages, un par un, sans session : ce sont des images publiques.
        void Faces()
        {
            var ids = new List<string>(); foreach (var a in vault.Accounts) ids.Add(a.Id);
            ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (string id in ids)
                {
                    if (stop) return;
                    try { if (Roblox.Face(id)) { main(() => { faces++; changed(); }); Thread.Sleep(250); } }
                    catch (WebException) { return; }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { return; }
                }
            });
        }

        // ------------------------------------------------------------ lancement

        static string Reason(Answer r)
        {
            return r == Answer.Expired ? "session expirée, reconnecte ce compte." : r == Answer.Busy ? "Roblox demande de patienter, réessaie dans une minute." : r == Answer.Offline ? "Roblox ne répond pas, vérifie ta connexion." : "demande refusée par Roblox.";
        }

        void Launch(string[] ids, string text)
        {
            var where = Target.Parse(text);
            if (where == null) { Say("Jeu non reconnu. Mets le numéro du jeu, son lien, ou un lien de serveur privé."); changed(); return; }
            var todo = new List<Account>();
            foreach (string id in ids) { var a = vault.Find(id); if (a != null && !a.Busy && Instance(id) == null && !todo.Contains(a)) todo.Add(a); }
            if (todo.Count == 0) { Say(ids.Length == 0 ? "Choisis au moins un compte." : "Déjà lancé."); changed(); return; }
            Multi();
            if (!eng.Cfg.Multi && (todo.Count > 1 || Open() > 0)) { Say("Un seul Roblox à la fois pour l'instant. Pour en ouvrir plusieurs, active « Plusieurs Roblox à la fois » dans Réglages."); changed(); return; }
            if (eng.Cfg.Multi && !owned && Import.Guess() == null && Open() > 0) { Say("Ferme d'abord tous les Roblox ouverts : ils empêchent d'en ouvrir d'autres."); changed(); return; }
            foreach (var a in todo)
            {
                a.Busy = true; a.Failed = false; a.Status = running || jobs.Count > 0 ? "En attente" : "Connexion à Roblox…";
                jobs.Enqueue(new Job { Id = a.Id, Tracker = a.Tracker, Secret = a.Secret, Where = Target.Parse(text), Text = text.Trim() });
            }
            if (!where.Home) Remember(text.Trim(), where);
            note = ""; changed(); Next();
        }

        void Cancel()
        {
            while (jobs.Count > 0) { var a = vault.Find(jobs.Dequeue().Id); if (a != null) { a.Busy = false; a.Status = ""; } }
            changed();
        }

        void Next()
        {
            if (running || jobs.Count == 0) return;
            running = true; var j = jobs.Dequeue(); int delay = eng.Cfg.LaunchDelay; Set(j.Id, "Connexion à Roblox…", true, false);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null, fresh = null; bool expired = false;
                try { error = Go(j, out fresh, out expired); }
                catch (System.Security.Cryptography.CryptographicException) { error = "Session illisible, reconnecte ce compte."; expired = true; }
                catch (System.ComponentModel.Win32Exception) { error = "Roblox n'est pas installé, ou son lanceur est cassé."; }
                main(() =>
                {
                    var a = vault.Find(j.Id);
                    if (a != null) { a.Expired = expired; if (error == null) a.LastUse = DateTime.UtcNow; if (Import.Sane(fresh)) a.Secret = Vault.Seal(fresh); dirty = true; if (error != null) eng.Log("« " + a.Name + " » : " + error); }
                    Set(j.Id, error ?? "", false, error != null);
                    // Un délai entre deux lancements, que Roblox ait le temps de s'ouvrir et ne bloque pas les connexions.
                    if (jobs.Count == 0 || stop) { running = false; Next(); return; }
                    ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(delay * 1000); main(() => { running = false; Next(); }); });
                });
            });
        }

        void Set(string id, string status, bool busy, bool failed) { var a = vault.Find(id); if (a != null) { a.Status = status; a.Busy = busy; a.Failed = failed; } changed(); }

        // null si la fenêtre de ce compte est bien apparue.
        string Go(Job j, out string fresh, out bool expired)
        {
            expired = false; string cookie = Vault.Open(j.Secret), access, ticket;
            var r = Roblox.Resolve(cookie, j.Where, out access); fresh = null;
            if (r == Answer.Ok && j.Where.Link != "" && access == "") return "Serveur privé introuvable, ou ce compte n'y a pas accès.";
            if (r != Answer.Ok) { expired = r == Answer.Expired; return j.Where.Share != "" && r == Answer.Refused ? "Lien de serveur privé expiré ou refusé." : Cap(Reason(r)); }
            r = Roblox.Ticket(cookie, out ticket, out fresh); cookie = null;
            if (r != Answer.Ok) { expired = r == Answer.Expired; return Cap(Reason(r)); }
            main(() => Set(j.Id, "Ouverture de Roblox…", true, false));
            var since = DateTime.Now.AddSeconds(-2);
            Shell(Roblox.LaunchLink(ticket, j.Tracker, j.Where, access)); ticket = null;
            for (int k = 0; k < 120 && !stop; k++) { Thread.Sleep(1000); if (Appeared(j.Tracker, since)) return null; }
            return "Roblox ne s'est pas ouvert. Il se met peut-être à jour : réessaie.";
        }

        static string Cap(string s) { return char.ToUpper(s[0]) + s.Substring(1); }

        // Passe par le lanceur enregistré dans Windows, comme le site de Roblox.
        static void Shell(string link) { using (Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })) { } }

        static bool Appeared(string tracker, DateTime since)
        {
            bool ok = false;
            foreach (var p in Process.GetProcessesByName(Engine.Exe))
                using (p)
                    try { if (p.StartTime >= since && p.MainWindowHandle != IntPtr.Zero && Engine.TrackerOf((uint)p.Id) == tracker) ok = true; }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
            return ok;
        }

        // Garde les jeux lancés, le plus récent d'abord, et va chercher leur nom.
        void Remember(string text, Target t)
        {
            var g = vault.Games.Find(x => x.Target == text); if (g == null) g = new Game { Target = text }; else vault.Games.Remove(g);
            vault.Games.Insert(0, g);
            for (int k = vault.Games.Count - 1; k >= 0; k--) if (!vault.Games[k].Star && vault.Games.FindAll(x => !x.Star).Count > 12) vault.Games.RemoveAt(k);
            dirty = true; if (g.Name != "" || t.Place == "") return;
            ThreadPool.QueueUserWorkItem(delegate { string n = Roblox.GameName(t.Place); if (!string.IsNullOrEmpty(n)) main(() => { g.Name = n + (t.Link != "" ? " (serveur privé)" : ""); Touch(); }); });
        }

        // ------------------------------------------------------------ état envoyé à l'interface (jamais de session)

        public string Snapshot()
        {
            var b = new StringBuilder();
            foreach (var a in vault.Accounts)
            {
                var i = Instance(a.Id); bool live = i != null; string st, light;
                if (a.Busy) { st = a.Status; light = "warn"; }
                else if (live) { st = i.Lost ? "Déconnecté du jeu" : !i.S.Enabled ? "En jeu, anti-AFK désactivé" : eng.Paused ? "En jeu, anti-AFK en pause" : "En jeu, prochaine touche dans " + Look.Clock(eng.Remaining(i)); light = i.Lost ? "alert" : "on"; }
                else if (a.Expired) { st = "Session expirée"; light = "alert"; }
                else if (a.Failed) { st = a.Status; light = "alert"; }
                else { st = "Hors ligne"; light = "off"; }
                b.Append("A\t").Append(a.Id).Append('\t').Append(a.Name).Append('\t').Append(a.Display).Append('\t').Append(a.Group).Append('\t').Append(a.Note).Append('\t').Append(st).Append('\t').Append(light).Append('\t')
                 .Append(live ? 1 : 0).Append('\t').Append(a.Busy ? 1 : 0).Append('\t').Append(a.Expired ? 1 : 0).Append('\n');
            }
            foreach (var g in vault.Games) b.Append("G\t").Append(g.Target).Append('\t').Append(g.Name).Append('\t').Append(g.Star ? 1 : 0).Append('\n');
            return b.Append("N\t").Append(note).Append('\t').Append(jobs.Count).Append('\t').Append(faces).Append('\t').Append(logging ? 1 : 0).Append('\n').ToString();
        }
    }
}
