// "Diskler" > "Disk sağlığı" ve "Disk alanı" (2.11). Buradaki tarama yalnizca okur; silme ve tasima YerAc.cs'de (2.41).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class DiskFact
    {
        public int Disk, Order;
        public string Name = "", Value = "", Note = "";
        public Tone Tone = Tone.Good;
    }

    public static class DiskHealth
    {
        /// Testler sahte bilgi verir
        public static Func<List<DiskFact>> Fake;
        public static bool Denied;
        public static List<string> Names = new List<string>();

        public static List<DiskFact> Read()
        {
            Denied = false;
            if (Fake != null) return Fake();
            List<DiskFact> all = new List<DiskFact>();
            List<string> names = new List<string>();
            const string scope = @"root\Microsoft\Windows\Storage";
            Dictionary<string, int> index = new Dictionary<string, int>();
            try
            {
                Each(scope, "SELECT DeviceId, FriendlyName, MediaType, BusType, Size, HealthStatus, OperationalStatus FROM MSFT_PhysicalDisk", o =>
                {
                    int d = names.Count;
                    index[S(o, "DeviceId")] = d;
                    ulong media = U(o, "MediaType"), bus = U(o, "BusType"), health = U(o, "HealthStatus");
                    string kind = media == 4 ? "SSD" : media == 3 ? "HDD (döner disk)" : "Disk";
                    string via = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : bus == 12 ? "SD kart" : "";
                    names.Add(S(o, "FriendlyName") + " – " + Machine.Size(U(o, "Size")) + " " + kind + (via == "" ? "" : ", " + via));
                    Add(all, d, "Genel sağlık", health == 0 ? "İyi" : health == 1 ? "Uyarı var" : "Sorunlu", health == 0 ? Tone.Good : health == 1 ? Tone.Warn : Tone.Bad,
                        health == 0 ? "Windows bu diskte sorun görmüyor." : "Windows bu diskte sorun görüyor: önemli dosyalarını hemen yedekle.");
                    ushort[] op = null;
                    try { op = o["OperationalStatus"] as ushort[]; }
                    catch (ManagementException) { }
                    if (op != null && op.Any(x => x != 2)) Add(all, d, "Çalışma durumu", string.Join(", ", op.Select(OpText).ToArray()), Tone.Warn, "Disk tam olarak normal çalışmıyor.");
                });
            }
            catch (ManagementException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            try
            {
                Each(scope, "SELECT * FROM MSFT_StorageReliabilityCounter", o =>
                {
                    int d;
                    if (!index.TryGetValue(S(o, "DeviceId"), out d)) return;
                    ulong wear = U(o, "Wear"), temp = U(o, "Temperature"), tmax = U(o, "TemperatureMax"), hours = U(o, "PowerOnHours");
                    ulong readBad = U(o, "ReadErrorsUncorrected"), writeBad = U(o, "WriteErrorsUncorrected"), readAll = U(o, "ReadErrorsTotal"), writeAll = U(o, "WriteErrorsTotal"), cycles = U(o, "StartStopCycleCount");
                    if (wear > 0 || S(o, "Wear") == "0")
                        Add(all, d, "Yıpranma", "%" + wear + " (kalan ömür yaklaşık %" + (100 - Math.Min(100, wear)) + ")", wear >= 90 ? Tone.Bad : wear >= 70 ? Tone.Warn : Tone.Good,
                            wear >= 90 ? "SSD ömrünün sonuna yaklaşmış: yenisini düşün, yedeğini al." : wear >= 70 ? "SSD epey yıpranmış; yedeklerini düzenli al." : "SSD'nin yazılabilir ömrünün ne kadarının kullanıldığı.");
                    if (temp > 0)
                        Add(all, d, "Sıcaklık", temp + " °C" + (tmax > 0 ? " (izin verilen en çok " + tmax + " °C)" : ""), temp >= 70 ? Tone.Bad : temp >= 55 ? Tone.Warn : Tone.Good,
                            temp >= 55 ? "Disk ısınıyor; bilgisayarın havalandırmasına bak." : "Normal sıcaklık.");
                    if (hours > 0) Add(all, d, "Çalışma süresi", hours.ToString("N0") + " saat (yaklaşık " + (hours / 24.0 / 365).ToString("0.0") + " yıl)", Tone.Good, "Diskin bugüne kadar açık kaldığı toplam süre.");
                    if (cycles > 0) Add(all, d, "Açılıp kapanma", cycles.ToString("N0") + " kez", Tone.Good, "");
                    if (S(o, "ReadErrorsUncorrected") != "" || S(o, "WriteErrorsUncorrected") != "")
                        Add(all, d, "Düzeltilemeyen hata", (readBad + writeBad) + " (okuma " + readBad + ", yazma " + writeBad + ")", readBad + writeBad > 0 ? Tone.Bad : Tone.Good,
                            readBad + writeBad > 0 ? "Disk bazı verileri okuyamamış ya da yazamamış: önemli dosyalarını hemen yedekle." : "Diskte veri kaybettiren hata görülmemiş.");
                    else if (readAll + writeAll > 0)
                        Add(all, d, "Düzeltilen hata", (readAll + writeAll).ToString("N0"), Tone.Good, "Disk bunları kendisi düzeltmiş; artarsa dikkat et.");
                });
            }
            catch (ManagementException e) { if (e.ErrorCode == ManagementStatus.AccessDenied) Denied = true; }
            catch (COMException) { Denied = true; }
            catch (UnauthorizedAccessException) { Denied = true; }
            Names = names;
            return all;
        }

        static string OpText(ushort x)
        {
            switch (x) { case 2: return "Normal"; case 3: return "Bozulmuş"; case 5: return "Tahmini arıza"; case 10: return "Durmuş"; case 0xD00C: return "Ağır performans"; case 0xD011: return "Yeniden boyutlanıyor"; }
            return "Durum " + x;
        }

        static void Add(List<DiskFact> all, int disk, string name, string value, Tone tone, string note)
        {
            all.Add(new DiskFact { Disk = disk, Order = all.Count, Name = name, Value = value, Tone = tone, Note = note });
        }

        static void Each(string scope, string query, Action<ManagementBaseObject> a)
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, query))
            using (ManagementObjectCollection c = s.Get())
                foreach (ManagementBaseObject o in c) using (o) a(o);
        }

        static string S(ManagementBaseObject o, string name)
        {
            try { object v = o[name]; return v == null ? "" : Convert.ToString(v).Trim(); }
            catch (ManagementException) { return ""; }
        }

        static ulong U(ManagementBaseObject o, string name)
        {
            try { object v = o[name]; return v == null ? 0 : Convert.ToUInt64(v); }
            catch (ManagementException) { return 0; }
            catch (FormatException) { return 0; }
            catch (InvalidCastException) { return 0; }
            catch (OverflowException) { return 0; }
        }
    }

    public class SpaceItem
    {
        public string Path = "";
        public long Size;
        public bool File;
        public int Copies; // yinelenen: ayni dosyadan kac tane var (2.13)
        public DateTime Written; // klasorde: icindeki en yeni dosya
        public bool Program;     // klasorun icinde program dosyasi var
        public string Why;       // dokunulmamasinin sebebi; null: sen karar ver (2.41)
    }

    /// Diskteki en buyuk klasor ve dosyalar. Tek seferlik tarama; kisayol klasorlerine (baglanti noktasi) girilmez.
    public class SpaceScan
    {
        public const int Top = 60;
        public volatile bool Stop;
        public long Files, Folders, Denied, Total;
        /// 2.13: ayni icerikli dosyalar (1 MB ve ustu; Windows ve program klasorleri haric)
        public bool Dupes;
        public const long DupeMin = 1 << 20;
        public volatile string Phase = "";
        public long Wasted;
        public readonly List<List<SpaceItem>> Same = new List<List<SpaceItem>>();
        readonly Dictionary<long, List<string>> bySize = new Dictionary<long, List<string>>();
        int sized;
        static readonly string[] NoDupes = { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) };
        // Kilitliler ayri tutulur: Windows ve programlar listeyi doldurup kullanicinin dosyalarini disari itmesin (2.41)
        readonly List<SpaceItem> folders = new List<SpaceItem>(), files = new List<SpaceItem>(), lockedFolders = new List<SpaceItem>(), lockedFiles = new List<SpaceItem>();
        public List<SpaceItem> BigFolders { get { return folders.Concat(lockedFolders).OrderByDescending(x => x.Size).ToList(); } }
        public List<SpaceItem> BigFiles { get { return files.Concat(lockedFiles).OrderByDescending(x => x.Size).ToList(); } }
        public SpaceRules Rules;

        public void Judge()
        {
            foreach (SpaceItem s in BigFolders.Concat(BigFiles).Concat(Same.SelectMany(x => x))) { s.Why = Rules.Refuse(s.Path); s.Program = s.Why == null && !s.File && HasProgram(s.Path); }
        }

        static bool HasProgram(string dir)
        {
            try { return new[] { dir, dir + "\\bin" }.Any(d => Directory.Exists(d) && Directory.EnumerateFiles(d).Any(x => x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// Telefon ya da kamera cekimi: "izlediysen sil" denmez, geri gelmez
        static bool Shot(string p)
        {
            return p.Contains("\\dcim") || p.Contains("\\camera") || p.Contains("\\kamera") || System.Text.RegularExpressions.Regex.IsMatch(SpaceRules.NameOf(p), @"^((vid|img|pxl|mvi|dsc|gopr|whatsapp)[-_ ]?|(19|20)\d{6}[-_]\d{6})");
        }

        /// Silinen ya da tasinan listeden cikar, ust klasorlerinin boyutu azalir
        public void Forget(SpaceItem gone)
        {
            foreach (List<SpaceItem> l in new[] { folders, files, lockedFolders, lockedFiles })
            {
                l.RemoveAll(x => SpaceRules.Covers(gone.Path, x.Path));
                foreach (SpaceItem x in l) if (SpaceRules.Inside(gone.Path, x.Path)) x.Size = Math.Max(0, x.Size - gone.Size);
            }
            foreach (List<SpaceItem> g in Same) { g.RemoveAll(x => SpaceRules.Covers(gone.Path, x.Path)); foreach (SpaceItem x in g) x.Copies = g.Count; }
            Same.RemoveAll(g => g.Count < 2);
            Wasted = Same.Sum(g => g[0].Size * (g.Count - 1));
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        struct FindData
        {
            public FileAttributes Attributes;
            public long Created, Accessed, Written;
            public uint SizeHigh, SizeLow, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileExW(string name, int level, out FindData data, int search, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool FindNextFileW(IntPtr h, out FindData data);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr h);

        public void Run(string root)
        {
            long newest;
            Walk(root.TrimEnd('\\'), 0, false, false, out newest);
            if (Dupes && !Stop) FindSame();
        }

        /// Once boyut, sonra bas/son 64 KB, sonra butun icerik (256 MB'a kadar) karsilastirilir
        void FindSame()
        {
            Phase = "Aynı boyuttaki dosyalar karşılaştırılıyor…";
            foreach (KeyValuePair<long, List<string>> g in bySize.Where(x => x.Value.Count > 1).OrderByDescending(x => x.Key))
            {
                if (Stop || Same.Count >= 200) break;
                foreach (IGrouping<string, string> quick in g.Value.GroupBy(p => Hash(p, g.Key, true)).Where(x => x.Key != null && x.Count() > 1))
                {
                    IEnumerable<IGrouping<string, string>> full = g.Key <= 256L << 20 ? quick.GroupBy(p => Hash(p, g.Key, false)).Where(x => x.Key != null && x.Count() > 1) : new[] { quick };
                    foreach (IGrouping<string, string> f in full)
                    {
                        List<SpaceItem> same = f.OrderBy(p => p.Length).Select(p => new SpaceItem { Path = p, Size = g.Key, File = true, Copies = f.Count() }).ToList();
                        Same.Add(same);
                        Wasted += g.Key * (same.Count - 1);
                    }
                }
            }
        }

        static string Hash(string path, long size, bool quick)
        {
            try
            {
                using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create())
                using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
                {
                    if (!quick) return Convert.ToBase64String(md5.ComputeHash(s));
                    byte[] b = new byte[Math.Min(size, 1 << 17)];
                    int n = s.Read(b, 0, (int)Math.Min(size, 1 << 16));
                    if (size > 1 << 16) { s.Seek(-Math.Min(size - n, 1 << 16), SeekOrigin.End); n += s.Read(b, n, (int)Math.Min(size - n, 1 << 16)); }
                    return Convert.ToBase64String(md5.ComputeHash(b, 0, n));
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// Klasorun toplam boyutu. Listeye yalnizca boyutu tek bir alt klasorde toplanmayanlar girer: ust klasorler tekrar etmesin.
        long Walk(string dir, int depth, bool noDupes, bool locked, out long newest)
        {
            newest = 0;
            locked = locked || Rules != null && Rules.Why(dir) != null;
            noDupes = noDupes || NoDupes.Any(x => x != "" && dir.Equals(x, StringComparison.OrdinalIgnoreCase)) || dir.EndsWith("\\$Recycle.Bin", StringComparison.OrdinalIgnoreCase);
            if (Stop) return 0;
            Folders++;
            long size = 0, biggest = 0;
            FindData d;
            IntPtr h = FindFirstFileExW(dir + "\\*", 1, out d, 0, IntPtr.Zero, 2); // FindExInfoBasic, FIND_FIRST_EX_LARGE_FETCH
            if (h == new IntPtr(-1)) { Denied++; return 0; }
            try
            {
                do
                {
                    if (d.Name == "." || d.Name == "..") continue;
                    string path = dir + "\\" + d.Name;
                    if ((d.Attributes & FileAttributes.Directory) != 0)
                    {
                        if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        long inner;
                        long s = Walk(path, depth + 1, noDupes, locked, out inner);
                        newest = Math.Max(newest, inner);
                        size += s;
                        biggest = Math.Max(biggest, s);
                    }
                    else
                    {
                        long s = (long)d.SizeHigh << 32 | d.SizeLow;
                        Files++;
                        size += s;
                        Total += s;
                        newest = Math.Max(newest, d.Written);
                        Keep(locked ? lockedFiles : files, path, s, true, d.Written);
                        if (Dupes && !noDupes && s >= DupeMin && sized < 300000)
                        {
                            List<string> l;
                            if (!bySize.TryGetValue(s, out l)) bySize[s] = l = new List<string>();
                            l.Add(path);
                            sized++;
                        }
                    }
                } while (!Stop && FindNextFileW(h, out d));
            }
            finally { FindClose(h); }
            if (depth > 0 && biggest < size * 0.85) Keep(locked ? lockedFolders : folders, dir, size, false, newest);
            return size;
        }

        static void Keep(List<SpaceItem> list, string path, long size, bool file, long written)
        {
            if (size <= 0) return;
            if (list.Count >= Top)
            {
                int low = 0;
                for (int i = 1; i < list.Count; i++) if (list[i].Size < list[low].Size) low = i;
                if (list[low].Size >= size) return;
                list.RemoveAt(low);
            }
            DateTime w = DateTime.MinValue;
            try { if (written > 0) w = DateTime.FromFileTime(written); }
            catch (ArgumentOutOfRangeException) { }
            list.Add(new SpaceItem { Path = path, Size = size, File = file, Written = w });
        }

        /// Sana kalan bir seyin ne oldugu ve ne zamandir degismedigi: karar vermeye yardim eder, kendisi karar vermez
        public static string Hint(SpaceItem s)
        {
            string p = s.Path.ToLowerInvariant(), ext = s.File && p.LastIndexOf('.') > p.LastIndexOf('\\') ? p.Substring(p.LastIndexOf('.')) : "", what = "";
            if (Shot(p)) what = "Kişisel çekim olabilir: yedeği yoksa silme, başka diske taşı";
            else if (ext == ".msi" || ext == ".msix" || ext == ".exe" && (p.Contains("\\downloads\\") || p.Contains("setup") || p.Contains("install"))) what = "Kurulum dosyası: programı kurduysan gerekmez";
            else if (ext == ".iso" || ext == ".img") what = "Disk kalıbı: kurulumu bittiyse gerekmez";
            else if (ext == ".zip" || ext == ".rar" || ext == ".7z") what = "Arşiv: içini çıkardıysan gerekmez";
            else if (ext == ".mp4" || ext == ".mkv" || ext == ".avi" || ext == ".mov" || ext == ".ts" || ext == ".webm") what = "Video: izlediysen sil ya da başka diske taşı";
            else if (s.Program) what = "İçinde program var: kullanıyorsan dokunma"; else what = Advice(s).TrimEnd('.');
            int months = s.Written == DateTime.MinValue ? 0 : (int)((DateTime.Now - s.Written).TotalDays / 30.4);
            string age = months >= 12 ? months / 12 + " yıldır değişmemiş" : months >= 3 ? months + " aydır değişmemiş" : "";
            return what == "" ? (age == "" ? "Tanıyorsan sen karar ver" : age) : what + (age == "" ? "" : "; " + age);
        }

        /// Bilinen buyuk yerler icin ne yapilabilecegi
        public static string Advice(SpaceItem s)
        {
            string p = s.Path.ToLowerInvariant(), name = System.IO.Path.GetFileName(p);
            if (name == "hiberfil.sys") return "Hazırda bekletme dosyası. Kullanmıyorsan Araçlar > Hız ve disk > \"Hazırda bekletme dosyasını kaldır\".";
            if (name == "pagefile.sys" || name == "swapfile.sys") return "Windows'un sanal belleği; dokunma.";
            if (name == "memory.dmp") return "Büyük mavi ekran dökümü; Bilgisayarım > Mavi ekran'a bak. Gerekmiyorsa Disk Temizleme ile silinebilir.";
            if (p.Contains("\\winsxs")) return "Windows'un parçaları; elle silme. Küçültmek için Disk Temizleme > Sistem dosyalarını temizle.";
            if (p.Contains("\\softwaredistribution\\download")) return "Windows Update indirmeleri; Disk Temizleme ile güvenle temizlenir.";
            if (p.Contains("\\temp\\") || p.EndsWith("\\temp")) return "Geçici dosyalar; Araçlar > Hız ve disk > Geçici dosyalar ile temizlenir.";
            if (p.Contains("\\windows.old")) return "Önceki Windows'un yedeği; geri dönmeyeceksen Disk Temizleme > \"Önceki Windows yüklemeleri\" ile silinir.";
            if (p.Contains("\\downloads") || p.Contains("\\indirilenler")) return "İndirilenler: eski kurulum dosyaları ve videolar çoğu zaman gereksizdir.";
            if (p.Contains("\\$recycle.bin")) return "Geri Dönüşüm Kutusu; boşaltınca yer açılır.";
            if (p.Contains("\\cache") || p.Contains("\\code cache") || p.Contains("\\gpucache")) return "Önbellek: program yeniden oluşturur. Programın kendi ayarından temizle.";
            if (p.Contains("\\windows\\installer")) return "Kurulu programların kaldırma dosyaları; elle silme.";
            if (p.Contains("\\program files") || p.Contains("\\programdata")) return "Kurulu programlar; yer açmak için kullanmadığını Programlar > Kurulu programlar'dan kaldır.";
            if (p.Contains("\\steamapps") || p.Contains("\\epic games") || p.Contains("\\riot games")) return "Oyunlar; oynamadığını oyunun kendi programından kaldır.";
            if (p.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant())) return "Windows'un klasörü; elle silme.";
            return "";
        }
    }

    public partial class MainForm
    {
        readonly Grid diskHealth = new Grid(0, false, "Bilgi", 200, "Değer", 320, "Ne anlama gelir", 420);
        List<DiskFact> diskFacts;
        Button diskRefresh;
        bool diskBusy;

        string spaceRoot = "";
        readonly Grid space = new Grid(1, true, "Klasör ya da dosya", 560, "Boyut", -95, "Ne yapabilirsin", 380);
        SpaceScan spaceScan;
        Button spaceStart, spaceOpen;
        Combo spaceDrive;
        CheckBox spaceDupes;
        bool spaceBusy;
        DateTime spaceStarted;

        void SetupDisks()
        {
            diskHealth.Empty = "Sayfa açılınca bilgiler okunur…";
            diskHealth.Loose = true;
            diskRefresh = Tool("Yenile", LoadDiskHealth);
            AddTab(TabDiskHealth, "Disk sağlığı", diskHealth, diskRefresh);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabDiskHealth && diskFacts == null && !diskBusy) LoadDiskHealth(); };

            space.Sections = new[] { new Section("Gereksiz: silinmesi güvenli", Tone.Good), new Section("Sen karar ver: klasörler", Tone.Warn), new Section("Sen karar ver: dosyalar", Tone.Warn), new Section("Aynı dosyanın kopyaları: birini tutman yeter", Tone.Warn),
                new Section("Kalsın dediklerin", Tone.Idle), new Section("Dokunma: Windows ve programlar", Tone.Idle) };
            space.Loose = true;
            space.Empty = "Diski seçip \"Taramayı başlat\"a bas; yeri en çok kaplayan klasör ve dosyalar burada görünür.";
            spaceStart = Tool("Taramayı başlat", ToggleSpace);
            spaceOpen = Tool("Yerini aç", () => { SpaceItem s = space.Selected as SpaceItem; if (s != null) ShowInExplorer(s.Path); });
            spaceDrive = new Combo { Width = 200, Margin = new Padding(3, 8, 5, 3), AccessibleName = "Taranacak disk" };
            SetupSpaceActions();
            AddTab(TabDiskSpace, "Disk alanı", space, spaceStart, spaceClean, spaceDelete, spaceMove, spaceKeep, spaceOpen);
            spaceStart.Parent.Controls.Add(spaceDrive);
            spaceStart.Parent.Controls.SetChildIndex(spaceDrive, 0);
            spaceDupes = new CheckBox { Text = "Yinelenenleri de bul", AutoSize = true, Margin = new Padding(8, 8, 3, 3), AccessibleName = "Yinelenen dosyaları da bul" };
            spaceStart.Parent.Controls.Add(spaceDupes);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabDiskSpace && spaceDrive.Items.Count == 0) FillDrives(); };
            VisibleChanged += delegate { if (!Visible && spaceScan != null) spaceScan.Stop = true; };
        }

        void FillDrives()
        {
            string system = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            foreach (DriveInfo d in DriveInfo.GetDrives())
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    spaceDrive.Items.Add(d.Name.TrimEnd('\\') + "  (boş " + Machine.Size(d.AvailableFreeSpace) + " / " + Machine.Size(d.TotalSize) + ")");
                    if (d.Name.Equals(system, StringComparison.OrdinalIgnoreCase)) spaceDrive.SelectedIndex = spaceDrive.Items.Count - 1;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            if (spaceDrive.SelectedIndex < 0 && spaceDrive.Items.Count > 0) spaceDrive.SelectedIndex = 0;
        }

        void ShowInExplorer(string path)
        {
            Try(() =>
            {
                if (File.Exists(path) || Directory.Exists(path)) using (Process.Start("explorer.exe", "/select,\"" + path + "\"")) { }
                else Say("Bu dosya ya da klasör artık yok.");
            });
        }

        // ---- Disk sagligi ----
        public bool DiskHealthLoaded { get { return diskFacts != null && !diskBusy; } }

        void LoadDiskHealth()
        {
            if (diskBusy) return;
            diskBusy = true;
            diskRefresh.Enabled = false;
            List<DiskFact> got = null;
            Background(() => { got = DiskHealth.Read(); }, () =>
            {
                diskBusy = false;
                diskRefresh.Enabled = true;
                diskFacts = got ?? new List<DiskFact>();
                diskHealth.Empty = "Disk bilgisi okunamadı.";
                ShowDiskHealth();
            });
        }

        void ShowDiskHealth()
        {
            if (diskFacts == null) return;
            List<string> names = DiskHealth.Names;
            int n = Math.Max(names.Count, diskFacts.Count == 0 ? 0 : diskFacts.Max(x => x.Disk) + 1);
            diskHealth.Sections = Enumerable.Range(0, n).Select(i => new Section(i < names.Count ? names[i] : "Disk " + (i + 1), Tone.Idle)).ToArray();
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (DiskFact f in diskFacts)
                rows.Add(Grid.In(f.Disk, Grid.Row("d" + f.Order, f, Cell(f.Order, f.Name), new Badge(f.Value, f.Tone), f.Note)));
            diskHealth.Show(rows);
            Describe();
        }

        string DiskHealthText()
        {
            DiskFact f = diskHealth.Selected as DiskFact;
            if (f != null) return f.Name + ": " + f.Value + ". " + f.Note;
            if (diskBusy || diskFacts == null) return "Bilgiler okunuyor…";
            bool bad = diskFacts.Any(x => x.Tone == Tone.Bad), warn = diskFacts.Any(x => x.Tone == Tone.Warn);
            string s = bad ? "Bir diskte ciddi sorun görünüyor: önemli dosyalarını hemen başka bir yere yedekle." : warn ? "Dikkat edilmesi gereken bir değer var." : diskFacts.Count > 0 ? "Disklerde sorun görünmüyor." : "";
            if (DiskHealth.Denied && !IsAdmin) s += (s == "" ? "" : " ") + "Yıpranma, sıcaklık ve hata sayılarını Windows yalnızca yöneticiye verir; yukarıdan \"Yönetici olarak aç\"a bas.";
            return s + "\nWindows'un disk bilgisi okunur; diske hiçbir şey yazılmaz. Bazı USB ve eski diskler bu bilgileri vermez.";
        }

        // ---- Disk alani ----
        public bool SpaceBusy { get { return spaceBusy; } }

        /// Testler: taramayi belirli bir klasorde baslatir
        public void ScanSpace(string root) { StartSpace(root); }

        void ToggleSpace()
        {
            if (spaceBusy) { spaceScan.Stop = true; return; }
            if (spaceDrive.SelectedItem == null) FillDrives();
            if (spaceDrive.SelectedItem == null) return;
            StartSpace(spaceDrive.SelectedItem.ToString().Substring(0, 2) + "\\");
        }

        void StartSpace(string root)
        {
            if (spaceBusy || spaceWorking) return;
            spaceBusy = true;
            spaceResult = "";
            spaceRoot = root;
            List<string> programs = ProgramFiles();
            List<Junk> junk = new List<Junk>();
            spaceStarted = DateTime.Now;
            SpaceScan scan = new SpaceScan { Dupes = spaceDupes.Checked };
            spaceScan = scan;
            spaceStart.Text = "Durdur";
            spaceDrive.Enabled = false;
            System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 500 };
            tick.Tick += delegate { Describe(); };
            tick.Start();
            Background(() =>
            {
                scan.Rules = SpaceRules.Read(programs);
                scan.Run(root);
                if (!scan.Stop) { scan.Phase = "Gereksiz dosyalar sayılıyor…"; junk = Junks.Find(root); }
                scan.Judge();
            }, () =>
            {
                spaceJunk = junk;
                tick.Dispose();
                spaceBusy = false;
                spaceStart.Text = "Taramayı başlat";
                spaceDrive.Enabled = true;
                space.Empty = "Okunabilen dosya bulunamadı.";
                ShowSpace();
            });
            Describe();
        }

        void ShowSpace()
        {
            if (spaceScan == null || spaceBusy) return;
            ReadKept();
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Junk j in spaceJunk) rows.Add(Grid.In(j.Bin ? 1 : 0, Grid.Row("g|" + j.Key, j, j.Name, Cell(j.Bytes, Amount(j.Bytes)), j.Note)));
            foreach (SpaceItem s in spaceScan.BigFolders) rows.Add(Grid.In(SpaceRank(s, 1), Grid.Row("k|" + s.Path, s, s.Path, Cell(s.Size, Amount(s.Size)), SpaceNote(s))));
            foreach (SpaceItem s in spaceScan.BigFiles) rows.Add(Grid.In(SpaceRank(s, 2), Grid.Row("d|" + s.Path, s, s.Path, Cell(s.Size, Amount(s.Size)), SpaceNote(s))));
            foreach (List<SpaceItem> g in spaceScan.Same)
                foreach (SpaceItem s in g) rows.Add(Grid.In(SpaceRank(s, 3), Grid.Row("y|" + s.Path, s, s.Path, Cell(s.Size, Amount(s.Size)), "Bu dosyadan " + s.Copies + " tane var; " + Amount(s.Size * (s.Copies - 1)) + " boşa")));
            space.Show(rows);
            Describe();
        }

        /// Kilitliyse bilinen aciklama (hiberfil, WinSxS...) genel sebepten daha yararlidir
        string SpaceNote(SpaceItem s)
        {
            string no = SpaceRefuse(s), known = SpaceScan.Advice(s);
            return no == null ? SpaceScan.Hint(s) : s.Why != null && known != "" ? known : no;
        }

        string SpaceText()
        {
            SpaceItem s = space.Selected as SpaceItem;
            Junk j = space.Selected as Junk;
            SpaceButtons();
            if (spaceWorking) return MoveText();
            if (spaceBusy)
                return spaceScan.Phase != "" ? spaceScan.Phase + " (" + (DateTime.Now - spaceStarted).ToString(@"m\:ss") + "). \"Durdur\" ile kesebilirsin." : "Taranıyor… " + spaceScan.Files.ToString("N0") + " dosya, " + Amount(spaceScan.Total) + " (" + (DateTime.Now - spaceStarted).ToString(@"m\:ss") + "). Zayıf bilgisayarda birkaç dakika sürebilir; \"Durdur\" ile kesebilirsin.";
            if (j != null) return j.Name + " – " + Amount(j.Bytes) + ".\n" + j.Note + ". " + (j.Bin ? "\"Kutuyu boşalt\" içindekileri kalıcı siler." : "\"Temizle\" kalıcı siler; önce sorar.");
            List<SpaceItem> picked = PickedSpace();
            if (picked.Count > 1)
            {
                int stuck = picked.Count(x => SpaceRefuse(x) != null);
                return picked.Count + " öğe seçili, " + Amount(picked.Sum(x => x.Size)) + "." + (stuck > 0 ? " " + stuck + " tanesine dokunulmaz, atlanır." : "") + "\n\"Sil\" Geri Dönüşüm Kutusu'na gönderir, \"Taşı\" başka bir klasöre ya da diske taşır. İkisi de önce sorar.";
            }
            if (s != null)
            {
                string no = SpaceRefuse(s), head = s.Path + " – " + Amount(s.Size) + (s.File ? "" : " (alt klasörleriyle)") + ".\n";
                if (no != null) return head + SpaceNote(s);
                if (s.Copies > 1) return head + "Aynı içerikte " + s.Copies + " dosya var; birini tutman yeter. " + (s.Size > 256L << 20 ? "Büyük olduğu için yalnızca boyutu, başı ve sonu karşılaştırıldı; silmeden önce bak. " : "") + "Hangisini kullandığına dikkat et; \"Sil\" Geri Dönüşüm Kutusu'na gönderir.";
                return head + SpaceScan.Hint(s) + ". Gerekmiyorsa \"Sil\" (Geri Dönüşüm Kutusu'na gider), lazımsa ama yer kaplıyorsa \"Taşı\", bir daha sorulmasın istersen \"Kalsın\".";
            }
            if (spaceResult != "") return spaceResult.Trim() + "\nBaşka bir satır seçebilirsin; Ctrl ile birden çok satır seçilir.";
            if (spaceScan == null) return "Diskinde yeri en çok neyin kapladığını bulur; gereksizleri, sana kalanları ve dokunulmayacakları ayırır. Yalnızca düğmeye basınca bir kez tarar, sen onaylamadan hiçbir şey silinmez.\nKlasör listesinde boyutu tek bir alt klasörde toplananlar tekrar gösterilmez.";
            return (spaceScan.Stop ? "Tarama durduruldu. " : "Tarama bitti. ") + spaceScan.Files.ToString("N0") + " dosya, toplam " + Amount(spaceScan.Total) + "." + (spaceScan.Dupes && !spaceScan.Stop ? (spaceScan.Same.Count == 0 ? " Yinelenen dosya yok." : " " + spaceScan.Same.Count + " dosyanın kopyası var, " + Amount(spaceScan.Wasted) + " boşa.") : "") + (spaceScan.Denied > 0 ? " " + spaceScan.Denied.ToString("N0") + " klasör okunamadı" + (IsAdmin ? "." : " (yönetici olarak açınca daha çoğu okunur).") : "") +
                "\nBir satır seç; ne yapabileceğin burada yazar. Ctrl ile birden çok satır seçilir. Sen onaylamadan hiçbir şey silinmez."; 
        }
    }
}
