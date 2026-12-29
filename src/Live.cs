using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;

namespace RobloxHub
{
    // Une connexion gardée ouverte avec Roblox par compte qui a des cloches : il y annonce les changements de statut des amis.
    // Rien n'y dépend entièrement : Hub.Watch redemande de toute façon les statuts de temps en temps.
    class Live
    {
        class Wire { public string Id; public byte[] Secret; public volatile bool Off; public volatile ClientWebSocket Socket; }

        // Silence : au-delà, la connexion est morte (Roblox envoie un signe de vie toutes les 10 s environ). Longest : attente maximale entre deux essais, en secondes.
        public static int Silence = 45, First = 5, Longest = 300;
        readonly Dictionary<string, Wire> wires = new Dictionary<string, Wire>();
        // Compte, amis. Appelés hors du fil principal.
        readonly Action<string, List<Friend>> news; readonly Action<string> linked;

        public Live(Action<string, List<Friend>> onNews, Action<string> onLinked) { news = onNews; linked = onLinked; }

        // Les comptes à écouter, avec leur session. Les autres connexions se ferment. Une session renouvelée remplace l'ancienne.
        public void Set(Dictionary<string, byte[]> want)
        {
            foreach (var w in new List<Wire>(wires.Values)) { byte[] s; if (want.TryGetValue(w.Id, out s) && s == w.Secret) continue; wires.Remove(w.Id); Cut(w); }
            foreach (var k in want)
            {
                if (wires.ContainsKey(k.Key)) continue;
                var w = wires[k.Key] = new Wire { Id = k.Key, Secret = k.Value }; new Thread(() => Run(w)) { IsBackground = true, Name = "statuts" }.Start();
            }
        }

        static void Cut(Wire w) { w.Off = true; var s = w.Socket; if (s != null) s.Abort(); }

        void Run(Wire w)
        {
            int wait = First;
            while (!w.Off)
            {
                DateTime start = DateTime.UtcNow; bool good = false;
                try { good = Listen(w); }
                catch (AggregateException) { }
                catch (WebSocketException) { }
                catch (InvalidOperationException) { }
                catch (IOException) { }
                catch (System.Security.Cryptography.CryptographicException) { return; }
                finally { var s = w.Socket; w.Socket = null; if (s != null) s.Dispose(); }
                // Une connexion qui a tenu se rouvre vite ; une qui échoue attend de plus en plus.
                wait = good && (DateTime.UtcNow - start).TotalSeconds > 60 ? First : Math.Min(Longest, wait * 2);
                for (int k = 0; k < wait * 5 && !w.Off; k++) Thread.Sleep(200);
            }
        }

        // Vrai si Roblox a accepté la connexion avant qu'elle se coupe.
        bool Listen(Wire w)
        {
            string cookie = Vault.Open(w.Secret); var url = Roblox.Line; var s = new ClientWebSocket(); w.Socket = s;
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            var jar = new CookieContainer(); var key = new Cookie(".ROBLOSECURITY", cookie); if (url.Host.EndsWith(".roblox.com", StringComparison.Ordinal)) { key.Domain = ".roblox.com"; key.Path = "/"; key.Secure = true; jar.Add(key); } else jar.Add(url, key); s.Options.Cookies = jar; s.Options.SetRequestHeader("Origin", "https://www.roblox.com");
            if (!s.ConnectAsync(new Uri("ws" + url.AbsoluteUri.Substring(4)), CancellationToken.None).Wait(20000)) { s.Abort(); return false; }
            if (w.Off) return false;
            Send(s, "{\"protocol\":\"json\",\"version\":1}"); bool ready = false; DateTime ping = DateTime.UtcNow;
            var buf = new byte[16384]; var all = new MemoryStream();
            while (!w.Off && s.State == WebSocketState.Open)
            {
                var t = s.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
                if (!t.Wait(Silence * 1000) || t.Result.MessageType == WebSocketMessageType.Close) { s.Abort(); return ready; }
                all.Write(buf, 0, t.Result.Count); if (all.Length > 4000000) { s.Abort(); return ready; }
                if (t.Result.EndOfMessage)
                {
                    string text = Encoding.UTF8.GetString(all.ToArray()); all.SetLength(0);
                    // Chaque message finit par ce séparateur ; il peut y en avoir plusieurs d'un coup. Le premier répond à notre présentation.
                    foreach (string m in text.Split('\u001e'))
                    {
                        if (m == "") continue;
                        if (!ready) { if (m.Contains("\"error\"")) { s.Abort(); return false; } ready = true; linked(w.Id); continue; }
                        Read(w, cookie, m);
                    }
                }
                // Le signe de vie de Roblox nous réveille assez souvent pour envoyer le nôtre.
                if ((DateTime.UtcNow - ping).TotalSeconds > 9) { ping = DateTime.UtcNow; Send(s, "{\"type\":6}"); }
            }
            return ready;
        }

        void Read(Wire w, string cookie, string message)
        {
            var miss = new List<Friend>(); var got = Roblox.News(message, miss);
            if (miss.Count > 0 && Roblox.Presence(cookie, miss) == Answer.Ok) got.AddRange(miss);
            if (got.Count == 0 || w.Off) return;
            Roblox.Names(got); news(w.Id, got);
        }

        static void Send(ClientWebSocket s, string m) { s.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(m + "\u001e")), WebSocketMessageType.Text, true, CancellationToken.None).Wait(10000); }
    }
}
