// "Açılış ve arka plan" > "Açılış süresi" (2.11): Windows'un kendi olcumleri (Diagnostics-Performance 100-103). Yalnizca okur; okumak yonetici ister.
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class BootRow
    {
        public DateTime Time;
        public bool Slow;            // false: acilis, true: acilisi yavaslatan
        public string Name = "", What = "", Detail = "";
        public double Ms, PostMs, Extra; // Ms: masaustune kadar (acilis) ya da ortalama gecikme (yavaslatan)
        public int Apps, Count;
        public bool Measured = true; // yonetici degilken yalnizca acilis zamani bilinir

        public string Key { get { return Slow ? "y|" + What + "|" + Name : "a|" + Time.Ticks; } }
        public Tone Tone { get { return Slow ? (Extra >= 5000 ? Tone.Bad : Tone.Warn) : !Measured ? Tone.Idle : Ms >= 60000 ? Tone.Bad : Ms >= 30000 ? Tone.Warn : Tone.Good; } }
    }

    public static class Boots
    {
        /// Testler sahte olay verir: (olay no, zaman, ad=deger)
        public static Func<List<KeyValuePair<int, Dictionary<string, string>>>> Fake;
        public static bool Denied;

        public static List<BootRow> Read()
        {
            Denied = false;
            List<KeyValuePair<int, Dictionary<string, string>>> events = Fake != null ? Fake() : null;
            if (events == null)
            {
                events = new List<KeyValuePair<int, Dictionary<string, string>>>();
                try { Collect("Microsoft-Windows-Diagnostics-Performance/Operational", "*[System[(EventID=100 or EventID=101 or EventID=102 or EventID=103)]]", events, 400); }
                catch (UnauthorizedAccessException) { Denied = true; }
                catch (EventLogNotFoundException) { }
                catch (EventLogException) { Denied = true; }
                if (Denied || events.Count == 0)
                    try { Collect("System", "*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12]]", events, 30); }
                    catch (EventLogException) { }
                    catch (UnauthorizedAccessException) { }
            }
            return Build(events);
        }

        static void Collect(string log, string query, List<KeyValuePair<int, Dictionary<string, string>>> into, int max)
        {
            using (EventLogReader r = new EventLogReader(new EventLogQuery(log, PathType.LogName, query) { ReverseDirection = true }))
                for (int n = 0; n < max; n++)
                    using (EventRecord e = r.ReadEvent())
                    {
                        if (e == null) break;
                        Dictionary<string, string> d = Data(e.ToXml());
                        d["@time"] = (e.TimeCreated ?? DateTime.MinValue).ToString("o");
                        into.Add(new KeyValuePair<int, Dictionary<string, string>>(e.Id, d));
                    }
        }

        static readonly Regex DataRx = new Regex("<Data Name=['\"](\\w+)['\"]>([^<]*)</Data>");

        public static Dictionary<string, string> Data(string xml)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            foreach (Match m in DataRx.Matches(xml)) d[m.Groups[1].Value] = System.Net.WebUtility.HtmlDecode(m.Groups[2].Value);
            return d;
        }

        static double N(Dictionary<string, string> d, string k) { string s; double v; return d.TryGetValue(k, out s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static string T(Dictionary<string, string> d, string k) { string s; return d.TryGetValue(k, out s) ? s : ""; }

        static DateTime Time(Dictionary<string, string> d, string k)
        {
            DateTime t;
            return DateTime.TryParse(T(d, k), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) ? t.ToLocalTime() : DateTime.MinValue;
        }

        public static List<BootRow> Build(List<KeyValuePair<int, Dictionary<string, string>>> events)
        {
            List<BootRow> rows = new List<BootRow>();
            Dictionary<string, BootRow> slow = new Dictionary<string, BootRow>();
            foreach (KeyValuePair<int, Dictionary<string, string>> x in events)
            {
                Dictionary<string, string> d = x.Value;
                DateTime at = Time(d, "@time");
                if (x.Key == 100)
                {
                    DateTime start = Time(d, "BootStartTime");
                    rows.Add(new BootRow { Time = start == DateTime.MinValue ? at : start, Name = "Açılış", Ms = N(d, "MainPathBootTime"), PostMs = N(d, "BootPostBootTime"), Apps = (int)N(d, "BootNumStartupApps") });
                }
                else if (x.Key == 12)
                {
                    DateTime start = Time(d, "StartTime");
                    rows.Add(new BootRow { Time = start == DateTime.MinValue ? at : start, Name = "Açılış", Measured = false });
                }
                else if (x.Key >= 101 && x.Key <= 103)
                {
                    string what = x.Key == 101 ? "Program" : x.Key == 102 ? "Sürücü" : "Servis";
                    string name = T(d, "FriendlyName");
                    if (name == "") name = T(d, "Name");
                    if (name == "") continue;
                    string key = what + "|" + name.ToLowerInvariant();
                    BootRow b;
                    if (!slow.TryGetValue(key, out b)) { b = new BootRow { Slow = true, What = what, Name = name, Detail = T(d, "Name"), Time = at }; slow[key] = b; rows.Add(b); }
                    b.Count++;
                    b.Extra = Math.Max(b.Extra, N(d, "DegradationTime"));
                    b.Ms += N(d, "DegradationTime");
                    if (at > b.Time) b.Time = at;
                }
            }
            foreach (BootRow b in slow.Values) b.Ms /= Math.Max(1, b.Count);
            return rows;
        }

        public static string Seconds(double ms) { return (ms / 1000).ToString(ms < 10000 ? "0.0" : "0") + " sn"; }
    }

    public partial class MainForm
    {
        readonly Grid boots = new Grid(0, true, "Zaman", 140, "Ne", 260, "Süre", -95, "Ayrıntı", 380);
        List<BootRow> bootList;
        Button bootRefresh;
        bool bootBusy;

        void SetupBoots()
        {
            boots.Sections = new[] { new Section("Açılışı yavaşlatanlar", Tone.Warn), new Section("Açılışlar", Tone.Good) };
            boots.Loose = true;
            boots.Empty = "Sayfa açılınca kayıtlar okunur…";
            bootRefresh = Tool("Yenile", LoadBoots);
            AddTab(TabBoot, "Açılış süresi", boots, bootRefresh);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabBoot && bootList == null && !bootBusy) LoadBoots(); };
        }

        public bool BootsLoaded { get { return bootList != null && !bootBusy; } }

        void LoadBoots()
        {
            if (bootBusy) return;
            bootBusy = true;
            bootRefresh.Enabled = false;
            List<BootRow> got = null;
            Background(() => { got = Boots.Read(); }, () =>
            {
                bootBusy = false;
                bootRefresh.Enabled = true;
                bootList = got ?? new List<BootRow>();
                boots.Empty = "Açılış kaydı bulunamadı.";
                ShowBoots();
            });
        }

        void ShowBoots()
        {
            if (bootList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (BootRow b in bootList)
            {
                object time = Cell(b.Time.Ticks, b.Time == DateTime.MinValue ? "–" : b.Time.ToString("dd.MM.yyyy HH:mm"));
                ListViewItem r = b.Slow
                    ? Grid.Row(b.Key, b, time, b.What + ": " + b.Name, Cell(b.Ms, "+" + Boots.Seconds(b.Ms)), new Badge(b.Count + " kez yavaşlattı" + (b.Detail != "" && b.Detail != b.Name ? " (" + b.Detail + ")" : ""), b.Tone))
                    : Grid.Row(b.Key, b, time, "Açılış", Cell(b.Measured ? b.Ms : -1, b.Measured ? Boots.Seconds(b.Ms) : "–"),
                        b.Measured ? (object)new Badge("Masaüstünden sonra " + Boots.Seconds(b.PostMs) + " daha" + (b.Apps > 0 ? ", " + b.Apps + " program başladı" : ""), b.Tone) : "Süreyi görmek için yönetici olarak aç");
                rows.Add(Grid.In(b.Slow ? 0 : 1, r));
            }
            boots.Show(rows);
            Describe();
        }

        string BootsText()
        {
            BootRow b = boots.Selected as BootRow;
            if (b != null && b.Slow)
                return b.What + " \"" + b.Name + "\" açılışı " + b.Count + " kez yavaşlatmış; ortalama +" + Boots.Seconds(b.Ms) + ", en çok +" + Boots.Seconds(b.Extra) + ".\n" +
                    (b.What == "Program" ? "Açılışta gerekmiyorsa \"Açılışta başlayanlar\" sayfasından kapat." : b.What == "Servis" ? "Gerekmiyorsa \"Servisler\" sayfasından \"Gerektiğinde başlasın\" yap." : "Sürücüyü üreticisinin sitesinden güncelle (Bilgisayarım > Sürücüler).");
            if (b != null && b.Measured)
                return b.Time.ToString("dd.MM.yyyy HH:mm") + " açılışı: masaüstü " + Boots.Seconds(b.Ms) + " sonra geldi, " + Boots.Seconds(b.PostMs) + " sonra da bilgisayar tam hazırdı." + (b.Apps > 0 ? " Açılışta " + b.Apps + " program başladı." : "") +
                    "\n" + (b.Ms >= 60000 ? "Yavaş bir açılış. " : b.Ms >= 30000 ? "Biraz yavaş. " : "İyi bir süre. ") + "Açılışta başlayanları azaltmak süreyi kısaltır.";
            if (bootBusy || bootList == null) return "Kayıtlar okunuyor…";
            if (Boots.Denied && !IsAdmin) return "Açılış sürelerini Windows yalnızca yöneticiye gösterir; yukarıdan \"Yönetici olarak aç\"a bas. Şimdilik yalnızca açılış zamanları görünüyor.";
            List<BootRow> measured = bootList.Where(x => !x.Slow && x.Measured && x.Ms > 0).ToList();
            if (measured.Count == 0) return "Ölçülmüş açılış yok. Windows süreyi yalnızca tam açılışlarda ölçer; hızlı başlatma açıksa \"Kapat\"tan sonraki açılışlar sayılmaz.";
            return "Son " + measured.Count + " açılışın ortalaması " + Boots.Seconds(measured.Average(x => x.Ms)) + " (masaüstüne kadar)." + (bootList.Any(x => x.Slow) ? " Üstte açılışı yavaşlatanlar var." : "") +
                "\nWindows'un kendi ölçümleri okunur; süre yalnızca tam açılışlarda ölçülür (hızlı başlatma açıksa \"Yeniden başlat\" sayılır).";
        }
    }
}
