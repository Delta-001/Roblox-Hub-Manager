using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;

namespace RobloxHub
{
    class Instance
    {
        public int Id, SlotIndex, Fails, Flashes;
        public IntPtr H;
        public uint Pid;
        public Slot S;
        public bool Manual, Synced, Flashing, Awake, Ringing, Opened, Lost, Greeted, EcoOn, Trimmed, Gone;
        // Put : réduite par l'app pendant un autre jeu, à remettre ensuite. PutLaid : elle était rangée avec les autres. Titled : son titre porte le pseudo.
        public bool Put, PutLaid, Titled; public volatile bool Titling;
        // Laid : rangée à l'écran avec les autres. La Veille ne la réduit pas tant qu'elle l'est.
        public bool Laid; public double LaidAt;
        public IntPtr GoneHook;
        public double Deadline, RetryAt, FgSince = -1, BgSince, LastFg = -99, LastOk = -1, LastReal = -1, Since, Afk, RingAt;
        // Compte Roblox : son numéro, puis son nom quand il est trouvé.
        public string Account, AccountName;
        // Heure UTC, gardée avec les réglages : le rappel survit à un redémarrage de Roblox ou de l'app.
        public DateTime RemindAt { get { return S.RemindAt; } set { S.RemindAt = value; } }
        public UIntPtr FullMask;
        public LogWatch Log;

        public bool Minimized { get { return Native.IsIconic(H); } }
        public bool Foreground { get { return Native.GetForegroundWindow() == H; } }
    }

    // Repère les vraies entrées de l'utilisateur, sans se laisser tromper par une touche bloquée ou fantôme.
    class RealKeys
    {
        // 0 : relâchée. -1 : déjà enfoncée au dernier Drain, ignorée jusqu'à ce qu'elle soit relâchée. Sinon : instant de l'appui.
        readonly long[] since = new long[256];
        readonly Stopwatch clock = Stopwatch.StartNew();

        // 0x07 est réservée par Windows et certains pilotes la signalent enfoncée en permanence. 0xC3 à 0xDA : manette, un stick usé suffit.
        static bool Skip(int k) { return k == 7 || (k >= 0xC3 && k <= 0xDA); }

        public void Drain() { for (int k = 1; k < 0xFF; k++) since[k] = (Native.GetAsyncKeyState(k) & 0x8000) != 0 ? -1 : 0; }

        bool Fresh(int k)
        {
            short s = Native.GetAsyncKeyState(k);
            if ((s & 0x8000) == 0) { since[k] = 0; return s != 0; }
            if (since[k] == 0) since[k] = clock.ElapsedMilliseconds + 1;
            // Dans le doute on ne compte pas : au pire une touche de trop est envoyée, jamais une déconnexion.
            return since[k] > 0 && clock.ElapsedMilliseconds - since[k] < 10000;
        }

        public bool Any(IntPtr h)
        {
            bool mouse = false, key = false;
            for (int k = 1; k < 0xFF; k++)
            {
                if (Skip(k) || !Fresh(k)) continue;
                if (k == 1 || k == 2 || (k >= 4 && k <= 6)) mouse = true; else key = true;
            }
            if (key) return true;
            if (!mouse) return false;
            Native.POINT p; Native.GetCursorPos(out p);
            return Native.GetAncestor(Native.WindowFromPoint(p), 2) == h;
        }
    }

    class Engine
    {
        public readonly Cfg Cfg;
        public readonly List<Instance> Items = new List<Instance>();
        public readonly Flasher Flasher;
        public bool Paused, Locked;

        public event Action Changed = delegate { };
        public event Action<string> Logged = delegate { };
        public event Action<int, string, string> Alert = delegate { };
        public event Action<Instance> Reminder = delegate { };

        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Native.WinEventProc hookProc, goneProc;
        readonly List<IntPtr> manual = new List<IntPtr>();
        readonly List<string> history = new List<string>();
        readonly Sound sound;
        readonly RealKeys keys = new RealKeys();
        IntPtr hook;
        int nextId = 1, sending;
        double lastScan = -99, lastAudio = -99, lastLog = -99, lastFlash = -99, lastSave, lastTick;
        double lockedAt = -1, unlockedAt = -1, sleptAt = -1;
        bool audioDirty = true, awakeOn, lockWarned;
        readonly Action<Action> main;

        public double Now { get { return clock.Elapsed.TotalSeconds; } }
        public IEnumerable<string> History { get { return history; } }

        public Engine(Cfg cfg, Action<Action> post)
        {
            Cfg = cfg; main = post;
            Flasher = new Flasher(post);
            sound = new Sound(cfg.Stale);
            hookProc = OnForeground; goneProc = OnGone;
            hook = Native.SetWinEventHook(3, 3, IntPtr.Zero, hookProc, 0, 0, 2);
            lastTick = Now;
            if (cfg.Unread) Log(L.T("Réglages illisibles : valeurs par défaut utilisées, rien ne sera enregistré. Relance l'app pour réessayer."));
            FreeLimited();
        }

        public void Log(string s)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + s;
            history.Add(line);
            if (history.Count > 300) history.RemoveAt(0);
            Logged(line);
        }

        // Une touche vient de partir : elle a pu rallumer les écrans. Dark : ils ont été éteints d'ici, le PC doit rester éveillé.
        public event Action Flashed = delegate { }; public bool Dark; double touched = -99;
        public bool JustFlashed { get { return Flasher.Busy || sending > 0 || Now - touched < 2.5; } }

        // ------------------------------------------------------------ pseudo dans la barre des tâches

        const string Mark = "Roblox - ";
        void Titles()
        {
            foreach (var i in Items)
            {
                if (i.Manual || i.Gone || i.Titling) continue; bool on = Cfg.Titles && i.AccountName != null; if (!on && !i.Titled) continue;
                string want = on ? Mark + i.S.Name : "Roblox"; if (Native.Text(i.H) == want) { i.Titled = on; continue; }
                // À part : une fenêtre occupée ferait attendre toute l'app.
                var x = i; x.Titling = true; x.Titled = on; ThreadPool.QueueUserWorkItem(delegate { Native.Entitle(x.H, want); x.Titling = false; });
            }
        }

        // ------------------------------------------------------------ Veille pendant un autre jeu

        readonly Gaming gaming = new Gaming();
        void Play()
        {
            string was = gaming.Name; if (!gaming.Look(Cfg.GameSleep, Now)) return;
            if (gaming.Name != null) { Log("« " + gaming.Name + L.T(" » est en plein écran : tes comptes AFK passent en Veille.")); return; }
            Log("« " + was + L.T(" » n'est plus là : tes comptes reviennent.")); Return();
        }

        // Rend leur place aux fenêtres réduites pour laisser la main à un autre jeu, derrière toutes les autres.
        void Return()
        {
            foreach (var i in Items)
            {
                if (!i.Put) continue; i.Put = false; i.BgSince = Now; if (i.PutLaid) { i.Laid = true; i.LaidAt = Now; }
                if (Native.IsWindow(i.H) && i.Minimized) Native.WakeSilently(i.H);
            }
        }

        public Instance Find(int id) { foreach (var i in Items) if (i.Id == id) return i; return null; }
        public double Remaining(Instance i) { return Math.Max(0, i.Deadline - Now); }
        public bool Active(Instance i) { return !Paused && i.S.Enabled && !i.Lost; }
        const double SyncDelay = 45;
        void Arm(Instance i) { i.Deadline = Now + i.S.Interval * 60; i.RetryAt = 0; i.Synced = true; }
        void Touch() { Cfg.Dirty = true; Changed(); }

        // ------------------------------------------------------------ détection

        public static bool IsRoblox(IntPtr h)
        {
            return Native.IsWindowVisible(h) && Native.Class(h) == "WINDOWSCLIENT" && IsRobloxProcess(Native.Pid(h));
        }

        public const string Exe = "RobloxPlayerBeta";
        public static bool IsRobloxProcess(uint pid) { return string.Equals(Native.ExeName(pid), Exe + ".exe", StringComparison.OrdinalIgnoreCase); }

        // Roblox garde une copie de lui-même sans fenêtre, près de l'horloge. Elle ne sert à aucune partie.
        public static bool IsTray(uint pid)
        {
            if (!IsRobloxProcess(pid) || Native.CommandLine(pid).IndexOf("--launch-to-tray", StringComparison.OrdinalIgnoreCase) < 0) return false;
            bool window = false; Native.EnumWindows((h, l) => { if (Native.Pid(h) == pid && Native.IsWindowVisible(h) && Native.Class(h) == "WINDOWSCLIENT") window = true; return !window; }, IntPtr.Zero);
            return !window;
        }

        // Le lancement vient d'ouvrir cette fenêtre : elle est à ce compte, même si Roblox a changé de processus en route.
        public void Claim(uint pid, string id)
        {
            claimed[pid] = id; foreach (var i in Items) if (i.Pid == pid) Identify(i, id);
        }
        readonly Dictionary<uint, string> claimed = new Dictionary<uint, string>();
        public event Action<Instance> Closed = delegate { };

        // Fournis par Hub : le compte qui a reçu cet identifiant de navigateur, et le nom d'un compte de la liste. null si inconnu.
        public Func<string, string> AccountOf = t => null, NameOf = id => null;

        // L'identifiant de navigateur donné au lancement, relu dans la ligne de commande de Roblox. Rien d'autre n'en est gardé.
        public static string TrackerOf(uint pid)
        {
            var m = System.Text.RegularExpressions.Regex.Match(Native.CommandLine(pid), "(?:\\s-b\\s+|browsertrackerid(?::|%3A))([0-9]{6,20})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        void Scan()
        {
            var found = new List<IntPtr>();
            Native.EnumWindows((h, l) => { if (IsRoblox(h)) found.Add(h); return true; }, IntPtr.Zero);
            foreach (var h in manual) if (Native.IsWindow(h) && !found.Contains(h)) found.Add(h);

            for (int k = Items.Count - 1; k >= 0; k--)
            {
                var i = Items[k];
                // Une fenêtre masquée un instant n'est pas une fenêtre fermée.
                if (Native.IsWindow(i.H) && Native.Pid(i.H) == i.Pid) continue;
                Items.RemoveAt(k); manual.Remove(i.H); Forget(i); claimed.Remove(i.Pid); Closed(i); Cfg.TotalAfk += (long)i.Afk; Cfg.Dirty = true;
                if (i.Ringing) i.RemindAt = DateTime.MinValue;
                Log(L.T("« ") + i.S.Name + L.T(" » a été fermée."));
                // Fermée alors qu'on était dessus : c'est l'utilisateur, inutile de le prévenir.
                if (Cfg.AlertLost && i.S.Enabled && Now - i.LastFg > 6) Alert(i.Id * 10, i.S.Name + L.T(" s'est fermée"), L.T("La fenêtre Roblox n'existe plus."));
                Changed();
            }

            found.RemoveAll(h => Items.Exists(i => i.H == h));
            // Par ordre de démarrage : l'ordre des fenêtres à l'écran change sans cesse et mélangerait les noms.
            if (found.Count > 1) found.Sort((x, y) => Born(x).CompareTo(Born(y)));
            foreach (var h in found) Add(h);
        }

        static DateTime Born(IntPtr h)
        {
            try { using (var p = Process.GetProcessById((int)Native.Pid(h))) return p.StartTime; }
            catch (ArgumentException) { return DateTime.MaxValue; }
            catch (InvalidOperationException) { return DateTime.MaxValue; }
            catch (System.ComponentModel.Win32Exception) { return DateTime.MaxValue; }
        }

        void Add(IntPtr h)
        {
            int slot = 0;
            // Les réglages d'un compte lui sont réservés : tant qu'on ne sait pas qui c'est, on en prend d'autres.
            while (Items.Exists(x => x.SlotIndex == slot) || (slot < Cfg.Slots.Count && Cfg.Slots[slot].Account != "")) slot++;
            var i = new Instance { Id = nextId++, H = h, Pid = Native.Pid(h), SlotIndex = slot, S = Cfg.SlotAt(slot), Manual = manual.Contains(h), BgSince = Now, Since = Now };
            // Le compte n'est pas encore connu : mieux vaut un nom neutre que celui du compte précédent.
            if (i.S.Auto) i.S.Name = Cfg.Names[slot % Cfg.Names.Length];
            if (Flasher.Repair(h)) Log(L.T("Fenêtre restée invisible après un arrêt brutal : réparée."));
            if (!i.Manual) i.Log = LogWatch.For(i.Pid, h);
            // On ignore depuis quand Roblox compte l'inactivité : une première touche rapide aligne les deux compteurs.
            i.Deadline = Now + SyncDelay;
            if (TooLate(i.S)) i.RemindAt = DateTime.MinValue;
            i.GoneHook = Native.SetWinEventHook(0x8001, 0x8001, IntPtr.Zero, goneProc, i.Pid, 0, 0);
            Items.Add(i);
            Items.Sort((a, b) => a.SlotIndex.CompareTo(b.SlotIndex));
            audioDirty = true;
            string t = i.Manual ? null : TrackerOf(i.Pid), own; if (claimed.TryGetValue(i.Pid, out own)) Identify(i, own); else if (t != null) Identify(i, AccountOf(t));
            Log(L.T("« ") + i.S.Name + L.T(" » détectée (PID ") + i.Pid + ").");
            Touch();
        }

        public void AddManual(IntPtr h)
        {
            if (!Native.IsWindow(h) || manual.Contains(h) || Items.Exists(x => x.H == h)) return;
            if (Native.Pid(h) == (uint)Process.GetCurrentProcess().Id) return;
            manual.Add(h); Add(h);
        }

        public void RemoveManual(Instance i)
        {
            if (!i.Manual) return;
            Restore(i); manual.Remove(i.H); Items.Remove(i); Forget(i); i.RemindAt = DateTime.MinValue;
            Log(L.T("« ") + i.S.Name + L.T(" » retirée de la liste.")); Changed();
        }

        void Forget(Instance i)
        {
            if (i.GoneHook != IntPtr.Zero) Native.UnhookWinEvent(i.GoneHook);
            i.GoneHook = IntPtr.Zero; audioDirty = true; Unlist(i.Pid);
        }

        // La fenêtre vient d'être fermée mais le processus vit encore un instant : c'est le moment de lui rendre le son.
        void OnGone(IntPtr hk, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
        {
            if (obj != 0 || child != 0) return;
            foreach (var i in Items) if (i.H == h && !i.Gone) { i.Gone = true; audioDirty = !SyncAudio(); return; }
        }

        // ------------------------------------------------------------ premier plan et vraies entrées

        void OnForeground(IntPtr hk, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
        {
            if (Flasher.Busy) return;
            foreach (var i in Items)
            {
                bool fg = i.H == h;
                if (fg && i.FgSince < 0) { i.FgSince = Now; i.Greeted = false; keys.Drain(); audioDirty = true; }
                else if (!fg && i.FgSince >= 0) { i.FgSince = -1; i.BgSince = i.LastFg = Now; audioDirty = true; }
            }
        }

        // ------------------------------------------------------------ boucle principale

        public void Tick()
        {
            // Borné : le temps où le PC était en veille n'est pas du temps protégé.
            double now = Now, dt = now - lastTick; lastTick = now;
            if (dt > 60) { sleptAt = now; Log(L.T("Le PC s'est mis en veille : pas d'anti-AFK pendant ") + Ago(dt) + "."); }
            dt = Math.Min(5, dt);
            sound.Resume();
            if (now - lastScan > 2) { lastScan = now; Scan(); Titles(); Play(); }
            if (now - lastLog > 4) { lastLog = now; CheckLogs(); }

            if (!Flasher.Busy)
            {
                foreach (var i in Items)
                {
                    bool fg = i.Foreground;
                    if (fg && i.FgSince < 0) { i.FgSince = now; i.Greeted = false; keys.Drain(); audioDirty = true; }
                    else if (!fg && i.FgSince >= 0) { i.FgSince = -1; i.BgSince = i.LastFg = now; audioDirty = true; }
                }
            }

            foreach (var i in Items.ToArray()) Step(i, now, dt);
            Orphans(); LockWatch(now);

            KeepAwake();
            if (audioDirty || now - lastAudio > 5) { lastAudio = now; audioDirty = !SyncAudio(); }
            if (Cfg.Stale != sound.Risky) { Cfg.Stale = sound.Risky; Cfg.Dirty = true; }
            if (Cfg.Dirty && now - lastSave > 2) { lastSave = now; Cfg.Save(); }
        }

        void Step(Instance i, double now, double dt)
        {
            bool fg = i.FgSince >= 0;
            if (fg) i.LastFg = now;
            if (Active(i))
            {
                if (!fg) i.Afk += dt;
                if (fg && Cfg.ResetOnFocus && !i.Flashing && !Flasher.Busy)
                {
                    // Dès que l'utilisateur revient, une touche neutre remet aussi à zéro le compteur de Roblox lui-même.
                    if (!i.Greeted && now - i.FgSince > 0.3) { i.Greeted = true; Send(i, L.T("retour sur l'instance"), Neutral); }
                    else if (i.Greeted && sending == 0 && keys.Any(i.H)) { i.LastReal = now; Arm(i); }
                }
                if (!i.Flashing && now >= i.RetryAt && ShouldFlash(i, now, fg)) Send(i, "anti-AFK");
            }
            Modes(i, now, fg);
            Reminders(i, now);
        }

        bool ShouldFlash(Instance i, double now, bool fg)
        {
            if (Locked) return false; // Windows refuserait : l'essai se fera au déverrouillage
            double left = i.Deadline - now;
            if (left <= 0) return now - lastFlash > 3;
            if (fg || !Cfg.Smart) return false;
            double window = !i.Synced ? SyncDelay - 5 : Math.Min(120, i.S.Interval * 60 / 5.0);
            return left <= window && now - lastFlash > 20 && Native.IdleSeconds() >= 2.5;
        }

        const int Neutral = 0x7E; // F15 : sans effet en jeu

        public void Send(Instance i, string why) { Send(i, why, Cfg.Key); }

        void Send(Instance i, string why, int key)
        {
            if (i.Flashing) return;
            i.Flashing = true; lastFlash = Now; sending++;
            Flasher.Enqueue(i.H, (ushort)key, (ok, ms) =>
            {
                // Notre propre touche ne doit pas être relue comme une vraie entrée sur l'instance au premier plan.
                i.Flashing = false; sending--; touched = Now; keys.Drain(); Flashed();
                if (ok)
                {
                    i.Fails = 0; i.Flashes++; i.LastOk = Now; Arm(i);
                    Cfg.TotalFlashes++; Cfg.Dirty = true;
                    Log(L.T("« ") + i.S.Name + L.T(" » : ") + why + L.T(", touche envoyée (") + ms + L.T(" ms)."));
                }
                else if (Native.IsWindow(i.H))
                {
                    // Le minuteur n'est jamais relancé après un échec : on réessaie tant que ça ne passe pas.
                    i.Fails++; int wait = Math.Min(10, 3 + i.Fails); i.RetryAt = Now + wait;
                    Log(L.T("« ") + i.S.Name + L.T(" » : échec n°") + i.Fails + L.T(", nouvel essai dans ") + wait + " s.");
                    if (i.Fails == 3) Alert(i.Id * 10, i.S.Name + L.T(" ne répond pas"), L.T("Roblox refuse le focus. S'il est lancé en administrateur, lance aussi cette app en administrateur."));
                }
                Changed();
            });
        }

        // ------------------------------------------------------------ performances

        void Modes(Instance i, double now, bool fg)
        {
            if (i.Flashing || !Native.IsWindow(i.H)) return;
            // En pause ou anti-AFK coupé, l'app ne touche plus à l'instance : ni Éco, ni Veille, ni RAM.
            bool run = !Paused && i.S.Enabled;
            bool eco = run && i.S.Mode == 1 && !fg && !i.Awake;
            if (eco != i.EcoOn) SetEco(i, eco);
            // Le temps passé en pause ne compte pas : à la reprise, les délais repartent de zéro.
            if (!run) { i.BgSince = now; i.Trimmed = false; return; }

            if (i.Laid && i.Minimized && now - i.LaidAt > 6) i.Laid = false; // réduite à la main : la Veille reprend
            bool away = !fg && !i.Awake && !i.Ringing && !i.Laid;
            bool sleep = i.S.Mode == 2 && away && now - i.BgSince > 4;
            if (!sleep && Cfg.AutoSleep > 0 && away && now - i.BgSince > Cfg.AutoSleep * 60) sleep = true;
            // Un autre jeu a l'écran : même une fenêtre rangée se met de côté, et reviendra à sa place.
            if (gaming.Name != null && !fg && !i.Awake && !i.Ringing && now - i.BgSince > 4)
            {
                sleep = true; if (!i.Minimized) { if (!i.Put) { i.Put = true; i.PutLaid = i.Laid; } i.Laid = false; }
            }
            if (sleep && !i.Minimized) { Native.MinimizeSilently(i.H); Log(L.T("« ") + i.S.Name + L.T(" » mise en veille.")); }

            bool wantTrim = (eco || (sleep && i.Minimized)) && Cfg.TrimRam;
            if (wantTrim && !i.Trimmed && now - i.BgSince > 6) { i.Trimmed = true; Trim(i.Pid); }
            if (fg) i.Trimmed = false;
        }

        static void Trim(uint pid)
        {
            IntPtr p = Native.OpenProcess(0x0500, false, pid);
            if (p == IntPtr.Zero) return;
            Native.EmptyWorkingSet(p); Native.CloseHandle(p);
        }

        void SetEco(Instance i, bool on)
        {
            IntPtr p = Native.OpenProcess(0x0600, false, i.Pid);
            if (p == IntPtr.Zero) { i.EcoOn = on; return; }
            try
            {
                UIntPtr proc, sys;
                if (!Native.GetProcessAffinityMask(p, out proc, out sys)) return;
                if (i.FullMask == UIntPtr.Zero) i.FullMask = BitCount(proc.ToUInt64()) > 2 ? proc : sys;
                ulong mask = on ? TwoThreads(i.FullMask.ToUInt64(), i.SlotIndex) : i.FullMask.ToUInt64();
                if (!Native.SetProcessAffinityMask(p, (UIntPtr)mask)) return;
                i.EcoOn = on; Unlist(i.Pid);
                if (on) { Cfg.Limited.Add(i.Pid + "@" + Started(i.Pid) + "@" + i.FullMask.ToUInt64()); Cfg.Dirty = true; }
            }
            finally { Native.CloseHandle(p); }
        }

        static long Started(uint pid)
        {
            try { using (var p = Process.GetProcessById((int)pid)) return p.StartTime.ToFileTimeUtc(); }
            catch (ArgumentException) { return 0; }
            catch (InvalidOperationException) { return 0; }
            catch (System.ComponentModel.Win32Exception) { return 0; }
        }

        void Unlist(uint pid) { if (Cfg.Limited.RemoveAll(x => x.StartsWith(pid + "@", StringComparison.Ordinal)) > 0) Cfg.Dirty = true; }

        // L'app a été tuée pendant qu'Éco était actif : on rend leurs processeurs aux Roblox encore en vie.
        void FreeLimited()
        {
            foreach (string x in Cfg.Limited)
            {
                string[] q = x.Split('@'); uint pid; long born; ulong mask;
                if (q.Length != 3 || !uint.TryParse(q[0], out pid) || !long.TryParse(q[1], out born) || !ulong.TryParse(q[2], out mask) || born == 0 || mask == 0 || Started(pid) != born) continue;
                IntPtr p = Native.OpenProcess(0x0600, false, pid); if (p == IntPtr.Zero) continue;
                if (Native.SetProcessAffinityMask(p, (UIntPtr)mask)) Log(L.T("Mode Éco resté actif après un arrêt brutal : annulé (PID ") + pid + ").");
                Native.CloseHandle(p);
            }
            if (Cfg.Limited.Count > 0) { Cfg.Limited.Clear(); Cfg.Dirty = true; }
        }

        static int BitCount(ulong v) { int n = 0; while (v != 0) { v &= v - 1; n++; } return n; }

        static ulong TwoThreads(ulong full, int slot)
        {
            var bits = new List<int>();
            for (int b = 0; b < 64; b++) if ((full & (1UL << b)) != 0) bits.Add(b);
            if (bits.Count <= 2) return full;
            int pair = slot % (bits.Count / 2) * 2;
            return (1UL << bits[pair]) | (1UL << bits[pair + 1]);
        }

        void KeepAwake()
        {
            bool want = Dark;
            if (Cfg.KeepAwake) foreach (var i in Items) if (Active(i)) want = true;
            if (want == awakeOn) return;
            awakeOn = want;
            Native.SetThreadExecutionState(want ? 0x80000001u : 0x80000000u);
        }

        // ------------------------------------------------------------ son

        // Faux si un passage est déjà en cours : à redemander au tour suivant.
        bool SyncAudio()
        {
            bool any = Cfg.EverMuted || Cfg.SoloSound;
            foreach (var i in Items) any |= i.S.Mute;
            if (!any || (Items.Count == 0 && !sound.Tracking)) return true;
            var want = new Dictionary<uint, bool>();
            foreach (var i in Items)
            {
                bool m = !i.Gone && (i.S.Mute || (Cfg.SoloSound && i.FgSince < 0));
                if (m && !Cfg.EverMuted) { Cfg.EverMuted = true; Cfg.Dirty = true; }
                want[i.Pid] = m;
            }
            return sound.Sync(want);
        }

        void ReleaseAudio()
        {
            if (!Cfg.EverMuted) return;
            var want = new Dictionary<uint, bool>();
            foreach (var i in Items) want[i.Pid] = false;
            sound.Release(want);
            Cfg.Stale = sound.Risky;
        }

        // ------------------------------------------------------------ fenêtres rangées

        Tiler tiler; int tiling; string tiledAs = ""; double tileAt = -1; public bool Tiled { get { return tiler != null && tiler.Any; } }

        // Touche F11 : c'est elle qui fait entrer et sortir Roblox du plein écran.
        void Full(IntPtr h) { using (var done = new ManualResetEvent(false)) { Flasher.Enqueue(h, 0x7A, (ok, ms) => { try { done.Set(); } catch (ObjectDisposedException) { } }); done.WaitOne(3000); } Thread.Sleep(500); }

        static string Sign(List<Instance> l) { var s = new StringBuilder(); foreach (var i in l) s.Append(i.H.ToInt64()).Append(' '); return s.ToString(); }

        // Range toutes les fenêtres Roblox sur ces écrans. say : le résultat, en une phrase.
        public void Tile(List<System.Drawing.Rectangle> areas, Action<string> say)
        {
            if (tiling > 0) return; var l = Items.FindAll(i => !i.Manual && !i.Gone); if (l.Count == 0) { say(L.T("Aucun Roblox ouvert à ranger.")); return; }
            if (tiler == null) tiler = new Tiler(Full); tiling++; tiledAs = Sign(l); var hs = l.ConvertAll(i => i.H); foreach (var i in l) { i.Laid = true; i.LaidAt = Now; }
            ThreadPool.QueueUserWorkItem(delegate
            {
                var big = System.Drawing.Size.Empty; try { big = tiler.Lay(hs, areas); }
                finally { main(() => { tiling--; say(big.IsEmpty ? (l.Count == 1 ? L.T("1 fenêtre rangée.") : l.Count + L.T(" fenêtres rangées.")) : L.T("Roblox refuse d'être plus petit que ") + big.Width + " × " + big.Height + L.T(" : les fenêtres se chevauchent un peu.")); Changed(); }); }
            });
        }

        public void Untile()
        {
            if (tiling > 0 || tiler == null) return; tiling++; tiledAs = Sign(Items.FindAll(i => !i.Manual)); foreach (var i in Items) { i.Laid = false; i.BgSince = Now; }
            ThreadPool.QueueUserWorkItem(delegate { try { tiler.Back(); } finally { main(() => { tiling--; Changed(); }); } });
        }

        // Vrai quand des fenêtres se sont ouvertes ou fermées et que tout est calme depuis quelques secondes : c'est le moment de ranger de nouveau.
        public bool TileDue(bool calm)
        {
            if (tiler != null) tiler.Forget(); var l = Items.FindAll(i => !i.Manual); string s = Sign(l); if (s == tiledAs || tiling > 0) { tileAt = -1; return false; }
            if (l.Count == 0) { tiledAs = s; return false; } if (tileAt < 0 || !calm) { tileAt = Now; return false; } if (Now - tileAt < 4) return false; tileAt = -1; return true;
        }

        public string AliveRoblox() { return sound.Alive(); }

        // Windows s'arrête : rien n'est détruit, car l'utilisateur peut encore annuler l'arrêt.
        public void Release()
        {
            ReleaseAudio();
            long t = SessionAfk();
            Cfg.TotalAfk += t; Cfg.Save(); Cfg.TotalAfk -= t;
        }

        public void SetMute(Instance i, bool m) { i.S.Mute = m; audioDirty = true; Touch(); }

        // ------------------------------------------------------------ rappels et déconnexions

        // keep : cette durée devient celle proposée la prochaine fois (pas pour « +10 min »).
        public void Remind(Instance i, int minutes, bool keep)
        {
            i.Ringing = false; i.Opened = false;
            if (minutes <= 0) { i.RemindAt = DateTime.MinValue; Log(L.T("« ") + i.S.Name + L.T(" » : rappel annulé.")); }
            else { i.RemindAt = DateTime.UtcNow.AddMinutes(minutes); if (keep) i.S.Remind = minutes; Log(L.T("« ") + i.S.Name + L.T(" » : rappel à ") + i.RemindAt.ToLocalTime().ToString("HH:mm") + "."); }
            Touch();
        }

        static bool TooLate(Slot s) { return s.RemindAt != DateTime.MinValue && (DateTime.UtcNow - s.RemindAt).TotalMinutes > 10; }

        // Rappels dont l'instance n'est pas ouverte : on prévient quand même, sauf si l'heure est passée depuis longtemps.
        void Orphans()
        {
            for (int k = 0; k < Cfg.Slots.Count; k++)
            {
                var s = Cfg.Slots[k];
                if (s.RemindAt == DateTime.MinValue || DateTime.UtcNow < s.RemindAt || Items.Exists(i => i.SlotIndex == k)) continue;
                bool late = TooLate(s); s.RemindAt = DateTime.MinValue; Cfg.Dirty = true;
                Log(L.T("« ") + s.Name + L.T(" » : ") + (late ? L.T("rappel passé pendant que l'app était fermée.") : L.T("c'est l'heure du rappel (instance fermée).")));
                if (late) continue;
                if (Cfg.RemindSound) Audio.Chime(Cfg.Sound, Cfg.Volume);
                Alert(-1 - k, L.T("Rappel : ") + s.Name, L.T("Le temps prévu est écoulé. Cette instance n'est pas ouverte."));
            }
        }

        void Reminders(Instance i, double now)
        {
            if (i.RemindAt == DateTime.MinValue) return;
            if (!i.Ringing && DateTime.UtcNow >= i.RemindAt)
            {
                i.Ringing = true; i.Opened = false; i.RingAt = now;
                Log(L.T("« ") + i.S.Name + L.T(" » : c'est l'heure du rappel."));
                if (Cfg.RemindSound) Audio.Chime(Cfg.Sound, Cfg.Volume);
                Reminder(i); Changed();
            }
            if (i.Ringing && !i.Opened && Cfg.RemindOpen && now - i.RingAt > 12 && !i.Flashing) { i.Opened = true; Open(i); }
        }

        public void Dismiss(Instance i) { i.Ringing = false; i.RemindAt = DateTime.MinValue; i.BgSince = Now; Touch(); }

        void CheckLogs()
        {
            foreach (var i in Items)
            {
                if (i.Log == null) continue;
                string e = i.Log.Poll(); Identify(i, i.Log.Account);
                if (e == null) continue;
                if (e == "ok") { if (i.Lost) { i.Lost = false; Arm(i); Log(L.T("« ") + i.S.Name + L.T(" » est reconnectée.")); Changed(); } continue; }
                if (i.Lost) continue;
                i.Lost = true;
                Log(L.T("« ") + i.S.Name + L.T(" » a été déconnectée") + e + ".");
                string why = e.Contains("278") ? Why(i) : "";
                if (why != "")
                {
                    Log(L.T("Pourquoi : ") + why);
                    Log(L.T("Détail : minuteur ") + Duration.Text(i.S.Interval) + L.T(", dernière touche envoyée ") + Past(i.LastOk) + L.T(", dernière vraie entrée ") + Past(i.LastReal) + ", " + (i.FgSince >= 0 ? L.T("au premier plan") : L.T("en arrière-plan")) + L.T(", suivie depuis ") + Ago(Now - i.Since) + ".");
                }
                if (Cfg.AlertLost) { if (Cfg.RemindSound) Audio.Chime(Cfg.Sound, Cfg.Volume); Alert(i.Id * 10, i.S.Name + L.T(" est déconnectée"), why == "" ? L.T("Roblox a coupé la connexion") + e + "." : L.T("Inactivité (code 278). ") + why); }
                Changed();
            }
        }

        static string Ago(double s) { return s < 60 ? L.T("moins d'une minute") : Duration.Text(Math.Floor(s / 60)); }
        string Past(double at) { return at < 0 ? L.T("jamais") : L.Ago(Ago(Now - at)); }

        // La cause la plus probable d'une déconnexion pour inactivité, d'après ce que l'app sait.
        string Why(Instance i)
        {
            const double limit = 20 * 60; double now = Now;
            if (Paused) return L.T("L'app était en pause.");
            if (!i.S.Enabled) return L.T("L'anti-AFK était désactivé pour cette instance.");
            if (Locked || unlockedAt > Math.Max(i.LastOk, now - limit)) return L.T("Le PC était verrouillé, Windows bloquait la touche.");
            if (sleptAt > Math.Max(i.LastOk, now - limit)) return L.T("Le PC s'était mis en veille.");
            if (i.Fails > 0) return L.T("Roblox refusait la touche (") + i.Fails + (i.Fails > 1 ? L.T(" échecs).") : L.T(" échec)."));
            if (i.S.Interval > 19.5) return L.T("Le minuteur est réglé sur ") + Duration.Text(i.S.Interval) + L.T(", il faut 19 min ou moins.");
            if (i.LastOk >= 0 && now - i.LastOk < limit) return L.T("Une touche est partie ") + Past(i.LastOk) + L.T(", mais Roblox ne l'a pas comptée.");
            if (now - i.Since < limit) return L.T("L'app ne suivait cette instance que depuis ") + Ago(now - i.Since) + ".";
            if (i.LastReal > i.LastOk) return L.T("Une vraie touche ou un clic a remis le minuteur à zéro ") + Past(i.LastReal) + ".";
            return L.T("Aucune touche n'est partie depuis longtemps.");
        }

        // ------------------------------------------------------------ compte Roblox

        void Identify(Instance i, string id)
        {
            if (id == null || id == i.Account) return;
            i.Account = id; Bind(i, id);
            string mine = NameOf(id); if (mine != null) { Named(i, mine); return; }
            Accounts.Find(id, Cfg.Accounts, (name, asked) => main(() =>
            {
                if (asked) { Cfg.Accounts[id] = name; Cfg.Dirty = true; }
                if (i.Account != id || !Items.Contains(i)) return;
                Named(i, name);
            }));
        }

        void Named(Instance i, string name)
        {
            i.AccountName = name;
            if (i.S.Auto && i.S.Name != name) { i.S.Name = name; Touch(); }
        }

        // Donne à l'instance les réglages de son compte : minuteur, mode, son, couleur, rappel.
        void Bind(Instance i, string id)
        {
            int at = Cfg.Slots.FindIndex(s => s.Account == id);
            if (at >= 0 && Items.Exists(x => x != i && x.SlotIndex == at)) return; // même compte ouvert deux fois
            if (at < 0)
            {
                if (i.S.Account == "") { i.S.Account = id; Cfg.Dirty = true; return; }
                for (at = 0; at < Cfg.Slots.Count; at++) { int k = at; if (Cfg.Slots[k].Account == "" && !Items.Exists(x => x.SlotIndex == k)) break; }
                Cfg.SlotAt(at).Account = id;
            }
            if (at == i.SlotIndex) return;
            i.SlotIndex = at; i.S = Cfg.Slots[at]; i.Deadline = Math.Min(i.Deadline, Now + i.S.Interval * 60);
            Items.Sort((a, b) => a.SlotIndex.CompareTo(b.SlotIndex)); audioDirty = true; Cfg.Dirty = true;
        }

        // Les réglages d'un compte fermé, créés au besoin. Toujours en fin de liste : aucune instance ouverte n'y touche.
        public Slot SlotFor(string id)
        {
            var s = Cfg.Of(id); if (s != null) return s;
            s = Cfg.SlotAt(Cfg.Slots.Count); s.Account = id; s.Name = NameOf(id) ?? s.Name; Cfg.Dirty = true; return s;
        }

        // Nom vide : l'instance reprend celui de son compte.
        public void Rename(Instance i, string name)
        {
            if (name == i.S.Name) return;
            i.S.Auto = name == "";
            i.S.Name = name != "" ? name : i.AccountName ?? Cfg.Names[i.SlotIndex % Cfg.Names.Length];
            Touch();
        }

        // ------------------------------------------------------------ PC verrouillé

        // Session verrouillée (Win+L) ou déconnectée : Windows refuse toute touche et tout changement de focus.
        public void SetLocked(bool on)
        {
            if (Locked == on) return;
            Locked = on;
            if (on)
            {
                lockedAt = Now; lockWarned = false;
                if (Items.Exists(Active)) Log(L.T("PC verrouillé : Windows bloque l'anti-AFK jusqu'au déverrouillage."));
                return;
            }
            unlockedAt = Now;
            // Les essais en retard partent tout de suite.
            foreach (var i in Items) i.RetryAt = 0;
            if (!lockWarned) return;
            Log(L.T("PC déverrouillé après ") + Ago(Now - lockedAt) + ".");
            if (Cfg.AlertLost) Alert(-1000, L.T("PC verrouillé pendant ") + Ago(Now - lockedAt), L.T("L'anti-AFK ne pouvait pas agir. Éteins plutôt l'écran, sans verrouiller (Win+L)."));
        }

        void LockWatch(double now)
        {
            if (!Locked || lockWarned) return;
            var late = Items.Find(i => Active(i) && now >= i.Deadline); if (late == null) return;
            lockWarned = true;
            Log(L.T("« ") + late.S.Name + L.T(" » va être déconnectée si le PC reste verrouillé."));
            if (Cfg.AlertLost && Cfg.RemindSound) Audio.Chime(Cfg.Sound, Cfg.Volume); // le son passe, pas l'image
        }

        // ------------------------------------------------------------ commandes

        public void Open(Instance i)
        {
            if (Native.IsIconic(i.H)) Native.ShowWindow(i.H, 9);
            Native.Focus(i.H);
            i.BgSince = Now;
        }

        public void SetPaused(bool p)
        {
            if (Paused == p) return;
            Paused = p;
            if (!p) foreach (var i in Items) if (i.Deadline < Now) i.Deadline = Now;
            Log(p ? L.T("Tout est en pause : ni anti-AFK, ni Éco, ni Veille.") : L.T("Reprise de l'anti-AFK."));
            Changed();
        }

        public void SetInterval(Instance i, double min)
        {
            min = Duration.Snap(min, Cfg.MinInterval, Cfg.MaxInterval);
            if (min == i.S.Interval) return;
            // L'échéance part de la dernière action réelle : raccourcir le minuteur ne doit pas rallonger l'attente.
            double start = i.Deadline - i.S.Interval * 60;
            i.S.Interval = min;
            if (i.Synced) i.Deadline = Math.Max(Now + 2, start + min * 60);
            Touch();
        }

        public void SetEnabled(Instance i, bool on)
        {
            i.S.Enabled = on;
            // Échéance déjà passée pendant la désactivation : on envoie tout de suite au lieu de repartir pour un tour.
            if (on && i.Deadline < Now) i.Deadline = Now;
            Touch();
        }
        public void SetMode(Instance i, int m) { i.S.Mode = Math.Max(0, Math.Min(2, m)); i.BgSince = Math.Min(i.BgSince, Now - 2); i.Trimmed = false; Touch(); }

        public void Apply(Instance i, Profile p)
        {
            SetInterval(i, p.Interval); SetMode(i, p.Mode); SetMute(i, p.Mute); i.S.Remind = p.Remind;
            Log(L.T("Profil « ") + p.Name + L.T(" » appliqué à « ") + i.S.Name + L.T(" ».")); Touch();
        }

        public void AudioChanged() { audioDirty = true; }

        void Restore(Instance i)
        {
            if (!Native.IsWindow(i.H)) return;
            Flasher.Repair(i.H); if (i.Titled) { Native.Entitle(i.H, "Roblox"); i.Titled = false; }
            if (i.EcoOn) SetEco(i, false);
        }

        public void Shutdown()
        {
            for (int k = 0; k < 40 && Flasher.Busy; k++) Thread.Sleep(25);
            Return(); foreach (var i in Items) { Restore(i); Forget(i); Cfg.TotalAfk += (long)i.Afk; }
            ReleaseAudio();
            Native.SetThreadExecutionState(0x80000000u);
            if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook);
            hook = IntPtr.Zero;
            Cfg.Save();
        }

        // ------------------------------------------------------------ état envoyé à l'interface

        static string F(double d) { return d.ToString("0.0", CultureInfo.InvariantCulture); }

        // extra : ce que le programme principal ajoute à la ligne d'état (version, thème, mise à jour).
        public string Snapshot(string extra)
        {
            var b = new StringBuilder();
            b.Append("S\t").Append(Paused ? 1 : 0).Append('\t').Append(Cfg.ResetOnFocus ? 1 : 0).Append('\t').Append(Cfg.Smart ? 1 : 0).Append('\t')
             .Append(Cfg.SoloSound ? 1 : 0).Append('\t').Append(Cfg.KeepAwake ? 1 : 0).Append('\t').Append(Cfg.Overlay ? 1 : 0).Append('\t')
             .Append(Cfg.HotKeys ? 1 : 0).Append('\t').Append(Cfg.RemindOpen ? 1 : 0).Append('\t').Append(Cfg.RemindSound ? 1 : 0).Append('\t')
             .Append(Cfg.AlertLost ? 1 : 0).Append('\t').Append(Cfg.TrimRam ? 1 : 0).Append('\t').Append(Cfg.Effects ? 1 : 0).Append('\t')
             .Append(Cfg.AutoSleep).Append('\t').Append(Cfg.Key).Append('\t').Append(Cfg.TotalFlashes).Append('\t').Append(Cfg.TotalAfk + SessionAfk()).Append('\t').Append(Startup.On ? 1 : 0).Append('\t').Append(extra).Append('\t').Append(Cfg.Multi ? 1 : 0).Append('\t').Append(Cfg.LaunchDelay).Append('\t').Append(Cfg.FullClose ? 1 : 0).Append('\t').Append(Cfg.PalAlert ? 1 : 0).Append('\t').Append(Cfg.CapMode).Append('\t').Append(Cfg.Cap).Append('\t').Append(Cfg.PalQuiet ? 1 : 0).Append('\t').Append(Cfg.Seen).Append('\t').Append(Cfg.Volume).Append('\t').Append(Cfg.Sound).Append('\t').Append(Cfg.PalSound).Append('\t').Append(Cfg.AutoCheck ? 1 : 0).Append('\t').Append(Tiled ? 1 : 0).Append('\t').Append(Cfg.AutoTile ? 1 : 0).Append('\t').Append(Cfg.TileOn).Append('\t').Append(Cfg.Lang == "en" ? 1 : 0).Append('\t').Append(Cfg.Titles ? 1 : 0).Append('\t').Append(Cfg.MemGuard ? 1 : 0).Append('\t').Append(Cfg.GameSleep ? 1 : 0).Append('\t').Append(Cfg.GameAlert ? 1 : 0).Append('\t').Append(Cfg.Tend ? 1 : 0).Append('\t').Append(Cfg.TendNag ? 1 : 0).Append('\n');
            foreach (var i in Items)
            {
                double remind = i.RemindAt == DateTime.MinValue ? -1 : Math.Max(0, (i.RemindAt - DateTime.UtcNow).TotalSeconds);
                b.Append("I\t").Append(i.Id).Append('\t').Append(i.H.ToInt64()).Append('\t').Append(i.S.Name).Append('\t').Append(i.S.Color).Append('\t')
                 .Append(i.S.Enabled ? 1 : 0).Append('\t').Append(Duration.Wire(i.S.Interval)).Append('\t').Append(F(Remaining(i))).Append('\t').Append(i.S.Mode).Append('\t')
                 .Append(i.S.Mute ? 1 : 0).Append('\t').Append(F(remind)).Append('\t').Append(i.S.Remind).Append('\t').Append(i.Minimized ? 1 : 0).Append('\t')
                 .Append(i.FgSince >= 0 ? 1 : 0).Append('\t').Append(i.LastOk < 0 ? "-1" : F(Now - i.LastOk)).Append('\t').Append(i.Fails).Append('\t')
                 .Append(i.Flashes).Append('\t').Append(F(i.Afk)).Append('\t').Append(i.Lost ? 1 : 0).Append('\t').Append(i.Ringing ? 1 : 0).Append('\t')
                 .Append(i.Manual ? 1 : 0).Append('\t').Append(i.Pid).Append('\t').Append(i.Account ?? "").Append('\n');
            }
            foreach (var p in Cfg.Profiles)
                b.Append("P\t").Append(p.Name).Append('\t').Append(Duration.Wire(p.Interval)).Append('\t').Append(p.Mode).Append('\t').Append(p.Mute ? 1 : 0).Append('\t').Append(p.Remind).Append('\n');
            return b.Append("E\n").ToString();
        }

        long SessionAfk() { double t = 0; foreach (var i in Items) t += i.Afk; return (long)t; }
    }
}
