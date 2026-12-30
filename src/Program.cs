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
[assembly: AssemblyVersion("0.13.4.0")]
[assembly: AssemblyFileVersion("0.13.4.0")]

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
            Application.ThreadException += (o, e) => { if (!Recovery.Minor("erreur dans l'app", e.Exception)) { Recovery.Again(); Process.GetCurrentProcess().Kill(); } };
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
            protected override void WndProc(ref Message m) { if (m.Msg == 0x312) Hot(m.WParam.ToInt32()); base.WndProc(ref m); }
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

        static long Stamp(string f) { try { var i = new FileInfo(f); return i.Exists ? i.LastWriteTimeUtc.Ticks ^ i.Length : 0; } catch (IOException) { return 0; } }

        public Core(bool showUi, bool paused, int crashes)
        {
            var handle = host.Handle; stamp = Stamp(exe);
            Startup.Init();
            eng = new Engine(Cfg.Load(), Post); Theme.Set(eng.Cfg.Theme);
            if (paused) eng.SetPaused(true);
            hub = new Hub(eng, Post, Push, PickFile, s => { if (ipc != null) ipc.Broadcast(s); });
            updater = new Updater(exe, Post, () => { Notes(); Push(); }, () => Restart(ui != null && !ui.HasExited)); // la fenêtre ne s'ouvre pas en pleine partie si elle était fermée
            Recovery.Keep = () => (ui != null && !ui.HasExited ? "" : "--tray") + (eng.Paused ? " --pause" : "");
            Recovery.Before = () => { eng.Cfg.Save(); hub.Close(); };
            popup = new Popup(eng, (i, r) => preview.Open(i, r), ShowUi);
            preview = new Preview(eng);
            orb = new Orb(eng, p => popup.Toggle(p), OrbMenu);

            using (var b = Look.Logo(32)) icon = b.GetHicon();
            var pause = new MenuItem("Mettre en pause", delegate { eng.SetPaused(!eng.Paused); });
            var menu = new ContextMenu(new[]
            {
                new MenuItem("Ouvrir l'app", delegate { ShowUi(); }) { DefaultItem = true },
                new MenuItem("Aperçu des instances", delegate { popup.Toggle(TrayPoint()); }), new MenuItem("Ranger les fenêtres Roblox", delegate { Tile(eng.Cfg.TileOn); }),
                pause, new MenuItem("-"), new MenuItem("Quitter", delegate { Quit(); })
            });
            menu.Popup += delegate { pause.Text = eng.Paused ? "Reprendre" : "Mettre en pause"; };
            tray = new NotifyIcon { Icon = Icon.FromHandle(icon), Text = "Roblox Hub Manager", ContextMenu = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) popup.Toggle(Cursor.Position); };

            host.Hot += OnHotKey;
            eng.Changed += delegate { orb.Draw(true); Push(); };
            eng.Logged += l => { if (ipc != null && ipc.Any) ipc.Broadcast("L\t" + l + "\n"); };
            eng.Alert += (key, t, x) => Toast.Show(key, t, x, Look.Alert, 20, new string[0], new string[0], delegate { });
            eng.Reminder += Remind; hub.PalIn += PalIn; hub.Stranger += Stranger; hub.Leaving += Newer;

            ipc = new IpcServer(l => Post(() => Command(l)), () => Post(Join));
            timer.Tick += delegate { Tick(); };
            timer.Start();
            HotKeys(); orb.Show(eng.Cfg.Overlay);
            Application.ApplicationExit += delegate { Cleanup(); };
            // Arrêt de Windows : on rend le son et on enregistre. Si l'arrêt est annulé, l'app reprend 20 s plus tard.
            Microsoft.Win32.SystemEvents.SessionEnding += delegate { if (!cleaned) { timer.Interval = 20000; eng.Release(); } };
            Microsoft.Win32.SystemEvents.SessionSwitch += (o, e) =>
            {
                var w = e.Reason; bool off = w == Microsoft.Win32.SessionSwitchReason.SessionLock || w == Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect || w == Microsoft.Win32.SessionSwitchReason.RemoteDisconnect;
                if (off || w == Microsoft.Win32.SessionSwitchReason.SessionUnlock || w == Microsoft.Win32.SessionSwitchReason.ConsoleConnect || w == Microsoft.Win32.SessionSwitchReason.RemoteConnect) Post(() => eng.SetLocked(off));
            };
            Tick();
            if (crashes > 0)
            {
                eng.Log("L'app a planté et s'est relancée. Détail dans " + Recovery.File);
                Toast.Show(2, "L'app s'est relancée", "Elle avait planté. Tes instances sont de nouveau suivies.", Look.Alert, 15, new string[0], new string[0], delegate { });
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
            if (eng.Cfg.AutoCheck && DateTime.UtcNow > nextLook) Search(null);
            if (eng.Cfg.AutoTile && eng.TileDue(!hub.Working)) Tile(eng.Cfg.TileOn);
            if (hub.Working) busy = DateTime.UtcNow; else if (install && (DateTime.UtcNow - busy).TotalSeconds > 8) { install = false; updater.Click(); }
        }

        void Push() { if (ipc != null && ipc.Any) ipc.Broadcast((hub == null ? "" : hub.Snapshot()) + eng.Snapshot(Updater.Mine + "\t" + Theme.Index + "\t" + (updater == null ? "" : updater.State + "\t" + updater.Button))); }

        // Roblox Anti-AFK tourne aussi : on reste en pause tant qu'il n'est pas fermé.
        void OldApp()
        {
            eng.SetPaused(true);
            Toast.Show(3, "Roblox Anti-AFK est encore ouvert", "Cette app le remplace. Tant qu'il tourne, l'anti-AFK d'ici reste en pause.", Look.On, 0, new[] { "stop", "keep" }, new[] { "Fermer l'ancien", "Garder les deux" }, a =>
            {
                if (a != "stop") return;
                var c = IpcClient.Connect(1500, Ipc.OldApp); if (c != null) { c.Send("quit"); Thread.Sleep(300); c.Close(); }
                eng.SetPaused(false);
            });
        }

        // null si l'utilisateur annule.
        string PickFile()
        {
            using (var d = new OpenFileDialog { Title = "Choisis le fichier AccountData.json de Roblox Account Manager", Filter = "Comptes de Roblox Account Manager|AccountData.json*", CheckFileExists = true })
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

        static Point TrayPoint()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            return new Point(wa.Right - 120, wa.Bottom);
        }

        void ShowUi()
        {
            if (ui != null && !ui.HasExited) { ipc.Broadcast("F\n"); return; }
            long now = Stamp(exe); if (now != 0 && now != stamp) { Restart(true); return; }
            if (ui != null) ui.Dispose();
            ui = Process.Start(new ProcessStartInfo(exe, "--ui") { UseShellExecute = false });
        }

        // ------------------------------------------------------------ rappels

        void Remind(Instance i)
        {
            int id = i.Id;
            Toast.Show(id * 10 + 1, "Rappel : " + i.S.Name, "Le temps prévu est écoulé. L'anti-AFK continue tant que tu n'es pas là.", Look.Tints[i.S.Color], 0,
                new[] { "open", "later", "ok" }, new[] { "Ouvrir", "+10 min", "Arrêter" }, a =>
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
            Toast.Show(-1400000000, "Version " + updater.Offer + " disponible", "Tu as la " + Updater.Name(Updater.Mine) + ". L'app redémarre, tes Roblox restent ouverts.", Look.On, 20, new[] { "go", "no" }, new[] { "Installer", "Plus tard" }, a => { if (a == "go") install = true; });
        }

        // Un Roblox tourne avec un compte inconnu de la liste.
        void Stranger(string id, string name)
        {
            long n; long.TryParse(id, out n);
            Toast.Show(-1500000000 - (int)(n % 100000000), "Ajouter " + name + " ?", "Ce compte est en jeu, mais pas encore dans ta liste.", Look.On, 30, new[] { "add", "no" }, new[] { "Ajouter", "Ne plus demander" }, a =>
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
            Toast.Show(key, f.Name + " est en jeu", (f.Game != "" ? f.Game : can ? "" : "Sa partie est cachée.") + (can ? "\nRejoindre avec " + who : ""), Look.On, 20, can ? new[] { "join", "no" } : new string[0], can ? new[] { "Rejoindre", "Ignorer" } : new string[0], a =>
            {
                if (a != "join") return;
                if (!eng.Items.Exists(i => i.Account == acc)) { hub.Command(new[] { "join", acc, "", f.Id, "0" }); return; }
                Toast.Show(key, who + " est déjà en jeu", "Quitter sa partie pour rejoindre " + f.Name + " ?", Look.Alert, 20, new[] { "swap", "no" }, new[] { "Quitter et rejoindre", "Annuler" }, x => { if (x == "swap") hub.Command(new[] { "join", acc, "", f.Id, "1" }); });
            });
        }

        // ------------------------------------------------------------ raccourcis

        void HotKeys()
        {
            if (eng.Cfg.HotKeys == hotOn) return;
            uint[] vk = { 'P', 'R', 'M' };
            for (int i = 0; i < 3; i++)
            {
                if (!eng.Cfg.HotKeys) { Native.UnregisterHotKey(host.Handle, i + 1); continue; }
                if (!Native.RegisterHotKey(host.Handle, i + 1, 0x4003, vk[i])) eng.Log("Raccourci Ctrl+Alt+" + (char)vk[i] + " déjà pris par une autre application.");
            }
            hotOn = eng.Cfg.HotKeys;
        }

        void OnHotKey(int id)
        {
            if (id == 1)
            {
                eng.SetPaused(!eng.Paused);
                Toast.Show(1, eng.Paused ? "En pause" : "C'est reparti", eng.Paused ? "Ni anti-AFK, ni Éco, ni Veille. Ctrl+Alt+P pour reprendre." : "L'anti-AFK est de nouveau actif.", eng.Paused ? Look.Mute : Look.On, 4, new string[0], new string[0], delegate { });
            }
            else if (id == 2)
            {
                if (preview.Visible) preview.Close(true);
                else { var b = orb.Bounds; popup.Toggle(b.IsEmpty ? TrayPoint() : new Point(b.X + b.Width / 2, b.Y + b.Height / 2)); }
            }
            else if (id == 3)
            {
                Instance t = null; foreach (var i in eng.Items) if (i.Foreground) t = i;
                if (t != null) { eng.SetMute(t, !t.S.Mute); return; }
                bool any = eng.Items.Exists(i => !i.S.Mute);
                foreach (var i in eng.Items) eng.SetMute(i, any);
            }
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
                case "quit": Quit(); return;
                case "pause": eng.SetPaused(on); return;
                case "update": updater.Click(); return;
                case "popup": popup.Toggle(TrayPoint()); return;
                case "closepreview": preview.Close(true); return;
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
                case "flash": eng.Send(i, "essai manuel"); break;
                case "open": eng.Open(i); break;
                case "preview": var wa = Screen.PrimaryScreen.Bounds; preview.Open(i, new Rectangle(wa.X + wa.Width / 2 - 120, wa.Y + wa.Height / 2 - 68, 240, 136)); break;
                case "remind": Toast.Clear(i.Id * 10 + 1); eng.Remind(i, Math.Max(0, Math.Min(Cfg.MaxRemind, N(2))), true); break;
                case "remove": eng.RemoveManual(i); break;
                case "profapply": var p = eng.Cfg.Profiles.Find(x => x.Name == T(2)); if (p != null) eng.Apply(i, p); break;
                case "profsave":
                    string n = Cfg.Clean(T(2), 24); if (n == "") break;
                    eng.Cfg.Profiles.RemoveAll(x => x.Name == n);
                    if (eng.Cfg.Profiles.Count < 40) eng.Cfg.Profiles.Add(new Profile { Name = n, Interval = i.S.Interval, Mode = i.S.Mode, Mute = i.S.Mute, Remind = i.S.Remind });
                    eng.Log("Profil « " + n + " » enregistré."); eng.Cfg.Dirty = true; Push(); break;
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
                case "capmode": hub.SetCapMode(value); break;
                case "cap": hub.SetCap(value); break;
                case "launchdelay": c.LaunchDelay = Math.Max(3, Math.Min(60, value)); break;
                case "theme": Theme.Set(value); c.Theme = Theme.Index; orb.Draw(true); break;
                case "autostart": if (!Startup.Set(on)) eng.Log("Windows a refusé de changer le lancement au démarrage."); break;
                case "autosleep": c.AutoSleep = Math.Max(0, Math.Min(240, value)); break;
                case "key": if (value >= 8 && value <= 0xFE) c.Key = value; break;
                default: return;
            }
            c.Dirty = true; Push();
        }

        // ------------------------------------------------------------ fin

        bool cleaned;
        void Cleanup()
        {
            if (cleaned) return;
            cleaned = true;
            if (hotOn) for (int i = 1; i <= 3; i++) Native.UnregisterHotKey(host.Handle, i);
            hub.Close(); eng.Shutdown();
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
