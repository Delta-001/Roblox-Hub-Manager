using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RobloxHub
{
    // Une partie récente d'un compte, ou un serveur privé qu'il a épinglé.
    public class RecentVm : Vm
    {
        public readonly string Key, Universe, Place; public readonly bool Pin, Pinned, Far; int version = -1;
        public RecentVm(string[] q, string who)
        {
            Pin = q[0] == "RP"; Key = q[1]; Title = q[2]; Universe = q[3]; Place = q[4]; Private = q[5] == "1"; Kind = q[6]; When = q[7]; Pinned = Pin || q.Length > 8 && q[8] == "1"; Far = q.Length > 9 && q[9] == "1";
            Tip = Title + "\n" + Kind + (When == "" ? "" : " · " + When) + L.T("\nClique pour y retourner avec ") + who;
        }
        public string Title { get; private set; } public string Kind { get; private set; } public string When { get; private set; } public bool HasWhen { get { return When != ""; } } public bool Private { get; private set; } public string Tip { get; private set; }
        public string Letter { get { return Title == "" ? "" : Title.Substring(0, 1).ToUpperInvariant(); } }
        public Brush Picture { get { return Get<Brush>("Picture", Brushes.Transparent); } }
        // En train d'être déplacé.
        public bool Held { get { return Get("Held", false); } set { Put("Held", value); } }
        public void Look(int faces) { if (faces == version) return; version = faces; if (Has("Picture")) return; var b = Ui.Picture(Roblox.PicturePath(Universe), 200); if (b != null) Put("Picture", b); }
    }

    static partial class Ui
    {
        static readonly ObservableCollection<RecentVm> recents = new ObservableCollection<RecentVm>(), pinned = new ObservableCollection<RecentVm>(); static readonly List<string[]> memory = new List<string[]>();
        // Wide : largeur d'une carte, marge comprise. Belts : les deux bandes qui défilent de côté.
        static int Wide = 264; static readonly string[] belts = { "Pin", "Recent" }; static string recentFor = "", recentSig = ""; static int recentFaces;

        static void Recalls()
        {
            F<ItemsControl>("Recents").ItemsSource = recents; F<ItemsControl>("Pins").ItemsSource = pinned; F<FrameworkElement>("Page5").IsVisibleChanged += delegate { recentFor = ""; Recall(-1); };
            foreach (string n in belts)
            {
                string k = n; var v = F<ScrollViewer>(k + "View"); v.ScrollChanged += delegate { Arrows(k); };
                F<Button>(k + "Left").Click += delegate { Turn(v, -1); }; F<Button>(k + "Right").Click += delegate { Turn(v, 1); };
                F<Button>(k + "All").Click += delegate { Open(k, v.HorizontalScrollBarVisibility == ScrollBarVisibility.Hidden); };
            }
            PinDrag();
        }

        // Une page de cartes vers la gauche ou la droite, arrêtée sur une carte entière.
        static void Turn(ScrollViewer v, int way) { int page = Math.Max(1, (int)(v.ViewportWidth / Wide)); Smooth.Slide(v, Math.Round(Smooth.Goal(v) / Wide + way * page) * Wide); }

        // Tout voir : les cartes passent à la ligne au lieu de défiler.
        static void Open(string k, bool all) { var v = F<ScrollViewer>(k + "View"); v.ScrollToHorizontalOffset(0); v.HorizontalScrollBarVisibility = all ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden; v.UpdateLayout(); Arrows(k); }

        static void Arrows(string k)
        {
            var v = F<ScrollViewer>(k + "View"); bool all = v.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled, more = v.ScrollableWidth > 1; var list = k == "Pin" ? pinned : recents;
            foreach (string s in new[] { "Left", "Right" }) F<Button>(k + s).Visibility = more && !all ? Visibility.Visible : Visibility.Collapsed; F<Button>(k + "Left").IsEnabled = v.HorizontalOffset > 1; F<Button>(k + "Right").IsEnabled = v.HorizontalOffset < v.ScrollableWidth - 1;
            var b = F<Button>(k + "All"); b.Visibility = more || all ? Visibility.Visible : Visibility.Collapsed; b.Content = all ? L.T("Voir moins") : L.T("Tout voir (") + list.Count + ")";
        }

        // Demande les parties du compte choisi, seulement si l'onglet est ouvert. Le moteur prévient ensuite tout seul. faces : version des images, -1 si inconnue.
        static void Recall(int faces)
        {
            if (faces >= 0) { recentFaces = faces; foreach (var r in recents) r.Look(faces); foreach (var r in pinned) r.Look(faces); }
            string id = Me(); if (!F<FrameworkElement>("Page5").IsVisible || id == recentFor) return;
            recentFor = id; recentSig = ""; recents.Clear(); pinned.Clear(); foreach (string k in belts) Open(k, false); Head(); if (id != "") Send("recent", id);
        }

        static void Remember(string[][] got)
        {
            if (got.Length == 0 || got[0][1] != recentFor || pinHeld != null) return; var b = new System.Text.StringBuilder(); foreach (var q in got) b.Append(string.Join("\t", q)).Append('\n'); string sig = b.ToString(); if (sig == recentSig) return; recentSig = sig;
            var me = Mine(); string who = me == null ? "" : me.Name; recents.Clear(); pinned.Clear(); foreach (var q in got) if (q[0] != "RS") { var r = new RecentVm(q, who); r.Look(recentFaces); (r.Pin ? pinned : recents).Add(r); }
            F<TextBlock>("RecentWho").Text = F<TextBlock>("PinWho").Text = who; Head(); foreach (string k in belts) { F<ScrollViewer>(k + "View").UpdateLayout(); Arrows(k); }
        }

        // Le titre « Autres jeux » ne sert que s'il y a autre chose au-dessus.
        static void Head()
        {
            F<FrameworkElement>("RecentPart").Visibility = recents.Count > 0 && !shelfOff.Contains("recents") ? Visibility.Visible : Visibility.Collapsed; F<FrameworkElement>("PinPart").Visibility = pinned.Count > 0 && !shelfOff.Contains("pins") ? Visibility.Visible : Visibility.Collapsed;
            F<FrameworkElement>("Titles").Visibility = shelfOff.Contains("mine") ? Visibility.Collapsed : Visibility.Visible; F<FrameworkElement>("OthersPart").Visibility = shelfOff.Contains("others") ? Visibility.Collapsed : Visibility.Visible;
            bool others = F<ItemsControl>("Others").Items.Count > 0, above = recents.Count + pinned.Count > 0; F<FrameworkElement>("OthersTitle").Visibility = others && (above || F<ItemsControl>("Titles").Items.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
            if (titles.Count > 0 || above) F<FrameworkElement>("NoTitle").Visibility = Visibility.Collapsed;
        }

        static void Recent(UIElement b, RecentVm r, string what)
        {
            string id = recentFor; AccVm a = null; foreach (var x in people) if (x.Id == id) a = x; if (a == null) return; read = ""; string go = r.Pin ? "pinjoin" : "pastjoin";
            if (what == "rjoin") { With(b, a, me => Send(go, me, r.Key, 0), me => Send(go, me, r.Key, 1)); return; }
            var m = Menu(b); int at = pinned.IndexOf(r);
            if (r.Pin)
            {
                if (at > 0) Item(m, L.T("Déplacer à gauche"), () => Send("pinmove", id, r.Key, pinned[at - 1].Key)); if (at < pinned.Count - 1) Item(m, L.T("Déplacer à droite"), () => Send("pinmove", id, r.Key, at + 2 < pinned.Count ? pinned[at + 2].Key : ""));
                Item(m, L.T("Détacher"), () => Send("unpin", id, r.Key));
            }
            else
            {
                if (r.Private) Item(m, r.Pinned ? L.T("Détacher des serveurs épinglés") : L.T("Épingler ce serveur"), () => Send("pinpast", id, r.Key));
                if (!InShelf(r.Universe)) Item(m, L.T("Ajouter à mes jeux"), () => Send("gameadd", r.Place)); Item(m, L.T("Retirer des jeux récents"), () => Send("pastdrop", id, r.Key));
            }
            m.IsOpen = true;
        }

        // ------------------------------------------------------------ ranger les épingles à la souris

        static RecentVm pinGrab, pinHeld; static Point pinFrom; static DateTime pinTurned;

        static void PinDrag()
        {
            var l = F<ItemsControl>("Pins"); l.PreviewMouseLeftButtonDown += (s, e) => { pinGrab = Up<Button>(e.OriginalSource, "rmore") != null ? null : ((FrameworkElement)e.OriginalSource).DataContext as RecentVm; pinFrom = e.GetPosition(l); };
            l.PreviewMouseMove += (s, e) =>
            {
                if (pinGrab == null || e.LeftButton != MouseButtonState.Pressed) return; var p = e.GetPosition(l);
                if (pinHeld == null) { if (pinned.Count < 2 || Math.Abs(p.X - pinFrom.X) + Math.Abs(p.Y - pinFrom.Y) < 8) return; pinHeld = pinGrab; pinHeld.Held = true; l.CaptureMouse(); }
                PinOver(p); e.Handled = true;
            };
            // Prendre la souris à la carte annule son clic : lâcher ne lance donc rien.
            l.PreviewMouseLeftButtonUp += (s, e) => { pinGrab = null; if (pinHeld == null) return; e.Handled = true; PinDrop(); l.ReleaseMouseCapture(); }; l.LostMouseCapture += delegate { PinDrop(); };
        }

        static void PinOver(Point p)
        {
            var l = F<ItemsControl>("Pins"); var v = F<ScrollViewer>("PinView"); int from = pinned.IndexOf(pinHeld), to = from; if (from < 0) return;
            for (int i = 0; i < pinned.Count; i++) { var c = l.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement; if (c == null) continue; var at = c.TransformToAncestor(l).Transform(new Point()); if (p.X >= at.X && p.X < at.X + c.ActualWidth && p.Y >= at.Y - 30 && p.Y < at.Y + c.ActualHeight + 30) to = i; }
            if (to != from) pinned.Move(from, to);
            // Au bord de la bande, elle avance d'une carte.
            double x = l.TransformToAncestor(v).Transform(p).X; if ((DateTime.UtcNow - pinTurned).TotalMilliseconds > 450 && (x < 24 || x > v.ViewportWidth - 24)) { pinTurned = DateTime.UtcNow; Smooth.Slide(v, Math.Round(Smooth.Goal(v) / Wide + (x < 24 ? -1 : 1)) * Wide); }
        }

        static void PinDrop()
        {
            var r = pinHeld; if (r == null) return; pinHeld = null; r.Held = false; int k = pinned.IndexOf(r); recentSig = ""; Send("pinmove", recentFor, r.Key, k + 1 < pinned.Count ? pinned[k + 1].Key : "");
        }
    }
}
