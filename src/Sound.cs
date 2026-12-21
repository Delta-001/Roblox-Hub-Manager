using System;
using System.Collections.Generic;
using System.Threading;

namespace RobloxHub
{
    // Windows retient le muet par exe, tel qu'il est à la mort du processus : le Roblox suivant en hérite.
    // Chaque processus dont on touche le son est donc suivi jusqu'à sa mort, même une fois sa fenêtre disparue.
    class Sound
    {
        class Track { public IntPtr Proc; public bool Roblox; public bool? Muted; }

        readonly Dictionary<uint, Track> known = new Dictionary<uint, Track>();
        readonly object gate = new object();
        int busy;
        // Lus par la boucle principale sans verrou : un service audio bloqué ne doit pas figer l'anti-AFK.
        volatile bool stale, risky, tracking, closed;

        public Sound(bool wasStale) { stale = risky = wasStale; }

        // Le dernier Roblox est mort muet : le prochain démarrerait sans son.
        public bool Stale { get { return stale; } }
        // Idem, ou un Roblox est muet en ce moment : c'est ce qu'il faut retenir si l'app est tuée.
        public bool Risky { get { return risky; } }
        public bool Tracking { get { return tracking; } }
        public bool Seen(uint pid) { lock (gate) { Track t; return known.TryGetValue(pid, out t) && t.Muted.HasValue; } }

        // Faux si un passage est déjà en cours : à redemander.
        public bool Sync(Dictionary<uint, bool> want)
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return false;
            ThreadPool.QueueUserWorkItem(delegate { try { Run(want, true); } finally { Interlocked.Exchange(ref busy, 0); } });
            return true;
        }

        // Rend le son à tout le monde, et plus rien ne le recoupe avant Resume.
        public void Release(Dictionary<uint, bool> want)
        {
            if (!Monitor.TryEnter(gate, 3000)) { closed = true; return; }
            try { Run(want, true); closed = true; }
            finally { Monitor.Exit(gate); }
        }

        public void Resume() { closed = false; }

        // Les Roblox vivants à qui on vient de rendre le son : le veilleur reprend leur suivi.
        public string Alive()
        {
            var ids = new List<string>();
            if (!Monitor.TryEnter(gate, 500)) return "";
            try { foreach (var kv in known) if (kv.Value.Roblox && kv.Value.Muted == false) ids.Add(kv.Key.ToString()); }
            finally { Monitor.Exit(gate); }
            return string.Join(",", ids);
        }

        public void Adopt(string pids)
        {
            foreach (string s in pids.Split(','))
            {
                uint pid; if (!uint.TryParse(s, out pid)) continue;
                IntPtr p = Native.OpenProcess(0x100000, false, pid);
                // Déjà mort : il avait retrouvé le son, donc le prochain Roblox l'aura aussi.
                if (p == IntPtr.Zero) stale = false;
                else { known[pid] = new Track { Proc = p, Roblox = true, Muted = false }; tracking = true; }
            }
        }

        // sweep : rend aussi le son aux processus suivis qui ne sont plus demandés (fenêtre fermée, processus encore là).
        public void Run(Dictionary<uint, bool> want, bool sweep)
        {
            lock (gate)
            {
                if (closed) return;
                if (sweep) foreach (uint pid in known.Keys) if (!want.ContainsKey(pid)) want[pid] = false;
                foreach (uint pid in want.Keys)
                {
                    if (known.ContainsKey(pid)) continue;
                    // La poignée gardée ouverte empêche aussi Windows de réattribuer ce PID.
                    IntPtr p = Native.OpenProcess(0x100000, false, pid);
                    if (p != IntPtr.Zero) known[pid] = new Track { Proc = p, Roblox = Engine.IsRobloxProcess(pid) };
                }
                foreach (var kv in Audio.Apply(want, pid => !known.ContainsKey(pid) || !known[pid].Muted.HasValue))
                {
                    Track t;
                    // Sur un processus déjà mort, Windows répond « fait » sans rien retenir.
                    if (known.TryGetValue(kv.Key, out t) && Alive(t)) t.Muted = kv.Value;
                }
                Reap();
            }
        }

        public void Reap()
        {
            lock (gate)
            {
                bool now = false; bool? last = null;
                foreach (uint pid in new List<uint>(known.Keys))
                {
                    var t = known[pid];
                    if (Alive(t)) { now |= t.Roblox && t.Muted == true; continue; }
                    // Plusieurs morts entre deux passages : l'ordre est inconnu, un seul muet suffit à douter.
                    if (t.Roblox && t.Muted.HasValue) last = last == true || t.Muted.Value;
                    Native.CloseHandle(t.Proc); known.Remove(pid);
                }
                if (last.HasValue) stale = last.Value;
                risky = stale || now; tracking = known.Count > 0;
            }
        }

        static bool Alive(Track t) { return Native.WaitForSingleObject(t.Proc, 0) == 258; }
    }

    // L'app est fermée mais le dernier Roblox est mort muet : on attend le suivant pour lui rendre le son, puis on s'en va.
    static class Waiter
    {
        public const string Arg = "--son";

        static string core;

        static bool CoreRunning()
        {
            IntPtr h = Native.OpenMutex(0x100000, false, core);
            if (h == IntPtr.Zero) return false;
            Native.CloseHandle(h); return true;
        }

        public static void Run(string[] args)
        {
            core = "Local\\" + Ipc.Name;
            bool first; int rounds = 0;
            using (var m = new Mutex(true, core + Arg, out first))
            {
                if (!first) return;
                var s = new Sound(true);
                if (args.Length > 1) s.Adopt(args[1]);
                for (int k = 0; k < 40 && CoreRunning(); k++) Thread.Sleep(250);
                while (s.Stale)
                {
                    // L'app a été rouverte : elle s'en occupe elle-même.
                    if (CoreRunning()) return;
                    // Une seule fois par Roblox : si tu le coupes ensuite toi-même dans Windows, on n'y touche pas.
                    Dictionary<uint, bool> want = null;
                    for (IntPtr h = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "WINDOWSCLIENT", null); h != IntPtr.Zero; h = Native.FindWindowEx(IntPtr.Zero, h, "WINDOWSCLIENT", null))
                        if (Engine.IsRoblox(h) && !s.Seen(Native.Pid(h))) (want ?? (want = new Dictionary<uint, bool>()))[Native.Pid(h)] = false;
                    if (want != null) s.Run(want, false); else if (s.Tracking) s.Reap();
                    if (++rounds == 2) Native.EmptyWorkingSet(Native.GetCurrentProcess());
                    Thread.Sleep(1500);
                }
                if (CoreRunning()) return;
                var c = Cfg.Load(); c.Stale = false; c.Save();
                GC.KeepAlive(m);
            }
        }
    }
}
