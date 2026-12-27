// 2.38: Windows Guvenlik Duvari. "Bağlantılar"da dinleyen programa izin var mi (yalnizca okur), "Dışarıya kapat" (tek kural ekler, geri alinca siler)
// ve Durum > Bugün icin "yeni acilan port" karsilastirmasi. Kullanicinin kendi kurallarina asla dokunulmaz.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    /// Etkin bir "gelen" kurali; yollar kucuk harf, bos: hepsi
    public class WallRule
    {
        public string Name = "", App = "", Service = "", Ports = "*", Remote = "*";
        public int Protocol = 256, Profiles = int.MaxValue;
        public bool Allow = true, Special; // Special: magaza uygulamasina ozel. Hangisine ait oldugunu Windows bu yoldan soylemez
        public string[] Interfaces; // null: butun ag kartlari
    }

    /// Dinleyen porta agdan ulasilabilir mi. Rule: karari veren kural
    public class Verdict
    {
        public const int Unknown = 0, Blocked = 1, Some = 2, HomeOnly = 3, Open = 4;
        public int Kind;
        public string Rule = "";
        public bool Ours;
    }

    /// Guvenlik duvarinin o anki hali
    public class WallState
    {
        /// Bilgisayari aga baglayan kartlarin profili (1 etki alani, 2 ozel, 4 ortak) ve adlari
        public int Profiles = 2;
        public List<string> Cards = new List<string>();
        public int Off, OpenByDefault, Shut; // profil bitleri: kapali; varsayilan izin; hepsini engelle
        public List<WallRule> Rules = new List<WallRule>();
        public Dictionary<int, HashSet<string>> Services = new Dictionary<int, HashSet<string>>();
        public Dictionary<int, string> Files = new Dictionary<int, string>(); // servislerin exe'si: yolu yonetici olmadan okunamayan surecler icin

        public string FileOf(int pid, string known)
        {
            string f;
            if (pid == 4) return "system";
            if (!string.IsNullOrEmpty(known)) return known.ToLowerInvariant();
            return Files.TryGetValue(pid, out f) ? f : "";
        }

        /// file: programin yolu ("" bilinmiyor, "system" Windows cekirdegi)
        public Verdict Judge(Connection c, string file)
        {
            Verdict best = null;
            for (int bit = 1; bit <= 4; bit <<= 1)
            {
                if ((Profiles & bit) == 0) continue;
                Verdict v = One(c, file, bit);
                if (best == null || v.Kind > best.Kind) best = v;
            }
            return best ?? new Verdict();
        }

        Verdict One(Connection c, string file, int bit)
        {
            if ((Off & bit) != 0) return new Verdict { Kind = Verdict.Open, Rule = "Güvenlik duvarı kapalı" };
            if ((Shut & bit) != 0) return new Verdict { Kind = Verdict.Blocked, Rule = "Bütün gelen bağlantılar engelleniyor" };
            Verdict allow = new Verdict { Kind = Verdict.Blocked };
            bool unsure = false;
            foreach (WallRule r in Rules)
            {
                if ((r.Profiles & bit) == 0 || !Fits(r, c)) continue;
                if (r.App != "" && file == "") { unsure |= r.App != "system"; continue; }
                if (r.App != "" && r.App != file) continue;
                HashSet<string> s;
                if (r.Service != "" && !(Services.TryGetValue(c.Pid, out s) && (r.Service == "*" || s.Contains(r.Service)))) continue;
                int scope = r.Remote == "*" ? Verdict.Open : r.Remote == "LocalSubnet" ? Verdict.HomeOnly : Verdict.Some;
                if (r.Special) { unsure |= r.Allow && (file == "" || file.Contains(@"\windowsapps\") || file.Contains(@"\systemapps\")); continue; }
                // Engel izinden ustundur; yalnizca bazi adresleri engelleyen kural karari degistirmez
                if (!r.Allow) { if (scope >= Verdict.HomeOnly) return new Verdict { Kind = Verdict.Blocked, Rule = r.Name, Ours = r.Name.StartsWith(Wall.Mark, StringComparison.Ordinal) }; continue; }
                if (scope > allow.Kind) allow = new Verdict { Kind = scope, Rule = r.Name };
            }
            if (allow.Kind != Verdict.Blocked) return allow;
            if ((OpenByDefault & bit) != 0) return new Verdict { Kind = Verdict.Open, Rule = "Güvenlik duvarı varsayılan olarak izin veriyor" };
            return unsure ? new Verdict() : allow;
        }

        bool Fits(WallRule r, Connection c)
        {
            if (r.Protocol != 256 && r.Protocol != (c.Tcp ? 6 : 17)) return false;
            if (r.Interfaces != null && !r.Interfaces.Any(x => Cards.Contains(x))) return false;
            return PortIn(r.Ports, c.LocalPort);
        }

        /// "80,443,5000-5010", "RPC" (degisken Windows portlari), "RPC-EPMap" (135)
        public static bool PortIn(string list, int port)
        {
            if (string.IsNullOrEmpty(list) || list == "*") return true;
            foreach (string part in list.Split(','))
            {
                string p = part.Trim();
                int a, b, i = p.IndexOf('-');
                if (p == "*" || p == "RPC" && port >= 49152 || p == "RPC-EPMap" && port == 135 || p.StartsWith("IPHTTPS", StringComparison.Ordinal) && port == 443) return true;
                if (int.TryParse(p, out a) && a == port) return true;
                if (i > 0 && int.TryParse(p.Substring(0, i), out a) && int.TryParse(p.Substring(i + 1), out b) && port >= a && port <= b) return true;
            }
            return false;
        }
    }

    /// Guvenlik duvarina erisim; testler gercek kurallara dokunmasin diye degistirilebilir
    public class WallAccess
    {
        static dynamic Policy() { return Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)); }

        public virtual WallState Read()
        {
            WallState s = new WallState();
            dynamic p = Policy();
            for (int bit = 1; bit <= 4; bit <<= 1)
            {
                if (!(bool)p.FirewallEnabled(bit)) s.Off |= bit;
                if ((bool)p.BlockAllInboundTraffic(bit)) s.Shut |= bit;
                if ((int)p.DefaultInboundAction(bit) == 1) s.OpenByDefault |= bit;
            }
            s.Profiles = Networks(s.Cards, (int)p.CurrentProfileTypes);
            HashSet<string> direct = DirectOnly();
            foreach (dynamic r in p.Rules)
            {
                if (!(bool)r.Enabled || (int)r.Direction != 1) continue;
                int protocol = (int)r.Protocol;
                if (protocol != 6 && protocol != 17 && protocol != 256) continue;
                if ((int)r.Action == 1 && (int)r.SecureFlags != 0) continue; // yalnizca kimligi dogrulanmis bilgisayarlara izin: evde ise yaramaz
                if (direct.Contains(Mark(Text(r.Name), Text(r.ApplicationName), Text(r.serviceName), protocol, (int)r.Profiles))) continue;
                object[] cards = r.Interfaces as object[];
                string remotePorts = protocol == 256 ? "*" : Text(r.RemotePorts), remote = Text(r.RemoteAddresses);
                s.Rules.Add(new WallRule
                {
                    Name = Text(r.Name), App = Environment.ExpandEnvironmentVariables(Text(r.ApplicationName)).ToLowerInvariant(), Service = Text(r.serviceName).ToLowerInvariant(),
                    Protocol = protocol, Ports = protocol == 256 ? "*" : Text(r.LocalPorts), Profiles = (int)r.Profiles, Allow = (int)r.Action == 1,
                    Remote = remotePorts != "" && remotePorts != "*" ? "port" : remote == "" ? "*" : remote,
                    Interfaces = cards == null || cards.Length == 0 ? null : cards.Select(x => Convert.ToString(x)).ToArray(),
                    Special = Text(r.LocalAppPackageId) != "" || Text(r.LocalUserOwner) != "" && Text(r.ApplicationName) == "" && Text(r.serviceName) == ""
                });
            }
            System.Runtime.InteropServices.Marshal.ReleaseComObject(p);
            using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT Name, ProcessId, PathName FROM Win32_Service WHERE State='Running'"))
                foreach (ManagementBaseObject o in q.Get())
                    using (o)
                    {
                        int pid = Convert.ToInt32(o["ProcessId"] ?? 0);
                        HashSet<string> names;
                        if (!s.Services.TryGetValue(pid, out names)) s.Services[pid] = names = new HashSet<string>();
                        names.Add(Convert.ToString(o["Name"]).ToLowerInvariant());
                        s.Files[pid] = CommandLine.FileOf(Convert.ToString(o["PathName"]) ?? "").ToLowerInvariant();
                    }
            // Yolu okunamayan Windows surecleri (lsass, wininit...): adlari System32'dekiyle aynidir
            foreach (string name in new[] { "lsass", "wininit", "services", "svchost", "spoolsv" })
                foreach (Process x in Process.GetProcessesByName(name))
                    using (x) if (!s.Files.ContainsKey(x.Id)) s.Files[x.Id] = Path.Combine(Environment.SystemDirectory, name + ".exe").ToLowerInvariant();
            return s;
        }

        static string Mark(string name, string app, string service, int protocol, int profiles)
        {
            return (name + "|" + Environment.ExpandEnvironmentVariables(app) + "|" + service + "|" + protocol + "|" + ((profiles & 7) == 7 ? 7 : profiles & 7)).ToLowerInvariant();
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string source, StringBuilder text, int size, IntPtr reserved);

        /// Yalnizca Wi-Fi Direct gibi ozel baglantilar icin olan izinler ("TTK" alani). FwPolicy2 bu kosulu soylemez, izin herkese acikmis gibi gorunur
        static HashSet<string> DirectOnly()
        {
            HashSet<string> all = new HashSet<string>();
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules"))
                if (k != null)
                    foreach (string id in k.GetValueNames())
                    {
                        string v = k.GetValue(id) as string;
                        if (v == null || !v.Contains("|TTK")) continue;
                        string name = "", app = "", service = "";
                        int protocol = 256, profiles = 0;
                        foreach (string part in v.Split('|'))
                        {
                            int i = part.IndexOf('=');
                            string x = i < 0 ? "" : part.Substring(i + 1);
                            switch (i < 0 ? "" : part.Substring(0, i))
                            {
                                case "Name": name = x; break;
                                case "App": app = x; break;
                                case "Svc": service = x; break;
                                case "Protocol": int.TryParse(x, out protocol); break;
                                case "Profile": profiles |= x == "Domain" ? 1 : x == "Private" ? 2 : 4; break;
                            }
                        }
                        StringBuilder b = new StringBuilder(512);
                        if (name.StartsWith("@", StringComparison.Ordinal) && SHLoadIndirectString(name, b, b.Capacity, IntPtr.Zero) == 0) name = b.ToString();
                        all.Add(Mark(name, app, service, protocol, profiles == 0 ? 7 : profiles));
                    }
            return all;
        }

        static string Text(object o) { return Convert.ToString(o) ?? ""; }

        /// Ag gecidi olan kartlarin profili: sanal kartlarin (Hyper-V) "ortak" profili sonucu bozmasin
        static int Networks(List<string> cards, int fallback)
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                try { if (n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0) cards.Add(n.Name); }
                catch (NetworkInformationException) { }
            int bits = 0;
            try
            {
                using (ManagementObjectSearcher q = new ManagementObjectSearcher(@"root\StandardCimv2", "SELECT InterfaceAlias, NetworkCategory FROM MSFT_NetConnectionProfile"))
                    foreach (ManagementBaseObject o in q.Get())
                        using (o)
                            if (cards.Contains(Convert.ToString(o["InterfaceAlias"]))) { int c = Convert.ToInt32(o["NetworkCategory"]); bits |= c == 0 ? 4 : c == 1 ? 2 : 1; }
            }
            catch (ManagementException) { }
            return bits == 0 ? fallback : bits;
        }

        public virtual void Add(string name, string file)
        {
            dynamic r = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", true));
            r.Name = name;
            r.Description = "Arka Plan Bekçisi ile \"Dışarıya kapat\" denince eklendi. Silinince program eski haline döner.";
            r.ApplicationName = file;
            r.Protocol = 256;
            r.Direction = 1;
            r.Profiles = int.MaxValue;
            r.Action = 0;
            r.Enabled = true;
            Policy().Rules.Add(r);
        }

        public virtual bool Has(string name)
        {
            foreach (dynamic r in Policy().Rules) if ((string)r.Name == name) return true;
            return false;
        }

        public virtual void Remove(string name) { Policy().Rules.Remove(name); }
    }

    public static class Wall
    {
        public const string Mark = "Arka Plan Bekçisi: ", Prefix = "duvar|";
        public static WallAccess Access = new WallAccess();

        /// Yola ozel, benzersiz kural adi: silerken baska kurala dokunulmaz
        static string RuleName(string file)
        {
            using (SHA256 h = SHA256.Create())
                return Mark + Path.GetFileName(file) + " dışarıya kapalı (" + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(file.ToLowerInvariant())), 0, 4).Replace("-", "") + ")";
        }

        static string Id(string file) { return Prefix + file.ToLowerInvariant(); }
        public static bool Ours(string file) { return file != "" && Kept.Get(Id(file)) != null; }

        public static void Close(string file, string name)
        {
            if (Ours(file)) return;
            string rule = RuleName(file);
            Kept.Keep(Id(file), rule + "|" + name.Replace('|', ' ').Replace('\t', ' ')); // once kayit: yarida kalirsa da geri alinabilir
            try { if (!Access.Has(rule)) Access.Add(rule, file); }
            catch { Kept.Drop(Id(file)); throw; }
        }

        public static void Reopen(string file)
        {
            string v = Kept.Get(Id(file));
            if (v == null) return;
            string rule = v.Split('|')[0];
            for (int i = 0; i < 5 && Access.Has(rule); i++) Access.Remove(rule);
            if (Access.Has(rule)) throw new InvalidOperationException("Güvenlik duvarındaki kural silinemedi: " + rule);
            Kept.Drop(Id(file));
        }

        /// null: kapatilabilir; yoksa sebebi
        public static string Refuse(string file, int port)
        {
            if (port == 3389) return "Uzak Masaüstü Windows'un parçası. Kullanmıyorsan \"Gizlilik ve erişim\" > \"Uzaktan erişim\" sayfasından kapatabilirsin.";
            if (file == "system" && (port == 445 || port == 139)) return "Bu, Windows'un dosya paylaşımı. Paylaştığın klasörleri \"Paylaşılan klasörler\" sayfasından kapatabilirsin.";
            if (file == "") return "Programın dosyası okunamadığı için buradan kapatılamıyor.";
            if (file == "system" || file.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant() + "\\", StringComparison.Ordinal)) return "Windows'un parçası olduğu için buradan kapatılmıyor; ağ bağlantısı bozulabilir.";
            return null;
        }
    }

    /// Disariya acik bir port; Key degismeyen kimligi (surum numaralari ve degisken portlar atilir)
    public class OpenPort
    {
        public string Key = "", Name = "", Port = "", File = "";
        public DateTime First;
        public bool New;

        public static string KeyOf(string file, int port) { return Regex.Replace(file.ToLowerInvariant(), "[0-9]+", "#") + "|" + (port >= 49152 ? "*" : port.ToString()); }

        /// Arka planda cagirin. Yalnizca su anki tabloya bakar; duvarin engelledikleri sayilmaz
        public static List<OpenPort> Read()
        {
            WallState w = Wall.Access.Read();
            Dictionary<string, OpenPort> all = new Dictionary<string, OpenPort>();
            foreach (Connection c in Ports.Read())
            {
                if (!c.Tcp || !c.Open) continue;
                string file = w.FileOf(c.Pid, MainForm.PathOfPid(c.Pid));
                if (w.Judge(c, file).Kind == Verdict.Blocked) continue;
                string key = KeyOf(file, c.LocalPort);
                if (all.ContainsKey(key)) continue;
                all[key] = new OpenPort { Key = key, File = file, Name = NameOf(file), Port = c.LocalPort >= 49152 ? "değişken" : c.LocalPort.ToString() };
            }
            return all.Values.ToList();
        }

        static string NameOf(string file)
        {
            if (file == "system") return "Windows çekirdeği";
            if (file == "") return "Bilinmeyen program";
            if (file.EndsWith(@"\svchost.exe", StringComparison.Ordinal)) return "Windows hizmeti";
            try { string d = FileVersionInfo.GetVersionInfo(file).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d.Trim(); }
            catch (IOException) { }
            return Path.GetFileName(file);
        }

        public string Text { get { return Name + " (port " + Port + ")"; } }
    }

    /// Daha once gorulen acik portlar: portlar.txt. Yeni olan, "Gördüm" denene dek yeni kalir
    public class PortBook
    {
        readonly string path;
        readonly Dictionary<string, OpenPort> known = new Dictionary<string, OpenPort>();
        public bool Started; // ilk bakis yapilmis

        public PortBook(string file)
        {
            path = file;
            if (!File.Exists(path)) return;
            Started = true;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                DateTime t;
                if (p.Length == 5 && DateTime.TryParse(p[3], CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) known[p[0]] = new OpenPort { Key = p[0], Name = p[1], Port = p[2], First = t, New = p[4] == "yeni" };
            }
        }

        public List<OpenPort> Fresh { get { return known.Values.Where(x => x.New).OrderBy(x => x.First).ToList(); } }

        public void Update(List<OpenPort> now)
        {
            bool change = !Started;
            foreach (OpenPort o in now)
            {
                if (known.ContainsKey(o.Key)) continue;
                known[o.Key] = new OpenPort { Key = o.Key, Name = o.Name.Replace('\t', ' '), Port = o.Port, First = DateTime.Now, New = Started };
                change = true;
            }
            Started = true;
            if (change) Save();
        }

        /// prefix: yalnizca bu programin portlari ("" hepsi)
        public void Accept(string prefix)
        {
            foreach (OpenPort o in Fresh) if (o.Key.StartsWith(prefix, StringComparison.Ordinal)) o.New = false;
            Save();
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path, known.Values.Select(o => string.Join("\t", o.Key, o.Name, o.Port, o.First.ToString("s", CultureInfo.InvariantCulture), o.New ? "yeni" : "eski")).ToArray(), Encoding.UTF8);
        }
    }

    public partial class MainForm
    {
        WallState wall;
        bool wallBusy, wallAgain;
        DateTime wallRead, wallAsked;
        int wallTurn;
        public static int WallPatience = 20; // saniye: okuma takilirsa (uyku, WMI) yeniden denenir
        PortBook portBook;
        Button portWall;

        public bool WallLoaded { get { return wall != null && !wallBusy; } }

        /// Yalnizca Baglantilar ya da Ag akisi gorunurken, en cok yarim dakikada bir okunur (~0,3 sn, arka planda)
        void LoadWall(bool now)
        {
            if (wallBusy && (DateTime.Now - wallAsked).TotalSeconds < WallPatience) { wallAgain |= now; return; }
            if (!now && !wallBusy && (DateTime.Now - wallRead).TotalSeconds < 30) return;
            wallBusy = true;
            wallAsked = DateTime.Now;
            int turn = ++wallTurn;
            ThreadPool.QueueUserWorkItem(delegate
            {
                WallState got = null;
                try { got = Wall.Access.Read(); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; } // okunamadi: sutun yalnizca adrese bakar
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed || turn != wallTurn) return; // takilip sonradan gelen eski okuma
                        wallBusy = false;
                        wallRead = DateTime.Now;
                        wall = got;
                        if (wallAgain) { wallAgain = false; LoadWall(true); return; }
                        if (tabs.SelectedIndex == TabPorts) PaintPorts();
                        if (tabs.SelectedIndex == TabNetwork) ShowConnections();
                    }));
                }
                catch (InvalidOperationException) { } // pencere kapanmis
            });
        }

        /// null: dinlemiyor, disariya kapali adres ya da duvar okunamadi
        Verdict WallOf(Connection c, string file)
        {
            if (c.Reach != Connection.ToAll) return null;
            if (wall == null) return Wall.Ours((file ?? "").ToLowerInvariant()) ? new Verdict { Kind = Verdict.Blocked, Ours = true } : null;
            return wall.Judge(c, wall.FileOf(c.Pid, file));
        }

        static Badge ReachBadge(Connection c, Verdict v)
        {
            string s = c.Reach;
            if (s != Connection.ToAll) return new Badge(s, s == Connection.OnlyHere ? Tone.Good : Tone.Idle);
            Tone open = c.Tcp ? Tone.Warn : Tone.Idle;
            if (v == null) return new Badge(s, open);
            return v.Kind == Verdict.Blocked ? new Badge(v.Ours ? "Sen kapattın" : "Duvar engelliyor", Tone.Good) : new Badge(v.Kind == Verdict.HomeOnly ? "Ev ağına açık" : v.Kind == Verdict.Some ? "Bazı adreslere açık" : s, open);
        }

        static string ReachText(Connection c, Verdict v)
        {
            switch (c.Reach)
            {
                case Connection.OnlyHere: return "Yalnızca bu bilgisayardaki programlar ulaşabilir; ağdan ya da internetten bağlanılamaz.";
                case Connection.ToHome: return "Karşı taraf evindeki ağda (ya da modemin).";
                case Connection.ToNet: return "Karşı taraf internette.";
            }
            if (v == null) return "Dışarıya açık: aynı ağdaki cihazlar bağlanmayı deneyebilir. Güvenlik duvarı henüz okunmadı ya da okunamadı; izin verip vermediği bilinmiyor.";
            string rule = v.Rule == "" ? "" : " (" + v.Rule + ")";
            switch (v.Kind)
            {
                case Verdict.Blocked: return v.Ours ? "Bu programı buradan dışarıya kapattın: ağdaki cihazlar bağlanamaz. Program çalışmaya ve internete çıkmaya devam eder." : "Program bekliyor ama Windows güvenlik duvarı ağdan gelenleri engelliyor" + (rule == "" ? ": izin veren bir kural yok." : rule + ".");
                case Verdict.HomeOnly: return "Evindeki ağdaki cihazlar bağlanabilir; güvenlik duvarı izin veriyor" + rule + ".";
                case Verdict.Some: return "Güvenlik duvarı yalnızca belirli adreslerden gelenlere izin veriyor" + rule + ".";
                case Verdict.Open: return "Dışarıya açık: aynı ağdaki cihazlar bağlanabilir, güvenlik duvarı izin veriyor" + rule + ". İnternetten gelenleri normalde modem engeller.";
                default: return "Dışarıya açık görünüyor; güvenlik duvarının izin verip vermediği anlaşılamadı.";
            }
        }

        string WallFile(PortRow r) { return r == null || r.C.Reach != Connection.ToAll ? "" : wall != null ? wall.FileOf(r.C.Pid, r.File) : r.File.ToLowerInvariant(); }

        void ToggleWall(PortRow r)
        {
            string file = WallFile(r);
            if (r == null || r.C.Reach != Connection.ToAll) return;
            bool ours = Wall.Ours(file);
            string no = ours ? null : Wall.Refuse(file, r.C.LocalPort);
            if (no != null) { Say(no); return; }
            if (!IsAdmin && !PretendAdmin) { Denied(ours ? "Programı yeniden dışarıya açmak yönetici izni istiyor." : "Programı dışarıya kapatmak yönetici izni istiyor."); return; }
            if (ours)
            {
                if (!Ask("\"" + r.Program + "\" için konan engel kalksın mı?\n\nGüvenlik duvarı eski haline döner.")) return;
                Try(() => Wall.Reopen(file));
            }
            else
            {
                if (!Ask("\"" + r.Program + "\" dışarıya kapatılsın mı?\n\nAğdaki başka cihazlar bu programa bağlanamaz. Program çalışmaya ve internete çıkmaya devam eder.\n\nBu programa telefondan ya da başka bilgisayardan bağlanıyorsan veya onunla oyun kuruyorsan o iş çalışmaz. İstediğin zaman \"Engeli kaldır\" ya da \"Geri al\" ile eski haline döner.")) return;
                Try(() => { Wall.Close(file, r.Program); portBook.Accept(Regex.Replace(file, "[0-9]+", "#") + "|"); });
            }
            // Sonuc hemen yazilsin: yeniden okuma gecikse ya da takilsa da ekran eski kalmasin (2.40)
            if (wall != null)
            {
                wall.Rules.RemoveAll(x => x.App == file && x.Name.StartsWith(Wall.Mark, StringComparison.Ordinal));
                if (Wall.Ours(file)) wall.Rules.Add(new WallRule { Name = Wall.Mark + r.Program, App = file, Allow = false });
            }
            PaintPorts();
            if (ports.SelectedItems.Count > 0) ports.SelectedItems[0].EnsureVisible(); // satir baska bolume gecti, gozden kaybolmasin
            LoadWall(true);
            Describe();
        }

        /// Baglantilar sayfasinin alt yazisi ve dugmesi
        string WallText(PortRow r)
        {
            string file = WallFile(r);
            bool ours = Wall.Ours(file), can = r != null && r.C.Reach == Connection.ToAll && !r.Gone;
            string no = !can || ours ? null : Wall.Refuse(file, r.C.LocalPort);
            Verdict v = can ? WallOf(r.C, r.File) : null;
            portWall.Text = ours ? "Engeli kaldır" : "Dışarıya kapat";
            portWall.Enabled = ours || can && no == null && !(v != null && v.Kind == Verdict.Blocked);
            if (r == null) return "";
            if (ours && v != null && v.Kind != Verdict.Blocked && !wallBusy) return "Bu programa engel koymuştun ama güvenlik duvarında etkin değil (kural silinmiş ya da duvar kapalı olabilir).";
            return ReachText(r.C, v) + (no != null && (v == null || v.Kind != Verdict.Blocked) ? " " + no : "");
        }

        void WallChanges(List<OpenChange> all)
        {
            foreach (KeyValuePair<string, string> k in Kept.Starting(Wall.Prefix))
            {
                string key = k.Key, file = k.Key.Substring(Wall.Prefix.Length);
                string[] p = k.Value.Split('|');
                all.Add(new OpenChange { Id = key, Name = "Ağ › Bağlantılar › " + (p.Length > 1 ? p[1] : Path.GetFileName(file)), Old = "Güvenlik duvarında bu engel yoktu", New = "Dışarıya kapalı", Admin = true, Undo = () => { Wall.Reopen(file); LoadWall(true); }, Still = () => Kept.Get(key) != null });
            }
        }

        /// Durum > Bugün satiri; yalnizca sayfa bakarken okunan tabloya dayanir
        void PortNews(List<HomeItem> all)
        {
            if (homeFacts == null) return;
            if (homeFacts.Ports == null) { all.Add(new HomeItem { Key = "yok|port", Name = "Dışarıya açık portlar", Tone = Tone.Idle, Result = "Bakılamadı", Text = "Windows bu bilgiyi vermedi. \"Yeniden bak\" ile yeniden deneyebilirsin." }); return; }
            List<OpenPort> fresh = portBook.Fresh;
            if (fresh.Count > 0)
                all.Add(new HomeItem { Key = "port|" + string.Join(",", fresh.Select(x => x.Key).ToArray()), Name = "Dışarıya yeni port açan program var", Tone = Tone.Warn, Result = fresh.Count == 1 ? fresh[0].Name : fresh.Count + " port", Advice = "Tanıyor musun, bak", Tab = TabPorts,
                    Text = string.Join(", ", fresh.Take(4).Select(x => x.Text + ", " + x.First.ToString("dd.MM HH:mm")).ToArray()) + (fresh.Count > 4 ? "…" : ".") + "\nAğındaki cihazlar bu programa bağlanabilir. Tanıyorsan \"Gördüm\" de; istemiyorsan \"Bağlantılar\"da seçip \"Dışarıya kapat\"a bas." });
            else
                all.Add(new HomeItem { Key = "port", Name = "Dışarıya açık portlar", Result = "Yeni açılan yok", Tab = TabPorts, Text = homeFacts.Ports.Count == 0 ? "Şu an ağdan ulaşılabilen bir program yok." : "Şu an açık olanlar daha önce de vardı: " + string.Join(", ", homeFacts.Ports.Select(x => x.Name).Distinct().Take(5).ToArray()) + (homeFacts.Ports.Select(x => x.Name).Distinct().Count() > 5 ? "…" : ".") });
        }
    }
}
