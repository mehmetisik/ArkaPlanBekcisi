// 2.35: Durum > "Neden yavaşladı?". Olcumlerin son hali yalnizca bellekte tutulur; diske yazilmaz, Bekci kapaninca silinir.
// Zorlanma: islemci, bellek ya da disk sinira dayandigi sure. Pencere kucukken de 5 saniyede bir hafif olcum surer (oyundayken ise yarasin); saatin yanindayken durur.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace ArkaPlanBekcisi
{
    /// Bir programin bir sure icindeki kullanimi. Cpu: yuzde x saniye toplami; Disk: bayt toplami; Memory: en cok
    public class SlowUse
    {
        public string Key = "", Name = "";
        public double Cpu, Peak, Disk;
        public long Memory;
        public SlowUse Copy() { return (SlowUse)MemberwiseClone(); }
        public void Add(SlowUse x)
        {
            Cpu += x.Cpu; Disk += x.Disk;
            Peak = Math.Max(Peak, x.Peak); Memory = Math.Max(Memory, x.Memory);
        }
    }

    /// Kesintisiz (en cok 10 saniye ara) bir zorlanma
    public class SlowSpell
    {
        public DateTime Start, End;
        public double Seconds, CpuSeconds, MemorySeconds, DiskSeconds, CpuSum, DiskSum, MemoryPeak;
        public readonly Dictionary<string, SlowUse> By = new Dictionary<string, SlowUse>(StringComparer.OrdinalIgnoreCase);

        public double Length { get { return (End - Start).TotalSeconds; } }
        public string Main { get { return CpuSeconds >= DiskSeconds && CpuSeconds >= MemorySeconds ? "İşlemci" : DiskSeconds >= MemorySeconds ? "Disk" : "Bellek"; } }

        public string What
        {
            get
            {
                List<string> l = new List<string>();
                if (CpuSeconds > 0 && (CpuSeconds >= Seconds * 0.3 || Main == "İşlemci")) l.Add("İşlemci");
                if (MemorySeconds > 0 && (MemorySeconds >= Seconds * 0.3 || Main == "Bellek")) l.Add("Bellek");
                if (DiskSeconds > 0 && (DiskSeconds >= Seconds * 0.3 || Main == "Disk")) l.Add("Disk");
                return string.Join(" + ", l.ToArray());
            }
        }

        /// Asil zorlanan parcayi en cok kullananlar
        public List<SlowUse> Culprits()
        {
            string m = Main;
            if (m == "İşlemci") return By.Values.Where(x => x.Cpu / Seconds >= 5).OrderByDescending(x => x.Cpu).Take(3).ToList();
            if (m == "Disk") return By.Values.Where(x => x.Disk >= 1 << 20).OrderByDescending(x => x.Disk).Take(3).ToList();
            return By.Values.OrderByDescending(x => x.Memory).Take(3).ToList();
        }

        public string Blame()
        {
            string m = Main;
            List<SlowUse> c = Culprits();
            if (c.Count == 0) return "Tek bir program öne çıkmıyor";
            return string.Join(", ", c.Select(x => x.Name + " (" + (m == "İşlemci" ? "%" + (x.Cpu / Seconds).ToString("0") : MainForm.Amount(m == "Disk" ? x.Disk : x.Memory)) + ")").ToArray());
        }
    }

    public class SlowLog
    {
        public const double CpuFull = 85, MemoryFull = 92, DiskFull = 90, Gap = 10, Least = 4;
        public const int Minutes = 10, Most = 200;

        class Tick { public DateTime Time; public double Seconds; public List<SlowUse> Uses; }
        readonly Queue<Tick> ticks = new Queue<Tick>();
        readonly List<SlowSpell> all = new List<SlowSpell>();
        SlowSpell open;

        /// Cok kisa siciramalar sayilmaz; en yenisi basta
        public List<SlowSpell> Spells() { return all.Where(x => x.Length >= Least).Reverse().ToList(); }

        /// cpu, memory, disk: yuzde (disk -1: okunamadi). uses: o andaki kullanim (Cpu yuzde, Disk bayt/sn)
        public void Add(DateTime now, double seconds, double cpu, double memory, double disk, List<SlowUse> uses)
        {
            if (seconds <= 0 || seconds > 60) return; // ilk olcum ya da uykudan donus
            List<SlowUse> mine = new List<SlowUse>();
            foreach (SlowUse x in uses) { SlowUse c = x.Copy(); c.Peak = x.Cpu; c.Cpu = x.Cpu * seconds; c.Disk = x.Disk * seconds; mine.Add(c); }
            ticks.Enqueue(new Tick { Time = now, Seconds = seconds, Uses = mine });
            while (ticks.Count > 0 && (now - ticks.Peek().Time).TotalMinutes > Minutes) ticks.Dequeue();

            bool c1 = cpu >= CpuFull, m1 = memory >= MemoryFull, d1 = disk >= DiskFull;
            if (!c1 && !m1 && !d1) return;
            DateTime from = now.AddSeconds(-seconds);
            if (open == null || (from - open.End).TotalSeconds > Gap)
            {
                open = new SlowSpell { Start = from };
                all.Add(open);
                if (all.Count > Most) all.RemoveAt(0);
            }
            open.End = now;
            open.Seconds += seconds;
            if (c1) open.CpuSeconds += seconds;
            if (m1) open.MemorySeconds += seconds;
            if (d1) open.DiskSeconds += seconds;
            open.CpuSum += cpu * seconds;
            open.DiskSum += Math.Max(0, disk) * seconds;
            open.MemoryPeak = Math.Max(open.MemoryPeak, memory);
            Merge(open.By, mine);
        }

        static void Merge(Dictionary<string, SlowUse> into, List<SlowUse> uses)
        {
            foreach (SlowUse x in uses)
            {
                SlowUse o;
                if (into.TryGetValue(x.Key, out o)) o.Add(x); else into[x.Key] = x.Copy();
            }
        }

        /// Son 10 dakikanin toplami; seconds: gercekten olculen sure
        public List<SlowUse> Programs(DateTime now, out double seconds)
        {
            Dictionary<string, SlowUse> by = new Dictionary<string, SlowUse>(StringComparer.OrdinalIgnoreCase);
            seconds = 0;
            foreach (Tick t in ticks)
            {
                if ((now - t.Time).TotalMinutes > Minutes) continue;
                seconds += t.Seconds;
                Merge(by, t.Uses);
            }
            return by.Values.ToList();
        }
    }

    /// Diskin mesguliyeti (yuzde): Gorev Yoneticisi'ndeki "etkin sure" gibi. Diske bir sey yazilmaz, yonetici istemez
    public class DiskBusy
    {
        readonly Dictionary<int, long[]> last = new Dictionary<int, long[]>();
        readonly byte[] data = new byte[128];

        /// En mesgul disk; ilk okumada ya da okunamazsa -1
        public double Read()
        {
            double most = -1;
            for (int i = 0; i < 8; i++)
                using (SafeFileHandle h = CreateFile(@"\\.\PhysicalDrive" + i, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    int got;
                    if (h.IsInvalid || !DeviceIoControl(h, 0x70020, IntPtr.Zero, 0, data, data.Length, out got, IntPtr.Zero) || got < 64) { last.Remove(i); continue; }
                    long idle = BitConverter.ToInt64(data, 32), time = BitConverter.ToInt64(data, 56); // DISK_PERFORMANCE: IdleTime, QueryTime
                    long[] old;
                    if (last.TryGetValue(i, out old) && time > old[1]) most = Math.Max(most, Math.Max(0, Math.Min(100, 100 - 100.0 * (idle - old[0]) / (time - old[1]))));
                    last[i] = new[] { idle, time };
                }
            return most;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, int share, IntPtr security, int how, int flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, int code, IntPtr give, int giveSize, byte[] take, int takeSize, out int got, IntPtr overlapped);
    }

    public partial class MainForm
    {
        readonly Grid spells = new Grid(0, true, "Başladı", 95, "Ne kadar", -95, "Ne zorlandı", 160, "En çok zorlayan", 420);
        readonly Grid slowPrograms = new Grid(1, true, "Program", 290, "İşlemci (ortalama)", -145, "En yüksek", -95, "Bellek (en çok)", -125, "Disk (toplam)", -115);
        readonly DiskBusy diskBusyMeter = new DiskBusy();
        readonly System.Windows.Forms.Timer slowTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        SlowLog slowLog = new SlowLog();
        Button slowGo;

        /// Testler sahte olcum ekler
        public SlowLog Slow { get { return slowLog; } set { slowLog = value; } }

        void SetupSlow()
        {
            spells.Sections = new[] { new Section("Son 10 dakika", Tone.Warn), new Section("Daha önce", Tone.Idle) };
            spells.Loose = true;
            spells.Empty = "✓ Bekçi açıldığından beri bilgisayar uzun süre zorlanmadı.";
            slowPrograms.Empty = "Ölçülüyor…";
            slowGo = Tool("Çalışan programlarda göster", ShowBlamed);
            AddTab(TabSlow, "Neden yavaşladı?", spells, slowGo);
            Stack(spells, slowPrograms, 50);
            // Iki listeden yalnizca birinde secim olsun: alttaki yazi son tiklanani anlatir
            spells.SelectedIndexChanged += delegate { if (spells.Selected != null) slowPrograms.SelectedItems.Clear(); };
            slowPrograms.SelectedIndexChanged += delegate { if (slowPrograms.Selected != null) spells.SelectedItems.Clear(); };
            slowTimer.Tick += delegate
            {
                if (InTray || WindowState != FormWindowState.Minimized) { slowTimer.Stop(); return; }
                running = sampler.Sample();
                RecordSlow();
            };
            Resize += delegate { slowTimer.Enabled = WindowState == FormWindowState.Minimized && Visible && !InTray; };
            FormClosed += delegate { slowTimer.Dispose(); };
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabSlow) ShowSlow(); };
        }

        /// Her olcumden sonra
        void RecordSlow()
        {
            double disk = diskBusyMeter.Read();
            HashSet<ProgramRow> big = new HashSet<ProgramRow>(running.OrderByDescending(x => x.Memory).Take(5));
            List<SlowUse> uses = new List<SlowUse>();
            foreach (ProgramRow r in running)
                if (r.CpuNow >= 1 || r.DiskNow >= 200 * 1024 || big.Contains(r)) uses.Add(new SlowUse { Key = r.Key, Name = Bare(r), Cpu = r.CpuNow, Disk = r.DiskNow, Memory = r.Memory });
            slowLog.Add(DateTime.Now, sampler.LastSeconds, sampler.TotalCpu, sampler.TotalMemory == 0 ? 0 : 100.0 * sampler.UsedMemory / sampler.TotalMemory, disk, uses);
        }

        static string Lasted(double seconds) { return seconds < 60 ? seconds.ToString("0") + " sn" : (int)(seconds / 60) + " dk" + ((int)seconds % 60 == 0 ? "" : " " + (int)seconds % 60 + " sn"); }

        static string Fullness(SlowSpell s)
        {
            return "işlemci %" + (s.CpuSum / s.Seconds).ToString("0") + ", bellek %" + s.MemoryPeak.ToString("0") + ", disk %" + (s.DiskSum / s.Seconds).ToString("0");
        }

        void ShowSlow()
        {
            DateTime now = DateTime.Now;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (SlowSpell s in slowLog.Spells())
                rows.Add(Grid.In((now - s.End).TotalMinutes <= SlowLog.Minutes ? 0 : 1, Grid.Row("y" + s.Start.Ticks, s, Cell(s.Start.Ticks, s.Start.ToString("HH:mm:ss")), Cell(s.Length, Lasted(s.Length)),
                    new Badge(s.What, s.Length >= 15 ? Tone.Bad : Tone.Warn), s.Blame())));
            spells.Show(rows);
            double seconds;
            List<SlowUse> used = slowLog.Programs(now, out seconds);
            rows = new List<ListViewItem>();
            foreach (SlowUse u in used)
            {
                double cpu = seconds == 0 ? 0 : u.Cpu / seconds;
                rows.Add(Grid.Row("p" + u.Key, u, u.Name, Cell(cpu, "%" + cpu.ToString("0.0")), Cell(u.Peak, "%" + u.Peak.ToString("0")), Cell(u.Memory, SizeText(u.Memory)), Cell(u.Disk, u.Disk < 1 << 20 ? "" : Amount(u.Disk))));
            }
            slowPrograms.Show(rows);
            Describe();
        }

        /// Secilen zorlanmanin (ya da alttaki programin) su an calisan satirina gider
        ProgramRow Blamed()
        {
            SlowSpell s = spells.Selected as SlowSpell;
            SlowUse u = slowPrograms.Selected as SlowUse;
            List<SlowUse> c = u != null ? new List<SlowUse> { u } : s != null ? s.Culprits() : new List<SlowUse>();
            foreach (SlowUse x in c) { ProgramRow r = running.Find(p => p.Key.Equals(x.Key, StringComparison.OrdinalIgnoreCase)); if (r != null) return r; }
            return null;
        }

        void ShowBlamed()
        {
            ProgramRow r = Blamed();
            if (r == null) return;
            if (!programs.Has(r.Key)) showMicrosoft.Checked = true; // Windows'un parcalari gizli olabilir
            SelectTab(TabPrograms);
            programs.SelectedItems.Clear();
            ListViewItem i = programs.Items[r.Key];
            if (i == null) { Say("\"" + Bare(r) + "\" çalışıyor ama arama ya da süzgeç yüzünden listede görünmüyor."); return; }
            i.Selected = true;
            i.EnsureVisible();
        }

        string SlowText()
        {
            slowGo.Enabled = Blamed() != null;
            SlowSpell s = spells.Selected as SlowSpell;
            SlowUse u = slowPrograms.Selected as SlowUse;
            if (s != null && u == null)
            {
                string m = s.Main;
                return s.Start.ToString("HH:mm:ss") + " – " + s.End.ToString("HH:mm:ss") + " arası " + Lasted(s.Length) + " zorlandı: " + s.What + " (" + Fullness(s) + "). En çok zorlayan: " + s.Blame() + ".\n" +
                    (m == "Bellek" ? "Bellek dolunca Windows diske taşır ve her şey yavaşlar: kullanmadığın büyük programları kapat."
                    : m == "Disk" ? "Disk tam meşgulken programlar geç açılır. Güncelleme ya da tarama ise bitmesini bekle; hangi dosyalar olduğunu \"Diskler\" > \"Disk etkinliği\" gösterir."
                    : "Bir program açılırken kısa süre normaldir. Sık tekrarlıyorsa o programı kapat ya da ayarlarına bak.");
            }
            if (u != null) return u.Name + ": alttaki liste, programların son 10 dakikadaki kullanımıdır.\n" + (Blamed() == null ? "Şu an çalışmıyor." : "Şu an çalışıyor; düğmeyle yerine gidebilirsin.");
            return "Takılma olunca buraya bak: üstte ne zaman ve neyin zorlandığı, altta son 10 dakikada kimin ne kadar kullandığı yazar.\n" +
                "Yalnızca Bekçi açıkken kaydeder; görev çubuğuna küçültsen de sürer (oyundayken gibi), saatin yanındayken durur. Kayıt bellekte tutulur, Bekçi kapanınca silinir.";
        }
    }
}