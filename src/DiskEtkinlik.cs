// "Disk etkinliği" sayfasi (2.18; 2.19 suzgec; 2.20 ayni sayfa uzak bilgisayar icin de: DiskView).
// Motor (olaylar, satirlar, Windows dinleyicisi) DiskIzle.cs'de.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public partial class MainForm
    {
        public const int MaxDiskShown = 2000;
        readonly Grid diskIo = NewDiskGrid(), remoteDiskGrid = NewDiskGrid();
        readonly DiskMonitor diskMon = new DiskMonitor();
        DiskView localDisk, remoteDisk;
        bool ioFake;
        /// Testler sahte olay verir (yonetici ve gercek izleme gerekmez)
        public Func<List<DiskEvent>> FakeDiskEvents;
        /// Guvenilen programlar (hep gizli); iki sayfada da gecerli
        public static string TrustFile = Path.Combine(Watch.Folder, "disk-guvenilen.txt");
        public const string TrustPrefix = "disk-guven|";
        HashSet<string> trustCache;

        static Grid NewDiskGrid() { return new Grid(8, true, "Program", 130, "Dosya", 190, "Klasör", 200, "Ne oldu", 110, "Okunan", -75, "Yazılan", -75, "Kaç kez", -65, "İlk", 72, "Son", 72); }

        /// Bir disk etkinligi sayfasi: bu bilgisayar ya da uzak bilgisayar. Suzgec yalnizca gosterimi etkiler; olaylar toplanmaya devam eder.
        class DiskView
        {
            readonly MainForm f;
            public readonly int Tab;
            public readonly bool Remote;
            public readonly Grid Grid;
            public DiskActivity Act = new DiskActivity();
            public Button Start, Filter, Clear, Open;
            public CheckBox Hide;
            public readonly HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public string Only, OnlyFolder;
            public DateTime Since;
            public Func<bool> Watching;
            public Func<string> Windir = () => Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
            public Func<string> Note = () => "";

            public DiskView(MainForm f, int tab, Grid grid, bool remote) { this.f = f; Tab = tab; Grid = grid; Remote = remote; }

            public void Setup(string name, string empty, Action toggle, Action clear)
            {
                Grid.Empty = empty;
                Start = Tool("İzlemeyi başlat", toggle);
                Filter = Tool("Süzgeç…", FilterDialog);
                Filter.AccessibleName = Remote ? "Uzak disk süzgeci" : "Disk süzgeci";
                Clear = Tool("Temizle", clear);
                Open = Remote ? null : Tool("Dosyanın yerini aç", () => f.OpenDiskRow(Grid.Selected as DiskRow));
                Hide = new CheckBox { Text = "Windows'un kendi işlerini gizle", Checked = true, AutoSize = true, Margin = new Padding(8, 8, 3, 3) };
                Hide.CheckedChanged += delegate { Show(); };
                if (Remote) f.AddTab(Tab, name, Grid, Start, Filter, Clear);
                else f.AddTab(Tab, name, Grid, Start, Filter, Clear, Open);
                Start.Parent.Controls.Add(Hide);
                f.tabs.SelectedIndexChanged += delegate { if (f.tabs.SelectedIndex == Tab) Show(); };
            }

            public IEnumerable<DiskRow> Shown()
            {
                string windir = Windir();
                bool hide = Hide.Checked && Only == null; // "yalnizca bunu" secildiyse Windows'unki de olsa gorunur
                HashSet<string> trusted = f.DiskTrusted();
                string only = Only, folder = OnlyFolder == null ? null : OnlyFolder.TrimEnd('\\') + "\\";
                return Act.Rows.Values.Where(r => (!hide || !DiskActivity.Windows(r, windir)) && (only != null ? string.Equals(r.Program, only, StringComparison.OrdinalIgnoreCase) : !Hidden.Contains(r.Program) && !trusted.Contains(r.Program)) &&
                    (folder == null || r.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)));
            }

            List<DiskRow> seen = new List<DiskRow>();   // son gosterimde suzgecten gecenler

            public void Show()
            {
                List<ListViewItem> rows = new List<ListViewItem>();
                seen = Shown().ToList();
                // Sayfa gorunmuyorsa liste kurulmaz; sayfaya gecince yeniden cagrilir
                if (f.tabs.SelectedIndex != Tab && Grid.Items.Count == 0) return;
                foreach (DiskRow r in seen.OrderByDescending(r => r.Last).Take(MaxDiskShown))
                    rows.Add(Grid.Row(r.Key, r, r.Program, r.File, r.Folder, r.What, Cell(r.ReadBytes, r.ReadBytes == 0 ? "" : Amount(r.ReadBytes)), Cell(r.WriteBytes, r.WriteBytes == 0 ? "" : Amount(r.WriteBytes)),
                        Cell(r.Reads + r.Writes, (r.Reads + r.Writes).ToString()), Cell(r.First.Ticks, r.First.ToString("HH:mm:ss")), Cell(r.Last.Ticks, r.Last.ToString("HH:mm:ss"))));
                Grid.Show(rows);
                f.Describe();
            }

            void HideProgram(string program, bool trust)
            {
                if (string.Equals(Only, program, StringComparison.OrdinalIgnoreCase)) Only = null;
                if (trust) { Hidden.Remove(program); f.SetDiskTrust(program, true); f.ShowDiskIo(); }
                else { Hidden.Add(program); Show(); }
            }

            void SetOnly(string program, string folder) { Only = program; OnlyFolder = folder; Show(); }

            /// Gizlenenler ve "yalnizca" suzgecleri: isareti kaldirilan kalkar
            public void FilterDialog()
            {
                List<PickItem> items = new List<PickItem>();
                if (Only != null) items.Add(new PickItem { Text = "Yalnızca bu program izleniyor: " + Only, Checked = true, Tag = "only" });
                if (OnlyFolder != null) items.Add(new PickItem { Text = "Yalnızca bu klasör izleniyor: " + OnlyFolder, Checked = true, Tag = "folder" });
                foreach (string p in Hidden.OrderBy(x => x)) items.Add(new PickItem { Text = p + "   (şimdilik gizli)", Checked = true, Tag = "h|" + p });
                foreach (string p in f.DiskTrusted().OrderBy(x => x)) items.Add(new PickItem { Text = p + "   (güvenilen, hep gizli)", Checked = true, Tag = "t|" + p });
                if (items.Count == 0) { f.Say("Süzgeç yok: bütün programlar görünüyor.\n\nBir satıra sağ tıklayıp \"Yalnızca bunu izle\", \"Şimdilik gizle\" ya da \"Güven\" diyebilirsin."); return; }
                if (!PickForm.Choose(f, "Disk etkinliği süzgeci", "İşaretini kaldırdığın süzgeç kalkar. Gizlenen programların yaptıkları da toplanmaya devam eder; süzgeç kalkınca izleme başladığından beri yaptıkları görünür.", items, "Uygula")) return;
                foreach (PickItem i in items)
                {
                    if (i.Checked) continue;
                    string t = (string)i.Tag;
                    if (t == "only") Only = null;
                    else if (t == "folder") OnlyFolder = null;
                    else if (t.StartsWith("h|")) Hidden.Remove(t.Substring(2));
                    else f.SetDiskTrust(t.Substring(2), false);
                }
                f.ShowDiskIo();
            }

            string FilterText()
            {
                List<string> l = new List<string>();
                if (Only != null) l.Add("yalnızca " + Only);
                if (OnlyFolder != null) l.Add("yalnızca " + OnlyFolder + " klasörü");
                int hidden = Hidden.Count + f.DiskTrusted().Count;
                if (Only == null && hidden > 0) l.Add(hidden + " program gizli");
                return l.Count == 0 ? "" : "Süzgeç: " + string.Join(", ", l.ToArray()) + " (\"Süzgeç…\" ile kaldırılır). ";
            }

            public void Menu(ContextMenuStrip m, DiskRow r)
            {
                string p = r.Program;
                if (Only != null && string.Equals(Only, p, StringComparison.OrdinalIgnoreCase)) Item(m, "Bütün programları göster", true, () => SetOnly(null, OnlyFolder));
                else Item(m, "Yalnızca \"" + p + "\" programını izle", true, () => SetOnly(p, OnlyFolder));
                if (OnlyFolder != null) Item(m, "Bütün klasörleri göster", true, () => SetOnly(Only, null));
                else Item(m, "Yalnızca bu klasörü izle (" + Short(r.Folder) + ")", r.Folder != "", () => SetOnly(Only, r.Folder));
                Item(m, "\"" + p + "\" programını şimdilik gizle", true, () => HideProgram(p, false));
                Item(m, "\"" + p + "\" programına güven (hep gizle)", true, () => HideProgram(p, true));
                Item(m, "Süzgeç…", true, FilterDialog);
                Line(m);
                if (!Remote) Item(m, "Dosyanın yerini aç", !r.Unknown, () => f.OpenDiskRow(r));
                ToolStripMenuItem copy = Item(m, "Kopyala", true, () => { });
                Sub(copy, "Dosya adı (" + Short(r.File) + ")", !r.Unknown, () => f.Copy(r.File));
                Sub(copy, "Tam yolu (" + Short(r.Path) + ")", !r.Unknown, () => f.Copy(r.Path));
                Sub(copy, "Klasör yolu (" + Short(r.Folder) + ")", r.Folder != "", () => f.Copy(r.Folder));
                if (r.RenamedTo != "") Sub(copy, "Yeni adı (" + Short(r.RenamedTo) + ")", true, () => f.Copy(r.RenamedTo));
                Sub(copy, "Program adı (" + Short(p) + ")", true, () => f.Copy(p));
                Sub(copy, "Satırın bütün bilgisi", true, () => f.Copy(RowText(r)));
                Sub(copy, "Listedeki bütün satırlar", Grid.Items.Count > 0, () => f.Copy(string.Join("\r\n", Grid.Items.Cast<ListViewItem>().Select(x => RowText((DiskRow)x.Tag)).ToArray())));
            }

            public string Text()
            {
                DiskRow r = Grid.Selected as DiskRow;
                if (Open != null) Open.Enabled = r != null && !r.Unknown;
                Clear.Enabled = Act.Rows.Count > 0;
                string state = (Watching() ? "İzleniyor (" + (DateTime.Now - Since).ToString(@"mm\:ss") + "). " : Act.Events > 0 ? "İzleme durdu. " : "") + FilterText() + Note();
                if (r != null)
                    return state + r.Program + " → " + (r.Unknown ? "izleme başlamadan açtığı dosyalar (adı bilinmiyor)" : r.Path) + (r.RenamedTo != "" ? "\nYeni adı: " + r.RenamedTo : "") +
                        "\n" + r.What + ". Okunan " + Amount(r.ReadBytes) + " (" + r.Reads + " kez), yazılan " + Amount(r.WriteBytes) + " (" + r.Writes + " kez). İlk " + r.First.ToString("HH:mm:ss") + ", son " + r.Last.ToString("HH:mm:ss") + ".";
                List<DiskRow> shown = seen;
                string s = state;
                if (shown.Count > 0)
                {
                    var top = shown.GroupBy(x => x.Program).Select(g => new { Name = g.Key, Read = g.Sum(x => x.ReadBytes), Write = g.Sum(x => x.WriteBytes) }).ToList();
                    var w = top.OrderByDescending(x => x.Write).First();
                    var rd = top.OrderByDescending(x => x.Read).First();
                    s += shown.Count + " dosya" + (shown.Count > MaxDiskShown ? " (en son " + MaxDiskShown + " tanesi listede)" : "") + ". " +
                        (w.Write > 0 ? "En çok yazan: " + w.Name + " (" + Amount(w.Write) + "). " : "") + (rd.Read > 0 ? "En çok okuyan: " + rd.Name + " (" + Amount(rd.Read) + "). " : "");
                }
                if (Act.Dropped > 0) s += "Çok fazla olay oldu; bir kısmı listeye sığmadı. ";
                return s + (Remote
                    ? "\nUzak bilgisayarda Bekçi Yayıncı yönetici olarak açık olmalı. Yalnızca izlenir: dosyaların içine bakılmaz, o bilgisayarda hiçbir şey değiştirilemez."
                    : "\nYönetici ister. Dosyaların içine bakılmaz; yalnızca adı, boyutu ve programı görülür ve yalnızca bellekte tutulur. Pencere kapanınca ya da saatin yanına küçülünce izleme durur. İzleme başlamadan açılmış dosyaların adı bilinmeyebilir.");
            }
        }

        void SetupDiskIo()
        {
            localDisk = new DiskView(this, TabDiskIo, diskIo, false);
            localDisk.Act = NewDiskActivity();
            localDisk.Watching = () => diskMon.Running || ioFake;
            localDisk.Note = () => diskMon.Lost > 0 ? "Bazı olaylar kaçtı (disk çok yoğundu). " : "";
            localDisk.Setup("Disk etkinliği", "\"İzlemeyi başlat\"a bas; programların okuduğu, yazdığı, oluşturduğu ve sildiği dosyalar burada görünür.", ToggleDiskIo, () => { localDisk.Act = NewDiskActivity(); localDisk.Show(); });
            VisibleChanged += delegate { if (!Visible) StopDiskIo(); };
            FormClosed += delegate { diskMon.Dispose(); };
            if (IsAdmin) DiskMonitor.StopLeftover();
        }

        DiskActivity NewDiskActivity()
        {
            return new DiskActivity { ProgramOf = DiskProgram };
        }

        string DiskProgram(int pid)
        {
            if (pid == 0) return "Windows";
            if (pid == 4) return "Windows çekirdeği";
            ProgramRow p = running == null ? null : running.Find(x => x.Pids.Contains(pid));
            if (p != null) return NameOf(p).Split('(')[0].Trim();
            try { using (Process x = Process.GetProcessById(pid)) return x.ProcessName; }
            catch (ArgumentException) { return "PID " + pid + " (kapanmış)"; }
            catch (InvalidOperationException) { return "PID " + pid; }
        }

        public bool DiskWatching { get { return localDisk.Watching(); } }

        void ToggleDiskIo()
        {
            if (DiskWatching) { StopDiskIo(); return; }
            if (FakeDiskEvents != null) ioFake = true;
            else
            {
                if (!IsAdmin) { Denied("Disk etkinliğini izlemek yönetici izni istiyor."); return; }
                DevicePaths.Reset();
                int e = diskMon.Start();
                if (e != 0) { Say("İzleme başlatılamadı (Windows hata numarası " + e + ")."); return; }
            }
            localDisk.Since = DateTime.Now;
            localDisk.Start.Text = "İzlemeyi durdur";
            DrainDisk();
            Describe();
        }

        void StopDiskIo()
        {
            if (!DiskWatching) return;
            DrainDisk();
            diskMon.Stop();
            ioFake = false;
            localDisk.Start.Text = "İzlemeyi başlat";
            localDisk.Show();
        }

        /// Olcum zamanlayicisi iki saniyede bir cagirir
        void DrainDisk()
        {
            if (!DiskWatching) return;
            List<DiskEvent> got = ioFake ? FakeDiskEvents() : diskMon.Drain();
            foreach (DiskEvent e in got) localDisk.Act.Add(e);
            if (tabs.SelectedIndex == TabDiskIo) localDisk.Show();
        }

        /// Iki sayfayi da yeniler (guven listesi ikisinde de gecerli)
        void ShowDiskIo()
        {
            if (localDisk != null) localDisk.Show();
            if (remoteDisk != null) remoteDisk.Show();
        }

        DiskView DiskViewOf(Grid g) { return g == remoteDiskGrid ? remoteDisk : localDisk; }

        // ---- Guvenilen programlar ----
        public HashSet<string> DiskTrusted()
        {
            if (trustCache != null) return trustCache;
            HashSet<string> s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { if (File.Exists(TrustFile)) foreach (string l in File.ReadAllLines(TrustFile, Encoding.UTF8)) if (l.Trim() != "") s.Add(l.Trim()); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return trustCache = s;
        }

        public void SetDiskTrust(string program, bool trust)
        {
            HashSet<string> s = DiskTrusted();
            if (trust ? !s.Add(program) : !s.Remove(program)) return;
            Try(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(TrustFile));
                File.WriteAllLines(TrustFile, s.OrderBy(x => x).ToArray(), Encoding.UTF8);
            });
            trustCache = null;
        }

        void OpenDiskRow(DiskRow r)
        {
            if (r == null || r.Unknown) return;
            string path = r.RenamedTo != "" && File.Exists(r.RenamedTo) ? r.RenamedTo : r.Path;
            if (Launch != null) { Launch("explorer.exe", "/select,\"" + path + "\""); return; }
            Try(() =>
            {
                if (File.Exists(path) || Directory.Exists(path)) { using (Process.Start("explorer.exe", "/select,\"" + path + "\"")) { } }
                else if (Directory.Exists(r.Folder)) { using (Process.Start("explorer.exe", "\"" + r.Folder + "\"")) { } }
                else Say("Dosya da klasörü de artık yok.");
            });
        }

        static void Sub(ToolStripMenuItem parent, string text, bool enabled, Action click)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text.Replace("&", "&&")) { Enabled = enabled };
            i.Click += delegate { click(); };
            parent.DropDownItems.Add(i);
        }

        static string Short(string s) { return s.Length <= 45 ? s : "…" + s.Substring(s.Length - 44); }

        static string RowText(DiskRow r)
        {
            return r.Program + "\t" + (r.Unknown ? r.File : r.Path) + (r.RenamedTo != "" ? " → " + r.RenamedTo : "") + "\t" + r.What + "\tokunan " + Amount(r.ReadBytes) + " (" + r.Reads + " kez)\tyazılan " + Amount(r.WriteBytes) + " (" + r.Writes + " kez)\t" + r.First.ToString("HH:mm:ss") + "–" + r.Last.ToString("HH:mm:ss");
        }

        string DiskIoText() { return localDisk.Text(); }
    }
}
