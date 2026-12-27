// Güvenlik > "Virüs bulguları" (2.15): Microsoft Defender'in yakaladiklari. Yalnizca okur; Defender ayarina dokunmaz.
// Kaynak: root\Microsoft\Windows\Defender (MSFT_MpThreatDetection + MSFT_MpThreat); yonetici izni istemez.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class Threat
    {
        public string Name = "", File = "", Process = "", Id = "";
        public long ThreatId;
        public int Severity, Status, Action;
        public DateTime When;
        /// Dosya hala yerinde (bulgudan sonra)
        public bool Exists;
        public int Count = 1;
    }

    public static class Threats
    {
        /// Testler sahte bulgu verir
        public static Func<List<Threat>> Fake;

        public static List<Threat> Read()
        {
            if (Fake != null) return Fake();
            ManagementScope scope = new ManagementScope(@"root\Microsoft\Windows\Defender");
            Dictionary<long, Tuple<string, int>> names = new Dictionary<long, Tuple<string, int>>();
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT ThreatID, ThreatName, SeverityID FROM MSFT_MpThreat")))
                foreach (ManagementBaseObject o in s.Get())
                    using (o) names[Convert.ToInt64(o["ThreatID"])] = Tuple.Create(Convert.ToString(o["ThreatName"]) ?? "", Convert.ToInt32(o["SeverityID"] ?? 0));
            List<Threat> all = new List<Threat>();
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DetectionID, ThreatID, InitialDetectionTime, ThreatStatusID, CleaningActionID, Resources, ProcessName FROM MSFT_MpThreatDetection")))
                foreach (ManagementBaseObject o in s.Get())
                    using (o)
                    {
                        Threat t = new Threat { Id = Convert.ToString(o["DetectionID"]) ?? "", ThreatId = Convert.ToInt64(o["ThreatID"] ?? 0), Status = Convert.ToInt32(o["ThreatStatusID"] ?? 0), Action = Convert.ToInt32(o["CleaningActionID"] ?? 0), Process = Convert.ToString(o["ProcessName"]) ?? "" };
                        string when = o["InitialDetectionTime"] as string;
                        if (!string.IsNullOrEmpty(when)) try { t.When = ManagementDateTimeConverter.ToDateTime(when); } catch (ArgumentOutOfRangeException) { }
                        t.File = Resource(o["Resources"] as string[]);
                        Tuple<string, int> n;
                        if (names.TryGetValue(t.ThreatId, out n)) { t.Name = n.Item1; t.Severity = n.Item2; }
                        if (t.Name == "") t.Name = "Tehdit " + t.ThreatId;
                        all.Add(t);
                    }
            return Merge(all);
        }

        /// "file:_C:\a.exe" ya da "webfile:_C:\a.exe|https://...|pid:1" -> C:\a.exe
        public static string Resource(string[] list)
        {
            if (list == null || list.Length == 0) return "";
            string r = list.FirstOrDefault(x => x.StartsWith("file:_", StringComparison.OrdinalIgnoreCase) || x.StartsWith("containerfile:_", StringComparison.OrdinalIgnoreCase)) ?? list[0];
            int i = r.IndexOf(":_", StringComparison.Ordinal);
            if (i >= 0) r = r.Substring(i + 2);
            int bar = r.IndexOf('|');
            return bar >= 0 ? r.Substring(0, bar) : r;
        }

        /// Ayni tehdit ayni dosyada birkac kez yakalandiysa en yenisi kalir
        public static List<Threat> Merge(List<Threat> all)
        {
            return all.GroupBy(t => t.ThreatId + "|" + t.File, StringComparer.OrdinalIgnoreCase).Select(g =>
            {
                Threat t = g.OrderByDescending(x => x.When).First();
                t.Count = g.Count();
                return t;
            }).ToList();
        }

        /// Dosyalar hala duruyor mu (arka planda cagirin)
        public static void Check(List<Threat> all)
        {
            foreach (Threat t in all)
                try { t.Exists = t.File != "" && Path.IsPathRooted(t.File) && System.IO.File.Exists(t.File); }
                catch (ArgumentException) { }
        }

        public static string Did(Threat t)
        {
            switch (t.Status)
            {
                case 1: return "Yakalandı";
                case 2: return "Temizlendi";
                case 3: return "Karantinaya alındı";
                case 4: return "Kaldırıldı";
                case 5: return "İzin verildi";
                case 6: return "Engellendi";
                case 102: return "Karantinaya alınamadı";
                case 103: return "Kaldırılamadı";
                case 104: return "İzin verilemedi";
                case 105: return "Bırakıldı";
                case 107: return "Engellenemedi";
            }
            switch (t.Action)
            {
                case 1: return "Temizlendi";
                case 2: return "Karantinaya alındı";
                case 3: return "Kaldırıldı";
                case 6: return "İzin verildi";
                case 9: return "Dokunulmadı";
                case 10: return "Engellendi";
            }
            return "Bilinmiyor";
        }

        public static string Level(int severity)
        {
            return severity == 1 ? "Düşük" : severity == 2 ? "Orta" : severity == 4 ? "Yüksek" : severity == 5 ? "Ciddi" : "–";
        }

        static readonly string[][] Kinds =
        {
            new[] { "PUA", "İstenmeyebilecek program" }, new[] { "PUADlManager", "İstenmeyebilecek program" }, new[] { "Behavior", "Şüpheli davranış" }, new[] { "HackTool", "Kırma / hile aracı" },
            new[] { "Trojan", "Truva atı" }, new[] { "TrojanDownloader", "Truva atı (indirici)" }, new[] { "TrojanDropper", "Truva atı (yükleyici)" }, new[] { "Ransom", "Fidye yazılımı" },
            new[] { "Backdoor", "Arka kapı" }, new[] { "Virus", "Virüs" }, new[] { "Worm", "Solucan" }, new[] { "Adware", "Reklam yazılımı" }, new[] { "Spyware", "Casus yazılım" },
            new[] { "PWS", "Şifre çalan" }, new[] { "Exploit", "Açık istismarı" }, new[] { "Program", "İstenmeyen program" }, new[] { "BrowserModifier", "Tarayıcı değiştirici" },
            new[] { "SettingsModifier", "Ayar değiştirici" }, new[] { "SoftwareBundler", "Paketli yükleyici" }, new[] { "Misleading", "Yanıltıcı program" }, new[] { "Rogue", "Sahte güvenlik programı" },
            new[] { "Phish", "Oltalama" }, new[] { "Dialer", "Arayıcı" }, new[] { "Joke", "Şaka programı" }, new[] { "Tool", "Araç" }, new[] { "Constructor", "Zararlı yazılım yapıcı" },
        };

        public static string Kind(string name)
        {
            int i = name.IndexOf(':');
            if (i <= 0) return "Zararlı yazılım";
            string head = name.Substring(0, i);
            foreach (string[] k in Kinds) if (k[0].Equals(head, StringComparison.OrdinalIgnoreCase)) return k[1];
            return "Zararlı yazılım";
        }

        public static string Link(Threat t)
        {
            return "https://go.microsoft.com/fwlink/?linkid=37020&name=" + Uri.EscapeDataString(t.Name) + "&threatid=" + t.ThreatId;
        }
    }

    public partial class MainForm
    {
        readonly Grid defender = new Grid(4, true, "Tehdit", 260, "Türü", 170, "Önem", 70, "Ne yapıldı", 150, "Tarih", 130, "Dosya", 320);
        List<Threat> defenderList;
        Button defenderRefresh, defenderOpen;
        bool defenderBusy;
        string defenderError;

        void SetupDefender()
        {
            defender.Sections = new[] { new Section("Dosyası hâlâ duruyor", Tone.Warn), new Section("Son 30 gün", Tone.Good), new Section("Daha eski", Tone.Idle) };
            defender.Empty = "Sayfa açılınca okunur…";
            defenderRefresh = Tool("Yenile", LoadDefender);
            defenderOpen = Tool("Windows Güvenliği'nde aç", () => OpenProgram("windowsdefender://threat/", ""));
            AddTab(TabDefender, "Virüs bulguları", defender, defenderRefresh, defenderOpen);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabDefender && defenderList == null && !defenderBusy) LoadDefender(); };
        }

        public bool DefenderLoaded { get { return defenderList != null && !defenderBusy; } }

        void LoadDefender()
        {
            if (defenderBusy) return;
            defenderBusy = true;
            defenderRefresh.Enabled = false;
            List<Threat> got = null;
            string error = null;
            Background(() =>
            {
                try { got = Threats.Read(); Threats.Check(got); }
                catch (ManagementException e) { error = e.Message.Trim(); }
                catch (UnauthorizedAccessException e) { error = e.Message.Trim(); }
                catch (System.Runtime.InteropServices.COMException e) { error = e.Message.Trim(); }
            }, () =>
            {
                defenderBusy = false;
                defenderRefresh.Enabled = true;
                defenderList = got ?? new List<Threat>();
                defenderError = error;
                defender.Empty = error != null ? "Defender kayıtları okunamadı; başka bir antivirüs kullanılıyor olabilir." : "✓ Defender bugüne kadar bir şey yakalamamış.";
                ShowDefender();
            });
        }

        void ShowDefender()
        {
            if (defenderList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Threat t in defenderList)
            {
                int rank = t.Exists ? 0 : (DateTime.Now - t.When).TotalDays <= 30 ? 1 : 2;
                rows.Add(Grid.In(rank, Grid.Row("v|" + t.ThreatId + "|" + t.File, t, t.Name, Threats.Kind(t.Name), Threats.Level(t.Severity), Threats.Did(t), Cell(t.When.Ticks, Day(t.When)), t.File == "" ? "–" : t.File)));
            }
            defender.Show(rows);
            Describe();
        }

        string DefenderText()
        {
            Threat t = defender.Selected as Threat;
            if (t != null)
            {
                string kind = Threats.Kind(t.Name);
                return t.Name + " (" + kind.ToLowerInvariant() + ", önemi " + Threats.Level(t.Severity).ToLowerInvariant() + "): " + Day(t.When) + " yakalandı" + (t.Count > 1 ? " (" + t.Count + " kez)" : "") + ", " + Threats.Did(t).ToLowerInvariant() + "." +
                    (t.File != "" ? "\n" + t.File : "") + (t.Process != "" && t.Process != "Unknown" ? "\nAçan: " + Path.GetFileName(t.Process) : "") +
                    (t.Exists ? "\nDosya hâlâ yerinde. Sen izin vermediysen Windows Güvenliği'nde \"Koruma geçmişi\"nden kaldır ya da dosyayı sil." : "") +
                    (kind == "İstenmeyebilecek program" ? "\nVirüs değil; reklam gösteren, paketli kurulum yapan ya da korsan yazılımla gelen programlar bu sınıfa girer." : "");
            }
            if (defenderBusy || defenderList == null) return "Okunuyor…";
            if (defenderError != null) return "Defender kayıtları okunamadı: " + defenderError;
            int left = defenderList.Count(x => x.Exists), month = defenderList.Count(x => (DateTime.Now - x.When).TotalDays <= 30);
            return defenderList.Count + " bulgu" + (month > 0 ? ", " + month + " tanesi son 30 günde" : "") + "." + (left > 0 ? " " + left + " tanesinin dosyası hâlâ yerinde; seçip bak." : "") +
                "\nBu sayfa yalnızca okur. Bulguyu kaldırmak, karantinadan çıkarmak ya da izin vermek için \"Windows Güvenliği'nde aç\".";
        }

        void DefenderMenu(ContextMenuStrip m, Threat t)
        {
            Item(m, "Bilgiyi kopyala", true, () => Copy(details[tabs.SelectedIndex].Text));
            Item(m, "Tehdit hakkında (Microsoft)", true, () => OpenProgram(Threats.Link(t), ""));
            if (t.Exists) LocationItem(m, t.File);
        }
    }
}
