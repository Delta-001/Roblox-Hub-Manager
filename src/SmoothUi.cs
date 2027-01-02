using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RobloxHub
{
    // Défilement fluide, pour toutes les zones qui défilent, menus compris. Entre deux coups de molette, rien ne tourne.
    static class Smooth
    {
        class Run { public double Target, Last; public bool Side; }
        static readonly Dictionary<ScrollViewer, Run> runs = new Dictionary<ScrollViewer, Run>();
        static TimeSpan before;

        // Speed : part du chemin parcourue, par seconde. Notch : pixels par ligne de molette réglée dans Windows.
        const double Speed = 13, Notch = 32;

        public static void Init()
        {
            EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler(Wheel));
            EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.KeyDownEvent, new KeyEventHandler(Press));
        }

        static void Wheel(object sender, MouseWheelEventArgs e)
        {
            var v = (ScrollViewer)sender; if (e.Handled || Keyboard.Modifiers != ModifierKeys.None && Keyboard.Modifiers != ModifierKeys.Shift) return; e.Handled = true;
            int lines = SystemParameters.WheelScrollLines; double step = e.Delta / 120.0 * (lines < 0 ? v.ViewportHeight * 0.9 : Math.Min(lines * Notch, v.ViewportHeight * 0.9));
            // Maj + molette : de côté, quand la zone le permet.
            if (Keyboard.Modifiers == ModifierKeys.Shift && v.ScrollableWidth > 0) { Slide(v, Goal(v) - step); return; }
            if (Move(v, -step)) return;
            // Déjà au bout, ou zone qui ne défile que de côté : celle qui la contient prend le relais.
            var up = VisualTreeHelper.GetParent(v) as UIElement; if (up != null) up.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
        }

        static void Press(object sender, KeyEventArgs e)
        {
            var v = (ScrollViewer)sender; if (e.Handled || Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource is TextBox || e.OriginalSource is Slider || v.ScrollableHeight <= 0) return;
            double page = v.ViewportHeight * 0.9; double by = e.Key == Key.PageDown ? page : e.Key == Key.PageUp ? -page : e.Key == Key.End ? v.ExtentHeight : e.Key == Key.Home ? -v.ExtentHeight : 0;
            if (by != 0 && Move(v, by)) e.Handled = true;
        }

        // Là où un défilement de côté va s'arrêter.
        public static double Goal(ScrollViewer v) { Run r; return runs.TryGetValue(v, out r) && r.Side ? r.Target : v.HorizontalOffset; }
        public static void Slide(ScrollViewer v, double to) { to = Math.Max(0, Math.Min(v.ScrollableWidth, to)); Run r; if (!runs.TryGetValue(v, out r) || !r.Side) { if (Math.Abs(to - v.HorizontalOffset) < 0.5) return; Begin(); runs[v] = r = new Run { Last = v.HorizontalOffset, Side = true }; } r.Target = to; }
        static void Begin() { if (runs.Count == 0) { before = TimeSpan.Zero; CompositionTarget.Rendering += Frame; } }

        // Faux : la zone ne peut pas aller plus loin dans ce sens.
        public static bool Move(ScrollViewer v, double by)
        {
            Run r; bool going = runs.TryGetValue(v, out r) && !r.Side; double from = going ? r.Target : v.VerticalOffset, to = Math.Max(0, Math.Min(v.ScrollableHeight, from + by));
            if (v.ScrollableHeight <= 0 || Math.Abs(to - from) < 0.5) return going;
            if (!going) { Begin(); runs[v] = r = new Run { Last = v.VerticalOffset }; }
            // Changer de sens répond tout de suite, sans finir l'élan.
            r.Target = going && (r.Target - v.VerticalOffset) * by < 0 ? Math.Max(0, Math.Min(v.ScrollableHeight, v.VerticalOffset + by)) : to; return true;
        }

        static void Frame(object o, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime; if (now == before) return; // WPF peut appeler deux fois pour la même image
            double dt = before == TimeSpan.Zero ? 1 / 60.0 : Math.Min(0.05, (now - before).TotalSeconds); before = now; double k = 1 - Math.Exp(-Speed * dt);
            foreach (var p in new List<KeyValuePair<ScrollViewer, Run>>(runs))
            {
                var v = p.Key; var r = p.Value; double at = r.Side ? v.HorizontalOffset : v.VerticalOffset; Action<double> set = x => { if (r.Side) v.ScrollToHorizontalOffset(x); else v.ScrollToVerticalOffset(x); };
                // Barre tirée à la main, liste rechargée ou zone fermée : on n'insiste pas.
                if (!v.IsVisible || Math.Abs(at - r.Last) > 2) { runs.Remove(v); continue; }
                double end = Math.Min(r.Target, r.Side ? v.ScrollableWidth : v.ScrollableHeight), left = end - at; if (Math.Abs(left) < 0.6) { set(end); runs.Remove(v); continue; }
                // Au moins un demi-pixel par image, sinon la fin traîne.
                double step = left * k; if (Math.Abs(step) < 0.5) step = Math.Sign(left) * 0.5; r.Last = at + step; set(r.Last);
            }
            if (runs.Count == 0) CompositionTarget.Rendering -= Frame;
        }
    }
}
