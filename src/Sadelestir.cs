// Araçlar > Temizlik (2.14): sag tik menusunu sadelestirme, bozuk kisayollar, kaldirilan programlardan kalan klasorler.
// Sag tik: Windows'un "engellenen kabuk eklentileri" listesine (HKCU) yazilir; asil hal araclar.txt'de saklanir, aynen geri gelir.
// Kisayol ve klasorler silinmez, sorulduktan sonra Geri Donusum Kutusu'na tasinir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class MenuHandler
    {
        public string Clsid = "", Name = "", File = "", Where = "", Publisher = "", Description = "";
        /// Listede gorunen ad: dosyanin aciklamasi ("EPP" gibi kisa adlar anlasilmiyor)
        public string Shown { get { return Description == "" || Description.Equals(Name, StringComparison.OrdinalIgnoreCase) ? Name : Description + " [" + Name + "]"; } }
        public bool Blocked, Locked, Missing;
    }

    public static class ContextMenus
    {
        /// Testler gercek ayara dokunmasin diye degistirilebilir (HKCU altinda)
        public static string BlockedKey = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
        public static Func<List<MenuHandler>> Fake;
        const string Prefix = "sagtik|";

        static readonly string[][] Places =
        {
            new[] { "*", "dosyalar" }, new[] { "AllFilesystemObjects", "dosya ve klasörler" }, new[] { "Directory", "klasörler" }, new[] { "Folder", "klasörler" },
            new[] { @"Directory\Background", "klasör boşluğu" }, new[] { "Drive", "diskler" }, new[] { "DesktopBackground", "masaüstü" }
        };

        public static List<MenuHandler> List()
        {
            if (Fake != null) return Fake();
            Dictionary<string, MenuHandler> by = new Dictionary<string, MenuHandler>(StringComparer.OrdinalIgnoreCase);
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
            foreach (string[] place in Places)
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(place[0] + @"\shellex\ContextMenuHandlers"))
                {
                    if (k == null) continue;
                    foreach (string n in k.GetSubKeyNames())
                    {
                        string value;
                        using (RegistryKey s = k.OpenSubKey(n)) value = s == null ? "" : Convert.ToString(s.GetValue("")) ?? "";
                        string clsid = Clsid(value) ?? Clsid(n);
                        if (clsid == null) continue;
                        MenuHandler h;
                        if (by.TryGetValue(clsid, out h)) { if (!h.Where.Contains(place[1])) h.Where += ", " + place[1]; continue; }
                        h = new MenuHandler { Clsid = clsid, Where = place[1] };
                        using (RegistryKey c = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + clsid))
                        {
                            h.Name = c == null ? "" : (Convert.ToString(c.GetValue("")) ?? "").Trim();
                            using (RegistryKey i = c == null ? null : c.OpenSubKey("InprocServer32"))
                                h.File = i == null ? "" : Environment.ExpandEnvironmentVariables((Convert.ToString(i.GetValue("")) ?? "").Trim().Trim('"'));
                        }
                        if (h.Name == "" || h.Name.StartsWith("{")) h.Name = n.Trim().TrimStart('-', ' ');
                        if (h.Name.StartsWith("{")) h.Name = Path.GetFileNameWithoutExtension(h.File);
                        if (h.File != "" && (h.File.StartsWith(windows, StringComparison.OrdinalIgnoreCase) || !h.File.Contains("\\") && File.Exists(windows + "System32\\" + h.File))) continue; // Windows'un kendi satirlari
                        if (h.File != "" && h.File.Contains("\\")) h.Missing = !File.Exists(h.File);
                        by[clsid] = h;
                    }
                }
            List<MenuHandler> all = by.Values.ToList();
            foreach (MenuHandler h in all)
            {
                h.Locked = Has(Registry.LocalMachine, h.Clsid);
                h.Blocked = h.Locked || Has(Registry.CurrentUser, h.Clsid);
                if (h.File == "" || h.Missing) h.Publisher = h.Missing ? "Dosyası yok" : "";
                else { FileFacts f = Signature.Get(h.File); h.Publisher = f.Publisher; h.Description = f.Description; }
            }
            return all.OrderBy(h => h.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static string Clsid(string s)
        {
            Guid g;
            s = (s ?? "").Trim();
            return s.StartsWith("{") && Guid.TryParse(s, out g) ? g.ToString("B").ToUpperInvariant() : null;
        }

        static bool Has(RegistryKey root, string clsid)
        {
            using (RegistryKey k = root.OpenSubKey(root == Registry.LocalMachine ? @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked" : BlockedKey))
                return k != null && k.GetValue(clsid) != null;
        }

        static string Now(string clsid)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(BlockedKey))
            {
                object v = k == null ? null : k.GetValue(clsid);
                return v == null ? "yok" : "var:" + (Convert.ToString(v) ?? "").Replace('\t', ' ');
            }
        }

        static void Put(string clsid, string state)
        {
            if (state == "yok") { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(BlockedKey, true)) if (k != null) k.DeleteValue(clsid, false); return; }
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(BlockedKey)) k.SetValue(clsid, state.Substring(4), RegistryValueKind.String);
        }

        public static bool Ours(string clsid) { return Kept.Get(Prefix + clsid) != null; }
        public static int OursCount() { return Kept.Starting(Prefix).Count; }

        /// on: menude gorunsun. Ilk degisiklikte asil hal saklanir; asil hale donunce kayit silinir.
        public static void Set(MenuHandler h, bool on)
        {
            Kept.Keep(Prefix + h.Clsid, Now(h.Clsid));
            Put(h.Clsid, on ? "yok" : "var:" + h.Name);
            if (Now(h.Clsid) == Kept.Get(Prefix + h.Clsid)) Kept.Drop(Prefix + h.Clsid);
            h.Blocked = !on;
        }

        /// Tek satiri asil haline getirir (2.16, "Geri al" sayfasi)
        public static void Restore(string clsid)
        {
            string v = Kept.Get(Prefix + clsid);
            if (v == null) return;
            Put(clsid, v);
            Kept.Drop(Prefix + clsid);
        }

        /// Satirin gorunen adi (CLSID kaydindan); bulunamazsa CLSID
        public static string NameOf(string clsid)
        {
            try
            {
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + clsid))
                {
                    string n = k == null ? null : Convert.ToString(k.GetValue(""));
                    return string.IsNullOrEmpty(n) ? clsid : n;
                }
            }
            catch (System.Security.SecurityException) { return clsid; }
        }

        /// Buradan degistirilenlerin hepsi asil haline doner
        public static int RestoreAll()
        {
            int n = 0;
            foreach (KeyValuePair<string, string> x in Kept.Starting(Prefix))
            {
                Put(x.Key.Substring(Prefix.Length), x.Value);
                Kept.Drop(x.Key);
                n++;
            }
            return n;
        }
    }

    public class BrokenLink
    {
        public string Path = "", Target = "";
        public bool Common;
    }

    public static class Shortcuts
    {
        /// Testler kendi klasorunu verir: yol, alt klasorler de mi, herkesin mi
        public static List<Tuple<string, bool, bool>> Folders;

        static List<Tuple<string, bool, bool>> Places()
        {
            if (Folders != null) return Folders;
            Func<Environment.SpecialFolder, string> f = Environment.GetFolderPath;
            return new List<Tuple<string, bool, bool>>
            {
                Tuple.Create(f(Environment.SpecialFolder.DesktopDirectory), false, false), Tuple.Create(f(Environment.SpecialFolder.CommonDesktopDirectory), false, true),
                Tuple.Create(f(Environment.SpecialFolder.Programs), true, false), Tuple.Create(f(Environment.SpecialFolder.CommonPrograms), true, true)
            };
        }

        public static List<BrokenLink> Find()
        {
            List<BrokenLink> all = new List<BrokenLink>();
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try
            {
                foreach (Tuple<string, bool, bool> p in Places())
                {
                    if (p.Item1 == "" || !Directory.Exists(p.Item1)) continue;
                    string[] links;
                    try { links = Directory.GetFiles(p.Item1, "*.lnk", p.Item2 ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly); }
                    catch (UnauthorizedAccessException) { continue; }
                    catch (IOException) { continue; }
                    foreach (string l in links)
                    {
                        string target = "";
                        try { dynamic s = ((dynamic)shell).CreateShortcut(l); target = (string)s.TargetPath ?? ""; Marshal.ReleaseComObject(s); }
                        catch (COMException) { continue; }
                        if (Broken(target)) all.Add(new BrokenLink { Path = l, Target = target, Common = p.Item3 });
                    }
                }
            }
            finally { Marshal.ReleaseComObject(shell); }
            return all;
        }

        /// Yalnizca bu bilgisayarin takili, sabit diskindeki hedef: USB ya da ag diski takili degilse bozuk sayilmaz
        public static bool Broken(string t)
        {
            if (t == null || t.Length < 4 || t[1] != ':' || t[2] != '\\') return false;
            try
            {
                DriveInfo d = new DriveInfo(t.Substring(0, 1));
                if (!d.IsReady || d.DriveType != DriveType.Fixed) return false;
            }
            catch (ArgumentException) { return false; }
            catch (IOException) { return false; }
            if (File.Exists(t) || Directory.Exists(t)) return false;
            // 32 bit kurulumlar "Program Files" yolunu kayitta farkli yazabilir
            string x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), x64 = Environment.GetEnvironmentVariable("ProgramW6432") ?? "";
            foreach (string[] pair in new[] { new[] { x64, x86 }, new[] { x86, x64 } })
                if (pair[0] != "" && pair[1] != "" && t.StartsWith(pair[0] + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    string other = pair[1] + t.Substring(pair[0].Length);
                    if (File.Exists(other) || Directory.Exists(other)) return false;
                }
            return true;
        }
    }

    public class Leftover
    {
        public string Path = "";
        public long Bytes;
        public DateTime Newest;
        public bool Admin;
    }

    public static class Leftovers
    {
        /// Testler: bakilacak kok klasorler ve "kurulu" sayilacak adlar/yollar
        public static List<string> Roots;
        public static Func<List<string>> Known;
        public static int Days = 90;
        public static long Least = 1L << 20;

        // Windows'un, surucu ureticilerinin ve cok programin ortak kullandigi klasorler: hic onerilmez
        static readonly string[] Skip =
        {
            "microsoft", "windows", "packages", "temp", "tmp", "programs", "packagecache", "comms", "connecteddevicesplatform", "d3dscache", "crashdumps", "commonfiles",
            "internetexplorer", "modifiablewindowsapps", "uninstallinformation", "referenceassemblies", "msbuild", "dotnet", "packagemanagement", "intel", "nvidia",
            "amd", "ati", "realtek", "ssh", "usoshared", "usoprivate", "softwaredistribution", "virtualstore", "publishers", "isolatedstorage", "placeholdertilelogofolder",
            "peerdistrepub", "regid", "desktop", "documents", "history", "applicationdata", "startmenu", "templates", "favorites", "adobe", "java", "oracle", "sun",
            "google", "mozilla", "apple", "jetbrains", "pip", "npm", "python", "package", "default", "public", "allusers", "fontcache", "fontconfig", "cache", "log",
            "backup", "downloadedinstallations", "installer", "setup", "update", "crashpad", "squirreltemp", "elevateddiagnostics", "diagnostics", "wer", "ssl",
            "certificates", "onedrive", "github", "nuget", "vstelemetry", "arkaplanbekcisi", "arkaplanbekçisi", "edge", "chocolatey", "winget", "ms", "identities", "media"
        };

        static string Key(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in Grid.Plainly(s ?? "")) if (char.IsLetterOrDigit(c)) b.Append(c);
            return b.ToString();
        }

        static List<string> DefaultRoots()
        {
            Func<Environment.SpecialFolder, string> f = Environment.GetFolderPath;
            List<string> r = new List<string> { f(Environment.SpecialFolder.ApplicationData), f(Environment.SpecialFolder.LocalApplicationData), Path.Combine(f(Environment.SpecialFolder.UserProfile), @"AppData\LocalLow"),
                f(Environment.SpecialFolder.CommonApplicationData), f(Environment.SpecialFolder.ProgramFilesX86) };
            string x64 = Environment.GetEnvironmentVariable("ProgramW6432");
            if (!string.IsNullOrEmpty(x64)) r.Add(x64);
            return r.Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// Kurulu programlar, calisan programlar, servisler ve verilen komutlar (acilis, gorev)
        static List<string> KnownNow(IEnumerable<string> extra)
        {
            List<string> k = new List<string>(extra);
            foreach (Installed i in InstalledList.Read()) k.AddRange(new[] { i.Name, i.Publisher, i.Folder, i.Uninstall, i.Icon });
            foreach (Process p in Process.GetProcesses())
                using (p)
                    try { k.Add(p.MainModule.FileName); k.Add(p.ProcessName); }
                    catch (System.ComponentModel.Win32Exception) { k.Add(p.ProcessName); }
                    catch (InvalidOperationException) { }
            using (RegistryKey s = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                if (s != null)
                    foreach (string n in s.GetSubKeyNames())
                        using (RegistryKey x = s.OpenSubKey(n)) if (x != null) k.Add(Convert.ToString(x.GetValue("ImagePath", "", RegistryValueOptions.DoNotExpandEnvironmentNames)));
            return k.Where(x => !string.IsNullOrEmpty(x)).ToList();
        }

        public static List<Leftover> Find(IEnumerable<string> extra)
        {
            List<string> known = Known != null ? Known() : KnownNow(extra);
            string paths = string.Join("|", known.Select(x => Environment.ExpandEnvironmentVariables(x).ToLowerInvariant()).ToArray());
            List<string> names = known.Where(x => !x.Contains("\\")).Select(Key).Where(x => x.Length >= 4).Distinct().ToList();
            string keys = string.Join("|", known.Select(Key).ToArray());
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\";
            DateTime limit = DateTime.Now.AddDays(-Days);
            List<Leftover> all = new List<Leftover>();
            foreach (string root in Roots ?? DefaultRoots())
            {
                string[] dirs;
                try { dirs = Directory.GetDirectories(root); }
                catch (UnauthorizedAccessException) { continue; }
                catch (IOException) { continue; }
                foreach (string d in dirs)
                {
                    string name = Path.GetFileName(d), k = Key(name);
                    if (k.Length < 3 || name.StartsWith(".") || name.StartsWith("{") || name.StartsWith("$") || Skip.Any(s => k.StartsWith(s))) continue;
                    if (keys.Contains(k) || names.Any(n => k.Contains(n)) || paths.Contains(d.ToLowerInvariant() + "\\") || paths.Contains(d.ToLowerInvariant() + "|")) continue;
                    try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; }
                    catch (IOException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }
                    Leftover l = new Leftover { Path = d, Admin = !d.StartsWith(profile, StringComparison.OrdinalIgnoreCase) };
                    if (!Measure(d, l, limit) || l.Bytes < Least) continue;
                    all.Add(l);
                }
            }
            return all.OrderByDescending(x => x.Bytes).ToList();
        }

        /// Boyut ve en yeni degisiklik; yakinda degismis bir sey varsa (kullaniliyor) false
        static bool Measure(string root, Leftover l, DateTime limit)
        {
            Stack<string> left = new Stack<string>();
            left.Push(root);
            int seen = 0;
            while (left.Count > 0)
            {
                string d = left.Pop();
                try
                {
                    DirectoryInfo info = new DirectoryInfo(d);
                    if (info.LastWriteTime > l.Newest) l.Newest = info.LastWriteTime;
                    foreach (FileSystemInfo i in info.EnumerateFileSystemInfos())
                    {
                        if (++seen > 50000) return false; // cok buyuk: elle bakilsin
                        if (i.LastWriteTime > l.Newest) l.Newest = i.LastWriteTime;
                        if (i is FileInfo) l.Bytes += ((FileInfo)i).Length;
                        else if ((i.Attributes & FileAttributes.ReparsePoint) == 0) left.Push(i.FullName);
                    }
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
                if (l.Newest > limit) return false;
            }
            return true;
        }
    }

    public partial class MainForm
    {
        Label menuState, linkState, leftState;
        Button menuButton, linkButton, leftButton;
        public bool CleanBusy { get; private set; }

        void SetupCleanTools()
        {
            Group("Temizlik");
            menuButton = Tool("Düzenle…", EditContextMenu);
            menuButton.AccessibleName = "Sağ tık menüsünü sadeleştir";
            menuState = AddTool("Sağ tık menüsünü sadeleştir", "Programların sağ tık menüsüne eklediği satırları listeler; istemediklerinin işaretini kaldır. Menü daha sade ve hızlı açılır. Tek tıkla geri gelir, programlar etkilenmez.", menuButton);
            linkButton = Tool("Bul…", FindBrokenLinks);
            linkButton.AccessibleName = "Bozuk kısayolları bul";
            linkState = AddTool("Bozuk kısayollar", "Masaüstünde ve Başlat menüsünde, programı kaldırıldığı için artık hiçbir yere gitmeyen kısayolları bulur. Sorar, Geri Dönüşüm Kutusu'na taşır.", linkButton);
            leftButton = Tool("Bul…", FindLeftovers);
            leftButton.AccessibleName = "Kalan klasörleri bul";
            leftState = AddTool("Kaldırılan programlardan kalan klasörler", "AppData ve Program Files'ta, kurulu olmayan programlardan kalmış ve " + Leftovers.Days + " gündür hiç değişmemiş klasörleri gösterir. Sen seçersin; Geri Dönüşüm Kutusu'na taşınır.", leftButton);
            SetupPathTools(); // 2.15
        }

        void CleanStart(Button b, Label state, string text) { CleanBusy = true; b.Enabled = false; state.Text = text; }
        void CleanEnd(Button b) { CleanBusy = false; b.Enabled = true; }

        void EditContextMenu()
        {
            CleanStart(menuButton, menuState, "Okunuyor…");
            List<MenuHandler> got = null;
            Background(() => { got = ContextMenus.List(); }, () =>
            {
                CleanEnd(menuButton);
                List<MenuHandler> free = (got ?? new List<MenuHandler>()).Where(h => !h.Locked).ToList();
                if (free.Count == 0) { menuState.Text = "Programların eklediği satır yok; menü zaten sade."; return; }
                List<PickItem> items = free.Select(h => new PickItem { Text = h.Shown + "   (" + h.Where + (h.Publisher == "" ? "" : " · " + h.Publisher) + ")", Checked = !h.Blocked, Tag = h }).ToList();
                int locked = (got ?? new List<MenuHandler>()).Count - free.Count;
                if (!PickForm.Choose(this, "Sağ tık menüsü", "İşaretli olanlar sağ tık menüsünde görünür. Görmek istemediklerinin işaretini kaldır ve \"Kaydet\"e bas.\n" +
                    "Program çalışmaya devam eder; yalnızca menüdeki satırı gizlenir. Windows 11'de çoğu bu satırlar \"Diğer seçenekleri göster\"in altındadır." + (locked > 0 ? "\n" + locked + " satırı yönetici ayarı gizlemiş; onlar burada yok." : ""), items, "Kaydet")) { menuState.Text = " "; return; }
                int hid = 0, shown = 0;
                Try(() =>
                {
                    foreach (PickItem i in items)
                    {
                        MenuHandler h = (MenuHandler)i.Tag;
                        if (i.Checked == !h.Blocked) continue;
                        ContextMenus.Set(h, i.Checked);
                        if (i.Checked) shown++; else hid++;
                    }
                });
                if (hid + shown == 0) { menuState.Text = "Değişiklik yok."; return; }
                menuState.Text = "✓ " + (hid > 0 ? hid + " satır gizlendi" : "") + (hid > 0 && shown > 0 ? ", " : "") + (shown > 0 ? shown + " satır geri geldi" : "") + ". Geri almak için yeniden \"Düzenle…\" ya da \"Araçları eski haline getir\".";
                RestartShell("Değişiklik, Gezgin yeniden başlayınca kesinleşir. ");
            });
        }

        void FindBrokenLinks()
        {
            CleanStart(linkButton, linkState, "Aranıyor…");
            List<BrokenLink> got = null;
            Background(() => { got = Shortcuts.Find(); }, () =>
            {
                CleanEnd(linkButton);
                got = got ?? new List<BrokenLink>();
                bool admin = IsAdmin || PretendAdmin;
                List<BrokenLink> usable = got.Where(l => admin || !l.Common).ToList();
                int common = got.Count - usable.Count;
                if (usable.Count == 0) { linkState.Text = common > 0 ? common + " bozuk kısayol herkesin masaüstünde ya da Başlat menüsünde; onlar için yönetici olarak aç." : "✓ Bozuk kısayol yok."; return; }
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                List<PickItem> items = usable.Select(l => new PickItem { Text = Path.GetFileNameWithoutExtension(l.Path) + "   (" + Where(l.Path) + " → " + l.Target + ")", Checked = true, Tag = l }).ToList();
                if (!PickForm.Choose(this, "Bozuk kısayollar", "Bu kısayolların gösterdiği dosya artık yok; çoğunlukla program kaldırılmıştır. İşaretliler Geri Dönüşüm Kutusu'na taşınır, oradan geri alınabilir." +
                    (common > 0 ? "\nHerkesin masaüstündeki " + common + " kısayol için yönetici olarak aç." : ""), items, "Taşı")) { linkState.Text = " "; return; }
                List<BrokenLink> chosen = items.Where(i => i.Checked).Select(i => (BrokenLink)i.Tag).ToList();
                if (chosen.Count == 0 || !Ask(chosen.Count + " kısayol Geri Dönüşüm Kutusu'na taşınsın mı?")) { linkState.Text = " "; return; }
                List<string> gone = chosen.Where(l => Recycle.Move(l.Path)).Select(l => Path.GetFileNameWithoutExtension(l.Path)).ToList();
                int moved = gone.Count;
                if (moved > 0) Note("Temizlik › Bozuk kısayollar Geri Dönüşüm Kutusu'na taşındı", moved + " kısayol: " + string.Join(", ", gone.ToArray()) + ". Geri Dönüşüm Kutusu'ndan geri yüklenebilir.");
                linkState.Text = "✓ " + moved + " kısayol Geri Dönüşüm Kutusu'na taşındı." + (moved < chosen.Count ? " " + (chosen.Count - moved) + " tanesi taşınamadı." : "");
            });
        }

        static string Where(string path)
        {
            Func<Environment.SpecialFolder, string> f = Environment.GetFolderPath;
            if (path.StartsWith(f(Environment.SpecialFolder.DesktopDirectory), StringComparison.OrdinalIgnoreCase) || path.StartsWith(f(Environment.SpecialFolder.CommonDesktopDirectory), StringComparison.OrdinalIgnoreCase)) return "Masaüstü";
            if (path.StartsWith(f(Environment.SpecialFolder.Programs), StringComparison.OrdinalIgnoreCase) || path.StartsWith(f(Environment.SpecialFolder.CommonPrograms), StringComparison.OrdinalIgnoreCase)) return "Başlat menüsü";
            return Path.GetDirectoryName(path);
        }

        void FindLeftovers()
        {
            CleanStart(leftButton, leftState, "Aranıyor; bir dakika kadar sürebilir…");
            List<string> commands = Loaded ? entries.Select(e => e.Command ?? "").ToList() : new List<string>();
            List<Leftover> got = null;
            Background(() => { got = Leftovers.Find(commands); }, () =>
            {
                CleanEnd(leftButton);
                got = got ?? new List<Leftover>();
                bool admin = IsAdmin || PretendAdmin;
                List<Leftover> usable = got.Where(l => admin || !l.Admin).ToList();
                int others = got.Count - usable.Count;
                if (usable.Count == 0) { leftState.Text = others > 0 ? "Program Files ya da ProgramData'da " + others + " klasör var; onlar için yönetici olarak aç." : "✓ Kalan klasör bulunamadı."; return; }
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                List<PickItem> items = usable.Select(l => new PickItem { Text = (l.Path.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? "~" + l.Path.Substring(home.Length) : l.Path) + "   (" + Recycle.Size(l.Bytes) + ", son değişiklik " + l.Newest.ToString("dd.MM.yyyy") + ")", Tag = l }).ToList();
                if (!PickForm.Choose(this, "Kalan klasörler", "Bu klasörlerin programı bilgisayarda kurulu görünmüyor ve " + Leftovers.Days + " gündür hiçbir dosyası değişmemiş. Yine de kaydettiğin oyun ya da ayar olabilir: yalnızca emin olduklarını işaretle.\n" +
                    "İşaretliler Geri Dönüşüm Kutusu'na taşınır, oradan geri alınabilir." + (others > 0 ? " Program Files ve ProgramData'daki " + others + " klasör için yönetici olarak aç." : ""), items, "Taşı")) { leftState.Text = " "; return; }
                List<Leftover> chosen = items.Where(i => i.Checked).Select(i => (Leftover)i.Tag).ToList();
                if (chosen.Count == 0) { leftState.Text = " "; return; }
                long bytes = chosen.Sum(l => l.Bytes);
                if (!Ask(chosen.Count + " klasör (" + Recycle.Size(bytes) + ") Geri Dönüşüm Kutusu'na taşınsın mı?\n\nÇok büyük bir klasör kutuya sığmazsa Windows kalıcı silmeden önce ayrıca sorar.")) { leftState.Text = " "; return; }
                List<string> gone = chosen.Where(l => Recycle.Move(l.Path)).Select(l => l.Path).ToList();
                int moved = gone.Count;
                if (moved > 0) Note("Temizlik › Kalan klasörler Geri Dönüşüm Kutusu'na taşındı", moved + " klasör: " + string.Join(", ", gone.ToArray()) + ". Geri Dönüşüm Kutusu'ndan geri yüklenebilir.");
                leftState.Text = "✓ " + moved + " klasör Geri Dönüşüm Kutusu'na taşındı." + (moved < chosen.Count ? " " + (chosen.Count - moved) + " tanesi taşınamadı (kullanımda olabilir)." : "");
            });
        }
    }
}
