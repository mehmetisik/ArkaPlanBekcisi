// Ayar dosyalarinin ikinci kopyasi. Dosyalar %APPDATA% klasorunde, kopyalari kayit defterindedir:
// klasor yanlislikla silinse bile asil degerler kaybolmaz.
using System;
using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public static class Yedek
    {
        // Testler gercek yedege dokunmasin diye degistirilebilir
        public static string Folder = Watch.Folder, Key = @"Software\ArkaPlanBekcisi\Yedek";
        static readonly string[] Files = { "asil-ayarlar.txt", "degisiklikler.txt", "favoriler.txt", "nobet.txt", "simgeler.txt", "araclar.txt", "cihazlar.txt", "gecikmeli.txt", "oyun-listesi.txt", "oyun-modu.txt" };

        static bool Quiet(Exception e) { return e is IOException || e is UnauthorizedAccessException || e is SecurityException; }

        /// Dosya yazildiktan sonra cagrilir. Yalnizca programin kendi klasorundeki dosyalar yedeklenir.
        public static void Save(string file)
        {
            string name = Path.GetFileName(file);
            if (Array.IndexOf(Files, name) < 0 || !string.Equals(Path.GetDirectoryName(file), Folder, StringComparison.OrdinalIgnoreCase)) return;
            try { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, File.ReadAllLines(file, Encoding.UTF8), RegistryValueKind.MultiString); }
            catch (Exception e) { if (!Quiet(e)) throw; } // asil dosya yazildi; yedek sonraki acilista yenilenir
        }

        /// Program acilirken: eksik dosyayi yedekten getirir, var olanin yedegini yeniler. Getirilen varsa true.
        public static bool Sync()
        {
            bool restored = false;
            foreach (string name in Files)
            {
                string file = Path.Combine(Folder, name);
                try
                {
                    if (File.Exists(file)) { Save(file); continue; }
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key))
                    {
                        string[] lines = k == null ? null : k.GetValue(name) as string[];
                        if (lines == null || lines.Length == 0) continue;
                        Directory.CreateDirectory(Folder);
                        File.WriteAllLines(file, lines, Encoding.UTF8);
                        restored = true;
                    }
                }
                catch (Exception e) { if (!Quiet(e)) throw; }
            }
            return restored;
        }
    }
}
