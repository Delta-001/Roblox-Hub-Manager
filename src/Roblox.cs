using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace RobloxHub
{
    enum Answer { Ok, Expired, Busy, Offline, Refused }

    // Où rejoindre : un jeu, un serveur privé, ou rien (l'accueil de Roblox).
    class Target
    {
        public string Place = "", Link = "", Share = "";
        public bool Home { get { return Place == "" && Share == ""; } }

        // Accepte un numéro de jeu, un lien de jeu, ou un lien de serveur privé. null si ce n'est rien de tout ça.
        public static Target Parse(string s)
        {
            s = (s ?? "").Trim(); if (s == "") return new Target();
            if (Regex.IsMatch(s, "^[0-9]{1,18}$")) return new Target { Place = s };
            var u = Regex.Match(s, @"^(?:https?://)?(?:www\.|web\.)?roblox\.com/(.+)$", RegexOptions.IgnoreCase); if (!u.Success) return null;
            string p = u.Groups[1].Value;
            var share = Regex.Match(p, @"^share(?:-links)?\?(?=.*\btype=Server\b).*\bcode=([A-Za-z0-9]{8,64})", RegexOptions.IgnoreCase);
            if (share.Success) return new Target { Share = share.Groups[1].Value };
            var game = Regex.Match(p, @"^(?:[a-z]{2}(?:-[a-z]{2})?/)?games/([0-9]{1,18})", RegexOptions.IgnoreCase); if (!game.Success) return null;
            var link = Regex.Match(p, @"[?&]privateServerLinkCode=([A-Za-z0-9_\-]{8,64})", RegexOptions.IgnoreCase);
            return new Target { Place = game.Groups[1].Value, Link = link.Success ? link.Groups[1].Value : "" };
        }
    }

    // Les seules adresses contactées pour les comptes sont celles de roblox.com.
    static class Roblox
    {
        static string Url(string host, string path) { return "https://" + host + ".roblox.com" + path; }
        const string Page = "https://www.roblox.com/";

        class Reply { public int Code; public string Body = "", Csrf, Ticket, Fresh, Location; }

        static Reply Call(string method, string url, string cookie, string csrf, string body)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.Method = method; r.UserAgent = "Roblox/WinInet"; r.Timeout = r.ReadWriteTimeout = 20000; r.Referer = Page;
            r.AllowAutoRedirect = false; // une redirection ne doit jamais emmener la session ailleurs
            if (cookie != null) r.Headers["Cookie"] = ".ROBLOSECURITY=" + cookie;
            if (csrf != null) r.Headers["X-CSRF-TOKEN"] = csrf;
            if (method == "POST") { byte[] b = Encoding.UTF8.GetBytes(body ?? ""); r.ContentType = "application/json"; r.ContentLength = b.Length; using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length); }
            HttpWebResponse w;
            try { w = (HttpWebResponse)r.GetResponse(); }
            catch (WebException e) { w = e.Response as HttpWebResponse; if (w == null) return new Reply(); }
            using (w)
            {
                var o = new Reply { Code = (int)w.StatusCode, Csrf = w.Headers["x-csrf-token"], Ticket = w.Headers["rbx-authentication-ticket"], Location = w.Headers["Location"] };
                var fresh = Regex.Match(w.Headers["Set-Cookie"] ?? "", @"\.ROBLOSECURITY=([^;,\s]{50,})"); if (fresh.Success) o.Fresh = fresh.Groups[1].Value;
                try { using (var s = new StreamReader(w.GetResponseStream(), Encoding.UTF8)) o.Body = s.ReadToEnd(); } catch (IOException) { } catch (WebException) { }
                return o;
            }
        }

        static Answer Judge(Reply r) { return r.Code == 0 ? Answer.Offline : r.Code == 401 ? Answer.Expired : r.Code == 429 ? Answer.Busy : r.Code >= 200 && r.Code < 300 ? Answer.Ok : Answer.Refused; }

        // Roblox exige un jeton anti-falsification : le premier essai est refusé et le donne, le second passe.
        static Reply Post(string url, string cookie, string body)
        {
            var r = Call("POST", url, cookie, null, body);
            return r.Code == 403 && !string.IsNullOrEmpty(r.Csrf) ? Call("POST", url, cookie, r.Csrf, body) : r;
        }

        static string Pick(string s, string pattern) { var m = Regex.Match(s, pattern); return m.Success ? m.Groups[1].Value : null; }
        static string Plain(string json) { return json == null ? null : Regex.Unescape(json.Replace("\\/", "/")); }

        // À qui est cette session ? fresh : Roblox l'a renouvelée, il faut garder la nouvelle.
        public static Answer Who(string cookie, out string id, out string name, out string display, out string fresh)
        {
            var r = Call("GET", Url("users", "/v1/users/authenticated"), cookie, null, null); fresh = r.Fresh;
            id = Pick(r.Body, "\"id\"\\s*:\\s*([0-9]+)"); name = Pick(r.Body, "\"name\"\\s*:\\s*\"([A-Za-z0-9_]{3,20})\""); display = Cfg.Clean(Plain(Pick(r.Body, "\"displayName\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"")), 40);
            var a = Judge(r); return a == Answer.Ok && (id == null || name == null) ? Answer.Refused : a;
        }

        // Billet à usage unique, valable quelques instants : c'est lui, et pas la session, qui est donné au lanceur Roblox.
        public static Answer Ticket(string cookie, out string ticket, out string fresh)
        {
            var r = Post(Url("auth", "/v1/authentication-ticket/"), cookie, ""); ticket = r.Ticket; fresh = r.Fresh;
            var a = Judge(r); return a == Answer.Ok && string.IsNullOrEmpty(ticket) ? Answer.Refused : a;
        }

        // Transforme un lien de serveur privé en ce que le lanceur attend.
        public static Answer Resolve(string cookie, Target t, out string access)
        {
            access = "";
            if (t.Share != "")
            {
                var r = Post(Url("apis", "/sharelinks/v1/resolve-link"), cookie, "{\"linkId\":\"" + t.Share + "\",\"linkType\":\"Server\"}"); var a = Judge(r); if (a != Answer.Ok) return a;
                t.Place = Pick(r.Body, "\"placeId\"\\s*:\\s*([0-9]+)") ?? ""; t.Link = Pick(r.Body, "\"linkCode\"\\s*:\\s*\"([A-Za-z0-9_\\-]+)\"") ?? "";
                if (t.Place == "" || t.Link == "") return Answer.Refused;
            }
            if (t.Link == "") return Answer.Ok;
            string url = Url("www", "/games/" + t.Place + "?privateServerLinkCode=" + t.Link);
            for (int k = 0; k < 4; k++)
            {
                var r = Call("GET", url, cookie, null, null);
                if (r.Code >= 300 && r.Code < 400 && r.Location != null)
                {
                    Uri next; if (!Uri.TryCreate(new Uri(url), r.Location, out next) || next.Scheme != new Uri(Page).Scheme || !(next.Host == new Uri(Page).Host || next.Host.EndsWith(".roblox.com", StringComparison.OrdinalIgnoreCase))) return Answer.Refused;
                    url = next.AbsoluteUri; continue;
                }
                var a = Judge(r); if (a != Answer.Ok) return a;
                access = Pick(r.Body, "joinPrivateGame\\(\\d+\\s*,\\s*'([0-9a-fA-F\\-]{36})'") ?? Pick(r.Body, "accessCode[\"'=:\\s&;a-z]*([0-9a-fA-F\\-]{36})") ?? "";
                return Answer.Ok;
            }
            return Answer.Refused;
        }

        public static string LaunchLink(string ticket, string tracker, Target t, string access)
        {
            string ms = ((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds).ToString(), tail = "+browsertrackerid:" + tracker + "+robloxLocale:fr_fr+gameLocale:fr_fr+channel:+LaunchExp:InApp";
            if (t.Home) return "roblox-player:1+launchmode:app+gameinfo:" + ticket + "+launchtime:" + ms + tail;
            string join = "https://assetgame.roblox.com/game/PlaceLauncher.ashx?request=" + (t.Link != ""
                ? "RequestPrivateGame&browserTrackerId=" + tracker + "&placeId=" + t.Place + "&accessCode=" + access + "&linkCode=" + t.Link
                : "RequestGame&browserTrackerId=" + tracker + "&placeId=" + t.Place + "&isPlayTogetherGame=false");
            return "roblox-player:1+launchmode:play+gameinfo:" + ticket + "+launchtime:" + ms + "+placelauncherurl:" + Uri.EscapeDataString(join) + tail;
        }

        // Informations publiques, demandées sans session.
        public static string GameName(string place)
        {
            string u = Pick(Call("GET", Url("apis", "/universes/v1/places/" + place + "/universe"), null, null, null).Body, "\"universeId\"\\s*:\\s*([0-9]+)"); if (u == null) return null;
            return Cfg.Clean(Plain(Pick(Call("GET", Url("games", "/v1/games?universeIds=" + u), null, null, null).Body, "\"name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"")), 60);
        }

        public static string FacePath(string id) { return Path.Combine(Cfg.Dir, "visages", id + ".png"); }
        public static bool Face(string id)
        {
            string f = FacePath(id); if (File.Exists(f) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays < 7) return false;
            string u = Plain(Pick(Call("GET", Url("thumbnails", "/v1/users/avatar-headshot?userIds=" + id + "&size=150x150&format=Png&isCircular=false"), null, null, null).Body, "\"imageUrl\"\\s*:\\s*\"([^\"]+)\"")); Uri x;
            if (u == null || !Uri.TryCreate(u, UriKind.Absolute, out x) || !(x.Host.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase) || x.Host == new Uri(Page).Host)) return false;
            byte[] b = Web.Bytes(u, 2000000); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, b); return true;
        }
    }
}
