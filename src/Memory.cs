using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RobloxHub
{
    // La place qui reste en mémoire, et ce que prend un Roblox. Tout est en Mo.
    static class Memory
    {
        [StructLayout(LayoutKind.Sequential)] class Status { public uint Size = 64, Load; public ulong Total, Free, PageTotal, PageFree, VirtualTotal, VirtualFree, Extended; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] Status s);

        // Usual : un Roblox en jeu quand aucun n'est ouvert pour comparer. Keep : ce que Windows et le reste doivent garder.
        const int Usual = 2000, Keep = 1200;

        public static long Free() { var s = new Status(); return GlobalMemoryStatusEx(s) ? (long)(s.Free >> 20) : long.MaxValue; }

        // La mémoire privée, pas celle en service : Éco et Veille vident la seconde.
        public static int Each(List<uint> pids)
        {
            long sum = 0; int n = 0;
            foreach (uint pid in pids) try { using (var p = Process.GetProcessById((int)pid)) { sum += p.PrivateMemorySize64 >> 20; n++; } } catch (ArgumentException) { } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            return n == 0 ? Usual : (int)Math.Max(1000, Math.Min(5000, sum / n));
        }

        // Combien de Roblox tiennent encore.
        public static int Room(long free, int each) { return (int)Math.Max(0, Math.Min(1000, (free - Keep) / each)); }

        public static string Text(long mb) { return (mb / 1024.0).ToString("0.0", L.Culture) + L.T(" Go"); }
    }
}
