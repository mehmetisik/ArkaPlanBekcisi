// 2.35: "Durum" bolumu: Bugun, Oyun modu, Neden yavasladi. Gercek servise dokunulmaz (FakeServices); kapatilan tek program, testin kendi actigi ping kopyasidir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static HomeFacts GoodHome()
    {
        return new HomeFacts
        {
            Volumes = new List<RemoteVolume> { new RemoteVolume { Harf = "C:", Bos = 200L << 30, Toplam = 500L << 30 } },
            Devices = new List<RemoteDevice> { new RemoteDevice { Kimlik = "k", Ad = "Kulaklık", Tur = "Kulaklık", Sarj = 80 } },
            Crashed = new List<AppCrash>(), Blue = new List<Crash>(),
            Disks = new List<DiskFact> { new DiskFact { Name = "Genel sağlık", Value = "İyi" } },
            Guarding = new List<AuditRow> { new AuditRow { Id = "antivirus", Risk = Risk.Good }, new AuditRow { Id = "duvar", Risk = Risk.Good } }, Ports = new List<OpenPort>(), Reboot = false
        };
    }

    /// Gercek bilgisayar, yalnizca okur: Test.exe /durum sonuc.txt
    static int RealHome(string file)
    {
        Stopwatch w = Stopwatch.StartNew();
        HomeFacts f = HomeReader.Read();
        StringBuilder b = new StringBuilder("sure " + w.ElapsedMilliseconds + " ms, islemci " + Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds.ToString("0") + " ms\r\n");
        foreach (HomeItem i in HomeReader.Judge(f)) b.AppendLine(i.Tone + " | " + i.Name + " | " + i.Result + " | " + i.Text.Replace("\n", " / "));
        File.WriteAllText(file, b.ToString(), Encoding.UTF8);
        return 0;
    }

    static HomeFacts BadHome()
    {
        HomeFacts f = GoodHome();
        f.Volumes[0].Bos = 1L << 30;
        f.Volumes.Add(new RemoteVolume { Harf = "D:", Bos = 20L << 30, Toplam = 500L << 30 });
        f.Volumes.Add(new RemoteVolume { Harf = "E:", Bos = 0, Toplam = 60L << 30, Cikarilabilir = true });
        f.Devices[0].Sarj = 15;
        f.Crashed.Add(new AppCrash { App = "oyun.exe", Crashes = 2, Last = DateTime.Now.AddHours(-3) });
        f.Crashed.Add(new AppCrash { App = "eski.exe", Crashes = 1, Last = DateTime.Now.AddDays(-20) });
        f.Blue.Add(new Crash { Time = DateTime.Now.AddDays(-2), Code = 0x133 });
        f.Disks.Add(new DiskFact { Name = "Yıpranma", Value = "%92", Tone = Tone.Bad, Note = "Yedekle" });
        f.Guarding[1] = new AuditRow { Id = "duvar", Name = "Güvenlik duvarı", Risk = Risk.Fix, Result = "Kapalı", Advice = "Aç" };
        f.Reboot = true;
        return f;
    }

    static void HomeJudge()
    {
        List<HomeItem> good = HomeReader.Judge(GoodHome());
        Check(good.Count >= 6 && good.All(x => x.Tone == Tone.Good), "sorun yoksa hepsi yolunda");
        List<HomeItem> bad = HomeReader.Judge(BadHome());
        Func<string, HomeItem> at = k => bad.FirstOrDefault(x => x.Key.StartsWith(k));
        Check(at("alan|C:").Tone == Tone.Bad && at("alan|D:").Tone == Tone.Warn && at("alan|E:") == null && at("alan|C:").Tab == MainForm.TabDiskSpace, "az yer kalan diskler yazar, takilan bellek sayilmaz");
        Check(at("sarj|").Result == "%15" && at("cokme|").Result == "oyun.exe" && at("mavi|").Tone == Tone.Bad && at("disk|").Tone == Tone.Bad && at("koruma|duvar").Tab == MainForm.TabAudit && at("yeniden|") != null, "sarj, cokme, mavi ekran, disk, koruma ve bekleyen guncelleme yazar");
        List<HomeItem> none = HomeReader.Judge(new HomeFacts());
        Check(none.Count > 0 && none.All(x => x.Tone == Tone.Idle && !x.Look), "okunamayan bilgi \"yolunda\" sayilmaz");
    }

    static SlowUse Use(string key, double cpu, double disk, long memory) { return new SlowUse { Key = key, Name = key, Cpu = cpu, Disk = disk, Memory = memory }; }

    static void SlowLogs()
    {
        SlowLog l = new SlowLog();
        DateTime t = DateTime.Now.AddMinutes(-20);
        Action<double, double, double, double, SlowUse[]> add = (sec, c, m, d, u) => { t = t.AddSeconds(sec); l.Add(t, sec, c, m, d, u.ToList()); };
        SlowUse[] calm = { Use("Tarayıcı", 5, 0, 1 << 30) };
        add(2, 95, 50, 10, new[] { Use("Kısa", 90, 0, 1) });
        for (int i = 0; i < 6; i++) add(2, 20, 50, 10, calm);
        Check(l.Spells().Count == 0, "kisa sicrama zorlanma sayilmaz");
        for (int i = 0; i < 5; i++) add(2, 95, 50, 10, new[] { Use("Oyun", 70, 0, 2L << 30), Use("Tarayıcı", 20, 0, 1 << 30), Use("Ufak", 1, 0, 1) });
        add(2, 40, 50, 10, calm);
        for (int i = 0; i < 5; i++) add(2, 95, 50, 10, new[] { Use("Oyun", 70, 0, 2L << 30) });
        Check(l.Spells().Count == 1 && Math.Abs(l.Spells()[0].Length - 22) < 0.1 && l.Spells()[0].What == "İşlemci" && l.Spells()[0].Blame().StartsWith("Oyun (%70), Tarayıcı (%10)") && !l.Spells()[0].Blame().Contains("Ufak"), "kisa arayla suren zorlanma tek satirdir, sorumlusu yazar (" + (l.Spells().Count > 0 ? l.Spells()[0].Blame() : "") + ")");
        for (int i = 0; i < 20; i++) add(2, 20, 50, 10, calm);
        for (int i = 0; i < 4; i++) add(5, 20, 95, 99, new[] { Use("Yedekleme", 5, 50 << 20, 100 << 20), Use("Tarayıcı", 2, 0, 3L << 30) });
        SlowSpell s = l.Spells()[0];
        Check(l.Spells().Count == 2 && s.What == "Bellek + Disk" && s.Main == "Disk" && s.Culprits()[0].Name == "Yedekleme", "disk ve bellek zorlanmasi ayri satirda, en yenisi basta (" + s.What + ")");
        double sec2;
        List<SlowUse> p = l.Programs(t, out sec2);
        SlowUse y = p.Find(x => x.Name == "Yedekleme");
        Check(Math.Abs(y.Disk - 20.0 * (50 << 20)) < 1 && Math.Abs(y.Cpu - 100) < 0.01 && y.Peak == 5, "son 10 dakikanin toplami dogru");
        Check(l.Programs(t.AddMinutes(11), out sec2).Count == 0 && sec2 == 0, "10 dakikadan eskisi toplanmaz");
        int n = l.Spells().Count;
        add(3000, 99, 99, 99, calm); add(0, 99, 99, 99, calm);
        Check(l.Spells().Count == n, "uykuda gecen sure sayilmaz");
        DiskBusy b = new DiskBusy();
        double first = b.Read();
        System.Threading.Thread.Sleep(300);
        double next = b.Read();
        Check(first == -1 && next >= 0 && next <= 100, "disk mesguliyeti okunur (%" + next.ToString("0") + ")");
    }

    static void GameItems(string temp)
    {
        string file = temp + @"\oyun\liste.txt";
        GameItem a = new GameItem { Id = @"C:\P\a.exe", Name = "A\tb", Options = "-x \"y z\"" }, s = new GameItem { Service = true, Id = "svc", Name = "Servis", ByHand = true };
        GameItem.Save(file, new List<GameItem> { a, s });
        List<GameItem> l = GameItem.Load(file);
        Check(l.Count == 2 && l[0].Name == "A b" && l[0].Options == a.Options && !l[0].Service && l[1].Service && l[1].ByHand && GameItem.Load(temp + @"\yok.txt").Count == 0, "oyun modu listesi dosyadan okunur");
        Check(GameItem.Same(@"C:\U\Discord\app-1.0.1\Discord.exe", @"c:\u\discord\app-1.0.2\discord.exe") && !GameItem.Same(@"C:\P\Bir\launcher.exe", @"C:\P\Iki\launcher.exe") && !GameItem.Same(@"C:\a.exe", @"C:\b.exe"), "guncellenen program taninir, ayni adli baska program karismaz");
    }

    static void UiHome(string temp, string shot)
    {
        Application.EnableVisualStyles();
        HomeJudge(); SlowLogs(); GameItems(temp);
        string folder = temp + @"\durum-ui", stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(shot)), Path.GetFileNameWithoutExtension(shot)) + "-d", exe = temp + @"\apb-oyun.exe", list = folder + @"\oyun-listesi.txt", done = folder + @"\oyun-modu.txt", told = "";
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe);
        GameItem.Save(list, new List<GameItem> { new GameItem { Service = true, Id = "deneme-servisi", Name = "Deneme servisi" } });
        ServiceAccess real = Tweaks.Services;
        FakeServices fake = new FakeServices();
        fake.On.Add("deneme-servisi");
        Func<string, bool> answer = MainForm.Answer;
        Func<string, List<PickItem>, bool> pick = PickForm.Answer;
        Func<HomeFacts> facts = HomeReader.Fake;
        bool admin = MainForm.PretendAdmin, dark = Theme.Dark;
        Func<List<Process>> copies = () => Process.GetProcessesByName("apb-oyun").ToList();
        Process p = null;
        try
        {
            Tweaks.Services = fake;
            MainForm.PretendAdmin = true;
            MainForm.Told = q => told = q;
            HomeReader.Fake = BadHome;
            using (MainForm f = new MainForm(new WindowsStore(), folder + @"\ui.txt"))
            {
                // ---- Bugun ----
                Check(f.SelectedTab == MainForm.TabHome, "Bekci Durum sayfasiyla acilir");
                f.Show();
                Wait(() => f.Loaded && f.HomeLoaded, 60000);
                Application.DoEvents();
                Grid g = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Ne");
                ListBox menu = Find<ListBox>(f, x => x.AccessibleName == "Bölümler");
                Func<string, ListViewItem> row = k => g.Items.Cast<ListViewItem>().FirstOrDefault(x => x.Name.StartsWith(k));
                Check(menu.Items[0].ToString().StartsWith("Durum (") && row("alan|C:") != null && row("alan|C:").Index < row("alan|D:").Index && row("alan|D:").Index < row("hiz").Index, "onemliler ustte, menude sayisi yazar (" + menu.Items[0] + ")");
                Check(f.Loaded && row("tarama") == null && row("okunuyor") == null, "okuma bitince bekleyen satir kalmaz");
                foreach (bool d in new[] { true, false })
                {
                    if (Theme.Dark != d) Find<Button>(f, x => x.Text == "Açık tema" || x.Text == "Koyu tema").PerformClick();
                    Application.DoEvents();
                    Print(f, stem + (d ? "1.png" : "2.png"));
                }
                row("alan|D:").Selected = true;
                Application.DoEvents();
                Button seen = Find<Button>(f, x => x.Visible && x.Text == "Gördüm"), open = Find<Button>(f, x => x.Visible && x.Text == "Sayfasını aç");
                Check(seen.Enabled && open.Enabled, "uyari secilince dugmeler acilir");
                seen.PerformClick();
                Application.DoEvents();
                Check(((HomeItem)row("alan|D:").Tag).Seen && File.ReadAllText(folder + @"\durum.txt").Contains("alan|D:") && row("alan|D:").Index > row("alan|C:").Index, "\"Gordum\" denen uyarmaz, hatirlanir");
                g.SelectedItems.Clear();
                row("alan|C:").Selected = true;
                Application.DoEvents();
                open.PerformClick();
                Check(f.SelectedTab == MainForm.TabDiskSpace, "satir ilgili sayfayi acar");
                f.SelectTab(MainForm.TabHome);
                HomeReader.Fake = GoodHome;
                Find<Button>(f, x => x.Visible && x.Text == "Yeniden bak").PerformClick();
                Wait(() => f.HomeLoaded, 10000);
                Application.DoEvents();
                Check(row("alan|") == null && row("alan") != null && ((HomeItem)row("alan").Tag).Tone == Tone.Good, "sorun gecince satiri yolunda olur");
                g.SelectedItems.Clear();
                Application.DoEvents();
                int look = f.HomeItems().Count(x => x.Look);
                Check(Find<Label>(f, x => x.Visible && (look == 0 ? x.Text.StartsWith("✓ Her şey yolunda") : x.Text.StartsWith(look + " şeye bak"))) != null, "altta ozeti yazar (" + look + ")");

                // ---- Neden yavasladi ----
                DateTime t = DateTime.Now;
                f.Slow = new SlowLog(); // acilistaki gercek zorlanmayla birlesmesin
                for (int i = 10; i > 0; i--) f.Slow.Add(t.AddSeconds(-2 * i), 2, 97, 60, 20, new List<SlowUse> { new SlowUse { Key = typeof(Test).Assembly.Location, Name = "Deneme oyunu", Cpu = 90, Memory = 1L << 30, Disk = 1 << 20 } });
                f.SelectTab(MainForm.TabSlow);
                Application.DoEvents();
                Grid sp = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Başladı"), pr = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Program" && x.Columns.Count == 5);
                ListViewItem hit = sp.Items.Cast<ListViewItem>().FirstOrDefault(x => x.SubItems.Count > 3 && x.SubItems[3].Text.StartsWith("Deneme oyunu"));
                Check(hit != null && pr.Items.Cast<ListViewItem>().Any(x => x.Text == "Deneme oyunu"), "zorlanma ve sorumlusu listelenir");
                if (hit != null) hit.Selected = true;
                Application.DoEvents();
                Print(f, stem + "3.png");
                Button go = Find<Button>(f, x => x.Visible && x.Text == "Çalışan programlarda göster");
                Check(go.Enabled && Find<Label>(f, x => x.Visible && x.Text.Contains("En çok zorlayan: Deneme oyunu")) != null, "secilen zorlanma anlatilir");
                go.PerformClick();
                Application.DoEvents();
                Check(f.SelectedTab == MainForm.TabPrograms && Find<Grid>(f, x => x.Visible && x.Columns.Count == 8).Selected is ProgramRow, "sorumlu program listesinde secilir");
                int m = f.Measurements;
                double s0, s1;
                f.WindowState = FormWindowState.Minimized;
                f.Slow.Programs(DateTime.Now, out s0);
                Wait(() => false, 11500);
                f.Slow.Programs(DateTime.Now, out s1);
                Check(f.Measurements == m && s1 > s0 + 4, "gorev cubugundayken kayit surer, pencere yenilenmez (" + (s1 - s0).ToString("0") + " sn)");
                f.WindowState = FormWindowState.Normal;
                Application.DoEvents();

                // ---- Oyun modu ----
                p = Process.Start(new ProcessStartInfo(exe, "-n 240 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                f.SelectTab(MainForm.TabGame);
                Application.DoEvents();
                Grid gg = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Ad" && x.Columns.Count == 5);
                Button start = Find<Button>(f, x => x.Visible && x.AccessibleName != "Durum: oyun modu" && x.Text == "Oyun modunu başlat"), edit = Find<Button>(f, x => x.Visible && x.Text == "Listeyi düzenle…");
                Check(gg.Items.Count == 1 && gg.Items[0].Text == "Deneme servisi" && start.Enabled, "kayitli liste gelir");
                Wait(() => false, 2500);
                List<PickItem> offered = null;
                PickForm.Answer = (title, items) => { offered = items; foreach (PickItem i in items) { GameItem x = (GameItem)i.Tag; i.Checked = x.Id == "deneme-servisi" || x.Id.Equals(exe, StringComparison.OrdinalIgnoreCase); } return true; };
                edit.PerformClick();
                Application.DoEvents();
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
                Check(offered != null && !offered.Any(i => ((GameItem)i.Tag).Id.StartsWith(windows, StringComparison.OrdinalIgnoreCase) || ((GameItem)i.Tag).Id.Equals(typeof(Test).Assembly.Location, StringComparison.OrdinalIgnoreCase)), "Windows'un parcalari ve Bekci secilemez");
                Check(gg.Items.Count == 2 && GameItem.Load(list).Count == 2, "secilenler listeye yazilir");
                Print(f, stem + "4.png");

                // Vazgecince hicbir sey kapanmaz
                string asked = "";
                MainForm.Answer = q => { asked = q; return false; };
                start.PerformClick();
                Check(asked.Contains("Deneme servisi (servis)") && asked.Contains("Kaydetmediğin") && !f.GameOn && !f.GameBusy && !p.HasExited && fake.Order == "", "once sorar, vazgecince hicbir sey kapanmaz");

                // Kendiliginden kapanmayan: zorla denmezse calisir kalir, kayda girmez
                bool force = false;
                MainForm.Answer = q => !q.StartsWith("Şunlar kendiliğinden") || force;
                start.PerformClick();
                Wait(() => !f.GameBusy, 30000);
                Application.DoEvents();
                Check(f.GameOn && !p.HasExited && fake.Order == "-deneme-servisi" && GameItem.Load(done).Count == 1, "zorlanmayan program kalir, servis durur");
                Check(JobOn(f, "Oyun modu açık") != null && f.OpenChanges().Exists(x => x.Id == "oyun-modu"), "ustteki seritte ve Geri al'da gorunur");
                JobEnd(f, "Oyun modu açık").PerformClick();
                Wait(() => !f.GameBusy, 30000);
                Application.DoEvents();
                Check(!f.GameOn && fake.Order == "-deneme-servisi+deneme-servisi" && GameItem.Load(done).Count == 0 && copies().Count == 1 && JobOn(f, "Oyun modu açık") == null, "seritten bitirince servis baslar, calisan program ikinci kez acilmaz");

                force = true;
                start.PerformClick();
                Wait(() => !f.GameBusy, 30000);
                Application.DoEvents();
                List<GameItem> off = GameItem.Load(done);
                Check(p.HasExited && off.Count == 2 && off.Exists(x => x.Options == "-n 240 127.0.0.1" && !x.ByHand), "program kapanir, nasil acildigi kaydedilir");
                Print(f, stem + "5.png");
                f.Close();
            }
            // Bekci kapanip acilinca da bilir; eksik izinde kayit durur
            using (MainForm f = new MainForm(new WindowsStore(), folder + @"\ui.txt"))
            {
                f.Show();
                f.SelectTab(MainForm.TabGame);
                Application.DoEvents();
                Button end = Find<Button>(f, x => x.Visible && x.Text == "Oyun modunu bitir");
                Check(f.GameOn && end != null, "Bekci kapanip acilinca oyun modu unutulmaz");
                told = "";
                OpenChange o = f.OpenChanges().Find(x => x.Id == "oyun-modu");
                fake.On.Remove("deneme-servisi");
                o.Undo();
                Wait(() => copies().Count > 0, 15000);
                List<Process> back = copies();
                Check(!f.GameOn && back.Count == 1 && fake.On.Contains("deneme-servisi") && told == "" && !o.Still(), "\"Geri al\" servisi ve programi yeniden acar " + told);
                f.SelectTab(MainForm.TabHome);
                f.Size = f.MinimumSize;
                Wait(() => f.Loaded && f.HomeLoaded, 60000);
                Application.DoEvents();
                Print(f, stem + "6.png");
                f.Close();
            }
        }
        finally
        {
            foreach (Process x in copies()) { try { if (!x.HasExited) x.Kill(); x.WaitForExit(3000); } catch (InvalidOperationException) { } x.Dispose(); }
            if (p != null) p.Dispose();
            Tweaks.Services = real; MainForm.PretendAdmin = admin; MainForm.Told = null; MainForm.Answer = answer; PickForm.Answer = pick; HomeReader.Fake = facts;
            if (Theme.Dark != dark) Theme.Set(dark);
        }
    }
}