// Kendiliginden calisanlarin listesi (servis, acilis kaydi, magaza uygulamasi, zamanlanmis gorev)
// ve bunlarin acik/kapali durumunu okuyup yazan bolum.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public enum Kind { Servis, Acilis, Magaza, Gorev, Ayar, Gizli, Eklenti } // Ayar: Hafiflet.cs, Gizli: Gizli.cs, Eklenti: Eklenti.cs

    public class Entry
    {
        public Kind Kind;
        public string Id, Name, Command = "", File = "", State, Publisher = "";
        public bool Microsoft, Missing, Running, TrustedHost, Signed, Host;
        public List<string> Commands = new List<string>(); // gorevin butun islemleri
        public Info Info;
        public List<string> Alarms = new List<string>(); // kaynagindan belli olan supheler
        public string Locked;                // doluysa buradan degistirilemez; nedeni
        public bool Rare;                    // gizli yer: Microsoft dosyasi olsa bile goster
        public int Power;                    // eklenti: izinlerin gucu, 1-3
        public string When = "";             // gorev: ne zaman calisir; eklenti: hangi tarayici
        public DateTime LastRun, NextRun;    // gorev: yoksa MinValue

        /// null: degistirilebilir; degilse neden degistirilemeyecegi
        public string Refuse()
        {
            if (Locked != null) return Locked;
            if (Info.Advice == Advice.Dokunma) return "Bu dokunulmaması gereken bir öğe: " + Info.Text;
            if (Microsoft && Kind == Kind.Servis) return "Microsoft servisleri buradan değiştirilemez.";
            if (Kind == Kind.Gorev && Id.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)) return "Windows'un kendi görevleri buradan değiştirilemez.";
            if (Kind == Kind.Servis && State == States.Sistem) return "Bu bir sistem sürücüsü; değiştirilemez.";
            return null;
        }
    }

    public static class States
    {
        public const string Acik = "acik", Kapali = "kapali", Otomatik = "otomatik", Gecikmeli = "gecikmeli", Elle = "elle", Sistem = "sistem", Yok = "yok";
        public static string Text(string s)
        {
            switch (s)
            {
                case Acik: return "Açık";
                case Kapali: return "Kapalı";
                case Otomatik: return "Otomatik";
                case Gecikmeli: return "Otomatik (gecikmeli)";
                case Elle: return "Elle (gerektiğinde)";
                case Sistem: return "Sistem";
                default: return "Artık yok";
            }
        }
    }

    public interface IStore
    {
        string Read(Kind kind, string id);              // oge yoksa States.Yok
        void Write(Kind kind, string id, string state); // olmazsa hata firlatir
    }

    public class WindowsStore : IStore
    {
        // Testler kullanicinin gercek kayitlarina dokunmasin diye degistirilebilir
        public static string BasePath = @"Software\Microsoft\Windows\CurrentVersion";
        const string StoreApps = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

        static RegistryKey Root(string hive) { return hive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine; }
        static string RunPath(string place) { return place == "Run32" ? BasePath.Replace(@"Software\", @"Software\WOW6432Node\") + @"\Run" : BasePath + @"\Run"; }
        static string Folder(string hive) { return Environment.GetFolderPath(hive == "HKCU" ? Environment.SpecialFolder.Startup : Environment.SpecialFolder.CommonStartup); }

        public string Read(Kind kind, string id)
        {
            string[] p = id.Split(new[] { '|' }, 3);
            switch (kind)
            {
                case Kind.Servis:
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + id))
                    {
                        if (k == null) return States.Yok;
                        switch (Number(k, "Start"))
                        {
                            case 2: return Number(k, "DelayedAutostart") == 1 ? States.Gecikmeli : States.Otomatik;
                            case 3: return States.Elle;
                            case 4: return States.Kapali;
                            default: return States.Sistem;
                        }
                    }
                case Kind.Acilis:
                    if (p[1] == "StartupFolder") { if (!File.Exists(Path.Combine(Folder(p[0]), p[2]))) return States.Yok; }
                    else using (RegistryKey k = Root(p[0]).OpenSubKey(RunPath(p[1]))) if (k == null || k.GetValue(p[2]) == null) return States.Yok;
                    using (RegistryKey k = Root(p[0]).OpenSubKey(BasePath + @"\Explorer\StartupApproved\" + p[1]))
                    {
                        byte[] b = k == null ? null : k.GetValue(p[2]) as byte[];
                        return b != null && b.Length > 0 && (b[0] & 1) == 1 ? States.Kapali : States.Acik;
                    }
                case Kind.Magaza:
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(StoreApps + "\\" + p[0] + "\\" + p[1]))
                    {
                        if (k == null || k.GetValue("State") == null) return States.Yok;
                        int s = Number(k, "State");
                        return s == 2 || s == 4 ? States.Acik : States.Kapali;
                    }
                case Kind.Ayar: return Tweaks.Read(Tweaks.Find(id), this);
                case Kind.Eklenti: return Extensions.Read(id);
                case Kind.Gizli: return States.Acik;
                default:
                    dynamic t = FindTask(id);
                    return t == null ? States.Yok : (bool)t.Enabled ? States.Acik : States.Kapali;
            }
        }

        public void Write(Kind kind, string id, string state)
        {
            string now = Read(kind, id);
            // Windows bazi gorevleri yonetici olmayana hic yokmus gibi gosterir
            if (now == States.Yok && kind == Kind.Gorev && !MainForm.IsAdmin) throw new UnauthorizedAccessException();
            if (now == States.Yok) throw new InvalidOperationException("Bu kayıt artık yok; program kaldırılmış olabilir.");
            string[] p = id.Split(new[] { '|' }, 3);
            switch (kind)
            {
                case Kind.Servis: WriteService(id, state); break;
                case Kind.Acilis:
                    // Gorev Yoneticisi'nin "Baslangic uygulamalari" ile ayni yer; asil kayit silinmez
                    using (RegistryKey k = Root(p[0]).CreateSubKey(BasePath + @"\Explorer\StartupApproved\" + p[1]))
                    {
                        byte[] b = new byte[12];
                        b[0] = 2;
                        if (state == States.Kapali) { b[0] = 3; BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(b, 4); }
                        k.SetValue(p[2], b, RegistryValueKind.Binary);
                    }
                    break;
                case Kind.Magaza:
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(StoreApps + "\\" + p[0] + "\\" + p[1], true))
                        k.SetValue("State", state == States.Kapali ? 1 : 2, RegistryValueKind.DWord);
                    break;
                case Kind.Ayar: Tweaks.Write(Tweaks.Find(id), state, this); break;
                case Kind.Eklenti: Extensions.Write(id, state); return; // tarayici kendi dosyasini sonra yeniler; ilke orada denetlendi
                case Kind.Gizli: throw new InvalidOperationException("Bu kayıt buradan değiştirilemez.");
                default:
                    dynamic t = FindTask(id);
                    t.Enabled = state != States.Kapali;
                    break;
            }
            if (Read(kind, id) != state) throw new InvalidOperationException("Windows değişikliği kabul etmedi.");
        }

        static int Number(RegistryKey k, string name) { object v = k.GetValue(name); return v is int ? (int)v : -1; }

        // ---- Servisler ----
        internal static void WriteService(string name, string state)
        {
            IntPtr manager = OpenSCManager(null, null, 1);
            if (manager == IntPtr.Zero) throw new Win32Exception();
            try
            {
                IntPtr s = OpenService(manager, name, 3); // ayari oku + degistir
                if (s == IntPtr.Zero) throw new Win32Exception();
                try
                {
                    uint type = state == States.Elle ? 3u : state == States.Kapali ? 4u : 2u;
                    if (!ChangeServiceConfig(s, 0xFFFFFFFF, type, 0xFFFFFFFF, null, null, IntPtr.Zero, null, null, null, null)) throw new Win32Exception();
                    if (type == 2)
                    {
                        int delayed = state == States.Gecikmeli ? 1 : 0;
                        if (!ChangeServiceConfig2(s, 3, ref delayed)) throw new Win32Exception();
                    }
                }
                finally { CloseServiceHandle(s); }
            }
            finally { CloseServiceHandle(manager); }
        }

        public static void StopService(string name)
        {
            using (ServiceController c = new ServiceController(name))
            {
                // ServiceController.Stop bagli servisleri de durdurur; baskasini bozmamak icin izin verme
                foreach (ServiceController d in c.DependentServices)
                    using (d) if (d.Status != ServiceControllerStatus.Stopped) throw new InvalidOperationException("Buna bağlı başka bir servis çalışıyor: " + d.DisplayName);
                if (c.Status == ServiceControllerStatus.Stopped) return;
                c.Stop();
                c.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
            }
        }

        public static void StartService(string name)
        {
            using (ServiceController c = new ServiceController(name))
            {
                if (c.Status == ServiceControllerStatus.Running) return;
                c.Start();
                c.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
            }
        }

        public static bool ServiceRunning(string name) { using (ServiceController c = new ServiceController(name)) return c.Status != ServiceControllerStatus.Stopped; }

        public static void RestartService(string name)
        {
            StopService(name);
            StartService(name);
        }

        // ---- Zamanlanmis gorevler ----
        public static void RunTask(string path, bool start)
        {
            dynamic t = FindTask(path);
            if (t == null && !MainForm.IsAdmin) throw new UnauthorizedAccessException();
            if (t == null) throw new InvalidOperationException("Bu görev artık yok.");
            if (start) t.Run(null); else t.Stop(0);
        }

        public static bool TaskRunning(string path) { dynamic t = FindTask(path); return t != null && (int)t.State == 4; }
        internal static dynamic Scheduler()
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            s.Connect();
            return s;
        }

        internal static dynamic FindTask(string path)
        {
            int i = path.LastIndexOf('\\');
            try { return Scheduler().GetFolder(i == 0 ? "\\" : path.Substring(0, i)).GetTask(path.Substring(i + 1)); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        // ---- Listeleme (yavas: imza denetler; arka planda cagirin) ----
        public List<Entry> List()
        {
            List<Entry> all = new List<Entry>(), raw = new List<Entry>();
            foreach (ServiceController c in ServiceController.GetServices())
                using (c)
                {
                    Entry e = new Entry { Kind = Kind.Servis, Id = c.ServiceName, Name = c.DisplayName };
                    try { e.Running = c.Status != ServiceControllerStatus.Stopped; }
                    catch (InvalidOperationException) { continue; } // liste alinirken kaldirilmis
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + c.ServiceName))
                    {
                        if (k == null) continue;
                        e.Command = k.GetValue("ImagePath") as string ?? "";
                        e.File = CommandLine.FileOf(e.Command);
                        if (Path.GetFileName(e.File).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            bool denied;
                            string dll = ServiceDll(k, out denied);
                            int cut = e.Id.LastIndexOf('_');
                            if (dll == null && cut > 0 && (Number(k, "Type") & 0x80) != 0)
                                // Kullaniciya ozel kopya (Ad_42394): asil bilgiler "Ad" servisindedir
                                using (RegistryKey template = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + e.Id.Substring(0, cut)))
                                    if (template != null) dll = ServiceDll(template, out denied);
                            e.File = dll ?? e.File;
                            // Windows bu ayrintiyi yalnizca kendi korumali servislerinde gizler
                            e.TrustedHost = dll == null && denied;
                        }
                        else if (e.Id.Equals("msiserver", StringComparison.OrdinalIgnoreCase) || e.Id.Equals("COMSysApp", StringComparison.OrdinalIgnoreCase))
                            e.TrustedHost = true; // Windows Installer ve COM+
                    }
                    raw.Add(e);
                }
            foreach (string hive in new[] { "HKCU", "HKLM" })
            {
                foreach (string place in new[] { "Run", "Run32" })
                {
                    if (hive == "HKCU" && place == "Run32") continue;
                    using (RegistryKey k = Root(hive).OpenSubKey(RunPath(place)))
                    {
                        if (k == null) continue;
                        foreach (string n in k.GetValueNames())
                        {
                            string command = k.GetValue(n) as string;
                            if (n == "" || string.IsNullOrEmpty(command)) continue;
                            raw.Add(new Entry { Kind = Kind.Acilis, Id = hive + "|" + place + "|" + n, Name = n, Command = command, File = CommandLine.FileOf(command) });
                        }
                    }
                }
                if (Directory.Exists(Folder(hive)))
                    foreach (string f in Directory.GetFiles(Folder(hive)))
                    {
                        string n = Path.GetFileName(f);
                        if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        string options = "", target = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget(f, out options) : f;
                        string command = options == "" ? target : "\"" + target + "\" " + options;
                        raw.Add(new Entry { Kind = Kind.Acilis, Id = hive + "|StartupFolder|" + n, Name = Path.GetFileNameWithoutExtension(n), Command = command, File = CommandLine.FileOf("\"" + target + "\" " + options) });
                    }
            }
            // En uzun is imza denetimi: gorevler okunurken arkada baslar
            List<Thread> work = Signature.Warm(Files(raw));
            int before = raw.Count;
            ListTasks(raw, Scheduler().GetFolder("\\"));
            raw.AddRange(Hidden.List());
            work.AddRange(Signature.Warm(Files(raw.GetRange(before, raw.Count - before))));
            foreach (Thread t in work) t.Join();
            foreach (Entry e in raw) Finish(all, e);
            ListStoreApps(all);
            all.AddRange(Extensions.List());
            return all;
        }

        static List<string> Files(List<Entry> l) { return l.FindAll(e => e.File != "").ConvertAll(e => e.File); }

        void Finish(List<Entry> all, Entry e)
        {
            e.State = e.State ?? Read(e.Kind, e.Id);
            if (e.State == States.Yok) return;
            FileFacts f = e.File == "" ? new FileFacts { Publisher = "Bilinmiyor" } : Signature.Get(e.File);
            e.Publisher = f.Publisher;
            e.Signed = f.Signed;
            e.Missing = e.File != "" && Path.IsPathRooted(e.File) && !f.Exists;
            // cmd, powershell gibi aracilar Microsoft'undur ama calistirdiklari sey olmayabilir
            bool host = e.Host = CommandLine.IsHost(e.File);
            // "ut" gibi kisaltmalar yerine programin gercek adi
            if (e.Kind == Kind.Acilis && !host && f.Description != "" && f.Description != "Update" && !f.Description.Equals(e.Name, StringComparison.OrdinalIgnoreCase)) e.Name = f.Description + " (" + e.Name + ")";
            e.Microsoft = f.Microsoft && (!host || e.TrustedHost || e.Kind == Kind.Gorev && e.Id.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase));
            if (f.Microsoft && !e.Microsoft) e.Publisher = "Komut dosyası";
            if (e.Rare) e.Microsoft = false;
            Complete(all, e);
        }

        static void Complete(List<Entry> all, Entry e)
        {
            e.Info = Knowledge.Find(e.Name + " " + e.Id, e.File, e.Command);
            if (e.Missing && e.Info.Advice != Advice.Dokunma)
                e.Info = new Info { Advice = Advice.Kapatilabilir, Text = "Çalıştıracağı dosya artık yok; kaldırılmış bir programdan kalmış görünüyor. Kapatman bir şeyi bozmaz." };
            all.Add(e);
        }

        static string ServiceDll(RegistryKey service, out bool denied)
        {
            string dll = null;
            denied = false;
            try { using (RegistryKey p = service.OpenSubKey("Parameters")) if (p != null) dll = p.GetValue("ServiceDll") as string; }
            catch (System.Security.SecurityException) { denied = true; } // korumali servis; yonetici olmadan okunamaz
            if (string.IsNullOrEmpty(dll)) dll = service.GetValue("ServiceDll") as string;
            return string.IsNullOrEmpty(dll) ? null : Environment.ExpandEnvironmentVariables(dll);
        }

        static string ShortcutTarget(string lnk, out string options)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(lnk);
            string t = link.TargetPath;
            options = ((string)link.Arguments ?? "").Trim();
            return string.IsNullOrEmpty(t) ? lnk : t;
        }

        void ListStoreApps(List<Entry> all)
        {
            using (RegistryKey apps = Registry.CurrentUser.OpenSubKey(StoreApps))
            {
                if (apps == null) return;
                foreach (string family in apps.GetSubKeyNames())
                    using (RegistryKey app = apps.OpenSubKey(family))
                        foreach (string task in app.GetSubKeyNames())
                        {
                            string id = family + "|" + task, state = Read(Kind.Magaza, id);
                            if (state == States.Yok) continue;
                            string name = family.Split('_')[0];
                            name = name.Substring(name.LastIndexOf('.') + 1);
                            Guid code;
                            if (!Guid.TryParse(task, out code)) name += " (" + task + ")";
                            bool ms = Signature.IsMicrosoftPackage(family);
                            Complete(all, new Entry { Kind = Kind.Magaza, Id = id, Name = name, Command = task, State = state, Microsoft = ms, Publisher = ms ? "Microsoft" : "Mağaza uygulaması" });
                        }
            }
        }

        void ListTasks(List<Entry> all, dynamic folder)
        {
            foreach (dynamic t in folder.GetTasks(1))
            {
                try
                {
                    string path = t.Path, main = null;
                    List<string> commands = new List<string>();
                    foreach (dynamic a in t.Definition.Actions)
                    {
                        string command;
                        if ((int)a.Type == 0)
                        {
                            string exe = (string)a.Path ?? "", args = (string)a.Arguments ?? "";
                            command = ((exe.StartsWith("\"") ? exe : "\"" + exe + "\"") + " " + args).Trim();
                        }
                        else if ((int)a.Type == 5)
                        {
                            // Program yerine Windows bileseni (COM) calistiran gorev: asil dosyasi kayit defterindedir
                            command = ComFile((string)a.ClassId);
                            if (command == "" && path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)) continue;
                            if (command == "") command = "COM " + (string)a.ClassId;
                        }
                        else continue; // eski e-posta ve ileti islemleri artik calismaz
                        commands.Add(command);
                        // Birden cok islem varsa Microsoft olmayan one cikar: masum bir ilk islemin arkasina saklanamasin
                        string file = CommandLine.FileOf(command);
                        if (main == null || Trusted(CommandLine.FileOf(main)) && !Trusted(file)) main = command;
                    }
                    if (main != null)
                        all.Add(new Entry { Kind = Kind.Gorev, Id = path, State = (bool)t.Enabled ? States.Acik : States.Kapali, Name = t.Name, Command = commands.Count == 1 ? main : string.Join("  +  ", commands.ToArray()), Commands = commands,
                            File = main.StartsWith("COM ") ? "" : CommandLine.FileOf(main), Running = (int)t.State == 4, When = Triggers(t), LastRun = RunTime(t.LastRunTime), NextRun = RunTime(t.NextRunTime) });
                }
                catch (UnauthorizedAccessException) { }
                catch (COMException) { }        // bozuk gorev tanimi
                catch (FileNotFoundException) { } // liste alinirken silinmis
            }
            foreach (dynamic f in folder.GetFolders(0)) ListTasks(all, f);
        }

        static bool Trusted(string file) { return file != "" && !CommandLine.IsHost(file) && Signature.Get(file).Microsoft; }

        static string ComFile(string id)
        {
            foreach (string place in new[] { "InprocServer32", "LocalServer32" })
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + id + "\\" + place))
                {
                    string s = k == null ? null : k.GetValue("") as string;
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            return "";
        }

        /// Hic calismamis gorevde Windows 1899 ya da 1999 yilini verir
        static DateTime RunTime(DateTime d) { return d.Year < 2000 ? DateTime.MinValue : d; }

        static string Triggers(dynamic task)
        {
            List<string> all = new List<string>();
            foreach (dynamic t in task.Definition.Triggers)
            {
                if (!(bool)t.Enabled) continue;
                string s = TriggerText((int)t.Type);
                if (!string.IsNullOrEmpty((string)t.Repetition.Interval)) s += " (tekrarlı)";
                if (!all.Contains(s)) all.Add(s);
            }
            return all.Count == 0 ? "Yalnızca çağrılınca" : string.Join(", ", all.ToArray());
        }

        public static string TriggerText(int type)
        {
            switch (type)
            {
                case 0: return "Bir olay olunca";
                case 1: return "Belirli bir tarihte";
                case 2: return "Her gün";
                case 3: return "Her hafta";
                case 4: case 5: return "Her ay";
                case 6: return "Bilgisayar boştayken";
                case 7: return "Kurulunca";
                case 8: return "Bilgisayar açılınca";
                case 9: return "Oturum açılınca";
                case 11: return "Ekran kilidi açılınca ya da kapanınca";
                default: return "Özel koşulda";
            }
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManager(string machine, string db, uint access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenService(IntPtr manager, string name, uint access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ChangeServiceConfig(IntPtr s, uint type, uint start, uint error, string path, string group, IntPtr tag, string depends, string user, string password, string display);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ChangeServiceConfig2(IntPtr s, uint level, ref int info);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
    }

    public static class CommandLine
    {
        static readonly string[] Hosts = { "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "mshta.exe", "rundll32.exe", "regsvr32.exe", "msiexec.exe", "svchost.exe", "dllhost.exe", "conhost.exe", "explorer.exe", "dotnet.exe", "schtasks.exe",
            "msbuild.exe", "installutil.exe", "regasm.exe", "regsvcs.exe", "forfiles.exe", "pcalua.exe", "certutil.exe", "bitsadmin.exe", "curl.exe", "wmic.exe", "bash.exe", "wsl.exe" };
        public static bool IsHost(string file) { return Array.IndexOf(Hosts, SafeName(file).ToLowerInvariant()) >= 0; }
        static string SafeName(string file) { int i = file.LastIndexOf('\\'); return file.Substring(i + 1); }

        /// Komut satirindan calisan dosyayi bulur; rundll32 ise asil dll'i
        public static string FileOf(string command)
        {
            string rest;
            string file = First(command, out rest);
            while (rest.StartsWith("/") && rest.IndexOf(' ') > 0) rest = rest.Substring(rest.IndexOf(' ') + 1).Trim(); // rundll32 /d x.dll
            if (SafeName(file).Equals("rundll32.exe", StringComparison.OrdinalIgnoreCase) && rest != "")
            {
                string dll = rest.StartsWith("\"") ? rest.Substring(1).Split('"')[0] : rest.Split(',')[0];
                return Normalize(dll.Trim());
            }
            return file;
        }

        static string First(string command, out string rest)
        {
            command = Environment.ExpandEnvironmentVariables(command).Trim();
            rest = "";
            if (command == "") return "";
            if (command[0] == '"')
            {
                int end = command.IndexOf('"', 1);
                if (end < 0) end = command.Length;
                else rest = command.Substring(end + 1).Trim();
                return Normalize(command.Substring(1, end - 1));
            }
            // Tirnaksiz yolda bosluk olabilir: var olan ilk dosyayi al
            for (int i = command.IndexOf(' '); i > 0; i = command.IndexOf(' ', i + 1))
            {
                string p = Normalize(command.Substring(0, i));
                if (File.Exists(p)) { rest = command.Substring(i + 1).Trim(); return p; }
            }
            string whole = Normalize(command);
            if (File.Exists(whole)) return whole;
            int exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe < 0) return whole;
            rest = command.Substring(exe + 4).Trim();
            return Normalize(command.Substring(0, exe + 4));
        }

        static string Normalize(string p)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            p = p.Trim().Replace('/', '\\');
            if (p.StartsWith(@"\??\")) p = p.Substring(4);
            if (p.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) p = windows + p.Substring(11);
            else if (p.StartsWith(@"system32\", StringComparison.OrdinalIgnoreCase)) p = windows + "\\" + p;
            if (p != "" && p.IndexOf('\\') < 0)
                foreach (string dir in new[] { windows + @"\System32\", windows + "\\" })
                {
                    if (File.Exists(dir + p)) return dir + p;
                    if (File.Exists(dir + p + ".exe")) return dir + p + ".exe";
                }
            try { return Path.IsPathRooted(p) ? Path.GetFullPath(p) : p; }
            catch (Exception e) { if (e is ArgumentException || e is NotSupportedException || e is PathTooLongException) return ""; throw; }
        }
    }
}
