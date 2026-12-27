// Araçlar > Gezgin > "Kullanımdaki dosya" (2.13): silinemeyen/taşınamayan dosyayı hangi programın tuttuğunu Windows'un Yeniden Başlatma Yöneticisi'ne (Restart Manager) sorar.
// Sorulduktan sonra o programı kapatır; önce düzgünce, olmazsa (yine sorarak) zorla. Windows'un kendi parçaları ve servisler kapatılmaz.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class Locker
    {
        public int Pid;
        public string Name = "", Path = "";
        public DateTime Started;
        public int Type;   // 1 pencereli, 2 konsol, 3 servis, 4 Gezgin, 1000 kritik
        public bool Service { get { return Type == 3; } }
        public bool Explorer { get { return Type == 4; } }
        public bool Critical { get { return Type == 1000; } }
    }

    public static class Lockers
    {
        /// Testler sahte sonuc verir
        public static Func<string[], List<Locker>> Fake;

        [StructLayout(LayoutKind.Sequential)]
        struct UniqueProcess { public int Pid; public System.Runtime.InteropServices.ComTypes.FILETIME Start; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ProcessInfo
        {
            public UniqueProcess Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string AppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string ServiceName;
            public int Type, Status, SessionId;
            [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmStartSession(out uint session, int flags, System.Text.StringBuilder key);
        [DllImport("rstrtmgr.dll")]
        static extern int RmEndSession(uint session);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmRegisterResources(uint session, uint files, string[] names, uint processes, UniqueProcess[] list, uint services, string[] serviceNames);
        [DllImport("rstrtmgr.dll")]
        static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] ProcessInfo[] info, ref uint reasons);

        /// Klasor secilirse icindeki dosyalar (en cok 2000) sorulur
        public static string[] Files(string path)
        {
            if (File.Exists(path)) return new[] { path };
            List<string> all = new List<string>();
            Stack<string> dirs = new Stack<string>();
            dirs.Push(path);
            while (dirs.Count > 0 && all.Count < 2000)
            {
                string d = dirs.Pop();
                try
                {
                    all.AddRange(Directory.GetFiles(d).Take(2000 - all.Count));
                    foreach (string s in Directory.GetDirectories(d))
                        if ((new DirectoryInfo(s).Attributes & FileAttributes.ReparsePoint) == 0) dirs.Push(s);
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
            return all.ToArray();
        }

        public static List<Locker> Find(string[] files)
        {
            if (Fake != null) return Fake(files);
            List<Locker> found = new List<Locker>();
            if (files.Length == 0) return found;
            uint session;
            System.Text.StringBuilder key = new System.Text.StringBuilder(64);
            if (RmStartSession(out session, 0, key) != 0) throw new Win32Exception();
            try
            {
                for (int at = 0; at < files.Length; at += 200)
                {
                    string[] part = files.Skip(at).Take(200).ToArray();
                    int e = RmRegisterResources(session, (uint)part.Length, part, 0, null, 0, null);
                    if (e != 0) throw new Win32Exception(e);
                }
                uint needed, count = 0, reasons = 0;
                int r = RmGetList(session, out needed, ref count, null, ref reasons);
                if (r == 234 && needed > 0) // ERROR_MORE_DATA
                {
                    ProcessInfo[] info = new ProcessInfo[needed];
                    count = needed;
                    r = RmGetList(session, out needed, ref count, info, ref reasons);
                    if (r != 0) throw new Win32Exception(r);
                    for (int i = 0; i < count; i++)
                    {
                        Locker l = new Locker { Pid = info[i].Process.Pid, Name = info[i].AppName, Type = info[i].Type };
                        long ft = (long)(uint)info[i].Process.Start.dwHighDateTime << 32 | (uint)info[i].Process.Start.dwLowDateTime;
                        try { l.Started = DateTime.FromFileTime(ft); } catch (ArgumentOutOfRangeException) { }
                        if (info[i].ServiceName != "" && l.Service) l.Name += " (" + info[i].ServiceName + " servisi)";
                        try { using (Process p = Process.GetProcessById(l.Pid)) l.Path = p.MainModule.FileName; }
                        catch (ArgumentException) { }
                        catch (Win32Exception) { }
                        catch (InvalidOperationException) { }
                        if (!found.Exists(x => x.Pid == l.Pid)) found.Add(l);
                    }
                }
                else if (r != 0) throw new Win32Exception(r);
            }
            finally { RmEndSession(session); }
            return found;
        }

        /// Kapatilmamasi gerekenler: Windows'un kritik parcalari, servisler, Windows klasorundeki programlar (Gezgin haric)
        public static string Refuse(Locker l)
        {
            if (l.Critical) return "Windows'un kritik bir parçası";
            if (l.Service) return "bir Windows servisi";
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
            if (!l.Explorer && l.Path != "" && l.Path.StartsWith(win, StringComparison.OrdinalIgnoreCase)) return "Windows'un bir parçası";
            if (l.Pid == Process.GetCurrentProcess().Id) return "Arka Plan Bekçisi'nin kendisi";
            return null;
        }
    }

    public partial class MainForm
    {
        Label lockState;
        Button lockFile, lockFolder;
        /// Testler: dosya secimi penceresi acilmasin
        public static Func<bool, string> PathAnswer;
        public bool LockBusy { get; private set; }

        void SetupLockTool()
        {
            lockFile = Tool("Dosya seç…", () => FindLockers(false));
            lockFile.AccessibleName = "Kullanımdaki dosya";
            lockFolder = Tool("Klasör seç…", () => FindLockers(true));
            lockFolder.AccessibleName = "Kullanımdaki klasör";
            lockState = AddTool("\"Bu dosya kullanımda\" çözücü", "Silinemeyen ya da taşınamayan dosyayı veya klasörü seç; onu hangi programın tuttuğunu söyler, istersen o programı kapatır.", lockFile, lockFolder);
        }

        string ChoosePath(bool folder)
        {
            if (PathAnswer != null) return PathAnswer(folder);
            if (folder) return ChooseFolder("Silinemeyen ya da taşınamayan klasörü seç.");
            using (OpenFileDialog d = new OpenFileDialog { Title = "Silinemeyen ya da taşınamayan dosyayı seç", CheckFileExists = true, DereferenceLinks = false })
                return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null;
        }

        void FindLockers(bool folder)
        {
            if (LockBusy) return;
            string path = ChoosePath(folder);
            if (path == null) return;
            LockBusy = true;
            lockFile.Enabled = lockFolder.Enabled = false;
            lockState.Text = "Bakılıyor…";
            List<Locker> found = null;
            string name = Path.GetFileName(path.TrimEnd('\\'));
            Background(() => { found = Lockers.Find(Lockers.Files(path)); }, () =>
            {
                LockBusy = false;
                lockFile.Enabled = lockFolder.Enabled = true;
                if (found == null) { lockState.Text = "Bakılamadı."; return; }
                if (found.Count == 0) { lockState.Text = "\"" + name + "\" şu an hiçbir programda açık değil." + (IsAdmin ? "" : " Yönetici olarak açarsan başka kullanıcıların programlarına da bakılır."); return; }
                lockState.Text = "\"" + name + "\" şunlarda açık: " + string.Join(", ", found.Select(x => x.Name).ToArray()) + ".";
                CloseLockers(found, name);
            });
        }

        void CloseLockers(List<Locker> found, string name)
        {
            List<Locker> can = found.Where(x => Lockers.Refuse(x) == null).ToList();
            string cannot = string.Join("\n", found.Where(x => Lockers.Refuse(x) != null).Select(x => "• " + x.Name + " (" + Lockers.Refuse(x) + "; kapatılmaz)").ToArray());
            if (can.Count == 0) { Say("\"" + name + "\" şunlar tarafından kullanılıyor:\n" + cannot + "\n\nBilgisayarı yeniden başlatınca serbest kalır."); return; }
            bool explorer = can.Exists(x => x.Explorer);
            if (!Ask("\"" + name + "\" şu programlarda açık:\n" + string.Join("\n", can.Select(x => "• " + x.Name).ToArray()) + (cannot == "" ? "" : "\n" + cannot) +
                "\n\nBunlar kapatılsın mı? Kaydedilmemiş işler kaybolabilir; önce o programlarda kaydet." + (explorer ? "\nGezgin (masaüstü ve görev çubuğu) yeniden başlatılır." : ""))) return;
            List<string> left = new List<string>();
            foreach (Locker l in can)
            {
                if (l.Explorer) { RestartShell(""); continue; }
                try
                {
                    using (Process p = Process.GetProcessById(l.Pid))
                    {
                        if (l.Started != DateTime.MinValue && Math.Abs((p.StartTime - l.Started).TotalSeconds) > 2) continue; // numara baska programa gecmis
                        p.CloseMainWindow();
                        if (!p.WaitForExit(5000))
                        {
                            if (Ask(l.Name + " kapanmadı (belki kaydetmek ister). Zorla kapatılsın mı? Kaydedilmemiş işler kaybolur.")) { p.Kill(); p.WaitForExit(3000); }
                            else left.Add(l.Name);
                        }
                    }
                }
                catch (ArgumentException) { } // zaten kapanmis
                catch (InvalidOperationException) { }
                catch (Win32Exception) { left.Add(l.Name + " (yönetici izni gerekebilir)"); }
            }
            Note("Kilitli dosya › Kullanan programlar kapatıldı", name + ": " + string.Join(", ", can.Where(x => !left.Contains(x.Name)).Select(x => x.Name).ToArray()) + ".");
            lockState.Text = left.Count == 0 ? "✓ Kapatıldı; \"" + name + "\" artık serbest olmalı." : "Kapanmayanlar: " + string.Join(", ", left.ToArray()) + ".";
        }
    }
}
