// Bilgisayarin toplam kullanimi (2.21): disk okuma/yazma, ekran karti, internete cikan ag karti.
// Bekci Yayinci kullanir (yalnizca izleyici bagliyken). Windows'un sayaclari (PDH) okunur; yonetici gerekmez.
// MainForm'a bagimli degildir: yayinci ayrica derlenir (DERLE.bat).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace ArkaPlanBekcisi
{
    public class MachineTotals : IDisposable
    {
        IntPtr query, diskRead, diskWrite, gpu, gpuMemory;
        int gpuTurn;
        readonly Stopwatch clock = new Stopwatch();
        long netIn = -1, netOut = -1;
        NetworkInterface[] cards;
        int cardsAge;

        public double DiskRead, DiskWrite, NetIn, NetOut;
        public double Gpu = -1;          // -1: okunamadi (sayac yok)
        public long GpuMemory = -1;
        /// Surec numarasi -> motor turu -> yuzde (2.24)
        Dictionary<int, Dictionary<string, double>> gpuByPid = new Dictionary<int, Dictionary<string, double>>();

        /// Bir programin (butun sureclerinin) ekran karti kullanimi: Gorev Yoneticisi gibi en yogun motor turu
        public double GpuOf(IEnumerable<int> pids)
        {
            Dictionary<string, double> kinds = new Dictionary<string, double>();
            foreach (int pid in pids)
            {
                Dictionary<string, double> own;
                if (gpuByPid.TryGetValue(pid, out own)) foreach (KeyValuePair<string, double> k in own) AddTo(kinds, k.Key, k.Value);
            }
            return kinds.Count == 0 ? 0 : Math.Min(100, kinds.Values.Max());
        }

        static void AddTo(Dictionary<string, double> to, string key, double value)
        {
            double old;
            to.TryGetValue(key, out old);
            to[key] = old + value;
        }

        /// "pid_1234_luid_..._engtype_3D" -> 1234; anlasilmazsa -1
        public static int PidOf(string instance)
        {
            int pid;
            string[] p = instance.Split(new[] { (char)95 }, 3);
            return p.Length == 3 && p[0].Equals("pid", StringComparison.OrdinalIgnoreCase) && int.TryParse(p[1], out pid) ? pid : -1;
        }

        public MachineTotals()
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
            Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec", out diskRead);
            Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec", out diskWrite);
            Add(@"\GPU Engine(*)\Utilization Percentage", out gpu);
            Add(@"\GPU Adapter Memory(*)\Dedicated Usage", out gpuMemory);
            PdhCollectQueryData(query); // hiz sayaclari iki olcum ister
            clock.Start();
            ReadNet();
        }

        void Add(string path, out IntPtr counter)
        {
            if (PdhAddEnglishCounter(query, path, IntPtr.Zero, out counter) != 0) counter = IntPtr.Zero;
        }

        /// Iki saniyede bir: son olcumden bu yana ortalama
        public void Sample()
        {
            if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0)
            {
                DiskRead = Value(diskRead);
                DiskWrite = Value(diskWrite);
                // Ekran karti sayaci programlar coksa pahali: iki olcumde bir okunur
                if (gpu != IntPtr.Zero && gpuTurn++ % 2 == 0)
                {
                    Gpu = GpuBusy();
                    double m = Sum(gpuMemory);
                    GpuMemory = m < 0 ? -1 : (long)m;
                }
            }
            ReadNet();
        }

        static double Value(IntPtr counter)
        {
            if (counter == IntPtr.Zero) return 0;
            int type;
            Formatted v;
            if (PdhGetFormattedCounterValue(counter, Double | NoCap, out type, out v) != 0 || v.Status != 0) return 0;
            return Math.Max(0, v.Value);
        }

        /// Gorev Yoneticisi gibi: her motor turunun (3D, video, kopyalama...) toplami; en yogun olani
        double GpuBusy()
        {
            Dictionary<string, double> kinds = new Dictionary<string, double>();
            Dictionary<int, Dictionary<string, double>> each = new Dictionary<int, Dictionary<string, double>>();
            bool any = Each(gpu, (name, value) =>
            {
                int at = name.IndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
                string kind = at < 0 ? "" : name.Substring(at + 8);
                AddTo(kinds, kind, value);
                int pid = PidOf(name);
                if (pid < 0 || value <= 0) return;
                Dictionary<string, double> own;
                if (!each.TryGetValue(pid, out own)) each[pid] = own = new Dictionary<string, double>();
                AddTo(own, kind, value);
            });
            if (!any) return Gpu;
            gpuByPid = each;
            return kinds.Count == 0 ? 0 : Math.Min(100, kinds.Values.Max());
        }

        double Sum(IntPtr counter)
        {
            double total = 0;
            return Each(counter, (name, value) => total += value) ? total : -1;
        }

        static bool Each(IntPtr counter, Action<string, double> each)
        {
            if (counter == IntPtr.Zero) return false;
            uint size = 0, count;
            int r = PdhGetFormattedCounterArray(counter, Double | NoCap, ref size, out count, IntPtr.Zero);
            if (r != MoreData || size == 0) return r == 0;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(counter, Double | NoCap, ref size, out count, buffer) != 0) return false;
                // PDH_FMT_COUNTERVALUE_ITEM: ad isaretcisi, sonra 8'e hizali {durum, deger}
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = buffer + i * 24;
                    if (Marshal.ReadInt32(item, 8) != 0) continue;
                    double value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
                    each(Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? "", Math.Max(0, value));
                }
                return true;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        /// Internete cikan ag kartlari (ag gecidi olanlar): sanal kartlar iki kez sayilmasin
        void ReadNet()
        {
            if (cards == null || cardsAge++ >= 15)
            {
                cardsAge = 0;
                try
                {
                    cards = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel && n.GetIPProperties().GatewayAddresses.Count > 0).ToArray();
                }
                catch (NetworkInformationException) { cards = new NetworkInterface[0]; }
                netIn = netOut = -1; // kart listesi degisti: yeniden baslat
            }
            long inNow = 0, outNow = 0;
            foreach (NetworkInterface n in cards)
                try { IPInterfaceStatistics s = n.GetIPStatistics(); inNow += s.BytesReceived; outNow += s.BytesSent; }
                catch (NetworkInformationException) { }
            double seconds = clock.Elapsed.TotalSeconds;
            clock.Restart();
            if (netIn >= 0 && seconds > 0) { NetIn = Math.Max(0, inNow - netIn) / seconds; NetOut = Math.Max(0, outNow - netOut) / seconds; }
            netIn = inNow; netOut = outNow;
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) { PdhCloseQuery(query); query = IntPtr.Zero; }
        }

        const int Double = 0x200, NoCap = 0x8000, MoreData = unchecked((int)0x800007D2);

        [StructLayout(LayoutKind.Explicit)]
        struct Formatted { [FieldOffset(0)] public int Status; [FieldOffset(8)] public double Value; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(IntPtr counter, int format, out int type, out Formatted value);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhGetFormattedCounterArrayW")] static extern int PdhGetFormattedCounterArray(IntPtr counter, int format, ref uint size, out uint count, IntPtr buffer);
        [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);
    }
}
