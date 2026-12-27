// Kendiliginden calisanlardan yeni eklenen, degisen ve supheli olanlari bulur.
// Istege bagli uyari (Watch) da buradadir; varsayilan olarak kapalidir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public static class Suspicion
    {
        static bool Has(string text, string pattern) { return Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }

        /// Imza denetledigi icin yavas olabilir; arka planda cagirin
        public static List<string> Reasons(Entry e)
        {
            List<string> all = new List<string>(e.Alarms);
            if (e.Kind == Kind.Eklenti) return all; // komut degil, izin yazisi
            if (e.Commands.Count == 0) Check(e.Command, e.File, all);
            else foreach (string c in e.Commands) Check(c, CommandLine.FileOf(c), all);
            return all;
        }

        static void Add(List<string> all, bool yes, string text) { if (yes && !all.Contains(text)) all.Add(text); }

        static void Check(string command, string file, List<string> all)
        {
            string text = Environment.ExpandEnvironmentVariables(command).Replace('/', '\\');
            string raw = Environment.ExpandEnvironmentVariables(command);
            string name = file.Substring(file.LastIndexOf('\\') + 1);
            FileFacts f = file != "" && Path.IsPathRooted(file) ? Signature.Get(file) : null;

            Add(all, f != null && f.Exists && !f.Signed, "Dijital imzası yok; kimin yaptığı doğrulanamıyor");
            Add(all, f != null && f.Exists && !f.Microsoft && Has(name, @"^(svchost|lsass|csrss|winlogon|services|smss|explorer|taskhostw?|dllhost|conhost|runtimebroker|spoolsv|dwm)\.exe$"), "Adı Windows dosyası gibi ama Microsoft'un değil");
            Add(all, Has(file, @"\\(temp|tmp|downloads)\\|\\users\\public\\"), "Geçici, indirilenler ya da ortak klasörden çalışıyor");

            bool shell = CommandLine.IsHost(file) || Has(raw, @"\b(powershell|pwsh|wscript|cscript|mshta)(\.exe)?\b");
            if (shell)
            {
                Add(all, Has(raw, @"\s[-/]w\w*\s+(h\w*|1)\b"), "Komutu gizli pencerede çalıştırıyor");
                Add(all, Has(raw, @"\s[-/](e|ec|en|enc|enco\w*)\s+[""']?[a-z0-9+/=]{16,}") || Has(raw, "frombase64string"), "Ne yaptığı okunmasın diye kodlanmış komut içeriyor");
                Add(all, Has(raw, @"https?://|downloadstring|downloadfile|downloaddata|\biex\b|\biwr\b|\birm\b|invoke-(expression|webrequest|restmethod)|start-bitstransfer"), "İnternetten bir şey indirip çalıştırabilir");
                Add(all, Has(raw, @"\bmshta(\.exe)?\b"), "Zararlı yazılımların sık kullandığı bir araçla (mshta) çalışıyor");
            }
            if (shell || Has(name, @"^(pythonw?|py|pyw|node|javaw?|autohotkey\w*|autoit\w*)\.exe$"))
            {
                // Aracin kendi yolu degil, calistirdigi sey onemli
                string rest = text;
                int i = file == "" ? -1 : text.IndexOf(file, StringComparison.OrdinalIgnoreCase);
                if (i >= 0) rest = text.Remove(i, file.Length);
                Add(all, Has(rest, @"\\(users|temp|tmp|programdata)\\"), "Kullanıcı klasöründeki bir komut dosyasını çalıştırıyor");
            }
        }
    }

    public class Known
    {
        public Kind Kind;
        public string Id, Name, Command, File, Publisher;
        public bool Approved;      // kullanici "taniyorum" dedi
        public int Pending;        // 0 taninan, 1 yeni, 2 ilk yonetici taramasinda goruldu
        public DateTime Noticed;   // yeni ya da degismis oldugu ne zaman fark edildi
    }

    public class Finding
    {
        public Entry Entry;
        public Known Before;       // degistiyse onceki hali
        public bool New, Changed, Fresh;
        public bool Familiar;      // kullanici "taniyorum" dedi, o zamandan beri degismedi
        public DateTime Noticed;
        public List<string> Reasons = new List<string>();
        public bool Suspicious { get { return Reasons.Count > 0; } }

        public string Status
        {
            get
            {
                if (Familiar) return "✓ Tanıyorsun";
                string s = New ? "Yeni" : Changed ? "Değişti" : "";
                return !Suspicious ? s : s == "" ? "Şüpheli" : s + ", şüpheli";
            }
        }
    }

    /// Taninanlar listesi. Dosya her islemde yeniden okunur: uyari denetimi de ayni dosyayi yazar.
    public class Baseline
    {
        readonly string file;
        Dictionary<string, Known> known;
        bool adminSeen;
        readonly HashSet<string> kinds = new HashSet<string>(); // daha once bakilan turler: yeni surumle gelen tur topluca "Yeni" gorunmesin
        public bool First;
        public List<Finding> Familiar = new List<Finding>(); // son denetimde: taninan ve degismeyenler

        public Baseline(string file) { this.file = file; }

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        // Surum numarasi degisince (Chrome, OneDrive...) "degisti" denmesin
        internal static string NoVersion(string s) { return Regex.Replace(Clean(s), @"\d+(\.\d+)+", "#").ToLowerInvariant(); }

        internal static string Key(Entry e)
        {
            string id = Clean(e.Id);
            if (e.Kind == Kind.Servis && e.Microsoft) id = Regex.Replace(id, "_[0-9a-f]{4,}$", "_#"); // her oturumda numarasi degisen kopya
            if (e.Kind == Kind.Servis && e.Signed) id = NoVersion(id);
            return e.Kind + "|" + id.ToLowerInvariant();
        }

        /// Gercekten Microsoft'un parcasi. Araciyla (powershell, cmd) calisan, \Microsoft\ klasorunde bile olsa sayilmaz.
        static bool Plain(Entry e) { return e.Microsoft && (!e.Host || e.TrustedHost) || Watch.IsOwn(e); }

        static bool Unknown(string publisher) { return publisher == "" || publisher == "Bilinmiyor" || publisher == "Dosya bulunamadı"; }

        static bool Differs(Known k, Entry e)
        {
            if (NoVersion(k.Command) != NoVersion(e.Command)) return true;
            if (Unknown(e.Publisher)) return false; // dosya su an okunamiyor olabilir
            if (NoVersion(k.File) != NoVersion(e.File)) return true;
            return k.Publisher != Clean(e.Publisher) && (!Unknown(k.Publisher) || !e.Signed);
        }

        static Known Make(Entry e) { return new Known { Kind = e.Kind, Id = Key(e).Substring(e.Kind.ToString().Length + 1), Name = Clean(e.Name), Command = Clean(e.Command), File = Clean(e.File), Publisher = Clean(e.Publisher) }; }

        /// Yavas olabilir; arka planda cagirin
        public List<Finding> Check(List<Entry> entries, bool admin)
        {
            Load();
            First = known.Count == 0;
            bool firstAdmin = admin && !adminSeen && !First, dirty = First || admin && !adminSeen;
            List<string> now = new List<string>(Enum.GetNames(typeof(Kind)));
            List<Finding> found = new List<Finding>(), familiar = new List<Finding>();
            foreach (Entry e in entries)
            {
                string key = Key(e);
                Known k;
                bool have = known.TryGetValue(key, out k);
                if ((First || !kinds.Contains(e.Kind.ToString())) && !have) { known[key] = k = Make(e); have = true; }
                if (Plain(e)) continue;
                Finding f = new Finding { Entry = e };
                if (!have)
                {
                    known[key] = k = Make(e);
                    k.Pending = firstAdmin ? 2 : 1;
                    k.Noticed = DateTime.Now;
                    f.Fresh = dirty = true;
                }
                f.New = k.Pending != 0;
                f.Changed = !f.New && Differs(k, e);
                if (f.Changed && k.Noticed == DateTime.MinValue) { k.Noticed = DateTime.Now; f.Fresh = dirty = true; }
                if (!f.New && !f.Changed && k.Noticed != DateTime.MinValue) { k.Noticed = DateTime.MinValue; dirty = true; } // eski haline donmus
                if (f.Changed) f.Before = k;
                f.Noticed = k.Noticed;
                if (!k.Approved || f.Changed) f.Reasons = Suspicion.Reasons(e);
                if (f.New || f.Changed || f.Suspicious) found.Add(f);
                else if (k.Approved) { f.Familiar = true; f.Reasons = Suspicion.Reasons(e); familiar.Add(f); }
            }
            Familiar = familiar;
            adminSeen |= admin;
            if (!kinds.IsSupersetOf(now)) { kinds.UnionWith(now); dirty = true; }
            if (dirty) Save();
            return found;
        }

        public bool SeenOnlyByAdmin(Entry e) { Known k; return known != null && known.TryGetValue(Key(e), out k) && k.Pending == 2; }

        public void Approve(IEnumerable<Entry> entries)
        {
            Load();
            foreach (Entry e in entries)
            {
                Known k = Make(e);
                k.Approved = true;
                known[Key(e)] = k;
            }
            Save();
        }

        /// "Artik tanimiyorum": supheliyse supheli, degilse yeni kayit gibi yeniden gosterilir
        public void Forget(Entry e, bool suspicious)
        {
            Load();
            Known k = Make(e);
            if (!suspicious) { k.Pending = 1; k.Noticed = DateTime.Now; }
            known[Key(e)] = k;
            Save();
        }

        void Load()
        {
            known = new Dictionary<string, Known>();
            adminSeen = false;
            kinds.Clear();
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                if (line == "#yonetici") { adminSeen = true; continue; }
                if (line.StartsWith("#tur\t")) { kinds.Add(line.Substring(5)); continue; }
                string[] p = line.Split('\t');
                Kind kind;
                int pending;
                if (p.Length != 9 || !Enum.TryParse(p[0], out kind) || !int.TryParse(p[7], out pending)) continue;
                DateTime noticed;
                if (!DateTime.TryParse(p[8], CultureInfo.InvariantCulture, DateTimeStyles.None, out noticed)) noticed = DateTime.MinValue;
                known[kind + "|" + p[1]] = new Known { Kind = kind, Id = p[1], Name = p[2], Command = p[3], File = p[4], Publisher = p[5], Approved = p[6] == "1", Pending = pending, Noticed = noticed };
            }
            if (kinds.Count == 0 && known.Count > 0) kinds.UnionWith(new[] { "Servis", "Acilis", "Magaza", "Gorev" }); // 1.7 ve oncesinin dosyasi
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            List<string> lines = new List<string>();
            if (adminSeen) lines.Add("#yonetici");
            foreach (string k in kinds) lines.Add("#tur\t" + k);
            foreach (KeyValuePair<string, Known> x in known)
            {
                Known k = x.Value;
                lines.Add(string.Join("\t", k.Kind.ToString(), k.Id, k.Name, k.Command, k.File, k.Publisher, k.Approved ? "1" : "0", k.Pending.ToString(),
                    k.Noticed == DateTime.MinValue ? "" : k.Noticed.ToString("s", CultureInfo.InvariantCulture)));
            }
            string temp = file + "." + Process.GetCurrentProcess().Id + ".yeni";
            File.WriteAllLines(temp, lines.ToArray(), Encoding.UTF8);
            if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
        }
    }

    /// Istege bagli uyari. Arka planda beklemez: Windows gorevi programi oturum acilinca ve yeni gorev
    /// eklenince "/denetle" ile calistirir; program bakar, gerekirse sorar ve kapanir.
    public static class Watch
    {
        public const string TaskPath = @"\ArkaPlanBekcisi Uyari";
        const string TaskLog = "Microsoft-Windows-TaskScheduler/Operational";
        public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ArkaPlanBekcisi");
        public static readonly string KnownFile = Path.Combine(Folder, "taninanlar.txt");
        // Masaustundeki exe'nin adi her surumde degistigi icin gorev sabit bir kopyayi calistirir
        static readonly string Copy = Path.Combine(Folder, "ArkaPlanBekcisi-Uyari.exe");

        public static bool Enabled() { dynamic t = WindowsStore.FindTask(TaskPath); return t != null && (bool)t.Enabled; }

        /// Gorev gecmisi kapaliysa Windows yeni gorevi haber veremez
        public static bool HistoryOn()
        {
            try { using (EventLogConfiguration c = new EventLogConfiguration(TaskLog)) return c.IsEnabled; }
            catch (EventLogException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static void EnableHistory()
        {
            using (EventLogConfiguration c = new EventLogConfiguration(TaskLog)) { c.IsEnabled = true; c.SaveChanges(); }
        }

        /// 2.16: uyari icin acilan gorev gecmisini eski haline (kapali) getirir
        public static void DisableHistory()
        {
            using (EventLogConfiguration c = new EventLogConfiguration(TaskLog)) { c.IsEnabled = false; c.SaveChanges(); }
        }

        public static string Xml(string exe, string user)
        {
            string query = "<QueryList><Query Id=\"0\" Path=\"" + TaskLog + "\"><Select Path=\"" + TaskLog + "\">*[System[(EventID=106)]]</Select></Query></QueryList>";
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<RegistrationInfo><Description>Arka Plan Bekçisi: yeni eklenen kendiliğinden çalışan kayıtları bildirir. Programın Güvenlik sekmesinden kapatılır.</Description></RegistrationInfo>" +
                "<Triggers><LogonTrigger><UserId>" + SecurityElement.Escape(user) + "</UserId><Delay>PT2M</Delay></LogonTrigger>" +
                "<EventTrigger><Subscription>" + SecurityElement.Escape(query) + "</Subscription><Delay>PT10S</Delay></EventTrigger></Triggers>" +
                "<Principals><Principal id=\"A\"><UserId>" + SecurityElement.Escape(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>Queue</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>" +
                "<Actions Context=\"A\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>/denetle</Arguments></Exec></Actions></Task>";
        }

        public static void Enable()
        {
            Directory.CreateDirectory(Folder);
            if (!Same(Application.ExecutablePath, Copy)) File.Copy(Application.ExecutablePath, Copy, true);
            WindowsStore.Scheduler().GetFolder("\\").RegisterTask(TaskPath.Substring(1), Xml(Copy, WindowsIdentity.GetCurrent().Name), 6, null, null, 3,
                // Yonetici olarak acilsa da kullanici gorebilsin ve kapatabilsin
                "D:(A;;FA;;;SY)(A;;FA;;;BA)(A;;FA;;;" + WindowsIdentity.GetCurrent().User.Value + ")");
        }

        public static void Disable()
        {
            WindowsStore.Scheduler().GetFolder("\\").DeleteTask(TaskPath.Substring(1), 0);
            try { File.Delete(Copy); }
            catch (IOException) { }                 // o an calisiyor; zararsiz kalinti
            catch (UnauthorizedAccessException) { }
        }

        /// Yeni surum acilinca uyarinin kullandigi kopya da yenilenir
        public static void Refresh()
        {
            try
            {
                if (!File.Exists(Copy) || Same(Application.ExecutablePath, Copy) || !Enabled()) return;
                if (new Version(FileVersionInfo.GetVersionInfo(Copy).FileVersion) < typeof(Watch).Assembly.GetName().Version) File.Copy(Application.ExecutablePath, Copy, true);
            }
            catch (IOException) { }                 // denetim o an calisiyor; sonraki acilista yenilenir
            catch (UnauthorizedAccessException) { }
        }

        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        /// Kendi uyari gorevimiz mi? Ada guvenilmez: komut ve dosyanin icerigi de ayni olmali.
        public static bool IsOwn(Entry e)
        {
            if (AutoStart.IsOwn(e)) return true;
            return e.Kind == Kind.Gorev && Same(e.Id, TaskPath) && e.Commands.Count == 1 && Same(e.Command, "\"" + Copy + "\" /denetle") && SameContent(Copy, Application.ExecutablePath);
        }

        internal static bool SameContent(string one, string two)
        {
            try
            {
                byte[] a = File.ReadAllBytes(one), b = File.ReadAllBytes(two);
                if (a.Length != b.Length) return false;
                for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static string Message(List<Finding> fresh)
        {
            StringBuilder s = new StringBuilder("Bilgisayarında kendiliğinden çalışan " + fresh.Count + " kayıt ya da eklenti eklendi veya değişti:\n\n");
            for (int i = 0; i < fresh.Count && i < 6; i++)
                s.Append("• " + fresh[i].Entry.Name + " (" + MainForm.KindText(fresh[i].Entry).ToLower() + ") — " + fresh[i].Status.ToLower() + "\n");
            if (fresh.Count > 6) s.Append("• ve " + (fresh.Count - 6) + " kayıt daha\n");
            return s + "\nAz önce bir program kurduysan ya da güncellediysen bu normaldir.\n\nGüvenlik sekmesi açılsın mı?";
        }

        /// "/denetle": pencere acmadan bakar
        public static void Run()
        {
            using (Process me = Process.GetCurrentProcess()) me.PriorityClass = ProcessPriorityClass.BelowNormal;
            List<Finding> fresh;
            try { fresh = new Baseline(KnownFile).Check(new WindowsStore().List(), MainForm.IsAdmin).FindAll(f => f.Fresh); }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException || e is COMException || e is SecurityException)) throw;
                MessageBox.Show("Güvenlik denetimi yapılamadı:\n" + e.Message, MainForm.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (fresh.Count == 0) return;
            // Bilerek en uste zorlanmaz: oyunun onune gecmesin, gorev cubugunda beklesin
            if (MessageBox.Show(Message(fresh), MainForm.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                using (Process.Start(Application.ExecutablePath, "/guvenlik")) { }
        }
    }
}
