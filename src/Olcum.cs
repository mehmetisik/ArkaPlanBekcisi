// Calisan programlarin islemci, bellek ve disk kullanimi. Tek sistem cagrisiyla hepsi okunur (hafif).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace ArkaPlanBekcisi
{
    /// Ayni exe'nin butun surecleri tek satirdir (ornegin Chrome'un 14 sureci)
    public class ProgramRow
    {
        public string Key, Name, Path;      // Path null ise Windows cekirdegi ya da korunan surec
        public List<int> Pids = new List<int>();
        public Dictionary<int, long> Started = new Dictionary<int, long>();
        public Dictionary<int, int> Parents = new Dictionary<int, int>(), Sessions = new Dictionary<int, int>();
        public long Memory;
        public double CpuNow, CpuAvg, DiskAvg, DiskNow; // yuzde, yuzde, bayt/sn, bayt/sn
        public double Seconds;                 // ortalamanin kapsadigi sure
        internal Queue<double[]> History = new Queue<double[]>();
        internal double CpuTicks, Bytes;       // bu turdaki artis

        public string Strain(long totalMemory)
        {
            List<string> s = new List<string>();
            // Kisa siciramalar sayilmasin: islemci ve disk icin en az 20 saniyelik olcum gerekir
            if (Seconds >= 20 && CpuAvg >= Sampler.CpuLimit) s.Add("işlemci");
            if (totalMemory > 0 && Memory >= totalMemory * Sampler.MemoryLimit) s.Add("bellek");
            if (Seconds >= 20 && DiskAvg >= Sampler.DiskLimit) s.Add("disk");
            return string.Join(", ", s.ToArray());
        }
    }

    public class Sampler
    {
        public const double CpuLimit = 15, MemoryLimit = 0.10, DiskLimit = 10 * 1024 * 1024, Window = 30;

        class Last { public long Cpu, Io, Created; public string Key, Path, Name; }

        readonly Dictionary<int, Last> last = new Dictionary<int, Last>();
        readonly Dictionary<string, ProgramRow> rows = new Dictionary<string, ProgramRow>(StringComparer.OrdinalIgnoreCase);
        readonly Stopwatch clock = new Stopwatch();
        readonly List<KeyValuePair<string, string>> drives = new List<KeyValuePair<string, string>>();
        IntPtr buffer = IntPtr.Zero;
        int size = 512 * 1024;

        public readonly long TotalMemory;
        public long UsedMemory;
        public double TotalCpu, LastSeconds; // LastSeconds: son olcumun kapsadigi sure; ilk olcumde 0

        public Sampler()
        {
            MEMORYSTATUSEX m = Memory();
            TotalMemory = (long)m.ullTotalPhys;
            StringBuilder b = new StringBuilder(512);
            foreach (string d in Environment.GetLogicalDrives())
                if (QueryDosDevice(d.TrimEnd('\\'), b, b.Capacity) != 0) drives.Add(new KeyValuePair<string, string>(b.ToString() + "\\", d));
        }

        static MEMORYSTATUSEX Memory()
        {
            MEMORYSTATUSEX m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            GlobalMemoryStatusEx(ref m);
            return m;
        }

        /// Pencere kucukken olcum durur; donunce eski sayac farki ortalamayi bozmasin
        public void Reset()
        {
            last.Clear(); rows.Clear(); clock.Reset();
        }

        public List<ProgramRow> Sample()
        {
            double seconds = clock.IsRunning ? clock.Elapsed.TotalSeconds : 0;
            clock.Restart();
            LastSeconds = seconds;
            MEMORYSTATUSEX m = Memory();
            UsedMemory = (long)(m.ullTotalPhys - m.ullAvailPhys);

            Fill();
            foreach (ProgramRow r in rows.Values) { r.Pids.Clear(); r.Started.Clear(); r.Parents.Clear(); r.Sessions.Clear(); r.Memory = 0; r.CpuTicks = 0; r.Bytes = 0; }
            HashSet<int> alive = new HashSet<int>();
            for (IntPtr p = buffer; ; )
            {
                int next = Marshal.ReadInt32(p);
                int pid = (int)Marshal.ReadInt64(p, 80);
                if (pid != 0)
                {
                    alive.Add(pid);
                    Add(p, pid);
                }
                if (next == 0) break;
                p = new IntPtr(p.ToInt64() + next);
            }
            List<int> gone = new List<int>();
            foreach (int pid in last.Keys) if (!alive.Contains(pid)) gone.Add(pid);
            foreach (int pid in gone) last.Remove(pid);

            List<string> empty = new List<string>();
            List<ProgramRow> result = new List<ProgramRow>();
            TotalCpu = 0;
            foreach (ProgramRow r in rows.Values)
            {
                if (r.Pids.Count == 0) { empty.Add(r.Key); continue; }
                if (seconds > 0)
                {
                    r.CpuNow = Math.Min(100, r.CpuTicks / 1e7 / seconds / Environment.ProcessorCount * 100);
                    r.DiskNow = r.Bytes / seconds;
                    r.History.Enqueue(new[] { r.CpuTicks, r.Bytes, seconds });
                    double cpu, bytes, total;
                    for (; ; )
                    {
                        cpu = bytes = total = 0;
                        foreach (double[] h in r.History) { cpu += h[0]; bytes += h[1]; total += h[2]; }
                        if (total <= Window || r.History.Count == 1) break;
                        r.History.Dequeue();
                    }
                    r.Seconds = total;
                    r.CpuAvg = Math.Min(100, cpu / 1e7 / total / Environment.ProcessorCount * 100);
                    r.DiskAvg = bytes / total;
                    TotalCpu += r.CpuNow;
                }
                result.Add(r);
            }
            foreach (string k in empty) rows.Remove(k);
            TotalCpu = Math.Min(100, TotalCpu);
            return result;
        }

        void Add(IntPtr p, int pid)
        {
            long created = Marshal.ReadInt64(p, 32);
            long cpu = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48);
            long io = Marshal.ReadInt64(p, 232) + Marshal.ReadInt64(p, 240);
            Last l;
            bool known = last.TryGetValue(pid, out l) && l.Created == created; // numara yeniden kullanilmis olabilir
            if (!known)
            {
                int length = (ushort)Marshal.ReadInt16(p, 56);
                IntPtr text = Marshal.ReadIntPtr(p, 64);
                l = new Last { Created = created };
                l.Name = text == IntPtr.Zero ? "Sistem" : Marshal.PtrToStringUni(text, length / 2);
                l.Path = ImagePath(pid);
                l.Key = l.Path ?? l.Name;
                last[pid] = l;
            }
            ProgramRow r;
            if (!rows.TryGetValue(l.Key, out r)) rows[l.Key] = r = new ProgramRow { Key = l.Key, Path = l.Path, Name = l.Name };
            r.Pids.Add(pid);
            r.Started[pid] = created;
            r.Parents[pid] = (int)Marshal.ReadInt64(p, 88);
            r.Sessions[pid] = Marshal.ReadInt32(p, 100);
            // Ayrilan bellek: Windows sikisip bellegi sikistirinca da programin gercek istegini gosterir
            r.Memory += Marshal.ReadInt64(p, 200);
            if (known) { r.CpuTicks += Math.Max(0, cpu - l.Cpu); r.Bytes += Math.Max(0, io - l.Io); }
            l.Cpu = cpu; l.Io = io;
        }

        void Fill()
        {
            for (; ; )
            {
                if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal(size);
                int needed;
                int status = NtQuerySystemInformation(5, buffer, size, out needed);
                if (status == 0) return;
                if (status != unchecked((int)0xC0000004)) throw new Win32Exception("Çalışan programlar okunamadı (0x" + status.ToString("X8") + ")");
                Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
                size = Math.Max(size * 2, needed + 64 * 1024);
            }
        }

        /// Sureci acmadan yolunu sorar; yonetici olmadan servislerin yolu da gelir
        string ImagePath(int pid)
        {
            const int max = 2048;
            IntPtr text = Marshal.AllocHGlobal(max), info = Marshal.AllocHGlobal(24);
            try
            {
                Marshal.WriteInt64(info, 0, pid);
                Marshal.WriteInt64(info, 8, 0);
                Marshal.WriteInt16(info, 10, (short)max);
                Marshal.WriteIntPtr(info, 16, text);
                int needed;
                if (NtQuerySystemInformation(88, info, 24, out needed) != 0) return null;
                int length = (ushort)Marshal.ReadInt16(info, 8);
                if (length == 0) return null;
                string path = Marshal.PtrToStringUni(text, length / 2);
                foreach (KeyValuePair<string, string> d in drives)
                    if (path.StartsWith(d.Key, StringComparison.OrdinalIgnoreCase)) return d.Value + path.Substring(d.Key.Length);
                return null;
            }
            finally { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(info); }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, a, b, c, d, e; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint QueryDosDevice(string name, StringBuilder target, int max);
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int type, IntPtr data, int size, out int needed);
    }
}
