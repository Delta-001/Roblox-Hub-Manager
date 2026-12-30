using System;
using System.Runtime.InteropServices;
using System.Text;

namespace RobloxHub
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; public int W { get { return R - L; } } public int H { get { return B - T; } } }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUT { public uint cb, time; }
        [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit, Size = 40)] public struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        public struct THUMB
        {
            public int flags; public RECT dst, src; public byte opacity;
            [MarshalAs(UnmanagedType.Bool)] public bool visible;
            [MarshalAs(UnmanagedType.Bool)] public bool clientOnly;
        }
        [StructLayout(LayoutKind.Sequential)] public struct ACCENT { public int state, flags; public uint color; public int anim; }
        [StructLayout(LayoutKind.Sequential)] public struct WCADATA { public int attr; public IntPtr data; public int size; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte op, flags, alpha, format; }

        public delegate bool EnumProc(IntPtr h, IntPtr l);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, string l, uint f, uint ms, out IntPtr r);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, int f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [StructLayout(LayoutKind.Sequential)] public struct PLACEMENT { public int Size, Flags, Show; public POINT Min, Max; public RECT Normal; public static PLACEMENT New() { return new PLACEMENT { Size = Marshal.SizeOf(typeof(PLACEMENT)) }; } }
        [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr h, ref PLACEMENT p);
        [DllImport("user32.dll")] public static extern bool SetWindowPlacement(IntPtr h, ref PLACEMENT p);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT v, int n);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool on);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] i, int cb);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUT l);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte a, uint f);
        [DllImport("user32.dll")] public static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte a, out uint f);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc p, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern int SetWindowCompositionAttribute(IntPtr h, ref WCADATA d);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pd, ref SIZE s, IntPtr src, ref POINT ps, int key, ref BLEND b, int f);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
        [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(IntPtr dst, IntPtr src, out IntPtr t);
        [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(IntPtr t);
        [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(IntPtr t, ref THUMB p);
        [DllImport("dwmapi.dll")] public static extern int DwmQueryThumbnailSourceSize(IntPtr t, out SIZE s);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, uint f, StringBuilder s, ref uint n);
        [DllImport("kernel32.dll")] public static extern bool GetProcessAffinityMask(IntPtr h, out UIntPtr p, out UIntPtr s);
        [DllImport("kernel32.dll")] public static extern bool SetProcessAffinityMask(IntPtr h, UIntPtr m);
        [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint f);
        [DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr OpenMutex(uint access, bool inherit, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string text);

        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_LAYERED = 0x80000, WS_EX_TOPMOST = 8;
        public const uint SWP_QUIET = 0x13;
        public static readonly IntPtr HWND_BOTTOM = (IntPtr)1;

        public static string Text(IntPtr h) { var s = new StringBuilder(260); GetWindowText(h, s, 260); return s.ToString(); }
        // Change le titre d'une fenêtre, sans attendre plus de 300 ms si elle ne répond pas.
        public static void Entitle(IntPtr h, string s) { IntPtr r; SendMessageTimeout(h, 0x000C, IntPtr.Zero, s, 2, 300, out r); }
        // Éteint tous les écrans. Le message va à notre propre fenêtre : c'est Windows qui le traite.
        public static void ScreensOff(IntPtr own) { PostMessage(own, 0x112, (IntPtr)0xF170, (IntPtr)2); }
        // Cette fenêtre sera prévenue quand les écrans s'éteignent ou se rallument (message 0x218).
        public static void WatchScreens(IntPtr own) { var g = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); RegisterPowerSettingNotification(own, ref g, 0); }
        public static string Class(IntPtr h) { var s = new StringBuilder(128); GetClassName(h, s, 128); return s.ToString(); }
        public static uint Pid(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return p; }

        public static string ExeName(uint pid)
        {
            IntPtr p = OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return "";
            try
            {
                var s = new StringBuilder(1024); uint n = 1024;
                return QueryFullProcessImageName(p, 0, s, ref n) ? System.IO.Path.GetFileName(s.ToString()) : "";
            }
            finally { CloseHandle(p); }
        }

        [StructLayout(LayoutKind.Sequential)] struct USTR { public ushort Len, Max; public IntPtr Text; }
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int what, IntPtr buf, int len, out int got);

        // Processus qui a lancé celui-ci. 0 si inconnu.
        public static uint Parent(uint pid)
        {
            IntPtr p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return 0;
            IntPtr b = Marshal.AllocHGlobal(48);
            try { int n; return NtQueryInformationProcess(p, 0, b, 48, out n) == 0 ? (uint)Marshal.ReadIntPtr(b, 40).ToInt64() : 0; }
            finally { Marshal.FreeHGlobal(b); CloseHandle(p); }
        }

        // Ligne de commande d'un processus. Contient un billet de connexion : n'en garder que ce qu'on cherche, ne jamais l'écrire.
        public static string CommandLine(uint pid)
        {
            IntPtr p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return "";
            IntPtr b = Marshal.AllocHGlobal(66000);
            try
            {
                int n; if (NtQueryInformationProcess(p, 60, b, 66000, out n) != 0) return "";
                var u = (USTR)Marshal.PtrToStructure(b, typeof(USTR)); return u.Len == 0 ? "" : Marshal.PtrToStringUni(u.Text, u.Len / 2);
            }
            finally { Marshal.FreeHGlobal(b); CloseHandle(p); }
        }

        public static double IdleSeconds()
        {
            var l = new LASTINPUT { cb = 8 };
            if (!GetLastInputInfo(ref l)) return 0;
            return unchecked((uint)Environment.TickCount - l.time) / 1000.0;
        }

        public static float ScaleAt(System.Drawing.Point p)
        {
            uint x, y; var m = MonitorFromPoint(new POINT { X = p.X, Y = p.Y }, 2);
            try { return GetDpiForMonitor(m, 0, out x, out y) == 0 ? x / 96f : 1f; } catch { return 1f; }
        }

        public static void Accent(IntPtr h, int state, uint abgr)
        {
            var a = new ACCENT { state = state, color = abgr };
            int n = Marshal.SizeOf(a); IntPtr p = Marshal.AllocHGlobal(n);
            try { Marshal.StructureToPtr(a, p, false); var d = new WCADATA { attr = 19, data = p, size = n }; SetWindowCompositionAttribute(h, ref d); }
            finally { Marshal.FreeHGlobal(p); }
        }

        // Coins arrondis et filet fin autour de la fenêtre (Windows 11 ; sans effet avant).
        public static void RoundCorners(IntPtr h) { var c = Theme.P.Hover; int v = 2, line = c.R | c.G << 8 | c.B << 16; try { DwmSetWindowAttribute(h, 33, ref v, 4); DwmSetWindowAttribute(h, 34, ref line, 4); } catch { } }

        public static void UpdateThumb(IntPtr t, RECT dst, byte opacity, bool visible)
        {
            var p = new THUMB { flags = 1 | 4 | 8 | 16, dst = dst, opacity = opacity, visible = visible, clientOnly = true };
            DwmUpdateThumbnailProperties(t, ref p);
        }

        // Réveille une fenêtre réduite derrière toutes les autres, sans prendre le focus.
        public static void WakeSilently(IntPtr h)
        {
            ShowWindow(h, 4);
            SetWindowPos(h, HWND_BOTTOM, 0, 0, 0, 0, SWP_QUIET);
        }

        public static void MinimizeSilently(IntPtr h) { ShowWindow(h, 7); }

        static void Nudge()
        {
            var i = new INPUT[1];
            SendInput(1, i, 40);
        }

        public static bool Focus(IntPtr h)
        {
            for (int step = 0; step < 4; step++)
            {
                if (GetForegroundWindow() == h) return true;
                if (step == 1) Nudge();
                if (step < 2) SetForegroundWindow(h);
                else
                {
                    uint p, other = GetWindowThreadProcessId(GetForegroundWindow(), out p), me = GetCurrentThreadId();
                    bool tied = other != 0 && other != me && AttachThreadInput(me, other, true);
                    SetForegroundWindow(h);
                    if (tied) AttachThreadInput(me, other, false);
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 120)
                {
                    if (GetForegroundWindow() == h) return true;
                    System.Threading.Thread.Sleep(2);
                }
            }
            return GetForegroundWindow() == h;
        }

        public static void Tap(ushort vk)
        {
            ushort scan = (ushort)MapVirtualKey(vk, 0);
            uint ext = vk >= 0x21 && vk <= 0x2E ? 1u : 0u;
            var i = new INPUT[1];
            i[0].type = 1; i[0].ki.vk = vk; i[0].ki.scan = scan; i[0].ki.flags = ext;
            SendInput(1, i, 40);
            System.Threading.Thread.Sleep(35);
            i[0].ki.flags = ext | 2u;
            SendInput(1, i, 40);
        }
    }
}
