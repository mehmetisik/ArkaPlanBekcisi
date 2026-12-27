// Bilgisayarım > "Uyku ve uyanma" (2.14): bilgisayari neyin uyandirdigi, uykuyu neyin engelledigi, uyandirabilen cihaz ve gorevler.
// Okumak icin yonetici gerekmez (yalnizca "uykuyu engelleyenler" ister). Tek degisiklik: bir cihazin uyandirmasini kapatip acmak (powercfg, yonetici).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class SleepRow
    {
        public int Rank; // 0 engelleyen, 1 gorev, 2 cihaz, 3 uyanma
        public string Name = "", Detail = "";
        public DateTime Time;
        public bool Ours, Off; // Off: uyandirmasi buradan kapatilmis cihaz
    }

    public static class Sleep
    {
        /// Testler: powercfg yerine sahte cikti (arguman -> cikti), sahte olay ve gorev listesi
        public static Func<string, string> Powercfg = Run;
        public static Func<List<SleepRow>> FakeEvents, FakeTasks;
        const string Prefix = "uyanma|";

        static string Run(string args)
        {
            ProcessStartInfo i = new ProcessStartInfo(Migration.System32("powercfg.exe"), args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage)
            };
            using (Process p = Process.Start(i))
            {
                string s = p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit(30000);
                return p.ExitCode == 0 ? s : null;
            }
        }

        public static List<SleepRow> Read(bool admin)
        {
            List<SleepRow> all = new List<SleepRow>();
            if (admin) all.AddRange(Blockers(Powercfg("/requests") ?? ""));
            all.AddRange(FakeTasks != null ? FakeTasks() : Tasks());
            List<string> armed = Lines(Powercfg("/devicequery wake_armed") ?? "");
            foreach (string d in armed) all.Add(new SleepRow { Rank = 2, Name = d, Detail = "Bu cihaz bilgisayarı uykudan uyandırabilir", Ours = Kept.Get(Prefix + d) != null });
            foreach (KeyValuePair<string, string> x in Kept.Starting(Prefix))
            {
                string d = x.Key.Substring(Prefix.Length);
                if (!armed.Contains(d)) all.Add(new SleepRow { Rank = 2, Name = d, Detail = "Uyandırması buradan kapatıldı", Ours = true, Off = true });
            }
            all.AddRange(FakeEvents != null ? FakeEvents() : Wakes());
            return all;
        }

        /// powercfg'nin cihaz listesi; bos liste "YOK/NONE" diye tek satir yazar
        public static List<string> Lines(string text)
        {
            return text.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l != "" && !Regex.IsMatch(l, @"^(NONE|YOK|Yok|None)\.?$")).Distinct().ToList();
        }

        /// "/requests" ciktisi: "DISPLAY:" gibi basliklar, altinda "[PROCESS] \Device\...\chrome.exe" ve bir sonraki satirda sebep
        public static List<SleepRow> Blockers(string text)
        {
            List<SleepRow> all = new List<SleepRow>();
            string[] l = text.Replace("\r", "").Split('\n');
            string head = "";
            for (int i = 0; i < l.Length; i++)
            {
                string s = l[i].Trim();
                if (Regex.IsMatch(s, @"^[A-ZÇĞİÖŞÜ]+:$")) { head = s.TrimEnd(':'); continue; }
                Match m = Regex.Match(s, @"^\[(\w+)\]\s*(.+)$");
                if (!m.Success) continue;
                string who = m.Groups[2].Value.Trim(), why = i + 1 < l.Length && !l[i + 1].Trim().StartsWith("[") && !l[i + 1].Trim().EndsWith(":") ? l[i + 1].Trim() : "";
                if (who.Contains("\\")) who = who.Substring(who.LastIndexOf('\\') + 1);
                string what = head == "DISPLAY" ? "Ekranın kapanmasını engelliyor" : head == "SYSTEM" ? "Uykuyu engelliyor" : head == "AWAYMODE" ? "Uzakta modunda tutuyor" : head == "EXECUTION" ? "Çalışmayı sürdürüyor" : "Uykuyu geciktiriyor (" + head + ")";
                all.Add(new SleepRow { Rank = 0, Name = who, Detail = what + (why == "" ? "" : ": " + why) });
            }
            return all;
        }

        /// Uyandirabilen, acik zamanlanmis gorevler
        static List<SleepRow> Tasks()
        {
            List<SleepRow> all = new List<SleepRow>();
            try { Walk(all, WindowsStore.Scheduler().GetFolder("\\")); }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            return all;
        }

        static void Walk(List<SleepRow> all, dynamic folder)
        {
            foreach (dynamic t in folder.GetTasks(1))
                try
                {
                    if (!(bool)t.Enabled || !(bool)t.Definition.Settings.WakeToRun) continue;
                    DateTime next = (DateTime)t.NextRunTime;
                    string path = t.Path;
                    all.Add(new SleepRow { Rank = 1, Name = path, Detail = path.StartsWith(@"\Microsoft\Windows\UpdateOrchestrator", StringComparison.OrdinalIgnoreCase) || path.StartsWith(@"\Microsoft\Windows\WindowsUpdate", StringComparison.OrdinalIgnoreCase) ? "Windows Update görevi: güncellemeyi kurmak için uyandırabilir" : path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase) ? "Windows görevi" : "Program görevi", Time = next.Year < 2000 ? DateTime.MinValue : next });
                }
                catch (COMException) { }
                catch (UnauthorizedAccessException) { }
            foreach (dynamic f in folder.GetFolders(0)) Walk(all, f);
        }

        /// Son 30 gunde uykudan uyanmalar (Power-Troubleshooter 1)
        static List<SleepRow> Wakes()
        {
            List<SleepRow> all = new List<SleepRow>();
            const string q = "*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1 and TimeCreated[timediff(@SystemTime) <= 2592000000]]]";
            try
            {
                using (EventLogReader r = new EventLogReader(new EventLogQuery("System", PathType.LogName, q) { ReverseDirection = true }))
                    for (int n = 0; n < 40; n++)
                        using (EventRecord e = r.ReadEvent())
                        {
                            if (e == null) break;
                            all.Add(Wake(e.ToXml(), e.TimeCreated ?? DateTime.MinValue));
                        }
            }
            catch (EventLogException) { }
            catch (UnauthorizedAccessException) { }
            return all;
        }

        public static SleepRow Wake(string xml, DateTime when)
        {
            Func<string, string> data = name => { Match m = Regex.Match(xml, "<Data Name=['\"]" + name + "['\"]>([^<]*)</Data>"); return m.Success ? m.Groups[1].Value.Trim() : ""; };
            DateTime slept, woke;
            bool s = DateTime.TryParse(data("SleepTime"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out slept), w = DateTime.TryParse(data("WakeTime"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out woke);
            string source = Source(data("WakeSourceText"), data("WakeSourceType"));
            return new SleepRow
            {
                Rank = 3, Name = "Uyandıran: " + source, Time = w ? woke.ToLocalTime() : when,
                Detail = s && w ? "Uyudu " + slept.ToLocalTime().ToString("dd.MM HH:mm") + ", " + Hours(woke - slept) + " uyudu" : ""
            };
        }

        static string Hours(TimeSpan t) { return t.TotalMinutes < 60 ? Math.Max(0, (int)t.TotalMinutes) + " dk" : (int)t.TotalHours + " sa " + t.Minutes + " dk"; }

        public static string Source(string text, string type)
        {
            if (text.StartsWith("Device -", StringComparison.OrdinalIgnoreCase)) return "Cihaz: " + text.Substring(8).Trim();
            if (text.StartsWith("Timer -", StringComparison.OrdinalIgnoreCase)) return "Zamanlayıcı: " + text.Substring(7).Trim();
            if (text.IndexOf("Power Button", StringComparison.OrdinalIgnoreCase) >= 0) return "Güç düğmesi";
            if (text == "" || text.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) return "Bilinmiyor" + (type == "" ? "" : " (tür " + type + ")");
            return text;
        }

        /// Cihazin uyandirmasini kapatir (asil hal saklanir) ya da geri acar
        public static void SetWake(string device, bool on)
        {
            if (!on) Kept.Keep(Prefix + device, "acik");
            if (Powercfg((on ? "/deviceenablewake \"" : "/devicedisablewake \"") + device + "\"") == null) throw new InvalidOperationException("Windows bu cihazın ayarını değiştirmedi.");
            if (on) Kept.Drop(Prefix + device);
        }
    }

    public partial class MainForm
    {
        readonly Grid sleepGrid = new Grid(2, true, "Ne", 330, "Ayrıntı", 360, "Zaman", 130);
        List<SleepRow> sleepList;
        Button sleepRefresh, sleepWake;
        bool sleepBusy;

        void SetupSleep()
        {
            sleepGrid.Sections = new[] { new Section("Uykuyu şu an engelleyenler", Tone.Warn), new Section("Bilgisayarı uyandırabilen görevler", Tone.Warn), new Section("Uyandırabilen cihazlar", Tone.Idle), new Section("Son uyanmalar (30 gün)", Tone.Good) };
            sleepGrid.Empty = "Sayfa açılınca okunur…";
            sleepRefresh = Tool("Yenile", LoadSleep);
            sleepWake = Tool("Uyandırmasın", ToggleWake);
            sleepWake.AccessibleName = "Cihazın uyandırması";
            AddTab(TabSleep, "Uyku ve uyanma", sleepGrid, sleepRefresh, sleepWake);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabSleep && sleepList == null && !sleepBusy) LoadSleep(); };
        }

        public bool SleepLoaded { get { return sleepList != null && !sleepBusy; } }

        void LoadSleep()
        {
            if (sleepBusy) return;
            sleepBusy = true;
            sleepRefresh.Enabled = false;
            bool admin = IsAdmin;
            List<SleepRow> got = null;
            Background(() => { got = Sleep.Read(admin); }, () =>
            {
                sleepBusy = false;
                sleepRefresh.Enabled = true;
                sleepList = got ?? new List<SleepRow>();
                sleepGrid.Empty = "Kayıt yok: bilgisayar son 30 günde uykuya geçmemiş, uyandırabilen cihaz ya da görev de yok.";
                ShowSleep();
            });
        }

        void ShowSleep()
        {
            if (sleepList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            int i = 0;
            foreach (SleepRow r in sleepList)
            {
                string name = r.Off ? r.Name + " (uyandırması kapalı)" : r.Name;
                rows.Add(Grid.In(r.Rank, Grid.Row("s|" + r.Rank + "|" + r.Name + "|" + (r.Rank == 3 ? (i++).ToString() : ""), r, name, r.Detail, Cell(r.Time.Ticks, r.Time == DateTime.MinValue ? "–" : r.Time.ToString("dd.MM.yyyy HH:mm")))));
            }
            sleepGrid.Show(rows);
            Describe();
        }

        void ToggleWake()
        {
            SleepRow r = sleepGrid.Selected as SleepRow;
            if (r == null || r.Rank != 2) return;
            if (!IsAdmin && !PretendAdmin) { Denied("Cihazın uyandırma ayarını değiştirmek yönetici izni istiyor."); return; }
            bool on = r.Off;
            if (!Ask(on ? "\"" + r.Name + "\" yeniden bilgisayarı uyandırabilsin mi?" : "\"" + r.Name + "\" bilgisayarı uykudan uyandırmasın mı?\n\nBilgisayarı uyandırmak için güç düğmesine basman gerekebilir. Aynı düğmeyle geri açılır.")) return;
            Try(() => Sleep.SetWake(r.Name, on));
            LoadSleep();
        }

        string SleepText()
        {
            SleepRow r = sleepGrid.Selected as SleepRow;
            sleepWake.Enabled = r != null && r.Rank == 2 && !sleepBusy;
            sleepWake.Text = r != null && r.Off ? "Uyandırabilsin" : "Uyandırmasın";
            if (r != null)
                return r.Rank == 0 ? r.Name + ": " + r.Detail + ". Program kapanınca ya da işi bitince bilgisayar yeniden uyuyabilir."
                    : r.Rank == 1 ? r.Name + ": bu görev bilgisayarı uykudan uyandırabilir. " + r.Detail + "." + (r.Time == DateTime.MinValue ? "" : " Sonraki çalışma: " + r.Time.ToString("dd.MM.yyyy HH:mm") + ".") + " Görevi \"Zamanlanmış görevler\" sayfasında kapatabilirsin."
                    : r.Rank == 2 ? r.Name + (r.Off ? ": uyandırması buradan kapatıldı; \"Uyandırabilsin\" ile geri açılır." : ": bu cihaz bilgisayarı uyandırabilir. Fare kıpırdayınca ya da ağdan gelen bir şeyle bilgisayar uyanıyorsa \"Uyandırmasın\"a bas (yönetici izni ister).")
                    : r.Name + ". " + r.Detail + ".";
            if (sleepBusy || sleepList == null) return "Okunuyor…";
            return "Bilgisayar kendi kendine uyanıyor ya da uykuya geçmiyorsa sebebi burada görünür." + (IsAdmin ? "" : " Uykuyu engelleyen programları görmek için yönetici olarak aç.") +
                "\nWindows Update görevleri güncellemeyi kurmak için uyandırabilir; onların ayarı Windows Update'tedir, burada değiştirilmez.";
        }
    }
}
