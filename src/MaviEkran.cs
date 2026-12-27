// "Mavi ekran" sekmesi (2.9): Windows olay gunlugu ve Minidump dosyalarindan cokmeler. Yalnizca okur.
// Dosyalari okumak yonetici ister; olay gunlugu istemez. Surucu tahmini BlueScreenView'in yolu gibidir: hata parametreleri, son komut adresi ve yigindaki adresler surucu listesinde aranir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class Crash
    {
        public DateTime Time;
        public uint Code;
        public ulong[] Params = new ulong[4];
        public string File = "";        // dokum dosyasi; yoksa bos
        public string Driver = "";      // buyuk olasilikla sebep olan surucu
        public List<string> Seen = new List<string>(); // yiginda gorulen suruculer
        public string Problem = "";     // dosya neden okunamadi
        public bool Shutdown;           // mavi ekran yok, beklenmedik kapanma
        public bool FromFile;           // dosya okundu
        public int Build;

        public string Key { get { return Shutdown ? "k" + Time.Ticks : File != "" ? "f" + File.ToLowerInvariant() : "e" + Time.Ticks; } }
        /// Gunlukte kaydi yok, dosyasi okunamadi: kodu bilinmiyor
        public bool Unknown { get { return !Shutdown && Code == 0; } }
        public string CodeText { get { return Shutdown ? "–" : Unknown ? "?" : "0x" + Code.ToString("X8"); } }
        public string Title { get { return Shutdown ? "Beklenmedik kapanma" : Unknown ? "Mavi ekran (kodu dosyada)" : Crashes.Name(Code); } }
        public string ParamText { get { return string.Join(", ", Params.Select(p => "0x" + p.ToString("X")).ToArray()); } }
    }

    /// Surucu listesindeki bir oge
    public class DumpModule
    {
        public string Name;
        public ulong Base, Size;
        public bool Has(ulong a) { return a >= Base && a < Base + Size; }
    }

    public static class Crashes
    {
        /// Testler sahte klasor ve gunluk verir
        public static Func<string> Folder = () =>
        {
            string d = Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\CrashControl", "MinidumpDir", ""));
            return Environment.ExpandEnvironmentVariables(d == "" ? @"%SystemRoot%\Minidump" : d);
        };
        public static Func<List<Crash>> Events = ReadEvents;

        /// 0: kapali, 1: tam, 2: cekirdek, 3: kucuk (minidump), 7: otomatik
        public static int DumpSetting()
        {
            object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\CrashControl", "CrashDumpEnabled", null);
            return v == null ? -1 : Convert.ToInt32(v);
        }

        public static List<Crash> Read()
        {
            List<Crash> all = new List<Crash>();
            try { all.AddRange(Events()); }
            catch (EventLogException) { }
            catch (UnauthorizedAccessException) { }
            // Dosyasi olup gunlukte olmayanlar da (gunluk dolunca eskileri silinir)
            string folder = Folder();
            string[] files = new string[0];
            try { if (Directory.Exists(folder)) files = Directory.GetFiles(folder, "*.dmp"); }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            foreach (string f in files)
            {
                Crash c = all.Find(x => x.File.Equals(f, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(x.File).Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase));
                if (c == null) { c = new Crash { File = f, Time = SafeTime(f) }; all.Add(c); }
                else c.File = f;
            }
            foreach (Crash c in all)
            {
                if (c.File == "" || c.Shutdown) continue;
                if (!System.IO.File.Exists(c.File)) { c.Problem = "Dosya silinmiş."; continue; }
                try
                {
                    Crash d = ParseDump(c.File);
                    if (d == null) { c.Problem = "Dosya tanınmadı ya da yarım kalmış."; continue; }
                    c.FromFile = true;
                    if (c.Code == 0) { c.Code = d.Code; c.Params = d.Params; }
                    c.Driver = d.Driver; c.Seen = d.Seen; c.Build = d.Build;
                }
                catch (UnauthorizedAccessException) { c.Problem = "Dosyayı okumak yönetici izni istiyor."; }
                catch (IOException) { c.Problem = "Dosya okunamadı."; }
            }
            all.RemoveAll(c => !c.Shutdown && c.Code == 0 && !c.FromFile && c.Problem == "Dosya silinmiş.");
            all.Sort((a, b) => b.Time.CompareTo(a.Time));
            return all;
        }

        static DateTime SafeTime(string f) { try { return System.IO.File.GetLastWriteTime(f); } catch (IOException) { return DateTime.MinValue; } catch (UnauthorizedAccessException) { return DateTime.MinValue; } }

        static List<Crash> ReadEvents()
        {
            List<Crash> all = new List<Crash>();
            const string query = "*[System[(Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] or Provider[@Name='BugCheck']) and EventID=1001]]";
            using (EventLogReader r = new EventLogReader(new EventLogQuery("System", PathType.LogName, query) { ReverseDirection = true }))
                for (EventRecord e = r.ReadEvent(); e != null && all.Count < 200; e = r.ReadEvent())
                    using (e)
                    {
                        if (e.Properties.Count < 1) continue;
                        Crash c = FromText(Convert.ToString(e.Properties[0].Value));
                        if (c == null) continue;
                        c.Time = e.TimeCreated ?? DateTime.MinValue;
                        if (e.Properties.Count > 1) c.File = Convert.ToString(e.Properties[1].Value).Trim();
                        if (!c.File.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase)) c.File = "";
                        all.Add(c);
                    }
            // Kernel-Power 41: bilgisayar duzgun kapanmadan yeniden basladi
            const string power = "*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41]]";
            using (EventLogReader r = new EventLogReader(new EventLogQuery("System", PathType.LogName, power) { ReverseDirection = true }))
                for (EventRecord e = r.ReadEvent(); e != null && all.Count < 400; e = r.ReadEvent())
                    using (e)
                    try
                    {
                        DateTime t = e.TimeCreated ?? DateTime.MinValue;
                        uint code = e.Properties.Count > 0 ? Convert.ToUInt32(e.Properties[0].Value) : 0;
                        // Mavi ekransa ayni an WER kaydi da vardir
                        if (code != 0 && all.Exists(x => !x.Shutdown && x.Code == code && Math.Abs((x.Time - t).TotalMinutes) < 15)) continue;
                        Crash c = new Crash { Time = t, Code = code, Shutdown = code == 0 };
                        for (int i = 0; i < 4 && i + 1 < e.Properties.Count; i++) c.Params[i] = Convert.ToUInt64(e.Properties[i + 1].Value);
                        all.Add(c);
                    }
                    catch (InvalidCastException) { } // eski bicim
                    catch (FormatException) { }
                    catch (OverflowException) { }
            return all;
        }

        /// "0x000000d1 (0x0000000000000004, 0x0000000000000002, 0x0, 0xfffff8002b806819)"
        public static Crash FromText(string s)
        {
            Match m = Regex.Match(s ?? "", @"0x([0-9a-fA-F]{1,8})\s*\(\s*0x([0-9a-fA-F]+)\s*,\s*0x([0-9a-fA-F]+)\s*,\s*0x([0-9a-fA-F]+)\s*,\s*0x([0-9a-fA-F]+)\s*\)");
            if (!m.Success) return null;
            Crash c = new Crash { Code = Convert.ToUInt32(m.Groups[1].Value, 16) };
            for (int i = 0; i < 4; i++) c.Params[i] = ulong.Parse(m.Groups[i + 2].Value, System.Globalization.NumberStyles.HexNumber);
            return c;
        }

        // ---- Dokum dosyasi ----
        const int MaxRead = 96 << 20; // kucuk dokumler birkac MB; tam dokumun yalnizca basi okunur

        /// Taninmazsa null
        public static Crash ParseDump(string file)
        {
            byte[] b;
            using (FileStream s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int want = (int)Math.Min(s.Length, MaxRead);
                if (s.Length > MaxRead) want = 0x2000; // buyuk dokum: yalnizca baslik
                b = new byte[want];
                int got = 0;
                while (got < want) { int n = s.Read(b, got, want - got); if (n <= 0) break; got += n; }
                if (got < want) Array.Resize(ref b, got);
            }
            return Parse(b);
        }

        public static Crash Parse(byte[] b)
        {
            if (b.Length < 0x1000) return null;
            string sig = Encoding.ASCII.GetString(b, 0, 8);
            Crash c = new Crash();
            if (sig == "PAGEDU64")
            {
                c.Build = (int)U32(b, 0x0C);
                c.Code = U32(b, 0x38);
                for (int i = 0; i < 4; i++) c.Params[i] = U64(b, 0x40 + 8 * i);
                if (b.Length >= 0x2000 + 0x50 && U32(b, 0xF98) == 4) Culprit(b, c); // 4: kucuk (triage) dokum
            }
            else if (sig == "PAGEDUMP") // 32 bit
            {
                c.Build = (int)U32(b, 0x0C);
                c.Code = U32(b, 0x20);
                for (int i = 0; i < 4; i++) c.Params[i] = U32(b, 0x24 + 4 * i);
            }
            else return null;
            return c;
        }

        static uint U32(byte[] b, long at) { return at >= 0 && at + 4 <= b.Length ? BitConverter.ToUInt32(b, (int)at) : 0; }
        static ulong U64(byte[] b, long at) { return at >= 0 && at + 8 <= b.Length ? BitConverter.ToUInt64(b, (int)at) : 0; }

        static readonly string[] Kernel = { "ntoskrnl.exe", "ntkrnlmp.exe", "ntkrnlpa.exe", "ntkrpamp.exe", "hal.dll", "halmacpi.dll" };
        public static bool IsKernel(string name) { return Kernel.Contains(name.ToLowerInvariant()); }

        /// Kucuk dokumdeki surucu listesi ve yigindan sebep olan surucuyu tahmin eder
        static void Culprit(byte[] b, Crash c)
        {
            const int t = 0x2000;
            uint context = U32(b, t + 0x0C), stack = U32(b, t + 0x28), stackSize = U32(b, t + 0x2C), list = U32(b, t + 0x30), count = U32(b, t + 0x34), pool = U32(b, t + 0x38), poolSize = U32(b, t + 0x3C);
            List<DumpModule> mods = Modules(b, list, count, pool, poolSize);
            if (mods.Count == 0) return;
            List<ulong> where = new List<ulong>();
            // Adresi parametrede veren hatalar
            int p = c.Code == 0xD1 || c.Code == 0x0A ? 3 : c.Code == 0x1E || c.Code == 0x3B || c.Code == 0x7E || c.Code == 0x8E || c.Code == 0x1000007E || c.Code == 0x1000008E ? 1 : c.Code == 0x50 || c.Code == 0xFC || c.Code == 0xBE ? 2 : -1;
            if (p >= 0) where.Add(c.Params[p]);
            if (context > 0) where.Add(U64(b, context + 0xF8)); // CONTEXT.Rip
            for (long i = 0; i < Math.Min(stackSize, 0x10000u) / 8; i++) where.Add(U64(b, stack + i * 8));
            string kernel = "";
            foreach (ulong a in where)
            {
                if (a < 0xFFFF800000000000UL) continue;
                DumpModule m = mods.Find(x => x.Has(a));
                if (m == null) continue;
                if (IsKernel(m.Name)) { if (kernel == "") kernel = m.Name; continue; }
                if (!c.Seen.Contains(m.Name)) c.Seen.Add(m.Name);
                if (c.Driver == "") c.Driver = m.Name;
            }
            if (c.Driver == "") c.Driver = kernel;
        }

        /// Kayit boyu Windows surumune gore degisebilir: adlar ve adresler tutarli olana kadar denenir
        public static List<DumpModule> Modules(byte[] b, uint list, uint count, uint pool, uint poolSize)
        {
            List<DumpModule> none = new List<DumpModule>();
            if (count == 0 || count > 2000 || list == 0 || list >= b.Length || pool == 0 || pool >= b.Length) return none;
            for (int stride = 0x88; stride <= 0xC0; stride += 8)
            {
                List<DumpModule> mods = new List<DumpModule>();
                for (int i = 0; i < count; i++)
                {
                    long e = list + (long)i * stride;
                    if (e + stride > b.Length) break;
                    uint at = U32(b, e);
                    if (at < pool || at >= pool + poolSize) break;
                    string name = DumpString(b, at);
                    ulong start = U64(b, e + 8 + 0x30), size = U32(b, e + 8 + 0x40);
                    if (name == null || start < 0xFFFF800000000000UL || size == 0 || size > 1UL << 30) break;
                    mods.Add(new DumpModule { Name = name, Base = start, Size = size });
                }
                if (mods.Count == count) return mods;
            }
            return none;
        }

        /// Uzunluk (karakter) ve UTF-16 yazi
        static string DumpString(byte[] b, long at)
        {
            uint n = U32(b, at);
            if (n == 0 || n > 260 || at + 4 + n * 2 > b.Length) return null;
            string s = Encoding.Unicode.GetString(b, (int)at + 4, (int)n * 2).TrimEnd('\0');
            if (s == "" || s.Any(ch => ch < 32 || ch > 0x7E && ch < 0xA0)) return null;
            s = s.Substring(s.LastIndexOf('\\') + 1);
            return s.Length > 2 && s.IndexOf('.') > 0 ? s : null;
        }

        // ---- Aciklamalar ----
        class Known { public string Name, Text; public Known(string n, string t) { Name = n; Text = t; } }

        static readonly Dictionary<uint, Known> Codes = new Dictionary<uint, Known>
        {
            { 0x0A, new Known("IRQL_NOT_LESS_OR_EQUAL", "Bir sürücü yasak bir bellek adresine erişti. Çoğunlukla bir sürücü hatasıdır, seyrek olarak bellek (RAM).") },
            { 0xD1, new Known("DRIVER_IRQL_NOT_LESS_OR_EQUAL", "Bir sürücü yasak bir bellek adresine erişti. Çoğunlukla ağ (Wi-Fi/Ethernet), ses, USB ya da ekran kartı sürücüsüdür.") },
            { 0x1E, new Known("KMODE_EXCEPTION_NOT_HANDLED", "Windows çekirdeğinde ya da bir sürücüde yakalanmayan bir hata oldu. Çoğunlukla sürücü, bazen bellek (RAM).") },
            { 0x3B, new Known("SYSTEM_SERVICE_EXCEPTION", "Bir sürücü ya da Windows parçası hata yaptı. Çoğunlukla ekran kartı, antivirüs ya da yeni kurulmuş bir sürücü.") },
            { 0x7E, new Known("SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "Bir sürücü yakalanmayan bir hata yaptı. Adı genelde aşağıda yazan sürücüdür.") },
            { 0x8E, new Known("KERNEL_MODE_EXCEPTION_NOT_HANDLED", "Bir sürücü yakalanmayan bir hata yaptı. Sürücü ya da bellek (RAM) sorunu olabilir.") },
            { 0x7F, new Known("UNEXPECTED_KERNEL_MODE_TRAP", "İşlemci beklenmeyen bir durumla karşılaştı. Donanım (RAM, ısınma, hız aşırtma) ya da sürücü olabilir.") },
            { 0x50, new Known("PAGE_FAULT_IN_NONPAGED_AREA", "Var olmayan bir bellek adresi okundu. Sürücü, antivirüs ya da bozuk bellek (RAM) olabilir.") },
            { 0x1A, new Known("MEMORY_MANAGEMENT", "Bellek yönetiminde ciddi bir hata. Çoğunlukla bellek (RAM) ya da sürücü. Windows Bellek Tanılama ile RAM'i dene.") },
            { 0x19, new Known("BAD_POOL_HEADER", "Bir sürücü belleği bozdu. Çoğunlukla sürücü ya da antivirüs.") },
            { 0xC2, new Known("BAD_POOL_CALLER", "Bir sürücü belleği yanlış kullandı.") },
            { 0xC5, new Known("DRIVER_CORRUPTED_EXPOOL", "Bir sürücü belleği bozdu.") },
            { 0x9F, new Known("DRIVER_POWER_STATE_FAILURE", "Uyku, uyanma ya da kapanma sırasında bir sürücü yanıt vermedi. Çoğunlukla ağ, USB, Bluetooth ya da ekran kartı sürücüsü.") },
            { 0xA0, new Known("INTERNAL_POWER_ERROR", "Güç yönetiminde hata (uyku/hazırda bekletme). Sürücü ya da BIOS güncellemesi gerekebilir.") },
            { 0xEF, new Known("CRITICAL_PROCESS_DIED", "Windows'un vazgeçilmez bir parçası kapandı. Bozuk sistem dosyası, disk hatası ya da güvenlik programı olabilir.") },
            { 0xF4, new Known("CRITICAL_OBJECT_TERMINATION", "Windows'un vazgeçilmez bir parçası kapandı. Çoğunlukla disk (SSD/HDD) ya da bağlantı kablosu sorunudur.") },
            { 0x101, new Known("CLOCK_WATCHDOG_TIMEOUT", "İşlemcinin bir çekirdeği yanıt vermedi. Isınma, hız aşırtma, BIOS ya da işlemci sorunu olabilir.") },
            { 0x116, new Known("VIDEO_TDR_FAILURE", "Ekran kartı yanıt vermedi ve yeniden başlatılamadı. Ekran kartı sürücüsünü güncelle; ısınmayı denetle.") },
            { 0x117, new Known("VIDEO_TDR_TIMEOUT_DETECTED", "Ekran kartı bir süre yanıt vermedi. Ekran kartı sürücüsü ya da ısınma.") },
            { 0x119, new Known("VIDEO_SCHEDULER_INTERNAL_ERROR", "Ekran kartı işlerinde hata. Ekran kartı sürücüsünü güncelle.") },
            { 0x10E, new Known("VIDEO_MEMORY_MANAGEMENT_INTERNAL", "Ekran kartı belleğinde hata. Ekran kartı sürücüsünü güncelle.") },
            { 0x113, new Known("VIDEO_DXGKRNL_FATAL_ERROR", "Windows'un ekran altyapısında hata. Ekran kartı sürücüsünü güncelle.") },
            { 0x124, new Known("WHEA_UNCORRECTABLE_ERROR", "Donanım hatası bildirdi: işlemci, bellek, ısınma, güç ya da hız aşırtma. Sürücü değil, donanım sorunudur.") },
            { 0x133, new Known("DPC_WATCHDOG_VIOLATION", "Bir sürücü işlemciyi çok uzun süre meşgul etti. Çoğunlukla disk (SSD) sürücüsü/yazılımı ya da eski bir sürücü.") },
            { 0x139, new Known("KERNEL_SECURITY_CHECK_FAILURE", "Bir sürücü Windows'un güvenlik denetimini bozdu. Sürücü, antivirüs ya da bellek (RAM) olabilir.") },
            { 0x13A, new Known("KERNEL_MODE_HEAP_CORRUPTION", "Bir sürücü belleği bozdu. Çoğunlukla ekran kartı ya da ses sürücüsü.") },
            { 0x154, new Known("UNEXPECTED_STORE_EXCEPTION", "Bellek sıkıştırma sırasında hata. Çoğunlukla disk (SSD) ya da antivirüs.") },
            { 0x7A, new Known("KERNEL_DATA_INPAGE_ERROR", "Diskteki veri belleğe okunamadı. Disk, kablo ya da bozuk sektör olabilir; diski denetle.") },
            { 0x77, new Known("KERNEL_STACK_INPAGE_ERROR", "Diskteki veri belleğe okunamadı. Disk ya da bellek (RAM) sorunu.") },
            { 0x24, new Known("NTFS_FILE_SYSTEM", "Dosya sisteminde hata. Diski denetle (chkdsk).") },
            { 0x7B, new Known("INACCESSIBLE_BOOT_DEVICE", "Windows açılırken diske ulaşamadı. Disk, BIOS disk ayarı (AHCI/RAID) ya da güncelleme sorunu.") },
            { 0xED, new Known("UNMOUNTABLE_BOOT_VOLUME", "Açılış diski okunamadı. Disk ya da dosya sistemi hatası.") },
            { 0xFC, new Known("ATTEMPTED_EXECUTE_OF_NOEXECUTE_MEMORY", "Bir sürücü çalıştırılmaması gereken bir belleği çalıştırdı. Sürücü ya da bellek (RAM).") },
            { 0xBE, new Known("ATTEMPTED_WRITE_TO_READONLY_MEMORY", "Bir sürücü salt okunur belleğe yazmaya çalıştı.") },
            { 0xC4, new Known("DRIVER_VERIFIER_DETECTED_VIOLATION", "Sürücü Doğrulayıcı (Driver Verifier) bir sürücüde hata buldu. Doğrulayıcı açıksa kapat: verifier /reset") },
            { 0xC000021A, new Known("STATUS_SYSTEM_PROCESS_TERMINATED", "Windows'un oturum parçası kapandı. Bozuk sistem dosyası ya da yarım kalmış güncelleme.") },
            { 0x109, new Known("CRITICAL_STRUCTURE_CORRUPTION", "Windows çekirdeğinin korunan bir yeri değişti. Sürücü, bellek (RAM) ya da zararlı yazılım olabilir.") },
            { 0x12B, new Known("FAULTY_HARDWARE_CORRUPTED_PAGE", "Bellekte (RAM) donanım hatası bulundu.") },
            { 0x14F, new Known("PDC_WATCHDOG_TIMEOUT", "Uyku/uyanma sırasında bir parça yanıt vermedi. Sürücü ya da BIOS güncellemesi.") },
            { 0x15F, new Known("CONNECTED_STANDBY_WATCHDOG_TIMEOUT_LIVEDUMP", "Modern bekleme sırasında bir sürücü yanıt vermedi.") },
            { 0x1C8, new Known("MANUALLY_INITIATED_POWER_BUTTON_HOLD", "Bilgisayar donunca güç düğmesine basılı tutuldu. Asıl sorun donmadır.") },
            { 0xE2, new Known("MANUALLY_INITIATED_CRASH", "Mavi ekran isteyerek (klavyeyle ya da bir araçla) başlatıldı.") },
            { 0x18B, new Known("SECURE_KERNEL_ERROR", "Windows'un korumalı çekirdeğinde hata. Sanallaştırma tabanlı güvenlik, BIOS ya da sürücü.") },
            { 0x1D, new Known("TRAP_CAUSE_UNKNOWN", "Nedeni bilinmeyen bir işlemci hatası. Donanım ya da sürücü.") },
        };

        public static string Name(uint code)
        {
            Known k;
            return Codes.TryGetValue(Base(code), out k) ? k.Name : "Bilinmeyen hata";
        }

        public static string Explain(uint code)
        {
            Known k;
            return Codes.TryGetValue(Base(code), out k) ? k.Text : "Bu hata kodu için açıklama yok. Kodu ve sürücü adını internette aratabilirsin.";
        }

        /// 0x1000007E gibi kodlar 0x7E ile aynidir
        static uint Base(uint code) { return code >> 28 == 1 ? code & 0x0FFFFFFF : code; }

        static readonly string[][] Drivers =
        {
            new[] { "nvlddmkm", "NVIDIA ekran kartı sürücüsü" }, new[] { "atikmdag", "AMD ekran kartı sürücüsü" }, new[] { "amdkmdag", "AMD ekran kartı sürücüsü" }, new[] { "atikmpag", "AMD ekran kartı sürücüsü" },
            new[] { "igdkmd", "Intel ekran (grafik) sürücüsü" }, new[] { "igfx", "Intel ekran (grafik) sürücüsü" }, new[] { "dxgkrnl", "Windows ekran altyapısı; asıl sebep genelde ekran kartı sürücüsü" }, new[] { "dxgmms", "Windows ekran altyapısı; asıl sebep genelde ekran kartı sürücüsü" },
            new[] { "win32k", "Windows pencere ve ekran altyapısı; ekran kartı sürücüsü ya da bozuk sistem dosyası" },
            new[] { "ntoskrnl", "Windows çekirdeği. Asıl suçlu çoğunlukla başka bir sürücü ya da bellektir (RAM)" }, new[] { "ntkrnl", "Windows çekirdeği. Asıl suçlu çoğunlukla başka bir sürücü ya da bellektir (RAM)" }, new[] { "hal.dll", "Windows donanım katmanı; BIOS ya da donanım" },
            new[] { "netwtw", "Intel Wi-Fi sürücüsü" }, new[] { "netwbw", "Intel Wi-Fi sürücüsü" }, new[] { "netwlv", "Intel Wi-Fi sürücüsü" }, new[] { "netwaw", "Intel Wi-Fi sürücüsü" }, new[] { "netwns", "Intel Wi-Fi sürücüsü" },
            new[] { "rtwlan", "Realtek Wi-Fi sürücüsü" }, new[] { "rtl8", "Realtek ağ sürücüsü" }, new[] { "rt640", "Realtek kablolu ağ sürücüsü" }, new[] { "rt68", "Realtek kablolu ağ sürücüsü" }, new[] { "rtux", "Realtek USB ağ sürücüsü" },
            new[] { "e1d", "Intel kablolu ağ sürücüsü" }, new[] { "e1i", "Intel kablolu ağ sürücüsü" }, new[] { "e1r", "Intel kablolu ağ sürücüsü" }, new[] { "e2f", "Intel kablolu ağ sürücüsü" },
            new[] { "bcmwl", "Broadcom Wi-Fi sürücüsü" }, new[] { "athw", "Qualcomm Atheros Wi-Fi sürücüsü" }, new[] { "qcamain", "Qualcomm Wi-Fi sürücüsü" }, new[] { "mtkwl", "MediaTek Wi-Fi sürücüsü" }, new[] { "mtkwecx", "MediaTek Wi-Fi sürücüsü" },
            new[] { "tcpip", "Windows ağ altyapısı; asıl sebep genelde ağ kartı sürücüsü, VPN ya da güvenlik programı" }, new[] { "ndis", "Windows ağ altyapısı; asıl sebep genelde ağ kartı sürücüsü ya da VPN" }, new[] { "netio", "Windows ağ altyapısı; ağ kartı sürücüsü, VPN ya da güvenlik programı" }, new[] { "afd", "Windows ağ altyapısı" },
            new[] { "storport", "Disk sürücüsü; SSD/disk, kablo ya da disk sürücüsü" }, new[] { "stornvme", "NVMe SSD sürücüsü; SSD yazılımı (firmware) güncellemesi gerekebilir" }, new[] { "storahci", "SATA disk sürücüsü; disk ya da kablo" }, new[] { "iastor", "Intel disk (RST) sürücüsü" }, new[] { "classpnp", "Disk sürücüsü" }, new[] { "disk.sys", "Disk sürücüsü" },
            new[] { "ntfs", "Dosya sistemi; disk hatası olabilir (chkdsk)" }, new[] { "fltmgr", "Dosya süzgeci; çoğunlukla antivirüs ya da yedekleme programı" },
            new[] { "wdfilter", "Microsoft Defender" }, new[] { "wdboot", "Microsoft Defender" }, new[] { "wdnisdrv", "Microsoft Defender" },
            new[] { "klif", "Kaspersky" }, new[] { "klhk", "Kaspersky" }, new[] { "kneps", "Kaspersky" }, new[] { "aswsp", "Avast" }, new[] { "aswsnx", "Avast" }, new[] { "aswmon", "Avast" }, new[] { "avgsp", "AVG" },
            new[] { "bdselfpr", "Bitdefender" }, new[] { "gzflt", "Bitdefender" }, new[] { "trufos", "Bitdefender" }, new[] { "eamonm", "ESET" }, new[] { "ehdrv", "ESET" }, new[] { "epfw", "ESET" }, new[] { "mbam", "Malwarebytes" }, new[] { "srtsp", "Norton" }, new[] { "symefa", "Norton" },
            new[] { "usbxhci", "USB sürücüsü; takılı bir USB aygıtı ya da sürücüsü" }, new[] { "usbhub", "USB sürücüsü" }, new[] { "ucx01000", "USB sürücüsü" }, new[] { "usbport", "USB sürücüsü" },
            new[] { "hdaudbus", "Ses sürücüsü" }, new[] { "rtkvhd", "Realtek ses sürücüsü" }, new[] { "intcaudiobus", "Intel ses sürücüsü" }, new[] { "intcdaud", "Intel ekran sesi sürücüsü" }, new[] { "intcsst", "Intel ses sürücüsü" },
            new[] { "acpi.sys", "Güç yönetimi; BIOS güncellemesi gerekebilir" }, new[] { "intelppm", "İşlemci güç yönetimi; BIOS güncellemesi gerekebilir" }, new[] { "amdppm", "İşlemci güç yönetimi; BIOS güncellemesi gerekebilir" },
            new[] { "bthport", "Bluetooth sürücüsü" }, new[] { "bthusb", "Bluetooth sürücüsü" }, new[] { "ibtusb", "Intel Bluetooth sürücüsü" },
            new[] { "vgk", "Riot Vanguard (oyun hile koruması)" }, new[] { "easyanticheat", "Easy Anti-Cheat (oyun hile koruması)" }, new[] { "bedaisy", "BattlEye (oyun hile koruması)" },
            new[] { "wintun", "VPN sürücüsü" }, new[] { "tap0901", "VPN sürücüsü" }, new[] { "vmx86", "VMware" }, new[] { "vboxdrv", "VirtualBox" }, new[] { "wdf01000", "Windows sürücü altyapısı; asıl sebep başka bir sürücü" },
        };

        public static string DriverText(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string n = name.ToLowerInvariant();
            foreach (string[] d in Drivers) if (n.StartsWith(d[0])) return d[1];
            return "";
        }

        /// Testler surucu klasorunu degistirir
        public static string DriverFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers");

        /// Bilgisayardaki surucu dosyasinin surumu ve tarihi (2.11); dosya yoksa bos
        public static string DriverInfo(string name, DateTime crash)
        {
            try
            {
                string file = Path.Combine(DriverFolder, name.Contains(".") ? name : name + ".sys");
                if (!File.Exists(file)) return "";
                System.Diagnostics.FileVersionInfo v = System.Diagnostics.FileVersionInfo.GetVersionInfo(file);
                string version = (v.FileVersion ?? "").Split(' ')[0].Trim();
                DateTime when = File.GetLastWriteTime(file);
                return "Bilgisayardaki sürümü " + (version == "" ? "bilinmiyor" : version) + ", dosya tarihi " + when.ToString("dd.MM.yyyy") + (string.IsNullOrEmpty(v.CompanyName) ? "" : " (" + v.CompanyName.Trim() + ")") + "." +
                    (crash != DateTime.MinValue && when > crash ? " Sürücü mavi ekrandan sonra güncellenmiş; sorun çözülmüş olabilir. " : " ");
            }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
            catch (ArgumentException) { return ""; }
        }

        public static string Advice(Crash c)
        {
            if (c.Shutdown) return "Bilgisayar düzgün kapanmadan yeniden başladı: elektrik kesildi, güç düğmesine basılı tutuldu ya da bilgisayar donup kaldı. Mavi ekran kaydı yok.\nSık oluyorsa: ısınmaya, güç kaynağına/adaptöre ve uyku ayarlarına bak.";
            string d = c.Driver == "" ? "" : DriverText(c.Driver);
            string s = c.Unknown ? "Bu mavi ekranın olay günlüğündeki kaydı silinmiş; hata kodu ve sebebi dosyanın içinde." : Explain(c.Code);
            if (c.Driver != "" && !IsKernel(c.Driver)) s += "\nBüyük olasılıkla sebep: " + c.Driver + (d == "" ? "" : " (" + d + ")") + ". " + DriverInfo(c.Driver, c.Time) + "Bu sürücüyü üreticisinin sitesinden güncelle; sorun yeni kurduğun bir şeyden sonra başladıysa onu kaldır.";
            else if (c.Driver != "") s += "\nDosyada yalnızca Windows çekirdeği görünüyor; asıl sebep başka bir sürücü ya da bellek (RAM) olabilir.";
            else if (c.Problem != "") s += "\n" + c.Problem + (c.Problem.Contains("yönetici") ? " Sebep olan sürücüyü görmek için yukarıdan \"Yönetici olarak aç\"a bas." : "");
            else if (c.File == "") s += "\nBu çökmenin dosyası yok; sebep olan sürücü bilinmiyor.";
            return s;
        }
    }

    public partial class MainForm
    {
        readonly Grid crashes = new Grid(0, true, "Zaman", 140, "Hata", 280, "Sebep olabilecek", 230, "Kod", 95, "Dosya", 200);
        List<Crash> crashList;
        Button crashRefresh, crashFolder, crashCopy;
        bool crashBusy;

        void SetupCrashes()
        {
            crashes.Sections = new[] { new Section("Mavi ekran", Tone.Bad), new Section("Beklenmedik kapanma (mavi ekran yok)", Tone.Warn) };
            crashes.Loose = true;
            crashes.Empty = "Sekme açılınca kayıtlar okunur…";
            crashRefresh = Tool("Yenile", LoadCrashes);
            crashFolder = Tool("Minidump klasörünü aç", () => Try(() => { string f = Crashes.Folder(); if (Directory.Exists(f)) using (Process.Start("explorer.exe", "\"" + f + "\"")) { } else Say("Minidump klasörü yok: henüz hiç mavi ekran dosyası yazılmamış."); }));
            crashCopy = Tool("Bilgiyi kopyala", () => { Crash c = crashes.Selected as Crash; if (c != null) Copy(CrashText(c)); });
            AddTab(TabCrashes, "Mavi ekran", crashes, crashRefresh, crashFolder, crashCopy);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabCrashes && crashList == null && !crashBusy) LoadCrashes(); };
        }

        public bool CrashesLoaded { get { return crashList != null && !crashBusy; } }

        void LoadCrashes()
        {
            if (crashBusy) return;
            crashBusy = true;
            crashRefresh.Enabled = false;
            crashes.Empty = "Kayıtlar okunuyor…";
            crashes.Invalidate();
            List<Crash> got = null;
            Background(() => { got = Crashes.Read(); }, () =>
            {
                crashBusy = false;
                crashRefresh.Enabled = true;
                crashList = got ?? new List<Crash>();
                crashes.Empty = "Mavi ekran ya da beklenmedik kapanma kaydı yok.";
                ShowCrashes();
            });
        }

        void ShowCrashes()
        {
            if (crashList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Crash c in crashList)
            {
                string by = c.Shutdown ? "Elektrik kesintisi ya da donma" : c.Driver != "" ? c.Driver + (Crashes.DriverText(c.Driver) == "" ? "" : " – " + Crashes.DriverText(c.Driver)) : c.Problem.Contains("yönetici") ? "Görmek için yönetici olarak aç" : "Bilinmiyor";
                rows.Add(Grid.In(c.Shutdown ? 1 : 0, Grid.Row(c.Key, c, Cell(c.Time.Ticks, c.Time.ToString("dd.MM.yyyy HH:mm")), c.Title, by, c.CodeText, c.File == "" ? "–" : Path.GetFileName(c.File))));
            }
            crashes.Show(rows);
            Describe();
        }

        static string CrashText(Crash c)
        {
            if (c.Shutdown) return c.Time.ToString("dd.MM.yyyy HH:mm") + " – Beklenmedik kapanma (Kernel-Power 41)\n" + Crashes.Advice(c);
            return c.Time.ToString("dd.MM.yyyy HH:mm") + " – " + c.Title + " (" + c.CodeText + ")\nParametreler: " + c.ParamText + (c.File == "" ? "" : "\nDosya: " + c.File) +
                (c.Seen.Count > 1 ? "\nYığında görülen sürücüler: " + string.Join(", ", c.Seen.Take(6).ToArray()) : "") + "\n" + Crashes.Advice(c);
        }

        string CrashesText()
        {
            Crash c = crashes.Selected as Crash;
            crashCopy.Enabled = c != null;
            if (c != null) return (c.Shutdown || c.Unknown ? "" : c.Title + " (" + c.CodeText + "). ") + Crashes.Advice(c);
            if (crashBusy || crashList == null) return "Kayıtlar okunuyor…";
            int blue = crashList.Count(x => !x.Shutdown), off = crashList.Count - blue;
            int setting = Crashes.DumpSetting();
            string s = blue == 0 && off == 0 ? "Bu bilgisayarda mavi ekran kaydı yok." : (blue > 0 ? blue + " mavi ekran" : "") + (blue > 0 && off > 0 ? ", " : "") + (off > 0 ? off + " beklenmedik kapanma" : "") + " kaydı var. Birini seç; ne anlama geldiği burada yazar.";
            if (setting == 0) s += "\nWindows mavi ekranda dosya yazmıyor (Gelişmiş sistem ayarları > Başlangıç ve Kurtarma > \"Küçük bellek dökümü\"); sebep olan sürücü bu yüzden bulunamaz.";
            else if (!IsAdmin && crashList.Exists(x => x.Problem.Contains("yönetici"))) s += "\nMavi ekran dosyalarını okuyup sebep olan sürücüyü bulmak için yukarıdan \"Yönetici olarak aç\"a bas.";
            else s += "\nOlay günlüğü ve Minidump klasöründen okunur; hiçbir şey silinmez.";
            return s;
        }
    }
}
