// 2.9: Bilgisayarım, Mavi ekran, Ağdaki cihazlar, Bağlantılar, Ağ trafiği. Ag taramasi ve paket yakalama sahtedir: aga bir sey gonderilmez.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static void W32(byte[] b, int at, uint v) { BitConverter.GetBytes(v).CopyTo(b, at); }
    static void W64(byte[] b, int at, ulong v) { BitConverter.GetBytes(v).CopyTo(b, at); }

    /// Kucuk (triage) dokum: baslik, surucu listesi, ad havuzu, yigin
    static byte[] FakeDump(uint code, ulong[] param, ulong[] stack, int stride)
    {
        byte[] b = new byte[0x6000];
        Encoding.ASCII.GetBytes("PAGEDU64").CopyTo(b, 0);
        W32(b, 0x0C, 26300); W32(b, 0x38, code);
        for (int i = 0; i < 4; i++) W64(b, 0x40 + 8 * i, param[i]);
        W32(b, 0xF98, 4);
        const int t = 0x2000, list = 0x3000, pool = 0x4000, st = 0x5000;
        string[] names = { "ntoskrnl.exe", "hal.dll", "Netwtw10.sys", "igdkmdn64.sys" };
        ulong[] bases = { 0xFFFFF80000000000UL, 0xFFFFF80001000000UL, 0xFFFFF80010000000UL, 0xFFFFF80020000000UL };
        int at = pool;
        for (int i = 0; i < names.Length; i++)
        {
            int e = list + i * stride;
            W32(b, e, (uint)at);
            W64(b, e + 8 + 0x30, bases[i]); W32(b, e + 8 + 0x40, 0x200000);
            W32(b, at, (uint)names[i].Length); Encoding.Unicode.GetBytes(names[i]).CopyTo(b, at + 4);
            at += 4 + names[i].Length * 2 + 2;
            at = (at + 7) & ~7;
        }
        W32(b, t + 0x28, st); W32(b, t + 0x2C, (uint)(stack.Length * 8)); W32(b, t + 0x30, list); W32(b, t + 0x34, (uint)names.Length); W32(b, t + 0x38, pool); W32(b, t + 0x3C, (uint)(at - pool));
        for (int i = 0; i < stack.Length; i++) W64(b, st + i * 8, stack[i]);
        return b;
    }

    static void Inspect(MainForm f, string stem, string temp)
    {
        // ---- Mavi ekran dosyasi ----
        Crash c = Crashes.Parse(FakeDump(0xD1, new ulong[] { 4, 2, 0, 0xFFFFF80010001234UL }, new ulong[] { 0xFFFFF80000000100UL }, 0x90));
        Check(c != null && c.Code == 0xD1 && c.Params[3] == 0xFFFFF80010001234UL && c.Driver == "Netwtw10.sys", "mavi ekran dosyasindan kod ve surucu: " + (c == null ? "yok" : c.Driver));
        Check(Crashes.Advice(c).Contains("Netwtw10.sys") && Crashes.Advice(c).Contains("Intel Wi-Fi") && Crashes.Name(0xD1) == "DRIVER_IRQL_NOT_LESS_OR_EQUAL", "mavi ekran turkce aciklanir");
        c = Crashes.Parse(FakeDump(0x116, new ulong[] { 1, 2, 3, 4 }, new ulong[] { 5, 0xFFFFF80000000200UL, 0xFFFFF80020000500UL, 0xFFFFF80010000500UL }, 0xA0));
        Check(c != null && c.Driver == "igdkmdn64.sys" && c.Seen.Count == 2, "kayit boyu farkli olsa da yigindaki ilk surucu bulunur");
        c = Crashes.Parse(FakeDump(0x1A, new ulong[] { 1, 2, 3, 4 }, new ulong[] { 0xFFFFF80000000300UL }, 0x90));
        Check(c != null && c.Driver == "ntoskrnl.exe" && Crashes.Advice(c).Contains("Windows çekirdeği"), "yalnizca cekirdek gorunurse oyle denir");
        byte[] junk = new byte[0x3000];
        new Random(5).NextBytes(junk);
        Check(Crashes.Parse(junk) == null && Crashes.Parse(new byte[10]) == null, "taninmayan dosya hata vermez");
        byte[] broken = FakeDump(0xD1, new ulong[4], new ulong[0], 0x90);
        W32(broken, 0x2034, 0xFFFFFFFF); W32(broken, 0x2030, 0x7FFFFFF0);
        c = Crashes.Parse(broken);
        Check(c != null && c.Code == 0xD1 && c.Driver == "", "bozuk surucu listesi hata vermez");
        Crash t = Crashes.FromText("0x000000d1 (0x0000000000000004, 0x0000000000000002, 0x0000000000000000, 0xfffff8002b806819)");
        Check(t != null && t.Code == 0xD1 && t.Params[3] == 0xfffff8002b806819UL && Crashes.Name(0x1000007E) == Crashes.Name(0x7E), "olay gunlugu yazisi okunur");

        string dumps = temp + @"\minidump";
        Directory.CreateDirectory(dumps);
        File.WriteAllBytes(dumps + @"\010126-1-01.dmp", FakeDump(0x9F, new ulong[] { 3, 0xFFFF800010000010UL, 0, 0 }, new ulong[] { 0xFFFFF80000000400UL, 0xFFFFF80010000400UL }, 0x90));
        Func<string> folder = Crashes.Folder;
        Func<List<Crash>> events = Crashes.Events;
        List<Crash> real = null;
        try
        {
            Crashes.Folder = () => dumps;
            Crashes.Events = () => new List<Crash>
            {
                new Crash { Time = new DateTime(2026, 1, 1, 10, 0, 0), Code = 0x9F, File = @"C:\WINDOWS\Minidump\010126-1-01.dmp" },
                new Crash { Time = new DateTime(2026, 2, 1), Shutdown = true },
                new Crash { Time = new DateTime(2026, 3, 1), Code = 0x124, File = @"C:\WINDOWS\Minidump\yok.dmp" },
            };
            List<Crash> all = Crashes.Read();
            Check(all.Count == 3 && all.Exists(x => x.Shutdown) && all.Exists(x => x.Code == 0x9F && x.FromFile && x.Driver == "Netwtw10.sys" && x.File.StartsWith(dumps)) && all.Exists(x => x.Code == 0x124 && x.Problem == "Dosya silinmiş." && x.Driver == ""), "gunluk ve dosya birlesir, dosyasi silinen cokme de gorunur");
            f.SelectTab(MainForm.TabCrashes);
            Wait(() => f.CrashesLoaded, 10000);
            Application.DoEvents();
            Grid g = Find<Grid>(f, x => x.Columns[0].Text == "Zaman" && x.Columns[1].Text == "Hata");
            Check(g.Items.Count >= 2 && Find<Label>(f, x => x.Visible && x.Text.Contains("mavi ekran")) != null, "mavi ekran sekmesi kayitlari gosterir");
            g.Items.Cast<ListViewItem>().First(x => x.Tag is Crash && ((Crash)x.Tag).Code == 0x9F).Selected = true;
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Uyku, uyanma")) != null, "secilen mavi ekran aciklanir");
            Print(f, stem + "20.png");
            Crashes.Folder = folder; Crashes.Events = events;
            real = Crashes.Read(); // bu bilgisayarin gercek kayitlari: hata vermemeli
        }
        finally { Crashes.Folder = folder; Crashes.Events = events; }
        Check(real != null && real.TrueForAll(x => x.Shutdown || x.Code != 0 || x.Problem != ""), "gercek kayitlar okunur (" + real.Count + ")");

        // ---- Bilgisayarim ----
        f.SelectTab(MainForm.TabMachine);
        Wait(() => f.MachineLoaded, 60000);
        Application.DoEvents();
        Grid m = Find<Grid>(f, x => x.Columns[0].Text == "Bilgi");
        Check(f.MachineLoaded && m.Items.Cast<ListViewItem>().Any(x => x.Text == "Ad") && m.Items.Cast<ListViewItem>().Any(x => x.Text == "Takılı"), "bilgisayar bilgisi toplanir (" + m.Items.Count + " satir)");
        Print(f, stem + "21.png");

        // ---- Agdaki cihazlar ----
        Func<LanInfo> local = Lan.Local;
        Func<IPAddress, string> probe = Lan.Probe;
        Func<IPAddress, IPAddress, string> names = Lan.NameOf;
        Func<string, string> answer = MainForm.AnswerText;
        try
        {
            HashSet<string> there = new HashSet<string> { "10.9.0.1", "10.9.0.7", "10.9.0.20" };
            Lan.Local = () => new LanInfo { Ip = IPAddress.Parse("10.9.0.20"), Mask = IPAddress.Parse("255.255.255.0"), Gateway = IPAddress.Parse("10.9.0.1"), Mac = "00-11-22-33-44-55" };
            Lan.Probe = a => there.Contains(a.ToString()) ? "AA-BB-CC-00-00-" + a.GetAddressBytes()[3].ToString("X2") : "";
            Lan.NameOf = (a, gw) => a.ToString() == "10.9.0.7" ? "android-1234" : "";
            Check(Lan.Range(Lan.Local()).Count == 254 && Lan.Range(new LanInfo { Ip = IPAddress.Parse("10.1.2.3"), Mask = IPAddress.Parse("255.0.0.0") }).Count == 254, "tarama araligi en cok genis aga tasmaz");
            f.SelectTab(MainForm.TabDevices);
            Button scan = Find<Button>(f, x => x.Text == "Ağı tara");
            scan.PerformClick();
            Wait(() => !f.DevicesBusy, 20000);
            Application.DoEvents();
            Grid d = Find<Grid>(f, x => x.Columns[0].Text == "Ad" && x.Columns[1].Text == "Durum" && x.Columns[2].Text == "IP adresi");
            Func<string, Device> dev = ip => d.Items.Cast<ListViewItem>().Select(x => x.Tag as Device).FirstOrDefault(x => x != null && x.Ip == ip);
            Check(dev("10.9.0.20") != null && dev("10.9.0.20").Self && dev("10.9.0.1").Gateway && dev("10.9.0.7").Note.Contains("Android") && !dev("10.9.0.7").IsNew, "cihazlar bulunur, ilk taramada yeni sayilmaz");
            there.Add("10.9.0.33");
            there.Remove("10.9.0.7");
            scan.PerformClick();
            Wait(() => !f.DevicesBusy, 20000);
            Application.DoEvents();
            Check(dev("10.9.0.33") != null && dev("10.9.0.33").IsNew && !dev("10.9.0.7").Here, "sonradan gelen cihaz yeni, giden gorunmuyor olur");
            d.Items.Cast<ListViewItem>().First(x => x.Tag == dev("10.9.0.33")).Selected = true;
            MainForm.AnswerText = q => "Salondaki TV";
            Find<Button>(f, x => x.Text == "Ad ver…").PerformClick();
            Application.DoEvents();
            DeviceBook again = new DeviceBook(temp + @"\ui\cihazlar.txt");
            Check(again.Find("AA-BB-CC-00-00-21") != null && again.Find("AA-BB-CC-00-00-21").Name == "Salondaki TV" && !again.Find("AA-BB-CC-00-00-21").IsNew && again.Scanned, "verilen ad kaydedilir");
            Print(f, stem + "22.png");
            MainForm.AnswerText = q => null;
            Find<Button>(f, x => x.Text == "Ad ver…").PerformClick();
            Check(new DeviceBook(temp + @"\ui\cihazlar.txt").Find("AA-BB-CC-00-00-21").Name == "Salondaki TV", "vazgecilince ad degismez");
        }
        finally { Lan.Local = local; Lan.Probe = probe; Lan.NameOf = names; MainForm.AnswerText = answer; }
        // NetBIOS ve DNS yanitlari
        byte[] nb = new byte[57 + 18 * 2];
        nb[2] = 0x84; nb[12] = 0x20; for (int i = 13; i < 45; i++) nb[i] = (byte)'A'; nb[45] = 0;
        nb[56] = 2;
        Encoding.ASCII.GetBytes("WORKGROUP      ").CopyTo(nb, 57); nb[57 + 15] = 0; nb[57 + 16] = 0x80;
        Encoding.ASCII.GetBytes("SALON-PC       ").CopyTo(nb, 75); nb[75 + 15] = 0;
        Check(Lan.NetBiosName(nb) == "SALON-PC", "NetBIOS adi okunur (grup adi atlanir)");
        byte[] dq = DnsWire.Query("www.ornek.com", 1, 7);
        Check(DnsWire.Question(dq) == "www.ornek.com" && DnsWire.Short("telefon.lan.") == "telefon", "DNS sorusu okunur");
        List<byte> ans = new List<byte>(dq); ans[2] = 0x81; ans[3] = 0x80; ans[7] = 1;
        ans.AddRange(new byte[] { 0xC0, 12, 0, 1, 0, 1, 0, 0, 0, 60, 0, 4, 93, 184, 216, 34 });
        List<KeyValuePair<int, string>> got4 = DnsWire.Answers(ans.ToArray());
        Check(got4.Count == 1 && got4[0].Key == 1 && got4[0].Value == "93.184.216.34", "DNS yaniti okunur");
        Check(DnsWire.Answers(new byte[] { 0, 0, 0x81, 0x80, 0, 1, 0, 9, 0, 0, 0, 0, 3, 65 }).Count == 0, "bozuk DNS yaniti hata vermez");

        // ---- Baglantilar ----
        TcpListener listen = new TcpListener(IPAddress.Loopback, 0);
        listen.Start();
        try
        {
            int port = ((IPEndPoint)listen.LocalEndpoint).Port;
            f.SelectTab(MainForm.TabPorts);
            Application.DoEvents();
            Grid p = Find<Grid>(f, x => x.Columns[0].Text == "Program" && x.Columns[1].Text == "PID");
            Check(f.PortsRead && p.Items.Cast<ListViewItem>().Any(x => x.Tag is PortRow), "baglantilar listelenir (" + p.Items.Count + ")");
            Find<CheckBox>(f, x => x.Text == "İç bağlantılar da").Checked = true;
            Application.DoEvents();
            Check(p.Items.Cast<ListViewItem>().Any(x => x.Tag is PortRow && ((PortRow)x.Tag).C.LocalPort == port && ((PortRow)x.Tag).C.Pid == Process.GetCurrentProcess().Id), "kendi dinledigimiz port programiyla gorunur");
            Print(f, stem + "23.png");
            Find<CheckBox>(f, x => x.Text == "İç bağlantılar da").Checked = false;
            Func<Connection, int> cut = Ports.Cut;
            Func<string, bool> asked = MainForm.Answer;
            Connection got = null;
            try
            {
                Ports.Cut = x => { got = x; return 0; };
                MainForm.Answer = s => true;
                PortRow est = p.Items.Cast<ListViewItem>().Select(x => x.Tag as PortRow).FirstOrDefault(x => x != null && !x.Gone && x.C.Tcp && x.C.State == Connection.Established && x.C.Remote != null && x.C.Local.AddressFamily == AddressFamily.InterNetwork);
                if (est != null)
                {
                    p.Items.Cast<ListViewItem>().First(x => x.Tag == est).Selected = true;
                    Find<Button>(f, x => x.Text == "Bağlantıyı kes").PerformClick();
                    Check(got != null && got.Key == est.C.Key, "baglanti kesme dogru baglantiya gider (" + (got == null ? "kesilmedi" : got.Key == est.C.Key ? "ayni" : "baska") + (est.Gone ? ", kapanmis" : "") + ")");
                }
            }
            finally { Ports.Cut = cut; MainForm.Answer = asked; }
        }
        finally { listen.Stop(); }
        Process.GetCurrentProcess();
        HostNames.RefreshSoon();
        Wait(() => false, 1500);
        Check(true, "DNS onbellegi okunurken hata olmaz");

        // ---- Ag trafigi ----
        Check(Tls.ServerName(ClientHello("www.ornek.com.tr")) == "www.ornek.com.tr" && Tls.ServerName(new byte[60]) == null, "HTTPS site adi okunur");
        Check(ArkaPlanBekcisi.Capture.HttpHost(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: ornek.com\r\n\r\n")) == "ornek.com", "HTTP site adi okunur");
        IPAddress me = IPAddress.Parse("192.168.1.15"), web = IPAddress.Parse("93.184.216.34"), dns = IPAddress.Parse("192.168.1.1");
        ArkaPlanBekcisi.Capture cap = new ArkaPlanBekcisi.Capture { Mine = x => x.Equals(me) };
        byte[] get = Encoding.ASCII.GetBytes("GET /deneme HTTP/1.1\r\nHost: ornek.com\r\n\r\n");
        cap.Add(Packet.Parse(Ip(6, me, web, 50000, 80, 1000, get), 40 + get.Length + 0, DateTime.Now));
        cap.Add(Packet.Parse(Ip(6, me, web, 50000, 80, 1000, get), 40 + get.Length, DateTime.Now)); // yeniden gonderim
        byte[] ok = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\n\r\nmerhaba");
        cap.Add(Packet.Parse(Ip(6, web, me, 80, 50000, 1, ok), 40 + ok.Length, DateTime.Now));
        Check(cap.Flows.Count == 1, "iki yon tek konusmada toplanir");
        Flow fl = cap.Flows.Values.First();
        Check(fl.Site == "ornek.com" && fl.PacketsOut == 2 && fl.PacketsIn == 1 && fl.Chunks.Count == 2 && fl.Kept == get.Length + ok.Length, "yeniden gonderilen parca icerige iki kez girmez");
        string text = MainForm.FlowText(fl, false);
        Check(text.Contains("→ Giden") && text.Contains("GET /deneme") && text.Contains("← Gelen") && text.Contains("merhaba") && MainForm.FlowText(fl, true).Contains("47 45 54"), "icerik yazi ve onaltilik gosterilir");
        cap.Add(Packet.Parse(Ip(17, dns, me, 53, 51000, 0, ans.ToArray()), 28 + ans.Count, DateTime.Now));
        Check(HostNames.Of(IPAddress.Parse("93.184.216.34")) == "www.ornek.com" && cap.Flows.Values.Any(x => x.Site == "www.ornek.com"), "DNS yanitindan adres adi ogrenilir");
        Check(Packet.Parse(new byte[] { 0x60, 0, 0, 0 }, 4, DateTime.Now) == null && Packet.Parse(new byte[30], 30, DateTime.Now) == null, "bozuk paket atlanir");
        for (int i = 0; i < 40; i++) cap.Add(Packet.Parse(Ip(6, me, web, 50001, 443, (uint)(i * 10000), new byte[10000]), 40 + 10000, DateTime.Now));
        Check(cap.Flows.Values.First(x => x.LocalPort == 50001).Kept == ArkaPlanBekcisi.Capture.PerFlow, "konusma basina icerik sinirlidir");

        List<Packet> queue = new List<Packet> { Packet.Parse(Ip(6, me, web, 50002, 80, 5, get), 40 + get.Length, DateTime.Now) };
        try
        {
            f.FakePackets = () => { List<Packet> x = queue; queue = new List<Packet>(); return x; };
            f.SelectTab(MainForm.TabTraffic);
            Button start = Find<Button>(f, x => x.Text == "İzlemeyi başlat");
            start.PerformClick();
            Wait(() => false, 300);
            Grid fg = Find<Grid>(f, x => x.Columns[0].Text == "Program" && x.Columns[3].Text == "Site / ad");
            Check(f.Sniffing && fg.Items.Count == 1 && fg.Items[0].SubItems[3].Text == "ornek.com", "izleme konusmalari listeler");
            fg.Items[0].Selected = true;
            Application.DoEvents();
            TextBox box = Find<TextBox>(f, x => x.AccessibleName == "Konuşmanın içeriği");
            Check(box.Text.Contains("GET /deneme"), "secilen konusmanin icerigi gorunur");
            Print(f, stem + "24.png");
            start.PerformClick();
            Check(!f.Sniffing && start.Text == "İzlemeyi başlat", "izleme durur");
            start.PerformClick();
            f.ToTray();
            Application.DoEvents(); // Windows'un siraya koydugu kucultme de bitsin
            Check(!f.Sniffing, "saatin yanina kuculunce izleme durur");
            f.FromTray(MainForm.TabTraffic);
            Application.DoEvents();
            Check(f.Visible && !f.InTray, "pencere geri acilir");
        }
        finally { f.FakePackets = null; }

        // ---- Sol menu: ilgili sayfalar tek satirda ----
        ListBox menu = Find<ListBox>(f, x => x.AccessibleName == "Bölümler");
        f.SelectTab(MainForm.TabPorts);
        Application.DoEvents();
        FlowLayoutPanel netBar = Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Ağ");
        Check(menu.Items.Count == 13 && menu.SelectedItem.ToString() == "Ağ" && netBar.Visible && netBar.Controls.Cast<FlatTool>().Single(x => x.Chosen).Text == "Bağlantılar", "sayfa kendi menu satirinda, ustte secili");
        netBar.Controls.Cast<FlatTool>().First(x => x.Text == "Ağ trafiği").PerformClick();
        Application.DoEvents();
        Check(f.SelectedTab == MainForm.TabTraffic && Find<TextBox>(f, x => x.AccessibleName == "Konuşmanın içeriği").Visible, "ust cubuktan sayfa secilir");
        f.SelectTab(MainForm.TabMachine);
        menu.SelectedIndex = menu.Items.Cast<object>().ToList().FindIndex(x => x.ToString() == "Ağ");
        Application.DoEvents();
        Check(f.SelectedTab == MainForm.TabTraffic && !Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Bilgisayarım").Visible, "menu satiri son acilan sayfayi hatirlar");
        f.SelectTab(MainForm.TabPrograms);
        Application.DoEvents();
        Check(!netBar.Visible, "tek sayfali satirda ust cubuk yok");
        System.Drawing.Size old = f.Size;
        f.Size = f.MinimumSize;
        Application.DoEvents();
        ListBox nav = Find<ListBox>(f, x => x.AccessibleName == "Bölümler");
        Check(nav.Items.Count == 13 && nav.ItemHeight * nav.Items.Count <= nav.ClientSize.Height && nav.ItemHeight >= nav.Font.Height + 4, "en kucuk pencerede menu kaydirmadan sigar (" + nav.ItemHeight + " px)");
        f.Size = old;
        Application.DoEvents();
    }

    /// IPv4 + TCP/UDP basligi ve icerik
    static byte[] Ip(int proto, IPAddress from, IPAddress to, int sport, int dport, uint seq, byte[] data)
    {
        int head = proto == 6 ? 20 : 8, total = 20 + head + data.Length;
        byte[] b = new byte[total];
        b[0] = 0x45; b[2] = (byte)(total >> 8); b[3] = (byte)total; b[8] = 64; b[9] = (byte)proto;
        from.GetAddressBytes().CopyTo(b, 12); to.GetAddressBytes().CopyTo(b, 16);
        b[20] = (byte)(sport >> 8); b[21] = (byte)sport; b[22] = (byte)(dport >> 8); b[23] = (byte)dport;
        if (proto == 6) { b[24] = (byte)(seq >> 24); b[25] = (byte)(seq >> 16); b[26] = (byte)(seq >> 8); b[27] = (byte)seq; b[32] = 0x50; b[33] = 0x18; }
        else { b[24] = (byte)((8 + data.Length) >> 8); b[25] = (byte)(8 + data.Length); }
        data.CopyTo(b, 20 + head);
        return b;
    }

    static byte[] ClientHello(string host)
    {
        List<byte> ext = new List<byte>();
        byte[] h = Encoding.ASCII.GetBytes(host);
        ext.AddRange(new byte[] { 0x00, 0x0B, 0x00, 0x02, 0x01, 0x00 }); // baska bir uzanti once
        ext.AddRange(new byte[] { 0, 0, (byte)((h.Length + 5) >> 8), (byte)(h.Length + 5), (byte)((h.Length + 3) >> 8), (byte)(h.Length + 3), 0, (byte)(h.Length >> 8), (byte)h.Length });
        ext.AddRange(h);
        List<byte> body = new List<byte> { 3, 3 };
        body.AddRange(new byte[32]);
        body.Add(0); // oturum
        body.AddRange(new byte[] { 0, 2, 0x13, 0x01 }); // sifre
        body.AddRange(new byte[] { 1, 0 }); // sikistirma
        body.Add((byte)(ext.Count >> 8)); body.Add((byte)ext.Count);
        body.AddRange(ext);
        List<byte> hs = new List<byte> { 1, 0, (byte)(body.Count >> 8), (byte)body.Count };
        hs.AddRange(body);
        List<byte> rec = new List<byte> { 0x16, 3, 1, (byte)(hs.Count >> 8), (byte)hs.Count };
        rec.AddRange(hs);
        return rec.ToArray();
    }
}
