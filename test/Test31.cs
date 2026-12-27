// 2.14: kamera/mikrofon, USB gecmisi, sag tik menusu, bozuk kisayollar, kalan klasorler, uyku ve uyanma, Windows guncellemeleri, DNS hizi.
// Gercek menuye, kisayola, klasore, cihaza dokunulmaz: hepsi sahte kancalarla ve gecici klasorlerle denenir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows.Forms;
using ArkaPlanBekcisi;
using Microsoft.Win32;

static partial class Test
{
    static void Newer(MainForm f, string stem, string temp)
    {
        Func<string, bool> answer = MainForm.Answer;
        Action<string, string> launch = MainForm.Launch;
        Func<bool> shell = Handy.RestartShell;
        Func<IPAddress, string, long> dnsAsk = DnsSpeed.Ask;
        Func<Tuple<IPAddress, List<IPAddress>>> dnsSetup = DnsSpeed.Setup;
        Func<string, string> powercfg = Sleep.Powercfg;
        string kept = Kept.File, blocked = ContextMenus.BlockedKey;
        List<string> launched = new List<string>();
        const string testKey = @"Software\ArkaPlanBekcisiTest\Blocked";
        try
        {
            MainForm.Answer = q => true;
            MainForm.Launch = (file, args) => launched.Add(file + " " + args);
            MainForm.PretendAdmin = true;
            Handy.RestartShell = () => true;
            Kept.File = temp + @"\214\araclar.txt";
            List<string> moved = new List<string>();
            Recycle.Mover = p => { moved.Add(p); if (File.Exists(p)) File.Delete(p); else if (Directory.Exists(p)) Directory.Delete(p, true); return true; };

            // ---- Sag tik menusu ----
            ContextMenus.BlockedKey = testKey;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(testKey)) k.SetValue("{22222222-2222-2222-2222-222222222222}", "kullanici gizlemis");
            MenuHandler h1 = new MenuHandler { Clsid = "{11111111-1111-1111-1111-111111111111}", Name = "Deneme ile paylaş", Where = "dosyalar", Publisher = "Deneme" };
            MenuHandler h2 = new MenuHandler { Clsid = "{22222222-2222-2222-2222-222222222222}", Name = "Eski gizli satır", Where = "klasörler", Blocked = true };
            MenuHandler h3 = new MenuHandler { Clsid = "{33333333-3333-3333-3333-333333333333}", Name = "Yönetici gizlemiş", Blocked = true, Locked = true };
            ContextMenus.Fake = () => new List<MenuHandler> { h1, h2, h3 };
            List<PickItem> offered = null;
            PickForm.Answer = (title, items) => { offered = items; foreach (PickItem i in items) i.Checked = !i.Checked; return true; };
            Button mb = Find<Button>(f, x => x.AccessibleName == "Sağ tık menüsünü sadeleştir");
            f.SelectTab(MainForm.TabTools);
            f.Reveal(mb);
            mb.PerformClick();
            Wait(() => !f.CleanBusy, 10000);
            Application.DoEvents();
            Func<string, object> val = c => { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(testKey)) return k == null ? null : k.GetValue(c); };
            Check(offered != null && offered.Count == 2 && "Deneme ile paylaş".Equals(val(h1.Clsid)) && val(h2.Clsid) == null && ContextMenus.OursCount() == 2, "sag tik satiri gizlenir ve geri acilir; yonetici ayarina dokunulmaz");
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ 1 satır gizlendi, 1 satır geri geldi")) != null, "sag tik sonucu yazilir");
            Print(f, stem + "35.png");
            Check(ContextMenus.RestoreAll() == 2 && val(h1.Clsid) == null && "kullanici gizlemis".Equals(val(h2.Clsid)) && ContextMenus.OursCount() == 0, "sag tik menusu aynen eski haline doner");
            ContextMenus.Set(h1, false); ContextMenus.Set(h1, true);
            Check(ContextMenus.OursCount() == 0 && val(h1.Clsid) == null, "eski haline elle donunce saklanan kayit da silinir");
            ContextMenus.Fake = null;

            // ---- Bozuk kisayollar ----
            string links = temp + @"\kisayol";
            Directory.CreateDirectory(links);
            File.WriteAllText(links + @"\var.txt", "x");
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic s1 = sh.CreateShortcut(links + @"\Silinmis Program.lnk"); s1.TargetPath = links + @"\yok\program.exe"; s1.Save();
            dynamic s2 = sh.CreateShortcut(links + @"\Saglam.lnk"); s2.TargetPath = links + @"\var.txt"; s2.Save();
            Shortcuts.Folders = new List<Tuple<string, bool, bool>> { Tuple.Create(links, false, false) };
            Check(Shortcuts.Find().Select(x => Path.GetFileName(x.Path)).SequenceEqual(new[] { "Silinmis Program.lnk" }) && !Shortcuts.Broken("Z:\\yok\\a.exe") && !Shortcuts.Broken(""), "bozuk kisayol bulunur; saglam ve takili olmayan diskteki sayilmaz");
            PickForm.Answer = (title, items) => true;
            moved.Clear();
            Button lb = Find<Button>(f, x => x.AccessibleName == "Bozuk kısayolları bul");
            lb.PerformClick();
            Wait(() => !f.CleanBusy, 15000);
            Application.DoEvents();
            Check(moved.Count == 1 && moved[0].EndsWith("Silinmis Program.lnk") && File.Exists(links + @"\Saglam.lnk") && Find<Label>(f, x => x.Visible && x.Text.StartsWith("✓ 1 kısayol")) != null, "bozuk kisayol sorulup Geri Donusum Kutusu'na tasinir");
            Shortcuts.Folders = null;

            // ---- Kalan klasorler ----
            string root = temp + @"\kok";
            DateTime old = DateTime.Now.AddDays(-200);
            foreach (string n in new[] { "Eski Oyun", "Kurulu Program", "Yeni Degisen", "Microsoft Bir Sey", "Kucuk Eski" })
            {
                Directory.CreateDirectory(root + "\\" + n + @"\alt");
                File.WriteAllBytes(root + "\\" + n + @"\alt\veri.bin", new byte[n == "Kucuk Eski" ? 1000 : 2 << 20]);
                if (n == "Yeni Degisen") continue;
                File.SetLastWriteTime(root + "\\" + n + @"\alt\veri.bin", old);
                Directory.SetLastWriteTime(root + "\\" + n + @"\alt", old);
                Directory.SetLastWriteTime(root + "\\" + n, old);
            }
            Leftovers.Roots = new List<string> { root };
            Leftovers.Known = () => new List<string> { "Kurulu Program 2.0", "Bir Yayıncı" };
            List<Leftover> left = Leftovers.Find(new string[0]);
            Check(left.Count == 1 && left[0].Path.EndsWith("Eski Oyun") && left[0].Bytes == 2 << 20 && !left[0].Admin, "kalan klasor: kurulu, yakinda degismis, Windows'a ait ve kucuk olanlar onerilmez (" + string.Join(", ", left.Select(x => Path.GetFileName(x.Path)).ToArray()) + ")");
            List<PickItem> leftItems = null;
            PickForm.Answer = (title, items) => { leftItems = items; foreach (PickItem i in items) i.Checked = true; return true; };
            moved.Clear();
            Find<Button>(f, x => x.AccessibleName == "Kalan klasörleri bul").PerformClick();
            Wait(() => !f.CleanBusy, 15000);
            Application.DoEvents();
            Check(leftItems != null && leftItems.Count == 1 && moved.Count == 1 && !Directory.Exists(root + @"\Eski Oyun") && Directory.Exists(root + @"\Kurulu Program"), "kalan klasor kullanici secince tasinir; secim varsayilan olarak bos gelir");
            Leftovers.Roots = null; Leftovers.Known = null;

            // ---- DNS hizi ----
            IPAddress modem = IPAddress.Parse("192.168.1.1");
            DnsSpeed.Setup = () => Tuple.Create(modem, new List<IPAddress> { modem });
            DnsSpeed.Ask = (a, n) => a.Equals(modem) ? 40 : a.ToString() == "1.1.1.1" ? 8 : a.ToString() == "9.9.9.9" ? -1 : 20;
            List<DnsResult> dr = DnsSpeed.Measure();
            string dt = DnsSpeed.Text(dr);
            Check(dr.Count == 4 && dt.StartsWith("Cloudflare senin için daha hızlı (Modem 40 ms)") && dt.Contains("Quad9 yanıt yok"), "DNS hizlari karsilastirilir: " + dt.Replace("\n", " / "));
            Button db = Find<Button>(f, x => x.AccessibleName == "DNS hızlarını ölç");
            f.Reveal(db);
            db.PerformClick();
            Wait(() => !f.DnsBusy, 10000);
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("Cloudflare senin için daha hızlı")) != null && db.Parent.Controls.Count == 2, "DNS olcumu Hizli DNS kartinda gorunur");
            DnsSpeed.Ask = (a, n) => a.Equals(modem) ? 9 : 12;
            Check(DnsSpeed.Text(DnsSpeed.Measure()).StartsWith("✓ Şu an kullandığın (Modem) zaten iyi"), "su anki DNS iyiyse degistirme denir");
            Print(f, stem + "36.png");

            // ---- Kamera ve mikrofon ----
            DeviceUses.Fake = () => new List<DeviceUse>
            {
                new DeviceUse { App = "Gizli Kayıtçı", What = "Mikrofon", Setting = "privacy-microphone", Key = "a", Publisher = "İmzasız", Start = DateTime.Now.AddMinutes(-5) },
                new DeviceUse { App = "Kamera", What = "Kamera", Setting = "privacy-webcam", Key = "b", Packaged = true, Publisher = "Microsoft", Start = DateTime.Now.AddDays(-2), Stop = DateTime.Now.AddDays(-2).AddMinutes(12) },
                new DeviceUse { App = "Discord", What = "Mikrofon", Setting = "privacy-microphone", Key = "c", Publisher = "Discord", Start = DateTime.Now.AddDays(-60), Stop = DateTime.Now.AddDays(-60).AddHours(2) },
            };
            Check(DeviceUses.Merge(new List<DeviceUse> { new DeviceUse { App = "D", What = "M", Start = DateTime.Now.AddDays(-3) }, new DeviceUse { App = "D", What = "M", Start = DateTime.Now } }).Count == 1, "ayni programin surum kayitlari birlesir");
            f.SelectTab(MainForm.TabCamera);
            Wait(() => f.CameraLoaded, 10000);
            Application.DoEvents();
            Grid cg = Find<Grid>(f, x => x.Columns.Count == 5 && x.Columns[1].Text == "Ne");
            Check(Rows<DeviceUse>(cg) == 3 && ((DeviceUse)cg.Items.Cast<ListViewItem>().First(x => x.Tag is DeviceUse).Tag).Active, "kamera ve mikrofon kullananlar listelenir, su an kullanan en ustte");
            Select<DeviceUse>(cg, x => x.App == "Gizli Kayıtçı");
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("İmzasız bir program")) != null, "imzasiz program uyarilir");
            launched.Clear();
            Find<Button>(f, x => x.Visible && x.Text == "Windows izin ayarları").PerformClick();
            Check(launched.Count == 1 && launched[0].StartsWith("ms-settings:privacy-microphone"), "Windows'un izin ayari acilir: " + string.Join(";", launched.ToArray()));
            Print(f, stem + "37.png");
            DeviceUses.Fake = null;

            // ---- USB gecmisi ----
            UsbHistory.Fake = () => new List<UsbDevice>
            {
                new UsbDevice { Name = "Kingston DataTraveler", Kind = "USB bellek / disk", Id = "1", Serial = "E0D5", First = DateTime.Now.AddDays(-100), Last = DateTime.Now.AddDays(-3) },
                new UsbDevice { Name = "WD Elements", Kind = "USB bellek / disk", Id = "2", Serial = "5758", First = DateTime.Now.AddDays(-300), Last = DateTime.Now.AddDays(-200) },
                new UsbDevice { Name = "Telefon", Kind = "Telefon / kamera", Id = "3", Serial = "–", First = DateTime.Now.AddDays(-1), Last = DateTime.Now, Present = true },
            };
            f.SelectTab(MainForm.TabUsb);
            Wait(() => f.UsbLoaded, 10000);
            Application.DoEvents();
            Grid ug = Find<Grid>(f, x => x.Columns.Count == 5 && x.Columns[0].Text == "Cihaz");
            Check(Rows<UsbDevice>(ug) == 3 && ((UsbDevice)ug.Items.Cast<ListViewItem>().First(x => x.Tag is UsbDevice).Tag).Present, "USB gecmisi listelenir, takili olan en ustte");
            Select<UsbDevice>(ug, x => x.Name == "WD Elements");
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.StartsWith("WD Elements (usb bellek / disk): ilk kez")) != null, "USB cihazinin tarihleri yazilir");
            UsbHistory.Fake = null;
            List<UsbDevice> machine = UsbHistory.Read();
            Check(machine.All(u => u.Id != "" && u.Name != ""), "bu bilgisayarin USB kayitlari okunur (" + machine.Count + ")");

            // ---- Uyku ve uyanma ----
            HashSet<string> armed = new HashSet<string> { "HID uyumlu fare", "Realtek Ethernet" };
            List<string> pc = new List<string>();
            Sleep.Powercfg = a =>
            {
                pc.Add(a);
                if (a.StartsWith("/devicequery")) return string.Join("\r\n", armed.ToArray()) + "\r\n";
                string dev = a.Contains("\"") ? a.Split('"')[1] : "";
                if (a.StartsWith("/devicedisablewake")) { armed.Remove(dev); return ""; }
                if (a.StartsWith("/deviceenablewake")) { armed.Add(dev); return ""; }
                return "";
            };
            Sleep.FakeTasks = () => new List<SleepRow> { new SleepRow { Rank = 1, Name = @"\Oyun\Guncelle", Detail = "Program görevi", Time = DateTime.Now.AddHours(5) } };
            const string xml = "<Event><EventData><Data Name='SleepTime'>2026-12-20T22:00:00.0000000Z</Data><Data Name='WakeTime'>2026-12-21T06:30:00.0000000Z</Data><Data Name='WakeSourceType'>5</Data><Data Name='WakeSourceText'>Device -HID uyumlu fare</Data></EventData></Event>";
            Sleep.FakeEvents = () => new List<SleepRow> { Sleep.Wake(xml, DateTime.Now) };
            SleepRow w = Sleep.Wake(xml, DateTime.Now);
            Check(w.Name == "Uyandıran: Cihaz: HID uyumlu fare" && w.Detail.EndsWith("8 sa 30 dk uyudu"), "uyanma olayi okunur: " + w.Name + " / " + w.Detail);
            List<SleepRow> bl = Sleep.Blockers("DISPLAY:\r\n[PROCESS] \\Device\\HarddiskVolume3\\Program Files\\Google\\Chrome\\Application\\chrome.exe\r\nVideo Wake Lock\r\n\r\nSYSTEM:\r\n[DRIVER] Realtek High Definition Audio\r\nSes çalınıyor\r\n\r\nAWAYMODE:\r\nYok.\r\n");
            Check(bl.Count == 2 && bl[0].Name == "chrome.exe" && bl[0].Detail == "Ekranın kapanmasını engelliyor: Video Wake Lock" && bl[1].Detail.StartsWith("Uykuyu engelliyor"), "uykuyu engelleyenler okunur");
            Check(Sleep.Lines("YOK\r\n").Count == 0 && Sleep.Lines("NONE\r\n").Count == 0, "cihaz yoksa bos liste");
            f.SelectTab(MainForm.TabSleep);
            Wait(() => f.SleepLoaded, 10000);
            Application.DoEvents();
            Grid sg = Find<Grid>(f, x => x.Columns.Count == 3 && x.Columns[1].Text == "Ayrıntı");
            Check(Rows<SleepRow>(sg) == 4, "uyku sayfasi gorev, cihaz ve uyanmalari gosterir (" + Rows<SleepRow>(sg) + ")");
            Select<SleepRow>(sg, x => x.Name == "HID uyumlu fare");
            Application.DoEvents();
            Button wake = Find<Button>(f, x => x.AccessibleName == "Cihazın uyandırması");
            wake.PerformClick();
            Wait(() => f.SleepLoaded, 10000);
            Application.DoEvents();
            Check(pc.Contains("/devicedisablewake \"HID uyumlu fare\"") && !armed.Contains("HID uyumlu fare") && Kept.Get("uyanma|HID uyumlu fare") != null, "cihazin uyandirmasi kapatilir, asil hali saklanir");
            Select<SleepRow>(sg, x => x.Name == "HID uyumlu fare" && x.Off);
            Application.DoEvents();
            Check(wake.Text == "Uyandırabilsin", "kapatilan cihaz listede kalir, geri acilabilir");
            wake.PerformClick();
            Wait(() => f.SleepLoaded, 10000);
            Application.DoEvents();
            Check(armed.Contains("HID uyumlu fare") && Kept.Get("uyanma|HID uyumlu fare") == null, "cihazin uyandirmasi geri acilir");
            Print(f, stem + "38.png");
            Sleep.Powercfg = powercfg; Sleep.FakeEvents = null; Sleep.FakeTasks = null;

            // ---- Windows guncellemeleri ----
            Func<string, DateTime, int, WinUpdate> wu = (t, d, r) => { WinUpdate u = new WinUpdate { Title = t, Date = d, Result = r, HResult = r == 4 ? unchecked((int)0x80070643) : 0 }; WinUpdates.Fill(u); return u; };
            WinUpdates.Fake = () => new List<WinUpdate>
            {
                wu("2026-12 Güncelleştirmesi (KB5143899) (26300.10253)", DateTime.Now.AddDays(-1), 2),
                wu("Microsoft Defender Antivirus - KB2267602 (Sürüm 1.467.132.0) - Güncel Kanal (Geniş) için Güvenlik Zekası Güncelleştirmesi", DateTime.Now, 2),
                wu("9NRZT3Q9R3DL-Microsoft.WindowsAppRuntime.2", DateTime.Now, 2),
                wu("2026-11 .NET Güncelleştirmesi (KB5140001)", DateTime.Now.AddDays(-20), 4),
                wu("2025-01 Güncelleştirmesi (KB5050001)", DateTime.Now.AddDays(-400), 2),
            };
            f.SelectTab(MainForm.TabWinUpdates);
            Wait(() => f.WinUpdatesLoaded, 10000);
            Application.DoEvents();
            Grid wg = Find<Grid>(f, x => x.Columns.Count == 4 && x.Columns[3].Text == "KB");
            int few = Rows<WinUpdate>(wg);
            Find<CheckBox>(f, x => x.AccessibleName == "Sık gelen güncellemeleri de göster").Checked = true;
            Application.DoEvents();
            Check(few == 3 && Rows<WinUpdate>(wg) == 5 && ((WinUpdate)wg.Items.Cast<ListViewItem>().First(x => x.Tag is WinUpdate).Tag).Failed, "Windows guncellemeleri: basarisiz en ustte, Defender/Magaza gizlenebilir (" + few + "/" + Rows<WinUpdate>(wg) + ")");
            Find<CheckBox>(f, x => x.AccessibleName == "Sık gelen güncellemeleri de göster").Checked = false;
            Select<WinUpdate>(wg, x => x.Kb == "KB5140001");
            Application.DoEvents();
            Check(Find<Label>(f, x => x.Visible && x.Text.Contains("Hata kodu 0x80070643")) != null, "basarisiz guncellemenin hata kodu yazilir");
            Print(f, stem + "39.png");
            WinUpdates.Fake = null;

            // ---- Menu ----
            Check(Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Programlar").Controls.Count == 4 && Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Güvenlik").Controls.Count == 7 && Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Diskler").Controls.Count == 3, "yeni sayfalar ilgili satirlarda");
        }
        finally
        {
            MainForm.Answer = answer; MainForm.Launch = launch; MainForm.PretendAdmin = false; Handy.RestartShell = shell; Kept.File = kept;
            ContextMenus.BlockedKey = blocked; ContextMenus.Fake = null; PickForm.Answer = null; Recycle.Mover = null; Shortcuts.Folders = null; Leftovers.Roots = null; Leftovers.Known = null;
            DnsSpeed.Ask = dnsAsk; DnsSpeed.Setup = dnsSetup; DeviceUses.Fake = null; UsbHistory.Fake = null; Sleep.Powercfg = powercfg; Sleep.FakeEvents = null; Sleep.FakeTasks = null; WinUpdates.Fake = null;
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\ArkaPlanBekcisiTest", false);
        }
    }
}
