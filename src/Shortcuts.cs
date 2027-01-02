using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace RobloxHub
{
    // Les raccourcis clavier globaux. Mod : 1 Alt, 2 Ctrl, 4 Maj, 8 Windows, comme RegisterHotKey. Vk à 0 : aucun.
    static class Shortcuts
    {
        public static readonly string[] Keys = { "pause", "peek", "mute", "open", "dark", "tile", "orb" };
        static uint[] Usual(string k) { return k == "pause" ? new uint[] { 3, 'P' } : k == "peek" ? new uint[] { 3, 'R' } : k == "mute" ? new uint[] { 3, 'M' } : new uint[] { 0, 0 }; }

        public static Dictionary<string, uint[]> Read(string s)
        {
            var d = new Dictionary<string, uint[]>(); foreach (string k in Keys) d[k] = Usual(k);
            foreach (string p in (s ?? "").Split(';')) { var q = p.Split(':'); uint m, v; if (q.Length == 3 && d.ContainsKey(q[0]) && uint.TryParse(q[1], out m) && uint.TryParse(q[2], out v) && (v == 0 || Valid(m, v))) d[q[0]] = new[] { v == 0 ? 0 : m, v }; }
            return d;
        }

        public static string Write(Dictionary<string, uint[]> d) { var l = new List<string>(); foreach (string k in Keys) l.Add(k + ":" + d[k][0] + ":" + d[k][1]); return string.Join(";", l); }

        // Une touche seule gênerait partout : il faut Ctrl, Alt ou Windows avec, sauf pour les touches F1 à F24. F15 est celle de l'anti-AFK.
        public static bool Valid(uint mod, uint vk) { bool f = vk >= 0x70 && vk <= 0x87; return mod < 16 && vk > 7 && vk < 255 && !(vk >= 0x10 && vk <= 0x12) && !(vk >= 0xA0 && vk <= 0xA5) && vk != 0x5B && vk != 0x5C && ((mod & 11) != 0 || f && !(vk == 126 && mod == 0)); }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetKeyNameText(int l, StringBuilder b, int n);

        // « Ctrl », « Alt », « P »… Le nom vient du clavier de l'utilisateur.
        public static List<string> Parts(uint mod, uint vk)
        {
            var l = new List<string>(); if ((mod & 2) != 0) l.Add("Ctrl"); if ((mod & 1) != 0) l.Add("Alt"); if ((mod & 4) != 0) l.Add(L.T("Maj")); if ((mod & 8) != 0) l.Add("Win"); if (vk == 0) return l;
            if (vk >= 'A' && vk <= 'Z' || vk >= '0' && vk <= '9') l.Add(((char)vk).ToString()); else if (vk >= 0x70 && vk <= 0x87) l.Add("F" + (vk - 0x6F));
            else { bool far = vk >= 0x21 && vk <= 0x28 || vk == 0x2D || vk == 0x2E || vk == 0x6F || vk == 0x90; var b = new StringBuilder(60); int scan = (int)Native.MapVirtualKey(vk, 0); l.Add(scan > 0 && GetKeyNameText(scan << 16 | (far ? 1 << 24 : 0), b, 60) > 0 ? b.ToString() : L.T("Touche ") + vk); }
            return l;
        }
        public static string Text(uint[] k) { return k[1] == 0 ? "" : string.Join("+", Parts(k[0], k[1])); }
    }
}
