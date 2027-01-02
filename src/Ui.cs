using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace RobloxHub
{
    public class MoonView : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            double n = Math.Min(ActualWidth, ActualHeight); if (n <= 0) return;
            var full = new EllipseGeometry(new Rect(n * 0.08, n * 0.08, n * 0.84, n * 0.84));
            var cut = new EllipseGeometry(new Rect(n * 0.36, n * -0.04, n * 0.78, n * 0.78));
            dc.DrawGeometry(TryFindResource("Ink") as Brush, null, new CombinedGeometry(GeometryCombineMode.Exclude, full, cut));
            var s = TryFindResource("On") as Brush;
            dc.DrawEllipse(s, null, new Point(n * 0.70, n * 0.30), n * 0.045, n * 0.045); dc.DrawEllipse(s, null, new Point(n * 0.84, n * 0.50), n * 0.03, n * 0.03);
        }
    }

    public class Ring : FrameworkElement
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(Ring), new FrameworkPropertyMetadata(0.0, (d, e) =>
            ((Ring)d).BeginAnimation(ShownProperty, new DoubleAnimation((double)e.NewValue, TimeSpan.FromMilliseconds(Math.Abs((double)e.NewValue - (double)e.OldValue) > 0.05 ? 700 : 450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } })));
        public static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(Ring), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register("Stroke", typeof(Brush), typeof(Ring), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Value { get { return (double)GetValue(ValueProperty); } set { SetValue(ValueProperty, value); } }
        public double Shown { get { return (double)GetValue(ShownProperty); } set { SetValue(ShownProperty, value); } }
        public Brush Stroke { get { return (Brush)GetValue(StrokeProperty); } set { SetValue(StrokeProperty, value); } }

        protected override void OnRender(DrawingContext dc)
        {
            double r = Math.Min(ActualWidth, ActualHeight) / 2 - 4; if (r <= 0) return;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            dc.DrawEllipse(null, new Pen(TryFindResource("Hover") as Brush, 4), c, r, r);
            double v = Math.Max(0, Math.Min(0.9999, Shown)); if (v < 0.003) return;
            double a = v * 2 * Math.PI;
            var g = new StreamGeometry();
            using (var x = g.Open()) { x.BeginFigure(new Point(c.X, c.Y - r), false, false); x.ArcTo(new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a)), new Size(r, r), 0, v > 0.5, SweepDirection.Clockwise, true, false); }
            dc.DrawGeometry(null, new Pen(Stroke, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }
    }

    // Miniature DWM en direct : composée par le GPU, ne coûte rien au processeur.
    public class ThumbView : FrameworkElement
    {
        public static readonly DependencyProperty SourceProperty = DependencyProperty.Register("Source", typeof(long), typeof(ThumbView), new PropertyMetadata(0L, (d, e) => ((ThumbView)d).Rebind()));
        public long Source { get { return (long)GetValue(SourceProperty); } set { SetValue(SourceProperty, value); } }
        // Blind : un panneau de la fenêtre passe devant, aucune miniature ne doit se dessiner.
        public static bool Blind;
        IntPtr thumb; Native.RECT last; bool shown; DateTime until;

        public ThumbView()
        {
            Loaded += delegate { Rebind(); Follow(900); };
            Unloaded += delegate { CompositionTarget.Rendering -= Frame; Release(); };
            LayoutUpdated += delegate { Place(); };
            IsVisibleChanged += delegate { Place(); Follow(400); };
        }

        protected override void OnRender(DrawingContext dc) { dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); }

        public void Follow(int ms) { until = DateTime.UtcNow.AddMilliseconds(ms); CompositionTarget.Rendering -= Frame; CompositionTarget.Rendering += Frame; }
        void Frame(object s, EventArgs e) { Place(); if (DateTime.UtcNow > until) CompositionTarget.Rendering -= Frame; }

        void Release() { if (thumb != IntPtr.Zero) Native.DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; shown = false; }

        void Rebind()
        {
            Release(); if (!IsLoaded || Source == 0) return;
            var w = Window.GetWindow(this); if (w == null) return;
            if (Native.DwmRegisterThumbnail(new WindowInteropHelper(w).Handle, (IntPtr)Source, out thumb) != 0) thumb = IntPtr.Zero;
            last = new Native.RECT(); Place();
        }

        void Place()
        {
            if (thumb == IntPtr.Zero) return;
            var w = Window.GetWindow(this); var src = PresentationSource.FromVisual(this);
            if (w == null || src == null || Blind || !IsVisible || w.WindowState == WindowState.Minimized || RenderSize.Width < 4) { Hide(); return; }
            Rect r;
            try { r = TransformToAncestor((Visual)src.RootVisual).TransformBounds(new Rect(RenderSize)); } catch (InvalidOperationException) { Hide(); return; }
            Native.SIZE q; if (Native.DwmQueryThumbnailSourceSize(thumb, out q) != 0 || q.W < 1 || q.H < 1) { Hide(); return; }
            double ratio = Math.Min(r.Width / q.W, r.Height / q.H), tw = q.W * ratio, th = q.H * ratio;
            var full = new Rect(r.X + (r.Width - tw) / 2, r.Y + (r.Height - th) / 2, tw, th); var clip = full;
            for (DependencyObject o = this; o != null; o = VisualTreeHelper.GetParent(o))
            {
                var sv = o as ScrollContentPresenter; if (sv == null) continue;
                clip.Intersect(sv.TransformToAncestor((Visual)src.RootVisual).TransformBounds(new Rect(sv.RenderSize)));
            }
            if (clip.IsEmpty || clip.Width < 2 || clip.Height < 2) { Hide(); return; }
            double d = src.CompositionTarget.TransformToDevice.M11;
            var dst = new Native.RECT { L = (int)Math.Round(clip.X * d), T = (int)Math.Round(clip.Y * d), R = (int)Math.Round(clip.Right * d), B = (int)Math.Round(clip.Bottom * d) };
            if (shown && dst.L == last.L && dst.T == last.T && dst.R == last.R && dst.B == last.B) return;
            var part = new Native.RECT { L = (int)((clip.X - full.X) / ratio), T = (int)((clip.Y - full.Y) / ratio), R = (int)((clip.Right - full.X) / ratio), B = (int)((clip.Bottom - full.Y) / ratio) };
            var p = new Native.THUMB { flags = 1 | 2 | 4 | 8 | 16, dst = dst, src = part, opacity = 255, visible = true, clientOnly = true };
            Native.DwmUpdateThumbnailProperties(thumb, ref p); last = dst; shown = true;
        }

        void Hide()
        {
            if (!shown) return;
            var p = new Native.THUMB { flags = 8, visible = false };
            Native.DwmUpdateThumbnailProperties(thumb, ref p); shown = false;
        }
    }

    public class CardVm : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        readonly Dictionary<string, object> v = new Dictionary<string, object>();
        readonly Dictionary<string, DateTime> held = new Dictionary<string, DateTime>();
        readonly Action<object[]> send;
        public readonly int Id;
        static readonly Brush[] Tints = Make();

        static Brush[] Make()
        {
            var r = new Brush[Look.Tints.Length];
            for (int i = 0; i < r.Length; i++) { var c = Look.Tints[i]; r[i] = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)); r[i].Freeze(); }
            return r;
        }

        public CardVm(int id, Action<object[]> s) { Id = id; send = s; }

        T Get<T>(string k, T d) { object o; return v.TryGetValue(k, out o) ? (T)o : d; }
        bool Put(string k, object o)
        {
            object old; if (v.TryGetValue(k, out old) && Equals(old, o)) return false;
            v[k] = o; if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(k)); return true;
        }
        // Une valeur que l'utilisateur vient de changer n'est pas écrasée par l'état du moteur pendant 1,2 s.
        void Edit(string k, object o, string cmd, object arg) { if (Put(k, o)) { held[k] = DateTime.UtcNow.AddMilliseconds(1200); send(new[] { "set", Id, cmd, arg }); Derive(); } }
        void Sync(string k, object o) { DateTime t; if (held.TryGetValue(k, out t) && DateTime.UtcNow < t) return; Put(k, o); }

        public long Handle { get { return Get("Handle", 0L); } }
        public string Group { get { return "mode" + Id; } }
        public string Name { get { return Get("Name", ""); } set { if (string.IsNullOrWhiteSpace(value)) send(new object[] { "set", Id, "name", "" }); else Edit("Name", Cfg.Clean(value, 24), "name", Cfg.Clean(value, 24)); } }
        public int Shade { get { return Get("Shade", 0); } }
        public Brush Tint { get { return Get("Tint", Tints[0]); } }
        public bool Enabled { get { return Get("Enabled", true); } set { Edit("Enabled", value, "on", value ? 1 : 0); } }
        public double Interval { get { return Get("Interval", 19.0); } set { double m = Duration.Snap(value, Cfg.MinInterval, Cfg.MaxInterval); Edit("Interval", m, "min", Duration.Wire(m)); } }
        public string IntervalText { get { return Get("IntervalText", ""); } set { if (value.Trim() == IntervalText) return; var m = Duration.Parse(value, false); if (m.HasValue) Interval = m.Value; } }
        // Les curseurs ont leur propre valeur : une durée tapée hors de leur course ne doit pas être ramenée à leur bord.
        public double Slide { get { return Get("Slide", 19.0); } set { if (value != Slide) Interval = Math.Round(value); } }
        public bool Warn { get { return Get("Warn", false); } }
        public string Clock { get { return Get("Clock", ""); } }
        public double Progress { get { return Get("Progress", 0.0); } }
        public string Status { get { return Get("Status", ""); } }
        // Voyant à côté du statut : vert protégée, jaune à surveiller, rouge en échec, gris inactive.
        public Brush Light { get { return Get<Brush>("Light", Brushes.Gray); } }
        public string ThumbNote { get { return Get("ThumbNote", ""); } }
        // Le compte à qui est cette fenêtre. null : inconnu, ou une fenêtre ajoutée à la main.
        public AccVm Acc { get; private set; } bool mine;
        public bool Picked { get { return Acc != null ? Acc.Picked : mine; } set { if (Acc != null) Acc.Picked = value; else if (mine != value) { mine = value; Mirror(); Ui.Count(); } } }
        bool told; public void Mirror() { bool p = Picked; if (p == told) return; told = p; if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Picked")); }
        // Compte repéré dans cette fenêtre mais absent de la liste : on propose de l'ajouter.
        public string Owner = ""; public bool CanAdopt { get { return Get("CanAdopt", false); } }
        public string Letter { get { return Get("Letter", ""); } }
        public Brush Face { get { return Get<Brush>("Face", Brushes.Transparent); } }
        public Brush Picture { get { return Get<Brush>("Picture", Brushes.Transparent); } }
        // Le jeu et depuis quand, ou ce qui ne va pas.
        public string Line { get { return Get("Line", ""); } }
        public string ClockTip { get { return Get("ClockTip", ""); } }
        // Secondes avant le rappel, -1 s'il n'y en a pas.
        public double Left { get { return Get("RemindLeft", -1.0); } }
        string pictured = "";
        public bool Mute { get { return Get("Mute", false); } set { Edit("Mute", value, "mute", value ? 1 : 0); } }
        public string MuteText { get { return Get("MuteText", L.T("Son")); } }
        public bool Manual { get { return Get("Manual", false); } }
        public bool M0 { get { return Get("M0", true); } set { if (value) Mode(0); } }
        public bool M1 { get { return Get("M1", false); } set { if (value) Mode(1); } }
        public bool M2 { get { return Get("M2", false); } set { if (value) Mode(2); } }
        public double Remind { get { return Get("Remind", 60.0); } set { double m = Math.Max(1, Math.Min(Cfg.MaxRemind, Math.Ceiling(value))); Edit("Remind", m, "remind", (int)m); } }
        public string RemindText { get { return Get("RemindText", ""); } set { if (value.Trim() == RemindText) return; var m = Duration.Parse(value, true); if (m.HasValue) Remind = m.Value; } }
        public double RemindSlide { get { return Get("RemindSlide", 60.0); } set { if (value != RemindSlide) Remind = Math.Round(value); } }
        public bool RemindOff { get { return Get("RemindOff", true); } }
        public bool RemindOn { get { return Get("RemindOn", false); } }
        public string RemindLabel { get { return Get("RemindLabel", ""); } }
        public string RemindButton { get { return Get("RemindButton", L.T("Rappel")); } }
        public double LastOk = -1; DateTime tried;

        void Mode(int m)
        {
            if (Get("M" + m, false)) return;
            held["M0"] = held["M1"] = held["M2"] = DateTime.UtcNow.AddMilliseconds(1200);
            Put("M0", m == 0); Put("M1", m == 1); Put("M2", m == 2);
            send(new object[] { "set", Id, "mode", m });
        }

        public void NextColor() { int c = (Shade + 1) % Tints.Length; Edit("Shade", c, "color", c); Put("Tint", Tints[c]); }

        void Derive()
        {
            Put("IntervalText", Duration.Text(Interval)); Put("Slide", Math.Min(Cfg.MaxSlide, Interval)); Put("Warn", Interval > 19.5); Put("MuteText", Mute ? L.T("Muet") : L.T("Son"));
            Put("RemindText", Duration.Text(Remind)); Put("RemindSlide", Math.Max(5, Math.Min(240, Remind)));
            double left = Get("RemindLeft", -1.0);
            Put("RemindOn", left >= 0); Put("RemindOff", left < 0); Put("RemindLabel", left < 0 ? L.T("Rappel dans") : left < 1 ? L.T("C'est l'heure !") : L.T("Rappel : ") + Look.Clock(left));
            Put("RemindButton", left >= 0 ? L.T("Annuler") : L.T("Lancer"));
        }

        static bool B0(string[] q) { return q[20] == "1"; }
        public void Update(string[] q, bool paused, AccVm acc)
        {
            Acc = acc; Owner = q.Length > 22 ? q[22] : ""; Put("CanAdopt", acc == null && Owner != "" && !B0(q));
            Func<int, double> D = i => double.Parse(q[i], CultureInfo.InvariantCulture);
            Func<int, bool> B = i => q[i] == "1";
            Put("Handle", long.Parse(q[2])); Sync("Name", q[3]); Sync("Shade", (int)D(4)); Put("Tint", Tints[Shade]);
            Sync("Enabled", B(5)); Sync("Interval", D(6)); double left = D(7);
            Sync("M0", D(8) == 0); Sync("M1", D(8) == 1); Sync("M2", D(8) == 2); Sync("Mute", B(9));
            Put("RemindLeft", D(10)); Sync("Remind", D(11));
            LastOk = D(14); bool active = Enabled && !paused && !B(18);
            Put("Clock", active ? Look.Clock(left) : "—"); Put("Progress", active ? Math.Min(1, left / (Interval * 60)) : 0.0);
            string st = B(18) ? L.T("Déconnectée par Roblox") : B(19) ? L.T("Rappel en cours") : D(15) > 0 ? L.T("Roblox ne répond pas, nouvel essai…") : paused ? L.T("En pause") : !Enabled ? L.T("Anti-AFK désactivé")
                : B(13) ? L.T("Tu es dessus") : B(12) ? L.T("En veille (réduite)") : L.T("Protégée en arrière-plan");
            if (D(16) > 0) st += " · " + q[16] + (D(16) > 1 ? L.T(" actions") : L.T(" action"));
            var c = Theme.P; Put("Light", Ui.Paint(B(18) || D(15) > 0 ? c.Alert : B(19) ? c.Warn : active ? c.On : c.Mute));
            Put("Status", st); Put("Manual", B(20)); Derive();
            Put("ThumbNote", B(12) ? L.T("En veille") : L.T("Image indisponible")); Put("ClockTip", active ? L.T("Prochaine touche anti-AFK dans ") + Look.Clock(left) : st); Put("Letter", Name == "" ? "" : Name.Substring(0, 1).ToUpperInvariant()); Put("Face", acc == null ? Brushes.Transparent : acc.Face);
            bool fine = active && D(15) == 0 && !B(19); string game = acc == null ? "" : acc.Game; Put("Line", !fine || game == "" ? st : game + (acc.Playing < 60 ? "" : " · " + Duration.Text(Math.Floor(acc.Playing / 60.0))));
            string u = acc == null ? "" : acc.Universe; if (u != pictured) { pictured = u; v.Remove("Picture"); } if (u != "" && !v.ContainsKey("Picture") && (DateTime.UtcNow - tried).TotalSeconds > 5) { tried = DateTime.UtcNow; var b = Ui.Picture(Roblox.PicturePath(u), 500); if (b != null) Put("Picture", b); }
            Mirror();
        }
    }

    public class ProfileVm { public string Name { get; set; } public string Detail { get; set; } }

    // Une ligne de la page Comptes.
    public class AccVm : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        readonly Dictionary<string, object> v = new Dictionary<string, object>();
        public readonly string Id; int faceVersion = -1;
        public AccVm(string id) { Id = id; Game = Universe = ""; Playing = -1; PropertyChanged += delegate { }; }
        T Get<T>(string k, T d) { object o; return v.TryGetValue(k, out o) ? (T)o : d; }
        bool Put(string k, object o) { object old; if (v.TryGetValue(k, out old) && Equals(old, o)) return false; v[k] = o; if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(k)); return true; }

        public string Name { get { return Get("Name", ""); } }
        public string Display { get { return Get("Display", ""); } }
        public string Group { get { return Get("Group", ""); } }
        public string Note { get { return Get("Note", ""); } }
        public bool HasNote { get { return Note != ""; } }
        public string Letter { get { return Name == "" ? "" : Name.Substring(0, 1).ToUpperInvariant(); } }
        public string Status { get { return Get("Status", ""); } }
        public Brush Light { get { return Get<Brush>("Light", Brushes.Gray); } }
        public Brush Face { get { return Get<Brush>("Face", Brushes.Transparent); } }
        public string Action { get { return Get("Action", L.T("Lancer")); } }
        // Triangle pour lancer, croix pour annuler, flèches pour se reconnecter.
        public string Glyph { get { return !Free ? "\uE711" : Expired ? "\uE72C" : "\uF5B0"; } }
        // Sous le nom, seulement s'il y a quelque chose à dire.
        public string Short { get { return Get("Short", ""); } }
        public bool HasShort { get { return Short != ""; } }
        public string Tip { get { return Get("Tip", ""); } }
        // Réglages de ce compte, même fermé. Fps : 0 comme Réglages, -1 sans limite.
        public bool On { get; private set; } public double Every { get; private set; } public int Mode { get; private set; } public bool Mute { get; private set; } public int Remind { get; private set; } public int Fps { get; private set; }
        // Le jeu où il est, et depuis combien de secondes (-1 : inconnu).
        public string Game { get; private set; } public string Universe { get; private set; } public long Playing { get; private set; }
        // Heures depuis la dernière vérification de sa connexion, -1 si inconnue.
        public int Hours { get; private set; }
        public bool Free { get { return Get("Free", true); } }
        public bool Live { get { return Get("Live", false); } }
        public bool Expired { get { return Get("Expired", false); } }
        // Vrai si son Roblox tourne encore avec une ancienne limite de FPS.
        public bool Stale { get; private set; }
        // Order : place dans la liste. Held : ligne en train d'être déplacée.
        public int Order { get { return Get("Order", 0); } }
        public bool Held { get { return Get("Held", false); } set { Put("Held", value); } }
        public void Put(int order, string group) { Put("Order", order); Put("Group", group); }
        public bool Picked { get { return Get("Picked", false); } set { if (Put("Picked", value)) Ui.Count(); } }

        // Vrai si la ligne change de groupe : la liste doit être regroupée.
        public bool Update(string[] q, int faces, int order, bool still)
        {
            if (Put("Name", q[2])) Put("Letter", Letter); Put("Display", q[3] == q[2] ? "" : q[3]); if (Put("Note", q[5])) Put("HasNote", q[5] != "");
            var c = Theme.P; Put("Status", q[6]); Put("Light", Ui.Paint(q[7] == "on" ? c.On : q[7] == "warn" ? c.Warn : q[7] == "alert" ? c.Alert : c.Mute));
            Stale = q.Length > 11 && q[11] == "1"; bool live = q[8] == "1", busy = q[9] == "1", expired = q[10] == "1", hop = Put("Live", live); Put("Expired", expired); Put("Free", !busy); Put("Action", busy ? L.T("Annuler") : live ? L.T("Voir") : expired ? L.T("Reconnecter") : L.T("Lancer")); PropertyChanged(this, new PropertyChangedEventArgs("Glyph"));
            Put("Short", live ? "" : busy || expired || q[7] == "alert" ? q[6] : ""); Put("HasShort", Short != ""); Put("Tip", Name + (Display != "" ? " (" + Display + ")" : "") + (Note != "" ? "\n" + Note : "") + "\n" + q[6]);
            if (q.Length > 21) { Fps = int.Parse(q[12]); On = q[13] == "1"; Every = Duration.Unwire(q[14], 19); Mode = int.Parse(q[15]); Mute = q[16] == "1"; Remind = int.Parse(q[17]); Game = q[19]; Playing = long.Parse(q[20]); Universe = q[21]; } Hours = q.Length > 22 ? int.Parse(q[22]) : -1;
            if (faces != faceVersion) { faceVersion = faces; if (!v.ContainsKey("Face")) Load(); }
            if (still) return hop; // un déplacement est en cours : on ne touche pas à l'ordre affiché
            bool moved = Put("Order", order); return Put("Group", q[4] == "" ? L.T("Sans groupe") : q[4]) || moved || hop;
        }

        void Load() { var b = Ui.Picture(Roblox.FacePath(Id), 80); if (b != null) Put("Face", b); }
    }

    public class Vm : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        readonly Dictionary<string, object> v = new Dictionary<string, object>();
        protected T Get<T>(string k, T d) { object o; return v.TryGetValue(k, out o) ? (T)o : d; }
        protected bool Has(string k) { return v.ContainsKey(k); }
        protected bool Put(string k, object o) { object old; if (v.TryGetValue(k, out old) && Equals(old, o)) return false; v[k] = o; Raise(k); return true; }
        // Keep : garde sans prévenir, pour une valeur calculée à la première lecture.
        protected void Keep(string k, object o) { v[k] = o; }
        protected void Raise(string k) { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(k)); }
    }

    // Un ami de l'onglet Amis.
    public class PalVm : Vm
    {
        public readonly string Id; public PalVm(string id) { Id = id; }
        public string Name { get { return Get("Name", ""); } }
        public string Display { get { return Get("Display", ""); } }
        public string Letter { get { return Name == "" ? "" : Name.Substring(0, 1).ToUpperInvariant(); } }
        public string Sub { get { return Get("Sub", ""); } }
        public string Tip { get { return Get("Tip", ""); } }
        public Brush Dot { get { return Get<Brush>("Dot", Brushes.Gray); } }
        public bool CanJoin { get { return Get("CanJoin", false); } }
        public bool Star { get { return Get("Star", false); } }
        public string StarText { get { return Star ? "★" : "☆"; } }
        public bool Bell { get { return Get("Bell", false); } }
        // Les seuls jeux pour lesquels la cloche sonne. Vide : tous.
        public readonly Dictionary<string, string> Only = new Dictionary<string, string>(); public string Universe = ""; string only = "";
        public string BellTip { get { return Bell ? Only.Count > 0 ? L.T("Tu es prévenu pour : ") + string.Join(", ", Only.Values) + L.T(". Clique pour changer.") : L.T("Tu es prévenu quand il entre en jeu. Clique pour choisir les jeux ou arrêter.") : L.T("Me prévenir quand il entre en jeu"); } }
        // 2 en jeu, 1 connecté, 0 hors ligne.
        public int State { get { return Get("State", 0); } }
        public int Rank { get { return Get("Rank", 3); } }
        public string Section { get { return Get("Section", ""); } }
        // L'image n'est lue que si l'ami est affiché.
        public Brush Face { get { if (!Has("Face")) { var b = Ui.Picture(Roblox.FacePath(Id), 170); if (b != null) Keep("Face", b); } return Get<Brush>("Face", Brushes.Transparent); } }

        // Vrai si la carte change de place.
        public bool Update(string[] q)
        {
            int s = int.Parse(q[4]); bool star = q[7] == "1", join = q[5] == "1"; bool m = Put("Name", q[2]); if (m) Raise("Letter"); Put("Display", q[3]);
            Put("Sub", s == 2 ? q[6] != "" ? q[6] : L.T("En jeu") : s == 1 ? L.T("En ligne") : L.T("Hors ligne")); Put("CanJoin", join); if (Put("Star", star)) Raise("StarText"); if (q.Length > 10) { Universe = q[9]; if (q[10] != only) { only = q[10]; Only.Clear(); foreach (string g in only.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) { int at = g.IndexOf('|'); if (at > 0) Only[g.Substring(0, at)] = g.Substring(at + 1); } Raise("BellTip"); } } if (Put("Bell", q[8] == "1")) Raise("BellTip");
            Put("Tip", (q[3] != "" && q[3] != q[2] ? q[3] + " (" + q[2] + ")" : q[2]) + "\n" + Sub + (s == 2 && !join ? L.T("\nCache sa partie : impossible de le rejoindre") : "") + L.T("\nClique pour voir ses serveurs privés"));
            Put("Dot", s == 2 ? Ui.Paint(Theme.P.On) : s == 1 ? Ui.Paint(System.Drawing.Color.FromArgb(58, 150, 255)) : Ui.Paint(Theme.P.Mute)); if (!Has("Face")) Raise("Face");
            m |= Put("State", s) | Put("Rank", star ? 0 : 3 - s); return Put("Section", star ? L.T("Favoris") : s == 2 ? L.T("En jeu") : s == 1 ? L.T("En ligne") : L.T("Hors ligne")) || m;
        }
    }

    // Une carte de l'onglet Jeux.
    public class GameVm : Vm
    {
        public readonly string Target; int version = -1; public string Universe = "", Group = "";
        public GameVm(string t) { Target = t; }
        public string Title { get { return Get("Title", ""); } }
        public string Letter { get { return Title == "" ? "" : Title.Substring(0, 1).ToUpperInvariant(); } }
        public Brush Picture { get { return Get<Brush>("Picture", Brushes.Transparent); } }
        public bool Star { get { return Get("Star", false); } }
        public string StarText { get { return Star ? "★" : "☆"; } }
        // Favoris d'abord, puis les groupes par ordre alphabétique, puis le reste.
        public int Rank { get { return Get("Rank", 2); } }
        public string Section { get { return Get("Section", ""); } }
        public int Order { get { return Get("Order", 0); } }

        // Mis à jour par ses créateurs depuis moins d'un jour. Vide sinon.
        public string New { get { return Get("New", ""); } }
        public bool HasNew { get { return New != ""; } }

        // Vrai si la carte change de place.
        public bool Update(string[] q, int faces, int order)
        {
            int m = q.Length > 11 ? int.Parse(q[11]) : -1; if (Put("New", m < 0 ? "" : L.T("Mis à jour ") + L.Ago(m < 60 ? Math.Max(1, m) + " min" : m / 60 + " h"))) Put("HasNew", New != "");
            Universe = q[6]; Group = q[10]; if (Put("Title", q[7])) Put("Letter", Letter); if (Put("Star", q[3] == "1")) Put("StarText", StarText);
            if (faces != version) { version = faces; if (!Has("Picture")) { var b = Ui.Picture(Roblox.PicturePath(Universe), 500); if (b != null) Put("Picture", b); } }
            bool moved = Put("Order", order) | Put("Rank", Star ? 0 : Group != "" ? 1 : 2); return Put("Section", Star ? L.T("Favoris") : Group != "" ? Group : L.T("Autres jeux")) || moved;
        }
    }

    // Un résultat de recherche.
    public class FoundVm : Vm
    {
        public readonly string Universe, Place; public string Name { get; private set; } public string Players { get; private set; }
        public FoundVm(string[] q) { Universe = q[1]; Place = q[2]; Name = q[3]; long n; long.TryParse(q[4], out n); Players = n < 1 ? "" : n.ToString("N0", L.Culture) + (n > 1 ? L.T(" joueurs") : L.T(" joueur")); }
        public Brush Icon { get { return Get<Brush>("Icon", Brushes.Transparent); } }
        public bool CanAdd { get { return Get("CanAdd", true); } }
        public string AddText { get { return CanAdd ? L.T("Ajouter") : L.T("Ajouté"); } }
        public void Look(bool here) { if (Put("CanAdd", !here)) Put("AddText", AddText); if (!Has("Icon")) { var b = Ui.Picture(Roblox.IconPath(Universe), 88); if (b != null) Put("Icon", b); } }
    }

    public class ServerVm : Vm
    {
        public readonly string Key, Universe; public readonly bool Star, Mine, Link; public string Name { get; private set; } public string Count { get; private set; } readonly string sub;
        public string Sub { get { return Get("Sub", sub); } }
        public string StarText { get { return Star ? "★" : "☆"; } }
        public ServerVm(string[] q) { Key = q[1]; Name = q[2]; sub = q[3]; Star = q[4] == "1"; Mine = q[5] == "1"; Link = q[6] == "1"; Count = q[7]; Universe = q[8]; Pinned = q.Length > 9 && q[9] == "1"; }
        // Épinglé au-dessus des jeux récents, pour ce compte.
        public readonly bool Pinned; public string PinText { get { return Pinned ? "\uE840" : "\uE718"; } } public Brush PinInk { get { return Ui.Paint(Pinned ? Theme.P.Warn : Theme.P.Mute); } } public string PinTip { get { return Pinned ? L.T("Détacher des serveurs épinglés") : L.T("Épingler au-dessus des jeux récents, pour ce compte"); } }
        // Remplace un instant la deuxième ligne, pour confirmer une action.
        public void Say(string s) { Put("Sub", s); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; t.Tick += delegate { t.Stop(); Put("Sub", sub); }; t.Start(); }
    }

    static partial class Ui
    {
        static Window win; static IpcClient ipc; static Canvas sky;
        static readonly ObservableCollection<CardVm> cards = new ObservableCollection<CardVm>();
        static readonly List<string[]> batch = new List<string[]>();
        static readonly List<Storyboard> loops = new List<Storyboard>();
        static bool syncing, paused, effects = true; static string profSig = ""; static DateTime sleepHeld, themeHeld; static bool handed;
        static readonly string[] flags = { "reset", "smart", "solo", "awake", "overlay", "hotkeys", "remindopen", "remindsound", "alertlost", "trim", "effects" };
        static readonly int[] pages = { 1, 2, 3, 4, 5, 6 };

        static T F<T>(string n) where T : class { return win.FindName(n) as T; }
        static void Send(params object[] a) { ipc.Send(a); }

        public static void Run()
        {
            Recovery.Guard(false, 0); var cfg = Cfg.Load(); L.Set(cfg.Lang);
            ipc = IpcClient.Connect(4000);
            if (ipc == null) { MessageBox.Show(L.T("L'app principale ne répond pas. Relance Roblox Hub Manager."), "Roblox Hub Manager"); return; }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.DispatcherUnhandledException += (o, e) => { e.Handled = Recovery.Minor(L.T("erreur dans la fenêtre"), e.Exception); };
            LookRead(cfg.Look); Theme.Set(cfg.Theme); Dress(); Sizes();
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ui.xaml")) win = (Window)Sheet(s);
            // Les infobulles s'ouvrent hors de la fenêtre et n'en voient pas les styles.
            app.Resources[typeof(ToolTip)] = win.Resources[typeof(ToolTip)];
            Setup(); Smooth.Init(); Backdrops(); LookSetup(); KeysSetup();
            ipc.Listen(l => win.Dispatcher.BeginInvoke((Action)(() => Line(l))), () => win.Dispatcher.BeginInvoke((Action)(() => win.Close())));
            // Rouverte après un changement de langue : l'utilisateur était dans Réglages.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "reglages") >= 0) win.Loaded += delegate { F<RadioButton>("Nav1").IsChecked = true; };
            app.Run(win);
            ipc.Close();
        }

        static void Setup()
        {
            win.SourceInitialized += delegate { var h = new WindowInteropHelper(win).Handle; Native.RoundCorners(h); int one = 1; try { Native.DwmSetWindowAttribute(h, 20, ref one, 4); } catch (EntryPointNotFoundException) { } };
            win.Loaded += delegate { Sky(); Fade(F<FrameworkElement>("Page4")); };
            win.Activated += delegate { Loops(true); }; win.Deactivated += delegate { Loops(false); };
            win.StateChanged += delegate { F<FrameworkElement>("Sky").Margin = new Thickness(0); ((FrameworkElement)win.Content).Margin = new Thickness(win.WindowState == WindowState.Maximized ? 7 : 0); Follow(500); };
            win.SizeChanged += delegate { Follow(200); };
            F<Button>("Min").Click += delegate { win.WindowState = WindowState.Minimized; };
            F<Button>("Max").Click += delegate { win.WindowState = win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
            F<Button>("Close").Click += delegate { win.Close(); };
            F<Button>(L.T("Pause")).Click += delegate { Send("pause", paused ? 0 : 1); };
            F<Button>("Update").Click += delegate { Send("update"); };
            for (int i = 0; i < Theme.All.Length; i++) { int k = i; F<RadioButton>("th" + i).Checked += delegate { if (syncing) return; themeHeld = DateTime.UtcNow.AddMilliseconds(1200); Send("glob", "theme", k); Change(k); }; }
            F<Button>("Quit").Click += delegate { Send("quit"); }; F<Button>("Dark").Click += delegate { Send("dark"); };
            for (int i = 0; i < 2; i++) { int k = i; F<RadioButton>("lang" + i).Checked += delegate { if (!syncing) Send("glob", "lang", k); }; }
            F<Button>("ProfSave").Click += delegate
            {
                string n = Cfg.Clean(F<TextBox>("ProfName").Text, 24); if (n == "") { F<TextBox>("ProfName").Focus(); return; }
                PickCard(F<Button>("ProfSave"), c => { Send("profsave", c.Id, n); F<TextBox>("ProfName").Text = ""; });
            };
            People(); Library(); Rubrics(); StatsSetup();
            foreach (int i in pages) { int k = i; F<RadioButton>("Nav" + i).Checked += delegate { Go(k); }; }
            foreach (string f in flags) { string k = f; var c = F<CheckBox>(k); RoutedEventHandler h = delegate { if (syncing) return; Send("glob", k, c.IsChecked == true ? 1 : 0); if (k == "effects") { effects = c.IsChecked == true; Loops(true); } }; c.Checked += h; c.Unchecked += h; }
            var auto = F<CheckBox>("autostart"); RoutedEventHandler ha = delegate { if (!syncing) Send("glob", "autostart", auto.IsChecked == true ? 1 : 0); }; auto.Checked += ha; auto.Unchecked += ha;
            foreach (int k in new[] { 126, 32, 39 }) { int key = k; F<RadioButton>("k" + k).Checked += delegate { if (!syncing) Send("glob", "key", key); }; }
            F<Slider>("SleepSlider").ValueChanged += (s, e) => { SleepText((int)e.NewValue); if (syncing) return; sleepHeld = DateTime.UtcNow.AddMilliseconds(1200); Send("glob", "autosleep", (int)e.NewValue); };
            F<ItemsControl>("Cards").ItemsSource = cards;
            win.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Click));
            // Un clic choisit la tuile, un double-clic ouvre sa fenêtre.
            F<ItemsControl>("Cards").AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) => { if (Up<ButtonBase>(e.OriginalSource, null) != null) return; var r = Up<Border>(e.OriginalSource, "tile"); if (r == null) return; var c = (CardVm)r.DataContext; if (e.ClickCount == 2) { Send("open", c.Id); if (!c.Picked) Pick(c.Acc, c); } else if (e.ClickCount == 1) Pick(c.Acc, c); }));
            win.PreviewKeyDown += (s, e) =>
            {
                var t = Keyboard.FocusedElement as TextBox; if (t == null || (e.Key != Key.Enter && e.Key != Key.Escape)) return;
                var b = t.GetBindingExpression(TextBox.TextProperty); if ((t.Tag as string) == "own") return;
                if (b == null && !IsTime(t) && (e.Key == Key.Enter || t.Name == "NewGame" || t.Name == "FindServer" || t.Name == "FindPal")) return; // ces cases ont leur propre réaction
                if (b != null && e.Key == Key.Escape) b.UpdateTarget(); else if (b != null && !IsTime(t)) b.UpdateSource();
                Keyboard.ClearFocus(); e.Handled = true;
            };
            // Un clic ailleurs valide ce qui est en cours de frappe ; un clic sur une durée la sélectionne en entier.
            win.PreviewMouseDown += (s, e) =>
            {
                var hit = Up<TextBox>(e.OriginalSource, null); var cur = Keyboard.FocusedElement as TextBox;
                if (cur != null && cur != hit) Keyboard.ClearFocus();
                if (hit != null && IsTime(hit) && !hit.IsKeyboardFocused) { Type(hit); e.Handled = true; }
            };
            win.AddHandler(Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((s, e) => { var t = e.OriginalSource as TextBox; if (t != null && IsTime(t)) Commit(t); }));
            win.Closing += delegate { Keyboard.ClearFocus(); };
            F<ScrollViewer>("PeopleScroll").ScrollChanged += delegate { Follow(120); }; StylesSetup();
        }

        // ------------------------------------------------------------ durées tapées à la main

        static bool IsTime(TextBox t) { return (t.Tag as string) == "time"; }
        static void Type(TextBox t) { t.Focus(); t.SelectAll(); }

        static void Commit(TextBox t)
        {
            var b = t.GetBindingExpression(TextBox.TextProperty); if (b == null) return;
            if (!Duration.Parse(t.Text, false).HasValue) Shake(t);
            b.UpdateSource(); b.UpdateTarget();
        }

        static void Shake(FrameworkElement e)
        {
            var t = new TranslateTransform(); e.RenderTransform = t; var a = new DoubleAnimationUsingKeyFrames(); int k = 0;
            foreach (double x in new[] { 7.0, -6, 4, -2, 0 }) a.KeyFrames.Add(new EasingDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(60 * ++k))));
            t.BeginAnimation(TranslateTransform.XProperty, a);
        }

        static T Up<T>(object from, string tag) where T : FrameworkElement
        {
            for (var o = from as DependencyObject; o != null; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o))
            {
                var t = o as T; if (t != null && (tag == null || (t.Tag as string) == tag)) return t;
            }
            return null;
        }

        static void Click(object s, RoutedEventArgs e)
        {
            var b = e.OriginalSource as Button; if (b == null) return;
            var c = b.DataContext as CardVm; var p = b.DataContext as ProfileVm; string t = b.Tag as string;
            if (c != null) { if (t == "adopt") { read = ""; Send("accadopt", c.Owner); } else if (t == "more") { if (c.Acc != null) Person(b, c.Acc, t); else Tile(b, c); } }
            else if (b.DataContext is TeamVm) Squad(b, (TeamVm)b.DataContext, t);
            else if (b.DataContext is PastVm) Back(b, (PastVm)b.DataContext);
            else if (b.DataContext is RecentVm) Recent(b, (RecentVm)b.DataContext, t);
            else if (b.DataContext is FoundVm) { var f = (FoundVm)b.DataContext; if (t == "fadd") Send("gameadd", f.Place); else if (t == "fjoin") Join(b, f.Place, ""); }
            else if (b.DataContext is ServerVm) Server(b, (ServerVm)b.DataContext, t);
            else if (b.DataContext is PalVm) Pal(b, (PalVm)b.DataContext, t);
            else if (b.DataContext is GameVm) Title(b, (GameVm)b.DataContext, t);
            else if (b.DataContext is AccVm) Person(b, (AccVm)b.DataContext, t);
            else if (p != null && t == "del") Send("profdel", p.Name);
            else if (p != null && t == "apply") PickCard(b, x => Send("profapply", x.Id, p.Name));
        }

        // ------------------------------------------------------------ état reçu du moteur

        static void Line(string l)
        {
            string[] q = l.Split('\t');
            switch (q[0])
            {
                case "S": case "I": case "P": case "A": case "G": case "N": case "T": batch.Add(q); break;
                case "E": Apply(); batch.Clear(); break;
                case "C": pending.Clear(); break;
                case "H": pending.Add(q[1]); break;
                case "R": F<TextBlock>("LogText").Text = string.Join("\n", pending); F<ScrollViewer>("LogScroll").ScrollToEnd(); break;
                case "L": var t = F<TextBlock>("LogText"); var ls = F<ScrollViewer>("LogScroll"); bool low = ls.VerticalOffset >= ls.ScrollableHeight - 30; t.Text += (t.Text == "" ? "" : "\n") + q[1]; if (low) ls.ScrollToEnd(); break; // remonté pour lire : on n'y touche pas
                case "F": if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal; win.Activate(); Native.Focus(new WindowInteropHelper(win).Handle); break;
                case "FR": case "FL": found.Add(q); break;
                case "FE": var got = found.ToArray(); found.Clear(); if (got.Length > 0 && gotFriends != null) gotFriends(got); break;
                case "GS": case "GF": hits.Add(q); break;
                case "GE": Hits(hits.ToArray()); hits.Clear(); break;
                case "AS": case "AL": ring.Add(q); break;
                case "AE": Ring(ring.ToArray()); ring.Clear(); break;
                case "PS": case "PL": rows.Add(q); break;
                case "VS": case "VL": trail.Add(q); break;
                case "VE": Trails(trail.ToArray()); trail.Clear(); break;
                case "RS": case "RP": case "RL": memory.Add(q); break;
                case "RE": Remember(memory.ToArray()); memory.Clear(); break;
                case "W": if (q.Length > 1 && q[1] != ahead) { ahead = q[1].Replace('\u001f', '\n'); Chronicle(); } break;
                case "K": KeyLine(q); break;
                case "QS": case "QD": case "QA": case "QG": case "QL": case "QE": StatsLine(q); break;
                case "PE": Rows(rows.ToArray()); rows.Clear(); break;
                case "X": win.Close(); break;
            }
        }
        static readonly List<string> pending = new List<string>();

        static void Apply()
        {
            syncing = true;
            try
            {
                Roster();
                var seen = new List<int>(); var profs = new List<ProfileVm>(); string sig = ""; double last = -1;
                foreach (var q in batch)
                {
                    if (q[0] == "S")
                    {
                        paused = q[1] == "1";
                        for (int i = 0; i < flags.Length; i++) F<CheckBox>(flags[i]).IsChecked = q[i + 2] == "1";
                        F<CheckBox>("autostart").IsEnabled = q.Length > 17; F<CheckBox>("autostart").IsChecked = q.Length > 17 && q[17] == "1";
                        // Le moteur est d'une version plus ancienne que cette fenêtre : la nouvelle version prend sa place et rouvre la fenêtre.
                        if (!handed && Updater.Older(q.Length > 18 ? q[18] : null)) { handed = true; System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Assembly.GetExecutingAssembly().Location) { UseShellExecute = false }); }
                        if (q.Length > 21)
                        {
                            int th = int.Parse(q[19]); if (th != Theme.Index && DateTime.UtcNow > themeHeld) Change(th);
                            F<TextBlock>("UpText").Text = q[20]; var up = F<Button>("Update"); up.IsEnabled = q[21] != ""; if (q[21] != "") up.Content = q[21];
                            up.Style = (Style)win.FindResource(q[21].StartsWith(L.T("Installer"), StringComparison.Ordinal) ? "Hot" : "Pill");
                        }
                        for (int i = 0; i < Theme.All.Length; i++) F<RadioButton>("th" + i).IsChecked = i == Theme.Index;
                        bool fx = q[12] == "1"; if (fx != effects) { effects = fx; Loops(win.IsActive); }
                        if (DateTime.UtcNow > sleepHeld) { F<Slider>("SleepSlider").Value = int.Parse(q[13]); SleepText(int.Parse(q[13])); }
                        foreach (int k in new[] { 126, 32, 39 }) F<RadioButton>("k" + k).IsChecked = q[14] == k.ToString();
                        F<TextBlock>("St1").Text = q[15]; long a = long.Parse(q[16]); F<TextBlock>("St0").Text = a >= 3600 ? a / 3600 + " h " + (a % 3600 / 60).ToString("00") : a / 60 + " min";
                        F<Button>(L.T("Pause")).Content = paused ? L.T("Reprendre") : L.T("Pause"); F<Button>(L.T("Pause")).Style = (Style)win.FindResource(paused ? "Hot" : "Pill");
                        if (q.Length > 27) { generalMode = int.Parse(q[26]); generalCap = int.Parse(q[27]); } if (q.Length > 28) F<CheckBox>("palquiet").IsChecked = q[28] == "1"; if (q.Length > 29) Greet(q[29]); if (q.Length > 36) { tiled = q[34] == "1"; autoTile = q[35] == "1"; tileOn = q[36]; } if (q.Length > 33) F<CheckBox>("autocheck").IsChecked = q[33] == "1"; if (q.Length > 32) Tuned(int.Parse(q[30]), int.Parse(q[31]), int.Parse(q[32]));
                        if (q.Length > 41) { F<RadioButton>("lang" + q[37]).IsChecked = true; int at = 38; foreach (string n in new[] { "titles", "memguard", "gamesleep", "gamealert" }) F<CheckBox>(n).IsChecked = q[at++] == "1"; if (q.Length > 43) { F<CheckBox>("tend").IsChecked = q[42] == "1"; F<CheckBox>("tendnag").IsChecked = q[43] == "1"; } }
                        if (q.Length > 27 && DateTime.UtcNow > capHeld) { F<RadioButton>("cap" + q[26]).IsChecked = true; Caps(int.Parse(q[27]), true); }
                        if (q.Length > 25) F<CheckBox>("palalert").IsChecked = q[25] == "1";
                        if (q.Length > 24) F<CheckBox>("fullclose").IsChecked = q[24] == "1";
                        if (q.Length > 23) { F<CheckBox>("multi").IsChecked = q[22] == "1"; if (DateTime.UtcNow > delayHeld) { F<Slider>("DelaySlider").Value = int.Parse(q[23]); DelayText(int.Parse(q[23])); } }
                    }
                    else if (q[0] == "I")
                    {
                        int id = int.Parse(q[1]); seen.Add(id); CardVm c = null; foreach (var x in cards) if (x.Id == id) c = x;
                        bool fresh = c == null; if (fresh) c = new CardVm(id, a => Send(a));
                        AccVm own = null; if (q.Length > 22 && q[22] != "") foreach (var x in people) if (x.Id == q[22]) own = x; c.Update(q, paused, own); if (fresh) { cards.Add(c); Follow(600); }
                        if (c.LastOk >= 0 && (last < 0 || c.LastOk < last)) last = c.LastOk;
                    }
                    else if (q[0] == "P")
                    {
                        profs.Add(new ProfileVm { Name = q[1], Detail = Duration.Text(Duration.Unwire(q[2], 19)) + " · " + Look.Modes[int.Parse(q[3])] + " · " + (q[4] == "1" ? L.T("muet") : L.T("son actif")) + L.T(" · rappel ") + Duration.Text(Duration.Unwire(q[5], 60)) });
                        sig += string.Join("|", q);
                    }
                }
                for (int i = cards.Count - 1; i >= 0; i--) if (!seen.Contains(cards[i].Id)) { cards.RemoveAt(i); Follow(600); }
                Count();
                F<TextBlock>("Sub").Text = cards.Count == 0 ? L.T("En attente de Roblox") : paused ? L.T("En pause") : cards.Count == 1 ? L.T("1 compte suivi") : cards.Count + L.T(" comptes suivis");
                F<TextBlock>("St2").Text = last < 0 ? L.T("jamais") : last < 60 ? L.T("à l'instant") : L.Ago((int)(last / 60) + " min");
                if (sig != profSig) { profSig = sig; F<ItemsControl>("Profiles").ItemsSource = profs; }
                F<FrameworkElement>("NoProfile").Visibility = profs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            finally { syncing = false; }
        }

        // ------------------------------------------------------------ limite de FPS

        static DateTime capHeld;

        static void Capping()
        {
            var s = F<Slider>("CapSlider"); var t = F<TextBox>("CapBox"); var ticks = new DoubleCollection { 1, 15 }; for (int v = 30; v < Cfg.MaxCap; v += 30) ticks.Add(v); ticks.Add(Cfg.MaxCap); s.Ticks = ticks; s.Maximum = Cfg.MaxCap; s.Minimum = 1;
            for (int i = 0; i < 3; i++) { int k = i; F<RadioButton>("cap" + i).Checked += delegate { if (syncing) return; capHeld = DateTime.UtcNow.AddMilliseconds(1200); Send("glob", "capmode", k); Caps((int)s.Value, false); }; }
            F<Button>("CapApply").Click += delegate { Apply(F<Button>("CapApply")); };
            Action<int> choose = v => { capHeld = DateTime.UtcNow.AddMilliseconds(1200); bool was = syncing; syncing = true; F<RadioButton>("cap1").IsChecked = true; syncing = was; Send("glob", "cap", v); Caps(v, false); };
            s.ValueChanged += (o, e) => { if (!syncing) choose((int)Math.Round(e.NewValue)); };
            Action typed = () => { int v; if (!int.TryParse(t.Text.Trim(), out v)) { Shake(t); t.Text = ((int)s.Value).ToString(); return; } v = Math.Max(1, Math.Min(Cfg.MaxCap, v)); t.Text = v.ToString(); if (v != (int)s.Value || F<RadioButton>("cap1").IsChecked != true) choose(v); };
            // Entrée passe par la perte du curseur, pour ne valider qu'une fois.
            bool dirty = false; t.TextChanged += delegate { if (t.IsKeyboardFocused) dirty = true; }; t.LostKeyboardFocus += delegate { if (dirty) { dirty = false; typed(); } };
            t.PreviewKeyDown += (o, e) => { if (e.Key == Key.Enter) { dirty = true; Keyboard.ClearFocus(); e.Handled = true; } };
        }

        // Comptes relancés d'ici, tant que leur sort n'est pas connu.
        static readonly List<string> again = new List<string>();

        // Les comptes ouverts avec l'ancienne limite. Toujours une confirmation : leur partie est quittée.
        static void Apply(Button b) { var who = new List<AccVm>(); foreach (var a in people) if (a.Stale) who.Add(a); Apply(b, who); }
        static void Apply(Button b, List<AccVm> who)
        {
            if (who.Count == 0) return;
            Action<List<AccVm>> go = l => { again.Clear(); foreach (var a in l) again.Add(a.Id); read = message; Send("relaunch", string.Join(",", again)); };
            var m = Menu(b); m.Items.Add(new MenuItem { Header = L.T("Quitter sa partie, puis revenir dans le même jeu"), IsEnabled = false }); foreach (var a in who) { var x = a; Item(m, L.T("Relancer ") + x.Name, () => go(new List<AccVm> { x })); }
            if (who.Count > 1) { Rule(m); Item(m, L.T("Relancer les ") + who.Count + L.T(" comptes"), () => go(who)); } Item(m, L.T("Annuler"), () => { }); m.IsOpen = true;
        }

        // Ce que devient un compte relancé, sinon ceux qui attendent encore la limite. null : rien à dire.
        static string Waiting()
        {
            int n = 0; string name = "", busy = null; bool failed = false; foreach (var a in people) { if (a.Stale) { n++; name = a.Name; failed |= again.Contains(a.Id); } if (!a.Free && again.Contains(a.Id) && (busy == null || a.Status != L.T("En attente"))) busy = a.Name + L.T(" : ") + a.Status; }
            F<Button>("CapApply").Visibility = n > 0 && busy == null ? Visibility.Visible : Visibility.Collapsed; if (busy != null) return busy;
            if (failed && message != "" && message != read) return message; return n == 0 ? null : n == 1 ? L.T("Pas encore appliqué : ") + name + L.T(" est ouvert avec l'ancienne limite.") : L.T("Pas encore appliqué : ") + n + L.T(" comptes sont ouverts avec l'ancienne limite.");
        }

        static void Caps(int v, bool fromCore)
        {
            var s = F<Slider>("CapSlider"); var t = F<TextBox>("CapBox"); bool was = syncing; syncing = true; if ((int)Math.Round(s.Value) != v) s.Value = v; syncing = was; if (!t.IsKeyboardFocused) t.Text = v.ToString();
            bool mine = F<RadioButton>("cap1").IsChecked == true, free = F<RadioButton>("cap2").IsChecked == true; F<FrameworkElement>("CapRow").Opacity = mine ? 1 : 0.5;
            F<TextBlock>("CapNote").Text = (free ? L.T("Roblox s'arrête de lui-même vers 1000. Le PC chauffe plus.") : !mine ? L.T("Le réglage du menu de Roblox, entre 60 et 240. L'app n'y touche pas.") : v < 15 ? L.T("Presque une image fixe : à garder pour un compte AFK.") : v < 60 ? L.T("Moins fluide, mais le PC travaille moins.") : v > 1000 ? L.T("Roblox s'arrête de lui-même vers 1000.") : v > 240 ? L.T("Plus que le menu de Roblox, qui s'arrête à 240. Le PC chauffe plus.") : L.T("Dans les limites du menu de Roblox.")) + " " + (Waiting() ?? L.T("Pour tous les comptes sans limite à eux, au prochain lancement."));
        }

        static void SleepText(int m) { F<TextBlock>("SleepText").Text = m == 0 ? L.T("Veille automatique : jamais") : L.T("Veille automatique : après ") + m + " min"; }

        // ------------------------------------------------------------ comptes

        static readonly ObservableCollection<AccVm> people = new ObservableCollection<AccVm>();
        static readonly List<string[]> games = new List<string[]>();
        static ICollectionView peopleView; static DateTime delayHeld; static string message = "", read = ""; static int waiting;

        static void People()
        {
            peopleView = CollectionViewSource.GetDefaultView(people); peopleView.GroupDescriptions.Add(new PropertyGroupDescription("Group"));
            peopleView.SortDescriptions.Add(new SortDescription("Group", ListSortDirection.Ascending)); peopleView.SortDescriptions.Add(new SortDescription("Order", ListSortDirection.Ascending));
            peopleView.Filter = o => { string s = F<TextBox>("Search").Text.Trim(); var a = (AccVm)o; return !a.Live && Matches(a, s); };
            F<ItemsControl>("People").ItemsSource = peopleView;
            F<TextBox>("Search").TextChanged += delegate { F<TextBlock>("SearchHint").Visibility = F<TextBox>("Search").Text == "" ? Visibility.Visible : Visibility.Collapsed; peopleView.Refresh(); Count(); };
            F<TextBox>("Place").TextChanged += delegate { F<TextBlock>("PlaceHint").Visibility = F<TextBox>("Place").Text == "" ? Visibility.Visible : Visibility.Collapsed; read = message; Note(); Count(); };
            F<Button>("AddAcc").Click += delegate { Send("acclogin"); };
            F<Button>("ImportRam").Click += delegate { Send("accimport"); };
            F<Button>("Games").Click += delegate { GameMenu(); }; F<Button>("Pals").Click += delegate { Pals(); };
            F<Button>("All").Click += delegate { bool on = Shown().Exists(a => !a.Picked); foreach (var a in Shown()) a.Picked = on; };
            F<Button>("Go").Click += delegate { Launch(); }; F<Button>("Add").Click += delegate { Adding(); }; F<Button>("Tidy").Click += delegate { Tidying(); }; F<Button>("NewTeam").Click += delegate { NewTeam(); }; DeckSetup();
            // Cliquer sur un visage le choisit, sauf sur ses boutons.
            F<ItemsControl>("People").AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => { if (justDragged || Up<ButtonBase>(e.OriginalSource, null) != null) return; var r = Up<Border>(e.OriginalSource, "row"); if (r != null) { Pick((AccVm)r.DataContext, null); } }));
            // Clic droit sur un compte, ouvert ou non : le même menu que les trois points. Sur un des comptes choisis : celui de tous.
            win.PreviewMouseRightButtonUp += (s, e) =>
            {
                var r = Up<Border>(e.OriginalSource, "row") ?? Up<Border>(e.OriginalSource, "tile"); var q = r != null ? null : Up<Button>(e.OriginalSource, "rjoin"); if (r == null && q == null) return; e.Handled = true; atMouse = true;
                try { if (q != null) { Recent(q, (RecentVm)q.DataContext, "rmore"); return; } var c = r.DataContext as CardVm; var a = c == null ? r.DataContext as AccVm : c.Acc; var who = Picked(); if (a != null && who.Count > 1 && who.Contains(a)) Crowd(r, who, new List<CardVm>(cards).FindAll(x => x.Acc != null && who.Contains(x.Acc))); else if (a != null) Person(r, a, "more"); else if (c != null) Tile(r, c); }
                finally { atMouse = false; }
            };
            Dragging();
            Capping();
            foreach (string n in new[] { "palalert", "palquiet", "autocheck", "tend", "tendnag", "titles", "memguard", "gamesleep", "gamealert" }) { string k = n; var x = F<CheckBox>(k); RoutedEventHandler h = delegate { if (!syncing) Send("glob", k, x.IsChecked == true ? 1 : 0); }; x.Checked += h; x.Unchecked += h; }
            var full = F<CheckBox>("fullclose"); RoutedEventHandler hf = delegate { if (!syncing) Send("glob", "fullclose", full.IsChecked == true ? 1 : 0); }; full.Checked += hf; full.Unchecked += hf;
            F<CheckBox>("multi").Checked += Multi; F<CheckBox>("multi").Unchecked += Multi;
            F<Button>("TendNow").Click += delegate { read = ""; Send("tendnow"); };
            F<Slider>("DelaySlider").ValueChanged += (s, e) => { DelayText((int)e.NewValue); if (syncing) return; delayHeld = DateTime.UtcNow.AddMilliseconds(1200); Send("glob", "launchdelay", (int)e.NewValue); };
        }

        // ------------------------------------------------------------ déplacer un compte à la souris

        static AccVm grabbed, held; static Point grabAt; static string[] drop; static bool justDragged; static DateTime orderHeld;

        static void Dragging()
        {
            var list = F<ItemsControl>("People"); var tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            // La photo est un bouton, mais on peut aussi saisir le compte par elle.
            list.PreviewMouseLeftButtonDown += (s, e) => { justDragged = false; var on = Up<ButtonBase>(e.OriginalSource, null); var r = on != null && (on.Tag as string) != "acc" ? null : Up<Border>(e.OriginalSource, "row"); grabbed = r == null ? null : (AccVm)r.DataContext; grabAt = e.GetPosition(list); };
            list.PreviewMouseMove += (s, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed) { grabbed = null; return; }
                if (held != null) { DragTo(e.GetPosition(F<ScrollViewer>("PeopleScroll"))); return; }
                var p = e.GetPosition(list); if (grabbed == null || Math.Abs(p.Y - grabAt.Y) + Math.Abs(p.X - grabAt.X) < 8) return;
                DragStart(grabbed); list.CaptureMouse(); list.Cursor = Cursors.SizeAll; tick.Start();
            };
            list.PreviewMouseLeftButtonUp += delegate { grabbed = null; if (held != null) { DragEnd(true); list.ReleaseMouseCapture(); } };
            list.LostMouseCapture += delegate { tick.Stop(); list.ClearValue(FrameworkElement.CursorProperty); if (held != null) DragEnd(false); };
            win.PreviewKeyDown += (s, e) => { if (held != null && e.Key == Key.Escape) { DragEnd(false); list.ReleaseMouseCapture(); e.Handled = true; } };
            // Près d'un bord, la liste défile toute seule.
            tick.Tick += delegate
            {
                var v = F<ScrollViewer>("PeopleScroll"); if (held == null) { tick.Stop(); return; }
                var at = Mouse.GetPosition(v); double y = at.Y, step = y < 36 ? -10 : y > v.ViewportHeight - 36 ? 10 : 0; if (step == 0) return;
                v.ScrollToVerticalOffset(v.VerticalOffset + step); v.UpdateLayout(); DragTo(at);
            };
        }

        static void DragStart(AccVm a) { held = a; drop = null; a.Held = true; }

        // p : le pointeur dans la zone visible. Le visage se pose avant ou après le plus proche de la même ligne.
        static void DragTo(Point p)
        {
            if (held == null) return;
            var v = F<ScrollViewer>("PeopleScroll"); var rows = new List<Tuple<AccVm, Rect>>(); Rows(F<ItemsControl>("People"), v, rows); rows.RemoveAll(r => r.Item1 == held); if (rows.Count == 0) return;
            int k = -1; double best = double.MaxValue; for (int i = 0; i < rows.Count; i++) { var r = rows[i].Item2; double dy = p.Y < r.Top ? r.Top - p.Y : p.Y > r.Bottom ? p.Y - r.Bottom : 0, dx = Math.Abs(p.X - (r.Left + r.Right) / 2), d = dy * 1000 + dx; if (d < best) { best = d; k = i; } }
            bool before = p.X < (rows[k].Item2.Left + rows[k].Item2.Right) / 2;
            var near = rows[k].Item1; string group = near.Group;
            var order = new List<AccVm>(people); order.Sort((a, b) => a.Order.CompareTo(b.Order)); var was = new List<AccVm>(order); order.Remove(held); order.Insert(order.IndexOf(near) + (before ? 0 : 1), held);
            drop = new[] { near.Id, before ? "1" : "0", group };
            bool same = held.Group == group; for (int i = 0; same && i < order.Count; i++) same = order[i] == was[i]; if (same) return;
            for (int i = 0; i < order.Count; i++) order[i].Put(i, order[i] == held ? group : order[i].Group);
            peopleView.Refresh(); v.UpdateLayout();
        }

        static void DragEnd(bool keep)
        {
            var a = held; if (a == null) return;
            held = null; a.Held = false; justDragged = true;
            if (keep && drop != null) { orderHeld = DateTime.UtcNow.AddMilliseconds(800); Send("accmove", a.Id, drop[0], drop[1], drop[2] == L.T("Sans groupe") ? "" : drop[2]); }
        }

        static bool Matches(AccVm a, string s) { return s == "" || Has(a.Name, s) || Has(a.Display, s) || Has(a.Note, s) || Has(a.Group, s); }

        // Les visages affichés, dans l'ordre.
        static void Rows(DependencyObject o, Visual to, List<Tuple<AccVm, Rect>> into)
        {
            var b = o as Border; if (b != null && (b.Tag as string) == "row" && b.DataContext is AccVm) { into.Add(Tuple.Create((AccVm)b.DataContext, b.TransformToAncestor(to).TransformBounds(new Rect(b.RenderSize)))); return; }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Rows(VisualTreeHelper.GetChild(o, i), to, into);
        }

        static void Multi(object s, RoutedEventArgs e) { if (!syncing) Send("glob", "multi", F<CheckBox>("multi").IsChecked == true ? 1 : 0); }
        static void Tended()
        {
            int bad = 0, old = 0, never = 0; foreach (AccVm a in people) { if (a.Expired) bad++; else if (a.Hours < 0) never++; else old = Math.Max(old, a.Hours); } string s = people.Count == 0 ? L.T("Aucun compte pour l'instant.") : bad > 0 ? bad + (bad > 1 ? L.T(" comptes sont à reconnecter.") : L.T(" compte est à reconnecter.")) : never == people.Count ? L.T("Pas encore vérifiées.") : L.T("Toutes vérifiées depuis moins de ") + (old < 24 ? old + 1 + " h." : old / 24 + 1 + (L.T(" jours.")));
            F<TextBlock>("TendNote").Text = s;
        }
        static void DelayText(int s) { F<TextBlock>("DelayText").Text = L.T("Entre deux lancements : ") + (s == 0 ? L.T("aucun délai") : s + " s"); }
        // Sans tenir compte des majuscules ni des accents.
        static bool Has(string a, string b) { return CultureInfo.CurrentCulture.CompareInfo.IndexOf(a, b, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0; }
        static List<AccVm> Shown() { string s = F<TextBox>("Search").Text.Trim(); var l = new List<AccVm>(); foreach (var a in people) if (Matches(a, s)) l.Add(a); return l; }
        // Seuls les comptes visibles comptent : une recherche ne doit pas lancer un compte caché.
        static List<AccVm> Picked() { return Shown().FindAll(a => a.Picked); }
        static void Start(List<AccVm> who) { Send("launch", string.Join(",", who.ConvertAll(a => a.Id)), F<TextBox>("Place").Text.Trim().Replace("\t", " ")); }

        // Le dernier message, jusqu'à ce que la case change : il ne parle alors plus de ce qui est écrit.
        static void Note() { var m = F<TextBlock>("Message"); string s = message == read ? "" : message; m.Text = s; m.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible; }

        static void Roster()
        {
            var seen = new HashSet<string>(); bool regroup = false; int rank = 0; int faces = 0; bool any = false; games.Clear();
            foreach (var q in batch) if (q[0] == "N") { any = true; if (DateTime.UtcNow > withHeld) with = q[5]; message = q[1]; waiting = int.Parse(q[2]); faces = int.Parse(q[3]); F<Button>("AddAcc").IsEnabled = q[4] != "1"; }
            if (!any) return;
            foreach (var q in batch)
            {
                if (q[0] == "G") games.Add(q);
                if (q[0] != "A") continue;
                seen.Add(q[1]); AccVm a = null; foreach (var x in people) if (x.Id == q[1]) a = x;
                bool fresh = a == null; if (fresh) a = new AccVm(q[1]);
                bool moved = a.Update(q, faces, rank++, held != null || DateTime.UtcNow < orderHeld); if (fresh) people.Add(a); else regroup |= moved;
            }
            for (int i = people.Count - 1; i >= 0; i--) if (!seen.Contains(people[i].Id)) people.RemoveAt(i);
            if (regroup) peopleView.Refresh();
            var teams = new List<string[]>(); foreach (var q in batch) if (q[0] == "T") teams.Add(q); Squads(teams); Shelf(faces); Tended();
            if (message != read) read = ""; Note();
            F<FrameworkElement>("NoAccount").Visibility = people.Count == 0 && cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed; Count();
        }

        static void Person(UIElement b, AccVm a, string what)
        {
            if (what == "acc") { if (!a.Free) Send("acccancel", a.Id); else if (a.Live) Send("accshow", a.Id); else if (a.Expired) Send("acclogin"); else Start(new List<AccVm> { a }); return; }
            if (what != "more") return;
            var m = Menu(b); var tile = CardOf(a); if (tile != null) { Window(m, b, tile); Rule(m); }
            if (!a.Live && !a.Expired) Item(m, L.T("Ouvrir juste Roblox"), () => Send("openroblox", a.Id)); if (!a.Expired) Item(m, L.T("Voir ses amis"), () => Visit(a));
            Bunch(m, b, new List<AccVm> { a }); Crew(m, b, new List<AccVm> { a });
            Item(m, a.Note == "" ? L.T("Ajouter une note…") : L.T("Modifier la note…"), () => Ask(b, L.T("Note pour ") + a.Name, a.Note, 200, s => Send("accset", a.Id, "note", s)));
            Item(m, L.T("Renouveler la session…"), () => Send("acclogin"));
            Item(m, L.T("Retirer de la liste…"), () => { var c = Menu(b); Item(c, L.T("Oui, retirer ") + a.Name, () => Send("accdel", a.Id)); Item(c, L.T("Annuler"), () => { }); c.IsOpen = true; });
            if (a.Live) { Rule(m); Leave(m, b, new List<AccVm> { a }); } m.IsOpen = true;
        }

        // Trait entre deux parties d'un menu. Un Separator ne marche pas ici : le style des lignes ne lui convient pas.
        static void Rule(ItemsControl m) { var l = new Border { Height = 1, Margin = new Thickness(-2, -3, -2, -3) }; l.SetResourceReference(Border.BackgroundProperty, "HairStrong"); m.Items.Add(new MenuItem { Header = l, IsEnabled = false }); }
        // Une ligne à flèche. act : ce que fait un clic sur la ligne elle-même, null si elle ne sert qu'à ouvrir la suite.
        static MenuItem More(ContextMenu m, string text, Action act = null)
        {
            var i = new MenuItem { Header = new TextBlock { Text = text }, Style = (Style)win.FindResource("MenuMore") }; m.Items.Add(i);
            if (act != null) i.PreviewMouseLeftButtonUp += (s, e) => { if (Up<MenuItem>(e.OriginalSource, null) != i) return; e.Handled = true; m.IsOpen = false; win.Dispatcher.BeginInvoke(act); }; return i;
        }
        static void Item(ItemsControl m, string text, Action act) { var i = new MenuItem { Header = new TextBlock { Text = text } }; i.Click += delegate { win.Dispatcher.BeginInvoke(act); }; m.Items.Add(i); }

        // Les groupes qui existent déjà, et de quoi en créer un.
        static void Bunch(ContextMenu m, UIElement b, List<AccVm> who)
        {
            string none = L.T("Sans groupe"), now = who[0].Group; if (who.Exists(a => a.Group != now)) now = none; var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase); foreach (var a in people) if (a.Group != none) names.Add(a.Group);
            Action<string> put = g => { foreach (var a in who) Send("accset", a.Id, "group", g); }; var i = More(m, now == none ? L.T("Mettre dans un groupe") : L.T("Changer de groupe"));
            foreach (string n in names) { string k = n; Item(i, (k == now ? "✓  " : "") + k, () => put(k)); } if (names.Count > 0) Rule(i);
            Item(i, L.T("Nouveau groupe…"), () => Ask(b, L.T("Nom du groupe"), "", 30, s => { if (s != "") put(s); })); if (who.Exists(a => a.Group != none)) Item(i, L.T("Sortir du groupe"), () => put(""));
        }

        // Pareil pour les équipes : un clic ajoute, ou retire si tous y sont déjà.
        static void Crew(ContextMenu m, UIElement b, List<AccVm> who)
        {
            var i = More(m, L.T("Mettre dans une équipe")); int n = 0;
            foreach (TeamVm x in F<ItemsControl>("Teams").Items)
            {
                var t = x; n++; bool all = who.TrueForAll(a => Array.IndexOf(t.Ids, a.Id) >= 0); var ids = new List<string>(t.Ids); foreach (var a in who) if (all) ids.Remove(a.Id); else if (!ids.Contains(a.Id)) ids.Add(a.Id);
                Item(i, (all ? "✓  " : "") + t.Name, () => { if (ids.Count == 0) Send("teamdel", t.Name); else Send("teamput", t.Name, t.Name, string.Join(",", ids), t.Target); });
            }
            if (n > 0) Rule(i); Item(i, L.T("Nouvelle équipe…"), () => NewTeam(b, who));
        }

        // Un jeu par ligne. Un clic le lance ; la flèche ouvre ses serveurs privés et les amis.
        static void GameMenu()
        {
            var b = F<Button>("Games"); var m = Menu(b); var main = new List<string[]>(); string now = Typed();
            foreach (bool star in new[] { true, false }) foreach (var q in games)
            {
                if ((q[3] == "1") != star || q[6] == "" || q[7] == "" || q[1].StartsWith("@", StringComparison.Ordinal)) continue; var g = q; if (main.Exists(y => y[6] == g[6])) continue;
                // Un serveur privé seul : c'est son jeu qui est montré.
                if (g[5] == "1") { var own = games.Find(y => y[6] == g[6] && y[5] != "1"); if (own != null) { if (!star) continue; g = own; } else g = null; } if (g != null) main.Add(g);
            }
            foreach (var x in main)
            {
                var g = x; var privates = games.FindAll(y => y[6] == g[6] && y[5] == "1"); bool fav = g[3] == "1"; var i = More(m, (fav ? "★  " : "") + g[7], () => Direct(b, g[1])); Item(i, L.T("Rejoindre le jeu"), () => Direct(b, g[1]));
                Item(i, L.T("Rejoindre un ami…"), () => { var me = Solo(); var v = new GameVm(g[1]); v.Update(g, recentFaces, 0); Friends(b, v, me); }); Rule(i);
                foreach (bool star in new[] { true, false }) foreach (var y in privates) if ((y[3] == "1") == star) { string t = y[1]; Item(i, (star ? "★  " : "") + y[2], () => Direct(b, t)); }
                Item(i, privates.Count > 0 ? L.T("Tous ses serveurs privés…") : L.T("Serveurs privés…"), () => { var me = Solo(); if (me != null && me.Id != Me()) Use(me.Id); var v = new GameVm(g[1]); v.Update(g, recentFaces, 0); Sheet(v); });
                Rule(i); Item(i, fav ? L.T("Enlever des favoris") : L.T("Mettre en favori"), () => Send("gamestar", g[1])); if (g[4] != "1") Item(i, L.T("Oublier ce jeu"), () => Send("gamedel", g[1]));
            }
            if (main.Count == 0) m.Items.Add(new MenuItem { Header = L.T("Les jeux lancés apparaîtront ici"), IsEnabled = false }); m.IsOpen = true;
        }

        // Le compte choisi s'il n'y en a qu'un, sinon celui de l'onglet Jeux.
        static AccVm Solo() { var who = Picked(); return who.Count == 1 ? who[0] : Mine(); }

        // Lance ce jeu avec les comptes choisis. Aucun : demande lequel.
        static void Direct(UIElement b, string target)
        {
            if (Picked().Count > 0) { F<TextBox>("Place").Text = target; Launch(); return; } if (people.Count == 0) { F<TextBox>("Place").Text = target; return; }
            var m = Menu(b); m.Items.Add(new MenuItem { Header = L.T("Avec quel compte ?"), IsEnabled = false }); foreach (AccVm a in people) { var x = a; Item(m, x.Name + (x.Expired ? L.T("  (session expirée)") : x.Live ? L.T("  (en jeu)") : ""), () => { read = ""; Join(b, x, target, ""); }); } m.IsOpen = true;
        }

        // Petite question sous un bouton : Entrée valide, Échap annule.
        static void Ask(UIElement at, string title, string value, int max, Action<string> done)
        {
            var t = new TextBox { Style = (Style)win.FindResource("Field"), Text = value, MaxLength = max, Height = 36, Width = 280 }; t.SetResourceReference(Control.BackgroundProperty, "Raised"); t.SetResourceReference(Control.BorderBrushProperty, "Hair");
            var l = new TextBlock { Text = title, Style = (Style)win.FindResource("Dim"), Margin = new Thickness(0, 0, 0, 8) }; var s = new StackPanel(); s.Children.Add(l); s.Children.Add(t);
            var b = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(14), Child = s }; b.SetResourceReference(Border.BackgroundProperty, "Surface"); b.SetResourceReference(Border.BorderBrushProperty, "HairStrong");
            var p = new System.Windows.Controls.Primitives.Popup { PlacementTarget = at, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = b };
            t.PreviewKeyDown += (o, e) => { if (e.Key != Key.Enter && e.Key != Key.Escape) return; if (e.Key == Key.Enter) done(t.Text.Trim().Replace("\t", " ")); p.IsOpen = false; e.Handled = true; };
            p.Opened += delegate { t.Focus(); t.SelectAll(); }; p.IsOpen = true;
        }

        // ------------------------------------------------------------ jeux

        static readonly ObservableCollection<GameVm> titles = new ObservableCollection<GameVm>(); static ICollectionView titlesView, othersView;
        static readonly List<string[]> found = new List<string[]>(); static Action<string[][]> gotFriends; static string with = "";

        // Image prête à servir de fond. null si elle n'est pas encore là.
        public static Brush Picture(string file, int width)
        {
            if (!System.IO.File.Exists(file)) return null;
            try
            {
                var b = new System.Windows.Media.Imaging.BitmapImage(); b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile; b.DecodePixelWidth = width; b.UriSource = new Uri(file); b.EndInit(); b.Freeze();
                var i = new ImageBrush(b) { Stretch = Stretch.UniformToFill }; i.Freeze(); return i;
            }
            catch (NotSupportedException) { return null; }
            catch (System.IO.IOException) { return null; }
        }

        static void Library()
        {
            titlesView = CollectionViewSource.GetDefaultView(titles); titlesView.GroupDescriptions.Add(new PropertyGroupDescription("Section"));
            // Favoris et groupes d'un côté, le reste de l'autre : les jeux récents se glissent entre les deux.
            titlesView.Filter = o => ((GameVm)o).Rank < 2; othersView = new ListCollectionView(titles) { Filter = o => ((GameVm)o).Rank == 2 }; othersView.SortDescriptions.Add(new SortDescription("Order", ListSortDirection.Ascending)); F<ItemsControl>("Others").ItemsSource = othersView; Recalls();
            foreach (string k in new[] { "Rank", "Section", "Order" }) titlesView.SortDescriptions.Add(new SortDescription(k, ListSortDirection.Ascending));
            F<ItemsControl>("Titles").ItemsSource = titlesView; F<ItemsControl>("Results").ItemsSource = results; F<ItemsControl>("Servers").ItemsSource = servers;
            Hint("NewGame"); Hint("NewServer"); Hint("FindServer"); Sieve(); Circle();
            var box = F<TextBox>("NewGame"); look.Tick += delegate { look.Stop(); Seek(); };
            box.TextChanged += delegate { look.Stop(); look.Start(); };
            box.GotKeyboardFocus += delegate { if (box.Text.Trim() == "" && F<FrameworkElement>("Found").Visibility != Visibility.Visible) Seek(); };
            box.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { AddTyped(); e.Handled = true; } else if (e.Key == Key.Escape) { box.Text = ""; look.Stop(); Hush(); } };
            F<Button>("AddGame").Click += delegate { AddTyped(); }; F<Button>("FoundClose").Click += delegate { box.Text = ""; look.Stop(); Hush(); };
            Action add = () => { var t = F<TextBox>("NewServer"); string x = t.Text.Trim(); if (x == "") { t.Focus(); return; } var g = Target.Parse(x); if (g == null || !g.Private) { sheetSays = L.T("Ce n'est pas un lien de serveur privé."); SheetNote(); return; } sheetSays = null; Send("gameadd", x.Replace("\t", " "), sheetFor); t.Text = ""; F<TextBox>("FindServer").Text = ""; };
            F<TextBox>("NewServer").PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { add(); e.Handled = true; } }; F<Button>("AddServer").Click += delegate { add(); };
            F<Button>("SheetClose").Click += delegate { Shut(); }; F<Grid>("Sheet").MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == F<Grid>("Sheet")) Shut(); };
            win.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && sheet != null && !(Keyboard.FocusedElement is TextBox)) { Shut(); e.Handled = true; } };
            F<Button>("OpenRoblox").Click += delegate { var a = Mine(); if (a != null && a.Expired) Send("acclogin"); else Send("openroblox", a == null ? "" : a.Id); };
            foreach (string n in new[] { "With", "PalWith" }) { var w = F<Button>(n); w.Click += delegate { var m = Menu(w); foreach (AccVm a in people) { string id = a.Id; Item(m, (id == Me() ? "✓  " : "") + a.Name + (a.Expired ? L.T("  (session expirée)") : a.Live ? L.T("  (en jeu)") : ""), () => Use(id)); } if (people.Count == 0) Item(m, L.T("Ajouter un compte…"), () => { F<RadioButton>("Nav4").IsChecked = true; }); m.IsOpen = true; }; }
        }

        // Le compte avec lequel on rejoint, commun aux onglets Jeux et Amis.
        static DateTime withHeld;
        static void Use(string id) { with = id; withHeld = DateTime.UtcNow.AddMilliseconds(1200); Send("joinwith", id); if (F<FrameworkElement>("Page6").IsVisible) Call(); }

        // Le compte de l'onglet Jeux : celui choisi, sinon le premier dont la session marche.
        static string Me() { foreach (var a in people) if (a.Id == with) return with; foreach (var a in people) if (!a.Expired) return a.Id; return people.Count > 0 ? people[0].Id : ""; }
        static AccVm Mine() { string id = Me(); foreach (var a in people) if (a.Id == id) return a; return null; }

        static void Shelf(int faces)
        {
            var seen = new HashSet<string>(); bool move = false; int n = 0;
            foreach (var q in games)
            {
                if (q[4] != "1" || q[5] == "1") continue;
                seen.Add(q[1]); GameVm g = null; foreach (var x in titles) if (x.Target == q[1]) g = x;
                bool fresh = g == null; if (fresh) g = new GameVm(q[1]); bool m = g.Update(q, faces, n++); if (fresh) titles.Add(g); else move |= m;
            }
            for (int i = titles.Count - 1; i >= 0; i--) if (!seen.Contains(titles[i].Target)) titles.RemoveAt(i);
            if (move) { titlesView.Refresh(); othersView.Refresh(); } foreach (var f in results) f.Look(InShelf(f.Universe)); SheetNote();
            Head(); F<FrameworkElement>("NoTitle").Visibility = titles.Count == 0 && recents.Count + pinned.Count == 0 && F<FrameworkElement>("Found").Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
            Recall(faces); var me = Mine(); F<Button>("With").Content = me == null ? L.T("Aucun compte") : me.Name; F<TextBlock>("Message2").Text = me != null && !me.Free ? me.Name + L.T(" : ") + me.Status : message;
            F<Button>("PalWith").Content = F<Button>("With").Content; if (F<FrameworkElement>("Page6").IsVisible) { if ((me == null ? "" : me.Id) != circleFor) Call(); else RingNote(); }
        }

        static void Hint(string n) { var t = F<TextBox>(n); var h = F<TextBlock>(n + "Hint"); t.TextChanged += delegate { h.Visibility = t.Text == "" ? Visibility.Visible : Visibility.Collapsed; }; }
        static bool InShelf(string universe) { foreach (var g in titles) if (g.Universe == universe) return true; return false; }

        // ------------------------------------------------------------ chercher un jeu

        static readonly System.Windows.Threading.DispatcherTimer look = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        static readonly ObservableCollection<FoundVm> results = new ObservableCollection<FoundVm>(); static readonly List<string[]> hits = new List<string[]>(); static string query;

        // Un numéro ou un lien s'ajoute ; tout le reste est un nom à chercher.
        static bool Direct(string s) { var t = Target.Parse(s); return s != "" && (t == null ? s.IndexOf("roblox.com/", StringComparison.OrdinalIgnoreCase) >= 0 : t.User == ""); }

        static void Seek()
        {
            string s = F<TextBox>("NewGame").Text.Trim().Replace("\t", " "); if (Direct(s) || (s == "" && !F<TextBox>("NewGame").IsKeyboardFocused)) { Hush(); return; }
            query = s; F<TextBlock>("FoundTitle").Text = L.T("Recherche…"); F<FrameworkElement>("Found").Visibility = Visibility.Visible; F<FrameworkElement>("NoTitle").Visibility = Visibility.Collapsed; Send("gamesearch", s);
        }

        static void Hush() { query = null; results.Clear(); F<FrameworkElement>("Found").Visibility = Visibility.Collapsed; }

        static void AddTyped()
        {
            var t = F<TextBox>("NewGame"); string s = t.Text.Trim().Replace("\t", " "); look.Stop();
            if (s == "") { t.Focus(); return; }
            if (!Direct(s)) { Seek(); return; }
            Send("gameadd", s); t.Text = ""; look.Stop(); Hush();
        }

        static void Hits(string[][] got)
        {
            if (query == null || got.Length == 0 || got[0][1] != Cfg.Clean(query, 50)) return;
            F<TextBlock>("FoundTitle").Text = got[0][2] != "" ? got[0][2] : query == "" ? L.T("Les plus joués en ce moment") : L.T("Résultats pour « ") + query + L.T(" »");
            results.Clear(); foreach (var q in got) if (q[0] == "GF") { var f = new FoundVm(q); f.Look(InShelf(f.Universe)); results.Add(f); }
        }

        // ------------------------------------------------------------ carte d'un jeu

        static void Title(Button b, GameVm g, string what)
        {
            if (what == "join") { Join(b, g.Target, ""); return; }
            if (what == "star") { Send("gamestar", g.Target); return; }
            var m = Menu(b); Item(m, L.T("Serveurs privés…"), () => Sheet(g)); Item(m, L.T("Rejoindre un ami…"), () => Friends(b, g, Mine())); Rule(m);
            Item(m, g.Star ? L.T("Enlever des favoris") : L.T("Mettre en favori"), () => Send("gamestar", g.Target)); Item(m, g.Group == "" ? L.T("Mettre dans un groupe…") : L.T("Changer de groupe…"), () => Sort(b, g)); Rule(m);
            Item(m, L.T("Retirer"), () => Send("gamedrop", g.Target)); m.IsOpen = true;
        }

        static void Sort(Button b, GameVm g)
        {
            var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase); foreach (var x in titles) if (x.Group != "") names.Add(x.Group);
            Action fresh = () => Ask(b, L.T("Nom du groupe"), "", 30, s => { if (s != "") Send("gamegroup", g.Universe, s); }); if (names.Count == 0) { fresh(); return; }
            var m = Menu(b); foreach (string n in names) { string k = n; Item(m, (k == g.Group ? "✓  " : "") + k, () => Send("gamegroup", g.Universe, k)); }
            Rule(m); Item(m, L.T("Nouveau groupe…"), fresh); if (g.Group != "") Item(m, L.T("Sortir du groupe"), () => Send("gamegroup", g.Universe, "")); m.IsOpen = true;
        }

        // ------------------------------------------------------------ onglet Amis

        static readonly ObservableCollection<PalVm> circle = new ObservableCollection<PalVm>(); static ICollectionView circleView; static readonly List<string[]> ring = new List<string[]>();
        // circleFor : le compte dont les amis sont affichés.
        static string circleFor = "", circleSays; static DateTime circleAt; static bool circleReady, showOff;

        static void Circle()
        {
            circleView = CollectionViewSource.GetDefaultView(circle); circleView.GroupDescriptions.Add(new PropertyGroupDescription("Section")); circleView.SortDescriptions.Add(new SortDescription("Rank", ListSortDirection.Ascending));
            circleView.SortDescriptions.Add(new SortDescription("State", ListSortDirection.Descending)); circleView.SortDescriptions.Add(new SortDescription("Name", ListSortDirection.Ascending));
            var t = F<TextBox>("FindPal"); Hint("FindPal");
            circleView.Filter = o => { var p = (PalVm)o; string s = t.Text.Trim(); return s == "" ? showOff || p.Star || p.State > 0 : Has(p.Name, s) || Has(p.Display, s) || p.State == 2 && Has(p.Sub, s); };
            F<ItemsControl>("Circle").ItemsSource = circleView; t.TextChanged += delegate { circleView.Refresh(); RingNote(); };
            t.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { t.Text = ""; e.Handled = true; } };
            F<Button>("ShowOff").Click += delegate { showOff = !showOff; circleView.Refresh(); RingNote(); }; F<Button>("PalRefresh").Click += delegate { Call(true); };
            F<Button>("SheetJoin").Click += delegate { if (sheetPal != null) Join(F<Button>("SheetJoin"), "", sheetPal.Id); };
            // Tant que l'onglet est sous les yeux, l'état des amis reste à jour.
            var tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(90) }; tick.Tick += delegate { if (F<FrameworkElement>("Page6").IsVisible && win.IsActive && sheet == null) Call(); }; tick.Start();
        }

        // Va dans l'onglet Amis, avec ce compte. null : le compte déjà choisi.
        static void Visit(AccVm a) { if (a != null && a.Id != Me()) Use(a.Id); F<RadioButton>("Nav6").IsChecked = true; }

        // fresh : relire aussi la liste d'amis, pas seulement leur état.
        static void Call(bool fresh = false)
        {
            string id = Me(); if (id != circleFor) { circle.Clear(); circleFor = id; circleReady = false; } circleSays = null; circleAt = DateTime.UtcNow; if (id != "") Send("pals", id, fresh ? 1 : 0); RingNote();
        }

        static void Ring(string[][] got)
        {
            if (got.Length == 0 || got[0][1] != circleFor) return;
            circleReady = true; circleSays = got[0][2] != "" ? got[0][2] : null; var seen = new HashSet<string>(); var by = new Dictionary<string, PalVm>(); foreach (var p in circle) by[p.Id] = p; bool move = false;
            var list = F<ItemsControl>("Circle"); if (circle.Count == 0) list.ItemsSource = null; // premier remplissage : dessiné en une fois
            foreach (var q in got) if (q[0] == "AL") { PalVm p; seen.Add(q[1]); bool fresh = !by.TryGetValue(q[1], out p); if (fresh) p = new PalVm(q[1]); bool m = p.Update(q); if (fresh) circle.Add(p); else move |= m; }
            for (int i = circle.Count - 1; i >= 0; i--) if (!seen.Contains(circle[i].Id)) circle.RemoveAt(i);
            if (move) circleView.Refresh(); if (list.ItemsSource == null) list.ItemsSource = circleView; RingNote();
        }

        // Un message reste huit secondes, puis le compte des amis revient.
        static string shown = ""; static DateTime shownAt;
        static void RingNote()
        {
            if (message != shown) { shown = message; shownAt = DateTime.UtcNow; } else if (message != read && (DateTime.UtcNow - shownAt).TotalSeconds > 8) read = message;
            int play = 0, on = 0, off = 0; foreach (var p in circle) { if (p.State == 2) play++; else if (p.State == 1) on++; else if (!p.Star) off++; } string s = F<TextBox>("FindPal").Text.Trim(); var me = Mine();
            F<TextBlock>("PalCount").Text = me != null && !me.Free ? me.Name + L.T(" : ") + me.Status : message != read && message != "" ? message : circle.Count == 0 ? "" : play + L.T(" en jeu · ") + on + L.T(" en ligne · ") + circle.Count + (circle.Count > 1 ? L.T(" amis") : L.T(" ami"));
            string n = me == null ? L.T("Ajoute d'abord un compte dans l'onglet Comptes.") : circleSays ?? (!circleReady ? L.T("Recherche de tes amis…") : circle.Count == 0 ? L.T("Aucun ami sur ce compte.") : F<ItemsControl>("Circle").Items.Count > 0 ? "" : s != "" ? L.T("Aucun ami ne correspond à « ") + s + L.T(" ».") : L.T("Aucun ami connecté en ce moment."));
            var t = F<TextBlock>("PalNote"); t.Text = n; t.Visibility = n == "" ? Visibility.Collapsed : Visibility.Visible;
            var b = F<Button>("ShowOff"); b.Visibility = off > 0 && s == "" ? Visibility.Visible : Visibility.Collapsed; b.Content = showOff ? L.T("Masquer les amis hors ligne") : L.T("Voir les amis hors ligne (") + off + ")"; F<Button>("PalRefresh").IsEnabled = me != null;
        }

        static void Pal(Button b, PalVm p, string what)
        {
            if (what == "pstar") Send("palstar", circleFor, p.Id); else if (what == "pbell") { read = ""; if (p.Bell) Bells(b, p); else Send("palbell", circleFor, p.Id); } else if (what == "pjoin") { read = ""; Join(b, "", p.Id); } else if (what == "pal") Sheet("@" + p.Id, p.Name, L.T("Ses serveurs privés, tous jeux confondus"), p);
        }

        // Pour quels jeux la cloche sonne : tous, ou ceux cochés ici. Proposés : ceux déjà choisis, celui où il est, puis ceux de l'onglet Jeux.
        static void Bells(UIElement b, PalVm p)
        {
            var m = Menu(b); m.Items.Add(new MenuItem { Header = L.T("Me prévenir quand ") + p.Name + L.T(" joue à"), IsEnabled = false }); Item(m, (p.Only.Count == 0 ? "✓  " : "") + L.T("N'importe quel jeu"), () => Send("bellall", circleFor, p.Id));
            var had = new HashSet<string>(); Action<string, string> add = (u, n) => { if (u == "" || n == "" || !had.Add(u)) return; Item(m, (p.Only.ContainsKey(u) ? "✓  " : "") + n, () => Send("bellgame", circleFor, p.Id, u, n)); };
            foreach (var g in p.Only) add(g.Key, g.Value); if (p.State == 2) add(p.Universe, p.Sub); foreach (GameVm g in titlesView) add(g.Universe, g.Title); foreach (GameVm g in othersView) add(g.Universe, g.Title);
            if (p.Only.Count > 0) m.Items.Add(new MenuItem { Header = L.T("S'il cache son jeu, tu ne seras pas prévenu"), IsEnabled = false }); Rule(m); Item(m, L.T("Ne plus me prévenir"), () => Send("palbell", circleFor, p.Id)); m.IsOpen = true;
        }

        // ------------------------------------------------------------ volet des serveurs privés

        static PalVm sheetPal;

        static readonly ObservableCollection<ServerVm> servers = new ObservableCollection<ServerVm>(); static readonly List<string[]> rows = new List<string[]>();
        // sheet : le jeu affiché, ou « @ » et le numéro d'un ami. null : volet fermé.
        static string sheet; static string sheetFor = "", sheetSays; static bool sheetReady;

        static void Sheet(GameVm g) { Sheet(g.Universe, L.T("Serveurs privés"), g.Title, null); }

        static void Sheet(string key, string title, string sub, PalVm p)
        {
            sheetPal = p; F<TextBlock>("SheetTitle").Text = title; F<Button>("SheetJoin").Visibility = p != null && p.CanJoin ? Visibility.Visible : Visibility.Collapsed; F<FrameworkElement>("SheetAdd").Visibility = p == null ? Visibility.Visible : Visibility.Collapsed;
            var me = Mine(); sheet = key; sheetFor = me == null ? "" : me.Id; sheetSays = null; sheetReady = false; servers.Clear(); F<TextBox>("NewServer").Text = ""; F<TextBox>("FindServer").Text = "";
            F<TextBlock>("SheetSub").Text = sub + (me == null ? "" : L.T(" · avec ") + me.Name); F<Grid>("Sheet").Visibility = Visibility.Visible; Fade(F<FrameworkElement>("SheetBox")); SheetNote(); if (p == null) Send("servers", sheetFor, key); else Send("palservers", sheetFor, p.Id);
        }

        // Filtre la liste pendant la frappe. La fenêtre garde sa taille tant qu'une recherche est en cours.
        static void Sieve()
        {
            var t = F<TextBox>("FindServer"); var view = CollectionViewSource.GetDefaultView(servers); view.Filter = o => { string s = t.Text.Trim(); var v = (ServerVm)o; return s == "" || Has(v.Name, s) || Has(v.Sub, s); };
            t.TextChanged += delegate { var b = F<Border>("SheetBox"); if (t.Text == "") b.MinHeight = 0; else if (b.MinHeight == 0) b.MinHeight = b.ActualHeight; view.Refresh(); SheetNote(); };
            t.PreviewKeyDown += (s, e) => { if (e.Key != Key.Escape) return; if (t.Text == "") Shut(); else t.Text = ""; e.Handled = true; };
        }

        static void Shut() { sheet = null; servers.Clear(); F<Grid>("Sheet").Visibility = Visibility.Collapsed; }

        static void SheetNote()
        {
            if (sheet == null) return;
            string s = sheetSays ?? (!sheetReady ? L.T("Recherche des serveurs privés") + (sheetPal != null ? L.T(", jeu par jeu…") : L.T("…")) : servers.Count == 0 ? sheetPal != null ? L.T("Aucun serveur privé de ") + sheetPal.Name + L.T(" n'est ouvert à ce compte.") : L.T("Aucun serveur privé pour ce jeu. Colle un lien pour en ajouter un.") : F<ItemsControl>("Servers").Items.Count == 0 ? L.T("Aucun serveur ne correspond à « ") + F<TextBox>("FindServer").Text.Trim() + L.T(" ».") : ""); if (sheetSays == null && message != read && message != "" && sheetReady) s = message;
            var t = F<TextBlock>("SheetNote"); t.Text = s; t.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        static void Rows(string[][] got)
        {
            if (sheet == null || got.Length == 0 || got[0][1] != sheetFor || got[0][2] != sheet) return;
            sheetReady = got[0][4] != "1"; sheetSays = got[0][3] != "" ? got[0][3] : null; read = message; servers.Clear(); foreach (var q in got) if (q[0] == "PL") servers.Add(new ServerVm(q)); SheetNote();
        }

        static void Server(Button b, ServerVm v, string what)
        {
            string u = v.Universe, me = sheetFor, view = sheet != null && sheet.StartsWith("@", StringComparison.Ordinal) ? sheet : "";
            if (what == "spin") { Send("pin", me, u, v.Key, view); return; }
            if (what == "sstar") { Send("serverstar", me, u, v.Key, view); return; }
            if (what == "sjoin") { With(b, Mine(), a => Send("serverjoin", a, u, v.Key, 0), a => Send("serverjoin", a, u, v.Key, 1)); return; }
            var m = Menu(b); Item(m, v.Star ? L.T("Enlever des favoris") : L.T("Mettre en favori"), () => Send("serverstar", me, u, v.Key, view)); Item(m, L.T("Renommer…"), () => Ask(b, L.T("Nom du serveur (vide : nom d'origine)"), v.Name, 40, s => Send("servername", me, u, v.Key, s, view)));
            // La clé d'un serveur ajouté par lien est son lien complet.
            if (v.Link) { Item(m, L.T("Copier le lien"), () => v.Say(Copy(v.Key) ? L.T("Lien copié") : L.T("Copie impossible, réessaie"))); Rule(m); Item(m, L.T("Retirer"), () => Send("serverdrop", me, u, v.Key, view)); } m.IsOpen = true;
        }

        // Le presse-papiers peut être tenu un instant par une autre application.
        static bool Copy(string s) { try { Clipboard.SetDataObject(s, true); return true; } catch (System.Runtime.InteropServices.ExternalException) { return false; } }

        // friend : numéro de l'ami à suivre, vide pour rejoindre simplement le jeu.
        static void Join(UIElement at, string target, string friend) { Join(at, Mine(), target, friend); }
        static void Join(UIElement at, AccVm who, string target, string friend) { With(at, who, id => Send("join", id, target, friend, 0), id => Send("join", id, target, friend, 1)); }

        // Lance avec le compte choisi. S'il est déjà en jeu, demande avant de quitter sa partie.
        static void With(UIElement at, AccVm a, Action<string> go, Action<string> swap)
        {
            if (a == null) { Shut(); F<RadioButton>("Nav4").IsChecked = true; return; }
            if (a.Expired) { Send("acclogin"); return; }
            if (!a.Free) return;
            if (!a.Live) { go(a.Id); Shut(); return; }
            var m = Menu(at); m.Items.Add(new MenuItem { Header = a.Name + L.T(" est déjà en jeu"), IsEnabled = false }); Item(m, L.T("Quitter sa partie et rejoindre"), () => { swap(a.Id); Shut(); }); Item(m, L.T("Annuler"), () => { }); m.IsOpen = true;
        }

        // Bouton de l'onglet Comptes : les amis du compte coché. Rien de coché : celui de l'onglet Jeux. Plusieurs : demande lequel.
        static void Pals()
        {
            var who = Picked(); if (who.Count < 2) { Visit(who.Count == 1 ? who[0] : null); return; }
            var m = Menu(F<Button>("Pals")); m.Items.Add(new MenuItem { Header = L.T("Voir les amis de"), IsEnabled = false }); foreach (var a in who) { var x = a; Item(m, x.Name, () => Visit(x)); } m.IsOpen = true;
        }

        // Les amis en jeu, ceux du jeu dont on part devant.
        static void Friends(UIElement at, GameVm g, AccVm me)
        {
            if (me == null) { F<RadioButton>("Nav4").IsChecked = true; return; }
            var list = new StackPanel(); var head = new TextBlock { Text = L.T("Amis de ") + me.Name + L.T(" en jeu"), FontWeight = FontWeights.Medium, Margin = new Thickness(4, 0, 0, 10) }; head.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            var all = new StackPanel(); all.Children.Add(head); all.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 340, Content = list });
            var box = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(12), Width = 360, Child = all }; System.Windows.Documents.TextElement.SetFontWeight(box, FontWeights.Normal); box.SetResourceReference(Border.BackgroundProperty, "Surface"); box.SetResourceReference(Border.BorderBrushProperty, "HairStrong");
            var p = new System.Windows.Controls.Primitives.Popup { PlacementTarget = at, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = box };
            Action<string> say = s => { var t = new TextBlock { Text = s, Style = (Style)win.FindResource("Dim"), Margin = new Thickness(4, 2, 4, 6) }; list.Children.Add(t); };
            say(L.T("Recherche…"));
            gotFriends = got =>
            {
                if (got[0][1] != me.Id) return;
                list.Children.Clear(); if (got[0][2] != "") { say(got[0][2]); return; }
                var here = new List<string[]>(); var other = new List<string[]>(); foreach (var q in got) if (q[0] == "FL") (q[4] == g.Universe ? here : other).Add(q);
                other.Sort((x, y) => { int c = string.Compare(x[5], y[5], StringComparison.CurrentCultureIgnoreCase); return c != 0 ? c : string.Compare(x[2], y[2], StringComparison.CurrentCultureIgnoreCase); });
                if (here.Count == 0) say(L.T("Aucun ami dans ") + g.Title + L.T(" en ce moment."));
                foreach (var q in here) list.Children.Add(Friend(q, false, p, at, me));
                if (other.Count > 0) { say(L.T("Dans d'autres jeux")); foreach (var q in other) list.Children.Add(Friend(q, true, p, at, me)); }
                int hidden = int.Parse(got[0][3]); if (hidden > 0) say(hidden + (hidden > 1 ? L.T(" amis en jeu cachent leur partie.") : L.T(" ami en jeu cache sa partie.")));
            };
            p.Closed += delegate { gotFriends = null; }; p.IsOpen = true; Send("friends", me.Id);
        }

        static UIElement Friend(string[] q, bool where, System.Windows.Controls.Primitives.Popup p, UIElement at, AccVm me)
        {
            var g = new Grid { Margin = new Thickness(4, 0, 4, 8) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var face = new Ellipse { Width = 36, Height = 36, Margin = new Thickness(0, 0, 10, 0) }; var img = Picture(Roblox.FacePath(q[1]), 72); if (img != null) face.Fill = img; else face.SetResourceReference(Shape.FillProperty, "Raised"); g.Children.Add(face);
            var name = new TextBlock { Text = q[2], FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis }; name.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            var sub = new TextBlock { Text = where && q[5] != "" ? q[5] : q[3], Style = (Style)win.FindResource("Dim"), FontSize = 12, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; s.Children.Add(name); s.Children.Add(sub); Grid.SetColumn(s, 1); g.Children.Add(s);
            var b = new Button { Content = L.T("Rejoindre"), Style = (Style)win.FindResource("Pill"), Margin = new Thickness(10, 0, 0, 0), Tag = q[1] }; b.Click += delegate { p.IsOpen = false; win.Dispatcher.BeginInvoke((Action)(() => { read = ""; Join(at, me, "", q[1]); })); }; Grid.SetColumn(b, 2); g.Children.Add(b);
            return g;
        }

        // ------------------------------------------------------------ menus

        // Vrai pendant un clic droit : le menu s'ouvre sous la souris.
        static bool atMouse;
        static ContextMenu Menu(UIElement at)
        {
            return new ContextMenu { PlacementTarget = at, Placement = atMouse ? PlacementMode.MousePoint : PlacementMode.Bottom, Style = (Style)win.FindResource("Menu"), ItemContainerStyle = (Style)win.FindResource("MenuRow") };
        }

        static void PickCard(UIElement at, Action<CardVm> pick)
        {
            var m = Menu(at);
            foreach (var c in cards) { var x = c; var i = new MenuItem { Header = new TextBlock { Text = c.Name } }; i.Click += delegate { pick(x); }; m.Items.Add(i); }
            if (cards.Count == 0) m.Items.Add(new MenuItem { Header = L.T("Aucun compte ouvert"), IsEnabled = false });
            m.IsOpen = true;
        }

        static void PickWindow(UIElement at)
        {
            var m = Menu(at); var me = new WindowInteropHelper(win).Handle; var shell = Native.GetShellWindow();
            uint own = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            Native.EnumWindows((h, l) =>
            {
                int cloaked; string t = Native.Text(h);
                if (h == me || h == shell || t == "" || !Native.IsWindowVisible(h) || Native.Pid(h) == own || Engine.IsRoblox(h)) return true;
                if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                if ((Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64() & 0x80) != 0) return true;
                string exe = Native.ExeName(Native.Pid(h)); if (exe == System.IO.Path.GetFileName(Assembly.GetExecutingAssembly().Location)) return true;
                var i = new MenuItem { Header = new TextBlock { Text = (t.Length > 60 ? t.Substring(0, 57) + L.T("…") : t) + "   (" + exe + ")" } };
                i.Click += delegate { Send("add", h.ToInt64()); }; m.Items.Add(i); return true;
            }, IntPtr.Zero);
            m.IsOpen = true;
        }

        // ------------------------------------------------------------ thème

        static readonly Dictionary<System.Drawing.Color, Brush> paints = new Dictionary<System.Drawing.Color, Brush>();
        static Color Of(System.Drawing.Color c, byte a) { return Color.FromArgb(a, c.R, c.G, c.B); }
        public static Brush Paint(System.Drawing.Color c)
        {
            Brush b; if (paints.TryGetValue(c, out b)) return b;
            b = new SolidColorBrush(Of(c, c.A)); b.Freeze(); return paints[c] = b;
        }

        // Pose les couleurs du thème pour toute la fenêtre, menus et infobulles compris.
        static void Dress()
        {
            var r = Application.Current.Resources;
            foreach (var f in typeof(Palette).GetFields()) if (f.FieldType == typeof(System.Drawing.Color)) r[f.Name] = Paint((System.Drawing.Color)f.GetValue(Theme.P));
            ToneDress(); r["Shade"] = Paint(System.Drawing.Color.FromArgb(150, 0, 0, 0)); r["WarnSoft"] = Paint(System.Drawing.Color.FromArgb(38, Theme.P.Warn));
        }

        static void Change(int k)
        {
            Theme.Set(k); Dress(); BackInk();
            if (sky != null) for (int i = 0; i < sky.Children.Count; i++) ((Shape)sky.Children[i]).Fill = Ray(i);
            Redraw(win); SwatchMarks(); Arts(); Native.RoundCorners(new WindowInteropHelper(win).Handle); Wear();
        }

        // La lune et les anneaux se dessinent eux-mêmes : il faut le leur redemander.
        static void Redraw(DependencyObject o)
        {
            if (o is MoonView || o is Ring || o is Dial) ((UIElement)o).InvalidateVisual();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Redraw(VisualTreeHelper.GetChild(o, i));
        }

        // ------------------------------------------------------------ effets

        static void Go(int k)
        {
            Shut();
            foreach (int i in pages) F<FrameworkElement>("Page" + i).Visibility = i == k ? Visibility.Visible : Visibility.Collapsed;
            Fade(F<FrameworkElement>("Page" + k)); Follow(700); if (k == 6) { read = message; if (circleFor != Me() || (DateTime.UtcNow - circleAt).TotalSeconds > 15) Call(); else RingNote(); }
        }

        static void Fade(FrameworkElement e)
        {
            var t = new TranslateTransform(); e.RenderTransform = t;
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        static void Follow(int ms) { Walk(F<ItemsControl>("Cards"), ms); }
        static void Walk(DependencyObject o, int ms)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                var c = VisualTreeHelper.GetChild(o, i); var t = c as ThumbView;
                if (t != null) t.Follow(ms); else Walk(c, ms);
            }
        }

        static void Loop(FrameworkElement e, DependencyProperty p, double a, double b, double sec, double delay)
        {
            var d = new DoubleAnimation(a, b, TimeSpan.FromSeconds(sec)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Storyboard.SetTarget(d, e); Storyboard.SetTargetProperty(d, new PropertyPath(p));
            var s = new Storyboard { BeginTime = TimeSpan.FromSeconds(-delay) }; Timeline.SetDesiredFrameRate(s, 30); s.Children.Add(d); loops.Add(s);
        }

        static Brush Ray(int i)
        {
            var c = Tone; var g = new LinearGradientBrush(Color.FromArgb((byte)Math.Min(255, (51 - i * 14) * force / 100), c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90); g.Freeze(); return g;
        }

        static void Sky()
        {
            // Trois rayons en diagonale qui s'éteignent avant les cartes.
            sky = F<Canvas>("Sky"); double[,] at = { { 40, 150 }, { 270, 70 }, { 430, 210 } };
            for (int i = 0; i < 3; i++)
            {
                var e = new Rectangle { Width = at[i, 1], Height = 560, Fill = Ray(i), RenderTransform = new RotateTransform(38), Opacity = 0.8 }; sky.Children.Add(e);
                Canvas.SetTop(e, -140); double x = 420 + at[i, 0]; Canvas.SetLeft(e, x);
                Loop(e, Canvas.LeftProperty, x, x + 90 - i * 60, 16 + i * 5, i * 5); Loop(e, UIElement.OpacityProperty, 0.45, 1, 7 + i * 3, i * 4);
            }
            foreach (var s in loops) s.Begin(win, true);
            Loops(win.IsActive);
        }

        static void Loops(bool run)
        {
            run &= effects;
            foreach (var s in loops) if (run) s.Resume(win); else s.Pause(win);
            if (sky != null) sky.Visibility = effects && wornLook == 0 ? Visibility.Visible : Visibility.Collapsed; Breathe(run);
        }
    }
}
