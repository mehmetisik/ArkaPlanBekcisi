// 2.15: virus bulgulari, kullanici hesaplari, paylasilan klasorler, sertifikalar, bozuk PATH, gizlilik izleri, geri yukleme alani.
// Gercek paylasima, sertifikaya, PATH'e, gecmise ve geri yukleme alanina dokunulmaz: hepsi sahte erisimle, test anahtarlari ve gecici klasorlerle denenir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ArkaPlanBekcisi;
using Microsoft.Win32;

class FakeShares : ShareAccess
{
    public Dictionary<string, ShareBackup> Live = new Dictionary<string, ShareBackup>(StringComparer.OrdinalIgnoreCase);
    public override List<Share> List() { return Live.Values.Select(b => new Share { Name = b.Name, Path = b.Path, Remark = b.Remark, Type = b.Type }).ToList(); }
    public override ShareBackup Save(string name, out int uses) { uses = 1; ShareBackup b; return Live.TryGetValue(name, out b) ? ShareBackup.Decode(b.Encode()) : null; }
    public override void Delete(string name) { Live.Remove(name); }
    public override void Add(ShareBackup b) { Live[b.Name] = b; }
}

class FakeCerts : CertAccess
{
    public List<RootCert> Store = new List<RootCert>();
    public List<string> Done = new List<string>();
    public override HashSet<string> MicrosoftList() { return new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "AAAA" }; }
    public override List<RootCert> List() { return Store.Select(c => new RootCert { Thumb = c.Thumb, Name = c.Name, Issuer = c.Issuer, User = c.User, Store = c.Store, Blob = c.Blob, NotAfter = c.NotAfter }).ToList(); }
    public override bool Remove(RootCert c) { Done.Add("sil " + c.Thumb); Store.RemoveAll(x => x.Thumb == c.Thumb && x.User == c.User); return true; }
    public override bool Add(RootCert c, byte[] blob) { Done.Add("ekle " + c.Thumb + " " + Convert.ToBase64String(blob)); Store.Add(new RootCert { Thumb = c.Thumb, Name = c.Name, User = c.User, Store = c.Store, Blob = blob }); return true; }
}

class FakeShadow : ShadowAccess
{
    public ShadowInfo Info = new ShadowInfo { Drive = "C:", Capacity = 500L << 30, Max = 50L << 30, Used = 30L << 30, Points = 4 };
    public List<string> Calls = new List<string>();
    public override ShadowInfo Read() { return new ShadowInfo { Drive = Info.Drive, Capacity = Info.Capacity, Max = Info.Max, Used = Math.Min(Info.Used, Info.Max), Points = Info.Points, Unbounded = Info.Unbounded }; }
    public override void Resize(string drive, string max) { Calls.Add(drive + " " + max); if (max == "UNBOUNDED") Info.Unbounded = true; else { Info.Unbounded = false; Info.Max = long.Parse(max); } }
}

static partial class Test
{
    static void Newest(MainForm f, string stem, string temp)
    {
        Func<string, bool> answer = MainForm.Answer;
        Func<bool> shell = Handy.RestartShell;
        int restarts = 0;
        Action<string, string> launch = MainForm.Launch;
        string kept = Kept.File;
        ShareAccess shares = Shares.Access;
        CertAccess certs = RootCerts.Access;
        ShadowAccess shadow = Shadow.Access;
        Func<bool, bool, RegistryKey> pathKey = PathVar.Key;
        Func<string, bool> missing = PathVar.Missing;
        string recent = Traces.RecentFolder, explorer = Traces.ExplorerKey;
        List<string> launched = new List<string>(), asked = new List<string>();
        const string testRoot = @"Software\ArkaPlanBekcisiTest215";
        try
        {
            MainForm.Answer = q => { asked.Add(q); return true; };
            MainForm.Launch = (file, args) => launched.Add(file + " " + args);
            MainForm.PretendAdmin = true;
            Handy.RestartShell = () => { restarts++; return true; };
            Kept.File = temp + @"\215\araclar.txt";

            // ---- Virus bulgulari ----
            string bad = temp + @"\virus\setup.exe";
            Directory.CreateDirectory(Path.GetDirectoryName(bad));
            File.WriteAllText(bad, "x");
            Check(Threats.Resource(new[] { "webfile:_" + bad + "|https://ornek|pid:1" }) == bad && Threats.Resource(new[] { "amsi:_x", "file:_C:\\a.exe" }) == "C:\\a.exe" && Threats.Resource(null) == "", "bulgunun dosya yolu okunur");
            Check(Threats.Kind("PUA:Win32/Presenoker") == "İstenmeyebilecek program" && Threats.Kind("Trojan:Win32/X") == "Truva atı" && Threats.Kind("Garip") == "Zararlı yazılım", "tehdit turu Turkce yazilir");
            Threats.Fake = () => Threats.Merge(new List<Threat>
            {
                new Threat { Name = "PUA:Win32/Presenoker", ThreatId = 1, Severity = 1, Status = 106, Action = 9, File = bad, When = DateTime.Now.AddDays(-100) },
                new Threat { Name = "Trojan:Win32/Deneme", ThreatId = 2, Severity = 5, Status = 3, Action = 2, File = temp + @"\virus\yok.exe", When = DateTime.Now.AddDays(-2) },
                new Threat { Name = "Trojan:Win32/Deneme", ThreatId = 2, Severity = 5, Status = 3, Action = 2, File = temp + @"\virus\yok.exe", When = DateTime.Now.AddDays(-3) },
            });
            f.SelectTab(MainForm.TabDefender);
            Wait(() => f.DefenderLoaded, 10000);
            Application.DoEvents();
            Grid vg = Find<Grid>(f, x => x.Columns.Count == 6 && x.Columns[0].Text == "Tehdit");
            Threat first = (Threat)vg.Items.Cast<ListViewItem>().First(x => x.Tag is Threat).Tag;
            Check(Rows<Threat>(vg) == 2 && first.Exists && first.ThreatId == 1, "virus bulgulari: ayni bulgu birlesir, dosyasi duran en ustte");
            Select<Threat>(vg, x => x.ThreatId == 2);
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("Trojan:Win32/Deneme (truva atı, önemi ciddi)") && x.Text.Contains("(2 kez), karantinaya alındı")) != null, "bulgunun ayrintisi yazilir");
            Select<Threat>(vg, x => x.ThreatId == 1);
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Dosya hâlâ yerinde") && x.Text.Contains("Virüs değil")) != null && Threats.Did(first) == "Dokunulmadı", "dosyasi duran bulgu uyarilir");
            launched.Clear();
            Find<Button>(f, x => x.Visible && x.Text == "Windows Güvenliği'nde aç").PerformClick();
            Check(launched.Count == 1 && launched[0].StartsWith("windowsdefender://threat/"), "Windows Guvenligi acilir");
            Print(f, stem + "40.png");
            Threats.Fake = null;
            List<Threat> real = null;
            try { real = Threats.Read(); } catch (System.Management.ManagementException) { }
            Check(real == null || real.All(t => t.Name != ""), "bu bilgisayarin Defender kayitlari okunur (" + (real == null ? "okunamadi" : real.Count.ToString()) + ")");

            // ---- Kullanici hesaplari ----
            Accounts.Fake = () => new List<Account>
            {
                new Account { Name = "Administrator", Rid = 500, Enabled = true, Admin = true },
                new Account { Name = Environment.UserName, Rid = 1001, Enabled = true, Admin = true, Me = true, Microsoft = true, Last = DateTime.Now },
                new Account { Name = "Guest", Rid = 501, Guest = true, NoPassword = true },
                new Account { Name = "gizli", Rid = 1005, Enabled = true, Hidden = true, NoPassword = true },
            };
            f.SelectTab(MainForm.TabAccounts);
            Wait(() => f.AccountsLoaded, 10000);
            Application.DoEvents();
            Grid ag = Find<Grid>(f, x => x.Columns.Count == 5 && x.Columns[0].Text == "Hesap");
            List<Account> top = ag.Items.Cast<ListViewItem>().Where(x => x.Tag is Account).Take(2).Select(x => (Account)x.Tag).ToList();
            Check(Rows<Account>(ag) == 4 && top.All(a => a.Warnings().Count > 0), "hesaplar: dikkat edilecekler en ustte");
            Select<Account>(ag, x => x.Name == "gizli");
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Giriş ekranında görünmüyor") && x.Text.Contains("Şifre zorunlu değil")) != null, "gizli ve sifresiz hesap uyarilir");
            Check(new Account { Name = "Guest", Rid = 501, Guest = true }.Warnings().Count == 0, "kapali misafir hesabi uyarilmaz");
            Accounts.Fake = null;
            List<Account> mine = Accounts.Read();
            Check(mine.Any(a => a.Me && a.Enabled) && mine.Any(a => a.Rid == 500), "bu bilgisayarin hesaplari okunur (" + string.Join(", ", mine.Select(a => a.Name + (a.Enabled ? "+" : "-")).ToArray()) + ")");

            // ---- Paylasilan klasorler ----
            Check(Shares.Who("D:(A;;0x1200a9;;;WD)") == "Herkes: okuma" && Shares.Who("") == "Herkes: tam denetim" && Shares.Who("D:(A;;FA;;;WD)") == "Herkes: tam denetim", "paylasim izni okunur yaziyla yazilir");
            FakeShares fs = new FakeShares();
            fs.Live["Belgeler"] = new ShareBackup { Name = "Belgeler", Path = @"C:\Belgeler", Remark = "Ev ağı", Sddl = "D:(A;;0x1200a9;;;WD)", Type = 0, Flags = 0x30, MaxUses = -1 };
            fs.Live["C$"] = new ShareBackup { Name = "C$", Path = @"C:\", Type = 0x80000000 };
            string original = fs.Live["Belgeler"].Encode();
            Shares.Access = fs;
            f.SelectTab(MainForm.TabShares);
            Wait(() => f.SharesLoaded, 10000);
            Application.DoEvents();
            Grid pg = Find<Grid>(f, x => x.Columns.Count == 4 && x.Columns[0].Text == "Paylaşım");
            Check(Rows<Share>(pg) == 2 && ((Share)pg.Items.Cast<ListViewItem>().First(x => x.Tag is Share).Tag).Name == "Belgeler", "paylasimlar listelenir, aga acik olan en ustte");
            Button toggle = Find<Button>(f, x => x.AccessibleName == "Paylaşım");
            Select<Share>(pg, x => x.Name == "C$");
            Application.DoEvents();
            Check(!toggle.Enabled, "Windows'un yonetim paylasimi kapatilamaz");
            Select<Share>(pg, x => x.Name == "Belgeler");
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Paylaşım izni: Herkes: okuma")) != null, "kimlerin erisebildigi yazilir");
            asked.Clear();
            toggle.PerformClick();
            Wait(() => f.SharesLoaded, 10000);
            Application.DoEvents();
            Check(!fs.Live.ContainsKey("Belgeler") && Shares.Ours("Belgeler") && asked.Any(q => q.Contains("1 bağlantı kesilir")), "paylasim kapatilir, tam kaydi saklanir");
            Select<Share>(pg, x => x.Name == "Belgeler" && x.Closed);
            Application.DoEvents();
            Check(toggle.Text == "Yeniden paylaş" && toggle.Enabled, "kapatilan paylasim listede kalir");
            Print(f, stem + "41.png");
            toggle.PerformClick();
            Wait(() => f.SharesLoaded, 10000);
            Application.DoEvents();
            Check(fs.Live.ContainsKey("Belgeler") && fs.Live["Belgeler"].Encode() == original && !Shares.Ours("Belgeler"), "paylasim izinleri ve ayarlariyla aynen geri gelir");
            Shares.Access = shares;
            List<Share> realShares = Shares.Read();
            Check(realShares.Any(s => s.Special), "bu bilgisayarin paylasimlari okunur (" + string.Join(", ", realShares.Select(s => s.Name).ToArray()) + ")");

            // ---- Sertifikalar ----
            FakeCerts fc = new FakeCerts();
            fc.Store.Add(new RootCert { Thumb = "AAAA", Name = "Bilinen Kök", Store = "AuthRoot", Blob = new byte[] { 1 } });
            fc.Store.Add(new RootCert { Thumb = "BBBB", Name = "Garip Kök", User = true, Blob = new byte[] { 2, 3 }, NotAfter = DateTime.Now.AddYears(5) });
            fc.Store.Add(new RootCert { Thumb = "7F88CD7223F3C813818C994614A89C99FA3B5247", Name = "Microsoft Authenticode(tm) Root", Blob = new byte[] { 4 } });
            RootCerts.Access = fc;
            f.SelectTab(MainForm.TabCerts);
            Wait(() => f.CertsLoaded, 10000);
            Application.DoEvents();
            Grid rg = Find<Grid>(f, x => x.Columns.Count == 5 && x.Columns[0].Text == "Sertifika");
            Check(Rows<RootCert>(rg) == 3 && ((RootCert)rg.Items.Cast<ListViewItem>().First(x => x.Tag is RootCert).Tag).Thumb == "BBBB", "sertifikalar: Microsoft listesinde olmayan en ustte");
            Button ct = Find<Button>(f, x => x.AccessibleName == "Sertifika");
            Select<RootCert>(rg, x => x.Thumb.StartsWith("7F88"));
            Application.DoEvents();
            Check(!ct.Enabled, "Windows'un kendi sertifikasi kaldirilamaz");
            Select<RootCert>(rg, x => x.Thumb == "AAAA");
            Application.DoEvents();
            Check(!ct.Enabled, "Microsoft listesindeki sertifika kaldirilamaz");
            Select<RootCert>(rg, x => x.Thumb == "BBBB");
            Application.DoEvents();
            ct.PerformClick();
            Wait(() => f.CertsLoaded, 10000);
            Application.DoEvents();
            Check(fc.Done.SequenceEqual(new[] { "sil BBBB" }) && Kept.Get("sertifika|U|Root|BBBB") == Convert.ToBase64String(new byte[] { 2, 3 }), "sertifika kaldirilir, kopyasi saklanir");
            Select<RootCert>(rg, x => x.Thumb == "BBBB" && x.Removed);
            Application.DoEvents();
            Check(ct.Text == "Geri koy" && ct.Enabled, "kaldirilan sertifika listede kalir");
            ct.PerformClick();
            Wait(() => f.CertsLoaded, 10000);
            Application.DoEvents();
            Check(fc.Done.Count == 2 && fc.Done[1] == "ekle BBBB " + Convert.ToBase64String(new byte[] { 2, 3 }) && RootCerts.OursCount() == 0, "sertifika aynen geri konur");
            Print(f, stem + "42.png");
            RootCerts.Access = certs;
            CertAccess realCerts = new CertAccess();
            HashSet<string> ms = realCerts.MicrosoftList();
            List<RootCert> realRoots = realCerts.List();
            Check(ms.Count == 0 || ms.Count > 100 && realRoots.Count(c => ms.Contains(c.Thumb)) > 10, "Microsoft'un sertifika listesi okunur (" + ms.Count + " liste, " + realRoots.Count + " sertifika)");

            // ---- Bozuk PATH ----
            Registry.CurrentUser.DeleteSubKeyTree(testRoot, false);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(testRoot + @"\U")) k.SetValue("Path", @"C:\A;C:\YOK1;%SystemRoot%;C:\a\", RegistryValueKind.ExpandString);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(testRoot + @"\M")) k.SetValue("Path", @"C:\B;C:\YOK2", RegistryValueKind.String);
            PathVar.Key = (machine, write) => Registry.CurrentUser.OpenSubKey(testRoot + (machine ? @"\M" : @"\U"), write);
            PathVar.Missing = x => x.Contains("YOK");
            Func<bool, string> pv = m => { RegistryValueKind kind; return PathVar.Get(m, out kind) + "|" + kind; };
            List<PathEntry> pe = PathVar.Find(true);
            Check(pe.Count == 3 && pe.Count(e => e.Reason == "iki kez yazılmış") == 1 && pe.Count(e => e.Machine) == 1, "bozuk PATH kayitlari bulunur: " + string.Join(", ", pe.Select(e => e.Raw + " " + e.Reason).ToArray()));
            List<PickItem> pathItems = null;
            PickForm.Answer = (title, items) => { pathItems = items; return true; };
            Button pb = Find<Button>(f, x => x.AccessibleName == "PATH kayıtlarını bul");
            f.SelectTab(MainForm.TabTools);
            f.Reveal(pb);
            pb.PerformClick();
            Application.DoEvents();
            Check(pathItems != null && pathItems.All(i => i.Checked) && pv(false) == @"C:\A;%SystemRoot%|ExpandString" && pv(true) == @"C:\B|String", "PATH'ten secilenler cikarilir, deger turu korunur");
            Check(Find<Button>(f, x => x.AccessibleName == "PATH kayıtlarını geri al").Enabled && Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ 3 kayıt PATH'ten")) != null, "PATH sonucu yazilir, geri al acilir");
            Print(f, stem + "43.png");
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(testRoot + @"\U", true)) k.SetValue("Path", @"C:\A;%SystemRoot%;C:\Yeni", RegistryValueKind.ExpandString);
            Check(PathVar.Restore(true) == 2 && pv(false) == @"C:\A;C:\YOK1;%SystemRoot%;C:\a\;C:\Yeni|ExpandString" && pv(true) == @"C:\B;C:\YOK2|String" && !PathVar.Ours(), "PATH aynen geri gelir; sonradan eklenen kayit korunur");

            // ---- Gizlilik izleri ----
            Traces.RecentFolder = temp + @"\recent";
            Directory.CreateDirectory(Traces.RecentFolder + @"\AutomaticDestinations");
            File.WriteAllText(Traces.RecentFolder + @"\AutomaticDestinations\sabit.automaticDestinations-ms", "x");
            foreach (string n in new[] { "a", "b", "c" }) File.WriteAllText(Traces.RecentFolder + "\\" + n + ".lnk", "x");
            Traces.ExplorerKey = testRoot + @"\Explorer";
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Traces.ExplorerKey + @"\RunMRU")) { k.SetValue("a", "cmd\\1"); k.SetValue("b", "notepad\\1"); k.SetValue("MRUList", "ab"); }
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Traces.ExplorerKey + @"\TypedPaths")) k.SetValue("url1", @"C:\Gizli");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Traces.ExplorerKey + @"\RecentDocs")) k.SetValue("0", new byte[] { 1 });
            List<TraceItem> tr = Traces.Find();
            Check(tr.Count == 3 && tr.Sum(t => t.Count) == 6, "gizlilik izleri sayilir: " + string.Join(", ", tr.Select(t => t.Name + " " + t.Count).ToArray()));
            PickForm.Answer = (title, items) => true;
            asked.Clear();
            Find<Button>(f, x => x.AccessibleName == "Gizlilik izlerini temizle").Press(f);
            Application.DoEvents();
            Check(asked.Any(q => q.StartsWith("6 kayıt kalıcı olarak silinsin mi?") && q.Contains("geri alınamaz")) && Directory.GetFiles(Traces.RecentFolder, "*.lnk").Length == 0 &&
                File.Exists(Traces.RecentFolder + @"\AutomaticDestinations\sabit.automaticDestinations-ms") && Traces.Find().Count == 0 && Registry.CurrentUser.OpenSubKey(Traces.ExplorerKey + @"\RecentDocs") == null,
                "gizlilik izleri sayisi sorulup silinir; sabitlenenlere dokunulmaz");
            Wait(() => restarts > 0, 5000);
            Check(Find<Label>(f, x => x.Visible && x.Text == "✓ 6 kayıt silindi.") != null && restarts == 1, "silinen iz sayisi yazilir, Gezgin yeniden baslatilir");
            Print(f, stem + "45.png");
            f.Reveal(pb);
            Print(f, stem + "46.png");

            // ---- Geri yukleme alani ----
            FakeShadow fsh = new FakeShadow();
            Shadow.Access = fsh;
            Check(Shadow.Target(fsh.Info) == 25L << 30 && !Shadow.Small(fsh.Info) && Shadow.Small(new ShadowInfo { Capacity = 500L << 30, Max = 20L << 30 }), "onerilen sinir diskin %5'i");
            Button sb = Find<Button>(f, x => x.AccessibleName == "Geri yükleme alanı");
            f.Reveal(sb);
            asked.Clear();
            sb.PerformClick();
            Wait(() => !f.ShadowBusy, 10000);
            Application.DoEvents();
            Check(fsh.Calls.SequenceEqual(new[] { "C: " + (25L << 30) }) && Kept.Get("geri-yukleme-alani") == "C:|" + (50L << 30) && asked.Any(q => q.Contains("EN ESKİLERİNDEN") && q.Contains("4 noktanın")), "geri yukleme alani kucultulur; eski noktalarin silinecegi sorulur");
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ Sınır küçültüldü. " + Recycle.Size(25L << 30) + " kullanılıyor, sınır " + Recycle.Size(25L << 30) + " (diskin %5'i), 4")) != null, "yeni sinir yazilir");
            Print(f, stem + "44.png");
            Button sback = Find<Button>(f, x => x.AccessibleName == "Geri yükleme alanını geri al");
            Check(sback.Enabled, "geri al acik");
            sback.PerformClick();
            Application.DoEvents();
            Check(fsh.Calls.Last() == "C: " + (50L << 30) && !Shadow.Ours() && !sback.Enabled, "geri yukleme alani eski sinirina doner");
            fsh.Info.Unbounded = true;
            sb.PerformClick();
            Wait(() => !f.ShadowBusy, 10000);
            Application.DoEvents();
            Check(Kept.Get("geri-yukleme-alani") == "C:|UNBOUNDED", "sinirsiz alan da saklanir");
            Find<Button>(f, x => x.Text == "Araçları eski haline getir").PerformClick();
            Application.DoEvents();
            Check(fsh.Calls.Last() == "C: UNBOUNDED" && !Shadow.Ours(), "Araclari eski haline getir geri yukleme alanini da geri alir");

            // ---- Menu ----
            Check(Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Gizlilik ve erişim").Controls.Count == 7 && Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Ağ").Controls.Count == 6, "yeni sayfalar ilgili satirlarda");
        }
        finally
        {
            MainForm.Answer = answer; MainForm.Launch = launch; MainForm.PretendAdmin = false; Kept.File = kept; Handy.RestartShell = shell;
            Threats.Fake = null; Accounts.Fake = null; Shares.Access = shares; RootCerts.Access = certs; Shadow.Access = shadow; PickForm.Answer = null;
            PathVar.Key = pathKey; PathVar.Missing = missing; Traces.RecentFolder = recent; Traces.ExplorerKey = explorer;
            Registry.CurrentUser.DeleteSubKeyTree(testRoot, false);
        }
    }
}
