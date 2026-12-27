// Güvenlik > "Güvenlik denetimi" (2.22): sifrelerin ve hesaplarin calinmasini kolaylastiran aciklari tek listede gosterir.
// Yalnizca okur, hicbir ayari degistirmez. Sifre, cerez ve oturum dosyalarini ACMAZ: yalnizca ayarlara, dosya adlarina ve programin kurulu olup olmadigina bakar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public enum Risk { Fix, Look, Hand, Good } // sira, listedeki bolum sirasidir

    public class AuditRow
    {
        public string Id = "", Name = "", Result = "", Advice = "", Text = "";
        public Risk Risk;
        public string Open;      // "Çözüme git": ayar sayfasi ya da internet adresi
        public int Tab = -1;     // ya da bu programin bir sayfasi
        public string File;      // bulunan dosya
        public bool Done;        // elle kontrol: kullanici "yaptim" dedi
    }

    public static class Audit
    {
        /// Testler sahte sonuc verir
        public static Func<List<AuditRow>> Fake;

        static AuditRow Row(string id, string name, Risk risk, string result, string advice, string text)
        {
            return new AuditRow { Id = id, Name = name, Risk = risk, Result = result, Advice = advice, Text = text };
        }

        /// Arka planda cagirin
        public static List<AuditRow> Read(List<Visit> visits, bool guardOn)
        {
            if (Fake != null) return Fake();
            List<AuditRow> all = new List<AuditRow>();
            Try(all, "Virüs koruması", () => Antivirus(all));
            Try(all, "Virüs taramasından muaf yerler", () => Exclusions(all));
            Try(all, "Yakalanmış zararlı yazılım", () => Caught(all));
            Try(all, "Güvenlik duvarı", () => Firewall(all));
            Try(all, "Yönetici onayı (UAC)", () => Uac(all));
            Try(all, "SmartScreen", () => SmartScreen(all));
            Try(all, "Otomatik Windows girişi", () => AutoLogon(all));
            Try(all, "Hesap şifreleri", () => Users(all));
            Try(all, "Disk şifreleme", () => Encryption(all));
            Try(all, "Güvenli önyükleme", () => SecureBoot(all));
            Try(all, "Vekil sunucu (proxy)", () => Proxy(all));
            Try(all, "Uzak Masaüstü", () => RemoteDesktop(all));
            Try(all, "Tarayıcılar", () => Browsers(all));
            Try(all, "Tarayıcı verisini açanlar", () => Watched(all, visits, guardOn));
            Try(all, "Düz yazılmış şifre dosyaları", () => PasswordFiles(all, Folders()));
            Try(all, "Hesaplar", () => Accounts2(all));
            return all;
        }

        /// "Bugün" sayfasi (Durum.cs): yalnizca koruma acik mi
        public static List<AuditRow> Quick()
        {
            List<AuditRow> all = new List<AuditRow>();
            Try(all, "Virüs koruması", () => Antivirus(all));
            Try(all, "Güvenlik duvarı", () => Firewall(all));
            return all;
        }

        /// Bir denetim okunamazsa otekiler surer; "sorun yok" sanilmasin diye satiri yazilir
        static void Try(List<AuditRow> all, string name, Action a)
        {
            try { a(); }
            catch (Exception e)
            {
                if (e is OutOfMemoryException) throw;
                all.Add(Row("okunamadi|" + name, name, Risk.Look, "Bakılamadı", "", "Bu denetim yapılamadı: " + e.Message.Trim()));
            }
        }

        static object Machine(string path, string name)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = b.OpenSubKey(path)) return k == null ? null : k.GetValue(name);
        }

        static object User(string path, string name) { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(path)) return k == null ? null : k.GetValue(name); }
        static bool Is(object v, int n) { return v is int && (int)v == n; }

        // ---- Windows ----
        const string DefenderScope = @"root\Microsoft\Windows\Defender";

        static void Antivirus(List<AuditRow> all)
        {
            // Baska bir antiviruse gecilmisse Defender kendini kapatir; bu acik degildir
            string other = "";
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct"))
                foreach (ManagementBaseObject o in s.Get())
                    using (o)
                    {
                        string n = Convert.ToString(o["displayName"]);
                        if ((Convert.ToInt64(o["productState"] ?? 0) & 0x1000) != 0 && n.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0) other = n;
                    }
            bool on = false, tamper = false;
            int age = 0;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(DefenderScope, "SELECT RealTimeProtectionEnabled, IsTamperProtected, AntivirusSignatureAge FROM MSFT_MpComputerStatus"))
                    foreach (ManagementBaseObject o in s.Get())
                        using (o)
                        {
                            on = Convert.ToBoolean(o["RealTimeProtectionEnabled"] ?? false);
                            tamper = Convert.ToBoolean(o["IsTamperProtected"] ?? false);
                            age = (int)Math.Min(int.MaxValue, Convert.ToInt64(o["AntivirusSignatureAge"] ?? 0));
                        }
            }
            catch (ManagementException) { if (other == "") throw; }
            AuditRow r;
            if (!on && other != "") r = Row("antivirus", "Virüs koruması", Risk.Good, other + " açık", "", "Bilgisayarı " + other + " koruyor. Güncel olduğuna kendi penceresinden bak.");
            else if (!on) r = Row("antivirus", "Virüs koruması", Risk.Fix, "Kapalı", "Gerçek zamanlı korumayı aç", "Şifre çalan programlara karşı en önemli koruma bu. Sen kapatmadıysan zararlı bir yazılım kapatmış olabilir; açtıktan sonra tam tarama yap.");
            else if (age > 7) r = Row("antivirus", "Virüs koruması", Risk.Fix, "Açık ama " + age + " gündür güncellenmemiş", "Koruma güncellemelerini denetle", "Eski tanımlar yeni zararlı yazılımları tanımaz.");
            else r = Row("antivirus", "Virüs koruması", Risk.Good, "Açık ve güncel", "", "Windows Güvenliği dosyaları açılırken denetliyor.");
            r.Open = "windowsdefender://threatsettings/";
            all.Add(r);
            if (!on) return;
            r = tamper ? Row("kurcalama", "Kurcalama koruması", Risk.Good, "Açık", "", "Zararlı yazılımlar virüs korumasını sessizce kapatamaz.")
                : Row("kurcalama", "Kurcalama koruması", Risk.Fix, "Kapalı", "\"Kurcalamaya Karşı Koruma\"yı aç", "Kapalıyken zararlı bir program virüs korumasını sana sormadan kapatabilir.");
            r.Open = "windowsdefender://threatsettings/";
            all.Add(r);
        }

        static void Exclusions(List<AuditRow> all)
        {
            List<string> found = new List<string>();
            bool hidden = false;
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(DefenderScope, "SELECT * FROM MSFT_MpPreference"))
                foreach (ManagementBaseObject o in s.Get())
                    using (o)
                        foreach (string p in new[] { "ExclusionPath", "ExclusionProcess", "ExclusionExtension" })
                            foreach (string x in o[p] as string[] ?? new string[0])
                                if (x.StartsWith("N/A", StringComparison.Ordinal)) hidden = true; else found.Add(x);
            AuditRow r;
            if (hidden) r = Row("istisna", "Virüs taramasından muaf yerler", Risk.Look, "Yönetici olmadan görünmez", "\"Yönetici olarak aç\" ile yeniden denetle", "Zararlı yazılımlar kendini bu listeye ekleyip taramadan kaçar. Windows listeyi yalnızca yöneticiye gösteriyor.");
            else if (found.Count > 0) r = Row("istisna", "Virüs taramasından muaf yerler", Risk.Look, found.Count + " yer taranmıyor", "Sen eklemediysen kaldır", "Taranmayan yerler: " + string.Join("; ", found.Take(6).ToArray()) + (found.Count > 6 ? "…" : "") + "\nZararlı yazılımlar kendini bu listeye ekleyip taramadan kaçar.");
            else r = Row("istisna", "Virüs taramasından muaf yerler", Risk.Good, "Yok", "", "Virüs taraması her yere bakıyor.");
            r.Open = "windowsdefender://exclusions/";
            all.Add(r);
        }

        /// Sifre calabilecek turler; istenmeyen program (PUA) ve kirma araci burada sayilmaz
        public static bool Steals(string name)
        {
            return new[] { "Trojan", "PWS", "Backdoor", "Spyware", "Ransom", "Behavior", "Virus", "Worm", "Exploit" }.Any(k => name.StartsWith(k, StringComparison.OrdinalIgnoreCase));
        }

        static void Caught(List<AuditRow> all)
        {
            List<Threat> t = Threats.Read().Where(x => Steals(x.Name)).ToList();
            Threats.Check(t);
            List<Threat> left = t.Where(x => x.Exists).ToList(), fresh = t.Where(x => (DateTime.Now - x.When).TotalDays <= 30).ToList();
            AuditRow r;
            if (left.Count > 0) r = Row("bulgu", "Yakalanmış zararlı yazılım", Risk.Fix, left.Count + " dosya hâlâ duruyor", "\"Virüs bulguları\"ndan bak, kaldır", "Virüs koruması bunları yakalamış ama dosyaları yerinde: " + string.Join(", ", left.Take(3).Select(x => x.Name).ToArray()) + ".");
            else if (fresh.Count > 0) r = Row("bulgu", "Yakalanmış zararlı yazılım", Risk.Look, "Son 30 günde " + fresh.Count + " bulgu", "O program çalıştıysa şifrelerini değiştir", "Yakalanıp temizlenmiş. Yine de o dosyayı çalıştırdıysan önemli şifrelerini değiştir ve hesaplarında \"tüm cihazlardan çıkış yap\"ı kullan.");
            else r = Row("bulgu", "Yakalanmış zararlı yazılım", Risk.Good, "Son 30 günde yok", "", "Virüs koruması son 30 günde şifre çalabilecek bir şey yakalamamış.");
            r.Tab = MainForm.TabDefender;
            all.Add(r);
        }

        static void Firewall(List<AuditRow> all)
        {
            dynamic p = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true));
            List<string> off = new List<string>();
            if (!(bool)p.FirewallEnabled(2)) off.Add("özel ağ");
            if (!(bool)p.FirewallEnabled(4)) off.Add("ortak ağ");
            System.Runtime.InteropServices.Marshal.ReleaseComObject(p);
            AuditRow r = off.Count == 0 ? Row("duvar", "Güvenlik duvarı", Risk.Good, "Açık", "", "Dışarıdan gelen bağlantılar izinsiz giremez.")
                : Row("duvar", "Güvenlik duvarı", Risk.Fix, "Kapalı: " + string.Join(", ", off.ToArray()), "Güvenlik duvarını aç", "Kapalıyken aynı ağdaki cihazlar bilgisayarına bağlanmayı deneyebilir. Başka bir güvenlik programının duvarını kullanıyorsan sorun değildir.");
            r.Open = "windowsdefender://network/";
            all.Add(r);
        }

        static void Uac(List<AuditRow> all)
        {
            const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
            bool off = Is(Machine(key, "EnableLUA"), 0), silent = Is(Machine(key, "ConsentPromptBehaviorAdmin"), 0);
            AuditRow r = off || silent ? Row("uac", "Yönetici onayı (UAC)", Risk.Fix, off ? "Kapalı" : "Sormadan izin veriyor", "Kaydırıcıyı en az üçüncü basamağa getir", "Bu haliyle her program sana sormadan yönetici olabilir ve bütün bilgisayara yerleşebilir.")
                : Row("uac", "Yönetici onayı (UAC)", Risk.Good, "Açık", "", "Programlar yönetici olmak için senden onay istiyor. Ne olduğunu bilmediğin onaya \"Evet\" deme.");
            r.Open = "UserAccountControlSettings.exe";
            all.Add(r);
        }

        static void SmartScreen(List<AuditRow> all)
        {
            bool off = "Off".Equals(Machine(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled") as string, StringComparison.OrdinalIgnoreCase) || Is(Machine(@"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen"), 0);
            AuditRow r = off ? Row("smartscreen", "İndirilen program denetimi (SmartScreen)", Risk.Fix, "Kapalı", "\"Uygulamaları ve dosyaları denetle\"yi aç", "Açıkken, internetten inen tanınmamış programları çalıştırmadan önce uyarır.")
                : Row("smartscreen", "İndirilen program denetimi (SmartScreen)", Risk.Good, "Açık", "", "Tanınmamış bir program çalıştırırken Windows uyarır.");
            r.Open = "windowsdefender://smartscreen/";
            all.Add(r);
        }

        static void AutoLogon(List<AuditRow> all)
        {
            const string key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
            bool auto = Convert.ToString(Machine(key, "AutoAdminLogon")) == "1", written;
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = b.OpenSubKey(key)) written = k != null && k.GetValueNames().Contains("DefaultPassword", StringComparer.OrdinalIgnoreCase); // yalnizca var mi; degeri okunmaz
            if (written) all.Add(Row("otogiris", "Otomatik Windows girişi", Risk.Fix, "Windows şifren düz yazıyla kayıtlı", "Otomatik girişi kapat, sonra şifreni değiştir", "Kayıt defterinde (Winlogon, DefaultPassword) şifren açık duruyor; bilgisayardaki her program okuyabilir. Kapatmak için netplwiz penceresini kullan."));
            else if (auto) all.Add(Row("otogiris", "Otomatik Windows girişi", Risk.Look, "Şifre sormadan açılıyor", "Bilgisayara başkası erişebiliyorsa kapat", "Bilgisayarı açan herkes oturumuna, açık hesaplarına ve kayıtlı şifrelerine ulaşır."));
            else all.Add(Row("otogiris", "Otomatik Windows girişi", Risk.Good, "Kapalı", "", "Windows açılırken giriş istiyor."));
            all[all.Count - 1].Open = "netplwiz.exe";
        }

        static void Users(List<AuditRow> all)
        {
            List<Account> bad = Accounts.Read().Where(a => a.Warnings().Count > 0).ToList();
            AuditRow r = bad.Count == 0 ? Row("hesap", "Windows hesapları", Risk.Good, "Sorun yok", "", "Şifresiz, gizli ya da misafir hesap açık değil.")
                : Row("hesap", "Windows hesapları", Risk.Look, bad.Count + " hesaba bak", "\"Kullanıcı hesapları\"ndan bak", string.Join("\n", bad.Take(3).Select(a => a.Name + ": " + string.Join("; ", a.Warnings().ToArray())).ToArray()));
            r.Tab = MainForm.TabAccounts;
            all.Add(r);
        }

        static void Encryption(List<AuditRow> all)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true));
            object v = shell.NameSpace(Path.GetPathRoot(Environment.SystemDirectory)).Self.ExtendedProperty("System.Volume.BitLockerProtection");
            System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            int s = v == null ? 0 : Convert.ToInt32(v); // 1 acik, 2 kapali, 3 sifreleniyor, 4 cozuluyor, 5 askida, 6 kilitli
            AuditRow r = s == 1 || s == 3 || s == 6 ? Row("disk", "Disk şifreleme", Risk.Good, s == 3 ? "Şifreleniyor" : "Açık", "", "Bilgisayar çalınsa da diskindeki dosyalar okunamaz. Kurtarma anahtarını sakladığından emin ol.")
                : Row("disk", "Disk şifreleme", Risk.Look, s == 5 ? "Askıya alınmış" : "Kapalı", "Bilgisayarı dışarı taşıyorsan düşün", "Kapalıyken bilgisayarı ya da diskini eline geçiren biri dosyalarını okuyabilir. Evde duran bilgisayarda acil değildir. Açarsan kurtarma anahtarını mutlaka sakla: kaybolursa dosyaların geri gelmez.");
            r.Open = "ms-settings:deviceencryption";
            all.Add(r);
        }

        static void SecureBoot(List<AuditRow> all)
        {
            object v = Machine(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
            AuditRow r = Is(v, 1) ? Row("onyukleme", "Güvenli önyükleme", Risk.Good, "Açık", "", "Windows'tan önce başlayan gizli yazılımlar engelleniyor.")
                : Row("onyukleme", "Güvenli önyükleme", Risk.Look, v == null ? "Desteklenmiyor ya da kapalı" : "Kapalı", "Acil değil; BIOS ayarından açılır", "Windows'tan önce başlayan yazılımları engeller. BIOS ayarını bilmeden değiştirme: bazı bilgisayarlar açılmayabilir.");
            r.Open = "windowsdefender://devicesecurity/";
            all.Add(r);
        }

        static void Proxy(List<AuditRow> all)
        {
            const string key = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
            string server = Is(User(key, "ProxyEnable"), 1) ? Convert.ToString(User(key, "ProxyServer")) : "", script = Convert.ToString(User(key, "AutoConfigURL"));
            string set = server != "" ? server : script;
            AuditRow r = set == "" ? Row("proxy", "Vekil sunucu (proxy)", Risk.Good, "Yok", "", "İnternet trafiğin başka bir sunucudan geçirilmiyor.")
                : Row("proxy", "Vekil sunucu (proxy)", Risk.Look, "Ayarlı: " + set, "Sen ya da VPN programın ayarlamadıysa kapat", "Tarayıcı trafiğin bu adresten geçiyor. Bazı zararlı yazılımlar trafiği izlemek için bunu ayarlar.");
            r.Open = "ms-settings:network-proxy";
            all.Add(r);
        }

        static void RemoteDesktop(List<AuditRow> all)
        {
            bool on = Is(Machine(@"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections"), 0);
            AuditRow r = on ? Row("uzak", "Uzak Masaüstü", Risk.Look, "Açık", "Kullanmıyorsan \"Uzaktan erişim\"den kapat", "Windows şifreni bilen biri bu bilgisayara başka yerden bağlanabilir.")
                : Row("uzak", "Uzak Masaüstü", Risk.Good, "Kapalı", "", "Windows'un uzaktan bağlanma özelliği kapalı. AnyDesk gibi programlar için \"Uzaktan erişim\" sayfasına bak.");
            r.Tab = MainForm.TabRemote;
            all.Add(r);
        }

        // ---- Tarayicilar ----
        static readonly Regex savingOff = new Regex("\"credentials_enable_service\"\\s*:\\s*false"), safeOff = new Regex("\"safebrowsing\"\\s*:\\s*\\{[^{}]*\"enabled\"\\s*:\\s*false");
        public static bool SavesPasswords(string preferences) { return !savingOff.IsMatch(preferences); } // Chromium'da hic yazilmamissa aciktir
        public static bool SafeBrowsingOff(string preferences) { return safeOff.IsMatch(preferences); }

        /// Yalnizca ayar dosyasi (Preferences) okunur; sifre ve cerez dosyalari acilmaz
        static void Browsers(List<AuditRow> all)
        {
            foreach (Extensions.Browser b in Extensions.Browsers())
            {
                if (!Directory.Exists(b.Folder)) continue;
                bool any = false, saves = false, unsafeSites = false;
                foreach (string d in Directory.GetDirectories(b.Folder))
                {
                    string n = Path.GetFileName(d), f = d + @"\Preferences";
                    if (n == "System Profile" || n == "Guest Profile" || !System.IO.File.Exists(f)) continue;
                    string text;
                    using (StreamReader r = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8)) text = r.ReadToEnd();
                    any = true;
                    saves |= SavesPasswords(text);
                    unsafeSites |= SafeBrowsingOff(text);
                }
                if (!any) continue;
                if (unsafeSites) all.Add(Row("guvenli|" + b.Name, b.Name + ": zararlı site koruması", Risk.Fix, "Kapalı", b.Name + " ayarları > Gizlilik ve güvenlik'ten aç", "Sahte giriş sayfalarına ve zararlı indirmelere karşı uyarır. Şifreler en çok sahte sayfalarla çalınır."));
                all.Add(saves ? Row("sifre|" + b.Name, b.Name + ": şifre kaydetme", Risk.Look, "Açık", "Önemli hesaplar için şifre yöneticisi düşün", b.Name + " şifre kaydetmeyi teklif ediyor. Kayıtlı şifreler dosyada şifreli durur ama senin hesabınla çalışan zararlı bir program onları ele geçirmeyi deneyebilir. Bankayı ve e-postanı burada saklama ya da ana parolalı bir şifre yöneticisi kullan.\nKapatmak için: " + b.Name + " ayarları > Şifreler.")
                    : Row("sifre|" + b.Name, b.Name + ": şifre kaydetme", Risk.Good, "Kapalı", "", b.Name + " yeni şifre kaydetmiyor. Önceden kaydettiklerin varsa ayarlarındaki şifre listesinde durur."));
            }
        }

        static void Watched(List<AuditRow> all, List<Visit> visits, bool on)
        {
            List<Visit> odd = visits.Where(v => !v.Approved && !Guard.IsOwner(v.Program, v.Browser)).ToList();
            AuditRow r;
            if (odd.Count > 0) r = Row("nobet", "Tarayıcı verini açan programlar", Risk.Look, odd.Count + " program", "\"Tarayıcı nöbeti\"nden bak", "Şifre ya da oturum dosyalarını açan: " + string.Join(", ", odd.Take(5).Select(v => v.Name).Distinct().ToArray()) + ". Antivirüs ve yedekleme programları da açar; tanımadığın varsa araştır.");
            else if (!on) r = Row("nobet", "Tarayıcı verini açan programlar", Risk.Look, "İzlenmiyor", "İstersen \"Tarayıcı nöbeti\"ni başlat", "Nöbet açıkken Windows, şifre ve oturum dosyalarını hangi programın açtığını kaydeder. Arka planda program çalıştırmaz.");
            else r = Row("nobet", "Tarayıcı verini açan programlar", Risk.Good, "Yabancı program görülmedi", "", "Nöbet açık; tanımadığın bir program şifre ya da oturum dosyalarını açmamış.");
            r.Tab = MainForm.TabGuard;
            all.Add(r);
        }

        // ---- Duz yazilmis sifre dosyalari ----
        static readonly HashSet<string> types = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt", ".doc", ".docx", ".xls", ".xlsx", ".csv", ".rtf", ".odt", ".md", ".pdf", ".json", ".html", ".png", ".jpg", ".jpeg" };
        static readonly Regex words = new Regex(@"((sifre|parola)(ler|lar)?(i|im|imiz|m|si)?|passwords?|passwd|(recovery|backup)[ _-]?codes?|kurtarma[ _-]?kod(u|lari)|seed[ _-]?phrase)(?![a-z])");

        static string Plain(string s)
        {
            return s.Replace('İ', 'i').Replace('I', 'i').ToLowerInvariant().Replace('ı', 'i').Replace('ş', 's').Replace('ç', 'c').Replace('ğ', 'g').Replace('ö', 'o').Replace('ü', 'u');
        }

        /// Yalnizca ada bakar
        public static bool LooksLikePasswords(string file) { return types.Contains(Path.GetExtension(file)) && words.IsMatch(Plain(Path.GetFileNameWithoutExtension(file))); }

        public static IEnumerable<string> Folders()
        {
            return new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + @"\Downloads" }
                .Where(d => d != "" && Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        const int Deepest = 5, Most = 60000;

        public static List<string> Find(IEnumerable<string> folders, out bool complete)
        {
            List<string> found = new List<string>();
            Queue<KeyValuePair<string, int>> todo = new Queue<KeyValuePair<string, int>>(folders.Select(f => new KeyValuePair<string, int>(f, 0)));
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int count = 0;
            complete = true;
            while (todo.Count > 0)
            {
                KeyValuePair<string, int> d = todo.Dequeue();
                if (!seen.Add(d.Key)) continue;
                try
                {
                    foreach (FileSystemInfo x in new DirectoryInfo(d.Key).EnumerateFileSystemInfos())
                    {
                        if (++count > Most) { complete = false; return found; }
                        FileInfo f = x as FileInfo;
                        if (f != null) { if (LooksLikePasswords(f.Name) && f.Length > 0) found.Add(f.FullName); continue; }
                        // Baglantinin (junction) icine girilmez; kod klasorleri sifre notu degildir
                        if ((x.Attributes & FileAttributes.ReparsePoint) != 0 || x.Name.StartsWith(".") || x.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)) continue;
                        if (d.Value < Deepest) todo.Enqueue(new KeyValuePair<string, int>(x.FullName, d.Value + 1)); else complete = false;
                    }
                }
                catch (UnauthorizedAccessException) { complete = false; }
                catch (IOException) { complete = false; }
            }
            return found;
        }

        public static void PasswordFiles(List<AuditRow> all, IEnumerable<string> folders)
        {
            bool complete;
            List<string> found = Find(folders, out complete);
            foreach (string f in found.Take(50))
            {
                AuditRow r = Row("dosya|" + f, "Şifre dosyası olabilir: " + Path.GetFileName(f), Risk.Fix, "Adı şifre içeriyor", "Şifre yöneticisine taşı, sonra sil", f + "\nDosyanın içine bakılmadı, yalnızca adından anlaşıldı. İçinde gerçekten şifre varsa bilgisayardaki her program okuyabilir. Silince Geri Dönüşüm Kutusu'nu da boşalt.");
                r.File = f;
                all.Add(r);
            }
            if (found.Count > 50) all.Add(Row("dosya-cok", "Şifre dosyası olabilir", Risk.Fix, (found.Count - 50) + " dosya daha", "Önce yukarıdakileri temizle", "Liste uzamasın diye ilk 50 dosya gösterildi."));
            if (found.Count == 0) all.Add(Row("dosya", "Düz yazılmış şifre dosyaları", Risk.Good, "Bulunmadı", "", "Masaüstü, Belgeler ve İndirilenler'de adında \"şifre\", \"parola\" ya da \"password\" geçen belge yok." + (complete ? "" : " Çok derin ya da açılamayan klasörlere bakılmadı.") + "\nBaşka adla kaydettiğin bir şifre notu varsa program bunu bilemez."));
        }

        // ---- Hesaplar: iki adimli dogrulama bilgisayardan gorunmez, kullanici kendisi bakar ----
        static bool Key(string path)
        {
            foreach (RegistryView v in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                foreach (RegistryHive h in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    using (RegistryKey b = RegistryKey.OpenBaseKey(h, v)) using (RegistryKey k = b.OpenSubKey(path)) if (k != null) return true;
            return false;
        }

        static void Accounts2(List<AuditRow> all)
        {
            string local = Extensions.Local, common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            Hand(all, "E-posta (Google)", true, "https://myaccount.google.com/security", "En önemli hesabın e-postan: onu ele geçiren, diğer bütün şifrelerini sıfırlayabilir. Gmail kullanmıyorsan kendi e-postanın güvenlik ayarlarına bak.");
            Hand(all, "Microsoft hesabı", true, "https://account.microsoft.com/security", "Microsoft hesabı kullanmıyorsan \"Yaptım\" diyerek geç.");
            Hand(all, "Steam", Key(@"Software\Valve\Steam"), "https://store.steampowered.com/twofactor/manage", "Telefondaki Steam uygulamasından Steam Guard'ı aç.");
            Hand(all, "Ubisoft", Key(@"SOFTWARE\Ubisoft\Launcher"), "https://account.ubisoft.com/", "Hesap güvenliği bölümünden iki adımlı doğrulamayı aç.");
            Hand(all, "Epic Games", Key(@"SOFTWARE\Epic Games\EpicGamesLauncher") || Directory.Exists(local + @"\EpicGamesLauncher"), "https://www.epicgames.com/account/password", "Şifre ve güvenlik sayfasından iki adımlı doğrulamayı aç.");
            Hand(all, "EA", Key(@"SOFTWARE\Electronic Arts\EA Desktop"), "https://myaccount.ea.com/", "Güvenlik bölümünden giriş doğrulamasını aç.");
            Hand(all, "Battle.net", Directory.Exists(common + @"\Battle.net"), "https://account.battle.net/security", "Güvenlik sayfasından doğrulayıcıyı aç.");
            Hand(all, "Riot Games", Directory.Exists(common + @"\Riot Games"), "https://account.riotgames.com/", "Hesap sayfasından iki adımlı doğrulamayı aç.");
            Hand(all, "Discord", Directory.Exists(local + @"\Discord"), "https://discord.com/channels/@me", "Discord'da Kullanıcı Ayarları > Hesabım'dan iki adımlı doğrulamayı aç.");
        }

        static void Hand(List<AuditRow> all, string name, bool here, string link, string text)
        {
            if (!here) return;
            AuditRow r = Row("2fa|" + name, name + ": iki adımlı doğrulama", Risk.Hand, "Sen kontrol et", "Aç, sonra \"Yaptım\" de", text + "\nAçıksa şifren çalınsa da hesabına girilemez. Program bunu göremez; kendin bakıp \"Yaptım\" dersin.");
            r.Open = link;
            all.Add(r);
        }

        // ---- "Yaptım" isaretleri ----
        public static HashSet<string> LoadDone(string file)
        {
            HashSet<string> d = new HashSet<string>();
            try { if (System.IO.File.Exists(file)) d.UnionWith(System.IO.File.ReadAllLines(file, Encoding.UTF8).Where(x => x != "")); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return d;
        }
    }

    public partial class MainForm
    {
        readonly Grid audit = new Grid(0, false, "Denetim", 330, "Sonuç", 250, "Ne yapmalı", 380);
        List<AuditRow> auditList;
        HashSet<string> auditDone = new HashSet<string>();
        Button auditRefresh, auditGo, auditMark;
        string auditFile;
        bool auditBusy;

        void SetupAudit(string folder)
        {
            auditFile = Path.Combine(folder, "denetim.txt");
            auditDone = Audit.LoadDone(auditFile);
            audit.Sections = new[] { new Section("Düzelt: açık var", Tone.Bad), new Section("Göz at", Tone.Warn), new Section("Kendin kontrol et: program göremez", Tone.Idle), new Section("Sorun yok", Tone.Good) };
            audit.Empty = "Sayfa açılınca denetlenir…";
            audit.Near("Sonuç");
            auditGo = Tool("Çözüme git", () => GoAudit(audit.Selected as AuditRow));
            auditMark = Tool("Yaptım", () => MarkAudit(audit.Selected as AuditRow));
            auditRefresh = Tool("Yeniden denetle", LoadAudit);
            AddTab(TabAudit, "Güvenlik denetimi", audit, auditGo, auditMark, auditRefresh);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabAudit && auditList == null && !auditBusy) LoadAudit(); };
        }

        public bool AuditLoaded { get { return auditList != null && !auditBusy; } }

        void LoadAudit()
        {
            if (auditBusy) return;
            auditBusy = true;
            auditRefresh.Enabled = false;
            audit.Empty = "Denetleniyor…";
            Describe();
            List<AuditRow> got = null;
            List<Visit> visits = new List<Visit>(guard.Visits.Values);
            bool on = guard.On;
            Background(() => { got = Audit.Read(visits, on); }, () =>
            {
                auditBusy = false;
                auditRefresh.Enabled = true;
                auditList = got ?? new List<AuditRow>();
                audit.Empty = "Denetlenemedi.";
                ShowAudit();
            });
        }

        void ShowAudit()
        {
            if (auditList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (AuditRow r in auditList)
            {
                r.Done = r.Risk == Risk.Hand && auditDone.Contains(r.Id);
                Risk k = r.Done ? Risk.Good : r.Risk;
                Tone tone = k == Risk.Fix ? Tone.Bad : k == Risk.Look ? Tone.Warn : k == Risk.Good ? Tone.Good : Tone.Idle;
                rows.Add(Grid.In((int)k, Grid.Row("d|" + r.Id, r, r.Name, new Badge(r.Done ? "Yaptım dedin" : r.Result, tone), r.Done ? "" : r.Advice)));
            }
            audit.Show(rows);
            Describe();
        }

        void GoAudit(AuditRow r)
        {
            if (r == null) return;
            if (r.File != null) OpenProgram("explorer.exe", "/select,\"" + r.File + "\"");
            else if (r.Tab >= 0) SelectTab(r.Tab);
            else if (r.Open != null) OpenProgram(r.Open, "");
        }

        void MarkAudit(AuditRow r)
        {
            if (r == null || r.Risk != Risk.Hand) return;
            HashSet<string> next = new HashSet<string>(auditDone);
            if (!next.Remove(r.Id)) next.Add(r.Id);
            Directory.CreateDirectory(Path.GetDirectoryName(auditFile));
            File.WriteAllLines(auditFile, next.ToArray(), Encoding.UTF8);
            auditDone = next;
            ShowAudit();
        }

        string AuditText()
        {
            AuditRow r = audit.Selected as AuditRow;
            auditGo.Enabled = r != null && (r.File != null || r.Tab >= 0 || r.Open != null);
            auditGo.Text = r != null && r.File != null ? "Klasörde göster" : "Çözüme git";
            auditMark.Enabled = r != null && r.Risk == Risk.Hand;
            auditMark.Text = r != null && r.Done ? "Yapmadım" : "Yaptım";
            if (r != null) return r.Text;
            if (auditBusy || auditList == null) return "Denetleniyor… Birkaç saniye sürebilir.";
            int fix = auditList.Count(x => x.Risk == Risk.Fix), look = auditList.Count(x => x.Risk == Risk.Look), hand = auditList.Count(x => x.Risk == Risk.Hand && !x.Done);
            return (fix > 0 ? fix + " şeyi düzeltmen gerekiyor" : "✓ Acil bir açık bulunmadı") + (look > 0 ? ", " + look + " şeye göz at" : "") + (hand > 0 ? ", " + hand + " hesabı kendin kontrol et" : "") + ". Satırı seçince nedeni yazılır.\n" +
                "Bu sayfa yalnızca okur; şifrelerini, çerezlerini ve dosyalarının içini açmaz. Bilinen açıklara bakar; hepsi yeşil olsa da kesin güvence değildir.";
        }

        void AuditMenu(ContextMenuStrip m, AuditRow r)
        {
            if (r.File != null) LocationItem(m, r.File);
            else if (r.Tab >= 0 || r.Open != null) Item(m, "Çözüme git", true, () => GoAudit(r));
            if (r.Risk == Risk.Hand) Item(m, r.Done ? "Yapmadım" : "Yaptım", true, () => MarkAudit(r));
            Item(m, "Bilgiyi kopyala", true, () => Copy(r.Name + ": " + r.Result + "\r\n" + r.Text));
        }
    }
}
