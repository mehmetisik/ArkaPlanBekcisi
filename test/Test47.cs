// 2.42: Suruculer: katalogda arama, yedekleyip kurma, eskisine donme, BIOS yalnizca bilgi.
// Internete cikilmaz, pnputil calismaz: DriverCatalog.Page/Fetch, Migration.Runner ve DriverSetup kancalari sahtedir.
// "Test.exe /surucu sonuc.txt": gercek katalogu ve gercek aygitlari yalnizca okur; bir paketi indirip acar ama KURMAZ.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static string CatRow(int n, string title, string products, string date, string version)
    {
        string id = n.ToString("00000000") + "-0000-0000-0000-000000000000";
        Func<int, string, string> c = (i, v) => "<td class=\"x\" id=\"" + id + "_C" + i + "_R0\">\r\n <a href='#'>" + v + "</a> </td>";
        return "<tr id=\"" + id + "_R0\" style=\"\">" + c(0, "") + c(1, title) + c(2, products) + c(3, "Drivers (Other Hardware)") + c(4, date) + c(5, version) + "<td id=\"" + id + "_C6_R0\"><span id=\"" + id + "_originalSize\">402792</span></td></tr>";
    }

    const string Win11 = "Windows 11 Client,  version 24H2 and later,  Servicing Drivers, Windows 11 Client,  version 24H2 and later,  Upgrade &amp; Servicing Drivers";
    const string NoResult = "<span id=\"ctl00_catalogBody_noResultText\">We did not find any results</span>";
    const string DevId = @"USB\VID_0BDA&PID_C821\1";
    static string Inf(string cls, string version, string id) { return "[Version]\r\nClass=" + cls + "\r\nDriverVer = 07/16/2026," + version + "\r\n[Realtek.NTamd64.10.0]\r\n%X% = Kur, " + id + "   ;8821CE\r\n"; }
    static DriverRow Radio(string version, string inf) { return new DriverRow { Id = DevId, Device = "Deneme Bluetooth", Class = "BLUETOOTH", Kind = "Bluetooth", Provider = "Realtek", Version = version, Inf = inf, Date = new DateTime(2018, 1, 9), Hardware = new[] { @"USB\VID_0BDA&PID_C821&REV_0110", @"USB\VID_0BDA&PID_C821" } }; }
    static DriverRow Firmware() { return new DriverRow { Bios = true, Id = "BIOS", Class = "FIRMWARE", Kind = "BIOS", Device = "BIOS – Deneme PC1", Maker = "Deneme PC1", Provider = "AMI", Version = "V1.01", Date = new DateTime(2024, 5, 21), Hardware = new[] { @"UEFI\RES_{841c0f16-556b-2d0d-b750-ed393339e813}" } }; }

    static void CatalogTest()
    {
        List<string> q = DriverCatalog.Queries(new[] { @"PCI\VEN_10EC&DEV_C821&SUBSYS_1&REV_00", @"PCI\VEN_10EC&DEV_C821&SUBSYS_1", @"PCI\VEN_10EC&DEV_C821&CC_0280" });
        Check(q.SequenceEqual(new[] { @"PCI\VEN_10EC&DEV_C821&SUBSYS_1", @"PCI\VEN_10EC&DEV_C821" }), "once ozel, sonra genel kimlik aranir: " + string.Join(" ", q.ToArray()));
        Check(DriverCatalog.Queries(new[] { @"BTHENUM\DEV_AABBCCDDEEFF", @"SWD\X" }).Count == 0, "aygitin adresi internete gitmez");
        Check(DriverCatalog.Queries(Firmware().Hardware).SequenceEqual(new[] { "841c0f16-556b-2d0d-b750-ed393339e813" }), "BIOS kimligi { } olmadan aranir");
        string site = "https://www.catalog.update.microsoft.com/Search.aspx?q=";
        Check(DriverCatalog.Address(new[] { @"PCI\VEN_10EC&DEV_C821&SUBSYS_1&REV_00", @"PCI\VEN_10EC&DEV_C821&SUBSYS_1" }) == site + "PCI%5CVEN_10EC%26DEV_C821" && DriverCatalog.Address(new[] { @"ACPI\PNP0C02" }) == site + "ACPI%5CPNP0C02", "katalog adresi kimlikle kurulur");
        Check(DriverCatalog.Address(new[] { @"BTHENUM\DEV_AABBCCDDEEFF" }) == null && DriverCatalog.Address(new[] { @"BTHENUM\{0000110b-0000-1000-8000-00805f9b34fb}_VID&1" }) == null && DriverCatalog.Address(new string[0]) == null, "adres iceren ya da aranamayan kimlik tarayiciya gitmez");
        List<CatalogDriver> l = DriverCatalog.Parse("<table>" + CatRow(1, "Realtek (16.1.2.3)", Win11, "7/15/2026", "16.1.2.3") + "</table>");
        Check(l.Count == 1 && l[0].Version == "16.1.2.3" && l[0].Date == new DateTime(2026, 7, 15) && l[0].Size == 402792 && l[0].Products.Contains("Upgrade & Servicing"), "katalog satiri okunur");
        Check(DriverCatalog.Parse(NoResult).Count == 0 && Throws<InvalidOperationException>(() => DriverCatalog.Parse("<html>baska sayfa</html>")), "sonuc yok ile bozuk sayfa karismaz");
        Check(DriverCatalog.Release("25H2") == 252 && DriverCatalog.Suits(l[0].Products, true, 252) && !DriverCatalog.Suits(l[0].Products, true, 232) && !DriverCatalog.Suits(l[0].Products, false, 252), "Windows surumune uymayan elenir");
        Check(DriverCatalog.Suits("Windows - Client, version 21H2 and later, Servicing Drivers", false, 222) && DriverCatalog.Suits("Windows 10 and later drivers", true, 252) && !DriverCatalog.Suits("Windows 7", true, 252) && !DriverCatalog.Suits("Windows Server 2019 and later", true, 252), "Windows 10 ve ortak surumler uyar, 7 ve sunucu uymaz");

        Func<string, string, string, CatalogDriver> c = (v, date, title) => new CatalogDriver { Id = v, Version = v, Title = title, Date = DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture) };
        Func<string, bool> any = p => true;
        DriverRow r = Radio("1.5.1012.3", "oem11.inf");
        DriverFind f = DriverCatalog.Judge(r, new List<CatalogDriver> { c("1.5.1009.3", "2018-01-30", "a"), c("16.1.0.0", "2025-10-29", "a"), c("16.2.0.0", "2026-07-15", "a"), c("99.0.0.0", "2026-08-01", "Realtek - Extension - 99") }, any);
        Check(f.Newer && f.Best.Version == "16.2.0.0" && f.All.Count == 2, "en yenisi secilir; eski surum ve ek parca onerilmez");
        f = DriverCatalog.Judge(r, new List<CatalogDriver> { c("1.5.1009.3", "2018-01-30", "a") }, any);
        Check(!f.Newer && !f.Unsure, "tarihi yeni ama surumu eski olan onerilmez");
        f = DriverCatalog.Judge(r, new List<CatalogDriver> { c("9.0.0.0", "2016-01-01", "a") }, any);
        Check(!f.Newer && f.Unsure, "surumu buyuk ama tarihi eski olan onerilmez");
        Check(DriverCatalog.Link("x 'https://kotu.example/a.cab' 'https://catalog.s.download.windowsupdate.com/d/b.cab'").EndsWith("/b.cab") && DriverCatalog.Link("'https://windowsupdate.com.kotu.example/a.cab'") == null, "yalnizca Microsoft sunucusundan indirilir");

        string ver;
        Check(DriverSetup.Matches(Inf("Bluetooth", "16.2.0.0", @"USB\VID_0BDA&PID_C821"), r, out ver) && ver == "16.2.0.0", "uygun surucu dosyasi taninir");
        Check(!DriverSetup.Matches(Inf("Bluetooth", "16.2.0.0", @"USB\VID_0BDA&PID_C821&MI_00"), r, out ver) && !DriverSetup.Matches(Inf("Extension", "16.2.0.0", @"USB\VID_0BDA&PID_C821"), r, out ver) && !DriverSetup.Matches(Inf("Bluetooth", "1.0", @"USB\VID_0BDA&PID_C821").Replace("amd64", "arm64"), r, out ver), "baska aygit, baska tur ve ARM surucusu elenir");
        string open = "";
        foreach (string k in new[] { "FIRMWARE", "SYSTEM", "SCSIADAPTER", "HDC", "DISKDRIVE", "USB", "DISPLAY", "SECURITYDEVICES", "PROCESSOR", "" }) { DriverRow x = Radio("1.0", "oem1.inf"); x.Class = k; if (DriverSetup.Refuse(x) == null) open += " " + k; }
        DriverRow ms = Radio("1.0", "oem1.inf"), inbox = Radio("1.0", "bth.inf");
        ms.Provider = "Microsoft";
        Check(open == "" && DriverSetup.Refuse(Firmware()) != null && DriverSetup.Refuse(ms) != null && DriverSetup.Refuse(inbox) != null && DriverSetup.Refuse(r) == null, "BIOS, disk, yonga seti, USB, ekran karti kurulamaz" + open);
    }

    static int RealDrivers(string file)
    {
        StringBuilder b = new StringBuilder();
        List<DriverRow> all = Drivers.Read();
        b.AppendLine(all.Count + " satir");
        foreach (DriverRow d in all.Where(x => x.Bios || x.Class.Equals("BLUETOOTH", StringComparison.OrdinalIgnoreCase) && DriverSetup.Refuse(x) == null || x.Class.Equals("MEDIA", StringComparison.OrdinalIgnoreCase) && !x.Microsoft && DriverCatalog.Queries(x.Hardware).Count > 0).OrderBy(x => x.Class.Equals("MEDIA", StringComparison.OrdinalIgnoreCase)).Take(4))
        {
            DriverFind f = DriverCatalog.Find(d);
            b.AppendLine(d.Device + " | " + d.Version + " | " + d.Date.ToString("yyyy-MM-dd") + " | aranan: " + string.Join(" ; ", DriverCatalog.Queries(d.Hardware).ToArray()));
            b.AppendLine("  hata=" + (f.Error ?? "-") + " en iyi=" + (f.Best == null ? "-" : f.Best.Version + " " + f.Best.Date.ToString("yyyy-MM-dd")) + " yeni=" + f.Newer + " belirsiz=" + f.Unsure + " kurulabilir=" + (DriverSetup.Refuse(d) ?? "evet"));
            if (f.Best == null || DriverSetup.Refuse(d) != null) continue;
            string work = Path.Combine(Path.GetTempPath(), "BekciSurucuDeneme-" + Guid.NewGuid().ToString("N")), version;
            Directory.CreateDirectory(work);
            try { string inf = DriverSetup.Prepare(d, f.Best, work, s => { }, out version); b.AppendLine("  paket: " + (inf == null ? "uymadi" : Path.GetFileName(inf) + " " + version) + " (kurulmadi)"); }
            catch (InvalidOperationException e) { b.AppendLine("  paket hatasi: " + e.Message); }
            finally { Directory.Delete(work, true); }
        }
        File.WriteAllText(file, b.ToString(), Encoding.UTF8);
        return 0;
    }

    static void UiDrivers(string temp, string shot)
    {
        CatalogTest();
        string root = temp + @"\surucu", stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(shot)), Path.GetFileNameWithoutExtension(shot)) + "-s", kept = Kept.File, backup = DriverSetup.BackupRoot, asked = null, told = null;
        Directory.CreateDirectory(root + @"\is");
        string workRoot = DriverSetup.WorkRoot;
        Func<string, bool> answer = MainForm.Answer;
        Action<string> say = MainForm.Told;
        Action<string, string> launch = MainForm.Launch;
        int patience = DriverSetup.Patience;
        DriverRow now = Radio("1.5.1012.3", "oem11.inf"), other = Radio("5.0", "oem7.inf");
        other.Id = @"PCI\VEN_1234&DEV_0001\1"; other.Device = "Deneme disk denetleyicisi"; other.Class = "SCSIADAPTER"; other.Hardware = new[] { @"PCI\VEN_1234&DEV_0001" };
        DriverRow lost = new DriverRow { Id = @"PCI\VEN_5555&DEV_0002\1", Device = "Bilinmeyen aygıt", Kind = "Bilinmiyor", Problem = 28, Hardware = new[] { @"PCI\VEN_5555&DEV_0002&SUBSYS_9", @"PCI\VEN_5555&DEV_0002" } };
        List<string> ran = new List<string>(), packages = new List<string> { "oem7.inf", "oem11.inf" };
        bool yes = true, export = true, signed = true, accept = true;
        int addCode = 0;
        try
        {
            Kept.File = root + @"\araclar.txt";
            DriverSetup.BackupRoot = root + @"\yedek";
            DriverSetup.Patience = 100;
            DriverSetup.WorkRoot = root + @"\is";
            DriverSetup.Current = id => id == DevId ? now : null;
            DriverSetup.Packages = () => packages.ToList();
            DriverSetup.Signer = p => signed ? "CN=Deneme, O=Microsoft Corporation" : null;
            Drivers.Fake = () => new List<DriverRow> { Firmware(), now, other, lost };
            DriverCatalog.Page = x => x.StartsWith("841c0f16") ? NoResult : CatRow(1, "Realtek", Win11.Replace("24H2", "21H2") + ", Windows 10 and later", "7/15/2026", "16.2.0.0");
            DriverCatalog.Fetch = (id, file) => { ran.Add("indir"); File.WriteAllText(file, "cab"); };
            Migration.Runner = (file, args) =>
            {
                ran.Add(Path.GetFileNameWithoutExtension(file) + " " + args);
                string last = args.TrimEnd('"');
                last = last.Substring(last.LastIndexOf('"') + 1);
                if (file.EndsWith("expand.exe")) { File.WriteAllText(last + @"\a.inf", Inf("Bluetooth", "16.2.0.0", @"USB\VID_0BDA&PID_C821")); return 0; }
                if (args.StartsWith("/export-driver")) { if (!export) return 5; File.WriteAllText(last + @"\eski.inf", "x"); return 0; }
                if (args.EndsWith("/install")) { packages.Add("oem31.inf"); if (accept) { now = Radio("16.2.0.0", "oem31.inf"); return addCode; } return 259; }
                if (args.StartsWith("/delete-driver oem31.inf")) { packages.Remove("oem31.inf"); if (args.EndsWith("/uninstall")) now = Radio("1.5.1012.3", "oem11.inf"); return 0; }
                return args.EndsWith("/subdirs") ? 259 : 1;
            };
            MainForm.PretendAdmin = true;
            MainForm.Answer = x => { asked = x; return yes; };
            MainForm.Told = x => told = x;
            List<string> opened = new List<string>();
            MainForm.Launch = (file, args) => opened.Add(file);

            // ---- Motor ----
            Action<string> step = s => { };
            Action none = () => { };
            DriverFind f = DriverCatalog.Find(now);
            Check(f.Error == null && f.Newer && f.Best.Version == "16.2.0.0", "arama yeni surumu bulur " + f.Error);
            DriverFind forced = new DriverFind { Newer = true, Best = f.Best, All = f.All };
            Check(Throws<InvalidOperationException>(() => DriverSetup.Install(Firmware(), forced, step, none)) && Throws<InvalidOperationException>(() => DriverSetup.Install(other, forced, step, none)) && ran.Count == 0, "BIOS ve disk denetleyicisi motorda da kilitli: hicbir komut calismaz");
            signed = false;
            Check(Throws<InvalidOperationException>(() => DriverSetup.Install(now, f, step, none)) && ran.SequenceEqual(new[] { "indir" }), "imzasiz paket acilmaz");
            signed = true; export = false; ran.Clear();
            Check(Throws<InvalidOperationException>(() => DriverSetup.Install(now, f, step, none)) && !ran.Exists(x => x.Contains("/add-driver")) && DriverRecord.All().Count == 0, "yedek alinamazsa kurulmaz");
            export = true; accept = false; ran.Clear();
            DriverResult r = DriverSetup.Install(now, f, step, none);
            Check(!r.Ok && DriverRecord.All().Count == 0 && !packages.Contains("oem31.inf") && now.Version == "1.5.1012.3", "Windows uygun bulmazsa paket ve kayit kalmaz: " + r.Text);
            accept = true;
            Check(Directory.GetFileSystemEntries(DriverSetup.WorkRoot).Length == 0, "indirilen paket silinir");

            // ---- Sayfa ----
            using (MainForm m = new MainForm(new WindowsStore(), root + @"\ui\ui.txt"))
            {
                m.Show();
                Wait(() => m.Loaded && m.HomeLoaded, 60000);
                m.SelectTab(MainForm.TabDrivers);
                Action settle = () => { Application.DoEvents(); Wait(() => !m.DriverWorking && m.DriversLoaded, 20000); Application.DoEvents(); };
                settle();
                Grid g = Find<Grid>(m, x => x.Visible && x.Columns[0].Text == "Aygıt");
                Func<string, Button> b = n => Find<Button>(m, x => x.Visible && x.Text == n);
                Func<string, bool> says = t => Find<Label>(m, x => x.Visible && x.Text.Contains(t)) != null;
                Func<int, string> cell = i => g.Items.Cast<ListViewItem>().First(x => x.Tag is DriverRow && ((DriverRow)x.Tag).Id == DevId).SubItems[i].Text;
                Check(g.Items[0].Name.StartsWith("#") && g.Items[0].Text.Contains("BIOS") && !b("Yeni sürüm ara").Enabled && !b("Yedekle ve kur…").Enabled, "BIOS en ustte, secim yokken dugmeler kapali");

                Select<DriverRow>(g, x => x.Bios);
                Application.DoEvents();
                Check(b("Yeni sürüm ara").Enabled && !b("Yedekle ve kur…").Enabled && says("BIOS buradan güncellenmez"), "BIOS'ta yalnizca arama var");
                b("Yeni sürüm ara").PerformClick(); settle();
                Check(says("güncel olduğu anlamına gelmez") && !b("Yedekle ve kur…").Enabled, "katalogda olmayan BIOS'a guncel denmez");
                Print(m, stem + "1.png");
                DriverCatalog.Page = x => CatRow(2, "Deneme Firmware", Win11, "8/1/2026", "2.0.0.0");
                b("Yeni sürüm ara").PerformClick(); settle();
                Check(says("daha yeni tarihli bir BIOS var: 2.0.0.0") && !b("Yedekle ve kur…").Enabled, "yeni BIOS gosterilir ama kurulamaz");
                Print(m, stem + "2.png");
                b("İnternette ara").PerformClick();
                Check(opened.Count == 1 && opened[0].StartsWith("https://") && opened[0].Contains("BIOS"), "uretici sayfasi yalnizca dugmeyle aranir");

                DriverCatalog.Page = x => "<html>degismis sayfa</html>";
                Select<DriverRow>(g, x => x.Id == DevId);
                Application.DoEvents();
                b("Yeni sürüm ara").PerformClick(); settle();
                Check(says("Arama yapılamadı") && cell(5) == "Aranamadı" && !b("Yedekle ve kur…").Enabled, "katalog degisirse 'guncel' denmez");
                DriverCatalog.Page = x => CatRow(1, "Realtek", "Windows 10 and later drivers", "7/15/2026", "16.2.0.0");
                b("Yeni sürüm ara").PerformClick(); settle();
                Check(cell(5) == "16.2.0.0" && b("Yedekle ve kur…").Enabled && !b("Eski sürücüye dön…").Enabled, "yeni surum satirda yazar, kurulabilir");
                Print(m, stem + "3.png");

                // ---- Kimlik ve sag tik (2.43) ----
                Func<string, ToolStripItem> menu = t => { ContextMenuStrip c = new ContextMenuStrip(); m.FillMenu(g, c); return c.Items.Cast<ToolStripItem>().FirstOrDefault(x => x.Text.StartsWith(t)); };
                Check(cell(6) == @"USB\VID_0BDA&PID_C821" && says(@"Kimlik: USB\VID_0BDA&PID_C821"), "kimlik satirda ve altta yazar");
                Check(menu("Kimliği kopyala").Enabled && menu("Bütün kimliklerini kopyala (2)").Enabled, "sag tikta kimlik kopyalanabilir");
                opened.Clear();
                menu("Katalogda ara").PerformClick();
                Check(opened.Count == 1 && opened[0] == "https://www.catalog.update.microsoft.com/Search.aspx?q=USB%5CVID_0BDA%26PID_C821", "sag tikla tarayicida katalog aramasi acilir");
                Select<DriverRow>(g, x => x.Problem == 28);
                Application.DoEvents();
                Check(g.Items.Cast<ListViewItem>().Any(x => x.Name.StartsWith("#") && x.Text.Contains("Sürücüsü yok")) && says("Sürücüsü kurulu değil") && menu("Katalogda ara").Enabled, "surucusu olmayan aygit ayri bolumde, katalogda aranabilir");
                b("Yeni sürüm ara").PerformClick(); settle();
                Check(says("Katalogda bu aygıt için sürücü var") && !b("Yedekle ve kur…").Enabled, "surucusuz aygitta bulunan yazar, yedeksiz kurulmaz");
                Print(m, stem + "6.png");
                Select<DriverRow>(g, x => x.Id == DevId);
                Application.DoEvents();

                ran.Clear(); yes = false;
                b("Yedekle ve kur…").PerformClick(); settle();
                Check(asked.Contains("1.5.1012.3") && asked.Contains("16.2.0.0") && ran.Count == 0, "once iki surumu yazip sorar, vazgecince dokunmaz");
                yes = true; addCode = 3010;
                b("Yedekle ve kur…").PerformClick(); settle();
                int saved = ran.FindIndex(x => x.Contains("/export-driver oem11.inf")), added = ran.FindIndex(x => x.EndsWith("/install"));
                DriverRecord rec = DriverRecord.Read(DevId);
                Check(saved > 0 && added > saved && rec != null && rec.OldVersion == "1.5.1012.3" && rec.Infs.SequenceEqual(new[] { "oem31.inf" }) && cell(3) == "16.2.0.0", "once yedekler, sonra kurar; kayit tutulur");
                Check(told != null && told.Contains("yeniden başlat") && b("Eski sürücüye dön…").Enabled && !b("Yedekle ve kur…").Enabled, "yeniden baslatma gerekiyorsa soyler, geri donus acilir");
                Print(m, stem + "4.png");
                m.Changed();
                OpenChange o = m.OpenChanges().Find(x => x.Id == DriverRecord.Prefix + DevId);
                Check(o != null && o.Slow != null && o.Admin && o.Old.Contains("1.5.1012.3"), "\"Geri al\" sayfasinda gorunur");

                // Baska yolla degismisse dokunulmaz
                DriverRow ours = now;
                now = Radio("17.0.0.0", "oem40.inf"); ran.Clear();
                DriverResult foreign = DriverSetup.Back(DevId, step);
                Check(!foreign.Ok && foreign.Text == DriverSetup.Foreign && ran.Count == 0 && DriverRecord.Read(DevId) != null, "baska yolla degisen surucuye dokunulmaz");
                now = ours;

                b("Eski sürücüye dön…").PerformClick(); settle();
                Check(now.Version == "1.5.1012.3" && ran.Exists(x => x.Contains("/delete-driver oem31.inf /uninstall")) && !ran.Exists(x => x.Contains("/delete-driver oem11")) && DriverRecord.Read(DevId) == null && cell(3) == "1.5.1012.3" && !b("Eski sürücüye dön…").Enabled, "eskisine doner, yalnizca bizim paket kaldirilir");
                Check(File.ReadAllText(Journal.File).Contains("Deneme Bluetooth"), "kurma ve geri donme gunluge yazilir");

                // Kurulum yeniden baslatmayi bekliyor: surum hala eski ama paket duruyor, kayit silinmez
                packages.Add("oem31.inf");
                new DriverRecord { Id = DevId, Device = "Deneme", OldVersion = "1.5.1012.3", OldInf = "oem11.inf", NewVersion = "16.2.0.0", Folder = root + @"\yedek", Infs = new List<string> { "oem31.inf" } }.Save();
                DriverSetup.Tidy(new List<DriverRow> { now });
                bool stays = DriverRecord.Read(DevId) != null;
                packages.Remove("oem31.inf");
                DriverSetup.Tidy(new List<DriverRow> { now });
                Check(stays && DriverRecord.Read(DevId) == null, "bekleyen kurulumun kaydi durur, bitenin silinir");

                System.Drawing.Size old = m.Size;
                m.Size = m.MinimumSize;
                Application.DoEvents();
                Print(m, stem + "5.png");
                m.Size = old;
            }
        }
        finally
        {
            MainForm.Answer = answer; MainForm.Told = say; MainForm.Launch = launch; MainForm.PretendAdmin = false;
            Migration.Runner = null; Drivers.Fake = null;
            DriverSetup.Current = null; DriverSetup.Packages = null; DriverSetup.Signer = null; DriverSetup.BackupRoot = backup; DriverSetup.Patience = patience; DriverSetup.WorkRoot = workRoot;
            DriverCatalog.Page = null; DriverCatalog.Fetch = null;
            Kept.File = kept;
        }
    }
}
