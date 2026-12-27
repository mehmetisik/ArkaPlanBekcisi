// "Programlar" > "Kurulu programlar" (2.11): kayit defterindeki kaldirma listesi. Yalnizca okur; kaldirma, programin kendi kaldiricisi ile ve sorulduktan sonra yapilir.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class Installed
    {
        public string Key = "", Name = "", Publisher = "", Version = "", Folder = "", Uninstall = "", Icon = "";
        public long Size;            // bayt; bilinmiyorsa 0
        public DateTime Date;        // bilinmiyorsa MinValue
        public bool ForUser, Is32;

        public bool Recent { get { return Date != DateTime.MinValue && (DateTime.Now - Date).TotalDays <= 30; } }
    }

    public static class InstalledList
    {
        /// Testler sahte liste verir
        public static Func<List<Installed>> Fake;

        public static List<Installed> Read()
        {
            if (Fake != null) return Fake();
            Dictionary<string, Installed> all = new Dictionary<string, Installed>(StringComparer.OrdinalIgnoreCase);
            const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            ReadKey(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64), path, false, false, all);
            ReadKey(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32), path, false, true, all);
            ReadKey(RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64), path, true, false, all);
            return all.Values.ToList();
        }

        static void ReadKey(RegistryKey root, string path, bool user, bool is32, Dictionary<string, Installed> all)
        {
            using (root)
            using (RegistryKey k = root.OpenSubKey(path))
            {
                if (k == null) return;
                foreach (string name in k.GetSubKeyNames())
                {
                    try
                    {
                        using (RegistryKey s = k.OpenSubKey(name))
                        {
                            if (s == null) continue;
                            Installed i = From(s, name);
                            if (i == null) continue;
                            i.ForUser = user; i.Is32 = is32;
                            string id = i.Name + "|" + i.Version;
                            if (!all.ContainsKey(id)) all[id] = i;
                        }
                    }
                    catch (System.Security.SecurityException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (IOException) { }
                }
            }
        }

        static string S(RegistryKey k, string name) { object v = k.GetValue(name); return v == null ? "" : Convert.ToString(v).Trim(); }

        /// Gorunmeyen kayitlar (Windows guncellemeleri, alt parcalar) atlanir
        static Installed From(RegistryKey s, string key)
        {
            string name = S(s, "DisplayName");
            if (name == "" || S(s, "SystemComponent") == "1" || S(s, "ParentKeyName") != "" || S(s, "ReleaseType") == "Update" || S(s, "ReleaseType") == "Hotfix" || S(s, "ReleaseType") == "Security Update") return null;
            string un = S(s, "UninstallString");
            if (un == "" && S(s, "NoRemove") != "1") return null; // kaldirilamayan artik kayit
            Installed i = new Installed { Key = key, Name = name, Publisher = S(s, "Publisher"), Version = S(s, "DisplayVersion"), Folder = S(s, "InstallLocation").Trim('"'), Uninstall = un, Icon = S(s, "DisplayIcon") };
            long kb;
            if (long.TryParse(S(s, "EstimatedSize"), out kb) && kb > 0) i.Size = kb * 1024;
            i.Date = ParseDate(S(s, "InstallDate"));
            if (i.Date == DateTime.MinValue && i.Folder != "")
                try { if (Directory.Exists(i.Folder)) i.Date = Directory.GetCreationTime(i.Folder); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
            return i;
        }

        public static DateTime ParseDate(string s)
        {
            DateTime d;
            if (s.Length == 8 && DateTime.TryParseExact(s, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            return DateTime.MinValue;
        }

        /// Kaldirma komutunu dosya ve parametre olarak ayirir. MSI'da /I (onar) yerine /X (kaldir).
        public static string[] Split(string command)
        {
            string c = command.Trim();
            if (c == "") return null;
            if (c.StartsWith("\""))
            {
                int end = c.IndexOf('"', 1);
                if (end < 0) return new[] { c.Trim('"'), "" };
                return new[] { c.Substring(1, end - 1), c.Substring(end + 1).Trim() };
            }
            if (c.StartsWith("msiexec", StringComparison.OrdinalIgnoreCase))
            {
                int sp = c.IndexOf(' ');
                string args = sp < 0 ? "" : c.Substring(sp + 1).Trim();
                if (args.StartsWith("/I", StringComparison.OrdinalIgnoreCase)) args = "/X" + args.Substring(2);
                return new[] { "msiexec.exe", args };
            }
            int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe > 0) return new[] { c.Substring(0, exe + 4), c.Substring(exe + 4).Trim() };
            int space = c.IndexOf(' ');
            return space < 0 ? new[] { c, "" } : new[] { c.Substring(0, space), c.Substring(space + 1).Trim() };
        }
    }

    public partial class MainForm
    {
        readonly Grid installed = new Grid(4, true, "Program", 280, "Yayıncı", 190, "Sürüm", 120, "Boyut", -85, "Kurulum", 95);
        List<Installed> installedList;
        Button instRefresh, instRemove, instFolder;
        bool instBusy;
        /// Testler: kaldirici gercekten acilmasin (dosya, parametre)
        public static Action<string, string> Launch;

        void SetupInstalled()
        {
            installed.Sections = new[] { new Section("Son 30 günde kurulanlar", Tone.Warn), new Section("Diğer kurulu programlar", Tone.Idle) };
            installed.Loose = true;
            installed.Empty = "Sayfa açılınca liste okunur…";
            instRefresh = Tool("Yenile", LoadInstalled);
            instRemove = Tool("Kaldır…", () => RemoveInstalled(installed.Selected as Installed));
            instFolder = Tool("Klasörünü aç", () => { Installed i = installed.Selected as Installed; if (i != null) OpenFolder(i.Folder); });
            AddTab(TabInstalled, "Kurulu programlar", installed, instRefresh, instRemove, instFolder);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabInstalled && installedList == null && !instBusy) LoadInstalled(); };
        }

        public bool InstalledLoaded { get { return installedList != null && !instBusy; } }

        void LoadInstalled()
        {
            if (instBusy) return;
            instBusy = true;
            instRefresh.Enabled = false;
            List<Installed> got = null;
            Background(() => { got = InstalledList.Read(); }, () =>
            {
                instBusy = false;
                instRefresh.Enabled = true;
                installedList = got ?? new List<Installed>();
                installed.Empty = "Kurulu program bulunamadı.";
                ShowInstalled();
            });
        }

        void ShowInstalled()
        {
            if (installedList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Installed i in installedList)
            {
                ListViewItem r = Grid.Row("k|" + i.Name + "|" + i.Version, i, i.Name, i.Publisher, i.Version, Cell(i.Size, i.Size > 0 ? Amount(i.Size) : "–"),
                    Cell(i.Date == DateTime.MinValue ? 0 : i.Date.Ticks, i.Date == DateTime.MinValue ? "–" : i.Date.ToString("dd.MM.yyyy")));
                rows.Add(Grid.In(i.Recent ? 0 : 1, r));
            }
            installed.Show(rows);
            Describe();
        }

        void OpenFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { Say("Bu programın klasörü bilinmiyor."); return; }
            Try(() => { using (Process.Start("explorer.exe", "\"" + folder + "\"")) { } });
        }

        void RemoveInstalled(Installed i)
        {
            if (i == null) return;
            string[] run = InstalledList.Split(i.Uninstall);
            if (run == null) { Say(i.Name + " buradan kaldırılamıyor: kaldırıcısı kayıtlı değil. Ayarlar > Uygulamalar'dan dene."); return; }
            if (!Ask(i.Name + " kaldırılsın mı?\n\nProgramın kendi kaldırıcısı açılır; adımları oradan sen onaylarsın. Bu işlem geri alınamaz, ayarları ve kayıtları da silinebilir.")) return;
            if (Launch != null) { Launch(run[0], run[1]); return; }
            try { using (Process.Start(new ProcessStartInfo(run[0], run[1]) { UseShellExecute = true })) { } installedResult = i.Name + " için kaldırıcı açıldı. Bitince \"Yenile\"ye bas."; Note("Program kaldırıcısı açıldı › " + i.Name, "Programın kendi kaldırıcısı; geri getirmek için programı yeniden kurmak gerekir."); Describe(); }
            catch (Win32Exception e) { if (e.NativeErrorCode != 1223) Say("Kaldırıcı açılamadı:\n" + e.Message + "\n\nAyarlar > Uygulamalar'dan dene."); }
        }

        string installedResult = "";

        string InstalledText()
        {
            Installed i = installed.Selected as Installed;
            instRemove.Enabled = i != null && i.Uninstall != "";
            instFolder.Enabled = i != null && i.Folder != "";
            string head = installedResult == "" ? "" : installedResult + "\n";
            if (i != null)
                return head + i.Name + (i.Version == "" ? "" : " " + i.Version) + (i.Publisher == "" ? "" : " – " + i.Publisher) + (i.Date == DateTime.MinValue ? "" : ", " + i.Date.ToString("dd.MM.yyyy") + " tarihinde kuruldu") + (i.Size > 0 ? ", " + Amount(i.Size) + " yer kaplıyor" : "") + "." +
                    (i.ForUser ? " Yalnızca senin kullanıcın için kurulmuş." : "") + (i.Folder == "" ? "" : "\nKlasör: " + i.Folder) + "\nTanımadığın ya da kullanmadığın programı \"Kaldır…\" ile programın kendi kaldırıcısından silebilirsin.";
            if (instBusy || installedList == null) return "Liste okunuyor…";
            long total = installedList.Sum(x => x.Size);
            int recent = installedList.Count(x => x.Recent);
            return head + installedList.Count + " kurulu program" + (total > 0 ? ", bilinen toplam boyut " + Amount(total) : "") + (recent > 0 ? "; " + recent + " tanesi son 30 günde kurulmuş" : "") + ".\nTanımadığın bir program kendiliğinden gelmiş olabilir; yayıncısına ve kurulum tarihine bak. Microsoft Store uygulamaları burada görünmez (Ayarlar > Uygulamalar).";
        }
    }
}
