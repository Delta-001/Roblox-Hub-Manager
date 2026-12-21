using System;
using System.Collections.Generic;
using System.Threading;

namespace RobloxHub
{
    // Donne le focus à Roblox une fraction de seconde, rendu transparent, le temps d'une touche.
    class Flasher
    {
        class Job { public IntPtr H; public ushort Key; public Action<bool, long> Done; }

        readonly Queue<Job> queue = new Queue<Job>();
        readonly object gate = new object();
        readonly Action<Action> post;
        volatile bool busy;
        public bool Busy { get { return busy; } }

        static readonly int[] Held = { 1, 2, 4, 0x10, 0x11, 0x12, 0x5B, 0x5C };

        public Flasher(Action<Action> postToMain)
        {
            post = postToMain;
            var t = new Thread(Loop) { IsBackground = true, Name = "flash" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public void Enqueue(IntPtr h, ushort key, Action<bool, long> done)
        {
            lock (gate) { queue.Enqueue(new Job { H = h, Key = key, Done = done }); Monitor.Pulse(gate); }
        }

        void Loop()
        {
            while (true)
            {
                Job j;
                lock (gate) { while (queue.Count == 0) Monitor.Wait(gate); j = queue.Dequeue(); }
                var sw = System.Diagnostics.Stopwatch.StartNew(); bool ok = false;
                busy = true;
                try { ok = Run(j.H, j.Key); }
                catch (Exception) { }
                finally { Thread.Sleep(30); busy = false; }
                long ms = sw.ElapsedMilliseconds; bool r = ok; var d = j.Done;
                post(() => d(r, ms));
            }
        }

        static void WaitRelease()
        {
            for (int i = 0; i < 60; i++)
            {
                bool held = false;
                foreach (int k in Held) if ((Native.GetAsyncKeyState(k) & 0x8000) != 0) held = true;
                if (!held) return;
                Thread.Sleep(25);
            }
        }

        static IntPtr WindowAbove(IntPtr h)
        {
            for (IntPtr w = Native.GetWindow(h, 3); w != IntPtr.Zero; w = Native.GetWindow(w, 3))
                if (Native.IsWindowVisible(w) && !Native.IsIconic(w) && (Native.GetWindowLongPtr(w, Native.GWL_EXSTYLE).ToInt64() & Native.WS_EX_TOPMOST) == 0) return w;
            return IntPtr.Zero;
        }

        static bool Run(IntPtr h, ushort key)
        {
            if (!Native.IsWindow(h)) return false;
            if (Native.GetForegroundWindow() == h) { Native.Tap(key); return true; }

            WaitRelease();
            IntPtr prev = Native.GetForegroundWindow(), above = WindowAbove(h), style = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
            bool min = Native.IsIconic(h), wasLayered = (style.ToInt64() & Native.WS_EX_LAYERED) != 0, ok = false;
            try
            {
                if (!wasLayered)
                {
                    Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, (IntPtr)(style.ToInt64() | Native.WS_EX_LAYERED));
                    Native.SetLayeredWindowAttributes(h, 0, 0, 2);
                }
                if (min) Native.WakeSilently(h);
                ok = Native.Focus(h);
                if (ok)
                {
                    Thread.Sleep(45);
                    ok = Native.GetForegroundWindow() == h;
                    if (ok) { Native.Tap(key); Thread.Sleep(20); }
                }
            }
            finally
            {
                // Si l'utilisateur a changé de fenêtre entre-temps, on ne lui reprend pas le focus.
                if (Native.GetForegroundWindow() == h)
                    Native.Focus(prev != IntPtr.Zero && Native.IsWindow(prev) ? prev : Native.GetShellWindow());
                if (min) Native.MinimizeSilently(h);
                if (above != IntPtr.Zero && Native.IsWindow(above) && Native.GetForegroundWindow() != h)
                    Native.SetWindowPos(h, above, 0, 0, 0, 0, Native.SWP_QUIET);
                if (!wasLayered) Unghost(h, style);
            }
            return ok;
        }

        static void Unghost(IntPtr h, IntPtr style)
        {
            Native.SetLayeredWindowAttributes(h, 0, 255, 2);
            Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, style);
        }

        // Filet de sécurité : si l'app a été tuée en plein éclair, la fenêtre serait restée invisible.
        public static bool Repair(IntPtr h)
        {
            IntPtr style = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
            uint k, f; byte a;
            if ((style.ToInt64() & Native.WS_EX_LAYERED) == 0 || !Native.GetLayeredWindowAttributes(h, out k, out a, out f) || (f & 2) == 0 || a != 0) return false;
            Unghost(h, (IntPtr)(style.ToInt64() & ~Native.WS_EX_LAYERED));
            return true;
        }
    }
}
