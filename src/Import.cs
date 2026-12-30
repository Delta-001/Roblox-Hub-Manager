using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace RobloxHub
{
    // Lit les comptes de Roblox Account Manager (ic3w0lf22, GPL-3.0). Son fichier n'est jamais modifié, et ses mots de passe enregistrés sont ignorés.
    static class Import
    {
        public class Found { public string Id, Name, Alias, Group, Note, Cookie; }

        // Entropie publique (faute « BUY » comprise), présente telle quelle dans le code source de Roblox Account Manager.
        static readonly byte[] Entropy = Encoding.ASCII.GetBytes("ROBLOX ACCOUNT MANAGER | :) | BROUGHT TO YOU BUY ic3w0lf");
        const string Locked = "Roblox Account Manager cr";

        // Le dossier de RAM s'il tourne en ce moment, sinon null.
        public static string Guess()
        {
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    if (p.ProcessName.IndexOf("Account Manager", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try { string f = Path.Combine(Path.GetDirectoryName(p.MainModule.FileName), "AccountData.json"); if (File.Exists(f)) return f; }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
                }
            return null;
        }

        public static List<Found> Read(string file, out string error)
        {
            error = null; var list = new List<Found>(); byte[] raw;
            try { using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { if (s.Length > 20000000) { error = L.T("Ce fichier est trop gros pour être un fichier de comptes."); return list; } raw = new byte[s.Length]; int n = 0, k; while (n < raw.Length && (k = s.Read(raw, n, raw.Length - n)) > 0) n += k; } }
            catch (IOException) { error = L.T("Impossible de lire le fichier."); return list; }
            catch (UnauthorizedAccessException) { error = L.T("Windows interdit de lire ce fichier."); return list; }
            if (Encoding.ASCII.GetString(raw, 0, Math.Min(raw.Length, Locked.Length)) == Locked) { error = L.T("Ce fichier est protégé par un mot de passe. Retire-le d'abord dans Roblox Account Manager, puis recommence."); return list; }
            try { raw = ProtectedData.Unprotect(raw, Entropy, DataProtectionScope.CurrentUser); }
            catch (CryptographicException) { if (raw.Length == 0 || raw[0] != '[') { error = L.T("Ce fichier vient d'un autre PC, ou n'est pas un fichier de comptes."); return list; } }
            try
            {
                var json = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 40000000 };
                var all = json.DeserializeObject(Encoding.UTF8.GetString(raw)) as object[]; if (all == null) { error = L.T("Fichier de comptes illisible."); return list; }
                foreach (object o in all)
                {
                    var d = o as Dictionary<string, object>; if (d == null) continue;
                    Func<string, string> T = k => { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : ""; };
                    long id; if (!long.TryParse(T("UserID"), out id) || id <= 0 || !Sane(T("SecurityToken")) || T("Username") == "") continue;
                    string g = Cfg.Clean(T("Group"), 30); if (g == "Default") g = "";
                    list.Add(new Found { Id = id.ToString(), Name = Cfg.Clean(T("Username"), 24), Alias = Cfg.Clean(T("Alias"), 50), Group = g, Note = Cfg.Clean(T("Description"), 200), Cookie = T("SecurityToken") });
                }
            }
            catch (ArgumentException) { error = L.T("Fichier de comptes illisible."); }
            catch (InvalidOperationException) { error = L.T("Fichier de comptes illisible."); }
            finally { Array.Clear(raw, 0, raw.Length); }
            return list;
        }

        // Une session ne contient ni espace ni séparateur : sinon elle pourrait ajouter des en-têtes aux requêtes.
        public static bool Sane(string cookie)
        {
            if (cookie == null || cookie.Length < 50 || cookie.Length > 8000) return false;
            foreach (char c in cookie) if (c <= ' ' || c == ';' || c == ',' || c == '"' || c > '~') return false;
            return true;
        }
    }
}
