using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace RobloxHub
{
    // Ce qui se dessine par-dessus une carte ou un visage : lumière du bord, néon, reflet, attente, réussite.
    class Halo : Adorner
    {
        public readonly string Kind; readonly double round; public RadialGradientBrush Spot; Brush fill; LinearGradientBrush turning; readonly RotateTransform turn = new RotateTransform(0, 0.5, 0.5); readonly TranslateTransform slide = new TranslateTransform(-1.2, 0);
        public static readonly DependencyProperty StepProperty = DependencyProperty.Register("Step", typeof(double), typeof(Halo), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Step { get { return (double)GetValue(StepProperty); } set { SetValue(StepProperty, value); } }

        public Halo(FrameworkElement at, string kind) : base(at)
        {
            Kind = kind; IsHitTestVisible = false; var b = at as Border; round = b == null ? 0 : b.CornerRadius.TopLeft; var on = Ui.Accent;
            if (kind == "bord")
            {
                Spot = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = 210, RadiusY = 210 }; Spot.GradientStops.Add(new GradientStop(Ui.Glow(on, 255), 0)); Spot.GradientStops.Add(new GradientStop(Ui.Glow(on, 110), 0.45)); Spot.GradientStops.Add(new GradientStop(Ui.Fade(on, 0), 1));
            }
            else if (kind == "neon")
            {
                var c = Ui.NeonColors; turning = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1), RelativeTransform = turn };
                turning.GradientStops.Add(new GradientStop(c[0], 0)); turning.GradientStops.Add(new GradientStop(c[1], 0.35)); turning.GradientStops.Add(new GradientStop(Ui.Fade(c[1], 40), 0.55)); turning.GradientStops.Add(new GradientStop(c[2], 1));
                Run(turn, RotateTransform.AngleProperty, 0, 360, 4, true);
            }
            else if (kind == "reflet")
            {
                var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.35), RelativeTransform = slide }; byte a = (byte)Math.Min(230, (Theme.Light ? 190 : 60) * Ui.Power);
                g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.30)); g.GradientStops.Add(new GradientStop(Color.FromArgb(a, 255, 255, 255), 0.5)); g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.70)); fill = g;
                var d = new DoubleAnimation(-1.2, 1.2, TimeSpan.FromSeconds(0.75)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; d.Completed += delegate { Leave(); }; slide.BeginAnimation(TranslateTransform.XProperty, d);
            }
            else if (kind == "attente") Run(this, StepProperty, 0, 360, 0.9, true);
            else { var d = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.5)); d.Completed += delegate { Leave(); }; BeginAnimation(StepProperty, d); } // « ok » et « rate »
        }

        static void Run(IAnimatable o, DependencyProperty p, double a, double b, double sec, bool ever) { var d = new DoubleAnimation(a, b, TimeSpan.FromSeconds(sec)); if (ever) d.RepeatBehavior = RepeatBehavior.Forever; Timeline.SetDesiredFrameRate(d, 30); o.BeginAnimation(p, d); }

        public void Leave() { turn.BeginAnimation(RotateTransform.AngleProperty, null); BeginAnimation(StepProperty, null); var l = Parent as AdornerLayer ?? AdornerLayer.GetAdornerLayer(AdornedElement); if (l != null) l.Remove(this); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = AdornedElement.RenderSize.Width, h = AdornedElement.RenderSize.Height; if (w < 4 || h < 4) return;
            if (Kind == "bord") { dc.DrawRoundedRectangle(null, new Pen(Spot, 1.6), new Rect(0.8, 0.8, w - 1.6, h - 1.6), round, round); return; }
            if (Kind == "neon")
            {
                foreach (var s in new[] { new[] { 9, 0.14 }, new[] { 5, 0.28 }, new[] { 2.0, 1 } }) { dc.PushOpacity(Math.Min(1, s[1] * Ui.Power)); dc.DrawRoundedRectangle(null, new Pen(turning, s[0]), new Rect(0.5, 0.5, w - 1, h - 1), round, round); dc.Pop(); }
                return;
            }
            if (Kind == "reflet") { dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), round, round)); dc.DrawRectangle(fill, null, new Rect(0, 0, w, h)); dc.Pop(); return; }
            var mid = new Point(w / 2, h / 2); double r = Math.Min(w, h) / 2;
            if (Kind == "attente")
            {
                var pen = new Pen(new SolidColorBrush(Ui.Accent), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; var g = new StreamGeometry(); r += 3; double a = Step * Math.PI / 180, z = a + Math.PI * 1.3;
                using (var c = g.Open()) { c.BeginFigure(new Point(mid.X + r * Math.Cos(a), mid.Y + r * Math.Sin(a)), false, false); c.ArcTo(new Point(mid.X + r * Math.Cos(z), mid.Y + r * Math.Sin(z)), new Size(r, r), 0, true, SweepDirection.Clockwise, true, false); }
                dc.DrawGeometry(null, pen, g); return;
            }
            // Le rond arrive, le signe se trace, puis tout s'efface.
            bool good = Kind == "ok"; double t = Step, pop = Math.Min(1, t / 0.16), line = Math.Max(0, Math.Min(1, (t - 0.12) / 0.2)), gone = t < 0.75 ? 1 : 1 - (t - 0.75) / 0.25; var tint = good ? Ui.Of2(Theme.P.On) : Ui.Of2(Theme.P.Alert);
            dc.PushOpacity(gone); dc.DrawEllipse(new SolidColorBrush(tint), null, mid, r * pop, r * pop); var ink = new Pen(new SolidColorBrush(Ui.Of2(Theme.P.Canvas)), Math.Max(2.4, r / 9)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            Action<double, double, double, double, double> seg = (x1, y1, x2, y2, k) => { if (k > 0) dc.DrawLine(ink, new Point(mid.X + x1 * r, mid.Y + y1 * r), new Point(mid.X + (x1 + (x2 - x1) * k) * r, mid.Y + (y1 + (y2 - y1) * k) * r)); };
            if (good) { seg(-0.38, 0.02, -0.1, 0.3, Math.Min(1, line * 2.5)); seg(-0.1, 0.3, 0.4, -0.26, Math.Max(0, (line - 0.4) / 0.6)); } else { seg(-0.3, -0.3, 0.3, 0.3, Math.Min(1, line * 2)); seg(0.3, -0.3, -0.3, 0.3, Math.Max(0, line * 2 - 1)); }
            dc.Pop();
        }
    }

    // Les styles : le fond et ce qui réagit à la souris. Classique n'ajoute rien. Tout est dessiné ici, sans image ni composant extérieur.
    static partial class Ui
    {
        const int Styles = 7;
        static string StyleName(int k) { return new[] { L.T("Classique"), L.T("Aurore"), L.T("Projecteur"), L.T("Points"), L.T("Néon"), L.T("Verre"), L.T("Cristal") }[k]; }
        static string StyleSays(int k) { return new[] { L.T("Le fond sobre d'origine."), L.T("Des voiles de lumière ondulent derrière les cartes."), L.T("Une lumière suit la souris et éclaire le bord des cartes."), L.T("Les points s'allument sous la souris. Un clic lance une onde."), L.T("Bords lumineux qui tournent sur la carte survolée ou choisie."), L.T("Cartes translucides sur des couleurs floues, avec un reflet au survol."), L.T("Le verre et les points réunis.") }[k]; }
        static int wornLook; static Grid decor; static readonly List<AnimationClock> breaths = new List<AnimationClock>(); static readonly List<Halo> halos = new List<Halo>();

        internal static Color Of2(System.Drawing.Color c) { return Color.FromArgb(255, c.R, c.G, c.B); }
        internal static Color Fade(Color c, int a) { return Color.FromArgb((byte)a, c.R, c.G, c.B); }
        // La même, selon la force choisie dans Réglages.
        internal static Color Glow(Color c, int a) { return Fade(c, Math.Min(255, a * force / 100)); } internal static double Power { get { return force / 100.0; } }
        static bool Day { get { return Theme.Light; } }
        internal static Color[] NeonColors { get { if (tone != "") { var p = Parts(Tone); double sat = Math.Max(0.6, p[1]), l = Day ? Math.Min(0.4, p[2]) : Math.Max(0.68, p[2]); return new[] { Tone, Hue(p[0] + 50, sat, l), Hue(p[0] + 100, sat, l) }; } return Day ? new[] { Color.FromRgb(14, 116, 144), Color.FromRgb(124, 58, 237), Color.FromRgb(190, 24, 93) } : new[] { Color.FromRgb(34, 211, 238), Color.FromRgb(167, 139, 250), Color.FromRgb(244, 114, 182) }; } }
        internal static Color Accent { get { return wornLook == 4 ? NeonColors[0] : Tone; } }

        // ------------------------------------------------------------ mise en place

        static void StylesSetup()
        {
            decor = F<Grid>("Decor"); var host = F<UniformGrid>("StylePick");
            for (int i = 0; i < Styles; i++) { int k = i; host.Children.Add(Sample("Style" + i, StyleName(i), StyleSays(i), i == wornLook, () => { wornLook = k; Wear(); F<TextBlock>("StyleNote").Text = StyleSays(k); LookKeep(); })); } F<TextBlock>("StyleNote").Text = StyleSays(wornLook);
            Arrangements(); win.Loaded += delegate { Arrange(false); Wear(); };
            win.PreviewMouseMove += (s, e) => Moved(e.GetPosition(decor));
            win.MouseLeave += delegate { over = false; if (lit != null) lit.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(350))); Hide("bord"); Hide("neon"); hovered = null; Swell(null); };
            win.MouseEnter += delegate { if (lit != null) lit.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200))); };
            win.PreviewMouseLeftButtonDown += (s, e) => { if (wornLook == 3 || wornLook == 6) Wave(e.GetPosition(decor)); };
            win.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => { if (over && e.VerticalChange != 0) Near(aim); }));
            foreach (int i in pages) F<RadioButton>("Nav" + i).Checked += delegate { Glide(true); if (wornLook != 0) win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Action)Cascade); };
            F<FrameworkElement>("Navs").SizeChanged += delegate { Glide(false); };
            var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; tick.Tick += delegate { if (wornLook != 0 && win.WindowState != WindowState.Minimized) Watchful(); }; tick.Start();
        }

        // Une vignette à choisir, avec son nom dessous. Le dessin est posé par Arts, et refait quand le thème change.
        static RadioButton Sample(string id, string name, string says, bool on, Action done)
        {
            var b = new RadioButton { Style = (Style)win.FindResource("Pick"), Name = id, Tag = name, ToolTip = says, GroupName = id.Substring(0, 5), IsChecked = on }; System.Windows.Automation.AutomationProperties.SetName(b, name); win.RegisterName(id, b); b.Checked += delegate { done(); }; return b;
        }

        static void Arts()
        {
            for (int i = 0; i < Styles; i++) { var b = F<RadioButton>("Style" + i); if (b != null) b.Content = StyleArt(i); } for (int i = 0; i < Layouts; i++) { var b = F<RadioButton>("Place" + i); if (b != null) b.Content = PlaceArt(i); }
        }

        static System.Windows.Shapes.Rectangle Bit(Canvas c, double x, double y, double w, double h, Brush f, double round = 2) { var r = new System.Windows.Shapes.Rectangle { Width = w, Height = h, Fill = f, RadiusX = round, RadiusY = round }; Canvas.SetLeft(r, x); Canvas.SetTop(r, y); c.Children.Add(r); return r; }
        static Brush Spot(Color c, int a) { var b = new RadialGradientBrush(Fade(c, a), Fade(c, 0)); b.Freeze(); return b; }

        // Le style en petit : son fond et deux cartes.
        static Viewbox StyleArt(int k)
        {
            var c = new Canvas { Width = 96, Height = 58, ClipToBounds = true }; var on = Tone; var n = NeonColors; Color blue = Color.FromRgb(56, 150, 248), violet = Color.FromRgb(150, 90, 250), pink = Color.FromRgb(236, 72, 153); Bit(c, 0, 0, 96, 58, Paint(Theme.P.Canvas), 0);
            if (k == 0) for (int i = 0; i < 2; i++) { var r = Bit(c, 52 + i * 20, -20, 12 - i * 4, 60, new LinearGradientBrush(Fade(on, 90), Fade(on, 0), 90), 0); r.RenderTransform = new RotateTransform(36); }
            if (k == 1) { Bit(c, -10, -22, 120, 44, Spot(on, 190), 0); Bit(c, 10, -6, 110, 40, Spot(blue, 130), 0); Bit(c, -20, 8, 100, 36, Spot(violet, 130), 0); }
            if (k == 2) Bit(c, 30, 0, 70, 70, Spot(Day ? on : Of2(Theme.P.Ink), 120), 0);
            if (k == 4) { Bit(c, -10, 24, 116, 30, Spot(n[1], 130), 0); for (int i = 0; i < 4; i++) Bit(c, 0, 40 + i * i * 2, 96, 0.8, new SolidColorBrush(Fade(n[2], 130)), 0); for (int i = -3; i < 4; i++) c.Children.Add(new Line { X1 = 48 + i * 6, Y1 = 40, X2 = 48 + i * 26, Y2 = 58, Stroke = new SolidColorBrush(Fade(n[2], 110)), StrokeThickness = 0.8 }); }
            if (k >= 5) { Bit(c, -24, 16, 74, 62, Spot(on, 190), 0); Bit(c, 22, -30, 74, 62, Spot(violet, 190), 0); Bit(c, 62, 14, 56, 56, Spot(pink, 150), 0); }
            if (k == 3 || k == 6) for (int x = 0; x < 12; x++) for (int y = 0; y < 7; y++) { double far = Math.Sqrt((x - 7.5) * (x - 7.5) + (y - 4) * (y - 4)); var d = new Ellipse { Width = far < 3 ? 2.2 : 1.2, Height = far < 3 ? 2.2 : 1.2, Fill = new SolidColorBrush(far < 3 ? on : Fade(Of2(Theme.P.Ink), 70)) }; Canvas.SetLeft(d, 4 + x * 8); Canvas.SetTop(d, 4 + y * 8); c.Children.Add(d); }
            Brush card = k >= 5 ? new SolidColorBrush(Day ? Color.FromArgb(170, 255, 255, 255) : Color.FromArgb(46, 255, 255, 255)) : Paint(Theme.P.Raised), edge = k == 4 ? Across(255) : k == 2 ? new LinearGradientBrush(Fade(on, 60), on, 45) : k >= 5 ? new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)) : Paint(Theme.P.Hair);
            for (int i = 0; i < 2; i++) { var r = Bit(c, 10 + i * 40, 18, 35, 24, card, 4); r.Stroke = i == 1 || k >= 5 ? edge : Paint(Theme.P.Hair); r.StrokeThickness = k == 4 && i == 1 ? 1.6 : 1; } return new Viewbox { Child = c };
        }

        // La disposition en petit : la couleur de l'app montre où sont les onglets.
        static Viewbox PlaceArt(int k)
        {
            var c = new Canvas { Width = 96, Height = 58, ClipToBounds = true }; Brush bar = Paint(Theme.P.Raised), dim = Paint(Theme.P.Hover), on = new SolidColorBrush(Tone); Bit(c, 0, 0, 96, 58, Paint(Theme.P.Canvas), 0); Action<double, double, double, double> grid = (x, y, w, h) => { double one = (w - 4) / 2; for (int i = 0; i < 2; i++) Bit(c, x + i * (one + 4), y, one, h, bar, 3); };
            if (k == 0) { Bit(c, 0, 0, 96, 11, bar, 0); Bit(c, 30, 3, 36, 5, on); grid(6, 17, 84, 20); Bit(c, 6, 42, 84, 11, bar, 3); }
            else if (k == 1) { Bit(c, 0, 0, 24, 58, bar, 0); Bit(c, 4, 12, 16, 5, on); for (int i = 1; i < 5; i++) Bit(c, 4, 12 + i * 8, 16, 4, dim); grid(30, 8, 60, 26); Bit(c, 30, 39, 60, 13, bar, 3); }
            else if (k == 2) { Bit(c, 24, 3, 48, 6, bar); grid(6, 14, 84, 24); Bit(c, 22, 44, 52, 11, bar, 4); Bit(c, 25, 46, 9, 7, on); for (int i = 1; i < 5; i++) Bit(c, 25 + i * 10, 47, 7, 5, dim); }
            else if (k == 3) { Bit(c, 0, 0, 10, 58, bar, 0); Bit(c, 2.5, 10, 5, 5, on); for (int i = 1; i < 5; i++) Bit(c, 2.5, 10 + i * 8, 5, 5, dim); grid(15, 8, 48, 24); Bit(c, 68, 8, 24, 44, bar, 3); }
            else if (k == 4) { Bit(c, 5, 3, 34, 5, on); grid(6, 13, 84, 24); Bit(c, 6, 42, 56, 12, bar, 3); Bit(c, 65, 42, 25, 12, dim, 3); }
            else { Bit(c, 4, 3, 18, 8, bar, 4); Bit(c, 28, 3, 40, 8, bar, 4); Bit(c, 31, 5, 12, 4, on); Bit(c, 74, 3, 18, 8, bar, 4); Bit(c, 4, 16, 22, 22, bar, 4); grid(30, 16, 62, 22); Bit(c, 4, 43, 88, 11, bar, 4); } return new Viewbox { Child = c };
        }

        static readonly string[] worn = { "Surface", "Raised", "Hair", "Hover", "HairStrong", "On", "Primary", "Pressed", "OnPrimary", "Canvas" };

        // Les pages, et ce qui les entoure : le haut, le côté, le dock.
        static IEnumerable<FrameworkElement> Zones() { foreach (int i in pages) yield return F<FrameworkElement>("Page" + i); foreach (string n in new[] { "Head", "Side", "DockHost" }) yield return F<FrameworkElement>(n); }

        // Retire tout, puis pose le style choisi. Aussi appelé quand le thème change.
        static void Wear()
        {
            if (decor == null) return;
            foreach (var c in breaths) c.Controller.Remove(); breaths.Clear(); decor.Children.Clear(); lit = null; wave = null; light = mask = null; Hide(null); hovered = null; busy.Clear();
            foreach (string n in worn) { win.Resources.Remove(n); foreach (var z in Zones()) z.Resources.Remove(n); }
            var nav = F<FrameworkElement>("Navs"); if (wornLook == 0) nav.Resources.Remove("Hover"); else nav.Resources["Hover"] = Brushes.Transparent;
            var g = F<Border>("Glider"); g.Visibility = wornLook == 0 ? Visibility.Collapsed : Visibility.Visible; if (wornLook == 4) g.Background = Across(60); else g.SetResourceReference(Border.BackgroundProperty, "Hover");
            win.Resources["StarBack"] = wornLook >= 5 ? new SolidColorBrush(Day ? Color.FromArgb(235, 255, 255, 255) : Color.FromArgb(190, 10, 12, 16)) : Paint(Theme.P.Raised); if (wornLook == 1) Aurora(); else if (wornLook == 2) Torch(); else if (wornLook == 3) Dots(); else if (wornLook == 4) Neon(); else if (wornLook == 5) Glass(); else if (wornLook == 6) { Glass(); Dots(false); }
            Loops(win.IsActive); Glide(false); Redraw(win); if (over) Chase(true);
        }

        // Le fond ne bouge que si la fenêtre est active et le réglage « Fond animé » allumé.
        static void Breathe(bool run)
        {
            if (decor == null) return; decor.Visibility = effects ? Visibility.Visible : Visibility.Collapsed;
            foreach (var c in breaths) if (run) c.Controller.Resume(); else c.Controller.Pause();
        }

        static void Breath(IAnimatable o, DependencyProperty p, double a, double b, double sec, double ahead)
        {
            var d = new DoubleAnimation(a, b, TimeSpan.FromSeconds(sec)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; Timeline.SetDesiredFrameRate(d, 30);
            var c = d.CreateClock(); o.ApplyAnimationClock(p, c); c.Controller.Begin(); c.Controller.Seek(TimeSpan.FromSeconds(ahead), TimeSeekOrigin.BeginTime); breaths.Add(c);
        }

        // Une teinte du thème, adoucie pour laisser voir le fond.
        static void Sheer(int surface, int raised)
        {
            foreach (int i in pages) { var r = F<FrameworkElement>("Page" + i).Resources; r["Surface"] = new SolidColorBrush(Fade(Of2(Theme.P.Surface), surface)); r["Raised"] = new SolidColorBrush(Fade(Of2(Theme.P.Raised), raised)); }
        }

        static Viewbox Scene(Canvas c) { c.Width = 1600; c.Height = 900; var v = new Viewbox { Stretch = Stretch.UniformToFill, Child = c }; decor.Children.Add(v); return v; }

        static LinearGradientBrush Across(int alpha) { var c = NeonColors; var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) }; for (int i = 0; i < 3; i++) g.GradientStops.Add(new GradientStop(Fade(c[i], alpha), i / 2.0)); g.Freeze(); return g; }

        // ------------------------------------------------------------ Aurore

        static void Aurora()
        {
            Sheer(215, 215); var c = new Canvas(); Scene(c); double k = Day ? 0.62 : 1;
            // Tout s'éteint vers le bas : les cartes restent sur un fond calme.
            var down = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; down.GradientStops.Add(new GradientStop(Colors.White, 0.1)); down.GradientStops.Add(new GradientStop(Fade(Colors.White, 110), 0.45)); down.GradientStops.Add(new GradientStop(Fade(Colors.White, 0), 0.85)); c.OpacityMask = down;
            c.Children.Add(new System.Windows.Shapes.Rectangle { Width = 1600, Height = 900, Fill = Brushes.Transparent }); // le masque prend toute la scène
            var tints = new[] { Tone, Color.FromRgb(56, 189, 248), Color.FromRgb(139, 92, 246) };
            for (int i = 0; i < 3; i++)
            {
                // Un voile : bas assez net, haut qui monte et s'éteint. Le flou est calculé une fois puis gardé, seul son déplacement est animé.
                const double w = 2600; double step = w / 3; var f = new PathFigure { StartPoint = new Point(0, 0), IsClosed = true }; f.Segments.Add(new LineSegment(new Point(w, 0), false)); f.Segments.Add(new LineSegment(new Point(w, 360), false));
                var low = new PolyBezierSegment(); for (int n = 2; n >= 0; n--) { double x = n * step, s = ((n + i) % 2 == 0 ? 1 : -1) * (70 - i * 12); low.Points.Add(new Point(x + step * 0.62, 360 + s)); low.Points.Add(new Point(x + step * 0.38, 360 + s)); low.Points.Add(new Point(x, 360)); } f.Segments.Add(low);
                var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; b.GradientStops.Add(new GradientStop(Fade(tints[i], 0), 0)); b.GradientStops.Add(new GradientStop(Glow(tints[i], (int)(62 * k)), 0.45)); b.GradientStops.Add(new GradientStop(Glow(tints[i], (int)(165 * k)), 0.8)); b.GradientStops.Add(new GradientStop(Fade(tints[i], 0), 1));
                // Les plis du rideau : des bandes verticales plus ou moins claires.
                var folds = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(210 + i * 70, 0), SpreadMethod = GradientSpreadMethod.Reflect }; folds.GradientStops.Add(new GradientStop(Fade(Colors.White, 255), 0)); folds.GradientStops.Add(new GradientStop(Fade(Colors.White, 130), 0.55)); folds.GradientStops.Add(new GradientStop(Fade(Colors.White, 215), 1));
                var move = new TranslateTransform(); var tall = new ScaleTransform(1, 1, 0, 0); var t = new TransformGroup(); t.Children.Add(tall); t.Children.Add(new RotateTransform(-5 + i * 4, 1300, 200)); t.Children.Add(move);
                var p = new System.Windows.Shapes.Path { Data = new PathGeometry(new[] { f }), Fill = b, OpacityMask = folds, Effect = new BlurEffect { Radius = 38, RenderingBias = RenderingBias.Performance }, CacheMode = new BitmapCache(0.35) };
                var holder = new Grid { RenderTransform = t }; holder.Children.Add(p); c.Children.Add(holder); Canvas.SetLeft(holder, -480 + i * 60); Canvas.SetTop(holder, new[] { -70, 60, 190 }[i]);
                Breath(move, TranslateTransform.XProperty, -190, 190, 15 + i * 5, i * 6); Breath(tall, ScaleTransform.ScaleYProperty, 0.8, 1.15, 9 + i * 3, i * 4); Breath(holder, UIElement.OpacityProperty, 0.55, 1, 7 + i * 2, i * 3);
            }
        }

        // ------------------------------------------------------------ Projecteur

        // aim : la souris. spot : où en est la lumière, qui la suit avec un léger retard.
        static Point aim, spot; static bool over, chasing; static RadialGradientBrush light, mask; static FrameworkElement lit; static System.Windows.Shapes.Rectangle wave;

        static RadialGradientBrush Round(double radius) { return new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = radius, RadiusY = radius }; }

        static void Torch()
        {
            Sheer(Day ? 190 : 165, Day ? 190 : 175); var on = Tone; var core = Day ? on : Of2(Theme.P.Ink);
            light = Round(430); light.GradientStops.Add(new GradientStop(Glow(core, Day ? 60 : 58), 0)); light.GradientStops.Add(new GradientStop(Glow(on, Day ? 34 : 40), 0.4)); light.GradientStops.Add(new GradientStop(Fade(on, 0), 1));
            lit = new System.Windows.Shapes.Rectangle { Fill = light, Opacity = over ? 1 : 0 }; decor.Children.Add(lit);
        }

        // ------------------------------------------------------------ Points

        static Brush Grain(Color c, double r) { var g = new GeometryDrawing(new SolidColorBrush(c), null, new EllipseGeometry(new Point(12, 12), r, r)); var b = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 24, 24), ViewboxUnits = BrushMappingMode.Absolute }; b.Freeze(); return b; }

        static void Dots(bool cards = true)
        {
            if (cards) Sheer(225, 225); decor.Children.Add(new System.Windows.Shapes.Rectangle { Fill = Grain(Glow(Of2(Theme.P.Ink), Day ? 46 : 38), 1.1) });
            mask = Round(190); mask.GradientStops.Add(new GradientStop(Colors.White, 0)); mask.GradientStops.Add(new GradientStop(Fade(Colors.White, 150), 0.45)); mask.GradientStops.Add(new GradientStop(Fade(Colors.White, 0), 1));
            lit = new System.Windows.Shapes.Rectangle { Fill = Grain(Glow(Tone, cards ? 205 : 165), cards ? 2.2 : 1.9), OpacityMask = mask, Opacity = over ? 1 : 0 }; decor.Children.Add(lit);
            wave = new System.Windows.Shapes.Rectangle { Fill = Grain(Tone, 2), Visibility = Visibility.Collapsed }; decor.Children.Add(wave);
        }

        // Un anneau de points s'allume depuis le clic et s'éloigne.
        static void Wave(Point p)
        {
            var w = wave; if (w == null || !effects) return; var m = Round(1); m.Center = m.GradientOrigin = p; foreach (var s in new[] { new[] { 0, 0.55 }, new[] { 230, 0.82 }, new[] { 0, 1.0 } }) m.GradientStops.Add(new GradientStop(Fade(Colors.White, (int)s[0]), s[1]));
            w.OpacityMask = m; w.Visibility = Visibility.Visible; var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var time = TimeSpan.FromSeconds(0.9); var d = new DoubleAnimation(1, 560, time) { EasingFunction = ease };
            d.Completed += delegate { if (w.OpacityMask == m) w.Visibility = Visibility.Collapsed; }; m.BeginAnimation(RadialGradientBrush.RadiusXProperty, d); m.BeginAnimation(RadialGradientBrush.RadiusYProperty, new DoubleAnimation(1, 560, time) { EasingFunction = ease }); w.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, time));
        }

        // ------------------------------------------------------------ Néon

        static void Neon()
        {
            Sheer(225, 225); var c = NeonColors; var r = win.Resources; r["On"] = new SolidColorBrush(c[0]); r["Primary"] = Across(255); r["Pressed"] = r["Primary"]; r["OnPrimary"] = new SolidColorBrush(Day ? Colors.White : Color.FromRgb(12, 6, 24)); r["Hair"] = new SolidColorBrush(Fade(c[1], Day ? 90 : 72)); r["HairStrong"] = new SolidColorBrush(Fade(c[1], 150));
            var s = new Canvas(); Scene(s); double y = 640; var lines = new GeometryGroup(); // grille qui file vers l'horizon
            for (int i = -14; i <= 14; i++) lines.Children.Add(new LineGeometry(new Point(800 + i * 26, y), new Point(800 + i * 210, 900))); for (int i = 0; i < 9; i++) { double at = y + 260 * Math.Pow(i / 8.0, 2.1); lines.Children.Add(new LineGeometry(new Point(0, at), new Point(1600, at))); }
            var fade = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, y), EndPoint = new Point(0, 900) }; fade.GradientStops.Add(new GradientStop(Glow(c[1], 30), 0)); fade.GradientStops.Add(new GradientStop(Glow(c[2], Day ? 90 : 120), 1));
            var floor = new System.Windows.Shapes.Path { Data = lines, Stroke = fade, StrokeThickness = 1.3, Clip = new RectangleGeometry(new Rect(0, y, 1600, 260)) }; s.Children.Add(floor);
            for (int i = 0; i < 3; i++)
            {
                var b = new RadialGradientBrush(); b.GradientStops.Add(new GradientStop(Glow(c[i], Day ? 60 : 80), 0)); b.GradientStops.Add(new GradientStop(Fade(c[i], 0), 1)); var m = new TranslateTransform();
                var e = new Ellipse { Width = 900, Height = i == 1 ? 300 : 210, Fill = b, RenderTransform = m }; s.Children.Add(e); Canvas.SetLeft(e, 20 + i * 330); Canvas.SetTop(e, y - (i == 1 ? 150 : 105)); Breath(m, TranslateTransform.XProperty, -130, 130, 11 + i * 4, i * 5); Breath(e, UIElement.OpacityProperty, 0.5, 1, 5 + i * 2, i * 2);
            }
        }

        // ------------------------------------------------------------ Verre

        static void Glass()
        {
            foreach (var z in Zones())
            {
                var r = z.Resources; if (!z.Name.StartsWith("Page", StringComparison.Ordinal)) r["Canvas"] = new SolidColorBrush(Color.FromArgb((byte)(Day ? 120 : 14), 255, 255, 255)); // Sur une image, le verre se teinte : sans cela, les textes se perdraient dedans.
                r["Surface"] = back != null ? new SolidColorBrush(Fade(Of2(Theme.P.Canvas), 150)) : new SolidColorBrush(Color.FromArgb((byte)(Day ? 150 : 18), 255, 255, 255)); r["Raised"] = back != null ? new SolidColorBrush(Fade(Of2(Theme.P.Canvas), 120)) : new SolidColorBrush(Color.FromArgb((byte)(Day ? 130 : 24), 255, 255, 255)); if (wornLook == 6 && back == null) { var tint = Day ? Color.FromArgb(214, 255, 255, 255) : Color.FromArgb(168, 24, 27, 36); r["Surface"] = new SolidColorBrush(tint); r["Raised"] = new SolidColorBrush(Day ? tint : Color.FromArgb(176, 36, 40, 52)); if (r.Contains("Canvas")) r["Canvas"] = r["Surface"]; } // les points restent derrière, sans gêner les textes
                if (back != null && r.Contains("Canvas")) r["Canvas"] = new SolidColorBrush(Fade(Of2(Theme.P.Canvas), 150)); r["Hover"] = new SolidColorBrush(Day ? Color.FromArgb(200, 255, 255, 255) : Color.FromArgb(52, 255, 255, 255));
                var h = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.35, 1) }; h.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(Day ? 255 : 105), 255, 255, 255), 0)); h.GradientStops.Add(new GradientStop(Day ? Color.FromArgb(38, 20, 30, 60) : Color.FromArgb(22, 255, 255, 255), 0.6)); h.GradientStops.Add(new GradientStop(Day ? Color.FromArgb(60, 20, 30, 60) : Color.FromArgb(48, 255, 255, 255), 1)); r["Hair"] = h;
            }
            var s = new Canvas(); Scene(s); var tints = new[] { Tone, Color.FromRgb(59, 130, 246), Color.FromRgb(168, 85, 247), Color.FromRgb(236, 72, 153) }; double[,] at = { { -160, 380, 900 }, { 900, -260, 980 }, { 260, -300, 820 }, { 980, 420, 860 } };
            for (int i = 0; i < 4; i++)
            {
                var b = new RadialGradientBrush(); int a = Math.Min(230, (Day ? 96 : 104) / (back != null ? 3 : 1) * force / 100); b.GradientStops.Add(new GradientStop(Fade(tints[i], a), 0)); b.GradientStops.Add(new GradientStop(Fade(tints[i], a * 6 / 10), 0.45)); b.GradientStops.Add(new GradientStop(Fade(tints[i], 0), 1)); var m = new TranslateTransform();
                var e = new Ellipse { Width = at[i, 2], Height = at[i, 2], Fill = b, RenderTransform = m }; s.Children.Add(e); Canvas.SetLeft(e, at[i, 0]); Canvas.SetTop(e, at[i, 1]); Breath(m, TranslateTransform.XProperty, -90, 90, 19 + i * 4, i * 7); Breath(m, TranslateTransform.YProperty, -60, 60, 23 + i * 3, i * 5);
            }
        }

        // ------------------------------------------------------------ autour de la souris

        // La lumière rattrape la souris, puis plus rien ne tourne jusqu'au prochain mouvement.
        static void Chase(bool go)
        {
            if (light == null && mask == null) return; if (go && !chasing) { chasing = true; CompositionTarget.Rendering += Step; }
        }

        static void Step(object o, EventArgs e)
        {
            var b = light ?? mask; double dx = aim.X - spot.X, dy = aim.Y - spot.Y; bool there = Math.Abs(dx) + Math.Abs(dy) < 0.6;
            spot = there || Math.Abs(dx) + Math.Abs(dy) > 900 ? aim : new Point(spot.X + dx * 0.2, spot.Y + dy * 0.2); if (b != null) b.Center = b.GradientOrigin = spot;
            if (there || b == null) { chasing = false; CompositionTarget.Rendering -= Step; }
        }

        static readonly Stopwatch since = Stopwatch.StartNew(); static double looked = -1, moved = -1; static readonly List<Border> shelf = new List<Border>(); static Border hovered;

        // Les cartes à l'écran : celles du volet ouvert par-dessus, sinon celles de la page.
        static List<Border> OnShow()
        {
            double now = since.Elapsed.TotalSeconds; if (looked >= 0 && now - looked < 0.4) return shelf; looked = now; shelf.Clear(); FrameworkElement root = null;
            foreach (string n in new[] { "Film", "Whats", "Stats", "Sheet" }) if (root == null && F<FrameworkElement>(n).IsVisible) root = F<FrameworkElement>(n);
            foreach (int i in pages) if (root == null && F<FrameworkElement>("Page" + i).IsVisible) root = F<FrameworkElement>("Page" + i); if (root != null) Gather(root); return shelf;
        }

        static void Gather(DependencyObject o)
        {
            var b = o as Border; if (b != null && b.ActualWidth >= 96 && b.ActualHeight >= 58 && b.CornerRadius.TopLeft >= 8 && b.BorderThickness.Left > 0) shelf.Add(b); var u = o as UIElement; if (u != null && !u.IsVisible) return;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Gather(VisualTreeHelper.GetChild(o, i));
        }

        // p : la souris, dans la fenêtre.
        static void Moved(Point p) { aim = p; over = true; Chase(true); Near(p); if (place == 2) Swell(p); }

        static void Near(Point mouse)
        {
            if (wornLook != 2 && wornLook < 4) return; double now = since.Elapsed.TotalSeconds; if (now - moved < 0.015) return; moved = now; Border hit = null; double least = double.MaxValue; var seen = new HashSet<Border>();
            foreach (var b in OnShow())
            {
                if (!b.IsVisible || !b.IsDescendantOf(win)) continue; var p = decor.TransformToVisual(b).Transform(mouse); double w = b.ActualWidth, h = b.ActualHeight;
                if (p.X >= 0 && p.Y >= 0 && p.X <= w && p.Y <= h && w * h < least) { least = w * h; hit = b; }
                if (wornLook != 2) continue; double dx = Math.Max(0, Math.Max(-p.X, p.X - w)), dy = Math.Max(0, Math.Max(-p.Y, p.Y - h)); if (dx * dx + dy * dy > 210 * 210) continue;
                seen.Add(b); var x = halos.Find(q => q.AdornedElement == b) ?? Put(b, "bord"); if (x != null) x.Spot.Center = x.Spot.GradientOrigin = p;
            }
            if (wornLook == 2) { foreach (var x in halos.FindAll(q => q.Kind == "bord" && !seen.Contains(q.AdornedElement as Border))) Drop(x); return; }
            if (hit == hovered) return; hovered = hit; if (wornLook >= 5 && hit != null) Put(hit, "reflet"); if (wornLook == 4) Ringed();
        }

        static Halo Put(FrameworkElement at, string kind)
        {
            var l = AdornerLayer.GetAdornerLayer(at); if (l == null) return null; var h = new Halo(at, kind); l.Add(h); if (kind == "bord" || kind == "neon" || kind == "attente") halos.Add(h); return h;
        }

        static void Drop(Halo h) { halos.Remove(h); h.Leave(); }
        static void Hide(string kind) { foreach (var h in halos.FindAll(q => kind == null || q.Kind == kind)) Drop(h); }

        // Néon : la carte survolée et les comptes choisis.
        static void Ringed()
        {
            var want = new HashSet<Border>(); foreach (var b in OnShow()) { if (!b.IsVisible) continue; var a = b.DataContext as AccVm; var c = b.DataContext as CardVm; if (b == hovered || a != null && a.Picked && (b.Tag as string) == "row" || c != null && c.Picked && (b.Tag as string) == "tile") want.Add(b); }
            foreach (var h in halos.FindAll(q => q.Kind == "neon" && !want.Contains(q.AdornedElement as Border))) Drop(h); foreach (var b in want) if (!halos.Exists(q => q.Kind == "neon" && q.AdornedElement == b)) Put(b, "neon");
        }

        // ------------------------------------------------------------ petits détails, communs aux nouveaux styles

        // Le fond de l'onglet choisi glisse jusqu'au suivant.
        static void Glide(bool move)
        {
            var g = F<Border>("Glider"); var box = F<FrameworkElement>("Navs"); RadioButton b = null; foreach (int i in pages) if (F<RadioButton>("Nav" + i).IsChecked == true) b = F<RadioButton>("Nav" + i); if (wornLook == 0 || b == null || b.ActualWidth < 1) return;
            var at = LayoutInformation.GetLayoutSlot(b); double x = at.X + b.Margin.Left, y = at.Y + b.Margin.Top, w = b.ActualWidth, h = b.ActualHeight; var t = g.RenderTransform as TranslateTransform; if (t == null || t.IsFrozen) g.RenderTransform = t = new TranslateTransform();
            var time = TimeSpan.FromMilliseconds(move ? 320 : 0); var ease = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut }; var calm = new CubicEase { EasingMode = EasingMode.EaseOut }; t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, time) { EasingFunction = ease }); t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, time) { EasingFunction = ease });
            if (double.IsNaN(g.Width)) { g.Width = w; g.Height = h; } g.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(w, time) { EasingFunction = calm }); g.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(h, time) { EasingFunction = calm });
        }

        // Les cartes d'une page arrivent l'une après l'autre.
        static void Cascade()
        {
            looked = -1; int n = 0; foreach (var c in OnShow().ToArray())
            {
                if (n >= 24) break; if (c.DataContext is CardVm || !c.RenderTransform.Value.IsIdentity) continue; var b = c; var t = new TranslateTransform(); b.RenderTransform = t; var at = TimeSpan.FromMilliseconds(n++ * 32); var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var o = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { BeginTime = at }; o.Completed += delegate { b.BeginAnimation(UIElement.OpacityProperty, null); b.Opacity = 1; if (b.RenderTransform == t) b.ClearValue(UIElement.RenderTransformProperty); };
                b.Opacity = 0; b.BeginAnimation(UIElement.OpacityProperty, o); t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(320)) { BeginTime = at, EasingFunction = ease });
            }
        }

        static readonly Dictionary<string, double> busy = new Dictionary<string, double>(); static int cheers;

        // Un compte qui s'ouvre : un arc tourne autour de sa photo, puis une coche sur sa fenêtre, ou une croix.
        static void Watchful()
        {
            if (wornLook == 4) Ringed();
            // La liste a pu recréer la photo pendant ce temps : l'ancien arc n'a plus lieu d'être.
            foreach (var h in halos.FindAll(q => q.Kind == "attente")) { var e = (FrameworkElement)h.AdornedElement; var x = e.DataContext as AccVm; if (x == null || x.Free || !e.IsVisible || !e.IsDescendantOf(win)) Drop(h); }
            if (!F<FrameworkElement>("Page4").IsVisible) return;
            foreach (AccVm a in people)
            {
                if (!a.Free) { busy[a.Id] = since.Elapsed.TotalSeconds; if (!halos.Exists(q => q.Kind == "attente" && ((FrameworkElement)q.AdornedElement).DataContext == a)) { var f = Seek(F<ItemsControl>("People"), a, "acc"); if (f != null) Put(f, "attente"); } continue; }
                double at; if (!busy.TryGetValue(a.Id, out at)) continue;
                if (a.Live) { CardVm c = null; foreach (var x in cards) if (x.Acc == a) c = x; if (c == null) continue; var r = Seek(F<ItemsControl>("Cards"), c, null); if (r == null || r.ActualWidth < 4) continue; busy.Remove(a.Id); if (Put(r, "ok") != null) cheers++; }
                else if (a.Light == Paint(Theme.P.Alert)) { busy.Remove(a.Id); var f = Seek(F<ItemsControl>("People"), a, "acc"); if (f != null) Put(f, "rate"); }
                else if (since.Elapsed.TotalSeconds - at > 10) busy.Remove(a.Id); // annulé : rien à montrer
            }
        }

        // tag : le bouton qui le porte. Sans : l'anneau du minuteur.
        static FrameworkElement Seek(DependencyObject o, object data, string tag)
        {
            var e = o as FrameworkElement; if (e != null && e.DataContext == data && (tag == null ? e is Ring : (e.Tag as string) == tag)) return e;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var r = Seek(VisualTreeHelper.GetChild(o, i), data, tag); if (r != null) return r; } return null;
        }

        // ------------------------------------------------------------ Statistiques

        static string rolled = ""; static bool growing;
        static void Roll(double total, int lost, double keys)
        {
            string now = statsPeriod + "|" + (int)(total / 60) + "|" + lost + "|" + keys; growing = wornLook != 0 && now != rolled; rolled = now; if (!growing) return; var w = Stopwatch.StartNew(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            Action<double> show = k => { F<TextBlock>("StatsTime").Text = StatsTime(k < 1 ? Math.Max(60, total * k) : total); F<TextBlock>("StatsCuts").Text = Math.Round(lost * k).ToString("N0", StatsCulture); F<TextBlock>("StatsKeys").Text = Math.Round(keys * k).ToString("N0", StatsCulture); };
            show(0); t.Tick += delegate { double k = Math.Min(1, w.Elapsed.TotalSeconds / 0.7); if (rolled != now) { t.Stop(); return; } show(1 - Math.Pow(1 - k, 3)); if (k >= 1) t.Stop(); }; t.Start();
        }

        static void Grow(FrameworkElement bar, int i)
        {
            if (!growing) return; var s = new ScaleTransform(1, 0); bar.RenderTransformOrigin = new Point(0.5, 1); bar.RenderTransform = s;
            s.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { BeginTime = TimeSpan.FromMilliseconds(i * 14), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
    }
}
