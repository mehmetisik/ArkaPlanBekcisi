// 2.35: Acilis sayfasi, Durum > "Bugün". Baska sayfalarda duran bilgilerden bugun bakilmasi gerekenleri tek listede toplar.
// Yeni bir denetim: HomeReader.Read'e (arka planda okunan) ya da HomeItems'a (pencerede zaten olan) ekleyin. Yalnizca okur.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    /// Listedeki bir satir. Key degisince (yeni cokme, yeni kayit...) "Gördüm" isareti gecersiz olur
    public class HomeItem
    {
        public string Key = "", Name = "", Result = "", Advice = "", Text = "";
        public Tone Tone = Tone.Good;
        public int Tab = -1;
        public bool Keep;       // "Gördüm" denemez
        public bool Seen;
        public bool Look { get { return !Seen && (Tone == Tone.Bad || Tone == Tone.Warn); } }
        public int Rank { get { return Seen ? 2 : Tone == Tone.Bad ? 0 : Tone == Tone.Warn ? 1 : Tone == Tone.Good ? 2 : 3; } }
    }

    /// Arka planda okunanlar; null: okunamadi
    public class HomeFacts
    {
        public List<RemoteVolume> Volumes;
        public List<RemoteDevice> Devices;
        public List<AppCrash> Crashed;
        public List<Crash> Blue;
        public List<DiskFact> Disks;
        public List<AuditRow> Guarding;
        public List<OpenPort> Ports; // 2.38
        public bool? Reboot;
    }

    public static class HomeReader
    {
        /// Testler sahte bilgi verir
        public static Func<HomeFacts> Fake;

        static T Quiet<T>(Func<T> f) where T : class { try { return f(); } catch (Exception e) { if (e is OutOfMemoryException) throw; return null; } }

        /// Arka planda cagirin; hepsi sirayla okunur, bilgisayar zorlanmasin
        public static HomeFacts Read()
        {
            if (Fake != null) return Fake();
            HomeFacts f = new HomeFacts();
            f.Volumes = Quiet(() => Drives.Volumes());
            f.Devices = Quiet(() => Devices.Read());
            f.Crashed = Quiet(() => AppCrashes.Group(AppCrashes.Read()));
            f.Blue = Quiet(() => Crashes.Events());
            f.Disks = Quiet(() => DiskHealth.Read());
            f.Guarding = Quiet(() => Audit.Quick());
            f.Ports = Quiet(() => OpenPort.Read());
            try { using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (RegistryKey k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) f.Reboot = k != null; }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            return f;
        }

        static HomeItem Missing(string name) { return new HomeItem { Key = "yok|" + name, Name = name, Tone = Tone.Idle, Result = "Bakılamadı", Text = "Windows bu bilgiyi vermedi. \"Yeniden bak\" ile yeniden deneyebilirsin." }; }

        public static List<HomeItem> Judge(HomeFacts f)
        {
            DateTime now = DateTime.Now;
            List<HomeItem> all = new List<HomeItem>();

            // ---- Disk alani ----
            if (f.Volumes == null) all.Add(Missing("Disk alanı"));
            else
            {
                List<RemoteVolume> fix = f.Volumes.Where(v => !v.Cikarilabilir && v.Toplam >= 8L << 30).ToList();
                bool ok = true;
                foreach (RemoteVolume v in fix)
                {
                    double part = 100.0 * v.Bos / v.Toplam;
                    bool bad = part < 3 || v.Bos < 2L << 30, warn = part < 10 && v.Bos < 30L << 30;
                    if (!bad && !warn) continue;
                    ok = false;
                    all.Add(new HomeItem { Key = "alan|" + v.Harf + "|" + (int)part, Name = "Disk " + v.Harf + (bad ? " neredeyse dolu" : " doluyor"), Tone = bad ? Tone.Bad : Tone.Warn, Result = MainForm.Amount(v.Bos) + " boş", Advice = "Yer aç", Tab = MainForm.TabDiskSpace,
                        Text = v.Harf + " diskinde " + MainForm.Amount(v.Toplam) + " içinden " + MainForm.Amount(v.Bos) + " boş kaldı. Disk dolunca Windows yavaşlar ve güncelleme yapamaz. \"Disk alanı\" en çok yer kaplayanları gösterir; Araçlar > Temizlik geçici dosyaları siler." });
                }
                if (ok) all.Add(new HomeItem { Key = "alan", Name = "Disk alanı", Result = "Yeterli", Tab = MainForm.TabDiskSpace, Text = string.Join(", ", fix.Select(v => v.Harf + " " + MainForm.Amount(v.Bos) + " boş").ToArray()) + "." });
            }

            // ---- Disk sagligi ----
            if (f.Disks == null || f.Disks.Count == 0) all.Add(Missing("Disk sağlığı"));
            else
            {
                List<DiskFact> odd = f.Disks.Where(x => x.Tone == Tone.Bad || x.Tone == Tone.Warn).ToList();
                all.Add(odd.Count == 0 ? new HomeItem { Key = "disk", Name = "Disk sağlığı", Result = "Sorun yok", Tab = MainForm.TabDiskHealth, Text = "Windows disklerde sorun görmüyor." }
                    : new HomeItem { Key = "disk|" + string.Join(",", odd.Select(x => x.Disk + x.Name + x.Tone).ToArray()), Name = "Disk sağlığı", Tone = odd.Any(x => x.Tone == Tone.Bad) ? Tone.Bad : Tone.Warn, Result = odd[0].Name + ": " + odd[0].Value, Advice = "Önemli dosyalarını yedekle, ayrıntıya bak", Tab = MainForm.TabDiskHealth,
                        Text = string.Join("\n", odd.Take(3).Select(x => x.Name + ": " + x.Value + ". " + x.Note).ToArray()) });
            }

            // ---- Koruma ----
            if (f.Guarding == null) all.Add(Missing("Koruma"));
            else
            {
                List<AuditRow> open = f.Guarding.Where(x => x.Risk == Risk.Fix).ToList(), dim = f.Guarding.Where(x => x.Id.StartsWith("okunamadi|")).ToList();
                foreach (AuditRow r in open) all.Add(new HomeItem { Key = "koruma|" + r.Id, Name = r.Name, Tone = Tone.Bad, Result = r.Result, Advice = r.Advice, Text = r.Text, Tab = MainForm.TabAudit, Keep = r.Id == "antivirus" });
                if (open.Count == 0) all.Add(dim.Count > 0 ? Missing("Virüs koruması ve güvenlik duvarı") : new HomeItem { Key = "koruma", Name = "Virüs koruması ve güvenlik duvarı", Result = "Açık", Tab = MainForm.TabAudit, Text = "Koruma açık ve güncel. Ayrıntılı denetim \"Güvenlik\" > \"Güvenlik denetimi\"nde." });
            }

            // ---- Cokmeler ----
            if (f.Crashed == null) all.Add(Missing("Uygulama çökmeleri"));
            else
            {
                List<AppCrash> c = f.Crashed.Where(x => x.Recent).OrderByDescending(x => x.Last).ToList();
                all.Add(c.Count == 0 ? new HomeItem { Key = "cokme", Name = "Uygulama çökmeleri", Result = "Bu hafta yok", Tab = MainForm.TabAppCrashes, Text = "Son 7 günde çöken ya da donan program yok." }
                    : new HomeItem { Key = "cokme|" + c[0].Last.Ticks, Name = "Bu hafta çöken ya da donan program", Tone = Tone.Warn, Result = c.Count == 1 ? c[0].App : c.Count + " program", Advice = "Nedenine bak", Tab = MainForm.TabAppCrashes,
                        Text = string.Join(", ", c.Take(4).Select(x => x.App + " (son " + x.Last.ToString("dd.MM HH:mm") + ")").ToArray()) + (c.Count > 4 ? "…" : ".") + "\nBir kez olduysa önemli değil; aynı program sık çöküyorsa güncelle ya da yeniden kur." });
            }
            if (f.Blue == null) all.Add(Missing("Mavi ekran"));
            else
            {
                List<Crash> b = f.Blue.Where(x => (now - x.Time).TotalDays <= 7).OrderByDescending(x => x.Time).ToList();
                int blue = b.Count(x => !x.Shutdown);
                all.Add(b.Count == 0 ? new HomeItem { Key = "mavi", Name = "Mavi ekran", Result = "Bu hafta yok", Tab = MainForm.TabCrashes, Text = "Son 7 günde mavi ekran ya da beklenmedik kapanma yok." }
                    : new HomeItem { Key = "mavi|" + b[0].Time.Ticks, Name = blue > 0 ? "Bu hafta mavi ekran oldu" : "Bu hafta beklenmedik kapanma oldu", Tone = blue > 0 ? Tone.Bad : Tone.Warn, Result = (blue > 0 ? blue : b.Count) + " kez", Advice = "Sebebine bak", Tab = MainForm.TabCrashes,
                        Text = "Sonuncusu " + b[0].Time.ToString("dd.MM.yyyy HH:mm") + ". " + (blue > 0 ? "\"Mavi ekran\" sayfası sebep olabilecek sürücüyü gösterir." : "Elektrik kesintisi, donma ya da düğmeden kapatma olabilir.") });
            }

            // ---- Sarj ----
            if (f.Devices != null)
            {
                foreach (RemoteDevice d in f.Devices.Where(d => d.Bagli && d.Prizde != 1 && (d.Sarj >= 0 && d.Sarj <= 20 || d.Kaba == 0 || d.Kaba == 1)))
                    all.Add(new HomeItem { Key = "sarj|" + d.Kimlik + "|" + now.ToString("yyyyMMdd"), Name = "Şarjı azaldı: " + d.Ad, Tone = Tone.Warn, Result = d.Sarj >= 0 ? "%" + d.Sarj : d.Kaba == 0 ? "Boş" : "Az", Advice = "Şarja tak", Text = d.Ad + " (" + d.Tur + ") şarjı azalmış." });
                List<RemoteDevice> known = f.Devices.Where(d => d.Bagli && d.Sarj >= 0).ToList();
                if (known.Count > 0 && known.All(d => d.Sarj > 20 || d.Prizde == 1)) all.Add(new HomeItem { Key = "sarj", Name = "Şarjlı aygıtlar", Result = "Yeterli", Text = string.Join(", ", known.Select(d => d.Ad + " %" + d.Sarj).ToArray()) + "." });
            }
            if (f.Reboot == true) all.Add(new HomeItem { Key = "yeniden|" + now.ToString("yyyyMMdd"), Name = "Windows güncellemesi yeniden başlatma bekliyor", Tone = Tone.Warn, Result = "Bekliyor", Advice = "İşin bitince yeniden başlat", Tab = MainForm.TabWinUpdates, Text = "Güncelleme, bilgisayar yeniden başlayınca tamamlanır. Kendin uygun bir zamanda yaparsan işinin ortasında istemez." });
            return all;
        }
    }

    public partial class MainForm
    {
        readonly Grid home = new Grid(0, false, "Ne", 350, "Durum", 200, "Ne yapmalı", 270);
        Button homeOpen, homeSeen, homeAgain, homeGame, homeScan;
        HomeFacts homeFacts;
        bool homeBusy;
        DateTime homeRead;
        string homeFile;
        HashSet<string> homeDismissed = new HashSet<string>();

        public bool HomeLoaded { get { return homeFacts != null && !homeBusy; } }

        void SetupHome(string folder)
        {
            homeFile = Path.Combine(folder, "durum.txt");
            homeDismissed = Audit.LoadDone(homeFile);
            portBook = new PortBook(Path.Combine(folder, "portlar.txt"));
            home.Sections = new[] { new Section("Hemen bak", Tone.Bad), new Section("Göz at", Tone.Warn), new Section("Yolunda", Tone.Good), new Section("Henüz bilinmiyor", Tone.Idle) };
            home.Empty = "Bakılıyor…";
            homeOpen = Tool("Sayfasını aç", () => OpenHome(home.Selected as HomeItem));
            homeSeen = Tool("Gördüm", () => SeeHome(home.Selected as HomeItem));
            homeAgain = Tool("Yeniden bak", LoadHome);
            homeScan = Tool("Ağı tara", ScanDevices);
            homeScan.AccessibleName = "Durum: ağı tara";
            homeGame = Tool("Oyun modunu başlat", ToggleGame);
            homeGame.AccessibleName = "Durum: oyun modu";
            AddTab(TabHome, "Bugün", home, homeOpen, homeSeen, homeAgain, homeScan, homeGame);
            // Bakilmasi gereken satira tiklayinca sayfasi acilir
            home.MouseClick += (o, e) =>
            {
                HomeItem i = home.Selected as HomeItem;
                if (e.Button == MouseButtons.Left && i != null && i.Look && i.Tab >= 0) BeginInvoke(new Action(() => OpenHome(i)));
            };
            home.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) OpenHome(home.Selected as HomeItem); };
            tabs.SelectedIndexChanged += delegate
            {
                if (tabs.SelectedIndex != TabHome) return;
                ShowHome();
                if (homeFacts != null && (DateTime.Now - homeRead).TotalMinutes > 10) LoadHome();
            };
        }

        public void OpenHome(HomeItem i) { if (i != null && i.Tab >= 0) SelectTab(i.Tab); }

        void LoadHome()
        {
            if (homeBusy || InTray) return;
            homeBusy = true;
            Describe();
            HomeFacts got = null;
            Background(() => { got = HomeReader.Read(); }, () =>
            {
                homeBusy = false;
                homeFacts = got ?? new HomeFacts();
                homeRead = DateTime.Now;
                if (homeFacts.Ports != null) Try(() => portBook.Update(homeFacts.Ports));
                ShowHome();
            });
        }

        /// "Gördüm": bu haliyle bir daha uyarmaz; yeni bir sey olursa yine gorunur
        void SeeHome(HomeItem i)
        {
            if (i == null || i.Keep || !i.Seen && !i.Look) return;
            if (i.Key.StartsWith("port|")) { Try(() => portBook.Accept("")); ShowHome(); return; }
            Try(() =>
            {
                HashSet<string> next = new HashSet<string>(homeDismissed);
                if (!next.Remove(i.Key)) next.Add(i.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(homeFile));
                List<string> lines = next.ToList();
                File.WriteAllLines(homeFile, lines.Skip(Math.Max(0, lines.Count - 200)).ToArray(), Encoding.UTF8);
                homeDismissed = next;
            });
            ShowHome();
        }

        public List<HomeItem> HomeItems()
        {
            List<HomeItem> all = new List<HomeItem>();

            // ---- Kayitlar ----
            if (!Loaded) all.Add(new HomeItem { Key = "tarama", Name = "Açılış, görev ve servis kayıtları", Tone = Tone.Idle, Result = "Taranıyor…", Text = "Birkaç saniye sonra belli olur." });
            else
            {
                List<Finding> odd = findings.FindAll(x => x.Suspicious && x.Entry.State != States.Kapali);
                if (odd.Count > 0) all.Add(new HomeItem { Key = "supheli|" + string.Join(",", odd.Select(x => x.Entry.Name.Replace('\n', ' ').Replace('\r', ' ')).OrderBy(x => x).ToArray()), Name = "Şüpheli kayıt var", Tone = Tone.Bad, Result = odd.Count == 1 ? odd[0].Entry.Name : odd.Count + " kayıt", Advice = "Sen mi kurdun, bak", Tab = TabSecurity,
                    Text = string.Join(", ", odd.Take(4).Select(x => x.Entry.Name + " (" + KindText(x.Entry).ToLower() + ")").ToArray()) + (odd.Count > 4 ? "…" : ".") + "\nTanıdığın bir şeyse o sayfada \"Bunu tanıyorum\" de; bir daha çıkmaz." });
                List<Happening> fresh = diary.Events.FindAll(x => x.Seen >= diary.Started && x.Important && !x.Microsoft);
                if (fresh.Count > 0) all.Add(new HomeItem { Key = "degisti|" + fresh.Max(x => x.Seen).Ticks, Name = "Son açtığından beri eklenen ya da değişen", Tone = fresh.Any(x => x.What == Happening.Reopened) ? Tone.Bad : Tone.Warn, Result = fresh.Count == 1 ? fresh[0].Name : fresh.Count + " kayıt", Advice = "Sen mi yaptın, bak", Tab = TabChanges,
                    Text = string.Join(", ", fresh.Take(4).Select(x => x.Name + " – " + KindText(new Entry { Kind = x.Kind }).ToLower() + ", " + x.What.ToLower()).ToArray()) + (fresh.Count > 4 ? "…" : ".") });
                else if (odd.Count == 0) all.Add(new HomeItem { Key = "kayit", Name = "Açılış, görev ve servis kayıtları", Result = previous == DateTime.MinValue ? "İlk tarama" : "Değişiklik yok", Tab = TabChanges, Text = previous == DateTime.MinValue ? "Karşılaştırma bu taramayla başladı; değişenler sonraki açılıştan itibaren yazılır." : "Son açtığından beri yeni ya da şüpheli bir kayıt yok." });

                List<Visit> spy = visits.FindAll(v => GuardRank(v) < 2);
                if (spy.Count > 0) all.Add(new HomeItem { Key = "nobet|" + spy.Max(v => v.Last).Ticks, Name = "Tarayıcı verini açan program", Tone = spy.Any(v => GuardRank(v) == 0) ? Tone.Bad : Tone.Warn, Result = spy.Count == 1 ? spy[0].Name : spy.Count + " program", Advice = "Sen mi çalıştırdın, bak", Tab = TabGuard,
                    Text = string.Join(", ", spy.Take(4).Select(v => v.Name + " (" + v.Browser + ")").ToArray()) + "." });
                else if (guard.On) all.Add(new HomeItem { Key = "nobet", Name = "Tarayıcı nöbeti", Result = "Temiz", Tab = TabGuard, Text = "Tarayıcının şifre ve oturum dosyalarını tanımadığın bir program açmadı." });
            }

            // ---- Ag: yalnizca kullanicinin yaptigi taramanin ve kaydin sonucu; burada hicbir sey baslatilmaz ----
            List<Device> strange = book.All.FindAll(d => d.IsNew);
            if (strange.Count > 0) all.Add(new HomeItem { Key = "cihaz|" + string.Join(",", strange.Select(d => d.Mac).OrderBy(x => x).ToArray()), Name = "Ağında yeni cihaz var", Tone = Tone.Warn, Result = strange.Count == 1 ? strange[0].Shown : strange.Count + " cihaz", Advice = "Senin mi, bak", Tab = TabDevices,
                Text = string.Join(", ", strange.Take(4).Select(d => d.Shown + (d.Note == "" ? "" : " (" + d.Note + ")") + ", " + d.First.ToString("dd.MM HH:mm")).ToArray()) + (strange.Count > 4 ? "…" : ".") + "\nTanıyorsan o sayfada \"Tanıyorum\" de. Tanımıyorsan modemin Wi-Fi şifresini değiştir." });
            else if (book.Scanned && book.All.Count > 0) all.Add(new HomeItem { Key = "cihaz", Name = "Ağdaki cihazlar", Result = "Yeni cihaz yok", Tab = TabDevices, Text = "Son taramada (" + book.All.Max(d => d.Last).ToString("dd.MM.yyyy HH:mm") + ") tanımadığın bir cihaz çıkmadı. Yeniden bakmak için \"Ağı tara\"ya bas." });
            List<Outage> cuts = outageLog.All.FindAll(o => !o.Slow && (DateTime.Now - o.End).TotalHours <= 24);
            if (cuts.Count > 0) all.Add(new HomeItem { Key = "kesinti|" + cuts.Last().Start.Ticks, Name = "İnternet kesildi", Tone = Tone.Warn, Result = cuts.Count + " kez, " + Lasted(cuts.Sum(o => o.Seconds)), Advice = "Saatlerine bak", Tab = TabOutage,
                Text = "Son 24 saatte kaydedilen kesintiler. Sonuncusu " + cuts.Last().Start.ToString("dd.MM HH:mm") + ", sorun: " + cuts.Last().WhereText.ToLower() + "." });

            PortNews(all);

            // ---- Hiz ----
            SlowSpell slow = slowLog.Spells().FirstOrDefault(s => s.Length >= 15 && (DateTime.Now - s.End).TotalMinutes <= SlowLog.Minutes && !OnlyMe(s));
            all.Add(slow == null ? new HomeItem { Key = "hiz", Name = "Hız", Result = "Zorlanma yok", Tab = TabSlow, Text = "Son 10 dakikada bilgisayar uzun süre zorlanmadı." }
                : new HomeItem { Key = "hiz|" + slow.Start.Ticks, Name = "Bilgisayar zorlandı (saat " + slow.Start.ToString("HH:mm") + ")", Tone = Tone.Warn, Result = slow.What + ", " + Lasted(slow.Length), Advice = "Neden yavaşladığına bak", Tab = TabSlow, Text = "En çok zorlayan: " + slow.Blame() + "." });

            if (homeFacts != null) all.AddRange(HomeReader.Judge(homeFacts));
            else all.Add(new HomeItem { Key = "okunuyor", Name = "Diskler, koruma, çökmeler ve şarj", Tone = Tone.Idle, Result = "Bakılıyor…", Text = "Birkaç saniye sonra belli olur." });
            foreach (HomeItem i in all) i.Seen = !i.Keep && i.Look && homeDismissed.Contains(i.Key);
            return all;
        }

        /// Bekci acilirken kendi taramasi da islemciyi doldurur; bu bir uyari degildir
        static bool OnlyMe(SlowSpell s) { List<SlowUse> c = s.Culprits(); return c.Count > 0 && c[0].Key.Equals(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase); }

        void ShowHome()
        {
            if (homeOpen == null || !IsHandleCreated) return;
            List<HomeItem> all = HomeItems();
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (HomeItem i in all)
                rows.Add(Grid.In(i.Rank, Grid.Row(i.Key, i, i.Name, new Badge(i.Seen ? "Gördün" : i.Result, i.Seen ? Tone.Idle : i.Tone), i.Seen ? "" : i.Advice)));
            home.Show(rows);
            homeLook = all.Count(x => x.Look);
            string text = "Bugün" + (homeLook == 0 ? "" : " (" + homeLook + ")");
            if (tabs.TabPages[TabHome].Text != text) tabs.TabPages[TabHome].Text = text;
            Describe();
        }
        int homeLook;

        string HomeText()
        {
            HomeItem i = home.Selected as HomeItem;
            homeOpen.Enabled = i != null && i.Tab >= 0;
            homeSeen.Enabled = i != null && !i.Keep && (i.Look || i.Seen);
            homeSeen.Text = i != null && i.Seen ? "Yeniden göster" : "Gördüm";
            homeAgain.Enabled = !homeBusy;
            homeScan.Enabled = !devBusy;
            homeGame.Text = GameOn ? "Oyun modunu bitir" : "Oyun modunu başlat";
            homeGame.Enabled = !gameBusy;
            if (i != null) return i.Text;
            bool wait = !Loaded || homeBusy || homeFacts == null;
            return (homeLook > 0 ? homeLook + " şeye bak: satıra tıklayınca ilgili sayfa açılır." + (wait ? " Diğerleri hâlâ okunuyor…" : "") : wait ? "Bakılıyor… Birkaç saniye sürer." : "✓ Her şey yolunda. Bugün bakman gereken bir şey yok.") +
                "\nBir uyarıyı bir daha görmek istemiyorsan sağ tıklayıp \"Gördüm\" de; yeni bir şey olursa yine çıkar. Bu sayfa yalnızca okur, hiçbir şeyi değiştirmez.";
        }

        void HomeMenu(ContextMenuStrip m, HomeItem i)
        {
            Item(m, "Sayfasını aç", i.Tab >= 0, () => OpenHome(i));
            if (!i.Keep && (i.Look || i.Seen)) Item(m, i.Seen ? "Yeniden göster" : "Gördüm (bir daha uyarma)", true, () => SeeHome(i));
            Item(m, "Bilgiyi kopyala", true, () => Copy(i.Name + ": " + i.Result + "\r\n" + i.Text));
        }
    }
}