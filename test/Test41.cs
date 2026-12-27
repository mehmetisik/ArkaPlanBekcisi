// 2.30: "Telefon" sayfalari ve gomulu telefon araclari. Testlerde gercek telefona dokunulmaz (FakeAdb);
// "Test.exe /telefon sonuc.txt" kayitli ya da takili gercek telefonu yalnizca okur (hicbir uygulamaya dokunmaz).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static void PhonePagesTest(MainForm f, string stem, string temp)
    {
        // ---- Gomulu dosyalar ----
        string folder = PhoneFiles.Folder, box = Path.Combine(temp, "telefon", "TelefonEkrani");
        try
        {
            PhoneFiles.Folder = box;
            PhoneFiles.Prepare();
            Check(File.Exists(box + @"\adb.exe") && File.Exists(box + @"\scrcpy.exe") && File.Exists(box + @"\scrcpy-server") && File.Exists(box + @"\LICENSE.txt"), "telefon araclari exe'nin icinden cikar");
            long size = new FileInfo(box + @"\scrcpy.exe").Length;
            using (FileStream s = File.OpenWrite(box + @"\scrcpy.exe")) { s.Position = 1000; s.Write(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, 0, 8); }
            byte[] spoiled = File.ReadAllBytes(box + @"\scrcpy.exe");
            File.WriteAllText(box + @"\version.dll", "sahte");
            PhoneFiles.Folder = box + @"\..\TelefonEkrani"; // yeni oturum gibi: yeniden denetlenir
            PhoneFiles.Prepare();
            Check(new FileInfo(box + @"\scrcpy.exe").Length == size && !File.ReadAllBytes(box + @"\scrcpy.exe").SequenceEqual(spoiled) && !File.Exists(box + @"\version.dll"), "degistirilmis dosya yenilenir, araya konan dll silinir");
        }
        finally { PhoneFiles.Folder = folder; }

        Dictionary<string, string> names = PhoneScreen.ParseNames("[server] List of apps:\n * Hesap Makinesi                 com.a.hesap\n - Cok uzun adli bir uygulama 12345678\n                                  com.b.uzun\n - Yok   com.yok\n", new HashSet<string> { "com.a.hesap", "com.b.uzun" });
        Check(names.Count == 2 && names["com.a.hesap"] == "Hesap Makinesi" && names["com.b.uzun"].StartsWith("Cok uzun"), "uygulama adlari okunur, uzun ad da");
        Check(PhoneScreen.Explain("Failure [INSTALL_FAILED_OLDER_SDK: x]").Contains("yeni bir Android") && PhoneScreen.Explain("").Contains("yanıt vermedi"), "yukleme hatalari anlasilir yazilir");

        // ---- Sahte telefon ----
        Func<string, bool> answer = MainForm.Answer;
        Action<string, string> launch = MainForm.Launch;
        int wait = MainForm.PhoneWait;
        string kept = Kept.File, told = null, shots = MainForm.PhoneShots, asked = "", shown = null;
        List<string> log = new List<string>();
        HashSet<string> off = new HashSet<string> { "com.skype.raider" }, user = new HashSet<string> { "com.oyun.kale", "tr.not.defteri" };
        HashSet<string> all = new HashSet<string>(user) { "com.skype.raider", "com.android.systemui", "com.ana.ekran", "com.tus.takimi", "com.sec.radyo", "com.sec.gizli.parca" };
        bool refuse = false, there = false;
        try
        {
            Kept.File = Path.Combine(temp, "telefon-araclar.txt");
            MainForm.PhoneShots = Path.Combine(temp, "goruntu");
            MainForm.PhoneWait = 1;
            MainForm.Answer = q => { asked = q; return true; };
            MainForm.Told = q => told = q;
            MainForm.Launch = (x, y) => shown = y;
            PhoneScreen.Fake = () => new List<Phone> { new Phone { Serial = "ABC123", State = "device", Model = "SM A710F" } };
            PhoneScreen.FakeAdb = x =>
            {
                lock (log) log.Add(x);
                if (x.StartsWith("devices")) return "List of devices attached\nABC123 device model:SM_A710F\n";
                if (x.Contains("--list-apps")) return " * Radyo                          com.sec.radyo\n - Kale Savaşı                    com.oyun.kale\n";
                if (x.Contains("echo @marka")) return "@marka\nsamsung\n@model\nSM-A710F\n@android\n7.0\n@yama\n2018-10-01\n@pil\n  AC powered: true\n  status: 5\n  level: 100\n  temperature: 274\n@yer\nFilesystem 1K-blocks Used Available Use% Mounted on\n/dev/x 11568336 3736772 7826444  33% /data\n@ekran\nPhysical size: 1080x1920\n@acik\n512645.44 110.3\n@bellek\nMemTotal:  2900000 kB\n@foto\n75524\t/sdcard/DCIM\n@son\n";
                if (x.Contains("echo @u"))
                {
                    StringBuilder b = new StringBuilder("@u\n");
                    foreach (string p in user) b.Append("package:" + p + "\n");
                    b.Append("@d\n");
                    foreach (string p in off) b.Append("package:" + p + "\n");
                    b.Append("@f\n");
                    foreach (string p in all) b.Append("package:/data/app/~~x==/" + p + "/base.apk=" + p + "\n");
                    b.Append("@h\npriority=0\ncom.ana.ekran/.Ekran\n@i\ncom.tus.takimi/.Tus\n@s\n1048576 /data/app/~~x==/com.oyun.kale/base.apk\n@v\n  Package [com.oyun.kale] (1):\n    versionName=2.5\n    firstInstallTime=2026-05-04 10:00:00\n  Package [com.oyun.kale] (2):\n    versionName=1.0\n@son\n");
                    return b.ToString();
                }
                Match m = Regex.Match(x, @"pm (disable-user|enable) --user 0 (\S+)");
                if (m.Success)
                {
                    if (refuse) return "Error: java.lang.SecurityException";
                    if (m.Groups[1].Value == "enable") off.Remove(m.Groups[2].Value); else off.Add(m.Groups[2].Value);
                    return "Package " + m.Groups[2].Value + " new state: " + (m.Groups[1].Value == "enable" ? "enabled" : "disabled-user");
                }
                m = Regex.Match(x, @" uninstall (\S+)$");
                if (m.Success) { user.Remove(m.Groups[1].Value); all.Remove(m.Groups[1].Value); return "Success\n"; }
                if (x.Contains(" install -r ")) { if (x.Contains("eski")) return "\nadb: failed to install eski.apk: Failure [INSTALL_FAILED_VERSION_DOWNGRADE]"; user.Add("com.yeni"); all.Add("com.yeni"); return "Performing Streamed Install\nSuccess\n"; }
                if (x.Contains("screencap")) return "tamam\n";
                if (x.Contains("[ -e ")) return there ? "var\n" : "";
                if (x.Contains(" push ")) return "x: 1 file pushed, 0 skipped.\n";
                if (x.Contains(" pull ")) { File.WriteAllText(Regex.Match(x, "\"([^\"]+)\"$").Groups[1].Value, "x"); return "x: 1 file pulled, 0 skipped.\n"; }
                return "";
            };
            f.SelectTab(MainForm.TabPhone);
            Button read = Find<Button>(f, x => x.Text == "Telefonu oku");
            read.PerformClick();
            Wait(() => read.Enabled, 10000);
            Grid facts = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Bilgi"), apps = Find<Grid>(f, x => x.Columns[0].Text == "Uygulama" && x.Columns.Count == 6);
            Func<string, string> fact = n => { ListViewItem r = facts.Items.Cast<ListViewItem>().FirstOrDefault(x => x.Text == n); return r == null ? "" : r.SubItems[1].Text; };
            Check(fact("Telefon") == "Samsung SM-A710F" && fact("Pil").StartsWith("%100, prizde, dolu") && fact("Depolama").Contains("boş") && fact("Android sürümü").StartsWith("7.0") && fact("Ne zamandır açık") == "5 gün" && facts.Items[0].Text == "Telefon", "telefon bilgileri okunur (" + fact("Pil") + "; " + fact("Depolama") + ")");
            Check(Find<Label>(f, x => x.Visible && x.Text == "✓ Okundu: SM A710F") != null, "okuma sonucu yazilir");
            Print(f, stem + "57.png");

            f.SelectTab(MainForm.TabPhoneApps);
            Application.DoEvents();
            Func<string, PhoneApp> app = p => { ListViewItem r = apps.Items.Cast<ListViewItem>().FirstOrDefault(x => x.Name == p); return r == null ? null : (PhoneApp)r.Tag; };
            Action<string> pick = p => { apps.SelectedItems.Clear(); ListViewItem r = apps.Items.Cast<ListViewItem>().First(x => x.Name == p); r.Selected = true; Application.DoEvents(); };
            Check(app("com.oyun.kale").Name == "Kale Savaşı" && app("com.oyun.kale").Version == "2.5" && app("com.oyun.kale").Size == 1048576 && app("com.oyun.kale").User && app("com.skype.raider").Off && app("com.skype.raider").Name == "Skype" && app("com.sec.radyo").Menu, "uygulamalar ad, surum, boyut ve durumlariyla listelenir");
            Check(app("com.sec.gizli.parca") == null && apps.Items.Cast<ListViewItem>().Any(x => x.Text.Contains("Sistem parçaları")), "sistem parcalari kapali bolumde baslar");
            Print(f, stem + "58.png");
            TextBox search = Find<TextBox>(f, x => x.AccessibleName == "Listelerde ara");
            search.Text = "com.";
            Application.DoEvents();
            Button bOff = Find<Button>(f, x => x.AccessibleName == "Telefon uygulaması: Devre dışı bırak"), bOn = Find<Button>(f, x => x.AccessibleName == "Telefon uygulaması: Tekrar aç"), bRemove = Find<Button>(f, x => x.Text == "Telefondan kaldır…");
            bool safe = true;
            foreach (string p in new[] { "com.android.systemui", "com.ana.ekran", "com.tus.takimi" }) { pick(p); safe &= app(p).Needed && !bOff.Enabled && !bRemove.Enabled; }
            Check(safe, "sistem arayuzu, ana ekran ve klavye kapatilamaz");
            pick("com.sec.gizli.parca");
            bOff.PerformClick();
            Wait(() => read.Enabled, 10000);
            Check(asked.Contains("sistem parçası") && off.Contains("com.sec.gizli.parca"), "sistem parcasinda ayrica uyarilir");
            search.Text = "";
            Application.DoEvents();
            pick("com.sec.radyo");
            Check(bOff.Enabled && !bOn.Enabled && !bRemove.Enabled, "telefonla gelen uygulama kaldirilamaz, kapatilabilir");
            bOff.PerformClick();
            Wait(() => read.Enabled, 10000);
            string key = PhoneScreen.AppId + "ABC123|com.sec.radyo";
            Check(off.Contains("com.sec.radyo") && app("com.sec.radyo").Off && Kept.Get(key) == "acik|Radyo|SM A710F" && Find<Label>(f, x => x.Visible && x.Text == "✓ Devre dışı bırakıldı") != null, "uygulama devre disi birakilir, asil hali saklanir");
            f.Changed();
            OpenChange back = f.OpenChanges().FirstOrDefault(x => x.Id == key);
            if (back != null) back.Undo();
            Check(back != null && back.Name.Contains("Radyo") && !back.Still() && !off.Contains("com.sec.radyo") && !app("com.sec.radyo").Off, "Geri al uygulamayi yeniden acar");
            pick("com.skype.raider");
            bOn.PerformClick();
            Wait(() => read.Enabled, 10000);
            Check(!off.Contains("com.skype.raider") && Kept.Get(PhoneScreen.AppId + "ABC123|com.skype.raider").StartsWith("kapali|"), "onceden kapali olani acmak da kaydedilir");
            pick("com.skype.raider");
            bOff.PerformClick();
            Wait(() => read.Enabled, 10000);
            Check(off.Contains("com.skype.raider") && Kept.Get(PhoneScreen.AppId + "ABC123|com.skype.raider") == null, "asil haline donunce kayit kalkar");
            refuse = true; told = null;
            pick("com.sec.radyo");
            bOff.PerformClick();
            Wait(() => read.Enabled && told != null, 10000);
            Check(told != null && told.Contains("izin vermedi") && Kept.Get(key) == null && !app("com.sec.radyo").Off, "telefon izin vermezse soylenir, kayit kalmaz (" + told + "; " + Kept.Get(key) + ")");
            refuse = false;

            MainForm.Answer = q => { asked = q; return false; };
            pick("com.oyun.kale");
            bRemove.PerformClick();
            Application.DoEvents();
            Check(user.Contains("com.oyun.kale") && asked.Contains("geri alınamaz"), "kaldirmadan once sorulur; Hayir denince dokunulmaz");
            MainForm.Answer = q => { asked = q; return true; };
            bRemove.PerformClick();
            Wait(() => read.Enabled, 10000);
            Check(!user.Contains("com.oyun.kale") && app("com.oyun.kale") == null && Journal.Items().Any(x => x.Info && x.Name.Contains("Kale Savaşı")), "uygulama kaldirilir ve kayda yazilir");

            MainForm.PhoneFilesAnswer = apk => new[] { @"C:\x\yeni oyun.apk", @"C:\x\eski.apk" };
            told = null;
            Find<Button>(f, x => x.Text == "APK yükle…").PerformClick();
            Wait(() => app("com.yeni") != null && read.Enabled, 15000);
            Check(app("com.yeni") != null && told != null && told.Contains("eski.apk") && told.Contains("daha yeni"), "APK yuklenir, liste yenilenir, olmayan nedeniyle yazilir");
            Check(Find<Label>(f, x => x.Visible && x.Text == "1 yüklendi, 1 yüklenemedi") != null, "yukleme sonucu ekranda kalir");

            f.SelectTab(MainForm.TabPhone);
            shown = null;
            Find<Button>(f, x => x.Text == "Ekran görüntüsü al").PerformClick();
            Wait(() => read.Enabled, 10000);
            Check(shown != null && File.Exists(shown) && shown.StartsWith(MainForm.PhoneShots), "ekran goruntusu kaydedilir ve gosterilir");
            MainForm.PhoneFilesAnswer = apk => new[] { @"C:\x\Ali'nin notu.txt", @"C:\x\b.txt" };
            there = true; log.Clear();
            MainForm.Answer = q => { asked = q; return false; };
            Button send = Find<Button>(f, x => x.Text == "Dosya gönder…");
            send.PerformClick();
            Wait(() => read.Enabled, 10000);
            Check(!log.Any(x => x.Contains(" push ")) && log.Any(x => x.Contains(@"'/sdcard/Download/Ali'\''nin notu.txt'")), "telefondaki dosyanin ustune sormadan yazilmaz");
            there = false;
            send.PerformClick();
            Wait(() => Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ 2 dosya")) != null && read.Enabled, 15000);
            Check(log.Count(x => x.Contains(" push ")) == 2, "dosyalar telefona gonderilir");
            Check(f.Width > 0 && Find<Button>(f, x => x.Text == "Kopyalamayı durdur").Enabled == false, "is bitince durdurma dugmesi soner");
            System.Drawing.Size was = f.Size;
            f.Size = f.MinimumSize;
            Application.DoEvents();
            Print(f, stem + "59.png");
            Button last = Find<Button>(f, x => x.Text == "Kopyalamayı durdur");
            Check(last.Parent.Bounds.Bottom <= last.Parent.Parent.ClientSize.Height && last.Bottom <= last.Parent.Height && facts.Height > 100, "en kucuk pencerede dugmeler sigar (liste " + facts.Height + " px)");
            f.Size = was;
            Application.DoEvents();
        }
        finally
        {
            MainForm.Answer = answer; MainForm.Told = null; MainForm.Launch = launch; MainForm.PhoneWait = wait; MainForm.PhoneShots = shots; MainForm.PhoneFilesAnswer = null;
            PhoneScreen.Fake = null; PhoneScreen.FakeAdb = null;
            if (Kept.File != kept) Kept.File = kept;
            f.Changed();
        }
    }

    /// Gercek telefon, yalnizca okuma
    static int RealPhone(string file)
    {
        StringBuilder b = new StringBuilder();
        Stopwatch w = Stopwatch.StartNew();
        bool own = !PhoneScreen.ForeignServer();
        PhoneScreen.StartServer();
        b.AppendLine("hazirlik " + w.ElapsedMilliseconds + " ms, " + PhoneFiles.Folder);
        try
        {
            Phone p = PhoneScreen.Read().FirstOrDefault(x => x.Ready);
            string error = null, made;
            if (p == null) { p = PhoneScreen.SavedAll().FirstOrDefault(); error = p == null ? "telefon yok" : PhoneScreen.Connect(p); }
            b.AppendLine("baglanti " + w.ElapsedMilliseconds + " ms " + error);
            if (error == null)
            {
                foreach (PhoneFact x in PhoneScreen.ReadFacts(p) ?? new List<PhoneFact>()) b.AppendLine(x.Name + ": " + x.Value);
                b.AppendLine("bilgi " + w.ElapsedMilliseconds + " ms");
                List<PhoneApp> apps = PhoneScreen.ReadApps(p) ?? new List<PhoneApp>();
                b.AppendLine("liste " + w.ElapsedMilliseconds + " ms, " + apps.Count);
                foreach (PhoneApp a in apps.OrderBy(x => x.Off ? 2 : x.User ? 0 : x.Menu ? 1 : 3).ThenBy(x => x.Label)) b.AppendLine((a.Off ? "kapali " : a.User ? "senin " : a.Menu ? "gelen " : "sistem ") + (a.Needed ? "[gerekli] " : "") + a.Label + " | " + a.Version + " | " + a.Size + " | " + a.Installed.ToString("yyyy-MM-dd") + " | " + a.Package);
                b.AppendLine("goruntu: " + PhoneScreen.Shot(p, Path.GetDirectoryName(Path.GetFullPath(file)), out made) + " " + made + " " + w.ElapsedMilliseconds + " ms");
                PhoneApp own2 = apps.Where(x => x.User && x.Size > 0).OrderBy(x => x.Size).FirstOrDefault();
                if (own2 != null) { b.AppendLine("apk: " + PhoneScreen.SaveApk(p, own2, Path.GetDirectoryName(Path.GetFullPath(file)), out made) + " " + made + " " + (made != null && File.Exists(made) ? new FileInfo(made).Length : 0) + " / " + own2.Size); }
            }
        }
        finally { if (own) PhoneScreen.StopServer(); }
        File.WriteAllText(file, b.ToString(), Encoding.UTF8);
        return 0;
    }
}
