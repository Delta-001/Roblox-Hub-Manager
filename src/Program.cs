using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Roblox Hub Manager")]
[assembly: AssemblyProduct("Roblox Hub Manager")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace RobloxHub
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // Méthodes séparées : WinForms et WPF ne sont chargés que par ceux qui s'en servent.
            if (args.Length > 0 && args[0] == Waiter.Arg) Waiter.Run(args);
            else if (Array.IndexOf(args, "--ui") >= 0) Show();
            else Start(args);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Show() { Ui.Run(); }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Start(string[] args)
        {
            int again = Array.IndexOf(args, Recovery.Arg), before = 0;
            if (again >= 0 && again + 1 < args.Length) int.TryParse(args[again + 1], out before);
            Recovery.Guard(true, before);
            bool pause = Array.IndexOf(args, "--pause") >= 0;
            // Relance : l'app précédente est peut-être encore en train de se fermer.
            var m = Take(again >= 0 || Array.IndexOf(args, "--remplace") >= 0 ? 15 : 0);
            if (m == null)
            {
                var c = IpcClient.Connect(1500); if (c == null) return;
                string[] s = c.State(2500);
                if (s == null || !Updater.Older(s.Length > 18 ? s[18] : null)) { c.Send("ui"); Thread.Sleep(150); c.Close(); return; }
                // Une version plus ancienne tourne encore : on prend sa place.
                pause = s[1] == "1"; c.Send("quit"); Thread.Sleep(200); c.Close();
                if ((m = Take(15)) == null) return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (o, e) => { if (!Recovery.Minor(L.T("erreur dans l'app"), e.Exception)) { Recovery.Again(); Process.GetCurrentProcess().Kill(); } };
            Application.Run(new Core(Array.IndexOf(args, "--tray") < 0, pause, before));
            GC.KeepAlive(m);
        }

        // Un seul exemplaire de l'app par session. null si un autre tient encore la place.
        static Mutex Take(int seconds)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                bool first = false; Mutex m = null;
                try { m = new Mutex(true, "Local\\" + Ipc.Name, out first); } catch (UnauthorizedAccessException) { }
                if (first) return m;
                if (m != null) m.Dispose();
                if (sw.Elapsed.TotalSeconds >= seconds) return null;
                Thread.Sleep(150);
            }
        }
    }

    class Core : ApplicationContext
    {
        class Hidden : Form
        {
            public event Action<int> Hot = delegate { };
            protected override void SetVisibleCore(bool v) { base.SetVisibleCore(false); }
            // Vrai quand les écrans se rallument, faux quand ils s'éteignent.
            public event Action<bool> Screens = delegate { };
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x312) Hot(m.WParam.ToInt32());
                else if (m.Msg == 0x218 && m.WParam.ToInt64() == 0x8013 && m.LParam != IntPtr.Zero) Screens(System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, 20) != 0);
                base.WndProc(ref m);
            }
        }

        readonly Hidden host = new Hidden();
        readonly Engine eng;
        readonly NotifyIcon tray;
        readonly Popup popup;
        readonly Preview preview;
        readonly Orb orb;
        readonly IpcServer ipc;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 500 };
        readonly Updater updater; readonly Hub hub;
        // L'exe tel qu'il était au démarrage : s'il a changé depuis, c'est qu'une autre version a été installée.
        readonly string exe = Assembly.GetExecutingAssembly().Location; readonly long stamp;
        Process ui; IntPtr icon; bool hotOn, quitting;
        readonly Stats stats; readonly Stopwatch counted = Stopwatch.StartNew(); double countedAt;

        static long Stamp(string f) { try { var i = new FileInfo(f); return i.Exists ? i.LastWriteTimeUtc.Ticks ^ i.Length : 0; } catch (IOException) { return 0; } }

        public Core(bool showUi, bool paused, int crashes)
        {
            var handle = host.Handle; stamp = Stamp(exe);
            Startup.Init();
            var cfg = Cfg.Load(); L.Set(cfg.Lang); eng = new Engine(cfg, Post); Theme.Set(eng.Cfg.Theme); Theme.Wear(cfg.Look);
            if (paused) eng.SetPaused(true); stats = new Stats();
            hub = new Hub(eng, Post, Push, PickFile, s => { if (ipc != null) ipc.Broadcast(s); });
            updater = new Updater(exe, Post, () => { Notes(); Push(); }, () => Restart(ui != null && !ui.HasExited)); // la fenêtre ne s'ouvre pas en pleine partie si elle était fermée
            Recovery.Keep = () => (ui != null && !ui.HasExited ? "" : "--tray") + (eng.Paused ? " --pause" : "");
            Recovery.Before = () => { eng.Cfg.Save(); hub.Close(); stats.Save(); };
            popup = new Popup(eng, (i, r) => preview.Open(i, r), ShowUi, i => i.Log == null || i.Log.Where == null ? null : hub.GameName(i.Log.Where.Universe));
            preview = new Preview(eng);
            orb = new Orb(eng, p => popup.Toggle(p), OrbMenu);

            using (var b = Look.Logo(32)) icon = b.GetHicon();
            var pause = new MenuItem("", delegate { eng.SetPaused(!eng.Paused); });
            var menu = new ContextMenu(new[]
            {
                new MenuItem(L.T("Ouvrir l'app"), delegate { ShowUi(); }) { DefaultItem = true },
                new MenuItem(L.T("Aperçu des instances"), delegate { popup.Toggle(Spot()); }), new MenuItem(L.T("Ranger les fenêtres Roblox"), delegate { Tile(eng.Cfg.TileOn); }),
                new MenuItem(L.T("Éteindre les écrans"), delegate { Darken(); }), pause, new MenuItem("-"), new MenuItem(L.T("Quitter"), delegate { Quit(); })
            });
            // Écrits à l'ouverture : la langue a pu changer entre-temps.
            var words = new[] { "Ouvrir l'app", "Aperçu des instances", "Ranger les fenêtres Roblox", "Éteindre les écrans", null, null, "Quitter" };
            menu.Popup += delegate { for (int i = 0; i < words.Length; i++) if (words[i] != null) menu.MenuItems[i].Text = L.T(words[i]); pause.Text = eng.Paused ? L.T("Reprendre") : L.T("Mettre en pause"); };
            tray = new NotifyIcon { Icon = Icon.FromHandle(icon), Text = "Roblox Hub Manager", ContextMenu = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) popup.Toggle(new Rectangle(Cursor.Position, new Size(1, 1))); };

            host.Hot += OnHotKey;
            eng.Changed += delegate { orb.Draw(true); Push(); };
            eng.Logged += l => { if (ipc != null && ipc.Any) ipc.Broadcast("L\t" + l + "\n"); };
            eng.Alert += (key, t, x) => Toast.Show(key, t, x, Look.Alert, 20, new string[0], new string[0], delegate { });
            eng.Reminder += Remind; hub.PalIn += PalIn; hub.Stranger += Stranger; hub.Leaving += Newer; hub.Tight += Tight; hub.Updated += Fresh; hub.Weary += Weary; host.Screens += Lit; eng.Flashed += delegate { if (eng.Dark) Redark(); };

            ipc = new IpcServer(l => Post(() => Command(l)), () => Post(Join));
            timer.Tick += delegate { Tick(); };
            timer.Start();
            HotKeys(); orb.Show(eng.Cfg.Overlay);
            Application.ApplicationExit += delegate { Cleanup(); };
            // Arrêt de Windows : on rend le son et on enregistre. Si l'arrêt est annulé, l'app reprend 20 s plus tard.
            Microsoft.Win32.SystemEvents.SessionEnding += delegate { if (!cleaned) { timer.Interval = 20000; eng.Release(); stats.Save(); } };
            Microsoft.Win32.SystemEvents.SessionSwitch += (o, e) =>
            {
                var w = e.Reason; bool off = w == Microsoft.Win32.SessionSwitchReason.SessionLock || w == Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect || w == Microsoft.Win32.SessionSwitchReason.RemoteDisconnect;
                if (off || w == Microsoft.Win32.SessionSwitchReason.SessionUnlock || w == Microsoft.Win32.SessionSwitchReason.ConsoleConnect || w == Microsoft.Win32.SessionSwitchReason.RemoteConnect) Post(() => eng.SetLocked(off));
            };
            Tick();
            if (crashes > 0)
            {
                eng.Log(L.T("L'app a planté et s'est relancée. Détail dans ") + Recovery.File);
                Toast.Show(2, L.T("L'app s'est relancée"), L.T("Elle avait planté. Tes instances sont de nouveau suivies."), Look.Alert, 15, new string[0], new string[0], delegate { });
            }
            if (Ipc.Running(Ipc.OldApp)) OldApp();
            if (showUi) ShowUi();
            new Thread(() => { Thread.Sleep(20000); Updater.Clean(exe); }) { IsBackground = true }.Start();
        }

        void Post(Action a)
        {
            try { if (!quitting && host.IsHandleCreated) host.BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        void Tick()
        {
            if (timer.Interval != 500) timer.Interval = 500;
            eng.Tick(); hub.Tick(); orb.Draw(false); Push();
            double at = counted.Elapsed.TotalSeconds; stats.Tick(eng.Items, at - countedAt, hub.GameName); countedAt = at;
            if (eng.Cfg.AutoCheck && DateTime.UtcNow > nextLook) Search(null);
            if (reopen && (ui == null || ui.HasExited)) { reopen = false; ShowUi("reglages"); }
            if (eng.Cfg.AutoTile && eng.TileDue(!hub.Working)) Tile(eng.Cfg.TileOn);
            if (hub.Working) busy = DateTime.UtcNow; else if (install && (DateTime.UtcNow - busy).TotalSeconds > 8) { install = false; updater.Click(); }
        }

        void Push() { if (ipc != null && ipc.Any) ipc.Broadcast((hub == null ? "" : hub.Snapshot()) + eng.Snapshot(Updater.Mine + "\t" + Theme.Index + "\t" + (updater == null ? "" : updater.State + "\t" + updater.Button))); }

        // Roblox Anti-AFK tourne aussi : on reste en pause tant qu'il n'est pas fermé.
        void OldApp()
        {
            eng.SetPaused(true);
            Toast.Show(3, L.T("Roblox Anti-AFK est encore ouvert"), L.T("Cette app le remplace. Tant qu'il tourne, l'anti-AFK d'ici reste en pause."), Look.On, 0, new[] { "stop", "keep" }, new[] { L.T("Fermer l'ancien"), L.T("Garder les deux") }, a =>
            {
                if (a != "stop") return;
                var c = IpcClient.Connect(1500, Ipc.OldApp); if (c != null) { c.Send("quit"); Thread.Sleep(300); c.Close(); }
                eng.SetPaused(false);
            });
        }

        // null si l'utilisateur annule.
        string PickFile()
        {
            using (var d = new OpenFileDialog { Title = L.T("Choisis le fichier AccountData.json de Roblox Account Manager"), Filter = L.T("Comptes de Roblox Account Manager|AccountData.json*"), CheckFileExists = true })
                return d.ShowDialog() == DialogResult.OK ? d.FileName : null;
        }

        // Ce que change la version proposée, sur une seule ligne.
        void Notes() { if (ipc != null && updater != null && updater.Notes != "") ipc.Broadcast("W\t" + updater.Notes.Replace('\t', ' ').Replace("\r", "").Replace('\n', '\u001f') + "\n"); }

        void Join()
        {
            Push(); Notes();
            ipc.Broadcast("C\n");
            foreach (string l in eng.History) ipc.Broadcast("H\t" + l + "\n");
            ipc.Broadcast("R\n");
        }

        // Un menu ne se ferme en cliquant ailleurs que si sa fenêtre a le focus : la bulle le prend, puis le rend.
        void OrbMenu(Control orbWindow)
        {
            IntPtr prev = Native.GetForegroundWindow();
            Native.SetForegroundWindow(orbWindow.Handle);
            tray.ContextMenu.Show(orbWindow, orbWindow.PointToClient(Cursor.Position));
            if (!orbWindow.IsDisposed && Native.GetForegroundWindow() == orbWindow.Handle && Native.IsWindow(prev)) Native.SetForegroundWindow(prev);
        }

        // D'où s'ouvre la liste : la bulle flottante si elle est là, sinon près de l'horloge.
        Rectangle Spot() { var b = orb.Bounds; return b.IsEmpty ? new Rectangle(TrayPoint(), new Size(1, 1)) : b; }
        static Point TrayPoint()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            return new Point(wa.Right - 120, wa.Bottom);
        }

        void ShowUi() { ShowUi(""); }
        // page : où s'ouvre la fenêtre. Vide : l'onglet Comptes.
        void ShowUi(string page)
        {
            if (ui != null && !ui.HasExited) { ipc.Broadcast("F\n"); return; }
            long now = Stamp(exe); if (now != 0 && now != stamp) { Restart(true); return; }
            if (ui != null) ui.Dispose();
            ui = Process.Start(new ProcessStartInfo(exe, "--ui " + page) { UseShellExecute = false });
        }

        // ------------------------------------------------------------ rappels

        void Remind(Instance i)
        {
            int id = i.Id;
            Toast.Show(id * 10 + 1, L.T("Rappel : ") + i.S.Name, L.T("Le temps prévu est écoulé. L'anti-AFK continue tant que tu n'es pas là."), Look.Tints[i.S.Color], 0,
                new[] { "open", "later", "ok" }, new[] { L.T("Ouvrir"), L.T("+10 min"), L.T("Arrêter") }, a =>
                {
                    var x = eng.Find(id); if (x == null) return;
                    if (a == "later") eng.Remind(x, 10, false);
                    else { eng.Dismiss(x); if (a == "open") eng.Open(x); }
                });
        }

        // on : nom d'un écran, « * » pour tous. Un écran débranché laisse sa place au principal.
        void Tile(string on)
        {
            var l = new List<Rectangle>(); foreach (var s in Screen.AllScreens) if (on == "*" || s.DeviceName == on) l.Add(s.WorkingArea); if (l.Count == 0) l.Add(Screen.PrimaryScreen.WorkingArea);
            l.Sort((a, b) => a.X.CompareTo(b.X)); eng.Tile(l, s => { hub.Say(s); Push(); });
        }

        // Secondes entre deux recherches de mise à jour. La première attend un peu, que l'app finisse de démarrer.
        // Again : le minimum entre deux recherches dues à des lancements, car GitHub n'accepte que 60 demandes par heure.
        const int Between = 1200, Early = 20, Again = 60;
        DateTime nextLook = DateTime.UtcNow.AddSeconds(Early), looked = DateTime.MinValue, busy = DateTime.MinValue; bool install;

        void Search(Action done) { looked = DateTime.UtcNow; nextLook = looked.AddSeconds(Between); updater.Look(done); }

        // Un compte part en jeu : l'app cherche une version plus récente et la propose. Si elle en connaît déjà une, elle n'attend pas la réponse.
        void Newer()
        {
            busy = DateTime.UtcNow; if (!eng.Cfg.AutoCheck || install) return;
            bool known = updater.Offer != ""; if (known) Propose();
            if ((DateTime.UtcNow - looked).TotalSeconds > Again) Search(known ? (Action)null : Propose);
        }

        // L'installation attend que Roblox soit ouvert et reconnu.
        void Propose()
        {
            if (!eng.Cfg.AutoCheck || updater.Offer == "" || install) return;
            Toast.Show(-1400000000, L.T("Version ") + updater.Offer + L.T(" disponible"), L.T("Tu as la ") + Updater.Name(Updater.Mine) + L.T(". L'app redémarre, tes Roblox restent ouverts."), Look.On, 20, new[] { "go", "no" }, new[] { L.T("Installer"), L.T("Plus tard") }, a => { if (a == "go") install = true; });
        }

        // Un Roblox tourne avec un compte inconnu de la liste.
        void Stranger(string id, string name)
        {
            long n; long.TryParse(id, out n);
            Toast.Show(-1500000000 - (int)(n % 100000000), L.T("Ajouter ") + name + L.T(" ?"), L.T("Ce compte est en jeu, mais pas encore dans ta liste."), Look.On, 30, new[] { "add", "no" }, new[] { L.T("Ajouter"), L.T("Ne plus demander") }, a =>
            {
                if (a == "no") { hub.Refuse(id); return; } ShowUi(); hub.Adopt(id);
            });
        }

        // Un ami favori vient d'entrer en jeu.
        void PalIn(string acc, Friend f)
        {
            // En pleine partie : le journal suffit, l'alerte y est déjà écrite.
            if (eng.Cfg.PalQuiet && eng.Items.Exists(i => i.FgSince >= 0)) return;
            bool can = f.Place != ""; if (eng.Cfg.RemindSound) Audio.Chime(eng.Cfg.PalSound, eng.Cfg.Volume); long n; long.TryParse(f.Id, out n); int key = -1000 - (int)(n % 1000000000);
            string who = eng.NameOf(acc) ?? "";
            Toast.Show(key, f.Name + L.T(" est en jeu"), (f.Game != "" ? f.Game : can ? "" : L.T("Sa partie est cachée.")) + (can ? L.T("\nRejoindre avec ") + who : ""), Look.On, 20, can ? new[] { "join", "no" } : new string[0], can ? new[] { L.T("Rejoindre"), L.T("Ignorer") } : new string[0], a =>
            {
                if (a != "join") return;
                if (!eng.Items.Exists(i => i.Account == acc)) { hub.Command(new[] { "join", acc, "", f.Id, "0" }); return; }
                Toast.Show(key, who + L.T(" est déjà en jeu"), L.T("Quitter sa partie pour rejoindre ") + f.Name + L.T(" ?"), Look.Alert, 20, new[] { "swap", "no" }, new[] { L.T("Quitter et rejoindre"), L.T("Annuler") }, x => { if (x == "swap") hub.Command(new[] { "join", acc, "", f.Id, "1" }); });
            });
        }

        // Des jeux favoris viennent d'être mis à jour.
        void Fresh(List<string> names, DateTime at)
        {
            if (eng.Cfg.PalQuiet && eng.Items.Exists(i => i.FgSince >= 0)) return; if (eng.Cfg.RemindSound) Audio.Chime(eng.Cfg.PalSound, eng.Cfg.Volume);
            int m = (int)Math.Max(1, (DateTime.UtcNow - at).TotalMinutes); string ago = L.Ago(m < 60 ? m + " min" : m / 60 + " h"); ago = char.ToUpper(ago[0]) + ago.Substring(1);
            Toast.Show(-1600000000, names.Count == 1 ? names[0] + L.T(" a été mis à jour") : names.Count + L.T(" jeux ont été mis à jour"), names.Count == 1 ? ago + L.T(". Un Roblox déjà ouvert peut rester sur l'ancienne version.") : string.Join(", ", names), Look.On, 20, new string[0], new string[0], delegate { });
        }

        // Des comptes sont délaissés depuis une semaine, ou déconnectés.
        void Weary(List<string> names, bool lost)
        {
            string who = names.Count <= 3 ? string.Join(", ", names) : string.Join(", ", names.GetRange(0, 3)) + L.T(" et ") + (names.Count - 3) + (names.Count > 4 ? L.T(" autres") : L.T(" autre"));
            if (lost) Toast.Show(-1800000000, names.Count == 1 ? L.T("Un compte est à reconnecter") : names.Count + L.T(" comptes sont à reconnecter"), who, Look.Alert, 40, new[] { "ui", "no" }, new[] { L.T("Ouvrir l'app"), L.T("Plus tard") }, a => { if (a == "ui") ShowUi(); });
            else Toast.Show(-1800000000, L.T("Pas utilisés depuis une semaine"), who + L.T(". Vérifier que leur connexion marche encore ?"), Look.On, 40, new[] { "go", "no" }, new[] { L.T("Vérifier"), L.T("Plus tard") }, a => { if (a == "go") hub.Command(new[] { "tendnow" }); });
        }

        // Pas assez de mémoire pour tout ouvrir : on demande avant.
        void Tight(int asked, int room, long free, int each, Action all, Action some)
        {
            bool part = room > 0 && asked > room; string text = L.T("Il reste ") + Memory.Text(free) + L.T(" et un Roblox en prend environ ") + Memory.Text(each) + (asked == 1 ? L.T(". Ton PC risque de ramer.") : L.T(". Pour ") + asked + L.T(" comptes, ton PC risque de ramer."));
            Toast.Show(-1700000000, L.T("Mémoire presque pleine"), text, Look.Alert, 60, part ? new[] { "all", "some", "no" } : new[] { "all", "no" }, part ? new[] { L.T("Tout lancer"), L.T("Seulement ") + room, L.T("Annuler") } : new[] { L.T("Lancer quand même"), L.T("Annuler") },
                a => { if (a == "all") all(); else if (a == "some") some(); else { hub.Say(L.T("Lancement annulé.")); Push(); } });
        }

        // ------------------------------------------------------------ écrans éteints

        bool watching; System.Windows.Forms.Timer dim;

        // Le temps de lâcher la souris, puis les écrans s'éteignent. Le moindre geste les rallume et arrête tout.
        void Darken()
        {
            if (dim != null) return; if (!watching) { watching = true; Native.WatchScreens(host.Handle); }
            dim = new System.Windows.Forms.Timer { Interval = 4000 };
            dim.Tick += delegate { dim.Dispose(); dim = null; Toast.Clear(4); eng.Dark = true; eng.Log(L.T("Écrans éteints. L'anti-AFK continue.")); Native.ScreensOff(host.Handle); };
            dim.Start();
            Toast.Show(4, L.T("Les écrans s'éteignent dans 4 secondes"), L.T("Lâche la souris. L'anti-AFK continue. Pour les rallumer, bouge la souris ou appuie sur une touche."), Look.On, 0, new[] { "no" }, new[] { L.T("Annuler") }, a => { if (dim != null) { dim.Dispose(); dim = null; } });
        }

        // Windows rallume les écrans à chaque touche anti-AFK : on les éteint de nouveau juste après.
        void Redark() { var t = new System.Windows.Forms.Timer { Interval = 250 }; t.Tick += delegate { t.Dispose(); if (eng.Dark) Native.ScreensOff(host.Handle); }; t.Start(); }

        void Lit(bool on) { if (!on || !eng.Dark) return; if (eng.JustFlashed) { Redark(); return; } eng.Dark = false; eng.Log(L.T("Écrans rallumés.")); }

        // ------------------------------------------------------------ raccourcis

        // Pose tous les raccourcis, et dit à la fenêtre ceux que Windows refuse. keyHold : elle attend de nouvelles touches, aucun ne doit réagir.
        Dictionary<string, uint[]> keys; bool keyHold;
        void HotKeys()
        {
            keys = Shortcuts.Read(eng.Cfg.Keys); var b = new System.Text.StringBuilder();
            for (int i = 0; i < Shortcuts.Keys.Length; i++)
            {
                string n = Shortcuts.Keys[i]; var c = keys[n]; if (hotOn) Native.UnregisterHotKey(host.Handle, i + 1); bool ok = true;
                if (eng.Cfg.HotKeys && !keyHold && c[1] != 0 && !(ok = Native.RegisterHotKey(host.Handle, i + 1, 0x4000 | c[0], c[1]))) eng.Log(L.T("Raccourci ") + Shortcuts.Text(c) + L.T(" déjà pris par une autre application."));
                b.Append("K\t").Append(n).Append('\t').Append(c[0]).Append('\t').Append(c[1]).Append('\t').Append(ok ? 1 : 0).Append('\n');
            }
            hotOn = true; if (ipc != null && !keyHold) ipc.Broadcast(b.ToString());
        }

        // Les mêmes touches ne peuvent servir qu'à une action : la dernière choisie les garde.
        void Rekey(string n, uint mod, uint vk)
        {
            if (!keys.ContainsKey(n) || vk != 0 && !Shortcuts.Valid(mod, vk)) return; if (vk != 0) foreach (string o in Shortcuts.Keys) if (keys[o][0] == mod && keys[o][1] == vk) keys[o] = new uint[] { 0, 0 };
            keys[n] = new[] { vk == 0 ? 0 : mod, vk }; eng.Cfg.Keys = Shortcuts.Write(keys); eng.Cfg.Dirty = true; HotKeys();
        }

        void OnHotKey(int id)
        {
            if (id == 1)
            {
                eng.SetPaused(!eng.Paused);
                Toast.Show(1, eng.Paused ? L.T("En pause") : L.T("C'est reparti"), eng.Paused ? L.T("Ni anti-AFK, ni Éco, ni Veille.") + (keys["pause"][1] == 0 ? "" : " " + Shortcuts.Text(keys["pause"]) + L.T(" pour reprendre.")) : L.T("L'anti-AFK est de nouveau actif."), eng.Paused ? Look.Mute : Look.On, 4, new string[0], new string[0], delegate { });
            }
            else if (id == 2)
            {
                if (preview.Visible) preview.Close(true);
                else popup.Toggle(Spot());
            }
            else if (id == 3)
            {
                Instance t = null; foreach (var i in eng.Items) if (i.Foreground) t = i;
                if (t != null) { eng.SetMute(t, !t.S.Mute); return; }
                bool any = eng.Items.Exists(i => !i.S.Mute);
                foreach (var i in eng.Items) eng.SetMute(i, any);
            }
            else if (id == 4) ShowUi();
            else if (id == 5) Darken();
            else if (id == 6) Tile(eng.Cfg.TileOn);
            else if (id == 7) { eng.Cfg.Overlay = !eng.Cfg.Overlay; eng.Cfg.Dirty = true; orb.Show(eng.Cfg.Overlay); Push(); }
        }

        // ------------------------------------------------------------ commandes de l'interface

        void Command(string line)
        {
            string[] q = line.Split('\t');
            Func<int, int> N = k => { int v; return q.Length > k && int.TryParse(q[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0; };
            Func<int, string> T = k => q.Length > k ? q[k] : "";
            bool on = T(q.Length - 1) == "1";
            if (hub.Command(q)) return;
            switch (q[0])
            {
                case "ui": ShowUi(); return;
                case "tile": eng.Cfg.TileOn = Cfg.Clean(T(1), 40); eng.Cfg.Dirty = true; Tile(eng.Cfg.TileOn); return;
                case "tileback": eng.Untile(); return;
                case "dark": Darken(); return;
                case "stats": ipc.Broadcast(stats.Answer(T(1))); return;
                case "statsclear": stats.Clear(); return;
                case "quit": Quit(); return;
                case "pause": eng.SetPaused(on); return;
                case "update": updater.Click(); return;
                case "popup": popup.Toggle(Spot()); return;
                case "keys": HotKeys(); return;
                case "keyhold": keyHold = T(1) == "1"; HotKeys(); return;
                case "keyreset": eng.Cfg.Keys = ""; eng.Cfg.Dirty = true; HotKeys(); return;
                case "key": uint km, kv; if (uint.TryParse(T(2), out km) && uint.TryParse(T(3), out kv)) Rekey(T(1), km, kv); return;
                case "closepreview": preview.Close(true); return;
                case "look": eng.Cfg.Look = Cfg.Clean(T(1), 300); eng.Cfg.Save(); Theme.Wear(eng.Cfg.Look); orb.Draw(true); return;
                case "glob": Global(T(1), N(2), on); return;
                case "add": long h; if (long.TryParse(T(1), out h)) eng.AddManual((IntPtr)h); return;
                case "profdel": eng.Cfg.Profiles.RemoveAll(p => p.Name == T(1)); eng.Cfg.Dirty = true; Push(); return;
            }
            var i = eng.Find(N(1));
            if (i == null) return;
            switch (q[0])
            {
                case "set":
                    switch (T(2))
                    {
                        case "name": eng.Rename(i, Cfg.Clean(T(3), 24)); break;
                        case "color": i.S.Color = Math.Max(0, Math.Min(7, N(3))); eng.Cfg.Dirty = true; break;
                        case "on": eng.SetEnabled(i, on); break;
                        case "min": eng.SetInterval(i, Duration.Unwire(T(3), i.S.Interval)); break;
                        case "mode": eng.SetMode(i, N(3)); break;
                        case "mute": eng.SetMute(i, on); break;
                        case "remind": i.S.Remind = Math.Max(1, Math.Min(Cfg.MaxRemind, N(3))); eng.Cfg.Dirty = true; break;
                    }
                    Push(); break;
                case "flash": eng.Send(i, L.T("essai manuel")); break;
                case "open": eng.Open(i); break;
                case "preview": var wa = Screen.PrimaryScreen.Bounds; preview.Open(i, new Rectangle(wa.X + wa.Width / 2 - 120, wa.Y + wa.Height / 2 - 68, 240, 136)); break;
                case "remind": Toast.Clear(i.Id * 10 + 1); eng.Remind(i, Math.Max(0, Math.Min(Cfg.MaxRemind, N(2))), true); break;
                case "remove": eng.RemoveManual(i); break;
                case "profapply": var p = eng.Cfg.Profiles.Find(x => x.Name == T(2)); if (p != null) eng.Apply(i, p); break;
                case "profsave":
                    string n = Cfg.Clean(T(2), 24); if (n == "") break;
                    eng.Cfg.Profiles.RemoveAll(x => x.Name == n);
                    if (eng.Cfg.Profiles.Count < 40) eng.Cfg.Profiles.Add(new Profile { Name = n, Interval = i.S.Interval, Mode = i.S.Mode, Mute = i.S.Mute, Remind = i.S.Remind });
                    eng.Log(L.T("Profil « ") + n + L.T(" » enregistré.")); eng.Cfg.Dirty = true; Push(); break;
            }
        }

        void Global(string key, int value, bool on)
        {
            var c = eng.Cfg;
            switch (key)
            {
                case "reset": c.ResetOnFocus = on; break;
                case "smart": c.Smart = on; break;
                case "solo": c.SoloSound = on; eng.AudioChanged(); break;
                case "awake": c.KeepAwake = on; break;
                case "overlay": c.Overlay = on; orb.Show(on); break;
                case "hotkeys": c.HotKeys = on; HotKeys(); break;
                case "remindopen": c.RemindOpen = on; break;
                case "remindsound": c.RemindSound = on; break;
                case "alertlost": c.AlertLost = on; break;
                case "trim": c.TrimRam = on; break;
                case "effects": c.Effects = on; break;
                case "tend": c.Tend = on; break;
                case "tendnag": c.TendNag = on; break;
                case "multi": c.Multi = on; hub.Multi(); break;
                case "fullclose": c.FullClose = on; break;
                case "palalert": c.PalAlert = on; break;
                case "volume": c.Volume = Math.Max(0, Math.Min(100, value)); break;
                case "sound": c.Sound = Math.Max(0, Math.Min(Audio.Sounds.Length - 1, value)); break;
                case "palsound": c.PalSound = Math.Max(0, Math.Min(Audio.Sounds.Length - 1, value)); break;
                case "listen": Audio.Chime(value == 1 ? c.PalSound : c.Sound, c.Volume); return;
                case "seen": c.Seen = Updater.Name(Updater.Mine); break;
                case "autotile": c.AutoTile = on; if (on && eng.Items.Exists(i => !i.Manual)) Tile(c.TileOn); break;
                case "autocheck": c.AutoCheck = on; nextLook = DateTime.UtcNow; break;
                case "palquiet": c.PalQuiet = on; break;
                case "titles": c.Titles = on; break;
                case "memguard": c.MemGuard = on; break;
                case "gamesleep": c.GameSleep = on; break;
                case "gamealert": c.GameAlert = on; break;
                // La fenêtre relit la langue dans le fichier en se rouvrant.
                case "lang": string want = value == 1 ? "en" : "fr"; if (c.Lang == want) return; c.Lang = want; L.Set(want); c.Save(); reopen = true; ipc.Broadcast("X\n"); break;
                case "capmode": hub.SetCapMode(value); break;
                case "cap": hub.SetCap(value); break;
                case "launchdelay": c.LaunchDelay = Math.Max(0, Math.Min(60, value)); break;
                case "theme": Theme.Set(value); c.Theme = Theme.Index; orb.Draw(true); break;
                case "autostart": if (!Startup.Set(on)) eng.Log(L.T("Windows a refusé de changer le lancement au démarrage.")); break;
                case "autosleep": c.AutoSleep = Math.Max(0, Math.Min(240, value)); break;
                case "key": if (value >= 8 && value <= 0xFE) c.Key = value; break;
                default: return;
            }
            c.Dirty = true; Push();
        }

        // ------------------------------------------------------------ fin

        bool cleaned, reopen;
        void Cleanup()
        {
            if (cleaned) return;
            cleaned = true;
            if (hotOn) for (int i = 1; i <= Shortcuts.Keys.Length; i++) Native.UnregisterHotKey(host.Handle, i);
            stats.Save(); hub.Close(); eng.Shutdown();
        }

        // Ferme tout, puis lance l'exe actuel à la place : après une mise à jour, ou si l'exe a été remplacé.
        void Restart(bool showUi) { Leave("--remplace" + (showUi ? "" : " --tray") + (eng.Paused ? " --pause" : "")); }
        void Quit() { Leave(null); }

        void Leave(string relaunch)
        {
            if (quitting) return;
            timer.Stop(); popup.Close(false); preview.Close(false);
            quitting = true; ipc.Broadcast("X\n"); Thread.Sleep(80);
            Cleanup(); orb.Show(false); tray.Visible = false; tray.Dispose(); Native.DestroyIcon(icon);
            if (relaunch != null) Process.Start(new ProcessStartInfo(exe, relaunch) { UseShellExecute = false }).Dispose();
            else if (eng.Cfg.Stale) Process.Start(new ProcessStartInfo(exe, Waiter.Arg + " " + eng.AliveRoblox()) { UseShellExecute = false }).Dispose();
            ExitThread();
        }
    }
}
