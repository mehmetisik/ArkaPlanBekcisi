// "Bilgisayarım" > "Sürücüler" (2.11): aygit suruculeri, surumu ve tarihi (Win32_PnPSignedDriver). Arama, kurma ve geri donme SurucuKur.cs'de (2.42).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class DriverRow
    {
        public string Device = "", Kind = "", Provider = "", Version = "", Inf = "", Maker = "";
        public DateTime Date = DateTime.MinValue;
        public bool Signed = true;
        public string Id = "", Class = "";              // aygit kimligi ve Windows'taki turu (2.42)
        public string[] Hardware = new string[0];       // donanim kimlikleri: katalogda bunlarla aranir
        public bool Bios;                               // yalnizca bilgi satiri
        public int Problem;                             // Aygit Yoneticisi'nin hata kodu; 0: yok (2.43)

        /// Ekranda gosterilen, kopyalanan ve katalogda aranan kimlik (2.43)
        public string ShownId { get { return DriverCatalog.ShownId(Hardware); } }
        public string ProblemText
        {
            get
            {
                return Problem == 28 || Problem == 0 && Version == "" ? "Sürücüsü kurulu değil." : Problem == 22 ? "Aygıt Windows'ta devre dışı bırakılmış." : Problem == 10 ? "Aygıt başlatılamıyor (kod 10)." : Problem == 43 ? "Aygıt hata bildirdiği için durduruldu (kod 43)." : "Aygıt düzgün çalışmıyor (kod " + Problem + ").";
            }
        }

        public bool Microsoft { get { return Provider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase); } }
        public bool Old { get { return Date != DateTime.MinValue && (DateTime.Now - Date).TotalDays > 4 * 365; } }
        public string Key { get { return Id != "" ? "s|" + Id : "s|" + Device + "|" + Inf + "|" + Version; } }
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
            List<DriverRow> all = Query("");
            Problems(all);
            DriverRow bios = BiosInfo.Read();
            if (bios != null) all.Insert(0, bios);
            return all;
        }

        /// Tek aygitin su anki surucusu; takili degilse null
        public static DriverRow One(string id) { return Query(" WHERE DeviceID='" + id.Replace("\\", "\\\\").Replace("'", "\\'") + "'").FirstOrDefault(); }

        /// Aygit Yoneticisi'nde sorunlu gorunenler; surucusu olmayanlar listede yoksa eklenir (2.43)
        static void Problems(List<DriverRow> all)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, DeviceID, PNPClass, Manufacturer, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                using (ManagementObjectCollection c = s.Get())
                    foreach (ManagementBaseObject o in c)
                        using (o)
                        {
                            string id = S(o, "DeviceID"), name = S(o, "Name"), cls = S(o, "PNPClass"), kind;
                            int code;
                            if (id == "" || !int.TryParse(S(o, "ConfigManagerErrorCode"), out code)) continue;
                            DriverRow d = all.Find(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                            if (d == null) all.Add(d = new DriverRow { Id = id, Device = name == "" ? "Bilinmeyen aygıt" : name, Maker = S(o, "Manufacturer"), Class = cls, Kind = Kinds.TryGetValue(cls, out kind) ? kind : cls == "" ? "Bilinmiyor" : cls, Hardware = HardwareOf(id) });
                            d.Problem = code;
                        }
            }
            catch (ManagementException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
        }

        static string[] HardwareOf(string id)
        {
            if (id == "") return new string[0];
            try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id)) return k == null ? new string[0] : k.GetValue("HardwareID") as string[] ?? new string[0]; }
            catch (SecurityException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        static List<DriverRow> Query(string where)
        {
            List<DriverRow> all = new List<DriverRow>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceName, DeviceClass, DriverProviderName, DriverVersion, DriverDate, InfName, IsSigned, Manufacturer, DeviceID FROM Win32_PnPSignedDriver" + where))
                using (ManagementObjectCollection c = s.Get())
                    foreach (ManagementBaseObject o in c)
                        using (o)
                        {
                            string name = S(o, "DeviceName");
                            if (name == "") continue;
                            DriverRow d = new DriverRow { Device = name, Provider = S(o, "DriverProviderName"), Version = S(o, "DriverVersion"), Inf = S(o, "InfName"), Maker = S(o, "Manufacturer"), Signed = S(o, "IsSigned") != "False", Id = S(o, "DeviceID") };
                            d.Hardware = HardwareOf(d.Id);
                            string k = S(o, "DeviceClass"), kind;
                            d.Class = k;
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
        readonly Grid drivers = new Grid(0, false, "Aygıt", 225, "Tür", 95, "Sağlayıcı", 115, "Sürüm", 120, "Tarih", 85, "Yeni sürüm", 105, "Kimlik", 205);
        List<DriverRow> driverList;
        Button driverRefresh, driverCopy;
        CheckBox driverAll;
        bool driverBusy;

        void SetupDrivers()
        {
            drivers.Sections = new[] { new Section("BIOS (yalnızca bilgi; buradan güncellenmez)", Tone.Idle), new Section("Sürücüsü yok ya da çalışmıyor", Tone.Bad), new Section("İmzasız: kim yaptığı doğrulanmamış", Tone.Bad), new Section("Eski görünen (4 yıldan eski)", Tone.Warn), new Section("Diğer üreticilerin sürücüleri", Tone.Good), new Section("Microsoft'un sürücüleri", Tone.Idle) };
            drivers.Loose = true;
            drivers.Empty = "Sayfa açılınca liste okunur…";
            driverRefresh = Tool("Yenile", LoadDrivers);
            driverCopy = Tool("Listeyi kopyala", () => { if (driverList != null) Copy(string.Join("\r\n", ShownDrivers(driverList).Select(d => d.Device + "\t" + d.Kind + "\t" + d.Provider + "\t" + d.Version + "\t" + (d.Date == DateTime.MinValue ? "" : d.Date.ToString("dd.MM.yyyy")) + "\t" + d.ShownId).ToArray())); });
            driverAll = new CheckBox { Text = "Microsoft olanları da göster", AccessibleName = "Microsoft sürücülerini de göster", Checked = true, AutoSize = true, Margin = new Padding(8, 8, 3, 3) };
            driverAll.CheckedChanged += delegate { ShowDrivers(); };
            SetupDriverTools();
            AddTab(TabDrivers, "Sürücüler", drivers, driverFind, driverInstall, driverBack, driverWeb, driverRefresh, driverCopy);
            driverRefresh.Parent.Controls.Add(driverAll);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabDrivers && driverList == null && !driverBusy) LoadDrivers(); };
        }

        public bool DriversLoaded { get { return driverList != null && !driverBusy; } }

        void LoadDrivers()
        {
            if (driverBusy || driverWorking) return;
            driverBusy = true;
            driverRefresh.Enabled = false;
            drivers.Empty = "Liste okunuyor; birkaç saniye sürebilir…";
            drivers.Invalidate();
            List<DriverRow> got = null;
            Background(() => { got = Drivers.Read(); DriverSetup.Tidy(got); }, () =>
            {
                driverBusy = false;
                driverRefresh.Enabled = true;
                driverList = got ?? new List<DriverRow>();
                drivers.Empty = "Sürücü listesi okunamadı.";
                ShowDrivers();
            });
        }

        IEnumerable<DriverRow> ShownDrivers(List<DriverRow> all) { return all.Where(d => d.Bios || d.Problem != 0 || driverAll.Checked || !d.Microsoft || !d.Signed); }

        void ShowDrivers()
        {
            if (driverList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (DriverRow d in ShownDrivers(driverList))
            {
                int rank = d.Bios ? 0 : d.Problem != 0 ? 1 : !d.Signed ? 2 : d.Microsoft ? 5 : d.Old ? 3 : 4;
                object date = Cell(d.Date == DateTime.MinValue ? 0 : d.Date.Ticks, d.Date == DateTime.MinValue ? "–" : d.Date.ToString("dd.MM.yyyy"));
                if (rank == 3) date = new Badge(d.Date.ToString("dd.MM.yyyy"), Tone.Warn);
                rows.Add(Grid.In(rank, Grid.Row(d.Key, d, d.Device, d.Kind, d.Provider == "" ? "–" : d.Provider, d.Version == "" ? "–" : d.Version, date, DriverFoundCell(d), d.ShownId == "" ? "–" : d.ShownId)));
            }
            drivers.Show(rows);
            Describe();
        }

        string DriversText()
        {
            DriverRow d = drivers.Selected as DriverRow;
            driverCopy.Enabled = driverList != null;
            DriverButtons(d);
            if (driverWorking) return driverStep + (driverSealed ? "\nBu adım yarıda kesilmez; bitene kadar programı kapatma." : "");
            string found = d == null ? null : DriverFindText(d);
            if (d != null && d.Bios)
                return d.Device + ": " + d.Version + ", " + DriverDate(d.Date) + ".\n" + (found ?? "\"Yeni sürüm ara\" Microsoft'un kataloğuna bakar; \"İnternette ara\" üreticinin sayfasını buldurur.") +
                    "\nBIOS buradan güncellenmez: yarıda kalırsa bilgisayar bir daha açılmayabilir. Bir sorunun yoksa güncellemen gerekmez.";
            string ids = d == null || d.ShownId == "" ? "" : "\nKimlik: " + d.ShownId + " (sağ tıkla: kopyala ya da katalogda ara)";
            if (d != null && (d.Problem != 0 || d.Version == ""))
                return d.Device + " (" + d.Kind + "): " + d.ProblemText + (d.Version == "" ? "" : " Sürücü: " + d.Version + ".") + "\n" + (found ?? "\"Yeni sürüm ara\" bu aygıtın kimliğiyle Microsoft'un kataloğuna bakar; hiçbir şey kurmaz.") + ids;
            if (d != null)
                return d.Device + " (" + d.Kind + "): " + (d.Provider == "" ? "" : d.Provider + " ") + "sürücüsü " + d.Version + (d.Date == DateTime.MinValue ? "" : ", " + d.Date.ToString("dd.MM.yyyy") + " tarihli") + "." +
                    (!d.Signed ? " İmzasız: kimin yaptığı doğrulanmamış; tanımıyorsan araştır." : d.Old && !d.Microsoft ? " Eski bir sürücü; sorun çıkarıyorsa üreticinin sitesinde yenisi var mı bak." : d.Old ? " Windows'un kendi sürücüsü; eski tarihli olması normal." : "") +
                    "\n" + (found ?? "\"Yeni sürüm ara\" bu aygıtın kimliğiyle Microsoft'un sürücü kataloğuna bakar; hiçbir şey kurmaz.") + ids;
            if (driverBusy || driverList == null) return "Liste okunuyor…";
            int old = driverList.Count(x => x.Old && !x.Bios && !x.Microsoft && x.Signed), bad = driverList.Count(x => !x.Signed);
            return driverList.Count(x => !x.Bios) + " sürücü" + (driverAll.Checked ? "" : ", Microsoft'unkiler gizli") + "." + (old > 0 ? " " + old + " tanesi 4 yıldan eski görünüyor." : "") + (bad > 0 ? " " + bad + " tanesi imzasız." : "") +
                "\nSorun çıkaran bir aygıt varsa (ses, Wi-Fi, ekran) sürücüsünün tarihine bak. Eski olması tek başına sorun değildir; çalışıyorsa dokunma.";
        }
    }
}
