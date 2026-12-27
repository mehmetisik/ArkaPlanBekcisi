// Bekci Yayinci (2.20): izlenecek bilgisayarda (orn. oyun bilgisayari) acilir; calisan programlari, ag akisini ve disk etkinligini
// yerel agdaki Arka Plan Bekcisi'ne gonderir. YALNIZCA IZLEME: hicbir komut almaz, bu bilgisayarda hicbir seyi degistirmez.
// Hafif olsun diye: izleyen yokken hic olcum yapmaz; disk etkinligi yalnizca izleyici o sayfada "İzlemeyi başlat" deyince olculur.
// Kurulum yok, Windows acilisinda baslamaz; pencere kapaninca her sey durur.
// Derleme: DERLE.bat (yayinci\*.cs + src\Uzak.cs, Olcum.cs, Ag.cs, DiskIzle.cs, Toplam.cs, Donanim.cs). Ayni surum Arka Plan Bekcisi ile kullanilmali.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    static class Publisher
    {
        public const string Surum = "2.40";

        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (Mutex one = new Mutex(true, "BekciYayinci", out created))
            {
                // Yonetici olarak yeniden acilirken eskisi kapanana kadar bekle
                bool waited = false;
                if (!created && args.Contains("/bekle"))
                    try { waited = one.WaitOne(8000); }
                    catch (AbandonedMutexException) { waited = true; }
                if (!created && !waited)
                {
                    MessageBox.Show("Bekçi Yayıncı zaten açık.", "Bekçi Yayıncı", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // Gelistirici denemesi: /deneme <kod dosyasi> -> yalnizca 127.0.0.1, test portlari (guvenlik duvari sorusu cikmaz)
                int at = Array.IndexOf(args, "/deneme");
                if (at >= 0 && at + 1 < args.Length) { Uplink.Bind = IPAddress.Loopback; Uplink.UdpPort = 47910; Uplink.TcpPort = 47911; }
                Application.Run(new PublisherForm(one, at >= 0 && at + 1 < args.Length ? args[at + 1] : null));
            }
        }
    }

    class PublisherForm : Form
    {
        static readonly bool IsAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        readonly string codeFile;
        readonly Mutex one;
        readonly RemoteServer server = new RemoteServer();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 2000 };
        readonly Label who, code, state, self, warn;
        readonly Button again, elevate;

        // Olcum: yalnizca izleyici bagliyken
        Sampler sampler;
        readonly NetworkMonitor net = new NetworkMonitor();
        NetworkTotals totals;
        MachineTotals machine;      // olusturmasi ~1 sn isler: arka planda kurulur
        HardwareWatch hardware;    // 2.24: aygitlar, diskler, ping
        int machineTurn;            // her baglantida artar: eski baglantinin kurdugu atilir
        NotifyIcon tray;
        long[] netBefore;
        readonly Stopwatch netClock = new Stopwatch(), selfClock = new Stopwatch();
        readonly DiskMonitor disk = new DiskMonitor();
        DiskActivity act;
        bool diskRestart, wantDisk;
        Dictionary<int, string> pidNames = new Dictionary<int, string>();
        readonly Dictionary<string, string> descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        TimeSpan selfCpu;
        double selfPercent;
        string listenError;

        public PublisherForm(Mutex one, string testCodeFile)
        {
            this.one = one;
            codeFile = testCodeFile ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BekciYayinci", "kod.txt");
            NetworkMonitor.Session = "BekciYayinciAg";   // ayni bilgisayardaki Arka Plan Bekcisi'nin izlemesine dokunmasin
            DiskMonitor.Session = "BekciYayinciDisk";
            Text = "Bekçi Yayıncı " + Publisher.Surum + (IsAdmin ? " (yönetici)" : "");
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;

            TableLayoutPanel t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(16, 12, 16, 12), AutoSize = true };
            t.Controls.Add(new Label { Text = "Bu bilgisayar yerel ağdaki Arka Plan Bekçisi'nden izlenebilir.", AutoSize = true, MaximumSize = new Size(440, 0) });
            who = new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(3, 2, 3, 10) };
            t.Controls.Add(who);
            t.Controls.Add(new Label { Text = "Eşleşme kodu (izleyen bilgisayarda bir kez yazılır):", AutoSize = true });
            code = new Label { AutoSize = true, Font = new Font("Segoe UI", 24f, FontStyle.Bold), ForeColor = Color.FromArgb(0x1B, 0x6E, 0x6A), AccessibleName = "Eşleşme kodu" };
            t.Controls.Add(code);
            state = new Label { AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(3, 8, 3, 3), AccessibleName = "Durum" };
            t.Controls.Add(state);
            self = new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(3, 2, 3, 3) };
            t.Controls.Add(self);
            warn = new Label { AutoSize = true, MaximumSize = new Size(440, 0), ForeColor = Color.FromArgb(0xB0, 0x40, 0x20), Margin = new Padding(3, 8, 3, 3), Visible = !IsAdmin,
                Text = "Yönetici olarak açılmadı: yalnızca çalışan programlar gönderilir. Ağ akışı ve disk etkinliği için yönetici olarak aç." };
            t.Controls.Add(warn);
            FlowLayoutPanel buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
            elevate = new Button { Text = "Yönetici olarak aç", AutoSize = true, Visible = !IsAdmin };
            elevate.Click += delegate { Elevate(); };
            again = new Button { Text = "Yeni kod", AutoSize = true };
            again.Click += delegate { NewCode(); };
            Button close = new Button { Text = "Kapat", AutoSize = true };
            close.Click += delegate { Close(); };
            buttons.Controls.AddRange(new Control[] { elevate, again, close });
            t.Controls.Add(buttons);
            t.Controls.Add(new Label { Text = "Yalnızca izlenir: bu bilgisayarda hiçbir şey değiştirilemez. İzleyen yokken ölçüm yapılmaz. Pencere kapanınca her şey durur; Windows açılışında kendiliğinden başlamaz.", AutoSize = true, MaximumSize = new Size(440, 0), ForeColor = Color.DimGray, Margin = new Padding(3, 10, 3, 3) });
            Controls.Add(t);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            code.Text = Uplink.Pretty(server.Code = LoadCode());
            server.Hello = new RemoteHello { Tur = "merhaba", Ad = Environment.MachineName, Surum = Publisher.Surum, Yonetici = IsAdmin, Windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", Cekirdek = Environment.ProcessorCount };
            server.Connected += (ip, name) => Post(Connected);
            server.Disconnected += () => Post(Disconnected);
            server.Wished += w => Post(() => Wish(w));
            listenError = server.Start();
            who.Text = "Bu bilgisayar: " + Environment.MachineName + "  (" + string.Join(", ", Uplink.Addresses().Select(a => a.ToString()).ToArray()) + ")";
            tick.Tick += delegate { Measure(); };
            FormClosing += delegate { Shutdown(); };
            // Simge durumuna kuculunce gorev cubugundan kalkar, saatin yanina gecer
            tray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Text = "Bekçi Yayıncı" };
            tray.ContextMenu = new ContextMenu(new[] { new MenuItem("Aç", delegate { FromTray(); }), new MenuItem("Kapat", delegate { Close(); }) });
            tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) FromTray(); };
            Resize += delegate { if (WindowState == FormWindowState.Minimized && Visible) ToTray(); };
            FormClosed += delegate { tray.Dispose(); };
            ShowState();
        }

        void ToTray()
        {
            tray.Visible = true;
            Hide();
            ShowState();
        }

        void FromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            tray.Visible = false;
        }

        public bool InTray { get { return tray != null && tray.Visible; } }

        void Post(Action a)
        {
            try { if (!IsDisposed) BeginInvoke(a); }
            catch (InvalidOperationException) { } // pencere kapaniyor
        }

        string LoadCode()
        {
            try { if (File.Exists(codeFile)) { string c = Uplink.Digits(File.ReadAllText(codeFile)); if (c.Length == 6) return c; } }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return SaveCode(Uplink.NewCode());
        }

        string SaveCode(string c)
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(codeFile)); File.WriteAllText(codeFile, c); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return c;
        }

        void NewCode()
        {
            if (MessageBox.Show(this, "Yeni kod oluşturulsun mu?\n\nEski kodu bilen izleyiciler bir dahaki bağlanışta yeni kodu sormak zorunda kalır." + (server.Busy ? " Şu an bağlı olan izleyicinin bağlantısı kesilir." : ""),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            server.Code = SaveCode(Uplink.NewCode());
            code.Text = Uplink.Pretty(server.Code);
            if (server.Busy) { server.Dispose(); listenError = server.Start(); }
        }

        void Elevate()
        {
            Shutdown();
            one.ReleaseMutex();
            try { using (Process.Start(new ProcessStartInfo(Application.ExecutablePath, "/bekle") { Verb = "runas", UseShellExecute = true })) { } Close(); }
            catch (Win32Exception)
            {
                // Vazgecildi: bu pencere devam etsin
                one.WaitOne(0);
                listenError = server.Start();
                ShowState();
            }
        }

        // ---- Olcum ----
        void Connected()
        {
            sampler = new Sampler();
            sampler.Sample(); // islemci farki icin ilk olcum
            totals = new NetworkTotals();
            netBefore = null;
            if (IsAdmin && !net.Running) net.Start();
            int turn = ++machineTurn;
            ThreadPool.QueueUserWorkItem(delegate
            {
                MachineTotals m = new MachineTotals();
                Post(() => { if (turn == machineTurn && sampler != null && machine == null) machine = m; else m.Dispose(); });
            });
            hardware = new HardwareWatch();
            netClock.Restart();
            selfClock.Restart();
            using (Process me = Process.GetCurrentProcess()) selfCpu = me.TotalProcessorTime;
            tick.Start();
            ShowState();
        }

        void Disconnected()
        {
            tick.Stop();
            net.Stop();
            StopDisk();
            StopHardware();
            wantDisk = false;
            sampler = null;
            totals = null;
            machineTurn++;
            if (machine != null) { machine.Dispose(); machine = null; }
            pidNames = new Dictionary<int, string>();
            GC.Collect(); // izleyen yokken bellek de az kalsin
            ShowState();
        }

        void Wish(RemoteWish w)
        {
            wantDisk = w.Disk;
            if (hardware != null) hardware.WantInternet(w.Ping);
            if (w.Disk && IsAdmin && !disk.Running && server.Busy)
            {
                DevicePaths.Reset();
                act = new DiskActivity { Changed = new HashSet<string>(), ProgramOf = DiskProgram };
                if (disk.Start() == 0) diskRestart = true; else act = null;
            }
            else if (!w.Disk) StopDisk();
            ShowState();
        }

        void StopHardware()
        {
            if (hardware != null) { hardware.Dispose(); hardware = null; }
        }

        /// Aygit takildi/cikarildi: Windows butun pencerelere haber verir (WM_DEVICECHANGE)
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0219 && hardware != null) hardware.DevicesChanged();
        }

        void StopDisk()
        {
            disk.Stop();
            act = null;
        }

        string DiskProgram(int pid)
        {
            if (pid == 0) return "Windows";
            if (pid == 4) return "Windows çekirdeği";
            string n;
            if (pidNames.TryGetValue(pid, out n)) return n;
            try { using (Process p = Process.GetProcessById(pid)) return p.ProcessName; }
            catch (ArgumentException) { return "PID " + pid + " (kapanmış)"; }
            catch (InvalidOperationException) { return "PID " + pid; }
        }

        /// Programin gorunen adi: dosya aciklamasi (orn. "Google Chrome"), yoksa dosya adi
        string Display(ProgramRow r)
        {
            if (r.Path == null) return r.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? r.Name.Substring(0, r.Name.Length - 4) : r.Name;
            string d;
            if (descriptions.TryGetValue(r.Path, out d)) return d;
            try { d = FileVersionInfo.GetVersionInfo(r.Path).FileDescription; }
            catch (FileNotFoundException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            d = string.IsNullOrWhiteSpace(d) ? Path.GetFileNameWithoutExtension(r.Path) : d.Trim();
            descriptions[r.Path] = d;
            return d;
        }

        void Measure()
        {
            if (!server.Busy || sampler == null) return;
            List<ProgramRow> rows = sampler.Sample();
            Dictionary<int, string> names = new Dictionary<int, string>();
            foreach (ProgramRow r in rows) { string n = Display(r); foreach (int pid in r.Pids) names[pid] = n; }
            pidNames = names;
            RemoteSample s = new RemoteSample
            {
                Tur = "olcum", Islemci = Math.Round(sampler.TotalCpu, 1), BellekKullanilan = sampler.UsedMemory, BellekToplam = sampler.TotalMemory,
                Programlar = rows.Select(r => new RemoteProgram { Ad = Display(r), Kopya = r.Pids.Count, Islemci = Math.Round(r.CpuNow, 1), Ortalama = Math.Round(r.CpuAvg, 1), Bellek = r.Memory, Disk = Math.Round(r.DiskAvg) }).ToList()
            };
            if (net.Running)
            {
                double seconds = netClock.Elapsed.TotalSeconds;
                netClock.Restart();
                long[] now = NetworkMonitor.Total();
                if (netBefore != null && seconds > 0) { s.AgIndirme = Math.Max(0, now[0] - netBefore[0]) / seconds; s.AgYukleme = Math.Max(0, now[1] - netBefore[1]) / seconds; }
                netBefore = now;
                s.AgAcik = true;
                s.Ag = totals.Update(rows, net.Drain(), NetworkMonitor.Connections(), seconds).Select(n => new RemoteNet
                {
                    Ad = n.Program != null ? Display(n.Program) : n.Key == "" ? "Kapanmış programlar" : Path.GetFileNameWithoutExtension(n.Key) + " (kapandı)",
                    Indirme = Math.Round(n.Down), Yukleme = Math.Round(n.Up), Indirilen = n.TotalDown, Yuklenen = n.TotalUp, Baglanti = n.Established
                }).ToList();
            }
            if (disk.Running && act != null)
            {
                foreach (DiskEvent e in disk.Drain()) act.Add(e);
                s.DiskAcik = true;
                s.DiskYeniden = diskRestart;
                diskRestart = false;
                s.DiskKayip = disk.Lost + act.Dropped;
                s.Disk = act.TakeChanged(3000).Select(RemoteDisk.Of).ToList();
            }
            if (machine != null)
            {
                machine.Sample();
                s.Toplam = true;
                s.DiskOkuma = Math.Round(machine.DiskRead); s.DiskYazma = Math.Round(machine.DiskWrite);
                s.AgAlinan = Math.Round(machine.NetIn); s.AgGonderilen = Math.Round(machine.NetOut);
                s.Ekran = Math.Round(machine.Gpu, 1); s.EkranBellek = machine.GpuMemory;
                for (int i = 0; i < rows.Count; i++) s.Programlar[i].Ekran = Math.Round(machine.GpuOf(rows[i].Pids), 1); // ayni sirada kuruldu
            }
            if (hardware != null) hardware.Fill(s);
            if (!IsAdmin) s.Not = "Bekçi Yayıncı yönetici olarak açılmadığı için ağ akışı ve disk etkinliği gönderilemiyor; o bilgisayarda \"Yönetici olarak aç\"a bas.";
            using (Process me = Process.GetCurrentProcess())
            {
                TimeSpan cpu = me.TotalProcessorTime;
                double seconds = selfClock.Elapsed.TotalSeconds;
                selfClock.Restart();
                if (seconds > 0) selfPercent = (cpu - selfCpu).TotalSeconds / seconds / Environment.ProcessorCount * 100;
                selfCpu = cpu;
                s.KendiIslemci = Math.Round(selfPercent, 2);
                s.KendiBellek = me.WorkingSet64;
            }
            if (!server.Send(s) && act != null && s.Disk != null) foreach (RemoteDisk d in s.Disk) act.Changed.Add(d.Anahtar); // gonderilemeyen disk satirlari kaybolmasin
            self.Text = "Bu programın kullanımı: işlemci %" + s.KendiIslemci.ToString("0.0") + " · bellek " + (s.KendiBellek >> 20) + " MB";
        }

        void ShowState()
        {
            if (listenError != null) state.Text = listenError;
            else if (server.Busy)
                state.Text = "● Bağlı: " + server.Viewer + "\nGönderiliyor: çalışan programlar, aygıtlar, diskler, ping" + (IsAdmin ? ", ağ akışı" : "") + (disk.Running ? ", disk etkinliği" : wantDisk && !IsAdmin ? " (disk için yönetici gerekir)" : "") + ".";
            else state.Text = "Bekliyor. Öbür bilgisayarda Arka Plan Bekçisi > Uzak izleme > \"Ağda ara\"ya bas, bu bilgisayarı seçip \"Bağlan\"a bas.";
            state.ForeColor = server.Busy ? Color.FromArgb(0x1B, 0x6E, 0x6A) : Color.Black;
            if (!server.Busy) self.Text = "İzleyen yok: ölçüm yapılmıyor.";
            if (tray != null)
            {
                string t = "Bekçi Yayıncı: " + (listenError != null ? "çalışmıyor" : server.Busy ? "izleniyor (" + server.Viewer + ")" : "izleyen yok");
                tray.Text = t.Length > 63 ? t.Substring(0, 60) + "…" : t;
            }
        }

        void Shutdown()
        {
            tick.Stop();
            server.Dispose();
            net.Stop();
            StopHardware();
            disk.Stop();
            if (machine != null) { machine.Dispose(); machine = null; }
            if (tray != null) tray.Visible = false; // saatin yaninda hayalet simge kalmasin
        }
    }
}
