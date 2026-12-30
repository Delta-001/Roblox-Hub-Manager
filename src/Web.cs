using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RobloxHub
{
    // Accès à Internet hors comptes : la recherche de mise à jour (sur clic, et si l'option est active, toutes les 20 min et au lancement d'un compte), et le nom d'un compte Roblox inconnu du PC.
    static class Web
    {
        static HttpWebResponse Open(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "Roblox-Hub-Manager"; r.Timeout = r.ReadWriteTimeout = 15000;
            return (HttpWebResponse)r.GetResponse();
        }

        public static byte[] Bytes(string url, int max)
        {
            using (var r = Open(url)) using (var s = r.GetResponseStream()) using (var m = new MemoryStream())
            {
                var b = new byte[32768]; int n;
                while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > max) throw new IOException(L.T("Réponse trop grande.")); }
                return m.ToArray();
            }
        }

        public static string Text(string url) { return Encoding.UTF8.GetString(Bytes(url, 1000000)); }
    }

    // Du numéro de compte écrit par Roblox dans son journal au nom d'utilisateur.
    static class Accounts
    {
        const string Api = "https://users.roblox.com/v1/users/";

        // done est appelé avec le nom, seulement s'il est trouvé.
        public static void Find(string id, IDictionary<string, string> cache, Action<string, bool> done)
        {
            string known; if (!cache.TryGetValue(id, out known)) known = null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string n = Local(id);
                if (n != null) { done(n, false); return; }
                if (known != null) { done(known, false); return; }
                try { n = Pick(Web.Text(Api + id), "\"name\"\\s*:\\s*\"([A-Za-z0-9_]{3,20})\""); if (n != null) done(n, true); }
                catch (WebException) { }
                catch (IOException) { }
            });
        }

        static string Pick(string text, string pattern) { var m = Regex.Match(text, pattern); return m.Success ? m.Groups[1].Value : null; }

        // Roblox garde la liste des comptes utilisés sur ce PC. On n'y lit que le nom du compte demandé.
        static string Local(string id)
        {
            try
            {
                string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "LocalStorage", "appStorage.json"), t;
                using (var s = new StreamReader(new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8)) t = s.ReadToEnd().Replace("\\\"", "\"");
                return Pick(t, "\"" + id + "\"\\s*:\\s*\\{[^{}]*?\"username\"\\s*:\\s*\"([A-Za-z0-9_]{3,20})\"");
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }

    class Updater
    {
        const string Api = "https://api.github.com/repos/Delta-001/Roblox-Hub-Manager/releases/latest";
        const string Files = "https://github.com/Delta-001/Roblox-Hub-Manager/releases/download/";
        const string Asset = "Roblox-Hub-Manager.exe";

        public static readonly Version Mine = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        public static string Name(Version v) { return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build); }
        // Les versions d'avant 1.3 n'annoncent pas leur numéro.
        public static bool Older(string v) { Version x; return !Version.TryParse(v ?? "", out x) || x < Mine; }

        readonly string exe; readonly Action<Action> post; readonly Action changed; readonly Action restart;
        string url, sha; Version next; bool busy, looking;
        // Les nouveautés écrites par la version proposée. Vide tant qu'il n'y en a pas.
        public string Notes = "";
        const string Raw = "https://raw.githubusercontent.com/Delta-001/Roblox-Hub-Manager/";
        public string State { get; private set; }
        // Vide : une opération est en cours, le bouton est grisé.
        public string Button { get { return busy ? "" : next != null ? L.T("Installer la ") + Name(next) : L.T("Mettre à jour"); } }

        public Updater(string path, Action<Action> onMain, Action onChange, Action onReady) { exe = path; post = onMain; changed = onChange; restart = onReady; State = L.T("Version ") + Name(Mine) + "."; }

        void Say(string s, bool still) { post(() => { State = s; busy = still; changed(); }); }

        // Le numéro de la version proposée. Vide : rien de neuf.
        public string Offer { get { return next == null || busy ? "" : Name(next); } }

        // Recherche discrète : ni message d'erreur ni changement d'état tant qu'il n'y a rien de nouveau. done est appelé à la fin, trouvé ou non.
        Action after;
        public void Look(Action done)
        {
            if (busy) return; if (done != null) after = done; if (looking) return; looking = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Check(true); } catch (WebException) { } catch (IOException) { }
                finally { post(() => { looking = false; var a = after; after = null; if (a != null) a(); }); }
            });
        }

        public void Click()
        {
            if (busy) return;
            busy = true; State = next == null ? L.T("Recherche…") : L.T("Téléchargement…"); changed();
            bool install = next != null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { if (install) Install(); else Check(false); }
                catch (WebException e) { var w = e.Response as HttpWebResponse; if (w != null && w.StatusCode == HttpStatusCode.NotFound) Say(L.T("Version ") + Name(Mine) + L.T(". Aucune version n'est encore publiée."), false); else Say(L.T("GitHub ne répond pas. Vérifie ta connexion et réessaie."), false); }
                catch (IOException e) { Say(L.T("Mise à jour impossible : ") + e.Message, false); }
                catch (UnauthorizedAccessException) { Say(L.T("Windows interdit d'écrire dans le dossier de l'app. Déplace l'exe ailleurs et réessaie."), false); }
            });
        }

        void Check(bool quiet)
        {
            string t = Web.Text(Api); Version v;
            var tag = Regex.Match(t, "\"tag_name\"\\s*:\\s*\"v?([0-9.]+)\"");
            if (!tag.Success || !Version.TryParse(tag.Groups[1].Value, out v)) { if (!quiet) Say(L.T("Réponse de GitHub inattendue."), false); return; }
            v = new Version(v.Major, v.Minor, Math.Max(0, v.Build), 0);
            if (v <= Mine) { if (!quiet) Say(L.T("Version ") + Name(Mine) + L.T(", c'est la dernière."), false); return; }
            if (quiet && v == next) return;
            int at = t.IndexOf("\"" + Asset + "\"", StringComparison.Ordinal); string rest = at < 0 ? "" : t.Substring(at);
            var d = Regex.Match(rest, "\"digest\"\\s*:\\s*\"sha256:([0-9a-f]{64})\""); var u = Regex.Match(rest, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"");
            if (!d.Success || !u.Success || !u.Groups[1].Value.StartsWith(Files, StringComparison.Ordinal)) { if (!quiet) Say(L.T("La version ") + Name(v) + L.T(" existe, mais son fichier est introuvable."), false); return; }
            string notes = ""; try { notes = Web.Text(Raw + tag.Groups[1].Value + (L.En ? "/src/Nouveautes.en.txt" : "/src/Nouveautes.txt")); } catch (WebException) { } catch (IOException) { }
            post(() => { if (quiet && busy) return; Notes = notes; url = u.Groups[1].Value; sha = d.Groups[1].Value; next = v; busy = false; State = L.T("La version ") + Name(v) + L.T(" est disponible (tu as la ") + Name(Mine) + ")."; changed(); });
        }

        void Install()
        {
            byte[] b = Web.Bytes(url, 30000000); string h;
            using (var x = SHA256.Create()) h = BitConverter.ToString(x.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
            if (h != sha) { Say(L.T("Fichier reçu abîmé, rien n'a été changé. Réessaie."), false); return; }
            string fresh = exe + ".new", old = exe + ".old";
            File.WriteAllBytes(fresh, b);
            // Un exe qui tourne ne peut pas être écrasé, mais il peut être renommé.
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);
            try { File.Move(fresh, exe); }
            catch (Exception) { File.Move(old, exe); throw; }
            Say(L.T("Redémarrage…"), true); post(restart);
        }

        // Au démarrage suivant : la nouvelle version tourne, l'ancienne ne sert plus.
        public static void Clean(string exe)
        {
            foreach (string f in new[] { exe + ".old", exe + ".new" })
                try { if (File.Exists(f)) File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
