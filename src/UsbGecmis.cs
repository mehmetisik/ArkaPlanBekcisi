// Gizlilik ve erişim > "USB geçmişi" (2.14): bu bilgisayara takilmis USB bellek, disk ve telefonlar. Windows'un aygit kayitlarindan okunur; yalnizca okur.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class UsbDevice
    {
        public string Name = "", Kind = "", Id = "", Serial = "";
        public DateTime First, Last, Removed;
        public bool Present;
    }

    public static class UsbHistory
    {
        /// Testler sahte liste verir
        public static Func<List<UsbDevice>> Fake;

        public static List<UsbDevice> Read()
        {
            if (Fake != null) return Fake();
            List<UsbDevice> all = new List<UsbDevice>();
            Walk(all, IntPtr.Zero, "USBSTOR", "USB bellek / disk", id => true);
            Guid wpd = new Guid("eec5ad98-8080-425f-922a-dabf3de3f69a"); // tasinabilir aygitlar: telefon, fotograf makinesi
            IntPtr g = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.StructureToPtr(wpd, g, false);
                Walk(all, g, null, "Telefon / kamera", id => id.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase));
            }
            finally { Marshal.FreeHGlobal(g); }
            return all;
        }

        static void Walk(List<UsbDevice> all, IntPtr classGuid, string enumerator, string kind, Func<string, bool> take)
        {
            // DIGCF_PRESENT verilmez: su an takili olmayanlar da gelir
            IntPtr set = SetupDiGetClassDevs(classGuid, enumerator, IntPtr.Zero, classGuid == IntPtr.Zero ? 0x4 : 0);
            if (set == new IntPtr(-1)) return;
            try
            {
                SP_DEVINFO_DATA d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref d); i++)
                {
                    StringBuilder idText = new StringBuilder(512);
                    int need;
                    if (!SetupDiGetDeviceInstanceId(set, ref d, idText, idText.Capacity, out need)) continue;
                    string id = idText.ToString();
                    if (!take(id)) continue;
                    UsbDevice u = new UsbDevice { Kind = kind, Id = id };
                    u.Name = Text(set, ref d, Prop("a45c254e-df1c-4efd-8020-67d146a850e0", 14)) ?? Text(set, ref d, Prop("a45c254e-df1c-4efd-8020-67d146a850e0", 2)) ?? id;
                    u.First = Date(set, ref d, Prop("83da6326-97a6-4088-9453-a1923f573b29", 101));
                    u.Last = Date(set, ref d, Prop("83da6326-97a6-4088-9453-a1923f573b29", 102));
                    u.Removed = Date(set, ref d, Prop("83da6326-97a6-4088-9453-a1923f573b29", 103));
                    if (u.First == DateTime.MinValue) u.First = Date(set, ref d, Prop("83da6326-97a6-4088-9453-a1923f573b29", 100));
                    byte[] present = Raw(set, ref d, Prop("540b947e-8b40-45bc-a8a2-6a0b894cbda2", 5));
                    u.Present = present != null && present.Length > 0 && present[0] != 0;
                    string last = id.Substring(id.LastIndexOf('\\') + 1);
                    u.Serial = last.Contains('&') && last.IndexOf('&') > 4 ? last.Substring(0, last.LastIndexOf('&')) : last;
                    if (u.Serial.Contains("&")) u.Serial = "–"; // Windows'un verdigi gecici numara, cihazin seri numarasi degil
                    if (u.Last == DateTime.MinValue) u.Last = u.First;
                    all.Add(u);
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        static DEVPROPKEY Prop(string guid, uint pid) { return new DEVPROPKEY { fmtid = new Guid(guid), pid = pid }; }

        static byte[] Raw(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY key)
        {
            uint type; int need;
            SetupDiGetDeviceProperty(set, ref d, ref key, out type, null, 0, out need, 0);
            if (need <= 0 || need > 65536) return null;
            byte[] b = new byte[need];
            return SetupDiGetDeviceProperty(set, ref d, ref key, out type, b, b.Length, out need, 0) ? b : null;
        }

        static string Text(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY key)
        {
            byte[] b = Raw(set, ref d, key);
            string s = b == null ? "" : Encoding.Unicode.GetString(b).TrimEnd('\0').Trim();
            return s == "" ? null : s;
        }

        static DateTime Date(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY key)
        {
            byte[] b = Raw(set, ref d, key);
            if (b == null || b.Length < 8) return DateTime.MinValue;
            long t = BitConverter.ToInt64(b, 0);
            try { return t <= 0 ? DateTime.MinValue : DateTime.FromFileTime(t); }
            catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
        }

        [StructLayout(LayoutKind.Sequential)] struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string enumerator, IntPtr parent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref SP_DEVINFO_DATA data, StringBuilder id, int size, out int need);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceProperty(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key, out uint type, byte[] buffer, int size, out int need, uint flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    }

    public partial class MainForm
    {
        readonly Grid usb = new Grid(3, true, "Cihaz", 300, "Tür", 130, "İlk takılma", 130, "Son takılma", 130, "Seri no", 180);
        List<UsbDevice> usbList;
        Button usbRefresh, usbCopy;
        bool usbBusy;

        void SetupUsb()
        {
            usb.Sections = new[] { new Section("Şu an takılı", Tone.Good), new Section("Son 30 günde takılanlar", Tone.Warn), new Section("Daha önce takılanlar", Tone.Idle) };
            usb.Empty = "Sayfa açılınca okunur…";
            usbRefresh = Tool("Yenile", LoadUsb);
            usbCopy = Tool("Listeyi kopyala", () =>
            {
                if (usbList != null) Copy(string.Join("\r\n", usbList.OrderByDescending(u => u.Last).Select(u => u.Name + "\t" + u.Kind + "\t" + Day(u.First) + "\t" + Day(u.Last) + "\t" + u.Serial).ToArray()));
            });
            AddTab(TabUsb, "USB geçmişi", usb, usbRefresh, usbCopy);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabUsb && usbList == null && !usbBusy) LoadUsb(); };
        }

        static string Day(DateTime d) { return d == DateTime.MinValue ? "–" : d.ToString("dd.MM.yyyy HH:mm"); }

        public bool UsbLoaded { get { return usbList != null && !usbBusy; } }

        void LoadUsb()
        {
            if (usbBusy) return;
            usbBusy = true;
            usbRefresh.Enabled = false;
            List<UsbDevice> got = null;
            Background(() => { got = UsbHistory.Read(); }, () =>
            {
                usbBusy = false;
                usbRefresh.Enabled = true;
                usbList = got ?? new List<UsbDevice>();
                usb.Empty = "Bu bilgisayara takılmış USB bellek, disk ya da telefon kaydı yok.";
                ShowUsb();
            });
        }

        void ShowUsb()
        {
            if (usbList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (UsbDevice u in usbList)
            {
                int rank = u.Present ? 0 : (DateTime.Now - u.Last).TotalDays <= 30 ? 1 : 2;
                rows.Add(Grid.In(rank, Grid.Row("u|" + u.Id, u, u.Name, u.Kind, Cell(u.First.Ticks, Day(u.First)), Cell(u.Last.Ticks, Day(u.Last)), u.Serial)));
            }
            usb.Show(rows);
            Describe();
        }

        string UsbText()
        {
            UsbDevice u = usb.Selected as UsbDevice;
            if (u != null)
                return u.Name + " (" + u.Kind.ToLowerInvariant() + "): ilk kez " + Day(u.First) + ", en son " + Day(u.Last) + " takıldı" + (u.Present ? "; şu an takılı." : u.Removed != DateTime.MinValue ? ", " + Day(u.Removed) + " çıkarıldı." : ".") +
                    "\nSeri no: " + u.Serial + ". Tanımadığın bir cihaz varsa bilgisayarına senden habersiz biri bir şey takmış olabilir.";
            if (usbBusy || usbList == null) return "Okunuyor…";
            int month = usbList.Count(x => (DateTime.Now - x.Last).TotalDays <= 30);
            return usbList.Count + " cihaz kaydı" + (month > 0 ? ", " + month + " tanesi son 30 günde takılmış" : "") + "." +
                "\nWindows bu kayıtları kendisi tutar; bu sayfa yalnızca okur. Tarihler Windows'un aygıt kaydından gelir; çok eski cihazlarda boş olabilir.";
        }
    }
}
