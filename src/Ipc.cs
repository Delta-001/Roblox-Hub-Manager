using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace RobloxHub
{
    static class Ipc
    {
        // L'ancienne app, Roblox Anti-AFK : les deux enverraient des touches aux mêmes fenêtres.
        public static string OldApp { get { return Name.Replace("RobloxHubManager.", "RobloxAntiAFK."); } }
        public static bool Running(string name) { IntPtr h = Native.OpenMutex(0x100000, false, "Local\\" + name); if (h == IntPtr.Zero) return false; Native.CloseHandle(h); return true; }

        // Un nom par utilisateur et par session : deux comptes Windows ne se croisent jamais.
        public static string Name
        {
            get
            {
                string tag = Environment.GetEnvironmentVariable("HUB_PIPE") ?? "";
                return "RobloxHubManager." + WindowsIdentity.GetCurrent().User.Value + "." + System.Diagnostics.Process.GetCurrentProcess().SessionId + tag;
            }
        }
    }

    class IpcServer
    {
        class Client { public NamedPipeServerStream P; public readonly Queue<string> Out = new Queue<string>(); public bool Dead; }

        readonly List<Client> clients = new List<Client>();
        readonly Action<string> onLine;
        readonly Action onJoin;

        public IpcServer(Action<string> line, Action join)
        {
            onLine = line; onJoin = join;
            new Thread(Accept) { IsBackground = true, Name = "ipc" }.Start();
        }

        public bool Any { get { lock (clients) return clients.Count > 0; } }

        static NamedPipeServerStream Create()
        {
            var s = new PipeSecurity();
            s.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            return new NamedPipeServerStream(Ipc.Name, PipeDirection.InOut, 8, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, s);
        }

        void Accept()
        {
            while (true)
            {
                try
                {
                    var p = Create();
                    p.WaitForConnection();
                    var c = new Client { P = p };
                    lock (clients) clients.Add(c);
                    new Thread(() => Read(c)) { IsBackground = true }.Start();
                    new Thread(() => Write(c)) { IsBackground = true }.Start();
                    onJoin();
                }
                catch (IOException) { Thread.Sleep(300); }
                catch (UnauthorizedAccessException) { Thread.Sleep(2000); }
            }
        }

        void Drop(Client c)
        {
            lock (clients) clients.Remove(c);
            lock (c.Out) { c.Dead = true; Monitor.PulseAll(c.Out); }
            try { c.P.Dispose(); } catch (IOException) { }
        }

        void Read(Client c)
        {
            try
            {
                var r = new StreamReader(c.P, Encoding.UTF8);
                string l;
                while ((l = r.ReadLine()) != null) if (l.Length < 4096) onLine(l);
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            Drop(c);
        }

        void Write(Client c)
        {
            try
            {
                while (true)
                {
                    string s;
                    lock (c.Out)
                    {
                        while (c.Out.Count == 0 && !c.Dead) Monitor.Wait(c.Out);
                        if (c.Dead) return;
                        s = c.Out.Dequeue();
                    }
                    byte[] b = Encoding.UTF8.GetBytes(s);
                    c.P.Write(b, 0, b.Length); c.P.Flush();
                }
            }
            catch (IOException) { Drop(c); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { Drop(c); }
        }

        public void Broadcast(string s)
        {
            lock (clients)
                foreach (var c in clients)
                    lock (c.Out)
                    {
                        if (c.Out.Count > 400) continue;
                        c.Out.Enqueue(s); Monitor.Pulse(c.Out);
                    }
        }
    }

    class IpcClient
    {
        readonly NamedPipeClientStream p;
        readonly object gate = new object();

        IpcClient(NamedPipeClientStream s) { p = s; }

        public static IpcClient Connect(int ms) { return Connect(ms, Ipc.Name); }

        public static IpcClient Connect(int ms, string name)
        {
            var s = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try { s.Connect(ms); return new IpcClient(s); }
            catch (TimeoutException) { s.Dispose(); return null; }
            catch (IOException) { s.Dispose(); return null; }
            catch (UnauthorizedAccessException) { s.Dispose(); return null; }
        }

        public void Listen(Action<string> line, Action closed)
        {
            new Thread(() =>
            {
                try
                {
                    var r = new StreamReader(p, Encoding.UTF8);
                    string l;
                    while ((l = r.ReadLine()) != null) line(l);
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                closed();
            }) { IsBackground = true }.Start();
        }

        // Attend le premier état envoyé par l'app déjà lancée. null si elle ne répond pas.
        public string[] State(int ms)
        {
            string[] r = null; var got = new ManualResetEvent(false);
            Listen(l => { if (r == null && l.StartsWith("S\t", StringComparison.Ordinal)) { r = l.Split('\t'); got.Set(); } }, () => got.Set());
            got.WaitOne(ms); return r;
        }

        public void Send(params object[] parts)
        {
            byte[] b = Encoding.UTF8.GetBytes(string.Join("\t", parts) + "\n");
            lock (gate)
            {
                try { p.Write(b, 0, b.Length); p.Flush(); }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
            }
        }

        public void Close() { p.Dispose(); }
    }
}
