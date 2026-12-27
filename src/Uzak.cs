// Uzak izleme (2.20): "Bekci Yayinci" (orn. oyun bilgisayari) olcumleri gonderir, Arka Plan Bekcisi gosterir.
// YALNIZCA IZLEME: yayinci hicbir komut calistirmaz. Izleyiciden gelen tek bilgi "disk etkinligi / internete ping de olculsun mu".
// Yalnizca yerel ag adresleri kabul edilir; eslesme kodu ister; her mesaj sifreli (AES-256) ve imzali (HMAC-SHA256), sira numarasi denetlenir.
// Bu dosya iki programda da derlenir (Bekci Yayinci: yayinci\*.cs + bu dosya + Olcum.cs + Ag.cs + DiskIzle.cs); baska sinifa baglanmasin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ArkaPlanBekcisi
{
    public static class Uplink
    {
        public const int Protocol = 1;
        /// Testler baska port kullanir (gercek yayinciyla karismasin)
        public static int UdpPort = 47810, TcpPort = 47811;
        /// Yayincinin dinledigi adres. Testler yalnizca bu bilgisayari (127.0.0.1) dinler: guvenlik duvari sorusu cikmasin
        public static IPAddress Bind = IPAddress.Any;
        public const string Ask = "BEKCI-ARA", Answer = "BEKCI-BURADA";

        /// Yalnizca yerel ag (internetten gelen kabul edilmez)
        public static bool Local(IPAddress a)
        {
            if (a == null) return false;
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            if (IPAddress.IsLoopback(a)) return true;
            byte[] b = a.GetAddressBytes();
            if (a.AddressFamily == AddressFamily.InterNetwork)
                return b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
            return a.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC;
        }

        public static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 64 << 20 }; }

        /// 6 haneli eslesme kodu
        public static string NewCode()
        {
            byte[] b = new byte[4];
            using (RandomNumberGenerator r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return ((BitConverter.ToUInt32(b, 0) % 900000) + 100000).ToString();
        }

        public static string Pretty(string code) { return code != null && code.Length == 6 ? code.Substring(0, 3) + " " + code.Substring(3) : code; }
        public static string Digits(string s) { return new string((s ?? "").Where(char.IsDigit).ToArray()); }

        /// Bu bilgisayarin yerel ag adresleri
        public static List<IPAddress> Addresses()
        {
            List<IPAddress> all = new List<IPAddress>();
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                try { foreach (UnicastIPAddressInformation u in n.GetIPProperties().UnicastAddresses) if (u.Address.AddressFamily == AddressFamily.InterNetwork && Local(u.Address)) all.Add(u.Address); }
                catch (NetworkInformationException) { }
            }
            return all;
        }

        /// Ag kartlarinin yayin (broadcast) adresleri
        static List<IPAddress> Broadcasts()
        {
            List<IPAddress> all = new List<IPAddress> { IPAddress.Broadcast };
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                try
                {
                    foreach (UnicastIPAddressInformation u in n.GetIPProperties().UnicastAddresses)
                    {
                        if (u.Address.AddressFamily != AddressFamily.InterNetwork || u.IPv4Mask == null) continue;
                        byte[] a = u.Address.GetAddressBytes(), m = u.IPv4Mask.GetAddressBytes();
                        for (int i = 0; i < 4; i++) a[i] = (byte)(a[i] | ~m[i]);
                        IPAddress b = new IPAddress(a);
                        if (!all.Contains(b)) all.Add(b);
                    }
                }
                catch (NetworkInformationException) { }
            }
            return all;
        }

        /// Agdaki yayincilari bulur (UDP yayin). Her biri: ad, adres, surum, yonetici mi
        public static List<RemoteFound> Find(int milliseconds)
        {
            List<RemoteFound> found = new List<RemoteFound>();
            using (UdpClient u = new UdpClient(0))
            {
                u.EnableBroadcast = true;
                byte[] ask = Encoding.UTF8.GetBytes(Ask);
                foreach (IPAddress b in Broadcasts())
                    try { u.Send(ask, ask.Length, new IPEndPoint(b, UdpPort)); }
                    catch (SocketException) { }
                try { u.Send(ask, ask.Length, new IPEndPoint(IPAddress.Loopback, UdpPort)); } catch (SocketException) { } // ayni bilgisayarda deneme
                DateTime end = DateTime.Now.AddMilliseconds(milliseconds);
                while (DateTime.Now < end)
                {
                    u.Client.ReceiveTimeout = Math.Max(1, (int)(end - DateTime.Now).TotalMilliseconds);
                    IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] got;
                    try { got = u.Receive(ref from); }
                    catch (SocketException) { break; }
                    RemoteFound r = RemoteFound.Parse(Encoding.UTF8.GetString(got), from.Address);
                    if (r != null && !found.Any(x => x.Name == r.Name)) found.Add(r);
                }
            }
            return found;
        }
    }

    public class RemoteFound
    {
        public string Name = "", Version = "";
        public IPAddress Address;
        public bool Admin;

        public static string Reply(string name, string version, bool admin) { return Uplink.Answer + "\t" + name + "\t" + version + "\t" + (admin ? "1" : "0"); }

        public static RemoteFound Parse(string text, IPAddress from)
        {
            string[] p = text.Split('\t');
            if (p.Length < 4 || p[0] != Uplink.Answer || !Uplink.Local(from)) return null;
            return new RemoteFound { Name = p[1], Version = p[2], Admin = p[3] == "1", Address = from.IsIPv4MappedToIPv6 ? from.MapToIPv4() : from };
        }
    }

    /// Sifreli, cerceveli baglanti. Cerceve: 4 bayt uzunluk + icerik. Sifreli icerik: IV(16) + AES-CBC(8 bayt sira + metin) + HMAC(32)
    public class Channel : IDisposable
    {
        const int MaxFrame = 32 << 20;
        readonly TcpClient client;
        readonly Stream stream;
        readonly object sending = new object();
        byte[] encKey, macKey;
        long sent, received;
        public readonly IPAddress Peer;

        public Channel(TcpClient c)
        {
            client = c;
            client.NoDelay = true;
            stream = c.GetStream();
            Peer = ((IPEndPoint)c.Client.RemoteEndPoint).Address;
            if (Peer.IsIPv4MappedToIPv6) Peer = Peer.MapToIPv4();
        }

        void WriteFrame(byte[] data)
        {
            lock (sending)
            {
                byte[] all = new byte[4 + data.Length];
                BitConverter.GetBytes(data.Length).CopyTo(all, 0);
                data.CopyTo(all, 4);
                stream.Write(all, 0, all.Length);
            }
        }

        byte[] ReadFrame()
        {
            byte[] len = ReadExact(4);
            if (len == null) return null;
            int n = BitConverter.ToInt32(len, 0);
            if (n < 0 || n > MaxFrame) throw new InvalidDataException("Bozuk veri geldi.");
            return ReadExact(n);
        }

        byte[] ReadExact(int n)
        {
            byte[] b = new byte[n];
            int at = 0;
            while (at < n)
            {
                int r = stream.Read(b, at, n - at);
                if (r <= 0) return null;
                at += r;
            }
            return b;
        }

        static byte[] Join(params byte[][] parts)
        {
            byte[] all = new byte[parts.Sum(p => p.Length)];
            int at = 0;
            foreach (byte[] p in parts) { p.CopyTo(all, at); at += p.Length; }
            return all;
        }

        static byte[] Part(byte[] b, int at, int n) { byte[] r = new byte[n]; Array.Copy(b, at, r, 0, n); return r; }
        static byte[] A(string s) { return Encoding.ASCII.GetBytes(s); }
        static byte[] Mac(byte[] key, params byte[][] parts) { using (HMACSHA256 h = new HMACSHA256(key)) return h.ComputeHash(Join(parts)); }
        static byte[] Random(int n) { byte[] b = new byte[n]; using (RandomNumberGenerator r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }
        static byte[] Key(string code, byte[] salt) { using (Rfc2898DeriveBytes d = new Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(code), salt, 50000)) return d.GetBytes(32); }

        static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int d = 0;
            for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i];
            return d == 0;
        }

        void Keys(byte[] key, byte[] ns, byte[] nc) { encKey = Mac(key, A("E"), ns, nc); macKey = Mac(key, A("M"), ns, nc); }

        /// Yayinci reddeder (mesgul, kilitli): izleyici bunu sebebiyle gorur
        public void Refuse(string why) { try { WriteFrame(A("RED|" + why)); } catch (IOException) { } }

        /// Yayinci tarafi: kod dogruysa true
        public bool Accept(string code)
        {
            byte[] salt = Random(16), ns = Random(16);
            WriteFrame(Join(A("BEKCI" + Uplink.Protocol), salt, ns));
            byte[] m = ReadFrame();
            if (m == null || m.Length != 48) return false;
            byte[] nc = Part(m, 0, 16), key = Key(code, salt);
            if (!Same(Part(m, 16, 32), Mac(key, A("C"), ns, nc))) { Refuse("kod"); return false; }
            WriteFrame(Mac(key, A("S"), nc, ns));
            Keys(key, ns, nc);
            return true;
        }

        /// Izleyici tarafi. null: baglandi; degilse sebep: "kod", "surum", "mesgul", "kilit", "bozuk"
        public string Connect(string code)
        {
            byte[] h = ReadFrame();
            if (h == null) return "bozuk";
            string head = Encoding.ASCII.GetString(h, 0, Math.Min(h.Length, 6));
            if (head.StartsWith("RED|")) return Encoding.ASCII.GetString(h, 4, h.Length - 4);
            if (h.Length != 38 || !head.StartsWith("BEKCI")) return "bozuk";
            if (head != "BEKCI" + Uplink.Protocol) return "surum";
            byte[] salt = Part(h, 6, 16), ns = Part(h, 22, 16), nc = Random(16), key = Key(code, salt);
            WriteFrame(Join(nc, Mac(key, A("C"), ns, nc)));
            byte[] a = ReadFrame();
            if (a == null || !Same(a, Mac(key, A("S"), nc, ns))) return "kod";
            Keys(key, ns, nc);
            return null;
        }

        public void Send(string text)
        {
            lock (sending)
            {
                byte[] plain = Join(BitConverter.GetBytes(sent++), Encoding.UTF8.GetBytes(text));
                using (Aes aes = Aes.Create())
                {
                    aes.Key = encKey;
                    aes.GenerateIV();
                    byte[] body;
                    using (ICryptoTransform e = aes.CreateEncryptor()) body = Join(aes.IV, e.TransformFinalBlock(plain, 0, plain.Length));
                    WriteFrame(Join(body, Mac(macKey, body)));
                }
            }
        }

        /// null: baglanti kapandi
        public string Receive()
        {
            byte[] f = ReadFrame();
            if (f == null) return null;
            if (f.Length < 16 + 16 + 32) throw new InvalidDataException("Bozuk veri geldi.");
            byte[] body = Part(f, 0, f.Length - 32);
            if (!Same(Part(f, f.Length - 32, 32), Mac(macKey, body))) throw new InvalidDataException("Veri bozulmuş ya da değiştirilmiş.");
            byte[] plain;
            using (Aes aes = Aes.Create())
            {
                aes.Key = encKey;
                aes.IV = Part(body, 0, 16);
                using (ICryptoTransform d = aes.CreateDecryptor()) plain = d.TransformFinalBlock(body, 16, body.Length - 16);
            }
            if (BitConverter.ToInt64(plain, 0) != received++) throw new InvalidDataException("Mesaj sırası bozuk.");
            return Encoding.UTF8.GetString(plain, 8, plain.Length - 8);
        }

        public void Dispose() { try { client.Close(); } catch (Exception) { } }
    }

    // ---- Mesajlar (JSON) ----
    public class RemoteHello
    {
        public string Tur { get; set; }
        public string Ad { get; set; }
        public string Surum { get; set; }
        public string Windir { get; set; }
        public bool Yonetici { get; set; }
        public long Bellek { get; set; }
        public int Cekirdek { get; set; }
    }

    public class RemoteWish
    {
        public bool Disk { get; set; }
        public bool Ping { get; set; }   // 2.24: internete ping de olculsun mu
        public string Ad { get; set; }   // izleyen bilgisayarin adi (yayinci ekraninda gorunur)
    }

    public class RemoteProgram
    {
        public string Ad { get; set; }
        public int Kopya { get; set; }
        public double Islemci { get; set; }
        public double Ortalama { get; set; }
        public long Bellek { get; set; }
        public double Ekran { get; set; }   // 2.24: ekran karti %
        public double Disk { get; set; }
    }

    public class RemoteNet
    {
        public string Ad { get; set; }
        public double Indirme { get; set; }
        public double Yukleme { get; set; }
        public long Indirilen { get; set; }
        public long Yuklenen { get; set; }
        public int Baglanti { get; set; }
    }

    public class RemoteDisk
    {
        public string Anahtar { get; set; }
        public string Program { get; set; }
        public string Yol { get; set; }
        public string YeniAd { get; set; }
        public int Pid { get; set; }
        public int Okuma { get; set; }
        public int Yazma { get; set; }
        public long Okunan { get; set; }
        public long Yazilan { get; set; }
        public bool Yeni { get; set; }
        public bool Silindi { get; set; }
        public long Ilk { get; set; }
        public long Son { get; set; }

        public static RemoteDisk Of(DiskRow r)
        {
            return new RemoteDisk { Anahtar = r.Key, Program = r.Program, Yol = r.Path, YeniAd = r.RenamedTo, Pid = r.Pid, Okuma = r.Reads, Yazma = r.Writes, Okunan = r.ReadBytes, Yazilan = r.WriteBytes, Yeni = r.Created, Silindi = r.Deleted, Ilk = r.First.Ticks, Son = r.Last.Ticks };
        }

        public DiskRow Row()
        {
            return new DiskRow { Key = Anahtar ?? "", Program = Program ?? "", Path = Yol ?? "", RenamedTo = YeniAd ?? "", Pid = Pid, Reads = Okuma, Writes = Yazma, ReadBytes = Okunan, WriteBytes = Yazilan, Created = Yeni, Deleted = Silindi, First = new DateTime(Ilk), Last = new DateTime(Son) };
        }
    }

    public class RemoteSample
    {
        public string Tur { get; set; }
        public double Islemci { get; set; }
        public long BellekKullanilan { get; set; }
        public long BellekToplam { get; set; }
        public List<RemoteProgram> Programlar { get; set; }
        public bool AgAcik { get; set; }
        public double AgIndirme { get; set; }
        public double AgYukleme { get; set; }
        public List<RemoteNet> Ag { get; set; }
        public bool DiskAcik { get; set; }
        public bool DiskYeniden { get; set; }   // disk izleme yeniden basladi: izleyici eskisini silsin
        public long DiskKayip { get; set; }
        public List<RemoteDisk> Disk { get; set; }
        public double KendiIslemci { get; set; }
        public long KendiBellek { get; set; }
        public string Not { get; set; }
        // 2.21: bilgisayarin toplami (Toplam.cs). Toplam=false ise henuz olculmedi
        public bool Toplam { get; set; }
        public double DiskOkuma { get; set; }
        public double DiskYazma { get; set; }
        public double AgAlinan { get; set; }
        public double AgGonderilen { get; set; }
        public double Ekran { get; set; }          // ekran karti %, -1: okunamadi
        public long EkranBellek { get; set; }      // ekran kartinin kendi belleginde kullanilan, -1/0: yok
        // 2.24 (Donanim.cs); null: henuz okunmadi
        public List<RemoteDevice> Aygitlar { get; set; }
        public List<RemoteVolume> Birimler { get; set; }
        public List<RemoteHealth> Saglik { get; set; }
        public List<RemotePing> Pingler { get; set; }
    }

    /// Izleyici tarafi baglanti: arka planda okur, arayuz en sonuncuyu alir (disk satirlari birikir, kaybolmaz)
    public class RemoteLink : IDisposable
    {
        Channel channel;
        Thread reader;
        readonly object gate = new object();
        RemoteSample latest;
        readonly List<RemoteDisk> disk = new List<RemoteDisk>();
        bool diskRestart;
        public RemoteHello Hello;
        public string Name = "", Error;
        public IPAddress Address;
        public volatile bool Open;
        public bool WantDisk, WantPing;

        /// Baglanir (yavas: arka planda cagirin). null: tamam; degilse kullaniciya gosterilecek sebep
        public string Connect(IPAddress address, string code, int timeout)
        {
            if (!Uplink.Local(address)) return "Yalnızca yerel ağdaki bilgisayarlara bağlanılır.";
            Address = address;
            TcpClient c = new TcpClient(address.AddressFamily);
            try
            {
                IAsyncResult ar = c.BeginConnect(address, Uplink.TcpPort, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeout)) { c.Close(); return "Bağlanılamadı: o bilgisayarda Bekçi Yayıncı açık değil ya da güvenlik duvarı izin vermiyor."; }
                c.EndConnect(ar);
                c.ReceiveTimeout = 15000;
                channel = new Channel(c);
                string e = channel.Connect(Uplink.Digits(code));
                if (e != null)
                {
                    channel.Dispose();
                    return e == "kod" ? "kod" : e == "surum" ? "İki tarafın sürümü farklı: iki bilgisayarda da aynı sürümü kullan." : e == "mesgul" ? "O bilgisayarı şu an başka bir izleyici izliyor." :
                        e == "kilit" ? "Çok kez yanlış kod girildi; bir dakika sonra yeniden dene." : "Bağlantı kurulamadı.";
                }
                Hello = Uplink.Json().Deserialize<RemoteHello>(channel.Receive() ?? "{}");
                Name = Hello.Ad ?? address.ToString();
                c.ReceiveTimeout = 30000; // yayinci iki saniyede bir gonderir; 30 sn sessizlik: kopmus
            }
            catch (SocketException) { c.Close(); return "Bağlanılamadı: o bilgisayarda Bekçi Yayıncı açık değil ya da güvenlik duvarı izin vermiyor."; }
            catch (IOException) { c.Close(); return "Bağlantı koptu."; }
            catch (ArgumentException) { c.Close(); return "Yayıncıdan anlaşılmayan veri geldi."; }
            catch (InvalidOperationException) { c.Close(); return "Yayıncıdan anlaşılmayan veri geldi."; }
            Open = true;
            reader = new Thread(Read) { IsBackground = true, Name = "Uzak izleme" };
            reader.Start();
            Wish(WantDisk, WantPing);
            return null;
        }

        void Read()
        {
            JavaScriptSerializer json = Uplink.Json();
            try
            {
                for (; ; )
                {
                    string text = channel.Receive();
                    if (text == null) break;
                    RemoteSample s = json.Deserialize<RemoteSample>(text);
                    lock (gate)
                    {
                        if (s.DiskYeniden) { disk.Clear(); diskRestart = true; }
                        if (s.Disk != null) disk.AddRange(s.Disk);
                        latest = s;
                    }
                }
            }
            catch (IOException) { }
            catch (InvalidDataException e) { Error = e.Message; }
            catch (ArgumentException) { Error = "Yayıncıdan anlaşılmayan veri geldi."; }
            catch (InvalidOperationException) { Error = "Yayıncıdan anlaşılmayan veri geldi."; }
            Open = false;
        }

        /// En son olcum ve o zamandan beri gelen disk satirlari. restart: disk izleme yeniden basladi
        public RemoteSample Take(out List<RemoteDisk> rows, out bool restart)
        {
            lock (gate)
            {
                RemoteSample s = latest;
                latest = null;
                rows = disk.ToList();
                disk.Clear();
                restart = diskRestart;
                diskRestart = false;
                return s;
            }
        }

        /// Izleyicinin istegi: disk etkinligi ve internete ping de olculsun mu (yayincida komut degildir, yalnizca neyin gonderilecegi)
        public void Wish(bool disk, bool ping)
        {
            WantDisk = disk;
            WantPing = ping;
            if (!Open && channel == null) return;
            try { channel.Send(Uplink.Json().Serialize(new RemoteWish { Disk = disk, Ping = ping, Ad = Environment.MachineName })); }
            catch (IOException) { Open = false; }
            catch (ObjectDisposedException) { Open = false; }
        }

        public void Dispose()
        {
            Open = false;
            if (channel != null) channel.Dispose();
            if (reader != null) reader.Join(2000);
        }
    }

    /// Yayinci tarafi ag isleri: bulunma (UDP), eslesme, tek izleyici, olcumu gonderme. Olcum yapmaz; yalnizca gonderir.
    /// Olaylar arka plan is parcaciginda gelir.
    public class RemoteServer : IDisposable
    {
        public string Code = "";
        public RemoteHello Hello = new RemoteHello();
        public event Action<IPAddress, string> Connected;
        public event Action<RemoteWish> Wished;
        public event Action Disconnected;
        TcpListener listener;
        UdpClient udp;
        volatile Channel current;
        int failures, sending;
        DateTime lockedUntil;
        public string Viewer = "";

        public bool Busy { get { return current != null; } }

        /// null: dinliyor; degilse hata
        public string Start()
        {
            try
            {
                listener = new TcpListener(Uplink.Bind, Uplink.TcpPort);
                listener.Start();
                udp = new UdpClient(new IPEndPoint(Uplink.Bind, Uplink.UdpPort));
            }
            catch (SocketException e) { Dispose(); return "Ağ portu açılamadı (" + e.Message + "). Bekçi Yayıncı zaten açık olabilir."; }
            new Thread(AcceptLoop) { IsBackground = true, Name = "Yayinci baglanti" }.Start();
            new Thread(AnswerLoop) { IsBackground = true, Name = "Yayinci bulunma" }.Start();
            return null;
        }

        void AnswerLoop()
        {
            UdpClient u = udp;
            for (; ; )
            {
                IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                byte[] got;
                try { got = u.Receive(ref from); }
                catch (SocketException e) { if (e.SocketErrorCode == SocketError.ConnectionReset) continue; return; } // karsi port kapali: Windows bunu bildirir
                catch (ObjectDisposedException) { return; }
                if (!Uplink.Local(from.Address) || Encoding.UTF8.GetString(got) != Uplink.Ask) continue;
                byte[] reply = Encoding.UTF8.GetBytes(RemoteFound.Reply(Hello.Ad, Hello.Surum, Hello.Yonetici));
                try { u.Send(reply, reply.Length, from); }
                catch (SocketException) { }
                catch (ObjectDisposedException) { return; }
            }
        }

        void AcceptLoop()
        {
            TcpListener l = listener;
            for (; ; )
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); }
                catch (SocketException) { return; }
                catch (ObjectDisposedException) { return; }
                catch (InvalidOperationException) { return; }
                ThreadPool.QueueUserWorkItem(_ => Handle(c));
            }
        }

        void Handle(TcpClient c)
        {
            Channel ch = null;
            bool mine = false;
            try
            {
                c.ReceiveTimeout = 15000;
                c.SendTimeout = 15000;
                ch = new Channel(c);
                if (!Uplink.Local(ch.Peer)) return;
                if (current != null) { ch.Refuse("mesgul"); return; }
                if (DateTime.Now < lockedUntil) { ch.Refuse("kilit"); return; }
                if (!ch.Accept(Code))
                {
                    if (Interlocked.Increment(ref failures) >= 5) { lockedUntil = DateTime.Now.AddMinutes(1); failures = 0; } // kod tahminini yavaslatir
                    return;
                }
                failures = 0;
                lock (this) { if (current != null) { ch.Refuse("mesgul"); return; } current = ch; mine = true; }
                c.ReceiveTimeout = 0; // izleyici istegini nadiren yollar
                JavaScriptSerializer json = Uplink.Json();
                ch.Send(json.Serialize(Hello));
                Viewer = ch.Peer.ToString();
                if (Connected != null) Connected(ch.Peer, Viewer);
                for (; ; )
                {
                    string text = ch.Receive();
                    if (text == null) break;
                    RemoteWish w = json.Deserialize<RemoteWish>(text);
                    if (!string.IsNullOrEmpty(w.Ad)) Viewer = w.Ad + " (" + ch.Peer + ")";
                    if (Wished != null) Wished(w);
                }
            }
            catch (IOException) { }
            catch (InvalidDataException) { }
            catch (SocketException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            finally
            {
                if (ch != null) ch.Dispose(); else c.Close();
                if (mine)
                {
                    current = null;
                    Viewer = "";
                    if (Disconnected != null) Disconnected();
                }
            }
        }

        /// Olcumu gonderir. Onceki gonderim surerken cagrilirsa bu olcum atlanir (ag yavassa birikmesin). false: gonderilmedi
        public bool Send(RemoteSample s)
        {
            Channel ch = current;
            if (ch == null || Interlocked.CompareExchange(ref sending, 1, 0) != 0) return false;
            string text = Uplink.Json().Serialize(s);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { ch.Send(text); }
                catch (IOException) { ch.Dispose(); }
                catch (ObjectDisposedException) { }
                finally { sending = 0; }
            });
            return true;
        }

        public void Dispose()
        {
            if (listener != null) try { listener.Stop(); } catch (SocketException) { }
            if (udp != null) udp.Close();
            Channel ch = current;
            if (ch != null) ch.Dispose();
        }
    }
}
