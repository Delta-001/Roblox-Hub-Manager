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

        static byte[] chime;

        public static void Chime()
        {
            if (chime == null) chime = Build();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { using (var p = new System.Media.SoundPlayer(new MemoryStream(chime))) p.PlaySync(); } catch (InvalidOperationException) { }
            });
        }

        static byte[] Build()
        {
            const int rate = 22050; double[] notes = { 523.25, 659.25, 783.99, 1046.5 };
            int total = (int)(rate * 1.9); var pcm = new short[total];
            for (int i = 0; i < total; i++)
            {
                double t = (double)i / rate, v = 0;
                for (int k = 0; k < notes.Length; k++)
                {
                    double u = t - k * 0.17; if (u < 0) continue;
                    v += Math.Exp(-u * 3.4) * Math.Min(1, u * 120) * (Math.Sin(2 * Math.PI * notes[k] * u) + 0.25 * Math.Sin(4 * Math.PI * notes[k] * u));
                }
                pcm[i] = (short)(Math.Max(-1, Math.Min(1, v * 0.2)) * 32767);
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
