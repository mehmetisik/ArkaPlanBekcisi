// Araçlar sekmesinin geri alinamayan iki araci: gecici dosyalar ve yazici kuyrugu.
// Ikisi de once sayar, kullaniciya sorar, sonra siler. Kullanilan dosya atlanir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class CleanPlan
    {
        public List<FileInfo> Files = new List<FileInfo>();
        public List<DirectoryInfo> Folders = new List<DirectoryInfo>();
        public long Bytes;
        public DateTime Before;
    }

    public static class Cleaner
    {
        // Testler gercek klasorlere dokunmasin diye degistirilebilir
        public static List<string> Places = new List<string> { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") };
        public static TimeSpan Age = TimeSpan.FromDays(1); // yeni dosyalar kurulum ya da acik program icin olabilir

        /// Adinda "temp" gecmeyen ya da surucu koku olan klasore asla dokunulmaz
        static bool Safe(string folder)
        {
            string full = Path.GetFullPath(folder).TrimEnd('\\');
            return full.Length > 3 && full.IndexOf("temp", StringComparison.OrdinalIgnoreCase) >= 0 && Directory.Exists(full);
        }

        public static CleanPlan Scan()
        {
            CleanPlan p = new CleanPlan { Before = DateTime.Now - Age };
            foreach (string place in Places) if (Safe(place)) Walk(new DirectoryInfo(place), p);
            return p;
        }

        /// 2.41: Junks'in adiyla bildigi onbellek ve hata raporu klasorleri. Baska bir yol vermeyin
        internal static void Collect(string dir, CleanPlan p)
        {
            DirectoryInfo d = new DirectoryInfo(dir);
            if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) == 0) Walk(d, p);
        }

        static void Walk(DirectoryInfo d, CleanPlan p)
        {
            FileSystemInfo[] all;
            try { all = d.GetFileSystemInfos(); }
            catch (UnauthorizedAccessException) { return; } // ornegin Windows\Temp yonetici olmadan
            catch (IOException) { return; }
            foreach (FileSystemInfo x in all)
            {
                // Baglanti (junction) baska bir yeri gosterebilir: icine girilmez, silinmez
                if ((x.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                DirectoryInfo sub = x as DirectoryInfo;
                if (sub != null) { Walk(sub, p); if (sub.CreationTime < p.Before) p.Folders.Add(sub); continue; }
                FileInfo f = (FileInfo)x;
                if (f.LastWriteTime >= p.Before) continue;
                p.Files.Add(f);
                p.Bytes += f.Length;
            }
        }

        /// Silinen dosya sayisi, acilan yer, atlananlar
        public static long[] Run(CleanPlan p)
        {
            long n = 0, bytes = 0, skipped = 0;
            foreach (FileInfo f in p.Files)
                try
                {
                    f.Refresh();
                    if (!f.Exists) continue;
                    if (f.LastWriteTime >= p.Before) { skipped++; continue; } // sorduktan sonra degismis
                    long size = f.Length;
                    if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes &= ~FileAttributes.ReadOnly;
                    f.Delete();
                    n++; bytes += size;
                }
                catch (IOException) { skipped++; }               // kullaniliyor
                catch (UnauthorizedAccessException) { skipped++; }
            // Bosalan klasorler, en icteki once (Walk once icini ekler)
            foreach (DirectoryInfo d in p.Folders)
                try { d.Refresh(); if (d.Exists && d.GetFileSystemInfos().Length == 0) d.Delete(false); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            return new[] { n, bytes, skipped };
        }
    }

    public static class PrintQueue
    {
        // Testler gercek kuyruga dokunmasin diye degistirilebilir
        public static string Folder = Path.Combine(Environment.SystemDirectory, @"spool\PRINTERS");
        public const string Service = "Spooler";

        /// Yonetici olmadan klasor okunamaz: UnauthorizedAccessException
        public static int Count() { return Directory.Exists(Folder) ? Directory.GetFiles(Folder).Length : 0; }

        /// Servisi durdurur, bekleyen isleri siler, servisi yeniden baslatir. Silinen is dosyasi sayisi.
        public static int Clear(ServiceAccess s)
        {
            string state = s.Read(Service);
            if (state == States.Yok || state == States.Kapali) throw new InvalidOperationException("Yazdırma servisi kapalı; önce Hafiflet sekmesinden yeniden aç.");
            bool was = s.Running(Service);
            if (was) s.Stop(Service);
            int n = 0;
            try
            {
                foreach (string file in Directory.GetFiles(Folder))
                {
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                    File.Delete(file);
                    n++;
                }
            }
            finally { if (was) s.Start(Service); }
            return n;
        }
    }

    public partial class MainForm
    {
        Button cleanButton, printButton;
        Label cleanState, printState;

        void SetupTempClean()
        {
            cleanButton = Tool("Temizle", CleanTemp);
            cleanButton.AccessibleName = "Geçici dosyaları temizle";
            cleanState = AddTool("Geçici dosyaları temizle", "Bir günden eski geçici dosyaları siler. Önce ne kadar yer açılacağını gösterip sorar; silinen geri gelmez, kullanılan dosya atlanır.", cleanButton);
        }

        void SetupPrint()
        {
            printButton = Tool("Kuyruğu temizle", ClearPrints);
            printState = AddTool("Yazıcı kuyruğunu temizle", "Takılan yazdırma işlerini siler, yazdırma servisini yeniden başlatır. Bekleyen belgeleri yeniden yazdırman gerekir. Yönetici izni ister.", printButton);
        }

        void CleanTemp()
        {
            cleanButton.Enabled = false;
            cleanState.Text = "Taranıyor…";
            CleanPlan plan = null;
            Background(() => { plan = Cleaner.Scan(); }, () =>
            {
                cleanButton.Enabled = true;
                if (plan == null) { cleanState.Text = " "; return; }
                if (plan.Files.Count == 0) { cleanState.Text = "✓ Silinecek eski geçici dosya yok."; return; }
                if (!Ask(plan.Files.Count + " geçici dosya bulundu (" + Amount(plan.Bytes) + "). Silinsin mi?\n\nGeri Dönüşüm Kutusu'na gitmez, geri getirilemez. Bir günden yeni ve kullanılan dosyalara dokunulmaz." +
                    (IsAdmin ? "" : "\n\nWindows'un kendi geçici klasörü yalnızca yönetici olarak açınca temizlenir."))) { cleanState.Text = " "; return; }
                cleanButton.Enabled = false;
                cleanState.Text = "Siliniyor…";
                long[] r = null;
                Background(() => { r = Cleaner.Run(plan); }, () =>
                {
                    cleanButton.Enabled = true;
                    cleanState.Text = r == null ? " " : "✓ " + r[0] + " dosya silindi, " + Amount(r[1]) + " yer açıldı." + (r[2] > 0 ? " Kullanımda olan " + r[2] + " dosya atlandı." : "");
                    if (r != null && r[0] > 0) Note("Temizlik › Geçici dosyalar silindi", r[0] + " dosya, " + Amount(r[1]) + ". Geçici dosyalar geri getirilemez; programlar gerekirse yeniden oluşturur.");
                });
            });
        }

        void ClearPrints()
        {
            int n = 0;
            try { n = PrintQueue.Count(); }
            catch (Exception x)
            {
                if (!Expected(x)) throw;
                Report(x); // yonetici degilse yeniden acmayi onerir
                return;
            }
            if (n == 0) { printState.Text = "✓ Kuyrukta bekleyen iş yok."; return; }
            if (!Ask("Yazıcı kuyruğunda bekleyen işler silinsin mi?\n\nYazdırma servisi kısa süre durup yeniden başlar. Bekleyen belgeleri yeniden yazdırman gerekir.")) return;
            printButton.Enabled = false;
            printState.Text = "Temizleniyor…";
            int done = -1;
            Exception error = null;
            Background(() =>
            {
                try { done = PrintQueue.Clear(Tweaks.Services); }
                catch (Exception x) { if (!Expected(x)) throw; error = x; }
            }, () =>
            {
                printButton.Enabled = true;
                printState.Text = error != null ? "Temizlenemedi." : "✓ Kuyruk temizlendi (" + done + " dosya).";
                if (error == null) Note("Temizlik › Yazıcı kuyruğu temizlendi", done + " bekleyen iş silindi; belgeleri yeniden yazdırman gerekir.");
                if (error != null) Report(error);
            });
        }
    }
}
