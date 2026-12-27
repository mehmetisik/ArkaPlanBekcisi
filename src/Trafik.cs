// "Ağ trafiği" sekmesi (2.9): ag paketlerini yakalar, konusmalara (akis) toplar ve icerigini gosterir (SmartSniff gibi).
// Windows'un ham soket yontemi: ek surucu gerekmez, yonetici ister, yalnizca IPv4. Yalnizca "İzlemeyi başlat"a basinca calisir;
// pencere gizlenince ya da kapaninca durur. Yakalanan icerik yalnizca bellekte tutulur, diske yazilmaz.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class Packet
    {
        public DateTime Time;
        public int Protocol; // 6 TCP, 17 UDP, 1 ICMP, diger
        public IPAddress Source, Target;
        public int SourcePort, TargetPort, Length;
        public uint Seq;
        public byte Flags;
        public byte[] Data = new byte[0];
        public byte[] Raw;   // butun paket: Wireshark'a kaydetmek icin (2.11)

        /// IPv4 paketi; tanınmazsa null
        public static Packet Parse(byte[] b, int length, DateTime time)
        {
            if (length < 20 || b[0] >> 4 != 4) return null;
            int head = (b[0] & 15) * 4, total = Math.Min(length, b[2] << 8 | b[3]);
            if (head < 20 || total < head) return null;
            Packet p = new Packet { Time = time, Protocol = b[9], Length = total, Raw = new byte[total] };
            Array.Copy(b, p.Raw, total);
            p.Source = new IPAddress(new[] { b[12], b[13], b[14], b[15] });
            p.Target = new IPAddress(new[] { b[16], b[17], b[18], b[19] });
            bool fragment = (b[6] & 0x1F) != 0 || b[7] != 0; // parcanin devami: baslik yok
            int at = head, payload = 0;
            if (p.Protocol == 6 && !fragment && total >= head + 20)
            {
                p.SourcePort = b[at] << 8 | b[at + 1]; p.TargetPort = b[at + 2] << 8 | b[at + 3];
                p.Seq = (uint)(b[at + 4] << 24 | b[at + 5] << 16 | b[at + 6] << 8 | b[at + 7]);
                p.Flags = b[at + 13];
                int off = (b[at + 12] >> 4) * 4;
                payload = at + Math.Max(20, off);
            }
            else if (p.Protocol == 17 && !fragment && total >= head + 8)
            {
                p.SourcePort = b[at] << 8 | b[at + 1]; p.TargetPort = b[at + 2] << 8 | b[at + 3];
                payload = at + 8;
            }
            else payload = at;
            if (payload < total) { p.Data = new byte[total - payload]; Array.Copy(b, payload, p.Data, 0, p.Data.Length); }
            return p;
        }
    }

    /// Bir konusma: ayni iki uc arasindaki paketler
    public class Flow
    {
        public string Key;
        public int Protocol;
        public IPAddress Local, Remote;
        public int LocalPort, RemotePort;
        public DateTime First, Last;
        public int PacketsOut, PacketsIn;
        public long BytesOut, BytesIn;
        public string Site = "";     // TLS SNI, HTTP Host ya da DNS sorusu
        public string Program = "";
        public int Pid = -1;
        public readonly List<Chunk> Chunks = new List<Chunk>();
        public int Kept;             // saklanan icerik (bayt)
        internal uint NextOut, NextIn;
        internal bool HaveOut, HaveIn;

        public string Kind { get { return Protocol == 6 ? "TCP" : Protocol == 17 ? "UDP" : Protocol == 1 ? "ICMP" : "IP " + Protocol; } }
        public string Service { get { return Connection.PortName(RemotePort != 0 ? RemotePort : LocalPort); } }
    }

    public class Chunk { public bool Out; public DateTime Time; public byte[] Data; }

    /// Paketleri konusmalara toplar. Bellegi sinirli: konusma basina 256 KB, toplam 64 MB icerik.
    public class Capture
    {
        public const int PerFlow = 256 * 1024, AllContent = 64 << 20, MaxFlows = 5000;
        public readonly Dictionary<string, Flow> Flows = new Dictionary<string, Flow>();
        public long Content, Packets, Dropped;
        public Func<IPAddress, bool> Mine = a => false;
        public bool SawIncoming;
        /// Wireshark icin ham paketler: en cok 32 MB, sonrasi kaydedilmez
        public const int RawLimit = 32 << 20;
        public readonly List<KeyValuePair<DateTime, byte[]>> Raw = new List<KeyValuePair<DateTime, byte[]>>();
        public long RawBytes, RawDropped;

        public Flow Add(Packet p)
        {
            Packets++;
            if (p.Raw != null)
            {
                if (RawBytes + p.Raw.Length <= RawLimit) { Raw.Add(new KeyValuePair<DateTime, byte[]>(p.Time, p.Raw)); RawBytes += p.Raw.Length; }
                else RawDropped++;
                p.Raw = null;
            }
            bool outgoing = Mine(p.Source);
            if (!outgoing && !Mine(p.Target)) outgoing = p.SourcePort > p.TargetPort && p.TargetPort != 0; // ikisi de bizim degil (yayin): kucuk port karsi taraftir
            if (!outgoing) SawIncoming = true;
            IPAddress local = outgoing ? p.Source : p.Target, remote = outgoing ? p.Target : p.Source;
            int lp = outgoing ? p.SourcePort : p.TargetPort, rp = outgoing ? p.TargetPort : p.SourcePort;
            string key = p.Protocol + "|" + local + ":" + lp + "|" + remote + ":" + rp;
            Flow f;
            if (!Flows.TryGetValue(key, out f))
            {
                if (Flows.Count >= MaxFlows) { Dropped++; return null; }
                f = new Flow { Key = key, Protocol = p.Protocol, Local = local, Remote = remote, LocalPort = lp, RemotePort = rp, First = p.Time };
                Flows[key] = f;
            }
            f.Last = p.Time;
            if (outgoing) { f.PacketsOut++; f.BytesOut += p.Length; } else { f.PacketsIn++; f.BytesIn += p.Length; }
            if (p.Data.Length == 0) return f;
            if (p.Protocol == 6 && Repeat(f, p, outgoing)) return f; // yeniden gonderilen parca
            Learn(f, p, outgoing);
            int room = Math.Min(PerFlow - f.Kept, (int)Math.Min(int.MaxValue, AllContent - Content));
            if (room <= 0) return f;
            byte[] d = p.Data;
            if (d.Length > room) { d = new byte[room]; Array.Copy(p.Data, d, room); }
            Chunk last = f.Chunks.Count == 0 ? null : f.Chunks[f.Chunks.Count - 1];
            if (last != null && last.Out == outgoing && last.Data.Length < 64 * 1024)
            {
                byte[] joined = new byte[last.Data.Length + d.Length];
                Array.Copy(last.Data, joined, last.Data.Length); Array.Copy(d, 0, joined, last.Data.Length, d.Length);
                last.Data = joined;
            }
            else f.Chunks.Add(new Chunk { Out = outgoing, Time = p.Time, Data = d });
            f.Kept += d.Length; Content += d.Length;
            return f;
        }

        static bool Repeat(Flow f, Packet p, bool outgoing)
        {
            uint end = p.Seq + (uint)p.Data.Length;
            if (outgoing ? f.HaveOut : f.HaveIn)
            {
                uint next = outgoing ? f.NextOut : f.NextIn;
                if ((int)(end - next) <= 0) return true; // tamami onceden gelmis
            }
            if (outgoing) { f.NextOut = end; f.HaveOut = true; } else { f.NextIn = end; f.HaveIn = true; }
            return false;
        }

        /// Konusmanin hangi siteyle oldugu: TLS adi, HTTP Host, DNS sorusu ve yaniti
        static void Learn(Flow f, Packet p, bool outgoing)
        {
            if (f.Site == "" && p.Protocol == 6 && outgoing)
            {
                string s = Tls.ServerName(p.Data) ?? HttpHost(p.Data);
                if (s != null) f.Site = s;
            }
            if (p.Protocol == 17 && (p.TargetPort == 53 || p.SourcePort == 53 || p.TargetPort == 5353 || p.SourcePort == 5353))
            {
                string q = DnsWire.Question(p.Data);
                if (q != null && f.Site == "") f.Site = q;
                if (q != null) foreach (KeyValuePair<int, string> a in DnsWire.Answers(p.Data)) if (a.Key == 1 || a.Key == 28) HostNames.Learn(a.Value, q);
            }
        }

        /// Wireshark'in actigi .pcap: IP paketleri (LINKTYPE_RAW = 101), ethernet basligi yok
        public void WritePcap(Stream s)
        {
            BinaryWriter w = new BinaryWriter(s);
            w.Write(0xA1B2C3D4u); w.Write((ushort)2); w.Write((ushort)4); w.Write(0); w.Write(0u); w.Write(65535u); w.Write(101u);
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            foreach (KeyValuePair<DateTime, byte[]> x in Raw)
            {
                long us = (x.Key.ToUniversalTime() - epoch).Ticks / 10;
                w.Write((uint)(us / 1000000)); w.Write((uint)(us % 1000000)); w.Write((uint)x.Value.Length); w.Write((uint)x.Value.Length);
                w.Write(x.Value);
            }
            w.Flush();
        }

        public static string HttpHost(byte[] d)
        {
            if (d.Length < 16) return null;
            string head = Encoding.ASCII.GetString(d, 0, Math.Min(d.Length, 2048));
            if (!(head.StartsWith("GET ") || head.StartsWith("POST ") || head.StartsWith("HEAD ") || head.StartsWith("PUT ") || head.StartsWith("CONNECT ") || head.StartsWith("OPTIONS "))) return null;
            int i = head.IndexOf("\r\nHost:", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            int end = head.IndexOf('\r', i + 7);
            return end < 0 ? null : head.Substring(i + 7, end - i - 7).Trim();
        }
    }

    public static class Tls
    {
        /// TLS ClientHello icindeki site adi (SNI); degilse null
        public static string ServerName(byte[] d)
        {
            try
            {
                if (d.Length < 50 || d[0] != 0x16 || d[1] != 3 || d[5] != 1) return null;
                int at = 9 + 2 + 32; // kayit + el sikisma basligi, surum, rastgele
                at += 1 + d[at];                                   // oturum
                at += 2 + (d[at] << 8 | d[at + 1]);                // sifreler
                at += 1 + d[at];                                   // sikistirma
                int end = at + 2 + (d[at] << 8 | d[at + 1]);
                at += 2;
                end = Math.Min(end, d.Length);
                while (at + 4 <= end)
                {
                    int type = d[at] << 8 | d[at + 1], len = d[at + 2] << 8 | d[at + 3];
                    at += 4;
                    if (type == 0 && at + 5 <= end)
                    {
                        int n = d[at + 3] << 8 | d[at + 4];
                        if (d[at + 2] == 0 && at + 5 + n <= end) return Encoding.ASCII.GetString(d, at + 5, n);
                        return null;
                    }
                    at += len;
                }
            }
            catch (IndexOutOfRangeException) { }
            return null;
        }
    }

    /// Ham soketle yakalama. Yonetici ister.
    public class Sniffer : IDisposable
    {
        Socket socket;
        Thread thread;
        readonly Queue<Packet> queue = new Queue<Packet>();
        public long Lost;
        public IPAddress Address;
        public string Error = "";
        public bool Running { get { return socket != null; } }

        /// Basarisizsa Error dolar
        public bool Start(IPAddress local)
        {
            Stop();
            Error = "";
            try
            {
                Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Raw, ProtocolType.IP);
                s.Bind(new IPEndPoint(local, 0));
                s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.HeaderIncluded, true);
                s.ReceiveBufferSize = 4 << 20;
                s.IOControl(IOControlCode.ReceiveAll, BitConverter.GetBytes(1), new byte[4]);
                socket = s;
                Address = local;
            }
            catch (SocketException e)
            {
                Error = e.SocketErrorCode == SocketError.AccessDenied ? "yönetici" : e.Message;
                return false;
            }
            thread = new Thread(Loop) { IsBackground = true, Name = "Ağ trafiği" };
            thread.Start();
            return true;
        }

        void Loop()
        {
            byte[] b = new byte[65536];
            Socket s = socket;
            while (s != null)
            {
                int n;
                try { n = s.Receive(b); }
                catch (SocketException) { break; }
                catch (ObjectDisposedException) { break; }
                Packet p = Packet.Parse(b, n, DateTime.Now);
                if (p == null) continue;
                lock (queue) { if (queue.Count < 200000) queue.Enqueue(p); else Lost++; }
            }
        }

        public List<Packet> Drain()
        {
            lock (queue) { List<Packet> all = queue.ToList(); queue.Clear(); return all; }
        }

        public void Stop()
        {
            Socket s = socket;
            socket = null;
            if (s != null) s.Close();
            if (thread != null) { thread.Join(2000); thread = null; }
        }

        public void Dispose() { Stop(); }
    }

    public partial class MainForm
    {
        readonly Grid flows = new Grid(10, true, "Program", 150, "Tür", 50, "Karşı adres", 125, "Site / ad", 210, "Karşı port", -80, "Yerel port", -80, "Giden", -80, "Gelen", -80, "Paket", -65, "İlk", 75, "Son", 75);
        readonly TextBox content = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Margin = new Padding(0, 6, 0, 0), Font = new Font("Consolas", 9.5f), AccessibleName = "Konuşmanın içeriği" };
        readonly Sniffer sniffer = new Sniffer();
        Capture capture = new Capture();
        Button sniffStart, sniffClear, sniffCopy, sniffSave;
        /// Testler kayit yerini verir (kayit penceresi acilmaz)
        public static string PcapFile;
        CheckBox sniffHex;
        string shownFlow;
        DateTime sniffSince, portsAt;
        Dictionary<string, int> portOwners = new Dictionary<string, int>();
        /// Testler sahte paket verir
        public Func<List<Packet>> FakePackets;

        void SetupTraffic()
        {
            flows.Empty = "\"İzlemeyi başlat\"a bas; bilgisayarının ağla konuşmaları burada görünür.";
            content.HandleCreated += delegate { Theme.Scrollbars(content); }; // sayfa ilk acilinca olusur
            sniffStart = Tool("İzlemeyi başlat", ToggleSniff);
            sniffClear = Tool("Temizle", () => { capture = new Capture { Mine = capture.Mine }; shownFlow = null; content.Text = ""; ShowFlows(); });
            sniffCopy = Tool("İçeriği kopyala", () => { if (content.Text != "") Copy(content.Text); });
            sniffSave = Tool("Wireshark dosyası kaydet…", SavePcap);
            sniffHex = new CheckBox { Text = "Onaltılık (hex) göster", AutoSize = true, Margin = new Padding(8, 8, 3, 3) };
            sniffHex.CheckedChanged += delegate { shownFlow = null; ShowContent(); };
            AddTab(TabTraffic, "Ağ trafiği", flows, sniffStart, sniffClear, sniffCopy, sniffSave);
            sniffStart.Parent.Controls.Add(sniffHex);
            Stack(flows, content, 58);
            flows.SelectedIndexChanged += delegate { ShowContent(); Describe(); };
            VisibleChanged += delegate { if (!Visible) StopSniff(); };
            FormClosed += delegate { sniffer.Dispose(); };
        }

        /// Listenin altina ikinci bir parca koyar. Aradaki cizgi surüklenir (2.21); pencere boyu degisince oran korunur
        void Stack(Control top, Control bottom, int topPercent)
        {
            TableLayoutPanel outer = (TableLayoutPanel)top.Parent;
            SplitContainer split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Margin = new Padding(3), SplitterWidth = 9, TabStop = false,
                AccessibleName = "Ayırıcı: sürükleyerek üst ve alt listeyi büyüt" };
            double part = topPercent / 100.0;
            bool moving = false;
            Action fit = () =>
            {
                int room = split.Height - split.SplitterWidth;
                if (room < 120) return;
                moving = true;
                try { split.SplitterDistance = Math.Max(60, Math.Min(room - 60, (int)(room * part))); }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                finally { moving = false; }
            };
            split.SizeChanged += delegate { fit(); };
            split.SplitterMoved += delegate
            {
                int room = split.Height - split.SplitterWidth;
                if (!moving && room >= 120) part = split.SplitterDistance / (double)room;
                split.Invalidate();
            };
            // Tutamak: ortada kisa bir cubuk
            split.Paint += (o, e) =>
            {
                Rectangle r = split.SplitterRectangle;
                using (SolidBrush b = new SolidBrush(Theme.Now.Border))
                    e.Graphics.FillRectangle(b, r.X + r.Width / 2 - 24, r.Y + r.Height / 2 - 1, 48, 3);
            };
            outer.Controls.Remove(top);
            top.Dock = bottom.Dock = DockStyle.Fill;
            split.Panel1.Controls.Add(top); split.Panel2.Controls.Add(bottom);
            outer.Controls.Add(split, 0, 0);
            fit();
        }

        public bool Sniffing { get { return sniffer.Running || FakePackets != null && sniffStart.Text != "İzlemeyi başlat"; } }

        void ToggleSniff()
        {
            if (Sniffing) { StopSniff(); return; }
            HashSet<IPAddress> mine = new HashSet<IPAddress>();
            foreach (System.Net.NetworkInformation.NetworkInterface n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                try { foreach (System.Net.NetworkInformation.UnicastIPAddressInformation u in n.GetIPProperties().UnicastAddresses) mine.Add(u.Address); }
                catch (System.Net.NetworkInformation.NetworkInformationException) { }
            capture.Mine = a => mine.Contains(a);
            if (FakePackets == null)
            {
                if (!IsAdmin) { Denied("Ağ trafiğini izlemek yönetici izni istiyor."); return; }
                LanInfo me = Lan.Local();
                if (me == null) { Say("İnternete çıkan bir bağlantı bulunamadı."); return; }
                if (!sniffer.Start(me.Ip)) { Say("İzleme başlatılamadı: " + (sniffer.Error == "yönetici" ? "Windows izin vermedi." : sniffer.Error)); return; }
            }
            sniffSince = DateTime.Now;
            sniffStart.Text = "İzlemeyi durdur";
            DrainSniff();
            Describe();
        }

        void StopSniff()
        {
            if (!Sniffing) return;
            sniffer.Stop();
            sniffStart.Text = "İzlemeyi başlat";
            DrainSniff();
            Describe();
        }

        /// Olcum zamanlayicisi iki saniyede bir cagirir
        void DrainSniff()
        {
            List<Packet> got = FakePackets != null ? (sniffStart.Text == "İzlemeyi başlat" ? new List<Packet>() : FakePackets()) : sniffer.Drain();
            if (got.Count == 0) return;
            List<Flow> fresh = new List<Flow>();
            foreach (Packet p in got) { Flow f = capture.Add(p); if (f != null && f.Pid < 0) fresh.Add(f); }
            if (fresh.Count > 0) Owners(fresh);
            if (tabs.SelectedIndex == TabTraffic) ShowFlows();
        }

        /// Konusmanin programi: yerel porta gore baglanti tablosundan
        void Owners(List<Flow> fresh)
        {
            if ((DateTime.Now - portsAt).TotalSeconds >= 1)
            {
                portsAt = DateTime.Now;
                Dictionary<string, int> owners = new Dictionary<string, int>();
                try { foreach (Connection c in NetworkMonitor.Connections(true)) owners[(c.Tcp ? "6|" : "17|") + c.LocalPort] = c.Pid; }
                catch (Exception e) { if (!Expected(e)) throw; }
                portOwners = owners;
            }
            foreach (Flow f in fresh)
            {
                int pid;
                if (f.Protocol != 6 && f.Protocol != 17 || !portOwners.TryGetValue(f.Protocol + "|" + f.LocalPort, out pid)) { f.Pid = 0; f.Program = f.Protocol == 1 ? "Windows (ping)" : "Windows"; continue; }
                f.Pid = pid;
                ProgramRow p = running.Find(x => x.Pids.Contains(pid));
                f.Program = pid == 4 ? "Windows çekirdeği" : p == null ? "PID " + pid : NameOf(p).Split('(')[0].Trim();
            }
        }

        void ShowFlows()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Flow f in capture.Flows.Values)
            {
                string site = f.Site != "" ? f.Site : HostNames.Of(f.Remote);
                rows.Add(Grid.Row(f.Key, f, f.Program, f.Kind, f.Remote.ToString(), site, f.RemotePort == 0 ? Cell(-1, "–") : Cell(f.RemotePort, f.RemotePort.ToString()), f.LocalPort == 0 ? Cell(-1, "–") : Cell(f.LocalPort, f.LocalPort.ToString()),
                    Cell(f.BytesOut, Amount(f.BytesOut)), Cell(f.BytesIn, Amount(f.BytesIn)), Cell(f.PacketsOut + f.PacketsIn, (f.PacketsOut + f.PacketsIn).ToString()),
                    Cell(f.First.Ticks, f.First.ToString("HH:mm:ss")), Cell(f.Last.Ticks, f.Last.ToString("HH:mm:ss"))));
            }
            flows.Show(rows);
            ShowContent();
            Describe();
        }

        void ShowContent()
        {
            Flow f = flows.Selected as Flow;
            string key = f == null ? "" : f.Key + "|" + f.Kept + "|" + f.Chunks.Count;
            if (key == shownFlow) return;
            shownFlow = key;
            content.Text = f == null ? "" : FlowText(f, sniffHex.Checked);
        }

        /// Icerik: giden ve gelen parcalar sirayla; okunamayan baytlar nokta
        public static string FlowText(Flow f, bool hex)
        {
            if (f.Chunks.Count == 0) return "(Bu konuşmada içerik yok: yalnızca bağlantı kurma/kapama paketleri.)";
            StringBuilder b = new StringBuilder();
            int shown = 0;
            foreach (Chunk c in f.Chunks)
            {
                b.Append(c.Out ? "→ Giden" : "← Gelen").Append("  ").Append(c.Time.ToString("HH:mm:ss.fff")).Append("  (").Append(c.Data.Length).Append(" bayt)\r\n");
                int n = Math.Min(c.Data.Length, 64 * 1024 - shown);
                if (hex) for (int i = 0; i < n; i += 16)
                    {
                        b.Append(i.ToString("X4")).Append("  ");
                        for (int j = 0; j < 16; j++) b.Append(i + j < n ? c.Data[i + j].ToString("X2") + " " : "   ");
                        b.Append(' ');
                        for (int j = 0; j < 16 && i + j < n; j++) b.Append(Printable(c.Data[i + j]) ? (char)c.Data[i + j] : '.');
                        b.Append("\r\n");
                    }
                else b.Append(Readable(c.Data, n)).Append("\r\n");
                b.Append("\r\n");
                shown += n;
                if (shown >= 64 * 1024) { b.Append("… (devamı gösterilmiyor; \"İçeriği kopyala\" da yalnızca bu kadarını alır)"); break; }
            }
            if (f.Kept >= ArkaPlanBekcisi.Capture.PerFlow) b.Append("\r\n(Bu konuşmanın yalnızca ilk 256 KB'ı saklandı.)");
            return b.ToString();
        }

        static bool Printable(byte x) { return x >= 32 && x < 127; }

        static string Readable(byte[] d, int n)
        {
            int text = 0;
            for (int i = 0; i < n; i++) if (Printable(d[i]) || d[i] == 10 || d[i] == 13 || d[i] == 9) text++;
            if (n > 32 && text < n * 0.6) return "(Şifreli ya da ikili veri: okunabilir yazı yok. \"Onaltılık\" ile baytları görebilirsin.)";
            // UTF-8 yaziyi bozmadan goster
            string s = Encoding.UTF8.GetString(d, 0, n);
            StringBuilder b = new StringBuilder(s.Length);
            foreach (char c in s) b.Append(c == '\n' ? "\r\n" : c == '\r' ? "" : c == '\t' || c >= 32 && c != '\uFFFD' ? c.ToString() : ".");
            return b.ToString();
        }

        void SavePcap()
        {
            if (capture.Raw.Count == 0) { Say("Kaydedilecek paket yok; önce izlemeyi başlat."); return; }
            string file = PcapFile;
            if (file == null)
                using (SaveFileDialog d = new SaveFileDialog { FileName = "ag-trafigi-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".pcap", Filter = "Wireshark dosyası (*.pcap)|*.pcap", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    file = d.FileName;
                }
            Try(() => { using (FileStream s = File.Create(file)) capture.WritePcap(s); });
        }

        string TrafficText()
        {
            Flow f = flows.Selected as Flow;
            sniffCopy.Enabled = content.Text != "";
            sniffSave.Enabled = capture.Raw.Count > 0;
            string state = Sniffing ? "İzleniyor (" + (DateTime.Now - sniffSince).ToString(@"mm\:ss") + "). " : capture.Packets > 0 ? "İzleme durdu. " : "";
            if (f != null)
                return state + f.Program + " ⇄ " + f.Remote + ":" + f.RemotePort + (f.Site == "" ? "" : " (" + f.Site + ")") + (f.Service == "" ? "" : " – " + f.Service) + ". Giden " + Amount(f.BytesOut) + ", gelen " + Amount(f.BytesIn) + ".\nİçerik aşağıda; HTTPS gibi şifreli bağlantıların içi okunamaz, yalnızca hangi siteye gittiği görünür.";
            string s = state + (capture.Packets > 0 ? capture.Flows.Count + " konuşma, " + capture.Packets + " paket. " : "");
            if (Sniffing && capture.Packets > 50 && !capture.SawIncoming && (DateTime.Now - sniffSince).TotalSeconds > 10) s += "Yalnızca giden paketler görünüyor: Windows Güvenlik Duvarı gelenleri bu programa göstermiyor olabilir. ";
            if (capture.Dropped + sniffer.Lost > 0) s += (capture.Dropped + sniffer.Lost) + " paket sığmadı. ";
            if (capture.RawDropped > 0) s += "Wireshark dosyasına ilk 32 MB girer. ";
            return s + "\nYalnızca bu bilgisayarın gönderip aldığı IPv4 paketleri görünür. İzleme yönetici ister, içerik yalnızca bellekte tutulur; pencere kapanınca ya da saatin yanına küçülünce izleme durur.";
        }
    }
}
