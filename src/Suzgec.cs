// Ortak suzgec (2.29): cok satir gelen listelerde "yalnizca bu program", "yalnizca bu adres" ve "simdilik gizle".
// Disk etkinligindekiyle ayni dusunce (DiskEtkinlik.cs): yalnizca gosterimi etkiler, olcum ve kayit surer; program kapaninca unutulur.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    /// Bir listenin suzgeci. Program/Peer: satirin (Tag) program adi ve karsi adresi; null: yok
    public class Sift
    {
        public Func<object, string> Program = x => null, Peer = x => null;
        public string Only, OnlyPeer;
        public readonly HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool On { get { return Only != null || OnlyPeer != null || Hidden.Count > 0; } }

        public bool Passes(object tag)
        {
            if (OnlyPeer != null && Peer(tag) != OnlyPeer) return false;
            if (Only == null && Hidden.Count == 0) return true;
            string p = Program(tag) ?? "";
            return Only != null ? Only.Equals(p, StringComparison.OrdinalIgnoreCase) : !Hidden.Contains(p);
        }

        public string Text()
        {
            List<string> l = new List<string>();
            if (Only != null) l.Add("yalnızca " + Only);
            if (OnlyPeer != null) l.Add("yalnızca " + OnlyPeer + " adresi");
            if (Only == null && Hidden.Count > 0) l.Add(Hidden.Count + " program gizli");
            return l.Count == 0 ? "" : "Süzgeç: " + string.Join(", ", l.ToArray()) + " (\"Süzgeç…\" ile kaldırılır). ";
        }
    }

    public partial class MainForm
    {
        void SetupSifts()
        {
            AddSift(TabPrograms, x => Bare(x as ProgramRow), null);
            AddSift(TabNetwork, x => { NetRow n = x as NetRow; return n == null ? null : n.Program != null ? Bare(n.Program) : NetName(n); }, null);
            AddSift(TabPorts, x => x is PortRow ? ((PortRow)x).Program : null, x => { PortRow p = x as PortRow; return p == null || p.C.Remote == null ? null : p.C.Remote.ToString(); });
            AddSift(TabTraffic, x => x is Flow ? ((Flow)x).Program : null, x => x is Flow ? ((Flow)x).Remote.ToString() : null);
            AddSift(TabSuspect, x => x is Suspect ? ((Suspect)x).Name : null, null);
            AddSift(TabWatch, x => x is RemoteProgram ? ((RemoteProgram)x).Ad : null, null);
            AddSift(TabWatchNet, x => x is RemoteNet ? ((RemoteNet)x).Ad : null, null);
        }

        /// Kopya sayisi olmadan ad: sayi degisince suzgec bozulmasin
        static string Bare(ProgramRow p) { return p == null ? null : NameOf(p).Split('(')[0].Trim(); }

        void AddSift(int tab, Func<object, string> program, Func<object, string> peer)
        {
            Grid g = lists[tab];
            g.Sift = new Sift { Program = program };
            if (peer != null) g.Sift.Peer = peer;
            Button b = Tool("Süzgeç…", () => SiftDialog(g));
            b.AccessibleName = "Süzgeç: " + tabs.TabPages[tab].Text;
            ((TableLayoutPanel)details[tab].Parent).GetControlFromPosition(0, 2).Controls.Add(b);
        }

        void Resift(Grid g)
        {
            g.Again();
            if (g == network) ShowConnections(); // alt liste ustte gorunenleri izler
            Describe();
        }

        void SiftMenu(Grid g, ContextMenuStrip m)
        {
            Sift s = g.Sift;
            if (s == null) return;
            object row = g.Selected;
            string p = row == null ? null : s.Program(row), a = row == null ? null : s.Peer(row);
            if (string.IsNullOrEmpty(p) && !s.On) return;
            if (m.Items.Count > 0) Line(m);
            if (s.Only != null) Item(m, "Bütün programları göster", true, () => { s.Only = null; Resift(g); });
            else if (!string.IsNullOrEmpty(p)) Item(m, "Yalnızca \"" + p + "\" programını göster", true, () => { s.Only = p; Resift(g); });
            if (s.OnlyPeer != null) Item(m, "Bütün adresleri göster", true, () => { s.OnlyPeer = null; Resift(g); });
            else if (a != null) Item(m, "Yalnızca bu adresi göster (" + a + ")", true, () => { s.OnlyPeer = a; Resift(g); });
            if (!string.IsNullOrEmpty(p)) Item(m, "\"" + p + "\" programını şimdilik gizle", true, () => { if (p.Equals(s.Only, StringComparison.OrdinalIgnoreCase)) s.Only = null; s.Hidden.Add(p); Resift(g); });
            Item(m, "Süzgeç…", true, () => SiftDialog(g));
        }

        void SiftDialog(Grid g)
        {
            Sift s = g.Sift;
            List<PickItem> items = new List<PickItem>();
            if (s.Only != null) items.Add(new PickItem { Text = "Yalnızca bu program gösteriliyor: " + s.Only, Checked = true, Tag = "only" });
            if (s.OnlyPeer != null) items.Add(new PickItem { Text = "Yalnızca bu adres gösteriliyor: " + s.OnlyPeer, Checked = true, Tag = "peer" });
            foreach (string p in s.Hidden.OrderBy(x => x)) items.Add(new PickItem { Text = p + "   (şimdilik gizli)", Checked = true, Tag = "h|" + p });
            if (items.Count == 0) { Say("Süzgeç yok: bütün programlar görünüyor.\n\nBir satıra sağ tıklayıp \"Yalnızca … programını göster\" ya da \"şimdilik gizle\" diyebilirsin."); return; }
            if (!PickForm.Choose(this, "Liste süzgeci", "İşaretini kaldırdığın süzgeç kalkar. Süzgeç yalnızca görünümü değiştirir: gizlediğin programlar çalışmaya ve ölçülmeye devam eder. Bekçi kapanınca süzgeçler silinir.", items, "Uygula")) return;
            foreach (PickItem i in items)
            {
                if (i.Checked) continue;
                string t = (string)i.Tag;
                if (t == "only") s.Only = null;
                else if (t == "peer") s.OnlyPeer = null;
                else s.Hidden.Remove(t.Substring(2));
            }
            Resift(g);
        }
    }
}