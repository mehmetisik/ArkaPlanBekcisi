// "Telefon" sayfasi (2.25; 2.26: kablosuz da; 2.30'a dek Araçlar'daydi): takili Android telefonun ekranini acar, fare ve klavyeyle kullandirir.
// Isi scrcpy yapar (acik kaynak, Apache 2.0): exe'nin icindedir (TelefonDosya.cs). Pencere kapaninca adb de kapanir.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class Phone
    {
        public string Serial = "", State = "", Model = "";
        string id;
        /// Kablodaki seri numarasi (kablosuzda da ayni telefon taninsin)
        public string Id { get { return id ?? Serial; } set { id = value; } }
        public bool Ready { get { return State == "device"; } }
        public bool Wireless { get { return Serial.Contains(":"); } }
    }

    public static partial class PhoneScreen
    {
        static string Folder { get { return PhoneFiles.Folder; } }
        /// Testler: gercek telefona ve adb'ye dokunulmaz
        public static Func<List<Phone>> Fake;
        public static Func<string, Process> FakeOpen;
        public static Func<string, string> FakeAdb;
        public static Func<string, bool> Reach = Probe;

        static string Adb { get { return Path.Combine(Folder, "adb.exe"); } }
        static string Scrcpy { get { return Path.Combine(Folder, "scrcpy.exe"); } }

        /// "seri   durum usb:... model:SM_A710F ..." satirlari. Kabloyla takili olanlar ya da (wireless) agdakiler; emulator sayilmaz
        public static List<Phone> Parse(string text, bool wireless = false)
        {
            List<Phone> all = new List<Phone>();
            foreach (string line in text.Split('\n'))
            {
                string[] p = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2 || line.StartsWith("List of") || line.StartsWith("*") || p[0].StartsWith("emulator-") || p[0].Contains(":") != wireless) continue;
                string model = p.FirstOrDefault(x => x.StartsWith("model:"));
                all.Add(new Phone { Serial = p[0], State = p[1], Model = model == null ? "Telefon" : model.Substring(6).Replace('_', ' ') });
            }
            return all;
        }

        /// Baska bir programin (orn. Android Studio) adb'si calisiyor mu. Bizimki klasorunden taninir: hizli kapatip acinca
        /// kapanmakta olan kendi adb'miz baskasinin sanilip arkada birakilmasin (2.25'teki hata)
        public static bool ForeignServer()
        {
            bool foreign = false;
            foreach (Process p in Process.GetProcessesByName("adb"))
                using (p)
                    try { foreign |= !Path.GetFileName(Path.GetDirectoryName(p.MainModule.FileName)).Equals("TelefonEkrani", StringComparison.OrdinalIgnoreCase); }
                    catch (Win32Exception) { foreign = true; }              // yolu okunamiyor: dokunma
                    catch (InvalidOperationException) { }                   // bu arada kapandi
            return foreign;
        }

        /// Sunucu arka planda kalir ve ciktiyi acik tutar: cikti yonlendirilmeden baslatilmali, yoksa okuma hic bitmez
        public static void StartServer() { if (Fake != null || FakeAdb != null) return; PhoneFiles.Prepare(); Run("start-server", false); }
        public static void StopServer() { if (Fake == null && FakeAdb == null) Run("kill-server", false); }
        public static List<Phone> Read() { return Fake != null ? Fake() : Parse(Run("devices -l", true)); }

        // ---- Kablosuz (2.26; 2.32: birden cok telefon) ----
        // Android 7'de kablosuz mod kabloyla acilir (adb tcpip) ve telefon yeniden baslayinca kapanir; kabloyla her aciliste yenilenir.
        public const string KeptId = "telefon-kablosuz";
        const int Port = 5555;

        /// Kaydedilen telefonlar (Serial = adres:port, Id = kablodaki seri numarasi). 2.32'den once tekti ve anahtarda seri yoktu; o kayit da okunur
        static IEnumerable<KeyValuePair<string, Phone>> Records()
        {
            foreach (KeyValuePair<string, string> k in Kept.Starting(KeptId))
            {
                string[] p = k.Value.Split('|');
                if (p.Length == 3) yield return new KeyValuePair<string, Phone>(k.Key, new Phone { Serial = p[0] + ":" + Port, Model = p[2], Id = p[1] });
            }
        }

        public static List<Phone> SavedAll() { return Records().Select(x => x.Value).ToList(); }
        public static Phone Saved(string id) { return SavedAll().Find(p => p.Id == id); }
        public static string KeyOf(string id) { return Records().Where(x => x.Value.Id == id).Select(x => x.Key).FirstOrDefault() ?? KeptId + "|" + id; }
        public static void Forget(string id) { Kept.Drop(KeyOf(id)); }

        static bool Probe(string address)
        {
            using (TcpClient c = new TcpClient())
                try { return c.ConnectAsync(IPAddress.Parse(address), Port).Wait(2000) && c.Connected; }
                catch (AggregateException) { return false; }
        }

        static string Prop(string serial, string name) { return Run("-s " + serial + " shell getprop " + name, true).Trim(); }

        static bool WaitReady(string serial, bool wireless, int seconds)
        {
            for (int i = 0; ; i++)
            {
                if (Parse(Run("devices -l", true), wireless).Any(p => p.Serial == serial && p.Ready)) return true;
                if (i >= seconds) return false;
                Thread.Sleep(1000);
            }
        }

        public static string AddressIn(string text)
        {
            Match m = Regex.Match(text, @"inet (\d+\.\d+\.\d+\.\d+)");
            IPAddress a;
            return m.Success && IPAddress.TryParse(m.Groups[1].Value, out a) && Uplink.Local(a) ? a.ToString() : null;
        }

        /// Kablodaki telefonu kablosuza acar, sormadan baglanilabildigini dener ve kaydeder. null: oldu; degilse sebep
        public static string EnableWireless(Phone usb)
        {
            string address = AddressIn(Run("-s " + usb.Serial + " shell ip -f inet addr show wlan0", true));
            if (address == null) return "Telefon Wi-Fi'a bağlı görünmüyor. Wi-Fi'ını aç, yeniden dene.";
            string target = address + ":" + Port, key = KeyOf(usb.Serial), old = Kept.Get(key), now = address + "|" + usb.Serial + "|" + usb.Model.Replace('|', ' ');
            bool open = Prop(usb.Serial, "service.adb.tcp.port") == Port.ToString();
            if (open && old == now) return null;
            if (!open) Run("-s " + usb.Serial + " tcpip " + Port, true);
            bool ok = false;
            for (int i = 0; i < 10 && !ok; i++)
            {
                Thread.Sleep(1000);
                if (!Reach(address)) continue;
                Run("connect " + target, true);
                ok = WaitReady(target, true, 3);
            }
            Run("disconnect " + target, true); // kablo takiliyken ayni telefon iki kez gorunmesin
            WaitReady(usb.Serial, false, 8);
            if (!ok) return "Telefona Wi-Fi'dan ulaşılamadı. İkisi aynı ağda mı? Misafir ağı cihazları birbirinden ayırır.";
            if (old != now) { Kept.Drop(key); Kept.Keep(key, now); }
            return null;
        }

        /// Kayitli telefona Wi-Fi'dan baglanir. null: hazir; degilse sebep
        public static string Connect(Phone saved)
        {
            if (!Reach(saved.Serial.Split(':')[0])) return "Telefona Wi-Fi'dan ulaşılamadı. Telefon yeniden başladıysa kabloyu bir kez takıp \"Ekranı aç\"a bas; kablosuz kendiliğinden yeniden açılır.";
            Run("connect " + saved.Serial, true);
            if (!WaitReady(saved.Serial, true, 5)) { Run("disconnect " + saved.Serial, true); return "Telefon kablosuz bağlantıya izin vermedi. Kabloyu takıp \"Ekranı aç\"a bas."; }
            if (Prop(saved.Serial, "ro.serialno") != saved.Id) { Run("disconnect " + saved.Serial, true); return "Bu adreste başka bir telefon var. Kabloyu takıp \"Ekranı aç\"a bas; adres yenilenir."; }
            saved.State = "device";
            return null;
        }

        /// Telefonun kablosuz kapisini kapatir. null: kapandi
        public static string DisableWireless(string id)
        {
            Phone saved = Saved(id);
            if (saved == null) return null;
            string address = saved.Serial.Split(':')[0], target = id;
            if (!WaitReady(id, false, 2))
            {
                string error = Connect(saved);
                if (error != null) return error;
                target = saved.Serial;
            }
            Run("-s " + target + " usb", true);
            Run("disconnect " + saved.Serial, true);
            for (int i = 0; i < 6; i++)
            {
                Thread.Sleep(1000);
                if (!Reach(address)) { Forget(id); return null; }
            }
            return "Telefon kablosuz bağlantıyı kapatmadı.";
        }

        // ---- Ekrani canlandirma (2.27) ----
        // Sogukta goruntu vermeyen ekran: telefon birkac dakika islemcisiyle isitilir, ekran tam parlaklikta kapatilip acilir.
        // Asil degerler araclar.txt'de "telefon-ekran|seri" = acik kal|kapanma suresi|parlaklik|otomatik parlaklik|model
        public const string ScreenId = "telefon-ekran|";
        /// Ekrani sogukta acilmayan telefonlar. Saglam telefon bosuna isitilmasin, ayarlari degismesin (2.32, kullanicinin istegi)
        static readonly string[] ColdScreens = { "SM A710F" };
        public static bool CanRevive(Phone p) { return p != null && (ColdScreens.Contains(p.Model) || Kept.Get(ScreenId + p.Id) != null); }
        const int Hot = 380, Light = 180, Timeout = 600000;     // 38,0 derece; yaklasik %70; 10 dakika
        const string Flag = "/data/local/tmp/isit.";
        static readonly string[] Names = { "global stay_on_while_plugged_in", "system screen_off_timeout", "system screen_brightness", "system screen_brightness_mode" };
        /// Testler kisaltir
        public static int ReviveSeconds = 480, ReviveGap = 25;

        static string Shell(Phone p, string command, int wait = 15000) { return Run("-s " + p.Serial + " shell \"" + command + "\"", true, wait); }

        static int Number(string text, string name)
        {
            Match m = Regex.Match(text, @"(?m)^\s*" + name + @": (\d{1,6})\s*$");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        /// Dort ekran ayari; okunamadiysa null ("null": telefonda hic ayarlanmamis)
        static string[] ReadScreen(Phone p)
        {
            string[] v = Shell(p, string.Join("; ", Names.Select(n => "settings get " + n))).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToArray();
            return v.Length == Names.Length && v.All(x => Regex.IsMatch(x, @"^(\d{1,10}|null)$")) ? v : null;
        }

        static string Put(string[] values)
        {
            return string.Join("; ", Names.Select((n, i) => values[i] == "null" ? "settings delete " + n : "settings put " + n + " " + values[i]));
        }

        /// adb arada kapanmis (telefon penceresi kapaninca kapatir) ya da Wi-Fi kopmus olabilir
        static bool Relink(Phone p)
        {
            StartServer();
            if (WaitReady(p.Serial, p.Wireless, p.Wireless ? 0 : 3)) return true;
            return p.Wireless && Connect(p) == null;
        }

        /// "Hep acik kal" ayari yapilmis telefonda yeniler. scrcpy'den once: scrcpy 0 bulursa kapanirken 0'a dondurur
        public static void KeepAwake(Phone p) { if (Kept.Get(ScreenId + p.Id) != null) Shell(p, "settings put " + Names[0] + " 7"); }

        public static void KeepAwakeAgain(Phone p) { if (Relink(p)) KeepAwake(p); }

        /// Telefonda calisir ve kendi kendine biter (sure, sicaklik ya da isaret dosyasi silinince): bilgisayarla bag kopsa da
        /// isitma surmez, parlaklik tam acik kalmaz
        static string Heater(string light)
        {
            string on = "[ $SECONDS -lt " + ReviveSeconds + " ] && [ -e $F ]";
            return "rm -f " + Flag + "*; setsid nohup sh -c 'F=" + Flag + "$$; echo 1 > $F; " +
                "w() { SECONDS=0; while " + on + "; do i=0; while [ $i -lt 20000 ]; do i=$((i+1)); done; done; }; w & w & w & w & " +
                "SECONDS=0; while " + on + "; do T=$(dumpsys battery | grep temperature | tr -dc 0-9); [ -z $T ] && break; [ $T -ge " + Hot + " ] && break; sleep 5; done; " +
                "[ -e $F ] && { rm -f $F; settings put " + Names[2] + " " + light + "; input keyevent 224; }' >/dev/null 2>&1 </dev/null &";
        }

        /// Kullanici durdurana (stop) ya da sure bitene dek dener (yavas). Donen: sonuc yazisi
        public static string Revive(Phone p, Func<bool> stop, Action<string> tell)
        {
            string battery = Shell(p, "dumpsys battery");
            int heat = Number(battery, "temperature"), health = Number(battery, "health");
            if (heat < 0) return "Telefon yanıt vermedi; yeniden dene.";
            if (health != 2) return "Telefon pilinde sorun bildiriyor; ısıtmak güvenli değil.";
            string[] now = ReadScreen(p);
            if (now == null) return "Telefonun ekran ayarları okunamadı.";
            string key = ScreenId + p.Id;
            bool first = Kept.Get(key) == null;
            if (first) Kept.Keep(key, string.Join("|", now) + "|" + p.Model.Replace('|', ' '));
            // Bittiginde: ilk kez yaklasik %70, sonra kullanicinin sectigi (255 yarida kalmis bir denemeden kalmadir)
            long timeout;
            string[] after =
            {
                "7", long.TryParse(now[1], out timeout) && timeout > Timeout ? now[1] : Timeout.ToString(),
                first || now[2] == "255" || now[2] == "null" ? Light.ToString() : now[2], first || now[3] == "null" ? "0" : now[3]
            };
            if (heat < Hot) Shell(p, Heater(after[2]));
            // Tek komut: arada bag kopsa da telefon kendi ekranini yeniden acar
            string cycle = "settings put " + Names[3] + " 0; settings put " + Names[2] + " 255; input keyevent 223; sleep 2; input keyevent 224; wm dismiss-keyguard; dumpsys battery";
            DateTime end = DateTime.UtcNow.AddSeconds(ReviveSeconds);
            int lost = 0;
            for (int n = 1; lost < 3 && !stop() && DateTime.UtcNow < end; n++)
            {
                tell("Deneme " + n + " · pil " + (heat / 10.0).ToString("0.0") + " °C");
                int t = Relink(p) && !stop() ? Number(Shell(p, cycle, 40000), "temperature") : -1;
                if (t < 0) lost++; else { lost = 0; heat = t; tell("Deneme " + n + " · pil " + (heat / 10.0).ToString("0.0") + " °C"); }
                for (int i = 0; i < ReviveGap * 10 && !stop() && DateTime.UtcNow < end; i++) Thread.Sleep(100);
            }
            bool asked = stop(), done = false;
            string finish = "rm -f " + Flag + "*; input keyevent 224; " + Put(after) + "; dumpsys battery";
            for (int i = 0; i < 2 && !done; i++) done = Relink(p) && Number(Shell(p, finish, 40000), "temperature") >= 0;
            return !done ? "Telefonla bağlantı koptu; yeniden dene." : asked ? "✓ Bitti; ekran hep açık kalacak" : lost >= 3 ? "Bağlantı gidip geliyor; yeniden dene." : ReviveSeconds / 60 + " dakika denendi. Gelmediyse yeniden bas.";
        }

        /// Seri numarasi bilinen telefon: kabloda, yoksa kayitliysa Wi-Fi'da. Bulunamazsa null ve sebep
        static Phone Locate(string id, out string error)
        {
            Phone saved = Saved(id);
            bool wifi = saved != null;
            error = null;
            if (wifi && WaitReady(saved.Serial, true, 0)) return saved;
            if (WaitReady(id, false, 2)) return new Phone { Serial = id };
            error = wifi ? Connect(saved) : "Telefon kabloda bulunamadı; kabloyu takıp yeniden dene.";
            return error == null ? saved : null;
        }

        /// Ekran ayarlarini asil degerlerine dondurur. null: oldu
        public static string RestoreScreen(string id)
        {
            string v = Kept.Get(ScreenId + id);
            if (v == null) return null;
            string[] old = v.Split('|').Take(Names.Length).ToArray();
            string error;
            Phone p = Locate(id, out error);
            if (p == null) return error;
            Shell(p, "rm -f " + Flag + "*; " + Put(old), 40000);
            string[] now = ReadScreen(p);
            if (now == null || !now.SequenceEqual(old)) return "Telefon ekran ayarlarını eski haline döndürmedi.";
            Kept.Drop(ScreenId + id);
            return null;
        }

        /// Program kapaniyor: yarim kalan is yeni adb baslatmasin
        public static volatile bool Halted;
        static volatile Process busy;

        /// Suren uzun isi (yukleme, kopyalama) keser
        public static void Cancel()
        {
            Process p = busy;
            if (p != null) try { p.Kill(); } catch (InvalidOperationException) { } catch (Win32Exception) { }
        }

        /// errors: hata yazilari da okunur (uzun isler; Cancel ile kesilir). viewer: adb yerine scrcpy
        static string Run(string args, bool read, int wait = 15000, bool errors = false, bool viewer = false)
        {
            if (FakeAdb != null) return FakeAdb(args) ?? "";
            if (Halted && args != "kill-server") return "";
            ProcessStartInfo how = new ProcessStartInfo(viewer ? Scrcpy : Adb, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = read, RedirectStandardError = errors, WorkingDirectory = Folder };
            if (read) how.StandardOutputEncoding = Encoding.UTF8;
            if (errors) how.StandardErrorEncoding = Encoding.UTF8;
            using (Process p = Process.Start(how))
            {
                // Sureli okuma: arada baslayan bir adb sunucusu ciktiyi acik tutarsa sonsuza dek beklenmesin
                System.Threading.Tasks.Task<string> text = read ? p.StandardOutput.ReadToEndAsync() : null, wrong = errors ? p.StandardError.ReadToEndAsync() : null;
                if (errors) busy = p;
                try
                {
                    bool ended = text == null || text.Wait(wait);
                    if (!p.WaitForExit(ended ? 15000 : 0)) try { p.Kill(); } catch (InvalidOperationException) { } catch (Win32Exception) { }
                    return (text != null && ended ? text.Result : "") + (wrong != null && wrong.Wait(2000) ? "\n" + wrong.Result : "");
                }
                finally { if (errors) busy = null; }
            }
        }

        public static string Arguments(Phone p, bool dark, bool ownServer)
        {
            // 1280 / 30 kare: zayif bilgisayar da rahat acsin; Wi-Fi'da daha kucuk goruntu. --stay-awake telefonun ayarini kapaninca geri koyar
            return "--serial=\"" + p.Serial + "\" --no-audio " + (p.Wireless ? "--max-size=1024 --video-bit-rate=4M" : "--max-size=1280") + " --max-fps=30 --stay-awake --window-title=\"Telefon ekranı – " + p.Model.Replace("\"", "") + "\"" +
                (dark ? " --turn-screen-off" : "") + (ownServer ? " --kill-adb-on-close" : "");
        }

        public static Process Open(string args)
        {
            if (FakeOpen != null) return FakeOpen(args);
            return Process.Start(new ProcessStartInfo(Scrcpy, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Folder });
        }
    }

    public partial class MainForm
    {
        Button phoneOpen, phoneDark, phoneWifi, phoneRevive;
        Label phoneState;
        Process phoneWindow;
        volatile bool phoneQuit;
        bool phoneOwnServer;
        Phone phoneShown;                   // acik penceredeki telefon
        volatile bool phoneReviving, phoneCame, phoneReapply;
        readonly ManualResetEvent phoneRevived = new ManualResetEvent(true);
        public static int PhoneWait = 40;   // izin sorusunun onaylanmasi icin beklenen saniye

        void SetupPhone()
        {
            phoneOpen = Tool("Ekranı aç", () => OpenPhone(false));
            phoneOpen.AccessibleName = "Telefon ekranını aç";
            phoneDark = Tool("Karartarak aç", () => OpenPhone(true));
            phoneDark.AccessibleName = "Telefonun ekranını karartarak aç";
            phoneWifi = Tool("Kablosuza geç", TogglePhoneWifi);
            phoneWifi.AccessibleName = "Telefonun kablosuz bağlantısı";
            phoneRevive = Tool("Ekranı canlandır", RevivePhone);
            phoneRevive.AccessibleName = "Telefonun ekranını canlandır";
            PhonePages();
            PhoneScreen.Halted = false;
            ShowPhoneWifi();
            PhoneButtons();
            FormClosed += delegate { ClosePhone(); };
        }

        void OpenPhone(bool dark)
        {
            PhoneBusy("Telefon aranıyor…");
            List<Phone> found = null;
            string wifiError = null;
            Background(() => { found = FindPhone(out wifiError); }, () =>
            {
                Phone pick = PickPhone(found, wifiError);
                if (pick != null) ShowPhone(pick, dark);
            });
        }

        void PhoneTell(string text)
        {
            try { BeginInvoke(new Action(() => { if (!phoneCame) phoneState.Text = text; })); }
            catch (InvalidOperationException) { } // pencere kapaniyor
        }

        /// Takili ya da kayitli telefonu arar (yavas)
        List<Phone> FindPhone(out string wifiError)
        {
            List<Phone> found = new List<Phone>();
            string want = phoneWant;
            wifiError = null;
            phoneOther = null;
            phoneOwnServer = !PhoneScreen.ForeignServer(); // baskasinin (orn. Android Studio) adb'si kapatilmasin
            PhoneScreen.StartServer();
            DateTime start = DateTime.UtcNow;
            bool told = false, tried = false, done = false;
            for (; ; )
            {
                List<Phone> usb = PhoneScreen.Read();
                double waited = (DateTime.UtcNow - start).TotalSeconds;
                if (want == null) { found = usb; done = usb.Any(p => p.Ready); }
                else
                {
                    // Listede secili telefon: kablodaysa kabloyla, degilse (iki saniye bak) Wi-Fi'dan
                    List<Phone> saved = PhoneScreen.SavedAll();
                    phoneOther = usb.Find(p => p.Ready && !saved.Any(x => x.Id == p.Id));
                    Phone mine = usb.Find(p => p.Ready && p.Id == want), far = saved.Find(x => x.Id == want);
                    if (mine != null) { found = new List<Phone> { mine }; done = true; }
                    else
                    {
                        found = usb.FindAll(p => !p.Ready);
                        if (!tried && !phoneQuit && (waited >= Math.Min(2, PhoneWait) || usb.Count > 0))
                        {
                            tried = true;
                            wifiError = far == null ? null : PhoneScreen.Connect(far);
                            if (far != null && wifiError == null) { found = new List<Phone> { far }; done = true; }
                        }
                        if (tried && (found.Count == 0 || phoneOther != null)) done = true;
                    }
                }
                if (done || phoneQuit || waited >= (found.Count == 0 ? Math.Min(6, PhoneWait) : PhoneWait)) break;
                if (!told && found.Count > 0) { told = true; PhoneTell("Telefondaki izin sorusunu onayla…"); }
                Thread.Sleep(1000);
            }
            // Telefon yeniden baslamissa kablosuz kapanmistir: kablo takiliyken yenile (olmazsa kabloyla acilmayi engellemesin)
            List<Phone> use = found.FindAll(x => x.Ready);
            if (phoneOther != null) use.Add(phoneOther);
            if (!phoneQuit) foreach (Phone p in use) if (!p.Wireless && PhoneScreen.Saved(p.Id) != null) PhoneScreen.EnableWireless(p);
            if (!phoneQuit) foreach (Phone p in use) PhoneScreen.KeepAwake(p);
            if (phoneQuit && phoneOwnServer) PhoneScreen.StopServer();
            return found;
        }

        /// Ekrani sogukta acilmayan telefon: kullanici "Geldi" diyene dek isitip kapat-ac (2.27)
        void RevivePhone()
        {
            if (phoneReviving)
            {
                phoneCame = true;
                phoneRevive.Enabled = false;
                phoneState.Text = "Bitiriliyor…";
                return;
            }
            phoneCame = false;
            if (phoneWindow != null) { Revive(phoneShown); return; }
            PhoneBusy("Telefon aranıyor…");
            List<Phone> found = null;
            string wifiError = null;
            Background(() => { found = FindPhone(out wifiError); }, () =>
            {
                Phone pick = PickPhone(found, wifiError);
                if (pick != null && !PhoneScreen.CanRevive(pick)) { EndPhone("Bu telefonda gerekmez: " + pick.Model); return; }
                if (pick != null) Revive(pick);
            });
        }

        void Revive(Phone p)
        {
            phoneReviving = true;
            phoneWait = false;
            phoneRevived.Reset();
            // Pencere, ayar yokken acildiysa kapanirken "acik kal"i eski haline dondurur: sonra yenilenir
            if (phoneWindow != null && Kept.Get(PhoneScreen.ScreenId + p.Id) == null) phoneReapply = true;
            phoneRevive.Text = "Geldi, durdur";
            PhoneButtons();
            string result = "Olmadı; yeniden dene.";
            Background(() =>
            {
                try
                {
                    result = PhoneScreen.Revive(p, () => phoneCame || phoneQuit, PhoneTell);
                    if (phoneQuit && phoneOwnServer) PhoneScreen.StopServer();
                }
                finally { phoneRevived.Set(); }
            }, () =>
            {
                phoneReviving = phoneCame = false;
                phoneRevive.Text = "Ekranı canlandır";
                if (phoneWindow == null) { EndPhone(result); return; }
                phoneState.Text = result;
                PhoneButtons();
            });
        }

        void TogglePhoneWifi()
        {
            string id = phoneWant;
            bool off = id != null;
            PhoneBusy(off ? "Kablosuz kapatılıyor…" : "Kablosuza geçiliyor…");
            string error = null;
            Background(() => { error = PhoneWifi(id); }, () =>
            {
                if (error == null) SelectPhone(off ? null : phoneNewId);
                PhoneIdle(error != null ? (off ? "Kablosuz kapatılamadı." : "Kablosuza geçilemedi.") : off ? "Kablosuz kapatıldı" : "✓ Kablosuz hazır, kabloyu çıkarabilirsin");
                if (error == null) return;
                if (!off) Say(error);
                else if (Ask(error + "\n\nKayıt yine de silinsin mi? Telefon yeniden başlayınca kablosuz bağlantısı kendiliğinden kapanır.")) { PhoneScreen.Forget(id); SelectPhone(null); }
            });
        }

        /// close: bu telefonun kablosuzunu kapatir; null: kablodakini acar (yavas). null doner: oldu
        string PhoneWifi(string close)
        {
            bool own = !PhoneScreen.ForeignServer();
            PhoneScreen.StartServer();
            try
            {
                if (close != null) return PhoneScreen.DisableWireless(close);
                List<Phone> ready = new List<Phone>();
                for (int i = 0; i < 5 && ready.Count == 0; i++) { if (i > 0) Thread.Sleep(1000); ready = PhoneScreen.Read().FindAll(p => p.Ready); }
                if (ready.Count != 1) return ready.Count == 0 ? "Telefon kabloda bulunamadı. Kablosuza ilk geçiş kabloyla yapılır; kabloyu tak, yeniden dene." : "Birden çok telefon takılı; yalnızca birini takılı bırak.";
                phoneNewId = ready[0].Id;
                return PhoneScreen.EnableWireless(ready[0]);
            }
            finally { if (own && phoneWindow == null) PhoneScreen.StopServer(); }
        }

        /// "Geri al" icin: telefonun ekran ayarlari asil haline. null: oldu
        string PhoneScreenBack(string id) { return PhoneBack(id, () => PhoneScreen.RestoreScreen(id)); }

        bool phoneHold, phoneHeld;          // "Hepsini geri al": adb her seferinde kapatilip acilmasin
        readonly Dictionary<string, string> phoneHoldErrors = new Dictionary<string, string>();   // ulasilamayan telefon: siradakiler de ayni sureyi beklemesin

        string PhoneBack(string id, Func<string> undo)
        {
            string before;
            if (phoneReviving) return "Önce \"Geldi, durdur\"a bas";
            if (phoneWait || phoneWorking) return "Telefonla süren bir iş var; bitince yeniden dene";
            if (phoneHoldErrors.TryGetValue(id, out before)) return before;
            bool own = !PhoneScreen.ForeignServer();
            PhoneScreen.StartServer();
            try
            {
                string error = undo();
                if (phoneHold && error != null) phoneHoldErrors[id] = error;
                return error;
            }
            finally { if (own && phoneWindow == null) { if (phoneHold) phoneHeld = true; else PhoneScreen.StopServer(); } }
        }

        void PhoneHold(bool on)
        {
            phoneHold = on;
            phoneHoldErrors.Clear();
            if (on || !phoneHeld) return;
            phoneHeld = false;
            PhoneScreen.StopServer();
        }

        void PhoneBusy(string text)
        {
            phoneState.Text = text;
            phoneWait = true;
            PhoneButtons();
        }

        /// Hazir telefon; yoksa nedenini soyler ve null
        Phone PickPhone(List<Phone> found, string wifiError)
        {
            if (found == null) { EndPhone("Olmadı; yeniden dene."); return null; }  // arama hata verdi, Background soyledi
            Phone other = phoneOther;
            if (phoneWant != null && other != null && !phoneIgnored.Contains(other.Id))
            {
                if (Ask("Kabloda başka bir telefon takılı: " + other.Model + "\n\nBu telefon kullanılsın mı? Hayır dersen listede seçili olan kullanılır.")) { SelectPhone(null); phoneLast = other; return other; }
                phoneIgnored.Add(other.Id);
            }
            List<Phone> ready = found.FindAll(p => p.Ready);
            Phone pick = ready.Count == 1 ? ready[0] : ready.FirstOrDefault(p => Ask(p.Model + " açılsın mı?"));
            if (pick == null)
            {
                phoneState.Text = ready.Count > 0 ? " " : found.Count > 0 ? "Telefon izin vermedi." : "Telefon bulunamadı.";
                if (ready.Count == 0)
                    Say(wifiError != null && found.Count == 0 ? wifiError : found.Count > 0 ? "Telefon takılı ama bu bilgisayara izin vermedi. Telefonun kilidini aç, kabloyu çıkarıp tak; \"USB hata ayıklamaya izin verilsin mi?\" sorusunda \"Bu bilgisayardan her zaman izin ver\"i işaretleyip onayla."
                        : "Telefon bulunamadı. Kabloyu çıkarıp tak ve telefonda Ayarlar > Geliştirici seçenekleri > \"USB hata ayıklama\"nın açık olduğuna bak. Bazı kablolar yalnızca şarj eder; başka kablo dene.");
                EndPhone(phoneState.Text);
            }
            else phoneLast = pick;
            return pick;
        }

        void ShowPhone(Phone pick, bool dark)
        {
            Process p2;
            try { p2 = PhoneScreen.Open(PhoneScreen.Arguments(pick, dark, phoneOwnServer)); }
            catch (Win32Exception e) { EndPhone("Açılamadı."); Say("Telefon ekranı açılamadı:\n" + e.Message); return; }
            phoneWindow = p2;
            phoneShown = pick;
            phoneWait = false;
            PhoneButtons();
            phoneState.Text = "✓ Açık: " + pick.Model + (pick.Wireless ? " (kablosuz)" : "");
            int code = 0;
            Background(() =>
            {
                p2.WaitForExit();
                code = p2.ExitCode;
                if (phoneReapply && !phoneReviving && !phoneQuit) { phoneReapply = false; PhoneScreen.KeepAwakeAgain(pick); }
                if (phoneQuit && phoneOwnServer) PhoneScreen.StopServer();
            }, () =>
            {
                phoneWindow = null;
                p2.Dispose();
                if (phoneReviving || phoneWorking) return;  // adb'yi suren is bitince o kapatir
                EndPhone(code == 0 ? "Kapatıldı" : code == 2 ? pick.Wireless ? "Bağlantı koptu; Wi-Fi'a bak." : "Telefonun bağlantısı koptu; kabloya bak." : "Ekran açılamadı ya da kapandı; yeniden dene.");
            });
        }

        /// Is bitti: kendi adb'miz kapandiktan sonra dugmeler acilir (hizli yeniden acista yarismasin)
        void EndPhone(string text)
        {
            phoneWait = true;
            PhoneButtons();
            if (phoneOwnServer) Background(PhoneScreen.StopServer, () => PhoneIdle(text)); else PhoneIdle(text);
        }

        void PhoneIdle(string text)
        {
            phoneState.Text = text;
            phoneWait = false;
            PhoneButtons();
            ShowPhoneWifi();
            PhoneFree();
        }

        /// Program kapanirken telefon penceresi de kapanir; adb'yi scrcpy kendisi kapatir (--kill-adb-on-close)
        void ClosePhone()
        {
            phoneQuit = true;
            if (phoneWorking || phoneWait)
            {
                PhoneScreen.Halted = true;
                PhoneScreen.Cancel();
                if (phoneWindow == null && !PhoneScreen.ForeignServer()) PhoneScreen.StopServer();
            }
            phoneRevived.WaitOne(20000);    // telefon karanlik ya da tam parlakta birakilmasin
            ClosePhoneWindow();
        }

        void ClosePhoneWindow()
        {
            Process p = phoneWindow;
            if (p == null) return;
            try { if (!p.HasExited) p.CloseMainWindow(); }
            catch (InvalidOperationException) { } // bu arada kapanmis
        }
    }
}
