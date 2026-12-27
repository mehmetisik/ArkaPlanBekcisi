// 2.13: format yedeği, geri yükleme noktası, gecikmeli başlatma, kullanımdaki dosya, güncellemeler, yinelenen dosyalar, sağlık raporu, lisans.
// Gercek surucu/Wi-Fi/gorev/geri yukleme noktasi islemi yapilmaz: hepsi sahte kancalarla denenir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    const string WingetSample =
        "\r   - \r   \\ \r" +
        "Name                                                               Id                              Version              Available            Source\r\n" +
        "---------------------------------------------------------------------------------------------------------------------------------------------------\r\n" +
        "Google Chrome                                                      Google.Chrome.EXE               159.0.8154.110       159.0.8154.113       winget\r\n" +
        "Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.32.31332 Microsoft.VCRedist.2015+.x64    14.32.31332.0        14.52.37029.0        winget\r\n" +
        "Ubisoft Connect                                                    Ubisoft.Connect                 < 175.4.0.13459      175.4.0.13459        winget\r\n" +
        "3 upgrades available.\r\n";

    const string WingetTurkish =
        "Ad            Kimlik            Sürüm   Kullanılabilir Kaynak\n" +
        "-----------------------------------------------------------\n" +
        "7-Zip 23.01   7zip.7zip         23.01   24.08          winget\n" +
        "\n1 yükseltme kullanılabilir.\n";

    static void More(MainForm f, string stem, string temp)
    {
        Func<string, bool> answer = MainForm.Answer;
        Action<string, string> launch = MainForm.Launch;
        bool pretend = MainForm.PretendAdmin;
        List<string> launched = new List<string>();
        try
        {
            MainForm.Answer = q => true;
            MainForm.Launch = (file, args) => launched.Add(file + " " + args);
            MainForm.PretendAdmin = true;

            // ---- Lisans ----
            License.Info li = License.Read();
            Check(li.Key == "" || Regex.IsMatch(li.Key, "^[A-Z0-9]{5}(-[A-Z0-9]{5}){4}$"), "urun anahtari okunur (" + (li.Key == "" ? "yok" : "bicim dogru") + ", " + li.Status + ")");
            Check(License.Mask("ABCDE-FGHIJ-KLMNO-PQRST-UVWXY") == "XXXXX-XXXXX-XXXXX-XXXXX-UVWXY" && License.IsGeneric("VK7JG-NPHTM-C97JM-9MPGT-3V66T"), "anahtar ekranda gizlenir, genel anahtar taninir");

            // ---- Format yedegi ----
            List<string> calls = new List<string>();
            Migration.Runner = (file, args) =>
            {
                calls.Add(Path.GetFileName(file) + " " + args);
                Match m = Regex.Match(args, "folder=\"([^\"]+)\"");
                if (args.StartsWith("wlan export") && m.Success) File.WriteAllText(Path.Combine(m.Groups[1].Value, "Wi-Fi-Ev.xml"), "<WLANProfile><name>Ev Agi</name><keyMaterial>gizli123</keyMaterial></WLANProfile>");
                m = Regex.Match(args, "/export-driver \\* \"([^\"]+)\"");
                if (m.Success) { Directory.CreateDirectory(Path.Combine(m.Groups[1].Value, "ses")); File.WriteAllText(Path.Combine(m.Groups[1].Value, @"ses\ses.inf"), "x"); }
                m = Regex.Match(args, "export -o \"([^\"]+)\"");
                if (m.Success) File.WriteAllText(m.Groups[1].Value, "{}");
                return 0;
            };
            string parent = temp + @"\yedekler";
            Directory.CreateDirectory(parent);
            MainForm.FolderAnswer = q => parent;
            Button backup = Find<Button>(f, x => x.AccessibleName == "Format öncesi yedek");
            f.SelectTab(MainForm.TabTools);
            f.Reveal(backup);
            backup.PerformClick();
            Wait(() => !f.BackupBusy, 60000);
            Application.DoEvents();
            string made = Directory.GetDirectories(parent).FirstOrDefault();
            Check(made != null && File.ReadAllText(made + @"\wifi-sifreleri.txt").Contains("Ev Agi\tgizli123") && File.Exists(made + @"\programlar.txt") && File.Exists(made + @"\lisans.txt") && File.Exists(made + @"\OKU-BENI.txt") && File.Exists(made + @"\programlar-winget.json"),
                "format yedegi Wi-Fi, program listesi, lisans ve aciklamayi yazar");
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ Yedeklendi: 1 sürücü, 1 Wi-Fi")) != null && calls.Exists(c => c.StartsWith("pnputil.exe /export-driver")), "yedek sonucu yazar: " + string.Join(";", calls.ToArray()));
            Print(f, stem + "31.png");
            calls.Clear();
            MainForm.FolderAnswer = q => made;
            Find<Button>(f, x => x.AccessibleName == "Yedeği geri yükle").PerformClick();
            Wait(() => !f.BackupBusy, 60000);
            Application.DoEvents();
            Check(calls.Exists(c => c.StartsWith("pnputil.exe /add-driver") && c.Contains("/subdirs /install")) && calls.Exists(c => c.StartsWith("netsh.exe wlan add profile")) && Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ Sürücüler kuruldu")) != null, "yedek geri yuklenir");
            Check(launched.Exists(x => x.StartsWith("cmd.exe /k winget import -i") && x.Contains("programlar-winget.json")), "programlar winget ile yeniden kurulur (gorunur pencerede)");
            MainForm.FolderAnswer = q => parent;
            Migration.Runner = null;

            // ---- Geri yukleme noktasi ----
            int seen = 0;
            RestorePoints.Create = d => 0;
            RestorePoints.Latest = () => seen++ == 0 ? new DateTime(2026, 1, 1) : DateTime.Now;
            Button point = Find<Button>(f, x => x.AccessibleName == "Geri yükleme noktası oluştur");
            point.PerformClick();
            Wait(() => point.Enabled, 10000);
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ Oluşturuldu")) != null, "geri yukleme noktasi olusturulur");
            RestorePoints.Latest = () => new DateTime(2026, 1, 1);
            point.PerformClick();
            Wait(() => point.Enabled, 10000);
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("Windows yeni nokta yazmadı")) != null, "Windows'un gunluk siniri anlatilir");
            launched.Clear();
            RestorePoints.Create = d => 1058;
            point.PerformClick();
            Wait(() => point.Enabled, 10000);
            Application.DoEvents();
            Check(launched.Exists(x => x.Contains("SystemPropertiesProtection.exe")), "sistem korumasi kapaliysa ayari acmayi onerir");
            Find<Button>(f, x => x.AccessibleName == "Geri yükleme noktasına dön").PerformClick();
            Check(launched.Exists(x => x.Contains("rstrui.exe")), "geri donmek icin Windows'un kendi penceresi acilir");
            RestorePoints.Create = null; RestorePoints.Latest = null;

            // ---- Gecikmeli baslatma ----
            string delayFile = temp + @"\gecikmeli-deneme.txt";
            List<string> tasks = new List<string>();
            Delays.Scheduler = (path, xml) => tasks.Add(path + "|" + (xml ?? "SIL"));
            Delays dl = new Delays(delayFile);
            Entry e = new Entry { Kind = Kind.Acilis, Id = "HKCU|Run|Deneme", Name = "Deneme Programı", Command = "\"C:\\Deneme Klasoru\\a.exe\" --sessiz" };
            Delayed dd = dl.Add(e, 60);
            Check(tasks.Count == 1 && tasks[0].StartsWith(Delays.Prefix) && tasks[0].Contains("<Delay>PT60S</Delay>") && tasks[0].Contains("<Command>C:\\Deneme Klasoru\\a.exe</Command>") && tasks[0].Contains("<Arguments>--sessiz</Arguments>") && tasks[0].Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>") && tasks[0].Contains("LeastPrivilege"),
                "gecikmeli gorev: 60 sn sonra, sure siniri yok, yonetici olmadan");
            Delays again = new Delays(delayFile);
            Entry task = new Entry { Kind = Kind.Gorev, Id = dd.Task, File = "C:\\Deneme Klasoru\\a.exe", Commands = new List<string> { "x" } };
            Entry fake = new Entry { Kind = Kind.Gorev, Id = dd.Task, File = "C:\\Kotu\\virus.exe", Commands = new List<string> { "x" } };
            Check(again.Of(e.Id) != null && again.Ours(task) && !again.Ours(fake), "gecikmeli gorev kaydi saklanir; ayni adla baska dosya calistiran gorev gizlenmez");
            string[] sp = Delays.Split("C:\\Program Files\\X\\a.exe -m");
            Check(sp[0] == "C:\\Program Files\\X\\a.exe" && sp[1] == "-m", "acilis komutu dosya ve parametreye ayrilir");
            int removed = again.Tidy(new FakeRunStore(States.Acik));
            Check(removed == 1 && tasks.Count == 2 && tasks[1].EndsWith("|SIL") && new Delays(delayFile).Items.Count == 0, "acilis kaydi yeniden acilinca gecikmeli gorev silinir (iki kez baslamaz)");
            Delays.Scheduler = null;

            // ---- Kullanimdaki dosya ----
            string locked = temp + @"\kilitli.txt";
            using (FileStream hold = new FileStream(locked, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                List<Locker> who = Lockers.Find(new[] { locked });
                Locker me = who.Find(x => x.Pid == Process.GetCurrentProcess().Id);
                Check(me != null && Lockers.Refuse(me) != null, "dosyayi tutan program bulunur (" + string.Join(", ", who.Select(x => x.Name).ToArray()) + ")");
            }
            Check(Lockers.Find(new[] { locked }).Count == 0 && Lockers.Files(temp + @"\yedekler").Length >= 4, "serbest dosyada kimse yok; klasorun dosyalari sorulur");
            using (Process ping = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true }))
            {
                try
                {
                    Lockers.Fake = files => new List<Locker> { new Locker { Pid = ping.Id, Name = "Deneme programı", Started = ping.StartTime, Type = 2 } };
                    MainForm.PathAnswer = folder => locked;
                    Button lf = Find<Button>(f, x => x.AccessibleName == "Kullanımdaki dosya");
                    f.Reveal(lf);
                    lf.PerformClick();
                    Wait(() => !f.LockBusy, 10000);
                    Application.DoEvents();
                    ping.WaitForExit(5000);
                    Check(ping.HasExited && Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ Kapatıldı")) != null, "kullanan program sorulup kapatilir");
                    Lockers.Fake = files => new List<Locker>();
                    lf.PerformClick();
                    Wait(() => !f.LockBusy, 10000);
                    Application.DoEvents();
                    Check(Find<Label>(f, x => x.Visible && x.Text.Contains("hiçbir programda açık değil")) != null, "kimse kullanmiyorsa oyle soylenir");
                    Print(f, stem + "32.png");
                }
                finally { if (!ping.HasExited) ping.Kill(); Lockers.Fake = null; MainForm.PathAnswer = null; }
            }

            // ---- Guncellemeler ----
            List<Upgrade> up = Upgrades.Parse(WingetSample);
            Check(up.Count == 3 && up[0].Id == "Google.Chrome.EXE" && up[0].Available == "159.0.8154.113" && up[1].Name.StartsWith("Microsoft Visual C++") && up[2].Version == "< 175.4.0.13459" && up[2].Source == "winget", "winget cizelgesi okunur");
            List<Upgrade> tr = Upgrades.Parse(WingetTurkish);
            Check(tr.Count == 1 && tr[0].Id == "7zip.7zip" && tr[0].Available == "24.08" && Upgrades.Parse("Güncelleme yok.").Count == 0, "Turkce winget cizelgesi de okunur");
            Upgrades.Fake = () => WingetSample;
            f.SelectTab(MainForm.TabUpdates);
            Application.DoEvents();
            Find<Button>(f, x => x.Visible && x.Text == "Denetle").PerformClick();
            Wait(() => !f.UpdatesBusy, 10000);
            Application.DoEvents();
            Grid ug = Find<Grid>(f, x => x.Columns.Count == 4 && x.Columns[3].Text == "Kimlik");
            Check(Rows<Upgrade>(ug) == 3, "guncellemeler sayfasi listeler");
            Select<Upgrade>(ug, x => x.Id == "Google.Chrome.EXE");
            launched.Clear();
            Find<Button>(f, x => x.Visible && x.Text == "Güncelle…").PerformClick();
            Check(launched.Count == 1 && launched[0].StartsWith("cmd.exe /k winget upgrade --id \"Google.Chrome.EXE\" --exact"), "secilen program winget ile gorunur pencerede guncellenir: " + string.Join(";", launched.ToArray()));
            Print(f, stem + "33.png");
            Upgrades.Fake = null;

            // ---- Yinelenen dosyalar ----
            string dup = temp + @"\yinelenen";
            Directory.CreateDirectory(dup + @"\b");
            byte[] data = new byte[2 << 20], other = new byte[2 << 20];
            new Random(1).NextBytes(data); new Random(2).NextBytes(other);
            File.WriteAllBytes(dup + @"\a.bin", data); File.WriteAllBytes(dup + @"\b\a-kopya.bin", data); File.WriteAllBytes(dup + @"\c.bin", other);
            File.WriteAllBytes(dup + @"\kucuk1.bin", new byte[1000]); File.WriteAllBytes(dup + @"\kucuk2.bin", new byte[1000]);
            SpaceScan ss = new SpaceScan { Dupes = true };
            ss.Run(dup);
            Check(ss.Same.Count == 1 && ss.Same[0].Count == 2 && ss.Wasted == 2 << 20 && ss.Same[0].All(x => x.Copies == 2), "yinelenen dosya icerigiyle bulunur, ayni boyutlu farkli dosya ve kucukler sayilmaz");
            f.SelectTab(MainForm.TabDiskSpace);
            Application.DoEvents();
            Find<CheckBox>(f, x => x.AccessibleName == "Yinelenen dosyaları da bul").Checked = true;
            f.ScanSpace(dup + "\\");
            Wait(() => !f.SpaceBusy, 20000);
            Application.DoEvents();
            Grid sg = Find<Grid>(f, x => x.Columns[0].Text == "Klasör ya da dosya");
            Check(sg.Items.Cast<ListViewItem>().Count(x => x.Tag is SpaceItem && ((SpaceItem)x.Tag).Copies == 2) == 2 && Find<Label>(f, x => x.Visible && x.Text.Contains("boşa")) != null && File.Exists(dup + @"\b\a-kopya.bin"), "disk alani yinelenenleri gosterir, silmez");
            Find<CheckBox>(f, x => x.AccessibleName == "Yinelenen dosyaları da bul").Checked = false;

            // ---- Saglik raporu ----
            HealthData hd = new HealthData
            {
                Now = new DateTime(2026, 12, 22, 12, 0, 0),
                Machine = new List<Fact> { new Fact { Group = 0, Name = "Model", Value = "NucBox" }, new Fact { Group = 0, Order = 1, Name = "Kullanıcı", Value = "gizliad" }, new Fact { Group = 6, Order = 2, Name = "Seri numarası", Value = "SN12345" }, new Fact { Group = 1, Order = 3, Name = "Ürün anahtarı", Value = "XXXXX-1" } },
                Drives = new List<Tuple<string, long, long>> { Tuple.Create("C:", 100L << 30, 5L << 30) },
                Blue = new List<Crash> { new Crash { Time = new DateTime(2026, 12, 18), Code = 0xD1 } },
                Startup = 3, MemoryUsed = 0.5,
            };
            string rep = Health.Text(hd);
            Check(rep.Contains("ÖZET") && rep.Contains("Dikkat edilecek 2 konu") && rep.Contains("NucBox") && !rep.Contains("gizliad") && !rep.Contains("SN12345") && !rep.Contains("XXXXX-1"), "saglik raporu sorunlari sayar, kisisel bilgi yazmaz");
            hd.Drives = new List<Tuple<string, long, long>> { Tuple.Create("C:", 100L << 30, 50L << 30) }; hd.Blue.Clear();
            Check(Health.Text(hd).Contains("Her şey yolunda"), "sorun yoksa oyle denir");
            f.SelectTab(MainForm.TabMachine);
            Application.DoEvents();
            Find<Button>(f, x => x.Visible && x.Text == "Sağlık raporu").PerformClick();
            Wait(() => !f.ReportBusy, 120000);
            Application.DoEvents();
            Check(ReportForm.Current != null && Find<RichTextBox>(ReportForm.Current, x => x.AccessibleName == "Sağlık raporu").Text.Contains("ÖZET"), "saglik raporu penceresi acilir");
            if (ReportForm.Current != null) { Print(ReportForm.Current, stem + "34.png"); ReportForm.Current.Close(); }

            // ---- Menu ----
            f.SelectTab(MainForm.TabUpdates);
            Application.DoEvents();
            Check(Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Programlar").Controls.Count >= 3, "Programlar satirinda guncellemeler sayfasi var");
        }
        finally
        {
            MainForm.Answer = answer; MainForm.Launch = launch; MainForm.PretendAdmin = pretend; MainForm.FolderAnswer = null;
            Migration.Runner = null; RestorePoints.Create = null; RestorePoints.Latest = null; Delays.Scheduler = null; Lockers.Fake = null; Upgrades.Fake = null;
        }
    }

    /// Acilis kaydini hep ayni durumda gosteren sahte kayit yeri
    class FakeRunStore : IStore
    {
        readonly string state;
        public FakeRunStore(string s) { state = s; }
        public string Read(Kind kind, string id) { return state; }
        public void Write(Kind kind, string id, string s) { }
    }
}
