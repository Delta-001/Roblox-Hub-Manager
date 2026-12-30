using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RobloxHub
{
    // Une partie récente d'un compte, dans l'onglet Jeux.
    public class RecentVm : Vm
    {
        public readonly string Key, Universe, Place; int version = -1;
        public RecentVm(string[] q, string who) { Key = q[1]; Title = q[2]; Universe = q[3]; Place = q[4]; Private = q[5] == "1"; Kind = q[6]; When = q[7]; Tip = Title + "\n" + Kind + " · " + When + L.T("\nClique pour y retourner avec ") + who; }
        public string Title { get; private set; } public string Kind { get; private set; } public string When { get; private set; } public bool Private { get; private set; } public string Tip { get; private set; }
        public string Letter { get { return Title == "" ? "" : Title.Substring(0, 1).ToUpperInvariant(); } }
        public Brush Picture { get { return Get<Brush>("Picture", Brushes.Transparent); } }
        public void Look(int faces) { if (faces == version) return; version = faces; if (Has("Picture")) return; var b = Ui.Picture(Roblox.PicturePath(Universe), 200); if (b != null) Put("Picture", b); }
    }

    static partial class Ui
    {
        // recents : toutes les parties du compte. recentShown : celles à l'écran.
        static readonly List<RecentVm> recents = new List<RecentVm>(); static readonly ObservableCollection<RecentVm> recentShown = new ObservableCollection<RecentVm>(); static readonly List<string[]> memory = new List<string[]>();
        // Deux rangées au départ. Wide : largeur d'une carte, marge comprise.
        const int Lines = 2, Wide = 264; static string recentFor = ""; static bool recentAll; static int recentFaces;

        static void Recalls()
        {
            F<ItemsControl>("Recents").ItemsSource = recentShown; var page = F<FrameworkElement>("Page5");
            page.IsVisibleChanged += delegate { recentFor = ""; Recall(-1); }; F<ScrollViewer>("Page5").ScrollChanged += (s, e) => { if (e.ViewportWidthChange != 0) Spread(); };
            F<Button>("RecentAll").Click += delegate { recentAll = !recentAll; Spread(); };
        }

        // Demande les parties du compte choisi, seulement si l'onglet est ouvert. Le moteur prévient ensuite tout seul. faces : version des images, -1 si inconnue.
        static void Recall(int faces)
        {
            if (faces >= 0) { recentFaces = faces; foreach (var r in recents) r.Look(faces); }
            string id = Me(); if (!F<FrameworkElement>("Page5").IsVisible || id == recentFor) return;
            recentFor = id; recentAll = false; if (id != "") Send("recent", id); else { recents.Clear(); Spread(); }
        }

        static void Remember(string[][] got)
        {
            if (got.Length == 0 || got[0][1] != recentFor) return; var me = Mine(); string who = me == null ? "" : me.Name;
            recents.Clear(); foreach (var q in got) if (q[0] == "RL") { var r = new RecentVm(q, who); r.Look(recentFaces); recents.Add(r); }
            F<TextBlock>("RecentWho").Text = who; recentShown.Clear(); Spread();
        }

        static void Spread()
        {
            int row = Math.Max(1, (int)((F<ScrollViewer>("Page5").ViewportWidth - 8) / Wide)), few = Lines * row, n = recentAll ? recents.Count : Math.Min(few, recents.Count);
            while (recentShown.Count > n) recentShown.RemoveAt(recentShown.Count - 1); for (int i = recentShown.Count; i < n; i++) recentShown.Add(recents[i]);
            var all = F<Button>("RecentAll"); all.Visibility = recents.Count > few ? Visibility.Visible : Visibility.Collapsed; all.Content = recentAll ? L.T("Voir moins") : L.T("Tout voir (") + recents.Count + ")";
            F<FrameworkElement>("RecentPart").Visibility = recents.Count > 0 ? Visibility.Visible : Visibility.Collapsed; Head();
        }

        // Le titre « Autres jeux » ne sert que s'il y a autre chose au-dessus.
        static void Head()
        {
            bool others = F<ItemsControl>("Others").Items.Count > 0; F<FrameworkElement>("OthersTitle").Visibility = others && (recents.Count > 0 || F<ItemsControl>("Titles").Items.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
            if (titles.Count > 0 || recents.Count > 0) F<FrameworkElement>("NoTitle").Visibility = Visibility.Collapsed;
        }

        static void Recent(Button b, RecentVm r, string what)
        {
            string id = recentFor; AccVm a = null; foreach (var x in people) if (x.Id == id) a = x; if (a == null) return; read = "";
            if (what == "rjoin") { With(b, a, me => Send("pastjoin", me, r.Key, 0), me => Send("pastjoin", me, r.Key, 1)); return; }
            var m = Menu(b); if (!InShelf(r.Universe)) Item(m, L.T("Ajouter à mes jeux"), () => Send("gameadd", r.Place)); Item(m, L.T("Retirer des jeux récents"), () => Send("pastdrop", id, r.Key)); m.IsOpen = true;
        }
    }
}
