// Saatin yanindaki simge: kapatma sorusunda "Saatin yanına küçült" denince pencere gizlenir (2.31: kucultme dugmesi gorev cubugunda birakir), olcum durur; yarim saatte bir kisa bir denetim yapilir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public partial class MainForm
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, int message, int action, IntPtr status);
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr least, IntPtr most);

        static readonly int wake = RegisterWindowMessage("ArkaPlanBekcisi_Goster");

        /// Program ikinci kez acilinca: gizli de olsa calisan pencereyi one getirir
        internal static void Wake(IntPtr window, bool securityTab)
        {
            AllowSetForegroundWindow(-1);
            SetForegroundWindow(window); // 2.1 ve oncesi iletiyi bilmez
            PostMessage(window, wake, new IntPtr(securityTab ? 1 : 0), IntPtr.Zero);
        }

        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
        readonly System.Windows.Forms.Timer quiet = new System.Windows.Forms.Timer { Interval = 30 * 60 * 1000 };
        FormWindowState shape = FormWindowState.Normal; // kucultulmeden onceki hali
        bool quitting, told, small;
        int trayTab = -1;                               // bildirime tiklaninca acilacak sekme
        HashSet<string> visitsKnown;
        public bool InTray { get { return tray.Visible; } }
        public static string LastNotice = "";           // testler icin

        /// Testler: kapatirken cikan soruya yanit. 0 saatin yanina kucult, 1 kapat, 2 vazgec
        public static Func<int> CloseAnswer;

        void SetupTray()
        {
            tray.Icon = appIcon;
            tray.Text = Title;
            trayMenu.Opening += delegate { Theme.PaintMenu(trayMenu); };
            Item(trayMenu, "Göster", true, () => FromTray(-1));
            Item(trayMenu, "Şimdi denetle", true, () => { if (refresh.Enabled) LoadEntries(); });
            Line(trayMenu);
            Item(trayMenu, "Programı kapat", true, Quit);
            tray.ContextMenuStrip = trayMenu;
            tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) FromTray(-1); };
            tray.BalloonTipClicked += delegate { FromTray(trayTab); };
            quiet.Tick += delegate { quiet.Interval = 30 * 60 * 1000; if (refresh.Enabled) LoadEntries(); };
            Resize += delegate
            {
                if (WindowState == FormWindowState.Minimized) { small = true; return; }
                shape = WindowState;
                if (!small) return;
                small = false;
                if (Loaded && Visible && IsHandleCreated) BeginInvoke(new Action(AskReopened)); // kucukken ertelenen soru
            };
        }

        public void ToTray()
        {
            if (IsDisposed || InTray) return;
            bool recording = OutageOn;
            StopOutages(); // pencere gorunmezken kullanicinin haberi olmadan calismasin
            tray.Visible = true;
            WindowState = FormWindowState.Minimized; // olcum ve ag dinleme burada durur
            Hide();
            timer.Stop();
            quiet.Start();
            if (recording) Notice("Saatin yanına küçülünce internet kesintisi kaydı durdu. Sürmesini istersen görev çubuğuna küçült.", TabOutage);
            else if (!told) Notice("Saatin yanında çalışmaya devam ediyor. Açmak için simgeye tıkla.", -1);
            told = true;
            // Pencere gorunmezken kullanilmayan bellek Windows'a geri verilsin
            Shrink();
        }

        static void Shrink()
        {
            GC.Collect();
            using (Process me = Process.GetCurrentProcess()) SetProcessWorkingSetSize(me.Handle, new IntPtr(-1), new IntPtr(-1));
        }

        public void FromTray(int tab)
        {
            quiet.Stop();
            if (InTray)
            {
                Show();
                WindowState = shape;
                tray.Visible = false;
                if (!timer.Enabled) { sampler.Reset(); Measure(); timer.Start(); SwitchNetwork(); }
                if (Loaded) AskReopened();
                if (Loaded && (homeFacts == null || (DateTime.Now - homeRead).TotalMinutes > 10)) LoadHome();
            }
            else if (WindowState == FormWindowState.Minimized) WindowState = shape;
            if (tab >= 0) SelectTab(tab);
            Activate();
        }

        void Notice(string text, int tab)
        {
            trayTab = tab;
            LastNotice = text;
            tray.ShowBalloonTip(10000, Title, text, tab < 0 ? ToolTipIcon.Info : ToolTipIcon.Warning);
        }

        /// Denetim bitince: pencere gizliyse yeni bulunanlari bildirir
        void TellNews()
        {
            List<Visit> odd = visits.FindAll(v => GuardRank(v) < 2);
            List<Visit> fresh = visitsKnown == null ? new List<Visit>() : odd.FindAll(v => !visitsKnown.Contains(v.Key));
            visitsKnown = new HashSet<string>(odd.ConvertAll(v => v.Key));
            if (!InTray) return;
            Shrink();
            List<Finding> found = findings.FindAll(f => f.Fresh);
            if (fresh.Count > 0) Notice(fresh[0].Name + " " + fresh[0].Browser + " tarayıcısının verilerini açtı. Sen çalıştırmadıysan bak.", TabGuard);
            else if (found.Count > 0) Notice(found[0].Entry.Name + " (" + KindText(found[0].Entry).ToLower() + ") " + (found[0].New ? "eklendi" : "değişti") + (found.Count > 1 ? " ve " + (found.Count - 1) + " kayıt daha var" : "") + ". Bakmak için tıkla.", TabSecurity);
        }

        void Quit() { quitting = true; Close(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Dosya silinip tasinirken pencere kapanmaz ve gizlenmez (2.41)
            if (SpaceWorking && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                quitting = false;
                base.OnFormClosing(e);
                Say("Disk alanı sayfasında başlattığın iş sürüyor. Bitmesini bekle ya da üstteki \"Durdur\"a bas, sonra kapat.");
                return;
            }
            // Surucu kurulurken de (2.42)
            if (DriverWorking && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                quitting = false;
                base.OnFormClosing(e);
                Say("Sürücüler sayfasında başlattığın iş sürüyor. Bitmesini bekle, sonra kapat.");
                return;
            }
            // Bilgisayar kapanirken ya da yonetici olarak yeniden acilirken sorma
            if (!quitting && e.CloseReason == CloseReason.UserClosing && (CloseAnswer != null || Answer == null))
            {
                if (WindowState == FormWindowState.Minimized) WindowState = shape; // gorev cubugundan kapatilinca soru ekranda gorunsun
                int n = CloseAnswer != null ? CloseAnswer() : Dialog.Choose(this, "Program kapatılsın mı, yoksa saatin yanında çalışmaya devam mı etsin?\n\nSaatin yanındayken çok az kaynak kullanır, yarım saatte bir denetler ve yeni bir şey bulursa haber verir.", Title, "Saatin yanına küçült", "Kapat", "Vazgeç");
                if (n != 1) e.Cancel = true;
                if (n == 0) BeginInvoke(new Action(ToTray));
            }
            base.OnFormClosing(e);
            if (!e.Cancel) tray.Visible = false; // simge saatin yaninda asili kalmasin
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ChangeWindowMessageFilterEx(Handle, wake, 1, IntPtr.Zero); // biz yoneticiyken de normal acilan kopya seslenebilsin
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == wake && wake != 0) { FromTray(m.WParam.ToInt64() == 1 ? TabSecurity : -1); return; }
            base.WndProc(ref m);
        }
    }
}
