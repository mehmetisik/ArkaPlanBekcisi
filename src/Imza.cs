// Dosyanin yayincisini dijital imzadan bulur. Isme bakilmaz: isim taklit edilebilir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Threading;

namespace ArkaPlanBekcisi
{
    public class FileFacts
    {
        public bool Exists, Signed, Microsoft;
        public string Publisher = "", Description = "";
        public long Stamp; // dosya degistiyse imzaya yeniden bakilir
    }

    public static class Signature
    {
        static readonly Dictionary<string, FileFacts> cache = new Dictionary<string, FileFacts>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string[]> catalogs = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        /// Ilk sorguda dosyanin tamami okunur; arayuz is parcaciginda cagirmayin
        public static FileFacts Get(string path)
        {
            FileFacts f;
            long stamp = Stamp(path);
            lock (cache) if (cache.TryGetValue(path, out f) && f.Stamp == stamp) return f;
            // Acele yokken butun denetimler tek siradan gecer; ayni dosyaya iki kez de bakilmaz
            if (Workers == 1) lock (queue)
            {
                lock (cache) if (cache.TryGetValue(path, out f) && f.Stamp == stamp) return f;
                f = Read(path);
                f.Stamp = stamp;
                lock (cache) cache[path] = f;
                return f;
            }
            f = Read(path);
            f.Stamp = stamp;
            lock (cache) cache[path] = f;
            return f;
        }

        public static bool TryGetCached(string path, out FileFacts f) { lock (cache) return cache.TryGetValue(path, out f); }

        static long Stamp(string path)
        {
            try { FileInfo i = new FileInfo(path); return i.Exists ? i.LastWriteTimeUtc.Ticks ^ i.Length << 1 : 0; }
            catch (Exception e) { if (!Expected(e)) throw; return 0; }
        }

        public static int Workers; // 0: islemciye gore, 1: sirayla
        static readonly object queue = new object();

        /// Imzalari birkac dosyada birden denetler; sonuc bellekte kalir. Donen isler bitince Get hemen yanit verir.
        public static List<Thread> Warm(IEnumerable<string> files)
        {
            Queue<string> left = new Queue<string>(new HashSet<string>(files, StringComparer.OrdinalIgnoreCase));
            List<Thread> all = new List<Thread>();
            for (int i = Workers > 0 ? Workers : Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1)); i > 0; i--)
            {
                Thread t = new Thread(() =>
                {
                    while (true)
                    {
                        string f;
                        lock (left) { if (left.Count == 0) return; f = left.Dequeue(); }
                        try { Get(f); }
                        catch (Exception) { } // ayni hata asil sorguda yeniden cikar ve orada gorulur
                    }
                });
                t.IsBackground = true;
                t.Priority = Thread.CurrentThread.Priority; // arka plan isi arka plan onceliginde kalsin
                t.Start();
                all.Add(t);
            }
            return all;
        }

        static FileFacts Read(string path)
        {
            FileFacts f = new FileFacts();
            string company = "";
            try
            {
                f.Exists = File.Exists(path);
                if (f.Exists)
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
                    f.Description = (v.FileDescription ?? "").Trim();
                    company = (v.CompanyName ?? "").Trim();
                }
            }
            catch (Exception e) { if (!Expected(e)) throw; }

            string suffix = PackageHash(path);
            if (suffix != null)
            {
                // WindowsApps klasorune yalnizca Windows yazar; paketin yayinci kodu guvenilirdir
                f.Exists = true;
                f.Signed = true;
                f.Microsoft = IsMicrosoftPackage(suffix);
                f.Publisher = f.Microsoft ? "Microsoft" : company != "" ? company : "Mağaza uygulaması";
                return f;
            }
            if (!f.Exists) { f.Publisher = "Dosya bulunamadı"; return f; }

            string[] signer = null;
            try { signer = Embedded(path) ?? Catalog(path); }
            catch (Exception e) { if (!Expected(e)) throw; }
            if (signer == null)
            {
                f.Publisher = company == "" ? "İmzasız" : company + " (imzasız)";
                return f;
            }
            f.Signed = true;
            f.Microsoft = IsMicrosoftSigner(signer[1]);
            // Donanim suruculerini Microsoft onaylar ama yapan baskasidir
            f.Publisher = f.Microsoft ? "Microsoft" : signer[1].Contains("Hardware Compatibility") ? (company != "" ? company : "Donanım sürücüsü") : signer[0];
            return f;
        }

        static bool Expected(Exception e)
        {
            return e is IOException || e is UnauthorizedAccessException || e is CryptographicException || e is ArgumentException || e is NotSupportedException;
        }

        public static bool IsMicrosoftSigner(string subject)
        {
            return subject.Contains("O=Microsoft Corporation") && !subject.Contains("Hardware Compatibility");
        }

        public static bool IsMicrosoftPackage(string familyNameOrHash)
        {
            return familyNameOrHash.EndsWith("8wekyb3d8bbwe", StringComparison.OrdinalIgnoreCase) || familyNameOrHash.EndsWith("cw5n1h2txyewy", StringComparison.OrdinalIgnoreCase);
        }

        /// ...\WindowsApps\Ad_surum_x64__yayincikodu\... icinden yayinci kodu
        static string PackageHash(string path)
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + "\\";
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
            string package = path.Substring(root.Length).Split('\\')[0];
            int i = package.LastIndexOf('_');
            return i < 0 ? null : package.Substring(i + 1);
        }

        static string[] Embedded(string path)
        {
            if (!Trusted(path)) return null;
            return Names(new X509Certificate2(X509Certificate.CreateFromSignedFile(path)));
        }

        /// Dosyanin icindeki gecerli imzanin sahibi; imza yoksa ya da bozuksa null (indirilen surucu paketi, 2.42)
        public static string Signer(string path)
        {
            try { string[] n = Embedded(path); return n == null ? null : n[1]; }
            catch (Exception e) { if (!Expected(e)) throw; return null; }
        }

        static string[] Names(X509Certificate2 c) { return new[] { c.GetNameInfo(X509NameType.SimpleName, false), c.Subject }; }

        static bool Trusted(string path)
        {
            WINTRUST_FILE_INFO file = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)), pcwszFilePath = path };
            IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf(file));
            try
            {
                Marshal.StructureToPtr(file, p, false);
                WINTRUST_DATA d = new WINTRUST_DATA();
                d.cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA));
                d.dwUIChoice = 2;          // pencere acma
                d.dwUnionChoice = 1;       // dosya
                d.pFile = p;
                d.dwProvFlags = 0x1010;    // internete cikma, iptal listesi sorma
                Guid action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                int result = WinVerifyTrust(new IntPtr(-1), ref action, ref d);
                Marshal.DestroyStructure(p, typeof(WINTRUST_FILE_INFO));
                return result == 0;
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        /// Windows dosyalarinin cogunda imza dosyanin icinde degil, sistem katalogundadir
        static string[] Catalog(string path) { return Catalog(path, "SHA256") ?? Catalog(path, "SHA1"); }

        static string[] Catalog(string path, string algorithm)
        {
            Guid driver = new Guid("F750E6C3-38EE-11D1-85E5-00C04FC295EE");
            IntPtr admin;
            if (!CryptCATAdminAcquireContext2(out admin, ref driver, algorithm, IntPtr.Zero, 0)) return null;
            try
            {
                byte[] hash;
                using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    uint size = 0;
                    CryptCATAdminCalcHashFromFileHandle2(admin, s.SafeFileHandle.DangerousGetHandle(), ref size, null, 0);
                    if (size == 0) return null;
                    hash = new byte[size];
                    if (!CryptCATAdminCalcHashFromFileHandle2(admin, s.SafeFileHandle.DangerousGetHandle(), ref size, hash, 0)) return null;
                }
                IntPtr cat = CryptCATAdminEnumCatalogFromHash(admin, hash, (uint)hash.Length, 0, IntPtr.Zero);
                if (cat == IntPtr.Zero) return null;
                try
                {
                    CATALOG_INFO info = new CATALOG_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(CATALOG_INFO)) };
                    if (!CryptCATCatalogInfoFromContext(cat, ref info, 0)) return null;
                    return CatalogSigner(info.wszCatalogFile);
                }
                finally { CryptCATAdminReleaseCatalogContext(admin, cat, 0); }
            }
            finally { CryptCATAdminReleaseContext(admin, 0); }
        }

        static string[] CatalogSigner(string file)
        {
            string[] names;
            lock (catalogs) if (catalogs.TryGetValue(file, out names)) return names;
            SignedCms cms = new SignedCms();
            cms.Decode(File.ReadAllBytes(file));
            X509Certificate2 c = cms.SignerInfos.Count > 0 ? cms.SignerInfos[0].Certificate : null;
            names = c == null ? null : Names(c);
            lock (catalogs) catalogs[file] = names;
            return names;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WINTRUST_FILE_INFO { public uint cbStruct; [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath; public IntPtr hFile, pgKnownSubject; }

        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_DATA
        {
            public uint cbStruct; public IntPtr pPolicyCallbackData, pSIPClientData;
            public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice; public IntPtr pFile;
            public uint dwStateAction; public IntPtr hWVTStateData, pwszURLReference;
            public uint dwProvFlags, dwUIContext; public IntPtr pSignatureSettings;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CATALOG_INFO { public uint cbStruct; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string wszCatalogFile; }

        [DllImport("wintrust.dll")] static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WINTRUST_DATA data);
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptCATAdminAcquireContext2(out IntPtr admin, ref Guid subsystem, string algorithm, IntPtr policy, uint flags);
        [DllImport("wintrust.dll", SetLastError = true)] static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr admin, IntPtr file, ref uint size, byte[] hash, uint flags);
        [DllImport("wintrust.dll", SetLastError = true)] static extern IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr admin, byte[] hash, uint size, uint flags, IntPtr previous);
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptCATCatalogInfoFromContext(IntPtr catalog, ref CATALOG_INFO info, uint flags);
        [DllImport("wintrust.dll")] static extern bool CryptCATAdminReleaseCatalogContext(IntPtr admin, IntPtr catalog, uint flags);
        [DllImport("wintrust.dll")] static extern bool CryptCATAdminReleaseContext(IntPtr admin, uint flags);
    }
}
