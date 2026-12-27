// 2.29: ortak suzgec (Suzgec.cs) ve cok satirli listede donmama.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static ToolStripMenuItem SiftItem(MainForm f, Grid g, string text)
    {
        ContextMenuStrip m = new ContextMenuStrip();
        f.FillMenu(g, m);
        return m.Items.OfType<ToolStripMenuItem>().FirstOrDefault(x => x.Text.Replace("&&", "&").Contains(text));
    }

    static void PickRow(Grid g, Func<ListViewItem, bool> which)
    {
        g.SelectedItems.Clear();
        g.Items.Cast<ListViewItem>().First(which).Selected = true;
        Application.DoEvents();
    }

    static void SiftLists(MainForm f, string stem)
    {
        // ---- Baglantilar: sahte tablo ----
        Func<List<Connection>> read = Ports.Read;
        Func<string, List<PickItem>, bool> pick = PickForm.Answer;
        try
        {
            IPAddress me = IPAddress.Parse("192.168.1.5"), a = IPAddress.Parse("93.184.216.34"), b = IPAddress.Parse("93.184.216.35");
            Ports.Read = () => new List<Connection>
            {
                new Connection { Tcp = true, Pid = 999001, Local = me, LocalPort = 50001, Remote = a, RemotePort = 443, State = Connection.Established },
                new Connection { Tcp = true, Pid = 999001, Local = me, LocalPort = 50002, Remote = b, RemotePort = 443, State = Connection.Established },
                new Connection { Tcp = true, Pid = 999002, Local = me, LocalPort = 50003, Remote = a, RemotePort = 80, State = Connection.Established }
            };
            f.SelectTab(MainForm.TabPorts);
            Application.DoEvents();
            Grid g = Find<Grid>(f, x => x.Visible && x.Columns.Count == 12 && x.Columns[1].Text == "PID");
            Func<int> mine = () => g.Items.Cast<ListViewItem>().Count(x => x.Tag is PortRow && ((PortRow)x.Tag).C.Pid > 999000);
            int all = mine();
            PickRow(g, x => x.Text == "PID 999001");
            SiftItem(f, g, "Yalnızca \"PID 999001\"").PerformClick();
            Application.DoEvents();
            Check(all == 3 && mine() == 2 && g.Items.Cast<ListViewItem>().All(x => !(x.Tag is PortRow) || x.Text == "PID 999001") && Find<Label>(f, x => x.Visible && x.Text.StartsWith("Süzgeç: yalnızca PID 999001")) != null, "baglantilarda yalnizca bir program gosterilir, altta yazar (" + all + " > " + mine() + ")");
            PickRow(g, x => x.Tag is PortRow && ((PortRow)x.Tag).C.LocalPort == 50001);
            SiftItem(f, g, "Yalnızca bu adresi göster (93.184.216.34)").PerformClick();
            Application.DoEvents();
            Check(mine() == 1, "program ve adres suzgeci birlikte calisir");
            Print(f, stem + "56.png");
            SiftItem(f, g, "Bütün programları göster").PerformClick();
            Application.DoEvents();
            Check(mine() == 2, "adres suzgeci kalir: iki programin ayni adresi");
            SiftItem(f, g, "Bütün adresleri göster").PerformClick();
            Application.DoEvents();
            PickRow(g, x => x.Text == "PID 999002");
            SiftItem(f, g, "şimdilik gizle").PerformClick();
            Application.DoEvents();
            Check(mine() == 2 && !g.Items.Cast<ListViewItem>().Any(x => x.Text == "PID 999002"), "program simdilik gizlenir");
            List<PickItem> offered = null;
            PickForm.Answer = (title, items) => { offered = items; items.ForEach(i => i.Checked = false); return true; };
            Find<Button>(f, x => x.Visible && x.AccessibleName == "Süzgeç: Bağlantılar").PerformClick();
            Application.DoEvents();
            Check(offered != null && offered.Count == 1 && mine() == 3 && Find<Label>(f, x => x.Visible && x.Text.StartsWith("Süzgeç:")) == null, "Suzgec dugmesiyle geri gelir");
        }
        finally { Ports.Read = read; PickForm.Answer = pick; }

        // ---- Suzgec dugmesi olan sayfalar ----
        foreach (int tab in new[] { MainForm.TabPrograms, MainForm.TabNetwork, MainForm.TabTraffic, MainForm.TabSuspect, MainForm.TabWatch, MainForm.TabWatchNet })
        {
            f.SelectTab(tab);
            Application.DoEvents();
            Check(Find<Button>(f, x => x.Visible && x.AccessibleName != null && x.AccessibleName.StartsWith("Süzgeç: ")) != null, "suzgec dugmesi gorunur (sayfa " + tab + ")");
        }

        // ---- Cok satirli liste pencereyi dondurmaz (2.28'de 2000 satir ~4 sn) ----
        using (Form w = new Form { ClientSize = new Size(900, 500), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, 0) })
        {
            Grid g = new Grid(1, true, "Ad", 200, "Boyut", -90);
            g.Sift = new Sift { Program = x => (string)x };
            w.Controls.Add(g);
            w.Show();
            Func<int, List<ListViewItem>> rows = from => Enumerable.Range(from, 2000).Select(i => Grid.Row("k" + i, "P" + i % 2, "dosya" + i, new KeyValuePair<double, string>(i, i + " KB"))).ToList();
            g.Show(rows(0));
            g.Items["k500"].Selected = true;
            Stopwatch s = Stopwatch.StartNew();
            g.Show(rows(300));
            long ms = s.ElapsedMilliseconds;
            Check(g.Items.Count == 2000 && g.Items[0].Name == "k2299" && g.Items[1999].Name == "k300" && g.SelectedItems.Count == 1 && g.SelectedItems[0].Name == "k500", "yenilenince siralama ve secim korunur");
            Check(ms < 1500, "2000 satir yenilenirken pencere donmaz (" + ms + " ms)");
            g.Sift.Hidden.Add("P1");
            g.Again();
            Check(g.Items.Count == 1000 && g.Has("k500") && !g.Has("k501"), "gizlenen programin satirlari gider");
        }
    }
}