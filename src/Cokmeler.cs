// "Bilgisayarım" > "Uygulama çökmeleri" (2.11): Application Error 1000 ve Application Hang 1002 olaylari, program basina toplanir. Yalnizca okur.
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class AppEvent
    {
        public DateTime Time;
        public bool Hang;
        public string App = "", Version = "", Module = "", Code = "", Path = "";
    }

    public class AppCrash
    {
        public string App = "", Path = "", Version = "";
        public int Crashes, Hangs;
        public DateTime Last;
        public readonly Dictionary<string, int> Modules = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> Codes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public int Count { get { return Crashes + Hangs; } }
        public string Module { get { return Modules.Count == 0 ? "" : Modules.OrderByDescending(x => x.Value).First().Key; } }
        public string Code { get { return Codes.Count == 0 ? "" : Codes.OrderByDescending(x => x.Value).First().Key; } }
        public bool Recent { get { return (DateTime.Now - Last).TotalDays <= 7; } }
    }

    public static class AppCrashes
    {
        /// Testler sahte olay verir
        public static Func<List<AppEvent>> Fake;

        public static List<AppEvent> Read()
        {
            if (Fake != null) return Fake();
            List<AppEvent> all = new List<AppEvent>();
            const string q = "*[System[Provider[@Name='Application Error' or @Name='Application Hang'] and (EventID=1000 or EventID=1002) and TimeCreated[timediff(@SystemTime) <= 7776000000]]]"; // 90 gun
            try
            {
                using (EventLogReader r = new EventLogReader(new EventLogQuery("Application", PathType.LogName, q) { ReverseDirection = true }))
                    for (int n = 0; n < 1000; n++)
                        using (EventRecord e = r.ReadEvent())
                        {
                            if (e == null) break;
                            IList<EventProperty> p = e.Properties;
                            Func<int, string> at = i => i < p.Count && p[i].Value != null ? Convert.ToString(p[i].Value).Trim() : "";
                            AppEvent a = new AppEvent { Time = e.TimeCreated ?? DateTime.MinValue, Hang = e.Id == 1002, App = at(0), Version = at(1) };
                            if (a.Hang) a.Path = at(5);
                            else
                            {
                                a.Module = at(3);
                                object code = p.Count > 6 ? p[6].Value : null;
                                a.Code = code is uint || code is int || code is long ? "0x" + Convert.ToUInt32(Convert.ToInt64(code) & 0xFFFFFFFF).ToString("x8") : Hex(at(6));
                                a.Path = at(10);
                            }
                            if (a.App != "") all.Add(a);
                        }
            }
            catch (EventLogException) { }
            catch (UnauthorizedAccessException) { }
            return all;
        }

        static string Hex(string s) { return s == "" ? "" : s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? s.ToLowerInvariant() : "0x" + s.ToLowerInvariant(); }

        public static List<AppCrash> Group(List<AppEvent> events)
        {
            Dictionary<string, AppCrash> by = new Dictionary<string, AppCrash>(StringComparer.OrdinalIgnoreCase);
            foreach (AppEvent e in events)
            {
                AppCrash c;
                if (!by.TryGetValue(e.App, out c)) { c = new AppCrash { App = e.App }; by[e.App] = c; }
                if (e.Hang) c.Hangs++; else c.Crashes++;
                if (e.Time >= c.Last) { c.Last = e.Time; if (e.Version != "") c.Version = e.Version; if (e.Path != "") c.Path = e.Path; }
                if (c.Path == "" && e.Path != "") c.Path = e.Path;
                if (e.Module != "") c.Modules[e.Module] = (c.Modules.ContainsKey(e.Module) ? c.Modules[e.Module] : 0) + 1;
                if (e.Code != "") c.Codes[e.Code] = (c.Codes.ContainsKey(e.Code) ? c.Codes[e.Code] : 0) + 1;
            }
            return by.Values.ToList();
        }

        public static string CodeText(string code)
        {
            switch (code.ToLowerInvariant())
            {
                case "0xc0000005": return "Bellek erişim hatası: program izin verilmeyen bir yere dokundu";
                case "0xc0000409": return "Program kendi içinde ciddi bir hata bulup kendini kapattı";
                case "0xc00000fd": return "Yığın taştı: program kendini sonsuz döngüde çağırdı";
                case "0xc0000374": return "Programın belleği bozuldu";
                case "0xe0434352": return ".NET programında yakalanmamış hata";
                case "0x80000003": return "Programın içindeki hata ayıklama noktası";
                case "0xc000041d": return "Windows'tan gelen bir çağrı sırasında hata";
                case "0xc0000142": return "Program başlarken bir parçası yüklenemedi";
                case "0xc000001d": return "İşlemcinin tanımadığı bir komut";
                case "0x40000015": return "Program kendini zorla kapattı";
                case "0xc0000006": return "Dosya okunamadı (disk ya da ağ sürücüsü hatası olabilir)";
            }
            return "";
        }

        /// Hangi parcanin suclandigina gore ne yapilmali
        public static string ModuleText(AppCrash c)
        {
            string m = c.Module.ToLowerInvariant(), app = c.App.ToLowerInvariant();
            if (c.Crashes == 0) return "Program yanıt vermeyi bırakıp kapatıldı (dondu). Çok sık oluyorsa bilgisayar zorlanıyor olabilir ya da programın güncellemesi gerekir.";
            if (m == "") return "Hangi parçanın çöktüğü yazılmamış.";
            if (m == app) return "Programın kendisi çökmüş: programı güncelle ya da kaldırıp yeniden kur.";
            if (m.StartsWith("ntdll") || m.StartsWith("kernelbase") || m.StartsWith("ucrtbase") || m.StartsWith("msvcr") || m.StartsWith("vcruntime") || m.StartsWith("kernel32") || m.StartsWith("combase"))
                return c.Module + " Windows'un ortak bir parçası; asıl sebep çoğu zaman programın kendisi. Programı güncelle; sürmezse Araçlar > Onarım > SFC.";
            if (m.StartsWith("nvwgf") || m.StartsWith("nvd3d") || m.StartsWith("nvoglv") || m.StartsWith("igd") || m.StartsWith("ig9") || m.StartsWith("ig7") || m.StartsWith("ig11") || m.StartsWith("atidxx") || m.StartsWith("amdxx") || m.StartsWith("atio6") || m.StartsWith("amdvlk") || m.StartsWith("d3d") || m.StartsWith("dxgi"))
                return c.Module + " ekran kartı sürücüsüne ya da görüntü parçasına ait: ekran kartı sürücüsünü üreticinin sitesinden güncelle.";
            if (m.StartsWith("clr") || m.StartsWith("coreclr") || m.StartsWith("mscorlib") || m.StartsWith("system."))
                return c.Module + " .NET'e ait: programın kendi hatası olabilir; programı güncelle.";
            return c.Module + " parçasında çökmüş. Bu bir eklenti, oyun modu ya da başka bir programın parçası olabilir; yakın zamanda kurduğun bir şey varsa onu dene.";
        }
    }

    public partial class MainForm
    {
        readonly Grid appCrashes = new Grid(2, true, "Program", 200, "Kaç kez", -75, "Son", 130, "Ne oldu", 130, "Çöken parça", 200, "Kod", 100);
        List<AppCrash> appCrashList;
        Button appCrashRefresh, appCrashCopy;
        bool appCrashBusy;

        void SetupAppCrashes()
        {
            appCrashes.Sections = new[] { new Section("Son 7 günde", Tone.Warn), new Section("Daha önce (son 90 gün)", Tone.Idle) };
            appCrashes.Loose = true;
            appCrashes.Empty = "Sayfa açılınca kayıtlar okunur…";
            appCrashRefresh = Tool("Yenile", LoadAppCrashes);
            appCrashCopy = Tool("Bilgiyi kopyala", () => { AppCrash c = appCrashes.Selected as AppCrash; if (c != null) Copy(AppCrashText(c)); });
            AddTab(TabAppCrashes, "Uygulama çökmeleri", appCrashes, appCrashRefresh, appCrashCopy);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabAppCrashes && appCrashList == null && !appCrashBusy) LoadAppCrashes(); };
        }

        public bool AppCrashesLoaded { get { return appCrashList != null && !appCrashBusy; } }

        void LoadAppCrashes()
        {
            if (appCrashBusy) return;
            appCrashBusy = true;
            appCrashRefresh.Enabled = false;
            List<AppCrash> got = null;
            Background(() => { got = AppCrashes.Group(AppCrashes.Read()); }, () =>
            {
                appCrashBusy = false;
                appCrashRefresh.Enabled = true;
                appCrashList = got ?? new List<AppCrash>();
                appCrashes.Empty = "Son 90 günde çöken ya da donan program yok.";
                ShowAppCrashes();
            });
        }

        void ShowAppCrashes()
        {
            if (appCrashList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (AppCrash c in appCrashList)
            {
                string what = c.Crashes > 0 && c.Hangs > 0 ? c.Crashes + " çökme, " + c.Hangs + " donma" : c.Crashes > 0 ? "Çöktü" : "Dondu";
                rows.Add(Grid.In(c.Recent ? 0 : 1, Grid.Row("c|" + c.App.ToLowerInvariant(), c, c.App, Cell(c.Count, c.Count.ToString()), Cell(c.Last.Ticks, c.Last.ToString("dd.MM.yyyy HH:mm")),
                    new Badge(what, c.Count >= 5 && c.Recent ? Tone.Bad : c.Recent ? Tone.Warn : Tone.Idle), c.Module == "" ? "–" : c.Module, c.Code == "" ? "–" : c.Code)));
            }
            appCrashes.Show(rows);
            Describe();
        }

        static string AppCrashText(AppCrash c)
        {
            string code = c.Code == "" ? "" : AppCrashes.CodeText(c.Code);
            return c.App + (c.Version == "" ? "" : " " + c.Version) + ": son 90 günde " + (c.Crashes > 0 ? c.Crashes + " kez çöktü" : "") + (c.Crashes > 0 && c.Hangs > 0 ? ", " : "") + (c.Hangs > 0 ? c.Hangs + " kez dondu" : "") + "; en son " + c.Last.ToString("dd.MM.yyyy HH:mm") + "." +
                (c.Code == "" ? "" : " Kod " + c.Code + (code == "" ? "" : " (" + code + ")") + ".") + "\n" + AppCrashes.ModuleText(c) + (c.Path == "" ? "" : "\nDosya: " + c.Path);
        }

        string AppCrashesText()
        {
            AppCrash c = appCrashes.Selected as AppCrash;
            appCrashCopy.Enabled = c != null;
            if (c != null) return AppCrashText(c);
            if (appCrashBusy || appCrashList == null) return "Kayıtlar okunuyor…";
            int recent = appCrashList.Count(x => x.Recent);
            return (appCrashList.Count == 0 ? "Son 90 günde çöken ya da donan program yok." : appCrashList.Count + " program son 90 günde en az bir kez çökmüş ya da donmuş" + (recent > 0 ? "; " + recent + " tanesi bu hafta" : "") + ". Birini seç; sebebi burada yazar.") +
                "\nWindows'un olay günlüğünden okunur; hiçbir şey silinmez ya da gönderilmez.";
        }
    }
}
