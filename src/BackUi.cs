using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace RobloxHub
{
    // L'image de fond choisie par l'utilisateur. Une copie est gardée dans les données de l'app : l'originale peut bouger ou disparaître.
    static partial class Ui
    {
        const int BackWide = 1920; static BitmapSource back; static int backSeen = 35, backBlur; static bool backing;
        static string BackFile { get { return Path.Combine(Cfg.Dir, "fond.jpg"); } }
        static string BackNote { get { return Path.Combine(Cfg.Dir, "fond.ini"); } }

        static void Backdrops()
        {
            F<Button>("BackPick").Click += delegate
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = L.T("Choisir une image de fond"), Filter = L.T("Images") + "|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif;*.tif;*.tiff" };
                if (d.ShowDialog(win) == true) SetBack(d.FileName);
            };
            F<Button>("BackDrop").Click += delegate { back = null; try { File.Delete(BackFile); File.Delete(BackNote); } catch (IOException) { } catch (UnauthorizedAccessException) { } BackSay(""); BackShow(); };
            // Le flou est calculé une fois, quand le curseur s'arrête.
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) }; wait.Tick += delegate { wait.Stop(); BackPaint(); BackKeep(); };
            F<Slider>("BackSeen").ValueChanged += (s, e) => { backSeen = (int)e.NewValue; BackWords(); F<UIElement>("BackVeil").Opacity = 1 - backSeen / 100.0; BackInk(); if (!backing) { wait.Stop(); wait.Start(); } };
            F<Slider>("BackBlur").ValueChanged += (s, e) => { backBlur = (int)e.NewValue; BackWords(); if (!backing) { wait.Stop(); wait.Start(); } };
            if (File.Exists(BackFile)) try
            {
                back = BackRead(BackFile); string[] q = File.Exists(BackNote) ? File.ReadAllText(BackNote).Split('|') : new string[0]; int n;
                if (q.Length > 1 && int.TryParse(q[0], out n)) backSeen = Math.Max(5, Math.Min(100, n)); if (q.Length > 1 && int.TryParse(q[1], out n)) backBlur = Math.Max(0, Math.Min(40, n));
            }
            catch (Exception e) { if (!BackBad(e)) throw; back = null; }
            BackShow();
        }

        // Une image abîmée ou un format inconnu de Windows ne doit jamais gêner l'app.
        static bool BackBad(Exception e) { return e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is FileFormatException || e is ArgumentException || e is OverflowException || e is System.Runtime.InteropServices.COMException || e is OutOfMemoryException; }

        static void SetBack(string file)
        {
            try
            {
                var b = BackRead(file); var j = new JpegBitmapEncoder { QualityLevel = 92 }; j.Frames.Add(BitmapFrame.Create(b)); Directory.CreateDirectory(Cfg.Dir); string tmp = BackFile + ".tmp"; using (var o = File.Create(tmp)) j.Save(o);
                File.Delete(BackFile); File.Move(tmp, BackFile); back = b;
                // Départ lisible : une image claire se montre moins sur un thème sombre, et l'inverse sur un thème clair.
                double light = BackLight(b), dark = (Theme.P.Canvas.R + Theme.P.Canvas.G + Theme.P.Canvas.B) / 765.0 < 0.5 ? light : 1 - light; backSeen = (int)Math.Max(18, Math.Min(50, 17 / Math.Max(0.05, dark))); backBlur = 0; BackSay(""); BackKeep(); BackShow();
            }
            catch (Exception e) { if (!BackBad(e)) throw; BackSay(L.T("Cette image n'a pas pu être lue. Essaie un fichier JPG ou PNG.")); }
        }

        static void BackSay(string s) { var t = F<TextBlock>("BackSays"); t.Text = s; t.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible; }
        static void BackKeep() { if (back == null) return; try { File.WriteAllText(BackNote, backSeen + "|" + backBlur); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

        // Réduite à la largeur d'un écran, et remise droite : un téléphone enregistre souvent ses photos couchées, avec une note pour les tourner.
        static BitmapSource BackRead(string file)
        {
            BitmapFrame f; using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) f = BitmapDecoder.Create(s, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
            int turn = 0; try { var m = f.Metadata as BitmapMetadata; object o = m == null ? null : m.GetQuery("/app1/ifd/{ushort=274}"); if (o != null) { int n = Convert.ToInt32(o); turn = n == 3 ? 180 : n == 6 ? 90 : n == 8 ? 270 : 0; } } catch (NotSupportedException) { } catch (InvalidOperationException) { } catch (ArgumentException) { }
            double k = Math.Min(1, (double)BackWide / Math.Max(f.PixelWidth, f.PixelHeight)); var t = new TransformGroup(); t.Children.Add(new ScaleTransform(k, k)); t.Children.Add(new RotateTransform(turn));
            var v = new WriteableBitmap(new FormatConvertedBitmap(new TransformedBitmap(f, t), PixelFormats.Bgr24, null, 0)); v.Freeze(); return v;
        }

        // Clarté moyenne, de 0 à 1.
        static double BackLight(BitmapSource b)
        {
            var s = new FormatConvertedBitmap(new TransformedBitmap(b, new ScaleTransform(Math.Min(1, 32.0 / b.PixelWidth), Math.Min(1, 32.0 / b.PixelHeight))), PixelFormats.Gray8, null, 0); int w = s.PixelWidth, h = s.PixelHeight; var p = new byte[w * h]; s.CopyPixels(p, w, 0); double n = 0; foreach (byte x in p) n += x; return n / p.Length / 255;
        }

        static void BackShow()
        {
            bool on = back != null; foreach (string n in new[] { "Backdrop", "BackTune", "BackDrop" }) F<FrameworkElement>(n).Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            backing = true; F<Slider>("BackSeen").Value = backSeen; F<Slider>("BackBlur").Value = backBlur; backing = false; BackWords(); F<UIElement>("BackVeil").Opacity = 1 - backSeen / 100.0;
            F<Button>("BackPick").Content = on ? L.T("Changer…") : L.T("Choisir…"); var mini = F<Border>("BackMini"); if (on) mini.Background = new ImageBrush(back) { Stretch = Stretch.UniformToFill }; else mini.SetResourceReference(Border.BackgroundProperty, "Raised"); BackInk(); BackPaint(); Wear();
        }

        // Plus l'image se voit, plus les textes gris se rapprochent de la couleur du texte principal. Aussi appelé quand le thème change.
        static void BackInk()
        {
            double k = back == null ? 0 : Math.Min(0.85, backSeen / 55.0); var r = Application.Current.Resources; Func<System.Drawing.Color, Brush> near = c => { var i = Theme.P.Ink; Func<int, int, int> mix = (a, b) => (int)(a + (b - a) * k); return Paint(System.Drawing.Color.FromArgb(mix(c.R, i.R), mix(c.G, i.G), mix(c.B, i.B))); };
            r["Mute"] = near(Theme.P.Mute); r["Body"] = near(Theme.P.Body);
        }

        static void BackWords() { F<TextBlock>("BackSeenText").Text = L.T("Visibilité : ") + backSeen + " %"; F<TextBlock>("BackBlurText").Text = backBlur == 0 ? L.T("Flou : aucun") : L.T("Flou : ") + backBlur; }

        static void BackPaint()
        {
            var i = F<Image>("Back"); if (back == null) { i.Source = null; return; } if (backBlur == 0) { i.Source = back; return; }
            // Calculé en petit : floue, l'image n'a plus de détails à perdre.
            double k = Math.Min(1, 960.0 / back.PixelWidth); int w = Math.Max(1, (int)(back.PixelWidth * k)), h = Math.Max(1, (int)(back.PixelHeight * k)); double edge = backBlur * 1.5; var v = new DrawingVisual { Effect = new BlurEffect { Radius = backBlur, RenderingBias = RenderingBias.Quality } };
            using (var d = v.RenderOpen()) d.DrawImage(back, new Rect(-edge, -edge * h / w, w + 2 * edge, h + 2 * edge * h / w)); var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); i.Source = r;
        }
    }
}
