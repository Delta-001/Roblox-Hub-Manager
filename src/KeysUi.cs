using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace RobloxHub
{
    // Les raccourcis, modifiables un par un dans Réglages.
    static partial class Ui
    {
        // keying : l'action dont on attend les nouvelles touches, null sinon. taken : celles que Windows a refusées.
        static string keying; static Dictionary<string, uint[]> combos = Shortcuts.Read(""); static readonly HashSet<string> taken = new HashSet<string>(); static readonly Dictionary<string, Button> keyBtns = new Dictionary<string, Button>();
        static string KeyName(string k) { return k == "pause" ? L.T("Pause de tout") : k == "peek" ? L.T("Aperçu de tes comptes ouverts") : k == "mute" ? L.T("Couper ou rendre le son") : k == "open" ? L.T("Ouvrir l'app") : k == "dark" ? L.T("Éteindre les écrans") : k == "tile" ? L.T("Ranger les fenêtres Roblox") : L.T("Montrer ou cacher la bulle"); }

        static void KeysSetup()
        {
            var host = F<StackPanel>("KeyRows");
            foreach (string x in Shortcuts.Keys)
            {
                string k = x; if (host.Children.Count > 0) { var line = new Border { Height = 1, Margin = new Thickness(18, 0, 18, 0) }; line.SetResourceReference(Border.BackgroundProperty, "Hair"); host.Children.Add(line); }
                var b = new Button { Style = (Style)win.FindResource("Pill"), MinWidth = 150, ToolTip = L.T("Clique, puis appuie sur les touches voulues") }; AutomationProperties.SetName(b, L.T("Raccourci : ") + KeyName(k)); b.Click += delegate { if (keying == k) KeyStop(); else KeyWait(k); }; keyBtns[k] = b;
                var off = new Button { Style = (Style)win.FindResource("Chrome"), Width = 30, Height = 30, Margin = new Thickness(4, 0, 0, 0), Content = new System.Windows.Shapes.Path { Data = System.Windows.Media.Geometry.Parse("M0,0 L8,8 M8,0 L0,8"), StrokeThickness = 1.2 }, ToolTip = L.T("Aucun raccourci") }; ((System.Windows.Shapes.Path)off.Content).SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Mute"); AutomationProperties.SetName(off, L.T("Enlever le raccourci : ") + KeyName(k)); off.Click += delegate { KeyStop(); Send("key", k, 0, 0); };
                var right = new StackPanel { Orientation = Orientation.Horizontal }; right.Children.Add(b); right.Children.Add(off); DockPanel.SetDock(right, Dock.Right); var row = new DockPanel { Margin = new Thickness(18, 8, 14, 8) }; row.Children.Add(right); row.Children.Add(new TextBlock { Text = KeyName(k), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }); host.Children.Add(row);
            }
            F<Button>("KeyReset").Click += delegate { KeyStop(); Send("keyreset"); }; win.Deactivated += delegate { KeyStop(); }; win.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(KeyTake), true); KeyDraw(); Send("keys");
        }

        // Pendant l'attente, les raccourcis en place sont suspendus : sinon Windows les garderait pour lui.
        static void KeyWait(string k) { if (keying == null) Send("keyhold", 1); keying = k; KeySay(L.T("Appuie sur les touches. Échap annule, Retour arrière enlève le raccourci.")); KeyDraw(); }
        static void KeyStop() { if (keying == null) return; keying = null; Send("keyhold", 0); KeySay(""); KeyDraw(); }
        static void KeySay(string s) { var t = F<TextBlock>("KeyNote"); t.Text = s; t.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible; }

        static void KeyTake(object s, KeyEventArgs e)
        {
            if (keying == null) return; e.Handled = true; var key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key; uint mod = 0; var m = Keyboard.Modifiers;
            if ((m & ModifierKeys.Alt) != 0) mod |= 1; if ((m & ModifierKeys.Control) != 0) mod |= 2; if ((m & ModifierKeys.Shift) != 0) mod |= 4; if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mod |= 8; KeyGot(mod, (uint)KeyInterop.VirtualKeyFromKey(key));
        }

        static void KeyGot(uint mod, uint vk)
        {
            string k = keying; if (vk == 0x1B && mod == 0) { KeyStop(); return; } if ((vk == 8 || vk == 0x2E) && mod == 0) { KeyStop(); Send("key", k, 0, 0); return; }
            if (vk >= 0x10 && vk <= 0x12 || vk >= 0xA0 && vk <= 0xA5 || vk == 0x5B || vk == 0x5C) { keyBtns[k].Content = string.Join(" + ", Shortcuts.Parts(mod, 0)) + " + …"; return; }
            if (!Shortcuts.Valid(mod, vk)) { KeySay(vk == 126 && mod == 0 ? L.T("F15 est la touche de l'anti-AFK. Choisis-en une autre.") : L.T("Ajoute Ctrl, Alt ou Windows : cette touche seule te gênerait partout.")); Shake(keyBtns[k]); KeyDraw(); return; }
            KeyStop(); Send("key", k, mod, vk);
        }

        // Une ligne par action : nom, touches, et si Windows les a acceptées.
        static void KeyLine(string[] q) { uint m, v; if (q.Length < 5 || !combos.ContainsKey(q[1]) || !uint.TryParse(q[2], out m) || !uint.TryParse(q[3], out v)) return; combos[q[1]] = new[] { m, v }; if (q[4] == "1") taken.Remove(q[1]); else taken.Add(q[1]); KeyDraw(); }

        static void KeyDraw()
        {
            foreach (var p in keyBtns)
            {
                var c = combos[p.Key]; bool bad = taken.Contains(p.Key) && c[1] != 0; p.Value.Content = keying == p.Key ? L.T("Appuie…") : c[1] == 0 ? L.T("Aucun") : string.Join(" + ", Shortcuts.Parts(c[0], c[1])); p.Value.SetResourceReference(Control.ForegroundProperty, keying == p.Key ? "On" : bad ? "Warn" : c[1] == 0 ? "Mute" : "Ink");
                p.Value.ToolTip = bad ? L.T("Déjà pris par une autre application : choisis d'autres touches") : L.T("Clique, puis appuie sur les touches voulues");
            }
            string t = Shortcuts.Text(combos["pause"]); F<Button>(L.T("Pause")).ToolTip = L.T("Suspend l'anti-AFK, Éco et Veille") + (t == "" ? "" : " (" + t + ")");
        }
    }
}
