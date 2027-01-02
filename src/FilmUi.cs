using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace RobloxHub
{
    // La vidéo d'une grosse version, jouée une seule fois : au premier lancement après la mise à jour. Elle vient de la Release, pour que l'exe reste léger, et elle est effacée aussitôt vue.
    // Sans Internet, sans lecteur vidéo ou si elle tarde trop, on passe directement aux nouveautés.
    static partial class Ui
    {
        static readonly Version FilmOf = new Version(1, 2, 0);
        const string FilmFrom = "https://github.com/Delta-001/Roblox-Hub-Manager/releases/download/1.2.0/", FilmFr = "67f4e9b5126efe29faa60727da6b3f93db0f70658d359176495205f9037087ba", FilmEn = "7ed34669c08a1e99a387bb304c1389adb80ba01dc804c62226b2361f88d0d9f2";
        const int FilmWait = 15, FilmMost = 12000000;
        static MediaElement film; static Action filmNext; static DispatcherTimer filmClock; static DateTime filmLimit; static bool filmOn, filmQuiet; static int filmTurn;

        static string FilmFile { get { return Path.Combine(Cfg.Dir, "film.mp4"); } }
        static bool FilmDue(Version old) { return old < FilmOf && new Version(Updater.Mine.Major, Updater.Mine.Minor, Math.Max(0, Updater.Mine.Build)) >= FilmOf; }

        static void FilmPlay(string title, Action next)
        {
            filmNext = next; int turn = ++filmTurn; filmLimit = DateTime.UtcNow.AddSeconds(FilmWait); F<TextBlock>("FilmName").Text = title; FilmSound(); F<UIElement>("FilmWait").Visibility = Visibility.Visible;
            F<Button>("FilmSkip").Click += delegate { FilmEnd(); }; F<Button>("FilmMute").Click += delegate { filmQuiet = !filmQuiet; FilmSound(); };
            win.PreviewKeyDown += (s, e) => { if (filmNext != null && e.Key == Key.Escape) { FilmEnd(); e.Handled = true; } };
            win.StateChanged += delegate { if (film == null || !filmOn) return; if (win.WindowState == WindowState.Minimized) film.Pause(); else film.Play(); };
            F<Grid>("Film").Visibility = Visibility.Visible; ThumbView.Blind = true; Follow(300); Fade(F<FrameworkElement>("FilmBox"));
            filmClock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) }; filmClock.Tick += delegate { FilmTick(); }; filmClock.Start();
            string file = FilmFile, url = FilmFrom + (L.En ? "prism-en.mp4" : "prism-fr.mp4"), sha = L.En ? FilmEn : FilmFr;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                try
                {
                    byte[] b = Web.Bytes(url, FilmMost); string h; using (var x = SHA256.Create()) h = BitConverter.ToString(x.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
                    if (h == sha) { File.WriteAllBytes(file, b); ok = true; }
                }
                catch (WebException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
                win.Dispatcher.BeginInvoke((Action)(() => { if (turn != filmTurn || filmNext == null) FilmWipe(); else if (ok) FilmShow(file); else FilmEnd(); }));
            });
        }

        static void FilmShow(string file)
        {
            try
            {
                film = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Stretch = Stretch.Uniform, Opacity = 0, ScrubbingEnabled = false };
                film.MediaOpened += delegate { filmOn = true; F<UIElement>("FilmWait").Visibility = Visibility.Collapsed; if (film != null) film.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250))); if (film != null && win.WindowState == WindowState.Minimized) film.Pause(); };
                film.MediaEnded += delegate { FilmEnd(); }; film.MediaFailed += delegate { FilmEnd(); };
                F<Grid>("FilmScreen").Children.Insert(0, film); film.Source = new Uri(file); FilmSound(); film.Play();
            }
            catch (InvalidOperationException) { FilmEnd(); } // Windows sans lecteur vidéo (éditions N)
            catch (NotSupportedException) { FilmEnd(); }
        }

        static void FilmTick()
        {
            if (!filmOn) { if (DateTime.UtcNow > filmLimit) FilmEnd(); return; }
            if (film != null && film.NaturalDuration.HasTimeSpan) F<ScaleTransform>("FilmDone").ScaleX = Math.Min(1, film.Position.TotalSeconds / Math.Max(1, film.NaturalDuration.TimeSpan.TotalSeconds));
        }

        static void FilmSound()
        {
            if (film != null) film.Volume = filmQuiet ? 0 : 0.5; F<TextBlock>("FilmMuteIcon").Text = filmQuiet ? "\uE74F" : "\uE767";
            string s = filmQuiet ? L.T("Remettre le son") : L.T("Couper le son"); F<Button>("FilmMute").ToolTip = s; System.Windows.Automation.AutomationProperties.SetName(F<Button>("FilmMute"), s);
        }

        static void FilmEnd()
        {
            var next = filmNext; if (next == null) return; filmNext = null; filmOn = false; filmClock.Stop(); var old = film; film = null;
            if (old != null) { try { old.Stop(); old.Close(); old.Source = null; } catch (InvalidOperationException) { } F<Grid>("FilmScreen").Children.Remove(old); }
            F<Grid>("Film").Visibility = Visibility.Collapsed; ThumbView.Blind = false; next();
            // Le lecteur de Windows lâche le fichier un peu après.
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; int tries = 0; t.Tick += delegate { if (FilmWipe() || ++tries > 10) t.Stop(); }; t.Start();
        }

        static bool FilmWipe() { try { if (File.Exists(FilmFile)) File.Delete(FilmFile); return true; } catch (IOException) { } catch (UnauthorizedAccessException) { } return false; }
    }
}
