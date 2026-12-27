// 2.41: Disk alani: gereksiz / sen karar ver / dokunma, silme, tasima, "Kalsın". Yalnizca gecici klasorde calisir;
// Geri Donusum Kutusu, tarayicilar ve gercek onbellekler sahtedir (Recycle.Mover, Junks.Fake).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static readonly string[] None = new string[0];
    static SpaceRules NoRules() { return new SpaceRules(new Dictionary<string, string>(), None, None); }

    static void Bytes(string file, int size, int seed)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        byte[] b = new byte[size];
        new Random(seed).NextBytes(b);
        File.WriteAllBytes(file, b);
    }

    static void SpaceRulesTest()
    {
        Func<SpaceRules> fake = SpaceRules.Fake;
        SpaceRules.Fake = null;
        SpaceRules r = SpaceRules.Read(None);
        SpaceRules.Fake = fake;
        Func<Environment.SpecialFolder, string> f = Environment.GetFolderPath;
        string home = f(Environment.SpecialFolder.UserProfile), win = f(Environment.SpecialFolder.Windows), desk = f(Environment.SpecialFolder.DesktopDirectory);
        string open = "";
        foreach (string p in new[] { "C:\\", win, win + @"\System32\ntdll.dll", win + @"\WinSxS", f(Environment.SpecialFolder.ProgramFiles), f(Environment.SpecialFolder.ProgramFiles) + @"\X\y.dll", f(Environment.SpecialFolder.ProgramFilesX86), f(Environment.SpecialFolder.CommonApplicationData),
            home, desk, f(Environment.SpecialFolder.MyDocuments), home + @"\Downloads", home + @"\AppData", f(Environment.SpecialFolder.LocalApplicationData) + @"\X", SpaceRules.Parent(home), home + @"\..", @"C:\pagefile.sys", @"D:\Windows.old\x", @"D:\System Volume Information", @"D:\Oyun\steamapps\common\a.pak", @"C:\Is\.git\objects\pack\a.pack", typeof(Test).Assembly.Location, Path.GetDirectoryName(typeof(Test).Assembly.Location) })
            if (r.Refuse(p) == null) open += " " + p;
        Check(open == "", "Windows, programlar, ana klasorler, ayarlar ve calisan program kilitli" + open);

        SpaceRules u = new SpaceRules(new Dictionary<string, string> { { @"C:\K", "kilit" } }, new[] { @"C:\U\Masa" }, new[] { "\"C:\\U\\Masa\\arac.exe\"", @"C:\U\Is\Prog\p.exe" });
        Check(u.Above(@"C:\U\Masa\film.mkv") == null && u.Refuse(@"C:\U\Masa\arac.exe").Contains("program") && u.Refuse(@"C:\U\Masa").Contains("Ana klas"), "masaustundeki program butun masaustunu kilitlemez, kendisi kilitli");
        Check(u.Above(@"C:\U\Is\Prog\veri.bin") != null && u.Refuse(@"C:\U\Is") != null && u.Above(@"C:\U\Is\baska.zip") == null && u.Above(@"C:\Kk\a") == null && u.Above(@"C:\k\a") == "kilit", "program klasoru kilitli, yanindakiler degil; benzer ad karismaz");
        Check(SpaceScan.Hint(new SpaceItem { Path = @"C:\U\Downloads\Kur.exe", File = true, Written = DateTime.Now.AddDays(-800) }).Contains("Kurulum dosyası") && SpaceScan.Hint(new SpaceItem { Path = @"C:\U\Downloads\Kur.exe", File = true, Written = DateTime.Now.AddDays(-800) }).Contains("2 yıldır"), "ne oldugu ve ne zamandir degismedigi yazar");
        Func<string, string> hint = x => SpaceScan.Hint(new SpaceItem { Path = x, File = true });
        Check(hint(@"C:\U\Tel\Camera\a.mp4").Contains("yedeği yoksa") && hint(@"C:\U\20251111_125015.mp4").Contains("yedeği yoksa") && hint(@"C:\U\Dizi 1. Bölüm.mp4").Contains("izlediysen"), "kisisel cekime \"izlediysen sil\" denmez");
    }

    static void RelocatorTest(string root)
    {
        string a = root + @"\kaynak", hedef = root + @"\hedef";
        Directory.CreateDirectory(hedef);
        Action no = () => { };
        int commits = 0, cancels = 0;
        Relocator.ForceCopy = true;
        try
        {
            Func<string, string> make = n => { string d = a + "\\" + n; Bytes(d + @"\1.bin", 3 << 20, 1); Bytes(d + @"\alt\2.bin", 1000, 2); Directory.CreateDirectory(d + @"\bos"); File.WriteAllText(d + @"\sifir.txt", ""); return d; };
            string s = make("tam");
            DateTime old = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(s + @"\1.bin", old);
            File.SetAttributes(s + @"\alt\2.bin", FileAttributes.ReadOnly);
            byte[] was = File.ReadAllBytes(s + @"\1.bin");
            Relocator m = new Relocator();
            string e = m.Move(s, hedef + @"\tam", () => commits++, () => cancels++);
            string t = hedef + @"\tam";
            Check(e == null && commits == 1 && !Directory.Exists(s) && File.ReadAllBytes(t + @"\1.bin").SequenceEqual(was) && File.GetLastWriteTimeUtc(t + @"\1.bin") == old && (File.GetAttributes(t + @"\alt\2.bin") & FileAttributes.ReadOnly) != 0 && Directory.Exists(t + @"\bos") && File.Exists(t + @"\sifir.txt") && Directory.GetFileSystemEntries(a).Length == 0 && Directory.GetFileSystemEntries(hedef).Length == 1, "klasor kopyalanip dogrulanarak tasinir, tarih ve ozellikler korunur " + e);
            File.SetAttributes(t + @"\alt\2.bin", FileAttributes.Normal);

            Func<string, bool> whole = d => File.Exists(d + @"\1.bin") && File.Exists(d + @"\alt\2.bin") && Directory.GetFileSystemEntries(a).Length == 1 && Directory.GetFileSystemEntries(hedef).Length == 1;
            commits = 0;
            s = make("bozuk");
            Relocator.Copied = part => { using (FileStream x = File.OpenWrite(part + @"\1.bin")) { x.Seek(100, SeekOrigin.Begin); x.WriteByte(0); x.WriteByte(1); x.WriteByte(2); } };
            e = new Relocator().Move(s, hedef + @"\bozuk", () => commits++, no);
            Check(e != null && e.Contains("aynı çıkmadı") && commits == 0 && whole(s), "bozuk kopya fark edilir, eskisi durur, kopya silinir");
            Relocator.Copied = null;
            using (FileStream x = new FileStream(s + @"\alt\2.bin", FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                e = new Relocator().Move(s, hedef + @"\bozuk", () => commits++, no);
            Check(e != null && commits == 0 && whole(s), "icinden dosya acik olan klasor tasinmaz, eksilmez: " + e);
            Relocator.Copied = part => File.WriteAllText(s + @"\yeni.txt", "x");
            e = new Relocator().Move(s, hedef + @"\bozuk", () => commits++, no);
            Check(e != null && commits == 0 && whole(s) && File.Exists(s + @"\yeni.txt"), "tasinirken degisen klasor yerinde kalir: " + e);
            Relocator stop = new Relocator();
            Relocator.Copied = part => stop.Stop = true;
            e = stop.Move(s, hedef + @"\bozuk", () => commits++, no);
            Check(e != null && e.Contains("durduruldu") && commits == 0 && whole(s), "durdurunca eskisi yerinde, yarim kopya kalmaz");
            Relocator.Copied = null;
            e = new Relocator().Move(s, hedef + @"\bozuk", () => { throw new IOException("kayit yazilamadi"); }, no);
            Check(e != null && whole(s), "kayit yazilamazsa tasinmis sayilmaz: " + e);
            Check(new Relocator().Move(s, hedef + @"\tam", no, no) != null && whole(s), "var olanin ustune yazilmaz");
            Relocator.ForceCopy = false;
            commits = 0;
            e = new Relocator().Move(s, hedef + @"\bozuk", () => commits++, () => cancels++);
            Check(e == null && commits == 1 && cancels == 0 && !Directory.Exists(s) && File.Exists(hedef + @"\bozuk\1.bin"), "ayni diskte yalnizca yeri degisir");
        }
        finally { Relocator.ForceCopy = false; Relocator.Copied = null; }
    }

    static void UiSpace(string temp, string shot)
    {
        SpaceRulesTest();
        string root = temp + @"\yerac", scan = root + @"\disk", hedef = root + @"\baska", bin = root + @"\kutu", kept = Kept.File, told = null, asked = null;
        string stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(shot)), Path.GetFileNameWithoutExtension(shot)) + "-g";
        RelocatorTest(root + @"\motor");
        Directory.CreateDirectory(hedef); Directory.CreateDirectory(bin);
        Bytes(scan + @"\Indirilenler\kurulum.exe", 4 << 20, 1);
        Bytes(scan + @"\Indirilenler\film.mkv", 6 << 20, 2);
        Bytes(scan + @"\Belgeler\tatil.zip", 3 << 20, 3);
        Bytes(scan + @"\Belgeler\kopya1.dat", 2 << 20, 4);
        Bytes(scan + @"\Yedekler\kopya2.dat", 2 << 20, 4);
        Bytes(scan + @"\kilit\sistem.dll", 5 << 20, 5);
        Bytes(root + @"\Temp-onbellek\a.tmp", 1 << 20, 6);
        CleanPlan plan = new CleanPlan { Before = DateTime.Now.AddMinutes(5) };
        plan.Files.Add(new FileInfo(root + @"\Temp-onbellek\a.tmp"));
        plan.Bytes = 1 << 20;
        Func<string, bool> answer = MainForm.Answer;
        Action<string> say = MainForm.Told;
        Func<SpaceRules> rules = SpaceRules.Fake;
        bool browser = false, yes = true;
        try
        {
            Kept.File = root + @"\araclar.txt";
            SpaceRules.Fake = () => new SpaceRules(new Dictionary<string, string> { { scan + @"\kilit", "Deneme kilidi" } }, None, None);
            Junks.Fake = r => new List<Junk> { new Junk { Key = "a", Name = "Deneme önbelleği", Note = "geçici", Plan = plan, Bytes = plan.Bytes }, new Junk { Key = "b", Name = "Açık tarayıcı", Plan = new CleanPlan(), Bytes = 5, Programs = new[] { "tarayici" } }, new Junk { Key = "kutu", Name = "Geri Dönüşüm Kutusu (3 öğe)", Note = "Boşaltınca yer açılır", Bytes = 9 << 20, BinRoot = "Z:\\" } };
            Junks.Open = n => { browser = true; return true; };
            string emptied = null;
            Junks.Emptier = r => { emptied = r; return true; };
            Recycle.Mover = p => { if (p.EndsWith("tatil.zip")) return false; string to = bin + "\\" + Guid.NewGuid().ToString("N"); if (Directory.Exists(p)) Directory.Move(p, to); else File.Move(p, to); return true; };
            MainForm.Answer = q => { asked = q; return yes; };
            MainForm.Told = q => told = q;
            using (MainForm f = new MainForm(new WindowsStore(), root + @"\ui\ui.txt"))
            {
                f.Show();
                Wait(() => f.Loaded && f.HomeLoaded, 60000);
                f.SelectTab(MainForm.TabDiskSpace);
                Find<CheckBox>(f, x => x.AccessibleName == "Yinelenen dosyaları da bul").Checked = true;
                f.ScanSpace(scan + "\\");
                Wait(() => !f.SpaceBusy, 20000);
                Application.DoEvents();
                Grid g = Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Klasör ya da dosya");
                Func<string, bool> row = n => g.Items.Cast<ListViewItem>().Any(x => x.Name == n);
                Func<string, bool> head = n => g.Items.Cast<ListViewItem>().Any(x => x.Name.StartsWith("#") && x.Text.Contains(n));
                Action<string[]> pick = names => { g.SelectedItems.Clear(); foreach (ListViewItem x in g.Items) if (names.Contains(x.Name)) x.Selected = true; Application.DoEvents(); };
                Func<string, Button> b = n => Find<Button>(f, x => x.Visible && x.Text == n);
                Action settle = () => { Wait(() => !f.SpaceWorking, 20000); Application.DoEvents(); };
                string film = scan + @"\Indirilenler\film.mkv", kur = scan + @"\Indirilenler\kurulum.exe", zip = scan + @"\Belgeler\tatil.zip", k1 = scan + @"\Belgeler\kopya1.dat", k2 = scan + @"\Yedekler\kopya2.dat";
                Check(head("Gereksiz") && head("Sen karar ver: klas") && head("Sen karar ver: dosya") && head("kopyaları") && head("▸ Dokunma") && row("d|" + film) && row("y|" + k1) && row("y|" + k2) && !row("d|" + scan + @"\kilit\sistem.dll") && row("g|a") && row("g|kutu"), "bulunanlar gereksiz, sen karar ver ve dokunma diye ayrilir");
                Print(f, stem + "1.png");
                Check(!b("Sil…").Enabled && !b("Taşı…").Enabled && !b("Kalsın").Enabled && b("Gereksizleri temizle…").Enabled, "secim yokken silinemez");

                // ---- Sil ----
                pick(new[] { "d|" + kur });
                Print(f, stem + "2.png");
                yes = false;
                b("Sil…").PerformClick(); settle();
                Check(asked.Contains("Geri Dönüşüm") && asked.Contains("kurulum.exe") && File.Exists(kur), "once sorar, vazgecince dokunmaz");
                yes = true;
                b("Sil…").PerformClick(); settle();
                Check(!File.Exists(kur) && Directory.GetFileSystemEntries(bin).Length == 1 && !row("d|" + kur) && row("d|" + film) && File.ReadAllText(Journal.File).Contains("kurulum.exe"), "yalnizca secilen kutuya gider, listeden cikar, kaydi yazilir");
                pick(new[] { "d|" + zip });
                b("Sil…").PerformClick(); settle();
                Check(File.Exists(zip) && row("d|" + zip) && Find<Label>(f, x => x.Visible && x.Text.Contains("silinemedi")) != null, "silinemeyen silindi diye yazilmaz");
                pick(new[] { "y|" + k1, "y|" + k2 });
                yes = false;
                b("Sil…").PerformClick(); settle();
                Check(asked.Contains("bütün kopyaları") && File.Exists(k1) && File.Exists(k2), "butun kopyalar secilince uyarir");
                yes = true;
                pick(new[] { "y|" + k2 });
                b("Sil…").PerformClick(); settle();
                Check(!asked.Contains("bütün kopyaları") && File.Exists(k1) && !File.Exists(k2) && !row("y|" + k1), "tek kopya kalinca yinelenen sayilmaz");

                // ---- Kalsin ----
                pick(new[] { "d|" + film });
                b("Kalsın").PerformClick(); settle();
                Check(!row("d|" + film) && head("▸ Kalsın dediklerin"), "Kalsin dedigin ayri bolume gecer");
                f.Changed();
                OpenChange keep = f.OpenChanges().Find(x => x.Id == MainForm.KeepPrefix + film);
                string folder = scan + @"\Indirilenler";
                pick(new[] { "k|" + folder });
                Check(keep != null && (!row("k|" + folder) || !b("Sil…").Enabled), "icinde Kalsin dedigin yer olan klasor silinemez");
                keep.Undo();
                Application.DoEvents();
                Check(row("d|" + film) && !keep.Still(), "Kalsin geri alininca yeniden sorulur");

                // ---- Tasi ----
                MainForm.FolderAnswer = q => scan + @"\kilit";
                pick(new[] { "d|" + film });
                b("Taşı…").PerformClick(); settle();
                Check(told != null && told.Contains("Deneme kilidi") && File.Exists(film), "kilitli klasore tasinmaz");
                MainForm.FolderAnswer = q => hedef;
                b("Taşı…").PerformClick(); settle();
                Check(asked.Contains("yer açılmaz") && !File.Exists(film) && File.Exists(hedef + @"\film.mkv"), "ayni diske tasirken yer acilmayacagi soylenir");
                f.Changed();
                OpenChange moved = f.OpenChanges().Find(x => x.Id.StartsWith(MainForm.MovedPrefix));
                Check(moved != null && moved.Old == film && moved.New == hedef + @"\film.mkv" && moved.Slow == null, "tasima \"Geri al\" sayfasinda");
                moved.Undo();
                Check(File.Exists(film) && !File.Exists(hedef + @"\film.mkv") && !moved.Still(), "geri alinca eski yerine doner");

                // Baska disk gibi: kopyala, dogrula, sil; geri donus de arka planda
                Relocator.ForceCopy = true;
                f.ScanSpace(scan + "\\");
                Wait(() => !f.SpaceBusy, 20000);
                Application.DoEvents();
                pick(new[] { "d|" + film });
                bool busy = false, shut = false;
                Relocator.Copied = p => { f.Invoke(new Action(() => { busy = JobOn(f, "Dosya taşınıyor") != null; f.Close(); shut = f.IsDisposed; })); };
                b("Taşı…").PerformClick(); settle();
                Relocator.Copied = null;
                Check(File.Exists(hedef + @"\film.mkv") && !File.Exists(film) && busy && !shut && told.Contains("sürüyor"), "tasima ustte gorunur, surerken pencere kapanmaz");
                f.Changed();
                moved = f.OpenChanges().Find(x => x.Id.StartsWith(MainForm.MovedPrefix));
                Check(moved != null && moved.Slow != null, "baska diskten donus arka planda yapilir");
                moved.Slow(); settle();
                Check(File.Exists(film) && !File.Exists(hedef + @"\film.mkv") && !moved.Still(), "baska diskten de eski yerine doner");
                Relocator.ForceCopy = false;

                // ---- Gereksizler ----
                List<string> ticked = null;
                PickForm.Answer = (title, items) => { ticked = items.Where(x => x.Checked).Select(x => x.Text).ToList(); return true; };
                f.ScanSpace(scan + "\\");
                Wait(() => !f.SpaceBusy, 20000);
                Application.DoEvents();
                b("Gereksizleri temizle…").PerformClick(); settle();
                Check(browser && ticked.Count == 1 && ticked[0].StartsWith("Deneme") && !File.Exists(root + @"\Temp-onbellek\a.tmp") && row("g|b") && !row("g|a") && emptied == null, "gereksizler secili gelir; acik tarayici ve kutu bunun disinda");
                pick(new[] { "g|kutu" });
                b("Kutuyu boşalt…").PerformClick(); settle();
                Check(emptied == "Z:\\" && asked.Contains("geri getirilemez") && !row("g|kutu"), "kutu ancak ayrica sorulup bosaltilir");
                System.Drawing.Size was = f.Size;
                f.Size = f.MinimumSize;
                Application.DoEvents();
                Print(f, stem + "3.png");
                Control bar = b("Taşı…").Parent;
                Check(bar.Controls.Cast<Control>().All(x => x.Right <= bar.Width && x.Bottom <= bar.Height), "en kucuk pencerede dugmeler sigar");
                f.Size = was;
                f.Close();
            }
        }
        finally
        {
            Kept.File = kept; MainForm.Answer = answer; MainForm.Told = say; MainForm.FolderAnswer = null; SpaceRules.Fake = rules; Junks.Fake = null; Junks.Emptier = null; Recycle.Mover = null; PickForm.Answer = null;
            Relocator.ForceCopy = false; Relocator.Copied = null;
        }
    }
}
