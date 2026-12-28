// "Bilgisayarım" > "Sürücüler" (2.42): secilen aygit icin Microsoft Update Katalogu'nda yeni surum arama, yedekleyip kurma, eskisine donme.
// Hepsi dugmeyle bir kez calisir. Kataloga yalnizca aygitin donanim kimligi (uretici/model kodu) gider; seri numarasi gitmez.
// BIOS, disk denetleyicisi, yonga seti, USB denetleyicisi ve ekran karti buradan KURULMAZ, yalnizca bilgi verilir (Refuse; kullanicinin istegi).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    /// Katalogdaki bir surucu
    public class CatalogDriver
    {
        public string Id = "", Title = "", Products = "", Version = "";
        public DateTime Date = DateTime.MinValue;
        public long Size;
    }

    /// Bir aygit icin arama sonucu
    public class DriverFind
    {
        public CatalogDriver Best;      // null: uygun sonuc yok
        public bool Newer;              // surumu de tarihi de kurulu olandan ileri
        public bool Unsure;             // surum ile tarih birbirini tutmuyor
        public string Error;            // arama yapilamadi
        public List<CatalogDriver> All = new List<CatalogDriver>(); // yeni olanlar, en yenisi basta
    }

    /// catalog.update.microsoft.com. Programlar icin resmi bir arayuzu yok: sayfa degisirse Parse hata verir, asla "guncel" denmez
    public static class DriverCatalog
    {
        const string Site = "https://www.catalog.update.microsoft.com/";
        /// Testler internete cikmasin: arama metni -> sayfa; (guncelleme kimligi, dosya) indirir
        public static Func<string, string> Page;
        public static Action<string, string> Fetch;
        public static volatile bool Stop;

        static readonly string[] Buses = { @"USB\VID_", @"PCI\VEN_", @"HDAUDIO\", @"ACPI\VEN_", @"HID\VID_", @"UEFI\RES_" };

        /// Aranacak kimlikler: en ozelden genele. Aygitin adresi/seri numarasi (or. BTHENUM\DEV_...) hic kullanilmaz
        public static List<string> Queries(IEnumerable<string> hardware)
        {
            List<string> l = new List<string>();
            foreach (string id in hardware)
            {
                if (!Buses.Any(b => id.StartsWith(b, StringComparison.OrdinalIgnoreCase))) continue;
                if (id.IndexOf("&REV_", StringComparison.OrdinalIgnoreCase) >= 0 || id.IndexOf("&CC_", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                // Katalog { } isaretli aramayi reddediyor: BIOS kimligi yalin yazilir
                l.Add(id.StartsWith(@"UEFI\RES_", StringComparison.OrdinalIgnoreCase) ? id.Substring(9).Trim('{', '}') : id);
            }
            foreach (string id in hardware)
            {
                Match m = Regex.Match(id, @"^PCI\\VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}", RegexOptions.IgnoreCase);
                if (m.Success) l.Add(m.Value);
            }
            return l.Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
        }

        /// Tek kimlik: PCI'da uretici + model (butun paketleri bulur), digerlerinde en ozeli; aranamiyorsa aygitin ilk kimligi
        public static string ShownId(IEnumerable<string> hardware)
        {
            List<string> q = Queries(hardware);
            return q.Find(x => Regex.IsMatch(x, @"^PCI\\VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}$", RegexOptions.IgnoreCase)) ?? q.FirstOrDefault() ?? hardware.FirstOrDefault() ?? "";
        }

        /// Tarayicida acilacak arama. null: katalogda aranamaz ({ } iceren) ya da icinde aygitin adresi var (BTHENUM\DEV_...)
        public static string Address(IEnumerable<string> hardware)
        {
            string id = ShownId(hardware);
            if (id == "" || id.IndexOfAny(new[] { '{', '}' }) >= 0 || Regex.IsMatch(id, @"^BTH[^\\]*\\.*DEV_[0-9A-F]{12}", RegexOptions.IgnoreCase)) return null;
            return Site + "Search.aspx?q=" + Uri.EscapeDataString(id);
        }

        static string Plain(string html) { return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ").Trim(); }

        public static List<CatalogDriver> Parse(string html)
        {
            List<CatalogDriver> l = new List<CatalogDriver>();
            if (html.Contains("ctl00_catalogBody_noResultText")) return l;
            foreach (Match row in Regex.Matches(html, "<tr id=\"([0-9a-f-]{36})_R\\d+\".*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                Dictionary<string, string> cell = new Dictionary<string, string>();
                foreach (Match c in Regex.Matches(row.Value, "<td[^>]*id=\"[0-9a-f-]{36}_C(\\d)_R\\d+\"[^>]*>(.*?)</td>", RegexOptions.Singleline | RegexOptions.IgnoreCase)) cell[c.Groups[1].Value] = c.Groups[2].Value;
                if (!cell.ContainsKey("1") || !cell.ContainsKey("2") || !cell.ContainsKey("4") || !cell.ContainsKey("5")) continue;
                CatalogDriver d = new CatalogDriver { Id = row.Groups[1].Value, Title = Plain(cell["1"]), Products = Plain(cell["2"]), Version = Plain(cell["5"]) };
                DateTime.TryParseExact(Plain(cell["4"]), "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d.Date);
                Match size = Regex.Match(row.Value, "_originalSize\">(\\d+)<");
                if (size.Success) long.TryParse(size.Groups[1].Value, out d.Size);
                l.Add(d);
            }
            if (l.Count == 0) throw new InvalidOperationException("Microsoft kataloğunun sayfası beklenen biçimde değil.");
            return l;
        }

        public static List<CatalogDriver> Search(IEnumerable<string> queries)
        {
            Dictionary<string, CatalogDriver> all = new Dictionary<string, CatalogDriver>();
            foreach (string q in queries)
            {
                if (Stop) throw new InvalidOperationException("Durduruldu.");
                foreach (CatalogDriver d in Parse(Page != null ? Page(q) : Get(Site + "Search.aspx?q=" + Uri.EscapeDataString(q), null))) all[d.Id] = d;
            }
            return all.Values.ToList();
        }

        /// "25H2" -> 252. Okunamazsa eleme yapilmaz; son sozu surucunun kendi dosyasi ve Windows soyler
        public static int Release(string display)
        {
            Match m = Regex.Match(display ?? "", @"^(\d{2})H(\d)$");
            return m.Success ? int.Parse(m.Groups[1].Value) * 10 + int.Parse(m.Groups[2].Value) : 999;
        }

        /// Katalogun yazdigi Windows surumleri bu bilgisayara uyuyor mu
        public static bool Suits(string products, bool eleven, int release)
        {
            if (products.IndexOf("Windows 10", StringComparison.OrdinalIgnoreCase) >= 0) return true; // "and later"
            MatchCollection m = Regex.Matches(products, @"Windows (11|-) Client[^,]*,\s*version (\d{2})H(\d)", RegexOptions.IgnoreCase);
            foreach (Match x in m)
                if ((eleven || x.Groups[1].Value == "-") && int.Parse(x.Groups[2].Value) * 10 + int.Parse(x.Groups[3].Value) <= release) return true;
            return m.Count == 0 && eleven && products.IndexOf("Windows 11", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool Suits(string products)
        {
            string display = "", build = "";
            using (RegistryKey k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                if (k != null) { display = Convert.ToString(k.GetValue("DisplayVersion") ?? ""); build = Convert.ToString(k.GetValue("CurrentBuildNumber") ?? ""); }
            int b;
            return Suits(products, !int.TryParse(build, out b) || b >= 22000, Release(display));
        }

        public static Version Number(string s) { Version v; return Version.TryParse((s ?? "").Trim(), out v) ? v : null; }

        /// Kurulu olandan gercekten yeni mi: hem surumu buyuk hem tarihi eski degil. Windows once tarihe bakar
        public static DriverFind Judge(DriverRow d, List<CatalogDriver> found, Func<string, bool> suits)
        {
            DriverFind f = new DriverFind();
            if (d.Bios)
            {
                // Bilgisayarin yazdigi BIOS adi ile katalogun numarasi karsilastirilamaz: yalnizca tarihe bakilir
                f.Best = found.OrderByDescending(x => x.Date).FirstOrDefault();
                f.Newer = f.Best != null && d.Date != DateTime.MinValue && f.Best.Date > d.Date.AddDays(2);
                return f;
            }
            Version now = Number(d.Version);
            // Ek (Extension) ve yazilim parcalari surucunun kendisi degildir
            List<CatalogDriver> ok = found.Where(x => Number(x.Version) != null && suits(x.Products) && x.Title.IndexOf("Extension", StringComparison.OrdinalIgnoreCase) < 0 && x.Title.IndexOf("SoftwareComponent", StringComparison.OrdinalIgnoreCase) < 0)
                .OrderByDescending(x => Number(x.Version)).ThenByDescending(x => x.Date).ToList();
            f.Best = ok.FirstOrDefault();
            if (f.Best == null || now == null) { f.Unsure = f.Best != null; return f; }
            f.All = ok.Where(x => Number(x.Version) > now && x.Date != DateTime.MinValue && x.Date >= d.Date.Date.AddDays(-2)).ToList();
            f.Newer = f.All.Count > 0;
            if (f.Newer) f.Best = f.All[0];
            else f.Unsure = Number(f.Best.Version) > now;
            return f;
        }

        public static DriverFind Find(DriverRow d)
        {
            Stop = false;
            try
            {
                List<string> q = Queries(d.Hardware);
                if (q.Count == 0) return new DriverFind { Error = "bu aygıtın katalogda aranabilecek bir kimliği yok" };
                return Judge(d, Search(q), Suits);
            }
            catch (WebException e) { return new DriverFind { Error = "Microsoft kataloğuna ulaşılamadı (" + e.Message.TrimEnd('.') + ")" }; }
            catch (IOException e) { return new DriverFind { Error = "bağlantı kesildi (" + e.Message.TrimEnd('.') + ")" }; }
            catch (InvalidOperationException e) { return new DriverFind { Error = e.Message.TrimEnd('.') }; }
        }

        /// Indirme adresi yalnizca Microsoft'un sunucusunda olabilir
        public static string Link(string html)
        {
            foreach (Match m in Regex.Matches(html, "https?://[^'\"\\s]+\\.cab", RegexOptions.IgnoreCase))
            {
                Uri u;
                if (Uri.TryCreate(m.Value, UriKind.Absolute, out u) && (u.Host.EndsWith(".windowsupdate.com", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase))) return m.Value;
            }
            return null;
        }

        public static void Download(string id, string file, Action<string> step)
        {
            if (Fetch != null) { Fetch(id, file); return; }
            string body = "updateIDs=" + Uri.EscapeDataString("[{\"size\":0,\"languages\":\"\",\"uidInfo\":\"" + id + "\",\"updateID\":\"" + id + "\"}]");
            string link = Link(Get(Site + "DownloadDialog.aspx", body));
            if (link == null) throw new InvalidOperationException("Microsoft kataloğu indirme adresi vermedi.");
            HttpWebRequest r = Request(link);
            using (WebResponse a = r.GetResponse())
            using (Stream s = a.GetResponseStream())
            using (FileStream f = File.Create(file))
            {
                byte[] buffer = new byte[1 << 16];
                long done = 0, all = a.ContentLength, told = 0;
                int n;
                while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (Stop) throw new InvalidOperationException("Durduruldu.");
                    f.Write(buffer, 0, n);
                    done += n;
                    if (done > 2L << 30) throw new InvalidOperationException("Dosya beklenenden çok büyük.");
                    if (done - told > 1 << 20) { told = done; step("İndiriliyor: " + Recycle.Size(done) + (all > 0 ? " / " + Recycle.Size(all) : "") + "…"); }
                }
                if (all > 0 && done != all) throw new IOException("Dosya eksik indi.");
            }
        }

        static HttpWebRequest Request(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.Timeout = r.ReadWriteTimeout = 30000;
            r.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
            r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return r;
        }

        static string Get(string url, string post)
        {
            HttpWebRequest r = Request(url);
            if (post != null)
            {
                byte[] b = Encoding.UTF8.GetBytes(post);
                r.Method = "POST";
                r.ContentType = "application/x-www-form-urlencoded";
                r.ContentLength = b.Length;
                using (Stream s = r.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            using (WebResponse a = r.GetResponse())
            using (StreamReader s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
        }
    }

    /// Geri donmek icin saklanan bilgi: araclar.txt'de "surucu|<aygit kimligi>"
    public class DriverRecord
    {
        public const string Prefix = "surucu|";
        public string Id = "", Device = "", OldVersion = "", OldInf = "", NewVersion = "", Folder = "";
        public List<string> Infs = new List<string>(); // bizim ekledigimiz paketler (oemNN.inf)

        static string Clean(string s) { return (s ?? "").Replace('|', '/').Replace('\t', ' '); }
        public string Text() { return string.Join("|", Clean(Device), Clean(OldVersion), Clean(OldInf), Clean(NewVersion), string.Join(",", Infs.ToArray()), Clean(Folder)); }

        public static DriverRecord Read(string id)
        {
            string v = Kept.Get(Prefix + id);
            return v == null ? null : Of(id, v);
        }

        static DriverRecord Of(string id, string value)
        {
            string[] p = value.Split('|');
            if (p.Length != 6) return null;
            return new DriverRecord { Id = id, Device = p[0], OldVersion = p[1], OldInf = p[2], NewVersion = p[3], Infs = p[4].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList(), Folder = p[5] };
        }

        public static List<DriverRecord> All() { return Kept.Starting(Prefix).Select(k => Of(k.Key.Substring(Prefix.Length), k.Value)).Where(r => r != null).ToList(); }
        public void Save() { Kept.Put(Prefix + Id, Text()); }
        public void Drop() { Kept.Drop(Prefix + Id); }
    }

    public class DriverResult { public bool Ok, Restart; public string Text = ""; }

    /// Kurma ve geri donme. pnputil ve expand Migration.Run'dan gecer (testlerde Migration.Runner)
    public static class DriverSetup
    {
        /// Testler: aygitin su anki surucusu, imzalayan (null: imza gecersiz), eklenmis paketler
        public static Func<string, DriverRow> Current;
        public static Func<string, string> Signer;
        public static Func<List<string>> Packages;
        public static string BackupRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"ArkaPlanBekcisi\SurucuYedek");
        public static int Patience = 12000;
        /// Yonetici olarak acilan klasor: ayni kullanicinin siradan programlari icine dosya koyamaz
        public static string WorkRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");

        static readonly HashSet<string> Locked = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "FIRMWARE", "SYSTEM", "COMPUTER", "PROCESSOR", "SCSIADAPTER", "HDC", "DISKDRIVE", "VOLUME", "VOLUMESNAPSHOT", "SECURITYDEVICES", "USB", "EXTENSION", "SOFTWARECOMPONENT" };

        /// Buradan kurulmamasinin sebebi; null: kurulabilir. Bu listeyi GEVSETMEYIN
        public static string Refuse(DriverRow d)
        {
            if (d.Bios || d.Class.Equals("FIRMWARE", StringComparison.OrdinalIgnoreCase)) return "BIOS ve donanım yazılımı buradan kurulmaz: yarıda kalırsa bilgisayar bir daha açılmayabilir. Yalnızca bilgi verilir.";
            if (d.Class.Equals("DISPLAY", StringComparison.OrdinalIgnoreCase)) return "Ekran kartı sürücüsünü üreticinin kendi sitesinden kur (Intel, AMD, NVIDIA); katalogdaki çoğu zaman geriden gelir.";
            if (d.Class == "" || Locked.Contains(d.Class)) return "Bilgisayarın açılması ya da diskler buna bağlı olabilir; buradan kurulmaz, yalnızca bilgi verilir.";
            if (d.Microsoft) return "Windows'un kendi sürücüsü; Windows Update günceller.";
            if (d.Id == "" || !Regex.IsMatch(d.Inf, @"^oem\d+\.inf$", RegexOptions.IgnoreCase)) return "Şimdiki sürücü yedeklenemediği için buradan değiştirilmez.";
            return null;
        }

        static string Who(string file) { return Signer != null ? Signer(file) : Signature.Signer(file); }
        static DriverRow Now(string id) { return Current != null ? Current(id) : Drivers.One(id); }

        static List<string> Added()
        {
            if (Packages != null) return Packages();
            return Directory.GetFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF"), "oem*.inf").Select(f => Path.GetFileName(f).ToLowerInvariant()).ToList();
        }

        static int Pnp(string args) { return Migration.Run(Migration.System32("pnputil.exe"), args, 600); }
        static bool Fine(int code) { return code == 0 || code == 3010; }

        /// Surucu dosyasi (.inf) bu aygiti, bu tur aygiti ve 64 bit Windows'u taniyor mu; surumunu de verir
        public static bool Matches(string text, DriverRow d, out string version)
        {
            version = "";
            Match c = Regex.Match(text, @"^\s*Class\s*=\s*""?([^""\s;]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            Match v = Regex.Match(text, @"^\s*DriverVer\s*=\s*[\d/ ]+,\s*([\d.]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (!c.Success || !v.Success || !c.Groups[1].Value.Equals(d.Class, StringComparison.OrdinalIgnoreCase)) return false;
            if (text.IndexOf("NTamd64", StringComparison.OrdinalIgnoreCase) < 0) return false;
            version = v.Groups[1].Value;
            foreach (string id in d.Hardware.Concat(DriverCatalog.Queries(d.Hardware)))
                if (Regex.IsMatch(text, @",\s*""?" + Regex.Escape(id) + @"""?\s*(,|;|\r|\n|$)", RegexOptions.IgnoreCase)) return true;
            return false;
        }

        /// Indirir, imzasina bakar, acar ve uygun .inf dosyasini bulur. Bilgisayarda hicbir sey degistirmez
        public static string Prepare(DriverRow d, CatalogDriver c, string work, Action<string> step, out string version)
        {
            string cab = Path.Combine(work, "surucu.cab"), open = Path.Combine(work, "acik");
            if (File.Exists(cab)) File.Delete(cab);
            if (Directory.Exists(open)) Directory.Delete(open, true);
            Directory.CreateDirectory(open);
            step("Sürücü Microsoft'tan indiriliyor…");
            DriverCatalog.Download(c.Id, cab, step);
            step("İmzası denetleniyor…");
            string who = Who(cab);
            if (who == null || !who.Contains("O=Microsoft Corporation")) throw new InvalidOperationException("İnen dosyada geçerli Microsoft imzası yok; kurulmadı.");
            if (Migration.Run(Migration.System32("expand.exe"), "-F:* \"" + cab + "\" \"" + open + "\"", 300) != 0) throw new InvalidOperationException("İnen paket açılamadı.");
            foreach (string inf in Directory.GetFiles(open, "*.inf", SearchOption.AllDirectories))
                if (Matches(File.ReadAllText(inf), d, out version)) return inf;
            version = "";
            return null;
        }

        public static DriverResult Install(DriverRow d, DriverFind f, Action<string> step, Action sealing)
        {
            string no = Refuse(d);
            if (no != null) throw new InvalidOperationException(no);
            if (!f.Newer || f.All.Count == 0) throw new InvalidOperationException("Kurulacak daha yeni bir sürücü yok.");
            DriverCatalog.Stop = false;
            string work = Path.Combine(WorkRoot, "ArkaPlanBekcisi-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                string inf = null, version = "";
                // Ayni surumun baska paketleri olabilir: aygita uyan ilk uc paket denenir
                foreach (CatalogDriver c in f.All.Take(3))
                {
                    inf = Prepare(d, c, work, step, out version);
                    if (inf != null && DriverCatalog.Number(version) != null && DriverCatalog.Number(version) > DriverCatalog.Number(d.Version)) break;
                    inf = null;
                }
                if (inf == null) throw new InvalidOperationException("Katalogdaki paketler bu aygıta uymuyor; hiçbir şey kurulmadı.");
                if (DriverCatalog.Stop) throw new InvalidOperationException("Durduruldu; hiçbir şey kurulmadı.");
                sealing(); // buradan sonra yarida kesilmez

                step("Şimdiki sürücü yedekleniyor…");
                string folder = Path.Combine(BackupRoot, DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + " " + Path.GetFileNameWithoutExtension(d.Inf));
                Directory.CreateDirectory(folder);
                int code = Pnp("/export-driver " + d.Inf + " \"" + folder + "\"");
                if (code != 0 || Directory.GetFiles(folder, "*.inf", SearchOption.AllDirectories).Length == 0) throw new InvalidOperationException("Şimdiki sürücü yedeklenemedi (hata " + code + "); yenisi kurulmadı.");

                DriverRecord before = DriverRecord.Read(d.Id), r = DriverRecord.Read(d.Id) ?? new DriverRecord { Id = d.Id, Device = d.Device, OldVersion = d.Version, OldInf = d.Inf, Folder = folder };
                r.NewVersion = version;
                r.Save(); // once kayit, sonra degisiklik
                step("Yeni sürücü kuruluyor; aygıt kısa süre kopabilir…");
                List<string> had = Added();
                code = Pnp("/add-driver \"" + inf + "\" /install");
                List<string> added = Added().Except(had).ToList();
                DriverRow now = Await(d.Id, version);
                bool on = now != null && now.Version == version;
                if (on && !added.Contains(now.Inf.ToLowerInvariant()) && now.Inf != "" && !had.Contains(now.Inf.ToLowerInvariant())) added.Add(now.Inf.ToLowerInvariant());
                if (on || code == 3010 && added.Count > 0)
                {
                    r.Infs = r.Infs.Union(added).ToList();
                    r.Save();
                    return new DriverResult { Ok = true, Restart = code == 3010, Text = "✓ Kuruldu: " + d.Version + " yerine " + version + "." + (code == 3010 ? " Tamamlanması için bilgisayarı yeniden başlat." : "") + " Eskisi yedekte; \"Eski sürücüye dön\" ile geri gelir." };
                }
                // Windows aygita uygun bulmadi: ekledigimiz paketi ve kaydi geri al
                foreach (string x in added) Pnp("/delete-driver " + x);
                if (before == null) r.Drop(); else before.Save();
                return new DriverResult { Text = "Kurulamadı" + (Fine(code) || code == 259 ? ": Windows bu sürücüyü aygıta uygun bulmadı" : " (hata " + code + ")") + ". Aygıt " + (now == null ? "şu an görünmüyor; \"Yenile\"ye bas." : "eski sürücüsüyle (" + now.Version + ") çalışıyor.") };
            }
            finally
            {
                try { Directory.Delete(work, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// Aygit yeniden baslarken bir sure gorunmeyebilir
        static DriverRow Await(string id, string version)
        {
            DateTime end = DateTime.Now.AddMilliseconds(Patience);
            while (true)
            {
                DriverRow d = Now(id);
                if (d != null && d.Version == version || DateTime.Now >= end) return d;
                Thread.Sleep(Math.Min(1000, Patience / 4 + 1));
            }
        }

        /// Baska yolla degismis surucuye dokunulmaz
        public const string Foreign = "Sürücü bu arada başka bir yolla değişmiş; dokunulmadı.";

        /// Yalnizca bizim ekledigimiz paketleri kaldirir; Windows aygita yedekteki (eski) surucuyu yeniden baglar
        public static DriverResult Back(string id, Action<string> step)
        {
            DriverRecord r = DriverRecord.Read(id);
            if (r == null) return new DriverResult { Text = "Bu aygıt için saklanmış eski sürücü yok." };
            DriverRow now = Now(id);
            if (now == null) return new DriverResult { Text = "Aygıt şu an görünmüyor; takıp ya da açıp yeniden dene." };
            // Kurulum yeniden baslatmayi bekliyorsa surum hala eskidir ama paketimiz duruyordur
            bool waiting = now.Version == r.OldVersion && r.Infs.Any(x => Added().Contains(x.ToLowerInvariant()));
            if (now.Version == r.OldVersion && !waiting) { r.Drop(); return new DriverResult { Ok = true, Text = "✓ Aygıt zaten eski sürücüsünü (" + r.OldVersion + ") kullanıyor." }; }
            List<string> infs = r.Infs.ToList();
            if (infs.Count == 0 && now.Version == r.NewVersion && !now.Inf.Equals(r.OldInf, StringComparison.OrdinalIgnoreCase)) infs.Add(now.Inf); // kurulum yarida kesilmis
            if (!waiting && !infs.Contains(now.Inf, StringComparer.OrdinalIgnoreCase) || infs.Any(x => !Regex.IsMatch(x, @"^oem\d+\.inf$", RegexOptions.IgnoreCase))) return new DriverResult { Text = Foreign };
            bool saved = Directory.Exists(r.Folder) && Directory.GetFiles(r.Folder, "*.inf", SearchOption.AllDirectories).Length > 0;
            if (saved)
            {
                step("Yedekteki sürücü hazırlanıyor…");
                int c = Pnp("/add-driver \"" + r.Folder + "\\*.inf\" /subdirs");
                if (!Fine(c) && c != 259 && !Added().Contains(r.OldInf.ToLowerInvariant())) return new DriverResult { Text = "Yedekteki sürücü eklenemedi (hata " + c + "); hiçbir şey değiştirilmedi." };
            }
            else if (!Added().Contains(r.OldInf.ToLowerInvariant())) return new DriverResult { Text = "Yedek klasörü bulunamadı: " + r.Folder + ". Hiçbir şey değiştirilmedi." };
            step("Eski sürücüye dönülüyor; aygıt kısa süre kopabilir…");
            bool restart = false;
            foreach (string inf in Enumerable.Reverse(infs))
            {
                int c = Pnp("/delete-driver " + inf + " /uninstall");
                restart |= c == 3010;
                if (!Fine(c)) return new DriverResult { Text = "Yeni sürücü kaldırılamadı (hata " + c + ")." };
            }
            now = Await(id, r.OldVersion);
            if (now != null && now.Version == r.OldVersion) { r.Drop(); return new DriverResult { Ok = true, Restart = restart, Text = "✓ Eski sürücüye dönüldü (" + r.OldVersion + ")." + (restart ? " Tamamlanması için bilgisayarı yeniden başlat." : "") }; }
            if (restart) return new DriverResult { Ok = true, Restart = true, Text = "Yeni sürücü kaldırıldı. Eskisinin yerleşmesi için bilgisayarı yeniden başlat." };
            return new DriverResult { Text = "Yeni sürücü kaldırıldı ama aygıt " + (now == null ? "görünmüyor" : now.Version + " sürümünü kullanıyor") + ". Bilgisayarı yeniden başlatıp bak; yedek: " + r.Folder };
        }

        /// Eski surume baska yolla (ya da yeniden baslatinca) donmus aygitlarin kaydi kapanir
        public static void Tidy(List<DriverRow> all)
        {
            foreach (DriverRecord r in DriverRecord.All())
                if (all.Exists(d => d.Id == r.Id && d.Version == r.OldVersion && d.Version != r.NewVersion) && !r.Infs.Any(x => Added().Contains(x.ToLowerInvariant()))) r.Drop();
        }
    }

    /// BIOS satiri: yalnizca okur
    public static class BiosInfo
    {
        static bool Empty(string s) { return s == "" || s.StartsWith("Default", StringComparison.OrdinalIgnoreCase) || s.StartsWith("To be filled", StringComparison.OrdinalIgnoreCase) || s.StartsWith("System ", StringComparison.OrdinalIgnoreCase); }

        static void Each(string query, Action<Func<string, string>> a)
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(query))
            using (ManagementObjectCollection c = s.Get())
                foreach (ManagementBaseObject o in c) using (o) a(n => Convert.ToString(o[n] ?? "").Trim());
        }

        public static DriverRow Read()
        {
            DriverRow d = new DriverRow { Bios = true, Id = "BIOS", Kind = "BIOS", Class = "FIRMWARE" };
            try
            {
                string maker = "", model = "";
                Each("SELECT Manufacturer, Model FROM Win32_ComputerSystem", o => { maker = o("Manufacturer"); model = o("Model"); });
                if (Empty(maker) || Empty(model)) Each("SELECT Manufacturer, Product FROM Win32_BaseBoard", o => { maker = o("Manufacturer"); model = o("Product"); });
                d.Device = ("BIOS – " + maker + " " + model).Trim();
                d.Maker = (maker + " " + model).Trim();
                Each("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS", o =>
                {
                    d.Provider = o("Manufacturer");
                    d.Version = o("SMBIOSBIOSVersion");
                    string date = o("ReleaseDate");
                    if (date != "") try { d.Date = ManagementDateTimeConverter.ToDateTime(date).Date; }
                        catch (ArgumentOutOfRangeException) { }
                });
                // Anakartin kendi yazilim kimligi (UEFI ESRT, tur 1: sistem)
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\UEFI\ESRT"))
                    if (k != null)
                        foreach (string name in k.GetSubKeyNames())
                            using (RegistryKey x = k.OpenSubKey(name))
                                if (x != null && 1.Equals(x.GetValue("Type"))) d.Hardware = new[] { @"UEFI\RES_" + name };
            }
            catch (ManagementException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            return d.Version == "" ? null : d;
        }
    }

    public partial class MainForm
    {
        Button driverFind, driverInstall, driverBack, driverWeb;
        readonly Dictionary<string, DriverFind> driverFinds = new Dictionary<string, DriverFind>();
        readonly Dictionary<string, string> driverSaid = new Dictionary<string, string>();
        string driverStep;      // suren isin adimi
        bool driverWorking, driverSealed;
        public bool DriverWorking { get { return driverWorking; } }

        void SetupDriverTools()
        {
            driverFind = Tool("Yeni sürüm ara", FindDriver);
            driverFind.AccessibleName = "Sürücünün yeni sürümünü ara";
            driverInstall = Tool("Yedekle ve kur…", InstallDriver);
            driverBack = Tool("Eski sürücüye dön…", () => { DriverRow d = drivers.Selected as DriverRow; if (d != null) DriverGoBack(d.Id, true); });
            driverWeb = Tool("İnternette ara", SearchDriverWeb);
            driverWeb.AccessibleName = "Üreticinin sayfasını internette ara";
        }

        void DriverStep(string s) { BeginInvoke(new Action(() => { if (driverWorking) { driverStep = s; Describe(); } })); }

        void DriverStart(string s) { driverWorking = true; driverSealed = false; driverStep = s; Describe(); }
        void DriverDone() { driverWorking = false; driverStep = null; }

        void FindDriver()
        {
            DriverRow d = drivers.Selected as DriverRow;
            if (d == null || driverWorking || driverBusy) return;
            DriverFind f = null;
            driverSaid.Remove(d.Id);
            DriverStart("Microsoft'un sürücü kataloğunda aranıyor…");
            Background(() => { f = DriverCatalog.Find(d); }, () =>
            {
                DriverDone();
                if (f != null) driverFinds[d.Id] = f;
                ShowDrivers();
            });
        }

        void InstallDriver()
        {
            DriverRow d = drivers.Selected as DriverRow;
            DriverFind f;
            if (d == null || driverWorking || driverBusy || DriverSetup.Refuse(d) != null || !driverFinds.TryGetValue(d.Id, out f) || !f.Newer) return;
            if (!IsAdmin && !PretendAdmin) { Denied("Sürücü kurmak yönetici izni istiyor."); return; }
            if (!Ask(d.Device + "\n\nŞimdiki: " + d.Version + " (" + DriverDate(d.Date) + ")\nYeni: " + f.Best.Version + " (" + DriverDate(f.Best.Date) + ")" + (f.Best.Size > 0 ? ", " + Recycle.Size(f.Best.Size) : "") +
                "\n\nÖnce şimdiki sürücü yedeklenir, sonra yenisi Microsoft'tan indirilip kurulur. Aygıt birkaç saniye kopabilir; Bluetooth ya da ağ aygıtıysa klavye, fare, kulaklık veya internet kısa süre gidebilir.\n\nAygıt sorunsuz çalışıyorsa güncellemen gerekmez. Kurulsun mu?")) return;
            DriverResult r = null;
            string error = null;
            DriverStart("Hazırlanıyor…");
            Background(() =>
            {
                try { r = DriverSetup.Install(d, f, DriverStep, () => driverSealed = true); }
                catch (Exception x) { if (!Expected(x)) throw; error = x.Message; }
            }, () =>
            {
                DriverDone();
                driverSaid[d.Id] = r != null ? r.Text : "Kurulmadı: " + (error ?? "beklenmeyen hata");
                if (r != null && r.Ok) driverFinds.Remove(d.Id);
                LoadDrivers();
                if (r == null || !r.Ok || r.Restart) Say(d.Device + "\n\n" + driverSaid[d.Id]);
            });
        }

        /// "Eski sürücüye dön" ve "Geri al" sayfasi
        void DriverGoBack(string id, bool ask)
        {
            DriverRecord r = DriverRecord.Read(id);
            if (r == null || driverWorking || driverBusy) return;
            if (!IsAdmin && !PretendAdmin) { Denied("Eski sürücüye dönmek yönetici izni istiyor."); return; }
            if (ask && !Ask(r.Device + "\n\n" + r.NewVersion + " kaldırılıp eski sürücü (" + r.OldVersion + ") geri konsun mu?\n\nAygıt birkaç saniye kopabilir.")) return;
            DriverResult b = null;
            string error = null;
            DriverStart("Hazırlanıyor…");
            driverSealed = true;
            Background(() =>
            {
                try { b = DriverSetup.Back(id, DriverStep); }
                catch (Exception x) { if (!Expected(x)) throw; error = x.Message; }
            }, () =>
            {
                DriverDone();
                driverSaid[id] = b != null ? b.Text : "Dönülemedi: " + (error ?? "beklenmeyen hata");
                driverFinds.Remove(id);
                undoResult = r.Device + ": " + driverSaid[id];
                LoadDrivers();
                Changed();
                if (b != null && b.Text == DriverSetup.Foreign)
                {
                    OpenChange o = OpenChanges().Find(x => x.Id == DriverRecord.Prefix + id);
                    if (o != null && Ask(r.Device + "\n\n" + DriverSetup.Foreign + "\n\nEski sürücü kaydı listeden kaldırılsın mı? Yedek klasörü silinmez:\n" + r.Folder)) { Journal.Left(o, "Sürücü olduğu gibi bırakıldı; yedek: " + r.Folder); r.Drop(); Changed(); ShowDrivers(); }
                }
                else if (b == null || !b.Ok || b.Restart) Say(r.Device + "\n\n" + driverSaid[id]);
            });
        }

        void DriverChanges(List<OpenChange> all)
        {
            foreach (DriverRecord r in DriverRecord.All())
            {
                string id = r.Id, key = DriverRecord.Prefix + r.Id;
                all.Add(new OpenChange
                {
                    Id = key, Name = "Bilgisayarım › Sürücüler › " + r.Device, Old = "Sürücü " + r.OldVersion, New = "Sürücü " + r.NewVersion, Admin = true,
                    Undo = () => { DriverResult b = DriverSetup.Back(id, s => { }); if (!b.Ok) throw new InvalidOperationException(b.Text); },
                    Still = () => Kept.Get(key) != null, Slow = () => DriverGoBack(id, false)
                });
            }
        }

        void SearchDriverWeb()
        {
            DriverRow d = drivers.Selected as DriverRow;
            if (d == null) return;
            OpenProgram("https://www.google.com/search?q=" + Uri.EscapeDataString(d.Bios ? d.Maker + " BIOS update" : d.Device + " driver download"), "");
        }

        static string DriverDate(DateTime t) { return t == DateTime.MinValue ? "tarihi bilinmiyor" : t.ToString("dd.MM.yyyy"); }

        object DriverFoundCell(DriverRow d)
        {
            DriverFind f;
            if (!driverFinds.TryGetValue(d.Id, out f)) return "";
            if (f.Error != null) return new Badge("Aranamadı", Tone.Idle);
            if (d.Version == "" && f.Best != null) return new Badge("Katalogda var", Tone.Warn);
            if (f.Newer) return new Badge(d.Bios ? "Olabilir" : f.Best.Version, Tone.Warn);
            return f.Best == null ? new Badge("Katalogda yok", Tone.Idle) : f.Unsure ? new Badge("Belirsiz", Tone.Idle) : new Badge("Yenisi yok", Tone.Good);
        }

        void DriverButtons(DriverRow d)
        {
            DriverFind f = null;
            bool free = d != null && !driverWorking && !driverBusy;
            if (d != null) driverFinds.TryGetValue(d.Id, out f);
            driverRefresh.Enabled = !driverBusy && !driverWorking;
            driverFind.Enabled = free && d.Id != "";
            driverInstall.Enabled = free && f != null && f.Newer && DriverSetup.Refuse(d) == null;
            driverBack.Enabled = free && !d.Bios && DriverRecord.Read(d.Id) != null;
            driverWeb.Enabled = d != null;
        }

        /// Secili satirin arama sonucu; null: henuz aranmadi
        string DriverFindText(DriverRow d)
        {
            DriverFind f;
            string said;
            if (driverSaid.TryGetValue(d.Id, out said)) return said;
            if (!driverFinds.TryGetValue(d.Id, out f)) return null;
            if (f.Error != null) return "Arama yapılamadı: " + f.Error + ". Güncel olup olmadığı bilinmiyor.";
            if (d.Bios)
                return f.Best == null ? "Microsoft'un kataloğunda bu bilgisayar için BIOS yok. Bu, BIOS'un güncel olduğu anlamına gelmez; üreticinin sitesine bak (\"İnternette ara\")."
                    : (f.Newer ? "Katalogda daha yeni tarihli bir BIOS var: " : "Katalogda daha yenisi görünmüyor. Oradaki: ") + f.Best.Version + ", " + DriverDate(f.Best.Date) + "." + (f.Newer ? " Üreticinin sitesinden doğrula." : "");
            if (f.Best == null) return "Microsoft'un kataloğunda bu aygıt için uygun sürücü yok. Üreticinin sitesinde olabilir.";
            if (d.Version == "") return "Katalogda bu aygıt için sürücü var: " + f.Best.Version + ", " + DriverDate(f.Best.Date) + ". Yedeklenecek eski sürücü olmadığı için buradan kurulmaz; sağ tıklayıp \"Katalogda ara\" ile bakabilirsin.";
            if (f.Newer) { string no = DriverSetup.Refuse(d); return "Yeni sürüm var: " + f.Best.Version + ", " + DriverDate(f.Best.Date) + (no == null ? ". Aygıt sorun çıkarıyorsa \"Yedekle ve kur\"; sorunsuzsa gerekmez." : ". " + no); }
            if (f.Unsure) return "Katalogdaki " + f.Best.Version + " (" + DriverDate(f.Best.Date) + ") gerçekten daha yeni mi belli değil; önerilmez.";
            return "Katalogda daha yenisi yok (oradaki: " + f.Best.Version + ", " + DriverDate(f.Best.Date) + ").";
        }

        void DriverMenu(ContextMenuStrip m, DriverRow d)
        {
            Item(m, "Yeni sürüm ara", driverFind.Enabled, FindDriver);
            Item(m, "Yedekle ve kur…", driverInstall.Enabled, InstallDriver);
            Item(m, "Eski sürücüye dön…", driverBack.Enabled, () => DriverGoBack(d.Id, true));
            Line(m);
            string id = d.ShownId, address = DriverCatalog.Address(d.Hardware);
            Item(m, "Kimliği kopyala" + (id == "" ? "" : " (" + (id.Length > 45 ? id.Substring(0, 45) + "…" : id).Replace("&", "&&") + ")"), id != "", () => Copy(id));
            Item(m, "Bütün kimliklerini kopyala (" + d.Hardware.Length + ")", d.Hardware.Length > 1, () => Copy(string.Join("\r\n", d.Hardware)));
            Item(m, address != null ? "Katalogda ara (tarayıcıda aç)" : "Katalogda ara (bu kimlik orada aranamaz)", address != null, () => OpenProgram(address, ""));
            Item(m, "Üreticinin sayfasını internette ara", true, SearchDriverWeb);
            Line(m);
            Item(m, "Bilgiyi kopyala", true, () => Copy(details[tabs.SelectedIndex].Text));
        }
    }
}
