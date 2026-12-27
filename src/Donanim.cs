// Uzak durum (2.24): takili aygitlar ve sarjlari, disk dolulugu ve sagligi, ping ve paket kaybi.
// Bekci Yayinci kullanir (yalnizca izleyici bagliyken); yalnizca okur. MainForm'a bagimli degildir: yayinci ayrica derlenir (DERLE.bat).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    // ---- Mesajlar (JSON, RemoteSample icinde) ----
    public class RemoteDevice
    {
        public string Kimlik { get; set; }
        public string Ad { get; set; }
        public string Tur { get; set; }
        public bool Bluetooth { get; set; }
        public bool Bagli { get; set; }
        public int Sarj { get; set; }       // yuzde; -1: aygit bildirmiyor
        public int Kaba { get; set; }       // Xbox kolu: 0 bos, 1 az, 2 orta, 3 dolu; -1: yok
        public bool Kablolu { get; set; }   // Xbox kolu kabloyla bagli
        public int Prizde { get; set; }     // bilgisayarin bataryasi: 1 prizde, 0 bataryada; -1: ilgisiz
        public RemoteDevice() { Kimlik = Ad = Tur = ""; Sarj = Kaba = Prizde = -1; Bagli = true; }
    }

    public class RemoteVolume
    {
        public string Harf { get; set; }
        public string Ad { get; set; }
        public bool Cikarilabilir { get; set; }
        public long Bos { get; set; }
        public long Toplam { get; set; }
    }

    public class RemoteHealth
    {
        public string Ad { get; set; }
        public string Tur { get; set; }
        public string Harfler { get; set; }
        public long Boyut { get; set; }
        public int Saglik { get; set; }     // 0 iyi, 1 uyari, 2 sorunlu, -1 bilinmiyor
        public int Yipranma { get; set; }   // yuzde, -1 okunamadi (yonetici ister)
        public int Sicaklik { get; set; }   // derece, -1 okunamadi
        public long Hata { get; set; }      // duzeltilemeyen, -1 okunamadi
        public RemoteHealth() { Ad = Tur = Harfler = ""; Saglik = Yipranma = Sicaklik = -1; Hata = -1; }
    }

    public class RemotePing
    {
        public string Ad { get; set; }
        public string Adres { get; set; }
        public int Sayi { get; set; }       // son olcumlerin sayisi
        public int Kayip { get; set; }      // bunlardan yanitsiz kalan
        public int Son { get; set; }        // ms; -1: yanit yok
        public double Ortalama { get; set; }
        public int EnAz { get; set; }
        public int EnCok { get; set; }
        public double Oynama { get; set; }  // art arda iki yanit arasindaki ortalama fark
        public bool HicYanit { get; set; }  // bu adres bu izlemede hic yanit vermedi
    }

    /// Bir adresin son iki dakikasi (saniyede bir olcum)
    public class PingStats
    {
        public const int Keep = 120;
        readonly Queue<int> last = new Queue<int>();
        bool answered;
        public readonly string Name, Address;
        public PingStats(string name, string address) { Name = name; Address = address; }

        /// ms; yanit yoksa -1
        public void Add(int ms)
        {
            lock (last)
            {
                last.Enqueue(ms);
                if (ms >= 0) answered = true;
                while (last.Count > Keep) last.Dequeue();
            }
        }

        public RemotePing Report()
        {
            int[] all;
            lock (last) all = last.ToArray();
            RemotePing r = new RemotePing { Ad = Name, Adres = Address, Sayi = all.Length, Kayip = all.Count(x => x < 0), Son = all.Length == 0 ? -1 : all[all.Length - 1], EnAz = -1, EnCok = -1, HicYanit = !answered };
            int[] ok = all.Where(x => x >= 0).ToArray();
            if (ok.Length == 0) return r;
            r.Ortalama = Math.Round(ok.Average(), 1);
            r.EnAz = ok.Min(); r.EnCok = ok.Max();
            double jump = 0;
            for (int i = 1; i < ok.Length; i++) jump += Math.Abs(ok[i] - ok[i - 1]);
            r.Oynama = ok.Length < 2 ? 0 : Math.Round(jump / (ok.Length - 1), 1);
            return r;
        }
    }

    /// Yavas okumalar kendi is parcaciginda: oyunu ve olcumu bekletmesin
    public class HardwareWatch : IDisposable
    {
        public const string Internet = "1.1.1.1";
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Timer pinger;
        volatile bool stop, devicesDirty = true;
        bool wantInternet;
        volatile List<RemoteDevice> devices;
        volatile List<RemoteVolume> volumes;
        volatile List<RemoteHealth> health;
        volatile PingStats modem, internet;
        int turn, pinging;

        public HardwareWatch()
        {
            new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Donanim" }.Start();
            pinger = new Timer(delegate { PingAll(); }, null, 500, 1000);
        }

        /// Bir aygit takildi ya da cikarildi (WM_DEVICECHANGE)
        public void DevicesChanged() { devicesDirty = true; wake.Set(); }

        /// Internete ping yalnizca izleyici isterse gider
        public void WantInternet(bool on)
        {
            if (on == wantInternet) return;
            wantInternet = on;
            internet = on ? new PingStats("İnternet", Internet) : null;
        }

        public void Fill(RemoteSample s)
        {
            s.Aygitlar = devices;
            s.Birimler = volumes;
            s.Saglik = health;
            PingStats m = modem, i = internet;
            s.Pingler = new List<RemotePing>();
            if (m != null) s.Pingler.Add(m.Report());
            if (i != null) s.Pingler.Add(i.Report());
        }

        void Loop()
        {
            DateTime nextDevices = DateTime.MinValue, nextVolumes = DateTime.MinValue, nextHealth = DateTime.MinValue;
            while (!stop)
            {
                DateTime now = DateTime.UtcNow;
                if (devicesDirty && devices != null) { if (wake.WaitOne(1500)) continue; } // Windows takilan aygiti parca parca bildirir: durulmasini bekle
                if (stop) return;
                if (devicesDirty || now >= nextDevices)
                {
                    if (devicesDirty) nextVolumes = nextHealth = DateTime.MinValue; // USB disk de olabilir
                    devicesDirty = false;
                    devices = Devices.Read();
                    nextDevices = now.AddSeconds(60);
                }
                if (now >= nextVolumes) { volumes = Drives.Volumes(); nextVolumes = now.AddSeconds(30); }
                if (now >= nextHealth) { health = Drives.Health(); nextHealth = now.AddMinutes(10); }
                wake.WaitOne(5000);
            }
        }

        void PingAll()
        {
            if (stop) return;
            if (turn++ % 30 == 0)
            {
                string g = Gateway();
                PingStats old = modem;
                if (g == null) modem = null;
                else if (old == null || old.Address != g) modem = new PingStats("Modem", g);
            }
            One(modem);
            One(internet);
        }

        void One(PingStats p)
        {
            if (p == null) return;
            if (Interlocked.Increment(ref pinging) > 8) { Interlocked.Decrement(ref pinging); return; }
            Ping ping = new Ping();
            ping.PingCompleted += (o, e) =>
            {
                // Yanit yok, ulasilamaz ya da hata: hepsi kayip
                p.Add(e.Error == null && !e.Cancelled && e.Reply != null && e.Reply.Status == IPStatus.Success ? (int)e.Reply.RoundtripTime : -1);
                Interlocked.Decrement(ref pinging);
                ping.Dispose();
            };
            try { ping.SendAsync(p.Address, 1000, null); }
            catch (PingException) { p.Add(-1); Interlocked.Decrement(ref pinging); ping.Dispose(); }
            catch (InvalidOperationException) { p.Add(-1); Interlocked.Decrement(ref pinging); ping.Dispose(); }
        }

        /// Internete cikan kartin ag gecidi (paket gondermez, yalnizca yonlendirme tablosuna bakar)
        public static string Gateway()
        {
            uint index;
            bool known = GetBestInterface(BitConverter.ToUInt32(IPAddress.Parse(Internet).GetAddressBytes(), 0), out index) == 0;
            try
            {
                foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties p = n.GetIPProperties();
                    IPAddress g = p.GatewayAddresses.Select(x => x.Address).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
                    if (g == null || known && p.GetIPv4Properties().Index != index) continue;
                    return g.ToString();
                }
            }
            catch (NetworkInformationException) { }
            return null;
        }

        public void Dispose()
        {
            stop = true;
            pinger.Dispose();
            wake.Set();
        }

        [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint address, out uint index);
    }

    // ---- Diskler ----
    public static class Drives
    {
        /// Ag suruculerine bakilmaz: uyuyan bir ag diski dakikalarca bekletebilir
        public static List<RemoteVolume> Volumes()
        {
            List<RemoteVolume> all = new List<RemoteVolume>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
                try
                {
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable || !d.IsReady) continue;
                    all.Add(new RemoteVolume { Harf = d.Name.TrimEnd('\\'), Ad = d.VolumeLabel, Cikarilabilir = d.DriveType == DriveType.Removable, Bos = d.TotalFreeSpace, Toplam = d.TotalSize });
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            return all;
        }

        public static List<RemoteHealth> Health()
        {
            Dictionary<string, RemoteHealth> all = new Dictionary<string, RemoteHealth>();
            Each("SELECT DeviceId, FriendlyName, MediaType, BusType, Size, HealthStatus FROM MSFT_PhysicalDisk", o =>
            {
                long media = N(o, "MediaType"), bus = N(o, "BusType"), h = N(o, "HealthStatus");
                string via = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : bus == 12 ? "SD kart" : "";
                all[Convert.ToString(o["DeviceId"])] = new RemoteHealth
                {
                    Ad = Convert.ToString(o["FriendlyName"]).Trim(), Tur = ((media == 4 ? "SSD" : media == 3 ? "HDD" : "Disk") + " " + via).Trim(),
                    Boyut = N(o, "Size"), Saglik = h >= 0 && h <= 2 ? (int)h : -1
                };
            });
            Each("SELECT DiskNumber, DriveLetter FROM MSFT_Partition", o =>
            {
                RemoteHealth d;
                long letter = o["DriveLetter"] is char ? (char)o["DriveLetter"] : N(o, "DriveLetter");
                if (letter < 'A' || letter > 'Z' || !all.TryGetValue(Convert.ToString(o["DiskNumber"]), out d)) return;
                d.Harfler += (d.Harfler == "" ? "" : ", ") + (char)letter + ":";
            });
            // Yalnizca yoneticiye verilir; bazi USB diskler hic vermez
            Each("SELECT * FROM MSFT_StorageReliabilityCounter", o =>
            {
                RemoteHealth d;
                if (!all.TryGetValue(Convert.ToString(o["DeviceId"]), out d)) return;
                d.Yipranma = (int)N(o, "Wear");
                long t = N(o, "Temperature");
                d.Sicaklik = t > 0 ? (int)t : -1; // 0: aygit bildirmiyor
                long r = N(o, "ReadErrorsUncorrected"), w = N(o, "WriteErrorsUncorrected");
                d.Hata = r < 0 && w < 0 ? -1 : Math.Max(0, r) + Math.Max(0, w);
            });
            return all.Values.ToList();
        }

        static void Each(string query, Action<ManagementBaseObject> a)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", query))
                using (ManagementObjectCollection c = s.Get())
                    foreach (ManagementBaseObject o in c) using (o) a(o);
            }
            catch (ManagementException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
        }

        static long N(ManagementBaseObject o, string name)
        {
            try { object v = o[name]; return v == null ? -1 : Convert.ToInt64(v); }
            catch (ManagementException) { return -1; }
            catch (InvalidCastException) { return -1; }
            catch (OverflowException) { return -1; }
        }
    }

    // ---- Aygitlar ----
    /// Windows bir aygiti bir cok parcaya boler (orn. fare: USB + HID + fare). Ayni kabin (ContainerId) parcalari tek satir olur.
    public static class Devices
    {
        public class Node
        {
            public string Id = "", Class = "", Name = "", BusName = "", Service = "", Hardware = "";
            public Guid Container;
            public int Battery = -1;
            public bool? Connected;
        }

        static readonly Guid Inside = new Guid("00000000-0000-0000-ffff-ffffffffffff"); // bilgisayarin kendi parcalari

        public static List<RemoteDevice> Read()
        {
            List<RemoteDevice> all = Group(Nodes());
            Pads(all);
            SYSTEM_POWER_STATUS p;
            if (GetSystemPowerStatus(out p) && p.Flag != 255 && (p.Flag & 128) == 0)
                all.Insert(0, new RemoteDevice { Kimlik = "batarya", Ad = "Bilgisayarın bataryası", Tur = "Batarya", Sarj = p.Percent <= 100 ? p.Percent : -1, Prizde = p.Line == 1 ? 1 : p.Line == 0 ? 0 : -1 });
            return all;
        }

        static bool Has(IEnumerable<Node> nodes, string cls) { return nodes.Any(n => n.Class.Equals(cls, StringComparison.OrdinalIgnoreCase)); }
        static bool From(Node n, string bus) { return n.Id.StartsWith(bus, StringComparison.OrdinalIgnoreCase); }

        static bool Root(Node n) { return From(n, @"BTHENUM\DEV_") || From(n, @"BTHLE\DEV_"); }

        public static List<RemoteDevice> Group(List<Node> nodes)
        {
            List<RemoteDevice> all = new List<RemoteDevice>();
            foreach (IGrouping<Guid, Node> g in nodes.Where(n => n.Container != Guid.Empty).GroupBy(n => n.Container))
            {
                List<Node> own = g.ToList();
                if (g.Key == Inside)
                {
                    // Dizustunun kendi ekrani, kamerasi: digerleri aygit sayilmaz
                    foreach (Node n in own.Where(x => x.Class.Equals("Monitor", StringComparison.OrdinalIgnoreCase) || x.Class.Equals("Camera", StringComparison.OrdinalIgnoreCase)))
                        all.Add(new RemoteDevice { Kimlik = n.Id, Ad = n.Name, Tur = n.Class.Equals("Monitor", StringComparison.OrdinalIgnoreCase) ? "Monitör" : "Kamera" });
                    continue;
                }
                Node head = own.FirstOrDefault(Root);
                bool blue = head != null;
                Node usb = own.Where(n => From(n, @"USB\VID_")).OrderBy(n => n.Id.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0).FirstOrDefault();
                bool hub = usb != null && own.All(n => n.Service.StartsWith("usbhub", StringComparison.OrdinalIgnoreCase));
                string kind = Kind(own, blue);
                if (kind == null && (usb == null || hub)) continue;
                Node named = head ?? usb ?? own.FirstOrDefault(n => n.Class.Equals("Monitor", StringComparison.OrdinalIgnoreCase)) ?? own[0];
                Node disk = own.FirstOrDefault(n => n.Class.Equals("DiskDrive", StringComparison.OrdinalIgnoreCase));
                string name = blue ? head.Name : disk != null && disk.Name != "" ? disk.Name : usb != null && usb.BusName != "" ? usb.BusName : named.Name;
                RemoteDevice d = new RemoteDevice { Kimlik = g.Key.ToString(), Ad = name == "" ? "Adsız aygıt" : name, Tur = kind ?? "USB aygıtı", Bluetooth = blue };
                // Bagli olmayan Bluetooth aygitinin son sarji Windows'ta kalir: eski bilgi gosterilmesin
                if (blue) d.Bagli = own.Any(n => Root(n) && n.Connected == true);
                // Kulakliklar sarjini "Hands-Free" parcasina yazar; Windows hizmet parcalarini aygit bagliyken de "bagli degil"
                // gosterir: baglantiya yalnizca aygitin kendi parcasinda bakilir (2.28)
                if (d.Bagli) d.Sarj = own.Where(n => n.Battery >= 0 && n.Battery <= 100 && (n.Connected != false || !Root(n))).Select(n => n.Battery).DefaultIfEmpty(-1).Max();
                all.Add(d);
            }
            return all;
        }

        static string Kind(List<Node> own, bool blue)
        {
            bool mouse = Has(own, "Mouse"), keys = Has(own, "Keyboard");
            if (own.Any(n => n.Hardware.IndexOf("HID_DEVICE_SYSTEM_GAME", StringComparison.OrdinalIgnoreCase) >= 0) || Has(own, "XnaComposite") || Has(own, "XboxComposite")) return "Oyun kolu";
            if (Has(own, "AudioEndpoint") || Has(own, "MEDIA")) return Has(own, "Monitor") ? "Monitör" : Has(own, "Camera") || Has(own, "Image") ? "Kamera" : "Ses aygıtı";
            if (mouse && keys) return "Klavye / fare";
            if (mouse) return "Fare";
            if (keys) return "Klavye";
            if (Has(own, "Monitor")) return "Monitör";
            if (Has(own, "Camera") || Has(own, "Image")) return "Kamera";
            if (Has(own, "DiskDrive")) return own.Any(n => From(n, "USB")) ? "USB bellek / disk" : null; // ic diskler asagida ayrica
            if (Has(own, "WPD")) return "Telefon / kamera";
            if (Has(own, "Printer")) return own.Any(n => From(n, "USB")) ? "Yazıcı" : null;     // sanal yazicilar aygit degil
            if (blue) return "Bluetooth aygıtı";
            if (own.Any(n => From(n, @"USB\") && n.Class.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase))) return "Bluetooth alıcısı";
            if (own.Any(n => From(n, @"USB\") && n.Class.Equals("Net", StringComparison.OrdinalIgnoreCase))) return "Ağ kartı";
            return null;
        }

        /// Xbox uyumlu kollar sarjini yuzde olarak degil, dort basamakla verir
        static void Pads(List<RemoteDevice> all)
        {
            List<RemoteDevice> pads = new List<RemoteDevice>();
            try
            {
                for (uint i = 0; i < 4; i++)
                {
                    XINPUT_BATTERY b;
                    if (XInputGetBatteryInformation(i, 0, out b) != 0 || b.Type == 0) continue;
                    pads.Add(new RemoteDevice { Kimlik = "xbox" + i, Ad = "Oyun kolu " + (i + 1) + " (Xbox uyumlu)", Tur = "Oyun kolu", Kablolu = b.Type == 1, Kaba = b.Type == 2 || b.Type == 3 ? Math.Min((int)b.Level, 3) : -1 });
                }
            }
            catch (DllNotFoundException) { return; }
            catch (EntryPointNotFoundException) { return; }
            Merge(all, pads);
        }

        /// Tek kol varsa iki kaynagin ayni kolu gosterdigi kesindir: tek satir
        public static void Merge(List<RemoteDevice> all, List<RemoteDevice> pads)
        {
            List<RemoteDevice> known = all.Where(d => d.Tur == "Oyun kolu" && d.Bagli).ToList();
            if (known.Count == 1 && pads.Count == 1) { known[0].Kaba = pads[0].Kaba; known[0].Kablolu = pads[0].Kablolu; }
            else all.AddRange(pads.Where(p => known.Count == 0 || p.Kaba >= 0));
        }

        static List<Node> Nodes()
        {
            List<Node> all = new List<Node>();
            IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, 0x2 | 0x4); // su an var olanlar, butun siniflar
            if (set == new IntPtr(-1)) return all;
            try
            {
                SP_DEVINFO_DATA d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                StringBuilder id = new StringBuilder(512);
                for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref d); i++)
                {
                    int need;
                    id.Length = 0;
                    if (!SetupDiGetDeviceInstanceId(set, ref d, id, id.Capacity, out need)) continue;
                    byte[] c = Raw(set, ref d, Container);
                    if (c == null || c.Length != 16) continue;
                    Node n = new Node { Id = id.ToString(), Container = new Guid(c), Class = Text(set, ref d, Class) };
                    if (n.Container == Inside && n.Class != "Monitor" && n.Class != "Camera") continue; // cogunluk: gerisini okumaya gerek yok
                    n.Name = Text(set, ref d, Friendly);
                    if (n.Name == "") n.Name = Text(set, ref d, Description);
                    n.BusName = Text(set, ref d, BusReported);
                    n.Service = Text(set, ref d, Service);
                    n.Hardware = Text(set, ref d, HardwareIds);
                    byte[] b = Raw(set, ref d, Battery), on = Raw(set, ref d, IsConnected);
                    if (b != null && b.Length == 1) n.Battery = b[0];
                    if (on != null && on.Length == 1) n.Connected = on[0] != 0;
                    if (n.Class == "Monitor") n.Name = MonitorName(n.Id) ?? n.Name;
                    all.Add(n);
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return all;
        }

        /// Monitorun kendi bildirdigi ad (EDID); Windows cogunlukla yalnizca "Generic PnP Monitor" der
        static string MonitorName(string id)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id + @"\Device Parameters"))
                    return k == null ? null : EdidName(k.GetValue("EDID") as byte[]);
            }
            catch (System.Security.SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (IOException) { return null; }
        }

        public static string EdidName(byte[] e)
        {
            if (e == null || e.Length < 128) return null;
            for (int at = 54; at <= 108; at += 18)
                if (e[at] == 0 && e[at + 1] == 0 && e[at + 3] == 0xFC)
                {
                    string s = Encoding.ASCII.GetString(e, at + 5, 13).Split('\n')[0].Trim(' ', '\0');
                    return s == "" ? null : s;
                }
            return null;
        }

        static DEVPROPKEY Prop(string guid, uint pid) { return new DEVPROPKEY { fmtid = new Guid(guid), pid = pid }; }
        const string Dev = "a45c254e-df1c-4efd-8020-67d146a850e0";
        static readonly DEVPROPKEY Description = Prop(Dev, 2), HardwareIds = Prop(Dev, 3), Service = Prop(Dev, 6), Class = Prop(Dev, 9), Friendly = Prop(Dev, 14),
            BusReported = Prop("540b947e-8b40-45bc-a8a2-6a0b894cbda2", 4), Container = Prop("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2),
            Battery = Prop("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2), IsConnected = Prop("83da6326-97a6-4088-9453-a1923f573b29", 15);

        static byte[] Raw(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY key)
        {
            uint type; int need;
            SetupDiGetDeviceProperty(set, ref d, ref key, out type, null, 0, out need, 0);
            if (need <= 0 || need > 65536) return null;
            byte[] b = new byte[need];
            return SetupDiGetDeviceProperty(set, ref d, ref key, out type, b, b.Length, out need, 0) ? b : null;
        }

        static string Text(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY key)
        {
            byte[] b = Raw(set, ref d, key);
            return b == null ? "" : Encoding.Unicode.GetString(b).TrimEnd('\0').Replace('\0', ' ').Trim();
        }

        [StructLayout(LayoutKind.Sequential)] struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct SYSTEM_POWER_STATUS { public byte Line, Flag, Percent, Saver; public int Left, Full; }
        [StructLayout(LayoutKind.Sequential)] struct XINPUT_BATTERY { public byte Type, Level; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
        [DllImport("xinput1_4.dll")] static extern uint XInputGetBatteryInformation(uint user, byte device, out XINPUT_BATTERY b);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string enumerator, IntPtr parent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref SP_DEVINFO_DATA data, StringBuilder id, int size, out int need);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDevicePropertyW", SetLastError = true)] static extern bool SetupDiGetDeviceProperty(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key, out uint type, byte[] buffer, int size, out int need, uint flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    }
}
