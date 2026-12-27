// 2.24: Uzak durum (aygitlar ve sarj, diskler, ping) ve program basina ekran karti. Test35 icinden, yayinci bagliyken cagrilir.
// Internete ping gonderilmez; gercek okumalar yalnizca okur.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static Devices.Node Nd(string id, string cls, string name, Guid c, int battery, bool? on)
    {
        return new Devices.Node { Id = id, Class = cls, Name = name, Container = c, Battery = battery, Connected = on };
    }

    static void RemoteState(MainForm f, RemoteServer server, Func<RemoteWish> wished, Grid progs, string stem)
    {
        // ---- Program basina ekran karti ----
        Check(progs.Columns[3].Text == "Ekran kartı" && progs.Items[0].SubItems[3].Text == (42.5).ToString("0.0") + " %" && progs.Items[1].SubItems[3].Text == "", "program basina ekran karti sutunu");
        Check(MachineTotals.PidOf("pid_1234_luid_0x0_0x1_phys_0_eng_0_engtype_3D") == 1234 && MachineTotals.PidOf("_Total") == -1, "sayac adindan surec numarasi");

        // ---- Uzak programlarda suzgec (2.29) ----
        f.SelectTab(MainForm.TabWatch);
        Application.DoEvents();
        PickRow(progs, x => x.Text == "Oyun");
        SiftItem(f, progs, "Yalnızca \"Oyun\"").PerformClick();
        Application.DoEvents();
        Check(progs.Items.Count == 1 && progs.Items[0].Text == "Oyun", "uzak programlarda suzgec calisir");
        SiftItem(f, progs, "Bütün programları göster").PerformClick();
        Application.DoEvents();
        Check(progs.Items.Count == 2, "uzak suzgec kalkar");

        // ---- Aygitlari toplama ----
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), h = Guid.NewGuid();
        Devices.Node hub = Nd(@"USB\VID_1&PID_1\1", "USB", "Hub", h, -1, true);
        hub.Service = "USBHUB3";
        List<RemoteDevice> got = Devices.Group(new List<Devices.Node>
        {
            Nd(@"BTHLE\DEV_AA\1", "Bluetooth", "Fare X", a, 80, true), Nd(@"HID\1", "Mouse", "HID fare", a, -1, true),
            Nd(@"BTHENUM\DEV_BB\1", "Bluetooth", "Kulaklık Y", b, -1, false), Nd(@"BTHENUM\{0000111E}\1", "System", "Hands-Free", b, 40, false),
            Nd(@"USB\VID_2&PID_2\1", "USB", "USB Composite Device", c, -1, true), Nd(@"HID\2", "Keyboard", "HID klavye", c, -1, true), hub
        });
        RemoteDevice mouse = got.FirstOrDefault(d => d.Ad == "Fare X"), head = got.FirstOrDefault(d => d.Ad == "Kulaklık Y");
        Check(got.Count == 3 && mouse != null && mouse.Sarj == 80 && mouse.Tur == "Fare" && mouse.Bagli, "aygitin parcalari tek satir, sarji okunur, hub gizli");
        Check(head != null && !head.Bagli && head.Sarj == -1, "bagli olmayan aygitin eski sarji gosterilmez");
        List<RemoteDevice> on = Devices.Group(new List<Devices.Node>
        {
            Nd(@"BTHENUM\DEV_BB\1", "Bluetooth", "Kulaklık Y", b, -1, true), Nd(@"BTHENUM\{0000111E}\1", "System", "Hands-Free", b, 40, false), Nd(@"BTHENUM\{0000110B}\1", "MEDIA", "Kulaklık Y", b, -1, false),
            Nd(@"BTHENUM\DEV_CC\1", "Bluetooth", "Çift yollu", a, -1, true), Nd(@"BTHLE\DEV_CC\1", "Bluetooth", "Çift yollu", a, 70, false)
        });
        Check(on.Count == 2 && on[0].Ad == "Kulaklık Y" && on[0].Bagli && on[0].Sarj == 40 && on[0].Tur == "Ses aygıtı", "bagli kulakligin sarji eller serbest parcasindan okunur");
        Check(on[1].Bagli && on[1].Sarj == -1, "aygitin bagli olmayan yolundaki eski sarj gosterilmez");
        List<RemoteDevice> pad = new List<RemoteDevice> { new RemoteDevice { Ad = "Kol", Tur = "Oyun kolu" } };
        Devices.Merge(pad, new List<RemoteDevice> { new RemoteDevice { Ad = "Oyun kolu 1", Tur = "Oyun kolu", Kaba = 1 } });
        Check(pad.Count == 1 && pad[0].Kaba == 1 && MainForm.DeviceBadge(pad[0]).Text == "Şarj: az", "tek kol iki kez yazilmaz");
        byte[] edid = new byte[128];
        edid[57] = 0xFC;
        Encoding.ASCII.GetBytes("DENEME 27\n").CopyTo(edid, 59);
        Check(Devices.EdidName(edid) == "DENEME 27" && Devices.EdidName(new byte[128]) == null, "monitor adi EDID'den");

        // ---- Ping ----
        PingStats ps = new PingStats("Modem", "192.168.1.1");
        for (int i = 0; i < 9; i++) ps.Add(i % 2 == 0 ? 2 : 4);
        ps.Add(-1);
        RemotePing rp = ps.Report();
        Check(rp.Sayi == 10 && rp.Kayip == 1 && rp.Son == -1 && rp.EnAz == 2 && rp.EnCok == 4 && rp.Oynama == 2 && !rp.HicYanit && MainForm.PingBadge(rp).Tone == Tone.Bad, "ping ortalamasi, oynama ve kayip");
        for (int i = 0; i < 300; i++) ps.Add(3);
        Check(ps.Report().Sayi == PingStats.Keep && ps.Report().Kayip == 0, "yalnizca son iki dakika sayilir");
        PingStats mute = new PingStats("Modem", "x");
        for (int i = 0; i < 10; i++) mute.Add(-1);
        Check(MainForm.PingBadge(mute.Report()).Text == "Yanıt vermiyor", "ping'e kapali modem ariza sayilmaz");

        // ---- Bu bilgisayarda gercek okuma ----
        List<RemoteDevice> real = Devices.Read();
        Check(real.Count > 0 && real.All(d => d.Ad != "" && d.Sarj >= -1 && d.Sarj <= 100), "gercek aygitlar okunur (" + real.Count + ", sarj bildiren " + real.Count(d => d.Sarj >= 0) + ")");
        List<RemoteVolume> vols = Drives.Volumes();
        List<RemoteHealth> hs = Drives.Health();
        Check(vols.Any(v => v.Harf == "C:" && v.Toplam > v.Bos && v.Bos > 0) && hs.Count > 0 && hs.Any(x => x.Harfler.Contains("C:")), "gercek diskler okunur (" + vols.Count + " birim, " + hs.Count + " disk)");

        // ---- Sayfa ----
        RemoteSample s = Sample(false, false);
        s.Aygitlar = got;
        s.Aygitlar.Add(new RemoteDevice { Kimlik = "k", Ad = "Kulaklık Z", Tur = "Ses aygıtı", Bluetooth = true, Sarj = 9 });
        s.Birimler = new List<RemoteVolume> { new RemoteVolume { Harf = "C:", Ad = "Windows", Bos = 4L << 30, Toplam = 100L << 30 } };
        s.Saglik = new List<RemoteHealth> { new RemoteHealth { Ad = "Deneme SSD", Tur = "SSD NVMe", Harfler = "C:", Boyut = 500L << 30, Saglik = 0, Yipranma = 3, Sicaklik = 41, Hata = 0 }, new RemoteHealth { Ad = "Bilinmeyen", Tur = "Disk" } };
        s.Pingler = new List<RemotePing> { ps.Report() };
        f.SelectTab(MainForm.TabWatchState);
        Wait(() => server.Send(s), 3000);
        Grid g = Find<Grid>(f, x => x.Visible && x.Columns.Count == 4 && x.Columns[3].Text == "Ayrıntı");
        Func<string, string> state = n => { ListViewItem i = g.Items.Cast<ListViewItem>().FirstOrDefault(x => x.SubItems[0].Text == n); return i == null ? null : i.SubItems[2].Text; };
        Wait(() => state("Fare X") != null, 5000);
        Check(state("Fare X") == "Şarj %80" && state("Kulaklık Y") == "Bağlı değil" && state("C: (Windows)") == "%96 dolu" && state("Deneme SSD") == "Sağlıklı" && state("Bilinmeyen") == "Bilinmiyor" && state("Modem") == "3 ms · kayıp %0",
            "uzak durum sayfasi dolar (" + state("Fare X") + ", " + state("C: (Windows)") + ", " + state("Modem") + ")");
        Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Şarjı azalanlar: Kulaklık Z")) != null, "sarji azalan ozetlenir");
        Print(f, stem + "53.png");
        Check(wished() != null && !wished().Ping, "internet ping'i kendiliginden istenmez");
        Find<Button>(f, x => x.Visible && x.Text == "İnternet ping'ini başlat").PerformClick();
        Wait(() => wished() != null && wished().Ping, 5000);
        Check(wished().Ping && !wished().Disk, "internet ping istegi yayinciya gider");
        Find<Button>(f, x => x.Visible && x.Text == "İnternet ping'ini durdur").PerformClick();
        Wait(() => !wished().Ping, 5000);
        Check(!wished().Ping, "internet ping'i durdurulur");
    }
}
