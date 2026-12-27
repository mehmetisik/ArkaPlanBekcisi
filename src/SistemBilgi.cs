// "Bilgisayarım" sekmesi (2.9): cihaz ozellikleri. Yalnizca okur, hicbir seyi degistirmez; sekme ilk acilinca ve "Yenile"ye basinca bir kez toplanir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class Fact
    {
        public int Group, Order;
        public string Name, Value;
        public Tone Tone = Tone.Good; // Warn/Bad: dikkat edilmesi gereken deger
    }

    public static class Machine
    {
        public static readonly string[] Groups = { "Bilgisayar", "Windows", "İşlemci", "Bellek (RAM)", "Ekran kartı ve ekran", "Diskler", "Anakart ve BIOS", "Ağ kartları", "Ses", "Pil", "Güvenlik" };

        /// Yavas olabilir (WMI): arka planda cagirin
        public static List<Fact> Read()
        {
            List<Fact> all = new List<Fact>();
            Action<int, string, string> add = (g, n, v) => { if (!string.IsNullOrEmpty(v)) all.Add(new Fact { Group = g, Order = all.Count, Name = n, Value = v.Trim() }); };
            Safe(() => Computer(add));
            Safe(() => Windows(add));
            Safe(() => Licensing(add, all));
            Safe(() => Processor(add));
            Safe(() => Memory(add));
            Safe(() => Display(add));
            Safe(() => Disks(add, all));
            Safe(() => Board(add));
            Safe(() => Adapters(add));
            Safe(() => Each("SELECT Name FROM Win32_SoundDevice", o => add(8, "Ses aygıtı", S(o, "Name"))));
            Safe(() => Battery(add, all));
            Safe(() => Security(add, all));
            return all;
        }

        /// Bir parca okunamazsa digerleri yine gosterilir
        static void Safe(Action a)
        {
            try { a(); }
            catch (ManagementException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Runtime.InteropServices.COMException) { }
            catch (IOException) { }
            catch (InvalidOperationException) { }
            catch (FormatException) { }
            catch (NetworkInformationException) { }
        }

        static void Each(string query, Action<ManagementBaseObject> a) { Each(@"root\cimv2", query, a); }

        static void Each(string scope, string query, Action<ManagementBaseObject> a)
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, query))
            using (ManagementObjectCollection c = s.Get())
                foreach (ManagementBaseObject o in c) using (o) a(o);
        }

        static string S(ManagementBaseObject o, string name)
        {
            try { object v = o[name]; return v == null ? "" : Convert.ToString(v).Trim(); }
            catch (ManagementException) { return ""; }
        }

        static ulong U(ManagementBaseObject o, string name)
        {
            try { object v = o[name]; return v == null ? 0 : Convert.ToUInt64(v); }
            catch (ManagementException) { return 0; }
            catch (FormatException) { return 0; }
            catch (InvalidCastException) { return 0; }
        }

        static DateTime When(ManagementBaseObject o, string name)
        {
            string s = S(o, name);
            if (s == "") return DateTime.MinValue;
            try { return ManagementDateTimeConverter.ToDateTime(s); }
            catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
            catch (FormatException) { return DateTime.MinValue; }
        }

        public static string Size(double bytes)
        {
            if (bytes >= 1e12) return (bytes / 1e12).ToString("0.##") + " TB";
            if (bytes >= 1e9) return (bytes / 1e9).ToString("0.#") + " GB";
            return (bytes / 1e6).ToString("0") + " MB";
        }

        static string Gib(double bytes) { return (bytes / (1L << 30)).ToString("0.#") + " GB"; }

        static void Computer(Action<int, string, string> add)
        {
            // Mini bilgisayarlar dizustu islemcisiyle "tasinabilir" bildirir: dizustu demek icin pil de olmali
            bool battery = false;
            Safe(() => Each("SELECT Name FROM Win32_Battery", o => battery = true));
            Each("SELECT Manufacturer, Model, PCSystemType, TotalPhysicalMemory FROM Win32_ComputerSystem", o =>
            {
                add(0, "Üretici", S(o, "Manufacturer"));
                add(0, "Model", S(o, "Model"));
                ulong t = U(o, "PCSystemType");
                add(0, "Tür", t == 2 && battery ? "Dizüstü" : t == 2 ? "Masaüstü / mini bilgisayar" : t == 1 ? "Masaüstü" : t == 3 ? "İş istasyonu" : "");
            });
            add(0, "Bilgisayarın adı", Environment.MachineName);
            add(0, "Kullanıcı", Environment.UserName);
        }

        static void Windows(Action<int, string, string> add)
        {
            const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string display = Convert.ToString(Registry.GetValue(key, "DisplayVersion", "")), build = Convert.ToString(Registry.GetValue(key, "CurrentBuild", "")), ubr = Convert.ToString(Registry.GetValue(key, "UBR", ""));
            Each("SELECT Caption, OSArchitecture, InstallDate, LastBootUpTime FROM Win32_OperatingSystem", o =>
            {
                add(1, "Sürüm", S(o, "Caption").Replace("Microsoft ", "") + (display == "" ? "" : " " + display));
                add(1, "Yapı numarası", build + (ubr == "" ? "" : "." + ubr));
                add(1, "Mimari", S(o, "OSArchitecture"));
                DateTime i = When(o, "InstallDate"), b = When(o, "LastBootUpTime");
                if (i != DateTime.MinValue) add(1, "Kurulum tarihi", i.ToString("dd.MM.yyyy"));
                if (b != DateTime.MinValue)
                {
                    TimeSpan up = DateTime.Now - b;
                    add(1, "Son açılış", b.ToString("dd.MM.yyyy HH:mm") + " (" + (up.Days > 0 ? up.Days + " gün " : "") + up.Hours + " saat önce)");
                }
            });
            string fast = Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", ""));
            if (fast != "") add(1, "Hızlı başlatma", fast == "1" ? "Açık (kapatınca tam kapanmaz)" : "Kapalı");
        }

        /// 2.13: etkinlestirme ve anahtar (ekranda gizlenmis; tamami yalnizca format yedeginde)
        static void Licensing(Action<int, string, string> add, List<Fact> all)
        {
            License.Info l = License.Read();
            if (l.Status != "") { add(1, "Etkinleştirme", l.Status + (l.Channel == "" ? "" : ", " + l.Channel)); if (!l.Active) all[all.Count - 1].Tone = Tone.Warn; }
            string key = l.BiosKey != "" ? l.BiosKey : l.Key;
            if (key != "") add(1, "Ürün anahtarı", License.Mask(key) + (l.BiosKey != "" ? " (bilgisayarın içine kayıtlı)" : License.IsGeneric(key) ? " (genel anahtar: lisansın dijital)" : ""));
        }

        static void Processor(Action<int, string, string> add)
        {
            Each("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L2CacheSize, L3CacheSize, VirtualizationFirmwareEnabled FROM Win32_Processor", o =>
            {
                add(2, "Ad", System.Text.RegularExpressions.Regex.Replace(S(o, "Name"), @"\s+", " "));
                add(2, "Çekirdek / iş parçacığı", U(o, "NumberOfCores") + " / " + U(o, "NumberOfLogicalProcessors"));
                ulong mhz = U(o, "MaxClockSpeed");
                if (mhz > 0) add(2, "Temel hız", (mhz / 1000.0).ToString("0.00") + " GHz");
                ulong l2 = U(o, "L2CacheSize"), l3 = U(o, "L3CacheSize");
                if (l2 + l3 > 0) add(2, "Önbellek", (l2 > 0 ? "L2 " + Cache(l2) : "") + (l2 > 0 && l3 > 0 ? ", " : "") + (l3 > 0 ? "L3 " + Cache(l3) : ""));
                string v = S(o, "VirtualizationFirmwareEnabled");
                if (v != "") add(2, "Sanallaştırma (BIOS)", v == "True" ? "Açık" : "Kapalı");
            });
        }

        static string Cache(ulong kb) { return kb >= 1024 ? (kb / 1024.0).ToString("0.#") + " MB" : kb + " KB"; }

        static string MemoryType(ulong t)
        {
            switch (t)
            {
                case 20: return "DDR"; case 21: return "DDR2"; case 24: return "DDR3"; case 26: return "DDR4"; case 27: return "LPDDR"; case 28: return "LPDDR2";
                case 29: return "LPDDR3"; case 30: return "LPDDR4"; case 34: return "DDR5"; case 35: return "LPDDR5";
            }
            return "";
        }

        static void Memory(Action<int, string, string> add)
        {
            ulong total = 0, free = 0;
            Each("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem", o => { total = U(o, "TotalVisibleMemorySize") * 1024; free = U(o, "FreePhysicalMemory") * 1024; });
            ulong installed = 0;
            int sticks = 0;
            List<string> rows = new List<string>();
            Each("SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, DeviceLocator, SMBIOSMemoryType FROM Win32_PhysicalMemory", o =>
            {
                ulong c = U(o, "Capacity");
                installed += c; sticks++;
                ulong speed = U(o, "ConfiguredClockSpeed");
                if (speed == 0) speed = U(o, "Speed");
                string kind = MemoryType(U(o, "SMBIOSMemoryType")), maker = S(o, "Manufacturer"), part = S(o, "PartNumber");
                if (maker == "Unknown" || maker.StartsWith("0000")) maker = "";
                rows.Add((S(o, "DeviceLocator") == "" ? "Modül " + sticks : S(o, "DeviceLocator")) + "\t" + Gib(c) + (kind == "" ? "" : " " + kind) + (speed > 0 ? " " + speed + " MT/s" : "") + (maker == "" ? "" : ", " + maker) + (part == "" ? "" : " " + part));
            });
            ulong slots = 0, max = 0;
            Each("SELECT MemoryDevices, MaxCapacityEx FROM Win32_PhysicalMemoryArray", o => { slots += U(o, "MemoryDevices"); max += U(o, "MaxCapacityEx"); });
            add(3, "Takılı", installed > 0 ? Gib(installed) : total > 0 ? Gib(total) : "");
            if (total > 0) add(3, "Kullanılabilir", Gib(total) + " (şu an boş " + Gib(free) + ")");
            if (slots > 0) add(3, "Yuva", sticks + " dolu / " + slots + " toplam" + (max > 0 ? ", en çok " + Gib(max * 1024) : ""));
            foreach (string r in rows) { string[] p = r.Split('\t'); add(3, p[0], p[1]); }
        }

        static void Display(Action<int, string, string> add)
        {
            Each("SELECT Name, DriverVersion, DriverDate, AdapterRAM, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController", o =>
            {
                add(4, "Ekran kartı", S(o, "Name"));
                DateTime d = When(o, "DriverDate");
                add(4, "Sürücü", S(o, "DriverVersion") + (d == DateTime.MinValue ? "" : " (" + d.ToString("dd.MM.yyyy") + ")"));
                ulong ram = U(o, "AdapterRAM");
                if (ram >= 256L << 20) add(4, "Ekran belleği", Gib(ram) + (ram >= 4000L << 20 ? " ya da daha fazla" : ""));
            });
            int n = 0;
            foreach (Screen s in Screen.AllScreens)
            {
                n++;
                add(4, Screen.AllScreens.Length == 1 ? "Ekran" : "Ekran " + n, s.Bounds.Width + " × " + s.Bounds.Height + (s.Primary ? " (ana ekran)" : ""));
            }
            Each("SELECT CurrentRefreshRate FROM Win32_VideoController", o => { ulong r = U(o, "CurrentRefreshRate"); if (r > 1) add(4, "Yenileme hızı", r + " Hz"); });
            Safe(() => Each(@"root\wmi", "SELECT UserFriendlyName, ManufacturerName FROM WmiMonitorID", o =>
            {
                string name = Text(o, "UserFriendlyName"), maker = Text(o, "ManufacturerName");
                if (name != "" || maker != "") add(4, "Monitör", (maker + " " + name).Trim());
            }));
        }

        /// WmiMonitorID adlari sayi dizisidir
        static string Text(ManagementBaseObject o, string name)
        {
            try
            {
                ushort[] a = o[name] as ushort[];
                if (a == null) return "";
                StringBuilder b = new StringBuilder();
                foreach (ushort c in a) if (c != 0) b.Append((char)c);
                return b.ToString().Trim();
            }
            catch (ManagementException) { return ""; }
        }

        static void Disks(Action<int, string, string> add, List<Fact> all)
        {
            bool any = false;
            Safe(() => Each(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, MediaType, BusType, Size, HealthStatus FROM MSFT_PhysicalDisk", o =>
            {
                any = true;
                ulong media = U(o, "MediaType"), bus = U(o, "BusType"), health = U(o, "HealthStatus");
                string kind = media == 4 ? "SSD" : media == 3 ? "HDD (döner disk)" : "";
                string via = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : bus == 12 ? "SD kart" : bus == 8 ? "RAID" : "";
                add(5, S(o, "FriendlyName"), Size(U(o, "Size")) + (kind == "" ? "" : ", " + kind) + (via == "" ? "" : ", " + via) + ", sağlık: " + (health == 0 ? "iyi" : health == 1 ? "uyarı var" : "sorunlu"));
                if (health != 0) all[all.Count - 1].Tone = health == 1 ? Tone.Warn : Tone.Bad;
            }));
            if (!any) Each("SELECT Model, Size, InterfaceType FROM Win32_DiskDrive", o => add(5, S(o, "Model"), Size(U(o, "Size")) + ", " + S(o, "InterfaceType")));
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    double left = (double)d.AvailableFreeSpace / Math.Max(1, d.TotalSize);
                    add(5, "Bölüm " + d.Name.TrimEnd('\\') + (d.VolumeLabel == "" ? "" : " (" + d.VolumeLabel + ")"), Size(d.TotalSize) + ", boş " + Size(d.AvailableFreeSpace) + " (%" + (left * 100).ToString("0") + "), " + d.DriveFormat);
                    if (left < 0.10) all[all.Count - 1].Tone = left < 0.05 ? Tone.Bad : Tone.Warn;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        static void Board(Action<int, string, string> add)
        {
            Each("SELECT Manufacturer, Product FROM Win32_BaseBoard", o => add(6, "Anakart", (S(o, "Manufacturer") + " " + S(o, "Product")).Trim()));
            Each("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate, SerialNumber FROM Win32_BIOS", o =>
            {
                DateTime d = When(o, "ReleaseDate");
                add(6, "BIOS", (S(o, "Manufacturer") + " " + S(o, "SMBIOSBIOSVersion")).Trim() + (d == DateTime.MinValue ? "" : " (" + d.ToString("dd.MM.yyyy") + ")"));
                string serial = S(o, "SerialNumber");
                if (serial != "" && !serial.Contains("O.E.M") && !serial.StartsWith("Default") && serial != "To be filled by O.E.M.") add(6, "Seri numarası", serial);
            });
            object uefi = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control", "PEFirmwareType", null);
            if (uefi != null) add(6, "Açılış biçimi", Convert.ToInt32(uefi) == 2 ? "UEFI" : "Eski BIOS (Legacy)");
        }

        static void Adapters(Action<int, string, string> add)
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.NetworkInterfaceType != NetworkInterfaceType.Ethernet && n.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 && n.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet) continue;
                string d = n.Description;
                if (d.Contains("Virtual") || d.Contains("Hyper-V") || d.Contains("VPN") || d.Contains("TAP-") || d.Contains("Loopback") || d.Contains("Bluetooth")) continue;
                bool up = n.OperationalStatus == OperationalStatus.Up;
                string mac = string.Join("-", n.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")).ToArray());
                add(7, d, (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Kablosuz" : "Kablolu") + ", " + (up ? "bağlı" + (n.Speed > 0 ? " " + (n.Speed >= 1000000000 ? (n.Speed / 1e9).ToString("0.#") + " Gbit/sn" : (n.Speed / 1e6).ToString("0") + " Mbit/sn") : "") : "bağlı değil") + (mac == "" ? "" : ", MAC " + mac));
            }
        }

        static void Battery(Action<int, string, string> add, List<Fact> all)
        {
            bool has = false;
            Each("SELECT EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery", o =>
            {
                has = true;
                ulong st = U(o, "BatteryStatus");
                add(9, "Şarj", "%" + U(o, "EstimatedChargeRemaining") + (st == 2 ? ", prize takılı" : st == 1 ? ", pilden çalışıyor" : ""));
            });
            if (!has) return;
            ulong design = 0, full = 0;
            Safe(() => Each(@"root\wmi", "SELECT DesignedCapacity FROM BatteryStaticData", o => design += U(o, "DesignedCapacity")));
            Safe(() => Each(@"root\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", o => full += U(o, "FullChargedCapacity")));
            if (design > 0 && full > 0)
            {
                double health = Math.Min(100, full * 100.0 / design);
                add(9, "Pil sağlığı", "%" + health.ToString("0") + " (ilk günkü kapasitenin; " + (full / 1000.0).ToString("0.#") + " / " + (design / 1000.0).ToString("0.#") + " Wh)");
                if (health < 60) all[all.Count - 1].Tone = Tone.Warn;
            }
        }

        static void Security(Action<int, string, string> add, List<Fact> all)
        {
            object sb = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", null);
            if (sb != null) add(10, "Güvenli önyükleme", Convert.ToInt32(sb) == 1 ? "Açık" : "Kapalı");
            Safe(() => Each(@"root\cimv2\Security\MicrosoftTpm", "SELECT SpecVersion, IsEnabled_InitialValue FROM Win32_Tpm", o =>
            {
                string v = S(o, "SpecVersion").Split(',')[0].Trim();
                add(10, "TPM", (v == "" ? "Var" : "Sürüm " + v) + (S(o, "IsEnabled_InitialValue") == "False" ? " (kapalı)" : ""));
            }));
        }

        /// Kopyalamak ve kaydetmek icin duz yazi
        public static string Text(List<Fact> facts)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("Bilgisayar bilgisi – " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
            int last = -1;
            foreach (Fact f in facts.OrderBy(x => x.Group).ThenBy(x => x.Order))
            {
                if (f.Group != last) { b.AppendLine(); b.AppendLine(Groups[f.Group]); last = f.Group; }
                b.AppendLine("  " + f.Name + ": " + f.Value);
            }
            return b.ToString();
        }
    }

    public partial class MainForm
    {
        readonly Grid machine = new Grid(0, false, "Bilgi", 250, "Değer", 620);
        List<Fact> facts;
        Button machineRefresh, machineCopy, machineSave;
        bool machineBusy;

        void SetupMachine()
        {
            machine.Sections = Machine.Groups.Select(g => new Section(g, Tone.Idle)).ToArray();
            machine.Empty = "Sekme açılınca bilgiler toplanır…";
            machineRefresh = Tool("Yenile", LoadMachine);
            machineCopy = Tool("Hepsini kopyala", () => { if (facts != null) Copy(Machine.Text(facts)); });
            machineSave = Tool("Dosyaya kaydet…", SaveMachine);
            machineReport = Tool("Sağlık raporu", MakeReport);
            AddTab(TabMachine, "Cihaz özellikleri", machine, machineRefresh, machineCopy, machineSave, machineReport);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabMachine && facts == null && !machineBusy) LoadMachine(); };
        }

        public bool MachineLoaded { get { return facts != null && !machineBusy; } }

        void LoadMachine()
        {
            if (machineBusy) return;
            machineBusy = true;
            machineRefresh.Enabled = false;
            machine.Empty = "Bilgiler toplanıyor…";
            machine.Invalidate();
            List<Fact> got = null;
            Background(() => { got = Machine.Read(); }, () =>
            {
                machineBusy = false;
                machineRefresh.Enabled = true;
                facts = got ?? new List<Fact>();
                machine.Empty = "Bilgi okunamadı.";
                ShowMachine();
            });
        }

        void ShowMachine()
        {
            if (facts == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Fact f in facts)
            {
                ListViewItem r = Grid.Row("m" + f.Order, f, Cell(f.Order, f.Name), f.Tone == Tone.Good ? (object)f.Value : new Badge(f.Value, f.Tone));
                rows.Add(Grid.In(f.Group, r));
            }
            machine.Show(rows);
            Describe();
        }

        string MachineText()
        {
            Fact f = machine.Selected as Fact;
            if (f != null) return f.Name + ": " + f.Value + (f.Tone == Tone.Good ? "" : f.Group == 5 ? "\nDiskte yer azalmış ya da disk sağlık uyarısı veriyor. Yedeğini al; yer açmak için Araçlar > Hız ve disk > Geçici dosyalar." : "\nDikkat edilmesi gereken bir değer.") + "\nSağ tıklayınca satırı kopyalayabilirsin.";
            if (machineBusy) return "Bilgiler toplanıyor, zayıf bilgisayarda birkaç saniye sürebilir.";
            return "Bilgisayarının özellikleri. Hiçbir şey değiştirilmez, internete bir şey gönderilmez.\nBirine bilgisayarını anlatmak için \"Hepsini kopyala\"ya, durumunu özetlemek için \"Sağlık raporu\"na bas (adın ve seri numaran rapora girmez).";
        }

        void SaveMachine()
        {
            if (facts == null) return;
            using (SaveFileDialog d = new SaveFileDialog { FileName = "bilgisayar-bilgisi.txt", Filter = "Metin dosyası|*.txt", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Try(() => File.WriteAllText(d.FileName, Machine.Text(facts), Encoding.UTF8));
            }
        }
    }
}
