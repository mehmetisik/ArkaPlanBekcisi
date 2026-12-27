// 2.25: Telefon ekrani. Gercek telefona ve adb'ye dokunulmaz; scrcpy yerine hemen kapanan bir cmd acilir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static void PhoneTool(MainForm f, string stem)
    {
        List<Phone> read = PhoneScreen.Parse("List of devices attached\r\nABC123    device product:x model:SM_A710F device:y transport_id:1\r\nDEF  unauthorized transport_id:2\r\nemulator-5554 device\r\n192.168.1.9:5555 device model:Z\r\n\r\n");
        Check(read.Count == 2 && read[0].Ready && read[0].Model == "SM A710F" && !read[1].Ready, "yalnizca kabloyla takili telefonlar, izin durumu okunur");
        string a = PhoneScreen.Arguments(read[0], false, false), b = PhoneScreen.Arguments(read[0], true, true);
        Check(a.Contains("--serial=\"ABC123\"") && !a.Contains("kill-adb") && !a.Contains("turn-screen-off") && b.Contains("--kill-adb-on-close") && b.Contains("--turn-screen-off"), "baskasinin adb'si kapatilmaz, karartma yalnizca istenince");

        Func<string, bool> answer = MainForm.Answer;
        int wait = MainForm.PhoneWait;
        string opened = null, told = null, kept = Kept.File;
        Func<string, bool> reach = PhoneScreen.Reach;
        try
        {
            Kept.File = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ArkaPlanBekcisiTest-telefon-" + Guid.NewGuid().ToString("N") + ".txt");
            MainForm.PhoneWait = 1;
            MainForm.Answer = q => true; MainForm.Told = q => told = q;
            PhoneScreen.Fake = () => new List<Phone>();
            PhoneScreen.FakeOpen = x => { opened = x; return Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul") { UseShellExecute = false, CreateNoWindow = true }); };
            f.SelectTab(MainForm.TabPhone);
            Button open = Find<Button>(f, x => x.AccessibleName == "Telefon ekranını aç");
            open.Press(f);
            Wait(() => open.Enabled, 8000);
            Check(opened == null && told != null && told.StartsWith("Telefon bulunamadı") && Find<Label>(f, x => x.Visible && x.Text == "Telefon bulunamadı.") != null, "telefon yoksa soylenir, pencere acilmaz");
            PhoneScreen.Fake = () => new List<Phone> { read[1] };
            open.PerformClick();
            Wait(() => open.Enabled, 8000);
            Check(opened == null && told.Contains("izin vermedi") && Find<Label>(f, x => x.Visible && x.Text == "Telefon izin vermedi.") != null, "izin verilmediyse soylenir");
            PhoneScreen.Fake = () => new List<Phone> { read[0] };
            open.PerformClick();
            Wait(() => opened != null, 8000);
            Application.DoEvents();
            Check(opened != null && JobOn(f, "Telefon ekranı açık") != null && !open.Enabled && Find<Label>(f, x => x.Visible && x.Text == "✓ Açık: SM A710F") != null, "telefon ekrani acilir, ikinci kez acilamaz");
            Print(f, stem + "54.png");
            Wait(() => open.Enabled, 10000);
            Check(open.Enabled && Find<Label>(f, x => x.Visible && x.Text == "Kapatıldı") != null, "pencere kapaninca yeniden acilabilir");

            // ---- Kablosuz: sahte telefon ----
            bool port = false, linked = false, cable = true;
            string serial = "ABC123";
            PhoneScreen.Reach = x => port && x == "192.168.1.50";
            PhoneScreen.FakeAdb = x =>
            {
                if (x.Contains("tcpip 5555")) port = true;
                if (x.EndsWith(" usb")) { port = false; linked = false; }
                if (x.StartsWith("connect")) linked = port;
                if (x.StartsWith("disconnect")) linked = false;
                if (x.Contains("addr show")) return "3: wlan0\n    inet 192.168.1.50/24 brd";
                if (x.Contains("tcp.port")) return port ? "5555" : "";
                if (x.Contains("ro.serialno")) return serial;
                if (x.StartsWith("devices")) return "List of devices attached\n" + (cable ? "ABC123 device model:SM_A710F\n" : "") + (linked ? "192.168.1.50:5555 device model:SM_A710F\n" : "");
                return "";
            };
            PhoneScreen.Fake = () => PhoneScreen.Parse(PhoneScreen.FakeAdb("devices -l"));
            Check(PhoneScreen.AddressIn("inet 8.8.8.8/24") == null && PhoneScreen.AddressIn("") == null, "yerel olmayan adres kabul edilmez");
            Button wifi = Find<Button>(f, x => x.AccessibleName == "Telefonun kablosuz bağlantısı");
            wifi.PerformClick();
            Wait(() => wifi.Enabled, 15000);
            Check(port && !linked && wifi.Text == "Kablosuzu kapat" && Kept.Get(PhoneScreen.KeptId + "|ABC123") == "192.168.1.50|ABC123|SM A710F", "kablosuza gecer, adres kaydedilir");
            cable = false; opened = null;
            open.PerformClick();
            Wait(() => opened != null, 10000);
            Check(opened != null && opened.Contains("--serial=\"192.168.1.50:5555\"") && opened.Contains("--max-size=1024"), "kablo yoksa kendiliginden kablosuz acilir");
            Wait(() => open.Enabled, 10000);
            serial = "BASKA"; opened = null; told = null;
            open.PerformClick();
            Wait(() => open.Enabled, 10000);
            Check(opened == null && told != null && told.Contains("başka bir telefon"), "adreste baska telefon varsa acilmaz");
            serial = "ABC123"; cable = true; port = false; opened = null;
            open.PerformClick();
            Wait(() => opened != null, 15000);
            Check(port && opened != null && opened.Contains("--serial=\"ABC123\""), "telefon yeniden baslamissa kabloyla acilirken kablosuz yenilenir");
            Wait(() => open.Enabled, 10000);
            wifi.PerformClick();
            Wait(() => wifi.Enabled, 15000);
            Check(!port && PhoneScreen.SavedAll().Count == 0 && wifi.Text == "Kablosuza geç", "kablosuz kapatilir");

            // ---- Birden cok telefon (2.32) ----
            ComboBox which = Find<ComboBox>(f, x => x.AccessibleName == "Kullanılacak telefon");
            Button alive = Find<Button>(f, x => x.AccessibleName == "Telefonun ekranını canlandır"), read2 = Find<Button>(f, x => x.Text == "Telefonu oku");
            Func<string, string> one = PhoneScreen.FakeAdb;
            Func<List<Phone>> usbNow = PhoneScreen.Fake;
            Func<string, bool> askedYes = MainForm.Answer;
            try
            {
                Kept.Keep(PhoneScreen.KeptId, "192.168.1.50|ABC123|SM A710F");          // 2.31'den kalan kayit
                Kept.Keep(PhoneScreen.KeptId + "|POCO9", "192.168.1.60|POCO9|POCO X7 Pro");
                PhoneScreen.Reach = x => true;
                HashSet<string> links = new HashSet<string>();
                bool fresh = false;
                PhoneScreen.FakeAdb = x =>
                {
                    if (x.StartsWith("connect ")) links.Add(x.Substring(8));
                    if (x.StartsWith("disconnect ")) links.Remove(x.Substring(11));
                    if (x.Contains("ro.serialno")) return x.Contains(".50:") ? "ABC123" : "POCO9";
                    if (x.StartsWith("devices")) return "List of devices attached\n" + (fresh ? "YENI1 device model:Yeni_Telefon\n" : "") + string.Join("", links.Select(l => l + " device model:x\n").ToArray());
                    return "";
                };
                f.OpenChanges();
                open.PerformClick();
                Wait(() => open.Enabled, 10000);
                Wait(() => which.Enabled, 3000);
                Check(which.Items.Count == 3 && which.Items[1].ToString().StartsWith("SM A710F") && which.Items[2].ToString().StartsWith("POCO X7 Pro"), "eski ve yeni kayitli telefonlar listelenir");
                which.SelectedIndex = 1;
                Check(alive.Enabled, "canlandirma ekrani sorunlu modelde acik");
                which.SelectedIndex = 2;
                Check(!alive.Enabled && wifi.Text == "Kablosuzu kapat", "canlandirma baska telefonda kapali");
                opened = null;
                open.PerformClick();
                Wait(() => opened != null, 10000);
                Application.DoEvents();
                Check(opened != null && opened.Contains("192.168.1.60:5555") && !alive.Enabled && !which.Enabled, "secilen telefon acilir");
                Wait(() => open.Enabled, 10000);
                fresh = true; opened = null;
                string question = "";
                MainForm.Answer = q => { question = q; return false; };
                open.PerformClick();
                Wait(() => opened != null, 10000);
                Check(question.Contains("Yeni Telefon") && opened != null && opened.Contains("192.168.1.60:5555"), "kabloda yeni telefon varsa sorulur; Hayir secileni kullanir");
                Wait(() => open.Enabled, 10000);
                question = ""; opened = null;
                open.PerformClick();
                Wait(() => opened != null, 10000);
                Check(question == "", "ayni telefon icin yeniden sorulmaz");
                Wait(() => open.Enabled, 10000);
                which.SelectedIndex = 0;
                opened = null;
                open.PerformClick();
                Wait(() => opened != null, 10000);
                Check(opened != null && opened.Contains("YENI1") && !alive.Enabled && Kept.Get("telefon-secili") == "kablo", "kablodaki telefon secilince yalnizca o kullanilir");
                Wait(() => open.Enabled, 10000);
                f.Changed();
                Check(f.OpenChanges().Count(x => x.Id.StartsWith(PhoneScreen.KeptId)) == 2, "her kablosuz telefon ayri geri alinir");
                PhoneScreen.Forget("POCO9");
                Check(PhoneScreen.Saved("ABC123") != null && PhoneScreen.Saved("POCO9") == null, "bir telefonun kaydi silinince oteki kalir");
                PhoneScreen.Forget("ABC123");
            }
            finally { PhoneScreen.FakeAdb = one; PhoneScreen.Fake = usbNow; PhoneScreen.Reach = x => port && x == "192.168.1.50"; MainForm.Answer = askedYes; }
            open.PerformClick();
            Wait(() => open.Enabled && alive.Enabled, 15000);

            // ---- Ekrani canlandir (2.27) ----
            string[] names = { "stay_on_while_plugged_in", "screen_off_timeout", "screen_brightness", "screen_brightness_mode" };
            string[] vals = { "0", "30000", "127", "null" };
            string health = "2", key = PhoneScreen.ScreenId + "ABC123";
            int cycles = 0, heats = 0, peak = 0;
            bool dark = false;
            Func<string, string> link = PhoneScreen.FakeAdb;
            PhoneScreen.FakeAdb = x =>
            {
                if (!x.Contains(" shell ") || x.Contains("getprop") || x.Contains("addr show")) return link(x);
                if (x.Contains("setsid")) { heats++; return ""; }
                string text = "";
                foreach (string part in x.Substring(x.IndexOf('"')).Trim('"').Split(';'))
                {
                    string[] w = part.Trim().Split(' ');
                    int n = w.Length > 3 ? Array.IndexOf(names, w[3]) : -1;
                    if (w[0] == "settings" && n < 0) throw new InvalidOperationException("bilinmeyen ayar: " + part);
                    if (w[0] == "settings" && w[1] == "get") text += vals[n] + "\r\n";
                    if (w[0] == "settings" && w[1] == "put") vals[n] = w[4];
                    if (w[0] == "settings" && w[1] == "delete") vals[n] = "null";
                    if (part.Contains("keyevent 223")) { dark = true; cycles++; peak = Math.Max(peak, int.Parse(vals[2])); }
                    if (part.Contains("keyevent 224")) dark = false;
                    if (part.Contains("dumpsys battery")) text += "  health: " + health + "\r\n  temperature: 294\r\n";
                }
                return text;
            };
            int gap = PhoneScreen.ReviveGap, seconds = PhoneScreen.ReviveSeconds;
            try
            {
                PhoneScreen.ReviveGap = 1; PhoneScreen.ReviveSeconds = 60;
                Button revive = Find<Button>(f, x => x.AccessibleName == "Telefonun ekranını canlandır");
                health = "3";
                revive.PerformClick();
                Wait(() => open.Enabled, 10000);
                Check(cycles == 0 && heats == 0 && Kept.Get(key) == null && Find<Label>(f, x => x.Visible && x.Text.Contains("pilinde sorun")) != null, "pili sorunlu telefon isitilmaz");
                health = "2";
                revive.PerformClick();
                Wait(() => cycles >= 2, 10000);
                Application.DoEvents();
                Check(JobOn(f, "Telefon ekranı canlandırılıyor") != null && heats == 1 && peak == 255 && revive.Text == "Geldi, durdur" && revive.Enabled && !open.Enabled && Find<Label>(f, x => x.Visible && x.Text.StartsWith("Deneme ") && x.Text.Contains((29.4).ToString("0.0"))) != null, "telefon isitilir, ekran tam parlaklikta kapatilip acilir");
                Print(f, stem + "55.png");
                Check(!Find<Button>(f, x => x.Text == "Telefonu oku").Enabled, "canlandirma surerken baska telefon isi baslatilamaz");
                revive.PerformClick();
                Wait(() => open.Enabled, 10000);
                Check(!dark && string.Join("|", vals) == "7|600000|180|0" && Kept.Get(key) == "0|30000|127|null|SM A710F" && revive.Text == "Ekranı canlandır", "durdurunca ekran acik kalir, asil ayarlar saklanir (" + string.Join("|", vals) + ")");
                vals[0] = "0"; vals[2] = "90"; opened = null;
                string atOpen = null;
                Func<string, Process> start = PhoneScreen.FakeOpen;
                PhoneScreen.FakeOpen = x => { atOpen = vals[0]; return start(x); };
                open.PerformClick();
                Wait(() => opened != null, 10000);
                Check(atOpen == "7" && vals[2] == "90", "telefon penceresinden once 'hep acik kal' yenilenir, parlakliga dokunulmaz");
                PhoneScreen.ReviveSeconds = 2; cycles = 0;
                revive.PerformClick();
                Wait(() => cycles > 0, 10000);
                Wait(() => open.Enabled && revive.Text == "Ekranı canlandır", 15000);
                Check(cycles > 0 && open.Enabled && !dark && vals[2] == "90", "pencere acikken de calisir, sure dolunca durur, secilen parlaklik korunur");
                PhoneScreen.ReviveSeconds = 60; cycles = 0;
                revive.PerformClick();
                Wait(() => cycles > 0, 10000);
                cable = false;                                  // kablo cikti
                Wait(() => open.Enabled, 40000);
                Check(open.Enabled && Find<Label>(f, x => x.Visible && x.Text.StartsWith("Telefonla bağlantı koptu")) != null, "baglanti kopunca denemeyi birakir");
                f.Changed();
                OpenChange back = f.OpenChanges().FirstOrDefault(x => x.Id == key);
                string refused = null;
                if (back != null) try { back.Undo(); } catch (InvalidOperationException e) { refused = e.Message; }
                Check(refused != null && refused.Contains("kabloda") && back.Still(), "telefona ulasilamazsa geri alma kaydi silinmez");
                cable = true;
                if (back != null) back.Undo();
                Check(back != null && !back.Still() && string.Join("|", vals) == "0|30000|127|null", "Geri al telefonun ekran ayarlarini aynen dondurur");
                f.Changed();
            }
            finally { PhoneScreen.ReviveGap = gap; PhoneScreen.ReviveSeconds = seconds; }
        }
        finally
        {
            MainForm.Answer = answer; MainForm.Told = null;
            MainForm.PhoneWait = wait;
            PhoneScreen.Fake = null;
            PhoneScreen.FakeOpen = null;
            PhoneScreen.FakeAdb = null;
            PhoneScreen.Reach = reach;
            if (Kept.File != kept) { System.IO.File.Delete(Kept.File); Kept.File = kept; }
        }
    }
}
