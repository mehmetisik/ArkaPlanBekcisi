// Gorunum: acik ve koyu renkler, sol menu, dugme, gosterge ve soru penceresi. Renkleri yalnizca buradan alin.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class Palette
    {
        public Color Back, Side, Surface, Header, Text, Muted, Border, Accent, Select, Button, Hover, Busy, Heavy, Off;
    }

    public enum Tone { Good, Idle, Warn, Bad }

    /// Listede renkli etiket olarak cizilen hucre. Anlam yalnizca renkte degil: yazi hep var, kapali olanin ici bos.
    public class Badge
    {
        public string Text;
        public Tone Tone;
        public double? Order; // siralama yaziya gore degilse
        public Badge(string text, Tone tone) { Text = text; Tone = tone; }

        public static Color Fill(Tone t)
        {
            if (SystemInformation.HighContrast) return Theme.Now.Surface;
            return t == Tone.Good ? Color.FromArgb(27, 122, 68) : t == Tone.Warn ? Color.FromArgb(247, 196, 88) : t == Tone.Bad ? Color.FromArgb(184, 50, 30) : Color.Transparent;
        }

        public static Color Ink(Tone t)
        {
            if (SystemInformation.HighContrast) return Theme.Now.Text;
            return t == Tone.Idle ? Theme.Now.Muted : t == Tone.Warn ? Color.FromArgb(43, 30, 4) : Color.White;
        }

        /// Bolum basligindaki isaretin rengi
        public static Color Mark(Tone t) { return t == Tone.Idle ? Theme.Now.Muted : t == Tone.Good ? Color.FromArgb(46, 160, 92) : t == Tone.Warn ? Color.FromArgb(226, 158, 28) : Color.FromArgb(214, 72, 48); }

        public void Draw(Graphics g, Rectangle cell, Font font)
        {
            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            Rectangle r = new Rectangle(cell.X, cell.Y + cell.Height / 8, Math.Min(cell.Width - 1, TextRenderer.MeasureText(Text, font).Width + font.Height / 2), cell.Height - cell.Height / 4 - 1);
            if (r.Width < 8) return;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.Round(r, Math.Min(r.Height, r.Width) / 2 - 1))
            {
                if (Tone != Tone.Idle) using (SolidBrush b = new SolidBrush(Fill(Tone))) g.FillPath(b, path);
                if (Tone == Tone.Idle || SystemInformation.HighContrast) using (Pen line = new Pen(Theme.Now.Muted)) g.DrawPath(line, path);
            }
            g.SmoothingMode = old;
            TextRenderer.DrawText(g, Text, font, r, Ink(Tone), flags);
        }
    }

    /// Araclar sayfasindaki bir aracin kutusu: solda baslik/durum ve aciklama, sagda dugmeler (2.12)
    public class Card : TableLayoutPanel
    {
        public Card()
        {
            AutoSize = true; ColumnCount = 2; RowCount = 2;
            Anchor = AnchorStyles.Left | AnchorStyles.Right;
            Padding = new Padding(16, 12, 14, 12);
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            BackColor = Theme.Now.Surface;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outside = Parent != null ? Parent.BackColor : Theme.Now.Back;
            using (SolidBrush b = new SolidBrush(outside)) e.Graphics.FillRectangle(b, ClientRectangle);
            SmoothingMode old = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 6))
            using (SolidBrush fill = new SolidBrush(BackColor))
            using (Pen line = new Pen(Theme.Now.Border))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(line, path);
            }
            e.Graphics.SmoothingMode = old;
        }
    }

    /// Aracin durumu: kisa durumlar ("✓ Açık", "Kapalı") renkli etiket, uzun sonuclar duz yazi (2.12)
    public class StateLabel : Label
    {
        public bool Pill { get { string t = Text.Trim(); return t != "" && t.Length <= 40 && !t.EndsWith(".") && !t.Contains(". "); } }
        public Tone Tone { get { return Text.TrimStart().StartsWith("✓") ? Tone.Good : Tone.Idle; } }

        public override Size GetPreferredSize(Size proposed)
        {
            Size s = base.GetPreferredSize(proposed);
            if (!Pill) return s;
            return new Size(TextRenderer.MeasureText(Text, Font).Width + Font.Height / 2 + 4, Font.Height + 10);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Pill) { base.OnPaint(e); return; }
            Rectangle r = new Rectangle(0, 0, Width, Height);
            new Badge(Text.Trim(), Tone).Draw(e.Graphics, r, Font);
        }
    }

    public class Section
    {
        public string Title;
        public Tone Tone;
        public Section(string title, Tone tone) { Title = title; Tone = tone; }
    }

    /// Liste satiri: hangi bolumde oldugu ve bolum basligi olup olmadigi
    public class Line : ListViewItem
    {
        public int Rank;
        public Section Head;
    }

    public static class Theme
    {
        static Color C(int rgb) { return Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255); }

        public static readonly Palette Light = new Palette
        {
            Back = C(0xF4F5F7), Side = C(0xE8EBEE), Surface = C(0xFFFFFF), Header = C(0xF9FAFB), Text = C(0x1B1F24), Muted = C(0x55606B), Border = C(0xD3D8DE), Accent = C(0x0B716C),
            Select = C(0xCFE8E6), Button = C(0xFFFFFF), Hover = C(0xE3EEED), Busy = C(0xDDEEFA), Heavy = C(0xFFE3DA), Off = C(0xF1F2F4)
        };
        public static readonly Palette DarkColors = new Palette
        {
            Back = C(0x1C1F22), Side = C(0x15181A), Surface = C(0x23272B), Header = C(0x2A2F34), Text = C(0xE7EAEC), Muted = C(0xAAB4BD), Border = C(0x3B4147), Accent = C(0x55CFC4),
            Select = C(0x1B4543), Button = C(0x2F343A), Hover = C(0x3C434A), Busy = C(0x1D3E57), Heavy = C(0x5B3024), Off = C(0x1E2124)
        };

        public static bool Dark;
        public static Palette Now = Light;

        static Palette Contrast()
        {
            // Windows'un yuksek karsitlik ayarini kullanan kisi kendi renklerini gorsun
            Color w = SystemColors.Window, t = SystemColors.WindowText;
            return new Palette { Back = w, Side = w, Surface = w, Header = w, Text = t, Muted = t, Border = t, Accent = SystemColors.HotTrack, Select = w, Button = w, Hover = w, Busy = w, Heavy = w, Off = w };
        }

        public static void Set(bool dark)
        {
            Dark = dark && !SystemInformation.HighContrast;
            Now = SystemInformation.HighContrast ? Contrast() : dark ? DarkColors : Light;
        }

        /// Secim yoksa Windows'un kendi tercihi
        public static void Load(string file)
        {
            string s = "";
            try { if (File.Exists(file)) s = File.ReadAllText(file).Trim(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Set(s == "koyu" || s != "acik" && WindowsDark());
        }

        static bool WindowsDark()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return k != null && 0.Equals(k.GetValue("AppsUseLightTheme")); }
            catch (SecurityException) { return false; }
        }

        /// Pencereyi ve icindeki her seyi o anki renklere getirir
        public static void Apply(Form f)
        {
            f.BackColor = Now.Back;
            f.ForeColor = Now.Text;
            if (f.IsHandleCreated) Windows(f);
            Children(f);
            f.Invalidate(true);
        }

        /// Pencere kurulurken bir kez: renkler hemen, Windows'un cizdigi parcalar pencere olusunca
        public static void Attach(Form f)
        {
            Apply(f);
            f.HandleCreated += delegate { Windows(f); };
            f.Shown += delegate { Children(f); };
        }

        static void Children(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                RichTextBox r = c as RichTextBox;
                if (r != null) { r.BackColor = Now.Surface; r.ForeColor = Now.Text; Scrollbars(r); }
                else if (c is TextBox) { c.BackColor = Now.Surface; c.ForeColor = Now.Text; if (((TextBox)c).Multiline) Scrollbars(c); }
                else if (c is Grid) { c.BackColor = Now.Surface; c.ForeColor = Now.Text; ((Grid)c).Recolor(); }
                else if (c is NavList) { c.BackColor = Now.Side; c.ForeColor = Now.Text; Scrollbars(c); }
                else if (c is Combo) { c.BackColor = Now.Surface; c.ForeColor = Now.Text; c.Invalidate(); }
                else if (c is Card) { c.BackColor = Now.Surface; c.Invalidate(); }
                else if (c is Panel && ((Panel)c).AutoScroll) Scrollbars(c);
                else if (c is Label) c.ForeColor = "soluk".Equals(c.Tag) ? Now.Muted : Now.Text;
                Children(c);
            }
        }

        // ---- Windows'un cizdigi parcalar: baslik cubugu ve kaydirma cubuklari ----
        static readonly bool canDark = Environment.OSVersion.Version.Build >= 18362 || BuildNumber() >= 18362;
        static int BuildNumber() { int n; return int.TryParse(Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", null)), out n) ? n : 0; }

        static void Windows(Form f)
        {
            if (!canDark) return;
            try
            {
                SetPreferredAppMode(Dark ? 2 : 3); // 2: koyu, 3: acik
                FlushMenuThemes();
                int on = Dark ? 1 : 0;
                DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
            }
            catch (EntryPointNotFoundException) { } // yalnizca baslik ve kaydirma cubugu acik renk kalir
        }

        public static void Scrollbars(Control c) { if (c.IsHandleCreated && canDark) SetWindowTheme(c.Handle, Dark ? "DarkMode_Explorer" : null, null); }

        /// Listenin baslik seridi ayri bir penceredir
        public static void Header(ListView l) { if (canDark) SetWindowTheme(SendMessage(l.Handle, 0x101F, IntPtr.Zero, IntPtr.Zero), Dark ? "DarkMode_ItemsView" : null, null); }

        public static int HeaderHeight(ListView l)
        {
            Box b;
            return GetWindowRect(SendMessage(l.Handle, 0x101F, IntPtr.Zero, IntPtr.Zero), out b) ? b.Bottom - b.Top : 0;
        }
        [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box b);

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int message, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void PaintMenu(ContextMenuStrip m) { m.Renderer = new MenuPaint(); m.BackColor = Now.Surface; m.ForeColor = Now.Text; }

        class MenuColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Now.Surface; } }
            public override Color ImageMarginGradientBegin { get { return Now.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Now.Surface; } }
            public override Color ImageMarginGradientEnd { get { return Now.Surface; } }
            public override Color MenuBorder { get { return Now.Border; } }
            public override Color MenuItemBorder { get { return Now.Accent; } }
            public override Color MenuItemSelected { get { return Now.Hover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Now.Hover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Now.Hover; } }
            public override Color SeparatorDark { get { return Now.Border; } }
            public override Color SeparatorLight { get { return Now.Surface; } }
        }

        class MenuPaint : ToolStripProfessionalRenderer
        {
            public MenuPaint() : base(new MenuColors()) { RoundedEdges = false; }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                // Windows'un soluk yazisi koyu zeminde okunmuyor
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, e.Item.Enabled ? Now.Text : Blend(Now.Muted, Now.Surface), e.TextFormat);
            }
            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { TextRenderer.DrawText(e.Graphics, "✓", e.Item.Font, e.ImageRectangle, Now.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
        }

        public static Color Blend(Color a, Color b) { return Color.FromArgb((a.R * 2 + b.R) / 3, (a.G * 2 + b.G) / 3, (a.B * 2 + b.B) / 3); }
    }

    public class FlatTool : Button
    {
        bool over, down, chosen;
        /// Secili bolum dugmesi
        public bool Chosen { get { return chosen; } set { chosen = value; Invalidate(); } }
        public FlatTool()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = true;
            Padding = new Padding(8, 4, 8, 4);
            Margin = new Padding(3, 3, 5, 3);
            FlatStyle = FlatStyle.Flat; // boyut hesabi icin; cizim asagida
        }
        /// Su an islenen dugme (2.36): baslattigi arka plan isi ustteki seritte bu adla yazar (Suren.cs). Yalnizca pencere is parcaciginda
        public static string Pressed;
        protected override void OnClick(EventArgs e)
        {
            string before = Pressed;
            Pressed = string.IsNullOrEmpty(AccessibleName) ? "|" + Text : AccessibleName; // "|": basina sayfanin adi gelir
            try { base.OnClick(e); }
            finally { Pressed = before; }
        }
        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Now;
            e.Graphics.Clear(Parent == null ? p.Back : Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath g = Theme.Round(r, 5))
            using (SolidBrush b = new SolidBrush(!Enabled ? p.Back : down || chosen ? p.Select : over ? p.Hover : p.Button))
            using (Pen line = new Pen(Enabled && (Focused && ShowFocusCues || over || chosen) ? p.Accent : p.Border)) { e.Graphics.FillPath(b, g); e.Graphics.DrawPath(line, g); }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? p.Text : Theme.Blend(p.Muted, p.Back), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            // "● ..." suren isler (2.33): nokta yesil. Ayni yazinin yalnizca basi yeniden cizilir, yeri kaymasin
            if (!Text.StartsWith("●")) return;
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping;
            int all = TextRenderer.MeasureText(e.Graphics, Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width, dot = TextRenderer.MeasureText(e.Graphics, "● ", Font, Size.Empty, TextFormatFlags.NoPadding).Width;
            e.Graphics.SetClip(new Rectangle(0, 0, (Width - all) / 2 + dot - 1, Height));
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Badge.Mark(Tone.Good), flags);
            e.Graphics.ResetClip();
        }
    }

    /// Temaya uyan acilir kutu (2.33): Windows'unki koyu temada beyaz kaliyordu
    public class Combo : ComboBox
    {
        bool over;
        public Combo()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Now.Surface; // acilan listenin zemini
        }
        // Duzen, kutunun boyunu hep PreferredHeight sanir (WinForms); gercek boy 5 piksel fazladir. Altinda baska satir varsa Margin'in alti en az 9 olsun (2.34)
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); ItemHeight = Font.Height + 5; }
        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }

        const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Now;
            Color ink = Enabled ? p.Text : Theme.Blend(p.Muted, p.Back);
            e.Graphics.Clear(Parent == null ? p.Back : Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath g = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 5))
            using (SolidBrush b = new SolidBrush(!Enabled ? p.Back : over ? p.Hover : p.Button))
            using (Pen line = new Pen(Enabled && (over || Focused) ? p.Accent : p.Border)) { e.Graphics.FillPath(b, g); e.Graphics.DrawPath(line, g); }
            int arrow = Height, w = Math.Max(4, Font.Height / 4), x = Width - arrow / 2, y = Height / 2;
            using (Pen line = new Pen(ink, Math.Max(1.5f, Font.Height / 12f))) e.Graphics.DrawLines(line, new[] { new Point(x - w, y - w / 2), new Point(x, y + w / 2), new Point(x + w, y - w / 2) });
            if (SelectedIndex >= 0) TextRenderer.DrawText(e.Graphics, GetItemText(SelectedItem), Font, new Rectangle(4, 0, Width - arrow - 4, Height), ink, Flags);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            Palette p = Theme.Now;
            using (SolidBrush b = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? p.Select : p.Surface)) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, new Rectangle(e.Bounds.X + 3, e.Bounds.Y, e.Bounds.Width - 3, e.Bounds.Height), p.Text, Flags);
        }
    }

    /// Yazi ve altinda dolan cubuk
    public class Meter : Control
    {
        double part;
        /// Uzak bilgisayarin olcumu: basinda yesil nokta, cubuk yesil
        public bool Remote;
        public Meter() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false); Dock = DockStyle.Fill; Height = 40; Margin = new Padding(3, 0, 18, 2); }
        public void Show(string text, double value) { Text = text; part = Math.Max(0, Math.Min(1, value)); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Now;
            e.Graphics.Clear(p.Back);
            int bar = Math.Max(5, Height / 7);
            TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            int left = 0;
            if (Remote)
            {
                TextRenderer.DrawText(e.Graphics, "● ", Font, new Rectangle(0, 0, Width, Height - bar - 2), Badge.Mark(Tone.Good), flags);
                left = TextRenderer.MeasureText(e.Graphics, "● ", Font, Size.Empty, flags).Width;
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(left, 0, Math.Max(0, Width - left), Height - bar - 2), p.Text, flags);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, Height - bar - 1, Width - 1, bar);
            using (GraphicsPath g = Theme.Round(r, bar / 2)) using (SolidBrush b = new SolidBrush(p.Border)) e.Graphics.FillPath(b, g);
            r.Width = Math.Max(bar, (int)(r.Width * part));
            // Doluluk %85'i gecince renk uyarir
            using (GraphicsPath g = Theme.Round(r, bar / 2)) using (SolidBrush b = new SolidBrush(part > 0.85 ? Color.FromArgb(224, 108, 72) : Remote ? Badge.Mark(Tone.Good) : p.Accent)) e.Graphics.FillPath(b, g);
        }
    }

    public class Page : Panel
    {
        public Page(string name) { Text = name; Dock = DockStyle.Fill; Visible = false; }
        public override string ToString() { return Text; } // ekran okuyucu menude bunu soyler
    }

    class NavList : ListBox
    {
        public int Over = -1;
        public NavList()
        {
            DrawMode = DrawMode.OwnerDrawFixed; BorderStyle = BorderStyle.None; IntegralHeight = false; Dock = DockStyle.Fill; Margin = new Padding(0);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }
        void Point(int i)
        {
            if (i == Over) return;
            int old = Over;
            Over = i;
            foreach (int x in new[] { old, i }) if (x >= 0 && x < Items.Count) Invalidate(GetItemRectangle(x));
        }
        protected override void OnMouseMove(MouseEventArgs e) { int i = IndexFromPoint(e.Location); Point(i >= 0 && i < Items.Count ? i : -1); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { Point(-1); base.OnMouseLeave(e); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Fit(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); }
        /// Butun sekmeler kaydirmadan sigsin: yer azsa satirlar alcalir (en az yazi + 4)
        public void Fit()
        {
            int want = Font.Height * 2 - 2;
            if (Items.Count > 0 && ClientSize.Height > 0) want = Math.Min(want, Math.Max(Font.Height + 4, ClientSize.Height / Items.Count));
            want = Math.Min(255, want);
            if (ItemHeight != want) { ItemHeight = want; Invalidate(); }
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            Palette p = Theme.Now;
            bool on = (e.State & DrawItemState.Selected) != 0;
            // "Servisler (13)" -> ad solda, sayi sagda
            Match m = Regex.Match(Convert.ToString(Items[e.Index]), @"^(.*?)(?: \((\d+)\))?$");
            Rectangle r = e.Bounds;
            using (SolidBrush b = new SolidBrush(on ? p.Select : e.Index == Over ? p.Hover : p.Side)) e.Graphics.FillRectangle(b, r);
            PageGroup row = Items[e.Index] as PageGroup;
            if (row != null && row.Line && e.Index > 0) using (Pen line = new Pen(p.Border)) e.Graphics.DrawLine(line, r.X + r.Height / 2, r.Y, r.Right - r.Height / 2, r.Y);
            if (on) using (SolidBrush b = new SolidBrush(p.Accent)) e.Graphics.FillRectangle(b, r.X, r.Y, Math.Max(3, r.Height / 9), r.Height);
            int pad = r.Height / 2, count = 0;
            if (m.Groups[2].Success)
            {
                count = TextRenderer.MeasureText(m.Groups[2].Value, Font).Width;
                TextRenderer.DrawText(e.Graphics, m.Groups[2].Value, Font, new Rectangle(r.Right - count - pad / 2, r.Y, count, r.Height), on ? p.Text : p.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
            TextRenderer.DrawText(e.Graphics, m.Groups[1].Value, Font, new Rectangle(r.X + pad, r.Y, r.Width - pad - count - pad / 2, r.Height), p.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if ((e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.NoFocusRect) == 0) using (Pen line = new Pen(p.Accent)) e.Graphics.DrawRectangle(line, r.X, r.Y, r.Width - 1, r.Height - 1);
        }
    }

    /// Sol menude bir satir: tek sayfa ya da ust cubukta secilen birkac sayfa
    public class PageGroup
    {
        public string Name;
        public bool Line; // ustune ince cizgi: yeni bir konu baslar (2.39)
        public readonly List<Page> Pages = new List<Page>();
        public Page Last;
        internal FlowLayoutPanel Bar;
        internal readonly List<FlatTool> Buttons = new List<FlatTool>();

        /// Sayi gosterilecekse ilk sayfanin sayisi ("Açılış ve arka plan (13)")
        public override string ToString()
        {
            if (Pages.Count == 1) return Pages[0].Text;
            Match m = Regex.Match(Pages[0].Text, @" \((\d+)\)$");
            return m.Success ? Name + " (" + m.Groups[1].Value + ")" : Name;
        }
    }

    /// Solda menu, sagda secilen sayfa. TabControl yerine: Windows onu koyu cizmiyor, on sekme de siga siga duruyordu.
    /// 2.10: ilgili sayfalar menude tek satirda toplanir, sayfanin ustunde secilir. Sayfa sirasi (SelectedIndex) degismez.
    public class Pages : TableLayoutPanel
    {
        readonly NavList menu = new NavList();
        readonly Panel body = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        readonly FlowLayoutPanel bars = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
        public readonly List<Page> TabPages = new List<Page>();
        readonly List<PageGroup> groups = new List<PageGroup>();
        int current = -1;
        bool busy;
        public event EventHandler SelectedIndexChanged;

        public Pages(int width)
        {
            ColumnCount = 2; RowCount = 1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            TableLayoutPanel right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.Controls.Add(bars, 0, 0);
            right.Controls.Add(body, 0, 1);
            Controls.Add(menu, 0, 0);
            Controls.Add(right, 1, 0);
            menu.AccessibleName = "Bölümler";
            menu.SelectedIndexChanged += delegate
            {
                if (menu.SelectedIndex < 0 || busy) return;
                PageGroup g = groups[menu.SelectedIndex];
                Show(TabPages.IndexOf(g.Last ?? g.Pages[0]));
            };
        }

        public int SelectedIndex { get { return current; } set { Show(value); } }

        /// Secili sayfanin menudeki satiri
        public string GroupName { get { return current < 0 ? "" : GroupOf(TabPages[current]).Name; } }

        PageGroup GroupOf(Page p) { return groups.Find(g => g.Pages.Contains(p)); }

        public void Add(Page p)
        {
            TabPages.Add(p);
            body.Controls.Add(p);
            PageGroup g = new PageGroup { Name = p.Text };
            g.Pages.Add(p);
            groups.Add(g);
            menu.Items.Add(g);
            p.TextChanged += delegate
            {
                menu.Invalidate();
                PageGroup x = GroupOf(p);
                int i = x.Pages.IndexOf(p);
                if (i >= 0 && i < x.Buttons.Count) x.Buttons[i].Text = p.Text;
            };
            if (TabPages.Count == 1) Show(0);
            menu.Fit();
        }

        /// Menuyu bastan kurar: her dizi bir satirdir (ilk oge ad, "-" ile baslarsa ustune cizgi; sonrakiler sayfa sirasi). Sayilmayan sayfa kendi satirinda sona eklenir.
        public void Arrange(params object[][] rows)
        {
            Page now = current < 0 ? null : TabPages[current];
            groups.Clear();
            bars.Controls.Clear();
            foreach (object[] row in rows)
            {
                PageGroup g = new PageGroup { Name = ((string)row[0]).TrimStart('-'), Line = ((string)row[0])[0] == '-' };
                for (int i = 1; i < row.Length; i++) g.Pages.Add(TabPages[(int)row[i]]);
                groups.Add(g);
            }
            foreach (Page p in TabPages) if (GroupOf(p) == null) { PageGroup g = new PageGroup { Name = p.Text }; g.Pages.Add(p); groups.Add(g); }
            foreach (PageGroup g in groups)
            {
                if (g.Pages.Count < 2) continue;
                g.Bar = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new Padding(0), Padding = new Padding(9, 0, 0, 6), Visible = false, AccessibleName = g.Name };
                foreach (Page p in g.Pages)
                {
                    Page page = p;
                    FlatTool b = new FlatTool { Text = p.Text, MinimumSize = new Size(110, 0) };
                    b.Click += delegate { Show(TabPages.IndexOf(page)); };
                    g.Buttons.Add(b);
                    g.Bar.Controls.Add(b);
                }
                bars.Controls.Add(g.Bar);
            }
            bars.Controls.Add(found);
            bars.Controls.SetChildIndex(found, 0);
            busy = true;
            menu.Items.Clear();
            foreach (PageGroup g in groups) menu.Items.Add(g);
            busy = false;
            current = -1;
            menu.Fit();
            Show(now == null ? 0 : TabPages.IndexOf(now));
        }

        // ---- Sayfa bulma (2.39): arama kutusuna sayfa adi yazilinca ustte dugmesi cikar ----
        readonly FlowLayoutPanel found = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new Padding(0), Padding = new Padding(9, 0, 0, 6), Visible = false, AccessibleName = "Bulunan sayfalar" };
        public event EventHandler Picked;

        public void Suggest(string text)
        {
            text = text.Trim();
            List<Page> hits = new List<Page>();
            if (text.Length >= 2)
                foreach (PageGroup g in groups)
                    foreach (Page p in g.Pages)
                        if (Has(p.Text, text) || Has(g.Name, text)) hits.Add(p);
            // Once adi yazilanla baslayan, sonra adinda gecen, en son yalnizca basligi uyan
            hits = hits.OrderBy(p => Starts(p.Text, text) ? 0 : Has(p.Text, text) ? 1 : 2).Take(6).ToList();
            found.SuspendLayout();
            if (hits.Count > 0)
            {
                foreach (Control c in found.Controls.Cast<Control>().ToList()) c.Dispose();
                found.Controls.Add(new Label { Text = "Sayfaya git:", Tag = "soluk", AutoSize = true, Margin = new Padding(3, 12, 3, 3) });
                foreach (Page p in hits)
                {
                    Page page = p;
                    string name = Regex.Replace(p.Text, @" \(\d+\)$", ""), group = GroupOf(p).Name;
                    FlatTool b = new FlatTool { Text = name == group ? name : group + " › " + name };
                    b.Click += delegate { Go(page); };
                    found.Controls.Add(b);
                }
            }
            found.Visible = hits.Count > 0;
            found.Tag = hits.Count > 0 ? hits[0] : null;
            found.ResumeLayout();
        }

        /// Arama kutusunda Enter: ilk bulunan sayfa
        public bool OpenFound()
        {
            Page p = found.Tag as Page;
            if (p == null) return false;
            Go(p);
            return true;
        }

        void Go(Page p)
        {
            Show(TabPages.IndexOf(p));
            if (Picked != null) Picked(this, EventArgs.Empty); // aramayi temizler, serit kapanir
        }

        /// "SÜRÜCÜ", "surucu" ve "Sürücü" ayni sayilir
        static string Plain(string s)
        {
            char[] c = s.ToLower(new System.Globalization.CultureInfo("tr-TR")).ToCharArray();
            for (int i = 0; i < c.Length; i++) { int at = "çğıöşü".IndexOf(c[i]); if (at >= 0) c[i] = "cgiosu"[at]; }
            return new string(c);
        }
        static bool Has(string s, string part) { return Plain(s).Contains(Plain(part)); }
        static bool Starts(string s, string part) { return Plain(s).StartsWith(Plain(part), StringComparison.Ordinal); }

        void Show(int i)
        {
            if (busy || i < 0 || i >= TabPages.Count) return;
            bool changed;
            busy = true;
            try
            {
                Page p = TabPages[i];
                PageGroup g = GroupOf(p);
                g.Last = p;
                int gi = groups.IndexOf(g);
                if (menu.SelectedIndex != gi) menu.SelectedIndex = gi;
                foreach (PageGroup x in groups)
                    if (x.Bar != null)
                    {
                        x.Bar.Visible = x == g;
                        for (int k = 0; k < x.Pages.Count; k++) x.Buttons[k].Chosen = x.Pages[k] == p;
                    }
                changed = i != current;
                if (changed)
                {
                    p.Visible = true; // once yenisi: arada bos sayfa gorunmesin
                    foreach (Page o in TabPages) if (o != p) o.Visible = false;
                    current = i;
                }
            }
            finally { busy = false; }
            if (changed && SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
        }
    }
    /// Temaya uyan soru ve bilgi penceresi
    public class Dialog : Form
    {
        int answer;

        Dialog(string text, string title, string[] buttons, int start)
        {
            Text = title;
            Font = new Font("Segoe UI", 9.75f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            float s = Font.Height / 17f; // yazi boyutuyla buyur
            int edge = (int)(20 * s), wide = (int)(460 * s);
            Label l = new Label { Text = text, Font = Font, UseMnemonic = false, AutoSize = true, MaximumSize = new Size(wide, 0), Location = new Point(0, 0) };
            Size need = l.GetPreferredSize(new Size(wide, 0));
            int high = Math.Min(need.Height, Screen.PrimaryScreen.WorkingArea.Height * 6 / 10);
            Panel box = new Panel { AutoScroll = need.Height > high, Location = new Point(edge, edge), Size = new Size(wide + (need.Height > high ? SystemInformation.VerticalScrollBarWidth : 0), high) };
            box.Controls.Add(l);
            FlowLayoutPanel bar = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Location = new Point(edge, edge + high + edge), Size = new Size(box.Width, (int)(40 * s)), WrapContents = false };
            // Son dugme "vazgec" yerine gecer: Esc ve pencereyi kapatmak da odur
            answer = buttons.Length - 1;
            FlatTool no = null, first = null;
            for (int i = buttons.Length - 1; i >= 0; i--)
            {
                int n = i;
                FlatTool b = new FlatTool { Text = buttons[i], DialogResult = DialogResult.OK, MinimumSize = new Size((int)(90 * s), 0) };
                b.Click += delegate { answer = n; };
                bar.Controls.Add(b);
                if (no == null) no = b;
                if (i == start) first = b;
            }
            Controls.Add(box); Controls.Add(bar);
            ClientSize = new Size(box.Width + edge * 2, bar.Bottom + edge / 2);
            CancelButton = no;
            ActiveControl = first; // Enter'a yanlislikla basmak onay olmasin
            Theme.Attach(this);
            Shown += delegate { if (box.AutoScroll) Theme.Scrollbars(box); };
        }

        public static Dialog Make(string text, string title, bool ask) { return ask ? new Dialog(text, title, new[] { "Evet", "Hayır" }, 1) : new Dialog(text, title, new[] { "Tamam" }, 0); }
        public static Dialog Make(string text, string title, params string[] buttons) { return new Dialog(text, title, buttons, 0); }

        /// Secilen dugmenin sirasi; Esc son dugmedir
        public static int Choose(IWin32Window owner, string text, string title, params string[] buttons)
        {
            using (Dialog d = Make(text, title, buttons)) { d.ShowDialog(owner); return d.answer; }
        }

        public static bool Ask(IWin32Window owner, string text, string title, bool ask)
        {
            using (Dialog d = Make(text, title, ask)) { d.ShowDialog(owner); return ask && d.answer == 0; }
        }

        /// Yazi sorar; vazgecilirse null
        public static string Input(IWin32Window owner, string text, string title, string start)
        {
            using (Dialog d = new Dialog(text, title, new[] { "Tamam", "Vazgeç" }, 0))
            {
                float s = d.Font.Height / 17f;
                Control bar = d.Controls[1];
                TextBox box = new TextBox { Text = start ?? "", BorderStyle = BorderStyle.FixedSingle, MaxLength = 80, Location = new Point(bar.Left, bar.Top), Width = bar.Width, Font = d.Font };
                bar.Top += box.Height + (int)(12 * s);
                d.Controls.Add(box);
                d.ClientSize = new Size(d.ClientSize.Width, d.ClientSize.Height + box.Height + (int)(12 * s));
                box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; d.answer = 0; d.DialogResult = DialogResult.OK; } };
                d.ActiveControl = box;
                Theme.Apply(d);
                d.ShowDialog(owner);
                return d.answer == 0 ? box.Text.Trim() : null;
            }
        }
    }
}
