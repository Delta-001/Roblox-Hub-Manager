using System;
using System.IO;
using Microsoft.Win32;

namespace RobloxHub
{
    // Lancement au démarrage de Windows, pour l'utilisateur courant seulement. Le registre fait foi, pas nos réglages.
    static class Startup
    {
        const string Value = "Roblox Hub Manager";
        static readonly bool test = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HUB_DATA"));
        static readonly string root = test ? @"Software\RobloxHubManager.test\" : @"Software\Microsoft\Windows\CurrentVersion\";
        // Là où le Gestionnaire des tâches note qu'un programme a été désactivé (premier octet impair).
        const string Approved = @"Explorer\StartupApproved\Run";

        public static bool On { get; private set; }

        static string Command { get { return "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --tray"; } }

        public static void Init()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(root + "Run"))
                using (var a = Registry.CurrentUser.OpenSubKey(root + Approved))
                {
                    string v = k == null ? null : k.GetValue(Value) as string; var b = a == null ? null : a.GetValue(Value) as byte[];
                    On = v != null && (b == null || b.Length == 0 || b[0] % 2 == 0);
                    // L'exe a été déplacé : on suit la copie qui tourne.
                    string[] q = (v ?? "").Split('"');
                    if (On && (q.Length < 2 || !File.Exists(q[1]))) Set(true);
                }
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        public static bool Set(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(root + "Run")) { if (on) k.SetValue(Value, Command); else k.DeleteValue(Value, false); }
                using (var a = Registry.CurrentUser.OpenSubKey(root + Approved, true)) if (a != null) a.DeleteValue(Value, false);
                On = on; return true;
            }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }
    }
}
