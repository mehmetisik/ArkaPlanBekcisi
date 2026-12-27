// 2.36: Ağ > "İnternet kesintileri". YALNIZCA kullanici "Kaydı başlat"a basinca calisir; Bekci acilinca kendiliginden baslamaz.
// 5 saniyede bir modeme ve 1.1.1.1'e ping gider, baska adrese gidilmez. Saatin yanina kuculunce ve Bekci kapaninca durur (kullanici gormeden calismasin).
// Kesintiler "kesintiler.txt"de durur: internet saglayicisina gosterilebilsin.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    /// Bir olcum. Ms -1: yanit yok
    public class LineState
    {
        public bool Connected;
        public long Modem = -1, Internet = -1;

        /// Testler sahtesini koyar
        public static Func<LineState> Read = Real;

        static LineState Real()
        {
            NetworkInterface n = Net.Access.Current();
            if (n == null) return new LineState();
            LineState s = new LineState { Connected = true };
            GatewayIPAddressInformation g = n.GetIPProperties().GatewayAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork && !x.Address.Equals(IPAddress.Any));
            if (g != null) s.Modem = Net.Access.Ping(g.Address);
            s.Internet = Net.Access.Ping(Net.Internet);
            return s;
        }
    }

    public class Outage
    {
        public const string Provider = "saglayici", Modem = "modem", Cable = "kablo", Unknown = "belirsiz";
        public DateTime Start, End;
        public bool Slow;
        public string Where = Unknown;
        public long Ms;             // yavassa: en yuksek ortanca gecikme
        internal readonly Dictionary<string, int> Votes = new Dictionary<string, int>();

        public double Seconds { get { return Math.Max(0, (End - Start).TotalSeconds); } }
        public string What { get { return Slow ? "Yavaşladı" : "Kesildi"; } }
        public string WhereText
        {
            get
            {
                return Where == Provider ? "İnternet sağlayıcısı" : Where == Modem ? (Slow ? "Ev ağı (Wi-Fi ya da modem)" : "Modem ya da Wi-Fi") : Where == Cable ? "Bu bilgisayarın bağlantısı" : "Belli değil";
            }
        }

        internal void Vote(string where)
        {
            int n;
            Votes.TryGetValue(where, out n);
            Votes[where] = n + 1;
            Where = Votes.OrderByDescending(x => x.Value).First().Key;
        }

        const string Format = "yyyy-MM-dd HH:mm:ss";
        public string Line { get { return string.Join("\t", Start.ToString(Format, CultureInfo.InvariantCulture), End.ToString(Format, CultureInfo.InvariantCulture), Slow ? "yavas" : "kesik", Where, Ms.ToString(CultureInfo.InvariantCulture)); } }

        public static Outage Parse(string line)
        {
            string[] p = line.Split('\t');
            DateTime a, b;
            long ms;
            if (p.Length != 5 || !DateTime.TryParseExact(p[0], Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out a) || !DateTime.TryParseExact(p[1], Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out b) || !long.TryParse(p[4], out ms)) return null;
            return new Outage { Start = a, End = b, Slow = p[2] == "yavas", Where = p[3], Ms = ms };
        }
    }

    /// Olcumlerden kesinti cikarir; pencereye bagli degildir
    public class OutageLog
    {
        public const int SlowMs = 150, HomeMs = 50, Window = 12, Most = 500;
        const double Rejoin = 30, Sleep = 45;
        public readonly List<Outage> All = new List<Outage>(); // eskiden yeniye
        public Outage Open;
        public LineState Now;
        public double Watched;      // bu kayitta gercekten olculen saniye
        public bool Changed;        // dosyaya yazilacak bir sey var
        readonly Queue<LineState> recent = new Queue<LineState>();
        DateTime last, firstFail;
        int fails;
        bool modemSeen;             // bazi modemler ping'e hic yanit vermez

        public void Begin() { Watched = 0; last = DateTime.MinValue; fails = 0; recent.Clear(); Now = null; Open = null; }

        public void End() { if (Open != null) { Open = null; Changed = true; } }

        string Blame(LineState s) { return !s.Connected ? Outage.Cable : s.Modem >= 0 ? Outage.Provider : modemSeen ? Outage.Modem : Outage.Unknown; }

        void Start(DateTime from, DateTime now, bool slow)
        {
            End();
            Outage before = All.LastOrDefault();
            // Kisa bir duzelmeden sonra suren ayni kesinti tek satirdir
            if (before != null && before.Slow == slow && from >= before.End && (from - before.End).TotalSeconds <= Rejoin) Open = before;
            else
            {
                Open = new Outage { Start = from, Slow = slow };
                All.Add(Open);
                if (All.Count > Most) All.RemoveAt(0);
            }
            Open.End = now;
            Changed = true;
        }

        public void Add(DateTime now, LineState s)
        {
            Now = s;
            double gap = last == DateTime.MinValue ? 0 : (now - last).TotalSeconds;
            if (gap < 0 || gap > Sleep) { End(); fails = 0; recent.Clear(); } // bilgisayar uyumus: o sure bilinmiyor
            else Watched += gap;
            last = now;
            modemSeen |= s.Modem >= 0;

            if (!s.Connected || s.Internet < 0)
            {
                if (++fails == 1) firstFail = now;
                recent.Enqueue(s);
                while (recent.Count > Window) recent.Dequeue();
                if (fails < 2) return; // tek kayip ping kesinti degildir
                if (Open == null || Open.Slow) Start(firstFail, now, false);
                Open.End = now;
                Open.Vote(Blame(s));
                return;
            }
            fails = 0;
            if (Open != null && !Open.Slow) { Open.End = now; End(); recent.Clear(); }
            recent.Enqueue(s);
            while (recent.Count > Window) recent.Dequeue();
            if (recent.Count < 6) return;

            List<long> net = recent.Where(x => x.Internet >= 0).Select(x => x.Internet).OrderBy(x => x).ToList(), home = recent.Where(x => x.Modem >= 0).Select(x => x.Modem).OrderBy(x => x).ToList();
            long middle = net[net.Count / 2];
            bool slow = middle >= SlowMs || recent.Count - net.Count >= recent.Count / 4.0;
            if (!slow) { if (Open != null) { Open.End = now; End(); } return; }
            if (Open == null) Start(now, now, true);
            Open.End = now;
            Open.Ms = Math.Max(Open.Ms, middle);
            Open.Vote(!modemSeen ? Outage.Unknown : home.Count == 0 || home[home.Count / 2] >= HomeMs || recent.Count - home.Count >= recent.Count / 4.0 ? Outage.Modem : Outage.Provider);
        }

        public void Load(string file)
        {
            try { if (File.Exists(file)) All.AddRange(File.ReadAllLines(file, Encoding.UTF8).Select(Outage.Parse).Where(x => x != null)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Save(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, All.Select(x => x.Line).ToArray(), Encoding.UTF8);
            Changed = false;
        }
    }

    public partial class MainForm
    {
        readonly Grid outages = new Grid(0, true, "Başladı", 140, "Bitti", 90, "Ne kadar", -100, "Ne oldu", 110, "Sorun nerede", 330);
        readonly OutageLog outageLog = new OutageLog();
        readonly System.Windows.Forms.Timer outageTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        Button outStart, outCopy, outClear;
        string outageFile;
        bool outageAsking;
        int outageRound;            // eski kayittan geciken yanit yenisine karismasin

        public bool OutageOn { get { return outageTimer.Enabled; } }
        public OutageLog Outages { get { return outageLog; } }

        void SetupOutages(string folder)
        {
            outageFile = Path.Combine(folder, "kesintiler.txt");
            outageLog.Load(outageFile);
            outages.Sections = new[] { new Section("Şu an sürüyor", Tone.Bad), new Section("Bugün", Tone.Warn), new Section("Daha önce", Tone.Idle) };
            outages.Empty = "Henüz kayıtlı bir kesinti yok.";
            outStart = Tool("Kaydı başlat", () => { if (OutageOn) StopOutages(); else StartOutages(); });
            outCopy = Tool("Listeyi kopyala", () => Copy(OutageReport()));
            outClear = Tool("Listeyi temizle", ClearOutages);
            AddTab(TabOutage, "İnternet kesintileri", outages, outStart, outCopy, outClear);
            outageTimer.Tick += delegate { MeasureOutage(); };
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabOutage) ShowOutages(); };
            FormClosed += delegate { StopOutages(); outageTimer.Dispose(); };
        }

        void StartOutages()
        {
            outageLog.Begin();
            outageRound++;
            outageAsking = false;
            outageTimer.Start();
            MeasureOutage();
            ShowOutages();
        }

        void StopOutages()
        {
            if (!OutageOn) return;
            outageTimer.Stop();
            outageRound++;
            outageLog.End();
            if (outageLog.Changed) Try(() => outageLog.Save(outageFile));
            ShowOutages();
        }

        void MeasureOutage()
        {
            if (outageAsking) return;
            outageAsking = true;
            int round = outageRound;
            ThreadPool.QueueUserWorkItem(delegate
            {
                LineState s;
                try { s = LineState.Read(); }
                catch (Exception x) { if (!(x is NetworkInformationException) && !(x is InvalidOperationException) && !(x is SocketException)) throw; s = new LineState(); }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed || round != outageRound) return;
                        outageAsking = false;
                        outageLog.Add(DateTime.Now, s);
                        // Dosya yazilamazsa kayit bellekte surer; her 5 saniyede bir soru cikmasin
                        if (outageLog.Changed)
                            try { outageLog.Save(outageFile); }
                            catch (IOException) { }
                            catch (UnauthorizedAccessException) { }
                        if (tabs.SelectedIndex == TabOutage && WindowState != FormWindowState.Minimized) ShowOutages();
                    }));
                }
                catch (InvalidOperationException) { } // pencere kapanmis
            });
        }

        void ClearOutages()
        {
            if (outageLog.All.Count == 0 || !Ask("Kayıtlı " + outageLog.All.Count + " kesinti listeden silinsin mi? Geri getirilemez.")) return;
            outageLog.All.Clear();
            outageLog.Open = null;
            Try(() => outageLog.Save(outageFile));
            ShowOutages();
        }

        void ShowOutages()
        {
            if (outStart == null || IsDisposed) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Outage o in outageLog.All)
            {
                bool open = o == outageLog.Open;
                rows.Add(Grid.In(open ? 0 : o.End.Date == DateTime.Today ? 1 : 2, Grid.Row("k" + o.Start.Ticks + o.Slow, o, Cell(o.Start.Ticks, o.Start.ToString("dd.MM.yyyy HH:mm")), open ? "sürüyor" : o.End.ToString("HH:mm"), Cell(o.Seconds, Lasted(o.Seconds)),
                    new Badge(o.What, o.Slow ? Tone.Warn : Tone.Bad), o.WhereText)));
            }
            outages.Show(rows);
            Describe();
        }

        /// Saglayiciya okunacak ya da gonderilecek liste; ad, IP ve MAC yazmaz
        public string OutageReport()
        {
            StringBuilder b = new StringBuilder("İnternet kesintileri (" + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + " itibarıyla)\r\n");
            foreach (Outage o in outageLog.All.AsEnumerable().Reverse())
                b.AppendLine(o.Start.ToString("dd.MM.yyyy HH:mm:ss") + " – " + o.End.ToString("HH:mm:ss") + "  " + Lasted(o.Seconds) + "  " + o.What + (o.Slow && o.Ms > 0 ? " (gecikme " + o.Ms + " ms)" : "") + "  Sorun: " + o.WhereText);
            return b.ToString();
        }

        static string OutageWhy(Outage o)
        {
            switch (o.Where)
            {
                case Outage.Provider: return "Modem yanıt veriyordu ama internete " + (o.Slow ? "yavaş çıkılıyordu" : "çıkılamıyordu") + ": sorun büyük olasılıkla internet sağlayıcında. " + (o.Slow ? "O sırada büyük bir şey indiriyorsan ondan da olabilir." : "Ararken bu saatleri söyle.");
                case Outage.Modem: return o.Slow ? "Modeme giden yol da yavaştı: Wi-Fi zayıf olabilir. Modeme yaklaş ya da kabloyla bağlan." : "Modem de yanıt vermedi: modem kapanmış, yeniden başlamış ya da Wi-Fi kopmuş olabilir.";
                case Outage.Cable: return "Bu bilgisayar o sırada hiçbir ağa bağlı değildi: kablo çıkmış ya da Wi-Fi kopmuş.";
                default: return "Modemin ping'e hiç yanıt vermediği için sorunun modemde mi, sağlayıcıda mı olduğu ayırt edilemedi.";
            }
        }

        string OutageText()
        {
            outStart.Text = OutageOn ? "Kaydı durdur" : "Kaydı başlat";
            outCopy.Enabled = outClear.Enabled = outageLog.All.Count > 0;
            Outage o = outages.Selected as Outage;
            string head = "";
            if (OutageOn)
            {
                LineState s = outageLog.Now;
                head = s == null ? "● Kayıt açık, ilk ölçüm yapılıyor…" : "● Kayıt açık (" + Lasted(outageLog.Watched) + " izlendi). Şu an modem: " + (s.Modem < 0 ? "yanıt yok" : s.Modem + " ms") + ", internet: " + (!s.Connected ? "bağlı değil" : s.Internet < 0 ? "yanıt yok" : s.Internet + " ms") + ".";
                head += "\n";
            }
            if (o != null) return head + o.Start.ToString("dd.MM.yyyy HH:mm:ss") + " – " + o.End.ToString("HH:mm:ss") + " arası " + Lasted(o.Seconds) + " " + (o.Slow ? "yavaşladı" + (o.Ms > 0 ? " (gecikme " + o.Ms + " ms)" : "") : "kesildi") + ".\n" + OutageWhy(o);
            return head + (OutageOn ? "Bekçi'yi görev çubuğuna küçültsen de sürer. Saatin yanına küçültünce, kapatınca ya da \"Kaydı durdur\" deyince durur."
                : "\"Kaydı başlat\"a basınca internetin ne zaman kesildiği ya da yavaşladığı ve sorunun modemde mi, sağlayıcıda mı olduğu yazılır. Sen başlatmadan çalışmaz.\nKayıt açıkken 5 saniyede bir modemine ve 1.1.1.1'e küçük bir ping gider; başka bir şey gönderilmez.");
        }
    }
}