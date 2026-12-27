// 2.14: ortak parcalar. Isaretli listeyle secim penceresi ve Geri Donusum Kutusu'na tasima (geri alinabilir silme).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class PickItem
    {
        public string Text = "";
        public bool Checked;
        public object Tag;
    }

    /// Isaretlenebilir liste: "Tamam" denince secimler PickItem.Checked'e yazilir
    public class PickForm : Form
    {
        /// Testler pencere acmadan yanitlar: secimleri degistirip true (tamam) ya da false (vazgec) dondurur
        public static Func<string, List<PickItem>, bool> Answer;

        readonly CheckedListBox list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, BorderStyle = BorderStyle.None, IntegralHeight = false, HorizontalScrollbar = true };

        PickForm(string title, string note, List<PickItem> items, string action)
        {
            Text = title;
            ShowIcon = false;
            Size = new Size(820, 560);
            MinimumSize = new Size(520, 360);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            list.AccessibleName = title;
            foreach (PickItem i in items) list.Items.Add(i.Text, i.Checked);
            Label head = new Label { Text = note, Dock = DockStyle.Top, AutoSize = false, UseMnemonic = false, Padding = new Padding(14, 12, 14, 8) };
            using (Graphics g = CreateGraphics()) head.Height = (int)g.MeasureString(note, Font, 770).Height + 24;
            Button ok = new FlatTool { Text = action }, all = new FlatTool { Text = "Hepsini işaretle" }, none = new FlatTool { Text = "Hiçbirini" }, cancel = new FlatTool { Text = "Vazgeç" };
            ok.Click += delegate { for (int i = 0; i < items.Count; i++) items[i].Checked = list.GetItemChecked(i); DialogResult = DialogResult.OK; };
            all.Click += delegate { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, true); };
            none.Click += delegate { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, false); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            FlowLayoutPanel bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8), FlowDirection = FlowDirection.RightToLeft };
            bar.Controls.AddRange(new Control[] { cancel, ok, none, all });
            Panel inner = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 6, 6) };
            inner.Controls.Add(list);
            Controls.Add(inner);
            Controls.Add(head);
            Controls.Add(bar);
            AcceptButton = ok;
            CancelButton = cancel;
            Theme.Attach(this);
            list.BackColor = Theme.Now.Surface;
            list.ForeColor = Theme.Now.Text;
        }

        /// true: kullanici "Tamam" dedi; secimler items icinde
        public static bool Choose(IWin32Window owner, string title, string note, List<PickItem> items, string action)
        {
            if (Answer != null) return Answer(title, items);
            using (PickForm f = new PickForm(title, note, items, action)) return f.ShowDialog(owner) == DialogResult.OK;
        }
    }

    /// Dosya ya da klasoru Geri Donusum Kutusu'na tasir; kutuya sigmazsa Windows kalici silmeden once sorar
    public static class Recycle
    {
        /// Testler gercek kutuya bir sey atmasin diye degistirilebilir; true: tasindi
        public static Func<string, bool> Mover;

        public static bool Move(string path) { return Move(path, IntPtr.Zero); }

        /// owner: Windows'un "kutuya sigmiyor" sorusu bu pencerenin onunde cikar
        public static bool Move(string path, IntPtr owner)
        {
            if (Mover != null) return Mover(path);
            SHFILEOPSTRUCT op = new SHFILEOPSTRUCT
            {
                hwnd = owner,
                wFunc = 3, // FO_DELETE
                pFrom = path + "\0\0",
                fFlags = 0x40 | 0x10 | 0x4 | 0x4000 | 0x400 // ALLOWUNDO, NOCONFIRMATION, SILENT, WANTNUKEWARNING, NOERRORUI
            };
            int r = SHFileOperation(ref op);
            return r == 0 && !op.fAnyOperationsAborted && !File.Exists(path) && !Directory.Exists(path);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom, pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        public static string Size(long bytes)
        {
            return bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.0") + " GB" : bytes >= 1L << 20 ? (bytes / (double)(1L << 20)).ToString("0") + " MB" : Math.Max(1, bytes / 1024) + " KB";
        }
    }
}
