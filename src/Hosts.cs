// "Gizlilik ve erişim" > "hosts dosyası" (2.11): site adlarini baska adrese yonlendiren satirlar. Yalnizca okur, dosyaya hic yazmaz; son bakilan hali hosts-onceki.txt'de saklanir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class HostLine
    {
        public string Name = "", Address = "", Line = "";
        public int Number;
        public bool IsNew;

        public bool Blocks { get { return Address == "0.0.0.0" || Address.StartsWith("127.") || Address == "::1" || Address == "::"; } }

        static readonly string[] Security = { "microsoft.com", "windowsupdate", "windows.com", "msftncsi", "defender", "smartscreen", "update.microsoft", "avast", "avg.com", "kaspersky", "eset", "malwarebytes", "mcafee", "norton", "symantec", "bitdefender", "virustotal", "trendmicro", "sophos", "avira" };
        static readonly string[] Precious = { "google.", "gmail.", "youtube.", "facebook.", "instagram.", "whatsapp.", "twitter.", "x.com", "apple.", "icloud.", "paypal.", "bank", "garanti", "akbank", "isbank", "ziraat", "yapikredi", "vakif", "halkbank", "qnb", "denizbank", "enpara", "turkiye.gov.tr", "e-devlet", "amazon.", "trendyol", "hepsiburada", "steam", "epicgames", "discord", "outlook.", "live.com", "hotmail.", "office.com", "binance", "btcturk", "paribu" };

        static bool Has(string name, string[] list) { string n = name.ToLowerInvariant(); return list.Any(x => n.Contains(x)); }

        public bool Localhost { get { string n = Name.ToLowerInvariant(); return n == "localhost" || n == "localhost.localdomain" || n.EndsWith(".localhost") || n == Environment.MachineName.ToLowerInvariant(); } }

        /// Bad: sahte siteye yonlendirme ya da guvenlik guncellemesini engelleme olabilir
        public Tone Tone
        {
            get
            {
                if (Localhost) return Tone.Idle;
                if (Blocks) return Has(Name, Security) ? Tone.Bad : Tone.Idle;
                if (Has(Name, Precious) || Has(Name, Security)) return Tone.Bad;
                IPAddress a;
                bool local = IPAddress.TryParse(Address, out a) && (Address.StartsWith("192.168.") || Address.StartsWith("10.") || Address.StartsWith("172."));
                return local ? Tone.Good : Tone.Warn;
            }
        }

        public string Meaning
        {
            get
            {
                if (Localhost) return "Bu bilgisayarın kendisi; normal.";
                if (Blocks && Tone == Tone.Bad) return "Güvenlik ya da Windows güncellemesi sitesi engellenmiş. Zararlı programlar antivirüsün güncellenmesini böyle durdurur; bunu sen yapmadıysan şüphelen.";
                if (Blocks) return "Bu site engellenmiş, açılmaz. Reklam engelleyici ya da sen eklemiş olabilirsin.";
                if (Tone == Tone.Bad) return "Önemli bir site başka bir adrese yönlendirilmiş: sahte siteye gidiyor olabilirsin. Sen eklemediysen tehlikeli.";
                if (Tone == Tone.Good) return "Evindeki ağdaki bir cihaza yönlendirme; genellikle bilerek eklenir.";
                return "Bu ad internetteki başka bir adrese yönlendirilmiş. Sen ya da bir program eklemiş; tanımıyorsan araştır.";
            }
        }
    }

    public static class HostsFile
    {
        /// Testler sahte dosya verir
        public static string Path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");

        public static List<HostLine> Parse(string[] lines)
        {
            List<HostLine> all = new List<HostLine>();
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                int hash = l.IndexOf('#');
                if (hash >= 0) l = l.Substring(0, hash);
                string[] p = l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2) continue;
                for (int j = 1; j < p.Length; j++) all.Add(new HostLine { Address = p[0], Name = p[j], Number = i + 1, Line = lines[i].Trim() });
            }
            return all;
        }

        public static string[] ReadLines()
        {
            return File.Exists(Path) ? File.ReadAllLines(Path) : new string[0];
        }
    }

    public partial class MainForm
    {
        readonly Grid hosts = new Grid(4, false, "Site adı", 250, "Gittiği adres", 140, "Durum", 120, "Ne anlama gelir", 420, "Satır", -60);
        List<HostLine> hostList;
        string hostsSeen;            // hosts-onceki.txt
        Button hostsRefresh, hostsOpen, hostsFolder;
        bool hostsMissing;

        void SetupHosts(string folder)
        {
            hostsSeen = Path.Combine(folder, "hosts-onceki.txt");
            hosts.Sections = new[] { new Section("Şüpheli", Tone.Bad), new Section("Son bakıştan beri eklenen", Tone.Warn), new Section("Yönlendirmeler", Tone.Good), new Section("Engellenen siteler ve normal satırlar", Tone.Idle) };
            hosts.Near("Durum");
            hosts.Empty = "Sayfa açılınca dosya okunur…";
            hostsRefresh = Tool("Yenile", LoadHosts);
            hostsOpen = Tool("Not Defteri'nde aç", () => Try(() => { using (Process.Start("notepad.exe", "\"" + HostsFile.Path + "\"")) { } }));
            hostsFolder = Tool("Dosyanın yerini aç", () => Try(() => { using (Process.Start("explorer.exe", "/select,\"" + HostsFile.Path + "\"")) { } }));
            AddTab(TabHosts, "hosts dosyası", hosts, hostsRefresh, hostsOpen, hostsFolder);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabHosts && hostList == null) LoadHosts(); };
        }

        public int HostsCount { get { return hostList == null ? -1 : hostList.Count; } }

        void LoadHosts()
        {
            string[] lines = new string[0];
            hostsMissing = false;
            try { lines = HostsFile.ReadLines(); hostsMissing = !File.Exists(HostsFile.Path); }
            catch (Exception e) { if (!Expected(e)) throw; hostsMissing = true; }
            hostList = HostsFile.Parse(lines);
            // Onceki bakista olmayan satirlar "yeni"; ilk bakista hepsi eski sayilir
            HashSet<string> before = null;
            try { if (File.Exists(hostsSeen)) before = new HashSet<string>(File.ReadAllLines(hostsSeen), StringComparer.OrdinalIgnoreCase); }
            catch (Exception e) { if (!Expected(e)) throw; }
            if (before != null) foreach (HostLine h in hostList) h.IsNew = !before.Contains(h.Address + " " + h.Name);
            Try(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(hostsSeen));
                File.WriteAllLines(hostsSeen, hostList.Select(h => h.Address + " " + h.Name).ToArray());
            });
            hosts.Empty = hostsMissing ? "hosts dosyası okunamadı." : "hosts dosyasında yönlendirme yok: Windows'un ilk halindeki gibi. Bu iyi.";
            ShowHosts();
        }

        void ShowHosts()
        {
            if (hostList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (HostLine h in hostList)
            {
                Tone t = h.Tone;
                int rank = t == Tone.Bad ? 0 : h.IsNew ? 1 : t == Tone.Idle ? 3 : 2;
                string state = h.Localhost ? "Normal" : h.Blocks ? "Engelli" : "Yönlendirme";
                rows.Add(Grid.In(rank, Grid.Row("h|" + h.Number + "|" + h.Name, h, h.Name, h.Address, new Badge(h.IsNew ? state + ", yeni" : state, h.IsNew && t == Tone.Idle ? Tone.Warn : t), h.Meaning, Cell(h.Number, h.Number.ToString()))));
            }
            hosts.Show(rows);
            Describe();
        }

        string HostsText()
        {
            HostLine h = hosts.Selected as HostLine;
            if (h != null) return h.Name + " → " + h.Address + (h.IsNew ? " (son bakıştan beri eklenmiş)" : "") + ". " + h.Meaning + "\nSatır " + h.Number + ": " + h.Line;
            if (hostList == null) return "Okunuyor…";
            int bad = hostList.Count(x => x.Tone == Tone.Bad), fresh = hostList.Count(x => x.IsNew);
            string s = hostList.Count == 0 ? "" : hostList.Count + " satır" + (bad > 0 ? ", " + bad + " tanesi şüpheli" : "") + (fresh > 0 ? ", " + fresh + " tanesi son bakıştan beri eklenmiş" : "") + ". ";
            return s + "hosts dosyası, site adlarını başka bir adrese yönlendirir; zararlı programlar seni sahte banka sitesine göndermek için burayı değiştirir.\nBu sayfa dosyayı yalnızca okur. Silmek istediğin bir satır varsa Not Defteri'ni yönetici olarak açıp o satırı sil.";
        }
    }
}
