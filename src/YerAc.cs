// 2.41: "Diskler" > "Disk alanı"nda silme, tasima ve "Kalsın". Karar uce ayrilir: gereksiz (Junks), sen karar ver, dokunma (SpaceRules).
// Kisisel dosya yalnizca Geri Donusum Kutusu'na gider. Tasima baska diske ise kopyalar, geri okuyup karsilastirir, ancak sonra eskisini siler.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    /// Nelere dokunulmaz. Why: klasor butun icindekilerle kilitli mi; Refuse: bu dosya ya da klasor silinip tasinabilir mi (null: evet)
    public class SpaceRules
    {
        /// Testler: gercek kilitler yerine
        public static Func<SpaceRules> Fake;

        readonly Dictionary<string, string> tree = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> self = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        const string OfWindows = "Windows'un klasörü; dokunma.", OfPrograms = "Kurulu programların dosyaları; kullanmadığını Programlar > Kurulu programlar'dan kaldır.",
            OfData = "Programların ayarları ve verileri; elle silinirse program bozulabilir.", OfGames = "Oyun; oynamadığını kendi oyun programından kaldır.";

        // Hangi diskte olursa olsun, diskin en ustundeyse
        static readonly HashSet<string> RootNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "$Recycle.Bin", "System Volume Information", "Recovery", "$WinREAgent", "PerfLogs", "Boot", "EFI", "Windows", "Windows.old", "$Windows.~BT", "$Windows.~WS", "$SysReset",
            "Program Files", "Program Files (x86)", "ProgramData", "WindowsApps", "MSOCache", "Config.Msi", "Documents and Settings"
        };
        // Nerede olursa olsun
        static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "steamapps", OfGames }, { "Epic Games", OfGames }, { "Riot Games", OfGames }, { "XboxGames", OfGames }, { "GOG Galaxy", OfGames }, { ".git", "Kod deposunun geçmişi; parçası silinirse depo bozulur." }
        };

        public SpaceRules(IDictionary<string, string> locked, IEnumerable<string> whole, IEnumerable<string> files)
        {
            foreach (string s in whole) if (Rooted(s)) self.Add(Clean(s));
            foreach (KeyValuePair<string, string> k in locked) if (Rooted(k.Key)) tree[Clean(k.Key)] = k.Value;
            foreach (string f in files)
            {
                if (!Rooted(f)) continue;
                string file = Clean(f), dir = Parent(file);
                used.Add(file);
                LockProgram(dir, "Kullandığın bir programın klasörü; elle silme.");
            }
        }

        static bool Rooted(string s) { return !string.IsNullOrEmpty(s) && s.Trim('"', ' ').Length > 3 && s.Trim('"', ' ')[1] == ':'; }
        static string Clean(string s) { return s.Trim('"', ' ').Replace('/', '\\').TrimEnd('\\'); }
        // Path.GetDirectoryName 260 harften uzun yolda hata verir
        public static string Parent(string p) { int i = p.LastIndexOf('\\'); return i < 0 ? "" : p.Substring(0, i); }
        public static string NameOf(string p) { return p.Substring(p.LastIndexOf('\\') + 1); }
        public static bool Inside(string p, string dir) { return p.Length > dir.Length && p[dir.Length] == '\\' && p.StartsWith(dir, StringComparison.OrdinalIgnoreCase); }
        public static bool Covers(string dir, string p) { return p.Equals(dir, StringComparison.OrdinalIgnoreCase) || Inside(p, dir); }
        public static bool There(string p) { return File.Exists(p) || Directory.Exists(p); }

        /// Program masaustunde ya da Indirilenler'de duruyorsa butun masaustu kilitlenmesin
        void LockProgram(string dir, string why)
        {
            if (dir.Length <= 3 || self.Contains(dir) || self.Any(s => Inside(s, dir)) || Above(dir) != null) return;
            tree[dir] = why;
        }

        /// Kurulu programlar, calisan programlar ve verilen dosyalar (acilis, gorev, servis) okunur
        public static SpaceRules Read(IEnumerable<string> files)
        {
            if (Fake != null) return Fake();
            Func<Environment.SpecialFolder, string> f = Environment.GetFolderPath;
            string home = f(Environment.SpecialFolder.UserProfile), users = Parent(home);
            Dictionary<string, string> locked = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Action<string, string> put = (p, why) => { if (!string.IsNullOrEmpty(p)) locked[p.TrimEnd('\\')] = why; };
            put(f(Environment.SpecialFolder.ProgramFiles), OfPrograms);
            put(f(Environment.SpecialFolder.ProgramFilesX86), OfPrograms);
            put(Environment.GetEnvironmentVariable("ProgramW6432"), OfPrograms);
            put(f(Environment.SpecialFolder.CommonApplicationData), OfData);
            put(f(Environment.SpecialFolder.ApplicationData), OfData);
            put(f(Environment.SpecialFolder.LocalApplicationData), OfData);
            put(home + "\\AppData", OfData);
            put(f(Environment.SpecialFolder.Windows), OfWindows);
            foreach (string d in Folders(home)) if (NameOf(d).StartsWith(".")) put(d, OfData);
            foreach (string d in Folders(users)) if (!d.Equals(home, StringComparison.OrdinalIgnoreCase) && !NameOf(d).Equals("Public", StringComparison.OrdinalIgnoreCase)) put(d, "Başka bir kullanıcının klasörü; dokunma.");
            List<string> whole = new List<string> { home, users, users + "\\Public", home + "\\Downloads", Environment.GetEnvironmentVariable("OneDrive"), Environment.GetEnvironmentVariable("OneDriveConsumer"), Environment.GetEnvironmentVariable("OneDriveCommercial") };
            foreach (Environment.SpecialFolder s in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.Favorites,
                Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.CommonDocuments, Environment.SpecialFolder.CommonPictures, Environment.SpecialFolder.CommonMusic, Environment.SpecialFolder.CommonVideos }) whole.Add(f(s));
            // Indirilenler baska diske alinmis olabilir
            whole.Add(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", "") as string);
            List<string> all = files.ToList();
            all.Add(Application.ExecutablePath);
            foreach (Process p in Process.GetProcesses())
                using (p)
                    try { all.Add(p.MainModule.FileName); }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
            SpaceRules r = new SpaceRules(locked, whole, all);
            foreach (Installed i in InstalledList.Read())
                if (Rooted(i.Folder) && Directory.Exists(Clean(i.Folder))) r.LockProgram(Clean(i.Folder), "\"" + i.Name + "\" programının klasörü; kullanmıyorsan Programlar > Kurulu programlar'dan kaldır.");
            return r;
        }

        static string[] Folders(string d)
        {
            try { return Directory.GetDirectories(d); }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        /// Tarama her klasorde sorar: ucuz kalmali
        public string Why(string dir)
        {
            string w, name = NameOf(dir);
            if (tree.TryGetValue(dir, out w) || Names.TryGetValue(name, out w)) return w;
            return dir.Length - name.Length == 3 && RootNames.Contains(name) ? OfWindows : null;
        }

        /// Klasorun kendisi ya da ustundekilerden biri kilitli mi
        public string Above(string p)
        {
            for (string a = p.TrimEnd('\\'); a.Length > 2; a = Parent(a)) { string w = Why(a); if (w != null) return w; }
            return null;
        }

        public string Refuse(string path)
        {
            string p = path.TrimEnd('\\');
            if (p.Length <= 3 || p[1] != ':') return "Diskin kendisi; dokunma.";
            if (p.Contains("\\..") || p.Contains("\\.\\") || p.Contains("/")) return "Yol açık değil; dokunma."; // kilidi dolanmasin
            string w = Above(p);
            if (w != null) return w;
            if (self.Contains(p)) return "Ana klasörlerinden biri; kendisi silinmez, içindekilere tek tek bak.";
            if (tree.Keys.Any(x => Inside(x, p)) || self.Any(x => Inside(x, p))) return "İçinde Windows'un ya da kullandığın programların klasörleri var; içindekilere tek tek bak.";
            if (used.Any(x => Covers(p, x))) return "Kullandığın bir program burada; elle silme.";
            try
            {
                int a = (int)File.GetAttributes(p);
                if ((a & (0x400000 | 0x1000 | 0x40000)) != 0) return "Yalnızca bulutta duruyor, bu diskte yer kaplamıyor; silersen buluttan da silinir.";
                if ((a & (int)FileAttributes.System) != 0) return "Windows'un sistem dosyası; dokunma.";
                if ((a & (int)FileAttributes.ReparsePoint) != 0) return "Başka bir yeri gösteren bağlantı; dokunma.";
            }
            catch (FileNotFoundException) { return "Artık yok."; }
            catch (DirectoryNotFoundException) { return "Artık yok."; }
            catch (IOException) { return "Okunamıyor; Dosya Gezgini'nden bak."; }
            catch (UnauthorizedAccessException) { return "Windows okumaya izin vermiyor; dokunma."; }
            return null;
        }
    }

    /// Silinmesi guvenli olan ya da kutuda bekleyen: programlar gerekirse yeniden olusturur
    public class Junk
    {
        public string Key = "", Name = "", Note = "";
        public long Bytes;
        public CleanPlan Plan;
        public string[] Programs = new string[0]; // acikken temizlenmez
        public string BinRoot;                    // Geri Donusum Kutusu ise diski
        public bool Bin { get { return BinRoot != null; } }
    }

    public static class Junks
    {
        public static Func<string, List<Junk>> Fake;
        public static Func<string, bool> Open = name => { Process[] l = Process.GetProcessesByName(name); foreach (Process p in l) p.Dispose(); return l.Length > 0; };
        public static Func<string, bool> Emptier;

        /// Yalnizca butun bir disk taraniyorsa ve o disktekiler
        public static List<Junk> Find(string root)
        {
            if (Fake != null) return Fake(root);
            List<Junk> all = new List<Junk>();
            string drive = root.TrimEnd('\\');
            if (drive.Length != 2) return all;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (SpaceRules.Inside(local, drive))
            {
                Add(all, new Junk { Key = "gecici", Name = "Geçici dosyalar", Note = "Bir günden eski geçici dosyalar", Plan = Cleaner.Scan() });
                Browser(all, "Google Chrome", "chrome", Profiles(local + @"\Google\Chrome\User Data"));
                Browser(all, "Microsoft Edge", "msedge", Profiles(local + @"\Microsoft\Edge\User Data"));
                Browser(all, "Brave", "brave", Profiles(local + @"\BraveSoftware\Brave-Browser\User Data"));
                Browser(all, "Vivaldi", "vivaldi", Profiles(local + @"\Vivaldi\User Data"));
                Browser(all, "Opera", "opera", new[] { local + @"\Opera Software\Opera Stable", local + @"\Opera Software\Opera Stable\Default", roaming + @"\Opera Software\Opera Stable\Default" });
                Browser(all, "Firefox", "firefox", Sub(local + @"\Mozilla\Firefox\Profiles"));
                CleanPlan dumps = new CleanPlan { Before = DateTime.Now.AddDays(-1) };
                Cleaner.Collect(local + @"\CrashDumps", dumps);
                Cleaner.Collect(local + @"\Microsoft\Windows\WER\ReportArchive", dumps);
                Cleaner.Collect(local + @"\Microsoft\Windows\WER\ReportQueue", dumps);
                Add(all, new Junk { Key = "dokum", Name = "Eski hata raporları", Note = "Çöken programların bıraktığı dökümler", Plan = dumps });
            }
            Junk bin = Bin(drive + "\\");
            if (bin != null) all.Add(bin);
            return all;
        }

        static void Add(List<Junk> all, Junk j) { j.Bytes = j.Plan.Bytes; if (j.Bytes > 0) all.Add(j); }

        static string[] Sub(string dir)
        {
            try { return Directory.Exists(dir) ? Directory.GetDirectories(dir) : new string[0]; }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        static string[] Profiles(string data) { return Sub(data).Where(d => File.Exists(d + "\\Preferences")).ToArray(); }

        /// Yalnizca adi bilinen onbellek klasorleri: cerez, sifre, gecmis ve sitelerin sakladiklari bunlarin disindadir
        static void Browser(List<Junk> all, string name, string exe, IEnumerable<string> profiles)
        {
            CleanPlan p = new CleanPlan { Before = DateTime.Now };
            foreach (string d in profiles)
                foreach (string c in new[] { "Cache", "Code Cache", "GPUCache", "cache2" }) Cleaner.Collect(d + "\\" + c, p);
            Add(all, new Junk { Key = "tarayici|" + exe, Name = name + " önbelleği", Note = "Sitelerin geçici kopyaları; şifre, çerez ve geçmişe dokunulmaz", Plan = p, Programs = new[] { exe } });
        }

        public static bool Blocked(Junk j) { return j.Programs.Any(x => Open(x)); }

        [StructLayout(LayoutKind.Sequential)] struct BinInfo { public int Size; public long Bytes, Count; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBinW(string root, ref BinInfo i);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBinW(IntPtr h, string root, int flags);

        public static Junk Bin(string root)
        {
            BinInfo i = new BinInfo { Size = Marshal.SizeOf(typeof(BinInfo)) };
            if (SHQueryRecycleBinW(root, ref i) != 0 || i.Count <= 0) return null;
            return new Junk { Key = "kutu", Name = "Geri Dönüşüm Kutusu (" + i.Count.ToString("N0") + " öğe)", Note = "Boşaltınca yer açılır; önce içine bak", Bytes = i.Bytes, BinRoot = root };
        }

        public static bool Empty(string root) { return Emptier != null ? Emptier(root) : SHEmptyRecycleBinW(IntPtr.Zero, root, 7) == 0; } // sormadan, pencere ve ses olmadan: biz sorduk
    }

    /// Dosya ya da klasor tasir. Hata olursa eskisi yerinde ve eksiksiz kalir, yarim kopya silinir.
    public class Relocator
    {
        public volatile bool Stop;
        public long Done, Total;
        public volatile string Phase = "";
        /// Testler: ayni diskte de kopyalayarak tasi; kopyadan sonra araya gir
        public static bool ForceCopy;
        public static Action<string> Copied;

        class Piece { public string Rel; public long Size; public DateTime Written; public FileAttributes Attributes; public byte[] Hash; }
        class Halted : Exception { }

        public static bool SameDisk(string a, string b) { return !ForceCopy && char.ToUpperInvariant(a[0]) == char.ToUpperInvariant(b[0]); }

        /// null: tasindi. commit, geri donulmez adimdan hemen once (kayit yazilir); cancel, ondan sonra olmazsa
        public string Move(string from, string to, Action commit, Action cancel)
        {
            if (SpaceRules.There(to)) return "gideceği yerde aynı adlı bir dosya ya da klasör var";
            if (!SpaceRules.There(from)) return "artık yerinde yok";
            try
            {
                if (SameDisk(from, to))
                {
                    commit();
                    try { Rename(from, to); }
                    catch (Exception) { cancel(); throw; }
                    return null;
                }
                return Copy(from, to, commit);
            }
            catch (Halted) { return "durduruldu; eskisi yerinde duruyor"; }
            catch (UnauthorizedAccessException) { return "Windows izin vermedi (kullanımda olabilir ya da yönetici izni ister)"; }
            catch (IOException e) { return e.Message.TrimEnd('.'); }
        }

        static void Rename(string from, string to) { if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to); }

        string Copy(string from, string to, Action commit)
        {
            Phase = "Bakılıyor";
            bool folder = Directory.Exists(from);
            List<string> dirs;
            List<Piece> files = List(from, folder, out dirs);
            Total = files.Sum(x => x.Size) * 2; // kopyala + geri oku
            DriveInfo d = new DriveInfo(to.Substring(0, 1));
            if (d.AvailableFreeSpace < Total / 2 + (20L << 20)) return "gideceği diskte yeterli yer yok (" + Recycle.Size(d.AvailableFreeSpace) + " boş)";
            if (d.DriveFormat.StartsWith("FAT", StringComparison.OrdinalIgnoreCase) && files.Any(x => x.Size >= (4L << 30) - 1)) return "gideceği disk FAT32; 4 GB'tan büyük dosya alamaz";
            string id = DateTime.Now.ToString("HHmmssfff"), part = to + ".tasiniyor-" + id, old = from + ".tasindi-" + id;
            bool placed = false;
            try
            {
                if (folder) Directory.CreateDirectory(part);
                foreach (string r in dirs) Directory.CreateDirectory(part + r);
                Phase = "Kopyalanıyor";
                foreach (Piece x in files) x.Hash = CopyFile(from + x.Rel, part + x.Rel);
                if (Copied != null) Copied(part);
                Phase = "Kopya denetleniyor";
                foreach (Piece x in files)
                {
                    if (!Hash(part + x.Rel).SequenceEqual(x.Hash)) { Wipe(part); return "kopya aslıyla aynı çıkmadı; gideceği disk bozuk olabilir. Eskisi yerinde duruyor"; }
                    File.SetLastWriteTimeUtc(part + x.Rel, x.Written);
                    File.SetAttributes(part + x.Rel, x.Attributes & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive));
                }
                if (Stop) throw new Halted();
                Rename(part, to);
                placed = true;
                // Once adi degisir: icinden bir dosya aciksa Windows izin vermez ve hicbir sey silinmemis olur
                Rename(from, old);
            }
            catch (Exception) { Wipe(placed ? to : part); throw; }
            try
            {
                List<string> dirs2;
                List<Piece> now = List(old, folder, out dirs2);
                if (now.Count != files.Count || dirs2.Count != dirs.Count || !now.Select(Mark).OrderBy(x => x).SequenceEqual(files.Select(Mark).OrderBy(x => x))) throw new IOException("Taşınırken içeriği değişti; eskisi yerinde bırakıldı");
                commit();
            }
            catch (Exception) { Rename(old, from); Wipe(to); throw; }
            Phase = "Eskisi siliniyor";
            Wipe(old);
            Left = SpaceRules.There(old) ? old : null;
            return null;
        }

        /// Kopya tamam ama eskisinin silinemeyen parcalari kaldi
        public string Left;

        static string Mark(Piece p) { return p.Rel + "|" + p.Size + "|" + p.Written.Ticks; }

        static List<Piece> List(string root, bool folder, out List<string> dirs)
        {
            List<Piece> files = new List<Piece>();
            dirs = new List<string>();
            if (!folder) { FileInfo f = new FileInfo(root); Refuse(f); files.Add(Of(f, "")); return files; }
            Stack<DirectoryInfo> left = new Stack<DirectoryInfo>();
            left.Push(new DirectoryInfo(root));
            while (left.Count > 0)
                foreach (FileSystemInfo i in left.Pop().GetFileSystemInfos())
                {
                    Refuse(i);
                    string rel = i.FullName.Substring(root.Length);
                    DirectoryInfo sub = i as DirectoryInfo;
                    if (sub != null) { dirs.Add(rel); left.Push(sub); }
                    else files.Add(Of((FileInfo)i, rel));
                }
            return files;
        }

        static void Refuse(FileSystemInfo i)
        {
            if (((int)i.Attributes & (0x400000 | 0x1000 | 0x40000)) != 0) throw new IOException("İçinde yalnızca bulutta duran dosya var: " + i.Name);
            if ((i.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("İçinde başka yeri gösteren bağlantı var: " + i.Name);
            if ((i.Attributes & FileAttributes.Encrypted) != 0) throw new IOException("İçinde Windows'un şifrelediği dosya var: " + i.Name);
        }

        static Piece Of(FileInfo f, string rel) { return new Piece { Rel = rel, Size = f.Length, Written = f.LastWriteTimeUtc, Attributes = f.Attributes }; }

        byte[] CopyFile(string from, string to)
        {
            using (MD5 md5 = MD5.Create())
            using (FileStream s = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16)) // yazan biri varsa acilmaz
            using (FileStream d = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                byte[] b = new byte[1 << 20];
                int n;
                while ((n = s.Read(b, 0, b.Length)) > 0)
                {
                    if (Stop) throw new Halted();
                    d.Write(b, 0, n);
                    md5.TransformBlock(b, 0, n, null, 0);
                    Done += n;
                }
                md5.TransformFinalBlock(b, 0, 0);
                d.Flush(true);
                return md5.Hash;
            }
        }

        byte[] Hash(string file)
        {
            using (MD5 md5 = MD5.Create())
            using (FileStream s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            {
                byte[] b = new byte[1 << 20];
                int n;
                while ((n = s.Read(b, 0, b.Length)) > 0) { if (Stop) throw new Halted(); md5.TransformBlock(b, 0, n, null, 0); Done += n; }
                md5.TransformFinalBlock(b, 0, 0);
                return md5.Hash;
            }
        }

        /// Yalnizca kendi kopyamizi ya da kopyasi dogrulanmis eskiyi siler; List baglanti olmadigini gormustur
        static void Wipe(string p)
        {
            try
            {
                if (Directory.Exists(p))
                {
                    foreach (string f in Directory.GetFiles(p, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
                    Directory.Delete(p, true);
                }
                else if (File.Exists(p)) { File.SetAttributes(p, FileAttributes.Normal); File.Delete(p); }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public partial class MainForm
    {
        public const string KeepPrefix = "kalsin|", MovedPrefix = "tasindi|";
        Button spaceClean, spaceDelete, spaceMove, spaceKeep;
        List<string> spaceKept = new List<string>();
        List<Junk> spaceJunk = new List<Junk>();
        Relocator mover;
        bool spaceWorking;
        string spaceResult = "";
        /// Silme ya da tasima suruyor: pencere kapanmaz
        public bool SpaceWorking { get { return spaceWorking; } }

        void SetupSpaceActions()
        {
            space.MultiSelect = true;
            space.Fold(4);
            space.Fold(5);
            spaceClean = Tool("Gereksizleri temizle…", CleanJunks);
            spaceDelete = Tool("Sil…", DeleteSpace);
            spaceMove = Tool("Taşı…", MoveSpace);
            spaceKeep = Tool("Kalsın", KeepSpace);
        }

        List<string> ProgramFiles() { return Loaded ? entries.Select(e => e.File ?? "").Where(x => x != "").ToList() : new List<string>(); }

        void ReadKept() { spaceKept = Kept.Starting(KeepPrefix).Select(k => k.Key.Substring(KeepPrefix.Length)).ToList(); }
        string KeptOver(string path) { return spaceKept.Find(k => SpaceRules.Covers(k, path)); }

        /// Silinip tasinamamasinin sebebi; null: olur
        string SpaceRefuse(SpaceItem s)
        {
            return s.Why ?? (KeptOver(s.Path) != null ? "\"Kalsın\" dediğin yer." : spaceKept.Exists(k => SpaceRules.Inside(k, s.Path)) ? "İçinde \"Kalsın\" dediğin bir yer var; içindekilere tek tek bak." : null);
        }

        int SpaceRank(SpaceItem s, int rank) { return KeptOver(s.Path) != null ? 4 : SpaceRefuse(s) != null ? 5 : rank; }

        /// Secilenler; secili bir klasorun icindekiler ayrica sayilmaz
        List<SpaceItem> PickedSpace()
        {
            List<SpaceItem> l = space.SelectedItems.Cast<ListViewItem>().Select(x => x.Tag as SpaceItem).Where(x => x != null).GroupBy(x => x.Path.ToLowerInvariant()).Select(g => g.First()).ToList();
            return l.Where(x => !l.Exists(y => SpaceRules.Inside(x.Path, y.Path))).ToList();
        }

        static string Names(IEnumerable<string> paths)
        {
            List<string> l = paths.ToList();
            return string.Join("\n", l.Take(8).ToArray()) + (l.Count > 8 ? "\n… ve " + (l.Count - 8) + " tane daha" : "");
        }

        void EndSpaceWork(string result)
        {
            spaceWorking = false;
            mover = null;
            spaceResult = result;
            space.SelectedItems.Clear(); // sonuc, secili satirin aciklamasinin altinda kaybolmasin
            ShowSpace();
        }

        /// Taramadan bu yana degismis olabilir: kilitler islemden hemen once yeniden okunur
        void WithPicked(Action<List<SpaceItem>, SpaceRules> then)
        {
            if (spaceBusy || spaceWorking) return;
            List<SpaceItem> l = PickedSpace().Where(s => SpaceRefuse(s) == null).ToList();
            if (l.Count == 0) return;
            List<string> files = ProgramFiles();
            SpaceRules rules = null;
            spaceWorking = true;
            spaceResult = "";
            Describe();
            Background(() => { rules = SpaceRules.Read(files); foreach (SpaceItem s in l) s.Why = rules.Refuse(s.Path); }, () =>
            {
                spaceWorking = false;
                SpaceItem no = l.Find(s => s.Why != null);
                if (rules == null || no != null)
                {
                    ShowSpace();
                    if (no != null) Say("Hiçbir şey yapılmadı. Buna artık dokunulamaz:\n" + no.Path + "\n\n" + no.Why);
                    return;
                }
                then(l, rules);
            });
        }

        static bool InCloud(string p)
        {
            return new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Select(Environment.GetEnvironmentVariable).Any(x => !string.IsNullOrEmpty(x) && SpaceRules.Covers(x.TrimEnd('\\'), p));
        }

        // ---- Sil ----
        void DeleteSpace()
        {
            Junk j = space.Selected as Junk;
            if (j != null) { CleanOne(j); return; }
            WithPicked((l, rules) =>
            {
                long bytes = l.Sum(x => x.Size);
                Func<string, bool> going = p => l.Exists(x => SpaceRules.Covers(x.Path, p));
                bool last = spaceScan.Same.Exists(g => g.Exists(x => going(x.Path)) && !g.Exists(x => !going(x.Path) && File.Exists(x.Path)));
                if (!Ask("Geri Dönüşüm Kutusu'na taşınsın mı? (" + Amount(bytes) + ")\n\n" + Names(l.Select(x => x.Path)) +
                    (last ? "\n\nDikkat: seçtiklerin arasında bir dosyanın bütün kopyaları var; hiç kopyası kalmayacak." : "") +
                    (l.Exists(x => InCloud(x.Path)) ? "\n\nDikkat: OneDrive klasöründeki dosya buluttan ve öteki cihazlarından da silinir." : "") +
                    "\n\nKutudan geri yükleyebilirsin; yer, kutu boşaltılınca açılır. Kutuya sığmazsa Windows kalıcı silmeden önce ayrıca sorar.")) return;
                spaceWorking = true;
                Describe();
                List<SpaceItem> gone = new List<SpaceItem>();
                IntPtr owner = Handle;
                Background(() => Sta(() => { foreach (SpaceItem s in l) if (Recycle.Move(s.Path, owner)) gone.Add(s); }), () =>
                {
                    foreach (SpaceItem s in gone) spaceScan.Forget(s);
                    RefreshBin();
                    if (gone.Count > 0) Note("Disk alanı › Geri Dönüşüm Kutusu'na taşındı", string.Join(", ", gone.Select(x => x.Path).ToArray()) + ". Geri Dönüşüm Kutusu'ndan geri yüklenebilir.");
                    EndSpaceWork((gone.Count > 0 ? "✓ " + gone.Count + " öğe (" + Amount(gone.Sum(x => x.Size)) + ") Geri Dönüşüm Kutusu'na taşındı. Yer, kutu boşaltılınca açılır." : "") +
                        (gone.Count < l.Count ? " " + (l.Count - gone.Count) + " öğe silinemedi: kullanımda olabilir ya da yönetici izni ister." : ""));
                });
            });
        }

        /// Kabuk islemleri (Geri Donusum Kutusu) STA ister
        static void Sta(Action a)
        {
            Exception error = null;
            Thread t = new Thread(() => { try { a(); } catch (Exception e) { error = e; } }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (error != null) throw new InvalidOperationException(error.Message, error);
        }

        void RefreshBin()
        {
            Junk was = spaceJunk.Find(x => x.Bin);
            if (Junks.Fake != null || spaceRoot.Length > 3) return;
            Junk now = Junks.Bin(spaceRoot);
            if (was != null) spaceJunk.Remove(was);
            if (now != null) spaceJunk.Add(now);
        }

        // ---- Gereksizler ----
        void CleanJunks()
        {
            if (spaceBusy || spaceWorking) return;
            List<PickItem> items = new List<PickItem>();
            foreach (Junk j in spaceJunk.Where(x => !x.Bin))
            {
                bool open = Junks.Blocked(j);
                items.Add(new PickItem { Text = j.Name + "   (" + Amount(j.Bytes) + ")   " + (open ? "Program açık: önce kapat, yoksa atlanır" : j.Note), Checked = !open, Tag = j });
            }
            if (items.Count == 0) return;
            if (!PickForm.Choose(this, "Gereksizleri temizle", "Bunları programlar gerekirse yeniden oluşturur; kişisel dosyan yok. İşaretliler kalıcı olarak silinir, Geri Dönüşüm Kutusu'na gitmez.\nKullanımda olan dosyalar atlanır. Önbelleği silinen tarayıcı siteleri ilk açılışta biraz yavaş yükler.", items, "Temizle")) return;
            RunClean(items.Where(i => i.Checked).Select(i => (Junk)i.Tag).ToList());
        }

        void CleanOne(Junk j)
        {
            if (spaceBusy || spaceWorking) return;
            if (Junks.Blocked(j)) { Say("Önce programı kapat, sonra yeniden dene: " + j.Name + ".\n\nAçıkken temizlenirse program hata verebilir."); return; }
            if (!Ask(j.Bin ? "Geri Dönüşüm Kutusu boşaltılsın mı? (" + Amount(j.Bytes) + ")\n\nİçindekiler kalıcı olarak silinir ve geri getirilemez. Emin değilsen önce masaüstündeki kutuyu açıp bak."
                : j.Name + " temizlensin mi? (" + Amount(j.Bytes) + ")\n\n" + j.Note + ". Kalıcı olarak silinir; program gerekirse yeniden oluşturur.")) return;
            RunClean(new List<Junk> { j });
        }

        void RunClean(List<Junk> l)
        {
            if (l.Count == 0) return;
            spaceWorking = true;
            Describe();
            long bytes = 0, skipped = 0;
            List<string> done = new List<string>(), not = new List<string>();
            Background(() => Sta(() =>
            {
                foreach (Junk j in l)
                {
                    if (Junks.Blocked(j)) { not.Add(j.Name + " (program açık)"); continue; }
                    if (j.Bin) { if (Junks.Empty(j.BinRoot)) { bytes += j.Bytes; done.Add(j.Name); } else not.Add(j.Name); continue; }
                    long[] r = Cleaner.Run(j.Plan);
                    bytes += r[1];
                    skipped += r[2];
                    done.Add(j.Name);
                }
            }), () =>
            {
                spaceJunk.RemoveAll(j => done.Contains(j.Name));
                if (done.Count > 0) Note("Disk alanı › Temizlendi", string.Join(", ", done.ToArray()) + ": " + Amount(bytes) + ". Kalıcı silindi, geri getirilemez.");
                EndSpaceWork((done.Count > 0 ? "✓ " + Amount(bytes) + " yer açıldı." + (skipped > 0 ? " Kullanımda olan " + skipped.ToString("N0") + " dosya atlandı." : "") : "") + (not.Count > 0 ? " Temizlenemedi: " + string.Join(", ", not.ToArray()) + "." : ""));
            });
        }

        // ---- Tasi ----
        void MoveSpace()
        {
            WithPicked((l, rules) =>
            {
                string target = ChooseFolder("Seçtiklerin nereye taşınsın? USB disk ya da başka bir klasör seçebilirsin.");
                if (target == null) return;
                target = target.TrimEnd('\\');
                string no = null;
                try
                {
                    if (target.Length < 2 || target[1] != ':') no = "Yalnızca bu bilgisayara takılı bir diskteki klasör seçilebilir; ağ klasörü olmaz.";
                    else
                    {
                        DriveInfo d = new DriveInfo(target.Substring(0, 1));
                        if (!d.IsReady || d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) no = "Yalnızca bu bilgisayara takılı bir diskteki klasör seçilebilir.";
                        else if (rules.Above(target) != null) no = "Bu klasöre taşınamaz: " + rules.Above(target);
                    }
                }
                catch (IOException e) { no = e.Message; }
                foreach (SpaceItem s in l)
                {
                    if (no != null) break;
                    if (SpaceRules.Covers(s.Path, target)) no = "Bir klasör kendi içine taşınamaz:\n" + s.Path;
                    else if (SpaceRules.Parent(s.Path).Equals(target, StringComparison.OrdinalIgnoreCase)) no = "Zaten bu klasörde:\n" + s.Path;
                    else if (SpaceRules.There(target + "\\" + SpaceRules.NameOf(s.Path))) no = "Seçtiğin klasörde aynı adlı bir dosya ya da klasör var:\n" + SpaceRules.NameOf(s.Path);
                }
                if (no != null) { Say(no); return; }
                bool same = l.TrueForAll(s => Relocator.SameDisk(s.Path, target));
                if (!Ask("Şuraya taşınsın mı? " + target + "\\\n\n" + Names(l.Select(x => x.Path)) + "\n\n" +
                    (same ? "Dikkat: aynı diskte olduğu için yer açılmaz, yalnızca yeri değişir." : Amount(l.Sum(x => x.Size)) + " yer açılır. Önce kopyalanır, kopya denetlenir, ancak ondan sonra eskisi silinir; büyük dosyalarda uzun sürebilir.") +
                    (l.Exists(x => InCloud(x.Path)) ? "\n\nDikkat: OneDrive klasöründen çıkan dosya buluttan ve öteki cihazlarından da kalkar." : "") +
                    "\n\nBu dosyaları kullanan program ya da kısayol varsa eski yerinde arar. \"Geri al\" sayfasından eski yerine döner.")) return;
                List<SpaceItem> gone = new List<SpaceItem>();
                List<string> errors = new List<string>();
                RunMove(m =>
                {
                    foreach (SpaceItem s in l)
                    {
                        if (m.Stop) { errors.Add(SpaceRules.NameOf(s.Path) + ": sıra gelmeden durduruldu"); continue; }
                        string to = target + "\\" + SpaceRules.NameOf(s.Path), key = MovedPrefix + DateTime.Now.Ticks + "|" + s.Path;
                        string e = m.Move(s.Path, to, () => Kept.Keep(key, to + "|" + s.Size), () => Kept.Drop(key));
                        if (e != null) { errors.Add(SpaceRules.NameOf(s.Path) + ": " + e); continue; }
                        gone.Add(s);
                        if (m.Left != null) errors.Add(SpaceRules.NameOf(s.Path) + ": taşındı ama eskisinin bir kısmı silinemedi: " + m.Left);
                        m.Left = null;
                    }
                }, () =>
                {
                    foreach (SpaceItem s in gone) spaceScan.Forget(s);
                    EndSpaceWork(gone.Count > 0 ? "✓ " + gone.Count + " öğe (" + Amount(gone.Sum(x => x.Size)) + ") taşındı: " + target + "\\. Eski yerine döndürmek için \"Geri al\" sayfası." : "Taşınamadı.");
                    if (errors.Count > 0) Say("Şunlarda sorun oldu:\n\n" + Names(errors));
                });
            });
        }

        void RunMove(Action<Relocator> work, Action done)
        {
            Relocator m = new Relocator();
            mover = m;
            spaceWorking = true;
            spaceResult = "";
            System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 500 };
            tick.Tick += delegate { Describe(); };
            tick.Start();
            Background(() => work(m), () => { tick.Dispose(); spaceWorking = false; mover = null; done(); });
            Describe();
            ShowJobs();
        }

        string MoveText()
        {
            Relocator m = mover;
            if (m == null) return "Çalışıyor…";
            return "Taşınıyor… " + m.Phase + (m.Total > 0 ? " (%" + Math.Min(100, m.Done * 100 / m.Total) + ")" : "") + ".\nBitene kadar pencereyi kapatma; üstteki \"Durdur\" ile kesebilirsin. Kesersen eskisi yerinde kalır.";
        }

        // ---- Eski yerine dondur ----
        /// null: dondu
        static string MoveBack(string key, string home, string now, Relocator m)
        {
            if (!SpaceRules.There(now))
            {
                if (SpaceRules.There(home)) { Kept.Drop(key); return null; } // elle dondurulmus
                return "taşındığı yerde bulunamadı: " + now + " (USB diskteyse diski tak)";
            }
            if (SpaceRules.There(home)) return "eski yerinde aynı adlı başka bir dosya ya da klasör var: " + home;
            try { Directory.CreateDirectory(SpaceRules.Parent(home) + "\\"); }
            catch (IOException e) { return e.Message; }
            catch (UnauthorizedAccessException) { return "eski klasörü oluşturulamadı"; }
            string error = m.Move(now, home, () => { }, () => { });
            if (error == null) Kept.Drop(key);
            return error;
        }

        void SpaceChanges(List<OpenChange> all)
        {
            foreach (KeyValuePair<string, string> k in Kept.Starting(MovedPrefix))
            {
                string key = k.Key;
                string[] w = key.Split('|'), p = k.Value.Split('|');
                if (w.Length != 3 || p.Length != 2) continue;
                string home = w[2], now = p[0];
                OpenChange o = new OpenChange
                {
                    Id = key, Name = "Diskler › Disk alanı › " + SpaceRules.NameOf(home) + " taşındı", Old = home, New = now,
                    Undo = () => { string e = MoveBack(key, home, now, new Relocator()); if (e != null) throw new InvalidOperationException(e); }, Still = () => Kept.Get(key) != null
                };
                // Baska diskten kopyalayarak doner: pencereyi dondurmasin
                if (!Relocator.SameDisk(home, now)) o.Slow = () => StartMoveBack(o, key, home, now);
                all.Add(o);
            }
            foreach (KeyValuePair<string, string> k in Kept.Starting(KeepPrefix))
            {
                string key = k.Key, path = key.Substring(KeepPrefix.Length);
                all.Add(new OpenChange { Id = key, Name = "Diskler › Disk alanı › " + path, Old = "Sen karar verirsin", New = "Kalsın (silinmez, taşınmaz)", Undo = () => { Kept.Drop(key); ShowSpace(); }, Still = () => Kept.Get(key) != null });
            }
        }

        void StartMoveBack(OpenChange o, string key, string home, string now)
        {
            if (spaceBusy || spaceWorking) { Say("Önce süren disk işinin bitmesini bekle."); return; }
            string error = "yarıda kaldı";
            undoResult = "Eski yerine taşınıyor: " + o.Name;
            RunMove(m => { error = MoveBack(key, home, now, m); }, () =>
            {
                undoResult = error == null ? "✓ Geri alındı ve denetlendi: eski yerine döndü (" + home + ")." : "Geri alınamadı: " + o.Name + " — " + error + ".";
                AfterOpenUndo(false);
                if (error != null) Say(undoResult);
            });
        }

        /// Dosya yeni yerinde kalir, yalnizca kaydi silinir (USB atilmis ya da dosya sonradan silinmis olabilir)
        void ForgetMove(OpenChange o)
        {
            if (!Ask("Bu kayıt listeden kaldırılsın mı?\n\nDosyaya dokunulmaz, olduğu yerde kalır: " + o.New + "\nArtık buradan eski yerine döndüremezsin.")) return;
            Journal.Left(o);
            Kept.Drop(o.Id);
            Changed();
        }

        // ---- Kalsin ----
        void KeepSpace()
        {
            if (spaceBusy || spaceWorking) return;
            List<SpaceItem> l = PickedSpace();
            if (l.Count == 0) return;
            List<string> over = l.Select(s => KeptOver(s.Path)).Where(x => x != null).Distinct().ToList();
            if (over.Count > 0)
            {
                Try(() => { foreach (string k in over) Kept.Drop(KeepPrefix + k); });
                spaceResult = "Artık yeniden sana sorulur: " + string.Join(", ", over.ToArray());
            }
            else { KeepPaths(l.Select(s => s.Path).ToList()); return; }
            space.SelectedItems.Clear();
            ShowSpace();
        }

        void KeepPaths(List<string> paths)
        {
            Try(() => { foreach (string p in paths) Kept.Keep(KeepPrefix + p, "1"); });
            spaceResult = "✓ Kalsın: " + string.Join(", ", paths.ToArray()) + ". İçindekiler dahil silinmez ve taşınmaz.";
            space.SelectedItems.Clear();
            ShowSpace();
        }

        void SpaceMenu(ContextMenuStrip m, SpaceItem s)
        {
            Item(m, "Yerini aç", true, () => ShowInExplorer(s.Path));
            Item(m, "Yolu kopyala", true, () => Copy(s.Path));
            Line(m);
            Item(m, "Sil…", spaceDelete.Enabled, DeleteSpace);
            Item(m, "Taşı…", spaceMove.Enabled, MoveSpace);
            Item(m, spaceKeep.Text, spaceKeep.Enabled, KeepSpace);
            string dir = SpaceRules.Parent(s.Path);
            if (dir.Length > 3 && KeptOver(dir) == null) Item(m, "Bulunduğu klasör kalsın (" + SpaceRules.NameOf(dir) + ")", !spaceBusy && !spaceWorking, () => KeepPaths(new List<string> { dir }));
        }

        void SpaceButtons()
        {
            bool free = !spaceBusy && !spaceWorking;
            Junk j = space.Selected as Junk;
            List<SpaceItem> l = PickedSpace();
            spaceStart.Enabled = !spaceWorking;
            spaceOpen.Enabled = l.Count == 1;
            spaceClean.Enabled = free && spaceJunk.Exists(x => !x.Bin);
            bool can = free && l.Exists(s => SpaceRefuse(s) == null);
            spaceDelete.Enabled = can || free && j != null;
            string text = j == null ? "Sil…" : j.Bin ? "Kutuyu boşalt…" : "Temizle…";
            if (spaceDelete.Text != text) spaceDelete.Text = text;
            spaceMove.Enabled = can;
            spaceKeep.Enabled = free && l.Count > 0;
            text = l.Exists(s => KeptOver(s.Path) != null) ? "\"Kalsın\"ı kaldır" : "Kalsın";
            if (spaceKeep.Text != text) spaceKeep.Text = text;
        }
    }
}
