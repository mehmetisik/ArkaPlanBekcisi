// "Bağlantılar" sekmesi (2.9): butun TCP/UDP baglantilari ve acik portlar, hangi programin oldugu (CurrPorts gibi).
// Yalnizca sekme acikken iki saniyede bir okunur. Karsi adresin adi Windows'un DNS onbelleginden ve "Ağ trafiği"nde gorulen DNS yanitlarindan gelir: internete soru gitmez.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    /// Adres -> ad. Disariya soru sormaz.
    public static class HostNames
    {
        static readonly Dictionary<string, string> names = new Dictionary<string, string>();
        static DateTime read = DateTime.MinValue;
        static int busy;

        public static string Of(IPAddress a)
        {
            if (a == null) return "";
            if (IPAddress.IsLoopback(a)) return "bu bilgisayar";
            string n;
            lock (names) return names.TryGetValue(a.ToString(), out n) ? n : "";
        }

        public static void Learn(string ip, string name)
        {
            if (string.IsNullOrEmpty(ip) || string.IsNullOrEmpty(name)) return;
            lock (names) names[ip] = name.TrimEnd('.');
        }

        /// Windows'un DNS onbellegi (ipconfig /displaydns): yalnizca okunur, ag'a soru gitmez. En cok on saniyede bir, arka planda.
        public static void RefreshSoon()
        {
            if ((DateTime.Now - read).TotalSeconds < 10 || Interlocked.Exchange(ref busy, 1) == 1) return;
            read = DateTime.Now;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { ReadCache(); }
                catch (EntryPointNotFoundException) { }
                catch (DllNotFoundException) { }
                finally { busy = 0; }
            });
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CacheEntry { public IntPtr Next; public IntPtr Name; public ushort Type; public ushort DataLength; public uint Flags; }

        [DllImport("dnsapi.dll")] static extern bool DnsGetCacheDataTable(out IntPtr table);
        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode, EntryPoint = "DnsQuery_W")] static extern int DnsQuery(string name, ushort type, uint options, IntPtr servers, out IntPtr results, IntPtr reserved);
        [DllImport("dnsapi.dll")] static extern void DnsRecordListFree(IntPtr list, int type);
        [DllImport("dnsapi.dll")] static extern void DnsFree(IntPtr data, int type);

        static void ReadCache()
        {
            IntPtr table;
            if (!DnsGetCacheDataTable(out table)) return;
            List<string> list = new List<string>();
            for (IntPtr p = table; p != IntPtr.Zero; )
            {
                CacheEntry e = (CacheEntry)Marshal.PtrToStructure(p, typeof(CacheEntry));
                string n = Marshal.PtrToStringUni(e.Name);
                if (!string.IsNullOrEmpty(n) && !list.Contains(n)) list.Add(n);
                IntPtr next = e.Next;
                DnsFree(e.Name, 0);
                DnsFree(p, 0);
                p = next;
            }
            foreach (string n in list)
                foreach (ushort type in new ushort[] { 1, 28 })
                {
                    IntPtr r;
                    if (DnsQuery(n, type, 0x10, IntPtr.Zero, out r, IntPtr.Zero) != 0 || r == IntPtr.Zero) continue; // 0x10: yalnizca onbellek, aga gitme
                    try
                    {
                        for (IntPtr x = r; x != IntPtr.Zero; x = Marshal.ReadIntPtr(x))
                        {
                            ushort t = (ushort)Marshal.ReadInt16(x, 16);
                            IntPtr data = new IntPtr(x.ToInt64() + 32);
                            if (t == 1) Learn(new IPAddress((uint)Marshal.ReadInt32(data)).ToString(), n);
                            else if (t == 28) { byte[] v6 = new byte[16]; Marshal.Copy(data, v6, 0, 16); Learn(new IPAddress(v6).ToString(), n); }
                        }
                    }
                    finally { DnsRecordListFree(r, 1); }
                }
        }
    }

    /// Bir satir: baglanti, programi ve ilk gorulme zamani
    public class PortRow
    {
        public Connection C;
        public string Program = "", File = "";
        public DateTime Seen;
        public string Access = ""; // "Erişim" sütununda yazan
        public bool Shut; // guvenlik duvari engelliyor (2.38)
        public bool Gone; // kapandi, bir tur daha kirmizi gorunur
        public string Key { get { return C.Key + "|" + C.State; } }
        public string Kind { get { return (C.Tcp ? "TCP" : "UDP") + (C.Local.AddressFamily == AddressFamily.InterNetworkV6 ? "v6" : ""); } }
        public bool Inside { get { return IPAddress.IsLoopback(C.Local) && (C.Remote == null || IPAddress.IsLoopback(C.Remote)); } }
        /// Bilgisayarin icinde kurulmus baglanti: cok ve onemsiz, kutu isaretlenince gorunur. Dinleyenler hep gorunur (2.37)
        public bool Chatter { get { return Inside && C.Remote != null; } }
        public bool Exposed { get { return C.Tcp && C.State == Connection.Listening && !IPAddress.IsLoopback(C.Local); } }

        public string StateText
        {
            get
            {
                if (!C.Tcp) return "UDP, bekliyor";
                switch (C.State)
                {
                    case 2: return "Dinliyor";
                    case 3: return "Bağlanıyor";
                    case 4: return "Bağlantı geliyor";
                    case 5: return "Bağlı";
                    case 6: case 7: return "Kapanıyor";
                    case 8: return "Karşı taraf kapattı";
                    case 9: case 10: return "Kapanıyor";
                    case 11: return "Kapandı, bekliyor";
                    default: return "Kapalı";
                }
            }
        }

        public string Text
        {
            get
            {
                return Program + " (PID " + C.Pid + ") " + Kind + " " + C.Local + ":" + C.LocalPort + (C.Remote == null ? "" : " → " + C.Remote + ":" + C.RemotePort + (HostNames.Of(C.Remote) == "" ? "" : " (" + HostNames.Of(C.Remote) + ")")) + " – " + StateText + ", " + (Access == "" ? C.Reach : Access).ToLower();
            }
        }
    }

    public static class Ports
    {
        [StructLayout(LayoutKind.Sequential)]
        struct TcpRow { public uint State, LocalAddr, LocalPort, RemoteAddr, RemotePort; }
        [DllImport("iphlpapi.dll")] static extern int SetTcpEntry(ref TcpRow row);

        /// TCP baglantisini keser (yalnizca IPv4, yonetici ister). Basariliysa 0, degilse Windows hata numarasi.
        public static Func<Connection, int> Cut = c =>
        {
            if (!c.Tcp || c.Remote == null || c.Local.AddressFamily != AddressFamily.InterNetwork) return 50;
            TcpRow r = new TcpRow
            {
                State = 12, // silinsin
                LocalAddr = BitConverter.ToUInt32(c.Local.GetAddressBytes(), 0), LocalPort = (uint)((c.LocalPort & 0xFF) << 8 | c.LocalPort >> 8),
                RemoteAddr = BitConverter.ToUInt32(c.Remote.GetAddressBytes(), 0), RemotePort = (uint)((c.RemotePort & 0xFF) << 8 | c.RemotePort >> 8)
            };
            return SetTcpEntry(ref r);
        };

        public static Func<List<Connection>> Read = () => NetworkMonitor.Connections(true);
    }

    public partial class MainForm
    {
        readonly Grid ports = new Grid(0, false, "Program", 160, "PID", -55, "Tür", 55, "Yerel adres", 115, "Yerel port", -75, "Karşı adres", 125, "Karşı ad", 170, "Karşı port", -75, "Durum", 125, "Ne için", 140, "Dosya", 230, "Erişim", 165);
        readonly Dictionary<string, PortRow> portRows = new Dictionary<string, PortRow>();
        Button portCut, portClose, portPause;
        CheckBox portInside;
        bool portPaused, portsReadOnce;

        void SetupPorts()
        {
            ports.Sections = new[] { new Section("Dışarıya açık: ağdaki başka cihazlar bağlanabilir", Tone.Warn), new Section("Bağlantılar ve UDP portları", Tone.Good), new Section("Bekliyor ama güvenlik duvarı engelliyor", Tone.Good), new Section("Yalnızca bu bilgisayarın içinde", Tone.Idle) };
            ports.Near("Durum");
            ports.Near("Erişim");
            ports.Empty = "Bağlantılar okunuyor…";
            portCut = Tool("Bağlantıyı kes", () => CutConnection(ports.Selected as PortRow));
            portClose = Tool("Programı kapat", () => { PortRow r = ports.Selected as PortRow; if (r != null) CloseProgram(running.Find(x => x.Pids.Contains(r.C.Pid))); });
            portPause = Tool("Yenilemeyi durdur", () => { portPaused = !portPaused; portPause.Text = portPaused ? "Yenilemeyi sürdür" : "Yenilemeyi durdur"; if (!portPaused) ShowPorts(); Describe(); });
            portInside = new CheckBox { Text = "İç bağlantılar da", AutoSize = true, Margin = new Padding(8, 8, 3, 3) };
            portInside.CheckedChanged += delegate { ShowPorts(); };
            portWall = Tool("Dışarıya kapat", () => ToggleWall(ports.Selected as PortRow));
            AddTab(TabPorts, "Bağlantılar", ports, portCut, portClose, portWall, portPause);
            portPause.Parent.Controls.Add(portInside);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabPorts) ShowPorts(); };
        }

        public bool PortsRead { get { return portsReadOnce; } }

        /// Olcum zamanlayicisi da cagirir; sekme gorunmuyorsa bir sey yapmaz
        void ShowPorts()
        {
            if (tabs.SelectedIndex != TabPorts || portPaused) return;
            ReadPorts();
        }

        void ReadPorts()
        {
            HostNames.RefreshSoon();
            LoadWall(false);
            List<Connection> now;
            try { now = Ports.Read(); }
            catch (Exception e) { if (!Expected(e)) throw; return; }
            portsReadOnce = true;
            DateTime t = DateTime.Now;
            bool first = portRows.Count == 0;
            HashSet<string> alive = new HashSet<string>();
            foreach (Connection c in now)
            {
                PortRow r = new PortRow { C = c, Seen = first ? DateTime.MinValue : t };
                alive.Add(r.Key);
                PortRow old;
                if (portRows.TryGetValue(r.Key, out old)) { old.C = c; old.Gone = false; continue; }
                ProgramRow p = running.Find(x => x.Pids.Contains(c.Pid));
                r.Program = c.Pid == 0 ? "Windows (kapanan bağlantı)" : c.Pid == 4 ? "Windows çekirdeği (System)" : p == null ? "PID " + c.Pid : NameOf(p).Split('(')[0].Trim();
                r.File = p == null || p.Path == null ? "" : p.Path;
                portRows[r.Key] = r;
            }
            // Kapananlar bir tur kirmizi kalir, sonra silinir
            foreach (string k in portRows.Keys.ToList())
            {
                if (alive.Contains(k)) continue;
                if (portRows[k].Gone) portRows.Remove(k);
                else portRows[k].Gone = true;
            }
            PaintPorts();
        }

        /// Okunmus satirlari yazar; yenileme durdurulmusken guvenlik duvari sutunu icin de cagrilir (2.40)
        void PaintPorts()
        {
            DateTime t = DateTime.Now;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (PortRow r in portRows.Values)
            {
                if (r.Chatter && !portInside.Checked) continue;
                Connection c = r.C;
                Verdict v = WallOf(c, r.File);
                r.Shut = v != null && v.Kind == Verdict.Blocked;
                Badge badge = ReachBadge(c, v);
                r.Access = badge.Text;
                ListViewItem row = Grid.Row(r.Key, r, r.Program, Cell(c.Pid, c.Pid.ToString()), r.Kind, c.Local.ToString(), Cell(c.LocalPort, c.LocalPort.ToString()),
                    c.Remote == null ? "–" : c.Remote.ToString(), c.Remote == null ? "" : HostNames.Of(c.Remote), c.Remote == null ? Cell(-1, "–") : Cell(c.RemotePort, c.RemotePort.ToString()),
                    r.StateText, Connection.PortName(c.Remote == null ? c.LocalPort : c.RemotePort), r.File, badge);
                if (r.Gone) row.BackColor = Heavy;
                else if (r.Seen != DateTime.MinValue && (t - r.Seen).TotalSeconds < 5) row.BackColor = Busy;
                rows.Add(Grid.In(r.Exposed ? r.Shut ? 2 : 0 : r.Inside ? 3 : 1, row));
            }
            ports.Show(rows);
            ports.Empty = "Bağlantı yok.";
            Describe();
        }

        void CutConnection(PortRow r)
        {
            if (r == null) return;
            if (!r.C.Tcp || r.C.Remote == null) { Say("Yalnızca kurulmuş TCP bağlantıları kesilebilir. Dinleyen portu kapatmak için programı kapat."); return; }
            if (r.C.Local.AddressFamily != AddressFamily.InterNetwork) { Say("Windows IPv6 bağlantılarını kesmeye izin vermiyor. Programı kapatabilirsin."); return; }
            if (!Ask(r.Program + " programının " + r.C.Remote + (HostNames.Of(r.C.Remote) == "" ? "" : " (" + HostNames.Of(r.C.Remote) + ")") + " ile bağlantısı kesilsin mi?\n\nProgram kapanmaz; çoğu program kısa süre sonra yeniden bağlanır.")) return;
            int e = Ports.Cut(r.C);
            if (e == 0) { Note("Ağ › Bağlantı kesildi › " + r.Program, r.C.Remote + (HostNames.Of(r.C.Remote) == "" ? "" : " (" + HostNames.Of(r.C.Remote) + ")") + ". Program istediğinde yeniden bağlanır."); ShowPorts(); return; }
            if (e == 5 || e == 317) Denied("Bağlantıyı kesmek yönetici izni istiyor.");
            else Say("Bağlantı kesilemedi (Windows hata numarası " + e + "). Bu arada kendiliğinden kapanmış olabilir.");
        }

        string PortsText()
        {
            PortRow r = ports.Selected as PortRow;
            ProgramRow p = r == null ? null : running.Find(x => x.Pids.Contains(r.C.Pid));
            portCut.Enabled = r != null && r.C.Tcp && r.C.Remote != null && !r.Gone;
            portClose.Enabled = p != null && Closer.Refuse(p, InfoOf(p)) == null;
            string reach = WallText(r);
            string paused = portPaused ? "Yenileme durduruldu. " : "";
            if (r != null)
                return paused + r.Text + (r.File == "" ? "" : "\n" + r.File) + "\n" + reach;
            int open = portRows.Values.Count(x => x.Exposed && !x.Shut), est = portRows.Values.Count(x => x.C.State == Connection.Established && !x.Inside);
            return paused + est + " kurulmuş bağlantı, " + open + " dışarıya açık TCP portu. Yeni bağlantılar mavi, kapananlar kırmızı görünür.\nKarşı ad Windows'un bildiği adlardan gelir; buradan internete soru gitmez. Bağlantı kesmek yönetici izni ister.";
        }

        void PortMenu(ContextMenuStrip m, PortRow r)
        {
            Item(m, "Bağlantıyı kes", portCut.Enabled, () => CutConnection(r));
            Item(m, portWall.Text, portWall.Enabled, () => ToggleWall(r));
            Line(m);
            Item(m, "Satırı kopyala", true, () => Copy(r.Text));
            Item(m, "Karşı adresi kopyala", r.C.Remote != null, () => Copy(r.C.Remote.ToString()));
            Item(m, "Bütün listeyi kopyala", true, () => Copy(string.Join("\r\n", portRows.Values.Where(x => !x.Chatter || portInside.Checked).Select(x => x.Text).ToArray())));
            ProgramRow p = running.Find(x => x.Pids.Contains(r.C.Pid));
            if (p != null) { Line(m); ProgramMenu(m, p); }
        }
    }
}
