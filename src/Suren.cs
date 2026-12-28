// 2.33: Pencerenin ustunde "Çalışıyor:" seridi. Kullanicinin baslatip kendisi durdurana dek suren isler burada, hangi sayfada olursa olsun gorunur.
// Ada tiklayinca sayfasi acilir, yanindaki dugme durdurur. Hicbir is yokken serit yer kaplamaz.
// Yeni bir surekli is eklenirse SetupJobs'a da eklenmeli. Tarayici nobeti ve uyari burada yok: onlar Bekci kapaliyken de gecerli Windows ayarlaridir.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public partial class MainForm
    {
        class Job
        {
            public Func<string> Name;       // null: calismiyor
            public Action Halt;
            public Control Box;
            public Button Go, End;
            public int Page;                // -1: dugmenin baslattigi is
            public bool On;
            public DateTime Since, Asked;
        }

        /// Bir dugmenin baslattigi, bitince kendiliginden biten is (2.36). Yalnizca pencere is parcaciginda dokunulur
        class Work { public string Name, Raw; public int Page; public DateTime Since; }
        const double WorkShown = 1.5; // daha kisa suren isler yazilmaz: serit bir gorunup bir kaybolmasin
        readonly List<Work> works = new List<Work>();
        int workPage;

        Work BeginWork()
        {
            string raw = FlatTool.Pressed;
            if (raw == null) return null;
            string page = tabs.TabPages[tabs.SelectedIndex].Text.Split('(')[0].Trim(), name = raw.TrimStart('|').Split('(')[0].TrimEnd('…', ' ');
            Work w = new Work { Raw = raw, Page = tabs.SelectedIndex, Since = DateTime.Now, Name = raw[0] != '|' || name == page ? name : page + ": " + name };
            works.Add(w);
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = (int)(WorkShown * 1000) + 50 };
            t.Tick += delegate { t.Dispose(); ShowJobs(); };
            t.Start();
            return w;
        }

        /// Ayni isi zaten adiyla yazan bir satir varsa ikinci kez yazilmaz
        string WorkName()
        {
            List<Work> l = works.FindAll(w => (DateTime.Now - w.Since).TotalSeconds >= WorkShown && !jobs.Exists(j => j.On && j.Page >= 0 && Math.Abs((j.Since - w.Since).TotalSeconds) < 3));
            if (l.Count == 0) return null;
            workPage = l[0].Page;
            return l[0].Name + (l.Count > 1 ? " ve " + (l.Count - 1) + " iş daha" : "");
        }

        readonly List<Job> jobs = new List<Job>();
        FlowLayoutPanel jobBar;
        bool jobsReady;

        FlowLayoutPanel JobBar()
        {
            jobBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Visible = false, Margin = new Padding(0, 0, 0, 8), AccessibleName = "Çalışan işler" };
            jobBar.Controls.Add(new Label { Text = "Çalışıyor:", Tag = "soluk", AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 6, 6, 0) });
            return jobBar;
        }

        void SetupJobs()
        {
            AddJob(TabTraffic, "Durdur", () => Sniffing ? "Ağ trafiği izleniyor" : null, StopSniff);
            // Supheli etkinlik diski de izler ve durunca onu da durdurur: tek satir
            AddJob(TabDiskIo, "Durdur", () => DiskWatching && !susOn ? "Disk etkinliği izleniyor" : null, StopDiskIo);
            AddJob(TabSuspect, "Durdur", () => !susOn ? null : DiskWatching ? "Şüpheli etkinlik ve disk izleniyor" : "Şüpheli etkinlik izleniyor", StopSuspects);
            AddJob(TabDiskSpace, "Durdur", () => spaceBusy ? "Disk alanı taranıyor" : null, () => spaceScan.Stop = true);
            AddJob(TabDiskSpace, "Durdur", () => mover != null ? "Dosya taşınıyor" : null, () => { if (mover != null) mover.Stop = true; });
            AddJob(TabWatch, "Bağlantıyı kes", () => link != null ? "Uzak bilgisayar: " + link.Name : null, () => DisconnectWatch(""));
            AddJob(TabWatchDisk, "Durdur", () => remoteDisk.Watching() ? "Uzak disk etkinliği izleniyor" : null, ToggleRemoteDisk);
            AddJob(TabWatchState, "Durdur", () => link != null && wantPing ? "İnternet ping'i ölçülüyor" : null, TogglePing);
            AddJob(TabPhone, "Kapat", () => phoneWindow != null ? "Telefon ekranı açık" : null, ClosePhoneWindow);
            AddJob(TabPhone, "Durdur", () => phoneReviving ? "Telefon ekranı canlandırılıyor" : null, () => { if (!phoneCame) RevivePhone(); });
            AddJob(TabPhone, "Durdur", () => phoneWorking && phoneLong ? "Telefonla dosya kopyalanıyor" : null, CancelPhoneCopy);
            AddJob(TabGame, "Bitir", () => GameOn && !gameBusy ? "Oyun modu açık" : null, EndGame);
            AddJob(TabOutage, "Durdur", () => !OutageOn ? null : outageLog.Open != null && !outageLog.Open.Slow ? "İnternet kaydı: şu an kesik" : "İnternet kesintileri kaydediliyor", StopOutages);
            // Kurulum basladiktan sonra durdurulmaz: o zaman yalnizca isin adi yazar (WorkName)
            AddJob(TabDrivers, "Durdur", () => driverWorking && !driverSealed ? "Sürücü aranıyor ya da indiriliyor" : null, () => DriverCatalog.Stop = true);
            AddJob(TabDevices, "Durdur", () => devBusy ? "Ağ taranıyor" : null, () => Lan.Stop = true);
            AddJob(-1, "", WorkName, () => { });
            jobsReady = true;
        }

        void AddJob(int page, string stop, Func<string> name, Action halt)
        {
            Job j = new Job { Name = name, Halt = halt, Page = page };
            j.Go = Tool("", () => SelectTab(page < 0 ? workPage : page));
            j.End = Tool("✕ " + stop, () =>
            {
                if (j.Name() == null) { ShowJobs(); return; } // bu arada kendisi bitmis
                j.Asked = DateTime.Now;
                j.Halt();
                Describe();
            });
            j.Go.Padding = j.End.Padding = new Padding(4, 0, 4, 0);
            j.Go.Margin = new Padding(0, 0, 2, 0);
            j.End.Margin = new Padding(0);
            FlowLayoutPanel box = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Visible = false, Margin = new Padding(0, 0, 14, 4) };
            box.Controls.Add(j.Go);
            box.Controls.Add(j.End);
            j.End.Visible = page >= 0; // yarida kesilmesi guvenli olmayan isler
            j.Box = box;
            jobs.Add(j);
            jobBar.Controls.Add(box);
        }

        /// Olcumle birlikte ve her islemden sonra; degisen yoksa hicbir sey cizilmez
        void ShowJobs()
        {
            if (!jobsReady || IsDisposed) return;
            bool any = false, changed = false;
            foreach (Job j in jobs)
            {
                string name = j.Name();
                bool on = name != null;
                if (on != j.On)
                {
                    if (!changed) { changed = true; jobBar.SuspendLayout(); }
                    j.On = on;
                    j.Since = DateTime.Now;
                    j.Asked = DateTime.MinValue;
                    j.Box.Visible = on;
                }
                if (!on) continue;
                any = true;
                string text = "● " + name + Lasting(DateTime.Now - j.Since);
                if (j.Go.Text != text) j.Go.Text = text;
                string say = j.End.Text.Substring(2) + ": " + name;
                if (j.End.AccessibleName != say) j.End.AccessibleName = say;
                // Durmasi biraz surebilir; on saniyede durmadiysa yeniden basilabilsin
                bool can = (DateTime.Now - j.Asked).TotalSeconds > 10;
                if (j.End.Enabled != can) j.End.Enabled = can;
            }
            if (!changed) return;
            jobBar.ResumeLayout(true);
            jobBar.Visible = any;
        }

        public static string Lasting(TimeSpan t)
        {
            int m = (int)t.TotalMinutes;
            return m < 1 ? "" : m < 60 ? " · " + m + " dk" : " · " + m / 60 + " sa" + (m % 60 == 0 ? "" : " " + m % 60 + " dk");
        }
    }
}