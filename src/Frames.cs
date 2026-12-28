using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace RobloxHub
{
    // La limite de FPS de Roblox, dans son propre fichier de réglages. Il la lit au lancement et la réécrit en se fermant.
    static class Frames
    {
        // Le menu de Roblox s'arrête à 240. Au-delà, il accepte la valeur et s'arrête de lui-même vers 1000 (constaté le 28/12/2026).
        public const int Free = 10000, Usual = 240;
        static readonly Regex Line = new Regex("(<int name=\"FramerateCap\">)(-?[0-9]{1,9})(</int>)");

        static string Find()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox"), best = null; int top = -1; if (!Directory.Exists(dir)) return null;
            foreach (string f in Directory.GetFiles(dir, "GlobalBasicSettings_*.xml")) { var m = Regex.Match(Path.GetFileName(f), "^GlobalBasicSettings_([0-9]{1,6})\\.xml$"); int n; if (m.Success && (n = int.Parse(m.Groups[1].Value)) > top) { top = n; best = f; } }
            return best;
        }

        // Un Roblox ouvert remettrait sa valeur en se fermant.
        public static bool Busy { get { var l = Process.GetProcessesByName(Engine.Exe); foreach (var p in l) p.Dispose(); return l.Length > 0; } }

        // null : fichier absent, illisible ou sans ce réglage.
        public static int? Read()
        {
            try { string f = Find(); if (f == null) return null; var m = Line.Matches(File.ReadAllText(f)); return m.Count == 1 ? int.Parse(m[0].Groups[2].Value) : (int?)null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        // Ne change que ce nombre, et remplace le fichier d'un coup pour ne jamais le laisser à moitié écrit.
        public static bool Write(int value)
        {
            string tmp = null;
            try
            {
                string f = Find(); if (f == null) return false; byte[] raw = File.ReadAllBytes(f); bool bom = raw.Length > 2 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF; var utf = new UTF8Encoding(false, true);
                string s = utf.GetString(raw, bom ? 3 : 0, raw.Length - (bom ? 3 : 0)); if (Line.Matches(s).Count != 1) return false;
                s = Line.Replace(s, m => m.Groups[1].Value + value + m.Groups[3].Value); tmp = f + ".hub"; File.WriteAllText(tmp, s, new UTF8Encoding(bom)); File.Replace(tmp, f, null); return true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (DecoderFallbackException) { }
            try { if (tmp != null) File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return false;
        }
    }
}
