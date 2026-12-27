// 2.33: ustteki "Çalışıyor:" seridi ve temaya uyan acilir kutular. Sahte paket ve disk olaylariyla; telefona dokunulmaz.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    [StructLayout(LayoutKind.Sequential)] struct ComboInfo { public int Size; public Rectangle Item, Button; public int State; public IntPtr Box, Edit, List; }
    [DllImport("user32.dll")] static extern bool GetComboBoxInfo(IntPtr h, ref ComboInfo i);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rectangle r); // sag ve alt, genislik ve yukseklik yerinde doner

    /// Seritte o is gorunuyorsa ad dugmesi
    static Button JobOn(MainForm f, string name) { return Find<Button>(f, x => x.Visible && x.Text.StartsWith("● " + name)); }
    static Button JobEnd(MainForm f, string name) { return Find<Button>(f, x => x.Visible && x.Text.StartsWith("✕ ") && x.AccessibleName.EndsWith(": " + name)); }

    static bool Near(Color a, Color b) { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 12; }

    /// Acilir kutu, satirindaki ve altindaki dugmelerin ustune binmez (2.33'te durum yazisi bosken biniyordu)
    static void CombosFit(MainForm f, string stem)
    {
        Size was = f.Size;
        foreach (Size size in new[] { was, f.MinimumSize, new Size(1600, 900) })
        {
            f.Size = size;
            foreach (int page in new[] { MainForm.TabPhone, MainForm.TabDiskSpace })
            {
                f.SelectTab(page);
                Application.DoEvents();
                Combo c = Find<Combo>(f, x => x.Visible);
                string hit = "";
                foreach (Control x in c.Parent.Controls) if (x != c && x.Visible && x.Bounds.IntersectsWith(Rectangle.Inflate(c.Bounds, 0, 5)) && (x.Top >= c.Bottom || x.Bounds.IntersectsWith(c.Bounds))) hit += " " + x.Text + x.Bounds;
                Print(f, stem + "kutu-" + page + "-" + size.Width + ".png");
                Check(hit == "" && c.Bottom <= c.Parent.Height, "acilir kutu hicbir dugmeye binmez, arada bosluk var (sayfa " + page + ", " + size.Width + ") " + c.Bounds + hit);
            }
        }
        f.Size = was;
        Application.DoEvents();
    }
    static void JobBarTest(MainForm f, string stem, string temp)
    {
        Check(MainForm.Lasting(TimeSpan.FromSeconds(59)) == "" && MainForm.Lasting(TimeSpan.FromMinutes(5.5)) == " · 5 dk" && MainForm.Lasting(TimeSpan.FromMinutes(60)) == " · 1 sa" && MainForm.Lasting(TimeSpan.FromMinutes(135)) == " · 2 sa 15 dk", "suren isin suresi kisa yazilir");
        Control bar = Find<FlowLayoutPanel>(f, x => x.AccessibleName == "Çalışan işler");
        Control pages = Find<Pages>(f, x => true);
        Application.DoEvents();
        int free = pages.Top;
        Check(bar != null && !bar.Visible, "calisan is yokken serit gorunmez");
        Size was = f.Size;
        bool dark = Theme.Dark;
        Button theme = Find<Button>(f, x => x.Text == "Açık tema" || x.Text == "Koyu tema");
        try
        {
            if (!Theme.Dark) { theme.PerformClick(); Application.DoEvents(); }
            f.FakePackets = () => new List<Packet>();
            f.FakeDiskEvents = () => new List<DiskEvent>();
            Places.Fake = () => new List<SensitivePlace>();
            f.SelectTab(MainForm.TabTraffic);
            Application.DoEvents();
            Button sniff = Find<Button>(f, x => x.Visible && x.Text == "İzlemeyi başlat");
            sniff.PerformClick();
            Application.DoEvents();
            Check(bar.Visible && JobOn(f, "Ağ trafiği izleniyor") != null, "ag trafigi baslayinca ustte yazar");
            f.SelectTab(MainForm.TabDiskIo);
            Application.DoEvents();
            Button disk = Find<Button>(f, x => x.Visible && x.Text == "İzlemeyi başlat");
            disk.PerformClick();
            f.SelectTab(MainForm.TabServices);
            Application.DoEvents();
            Check(JobOn(f, "Ağ trafiği izleniyor") != null && JobOn(f, "Disk etkinliği izleniyor") != null, "baska sayfada da gorunur");
            Print(f, stem + "62.png");

            // Ada tiklayinca sayfasi acilir
            JobOn(f, "Ağ trafiği izleniyor").PerformClick();
            Check(f.SelectedTab == MainForm.TabTraffic && f.Sniffing, "ada tiklayinca sayfasi acilir, is surer");
            f.SelectTab(MainForm.TabServices);
            JobEnd(f, "Ağ trafiği izleniyor").PerformClick();
            Application.DoEvents();
            Check(!f.Sniffing && f.DiskWatching && JobOn(f, "Ağ trafiği izleniyor") == null && JobOn(f, "Disk etkinliği izleniyor") != null && sniff.Text == "İzlemeyi başlat" && f.SelectedTab == MainForm.TabServices, "seritten yalnizca o is durdurulur");

            // Supheli etkinlik diski de kullanir: tek satir
            f.SelectTab(MainForm.TabSuspect);
            Application.DoEvents();
            Button suspect = Find<Button>(f, x => x.Visible && x.Text == "İzlemeyi başlat");
            suspect.PerformClick();
            Application.DoEvents();
            Check(f.SuspectsOn && JobOn(f, "Şüpheli etkinlik ve disk izleniyor") != null && JobOn(f, "Disk etkinliği izleniyor") == null, "supheli etkinlik ve disk tek satirda");
            f.SelectTab(MainForm.TabTraffic);
            Application.DoEvents();
            sniff.PerformClick();
            string many = Path.Combine(temp, "alan");
            Directory.CreateDirectory(many);
            for (int i = 0; i < 300; i++) File.WriteAllText(Path.Combine(many, i + ".txt"), "x");
            f.ScanSpace(many);
            Check(JobOn(f, "Disk alanı taranıyor") != null, "disk alani taramasi yazar");
            f.Size = f.MinimumSize;
            Application.DoEvents();
            TextBox text = Find<TextBox>(f, x => x.AccessibleName == "Konuşmanın içeriği");
            using (Bitmap b = new Bitmap(text.Width, text.Height))
            {
                using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(text.Handle, dc, 2); g.ReleaseHdc(dc); }
                Check(b.GetPixel(b.Width - 4, b.Height / 2).GetBrightness() < 0.4, "icerik kutusunun kaydirma cubugu koyu temada koyu");
            }
            Print(f, stem + "63.png");
            foreach (Control x in bar.Controls) if (x.Visible && (x.Right > bar.Width || x.Bottom > bar.Height)) Check(false, "en kucuk pencerede serit sigar: " + x.Bounds + " / " + bar.Size);
            Check(bar.Bottom <= pages.Top, "serit sayfanin ustune binmez");
            Wait(() => !f.SpaceBusy, 15000);
            Application.DoEvents();
            Check(JobOn(f, "Disk alanı taranıyor") == null, "tarama bitince satiri kalkar");
            JobEnd(f, "Şüpheli etkinlik ve disk izleniyor").PerformClick();
            sniff.PerformClick(); // sayfasindan durdurma
            f.Size = was;
            Application.DoEvents();
            Check(!f.SuspectsOn && !f.DiskWatching && !f.Sniffing && !bar.Visible && pages.Top == free, "hepsi durunca serit kalkar, yer geri gelir");

            // ---- Acilir kutular ----
            f.SelectTab(MainForm.TabPhone);
            Combo box = Find<Combo>(f, x => x.AccessibleName == "Kullanılacak telefon");
            for (int round = 0; round < 2; round++)
            {
                Application.DoEvents();
                using (Bitmap b = new Bitmap(box.Width, box.Height))
                {
                    box.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size));
                    Color mid = b.GetPixel(b.Width * 3 / 4, 5);
                    Check(Near(mid, box.Enabled ? Theme.Now.Button : Theme.Now.Back) || Near(mid, Theme.Now.Hover), "telefon kutusu temanin renginde (" + (Theme.Dark ? "koyu " : "acik ") + mid.Name + ")");
                }
                Check(box.BackColor == Theme.Now.Surface && box.Items.Count > 0 && box.Height <= theme.Height + 6, "kutunun listesi temanin renginde, boyu dugmelerle ayni (" + box.Height + "/" + theme.Height + ")");
                Print(f, stem + (Theme.Dark ? "64.png" : "65.png"));
                box.DroppedDown = true;
                Wait(() => false, 300);
                ComboInfo i = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
                Rectangle r;
                if (GetComboBoxInfo(box.Handle, ref i) && GetWindowRect(i.List, out r))
                    using (Bitmap b = new Bitmap(Math.Max(1, r.Width - r.X), Math.Max(1, r.Height - r.Y)))
                    {
                        using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(i.List, dc, 2); g.ReleaseHdc(dc); }
                        b.Save(stem + (Theme.Dark ? "66.png" : "67.png"));
                        Color c = b.GetPixel(b.Width - 6, Math.Min(b.Height - 3, box.ItemHeight / 2));
                        Check(Near(c, Theme.Now.Surface) || Near(c, Theme.Now.Select), "acilan liste temanin renginde (" + c.Name + ")");
                    }
                box.DroppedDown = false;
                theme.PerformClick();
            }
            f.SelectTab(MainForm.TabDiskSpace);
            Application.DoEvents();
            Print(f, stem + "68.png");
            Check(Find<ComboBox>(f, x => !(x is Combo)) == null, "duz (temasiz) acilir kutu kalmadi");
        }
        finally
        {
            f.FakePackets = null; f.FakeDiskEvents = null; Places.Fake = null;
            f.Size = was;
            if (Theme.Dark != dark) theme.PerformClick();
        }
    }
}