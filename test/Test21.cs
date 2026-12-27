// 2.1: son tarama, ne degisti, tarayici nobeti, tanidiklarim ve arama testleri
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static Entry Item(Kind kind, string id, string command, string state)
    {
        return new Entry { Kind = kind, Id = id, Name = id, Command = command, State = state, Info = new Info { Advice = Advice.SanaBagli, Text = "açıklama\tve\nsatır" } };
    }

    static string Story(Diary d) { return string.Join(" ", d.Events.ConvertAll(h => h.What + ":" + h.Name).ToArray()); }

    static void Diaries(string temp)
    {
        string raw = "a\tb\\n\r\n\\";
        Check(string.Join("|", Fields.Split(Fields.Join(raw, "", "x"))) == raw + "||x", "alanlar bozulmadan yazilip okunur");

        string dir = temp + @"\gunluk";
        Dictionary<string, string> no = new Dictionary<string, string>();
        Predicate<string> ours = z => true;
        Entry a = Item(Kind.Gorev, @"\A", @"C:\x y\a.exe ""b"" \n", States.Acik), b = Item(Kind.Servis, "B", "b.exe", States.Otomatik), c = Item(Kind.Acilis, "HKCU|Run|C", "c 1.2.3", States.Kapali);
        a.Microsoft = a.Rare = true; a.When = "Her gün"; a.LastRun = new DateTime(2026, 1, 2, 3, 4, 5); a.Alarms.Add("bir"); a.Alarms.Add("iki"); a.Commands.Add("k"); a.Locked = "kilitli"; a.Power = 2;
        Diary d = new Diary(dir);
        Check(d.Last(false).Count == 0 && d.Before == DateTime.MinValue, "ilk acilista eski liste yok");
        d.Compare(new List<Entry> { a, b, c }, no, ours, false);
        Check(d.Events.Count == 0, "ilk tarama olay sayilmaz");
        d = new Diary(dir);
        Entry r = d.Last(false).Find(x => x.Id == @"\A");
        Check(d.Last(false).Count == 3 && r.Command == a.Command && r.Microsoft && r.Rare && !r.Signed && r.When == a.When && r.LastRun == a.LastRun && r.NextRun == DateTime.MinValue && r.Alarms.Count == 2 && r.Commands.Count == 1 && r.Locked == "kilitli" && r.Power == 2 && r.Info.Text == a.Info.Text && r.Info.Advice == Advice.SanaBagli && r.State == States.Acik, "son liste eksiksiz geri gelir");
        Check(d.Last(false).Find(x => x.Id == "B").Locked == null, "kilitsiz oge kilitsiz kalir");

        Entry b2 = Item(Kind.Servis, "B", "b.exe", States.Kapali), c2 = Item(Kind.Acilis, "HKCU|Run|C", "c 1.2.4", States.Acik), n = Item(Kind.Gorev, @"\Yeni", "n.exe", States.Acik);
        d.Compare(new List<Entry> { b2, c2, n }, no, ours, false);
        Check(Story(d) == @"Kapandı:B Açıldı:HKCU|Run|C Eklendi:\Yeni Silindi:\A", "eklenen, acilan, kapanan ve silinen bulunur: " + Story(d));
        Check(d.Events[0].Detail == "Otomatik → Kapalı", "eski ve yeni durum yazar");
        d = new Diary(dir);
        Check(d.Events.Count == 4 && d.Events[2].Important && !d.Events[3].Important, "olaylar hatirlanir");
        d.Compare(new List<Entry> { b2, c2, n }, no, ours, false);
        Check(d.Events.Count == 4, "ayni olay yeniden yazilmaz");
        Entry n2 = Item(Kind.Gorev, @"\Yeni", "kotu.exe", States.Acik);
        d.Compare(new List<Entry> { b2, c2, n2 }, no, ours, false);
        Check(d.Events.Count == 5 && d.Events[4].What == "Değişti" && d.Events[4].Detail.Contains("kotu.exe"), "calistirdigi sey degisince yazar");

        // Kullanicinin kendi degisikligi
        d.Mine(Kind.Servis, "B", States.Elle);
        d.Flush();
        d = new Diary(dir);
        d.Compare(new List<Entry> { Item(Kind.Servis, "B", "b.exe", States.Elle), c2, n2 }, no, ours, false);
        Check(d.Events.Count == 5, "kullanicinin kendi degisikligi olay olmaz");

        // Yonetici taramasi daha cok sey gorur
        Entry hid = Item(Kind.Gorev, @"\Gizli", "g.exe", States.Acik), b3 = Item(Kind.Servis, "B", "b.exe", States.Elle);
        d.Compare(new List<Entry> { b3, c2, n2, hid }, no, ours, true);
        Check(d.Events.Count == 5, "ilk yonetici taramasinda gorunenler yeni sayilmaz");
        d = new Diary(dir);
        Check(d.Last(false).Count == 3 && d.Last(true).Count == 4, "yalnizca yoneticinin gordugu, normal acilista gosterilmez");
        d.Compare(new List<Entry> { b3, c2, n2 }, no, ours, false);
        Check(d.Events.Count == 5, "yonetici olmadan gorunmeyen silinmis sayilmaz");
        d.Compare(new List<Entry> { b3, c2, n2 }, no, ours, true);
        Check(d.Events.Count == 6 && d.Events[5].What == "Silindi" && d.Events[5].Id == @"\Gizli", "gercekten silinen yonetici taramasinda bulunur");

        // Ayarlar
        string id = Tweaks.All[0].Id;
        d.Compare(new List<Entry> { b3, c2, n2 }, new Dictionary<string, string> { { id, States.Kapali } }, ours, true);
        Check(d.Events.Count == 6, "ayarin ilk gorulmesi olay degil");
        d = new Diary(dir);
        d.Compare(new List<Entry> { b3, c2, n2 }, new Dictionary<string, string> { { id, States.Acik } }, ours, true);
        Check(d.Events.Count == 7 && d.Events[6].What == "Yeniden açıldı", "yeniden acilan ayar bulunur");

        // Tarayici dosyasi o an okunamadiysa eklentiler "silindi" gorunmesin
        Entry e1 = Item(Kind.Eklenti, "Chrome|Default|a", "", States.Acik), e2 = Item(Kind.Eklenti, "Chrome|Default|b", "", States.Acik);
        d.Compare(new List<Entry> { b3, c2, n2, e1, e2 }, no, ours, true);
        int k = d.Events.Count;
        d.Compare(new List<Entry> { b3, c2, n2 }, no, ours, true);
        Check(d.Events.Count == k, "okunamayan tarayici dosyasi silinme sayilmaz");
        d.Compare(new List<Entry> { b3, c2, n2, e1 }, no, ours, true);
        Check(d.Events.Count == k + 1, "kaldirilan eklenti bulunur");
        File.WriteAllText(dir + @"\son-tarama.txt", "bozuk\n\t\t\n#tur");
        Check(new Diary(dir).Last(true).Count == 0, "bozuk dosya programi durdurmaz");
    }

    static void Guards(string temp)
    {
        string local = Extensions.Local, roaming = Extensions.Roaming, dir = temp + @"\nobet";
        try
        {
            Extensions.Local = dir + @"\L"; Extensions.Roaming = dir + @"\R";
            string chrome = Extensions.Local + @"\Google\Chrome\User Data\Default\", opera = Extensions.Roaming + @"\Opera Software\Opera Stable\Default\", fox = Extensions.Roaming + @"\Mozilla\Firefox\Profiles\x.default\";
            foreach (string f in new[] { chrome + @"Network\Cookies", chrome + "Login Data", chrome + "Bookmarks", opera + @"Network\Cookies", fox + "cookies.sqlite" }) { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, ""); }
            List<GuardFile> files = Guard.Files();
            Check(files.Count == 4 && !files.Exists(f => f.Path.EndsWith("Bookmarks")), "yalnizca oturum ve sifre dosyalari izlenir (" + files.Count + ")");
            Guard g = new Guard(dir);
            Check(!g.On && g.Visits.Count == 0, "nobet varsayilan olarak kapali");
            DateTime t = new DateTime(2026, 12, 1, 10, 0, 0);
            g.Add(@"C:\kotu\calan.exe", chrome.ToUpperInvariant() + @"NETWORK\COOKIES", t, files);
            g.Add(@"C:\KOTU\calan.exe", chrome + "Login Data", t.AddHours(1), files);
            g.Add(@"C:\kotu\calan.exe", @"C:\baska\dosya.txt", t, files);
            g.Add("", chrome + "Login Data", t, files);
            Visit v = new List<Visit>(g.Visits.Values)[0];
            Check(g.Visits.Count == 1 && v.Count == 2 && v.What.Count == 2 && v.First == t && v.Last == t.AddHours(1) && v.Browser == "Chrome" && v.Name == "calan.exe", "acan program tek satirda toplanir");
            g.Approve(v, true);
            v = new List<Visit>(new Guard(dir).Visits.Values)[0];
            Check(v.Approved && v.Count == 2 && v.What.Contains("Kayıtlı şifreler") && v.Last == t.AddHours(1), "gorulenler hatirlanir");
            string fake = dir + @"\chrome.exe";
            File.Copy(typeof(Test).Assembly.Location, fake);
            Check(!Guard.IsOwner(fake, "Chrome"), "sahte chrome.exe tarayici sayilmaz");
            string real = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) + @"\Microsoft\Edge\Application\msedge.exe";
            if (File.Exists(real)) Check(Guard.IsOwner(real, "Edge") && !Guard.IsOwner(real, "Chrome"), "gercek Edge yalnizca kendi verisinin sahibidir");
            if (!MainForm.IsAdmin) Check(Throws<UnauthorizedAccessException>(g.Start) && !new Guard(dir).On, "yonetici olmadan nobet baslamaz, yarim kalmaz");
        }
        finally { Extensions.Local = local; Extensions.Roaming = roaming; }
    }

    static void Familiar(string temp)
    {
        string file = temp + @"\tani\taninanlar.txt";
        Entry bad = Task(@"\S", "powershell.exe -w hidden", "Komut dosyası", true), fine = Task(@"\F", @"C:\P\f.exe", "Firma", true);
        List<Entry> all = new List<Entry> { bad };
        new Baseline(file).Check(all, false);
        all.Add(fine);
        Baseline b = new Baseline(file);
        Check(b.Check(all, false).Count == 2 && b.Familiar.Count == 0, "once ikisi de listede");
        b.Approve(all);
        Check(b.Check(all, false).Count == 0 && b.Familiar.Count == 2 && b.Familiar[0].Familiar && b.Familiar[0].Suspicious && !b.Familiar[1].Suspicious, "taniyorum denenler Tanidiklarim'a gecer, nedeni saklanir");
        b.Forget(bad, true); b.Forget(fine, false);
        List<Finding> f = new Baseline(file).Check(all, false);
        Check(f.Count == 2 && f[0].Status == "Şüpheli" && f[1].Status == "Yeni" && !f[1].Fresh, "artik tanimiyorum denince geri doner, yeniden uyari cikmaz");
        b.Approve(new[] { bad });
        bad.Command = "powershell.exe -w hidden -enc SQBFAFgAIAAoAE4AZQB3AC0A"; bad.Commands[0] = bad.Command;
        f = b.Check(all, false);
        Check(b.Familiar.Count == 0 && f.Exists(x => x.Changed && x.Suspicious), "taninan degisince Tanidiklarim'dan cikar");
    }

    /// Acik pencerede: arama, tanidiklarim ve ikinci acilis
    static void Searching(MainForm f, string stem)
    {
        Check(Grid.Plainly("GÜNCELLEYİCİ Işık") == "guncelleyici isik", "arama Turkce harf ayirmaz");
        TextBox box = Find<TextBox>(f, x => x.AccessibleName == "Listelerde ara");
        Grid services = Find<Grid>(f, x => x.Columns[0].Text == "Servis"), security = Find<Grid>(f, x => x.Columns[0].Text == "Durum" && x.Columns.Count == 7);
        f.SelectTab(MainForm.TabServices);
        Application.DoEvents();
        int before = services.Items.Count;
        string name = null;
        foreach (Line i in services.Items) if (i.Head == null) { name = i.Text; break; }
        if (name != null)
        {
            box.Text = name.ToUpperInvariant();
            Application.DoEvents();
            Check(services.Hits >= 1 && services.Items.Count <= before && Has(services, name), "arama adi bulur");
            Print(f, stem + "ara.png");
        }
        box.Text = "bulunmayacak-xyz";
        Application.DoEvents();
        Check(services.Items.Count == 0 && services.NoMatch().StartsWith("Aramana"), "bulunmayinca bos kalir ve aciklar");
        Print(f, stem + "ara-yok.png");
        box.Text = "";
        Application.DoEvents();
        Check(services.Items.Count == before, "arama silinince liste geri gelir");

        f.SelectTab(MainForm.TabSecurity);
        Application.DoEvents();
        Line row = null;
        foreach (Line i in security.Items) if (i.Head == null && !((Finding)i.Tag).Familiar) { row = i; break; }
        if (row != null)
        {
            row.Selected = true;
            Application.DoEvents();
            Button yes = Find<Button>(f, x => x.Text == "Bunu tanıyorum"), no = Find<Button>(f, x => x.Text == "Artık tanımıyorum");
            Check(yes.Enabled && !no.Enabled, "taninmayan satirda yalnizca taniyorum acik");
            yes.PerformClick();
            Application.DoEvents();
            row = (Line)security.Items[row.Name];
            Check(row != null && row.Rank == 3 && no.Enabled && !yes.Enabled, "satir Tanidiklarim bolumune gecer");
            Print(f, stem + "tanidik.png");
            no.PerformClick();
            Application.DoEvents();
            Check(((Line)security.Items[row.Name]).Rank != 3, "artik tanimiyorum geri tasir");
        }
        Again(f);
    }

    static bool Has(Grid g, string text) { foreach (ListViewItem i in g.Items) if (i.Text == text) return true; return false; }

    /// Ayni klasorle ikinci pencere: liste tarama bitmeden gorunur, onunla islem yapilamaz
    static void Again(MainForm f)
    {
        string dir = Path.GetDirectoryName(uiFile);
        Check(File.Exists(dir + @"\son-tarama.txt"), "tarama saklanir");
        using (MainForm g = new MainForm(new WindowsStore(), uiFile))
        {
            System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
            g.Show();
            Grid services = Find<Grid>(g, x => x.Columns[0].Text == "Servis"), changes = Find<Grid>(g, x => x.Columns[0].Text == "Ne oldu");
            g.SelectTab(MainForm.TabServices);
            Application.DoEvents();
            Check(!g.Loaded && services.Items.Count > 0, "ikinci acilista liste hemen gorunur (" + w.ElapsedMilliseconds + " ms)");
            Check(Find<Label>(g, x => x.Text.StartsWith("Önceki taramadan")) != null, "eski liste oldugu yazar");
            Wait(() => g.Loaded, 60000);
            Console.WriteLine("       ikinci acilis denetimi " + w.ElapsedMilliseconds + " ms");
            Check(g.Loaded && services.Items.Count > 0, "denetim biter");
            foreach (ListViewItem i in changes.Items) Console.WriteLine("     > degisen: " + i.Text + " | " + (i.SubItems.Count > 3 ? i.SubItems[1].Text + " | " + i.SubItems[3].Text : ""));
            g.Close();
        }
    }

    static string uiFile;

    /// Yonetici olarak: gercek denetim, deneme klasorundeki sahte tarayici dosyasiyla. Sonunda her sey eski haline doner.
    static int RealGuard(string result)
    {
        StreamWriter o = new StreamWriter(result) { AutoFlush = true };
        Console.SetOut(o);
        string dir = Path.Combine(Path.GetTempPath(), "ArkaPlanBekcisiNobet-" + Guid.NewGuid().ToString("N"));
        try
        {
            Extensions.Local = dir + @"\L"; Extensions.Roaming = dir + @"\R";
            string cookies = Extensions.Local + @"\Google\Chrome\User Data\Default\Network\Cookies";
            Directory.CreateDirectory(Path.GetDirectoryName(cookies));
            File.WriteAllText(cookies, "deneme");
            Guard g = new Guard(dir);
            g.Start();
            Console.WriteLine("asil denetim degeri " + g.Original);
            Check(g.On && new Guard(dir).On, "nobet basladi");
            File.ReadAllText(cookies);
            for (int i = 0; i < 20 && g.Visits.Count == 0; i++) { Thread.Sleep(250); g.Update(); }
            Check(g.Visits.Count == 1 && new List<Visit>(g.Visits.Values)[0].Name.Equals("Test.exe", StringComparison.OrdinalIgnoreCase), "dosyayi acan bulundu");
            int n = g.Visits.Count == 0 ? 0 : new List<Visit>(g.Visits.Values)[0].Count;
            g.Update();
            Check(g.Visits.Count == 1 && new List<Visit>(g.Visits.Values)[0].Count == n, "ayni olay iki kez sayilmaz");
            g.Stop();
            Check(!g.On && Guard.PolicyNow() == g.Original, "denetim ayari eski haline dondu");
            Check(File.GetAccessControl(cookies, System.Security.AccessControl.AccessControlSections.Audit).GetAuditRules(true, false, typeof(System.Security.Principal.SecurityIdentifier)).Count == 0, "dosyadaki isaret kalkti");
        }
        catch (Exception e) { Console.WriteLine("HATA   " + e); failed++; }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        Console.WriteLine(failed == 0 ? "Butun testler gecti" : failed + " test basarisiz");
        o.Close();
        return failed;
    }
}
