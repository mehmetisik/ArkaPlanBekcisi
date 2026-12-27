// 1.9: tema testleri
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static double Light(Color c)
    {
        double[] v = { c.R / 255.0, c.G / 255.0, c.B / 255.0 };
        for (int i = 0; i < 3; i++) v[i] = v[i] <= 0.03928 ? v[i] / 12.92 : Math.Pow((v[i] + 0.055) / 1.055, 2.4);
        return 0.2126 * v[0] + 0.7152 * v[1] + 0.0722 * v[2];
    }

    static double Contrast(Color a, Color b) { double x = Light(a), y = Light(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

    static string Order(Grid g) { string s = ""; foreach (ListViewItem i in g.Items) s += i.Name + " "; return s.Trim(); }

    /// Bolumler: sira, sayi, gizleme ve secim
    static void Sections()
    {
        using (Form f = new Form { ShowInTaskbar = false })
        using (Grid g = new Grid(0, false, "Ad", 100, "Durum", 80) { Sections = new[] { new Section("Üst", Tone.Bad), new Section("Boş", Tone.Idle), new Section("Alt", Tone.Idle) } })
        {
            f.Controls.Add(g);
            f.Show();
            Func<int, List<ListViewItem>> rows = rankOfB => new List<ListViewItem>
            {
                Grid.In(2, Grid.Row("a", "A", "a", new Badge("Kapalı", Tone.Idle))), Grid.In(rankOfB, Grid.Row("b", "B", "b", new Badge("Açık", Tone.Good))), Grid.In(0, Grid.Row("c", "C", "c", new Badge("Açık", Tone.Good)))
            };
            g.Show(rows(0));
            Check(Order(g) == "#0 b c #2 a" && g.Items["#0"].Text.EndsWith("(2)"), "bolumler onem sirasinda, bos bolum yok");
            g.Items["b"].Selected = true;
            g.Show(rows(2));
            Check(Order(g) == "#0 c #2 a b" && (string)g.Selected == "B", "durumu degisen satir bolum degistirir, secim kalir");
            Rectangle r = g.Items["#2"].Bounds;
            IntPtr at = new IntPtr((r.Y + r.Height / 2) << 16 | 20);
            // Bas bosken fareyi birakma iletisi kuyrukta bulunmali: once birak, sonra bas
            PostMessage(g.Handle, 0x202, IntPtr.Zero, at);
            SendMessage(g.Handle, 0x201, new IntPtr(1), at);
            Application.DoEvents();
            Check(Order(g) == "#0 c #2" && g.Selected == null, "basliga tiklayinca bolum gizlenir: " + Order(g));
            g.Show(rows(2));
            Check(Order(g) == "#0 c #2", "yenilenince gizli kalir");
            f.Close();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

    static void Look(MainForm f, string stem, string temp)
    {
        foreach (Palette p in new[] { Theme.Light, Theme.DarkColors })
        {
            double least = 99;
            foreach (Color back in new[] { p.Back, p.Side, p.Surface, p.Select, p.Button, p.Hover, p.Busy, p.Heavy, p.Off }) least = Math.Min(least, Contrast(p.Text, back));
            foreach (Color back in new[] { p.Back, p.Side, p.Surface, p.Header, p.Off, p.Select }) least = Math.Min(least, Contrast(p.Muted, back));
            least = Math.Min(least, Contrast(p.Accent, p.Header));
            Check(least >= 4.5, "yazilar okunur (en dusuk karsitlik " + least.ToString("0.0") + ")");
        }
        foreach (Tone t in new[] { Tone.Good, Tone.Warn, Tone.Bad }) Check(Contrast(Badge.Ink(t), Badge.Fill(t)) >= 4.5, "etiket okunur: " + t);
        Sections();
        string file = temp + @"\ui\tema.txt";
        Grid g = Find<Grid>(f, x => x.Columns[0].Text == "Servis");
        for (int round = 0; round < 2; round++)
        {
            bool was = Theme.Dark;
            Button b = Find<Button>(f, x => x.Text == "Açık tema" || x.Text == "Koyu tema");
            b.PerformClick();
            Application.DoEvents();
            Check(Theme.Dark != was && File.ReadAllText(file) == (Theme.Dark ? "koyu" : "acik") && b.Text.Contains(Theme.Dark ? "Açık" : "Koyu"), "tema degisir ve hatirlanir" + (Theme.Dark != was ? "" : " (dugme calismadi: gorunur " + b.Visible + ", basilabilir " + b.CanSelect + ", pencere " + f.Visible + "/" + f.Enabled + "/" + f.WindowState + ")"));
            bool all = g.BackColor == Theme.Now.Surface && f.BackColor == Theme.Now.Back;
            foreach (Line i in g.Items) if (i.Head == null) all &= i.BackColor == Theme.Now.Surface || i.BackColor == Theme.Now.Off;
            Check(all, "liste satirlari yeni renge gecer");
            string s = stem + (Theme.Dark ? "koyu-" : "acik-");
            foreach (int i in new[] { MainForm.TabPrograms, MainForm.TabNetwork, MainForm.TabStartup, MainForm.TabTasks, MainForm.TabServices, MainForm.TabLight, MainForm.TabExtensions, MainForm.TabRemote, MainForm.TabSecurity, MainForm.TabGuard, MainForm.TabChanges }) { f.SelectTab(i); Application.DoEvents(); Wait(() => false, 150); Print(f, s + i + ".png"); }
            AboutForm.Open(f);
            Application.DoEvents();
            Print(AboutForm.Current, s + "hakkinda.png");
            AboutForm.Current.Close();
            using (Dialog d = Dialog.Make("Google Çeviri kapatılsın mı?\n\nKaydetmediğin işler varsa önce programın kendisinden kaydet.", MainForm.Title, true))
            {
                d.Show(f);
                Wait(() => false, 300);
                Check(((Button)d.CancelButton).Text == "Hayır" && d.ActiveControl == d.CancelButton as Control, "sorularda varsayilan yanit Hayir");
                Panel box = Find<Panel>(d, z => z.Controls.Count == 1 && z.Controls[0] is Label);
                Check(box != null && box.Controls[0].Bottom <= box.Height && box.Controls[0].Right <= box.Width, "soru yazisi kesilmez");
                Print(d, s + "soru.png");
                d.Close();
            }
        }
        using (Dialog d = Dialog.Make(string.Join("\n", new string[90]).Replace("\n", "satır\n"), MainForm.Title, false))
        {
            d.Show(f);
            Wait(() => false, 200);
            Panel box = Find<Panel>(d, z => z.AutoScroll);
            Check(box != null && box.VerticalScroll.Visible && d.Height < Screen.PrimaryScreen.WorkingArea.Height, "uzun yazi kaydirilir, dugme ekranda kalir");
            d.Close();
        }
        Searching(f, stem);
        Tray(f, stem);
        Theme.Load(file);
        Check(Theme.Dark == (File.ReadAllText(file) == "koyu"), "secilen tema acilista yuklenir");
        f.Size = f.MinimumSize;
        Application.DoEvents();
        Print(f, stem + "kucuk.png");
    }
}
