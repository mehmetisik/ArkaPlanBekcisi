// MAC adresinden cihazin ureticisi (2.11). Liste exe'nin icindedir (src/uretici.gz, Wireshark "manuf" dosyasindan): internete soru gitmez.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace ArkaPlanBekcisi
{
    public static class Vendors
    {
        static Dictionary<string, string> map;
        static readonly object gate = new object();

        public static bool Ready { get { return map != null; } }

        /// Yaklasik 60 bin satir: arka planda, gerekince bir kez yuklenir
        public static void Load()
        {
            lock (gate)
            {
                if (map != null) return;
                Dictionary<string, string> m = new Dictionary<string, string>(60000, StringComparer.Ordinal);
                try
                {
                    using (Stream s = typeof(Vendors).Assembly.GetManifestResourceStream("src/uretici.gz"))
                        if (s != null)
                            using (GZipStream z = new GZipStream(s, CompressionMode.Decompress))
                            using (StreamReader r = new StreamReader(z, Encoding.UTF8))
                            {
                                string line;
                                while ((line = r.ReadLine()) != null)
                                {
                                    int t = line.IndexOf('\t');
                                    if (t > 0) m[line.Substring(0, t)] = line.Substring(t + 1);
                                }
                            }
                }
                catch (IOException) { }
                catch (InvalidDataException) { }
                map = m;
            }
        }

        /// Liste yuklenmediyse ya da adres rastgele ise bos
        public static string Of(string mac)
        {
            Dictionary<string, string> m = map;
            if (m == null || string.IsNullOrEmpty(mac)) return "";
            string hex = new string(mac.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
            if (hex.Length < 6 || hex.StartsWith("000000")) return "";
            foreach (int n in new[] { 9, 7, 6 })
            {
                string v;
                if (hex.Length >= n && m.TryGetValue(hex.Substring(0, n), out v)) return v;
            }
            return "";
        }
    }
}
