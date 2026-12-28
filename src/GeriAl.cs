// "Geri al" sayfasi (2.16): gunluge (ChangeLog) yazilmayan ama bu programla yapilmis, hala yururlukte olan degisiklikler.
// Araclar'daki ayarlar, simgeler, sag tik satirlari, cihaz uyandirma, paylasim, sertifika, PATH, geri yukleme alani,
// tarayici nobeti, yeni kayit uyarisi ve gorev gecmisi. Her biri tek tek ya da "Hepsini geri al" ile geri alinir;
// geri alindiktan sonra gercekten eski haline dondu mu diye yeniden bakilir ve "Geri alınanlar"a yazilir.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    /// Yururlukteki degisiklik: Undo geri alir, Still hala yururlukte mi diye bakar
    public class OpenChange
    {
        public string Id = "", Name = "", Old = "", New = "";
        public bool Admin, Restart;
        public Action Undo;
        public Func<bool> Still;
        public Action Slow; // uzun surer (baska diskten kopyalama): arka planda kendisi yapar, sonucu kendisi yazar (2.41)
    }

    /// Islem gunlugu satiri (2.17). Kind: "yapildi" (geri alinabilir degisiklik yapildi), "geri" (geri alindi), "bilgi" (geri alinamayan is)
    public class JournalEntry
    {
        public DateTime Time; // MinValue: 2.17'den once yapilmis, zamani bilinmiyor
        public string Kind = "", Id = "", Name = "", Old = "", New = "";
        public DateTime Done = DateTime.MinValue; // "geri" icin: ne zaman yapilmisti
        public bool Undo { get { return Kind == "geri"; } }
        public bool Info { get { return Kind == "bilgi"; } }
    }

    /// Programla yapilan her seyin kaydi. Geri alinabilir degisiklikler kendiliginden fark edilir (Sync): hangi dugmeyle
    /// yapilirsa yapilsin "yapildi", hangi dugmeyle geri alinirsa alinsin "geri alindi" yazilir. Geri alinamayan isler Note ile yazilir.
    public static class Journal
    {
        /// Testler gercek dosyaya dokunmasin diye degistirilir
        public static string File = Path.Combine(Watch.Folder, "islemler.txt");
        /// 2.16'nin "geri alinanlar" dosyasi: ilk acilista bu gunluge tasinir
        public static string Legacy = Path.Combine(Watch.Folder, "geri-alinanlar.txt");

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        static string Line(JournalEntry e)
        {
            return string.Join("\t", e.Time == DateTime.MinValue ? "-" : e.Time.ToString("s", CultureInfo.InvariantCulture), e.Kind, Clean(e.Id), Clean(e.Name), Clean(e.Old), Clean(e.New)) + "\r\n";
        }

        public static List<JournalEntry> Items()
        {
            List<JournalEntry> all = new List<JournalEntry>();
            if (!System.IO.File.Exists(File)) return all;
            Dictionary<string, DateTime> done = new Dictionary<string, DateTime>();
            foreach (string line in System.IO.File.ReadAllLines(File, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length != 6) continue;
                DateTime t = DateTime.MinValue;
                if (p[0] != "-" && !DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                JournalEntry e = new JournalEntry { Time = t, Kind = p[1], Id = p[2], Name = p[3], Old = p[4], New = p[5] };
                if (e.Kind == "yapildi") done[e.Id] = t;
                else if (e.Undo) { DateTime d; if (done.TryGetValue(e.Id, out d)) e.Done = d; }
                all.Add(e);
            }
            return all;
        }

        static void Append(IEnumerable<JournalEntry> list)
        {
            StringBuilder b = new StringBuilder();
            foreach (JournalEntry e in list) b.Append(Line(e));
            Directory.CreateDirectory(Path.GetDirectoryName(File));
            System.IO.File.AppendAllText(File, b.ToString(), Encoding.UTF8);
            // Cok buyumesin: en yeni 3000 satir kalir
            if (new FileInfo(File).Length > 600000)
            {
                string[] all = System.IO.File.ReadAllLines(File, Encoding.UTF8);
                System.IO.File.WriteAllLines(File, all.Skip(Math.Max(0, all.Length - 3000)).ToArray(), Encoding.UTF8);
            }
        }

        /// Acilis/servis/Hafiflet gunlugundeki bir degisikligin anahtari
        public static string Key(Change c) { return "degisiklik|" + c.Kind + "|" + c.Id + "|" + c.Time.ToString("s", CultureInfo.InvariantCulture); }

        /// Gunlukteki degisiklik geri alindi: zamani yazilir
        public static void Undid(Change c)
        {
            try { Append(new[] { new JournalEntry { Time = DateTime.Now, Kind = "geri", Id = Key(c), Name = c.Name, Old = c.Old, New = c.New } }); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// Geri alinamayan bir is (gecici dosya silme, program kapatma...)
        public static void Note(string name, string detail)
        {
            try { Append(new[] { new JournalEntry { Time = DateTime.Now, Kind = "bilgi", Name = name, New = detail } }); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// Tasima kaydi listeden kaldirildi: geri alinmis sayilmaz, "geri alindi" yazilmaz (2.41)
        public static void Left(OpenChange o, string detail = null)
        {
            Append(new[] { new JournalEntry { Time = DateTime.Now, Kind = "birak", Id = o.Id, Name = o.Name, Old = o.Old, New = o.New } });
            Note(o.Name + " (kaydı kaldırıldı)", detail ?? "Dosya olduğu yerde bırakıldı: " + o.New);
        }

        /// Su an yururlukte olanlari gunlukle karsilastirir: yeni olanlara "yapildi", kaybolanlara "geri alindi" yazar
        public static void Sync(List<OpenChange> now)
        {
            bool first = !System.IO.File.Exists(File);
            List<JournalEntry> add = new List<JournalEntry>();
            if (first && System.IO.File.Exists(Legacy))
                foreach (string line in System.IO.File.ReadAllLines(Legacy, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    DateTime t;
                    if (p.Length == 4 && DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) add.Add(new JournalEntry { Time = t, Kind = "geri", Id = "eski|" + p[1], Name = p[1], Old = p[2], New = p[3] });
                }
            Dictionary<string, JournalEntry> active = new Dictionary<string, JournalEntry>();
            foreach (JournalEntry e in Items())
            {
                if (e.Kind == "yapildi") active[e.Id] = e;
                else if (e.Undo || e.Kind == "birak") active.Remove(e.Id);
            }
            foreach (OpenChange o in now)
                if (!active.ContainsKey(o.Id)) add.Add(new JournalEntry { Time = first ? DateTime.MinValue : DateTime.Now, Kind = "yapildi", Id = o.Id, Name = o.Name, Old = o.Old, New = o.New });
            foreach (JournalEntry e in active.Values)
                if (!now.Any(o => o.Id == e.Id)) add.Add(new JournalEntry { Time = DateTime.Now, Kind = "geri", Id = e.Id, Name = e.Name, Old = e.Old, New = e.New });
            if (add.Count > 0 || first)
                try { Append(add); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
        }
    }
    public partial class MainForm
    {
        List<OpenChange> openChanges;
        public const string TaskHistoryId = "gorev-gecmisi";
        /// Gunlukteki (acilis, servis, Hafiflet...) yururlukteki degisiklik sayisi
        public int LoggedChanges { get { return log.Items.Count(x => !x.Undone); } }

        /// Testler ve "Geri al" icin: su an yururlukte olan, gunlukte olmayan degisiklikler
        public List<OpenChange> OpenChanges() { return openChanges ?? (openChanges = ReadOpenChanges()); }

        static bool Safe(Func<bool> f) { try { return f(); } catch (Exception) { return false; } }

        List<OpenChange> ReadOpenChanges()
        {
            List<OpenChange> all = new List<OpenChange>();
            // Araclar'daki ac/kapa ayarlari (guc plani, hazirda bekletme, hizli DNS dahil)
            foreach (Flip f in flips)
            {
                Flip x = f;
                if (!Safe(x.Ours)) continue;
                all.Add(new OpenChange
                {
                    Id = "arac|" + x.Title, Name = "Araçlar › " + x.Title, Old = x.OffText, New = x.OnText.TrimStart('✓', ' '), Admin = Safe(x.Admin), Restart = x.Restart,
                    Undo = () => { x.Set(false); if (x.After != null) x.After(); }, Still = () => Safe(x.Ours)
                });
            }
            if (iconFile != null && Safe(() => TrayIcons.Ours(iconFile)))
                all.Add(new OpenChange { Id = "simgeler", Name = "Araçlar › Saatin yanındaki simgeler", Old = "Ok kutusunda gizli", New = "Saatin yanında", Undo = () => TrayIcons.Restore(iconFile), Still = () => Safe(() => TrayIcons.Ours(iconFile)) });
            foreach (KeyValuePair<string, string> k in Kept.Starting("sagtik|"))
            {
                string clsid = k.Key.Substring(7), key = k.Key;
                all.Add(new OpenChange
                {
                    Id = key, Name = "Araçlar › Sağ tık menüsü › " + ContextMenus.NameOf(clsid), Old = k.Value == "yok" ? "Menüde görünüyordu" : "Gizliydi", New = k.Value == "yok" ? "Gizli" : "Menüde görünüyor", Restart = true,
                    Undo = () => ContextMenus.Restore(clsid), Still = () => Kept.Get(key) != null
                });
            }
            foreach (KeyValuePair<string, string> k in Kept.Starting("uyanma|"))
            {
                string device = k.Key.Substring(7), key = k.Key;
                all.Add(new OpenChange { Id = key, Name = "Bilgisayarım › Uyku ve uyanma › " + device, Old = "Bilgisayarı uyandırabiliyordu", New = "Uyandırması kapalı", Admin = true, Undo = () => Sleep.SetWake(device, true), Still = () => Kept.Get(key) != null });
            }
            foreach (KeyValuePair<string, string> k in Kept.Starting("paylasim|"))
            {
                string name = k.Key.Substring(9), key = k.Key, path = "";
                try { path = ShareBackup.Decode(k.Value).Path; } catch (FormatException) { }
                all.Add(new OpenChange { Id = key, Name = "Ağ › Paylaşılan klasörler › " + name, Old = "Ağda paylaşılıyordu" + (path == "" ? "" : " (" + path + ")"), New = "Paylaşım kapalı", Admin = true, Undo = () => Shares.Reopen(name), Still = () => Kept.Get(key) != null });
            }
            WallChanges(all);
            SpaceChanges(all);
            DriverChanges(all);
            foreach (KeyValuePair<string, string> k in Kept.Starting("sertifika|"))
            {
                string[] p = k.Key.Split('|');
                if (p.Length != 4) continue;
                RootCert c = new RootCert { User = p[1] == "U", Store = p[2], Thumb = p[3] };
                string key = k.Key, shown = p[3];
                try { using (X509Certificate2 x = new X509Certificate2(Convert.FromBase64String(k.Value))) shown = string.IsNullOrEmpty(x.FriendlyName) ? x.GetNameInfo(X509NameType.SimpleName, false) : x.FriendlyName; }
                catch (CryptographicException) { }
                catch (FormatException) { }
                all.Add(new OpenChange
                {
                    Id = key, Name = "Gizlilik ve erişim › Sertifikalar › " + shown, Old = "Güvenilen sertifikaydı", New = "Kaldırıldı (kopyası saklı)", Admin = !c.User,
                    Undo = () => { if (!RootCerts.Restore(c)) throw new InvalidOperationException("Windows sertifikayı geri koymadı (onay penceresinde vazgeçilmiş olabilir)."); }, Still = () => Kept.Get(key) != null
                });
            }
            foreach (bool machine in new[] { false, true })
            {
                int removed = PathVar.Removed(machine);
                if (removed < 0) continue;
                bool m = machine;
                all.Add(new OpenChange { Id = "path|" + (m ? "M" : "U"), Name = "Araçlar › Bozuk PATH kayıtları (" + (m ? "sistem" : "kullanıcı") + ")", Old = removed + " kayıt daha vardı", New = "Çıkarıldı", Admin = m, Undo = () => PathVar.RestoreScope(m), Still = () => PathVar.Removed(m) >= 0 });
            }
            string shadow = Kept.Get(Shadow.KeptId);
            if (shadow != null)
            {
                string[] p = shadow.Split('|');
                long bytes;
                string old = p.Length < 2 ? "?" : p[1] == "UNBOUNDED" ? "sınırsız" : long.TryParse(p[1], out bytes) ? Recycle.Size(bytes) : p[1];
                all.Add(new OpenChange { Id = Shadow.KeptId, Name = "Araçlar › Geri yükleme noktalarının yeri", Old = "Sınır: " + old, New = "Sınır küçültüldü", Admin = true, Undo = () => Shadow.Restore(), Still = Shadow.Ours });
            }
            foreach (string t in DiskTrusted().ToList())
            {
                string name = t;
                all.Add(new OpenChange { Id = TrustPrefix + name, Name = "Diskler › Disk etkinliği › " + name, Old = "Listede görünüyordu", New = "Güvenilen (hep gizli)", Undo = () => { SetDiskTrust(name, false); ShowDiskIo(); }, Still = () => DiskTrusted().Contains(name) });
            }
            foreach (KeyValuePair<string, string> k in Kept.Starting(PhoneScreen.AppId))
            {
                string key = k.Key;
                string[] w = k.Key.Split('|'), p = k.Value.Split('|');
                if (w.Length != 3 || p.Length != 3) continue;
                all.Add(new OpenChange
                {
                    Id = key, Name = "Telefon › Uygulamalar › " + p[1] + " (" + p[2] + ")", Old = p[0] == "acik" ? "Açık" : "Devre dışı", New = p[0] == "acik" ? "Devre dışı" : "Açık",
                    Undo = () => { string e = PhoneAppBack(w[1], w[2], p[0] == "kapali"); if (e != null) throw new InvalidOperationException(e); }, Still = () => Kept.Get(key) != null
                });
            }
            // Kablosuzdan once: "Hepsini geri al"da telefona ulasmak icin kablosuz gerekebilir
            foreach (KeyValuePair<string, string> k in Kept.Starting(PhoneScreen.ScreenId))
            {
                string key = k.Key, id = k.Key.Substring(PhoneScreen.ScreenId.Length);
                string[] p = k.Value.Split('|');
                if (p.Length != 5) continue;
                all.Add(new OpenChange
                {
                    Id = key, Name = "Telefon › Ekran ayarları (" + p[4] + ")", Old = p[0] == "0" ? "Ekran şarjda da kapanıyordu" : "Telefonun kendi ayarı", New = "Ekran şarjda hep açık, parlaklık yaklaşık %70, kendi kapanma süresi en az 10 dakika",
                    Undo = () => { string e = PhoneScreenBack(id); if (e != null) throw new InvalidOperationException(e); }, Still = () => Kept.Get(key) != null
                });
            }
            foreach (Phone w in PhoneScreen.SavedAll())
            {
                string id = w.Id;
                all.Add(new OpenChange { Id = PhoneScreen.KeyOf(id), Name = "Telefon › Kablosuz bağlantı (" + w.Model + ")", Old = "Yalnızca kabloyla", New = "Telefona Wi-Fi'dan bağlanılabiliyor", Undo = () => { string e = PhoneBack(id, () => PhoneScreen.DisableWireless(id)); if (e != null) throw new InvalidOperationException(e); ShowPhoneWifi(); }, Still = () => PhoneScreen.Saved(id) != null });
            }
            if (GameOn && !gameBusy)
                all.Add(new OpenChange { Id = "oyun-modu", Name = "Durum › Oyun modu", Old = "Çalışıyordu: " + string.Join(", ", gameDone.Select(x => x.Name).ToArray()), New = "Oyun için kapatıldı", Admin = GameNeedsAdmin(), Undo = GameUndo, Still = () => GameOn });
            if (guard != null && guard.On)
                all.Add(new OpenChange { Id = "nobet", Name = "Güvenlik › Tarayıcı nöbeti", Old = "Kapalı", New = "Açık (Windows dosya denetimi)", Admin = true, Undo = () => guard.Stop(), Still = () => guard.On });
            if (alertOn)
                all.Add(new OpenChange { Id = "uyari", Name = "Güvenlik › Yeni kayıt uyarısı", Old = "Kapalı", New = "Açık (Windows görevi)", Undo = () => { Watch.Disable(); alertOn = false; diary.Gone(Kind.Gorev, Watch.TaskPath); diary.Flush(); }, Still = () => alertOn });
            if (Kept.Get(TaskHistoryId) != null)
                all.Add(new OpenChange { Id = TaskHistoryId, Name = "Güvenlik › Windows görev geçmişi", Old = "Kapalı", New = "Açık (uyarı için açıldı)", Admin = true, Undo = () => { Watch.DisableHistory(); Kept.Drop(TaskHistoryId); historyOn = false; }, Still = () => Kept.Get(TaskHistoryId) != null });
            return all;
        }

        /// Geri alir ve gercekten eski haline dondu mu bakar. null: oldu; yoksa sebebi
        string RunUndo(OpenChange o)
        {
            if (o.Admin && !IsAdmin && !PretendAdmin) return "yönetici izni gerekiyor";
            if (o.Slow != null && o.Id.StartsWith(DriverRecord.Prefix)) return "sürücüler tek tek geri alınır; listeden seçip \"Seçileni geri al\" de";
            if (o.Slow != null) return "başka diskten kopyalanacağı için uzun sürer; listeden seçip \"Seçileni geri al\" de";
            try { o.Undo(); }
            catch (Exception x)
            {
                if (!Expected(x)) throw;
                return IsDenied(x) ? "yönetici izni gerekiyor" : x.Message;
            }
            if (Safe(o.Still)) return "geri alma denendi ama hâlâ yürürlükte görünüyor";
            return null; // "geri alindi" kaydini Journal.Sync yazar
        }

        void UndoOpen(OpenChange o)
        {
            if (o.Admin && !IsAdmin && !PretendAdmin) { Denied("\"" + o.Name + "\" geri almak yönetici izni istiyor."); return; }
            if (o.Slow != null) { o.Slow(); return; }
            UseWaitCursor = true;
            string error = RunUndo(o);
            UseWaitCursor = false;
            undoResult = error == null ? "✓ Geri alındı ve denetlendi: " + o.Name + " — eski haline döndü (" + o.Old + ")." : "Geri alınamadı: " + o.Name + " — " + error + ".";
            AfterOpenUndo(error == null && o.Restart);
            if (error != null && error != "yönetici izni gerekiyor") Say(undoResult);
        }

        /// Gunluk disindakilerin hepsi; basarisizlar listeye eklenir. Gezgin yeniden baslamali mi
        bool UndoAllOpen(List<string> failed, ref bool denied, ref int done)
        {
            bool restart = false;
            PhoneHold(true);
            try
            {
                foreach (OpenChange o in ReadOpenChanges())
                {
                    string error = RunUndo(o);
                    if (error == null) { done++; restart |= o.Restart; continue; }
                    denied |= error == "yönetici izni gerekiyor";
                    failed.Add(o.Name + ": " + error);
                }
            }
            finally { PhoneHold(false); }
            return restart;
        }

        void AfterOpenUndo(bool restart)
        {
            Changed();
            Try(() => { ShowPathBack(); ShowShadowBack(); });
            if (sleepList != null) LoadSleep();
            if (shareList != null) LoadShares();
            if (certList != null) LoadCerts();
            if (guard != null) ShowGuard();
            AfterUndo();
            if (restart) RestartShell("Sağ tık menüsündeki ya da Gezgin'deki değişiklik, görev çubuğu yeniden başlayınca görünür. ");
        }

        /// Bir sey degisti: liste yeniden okunur, gunluk guncellenir (2.17)
        public void Changed()
        {
            openChanges = null;
            ShowHistory();
        }

        bool soon;
        /// Bir dugme ya da menu isini bitirince: yapilan/geri alinan, is bitince "Geri al" gunlugune islenir
        public void Soon()
        {
            if (soon || IsDisposed || !IsHandleCreated) return;
            soon = true;
            BeginInvoke(new Action(() => { soon = false; if (!IsDisposed) Changed(); }));
        }

        /// Penceredeki her dugmeye (sonradan eklenenler dahil) "is bitince gunlugu guncelle" baglar
        void WatchClicks(Control c)
        {
            if (c is Button) c.Click += delegate { Soon(); };
            foreach (Control x in c.Controls) WatchClicks(x);
            c.ControlAdded += (s, e) => WatchClicks(e.Control);
        }

        static string When(DateTime t) { return t == DateTime.MinValue ? "–" : t.ToString("dd.MM.yyyy HH:mm"); }

        static string JournalText(JournalEntry e)
        {
            if (e.Info) return e.Name + " — " + When(e.Time) + "\n" + e.New + "\nBu iş geri alınamaz; burada yalnızca kaydı durur.";
            return e.Name + "\nYapıldı: " + (e.Done == DateTime.MinValue ? "zamanı bilinmiyor (2.17'den önce)" : When(e.Done)) + " — Geri alındı: " + When(e.Time) + " ve denetlendi.\nŞimdiki (eski) hali: " + e.Old + ".";
        }

        /// Geri alinamayan isi gunluge yazar ve listeyi gunceller
        void Note(string name, string detail)
        {
            Journal.Note(name, detail);
            if (IsHandleCreated) ShowHistory();
        }

        string OpenChangeText(OpenChange o)
        {
            return o.Name + "\nŞu an: " + o.New + ". Geri alınca: " + o.Old + "." + (o.Admin && !IsAdmin ? " Yönetici izni ister." : "") +
                "\nGeri alınca program gerçekten eski haline döndü mü diye yeniden bakar ve sonucu buraya yazar.";
        }
    }
}
