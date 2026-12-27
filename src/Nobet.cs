// Tarayici nobeti: cerez ve sifre dosyalarini hangi programin actigini bulur.
// Program arkada beklemez. Dosyalara Windows'un kendi "denetim" isareti konur; kimin okudugunu Windows Guvenlik gunlugune
// yazar (olay 4663), biz yonetici olarak acilinca oradan okuruz. Dosyalarin icine hic bakilmaz.
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace ArkaPlanBekcisi
{
    /// Tarayici verisini acan bir program
    public class Visit
    {
        public string Program, Browser;
        public HashSet<string> What = new HashSet<string>(); // Çerezler, Şifreler...
        public DateTime First, Last;
        public int Count;
        public bool Approved;
        public string Key { get { return Program.ToLowerInvariant() + "|" + Browser; } }
        public string Name { get { return Program.Substring(Program.LastIndexOf('\\') + 1); } }
    }

    public class GuardFile { public string Path, Browser, What; }

    public class Guard
    {
        readonly string setup, seen;
        public readonly Dictionary<string, Visit> Visits = new Dictionary<string, Visit>();
        public bool On;
        public int Original;          // denetim ayarinin nobetten onceki degeri
        public DateTime Since, Read;  // ne zamandan beri; gunluk en son ne zaman okundu
        long record;                  // okunan son olay

        public Guard(string folder)
        {
            setup = Path.Combine(folder, "nobet.txt");
            seen = Path.Combine(folder, "nobet-gorulen.txt");
            try { Load(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ---- Dosyalar ----
        static readonly string[][] Kinds =
        {
            new[] { @"Network\Cookies", "Oturumlar (çerezler)" }, new[] { "Cookies", "Oturumlar (çerezler)" },
            new[] { "Login Data", "Kayıtlı şifreler" }, new[] { "Login Data For Account", "Kayıtlı şifreler" }, new[] { "Web Data", "Form ve kart bilgileri" },
        };
        static readonly string[][] FirefoxKinds = { new[] { "cookies.sqlite", "Oturumlar (çerezler)" }, new[] { "key4.db", "Kayıtlı şifreler" } };

        public static List<GuardFile> Files()
        {
            List<GuardFile> all = new List<GuardFile>();
            foreach (Extensions.Browser b in Extensions.Browsers())
            {
                if (!Directory.Exists(b.Folder)) continue;
                List<string> places = new List<string>(Directory.GetDirectories(b.Folder));
                if (b.Name == "Opera") foreach (string p in places.ToArray()) places.AddRange(Directory.GetDirectories(p)); // Opera Stable\Default
                foreach (string p in places) Look(all, p, b.Name, Kinds);
            }
            string firefox = Extensions.Roaming + @"\Mozilla\Firefox\Profiles";
            if (Directory.Exists(firefox)) foreach (string p in Directory.GetDirectories(firefox)) Look(all, p, "Firefox", FirefoxKinds);
            return all;
        }

        static void Look(List<GuardFile> all, string folder, string browser, string[][] names)
        {
            foreach (string[] n in names) if (File.Exists(folder + "\\" + n[0])) all.Add(new GuardFile { Path = folder + "\\" + n[0], Browser = browser, What = n[1] });
        }

        static readonly string[][] Owners =
        {
            new[] { "Chrome", "chrome.exe", "Google" }, new[] { "Edge", "msedge.exe", "Microsoft" }, new[] { "Brave", "brave.exe", "Brave" }, new[] { "Vivaldi", "vivaldi.exe", "Vivaldi" },
            new[] { "Yandex", "browser.exe", "Yandex" }, new[] { "Opera", "opera.exe", "Opera" }, new[] { "Firefox", "firefox.exe", "Mozilla" },
        };

        /// Tarayicinin kendisi mi? Ad taklit edilebilir: imza da tutmali. Yavas olabilir.
        public static bool IsOwner(string program, string browser)
        {
            foreach (string[] o in Owners)
                if (o[0] == browser && program.EndsWith("\\" + o[1], StringComparison.OrdinalIgnoreCase))
                {
                    FileFacts f = Signature.Get(program);
                    return f.Signed && f.Publisher.IndexOf(o[2], StringComparison.OrdinalIgnoreCase) >= 0;
                }
            return false;
        }

        // ---- Gorulenler ----
        public void Add(string program, string file, DateTime time, List<GuardFile> files)
        {
            GuardFile g = files.Find(x => x.Path.Equals(file, StringComparison.OrdinalIgnoreCase));
            if (g == null || string.IsNullOrEmpty(program)) return;
            Visit v = new Visit { Program = program, Browser = g.Browser, First = time }, old;
            if (Visits.TryGetValue(v.Key, out old)) v = old; else Visits[v.Key] = v;
            v.What.Add(g.What);
            v.Count++;
            if (time > v.Last) v.Last = time;
        }

        public void Approve(Visit v, bool yes) { v.Approved = yes; Save(); }

        // ---- Windows denetimi (yonetici ister) ----
        const string Log = "Security";
        static Guid fileSystem = new Guid("0CCE921D-69AE-11D9-BED3-505054503030"); // "Dosya Sistemi" denetimi
        const int Success = 1, None = 4;

        [StructLayout(LayoutKind.Sequential)] struct AuditPolicy { public Guid Sub; public int Value; public Guid Category; }
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool AuditQuerySystemPolicy(ref Guid sub, int count, out IntPtr policy);
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool AuditSetSystemPolicy(ref AuditPolicy policy, int count);
        [DllImport("advapi32.dll")] static extern void AuditFree(IntPtr p);
        [DllImport("ntdll.dll")] static extern int RtlAdjustPrivilege(int privilege, bool enable, bool thread, out bool before);

        static void Privilege() { bool before; if (RtlAdjustPrivilege(8, true, false, out before) != 0) throw new UnauthorizedAccessException(); } // SeSecurityPrivilege

        public static int PolicyNow() { return Policy(); }

        static int Policy()
        {
            Privilege();
            IntPtr p;
            if (!AuditQuerySystemPolicy(ref fileSystem, 1, out p)) throw new System.ComponentModel.Win32Exception();
            try { return ((AuditPolicy)Marshal.PtrToStructure(p, typeof(AuditPolicy))).Value & 3; }
            finally { AuditFree(p); }
        }

        static void SetPolicy(int value)
        {
            Privilege();
            AuditPolicy p = new AuditPolicy { Sub = fileSystem, Value = value == 0 ? None : value };
            if (!AuditSetSystemPolicy(ref p, 1)) throw new System.ComponentModel.Win32Exception();
            if (Policy() != value) throw new InvalidOperationException("Windows denetim ayarını kabul etmedi; bilgisayarı bir kurum yönetiyor olabilir.");
        }

        static readonly FileSystemAuditRule rule = new FileSystemAuditRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.ReadData, AuditFlags.Success);

        static bool Marked(FileSecurity s)
        {
            foreach (FileSystemAuditRule r in s.GetAuditRules(true, false, typeof(SecurityIdentifier)))
                if (r.IdentityReference.Equals(rule.IdentityReference) && (r.AuditFlags & AuditFlags.Success) != 0 && (r.FileSystemRights & FileSystemRights.ReadData) != 0) return true;
            return false;
        }

        /// Yalnizca denetim isareti eklenir ya da kaldirilir; dosyanin icerigi ve erisim izinleri degismez
        static void Mark(string file, bool on)
        {
            FileSecurity s = File.GetAccessControl(file, AccessControlSections.Audit);
            if (Marked(s) == on) return;
            if (on) s.AddAuditRule(rule); else s.RemoveAuditRuleSpecific(rule);
            File.SetAccessControl(file, s);
        }

        static long Newest()
        {
            EventLogInformation i = EventLogSession.GlobalSession.GetLogInformation(Log, PathType.LogName);
            return (i.OldestRecordNumber ?? 1) + (i.RecordCount ?? 0) - 1;
        }

        static readonly string[] fields = { "Event/EventData/Data[@Name='ProcessName']", "Event/EventData/Data[@Name='ObjectName']" };

        /// after'dan sonraki dosya olaylari; okunan son olayin numarasini dondurur
        static long Events(long after, Action<string, string, DateTime> found)
        {
            long newest = Newest();
            if (newest < after) after = 0; // gunluk temizlenmis
            using (EventLogPropertySelector select = new EventLogPropertySelector(fields))
            using (EventLogReader r = new EventLogReader(new EventLogQuery(Log, PathType.LogName, "*[System[(EventID=4663) and (EventRecordID>" + after + ")]]")))
                while (true)
                {
                    using (EventLogRecord e = (EventLogRecord)r.ReadEvent())
                    {
                        if (e == null) return Math.Max(after, newest);
                        IList<object> v = e.GetPropertyValues(select);
                        newest = Math.Max(newest, e.RecordId ?? 0);
                        found(v[0] as string ?? "", v[1] as string ?? "", e.TimeCreated ?? DateTime.Now);
                    }
                }
        }

        /// Windows gercekten kayit tutuyor mu: isaretli bir deneme dosyasini kendimiz okuyup gunlukte ararız
        static bool Works(string folder)
        {
            string file = Path.Combine(folder, "nobet-deneme-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(file, "deneme");
            try
            {
                long from = Newest();
                Mark(file, true);
                File.ReadAllText(file);
                for (int i = 0; i < 25; i++)
                {
                    bool ok = false;
                    Events(from, (p, f, t) => ok |= f.EndsWith(Path.GetFileName(file), StringComparison.OrdinalIgnoreCase));
                    if (ok) return true;
                    Thread.Sleep(200);
                }
                return false;
            }
            finally { File.Delete(file); }
        }

        /// Yavas (birkac saniye); arka planda cagirin. Olmazsa her sey eski haline doner.
        public void Start()
        {
            List<GuardFile> files = Files();
            if (files.Count == 0) throw new InvalidOperationException("Bu bilgisayarda izlenecek bir tarayıcı bulunamadı.");
            Original = Policy();
            On = true;
            Since = DateTime.Now;
            SaveSetup(); // once asil deger yazilir
            try
            {
                SetPolicy(Original | Success);
                if (!Works(Path.GetDirectoryName(setup))) throw new InvalidOperationException("Windows dosya kayıtlarını tutmadı, bu yüzden nöbet başlatılmadı ve her şey eski haline getirildi.");
                record = Newest();
                foreach (GuardFile f in files) Mark(f.Path, true);
                Read = DateTime.Now;
                Save();
            }
            catch { Stop(); throw; }
        }

        public void Stop()
        {
            foreach (GuardFile f in Files())
                try { Mark(f.Path, false); }
                catch (FileNotFoundException) { }
            SetPolicy(Original);
            On = false;
            SaveSetup();
        }

        /// Gunlugu okur; yeni acilan tarayici profiline ya da yeniden olusan dosyaya da isaret koyar
        public void Update()
        {
            if (!On) return;
            List<GuardFile> files = Files();
            record = Events(record, (p, f, t) => Add(p, f, t, files));
            if ((Policy() & Success) == 0) SetPolicy(Original | Success); // baska bir program ya da guncelleme kapatmis
            foreach (GuardFile f in files) Mark(f.Path, true);
            Read = DateTime.Now;
            Save();
        }

        // ---- Kayit ----
        void SaveSetup()
        {
            Fields.Save(setup, new List<string> { Fields.Join(On ? "acik" : "kapali", Original.ToString(), Fields.Time(Since)) });
            Yedek.Save(setup);
        }

        public void Save()
        {
            List<string> l = new List<string> { Fields.Join("#okundu", record.ToString(), Fields.Time(Read)) };
            foreach (Visit v in Visits.Values) l.Add(Fields.Join(v.Program, v.Browser, string.Join("\n", new List<string>(v.What).ToArray()), Fields.Time(v.First), Fields.Time(v.Last), v.Count.ToString(), v.Approved ? "1" : "0"));
            Fields.Save(seen, l);
        }

        void Load()
        {
            if (File.Exists(setup))
            {
                string[] p = Fields.Split(File.ReadAllText(setup, Encoding.UTF8).Trim('\r', '\n'));
                if (p.Length == 3 && int.TryParse(p[1], out Original)) { On = p[0] == "acik"; Since = Fields.Time(p[2]); }
            }
            if (!File.Exists(seen)) return;
            foreach (string line in File.ReadAllLines(seen, Encoding.UTF8))
            {
                string[] p = Fields.Split(line);
                if (p[0] == "#okundu" && p.Length == 3) { long.TryParse(p[1], out record); Read = Fields.Time(p[2]); continue; }
                int n;
                if (p.Length != 7 || !int.TryParse(p[5], out n)) continue;
                Visit v = new Visit { Program = p[0], Browser = p[1], First = Fields.Time(p[3]), Last = Fields.Time(p[4]), Count = n, Approved = p[6] == "1" };
                v.What.UnionWith(p[2].Split('\n'));
                Visits[v.Key] = v;
            }
        }
    }
}
