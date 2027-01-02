using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace RobloxHub
{
    class Account
    {
        public string Id = "", Name = "", Display = "", Group = "", Note = "";
        // Identifiant de navigateur donné à Roblox au lancement : c'est lui qui relie une fenêtre à son compte.
        public string Tracker = "";
        public DateTime LastUse = DateTime.MinValue;
        // La dernière fois que Roblox a confirmé que sa connexion marche.
        public DateTime Checked = DateTime.MinValue;
        public bool Expired;
        // Clé de session, chiffrée même en mémoire. Elle ne quitte ce processus que vers roblox.com.
        public byte[] Secret;
        // État de passage, jamais enregistré.
        public string Status = ""; public bool Busy, Failed;
    }

    class Game
    {
        // Target : le texte à donner au lanceur. Name : le nom du jeu.
        public string Target = "", Name = ""; public bool Star;
        // Kept : affiché dans l'onglet Jeux. Label : nom donné à un serveur privé. Owner : pseudo de son propriétaire.
        public bool Kept, Private; public string Place = "", Universe = "", Label = "", Owner = "";
        // Group : classement dans l'onglet Jeux. Access : clé d'un serveur privé, pour reconnaître celui que Roblox liste aussi.
        public string Group = "", Access = "";
    }

    // Des comptes à lancer ensemble dans un même jeu. Target vide : l'accueil de Roblox.
    class Team { public string Name = "", Target = ""; public readonly List<string> Ids = new List<string>(); }

    // Une partie jouée par un compte. Share, Link et Access : le serveur privé, s'il y en avait un. Owner : à qui il est.
    class Past { public string Account = "", Universe = "", Place = "", Name = "", Share = "", Link = "", Access = "", Owner = ""; public DateTime At; public bool Private { get { return Share != "" || Link != "" || Access != ""; } } }

    // Un serveur privé épinglé par un compte. Key : sa fiche (lien complet, ou « vps: » et son numéro). Access : sa clé, jamais montrée.
    class Pin { public string Id = "", Account = "", Universe = "", Place = "", Key = "", Access = "", Owner = "", Name = ""; }

    // Les comptes, dans un fichier que seule cette session Windows peut déchiffrer. Aucun mot de passe n'y est gardé.
    class Vault
    {
        static readonly byte[] Salt = Encoding.ASCII.GetBytes("RobloxHubManager.v1");
        public readonly List<Account> Accounts = new List<Account>();
        public readonly List<Game> Games = new List<Game>();
        // Numéros des amis mis en favori.
        public readonly List<string> Pals = new List<string>();
        // Amis favoris dont on veut être prévenu, et le compte qui les a en ami.
        public readonly Dictionary<string, string> Bells = new Dictionary<string, string>();
        // Pour une cloche : les seuls jeux qui comptent, numéro puis nom. Absent ou vide : tous.
        public readonly Dictionary<string, Dictionary<string, string>> BellGames = new Dictionary<string, Dictionary<string, string>>();
        public readonly List<Team> Teams = new List<Team>();
        // Les dernières parties, la plus récente d'abord.
        public readonly List<Past> Pasts = new List<Past>();
        // Les serveurs épinglés, dans l'ordre choisi.
        public readonly List<Pin> Pins = new List<Pin>();
        // Jeux récents venus de Roblox et masqués ici : compte, barre, univers.
        public readonly HashSet<string> Hidden = new HashSet<string>();
        // Pour chaque jeu favori, la date de sa dernière mise à jour connue.
        public readonly Dictionary<string, DateTime> Builds = new Dictionary<string, DateTime>();
        // Le fichier existe mais n'a pas pu être lu : on n'enregistre rien, pour ne pas l'écraser.
        public bool Unread { get; private set; }

        static string FilePath { get { return Path.Combine(Cfg.Dir, "comptes.dat"); } }

        public static byte[] Seal(string s) { byte[] b = Encoding.UTF8.GetBytes(s); try { return ProtectedData.Protect(b, Salt, DataProtectionScope.CurrentUser); } finally { Array.Clear(b, 0, b.Length); } }
        public static string Open(byte[] b) { return Encoding.UTF8.GetString(ProtectedData.Unprotect(b, Salt, DataProtectionScope.CurrentUser)); }

        public Account Find(string id) { return Accounts.Find(a => a.Id == id); }

        // Ajoute le compte, ou met à jour sa session s'il est déjà là. Les notes et le groupe existants sont gardés.
        public Account Put(string id, string name, string display, string cookie)
        {
            var a = Find(id);
            if (a == null) { a = new Account { Id = id, Tracker = NewTracker() }; Accounts.Add(a); }
            a.Name = name; if (display != null) a.Display = display;
            a.Secret = Seal(cookie); a.Expired = a.Failed = false; a.Status = "";
            return a;
        }

        string NewTracker()
        {
            var b = new byte[4];
            using (var r = RandomNumberGenerator.Create())
                while (true)
                {
                    r.GetBytes(b); string t = "1" + (BitConverter.ToUInt32(b, 0) % 900000000 + 100000000).ToString(CultureInfo.InvariantCulture);
                    if (!Accounts.Exists(a => a.Tracker == t)) return t;
                }
        }

        public void Load()
        {
            if (!File.Exists(FilePath)) return;
            string text = null;
            foreach (string f in new[] { FilePath, FilePath + ".bak" })
            {
                try { if (File.Exists(f)) text = Open(File.ReadAllBytes(f)); }
                catch (CryptographicException) { }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                if (text != null) break;
            }
            if (text == null) { Unread = true; return; }
            Account a = null; Game g = null;
            foreach (string l in text.Split('\n'))
            {
                if (l == "[compte]") { a = new Account(); g = null; Accounts.Add(a); continue; }
                if (l == "[jeu]") { g = new Game(); a = null; Games.Add(g); continue; }
                int i = l.IndexOf('='); if (i < 1) continue;
                string k = l.Substring(0, i), v = l.Substring(i + 1); long n;
                if (k == "ami") { if (!Pals.Contains(v)) Pals.Add(v); continue; }
                if (k == "cloche") { int m = v.IndexOf(':'); if (m > 0) Bells[v.Substring(0, m)] = v.Substring(m + 1); continue; }
                if (k == "maj") { int m = v.IndexOf('|'); if (m > 0 && long.TryParse(v.Substring(m + 1), out n) && n > 0) Builds[v.Substring(0, m)] = DateTime.FromFileTimeUtc(n); continue; }
                // Une ligne chacun : une ancienne version les saute sans rien casser.
                if (k == "clochejeu") { var q = v.Split(new[] { '|' }, 3); if (q.Length == 3) { Dictionary<string, string> d; if (!BellGames.TryGetValue(q[0], out d)) BellGames[q[0]] = d = new Dictionary<string, string>(); d[q[1]] = q[2]; } continue; }
                if (k == "equipe") { var q = v.Split(new[] { '|' }, 3); if (q.Length == 3) { var t = new Team { Target = q[1], Name = q[2] }; t.Ids.AddRange(q[0].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); Teams.Add(t); } continue; }
                if (k == "epingle") { var q = v.Split(new[] { '|' }, 8); if (q.Length == 8) Pins.Add(new Pin { Id = q[0], Account = q[1], Universe = q[2], Place = q[3], Key = q[4], Access = q[5], Owner = q[6], Name = q[7] }); continue; }
                if (k == "masque") { Hidden.Add(v); continue; }
                if (k == "partie") { var q = v.Split(new[] { '|' }, 9); if (q.Length == 9 && long.TryParse(q[3], out n) && n > 0) Pasts.Add(new Past { Account = q[0], Universe = q[1], Place = q[2], At = DateTime.FromFileTimeUtc(n), Share = q[4], Link = q[5], Access = q[6], Owner = q[7], Name = q[8] }); continue; }
                if (g != null) switch (k) { case "cible": g.Target = v; break; case "nom": g.Name = v; break; case "favori": g.Star = v == "1"; break; case "garde": g.Kept = v == "1"; break; case "prive": g.Private = v == "1"; break; case "place": g.Place = v; break; case "univers": g.Universe = v; break; case "titre": g.Label = v; break; case "proprio": g.Owner = v; break; case "rangement": g.Group = v; break; case "acces": g.Access = v; break; }
                if (a != null) switch (k)
                {
                    case "id": a.Id = v; break; case "nom": a.Name = v; break; case "affiche": a.Display = v; break; case "groupe": a.Group = v; break; case "note": a.Note = v; break;
                    case "suivi": a.Tracker = v; break; case "expire": a.Expired = v == "1"; break; case "session": a.Secret = Seal(v); break;
                    case "verif": if (long.TryParse(v, out n) && n > 0) a.Checked = DateTime.FromFileTimeUtc(n); break;
                    case "vu": if (long.TryParse(v, out n) && n > 0) a.LastUse = DateTime.FromFileTimeUtc(n); break;
                }
            }
            // Avant la 0.5, un serveur privé avait sa propre carte : il se range maintenant sous celle de son jeu.
            if (!text.StartsWith("[v2]", StringComparison.Ordinal)) foreach (var p in Games.FindAll(x => x.Kept && x.Private && x.Universe != "")) if (!Games.Exists(x => x.Kept && !x.Private && x.Universe == p.Universe)) Games.Add(new Game { Target = p.Place, Place = p.Place, Universe = p.Universe, Name = p.Name, Kept = true });
            Accounts.RemoveAll(x => x.Id == "" || x.Secret == null);
            foreach (var x in Accounts) if (x.Tracker == "") x.Tracker = NewTracker();
        }

        public void Save()
        {
            if (Unread) return;
            var b = new StringBuilder("[v2]\n"); foreach (string p in Pals) b.Append("ami=").Append(p).Append('\n'); foreach (var c in Bells) b.Append("cloche=").Append(c.Key).Append(':').Append(c.Value).Append('\n');
            foreach (var g in BellGames) if (Bells.ContainsKey(g.Key)) foreach (var u in g.Value) b.Append("clochejeu=").Append(g.Key).Append('|').Append(u.Key).Append('|').Append(u.Value).Append('\n');
            foreach (var u in Builds) b.Append("maj=").Append(u.Key).Append('|').Append(u.Value.ToFileTimeUtc()).Append('\n');
            foreach (var t in Teams) b.Append("equipe=").Append(string.Join(",", t.Ids)).Append('|').Append(t.Target).Append('|').Append(t.Name).Append('\n');
            foreach (var p in Pins) b.Append("epingle=").Append(p.Id).Append('|').Append(p.Account).Append('|').Append(p.Universe).Append('|').Append(p.Place).Append('|').Append(p.Key).Append('|').Append(p.Access).Append('|').Append(p.Owner).Append('|').Append(p.Name).Append('\n');
            foreach (string h in Hidden) b.Append("masque=").Append(h).Append('\n');
            foreach (var p in Pasts) b.Append("partie=").Append(p.Account).Append('|').Append(p.Universe).Append('|').Append(p.Place).Append('|').Append(p.At.ToFileTimeUtc()).Append('|').Append(p.Share).Append('|').Append(p.Link).Append('|').Append(p.Access).Append('|').Append(p.Owner).Append('|').Append(p.Name).Append('\n');
            foreach (var a in Accounts)
                b.Append("[compte]\nid=").Append(a.Id).Append("\nnom=").Append(a.Name).Append("\naffiche=").Append(a.Display).Append("\ngroupe=").Append(a.Group).Append("\nnote=").Append(a.Note)
                 .Append("\nsuivi=").Append(a.Tracker).Append("\nexpire=").Append(a.Expired ? 1 : 0).Append("\nvu=").Append(a.LastUse == DateTime.MinValue ? 0 : a.LastUse.ToFileTimeUtc()).Append("\nverif=").Append(a.Checked == DateTime.MinValue ? 0 : a.Checked.ToFileTimeUtc()).Append("\nsession=").Append(Open(a.Secret)).Append('\n');
            foreach (var g in Games) b.Append("[jeu]\ncible=").Append(g.Target).Append("\nnom=").Append(g.Name).Append("\nfavori=").Append(g.Star ? 1 : 0).Append("\ngarde=").Append(g.Kept ? 1 : 0).Append("\nprive=").Append(g.Private ? 1 : 0)
                .Append("\nplace=").Append(g.Place).Append("\nunivers=").Append(g.Universe).Append("\ntitre=").Append(g.Label).Append("\nproprio=").Append(g.Owner).Append("\nrangement=").Append(g.Group).Append("\nacces=").Append(g.Access).Append('\n');
            try
            {
                Directory.CreateDirectory(Cfg.Dir); string tmp = FilePath + ".tmp";
                File.WriteAllBytes(tmp, Seal(b.ToString()));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak"); else File.Move(tmp, FilePath);
            }
            catch (IOException e) { Recovery.Note("enregistrement des comptes", e); }
            catch (UnauthorizedAccessException e) { Recovery.Note("enregistrement des comptes", e); }
        }
    }
}
