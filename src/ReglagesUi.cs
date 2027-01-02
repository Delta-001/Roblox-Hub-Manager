using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RobloxHub
{
    // Une version et ce qu'elle change. Mark : « + » nouveau, « ~ » amélioré, « ! » corrigé.
    class Release
    {
        public string Number = "", Date = "", Title = ""; public readonly List<KeyValuePair<char, string>> Lines = new List<KeyValuePair<char, string>>();
        public Version Value { get { Version v; return Version.TryParse(Number, out v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(0, 0, 0); } }

        // « # numéro | date | titre », puis une ligne par changement. Tout le reste est ignoré.
        public static List<Release> Read(string text)
        {
            var l = new List<Release>(); Release r = null;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string s = raw.Trim().TrimStart('\uFEFF'); if (s.Length < 3) continue;
                if (s[0] == '#') { var q = s.Substring(1).Split('|'); if (q.Length < 3) { r = null; continue; } l.Add(r = new Release { Number = Cfg.Clean(q[0], 12), Date = Cfg.Clean(q[1], 12), Title = Cfg.Clean(q[2], 80) }); }
                else if (r != null && r.Lines.Count < 40 && "+~!".IndexOf(s[0]) >= 0) r.Lines.Add(new KeyValuePair<char, string>(s[0], Cfg.Clean(s.Substring(1), 400)));
            }
            return l;
        }
    }

    // Les rubriques de l'onglet Réglages et la page des nouveautés.
    static partial class Ui
    {
        const int Sections = 7;

        static void Rubrics()
        {
            for (int i = 0; i < Sections; i++) { int k = i; F<RadioButton>("Rail" + i).Checked += delegate { Rubric(k); }; }
            for (int i = 0; i < Theme.All.Length; i++)
            {
                var d = new Dictionary<string, Brush>(); var p = Theme.All[i]; foreach (var f in typeof(Palette).GetFields()) if (f.FieldType == typeof(System.Drawing.Color)) d[f.Name] = Paint((System.Drawing.Color)f.GetValue(p));
                F<RadioButton>("th" + i).DataContext = new { Canvas = d["Canvas"], Surface = d["Surface"], Hair = d["Hair"], Hover = d["Hover"], Ink = d["Ink"], Mute = d["Mute"], Primary = d["Primary"], On = d["On"] };
            }
            Tones(); F<TextBlock>("RailVersion").Text = L.T("Version ") + Updater.Name(Updater.Mine); Chronicle();
            F<Button>("WhatsOk").Click += delegate { Whats(false); }; F<Button>("WhatsAll").Click += delegate { Whats(false); F<RadioButton>("Nav1").IsChecked = true; F<RadioButton>("Rail6").IsChecked = true; };
        }

        // La fenêtre, dans la langue choisie : seuls les attributs qui portent un texte visible sont traduits.
        static readonly HashSet<string> visible = new HashSet<string> { "Text", "Content", "ToolTip", "Tag", "Header", "Value", "AutomationProperties.Name" };
        static object Sheet(Stream xaml)
        {
            if (!L.En) return System.Windows.Markup.XamlReader.Load(xaml);
            var x = new System.Xml.XmlDocument { PreserveWhitespace = true }; x.Load(xaml);
            foreach (System.Xml.XmlNode n in x.SelectNodes("//@*")) if (visible.Contains(n.Name)) n.Value = L.T(n.Value);
            using (var r = new System.Xml.XmlNodeReader(x)) return System.Windows.Markup.XamlReader.Load(r);
        }

        // ------------------------------------------------------------ sons

        static DateTime toneHeld; static System.Windows.Threading.DispatcherTimer hear;

        static void Tones()
        {
            // Quand la jauge s'arrête, le son se fait entendre à sa nouvelle force.
            hear = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }; hear.Tick += delegate { hear.Stop(); Send("glob", "listen", 1); };
            F<Slider>("Volume").ValueChanged += (o, e) => { F<TextBlock>("VolumeText").Text = (int)e.NewValue == 0 ? L.T("Muet") : (int)e.NewValue + " %"; if (syncing) return; toneHeld = DateTime.UtcNow.AddMilliseconds(1200); Send("glob", "volume", (int)e.NewValue); hear.Stop(); hear.Start(); };
            foreach (string n in new[] { "palsound", "sound" })
            {
                string k = n; int which = n == "palsound" ? 1 : 0; F<Button>(k + "Play").Click += delegate { Send("glob", "listen", which); };
                for (int i = 0; i < Audio.Sounds.Length; i++) { int v = i; F<RadioButton>(k + i).Checked += delegate { if (syncing) return; toneHeld = DateTime.UtcNow.AddMilliseconds(1200); Send("glob", k, v); Send("glob", "listen", which); }; }
            }
        }

        // volume, son des rappels, son des amis.
        static void Tuned(int volume, int sound, int pal)
        {
            var p = F<FrameworkElement>("SoundPart"); bool on = F<CheckBox>("remindsound").IsChecked == true; p.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (DateTime.UtcNow < toneHeld) return; F<Slider>("Volume").Value = volume; F<RadioButton>("sound" + sound).IsChecked = true; F<RadioButton>("palsound" + pal).IsChecked = true;
        }

        static void Rubric(int k)
        {
            for (int i = 0; i < Sections; i++) F<FrameworkElement>("Set" + i).Visibility = i == k ? Visibility.Visible : Visibility.Collapsed;
            F<ScrollViewer>("SetScroll").ScrollToTop(); Fade(F<FrameworkElement>("Set" + k));
        }

        // ------------------------------------------------------------ nouveautés

        // Notes d'une version pas encore installée, reçues de GitHub après une recherche de mise à jour.
        static string ahead = "";

        static List<Release> Releases()
        {
            using (var s = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(L.En ? "Nouveautes.en.txt" : "Nouveautes.txt"), Encoding.UTF8)) return Release.Read(s.ReadToEnd());
        }

        static void Chronicle()
        {
            var p = F<StackPanel>("News"); p.Children.Clear(); var mine = new Version(Updater.Mine.Major, Updater.Mine.Minor, Math.Max(0, Updater.Mine.Build));
            var l = Release.Read(ahead).FindAll(r => r.Value > mine); int fresh = l.Count; l.AddRange(Releases()); for (int i = 0; i < l.Count; i++) p.Children.Add(Chapter(l[i], i < fresh ? L.T("Disponible") : l[i].Value == mine ? L.T("Installée") : "", i == l.Count - 1));
        }

        // Une version sur la frise : numéro et date à gauche, un point relié au suivant, puis ses changements.
        static UIElement Chapter(Release r, string badge, bool last)
        {
            var g = new Grid(); foreach (double w in new[] { 92.0, 34 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var when = new StackPanel { Margin = new Thickness(0, 0, 0, 30) }; when.Children.Add(Text(r.Number, 17, FontWeights.SemiBold, "Ink")); when.Children.Add(Text(r.Date, 12, FontWeights.Normal, "Mute")); if (badge != "") when.Children.Add(Chip(badge, badge == L.T("Disponible") ? "Warn" : "On", new Thickness(0, 7, 0, 0))); g.Children.Add(when);
            if (!last) { var line = new Rectangle { Width = 2, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, -8) }; line.SetResourceReference(Shape.FillProperty, "Hair"); Grid.SetColumn(line, 1); g.Children.Add(line); }
            var dot = new Ellipse { Width = 12, Height = 12, StrokeThickness = 3, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) }; dot.SetResourceReference(Shape.StrokeProperty, badge != "" ? "On" : "Mute"); dot.SetResourceReference(Shape.FillProperty, "Canvas"); Grid.SetColumn(dot, 1); g.Children.Add(dot);
            var body = new StackPanel { Margin = new Thickness(6, 0, 0, 30) }; body.Children.Add(Text(r.Title, 17, FontWeights.Medium, "Ink")); Changes(body, r); Grid.SetColumn(body, 2); g.Children.Add(body); return g;
        }

        static void Changes(Panel p, Release r)
        {
            foreach (var c in r.Lines)
            {
                var g = new Grid { Margin = new Thickness(0, 10, 0, 0) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                g.Children.Add(Chip(c.Key == '+' ? L.T("Nouveau") : c.Key == '~' ? L.T("Amélioré") : L.T("Corrigé"), c.Key == '+' ? "On" : c.Key == '~' ? "Ink" : "Warn", new Thickness(0, 1, 0, 0)));
                var t = Text(c.Value, 14, FontWeights.Normal, "Body"); t.TextWrapping = TextWrapping.Wrap; t.LineHeight = 21; Grid.SetColumn(t, 1); g.Children.Add(t); p.Children.Add(g);
            }
        }

        static TextBlock Text(string s, double size, FontWeight w, string color) { var t = new TextBlock { Text = s, FontSize = size, FontWeight = w }; t.SetResourceReference(TextBlock.ForegroundProperty, color); return t; }

        static FrameworkElement Chip(string s, string color, Thickness at)
        {
            var back = new Border { CornerRadius = new CornerRadius(6), Opacity = 0.14 }; back.SetResourceReference(Border.BackgroundProperty, color);
            var t = Text(s, 12, FontWeights.Medium, color); t.Margin = new Thickness(8, 2, 8, 3); var g = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = at }; g.Children.Add(back); g.Children.Add(t); return g;
        }

        // ------------------------------------------------------------ après une mise à jour

        static bool greeted;
        // seen : la dernière version dont les nouveautés ont été montrées.
        static void Greet(string seen)
        {
            if (greeted) return; greeted = true; FilmWipe(); string me = Updater.Name(Updater.Mine); if (seen == me) return; Send("glob", "seen", 1);
            var from = Release.Read("# " + seen + " | | x"); Version old = from.Count > 0 ? from[0].Value : new Version(0, 0, 0); var all = Releases(); var l = all.FindAll(r => old > new Version(0, 0, 0) && r.Value > old); if (l.Count == 0 && all.Count > 0) l.Add(all[0]); if (l.Count == 0 || old > all[0].Value) return;
            var p = F<StackPanel>("WhatsList"); p.Children.Clear(); F<TextBlock>("WhatsSub").Text = L.T("Tu as maintenant la version ") + me + (seen != "" ? L.T(", après la ") + seen : "") + "."; for (int i = 0; i < l.Count && i < 8; i++) { var s = new StackPanel { Margin = new Thickness(0, i == 0 ? 0 : 26, 0, 0) }; s.Children.Add(Text((l.Count > 1 ? l[i].Number + " · " : "") + l[i].Title, 17, FontWeights.Medium, "Ink")); Changes(s, l[i]); p.Children.Add(s); }
            if (FilmDue(old)) { var big = all.Find(r => r.Value == FilmOf); FilmPlay("Roblox Hub Manager " + Updater.Name(FilmOf) + (big == null ? "" : " · " + big.Title), () => Whats(true)); } else Whats(true);
        }

        // Les miniatures passeraient par-dessus : elles s'effacent tant que ce panneau est ouvert.
        static void Whats(bool on) { F<Grid>("Whats").Visibility = on ? Visibility.Visible : Visibility.Collapsed; ThumbView.Blind = on; Follow(300); if (on) Fade(F<FrameworkElement>("WhatsBox")); }
    }
}
