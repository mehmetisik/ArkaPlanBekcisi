// "Ağdaki cihazlar" sekmesi (2.9): yerel agdaki aygitlar ve kullanicinin verdigi adlar.
// Yalnizca "Ağı tara"ya basinca: yerel agdaki adreslere ARP sorusu, bulunanlara NetBIOS ad sorusu ve modeme ad (DNS PTR) sorusu gider. Internete hicbir sey gitmez.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class Device
    {
        public string Mac = "", Ip = "", Found = "", Name = "";
        public DateTime First, Last;
        public bool Here, Self, Gateway, IsNew;

        public string Shown { get { return Name != "" ? Name : Found != "" ? Found : Self ? Environment.MachineName : Gateway ? "Modem" : "Adsız cihaz"; } }
        /// Telefonlar her aga baska, rastgele bir MAC adresiyle baglanabilir
        public bool RandomMac { get { int b; return Mac.Length >= 2 && int.TryParse(Mac.Substring(0, 2), NumberStyles.HexNumber, null, out b) && (b & 2) != 0; } }

        public string Note
        {
            get
            {
                if (Self) return "Bu bilgisayar";
                if (Gateway) return "Modem / yönlendirici";
                string f = Found.ToLowerInvariant();
                string guess = f.Contains("android") || f.Contains("galaxy") || f.Contains("redmi") || f.Contains("xiaomi") || f.Contains("huawei") ? "Android telefon/tablet"
                    : f.Contains("iphone") ? "iPhone" : f.Contains("ipad") ? "iPad" : f.Contains("macbook") || f.Contains("imac") ? "Mac"
                    : f.StartsWith("desktop-") || f.StartsWith("laptop-") ? "Windows bilgisayar" : f.Contains("tv") || f.Contains("bravia") || f.Contains("tizen") || f.Contains("webos") ? "Televizyon"
                    : f.Contains("printer") || f.Contains("epson") || f.Contains("hp") && f.Contains("jet") || f.Contains("canon") || f.Contains("brother") ? "Yazıcı" : "";
                if (guess == "" && RandomMac) guess = "Rastgele MAC: telefon/tablet olabilir";
                string v = Vendor;
                return guess == "" ? v : v == "" ? guess : guess + " – " + v;
            }
        }

        /// MAC adresinin ilk kismindan uretici (liste exe'nin icinde; rastgele adreste bos)
        public string Vendor { get { return RandomMac ? "" : Vendors.Of(Mac); } }
    }

    /// Gorulen cihazlar ve verilen adlar: cihazlar.txt (MAC, ad, ilk, son, IP, bulunan ad, yeni mi)
    public class DeviceBook
    {
        public readonly string File;
        public readonly List<Device> All = new List<Device>();
        public bool Scanned; // en az bir kez tarandi: sonra gelenler "Yeni" sayilir

        public DeviceBook(string file)
        {
            File = file;
            if (!System.IO.File.Exists(file)) return;
            foreach (string line in System.IO.File.ReadAllLines(file, Encoding.UTF8))
            {
                if (line == "#tarandi") { Scanned = true; continue; }
                string[] p = line.Split('\t');
                if (p.Length < 7 || p[0] == "") continue;
                All.Add(new Device { Mac = p[0], Name = p[1], First = Time(p[2]), Last = Time(p[3]), Ip = p[4], Found = p[5], IsNew = p[6] == "1" });
            }
        }

        static DateTime Time(string s) { DateTime t; return DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }
        static string Clean(string s) { return (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ").Trim(); }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File));
            List<string> lines = new List<string>();
            if (Scanned) lines.Add("#tarandi");
            foreach (Device d in All)
                lines.Add(string.Join("\t", new[] { d.Mac, Clean(d.Name), d.First.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), d.Last.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), d.Ip, Clean(d.Found), d.IsNew ? "1" : "0" }));
            System.IO.File.WriteAllLines(File, lines.ToArray(), Encoding.UTF8);
            Yedek.Save(File);
        }

        public Device Find(string mac) { return All.Find(d => d.Mac.Equals(mac, StringComparison.OrdinalIgnoreCase)); }

        /// Tarama sonucunu deftere isler; defterdeki her cihazin Here durumu yenilenir
        public void Merge(List<Device> seen)
        {
            foreach (Device d in All) d.Here = false;
            foreach (Device s in seen)
            {
                Device d = Find(s.Mac);
                if (d == null) { d = new Device { Mac = s.Mac, First = s.Last, IsNew = Scanned && !s.Self && !s.Gateway }; All.Add(d); }
                d.Ip = s.Ip; d.Last = s.Last; d.Here = true; d.Self = s.Self; d.Gateway = s.Gateway;
                if (s.Found != "") d.Found = s.Found;
            }
            Scanned = true;
        }
    }

    public class LanInfo { public IPAddress Ip, Mask, Gateway; public string Mac = ""; }

    public static class Lan
    {
        // Testler sahtesini koyar
        public static Func<LanInfo> Local = ReadLocal;
        public static Func<IPAddress, string> Probe = Arp;
        public static Func<IPAddress, IPAddress, string> NameOf = Ask;

        static LanInfo ReadLocal()
        {
            NetworkInterface n = Net.Access.Current();
            if (n == null) return null;
            IPInterfaceProperties p = n.GetIPProperties();
            LanInfo i = new LanInfo { Mac = Mac(n.GetPhysicalAddress().GetAddressBytes()) };
            foreach (UnicastIPAddressInformation u in p.UnicastAddresses)
                if (u.Address.AddressFamily == AddressFamily.InterNetwork) { i.Ip = u.Address; i.Mask = u.IPv4Mask; break; }
            foreach (GatewayIPAddressInformation g in p.GatewayAddresses)
                if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) { i.Gateway = g.Address; break; }
            return i.Ip == null || i.Mask == null ? null : i;
        }

        public static string Mac(byte[] b) { return b == null || b.Length < 6 || b.All(x => x == 0) ? "" : string.Join("-", b.Take(6).Select(x => x.ToString("X2")).ToArray()); }

        static uint Num(IPAddress a) { byte[] b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        static IPAddress Ip(uint n) { return new IPAddress(new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n }); }

        /// Taranacak adresler; ag cok buyukse yalnizca kendi /24 bolumumuz
        public static List<IPAddress> Range(LanInfo i)
        {
            uint ip = Num(i.Ip), mask = Num(i.Mask);
            if ((~mask) > 1023) mask = 0xFFFFFF00;
            uint net = ip & mask, last = net | ~mask;
            List<IPAddress> all = new List<IPAddress>();
            for (uint a = net + 1; a < last; a++) all.Add(Ip(a));
            return all;
        }

        /// done: taranan adres sayisi (arayuz okur)
        public static int Done, Total;
        public static bool Stop; // ustteki seritten durdurma

        public static List<Device> Scan()
        {
            LanInfo me = Local();
            if (me == null) return null;
            List<IPAddress> range = Range(me);
            Stop = false;
            Done = 0; Total = range.Count;
            Device[] found = new Device[range.Count];
            int next = -1;
            DateTime now = DateTime.Now;
            Run(Math.Min(48, range.Count), () =>
            {
                for (int k = Interlocked.Increment(ref next); k < range.Count && !Stop; k = Interlocked.Increment(ref next))
                {
                    IPAddress a = range[k];
                    string mac = a.Equals(me.Ip) ? me.Mac : Probe(a);
                    if (mac != "") found[k] = new Device { Mac = mac, Ip = a.ToString(), Last = now, Here = true, Self = a.Equals(me.Ip), Gateway = a.Equals(me.Gateway) };
                    Interlocked.Increment(ref Done);
                }
            });
            List<Device> list = found.Where(d => d != null).ToList();
            next = -1;
            Run(Math.Min(16, list.Count), () =>
            {
                for (int k = Interlocked.Increment(ref next); k < list.Count && !Stop; k = Interlocked.Increment(ref next))
                    list[k].Found = list[k].Self ? Environment.MachineName : NameOf(IPAddress.Parse(list[k].Ip), me.Gateway) ?? "";
            });
            return list;
        }

        static void Run(int count, ThreadStart work)
        {
            List<Thread> all = new List<Thread>();
            for (int i = 0; i < Math.Max(1, count); i++) { Thread t = new Thread(work) { IsBackground = true }; t.Start(); all.Add(t); }
            foreach (Thread t in all) t.Join();
        }

        [DllImport("iphlpapi.dll")] static extern int SendARP(uint dest, uint src, byte[] mac, ref int length);

        /// Bulunamazsa bos; agdaki her IPv4 aygiti ARP'ye yanit verir (ping'i engelleyenler de)
        static string Arp(IPAddress a)
        {
            byte[] mac = new byte[6];
            int len = 6;
            return SendARP(BitConverter.ToUInt32(a.GetAddressBytes(), 0), 0, mac, ref len) == 0 ? Mac(mac) : "";
        }

        /// Once cihazin kendisine (NetBIOS), sonra modeme (DNS) sorulur
        static string Ask(IPAddress a, IPAddress gateway)
        {
            string n = NetBios(a);
            if (n == "" && gateway != null) n = DnsWire.Reverse(a, gateway);
            return n;
        }

        static string NetBios(IPAddress a)
        {
            byte[] q = new byte[50];
            q[0] = 0x4E; q[1] = 0x42; q[5] = 1; // kimlik, bir soru
            q[12] = 0x20; q[13] = (byte)'C'; q[14] = (byte)'K';
            for (int i = 15; i < 45; i++) q[i] = (byte)'A';
            q[46] = 0x00; q[47] = 0x21; q[48] = 0x00; q[49] = 0x01; // NBSTAT, IN
            byte[] r = DnsWire.Exchange(q, new IPEndPoint(a, 137), 600);
            return r == null ? "" : NetBiosName(r);
        }

        /// Dugum durumu yanitindan bilgisayar adi
        public static string NetBiosName(byte[] r)
        {
            if (r.Length < 57 || (r[2] & 0x80) == 0) return "";
            int at = DnsWire.Skip(r, 12);
            if (at < 0 || at + 11 > r.Length) return "";
            at += 10; // tur, sinif, sure, uzunluk
            int count = r[at++];
            for (int i = 0; i < count && at + 18 <= r.Length; i++, at += 18)
            {
                bool group = (r[at + 16] & 0x80) != 0;
                if (r[at + 15] == 0 && !group) return Encoding.ASCII.GetString(r, at, 15).Trim();
            }
            return "";
        }
    }

    /// Kucuk DNS yardimcilari: modeme ad sorusu, yakalanan DNS paketlerini okuma
    public static class DnsWire
    {
        public static byte[] Exchange(byte[] q, IPEndPoint to, int ms)
        {
            try
            {
                using (Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.ReceiveTimeout = ms;
                    s.SendTo(q, to);
                    byte[] r = new byte[1500];
                    EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    int n = s.ReceiveFrom(r, ref from);
                    Array.Resize(ref r, n);
                    return r;
                }
            }
            catch (SocketException) { return null; }
        }

        public static byte[] Query(string name, int type, ushort id)
        {
            List<byte> q = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (string label in name.Split('.')) { q.Add((byte)label.Length); q.AddRange(Encoding.ASCII.GetBytes(label)); }
            q.AddRange(new byte[] { 0, (byte)(type >> 8), (byte)type, 0, 1 });
            return q.ToArray();
        }

        /// Modeme "bu adresin adi ne" diye sorar (DHCP'den gelen cihaz adlari); internete gitmez
        public static string Reverse(IPAddress a, IPAddress gateway)
        {
            byte[] b = a.GetAddressBytes();
            byte[] r = Exchange(Query(b[3] + "." + b[2] + "." + b[1] + "." + b[0] + ".in-addr.arpa", 12, 0x4250), new IPEndPoint(gateway, 53), 600);
            if (r == null) return "";
            foreach (KeyValuePair<int, string> x in Answers(r)) if (x.Key == 12) return Short(x.Value);
            return "";
        }

        /// "telefonum.lan." -> "telefonum"
        public static string Short(string n)
        {
            n = n.TrimEnd('.');
            foreach (string end in new[] { ".lan", ".home", ".local", ".localdomain", ".router", ".domain", ".ev", ".home.arpa", ".fritz.box", ".zyxel", ".huawei" })
                if (n.EndsWith(end, StringComparison.OrdinalIgnoreCase)) return n.Substring(0, n.Length - end.Length);
            return n;
        }

        /// Adi atlar; sonrasinin konumu, bozuksa -1
        public static int Skip(byte[] b, int at)
        {
            while (at < b.Length)
            {
                int n = b[at];
                if (n == 0) return at + 1;
                if ((n & 0xC0) == 0xC0) return at + 2 <= b.Length ? at + 2 : -1;
                at += n + 1;
            }
            return -1;
        }

        /// Sikistirilmis adi okur
        public static string Name(byte[] b, int at)
        {
            StringBuilder s = new StringBuilder();
            for (int jumps = 0; at < b.Length && jumps < 20; )
            {
                int n = b[at];
                if (n == 0) break;
                if ((n & 0xC0) == 0xC0) { if (at + 1 >= b.Length) return null; at = (n & 0x3F) << 8 | b[at + 1]; jumps++; continue; }
                if (at + 1 + n > b.Length) return null;
                if (s.Length > 0) s.Append('.');
                s.Append(Encoding.ASCII.GetString(b, at + 1, n));
                at += n + 1;
                if (s.Length > 255) return null;
            }
            return s.ToString();
        }

        /// Sorulan ad (ilk soru); yoksa null
        public static string Question(byte[] b)
        {
            if (b.Length < 17 || (b[4] << 8 | b[5]) == 0) return null;
            return Name(b, 12);
        }

        /// Yanittaki kayitlar: tur ve deger (A/AAAA icin adres, PTR/CNAME icin ad)
        public static List<KeyValuePair<int, string>> Answers(byte[] b)
        {
            List<KeyValuePair<int, string>> all = new List<KeyValuePair<int, string>>();
            if (b.Length < 12 || (b[2] & 0x80) == 0) return all;
            int qd = b[4] << 8 | b[5], an = b[6] << 8 | b[7], at = 12;
            for (int i = 0; i < qd && at >= 0; i++) { at = Skip(b, at); if (at >= 0) at += 4; }
            for (int i = 0; i < an && at >= 0 && at + 10 <= b.Length; i++)
            {
                at = Skip(b, at);
                if (at < 0 || at + 10 > b.Length) break;
                int type = b[at] << 8 | b[at + 1], len = b[at + 8] << 8 | b[at + 9];
                int data = at + 10;
                if (data + len > b.Length) break;
                if (type == 1 && len == 4) all.Add(new KeyValuePair<int, string>(1, new IPAddress(new[] { b[data], b[data + 1], b[data + 2], b[data + 3] }).ToString()));
                else if (type == 28 && len == 16) { byte[] v6 = new byte[16]; Array.Copy(b, data, v6, 0, 16); all.Add(new KeyValuePair<int, string>(28, new IPAddress(v6).ToString())); }
                else if (type == 12 || type == 5) { string n = Name(b, data); if (n != null) all.Add(new KeyValuePair<int, string>(type, n)); }
                at = data + len;
            }
            return all;
        }
    }

    public partial class MainForm
    {
        readonly Grid devices = new Grid(2, false, "Ad", 210, "Durum", 100, "IP adresi", 120, "MAC adresi", 140, "Bulunan ad", 190, "Ne olabilir", 230, "Son görülme", 125);
        DeviceBook book;
        Button devScan, devName, devKnow, devForget;
        bool devBusy;
        string devResult = "";
        /// Testler ad sorusunu buradan yanitlar
        public static Func<string, string> AnswerText;

        void SetupDevices(string folder)
        {
            book = new DeviceBook(Path.Combine(folder, "cihazlar.txt"));
            devices.Sections = new[] { new Section("Yeni: ilk kez görülen, tanıyor musun?", Tone.Warn), new Section("Şu an ağda", Tone.Good), new Section("Şu an görünmüyor", Tone.Idle) };
            devices.Near("Durum");
            devices.Empty = "\"Ağı tara\"ya bas; ağındaki cihazlar burada görünür.";
            devScan = Tool("Ağı tara", ScanDevices);
            devName = Tool("Ad ver…", () => NameDevice(devices.Selected as Device));
            devKnow = Tool("Tanıyorum", () => KnowDevice(devices.Selected as Device));
            devForget = Tool("Listeden sil", () => ForgetDevice(devices.Selected as Device));
            AddTab(TabDevices, "Ağdaki cihazlar", devices, devScan, devName, devKnow, devForget);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabDevices && !Vendors.Ready) Background(Vendors.Load, ShowDevices); };
        }

        public bool DevicesBusy { get { return devBusy; } }

        void ScanDevices()
        {
            if (devBusy) return;
            devBusy = true;
            devScan.Enabled = false;
            Describe();
            devResult = "";
            System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 400 };
            tick.Tick += delegate { if (Lan.Total > 0) devScan.Text = "Taranıyor… " + Math.Min(Lan.Done, Lan.Total) * 100 / Lan.Total + "%"; };
            tick.Start();
            devScan.Text = "Taranıyor…";
            List<Device> seen = null;
            Background(() => { Vendors.Load(); seen = Lan.Scan(); }, () =>
            {
                tick.Dispose();
                devBusy = false;
                devScan.Enabled = true;
                devScan.Text = "Ağı tara";
                if (seen == null) { devResult = "Ağa bağlı değilsin ya da bağlantı bulunamadı."; Describe(); return; }
                if (Lan.Stop) { devResult = "Tarama yarıda durduruldu; liste değişmedi."; Describe(); return; }
                book.Merge(seen);
                Try(book.Save);
                int fresh = seen.Count(s => { Device d = book.Find(s.Mac); return d != null && d.IsNew; });
                devResult = "✓ " + seen.Count + " cihaz bulundu" + (fresh > 0 ? ", " + fresh + " tanesi yeni." : ".");
                ShowDevices();
                ShowHome();
            });
        }

        void ShowDevices()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Device d in book.All)
            {
                int rank = d.IsNew ? 0 : d.Here ? 1 : 2;
                Badge state = d.IsNew ? new Badge("Yeni", Tone.Warn) : d.Here ? new Badge("Ağda", Tone.Good) : new Badge("Görünmüyor", Tone.Idle);
                string[] ip = d.Ip.Split('.');
                double order = ip.Length == 4 ? ip.Aggregate(0.0, (s, x) => { int v; return s * 256 + (int.TryParse(x, out v) ? v : 0); }) : 0;
                ListViewItem r = Grid.Row(d.Mac, d, d.Shown, state, Cell(order, d.Ip), d.Mac, d.Found == "" ? "–" : d.Found, d.Note, Cell(d.Last.Ticks, d.Last == DateTime.MinValue ? "–" : d.Last.ToString("dd.MM.yyyy HH:mm")));
                if (!d.Here) r.BackColor = Off;
                rows.Add(Grid.In(rank, r));
            }
            devices.Show(rows);
            Describe();
        }

        string DevicesText()
        {
            Device d = devices.Selected as Device;
            devName.Enabled = d != null;
            devKnow.Enabled = d != null && d.IsNew;
            devForget.Enabled = d != null && !d.Self;
            string head = devResult == "" ? "" : devResult + "\n";
            if (d != null)
                return head + d.Shown + " – " + (d.Here ? "şu an ağda, adresi " + d.Ip : "en son " + d.Last.ToString("dd.MM.yyyy HH:mm") + " tarihinde görüldü") + ". MAC: " + d.Mac + (d.Note == "" ? "" : " (" + d.Note + ")") + "." +
                    (d.IsNew ? "\nBu cihaz ilk kez görüldü. Tanıyorsan \"Tanıyorum\"a bas ya da ad ver; tanımıyorsan modemin Wi-Fi şifresini değiştirmeyi düşün." : "\nAd verirsen sonraki taramalarda da bu adla görünür.");
            if (devBusy) return "Ağ taranıyor; birkaç saniye sürer. Bitince yeni bir cihaz varsa \"Durum\" > \"Bugün\"de de yazar. Yalnızca evindeki ağa soru gider, internete bir şey gönderilmez.";
            return head + "Ağına bağlı bilgisayar, telefon, televizyon ve diğer cihazlar. Tanıdıklarına ad ver; sonradan gelen tanımadığın cihazlar \"Yeni\" diye işaretlenir.\nTarama yalnızca düğmeye basınca yapılır; bazı telefonlar uykudayken görünmeyebilir.";
        }

        string AskText(string text, string start)
        {
            if (AnswerText != null) return AnswerText(text);
            return Dialog.Input(this, text, Title, start);
        }

        void NameDevice(Device d)
        {
            if (d == null) return;
            string n = AskText("Bu cihaza bir ad ver (ör. \"Annemin telefonu\"). Boş bırakırsan bulunan ad gösterilir.\n\n" + d.Mac + (d.Ip == "" ? "" : ", " + d.Ip), d.Name);
            if (n == null) return;
            d.Name = n.Replace("\t", " ").Trim();
            if (d.Name != "") d.IsNew = false;
            Try(book.Save);
            ShowDevices();
        }

        void KnowDevice(Device d)
        {
            if (d == null) return;
            d.IsNew = false;
            Try(book.Save);
            ShowDevices();
        }

        void ForgetDevice(Device d)
        {
            if (d == null || d.Self) return;
            if (!Ask(d.Shown + " listeden silinsin mi?" + (d.Name == "" ? "" : " Verdiğin ad da silinir.") + "\n\nAğda yeniden görülürse \"Yeni\" olarak geri gelir.")) return;
            book.All.Remove(d);
            Try(book.Save);
            ShowDevices();
        }

        void DeviceMenu(ContextMenuStrip m, Device d)
        {
            Item(m, "Ad ver…", true, () => NameDevice(d));
            Item(m, "Tanıyorum", d.IsNew, () => KnowDevice(d));
            Line(m);
            Item(m, "IP adresini kopyala", d.Ip != "", () => Copy(d.Ip));
            Item(m, "MAC adresini kopyala", true, () => Copy(d.Mac));
            Line(m);
            Item(m, "Listeden sil", !d.Self, () => ForgetDevice(d));
        }
    }
}
