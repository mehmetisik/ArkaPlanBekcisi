// Gorev Yoneticisi'nde gorunmeyen baslama yerleri. Yalnizca okunur; burada bir sey degistirilmez.
using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public static class Hidden
    {
        const string Win = @"SOFTWARE\Microsoft\Windows\CurrentVersion\", Nt = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\";
        const string Rare = "Zararlı yazılımların sevdiği gizli bir başlama yeri; normal programlar burayı pek kullanmaz";

        static RegistryKey Open(string hive, string path)
        {
            try { return (hive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine).OpenSubKey(path); }
            catch (SecurityException) { return null; }
        }

        static string Value(string hive, string path, string name) { using (RegistryKey k = Open(hive, path)) return k == null ? "" : (Convert.ToString(k.GetValue(name)) ?? "").Trim(); }

        static Entry Make(string id, string name, string command, bool rare)
        {
            Entry e = new Entry { Kind = Kind.Gizli, Id = id, Name = name, Command = command, State = States.Acik, File = CommandLine.FileOf(command), Rare = rare };
            if (rare) e.Alarms.Add(Rare);
            e.Locked = "Bu kayıt buradan kapatılamaz. Tanımıyorsan Windows Güvenliği ile tam tarama yap.";
            return e;
        }

        public static List<Entry> List()
        {
            List<Entry> all = new List<Entry>();
            foreach (string hive in new[] { "HKCU", "HKLM" })
            {
                Values(all, hive, Win + "RunOnce", "Bir kez çalışacak", false);
                Values(all, hive, Win + @"Policies\Explorer\Run", "İlkeyle başlayan", true);
            }
            Values(all, "HKLM", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce", "Bir kez çalışacak", false);

            // Windows'un oturum acarken calistirdiklari: asil degerinden baskaysa goster
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string shell = Value("HKLM", Nt + "Winlogon", "Shell"), init = Value("HKLM", Nt + "Winlogon", "Userinit").TrimEnd(',', ' ');
            if (!Normal(shell, "explorer.exe", windows + @"\explorer.exe")) Add(all, "Winlogon|Shell", "Masaüstü yerine çalışan", shell);
            if (!Normal(init, "userinit.exe", windows + @"\system32\userinit.exe")) Add(all, "Winlogon|Userinit", "Oturum açılırken çalışan", init);
            Add(all, "Winlogon|Taskman", "Görev Yöneticisi yerine çalışan", Value("HKLM", Nt + "Winlogon", "Taskman"));
            string mine = Value("HKCU", Nt + "Winlogon", "Shell");
            if (!Normal(mine, "explorer.exe", windows + @"\explorer.exe")) Add(all, "Winlogon|KullaniciShell", "Masaüstü yerine çalışan", mine);
            Add(all, "Windows|AppInit", "Her programa eklenen dosya", Value("HKLM", Nt + "Windows", "AppInit_DLLs"));
            Add(all, "Windows|Load", "Oturum açılırken çalışan (Load)", Value("HKCU", Nt + "Windows", "Load"));
            Add(all, "Windows|Run", "Oturum açılırken çalışan (Run)", Value("HKCU", Nt + "Windows", "Run"));
            Add(all, "Ortam|Logon", "Oturum açma komutu", Value("HKCU", "Environment", "UserInitMprLogonScript"));

            // Bir program acilinca onun yerine ya da ardindan baskasini calistiran ayarlar
            Children(Nt + "Image File Execution Options", (n, k) => Add(all, "IFEO|" + n, n + " yerine çalışan", k.GetValue("Debugger") as string));
            Children(Nt + "SilentProcessExit", (n, k) => Add(all, "Cikis|" + n, n + " kapanınca çalışan", k.GetValue("MonitorProcess") as string));
            Children(@"SOFTWARE\Microsoft\Active Setup\Installed Components", (n, k) =>
            {
                string c = k.GetValue("StubPath") as string, title = k.GetValue("") as string;
                // "U" gibi yol olmayan degerler bir sey calistirmaz
                if (!string.IsNullOrEmpty(c) && c.IndexOf('.') > 0) all.Add(Make("Kurulum|" + n, "İlk oturumda çalışan: " + (string.IsNullOrEmpty(title) ? n : title), c, false));
            });

            Wmi(all, "CommandLineEventConsumer", "CommandLineTemplate", "ExecutablePath");
            Wmi(all, "ActiveScriptEventConsumer", "ScriptText", "ScriptFileName");

            string rdp = RemoteDesktop();
            if (rdp != null)
            {
                Entry e = Make("Uzaktan|RDP", "Uzak Masaüstü", rdp, false);
                e.File = "";
                e.Rare = true;
                e.Alarms.Add("Şifreni bilen biri bu bilgisayara uzaktan bağlanabilir");
                e.Locked = "Bunu \"Uzaktan erişim\" sekmesinden kapatabilirsin.";
                all.Add(e);
            }
            return all;
        }

        /// Kapaliysa null
        public static string RemoteDesktop()
        {
            string policy = Value("HKLM", @"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services", "fDenyTSConnections");
            if (policy != "") return policy == "0" ? "Uzak Masaüstü ilkeyle açılmış" : null;
            return Value("HKLM", @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections") == "0" ? "Uzak Masaüstü açık" : null;
        }

        static bool Normal(string value, params string[] usual) { return value == "" || Array.Exists(usual, u => value.Equals(u, StringComparison.OrdinalIgnoreCase)); }

        static void Add(List<Entry> all, string id, string name, string command) { if (!string.IsNullOrEmpty(command)) all.Add(Make(id, name, command, true)); }

        static void Values(List<Entry> all, string hive, string path, string what, bool rare)
        {
            using (RegistryKey k = Open(hive, path))
                if (k != null)
                    foreach (string n in k.GetValueNames())
                    {
                        string c = k.GetValue(n) as string;
                        if (!string.IsNullOrEmpty(c)) all.Add(Make(hive + "|" + path + "|" + n, what + ": " + n.TrimStart('!', '*'), c, rare));
                    }
        }

        static void Children(string path, Action<string, RegistryKey> use)
        {
            using (RegistryKey k = Open("HKLM", path))
                if (k != null)
                    foreach (string n in k.GetSubKeyNames())
                        using (RegistryKey c = Open("HKLM", path + "\\" + n)) if (c != null) use(n, c); // bazilari yalnizca yoneticiye acik
        }

        static void Wmi(List<Entry> all, string type, params string[] fields)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(new ManagementScope(@"root\subscription"), new ObjectQuery("SELECT * FROM " + type), new EnumerationOptions { Timeout = TimeSpan.FromSeconds(10), ReturnImmediately = true }))
                using (ManagementObjectCollection found = s.Get())
                    foreach (ManagementBaseObject o in found)
                        using (o)
                        {
                            string c = "";
                            foreach (string f in fields) if (c == "") c = (o[f] as string ?? "").Trim();
                            all.Add(Make("WMI|" + o["Name"], "WMI kaydı: " + o["Name"], c == "" ? type : c.Length > 500 ? c.Substring(0, 500) : c, true));
                        }
            }
            catch (ManagementException) { }        // WMI kapali ya da izin yok
            catch (UnauthorizedAccessException) { }
            catch (COMException) { }
        }
    }
}
