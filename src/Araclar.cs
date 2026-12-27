// "Araçlar" sekmesi: dugmeye basinca bir kez calisan kucuk kolayliklar. Arka planda hicbir sey birakmazlar.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    /// Windows 11'de saatin yanindaki simgeler. Ayarlar > Gorev cubugu > "Diger sistem tepsisi simgeleri" ile ayni yer.
    public static class TrayIcons
    {
        // Testler gercek ayara dokunmasin diye degistirilebilir
        public static string Key = @"Control Panel\NotifyIconSettings";
        const string Value = "IsPromoted"; // 1: hep gorunur; 0 ya da yok: ok kutusunda

        /// Gizli simgelerin kayit adi ve asil degeri ("yok" ya da sayi). Windows bu ayari tanimiyorsa null.
        static Dictionary<string, string> Find()
        {
            using (RegistryKey root = Registry.CurrentUser.OpenSubKey(Key))
            {
                if (root == null) return null;
                Dictionary<string, string> all = new Dictionary<string, string>();
                foreach (string name in root.GetSubKeyNames())
                    using (RegistryKey k = root.OpenSubKey(name))
                    {
                        object v = k == null ? 1 : k.GetValue(Value);
                        if (v == null) all[name] = "yok";
                        else if (v is int && (int)v != 1) all[name] = v.ToString();
                    }
                return all;
            }
        }

        /// -1: bu Windows'ta boyle bir ayar yok
        public static int Hidden() { Dictionary<string, string> h = Find(); return h == null ? -1 : h.Count; }

        static Dictionary<string, string> Load(string file)
        {
            Dictionary<string, string> all = new Dictionary<string, string>();
            if (!File.Exists(file)) return all;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length == 2) all[p[0]] = p[1];
            }
            return all;
        }

        static void Save(string file, Dictionary<string, string> all)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, new List<string>(new List<KeyValuePair<string, string>>(all).ConvertAll(x => x.Key + "\t" + x.Value)).ToArray(), Encoding.UTF8);
            Yedek.Save(file);
        }

        public static bool Ours(string file) { return Load(file).Count > 0; }

        /// Gizli olanlarin hepsini gosterir; asil degerler once dosyaya yazilir
        public static int ShowAll(string file)
        {
            Dictionary<string, string> hidden = Find();
            if (hidden == null || hidden.Count == 0) return 0;
            Dictionary<string, string> kept = Load(file);
            foreach (KeyValuePair<string, string> x in hidden) kept[x.Key] = x.Value;
            Save(file, kept);
            foreach (string name in hidden.Keys)
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key + "\\" + name, true))
                    if (k != null) k.SetValue(Value, 1, RegistryValueKind.DWord);
            return hidden.Count;
        }

        /// Yalnizca buradan gosterilenleri yeniden gizler
        public static int Restore(string file)
        {
            int n = 0;
            foreach (KeyValuePair<string, string> x in Load(file))
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key + "\\" + x.Key, true))
                {
                    if (k == null || !1.Equals(k.GetValue(Value))) continue; // program kaldirilmis ya da kullanici sonradan degistirmis
                    int old;
                    if (int.TryParse(x.Value, out old)) k.SetValue(Value, old, RegistryValueKind.DWord);
                    else k.DeleteValue(Value, false);
                    n++;
                }
            // Bos dosya kalir: silinirse Yedek onu geri getirir
            Save(file, new Dictionary<string, string>());
            return n;
        }
    }

    /// Acilip kapanan kolayliklar. Hafiflet'in saklama kodunu kullanir: orada "Kapali" yazmak burada kolayligi acmaktir.
    public static class Handy
    {
        const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        // Bos deger, Windows 11'in kisa menusunu saglayan bileseni bu kullanici icin devre disi birakir
        public static readonly Tweak Menu = new Tweak { Id = "arac-klasik-menu" }.Set("HKCU", @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "", null);
        public static readonly Tweak Extensions = new Tweak { Id = "arac-uzantilar" }.Set("HKCU", Explorer, "HideFileExt", 0, 1);
        public static readonly Tweak EndTask = new Tweak { Id = "arac-gorevi-sonlandir" }.Set("HKCU", Explorer + @"\TaskbarDeveloperSettings", "TaskbarEndTask", 1, null);
        public static readonly Tweak Clipboard = new Tweak { Id = "arac-pano-gecmisi" }.Set("HKCU", @"Software\Microsoft\Clipboard", "EnableClipboardHistory", 1, null);
        public static readonly Tweak ThisPc = new Tweak { Id = "arac-bu-bilgisayar" }.Set("HKCU", Explorer, "LaunchTo", 1, null);
        public static readonly Tweak Hidden = new Tweak { Id = "arac-gizli-dosyalar" }.Set("HKCU", Explorer, "Hidden", 1, 2);
        // Windows'un "Isaretci hassasiyetini artir" kutusu; uc deger birlikte degisir
        public static readonly Tweak Mouse = new Tweak { Id = "arac-fare-ivmesi" }.Set("HKCU", @"Control Panel\Mouse", "MouseSpeed", "0", "1").Set("HKCU", @"Control Panel\Mouse", "MouseThreshold1", "0", "6").Set("HKCU", @"Control Panel\Mouse", "MouseThreshold2", "0", "10");
        public static readonly Tweak FullShutdown = new Tweak { Id = "arac-tam-kapanma" }.Set("HKLM", @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0, 1);

        /// Kayit defterine yazilan fare ayari oturuma da uygulansin; testler degistirir
        public static Action ApplyMouse = () =>
        {
            int[] v = new int[3];
            string[] names = { "MouseThreshold1", "MouseThreshold2", "MouseSpeed" };
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Mouse"))
                for (int i = 0; i < 3; i++) int.TryParse(Convert.ToString(k == null ? null : k.GetValue(names[i])), out v[i]);
            SystemParametersInfo(4, 0, v, 2); // SPI_SETMOUSE, SPIF_SENDCHANGE
        };

        public static Func<bool> FlushDns = DnsFlushResolverCache;
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action, int param, int[] value, int winIni);
        [DllImport("dnsapi.dll")] static extern bool DnsFlushResolverCache();

        public static bool IsOn(Tweak t, WindowsStore store) { return Tweaks.Read(t, store) == States.Kapali; }

        public static void Set(Tweak t, bool on, WindowsStore store)
        {
            Tweaks.Write(t, on ? States.Kapali : States.Acik, store);
            if (IsOn(t, store) != on) throw new InvalidOperationException("Windows değişikliği kabul etmedi.");
            if (!on && t == Menu)
            {
                // Bos kalan anahtar da asil bileseni golgeler
                string path = t.Values[0].Path;
                DeleteEmpty(path);
                DeleteEmpty(Path.GetDirectoryName(path));
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // acik klasorler yenilensin
        }

        static void DeleteEmpty(string path)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(path)) if (k == null || k.ValueCount + k.SubKeyCount > 0) return;
            Registry.CurrentUser.DeleteSubKey(path, false);
        }

        /// Testler gercek gorev cubugunu kapatmasin diye degistirilebilir. false: yeniden acilmadi
        public static Func<bool> RestartShell = RestartExplorer;

        static int ShellPid() { int pid = 0; IntPtr h = GetShellWindow(); if (h != IntPtr.Zero) GetWindowThreadProcessId(h, out pid); return pid; }

        static bool RestartExplorer()
        {
            int old = ShellPid();
            if (old != 0)
                using (Process p = Process.GetProcessById(old))
                {
                    if (!p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Görev çubuğunu Windows Gezgini değil, başka bir program yönetiyor.");
                    p.Kill();
                    p.WaitForExit(5000);
                }
            // Windows onu kendisi yeniden baslatir; baslatmazsa biz baslatiriz
            for (int i = 0; i < 60; i++)
            {
                int now = ShellPid();
                if (now != 0 && now != old) return true;
                if (i == 25) using (Process.Start("explorer.exe")) { }
                Thread.Sleep(200);
            }
            return false;
        }

        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int what, int flags, IntPtr a, IntPtr b);
    }

    public partial class MainForm
    {
        /// Acilip kapanan arac. On: kolaylik uygulanmis mi; Set: uygular ya da asil haline getirir; Ours: buradan mi uygulandi
        class Flip
        {
            public Func<bool> On, Ours, Usable, Admin;
            public Action<bool> Set;
            public Action After;
            public string Title, DoText = "Aç", UndoText = "Kapat", OnText = "✓ Açık", OffText = "Kapalı";
            public Label State; public Button Button; public bool Restart;
        }
        readonly List<Flip> flips = new List<Flip>();
        Button shellAgain, toolsBack, dnsButton;
        Label shellState, dnsState;
        readonly Font toolFont = new Font("Segoe UI Semibold", 11f);
        TableLayoutPanel tools;
        Label iconState;
        Button iconShow, iconBack;
        string iconFile;
        /// Testler: yonetici sorusu sorulmadan sahte ayarlarla denensin
        public static bool PretendAdmin;

        readonly List<KeyValuePair<FlatTool, TableLayoutPanel>> groups = new List<KeyValuePair<FlatTool, TableLayoutPanel>>();
        readonly FlowLayoutPanel groupBar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 6) };
        Panel toolBox;
        Label netInfo, netTestState, renewState, lastText;
        Button netTest, renew;

        void SetupTools(string folder)
        {
            iconFile = Path.Combine(folder, "simgeler.txt");
            int build = Tweaks.Build10();
            toolBox = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12, 0, 0, 0), Margin = new Padding(0) };

            Group("Genel");
            iconShow = Tool("Hepsini göster", () => RunIcons(true));
            iconBack = Tool("Eski haline getir", () => RunIcons(false));
            iconState = AddTool("Saatin yanındaki simgeleri göster", "Ok kutusunda gizlenen simgeleri saatin yanına çıkarır. Yeni program kurunca onu bir kez açıp yeniden bas.", iconShow, iconBack);
            AddFlip(Handy.Menu, "Klasik sağ tık menüsü", "Sağ tıklayınca \"Diğer seçenekleri göster\"e basmadan eski, tam menü açılır.", build >= 22000).Restart = true;
            AddFlip(Handy.Clipboard, "Pano geçmişi (Win+V)", "Son kopyaladıklarını saklar; Win+V ile seçip yapıştırırsın. Bilgisayar kapanınca silinir.", build >= 17763);
            Flip mouse = AddFlip(Handy.Mouse, "Fare ivmesini kapat", "İmleç, fareyi ne kadar hızlı değil ne kadar çektiğine göre gider. Oyunda nişan almak kolaylaşır.", true);
            mouse.After = () => Handy.ApplyMouse();

            Group("Gezgin");
            AddFlip(Handy.Extensions, "Dosya uzantılarını göster", "Dosya adının sonunu da gösterir; \"fatura.pdf.exe\" gibi sahte dosyalar kolay fark edilir.", true);
            AddFlip(Handy.Hidden, "Gizli dosya ve klasörleri göster", "AppData gibi gizli klasörler görünür; Windows'un korunan dosyaları yine gizli kalır. Görünmezse F5'e bas.", true);
            AddFlip(Handy.ThisPc, "Gezgin \"Bu bilgisayar\"da açılsın", "Klasör penceresi, son kullanılanlar yerine disklerin göründüğü sayfadan başlar.", true);
            SetupLockTool();
            SetupTraceTool(); // 2.15

            Group("Sistem");
            AddFlip(Handy.EndTask, "Görev çubuğunda \"Görevi sonlandır\"", "Donan programı görev çubuğundaki simgesine sağ tıklayıp kapatırsın. Kaydedilmemiş işler kaybolur.", build >= 22631);
            shellAgain = Tool("Yeniden başlat", () => RestartShell(""));
            shellState = AddTool("Görev çubuğunu yeniden başlat", "Görev çubuğu ya da masaüstü donunca bilgisayarı kapatıp açmadan düzeltir.", shellAgain);
            AddFlip(Handy.FullShutdown, "Tam kapanma (hızlı başlatma kapalı)", "\"Kapat\" deyince Windows tamamen kapanır; birikmiş yavaşlığı önler, açılış birkaç saniye uzar. Yönetici izni ister.", true);
            SetupPrint();

            Group("Hız ve disk");
            AddCustom("Yüksek performans güç planı", "İşlemci düşük hıza inmez, programlar daha akıcı çalışır. Biraz fazla elektrik harcar; kapatınca önceki planın döner.",
                Power.HighOn, Power.SetHigh, Power.HighOurs, Power.HighUsable, () => false);
            Flip hiber = AddCustom("Hazırda bekletme dosyasını kaldır", "Bellek kadar yer kaplayan hiberfil.sys silinir. Uyku modu çalışır; \"Hazırda beklet\" ve hızlı başlatma çalışmaz. Yönetici izni ister.",
                Power.HiberRemoved, Power.SetHiberRemoved, Power.HiberOurs, Power.HiberUsable, () => true);
            hiber.DoText = "Kaldır"; hiber.UndoText = "Geri getir"; hiber.OnText = "✓ Kaldırıldı"; hiber.OffText = "Duruyor";
            SetupTempClean();
            SetupCleanTools(); // 2.14: "Temizlik" bolumu

            Group("Ağ");
            Button copy = Tool("Kopyala", () => Copy(netInfo.Text));
            Button again = Tool("Yenile", ShowNet);
            AddTool("Ağ bilgisi", "Okunuyor…", copy, again);
            netInfo = lastText;
            netInfo.Tag = null; // bilginin kendisi: soluk degil
            netTest = Tool("Dene", TestNet);
            netTestState = AddTool("Bağlantıyı dene", "İnternet yoksa sorunun modemde mi, internette mi, adres çözmede mi olduğunu söyler. Modeme ve 1.1.1.1'e ping gönderir.", netTest);
            dnsButton = Tool("Temizle", FlushDns);
            netTest.AccessibleName = "Bağlantıyı dene";
            dnsButton.AccessibleName = "İnternet adres önbelleği";
            dnsState = AddTool("İnternet adres önbelleğini temizle", "Site açılmıyor ya da eski haliyle açılıyorsa işe yarar. Hiçbir ayar değişmez.", dnsButton);
            renew = Tool("Yenile", RenewIp);
            renew.AccessibleName = "IP adresini yenile";
            renewState = AddTool("IP adresini yenile", "Modemden yeni adres alır; \"Sınırlı bağlantı\" ya da modem değişince işe yarar. İnternet birkaç saniye kesilir. Yönetici izni ister.", renew);
            Flip fast = AddCustom("Hızlı DNS (Cloudflare 1.1.1.1)", DnsSpeedNote,
                Net.FastOn, Net.SetFast, Net.FastOurs, Net.FastUsable, () => true);
            SetupDnsSpeed(fast); // 2.14: ayni kartta "Hızları ölç"

            // 2.11: Windows'un kendi onarim araclari; gorunur bir pencerede bir kez calisir
            Group("Onarım");
            string drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\');
            Action none = () => { };
            Button sfc = Tool("Başlat", none), dism = Tool("Başlat", none), chk = Tool("Denetle", none), mem = Tool("Başlat", none);
            sfc.AccessibleName = "Sistem dosyalarını onar"; dism.AccessibleName = "Windows görüntüsünü onar"; chk.AccessibleName = "Diski denetle"; mem.AccessibleName = "Bellek testi";
            Label sfcState = AddTool("Sistem dosyalarını onar (SFC)", "Bozulmuş Windows dosyalarını bulup düzeltir. Garip hatalar, açılmayan Windows parçaları için ilk denenecek şey. 10-20 dakika sürer, yönetici izni ister.", sfc);
            Label dismState = AddTool("Windows görüntüsünü onar (DISM)", "SFC düzeltemediyse önce bunu çalıştır, sonra SFC'yi tekrar. Sağlam dosyaları Windows Update'ten indirir; internet ister, 15-30 dakika sürer.", dism);
            Label chkState = AddTool("Diski denetle (" + drive + ")", "Dosya sisteminde hata var mı bakar; yalnızca okur, hiçbir şeyi değiştirmez. Hata bulursa düzeltme yolunu söyler. Yönetici izni ister.", chk);
            Label memState = AddTool("Bellek (RAM) testi", "Sık mavi ekran ve rastgele çökmelerde belleği dener. Bilgisayar yeniden başlayınca test edilir (10-20 dk); sonucu açılınca bildirim olarak gelir.", mem);
            sfc.Click += delegate { RunRepair(sfcState, "sfc /scannow", "Sistem dosyaları denetlensin mi?\n\nSiyah bir pencere açılır; 10-20 dakika sürer. Bitince sonucu o pencerede okursun. Bu sırada bilgisayarı kullanabilirsin."); };
            dism.Click += delegate { RunRepair(dismState, "DISM /Online /Cleanup-Image /RestoreHealth", "Windows görüntüsü onarılsın mı?\n\nSiyah bir pencere açılır; 15-30 dakika sürer ve internetten dosya indirebilir. Yüzde bir süre takılı kalabilir, bu normal."); };
            chk.Click += delegate { RunRepair(chkState, "chkdsk " + drive, drive + " diski denetlensin mi?\n\nYalnızca okur, hiçbir şeyi değiştirmez. Siyah bir pencere açılır, birkaç dakika sürer."); };
            SetupBackupTools(); // 2.13: "Yedek" bolumu
            SetupShadowTool(); // 2.15: ayni bolumde geri yukleme alani
            mem.Click += delegate { RunRepair(memState, null, "Bellek testi aracı açılsın mı?\n\nWindows Bellek Tanılama açılır; \"Şimdi yeniden başlat\" ya da \"Sonraki açılışta\" seçersin. Yeniden başlatmadan önce açık işlerini kaydet."); };

            TableLayoutPanel head = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(12, 0, 0, 0), Margin = new Padding(0) };
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            head.Controls.Add(new Label { Text = "Düğmesine basınca bir kez çalışır, arka planda hiçbir şey bırakmaz. Açıp kapattıklarının asıl ayarı saklanır, aynen geri gelir.", Tag = "soluk", AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 4, 12, 0) }, 0, 0);
            toolsBack = Tool("Araçları eski haline getir", ToolsBack);
            toolsBack.Margin = new Padding(0, 0, 5, 0);
            head.Controls.Add(toolsBack, 1, 0);
            head.Controls.Add(groupBar, 0, 1);
            head.SetColumnSpan(groupBar, 2);

            TableLayoutPanel page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(head, 0, 0);
            page.Controls.Add(toolBox, 0, 1);
            Page p = new Page("Araçlar");
            p.Controls.Add(page);
            tabs.Add(p);
            ShowGroup(groups[0].Value);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabTools) ShowTools(); };
        }

        /// Yeni bolum: sonraki AddTool'lar buraya eklenir
        void Group(string name)
        {
            tools = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Visible = false, Padding = new Padding(0, 0, 12, 8) };
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            TableLayoutPanel g = tools;
            FlatTool b = new FlatTool { Text = name, MinimumSize = new Size(90, 0) };
            b.Click += delegate { ShowGroup(g); };
            groupBar.Controls.Add(b);
            toolBox.Controls.Add(g);
            groups.Add(new KeyValuePair<FlatTool, TableLayoutPanel>(b, g));
        }

        void ShowGroup(TableLayoutPanel g)
        {
            foreach (KeyValuePair<FlatTool, TableLayoutPanel> x in groups) { x.Key.Chosen = x.Value == g; x.Value.Visible = x.Value == g; }
            toolBox.AutoScrollPosition = Point.Empty;
            if (IsHandleCreated) ShowTools(); // durumlar guncel olsun
        }

        /// Testler: gizli bolumdeki dugmeye basmadan once o bolumu acar
        public void Reveal(Control c)
        {
            foreach (KeyValuePair<FlatTool, TableLayoutPanel> x in groups) if (x.Value.Contains(c)) { ShowGroup(x.Value); Application.DoEvents(); }
        }

        /// Yeni arac eklemek icin: baslik (yaninda durum), aciklama ve dugmeler. Donen yazi durumu gosterir.
        /// 2.12: her arac kendi kartinda; dugmeler her bolumde sag kenarda ayni hizada ve ayni genislikte (kullanici duzensiz buldu).
        Label AddTool(string title, string text, params Button[] buttons)
        {
            Card card = new Card { Margin = new Padding(0, tools.RowStyles.Count == 0 ? 4 : 8, 0, 0) };
            TableLayoutPanel head = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0) };
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.Controls.Add(new Label { Text = title, Font = toolFont, UseMnemonic = false, AutoSize = true, Margin = new Padding(0), Anchor = AnchorStyles.Left }, 0, 0);
            Label state = new StateLabel { Text = " ", UseMnemonic = false, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(10, 0, 0, 0) };
            head.Controls.Add(state, 1, 0);
            card.Controls.Add(head, 0, 0);
            lastText = new Label { Text = text, Tag = "soluk", UseMnemonic = false, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 4, 16, 0) };
            card.Controls.Add(lastText, 0, 1);
            FlowLayoutPanel bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0) };
            foreach (Button b in buttons) { b.MinimumSize = new Size(Math.Max(b.MinimumSize.Width, 112), b.MinimumSize.Height); b.Margin = new Padding(6, 0, 0, 0); }
            bar.Controls.AddRange(buttons);
            card.Controls.Add(bar, 1, 0);
            card.SetRowSpan(bar, 2);
            tools.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tools.Controls.Add(card, 0, tools.RowStyles.Count - 1);
            return state;
        }

        /// Onarim araci: yonetici olarak gorunur bir komut penceresi (komut null ise bellek testi). Arka planda bir sey birakmaz.
        void RunRepair(Label state, string command, string question)
        {
            if (!Ask(question)) return;
            string file = command == null ? "mdsched.exe" : "cmd.exe", args = command == null ? "" : "/k " + command;
            if (Launch != null) { Launch(file, args); state.Text = "✓ Açıldı"; return; }
            try
            {
                using (Process.Start(new ProcessStartInfo(file, args) { Verb = "runas", UseShellExecute = true })) { }
                state.Text = command == null ? "✓ Açıldı" : "✓ Pencere açıldı; sonucu orada oku";
                Note("Onarım başlatıldı › " + (command ?? "Bellek denetimi"), "Windows'un kendi onarım aracı açıldı; ne yaptığı o pencerede yazar.");
            }
            catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode != 1223) Say("Açılamadı:\n" + e.Message); }
        }

        void ShowNet()
        {
            string s = "";
            Try(() => { s = Net.Info(); });
            netInfo.Text = s == "" ? " " : s;
            netInfo.ForeColor = Theme.Now.Text;
        }

        void TestNet()
        {
            netTest.Enabled = false;
            netTestState.Text = "Deneniyor…";
            string r = null;
            Background(() => { r = Net.Test(); }, () => { netTest.Enabled = true; netTestState.Text = r == null ? " " : r; });
        }

        void RenewIp()
        {
            if (!IsAdmin && !PretendAdmin) { Denied("IP adresini yenilemek yönetici izni istiyor."); return; }
            if (!Ask("IP adresi yenilensin mi?\n\nİnternet birkaç saniye kesilir; süren indirmeler yarıda kalabilir.")) return;
            renew.Enabled = false;
            renewState.Text = "Yenileniyor…";
            string r = null;
            Background(() => { r = Net.Renew(); }, () => { renew.Enabled = true; renewState.Text = r ?? " "; ShowNet(); Note("Ağ › IP adresi yenilendi", r ?? ""); });
        }
        /// Kayit defteri ayari: asil degerler Hafiflet'in kodu ile saklanir
        Flip AddFlip(Tweak t, string title, string text, bool usable)
        {
            return Add(new Flip
            {
                Title = title, On = () => Handy.IsOn(t, store), Set = on => Handy.Set(t, on, store), Ours = () => Tweaks.Ours(t),
                Usable = () => usable, Admin = () => t.NeedsAdmin
            }, text);
        }

        Flip AddCustom(string title, string text, Func<bool> on, Action<bool> set, Func<bool> ours, Func<bool> usable, Func<bool> admin)
        {
            return Add(new Flip { Title = title, On = on, Set = set, Ours = ours, Usable = usable, Admin = admin }, text);
        }

        Flip Add(Flip f, string text)
        {
            f.Button = Tool(f.DoText, () => Turn(f));
            f.Button.AccessibleName = f.Title;
            f.State = AddTool(f.Title, text, f.Button);
            flips.Add(f);
            return f;
        }

        bool Allowed(Flip f)
        {
            if (IsAdmin || PretendAdmin || !f.Admin()) return true;
            Denied("\"" + f.Title + "\" yönetici izni istiyor.");
            return false;
        }

        void Turn(Flip f)
        {
            if (!Allowed(f)) return;
            bool done = false;
            UseWaitCursor = true;
            Try(() => { f.Set(!f.On()); done = true; if (f.After != null) f.After(); });
            UseWaitCursor = false;
            ShowTools();
            if (done && f.Restart) RestartShell("Değişiklik, görev çubuğu yeniden başlayınca görünür. ");
        }

        void ShowTools()
        {
            ShowIcons("");
            foreach (Flip f in flips)
            {
                bool on = false, usable = false, ours = false;
                Try(() => { usable = f.Usable(); on = usable && f.On(); ours = f.Ours(); });
                f.Button.Text = on ? f.UndoText : f.DoText;
                f.Button.Enabled = usable;
                f.State.Text = !usable ? "Bu bilgisayarda gerekmiyor ya da yok." : on ? f.OnText + (ours ? "" : " (Windows'ta zaten böyleydi)") : f.OffText;
            }
            shellState.Text = dnsState.Text = " ";
            if (netInfo.Parent.Visible) ShowNet(); // Ag bolumu acikken
        }

        void ToolsBack()
        {
            if (!Ask("Araçlar sekmesinde buradan açtıkların kapatılıp ilk haline getirilsin mi?\n\nBuradan gösterilen simgeler yeniden gizlenir, sağ tık menüsünde gizlenen satırlar, PATH'ten çıkarılan kayıtlar ve geri yükleme alanının sınırı geri gelir. Zaten öyle olan ayarlara dokunulmaz. Geri Dönüşüm Kutusu'na taşınanlar oradan geri alınır.")) return;
            bool restart = false;
            List<string> skipped = new List<string>();
            foreach (Flip f in flips)
                Try(() =>
                {
                    if (!f.Ours()) return;
                    if (!IsAdmin && !PretendAdmin && f.Admin()) { skipped.Add(f.Title); return; }
                    bool was = f.On();
                    f.Set(false);
                    if (f.After != null) f.After();
                    restart |= f.Restart && was;
                });
            Try(() => { TrayIcons.Restore(iconFile); });
            int menus = 0;
            Try(() => { menus = ContextMenus.RestoreAll(); });
            if (menus > 0) menuState.Text = "✓ Sağ tık menüsü eski haline getirildi.";
            restart |= menus > 0;
            bool admin = IsAdmin || PretendAdmin;
            Try(() => { if (PathVar.OursMachine() && !admin) skipped.Add("Sistem PATH kayıtları"); if (PathVar.Restore(admin) > 0) pathState.Text = "✓ PATH eski haline getirildi."; });
            Try(() => { if (Shadow.Ours()) { if (!admin) skipped.Add("Geri yükleme noktalarının sınırı"); else if (Shadow.Restore()) shadowState.Text = "✓ Eski sınır geri geldi."; } });
            ShowPathBack(); ShowShadowBack();
            ShowTools();
            if (skipped.Count > 0) Denied("Şunlar yönetici izni istediği için eski haline getirilmedi:\n\n" + string.Join("\n", skipped.ToArray()));
            else if (restart) RestartShell("Menüdeki değişiklik, görev çubuğu yeniden başlayınca görünür. ");
        }

        void FlushDns()
        {
            bool ok = false;
            Try(() => { ok = Handy.FlushDns(); });
            dnsState.Text = ok ? "✓ Temizlendi. Siteyi yeniden açmayı dene." : "Temizlenemedi. Bilgisayarı yeniden başlatmak da aynı işi görür.";
            if (ok) Note("Ağ › DNS önbelleği temizlendi", "Windows adresleri yeniden öğrenir; geri almaya gerek yok.");
        }

        void RestartShell(string why)
        {
            if (!Ask(why + "Görev çubuğu şimdi yeniden başlatılsın mı?\n\nAçık klasör pencereleri kapanır; süren dosya kopyalama varsa önce bitmesini bekle. Öteki programlar açık kalır.")) return;
            shellAgain.Enabled = false;
            shellState.Text = "Yeniden başlatılıyor…";
            bool ok = false;
            Background(() => { ok = Handy.RestartShell(); }, () =>
            {
                shellAgain.Enabled = true;
                if (ok) Note("Görev çubuğu (Gezgin) yeniden başlatıldı", "Açık klasör pencereleri kapandı; başka bir şey değişmedi.");
                shellState.Text = ok ? "✓ Yeniden başlatıldı." : "Yeniden başlamadı. Ctrl+Shift+Esc ile Görev Yöneticisi'ni aç, \"Yeni görev çalıştır\"a explorer yaz.";
            });
        }

        void RunIcons(bool show)
        {
            string result = "";
            Try(() =>
            {
                int n = show ? TrayIcons.ShowAll(iconFile) : TrayIcons.Restore(iconFile);
                result = show ? "✓ " + n + " simge açıldı. Saatin yanında görünmeyen olursa oturumu kapatıp aç." : "✓ " + n + " simge eski haline getirildi.";
            });
            ShowIcons(result);
        }

        void ShowIcons(string result)
        {
            int n = -1;
            Try(() => { n = TrayIcons.Hidden(); });
            iconShow.Enabled = n > 0;
            Try(() => { iconBack.Enabled = TrayIcons.Ours(iconFile); });
            iconState.Text = result != "" ? result
                : n < 0 ? "Bu Windows sürümünde bu ayar yok. Windows 10'da Görev çubuğu ayarlarındaki \"tüm simgeleri göster\" seçeneğini kullan."
                : n == 0 ? "✓ Gizli simge yok, hepsi zaten açık." : "Şu an gizli kayıt: " + n + ". Artık çalışmayan programlar da sayılır.";
        }
    }
}