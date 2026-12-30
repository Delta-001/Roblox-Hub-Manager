using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;

namespace RobloxHub
{
    // Repère un autre jeu lancé en plein écran, bordure ou non. Lecture seule, toutes les 2 secondes.
    class Gaming
    {
        // Heavy : en dessous de cette mémoire (Mo), ce n'est pas un gros jeu. Sure : secondes au premier plan avant d'y croire. Gone : secondes sans fenêtre avant de le dire fermé.
        const int Heavy = 300, Sure = 6, Gone = 12;
        // Plein écran sans être un jeu : navigateurs, vidéos, présentations, outils.
        static readonly HashSet<string> others = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "arc", "zen", "explorer", "vlc", "mpc-hc64", "mpc-be64", "mpv", "PotPlayerMini64", "wmplayer", "Microsoft.Media.Player", "Video.UI", "ApplicationFrameHost",
            "POWERPNT", "obs64", "Discord", "Spotify", "Code", "devenv", "mstsc", "vmware", "VirtualBoxVM", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "LockApp", "claude", "Netflix"
        };

        IntPtr found, window; uint pid; double since = -1, lost = -1;
        // Le nom du jeu en cours. null : aucun.
        public string Name { get; private set; }

        // Vrai si la réponse vient de changer.
        public bool Look(bool wanted, double now)
        {
            if (Name != null)
            {
                bool alive = Native.IsWindow(window) && Native.Pid(window) == pid; if (alive) lost = -1; else if (lost < 0) lost = now;
                // Changer de résolution recrée parfois la fenêtre : tant que le jeu tourne, on patiente un peu.
                if (wanted && (alive || now - lost < Gone && Runs(pid))) return false;
                Name = null; since = -1; return true;
            }
            if (!wanted) return false;
            IntPtr h = Native.GetForegroundWindow(); if (!Full(h)) { since = -1; return false; }
            if (h != found || since < 0) { found = h; since = now; return false; }
            if (now - since < Sure) return false;
            uint p = Native.Pid(h); string exe = Native.ExeName(p); if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = exe.Substring(0, exe.Length - 4);
            if (exe == "" || others.Contains(exe) || Engine.IsRobloxProcess(p) || Size(p) < Heavy) return false;
            window = h; pid = p; lost = -1; Name = exe; return true;
        }

        // Une fenêtre sans barre de titre qui couvre tout son écran.
        static bool Full(IntPtr h)
        {
            if (h == IntPtr.Zero || h == Native.GetShellWindow() || !Native.IsWindowVisible(h) || Native.Pid(h) == (uint)Process.GetCurrentProcess().Id) return false;
            if ((Native.GetWindowLongPtr(h, -16).ToInt64() & 0xC00000) == 0xC00000) return false;
            string c = Native.Class(h); if (c == "WorkerW" || c == "Progman") return false;
            Native.RECT r; if (!Native.GetWindowRect(h, out r)) return false; var b = Screen.FromHandle(h).Bounds;
            return r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom;
        }

        static bool Runs(uint pid) { return Size(pid) >= 0; }

        static long Size(uint pid)
        {
            try { using (var p = Process.GetProcessById((int)pid)) return p.WorkingSet64 >> 20; }
            catch (ArgumentException) { return -1; } catch (InvalidOperationException) { return -1; } catch (System.ComponentModel.Win32Exception) { return -1; }
        }
    }
}
