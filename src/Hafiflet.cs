// Windows'u hafifleten ayarlar. Hicbir sey kaldirilmaz ya da silinmez.
// Kapatmadan once her degerin asli saklanir; "Tekrar ac" ayni degeri (hic yoksa yoklugunu) geri getirir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class RegValue
    {
        public string Hive, Path, Name;
        public object Off, On; // On: Windows'un kendi hali; null ise deger hic yoktur

        public RegistryKey Root { get { return Hive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine; } }
        public object Now { get { using (RegistryKey k = Root.OpenSubKey(Path)) return k == null ? null : k.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames); } }
        public bool IsOff { get { return Off.Equals(Now); } }
    }

    public class Tweak
    {
        public string Id, Name, Group, Text, Gain, ServiceOn;
        public string[] Services;   // birden coksa: baskasina bagimli olan once yazilir
        public bool Recommended, AfterLogin;
        public bool Remote;         // "Uzaktan erisim" sekmesinde gosterilir
        public bool RemoteOnly;     // yalnizca orada
        public bool OffByDefault;   // Windows'ta kapali gelir: biz kapatmadiysak buradan acilmaz
        public List<RegValue> Values = new List<RegValue>();

        public bool NeedsAdmin { get { return Services != null || Values.Exists(v => v.Hive == "HKLM" || v.Path.StartsWith(@"Software\Policies\", StringComparison.OrdinalIgnoreCase)); } }
        public Tweak Set(string hive, string path, string name, object off, object on) { Values.Add(new RegValue { Hive = hive, Path = path, Name = name, Off = off, On = on }); return this; }
    }

    /// Servislere erisim; testler gercek servislere dokunmasin diye degistirilebilir
    public class ServiceAccess
    {
        public virtual string Read(string name) { return new WindowsStore().Read(Kind.Servis, name); }
        public virtual void Write(string name, string state) { WindowsStore.WriteService(name, state); }
        public virtual bool Running(string name) { return WindowsStore.ServiceRunning(name); }
        public virtual void Stop(string name) { WindowsStore.StopService(name); }
        public virtual void Start(string name) { WindowsStore.StartService(name); }
    }

    public static class Tweaks
    {
        public static ServiceAccess Services = new ServiceAccess();
        // Testler gercek dosyaya dokunmasin diye degistirilebilir
        public static string OriginalsFile = Path.Combine(Watch.Folder, "asil-ayarlar.txt");
        const string Current = @"Software\Microsoft\Windows\CurrentVersion\", Background = Current + @"BackgroundAccessApplications\";
        const string Performance = "Performans", Startup = "Arka plan", Ads = "Reklam ve öneri", Data = "Veri gönderme", Look = "Görünüm", Safety = "Güvenlik", App = "Mağaza uygulaması";

        /// Servis durdurma ve baslatma uzun surebilir; pencere donmasin diye arkaya verilir
        public static Action<Action> Slow = a => a();
        static bool keep;

        /// Windows geri acmissa: yeniden kapatir, ilk sakladigimiz asil deger korunur
        public static void CloseAgain(Tweak t, WindowsStore store)
        {
            keep = true;
            try { Write(t, States.Kapali, store); }
            finally { keep = false; }
            if (Read(t, store) != States.Kapali) throw new InvalidOperationException("Windows değişikliği kabul etmedi.");
        }

        static List<Tweak> all;
        public static List<Tweak> All { get { return all ?? (all = Build()); } }
        public static Tweak Find(string id) { return All.Find(t => t.Id == id); }

        static Tweak T(string id, string group, string name, bool recommended, bool afterLogin, string gain, string text)
        {
            return new Tweak { Id = id, Group = group, Name = name, Recommended = recommended, AfterLogin = afterLogin, Gain = gain, Text = text };
        }

        static List<Tweak> Build()
        {
            List<Tweak> l = new List<Tweak>();
            l.Add(T("oyun-kaydi", Performance, "Oyunları arka planda kaydetme", true, true, "İşlemci, ekran kartı", "Xbox Game Bar'ın oyun görüntüsü kaydetmesini kapatır. Kapalıyken Windows'un kendi oyun kaydı çalışmaz; başka kayıt programları etkilenmez.")
                .Set("HKCU", @"System\GameConfigStore", "GameDVR_Enabled", 0, 1).Set("HKCU", Current + "GameDVR", "AppCaptureEnabled", 0, null));
            if (Build10() >= 22000) l.Add(T("widget", Performance, "Widget'lar (haber ve hava durumu paneli)", false, true, "Bellek", "Görev çubuğundaki widget panelini kapatır. Hava durumu ve haber paneli görünmez.")
                .Set("HKLM", @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, null));
            l.Add(T("edge", Startup, "Edge'in arka planda hazır beklemesi", true, true, "Bellek", "Edge'in sen açmadan başlamasını ve kapattıktan sonra açık kalmasını engeller. Edge çalışmaya devam eder, ilk açılışı biraz yavaşlayabilir. Edge ayarlarında \"kuruluşunuz yönetiyor\" yazar; bu normaldir.")
                .Set("HKLM", @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0, null).Set("HKLM", @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0, null));
            if (HasChrome()) l.Add(T("chrome", Startup, "Chrome'un kapandıktan sonra açık kalması", false, true, "Bellek", "Chrome pencereleri kapanınca eklentilerin arka planda çalışmasını engeller. Chrome kapalıyken site bildirimi gelmez. Chrome ayarlarında \"kuruluşunuz yönetiyor\" yazar; bu normaldir.")
                .Set("HKLM", @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled", 0, null));
            l.Add(T("guncelleme-paylasma", Startup, "Güncellemeleri başka bilgisayarlarla paylaşma", true, false, "İnternet", "Windows güncellemelerini başka bilgisayarlara yüklemeyi durdurur. Güncellemeler gelmeye devam eder.")
                .Set("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0, null));
            Tweak ads = T("oneriler", Ads, "Windows önerileri ve kendiliğinden kurulan uygulamalar", true, false, "Disk, internet", "Başlat menüsü ve ayarlardaki tanıtımları, ipuçlarını ve Windows'un sormadan uygulama kurmasını kapatır.");
            foreach (string n in new[] { "SilentInstalledAppsEnabled", "SystemPaneSuggestionsEnabled", "SoftLandingEnabled", "SubscribedContent-338389Enabled" }) ads.Set("HKCU", Current + "ContentDeliveryManager", n, 0, 1);
            l.Add(ads);
            l.Add(T("reklam-kimligi", Ads, "Reklam kimliği", true, false, "Gizlilik", "Uygulamaların sana özel reklam göstermek için kullandığı kimliği kapatır.").Set("HKCU", Current + "AdvertisingInfo", "Enabled", 0, 1));
            l.Add(T("arama-web", Ads, "Başlat aramasında internet sonuçları", true, true, "Hız, internet", "Başlat menüsünde arama yalnızca bilgisayarında yapılır; Bing sonuçları çıkmaz.").Set("HKCU", @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, null));
            l.Add(T("arama-resim", Ads, "Arama kutusundaki günün resmi", true, true, "İnternet", "Arama kutusundaki resim ve tanıtımları kapatır.").Set("HKCU", Current + "SearchSettings", "IsDynamicSearchBoxEnabled", 0, 1));
            l.Add(T("saydamlik", Look, "Saydamlık", false, false, "Ekran kartı", "Pencere ve menülerdeki saydam görünümü kapatır; renkler düz görünür.").Set("HKCU", Current + @"Themes\Personalize", "EnableTransparency", 0, 1));
            l.Add(T("animasyon", Look, "Pencere ve görev çubuğu animasyonları", false, true, "Ekran kartı", "Pencereler kayarak değil, birden açılır. Zayıf bilgisayar daha hızlı hissettirir.")
                .Set("HKCU", @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", "1").Set("HKCU", Current + @"Explorer\Advanced", "TaskbarAnimations", 0, 1));

            l.Add(Srv("DiagTrack", Data, "Kullanım verisi gönderme servisi", true, "İşlemci, internet", "Windows'un kullanım verilerini Microsoft'a gönderen servisi kapatır. Windows'un çalışması ve güncellemeler etkilenmez.", States.Otomatik));
            l.Add(Srv("MapsBroker", Startup, "Çevrimdışı harita servisi", true, "Az", "İndirilmiş haritaları güncelleyen servis. Windows Haritalar'ı çevrimdışı kullanmıyorsan gerekmez.", States.Gecikmeli));
            l.Add(Srv("Spooler", Startup, "Yazdırma servisi", false, "Az bellek", "Kapalıyken yazıcı kullanılamaz, PDF olarak yazdırma da çalışmaz. Yazdıracağın zaman tekrar aç.", States.Otomatik));
            l.Add(Srv("WSearch", Performance, "Dosya arama dizini", false, "Disk, işlemci", "Dosyaların içeriğini önceden tarayan servis. Kapalıyken dosya araması çalışır ama yavaşlar; Outlook araması eksik kalabilir.", States.Gecikmeli));

            Tweak rdp = T("uzak-masaustu", Safety, "Uzak Masaüstü (bilgisayarına uzaktan bağlanma)", false, false, "Güvenlik", "Şifreni bilen birinin bu bilgisayara başka bir yerden bağlanmasını engeller. Windows'ta normalde kapalıdır. Bu bilgisayara uzaktan bağlanıyorsan açık bırak. Chrome Uzaktan Masaüstü ve AnyDesk gibi programları etkilemez.")
                .Set("HKLM", @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections", 1, 0);
            rdp.OffByDefault = rdp.Remote = true;
            l.Add(rdp);
            Tweak help = T("uzaktan-yardim", Safety, "Uzaktan Yardım (davetle ekran paylaşma)", false, false, "Güvenlik", "Birini davet ederek ekranını göstermeni sağlayan eski Windows özelliği. Kapatınca davet gönderemezsin; Hızlı Yardım uygulaması etkilenmez.")
                .Set("HKLM", @"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", 0, 1);
            help.Remote = true;
            l.Add(help);
            AddRemote(l, "sshd", "SSH sunucusu", "Bu bilgisayara ağdan komut satırıyla bağlanmayı sağlar. Bilerek kurmadıysan kapat.", States.Elle);
            AddRemote(l, "WinRM", "Windows Uzaktan Yönetim (WinRM)", "Bu bilgisayarın ağdan yönetilmesini sağlar. Ev bilgisayarında gerekmez.", States.Elle);
            AddRemote(l, "RemoteRegistry", "Uzak Kayıt Defteri", "Windows ayarlarının ağdan değiştirilmesini sağlar. Ev bilgisayarında gerekmez.", States.Elle);
            l.Add(Srv("InventorySvc", Data, "Program ve uyumluluk bilgisi toplama", true, "Disk, işlemci", "Kurulu programların listesini ve uyumluluk bilgisini toplayan servis. Programların çalışması etkilenmez.", States.Gecikmeli));
            l.Add(Srv("WSAIFabricSvc", Startup, "Windows yapay zekâ bileşenleri", false, "Bellek", "Windows'un kendi yapay zekâ özellikleri için çalışan servis. Kapalıyken bu özelliklerin bazıları çalışmaz; tarayıcıdaki yapay zekâ siteleri etkilenmez.", States.Otomatik));
            l.Add(Srv("PhoneSvc", Startup, "Telefon hizmeti", false, "Az", "Bilgisayardan telefon araması yapmak için kullanılır. Kapalıyken Telefon Bağlantısı ile arama çalışmayabilir.", States.Elle));
            l.Add(Srv("lfsvc", Data, "Konum hizmeti", false, "Gizlilik", "Kapalıyken uygulamalar bilgisayarın yerini öğrenemez; hava durumu ve haritalar yerini bulamaz, \"Cihazımı bul\" çalışmaz.", States.Elle));
            l.Add(Srv("SysMain", Performance, "Programları önceden belleğe yükleme (SysMain)", false, "Bellek, disk", "Sık kullandığın programları hızlı açılsın diye önceden yükler. Kapatınca bellek boşalabilir ama programlar daha yavaş açılabilir. Birkaç gün dene, yavaşlarsa geri aç.", States.Otomatik));
            Tweak find = Srv("FDResPub", Startup, "Ağdaki cihazları bulma", false, "Az, gizlilik", "Bilgisayarını ağda duyuran ve ağdaki cihazları arayan 5 servisi birlikte kapatır. Kapalıyken ağdaki TV, yazıcı ve bilgisayarlar görünmeyebilir. İnternet etkilenmez.", States.Elle);
            find.Id = "ag-kesfi";
            find.Services = new[] { "FDResPub", "NcdAutoSetup", "fdPHost", "upnphost", "SSDPSRV" };
            l.Add(find);

            AddApp(l, "Microsoft.BingNews_8wekyb3d8bbwe", "Haberler", true, "");
            AddApp(l, "Microsoft.BingWeather_8wekyb3d8bbwe", "Hava Durumu", true, "");
            AddApp(l, "Clipchamp.Clipchamp_yxz26nhyzhsrt", "Clipchamp", true, "");
            AddApp(l, "Microsoft.GetHelp_8wekyb3d8bbwe", "Yardım Al", true, "");
            AddApp(l, "Microsoft.WindowsFeedbackHub_8wekyb3d8bbwe", "Geri Bildirim Merkezi", true, "");
            AddApp(l, "Microsoft.PowerAutomateDesktop_8wekyb3d8bbwe", "Power Automate", true, "");
            AddApp(l, "Microsoft.Todos_8wekyb3d8bbwe", "Microsoft To Do", false, " Hatırlatmaları gelmeyebilir.");
            AddApp(l, "Microsoft.YourPhone_8wekyb3d8bbwe", "Telefon Bağlantısı", false, " Uygulama kapalıyken telefonunun bildirimleri bilgisayara gelmez.");
            AddApp(l, "SpotifyAB.SpotifyMusic_zpdnekdrzrea0", "Spotify", false, " Müzik simge durumundayken kesilirse tekrar aç.");
            AddApp(l, "5319275A.WhatsAppDesktop_cv1g1gvanyjgm", "WhatsApp", false, " Uygulama kapalıyken mesaj bildirimi gelmez.");
            return l;
        }

        static Tweak Srv(string service, string group, string name, bool recommended, string gain, string text, string on)
        {
            Tweak t = T("servis-" + service, group, name, recommended, false, gain, text);
            t.Services = new[] { service }; t.ServiceOn = on;
            return t;
        }

        static void AddRemote(List<Tweak> l, string service, string name, string text, string on)
        {
            Tweak t = Srv(service, Safety, name, false, "Güvenlik", text, on);
            t.Remote = t.RemoteOnly = t.OffByDefault = true;
            l.Add(t);
        }

        public static int Build10()
        {
            int n;
            return int.TryParse(Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", null)), out n) ? n : 0;
        }

        /// Kaldirilmis olsa da asil degeri bizde duruyorsa listede kalir ki geri acilabilsin
        static bool HasChrome()
        {
            foreach (RegistryKey root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                using (RegistryKey k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe")) if (k != null) return true;
            return Ours(new Tweak { Id = "chrome" });
        }

        static void AddApp(List<Tweak> l, string family, string name, bool recommended, string loss)
        {
            // Ayarlar > Uygulamalar > Arka plan izni "Hicbir zaman" ile ayni degerler. Yalnizca kurulu olanlar.
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
            {
                // Paket adi: Ad_surum_islemci_kaynak_yayincikodu
                int i = family.LastIndexOf('_');
                string start = family.Substring(0, i + 1), end = family.Substring(i);
                if (k == null || !Array.Exists(k.GetSubKeyNames(), n => n.StartsWith(start, StringComparison.OrdinalIgnoreCase) && n.EndsWith(end, StringComparison.OrdinalIgnoreCase))) return;
            }
            l.Add(T("uygulama-" + family, App, name + ": arka planda çalışma", recommended, true, "Bellek", name + " silinmez, istediğin zaman açabilirsin; yalnızca sen açmadan arka planda çalışamaz." + loss)
                .Set("HKCU", Background + family, "Disabled", 1, null).Set("HKCU", Background + family, "DisabledByUser", 1, null));
        }

        // ---- Asil degerler: kimlik, deger yeri, anahtar var miydi, tur (bos: deger yoktu), icerik ----
        static Dictionary<string, string[]> Load()
        {
            Dictionary<string, string[]> d = new Dictionary<string, string[]>();
            if (File.Exists(OriginalsFile))
                foreach (string line in File.ReadAllLines(OriginalsFile, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length == 5) d[p[0] + "\t" + p[1]] = p;
                }
            return d;
        }

        static void Save(Dictionary<string, string[]> d)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(OriginalsFile));
            List<string> lines = new List<string>();
            foreach (string[] p in d.Values) lines.Add(string.Join("\t", p));
            string temp = OriginalsFile + ".yeni";
            File.WriteAllLines(temp, lines.ToArray(), Encoding.UTF8);
            if (File.Exists(OriginalsFile)) File.Replace(temp, OriginalsFile, null); else File.Move(temp, OriginalsFile);
            Yedek.Save(OriginalsFile);
        }

        static string Place(RegValue v) { return v.Hive + "\\" + v.Path + "|" + v.Name; }

        /// Bu programla mi kapatildi (degilse zaten kapaliydi)
        public static bool Ours(Tweak t) { foreach (string k in Load().Keys) if (k.StartsWith(t.Id + "\t")) return true; return false; }

        static string[] Capture(Tweak t, RegValue v)
        {
            using (RegistryKey k = v.Root.OpenSubKey(v.Path))
            {
                object now = k == null ? null : k.GetValue(v.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                string kind = "", text = "";
                if (now != null)
                {
                    RegistryValueKind type = k.GetValueKind(v.Name);
                    if (type != RegistryValueKind.DWord && type != RegistryValueKind.String && type != RegistryValueKind.ExpandString)
                        throw new InvalidOperationException("Bu ayarın değeri beklenmeyen türde; değiştirilmedi."); // aynen geri getiremeyecegimiz seye dokunma
                    kind = type.ToString();
                    text = Convert.ToBase64String(Encoding.UTF8.GetBytes(now.ToString()));
                }
                return new[] { t.Id, Place(v), k == null ? "0" : "1", kind, text };
            }
        }

        static void Restore(RegValue v, string[] saved)
        {
            if (saved == null) { if (v.On == null) Remove(v, false); else Put(v, v.On, v.On is int ? RegistryValueKind.DWord : RegistryValueKind.String); return; }
            if (saved[3] == "") { Remove(v, saved[2] == "0"); return; }
            RegistryValueKind kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), saved[3]);
            string text = Encoding.UTF8.GetString(Convert.FromBase64String(saved[4]));
            Put(v, kind == RegistryValueKind.DWord ? (object)int.Parse(text) : text, kind);
        }

        static void Put(RegValue v, object value, RegistryValueKind kind) { using (RegistryKey k = v.Root.CreateSubKey(v.Path)) k.SetValue(v.Name, value, kind); }

        static void Remove(RegValue v, bool keyToo)
        {
            bool empty;
            using (RegistryKey k = v.Root.OpenSubKey(v.Path, true))
            {
                if (k == null) return;
                k.DeleteValue(v.Name, false);
                empty = k.ValueCount == 0 && k.SubKeyCount == 0;
            }
            if (keyToo && empty) v.Root.DeleteSubKey(v.Path, false); // anahtari biz olusturmustuk
        }

        // ---- Durum ----
        public static string Read(Tweak t, WindowsStore store)
        {
            if (t == null) return States.Yok;
            if (t.Services != null)
            {
                List<string> s = new List<string>(t.Services).ConvertAll(n => Services.Read(n));
                s.RemoveAll(x => x == States.Yok);
                return s.Count == 0 ? States.Yok : s.TrueForAll(x => x == States.Kapali) ? States.Kapali : States.Acik;
            }
            return t.Values.TrueForAll(v => v.IsOff) ? States.Kapali : States.Acik;
        }

        public static void Write(Tweak t, string state, WindowsStore store)
        {
            Dictionary<string, string[]> saved = Load();
            if (t.Services != null) { WriteServices(t, state, saved); return; }
            List<RegValue> done = new List<RegValue>();
            if (state == States.Kapali)
            {
                Dictionary<string, string[]> before = new Dictionary<string, string[]>(saved);
                foreach (RegValue v in t.Values)
                {
                    string key = t.Id + "\t" + Place(v);
                    // Zaten bizim kapattigimiz degerin aslini ezme
                    if (!((keep || v.IsOff) && saved.ContainsKey(key))) saved[key] = Capture(t, v);
                }
                Save(saved); // once asli saklanir
                try
                {
                    foreach (RegValue v in t.Values)
                    {
                        if (v.IsOff) continue;
                        done.Add(v);
                        Put(v, v.Off, v.Off is int ? RegistryValueKind.DWord : RegistryValueKind.String);
                    }
                }
                catch
                {
                    // Yarim kalmasin: yapilani geri al
                    foreach (RegValue v in done) if (v.IsOff) Restore(v, saved[t.Id + "\t" + Place(v)]);
                    Save(before); // daha once sakladigimiz asil degerler kaybolmasin
                    throw;
                }
                return;
            }
            foreach (RegValue v in t.Values)
            {
                if (!v.IsOff) continue; // sonradan baska yerden degistirilmis; o secimi ezme
                string[] original;
                saved.TryGetValue(t.Id + "\t" + Place(v), out original);
                Restore(v, original);
            }
            Forget(t, saved);
        }

        static void Forget(Tweak t, Dictionary<string, string[]> saved)
        {
            foreach (string k in new List<string>(saved.Keys)) if (k.StartsWith(t.Id + "\t")) saved.Remove(k);
            Save(saved);
        }

        // Tek servisli ayarlarda eski surumlerin yazdigi "servis" yeri korunur
        static string Key(Tweak t, string service) { return t.Id + "\tservis" + (t.Services.Length == 1 ? "" : ":" + service); }

        static void WriteServices(Tweak t, string state, Dictionary<string, string[]> saved)
        {
            List<string> all = new List<string>(t.Services), done = new List<string>();
            all.RemoveAll(n => Services.Read(n) == States.Yok); // her bilgisayarda hepsi bulunmaz
            if (state == States.Kapali)
            {
                Dictionary<string, string[]> before = new Dictionary<string, string[]>(saved);
                foreach (string n in all)
                {
                    string now = Services.Read(n), key = Key(t, n);
                    if (now == States.Sistem) throw new InvalidOperationException("Bu servis beklenmeyen türde; değiştirilmedi.");
                    // Zaten bizim kapattigimizin aslini ezme
                    if (!((keep || now == States.Kapali) && saved.ContainsKey(key))) saved[key] = new[] { t.Id, key.Substring(t.Id.Length + 1), Services.Running(n) ? "1" : "0", now, "" };
                }
                Save(saved); // once asli saklanir
                try { foreach (string n in all) if (Services.Read(n) != States.Kapali) { done.Add(n); Services.Write(n, States.Kapali); } }
                catch
                {
                    foreach (string n in done) if (Services.Read(n) == States.Kapali) Services.Write(n, saved[Key(t, n)][3]);
                    Save(before);
                    throw;
                }
                foreach (string n in done) Quiet(() => { if (Services.Running(n)) Services.Stop(n); });
                return;
            }
            foreach (string n in all)
            {
                if (Services.Read(n) != States.Kapali) continue; // sonradan baska yerden acilmis; o secimi ezme
                string[] p;
                bool have = saved.TryGetValue(Key(t, n), out p);
                string back = have ? p[3] : t.ServiceOn;
                if (back == States.Kapali) continue;
                Services.Write(n, back);
                if (Services.Read(n) != back) throw new InvalidOperationException("Windows servisin eski ayarını kabul etmedi.");
                if (have ? p[2] == "1" : back != States.Elle) done.Insert(0, n); // bagimli olan listede once: ters sirayla baslat
            }
            Forget(t, saved);
            foreach (string n in done) Quiet(() => { if (!Services.Running(n)) Services.Start(n); });
        }

        /// Ayar yazildi; servis su an durmaz ya da baslamazsa bilgisayar yeniden baslayinca olur
        static void Quiet(Action a)
        {
            Slow(() =>
            {
                try { a(); }
                catch (InvalidOperationException) { }
                catch (System.ServiceProcess.TimeoutException) { }
            });
        }
    }
}
