// 1.8 ile gelen bolumlerin testleri: eklentiler, gizli yerler, uzaktan erisim, yedek, geri acilan ayarlar
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using ArkaPlanBekcisi;
using Microsoft.Win32;

static partial class Test
{
    static void Browsers(string temp)
    {
        const string root = @"Software\ArkaPlanBekcisiTestTarayici\", list = root + @"Google\Chrome\ExtensionInstallBlocklist";
        string local = Extensions.Local, roaming = Extensions.Roaming, path = Extensions.PolicyPath;
        RegistryKey hive = Extensions.PolicyRoot;
        string a = new string('a', 32), b = new string('b', 32), c = new string('c', 32), d = new string('d', 32), p = new string('p', 32);
        try
        {
            Extensions.Local = temp + @"\yerel"; Extensions.Roaming = temp + @"\gezen"; Extensions.PolicyRoot = Registry.CurrentUser; Extensions.PolicyPath = root;
            Check(Extensions.List().Count == 0, "tarayici yoksa eklenti listesi bos");
            string profile = temp + @"\yerel\Google\Chrome\User Data\Default", dev = profile + @"\Extensions\dev";
            Directory.CreateDirectory(dev + @"\_locales\tr");
            Directory.CreateDirectory(temp + @"\yerel\Google\Chrome\User Data\Bozuk");
            File.WriteAllText(temp + @"\yerel\Google\Chrome\User Data\Bozuk\Preferences", "{\"extensions\":{\"set");
            File.WriteAllText(dev + @"\manifest.json", "{\"name\":\"__MSG_ad__\",\"default_locale\":\"tr\",\"version\":\"1\"}");
            File.WriteAllText(dev + @"\_locales\tr\messages.json", "{\"AD\":{\"message\":\"Klasör eklentisi\"}}");
            string store = "\"update_url\":\"https://clients2.google.com/service/update2/crx\"";
            string json = "{\"extensions\":{\"settings\":{" +
                "\"" + a + "\":{\"location\":1,\"disable_reasons\":[],\"manifest\":{\"name\":\"Güçlü\",\"version\":\"1.2\"," + store + "},\"active_permissions\":{\"api\":[\"tabs\",\"cookies\"],\"explicit_host\":[\"<all_urls>\"]}}," +
                "\"" + b + "\":{\"location\":1,\"disable_reasons\":[1],\"manifest\":{\"name\":\"Kapalı\"," + store + "},\"active_permissions\":{\"api\":[]}}," +
                "\"" + c + "\":{\"location\":4,\"path\":\"dev\",\"active_permissions\":{\"api\":[],\"explicit_host\":[\"https://ornek.invalid/*\"]}}," +
                "\"" + d + "\":{\"location\":5,\"manifest\":{\"name\":\"Tarayıcı parçası\"}}," +
                "\"" + p + "\":{\"location\":3,\"manifest\":{\"name\":\"Dışarıdan\"}}}}}";
            File.WriteAllText(profile + @"\Secure Preferences", json);
            List<Entry> l = Extensions.List();
            Entry x = l.Find(e => e.Id == "Chrome|Default|" + a);
            Check(l.Count == 4 && x.Name == "Güçlü" && x.Power == 3 && x.State == States.Acik && x.Refuse() == null && x.Alarms.Count == 0 && x.Command.Contains("çerez"), "eklentiler ve izinleri okunur, tarayici parcalari gosterilmez");
            Check(l.Find(e => e.Id.EndsWith(b)).State == States.Kapali && l.Find(e => e.Id.EndsWith(b)).Refuse() != null, "tarayicidan kapatilan eklenti taninir");
            Check(l.Find(e => e.Id.EndsWith(c)).Name == "Klasör eklentisi" && l.Find(e => e.Id.EndsWith(c)).Alarms.Count == 1 && l.Find(e => e.Id.EndsWith(p)).Alarms.Count == 1, "magaza disi eklentiler supheli");

            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(list)) k.SetValue("1", "baskasi");
            WindowsStore w = new WindowsStore();
            ChangeLog log = new ChangeLog(temp + @"\eklenti.txt", w);
            log.Apply(Kind.Eklenti, x.Id, x.Name, States.Kapali);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(list)) Check((string)k.GetValue("2") == a && w.Read(Kind.Eklenti, x.Id) == States.Kapali, "eklenti ilkeyle kapanir");
            File.WriteAllText(profile + @"\Secure Preferences", json.Replace("\"location\":1,\"disable_reasons\":[],", "\"location\":1,\"disable_reasons\":[65536],"));
            log.Undo(log.Items[0]);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(list)) Check(k.ValueCount == 1 && (string)k.GetValue("1") == "baskasi" && w.Read(Kind.Eklenti, x.Id) == States.Acik, "geri alinca acilir, baskasinin ilkesi kalir");
            Check(Throws<InvalidOperationException>(() => Extensions.Write("Chrome|Default|gecersiz", States.Kapali)), "gecersiz eklenti kimligi yazilmaz");

            string fox = temp + @"\gezen\Mozilla\Firefox\Profiles\x.default";
            Directory.CreateDirectory(fox);
            File.WriteAllText(fox + @"\extensions.json", "{\"addons\":[{\"id\":\"a@b\",\"type\":\"extension\",\"location\":\"app-profile\",\"active\":true,\"signedState\":0,\"version\":\"1\",\"defaultLocale\":{\"name\":\"Tilki\"},\"userPermissions\":{\"permissions\":[\"history\"],\"origins\":[]}}]}");
            x = Extensions.List().Find(e => e.Id.StartsWith("Firefox"));
            Check(x != null && x.Name == "Tilki" && x.Alarms.Count == 1 && x.Refuse() != null, "Firefox eklentisi okunur");
        }
        finally { Extensions.Local = local; Extensions.Roaming = roaming; Extensions.PolicyRoot = hive; Extensions.PolicyPath = path; Registry.CurrentUser.DeleteSubKeyTree(root.TrimEnd('\\'), false); }
        Stopwatch t = Stopwatch.StartNew();
        List<Entry> real = Extensions.List();
        Console.WriteLine("       gercek eklentiler " + t.ElapsedMilliseconds + " ms");
        foreach (Entry e in real) Console.WriteLine("     > " + e.When + " | " + e.Name + " | " + e.Power + " | " + e.Publisher + " | " + e.State + " | " + string.Join("; ", e.Alarms.ToArray()));
    }

    static void HiddenAndRemote(string temp)
    {
        Stopwatch t = Stopwatch.StartNew();
        List<Entry> l = Hidden.List();
        Console.WriteLine("       gizli yerler " + t.ElapsedMilliseconds + " ms");
        foreach (Entry e in l) Console.WriteLine("     > " + e.Name + " | " + e.Command + " | " + string.Join("; ", e.Alarms.ToArray()));
        Check(l.TrueForAll(e => e.Locked != null && e.Command != ""), "gizli yerler okunur");
        Check(l.Exists(e => e.Id == "Uzaktan|RDP") == (Hidden.RemoteDesktop() != null), "acik Uzak Masaustu guvenlik listesine girer");

        // Eski surumun dosyasina yeni tur eklenince hepsi "Yeni" sayilmasin
        string file = temp + @"\tur\taninanlar.txt";
        Directory.CreateDirectory(temp + @"\tur");
        File.WriteAllText(file, "Gorev\t\\a\t\\A\tx.exe\t\tFirma\t0\t0\t\r\n");
        Entry one = new Entry { Kind = Kind.Eklenti, Id = "Chrome|Default|x", Name = "Bir", Command = "Özel bir izni yok", Publisher = "Mağaza", Signed = true, State = States.Acik };
        List<Entry> all = new List<Entry> { one };
        Check(new Baseline(file).Check(all, false).Count == 0, "ilk kez bakilan tur topluca yeni sayilmaz");
        all.Add(new Entry { Kind = Kind.Eklenti, Id = "Chrome|Default|y", Name = "İki", Command = "Özel bir izni yok", Publisher = "Klasörden yüklenmiş", Signed = true, State = States.Acik, Alarms = new List<string> { "neden" } });
        one.Command = "Çerezleri okuyabilir";
        List<Finding> f = new Baseline(file).Check(all, false);
        Check(f.Count == 2 && f[0].Changed && f[1].New && f[1].Suspicious, "yeni eklenti ve artan izin yakalanir");

        Check(Remote.NameOf(@"C:\Program Files\AnyDesk\AnyDesk.exe") == "AnyDesk" && Remote.NameOf(@"C:\Program Files (x86)\Google\Chrome Remote Desktop\1\remoting_host.exe") != null && Remote.NameOf(@"C:\Program Files\Google\Chrome\Application\chrome.exe") == null, "uzaktan erisim programlari taninir");
        Entry svc = new Entry { Kind = Kind.Servis, Id = "AnyDesk", Name = "AnyDesk Service", File = "", State = States.Otomatik, Running = true, Info = new Info { Text = "" } };
        ProgramRow run = new ProgramRow { Key = "r", Path = @"C:\x\rustdesk.exe" };
        List<RemoteWay> ways = Remote.List(new List<Entry> { svc }, new List<ProgramRow> { run, new ProgramRow { Key = "a", Path = @"C:\x\AnyDesk.exe" } }, new WindowsStore());
        Check(ways.Exists(w => w.Entry == svc && w.Open) && ways.Exists(w => w.Program == run) && ways.FindAll(w => w.Name == "AnyDesk").Count == 1, "servis ve calisan program bir kez listelenir");
        RemoteWay rdp = ways.Find(w => w.Tweak != null && w.Tweak.Id == "uzak-masaustu");
        Check(rdp != null && rdp.Open == (Hidden.RemoteDesktop() != null), "Uzak Masaustu durumu dogru");
        foreach (RemoteWay w in Remote.List(new List<Entry>(), new List<ProgramRow>(), new WindowsStore())) Console.WriteLine("     > " + w.Name + " | " + w.Status);

        string exe = temp + @"\degisen.exe";
        File.Copy(Environment.SystemDirectory + @"\notepad.exe", exe);
        bool before = Signature.Get(exe).Signed;
        File.Copy(typeof(Test).Assembly.Location, exe, true);
        Check(before && !Signature.Get(exe).Signed, "dosya degisince imzaya yeniden bakilir");
    }

    static void Backup(string temp)
    {
        string folder = Yedek.Folder, key = Yedek.Key, originals = Tweaks.OriginalsFile;
        const string root = @"Software\ArkaPlanBekcisiTestYedek";
        Tweak t = new Tweak { Id = "yed", Name = "Yedek" }.Set("HKCU", root + @"\a", "x", 0, 1);
        try
        {
            Yedek.Folder = temp + @"\yedek"; Yedek.Key = root + @"\y"; Tweaks.OriginalsFile = Yedek.Folder + @"\asil-ayarlar.txt";
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root + @"\a")) k.SetValue("x", 42);
            Check(!Yedek.Sync(), "yedek yokken bir sey getirilmez");
            Tweaks.Write(t, States.Kapali, new WindowsStore());
            Directory.Delete(Yedek.Folder, true);
            Check(!Tweaks.Ours(t) && Yedek.Sync() && Tweaks.Ours(t), "silinen klasor yedekten gelir");
            Tweaks.Write(t, States.Acik, new WindowsStore());
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\a")) Check((int)k.GetValue("x") == 42, "klasor silinse de asil deger geri gelir");
        }
        finally { Yedek.Folder = folder; Yedek.Key = key; Tweaks.OriginalsFile = originals; Registry.CurrentUser.DeleteSubKeyTree(root, false); }
    }

    /// Windows'un geri actigi ayar ve pencereyi dondurmadan servis durdurma
    static void Reopened(string temp)
    {
        const string root = @"Software\ArkaPlanBekcisiTestGeri";
        string originals = Tweaks.OriginalsFile, log = temp + @"\geri\log.txt";
        ServiceAccess real = Tweaks.Services;
        FakeServices f = new FakeServices { Delay = 1500 };
        Tweak t = new Tweak { Id = "geri", Name = "Deneme geri", Text = "", Group = "" }.Set("HKCU", root, "x", 0, 1), s = new Tweak { Id = "yavas", Name = "Deneme servis", Text = "", Group = "", Services = new[] { "s" }, ServiceOn = States.Elle };
        WindowsStore w = new WindowsStore();
        try
        {
            Tweaks.OriginalsFile = temp + @"\geri\asil.txt";
            Tweaks.Services = f;
            f.Start_["s"] = States.Otomatik; f.On.Add("s");
            Tweaks.All.Add(t); Tweaks.All.Add(s);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root)) k.SetValue("x", 7);
            new ChangeLog(log, w).Apply(Kind.Ayar, "geri", "Deneme geri", States.Kapali);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root, true)) k.SetValue("x", 1); // Windows geri acti
            using (MainForm m = new MainForm(w, log))
            {
                m.Show();
                m.SelectTab(MainForm.TabLight);
                Application.DoEvents();
                Grid g = Find<Grid>(m, x => x.Columns[0].Text == "Ayar");
                Check(g.Items["geri"].SubItems[2].Text.Contains("Yeniden"), "geri acilan ayar isaretlenir");
                Wait(() => m.Loaded, 60000);
                Check(w.Read(Kind.Ayar, "geri") == States.Kapali && new ChangeLog(log, w).Items.Count == 1, "sorulunca yeniden kapanir, kayit cogalmaz");
                g.Items["geri"].Selected = true;
                Application.DoEvents();
                Button off = Find<Button>(g.Parent, x => x.Text == "Devre dışı bırak"), on = Find<Button>(g.Parent, x => x.Text == "Tekrar aç");
                on.PerformClick();
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root)) Check((int)k.GetValue("x") == 7, "yeniden kapansa da ilk asil deger doner");
                g.Items["yavas"].Selected = true;
                Application.DoEvents();
                Stopwatch c = Stopwatch.StartNew();
                off.PerformClick();
                on.PerformClick();
                Check(c.ElapsedMilliseconds < 1200, "servis dururken pencere donmaz (" + c.ElapsedMilliseconds + " ms)");
                Wait(() => f.Order == "-s+s", 8000);
                Check(f.Order == "-s+s" && f.On.Contains("s") && f.Start_["s"] == States.Otomatik, "arkadaki servis isleri sirayla biter");
                m.Close();
            }
        }
        finally { Tweaks.Slow = a => a(); Tweaks.All.Remove(t); Tweaks.All.Remove(s); Tweaks.Services = real; Tweaks.OriginalsFile = originals; Registry.CurrentUser.DeleteSubKeyTree(root, false); }
    }
}
