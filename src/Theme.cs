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
            }
        };

        public static int Index { get; private set; }
        public static Palette P { get { return All[Index]; } }
        public static void Set(int i) { Index = i < 0 || i >= All.Length ? 0 : i; }
    }
}
