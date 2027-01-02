using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace RobloxHub
{
    class Slot
    {
        public string Name = "";
        // Auto : porte le nom du compte Roblox dès qu'il est connu. Renommer l'instance à la main l'arrête.
        public bool Auto = true;
        // Numéro du compte Roblox à qui appartiennent ces réglages. Vide : réglages d'une fenêtre sans compte connu.
        public string Account = "";
        public int Color;
        public bool Enabled = true;
        public double Interval = 19;
        public int Mode;
        public bool Mute;
        public int Remind = 60;
        public DateTime RemindAt = DateTime.MinValue;
        // Limite de FPS de ce compte. 0 : celle de Réglages. -1 : sans limite.
        public int Fps;
    }

    class Profile
    {
        public string Name = "";
        public double Interval = 19;
        public int Mode, Remind = 60;
        public bool Mute;
    }

    class Cfg
    {
        public bool ResetOnFocus = true, Smart = true, SoloSound, KeepAwake = true, Overlay = true, HotKeys = true;
        public bool RemindOpen = true, RemindSound = true, AlertLost = true, TrimRam = true, Effects = true, EverMuted, Stale;
        // Multi : autoriser plusieurs Roblox à la fois. LaunchDelay : secondes entre deux lancements.
        // FullClose : quand la fenêtre d'un compte lancé d'ici est fermée, fermer aussi la copie cachée que Roblox laisse derrière.
        public bool Multi, FullClose = true; public int LaunchDelay = 8;
        // PalAlert : prévenir quand un ami favori dont la cloche est allumée entre en jeu.
        // PalQuiet : pas de bulle ni de son pendant qu'un Roblox est au premier plan, seulement le journal.
        public bool PalAlert = true, PalQuiet;
        // Limite de FPS de Roblox. CapMode : 0 on n'y touche pas, 1 celle choisie (Cap), 2 sans limite.
        // CapBefore : la limite d'avant, à remettre quand on repasse à 0. CapWrote : la dernière écrite par l'app.
        public const int NoValue = int.MinValue, MaxCap = 2000; public int CapMode, Cap = 240, CapBefore = NoValue, CapWrote = NoValue;
        // Force des sons de l'app (0 à 100), son des rappels et déconnexions, son des amis : numéros dans Audio.Sounds.
        public int Volume = 70, Sound, PalSound;
        // Ranger les fenêtres : sur quel écran (« * » tous, vide celui de l'app), et tout seul quand un compte s'ouvre ou se ferme.
        public string TileOn = ""; public bool AutoTile;
        // Chercher les mises à jour toutes les 20 minutes et à chaque lancement d'un compte, et les proposer à ce moment-là.
        public bool AutoCheck = true;
        // Lang : « fr » ou « en ». Titles : pseudo dans le titre des fenêtres Roblox. MemGuard : prévenir avant un lancement si la mémoire manque.
        // GameSleep : mettre les comptes en Veille pendant un autre jeu en plein écran. GameAlert : prévenir quand un jeu favori est mis à jour.
        // Look : apparence choisie dans la fenêtre (accent, tailles, ordre), lue par elle seule.
        // Keys : raccourcis clavier, voir Shortcuts. Tend : vérifier les connexions des comptes de temps en temps. TendNag : le rappeler quand l'un est délaissé depuis une semaine.
        public string Look = "", Lang = "fr", Keys = ""; public bool Tend, TendNag = true; public DateTime Nagged = DateTime.MinValue; public bool Titles = true, MemGuard = true, GameSleep, GameAlert = true;
        // Comptes repérés que l'utilisateur ne veut pas ajouter : l'app ne le propose plus.
        public readonly List<string> NoAdd = new List<string>();
        // La dernière version dont les nouveautés ont été montrées. Vide : une version d'avant cette page.
        public string Seen = "";
        // Compte utilisé par l'onglet Jeux.
        public string JoinWith = "";
        public int Theme, AutoSleep, Key = 0x7E, OverlayX = int.MinValue, OverlayY = int.MinValue;
        public long TotalFlashes, TotalAfk;
        public readonly List<Slot> Slots = new List<Slot>();
        public readonly List<Profile> Profiles = new List<Profile>();
        // Noms de comptes demandés à Roblox, pour ne les demander qu'une fois.
        public readonly Dictionary<string, string> Accounts = new Dictionary<string, string>();
        // Processus laissés à 2 threads par le mode Éco : « pid@démarrage@processeurs d'origine ».
        public readonly List<string> Limited = new List<string>();
        // Unread : le fichier existe mais n'a pas pu être lu. On n'enregistre rien, pour ne pas l'écraser.
        public bool Dirty, Unread;

        public static readonly string[] Names = { "Plume", "Braise", "Menthe", "Lavande", "Miel", "Corail", "Brume", "Cerise" };
        public const int MinInterval = 1, MaxInterval = 240, MaxSlide = 30, MaxRemind = 1440;

        public static string Dir
        {
            get
            {
                string d = Environment.GetEnvironmentVariable("HUB_DATA");
                return string.IsNullOrEmpty(d) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RobloxHubManager") : d;
            }
        }
        static string FilePath { get { return Path.Combine(Dir, "config.ini"); } }

        public Slot SlotAt(int i)
        {
            while (Slots.Count <= i)
                Slots.Add(new Slot { Name = Names[Slots.Count % Names.Length], Color = Slots.Count % 8 });
            return Slots[i];
        }

        // Les réglages d'un compte, qu'il soit ouvert ou non. null : il n'en a pas encore.
        public Slot Of(string account) { return Slots.Find(s => s.Account == account); }

        public static string Clean(string s, int max)
        {
            var b = new StringBuilder();
            foreach (char c in s ?? "") if (!char.IsControl(c) && b.Length < max) b.Append(c);
            return b.ToString().Trim();
        }

        static int Clamp(int v, int a, int b) { return v < a ? a : v > b ? b : v; }

        // null : illisible, même après une seconde d'essais (antivirus, sauvegarde en cours…).
        static Dictionary<string, string> Read(string path)
        {
            for (int k = 0; k < 10; k++)
            {
                try
                {
                    var d = new Dictionary<string, string>();
                    foreach (string l in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        int i = l.IndexOf('=');
                        if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1);
                    }
                    return d;
                }
                catch (FileNotFoundException) { return null; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                System.Threading.Thread.Sleep(100);
            }
            return null;
        }

        // Premier démarrage : reprend les réglages de Roblox Anti-AFK s'il a été utilisé sur ce PC.
        static void Inherit()
        {
            string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RobloxAntiAFK", "config.ini");
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HUB_DATA")) || File.Exists(FilePath) || !File.Exists(old)) return;
            try { Directory.CreateDirectory(Dir); File.Copy(old, FilePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public static Cfg Load()
        {
            var c = new Cfg(); Inherit();
            if (!File.Exists(FilePath)) { c.Seen = Updater.Name(Updater.Mine); c.Lang = L.Usual; return c; } // toute première fois : rien de neuf à montrer
            var d = Read(FilePath);
            if (d != null && d.Count == 0) d = Read(FilePath + ".bak") ?? d; // vidé par une coupure de courant
            if (d == null) { c.Unread = true; return c; }

            Func<string, bool, bool> B = (k, v) => d.ContainsKey(k) ? d[k] == "1" : v;
            Func<string, int, int> I = (k, v) => { int r; return d.ContainsKey(k) && int.TryParse(d[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out r) ? r : v; };
            Func<string, double> T = k => Duration.Snap(d.ContainsKey(k) ? Duration.Unwire(d[k], 19) : 19, MinInterval, MaxInterval);
            Func<string, string, string> S = (k, v) => d.ContainsKey(k) ? Clean(d[k], 40) : v;

            c.ResetOnFocus = B("reset", true); c.Smart = B("smart", true); c.SoloSound = B("solo", false);
            c.KeepAwake = B("awake", true); c.Overlay = B("overlay", true); c.HotKeys = B("hotkeys", true);
            c.RemindOpen = B("remindopen", true); c.RemindSound = B("remindsound", true); c.AlertLost = B("alertlost", true);
            c.TrimRam = B("trim", true); c.Effects = B("effects", true); c.EverMuted = B("evermuted", false); c.Stale = B("stale", c.EverMuted); // absent : ancienne version, on ne sait pas
            c.Theme = Clamp(I("theme", 0), 0, RobloxHub.Theme.All.Length - 1);
            foreach (var kv in d) if (kv.Key.StartsWith("account.", StringComparison.Ordinal) && c.Accounts.Count < 200) c.Accounts[kv.Key.Substring(8)] = Clean(kv.Value, 24);
            c.AutoSleep = Clamp(I("autosleep", 0), 0, 240); c.Key = Clamp(I("key", 0x7E), 8, 0xFE);
            c.OverlayX = I("ox", int.MinValue); c.OverlayY = I("oy", int.MinValue);
            long n; if (d.ContainsKey("flashes") && long.TryParse(d["flashes"], out n)) c.TotalFlashes = n;
            if (d.ContainsKey("afk") && long.TryParse(d["afk"], out n)) c.TotalAfk = n;

            if (d.ContainsKey("limited")) c.Limited.AddRange(d["limited"].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));

            c.Look = d.ContainsKey("look") ? Clean(d["look"], 300) : ""; c.Keys = d.ContainsKey("keys") ? Clean(d["keys"], 300) : ""; c.Tend = B("tend", false); c.TendNag = B("tendnag", true); long nag; if (d.ContainsKey("nagged") && long.TryParse(d["nagged"], out nag) && nag > 0) c.Nagged = DateTime.FromFileTimeUtc(nag); c.Lang = S("lang", "fr") == "en" ? "en" : "fr"; c.Titles = B("titles", true); c.MemGuard = B("memguard", true); c.GameSleep = B("gamesleep", false); c.GameAlert = B("gamealert", true);
            c.TileOn = S("tileon", ""); c.AutoTile = B("autotile", false); c.AutoCheck = B("autocheck", true); if (d.ContainsKey("noadd")) c.NoAdd.AddRange(d["noadd"].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); c.Volume = Clamp(I("volume", 70), 0, 100); c.Sound = Clamp(I("sound", 0), 0, Audio.Sounds.Length - 1); c.PalSound = Clamp(I("palsound", 0), 0, Audio.Sounds.Length - 1); c.Seen = S("seen", ""); c.JoinWith = S("joinwith", ""); c.Multi = B("multi", false); c.FullClose = B("fullclose", true); c.PalAlert = B("palalert", true); c.PalQuiet = B("palquiet", false); c.CapMode = Clamp(I("capmode", B("nocap", false) ? 2 : 0), 0, 2); c.Cap = Clamp(I("cap", 240), 1, MaxCap); c.CapBefore = I("capbefore", NoValue); c.CapWrote = I("capwrote", NoValue); c.LaunchDelay = Clamp(I("launchdelay", 8), 0, 60);
            for (int i = 0; i < 500 && d.ContainsKey("s" + i + ".name"); i++)
            {
                string k = "s" + i + ".";
                c.Slots.Add(new Slot
                {
                    Name = S(k + "name", "Instance"), Auto = B(k + "auto", Array.IndexOf(Names, d[k + "name"]) >= 0), Account = S(k + "account", ""), Color = Clamp(I(k + "color", i % 8), 0, 7), Enabled = B(k + "on", true),
                    Interval = T(k + "min"), Mode = Clamp(I(k + "mode", 0), 0, 2),
                    Mute = B(k + "mute", false), Remind = Clamp(I(k + "remind", 60), 1, MaxRemind), Fps = Clamp(I(k + "fps", 0), -1, MaxCap),
                    RemindAt = d.ContainsKey(k + "remindat") && long.TryParse(d[k + "remindat"], out n) && n > 0 && n < 9999999999 ? Epoch.AddSeconds(n) : DateTime.MinValue
                });
            }
            for (int i = 0; i < 64 && d.ContainsKey("p" + i + ".name"); i++)
            {
                string k = "p" + i + ".";
                c.Profiles.Add(new Profile
                {
                    Name = S(k + "name", "Profil"), Interval = T(k + "min"),
                    Mode = Clamp(I(k + "mode", 0), 0, 2), Mute = B(k + "mute", false), Remind = Clamp(I(k + "remind", 60), 1, MaxRemind)
                });
            }
            return c;
        }

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public void Save()
        {
            if (Unread) { Dirty = false; return; }
            var b = new StringBuilder();
            Action<string, object> W = (k, v) => b.Append(k).Append('=').Append(v is bool ? ((bool)v ? "1" : "0") : Convert.ToString(v, CultureInfo.InvariantCulture)).Append('\n');
            W("reset", ResetOnFocus); W("smart", Smart); W("solo", SoloSound); W("awake", KeepAwake); W("overlay", Overlay); W("hotkeys", HotKeys);
            W("remindopen", RemindOpen); W("remindsound", RemindSound); W("alertlost", AlertLost); W("trim", TrimRam); W("effects", Effects); W("evermuted", EverMuted); W("stale", Stale);
            W("look", Look); W("keys", Keys); W("tend", Tend); W("tendnag", TendNag); W("nagged", Nagged == DateTime.MinValue ? 0 : Nagged.ToFileTimeUtc()); W("lang", Lang); W("titles", Titles); W("memguard", MemGuard); W("gamesleep", GameSleep); W("gamealert", GameAlert);
            W("tileon", TileOn); W("autotile", AutoTile); W("autocheck", AutoCheck); if (NoAdd.Count > 0) W("noadd", string.Join(",", NoAdd)); W("volume", Volume); W("sound", Sound); W("palsound", PalSound); W("seen", Seen); W("joinwith", JoinWith); W("multi", Multi); W("fullclose", FullClose); W("palalert", PalAlert); W("palquiet", PalQuiet); W("capmode", CapMode); W("cap", Cap); W("capbefore", CapBefore); W("capwrote", CapWrote); W("launchdelay", LaunchDelay); W("theme", Theme); foreach (var kv in Accounts) W("account." + kv.Key, kv.Value);
            W("autosleep", AutoSleep); W("key", Key); W("ox", OverlayX); W("oy", OverlayY); W("flashes", TotalFlashes); W("afk", TotalAfk);
            if (Limited.Count > 0) W("limited", string.Join(";", Limited));
            for (int i = 0; i < Slots.Count; i++)
            {
                var s = Slots[i]; string k = "s" + i + ".";
                W(k + "name", s.Name); W(k + "auto", s.Auto); if (s.Account != "") W(k + "account", s.Account); W(k + "color", s.Color); W(k + "on", s.Enabled); W(k + "min", Duration.Wire(s.Interval));
                W(k + "mode", s.Mode); W(k + "mute", s.Mute); W(k + "remind", s.Remind); if (s.Fps != 0) W(k + "fps", s.Fps);
                if (s.RemindAt != DateTime.MinValue) W(k + "remindat", (long)(s.RemindAt - Epoch).TotalSeconds);
            }
            for (int i = 0; i < Profiles.Count; i++)
            {
                var p = Profiles[i]; string k = "p" + i + ".";
                W(k + "name", p.Name); W(k + "min", Duration.Wire(p.Interval)); W(k + "mode", p.Mode); W(k + "mute", p.Mute); W(k + "remind", p.Remind);
            }
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, b.ToString(), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak"); else File.Move(tmp, FilePath);
                Dirty = false;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
