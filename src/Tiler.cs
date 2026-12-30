using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace RobloxHub
{
    // Range les fenêtres Roblox en grille pour qu'on les voie toutes, et sait les remettre comme avant.
    class Tiler
    {
        class Spot { public Native.PLACEMENT Was; public Rectangle At; public bool Full; }

        // Place et état de chaque fenêtre avant d'être rangée.
        readonly Dictionary<IntPtr, Spot> before = new Dictionary<IntPtr, Spot>(); readonly object gate = new object();
        // Fait entrer ou sortir une fenêtre du plein écran (touche F11). Attend que ce soit fait.
        readonly Action<IntPtr> full;
        public Tiler(Action<IntPtr> toggleFull) { full = toggleFull; }

        public bool Any { get { lock (gate) return before.Count > 0; } }

        // ------------------------------------------------------------ calcul

        // Les cases d'une zone : le nombre de colonnes qui laisse la plus grande image 16:9 à chacune.
        public static List<Rectangle> Grid(int n, Rectangle a)
        {
            var l = new List<Rectangle>(); if (n < 1) return l; int cols = 1; double best = 0;
            for (int c = 1; c <= n; c++) { double s = Fit(a, c, (n + c - 1) / c); if (s > best + 0.001) { best = s; cols = c; } }
            int rows = (n + cols - 1) / cols;
            // Les bords sont calculés un par un : pas de trou d'un pixel entre deux cases.
            for (int i = 0; i < n; i++) { int c = i % cols, r = i / cols; l.Add(Rectangle.FromLTRB(a.Left + a.Width * c / cols, a.Top + a.Height * r / rows, a.Left + a.Width * (c + 1) / cols, a.Top + a.Height * (r + 1) / rows)); }
            return l;
        }

        static double Fit(Rectangle a, int cols, int rows) { return Math.Min(a.Width / (double)cols / 16, a.Height / (double)rows / 9); }
        static double Best(int n, Rectangle a) { double s = 0; for (int c = 1; c <= n; c++) s = Math.Max(s, Fit(a, c, (n + c - 1) / c)); return s; }

        // Sur plusieurs écrans : chaque fenêtre va là où il lui restera le plus de place.
        public static List<Rectangle> Grid(int n, List<Rectangle> areas)
        {
            var count = new int[areas.Count];
            for (int i = 0; i < n; i++) { int to = 0; for (int k = 1; k < areas.Count; k++) if (Best(count[k] + 1, areas[k]) > Best(count[to] + 1, areas[to]) + 0.001) to = k; count[to]++; }
            var l = new List<Rectangle>(); for (int k = 0; k < areas.Count; k++) l.AddRange(Grid(count[k], areas[k])); return l;
        }

        // Fenêtres trop grandes pour leur case : réparties d'un bord à l'autre, un bout de chacune reste visible.
        public static Rectangle Spread(Rectangle cell, Rectangle area, Size size)
        {
            Func<int, int, int, int, int, int> at = (pos, len, lo, room, want) => want <= len ? pos : room <= len ? lo : lo + (int)((long)(pos - lo) * Math.Max(0, room - want) / (room - len));
            return new Rectangle(at(cell.X, cell.Width, area.X, area.Width, size.Width), at(cell.Y, cell.Height, area.Y, area.Height, size.Height), Math.Max(cell.Width, size.Width), Math.Max(cell.Height, size.Height));
        }

        // ------------------------------------------------------------ fenêtres

        const int Caption = 0xC00000; const uint NoActivate = 0x10, NoMove = 2, NoSize = 1, NoAsk = 0x400;

        static Rectangle Bounds(IntPtr h) { Native.RECT r; Native.GetWindowRect(h, out r); return Rectangle.FromLTRB(r.L, r.T, r.R, r.B); }
        static bool Fullscreen(IntPtr h) { return !Native.IsIconic(h) && (Native.GetWindowLongPtr(h, -16).ToInt64() & Caption) != Caption && Bounds(h).Contains(Screen.FromHandle(h).Bounds); }

        // Le cadre invisible que Windows 11 garde autour d'une fenêtre : sans lui, il resterait un vide entre deux cases.
        static Padding Edge(IntPtr h)
        {
            Native.RECT v; var r = Bounds(h); if (Native.DwmGetWindowAttribute(h, 9, out v, 16) != 0 || v.W <= 0 || v.H <= 0) return Padding.Empty;
            var p = new Padding(v.L - r.Left, v.T - r.Top, r.Right - v.R, r.Bottom - v.B); return p.Left < 0 || p.Top < 0 || p.Right < 0 || p.Bottom < 0 || p.Left > 40 || p.Bottom > 40 ? Padding.Empty : p;
        }

        // NoAsk : Windows ne demande pas son avis à la fenêtre, qui sinon imposerait sa taille minimale.
        static void Move(IntPtr h, Rectangle to) { Native.SetWindowPos(h, IntPtr.Zero, to.X, to.Y, to.Width, to.Height, NoActivate | NoAsk | 4); }

        // Passe devant les autres fenêtres, sans prendre la main.
        static void Raise(IntPtr h) { foreach (int k in new[] { -1, -2 }) Native.SetWindowPos(h, (IntPtr)k, 0, 0, 0, 0, NoActivate | NoMove | NoSize); }

        // À appeler hors du fil principal. Rend la taille que les fenêtres ont imposée, vide si toutes tiennent dans leur case.
        public Size Lay(List<IntPtr> windows, List<Rectangle> areas)
        {
            windows = windows.FindAll(h => Native.IsWindow(h) && !Native.IsHungAppWindow(h)); if (windows.Count == 0 || areas.Count == 0) return Size.Empty;
            var cells = Grid(windows.Count, areas);
            foreach (var h in windows)
            {
                bool known; lock (gate) known = before.ContainsKey(h);
                if (!known) { var s = new Spot { Was = Native.PLACEMENT.New(), At = Bounds(h), Full = Fullscreen(h) }; Native.GetWindowPlacement(h, ref s.Was); lock (gate) before[h] = s; }
                if (Fullscreen(h)) full(h);
                if (Native.IsIconic(h) || Native.IsZoomed(h)) { var p = Native.PLACEMENT.New(); Native.GetWindowPlacement(h, ref p); p.Flags = 0; p.Show = 4; Native.SetWindowPlacement(h, ref p); }
            }
            var goals = new List<Rectangle>(); for (int i = 0; i < windows.Count; i++) { goals.Add(cells[i]); Put(windows[i], cells[i]); Raise(windows[i]); }
            // Roblox peut corriger sa taille juste après.
            Thread.Sleep(450); Size big = Size.Empty;
            for (int i = 0; i < windows.Count; i++)
            {
                var h = windows[i]; var e = Edge(h); var r = Bounds(h); var seen = new Size(r.Width - e.Horizontal, r.Height - e.Vertical); if (seen.Width <= goals[i].Width + 6 && seen.Height <= goals[i].Height + 6)
                {
                    // Le cadre a pu changer en sortant du plein écran ou de l'agrandissement.
                    if (Math.Abs(r.Left + e.Left - goals[i].Left) + Math.Abs(r.Top + e.Top - goals[i].Top) + Math.Abs(seen.Width - goals[i].Width) + Math.Abs(seen.Height - goals[i].Height) > 2) Put(h, goals[i]); continue;
                }
                big = new Size(Math.Max(big.Width, seen.Width), Math.Max(big.Height, seen.Height)); Put(h, Spread(goals[i], areas.Find(a => a.Contains(goals[i])), seen));
            }
            return big;
        }

        static void Put(IntPtr h, Rectangle cell) { var e = Edge(h); Move(h, new Rectangle(cell.X - e.Left, cell.Y - e.Top, cell.Width + e.Horizontal, cell.Height + e.Vertical)); }

        // Chaque fenêtre retrouve sa place, sa taille et son état d'avant.
        public void Back()
        {
            Dictionary<IntPtr, Spot> all; lock (gate) { all = new Dictionary<IntPtr, Spot>(before); before.Clear(); }
            foreach (var k in all)
            {
                var h = k.Key; var s = k.Value; if (!Native.IsWindow(h) || Native.IsHungAppWindow(h)) continue;
                var p = s.Was; bool plain = p.Show == 1 || p.Show == 4 || p.Show == 5; if (p.Show == 2) p.Show = 7; else if (plain) p.Show = 4;
                Native.SetWindowPlacement(h, ref p); if (plain && !s.Full) Move(h, s.At); if (s.Full) full(h);
            }
        }

        // Une fenêtre fermée n'a plus rien à retrouver.
        public void Forget() { lock (gate) foreach (var h in new List<IntPtr>(before.Keys)) if (!Native.IsWindow(h)) before.Remove(h); }
    }
}
