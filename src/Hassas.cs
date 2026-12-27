// 2.23: Gizlilik ve erişim > "Hassas yerler" (sifre ya da acik oturum bulunan / bulunabilecek dosyalar) ve "Şüpheli etkinlik" (o yerlere dokunan ve internete baglanan yabanci programlar).
// Dosyalarin ICI ACILMAZ: yalnizca var mi, ne zaman degismis. Izleme yalnizca dugmeyle baslar, pencere gizlenince durur; hicbir sey engellenmez.
// Disk olaylari "Disk etkinliği"nin dinleyicisinden (DiskMonitor), baglantilar "Bağlantılar"in okuyucusundan (Ports.Read) gelir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class SensitivePlace
    {
        public string Name = "", What = "", Path = "", Advice = "";
        public string Browser = "";    // tarayici dosyasiysa sahibi Guard.IsOwner ile bulunur
        public string Owner = "";      // degilse: imzasinda bu ad gecen program sahibidir
        public bool Folder, Plain;     // Plain: sifrelenmemis, her program okuyabilir
        public DateTime Changed;

        public bool Has(string file)
        {
            return file.StartsWith(Folder ? Path + "\\" : Path, StringComparison.OrdinalIgnoreCase); // dosyada: yanindaki -wal ve -journal da
        }

        public bool OwnedBy(string program, FileFacts f)
        {
            if (Browser != "") return Guard.IsOwner(program, Browser);
            return Owner != "" && f.Signed && f.Publisher.IndexOf(Owner, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public static class Places
    {
        /// Testler sahte liste verir
        public static Func<List<SensitivePlace>> Fake;

        /// Arka planda cagirin
        public static List<SensitivePlace> Read()
        {
            if (Fake != null) return Fake();
            string local = Extensions.Local, roaming = Extensions.Roaming, home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            List<SensitivePlace> all = new List<SensitivePlace>();
            foreach (GuardFile g in Guard.Files())
                Add(all, new SensitivePlace
                {
                    Name = g.Browser + ": " + g.What.ToLower(new System.Globalization.CultureInfo("tr-TR")), What = g.What.StartsWith("Oturum") ? "Açık oturumların" : g.What.StartsWith("Kayıtlı") ? "Kaydettiysen şifrelerin" : "Kaydettiysen form ve kart bilgilerin",
                    Path = g.Path, Browser = g.Browser,
                    Advice = g.What.StartsWith("Oturum") ? "Bu dosyayı çalan, şifreni bilmeden açık hesaplarına girebilir. Önemli sitelerde işin bitince çıkış yap." : "Şifreli durur ama senin hesabınla çalışan zararlı bir program açmayı deneyebilir. Banka ve e-posta için ana parolalı bir şifre yöneticisi kullan."
                });
            const string windows = "Windows'un kendi kasası; silme. Kullanmadıklarını Denetim Masası > Kimlik Bilgileri Yöneticisi'nden kaldırabilirsin.";
            Folder(all, "Windows kimlik bilgileri", "Kayıtlı ağ ve uygulama şifreleri", local + @"\Microsoft\Credentials", "Microsoft", false, windows);
            Folder(all, "Windows kimlik bilgileri (gezici)", "Kayıtlı ağ ve uygulama şifreleri", roaming + @"\Microsoft\Credentials", "Microsoft", false, windows);
            Folder(all, "Windows kasası", "Kayıtlı web ve uygulama şifreleri", local + @"\Microsoft\Vault", "Microsoft", false, windows);
            Folder(all, "Windows şifreleme anahtarları", "Kayıtlı şifreleri açan anahtarlar", roaming + @"\Microsoft\Protect", "Microsoft", false, "Tarayıcının ve Windows'un sakladığı şifreler bununla açılır. Silersen kayıtlı şifrelerin geri gelmez; dokunma.");
            Folder(all, "Wi-Fi ağları", "Wi-Fi şifrelerin", common + @"\Microsoft\Wlansvc\Profiles\Interfaces", "Microsoft", false, "Yönetici olan her program görebilir. Misafire asıl Wi-Fi şifreni değil, modemin misafir ağını ver.");

            string steam = Convert.ToString(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", "")).Replace('/', '\\');
            const string game = "Şifren değil, \"beni hatırla\" oturumun durur; çalan hesabına girmeyi deneyebilir. İki adımlı doğrulamayı aç, şüphelenirsen \"tüm cihazlardan çıkış yap\"ı kullan.";
            if (steam != "")
            {
                One(all, "Steam oturumu", "Açık Steam oturumun", steam + @"\config\config.vdf", "Valve", false, game);
                One(all, "Steam hesap listesi", "Bu bilgisayarda girilen hesap adları", steam + @"\config\loginusers.vdf", "Valve", false, game);
            }
            One(all, "Steam oturum anahtarı", "Açık Steam oturumun", local + @"\Steam\local.vdf", "Valve", false, game);
            One(all, "Ubisoft oturumu", "Açık Ubisoft oturumun", local + @"\Ubisoft Game Launcher\user.dat", "Ubisoft", false, game);
            One(all, "Ubisoft oturum kasası", "Açık Ubisoft oturumun", local + @"\Ubisoft Game Launcher\ConnectSecureStorage.dat", "Ubisoft", false, game);
            One(all, "Epic Games oturumu", "Açık Epic oturumun", local + @"\EpicGamesLauncher\Saved\Config\Windows\GameUserSettings.ini", "Epic Games", false, game);
            Folder(all, "Riot Games oturumu", "Açık Riot oturumun", local + @"\Riot Games\Riot Client\Data", "Riot Games", false, game);
            Folder(all, "Discord oturumu", "Açık Discord oturumun", roaming + @"\discord\Local Storage\leveldb", "Discord", false, game);
            Folder(all, "Telegram oturumu", "Açık Telegram oturumun ve mesajların", roaming + @"\Telegram Desktop\tdata", "Telegram", false, "Telegram ayarlarından yerel parola koy.");

            One(all, "Yapışkan Notlar", "Nota yazdıysan şifren", local + @"\Packages\Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe\LocalState\plum.sqlite", "Microsoft", true, "Notlar düz yazıyla durur. İçinde şifre varsa şifre yöneticisine taşı, notu sil.");
            Folder(all, "Not Defteri'nin açık sekmeleri", "Kaydetmeden yazdıkların", local + @"\Packages\Microsoft.WindowsNotepad_8wekyb3d8bbwe\LocalState\TabState", "Microsoft", true, "Not Defteri kaydetmediğin sekmeleri de burada düz yazıyla saklar. İçinde şifre yazan sekmeyi kapat.");
            One(all, "PowerShell komut geçmişi", "Komutta yazdıysan şifren", roaming + @"\Microsoft\Windows\PowerShell\PSReadLine\ConsoleHost_history.txt", "Microsoft", true, "Yazdığın bütün komutlar düz yazıyla burada durur. İçinde şifre geçtiyse dosyayı aç, o satırı sil.");
            Folder(all, "Claude sohbet kayıtları", "Sohbete yazdıysan şifren", home + @"\.claude\projects", "Anthropic", true, "Yapay zekâ asistanıyla yazışmaların düz yazıyla burada durur. Sohbete şifre yazma; yazdıysan o şifreyi değiştir.");
            One(all, "Claude oturumu", "Açık Claude oturumun", home + @"\.claude\.credentials.json", "Anthropic", true, "Şüphelenirsen çıkış yapıp yeniden gir.");
            One(all, "Codex oturumu", "Açık Codex oturumun", home + @"\.codex\auth.json", "OpenAI", true, "Şüphelenirsen çıkış yapıp yeniden gir.");
            foreach (string x in new[] { "sitemanager.xml", "recentservers.xml" })
                One(all, "FileZilla: " + (x[0] == 's' ? "kayıtlı siteler" : "son bağlantılar"), "Sunucu şifrelerin", roaming + @"\FileZilla\" + x, "Tim Kosse", true, "FileZilla ana parola koymadıysan şifreleri neredeyse düz yazıyla saklar: Ayarlar > Parolalar'dan ana parola koy, son bağlantıları temizle.");
            Folder(all, "SSH anahtarları", "Sunucuya giriş anahtarların", home + @"\.ssh", "Microsoft", true, "Anahtarlarına parola koy.");
            One(all, "Git şifreleri", "GitHub gibi hesapların anahtarı", home + @"\.git-credentials", "Johannes Schindelin", true, "Düz yazıyla durur. Git'in kimlik yöneticisini (manager) kullan, bu dosyayı sil.");
            One(all, "AWS anahtarları", "Bulut hesabının anahtarı", home + @"\.aws\credentials", "Amazon", true, "Düz yazıyla durur; kullanmıyorsan sil.");

            bool complete;
            foreach (string f in Audit.Find(Audit.Folders(), out complete).Take(50))
                One(all, "Belge: " + System.IO.Path.GetFileName(f), "Adı şifre içeriyor", f, "", true, "Dosyanın içine bakılmadı. Şifre varsa şifre yöneticisine taşı, dosyayı sil, Geri Dönüşüm Kutusu'nu boşalt.");
            return all;
        }

        static void One(List<SensitivePlace> all, string name, string what, string path, string owner, bool plain, string advice) { Add(all, new SensitivePlace { Name = name, What = what, Path = path, Owner = owner, Plain = plain, Advice = advice }); }
        static void Folder(List<SensitivePlace> all, string name, string what, string path, string owner, bool plain, string advice) { Add(all, new SensitivePlace { Name = name, What = what, Path = path, Owner = owner, Plain = plain, Advice = advice, Folder = true }); }

        static void Add(List<SensitivePlace> all, SensitivePlace p)
        {
            try
            {
                if (p.Folder)
                {
                    if (!Directory.Exists(p.Path)) return;
                    p.Changed = Directory.GetLastWriteTime(p.Path);
                }
                else
                {
                    FileInfo f = new FileInfo(p.Path);
                    if (!f.Exists || f.Length == 0) return;
                    p.Changed = f.LastWriteTime;
                }
                all.Add(p);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// Bir programin dikkat ceken bir isi
    public class Suspect
    {
        public string Key = "", File = "", Did = "", Target = "", Why = "";
        public int Level;      // 1 goz at, 2 supheli
        public bool Known;
        public DateTime First, Last;
        public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        public int Count { get { return Counts.Values.Sum(); } }
        public string Name { get { return File == "" ? "Kapanmış program" : System.IO.Path.GetFileName(File); } }
    }

    /// Kurallar: 0 sorun yok, 1 goz at, 2 supheli
    public static class SuspectRules
    {
        static readonly HashSet<string> tools = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "wscript.exe", "cscript.exe", "mshta.exe", "regsvr32.exe", "rundll32.exe", "certutil.exe", "bitsadmin.exe", "installutil.exe", "msbuild.exe", "regasm.exe", "regsvcs.exe" },
            shells = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "cmd.exe", "powershell.exe", "pwsh.exe", "curl.exe", "python.exe", "pythonw.exe", "py.exe", "node.exe" };
        static string Exe(string file) { return Path.GetFileName(file); }
        public static bool Script(string file) { return tools.Contains(Exe(file)) || shells.Contains(Exe(file)); }

        public static int Touch(string file, FileFacts f, SensitivePlace p, out string why)
        {
            why = "";
            if (file == "") { why = "Dokunup hemen kapandığı için hangi program olduğu anlaşılamadı"; return 1; }
            if (p.OwnedBy(file, f)) return 0;
            if (!f.Signed) { why = "İmzasız bir program"; return p.Plain ? 1 : 2; }
            if (Script(file)) { why = "Komut çalıştıran bir araç; asıl işi yapan başka bir dosya olabilir"; return p.Plain ? 1 : 2; }
            if (f.Microsoft) return 0;
            why = "Bu yerin sahibi olmayan bir program (" + f.Publisher + ")";
            return 1;
        }

        public static int Net(string file, FileFacts f, out string why)
        {
            why = "";
            if (file == "") return 0;
            if (tools.Contains(Exe(file))) { why = "Normalde internete çıkmayan bir Windows aracı"; return 2; }
            if (shells.Contains(Exe(file))) { why = "Komut çalıştıran bir araç internete bağlanmış; sen çalıştırmadıysan araştır"; return 1; }
            if (f.Signed) return 0;
            if (Loose(file)) { why = "Geçici ya da İndirilenler klasöründen çalışan imzasız program"; return 2; }
            why = "İmzasız program; küçük ve ücretsiz programlarda sık görülür";
            return 1;
        }

        static bool Loose(string file)
        {
            return new[] { Path.GetTempPath(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + @"\Downloads\", Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments) + "\\" }
                .Any(d => d.Length > 3 && file.StartsWith(d, StringComparison.OrdinalIgnoreCase));
        }

        /// Kisa surede cok sayida kisisel dosyayi degistiren program (fidye yazilimi boyle davranir)
        public static int Bulk(FileFacts f, int files, out string why)
        {
            why = files + " kişisel dosyanı değiştirdi ya da sildi. Yedekleme, eşitleme ya da senin başlattığın bir iş olabilir; değilse hemen kapat";
            return f.Microsoft ? 0 : !f.Signed ? (files >= 50 ? 2 : 0) : files >= 500 ? 1 : 0;
        }

        /// Ev agi ve bu bilgisayar disinda mi
        public static bool Outside(IPAddress a)
        {
            if (a == null) return false;
            if (a.AddressFamily == AddressFamily.InterNetworkV6 && a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            if (IPAddress.IsLoopback(a) || a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any)) return false;
            byte[] b = a.GetAddressBytes();
            if (b.Length == 16) return !a.IsIPv6LinkLocal && !a.IsIPv6Multicast && (b[0] & 0xFE) != 0xFC;
            return !(b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] >= 224);
        }
    }

    public partial class MainForm
    {
        readonly Grid places = new Grid(3, true, "Yer", 260, "Ne var", 230, "Nasıl duruyor", 150, "Son değişme", 125, "Konum", 380);
        readonly Grid suspects = new Grid(5, true, "Program", 190, "Durum", 110, "Ne yaptı", 180, "Nereye", 250, "Kaç kez", -70, "Son", 75, "Dosya", 300);
        List<SensitivePlace> placeList;
        Button placeOpen, placeRefresh, placeWatch, susStart, susKnow, susClose;
        bool placeBusy, susOn, susBusy;
        DateTime susSince, susScan;
        readonly Dictionary<string, Suspect> susRows = new Dictionary<string, Suspect>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, string> susPaths = new Dictionary<int, string>();
        readonly Dictionary<string, HashSet<string>> susBulk = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> susKnown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string susFile;
        /// Surec numarasindan dosya yolu: "" kapanmis, null okunamiyor (korumali Windows sureci). Testler degistirir.
        public static Func<int, string> PathOfPid = ProcessPath;

        void SetupPlaces(string folder)
        {
            places.Sections = new[] { new Section("Düz yazıyla duruyor: her program okuyabilir", Tone.Warn), new Section("Şifreli duruyor ama hedef alınır", Tone.Idle) };
            places.Empty = "Sayfa açılınca aranır…";
            places.Near("Nasıl duruyor");
            placeOpen = Tool("Klasörde göster", () => { SensitivePlace p = places.Selected as SensitivePlace; if (p != null) OpenProgram("explorer.exe", "/select,\"" + p.Path + "\""); });
            placeWatch = Tool("Kim açıyor? İzle", () => { SelectTab(TabSuspect); if (!susOn) ToggleSuspects(); });
            placeRefresh = Tool("Yenile", () => LoadPlaces(null));
            AddTab(TabPlaces, "Hassas yerler", places, placeOpen, placeWatch, placeRefresh);

            susFile = Path.Combine(folder, "etkinlik-taninan.txt");
            susKnown.UnionWith(Audit.LoadDone(susFile));
            suspects.Sections = new[] { new Section("Şüpheli: sen mi çalıştırdın?", Tone.Bad), new Section("Göz at", Tone.Warn), new Section("Tanıdıklarım", Tone.Idle) };
            suspects.Empty = "\"İzlemeyi başlat\"a bas.";
            suspects.Near("Durum");
            susStart = Tool("İzlemeyi başlat", ToggleSuspects);
            susStart.AccessibleName = "Şüpheli etkinlik izleme";
            susKnow = Tool("Bunu tanıyorum", () => KnowSuspect(suspects.Selected as Suspect));
            susClose = Tool("Programı kapat", () => CloseProgram(SuspectProgram(suspects.Selected as Suspect)));
            AddTab(TabSuspect, "Şüpheli etkinlik", suspects, susStart, susKnow, susClose);
            tabs.SelectedIndexChanged += delegate
            {
                if (tabs.SelectedIndex == TabPlaces && placeList == null) LoadPlaces(null);
                if (tabs.SelectedIndex == TabSuspect) ShowSuspects();
            };
            VisibleChanged += delegate { if (!Visible) StopSuspects(); };
        }

        // ---- Hassas yerler ----
        public bool PlacesLoaded { get { return placeList != null && !placeBusy; } }

        void LoadPlaces(Action then)
        {
            if (placeBusy) return;
            placeBusy = true;
            placeRefresh.Enabled = false;
            places.Empty = "Aranıyor…";
            List<SensitivePlace> got = null;
            Background(() => { got = Places.Read(); }, () =>
            {
                placeBusy = false;
                placeRefresh.Enabled = true;
                placeList = got ?? new List<SensitivePlace>();
                places.Empty = "Bilinen hassas bir yer bulunamadı.";
                List<ListViewItem> rows = new List<ListViewItem>();
                foreach (SensitivePlace p in placeList)
                    rows.Add(Grid.In(p.Plain ? 0 : 1, Grid.Row("y|" + p.Path, p, p.Name, p.What, new Badge(p.Plain ? "Düz yazı" : "Şifreli", p.Plain ? Tone.Warn : Tone.Idle), Cell(p.Changed.Ticks, Day(p.Changed)), p.Path)));
                places.Show(rows);
                Describe();
                if (then != null) then();
            });
        }

        string PlacesText()
        {
            SensitivePlace p = places.Selected as SensitivePlace;
            placeOpen.Enabled = p != null;
            if (p != null) return p.Name + ": " + p.What.ToLower(new System.Globalization.CultureInfo("tr-TR")) + " burada olabilir. " + p.Advice + "\n" + p.Path;
            if (placeBusy || placeList == null) return "Aranıyor…";
            return placeList.Count + " hassas yer var, " + placeList.Count(x => x.Plain) + " tanesi düz yazıyla duruyor. Satırı seçince ne yapacağın yazılır.\n" +
                "Dosyaların içi açılmaz; bu yüzden içinde gerçekten şifre olup olmadığı bilinmez. Yalnızca bilinen yerlere bakılır. Bu dosyaları elle silme: oturumun ya da kayıtlı şifrelerin gidebilir.";
        }

        // ---- Suphelı etkinlik ----
        public bool SuspectsOn { get { return susOn; } }

        void ToggleSuspects()
        {
            if (susOn) { StopSuspects(); return; }
            // Yonetici degilse yalnizca internet izlenir
            if ((IsAdmin || FakeDiskEvents != null) && !DiskWatching)
            {
                ToggleDiskIo();
                if (!DiskWatching) return;
            }
            susOn = true;
            susSince = DateTime.Now;
            susScan = DateTime.MinValue;
            susRows.Clear(); susPaths.Clear(); susBulk.Clear();
            susStart.Text = "İzlemeyi durdur";
            suspects.Empty = "✓ Şimdiye kadar dikkat çeken bir şey yok.";
            if (placeList == null) LoadPlaces(DrainSuspects);
            DrainSuspects();
            ShowSuspects();
        }

        void StopSuspects()
        {
            if (!susOn) return;
            StopDiskIo(); // son olaylar
            DrainSuspects();
            susOn = false;
            susStart.Text = "İzlemeyi başlat";
            ShowSuspects();
        }

        string SuspectPath(int pid)
        {
            string s;
            if (susPaths.TryGetValue(pid, out s)) return s;
            return susPaths[pid] = PathOfPid(pid);
        }

        /// Olcum zamanlayicisi iki saniyede bir cagirir (DrainDisk'ten sonra)
        void DrainSuspects()
        {
            if (!susOn || susBusy || placeList == null) return;
            int me = System.Diagnostics.Process.GetCurrentProcess().Id;
            HashSet<string> ask = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<Action> todo = new List<Action>();
            DateTime newest = susScan;
            string startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup), startupAll = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
            string[] mine = { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) };

            foreach (DiskRow row in localDisk.Act.Rows.Values)
            {
                if (row.Last < susScan || row.Last < susSince.AddSeconds(-5) || row.Unknown || row.Pid == me || row.Pid <= 4) continue;
                if (row.Last > newest) newest = row.Last;
                bool changed = row.Writes > 0 || row.Deleted || row.Created || row.RenamedTo != "";
                if (!changed && row.Reads == 0) continue;
                DiskRow r = row;
                SensitivePlace p = placeList.Find(x => x.Has(r.Path));
                bool start = changed && (Under(r.Path, startup) || Under(r.Path, startupAll)), own = changed && mine.Any(d => Under(r.Path, d));
                if (p == null && !start && !own) continue;
                string file = SuspectPath(r.Pid);
                if (file == null) continue; // korumali Windows sureci
                if (file != "") ask.Add(file);
                todo.Add(() =>
                {
                    FileFacts f = SuspectFacts(file);
                    string why;
                    if (p != null) Suspicious(SuspectRules.Touch(file, f, p, out why), file, r.What + ": " + p.Name, r.Path, why, "disk|" + p.Path, r.Key, r.Reads + r.Writes, r.Last);
                    if (start && file != "" && !f.Microsoft) Suspicious(f.Signed ? 1 : 2, file, "Açılışa dosya koydu", r.Path, "Windows açılınca kendiliğinden başlayacak bir dosya ekledi", "acilis", r.Key, 1, r.Last);
                    if (own && file != "")
                    {
                        HashSet<string> files;
                        if (!susBulk.TryGetValue(file, out files)) susBulk[file] = files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        files.Add(r.Path);
                        Suspicious(SuspectRules.Bulk(f, files.Count, out why), file, "Çok sayıda dosyanı değiştirdi", r.Folder, why, "toplu", "toplu", files.Count, r.Last);
                    }
                });
            }

            List<Connection> now = new List<Connection>();
            try { now = Ports.Read(); }
            catch (Exception e) { if (!Expected(e)) throw; }
            HostNames.RefreshSoon();
            DateTime t = DateTime.Now;
            foreach (Connection x in now)
            {
                Connection c = x;
                if (!c.Tcp || c.State != Connection.Established || c.Pid <= 4 || c.Pid == me || !SuspectRules.Outside(c.Remote)) continue;
                string file = SuspectPath(c.Pid);
                if (string.IsNullOrEmpty(file)) continue;
                ask.Add(file);
                todo.Add(() =>
                {
                    string why, host = HostNames.Of(c.Remote);
                    int level = SuspectRules.Net(file, SuspectFacts(file), out why);
                    Suspicious(level, file, "İnternete bağlandı", (host == "" ? c.Remote.ToString() : host) + ":" + c.RemotePort, why, "ag", c.Key, 1, t);
                });
            }

            // Imzaya bakmak yavas: bilinmeyenler arkada denetlenir, sonra kurallar calisir
            FileFacts known;
            List<string> missing = ask.Where(x => !Signature.TryGetCached(x, out known)).ToList();
            Action finish = () =>
            {
                foreach (Action a in todo) a();
                susScan = newest;
                ShowSuspects();
            };
            if (missing.Count == 0) { finish(); return; }
            susBusy = true;
            Background(() => { foreach (string m in missing) Signature.Get(m); }, () => { susBusy = false; finish(); });
        }

        static bool Under(string path, string folder) { return folder != "" && path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase); }

        static FileFacts SuspectFacts(string file) { FileFacts f; return file != "" && Signature.TryGetCached(file, out f) ? f : new FileFacts(); }

        void Suspicious(int level, string file, string did, string target, string why, string kind, string part, int count, DateTime when)
        {
            if (level == 0) return;
            string key = file + "|" + kind;
            Suspect s;
            if (!susRows.TryGetValue(key, out s)) susRows[key] = s = new Suspect { Key = key, File = file, First = when, Known = file != "" && susKnown.Contains(SuspectMark(file)) };
            s.Did = did; s.Target = target; s.Why = why;
            s.Level = Math.Max(s.Level, level);
            s.Counts[part] = count;
            if (when > s.Last) s.Last = when;
        }

        /// Dosya degisirse (baska bir programla degistirilirse) tanidik sayilmaz
        static string SuspectMark(string file)
        {
            try { FileInfo f = new FileInfo(file); return f.Exists ? file + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks : file + "|yok"; }
            catch (UnauthorizedAccessException) { return file + "|yok"; }
            catch (IOException) { return file + "|yok"; }
        }

        void KnowSuspect(Suspect s)
        {
            if (s == null || s.File == "") return;
            bool yes = !s.Known;
            if (yes && s.Level == 2 && !Ask("\"" + s.Name + "\" şüpheli görünüyor.\n\n" + s.Why + ".\n" + s.File + "\n\nBunu sen çalıştırdıysan ya da ne olduğunu biliyorsan Evet de.")) return;
            HashSet<string> next = new HashSet<string>(susKnown, StringComparer.OrdinalIgnoreCase);
            next.RemoveWhere(x => x.StartsWith(s.File + "|", StringComparison.OrdinalIgnoreCase));
            if (yes) next.Add(SuspectMark(s.File));
            Try(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(susFile));
                File.WriteAllLines(susFile, next.ToArray(), Encoding.UTF8);
                susKnown = next;
                foreach (Suspect x in susRows.Values) if (x.File.Equals(s.File, StringComparison.OrdinalIgnoreCase)) x.Known = yes;
            });
            ShowSuspects();
        }

        ProgramRow SuspectProgram(Suspect s) { return s == null || s.File == "" ? null : running.Find(x => s.File.Equals(x.Path, StringComparison.OrdinalIgnoreCase)); }

        /// Ayni program hem hassas bir yere dokunmus hem internete bagli mi
        bool Both(Suspect s) { return s.File != "" && susRows.Keys.Any(k => k.StartsWith(s.File + "|disk|", StringComparison.OrdinalIgnoreCase)) && susRows.ContainsKey(s.File + "|ag"); }

        void ShowSuspects()
        {
            int look = susRows.Values.Count(x => !x.Known && x.Level == 2);
            string title = "Şüpheli etkinlik" + (look == 0 ? "" : " (" + look + ")");
            if (tabs.TabPages[TabSuspect].Text != title) tabs.TabPages[TabSuspect].Text = title;
            if (tabs.SelectedIndex != TabSuspect) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Suspect s in susRows.Values)
                rows.Add(Grid.In(s.Known ? 2 : s.Level == 2 ? 0 : 1, Grid.Row(s.Key, s, s.Name, new Badge(s.Known ? "✓ Tanıyorsun" : s.Level == 2 ? "Şüpheli" : "Göz at", s.Known ? Tone.Idle : s.Level == 2 ? Tone.Bad : Tone.Warn),
                    s.Did, s.Target, Cell(s.Count, s.Count.ToString()), Cell(s.Last.Ticks, s.Last.ToString("HH:mm:ss")), s.File)));
            suspects.Show(rows);
            Describe();
        }

        string SuspectsText()
        {
            Suspect s = suspects.Selected as Suspect;
            ProgramRow p = SuspectProgram(s);
            susKnow.Enabled = s != null && s.File != "";
            susKnow.Text = s != null && s.Known ? "Artık tanımıyorum" : "Bunu tanıyorum";
            susClose.Enabled = p != null && Closer.Refuse(p, InfoOf(p)) == null;
            if (s != null)
                return s.Name + ": " + s.Did.ToLower(new System.Globalization.CultureInfo("tr-TR")) + ". " + s.Why + "." + (Both(s) ? " Aynı program hem hassas bir yere dokunmuş hem de internete bağlanmış; tanımıyorsan kapat, virüs taraması yap ve şifrelerini başka bir cihazdan değiştir." : "") +
                    "\n" + s.Target + (s.File == "" ? "\nBöyle programları yakalamak için \"Tarayıcı nöbeti\"ni aç: Windows adını kaydeder." : "\n" + s.File);
            string state = !susOn ? (susRows.Count > 0 ? "İzleme durdu. " : "") : "İzleniyor (" + (DateTime.Now - susSince).ToString(@"hh\:mm\:ss") + "): internet" + (DiskWatching ? " ve disk. " : ". Disk izlenmiyor, yönetici ister: \"Yönetici olarak aç\". ");
            return state + "Hassas yerleri açan yabancı programlar, imzasız programların internet bağlantıları, açılışa eklenenler ve dosyalarını topluca değiştirenler burada görünür.\n" +
                "Haber verir, engellemez. Yalnızca bu pencere açıkken izler; öncesini göstermez. \"Şüpheli\" kesin zararlı demek değildir, boş liste de kesin güvence değildir.";
        }

        void SuspectMenu(ContextMenuStrip m, Suspect s)
        {
            Item(m, s.Known ? "Artık tanımıyorum" : "Bunu tanıyorum", s.File != "", () => KnowSuspect(s));
            if (s.File != "") LocationItem(m, s.File);
            Item(m, "Bilgiyi kopyala", true, () => Copy(s.Name + "\t" + s.Did + "\t" + s.Target + "\t" + s.Why + "\t" + s.File));
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr p, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static string ProcessPath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // yalnizca sinirli bilgi
            if (h == IntPtr.Zero) return Marshal.GetLastWin32Error() == 87 ? "" : null; // 87: boyle bir surec yok
            try
            {
                StringBuilder b = new StringBuilder(1024);
                int n = b.Capacity;
                return QueryFullProcessImageName(h, 0, b, ref n) ? b.ToString() : null;
            }
            finally { CloseHandle(h); }
        }
    }
}
