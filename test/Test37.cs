// 2.23: Hassas yerler ve supheli etkinlik. Gercek hassas dosyalar acilmaz; disk olaylari, baglantilar ve surec yollari sahtedir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static void Sensitive(MainForm f, string stem, string temp)
    {
        Func<List<Connection>> read = Ports.Read;
        Func<int, string> pathOf = MainForm.PathOfPid;
        Action<string, string> launch = MainForm.Launch;
        try
        {
            // ---- Kurallar ----
            string why;
            SensitivePlace vault = new SensitivePlace { Name = "Oyun oturumu", Path = temp + @"\hassas\oturum.dat", Owner = "Valve" }, note = new SensitivePlace { Name = "Notlar", Path = temp + @"\hassas\not", Folder = true, Plain = true };
            FileFacts none = new FileFacts(), ms = new FileFacts { Signed = true, Microsoft = true, Publisher = "Microsoft" }, valve = new FileFacts { Signed = true, Publisher = "Valve Corp." }, other = new FileFacts { Signed = true, Publisher = "Firma" }, fake = new FileFacts { Publisher = "Valve Corp." };
            Check(vault.Has(vault.Path + "-journal") && note.Has(note.Path + @"\a.bin") && !note.Has(note.Path + "2"), "hassas yer yoldan taninir");
            Check(SuspectRules.Touch(@"C:\s\steam.exe", valve, vault, out why) == 0 && SuspectRules.Touch(@"C:\s\steam.exe", fake, vault, out why) == 2, "sahibi imzasiyla taninir, imzasiz taklit supheli");
            Check(SuspectRules.Touch(@"C:\W\lsass.exe", ms, vault, out why) == 0 && SuspectRules.Touch(@"C:\W\powershell.exe", ms, vault, out why) == 2 && SuspectRules.Touch(@"C:\a.exe", other, vault, out why) == 1 && SuspectRules.Touch("", none, vault, out why) == 1, "Windows'un kendisi normal, komut araci supheli, baska program goz at");
            Check(SuspectRules.Touch(@"C:\a.exe", none, note, out why) == 1, "duz yazili yerde imzasiz program yalnizca goz at");
            Check(SuspectRules.Net(@"C:\W\mshta.exe", ms, out why) == 2 && SuspectRules.Net(@"C:\W\cmd.exe", ms, out why) == 1 && SuspectRules.Net(Path.GetTempPath() + "x.exe", none, out why) == 2 && SuspectRules.Net(@"C:\P\x.exe", none, out why) == 1 && SuspectRules.Net(@"C:\P\x.exe", other, out why) == 0, "internet kurallari");
            Check(SuspectRules.Bulk(none, 49, out why) == 0 && SuspectRules.Bulk(none, 50, out why) == 2 && SuspectRules.Bulk(other, 50, out why) == 0 && SuspectRules.Bulk(other, 500, out why) == 1 && SuspectRules.Bulk(ms, 5000, out why) == 0, "toplu degisiklik kurali");
            Check(SuspectRules.Outside(IPAddress.Parse("8.8.8.8")) && SuspectRules.Outside(IPAddress.Parse("2a00:1450::1")) && !new[] { "192.168.1.4", "10.1.1.1", "172.16.0.1", "127.0.0.1", "::1", "fe80::1", "fd00::1", "::ffff:192.168.1.4" }.Any(x => SuspectRules.Outside(IPAddress.Parse(x))), "ev agi internet sayilmaz");

            // ---- Hassas yerler sayfasi ----
            Places.Fake = () => new List<SensitivePlace> { vault, note };
            f.SelectTab(MainForm.TabPlaces);
            Wait(() => f.PlacesLoaded, 10000);
            Application.DoEvents();
            Grid pg = Find<Grid>(f, x => x.Columns.Count == 5 && x.Columns[0].Text == "Yer");
            Check(Rows<SensitivePlace>(pg) == 2 && ((SensitivePlace)pg.Items.Cast<ListViewItem>().First(x => x.Tag is SensitivePlace).Tag).Plain, "duz yazili yerler en ustte");
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("2 hassas yer var, 1 tanesi düz yazıyla")) != null, "hassas yerlerin ozeti");

            // ---- Supheli etkinlik ----
            string bad = temp + @"\hassas\hirsiz.exe", notepad = Environment.SystemDirectory + @"\notepad.exe";
            Directory.CreateDirectory(Path.GetDirectoryName(bad));
            File.WriteAllText(bad, "sahte");
            MainForm.PathOfPid = pid => pid == 900 ? bad : pid == 901 ? notepad : pid == 902 ? "" : null;
            Ports.Read = () => new List<Connection>
            {
                new Connection { Tcp = true, State = Connection.Established, Pid = 900, Local = IPAddress.Parse("192.168.1.2"), LocalPort = 5000, Remote = IPAddress.Parse("203.0.113.7"), RemotePort = 443 },
                new Connection { Tcp = true, State = Connection.Established, Pid = 901, Local = IPAddress.Parse("192.168.1.2"), LocalPort = 5001, Remote = IPAddress.Parse("203.0.113.8"), RemotePort = 443 },
            };
            List<DiskEvent> queue = new List<DiskEvent>
            {
                Ev(DiskOp.Open, 900, 61, 0, 0, vault.Path), Ev(DiskOp.Read, 900, 61, 0, 4096, null), Ev(DiskOp.Read, 900, 61, 0, 4096, null),
                Ev(DiskOp.Open, 901, 62, 0, 0, vault.Path), Ev(DiskOp.Read, 901, 62, 0, 10, null),
                Ev(DiskOp.Open, 902, 63, 0, 0, note.Path + @"\a.bin"), Ev(DiskOp.Read, 902, 63, 0, 10, null),
                Ev(DiskOp.Open, 903, 64, 0, 0, vault.Path), Ev(DiskOp.Read, 903, 64, 0, 10, null),
                Ev(DiskOp.Open, 900, 65, 0, 0, @"C:\baska\dosya.txt"), Ev(DiskOp.Read, 900, 65, 0, 10, null),
            };
            f.FakeDiskEvents = () => { List<DiskEvent> x = queue; queue = new List<DiskEvent>(); return x; };
            f.SelectTab(MainForm.TabSuspect);
            Application.DoEvents();
            Button start = Find<Button>(f, x => x.AccessibleName == "Şüpheli etkinlik izleme");
            Check(!f.SuspectsOn && !f.DiskWatching, "izleme kendiliginden baslamaz");
            start.PerformClick();
            Grid sg = Find<Grid>(f, x => x.Columns.Count == 7 && x.Columns[2].Text == "Ne yaptı");
            Wait(() => Rows<Suspect>(sg) >= 3, 15000);
            List<Suspect> got = sg.Items.Cast<ListViewItem>().Where(x => x.Tag is Suspect).Select(x => (Suspect)x.Tag).ToList();
            Check(got.Count == 3 && got.Count(x => x.File == bad && x.Level == 2) == 2 && got.Count(x => x.File == "") == 1, "yabanci program yakalanir; Windows'un kendisi ve ilgisiz dosya gorunmez (" + got.Count + ")");
            Check(got.First(x => x.File == bad && x.Did.Contains("Oyun oturumu")).Count == 2, "kac kez dokundugu sayilir");
            Select<Suspect>(sg, x => x.File == bad && x.Did.Contains("Oyun oturumu"));
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("hem hassas bir yere dokunmuş hem de internete bağlanmış")) != null, "hassas yer + internet birlikte uyarilir");
            Print(f, stem + "61.png");
            Button know = Find<Button>(f, x => x.Visible && x.Text == "Bunu tanıyorum");
            know.PerformClick();
            Application.DoEvents();
            Check(sg.Items.Cast<ListViewItem>().Count(x => x.Tag is Suspect && ((Suspect)x.Tag).Known) == 2 && know.Text == "Artık tanımıyorum", "taninan program ayrilir");
            know.PerformClick();
            Application.DoEvents();
            Check(sg.Items.Cast<ListViewItem>().All(x => !(x.Tag is Suspect) || !((Suspect)x.Tag).Known), "tanima geri alinir");
            f.ToTray();
            Application.DoEvents();
            Check(!f.SuspectsOn && !f.DiskWatching, "saatin yanina kuculunce izleme durur");
            f.FromTray(MainForm.TabSuspect);
            Application.DoEvents();

            // ---- Bu bilgisayar (yalnizca var mi diye bakilir) ----
            Places.Fake = null;
            MainForm.PathOfPid = pathOf;
            System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
            List<SensitivePlace> real = Places.Read();
            Check(real.All(p => p.Name != "" && p.What != "" && p.Advice != "" && Path.IsPathRooted(p.Path)), "bu bilgisayarin hassas yerleri bulunur (" + real.Count + ", " + w.ElapsedMilliseconds + " ms)");
            foreach (SensitivePlace p in real) Console.WriteLine("        " + (p.Plain ? "duz     " : "sifreli ") + (p.Name.StartsWith("Belge:") ? "Belge" : p.Name));
            Check(pathOf(System.Diagnostics.Process.GetCurrentProcess().Id).EndsWith("Test.exe", StringComparison.OrdinalIgnoreCase) && pathOf(0x7FFFFFF0) == "", "surec yolu okunur, kapanmis surec ayirt edilir");
        }
        finally { Places.Fake = null; Ports.Read = read; MainForm.PathOfPid = pathOf; MainForm.Launch = launch; f.FakeDiskEvents = null; }
    }
}
