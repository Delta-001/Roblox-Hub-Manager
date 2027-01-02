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
        class Job { public int Fps; public string Spare = ""; public bool Again; public uint Close; public string Id, Tracker; public byte[] Secret; public Target Where; public string Text; }

        readonly Engine eng; readonly Vault vault = new Vault(); readonly Action<Action> main; readonly Action changed; readonly Func<string> pickFile; readonly Action<string> emit;
        readonly Queue<Job> jobs = new Queue<Job>(); readonly HashSet<string> checking = new HashSet<string>();
        string opening; volatile string cancel; bool running, logging, dirty; volatile bool stop; Mutex multi; bool owned; string note = ""; int faces;

        public Hub(Engine e, Action<Action> onMain, Action onChange, Func<string> choose, Action<string> send)
        {
            eng = e; emit = send; main = onMain; changed = onChange; pickFile = choose;
            vault.Load();
            if (vault.Unread) { Say(L.T("Le fichier des comptes est illisible sur cette session Windows. Il n'a pas été touché.")); }
            eng.AccountOf = t => { var a = vault.Accounts.Find(x => x.Tracker == t); return a == null ? null : a.Id; };
            eng.NameOf = id => { var a = vault.Find(id); return a == null ? null : a.Name; };
            eng.Closed += Leftover;
            foreach (var s in eng.Cfg.Slots) if (s.Fps != 0) wrote.Add(Rate(s.Fps));
            live = new Live((id, l) => main(() => News(id, l)), id => main(() => nextWatch = DateTime.MinValue));
            Multi(); Faces(); Pictures(); Tidy();
        }

        public void Say(string s) { note = s; eng.Log(s); }
        void Touch() { dirty = true; changed(); }

        public void Tick() { if (dirty) { dirty = false; vault.Save(); } Watch(); Limits(); Follow(); Strangers(); Fresh(); Tend(false); if (DateTime.UtcNow > nextCap) { nextCap = DateTime.UtcNow.AddSeconds(10); Cap(false); } }
        public void Close() { stop = true; live.Set(new Dictionary<string, byte[]>()); if (dirty) vault.Save(); }

        // ------------------------------------------------------------ limite de FPS

        DateTime nextCap; readonly object capLock = new object();

        // launching : juste avant un lancement, on écrit même si un autre Roblox est ouvert, puisque seul le nouveau va lire la valeur.
        // own : la limite propre au compte qu'on lance, 0 s'il suit Réglages.
        bool Cap(bool launching, int own = 0)
        {
            var c = eng.Cfg; lock (capLock)
            {
                if (own == 0 && c.CapMode == 0 && c.CapBefore == Cfg.NoValue) return true;
                int? now = Frames.Read(); if (now == null) return false;
                if (own != 0 || c.CapMode != 0)
                {
                    int want = own != 0 ? Rate(own) : c.CapMode == 2 ? Frames.Free : c.Cap;
                    // Une valeur qui ne vient pas d'ici a été choisie dans le menu de Roblox : c'est elle qu'il faudra remettre.
                    if (c.CapBefore == Cfg.NoValue || c.CapMode == 0 && !Ours(now.Value)) { c.CapBefore = now == Frames.Free ? Frames.Usual : now.Value; c.Dirty = true; }
                    if (now != want) { if (!launching && Frames.Busy) return true; if (!Frames.Write(want)) return false; } wrote.Add(want);
                    if (c.CapWrote != want) { c.CapWrote = want; c.Dirty = true; } return true;
                }
                // On n'y touche plus : la limite d'avant revient, sauf si elle a été changée entre-temps dans Roblox.
                bool busy = Frames.Busy; if (busy && !launching) return true;
                if (Ours(now.Value) && now != c.CapBefore && !Frames.Write(c.CapBefore)) return false;
                if (!busy) { c.CapBefore = c.CapWrote = Cfg.NoValue; c.Dirty = true; }
                return true;
            }
        }

        // Chaque Roblox remet sa propre valeur en se fermant : toutes celles écrites d'ici sont donc à nous, pas seulement la dernière.
        readonly HashSet<int> wrote = new HashSet<int>();
        bool Ours(int v) { return v == eng.Cfg.CapWrote || v == Frames.Free || wrote.Contains(v); }
        static int Rate(int fps) { return fps < 0 ? Frames.Free : fps; }
        int Own(string id) { var s = eng.Cfg.Of(id); return s == null ? 0 : s.Fps; }

        public void SetCapMode(int mode)
        {
            eng.Cfg.CapMode = Math.Max(0, Math.Min(2, mode)); bool ok = Cap(false);
            Say(!ok ? L.T("Le fichier de réglages de Roblox est introuvable ou protégé : la limite de FPS n'a pas pu être changée.") : (mode == 2 ? L.T("Limite de FPS enlevée") : mode == 1 ? L.T("Limite de FPS réglée à ") + eng.Cfg.Cap : L.T("Limite de FPS d'origine remise")) + L.T(", prise en compte au prochain lancement") + (Frames.Busy ? L.T(" depuis l'app. Les Roblox déjà ouverts ne changent pas.") : "."));
        }

        // La jauge envoie beaucoup de valeurs en glissant : le fichier n'est écrit qu'une fois, peu après la dernière.
        public void SetCap(int fps) { eng.Cfg.Cap = Math.Max(1, Math.Min(Cfg.MaxCap, fps)); eng.Cfg.CapMode = 1; nextCap = DateTime.UtcNow.AddSeconds(0.8); }

        // La limite lue par chaque Roblox à son ouverture, par processus. NoValue : inconnue.
        readonly Dictionary<uint, int> capAt = new Dictionary<uint, int>();
        // Un Roblox qu'on découvre a lu la valeur encore dans le fichier : l'app n'y écrit pas tant qu'il est ouvert.
        void Limits() { foreach (var i in eng.Items) if (i.Account != null && !capAt.ContainsKey(i.Pid)) capAt[i.Pid] = Frames.Read() ?? Cfg.NoValue; }

        // Vrai si le Roblox de ce compte tourne avec une autre limite que celle choisie.
        bool Stale(Instance i)
        {
            if (i == null || i.Account == null) return false; var c = eng.Cfg; int own = Own(i.Account), at, want = own != 0 ? Rate(own) : c.CapMode == 2 ? Frames.Free : c.CapMode == 1 ? c.Cap : c.CapBefore;
            return want != Cfg.NoValue && capAt.TryGetValue(i.Pid, out at) && at != Cfg.NoValue && at != want;
        }

        // Ferme et rouvre ces comptes dans le jeu où ils sont, pour que la nouvelle limite soit lue.
        void Relaunch(string[] ids) { Launch(Array.FindAll(ids, x => Instance(x) != null), "", () => new Target(), true, true); }

        // Où chaque compte a été envoyé en dernier.
        readonly Dictionary<string, Target> sent = new Dictionary<string, Target>(); readonly Dictionary<string, uint> sentTo = new Dictionary<string, uint>();

        // Le jeu où est ce compte, d'après Roblox. null si trouvé, sinon la raison : rien n'est alors fermé.
        string Same(Job j, string cookie, out bool expired)
        {
            var me = new Friend { Id = j.Id }; var r = Roblox.Presence(cookie, new List<Friend> { me }); expired = r == Answer.Expired; if (expired) return Cap(Reason(r));
            Target was; lock (sent) sent.TryGetValue(j.Id, out was); if (was != null) was = new Target { Place = was.Place, Link = was.Link, Access = was.Access };
            if (r != Answer.Ok || me.Place == "") { j.Where = was; return was == null ? L.T("Impossible de savoir à quel jeu joue ce compte. Relance-le depuis l'onglet Jeux.") : null; }
            j.Where = new Target { Place = me.Place };
            // Toujours dans le jeu de son serveur privé : il y retourne.
            string u, n, root; if (was != null && was.Access != "" && Roblox.Game(was.Place, out u, out n, out root) == Answer.Ok && u == me.Universe) j.Where = was;
            return null;
        }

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

        // Sans quoi la copie cachée de Roblox ouvrirait la fenêtre à la place du compte lancé, et bloquerait les suivants.
        static void DropTrays() { foreach (var p in Process.GetProcessesByName(Engine.Exe)) using (p) if (Engine.IsTray((uint)p.Id)) End(p); }

        static void End(Process p) { try { p.Kill(); p.WaitForExit(1500); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }

        // Arrête la copie cachée laissée par ce Roblox. Vrai si elle était là.
        static bool Heir(uint old)
        {
            foreach (var p in Process.GetProcessesByName(Engine.Exe)) using (p) if (Native.Parent((uint)p.Id) == old && Engine.IsTray((uint)p.Id)) { End(p); return true; }
            return false;
        }

        // La fenêtre d'un compte vient d'être fermée : la copie cachée que ce Roblox a lancée en partant s'arrête aussi.
        void Leftover(Instance i)
        {
            if (!eng.Cfg.FullClose || i.Account == null || vault.Find(i.Account) == null) return;
            uint old = i.Pid;
            ThreadPool.QueueUserWorkItem(delegate
            {
                for (int k = 0; k < 20 && !stop; k++)
                {
                    if (Heir(old)) return;
                    Thread.Sleep(500);
                }
            });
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
                case "acclogin": AddByLogin("", ""); break;
                case "accadopt": var un = eng.Items.Find(x => x.Account == T(1)); if (un != null) Adopt(un.Account); break;
                case "accimport": ImportFrom(Import.Guess() ?? pickFile()); break;
                case "accdel": Remove(T(1)); break;
                case "accset":
                    var a = vault.Find(T(1)); if (a == null) break;
                    if (T(2) == "group") a.Group = Cfg.Clean(T(3), 30); else if (T(2) == "note") a.Note = Cfg.Clean(T(3), 200);
                    Touch(); break;
                case "accmove": Move(T(1), T(2), T(3) == "1", Cfg.Clean(T(4), 30)); break;
                case "launch": Launch(T(1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), T(2), "", false); break;
                case "join": if (T(3) == "" || Regex.IsMatch(T(3), "^[0-9]{1,18}$")) Launch(new[] { T(1) }, T(2), T(3), T(4) == "1"); break;
                case "relaunch": Relaunch(T(1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); break;
                case "openroblox": OpenRoblox(T(1)); break;
                case "opt": foreach (string o in T(1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) Option(o, T(2), T(3)); changed(); break;
                case "accclose": foreach (string o in T(1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) Quit(Instance(o)); break;
                case "teamput": Put(T(1), T(2), T(3), T(4)); break;
                case "teamdel": if (vault.Teams.RemoveAll(x => x.Name == T(1)) > 0) Touch(); break;
                case "teamgo": var tm = vault.Teams.Find(x => x.Name == T(1)); if (tm != null) Go(tm); break;
                case "past": Pasts(T(1)); break;
                case "recent": Recents(T(1)); break;
                case "pastdrop": if (T(2).StartsWith("r:", StringComparison.Ordinal) ? Regex.IsMatch(T(2), "^r:[0-9]{1,18}$") && vault.Hidden.Add(T(1) + "|" + T(2).Substring(2)) : vault.Pasts.RemoveAll(x => x.Account == T(1) && Mark(x) == T(2)) > 0) { Touch(); Relate(T(1)); } break;
                case "tendnow": Tend(true); break;
                case "pin": PinServer(T(1), T(2), T(3)); Again(T(1), T(2), T(4)); break;
                case "pinpast": PinPast(T(1), T(2)); break;
                case "unpin": if (vault.Pins.RemoveAll(x => x.Account == T(1) && x.Id == T(2)) > 0) { Touch(); Relate(T(1)); } break;
                case "pinmove": PinMove(T(1), T(2), T(3)); break;
                case "pinjoin": var pj = vault.Pins.Find(x => x.Account == T(1) && x.Id == T(2)); if (pj != null) Launch(new[] { pj.Account }, pj.Access != "" ? "" : pj.Key, () => pj.Access != "" ? new Target { Place = pj.Place, Access = pj.Access } : Target.Parse(pj.Key), T(3) == "1"); break;
                case "pastjoin": Rejoin(T(1), T(2), T(3) == "1"); break;
                case "bellgame": if (vault.Bells.ContainsKey(T(2)) && Regex.IsMatch(T(3), "^[0-9]{1,18}$")) { BellGame(T(2), T(3), Cfg.Clean(T(4), 60)); Touch(); Tell(T(1), ""); } break;
                case "bellall": if (vault.BellGames.Remove(T(2))) { Touch(); Tell(T(1), ""); } break;
                case "joinwith": if (vault.Find(T(1)) != null) { eng.Cfg.JoinWith = T(1); eng.Cfg.Dirty = true; changed(); } break;
                case "friends": Friends(T(1)); break;
                case "pals": Pals(T(1), T(2) == "1"); break;
                case "palstar": if (Regex.IsMatch(T(2), "^[0-9]{1,18}$")) { if (vault.Pals.Remove(T(2))) { vault.Bells.Remove(T(2)); vault.BellGames.Remove(T(2)); } else vault.Pals.Add(T(2)); Touch(); Tell(T(1), ""); } break;
                case "palbell": Bell(T(1), T(2)); break;
                case "palservers": PalServers(T(1), T(2)); break;
                case "gameadd": AddGame(T(1), T(2)); break;
                case "gamegroup": var gg = Card(T(1)); if (gg != null) { gg.Group = Cfg.Clean(T(2), 30); Touch(); } break;
                case "gamesearch": Search(Cfg.Clean(T(1), 50)); break;
                case "servers": Servers(T(1), T(2)); break;
                case "serverstar": var ss = Entry(T(1), T(2), T(3)); if (ss != null) { ss.Star = !ss.Star; Touch(); Again(T(1), T(2), T(4)); } break;
                case "servername": var sn = Entry(T(1), T(2), T(3)); if (sn != null) { sn.Label = Cfg.Clean(T(4), 40); Touch(); if (recalling != "") Recents(recalling); Again(T(1), T(2), T(5)); } break;
                case "serverdrop": if (vault.Games.RemoveAll(x => x.Private && x.Target == T(3)) > 0) { Touch(); Again(T(1), T(2), T(4)); } break;
                case "serverjoin": JoinServer(T(1), T(2), T(3), T(4) == "1"); break;
                case "gamename": var n = vault.Games.Find(x => x.Target == T(1)); if (n != null) { n.Label = Cfg.Clean(T(2), 40); Touch(); } break;
                case "gamedrop": var d = vault.Games.Find(x => x.Target == T(1)); if (d != null) { if (d.Private) vault.Games.Remove(d); else d.Kept = false; Touch(); } break;
                case "launchstop": Cancel(); break;
                case "acccancel": Cancel(T(1)); break;
                case "accshow": var i = Instance(T(1)); if (i != null) eng.Open(i); break;
                case "gamestar": var g = vault.Games.Find(x => x.Target == T(1)); if (g != null) { g.Star = !g.Star; Touch(); } break;
                case "gamedel": if (vault.Games.RemoveAll(x => x.Target == T(1)) > 0) Touch(); break;
                default: return false;
            }
            return true;
        }

        Instance Instance(string id) { return eng.Items.Find(i => i.Account == id); }

        // ------------------------------------------------------------ ajout de comptes

        // Un ou plusieurs comptes partent en jeu. Working : l'un d'eux est encore en train de s'ouvrir.
        public event Action Leaving = delegate { }; public bool Working { get { return running || jobs.Count > 0; } }

        // Une fenêtre Roblox tourne avec un compte qui n'est pas dans la liste. Numéro, pseudo.
        public event Action<string, string> Stranger = delegate { };
        readonly HashSet<string> offered = new HashSet<string>();

        // Le propose une seule fois, et plus jamais s'il a été refusé.
        void Strangers()
        {
            if (logging) return;
            foreach (var i in eng.Items) if (i.Account != null && i.AccountName != null && !i.Manual && vault.Find(i.Account) == null && !eng.Cfg.NoAdd.Contains(i.Account) && offered.Add(i.Account)) { Stranger(i.Account, i.AccountName); return; }
        }

        public void Adopt(string id) { var i = eng.Items.Find(x => x.Account == id); AddByLogin(id, i == null ? "" : i.AccountName ?? ""); }
        public void Refuse(string id) { if (eng.Cfg.NoAdd.Count < 200 && !eng.Cfg.NoAdd.Contains(id)) eng.Cfg.NoAdd.Add(id); eng.Cfg.Dirty = true; }

        // want : le compte attendu, vide si peu importe.
        void AddByLogin(string want, string who)
        {
            if (logging) { Say(L.T("Une fenêtre de connexion est déjà ouverte.")); changed(); return; }
            string open = (who == "" ? L.T("Connecte-toi") : L.T("Connecte-toi avec « ") + who + L.T(" »")) + L.T(" dans la fenêtre Roblox qui s'ouvre. Elle se ferme toute seule ensuite."); logging = true; Say(open); changed();
            Action<bool> trouble = down => main(() => { if (!logging) return; Say(down ? L.T("La page de connexion de Roblox est en panne. L'app la recharge toute seule, laisse la fenêtre ouverte.") : L.T("Roblox répond de nouveau. ") + (who == "" ? L.T("Connecte-toi") : L.T("Connecte-toi avec « ") + who + L.T(" »")) + "."); changed(); });
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error, id = null, name = null, display = null, fresh = null; string c = Login.Run(System.Text.RegularExpressions.Regex.IsMatch(who, "^[A-Za-z0-9_]{3,20}$") ? who : "", trouble, out error); Answer r = Answer.Ok;
                if (c != null) r = Import.Sane(c) ? Roblox.Who(c, out id, out name, out display, out fresh) : Answer.Refused;
                main(() =>
                {
                    logging = false;
                    if (c == null) Say(error ?? L.T("Connexion annulée."));
                    else if (r != Answer.Ok) Say(L.T("Roblox n'a pas confirmé le compte : ") + Reason(r));
                    else
                    {
                        bool known = vault.Find(id) != null; vault.Put(id, name, display, Import.Sane(fresh) ? fresh : c);
                        eng.Cfg.NoAdd.Remove(id); Say((known ? L.T("Session de « ") + name + L.T(" » renouvelée.") : L.T("Compte « ") + name + L.T(" » ajouté.")) + (want != "" && want != id && who != "" ? L.T(" Tu t'es connecté avec un autre compte que « ") + who + L.T(" ».") : "")); dirty = true; Faces();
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
            Say(error ?? (list.Count == 0 ? L.T("Aucun compte dans ce fichier.") : add + (add > 1 ? L.T(" comptes importés") : L.T(" compte importé")) + (up > 0 ? ", " + up + L.T(" renouvelé(s)") : "") + (list.Count > add + up ? ", " + (list.Count - add - up) + L.T(" déjà là") : "") + "."));
            if (add + up > 0) { dirty = true; Verify(); Faces(); }
            changed();
        }

        // L'ordre de la liste est celui du coffre : on y déplace le compte juste avant ou juste après un autre.
        void Move(string id, string anchor, bool before, string group)
        {
            var a = vault.Find(id); var b = vault.Find(anchor); if (a == null || b == null || a == b) return;
            vault.Accounts.Remove(a); vault.Accounts.Insert(vault.Accounts.IndexOf(b) + (before ? 0 : 1), a); a.Group = group; Touch();
        }

        void Remove(string id)
        {
            var a = vault.Find(id); if (a == null) return;
            vault.Accounts.Remove(a); vault.Pasts.RemoveAll(p => p.Account == id); vault.Pins.RemoveAll(p => p.Account == id); vault.Hidden.RemoveWhere(h => h.StartsWith(id + "|", StringComparison.Ordinal)); foreach (var t in vault.Teams) t.Ids.Remove(id); vault.Teams.RemoveAll(t => t.Ids.Count == 0); Say(L.T("« ") + a.Name + L.T(" » retiré de la liste. Le compte Roblox, lui, n'est pas touché.")); Touch();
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
                        if (r == Answer.Ok && id == a.Id) { a.Name = name; a.Display = display; a.Expired = false; a.Checked = DateTime.UtcNow; if (Import.Sane(fresh)) a.Secret = Vault.Seal(fresh); Touch(); }
                        else if (r == Answer.Expired) { a.Expired = true; Touch(); }
                    });
                    Thread.Sleep(700);
                }
            });
        }

        // ------------------------------------------------------------ connexions à jour

        // Fine : jours avant de revérifier un compte. Left : jours sans rien avant d'en parler.
        const double Fine = 3, Left = 7; DateTime nextTend = DateTime.UtcNow.AddSeconds(90), nextNag = DateTime.UtcNow.AddMinutes(3); bool tending; readonly HashSet<string> due = new HashSet<string>();
        // Comptes délaissés ou déconnectés : leurs pseudos, et vrai s'il faut se reconnecter.
        public event Action<List<string>, bool> Weary = delegate { };

        // Demande à Roblox, compte par compte et sans se presser, si sa connexion marche encore, et garde celle qu'il renouvelle. Aucun Roblox n'est ouvert, rien n'est simulé.
        void Tend(bool now)
        {
            var t = DateTime.UtcNow; if (now) { foreach (var x in vault.Accounts) if (!x.Expired) due.Add(x.Id); nextTend = t; if (due.Count == 0) Say(L.T("Aucune connexion à vérifier.")); else Say(L.T("Vérification des connexions…")); changed(); } if (t > nextNag) { nextNag = t.AddMinutes(30); Nag(t); }
            if (tending || t < nextTend || !eng.Cfg.Tend && due.Count == 0) return; var a = vault.Accounts.Find(x => !x.Expired && !x.Busy && x.Secret != null && (due.Contains(x.Id) || eng.Cfg.Tend && (t - x.Checked).TotalDays >= Fine)); if (a == null) { due.Clear(); nextTend = t.AddMinutes(10); return; }
            tending = true; bool asked = due.Contains(a.Id); byte[] secret = a.Secret;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string id = null, name = null, display, fresh = null; Answer r; try { r = Roblox.Who(Vault.Open(secret), out id, out name, out display, out fresh); } catch (System.Security.Cryptography.CryptographicException) { r = Answer.Expired; }
                main(() =>
                {
                    tending = false; due.Remove(a.Id); nextTend = DateTime.UtcNow.AddSeconds(asked ? 1.5 : 20);
                    if (r == Answer.Ok && id == a.Id) { a.Checked = DateTime.UtcNow; if (Import.Sane(fresh)) a.Secret = Vault.Seal(fresh); Touch(); }
                    else if (r == Answer.Expired) { a.Expired = true; eng.Log(L.T("« ") + a.Name + L.T(" » : ") + Reason(r)); Touch(); }
                    else { due.Clear(); nextTend = DateTime.UtcNow.AddMinutes(10); if (asked) Say(Cap(Reason(r))); changed(); return; }
                    if (asked && due.Count == 0) { int bad = vault.Accounts.FindAll(x => x.Expired).Count; Say(bad == 0 ? L.T("Toutes les connexions marchent.") : bad + (bad > 1 ? L.T(" comptes sont à reconnecter.") : L.T(" compte est à reconnecter."))); changed(); }
                });
            });
        }

        // Une fois par jour au plus.
        void Nag(DateTime t)
        {
            foreach (var x in vault.Accounts) if (x.Checked == DateTime.MinValue && x.LastUse == DateTime.MinValue) { x.Checked = t; dirty = true; }
            if (!eng.Cfg.TendNag || (t - eng.Cfg.Nagged).TotalHours < 24) return; var old = vault.Accounts.FindAll(x => !x.Expired && (t - (x.Checked > x.LastUse ? x.Checked : x.LastUse)).TotalDays >= Left); var bad = vault.Accounts.FindAll(x => x.Expired);
            if (old.Count + bad.Count == 0) return; eng.Cfg.Nagged = t; eng.Cfg.Dirty = true; Weary((old.Count > 0 ? old : bad).ConvertAll(x => x.Name), old.Count == 0);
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
            return r == Answer.Expired ? L.T("session expirée, reconnecte ce compte.") : r == Answer.Busy ? L.T("Roblox demande de patienter, réessaie dans une minute.") : r == Answer.Offline ? L.T("Roblox ne répond pas, vérifie ta connexion.") : L.T("demande refusée par Roblox.");
        }

        // Roblox tout seul, sur son accueil : avec le compte demandé, ou sans compte précis (celui déjà connecté dans Roblox).
        void OpenRoblox(string id)
        {
            if (vault.Find(id) != null) { var i = Instance(id); if (i != null) eng.Open(i); else Launch(new[] { id }, "", "", false); return; }
            DropTrays(); Cap(true); Multi(); string exe = Player();
            if (exe == null) Say(L.T("Roblox n'est pas installé sur ce PC."));
            else if (!eng.Cfg.Multi && Open() > 0) Say(L.T("Roblox est déjà ouvert."));
            else try { Bare(exe); Say(L.T("Ouverture de Roblox…")); } catch (System.ComponentModel.Win32Exception) { Say(L.T("Impossible d'ouvrir Roblox.")); }
            changed();
        }

        static void Bare(string exe) { using (Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })) { } }

        // Le programme que Windows associe aux liens Roblox.
        static string Player()
        {
            using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"roblox-player\shell\open\command"))
            {
                var m = Regex.Match(k == null ? "" : k.GetValue("") as string ?? "", "^\\s*(?:\"([^\"]+)\"|(\\S+))"); string f = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                return f != "" && File.Exists(f) ? f : null;
            }
        }

        // follow : numéro d'un ami à rejoindre. swap : si le compte est déjà en jeu, fermer sa fenêtre d'abord.
        void Launch(string[] ids, string text, string follow, bool swap) { Launch(ids, text, () => follow != "" ? new Target { Follow = follow } : Target.Parse(text), swap); }

        // La mémoire ne suffira pas. Demandés, combien tiennent, Mo libres, Mo par Roblox, tout lancer, lancer ce qui tient.
        public event Action<int, int, long, int, Action, Action> Tight = delegate { };

        // sure : l'utilisateur a déjà répondu à la question de la mémoire.
        void Launch(string[] ids, string text, Func<Target> aim, bool swap, bool again = false, bool sure = false)
        {
            var where = aim();
            if (where == null) { Say(L.T("Non reconnu. Mets le numéro ou le lien d'un jeu, un lien de serveur privé, ou le pseudo d'un joueur.")); changed(); return; }
            var todo = new List<Account>();
            foreach (string id in ids) { var a = vault.Find(id); if (a != null && !a.Busy && (swap || Instance(id) == null) && !todo.Contains(a)) todo.Add(a); }
            if (todo.Count == 0) { var b = ids.Length == 0 ? null : vault.Find(ids[0]); Say(b == null ? L.T("Choisis au moins un compte.") : b.Busy ? L.T("« ") + b.Name + L.T(" » est déjà en cours d'ouverture.") : L.T("« ") + b.Name + L.T(" » est déjà ouvert.")); changed(); return; }
            DropTrays(); Multi(); int others = Open() - todo.FindAll(a => Instance(a.Id) != null).Count;
            if (!eng.Cfg.Multi && (todo.Count > 1 || others > 0)) { Say(L.T("Un seul Roblox à la fois pour l'instant. Pour en ouvrir plusieurs, active « Plusieurs Roblox à la fois » dans Réglages.")); changed(); return; }
            if (eng.Cfg.Multi && !owned && Import.Guess() == null && others > 0) { Say(L.T("Ferme d'abord tous les Roblox ouverts : ils empêchent d'en ouvrir d'autres.")); changed(); return; }
            // Un compte déjà ouvert libère sa place avant d'en reprendre une : il ne compte pas.
            int more = todo.FindAll(a => Instance(a.Id) == null).Count;
            if (eng.Cfg.MemGuard && !sure && !again && more > 0)
            {
                long free = Memory.Free(); int each = Memory.Each(eng.Items.FindAll(i => !i.Manual).ConvertAll(i => i.Pid)), room = Math.Max(0, Memory.Room(free, each) - jobs.Count - (running ? 1 : 0));
                if (room < more)
                {
                    var all = todo.ConvertAll(a => a.Id); var some = new List<string>(); int left = room; foreach (var a in todo) if (Instance(a.Id) != null || left-- > 0) some.Add(a.Id);
                    Say(L.T("Pas encore lancé : il ne reste que ") + Memory.Text(free) + L.T(" de mémoire libre. Réponds à la bulle en bas de l'écran.")); changed();
                    Tight(more, room, free, each, () => Launch(all.ToArray(), text, aim, swap, false, true), () => Launch(some.ToArray(), text, aim, swap, false, true)); return;
                }
            }
            foreach (var a in todo)
            {
                a.Busy = true; a.Failed = false; a.Status = running || jobs.Count > 0 ? L.T("En attente") : L.T("Connexion à Roblox…");
                var live = Instance(a.Id); if (live != null) live.LastFg = eng.Now; // fermeture voulue : pas d'alerte
                jobs.Enqueue(new Job { Again = again, Id = a.Id, Tracker = a.Tracker, Secret = a.Secret, Where = aim(), Text = text.Trim(), Close = live == null ? 0 : live.Pid, Spare = Key(where) });
            }
            if (!where.Home && where.Access == "" && (where.Follow == "" || where.Seek)) Remember(where);
            note = ""; changed(); Next(); Leaving();
        }

        // Un seul compte : retiré de la file, ou plus attendu si Roblox est en train de s'ouvrir.
        void Cancel(string id)
        {
            if (opening == id) { cancel = id; return; }
            int n = jobs.Count; for (int k = 0; k < n; k++) { var j = jobs.Dequeue(); if (j.Id != id) jobs.Enqueue(j); }
            if (jobs.Count < n) Set(id, "", false, false);
        }

        void Cancel()
        {
            while (jobs.Count > 0) { var a = vault.Find(jobs.Dequeue().Id); if (a != null) { a.Busy = false; a.Status = ""; } }
            changed();
        }

        void Next()
        {
            if (running || jobs.Count == 0) return;
            running = true; var j = jobs.Dequeue(); opening = j.Id; cancel = null; j.Fps = Own(j.Id); int delay = eng.Cfg.LaunchDelay; Set(j.Id, L.T("Connexion à Roblox…"), true, false);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null, fresh = null; bool expired = false;
                try { error = Go(j, out fresh, out expired); }
                catch (System.Security.Cryptography.CryptographicException) { error = L.T("Session illisible, reconnecte ce compte."); expired = true; }
                catch (System.ComponentModel.Win32Exception) { error = L.T("Roblox n'est pas installé, ou son lanceur est cassé."); }
                main(() =>
                {
                    opening = null; var a = vault.Find(j.Id); if (error == Stopped) { Set(j.Id, "", false, false); running = false; Next(); return; }
                    if (a != null) { a.Expired = expired; if (error == null) a.LastUse = a.Checked = DateTime.UtcNow; if (Import.Sane(fresh)) a.Secret = Vault.Seal(fresh); dirty = true; if (error != null) { string t = L.T("« ") + a.Name + L.T(" » : ") + error; if (j.Close != 0) Say(t); else eng.Log(t); } }
                    Set(j.Id, error ?? "", false, error != null);
                    // Un délai entre deux lancements, que Roblox ait le temps de s'ouvrir et ne bloque pas les connexions.
                    if (jobs.Count == 0 || stop) { running = false; Next(); return; }
                    // Roblox lit sa limite de FPS en démarrant : si le suivant en a une autre, on lui laisse le temps de lire la sienne.
                    if (delay < 3 && Own(jobs.Peek().Id) != j.Fps) delay = 3;
                    ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(delay * 1000); main(() => { running = false; Next(); }); });
                });
            });
        }

        void Set(string id, string status, bool busy, bool failed) { var a = vault.Find(id); if (a != null) { a.Status = status; a.Busy = busy; a.Failed = failed; } changed(); }

        const string Stopped = "annulé";

        // null si la fenêtre de ce compte est bien apparue.
        string Go(Job j, out string fresh, out bool expired)
        {
            expired = false; string cookie = Vault.Open(j.Secret), access, ticket;
            Answer r; fresh = null; if (j.Again) { string no = Same(j, cookie, out expired); if (no != null) return no; }
            if (j.Where.Seek)
            {
                string why = Roblox.Find(cookie, j.Id, j.Where, out r); if (r != Answer.Ok) { expired = r == Answer.Expired; return Cap(Reason(r)); }
                if (why != null) return why;
            }
            r = Roblox.Resolve(cookie, j.Where, out access);
            if (r == Answer.Ok && access == "") access = j.Spare; // la page du jeu ne donne pas toujours la clé
            if (r == Answer.Ok && j.Where.Link != "" && access == "") return L.T("Serveur privé introuvable, ou ce compte n'y a pas accès.");
            if (r != Answer.Ok) { expired = r == Answer.Expired; return j.Where.Share != "" && r == Answer.Refused ? L.T("Lien de serveur privé expiré ou refusé.") : Cap(Reason(r)); }
            r = Roblox.Ticket(cookie, out ticket, out fresh);
            // Des lancements très rapprochés peuvent faire patienter Roblox : on réessaie au lieu d'abandonner le compte.
            for (int k = 0; r == Answer.Busy && eng.Cfg.LaunchDelay < 3 && k < 4 && cancel != j.Id && !stop; k++) { main(() => Set(j.Id, L.T("Roblox demande d'attendre, nouvel essai…"), true, false)); Thread.Sleep(5000); r = Roblox.Ticket(cookie, out ticket, out fresh); }
            cookie = null;
            if (r != Answer.Ok) { expired = r == Answer.Expired; return Cap(Reason(r)); }
            // Seulement une fois le billet obtenu : si Roblox refuse, la partie en cours n'est pas perdue.
            if (j.Close != 0) { main(() => Set(j.Id, L.T("Fermeture de l'ancienne partie…"), true, false)); Shut(j.Close); for (int k = 0; k < 10 && !Heir(j.Close); k++) Thread.Sleep(200); }
            main(() => Set(j.Id, L.T("Ouverture de Roblox…"), true, false));
            if (cancel == j.Id) return Stopped;
            DropTrays(); Cap(true, j.Fps); int cap = Frames.Read() ?? Cfg.NoValue; var before = Windows(); Shell(Roblox.LaunchLink(ticket, j.Tracker, j.Where, access)); ticket = null;
            var sw = Stopwatch.StartNew(); double alive = 0; bool started = false;
            while (sw.Elapsed.TotalSeconds < 120 && !stop)
            {
                Thread.Sleep(300); if (cancel == j.Id) return Stopped;
                foreach (uint pid in Windows()) if (!before.Contains(pid)) { string t = Engine.TrackerOf(pid); if (t != null && t != j.Tracker) continue; uint own = pid; lock (sent) { if (j.Where.Follow != "") sent.Remove(j.Id); else sent[j.Id] = new Target { Place = j.Where.Place, Link = j.Where.Link, Share = j.Where.Share, Access = access, Owner = j.Where.Owner }; sentTo[j.Id] = own; } string key = access; main(() => { capAt[own] = cap; eng.Claim(own, j.Id); if (key != "") Known(j.Where, key); }); return null; }
                foreach (var p in Process.GetProcessesByName(Engine.Exe)) using (p) if (Engine.TrackerOf((uint)p.Id) == j.Tracker) { started = true; alive = sw.Elapsed.TotalSeconds; }
                // Roblox a démarré puis disparu sans laisser de fenêtre : inutile d'attendre plus.
                if (started && sw.Elapsed.TotalSeconds - alive > 10) return L.T("Roblox s'est refermé avant d'avoir ouvert sa fenêtre.");
            }
            return L.T("Roblox ne s'est pas ouvert. Il se met peut-être à jour : réessaie.");
        }

        // Les processus Roblox qui ont une vraie fenêtre.
        static HashSet<uint> Windows()
        {
            var l = new HashSet<uint>(); Native.EnumWindows((h, x) => { if (Engine.IsRoblox(h)) l.Add(Native.Pid(h)); return true; }, IntPtr.Zero); return l;
        }

        static void Shut(uint pid)
        {
            if (!Engine.IsRobloxProcess(pid)) return;
            try { using (var p = Process.GetProcessById((int)pid)) { p.CloseMainWindow(); if (!p.WaitForExit(6000)) { p.Kill(); p.WaitForExit(3000); } } }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        static string Cap(string s) { return char.ToUpper(s[0]) + s.Substring(1); }

        // Passe par le lanceur enregistré dans Windows, comme le site de Roblox.
        static void Shell(string link) { using (Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })) { } }

        // ------------------------------------------------------------ jeux

        // Garde les jeux lancés, le plus récent d'abord. Ceux de l'onglet Jeux ne bougent pas de place.
        void Remember(Target t)
        {
            var g = vault.Games.Find(x => x.Target == t.Text); if (g != null && g.Kept) return;
            if (g == null) g = new Game { Target = t.Text, Place = t.Place, Private = t.Private }; else vault.Games.Remove(g);
            vault.Games.Insert(0, g);
            for (int k = vault.Games.Count - 1; k >= 0; k--) if (!Fixed(vault.Games[k]) && vault.Games.FindAll(x => !Fixed(x)).Count > 12) vault.Games.RemoveAt(k);
            dirty = true; if (g.Name != "" || t.Place == "") return;
            ThreadPool.QueueUserWorkItem(delegate { string u, n, root; if (Roblox.Game(t.Place, out u, out n, out root) == Answer.Ok) main(() => { g.Name = n; g.Universe = u; Touch(); }); });
        }

        static bool Fixed(Game g) { return g.Star || g.Kept; }

        // La carte d'un jeu dans l'onglet Jeux. null s'il n'y est pas.
        Game Card(string universe) { return universe == "" ? null : vault.Games.Find(x => x.Kept && !x.Private && x.Universe == universe); }

        // ------------------------------------------------------------ recherche par nom

        int asked;
        // Répond : « GS » (texte, message), puis une ligne « GF » par jeu, puis « GE ». Seule la dernière recherche compte.
        void Search(string text)
        {
            int me = ++asked;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Found> list; var r = Roblox.Search(text, 12, out list); Action tell = () => main(() =>
                {
                    if (me != asked) return;
                    var b = new StringBuilder("GS\t" + text + "\t" + (r != Answer.Ok ? Cap(Reason(r)) : list.Count == 0 ? L.T("Aucun jeu ne correspond à « ") + text + L.T(" ».") : "") + "\n");
                    foreach (var f in list) b.Append("GF\t").Append(f.Universe).Append('\t').Append(f.Place).Append('\t').Append(f.Name).Append('\t').Append(f.Players).Append('\n');
                    emit(b.Append("GE\n").ToString());
                });
                tell();
                try { if (r == Answer.Ok && me == asked && Roblox.Icons(list)) tell(); } catch (WebException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
            });
        }

        // ------------------------------------------------------------ serveurs privés d'un jeu

        // Listes données par Roblox, par compte et par jeu. Les clés d'accès restent ici.
        readonly Dictionary<string, List<Server>> lists = new Dictionary<string, List<Server>>();

        void Servers(string id, string universe)
        {
            var a = vault.Find(id); var g = Card(universe); if (g == null) return;
            if (a == null) { Show(id, universe); return; }
            byte[] secret = a.Secret; string place = g.Place != "" ? g.Place : g.Target;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Server> list = null; Answer r; try { r = Roblox.Servers(Vault.Open(secret), place, out list); } catch (System.Security.Cryptography.CryptographicException) { r = Answer.Expired; }
                main(() => { if (r == Answer.Ok) Keep(id, universe, list); else if (r == Answer.Expired) { a.Expired = true; Touch(); } Show(id, universe, r == Answer.Ok ? "" : Cap(Reason(r))); });
            });
        }

        void Keep(string id, string universe, List<Server> list) { lists[id + "/" + universe] = list; listed[id + "/" + universe] = DateTime.UtcNow; if (Marry(universe, list)) Touch(); }
        readonly Dictionary<string, DateTime> listed = new Dictionary<string, DateTime>();

        void Show(string id, string universe) { Show(id, universe, ""); }
        // view : le volet ouvert, « @ » et le numéro d'un ami, ou vide pour celui d'un jeu.
        void Again(string id, string universe, string view) { if (view.StartsWith("@", StringComparison.Ordinal)) ShowPal(id, view.Substring(1), "", false); else Show(id, universe); }

        void Show(string id, string universe, string error) { Send(id, universe, error, false, Lines(id, universe, null)); }

        // Répond : « PS » (compte, jeu ou ami, message, recherche en cours), puis une ligne « PL » par serveur, puis « PE ». Favoris, puis les miens, puis les autres.
        void Send(string id, string key, string error, bool more, List<string[]> rows)
        {
            rows.Sort((x, y) => { int c = y[3].CompareTo(x[3]); if (c == 0) c = y[4].CompareTo(x[4]); if (c == 0 && key[0] == '@') c = string.Compare(x[2], y[2], StringComparison.CurrentCultureIgnoreCase); return c != 0 ? c : string.Compare(x[1], y[1], StringComparison.CurrentCultureIgnoreCase); });
            var b = new StringBuilder("PS\t" + id + "\t" + key + "\t" + error + "\t" + (more ? 1 : 0) + "\n"); foreach (var q in rows) b.Append("PL\t").Append(string.Join("\t", q)).Append('\n'); emit(b.Append("PE\n").ToString());
        }

        // Les serveurs privés connus d'un jeu pour ce compte. f : seulement ceux de cet ami, avec le nom du jeu.
        List<string[]> Lines(string id, string universe, Friend f)
        {
            List<Server> live; if (!lists.TryGetValue(id + "/" + universe, out live)) live = new List<Server>();
            var rows = new List<string[]>(); var card = f == null ? null : Info(universe); string game = card == null ? "" : card.Name;
            foreach (var s in live)
            {
                if (f != null && s.OwnerId != f.Id || vault.Games.Exists(x => x.Private && x.Universe == universe && x.Access != "" && !x.Target.StartsWith("vps:", StringComparison.Ordinal) && string.Equals(x.Access, s.Access, StringComparison.OrdinalIgnoreCase))) continue;
                var e = vault.Games.Find(x => x.Target == "vps:" + s.Id); bool mine = s.OwnerId == id, named = e != null && e.Label != "";
                rows.Add(new[] { "vps:" + s.Id, named ? e.Label : f != null || mine || s.Owner == "" ? s.Name : s.Owner, f != null ? game + (named ? " · " + s.Name : "") : mine ? L.T("À toi") : (named ? s.Owner + " · " : "") + s.Name, e != null && e.Star ? "1" : "0", mine ? "1" : "0", "0", Count(s), universe, Pinned(id, "vps:" + s.Id, s.Access) != null ? "1" : "0" });
            }
            var twice = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var links = vault.Games.FindAll(e => Linked(e) && e.Universe == universe); links.Sort((x, y) => Weight(y).CompareTo(Weight(x)));
            foreach (var e in links)
            {
                if (e.Access != "" && !twice.Add(e.Access)) continue; // deux liens vers le même serveur
                var s = live.Find(x => e.Access != "" && string.Equals(x.Access, e.Access, StringComparison.OrdinalIgnoreCase));
                if (f != null && !(s != null ? s.OwnerId == f.Id : string.Equals(e.Owner, f.Name, StringComparison.OrdinalIgnoreCase))) continue;
                rows.Add(new[] { e.Target, e.Label != "" ? e.Label : f == null && e.Owner != "" ? e.Owner : s != null && s.Name != "" ? s.Name : L.T("Serveur privé"), f != null ? game + L.T(" · Ajouté par lien") : (e.Label != "" && e.Owner != "" ? e.Owner + " · " : "") + L.T("Ajouté par lien"), e.Star ? "1" : "0", "0", "1", s == null ? "" : Count(s), universe, Pinned(id, e.Target, e.Access) != null ? "1" : "0" });
            }
            return rows;
        }

        static bool Linked(Game e) { return e.Private && !e.Target.StartsWith("vps:", StringComparison.Ordinal); }
        static int Weight(Game e) { return (e.Star ? 4 : 0) + (e.Label != "" ? 2 : 0) + (e.Kept ? 1 : 0); }

        // Retrouve les serveurs ajoutés par lien dans la liste donnée par Roblox, pour n'en garder qu'une fiche chacun. Vrai si quelque chose a changé.
        bool Marry(string universe, List<Server> list)
        {
            bool any = false;
            foreach (var e in vault.Games.FindAll(x => Linked(x) && x.Universe == universe))
            {
                if (e.Access == "")
                {
                    // Sans clé, le propriétaire suffit s'il n'a qu'un serveur que rien d'autre ne désigne déjà.
                    var his = e.Owner == "" ? new List<Server>() : list.FindAll(s => string.Equals(s.Owner, e.Owner, StringComparison.OrdinalIgnoreCase) && !vault.Games.Exists(x => Linked(x) && Same(x.Access, s.Access)));
                    if (his.Count != 1) continue; e.Access = his[0].Access; any = true;
                }
                var twin = list.Find(s => Same(s.Access, e.Access)); if (twin == null) continue;
                if (e.Owner == "" && twin.Owner != "") { e.Owner = twin.Owner; any = true; }
                // Le nom et l'étoile donnés à l'autre fiche passent sur celle-ci.
                var old = vault.Games.Find(x => x.Target == "vps:" + twin.Id); if (old == null) continue;
                e.Star |= old.Star; if (e.Label == "") e.Label = old.Label; vault.Games.Remove(old); any = true;
            }
            return any;
        }
        static bool Same(string a, string b) { return a != "" && string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        // La clé déjà connue d'un serveur privé ajouté par lien.
        string Key(Target t) { var g = t.Private ? vault.Games.Find(x => x.Target == t.Text) : null; return g == null ? "" : g.Access; }
        // Un lien vient d'être ouvert : sa clé dira si c'est un serveur déjà dans la liste.
        void Known(Target t, string key) { var g = t.Private ? vault.Games.Find(x => x.Target == t.Text) : null; if (g != null && g.Access != key) { g.Access = key; Touch(); } }

        static string Count(Server s) { return s.Max > 0 ? s.Playing + "/" + s.Max : ""; }

        // La fiche enregistrée d'un serveur, créée au besoin quand on le met en favori ou qu'on le renomme.
        Game Entry(string id, string universe, string key)
        {
            var g = vault.Games.Find(x => x.Private && x.Target == key); if (g != null) return g;
            List<Server> live; var card = Info(universe); if (card == null || !key.StartsWith("vps:", StringComparison.Ordinal) || !lists.TryGetValue(id + "/" + universe, out live)) return null;
            var s = live.Find(x => "vps:" + x.Id == key); if (s == null) return null;
            g = new Game { Target = key, Private = true, Kept = true, Place = card.Place, Universe = universe, Name = card.Name, Owner = s.Owner, Access = s.Access }; vault.Games.Add(g); return g;
        }

        void JoinServer(string id, string universe, string key, bool swap)
        {
            if (!key.StartsWith("vps:", StringComparison.Ordinal)) { if (vault.Games.Exists(x => x.Private && x.Target == key)) Launch(new[] { id }, key, "", swap); return; }
            List<Server> live; var card = Info(universe); var s = card != null && lists.TryGetValue(id + "/" + universe, out live) ? live.Find(x => "vps:" + x.Id == key) : null;
            if (s == null) { Say(L.T("Ce serveur n'est plus dans la liste de ce compte.")); changed(); return; }
            var own = vault.Games.Find(x => x.Target == key); if (own != null && own.Access == "") { own.Access = s.Access; Touch(); } // pour retrouver son nom parmi les jeux récents
            string place = card.Place, access = s.Access; Launch(new[] { id }, "", () => new Target { Place = place, Access = access }, swap);
        }

        // Un compte dont la session marche : celui choisi dans l'onglet Jeux, sinon le premier venu.
        Account Anyone() { var a = vault.Find(eng.Cfg.JoinWith); return a != null && !a.Expired ? a : vault.Accounts.Find(x => !x.Expired); }

        // id : le compte affiché dans le volet des serveurs privés, vide ailleurs.
        void AddGame(string text, string id)
        {
            var t = Target.Parse(text);
            if (t == null || t.Home || t.Seek) { Say(L.T("Jeu non reconnu. Mets le numéro du jeu, son lien, ou un lien de serveur privé.")); changed(); return; }
            string key = t.Text; var known = vault.Games.Find(x => x.Target == key);
            if (known != null && known.Kept && (!t.Private || Card(known.Universe) != null)) { Say(t.Private ? L.T("Ce serveur privé est déjà là.") : L.T("Ce jeu est déjà là.")); changed(); return; }
            var who = !t.Private ? null : vault.Find(id) ?? Anyone(); if (who != null && who.Expired) who = Anyone(); if (t.Private && who == null) { Say(L.T("Ajoute d'abord un compte : Roblox ne montre un serveur privé qu'à un compte connecté.")); changed(); return; }
            byte[] secret = who == null ? null : who.Secret; Say(L.T("Recherche sur Roblox…")); changed();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null, u = "", n = "", root = "", owner = "", access = ""; var r = Answer.Ok; List<Server> all = null;
                if (t.Private)
                {
                    string c; try { c = Vault.Open(secret); } catch (System.Security.Cryptography.CryptographicException) { c = ""; }
                    r = Roblox.Resolve(c, t, out access); if (r != Answer.Ok) error = r == Answer.Refused ? L.T("Ce lien de serveur privé est expiré ou refusé.") : Cap(Reason(r)); else { owner = Roblox.Owner(c, t, access); if (Roblox.Servers(c, t.Place, out all) != Answer.Ok) all = null; }
                }
                if (error == null) { r = Roblox.Game(t.Place, out u, out n, out root); if (r != Answer.Ok) error = r == Answer.Refused ? L.T("Aucun jeu ne porte ce numéro.") : Cap(Reason(r)); }
                main(() =>
                {
                    if (error != null) { Say(error); changed(); return; }
                    var card = Card(u); bool fresh = card == null;
                    if (fresh) { card = vault.Games.Find(x => !x.Private && x.Target == (t.Private ? root : key)); if (card == null) vault.Games.Add(card = new Game { Target = t.Private ? root : key }); card.Kept = true; card.Place = root; card.Universe = u; card.Name = n; }
                    if (t.Private)
                    {
                        string by = who.Id; var twin = access == "" ? null : vault.Games.Find(x => Linked(x) && x.Kept && x.Target != key && Same(x.Access, access));
                        if (twin != null) { Say(L.T("Tu as déjà ce serveur privé") + (twin.Label != "" ? L.T(" : « ") + twin.Label + L.T(" »") : twin.Owner != "" ? L.T(" : celui de ") + twin.Owner : "") + L.T(". Pas de doublon ajouté.")); Show(id != "" ? id : by, u); Touch(); return; }
                        var g = vault.Games.Find(x => x.Target == key); if (g == null) vault.Games.Add(g = new Game { Target = key });
                        g.Kept = g.Private = true; g.Place = t.Place; g.Universe = u; g.Name = n; if (owner != "") g.Owner = owner; if (access != "") g.Access = access;
                        if (all == null) lists.TryGetValue(by + "/" + u, out all); else Keep(by, u, all); if (all != null) Marry(u, all);
                        var same = all == null ? null : all.Find(x => Same(x.Access, g.Access));
                        if (same != null) Say(L.T("Tu avais déjà ce serveur") + (same.OwnerId == by ? L.T(", c'est le tien") : g.Owner != "" ? L.T(" grâce à ") + g.Owner : "") + L.T(" : il n'est pas ajouté en double, et tu peux maintenant copier son lien.") + (fresh ? L.T(" Son jeu est ajouté aussi.") : ""));
                        else Say((owner == "" ? L.T("Serveur privé") : L.T("Serveur privé de ") + owner) + L.T(" ajouté dans « ") + n + L.T(" »") + (fresh ? L.T(", que j'ai ajouté aussi.") : ".")); Show(id != "" ? id : who.Id, u);
                    }
                    else Say(fresh ? L.T("« ") + n + L.T(" » ajouté.") : L.T("« ") + n + L.T(" » est déjà là."));
                    Touch(); Pictures();
                });
            });
        }

        // Les images des jeux de l'onglet, sans session.
        void Pictures()
        {
            var todo = new List<Game>(); foreach (var g in vault.Games) if (g.Kept && !g.Private && g.Universe != "") todo.Add(new Game { Universe = g.Universe, Place = g.Place });
            foreach (var p in vault.Pasts) if (!todo.Exists(x => x.Universe == p.Universe)) todo.Add(new Game { Universe = p.Universe, Place = p.Place });
            ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (var g in todo)
                {
                    if (stop) return;
                    try { if (Roblox.Picture(g.Universe, g.Place)) main(() => { faces++; changed(); }); }
                    catch (WebException) { return; }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { return; }
                }
            });
        }

        // Visages d'amis et images de jeux retirés : effacés après un mois.
        void Tidy()
        {
            var keep = new HashSet<string>(); foreach (var a in vault.Accounts) keep.Add(Roblox.FacePath(a.Id)); foreach (string p in vault.Pals) keep.Add(Roblox.FacePath(p)); foreach (var g in vault.Games) if (g.Universe != "") { keep.Add(Roblox.PicturePath(g.Universe)); } foreach (var p in vault.Pasts) keep.Add(Roblox.PicturePath(p.Universe));
            foreach (string d in new[] { "visages", "jeux" })
                try { string p = Path.Combine(Cfg.Dir, d); if (Directory.Exists(p)) foreach (string f in Directory.GetFiles(p, "*.png")) if (!keep.Contains(f) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays > 30) File.Delete(f); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
        }

        // ------------------------------------------------------------ amis

        // Répond à l'interface : « FR » (compte, message, amis cachés), puis une ligne « FL » par ami, puis « FE ».
        void Friends(string id)
        {
            var a = vault.Find(id); if (a == null) return;
            byte[] secret = a.Secret;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Friend> list = null; int hidden = 0; Answer r;
                try { r = Roblox.Friends(Vault.Open(secret), id, out list, out hidden); } catch (System.Security.Cryptography.CryptographicException) { r = Answer.Expired; }
                if (r == Answer.Expired) main(() => { a.Expired = true; Touch(); });
                Tell(id, r == Answer.Ok ? "" : Cap(Reason(r)), hidden, list);
                bool more = false;
                if (r == Answer.Ok) try { foreach (var f in list) more |= Roblox.Face(f.Id); } catch (WebException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (more) Tell(id, "", hidden, list);
            });
        }

        void Tell(string id, string error, int hidden, List<Friend> list)
        {
            var b = new StringBuilder("FR\t" + id + "\t" + error + "\t" + hidden + "\n");
            if (list != null) foreach (var f in list) b.Append("FL\t").Append(f.Id).Append('\t').Append(f.Name).Append('\t').Append(f.Display).Append('\t').Append(f.Universe).Append('\t').Append(f.Game).Append('\n');
            string s = b.Append("FE\n").ToString(); main(() => emit(s));
        }

        // ------------------------------------------------------------ onglet Amis

        // Gardés le temps de la session : amis par compte, jeux où mènent leurs serveurs, serveurs partagés avec chaque compte.
        readonly Dictionary<string, List<Friend>> circles = new Dictionary<string, List<Friend>>(); readonly Dictionary<string, Game> spots = new Dictionary<string, Game>();
        readonly Dictionary<string, List<Server>> shared = new Dictionary<string, List<Server>>(); readonly Dictionary<string, DateTime> sharedAt = new Dictionary<string, DateTime>();
        readonly HashSet<string> calling = new HashSet<string>(); bool facing; volatile int palAsk;

        // Le nom d'un jeu pour les statistiques, null s'il est inconnu.
        public string GameName(string universe) { var g = Info(universe); return g == null || g.Name == "" ? null : g.Name; }

        // Où est ce jeu : sa carte de l'onglet Jeux, sinon ce qu'on en a appris par les amis ou par un serveur gardé.
        Game Info(string universe)
        {
            var g = Card(universe); if (g != null) return g.Place != "" ? g : new Game { Universe = universe, Place = g.Target, Name = g.Name };
            if (spots.TryGetValue(universe, out g) && g.Name != "") return g;
            return vault.Games.Find(x => x.Universe == universe && universe != "" && x.Place != "" && x.Name != "") ?? g;
        }

        void Spot(string universe, string place, string name) { Game g; if (universe == "" || place == "") return; if (!spots.TryGetValue(universe, out g)) spots[universe] = g = new Game { Universe = universe, Place = place }; if (g.Name == "") g.Name = name; }

        void Pals(string id, bool fresh)
        {
            var a = vault.Find(id); if (a == null || !calling.Add(id)) return;
            byte[] secret = a.Secret;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Friend> list = null; Answer r; try { r = Roblox.Circle(Vault.Open(secret), id, fresh, out list); } catch (System.Security.Cryptography.CryptographicException) { r = Answer.Expired; }
                main(() =>
                {
                    calling.Remove(id); if (r == Answer.Ok) { circles[id] = list; foreach (var f in list) Spot(f.Universe, f.Place, f.Game); } else if (r == Answer.Expired) { a.Expired = true; Touch(); }
                    Tell(id, r == Answer.Ok ? "" : Cap(Reason(r))); if (r == Answer.Ok) PalFaces(id, list);
                });
            });
        }

        // Favoris et connectés d'abord : ce sont eux qu'on voit.
        void PalFaces(string id, List<Friend> list)
        {
            if (facing) return; facing = true;
            var ids = new List<string>(); for (int k = 3; k >= 0; k--) foreach (var f in list) if ((vault.Pals.Contains(f.Id) ? 3 : f.State) == k) ids.Add(f.Id);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Roblox.Faces(ids, () => stop, () => main(() => Tell(id, ""))); } catch (WebException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
                main(() => facing = false);
            });
        }

        // Répond : « AS » (compte, message), puis une ligne « AL » par ami, puis « AE ».
        void Tell(string id, string error)
        {
            List<Friend> list; if (!circles.TryGetValue(id, out list)) list = new List<Friend>();
            var b = new StringBuilder("AS\t" + id + "\t" + error + "\n");
            foreach (var f in list) b.Append("AL\t").Append(f.Id).Append('\t').Append(f.Name).Append('\t').Append(f.Display).Append('\t').Append(f.State).Append('\t').Append(f.Place != "" ? 1 : 0).Append('\t').Append(f.Game).Append('\t').Append(vault.Pals.Contains(f.Id) ? 1 : 0).Append('\t').Append(vault.Bells.ContainsKey(f.Id) ? 1 : 0).Append('\t').Append(f.Universe).Append('\t').Append(Chosen(f.Id)).Append('\n');
            emit(b.Append("AE\n").ToString());
        }

        // Les jeux choisis pour la cloche d'un ami : « numéro|nom » séparés par « ; ».
        string Chosen(string pal) { Dictionary<string, string> d; if (!vault.BellGames.TryGetValue(pal, out d)) return ""; var l = new List<string>(); foreach (var g in d) l.Add(g.Key + "|" + g.Value.Replace(";", ",")); return string.Join(";", l); }

        // ------------------------------------------------------------ alerte quand un ami favori entre en jeu

        class Seen { public string Universe = ""; public DateTime Last = DateTime.MinValue; }

        // Every : secondes entre deux demandes, une seule par compte. Quiet : minutes hors jeu avant de prévenir de nouveau, car changer de serveur fait sortir un instant.
        const int Every = 60; const double Quiet = 5;
        readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>(); DateTime nextWatch; bool watching; readonly Live live;
        // Compte, ami.
        public event Action<string, Friend> PalIn = delegate { };

        void Bell(string id, string pal)
        {
            if (!vault.Pals.Contains(pal) || vault.Find(id) == null) return;
            List<Friend> list; var f = circles.TryGetValue(id, out list) ? list.Find(x => x.Id == pal) : null; string name = f == null ? L.T("cet ami") : f.Name;
            if (vault.Bells.Remove(pal)) { vault.BellGames.Remove(pal); Say(L.T("Tu ne seras plus prévenu pour ") + name + "."); }
            else
            {
                vault.Bells[pal] = id; if (f != null) Note(f, false);
                Say(eng.Cfg.PalAlert ? L.T("Tu seras prévenu quand ") + name + L.T(" entrera en jeu.") : L.T("Cloche allumée pour ") + name + L.T(", mais les alertes d'amis sont coupées dans Réglages."));
            }
            Touch(); Tell(id, "");
        }

        // Retient où est l'ami. Vrai s'il vient d'entrer en jeu ; jamais la première fois qu'on le regarde.
        bool Note(Friend f, bool tell)
        {
            Seen s; bool fresh = !seen.TryGetValue(f.Id, out s); if (fresh) seen[f.Id] = s = new Seen(); if (f.State != 2) return false;
            bool enter = !fresh && tell && ((DateTime.UtcNow - s.Last).TotalMinutes > Quiet || f.Universe != "" && s.Universe != "" && f.Universe != s.Universe);
            s.Last = DateTime.UtcNow; if (f.Universe != "") s.Universe = f.Universe; return enter;
        }

        // Vrai si cette partie mérite une alerte : tous les jeux, ou seulement ceux choisis pour cet ami.
        bool Cares(Friend f) { Dictionary<string, string> d; return !vault.BellGames.TryGetValue(f.Id, out d) || d.Count == 0 || d.ContainsKey(f.Universe); }

        void BellGame(string pal, string universe, string name)
        {
            Dictionary<string, string> d; if (!vault.BellGames.TryGetValue(pal, out d)) vault.BellGames[pal] = d = new Dictionary<string, string>();
            if (!d.Remove(universe)) d[universe] = name.Replace("|", " "); if (d.Count == 0) vault.BellGames.Remove(pal);
        }

        void Came(string id, Friend f)
        {
            if (!Note(f, true) || !vault.Bells.ContainsKey(f.Id) || !eng.Cfg.PalAlert || !Cares(f)) return;
            eng.Log(f.Name + L.T(" est entré en jeu") + (f.Game != "" ? " : " + f.Game : "") + "."); PalIn(id, f);
        }

        // Roblox vient d'annoncer un changement de statut.
        void News(string id, List<Friend> got)
        {
            if (stop) return; List<Friend> all; circles.TryGetValue(id, out all); bool shown = false;
            foreach (var f in got)
            {
                Spot(f.Universe, f.Place, f.Game); var x = all == null ? null : all.Find(y => y.Id == f.Id);
                if (x != null && (x.State != f.State || x.Universe != f.Universe)) { x.State = f.State; x.Place = f.Place; x.Universe = f.Universe; x.Game = f.Game; shown = true; }
                string by; if (vault.Bells.TryGetValue(f.Id, out by) && by == id) Came(id, f);
            }
            if (shown) Tell(id, "");
        }

        // Une connexion en direct par compte qui a des cloches, et aucune si les alertes sont coupées.
        void Tune()
        {
            var want = new Dictionary<string, byte[]>(); if (eng.Cfg.PalAlert) foreach (string id in vault.Bells.Values) { var a = vault.Find(id); if (a != null && !a.Expired) want[id] = a.Secret; }
            live.Set(want);
        }

        void Watch()
        {
            Tune(); if (watching || !eng.Cfg.PalAlert || vault.Bells.Count == 0 || DateTime.UtcNow < nextWatch) return;
            nextWatch = DateTime.UtcNow.AddSeconds(Every); var by = new Dictionary<Account, List<Friend>>();
            foreach (var b in vault.Bells) { var a = vault.Find(b.Value); if (a == null || a.Expired) continue; List<Friend> l; if (!by.TryGetValue(a, out l)) by[a] = l = new List<Friend>(); l.Add(new Friend { Id = b.Key }); }
            if (by.Count == 0) return; watching = true; var keys = new Dictionary<Account, byte[]>(); foreach (var a in by.Keys) keys[a] = a.Secret;
            ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (var p in by)
                {
                    if (stop) return; Answer r; try { r = Roblox.Presence(Vault.Open(keys[p.Key]), p.Value); if (r == Answer.Ok) Roblox.Names(p.Value); } catch (System.Security.Cryptography.CryptographicException) { r = Answer.Expired; }
                    var a = p.Key; var list = p.Value;
                    main(() =>
                    {
                        if (r == Answer.Expired) { a.Expired = true; Say(L.T("Session expirée pour « ") + a.Name + L.T(" » : les alertes de ses amis sont en attente.")); Touch(); }
                        if (r == Answer.Ok) foreach (var f in list) Came(a.Id, f);
                    });
                }
                main(() => watching = false);
            });
        }

        void ShowPal(string id, string pal, string error, bool more)
        {
            List<Friend> list; var f = circles.TryGetValue(id, out list) ? list.Find(x => x.Id == pal) : null; if (f == null) return;
            var all = new HashSet<string>(); foreach (string k in lists.Keys) if (k.StartsWith(id + "/", StringComparison.Ordinal)) all.Add(k.Substring(id.Length + 1)); foreach (var g in vault.Games) if (g.Private && g.Universe != "") all.Add(g.Universe);
            var rows = new List<string[]>(); foreach (string u in all) rows.AddRange(Lines(id, u, f)); Send(id, "@" + pal, error, more, rows);
        }

        // Roblox ne donne les serveurs d'un ami que jeu par jeu. On demande donc les jeux où il en partage un, puis celui où il joue, puis ceux de l'onglet Jeux.
        void PalServers(string id, string pal)
        {
            List<Friend> list; var a = vault.Find(id); var f = circles.TryGetValue(id, out list) ? list.Find(x => x.Id == pal) : null; if (a == null || f == null) return;
            int me = ++palAsk; byte[] secret = a.Secret; ShowPal(id, pal, "", true);
            DateTime at; bool ask = !sharedAt.TryGetValue(id, out at) || (DateTime.UtcNow - at).TotalMinutes > 5;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string c; try { c = Vault.Open(secret); } catch (System.Security.Cryptography.CryptographicException) { c = ""; }
                // Si cette liste-là manque, les jeux connus suffisent à en trouver une partie.
                var first = Answer.Ok; if (ask) { List<Server> got; first = Roblox.Shared(c, out got); if (first == Answer.Ok) main(() => { shared[id] = got; sharedAt[id] = DateTime.UtcNow; foreach (var s in got) Spot(s.Universe, s.Place, ""); }); }
                main(() =>
                {
                    if (me != palAsk) return;
                    var todo = new List<string>(); Action<string> add = u => { if (u != "" && !todo.Contains(u) && Info(u) != null) todo.Add(u); }; List<Server> known;
                    if (shared.TryGetValue(id, out known)) foreach (var s in known) if (s.OwnerId == pal) add(s.Universe);
                    if (f.Place != "") add(f.Universe); foreach (var g in vault.Games) if (g.Private && string.Equals(g.Owner, f.Name, StringComparison.OrdinalIgnoreCase)) add(g.Universe); foreach (var g in vault.Games) if (g.Kept && !g.Private) add(g.Universe);
                    var nameless = todo.FindAll(u => Info(u).Name == "");
                    todo.RemoveAll(u => { DateTime t; return listed.TryGetValue(id + "/" + u, out t) && (DateTime.UtcNow - t).TotalMinutes < 2; });
                    var places = todo.ConvertAll(u => Info(u).Place); ThreadPool.QueueUserWorkItem(delegate { Hunt(a, pal, c, me, first, todo, places, nameless); });
                });
            });
        }

        void Hunt(Account a, string pal, string cookie, int me, Answer first, List<string> todo, List<string> places, List<string> nameless)
        {
            if (nameless.Count > 0) { var names = Roblox.Titles(nameless); main(() => { foreach (var n in names) { Game g; if (spots.TryGetValue(n.Key, out g)) g.Name = n.Value; } }); }
            string error = first == Answer.Ok || first == Answer.Refused ? "" : Cap(Reason(first));
            for (int k = 0; k < todo.Count && k < 60; k++)
            {
                if (stop || me != palAsk) return;
                List<Server> got; var r = Roblox.Servers(cookie, places[k], out got); string u = todo[k];
                if (r == Answer.Refused) continue; // jeu retiré ou sans serveurs privés
                if (r != Answer.Ok) { error = Cap(Reason(r)); if (r == Answer.Expired) main(() => { a.Expired = true; Touch(); }); break; }
                main(() => { Keep(a.Id, u, got); if (me == palAsk && got.Exists(x => x.OwnerId == pal)) ShowPal(a.Id, pal, "", true); });
            }
            main(() => { if (me == palAsk) ShowPal(a.Id, pal, error, false); });
        }

        // ------------------------------------------------------------ réglages d'un compte, ouvert ou non

        static readonly Slot blank = new Slot();

        // who : numéro d'un compte, ou « # » et celui d'une instance sans compte connu.
        void Option(string who, string key, string value)
        {
            int n; int.TryParse(value, out n); int k; Instance i = who.StartsWith("#", StringComparison.Ordinal) ? int.TryParse(who.Substring(1), out k) ? eng.Find(k) : null : Instance(who);
            var s = i != null ? i.S : vault.Find(who) != null ? eng.SlotFor(who) : null; if (s == null) return;
            switch (key)
            {
                case "on": if (i != null) eng.SetEnabled(i, n == 1); else s.Enabled = n == 1; break;
                case "min": double m = Duration.Snap(Duration.Unwire(value, s.Interval), Cfg.MinInterval, Cfg.MaxInterval); if (i != null) eng.SetInterval(i, m); else s.Interval = m; break;
                case "mode": if (i != null) eng.SetMode(i, n); else s.Mode = Math.Max(0, Math.Min(2, n)); break;
                case "mute": if (i != null) eng.SetMute(i, n == 1); else s.Mute = n == 1; break;
                case "remind": s.Remind = Math.Max(1, Math.Min(Cfg.MaxRemind, n)); break;
                case "fps": s.Fps = Math.Max(-1, Math.Min(Cfg.MaxCap, n)); if (s.Fps != 0) wrote.Add(Rate(s.Fps)); break;
                default: return;
            }
            eng.Cfg.Dirty = true;
        }

        // Ferme la fenêtre d'un compte. La copie cachée est arrêtée ensuite par Leftover.
        void Quit(Instance i)
        {
            if (i == null || i.Manual) return; i.LastFg = eng.Now; uint pid = i.Pid; ThreadPool.QueueUserWorkItem(delegate { Shut(pid); });
        }

        // ------------------------------------------------------------ équipes

        // old : l'équipe à remplacer, vide pour une nouvelle.
        void Put(string old, string name, string ids, string target)
        {
            name = Cfg.Clean(name, 30).Replace("|", " "); var t = Target.Parse(target); if (name == "") return;
            if (t == null) { Say(L.T("Jeu non reconnu : l'équipe n'a pas été enregistrée.")); changed(); return; }
            var l = new Team { Name = name, Target = t.Text }; foreach (string id in ids.Split(',')) if (vault.Find(id) != null && !l.Ids.Contains(id)) l.Ids.Add(id); if (l.Ids.Count == 0) return;
            int at = vault.Teams.FindIndex(x => x.Name == old); vault.Teams.RemoveAll(x => x.Name == old || x.Name == name); vault.Teams.Insert(at < 0 || at > vault.Teams.Count ? vault.Teams.Count : at, l);
            if (!t.Home && !t.Private && !t.Seek) Remember(t); Say(L.T("Équipe « ") + name + L.T(" » enregistrée.")); Touch();
        }

        void Go(Team t) { Launch(t.Ids.ToArray(), t.Target, "", false); }

        // Le nom de l'endroit où mène ce texte, s'il est connu.
        string Where(string target) { if (target == "") return L.T("Accueil de Roblox"); if (target[0] == '@') return target; var g = vault.Games.Find(x => x.Target == target); return g == null || g.Name == "" ? L.T("Jeu ") + (target.Length < 20 ? target : L.T("privé")) : g.Private ? g.Name + L.T(" (privé)") : g.Name; }

        // ------------------------------------------------------------ dernières parties

        // Retenues par compte, et montrées dans le tableau de bord du compte.
        const int Keepsakes = 30, Short = 6;
        readonly Dictionary<uint, DateTime> noted = new Dictionary<uint, DateTime>();

        // Le journal de chaque Roblox dit dans quel jeu il est : une partie nouvelle est retenue.
        void Follow()
        {
            foreach (var i in eng.Items)
            {
                var w = i.Log == null ? null : i.Log.Where; if (w == null || i.Account == null || vault.Find(i.Account) == null) continue;
                DateTime at; bool first = !noted.TryGetValue(i.Pid, out at); if (!first && at == w.At) continue; noted[i.Pid] = w.At;
                if (vault.Pasts.Exists(x => x.Account == i.Account && x.Universe == w.Universe && Math.Abs((x.At - w.At).TotalSeconds) < 2)) continue; // déjà retenue avant un redémarrage de l'app
                Target t; uint to; lock (sent) { sent.TryGetValue(i.Account, out t); if (!sentTo.TryGetValue(i.Account, out to) || to != i.Pid) t = null; } var p = new Past { Account = i.Account, Universe = w.Universe, Place = w.Place, At = w.At };
                // Changer de monde dans le même jeu laisse dans le même serveur privé ; changer de jeu, non.
                var before = vault.Pasts.Find(x => x.Account == i.Account); bool stay = t != null && t.Access != "" && (first || before != null && before.Universe == w.Universe && before.Private);
                if (stay) { p.Share = t.Share; p.Link = t.Link; p.Access = t.Access; p.Place = t.Place; var g = vault.Games.Find(x => Same(x.Access, t.Access)); p.Owner = g == null ? "" : g.Owner; if (p.Owner == "") p.Owner = Host(t.Access); if (p.Owner == "" && g != null) p.Owner = g.Label; }
                vault.Pasts.RemoveAll(x => x.Account == p.Account && x.Universe == p.Universe && x.Access == p.Access); vault.Pasts.Insert(0, p);
                var mine = vault.Pasts.FindAll(x => x.Account == p.Account); for (int k = Keepsakes; k < mine.Count; k++) vault.Pasts.Remove(mine[k]);
                Naming(p); Touch(); Relate(p.Account);
            }
            if (noted.Count > 200) noted.Clear();
        }

        // ------------------------------------------------------------ jeux favoris mis à jour

        // Every2 : secondes entre deux regards. Calm : heures avant de reparler du même jeu, car certains sont mis à jour dix fois par jour.
        const int Every2 = 600, Calm = 6; DateTime nextFresh = DateTime.UtcNow.AddSeconds(30); bool reading;
        readonly Dictionary<string, DateTime> told = new Dictionary<string, DateTime>();
        // Noms des jeux qui viennent d'être mis à jour, et depuis quand pour le plus récent.
        public event Action<List<string>, DateTime> Updated = delegate { };

        void Fresh()
        {
            if (reading || DateTime.UtcNow < nextFresh) return; nextFresh = DateTime.UtcNow.AddSeconds(Every2);
            var l = new List<string>(); foreach (var g in vault.Games) if (g.Star && g.Kept && !g.Private && Regex.IsMatch(g.Universe, "^[0-9]{1,18}$") && !l.Contains(g.Universe)) l.Add(g.Universe);
            foreach (string old in new List<string>(vault.Builds.Keys)) if (!l.Contains(old)) { vault.Builds.Remove(old); dirty = true; }
            if (l.Count == 0) return; reading = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, KeyValuePair<DateTime, string>> got = null; try { got = Roblox.Builds(l); } catch (WebException) { } catch (IOException) { }
                main(() => { reading = false; if (got != null) Compare(got); });
            });
        }

        void Compare(Dictionary<string, KeyValuePair<DateTime, string>> got)
        {
            var names = new List<string>(); var last = DateTime.MinValue; var now = DateTime.UtcNow;
            foreach (var g in got)
            {
                DateTime was, said; bool known = vault.Builds.TryGetValue(g.Key, out was); if (known && g.Value.Key <= was) continue;
                vault.Builds[g.Key] = g.Value.Key; Touch();
                // Un favori tout neuf, ou une mise à jour d'il y a longtemps : rien d'utile à annoncer.
                if (!known || (now - g.Value.Key).TotalHours > 24 || told.TryGetValue(g.Key, out said) && (now - said).TotalHours < Calm) continue;
                told[g.Key] = now; names.Add(g.Value.Value); if (g.Value.Key > last) last = g.Value.Key;
            }
            if (names.Count == 0) return; eng.Log((names.Count == 1 ? L.T("Jeu mis à jour : ") : L.T("Jeux mis à jour : ")) + string.Join(", ", names) + ".");
            if (eng.Cfg.GameAlert) Updated(names, last);
        }

        // Minutes depuis la dernière mise à jour d'un jeu favori. -1 : inconnue ou plus d'un jour.
        int Age(string universe) { DateTime at; if (!vault.Builds.TryGetValue(universe, out at)) return -1; double m = (DateTime.UtcNow - at).TotalMinutes; return m > 1440 ? -1 : (int)Math.Max(0, m); }

        // À qui est ce serveur, d'après les listes déjà lues.
        string Host(string access) { foreach (var l in lists.Values) { var s = l.Find(x => Same(x.Access, access)); if (s != null) return s.Owner; } return ""; }

        void Naming(Past p)
        {
            var g = Info(p.Universe); if (g != null && g.Name != "") { p.Name = g.Name; if (!p.Private && g.Place != "") p.Place = g.Place; }
            ThreadPool.QueueUserWorkItem(delegate
            {
                string u, n = p.Name, root = p.Place;
                if (n == "") { if (Roblox.Game(p.Place, out u, out n, out root) != Answer.Ok || n == "") return; main(() => { p.Name = n.Replace("|", " "); if (!p.Private) p.Place = root; Spot(p.Universe, root, n); Touch(); Relate(p.Account); }); }
                try { if (Roblox.Picture(p.Universe, root)) main(() => { faces++; changed(); }); } catch (WebException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
            });
        }

        // Le compte dont l'interface montre les parties. Répond : « VS » (compte), puis une ligne « VL » par partie (clé, jeu, détail), puis « VE ».
        string asking = "";
        void Pasts(string id)
        {
            asking = id; var b = new StringBuilder("VS\t" + id + "\n"); int n = 0;
            foreach (var p in vault.Pasts) if (p.Account == id && n++ < Short) b.Append("VL\t").Append(Mark(p)).Append('\t').Append(p.Name == "" ? L.T("Jeu ") + p.Place : p.Name).Append('\t').Append(p.Private ? L.T("serveur privé") + (p.Owner == "" ? "" : L.T(" de ") + p.Owner) + " · " : "").Append(When(p.At)).Append('\n');
            emit(b.Append("VE\n").ToString());
        }

        // Le compte dont l'onglet Jeux montre les jeux récents. Répond : « RS » (compte), puis une ligne « RL » par jeu (clé, jeu, univers, lieu, privé, à qui, quand), puis « RE ».
        string recalling = "";
        void Recents(string id)
        {
            recalling = id; var b = new StringBuilder("RS\t" + id + "\n"); var me = vault.Find(id); Fetch(me);
            foreach (var p in vault.Pins) if (p.Account == id)
            {
                var g = vault.Games.Find(x => x.Label != "" && (x.Target == p.Key || Same(x.Access, p.Access)));
                b.Append("RP\t").Append(p.Id).Append('\t').Append(g != null ? g.Label : p.Owner == "" ? L.T("Serveur privé") : me != null && p.Owner == me.Name ? L.T("Ton serveur") : L.T("Serveur de ") + p.Owner).Append('\t').Append(p.Universe).Append('\t').Append(p.Place).Append("\t1\t").Append(p.Name == "" ? L.T("Jeu ") + p.Place : p.Name).Append("\t\n");
            }
            var rows = new List<string>(); var at = new List<string>();
            foreach (var p in vault.Pasts) if (p.Account == id)
            {
                // Le nom donné depuis à ce serveur, sinon son propriétaire.
                var g = vault.Games.Find(x => x.Label != "" && Same(x.Access, p.Access)); string of = g != null ? L.T("Privé : ") + g.Label : p.Owner != "" ? L.T("Privé de ") + p.Owner : L.T("Serveur privé");
                at.Add(p.Universe); var l = new StringBuilder(); rows.Add(""); l.Append("RL\t").Append(Mark(p)).Append('\t').Append(p.Name == "" ? L.T("Jeu ") + p.Place : p.Name).Append('\t').Append(p.Universe).Append('\t').Append(p.Place).Append('\t').Append(p.Private ? 1 : 0).Append('\t').Append(p.Private ? of : L.T("Serveur public")).Append('\t').Append(Cap(When(p.At))).Append('\t').Append(p.Private && Pinned(id, "", p.Access) != null ? 1 : 0).Append("\t0\n"); rows[rows.Count - 1] = l.ToString();
            }
            // Les jeux que seul Roblox connaît se glissent à leur place : juste après celui qui les précède dans sa liste.
            List<Found> far; int cur = -1;
            if (played.TryGetValue(id, out far)) foreach (var f in far)
            {
                int k = at.IndexOf(f.Universe); if (k >= 0) { cur = Math.Max(cur, k); continue; } if (vault.Hidden.Contains(id + "|" + f.Universe)) continue;
                cur++; at.Insert(cur, f.Universe); rows.Insert(cur, "RL\tr:" + f.Universe + "\t" + f.Name + "\t" + f.Universe + "\t" + f.Place + "\t0\t" + L.T("Joué sur Roblox") + "\t\t0\t1\n");
            }
            foreach (string l in rows) b.Append(l); emit(b.Append("RE\n").ToString());
        }

        // Les derniers jeux de chaque compte selon Roblox, relus au plus toutes les cinq minutes et seulement si l'onglet Jeux les montre.
        readonly Dictionary<string, List<Found>> played = new Dictionary<string, List<Found>>(); readonly Dictionary<string, DateTime> playedAt = new Dictionary<string, DateTime>();
        const int Stale5 = 5;
        void Fetch(Account a)
        {
            DateTime t; if (a == null || a.Expired || playedAt.TryGetValue(a.Id, out t) && (DateTime.UtcNow - t).TotalMinutes < Stale5) return; bool first = !playedAt.ContainsKey(a.Id); playedAt[a.Id] = DateTime.UtcNow; string id = a.Id, name = a.Name; byte[] secret = a.Secret;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Found> got = null; string seen = ""; Answer r; try { r = Roblox.Played(Vault.Open(secret), out got, out seen); } catch (System.Security.Cryptography.CryptographicException) { return; }
                main(() =>
                {
                    if (r == Answer.Ok && got.Count > 0) { played[id] = got; if (recalling == id) Recents(id); }
                    if (!first) return;
                    if (r != Answer.Ok) eng.Log(L.T("Jeux récents de ") + name + L.T(" : ") + Reason(r)); else if (got.Count == 0) eng.Log(L.T("Jeux récents de ") + name + L.T(" : Roblox n'en a donné aucun. Rubriques reçues : ") + (seen == "" ? L.T("aucune") : seen) + "."); else eng.Log(L.T("Jeux récents de ") + name + L.T(" : ") + got.Count + L.T(" reçus de Roblox."));
                });
                if (r != Answer.Ok) return;
                foreach (var f in got) { if (stop) return; try { if (Roblox.Picture(f.Universe, f.Place)) main(() => { faces++; changed(); }); } catch (WebException) { return; } catch (IOException) { } catch (UnauthorizedAccessException) { return; } }
            });
        }

        // ------------------------------------------------------------ serveurs épinglés

        Pin Pinned(string id, string key, string access) { return vault.Pins.Find(x => x.Account == id && (key != "" && x.Key == key || Same(x.Access, access))); }

        void PinAdd(Pin p) { p.Id = Guid.NewGuid().ToString("N").Substring(0, 10); foreach (string bad in new[] { "|", "\n", "\t" }) { p.Owner = p.Owner.Replace(bad, " "); p.Name = p.Name.Replace(bad, " "); } vault.Pins.Add(p); Touch(); Relate(p.Account); }

        // Épingle un serveur de la liste d'un jeu, ou le détache s'il l'est déjà.
        void PinServer(string id, string universe, string key)
        {
            var a = vault.Find(id); if (a == null) return; var card = Info(universe); var g = vault.Games.Find(x => x.Target == key); List<Server> live; var s = key.StartsWith("vps:", StringComparison.Ordinal) && lists.TryGetValue(id + "/" + universe, out live) ? live.Find(x => "vps:" + x.Id == key) : null;
            string access = s != null ? s.Access : g != null ? g.Access : ""; var old = Pinned(id, key, access); if (old != null) { vault.Pins.Remove(old); Touch(); Relate(id); return; }
            string place = card != null ? card.Place : g != null ? g.Place : ""; if (place == "" || s == null && (g == null || !Linked(g))) return;
            PinAdd(new Pin { Account = id, Universe = universe, Place = place, Key = key, Access = access, Owner = s != null ? s.OwnerId == id ? a.Name : s.Owner : g.Owner, Name = card != null && card.Name != "" ? card.Name : g != null ? g.Name : "" });
        }

        // La même chose depuis une partie récente.
        void PinPast(string id, string mark)
        {
            var p = vault.Pasts.Find(x => x.Account == id && Mark(x) == mark); if (p == null || !p.Private) return; var old = Pinned(id, "", p.Access); if (old != null) { vault.Pins.Remove(old); Touch(); Relate(id); return; }
            var g = vault.Games.Find(x => Same(x.Access, p.Access)); string key = g != null ? g.Target : new Target { Place = p.Place, Link = p.Link, Share = p.Share }.Text;
            PinAdd(new Pin { Account = id, Universe = p.Universe, Place = p.Place, Key = key, Access = p.Access, Owner = p.Owner, Name = p.Name });
        }

        // before : l'épingle devant laquelle la poser. Vide : à la fin.
        void PinMove(string id, string pin, string before)
        {
            var p = vault.Pins.Find(x => x.Account == id && x.Id == pin); if (p == null || pin == before) return; vault.Pins.Remove(p); int k = vault.Pins.FindIndex(x => x.Account == id && x.Id == before); if (k < 0) vault.Pins.Add(p); else vault.Pins.Insert(k, p); Touch(); Relate(id);
        }

        // Une partie de ce compte a changé : l'interface le sait, si elle la montre.
        void Relate(string id) { if (asking == id) Pasts(id); if (recalling == id) Recents(id); }

        static string Mark(Past p) { return p.Universe + "." + p.At.ToFileTimeUtc(); }

        static string When(DateTime utc)
        {
            var t = utc.ToLocalTime(); int d = (DateTime.Now.Date - t.Date).Days; return (d <= 0 ? L.T("aujourd'hui") : d == 1 ? L.T("hier") : d < 7 ? t.ToString("dddd", L.Culture) : L.T("le ") + t.ToString(L.En ? "MMM d" : "dd/MM", L.Culture)) + L.T(" à ") + t.ToString("HH:mm");
        }

        void Rejoin(string id, string mark, bool swap)
        {
            List<Found> far; var f = mark.StartsWith("r:", StringComparison.Ordinal) && played.TryGetValue(id, out far) ? far.Find(x => "r:" + x.Universe == mark) : null; if (f != null) { Launch(new[] { id }, f.Place, "", swap); return; }
            var p = vault.Pasts.Find(x => x.Account == id && Mark(x) == mark); if (p == null) return;
            // Un jeu public se rejoint par son entrée : Roblox refuse souvent d'aller droit dans un de ses autres mondes.
            var g = p.Private ? null : Info(p.Universe); string place = g != null && g.Place != "" ? g.Place : p.Place;
            // La clé suffit ; le lien ne sert que si elle manque.
            Launch(new[] { id }, "", () => new Target { Place = place, Link = p.Access != "" ? "" : p.Link, Share = p.Access != "" ? "" : p.Share, Access = p.Access }, swap);
        }

        // ------------------------------------------------------------ état envoyé à l'interface (jamais de session)

        public string Snapshot()
        {
            var b = new StringBuilder();
            foreach (var a in vault.Accounts)
            {
                var i = Instance(a.Id); bool live = i != null; string st, light;
                if (a.Busy) { st = a.Status; light = "warn"; }
                else if (live) { st = i.Lost ? L.T("Déconnecté du jeu") : !i.S.Enabled ? L.T("En jeu, anti-AFK désactivé") : eng.Paused ? L.T("En jeu, anti-AFK en pause") : L.T("En jeu, prochaine touche dans ") + Look.Clock(eng.Remaining(i)); light = i.Lost ? "alert" : "on"; }
                else if (a.Expired) { st = L.T("Session expirée"); light = "alert"; }
                else if (a.Failed) { st = a.Status; light = "alert"; }
                else { st = L.T("Hors ligne"); light = "off"; }
                b.Append("A\t").Append(a.Id).Append('\t').Append(a.Name).Append('\t').Append(a.Display).Append('\t').Append(a.Group).Append('\t').Append(a.Note).Append('\t').Append(st).Append('\t').Append(light).Append('\t')
                 .Append(live ? 1 : 0).Append('\t').Append(a.Busy ? 1 : 0).Append('\t').Append(a.Expired ? 1 : 0).Append('\t').Append(!a.Busy && Stale(i) ? 1 : 0).Append('\t');
                var s = i != null ? i.S : eng.Cfg.Of(a.Id) ?? blank; Stay at = i != null && i.Log != null ? i.Log.Where : null; var game = at == null ? null : Info(at.Universe);
                b.Append(s.Fps).Append('\t').Append(s.Enabled ? 1 : 0).Append('\t').Append(Duration.Wire(s.Interval)).Append('\t').Append(s.Mode).Append('\t').Append(s.Mute ? 1 : 0).Append('\t').Append(s.Remind).Append('\t').Append(live ? i.Id : 0).Append('\t')
                 .Append(game == null ? "" : game.Name).Append('\t').Append(at == null ? -1 : (long)Math.Max(0, (DateTime.UtcNow - at.At).TotalSeconds)).Append('\t').Append(at == null ? "" : at.Universe).Append('\t').Append(a.Checked == DateTime.MinValue ? -1 : (int)(DateTime.UtcNow - a.Checked).TotalHours).Append('\n');
            }
            foreach (var t in vault.Teams) b.Append("T\t").Append(t.Name).Append('\t').Append(t.Target).Append('\t').Append(string.Join(",", t.Ids)).Append('\t').Append(Where(t.Target)).Append('\n');
            foreach (var g in vault.Games) if (!g.Target.StartsWith("vps:", StringComparison.Ordinal)) b.Append("G\t").Append(g.Target).Append('\t').Append(g.Private && g.Name != "" ? (g.Label != "" ? g.Label : g.Owner != "" ? g.Owner : g.Name) + (g.Label == "" && g.Owner == "" ? L.T(" (serveur privé)") : "") : g.Name).Append('\t').Append(g.Star ? 1 : 0).Append('\t')
                .Append(g.Kept ? 1 : 0).Append('\t').Append(g.Private ? 1 : 0).Append('\t').Append(g.Universe).Append('\t').Append(g.Name).Append('\t').Append(g.Label).Append('\t').Append(g.Owner).Append('\t').Append(g.Group).Append('\t').Append(g.Star && !g.Private ? Age(g.Universe) : -1).Append('\n');
            return b.Append("N\t").Append(note).Append('\t').Append(jobs.Count).Append('\t').Append(faces).Append('\t').Append(logging ? 1 : 0).Append('\t').Append(eng.Cfg.JoinWith).Append('\n').ToString();
        }
    }
}
