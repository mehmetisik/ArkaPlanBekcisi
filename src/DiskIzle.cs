// Disk etkinligi motoru (2.20'de ayrildi; Bekci Yayinci da kullanir). Arayuz: DiskEtkinlik.cs
// "Disk etkinliği" sekmesi (2.18): hangi program hangi dosyayi okuyor, yaziyor, olusturuyor, siliyor (Kaynak İzleyicisi / Process Monitor gibi).
// Windows'un cekirdek dosya olaylari (ETW, Microsoft-Windows-Kernel-File) dinlenir. Dosyalarin icine bakilmaz: yalnizca adi, boyutu ve programi.
// Yalnizca "İzlemeyi başlat"a basinca ve pencere acikken calisir; veriler yalnizca bellekte durur. Yonetici ister.
// Olay alanlari Windows'tan (TDH) adiyla okunur; Windows surumu alan sirasini degistirse de dogru okunur.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public enum DiskOp { Open, NewFile, Read, Write, Name, NameGone, Delete, Rename, Close }

    /// Tek bir cekirdek dosya olayi. Object: acik dosya nesnesi; Key: dosyanin kendisi (ad olaylari bununla gelir)
    public class DiskEvent
    {
        public DiskOp Op;
        public int Pid;
        public ulong Object, Key;
        public long Size;
        public string Name;
        public DateTime Time;
    }

    /// Bir programin bir dosyayla yaptiklari
    public class DiskRow
    {
        public string Key, Path = "", Program = "", RenamedTo = "";
        public int Pid, Reads, Writes;
        public long ReadBytes, WriteBytes;
        public bool Created, Deleted;
        public DateTime First, Last;

        public bool Unknown { get { return Path == ""; } }
        public string File { get { return Unknown ? "(izleme başlamadan açılmış dosyalar)" : System.IO.Path.GetFileName(Path.TrimEnd('\\')); } }
        public string Folder { get { if (Unknown) return ""; string d = System.IO.Path.GetDirectoryName(Path); return d ?? ""; } }

        public string What
        {
            get
            {
                if (Deleted) return "Silindi";
                if (RenamedTo != "") return "Adı değişti";
                if (Created) return Writes > 0 ? "Yeni dosya, yazıldı" : "Yeni dosya";
                if (Reads > 0 && Writes > 0) return "Okundu, yazıldı";
                return Writes > 0 ? "Yazıldı" : "Okundu";
            }
        }
    }

    /// Ham olaylari "program + dosya" satirlarina toplar. Arayuz iki saniyede bir besler.
    public class DiskActivity
    {
        public const int MaxRows = 20000, MaxNames = 300000;
        readonly Dictionary<ulong, string> byObject = new Dictionary<ulong, string>(), byKey = new Dictionary<ulong, string>();
        public readonly Dictionary<string, DiskRow> Rows = new Dictionary<string, DiskRow>(StringComparer.OrdinalIgnoreCase);
        public long Events, Dropped, ReadTotal, WriteTotal;
        /// \Device\HarddiskVolume3\... -> C:\...
        public Func<string, string> Dos = DevicePaths.ToDos;
        /// Surec numarasindan program adi
        public Func<int, string> ProgramOf = pid => "PID " + pid;
        readonly Dictionary<int, string> programs = new Dictionary<int, string>();
        /// Bekci Yayinci: son gonderimden beri degisen satirlar (null: izlenmiyor)
        public HashSet<string> Changed;

        /// Degisenlerin en cok "most" tanesini verir ve listeden cikarir
        public List<DiskRow> TakeChanged(int most)
        {
            List<DiskRow> list = new List<DiskRow>();
            if (Changed == null) return list;
            foreach (string k in Changed.Take(most).ToList())
            {
                Changed.Remove(k);
                DiskRow r;
                if (Rows.TryGetValue(k, out r)) list.Add(r);
            }
            return list;
        }

        /// Uzak bilgisayardan gelen satir: ayni anahtarli satirin yerine gecer (degerler toplamdir)
        public void Merge(DiskRow r)
        {
            if (!Rows.ContainsKey(r.Key) && Rows.Count >= MaxRows) { Dropped++; return; }
            Rows[r.Key] = r;
            Events++;
        }

        public void Add(DiskEvent e)
        {
            Events++;
            DiskRow r;
            switch (e.Op)
            {
                case DiskOp.Name: Remember(byKey, e.Key, e.Name); return;
                case DiskOp.NameGone: byKey.Remove(e.Key); return;
                case DiskOp.Close: byObject.Remove(e.Object); return;
                case DiskOp.Open: Remember(byObject, e.Object, e.Name); return;
                case DiskOp.NewFile:
                    Remember(byObject, e.Object, e.Name);
                    r = Row(e.Pid, Dos(e.Name), e.Time);
                    if (r != null) r.Created = true;
                    return;
                case DiskOp.Delete:
                    r = Row(e.Pid, Dos(NameOf(e) ?? e.Name ?? ""), e.Time);
                    if (r != null) r.Deleted = true;
                    return;
                case DiskOp.Rename:
                    r = Row(e.Pid, Dos(NameOf(e) ?? ""), e.Time);
                    if (r != null) r.RenamedTo = Dos(e.Name ?? "");
                    return;
                case DiskOp.Read:
                case DiskOp.Write:
                    r = Row(e.Pid, Dos(NameOf(e) ?? ""), e.Time);
                    bool read = e.Op == DiskOp.Read;
                    if (read) ReadTotal += e.Size; else WriteTotal += e.Size;
                    if (r == null) return;
                    if (read) { r.Reads++; r.ReadBytes += e.Size; } else { r.Writes++; r.WriteBytes += e.Size; }
                    return;
            }
        }

        string NameOf(DiskEvent e)
        {
            string n;
            if (e.Object != 0 && byObject.TryGetValue(e.Object, out n)) return n;
            if (e.Key != 0 && byKey.TryGetValue(e.Key, out n)) return n;
            return null;
        }

        static void Remember(Dictionary<ulong, string> map, ulong id, string name)
        {
            if (id == 0 || string.IsNullOrEmpty(name)) return;
            if (map.Count >= MaxNames) map.Clear(); // cok uzun izlemede bellek dolmasin
            map[id] = name;
        }

        DiskRow Row(int pid, string path, DateTime t)
        {
            string key = pid + "|" + path;
            DiskRow r;
            if (Rows.TryGetValue(key, out r)) { r.Last = t; if (Changed != null) Changed.Add(key); return r; }
            if (Rows.Count >= MaxRows) { Dropped++; return null; }
            if (Changed != null) Changed.Add(key);
            string program;
            if (!programs.TryGetValue(pid, out program)) programs[pid] = program = ProgramOf(pid);
            Rows[key] = r = new DiskRow { Key = key, Pid = pid, Path = path, Program = program, First = t, Last = t };
            return r;
        }

        /// Windows'un kendi isi: cekirdek, Windows klasoru, NTFS ic dosyalari ($Mft...)
        public static bool Windows(DiskRow r, string windir)
        {
            if (r.Pid == 0 || r.Pid == 4 || r.Program == "Registry" || r.Program == "MemCompression") return true;
            return !r.Unknown && (r.Path.StartsWith(windir, StringComparison.OrdinalIgnoreCase) || r.Path.Contains(@"\$") || r.Path.IndexOf(@"\System Volume Information", StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }

    /// Windows'un ic disk adlarini surucu harfine cevirir
    public static class DevicePaths
    {
        static Dictionary<string, string> map;

        public static void Reset() { map = null; }

        public static string ToDos(string path)
        {
            if (string.IsNullOrEmpty(path)) return path ?? "";
            Dictionary<string, string> m = map;
            if (m == null) map = m = Read();
            foreach (KeyValuePair<string, string> x in m)
                if (path.StartsWith(x.Key + "\\", StringComparison.OrdinalIgnoreCase)) return x.Value + path.Substring(x.Key.Length);
            if (path.StartsWith(@"\Device\Mup\", StringComparison.OrdinalIgnoreCase)) return @"\\" + path.Substring(12);
            return path;
        }

        static Dictionary<string, string> Read()
        {
            Dictionary<string, string> m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            StringBuilder b = new StringBuilder(1024);
            for (char c = 'A'; c <= 'Z'; c++)
                if (QueryDosDevice(c + ":", b, b.Capacity) > 0) m[b.ToString()] = c + ":";
            return m;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int QueryDosDevice(string name, StringBuilder target, int size);
    }

    /// Windows'un cekirdek dosya olaylarini dinler (yonetici ister)
    public class DiskMonitor : IDisposable
    {
        public static string Session = "ArkaPlanBekcisiDisk";
        static readonly Guid KernelFile = new Guid("EDD08927-9CC4-4E65-B970-C2560FB5C289");
        // FILENAME 0x10, CREATE 0x80, READ 0x100, WRITE 0x200, DELETE_PATH 0x400, RENAME_PATH 0x800, CREATE_NEW_FILE 0x1000
        const ulong Keywords = 0x10 | 0x80 | 0x100 | 0x200 | 0x400 | 0x800 | 0x1000;
        const int MaxQueue = 400000;

        readonly object gate = new object();
        List<DiskEvent> queue = new List<DiskEvent>();
        readonly EventCallback callback; // cop toplayici silmesin
        readonly Dictionary<int, Layout> layouts = new Dictionary<int, Layout>();
        ulong session, trace;
        Thread thread;
        public long Lost;

        public bool Running { get { return thread != null; } }

        public DiskMonitor() { callback = OnEvent; }

        /// 0: basladi; 5: yonetici izni yok; digerleri Windows hata numarasi
        public int Start()
        {
            if (Running) return 0;
            IntPtr p = Properties();
            IntPtr name = IntPtr.Zero, log = IntPtr.Zero;
            try
            {
                ControlTrace(0, Session, p, 1); // onceki calismadan kalmis oturum varsa kapat
                FillProperties(p);
                int e = StartTrace(out session, Session, p);
                if (e != 0) return e;
                Guid id = KernelFile;
                e = EnableTraceEx2(session, ref id, 1, 5, Keywords, 0, 0, IntPtr.Zero);
                if (e != 0) { StopSession(); return e; }
                // EVENT_TRACE_LOGFILEW (x64, 448 bayt)
                name = Marshal.StringToHGlobalUni(Session);
                log = Marshal.AllocHGlobal(448);
                for (int i = 0; i < 448; i += 8) Marshal.WriteInt64(log, i, 0);
                Marshal.WriteIntPtr(log, 8, name);
                Marshal.WriteInt32(log, 28, 0x10000100); // canli + yeni olay bicimi
                Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(callback));
                trace = OpenTrace(log);
                if (trace == ulong.MaxValue) { e = Marshal.GetLastWin32Error(); StopSession(); return e; }
                ulong handle = trace;
                Lost = 0;
                thread = new Thread(() => ProcessTrace(new[] { handle }, 1, IntPtr.Zero, IntPtr.Zero)) { IsBackground = true, Name = "Disk etkinliği" };
                thread.Start();
                return 0;
            }
            finally
            {
                Marshal.FreeHGlobal(p);
                if (name != IntPtr.Zero) Marshal.FreeHGlobal(name);
                if (log != IntPtr.Zero) Marshal.FreeHGlobal(log);
            }
        }

        public void Stop()
        {
            if (!Running) return;
            StopSession();
            CloseTrace(trace);
            thread.Join(3000);
            thread = null;
        }

        public void Dispose() { Stop(); }

        /// Program cokup kapandiysa Windows'ta kalan izleme oturumunu kapatir (yonetici degilse bir sey yapmaz)
        public static void StopLeftover() { try { StopSession(); } catch (Exception) { } }

        public List<DiskEvent> Drain()
        {
            lock (gate) { List<DiskEvent> all = queue; queue = new List<DiskEvent>(); return all; }
        }

        void OnEvent(IntPtr record)
        {
            try
            {
                int id = (ushort)Marshal.ReadInt16(record, 40);
                DiskOp op;
                switch (id)
                {
                    case 10: op = DiskOp.Name; break;
                    case 11: op = DiskOp.NameGone; break;
                    case 12: op = DiskOp.Open; break;
                    case 14: op = DiskOp.Close; break;
                    case 15: op = DiskOp.Read; break;
                    case 16: op = DiskOp.Write; break;
                    case 26: op = DiskOp.Delete; break;
                    case 27: op = DiskOp.Rename; break;
                    case 30: op = DiskOp.NewFile; break;
                    default: return;
                }
                int version = Marshal.ReadByte(record, 42), key = id << 8 | version;
                Layout l;
                if (!layouts.TryGetValue(key, out l)) layouts[key] = l = Layout.Of(record);
                if (l == null) return;
                DiskEvent e = new DiskEvent { Op = op, Pid = Marshal.ReadInt32(record, 12), Time = DateTime.Now };
                if (!l.Read(record, e)) return;
                lock (gate) { if (queue.Count < MaxQueue) queue.Add(e); else Lost++; }
            }
            catch (Exception) { } // tek bozuk olay izlemeyi durdurmasin
        }

        /// Bir olay turunun alanlari (Windows'tan okunur)
        class Layout
        {
            string[] names;
            int[] types;
            int[] lengths;

            public static Layout Of(IntPtr record)
            {
                int size = 0;
                if (TdhGetEventInformation(record, 0, IntPtr.Zero, IntPtr.Zero, ref size) != 122) return null;
                IntPtr b = Marshal.AllocHGlobal(size);
                try
                {
                    if (TdhGetEventInformation(record, 0, IntPtr.Zero, b, ref size) != 0) return null;
                    int count = Marshal.ReadInt32(b, 104);
                    Layout l = new Layout { names = new string[count], types = new int[count], lengths = new int[count] };
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr p = new IntPtr(b.ToInt64() + 112 + i * 24);
                        if (Marshal.ReadInt32(p, 0) != 0) return null; // yapi/dizi beklenmez
                        l.names[i] = Marshal.PtrToStringUni(new IntPtr(b.ToInt64() + Marshal.ReadInt32(p, 4)));
                        l.types[i] = (ushort)Marshal.ReadInt16(p, 8);
                        l.lengths[i] = (ushort)Marshal.ReadInt16(p, 18);
                    }
                    return l;
                }
                finally { Marshal.FreeHGlobal(b); }
            }

            /// Alanlari sirayla okur; false: olay beklenenden kisa
            public bool Read(IntPtr record, DiskEvent e)
            {
                int length = (ushort)Marshal.ReadInt16(record, 86);
                IntPtr data = Marshal.ReadIntPtr(record, 96);
                int pointer = (Marshal.ReadInt16(record, 4) & 0x20) != 0 ? 4 : 8, at = 0;
                for (int i = 0; i < names.Length; i++)
                {
                    int t = types[i], n;
                    IntPtr p = new IntPtr(data.ToInt64() + at);
                    if (t == 1) // UNICODESTRING, sonu 0
                    {
                        int end = at;
                        while (end + 1 < length && Marshal.ReadInt16(data, end) != 0) end += 2;
                        string s = Marshal.PtrToStringUni(p, (end - at) / 2);
                        if (names[i] == "FileName" || names[i] == "FilePath") e.Name = s;
                        at = end + 2;
                        continue;
                    }
                    switch (t)
                    {
                        case 3: case 4: n = 1; break;
                        case 5: case 6: n = 2; break;
                        case 7: case 8: case 11: case 13: case 20: n = 4; break;
                        case 9: case 10: case 12: case 17: case 21: n = 8; break;
                        case 15: case 18: n = 16; break;
                        case 16: n = pointer; break;
                        case 14: n = lengths[i]; break;
                        default: return true; // bilinmeyen tur: okunabilenler yeter
                    }
                    if (at + n > length) return false;
                    string name = names[i];
                    if (name == "FileObject") e.Object = n == 8 ? (ulong)Marshal.ReadInt64(p) : (uint)Marshal.ReadInt32(p);
                    else if (name == "FileKey") e.Key = n == 8 ? (ulong)Marshal.ReadInt64(p) : (uint)Marshal.ReadInt32(p);
                    else if (name == "IOSize") e.Size = (uint)Marshal.ReadInt32(p);
                    at += n;
                }
                return true;
            }
        }

        // EVENT_TRACE_PROPERTIES (x64): 120 bayt + oturum adi
        const int PropertySize = 120 + 2 * 1024;
        static IntPtr Properties() { IntPtr p = Marshal.AllocHGlobal(PropertySize); FillProperties(p); return p; }
        static void FillProperties(IntPtr p)
        {
            for (int i = 0; i < PropertySize; i += 8) Marshal.WriteInt64(p, i, 0);
            Marshal.WriteInt32(p, 0, PropertySize);
            Marshal.WriteInt32(p, 40, 1);          // saat: QPC
            Marshal.WriteInt32(p, 44, 0x20000);    // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 256);        // tampon KB (disk olaylari cok)
            Marshal.WriteInt32(p, 52, 4);
            Marshal.WriteInt32(p, 56, 64);
            Marshal.WriteInt32(p, 64, 0x100);      // canli, dosyaya yazma
            Marshal.WriteInt32(p, 68, 1);          // saniyede bir gonder
            Marshal.WriteInt32(p, 116, 120);       // adin yeri
        }

        static void StopSession()
        {
            IntPtr p = Properties();
            try { ControlTrace(0, Session, p, 1); }
            finally { Marshal.FreeHGlobal(p); }
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void EventCallback(IntPtr record);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTrace(out ulong handle, string name, IntPtr properties);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTrace(ulong handle, string name, IntPtr properties, uint code);
        [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong handle, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "OpenTraceW")] static extern ulong OpenTrace(IntPtr log);
        [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong handle);
        [DllImport("tdh.dll")] static extern int TdhGetEventInformation(IntPtr record, uint count, IntPtr context, IntPtr buffer, ref int size);
    }
}
