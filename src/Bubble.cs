using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Threading;
using System.Windows.Forms;

namespace RobloxHub
{
    static class Look
    {
        static Palette P { get { return Theme.P; } }
        public static Color Canvas { get { return P.Canvas; } } public static Color Surface { get { return P.Surface; } } public static Color Raised { get { return P.Raised; } }
        public static Color Hover { get { return P.Hover; } } public static Color Hair { get { return P.Hair; } } public static Color HairStrong { get { return P.HairStrong; } }
        public static Color Ink { get { return P.Ink; } } public static Color Mute { get { return P.Mute; } } public static Color Primary { get { return Theme.Main; } }
        public static Color Pressed { get { return Theme.MainDown; } } public static Color OnPrimary { get { return Theme.OnMain; } } public static Color On { get { return Theme.Tone; } } public static Color Alert { get { return P.Alert; } }
        public static readonly Color[] Tints =
        {
            Color.FromArgb(255, 176, 120), Color.FromArgb(255, 138, 92), Color.FromArgb(89, 212, 153), Color.FromArgb(167, 139, 250),
            Color.FromArgb(255, 197, 51), Color.FromArgb(255, 126, 182), Color.FromArgb(87, 193, 255), Color.FromArgb(232, 121, 249)
        };
        public static string[] Modes { get { return new[] { L.T("Normal"), L.T("Éco"), L.T("Veille") }; } }

        public static string Clock(double s)
        {
            int t = (int)Math.Ceiling(Math.Max(0, s));
            return t >= 3600 ? (t / 3600) + " h " + (t % 3600 / 60).ToString("00") : (t / 60).ToString("00") + ":" + (t % 60).ToString("00");
        }

        public static GraphicsPath Round(RectangleF r, float k)
        {
            var p = new GraphicsPath(); float d = Math.Min(k * 2, Math.Min(r.Width, r.Height));
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        public static void Fill(Graphics g, RectangleF r, float k, Color c) { if (r.Width < 1 || r.Height < 1) return; using (var p = Round(r, k)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h)
        {
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat { Alignment = h, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(s, f, b, r, sf);
        }

        public static void Quality(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.InterpolationMode = InterpolationMode.HighQualityBilinear; }

        public static void Moon(Graphics g, RectangleF r, Color c)
        {
            using (var lg = new SolidBrush(c))
            using (var p = new GraphicsPath())
            {
                // Croissant tracé comme un contour unique : une région découpée ne serait pas lissée.
                double cx = r.X + r.Width * 0.5, cy = r.Y + r.Height * 0.5, R = r.Width * 0.5, qx = r.X + r.Width * 0.76, qy = r.Y + r.Height * 0.34, Q = r.Width * 0.46;
                double d = Math.Sqrt((qx - cx) * (qx - cx) + (qy - cy) * (qy - cy)), a = Math.Atan2(qy - cy, qx - cx);
                double u = Math.Acos((R * R + d * d - Q * Q) / (2 * R * d)), v = Math.Acos((Q * Q + d * d - R * R) / (2 * Q * d));
                Func<double, float> D = x => (float)(x * 180 / Math.PI);
                p.AddArc(r, D(a + u), D(2 * Math.PI - 2 * u));
                p.AddArc((float)(qx - Q), (float)(qy - Q), (float)(2 * Q), (float)(2 * Q), D(a + Math.PI + v), -D(2 * v));
                p.CloseFigure(); g.FillPath(lg, p);
            }
        }

        // Le logo ne suit pas le thème : c'est l'icône de l'app.
        public static Bitmap Logo(int n)
        {
            var P = Theme.All[0];
            var b = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                Quality(g);
                var r = new RectangleF(n * 0.03f, n * 0.03f, n * 0.94f, n * 0.94f);
                using (var p = Round(r, n * 0.28f)) using (var br = new LinearGradientBrush(r, Color.FromArgb(38, 40, 43), P.Canvas, 90f)) g.FillPath(br, p);
                using (var big = new Bitmap(n * 4, n * 4, PixelFormat.Format32bppArgb))
                {
                    using (var h = Graphics.FromImage(big)) { h.SmoothingMode = SmoothingMode.AntiAlias; Moon(h, new RectangleF(n * 0.9f, n * 0.9f, n * 2.2f, n * 2.2f), P.Ink); }
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(big, new Rectangle(0, 0, n, n));
                }
                using (var s = new SolidBrush(P.On)) { g.FillEllipse(s, n * 0.64f, n * 0.28f, n * 0.07f, n * 0.07f); g.FillEllipse(s, n * 0.74f, n * 0.46f, n * 0.05f, n * 0.05f); }
            }
            return b;
        }
    }

    static class Anim
    {
        public static double OutBack(double t) { const double s = 0.5; double u = t - 1; return 1 + (s + 1) * u * u * u + s * u * u; }
        public static double OutCubic(double t) { double u = 1 - t; return 1 - u * u * u; }
        public static double InCubic(double t) { return t * t * t; }

        // Une étape par image du moniteur, exécutée sur le thread de la fenêtre.
        public static void Run(Control c, int ms, Func<bool> alive, Action<double> step, Action done)
        {
            new Thread(() =>
            {
                var sw = Stopwatch.StartNew(); double t = 0;
                try
                {
                    while (t < 1)
                    {
                        t = Math.Min(1, sw.Elapsed.TotalMilliseconds / ms); double v = t;
                        if (!alive()) return;
                        c.Invoke((Action)(() => { if (alive()) step(v); }));
                        Native.DwmFlush();
                    }
                    if (done != null) c.BeginInvoke((Action)(() => { if (alive()) done(); }));
                }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
            }) { IsBackground = true }.Start();
        }
    }

    class Layer : Form
    {
        readonly bool quiet;
        public Layer(bool noActivate)
        {
            quiet = noActivate;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; BackColor = Look.Canvas;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override bool ShowWithoutActivation { get { return quiet; } }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80 | (quiet ? 0x08000000 : 0); return p; } }
        public void Place(Rectangle r) { Native.SetWindowPos(Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x14); }
    }

    class Btn { public string Id, Text; public RectangleF R; public bool Accent; }

    // ------------------------------------------------------------------ petite bulle : liste des instances

    class Popup
    {
        readonly Engine eng; readonly Action<Instance, Rectangle> pick; readonly Action openUi; readonly Func<Instance, string> gameOf;
        // lent : le focus est prêté à Roblox le temps d'une touche anti-AFK, ce n'est pas un clic ailleurs.
        Layer f; Bitmap art; int gen; double grow; bool closing, ready, lent; float k;
        // near : la bulle flottante ou l'icône d'où s'ouvre la liste. Elle n'est jamais recouverte.
        Rectangle full, near; Font fTitle, fName, fSmall;
        // Chaque carte, et l'image en direct à l'intérieur.
        readonly List<KeyValuePair<Instance, Rectangle>> cells = new List<KeyValuePair<Instance, Rectangle>>(); int tw, th, inset, foot;
        readonly Dictionary<int, IntPtr> thumbs = new Dictionary<int, IntPtr>(); readonly Dictionary<int, double> hover = new Dictionary<int, double>(); readonly Dictionary<string, Bitmap> faces = new Dictionary<string, Bitmap>();
        const int Ui = 9999, Rest = 9998; int hot = -1; RectangleF link, pause;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 500 };
        public DateTime ClosedAt = DateTime.MinValue;

        public Popup(Engine e, Action<Instance, Rectangle> onPick, Action ui, Func<Instance, string> game)
        {
            eng = e; pick = onPick; openUi = ui; gameOf = game;
            tick.Tick += delegate { if (f != null && !closing) { if (lent && !eng.Flasher.Busy) { lent = false; if (Native.GetForegroundWindow() != f.Handle) { Close(true); return; } } if (cells.Count != eng.Items.Count) Close(false); else { Render(); f.Invalidate(); } } };
        }

        public bool Visible { get { return f != null; } }
        float S(float v) { return v * k; }

        public void Toggle(Rectangle at) { if (Visible) Close(true); else if ((DateTime.Now - ClosedAt).TotalMilliseconds > 250) Open(at); }

        // Au-dessus ou en dessous de ce qui l'ouvre, du côté où il y a la place.
        internal static Rectangle Spot(Rectangle near, Size s, Rectangle wa, int gap)
        {
            int cx = near.X + near.Width / 2, cy = near.Y + near.Height / 2, x = Math.Max(wa.Left + gap, Math.Min(wa.Right - s.Width - gap, cx - s.Width / 2)), y = cy > wa.Top + wa.Height / 2 ? Math.Min(wa.Bottom, near.Top) - s.Height - gap : Math.Max(wa.Top, near.Bottom) + gap;
            if (y >= wa.Top + gap && y + s.Height <= wa.Bottom - gap) return new Rectangle(x, y, s.Width, s.Height);
            // Pas la place en hauteur : à côté.
            y = Math.Max(wa.Top + gap, Math.Min(wa.Bottom - s.Height - gap, y)); x = cx > wa.Left + wa.Width / 2 ? near.Left - s.Width - gap : near.Right + gap;
            return new Rectangle(Math.Max(wa.Left + gap, Math.Min(wa.Right - s.Width - gap, x)), y, s.Width, s.Height);
        }

        void Open(Rectangle at)
        {
            near = at; var mid = new Point(at.X + at.Width / 2, at.Y + at.Height / 2); k = Native.ScaleAt(mid); gen++; closing = false; hot = -1; cells.Clear(); hover.Clear();
            fTitle = new Font("Segoe UI Semibold", S(14), GraphicsUnit.Pixel); fName = new Font("Segoe UI Semibold", S(13), GraphicsUnit.Pixel); fSmall = new Font("Segoe UI", S(11.5f), GraphicsUnit.Pixel);
            int n = eng.Items.Count, cols = n <= 2 ? 1 : n <= 6 ? 2 : 3, gap = (int)S(10), head = (int)S(54), pad = (int)S(12); tw = (int)S(n <= 2 ? 300 : 232); th = tw * 9 / 16; inset = (int)S(6); foot = (int)S(54);
            int cw = tw + inset * 2, ch = inset + th + foot, rows = (n + cols - 1) / Math.Max(1, cols), w = pad * 2 + cols * cw + (cols - 1) * gap, h = head + (n == 0 ? (int)S(90) : rows * ch + (rows - 1) * gap) + pad;
            full = Spot(near, new Size(w, h), Screen.FromPoint(mid).WorkingArea, (int)S(10));
            for (int i = 0; i < n; i++) cells.Add(new KeyValuePair<Instance, Rectangle>(eng.Items[i], new Rectangle(pad + i % cols * (cw + gap), head + i / cols * (ch + gap), cw, ch)));
            using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b)) { float lw = g.MeasureString(L.T("Ouvrir l'app"), fName).Width + S(20); link = new RectangleF(w - pad - lw, S(11), lw, S(32)); } pause = new RectangleF(link.X - S(40), S(11), S(32), S(32));

            f = new Layer(false); Native.RoundCorners(f.Handle);
            f.Paint += (s, e) => { if (art == null) return; Look.Quality(e.Graphics); e.Graphics.DrawImage(art, new Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height)); };
            f.Deactivate += delegate { if (!ready) return; if (eng.Flasher.Busy) lent = true; else Close(true); };
            f.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(true); };
            f.MouseMove += (s, e) => Hover(e.Location); f.MouseLeave += delegate { Hover(new Point(-1, -1)); }; f.MouseUp += (s, e) => Click(e.Location);
            foreach (var c in cells) { IntPtr t; if (Native.DwmRegisterThumbnail(f.Handle, c.Key.H, out t) == 0) thumbs[c.Key.Id] = t; hover[c.Key.Id] = 0; }
            Render();
            ready = lent = false; f.Place(Scale(0.08)); f.Show(); f.Activate(); Native.Focus(f.Handle); ready = true;
            int z = gen;
            Anim.Run(f, 380, () => z == gen && f != null, t => Step(Anim.OutBack(t), Math.Min(1, t * 1.8)), null);
            tick.Start();
        }

        Rectangle Scale(double v)
        {
            double ax = near.X + near.Width / 2.0, ay = near.Y + near.Height / 2.0, cx = Math.Max(full.Left, Math.Min(full.Right, ax)), cy = Math.Max(full.Top, Math.Min(full.Bottom, ay));
            return new Rectangle((int)(cx + (full.X - cx) * v), (int)(cy + (full.Y - cy) * v), Math.Max(8, (int)(full.Width * v)), Math.Max(8, (int)(full.Height * v)));
        }

        double alpha;
        void Step(double v, double a) { grow = v; alpha = a; f.Place(Scale(v)); Thumbs(); }

        void Thumbs()
        {
            foreach (var c in cells)
            {
                IntPtr t; if (!thumbs.TryGetValue(c.Key.Id, out t)) continue; var r = c.Value; double x = r.X + inset, y = r.Y + inset;
                var d = new Native.RECT { L = (int)(x * grow), T = (int)(y * grow), R = (int)((x + tw) * grow), B = (int)((y + th) * grow) }; Native.UpdateThumb(t, d, (byte)(255 * alpha), alpha > 0.02);
            }
        }

        // La photo du compte, lue une fois par ouverture.
        Bitmap Face(string id)
        {
            Bitmap b; if (id == null) return null; if (faces.TryGetValue(id, out b)) return b; string p = Roblox.FacePath(id);
            try { if (System.IO.File.Exists(p)) using (var m = new System.IO.MemoryStream(System.IO.File.ReadAllBytes(p))) using (var i = Image.FromStream(m)) b = new Bitmap(i); } catch (ArgumentException) { } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } return faces[id] = b;
        }

        internal Bitmap Render()
        {
            if (art == null) art = new Bitmap(full.Width, full.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(art))
            {
                Look.Quality(g); g.Clear(Look.Canvas); var tone = Theme.Tone; float pad = S(16);
                // Une lueur de la couleur de l'app, en haut, comme dans la fenêtre.
                var glow = new RectangleF(-full.Width * 0.2f, -S(90), full.Width * 0.9f, S(180)); using (var p = new GraphicsPath()) { p.AddEllipse(glow); using (var b = new PathGradientBrush(p) { CenterColor = Color.FromArgb(Theme.Light ? 46 : 38, tone), SurroundColors = new[] { Color.FromArgb(0, tone) } }) g.FillPath(b, p); }
                Look.Moon(g, new RectangleF(pad, S(18), S(17), S(17)), Look.Ink);
                string title = eng.Paused ? L.T("En pause") : L.T("Mes Roblox"); Look.Text(g, title, fTitle, Look.Ink, new RectangleF(S(42), S(11), pause.X - S(46), S(32)), StringAlignment.Near);
                if (cells.Count > 1) { float tx = S(42) + g.MeasureString(title, fTitle).Width; Look.Text(g, cells.Count.ToString(), fSmall, Look.Mute, new RectangleF(tx, S(12), S(40), S(32)), StringAlignment.Near); }
                Look.Fill(g, pause, S(8), hot == Rest ? Look.Hover : Look.Raised); using (var b = new SolidBrush(Look.Ink))
                {
                    float mx = pause.X + pause.Width / 2, my = pause.Y + pause.Height / 2;
                    if (eng.Paused) g.FillPolygon(b, new[] { new PointF(mx - S(4), my - S(6)), new PointF(mx + S(6), my), new PointF(mx - S(4), my + S(6)) }); else { g.FillRectangle(b, mx - S(4.5f), my - S(5.5f), S(3), S(11)); g.FillRectangle(b, mx + S(1.5f), my - S(5.5f), S(3), S(11)); }
                }
                Look.Fill(g, link, S(8), hot == Ui ? Look.Pressed : Look.Primary); Look.Text(g, L.T("Ouvrir l'app"), fName, Look.OnPrimary, link, StringAlignment.Center);
                if (cells.Count == 0) Look.Text(g, L.T("Aucun Roblox ouvert pour l'instant"), fName, Look.Mute, new RectangleF(0, S(50), full.Width, S(84)), StringAlignment.Center);
                foreach (var c in cells) Card(g, c.Key, c.Value, (float)hover[c.Key.Id], tone);
            }
            return art;
        }

        // Une carte : l'image, puis la photo du compte entourée de son minuteur, son nom, son jeu et le temps restant.
        void Card(Graphics g, Instance i, Rectangle r, float z, Color tone)
        {
            using (var p = Look.Round(r, S(10)))
            {
                using (var b = new SolidBrush(Mix(Look.Surface, Look.Raised, z))) g.FillPath(b, p); using (var n = new Pen(Mix(Look.Hair, i.Lost ? Look.Alert : tone, i.Lost ? 1 : z), Math.Max(1, S(1.2f)))) g.DrawPath(n, p);
            }
            using (var b = new SolidBrush(Look.Canvas)) g.FillRectangle(b, r.X + inset, r.Y + inset, tw, th);
            float fy = r.Y + inset + th, d = S(32), x = r.X + S(12), y = fy + (foot - d) / 2; var at = new RectangleF(x, y, d, d); var face = Face(i.Account);
            using (var b = new SolidBrush(Look.Raised)) g.FillEllipse(b, at); var inner = at; inner.Inflate(-S(3.5f), -S(3.5f));
            if (face != null) { var was = g.Save(); using (var p = new GraphicsPath()) { p.AddEllipse(inner); g.SetClip(p, CombineMode.Intersect); g.DrawImage(face, inner); } g.Restore(was); } else Look.Text(g, i.S.Name == "" ? "" : i.S.Name.Substring(0, 1).ToUpperInvariant(), fName, Look.Mute, at, StringAlignment.Center);
            bool run = eng.Active(i); var ring = at; ring.Inflate(-S(1), -S(1)); using (var p = new Pen(Look.Hair, S(2))) g.DrawEllipse(p, ring);
            if (run) using (var p = new Pen(tone, S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, ring, -90, (float)Math.Max(1, Math.Min(360, 360 * eng.Remaining(i) / (i.S.Interval * 60))));
            string time = i.Lost || !i.S.Enabled || eng.Paused ? "" : Look.Clock(eng.Remaining(i)); float right = r.Right - S(12), room = time == "" ? 0 : g.MeasureString(time, fName).Width + S(4);
            if (time != "") Look.Text(g, time, fName, Look.Ink, new RectangleF(right - room, fy, room + S(2), foot), StringAlignment.Far);
            string game = gameOf == null ? null : gameOf(i), line = i.Lost ? L.T("Déconnecté du jeu") : !i.S.Enabled ? L.T("Anti-AFK désactivé") : eng.Paused ? L.T("En pause") : string.IsNullOrEmpty(game) ? L.T("Protégé") : game; if (i.S.Mute) line += L.T(" · muet");
            float nx = x + d + S(10), nw = right - room - nx - S(4); Look.Text(g, i.S.Name, fName, Look.Ink, new RectangleF(nx, fy + S(9), nw, S(19)), StringAlignment.Near); Look.Text(g, line, fSmall, i.Lost ? Look.Alert : Look.Mute, new RectangleF(nx, fy + S(26), nw, S(18)), StringAlignment.Near);
        }

        static Color Mix(Color a, Color b, float t) { t = Math.Max(0, Math.Min(1, t)); Func<int, int, int> m = (x, y) => (int)(x + (y - x) * t); return Color.FromArgb(m(a.A, b.A), m(a.R, b.R), m(a.G, b.G), m(a.B, b.B)); }

        int At(Point p)
        {
            if (link.Contains(p)) return Ui; if (pause.Contains(p)) return Rest;
            foreach (var c in cells) if (c.Value.Contains(p)) return c.Key.Id;
            return -1;
        }

        void Hover(Point p)
        {
            if (f == null || closing) return;
            int n = At(p); if (n == hot) return;
            hot = n; f.Cursor = n >= 0 ? Cursors.Hand : Cursors.Default;
            var from = new Dictionary<int, double>(hover); int h = ++hoverGen, g = gen;
            Anim.Run(f, 160, () => g == gen && h == hoverGen && f != null && !closing, t =>
            {
                foreach (var c in cells) { double to = c.Key.Id == hot ? 1 : 0; hover[c.Key.Id] = from[c.Key.Id] + (to - from[c.Key.Id]) * Anim.OutCubic(t); }
                Render(); f.Invalidate();
            }, null);
        }
        int hoverGen;

        void Click(Point p)
        {
            int n = At(p);
            if (n == Ui) { Close(true); openUi(); return; } if (n == Rest) { eng.SetPaused(!eng.Paused); Render(); f.Invalidate(); return; }
            foreach (var c in cells)
                if (c.Key.Id == n) { var r = new Rectangle(c.Value.X + inset + full.X, c.Value.Y + inset + full.Y, tw, th); var i = c.Key; Close(false); pick(i, r); return; }
        }

        public void Close(bool smooth)
        {
            if (f == null || closing) return;
            closing = true; tick.Stop(); int g = ++gen; ClosedAt = DateTime.Now;
            if (!smooth) { Kill(); return; }
            Anim.Run(f, 170, () => g == gen && f != null, t => Step(1 - 0.92 * Anim.InCubic(t), 1 - t), Kill);
        }

        void Kill()
        {
            foreach (var t in thumbs.Values) Native.DwmUnregisterThumbnail(t);
            thumbs.Clear();
            var old = f; f = null; closing = false;
            if (old != null) { old.Close(); old.Dispose(); }
            if (art != null) { art.Dispose(); art = null; } foreach (var b in faces.Values) if (b != null) b.Dispose(); faces.Clear();
            foreach (var x in new[] { fTitle, fName, fSmall }) if (x != null) x.Dispose();
            fTitle = fName = fSmall = null; ClosedAt = DateTime.Now;
        }
    }

    // ------------------------------------------------------------------ grand aperçu en direct, côtés floutés

    class Preview
    {
        readonly Engine eng;
        Layer back, f; IntPtr thumb; Instance cur; int gen; bool closing, woke, ready, lent; float k; double shown;
        Rectangle screen, rest, from; Font fName, fBtn; string hot = "";
        readonly List<Btn> btns = new List<Btn>();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 500 };

        public Preview(Engine e) { eng = e; tick.Tick += delegate { if (lent && f != null && !eng.Flasher.Busy) { lent = false; if (Native.GetForegroundWindow() != f.Handle) { Close(true); return; } } if (cur != null && !eng.Items.Contains(cur)) Close(false); else if (f != null) f.Invalidate(); }; }
        public bool Visible { get { return f != null; } }
        float S(float v) { return v * k; }
        int BarH { get { return (int)S(66); } }

        public void Open(Instance i, Rectangle start)
        {
            if (f != null) { if (!closing) Swap(i); return; }
            gen++; closing = false; from = start; shown = 0;
            var p = new Point(start.X + start.Width / 2, start.Y + start.Height / 2);
            screen = Screen.FromPoint(p).Bounds; k = Native.ScaleAt(p);
            fName = new Font("Segoe UI Semibold", S(16), GraphicsUnit.Pixel); fBtn = new Font("Segoe UI Semibold", S(13), GraphicsUnit.Pixel);

            back = new Layer(true) { BackColor = Color.Black, Bounds = screen };
            Native.Accent(back.Handle, 4, 0x010A0807);
            back.MouseDown += delegate { Close(true); };
            f = new Layer(false); Native.RoundCorners(f.Handle);
            f.Paint += (s, e) => Paint(e.Graphics);
            f.Deactivate += delegate { if (!ready) return; if (eng.Flasher.Busy) lent = true; else Close(true); };
            f.KeyDown += (s, e) => Key(e.KeyCode);
            f.MouseWheel += (s, e) => Step(e.Delta > 0 ? -1 : 1);
            f.MouseMove += (s, e) => { string h = At(e.Location); if (h != hot) { hot = h; f.Cursor = h == "" ? Cursors.Default : Cursors.Hand; f.Invalidate(); } };
            f.MouseUp += (s, e) => Do(At(e.Location));
            Bind(i);
            ready = lent = false; f.Place(start); back.Show(); f.Show(); f.Activate(); Native.Focus(f.Handle); ready = true;
            int g = gen;
            Anim.Run(f, 430, () => g == gen && f != null, t => Move(Anim.OutBack(t), Anim.OutCubic(t)), null);
            tick.Start();
        }

        void Bind(Instance i)
        {
            cur = i; i.Awake = true; woke = i.Minimized;
            if (woke) Native.WakeSilently(i.H);
            Native.RECT c; Native.GetClientRect(i.H, out c);
            double ratio = c.H > 60 ? (double)c.W / c.H : 16 / 9.0;
            double w = screen.Width * 0.64, h = w / ratio, max = screen.Height * 0.76 - BarH;
            if (h > max) { h = max; w = h * ratio; }
            w = Math.Max(w, S(560));
            rest = new Rectangle((int)(screen.X + (screen.Width - w) / 2), (int)(screen.Y + (screen.Height - h - BarH) / 2), (int)w, (int)h + BarH);
            Native.DwmRegisterThumbnail(f.Handle, i.H, out thumb);
        }

        void Unbind()
        {
            if (thumb != IntPtr.Zero) Native.DwmUnregisterThumbnail(thumb);
            thumb = IntPtr.Zero;
            if (cur == null) return;
            cur.Awake = false; cur.BgSince = eng.Now;
            if (woke && Native.IsWindow(cur.H) && Native.GetForegroundWindow() != cur.H) Native.MinimizeSilently(cur.H);
            cur = null;
        }

        void Move(double v, double blur)
        {
            shown = v;
            var r = new Rectangle((int)(from.X + (rest.X - from.X) * v), (int)(from.Y + (rest.Y - from.Y) * v), Math.Max(20, (int)(from.Width + (rest.Width - from.Width) * v)), Math.Max(20, (int)(from.Height + (rest.Height - from.Height) * v)));
            f.Place(r); Show(r.Size, 255);
            byte a = (byte)(1 + 140 * Math.Max(0, Math.Min(1, blur)));
            Native.Accent(back.Handle, 4, ((uint)a << 24) | 0x0A0807u);
        }

        void Show(Size s, byte a)
        {
            if (thumb == IntPtr.Zero) return;
            int h = Math.Max(4, s.Height - (int)(BarH * Math.Max(0, Math.Min(1, shown))));
            Native.SIZE q; int w = s.Width, x = 0;
            if (Native.DwmQueryThumbnailSourceSize(thumb, out q) == 0 && q.H > 0) { int fit = (int)((double)h * q.W / q.H); if (fit < w) { x = (w - fit) / 2; w = fit; } }
            Native.UpdateThumb(thumb, new Native.RECT { L = x, T = 0, R = x + w, B = h }, a, true);
        }

        void Paint(Graphics g)
        {
            g.Clear(Look.Surface); if (cur == null) return;
            Look.Quality(g); int w = f.ClientSize.Width, h = f.ClientSize.Height, y = h - BarH;
            if (shown < 0.6) return;
            using (var p = new Pen(Look.Hair)) g.DrawLine(p, 0, y, w, y);
            using (var b = new SolidBrush(Look.Tints[cur.S.Color])) g.FillEllipse(b, S(22), y + BarH / 2f - S(5), S(10), S(10));
            string t = cur.Lost ? L.T("déconnectée") : !cur.S.Enabled ? L.T("anti-AFK désactivé") : eng.Paused ? L.T("en pause") : L.T("prochaine action dans ") + Look.Clock(eng.Remaining(cur));
            Look.Text(g, cur.S.Name, fName, Look.Ink, new RectangleF(S(44), y + S(10), w * 0.3f, S(24)), StringAlignment.Near);
            Look.Text(g, t, fBtn, Look.Mute, new RectangleF(S(44), y + S(33), w * 0.34f, S(22)), StringAlignment.Near);
            btns.Clear(); float x = w - S(18);
            x = Add(x, y, "close", L.T("Fermer"), false); x = Add(x, y, "open", L.T("Ouvrir"), true);
            x = Add(x, y, "mode", Look.Modes[cur.S.Mode], false); x = Add(x, y, "mute", cur.S.Mute ? L.T("Remettre le son") : L.T("Couper le son"), false);
            if (eng.Items.Count > 1) { x = Add(x, y, "next", "›", false); Add(x, y, "prev", "‹", false); }
            foreach (var b in btns)
            {
                bool on = b.Id == hot;
                Look.Fill(g, b.R, S(8), b.Accent ? (on ? Look.Pressed : Look.Primary) : on ? Look.Hover : Look.Raised);
                Look.Text(g, b.Text, fBtn, b.Accent ? Look.OnPrimary : Look.Ink, b.R, StringAlignment.Center);
            }
        }

        float Add(float right, int y, string id, string text, bool accent)
        {
            float w = text.Length == 1 ? S(36) : S(30) + text.Length * S(7.2f);
            btns.Add(new Btn { Id = id, Text = text, Accent = accent, R = new RectangleF(right - w, y + (BarH - S(34)) / 2, w, S(34)) });
            return right - w - S(8);
        }

        string At(Point p) { if (shown > 0.9) foreach (var b in btns) if (b.R.Contains(p)) return b.Id; return ""; }

        void Key(Keys c)
        {
            if (c == Keys.Escape) Close(true);
            else if (c == Keys.Left || c == Keys.Up) Step(-1);
            else if (c == Keys.Right || c == Keys.Down) Step(1);
            else if (c == Keys.Enter) Do("open");
            else if (c == Keys.M) Do("mute");
        }

        void Do(string id)
        {
            if (cur == null || closing) return;
            switch (id)
            {
                case "close": Close(true); break;
                case "open": var i = cur; woke = false; Close(false); eng.Open(i); break;
                case "mute": eng.SetMute(cur, !cur.S.Mute); f.Invalidate(); break;
                case "mode": eng.SetMode(cur, (cur.S.Mode + 1) % 3); f.Invalidate(); break;
                case "prev": Step(-1); break;
                case "next": Step(1); break;
            }
        }

        void Step(int d)
        {
            int n = eng.Items.Count, at = eng.Items.IndexOf(cur);
            if (n < 2 || at < 0 || closing) return;
            Swap(eng.Items[(at + d + n) % n]);
        }

        void Swap(Instance i)
        {
            if (i == cur) return;
            int g = ++gen; bool bound = false;
            Anim.Run(f, 260, () => g == gen && f != null && !closing, t =>
            {
                if (t >= 0.5 && !bound) { bound = true; Unbind(); Bind(i); from = rest; f.Place(rest); f.Invalidate(); }
                double e = t < 0.5 ? 1 - t * 2 : t * 2 - 1; shown = 1;
                Show(f.ClientSize, (byte)(255 * Math.Max(0.02, Math.Min(1, e))));
            }, () => { if (!bound) { Unbind(); Bind(i); } Move(1, 1); f.Invalidate(); });
        }

        public void Close(bool smooth)
        {
            if (f == null || closing) return;
            closing = true; tick.Stop(); int g = ++gen;
            if (!smooth) { Kill(); return; }
            int dy = (int)(screen.Bottom - S(60) - (rest.Y + rest.Height / 2.0));
            from = new Rectangle(rest.X + rest.Width * 42 / 100, rest.Y + rest.Height * 42 / 100 + dy, rest.Width * 16 / 100, rest.Height * 16 / 100);
            Anim.Run(f, 230, () => g == gen && f != null, t => Move(1 - Anim.InCubic(t), 1 - t), Kill);
        }

        void Kill()
        {
            var a = f; var b = back; f = null; back = null;
            Unbind(); closing = false; hot = "";
            if (a != null) { a.Close(); a.Dispose(); }
            if (b != null) { b.Close(); b.Dispose(); }
            foreach (var x in new[] { fName, fBtn }) if (x != null) x.Dispose();
            fName = fBtn = null;
        }
    }

    // ------------------------------------------------------------------ bulle flottante

    class Orb
    {
        readonly Engine eng; readonly Action<Rectangle> click; readonly Action<Control> menu;
        Layer f; float k; int size; Point grab, start; bool drag, down, inside; string last = "";

        public Orb(Engine e, Action<Rectangle> onClick, Action<Control> onMenu) { eng = e; click = onClick; menu = onMenu; }

        public void Show(bool on)
        {
            if (!on) { if (f != null) { f.Close(); f.Dispose(); f = null; } return; }
            if (f != null) return;
            var wa = Screen.PrimaryScreen.WorkingArea; var p = new Point(eng.Cfg.OverlayX, eng.Cfg.OverlayY); bool ok = false;
            if (p.X != int.MinValue) foreach (var s in Screen.AllScreens) if (s.WorkingArea.Contains(p.X + 20, p.Y + 20)) ok = true;
            k = Native.ScaleAt(ok ? p : wa.Location); size = (int)(58 * k);
            if (!ok) p = new Point(wa.Right - size - (int)(22 * k), wa.Bottom - size - (int)(22 * k));
            f = new OrbForm { Bounds = new Rectangle(p, new Size(size, size)) };
            f.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { down = true; drag = false; grab = Cursor.Position; start = f.Location; } };
            f.MouseMove += (s, e) =>
            {
                if (!inside) { inside = true; Draw(true); }
                if (!down) return;
                var c = Cursor.Position; if (!drag && Math.Abs(c.X - grab.X) + Math.Abs(c.Y - grab.Y) < 6 * k) return;
                drag = true; f.Location = new Point(start.X + c.X - grab.X, start.Y + c.Y - grab.Y);
            };
            f.MouseLeave += delegate { inside = false; Draw(true); };
            f.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Right) { menu(f); return; }
                if (!down) return;
                down = false;
                if (drag) { eng.Cfg.OverlayX = f.Left; eng.Cfg.OverlayY = f.Top; eng.Cfg.Dirty = true; }
                else click(Bounds);
            };
            f.Show(); last = ""; Draw(true);
        }

        public Rectangle Bounds { get { return f == null ? Rectangle.Empty : f.Bounds; } }

        public void Draw(bool force)
        {
            if (f == null) return;
            Instance next = null; bool alarm = false;
            foreach (var i in eng.Items) { alarm |= i.Lost || i.Ringing || i.Fails >= 3; if (eng.Active(i) && (next == null || i.Deadline < next.Deadline)) next = i; }
            double left = next == null ? 0 : eng.Remaining(next);
            string label = next == null ? "" : left >= 60 ? ((int)Math.Ceiling(left / 60)) + "m" : (int)Math.Ceiling(left) + "s";
            string sig = label + eng.Paused + alarm + (next == null ? -1 : (int)(left / (next.S.Interval * 60) * 60));
            if (!force && sig == last) return;
            last = sig; using (var b = Art(next, label, alarm, left)) Push(b);
        }

        internal Bitmap Art(Instance next, string label, bool alarm, double left)
        {
            var b = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    float m = 4 * k; var r = new RectangleF(m, m, size - 2 * m, size - 2 * m);
                    using (var br = new SolidBrush(inside ? Look.Raised : Color.FromArgb(245, Look.Canvas))) g.FillEllipse(br, r);
                    using (var p = new Pen(Look.HairStrong, Math.Max(1, k))) g.DrawEllipse(p, r);
                    var q = r; q.Inflate(-3.5f * k, -3.5f * k);
                    using (var p = new Pen(Look.Hair, 3 * k)) g.DrawEllipse(p, q);
                    if (next != null) using (var p = new Pen(alarm ? Look.Alert : Theme.Tone, 3 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, q, -90, (float)Math.Max(1, 360 * left / (next.S.Interval * 60)));
                    if (next == null || eng.Paused) Look.Moon(g, new RectangleF(size * 0.33f, size * 0.33f, size * 0.34f, size * 0.34f), Look.Ink);
                    else
                        using (var ft = new Font("Segoe UI Semibold", 15 * k, GraphicsUnit.Pixel))
                            Look.Text(g, label, ft, Look.Ink, new RectangleF(0, 0, size, size), StringAlignment.Center);
                    if (alarm) using (var br = new SolidBrush(Look.Alert)) g.FillEllipse(br, size - 18 * k, 4 * k, 13 * k, 13 * k);
                }
            }
            return b;
        }

        void Push(Bitmap b)
        {
            IntPtr sdc = Native.GetDC(IntPtr.Zero), mdc = Native.CreateCompatibleDC(sdc), hb = b.GetHbitmap(Color.FromArgb(0)), old = Native.SelectObject(mdc, hb);
            var pd = new Native.POINT { X = f.Left, Y = f.Top }; var ps = new Native.POINT(); var sz = new Native.SIZE { W = size, H = size };
            var bl = new Native.BLEND { alpha = 255, format = 1 };
            Native.UpdateLayeredWindow(f.Handle, sdc, ref pd, ref sz, mdc, ref ps, 0, ref bl, 2);
            Native.SelectObject(mdc, old); Native.DeleteObject(hb); Native.DeleteDC(mdc); Native.ReleaseDC(IntPtr.Zero, sdc);
        }

        class OrbForm : Layer
        {
            public OrbForm() : base(true) { }
            protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80000; return p; } }
        }
    }

    // ------------------------------------------------------------------ notifications

    class Toast
    {
        static readonly List<Toast> open = new List<Toast>();
        readonly Layer f; readonly List<Btn> btns = new List<Btn>(); readonly float k; readonly Action<string> act; readonly Font a, b; readonly Color tint;
        string hot = ""; int gen; Rectangle rest; readonly string title, text; public readonly int Key;

        float S(float v) { return v * k; }

        public static void Show(int key, string title, string text, Color tint, int seconds, string[] ids, string[] labels, Action<string> act)
        {
            foreach (var t in open.ToArray()) if (t.Key == key) t.Close();
            new Toast(key, title, text, tint, seconds, ids, labels, act);
        }

        public static void Clear(int key) { foreach (var t in open.ToArray()) if (t.Key == key) t.Close(); }

        Toast(int key, string title, string text, Color tint, int seconds, string[] ids, string[] labels, Action<string> act)
        {
            Key = key; this.title = title; this.text = text; this.tint = tint; this.act = act;
            var wa = Screen.PrimaryScreen.WorkingArea; k = Native.ScaleAt(new Point(wa.Right - 10, wa.Bottom - 10));
            a = new Font("Segoe UI Semibold", S(15), GraphicsUnit.Pixel); b = new Font("Segoe UI", S(13), GraphicsUnit.Pixel);
            int w = (int)S(380), tall = text.Length > 100 ? 18 : 0, h = (int)S((ids.Length > 0 ? 148 : 96) + tall);
            int y = wa.Bottom - (int)S(18); foreach (var t in open) y = Math.Min(y, t.rest.Top - (int)S(10));
            rest = new Rectangle(wa.Right - w - (int)S(18), y - h, w, h);
            float x = S(36);
            for (int i = 0; i < ids.Length; i++) { float bw = S(30) + labels[i].Length * S(7.4f); btns.Add(new Btn { Id = ids[i], Text = labels[i], Accent = i == 0, R = new RectangleF(x, h - S(52), bw, S(34)) }); x += bw + S(8); }
            f = new Layer(true); Native.RoundCorners(f.Handle); open.Add(this);
            f.Paint += (s, e) => Paint(e.Graphics);
            f.MouseMove += (s, e) => { string n = ""; foreach (var q in btns) if (q.R.Contains(e.Location)) n = q.Id; if (n != hot) { hot = n; f.Cursor = n == "" ? Cursors.Default : Cursors.Hand; f.Invalidate(); } };
            f.MouseUp += (s, e) => { if (hot != "") { string id = hot; Close(); act(id); } else if (btns.Count == 0) Close(); };
            f.Place(new Rectangle(rest.X + rest.Width, rest.Y, rest.Width, rest.Height)); f.Show();
            int g = ++gen;
            Anim.Run(f, 360, () => g == gen && !f.IsDisposed, t => f.Place(new Rectangle((int)(rest.X + (rest.Width + S(30)) * (1 - Anim.OutBack(t))), rest.Y, rest.Width, rest.Height)), null);
            if (seconds > 0) { var tm = new System.Windows.Forms.Timer { Interval = seconds * 1000 }; tm.Tick += delegate { tm.Stop(); tm.Dispose(); Close(); }; tm.Start(); }
        }

        void Paint(Graphics g)
        {
            Look.Quality(g);
            g.Clear(Look.Surface);
            using (var br = new SolidBrush(tint)) g.FillEllipse(br, S(20), S(25), S(8), S(8));
            Look.Text(g, title, a, Look.Ink, new RectangleF(S(36), S(16), rest.Width - S(54), S(26)), StringAlignment.Near);
            using (var br = new SolidBrush(Look.Mute)) g.DrawString(text, b, br, new RectangleF(S(36), S(42), rest.Width - S(54), S(60)));
            foreach (var q in btns)
            {
                bool on = q.Id == hot;
                Look.Fill(g, q.R, S(8), q.Accent ? (on ? Look.Pressed : Look.Primary) : on ? Look.Hover : Look.Raised);
                Look.Text(g, q.Text, b, q.Accent ? Look.OnPrimary : Look.Ink, q.R, StringAlignment.Center);
            }
        }

        void Close()
        {
            if (!open.Remove(this)) return;
            int g = ++gen;
            Anim.Run(f, 200, () => g == gen && !f.IsDisposed, t => f.Place(new Rectangle((int)(rest.X + (rest.Width + S(30)) * Anim.InCubic(t)), rest.Y, rest.Width, rest.Height)), () => { f.Close(); f.Dispose(); a.Dispose(); b.Dispose(); });
        }
    }
}
