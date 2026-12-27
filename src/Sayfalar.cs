// Ana pencerenin 2.1'de gelen parcalari: arama, "Tarayıcı nöbeti" ve "Ne değişti" sekmeleri.
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public partial class MainForm
    {
        // ---- Arama: butun sekmelerde birden ----
        readonly TextBox search = new TextBox { Width = 230, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Listelerde ara", Margin = new Padding(3, 3, 5, 3) };
        Dictionary<int, Grid> lists;

        Control SearchBox()
        {
            FlowLayoutPanel p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Right | AnchorStyles.Top };
            p.Controls.Add(autoStart);
            p.Controls.Add(new Label { Text = "Ara (Ctrl+F)", Tag = "soluk", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
            p.Controls.Add(search);
            lists = new Dictionary<int, Grid>
            {
                { TabPrograms, programs }, { TabNetwork, network }, { TabStartup, startup }, { TabTasks, tasks }, { TabServices, services }, { TabLight, light },
                { TabExtensions, extensions }, { TabRemote, remote }, { TabSecurity, security }, { TabGuard, guardList }, { TabChanges, changes }, { TabUndo, history }, { TabMachine, machine }, { TabCrashes, crashes }, { TabDevices, devices }, { TabPorts, ports }, { TabTraffic, flows },
                { TabInstalled, installed }, { TabBoot, boots }, { TabHosts, hosts }, { TabAppCrashes, appCrashes }, { TabDiskHealth, diskHealth }, { TabDiskSpace, space }, { TabDrivers, drivers }, { TabUpdates, updates }, { TabCamera, camera }, { TabUsb, usb }, { TabSleep, sleepGrid }, { TabWinUpdates, winUpdates }, { TabDefender, defender }, { TabAccounts, accounts }, { TabShares, sharesGrid }, { TabCerts, certs }, { TabDiskIo, diskIo }, { TabWatch, watchProgs }, { TabWatchNet, watchNet }, { TabWatchDisk, remoteDiskGrid }, { TabAudit, audit }, { TabPlaces, places }, { TabSuspect, suspects }, { TabPhone, phoneFacts }, { TabPhoneApps, phoneApps }, { TabHome, home }, { TabSlow, spells }, { TabGame, game }, { TabOutage, outages }
            };
            foreach (Grid g in lists.Values) g.NoMatch = NoMatch;
            connections.NoMatch = NoMatch;
            search.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter && tabs.OpenFound()) e.SuppressKeyPress = e.Handled = true; };
            search.TextChanged += delegate
            {
                foreach (Grid g in lists.Values) g.Filter = search.Text;
                connections.Filter = search.Text;
                tabs.Suggest(search.Text);
                Describe();
            };
            return p;
        }

        string NoMatch()
        {
            List<string> other = new List<string>();
            foreach (KeyValuePair<int, Grid> x in lists) if (x.Value.Hits > 0) other.Add(tabs.TabPages[x.Key].Text.Split('(')[0].Trim());
            return other.Count > 0 ? "Bu listede yok. Şu sayfalarda var: " + string.Join(", ", other.ToArray()) + "."
                : "Aramana uyan bir şey yok." + (showMicrosoft.Checked ? "" : " Microsoft'a aitse \"Microsoft olanları da göster\"i işaretle.");
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == (Keys.Control | Keys.F)) { search.Focus(); search.SelectAll(); return true; }
            if (k == Keys.Escape && search.Text != "") { search.Text = ""; return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        // ---- Ne degisti ----
        readonly Diary diary;
        readonly Grid changes = new Grid(5, true, "Ne oldu", 145, "Ad", 230, "Tür", 145, "Ayrıntı", 330, "Yayıncı", 140, "Fark edildi", 125);

        string TweakState(Tweak t) { return store.Read(Kind.Ayar, t.Id); }

        void CompareScan()
        {
            Dictionary<string, string> now = new Dictionary<string, string>();
            foreach (Tweak t in Tweaks.All) now[t.Id] = TweakState(t);
            Try(() => diary.Compare(entries, now, id => Tweaks.Ours(Tweaks.Find(id)), IsAdmin));
        }

        /// Kullanicinin buradan yaptigi degisiklik "Ne degisti" listesine olay olarak dusmesin
        void Mine(Kind kind, string id, string state = null)
        {
            diary.Mine(kind, id, state ?? store.Read(kind, id));
            Tweak t = kind == Kind.Ayar ? Tweaks.Find(id) : null;
            if (t == null || t.Services == null) return;
            foreach (string name in t.Services)
                foreach (Entry e in entries)
                    if (e.Kind == Kind.Servis && e.Id.Equals(name, StringComparison.OrdinalIgnoreCase)) { e.State = store.Read(Kind.Servis, e.Id); diary.Mine(Kind.Servis, e.Id, e.State); }
        }

        void ShowChanges()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            int fresh = 0;
            for (int i = 0; i < diary.Events.Count; i++)
            {
                Happening h = diary.Events[i];
                if (h.Microsoft && !showMicrosoft.Checked) continue;
                bool now = h.Seen >= diary.Started;
                if (now) fresh++;
                ListViewItem row = Grid.Row(h.Seen.Ticks + "|" + h.What + "|" + h.Kind + "|" + h.Id, h, new Badge(h.What, h.What == Happening.Reopened ? Tone.Bad : h.Important ? Tone.Warn : Tone.Idle) { Order = h.Order }, h.Name, KindText(new Entry { Kind = h.Kind }), h.Detail, h.Publisher, Cell(h.Seen.Ticks, h.Seen.ToString("dd.MM.yyyy HH:mm")));
                row.BackColor = h.Important ? Plain : Off;
                rows.Add(Grid.In(!now ? 2 : h.Important ? 0 : 1, row));
            }
            changes.Show(rows);
            tabs.TabPages[TabChanges].Text = "Ne değişti" + (fresh == 0 ? "" : " (" + fresh + ")");
        }

        string ChangesText()
        {
            Happening h = changes.Selected as Happening;
            if (h != null) return h.What + ": " + h.Name + " (" + KindText(new Entry { Kind = h.Kind }).ToLower() + ")\n" + h.Detail;
            if (!Loaded) return "Taranıyor…";
            int hidden = showMicrosoft.Checked ? 0 : diary.Events.FindAll(x => x.Microsoft && x.Seen >= diary.Started).Count;
            return (previous == DateTime.MinValue ? "Karşılaştırma bu taramayla başladı; değişenler sonraki açılıştan itibaren burada görünür." : "Bir önceki tarama: " + previous.ToString("dd.MM.yyyy HH:mm") + ". Bu programdan kendi yaptığın değişiklikler burada değil, \"Geri al\" sekmesindedir.") +
                (hidden == 0 ? "" : "\nMicrosoft'a ait " + hidden + " değişiklik gizli; çoğu Windows güncellemesidir.");
        }

        DateTime previous;

        // ---- Tarayici nobeti ----
        readonly Guard guard;
        readonly Grid guardList = new Grid(5, true, "Program", 210, "Durum", 135, "Hangi tarayıcının", 125, "Neyi açtı", 260, "Kaç kez", -80, "Son açış", 125, "Yayıncı", 150);
        readonly Button guardOn, guardOff, guardKnow, guardUnknow;
        List<Visit> visits = new List<Visit>();
        readonly Dictionary<string, bool> owner = new Dictionary<string, bool>();
        bool guardBusy;
        string guardError = "";

        /// Arka planda: gunlugu okur, imzalari denetler
        List<Visit> ReadGuard(Dictionary<string, bool> own)
        {
            List<Visit> l = new List<Visit>(guard.Visits.Values);
            foreach (Visit v in l) { own[v.Key] = Guard.IsOwner(v.Program, v.Browser); Signature.Get(v.Program); }
            return l;
        }

        void TakeGuard(List<Visit> l, Dictionary<string, bool> own)
        {
            visits = l;
            owner.Clear();
            foreach (KeyValuePair<string, bool> x in own) owner[x.Key] = x.Value;
        }

        static string GuardProblem(Exception x)
        {
            if (!Expected(x) && !(x is EventLogException)) throw x;
            return x.Message;
        }

        static FileFacts FactsOf(Visit v) { FileFacts f; return Signature.TryGetCached(v.Program, out f) ? f : new FileFacts { Publisher = "Bilinmiyor" }; }

        /// 0 riskli, 1 baska program, 2 taninan, 3 tarayicinin kendisi
        int GuardRank(Visit v)
        {
            bool own;
            if (owner.TryGetValue(v.Key, out own) && own) return 3;
            return v.Approved ? 2 : !FactsOf(v).Signed || CommandLine.IsHost(v.Program) ? 0 : 1;
        }

        void ShowGuard()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            int look = 0;
            foreach (Visit v in visits)
            {
                int rank = GuardRank(v);
                if (rank < 2) look++;
                FileFacts f = FactsOf(v);
                ListViewItem row = Grid.Row(v.Key, v, f.Description == "" ? v.Name : f.Description + " (" + v.Name + ")", new Badge(rank == 0 ? "Şüpheli" : rank == 1 ? "Başka program" : rank == 2 ? "✓ Tanıyorsun" : "Kendisi", rank == 0 ? Tone.Bad : rank == 1 ? Tone.Warn : rank == 2 ? Tone.Idle : Tone.Good),
                    v.Browser, string.Join(", ", new List<string>(v.What).ToArray()), Cell(v.Count, v.Count.ToString()), Cell(v.Last.Ticks, v.Last.ToString("dd.MM.yyyy HH:mm")), f.Publisher);
                row.BackColor = rank == 0 ? Heavy : rank == 1 ? Busy : Plain;
                rows.Add(Grid.In(rank, row));
            }
            guardList.Empty = guard.On ? "Henüz bir kayıt yok." : "Nöbet kapalı.";
            guardList.Show(rows);
            tabs.TabPages[TabGuard].Text = "Tarayıcı nöbeti" + (look == 0 ? "" : " (" + look + ")");
        }

        string GuardText()
        {
            Visit v = guardList.Selected as Visit;
            int rank = v == null ? -1 : GuardRank(v);
            guardOn.Enabled = !guardBusy && Loaded && !guard.On;
            guardOff.Enabled = !guardBusy && Loaded && guard.On;
            guardKnow.Enabled = !guardBusy && Loaded && (rank == 0 || rank == 1);
            guardUnknow.Enabled = !guardBusy && Loaded && rank == 2;
            if (v != null)
                return (rank == 3 ? "Tarayıcının kendisi; bu normal." : rank == 2 ? "Bunu tanıdığını söyledin." : rank == 1 ? "Bu, " + v.Browser + " değil. Yedekleme, temizlik ya da başka bir tarayıcı olabilir. Sen çalıştırmadıysan araştır."
                    : (CommandLine.IsHost(v.Program) ? "Komut çalıştıran bir Windows aracı" : "İmzası doğrulanamayan bir program") + " " + v.Browser + " verilerini açmış. Sen çalıştırmadıysan hesaplarından çıkış yapıp şifrelerini değiştir ve antivirüs taraması yap.") +
                    "\n" + v.Program + "\nİlk görülme: " + v.First.ToString("dd.MM.yyyy HH:mm");
            if (guardError != "") return "Nöbet kaydı okunamadı: " + guardError;
            if (!guard.On) return "Hesap çalan programlar, tarayıcının oturum ve şifre dosyalarını açar. Nöbet başlayınca Windows bu dosyaları kimin açtığını kaydeder; program burada gösterir.\nEngellemez, haber verir. Dosyaların içine bakılmaz ve değiştirilmez. Başlatmak yönetici izni ister.";
            return "Nöbet " + guard.Since.ToString("dd.MM.yyyy HH:mm") + " tarihinden beri açık; program kapalıyken de sürer. " + (IsAdmin ? "" : "Yeni kayıtları görmek için \"Yönetici olarak aç\"a bas. ") + "Son okuma: " + guard.Read.ToString("dd.MM.yyyy HH:mm") + "." +
                "\nTarayıcının içinden (ör. kötü bir eklentiyle) yapılan hırsızlık burada görünmez; Eklentiler sekmesine de bak.";
        }

        void SwitchGuard(bool on)
        {
            if (guardBusy) return;
            if (!IsAdmin) { Denied(on ? "Nöbeti başlatmak yönetici izni istiyor." : "Nöbeti durdurmak yönetici izni istiyor."); return; }
            if (on && !Ask("Tarayıcı nöbeti başlasın mı?\n\nWindows'un dosya denetimi açılır ve tarayıcının çerez, şifre ve form dosyalarına denetim işareti konur. Dosyaların içeriği değişmez; program açık kalmak zorunda değildir. \"Nöbeti durdur\" her şeyi eski haline getirir.")) return;
            guardBusy = true;
            UseWaitCursor = true;
            Describe();
            Exception error = null;
            Background(() =>
            {
                try { if (on) guard.Start(); else guard.Stop(); }
                catch (Exception x) { error = x; }
            }, () =>
            {
                guardBusy = false;
                UseWaitCursor = false;
                guardError = "";
                if (error != null) Say((on ? "Nöbet başlatılamadı:\n" : "Nöbet tam durdurulamadı:\n") + GuardProblem(error));
                ShowGuard();
                Describe();
            });
        }

        void ApproveVisit(bool yes)
        {
            Visit v = guardList.Selected as Visit;
            if (v == null || guardBusy) return;
            if (yes && GuardRank(v) == 0 && !Ask("\"" + v.Name + "\" " + v.Browser + " verilerini açmış ve şüpheli görünüyor.\n\n" + v.Program + "\n\nBunu sen çalıştırdıysan ya da ne olduğunu biliyorsan Evet de.")) return;
            Try(() => guard.Approve(v, yes));
            ShowGuard();
            Describe();
        }

        // ---- Tanidiklarim ----
        List<Finding> familiar = new List<Finding>();

        bool IsFamiliar(Entry e) { return familiar.Exists(f => f.Entry.Kind == e.Kind && f.Entry.Id == e.Id); }

        void Forget(Finding f)
        {
            if (f == null || !f.Familiar) return;
            Try(() =>
            {
                baseline.Forget(f.Entry, f.Suspicious);
                familiar.Remove(f);
                f.Familiar = false;
                f.New = !f.Suspicious;
                if (f.New) f.Noticed = DateTime.Now;
                findings.Add(f);
            });
            ShowEntries();
        }
    }
}
