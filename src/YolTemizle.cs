// Araçlar > Temizlik (2.15): bozuk PATH kayitlari ve gizlilik izleri.
// PATH: asil deger (turuyle) araclar.txt'ye yazilir; "Geri al" aynen geri getirir. Sonradan baska program PATH'i degistirdiyse
// onun ekledikleri korunur, yalnizca bizim cikardiklarimiz eski yerlerine konur.
// Gizlilik izleri: geri alinamaz; once sayilari gosterip sorar. Sabitlenen klasor ve dosyalara (atlama listeleri) dokunulmaz.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class PathEntry
    {
        public string Raw = "", Reason = "";
        public bool Machine;
        public int Index;
    }

    public static class PathVar
    {
        /// Testler gercek PATH'e dokunmasin diye anahtari degistirir: (bilgisayar mi, yazilabilir mi)
        public static Func<bool, bool, RegistryKey> Key = (machine, write) => machine
            ? Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", write)
            : Registry.CurrentUser.OpenSubKey("Environment", write);
        /// Testler: true donerse klasor yok sayilir (varsayilan: sabit diskte ve klasor yok)
        public static Func<string, bool> Missing = DefaultMissing;
        const string Prefix = "path|";

        static string Id(bool machine) { return Prefix + (machine ? "M" : "U"); }

        public static string Get(bool machine, out RegistryValueKind kind)
        {
            kind = RegistryValueKind.ExpandString;
            using (RegistryKey k = Key(machine, false))
            {
                if (k == null) return null;
                object v = k.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (v == null) return null;
                kind = k.GetValueKind("Path");
                return v as string;
            }
        }

        static void Put(bool machine, string value, RegistryValueKind kind)
        {
            using (RegistryKey k = Key(machine, true))
            {
                if (k == null) throw new InvalidOperationException("PATH ayarı açılamadı.");
                k.SetValue("Path", value, kind);
            }
            Announce();
        }

        static bool DefaultMissing(string expanded)
        {
            if (expanded.Contains('%') || !Path.IsPathRooted(expanded) || expanded.StartsWith(@"\\")) return false; // bilinmeyen degisken, ag yolu
            try
            {
                DriveInfo d = new DriveInfo(Path.GetPathRoot(expanded));
                if (d.DriveType != DriveType.Fixed || !d.IsReady) return false; // USB disk takili degil olabilir
                return !Directory.Exists(expanded);
            }
            catch (ArgumentException) { return false; }
            catch (IOException) { return false; }
        }

        /// Var olmayan ya da iki kez yazilmis kayitlar; yonetici degilse yalnizca kullanicinin PATH'i
        public static List<PathEntry> Find(bool machineToo)
        {
            List<PathEntry> found = new List<PathEntry>();
            foreach (bool machine in machineToo ? new[] { false, true } : new[] { false })
            {
                RegistryValueKind kind;
                string raw = Get(machine, out kind);
                if (raw == null) continue;
                string[] parts = raw.Split(';');
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = parts[i].Trim();
                    if (p == "") continue;
                    string x = Environment.ExpandEnvironmentVariables(p).TrimEnd('\\');
                    if (!seen.Add(x)) found.Add(new PathEntry { Raw = parts[i], Machine = machine, Index = i, Reason = "iki kez yazılmış" });
                    else if (Missing(x)) found.Add(new PathEntry { Raw = parts[i], Machine = machine, Index = i, Reason = "klasör yok" });
                }
            }
            return found;
        }

        /// Secilen kayitlari cikarir; asil deger once saklanir
        public static int Remove(List<PathEntry> chosen)
        {
            int n = 0;
            foreach (bool machine in new[] { false, true })
            {
                List<PathEntry> mine = chosen.Where(e => e.Machine == machine).ToList();
                if (mine.Count == 0) continue;
                RegistryValueKind kind;
                string raw = Get(machine, out kind);
                if (raw == null) continue;
                HashSet<int> drop = new HashSet<int>(mine.Select(e => e.Index));
                string[] parts = raw.Split(';');
                string now = string.Join(";", parts.Where((p, i) => !drop.Contains(i)).ToArray());
                // Ilk asil deger korunur; "son yazdigimiz" guncellenir
                string original = raw, before = Kept.Get(Id(machine));
                int originalKind = (int)kind;
                if (before != null)
                {
                    string[] k = Unpack(before);
                    if (k[2] == raw) { originalKind = int.Parse(k[0]); original = k[1]; } // arada baska degisiklik yoksa zincir surer
                    Kept.Drop(Id(machine));
                }
                Kept.Keep(Id(machine), Pack(originalKind, original, now));
                Put(machine, now, kind);
                n += drop.Count;
            }
            return n;
        }

        static string Pack(int kind, string original, string written) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(kind + "\n" + original + "\n" + written)); }
        static string[] Unpack(string v) { return Encoding.UTF8.GetString(Convert.FromBase64String(v)).Split('\n'); }

        public static bool Ours() { return Kept.Starting(Prefix).Count > 0; }
        public static bool OursMachine() { return Kept.Get(Id(true)) != null; }

        /// Asil PATH'e doner. Simdiki deger bizim yazdigimizsa asli aynen yazilir; degistiyse cikardiklarimiz eski yerlerine eklenir.
        public static int Restore(bool machineToo)
        {
            int n = 0;
            foreach (bool machine in machineToo ? new[] { false, true } : new[] { false }) if (RestoreScope(machine)) n++;
            return n;
        }

        /// Cikarilan kayit sayisi; buradan degistirilmediyse -1 (2.16, "Geri al" sayfasi)
        public static int Removed(bool machine)
        {
            string v = Kept.Get(Id(machine));
            if (v == null) return -1;
            string[] k = Unpack(v);
            return Math.Max(0, k[1].Split(';').Length - k[2].Split(';').Length);
        }

        /// Kullanici ya da sistem PATH'ini asil haline getirir; buradan degistirilmediyse false
        public static bool RestoreScope(bool machine)
        {
            {
                string v = Kept.Get(Id(machine));
                if (v == null) return false;
                string[] k = Unpack(v);
                RegistryValueKind kind = (RegistryValueKind)int.Parse(k[0]), nowKind;
                string original = k[1], written = k[2], now = Get(machine, out nowKind) ?? "";
                if (now == written) Put(machine, original, kind);
                else
                {
                    // Yazdigimiz deger, aslinin bazi parcalari cikarilmis halidir: cikarilanlari bul, eski yerlerine koy
                    string[] orig = original.Split(';'), wrote = written.Split(';');
                    List<string> cur = now.Split(';').ToList();
                    int j = 0;
                    for (int i = 0; i < orig.Length; i++)
                    {
                        if (j < wrote.Length && orig[i] == wrote[j]) { j++; continue; }
                        string p = orig[i].Trim();
                        Func<string, bool> same = x => x.Trim().Equals(p, StringComparison.OrdinalIgnoreCase);
                        if (cur.Count(same) >= orig.Count(same)) continue; // biri zaten geri eklemis
                        cur.Insert(Math.Min(i, cur.Count), orig[i]);
                    }
                    Put(machine, string.Join(";", cur.ToArray()), kind);
                }
                Kept.Drop(Id(machine));
            }
            return true;
        }

        /// Acik programlara PATH'in degistigini duyurur (yeni acilan pencereler yeni PATH'i gorur)
        static void Announce()
        {
            UIntPtr r;
            SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, UIntPtr.Zero, "Environment", 0x2, 1000, out r);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, UIntPtr w, string l, uint flags, uint timeout, out UIntPtr result);
    }

    public class TraceItem
    {
        public string Name = "";
        public int Count;
        public string Kind = ""; // recent, run, typed, search
    }

    public static class Traces
    {
        /// Testler gercek izlere dokunmasin diye degistirilir
        public static string RecentFolder = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        public static string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer";

        static int Values(string sub, string skip)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ExplorerKey + "\\" + sub))
                return k == null ? 0 : k.GetValueNames().Count(n => n != "" && !n.Equals(skip, StringComparison.OrdinalIgnoreCase));
        }

        static IEnumerable<string> Links()
        {
            try { return Directory.Exists(RecentFolder) ? Directory.GetFiles(RecentFolder, "*.lnk", SearchOption.TopDirectoryOnly) : new string[0]; }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        public static List<TraceItem> Find()
        {
            List<TraceItem> all = new List<TraceItem>
            {
                new TraceItem { Kind = "recent", Name = "Son kullanılan dosyalar listesi", Count = Links().Count() },
                new TraceItem { Kind = "run", Name = "Çalıştır (Win+R) geçmişi", Count = Values("RunMRU", "MRUList") },
                new TraceItem { Kind = "typed", Name = "Gezgin adres çubuğu geçmişi", Count = Values("TypedPaths", "") },
                new TraceItem { Kind = "search", Name = "Gezgin arama geçmişi", Count = Values("WordWheelQuery", "MRUListEx") },
            };
            return all.Where(t => t.Count > 0).ToList();
        }

        /// Kalici siler; silinen kayit sayisi
        public static int Clear(TraceItem t)
        {
            int n = 0;
            switch (t.Kind)
            {
                case "recent":
                    foreach (string f in Links())
                        try { File.Delete(f); n++; }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    Registry.CurrentUser.DeleteSubKeyTree(ExplorerKey + @"\RecentDocs", false);
                    break;
                case "run": n = DeleteValues("RunMRU"); break;
                case "typed": n = DeleteValues("TypedPaths"); break;
                case "search": n = DeleteValues("WordWheelQuery"); break;
            }
            return n;
        }

        static int DeleteValues(string sub)
        {
            int n = 0;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ExplorerKey + "\\" + sub, true))
            {
                if (k == null) return 0;
                foreach (string v in k.GetValueNames())
                {
                    if (v == "") continue;
                    if (!v.StartsWith("MRUList", StringComparison.OrdinalIgnoreCase)) n++;
                    k.DeleteValue(v, false);
                }
            }
            return n;
        }
    }

    public partial class MainForm
    {
        Label pathState, traceState;
        Button pathButton, pathBack, traceButton;

        void SetupPathTools()
        {
            pathButton = Tool("Bul…", FindPathEntries);
            pathButton.AccessibleName = "PATH kayıtlarını bul";
            pathBack = Tool("Geri al", RestorePath);
            pathBack.AccessibleName = "PATH kayıtlarını geri al";
            pathState = AddTool("Bozuk PATH kayıtları", "Programların komut ararken baktığı klasör listesinde (PATH) artık olmayan ya da iki kez yazılmış klasörleri bulur. Eski hali saklanır; \"Geri al\" ile aynen döner.", pathButton, pathBack);
            ShowPathBack();
        }

        /// Gezgin bolumunde (2.15): Temizlik bolumu kaydirma istemesin diye
        void SetupTraceTool()
        {
            traceButton = Tool("Temizle…", ClearTraces);
            traceButton.AccessibleName = "Gizlilik izlerini temizle";
            traceState = AddTool("Gizlilik izlerini temizle", "Son kullanılan dosyalar listesini, Çalıştır (Win+R) geçmişini ve Gezgin'in adres ve arama geçmişini siler. Önce sayıları gösterip sorar; silinen geri gelmez. Sabitlediklerine dokunulmaz.", traceButton);
        }

        void ShowPathBack() { bool ours = false; Try(() => { ours = PathVar.Ours(); }); pathBack.Enabled = ours; }

        void FindPathEntries()
        {
            bool admin = IsAdmin || PretendAdmin;
            List<PathEntry> found = null, all = null;
            Try(() => { found = PathVar.Find(admin); all = admin ? found : PathVar.Find(true); });
            if (found == null) return;
            int others = all.Count - found.Count;
            if (found.Count == 0) { pathState.Text = others > 0 ? "Sistem PATH'inde " + others + " bozuk kayıt var; onlar için yönetici olarak aç." : "✓ Bozuk PATH kaydı yok."; return; }
            List<PickItem> items = found.Select(e => new PickItem { Text = e.Raw.Trim() + "   (" + (e.Machine ? "sistem" : "kullanıcı") + ", " + e.Reason + ")", Checked = true, Tag = e }).ToList();
            if (!PickForm.Choose(this, "Bozuk PATH kayıtları", "Bu klasörler artık yok ya da listede iki kez yazılmış; çoğunlukla kaldırılan programlardan kalır. İşaretliler PATH'ten çıkarılır, klasörlere dokunulmaz.\n" +
                "Eski hali saklanır; \"Geri al\" ile aynen döner. Değişiklik, yeni açılan pencerelerde geçerli olur." + (others > 0 ? "\nSistem PATH'indeki " + others + " kayıt için yönetici olarak aç." : ""), items, "Çıkar")) { pathState.Text = " "; return; }
            List<PathEntry> chosen = items.Where(i => i.Checked).Select(i => (PathEntry)i.Tag).ToList();
            if (chosen.Count == 0) { pathState.Text = " "; return; }
            int n = 0;
            Try(() => { n = PathVar.Remove(chosen); });
            if (n > 0) pathState.Text = "✓ " + n + " kayıt PATH'ten çıkarıldı. Geri almak için \"Geri al\".";
            ShowPathBack();
        }

        void RestorePath()
        {
            bool admin = IsAdmin || PretendAdmin;
            if (PathVar.OursMachine() && !admin) { Denied("Sistem PATH'ini geri almak yönetici izni istiyor."); return; }
            if (!Ask("PATH eski haline getirilsin mi?\n\nÇıkarılan kayıtlar eski yerlerine döner. Sonradan programların eklediği kayıtlar korunur.")) return;
            int n = 0;
            Try(() => { n = PathVar.Restore(admin); });
            if (n > 0) pathState.Text = "✓ PATH eski haline getirildi.";
            ShowPathBack();
        }

        void ClearTraces()
        {
            List<TraceItem> found = null;
            Try(() => { found = Traces.Find(); });
            if (found == null) return;
            if (found.Count == 0) { traceState.Text = "✓ Silinecek iz yok."; return; }
            List<PickItem> items = found.Select(t => new PickItem { Text = t.Name + "   (" + t.Count + " kayıt)", Checked = true, Tag = t }).ToList();
            if (!PickForm.Choose(this, "Gizlilik izleri", "Windows'un tuttuğu geçmiş listeleri. İşaretliler kalıcı olarak silinir; dosyaların kendisine, sabitlediğin klasör ve dosyalara dokunulmaz.", items, "Sil")) { traceState.Text = " "; return; }
            List<TraceItem> chosen = items.Where(i => i.Checked).Select(i => (TraceItem)i.Tag).ToList();
            int total = chosen.Sum(t => t.Count);
            if (total == 0 || !Ask(total + " kayıt kalıcı olarak silinsin mi?\n\n" + string.Join("\n", chosen.Select(t => "• " + t.Name + ": " + t.Count).ToArray()) + "\n\nBu silme geri alınamaz.")) { traceState.Text = " "; return; }
            int n = 0;
            Try(() => { foreach (TraceItem t in chosen) n += Traces.Clear(t); });
            traceState.Text = "✓ " + n + " kayıt silindi.";
            if (n > 0) Note("Gezgin › Gizlilik izleri silindi", n + " kayıt: " + string.Join(", ", chosen.Select(t => t.Name).ToArray()) + ".");
            // Gezgin adres ve son dosya listesini bellekte tutar; yeniden baslamazsa eskisini geri yazabilir
            if (n > 0 && chosen.Any(t => t.Kind != "run")) RestartShell("Gezgin eski listeyi bellekte tutuyor; yeniden başlayınca silinmiş olarak kalır. ");
        }
    }
}
