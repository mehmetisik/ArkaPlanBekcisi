// 2.20: Uzak izleme. Yayinci (RemoteServer) ve izleyici (Arka Plan Bekcisi) ayni bilgisayarda, 127.0.0.1 uzerinden gercekten konusur.
// Gercek olcum yapilmaz: yayinciya elle olcum verilir. Gercek yayincinin portlari kullanilmaz (Test.cs Main).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static RemoteSample Sample(bool disk, bool restart, params RemoteDisk[] rows)
    {
        return new RemoteSample
        {
            Tur = "olcum", Islemci = 37, BellekKullanilan = 6L << 30, BellekToplam = 16L << 30, KendiIslemci = 0.3, KendiBellek = 22L << 20,
            Programlar = new List<RemoteProgram> { new RemoteProgram { Ad = "Oyun", Kopya = 1, Islemci = 55.5, Ortalama = 50, Ekran = 42.5, Bellek = 4L << 30, Disk = 2 << 20 }, new RemoteProgram { Ad = "Steam", Kopya = 9, Islemci = 1.2, Ortalama = 1, Bellek = 300 << 20 } },
            AgAcik = true, AgIndirme = 3 << 20, AgYukleme = 100 << 10,
            Ag = new List<RemoteNet> { new RemoteNet { Ad = "Steam", Indirme = 3 << 20, Yukleme = 10 << 10, Indirilen = 500 << 20, Yuklenen = 5 << 20, Baglanti = 4 } },
            DiskAcik = disk, DiskYeniden = restart, Disk = rows.ToList(),
            Toplam = true, Ekran = 45, EkranBellek = 3L << 30, AgAlinan = 2 << 20, AgGonderilen = 50 << 10, DiskOkuma = 1 << 20, DiskYazma = 1 << 20
        };
    }

    static RemoteDisk RD(string program, string path, long written)
    {
        DateTime t = DateTime.Now;
        return new RemoteDisk { Anahtar = program + "|" + path, Program = program, Yol = path, YeniAd = "", Pid = 10, Yazma = 1, Yazilan = written, Ilk = t.Ticks, Son = t.Ticks };
    }

    static void Watching(MainForm f, string stem)
    {
        // ---- Bilgisayarin toplami (yayinci kullanir): Windows sayaclari gercekten okunur ----
        using (MachineTotals mt = new MachineTotals())
        {
            System.Threading.Thread.Sleep(1100);
            mt.Sample();
            Check(mt.DiskRead >= 0 && mt.DiskWrite >= 0 && mt.NetIn >= 0 && mt.NetOut >= 0 && mt.Gpu >= -1 && mt.Gpu <= 100, "toplam olcum okunur (gpu " + mt.Gpu + ", disk " + mt.DiskWrite + ")");
        }
        // ---- Yalnizca yerel ag ----
        Check(Uplink.Local(IPAddress.Parse("192.168.1.5")) && Uplink.Local(IPAddress.Parse("10.0.0.2")) && Uplink.Local(IPAddress.Parse("172.20.0.1")) && Uplink.Local(IPAddress.Loopback) &&
            !Uplink.Local(IPAddress.Parse("8.8.8.8")) && !Uplink.Local(IPAddress.Parse("172.40.0.1")), "yalnizca yerel ag adresleri kabul edilir");
        string c1 = Uplink.NewCode();
        Check(c1.Length == 6 && c1.All(char.IsDigit) && Uplink.Pretty("123456") == "123 456" && Uplink.Digits("123 456") == "123456", "eslesme kodu 6 rakam");

        RemoteServer server = new RemoteServer { Code = "123456", Hello = new RemoteHello { Tur = "merhaba", Ad = "DENEME-PC", Surum = AboutForm.Surum, Yonetici = true, Windir = @"C:\Windows\" } };
        RemoteWish wished = null;
        int connected = 0, gone = 0;
        server.Wished += w => wished = w;
        server.Connected += (ip, n) => connected++;
        server.Disconnected += () => gone++;
        Func<string, string> answerText = MainForm.AnswerText;
        try
        {
            Check(server.Start() == null, "yayinci dinlemeye baslar");
            // ---- Yanlis kod ----
            RemoteLink bad = new RemoteLink();
            Check(bad.Connect(IPAddress.Loopback, "000000", 4000) == "kod" && !server.Busy, "yanlis kodla baglanilmaz");
            bad.Dispose();

            // ---- Bulma ve baglanma (arayuzden) ----
            f.SelectTab(MainForm.TabWatch);
            Application.DoEvents();
            Wait(() => !f.WatchBusy, 5000);
            Grid pcs = Find<Grid>(f, x => x.Columns.Count == 8 && x.Columns[0].Text == "Bilgisayar");
            Check(pcs.Items.Cast<ListViewItem>().Any(x => x.SubItems[0].Text == "DENEME-PC"), "sayfa acilinca agda aranir, yayinci bulunur");
            pcs.Items.Cast<ListViewItem>().First(x => x.SubItems[0].Text == "DENEME-PC").Selected = true;
            Application.DoEvents();
            string asked = null;
            MainForm.AnswerText = q => { asked = q; return "123 456"; };
            Find<Button>(f, x => x.Visible && x.Text == "Bağlan").PerformClick();
            Wait(() => f.Link != null && server.Busy, 8000);
            Check(asked != null && asked.Contains("DENEME-PC") && f.Link != null && f.Link.Open && connected == 1, "kod bir kez sorulur, baglanir");
            string saved = File.ReadAllText(MainForm.WatchFile);
            Check(saved.StartsWith("DENEME-PC\t127.0.0.1\t") && !saved.Contains("123456"), "kod kaydedilir ama acik yazilmaz");
            Check(Find<Button>(f, x => x.Visible && x.Text == "Bağlantıyı kes") != null, "dugme baglantiyi kes olur");

            Check(JobOn(f, "Uzak bilgisayar: DENEME-PC") != null, "uzak baglanti ustte gorunur");

            // ---- Ikinci izleyici ----
            RemoteLink other = new RemoteLink();
            string busy = other.Connect(IPAddress.Loopback, "123456", 4000);
            Check(busy != null && busy.Contains("başka bir izleyici"), "ayni anda tek izleyici (" + busy + ")");
            other.Dispose();

            // ---- Olcum gelir ----
            Check(server.Send(Sample(false, false)), "yayinci olcum gonderir");
            Grid progs = Find<Grid>(f, x => x.Columns.Count == 7 && x.Columns[0].Text == "Program" && x.Columns[6].Text == "Kopya");
            Wait(() => progs.Items.Count == 2, 5000);
            Check(progs.Items.Count == 2 && progs.Items[0].SubItems[0].Text == "Oyun" && Find<Label>(f, x => x.Visible && x.Text.Contains("● Bağlı: DENEME-PC") && x.Text.Contains("İşlemci %37")) != null, "uzak programlar ve ozet gorunur");
            Wait(() => pcs.Items.Count > 0 && pcs.Items[0].SubItems[2].Text != "", 3000);
            ListViewItem pc = pcs.Items.Cast<ListViewItem>().First(x => x.SubItems[0].Text == "DENEME-PC");
            Check(pc.SubItems[2].Text == "%37" && pc.SubItems[4].Text == "%45" && pc.SubItems[5].Text == MainForm.Amount(2 << 20) + "/sn" && pc.SubItems[7].Text == MainForm.Amount(2 << 20) + "/sn", "bagli bilgisayarin toplamlari sutunlarda (" + pc.SubItems[2].Text + " " + pc.SubItems[4].Text + " " + pc.SubItems[5].Text + ")");
            Meter rm = Find<Meter>(f, x => x.Remote && x.Visible && x.Text.StartsWith("DENEME-PC"));
            Check(rm != null && rm.Text.Contains("İşlemci %37") && Find<Meter>(f, x => x.Remote && x.Visible && x.Text.Contains("GPU %45")) != null, "ust seritte uzak bilgisayarin islemci ve bellegi gorunur");
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Ekran kartı %45 (kendi belleği 3,0 GB)")) != null || Find<Label>(f, x => x.Visible && x.Text.Contains("Ekran kartı %45 (kendi belleği 3.0 GB)")) != null, "ozette ekran karti, ag ve disk toplami");
            // Ayirici suruklenir: alt liste buyur, pencere boyu degisince oran kalir
            SplitContainer split = (SplitContainer)progs.Parent.Parent;
            int before = progs.Height;
            split.SplitterDistance = Math.Max(60, split.SplitterDistance - 60);
            Application.DoEvents();
            Check(progs.Height > before, "ayirici yukari cekilince program listesi buyur (" + before + " > " + progs.Height + ")");
            Print(f, stem + "51.png");
            f.SelectTab(MainForm.TabWatchNet);
            Application.DoEvents();
            Grid nets = Find<Grid>(f, x => x.Columns.Count == 6 && x.Columns[0].Text == "Program" && x.Columns[5].Text == "Bağlantı");
            Check(nets.Items.Count == 1 && nets.Items[0].SubItems[0].Text == "Steam" && Find<Label>(f, x => x.Visible && x.Text.Contains("DENEME-PC toplam: ↓")) != null, "uzak ag akisi gorunur");

            RemoteState(f, server, () => wished, progs, stem);

            // ---- Uzak disk: istek gider, satirlar birikir ----
            f.SelectTab(MainForm.TabWatchDisk);
            Application.DoEvents();
            Find<Button>(f, x => x.Visible && x.Text == "İzlemeyi başlat").PerformClick();
            Wait(() => wished != null && wished.Disk, 5000);
            Check(wished != null && wished.Disk && wished.Ad == Environment.MachineName, "disk istegi yayinciya gider (komut degil, yalnizca neyin gonderilecegi)");
            server.Send(Sample(true, true, RD("Oyun", @"D:\Oyunlar\kayit.sav", 2 << 20), RD("Windows çekirdeği", @"C:\Windows\System32\config\SYSTEM", 4096)));
            Grid dg = Find<Grid>(f, x => x.Visible && x.Columns.Count == 9 && x.Columns[1].Text == "Dosya");
            Wait(() => dg.Items.Count == 1, 5000);
            RemoteSample next = Sample(true, false, RD("Steam", @"C:\Steam\log.txt", 100));
            Wait(() => server.Send(next), 3000); // onceki gonderim surerken yenisi atlanir; kabul edilene kadar dene
            Wait(() => dg.Items.Count == 2, 5000);
            Check(dg.Items.Count == 2 && dg.Items.Cast<ListViewItem>().Any(x => x.SubItems[1].Text == "kayit.sav") && dg.Items.Cast<ListViewItem>().Any(x => x.SubItems[1].Text == "log.txt"), "uzak disk satirlari birikir, Windows'un isi gizli (" + dg.Items.Count + ")");
            dg.Items.Cast<ListViewItem>().First(x => x.SubItems[1].Text == "kayit.sav").Selected = true;
            Application.DoEvents();
            ContextMenuStrip m = new ContextMenuStrip();
            f.FillMenu(dg, m);
            Check(m.Items.OfType<ToolStripMenuItem>().Any(x => x.Text.StartsWith("Yalnızca \"Oyun\"")) && !m.Items.OfType<ToolStripMenuItem>().Any(x => x.Text == "Dosyanın yerini aç"), "uzak diskte suzgec var, o bilgisayarda dosya acilmaz");
            Print(f, stem + "52.png");
            Find<Button>(f, x => x.Visible && x.Text == "İzlemeyi durdur").PerformClick();
            Wait(() => wished != null && !wished.Disk, 5000);
            Check(wished != null && !wished.Disk, "disk izleme durdurulur");

            // ---- Kopma ----
            server.Dispose();
            Wait(() => f.Link == null, 8000);
            f.SelectTab(MainForm.TabWatch);
            Application.DoEvents();
            Check(Find<Meter>(f, x => x.Remote && x.Visible) == null, "baglanti kopunca ust seritteki uzak satir kalkar");
            Check(f.Link == null && Find<Label>(f, x => x.Visible && x.Text.StartsWith("Bağlantı koptu")) != null && Find<Button>(f, x => x.Visible && x.Text == "Bağlan") != null, "yayinci kapaninca baglanti kesilir, yazilir");

            // ---- Kod tahmini yavaslatilir ----
            RemoteServer s2 = new RemoteServer { Code = "654321", Hello = server.Hello };
            try
            {
                s2.Start();
                for (int i = 0; i < 5; i++) { RemoteLink l = new RemoteLink(); l.Connect(IPAddress.Loopback, "11111" + i, 4000); l.Dispose(); }
                RemoteLink right = new RemoteLink();
                string locked = right.Connect(IPAddress.Loopback, "654321", 4000);
                right.Dispose();
                Check(locked != null && locked.Contains("bir dakika"), "5 yanlis koddan sonra bir dakika beklenir (" + locked + ")");
            }
            finally { s2.Dispose(); }
        }
        finally
        {
            MainForm.AnswerText = answerText;
            server.Dispose();
        }
    }
}
