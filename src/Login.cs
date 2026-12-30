using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RobloxHub
{
    // Ouvre la vraie page de connexion de Roblox dans une fenêtre Edge (ou Chrome) neuve, à part du navigateur habituel.
    // L'utilisateur s'y connecte lui-même. L'app ne voit ni l'identifiant ni le mot de passe : elle attend seulement que la session existe.
    static class Login
    {
        const string Start = "https://www.roblox.com/login";
        const string Host = "roblox.com";

        static string Browser()
        {
            foreach (string root in new[] { Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("LOCALAPPDATA") })
                foreach (string p in new[] { @"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe" })
                    if (!string.IsNullOrEmpty(root) && File.Exists(Path.Combine(root, p))) return Path.Combine(root, p);
            return null;
        }

        static int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

        static string Temp { get { return Path.Combine(Path.GetTempPath(), "RobloxHubManager"); } }

        // Rend la session, ou null si la fenêtre a été fermée. error : la raison, si ce n'est pas l'utilisateur.
        // name : pseudo à écrire d'avance dans la case, vide pour ne rien écrire. say : appelé quand Roblox tombe en panne, puis quand il revient (vrai, faux).
        public static string Run(string name, Action<bool> say, out string error)
        {
            error = null; string exe = Browser();
            if (exe == null) { error = L.T("Ni Edge ni Chrome n'a été trouvé sur ce PC."); return null; }
            Sweep();
            string dir = Path.Combine(Temp, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); int port = FreePort();
            Process p = null;
            try
            {
                p = Process.Start(new ProcessStartInfo(exe, "--user-data-dir=\"" + dir + "\" --remote-debugging-port=" + port + " --remote-debugging-address=127.0.0.1 --no-first-run --no-default-browser-check --disable-sync --disable-extensions --disable-background-mode --window-size=520,800 --app=" + Start) { UseShellExecute = false });
                bool reached; string found = Watch(port, name, say, out reached); if (!reached) error = L.T("Le navigateur ne répond pas. Réessaie.");
                return found;
            }
            catch (System.ComponentModel.Win32Exception) { error = L.T("Impossible d'ouvrir le navigateur."); return null; }
            finally
            {
                if (p != null) { try { if (!p.WaitForExit(4000)) p.Kill(); p.WaitForExit(3000); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } p.Dispose(); }
                Sweep();
            }
        }

        // Efface les profils de connexion : la session n'y reste pas en double.
        static void Sweep()
        {
            for (int k = 0; k < 20 && Directory.Exists(Temp); k++)
                try { Directory.Delete(Temp, true); } catch (IOException) { Thread.Sleep(400); } catch (UnauthorizedAccessException) { Thread.Sleep(400); }
        }

        // Edge peut se relancer lui-même : c'est sa réponse qui dit s'il est encore ouvert, pas le processus lancé.
        static string Watch(int port, string name, Action<bool> say, out bool reached)
        {
            string ws = null; reached = false; var sw = Stopwatch.StartNew();
            while (ws == null && sw.Elapsed.TotalSeconds < 25)
            {
                Thread.Sleep(300);
                try { var m = Regex.Match(Web.Text("http://127.0.0.1:" + port + "/json/version"), "\"webSocketDebuggerUrl\"\\s*:\\s*\"(ws://127\\.0\\.0\\.1:" + port + "/[^\"]+)\""); if (m.Success) ws = m.Groups[1].Value; }
                catch (WebException) { }
                catch (IOException) { }
            }
            if (ws == null) return null;
            using (var c = new ClientWebSocket())
                try
                {
                    c.ConnectAsync(new Uri(ws), Limit(10)).Wait(); int id = 0; reached = true; string page = null; bool down = false, typed = name == ""; int tries = 0; double next = 0; bool seen = false; // seen : le formulaire est déjà apparu
                    // La fenêtre reste ouverte tant que l'utilisateur en a besoin (captcha, code à deux facteurs…).
                    while (c.State == WebSocketState.Open)
                    {
                        string v = Session(Ask(c, ++id, "Storage.getCookies"));
                        if (v != null) { Ask(c, ++id, "Browser.close"); return v; }
                        // La page de Roblox tombe parfois en panne et laisse un message d'erreur : on la recharge jusqu'à ce qu'elle revienne.
                        if (page == null) page = Page(c, ref id);
                        if (page != null)
                        {
                            string s = Ask(c, ++id, "Runtime.evaluate", "{\"expression\":\"" + State + "\",\"returnByValue\":true}", page); var q = Pick(s, "\"value\"\\s*:\\s*\"([^\"]*)\"").Split('|');
                            if (q.Length < 4) page = null; // l'onglet a changé
                            else if (Broken(q, seen))
                            {
                                if (!down) say(down = true);
                                // De plus en plus espacé, pour ne pas insister pendant une panne ; le retour, lui, est vu tout de suite.
                                if (sw.Elapsed.TotalSeconds >= next) { tries++; next = sw.Elapsed.TotalSeconds + Math.Min(20, 1 + tries * 2); Ask(c, ++id, "Page.reload", null, page); }
                            }
                            else if (q[2] == "complete")
                            {
                                seen |= q[1] != "0";
                                if (down && q[1] != "0") { say(down = false); tries = 0; }
                                if (!typed && q[1] != "0") { typed = true; Ask(c, ++id, "Runtime.evaluate", "{\"expression\":\"" + Fill.Replace("NOM", name) + "\"}", page); }
                            }
                        }
                        Thread.Sleep(800);
                    }
                }
                catch (AggregateException) { }
                catch (InvalidOperationException) { }
            return null;
        }

        static CancellationToken Limit(int s) { return new CancellationTokenSource(TimeSpan.FromSeconds(s)).Token; }

        // Code de réponse de la page, nombre de cases de connexion, état du chargement, âge en secondes, adresse.
        const string State = "(function(){var n=performance.getEntriesByType('navigation')[0]||{};return [n.responseStatus||0,document.querySelectorAll('#login-username,input[type=password]').length,document.readyState,Math.round(performance.now()/1000),location.pathname].join('|')})()";
        // Écrit le pseudo comme au clavier, seulement si la case est vide. Le mot de passe reste à l'utilisateur.
        const string Fill = "(function(){var e=document.querySelector('#login-username');if(!e||e.value)return;Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(e,'NOM');e.dispatchEvent(new Event('input',{bubbles:true}));var p=document.querySelector('#login-password');if(p)p.focus()})()";

        // Panne : le serveur a répondu par une erreur, ou le formulaire n'est jamais apparu. Une fois vu, il peut disparaître normalement (code à deux facteurs) : on ne recharge plus pour ça.
        static bool Broken(string[] q, bool seen)
        {
            int code, age; int.TryParse(q[0], out code); int.TryParse(q[3], out age); if (code >= 500 || code == 429) return q[2] == "complete";
            return !seen && q.Length > 4 && q[4].EndsWith("/login", StringComparison.OrdinalIgnoreCase) && q[1] == "0" && age >= 20;
        }

        // S'attache à l'onglet de connexion. null s'il n'est pas encore là.
        static string Page(ClientWebSocket c, ref int id)
        {
            string t = null; foreach (Match m in Regex.Matches(Ask(c, ++id, "Target.getTargets"), "\\{[^{}]*\\}")) if (Pick(m.Value, "\"type\"\\s*:\\s*\"([a-z_]+)\"") == "page") { t = Pick(m.Value, "\"targetId\"\\s*:\\s*\"([0-9A-Za-z\\-]+)\""); break; }
            if (string.IsNullOrEmpty(t)) return null; string s = Pick(Ask(c, ++id, "Target.attachToTarget", "{\"targetId\":\"" + t + "\",\"flatten\":true}", null), "\"result\"\\s*:\\s*\\{\\s*\"sessionId\"\\s*:\\s*\"([0-9A-Za-z\\-]+)\""); return s == "" ? null : s;
        }

        static string Pick(string s, string pattern) { var m = Regex.Match(s, pattern); return m.Success ? m.Groups[1].Value : ""; }

        static string Ask(ClientWebSocket c, int id, string method, string args = null, string page = null)
        {
            byte[] b = Encoding.UTF8.GetBytes("{\"id\":" + id + ",\"method\":\"" + method + "\"" + (args == null ? "" : ",\"params\":" + args) + (page == null ? "" : ",\"sessionId\":\"" + page + "\"") + "}");
            c.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, Limit(10)).Wait();
            var buf = new byte[65536];
            while (true)
            {
                using (var m = new MemoryStream())
                {
                    WebSocketReceiveResult r;
                    do { var t = c.ReceiveAsync(new ArraySegment<byte>(buf), Limit(10)); t.Wait(); r = t.Result; if (r.MessageType == WebSocketMessageType.Close) return ""; m.Write(buf, 0, r.Count); } while (!r.EndOfMessage);
                    string s = Encoding.UTF8.GetString(m.ToArray()); if (Regex.IsMatch(s, "\"id\"\\s*:\\s*" + id + "\\b")) return s;
                }
            }
        }

        static string Session(string json)
        {
            foreach (Match m in Regex.Matches(json, "\\{[^{}]*\"name\"\\s*:\\s*\"\\.ROBLOSECURITY\"[^{}]*\\}"))
            {
                var d = Regex.Match(m.Value, "\"domain\"\\s*:\\s*\"\\.?([^\"]+)\""); var v = Regex.Match(m.Value, "\"value\"\\s*:\\s*\"([^\"\\\\\\s;]{50,})\"");
                if (d.Success && v.Success && (d.Groups[1].Value == Host || d.Groups[1].Value.EndsWith("." + Host, StringComparison.OrdinalIgnoreCase))) return v.Groups[1].Value;
            }
            return null;
        }
    }
}
