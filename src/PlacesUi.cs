using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;

namespace RobloxHub
{
    // Les dispositions : où sont les onglets, la barre de lancement, les outils et les réglages d'un compte. Rien n'est recréé, tout est déplacé, puis remis.
    static partial class Ui
    {
        const int Layouts = 6;
        static string PlaceName(int k) { return new[] { L.T("Haut"), L.T("Côté"), L.T("Dock"), L.T("Compacte"), L.T("Console"), L.T("Îlots") }[k]; }
        static string PlaceSays(int k) { return new[] { L.T("Les onglets en haut, au milieu."), L.T("Les onglets à gauche, avec leur nom."), L.T("Les onglets en bas, qui grossissent sous la souris. La barre de lancement reste en haut, dans tous les onglets."), L.T("De petites icônes à gauche, et les réglages du compte à droite."), L.T("Une grosse barre de lancement en bas."), L.T("Des blocs séparés, avec les outils regroupés à gauche.") }[k]; }
        static int place; static readonly List<Action> undo = new List<Action>();

        static void Put(DependencyObject o, DependencyProperty p, object v) { object old = o.ReadLocalValue(p); undo.Add(() => { if (old == DependencyProperty.UnsetValue) o.ClearValue(p); else o.SetValue(p, old); }); o.SetValue(p, v); }
        static void Hint(DependencyObject o, DependencyProperty p, string res) { object old = o.ReadLocalValue(p); undo.Add(() => { if (old == DependencyProperty.UnsetValue) o.ClearValue(p); else o.SetValue(p, old); }); ((FrameworkElement)o).SetResourceReference(p, res); }
        static void At(UIElement e, int row, int col, int rows = 1, int cols = 1) { Put(e, Grid.RowProperty, row); Put(e, Grid.ColumnProperty, col); Put(e, Grid.RowSpanProperty, rows); Put(e, Grid.ColumnSpanProperty, cols); }

        static void Into(FrameworkElement e, object host, int index = -1)
        {
            object from = VisualTreeHelper.GetParent(e) ?? e.Parent; var fp = from as Panel; int i = fp == null ? 0 : fp.Children.IndexOf(e); Off(e, from); On(e, host, index); undo.Add(() => { Off(e, host); On(e, from, i); });
        }
        static void Off(FrameworkElement e, object h) { var p = h as Panel; if (p != null) p.Children.Remove(e); else ((Decorator)h).Child = null; }
        static void On(FrameworkElement e, object h, int i) { var p = h as Panel; if (p == null) ((Decorator)h).Child = e; else if (i < 0 || i > p.Children.Count) p.Children.Add(e); else p.Children.Insert(i, e); }

        static void Columns(Grid g, params GridLength[] w) { var old = new List<ColumnDefinition>(g.ColumnDefinitions); undo.Add(() => { g.ColumnDefinitions.Clear(); foreach (var c in old) g.ColumnDefinitions.Add(c); }); g.ColumnDefinitions.Clear(); foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x }); }
        static void Lines2(Grid g, params GridLength[] h) { var old = new List<RowDefinition>(g.RowDefinitions); undo.Add(() => { g.RowDefinitions.Clear(); foreach (var c in old) g.RowDefinitions.Add(c); }); g.RowDefinitions.Clear(); foreach (var x in h) g.RowDefinitions.Add(new RowDefinition { Height = x }); }
        static GridLength Star { get { return new GridLength(1, GridUnitType.Star); } }

        static void Arrangements()
        {
            var host = F<UniformGrid>("PlacePick"); for (int i = 0; i < Layouts; i++) { int k = i; host.Children.Add(Sample("Place" + i, PlaceName(i), PlaceSays(i), i == place, () => { place = k; Arrange(true); F<TextBlock>("PlaceNote").Text = PlaceSays(k); LookKeep(); })); } F<TextBlock>("PlaceNote").Text = PlaceSays(place); Arts();
            F<FrameworkElement>("Deck").SizeChanged += delegate { if (place != 0) Tight(); };
            foreach (int i in pages) { var b = F<RadioButton>("Nav" + i); b.Checked += delegate { F<TextBlock>("HeadTitle").Text = b.Content as string; }; if (b.IsChecked == true) F<TextBlock>("HeadTitle").Text = b.Content as string; }
        }

        static void Arrange(bool show)
        {
            for (int i = undo.Count - 1; i >= 0; i--) undo[i](); undo.Clear(); Swell(null); Tight();
            if (place == 1) Beside(); else if (place == 2) Docked(); else if (place == 3) Compact(); else if (place == 4) Console2(); else if (place == 5) Islands();
            win.UpdateLayout(); Tight(); looked = -1; Hide("bord"); Hide("neon"); hovered = null; Glide(false); if (show) Fade(F<FrameworkElement>("Frame")); Follow(900);
        }

        // Peu de place : les cadrans passent avant les dernières parties.
        static void Tight()
        {
            var g = F<Grid>("DeckGrid"); var p = F<FrameworkElement>("DeckPast"); if (g.ColumnDefinitions.Count < 3) { p.Visibility = Visibility.Visible; return; } double w = F<FrameworkElement>("Deck").ActualWidth; bool small = w > 0 && w < 900;
            p.Visibility = small ? Visibility.Collapsed : Visibility.Visible; g.ColumnDefinitions[2].Width = new GridLength(small ? 0 : 248);
        }

        // Un style d'onglet, et le sens de la liste.
        static void Tabs(string style, bool down)
        {
            Put(F<StackPanel>("Navs"), StackPanel.OrientationProperty, down ? Orientation.Vertical : Orientation.Horizontal); var s = (Style)win.FindResource(style);
            foreach (int i in pages) { var b = F<RadioButton>("Nav" + i); Put(b, FrameworkElement.StyleProperty, s); if (style == "NavIcon") Put(b, FrameworkElement.ToolTipProperty, b.Content); }
        }

        static void Side(double width)
        {
            Put(F<FrameworkElement>("Side"), UIElement.VisibilityProperty, Visibility.Visible); Put(F<FrameworkElement>("Side"), FrameworkElement.WidthProperty, width); Put(F<FrameworkElement>("Frame"), FrameworkElement.MarginProperty, new Thickness(width, 0, 0, 0));
            Put(F<FrameworkElement>("NavBox"), UIElement.VisibilityProperty, Visibility.Collapsed); Into(F<FrameworkElement>("NavSlide"), F<Border>("SideNav")); Into(F<FrameworkElement>("BrandBox"), F<Border>("SideTop"));
        }

        // ------------------------------------------------------------ Côté

        static void Beside()
        {
            Side(206); Tabs("NavSide", true); Put(F<FrameworkElement>("HeadTitle"), UIElement.VisibilityProperty, Visibility.Visible); Put(F<Border>("HeadLine"), UIElement.VisibilityProperty, Visibility.Collapsed);
            var foot = F<Grid>("SideFoot"); Columns(foot, Star, GridLength.Auto, GridLength.Auto); int n = 0;
            foreach (string s in new[] { "Pause", "StatsOpen", "Dark" }) { var b = F<Button>(s); Into(b, foot); At(b, 0, n++); Put(b, FrameworkElement.MarginProperty, new Thickness(n == 1 ? 0 : 4, 0, 0, 0)); } Put(F<Button>("Pause"), FrameworkElement.MinWidthProperty, 0.0);
        }

        // ------------------------------------------------------------ Dock

        static void Docked()
        {
            Tabs("NavDock", false); Put(F<FrameworkElement>("NavBox"), UIElement.VisibilityProperty, Visibility.Collapsed); Put(F<FrameworkElement>("DockHost"), UIElement.VisibilityProperty, Visibility.Visible); Into(F<FrameworkElement>("NavSlide"), F<Border>("DockHost"));
            foreach (int i in pages) { var p = F<FrameworkElement>("Page" + i); var m = p.Margin; Put(p, FrameworkElement.MarginProperty, new Thickness(m.Left, m.Top, m.Right, m.Bottom + 82)); }
            // La barre de lancement monte à côté du nom de l'app : elle sert partout.
            var h = F<Grid>("Head"); Columns(h, GridLength.Auto, Star, GridLength.Auto); var l = F<FrameworkElement>("LaunchRow"); Into(l, h); At(l, 0, 1); Put(l, FrameworkElement.MarginProperty, new Thickness(26, 0, 18, 0)); Put(l, FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); Put(l, WindowChrome.IsHitTestVisibleInChromeProperty, true);
            Put(F<Button>("Pals"), UIElement.VisibilityProperty, Visibility.Collapsed); foreach (string s in new[] { "Games", "Go", "Place" }) Put(F<FrameworkElement>(s), FrameworkElement.HeightProperty, 36.0); Put(F<Button>("Go"), FrameworkElement.MinWidthProperty, 112.0);
        }

        // Les onglets du dock grossissent près de la souris. null : tous à leur taille.
        static void Swell(Point? mouse)
        {
            foreach (int i in pages)
            {
                var b = F<RadioButton>("Nav" + i); double k = 0; if (place == 2 && mouse.HasValue && b.IsVisible) { var p = decor.TransformToVisual(F<FrameworkElement>("Navs")).Transform(mouse.Value); var s = LayoutInformation.GetLayoutSlot(b); if (p.Y > -26 && p.Y < s.Height + 30) k = Math.Max(0, 1 - Math.Abs(p.X - s.X - s.Width / 2) / 120); }
                var t = b.RenderTransform as ScaleTransform; if (k <= 0 && t == null) continue; if (t == null || t.IsFrozen) { b.RenderTransformOrigin = new Point(0.5, 1); b.RenderTransform = t = new ScaleTransform(1, 1); }
                double to = 1 + 0.32 * k * k * (3 - 2 * k); var d = new DoubleAnimation(to, TimeSpan.FromMilliseconds(k > 0 ? 90 : 220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; t.BeginAnimation(ScaleTransform.ScaleXProperty, d); t.BeginAnimation(ScaleTransform.ScaleYProperty, d);
            }
        }

        // ------------------------------------------------------------ Compacte

        static void Compact()
        {
            Side(66); Tabs("NavIcon", true); Put(F<FrameworkElement>("BrandText"), UIElement.VisibilityProperty, Visibility.Collapsed); Put(F<FrameworkElement>("HeadTitle"), UIElement.VisibilityProperty, Visibility.Visible); Put(F<Border>("HeadLine"), UIElement.VisibilityProperty, Visibility.Collapsed); Put(F<Border>("SideTop"), Border.PaddingProperty, new Thickness(0)); Put(F<Border>("SideTop"), FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            Put(F<Border>("SideNav"), FrameworkElement.MarginProperty, new Thickness(10, 14, 10, 0)); var foot = F<Grid>("SideFoot"); Put(foot, FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 14)); Lines2(foot, GridLength.Auto, GridLength.Auto); int n = 0;
            foreach (string s in new[] { "StatsOpen", "Dark" }) { var b = F<Button>(s); Into(b, foot); At(b, n++, 0); Put(b, FrameworkElement.MarginProperty, new Thickness(0, 4, 0, 0)); Put(b, FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center); }
            // Les réglages du compte : une colonne à droite, qui défile si la fenêtre est basse.
            var page = F<Grid>("Page4"); Columns(page, Star, GridLength.Auto); var host = F<ScrollViewer>("DeckHost"); Put(host, UIElement.VisibilityProperty, Visibility.Visible); var deck = F<Border>("Deck"); page.Children.Remove(deck); host.Content = deck; undo.Add(() => { host.Content = null; page.Children.Insert(page.Children.IndexOf(host), deck); });
            Put(deck, FrameworkElement.MarginProperty, new Thickness(6, 0, 8, 0)); Put(deck, FrameworkElement.WidthProperty, 292.0); Put(deck, Border.PaddingProperty, new Thickness(16, 16, 16, 14)); Put(deck, FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);
            var g = F<Grid>("DeckGrid"); Columns(g, Star); Lines2(g, GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto); At(F<UIElement>("DeckWho"), 0, 0); At(F<UIElement>("DeckDials"), 1, 0); At(F<UIElement>("DeckFoot"), 3, 0); At(F<UIElement>("DeckPast"), 4, 0);
            var fps = F<FrameworkElement>("FpsPart"); Into(fps, g); At(fps, 2, 0); Put(fps, FrameworkElement.MarginProperty, new Thickness(0, 14, 0, 0));
            Put(F<FrameworkElement>("DeckDials"), FrameworkElement.MarginProperty, new Thickness(0, 16, 0, 0)); Put(F<FrameworkElement>("DeckPast"), FrameworkElement.MarginProperty, new Thickness(0, 16, 0, 0)); // Deux lignes d'outils : les équipes, puis la recherche et les boutons.
            var row = F<Grid>("ToolRow"); Lines2(row, GridLength.Auto, GridLength.Auto); At(F<UIElement>("TeamPart"), 0, 0, 1, 5); At(F<UIElement>("SearchPart"), 1, 0, 1, 2); Put(F<FrameworkElement>("SearchPart"), FrameworkElement.WidthProperty, double.NaN); foreach (string s in new[] { "All", "Add", "Tidy" }) Put(F<UIElement>(s), Grid.RowProperty, 1);
        }

        // ------------------------------------------------------------ Console

        static void Console2()
        {
            var page = F<Grid>("Page4"); Lines2(page, GridLength.Auto, Star, GridLength.Auto, GridLength.Auto); At(F<UIElement>("ToolRow"), 0, 0); At(F<UIElement>("PeopleScroll"), 1, 0); At(F<UIElement>("Deck"), 2, 0); At(F<UIElement>("DeckHint"), 2, 0); At(F<UIElement>("LaunchPart"), 3, 0);
            Put(F<FrameworkElement>("ToolRow"), FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 10)); Put(F<FrameworkElement>("LaunchPart"), FrameworkElement.MarginProperty, new Thickness(0, 12, 8, 0));
            foreach (string s in new[] { "Games", "Pals", "Go", "Place" }) Put(F<FrameworkElement>(s), FrameworkElement.HeightProperty, 54.0); Put(F<Button>("Go"), FrameworkElement.MinWidthProperty, 210.0); Put(F<Button>("Go"), Control.FontSizeProperty, 17.0); Put(F<TextBox>("Place"), Control.FontSizeProperty, 15.0);
            var row = F<Grid>("LaunchRow"); Columns(row, GridLength.Auto, GridLength.Auto, Star, GridLength.Auto); Put(F<UIElement>("Games"), Grid.ColumnProperty, 0); Put(F<UIElement>("Pals"), Grid.ColumnProperty, 1); Put(F<UIElement>("PlaceBox"), Grid.ColumnProperty, 2); Put(F<FrameworkElement>("Games"), FrameworkElement.MarginProperty, new Thickness(0)); Put(F<FrameworkElement>("PlaceBox"), FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
            // Les onglets se rangent contre le nom de l'app.
            Columns(F<Grid>("Head"), GridLength.Auto, Star, GridLength.Auto); Put(F<FrameworkElement>("NavBox"), FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left); Put(F<FrameworkElement>("NavBox"), FrameworkElement.MarginProperty, new Thickness(28, 0, 0, 0));
        }

        // ------------------------------------------------------------ Îlots

        static void Islands()
        {
            Put(F<Border>("HeadLine"), UIElement.VisibilityProperty, Visibility.Collapsed); Put(F<FrameworkElement>("Head"), FrameworkElement.MarginProperty, new Thickness(18, 10, 14, 0)); Put(F<RowDefinition>("HeadRow"), RowDefinition.HeightProperty, new GridLength(70)); var head = F<Grid>("Head"); Columns(head, Star, GridLength.Auto, Star); head.ColumnDefinitions[2].MinWidth = 304;
            foreach (string s in new[] { "BrandBox", "ActsBox" }) { var b = F<Border>(s); Hint(b, Border.BackgroundProperty, "Surface"); Hint(b, Border.BorderBrushProperty, "Hair"); Put(b, Border.BorderThicknessProperty, new Thickness(1)); Put(b, Border.CornerRadiusProperty, new CornerRadius(18)); Put(b, Border.PaddingProperty, new Thickness(s == "ActsBox" ? 8 : 14, 0, s == "ActsBox" ? 8 : 18, 0)); Put(b, FrameworkElement.HeightProperty, 50.0); }
            Put(F<FrameworkElement>("BrandBox"), FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left); Put(F<FrameworkElement>("ActsBox"), FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right); var nav = F<Border>("NavBox"); Put(nav, Border.CornerRadiusProperty, new CornerRadius(18)); Put(nav, FrameworkElement.HeightProperty, 50.0); Put(nav, Border.PaddingProperty, new Thickness(7)); Put(F<Button>("Pause"), FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 0)); Put(F<Button>("Pause"), FrameworkElement.MinWidthProperty, 76.0);
            // Les outils de l'onglet Comptes, l'un sous l'autre dans un bloc à gauche.
            var page = F<Grid>("Page4"); Columns(page, GridLength.Auto, Star); foreach (string s in new[] { "LaunchPart", "PeopleScroll", "DeckHint" }) Put(F<UIElement>(s), Grid.ColumnProperty, 1); Put(F<UIElement>("Deck"), Grid.ColumnSpanProperty, 2); Put(F<FrameworkElement>("LaunchPart"), FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 10));
            var host = F<Border>("ToolHost"); Put(host, UIElement.VisibilityProperty, Visibility.Visible); Put(F<Button>("All"), Control.PaddingProperty, new Thickness(6, 0, 6, 0)); Put(F<Button>("Add"), Control.PaddingProperty, new Thickness(6, 0, 6, 0)); var row = F<Grid>("ToolRow"); Into(row, host); Put(row, FrameworkElement.MarginProperty, new Thickness(0)); Columns(row, Star, Star); Lines2(row, GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto);
            At(F<UIElement>("SearchPart"), 0, 0, 1, 2); Put(F<FrameworkElement>("SearchPart"), FrameworkElement.WidthProperty, double.NaN); At(F<UIElement>("All"), 1, 0); At(F<UIElement>("Add"), 1, 1); At(F<UIElement>("Tidy"), 2, 0, 1, 2); At(F<UIElement>("TeamPart"), 3, 0, 1, 2);
            Put(F<FrameworkElement>("All"), FrameworkElement.MarginProperty, new Thickness(0, 8, 4, 0)); Put(F<FrameworkElement>("Add"), FrameworkElement.MarginProperty, new Thickness(4, 8, 0, 0)); Put(F<FrameworkElement>("Tidy"), FrameworkElement.MarginProperty, new Thickness(0, 8, 0, 0)); Put(F<FrameworkElement>("TeamPart"), FrameworkElement.MarginProperty, new Thickness(0, 16, 0, 0));
        }
    }
}
