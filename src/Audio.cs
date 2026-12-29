using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace RobloxHub
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c); }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2 { [PreserveSig] int a(); [PreserveSig] int b(); [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e); }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int s0(); [PreserveSig] int s1(); [PreserveSig] int s2(); [PreserveSig] int s3(); [PreserveSig] int s4(); [PreserveSig] int s5();
        [PreserveSig] int s6(); [PreserveSig] int s7(); [PreserveSig] int s8(); [PreserveSig] int s9(); [PreserveSig] int s10();
        [PreserveSig] int GetProcessId(out uint pid);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float v, ref Guid g); [PreserveSig] int GetMasterVolume(out float v);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    static class Audio
    {
        // Applique l'état muet voulu par processus. Les processus absents du dictionnaire ne sont pas touchés.
        // Renvoie l'état obtenu pour chaque processus qui a bien une sortie audio.
        // force : réécrit l'état même s'il est déjà bon, car Windows ne retient à la mort d'un processus que ce qui lui a été écrit.
        public static Dictionary<uint, bool> Apply(IDictionary<uint, bool> want, Predicate<uint> force)
        {
            var done = new Dictionary<uint, bool>();
            if (want.Count == 0) return done;
            object root = null; IMMDeviceCollection devices = null;
            try
            {
                root = new MMDeviceEnumerator();
                if (((IMMDeviceEnumerator)root).EnumAudioEndpoints(0, 1, out devices) != 0) return done;
                int n; devices.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d; if (devices.Item(i, out d) != 0) continue;
                    object o = null; IAudioSessionEnumerator e = null;
                    try
                    {
                        Guid iid = typeof(IAudioSessionManager2).GUID;
                        if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) continue;
                        if (((IAudioSessionManager2)o).GetSessionEnumerator(out e) != 0) continue;
                        int m; e.GetCount(out m);
                        for (int j = 0; j < m; j++)
                        {
                            object s; if (e.GetSession(j, out s) != 0) continue;
                            try
                            {
                                uint pid; bool muted, target;
                                ((IAudioSessionControl2)s).GetProcessId(out pid);
                                if (!want.TryGetValue(pid, out target)) continue;
                                var v = (ISimpleAudioVolume)s; Guid g = Guid.Empty;
                                if (v.GetMute(out muted) != 0) continue;
                                if ((muted != target || force(pid)) && v.SetMute(target, ref g) == 0) muted = target;
                                bool other; done[pid] = muted || (done.TryGetValue(pid, out other) && other);
                            }
                            finally { Marshal.ReleaseComObject(s); }
                        }
                    }
                    finally { if (e != null) Marshal.ReleaseComObject(e); if (o != null) Marshal.ReleaseComObject(o); Marshal.ReleaseComObject(d); }
                }
            }
            catch (COMException) { }
            catch (InvalidCastException) { }
            finally { if (devices != null) Marshal.ReleaseComObject(devices); if (root != null) Marshal.ReleaseComObject(root); }
            return done;
        }

        // Les sons proposés dans Réglages.
        public static readonly string[] Sounds = { "Carillon", "Goutte", "Cloche", "Arcade" };
        static readonly Dictionary<int, byte[]> made = new Dictionary<int, byte[]>();

        // volume : de 0 à 100. Un nouveau son remplace celui qui joue encore.
        public static void Chime(int kind, int volume)
        {
            if (volume <= 0) return; kind = Math.Max(0, Math.Min(Sounds.Length - 1, kind)); volume = Math.Min(100, volume);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] wav; lock (made) if (!made.TryGetValue(kind * 1000 + volume, out wav)) { if (made.Count > 30) made.Clear(); made[kind * 1000 + volume] = wav = Build(kind, volume); }
                Play(kind, volume, wav);
            });
        }

        static void Play(int kind, int volume, byte[] wav) { try { using (var p = new System.Media.SoundPlayer(new MemoryStream(wav))) p.PlaySync(); } catch (InvalidOperationException) { } }

        // Une note qui s'éteint : hauteur, instant de départ, vitesse d'extinction, force.
        static double Note(double t, double hz, double at, double fade, double force) { double u = t - at; return u < 0 ? 0 : force * Math.Exp(-u * fade) * Math.Min(1, u * 120) * Math.Sin(2 * Math.PI * hz * u); }

        static double Wave(int kind, double t)
        {
            double v = 0;
            if (kind == 1) { double u = t % 0.16; return t > 0.32 ? 0 : Math.Exp(-u * 16) * Math.Min(1, u * 200) * Math.Sin(2 * Math.PI * (620 * u + (t < 0.16 ? 1500 : 2300) * u * u)) * 2.2; }
            if (kind == 2) { foreach (var p in new[] { new[] { 1, 2.6, 1 }, new[] { 2.0, 3.4, 0.6 }, new[] { 2.76, 5, 0.45 }, new[] { 5.4, 9, 0.25 } }) v += Note(t, 587.33 * p[0], 0, p[1], p[2]); return v * 1.3; }
            if (kind == 3) { double[] n = { 659.25, 783.99, 1318.5, 1046.5, 1174.7, 1568 }; int k = (int)(t / 0.075); if (k >= n.Length) return 0; double u = t - k * 0.075; return (Math.Sin(2 * Math.PI * n[k] * t) >= 0 ? 0.55 : -0.55) * Math.Min(1, u * 300) * Math.Exp(-u * 9); }
            double[] notes = { 523.25, 659.25, 783.99, 1046.5 }; for (int k = 0; k < notes.Length; k++) v += Note(t, notes[k], k * 0.17, 3.4, 1) + Note(t, notes[k] * 2, k * 0.17, 3.4, 0.25); return v;
        }

        public static byte[] Build(int kind, int volume)
        {
            // L'oreille entend des rapports, pas des écarts : le carré rend la jauge régulière. 70 : la force d'origine.
            const int rate = 22050; double gain = volume * volume / 4900.0 * 0.2; int total = (int)(rate * (kind == 1 ? 0.5 : kind == 3 ? 0.6 : 1.9)); var pcm = new short[total];
            for (int i = 0; i < total; i++)
            {
                // Au-delà d'une certaine force, le son s'arrondit au lieu de grésiller.
                double v = Wave(kind, (double)i / rate) * gain; pcm[i] = (short)((Math.Abs(v) < 0.6 ? v : Math.Sign(v) * (0.6 + 0.4 * Math.Tanh((Math.Abs(v) - 0.6) / 0.4))) * 32767);
            }
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + total * 2); w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(total * 2);
            foreach (short s in pcm) w.Write(s);
            w.Flush(); return ms.ToArray();
        }
    }
}
