// 2.22: Guvenlik denetimi. Hicbir ayar degismez; sahte sonuclarla, gecici klasorle ve bir kez bu bilgisayarda (yalnizca okuyarak) denenir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static void Auditing(MainForm f, string stem, string temp)
    {
        Action<string, string> launch = MainForm.Launch;
        List<string> launched = new List<string>();
        try
        {
            MainForm.Launch = (file, args) => launched.Add(file + " " + args);

            // ---- Dosya adlari ----
            Check(new[] { "şifrelerim.txt", "ŞİFRE.docx", "Chrome Parolaları.csv", "wifi-sifreleri.txt", "Passwords.xlsx", "steam backup codes.txt", "hesap şifresi.txt", "Kurtarma kodları.pdf" }.All(Audit.LooksLikePasswords), "sifre dosyasi adindan taninir");
            Check(!new[] { "şifresiz.txt", "şifreleme ödevi.docx", "password.exe", "passwordless.md", "tatil.txt", "sifre.cs" }.Any(Audit.LooksLikePasswords), "ilgisiz ad sifre dosyasi sayilmaz");
            string d = temp + @"\denetim";
            Directory.CreateDirectory(d + @"\alt\node_modules");
            File.WriteAllText(d + @"\alt\sifreler.txt", "x");
            File.WriteAllText(d + @"\parola.txt", "");
            File.WriteAllText(d + @"\alt\node_modules\password.md", "x");
            bool complete;
            List<string> found = Audit.Find(new[] { d, d + @"\alt" }, out complete);
            Check(found.Count == 1 && found[0] == d + @"\alt\sifreler.txt" && complete, "alt klasore bakilir, bos dosya ve kod klasoru atlanir, ayni dosya iki kez cikmaz");
            List<AuditRow> files = new List<AuditRow>();
            Audit.PasswordFiles(files, new[] { d });
            Check(files.Count == 1 && files[0].Risk == Risk.Fix && files[0].File == found[0], "bulunan dosya duzeltilecekler arasinda");

            // ---- Tarayici ayari ----
            Check(Audit.SavesPasswords("{}") && !Audit.SavesPasswords("{\"credentials_enable_service\":false}"), "tarayicinin sifre kaydetme ayari okunur");
            Check(Audit.SafeBrowsingOff("{\"safebrowsing\":{\"x\":1,\"enabled\":false}}") && !Audit.SafeBrowsingOff("{\"safebrowsing\":{\"enabled\":true},\"b\":{\"enabled\":false}}"), "zararli site korumasi ayari okunur");
            Check(Audit.Steals("Trojan:Win32/X") && Audit.Steals("PWS:Win32/X") && !Audit.Steals("PUA:Win32/X"), "istenmeyen program sifre calan sayilmaz");

            // ---- Sayfa ----
            Audit.Fake = () => new List<AuditRow>
            {
                new AuditRow { Id = "a", Name = "Güvenlik duvarı", Risk = Risk.Good, Result = "Açık", Text = "iyi", Open = "windowsdefender://network/" },
                new AuditRow { Id = "2fa|Deneme", Name = "Deneme: iki adımlı doğrulama", Risk = Risk.Hand, Result = "Sen kontrol et", Text = "elle", Open = "https://ornek.invalid/" },
                new AuditRow { Id = "b", Name = "Uzak Masaüstü", Risk = Risk.Look, Result = "Açık", Text = "bak", Tab = MainForm.TabRemote },
                new AuditRow { Id = "c", Name = "Şifre dosyası olabilir: sifreler.txt", Risk = Risk.Fix, Result = "Adı şifre içeriyor", Text = "tasi", File = found[0] },
            };
            f.SelectTab(MainForm.TabAudit);
            Wait(() => f.AuditLoaded, 20000);
            Application.DoEvents();
            Grid g = Find<Grid>(f, x => x.Columns.Count == 3 && x.Columns[0].Text == "Denetim");
            Check(Rows<AuditRow>(g) == 4 && ((AuditRow)g.Items.Cast<ListViewItem>().First(x => x.Tag is AuditRow).Tag).Id == "c", "denetim: duzeltilecekler en ustte");
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("1 şeyi düzeltmen gerekiyor, 1 şeye göz at, 1 hesabı kendin kontrol et")) != null, "ozet yazilir");
            Print(f, stem + "60.png");
            Button mark = Find<Button>(f, x => x.Visible && x.Text == "Yaptım"), go = Find<Button>(f, x => x.Visible && x.Text == "Çözüme git");
            Check(!mark.Enabled && !go.Enabled, "secim yokken dugmeler kapali");
            Select<AuditRow>(g, x => x.Id == "c");
            Application.DoEvents();
            Check(go.Text == "Klasörde göster" && go.Enabled && !mark.Enabled, "sifre dosyasinda yalnizca klasor acilir");
            go.PerformClick();
            Check(launched.Count == 1 && launched[0].Contains("/select,") && File.Exists(found[0]), "dosya silinmez, klasorde gosterilir");
            Select<AuditRow>(g, x => x.Risk == Risk.Hand);
            Application.DoEvents();
            Check(mark.Enabled, "elle kontrol isaretlenebilir");
            mark.PerformClick();
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text == "elle") != null && mark.Text == "Yapmadım" && g.Items.Cast<ListViewItem>().Any(x => x.Tag is AuditRow && ((AuditRow)x.Tag).Done), "Yaptim isareti tutulur");
            mark.PerformClick();
            Application.DoEvents();
            Check(mark.Text == "Yaptım", "Yaptim isareti geri alinir");
            Select<AuditRow>(g, x => x.Id == "b");
            Application.DoEvents();
            go.PerformClick();
            Application.DoEvents();
            Check(Find<Grid>(f, x => x.Visible && x.Columns[0].Text == "Yol") != null, "ilgili sayfaya gidilir");

            // ---- Bu bilgisayar ----
            Audit.Fake = null;
            System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
            List<AuditRow> real = Audit.Read(new List<Visit>(), false);
            Check(real.Count > 12 && real.All(r => r.Name != "" && r.Result != "" && r.Text != "") && real.Select(r => r.Id).Distinct().Count() == real.Count, "bu bilgisayar denetlenir (" + w.ElapsedMilliseconds + " ms)");
            Check(!real.Any(r => r.Id.StartsWith("okunamadi|")), "butun denetimler okunur" + string.Concat(real.Where(r => r.Id.StartsWith("okunamadi|")).Select(r => " [" + r.Name + ": " + r.Text + "]").ToArray()));
            // Dosya adlari test ciktisina yazilmaz
            foreach (AuditRow r in real) Console.WriteLine("        " + r.Risk + " | " + (r.File != null ? "(şifre dosyası olabilir)" : r.Name) + " | " + r.Result);
        }
        finally { Audit.Fake = null; MainForm.Launch = launch; }
    }
}
