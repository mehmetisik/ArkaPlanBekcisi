// Araçlar > "Yedek" (2.13): format öncesi yedek (sürücüler, Wi-Fi, program listesi, lisans), yedeği geri yükleme ve geri yükleme noktası.
// Hepsi düğmeyle bir kez çalışır; arka planda iş bırakmaz. Yedek, kullanıcının seçtiği klasöre yazılır; Wi-Fi şifreleri açık yazıyla durur (kullanıcıya söylenir).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    /// Windows lisansi: etkinlestirme durumu ve urun anahtari
    public static class License
    {
        public class Info { public string Status = "", Channel = "", Key = "", BiosKey = "", Edition = ""; public bool Active; }

        static readonly Dictionary<string, string> Generic = new Dictionary<string, string>
        {
            { "VK7JG-NPHTM-C97JM-9MPGT-3V66T", "Pro" }, { "YTMG3-N6DKC-DKB77-7M9GH-8HVX7", "Home" }, { "BT79Q-G7N6G-PGBYW-4YWX6-6F4BT", "Home Tek Dil" },
            { "2B87N-8KFHP-DKV6R-Y2C8J-PKCKT", "Pro N" }, { "YNMGQ-8RYV3-4PGQ3-C8XTP-7CFBY", "Education" }, { "DXG7C-N36C4-C4HTG-X4T3X-2YV77", "Pro for Workstations" },
            { "XGVPP-NMH47-7TTHJ-W3FW7-8HV2C", "Enterprise" }, { "3KHY7-WNT83-DGQKR-F7HPR-844BM", "Home N" },
        };

        /// Dijital lisansli bilgisayarlarda Windows'un yerine yazdigi genel anahtar mi
        public static bool IsGeneric(string key) { return Generic.ContainsKey(key ?? ""); }

        /// Yavas olabilir (WMI): arka planda cagirin
        public static Info Read()
        {
            Info i = new Info();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT LicenseStatus, Description FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL"))
                using (ManagementObjectCollection c = s.Get())
                    foreach (ManagementBaseObject o in c)
                        using (o)
                        {
                            uint st = Convert.ToUInt32(o["LicenseStatus"] ?? 0u);
                            i.Active = st == 1;
                            i.Status = st == 1 ? "Etkin (lisanslı)" : st == 0 ? "Lisanssız" : st == 5 ? "Bildirim modunda: etkin değil" : "Etkin değil, ek süre içinde";
                            string d = Convert.ToString(o["Description"] ?? "");
                            i.Channel = d.Contains("OEM") ? "OEM (bilgisayarla gelen)" : d.Contains("RETAIL") ? "Perakende (kutu / satın alınmış)" : d.Contains("VOLUME_KMS") ? "Kurumsal (KMS)" : d.Contains("VOLUME_MAK") ? "Kurumsal (MAK)" : "";
                            break;
                        }
            }
            catch (ManagementException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT OA3xOriginalProductKey FROM SoftwareLicensingService"))
                using (ManagementObjectCollection c = s.Get())
                    foreach (ManagementBaseObject o in c) using (o) i.BiosKey = Convert.ToString(o["OA3xOriginalProductKey"] ?? "").Trim();
            }
            catch (ManagementException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            try
            {
                using (RegistryKey k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (k != null)
                    {
                        byte[] id = k.GetValue("DigitalProductId") as byte[];
                        if (id != null && id.Length >= 67) i.Key = Decode(id);
                        i.Edition = Convert.ToString(k.GetValue("EditionID") ?? "");
                    }
            }
            catch (System.Security.SecurityException) { }
            catch (IOException) { }
            return i;
        }

        /// Kayit defterindeki DigitalProductId'den anahtar (Windows 8 ve sonrasi bicimi)
        public static string Decode(byte[] digitalProductId)
        {
            byte[] id = (byte[])digitalProductId.Clone();
            const int offset = 52;
            const string digits = "BCDFGHJKMPQRTVWXY2346789";
            int win8 = (id[66] / 6) & 1;
            id[66] = (byte)((id[66] & 0xF7) | (win8 & 2) * 4);
            string key = "";
            int last = 0;
            for (int i = 24; i >= 0; i--)
            {
                int current = 0;
                for (int j = 14; j >= 0; j--)
                {
                    current = current * 256 + id[j + offset];
                    id[j + offset] = (byte)(current / 24);
                    current %= 24;
                    last = current;
                }
                key = digits[current] + key;
            }
            key = key.Substring(1, last) + "N" + key.Substring(last + 1);
            for (int i = 5; i < key.Length; i += 6) key = key.Insert(i, "-");
            return key;
        }

        /// Ekranda tamami gosterilmez
        public static string Mask(string key) { return key.Length < 29 ? key : "XXXXX-XXXXX-XXXXX-XXXXX-" + key.Substring(24); }

        public static string Text(Info i)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("Windows lisansı – " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
            if (i.Edition != "") b.AppendLine("Sürüm: " + i.Edition);
            if (i.Status != "") b.AppendLine("Durum: " + i.Status + (i.Channel == "" ? "" : ", " + i.Channel));
            if (i.BiosKey != "") b.AppendLine("Bilgisayarın içine (BIOS'a) kayıtlı anahtar: " + i.BiosKey + "  → Format sonrası Windows bunu kendisi bulur.");
            if (i.Key != "") b.AppendLine("Kurulu Windows'un anahtarı: " + i.Key + (IsGeneric(i.Key) ? "  → Bu, Windows'un genel anahtarı: lisansın dijital, Microsoft hesabına ya da bu donanıma bağlı. Formattan sonra internete bağlanınca kendiliğinden etkinleşir." : ""));
            return b.ToString();
        }
    }

    /// Format oncesi yedek ve geri yukleme. Dis programlar (pnputil, netsh, winget) gizli pencerede bir kez calisir.
    public static class Migration
    {
        /// Testler dis programlari sahtesiyle degistirir: (dosya, parametreler) -> cikis kodu
        public static Func<string, string, int> Runner;

        public static int Run(string file, string args, int seconds)
        {
            if (Runner != null) return Runner(file, args);
            ProcessStartInfo i = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (Process p = Process.Start(i))
            {
                p.OutputDataReceived += delegate { }; p.ErrorDataReceived += delegate { };
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(seconds * 1000)) { try { p.Kill(); } catch (InvalidOperationException) { } catch (Win32Exception) { } return -1; }
                return p.ExitCode;
            }
        }

        public static string System32(string exe) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exe); }
        public static string Winget { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe"); } }

        public class Result { public int Drivers = -1, Wifi = -1; public bool Programs, WingetList, License; public long Bytes; public List<string> Notes = new List<string>(); }

        /// Yedegi klasore yazar; adim adim durum bildirir
        public static Result Backup(string folder, Action<string> step)
        {
            Result r = new Result();
            Directory.CreateDirectory(folder);
            step("Program listesi yazılıyor…");
            List<Installed> apps = InstalledList.Read().OrderBy(x => x.Name).ToList();
            File.WriteAllLines(Path.Combine(folder, "programlar.txt"), new[] { "Kurulu programlar – " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"), "" }.Concat(apps.Select(a => a.Name + (a.Version == "" ? "" : " " + a.Version) + (a.Publisher == "" ? "" : "  (" + a.Publisher + ")"))).ToArray(), Encoding.UTF8);
            r.Programs = true;
            if (File.Exists(Winget) || Runner != null)
            {
                step("Yeniden kurulabilecek programlar (winget) yazılıyor…");
                string json = Path.Combine(folder, "programlar-winget.json");
                r.WingetList = Run(Winget, "export -o \"" + json + "\" --accept-source-agreements --disable-interactivity", 300) == 0 && (File.Exists(json) || Runner != null);
            }
            step("Wi-Fi ağları ve şifreleri yazılıyor…");
            string wifi = Path.Combine(folder, "WiFi");
            Directory.CreateDirectory(wifi);
            Run(System32("netsh.exe"), "wlan export profile key=clear folder=\"" + wifi + "\"", 60);
            string[] profiles = Directory.GetFiles(wifi, "*.xml");
            r.Wifi = profiles.Length;
            if (profiles.Length > 0)
            {
                List<string> lines = new List<string> { "Kayıtlı Wi-Fi ağları ve şifreleri – BU DOSYAYI KİMSEYLE PAYLAŞMA", "" };
                foreach (string p in profiles)
                {
                    string x = File.ReadAllText(p);
                    Match n = Regex.Match(x, "<name>([^<]*)</name>"), k = Regex.Match(x, "<keyMaterial>([^<]*)</keyMaterial>");
                    lines.Add((n.Success ? System.Net.WebUtility.HtmlDecode(n.Groups[1].Value) : Path.GetFileNameWithoutExtension(p)) + "\t" + (k.Success ? System.Net.WebUtility.HtmlDecode(k.Groups[1].Value) : "(şifresiz ya da kurumsal ağ)"));
                }
                File.WriteAllLines(Path.Combine(folder, "wifi-sifreleri.txt"), lines.ToArray(), Encoding.UTF8);
            }
            else { try { Directory.Delete(wifi); } catch (IOException) { } r.Notes.Add("Kayıtlı Wi-Fi ağı yok."); }
            step("Sürücüler yazılıyor; birkaç dakika sürebilir…");
            string drivers = Path.Combine(folder, "Suruculer");
            Directory.CreateDirectory(drivers);
            int code = Run(System32("pnputil.exe"), "/export-driver * \"" + drivers + "\"", 1800);
            r.Drivers = Directory.GetFiles(drivers, "*.inf", SearchOption.AllDirectories).Length;
            if (code != 0 && r.Drivers == 0) r.Notes.Add("Sürücüler yazılamadı (pnputil hata " + code + ").");
            step("Lisans bilgisi yazılıyor…");
            File.WriteAllText(Path.Combine(folder, "lisans.txt"), License.Text(License.Read()), Encoding.UTF8);
            r.License = true;
            File.WriteAllText(Path.Combine(folder, "OKU-BENI.txt"), ReadMe(r), Encoding.UTF8);
            r.Bytes = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            return r;
        }

        static string ReadMe(Result r)
        {
            return "Arka Plan Bekçisi ile alınan format öncesi yedek – " + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + "\r\n\r\n" +
                "Formattan sonra Arka Plan Bekçisi'ni aç: Araçlar > Yedek > \"Yedeği geri yükle\" ve bu klasörü seç. Sürücüleri ve Wi-Fi ağlarını kurar, istersen programları yeniden yükler.\r\n\r\n" +
                "İçindekiler:\r\n" +
                "  Suruculer\\          bu bilgisayarın sürücüleri (" + Math.Max(0, r.Drivers) + " adet)\r\n" +
                "  WiFi\\, wifi-sifreleri.txt   kayıtlı Wi-Fi ağları ve şifreleri – kimseyle paylaşma\r\n" +
                "  programlar.txt       kurulu programların listesi\r\n" +
                (r.WingetList ? "  programlar-winget.json   winget ile yeniden kurulabilecek programlar\r\n" : "") +
                "  lisans.txt           Windows lisansı ve ürün anahtarı\r\n\r\n" +
                "Elle kurmak istersen (yönetici komut isteminde):\r\n" +
                "  pnputil /add-driver \"<bu klasör>\\Suruculer\\*.inf\" /subdirs /install\r\n" +
                "  netsh wlan add profile filename=\"<bu klasör>\\WiFi\\<dosya>.xml\" user=all\r\n" +
                (r.WingetList ? "  winget import -i \"<bu klasör>\\programlar-winget.json\"\r\n" : "");
        }

        /// Yedek klasorunde neler var
        public static string[] Contents(string folder, out int drivers, out int wifi, out bool programs)
        {
            string d = Path.Combine(folder, "Suruculer"), w = Path.Combine(folder, "WiFi");
            drivers = Directory.Exists(d) ? Directory.GetFiles(d, "*.inf", SearchOption.AllDirectories).Length : 0;
            string[] profiles = Directory.Exists(w) ? Directory.GetFiles(w, "*.xml") : new string[0];
            wifi = profiles.Length;
            programs = File.Exists(Path.Combine(folder, "programlar-winget.json"));
            return profiles;
        }

        public static string Restore(string folder, Action<string> step)
        {
            int drivers, wifi; bool programs;
            string[] profiles = Contents(folder, out drivers, out wifi, out programs);
            List<string> done = new List<string>();
            if (drivers > 0)
            {
                step("Sürücüler kuruluyor; birkaç dakika sürebilir…");
                int code = Run(System32("pnputil.exe"), "/add-driver \"" + Path.Combine(folder, "Suruculer") + "\\*.inf\" /subdirs /install", 1800);
                // 3010: kuruldu, yeniden baslatma gerekiyor; 259: eklenecek yeni surucu yok
                done.Add(code == 0 || code == 3010 || code == 259 ? "✓ Sürücüler kuruldu" + (code == 3010 ? " (bilgisayarı yeniden başlat)" : "") : "Sürücülerin bir kısmı kurulamadı (hata " + code + ")");
            }
            if (wifi > 0)
            {
                step("Wi-Fi ağları ekleniyor…");
                int ok = profiles.Count(p => Run(System32("netsh.exe"), "wlan add profile filename=\"" + p + "\" user=all", 30) == 0);
                done.Add("✓ " + ok + " / " + wifi + " Wi-Fi ağı eklendi");
            }
            return done.Count == 0 ? "Bu klasörde geri yüklenecek sürücü ya da Wi-Fi ağı bulunamadı." : string.Join(". ", done.ToArray()) + ".";
        }
    }

    /// Windows geri yukleme noktasi (SystemRestore, yonetici)
    public static class RestorePoints
    {
        /// Testler sahte verir
        public static Func<string, int> Create;
        public static Func<DateTime> Latest;

        public static DateTime Last()
        {
            if (Latest != null) return Latest();
            DateTime last = DateTime.MinValue;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\default", "SELECT CreationTime FROM SystemRestore"))
                using (ManagementObjectCollection c = s.Get())
                    foreach (ManagementBaseObject o in c)
                        using (o)
                        {
                            DateTime t = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["CreationTime"]));
                            if (t > last) last = t;
                        }
            }
            catch (ManagementException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            catch (FormatException) { }
            catch (ArgumentOutOfRangeException) { }
            return last;
        }

        /// 0: basarili; diger: Windows'un hata kodu
        public static int Make(string description)
        {
            if (Create != null) return Create(description);
            using (ManagementClass c = new ManagementClass(@"root\default", "SystemRestore", null))
            using (ManagementBaseObject p = c.GetMethodParameters("CreateRestorePoint"))
            {
                p["Description"] = description; p["RestorePointType"] = 12; p["EventType"] = 100; // MODIFY_SETTINGS, BEGIN_SYSTEM_CHANGE
                using (ManagementBaseObject r = c.InvokeMethod("CreateRestorePoint", p, null))
                    return Convert.ToInt32(r["ReturnValue"]);
            }
        }
    }

    public partial class MainForm
    {
        Label backupState, restoreState, pointState;
        Button backupButton, restoreButton, pointButton;
        /// Testler klasor secimini buradan yanitlar
        public static Func<string, string> FolderAnswer;
        public bool BackupBusy { get; private set; }

        void SetupBackupTools()
        {
            Group("Yedek");
            backupButton = Tool("Yedekle…", MakeBackup);
            backupButton.AccessibleName = "Format öncesi yedek";
            backupState = AddTool("Format öncesi yedek", "Sürücüleri, kayıtlı Wi-Fi ağlarını (şifreleriyle), kurulu programların listesini ve Windows lisans anahtarını bir klasöre yazar. USB belleğe ya da başka bir diske kaydet. Yönetici izni ister.", backupButton);
            restoreButton = Tool("Geri yükle…", RestoreBackup);
            restoreButton.AccessibleName = "Yedeği geri yükle";
            restoreState = AddTool("Yedeği geri yükle (formattan sonra)", "Aldığın yedeği seç: sürücüleri kurar, Wi-Fi ağlarını ekler, istersen programları winget ile yeniden yükler. Yönetici izni ister.", restoreButton);
            pointButton = Tool("Oluştur", MakeRestorePoint);
            pointButton.AccessibleName = "Geri yükleme noktası oluştur";
            Button back = Tool("Geri dön…", () => { if (Ask("Windows'un \"Sistem Geri Yükleme\" penceresi açılsın mı?\n\nOradan bir nokta seçersen bilgisayar o güne döner ve yeniden başlar. Belgelerin ve fotoğrafların silinmez; o günden sonra kurulan programlar kalkar.")) OpenProgram(Migration.System32("rstrui.exe"), ""); });
            back.AccessibleName = "Geri yükleme noktasına dön";
            pointState = AddTool("Geri yükleme noktası", "Büyük bir değişiklikten önce Windows'un o anki halini saklar; sorun çıkarsa \"Geri dön\" ile o güne dönersin. Belgelerine dokunmaz. Yönetici izni ister.", pointButton, back);
        }

        void OpenProgram(string file, string args)
        {
            if (Launch != null) { Launch(file, args); return; }
            try { using (Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true })) { } }
            catch (Win32Exception e) { if (e.NativeErrorCode != 1223) Say("Açılamadı:\n" + e.Message); }
        }

        string ChooseFolder(string text)
        {
            if (FolderAnswer != null) return FolderAnswer(text);
            using (FolderBrowserDialog d = new FolderBrowserDialog { Description = text, ShowNewFolderButton = true, SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
                return d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : null;
        }

        void MakeBackup()
        {
            if (BackupBusy) return;
            if (!IsAdmin && !PretendAdmin) { Denied("Format öncesi yedek, sürücüleri ve Wi-Fi şifrelerini almak için yönetici izni istiyor."); return; }
            string parent = ChooseFolder("Yedeğin yazılacağı yeri seç. Formatta silinmemesi için USB bellek ya da başka bir disk seç.");
            if (parent == null) return;
            string folder = Path.Combine(parent, "Format yedeği " + DateTime.Now.ToString("yyyy-MM-dd HH.mm"));
            string system = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            if (!Ask("Yedek şu klasöre yazılsın mı?\n" + folder + "\n\n" + (folder.StartsWith(system, StringComparison.OrdinalIgnoreCase) ? "Dikkat: bu klasör Windows'un diskinde; formattan önce USB belleğe ya da başka bir diske kopyalamazsan silinir.\n\n" : "") +
                "Wi-Fi şifreleri dosyada açık yazıyla durur; klasörü kimseyle paylaşma. Sürücüler birkaç dakika sürebilir.")) return;
            BackupBusy = true;
            backupButton.Enabled = restoreButton.Enabled = false;
            Migration.Result r = null;
            Background(() => { r = Migration.Backup(folder, s => BeginInvoke(new Action(() => backupState.Text = s))); }, () =>
            {
                BackupBusy = false;
                backupButton.Enabled = restoreButton.Enabled = true;
                if (r == null) { backupState.Text = "Yedek tamamlanamadı."; return; }
                backupState.Text = "✓ Yedeklendi: " + Math.Max(0, r.Drivers) + " sürücü, " + Math.Max(0, r.Wifi) + " Wi-Fi ağı, " + Amount(r.Bytes) + "." + (r.Notes.Count > 0 ? " " + string.Join(" ", r.Notes.ToArray()) : "");
                Note("Yedek › Format öncesi yedek alındı", folder + " (" + Amount(r.Bytes) + "). Bilgisayarda bir şey değişmedi; istemezsen klasörü silebilirsin.");
                if (Launch == null && Ask("Yedek hazır (" + Amount(r.Bytes) + "). Klasör açılsın mı?")) OpenFolder(folder);
            });
        }

        void RestoreBackup()
        {
            if (BackupBusy) return;
            if (!IsAdmin && !PretendAdmin) { Denied("Sürücüleri ve Wi-Fi ağlarını kurmak yönetici izni istiyor."); return; }
            string folder = ChooseFolder("Daha önce aldığın \"Format yedeği\" klasörünü seç.");
            if (folder == null) return;
            int drivers, wifi; bool programs;
            Migration.Contents(folder, out drivers, out wifi, out programs);
            if (drivers == 0 && wifi == 0 && !programs) { Say("Bu klasörde yedek bulunamadı. Arka Plan Bekçisi'nin yazdığı \"Format yedeği …\" klasörünü seç."); return; }
            if (drivers + wifi > 0 && Ask("Şunlar kurulsun mu?\n\n" + (drivers > 0 ? "• " + drivers + " sürücü\n" : "") + (wifi > 0 ? "• " + wifi + " Wi-Fi ağı\n" : "") + "\nVar olan sürücülerin daha yenisi varsa Windows onları korur."))
            {
                BackupBusy = true;
                backupButton.Enabled = restoreButton.Enabled = false;
                string r = null;
                Background(() => { r = Migration.Restore(folder, s => BeginInvoke(new Action(() => restoreState.Text = s))); }, () =>
                {
                    BackupBusy = false;
                    backupButton.Enabled = restoreButton.Enabled = true;
                    restoreState.Text = r ?? "Geri yükleme tamamlanamadı.";
                    if (r != null) Note("Yedek › Sürücüler ve Wi-Fi geri yüklendi", folder + ": " + r);
                    AskPrograms(folder, programs);
                });
            }
            else AskPrograms(folder, programs);
        }

        void AskPrograms(string folder, bool programs)
        {
            if (!programs || !Ask("Yedekteki programlar winget ile yeniden kurulsun mu?\n\nSiyah bir pencerede tek tek indirilip kurulur; internet ister ve uzun sürebilir. Zaten kurulu olanlar atlanır.")) return;
            Note("Yedek › Programların kurulumu başlatıldı", "winget ile " + folder + " klasöründeki listeden; kurulan programı Ayarlar > Uygulamalar'dan kaldırabilirsin.");
            OpenConsole("winget import -i \"" + Path.Combine(folder, "programlar-winget.json") + "\" --accept-package-agreements --accept-source-agreements", false);
        }

        /// Gorunur komut penceresi; is bitince pencere acik kalir
        void OpenConsole(string command, bool admin)
        {
            if (Launch != null) { Launch("cmd.exe", "/k " + command); return; }
            try { using (Process.Start(new ProcessStartInfo("cmd.exe", "/k " + command) { UseShellExecute = true, Verb = admin ? "runas" : "" })) { } }
            catch (Win32Exception e) { if (e.NativeErrorCode != 1223) Say("Açılamadı:\n" + e.Message); }
        }

        void MakeRestorePoint()
        {
            if (!IsAdmin && !PretendAdmin) { Denied("Geri yükleme noktası oluşturmak yönetici izni istiyor."); return; }
            if (!Ask("Şimdi bir geri yükleme noktası oluşturulsun mu?\n\nBirkaç dakika sürebilir. Windows günde en çok bir nokta oluşturur.")) return;
            pointButton.Enabled = false;
            pointState.Text = "Oluşturuluyor…";
            int code = -1;
            DateTime before = DateTime.MinValue, after = DateTime.MinValue;
            Background(() => { before = RestorePoints.Last(); code = RestorePoints.Make("Arka Plan Bekçisi"); after = RestorePoints.Last(); }, () =>
            {
                pointButton.Enabled = true;
                if (code == 0 && after > before) { pointState.Text = "✓ Oluşturuldu (" + after.ToString("dd.MM.yyyy HH:mm") + ")"; Note("Yedek › Geri yükleme noktası oluşturuldu", "Adı \"Arka Plan Bekçisi\"; Windows eskileri yer gerektikçe kendisi siler."); }
                else if (code == 0) pointState.Text = "Windows yeni nokta yazmadı: son 24 saatte zaten bir nokta var" + (after == DateTime.MinValue ? "." : " (" + after.ToString("dd.MM.yyyy HH:mm") + ").");
                else
                {
                    pointState.Text = "Oluşturulamadı (hata " + code + ").";
                    if (Ask("Geri yükleme noktası oluşturulamadı. Bu diskte \"Sistem koruması\" kapalı olabilir.\n\nAçmak için Windows'un \"Sistem koruması\" penceresi açılsın mı? Orada diski seçip \"Yapılandır\" > \"Sistem korumasını aç\" demen yeterli."))
                        OpenProgram(Migration.System32("SystemPropertiesProtection.exe"), "");
                }
            });
        }
    }
}
