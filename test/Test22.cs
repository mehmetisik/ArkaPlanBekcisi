// 2.2: kapatma sorusu ve saatin yanindaki simge
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);

    /// Deneme anahtariyla cagrilir (WindowsStore.BasePath degistirilmis)
    static void AutoStarts(MainForm f, WindowsStore w)
    {
        CheckBox c = Find<CheckBox>(f, x => x.Text == "Windows açılınca başlasın");
        Check(!c.Checked && !AutoStart.Enabled(w), "otomatik baslama varsayilan olarak kapali");
        c.Checked = true;
        Check(AutoStart.Enabled(w) && c.Checked, "isaretlenince kayit eklenir");
        string place = WindowsStore.BasePath + @"\Run";
        Func<string> now = () => { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(place)) return k.GetValue(AutoStart.Name) as string; };
        string command = now();
        Entry e = new Entry { Kind = Kind.Acilis, Id = AutoStart.Id, Name = "x", Command = command, File = CommandLine.FileOf(command) };
        Check(command == "\"" + Application.ExecutablePath + "\" /saat" && Watch.IsOwn(e), "kendi kaydini tanir");
        e.File = Environment.SystemDirectory + @"\notepad.exe"; e.Command = "\"" + e.File + "\" /saat";
        Check(!Watch.IsOwn(e), "ayni adli baska program kendisi sayilmaz");
        w.Write(Kind.Acilis, AutoStart.Id, States.Kapali);
        AutoStart.Set(w, true);
        Check(AutoStart.Enabled(w), "Gorev Yoneticisi'nden kapatilmissa da acilir");
        using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(place, true)) k.SetValue(AutoStart.Name, "\"C:\\eski-2.2.exe\" /saat");
        AutoStart.Refresh();
        Check(now() == command, "yeni surum acilinca kayit yenilenir");
        Wait(() => f.Loaded && Find<Button>(f, x => x.Text == "Yenile") != null, 60000);
        c.Checked = false;
        Check(now() == null && !AutoStart.Enabled(w), "isaret kalkinca kayit silinir");
        AutoStart.Refresh();
        Check(now() == null, "kapaliyken kendiliginden acilmaz");
        Wait(() => false, 100);
        Wait(() => Find<Button>(f, x => x.Text == "Yenile") != null, 60000);
    }

    /// "/saat" ile acilis: gercek ileti dongusuyle
    static void HiddenStart(string temp)
    {
        bool seen = false, tray = false, loaded = false, shown = false;
        using (MainForm f = new MainForm(new WindowsStore(), temp + @"\saat\x.txt"))
        {
            f.StartInTray();
            f.VisibleChanged += delegate { seen |= f.Visible && !tray; };
            Timer t = new Timer { Interval = 1500 };
            int step = 0;
            t.Tick += delegate
            {
                step++;
                if (step == 1) { tray = f.InTray && !f.Visible && f.Measurements == 0; f.FromTray(-1); }
                else if (step == 2) shown = f.Visible && !f.InTray && f.Measurements > 0;
                if (step > 2 && f.Loaded || step > 30) { loaded = f.Loaded; t.Stop(); f.Close(); }
            };
            t.Start();
            Application.Run(f);
            t.Dispose();
        }
        Check(tray && !seen, "Windows ile acilinca pencere gorunmez, simge vardir, olcum yapmaz");
        Check(shown && loaded, "simgeden acilinca pencere dolar, kapatilinca program biter");
    }

    static void Tray(MainForm f, string stem)
    {
        int asked = 0, answer = 2;
        MainForm.CloseAnswer = () => { asked++; return answer; };
        try
        {
            f.SelectTab(MainForm.TabPrograms);
            f.Close();
            Application.DoEvents();
            Check(asked == 1 && f.Visible && !f.IsDisposed && !f.InTray, "kapatinca sorar, vazgecince acik kalir");
            answer = 0;
            f.Close();
            Wait(() => f.InTray, 2000);
            Check(!f.Visible && f.InTray && !f.IsDisposed, "saatin yanina kuculur, gorev cubugunda kalmaz");
            int m = f.Measurements;
            Wait(() => false, 4500);
            Check(f.Measurements == m, "gizliyken olcum durur");
            // Bir kaydi taninanlardan cikar: gizli denetim onu yeni bulup bildirmeli
            Entry some = null;
            foreach (Line i in Find<Grid>(f, x => x.Columns[0].Text == "Ad" && x.Columns.Count == 5).Items) if (i.Head == null) { some = (Entry)i.Tag; break; }
            if (some != null)
            {
                string known = System.IO.Path.GetDirectoryName(uiFile) + @"\taninanlar.txt";
                System.IO.File.WriteAllLines(known, Array.FindAll(System.IO.File.ReadAllLines(known), l => l.Split('\t').Length < 3 || l.Split('\t')[2] != some.Name));
                MainForm.LastNotice = "";
                typeof(MainForm).GetMethod("LoadEntries", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(f, null);
                Wait(() => MainForm.LastNotice != "", 30000);
                Check(MainForm.LastNotice.Contains("eklendi") && !f.Visible, "gizliyken yeni kayit bildirilir: " + MainForm.LastNotice);
            }
            PostMessage(f.Handle, RegisterWindowMessage("ArkaPlanBekcisi_Goster"), new IntPtr(1), IntPtr.Zero);
            Wait(() => f.Visible, 2000);
            Check(f.Visible && !f.InTray && f.WindowState == FormWindowState.Normal, "program yeniden acilinca pencere geri gelir");
            Wait(() => f.Measurements >= m + 2, 8000);
            Check(f.Measurements >= m + 2, "geri gelince olcum surer");

            f.WindowState = FormWindowState.Maximized;
            Application.DoEvents();
            f.WindowState = FormWindowState.Minimized;
            Wait(() => false, 500);
            m = f.Measurements;
            Wait(() => false, 2500);
            Check(f.Visible && f.ShowInTaskbar && !f.InTray && f.WindowState == FormWindowState.Minimized && f.Measurements == m, "kucultme dugmesi gorev cubugunda birakir, olcum durur");
            f.FromTray(MainForm.TabGuard);
            Application.DoEvents();
            Check(f.WindowState == FormWindowState.Maximized && f.Visible, "buyuk pencere buyuk olarak doner");
            f.WindowState = FormWindowState.Normal;
            Application.DoEvents();
            Check(asked == 2, "kucultme soru sormaz");
            f.WindowState = FormWindowState.Minimized;
            Application.DoEvents();
            answer = 0;
            f.Close();
            Wait(() => f.InTray, 2000);
            Check(asked == 3 && !f.Visible && f.InTray, "gorev cubugundan kapatinca da sorar, saatin yanina kuculebilir");
            f.FromTray(-1);
            Application.DoEvents();
            Check(f.Visible && !f.InTray && f.WindowState == FormWindowState.Normal, "oradan da eski haliyle doner");
        }
        finally { MainForm.CloseAnswer = null; }
        using (Dialog d = Dialog.Make("Program kapatılsın mı, yoksa saatin yanında çalışmaya devam mı etsin?\n\nSaatin yanındayken çok az kaynak kullanır, yarım saatte bir denetler ve yeni bir şey bulursa haber verir.", MainForm.Title, "Saatin yanına küçült", "Kapat", "Vazgeç"))
        {
            d.Show(f);
            Wait(() => false, 300);
            FlowLayoutPanel bar = Find<FlowLayoutPanel>(d, x => true);
            bool fits = bar.Controls.Count == 3;
            foreach (Control c in bar.Controls) fits &= c.Left >= 0 && c.Right <= bar.Width && c.Bottom <= bar.Height;
            Check(fits && ((Button)d.CancelButton).Text == "Vazgeç" && d.ActiveControl.Text == "Saatin yanına küçült", "kapatma sorusunun dugmeleri sigar");
            Print(d, stem + "kapat.png");
            d.Close();
        }
    }
}
