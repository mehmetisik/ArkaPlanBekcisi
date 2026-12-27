// 2.16: "Geri al" sayfasinda her degisiklik tek yerde: tek tek ve hepsi birden geri alinir, sonra denetlenir.
// Gercek ayarlara dokunulmaz: DNS, paylasim, sertifika, geri yukleme alani ve uyandirma sahte; PATH ve sag tik test anahtarlarinda.
// "Hepsini geri al" yalnizca listede testin kendi degisiklikleri varsa basilir (bilgisayardaki gercek degisiklikler geri alinmasin).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ArkaPlanBekcisi;
using Microsoft.Win32;

static partial class Test
{
    static void UndoCenter(MainForm f, string stem, string temp)
    {
        Func<string, bool> answer = MainForm.Answer;
        Func<bool> shell = Handy.RestartShell;
        string kept = Kept.File, originals = Tweaks.OriginalsFile, journalFile = Journal.File, blocked = ContextMenus.BlockedKey;
        NetAccess net = Net.Access;
        ShareAccess shares = Shares.Access;
        CertAccess certs = RootCerts.Access;
        ShadowAccess shadow = Shadow.Access;
        Func<bool, bool, RegistryKey> pathKey = PathVar.Key;
        Func<string, bool> missing = PathVar.Missing;
        Func<string, string> powercfg = Sleep.Powercfg;
        const string root = @"Software\ArkaPlanBekcisiTest216";
        int restarts = 0;
        try
        {
            MainForm.Answer = q => true;
            MainForm.PretendAdmin = true;
            Handy.RestartShell = () => { restarts++; return true; };
            Kept.File = temp + @"\216\araclar.txt";
            Tweaks.OriginalsFile = temp + @"\216\asil.txt";
            Journal.File = temp + @"\216\islemler.txt";
            Directory.CreateDirectory(temp + @"\216");
            File.WriteAllText(Journal.File, ""); // ilk acilis degil: yapilma zamanlari yazilsin
            Registry.CurrentUser.DeleteSubKeyTree(root, false);

            // ---- Degisiklikler: her turden bir tane ----
            FakeNet n = new FakeNet();
            Net.Access = n;
            Button fast = Find<Button>(f, x => x.AccessibleName == "Hızlı DNS (Cloudflare 1.1.1.1)");
            f.SelectTab(MainForm.TabTools);
            fast.Press(f);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root + @"\U")) k.SetValue("Path", @"C:\A;C:\YOK1", RegistryValueKind.ExpandString);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root + @"\M")) k.SetValue("Path", @"C:\B;C:\YOK2", RegistryValueKind.ExpandString);
            PathVar.Key = (machine, write) => Registry.CurrentUser.OpenSubKey(root + (machine ? @"\M" : @"\U"), write);
            PathVar.Missing = x => x.Contains("YOK");
            PathVar.Remove(PathVar.Find(true));
            FakeShares fs = new FakeShares();
            fs.Live["Belgeler"] = new ShareBackup { Name = "Belgeler", Path = @"C:\Belgeler", Sddl = "D:(A;;0x1200a9;;;WD)" };
            Shares.Access = fs;
            Shares.Close(new Share { Name = "Belgeler", Path = @"C:\Belgeler" });
            FakeCerts fc = new FakeCerts();
            fc.Store.Add(new RootCert { Thumb = "BBBB", Name = "Garip Kök", User = true, Blob = new byte[] { 2, 3 } });
            RootCerts.Access = fc;
            RootCerts.Remove(new RootCert { Thumb = "BBBB", Name = "Garip Kök", User = true, Store = "Root", Blob = new byte[] { 2, 3 } });
            FakeShadow fsh = new FakeShadow();
            Shadow.Access = fsh;
            Shadow.Shrink(fsh.Read());
            ContextMenus.BlockedKey = root + @"\Blocked";
            ContextMenus.Set(new MenuHandler { Clsid = "{44444444-4444-4444-4444-444444444444}", Name = "Deneme menüsü" }, false);
            HashSet<string> armed = new HashSet<string> { "HID fare" };
            Sleep.Powercfg = a =>
            {
                if (a.StartsWith("/devicequery")) return string.Join("\r\n", armed.ToArray()) + "\r\n";
                string dev = a.Contains("\"") ? a.Split('"')[1] : "";
                if (a.StartsWith("/devicedisablewake")) armed.Remove(dev);
                if (a.StartsWith("/deviceenablewake")) armed.Add(dev);
                return "";
            };
            Sleep.SetWake("HID fare", false);

            // ---- Hepsi Geri al sayfasinda ----
            f.SelectTab(MainForm.TabUndo);
            Application.DoEvents();
            Grid hg = Find<Grid>(f, x => x.Columns.Count == 5 && x.Columns[0].Text == "Zaman");
            string[] mine = { "arac|Hızlı DNS (Cloudflare 1.1.1.1)", "path|U", "path|M", "paylasim|Belgeler", "sertifika|U|Root|BBBB", "geri-yukleme-alani", "sagtik|{44444444-4444-4444-4444-444444444444}", "uyanma|HID fare" };
            List<OpenChange> open = f.OpenChanges();
            Check(mine.All(id => open.Any(o => o.Id == id)) && Rows<OpenChange>(hg) == open.Count, "Geri al sayfasi her turden degisikligi gosterir (" + string.Join(", ", open.Select(o => o.Id).ToArray()) + ")");
            Select<OpenChange>(hg, x => x.Id == "paylasim|Belgeler");
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("Ağ › Paylaşılan klasörler › Belgeler\nŞu an: Paylaşım kapalı. Geri alınca: Ağda paylaşılıyordu (C:\\Belgeler).")) != null, "secilen degisikligin su anki ve eski hali yazilir");
            // 2.17: hangi yolla yapildiysa "yapildi" saatiyle yazilir
            List<JournalEntry> j = Journal.Items();
            Check(mine.All(id => j.Any(e => e.Kind == "yapildi" && e.Id == id && e.Time > DateTime.Now.AddMinutes(-5))), "her degisiklik islem gunlugune saatiyle yazilir");
            Check(hg.Items.Cast<ListViewItem>().Where(x => x.Tag is OpenChange).All(x => x.Text != "–"), "yururlukteki satirlarda yapilma saati gorunur");
            Print(f, stem + "47.png");

            // ---- Tek tek ----
            Button undo = Find<Button>(f, x => x.Visible && x.Text == "Seçileni geri al");
            Check(undo.Enabled, "tek tek geri al dugmesi acik");
            undo.PerformClick();
            Application.DoEvents();
            Check(fs.Live.ContainsKey("Belgeler") && !Shares.Ours("Belgeler") && !f.OpenChanges().Any(o => o.Id == "paylasim|Belgeler"), "secilen tek degisiklik geri alinir, digerleri yerinde kalir");
            Check(f.OpenChanges().Any(o => o.Id == "path|U") && Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ Geri alındı ve denetlendi: Ağ › Paylaşılan klasörler › Belgeler")) != null, "geri alma denetlenip sonucu yazilir");
            Check(hg.Items.Cast<ListViewItem>().Any(x => x.Tag is JournalEntry && ((JournalEntry)x.Tag).Name == "Ağ › Paylaşılan klasörler › Belgeler" && ((JournalEntry)x.Tag).Done != DateTime.MinValue), "geri alinan, yapilma ve geri alinma saatiyle Geri alinanlar bolumunde kalir");
            Select<OpenChange>(hg, x => x.Id == "arac|Hızlı DNS (Cloudflare 1.1.1.1)");
            Application.DoEvents();
            undo.PerformClick();
            Application.DoEvents();
            Check(n.Saved == "192.168.1.1" && !Net.FastOurs(), "Araclar ayari Geri al sayfasindan aynen geri alinir");

            // 2.17: Araclar'in kendi dugmesiyle yapilip geri alinan da gunluge yazilir
            const string dnsId = "arac|Hızlı DNS (Cloudflare 1.1.1.1)";
            f.SelectTab(MainForm.TabTools);
            fast.Press(f);
            Application.DoEvents();
            Check(Journal.Items().Count(e => e.Kind == "yapildi" && e.Id == dnsId) == 2, "Araclar dugmesiyle yapilan yeniden yazilir");
            fast.Press(f);
            Application.DoEvents();
            Check(Journal.Items().Count(e => e.Undo && e.Id == dnsId) == 2 && !Net.FastOurs(), "Araclar dugmesiyle geri alinan da yazilir");
            Func<bool> flush = Handy.FlushDns;
            Handy.FlushDns = () => true;
            try { Find<Button>(f, x => x.AccessibleName == "İnternet adres önbelleği").Press(f); }
            finally { Handy.FlushDns = flush; }
            f.SelectTab(MainForm.TabUndo);
            Application.DoEvents();
            Check(hg.Items.Cast<ListViewItem>().Any(x => x.Tag is JournalEntry && ((JournalEntry)x.Tag).Info && ((JournalEntry)x.Tag).Name == "Ağ › DNS önbelleği temizlendi"), "geri alinamayan is de kayit olarak yazilir");
            Select<OpenChange>(hg, x => x.Id.StartsWith("sagtik|"));
            Application.DoEvents();
            restarts = 0;
            undo.PerformClick();
            Wait(() => restarts > 0, 5000);
            Application.DoEvents();
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ContextMenus.BlockedKey)) Check((k == null || k.GetValue("{44444444-4444-4444-4444-444444444444}") == null) && restarts == 1, "sag tik satiri geri gelir, Gezgin yeniden baslatilir");

            // ---- Hepsi birden ----
            List<string> left = f.OpenChanges().Select(o => o.Id).ToList();
            if (left.All(id => mine.Contains(id)) && f.LoggedChanges == 0)
            {
                Find<Button>(f, x => x.Visible && x.Text == "Hepsini geri al").PerformClick();
                Wait(() => !f.UseWaitCursor, 5000);
                Application.DoEvents();
                RegistryValueKind kind;
                Check(f.OpenChanges().Count == 0 && PathVar.Get(false, out kind) == @"C:\A;C:\YOK1" && PathVar.Get(true, out kind) == @"C:\B;C:\YOK2" && fc.Store.Any(c => c.Thumb == "BBBB") &&
                    fsh.Info.Max == 50L << 30 && armed.Contains("HID fare") && !Shadow.Ours(), "Hepsini geri al: PATH, sertifika, geri yukleme alani ve uyandirma aynen doner");
                Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ " + left.Count + " değişiklik geri alındı ve denetlendi.")) != null, "kac degisikligin geri alindigi yazilir");
                int back = Journal.Items().Count(e => e.Undo);
                Check(back == 4 + left.Count, "geri alinanlarin hepsi kayitli (" + back + ")");
            }
            else Console.WriteLine("atlandi  Hepsini geri al: bu bilgisayarda gercek degisiklikler de var (" + string.Join(", ", left.Where(id => !mine.Contains(id)).ToArray()) + ", gunluk " + f.LoggedChanges + ")");
            Print(f, stem + "48.png");
        }
        finally
        {
            MainForm.Answer = answer; MainForm.PretendAdmin = false; Handy.RestartShell = shell;
            Kept.File = kept; Tweaks.OriginalsFile = originals; Journal.File = journalFile; ContextMenus.BlockedKey = blocked;
            Net.Access = net; Shares.Access = shares; RootCerts.Access = certs; Shadow.Access = shadow; PathVar.Key = pathKey; PathVar.Missing = missing; Sleep.Powercfg = powercfg;
            Registry.CurrentUser.DeleteSubKeyTree(root, false);
        }
    }
}
