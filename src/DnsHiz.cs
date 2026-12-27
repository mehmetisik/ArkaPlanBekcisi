// Araçlar > Ağ > "Hızları ölç" (2.14): modem, Cloudflare, Google ve Quad9 DNS'ine ayni site adlarini sorar, yanit suresini karsilastirir.
// Yalnizca dugmeye basinca calisir; sorulan tek sey bilinen site adlaridir. Hicbir ayar degismez.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class DnsResult
    {
        public string Name = "";
        public IPAddress Address;
        public long Ms = -1; // -1: yanit yok
        public bool Current;
    }

    public static class DnsSpeed
    {
        /// Testler: sunucu ve ada gore sahte sure (-1: yanit yok)
        public static Func<IPAddress, string, long> Ask = Real;
        /// Testler: modem ve su anki DNS sunuculari
        public static Func<Tuple<IPAddress, List<IPAddress>>> Setup = Read;

        static readonly string[] Names = { "www.google.com", "www.youtube.com", "www.wikipedia.org", "www.microsoft.com", "www.whatsapp.com", "www.instagram.com", "www.amazon.com", "www.github.com" };
        static ushort id = 0x5100;

        static Tuple<IPAddress, List<IPAddress>> Read()
        {
            NetworkInterface n = Net.Access.Current();
            IPAddress gate = null;
            List<IPAddress> dns = new List<IPAddress>();
            if (n != null)
            {
                IPInterfaceProperties p = n.GetIPProperties();
                foreach (GatewayIPAddressInformation g in p.GatewayAddresses) if (gate == null && g.Address.AddressFamily == AddressFamily.InterNetwork) gate = g.Address;
                foreach (IPAddress d in p.DnsAddresses) if (d.AddressFamily == AddressFamily.InterNetwork) dns.Add(d);
            }
            return Tuple.Create(gate, dns);
        }

        static long Real(IPAddress server, string name)
        {
            ushort q = ++id;
            Stopwatch w = Stopwatch.StartNew();
            byte[] r = DnsWire.Exchange(DnsWire.Query(name, 1, q), new IPEndPoint(server, 53), 1200);
            w.Stop();
            return r != null && r.Length >= 12 && r[0] == (byte)(q >> 8) && r[1] == (byte)q && (r[3] & 0x0F) == 0 ? Math.Max(1, w.ElapsedMilliseconds) : -1;
        }

        public static List<DnsResult> Measure()
        {
            Tuple<IPAddress, List<IPAddress>> s = Setup();
            List<DnsResult> all = new List<DnsResult>();
            Action<string, IPAddress> add = (name, a) => { if (a != null && !all.Exists(x => x.Address.Equals(a))) all.Add(new DnsResult { Name = name, Address = a, Current = s.Item2.Contains(a) }); };
            add("Modem", s.Item1);
            foreach (IPAddress d in s.Item2) add(d.Equals(s.Item1) ? "Modem" : Known(d) ?? "Şu anki DNS (" + d + ")", d);
            add("Cloudflare", IPAddress.Parse("1.1.1.1"));
            add("Google", IPAddress.Parse("8.8.8.8"));
            add("Quad9", IPAddress.Parse("9.9.9.9"));
            foreach (DnsResult r in all)
            {
                List<long> times = new List<long>();
                int misses = 0;
                foreach (string n in Names)
                {
                    long t = Ask(r.Address, n);
                    if (t < 0) { if (++misses >= 3) break; continue; }
                    times.Add(t);
                }
                if (times.Count >= Names.Length / 2) { times.Sort(); r.Ms = times[times.Count / 2]; }
            }
            return all;
        }

        static string Known(IPAddress a)
        {
            string s = a.ToString();
            return s == "1.1.1.1" || s == "1.0.0.1" ? "Cloudflare" : s == "8.8.8.8" || s == "8.8.4.4" ? "Google" : s == "9.9.9.9" || s == "149.112.112.112" ? "Quad9" : null;
        }

        public static string Text(List<DnsResult> all)
        {
            List<DnsResult> ok = all.Where(x => x.Ms >= 0).OrderBy(x => x.Ms).ToList();
            if (ok.Count == 0) return "Hiçbir DNS sunucusu yanıt vermedi. İnternet bağlı mı? \"Bağlantıyı dene\"ye bas.";
            string line = string.Join(" · ", ok.Select(x => x.Name + " " + x.Ms + " ms").Concat(all.Where(x => x.Ms < 0).Select(x => x.Name + " yanıt yok")).ToArray());
            DnsResult best = ok[0], now = ok.FirstOrDefault(x => x.Current);
            string advice;
            if (now == null) advice = "Şu an kullandığın DNS ölçülemedi.";
            else if (now == best || now.Ms - best.Ms < 10) advice = "✓ Şu an kullandığın (" + now.Name + ") zaten iyi; değiştirmene gerek yok.";
            else if (best.Name == "Cloudflare") advice = "Cloudflare senin için daha hızlı (" + now.Name + " " + now.Ms + " ms). İstersen \"Aç\" ile geçebilirsin.";
            else advice = best.Name + " senin için daha hızlı (" + now.Name + " " + now.Ms + " ms). Fark site açılırken yalnızca ilk anda hissedilir.";
            return advice + "\n" + line;
        }
    }

    public partial class MainForm
    {
        const string DnsSpeedNote = "Site adlarını modemin yerine Cloudflare çözer; çoğu zaman daha hızlıdır. Kapatınca asıl DNS ayarın döner. Yönetici izni ister. \"Hızları ölç\" hangisinin sende daha hızlı olduğunu söyler.";
        Label dnsSpeedText;
        Button dnsMeasure;

        void SetupDnsSpeed(Flip fast)
        {
            dnsSpeedText = lastText;
            dnsMeasure = Tool("Hızları ölç", MeasureDns);
            dnsMeasure.AccessibleName = "DNS hızlarını ölç";
            dnsMeasure.MinimumSize = new System.Drawing.Size(112, 0);
            dnsMeasure.Margin = new Padding(6, 0, 0, 0);
            Control bar = fast.Button.Parent;
            bar.Controls.Add(dnsMeasure);
            bar.Controls.SetChildIndex(dnsMeasure, 0);
        }

        public bool DnsBusy { get; private set; }

        void MeasureDns()
        {
            DnsBusy = true;
            dnsMeasure.Enabled = false;
            dnsSpeedText.Text = "Ölçülüyor; birkaç saniye sürer…";
            List<DnsResult> got = null;
            Background(() => { got = DnsSpeed.Measure(); }, () =>
            {
                DnsBusy = false;
                dnsMeasure.Enabled = true;
                dnsSpeedText.Text = got == null ? DnsSpeedNote : DnsSpeed.Text(got);
            });
        }
    }
}
