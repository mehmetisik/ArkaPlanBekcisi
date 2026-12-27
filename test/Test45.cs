// 2.38: Guvenlik duvari karari, "Dışarıya kapat" ve yeni acilan port uyarisi. Gercek kurallara dokunulmaz (FakeWall).
// "Test.exe /duvar sonuc.txt" gercek duvari ve portlari yalnizca okur.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using ArkaPlanBekcisi;

class FakeWall : WallAccess
{
    public WallState State = new WallState();
    public bool Refuses, Breaks;
    public ManualResetEvent Hang = new ManualResetEvent(true);
    public override WallState Read()
    {
        Hang.WaitOne(30000);
        if (Breaks) throw new InvalidOperationException("deneme");
        return new WallState { Profiles = State.Profiles, Cards = State.Cards, Off = State.Off, Shut = State.Shut, OpenByDefault = State.OpenByDefault, Rules = State.Rules.ToList(), Services = State.Services, Files = State.Files };
    }
    public override void Add(string name, string file) { if (Refuses) throw new UnauthorizedAccessException(); State.Rules.Add(new WallRule { Name = name, App = file.ToLowerInvariant(), Allow = false }); }
    public override bool Has(string name) { return State.Rules.Exists(x => x.Name == name); }
    public override void Remove(string name) { State.Rules.RemoveAt(State.Rules.FindIndex(x => x.Name == name)); }
}

static partial class Test
{
    static int RealWall(string file)
    {
        Stopwatch w = Stopwatch.StartNew();
        WallState s = Wall.Access.Read();
        StringBuilder b = new StringBuilder("sure " + w.ElapsedMilliseconds + " ms, profil " + s.Profiles + ", kart " + string.Join(",", s.Cards.ToArray()) + ", kural " + s.Rules.Count + ", kapali " + s.Off + "\r\n");
        foreach (Connection c in Ports.Read().Where(x => x.Remote == null && x.Reach == Connection.ToAll).OrderBy(x => !x.Tcp).ThenBy(x => x.LocalPort))
        {
            string f = s.FileOf(c.Pid, MainForm.PathOfPid(c.Pid));
            Verdict v = s.Judge(c, f);
            HashSet<string> names;
            b.AppendLine((c.Tcp ? "TCP " : "UDP ") + c.Local + ":" + c.LocalPort + " | " + new[] { "BELIRSIZ", "engelli", "bazi", "ev", "ACIK" }[v.Kind] + " | " + v.Rule + " | " + f + (s.Services.TryGetValue(c.Pid, out names) ? " [" + string.Join(",", names.Take(4).ToArray()) + "]" : ""));
        }
        w.Restart();
        List<OpenPort> open = OpenPort.Read();
        b.AppendLine("--- yeni port denetimi " + w.ElapsedMilliseconds + " ms");
        foreach (OpenPort o in open) b.AppendLine(o.Text + " | " + o.Key);
        File.WriteAllText(file, b.ToString(), Encoding.UTF8);
        return 0;
    }

    /// Gercek duvar okunur ama yazilmaz: eklenen/silinen kural yalnizca burada durur, bizim eski kurallar gizlenir
    class HalfWall : WallAccess
    {
        readonly List<WallRule> mine = new List<WallRule>();
        public override WallState Read() { WallState s = base.Read(); s.Rules.RemoveAll(x => x.Name.StartsWith(Wall.Mark)); lock (mine) s.Rules.AddRange(mine); return s; }
        public override void Add(string name, string file) { lock (mine) mine.Add(new WallRule { Name = name, App = file.ToLowerInvariant(), Allow = false }); }
        public override bool Has(string name) { lock (mine) return mine.Exists(x => x.Name == name); }
        public override void Remove(string name) { lock (mine) mine.RemoveAt(mine.FindIndex(x => x.Name == name)); }
    }

    /// Gercek baglantilarla "Dışarıya kapat": Test.exe /duvar-ekran sonuc.txt programadi
    static int RealWallPage(string file, string program)
    {
        string temp = Path.Combine(Path.GetTempPath(), "ArkaPlanBekcisiTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        StringBuilder b = new StringBuilder();
        try
        {
            Kept.File = temp + @"\araclar.txt"; Journal.File = temp + @"\islemler.txt"; Journal.Legacy = temp + @"\eski.txt"; MainForm.TrustFile = temp + @"\g.txt"; MainForm.WatchFile = temp + @"\u.txt";
            HomeReader.Fake = GoodHome; MainForm.Answer = q => true; MainForm.Told = q => b.AppendLine("DEDI: " + q); MainForm.PretendAdmin = true;
            Wall.Access = new HalfWall();
            using (MainForm f = new MainForm(new WindowsStore(), temp + @"\ui\ui.txt"))
            {
                f.Show();
                Wait(() => f.Loaded, 60000);
                f.SelectTab(MainForm.TabPorts);
                Wait(() => f.WallLoaded, 10000);
                Wait(() => false, 3000);
                Grid g = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Program");
                Action<string> dump = t =>
                {
                    b.AppendLine("== " + t);
                    foreach (ListViewItem x in g.Items) { PortRow r = x.Tag as PortRow; if (r != null && r.C.Remote == null && r.Program.IndexOf(program, StringComparison.OrdinalIgnoreCase) >= 0) b.AppendLine((x.Selected ? "* " : "  ") + r.Text + " | sutun: " + x.SubItems[11].Text + " | " + ((Badge)x.SubItems[11].Tag).Tone + " | " + r.File); }
                };
                dump("once");
                ListViewItem row = g.Items.Cast<ListViewItem>().FirstOrDefault(x => { PortRow r = x.Tag as PortRow; return r != null && r.C.Tcp && r.C.Remote == null && r.Program.IndexOf(program, StringComparison.OrdinalIgnoreCase) >= 0 && r.C.Reach == Connection.ToAll; });
                if (row == null) b.AppendLine("PROGRAM YOK");
                else
                {
                    row.Selected = true;
                    Application.DoEvents();
                    Button shut = Find<Button>(f, x => x.Visible && x.Text == "Dışarıya kapat");
                    b.AppendLine("dugme " + (shut == null ? "yok" : shut.Enabled ? "acik" : "kapali"));
                    if (shut != null) shut.PerformClick();
                    Application.DoEvents(); dump("hemen sonra");
                    Wait(() => false, 6000); dump("6 sn sonra");
                    Print(f, Path.ChangeExtension(file, ".png"));
                }
                f.Close();
            }
        }
        finally { try { Directory.Delete(temp, true); } catch (IOException) { } }
        File.WriteAllText(file, b.ToString(), Encoding.UTF8);
        return 0;
    }

    static void WallRules()
    {
        Connection web = Con("0.0.0.0", 8080, null);
        const string exe = @"c:\p\a.exe";
        Func<WallState, string, int> judge = (s, f) => s.Judge(web, f).Kind;
        Func<WallRule[], WallState> state = r => new WallState { Rules = r.ToList() };
        Check(judge(state(new WallRule[0]), exe) == Verdict.Blocked, "izin kurali yoksa duvar engeller");
        Check(judge(state(new[] { new WallRule { App = exe } }), exe) == Verdict.Open && judge(state(new[] { new WallRule { App = exe } }), @"c:\p\b.exe") == Verdict.Blocked, "izin yalnizca kendi programina yarar");
        Check(judge(state(new[] { new WallRule { App = exe }, new WallRule { App = exe, Allow = false } }), exe) == Verdict.Blocked, "engel izinden ustundur");
        Check(judge(state(new[] { new WallRule { App = exe }, new WallRule { Allow = false, Remote = "1.2.3.4" } }), exe) == Verdict.Open, "tek adresi engelleyen kural acik programi kapali gostermez");
        Check(judge(state(new[] { new WallRule { Remote = "LocalSubnet" } }), exe) == Verdict.HomeOnly && judge(state(new[] { new WallRule { Remote = "10.0.0.5" } }), exe) == Verdict.Some, "yalnizca ev agina / bazi adreslere izin ayrilir");
        Check(judge(state(new[] { new WallRule { Profiles = 4 } }), exe) == Verdict.Blocked && judge(state(new[] { new WallRule { Protocol = 17 } }), exe) == Verdict.Blocked && judge(state(new[] { new WallRule { Interfaces = new[] { "vEthernet" } } }), exe) == Verdict.Blocked, "baska ag turunun, protokolun ve kartin izni sayilmaz");
        Check(judge(new WallState { Off = 2 }, exe) == Verdict.Open && judge(new WallState { Shut = 2, Rules = new List<WallRule> { new WallRule() } }, exe) == Verdict.Blocked && judge(new WallState { OpenByDefault = 2 }, exe) == Verdict.Open, "duvar kapali, hepsini engelle ve varsayilan izin");
        Check(judge(state(new[] { new WallRule { Special = true } }), exe) == Verdict.Blocked && judge(state(new[] { new WallRule { Special = true } }), @"c:\program files\windowsapps\x\x.exe") == Verdict.Unknown && judge(state(new[] { new WallRule { App = exe } }), "") == Verdict.Unknown, "magaza uygulamasinin izni baskasina yaramaz, bilinmeyen program \"engelli\" sayilmaz");
        WallState svc = state(new[] { new WallRule { App = @"c:\w\svchost.exe", Service = "termservice" } });
        Check(judge(svc, @"c:\w\svchost.exe") == Verdict.Blocked, "baska servisin izni sayilmaz");
        svc.Services[web.Pid] = new HashSet<string> { "termservice" };
        Check(judge(svc, @"c:\w\svchost.exe") == Verdict.Open, "servisin izni kendi surecine yarar");
        Check(WallState.PortIn("80, 8000-8090", 8080) && !WallState.PortIn("80,443", 8080) && WallState.PortIn("RPC", 49670) && !WallState.PortIn("RPC", 8080) && WallState.PortIn("RPC-EPMap", 135) && WallState.PortIn("", 5), "port listesi okunur");
        Check(Wall.Refuse("system", 445) != null && Wall.Refuse("", 80) != null && Wall.Refuse(Environment.SystemDirectory.ToLowerInvariant() + @"\svchost.exe", 5040) != null && Wall.Refuse(exe, 3389).Contains("Uzaktan erişim") && Wall.Refuse(exe, 80) == null, "Windows'un parcalari buradan kapatilmaz");
        Check(OpenPort.KeyOf(@"C:\D\app-1.0.9\D.exe", 6463) == OpenPort.KeyOf(@"C:\D\app-1.0.12\d.exe", 6463) && OpenPort.KeyOf(exe, 50000) == OpenPort.KeyOf(exe, 61000) && OpenPort.KeyOf(exe, 80) != OpenPort.KeyOf(exe, 81), "guncelleme ve degisken port \"yeni\" sayilmaz");
    }

    /// 2.39: sol menu ve sayfa bulma
    static void MenuTest(MainForm f, string stem)
    {
        ListBox menu = Find<ListBox>(f, x => x.AccessibleName == "Bölümler");
        Pages pages = Find<Pages>(f, x => true);
        List<PageGroup> rows = menu.Items.Cast<PageGroup>().ToList();
        Check(rows.Count == 13 && rows.Sum(x => x.Pages.Count) == pages.TabPages.Count && pages.TabPages.All(p => rows.Count(g => g.Pages.Contains(p)) == 1), "her sayfa menude tam bir kez var (" + pages.TabPages.Count + ")");
        Check(rows.All(x => x.Pages.Count <= 7), "hicbir satirda 7'den cok sayfa yok");
        System.Drawing.Size was = f.Size;
        List<string> two = new List<string>(), cut = new List<string>();
        foreach (PageGroup g in rows.Where(x => x.Pages.Count > 1))
        {
            menu.SelectedIndex = rows.IndexOf(g);
            Application.DoEvents();
            FlowLayoutPanel bar = Find<FlowLayoutPanel>(f, x => x.Visible && x.AccessibleName == g.Name);
            if (bar.Controls.Cast<Control>().Select(x => x.Top).Distinct().Count() > 1) two.Add(g.Name);
            if (g.Name == "Uzak bilgisayar" || g.Name == "Güvenlik" || g.Name == "Gizlilik ve erişim") Print(f, stem + "-menu" + rows.IndexOf(g) + ".png");
            f.Size = f.MinimumSize;
            Application.DoEvents();
            if (bar.Controls.Cast<Control>().Select(x => x.Top).Distinct().Count() > 2) cut.Add(g.Name);
            f.Size = was;
            Application.DoEvents();
        }
        Check(two.Count == 0 && cut.Count == 0, "ust dugmeler tek satira, en kucuk pencerede en cok iki satira sigar (" + string.Join(", ", two.Concat(cut).ToArray()) + ")");

        TextBox search = Find<TextBox>(f, x => x.AccessibleName == "Listelerde ara");
        FlowLayoutPanel found = Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Bulunan sayfalar");
        Func<string[]> names = () => found.Controls.OfType<FlatTool>().Select(x => x.Text).ToArray();
        search.Text = "KAMERA";
        Application.DoEvents();
        Check(found.Visible && names().Length == 1 && names()[0] == "Gizlilik ve erişim › Kamera ve mikrofon", "sayfa adi yazinca dugmesi cikar (" + string.Join(", ", names()) + ")");
        Print(f, stem + "-bul.png");
        found.Controls.OfType<FlatTool>().First().PerformClick();
        Application.DoEvents();
        Check(f.SelectedTab == MainForm.TabCamera && search.Text == "" && !found.Visible, "dugme sayfayi acar, arama temizlenir");
        search.Text = "surucu";
        Application.DoEvents();
        Check(names().Contains("Bilgisayarım › Sürücüler") && pages.OpenFound() && f.SelectedTab == MainForm.TabDrivers, "Turkce harfsiz yazilsa da bulur, Enter ilkini acar");
        search.Text = "disk";
        Application.DoEvents();
        Check(names().Length >= 4 && names()[0].Contains("› Disk"), "adi uyanlar once gelir (" + string.Join(", ", names()) + ")");
        search.Text = "zzqq";
        Application.DoEvents();
        Check(!found.Visible && !pages.OpenFound(), "uyan sayfa yoksa serit cikmaz");
        search.Text = "";
        Application.DoEvents();
    }

    static void UiWall(string temp, string shot)
    {
        WallRules();
        string folder = temp + @"\duvar-ui", stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(shot)), Path.GetFileNameWithoutExtension(shot)) + "-f", told = null, kept = Kept.File, asked = null;
        WallAccess access = Wall.Access;
        FakeWall fake = new FakeWall();
        fake.State.Files[999009] = @"c:\windows\system32\svchost.exe";
        fake.State.Files[999000] = @"c:\p\oyun.exe";
        fake.State.Files[999002] = @"c:\p\kapali.exe";
        fake.State.Rules.Add(new WallRule { Name = "Oyun izni", App = @"c:\p\oyun.exe" });
        fake.State.Rules.Add(new WallRule { Name = "Uzak Masaüstü", Ports = "3389", Remote = "LocalSubnet" });
        int before = fake.State.Rules.Count;
        Func<List<Connection>> ports = Ports.Read;
        Func<string, bool> answer = MainForm.Answer;
        Func<HomeFacts> facts = HomeReader.Fake;
        Action<string> say = MainForm.Told;
        bool admin = MainForm.PretendAdmin;
        List<OpenPort> open = new List<OpenPort> { new OpenPort { Key = "a|80", Name = "Eski", Port = "80" } };
        try
        {
            Kept.File = temp + @"\duvar-araclar.txt";
            Wall.Access = fake;
            MainForm.PretendAdmin = true;
            MainForm.Told = q => told = q;
            MainForm.Answer = q => { asked = q; return true; };
            HomeReader.Fake = () => { HomeFacts h = GoodHome(); h.Ports = open.ToList(); return h; };
            Ports.Read = () => new List<Connection> { Con("0.0.0.0", 3389, null), Con("0.0.0.0", 7000, null), Con("0.0.0.0", 7002, null), Con("::1", 49671, null), Con("192.168.1.15", 50001, "1.2.3.4") };
            using (MainForm f = new MainForm(new WindowsStore(), folder + @"\ui.txt"))
            {
                f.Show();
                Wait(() => f.Loaded && f.HomeLoaded, 60000);
                Application.DoEvents();
                Func<string, HomeItem> item = k => f.HomeItems().Find(x => x.Key.StartsWith(k));

                // ---- Yeni port ----
                Check(item("port") != null && item("port").Tone == Tone.Good && File.Exists(folder + @"\portlar.txt"), "ilk bakista hicbir port \"yeni\" sayilmaz");
                open.Add(new OpenPort { Key = "b|7000", Name = "Yeni program", Port = "7000" });
                Button again = Find<Button>(f, x => x.Visible && x.Text == "Yeniden bak");
                again.PerformClick();
                Wait(() => f.HomeLoaded && item("port|") != null, 10000);
                Application.DoEvents();
                HomeItem news = item("port|");
                Check(news != null && news.Look && news.Result == "Yeni program" && news.Tab == MainForm.TabPorts && news.Text.Contains("port 7000") && !news.Text.Contains("Eski"), "yeni acilan port Bugun'de yazar");
                Print(f, stem + "1.png");
                open.RemoveAt(1);
                again.PerformClick();
                Wait(() => f.HomeLoaded, 10000);
                Check(item("port|") != null && new PortBook(folder + @"\portlar.txt").Fresh.Count == 1, "program kapansa da \"Gordum\" denene dek hatirlanir");
                Grid hg = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Ne");
                Application.DoEvents();
                hg.SelectedItems.Clear();
                hg.Items.Cast<ListViewItem>().First(x => x.Name.StartsWith("port|")).Selected = true;
                Application.DoEvents();
                Find<Button>(f, x => x.Visible && x.Text == "Gördüm").PerformClick();
                Check(item("port|") == null && item("port").Tone == Tone.Good && new PortBook(folder + @"\portlar.txt").Fresh.Count == 0, "\"Gordum\" deyince taninan olur");

                // ---- Duvar sutunu ----
                f.SelectTab(MainForm.TabPorts);
                Wait(() => f.WallLoaded, 10000);
                Application.DoEvents();
                Grid g = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Program");
                Func<int, ListViewItem> row = n => g.Items.Cast<ListViewItem>().FirstOrDefault(x => x.Tag is PortRow && ((PortRow)x.Tag).C.LocalPort == n);
                Func<int, string> reach = n => row(n).SubItems[11].Text;
                Action<int> pick = n => { g.SelectedItems.Clear(); row(n).Selected = true; Application.DoEvents(); };
                Check(reach(3389) == "Ev ağına açık" && reach(7000) == "Dışarıya açık" && reach(7002) == "Duvar engelliyor" && reach(49671) == "Yalnızca bu bilgisayar" && reach(50001) == "İnternetle bağlı", "duvarin izin verip vermedigi satirda yazar (" + reach(3389) + ", " + reach(7000) + ", " + reach(7002) + ")");
                Button shut = Find<Button>(f, x => x.Visible && x.Text == "Dışarıya kapat");
                pick(3389);
                Check(!shut.Enabled && Find<Label>(f, x => x.Visible && x.Text.Contains("Uzaktan erişim")) != null, "Uzak Masaustu icin dogru sayfa gosterilir");
                pick(7002);
                Check(!shut.Enabled && Find<Label>(f, x => x.Visible && x.Text.Contains("izin veren bir kural yok")) != null, "zaten engelli olani kapatmak gerekmez");
                pick(7000);
                Check(shut.Enabled && Find<Label>(f, x => x.Visible && x.Text.Contains("Oyun izni")) != null, "acik olanin hangi izinle acik oldugu yazar");
                Print(f, stem + "2.png");

                // ---- Disariya kapat ----
                fake.Refuses = true;
                shut.PerformClick();
                Check(asked.Contains("yönetici") && !f.IsDisposed && fake.State.Rules.Count == before && !Wall.Ours(@"c:\p\oyun.exe"), "Windows izin vermezse kapatildi denmez");
                fake.Refuses = false;
                shut.PerformClick();
                Wait(() => f.WallLoaded && reach(7000) == "Sen kapattın", 10000);
                Application.DoEvents();
                Check(asked.Contains("dışarıya kapatılsın mı") && fake.State.Rules.Count == before + 1 && reach(7000) == "Sen kapattın" && reach(3389) == "Ev ağına açık", "yalnizca secilen program icin tek kural eklenir");
                pick(7000);
                Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Dinliyor, sen kapattın")) != null, "alt yazi da kapali der");
                Check(shut.Enabled && shut.Text == "Engeli kaldır", "dugme engeli kaldirmaya doner");
                System.Drawing.Size was = f.Size;
                f.Size = f.MinimumSize;
                Application.DoEvents();
                Print(f, stem + "3.png");
                f.Size = was;
                OpenChange undo = f.OpenChanges().Find(x => x.Id.StartsWith(Wall.Prefix));
                f.Changed();
                undo = f.OpenChanges().Find(x => x.Id.StartsWith(Wall.Prefix));
                Check(undo != null && undo.Admin && undo.New == "Dışarıya kapalı", "\"Geri al\" sayfasinda gorunur");
                undo.Undo();
                Check(!undo.Still() && fake.State.Rules.Count == before && fake.State.Rules[0].Name == "Oyun izni", "geri alinca yalnizca bizim kural silinir, eski hali kalir");
                Wait(() => f.WallLoaded && reach(7000) == "Dışarıya açık", 10000);
                Check(reach(7000) == "Dışarıya açık", "satir yeniden acik gorunur");
                pick(7000);
                shut.PerformClick();
                Wait(() => f.WallLoaded && reach(7000) == "Sen kapattın", 10000);
                fake.State.Rules.RemoveAll(x => x.Name.StartsWith(Wall.Mark)); // Windows'tan elle silindi
                pick(7000);
                shut.PerformClick();
                Check(!Wall.Ours(@"c:\p\oyun.exe") && fake.State.Rules.Count == before, "elle silinmis kural da sorunsuz geri alinir");
                // ---- 2.40: ekran eski kalmasin ----
                Button pause = Find<Button>(f, x => x.Visible && x.Text == "Yenilemeyi durdur");
                pause.PerformClick();
                pick(7000);
                shut.PerformClick();
                Check(reach(7000) == "Sen kapattın", "yenileme durdurulmusken de sonuc hemen yazar (" + reach(7000) + ")");
                shut.PerformClick();
                Check(reach(7000) == "Dışarıya açık" && fake.State.Rules.Count == before, "engel kalkinca da hemen yazar");
                pause.PerformClick();
                Wait(() => f.WallLoaded, 10000);
                fake.Hang.Reset(); // okuma takildi
                pick(7000);
                shut.PerformClick();
                Check(reach(7000) == "Sen kapattın" && !f.WallLoaded, "duvar okumasi takilsa da sonuc yazar");
                g.SelectedItems.Clear();
                fake.State.Rules.RemoveAll(x => x.Name.StartsWith(Wall.Mark));
                MainForm.WallPatience = 1;
                Wait(() => false, 1500);
                fake.Hang = new ManualResetEvent(true); // eski okuma hala asili, yenisi baslar
                Wait(() => f.WallLoaded, 10000);
                Check(f.WallLoaded && reach(7000) == "Dışarıya açık", "takilan okuma birakilir, yenisi yapilir");
                MainForm.WallPatience = 20;
                fake.Breaks = true;
                pick(7000);
                shut.PerformClick(); // kayit duruyor: engeli kaldir
                shut.PerformClick();
                Wait(() => false, 2500);
                Check(Wall.Ours(@"c:\p\oyun.exe") && fake.State.Rules.Count == before + 1, "duvar okunamasa da engel konur");
                fake.Breaks = false;
                MenuTest(f, stem);
                f.Close();
            }
        }
        finally { Wall.Access = access; Kept.File = kept; Ports.Read = ports; MainForm.Answer = answer; HomeReader.Fake = facts; MainForm.Told = say; MainForm.PretendAdmin = admin; }
    }
}
