// 2.11: Kurulu programlar, Açılış süresi, hosts, Uygulama çökmeleri, Disk sağlığı/alanı, Sürücüler, Onarım, üretici listesi, Wireshark dosyası.
// Hicbir program gercekten kaldirilmaz, hosts dosyasina yazilmaz, onarim araci acilmaz: hepsi sahte kancalarla denenir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static int Rows<T>(Grid g) { return g.Items.Cast<ListViewItem>().Count(x => x.Tag is T); }

    static void Select<T>(Grid g, Func<T, bool> which)
    {
        foreach (ListViewItem x in g.Items) x.Selected = false;
        ListViewItem r = g.Items.Cast<ListViewItem>().FirstOrDefault(x => x.Tag is T && which((T)x.Tag));
        if (r != null) r.Selected = true;
        Application.DoEvents();
    }

    static Dictionary<string, string> D(params string[] kv)
    {
        Dictionary<string, string> d = new Dictionary<string, string>();
        for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
        return d;
    }

    static void Extras(MainForm f, string stem, string temp)
    {
        Func<string, bool> answer = MainForm.Answer;
        Action<string, string> launch = MainForm.Launch;
        List<string> launched = new List<string>();
        try
        {
            MainForm.Answer = q => true;
            MainForm.Launch = (file, args) => launched.Add(file + " " + args);

            // ---- Uretici listesi ----
            Vendors.Load();
            Check(Vendors.Of("00-E0-4C-11-22-33").Contains("Realtek") && Vendors.Of("f0:d5:bf:00:00:01").Contains("Intel") && Vendors.Of("") == "" && Vendors.Of("00-00-00-00-00-00") == "", "MAC adresinden uretici bulunur");
            Check(new Device { Mac = "00-E0-4C-11-22-33" }.Note.Contains("Realtek") && new Device { Mac = "02-E0-4C-11-22-33" }.Vendor == "" && new Device { Mac = "02-E0-4C-11-22-33" }.Note.Contains("Rastgele"), "cihazin ne olabilecegine uretici eklenir, rastgele adreste eklenmez");

            // ---- Kurulu programlar ----
            string[] a = InstalledList.Split("\"C:\\Program Files\\Ornek\\unins000.exe\" /SILENT"), b = InstalledList.Split("MsiExec.exe /I{1234-AB}"), c = InstalledList.Split("C:\\Program Files\\X Y\\uninst.exe /S");
            Check(a[0] == "C:\\Program Files\\Ornek\\unins000.exe" && a[1] == "/SILENT" && b[0] == "msiexec.exe" && b[1] == "/X{1234-AB}" && c[0] == "C:\\Program Files\\X Y\\uninst.exe" && c[1] == "/S" && InstalledList.Split("  ") == null, "kaldirma komutu dosya ve parametreye ayrilir, MSI onarmaz kaldirir");
            Check(InstalledList.ParseDate("20261201") == new DateTime(2026, 12, 1) && InstalledList.ParseDate("1.12.2026") == DateTime.MinValue, "kurulum tarihi okunur");
            List<Installed> real = InstalledList.Read();
            Check(real.Count > 0 && real.TrueForAll(x => x.Name != ""), "bu bilgisayarin kurulu programlari okunur (" + real.Count + ")");
            InstalledList.Fake = () => new List<Installed>
            {
                new Installed { Name = "Yeni Program", Publisher = "Ornek AS", Version = "1.0", Date = DateTime.Now.AddDays(-2), Size = 50 << 20, Uninstall = "\"C:\\Yok\\unins000.exe\"" },
                new Installed { Name = "Eski Program", Publisher = "Baska", Version = "2.0", Date = new DateTime(2020, 5, 1), Uninstall = "MsiExec.exe /I{ABC}" },
            };
            f.SelectTab(MainForm.TabInstalled);
            Wait(() => f.InstalledLoaded, 10000);
            Application.DoEvents();
            Grid ig = Find<Grid>(f, x => x.Columns.Count == 5 && x.Columns[4].Text == "Kurulum");
            Check(Rows<Installed>(ig) == 2 && Find<Label>(f, x => x.Visible && x.Text.Contains("son 30 günde kurulmuş")) != null, "kurulu programlar listelenir, yeni kurulan belirtilir");
            Select<Installed>(ig, x => x.Name == "Eski Program");
            Find<Button>(f, x => x.Text == "Kaldır…").PerformClick();
            Check(launched.Count == 1 && launched[0] == "msiexec.exe /X{ABC}", "kaldir, sorulduktan sonra programin kendi kaldiricisini acar: " + string.Join(";", launched.ToArray()));
            MainForm.Answer = q => false;
            Find<Button>(f, x => x.Text == "Kaldır…").PerformClick();
            Check(launched.Count == 1, "vazgecilince kaldirici acilmaz");
            MainForm.Answer = q => true;
            Print(f, stem + "25.png");
            InstalledList.Fake = null;

            // ---- Acilis suresi ----
            Dictionary<string, string> x1 = Boots.Data("<Event><EventData><Data Name='BootTime'>61000</Data><Data Name=\"MainPathBootTime\">45000</Data></EventData></Event>");
            Check(x1["BootTime"] == "61000" && x1["MainPathBootTime"] == "45000", "olay verisi okunur");
            List<KeyValuePair<int, Dictionary<string, string>>> ev = new List<KeyValuePair<int, Dictionary<string, string>>>
            {
                new KeyValuePair<int, Dictionary<string, string>>(100, D("@time", "2026-12-20T09:00:00Z", "BootStartTime", "2026-12-20T08:58:00Z", "MainPathBootTime", "45000", "BootPostBootTime", "20000", "BootNumStartupApps", "12")),
                new KeyValuePair<int, Dictionary<string, string>>(101, D("@time", "2026-12-20T09:00:01Z", "Name", "OneDrive.exe", "FriendlyName", "Microsoft OneDrive", "DegradationTime", "3000")),
                new KeyValuePair<int, Dictionary<string, string>>(101, D("@time", "2026-12-19T09:00:01Z", "Name", "OneDrive.exe", "FriendlyName", "Microsoft OneDrive", "DegradationTime", "6000")),
                new KeyValuePair<int, Dictionary<string, string>>(103, D("@time", "2026-12-19T09:00:02Z", "Name", "Ornek Servis", "DegradationTime", "1500")),
            };
            List<BootRow> br = Boots.Build(ev);
            BootRow od = br.Find(x => x.Slow && x.Name == "Microsoft OneDrive");
            Check(br.Count(x => !x.Slow) == 1 && br.Find(x => !x.Slow).Ms == 45000 && br.Find(x => !x.Slow).Tone == Tone.Warn && od != null && od.Count == 2 && od.Ms == 4500 && od.Extra == 6000 && od.Tone == Tone.Bad && br.Exists(x => x.What == "Servis"), "acilislar ve yavaslatanlar toplanir");
            Boots.Read(); // gercek kayitlar: hata vermemeli (yonetici degilse yalnizca zamanlar)
            Boots.Fake = () => ev;
            f.SelectTab(MainForm.TabBoot);
            Wait(() => f.BootsLoaded, 10000);
            Application.DoEvents();
            Grid bg = Find<Grid>(f, x => x.Columns[0].Text == "Zaman" && x.Columns[1].Text == "Ne");
            Check(Rows<BootRow>(bg) == 3 && Find<Label>(f, x => x.Visible && x.Text.Contains("ortalaması 45")) != null, "acilis suresi sayfasi: " + Rows<BootRow>(bg) + " satir");
            Select<BootRow>(bg, x => x.Slow && x.What == "Program");
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Açılışta başlayanlar")) != null, "yavaslatan program icin ne yapilacagi yazar");
            Print(f, stem + "26.png");
            Boots.Fake = null;

            // ---- hosts ----
            string hostsFile = temp + @"\hosts-deneme";
            File.WriteAllLines(hostsFile, new[] { "# yorum", "127.0.0.1 localhost", "0.0.0.0 ads.ornek.com", "1.2.3.4 www.garanti.com.tr  # sahte", "0.0.0.0 update.microsoft.com", "192.168.1.5 nas.ev" });
            List<HostLine> hl = HostsFile.Parse(File.ReadAllLines(hostsFile));
            Func<string, Tone> tone = n => hl.First(x => x.Name == n).Tone;
            Check(hl.Count == 5 && tone("localhost") == Tone.Idle && tone("ads.ornek.com") == Tone.Idle && tone("www.garanti.com.tr") == Tone.Bad && tone("update.microsoft.com") == Tone.Bad && tone("nas.ev") == Tone.Good, "hosts satirlari degerlendirilir");
            string hostsPath = HostsFile.Path;
            try
            {
                HostsFile.Path = hostsFile;
                f.SelectTab(MainForm.TabHosts);
                Application.DoEvents();
                Grid hg = Find<Grid>(f, x => x.Columns[0].Text == "Site adı");
                Check(f.HostsCount == 5 && Rows<HostLine>(hg) == 5 && !hg.Items.Cast<ListViewItem>().Any(x => x.Tag is HostLine && ((HostLine)x.Tag).IsNew), "hosts listelenir, ilk bakista yeni sayilmaz");
                File.AppendAllText(hostsFile, "5.6.7.8 kotu.ornek.org\r\n");
                Find<Button>(f, x => x.Visible && x.Text == "Yenile" && x.Parent.Controls.Cast<Control>().Any(y => y.Text == "Not Defteri'nde aç")).PerformClick();
                Application.DoEvents();
                Check(hg.Items.Cast<ListViewItem>().Count(x => x.Tag is HostLine && ((HostLine)x.Tag).IsNew) == 1, "son bakistan beri eklenen satir fark edilir");
                Check(File.ReadAllText(hostsFile).Contains("kotu.ornek.org") && File.ReadAllLines(hostsFile).Length == 7, "hosts dosyasina yazilmaz");
                Print(f, stem + "27.png");
            }
            finally { HostsFile.Path = hostsPath; }

            // ---- Uygulama cokmeleri ----
            DateTime now = DateTime.Now;
            List<AppEvent> ae = new List<AppEvent>
            {
                new AppEvent { Time = now.AddDays(-1), App = "oyun.exe", Version = "1.2", Module = "nvwgf2umx.dll", Code = "0xc0000005", Path = @"C:\Oyun\oyun.exe" },
                new AppEvent { Time = now.AddDays(-2), App = "oyun.exe", Version = "1.1", Module = "nvwgf2umx.dll", Code = "0xc0000005" },
                new AppEvent { Time = now.AddDays(-3), App = "Oyun.exe", Module = "ntdll.dll", Code = "0xc0000374" },
                new AppEvent { Time = now.AddDays(-40), App = "yazi.exe", Hang = true },
            };
            List<AppCrash> ac = AppCrashes.Group(ae);
            AppCrash game = ac.Find(x => x.App.ToLower() == "oyun.exe");
            Check(ac.Count == 2 && game.Crashes == 3 && game.Module == "nvwgf2umx.dll" && game.Version == "1.2" && AppCrashes.ModuleText(game).Contains("ekran kartı") && AppCrashes.CodeText("0xC0000005") != "", "cokmeler programa gore toplanir, suclanan parca aciklanir");
            Check(AppCrashes.ModuleText(ac.Find(x => x.App == "yazi.exe")).Contains("dondu"), "donma aciklanir");
            List<AppEvent> realEvents = AppCrashes.Read();
            Check(realEvents.TrueForAll(x => x.App != ""), "gercek cokme kayitlari okunur (" + realEvents.Count + ")");
            AppCrashes.Fake = () => ae;
            f.SelectTab(MainForm.TabAppCrashes);
            Wait(() => f.AppCrashesLoaded, 10000);
            Application.DoEvents();
            Grid cg = Find<Grid>(f, x => x.Columns[0].Text == "Program" && x.Columns[1].Text == "Kaç kez");
            Check(Rows<AppCrash>(cg) == 2, "uygulama cokmeleri sayfasi listeler");
            Select<AppCrash>(cg, x => x.Crashes == 3);
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("ekran kartı sürücüsünü")) != null, "secilen cokmenin sebebi yazar");
            Print(f, stem + "28.png");
            AppCrashes.Fake = null;

            // ---- Disk sagligi ----
            List<DiskFact> realDisk = DiskHealth.Read();
            Check(realDisk.Exists(x => x.Name == "Genel sağlık") || DiskHealth.Names.Count == 0, "gercek disk sagligi okunur (" + realDisk.Count + " bilgi" + (DiskHealth.Denied ? ", ayrintisi yonetici ister" : "") + ")");
            DiskHealth.Fake = () => new List<DiskFact> { new DiskFact { Disk = 0, Order = 0, Name = "Genel sağlık", Value = "İyi" }, new DiskFact { Disk = 0, Order = 1, Name = "Yıpranma", Value = "%92", Tone = Tone.Bad, Note = "yedekle" } };
            f.SelectTab(MainForm.TabDiskHealth);
            Wait(() => f.DiskHealthLoaded, 30000);
            Application.DoEvents();
            Grid dg = Find<Grid>(f, x => x.Columns.Count == 3 && x.Columns[0].Text == "Bilgi" && x.Columns[2].Text == "Ne anlama gelir");
            Check(Rows<DiskFact>(dg) == 2 && Find<Label>(f, x => x.Visible && x.Text.Contains("ciddi sorun")) != null, "disk sagligi sayfasi sorunu belirtir");
            DiskHealth.Fake = null;

            // ---- Disk alani ----
            string root = temp + @"\alan";
            Directory.CreateDirectory(root + @"\a\b"); Directory.CreateDirectory(root + @"\c");
            File.WriteAllBytes(root + @"\a\buyuk.bin", new byte[3 << 20]);
            File.WriteAllBytes(root + @"\a\b\x.bin", new byte[1 << 20]);
            File.WriteAllBytes(root + @"\c\y.bin", new byte[2 << 20]);
            SpaceScan scan = new SpaceScan();
            scan.Run(root);
            Check(scan.Files == 3 && scan.Total == 6 << 20 && scan.BigFiles[0].Path.EndsWith("buyuk.bin") && scan.BigFolders[0].Path.EndsWith(@"\a") && scan.BigFolders[0].Size == 4 << 20 && scan.BigFolders.Count == 3, "en buyuk klasor ve dosyalar bulunur");
            Check(SpaceScan.Advice(new SpaceItem { Path = @"C:\hiberfil.sys", File = true }).Contains("Hazırda") && SpaceScan.Advice(new SpaceItem { Path = @"C:\Windows\WinSxS" }).Contains("elle silme"), "bilinen buyuk yerler aciklanir");
            f.SelectTab(MainForm.TabDiskSpace);
            Application.DoEvents();
            f.ScanSpace(root + "\\");
            Wait(() => !f.SpaceBusy, 20000);
            Application.DoEvents();
            Grid sg = Find<Grid>(f, x => x.Columns[0].Text == "Klasör ya da dosya");
            Check(Rows<SpaceItem>(sg) == 6 && Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length == 3 && Find<ComboBox>(f, x => x.AccessibleName == "Taranacak disk").Items.Count > 0, "disk alani sayfasi listeler, hicbir sey silinmez");
            Print(f, stem + "29.png");

            // ---- Suruculer ----
            DriverFallback(f);

            // ---- Mavi ekran: surucunun surumu ----
            string info = Crashes.DriverInfo("ntfs.sys", new DateTime(2000, 1, 1));
            Check(info.Contains("sürümü") && info.Contains("sonra güncellenmiş") && Crashes.DriverInfo("yok-boyle-surucu.sys", DateTime.Now) == "", "mavi ekrana sebep olan surucunun surumu ve tarihi");

            // ---- Wireshark dosyasi ----
            IPAddress me = IPAddress.Parse("192.168.1.15"), web = IPAddress.Parse("93.184.216.34");
            ArkaPlanBekcisi.Capture cap = new ArkaPlanBekcisi.Capture { Mine = x => x.Equals(me) };
            byte[] get = System.Text.Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: ornek.com\r\n\r\n");
            cap.Add(Packet.Parse(Ip(6, me, web, 50000, 80, 1, get), 40 + get.Length, DateTime.Now));
            cap.Add(Packet.Parse(Ip(17, me, web, 50001, 53, 0, new byte[12]), 28 + 12, DateTime.Now));
            MemoryStream ms = new MemoryStream();
            cap.WritePcap(ms);
            byte[] pc = ms.ToArray();
            Check(pc.Length == 24 + 16 + 40 + get.Length + 16 + 40 && pc[0] == 0xD4 && pc[3] == 0xA1 && pc[20] == 101 && pc[24 + 16] == 0x45 && cap.RawBytes == 80 + get.Length, "trafik Wireshark dosyasina yazilir (" + pc.Length + " bayt)");

            // ---- Onarim ----
            launched.Clear();
            Button sfc = Find<Button>(f, x => x.AccessibleName == "Sistem dosyalarını onar"), mem = Find<Button>(f, x => x.AccessibleName == "Bellek testi"), chk = Find<Button>(f, x => x.AccessibleName == "Diski denetle");
            f.SelectTab(MainForm.TabTools);
            f.Reveal(sfc);
            sfc.PerformClick(); mem.PerformClick(); chk.PerformClick();
            Check(launched.Count == 3 && launched[0] == "cmd.exe /k sfc /scannow" && launched[1].StartsWith("mdsched.exe") && launched[2].StartsWith("cmd.exe /k chkdsk ") && !launched[2].Contains("/f") && !launched[2].Contains("/r"), "onarim araclari gorunur pencerede acilir, chkdsk yalnizca okur: " + string.Join(";", launched.ToArray()));
            MainForm.Answer = q => false;
            sfc.PerformClick();
            Check(launched.Count == 3, "vazgecilince onarim baslamaz");
            Print(f, stem + "30.png");

            // ---- Menu ----
            ListBox menu = Find<ListBox>(f, x => x.AccessibleName == "Bölümler");
            f.SelectTab(MainForm.TabDrivers);
            Application.DoEvents();
            FlowLayoutPanel pc2 = Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Bilgisayarım");
            Check(menu.Items.Count == 13 && menu.Items[1].ToString().StartsWith("Programlar") && pc2.Visible && pc2.Controls.Count == 5 && Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Güvenlik").Controls.Count >= 6, "yeni sayfalar ilgili menu satirinda");
            System.Drawing.Size old = f.Size;
            f.Size = f.MinimumSize;
            Application.DoEvents();
            Control last = pc2.Controls[pc2.Controls.Count - 1];
            int edge = last.PointToScreen(new System.Drawing.Point(last.Width, 0)).X, form = f.PointToScreen(new System.Drawing.Point(f.ClientSize.Width, 0)).X;
            Check(edge <= form, "en kucuk pencerede Bilgisayarim cubugu tasmaz (" + edge + " / " + form + ")");
            f.Size = old;
            Application.DoEvents();
        }
        finally
        {
            MainForm.Answer = answer; MainForm.Launch = launch;
            InstalledList.Fake = null; Boots.Fake = null; AppCrashes.Fake = null; DiskHealth.Fake = null; Drivers.Fake = null;
        }
    }

    static void DriverFallback(MainForm f)
    {
        List<DriverRow> real = Drivers.Read();
        Check(real.Count > 0, "gercek surucu listesi okunur (" + real.Count + ")");
        Drivers.Fake = () => new List<DriverRow>
        {
            new DriverRow { Device = "Standart klavye", Provider = "Microsoft", Version = "10.0.1", Date = new DateTime(2006, 6, 21), Kind = "Klavye" },
            new DriverRow { Device = "Realtek Ses", Provider = "Realtek", Version = "6.0.1", Date = new DateTime(2018, 3, 1), Kind = "Ses" },
            new DriverRow { Device = "Garip Aygıt", Provider = "Kimbilir", Version = "1.0", Date = DateTime.Now.AddDays(-30), Kind = "Diğer", Signed = false },
        };
        f.SelectTab(MainForm.TabDrivers);
        Wait(() => f.DriversLoaded, 60000);
        Application.DoEvents();
        Grid g = Find<Grid>(f, x => x.Columns[0].Text == "Aygıt");
        int hidden = Rows<DriverRow>(g);
        CheckBox all = Find<CheckBox>(f, x => x.AccessibleName == "Microsoft sürücülerini de göster");
        all.Checked = true;
        Application.DoEvents();
        Check(hidden == 2 && Rows<DriverRow>(g) == 3, "Microsoft suruculeri istenince gorunur (" + hidden + " / " + Rows<DriverRow>(g) + ", " + g.Items.Count + ")");
        all.Checked = false;
        Select<DriverRow>(g, x => x.Provider == "Realtek");
        Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Eski bir sürücü")) != null, "eski surucu belirtilir");
        Drivers.Fake = null;
    }
}
