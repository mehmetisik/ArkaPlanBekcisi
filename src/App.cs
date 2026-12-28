using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Arka Plan Bekçisi")]
[assembly: AssemblyProduct("Arka Plan Bekçisi")]
[assembly: AssemblyVersion("2.43.0.0")]

namespace ArkaPlanBekcisi
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);

        [STAThread]
        static void Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == "/denetle") { Watch.Run(); return; }
            Mutex one = null;
            bool mine = false;
            try
            {
                one = new Mutex(false, "ArkaPlanBekcisi_TekOrnek");
                // Yonetici olarak yeniden acilirken eski pencerenin kapanmasini bekler
                try { mine = one.WaitOne(args.Length > 0 && args[0] == "/yeniden" ? 8000 : 0); }
                catch (AbandonedMutexException) { mine = true; }
            }
            catch (UnauthorizedAccessException) { } // yonetici olarak acik kopya var
            if (!mine)
            {
                if (args.Length > 0 && args[0] == AutoStart.Option) return; // zaten calisiyor; pencereyi one cikarma
                IntPtr h = FindWindow(null, MainForm.Title);
                if (h == IntPtr.Zero) h = FindWindow(null, MainForm.Title + MainForm.AdminSuffix);
                if (h != IntPtr.Zero) MainForm.Wake(h, args.Length > 0 && args[0] == "/guvenlik");
                return;
            }
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ArkaPlanBekcisi", "degisiklikler.txt");
            bool restored = Yedek.Sync();
            AutoStart.Refresh();
            Theme.Load(Path.Combine(Path.GetDirectoryName(file), "tema.txt"));
            using (MainForm f = new MainForm(new WindowsStore(), file))
            {
                if (restored) f.Shown += delegate { Dialog.Ask(f, "Programın ayar klasörü eksikti. Kapattıklarının asıl değerleri ve favorilerin yedekten geri getirildi.", MainForm.Title, false); };
                if (args.Length > 0 && args[0] == "/guvenlik") f.SelectTab(MainForm.TabSecurity);
                if (args.Length > 0 && args[0] == AutoStart.Option) f.StartInTray();
                Application.Run(f);
            }
            one.ReleaseMutex();
            one.Dispose();
        }
    }

    /// Titremeyen, tiklanan sutuna gore siralanan liste
    public class Grid : ListView
    {
        int column;
        readonly int stretch;   // en genis sutun, kalan yeri doldurur
        readonly int least;
        float scale = 1;
        bool descending;

        public Grid(int sortColumn, bool desc, params object[] columns)
        {
            column = sortColumn; descending = desc;
            View = View.Details; FullRowSelect = true; HideSelection = false; MultiSelect = false; DoubleBuffered = true;
            ShowItemToolTips = true; Dock = DockStyle.Fill;
            for (int i = 0; i < columns.Length; i += 2)
                Columns.Add((string)columns[i], Math.Abs((int)columns[i + 1]), (int)columns[i + 1] < 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            ColumnClick += (o, e) =>
            {
                if (e.Column == column) descending = !descending;
                else { column = e.Column; descending = Columns[column].TextAlign == HorizontalAlignment.Right; }
                Reorder();
                Invalidate(true);
            };
            for (int i = 1; i < Columns.Count; i++) if (Columns[i].Width > Columns[stretch].Width) stretch = i;
            least = Columns[stretch].Width * 6 / 10;
            OwnerDraw = true;
            BorderStyle = BorderStyle.None;
            DrawItem += PaintSection;
            DrawColumnHeader += PaintHeader;
            DrawSubItem += PaintCell;
        }

        // ---- Cizim: iki temada da ayni gorunsun ----
        void PaintHeader(object o, DrawListViewColumnHeaderEventArgs e)
        {
            Palette p = Theme.Now;
            using (SolidBrush b = new SolidBrush(p.Header)) e.Graphics.FillRectangle(b, e.Bounds);
            using (Pen line = new Pen(p.Border))
            {
                e.Graphics.DrawLine(line, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                e.Graphics.DrawLine(line, e.Bounds.Right - 1, e.Bounds.Y + 5, e.Bounds.Right - 1, e.Bounds.Bottom - 6);
            }
            bool sorted = e.ColumnIndex == column;
            TextRenderer.DrawText(e.Graphics, e.Header.Text + (sorted ? (descending ? " ▾" : " ▴") : ""), Font, Inner(e.Bounds), sorted ? p.Accent : p.Muted, Flags(e.Header));
        }

        void PaintSection(object o, DrawListViewItemEventArgs e)
        {
            Section s = ((Line)e.Item).Head;
            if (s == null) return; // normal satiri PaintCell boyar
            Palette p = Theme.Now;
            Rectangle r = new Rectangle(0, e.Bounds.Y, Math.Max(e.Bounds.Right, ClientSize.Width), e.Bounds.Height);
            using (SolidBrush b = new SolidBrush(p.Back)) e.Graphics.FillRectangle(b, r);
            using (SolidBrush b = new SolidBrush(Badge.Mark(s.Tone))) e.Graphics.FillRectangle(b, 0, r.Y + 4, Math.Max(4, r.Height / 7), r.Height - 8);
            using (Pen line = new Pen(e.Item.Selected ? p.Accent : p.Border)) e.Graphics.DrawLine(line, 0, r.Bottom - 1, r.Right, r.Bottom - 1);
            if (strong == null) strong = new Font(Font, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, e.Item.Text, strong, new Rectangle(r.Height / 2, r.Y, ClientSize.Width - r.Height / 2, r.Height), p.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        Font strong;
        List<ListViewItem> rowsNow = new List<ListViewItem>();
        readonly HashSet<int> closed = new HashSet<int>();

        /// Onem sirasina gore bolumler; satirin Rank degeri buradaki sirasidir
        public Section[] Sections;
        // Arama: buyuk/kucuk harf ve Turkce harf ayrimi yapmaz ("guncelle" = "Güncelle", "intel" = "Intel")
        string filter = "";
        public int Hits;                // aramaya uyan satir sayisi; arama yoksa 0
        public Func<string> NoMatch;
        public string Filter { set { string f = Plainly(value.Trim()); if (f == filter) return; filter = f; Show(rowsNow); Invalidate(); } }
        public bool Has(string name) { return rowsNow.Exists(r => r.Name == name && (Sift == null || Sift.Passes(r.Tag))); }
        /// Sag tiktaki suzgec (Suzgec.cs); null: bu listede yok
        public Sift Sift;
        public void Again() { Show(rowsNow); Invalidate(); }

        public static string Plainly(string s)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder(s.Length);
            foreach (char c in s.Normalize(System.Text.NormalizationForm.FormD))
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) b.Append(c == 'ı' ? 'i' : char.ToLowerInvariant(c));
            return b.ToString();
        }

        bool Matches(ListViewItem r)
        {
            foreach (ListViewItem.ListViewSubItem s in r.SubItems) if (Plainly(s.Text).Contains(filter)) return true;
            return false;
        }

        /// Tek bolum doluysa baslik gosterme
        public bool Loose;
        /// Bolum kapali baslasin (basligina tiklayinca acilir)
        public void Fold(int rank) { closed.Add(rank); }

        public static ListViewItem In(int rank, ListViewItem row) { ((Line)row).Rank = rank; return row; }

        void Toggle(Line head)
        {
            if (filter != "") return; // aramada butun bolumler acik
            if (!closed.Remove(head.Rank)) closed.Add(head.Rank);
            head.Selected = false;
            Show(rowsNow);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Line l = GetItemAt(e.X, e.Y) as Line;
            // Windows tiklamayi isledikten sonra: satirlar parmagin altindan kaymasin
            if (l != null && l.Head != null && e.Button == MouseButtons.Left) BeginInvoke(new Action(() => { if (!IsDisposed && Items.Contains(l)) Toggle(l); }));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            Line l = SelectedItems.Count == 0 ? null : SelectedItems[0] as Line;
            if (l != null && l.Head != null && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) { Toggle(l); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        /// Basliklari ekler, kapatilmis bolumlerin satirlarini cikarir
        List<ListViewItem> Arrange(List<ListViewItem> rows)
        {
            if (Sections == null) return rows;
            int[] count = new int[Sections.Length];
            foreach (Line l in rows) count[l.Rank]++;
            if (Loose && Array.FindAll(count, n => n > 0).Length < 2) return rows;
            List<ListViewItem> all = rows.FindAll(l => filter != "" || !closed.Contains(((Line)l).Rank));
            for (int i = 0; i < count.Length; i++)
                if (count[i] > 0) all.Add(new Line { Name = "#" + i, Rank = i, Head = Sections[i], BackColor = Theme.Now.Back, Text = (filter == "" && closed.Contains(i) ? "▸ " : "▾ ") + Sections[i].Title + "  (" + count[i] + ")" });
            return all;
        }

        /// Durum sutunu adin hemen yaninda dursun; satirdaki sirasi degismez
        public Grid Near(string title)
        {
            foreach (ColumnHeader c in Columns) if (c.Text == title) { c.DisplayIndex = 1; break; }
            return this;
        }

        void PaintCell(object o, DrawListViewSubItemEventArgs e)
        {
            if (((Line)e.Item).Head != null) return;
            Palette p = Theme.Now;
            Rectangle r = e.Bounds;
            if (e.ColumnIndex == 0) r.Width = Columns[0].Width; // Windows ilk hucre icin butun satiri verir
            Color back = e.Item.Selected ? p.Select : e.Item.BackColor;
            using (SolidBrush b = new SolidBrush(back)) e.Graphics.FillRectangle(b, r);
            using (Pen line = new Pen(Theme.Blend(back, p.Border))) e.Graphics.DrawLine(line, r.X, r.Bottom - 1, r.Right, r.Bottom - 1);
            Badge badge = e.SubItem.Tag as Badge;
            if (badge != null) { badge.Draw(e.Graphics, Inner(r), Font); return; }
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Font, Inner(r), !e.Item.Selected && e.Item.BackColor == p.Off ? p.Muted : p.Text, Flags(Columns[e.ColumnIndex]));
        }

        static Rectangle Inner(Rectangle r) { return new Rectangle(r.X + 5, r.Y, Math.Max(0, r.Width - 10), r.Height); }
        static TextFormatFlags Flags(ColumnHeader c) { return (c.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine; }

        void Fit()
        {
            int other = SystemInformation.VerticalScrollBarWidth;
            foreach (ColumnHeader c in Columns) if (c.Index != stretch) other += c.Width;
            int want = Math.Max((int)(least * scale), Width - other);
            if (Columns[stretch].Width != want) Columns[stretch].Width = want;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated) { Fit(); NoSpareBar(); BeginInvoke(new Action(NoSpareBar)); } } // dikey cubuk sonradan gelince Windows yatayi yeniden ekliyor

        [DllImport("user32.dll")] static extern bool ShowScrollBar(IntPtr h, int bar, bool show);
        /// Pencere daralinca Windows, sutunlar yeniden sigdigi halde yatay cubugu birakiyor (2.36)
        void NoSpareBar()
        {
            if (IsDisposed || !IsHandleCreated) return;
            int all = 0;
            foreach (ColumnHeader c in Columns) all += c.Width;
            if (all <= ClientSize.Width) ShowScrollBar(Handle, 0, false);
        }

        void RowHeight()
        {
            ImageList old = SmallImageList;
            Size want = new Size(1, Math.Min(256, Font.Height * 16 / 10));
            if (old != null && old.ImageSize == want) return;
            SmallImageList = new ImageList { ImageSize = want };
            if (old != null) old.Dispose();
        }

        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (strong != null) { strong.Dispose(); strong = null; } if (IsHandleCreated) RowHeight(); }

        public string Empty = "Burada gösterilecek bir şey yok.";

        /// Son satirin altini biz boyariz: Windows oraya sutun cizgileri ciziyor
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F) return;
            int top = Items.Count == 0 ? Theme.HeaderHeight(this) : Items[Items.Count - 1].Bounds.Bottom;
            if (top >= ClientSize.Height) return;
            using (Graphics g = Graphics.FromHwnd(Handle))
            using (SolidBrush b = new SolidBrush(Theme.Now.Surface))
            {
                g.FillRectangle(b, 0, top, ClientSize.Width, ClientSize.Height - top);
                if (Items.Count == 0) TextRenderer.DrawText(g, filter != "" && NoMatch != null ? NoMatch() : Sift != null && Sift.On && rowsNow.Count > 0 ? "Süzgece uyan satır yok. \"Süzgeç…\" ile kaldırabilirsin." : Empty, Font, new Rectangle(0, top, ClientSize.Width, ClientSize.Height - top), Theme.Now.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        public void Recolor()
        {
            if (!IsHandleCreated) return;
            Theme.Scrollbars(this);
            Theme.Header(this);
        }

        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            base.ScaleControl(factor, specified);
            scale *= factor.Width;
            foreach (ColumnHeader c in Columns) c.Width = (int)(c.Width * factor.Width);
        }

        // Acilmamis sekmenin listesi pencere olusana kadar siralanamaz
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Satir yuksekligi yalnizca resim boyuyla ayarlanabiliyor
            RowHeight();
            Reorder();
            Fit();
            Recolor();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && SmallImageList != null) SmallImageList.Dispose();
            if (disposing && strong != null) strong.Dispose();
            base.Dispose(disposing);
        }

        public object Selected { get { return SelectedItems.Count == 0 ? null : SelectedItems[0].Tag; } }

        public void Reorder() { ListViewItemSorter = new Order { Column = column, Descending = descending }; ListViewItemSorter = null; }

        /// Var olan satirlari gunceller; secim ve kaydirma yeri bozulmaz
        public void Show(List<ListViewItem> rows)
        {
            rowsNow = rows;
            if (Sift != null && Sift.On) rows = rows.FindAll(r => Sift.Passes(r.Tag));
            if (filter != "") rows = rows.FindAll(Matches);
            Hits = filter == "" ? 0 : rows.Count;
            rows = Arrange(rows);
            BeginUpdate();
            // Items[ad] butun listeyi tek tek arar: 2000 satirda pencere saniyelerce donuyordu (2.29'da duzeldi)
            ListViewItem[] was = new ListViewItem[Items.Count];
            Items.CopyTo(was, 0);
            Dictionary<string, ListViewItem> have = new Dictionary<string, ListViewItem>();
            foreach (ListViewItem x in was) have[x.Name] = x;
            HashSet<string> keep = new HashSet<string>();
            List<ListViewItem> fresh = new List<ListViewItem>();
            foreach (ListViewItem n in rows)
            {
                keep.Add(n.Name);
                ListViewItem old;
                if (!have.TryGetValue(n.Name, out old)) { have[n.Name] = n; fresh.Add(n); continue; }
                old.Tag = n.Tag;
                ((Line)old).Rank = ((Line)n).Rank;
                if (old.BackColor != n.BackColor) old.BackColor = n.BackColor;
                for (int i = 0; i < n.SubItems.Count; i++)
                {
                    old.SubItems[i].Tag = n.SubItems[i].Tag; // once etiket: yazi degisince yeniden cizilir
                    if (old.SubItems[i].Text != n.SubItems[i].Text) old.SubItems[i].Text = n.SubItems[i].Text;
                }
            }
            for (int i = was.Length - 1; i >= 0; i--) if (!keep.Contains(was[i].Name)) Items.RemoveAt(i);
            if (fresh.Count > 0) Items.AddRange(fresh.ToArray());
            Reorder();
            EndUpdate();
        }

        public static ListViewItem Row(string key, object tag, params object[] cells)
        {
            ListViewItem r = new Line { Name = key, Tag = tag, BackColor = Theme.Now.Surface };
            for (int i = 0; i < cells.Length; i++)
            {
                // Sayi ise yaninda gosterilecek yazisiyla gelir: siralama sayiya gore yapilir
                KeyValuePair<double, string>? n = cells[i] as KeyValuePair<double, string>?;
                ListViewItem.ListViewSubItem s = i == 0 ? r.SubItems[0] : r.SubItems.Add("");
                Badge b = cells[i] as Badge;
                s.Text = b != null ? b.Text : n.HasValue ? n.Value.Value : (string)cells[i];
                s.Tag = b != null ? b : n.HasValue ? (object)n.Value.Key : null;
            }
            return r;
        }

        class Order : System.Collections.IComparer
        {
            public int Column;
            public bool Descending;
            public int Compare(object a, object b)
            {
                Line x = (Line)a, y = (Line)b;
                // Bolumler her zaman onem sirasinda; siralama bolumun icinde
                if (x.Rank != y.Rank) return x.Rank.CompareTo(y.Rank);
                if (x.Head != null || y.Head != null) return x.Head != null && y.Head != null ? 0 : x.Head != null ? -1 : 1;
                ListViewItem.ListViewSubItem p = x.SubItems[Column], q = y.SubItems[Column];
                double? m = Number(p.Tag), k = Number(q.Tag);
                int c = m.HasValue && k.HasValue ? m.Value.CompareTo(k.Value) : string.Compare(p.Text, q.Text, StringComparison.CurrentCultureIgnoreCase);
                if (Descending) c = -c;
                return c != 0 ? c : string.CompareOrdinal(x.Name, y.Name);
            }

            static double? Number(object tag) { Badge b = tag as Badge; return b != null ? b.Order : tag is double ? (double?)tag : null; }
        }
    }

    public partial class MainForm : Form
    {
        public const string Title = "Arka Plan Bekçisi", AdminSuffix = " (yönetici)";
        static Color Busy { get { return Theme.Now.Busy; } }
        static Color Heavy { get { return Theme.Now.Heavy; } }
        static Color Off { get { return Theme.Now.Off; } }
        static Color Plain { get { return Theme.Now.Surface; } }

        readonly WindowsStore store;
        readonly ChangeLog log;
        readonly Sampler sampler = new Sampler();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 2000 };
        readonly Label note = new Label { Tag = "soluk", AutoEllipsis = true, UseMnemonic = false };
        readonly Meter cpu = new Meter { Text = "İşlemci" }, memory = new Meter { Text = "Bellek" };
        // Uzak bilgisayara bagliyken ust seritte ikinci satir (UzakIzle.cs ShowRemoteMeters)
        readonly Meter remoteCpu = new Meter { Remote = true, Visible = false, Cursor = Cursors.Hand }, remoteMemory = new Meter { Remote = true, Visible = false, Cursor = Cursors.Hand };
        TableLayoutPanel meters;
        readonly Button theme;
        readonly string themeFile;
        readonly CheckBox showMicrosoft = new CheckBox();
        readonly Pages tabs = new Pages(212) { Dock = DockStyle.Fill, Margin = new Padding(0) };
        public const int TabPrograms = 0, TabNetwork = 1, TabStartup = 2, TabTasks = 3, TabServices = 4, TabLight = 5, TabExtensions = 6, TabRemote = 7, TabSecurity = 8, TabGuard = 9, TabChanges = 10, TabUndo = 11, TabTools = 12, TabMachine = 13, TabCrashes = 14, TabDevices = 15, TabPorts = 16, TabTraffic = 17,
            TabInstalled = 18, TabBoot = 19, TabHosts = 20, TabAppCrashes = 21, TabDiskHealth = 22, TabDiskSpace = 23, TabDrivers = 24, TabUpdates = 25,
            TabCamera = 26, TabUsb = 27, TabSleep = 28, TabWinUpdates = 29, // 2.14
            TabDefender = 30, TabAccounts = 31, TabShares = 32, TabCerts = 33, // 2.15
            TabDiskIo = 34, // 2.18
            TabWatch = 35, TabWatchNet = 36, TabWatchDisk = 37, // 2.20 uzak izleme
            TabAudit = 38, // 2.22
            TabPlaces = 39, TabSuspect = 40, // 2.23
            TabWatchState = 41, // 2.24
            TabPhone = 42, TabPhoneApps = 43, // 2.30
            TabHome = 44, TabSlow = 45, TabGame = 46, // 2.35
            TabOutage = 47; // 2.36
        readonly Label[] details = new Label[48];
        readonly Grid extensions = new Grid(2, true, "Eklenti", 230, "Tarayıcı", 90, "Gücü", 95, "Yapabildikleri", 380, "Kaynak", 170, "Durum", 90);
        readonly Grid remote = new Grid(1, false, "Yol", 330, "Durum", 160, "Tür", 160, "Yayıncı", 200);
        readonly Queue<Action> slow = new Queue<Action>();
        bool slowBusy, askedReopened;
        readonly string leaveFile;
        readonly Grid programs = new Grid(3, true, "Program", 230, "Yayıncı", 170, "İşlemci", -70, "Ortalama", -95, "Bellek", -90, "Disk", -105, "Zorladığı", 90, "Öneri", 110);
        readonly Grid network = new Grid(2, true, "İnternet kullanan", 240, "Yayıncı", 180, "İndirme", -95, "Yükleme", -95, "İndirilen", -95, "Yüklenen", -95, "Bağlantı", -90, "Açık port", 90);
        readonly Grid connections = new Grid(0, false, "Program", 190, "Tür", 45, "Karşı adres", 180, "Karşı port", -95, "Ne için", 170, "Yerel port", -95, "Durum", 110, "Erişim", 165);
        List<NetRow> netRows = new List<NetRow>();
        readonly Grid tasks = new Grid(0, false, "Görev", 240, "Yayıncı", 160, "Ne zaman çalışır", 190, "Son çalışma", 125, "Durum", 120, "Öneri", 100);
        readonly NetworkMonitor monitor = new NetworkMonitor();
        readonly Stopwatch netClock = new Stopwatch();
        NetworkTotals netTotals = new NetworkTotals();
        long[] netBefore;
        int netError;
        string netSummary = "Ölçülüyor…";
        readonly Grid startup = new Grid(0, false, "Ad", 260, "Yayıncı", 190, "Tür", 150, "Durum", 120, "Öneri", 120);
        readonly Grid services = new Grid(0, false, "Servis", 300, "Yayıncı", 190, "Şu an", 90, "Başlama", 150, "Öneri", 120);
        readonly Grid light = new Grid(0, false, "Ayar", 330, "Tür", 130, "Durum", 150, "Kazancı", 130, "Öneri", 110, "Yönetici izni", 100);
        readonly Grid security = new Grid(0, true, "Durum", 135, "Ad", 180, "Tür", 135, "Yayıncı", 130, "Neden", 330, "Şu an", 95, "Fark edildi", 120);
        readonly Baseline baseline;
        List<Finding> findings = new List<Finding>();
        bool alertOn, historyOn;
        readonly Grid history = new Grid(0, true, "Zaman", 150, "Ad", 270, "Eski durum", 150, "Yeni durum", 150, "Sonuç", 120);
        readonly Button close, netClose, taskOn, taskOff, startOn, startOff, svcStop, svcStart, svcAuto, svcManual, svcOff, undo, undoAll, refresh, know, unknow, knowAll, block, alert, lightOff, lightOn, lightBest, lightBack, favOff, favOn, extOff, extOn, remOff, remOn;
        readonly string favoritesFile;
        readonly HashSet<string> favorites = new HashSet<string>();
        readonly Icon appIcon = LoadIcon(32);
        readonly HashSet<string> asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<Entry> entries = new List<Entry>();
        List<ProgramRow> running = new List<ProgramRow>();
        string undoResult = "";
        public bool Loaded;
        public int Measurements;

        public static readonly bool IsAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        public MainForm(WindowsStore store, string logFile)
        {
            this.store = store;
            log = new ChangeLog(logFile, store);
            favoritesFile = Path.Combine(Path.GetDirectoryName(logFile), "favoriler.txt");
            themeFile = Path.Combine(Path.GetDirectoryName(logFile), "tema.txt");
            leaveFile = Path.Combine(Path.GetDirectoryName(logFile), "geri-acilan.txt");
            Tweaks.Slow = RunSlow;
            if (File.Exists(favoritesFile)) favorites.UnionWith(File.ReadAllLines(favoritesFile));
            baseline = new Baseline(Path.Combine(Path.GetDirectoryName(logFile), "taninanlar.txt"));
            diary = new Diary(Path.GetDirectoryName(logFile));
            guard = new Guard(Path.GetDirectoryName(logFile));
            delays = new Delays(Path.Combine(Path.GetDirectoryName(logFile), "gecikmeli.txt"));

            Text = Title + (IsAdmin ? AdminSuffix : "");
            Icon = appIcon;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1240, 690);
            MinimumSize = new Size(1010, 600);
            StartPosition = FormStartPosition.CenterScreen;

            close = Tool("Programı kapat", () => CloseProgram(programs.Selected as ProgramRow));
            netClose = Tool("Programı kapat", () => CloseProgram(network.Selected is NetRow ? ((NetRow)network.Selected).Program : null));
            taskOff = Tool("Görevi kapat", () => SetState(tasks, States.Kapali));
            taskOn = Tool("Görevi aç", () => SetState(tasks, States.Acik));
            startOff = Tool("Açılışta başlamasın", () => SetState(startup, States.Kapali));
            startOn = Tool("Açılışta başlasın", () => SetState(startup, States.Acik));
            svcManual = Tool("Gerektiğinde başlasın (Elle)", () => SetState(services, States.Elle));
            svcOff = Tool("Devre dışı bırak", () => SetState(services, States.Kapali));
            svcAuto = Tool("Otomatik yap", () => SetState(services, States.Otomatik));
            svcStop = Tool("Şimdi durdur", () => RunService(services.Selected as Entry, Act.Stop));
            svcStart = Tool("Şimdi başlat", () => RunService(services.Selected as Entry, Act.Start));
            lightOff = Tool("Devre dışı bırak", () => SetTweak(light.Selected as Tweak, States.Kapali));
            lightOn = Tool("Tekrar aç", () => SetTweak(light.Selected as Tweak, States.Acik));
            extOff = Tool("Devre dışı bırak", () => SetState(extensions, States.Kapali));
            extOn = Tool("Tekrar aç", () => SetState(extensions, States.Acik));
            remOff = Tool("Kapat", () => SetRemote(States.Kapali));
            remOn = Tool("Tekrar aç", () => SetRemote(States.Acik));
            lightBest = Tool("Önerilenleri kapat", TweakBest);
            lightBack = Tool("Hepsini eski haline getir", TweakBack);
            favOff = Tool("★ Favorileri durdur", () => TweakAll(FavoritesTo(States.Kapali), States.Kapali, "Favorilerin durdurulsun mu? Hiçbiri silinmez; \"Favorileri başlat\" ilk haline getirir."));
            favOn = Tool("★ Favorileri başlat", () => TweakAll(FavoritesTo(States.Acik), States.Acik, "Durdurduğun favoriler ilk haline getirilip başlatılsın mı?"));
            know = Tool("Bunu tanıyorum", () => { if (security.Selected is Finding) Approve(new List<Finding> { (Finding)security.Selected }); });
            unknow = Tool("Artık tanımıyorum", () => Forget(security.Selected as Finding));
            guardOn = Tool("Nöbeti başlat", () => SwitchGuard(true));
            guardOff = Tool("Nöbeti durdur", () => SwitchGuard(false));
            guardKnow = Tool("Bunu tanıyorum", () => ApproveVisit(true));
            guardUnknow = Tool("Artık tanımıyorum", () => ApproveVisit(false));
            knowAll = Tool("Şüpheli olmayanların hepsini tanıyorum", () => Approve(findings.FindAll(f => !f.Suspicious)));
            block = Tool("Çalışmasını engelle", () => SetState(security, States.Kapali));
            alert = Tool("Uyarıyı aç", ToggleAlert);
            undo = Tool("Seçileni geri al", UndoSelected);
            undoAll = Tool("Hepsini geri al", UndoAll);
            refresh = Tool("Yenile", LoadEntries);
            refresh.AccessibleName = "Kayıtları yenile";

            BuildSections();
            foreach (Grid g in new[] { startup, tasks, services, extensions, security, guardList, changes }) g.Empty = "Taranıyor…";
            theme = Tool("", SwitchTheme);
            theme.Text = ThemeText();
            cpu.Font = memory.Font = new Font("Segoe UI Semibold", 11f);
            note.Dock = DockStyle.Fill;
            note.Height = 24;
            note.Margin = new Padding(0, 6, 3, 8);
            showMicrosoft.Text = "Microsoft olanları da göster";
            showMicrosoft.AutoSize = true;
            showMicrosoft.Margin = new Padding(3, 8, 12, 3);
            showMicrosoft.CheckedChanged += delegate { ShowPrograms(); ShowEntries(); };

            FlowLayoutPanel corner = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Right | AnchorStyles.Top };
            corner.Controls.Add(showMicrosoft);
            corner.Controls.Add(refresh);
            if (!IsAdmin) corner.Controls.Add(Tool("Yönetici olarak aç", RestartAsAdmin));
            corner.Controls.Add(theme);
            corner.Controls.Add(Tool("Hakkında", () => AboutForm.Open(this)));

            TableLayoutPanel top = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            // Pencere daralinca gostergeler de daralir
            meters = new TableLayoutPanel { Dock = DockStyle.Fill, Height = 44, MaximumSize = new Size(520, 0), ColumnCount = 2, RowCount = 2, Margin = new Padding(0) };
            meters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45)); meters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            meters.RowStyles.Add(new RowStyle(SizeType.Absolute, 44)); meters.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            meters.Controls.Add(cpu, 0, 0); meters.Controls.Add(memory, 1, 0);
            remoteCpu.Font = remoteMemory.Font = new Font("Segoe UI Semibold", 10f);
            meters.Controls.Add(remoteCpu, 0, 1); meters.Controls.Add(remoteMemory, 1, 1);
            top.Controls.Add(meters, 0, 0); top.Controls.Add(note, 0, 1); top.Controls.Add(SearchBox(), 1, 1);
            top.Controls.Add(corner, 1, 0);

            AddTab(TabPrograms, "Çalışan programlar", programs, close);
            AddTab(TabNetwork, "Ağ akışı", network, netClose);
            StackConnections();
            startLater = Tool("1 dk sonra başlasın", () => { Entry e = startup.Selected as Entry; if (e != null && delays.Of(e.Id) != null) UndelayEntry(e); else DelayEntry(e); });
            AddTab(TabStartup, "Açılışta başlayanlar", startup, startOff, startOn, startLater);
            AddTab(TabTasks, "Zamanlanmış görevler", tasks, taskOff, taskOn);
            AddTab(TabServices, "Servisler", services, svcManual, svcOff, svcAuto, svcStop, svcStart);
            AddTab(TabLight, "Hafiflet", light, lightOff, lightOn, favOff, favOn, lightBest, lightBack);
            AddTab(TabExtensions, "Eklentiler", extensions, extOff, extOn);
            AddTab(TabRemote, "Uzaktan erişim", remote, remOff, remOn);
            AddTab(TabSecurity, "Yeni kayıtlar", security, know, unknow, knowAll, block, alert);
            AddTab(TabGuard, "Tarayıcı nöbeti", guardList, guardOn, guardOff, guardKnow, guardUnknow);
            AddTab(TabChanges, "Ne değişti", changes);
            AddTab(TabUndo, "Geri al", history, undo, undoAll);
            SetupTools(Path.GetDirectoryName(logFile));
            SetupMachine();
            SetupCrashes();
            SetupDevices(Path.GetDirectoryName(logFile));
            SetupPorts();
            SetupTraffic();
            SetupInstalled();
            SetupBoots();
            SetupHosts(Path.GetDirectoryName(logFile));
            SetupAppCrashes();
            SetupDisks();
            SetupDrivers();
            SetupUpdates();
            SetupCamera();
            SetupUsb();
            SetupSleep();
            SetupWinUpdates();
            SetupDefender();
            SetupAccounts();
            SetupShares();
            SetupCerts();
            SetupDiskIo();
            SetupWatch();
            SetupAudit(Path.GetDirectoryName(logFile));
            SetupPlaces(Path.GetDirectoryName(logFile));
            AddWatchState();
            SetupPhone();
            SetupHome(Path.GetDirectoryName(logFile));
            SetupSlow();
            SetupGame(Path.GetDirectoryName(logFile));
            SetupOutages(Path.GetDirectoryName(logFile));
            SetupSifts();
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabUndo) { openChanges = null; ShowHistory(); } }; // 2.16: Geri al acilinca guncel liste
            // 2.10: menu kisaldi, ilgili sayfalar tek satirda (kullanicinin istegi); 2.11: yeni sayfalar ilgili satira
            // 2.39: hicbir satirda 7'den cok sayfa olmasin; uzak bilgisayar ayri (kullanicinin istegi). "-": konu degisir, ustune cizgi
            tabs.Arrange(new object[] { "Durum", TabHome, TabGame, TabSlow },
                new object[] { "-Programlar", TabPrograms, TabInstalled, TabUpdates, TabWinUpdates }, new object[] { "Açılış ve arka plan", TabStartup, TabTasks, TabServices, TabBoot }, new object[] { "Hafiflet", TabLight }, new object[] { "Araçlar", TabTools },
                new object[] { "-Ağ", TabNetwork, TabPorts, TabTraffic, TabDevices, TabOutage, TabShares }, new object[] { "Uzak bilgisayar", TabWatch, TabWatchState, TabWatchNet, TabWatchDisk }, new object[] { "Telefon", TabPhone, TabPhoneApps },
                new object[] { "-Güvenlik", TabSecurity, TabAudit, TabSuspect, TabChanges, TabDefender, TabGuard, TabExtensions }, new object[] { "Gizlilik ve erişim", TabPlaces, TabCamera, TabRemote, TabAccounts, TabUsb, TabCerts, TabHosts },
                new object[] { "-Bilgisayarım", TabMachine, TabDrivers, TabCrashes, TabAppCrashes, TabSleep }, new object[] { "Diskler", TabDiskHealth, TabDiskSpace, TabDiskIo },
                new object[] { "-Geri al", TabUndo });
            tabs.Picked += delegate { search.Text = ""; };
            tabs.SelectedIndex = TabHome; // 2.35: acilis sayfasi

            TableLayoutPanel root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 2.33: calisan isler (Suren.cs)
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(top, 0, 0); root.Controls.Add(JobBar(), 0, 1); root.Controls.Add(tabs, 0, 2);
            SetupJobs();
            Controls.Add(root);

            foreach (Grid g in new[] { programs, network, startup, tasks, services, light, extensions, remote, security, guardList, changes, history, machine, crashes, devices, ports, flows, installed, boots, hosts, appCrashes, diskHealth, space, drivers, updates, camera, usb, sleepGrid, winUpdates, defender, accounts, sharesGrid, certs, diskIo, watchProgs, watchNet, remoteDiskGrid, audit, places, suspects, watchState2, phoneFacts, phoneApps, home, spells, slowPrograms, game, outages }) { g.SelectedIndexChanged += delegate { Describe(); }; AddMenu(g); }
            AddMenu(connections);
            network.SelectedIndexChanged += delegate { ShowConnections(); };
            tabs.SelectedIndexChanged += delegate { SwitchNetwork(); if (tabs.SelectedIndex == TabNetwork) MeasureNetwork(); };
            timer.Tick += delegate { Measure(); };
            // 2.11: pencere one degilken daha seyrek olc (islemciyi yormasin)
            Activated += delegate { if (timer.Interval != 2000) { timer.Interval = 2000; if (timer.Enabled) Measure(); } };
            Deactivate += delegate { timer.Interval = 5000; };
            Shown += delegate { Measure(); timer.Start(); if (refresh.Enabled) LoadEntries(); };
            Resize += delegate
            {
                // Pencere kucukken hic is yapma
                bool active = WindowState != FormWindowState.Minimized;
                if (active == timer.Enabled || !Visible) return;
                if (active) { sampler.Reset(); Measure(); }
                timer.Enabled = active;
                SwitchNetwork();
            };
            SetupTray();
            SetupAutoStart();
            ShowTweaks();
            ShowHistory();
            ShowDevices();
            Describe();
            Theme.Attach(this);
            WatchClicks(this);
        }

        static Section S(string title, Tone tone) { return new Section(title, tone); }

        void BuildSections()
        {
            programs.Sections = new[] { S("Sistemi zorlayan", Tone.Bad), S("Diğer çalışanlar", Tone.Idle) };
            programs.Loose = true;
            startup.Sections = tasks.Sections = new[] { S("Açık: bunlara bak, belki gerekmiyor", Tone.Warn), S("Açık", Tone.Good), S("Yalnızca gerektiğinde çalışır", Tone.Idle), S("Kapalı", Tone.Idle) };
            services.Sections = new[] { S("Bunlara bak, belki gerekmiyor", Tone.Warn), S("Şu an çalışıyor", Tone.Good), S("Şu an duruyor, gerekince ya da Windows açılınca başlar", Tone.Idle), S("Kapalı: kendiliğinden başlamaz", Tone.Idle) };
            light.Sections = new[] { S("Sen kapatmıştın, yeniden açılmış", Tone.Bad), S("Açık: kapatman önerilir", Tone.Warn), S("Açık: kullanıyorsan kalsın", Tone.Good), S("Senin kapattıkların", Tone.Idle), S("Zaten kapalı olanlar", Tone.Idle) };
            extensions.Sections = new[] { S("Açık ve şüpheli: sen mi kurdun?", Tone.Bad), S("Açık, çok güçlü izinleri var", Tone.Warn), S("Açık", Tone.Good), S("Kapalı", Tone.Idle) };
            remote.Sections = new[] { S("Açık: bu bilgisayara bağlanılabilir", Tone.Bad), S("Yalnızca gerektiğinde çalışır", Tone.Idle), S("Kapalı", Tone.Idle) };
            security.Sections = new[] { S("Şüpheli", Tone.Bad), S("Yeni ya da değişmiş", Tone.Warn), S("Engellenmiş, çalışmıyor", Tone.Idle), S("Tanıdıklarım: \"bunu tanıyorum\" dediklerin", Tone.Good) };
            guardList.Sections = new[] { S("Şüpheli: tarayıcı verini açmış, sen mi çalıştırdın?", Tone.Bad), S("Başka bir program açmış", Tone.Warn), S("Tanıdıklarım", Tone.Idle), S("Tarayıcının kendisi", Tone.Good) };
            changes.Sections = new[] { S("Son açtığından beri: eklenen, açılan ve değişenler", Tone.Warn), S("Son açtığından beri: kapanan ve silinenler", Tone.Idle), S("Daha önce fark edilenler", Tone.Idle) };
            history.Sections = new[] { S("Yürürlükteki değişiklikler", Tone.Good), S("Araçlar ve öteki sayfalarda yürürlükte olanlar", Tone.Good), S("Geri alınanlar", Tone.Idle), S("Geri alınamayan işler (yalnızca kayıt)", Tone.Idle) };
            foreach (Grid g in new[] { startup, tasks, light, extensions, remote }) g.Near("Durum");
            services.Near("Başlama"); services.Near("Şu an");
            security.Near("Şu an");
            history.Near("Sonuç");
        }

        /// Acik/kapali etiketi
        static Badge Mark(string state, string text) { return new Badge(text, state == States.Kapali || state == States.Elle ? Tone.Idle : Tone.Good); }

        static int SectionOf(Entry e)
        {
            if (e.State == States.Kapali) return 3;
            if (e.State == States.Elle && !e.Running) return 2;
            return e.Missing || e.Info.Advice == Advice.Bilinmiyor && !e.Microsoft || e.Info.Advice == Advice.Kapatilabilir ? 0 : e.Kind == Kind.Servis && !e.Running ? 2 : 1;
        }

        static string ThemeText() { return Theme.Dark ? "Açık tema" : "Koyu tema"; }

        void SwitchTheme()
        {
            Theme.Set(!Theme.Dark);
            theme.Text = ThemeText();
            Try(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(themeFile));
                File.WriteAllText(themeFile, Theme.Dark ? "koyu" : "acik");
            });
            Theme.Apply(this);
            if (AboutForm.Current != null) Theme.Apply(AboutForm.Current);
            // Satir renkleri de temadan gelir
            ShowPrograms();
            ShowNetwork(netRows);
            ShowEntries();
            ShowTweaks();
            ShowHistory();
            ShowMachine();
            ShowCrashes();
            ShowDevices();
            ShowPorts();
            ShowFlows();
            ShowInstalled();
            ShowBoots();
            ShowHosts();
            ShowAppCrashes();
            ShowDiskHealth();
            ShowSpace();
            ShowDrivers();
            ShowUpdates();
            ShowCamera();
            ShowUsb();
            ShowSleep();
            ShowWinUpdates();
            ShowDefender();
            ShowAccounts();
            ShowShares();
            ShowCerts();
            ShowDiskIo();
            ShowWatch();
            ShowWatchState();
            ShowPhoneFacts();
            ShowPhoneApps();
            ShowHome();
            ShowSlow();
            ShowGame();
            ShowOutages();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); quiet.Dispose(); tray.Dispose(); trayMenu.Dispose(); monitor.Dispose(); appIcon.Dispose(); toolFont.Dispose(); sniffer.Dispose(); content.Font.Dispose(); }
            base.Dispose(disposing);
        }

        public static Icon LoadIcon(int size)
        {
            using (Stream s = typeof(MainForm).Assembly.GetManifestResourceStream("src/simge.ico")) return new Icon(s, size, size);
        }

        public void SelectTab(int i) { tabs.SelectedIndex = i; }
        public int SelectedTab { get { return tabs.SelectedIndex; } }

        static Button Tool(string text, Action click)
        {
            Button b = new FlatTool { Text = text };
            b.Click += delegate { click(); };
            return b;
        }

        void AddTab(int index, string name, Grid grid, params Button[] buttons)
        {
            TableLayoutPanel t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12, 0, 0, 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            details[index] = new Label { Dock = DockStyle.Fill, UseMnemonic = false, AutoEllipsis = true, Margin = new Padding(0, 10, 3, 0) };
            FlowLayoutPanel bar = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            bar.Controls.AddRange(buttons);
            t.Controls.Add(grid, 0, 0); t.Controls.Add(details[index], 0, 1); t.Controls.Add(bar, 0, 2);
            Page p = new Page(name);
            p.Controls.Add(t);
            tabs.Add(p);
        }

        // ---- Calisan programlar ----
        void Measure()
        {
            string pressed = FlatTool.Pressed;
            FlatTool.Pressed = null; // olcumun kendi arka plan isi dugmenin sanilmasin
            try { MeasureNow(); }
            finally { FlatTool.Pressed = pressed; }
        }

        void MeasureNow()
        {
            running = sampler.Sample();
            Measurements++;
            RecordSlow();
            ShowPrograms();
            if (tabs.SelectedIndex == TabHome) ShowHome();
            if (tabs.SelectedIndex == TabSlow) ShowSlow();
            if (tabs.SelectedIndex == TabGame) ShowGame();
            if (tabs.SelectedIndex == TabNetwork) MeasureNetwork();
            ShowPorts();
            DrainSniff();
            DrainDisk();
            DrainSuspects();
            ShowJobs();
        }

        // ---- Ag akisi ----
        /// Dinleme yalnizca sekme gorunurken acik: bosuna islemci harcamasin
        void SwitchNetwork()
        {
            bool want = tabs.SelectedIndex == TabNetwork && WindowState != FormWindowState.Minimized;
            if (!want)
            {
                monitor.Stop();
                netClock.Reset();
                netBefore = null;
            }
            else if (IsAdmin && !monitor.Running) netError = monitor.Start();
        }

        void MeasureNetwork()
        {
            double seconds = netClock.IsRunning ? netClock.Elapsed.TotalSeconds : 0;
            if (netBefore != null && seconds < 0.5) return;
            netClock.Restart();
            long[] now = NetworkMonitor.Total();
            if (netBefore != null)
                netSummary = "Toplam: ↓ " + Speed(Math.Max(0, now[0] - netBefore[0]) / seconds) + "   ↑ " + Speed(Math.Max(0, now[1] - netBefore[1]) / seconds);
            netBefore = now;
            ShowNetwork(netTotals.Update(running, monitor.Drain(), NetworkMonitor.Connections(), seconds));
        }

        static string NetName(NetRow n) { return n.Program != null ? NameOf(n.Program) : n.Key == "" ? "Kapanmış programlar" : Path.GetFileName(n.Key) + " (kapandı)"; }

        void ShowNetwork(List<NetRow> list)
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (NetRow n in list)
            {
                FileFacts f = n.Program == null ? null : Facts(n.Program);
                bool busy = n.Down + n.Up >= 50 * 1024;
                // Interneti kullanan, Microsoft olsa da gorunur
                if (f != null && f.Microsoft && !busy && !showMicrosoft.Checked) continue;
                string name = NetName(n);
                bool live = monitor.Running;
                ListViewItem row = Grid.Row("ag|" + n.Key, n, name, f == null ? "" : f.Publisher, Cell(n.Down, live ? Speed(n.Down) : "–"), Cell(n.Up, live ? Speed(n.Up) : "–"),
                    Cell(n.TotalDown, live ? Amount(n.TotalDown) : "–"), Cell(n.TotalUp, live ? Amount(n.TotalUp) : "–"), Cell(n.Established, n.Established.ToString()), string.Join(", ", n.OpenPorts().ConvertAll(x => x.ToString()).ToArray()));
                row.BackColor = busy ? Busy : Plain;
                rows.Add(row);
            }
            netRows = list;
            network.Show(rows);
            ShowConnections();
            Describe();
        }

        /// Alt liste: secili programin, secim yoksa ustte gorunen butun programlarin baglantilari
        void ShowConnections()
        {
            LoadWall(false);
            NetRow chosen = network.Selected as NetRow;
            List<ListViewItem> rows = new List<ListViewItem>();
            HashSet<string> seen = new HashSet<string>();
            foreach (NetRow n in netRows)
            {
                if (n.Program == null || (chosen != null ? n != chosen : !network.Has("ag|" + n.Key))) continue;
                foreach (Connection c in n.Connections)
                    if (seen.Add(c.Key))
                        rows.Add(Grid.Row(c.Key, c, NameOf(n.Program), c.Tcp ? "TCP" : "UDP", c.Remote == null ? "–" : c.Remote.ToString(), c.Remote == null ? Cell(-1, "–") : Cell(c.RemotePort, c.RemotePort.ToString()),
                            c.Service, Cell(c.LocalPort, c.LocalPort.ToString()), c.StateText, ReachBadge(c, WallOf(c, n.Program.Path))));
            }
            connections.Show(rows);
        }

        void StackConnections()
        {
            Stack(network, connections, 48);
        }

        // ---- Sag tik menusu ----
        void AddMenu(Grid g)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Opening += (o, e) => { Theme.PaintMenu(m); FillMenu(g, m); e.Cancel = m.Items.Count == 0; };
            g.ContextMenuStrip = m;
        }

        static ToolStripMenuItem Item(ContextMenuStrip m, string text, bool enabled, Action click)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text.Replace("&", "&&")) { Enabled = enabled };
            i.Click += delegate
            {
                MainForm f = m.SourceControl == null ? null : m.SourceControl.FindForm() as MainForm;
                string before = FlatTool.Pressed;
                FlatTool.Pressed = "|" + text;
                try { click(); }
                finally { FlatTool.Pressed = before; }
                if (f != null) f.Soon(); // 2.17: yapilan is "Geri al" gunlugune yazilsin
            };
            m.Items.Add(i);
            return i;
        }

        static void Line(ContextMenuStrip m) { m.Items.Add(new ToolStripSeparator()); }

        /// Menu her acilista secilen ogeye ve o anki durumuna gore kurulur
        public void FillMenu(Grid g, ContextMenuStrip m)
        {
            m.Items.Clear();
            RowMenu(g, m);
            SiftMenu(g, m);
        }

        void RowMenu(Grid g, ContextMenuStrip m)
        {
            object s = g.Selected;
            if (s is HomeItem) { HomeMenu(m, (HomeItem)s); return; }
            if (s is Outage) { Item(m, "Bilgiyi kopyala", true, () => Copy(details[TabOutage].Text)); Item(m, "Bütün listeyi kopyala", true, () => Copy(OutageReport())); return; }
            if (s is GameItem) { GameItem x = (GameItem)s; Item(m, "Listeden çıkar", !gameBusy && InGame(x), () => SetGame(x, false)); Item(m, "Adını kopyala", true, () => Copy(x.Name)); return; }
            if (s is SlowSpell || s is SlowUse) { Item(m, "Çalışan programlarda göster", slowGo.Enabled, ShowBlamed); Item(m, "Bilgiyi kopyala", true, () => Copy(details[TabSlow].Text)); return; }
            if (s is PortRow) { PortMenu(m, (PortRow)s); return; }
            if (s is Device) { DeviceMenu(m, (Device)s); return; }
            if (s is Fact) { Fact x = (Fact)s; Item(m, "Satırı kopyala", true, () => Copy(x.Name + ": " + x.Value)); Item(m, "Hepsini kopyala", true, () => Copy(Machine.Text(facts))); return; }
            if (s is PhoneFact) { PhoneFact x = (PhoneFact)s; Item(m, "Satırı kopyala", true, () => Copy(x.Name + ": " + x.Value)); return; }
            if (s is PhoneApp) { PhoneAppMenu(m, (PhoneApp)s); return; }
            if (s is Crash) { Crash x = (Crash)s; Item(m, "Bilgiyi kopyala", true, () => Copy(CrashText(x))); if (x.File != "") LocationItem(m, x.File); return; }
            if (s is Installed) { Installed x = (Installed)s; Item(m, "Kaldır…", x.Uninstall != "", () => RemoveInstalled(x)); Item(m, "Klasörünü aç", x.Folder != "", () => OpenFolder(x.Folder)); Line(m); Item(m, "Adını kopyala", true, () => Copy(x.Name + (x.Version == "" ? "" : " " + x.Version))); return; }
            if (s is Upgrade) { Upgrade x = (Upgrade)s; Item(m, "Güncelle…", true, () => RunUpgrade(x)); Item(m, "Adını kopyala", true, () => Copy(x.Name)); return; }
            if (s is DeviceUse) { DeviceUse x = (DeviceUse)s; Item(m, "Bilgiyi kopyala", true, () => Copy(details[tabs.SelectedIndex].Text)); if (x.Path != "") LocationItem(m, x.Path); return; }
            if (s is WinUpdate) { WinUpdate x = (WinUpdate)s; Item(m, "Açıklamasını aç (Microsoft)", x.Kb != "", () => OpenKb(x)); Item(m, "Adını kopyala", true, () => Copy(x.Title)); return; }
            if (s is Suspect) { SuspectMenu(m, (Suspect)s); return; }
            if (s is SensitivePlace) { SensitivePlace x = (SensitivePlace)s; LocationItem(m, x.Path); Item(m, "Bilgiyi kopyala", true, () => Copy(details[tabs.SelectedIndex].Text)); return; }
            if (s is AuditRow) { AuditMenu(m, (AuditRow)s); return; }
            if (s is Threat) { DefenderMenu(m, (Threat)s); return; }
            if (s is Share) { Share x = (Share)s; Item(m, "Bilgiyi kopyala", true, () => Copy(details[tabs.SelectedIndex].Text)); Item(m, "Klasörü aç", x.Path != "" && !x.Closed, () => OpenFolder(x.Path)); return; }
            if (s is DiskRow) { DiskViewOf(g).Menu(m, (DiskRow)s); return; }
            if (s is RemoteProgram || s is RemoteNet) { string rn = s is RemoteProgram ? ((RemoteProgram)s).Ad : ((RemoteNet)s).Ad; Item(m, "Program adını kopyala (" + rn + ")", true, () => Copy(rn)); Item(m, "Bilgiyi kopyala", true, () => Copy(details[tabs.SelectedIndex].Text)); return; }
            if (s is RootCert) { RootCert x = (RootCert)s; Item(m, "Bilgiyi kopyala", true, () => Copy(details[tabs.SelectedIndex].Text)); Item(m, "Parmak izini kopyala", true, () => Copy(x.Thumb)); return; }
            if (s is UsbDevice || s is SleepRow || s is Account) { Item(m, "Bilgiyi kopyala", true, () => Copy(details[tabs.SelectedIndex].Text)); return; }
            if (s is BootRow || s is HostLine || s is AppCrash || s is DiskFact) { Item(m, "Bilgiyi kopyala", true, () => Copy(details[tabs.SelectedIndex].Text)); return; }
            if (s is DriverRow) { DriverMenu(m, (DriverRow)s); return; }
            if (s is SpaceItem) { SpaceMenu(m, (SpaceItem)s); return; }
            if (s is Junk) { Item(m, spaceDelete.Text, spaceDelete.Enabled, DeleteSpace); return; }
            if (s is Flow) { Item(m, "İçeriği kopyala", content.Text != "", () => Copy(content.Text)); Item(m, "Karşı adresi kopyala", true, () => Copy(((Flow)s).Remote.ToString())); return; }
            Connection c = s as Connection;
            NetRow n = s as NetRow;
            Change h = s as Change;
            RemoteWay w = s as RemoteWay;
            Entry e = w != null ? w.Entry : EntryOf(g);
            ProgramRow p = w != null ? w.Program : n == null ? s as ProgramRow : n.Program;
            if (c != null)
            {
                Item(m, "Karşı adresi kopyala", c.Remote != null, () => Copy(c.Remote.ToString()));
                Item(m, "Bağlantı bilgisini kopyala", true, () => Copy((c.Tcp ? "TCP " : "UDP ") + c.Local + " port " + c.LocalPort + (c.Remote == null ? "" : " → " + c.Remote + " port " + c.RemotePort) + " (" + c.StateText + ", " + c.Reach.ToLower() + ")"));
                p = running.Find(x => x.Pids.Contains(c.Pid));
                if (p != null) Line(m);
            }
            Finding found = s as Finding;
            Visit v = s as Visit;
            Happening what = s as Happening;
            if (found != null)
            {
                if (found.Familiar) Item(m, "Artık tanımıyorum", true, () => Forget(found));
                else Item(m, "Bunu tanıyorum", true, () => Approve(new List<Finding> { found }));
                Line(m);
            }
            if (v != null)
            {
                if (v.Approved) Item(m, "Artık tanımıyorum", guardUnknow.Enabled, () => ApproveVisit(false));
                else Item(m, "Bunu tanıyorum", guardKnow.Enabled, () => ApproveVisit(true));
                Line(m);
                LocationItem(m, v.Program);
            }
            else if (what != null) Item(m, "Ayrıntıyı kopyala", true, () => Copy(what.What + ": " + what.Name + "\r\n" + what.Detail));
            else if (p != null) ProgramMenu(m, p);
            else if (h != null) Item(m, h.Undone ? "Zaten geri alındı" : "Geri al", !h.Undone, UndoSelected);
            else if (s is OpenChange)
            {
                OpenChange oc = (OpenChange)s;
                Item(m, "Geri al", true, UndoSelected);
                if (oc.Id.StartsWith(MovedPrefix)) Item(m, "Kaydı kaldır (dosya yeni yerinde kalsın)", true, () => ForgetMove(oc));
            }
            else if (s is JournalEntry) Item(m, ((JournalEntry)s).Info ? "Geri alınamaz (yalnızca kayıt)" : "Zaten geri alındı", false, () => { });
            else if (e != null) EntryMenu(g, m, e);
            else if (w != null)
            {
                Item(m, "Kapat", remOff.Enabled, () => SetRemote(States.Kapali));
                Item(m, "Tekrar aç", remOn.Enabled, () => SetRemote(States.Acik));
            }
            else if (s is Tweak)
            {
                bool off = store.Read(Kind.Ayar, ((Tweak)s).Id) == States.Kapali;
                Item(m, "Devre dışı bırak", !off, () => SetTweak((Tweak)s, States.Kapali));
                Item(m, "Tekrar aç", off && lightOn.Enabled, () => SetTweak((Tweak)s, States.Acik));
                Line(m);
                bool favorite = favorites.Contains(((Tweak)s).Id);
                Item(m, favorite ? "Favorilerden çıkar" : "★ Favorilere ekle", true, () => ToggleFavorite((Tweak)s));
                Line(m);
                Item(m, "Bütün favorileri durdur", favOff.Enabled, favOff.PerformClick);
                Item(m, "Bütün favorileri başlat", favOn.Enabled, favOn.PerformClick);
            }
        }

        void EntryMenu(Grid g, ContextMenuStrip m, Entry e)
        {
            bool can = e.Refuse() == null, off = e.State == States.Kapali, task = e.Kind == Kind.Gorev;
            if (!can) { Item(m, e.Locked ?? "Korumalı öğe, değiştirilemez", false, delegate { }); Line(m); }
            if (e.Kind == Kind.Servis)
            {
                if (e.Running)
                {
                    Item(m, "Durdur", can, () => RunService(e, Act.Stop));
                    Item(m, "Yeniden başlat" + (off ? " (devre dışı, yeniden açılamaz)" : ""), can && !off, () => RunService(e, Act.Restart));
                }
                else Item(m, "Başlat", can && !off, () => RunService(e, Act.Start));
                Line(m);
                foreach (string state in new[] { States.Otomatik, States.Elle, States.Kapali })
                {
                    string x = state;
                    Item(m, x == States.Otomatik ? "Otomatik başlasın" : x == States.Elle ? "Gerektiğinde başlasın (Elle)" : "Devre dışı bırak", can && e.State != x, () => SetState(g, x))
                        .Checked = e.State == x || x == States.Otomatik && e.State == States.Gecikmeli;
                }
                Line(m);
                GameMenu(m, ItemOf(e), can);
            }
            else if (e.Kind == Kind.Eklenti)
            {
                if (off) Item(m, "Tekrar aç", can, () => SetState(e, States.Acik));
                else Item(m, "Devre dışı bırak", can, () => SetState(e, States.Kapali));
                return;
            }
            else if (e.Kind != Kind.Gizli)
            {
                if (task && e.Running) Item(m, "Durdur", can, () => RunTask(e, false));
                else if (task) Item(m, "Şimdi çalıştır", can && !off, () => RunTask(e, true));
                if (off) Item(m, task ? "Görevi aç" : "Açılışta başlasın", can, () => SetState(g, States.Acik));
                else Item(m, task ? "Görevi kapat" : "Açılışta başlamasın", can, () => SetState(g, States.Kapali));
                if (e.Kind == Kind.Acilis && Late(e)) Item(m, "Hemen başlasın (gecikmeyi kaldır)", can, () => UndelayEntry(e));
                else if (e.Kind == Kind.Acilis) Item(m, "1 dakika sonra başlasın", can && !off && !e.Missing, () => DelayEntry(e));
            }
            Line(m);
            LocationItem(m, e.File);
        }

        void ProgramMenu(ContextMenuStrip m, ProgramRow p)
        {
            bool can = Closer.Refuse(p, InfoOf(p)) == null;
            string no = can ? Restarter.Refuse(p) : null;
            if (!can) { Item(m, "Korumalı program, kapatılamaz", false, delegate { }); Line(m); }
            Item(m, "Kapat", can, () => CloseProgram(p));
            Item(m, "Yeniden başlat" + (no == null ? "" : " (" + no + ")"), can && no == null, () => RestartProgram(p));
            if (p.Path != null) GameMenu(m, ItemOf(p), can);
            Line(m);
            LocationItem(m, p.Path ?? "");
        }

        void LocationItem(ContextMenuStrip m, string file)
        {
            Item(m, "Dosyanın yerini aç", file != "" && Path.IsPathRooted(file) && File.Exists(file), () => Try(() => { using (Process.Start("explorer.exe", "/select,\"" + file + "\"")) { } }));
        }

        void Copy(string text)
        {
            try { Clipboard.SetText(text); }
            catch (ExternalException) { Say("Pano şu an başka bir program tarafından kullanılıyor; yeniden dene."); }
        }

        public static string Amount(double b)
        {
            if (b >= 1L << 30) return (b / (1L << 30)).ToString("0.00") + " GB";
            if (b >= 1 << 20) return (b / (1 << 20)).ToString("0.0") + " MB";
            return b <= 0 ? "0" : Math.Max(1, b / 1024).ToString("0") + " KB";
        }
        static string Speed(double b) { return b < 1 ? "0" : Amount(b) + "/sn"; }

        static string SizeText(double bytes) { return bytes >= 1L << 30 ? (bytes / (1L << 30)).ToString("0.0") + " GB" : (bytes / (1 << 20)).ToString("0") + " MB"; }
        static KeyValuePair<double, string> Cell(double v, string text) { return new KeyValuePair<double, string>(v, text); }

        static FileFacts Facts(ProgramRow r)
        {
            FileFacts f;
            if (r.Path == null) return new FileFacts { Microsoft = true, Publisher = "Windows" };
            return Signature.TryGetCached(r.Path, out f) ? f : null;
        }

        static string NameOf(ProgramRow r)
        {
            FileFacts f = Facts(r);
            string d = f == null || f.Description == "" ? r.Name : f.Description;
            return r.Pids.Count > 1 ? d + " (" + r.Pids.Count + ")" : d;
        }

        static Info InfoOf(ProgramRow r)
        {
            FileFacts f = Facts(r);
            Info i = Knowledge.Find(r.Name, r.Path ?? "", "");
            if (i.Advice == Advice.Bilinmiyor && f != null && f.Microsoft) return new Info { Advice = Advice.Kalsin, Text = "Microsoft'un ya da Windows'un parçası." };
            return i;
        }

        void ShowPrograms()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            List<string> unknown = new List<string>(), heavy = new List<string>();
            foreach (ProgramRow r in running)
            {
                FileFacts f = Facts(r);
                if (f == null && asked.Add(r.Path)) unknown.Add(r.Path);
                string strain = r.Strain(sampler.TotalMemory);
                if (strain != "") heavy.Add(NameOf(r) + " (" + strain + ")");
                // Sistemi zorlayan, Microsoft olsa da gorunur
                if (f != null && f.Microsoft && strain == "" && !showMicrosoft.Checked) continue;
                ListViewItem row = Grid.Row(r.Key, r, NameOf(r), f == null ? "…" : f.Publisher, Cell(r.CpuNow, "%" + r.CpuNow.ToString("0.0")), Cell(r.CpuAvg, "%" + r.CpuAvg.ToString("0.0")),
                    Cell(r.Memory, SizeText(r.Memory)), Cell(r.DiskAvg, r.DiskAvg < 50 * 1024 ? "0" : (r.DiskAvg / (1 << 20)).ToString("0.0") + " MB/sn"), strain, InfoOf(r).Short);
                row.BackColor = strain != "" ? Heavy : Plain;
                rows.Add(Grid.In(strain != "" ? 0 : 1, row));
            }
            programs.Show(rows);
            cpu.Show("İşlemci %" + sampler.TotalCpu.ToString("0"), sampler.TotalCpu / 100);
            memory.Show("Bellek " + SizeText(sampler.UsedMemory) + " / " + SizeText(sampler.TotalMemory), sampler.TotalMemory == 0 ? 0 : (double)sampler.UsedMemory / sampler.TotalMemory);
            note.Text = heavy.Count == 0 ? "Sistemi zorlayan bir program görünmüyor." : "Sistemi zorlayan: " + string.Join(", ", heavy.ToArray());
            if (tabs.SelectedIndex <= 0) Describe();
            if (unknown.Count > 0) Background(() => { foreach (string p in unknown) Signature.Get(p); }, ShowPrograms);
        }

        void RestartProgram(ProgramRow r)
        {
            string name = NameOf(r);
            if (!Ask(name + " kapatılıp yeniden açılsın mı?\n\nKaydetmediğin işler varsa önce programın kendisinden kaydet.")) return;
            Restarter again = null;
            int left = 0;
            bool ready = false;
            UseWaitCursor = true;
            Action open = () => { Measure(); Try(() => again.Start(1)); };
            Background(() =>
            {
                again = Restarter.Prepare(r);
                ready = true;
                if (again != null) left = Closer.Close(r, false);
            }, () =>
            {
                UseWaitCursor = false;
                if (!ready) return; // hata zaten gosterildi
                if (again == null) { Denied(name + " programının nasıl başlatıldığı okunamadı. Program kapatılmadı."); return; }
                if (left == 0) { open(); return; }
                Measure();
                if (!Ask(name + " kendiliğinden kapanmadı. Zorla kapatılıp yeniden açılsın mı?\n\nKaydedilmemiş işler kaybolur.")) return;
                Background(() => { left = Closer.Close(r, true); }, () =>
                {
                    if (left == 0) open();
                    else { Measure(); Denied("Program kapatılamadı, bu yüzden yeniden açılmadı."); }
                });
            });
        }

        void CloseProgram(ProgramRow r)
        {
            if (r == null) return;
            string no = Closer.Refuse(r, InfoOf(r));
            if (no != null) { Say(no); return; }
            string name = NameOf(r);
            if (!Ask(name + " kapatılsın mı?\n\nKaydetmediğin işler varsa önce programın kendisinden kaydet.")) return;
            UseWaitCursor = true;
            close.Enabled = false;
            int left = 0;
            Background(() => { left = Closer.Close(r, false); }, () =>
            {
                UseWaitCursor = false;
                Measure();
                if (left == 0) { Note("Program kapatıldı › " + name, "Program kapatıldı. Yeniden açmak için programı başlat."); return; }
                if (!Ask(name + " kendiliğinden kapanmadı. Zorla kapatılsın mı?\n\nKaydedilmemiş işler kaybolur.")) return;
                Background(() => { left = Closer.Close(r, true); }, () =>
                {
                    Measure();
                    if (left > 0) Denied("Program kapatılamadı.");
                    else Note("Program zorla kapatıldı › " + name, "Program zorla kapatıldı. Yeniden açmak için programı başlat.");
                });
            });
        }

        // ---- Acilis ve servisler ----
        void LoadEntries()
        {
            refresh.Enabled = false;
            refresh.Text = "Taranıyor…";
            List<Entry> list = null;
            List<Finding> found = null;
            List<Visit> seen = null;
            Dictionary<string, bool> own = new Dictionary<string, bool>();
            string problem = "";
            if (!Loaded && entries.Count == 0)
            {
                // Beklerken son taramanin listesi gorunsun; onunla islem yapilamaz
                entries = diary.Last(IsAdmin);
                if (entries.Count > 0) ShowEntries();
            }
            // Bakacak bir liste varken denetim bilgisayari zorlamadan, tek tek yapilir
            Signature.Workers = entries.Count > 0 ? 1 : 0;
            Background(() =>
            {
                Watch.Refresh();
                alertOn = Watch.Enabled();
                historyOn = Watch.HistoryOn();
                list = store.List();
                list.RemoveAll(delays.Ours); // gecikmeli baslatma gorevleri acilis satirinda gorunur
                found = baseline.Check(list, IsAdmin);
                if (guardBusy) return;
                if (IsAdmin) try { guard.Update(); } catch (Exception x) { problem = GuardProblem(x); }
                seen = ReadGuard(own);
            }, () =>
            {
                refresh.Enabled = true;
                refresh.Text = "Yenile";
                if (list == null) return;
                entries = list;
                if (found != null) { findings = found; familiar = baseline.Familiar; }
                if (seen != null) { TakeGuard(seen, own); guardError = problem; }
                RereadChanged(); // tarama surerken yapilan degisiklikler
                TidyDelays();
                if (previous == DateTime.MinValue) previous = diary.Before;
                CompareScan();
                Loaded = true;
                changes.Empty = previous == DateTime.MinValue ? "" : "Son açtığından beri bir şey değişmemiş.";
                foreach (Grid g in new[] { startup, tasks, services, extensions }) g.Empty = "Burada gösterilecek bir şey yok.";
                security.Empty = "Yeni, değişmiş ya da şüpheli bir kayıt yok.";
                ShowTweaks();
                ShowEntries();
                TellNews();
                AskReopened();
                ShowHome();
                LoadHome();
            });
        }

        public static string KindText(Entry e) { return e.Kind == Kind.Gizli ? "Gizli başlama yeri" : e.Kind == Kind.Eklenti ? "Tarayıcı eklentisi" : e.Kind == Kind.Gorev ? "Zamanlanmış görev" : e.Kind == Kind.Magaza ? "Mağaza uygulaması" : e.Kind == Kind.Ayar ? "Ayar" : e.Kind == Kind.Servis ? "Servis" : "Açılış programı"; }

        void ShowEntries()
        {
            List<ListViewItem> a = new List<ListViewItem>(), s = new List<ListViewItem>(), g = new List<ListViewItem>();
            foreach (Entry e in entries)
            {
                if (e.Kind == Kind.Gizli || e.Kind == Kind.Eklenti || e.Microsoft && !showMicrosoft.Checked) continue;
                string advice = e.Missing ? "Artık dosya" : e.Info.Short;
                ListViewItem row = e.Kind == Kind.Servis
                    ? Grid.Row(e.Id, e, e.Name, e.Publisher, new Badge(e.Running ? "Çalışıyor" : "Duruyor", e.Running ? Tone.Good : Tone.Idle), e.State == States.Kapali ? (object)Mark(e.State, States.Text(e.State)) : States.Text(e.State), advice)
                    : e.Kind == Kind.Gorev
                    ? Grid.Row(e.Id, e, e.Name, e.Publisher, e.When, Cell(e.LastRun.Ticks, e.LastRun == DateTime.MinValue ? "Hiç" : e.LastRun.ToString("dd.MM.yyyy HH:mm")), Mark(e.State, States.Text(e.State) + (e.Running ? " (çalışıyor)" : "")), advice)
                    : Grid.Row(e.Kind + "|" + e.Id, e, e.Name, e.Publisher, KindText(e), Late(e) ? new Badge("1 dk sonra", Tone.Good) : Mark(e.State, States.Text(e.State)), advice);
                row.BackColor = e.State == States.Kapali && !Late(e) ? Off : Plain;
                (e.Kind == Kind.Servis ? s : e.Kind == Kind.Gorev ? g : a).Add(Grid.In(Late(e) ? 1 : SectionOf(e), row));
            }
            SyncAutoStart(); // Gorev Yoneticisi'nden ya da listeden de degisebilir
            startup.Show(a);
            services.Show(s);
            tasks.Show(g);
            ShowSecurity();
            ShowGuard();
            ShowChanges();
            ShowExtensions();
            ShowRemote();
            tabs.TabPages[TabTasks].Text = "Zamanlanmış görevler (" + g.Count + ")";
            tabs.TabPages[TabStartup].Text = "Açılışta başlayanlar (" + a.Count + ")";
            tabs.TabPages[TabServices].Text = "Servisler (" + s.Count + ")";
            Describe();
        }

        // ---- Hafiflet ----
        void ShowTweaks()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Tweak t in Tweaks.All)
            {
                string s = store.Read(Kind.Ayar, t.Id);
                if (s == States.Yok) continue;
                if (t.RemoteOnly && !Tweaks.Ours(t)) continue;
                bool off = s == States.Kapali, mineNow = Tweaks.Ours(t);
                ListViewItem row = Grid.Row(t.Id, t, (favorites.Contains(t.Id) ? "★ " : "") + t.Name, t.Group, new Badge(!off ? (mineNow ? "⚠ Yeniden açılmış" : "Açık") : mineNow ? "✓ Kapattın" : "Zaten kapalı", off ? Tone.Idle : mineNow ? Tone.Bad : Tone.Good), t.Gain, t.Recommended ? "Kapatılabilir" : "Sana bağlı", t.NeedsAdmin ? "Gerekir" : "");
                row.BackColor = off ? Off : mineNow ? Heavy : Plain;
                rows.Add(Grid.In(!off ? (mineNow ? 0 : t.Recommended ? 1 : 2) : mineNow ? 3 : 4, row));
            }
            light.Show(rows);
            int mine = Tweaks.All.FindAll(Tweaks.Ours).Count;
            tabs.TabPages[TabLight].Text = mine == 0 ? "Hafiflet" : "Hafiflet (" + mine + ")";
        }

        /// Acarken varsa kendi kaydini geri alir; boylece "Geri al" listesi de dogru kalir
        void ApplyTweak(Tweak t, string state)
        {
            Change last = state == States.Acik ? log.Items.FindLast(c => !c.Undone && c.Kind == Kind.Ayar && c.Id == t.Id && c.New == States.Kapali) : null;
            if (last != null && !log.HasNewer(last)) log.Undo(last);
            else if (state == States.Kapali && Tweaks.Ours(t)) Tweaks.CloseAgain(t, store); // degisiklik kaydi zaten yururlukte
            else log.Apply(Kind.Ayar, t.Id, t.Name, state);
            Mine(Kind.Ayar, t.Id);
        }

        void SetTweak(Tweak t, string state)
        {
            if (t == null) return;
            Try(() => { ApplyTweak(t, state); undoResult = ""; });
            ShowTweaks();
            ShowRemote();
            ShowHistory();
        }

        /// Windows guncellemesi kapatilan ayari geri acmissa bir kez sorar. "Hayir" denen, yeniden kapatilana kadar sorulmaz.
        void AskReopened()
        {
            if (askedReopened || InTray || WindowState == FormWindowState.Minimized) return; // pencere gizliyken soru cikmasin
            askedReopened = true;
            Try(() =>
            {
                HashSet<string> leave = new HashSet<string>(File.Exists(leaveFile) ? File.ReadAllLines(leaveFile) : new string[0]);
                List<Tweak> open = Tweaks.All.FindAll(t => store.Read(Kind.Ayar, t.Id) == States.Acik && Tweaks.Ours(t)), ask = open.FindAll(t => !leave.Contains(t.Id));
                if (ask.Count > 0 && TweakAll(ask, States.Kapali, ReopenedText + " Yeniden kapatılsın mı? Asıl değerleri hâlâ saklı.")) return;
                List<string> next = open.ConvertAll(t => t.Id);
                if (leave.SetEquals(next)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(leaveFile));
                File.WriteAllLines(leaveFile, next.ToArray());
            });
        }

        public const string ReopenedText = "Kapattığın şu ayarlar sen açmadan yeniden açılmış; bunu genelde Windows güncellemesi yapar.";

        /// Servis durdurma/baslatma isleri: sirayla, pencereyi dondurmadan
        void RunSlow(Action a)
        {
            lock (slow)
            {
                slow.Enqueue(a);
                if (slowBusy) return;
                slowBusy = true;
            }
            UseWaitCursor = true;
            Background(() =>
            {
                while (true)
                {
                    Action next;
                    lock (slow) { if (slow.Count == 0) { slowBusy = false; return; } next = slow.Dequeue(); }
                    try { next(); }
                    catch (Exception) { lock (slow) slowBusy = false; throw; }
                }
            }, () => { UseWaitCursor = false; ShowRemote(); });
        }

        // ---- Eklentiler ve uzaktan erisim ----
        void ShowExtensions()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            int on = 0;
            foreach (Entry e in entries)
            {
                if (e.Kind != Kind.Eklenti) continue;
                bool off = e.State == States.Kapali, odd = Loaded && e.Alarms.Count > 0 && !IsFamiliar(e);
                if (!off) on++;
                ListViewItem row = Grid.Row(e.Id, e, e.Name, e.When, e.Power == 3 ? (object)new Badge("Yüksek", off ? Tone.Idle : Tone.Warn) { Order = 3 } : Cell(e.Power, e.Power == 2 ? "Orta" : "Az"), e.Command, e.Publisher, Mark(e.State, States.Text(e.State)));
                row.BackColor = off ? Off : odd ? Heavy : Plain;
                rows.Add(Grid.In(off ? 3 : odd ? 0 : e.Power == 3 ? 1 : 2, row));
            }
            extensions.Show(rows);
            tabs.TabPages[TabExtensions].Text = "Eklentiler (" + on + ")";
        }

        void ShowRemote()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            int open = 0;
            foreach (RemoteWay w in Remote.List(entries, running, store))
            {
                if (w.Open) open++;
                ListViewItem row = Grid.Row(w.Key, w, w.Name, new Badge(w.Status, w.Open ? Tone.Bad : Tone.Idle), w.Type, w.Entry != null ? w.Entry.Publisher : w.Program != null && Facts(w.Program) != null ? Facts(w.Program).Publisher : "Microsoft");
                row.BackColor = w.Open ? Heavy : w.Off ? Off : Plain;
                rows.Add(Grid.In(w.Open ? 0 : w.Off ? 2 : 1, row));
            }
            remote.Show(rows);
            tabs.TabPages[TabRemote].Text = open == 0 ? "Uzaktan erişim" : "Uzaktan erişim (" + open + ")";
            Describe();
        }

        void SetRemote(string state)
        {
            RemoteWay w = remote.Selected as RemoteWay;
            if (w == null) return;
            if (w.Program != null) { CloseProgram(w.Program); return; }
            if (w.Tweak != null) { SetTweak(w.Tweak, state); return; }
            if (w.Entry.State != state) SetState(w.Entry, state);
            // Kapali yapmak yalnizca sonraki acilisi engeller; servis su an da dursun
            if (state == States.Kapali && w.Entry.State == States.Kapali && w.Entry.Running && w.Entry.Kind == Kind.Servis) RunService(w.Entry, Act.Stop);
        }

        /// Baslatirken yalnizca bu programin kapattiklari: onceden kapali olanin asli da kapalidir
        List<Tweak> FavoritesTo(string state)
        {
            return Tweaks.All.FindAll(t => favorites.Contains(t.Id) && (state == States.Kapali ? store.Read(Kind.Ayar, t.Id) == States.Acik : Tweaks.Ours(t)));
        }

        void ToggleFavorite(Tweak t)
        {
            Try(() =>
            {
                HashSet<string> next = new HashSet<string>(favorites);
                if (!next.Remove(t.Id)) next.Add(t.Id);
                Directory.CreateDirectory(Path.GetDirectoryName(favoritesFile));
                File.WriteAllLines(favoritesFile, new List<string>(next).ToArray());
                Yedek.Save(favoritesFile);
                favorites.Clear();
                favorites.UnionWith(next);
            });
            ShowTweaks();
            Describe();
        }

        /// false: kullanici vazgecti
        bool TweakAll(List<Tweak> chosen, string state, string question)
        {
            string list = "• " + string.Join("\n• ", chosen.ConvertAll(t => t.Name).ToArray());
            if (!Ask(question + "\n\n" + list)) return false;
            if (!IsAdmin && chosen.Exists(t => t.NeedsAdmin))
            {
                Denied("Bu ayarların bazıları yönetici izni istiyor. Hiçbiri değiştirilmedi.");
                return true;
            }
            List<string> failed = new List<string>();
            foreach (Tweak t in chosen)
                try { ApplyTweak(t, state); }
                catch (Exception x) { if (!Expected(x)) throw; failed.Add(t.Name + ": " + (IsDenied(x) ? "Windows izin vermedi" : x.Message)); }
            undoResult = "";
            ShowTweaks();
            ShowHistory();
            if (failed.Count > 0) Say("Şunlar değiştirilemedi, eski halinde duruyor:\n\n" + string.Join("\n", failed.ToArray()));
            ShowRemote();
            return true;
        }

        void TweakBest()
        {
            List<Tweak> l = Tweaks.All.FindAll(t => t.Recommended && store.Read(Kind.Ayar, t.Id) == States.Acik);
            if (l.Count == 0) Say("Önerilenlerin hepsi zaten kapalı.");
            else TweakAll(l, States.Kapali, "Şunlar devre dışı bırakılsın mı? Hiçbiri silinmez, istediğin an geri açabilirsin.");
        }

        void TweakBack()
        {
            List<Tweak> l = Tweaks.All.FindAll(Tweaks.Ours);
            if (l.Count > 0) TweakAll(l, States.Acik, "Bu sekmede kapattıkların ilk haline getirilsin mi?");
        }

        // ---- Guvenlik ----
        static Entry EntryOf(Grid g) { Finding f = g.Selected as Finding; return f != null ? f.Entry : g.Selected as Entry; }

        string Why(Finding f)
        {
            if (f.Familiar) return "Bunu tanıdığını söyledin; değişirse yeniden gösterilir" + (f.Suspicious ? ". Şüpheli görünme nedeni: " + string.Join(". ", f.Reasons.ToArray()) : "");
            List<string> all = new List<string>(f.Reasons);
            if (f.Changed) all.Add("Çalıştırdığı şey ya da yayıncısı değişti");
            if (f.New) all.Add(baseline.SeenOnlyByAdmin(f.Entry) ? "Yalnızca yönetici görebiliyor; daha önce de var olabilir" : "Önceki kontrolde yoktu");
            return string.Join(". ", all.ToArray());
        }

        void ShowSecurity()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            List<Finding> both = new List<Finding>(findings);
            both.AddRange(familiar);
            foreach (Finding f in both)
            {
                Entry e = f.Entry;
                // Siralama: once supheli olanlar
                ListViewItem row = Grid.Row(e.Kind + "|" + e.Id, f, new Badge(f.Status, f.Familiar ? Tone.Idle : f.Suspicious ? Tone.Bad : Tone.Warn) { Order = (f.Suspicious ? 2 : 0) + (f.New || f.Changed ? 1 : 0) }, e.Name, KindText(e), e.Publisher, Why(f), Mark(e.State, States.Text(e.State)),
                    Cell(f.Noticed.Ticks, f.Noticed == DateTime.MinValue ? "–" : f.Noticed.ToString("dd.MM.yyyy HH:mm")));
                row.BackColor = e.State == States.Kapali ? Off : f.Familiar ? Plain : f.Suspicious ? Heavy : Busy;
                rows.Add(Grid.In(f.Familiar ? 3 : e.State == States.Kapali ? 2 : f.Suspicious ? 0 : 1, row));
            }
            security.Show(rows);
            tabs.TabPages[TabSecurity].Text = findings.Count == 0 ? "Yeni kayıtlar" : "Yeni kayıtlar (" + findings.Count + ")";
            alert.Text = alertOn ? "Uyarıyı kapat" : "Uyarıyı aç";
        }

        void Approve(List<Finding> chosen)
        {
            if (chosen.Count == 0) return;
            if (chosen.Exists(f => f.Suspicious) && !Ask("\"" + chosen[0].Entry.Name + "\" şüpheli görünüyor:\n\n" + Why(chosen[0]) + "\n\nBunu sen kurduysan ya da ne olduğunu biliyorsan Evet de. \"Tanıdıklarım\" bölümüne geçer; değişirse yeniden uyarılırsın.")) return;
            Try(() =>
            {
                baseline.Approve(chosen.ConvertAll(f => f.Entry));
                findings.RemoveAll(f => chosen.Contains(f));
                foreach (Finding f in chosen) { f.Familiar = true; f.New = f.Changed = false; f.Before = null; f.Noticed = DateTime.MinValue; familiar.Add(f); }
            });
            ShowEntries();
        }

        void ToggleAlert()
        {
            if (!alertOn && !Ask("Yeni kayıt uyarısı açılsın mı?\n\nWindows, oturum açılınca ve yeni bir görev eklenince programı kısa süre çalıştırır. Yeni ya da değişmiş bir kayıt varsa sana sorar, yoksa sessizce kapanır. Sürekli arka planda çalışmaz.")) return;
            Try(() =>
            {
                if (alertOn) { Watch.Disable(); alertOn = false; diary.Gone(Kind.Gorev, Watch.TaskPath); diary.Flush(); return; }
                Watch.Enable();
                alertOn = true;
                if (!historyOn && IsAdmin) { Kept.Keep(TaskHistoryId, "kapali"); Watch.EnableHistory(); historyOn = true; } // 2.16: asil hali saklanir, "Geri al"da gorunur
            });
            ShowEntries();
        }

        void SetState(Grid grid, string state) { SetState(EntryOf(grid), state); }

        /// Acilis kaydi kapali ama gecikmeli gorevle basliyor (2.13)
        bool Late(Entry e) { return e.Kind == Kind.Acilis && e.State == States.Kapali && delays.Of(e.Id) != null; }

        void SetState(Entry e, string state)
        {
            if (e != null && e.Kind == Kind.Acilis && state == States.Acik) { Delayed d = delays.Of(e.Id); if (d != null) Try(() => delays.Remove(d)); }
            if (e == null || e.State == state || !Ready()) return;
            string no = e.Refuse();
            if (no != null) { Say(no); return; }
            if (e.Info.Advice == Advice.Bilinmiyor && state != States.Acik && state != States.Otomatik && !Ask("\"" + e.Name + "\" programını tanımıyorum. Yine de değiştirilsin mi?\n\nSorun çıkarsa \"Geri al\" sekmesinden eski haline döndürebilirsin.")) return;
            Try(() =>
            {
                log.Apply(e.Kind, e.Id, e.Name, state);
                undoResult = "";
                e.State = state;
                Mine(e.Kind, e.Id, state);
                // Ilke tarayicinin butun profillerini etkiler
                if (e.Kind == Kind.Eklenti)
                    foreach (Entry x in entries)
                        if (x != e && x.Kind == Kind.Eklenti && x.Id.Split('|')[0] == e.Id.Split('|')[0] && x.Id.EndsWith("|" + e.Id.Split('|')[2]) && x.Locked == null) { x.State = state; Mine(x.Kind, x.Id, state); }
            });
            ShowEntries();
            ShowHistory();
        }

        bool Ready() { if (!Loaded) Say("Liste önceki taramadan ve şu an denetleniyor. Birkaç saniye sonra yeniden dene."); return Loaded; }

        enum Act { Start, Stop, Restart }

        void RunTask(Entry e, bool start)
        {
            if (!Ready()) return;
            Try(() =>
            {
                WindowsStore.RunTask(e.Id, start);
                e.Running = WindowsStore.TaskRunning(e.Id);
            });
            ShowEntries();
        }

        void RunService(Entry e, Act act)
        {
            if (e == null || !Ready()) return;
            string no = e.Refuse();
            if (no != null) { Say(no); return; }
            if (act != Act.Start && !Ask("\"" + e.Name + "\" servisi şimdi " + (act == Act.Stop ? "durdurulsun mu?" : "yeniden başlatılsın mı?"))) return;
            bool running = e.Running;
            Exception error = null;
            UseWaitCursor = true;
            Background(() =>
            {
                try
                {
                    if (act == Act.Start) WindowsStore.StartService(e.Id);
                    else if (act == Act.Stop) WindowsStore.StopService(e.Id);
                    else WindowsStore.RestartService(e.Id);
                }
                catch (Exception x) { if (!Expected(x)) throw; error = x; }
                // Yeniden baslatma yarida kalmis olabilir; gercek durumu oku
                try { running = WindowsStore.ServiceRunning(e.Id); } catch (InvalidOperationException) { }
            }, () =>
            {
                UseWaitCursor = false;
                e.Running = running;
                if (error != null) Report(error);
                else Note("Servis " + (act == Act.Start ? "başlatıldı" : act == Act.Stop ? "durduruldu" : "yeniden başlatıldı") + " › " + e.Name, "Yalnızca şimdilik; başlama ayarı değişmedi, bilgisayar yeniden başlayınca her zamanki gibi davranır.");
                ShowEntries();
            });
        }

        // ---- Geri alma ----
        void ShowHistory()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            // 2.16: gunluk disindaki degisiklikler. 2.17: her seferinde yeniden okunur ve islem gunlugune islenir
            openChanges = ReadOpenChanges();
            List<JournalEntry> journal = new List<JournalEntry>();
            Try(() => { Journal.Sync(openChanges); journal = Journal.Items(); });
            Dictionary<string, DateTime> doneAt = new Dictionary<string, DateTime>(), undoneAt = new Dictionary<string, DateTime>();
            foreach (JournalEntry e in journal)
                if (e.Kind == "yapildi") doneAt[e.Id] = e.Time;
                else if (e.Undo) undoneAt[e.Id] = e.Time;
            for (int i = 0; i < log.Items.Count; i++)
            {
                Change c = log.Items[i];
                DateTime back;
                string undone = undoneAt.TryGetValue(Journal.Key(c), out back) ? " " + back.ToString("dd.MM HH:mm") : "";
                ListViewItem row = Grid.Row(i.ToString(), c, Cell(c.Time.Ticks + i, c.Time.ToString("dd.MM.yyyy HH:mm")), c.Name, States.Text(c.Old), States.Text(c.New), c.Undone ? new Badge("✓ Geri alındı" + undone, Tone.Idle) : new Badge("Yürürlükte", Tone.Good));
                row.BackColor = c.Undone ? Off : Plain;
                rows.Add(Grid.In(c.Undone ? 2 : 0, row));
            }
            foreach (OpenChange o in openChanges)
            {
                DateTime t;
                bool known = doneAt.TryGetValue(o.Id, out t) && t != DateTime.MinValue;
                rows.Add(Grid.In(1, Grid.Row("o|" + o.Id, o, known ? Cell(t.Ticks, When(t)) : Cell(0, "–"), o.Name, o.Old, o.New, new Badge("Yürürlükte", Tone.Good))));
            }
            for (int i = 0; i < journal.Count; i++)
            {
                JournalEntry e = journal[i];
                if (e.Kind == "yapildi" || e.Kind == "birak" || e.Id.StartsWith("degisiklik|")) continue;
                ListViewItem row = Grid.Row("j|" + i, e, Cell(e.Time.Ticks + i, When(e.Time)), e.Name, e.Info ? "" : e.Old, e.New, e.Info ? new Badge("Yapıldı", Tone.Idle) : new Badge("✓ Geri alındı", Tone.Idle));
                row.BackColor = Off;
                rows.Add(Grid.In(e.Info ? 3 : 2, row));
            }
            history.Show(rows);
            Try(diary.Flush);
            int active = log.Items.FindAll(c => !c.Undone).Count + openChanges.Count;
            tabs.TabPages[TabUndo].Text = active == 0 ? "Geri al" : "Geri al (" + active + ")";
            Describe();
        }

        void UndoSelected()
        {
            OpenChange o = history.Selected as OpenChange;
            if (o != null) { UndoOpen(o); return; }
            Change c = history.Selected as Change;
            if (c == null) return;
            undoResult = "";
            Try(() =>
            {
                log.Undo(c);
                Mine(c.Kind, c.Id);
                undoResult = "✓ Geri alındı: " + c.Name + " — şu anki durumu: " + States.Text(store.Read(c.Kind, c.Id)) + ".";
            });
            AfterUndo();
        }

        void UndoAll()
        {
            int open = ReadOpenChanges().Count, logged = LoggedChanges;
            if (!Ask("Bu programla yaptığın bütün değişiklikler (" + (open + logged) + ") geri alınsın mı?\n\nAçılış, servis ve Hafiflet değişiklikleri ile Araçlar, sağ tık menüsü, uyandırma, paylaşım, sertifika, PATH ve geri yükleme alanı gibi öteki sayfalardakiler eski haline döner. Her biri geri alındıktan sonra denetlenir.")) return;
            List<string> failed = new List<string>();
            bool denied = false;
            int done = 0;
            for (int i = log.Items.Count - 1; i >= 0; i--)
            {
                if (log.Items[i].Undone) continue;
                try { log.Undo(log.Items[i]); done++; Mine(log.Items[i].Kind, log.Items[i].Id); }
                catch (Exception x)
                {
                    if (!Expected(x)) throw;
                    denied |= IsDenied(x);
                    failed.Add(log.Items[i].Name + ": " + (IsDenied(x) ? "yönetici izni gerekiyor" : x.Message));
                }
            }
            UseWaitCursor = true;
            bool restart = UndoAllOpen(failed, ref denied, ref done);
            UseWaitCursor = false;
            undoResult = "✓ " + done + " değişiklik geri alındı ve denetlendi." + (failed.Count > 0 ? " " + failed.Count + " değişiklik geri alınamadı." : "");
            AfterOpenUndo(restart);
            if (failed.Count == 0) return;
            string text = "Şunlar geri alınamadı:\n\n" + string.Join("\n", failed.ToArray());
            if (denied) Denied(text); else Say(text);
        }

        void AfterUndo()
        {
            RereadChanged();
            TidyDelays();
            ShowEntries();
            ShowTweaks();
            ShowHistory();
        }

        void RereadChanged()
        {
            foreach (Entry e in entries)
                if (log.Items.Exists(c => c.Kind == e.Kind && c.Id == e.Id)) Try(() => { e.State = store.Read(e.Kind, e.Id); });
        }

        // ---- Alt bilgi ve dugmeler ----
        void Describe()
        {
            ShowJobs();
            ProgramRow r = programs.Selected as ProgramRow;
            close.Enabled = r != null && Closer.Refuse(r, InfoOf(r)) == null;
            string text = "Bir program seç; ne olduğu burada yazar. Sağ tıklayınca yapabileceklerin çıkar. İşlemci ortalaması son 30 saniyeye aittir.";
            if (r != null)
            {
                text = InfoOf(r).Text + "\n" + (r.Path ?? "Windows'un çekirdek parçası");
                string by = StartedBy(r);
                if (by != "") text += "\nKendiliğinden başlatan kayıt: " + by;
            }
            Put(TabPrograms, text);

            NetRow n = network.Selected as NetRow;
            netClose.Enabled = n != null && n.Program != null && Closer.Refuse(n.Program, InfoOf(n.Program)) == null;
            text = netSummary + "\n";
            if (n != null && n.Program != null)
            {
                text += InfoOf(n.Program).Text + "\n" + (n.OpenPorts().Count == 0 ? "Bu program dışarıdan TCP bağlantısı beklemiyor." : "Dışarıdan bağlantı bekliyor. Güvenlik duvarının izin verip vermediği aşağıdaki \"Erişim\" sütununda yazar.");
            }
            else if (!IsAdmin) text += "Hangi programın ne kadar indirdiğini görmek için yukarıdan \"Yönetici olarak aç\"a bas; Windows bu bilgiyi yalnızca yöneticiye verir.";
            else if (netError != 0) text += "Program başına hız okunamadı (Windows hata numarası " + netError + ").";
            else text += "İndirilen ve yüklenen miktarlar yalnızca bu sekme açıkken sayılır.";
            Put(TabNetwork, text);

            Entry e = startup.Selected as Entry;
            bool can = e != null && e.Refuse() == null;
            startOff.Enabled = can && e.State != States.Kapali;
            startOn.Enabled = can && e.State == States.Kapali;
            bool late = e != null && Late(e);
            startLater.Text = late ? "Hemen başlasın" : "1 dk sonra başlasın";
            startLater.Enabled = can && e.Kind == Kind.Acilis && !e.Missing && (late || e.State == States.Acik);
            string stale = Loaded || entries.Count == 0 ? "" : "Önceki taramadan gösteriliyor, şu an denetleniyor. ";
            Put(TabStartup, e == null ? stale + "Kapattığın öğe silinmez, yalnızca kendiliğinden başlamaz. Programı istediğin zaman elle açabilirsin.\nAçılışta hemen gerekmeyenleri \"1 dk sonra başlasın\" ile geciktir: masaüstü daha çabuk gelir."
                : (late ? "Açılıştan 1 dakika sonra başlıyor (Windows Görev Zamanlayıcısı). \"Hemen başlasın\" eski haline getirir.\n" : "") + Details(e));

            e = tasks.Selected as Entry;
            can = e != null && e.Refuse() == null;
            taskOff.Enabled = can && e.State != States.Kapali;
            taskOn.Enabled = can && e.State == States.Kapali;
            Put(TabTasks, e == null ? stale + "Görevler belirli zamanlarda kendiliğinden çalışıp kapanır; çoğu güncelleme denetimidir. Kapattığın görev silinmez."
                : Details(e) + (e.NextRun == DateTime.MinValue ? "" : "\nSonraki çalışma: " + e.NextRun.ToString("dd.MM.yyyy HH:mm")));

            e = services.Selected as Entry;
            can = e != null && e.Refuse() == null;
            svcManual.Enabled = can && e.State != States.Elle;
            svcOff.Enabled = can && e.State != States.Kapali;
            svcAuto.Enabled = can && e.State != States.Otomatik;
            svcStop.Enabled = can && e.Running;
            svcStart.Enabled = can && !e.Running && e.State != States.Kapali;
            Put(TabServices, e == null ? stale + "Emin değilsen önce \"Gerektiğinde başlasın\" seçeneğini dene; devre dışı bırakmaktan güvenlidir. Servis değiştirmek yönetici izni ister." : Details(e));

            Tweak w = light.Selected as Tweak;
            string now = w == null ? "" : store.Read(Kind.Ayar, w.Id);
            lightOff.Enabled = now == States.Acik;
            lightOn.Enabled = now == States.Kapali && (!w.OffByDefault || Tweaks.Ours(w));
            lightBack.Enabled = Tweaks.All.Exists(Tweaks.Ours);
            favOff.Enabled = FavoritesTo(States.Kapali).Count > 0;
            favOn.Enabled = FavoritesTo(States.Acik).Count > 0;
            Put(TabLight, w == null ? "Burada hiçbir şey silinmez ya da kaldırılmaz. Kapattığın ayarın asıl değeri saklanır; \"Tekrar aç\" onu aynen geri getirir.\nToplu durdurup başlatmak istediklerine sağ tıkla, \"Favorilere ekle\"yi seç."
                : w.Text + (w.AfterLogin ? "\nEtkisi, oturumu kapatıp açınca tam görünür." : "") + (now != States.Kapali || Tweaks.Ours(w) ? "" : w.OffByDefault ? "\nZaten kapalı; olması gereken de bu." : "\nBu, programdan önce de kapalıydı. \"Tekrar aç\" Windows'un kendi ayarına getirir."));

            e = extensions.Selected as Entry;
            can = e != null && e.Refuse() == null;
            extOff.Enabled = can && e.State != States.Kapali;
            extOn.Enabled = can && e.State == States.Kapali;
            Put(TabExtensions, e == null ? stale + "Eklentiler tarayıcının içinde çalışır; güçlü izni olan kötü bir eklenti oturumlarını çalabilir. Kullanmadıklarını kapat.\nKapatmak eklentiyi silmez, yönetici izni ister ve etkisi tarayıcı yeniden açılınca kesinleşir."
                : (e.Locked != null ? e.Locked + " " : "") + (e.Alarms.Count > 0 ? string.Join(". ", e.Alarms.ToArray()) + ". " : "") + e.Info.Text + "\n" + e.Command + ".");

            RemoteWay q = remote.Selected as RemoteWay;
            bool ours = q != null && q.Tweak != null && Tweaks.Ours(q.Tweak);
            remOff.Enabled = q != null && (q.Tweak != null ? !q.Off : q.Program != null ? Closer.Refuse(q.Program, InfoOf(q.Program)) == null : q.Entry.Refuse() == null && (!q.Off || q.Entry.Running && q.Entry.Kind == Kind.Servis));
            remOn.Enabled = q != null && q.Off && (q.Tweak != null ? ours || !q.Tweak.OffByDefault : q.Entry != null && q.Entry.Refuse() == null);
            Put(TabRemote, q == null ? "Bu bilgisayara dışarıdan bağlanmayı sağlayan yollar. Renkli olanlar şu an açık; tanımadığın ya da kullanmadığın varsa kapat.\nBurada yalnızca bilinen programlar aranır; liste boşsa da kesin güvence değildir." : q.Text);

            Finding d = security.Selected as Finding;
            know.Enabled = d != null && !d.Familiar;
            unknow.Enabled = d != null && d.Familiar;
            knowAll.Enabled = findings.Exists(f => !f.Suspicious);
            block.Enabled = d != null && d.Entry.Refuse() == null && d.Entry.State != States.Kapali;
            alert.Enabled = Loaded;
            if (d != null) text = Why(d) + ".\n" + d.Entry.Command + (d.Before == null ? "" : "\nÖnceki: " + d.Before.Command + " (" + d.Before.Publisher + ")");
            else
                text = (!Loaded ? "Taranıyor…" : findings.Count == 0 ? "Yeni, değişmiş ya da şüpheli bir kayıt yok." : "\"Şüpheli\" kesin zararlı demek değildir. Tanımadığın bir şey varsa önce \"Çalışmasını engelle\", sonra araştır.") +
                    " Uyarı " + (alertOn ? "açık." : "kapalı.") + (historyOn || !Loaded ? "" : " Görev geçmişi kapalı olduğu için yeni görevler ancak oturum açılınca fark edilir.") +
                    (IsAdmin ? "" : "\nBazı görevler yalnızca yöneticiye görünür; ara sıra \"Yönetici olarak aç\" ile de bak.");
            Put(TabSecurity, text);
            Put(TabGuard, GuardText());
            Put(TabChanges, ChangesText());
            Put(TabMachine, MachineText());
            Put(TabCrashes, CrashesText());
            Put(TabDevices, DevicesText());
            Put(TabPorts, PortsText());
            Put(TabTraffic, TrafficText());
            Put(TabInstalled, InstalledText());
            Put(TabBoot, BootsText());
            Put(TabHosts, HostsText());
            Put(TabAppCrashes, AppCrashesText());
            Put(TabDiskHealth, DiskHealthText());
            Put(TabDiskSpace, SpaceText());
            Put(TabDrivers, DriversText());
            Put(TabUpdates, UpdatesText());
            Put(TabCamera, CameraText());
            Put(TabUsb, UsbText());
            Put(TabSleep, SleepText());
            Put(TabWinUpdates, WinUpdatesText());
            Put(TabDefender, DefenderText());
            Put(TabAccounts, AccountsText());
            Put(TabShares, SharesText());
            Put(TabCerts, CertsText());
            if (tabs.SelectedIndex == TabDiskIo) Put(TabDiskIo, DiskIoText()); // binlerce satiri toplar: yalnizca gorunurken
            if (auditRefresh != null) Put(TabAudit, AuditText());
            if (susStart != null && details[TabSuspect] != null) { Put(TabPlaces, PlacesText()); Put(TabSuspect, SuspectsText()); }
            if (wForget != null)
            {
                Put(TabWatch, WatchText());
                Put(TabWatchNet, WatchNetText());
                if (details[TabWatchState] != null) Put(TabWatchState, WatchStateText());
                if (tabs.SelectedIndex == TabWatchDisk) Put(TabWatchDisk, remoteDisk.Text());
            }

            if (details[TabPhoneApps] != null) { Put(TabPhone, PhoneText()); Put(TabPhoneApps, PhoneAppsText()); }
            if (details[TabOutage] != null) Put(TabOutage, OutageText());
            if (details[TabGame] != null) { Put(TabHome, HomeText()); Put(TabSlow, SlowText()); Put(TabGame, GameText()); }

            Change c = history.Selected as Change;
            OpenChange oc = history.Selected as OpenChange;
            JournalEntry ud = history.Selected as JournalEntry;
            undo.Enabled = c != null && !c.Undone || oc != null;
            undoAll.Enabled = log.Items.Exists(x => !x.Undone) || openChanges != null && openChanges.Count > 0;
            Put(TabUndo, (undoResult == "" ? "" : undoResult + "\n") + (oc != null ? OpenChangeText(oc) : ud != null ? JournalText(ud) :
                (c != null && c.Undone ? "Seçtiğin değişiklik zaten geri alındı. " : "") +
                "Bu programla yapılan her şey burada, saatiyle: hangi düğmeyle yapılırsa yapılsın \"yapıldı\", hangi düğmeyle geri alınırsa alınsın \"geri alındı\" olarak yazılır. Yürürlükte olanı seçip \"Seçileni geri al\", ya da \"Hepsini geri al\". Geri alınan satır silinmez, grileşir. Silme, temizleme gibi geri alınamayan işler en altta yalnızca kayıt olarak durur."));
        }

        void Put(int i, string text)
        {
            Grid g;
            if (lists.TryGetValue(i, out g) && g.Sift != null) text = g.Sift.Text() + text;
            if (details[i].Text != text) details[i].Text = text;
        }

        static string Details(Entry e)
        {
            string no = e.Refuse();
            return (no != null && e.Info.Advice != Advice.Dokunma ? no + " " : "") + e.Info.Text + "\n" + e.Command;
        }

        string StartedBy(ProgramRow r)
        {
            if (r.Path == null) return "";
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
            List<string> names = new List<string>();
            foreach (Entry e in entries)
            {
                if (e.File == "" || !Path.IsPathRooted(e.File) || e.State == States.Kapali) continue;
                string dir = Path.GetDirectoryName(e.File) + "\\";
                // Discord gibi programlarda baslatan exe ust klasordedir
                bool same = r.Path.Equals(e.File, StringComparison.OrdinalIgnoreCase) || !dir.StartsWith(windows, StringComparison.OrdinalIgnoreCase) && r.Path.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
                if (same) names.Add(e.Name + " (" + KindText(e).ToLower() + ")");
            }
            return string.Join(", ", names.ToArray());
        }

        // ---- Ortak ----
        /// Agir isi arka planda yapar, sonra arayuzde devam eder
        void Background(Action work, Action done)
        {
            Work job = BeginWork();
            Thread t = new Thread(() =>
            {
                Exception error = null;
                try { work(); }
                catch (Exception x) { error = x; }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed) return;
                        works.Remove(job);
                        if (error != null) Say("Beklenmeyen bir hata oldu:\n" + error.Message);
                        // Isin devami da (ikinci adim) ayni adla yazar
                        string before = FlatTool.Pressed;
                        FlatTool.Pressed = job == null ? null : job.Raw;
                        try { done(); }
                        finally { FlatTool.Pressed = before; }
                        ShowJobs();
                        Soon();
                    }));
                }
                catch (InvalidOperationException) { } // pencere kapanmis
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        static bool IsDenied(Exception e)
        {
            Win32Exception w = (e as Win32Exception) ?? (e.InnerException as Win32Exception);
            return e is UnauthorizedAccessException || e is SecurityException || w != null && w.NativeErrorCode == 5;
        }

        static bool Expected(Exception e)
        {
            return IsDenied(e) || e is InvalidOperationException || e is Win32Exception || e is IOException || e is COMException || e is System.ServiceProcess.TimeoutException;
        }

        void Try(Action a)
        {
            try { a(); }
            catch (Exception e) { if (!Expected(e)) throw; Report(e); }
        }

        void Report(Exception e)
        {
            if (IsDenied(e)) Denied("Bu değişiklik yönetici izni istiyor.");
            else Say(e.Message + (e.InnerException == null ? "" : "\n" + e.InnerException.Message));
        }

        void Denied(string text)
        {
            if (IsAdmin) Say(text + "\n\nWindows yönetici olarak da izin vermedi; program kendini koruyor olabilir.");
            else if (Ask(text + "\n\nArka Plan Bekçisi yönetici olarak yeniden açılsın mı? Sonra işlemi tekrar yapman gerekir.")) RestartAsAdmin();
        }

        void RestartAsAdmin()
        {
            if (SpaceWorking) { Say("Önce disk alanı sayfasında süren işin bitmesini bekle."); return; }
            if (DriverWorking) { Say("Önce sürücü işinin bitmesini bekle."); return; }
            if (Answer != null) return; // testler "evet" derken gercekten yonetici kopya acilmasin (2.38)
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "/yeniden") { Verb = "runas", UseShellExecute = true });
                Quit();
            }
            catch (Win32Exception e) { if (e.NativeErrorCode != 1223) Say("Yönetici olarak açılamadı:\n" + e.Message); } // 1223: kullanici vazgecti
        }

        public static Action<string> Told; /* testler: bilgi penceresi beklemesin */ void Say(string text) { if (Told != null) Told(text); else Dialog.Ask(this, text, Title, false); }
        /// Testler pencere acilip beklemesin diye yaniti buradan verir
        public static Func<string, bool> Answer;
        bool Ask(string text) { return Answer != null ? Answer(text) : Dialog.Ask(this, text, Title, true); }
    }
}
