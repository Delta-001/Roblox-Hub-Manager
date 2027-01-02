using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace RobloxHub
{
    // Le panneau Statistiques. Fermé, rien ne tourne : ni minuteur, ni dessin.
    static partial class Ui
    {
        static readonly string[] statsPeriods = { "night", "day", "week", "month", "all" };
        static string statsPeriod = "week";
        static readonly List<string[]> statsRows = new List<string[]>();
        static DispatcherTimer statsTick;

        static bool StatsShown { get { return F<Grid>("Stats").Visibility == Visibility.Visible; } }

        static void StatsSetup()
        {
            statsTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            statsTick.Tick += delegate { if (win.WindowState != WindowState.Minimized) StatsAsk(); };
            F<Button>("StatsOpen").Click += delegate { StatsShow(true); };
            F<Button>("StatsClose").Click += delegate { StatsShow(false); };
            var back = F<Grid>("Stats");
            back.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == back) StatsShow(false); };
            win.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && StatsShown) { StatsShow(false); e.Handled = true; } };
            for (int i = 0; i < statsPeriods.Length; i++) { string p = statsPeriods[i]; F<RadioButton>("StatsP" + i).Checked += delegate { statsPeriod = p; F<ScrollViewer>("StatsScroll").ScrollToTop(); StatsAsk(); }; }
            var clear = F<Button>("StatsClear");
            clear.Click += delegate
            {
                var m = Menu(clear);
                Item(m, L.T("Tout effacer (définitif)"), () => { Send("statsclear"); StatsAsk(); });
                Item(m, L.T("Annuler"), () => { });
                m.IsOpen = true;
            };
        }

        static void StatsAsk() { Send("stats", statsPeriod); }

        static void StatsShow(bool on)
        {
            F<Grid>("Stats").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            // Les miniatures passeraient par-dessus.
            ThumbView.Blind = on || F<Grid>("Whats").Visibility == Visibility.Visible; Follow(300);
            statsRows.Clear();
            if (on)
            {
                Shut(); F<FrameworkElement>("StatsBody").Visibility = F<FrameworkElement>("StatsEmpty").Visibility = Visibility.Collapsed;
                Fade(F<FrameworkElement>("StatsBox")); StatsAsk(); statsTick.Start();
            }
            else
            {
                statsTick.Stop(); F<Grid>("StatsChart").Children.Clear();
                foreach (string n in new[] { "StatsAccounts", "StatsGames", "StatsLost" }) F<Panel>(n).Children.Clear();
            }
        }

        // QS ouvre la réponse, QE la termine.
        static void StatsLine(string[] q)
        {
            if (q[0] == "QS") statsRows.Clear();
            if (q[0] != "QE") { statsRows.Add(q); return; }
            // Une réponse à une période qu'on a déjà quittée, ou arrivée après la fermeture, est ignorée.
            if (StatsShown && statsRows.Count > 0 && statsRows[0][0] == "QS" && statsRows[0].Length > 5 && statsRows[0][1] == statsPeriod) StatsDraw();
            statsRows.Clear();
        }

        static CultureInfo StatsCulture { get { return L.Culture; } }
        static double StatsNumber(string s) { double v; return double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static string StatsTime(double s) { return s <= 0 ? "0 min" : s < 60 ? Math.Floor(s) + " s" : Duration.Text(Math.Floor(s / 60)); }
        static string StatsHour(DateTime t) { return L.En ? t.ToString("h tt", StatsCulture) : t.Hour + " h"; }

        static void StatsDraw()
        {
            var head = statsRows[0]; var bars = new List<string[]>(); var who = new List<string[]>(); var what = new List<string[]>(); var cuts = new List<string[]>();
            foreach (var q in statsRows) { if (q[0] == "QD" && q.Length > 2) bars.Add(q); else if (q[0] == "QA" && q.Length > 4) who.Add(q); else if (q[0] == "QG" && q.Length > 3) what.Add(q); else if (q[0] == "QL" && q.Length > 2) cuts.Add(q); }
            double total = StatsNumber(head[2]); int lost = (int)StatsNumber(head[3]); double keys = StatsNumber(head[4]);
            bool empty = total <= 0 && lost == 0 && keys <= 0;
            F<FrameworkElement>("StatsEmpty").Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            F<FrameworkElement>("StatsBody").Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            if (empty) return;
            F<TextBlock>("StatsTime").Text = StatsTime(total);
            F<TextBlock>("StatsCuts").Text = lost.ToString("N0", StatsCulture);
            F<TextBlock>("StatsKeys").Text = keys.ToString("N0", StatsCulture);
            Roll(total, lost, keys); StatsChart(bars);

            var accounts = F<StackPanel>("StatsAccounts"); accounts.Children.Clear(); double most = 0;
            foreach (var q in who) most = Math.Max(most, StatsNumber(q[3]));
            foreach (var q in who)
            {
                int n = (int)StatsNumber(q[4]); var row = StatsRow(q[2], StatsNumber(q[3]), most, null);
                if (n > 0) row.ToolTip = q[2] + " · " + n + (n > 1 ? L.T(" déconnexions") : L.T(" déconnexion"));
                accounts.Children.Add(row);
            }
            var games = F<StackPanel>("StatsGames"); games.Children.Clear(); most = 0;
            foreach (var q in what) most = Math.Max(most, StatsNumber(q[3]));
            foreach (var q in what)
            {
                string u = q[1], name = q[2] != "" ? q[2] : u == "" ? L.T("Hors d'un jeu") : L.T("Jeu ") + u;
                var shot = new Border { Width = 46, Height = 28, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                var picture = u == "" ? null : Picture(Roblox.PicturePath(u), 500);
                if (picture != null) shot.Background = picture; else shot.SetResourceReference(Border.BackgroundProperty, "Raised");
                games.Children.Add(StatsRow(name, StatsNumber(q[3]), most, shot));
            }

            F<FrameworkElement>("StatsLostPart").Visibility = cuts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var list = F<StackPanel>("StatsLost"); list.Children.Clear();
            foreach (var q in cuts)
            {
                long ticks; if (!long.TryParse(q[1], out ticks) || ticks <= 0) continue;
                DateTime at = DateTime.FromFileTimeUtc(ticks).ToLocalTime();
                var line = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                var when = Text(at.ToString(at.Date == DateTime.Today ? "HH:mm" : L.En ? "MMM d, HH:mm" : "d MMM, HH:mm", StatsCulture), 13, FontWeights.Normal, "Mute"); when.Width = 110;
                line.Children.Add(when); var name = Text(q[2], 13, FontWeights.Normal, "Ink"); name.TextTrimming = TextTrimming.CharacterEllipsis; line.Children.Add(name); list.Children.Add(line);
            }
        }

        // Nom, durée et une barre fine à la proportion du plus grand.
        static FrameworkElement StatsRow(string name, double seconds, double most, FrameworkElement picture)
        {
            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var top = new DockPanel(); var time = Text(StatsTime(seconds), 12, FontWeights.Normal, "Body"); time.Margin = new Thickness(10, 0, 0, 0); time.VerticalAlignment = VerticalAlignment.Bottom; DockPanel.SetDock(time, Dock.Right); top.Children.Add(time);
            var title = Text(name, 13, FontWeights.Medium, "Ink"); title.TextTrimming = TextTrimming.CharacterEllipsis; top.Children.Add(title); body.Children.Add(top);
            var bar = new Grid { Height = 4, Margin = new Thickness(0, 5, 0, 0) }; double part = most <= 0 ? 0 : seconds / most;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) }); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
            if (part > 0) { var fill = new Border { CornerRadius = new CornerRadius(2), MinWidth = 4 }; fill.SetResourceReference(Border.BackgroundProperty, "On"); bar.Children.Add(fill); }
            body.Children.Add(bar);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12), Background = Brushes.Transparent };
            if (picture != null) row.Children.Add(picture);
            row.Children.Add(body); return row;
        }

        // Une seule couleur, donc pas de légende. Une colonne par case, l'infobulle prend toute sa hauteur.
        static void StatsChart(List<string[]> bars)
        {
            var g = F<Grid>("StatsChart"); g.Children.Clear(); g.ColumnDefinitions.Clear(); g.RowDefinitions.Clear();
            int n = bars.Count; if (n == 0) return;
            const double top = 20, plot = 124, bottom = 22;
            foreach (double h in new[] { top, plot, bottom }) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
            double max = 0; int best = -1;
            for (int i = 0; i < n; i++) { g.ColumnDefinitions.Add(new ColumnDefinition()); double v = StatsNumber(bars[i][2]); if (v > max) { max = v; best = i; } }

            // Ligne de base et deux repères effacés : le haut et la moitié.
            foreach (double at in new[] { 0.0, 0.5, 1.0 })
            {
                var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, Math.Round(at * (plot - 1))), IsHitTestVisible = false, Opacity = at == 0 ? 1 : 0.55 };
                line.SetResourceReference(Border.BackgroundProperty, "Hair"); Grid.SetRow(line, 1); Grid.SetColumnSpan(line, n); g.Children.Add(line);
            }
            var culture = StatsCulture;
            for (int i = 0; i < n; i++)
            {
                string key = bars[i][1]; double v = StatsNumber(bars[i][2]); DateTime t; string format = key.Length == 10 ? "yyyyMMddHH" : key.Length == 8 ? "yyyyMMdd" : "yyyyMM";
                if (!DateTime.TryParseExact(key, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;

                var column = new Grid { Background = Brushes.Transparent };
                var glow = new Border { CornerRadius = new CornerRadius(4), Opacity = 0 }; glow.SetResourceReference(Border.BackgroundProperty, "Hover"); column.Children.Add(glow);
                if (v > 0)
                {
                    // Au moins 4 px : une petite durée reste visible, avec son bout arrondi.
                    var bar = new Border { Height = Math.Max(4, Math.Round(v / max * (plot - 1))), MaxWidth = 22, Margin = new Thickness(n > 12 ? 2 : 6, 0, n > 12 ? 2 : 6, 1), VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(4, 4, 0, 0) };
                    bar.SetResourceReference(Border.BackgroundProperty, "On"); column.Children.Add(bar); Grow(bar, i);
                }
                column.MouseEnter += delegate { glow.Opacity = 0.45; }; column.MouseLeave += delegate { glow.Opacity = 0; };
                string when = key.Length == 10 ? t.ToString("dddd ", culture) + StatsHour(t) : key.Length == 8 ? t.ToString(L.En ? "dddd, MMMM d" : "dddd d MMMM", culture) : t.ToString("MMMM yyyy", culture);
                column.ToolTip = when + (L.En ? ": " : " : ") + StatsTime(v); ToolTipService.SetInitialShowDelay(column, 0); ToolTipService.SetBetweenShowDelay(column, 0);
                Grid.SetRow(column, 1); Grid.SetColumn(column, i); g.Children.Add(column);

                if (i == best) StatsMark(g, StatsTime(v), 0, i, n, "Ink", VerticalAlignment.Bottom);
                // Étiquettes espacées : toutes les 3 heures sur une journée, tous les 5 jours sur un mois en partant d'aujourd'hui.
                bool label = key.Length == 10 ? (n == 24 ? t.Hour % 3 == 0 : t.Hour % 2 == 0) : n > 12 ? (n - 1 - i) % 5 == 0 : true;
                if (label) StatsMark(g, key.Length == 10 ? StatsHour(t) : key.Length == 6 ? t.ToString("MMM", culture) : n > 12 ? t.ToString(L.En ? "M/d" : "dd/MM", culture) : t.ToString("ddd d", culture), 2, i, n, "Mute", VerticalAlignment.Bottom);
            }
        }

        // Un texte centré sur la colonne i. Quand les colonnes sont étroites, il déborde sur ses voisines sans sortir du graphique.
        static void StatsMark(Grid g, string s, int row, int i, int n, string color, VerticalAlignment v)
        {
            // Près d'un bord, on réduit des deux côtés pour rester centré ; seules la première et la dernière colonne s'alignent sur le bord.
            int reach = n > 12 ? 2 : 0; if (i > 0 && i < n - 1) reach = Math.Min(reach, Math.Min(i, n - 1 - i));
            int from = i - reach, to = i + reach;
            var t = Text(s, 11, row == 0 ? FontWeights.SemiBold : FontWeights.Normal, color);
            t.VerticalAlignment = v; t.IsHitTestVisible = false; t.Margin = new Thickness(0, 0, 0, row == 0 ? 3 : 0);
            t.HorizontalAlignment = from < 0 ? HorizontalAlignment.Left : to >= n ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            from = Math.Max(0, from); to = Math.Min(n - 1, to);
            Grid.SetRow(t, row); Grid.SetColumn(t, from); Grid.SetColumnSpan(t, to - from + 1); g.Children.Add(t);
        }
    }
}
