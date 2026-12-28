// Testler kullanicinin gercek ayarlarina dokunmaz: kayit defteri icin ayri bir deneme anahtari kullanilir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using ArkaPlanBekcisi;
using Microsoft.Win32;

class FakeStore : IStore
{
    public Dictionary<string, string> Data = new Dictionary<string, string>();
    public bool Deny;
    public string Read(Kind k, string id) { string s; return Data.TryGetValue(id, out s) ? s : States.Yok; }
    public void Write(Kind k, string id, string state) { if (Deny) throw new UnauthorizedAccessException(); Data[id] = state; }
}

static partial class Test
{
    static int failed;
    static void Check(bool ok, string name) { Console.WriteLine((ok ? "tamam  " : "HATA   ") + name); if (!ok) failed++; }
    static bool Throws<T>(Action a) where T : Exception { try { a(); return false; } catch (T) { return true; } }

    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static void Print(Form f, string file)
    {
        using (Bitmap b = new Bitmap(f.Width, f.Height))
        {
            using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(f.Handle, dc, 2); g.ReleaseHdc(dc); }
            b.Save(file);
        }
    }

    static void Wait(Func<bool> until, int ms)
    {
        Stopwatch w = Stopwatch.StartNew();
        while (!until() && w.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(15); }
    }

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        if (args[0] == "/ag") return RealNetwork(args[1]);
        if (args[0] == "/nobet") return RealGuard(args[1]);
        if (args[0] == "/durum") return RealHome(args[1]);
        if (args[0] == "/duvar-ekran") return RealWallPage(args[1], args[2]);
        if (args[0] == "/duvar") return RealWall(args[1]);
        if (args[0] == "/surucu") return RealDrivers(args[1]);
        if (args[0] == "/telefon") return RealPhone(args[1]);
        string temp = Path.Combine(Path.GetTempPath(), "ArkaPlanBekcisiTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        Journal.File = Path.Combine(temp, "islemler.txt"); // 2.17: testler gercek islem gunlugune yazmasin
        Journal.Legacy = Path.Combine(temp, "geri-alinanlar.txt");
        MainForm.TrustFile = Path.Combine(temp, "disk-guvenilen.txt");
        MainForm.WatchFile = Path.Combine(temp, "uzak-bilgisayarlar.txt");
        HomeReader.Fake = GoodHome; // 2.35: acilista gercek diskler ve olay gunlugu okunmasin
        SpaceRules.Fake = NoRules; // 2.41: disk alani testleri gecici klasorde (AppData kilitlidir)
        Uplink.Bind = System.Net.IPAddress.Loopback; // testte gercek ag dinlenmez
        Uplink.UdpPort = 47910; Uplink.TcpPort = 47911;
        try
        {
            MainForm.Answer = q => !q.StartsWith(MainForm.ReopenedText) || q.Contains("Deneme "); // gercek ayarlar testte yeniden kapatilmasin
            shotStem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0])), Path.GetFileNameWithoutExtension(args[0]));
            // Gruplar birbirinden bagimsizdir, ayni anda calistirilabilir (2: ortak deneme anahtarini kullananlar)
            string group = args.Length > 1 ? args[1] : "";
            if (group == "" || group == "1") { Commands(temp); Signatures(); Log(temp); Security(temp); Light(temp); LightServices(temp); Browsers(temp); HiddenAndRemote(temp); Backup(temp); Reopened(temp); Network(); Favorites(temp); Diaries(temp); Guards(temp); Familiar(temp); }
            if (group == "" || group == "2") { RealStore(); UndoUi(temp, args[0]); }
            if (group == "" || group == "3") Ui(temp, args[0]);
            if (group == "" || group == "5") UiPhone(temp, args[0]); // 2.30: telefon sayfalari ayri, 3 ile ayni anda calisabilir
            if (group == "" || group == "6") { UiHome(temp, args[0]); UiLines(temp, args[0]); } // 2.35: Durum, 2.36: kesintiler
            if (group == "" || group == "7") UiWall(temp, args[0]); // 2.38: guvenlik duvari
            if (group == "" || group == "8") UiSpace(temp, args[0]); // 2.41: yer acma
            if (group == "" || group == "9") UiDrivers(temp, args[0]); // 2.42: surucu arama ve kurma
            if (group == "" || group == "1") HiddenStart(temp);
            if (group == "" || group == "4") Measurement(); // islemci yukunu olcer: tek basina calistirin
        }
        finally { Directory.Delete(temp, true); }
        Console.WriteLine(failed == 0 ? "Butun testler gecti" : failed + " test basarisiz");
        return failed == 0 ? 0 : 1;
    }

    static void Commands(string temp)
    {
        string sys = Environment.SystemDirectory;
        Check(CommandLine.FileOf("\"C:\\A B\\x.exe\" /gizli") == @"C:\A B\x.exe", "tirnakli komut");
        Check(CommandLine.FileOf(@"C:\Yok Olan\x.exe /a").Equals(@"C:\Yok Olan\x.exe"), "tirnaksiz, bosluklu, olmayan dosya");
        Directory.CreateDirectory(temp + @"\a b");
        File.WriteAllText(temp + @"\a b\p.exe", "");
        Check(CommandLine.FileOf(temp + @"\a b\p.exe -x y") == temp + @"\a b\p.exe", "tirnaksiz, bosluklu, var olan dosya");
        Check(CommandLine.FileOf(@"system32\svchost.exe -k x").Equals(sys + @"\svchost.exe", StringComparison.OrdinalIgnoreCase), "system32 ile baslayan");
        Check(CommandLine.FileOf(@"\SystemRoot\System32\svchost.exe").Equals(sys + @"\svchost.exe", StringComparison.OrdinalIgnoreCase), "SystemRoot");
        Check(CommandLine.FileOf("rundll32.exe C:\\X\\y.dll,Giris") == @"C:\X\y.dll", "rundll32 asil dll");
        Check(CommandLine.FileOf("rundll32.exe /d acproxy.dll,Giris").Equals(sys + @"\acproxy.dll", StringComparison.OrdinalIgnoreCase), "rundll32 secenekli");
        Check(CommandLine.FileOf("C:/A/b.exe") == @"C:\A\b.exe", "duz egik cizgi");
        Check(CommandLine.FileOf("") == "", "bos komut");
        Check(CommandLine.IsHost(sys + @"\cmd.exe"), "cmd araci sayilir");
    }

    static void Signatures()
    {
        string sys = Environment.SystemDirectory;
        FileFacts f = Signature.Get(sys + @"\notepad.exe");
        Check(f.Microsoft && f.Signed, "katalog imzali Windows dosyasi Microsoft");
        f = Signature.Get(RuntimeEnvironment.GetRuntimeDirectory() + "csc.exe");
        Check(f.Microsoft, "icinde imzali Microsoft dosyasi");
        Check(!Signature.IsMicrosoftSigner("CN=Microsoft Windows Hardware Compatibility Publisher, O=Microsoft Corporation"), "surucu onayi Microsoft sayilmaz");
        f = Signature.Get(typeof(Test).Assembly.Location);
        Check(!f.Microsoft && !f.Signed && f.Exists, "imzasiz dosya Microsoft degil");
        Check(!Signature.Get(@"C:\yok\yok.exe").Exists, "olmayan dosya");
        Check(Signature.IsMicrosoftPackage("Microsoft.YourPhone_8wekyb3d8bbwe") && !Signature.IsMicrosoftPackage("Microsoft.Sahte_abc"), "magaza yayinci kodu");
    }

    static void Log(string temp)
    {
        string file = temp + @"\alt\degisiklikler.txt";
        FakeStore s = new FakeStore();
        s.Data["x"] = States.Gecikmeli;
        ChangeLog l = new ChangeLog(file, s);
        l.Apply(Kind.Servis, "x", "Ad\tsekme", States.Elle);
        l.Apply(Kind.Servis, "x", "Ad", States.Kapali);
        l.Apply(Kind.Servis, "x", "Ad", States.Kapali);
        Check(l.Items.Count == 2, "ayni durum yeniden kaydedilmez");
        l = new ChangeLog(file, s);
        Check(l.Items.Count == 2 && l.Items[0].Old == States.Gecikmeli && l.Items[0].Name == "Ad sekme", "kayit dosyadan okunur");
        Check(Throws<InvalidOperationException>(() => l.Undo(l.Items[0])), "once yeni degisiklik geri alinir");
        l.Undo(l.Items[1]);
        Check(s.Data["x"] == States.Elle, "son degisiklik geri alindi");
        l.Undo(l.Items[0]);
        Check(s.Data["x"] == States.Gecikmeli, "ilk durum geri geldi");
        Check(new ChangeLog(file, s).Items.TrueForAll(c => c.Undone), "geri alma kaydedildi");
        s.Deny = true;
        Check(Throws<UnauthorizedAccessException>(() => l.Apply(Kind.Servis, "x", "Ad", States.Kapali)) && new ChangeLog(file, s).Items.Count == 2, "basarisiz degisiklik kayitta kalmaz");
    }

    static Entry Task(string id, string command, string publisher, bool signed)
    {
        Entry e = new Entry { Kind = Kind.Gorev, Id = id, Name = id, Command = command, File = CommandLine.FileOf(command), Publisher = publisher, Signed = signed, State = States.Acik };
        e.Host = CommandLine.IsHost(e.File);
        e.Commands.Add(command);
        return e;
    }

    static void Security(string temp)
    {
        string sys = Environment.SystemDirectory, me = typeof(Test).Assembly.Location;
        Func<string, int> n = z => Suspicion.Reasons(Task("x", z, "", true)).Count;
        Check(n("powershell.exe -w hidden -enc SQBFAFgAIAAoAE4AZQB3AC0A") == 2, "gizli ve kodlanmis komut supheli");
        Check(n("powershell.exe -NoProfile -ErrorAction SilentlyContinue -File C:\\Windows\\x.ps1") == 0, "siradan powershell supheli degil");
        Check(n("cmd.exe /c curl https://ornek.invalid/a.exe -o x.exe") == 1, "internetten indiren supheli");
        Check(n("wscript.exe %APPDATA%\\a.vbs") == 1, "kullanici klasorundeki komut dosyasi supheli");
        Check(n("C:\\Users\\x\\AppData\\Local\\Python\\pythonw.exe C:\\Users\\x\\a.pyw") == 1 && n("C:\\Users\\x\\AppData\\Local\\Python\\pythonw.exe") == 0, "python ile calisan komut dosyasi supheli");
        Check(n("\"" + sys + "\\notepad.exe\"") == 0, "Windows programi supheli degil");
        Check(n("\"" + me + "\"") >= 1, "imzasiz dosya supheli");
        string fake = temp + @"\svchost.exe";
        File.Copy(me, fake);
        Check(Suspicion.Reasons(Task("x", "\"" + fake + "\"", "", false)).Exists(r => r.Contains("Windows dosyası gibi")), "sahte Windows adi supheli");
        Entry two = Task("x", "\"" + sys + "\\notepad.exe\"", "Microsoft", true);
        two.Commands.Add("mshta.exe https://ornek.invalid/a");
        Check(Suspicion.Reasons(two).Count > 0, "ikinci islem de denetlenir");

        string file = temp + @"\guv\taninanlar.txt";
        Entry a = Task(@"\A", @"C:\P\1.2.3\a.exe", "Firma", true);
        List<Entry> all = new List<Entry> { a };
        Baseline b = new Baseline(file);
        Check(b.Check(all, false).Count == 0 && b.First, "ilk kontrol baslangic listesidir");
        a.Command = a.File = @"C:\P\1.2.4\a.exe";
        Check(new Baseline(file).Check(all, false).Count == 0, "surum guncellemesi degisiklik sayilmaz");
        Entry c = Task(@"\B", "cmd.exe\t/c\ndir", "Komut dosyası", true);
        all.Add(c);
        List<Finding> f = new Baseline(file).Check(all, false);
        Check(f.Count == 1 && f[0].New && f[0].Fresh && f[0].Status == "Yeni", "yeni gorev bulunur");
        f = new Baseline(file).Check(all, false);
        Check(f.Count == 1 && f[0].New && !f[0].Fresh, "onaylanana kadar gorunur, bir kez haber verilir");
        new Baseline(file).Approve(new[] { c });
        Check(new Baseline(file).Check(all, false).Count == 0, "taninan yeniden gosterilmez");
        c.Command = "cmd.exe /c format"; c.Commands[0] = c.Command;
        f = new Baseline(file).Check(all, false);
        Check(f.Count == 1 && f[0].Changed && f[0].Fresh && f[0].Before.Command == "cmd.exe /c dir", "taninan gorev degisince yakalanir");
        new Baseline(file).Approve(new[] { c });
        a.Publisher = "İmzasız"; a.Signed = false;
        Check(new Baseline(file).Check(all, false).Exists(x => x.Changed), "imzasi kaybolan yakalanir");
        a.Publisher = "Firma"; a.Signed = true;
        Entry hidden = Task(@"\Microsoft\Windows\Sahte", "powershell.exe -w hidden", "Microsoft", true);
        hidden.Microsoft = true;
        all.Add(hidden);
        b = new Baseline(file);
        f = b.Check(all, true);
        Check(f.Count == 1 && f[0].Suspicious && b.SeenOnlyByAdmin(hidden), "Microsoft klasorune saklanan gorev bulunur, yonetici taramasi ayirt edilir");
        Entry ms = Task(@"\Microsoft\Windows\Gercek", sys + @"\x.exe", "Microsoft", true);
        ms.Microsoft = true;
        all.Add(ms);
        Check(new Baseline(file).Check(all, true).Count == 1, "Microsoft'un kendi gorevi gosterilmez");
        Check(!Watch.IsOwn(Task(Watch.TaskPath, "\"C:\\sahte.exe\" /denetle", "", false)), "uyari gorevinin adi taklit edilemez");
        Check(Watch.Message(new List<Finding> { new Finding { Entry = c, New = true } }).Contains(@"\B"), "uyari yazisi");

        // Windows gorev tanimini kabul ediyor mu (1: TASK_VALIDATE_ONLY, kaydetmez)
        dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        s.Connect();
        string error = "";
        try { s.GetFolder("\\").RegisterTask("ArkaPlanBekcisi Deneme", Watch.Xml(me, System.Security.Principal.WindowsIdentity.GetCurrent().Name), 1, null, null, 3, null); }
        catch (Exception x) { error = x.Message; }
        Check(error == "", "uyari gorevinin tanimi gecerli " + error);
    }

    class FakeServices : ServiceAccess
    {
        public Dictionary<string, string> Start_ = new Dictionary<string, string>();
        public HashSet<string> On = new HashSet<string>();
        public string Deny = "", Order = "";
        public int Delay;
        public override string Read(string n) { string s; return Start_.TryGetValue(n, out s) ? s : States.Yok; }
        public override void Write(string n, string s) { if (n == Deny) throw new UnauthorizedAccessException(); Start_[n] = s; }
        public override bool Running(string n) { return On.Contains(n); }
        public override void Stop(string n) { Thread.Sleep(Delay); Order += "-" + n; On.Remove(n); }
        public override void Start(string n) { Thread.Sleep(Delay); Order += "+" + n; On.Add(n); }
    }

    static void LightServices(string temp)
    {
        string before = Tweaks.OriginalsFile;
        ServiceAccess real = Tweaks.Services;
        FakeServices f = new FakeServices();
        WindowsStore w = new WindowsStore();
        Tweak many = new Tweak { Id = "cok", Services = new[] { "a", "b", "c", "yok" }, ServiceOn = States.Elle }, one = new Tweak { Id = "tek", Services = new[] { "d" }, ServiceOn = States.Otomatik };
        try
        {
            Tweaks.OriginalsFile = temp + @"\servis.txt";
            Tweaks.Services = f;
            f.Start_["a"] = States.Elle; f.Start_["b"] = States.Gecikmeli; f.Start_["c"] = States.Kapali; f.Start_["d"] = States.Gecikmeli;
            f.On.Add("a"); f.On.Add("b");
            f.Deny = "b";
            Check(Throws<UnauthorizedAccessException>(() => Tweaks.Write(many, States.Kapali, w)) && f.Start_["a"] == States.Elle && f.On.Contains("a") && !Tweaks.Ours(many), "servislerden biri kapanmazsa hicbiri degismez");
            f.Deny = "";
            Tweaks.Write(many, States.Kapali, w);
            Check(Tweaks.Read(many, w) == States.Kapali && f.On.Count == 0 && f.Order == "-a-b", "bagli servisler sirayla kapanir");
            f.Start_["a"] = States.Otomatik; // Windows guncellemesi birini geri acmis gibi
            f.Deny = "a";
            Check(Throws<UnauthorizedAccessException>(() => Tweaks.Write(many, States.Kapali, w)) && Tweaks.Ours(many), "basarisiz deneme saklanan asil degerleri silmez");
            f.Deny = ""; f.Order = ""; f.Start_["a"] = States.Kapali;
            Tweaks.Write(many, States.Acik, w);
            Check(f.Start_["a"] == States.Elle && f.Start_["b"] == States.Gecikmeli && f.Start_["c"] == States.Kapali && f.Order == "+b+a" && !Tweaks.Ours(many), "her servis kendi asil haline doner, onceden kapali olan kapali kalir");
            // 1.6 ve oncesinin yazdigi kayit
            File.WriteAllText(Tweaks.OriginalsFile, "tek\tservis\t0\tgecikmeli\t\r\n");
            f.Start_["d"] = States.Kapali; f.Order = "";
            Tweaks.Write(one, States.Acik, w);
            Check(f.Start_["d"] == States.Gecikmeli && f.Order == "", "eski surumun sakladigi servis ayari geri gelir");
            Check(Tweaks.Read(new Tweak { Id = "x", Services = new[] { "yok" } }, w) == States.Yok, "bu bilgisayarda olmayan servis listelenmez");
        }
        finally { Tweaks.OriginalsFile = before; Tweaks.Services = real; }
        Tweak rdp = Tweaks.Find("uzak-masaustu");
        Check(rdp != null && rdp.NeedsAdmin && rdp.OffByDefault && !rdp.Recommended, "Uzak Masaustu toplu oneriye girmez");
    }

    static void Light(string temp)
    {
        const string root = @"Software\ArkaPlanBekcisiTestHafif";
        string before = Tweaks.OriginalsFile;
        WindowsStore w = new WindowsStore();
        Tweak t = new Tweak { Id = "deneme", Name = "Deneme" }.Set("HKCU", root + @"\a", "sayi", 0, 1).Set("HKCU", root + @"\a", "yazi", "0", "1").Set("HKCU", root + @"\yeni", "yok", 1, null);
        try
        {
            Tweaks.OriginalsFile = temp + @"\asil.txt";
            Tweaks.All.Add(t);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root + @"\a")) { k.SetValue("sayi", -7, RegistryValueKind.DWord); k.SetValue("yazi", "%X% ş", RegistryValueKind.ExpandString); }
            ChangeLog l = new ChangeLog(temp + @"\hafif.txt", w);
            l.Apply(Kind.Ayar, "deneme", "Deneme", States.Kapali);
            Check(w.Read(Kind.Ayar, "deneme") == States.Kapali && Tweaks.Ours(t), "ayar kapanir");
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\a", true)) k.SetValue("sayi", 5); // Windows bir degeri geri acmis gibi
            l.Apply(Kind.Ayar, "deneme", "Deneme", States.Kapali);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\a", true)) k.SetValue("sayi", 0);
            l = new ChangeLog(temp + @"\hafif.txt", w);
            l.Undo(l.Items[l.Items.Count - 1]);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\a"))
                Check((int)k.GetValue("sayi") == 5 && (string)k.GetValue("yazi", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == "%X% ş" && k.GetValueKind("yazi") == RegistryValueKind.ExpandString, "asil degerler turuyle birlikte aynen doner");
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\yeni")) Check(k == null, "olmayan deger ve anahtar yeniden yok olur");
            Check(!Tweaks.Ours(t) && w.Read(Kind.Ayar, "deneme") == States.Acik, "geri acilan ayar bizim sayilmaz");
            w.Write(Kind.Ayar, "deneme", States.Kapali);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\a", true)) k.SetValue("sayi", 9);
            w.Write(Kind.Ayar, "deneme", States.Acik);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\a")) Check((int)k.GetValue("sayi") == 9, "sonradan yapilan secim ezilmez");
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\a", true)) k.SetValue("sayi", new byte[] { 1 }, RegistryValueKind.Binary);
            Check(Throws<InvalidOperationException>(() => w.Write(Kind.Ayar, "deneme", States.Kapali)) && w.Read(Kind.Ayar, "deneme") == States.Acik, "aynen geri getirilemeyecek degere dokunulmaz");
            // Ortada izin hatasi: yazilan geri alinir
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\a", true)) { k.DeleteValue("sayi"); k.SetValue("sayi", 3); }
            if (!MainForm.IsAdmin)
            {
                t.Values.Insert(1, new RegValue { Hive = "HKLM", Path = @"SOFTWARE\Policies\ArkaPlanBekcisiTest", Name = "x", Off = 1 });
                Check(Throws<UnauthorizedAccessException>(() => w.Write(Kind.Ayar, "deneme", States.Kapali)), "izin yoksa hata verir");
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\a")) Check((int)k.GetValue("sayi") == 3 && !Tweaks.Ours(t), "yarim kalan degisiklik geri alinir");
            }
        }
        finally { Tweaks.All.Remove(t); Tweaks.OriginalsFile = before; Registry.CurrentUser.DeleteSubKeyTree(root, false); }
        HashSet<string> ids = new HashSet<string>();
        Check(Tweaks.All.TrueForAll(x => ids.Add(x.Id) && x.Text != "" && (x.Services != null || x.Values.Count > 0)), "ayar listesi tutarli");
        Check(Tweaks.All.Exists(x => x.Id.StartsWith("uygulama-")), "kurulu magaza uygulamalari bulunur");
        foreach (Tweak x in Tweaks.All) Console.WriteLine("       " + x.Name + " | " + w.Read(Kind.Ayar, x.Id) + (x.Recommended ? " | onerilen" : ""));
    }

    /// Favori ekleme, toplu durdurma ve baslatma: gercek dugmelerle, deneme anahtarinda
    static void Favorites(string temp)
    {
        const string root = @"Software\ArkaPlanBekcisiTestFavori";
        string before = Tweaks.OriginalsFile, log = temp + @"\fav\log.txt";
        WindowsStore w = new WindowsStore();
        List<Tweak> mine = new List<Tweak>();
        foreach (string n in new[] { "A", "B", "C", "D" }) mine.Add(new Tweak { Id = "fav" + n, Name = "Deneme " + n, Text = "", Group = "" }.Set("HKCU", root, n, 0, 1));
        try
        {
            Tweaks.OriginalsFile = temp + @"\fav\asil.txt";
            Tweaks.All.AddRange(mine);
            // A: 7, B: hic yok, C: onceden kapali, D: favori degil
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root)) { k.SetValue("A", 7); k.SetValue("C", 0); k.SetValue("D", 7); }
            using (MainForm f = new MainForm(w, log))
            {
                f.Show();
                f.SelectTab(MainForm.TabLight);
                Application.DoEvents();
                Grid g = Find<Grid>(f, x => x.Columns[0].Text == "Ayar");
                Button off = Find<Button>(f, x => x.Text == "★ Favorileri durdur"), on = Find<Button>(f, x => x.Text == "★ Favorileri başlat");
                Check(!off.Enabled && !on.Enabled, "favori yokken dugmeler kapali");
                foreach (string id in new[] { "favA", "favB", "favC" })
                {
                    g.Items[id].Selected = true;
                    Application.DoEvents();
                    ContextMenuStrip m = new ContextMenuStrip();
                    f.FillMenu(g, m);
                    foreach (ToolStripItem i in m.Items) if (i.Text == "★ Favorilere ekle") { i.PerformClick(); break; }
                }
                Check(g.Items["favA"].Text == "★ Deneme A" && g.Items["favD"].Text == "Deneme D" && off.Enabled && !on.Enabled, "sag tikla favori eklenir");
                off.PerformClick();
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root)) Check((int)k.GetValue("A") == 0 && (int)k.GetValue("B") == 0 && (int)k.GetValue("D") == 7, "yalnizca favoriler durur");
                Check(!off.Enabled && on.Enabled, "durunca baslat acilir");
                on.PerformClick();
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root)) Check((int)k.GetValue("A") == 7 && k.GetValue("B") == null && (int)k.GetValue("C") == 0, "baslatinca hepsi asil haline doner, onceden kapali olan kapali kalir");
                Check(new ChangeLog(log, w).Items.TrueForAll(c => c.Undone), "geri al listesi temiz kalir");
                Wait(() => f.Loaded, 60000);
                f.Close();
            }
            using (MainForm f = new MainForm(w, log))
            {
                f.Show();
                f.SelectTab(MainForm.TabLight);
                Application.DoEvents();
                Wait(() => f.Loaded, 60000);
                Grid g = Find<Grid>(f, x => x.Columns[0].Text == "Ayar");
                Check(g.Items["favB"].Text.StartsWith("★"), "favoriler yeniden acilinca durur");
                Print(f, shotStem + "14.png");
                ContextMenuStrip m = new ContextMenuStrip();
                g.Items["favB"].Selected = true;
                Application.DoEvents();
                f.FillMenu(g, m);
                foreach (ToolStripItem i in m.Items) if (i.Text == "Favorilerden çıkar") { i.PerformClick(); break; }
                Check(g.Items["favB"].Text == "Deneme B", "favoriden cikar");
                f.Close();
            }
        }
        finally { Tweaks.All.RemoveAll(mine.Contains); Tweaks.OriginalsFile = before; Registry.CurrentUser.DeleteSubKeyTree(root, false); }
    }

    static string shotStem;

    static void RealStore()
    {
        string before = WindowsStore.BasePath;
        const string root = @"Software\ArkaPlanBekcisiTest";
        WindowsStore w = new WindowsStore();
        try
        {
            WindowsStore.BasePath = root;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root + @"\Run")) k.SetValue("Deneme|1", "x.exe");
            string id = "HKCU|Run|Deneme|1";
            Check(w.Read(Kind.Acilis, id) == States.Acik, "acilis kaydi acik okunur");
            w.Write(Kind.Acilis, id, States.Kapali);
            Check(w.Read(Kind.Acilis, id) == States.Kapali, "acilis kaydi kapanir");
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\Run")) Check((string)k.GetValue("Deneme|1") == "x.exe", "asil kayit silinmez");
            w.Write(Kind.Acilis, id, States.Acik);
            Check(w.Read(Kind.Acilis, id) == States.Acik, "acilis kaydi acilir");
            Check(Throws<InvalidOperationException>(() => w.Write(Kind.Acilis, "HKCU|Run|yok", States.Kapali)), "olmayan kayit");
        }
        finally { WindowsStore.BasePath = before; Registry.CurrentUser.DeleteSubKeyTree(root, false); }

        Check(w.Read(Kind.Servis, "EventLog") == States.Otomatik, "servis baslama turu okunur");
        Check(w.Read(Kind.Servis, "BoyleServisYok") == States.Yok, "olmayan servis");
        Check(w.Read(Kind.Gorev, @"\BoyleKlasorYok\yok") == States.Yok && w.Read(Kind.Gorev, @"\yok") == States.Yok, "olmayan gorev");

        Stopwatch t = Stopwatch.StartNew();
        List<Entry> all = w.List();
        Console.WriteLine("       tarama suresi " + t.ElapsedMilliseconds + " ms, " + all.Count + " oge");
        Entry log = all.Find(e => e.Kind == Kind.Servis && e.Id.Equals("EventLog", StringComparison.OrdinalIgnoreCase));
        Check(log != null && log.Microsoft && log.Running && log.Refuse() != null, "Windows servisi taninir ve korunur");
        Check(!all.Exists(e => e.Kind == Kind.Servis && e.Id.StartsWith("CDPUserSvc_") && !e.Microsoft), "kullaniciya ozel Windows servisi Microsoft sayilir");
        foreach (Kind k in Enum.GetValues(typeof(Kind))) if (k != Kind.Ayar && k != Kind.Gizli && k != Kind.Eklenti) Check(all.Exists(e => e.Kind == k), "listede var: " + k);
        foreach (Entry e in all)
            if (!e.Microsoft) Console.WriteLine("       " + e.Kind + " | " + e.Name + " | " + e.Publisher + " | " + e.State + " | " + (e.Missing ? "ARTIK " : "") + e.Info.Short);
    }

    static void Measurement()
    {
        Sampler s = new Sampler();
        s.Sample();
        bool stop = false;
        Thread busy = new Thread(() => { while (!Volatile.Read(ref stop)) { } });
        busy.Start();
        Thread.Sleep(1500);
        List<ProgramRow> rows = s.Sample();
        Volatile.Write(ref stop, true);
        int me = Process.GetCurrentProcess().Id;
        ProgramRow r = rows.Find(x => x.Pids.Contains(me));
        double one = 100.0 / Environment.ProcessorCount;
        Check(r != null && r.Path.Equals(typeof(Test).Assembly.Location, StringComparison.OrdinalIgnoreCase), "kendi yolunu bulur");
        Check(r.CpuNow > one * 0.4 && r.CpuNow < one * 1.6, "bir cekirdek dolunca islemci %" + r.CpuNow.ToString("0"));
        Check(r.Memory > 5 << 20 && s.TotalMemory > 1L << 30, "bellek olculur");
        Check(r.Strain(s.TotalMemory) == "", "kisa sicrama zorluyor sayilmaz");
        Check(Closer.Refuse(r, new Info()) != null, "kendini kapatmaz");
        Check(Closer.Refuse(rows.Find(x => x.Name.Equals("csrss.exe", StringComparison.OrdinalIgnoreCase)), new Info()) != null, "Windows parcasini kapatmaz");
        Check(new ProgramRow { Seconds = 30, CpuAvg = 40 }.Strain(1) == "işlemci", "surekli yuk zorluyor sayilir");
        Stopwatch t = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) s.Sample();
        Console.WriteLine("       bir olcum " + t.ElapsedMilliseconds / 20.0 + " ms");

        // Kapatma: bu testin actigi ayri bir surecle
        string exe = Path.Combine(Path.GetTempPath(), "apb-" + Guid.NewGuid().ToString("N") + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe);
        using (Process p = Process.Start(new ProcessStartInfo(exe, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
        {
            ProgramRow row = s.Sample().Find(x => x.Pids.Contains(p.Id));
            long real = row.Started[p.Id];
            row.Started[p.Id] = real + 1;
            Closer.Close(row, true);
            Check(!p.HasExited, "numara baska surece gectiyse kapatmaz");
            row.Started[p.Id] = real;
            Check(Restarter.Refuse(row) == null, "tek kopya yeniden baslatilabilir");
            Restarter again = Restarter.Prepare(row);
            Check(Closer.Close(row, true) == 0 && p.HasExited, "programi kapatir");
            if (!p.HasExited) p.Kill();
            p.WaitForExit();
            again.Start(7); // kucultulmus
            ProgramRow back = null;
            Stopwatch limit = Stopwatch.StartNew();
            while (back == null && limit.ElapsedMilliseconds < 15000) { Thread.Sleep(100); back = s.Sample().Find(x => exe.Equals(x.Path, StringComparison.OrdinalIgnoreCase)); }
            Restarter second = back == null ? null : Restarter.Prepare(back);
            Check(second != null && second.Options == "-n 60 127.0.0.1", "program ayni seceneklerle yeniden acilir");
            Check(back != null && Closer.Close(back, true) == 0, "yeniden acilan kapatilir");
        }
        Check(Restarter.Arguments("\"C:\\a b\\x.exe\" -a \"b c\"", @"C:\a b\x.exe") == "-a \"b c\"" && Restarter.Arguments(@"C:\a b\x.exe -k", @"C:\a b\x.exe") == "-k" && Restarter.Arguments("x.exe", @"C:\x.exe") == "", "baslatma secenekleri ayrilir");
        File.Delete(exe);
    }

    static void Network()
    {
        ProgramRow p = new ProgramRow { Key = "a" };
        p.Pids.Add(1); p.Pids.Add(2);
        List<ProgramRow> running = new List<ProgramRow> { p };
        Dictionary<int, long[]> b = new Dictionary<int, long[]>();
        b[1] = new long[] { 100, 10 }; b[2] = new long[] { 300, 0 }; b[9] = new long[] { 5, 5 };
        List<Connection> c = new List<Connection>();
        c.Add(new Connection { Pid = 2, Tcp = true, State = 5, Local = System.Net.IPAddress.Any, Remote = System.Net.IPAddress.Parse("1.2.3.4"), RemotePort = 443 });
        c.Add(new Connection { Pid = 1, Tcp = true, State = 2, Local = System.Net.IPAddress.Any, LocalPort = 8085 });
        c.Add(new Connection { Pid = 1, Tcp = true, State = 2, Local = System.Net.IPAddress.Loopback, LocalPort = 9 });
        NetworkTotals t = new NetworkTotals();
        List<NetRow> rows = t.Update(running, b, c, 2);
        NetRow r = rows.Find(x => x.Key == "a");
        Check(rows.Count == 2 && r.Down == 200 && r.Up == 5 && r.Established == 1 && r.OpenPorts().Count == 1 && r.OpenPorts()[0] == 8085 && c[0].Service.Contains("HTTPS"), "surecler programda toplanir");
        Check(rows.Exists(x => x.Key == "" && x.Program == null && x.TotalDown == 5), "kapanmis programin verisi kaybolmaz");
        rows = t.Update(running, new Dictionary<int, long[]>(), new List<Connection>(), 2);
        r = rows.Find(x => x.Key == "a");
        Check(r.Down == 0 && r.TotalDown == 400 && r.Program == p, "hiz sifirlanir, toplam kalir");
        Check(NetworkMonitor.Connections() != null && NetworkMonitor.Total().Length == 2, "baglantilar ve toplam okunur");
        // Bilinen bir portu acip listede ara (yalnizca bu bilgisayara acik: guvenlik duvari sormaz)
        foreach (System.Net.IPAddress ip in new[] { System.Net.IPAddress.Loopback, System.Net.IPAddress.IPv6Loopback })
        {
            System.Net.Sockets.TcpListener l = new System.Net.Sockets.TcpListener(ip, 0);
            l.Start();
            int port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port, me = Process.GetCurrentProcess().Id;
            using (System.Net.Sockets.UdpClient udp = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(ip, 0)))
            {
                int udpPort = ((System.Net.IPEndPoint)udp.Client.LocalEndPoint).Port;
                List<Connection> all = NetworkMonitor.Connections();
                Check(all.Exists(x => x.Tcp && x.Pid == me && x.LocalPort == port && x.State == 2 && !x.Open && x.Local.Equals(ip)), "dinlenen TCP portu bulunur " + ip);
                Check(all.Exists(x => !x.Tcp && x.Pid == me && x.LocalPort == udpPort && x.Local.Equals(ip)), "UDP portu bulunur " + ip);
            }
            l.Stop();
        }
        if (!MainForm.IsAdmin) using (NetworkMonitor m = new NetworkMonitor()) Check(m.Start() == 5 && !m.Running, "yonetici olmadan dinleme izin ister");
        Check(WindowsStore.TriggerText(9) == "Oturum açılınca", "gorev zamani yazisi");
    }

    /// Yonetici olarak: gercek dinleme. Yalnizca okur, sonunda oturumu kapatir.
    static int RealNetwork(string file)
    {
        List<string> o = new List<string>();
        NetworkMonitor m = new NetworkMonitor();
        int e = m.Start();
        o.Add("yonetici " + MainForm.IsAdmin + ", baslatma " + e + ", oturum " + NetworkMonitor.SessionExists());
        long[] before = NetworkMonitor.Total();
        Thread.Sleep(15000);
        long[] after = NetworkMonitor.Total();
        long down = 0, up = 0;
        foreach (KeyValuePair<int, long[]> b in m.Drain())
        {
            string name = "?";
            try { using (Process p = Process.GetProcessById(b.Key)) name = p.ProcessName; } catch (ArgumentException) { }
            o.Add(name + " | indirilen " + b.Value[0] + " | yuklenen " + b.Value[1]);
            down += b.Value[0]; up += b.Value[1];
        }
        o.Add("programlar toplami " + down + " / " + up + " | ag karti " + (after[0] - before[0]) + " / " + (after[1] - before[1]));
        m.Dispose();
        o.Add("durunca oturum " + NetworkMonitor.SessionExists());
        File.WriteAllLines(file, o.ToArray());
        return 0;
    }

    static T Find<T>(Control c, Predicate<T> match) where T : Control
    {
        foreach (Control x in c.Controls)
        {
            T t = x as T;
            if (t != null && match(t)) return t;
            t = Find(x, match);
            if (t != null) return t;
        }
        return null;
    }

    /// Geri al dugmesine gercekten basar (deneme anahtariyla)
    static void UndoUi(string temp, string shot)
    {
        string before = WindowsStore.BasePath;
        const string root = @"Software\ArkaPlanBekcisiTest", a = "HKCU|Run|DenemeA", b = "HKCU|Run|DenemeB";
        WindowsStore w = new WindowsStore();
        try
        {
            WindowsStore.BasePath = root;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root + @"\Run")) { k.SetValue("DenemeA", "a.exe"); k.SetValue("DenemeB", "b.exe"); }
            string file = temp + @"\geri.txt";
            ChangeLog l = new ChangeLog(file, w);
            l.Apply(Kind.Acilis, a, "DenemeA", States.Kapali);
            l.Apply(Kind.Acilis, b, "DenemeB", States.Kapali);
            using (MainForm f = new MainForm(w, file))
            {
                f.Show();
                f.SelectTab(MainForm.TabUndo);
                Application.DoEvents();
                Grid history = Find<Grid>(f, g => g.Columns[0].Text == "Zaman"), startup = Find<Grid>(f, g => g.Columns[0].Text == "Ad");
                Button undo = Find<Button>(f, x => x.Text == "Seçileni geri al");
                Check(!undo.Enabled, "secim yokken geri al kapali");
                history.Items["0"].Selected = true;
                Application.DoEvents();
                undo.PerformClick(); // tarama surerken
                Application.DoEvents();
                Check(w.Read(Kind.Acilis, a) == States.Acik && w.Read(Kind.Acilis, b) == States.Kapali, "dugme yalnizca secileni geri alir");
                Check(history.Items["0"].SubItems[4].Text.StartsWith("✓ Geri alındı ") && history.Items["1"].SubItems[4].Text == "Yürürlükte", "satirin sonucu degisir");
                Check(Find<Label>(f, x => x.Text.StartsWith("✓ Geri alındı: DenemeA") && x.Text.Contains("Açık")) != null, "sonuc altta yazar");
                Check(!undo.Enabled, "geri alinmis satirda dugme kapanir");
                Print(f, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(shot)), Path.GetFileNameWithoutExtension(shot) + "13.png"));
                Wait(() => f.Loaded, 60000);
                Check(startup.Items["Acilis|" + a].SubItems[3].Text == "Açık" && startup.Items["Acilis|" + b].SubItems[3].Text == "Kapalı", "acilis listesi guncel durumu gosterir");
                f.SelectTab(MainForm.TabStartup);
                Application.DoEvents();
                startup.Items["Acilis|" + a].Selected = true;
                ContextMenuStrip menu = new ContextMenuStrip();
                f.FillMenu(startup, menu);
                Check(menu.Items[0].Text == "Açılışta başlamasın" && menu.Items[0].Enabled, "sag tik: acik ogede kapatma");
                menu.Items[0].PerformClick();
                Check(w.Read(Kind.Acilis, a) == States.Kapali, "sag tik islemi calisir");
                f.FillMenu(startup, menu);
                Check(menu.Items[0].Text == "Açılışta başlasın", "sag tik: kapali ogede acma");
                menu.Items[0].PerformClick();
                Find<CheckBox>(f, x => x.Text.StartsWith("Microsoft")).Checked = true;
                f.SelectTab(MainForm.TabServices);
                Application.DoEvents();
                Grid services = Find<Grid>(f, g => g.Columns[0].Text == "Servis");
                foreach (ListViewItem x in services.Items) if (x.Name.Equals("EventLog", StringComparison.OrdinalIgnoreCase)) x.Selected = true;
                f.FillMenu(services, menu);
                ToolStripItem stop = null;
                foreach (ToolStripItem x in menu.Items) if (x.Text == "Durdur") stop = x;
                Check(stop != null && !stop.Enabled, "sag tik: Windows servisi durdurulamaz");
                f.SelectTab(MainForm.TabUndo);
                Application.DoEvents();
                history.Items["1"].Selected = true;
                Application.DoEvents();
                undo.PerformClick();
                Check(w.Read(Kind.Acilis, b) == States.Acik && startup.Items["Acilis|" + b].SubItems[3].Text == "Açık", "ikinci degisiklik de geri alinir");
                AutoStarts(f, w);
                f.Close();
            }
        }
        finally { WindowsStore.BasePath = before; Registry.CurrentUser.DeleteSubKeyTree(root, false); }
        if (!MainForm.IsAdmin) Check(Throws<UnauthorizedAccessException>(() => w.Write(Kind.Gorev, @"\gorunmeyen-gorev", States.Acik)), "gorunmeyen gorev yonetici izni ister");
    }

    static void UiPhone(string temp, string shot)
    {
        Application.EnableVisualStyles();
        uiFile = temp + @"\telefon-ui\ui.txt";
        using (MainForm f = new MainForm(new WindowsStore(), uiFile))
        {
            f.Show();
            Wait(() => f.Loaded, 60000);
            string stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(shot)), Path.GetFileNameWithoutExtension(shot));
            CombosFit(f, stem); // yeni acilmis pencerede: durum yazisi henuz bos
            PhoneTool(f, stem);
            PhonePagesTest(f, stem, temp);
            JobBarTest(f, stem, temp);
            f.Close();
        }
    }

    static void Ui(string temp, string shot)
    {
        Application.EnableVisualStyles();
        uiFile = temp + @"\ui\ui.txt";
        using (MainForm f = new MainForm(new WindowsStore(), uiFile))
        {
            f.Show();
            Wait(() => f.Loaded, 60000);
            Check(f.Loaded, "pencere listeleri doldurur");
            Wait(() => f.Measurements >= 3, 15000);
            Check(f.Measurements >= 3, "pencere olcumu surdurur");
            string stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(shot)), Path.GetFileNameWithoutExtension(shot));
            for (int i = 0; i < 12; i++) { f.SelectTab(i); int m = f.Measurements; if (i == MainForm.TabNetwork) Wait(() => f.Measurements >= m + 2, 15000); Application.DoEvents(); Print(f, stem + (i + 1) + ".png"); }
            AboutForm.Open(f);
            Application.DoEvents();
            Check(AboutForm.Current != null && AboutForm.Current.Visible, "hakkinda acilir");
            Print(AboutForm.Current, stem + "15.png");
            AboutForm.Current.Close();
            Tools(f, stem, temp);
            Cleaning(f, temp);
            MoreTools(f, temp);
            Network(f, temp);
            Inspect(f, stem, temp);
            Extras(f, stem, temp);
            More(f, stem, temp);
            Newer(f, stem, temp);
            Newest(f, stem, temp);
            UndoCenter(f, stem, temp);
            DiskIo(f, stem);
            Watching(f, stem);
            Auditing(f, stem, temp);
            Sensitive(f, stem, temp);
            SiftLists(f, stem);
            Look(f, stem, temp);
            string dir = AboutForm.ExportSource(temp);
            Check(File.Exists(dir + @"\src\Olcum.cs") && File.Exists(dir + @"\DERLE.bat") && File.Exists(dir + @"\AGENTS.md") && File.Exists(dir + @"\test\Test.cs"), "kaynak kod disari verilir");
            f.Close();
        }
    }
}
