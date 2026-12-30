using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RobloxHub
{
    // Un cadran qu'on tourne : un curseur de Windows (clavier et lecteurs d'écran compris), dessiné en arc.
    public class Dial : Slider
    {
        public static readonly DependencyProperty ActiveProperty = DependencyProperty.Register("Active", typeof(bool), typeof(Dial), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));
        // Faux : le réglage est coupé, l'arc passe en gris.
        public bool Active { get { return (bool)GetValue(ActiveProperty); } set { SetValue(ActiveProperty, value); } }

        public Dial() { OverridesDefaultStyle = true; Template = null; IsSnapToTickEnabled = true; Cursor = Cursors.Hand; Focusable = true; }

        protected override void OnValueChanged(double a, double b) { base.OnValueChanged(a, b); InvalidateVisual(); }
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); Turn(e.GetPosition(this)); e.Handled = true; }
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) ReleaseMouseCapture(); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Turn(e.GetPosition(this)); }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { if (!IsKeyboardFocused) return; Value = Snap(Value, e.Delta > 0 ? 1 : -1); e.Handled = true; }

        // De 0 à 1 le long de l'arc, qui part en bas à gauche et finit en bas à droite.
        void Turn(Point p)
        {
            double a = Math.Atan2(p.Y - ActualHeight / 2, p.X - ActualWidth / 2) * 180 / Math.PI; a = (a - 135 + 720) % 360;
            // Dans le vide du bas : on reste du côté où l'on était, pour ne pas sauter d'un bout à l'autre.
            if (a > 270) a = Value > (Minimum + Maximum) / 2 ? 270 : 0;
            else if (IsMouseCaptured && Math.Abs(a / 270 - Part) > 0.6) return;
            Value = Snap(Minimum + (Maximum - Minimum) * a / 270, 0);
        }

        double Part { get { return Maximum <= Minimum ? 0 : (Value - Minimum) / (Maximum - Minimum); } }

        // Le cran le plus proche. step : ou celui d'après, ou celui d'avant.
        double Snap(double v, int step)
        {
            if (Ticks != null && Ticks.Count > 0)
            {
                int best = 0; for (int i = 1; i < Ticks.Count; i++) if (Math.Abs(Ticks[i] - v) < Math.Abs(Ticks[best] - v)) best = i;
                return Ticks[Math.Max(0, Math.Min(Ticks.Count - 1, best + step))];
            }
            double t = TickFrequency <= 0 ? 1 : TickFrequency; return Math.Max(Minimum, Math.Min(Maximum, Minimum + Math.Round((v - Minimum) / t + step) * t));
        }

        protected override void OnRender(DrawingContext dc)
        {
            double n = Math.Min(ActualWidth, ActualHeight); if (n < 20) return;
            var c = new Point(ActualWidth / 2, ActualHeight / 2); double r = n / 2 - 9;
            dc.DrawEllipse(Brushes.Transparent, null, c, n / 2, n / 2); // toute la surface se saisit
            Arc(dc, c, r, 0, 1, TryFindResource("Hover") as Brush); double v = Math.Max(0, Math.Min(1, Part));
            if (v > 0.002) Arc(dc, c, r, 0, v, TryFindResource(Active ? "On" : "Mute") as Brush);
            var k = At(c, r, v); if (IsKeyboardFocused) dc.DrawEllipse(null, new Pen(TryFindResource("Ink") as Brush, 1.5), k, 11, 11);
            dc.DrawEllipse(TryFindResource("Ink") as Brush, null, k, 7, 7);
        }

        static Point At(Point c, double r, double v) { double a = (135 + 270 * v) * Math.PI / 180; return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)); }

        static void Arc(DrawingContext dc, Point c, double r, double from, double to, Brush b)
        {
            var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(At(c, r, from), false, false); x.ArcTo(At(c, r, to), new Size(r, r), 0, (to - from) * 270 > 180, SweepDirection.Clockwise, true, false); }
            dc.DrawGeometry(null, new Pen(b, 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }
    }

    // Des tuiles de même largeur qui remplissent la ligne, sans jamais devenir énormes.
    public class Stage : Panel
    {
        const double Small = 236, Big = 320;
        double Cell(double w, out int cols)
        {
            int n = Math.Max(1, InternalChildren.Count); if (double.IsInfinity(w) || w <= 0) { cols = n; return Big; }
            cols = Math.Max((int)Math.Ceiling(w / Big), Math.Min(n, Math.Max(1, (int)(w / Small)))); return Math.Floor(w / cols);
        }
        protected override Size MeasureOverride(Size s)
        {
            int cols; double w = Cell(s.Width, out cols), h = 0, row = 0; int k = 0;
            foreach (UIElement e in InternalChildren) { e.Measure(new Size(w, double.PositiveInfinity)); row = Math.Max(row, e.DesiredSize.Height); if (++k % cols == 0) { h += row; row = 0; } }
            return new Size(double.IsInfinity(s.Width) ? w * cols : s.Width, h + row);
        }
        protected override Size ArrangeOverride(Size s)
        {
            int cols; double w = Cell(s.Width, out cols), y = 0; var l = InternalChildren;
            for (int i = 0; i < l.Count; i += cols) { double row = 0; for (int j = i; j < l.Count && j < i + cols; j++) row = Math.Max(row, l[j].DesiredSize.Height); for (int j = i; j < l.Count && j < i + cols; j++) l[j].Arrange(new Rect((j - i) * w, y, w, row)); y += row; }
            return s;
        }
    }

    // Garde la forme d'un écran.
    public class Wide : Decorator
    {
        protected override Size MeasureOverride(Size s) { double w = double.IsInfinity(s.Width) ? 320 : s.Width; var z = new Size(w, Math.Round(w * 9 / 16)); if (Child != null) Child.Measure(z); return z; }
        protected override Size ArrangeOverride(Size s) { if (Child != null) Child.Arrange(new Rect(s)); return s; }
    }

    public class TeamVm { public string Name { get; set; } public string Target, Place; public string[] Ids; public string Count { get { return Ids.Length.ToString(); } } public string Tip { get; set; } }
    public class PastVm { public string Key; public string Name { get; set; } public string Sub { get; set; } }

    // Le tableau de bord de l'onglet Comptes, la sélection, les équipes et les dernières parties.
    static partial class Ui
    {
        // ------------------------------------------------------------ sélection

        static List<CardVm> Tiles() { var l = new List<CardVm>(); foreach (var c in cards) if (c.Picked) l.Add(c); return l; }
        static CardVm CardOf(AccVm a) { foreach (var c in cards) if (c.Acc == a) return c; return null; }

        static void Clear() { foreach (var a in people) a.Picked = false; foreach (var c in cards) c.Picked = false; }

        // Un clic choisit celui-là seulement ; avec Ctrl, il s'ajoute ou s'enlève. Recliquer le seul choisi l'enlève.
        static void Pick(AccVm a, CardVm c)
        {
            bool was = a != null ? a.Picked : c.Picked, more = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
            if (!more) { int n = 0; foreach (var x in people) if (x.Picked) n++; foreach (var x in cards) if (x.Acc == null && x.Picked) n++; if (n > 1) was = false; Clear(); }
            if (a != null) a.Picked = !was; else c.Picked = !was;
        }

        // ------------------------------------------------------------ tableau de bord

        static readonly DoubleCollection fpsTicks = Notches(); const int Endless = 2030;
        static DoubleCollection Notches() { var t = new DoubleCollection { 1 }; for (int v = 30; v < Cfg.MaxCap; v += 30) t.Add(v); t.Add(Cfg.MaxCap); t.Add(Endless); return t; }

        // Les valeurs montrées, et jusqu'à quand celles que l'on vient de changer priment sur l'état du moteur.
        static readonly Dictionary<string, double> pose = new Dictionary<string, double>(); static readonly Dictionary<string, DateTime> kept = new Dictionary<string, DateTime>();
        static string deckFor = "", deckIds = "", pastFor = ""; static bool decking; static int generalMode, generalCap = 240;
        static readonly ObservableCollection<PastVm> pasts = new ObservableCollection<PastVm>(); static readonly List<string[]> trail = new List<string[]>();

        static double Now(string k, double live) { DateTime t; if (kept.TryGetValue(k, out t) && DateTime.UtcNow < t) return pose[k]; return pose[k] = live; }
        static void Choose(string k, double v, object wire) { pose[k] = v; kept[k] = DateTime.UtcNow.AddMilliseconds(1200); Send("opt", deckIds, k, wire); Deck(); }

        static void DeckSetup()
        {
            F<ItemsControl>("Pasts").ItemsSource = pasts; F<Dial>("DialFps").Ticks = fpsTicks;
            F<Dial>("DialAfk").ValueChanged += (o, e) => { if (!decking) Choose("min", e.NewValue, Duration.Wire(e.NewValue)); };
            F<Dial>("DialRemind").ValueChanged += (o, e) => { if (!decking) Choose("remind", e.NewValue, (int)e.NewValue); };
            F<Dial>("DialFps").ValueChanged += (o, e) => { if (!decking) Fps((int)e.NewValue); };
            Typed("BoxAfk", s => { var m = Duration.Parse(s, false); if (!m.HasValue) return false; double v = Duration.Snap(m.Value, Cfg.MinInterval, Cfg.MaxInterval); Choose("min", v, Duration.Wire(v)); return true; });
            Typed("BoxRemind", s => { var m = Duration.Parse(s, true); if (!m.HasValue) return false; int v = (int)Math.Max(1, Math.Min(Cfg.MaxRemind, Math.Ceiling(m.Value))); Choose("remind", v, v); return true; });
            Typed("BoxFps", s => { int v; if (s == "∞") { Fps(Endless); return true; } if (!int.TryParse(s, out v)) return false; Fps(Math.Max(1, Math.Min(Cfg.MaxCap, v))); return true; });
            for (int i = 0; i < 3; i++) { int k = i; F<RadioButton>("Mode" + i).Checked += delegate { if (!decking) Choose("mode", k, k); }; }
            F<Button>("BtnAfk").Click += delegate { bool on = pose["on"] == 0; Choose("on", on ? 1 : 0, on ? 1 : 0); };
            F<Button>("BtnRemind").Click += delegate { bool run = Ringing(); foreach (var c in Tiles()) Send("remind", c.Id, run ? 0 : (int)pose["remind"]); };
            F<Button>("BtnFps").Click += delegate { if (pose["fps"] != 0) Choose("fps", 0, 0); else Fps(generalMode == 2 ? Endless : generalMode == 1 ? generalCap : 240); };
            F<Button>("DeckMute").Click += delegate { bool m = pose["mute"] == 0; Choose("mute", m ? 1 : 0, m ? 1 : 0); };
            F<Button>("DeckGo").Click += delegate { Forward(); };
            F<Button>("DeckMore").Click += delegate { var b = F<Button>("DeckMore"); var l = Subjects(); var t = Tiles(); if (l.Count + Strays(t) != 1) Crowd(b, l, t); else if (l.Count == 1) Person(b, l[0], "more"); else Tile(b, t[0]); };
            F<Button>("DeckApply").Click += delegate { Apply(F<Button>("DeckApply"), Subjects().FindAll(a => a.Stale)); };
        }

        static void Fps(int v) { int own = v >= Endless ? -1 : v; Choose("fps", own, own); }

        // Case à valeur exacte : Entrée ou un clic ailleurs valide, Échap annule.
        static void Typed(string name, Func<string, bool> take)
        {
            var t = F<TextBox>(name); bool dirty = false; Action leave = () => { if (dirty) { dirty = false; if (!take(t.Text.Trim())) Shake(t); } Deck(); };
            t.TextChanged += delegate { if (t.IsKeyboardFocused) dirty = true; }; t.GotKeyboardFocus += delegate { dirty = false; t.Dispatcher.BeginInvoke((Action)t.SelectAll); }; t.LostKeyboardFocus += delegate { leave(); };
            t.PreviewKeyDown += (o, e) => { if (e.Key != Key.Enter && e.Key != Key.Escape) return; if (e.Key == Key.Escape) dirty = false; Keyboard.ClearFocus(); e.Handled = true; };
        }

        static List<AccVm> Subjects() { var l = new List<AccVm>(); foreach (var a in people) if (a.Picked) l.Add(a); l.Sort((a, b) => a.Live != b.Live ? (a.Live ? -1 : 1) : a.Order.CompareTo(b.Order)); return l; }
        static int Strays(List<CardVm> t) { int n = 0; foreach (var c in t) if (c.Acc == null) n++; return n; }
        static bool Ringing() { foreach (var c in Tiles()) if (c.RemindOn) return true; return false; }

        // Remet tout le tableau de bord à jour. Les valeurs montrées sont celles du premier choisi.
        static void Deck()
        {
            var who = Subjects(); var tiles = Tiles(); var ids = new List<string>(); foreach (var a in who) ids.Add(a.Id); foreach (var c in tiles) if (c.Acc == null) ids.Add("#" + c.Id);
            var deck = F<FrameworkElement>("Deck"); bool any = ids.Count > 0; deckIds = string.Join(",", ids);
            if (any && deck.Visibility != Visibility.Visible) { deck.Visibility = Visibility.Visible; Fade(deck); Follow(500); } else if (!any && deck.Visibility == Visibility.Visible) { deck.Visibility = Visibility.Collapsed; Follow(300); }
            F<FrameworkElement>("DeckHint").Visibility = !any && people.Count + cards.Count > 0 ? Visibility.Visible : Visibility.Collapsed; if (deckIds != deckFor) { deckFor = deckIds; kept.Clear(); }
            var lead = who.Count > 0 ? who[0] : null; var tile = lead != null ? CardOf(lead) : tiles.Count > 0 ? tiles[0] : null; string solo = who.Count == 1 && ids.Count == 1 ? lead.Id : "";
            if (solo != pastFor) { pastFor = solo; pasts.Clear(); if (solo != "") Send("past", solo); } Trail(ids.Count); if (!any) return;

            bool on = Now("on", (lead != null ? lead.On : tile.Enabled) ? 1 : 0) == 1; double min = Now("min", lead != null ? lead.Every : tile.Interval), remind = Now("remind", lead != null ? lead.Remind : tile.Remind);
            int mode = (int)Now("mode", lead != null ? lead.Mode : tile.M2 ? 2 : tile.M1 ? 1 : 0), fps = (int)Now("fps", lead == null ? 0 : lead.Fps); bool mute = Now("mute", (lead != null ? lead.Mute : tile.Mute) ? 1 : 0) == 1;
            string name = ids.Count > 1 ? ids.Count + L.T(" choisis") : lead != null ? lead.Name : tile.Name; bool was = decking; decking = true;
            try
            {
                F<TextBlock>("DeckName").Text = name; var all = new List<string>(); foreach (var a in who) all.Add(a.Name); foreach (var c in tiles) if (c.Acc == null) all.Add(c.Name);
                F<TextBlock>("DeckSub").Text = ids.Count > 1 ? string.Join(", ", all) : lead == null ? tile.Status : lead.Live && tile != null ? tile.Line : lead.HasShort ? lead.Short : L.T("Pas lancé"); F<TextBlock>("DeckSub").ToolTip = ids.Count > 1 ? string.Join("\n", all) : null;
                F<TextBlock>("DeckLetter").Text = ids.Count > 1 ? ids.Count.ToString() : name == "" ? "" : name.Substring(0, 1).ToUpperInvariant(); F<Ellipse>("DeckFace").Fill = ids.Count > 1 || lead == null ? Brushes.Transparent : lead.Face;
                F<RadioButton>("Mode" + mode).IsChecked = true; F<TextBlock>("DeckSound").Text = mute ? "\uE74F" : "\uE767"; var mb = F<Button>("DeckMute"); mb.ToolTip = mute ? L.T("Rendre le son") : L.T("Couper le son"); System.Windows.Automation.AutomationProperties.SetName(mb, (string)mb.ToolTip);
                Turn("DialAfk", "BoxAfk", Math.Min(Cfg.MaxSlide, min), Duration.Text(min), on); Word("BtnAfk", on ? L.T("Activé") : L.T("Coupé"), on);
                double left = -1; foreach (var c in tiles) if (c.RemindOn) left = left < 0 ? c.Left : Math.Min(left, c.Left);
                Turn("DialRemind", "BoxRemind", Math.Max(5, Math.Min(240, remind)), Duration.Text(remind), left >= 0); F<TextBlock>("RemindTitle").Text = left < 0 ? L.T("Rappel") : left < 1 ? L.T("C'est l'heure !") : L.T("Dans ") + Look.Clock(left);
                var rb = Word("BtnRemind", left >= 0 ? L.T("Arrêter") : L.T("Démarrer"), left >= 0); rb.IsEnabled = tiles.Count > 0; rb.ToolTip = tiles.Count > 0 ? null : L.T("Lance d'abord le compte"); ToolTipService.SetShowOnDisabled(rb, true);
                int shown = fps < 0 ? Endless : fps > 0 ? fps : generalMode == 2 ? Endless : generalMode == 1 ? generalCap : 240; F<FrameworkElement>("FpsPart").Visibility = lead == null ? Visibility.Collapsed : Visibility.Visible;
                Turn("DialFps", "BoxFps", Math.Min(Endless, shown), shown >= Endless ? "∞" : shown.ToString(), fps != 0); var fb = Word("BtnFps", fps < 0 ? L.T("Sans limite") : fps > 0 ? L.T("Pour ce compte") : L.T("Comme Réglages"), fps != 0); fb.ToolTip = fps != 0 ? L.T("Clique pour reprendre la limite de l'onglet Réglages") : L.T("Clique pour donner sa propre limite à ce compte");
            }
            finally { decking = was; }
            Steer(who, tiles); Remark(who, min, on);
        }

        static void Turn(string dial, string box, double v, string text, bool on)
        {
            var d = F<Dial>(dial); if (!d.IsMouseCaptured && Math.Abs(d.Value - v) > 0.001) d.Value = v; d.Active = on; var t = F<TextBox>(box); if (!t.IsKeyboardFocused && t.Text != text) t.Text = text; t.FontSize = text == "∞" ? 26 : text.Length > 8 ? 13 : text.Length > 6 ? 15 : 17;
        }

        static Button Word(string n, string text, bool on) { var b = F<Button>(n); if (!Equals(b.Content, text)) b.Content = text; b.SetResourceReference(Control.ForegroundProperty, on ? "On" : "Ink"); return b; }

        static int Idle(List<AccVm> l) { int n = 0; foreach (var a in l) if (!a.Live && a.Free && !a.Expired) n++; return n; }

        // Le bouton principal du tableau de bord.
        static void Steer(List<AccVm> who, List<CardVm> tiles)
        {
            var b = F<Button>("DeckGo"); int rest = Idle(who); string t;
            if (who.Count == 0) t = L.T("Ouvrir"); else if (who.Count == 1) t = !who[0].Free ? L.T("Annuler") : who[0].Live ? L.T("Ouvrir") : who[0].Expired ? L.T("Reconnecter") : L.T("Lancer"); else t = rest > 0 ? L.T("Lancer (") + rest + ")" : L.T("Déjà en jeu");
            if (!Equals(b.Content, t)) b.Content = t; b.IsEnabled = t != L.T("Déjà en jeu");
        }

        static void Forward()
        {
            var who = Subjects(); var tiles = Tiles(); read = "";
            if (who.Count == 0) { foreach (var c in tiles) Send("open", c.Id); return; }
            if (who.Count == 1) { Person(F<Button>("DeckGo"), who[0], "acc"); return; }
            Start(who.FindAll(a => !a.Live && a.Free && !a.Expired));
        }

        // Une ligne en bas, seulement quand il y a quelque chose d'utile à dire.
        static void Remark(List<AccVm> who, double min, bool on)
        {
            var old = who.FindAll(a => a.Stale); string busy = null; foreach (var a in who) if (!a.Free) busy = a.Name + L.T(" : ") + a.Status;
            string s = on && min > 19.5 ? L.T("Attention : Roblox déconnecte après 20 min sans activité. Reste à 19 min ou moins.") : old.Count > 0 && busy == null ? (old.Count == 1 ? old[0].Name + L.T(" est ouvert") : old.Count + L.T(" comptes sont ouverts")) + L.T(" avec l'ancienne limite de FPS.") : "";
            var t = F<TextBlock>("DeckNote"); t.Text = s; t.SetResourceReference(TextBlock.ForegroundProperty, on && min > 19.5 ? "Warn" : "Mute"); F<Button>("DeckApply").Visibility = old.Count > 0 && busy == null ? Visibility.Visible : Visibility.Collapsed;
            F<FrameworkElement>("DeckFoot").Visibility = s != "" ? Visibility.Visible : Visibility.Collapsed;
        }

        // ------------------------------------------------------------ dernières parties

        static void Trail(int count)
        {
            var t = F<TextBlock>("NoPast"); string s = count > 1 ? L.T("Choisis un seul compte pour voir ses dernières parties.") : pastFor == "" ? L.T("Pas d'historique pour une fenêtre sans compte.") : pasts.Count == 0 ? L.T("Les prochaines parties de ce compte apparaîtront ici.") : "";
            t.Text = s; t.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        static void Trails(string[][] got)
        {
            if (got.Length == 0 || got[0][1] != pastFor) return; pasts.Clear(); foreach (var q in got) if (q[0] == "VL") pasts.Add(new PastVm { Key = q[1], Name = q[2], Sub = q[3] }); Trail(1);
        }

        static void Back(Button b, PastVm p) { AccVm a = null; foreach (var x in people) if (x.Id == pastFor) a = x; if (a == null) return; read = ""; With(b, a, id => Send("pastjoin", id, p.Key, 0), id => Send("pastjoin", id, p.Key, 1)); }

        // ------------------------------------------------------------ équipes

        static string teamSig = "";
        static void Squads(List<string[]> got)
        {
            string sig = ""; foreach (var q in got) sig += string.Join("\t", q) + "\n"; foreach (var a in people) sig += a.Id + a.Name + ","; if (sig == teamSig) return; teamSig = sig;
            var l = new List<TeamVm>(); foreach (var q in got) { var t = new TeamVm { Name = q[1], Target = q[2], Ids = q[3].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), Place = q[4] }; var names = new List<string>(); foreach (var a in people) if (Array.IndexOf(t.Ids, a.Id) >= 0) names.Add(a.Name); t.Tip = L.T("Lance ") + string.Join(", ", names) + "\n" + t.Place; l.Add(t); }
            F<ItemsControl>("Teams").ItemsSource = l;
        }

        static string Typed() { return F<TextBox>("Place").Text.Trim().Replace("\t", " "); }

        static void NewTeam()
        {
            var b = F<Button>("NewTeam"); var who = Subjects(); string where = Typed();
            if (who.Count == 0) { var m = Menu(b); m.Items.Add(new MenuItem { Header = L.T("Choisis d'abord les comptes de l'équipe, avec Ctrl + clic"), IsEnabled = false }); m.IsOpen = true; return; }
            Ask(b, L.T("Nom de l'équipe : ") + who.Count + (who.Count > 1 ? L.T(" comptes") : L.T(" compte")) + (where == "" ? L.T(", accueil de Roblox") : L.T(", jeu écrit au-dessus")), "", 30, s => { if (s != "") { read = ""; Send("teamput", "", s, string.Join(",", who.ConvertAll(a => a.Id)), where); } });
        }

        static void Squad(Button b, TeamVm t, string what)
        {
            if (what == "team") { read = ""; Send("teamgo", t.Name); return; }
            string ids = string.Join(",", t.Ids); var m = Menu(b); m.Items.Add(new MenuItem { Header = t.Place, IsEnabled = false });
            Item(m, L.T("Choisir ses comptes"), () => { Clear(); foreach (var a in people) if (Array.IndexOf(t.Ids, a.Id) >= 0) a.Picked = true; });
            var who = Subjects(); if (who.Count > 0) Item(m, who.Count == 1 ? L.T("Remplacer par ") + who[0].Name : L.T("Remplacer par les ") + who.Count + L.T(" comptes choisis"), () => Send("teamput", t.Name, t.Name, string.Join(",", who.ConvertAll(a => a.Id)), t.Target));
            Item(m, L.T("Changer de jeu…"), () => { var g = Menu(b); string now = Typed(); if (now != "" && now != t.Target) Item(g, L.T("Celui écrit au-dessus"), () => Send("teamput", t.Name, t.Name, ids, now)); foreach (var q in games) { string k = q[1]; if (k != t.Target && k != now) Item(g, q[2] == "" ? k : q[2], () => Send("teamput", t.Name, t.Name, ids, k)); } if (t.Target != "") Item(g, L.T("Accueil de Roblox"), () => Send("teamput", t.Name, t.Name, ids, "")); g.IsOpen = true; });
            Item(m, L.T("Renommer…"), () => Ask(b, L.T("Nouveau nom"), t.Name, 30, s => { if (s != "") Send("teamput", t.Name, s, ids, t.Target); })); Rule(m);
            Item(m, L.T("Supprimer l'équipe…"), () => { var c = Menu(b); Item(c, L.T("Oui, supprimer ") + t.Name, () => Send("teamdel", t.Name)); Item(c, L.T("Annuler"), () => { }); c.IsOpen = true; }); m.IsOpen = true;
        }

        // ------------------------------------------------------------ menus des tuiles

        // Ce qu'on peut faire d'une fenêtre ouverte, en plus de ce que propose son compte.
        static void Window(ContextMenu m, UIElement b, CardVm c)
        {
            Item(m, L.T("Aperçu"), () => Send("preview", c.Id)); Item(m, L.T("Tester l'anti-AFK"), () => Send("flash", c.Id)); Item(m, L.T("Renommer la tuile…"), () => Ask(b, L.T("Nom affiché (vide : celui du compte)"), c.Name, 24, s => Send("set", c.Id, "name", s))); Item(m, L.T("Changer la couleur"), () => c.NextColor());
            if (c.Manual) Item(m, L.T("Retirer cette fenêtre"), () => Send("remove", c.Id));
        }

        static void Tile(UIElement b, CardVm c) { var m = Menu(b); if (c.CanAdopt) Item(m, L.T("Ajouter ce compte à ma liste"), () => { read = ""; Send("accadopt", c.Owner); }); Item(m, L.T("Ouvrir"), () => Send("open", c.Id)); Window(m, b, c); m.IsOpen = true; }

        static void Leave(ContextMenu m, UIElement b, List<AccVm> who)
        {
            if (who.Count == 0) return; Item(m, who.Count == 1 ? L.T("Fermer Roblox…") : L.T("Fermer les ") + who.Count + L.T(" Roblox…"), () => { var c = Menu(b); Item(c, who.Count == 1 ? L.T("Oui, quitter la partie de ") + who[0].Name : L.T("Oui, quitter les ") + who.Count + L.T(" parties"), () => Send("accclose", string.Join(",", who.ConvertAll(a => a.Id)))); Item(c, L.T("Annuler"), () => { }); c.IsOpen = true; });
        }

        static void Crowd(Button b, List<AccVm> who, List<CardVm> tiles)
        {
            var m = Menu(b); if (tiles.Count > 0) Item(m, L.T("Tester l'anti-AFK"), () => { foreach (var c in tiles) Send("flash", c.Id); }); if (who.Count > 0) Item(m, L.T("Enregistrer comme équipe…"), NewTeam);
            if (who.Count > 0) Item(m, L.T("Mettre dans un groupe…"), () => Ask(b, L.T("Groupe de ces ") + who.Count + L.T(" comptes (vide : aucun)"), "", 30, s => { foreach (var a in who) Send("accset", a.Id, "group", s); })); var live = who.FindAll(a => a.Live); if (live.Count > 0) Rule(m); Leave(m, b, live); Rule(m); Item(m, L.T("Ne rien choisir"), Clear); m.IsOpen = true;
        }

        static bool tiled, autoTile; static string tileOn = "";

        // Sur quel écran ranger les Roblox ouverts, et comment revenir en arrière.
        static void Tidying()
        {
            var b = F<Button>("Tidy"); var m = Menu(b); var all = System.Windows.Forms.Screen.AllScreens; Array.Sort(all, (x, y) => x.Bounds.X.CompareTo(y.Bounds.X)); Action<string> go = k => { read = ""; Send("tile", k); };
            m.Items.Add(new MenuItem { Header = L.T("Voir tous les Roblox ensemble"), IsEnabled = false }); if (all.Length == 1) Item(m, L.T("Ranger à l'écran"), () => go(all[0].DeviceName));
            else { for (int i = 0; i < all.Length; i++) { var s = all[i]; Item(m, (tileOn == s.DeviceName ? "✓  " : "") + L.T("Écran ") + (i + 1) + L.T(" en partant de la gauche (") + s.Bounds.Width + " × " + s.Bounds.Height + (s.Primary ? L.T(", principal)") : ")"), () => go(s.DeviceName)); } Item(m, (tileOn == "*" ? "✓  " : "") + L.T("Répartir sur tous les écrans"), () => go("*")); }
            if (tiled) { Rule(m); Item(m, L.T("Remettre comme avant"), () => Send("tileback")); } Rule(m); Item(m, (autoTile ? "✓  " : "") + L.T("Ranger tout seul quand un compte s'ouvre ou se ferme"), () => Send("glob", "autotile", autoTile ? 0 : 1)); m.IsOpen = true;
        }

        static void Adding()
        {
            var b = F<Button>("Add"); var m = Menu(b); Item(m, L.T("Un compte Roblox…"), () => Send("acclogin")); Item(m, L.T("Les comptes de Roblox Account Manager"), () => Send("accimport")); Item(m, L.T("Une autre fenêtre (émulateur…)"), () => PickWindow(b)); m.IsOpen = true;
        }

        // Le grand bouton du haut : va dans le jeu écrit, avec les comptes choisis.
        static void Launch()
        {
            read = ""; if (waiting > 0) { Send("launchstop"); return; } var who = Picked(); if (who.Count == 0) { Send("openroblox", ""); return; }
            var rest = who.FindAll(a => !a.Live); if (rest.Count > 0) { Start(rest); return; }
            string where = Typed(); if (where == "") return; var b = F<Button>("Go"); var m = Menu(b); m.Items.Add(new MenuItem { Header = who.Count == 1 ? who[0].Name + L.T(" est déjà en jeu") : L.T("Ces comptes sont déjà en jeu"), IsEnabled = false });
            Item(m, L.T("Quitter la partie et y aller"), () => { foreach (var a in who) Send("join", a.Id, where, "", 1); }); Item(m, L.T("Annuler"), () => { }); m.IsOpen = true;
        }

        public static void Count()
        {
            if (peopleView == null || syncing && decking) return; bool any = false; foreach (var c in cards) { c.Mirror(); any |= !c.Manual; } F<Button>("Tidy").Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            var who = Picked(); int n = who.Count, all = Shown().Count, rest = 0; foreach (var a in who) if (!a.Live) rest++; var g = F<Button>("Go"); bool home = Typed() == "";
            bool stay = n > 0 && rest == 0; string verb = stay ? home ? L.T("Déjà en jeu") : L.T("Changer de jeu") : home ? L.T("Ouvrir Roblox") : L.T("Lancer"); int k = stay ? n : rest;
            g.Content = waiting > 0 ? L.T("Arrêter la file") : k < 2 || stay && home ? verb : verb + " (" + k + ")"; g.IsEnabled = waiting > 0 || (n > 0 ? !(stay && home) : home);
            F<Button>("All").Content = all > 0 && n == all ? L.T("Ne rien choisir") : L.T("Tout choisir"); F<Button>("All").IsEnabled = all > 0; F<Button>("Pals").IsEnabled = people.Count > 0; Deck();
        }
    }
}
