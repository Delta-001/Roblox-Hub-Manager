using System;
using System.Drawing;

namespace RobloxHub
{
    // Canvas à Raised : fonds, du plus profond au plus proche. Primary : l'action principale. On : actif ou protégé.
    class Palette
    {
        public string Name;
        public Color Canvas, Surface, Raised, Hair, Hover, HairStrong, Ink, Body, Mute, Primary, Pressed, OnPrimary, On, Knob, OnKnob, Warn, Alert;
    }

    static class Theme
    {
        static Color C(uint rgb) { return Color.FromArgb(unchecked((int)(0xFF000000 | rgb))); }

        public static readonly Palette[] All =
        {
            new Palette
            {
                Name = "Nuit", Canvas = C(0x07080A), Surface = C(0x0D0D0D), Raised = C(0x161718), Hair = C(0x242728), Hover = C(0x2E3032), HairStrong = Color.FromArgb(41, 255, 255, 255),
                Ink = C(0xF4F4F6), Body = C(0xCDCDCD), Mute = C(0x9C9C9D), Primary = C(0xFFFFFF), Pressed = C(0xE8E8E8), OnPrimary = C(0x000000),
                On = C(0x59D499), Knob = C(0xCDCDCD), OnKnob = C(0x07080A), Warn = C(0xFFC533), Alert = C(0xFF6161)
            },
            new Palette
            {
                Name = "Indigo", Canvas = C(0x0A0D3A), Surface = C(0x141846), Raised = C(0x1E2353), Hair = C(0x2D3370), Hover = C(0x363D80), HairStrong = Color.FromArgb(56, 255, 255, 255),
                Ink = C(0xFFFFFF), Body = C(0xD9DBF2), Mute = C(0xA9ADD6), Primary = C(0xFFFFFF), Pressed = C(0xE4E6FA), OnPrimary = C(0x0A0D3A),
                On = C(0x35ED7E), Knob = C(0xD9DBF2), OnKnob = C(0x0A0D3A), Warn = C(0xFFD35C), Alert = C(0xFF7D90)
            },
            new Palette
            {
                Name = "Prune", Canvas = C(0x241B2F), Surface = C(0x2E2239), Raised = C(0x3A2A45), Hair = C(0x4A3856), Hover = C(0x5C476A), HairStrong = Color.FromArgb(64, 255, 230, 210),
                Ink = C(0xFFF1E0), Body = C(0xE9D8DC), Mute = C(0xCDB8C8), Primary = C(0xFFB38A), Pressed = C(0xFFC8A8), OnPrimary = C(0x2A1F36),
                On = C(0xFFB38A), Knob = C(0xE9D8DC), OnKnob = C(0x2A1F36), Warn = C(0xFFD66E), Alert = C(0xFF8FA3)
            },
            new Palette
            {
                Name = "Clair", Canvas = C(0xF4F4F6), Surface = C(0xFFFFFF), Raised = C(0xF2F2F4), Hair = C(0xDCDDE0), Hover = C(0xE4E5E8), HairStrong = Color.FromArgb(56, 0, 0, 0),
                Ink = C(0x111214), Body = C(0x33363A), Mute = C(0x5F6368), Primary = C(0x111214), Pressed = C(0x33363A), OnPrimary = C(0xFFFFFF),
                On = C(0x17834F), Knob = C(0x5F6368), OnKnob = C(0xFFFFFF), Warn = C(0x805300), Alert = C(0xC62F2F)
            },
            new Palette
            {
                Name = "Océan", Canvas = C(0x06141B), Surface = C(0x0B1E28), Raised = C(0x122A37), Hair = C(0x1F3D4D), Hover = C(0x294E61), HairStrong = Color.FromArgb(50, 255, 255, 255),
                Ink = C(0xEEF8FC), Body = C(0xC6DCE6), Mute = C(0x93B0BE), Primary = C(0x5CC8F2), Pressed = C(0x86D7F6), OnPrimary = C(0x04141B),
                On = C(0x5CC8F2), Knob = C(0xC6DCE6), OnKnob = C(0x06141B), Warn = C(0xFFD166), Alert = C(0xFF7F7F)
            },
            new Palette
            {
                Name = "Forêt", Canvas = C(0x0A130D), Surface = C(0x101C14), Raised = C(0x18281D), Hair = C(0x283D2E), Hover = C(0x34503C), HairStrong = Color.FromArgb(50, 255, 255, 255),
                Ink = C(0xF0F7EF), Body = C(0xCBDCCB), Mute = C(0x9AB09C), Primary = C(0xA3D977), Pressed = C(0xBBE598), OnPrimary = C(0x0A130D),
                On = C(0xA3D977), Knob = C(0xCBDCCB), OnKnob = C(0x0A130D), Warn = C(0xFFCF5C), Alert = C(0xFF8A75)
            },
            new Palette
            {
                Name = "Rubis", Canvas = C(0x15070B), Surface = C(0x200C12), Raised = C(0x2E131B), Hair = C(0x46202B), Hover = C(0x5C2B39), HairStrong = Color.FromArgb(50, 255, 255, 255),
                Ink = C(0xFFF0F2), Body = C(0xEBCDD3), Mute = C(0xC49DA6), Primary = C(0xFF6B86), Pressed = C(0xFF8CA1), OnPrimary = C(0x1A0509),
                On = C(0xFF6B86), Knob = C(0xEBCDD3), OnKnob = C(0x15070B), Warn = C(0xFFD166), Alert = C(0xFF9A5C)
            },
            new Palette
            {
                Name = "Graphite", Canvas = C(0x1B1C1E), Surface = C(0x232527), Raised = C(0x2D2F32), Hair = C(0x3D4043), Hover = C(0x4A4D51), HairStrong = Color.FromArgb(50, 255, 255, 255),
                Ink = C(0xF5F5F5), Body = C(0xD6D7D9), Mute = C(0xA9ACB0), Primary = C(0xF5F5F5), Pressed = C(0xDEDEDE), OnPrimary = C(0x1B1C1E),
                On = C(0x8AB4F8), Knob = C(0xD6D7D9), OnKnob = C(0x1B1C1E), Warn = C(0xFFCB4D), Alert = C(0xFF8080)
            },
            new Palette
            {
                Name = "Sable", Canvas = C(0xF3ECE0), Surface = C(0xFCF8F1), Raised = C(0xF1E9DB), Hair = C(0xDDD1BD), Hover = C(0xE6DBC7), HairStrong = Color.FromArgb(56, 0, 0, 0),
                Ink = C(0x2A2118), Body = C(0x4B3F32), Mute = C(0x6B5D4D), Primary = C(0x8A4B1F), Pressed = C(0xA35D2C), OnPrimary = C(0xFFFFFF),
                On = C(0x9A5420), Knob = C(0x6B5D4D), OnKnob = C(0xFFFFFF), Warn = C(0x7A5200), Alert = C(0xB3261E)
            },
            new Palette
            {
                Name = "Lavande", Canvas = C(0xEFECF8), Surface = C(0xFAF9FE), Raised = C(0xEEEAF8), Hair = C(0xD5CEEA), Hover = C(0xE0DAF2), HairStrong = Color.FromArgb(56, 0, 0, 0),
                Ink = C(0x1E1833), Body = C(0x40385C), Mute = C(0x5F567D), Primary = C(0x6241C5), Pressed = C(0x7656D6), OnPrimary = C(0xFFFFFF),
                On = C(0x6241C5), Knob = C(0x5F567D), OnKnob = C(0xFFFFFF), Warn = C(0x7A5200), Alert = C(0xB3265A)
            }
        };

        public static int Index { get; private set; }
        public static Palette P { get { return All[Index]; } }
        // Fond clair ou sombre.
        public static bool Light { get { return Lum(P.Canvas) > 0.3; } }

        // ------------------------------------------------------------ couleur d'accent, commune à la fenêtre et à la bulle

        // En RRGGBB, vide pour celle du thème.
        public static string Accent = "";
        public static Color? Hex(string s) { int n; return s != null && s.Length == 6 && int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out n) ? C((uint)n) : (Color?)null; }
        public static double Lum(Color c) { Func<byte, double> f = b => { double x = b / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }; return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B); }
        public static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

        // La couleur choisie, éclaircie ou foncée juste ce qu'il faut pour se voir sur le fond du thème.
        public static Color Tone
        {
            get
            {
                var c = Hex(Accent); if (c == null) return P.On; var x = c.Value; Func<byte, byte, int> mix = (a, b) => (int)(a + (b - a) * 0.12);
                for (int i = 0; i < 12 && Contrast(x, P.Surface) < 3.2; i++) x = Color.FromArgb(mix(x.R, P.Ink.R), mix(x.G, P.Ink.G), mix(x.B, P.Ink.B)); return x;
            }
        }
        // Le bouton principal : l'accent s'il est choisi, sinon celui du thème.
        public static Color Main { get { return Accent == "" ? P.Primary : Tone; } }
        public static Color MainDown { get { var c = Tone; return Accent == "" ? P.Pressed : Color.FromArgb((int)(c.R * 0.86), (int)(c.G * 0.86), (int)(c.B * 0.86)); } }
        public static Color OnMain { get { return Accent == "" ? P.OnPrimary : Contrast(Tone, Color.Black) > Contrast(Tone, Color.White) ? Color.Black : Color.White; } }
        // « accent= » dans la ligne d'apparence de config.ini.
        public static void Wear(string look) { string a = ""; foreach (string p in (look ?? "").Split(';')) if (p.StartsWith("accent=", StringComparison.Ordinal) && Hex(p.Substring(7)) != null) a = p.Substring(7).ToUpperInvariant(); Accent = a; }

        public static void Set(int i) { Index = i < 0 || i >= All.Length ? 0 : i; }
    }
}
