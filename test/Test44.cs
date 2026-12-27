// 2.36: Internet kesintileri, "Bugün"de yeni cihaz uyarisi ve dugmelerin baslattigi islerin ustte yazmasi. Gercek ping gitmez (LineState.Read sahte).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    static bool SideBar(Control c) { return (GetWindowLong(c.Handle, -16) & 0x100000) != 0; }

    static LineState Line(long modem, long net) { return new LineState { Connected = true, Modem = modem, Internet = net }; }

    static void OutageLogs(string temp)
    {
        OutageLog l = new OutageLog();
        DateTime t = new DateTime(2026, 12, 25, 21, 0, 0);
        Action<int, LineState> add = (n, s) => { for (int i = 0; i < n; i++) { t = t.AddSeconds(5); l.Add(t, s); } };
        l.Begin();
        add(10, Line(2, 15)); add(1, Line(2, -1)); add(10, Line(2, 15));
        Check(l.All.Count == 0 && l.Watched == 100, "tek kayip ping kesinti sayilmaz");
        add(12, Line(2, -1));
        Check(l.Open != null && l.All.Count == 1 && l.All[0].Where == Outage.Provider, "modem yanit verirken kesilirse sorun saglayicida, sururken de yazar");
        add(10, Line(2, 15));
        Check(l.Open == null && l.All[0].Seconds == 60 && !l.All[0].Slow, "duzelince suresi kesinlesir (" + l.All[0].Seconds + " sn)");
        add(6, Line(-1, -1)); add(2, Line(2, 15)); add(6, Line(-1, -1)); add(20, Line(2, 15));
        Check(l.All.Count == 2 && l.All[1].Where == Outage.Modem && l.All[1].Seconds == 70, "modem de susarsa sorun evde; kisa arali kesinti tek satir (" + l.All.Count + ", " + l.All.Last().Seconds + ")");
        add(3, new LineState()); add(20, Line(2, 15));
        Check(l.All.Count == 3 && l.All[2].Where == Outage.Cable, "bilgisayarin baglantisi koparsa ayrilir");
        add(12, Line(2, 400)); add(20, Line(2, 15));
        Check(l.All.Count == 4 && l.All[3].Slow && l.All[3].Ms == 400 && l.All[3].Where == Outage.Provider && l.Open == null, "yavaslama ayri yazilir");
        add(12, Line(180, 300)); add(20, Line(2, 15));
        Check(l.All.Count == 5 && l.All[4].Slow && l.All[4].Where == Outage.Modem, "modeme giden yol da yavassa sorun Wi-Fi'da");
        double w = l.Watched;
        add(3, Line(2, -1)); t = t.AddHours(2); add(1, Line(2, 15));
        Check(l.Open == null && l.All[5].Seconds < 20 && l.Watched - w < 60, "bilgisayar uyurken gecen sure kesinti sayilmaz");
        OutageLog q = new OutageLog();
        q.Begin();
        for (int i = 0; i < 4; i++) q.Add(t.AddSeconds(5 * i), Line(-1, i == 0 ? 15 : -1));
        Check(q.All.Count == 1 && q.All[0].Where == Outage.Unknown, "modem ping'e hic yanit vermiyorsa suclanmaz");
        string file = temp + @"\kesinti\kesintiler.txt";
        l.Save(file);
        OutageLog r = new OutageLog();
        r.Load(file);
        Check(r.All.Count == 6 && r.All[0].Line == l.All[0].Line && r.All[3].Slow && r.All[3].Ms == 400 && Outage.Parse("bozuk\tsatir") == null, "kesintiler dosyadan okunur");
    }

    static Connection Con(string local, int port, string remote) { return new Connection { Tcp = true, Pid = 999000 + port % 10, State = remote == null ? 2 : 5, Local = IPAddress.Parse(local), LocalPort = port, Remote = remote == null ? null : IPAddress.Parse(remote), RemotePort = remote == null ? 0 : 443 }; }

    static void Reaches()
    {
        Check(Con("127.0.0.1", 1, null).Reach == Connection.OnlyHere && Con("::1", 1, null).Reach == Connection.OnlyHere && Con("::", 1, null).Reach == Connection.ToAll && Con("192.168.1.15", 1, null).Reach == Connection.ToAll, "dinleyen port: yalnizca bu bilgisayar / disariya acik");
        Check(Con("192.168.1.15", 1, "192.168.1.1").Reach == Connection.ToHome && Con("192.168.1.15", 1, "172.32.0.1").Reach == Connection.ToNet && Con("192.168.1.15", 1, "8.8.8.8").Reach == Connection.ToNet && Con("192.168.1.15", 1, "192.168.1.15").Reach == Connection.OnlyHere && Con("::1", 1, "::1").Reach == Connection.OnlyHere, "kurulmus baglanti: ev agi / internet / kendisi");
        Check(Con("::ffff:192.168.1.15", 1, "::ffff:10.0.0.2").Reach == Connection.ToHome && Con("fe80::1", 1, "fe80::2").Reach == Connection.ToHome && Con("2a00::1", 1, "2a00::2").Reach == Connection.ToNet, "IPv6 adresleri de ayrilir");
    }

    static void UiLines(string temp, string shot)
    {
        Reaches();
        OutageLogs(temp);
        string folder = temp + @"\hat-ui", stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(shot)), Path.GetFileNameWithoutExtension(shot)) + "-e";
        Func<LineState> read = LineState.Read;
        Func<LanInfo> local = Lan.Local; Func<IPAddress, string> probe = Lan.Probe; Func<IPAddress, IPAddress, string> names = Lan.NameOf;
        Func<string, bool> answer = MainForm.Answer;
        int asked = 0, wait = 0;
        LineState now = Line(2, 15);
        List<string> there = new List<string> { "10.9.0.1", "10.9.0.7" };
        try
        {
            LineState.Read = () => { Interlocked.Increment(ref asked); return now; };
            Lan.Local = () => new LanInfo { Ip = IPAddress.Parse("10.9.0.20"), Mask = IPAddress.Parse("255.255.255.0"), Gateway = IPAddress.Parse("10.9.0.1"), Mac = "00-11-22-33-44-55" };
            Lan.Probe = a => { if (wait > 0) Thread.Sleep(wait); return there.Contains(a.ToString()) ? "AA-BB-CC-00-00-" + a.GetAddressBytes()[3].ToString("X2") : ""; };
            Lan.NameOf = (a, gw) => a.ToString() == "10.9.0.9" ? "android-9" : "";
            using (MainForm f = new MainForm(new WindowsStore(), folder + @"\ui.txt"))
            {
                f.Show();
                Wait(() => f.Loaded && f.HomeLoaded, 60000);
                Control bar = Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Çalışan işler");
                Wait(() => !bar.Visible, 5000);
                Func<string, HomeItem> item = k => f.HomeItems().Find(x => x.Key.StartsWith(k));

                // ---- Kesintiler ----
                f.SelectTab(MainForm.TabOutage);
                Wait(() => false, 6000);
                Check(asked == 0 && !f.OutageOn && !bar.Visible, "sen baslatmadan hicbir ping gitmez");
                Button start = Find<Button>(f, x => x.Visible && x.Text == "Kaydı başlat");
                start.PerformClick();
                Wait(() => f.Outages.Now != null, 5000);
                Application.DoEvents();
                Check(f.OutageOn && start.Text == "Kaydı durdur" && JobOn(f, "İnternet kesintileri kaydediliyor") != null, "baslatinca ustte yazar");
                now = Line(2, -1);
                Wait(() => f.Outages.Open != null, 16000);
                Application.DoEvents();
                Check(f.Outages.Open != null && File.ReadAllLines(folder + @"\kesintiler.txt").Length == 1, "kesinti baslayinca dosyaya yazilir");
                f.SelectTab(MainForm.TabServices);
                Application.DoEvents();
                Check(JobOn(f, "İnternet kaydı: şu an kesik") != null, "baska sayfadayken de kesik oldugu ustte yazar");
                f.SelectTab(MainForm.TabOutage);
                foreach (string line in new[] { "2026-12-20 21:10:05\t2026-12-20 21:14:20\tkesik\tsaglayici\t0", "2026-12-21 18:02:00\t2026-12-21 18:09:30\tyavas\tmodem\t310" }) f.Outages.All.Insert(0, Outage.Parse(line));
                f.SelectTab(MainForm.TabServices); f.SelectTab(MainForm.TabOutage);
                Application.DoEvents();
                Grid g = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Başladı");
                g.Items.Cast<ListViewItem>().First(x => x.Text.StartsWith("20.12")).Selected = true;
                Application.DoEvents();
                Check(Find<Label>(f, x => x.Visible && x.Text.Contains("4 dk 15 sn kesildi") && x.Text.Contains("sağlayıcında")) != null, "secilen kesinti ve sebebi anlatilir");
                Print(f, stem + "1.png");
                System.Drawing.Size was = f.Size;
                f.Size = f.MinimumSize;
                Application.DoEvents();
                Print(f, stem + "2.png");
                Check(!SideBar(g), "pencere daralinca gereksiz yatay cubuk kalmaz (kesintiler)");
                f.Size = was;
                string report = f.OutageReport();
                Check(report.Contains("20.12.2026 21:10:05 – 21:14:20  4 dk 15 sn  Kesildi  Sorun: İnternet sağlayıcısı") && !report.Contains(Environment.MachineName), "liste saglayiciya verilecek gibi kopyalanir, kisisel bilgi yazmaz");
                Check(item("kesinti|") != null && item("kesinti|").Tab == MainForm.TabOutage, "Bugun'de internet kesintisi yazar");
                f.WindowState = FormWindowState.Minimized;
                int a = asked;
                Wait(() => asked > a, 12000);
                Check(f.OutageOn && asked > a, "gorev cubugundayken kayit surer");
                f.WindowState = FormWindowState.Normal;
                Application.DoEvents();
                JobEnd(f, "İnternet kaydı: şu an kesik").PerformClick();
                Application.DoEvents();
                a = asked;
                Wait(() => false, 6000);
                Check(!f.OutageOn && asked == a && f.Outages.Open == null && start.Text == "Kaydı başlat", "ustteki dugme durdurur, ping kesilir");
                start.PerformClick();
                f.ToTray();
                Check(!f.OutageOn && MainForm.LastNotice.Contains("kaydı durdu"), "saatin yanina kuculunce durur ve soyler");
                f.FromTray(-1);
                Application.DoEvents();
                Check(!f.OutageOn, "geri gelince kendiliginden baslamaz");

                // ---- Erisim ----
                Func<List<Connection>> ports = Ports.Read;
                WallAccess wall = Wall.Access;
                try
                {
                    Wall.Access = new FakeWall { State = new WallState { Off = 2 } };
                    Ports.Read = () => new List<Connection> { Con("::1", 49671, null), Con("0.0.0.0", 3389, null), Con("192.168.1.15", 50000, "1.2.3.4"), Con("127.0.0.1", 50001, "127.0.0.1") };
                    f.SelectTab(MainForm.TabPorts);
                    Application.DoEvents();
                    Grid pg = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Program");
                    List<ListViewItem> pr = pg.Items.Cast<ListViewItem>().Where(x => x.Tag is PortRow).ToList();
                    Func<int, string> reach = n => { ListViewItem i = pr.Find(x => ((PortRow)x.Tag).C.LocalPort == n); return i == null ? null : i.SubItems[11].Text; };
                    Check(reach(49671) == "Yalnızca bu bilgisayar" && reach(3389) == "Dışarıya açık" && reach(50000) == "İnternetle bağlı" && reach(50001) == null && pg.Columns[11].DisplayIndex == 1, "erisim sutunu adin yaninda, dinleyen hep gorunur, ic baglanti gizli");
                    pr.Find(x => ((PortRow)x.Tag).C.LocalPort == 49671).Selected = true;
                    Application.DoEvents();
                    Check(Find<Label>(f, x => x.Visible && x.Text.Contains("ağdan ya da internetten bağlanılamaz")) != null, "secilince anlami yazar");
                    Print(f, stem + "5.png");
                }
                finally { Ports.Read = ports; Wall.Access = wall; }

                // ---- Yeni cihaz ----
                f.SelectTab(MainForm.TabHome);
                Application.DoEvents();
                Button scan = Find<Button>(f, x => x.Visible && x.Text == "Ağı tara");
                scan.PerformClick();
                Wait(() => !f.DevicesBusy, 20000);
                Check(item("cihaz") != null && item("cihaz").Tone == Tone.Good, "ilk taramada kimse \"yeni\" sayilmaz");
                there.Add("10.9.0.9");
                wait = 600;
                scan.PerformClick();
                Application.DoEvents();
                Check(JobOn(f, "Ağ taranıyor") != null && !scan.Enabled, "tarama surerken ustte yazar");
                Wait(() => false, 2200);
                Check(bar.Controls.Cast<Control>().Count(x => x.Visible) == 2, "ayni is iki kez yazilmaz");
                JobEnd(f, "Ağ taranıyor").PerformClick();
                Wait(() => !f.DevicesBusy, 20000);
                Check(item("cihaz").Tone == Tone.Good && item("cihaz|") == null, "yarida durdurulan tarama listeyi degistirmez");
                wait = 0;
                scan.PerformClick();
                Wait(() => !f.DevicesBusy, 20000);
                Application.DoEvents();
                HomeItem fresh = item("cihaz|");
                Check(fresh != null && fresh.Tone == Tone.Warn && fresh.Result == "android-9" && fresh.Tab == MainForm.TabDevices, "yeni cihaz Bugun'de yazar");
                f.Size = f.MinimumSize;
                Application.DoEvents();
                Print(f, stem + "3.png");
                Check(!SideBar(Find<Grid>(f, x => x.Visible)), "pencere daralinca gereksiz yatay cubuk kalmaz (Bugun)");
                f.Size = was;

                // ---- Dugmenin baslattigi is ----
                HomeReader.Fake = () => { Thread.Sleep(3500); return GoodHome(); };
                Button again = Find<Button>(f, x => x.Visible && x.Text == "Yeniden bak");
                again.PerformClick();
                Application.DoEvents();
                Check(!bar.Visible, "kisa isler icin serit cikip kaybolmaz");
                Wait(() => bar.Visible, 3000);
                Button on = JobOn(f, "Bugün: Yeniden bak");
                Check(on != null && !on.Parent.Controls.Cast<Control>().Any(x => x != on && x.Visible), "uzun suren her is, dugmesinin adiyla ustte yazar");
                Print(f, stem + "4.png");
                Wait(() => f.HomeLoaded && !bar.Visible, 8000);
                Check(!bar.Visible, "is bitince yazi kalkar");
                f.Close();
            }
        }
        finally { LineState.Read = read; Lan.Local = local; Lan.Probe = probe; Lan.NameOf = names; MainForm.Answer = answer; HomeReader.Fake = GoodHome; }
    }
}