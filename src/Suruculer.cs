// "Bilgisayarım" > "Sürücüler" (2.11): aygit suruculeri, surumu ve tarihi (Win32_PnPSignedDriver). Yalnizca okur; guncelleme yapmaz.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class DriverRow
    {
        public string Device = "", Kind = "", Provider = "", Version = "", Inf = "", Maker = "";
        public DateTime Date = DateTime.MinValue;
        public bool Signed = true;

        public bool Microsoft { get { return Provider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase); } }
        public bool Old { get { return Date != DateTime.MinValue && (DateTime.Now - Date).TotalDays > 4 * 365; } }
        public string Key { get { return "s|" + Device + "|" + Inf + "|" + Version; } }
    }

    public static class Drivers
    {
        /// Testler sahte liste verir
        public static Func<List<DriverRow>> Fake;

        static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "DISPLAY", "Ekran kartı" }, { "MEDIA", "Ses" }, { "NET", "Ağ" }, { "BLUETOOTH", "Bluetooth" }, { "USB", "USB" }, { "HIDCLASS", "Klavye/fare" }, { "KEYBOARD", "Klavye" }, { "MOUSE", "Fare" },
            { "SYSTEM", "Sistem" }, { "DISKDRIVE", "Disk" }, { "SCSIADAPTER", "Disk denetleyici" }, { "HDC", "Disk denetleyici" }, { "MONITOR", "Monitör" }, { "PRINTER", "Yazıcı" }, { "CAMERA", "Kamera" }, { "IMAGE", "Kamera/tarayıcı" },
            { "AUDIOENDPOINT", "Ses çıkışı" }, { "SOFTWARECOMPONENT", "Yazılım parçası" }, { "EXTENSION", "Ek sürücü" }, { "FIRMWARE", "Donanım yazılımı" }, { "BIOMETRIC", "Parmak izi/yüz" }, { "SENSOR", "Algılayıcı" }, { "SECURITYDEVICES", "Güvenlik (TPM)" },
            { "PROCESSOR", "İşlemci" }, { "VOLUME", "Disk bölümü" }, { "SMARTCARDREADER", "Kart okuyucu" }, { "SDHOST", "SD kart" }, { "PORTS", "Bağlantı noktası" },
        };

        public static List<DriverRow> Read()
        {
            if (Fake != null) return Fake();
            List<DriverRow> all = new List<DriverRow>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceName, DeviceClass, DriverProviderName, DriverVersion, DriverDate, InfName, IsSigned, Manufacturer FROM Win32_PnPSignedDriver"))
                using (ManagementObjectCollection c = s.Get())
                    foreach (ManagementBaseObject o in c)
                        using (o)
                        {
                            string name = S(o, "DeviceName");
                            if (name == "") continue;
                            DriverRow d = new DriverRow { Device = name, Provider = S(o, "DriverProviderName"), Version = S(o, "DriverVersion"), Inf = S(o, "InfName"), Maker = S(o, "Manufacturer"), Signed = S(o, "IsSigned") != "False" };
                            string k = S(o, "DeviceClass"), kind;
                            d.Kind = Kinds.TryGetValue(k, out kind) ? kind : k == "" ? "Diğer" : k.Substring(0, 1) + k.Substring(1).ToLowerInvariant();
                            string date = S(o, "DriverDate");
                            if (date != "") try { d.Date = ManagementDateTimeConverter.ToDateTime(date); }
                                catch (ArgumentOutOfRangeException) { }
                                catch (FormatException) { }
                            all.Add(d);
                        }
            }
            catch (ManagementException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            return all;
        }

        static string S(ManagementBaseObject o, string name)
        {
            try { object v = o[name]; return v == null ? "" : Convert.ToString(v).Trim(); }
            catch (ManagementException) { return ""; }
        }
    }

    public partial class MainForm
    {
        readonly Grid drivers = new Grid(0, false, "Aygıt", 290, "Tür", 120, "Sağlayıcı", 160, "Sürüm", 140, "Tarih", 95);
        List<DriverRow> driverList;
        Button driverRefresh, driverCopy;
        CheckBox driverAll;
        bool driverBusy;

        void SetupDrivers()
        {
            drivers.Sections = new[] { new Section("İmzasız: kim yaptığı doğrulanmamış", Tone.Bad), new Section("Eski görünen (4 yıldan eski)", Tone.Warn), new Section("Diğer üreticilerin sürücüleri", Tone.Good), new Section("Microsoft'un sürücüleri", Tone.Idle) };
            drivers.Loose = true;
            drivers.Empty = "Sayfa açılınca liste okunur…";
            driverRefresh = Tool("Yenile", LoadDrivers);
            driverCopy = Tool("Listeyi kopyala", () => { if (driverList != null) Copy(string.Join("\r\n", ShownDrivers(driverList).Select(d => d.Device + "\t" + d.Kind + "\t" + d.Provider + "\t" + d.Version + "\t" + (d.Date == DateTime.MinValue ? "" : d.Date.ToString("dd.MM.yyyy"))).ToArray())); });
            driverAll = new CheckBox { Text = "Microsoft olanları da göster", AccessibleName = "Microsoft sürücülerini de göster", AutoSize = true, Margin = new Padding(8, 8, 3, 3) };
            driverAll.CheckedChanged += delegate { ShowDrivers(); };
            AddTab(TabDrivers, "Sürücüler", drivers, driverRefresh, driverCopy);
            driverRefresh.Parent.Controls.Add(driverAll);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabDrivers && driverList == null && !driverBusy) LoadDrivers(); };
        }

        public bool DriversLoaded { get { return driverList != null && !driverBusy; } }

        void LoadDrivers()
        {
            if (driverBusy) return;
            driverBusy = true;
            driverRefresh.Enabled = false;
            drivers.Empty = "Liste okunuyor; birkaç saniye sürebilir…";
            drivers.Invalidate();
            List<DriverRow> got = null;
            Background(() => { got = Drivers.Read(); }, () =>
            {
                driverBusy = false;
                driverRefresh.Enabled = true;
                driverList = got ?? new List<DriverRow>();
                drivers.Empty = "Sürücü listesi okunamadı.";
                ShowDrivers();
            });
        }

        IEnumerable<DriverRow> ShownDrivers(List<DriverRow> all) { return all.Where(d => driverAll.Checked || !d.Microsoft || !d.Signed); }

        void ShowDrivers()
        {
            if (driverList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (DriverRow d in ShownDrivers(driverList))
            {
                int rank = !d.Signed ? 0 : d.Microsoft ? 3 : d.Old ? 1 : 2;
                object date = Cell(d.Date == DateTime.MinValue ? 0 : d.Date.Ticks, d.Date == DateTime.MinValue ? "–" : d.Date.ToString("dd.MM.yyyy"));
                if (rank == 1) date = new Badge(d.Date.ToString("dd.MM.yyyy"), Tone.Warn);
                rows.Add(Grid.In(rank, Grid.Row(d.Key, d, d.Device, d.Kind, d.Provider == "" ? "–" : d.Provider, d.Version, date)));
            }
            drivers.Show(rows);
            Describe();
        }

        string DriversText()
        {
            DriverRow d = drivers.Selected as DriverRow;
            driverCopy.Enabled = driverList != null;
            if (d != null)
                return d.Device + " (" + d.Kind + "): " + (d.Provider == "" ? "" : d.Provider + " ") + "sürücüsü " + d.Version + (d.Date == DateTime.MinValue ? "" : ", " + d.Date.ToString("dd.MM.yyyy") + " tarihli") + "." +
                    (!d.Signed ? " İmzasız: kimin yaptığı doğrulanmamış; tanımıyorsan araştır." : d.Old && !d.Microsoft ? " Eski bir sürücü; sorun çıkarıyorsa üreticinin sitesinde yenisi var mı bak." : d.Old ? " Windows'un kendi sürücüsü; eski tarihli olması normal." : "") +
                    "\nGüncellemek için: üreticinin sitesi ya da Ayarlar > Windows Update > Gelişmiş seçenekler > İsteğe bağlı güncellemeler.";
            if (driverBusy || driverList == null) return "Liste okunuyor…";
            int old = driverList.Count(x => x.Old && !x.Microsoft && x.Signed), bad = driverList.Count(x => !x.Signed);
            return driverList.Count + " sürücü" + (driverAll.Checked ? "" : ", Microsoft'unkiler gizli") + "." + (old > 0 ? " " + old + " tanesi 4 yıldan eski görünüyor." : "") + (bad > 0 ? " " + bad + " tanesi imzasız." : "") +
                "\nSorun çıkaran bir aygıt varsa (ses, Wi-Fi, ekran) sürücüsünün tarihine bak. Eski olması tek başına sorun değildir; çalışıyorsa dokunma.";
        }
    }
}
