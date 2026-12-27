// "Bilgisayarım" > "Cihaz özellikleri" > "Sağlık raporu" (2.13): bütün sayfaların özeti tek sayfada.
// Kişisel bilgi yazılmaz: kullanıcı adı, bilgisayar adı, seri numarası, MAC adresi ve ürün anahtarı rapora girmez. Yalnızca düğmeyle bir kez toplanır.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class HealthData
    {
        public List<Fact> Machine = new List<Fact>();
        public List<Crash> Blue = new List<Crash>();
        public List<AppCrash> Apps = new List<AppCrash>();
        public List<DiskFact> Disks = new List<DiskFact>();
        public List<BootRow> Boots = new List<BootRow>();
        public List<Installed> Installed = new List<Installed>();
        public List<string> Heavy = new List<string>(), Suspicious = new List<string>();
        public int Startup = -1;
        public double MemoryUsed = -1;
        public DateTime Now = DateTime.Now;
        /// Testler sahte disk bilgisi verir: (ad, toplam, bos)
        public List<Tuple<string, long, long>> Drives;
    }

    public static class Health
    {
        static readonly string[] Private = { "Bilgisayarın adı", "Kullanıcı", "Seri numarası", "Ürün anahtarı" };

        public static string Text(HealthData d)
        {
            StringBuilder b = new StringBuilder();
            int warn = 0;
            Action<bool, string> line = (ok, s) => { b.AppendLine((ok ? "  ✓ " : "  ⚠ ") + s); if (!ok) warn++; };
            b.AppendLine("BİLGİSAYAR SAĞLIK RAPORU – " + d.Now.ToString("dd.MM.yyyy HH:mm"));
            b.AppendLine("Arka Plan Bekçisi " + AboutForm.Surum + " ile hazırlandı. Kişisel bilgi (ad, seri numarası, ürün anahtarı, MAC adresi) içermez.");
            b.AppendLine();
            Fact model = d.Machine.Find(x => x.Name == "Model"), cpu = d.Machine.Find(x => x.Group == 2 && x.Name == "Ad"), ram = d.Machine.Find(x => x.Name == "Takılı"), os = d.Machine.Find(x => x.Name == "Sürüm" && x.Group == 1);
            string head = string.Join(" · ", new[] { model, cpu, ram, os }.Where(x => x != null).Select(x => x.Value).ToArray());
            if (head != "") { b.AppendLine(head); b.AppendLine(); }

            b.AppendLine("ÖZET");
            int start = b.Length;
            // Disk alani
            List<Tuple<string, long, long>> drives = d.Drives ?? Drives();
            foreach (Tuple<string, long, long> x in drives)
            {
                double left = (double)x.Item3 / Math.Max(1, x.Item2);
                line(left >= 0.10, "Disk " + x.Item1 + ": " + Machine.Size(x.Item3) + " boş (%" + (left * 100).ToString("0") + ")" + (left < 0.10 ? " – yer azalmış; Diskler > Disk alanı'na bak" : ""));
            }
            // Disk sagligi
            List<DiskFact> badDisk = d.Disks.Where(x => x.Tone != Tone.Good).ToList();
            if (d.Disks.Count > 0) line(badDisk.Count == 0, badDisk.Count == 0 ? "Disk sağlığı iyi" : "Disk sağlığı: " + string.Join("; ", badDisk.Select(x => x.Name + " " + x.Value).ToArray()) + " – önemli dosyalarını yedekle");
            // Mavi ekran
            List<Crash> blue = d.Blue.Where(x => !x.Shutdown && (d.Now - x.Time).TotalDays <= 30).ToList(), off = d.Blue.Where(x => x.Shutdown && (d.Now - x.Time).TotalDays <= 30).ToList();
            line(blue.Count == 0, blue.Count == 0 ? "Son 30 günde mavi ekran yok" : "Son 30 günde " + blue.Count + " mavi ekran: " + string.Join(", ", blue.Take(3).Select(x => x.Time.ToString("dd.MM") + " " + x.Title + (x.Driver == "" ? "" : " (" + x.Driver + ")")).ToArray()));
            if (off.Count > 0) line(false, "Son 30 günde " + off.Count + " beklenmedik kapanma (elektrik kesintisi ya da donma)");
            // Uygulama cokmeleri
            List<AppCrash> apps = d.Apps.Where(x => (d.Now - x.Last).TotalDays <= 7).OrderByDescending(x => x.Count).ToList();
            line(apps.Count == 0, apps.Count == 0 ? "Bu hafta çöken program yok" : "Bu hafta çöken ya da donan programlar: " + string.Join(", ", apps.Take(4).Select(x => x.App + " (" + x.Count + ")").ToArray()));
            // Acilis
            List<BootRow> measured = d.Boots.Where(x => !x.Slow && x.Measured && x.Ms > 0).ToList();
            if (measured.Count > 0)
            {
                double avg = measured.Average(x => x.Ms);
                line(avg < 30000, "Açılış süresi ortalaması " + Boots.Seconds(avg) + (avg >= 30000 ? " – yavaş; açılışta başlayanları azalt" : ""));
            }
            if (d.Startup >= 0) line(d.Startup <= 8, "Açılışta başlayan program (Microsoft dışı): " + d.Startup + (d.Startup > 8 ? " – çok; gerekmeyenleri kapat ya da geciktir" : ""));
            // Guvenlik
            line(d.Suspicious.Count == 0, d.Suspicious.Count == 0 ? "Şüpheli kayıt yok" : "Şüpheli kayıtlar: " + string.Join(", ", d.Suspicious.Take(5).ToArray()) + " – Güvenlik sayfasına bak");
            Fact act = d.Machine.Find(x => x.Name == "Etkinleştirme");
            if (act != null) line(act.Tone == Tone.Good, "Windows: " + act.Value);
            // Su an
            if (d.MemoryUsed >= 0) line(d.MemoryUsed < 0.85, "Bellek kullanımı şu an %" + (d.MemoryUsed * 100).ToString("0") + (d.MemoryUsed >= 0.85 ? " – bellek dolmak üzere" : ""));
            line(d.Heavy.Count == 0, d.Heavy.Count == 0 ? "Şu an sistemi zorlayan program yok" : "Şu an sistemi zorlayan: " + string.Join(", ", d.Heavy.ToArray()));
            List<Installed> recent = d.Installed.Where(x => x.Date != DateTime.MinValue && (d.Now - x.Date).TotalDays <= 30).OrderByDescending(x => x.Date).ToList();
            if (recent.Count > 0) b.AppendLine("  • Son 30 günde kurulan " + recent.Count + " program: " + string.Join(", ", recent.Take(6).Select(x => x.Name).ToArray()));
            b.Insert(start, warn == 0 ? "  Her şey yolunda görünüyor.\r\n" : "  Dikkat edilecek " + warn + " konu var (⚠).\r\n");

            b.AppendLine();
            b.AppendLine("BİLGİSAYAR");
            int last = -1;
            foreach (Fact f in d.Machine.Where(x => !Private.Contains(x.Name) && x.Group != 7).OrderBy(x => x.Group).ThenBy(x => x.Order))
            {
                if (f.Group != last) { b.AppendLine("  " + ArkaPlanBekcisi.Machine.Groups[f.Group]); last = f.Group; }
                b.AppendLine("    " + f.Name + ": " + f.Value);
            }
            return b.ToString();
        }

        static List<Tuple<string, long, long>> Drives()
        {
            List<Tuple<string, long, long>> all = new List<Tuple<string, long, long>>();
            foreach (DriveInfo x in DriveInfo.GetDrives())
                try { if (x.DriveType == DriveType.Fixed && x.IsReady) all.Add(Tuple.Create(x.Name.TrimEnd('\\'), x.TotalSize, x.AvailableFreeSpace)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            return all;
        }
    }

    /// Raporu gosteren pencere: kopyala, kaydet
    public class ReportForm : Form
    {
        public static ReportForm Current;
        readonly RichTextBox box = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 10f), DetectUrls = false, AccessibleName = "Sağlık raporu" };

        public ReportForm(string text)
        {
            Text = "Sağlık raporu";
            ShowIcon = false;
            Size = new Size(900, 640);
            MinimumSize = new Size(520, 360);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            box.Text = text;
            Button copy = new FlatTool { Text = "Kopyala" }, save = new FlatTool { Text = "Dosyaya kaydet…" }, close = new FlatTool { Text = "Kapat" };
            copy.Click += delegate { try { Clipboard.SetText(box.Text); copy.Text = "✓ Kopyalandı"; } catch (System.Runtime.InteropServices.ExternalException) { } };
            save.Click += delegate
            {
                using (SaveFileDialog d = new SaveFileDialog { FileName = "saglik-raporu-" + DateTime.Now.ToString("yyyy-MM-dd") + ".txt", Filter = "Metin dosyası|*.txt", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
                    if (d.ShowDialog(this) == DialogResult.OK)
                        try { File.WriteAllText(d.FileName, box.Text, Encoding.UTF8); }
                        catch (IOException x) { Dialog.Ask(this, x.Message, Text, false); }
                        catch (UnauthorizedAccessException x) { Dialog.Ask(this, x.Message, Text, false); }
            };
            close.Click += delegate { Close(); };
            FlowLayoutPanel bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
            bar.Controls.AddRange(new Control[] { copy, save, close });
            Panel inner = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 6, 6) };
            inner.Controls.Add(box);
            Controls.Add(inner);
            Controls.Add(bar);
            Theme.Attach(this);
            Current = this;
            FormClosed += delegate { if (Current == this) Current = null; };
        }
    }

    public partial class MainForm
    {
        Button machineReport;
        public bool ReportBusy { get; private set; }

        void MakeReport()
        {
            if (ReportBusy) return;
            ReportBusy = true;
            machineReport.Enabled = false;
            machineReport.Text = "Hazırlanıyor…";
            HealthData d = new HealthData();
            List<Fact> known = facts;
            Background(() =>
            {
                d.Machine = known ?? Machine.Read();
                d.Blue = Crashes.Read();
                d.Apps = AppCrashes.Group(AppCrashes.Read());
                d.Disks = DiskHealth.Read();
                d.Boots = Boots.Read();
                d.Installed = InstalledList.Read();
            }, () =>
            {
                ReportBusy = false;
                machineReport.Enabled = true;
                machineReport.Text = "Sağlık raporu";
                if (facts == null) { facts = d.Machine; ShowMachine(); }
                foreach (ProgramRow r in running) { string s = r.Strain(sampler.TotalMemory); if (s != "") d.Heavy.Add(NameOf(r) + " (" + s + ")"); }
                if (Loaded) d.Startup = entries.Count(e => e.Kind == Kind.Acilis && !e.Microsoft && e.State == States.Acik);
                d.Suspicious = findings.Where(f => f.Suspicious && !f.Familiar).Select(f => f.Entry.Name).ToList();
                if (sampler.TotalMemory > 0) d.MemoryUsed = (double)sampler.UsedMemory / sampler.TotalMemory;
                ReportForm r2 = new ReportForm(Health.Text(d));
                r2.Show(this);
            });
        }
    }
}
