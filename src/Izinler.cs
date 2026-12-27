// Gizlilik ve erişim > "Kamera ve mikrofon" (2.14): Windows'un kaydettigi kamera, mikrofon ve konum kullanimi. Yalnizca okur.
// Kaynak: CapabilityAccessManager\ConsentStore (Ayarlar > Gizlilik'teki "son erisim" bilgisi ayni yerden gelir).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class DeviceUse
    {
        public string App = "", Path = "", What = "", Key = "", Publisher = "", Setting = "";
        public DateTime Start, Stop;
        public bool Packaged;
        public bool Active { get { return Start != DateTime.MinValue && Stop == DateTime.MinValue; } }
        public bool Recent { get { return (DateTime.Now - Start).TotalDays <= 7; } }
    }

    public static class DeviceUses
    {
        /// Testler sahte kayit verir
        public static Func<List<DeviceUse>> Fake;
        const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
        static readonly string[][] Kinds = { new[] { "webcam", "Kamera", "privacy-webcam" }, new[] { "microphone", "Mikrofon", "privacy-microphone" }, new[] { "location", "Konum", "privacy-location" } };

        public static List<DeviceUse> Read()
        {
            if (Fake != null) return Fake();
            List<DeviceUse> all = new List<DeviceUse>();
            foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                foreach (string[] kind in Kinds)
                    using (RegistryKey k = Open(root, Store + kind[0]))
                    {
                        if (k == null) continue;
                        foreach (string n in k.GetSubKeyNames())
                        {
                            if (n == "NonPackaged")
                            {
                                using (RegistryKey np = Open(k, n))
                                    if (np != null)
                                        foreach (string p in np.GetSubKeyNames())
                                            using (RegistryKey x = Open(np, p)) Add(all, x, kind, p.Replace('#', '\\'), false);
                            }
                            else using (RegistryKey x = Open(k, n)) Add(all, x, kind, n, true);
                        }
                    }
            // Ayni program iki yerde kayitliysa en yenisi kalir
            return all.GroupBy(u => u.What + "|" + u.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(u => u.Start).First()).ToList();
        }

        static RegistryKey Open(RegistryKey k, string path)
        {
            try { return k.OpenSubKey(path); }
            catch (System.Security.SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        static void Add(List<DeviceUse> all, RegistryKey k, string[] kind, string name, bool packaged)
        {
            if (k == null) return;
            DateTime start = Time(k.GetValue("LastUsedTimeStart")), stop = Time(k.GetValue("LastUsedTimeStop"));
            if (start == DateTime.MinValue) return; // hic kullanmamis
            DeviceUse u = new DeviceUse { What = kind[1], Setting = kind[2], Key = name, Start = start, Stop = stop, Packaged = packaged };
            if (packaged)
            {
                string family = name.Split('_')[0];
                u.App = family.Contains('.') ? family.Substring(family.LastIndexOf('.') + 1) : family;
                u.Publisher = Signature.IsMicrosoftPackage(name) ? "Microsoft" : "Mağaza uygulaması";
            }
            else
            {
                u.Path = name;
                u.App = System.IO.Path.GetFileNameWithoutExtension(name);
            }
            all.Add(u);
        }

        static DateTime Time(object v)
        {
            long t = v is long ? (long)v : 0;
            try { return t <= 0 ? DateTime.MinValue : DateTime.FromFileTime(t); }
            catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
        }

        /// Ayarlar > Gizlilik'teki ana anahtar: "Allow" ya da "Deny"
        public static string Allowed(string kind)
        {
            using (RegistryKey k = Open(Registry.CurrentUser, Store + kind)) return k == null ? "" : Convert.ToString(k.GetValue("Value")) ?? "";
        }

        /// Program adini ve yayinciyi dosyadan bulur (arka planda cagirin)
        public static void Describe(List<DeviceUse> all)
        {
            foreach (DeviceUse u in all)
            {
                if (u.Packaged || u.Path == "") continue;
                if (!File.Exists(u.Path)) { u.Publisher = "Dosya artık yok"; continue; }
                FileFacts f = Signature.Get(u.Path);
                u.Publisher = f.Publisher;
                if (f.Description != "") u.App = f.Description;
            }
        }

        /// Ayni programin surum klasorleri ayri kayit olur (Discord\app-1.0.9 gibi): en yenisi kalir
        public static List<DeviceUse> Merge(List<DeviceUse> all)
        {
            return all.GroupBy(u => u.What + "|" + u.App + "|" + u.Publisher, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(u => u.Start).First()).ToList();
        }

        public static string Span(DeviceUse u)
        {
            if (u.Active) return "sürüyor";
            double m = (u.Stop - u.Start).TotalMinutes;
            return m < 0 ? "–" : m < 1 ? "1 dk'dan az" : m < 60 ? (int)m + " dk" : (int)(m / 60) + " sa " + (int)(m % 60) + " dk";
        }
    }

    public partial class MainForm
    {
        readonly Grid camera = new Grid(2, true, "Program", 260, "Ne", 90, "Son kullanım", 140, "Süre", 100, "Yayıncı", 220);
        List<DeviceUse> cameraList;
        Button cameraRefresh, cameraSettings;
        bool cameraBusy;

        void SetupCamera()
        {
            camera.Sections = new[] { new Section("Şu an kullanıyor", Tone.Warn), new Section("Son 7 günde kullananlar", Tone.Good), new Section("Daha önce kullananlar", Tone.Idle) };
            camera.Empty = "Sayfa açılınca okunur…";
            cameraRefresh = Tool("Yenile", LoadCamera);
            cameraSettings = Tool("Windows izin ayarları", () =>
            {
                DeviceUse u = camera.Selected as DeviceUse;
                OpenProgram("ms-settings:" + (u == null ? "privacy-webcam" : u.Setting), "");
            });
            AddTab(TabCamera, "Kamera ve mikrofon", camera, cameraRefresh, cameraSettings);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabCamera && cameraList == null && !cameraBusy) LoadCamera(); };
        }

        public bool CameraLoaded { get { return cameraList != null && !cameraBusy; } }

        void LoadCamera()
        {
            if (cameraBusy) return;
            cameraBusy = true;
            cameraRefresh.Enabled = false;
            List<DeviceUse> got = null;
            Background(() => { got = DeviceUses.Read(); DeviceUses.Describe(got); got = DeviceUses.Merge(got); }, () =>
            {
                cameraBusy = false;
                cameraRefresh.Enabled = true;
                cameraList = got ?? new List<DeviceUse>();
                camera.Empty = "Kamera, mikrofon ya da konumu kullanan bir program kaydı yok.";
                ShowCamera();
            });
        }

        void ShowCamera()
        {
            if (cameraList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (DeviceUse u in cameraList)
            {
                int rank = u.Active ? 0 : u.Recent ? 1 : 2;
                object when = u.Active ? (object)new Badge("Şu an", Tone.Warn) : Cell(u.Start.Ticks, u.Start.ToString("dd.MM.yyyy HH:mm"));
                rows.Add(Grid.In(rank, Grid.Row("c|" + u.What + "|" + u.Key, u, u.App, u.What, when, u.Active ? "sürüyor" : DeviceUses.Span(u), u.Publisher == "" ? "–" : u.Publisher)));
            }
            camera.Show(rows);
            Describe();
        }

        string CameraText()
        {
            DeviceUse u = camera.Selected as DeviceUse;
            if (u != null)
                return u.App + ": " + u.What.ToLowerInvariant() + " " + (u.Active ? "şu an kullanılıyor (ya da program kapanırken Windows bitişini yazamadı)." : "en son " + u.Start.ToString("dd.MM.yyyy HH:mm") + "'de kullandı, " + DeviceUses.Span(u) + ".") +
                    (u.Path != "" ? "\n" + u.Path : "") + (u.Publisher == "İmzasız" || u.Publisher.EndsWith("(imzasız)") ? "\nİmzasız bir program; tanımıyorsan araştır." : "");
            if (cameraBusy || cameraList == null) return "Okunuyor…";
            Func<string, string> state = k => { string v = DeviceUses.Allowed(k); return v == "Deny" ? "kapalı" : v == "Allow" ? "açık" : "?"; };
            int active = cameraList.Count(x => x.Active);
            return (active > 0 ? active + " program şu an kamera, mikrofon ya da konumu kullanıyor görünüyor. " : "") + "Windows izinleri: kamera " + state("webcam") + ", mikrofon " + state("microphone") + ", konum " + state("location") + "." +
                "\nTanımadığın bir program kamera ya da mikrofonu kullandıysa \"Windows izin ayarları\"ndan iznini kapat. Bu sayfa yalnızca okur.";
        }
    }
}
