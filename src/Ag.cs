// Ag akisi: programlarin indirme/yukleme miktari (ETW, yonetici ister) ve acik baglantilari (izin istemez)
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace ArkaPlanBekcisi
{
    /// Windows'un cekirdek ag olaylarini dinler. Paket icerigine bakmaz; yalnizca surec numarasi ve boyut okunur.
    public class NetworkMonitor : IDisposable
    {
        /// Bekci Yayinci ayni bilgisayarda acik Bekci'nin oturumunu kapatmasin diye kendi adini kullanir
        public static string Session = "ArkaPlanBekcisiAg";
        static readonly Guid KernelNetwork = new Guid("7DD42A49-5329-4832-8DFD-43D979153A88");

        readonly object gate = new object();
        Dictionary<int, long[]> bytes = new Dictionary<int, long[]>(); // surec -> indirilen, yuklenen
        readonly EventCallback callback;                              // cop toplayici silmesin
        ulong session, trace;
        Thread thread;

        public bool Running { get { return thread != null; } }

        public NetworkMonitor() { callback = OnEvent; }

        /// 0: basladi; 5: yonetici izni yok; digerleri Windows hata numarasi
        public int Start()
        {
            if (Running) return 0;
            IntPtr p = Properties();
            IntPtr name = IntPtr.Zero, log = IntPtr.Zero;
            try
            {
                ControlTrace(0, Session, p, 1); // onceki calismadan kalmis oturum varsa kapat
                FillProperties(p);
                int e = StartTrace(out session, Session, p);
                if (e != 0) return e;
                Guid id = KernelNetwork;
                e = EnableTraceEx2(session, ref id, 1, 4, 0x30, 0, 0, IntPtr.Zero); // IPv4 + IPv6
                if (e != 0) { StopSession(); return e; }

                // EVENT_TRACE_LOGFILEW (x64, 448 bayt)
                name = Marshal.StringToHGlobalUni(Session);
                log = Marshal.AllocHGlobal(448);
                for (int i = 0; i < 448; i += 8) Marshal.WriteInt64(log, i, 0);
                Marshal.WriteIntPtr(log, 8, name);
                Marshal.WriteInt32(log, 28, 0x10000100); // canli + yeni olay bicimi
                Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(callback));
                trace = OpenTrace(log);
                if (trace == ulong.MaxValue) { e = Marshal.GetLastWin32Error(); StopSession(); return e; }
                ulong handle = trace;
                thread = new Thread(() => ProcessTrace(new[] { handle }, 1, IntPtr.Zero, IntPtr.Zero)) { IsBackground = true };
                thread.Start();
                return 0;
            }
            finally
            {
                Marshal.FreeHGlobal(p);
                if (name != IntPtr.Zero) Marshal.FreeHGlobal(name);
                if (log != IntPtr.Zero) Marshal.FreeHGlobal(log);
            }
        }

        public void Stop()
        {
            if (!Running) return;
            StopSession();
            CloseTrace(trace);
            thread.Join(3000);
            thread = null;
            lock (gate) bytes = new Dictionary<int, long[]>();
        }

        public void Dispose() { Stop(); }

        /// Son cagridan bu yana gecen veri
        public Dictionary<int, long[]> Drain()
        {
            lock (gate)
            {
                Dictionary<int, long[]> b = bytes;
                bytes = new Dictionary<int, long[]>();
                return b;
            }
        }

        public static bool SessionExists()
        {
            IntPtr p = Properties();
            try { return ControlTrace(0, Session, p, 0) == 0; }
            finally { Marshal.FreeHGlobal(p); }
        }

        static void StopSession()
        {
            IntPtr p = Properties();
            try { ControlTrace(0, Session, p, 1); }
            finally { Marshal.FreeHGlobal(p); }
        }

        void OnEvent(IntPtr record)
        {
            int id = (ushort)Marshal.ReadInt16(record, 40);
            bool v4 = id == 10 || id == 11 || id == 42 || id == 43, v6 = id == 26 || id == 27 || id == 58 || id == 59;
            if (!v4 && !v6) return;
            int length = (ushort)Marshal.ReadInt16(record, 86);
            IntPtr d = Marshal.ReadIntPtr(record, 96);
            if (length < (v4 ? 16 : 40)) return;
            // Bilgisayarin kendi icindeki trafik internet kullanimi degildir
            if (v4 ? Marshal.ReadInt32(d, 8) == Marshal.ReadInt32(d, 12) || Marshal.ReadByte(d, 8) == 127
                   : Marshal.ReadInt64(d, 8) == Marshal.ReadInt64(d, 24) && Marshal.ReadInt64(d, 16) == Marshal.ReadInt64(d, 32)) return;
            Add(Marshal.ReadInt32(d, 0), (uint)Marshal.ReadInt32(d, 4), id == 11 || id == 43 || id == 27 || id == 59);
        }

        void Add(int pid, long size, bool received)
        {
            lock (gate)
            {
                long[] b;
                if (!bytes.TryGetValue(pid, out b)) bytes[pid] = b = new long[2];
                b[received ? 0 : 1] += size;
            }
        }

        // EVENT_TRACE_PROPERTIES (x64): 120 bayt + oturum adi
        const int PropertySize = 120 + 2 * 1024;
        static IntPtr Properties() { IntPtr p = Marshal.AllocHGlobal(PropertySize); FillProperties(p); return p; }
        static void FillProperties(IntPtr p)
        {
            for (int i = 0; i < PropertySize; i += 8) Marshal.WriteInt64(p, i, 0);
            Marshal.WriteInt32(p, 0, PropertySize);
            Marshal.WriteInt32(p, 40, 1);          // saat: QPC
            Marshal.WriteInt32(p, 44, 0x20000);    // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 64);         // tampon KB
            Marshal.WriteInt32(p, 52, 4);
            Marshal.WriteInt32(p, 56, 32);
            Marshal.WriteInt32(p, 64, 0x100);      // canli, dosyaya yazma
            Marshal.WriteInt32(p, 68, 1);          // saniyede bir gonder
            Marshal.WriteInt32(p, 116, 120);       // adin yeri
        }

        /// TCP baglantilari ve dinlenen TCP/UDP portlari (bilgisayarin kendi icindeki baglantilar haric)
        public static List<Connection> Connections() { return Connections(false); }

        /// inside: bilgisayarin kendi icindeki (127.0.0.1) baglantilar da ("Bağlantılar" sekmesi)
        public static List<Connection> Connections(bool inside)
        {
            List<Connection> all = new List<Connection>();
            ReadTable(all, true, 2, 24, 4, 8, 12, 16, 20, 4, inside);
            ReadTable(all, true, 23, 56, 0, 20, 24, 44, 52, 16, inside);
            ReadTable(all, false, 2, 12, 0, 4, -1, -1, 8, 4, inside);
            ReadTable(all, false, 23, 28, 0, 20, -1, -1, 24, 16, inside);
            return all;
        }

        static uint Table(bool tcp, IntPtr p, ref int size, int family) { return tcp ? GetExtendedTcpTable(p, ref size, false, family, 5, 0) : GetExtendedUdpTable(p, ref size, false, family, 1, 0); }

        // Sayilar satir icindeki bayt konumlaridir
        static void ReadTable(List<Connection> all, bool tcp, int family, int rowSize, int localAt, int localPortAt, int remoteAt, int remotePortAt, int pidAt, int addressSize, bool inside)
        {
            int size = 0;
            Table(tcp, IntPtr.Zero, ref size, family);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                size += 4096;
                IntPtr p = Marshal.AllocHGlobal(size);
                try
                {
                    uint e = Table(tcp, p, ref size, family);
                    if (e == 122) continue; // bu arada buyumus
                    if (e != 0) return;
                    int count = Marshal.ReadInt32(p);
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr row = new IntPtr(p.ToInt64() + 4 + (long)i * rowSize);
                        Connection c = new Connection { Tcp = tcp, Pid = Marshal.ReadInt32(row, pidAt), Local = Address(row, localAt, addressSize), LocalPort = Port(row, localPortAt) };
                        c.State = tcp ? Marshal.ReadInt32(row, family == 2 ? 0 : 48) : Connection.Listening;
                        if (tcp && c.State != Connection.Listening)
                        {
                            c.Remote = Address(row, remoteAt, addressSize);
                            c.RemotePort = Port(row, remotePortAt);
                            if (IPAddress.IsLoopback(c.Remote) && !inside) continue;
                        }
                        all.Add(c);
                    }
                    return;
                }
                finally { Marshal.FreeHGlobal(p); }
            }
        }

        static int Port(IntPtr row, int at) { return Marshal.ReadByte(row, at) << 8 | Marshal.ReadByte(row, at + 1); }

        static IPAddress Address(IntPtr row, int at, int size)
        {
            byte[] a = new byte[size];
            Marshal.Copy(new IntPtr(row.ToInt64() + at), a, 0, size);
            IPAddress ip = new IPAddress(a);
            return ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
        }
        /// Internete cikan ag kartlarinin toplam sayaci: indirilen, yuklenen
        public static long[] Total()
        {
            long[] t = new long[2];
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                try
                {
                    if (n.GetIPProperties().GatewayAddresses.Count == 0) continue;
                    IPInterfaceStatistics s = n.GetIPStatistics();
                    t[0] += s.BytesReceived; t[1] += s.BytesSent;
                }
                catch (NetworkInformationException) { } // kart bu arada cikarilmis
            }
            return t;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void EventCallback(IntPtr record);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTrace(out ulong handle, string name, IntPtr properties);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTrace(ulong handle, string name, IntPtr properties, uint code);
        [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong handle, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "OpenTraceW")] static extern ulong OpenTrace(IntPtr log);
        [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong handle);
        [DllImport("iphlpapi.dll")] static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool sort, int family, int kind, uint reserved);
        [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int kind, uint reserved);
    }

    public class Connection
    {
        public const int Listening = 2, Established = 5;
        public bool Tcp;
        public int Pid, LocalPort, RemotePort, State;
        public IPAddress Local, Remote; // Remote null: dinliyor

        public string Key { get { return (Tcp ? "T" : "U") + Pid + "|" + Local + "|" + LocalPort + "|" + Remote + "|" + RemotePort; } }
        /// Kim ulasabilir (2.37). Dinleyen/UDP: hangi adreste bekledigi; kurulmus baglanti: karsi tarafin yeri
        public const string OnlyHere = "Yalnızca bu bilgisayar", ToAll = "Dışarıya açık", ToHome = "Ev ağıyla bağlı", ToNet = "İnternetle bağlı";
        public string Reach
        {
            get
            {
                if (IPAddress.IsLoopback(Local)) return OnlyHere;
                if (Remote == null) return ToAll;
                if (IPAddress.IsLoopback(Remote) || Remote.Equals(Local)) return OnlyHere;
                return Home(Remote) ? ToHome : ToNet;
            }
        }

        /// Internete cikmayan adresler: ev agi, dogrudan baglanti, coklu yayin
        public static bool Home(IPAddress a)
        {
            byte[] b = a.GetAddressBytes();
            if (b.Length == 16)
            {
                if (!a.IsIPv4MappedToIPv6) return a.IsIPv6LinkLocal || a.IsIPv6Multicast || (b[0] & 0xFE) == 0xFC;
                b = new byte[] { b[12], b[13], b[14], b[15] };
            }
            return b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] >= 224;
        }

        public bool Open { get { return State == Listening && !IPAddress.IsLoopback(Local); } }

        public string StateText
        {
            get
            {
                switch (State)
                {
                    case Listening: return "Dinliyor";
                    case Established: return "Bağlı";
                    case 3: case 4: return "Bağlanıyor";
                    default: return "Kapanıyor";
                }
            }
        }

        /// Portun yaygin kullanimi; kesin bilgi degildir
        public string Service { get { return PortName(Remote == null ? LocalPort : RemotePort); } }

        public static string PortName(int p)
        {
            switch (p)
            {
                case 20: case 21: return "Dosya aktarımı (FTP)";
                case 22: return "Uzak komut satırı (SSH)";
                case 25: case 465: case 587: return "E-posta gönderme";
                case 53: case 853: return "Adres sorgulama (DNS)";
                case 67: case 68: return "Ağ adresi alma (DHCP)";
                case 80: return "Web, şifresiz (HTTP)";
                case 110: case 143: case 993: case 995: return "E-posta alma";
                case 123: return "Saat eşitleme";
                case 135: case 137: case 138: case 139: return "Windows ağ hizmeti";
                case 443: return "Güvenli web (HTTPS)";
                case 445: return "Windows dosya paylaşımı";
                case 500: case 4500: return "VPN";
                case 1900: case 5353: case 5355: return "Ağdaki aygıtları bulma";
                case 3389: return "Windows uzak masaüstü";
                case 3478: return "Sesli/görüntülü görüşme";
                case 5222: return "Mesajlaşma";
                case 5228: return "Google bildirimleri";
                case 8080: case 8443: return "Web (yedek port)";
            }
            if (p >= 6881 && p <= 6889) return "Torrent";
            if (p >= 27015 && p <= 27050) return "Steam";
            return "";
        }
    }

    public class NetRow
    {
        public string Key;
        public ProgramRow Program;   // null: program kapanmis
        public double Down, Up;      // bayt/sn
        public long TotalDown, TotalUp;
        public List<Connection> Connections = new List<Connection>();
        public int Established { get { return Connections.FindAll(c => c.State == Connection.Established).Count; } }

        /// Agdan ulasilabilen TCP portlari
        public List<int> OpenPorts()
        {
            List<int> p = new List<int>();
            foreach (Connection c in Connections) if (c.Tcp && c.Open && !p.Contains(c.LocalPort)) p.Add(c.LocalPort);
            p.Sort();
            return p;
        }
    }

    /// Surec bazindaki veriyi programlara toplar
    public class NetworkTotals
    {
        readonly Dictionary<string, NetRow> rows = new Dictionary<string, NetRow>(StringComparer.OrdinalIgnoreCase);

        public List<NetRow> Update(List<ProgramRow> running, Dictionary<int, long[]> bytes, List<Connection> connections, double seconds)
        {
            foreach (NetRow r in rows.Values) { r.Down = r.Up = 0; r.Connections.Clear(); r.Program = null; }
            Dictionary<int, ProgramRow> owner = new Dictionary<int, ProgramRow>();
            foreach (ProgramRow p in running)
            {
                foreach (int pid in p.Pids) owner[pid] = p;
                NetRow r;
                if (rows.TryGetValue(p.Key, out r)) r.Program = p;
            }
            foreach (KeyValuePair<int, long[]> b in bytes)
            {
                NetRow r = Row(owner, b.Key);
                r.TotalDown += b.Value[0]; r.TotalUp += b.Value[1];
                if (seconds > 0) { r.Down += b.Value[0] / seconds; r.Up += b.Value[1] / seconds; }
            }
            foreach (Connection c in connections)
                if (owner.ContainsKey(c.Pid)) Row(owner, c.Pid).Connections.Add(c);
            List<NetRow> result = new List<NetRow>();
            foreach (NetRow r in rows.Values) if (r.Connections.Count > 0 || r.TotalDown + r.TotalUp > 0) result.Add(r);
            return result;
        }

        NetRow Row(Dictionary<int, ProgramRow> owner, int pid)
        {
            ProgramRow p;
            string key = owner.TryGetValue(pid, out p) ? p.Key : "";
            NetRow r;
            if (!rows.TryGetValue(key, out r)) rows[key] = r = new NetRow { Key = key };
            r.Program = p;
            return r;
        }
    }
}
