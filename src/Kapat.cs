// Programi kapatma ve ayni sekilde yeniden acma (2.20'de Olcum.cs'den ayrildi: Bekci Yayinci Olcum.cs'yi tek basina kullanir)
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Management;

namespace ArkaPlanBekcisi
{
    /// Programi kapatmadan once nasil baslatildigini ogrenir, sonra ayni sekilde yeniden acar
    public class Restarter
    {
        string file;
        public string Options { get; private set; }

        static List<int> Roots(ProgramRow r) { return r.Pids.FindAll(p => !r.Pids.Contains(r.Parents[p])); }

        /// null: yeniden baslatilabilir; degilse nedeni
        public static string Refuse(ProgramRow r)
        {
            if (r.Path == null) return "Windows'un parçası";
            if (r.Path.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0) return "mağaza uygulaması, elle aç";
            int mine;
            using (Process me = Process.GetCurrentProcess()) mine = me.SessionId;
            foreach (int s in r.Sessions.Values) if (s != mine) return "servis olarak çalışıyor";
            // Hangi kopyanin ne icin acildigi bilinemez
            return Roots(r).Count == 1 ? null : "birden çok kopyası açık";
        }

        /// Yavas (WMI); arka planda cagirin. Baslatma bilgisi okunamazsa null
        public static Restarter Prepare(ProgramRow r)
        {
            string command = null;
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE ProcessId=" + Roots(r)[0]))
            using (ManagementObjectCollection list = s.Get())
                foreach (ManagementBaseObject o in list) using (o) command = o["CommandLine"] as string;
            return string.IsNullOrEmpty(command) ? null : new Restarter { file = r.Path, Options = Arguments(command, r.Path) };
        }

        /// Kaydedilmis bilgiden (Oyun modu, 2.35)
        public static Restarter From(string file, string options) { return new Restarter { file = file, Options = options }; }

        public static string Arguments(string command, string path)
        {
            command = command.Trim();
            if (command.StartsWith("\""))
            {
                int end = command.IndexOf('"', 1);
                return end < 0 ? "" : command.Substring(end + 1).Trim();
            }
            if (command.StartsWith(path, StringComparison.OrdinalIgnoreCase)) return command.Substring(path.Length).Trim();
            int space = command.IndexOf(' ');
            return space < 0 ? "" : command.Substring(space + 1).Trim();
        }

        /// Masaustu uzerinden acar: biz yonetici olsak da program normal yetkiyle baslar
        public void Start(int show)
        {
            dynamic windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
            int handle = 0;
            dynamic desktop = windows.FindWindowSW(0, 0, 8, ref handle, 1);
            if (desktop == null) throw new InvalidOperationException("Masaüstüne ulaşılamadı; programı elle aç.");
            desktop.Document.Application.ShellExecute(file, Options, System.IO.Path.GetDirectoryName(file), "open", show);
        }
    }

    public static class Closer
    {
        /// null: kapatilabilir; degilse neden kapatilamayacagi
        public static string Refuse(ProgramRow r, Info info)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
            if (r.Path == null || r.Path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) return "Bu Windows'un parçası; buradan kapatılamaz.";
            if (info.Advice == Advice.Dokunma) return "Bu dokunulmaması gereken bir program: " + info.Text;
            if (r.Pids.Contains(Process.GetCurrentProcess().Id)) return "Bu, şu an kullandığın program.";
            return null;
        }

        /// Once kibarca kapatmayi dener. Donen deger: hala calisan surec sayisi
        public static int Close(ProgramRow r, bool force)
        {
            List<Process> list = new List<Process>();
            int left = 0;
            foreach (int pid in r.Pids)
            {
                Process p = null;
                try
                {
                    p = Process.GetProcessById(pid);
                    // Listeden sonra numara baska programa gecmis olabilir
                    if (p.StartTime.ToFileTime() != r.Started[pid]) { p.Dispose(); continue; }
                    if (force) p.Kill(); else p.CloseMainWindow();
                    list.Add(p);
                }
                catch (ArgumentException) { }               // coktan kapanmis
                catch (InvalidOperationException) { if (p != null) p.Dispose(); }
                catch (Win32Exception) { left++; p.Dispose(); } // yetki yok
            }
            Stopwatch w = Stopwatch.StartNew();
            foreach (Process p in list)
            {
                if (!p.WaitForExit((int)Math.Max(0, 4000 - w.ElapsedMilliseconds))) left++;
                p.Dispose();
            }
            return left;
        }
    }
}
