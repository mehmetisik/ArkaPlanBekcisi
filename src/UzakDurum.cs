// Uzak bilgisayar > "Uzak durum" (2.24): bagli uzak bilgisayarin aygitlari ve sarjlari, disk dolulugu/sagligi, ping ve paket kaybi. Yalnizca gosterir.
// Olcen taraf: Donanim.cs (Bekci Yayinci icinde).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public partial class MainForm
    {
        readonly Grid watchState2 = new Grid(1, false, "Ad", 260, "Tür", 150, "Durum", 210, "Ayrıntı", 420);
        Button wPing;
        bool wantPing;      // pencere acik kaldikca hatirlanir: yeniden baglaninca da gecerli

        void AddWatchState()
        {
            watchState2.Sections = new[] { new Section("Bağlantı: ping ve paket kaybı (son iki dakika)", Tone.Idle), new Section("Takılı aygıtlar ve şarjları", Tone.Good), new Section("Diskler", Tone.Idle), new Section("Eşleşmiş ama şu an bağlı olmayanlar", Tone.Idle) };
            watchState2.Empty = "Bağlanınca o bilgisayarın aygıtları, şarjları, diskleri ve ping'i burada görünür.";
            wPing = Tool("İnternet ping'ini başlat", TogglePing);
            AddTab(TabWatchState, "Uzak durum", watchState2, wPing);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabWatchState) ShowWatchState(); };
        }

        void TogglePing()
        {
            if (link == null) { Say("Önce \"Uzak bilgisayar\" sayfasından izlenecek bilgisayara bağlan."); return; }
            wantPing = !wantPing;
            link.Wish(link.WantDisk, wantPing);
            ShowWatchState();
        }

        // ---- Yazilar ve renkler (testler dogrudan dener) ----
        public static Badge PingBadge(RemotePing p)
        {
            if (p.Sayi == 0) return new Badge("Ölçülüyor…", Tone.Idle);
            if (p.HicYanit) return new Badge(p.Sayi < 5 ? "Ölçülüyor…" : "Yanıt vermiyor", p.Sayi < 5 ? Tone.Idle : Tone.Warn);
            double loss = 100.0 * p.Kayip / p.Sayi;
            bool home = p.Ad == "Modem";
            // Az olcumde tek kayip buyuk yuzde cikar: once on olcum
            Tone t = p.Sayi >= 10 && loss >= 5 || p.Ortalama >= (home ? 50 : 150) ? Tone.Bad : p.Sayi >= 10 && loss >= 1 || p.Ortalama >= (home ? 15 : 80) ? Tone.Warn : Tone.Good;
            return new Badge((p.Son < 0 ? "yanıt yok" : p.Son + " ms") + " · kayıp %" + loss.ToString("0.#"), t);
        }

        public static string PingDetail(RemotePing p)
        {
            if (p.HicYanit) return p.Sayi < 5 ? "" : p.Ad == "Modem" ? "Bazı modemler ping'e hiç yanıt vermez; internet çalışıyorsa sorun değildir." : "İnternet kesik olabilir ya da güvenlik duvarı ping'i engelliyordur.";
            return "Ortalama " + p.Ortalama.ToString("0.#") + " ms (en az " + p.EnAz + ", en çok " + p.EnCok + "), oynama " + p.Oynama.ToString("0.#") + " ms, " + p.Sayi + " ölçümde " + p.Kayip + " kayıp";
        }

        public static Badge DeviceBadge(RemoteDevice d)
        {
            if (!d.Bagli) return new Badge("Bağlı değil", Tone.Idle);
            if (d.Sarj >= 0) return new Badge("Şarj %" + d.Sarj + (d.Prizde == 1 ? " · prizde" : d.Prizde == 0 ? " · bataryada" : ""), d.Prizde == 1 ? Tone.Good : d.Sarj <= 10 ? Tone.Bad : d.Sarj <= 20 ? Tone.Warn : Tone.Good);
            if (d.Kaba >= 0) return new Badge("Şarj: " + new[] { "bitmek üzere", "az", "orta", "dolu" }[Math.Min(d.Kaba, 3)], d.Kaba == 0 ? Tone.Bad : d.Kaba == 1 ? Tone.Warn : Tone.Good);
            if (d.Kablolu) return new Badge("Kabloyla bağlı", Tone.Good);
            return new Badge(d.Bluetooth ? "Bağlı · şarjı bilinmiyor" : "Takılı", Tone.Idle);
        }

        static string DeviceDetail(RemoteDevice d)
        {
            if (!d.Bagli) return "Kapalı, uzakta ya da başka bir cihaza bağlı.";
            if (d.Kaba >= 0) return "Xbox uyumlu kollar yüzde değil, yalnızca dört basamak bildirir.";
            return d.Bluetooth ? "Bluetooth" + (d.Sarj < 0 ? "; bu aygıt şarjını Windows'a bildirmiyor." : "") : "";
        }

        public static Badge VolumeBadge(RemoteVolume v)
        {
            if (v.Toplam <= 0) return new Badge("Okunamadı", Tone.Idle);
            double full = 100.0 * (v.Toplam - v.Bos) / v.Toplam;
            return new Badge("%" + full.ToString("0") + " dolu", v.Cikarilabilir ? Tone.Idle : full >= 95 ? Tone.Bad : full >= 90 ? Tone.Warn : Tone.Good);
        }

        public static Badge HealthBadge(RemoteHealth h)
        {
            if (h.Saglik == 2) return new Badge("Sorunlu", Tone.Bad);
            if (h.Hata > 0) return new Badge("Veri hatası var", Tone.Bad);
            if (h.Yipranma >= 90) return new Badge("Ömrü bitmek üzere", Tone.Bad);
            if (h.Sicaklik >= 70) return new Badge("Çok sıcak", Tone.Bad);
            if (h.Saglik == 1) return new Badge("Uyarı var", Tone.Warn);
            if (h.Yipranma >= 70) return new Badge("Yıpranmış", Tone.Warn);
            if (h.Sicaklik >= 55) return new Badge("Isınıyor", Tone.Warn);
            return h.Saglik == 0 ? new Badge("Sağlıklı", Tone.Good) : new Badge("Bilinmiyor", Tone.Idle);
        }

        static string HealthDetail(RemoteHealth h, bool admin)
        {
            List<string> s = new List<string>();
            if (h.Boyut > 0) s.Add(Amount(h.Boyut));
            if (h.Harfler != "") s.Add(h.Harfler);
            if (h.Yipranma >= 0) s.Add("yıpranma %" + h.Yipranma);
            if (h.Sicaklik >= 0) s.Add(h.Sicaklik + " °C");
            if (h.Hata >= 0) s.Add("düzeltilemeyen hata " + h.Hata);
            if (h.Yipranma < 0 && h.Sicaklik < 0) s.Add(admin ? "yıpranma ve sıcaklık bildirmiyor" : "yıpranma ve sıcaklık için yayıncı yönetici olmalı");
            return string.Join(" · ", s.ToArray());
        }

        void ShowWatchState()
        {
            RemoteSample s = link == null ? null : watchLast;
            List<ListViewItem> rows = new List<ListViewItem>();
            if (s != null)
            {
                foreach (RemotePing p in s.Pingler ?? new List<RemotePing>())
                    rows.Add(Grid.In(0, Grid.Row("p|" + p.Ad, p, p.Ad, p.Adres, PingBadge(p), PingDetail(p))));
                foreach (RemoteDevice d in s.Aygitlar ?? new List<RemoteDevice>())
                    rows.Add(Grid.In(d.Bagli ? 1 : 3, Grid.Row("a|" + d.Kimlik, d, d.Ad, d.Tur, DeviceBadge(d), DeviceDetail(d))));
                foreach (RemoteVolume v in s.Birimler ?? new List<RemoteVolume>())
                    rows.Add(Grid.In(2, Grid.Row("b|" + v.Harf, v, v.Harf + (string.IsNullOrEmpty(v.Ad) ? "" : " (" + v.Ad + ")"), v.Cikarilabilir ? "Doluluk (USB)" : "Doluluk", VolumeBadge(v), "boş " + Amount(v.Bos) + " / " + Amount(v.Toplam))));
                int i = 0;
                foreach (RemoteHealth h in s.Saglik ?? new List<RemoteHealth>())
                    rows.Add(Grid.In(2, Grid.Row("s|" + i++, h, h.Ad, "Sağlık (" + h.Tur + ")", HealthBadge(h), HealthDetail(h, link.Hello != null && link.Hello.Yonetici))));
            }
            watchState2.Show(rows);
            wPing.Text = link != null && wantPing ? "İnternet ping'ini durdur" : "İnternet ping'ini başlat";
            Describe();
        }

        string WatchStateText()
        {
            if (link == null) return "Bağlı değil: önce \"Uzak bilgisayar\" sayfasından bağlan.";
            RemoteSample s = watchLast;
            if (s == null) return "İlk ölçüm bekleniyor…";
            object x = watchState2.Selected;
            RemotePing p = x as RemotePing;
            if (p != null)
                return p.Ad + " (" + p.Adres + "): " + PingDetail(p) + (p.Ad == "Modem"
                    ? "\nEvdeki kısım: burada gecikme ya da kayıp varsa sorun Wi-Fi'da, kabloda ya da modemdedir."
                    : "\nModem iyi, internet kötüyse sorun internet sağlayıcındadır. Oyun sunucusunun ping'i bundan farklıdır.");
            RemoteDevice d = x as RemoteDevice;
            if (d != null)
                return d.Ad + " – " + d.Tur + ": " + DeviceBadge(d).Text + ". " + DeviceDetail(d) +
                    (d.Bagli && !d.Bluetooth && d.Sarj < 0 && d.Kaba < 0 ? "\nKendi USB alıcısıyla çalışan kablosuz aygıtlar (Logitech, Razer gibi) şarjını çoğunlukla yalnızca kendi programına bildirir; burada \"Takılı\" görünür." : "");
            List<string> low = (s.Aygitlar ?? new List<RemoteDevice>()).Where(a => a.Bagli && a.Prizde != 1 && (a.Sarj >= 0 && a.Sarj <= 20 || a.Kaba == 0 || a.Kaba == 1)).Select(a => a.Ad).ToList();
            return link.Name + ": " + (s.Aygitlar == null ? "aygıtlar okunuyor…" : low.Count > 0 ? "Şarjı azalanlar: " + string.Join(", ", low.ToArray()) + "." : "Şarjı azalan aygıt görünmüyor (bildirenler arasında).") +
                "\nAygıtlar takılıp çıkarılınca hemen, şarj dakikada bir yenilenir. Modeme ping kendiliğinden ölçülür; internete (1.1.1.1) yalnızca düğmeye basınca, o bilgisayardan saniyede bir ping gider.";
        }
    }
}
