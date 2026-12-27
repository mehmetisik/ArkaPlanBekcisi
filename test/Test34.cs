// 2.18: "Disk etkinliği": hangi program hangi dosyayi okuyor/yaziyor. Gercek izleme yonetici ister; burada sahte olaylarla denenir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static DiskEvent Ev(DiskOp op, int pid, ulong obj, ulong key, long size, string name)
    {
        return new DiskEvent { Op = op, Pid = pid, Object = obj, Key = key, Size = size, Name = name, Time = DateTime.Now };
    }

    static void DiskIo(MainForm f, string stem)
    {
        // ---- Olaylar dosya satirlarina toplanir ----
        Func<string, string> dos = p => p.StartsWith(@"\Device\HarddiskVolume3\") ? @"C:\" + p.Substring(24) : p;
        DiskActivity a = new DiskActivity { Dos = dos, ProgramOf = pid => pid == 100 ? "Not Defteri" : pid == 4 ? "Windows çekirdeği" : "Oyun" };
        a.Add(Ev(DiskOp.Open, 100, 1, 0, 0, @"\Device\HarddiskVolume3\Belgeler\not.txt"));
        a.Add(Ev(DiskOp.Read, 100, 1, 50, 4096, null));
        a.Add(Ev(DiskOp.Read, 100, 1, 50, 4096, null));
        a.Add(Ev(DiskOp.Write, 100, 1, 50, 100, null));
        DiskRow r = a.Rows.Values.Single();
        Check(r.Path == @"C:\Belgeler\not.txt" && r.Program == "Not Defteri" && r.ReadBytes == 8192 && r.Reads == 2 && r.WriteBytes == 100 && r.What == "Okundu, yazıldı", "acilan dosyanin okuma ve yazmasi programina yazilir");
        a.Add(Ev(DiskOp.Name, 0, 0, 77, 0, @"\Device\HarddiskVolume3\Oyun\kayit.sav"));
        a.Add(Ev(DiskOp.Write, 200, 9, 77, 2048, null));
        Check(a.Rows.ContainsKey(@"200|C:\Oyun\kayit.sav"), "ad, dosya anahtarindan da bulunur");
        a.Add(Ev(DiskOp.Read, 200, 999, 999, 10, null));
        Check(a.Rows.Values.Any(x => x.Unknown && x.Program == "Oyun" && x.File.StartsWith("(izleme")), "adi bilinmeyen dosya ayri satirda");
        a.Add(Ev(DiskOp.NewFile, 100, 3, 0, 0, @"\Device\HarddiskVolume3\Belgeler\yeni.txt"));
        a.Add(Ev(DiskOp.Delete, 100, 3, 0, 0, @"\Device\HarddiskVolume3\Belgeler\yeni.txt"));
        a.Add(Ev(DiskOp.Rename, 100, 1, 50, 0, @"\Device\HarddiskVolume3\Belgeler\not2.txt"));
        Check(a.Rows[@"100|C:\Belgeler\yeni.txt"].What == "Silindi" && a.Rows[@"100|C:\Belgeler\not.txt"].RenamedTo == @"C:\Belgeler\not2.txt", "yeni, silinen ve adi degisen dosyalar yazilir");
        a.Add(Ev(DiskOp.Write, 4, 1, 50, 10, null));
        Check(DiskActivity.Windows(a.Rows[@"4|C:\Belgeler\not.txt"], @"C:\Windows\") && !DiskActivity.Windows(r, @"C:\Windows\") && DiskActivity.Windows(new DiskRow { Pid = 5, Path = @"C:\$Mft" }, @"C:\Windows\"), "Windows'un kendi isi ayirt edilir");
        Check(a.ReadTotal == 8202 && a.WriteTotal == 2158, "toplam okunan ve yazilan");
        Check(DevicePaths.ToDos(@"\Device\Mup\sunucu\pay\a.txt") == @"\\sunucu\pay\a.txt", "ag yolu cevrilir");

        // ---- Sayfa ----
        List<DiskEvent> queue = new List<DiskEvent>
        {
            Ev(DiskOp.Open, 100, 1, 0, 0, @"C:\Belgeler\rapor.docx"), Ev(DiskOp.Write, 100, 1, 0, 5 << 20, null),
            Ev(DiskOp.Open, 4, 2, 0, 0, Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\System32\config\SOFTWARE"), Ev(DiskOp.Write, 4, 2, 0, 4096, null)
        };
        try
        {
            f.FakeDiskEvents = () => { List<DiskEvent> x = queue; queue = new List<DiskEvent>(); return x; };
            f.SelectTab(MainForm.TabDiskIo);
            Application.DoEvents();
            Button start = Find<Button>(f, x => x.Visible && x.Text == "İzlemeyi başlat");
            start.PerformClick();
            Application.DoEvents();
            Grid g = Find<Grid>(f, x => x.Columns.Count == 9 && x.Columns[1].Text == "Dosya");
            Check(f.DiskWatching && g.Items.Count == 1 && g.Items[0].SubItems[1].Text == "rapor.docx" && g.Items[0].SubItems[3].Text == "Yazıldı" && g.Items[0].SubItems[5].Text == MainForm.Amount(5 << 20), "izleme dosyalari listeler, Windows'un isi gizli (" + g.Items.Count + ")");
            CheckBox hide = Find<CheckBox>(f, x => x.Visible && x.Text == "Windows'un kendi işlerini gizle");
            hide.Checked = false;
            Application.DoEvents();
            Check(g.Items.Count == 2, "kutu kaldirilinca Windows'un isi de gorunur");
            g.Items.Cast<ListViewItem>().First(x => x.SubItems[1].Text == "rapor.docx").Selected = true;
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains(@"→ C:\Belgeler\rapor.docx") && x.Text.Contains("yazılan " + MainForm.Amount(5 << 20) + " (1 kez)")) != null, "secilen satirin ayrintisi yazilir");
            Print(f, stem + "49.png");
            hide.Checked = true;
            queue.Add(Ev(DiskOp.Open, 200, 5, 0, 0, @"C:\Oyun\a.sav"));
            queue.Add(Ev(DiskOp.Read, 200, 5, 0, 300, null));
            start.PerformClick();
            Check(!f.DiskWatching && start.Text == "İzlemeyi başlat" && g.Items.Count == 2, "izleme durur, son olaylar da listede");

            // ---- 2.19: suzgec ve kopyalama ----
            Func<string, ContextMenuStrip> menuOf = file =>
            {
                g.SelectedItems.Clear();
                g.Items.Cast<ListViewItem>().First(x => x.SubItems[1].Text == file).Selected = true;
                Application.DoEvents();
                ContextMenuStrip m = new ContextMenuStrip();
                f.FillMenu(g, m);
                return m;
            };
            Func<ContextMenuStrip, string, ToolStripMenuItem> item = (m, text) => m.Items.OfType<ToolStripMenuItem>().First(x => x.Text.Replace("&&", "&").Contains(text));
            string writer = ((DiskRow)g.Items.Cast<ListViewItem>().First(x => x.SubItems[1].Text == "rapor.docx").Tag).Program, reader = ((DiskRow)g.Items.Cast<ListViewItem>().First(x => x.SubItems[1].Text == "a.sav").Tag).Program;
            ContextMenuStrip menu = menuOf("rapor.docx");
            ToolStripMenuItem copy = item(menu, "Kopyala");
            string[] kinds = copy.DropDownItems.Cast<ToolStripItem>().Select(x => x.Text.Split('(')[0].Trim()).ToArray();
            Check(kinds.Contains("Dosya adı") && kinds.Contains("Tam yolu") && kinds.Contains("Klasör yolu") && kinds.Contains("Program adı") && kinds.Contains("Satırın bütün bilgisi") && copy.DropDownItems[0].Text.Contains("rapor.docx"), "sag tikta neyin kopyalanacagi secilir (" + string.Join(", ", kinds) + ")");
            item(menu, "Yalnızca \"" + writer).PerformClick();
            Application.DoEvents();
            Check(g.Items.Count == 1 && ((DiskRow)g.Items[0].Tag).Program == writer && Find<Label>(f, x => x.Visible && x.Text.Contains("Süzgeç: yalnızca " + writer)) != null, "yalnizca secilen program izlenir, altta yazar");
            item(menuOf("rapor.docx"), "Bütün programları göster").PerformClick();
            Application.DoEvents();
            Check(g.Items.Count == 2, "suzgec kalkar");
            item(menuOf("a.sav"), "şimdilik gizle").PerformClick();
            Application.DoEvents();
            Check(g.Items.Count == 1 && g.Items[0].SubItems[1].Text == "rapor.docx", "program simdilik gizlenir");
            item(menuOf("rapor.docx"), "güven").PerformClick();
            Application.DoEvents();
            f.Changed(); // gercek menude sag tiklanan liste bunu kendisi yapar (Soon)
            Check(g.Items.Count == 0 && System.IO.File.ReadAllText(MainForm.TrustFile).Contains(writer) && f.OpenChanges().Any(o => o.Id == MainForm.TrustPrefix + writer), "guvenilen program hep gizli, Geri al'da da gorunur");
            Func<string, List<PickItem>, bool> pick = PickForm.Answer;
            List<PickItem> offered = null;
            PickForm.Answer = (title, items) => { offered = items; items.ForEach(i => i.Checked = false); return true; };
            try { Find<Button>(f, x => x.Visible && x.AccessibleName == "Disk süzgeci").PerformClick(); }
            finally { PickForm.Answer = pick; }
            Application.DoEvents();
            Check(offered != null && offered.Count == 2 && g.Items.Count == 2 && !System.IO.File.ReadAllText(MainForm.TrustFile).Contains(writer) && !f.OpenChanges().Any(o => o.Id.StartsWith(MainForm.TrustPrefix)), "Suzgec dugmesiyle gizlenenler yeniden acilir (" + (offered == null ? "-" : offered.Count.ToString()) + ")");
            Print(f, stem + "50.png");
            start.PerformClick();
            f.ToTray();
            Application.DoEvents();
            Check(!f.DiskWatching, "saatin yanina kuculunce disk izleme durur");
            f.FromTray(MainForm.TabDiskIo);
            Application.DoEvents();
        }
        finally { f.FakeDiskEvents = null; }
    }
}
