// "Uzak izleme" sayfalari (2.20): yerel agdaki baska bir bilgisayarda (orn. oyun bilgisayari) acik Bekci Yayinci'nin gonderdiklerini gosterir.
// Yalnizca izleme: o bilgisayara komut gonderilmez (yalnizca "disk etkinligi / internete ping de olculsun mu" bilgisi gider). Baglanti/protokol: Uzak.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public partial class MainForm
    {
        readonly Grid watchPcs = new Grid(0, false, "Bilgisayar", 150, "Durum", 150, "İşlemci", -62, "Bellek", -100, "Ekran kartı", -88, "İndirme", -88, "Yükleme", -88, "Disk", -88);
        readonly Grid watchProgs = new Grid(1, true, "Program", 250, "İşlemci", -80, "Ortalama", -90, "Ekran kartı", -95, "Bellek", -95, "Disk", -100, "Kopya", -60);
        readonly Grid watchNet = new Grid(1, true, "Program", 260, "İndirme", -95, "Yükleme", -95, "İndirilen", -95, "Yüklenen", -95, "Bağlantı", -80);
        readonly Timer watchTimer = new Timer { Interval = 1000 };
        /// Kayitli bilgisayarlar ve kodlari (kod Windows'un kullanici sifrelemesiyle saklanir)
        public static string WatchFile = Path.Combine(Watch.Folder, "uzak-bilgisayarlar.txt");
        RemoteLink link;
        RemoteSample watchLast;
        List<RemoteFound> watchFound = new List<RemoteFound>();
        bool watchBusy, watchSearched;
        string watchState = "";
        List<Saved> watchSaved;     // dosyadan bir kez okunur; saniyede bir yeniden okunmasin
        Button wSearch, wConnect, wAddress, wForget;

        public RemoteLink Link { get { return link; } }
        public bool WatchBusy { get { return watchBusy; } }

        void SetupWatch()
        {
            watchPcs.Empty = "\"Ağda ara\"ya bas. İzlenecek bilgisayarda Bekçi Yayıncı açık olmalı.";
            watchProgs.Empty = "Bağlanınca o bilgisayarda çalışan programlar burada görünür.";
            watchNet.Empty = "Bağlanınca o bilgisayarda internet kullanan programlar burada görünür (Bekçi Yayıncı yönetici olarak açık olmalı).";
            wSearch = Tool("Ağda ara", SearchWatch);
            wConnect = Tool("Bağlan", () => { if (link != null) DisconnectWatch(""); else ConnectWatch(watchPcs.Selected as RemoteFound); });
            wAddress = Tool("Adresle bağlan…", ConnectByAddress);
            wForget = Tool("Kodu unut", () => { RemoteFound d = watchPcs.Selected as RemoteFound; if (d != null && Ask(d.Name + " için kayıtlı eşleşme kodu silinsin mi? Bir dahaki bağlanışta kod yeniden sorulur.")) { ForgetWatch(d.Name); ShowWatch(); } });
            AddTab(TabWatch, "Uzak bilgisayar", watchPcs, wSearch, wConnect, wAddress, wForget);
            Stack(watchPcs, watchProgs, 25);
            AddTab(TabWatchNet, "Uzak ağ akışı", watchNet);
            remoteDisk = new DiskView(this, TabWatchDisk, remoteDiskGrid, true);
            remoteDisk.Watching = () => link != null && link.Open && link.WantDisk;
            remoteDisk.Windir = () => link != null && link.Hello != null && !string.IsNullOrEmpty(link.Hello.Windir) ? link.Hello.Windir : @"C:\Windows\";
            remoteDisk.Note = () => link == null ? "Bağlı değil: önce \"Uzak bilgisayar\" sayfasından bağlan. " : watchLast != null && watchLast.DiskKayip > 0 ? "Bazı olaylar kaçtı (disk çok yoğundu). " : "";
            remoteDisk.Setup("Uzak disk etkinliği", "Bağlanıp \"İzlemeyi başlat\"a bas; o bilgisayardaki programların okuduğu ve yazdığı dosyalar burada görünür.", ToggleRemoteDisk, () => { remoteDisk.Act = new DiskActivity(); remoteDisk.Show(); });
            watchPcs.SelectedIndexChanged += delegate { Describe(); };
            foreach (Meter m in new[] { remoteCpu, remoteMemory }) m.Click += delegate { SelectTab(TabWatch); };
            watchTimer.Tick += delegate { DrainWatch(); };
            tabs.SelectedIndexChanged += delegate
            {
                if (tabs.SelectedIndex == TabWatch && link == null && !watchSearched && !watchBusy) SearchWatch();
                if (tabs.SelectedIndex == TabWatch || tabs.SelectedIndex == TabWatchNet) ShowWatchData();
            };
            // Saatin yanina kuculunce baglanti kesilir: o bilgisayar da bosuna olcum yapmasin
            VisibleChanged += delegate { if (!Visible && link != null) DisconnectWatch("Pencere saatin yanına küçüldüğü için bağlantı kesildi."); };
            FormClosed += delegate { if (link != null) link.Dispose(); };
        }

        // ---- Kayitli bilgisayarlar ----
        class Saved { public string Name, Address, Code; }

        static List<Saved> LoadWatch()
        {
            List<Saved> all = new List<Saved>();
            try
            {
                if (!File.Exists(WatchFile)) return all;
                foreach (string line in File.ReadAllLines(WatchFile, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length != 3) continue;
                    string code = "";
                    try { code = p[2] == "" ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(p[2]), null, DataProtectionScope.CurrentUser)); }
                    catch (CryptographicException) { }
                    catch (FormatException) { }
                    all.Add(new Saved { Name = p[0], Address = p[1], Code = code });
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return all;
        }

        void StoreWatch(List<Saved> all)
        {
            Try(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(WatchFile));
                File.WriteAllLines(WatchFile, all.Select(s => s.Name + "\t" + s.Address + "\t" + (s.Code == "" ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(s.Code), null, DataProtectionScope.CurrentUser)))).ToArray(), Encoding.UTF8);
            });
        }

        void RememberWatch(string name, IPAddress address, string code)
        {
            List<Saved> all = LoadWatch();
            all.RemoveAll(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            all.Add(new Saved { Name = name, Address = address.ToString(), Code = code });
            StoreWatch(all);
            watchSaved = null;
        }

        void ForgetWatch(string name)
        {
            List<Saved> all = LoadWatch();
            foreach (Saved s in all) if (s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) s.Code = "";
            StoreWatch(all);
            watchSaved = null;
        }

        // ---- Bulma ve baglanma ----
        void SearchWatch()
        {
            if (watchBusy) return;
            watchBusy = true;
            watchSearched = true;
            wSearch.Enabled = false;
            watchState = "Ağda aranıyor…";
            Describe();
            List<RemoteFound> found = null;
            Background(() => { found = Uplink.Find(1500); }, () =>
            {
                watchBusy = false;
                wSearch.Enabled = true;
                watchFound = found ?? new List<RemoteFound>();
                watchState = watchFound.Count == 0 ? "Ağda Bekçi Yayıncı bulunamadı. O bilgisayarda açık mı? Güvenlik duvarı sorusuna izin verildi mi? Olmazsa \"Adresle bağlan…\"ı dene." : watchFound.Count + " bilgisayar bulundu.";
                ShowWatch();
            });
        }

        void ConnectByAddress()
        {
            if (link != null || watchBusy) return;
            string text = AskText("İzlenecek bilgisayarın yerel ağ adresi (Bekçi Yayıncı penceresinde yazar, örneğin 192.168.1.20):", "");
            if (text == null) return;
            IPAddress a;
            if (!IPAddress.TryParse(text.Trim(), out a) || !Uplink.Local(a)) { Say("Bu bir yerel ağ adresi değil. Yalnızca evdeki/iş yerindeki ağdaki bilgisayarlar izlenebilir (192.168.x.x, 10.x.x.x gibi)."); return; }
            ConnectWatch(new RemoteFound { Name = a.ToString(), Address = a });
        }

        void ConnectWatch(RemoteFound d)
        {
            if (d == null || link != null || watchBusy) return;
            Saved saved = LoadWatch().FirstOrDefault(s => s.Name.Equals(d.Name, StringComparison.OrdinalIgnoreCase) && s.Code != "");
            string code = saved != null ? saved.Code : null;
            if (code == null)
            {
                code = AskText(d.Name + " bilgisayarındaki Bekçi Yayıncı penceresinde yazan 6 haneli eşleşme kodunu yaz:", "");
                if (code == null) return;
                code = Uplink.Digits(code);
                if (code.Length != 6) { Say("Kod 6 rakamdan oluşur."); return; }
            }
            watchBusy = true;
            wConnect.Enabled = wSearch.Enabled = wAddress.Enabled = false;
            watchState = d.Name + " bilgisayarına bağlanılıyor…";
            Describe();
            RemoteLink l = new RemoteLink { WantPing = wantPing };
            string error = null;
            Background(() => { error = l.Connect(d.Address, code, 4000); }, () =>
            {
                watchBusy = false;
                wConnect.Enabled = wSearch.Enabled = wAddress.Enabled = true;
                if (error == "kod")
                {
                    if (saved != null) ForgetWatch(d.Name);
                    watchState = "Eşleşme kodu yanlış.";
                    Say("Eşleşme kodu yanlış. " + d.Name + " bilgisayarındaki Bekçi Yayıncı penceresinde yazan kodu yeniden gir (\"Bağlan\").");
                }
                else if (error != null) { watchState = error; Say(error); }
                else
                {
                    link = l;
                    watchLast = null;
                    remoteDisk.Act = new DiskActivity();
                    remoteDisk.Start.Text = "İzlemeyi başlat";
                    RememberWatch(l.Name, d.Address, code);
                    watchState = "";
                    watchTimer.Start();
                    ShowRemoteMeters();
                    if (!watchFound.Any(x => x.Name == l.Name)) watchFound.Add(new RemoteFound { Name = l.Name, Address = d.Address, Version = l.Hello.Surum, Admin = l.Hello.Yonetici });
                }
                ShowWatch();
            });
        }

        void DisconnectWatch(string why)
        {
            watchTimer.Stop();
            if (link != null) { link.Dispose(); link = null; }
            watchLast = null;
            remoteDisk.Start.Text = "İzlemeyi başlat";
            watchState = why;
            ShowRemoteMeters();
            ShowWatch();
            remoteDisk.Show();
            ShowWatchState();
        }

        void ToggleRemoteDisk()
        {
            if (link == null) { Say("Önce \"Uzak bilgisayar\" sayfasından izlenecek bilgisayara bağlan."); return; }
            if (link.Hello != null && !link.Hello.Yonetici) { Say(link.Name + " bilgisayarında Bekçi Yayıncı yönetici olarak açılmamış; disk etkinliği için orada \"Yönetici olarak aç\"a bas."); return; }
            bool on = !link.WantDisk;
            link.Wish(on, wantPing);
            if (on) remoteDisk.Since = DateTime.Now;
            remoteDisk.Start.Text = on ? "İzlemeyi durdur" : "İzlemeyi başlat";
            remoteDisk.Show();
        }

        /// Saniyede bir: gelen olcumu sayfalara koyar
        void DrainWatch()
        {
            if (link == null) return;
            if (!link.Open) { DisconnectWatch("Bağlantı koptu" + (link.Error != null ? ": " + link.Error : "; Bekçi Yayıncı kapatılmış ya da bilgisayar uykuya geçmiş olabilir.")); return; }
            List<RemoteDisk> rows;
            bool restart;
            RemoteSample s = link.Take(out rows, out restart);
            if (restart) remoteDisk.Act = new DiskActivity();
            foreach (RemoteDisk r in rows) remoteDisk.Act.Merge(r.Row());
            if (s == null) return;
            watchLast = s;
            ShowRemoteMeters();
            if (tabs.SelectedIndex == TabWatch) ShowWatch();
            else if (tabs.SelectedIndex == TabWatchNet) ShowWatchData();
            if (tabs.SelectedIndex == TabWatchDisk) remoteDisk.Show();
            if (tabs.SelectedIndex == TabWatchState) ShowWatchState();
        }

        List<Saved> SavedWatch() { return watchSaved ?? (watchSaved = LoadWatch()); }

        void ShowWatch()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            List<Saved> saved = SavedWatch();
            foreach (RemoteFound d in watchFound)
            {
                bool on = link != null && link.Name == d.Name;
                RemoteSample s = on ? watchLast : null;
                Badge state = on ? new Badge("● Bağlı, izleniyor", Tone.Good)
                    : !string.IsNullOrEmpty(d.Version) && d.Version != AboutForm.Surum ? new Badge("Sürümü farklı: " + d.Version, Tone.Warn)
                    : new Badge("Ağda açık" + (d.Admin ? "" : " (yönetici değil)"), Tone.Idle);
                if (s == null) { rows.Add(Grid.Row("w|" + d.Name, d, d.Name, state, "", "", "", "", "", "")); continue; }
                bool t = s.Toplam;
                rows.Add(Grid.Row("w|" + d.Name, d, d.Name, state, Cell(s.Islemci, "%" + s.Islemci.ToString("0")),
                    Cell(s.BellekKullanilan, (s.BellekKullanilan / (double)(1L << 30)).ToString("0.0") + " / " + Gb(s.BellekToplam)),
                    Cell(t ? s.Ekran : -1, !t ? "…" : s.Ekran < 0 ? "yok" : "%" + s.Ekran.ToString("0")),
                    Cell(s.AgAlinan, t ? Speed(s.AgAlinan) : "…"), Cell(s.AgGonderilen, t ? Speed(s.AgGonderilen) : "…"),
                    Cell(s.DiskOkuma + s.DiskYazma, t ? Speed(s.DiskOkuma + s.DiskYazma) : "…")));
            }
            foreach (Saved x in saved)
            {
                if (watchFound.Any(d => d.Name == x.Name)) continue;
                IPAddress a;
                if (!IPAddress.TryParse(x.Address, out a)) continue;
                rows.Add(Grid.Row("w|" + x.Name, new RemoteFound { Name = x.Name, Address = a }, x.Name, new Badge("Görünmüyor (kayıtlı)", Tone.Idle), "", "", "", "", "", ""));
            }
            watchPcs.Show(rows);
            wConnect.Text = link != null ? "Bağlantıyı kes" : "Bağlan";
            ShowWatchData();
        }

        void ShowWatchData()
        {
            RemoteSample s = link == null ? null : watchLast;
            List<ListViewItem> progs = new List<ListViewItem>(), nets = new List<ListViewItem>();
            if (s != null && s.Programlar != null)
                foreach (RemoteProgram p in s.Programlar)
                {
                    ListViewItem row = Grid.Row("p|" + p.Ad, p, p.Ad, Cell(p.Islemci, p.Islemci.ToString("0.0") + " %"), Cell(p.Ortalama, p.Ortalama.ToString("0.0") + " %"), Cell(p.Ekran, p.Ekran < 0.05 ? "" : p.Ekran.ToString("0.0") + " %"), Cell(p.Bellek, Amount(p.Bellek)), Cell(p.Disk, p.Disk < 1024 ? "" : Speed(p.Disk)), Cell(p.Kopya, p.Kopya.ToString()));
                    row.BackColor = p.Ortalama >= Sampler.CpuLimit ? Busy : Plain;
                    progs.Add(row);
                }
            if (s != null && s.Ag != null)
                foreach (RemoteNet n in s.Ag)
                {
                    ListViewItem row = Grid.Row("n|" + n.Ad, n, n.Ad, Cell(n.Indirme, Speed(n.Indirme)), Cell(n.Yukleme, Speed(n.Yukleme)), Cell(n.Indirilen, Amount(n.Indirilen)), Cell(n.Yuklenen, Amount(n.Yuklenen)), Cell(n.Baglanti, n.Baglanti.ToString()));
                    row.BackColor = n.Indirme + n.Yukleme >= 50 * 1024 ? Busy : Plain;
                    nets.Add(row);
                }
            watchProgs.Show(progs);
            watchNet.Show(nets);
            Describe();
        }

        static string Totals(RemoteSample s)
        {
            if (!s.Toplam) return "";
            return "\nEkran kartı " + (s.Ekran < 0 ? "okunamadı" : "%" + s.Ekran.ToString("0") + (s.EkranBellek > 0 ? " (kendi belleği " + Gb(s.EkranBellek) + ")" : "")) +
                ", ağ ↓ " + Speed(s.AgAlinan) + " ↑ " + Speed(s.AgGonderilen) + ", disk okuma " + Speed(s.DiskOkuma) + ", yazma " + Speed(s.DiskYazma) + ".";
        }

        /// Bagliyken ust seritte ikinci satir: o bilgisayarin islemci ve bellegi (tiklayinca Uzak bilgisayar sayfasi)
        void ShowRemoteMeters()
        {
            ShowJobs();
            bool on = link != null;
            if (remoteCpu.Visible != on)
            {
                remoteCpu.Visible = remoteMemory.Visible = on;
                meters.RowStyles[1].Height = on ? 36 : 0;
                meters.Height = on ? 80 : 44;
            }
            if (!on) return;
            RemoteSample s = watchLast;
            remoteCpu.AccessibleName = "Bağlı uzak bilgisayar";
            if (s == null) { remoteCpu.Show(link.Name + " · bekleniyor…", 0); remoteMemory.Show("", 0); return; }
            remoteCpu.Show(link.Name + " · İşlemci %" + s.Islemci.ToString("0"), s.Islemci / 100);
            remoteMemory.Show("Bellek " + Gb(s.BellekKullanilan) + " / " + Gb(s.BellekToplam) + (s.Toplam && s.Ekran >= 0 ? " · GPU %" + s.Ekran.ToString("0") : ""),
                s.BellekToplam == 0 ? 0 : (double)s.BellekKullanilan / s.BellekToplam);
        }

        static string Gb(long b) { return (b / (double)(1L << 30)).ToString("0.0") + " GB"; }

        string WatchText()
        {
            RemoteFound d = watchPcs.Selected as RemoteFound;
            bool known = d != null && SavedWatch().Any(x => x.Name == d.Name && x.Code != "");
            wForget.Enabled = known;
            wConnect.Enabled = !watchBusy && (link != null || d != null);
            string head = watchState == "" ? "" : watchState + "\n";
            string picked = d == null || link != null && link.Name == d.Name ? "" : d.Name + " · " + d.Address + (string.IsNullOrEmpty(d.Version) ? "" : " · sürüm " + d.Version + (d.Version != AboutForm.Surum ? " (bu programın sürümü " + AboutForm.Surum + "; iki bilgisayarda aynı sürüm olmalı)" : "")) + (known ? " · kod kayıtlı" : "") + "\n";
            head += picked;
            if (link == null)
                return head + "Başka bir bilgisayarı (örneğin oyun bilgisayarını) buradan izle: o bilgisayarda BekciYayinci.exe'yi yönetici olarak aç, burada \"Ağda ara\"ya bas, bilgisayarı seçip \"Bağlan\"a bas; ilk seferde o ekranda yazan 6 haneli kodu gir.\nYalnızca izlenir: o bilgisayara komut gönderilmez, hiçbir şey değiştirilemez. Bağlantı yalnızca yerel ağda ve şifreli.";
            RemoteSample s = watchLast;
            string me = link.Name + " (" + link.Address + ")";
            if (s == null) return head + "● Bağlı: " + me + ". İlk ölçüm bekleniyor…";
            return head + "● Bağlı: " + me + ". İşlemci %" + s.Islemci.ToString("0") + ", bellek " + Gb(s.BellekKullanilan) + " / " + Gb(s.BellekToplam) + ". " + (s.Programlar == null ? 0 : s.Programlar.Count) + " program." + Totals(s) +
                "\nBekçi Yayıncı'nın orada kullandığı: işlemci %" + s.KendiIslemci.ToString("0.0") + ", bellek " + (s.KendiBellek >> 20) + " MB." + (string.IsNullOrEmpty(s.Not) ? "" : "\n" + s.Not);
        }

        string WatchNetText()
        {
            if (link == null) return "Bağlı değil: önce \"Uzak bilgisayar\" sayfasından bağlan.";
            RemoteSample s = watchLast;
            if (s == null) return "İlk ölçüm bekleniyor…";
            if (!s.AgAcik) return s.Not ?? "Ağ akışı gelmiyor.";
            RemoteNet n = watchNet.Selected as RemoteNet;
            return link.Name + " toplam: ↓ " + Speed(s.AgIndirme) + "   ↑ " + Speed(s.AgYukleme) + "." +
                (n != null ? "\n" + n.Ad + ": şu an ↓ " + Speed(n.Indirme) + " ↑ " + Speed(n.Yukleme) + ", bağlandığından beri ↓ " + Amount(n.Indirilen) + " ↑ " + Amount(n.Yuklenen) + ", " + n.Baglanti + " bağlantı." : "\nToplamlar bağlandığın andan beri sayılır.");
        }
    }
}
