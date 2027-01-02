using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RobloxHub
{
    // Ce que l'utilisateur choisit dans l'apparence : couleur, taille des cartes, force des effets, ordre des onglets et des sections.
    static partial class Ui
    {
        // tone : couleur d'accent en RRGGBB, vide pour celle du thème. force : en pour cent.
        static string tone = ""; static int cardSize = 1, force = 100;
        static readonly string[] tabKeys = { "4", "5", "6", "2", "3", "1" }, shelfKeys = { "mine", "pins", "recents", "others" };
        static readonly List<string> tabOrder = new List<string>(tabKeys), shelfOrder = new List<string>(shelfKeys); static readonly HashSet<string> tabOff = new HashSet<string>(), shelfOff = new HashSet<string>();

        // ------------------------------------------------------------ lire et retenir

        static void LookRead(string s)
        {
            foreach (string part in (s ?? "").Split(';'))
            {
                int i = part.IndexOf('='), n; if (i < 1) continue; string k = part.Substring(0, i), v = part.Substring(i + 1);
                if (k == "accent" && Hex(v) != null) tone = v.ToUpperInvariant(); else if (k == "size" && int.TryParse(v, out n)) cardSize = Math.Max(0, Math.Min(2, n)); else if (k == "style" && int.TryParse(v, out n)) wornLook = Math.Max(0, Math.Min(Styles - 1, n)); else if (k == "place" && int.TryParse(v, out n)) place = Math.Max(0, Math.Min(Layouts - 1, n)); else if (k == "force" && int.TryParse(v, out n)) force = Math.Max(0, Math.Min(200, n));
                else if (k == "tabs") Order(v, tabKeys, tabOrder, tabOff); else if (k == "shelves") Order(v, shelfKeys, shelfOrder, shelfOff);
            }
            tabOff.Remove("1"); // sans les Réglages, plus moyen de revenir en arrière
        }

        // « - » devant un nom : masqué. Un nom inconnu est ignoré, un nom oublié revient à la fin.
        static void Order(string v, string[] keys, List<string> order, HashSet<string> off)
        {
            order.Clear(); off.Clear(); foreach (string x in v.Split(',')) { string k = x.TrimStart('-'); if (Array.IndexOf(keys, k) < 0 || order.Contains(k)) continue; order.Add(k); if (x != k) off.Add(k); } foreach (string k in keys) if (!order.Contains(k)) order.Add(k);
        }

        static string Listed(List<string> order, HashSet<string> off) { return string.Join(",", order.ConvertAll(k => (off.Contains(k) ? "-" : "") + k)); }
        static void LookKeep() { Send("look", "style=" + wornLook + ";place=" + place + ";accent=" + tone + ";size=" + cardSize + ";force=" + force + ";tabs=" + Listed(tabOrder, tabOff) + ";shelves=" + Listed(shelfOrder, shelfOff)); }

        // ------------------------------------------------------------ mise en place

        static void LookSetup()
        {
            Swatches(); for (int i = 0; i < 3; i++) { int k = i; var b = F<RadioButton>("size" + i); b.IsChecked = i == cardSize; b.Checked += delegate { cardSize = k; Sizes(); LookKeep(); }; }
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) }; wait.Tick += delegate { wait.Stop(); Change(Theme.Index); LookKeep(); };
            var s = F<Slider>("Force"); s.Value = force; ForceWords(); s.ValueChanged += (o, e) => { force = (int)(Math.Round(e.NewValue / 5) * 5); ForceWords(); wait.Stop(); wait.Start(); };
            Action tabs = null, shelves = null; tabs = () => Sorter(F<StackPanel>("TabSort"), tabKeys, new[] { L.T("Comptes"), L.T("Jeux"), L.T("Amis"), L.T("Profils"), L.T("Journal"), L.T("Réglages") }, "1", tabOrder, tabOff, () => { Tabbed(); LookKeep(); tabs(); });
            shelves = () => Sorter(F<StackPanel>("ShelfSort"), shelfKeys, new[] { L.T("Favoris et groupes"), L.T("Serveurs privés épinglés"), L.T("Jeux récents"), L.T("Autres jeux") }, "", shelfOrder, shelfOff, () => { Shelved(); LookKeep(); shelves(); }); tabs(); shelves(); Shelved(); Tabbed();
            // Le premier onglet de la liste est celui du démarrage.
            string first = tabOrder.Find(k => !tabOff.Contains(k)); if (first != "4") win.Loaded += delegate { if (F<RadioButton>("Nav4").IsChecked == true) F<RadioButton>("Nav" + first).IsChecked = true; };
        }

        static void ForceWords() { F<TextBlock>("ForceText").Text = L.T("Force des effets : ") + (force == 0 ? L.T("aucun") : force + " %"); }

        // ------------------------------------------------------------ couleur d'accent

        internal static Color? Hex(string s) { var c = Theme.Hex(s); return c == null ? (Color?)null : Of(c.Value, 255); }
        internal static Color Tone { get { Theme.Accent = tone; return Of(Theme.Tone, 255); } }

        // Les voyants « en jeu » et « protégé » gardent la couleur du thème : un accent rouge ferait croire à une alerte.
        static void ToneDress()
        {
            var r = Application.Current.Resources; Theme.Accent = tone; r["Good"] = Paint(Theme.P.On); r["On"] = Paint(Theme.Tone); r["Primary"] = Paint(Theme.Main); r["Pressed"] = Paint(Theme.MainDown); r["OnPrimary"] = Paint(Theme.OnMain);
        }

        static void SetTone(string s) { if (s == tone) return; tone = s; Change(Theme.Index); LookKeep(); SwatchMarks(); }

        static readonly string[] tones = { "", "FF5C5C", "FF9F43", "FFD23F", "59D499", "2DD4BF", "4D9DFF", "818CF8", "A78BFA", "F472B6" };
        static void Swatches()
        {
            var names = new[] { L.T("Couleur du thème"), L.T("Rouge"), L.T("Orange"), L.T("Jaune"), L.T("Vert"), L.T("Turquoise"), L.T("Bleu"), L.T("Indigo"), L.T("Violet"), L.T("Rose") }; var w = F<WrapPanel>("Tones");
            for (int i = 0; i < tones.Length; i++) { string k = tones[i]; var b = new RadioButton { Style = (Style)win.FindResource("Swatch"), Tag = k, ToolTip = names[i] }; AutomationProperties.SetName(b, names[i]); if (k == "") b.Content = "A"; else b.Background = new SolidColorBrush(Hex(k).Value); b.Click += delegate { SetTone(k); }; w.Children.Add(b); }
            var more = new Button { Style = (Style)win.FindResource("Little"), Content = L.T("Autre couleur…"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; more.Click += delegate { PickTone(more); }; w.Children.Add(more); SwatchMarks();
        }

        static void SwatchMarks() { foreach (object o in F<WrapPanel>("Tones").Children) { var b = o as RadioButton; if (b == null) continue; string k = (string)b.Tag; b.IsChecked = k == tone; if (k == "") b.Background = Paint(Theme.P.On); } }

        internal static Color Hue(double h, double s, double l)
        {
            h = (h % 360 + 360) % 360; double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2, r = 0, g = 0, b = 0; if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; } else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }
        internal static double[] Parts(Color c) { double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min; if (d < 0.0001) return new[] { 0, 0, l }; double h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4; return new[] { (h * 60 + 360) % 360, d / (1 - Math.Abs(2 * l - 1)), l }; }

        // Teinte et clarté au curseur, ou le code exact.
        static void PickTone(UIElement at)
        {
            var now = Tone; var q = Parts(now); double sat = Math.Max(0.55, q[1]); var hue = new Slider { Minimum = 0, Maximum = 360, Value = q[0], Width = 260 }; var light = new Slider { Minimum = 30, Maximum = 85, Value = q[2] * 100, Width = 260 }; var box = new TextBox { Style = (Style)win.FindResource("Field"), MaxLength = 7, Height = 34, Width = 110, Text = "#" + now.R.ToString("X2") + now.G.ToString("X2") + now.B.ToString("X2") };
            box.SetResourceReference(Control.BackgroundProperty, "Raised"); box.SetResourceReference(Control.BorderBrushProperty, "Hair"); var bow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) }; for (int i = 0; i <= 6; i++) bow.GradientStops.Add(new GradientStop(Hue(i * 60, 0.85, 0.6), i / 6.0));
            var show = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(now), Margin = new Thickness(0, 0, 10, 0) }; bool typing = false; Action<string> dim = null; var s = new StackPanel(); dim = t => s.Children.Add(new TextBlock { Text = t, Style = (Style)win.FindResource("Dim"), Margin = new Thickness(0, s.Children.Count == 0 ? 0 : 8, 0, 4) });
            dim(L.T("Teinte")); s.Children.Add(new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = bow, Margin = new Thickness(6, 2, 6, 0) }); s.Children.Add(hue); dim(L.T("Clarté")); s.Children.Add(light); var end = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) }; end.Children.Add(show); end.Children.Add(box); s.Children.Add(end);
            Func<string> code = () => box.Text.Trim().TrimStart('#').ToUpperInvariant(); RoutedPropertyChangedEventHandler<double> moved = (o, e) => { if (typing) return; var c = Hue(hue.Value, sat, light.Value / 100); show.Background = new SolidColorBrush(c); typing = true; box.Text = "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); typing = false; }; hue.ValueChanged += moved; light.ValueChanged += moved;
            box.TextChanged += delegate { var c = Hex(code()); if (typing || c == null) return; typing = true; var p = Parts(c.Value); sat = p[1]; hue.Value = p[0]; light.Value = p[2] * 100; show.Background = new SolidColorBrush(c.Value); typing = false; };
            var frame = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(16), Child = s }; frame.SetResourceReference(Border.BackgroundProperty, "Surface"); frame.SetResourceReference(Border.BorderBrushProperty, "HairStrong"); System.Windows.Documents.TextElement.SetFontWeight(frame, FontWeights.Normal);
            var ok = new Button { Style = (Style)win.FindResource("Hot"), Content = L.T("Choisir"), Height = 34, Margin = new Thickness(10, 0, 0, 0) }; end.Children.Add(ok); var pop = new System.Windows.Controls.Primitives.Popup { PlacementTarget = at, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = frame };
            Action take = () => { if (Hex(code()) == null) { Shake(box); return; } pop.IsOpen = false; SetTone(code()); }; ok.Click += delegate { take(); }; box.PreviewKeyDown += (o, e) => { if (e.Key == Key.Enter) { take(); e.Handled = true; } else if (e.Key == Key.Escape) { pop.IsOpen = false; e.Handled = true; } }; pop.IsOpen = true;
        }

        // ------------------------------------------------------------ taille des cartes

        // Petites, normales, grandes. Les textes gardent leur taille, seules les images et la place changent.
        static void Sizes()
        {
            int k = cardSize; var r = Application.Current.Resources; Action<string, double, double, double> set = (n, a, b, c) => r[n] = k == 0 ? a : k == 2 ? c : b;
            set("GameW", 204, 252, 324); set("GameH", 115, 141, 182); set("RecentW", 216, 252, 312); set("ShotW", 64, 92, 132); set("ShotH", 48, 56, 78); set("PalW", 120, 140, 172); set("PalFace", 62, 84, 114); set("RestW", 100, 112, 138); set("RestPic", 50, 64, 88);
            Wide = (int)(double)r["RecentW"] + 12; Stage.Scale = k == 0 ? 0.82 : k == 2 ? 1.28 : 1; if (win == null) return; var list = F<ItemsControl>("Cards"); Again(list); win.UpdateLayout(); foreach (string b in belts) Arrows(b); Follow(900);
        }
        static void Again(DependencyObject o) { if (o is Stage) ((UIElement)o).InvalidateMeasure(); for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Again(VisualTreeHelper.GetChild(o, i)); }

        // ------------------------------------------------------------ ordre des onglets et des sections

        static void Tabbed()
        {
            var p = (Panel)F<RadioButton>("Nav4").Parent; var all = tabOrder.ConvertAll(k => F<RadioButton>("Nav" + k)); foreach (var b in all) p.Children.Remove(b);
            foreach (var b in all) { b.Visibility = tabOff.Contains(b.Name.Substring(3)) ? Visibility.Collapsed : Visibility.Visible; p.Children.Add(b); }
        }

        static FrameworkElement ShelfOf(string k) { return F<FrameworkElement>(k == "mine" ? "Titles" : k == "pins" ? "PinPart" : k == "recents" ? "RecentPart" : "OthersPart"); }
        static void Shelved()
        {
            var all = shelfOrder.ConvertAll(ShelfOf); var p = (Panel)all[0].Parent; int at = p.Children.Count; foreach (var e in all) at = Math.Min(at, p.Children.IndexOf(e)); foreach (var e in all) p.Children.Remove(e); for (int i = 0; i < all.Count; i++) p.Children.Insert(at + i, all[i]); Head();
        }

        // Une ligne par élément : monter, descendre, montrer ou non.
        static void Sorter(StackPanel host, string[] keys, string[] names, string locked, List<string> order, HashSet<string> off, Action done)
        {
            host.Children.Clear();
            for (int i = 0; i < order.Count; i++)
            {
                int n = i; string k = order[i], name = names[Array.IndexOf(keys, k)]; var g = new Grid { Height = 38 }; foreach (double w in new[] { 0.0, 36, 36, 60 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
                var t = new TextBlock { Text = name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Opacity = off.Contains(k) ? 0.5 : 1 }; g.Children.Add(t);
                for (int j = 0; j < 2; j++)
                {
                    int way = j == 0 ? -1 : 1; var a = new Path { Data = Geometry.Parse(j == 0 ? "M0,5 L5,0 L10,5" : "M0,0 L5,5 L10,0"), StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round }; a.SetResourceReference(Shape.StrokeProperty, "Body");
                    var b = new Button { Style = (Style)win.FindResource("Chrome"), Width = 30, Height = 30, Content = a, IsEnabled = n + way >= 0 && n + way < order.Count, ToolTip = j == 0 ? L.T("Monter") : L.T("Descendre") }; AutomationProperties.SetName(b, (j == 0 ? L.T("Monter") : L.T("Descendre")) + " " + name); b.Click += delegate { order.RemoveAt(n); order.Insert(n + way, k); done(); }; Grid.SetColumn(b, j + 1); g.Children.Add(b);
                }
                var c = new CheckBox { Style = (Style)win.FindResource("Switch"), IsChecked = !off.Contains(k), IsEnabled = k != locked, Opacity = k == locked ? 0.4 : 1, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, ToolTip = k == locked ? L.T("Toujours visible") : L.T("Afficher") }; AutomationProperties.SetName(c, L.T("Afficher") + " " + name);
                c.Click += delegate { if (c.IsChecked == true) off.Remove(k); else off.Add(k); done(); }; Grid.SetColumn(c, 3); g.Children.Add(c); host.Children.Add(g);
            }
        }
    }
}
