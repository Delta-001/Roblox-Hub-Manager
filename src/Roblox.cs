using System;
using System.Collections.Generic;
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
        // Follow : numéro d'un joueur à rejoindre. Owner : propriétaire du serveur privé, rempli par Roblox.Resolve.
        public string Follow = "", Owner = "";
        // User : pseudo d'un joueur à rejoindre. Seek : vérifier qu'il est bien en jeu avant d'ouvrir Roblox.
        public string User = ""; public bool Seek;
        // Access : clé d'un serveur privé déjà donnée par Roblox, sans lien.
        public string Access = "";
        public bool Home { get { return Place == "" && Share == "" && Follow == "" && User == "" && Access == ""; } }
        public bool Private { get { return Link != "" || Share != ""; } }
        // Toujours le même texte pour le même endroit, quelle que soit la façon dont il a été collé.
        public string Text { get { return User != "" ? "@" + User : Seek ? "https://www.roblox.com/users/" + Follow + "/profile" : Share != "" ? "https://www.roblox.com/share?code=" + Share + "&type=Server" : Link != "" ? "https://www.roblox.com/games/" + Place + "?privateServerLinkCode=" + Link : Place; } }

        // Accepte un numéro de jeu, un lien de jeu, un lien de serveur privé, un pseudo ou un lien de profil. Un pseudo tout en chiffres s'écrit avec @. null si ce n'est rien de tout ça.
        public static Target Parse(string s)
        {
            s = (s ?? "").Trim(); if (s == "") return new Target();
            if (Regex.IsMatch(s, "^[0-9]{1,18}$")) return new Target { Place = s };
            var who = Regex.Match(s, "^@?([A-Za-z0-9_]{3,20})$"); if (who.Success) return new Target { User = who.Groups[1].Value, Seek = true };
            var u = Regex.Match(s, @"^(?:https?://)?(?:www\.|web\.)?roblox\.com/(.+)$", RegexOptions.IgnoreCase); if (!u.Success) return null;
            string p = u.Groups[1].Value;
            var share = Regex.Match(p, @"^share(?:-links)?\?(?=.*\btype=Server\b).*\bcode=([A-Za-z0-9]{8,64})", RegexOptions.IgnoreCase);
            if (share.Success) return new Target { Share = share.Groups[1].Value };
            var profile = Regex.Match(p, @"^(?:[a-z]{2}(?:-[a-z]{2})?/)?users/([0-9]{1,18})(?:/|$)", RegexOptions.IgnoreCase); if (profile.Success) return new Target { Follow = profile.Groups[1].Value, Seek = true };
            var game = Regex.Match(p, @"^(?:[a-z]{2}(?:-[a-z]{2})?/)?games/([0-9]{1,18})", RegexOptions.IgnoreCase); if (!game.Success) return null;
            var link = Regex.Match(p, @"[?&]privateServerLinkCode=([A-Za-z0-9_\-]{8,64})", RegexOptions.IgnoreCase);
            return new Target { Place = game.Groups[1].Value, Link = link.Success ? link.Groups[1].Value : "" };
        }
    }

    class Friend
    {
        public string Id = "", Name = "", Display = "", Place = "", Universe = "", Game = "";
        // State : 2 en jeu, 1 connecté, 0 hors ligne. Place reste vide si l'ami cache sa partie.
        public int State;
    }

    class Found { public string Universe = "", Place = "", Name = ""; public long Players; }
    class Server { public string Id = "", Name = "", OwnerId = "", Owner = "", Access = "", Place = "", Universe = ""; public int Playing, Max; }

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
            HttpWebResponse w;
            try
            {
                // Sans Internet, l'envoi échoue dès ici, avant même la réponse.
                if (method == "POST") { byte[] b = Encoding.UTF8.GetBytes(body ?? ""); r.ContentType = "application/json"; r.ContentLength = b.Length; using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length); }
                w = (HttpWebResponse)r.GetResponse();
            }
            catch (IOException) { return new Reply(); }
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
            access = t.Access; if (access != "") return Answer.Ok;
            if (t.Share != "")
            {
                var r = Post(Url("apis", "/sharelinks/v1/resolve-link"), cookie, "{\"linkId\":\"" + t.Share + "\",\"linkType\":\"Server\"}"); var a = Judge(r); if (a != Answer.Ok) return a;
                t.Place = Pick(r.Body, "\"placeId\"\\s*:\\s*([0-9]+)") ?? ""; t.Owner = Pick(r.Body, "\"ownerUserId\"\\s*:\\s*([0-9]+)") ?? ""; t.Link = Pick(r.Body, "\"linkCode\"\\s*:\\s*\"([A-Za-z0-9_\\-]+)\"") ?? "";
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
            string ms = ((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds).ToString(), tail = "+browsertrackerid:" + tracker + (L.En ? "+robloxLocale:en_us+gameLocale:en_us" : "+robloxLocale:fr_fr+gameLocale:fr_fr") + "+channel:+LaunchExp:InApp";
            if (t.Home) return "roblox-player:1+launchmode:app+gameinfo:" + ticket + "+launchtime:" + ms + tail;
            string join = "https://assetgame.roblox.com/game/PlaceLauncher.ashx?request=" + (t.Follow != ""
                ? "RequestFollowUser&browserTrackerId=" + tracker + "&userId=" + t.Follow : t.Link != "" || access != ""
                ? "RequestPrivateGame&browserTrackerId=" + tracker + "&placeId=" + t.Place + "&accessCode=" + access + "&linkCode=" + t.Link
                : "RequestGame&browserTrackerId=" + tracker + "&placeId=" + t.Place + "&isPlayTogetherGame=false");
            return "roblox-player:1+launchmode:play+gameinfo:" + ticket + "+launchtime:" + ms + "+placelauncherurl:" + Uri.EscapeDataString(join) + tail;
        }

        // Informations publiques, demandées sans session.
        // Refused : ce numéro n'est pas celui d'un jeu.
        public static Answer Game(string place, out string universe, out string name, out string root)
        {
            name = ""; root = place; var r = Call("GET", Url("apis", "/universes/v1/places/" + place + "/universe"), null, null, null); universe = Pick(r.Body, "\"universeId\"\\s*:\\s*([0-9]+)") ?? "";
            var a = Judge(r); if (a == Answer.Offline || a == Answer.Busy) return a; if (universe == "") return Answer.Refused;
            r = Call("GET", Url("games", "/v1/games?universeIds=" + universe), null, null, null);
            name = Cfg.Clean(Plain(Pick(r.Body, "\"name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"")), 60); root = Pick(r.Body, "\"rootPlaceId\"\\s*:\\s*([0-9]+)") ?? place; return name == "" ? Judge(r) == Answer.Ok ? Answer.Refused : Judge(r) : Answer.Ok;
        }

        public static string PicturePath(string universe) { return Path.Combine(Cfg.Dir, "jeux", universe + ".png"); }
        // L'image large du jeu, ou son icône s'il n'en a pas.
        public static bool Picture(string universe, string place)
        {
            string f = PicturePath(universe); if (File.Exists(f) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays < 7) return false;
            return Grab(Call("GET", Url("thumbnails", "/v1/games/multiget/thumbnails?universeIds=" + universe + "&countPerUniverse=1&defaults=true&size=480x270&format=Png&isCircular=false"), null, null, null).Body, f)
                || Grab(Call("GET", Url("thumbnails", "/v1/places/gameicons?placeIds=" + place + "&returnPolicy=PlaceHolder&size=256x256&format=Png&isCircular=false"), null, null, null).Body, f);
        }

        static bool Grab(string json, string file)
        {
            string u = Plain(Pick(json, "\"imageUrl\"\\s*:\\s*\"([^\"]+)\"")); if (u == null || !Safe(u)) return false;
            byte[] b = Web.Bytes(u, 5000000); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllBytes(file, b); return true;
        }

        // Les images ne viennent que du serveur d'images de Roblox.
        static bool Safe(string url) { Uri x; return Uri.TryCreate(url, UriKind.Absolute, out x) && (x.Host.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase) || x.Host == new Uri(Page).Host); }

        // ------------------------------------------------------------ amis et serveurs privés (il faut une session)

        static object Json(string s) { try { return new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(s); } catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; } }
        static string T(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : ""; }
        static object[] List(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v as object[] ?? new object[0] : new object[0]; }

        // Les amis actuellement dans un jeu. hidden : ceux dont la partie n'est pas visible à cause de leurs réglages.
        public static Answer Friends(string cookie, string me, out List<Friend> list, out int hidden)
        {
            List<Friend> all; var a = Circle(cookie, me, false, out all); list = all.FindAll(f => f.State == 2 && f.Place != ""); hidden = all.FindAll(f => f.State == 2 && f.Place == "").Count; return a;
        }

        // Roblox demande de patienter ou a une panne d'un instant : deux autres essais avant d'abandonner.
        static Reply Steady(Func<Reply> ask)
        {
            var r = ask(); for (int k = 1; k < 3 && (r.Code == 429 || r.Code >= 500); k++) { System.Threading.Thread.Sleep(k * 1000); r = ask(); } return r;
        }

        class Crowd { public List<string> Ids; public DateTime At; }
        // La liste d'amis change peu : gardée dix minutes. Leur état, lui, est redemandé à chaque fois.
        static readonly Dictionary<string, Crowd> crowds = new Dictionary<string, Crowd>();

        static int Gather(object json, string key, List<string> ids)
        {
            int k = 0; var had = new HashSet<string>(ids); foreach (object o in List(json, key)) { long n; if (long.TryParse(T(o, "id"), out n) && n > 0 && had.Add(n.ToString())) { ids.Add(n.ToString()); k++; } } return k;
        }

        // Numéros de tous les amis. « /friends » s'arrête à 200 : on lit donc « /friends/find », page par page, 50 au plus à la fois.
        static Answer Everyone(string cookie, string me, bool fresh, out List<string> ids)
        {
            Crowd c; lock (crowds) crowds.TryGetValue(me, out c); ids = new List<string>(); if (c != null && !fresh && (DateTime.UtcNow - c.At).TotalMinutes < 10) { ids.AddRange(c.Ids); return Answer.Ok; }
            string next = ""; bool whole = false; var a = Answer.Ok;
            for (int k = 0; k < 60; k++)
            {
                string at = next; var r = Steady(() => Call("GET", Url("friends", "/v1/users/" + me + "/friends/find?limit=50&userSort=2" + (at == "" ? "" : "&cursor=" + Uri.EscapeDataString(at))), cookie, null, null)); a = Judge(r); if (a != Answer.Ok) break;
                var j = Json(r.Body); int add = Gather(j, "PageItems", ids) + Gather(j, "pageItems", ids); next = T(j, "NextCursor"); if (next == "") next = T(j, "nextCursor");
                if (next == "" || T(j, "HasMore") == "False" || add == 0) { whole = true; break; }
            }
            if (a == Answer.Expired || a == Answer.Offline || a == Answer.Busy && ids.Count == 0) return a;
            if (!whole || ids.Count == 0)
            {
                // Liste coupée en route : complétée par ce qu'on savait, et par les listes courtes.
                if (c != null) foreach (string i in c.Ids) if (!ids.Contains(i)) ids.Add(i);
                foreach (string end in new[] { "/friends", "/friends/online" }) { var r = Call("GET", Url("friends", "/v1/users/" + me + end), cookie, null, null); var b = Judge(r); if (b == Answer.Ok) { Gather(Json(r.Body), "data", ids); a = b; } else if (ids.Count == 0) a = b; }
                return ids.Count > 0 ? Answer.Ok : a;
            }
            lock (crowds) crowds[me] = new Crowd { Ids = new List<string>(ids), At = DateTime.UtcNow }; return Answer.Ok;
        }

        // Tous les amis du compte, connectés ou non. fresh : relire aussi la liste elle-même.
        public static Answer Circle(string cookie, string me, bool fresh, out List<Friend> list)
        {
            list = new List<Friend>(); List<string> ids; var a = Everyone(cookie, me, fresh, out ids); if (a != Answer.Ok) return a;
            foreach (string i in ids) list.Add(new Friend { Id = i });
            a = Presence(cookie, list); if (a != Answer.Ok) return a;
            if (list.Count > 0) Names(list);
            return Answer.Ok;
        }

        // Remplit l'état et le jeu de chaque ami.
        public static Answer Presence(string cookie, List<Friend> list)
        {
            var by = new Dictionary<string, Friend>(); foreach (var f in list) by[f.Id] = f;
            for (int k = 0; k < list.Count; k += 50)
            {
                string who = "{\"userIds\":[" + string.Join(",", list.GetRange(k, Math.Min(50, list.Count - k)).ConvertAll(f => f.Id)) + "]}"; var r = Steady(() => Post(Url("presence", "/v1/presence/users"), cookie, who)); var a = Judge(r); if (a != Answer.Ok) return a;
                foreach (object o in List(Json(r.Body), "userPresences"))
                {
                    Friend f; if (!by.TryGetValue(T(o, "userId"), out f)) continue;
                    Fill(f, o);
                }
            }
            return Answer.Ok;
        }

        static void Fill(Friend f, object o)
        {
            string t = T(o, "userPresenceType"); f.State = t == "2" ? 2 : t == "1" || t == "3" ? 1 : 0; if (f.State != 2) return; // 3 : dans Roblox Studio
            string place = T(o, "rootPlaceId"); if (place == "") place = T(o, "placeId"); if (place == "" || place == "0") return;
            f.Place = place; f.Universe = T(o, "universeId"); f.Game = Cfg.Clean(T(o, "lastLocation"), 60);
        }

        // L'adresse où Roblox annonce en direct les changements de statut des amis. Le site s'en sert, mais elle n'est pas documentée.
        public static Uri Line { get { return new Uri(Url("realtime-signalr", "/userhub")); } }

        // Lit un message de cette connexion. miss : amis dont le statut a changé sans que le message dise lequel.
        public static List<Friend> News(string message, List<Friend> miss)
        {
            var l = new List<Friend>(); var m = Json(message); if (T(m, "type") != "1" || T(m, "target") != "notification") return l;
            var a = List(m, "arguments"); if (a.Length < 2 || a[0] as string != "PresenceBulkNotifications") return l;
            foreach (object o in Json(a[1] as string ?? "") as object[] ?? new object[0])
            {
                var d = o as Dictionary<string, object>; string id = T(o, "UserId"); if (d == null || !Regex.IsMatch(id, "^[1-9][0-9]{0,17}$")) continue;
                object r; var f = new Friend { Id = id }; if (d.TryGetValue("PresenceReport", out r) && T(r, "userPresenceType") != "") { Fill(f, r); l.Add(f); } else miss.Add(f);
            }
            return l;
        }

        // Retrouve un joueur et vérifie que ce compte peut le rejoindre. null si tout va bien, sinon la raison.
        public static string Find(string cookie, string me, Target t, out Answer a)
        {
            string name = t.User; a = Answer.Ok;
            if (t.Follow == "")
            {
                var r = Call("POST", Url("users", "/v1/usernames/users"), null, null, "{\"usernames\":[\"" + t.User + "\"],\"excludeBannedUsers\":false}"); a = Judge(r); if (a != Answer.Ok) return "";
                var l = List(Json(r.Body), "data"); if (l.Length == 0) return L.T("Aucun joueur ne s'appelle « ") + t.User + L.T(" ».");
                t.Follow = T(l[0], "id"); name = Cfg.Clean(T(l[0], "name"), 24);
            }
            else { var one = new List<Friend> { new Friend { Id = t.Follow } }; Names(one); name = one[0].Name; }
            if (t.Follow == me) return L.T("C'est ce compte lui-même.");
            var p = Post(Url("presence", "/v1/presence/users"), cookie, "{\"userIds\":[" + t.Follow + "]}"); a = Judge(p); if (a != Answer.Ok) return "";
            var seen = List(Json(p.Body), "userPresences"); if (seen.Length == 0 || T(seen[0], "userPresenceType") != "2") return name + L.T(" n'est pas en jeu en ce moment.");
            string place = T(seen[0], "placeId"); return place == "" || place == "0" ? name + L.T(" est en jeu, mais ses réglages empêchent ce compte de le rejoindre.") : null;
        }

        // Les noms déjà demandés ne le sont plus jusqu'à la fermeture de l'app.
        static readonly Dictionary<string, string[]> called = new Dictionary<string, string[]>();
        public static void Names(List<Friend> all)
        {
            var miss = new Dictionary<string, Friend>(); lock (called) foreach (var f in all) { string[] n; if (called.TryGetValue(f.Id, out n)) { f.Name = n[0]; f.Display = n[1]; } else miss[f.Id] = f; }
            // La première source accepte des centaines de noms d'un coup. La seconde refuse vite (constaté : après 400), elle ne sert que de secours.
            Ask(miss, part => Call("POST", Url("apis", "/user-profile-api/v1/user/profiles/get-profiles"), null, null, "{\"userIds\":[" + part + "],\"fields\":[\"names.username\",\"names.displayName\"]}"), "profileDetails", "userId", "username", "displayName", "names");
            Ask(miss, part => Call("POST", Url("users", "/v1/users"), null, null, "{\"userIds\":[" + part + "],\"excludeBannedUsers\":false}"), "data", "id", "name", "displayName", null);
            // Pas retenu : le vrai nom sera redemandé la prochaine fois.
            foreach (var f in miss.Values) f.Name = L.T("Joueur ") + f.Id;
        }

        // Demande les noms manquants par paquets de 100, et retire de la liste ceux qui sont trouvés. inside : objet qui contient les noms, null s'ils sont à plat.
        static void Ask(Dictionary<string, Friend> miss, Func<string, Reply> call, string rows, string id, string name, string display, string inside)
        {
            var ids = new List<string>(miss.Keys);
            for (int k = 0; k < ids.Count; k += 100)
            {
                string part = string.Join(",", ids.GetRange(k, Math.Min(100, ids.Count - k))); var r = Steady(() => call(part)); if (Judge(r) != Answer.Ok) return;
                foreach (object o in List(Json(r.Body), rows))
                {
                    Friend f; object at = o; if (inside != null) { var d = o as Dictionary<string, object>; if (d == null || !d.TryGetValue(inside, out at)) continue; }
                    string n = Cfg.Clean(T(at, name), 24); if (n == "" || !miss.TryGetValue(T(o, id), out f)) continue;
                    f.Name = n; f.Display = Cfg.Clean(T(at, display), 40); miss.Remove(f.Id); lock (called) called[f.Id] = new[] { f.Name, f.Display };
                }
            }
        }

        // Pseudo du propriétaire d'un serveur privé déjà résolu. Vide si Roblox ne le dit pas.
        public static string Owner(string cookie, Target t, string access)
        {
            if (t.Owner != "") { var one = new List<Friend> { new Friend { Id = t.Owner } }; Names(one); return one[0].Name.StartsWith(L.T("Joueur "), StringComparison.Ordinal) ? "" : one[0].Name; }
            List<Server> list; if (access == "" || Servers(cookie, t.Place, out list) != Answer.Ok) return "";
            var s = list.Find(x => string.Equals(x.Access, access, StringComparison.OrdinalIgnoreCase)); return s == null ? "" : s.Owner;
        }

        // Les serveurs privés d'un jeu que ce compte peut rejoindre : les siens, et ceux où on l'a invité.
        public static Answer Servers(string cookie, string place, out List<Server> list)
        {
            list = new List<Server>(); string next = "";
            for (int k = 0; k < 5; k++)
            {
                var r = Call("GET", Url("games", "/v1/games/" + place + "/private-servers?limit=100" + (next == "" ? "" : "&cursor=" + Uri.EscapeDataString(next))), cookie, null, null); var a = Judge(r); if (a != Answer.Ok) return a;
                var j = Json(r.Body);
                foreach (object o in List(j, "data"))
                {
                    object w; ((Dictionary<string, object>)o).TryGetValue("owner", out w); string key = T(o, "accessCode"), id = T(o, "vipServerId"); if (key == "" || !Regex.IsMatch(key, "^[0-9a-fA-F\\-]{36}$") || list.Exists(x => x.Access == key)) continue;
                    var s = new Server { Id = Regex.IsMatch(id, "^[0-9]{1,18}$") ? id : key, Name = Cfg.Clean(T(o, "name"), 50), Access = key, OwnerId = T(w, "id"), Owner = Cfg.Clean(T(w, "name"), 24) };
                    int.TryParse(T(o, "playing"), out s.Playing); int.TryParse(T(o, "maxPlayers"), out s.Max); list.Add(s);
                }
                next = T(j, "nextPageCursor"); if (next == "") break;
            }
            return Answer.Ok;
        }

        // Les serveurs privés du compte et ceux qu'on lui a partagés, tous jeux confondus. Roblox n'y met pas les clés d'accès : elles viennent ensuite de Servers.
        public static Answer Shared(string cookie, out List<Server> list)
        {
            list = new List<Server>();
            foreach (int tab in new[] { 1, 0 })
            {
                string next = "";
                for (int k = 0; k < 8; k++)
                {
                    var r = Call("GET", Url("games", "/v1/private-servers/my-private-servers?privateServersTab=" + tab + "&itemsPerPage=25" + (next == "" ? "" : "&cursor=" + Uri.EscapeDataString(next))), cookie, null, null); var a = Judge(r); if (a != Answer.Ok) return a;
                    var j = Json(r.Body);
                    foreach (object o in List(j, "data"))
                    {
                        var s = new Server { OwnerId = T(o, "ownerId"), Owner = Cfg.Clean(T(o, "ownerName"), 24), Name = Cfg.Clean(T(o, "name"), 50), Place = T(o, "placeId"), Universe = T(o, "universeId") };
                        if (Regex.IsMatch(s.Universe, "^[1-9][0-9]{0,17}$") && Regex.IsMatch(s.Place, "^[1-9][0-9]{0,17}$")) list.Add(s);
                    }
                    next = T(j, "nextPageCursor"); if (next == "") break;
                }
            }
            return Answer.Ok;
        }

        // Le nom de plusieurs jeux d'un coup, sans session.
        public static Dictionary<string, string> Titles(List<string> universes)
        {
            var d = new Dictionary<string, string>();
            for (int k = 0; k < universes.Count; k += 50)
                foreach (object o in List(Json(Call("GET", Url("games", "/v1/games?universeIds=" + string.Join(",", universes.GetRange(k, Math.Min(50, universes.Count - k)))), null, null, null).Body), "data")) d[T(o, "id")] = Cfg.Clean(T(o, "name"), 60);
            return d;
        }

        // La date de la dernière mise à jour de plusieurs jeux, et leur nom, sans session.
        public static Dictionary<string, KeyValuePair<DateTime, string>> Builds(List<string> universes)
        {
            var d = new Dictionary<string, KeyValuePair<DateTime, string>>(); DateTime at;
            for (int k = 0; k < universes.Count; k += 50)
                foreach (object o in List(Json(Call("GET", Url("games", "/v1/games?universeIds=" + string.Join(",", universes.GetRange(k, Math.Min(50, universes.Count - k)))), null, null, null).Body), "data"))
                    if (DateTime.TryParse(T(o, "updated"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out at)) d[T(o, "id")] = new KeyValuePair<DateTime, string>(at, Cfg.Clean(T(o, "name"), 60));
            return d;
        }

        // Les derniers jeux du compte selon Roblox : la ligne « Continuer » de sa page d'accueil, le plus récent d'abord.
        // Cette adresse n'est pas documentée : si elle change, seen dit quelles rubriques sont arrivées et la liste reste vide.
        public static Answer Played(string cookie, out List<Found> list, out string seen)
        {
            list = new List<Found>(); seen = ""; var r = Steady(() => Post(Url("apis", "/discovery-api/omni-recommendation"), cookie, "{\"pageType\":\"Home\",\"sessionId\":\"" + Guid.NewGuid() + "\"}")); var a = Judge(r); if (a != Answer.Ok) return a;
            var ids = new List<string>(); var names = new List<string>();
            foreach (object s in List(Json(r.Body), "sorts"))
            {
                string topic = T(s, "topic"); if (topic != "") names.Add(Cfg.Clean(topic, 40)); if (T(s, "topicId") != "100000003" && !Regex.IsMatch(topic, "^\\s*(contin|recent|récent|reprend|jeux récents|keep playing)", RegexOptions.IgnoreCase)) continue;
                foreach (object o in List(s, "recommendationList")) { string u = T(o, "contentId"); if (Regex.IsMatch(u, "^[1-9][0-9]{0,17}$") && !ids.Contains(u) && ids.Count < 50) ids.Add(u); }
            }
            seen = string.Join(", ", names); if (ids.Count == 0) return Answer.Ok; var by = new Dictionary<string, Found>();
            foreach (object o in List(Json(Call("GET", Url("games", "/v1/games?universeIds=" + string.Join(",", ids)), null, null, null).Body), "data")) { var f = new Found { Universe = T(o, "id"), Place = T(o, "rootPlaceId"), Name = Cfg.Clean(T(o, "name"), 60).Replace("|", " ") }; if (f.Name != "" && Regex.IsMatch(f.Place, "^[1-9][0-9]{0,17}$")) by[f.Universe] = f; }
            foreach (string u in ids) { Found f; if (by.TryGetValue(u, out f)) list.Add(f); } return Answer.Ok;
        }

        // ------------------------------------------------------------ recherche de jeux (publique, sans session)

        // text vide : les jeux les plus joués en ce moment.
        public static Answer Search(string text, int max, out List<Found> list)
        {
            list = new List<Found>(); string id = Guid.NewGuid().ToString();
            var r = Call("GET", text == "" ? Url("apis", "/explore-api/v1/get-sort-content?sessionId=" + id + "&sortId=top-playing-now&country=all&device=computer") : Url("apis", "/search-api/omni-search?searchQuery=" + Uri.EscapeDataString(text) + "&pageType=all&sessionId=" + id), null, null, null);
            var a = Judge(r); if (a != Answer.Ok) return a; var j = Json(r.Body); var all = new List<object>(List(j, "games"));
            foreach (object g in List(j, "searchResults")) if (T(g, "contentGroupType") == "Game") all.AddRange(List(g, "contents"));
            foreach (object o in all)
            {
                if (T(o, "isSponsored") == "True" || list.Count >= max) continue;
                var f = new Found { Universe = T(o, "universeId"), Place = T(o, "rootPlaceId"), Name = Cfg.Clean(T(o, "name"), 60) }; long.TryParse(T(o, "playerCount"), out f.Players);
                if (Regex.IsMatch(f.Universe, "^[1-9][0-9]{0,17}$") && Regex.IsMatch(f.Place, "^[1-9][0-9]{0,17}$") && f.Name != "" && !list.Exists(x => x.Universe == f.Universe)) list.Add(f);
            }
            return Answer.Ok;
        }

        public static string IconPath(string universe) { return Path.Combine(Cfg.Dir, "jeux", universe + ".petit.png"); }
        // Petites icônes des résultats, demandées en une fois. Vrai si au moins une est nouvelle.
        public static bool Icons(List<Found> list)
        {
            var miss = list.FindAll(f => !File.Exists(IconPath(f.Universe))); if (miss.Count == 0) return false; bool any = false;
            foreach (object o in List(Json(Call("GET", Url("thumbnails", "/v1/games/icons?universeIds=" + string.Join(",", miss.ConvertAll(f => f.Universe)) + "&returnPolicy=PlaceHolder&size=128x128&format=Png&isCircular=false"), null, null, null).Body), "data"))
            {
                string u = T(o, "imageUrl"); var f = miss.Find(x => x.Universe == T(o, "targetId")); if (f == null || u == "" || !Safe(u)) continue;
                byte[] b = Web.Bytes(u, 1000000); Directory.CreateDirectory(Path.GetDirectoryName(IconPath(f.Universe))); File.WriteAllBytes(IconPath(f.Universe), b); any = true;
            }
            return any;
        }

        public static string FacePath(string id) { return Path.Combine(Cfg.Dir, "visages", id + ".png"); }
        // Les visages manquants, demandés par paquets. tell : appelé après chaque paquet qui en apporte.
        public static void Faces(List<string> ids, Func<bool> stop, Action tell)
        {
            var miss = ids.FindAll(id => { string f = FacePath(id); return !File.Exists(f) || (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays >= 7; });
            for (int k = 0; k < miss.Count; k += 25)
            {
                bool any = false; var part = miss.GetRange(k, Math.Min(25, miss.Count - k));
                foreach (object o in List(Json(Call("GET", Url("thumbnails", "/v1/users/avatar-headshot?userIds=" + string.Join(",", part) + "&size=150x150&format=Png&isCircular=false"), null, null, null).Body), "data"))
                {
                    if (stop()) return;
                    string id = T(o, "targetId"), u = T(o, "imageUrl"); if (!part.Contains(id) || u == "" || !Safe(u)) continue;
                    byte[] b = Web.Bytes(u, 1000000); Directory.CreateDirectory(Path.GetDirectoryName(FacePath(id))); File.WriteAllBytes(FacePath(id), b); any = true;
                }
                if (any) tell();
            }
        }

        public static bool Face(string id)
        {
            string f = FacePath(id); if (File.Exists(f) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays < 7) return false;
            return Grab(Call("GET", Url("thumbnails", "/v1/users/avatar-headshot?userIds=" + id + "&size=150x150&format=Png&isCircular=false"), null, null, null).Body, f);
        }
    }
}
