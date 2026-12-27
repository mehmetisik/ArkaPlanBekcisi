// 2.30: telefon araclari (scrcpy + adb) exe'nin icindedir (src\telefon.zip). Ilk kullanimda asagidaki klasore cikarilir;
// her calistirmada ozetleri karsilastirilir: degistirilmis ya da araya konmus bir dosya calistirilmaz.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace ArkaPlanBekcisi
{
    public static class PhoneFiles
    {
        /// Klasorun adi degismesin: adb'nin bizim oldugu bundan anlasilir (PhoneScreen.ForeignServer)
        public static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArkaPlanBekcisi", "TelefonEkrani");
        public const string Resource = "src/telefon.zip";
        static readonly object gate = new object();
        static string ready;

        /// Dosyalar yerinde ve bizim koydugumuz gibi olsun (yavas; arka planda cagrilir)
        public static void Prepare()
        {
            lock (gate)
            {
                if (ready == Folder && File.Exists(Path.Combine(Folder, "adb.exe"))) return;
                Directory.CreateDirectory(Folder);
                HashSet<string> ours = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (Stream s = typeof(PhoneFiles).Assembly.GetManifestResourceStream(Resource))
                using (ZipArchive zip = new ZipArchive(s, ZipArchiveMode.Read))
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string file = Path.Combine(Folder, Path.GetFileName(e.FullName));
                        ours.Add(file);
                        if (!Same(e, file)) Extract(e, file);
                    }
                // Yanlarina konan bir dll bizim programlara yuklenebilir
                foreach (string f in Directory.GetFiles(Folder))
                    if (!ours.Contains(f)) File.Delete(f);
                ready = Folder;
            }
        }

        static byte[] Hash(Stream s) { using (SHA256 h = SHA256.Create()) return h.ComputeHash(s); }

        static bool Same(ZipArchiveEntry e, string file)
        {
            FileInfo i = new FileInfo(file);
            if (!i.Exists || i.Length != e.Length) return false;
            using (Stream a = e.Open())
            using (Stream b = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return Hash(a).SequenceEqual(Hash(b));
        }

        static void Extract(ZipArchiveEntry e, string file)
        {
            string fresh = file + ".yeni";
            using (Stream a = e.Open())
            using (Stream b = File.Create(fresh)) a.CopyTo(b);
            File.Delete(file);
            File.Move(fresh, file);
        }
    }
}
