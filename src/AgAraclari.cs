// Araçlar > Ağ: bağlantı bilgisi, bağlantı denemesi, IP yenileme ve hızlı DNS.
// Yalnizca dugmeye basinca calisir. "Bağlantıyı dene" modeme ve 1.1.1.1'e ping gonderir; baska hicbir sey internete gitmez.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    /// Ag ayarlarina erisim; testler gercek ayarlara dokunmasin diye degistirilebilir
    public class NetAccess
    {
        /// Internete cikan baglanti: acik, ag gecidi olan ilk bagdastirici
        public virtual NetworkInterface Current()
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                foreach (GatewayIPAddressInformation g in n.GetIPProperties().GatewayAddresses)
                    if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) return n;
            }
            return null;
        }

        public virtual string CurrentId() { NetworkInterface n = Current(); return n == null ? null : n.Id; }

        public virtual int IndexOf(string id)
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                if (n.Id == id) { IPv4InterfaceProperties p = n.GetIPProperties().GetIPv4Properties(); return p == null ? -1 : p.Index; }
            return -1;
        }

        /// Elle yazilmis IPv4 DNS sunuculari; bos: otomatik (modemden)
        public virtual string Dns(string id)
        {
            object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id, "NameServer", "");
            return (Convert.ToString(v) ?? "").Trim();
        }

        /// servers null: otomatik
        public virtual void SetDns(int index, string[] servers)
        {
            if (servers == null || servers.Length == 0) { NetSh("interface ipv4 set dnsservers name=" + index + " source=dhcp"); return; }
            NetSh("interface ipv4 set dnsservers name=" + index + " source=static address=" + servers[0] + " register=primary validate=no");
            for (int i = 1; i < servers.Length; i++) NetSh("interface ipv4 add dnsservers name=" + index + " address=" + servers[i] + " index=" + (i + 1) + " validate=no");
        }

        /// Milisaniye; ulasilamazsa -1
        public virtual long Ping(IPAddress a)
        {
            using (Ping p = new Ping())
                for (int i = 0; i < 2; i++)
                    try { PingReply r = p.Send(a, 1500); if (r.Status == IPStatus.Success) return r.RoundtripTime; }
                    catch (PingException) { }
            return -1;
        }

        public virtual bool Resolve(string name)
        {
            try { return System.Net.Dns.GetHostAddresses(name).Length > 0; }
            catch (SocketException) { return false; }
        }

        /// Bos: basarili; degilse Windows'un yazdigi
        public virtual string Renew(string name)
        {
            string a = Run("ipconfig.exe", "/release \"" + name + "\""), b = Run("ipconfig.exe", "/renew \"" + name + "\"");
            return b == null ? "" : (a ?? "") + b;
        }

        static void NetSh(string args) { string e = Run("netsh.exe", args); if (e != null) throw new InvalidOperationException("Windows DNS ayarını değiştirmedi. " + e); }

        /// Hata yoksa null, varsa cikti
        static string Run(string exe, string args)
        {
            using (Process p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
            {
                string said = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode == 0 ? null : said.Trim();
            }
        }
    }

    public static class Net
    {
        public static NetAccess Access = new NetAccess();
        public static readonly string[] Fast = { "1.1.1.1", "1.0.0.1" };
        public static readonly IPAddress Internet = IPAddress.Parse("1.1.1.1");
        const string Id = "hizli-dns";

        public static string Info()
        {
            NetworkInterface n = Access.Current();
            if (n == null) return "İnternete çıkan bir bağlantı bulunamadı. Kablo ya da Wi-Fi bağlı mı?";
            IPInterfaceProperties p = n.GetIPProperties();
            List<string> mine = new List<string>(), gate = new List<string>(), dns = new List<string>();
            foreach (UnicastIPAddressInformation a in p.UnicastAddresses) if (a.Address.AddressFamily == AddressFamily.InterNetwork) mine.Add(a.Address.ToString());
            foreach (GatewayIPAddressInformation g in p.GatewayAddresses) if (g.Address.AddressFamily == AddressFamily.InterNetwork) gate.Add(g.Address.ToString());
            foreach (IPAddress d in p.DnsAddresses) if (d.AddressFamily == AddressFamily.InterNetwork) dns.Add(d.ToString());
            string kind = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? "Kablo (Ethernet)" : n.NetworkInterfaceType.ToString();
            string mac = string.Join("-", Array.ConvertAll(n.GetPhysicalAddress().GetAddressBytes(), b => b.ToString("X2")));
            return "Bağlantı: " + kind + " · " + n.Name + " · " + (n.Speed > 0 ? (n.Speed / 1000000) + " Mbit/sn" : "hız bilinmiyor") +
                "\nBu bilgisayarın adresi: " + string.Join(", ", mine.ToArray()) + "   Modem: " + string.Join(", ", gate.ToArray()) +
                "\nDNS: " + string.Join(", ", dns.ToArray()) + (Access.Dns(n.Id) == "" ? " (otomatik)" : " (elle yazılmış)") + "   Fiziksel adres: " + mac;
        }

        /// Modem, internet ve ad cozme; sorunu sade Turkceyle soyler
        public static string Test()
        {
            NetworkInterface n = Access.Current();
            if (n == null) return "Bağlantı yok: kablo takılı mı, Wi-Fi'ye bağlı mısın?";
            IPAddress gate = null;
            foreach (GatewayIPAddressInformation g in n.GetIPProperties().GatewayAddresses) if (g.Address.AddressFamily == AddressFamily.InterNetwork) { gate = g.Address; break; }
            long modem = gate == null ? -1 : Access.Ping(gate), net = Access.Ping(Internet);
            bool names = Access.Resolve("www.microsoft.com");
            string line = "Modem: " + (modem < 0 ? "yanıt yok" : modem + " ms") + " · İnternet: " + (net < 0 ? "yanıt yok" : net + " ms") + " · Adres çözme: " + (names ? "çalışıyor" : "çalışmıyor");
            string why = net >= 0 && names ? "✓ Bağlantı sağlam." + (net > 100 ? " Gecikme yüksek; oyunda takılma olabilir." : "")
                : net >= 0 ? "İnternet var ama site adları çözülmüyor: \"İnternet adres önbelleğini temizle\"yi ya da \"Hızlı DNS\"i dene."
                : modem >= 0 || names ? "Modeme ulaşılıyor ama internete çıkılamıyor: modemi kapatıp aç; düzelmezse internet sağlayıcını ara."
                : "Modem yanıt vermiyor: kabloyu ya da Wi-Fi bağlantısını kontrol et, modemi kapatıp aç. (Bazı modemler ping'e hiç yanıt vermez.)";
            return why + "\n" + line;
        }

        public static string Renew()
        {
            NetworkInterface n = Access.Current();
            if (n == null) return "İnternete çıkan bir bağlantı bulunamadı.";
            string e = Access.Renew(n.Name);
            return e == "" ? "✓ Yeni adres alındı." : "Yenilenemedi: " + e;
        }

        // ---- Hizli DNS: asil ayar araclar.txt'de "baglanti|sunucular" (bos: otomatik) ----
        public static bool FastUsable() { return Access.CurrentId() != null || FastOurs(); }
        public static bool FastOurs() { return Kept.Get(Id) != null; }

        public static bool FastOn()
        {
            string s = Kept.Get(Id), id = s != null ? s.Split('|')[0] : Access.CurrentId();
            return id != null && Access.Dns(id).StartsWith(Fast[0]);
        }

        public static void SetFast(bool on)
        {
            if (on)
            {
                string id = Access.CurrentId();
                if (id == null) throw new InvalidOperationException("İnternete çıkan bir bağlantı bulunamadı.");
                if (FastOn()) return;
                Kept.Keep(Id, id + "|" + Access.Dns(id));
                Access.SetDns(Access.IndexOf(id), Fast);
            }
            else
            {
                string s = Kept.Get(Id);
                string id = s != null ? s.Split('|')[0] : Access.CurrentId(), old = s != null ? s.Substring(s.IndexOf('|') + 1) : "";
                int index = id == null ? -1 : Access.IndexOf(id);
                // Sonradan elle baska sunucu yazilmissa ezme; baglanti artik yoksa yapacak bir sey yok
                if (index >= 0 && Access.Dns(id).StartsWith(Fast[0])) Access.SetDns(index, old == "" ? null : old.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries));
                Kept.Drop(Id);
            }
            Handy.FlushDns();
            if (FastOn() != on) throw new InvalidOperationException("Windows DNS ayarını değiştirmedi.");
        }
    }
}
