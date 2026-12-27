// 2.30: sol menude "Telefon" > "Bağlantı ve ekran", "Telefondaki uygulamalar". Isler: TelefonUygulama.cs; baglanma ve ekran: Telefon.cs.
// Her is telefonu bulur, isini yapar ve adb'yi kapatir (PhoneJob): arka planda bir sey kalmaz.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public partial class MainForm
    {
        readonly Grid phoneFacts = new Grid(0, false, "Bilgi", 190, "Değer", 480);
        readonly Grid phoneApps = new Grid(0, false, "Uygulama", 260, "Durum", 110, "Sürüm", 130, "Boyut", -85, "Kurulum", 95, "Paket adı", 250);
        Button phoneRead, phoneShot, phoneSend, phonePhotos, phoneReboot, phoneCancel;
        Button appRead, appInstall, appRemove, appOff, appOn, appStart, appStop;
        Label phoneAppState;
        volatile bool phoneWait, phoneWorking;      // telefon araniyor ya da baglanti kapatiliyor; bir is suruyor
        bool phoneLong, phoneCancelled;
        List<PhoneFact> phoneFactList;
        List<PhoneApp> phoneAppList;
        string phoneListId, phoneListModel = "";    // liste hangi telefonun
        /// Testler: dosya secme penceresi acilmasin (true: APK)
        public static Func<bool, string[]> PhoneFilesAnswer;
        /// Ekran goruntuleri buraya
        public static string PhoneShots = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Telefon");

        void PhonePages()
        {
            phoneFacts.Empty = "Telefonu bağlayıp \"Telefonu oku\"ya bas.";
            phoneRead = Tool("Telefonu oku", ReadPhone);
            phoneShot = Tool("Ekran görüntüsü al", PhoneShot);
            phoneSend = Tool("Dosya gönder…", SendToPhone);
            phonePhotos = Tool("Fotoğrafları al…", PhonePhotos);
            phoneReboot = Tool("Yeniden başlat…", RebootPhone);
            phoneCancel = Tool("Kopyalamayı durdur", CancelPhoneCopy);
            AddTab(TabPhone, "Bağlantı ve ekran", phoneFacts, phoneRead, phoneOpen, phoneDark, phoneWifi, phoneRevive, phoneShot, phoneSend, phonePhotos, phoneReboot, phoneCancel);
            phoneState = StateOn(TabPhone);
            FlowLayoutPanel bar = (FlowLayoutPanel)phoneState.Parent;
            bar.Controls.Add(phonePick);
            bar.Controls.SetChildIndex(phonePick, 0);
            phoneState.Margin = new Padding(8, 5, 3, 4);
            phonePick.SelectedIndexChanged += delegate
            {
                if (phoneFilling) return;
                phoneLast = null;
                UsePhone(((PhoneChoice)phonePick.SelectedItem).Id);
            };

            phoneApps.Sections = new[] { new Section("Senin kurdukların", Tone.Good), new Section("Telefonla gelen uygulamalar", Tone.Idle), new Section("Devre dışı olanlar", Tone.Idle), new Section("Sistem parçaları: bilmiyorsan dokunma", Tone.Warn) };
            phoneApps.Fold(3);
            phoneApps.Empty = "Telefonu bağlayıp \"Uygulamaları oku\"ya bas.";
            phoneApps.Near("Durum");
            appRead = Tool("Uygulamaları oku", ReadPhone);
            appInstall = Tool("APK yükle…", InstallApk);
            appRemove = Tool("Telefondan kaldır…", () => RemovePhoneApp(phoneApps.Selected as PhoneApp));
            appOff = Tool("Devre dışı bırak", () => SwitchPhoneApp(phoneApps.Selected as PhoneApp, true));
            appOn = Tool("Tekrar aç", () => SwitchPhoneApp(phoneApps.Selected as PhoneApp, false));
            appStart = Tool("Telefonda çalıştır", () => PhoneAppJob(phoneApps.Selected as PhoneApp, "Açılıyor…", (p, a) => PhoneScreen.StartApp(p, a.Package), a => "✓ Telefonda açıldı"));
            appStop = Tool("Şimdi durdur", () => PhoneAppJob(phoneApps.Selected as PhoneApp, "Durduruluyor…", (p, a) => PhoneScreen.StopApp(p, a.Package), a => "✓ Durduruldu"));
            foreach (Button b in new[] { appOff, appOn, appStop }) b.AccessibleName = "Telefon uygulaması: " + b.Text;
            AddTab(TabPhoneApps, "Telefondaki uygulamalar", phoneApps, appRead, appInstall, appRemove, appOff, appOn, appStart, appStop);
            phoneAppState = StateOn(TabPhoneApps);
            phoneState.TextChanged += delegate { phoneAppState.Text = phoneState.Text; };
        }

        void CancelPhoneCopy() { phoneCancelled = true; phoneCancel.Enabled = false; PhoneScreen.Cancel(); }

        /// Dugmelerin ustunde durum yazisi
        Label StateOn(int tab)
        {
            FlowLayoutPanel bar = (FlowLayoutPanel)((TableLayoutPanel)details[tab].Parent).GetControlFromPosition(0, 2);
            Label l = new StateLabel { Text = " ", UseMnemonic = false, AutoSize = true, Margin = new Padding(3, 0, 3, 4) };
            bar.Controls.Add(l);
            bar.Controls.SetChildIndex(l, 0);
            bar.SetFlowBreak(l, true);
            return l;
        }

        // ---- Hangi telefon (2.32) ----
        class PhoneChoice { public string Id, Text; public override string ToString() { return Text; } }
        const string PhonePickId = "telefon-secili", ByCable = "kablo";
        readonly Combo phonePick = new Combo { Width = 270, AccessibleName = "Kullanılacak telefon", Margin = new Padding(3, 3, 3, 10) };
        bool phoneFilling;
        volatile string phoneWant;                  // secili kablosuz telefon; null: kabloda ne varsa
        volatile Phone phoneOther;                  // baska bir kayitli telefon seciliyken kabloda duran yeni telefon
        readonly HashSet<string> phoneIgnored = new HashSet<string>();
        Phone phoneLast;                            // en son baglanilan
        string phoneNewId;

        void SelectPhone(string id)
        {
            UsePhone(id);
            ShowPhoneWifi();
        }

        void UsePhone(string id)
        {
            phoneWant = id;
            Try(() => { if (Kept.Get(PhonePickId) != (id ?? ByCable)) { Kept.Drop(PhonePickId); Kept.Keep(PhonePickId, id ?? ByCable); } });
            if (phoneListId != null && phoneListId != id)
            {
                // Ekrandaki liste oteki telefonun: karismasin
                phoneListId = null;
                phoneFactList = null;
                phoneAppList = null;
                phoneFacts.Show(new List<ListViewItem>());
                phoneApps.Show(new List<ListViewItem>());
            }
            phoneWifi.Text = id != null ? "Kablosuzu kapat" : "Kablosuza geç";
            PhoneButtons();
            Describe();
        }

        /// Listeyi kayitlardan kurar; secili telefon artik kayitli degilse kabloya doner
        void ShowPhoneWifi()
        {
            List<Phone> saved = PhoneScreen.SavedAll();
            string chosen = Kept.Get(PhonePickId), id = chosen == null ? (saved.Count > 0 ? saved[0].Id : null) : saved.Any(p => p.Id == chosen) ? chosen : null;
            phoneFilling = true;
            phonePick.Items.Clear();
            phonePick.Items.Add(new PhoneChoice { Text = "Kablodaki telefon" });
            foreach (Phone p in saved) phonePick.Items.Add(new PhoneChoice { Id = p.Id, Text = p.Model + " (kablosuz, " + p.Serial.Split(':')[0] + ")" });
            phonePick.SelectedIndex = saved.FindIndex(p => p.Id == id) + 1;
            phoneFilling = false;
            phoneWant = id;
            phoneWifi.Text = id != null ? "Kablosuzu kapat" : "Kablosuza geç";
            PhoneButtons();
        }

        void PhoneButtons()
        {
            bool free = !phoneWait && !phoneWorking && !phoneReviving;
            phoneOpen.Enabled = phoneDark.Enabled = phoneWifi.Enabled = free && phoneWindow == null;
            phonePick.Enabled = free && phoneWindow == null;
            phoneRevive.Enabled = phoneReviving ? !phoneCame : free && PhoneScreen.CanRevive(phoneWindow != null ? phoneShown : phoneWant != null ? PhoneScreen.Saved(phoneWant) : phoneLast);
            phoneRead.Enabled = phoneShot.Enabled = phoneSend.Enabled = phonePhotos.Enabled = phoneReboot.Enabled = appRead.Enabled = appInstall.Enabled = free;
            phoneCancel.Enabled = phoneWorking && phoneLong && !phoneCancelled;
            AppButtons();
            ShowJobs();
        }

        void AppButtons()
        {
            PhoneApp a = phoneApps.Selected as PhoneApp;
            bool free = !phoneWait && !phoneWorking && !phoneReviving && a != null;
            appRemove.Enabled = free && a.User;
            appOff.Enabled = free && !a.Off && !a.Needed;
            appOn.Enabled = free && a.Off;
            appStart.Enabled = free && !a.Off && a.Familiar;
            appStop.Enabled = free && !a.Off && !a.Needed;
        }

        /// Telefonu bulur (pencere aciksa onunkini kullanir), isi arka planda yapar. work: durum yazisini dondurur
        void PhoneJob(string doing, bool longer, Func<Phone, string> work, Action done)
        {
            if (phoneWait || phoneWorking || phoneReviving) return;
            phoneWorking = true;
            phoneLong = longer;
            phoneCancelled = false;
            if (phoneWindow != null) { PhoneWork(phoneShown, doing, work, done); return; }
            PhoneBusy("Telefon aranıyor…");
            List<Phone> found = null;
            string wifiError = null;
            Background(() => { found = FindPhone(out wifiError); }, () =>
            {
                Phone pick = PickPhone(found, wifiError);
                if (pick == null) { phoneWorking = false; PhoneButtons(); return; }
                phoneWait = false;
                PhoneWork(pick, doing, work, done);
            });
        }

        void PhoneWork(Phone p, string doing, Func<Phone, string> work, Action done)
        {
            phoneState.Text = doing;
            PhoneButtons();
            string result = "Olmadı; yeniden dene.";
            Background(() => { result = work(p); }, () =>
            {
                done();
                phoneWorking = false;
                string said = phoneSaid ?? result;
                phoneSaid = null;
                if (phoneWindow == null) EndPhone(said);
                else { phoneState.Text = said; PhoneButtons(); PhoneFree(); }
                Describe();
            });
        }

        // ---- Bilgi ve liste ----
        void ReadPhone() { ReadPhone(null); }

        void ReadPhone(string after)
        {
            List<PhoneFact> facts = null;
            List<PhoneApp> apps = null;
            Phone who = null;
            PhoneJob("Telefon okunuyor…", false, p =>
            {
                who = p;
                facts = PhoneScreen.ReadFacts(p);
                apps = PhoneScreen.ReadApps(p);
                return facts == null || apps == null ? "Telefon tam okunamadı; yeniden dene." : after ?? "✓ Okundu: " + p.Model;
            }, () =>
            {
                if (facts != null) phoneFactList = facts;
                if (apps != null) { phoneAppList = apps; phoneListId = who.Id; phoneListModel = who.Model; }
                ShowPhoneFacts();
                ShowPhoneApps();
            });
        }

        void ShowPhoneFacts()
        {
            if (phoneFactList != null) phoneFacts.Show(phoneFactList.Select((x, i) => Grid.Row(x.Name, x, Cell(i, x.Name), x.Value)).ToList());
        }

        void ShowPhoneApps()
        {
            if (phoneAppList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (PhoneApp a in phoneAppList)
            {
                ListViewItem r = Grid.Row(a.Package, a, a.Label, new Badge(a.Off ? "Devre dışı" : "Açık", a.Off ? Tone.Idle : Tone.Good), a.Version == "" ? "–" : a.Version, Cell(a.Size, a.Size > 0 ? Amount(a.Size) : "–"),
                    Cell(a.User ? a.Installed.Ticks : 0, a.User && a.Installed != DateTime.MinValue ? a.Installed.ToString("dd.MM.yyyy") : "–"), a.Package);
                if (a.Off) r.BackColor = Off;
                rows.Add(Grid.In(a.Off ? 2 : a.User ? 0 : a.Familiar ? 1 : 3, r));
            }
            phoneApps.Show(rows);
            Describe();
        }

        string PhoneText()
        {
            PhoneFact f = phoneFacts.Selected as PhoneFact;
            if (f != null) return f.Name + ": " + f.Value;
            return "İlk kez: telefonda Ayarlar > Telefon hakkında > \"Yapı numarası\"na 7 kez dokun, Geliştirici seçenekleri'nde \"USB hata ayıklama\"yı aç, kabloyu tak ve çıkan soruya \"Her zaman izin ver\" de.\n" +
                "Kablosuz kullanmak için kablo takılıyken bir kez \"Kablosuza geç\"e bas; sonra kablo gerekmez (yalnızca ev ağında). \"Ekranı aç\" telefonu fare ve klavyeyle kullandırır. Birden çok telefon varsa aşağıdaki kutudan seç.";
        }

        string PhoneAppsText()
        {
            AppButtons();
            PhoneApp a = phoneApps.Selected as PhoneApp;
            if (phoneAppList == null) return "Telefondaki uygulamaları gösterir; istediğini kaldırır, devre dışı bırakır ya da bilgisayardaki bir APK dosyasını yükler.\nÖnce \"Bağlantı ve ekran\" sayfasında telefonu bağla.";
            if (a == null)
                return phoneListModel + ": " + phoneAppList.Count(x => x.User) + " uygulamayı sen kurmuşsun, " + phoneAppList.Count(x => x.Off) + " tanesi devre dışı, toplam " + phoneAppList.Count + " paket.\n" +
                    "Kendi kurduğun uygulama tamamen kaldırılır. Telefonla gelenler silinemez; \"Devre dışı bırak\" onları gizler ve çalıştırmaz, \"Tekrar aç\" aynen geri getirir. Satıra sağ tıklayınca başka seçenekler de çıkar.";
            return a.Label + (a.Version == "" ? "" : " " + a.Version) + " – " + a.Package + "\n" +
                (a.Needed ? "Telefonun çalışması ya da bilgisayara bağlanması için gerekli; buradan kapatılmaz."
                : a.Off ? "Devre dışı: çalışmaz, menüde görünmez. \"Tekrar aç\" ile geri gelir; verileri durur."
                : a.User ? "Bunu sen kurmuşsun. \"Telefondan kaldır…\" uygulamayı ve verilerini siler, geri alınamaz. Yalnızca denemek istersen \"Devre dışı bırak\" geri alınabilir."
                : a.Familiar ? "Telefonla gelen uygulama; silinemez ama devre dışı bırakılabilir. Verileri durur, \"Tekrar aç\" geri getirir."
                : "Menüde görünmeyen bir sistem parçası. Ne işe yaradığını bilmiyorsan dokunma; kapatınca başka bir özellik bozulabilir.");
        }

        void PhoneAppMenu(ContextMenuStrip m, PhoneApp a)
        {
            AppButtons();
            Item(m, "Telefonda çalıştır", appStart.Enabled, () => appStart.PerformClick());
            Item(m, "Şimdi durdur", appStop.Enabled, () => appStop.PerformClick());
            Item(m, a.Off ? "Tekrar aç" : "Devre dışı bırak", a.Off ? appOn.Enabled : appOff.Enabled, () => SwitchPhoneApp(a, !a.Off));
            Line(m);
            Item(m, "APK'sını bilgisayara kaydet…", appRead.Enabled, () => SavePhoneApk(a));
            Item(m, "Verilerini sil…", appRead.Enabled && !a.Needed && a.Familiar, () => ClearPhoneApp(a));
            Item(m, "Telefondan kaldır…", appRemove.Enabled, () => RemovePhoneApp(a));
            Line(m);
            Item(m, "Paket adını kopyala", true, () => Copy(a.Package));
        }

        // ---- Uygulama isleri ----
        /// Listedeki uygulamayla bir is. work: null ya da sebep; good: olunca durum yazisi (liste de burada guncellenir)
        void PhoneAppJob(PhoneApp a, string doing, Func<Phone, PhoneApp, string> work, Func<PhoneApp, string> good)
        {
            if (a == null) return;
            string error = null;
            bool ran = false;
            PhoneJob(doing, false, p =>
            {
                error = p.Id != phoneListId ? "Liste başka bir telefonun. \"Uygulamaları oku\"ya bas." : work(p, a);
                ran = true;
                return error == null ? " " : "Olmadı: " + a.Label;
            }, () =>
            {
                if (ran && error == null) PhoneSays(good(a));
                ShowPhoneApps();
                if (error != null) Say(a.Label + ":\n" + error);
            });
        }

        string phoneSaid;       // isin "done" adiminda secilen sonuc yazisi
        void PhoneSays(string text) { phoneSaid = text; }

        void SwitchPhoneApp(PhoneApp a, bool off)
        {
            if (a == null || a.Off == off || off && a.Needed) return;
            if (off && !Ask(a.Label + " telefonda devre dışı bırakılsın mı?\n\nÇalışmaz ve menüde görünmez; silinmez, verileri durur. \"Tekrar aç\" ya da \"Geri al\" sayfası geri getirir." +
                (!a.Familiar ? "\n\nDikkat: bu bir sistem parçası (" + a.Package + "). Ne işe yaradığını bilmiyorsan Hayır de; başka bir özellik bozulabilir." : ""))) return;
            PhoneAppJob(a, off ? "Devre dışı bırakılıyor…" : "Açılıyor…", (p, x) => PhoneScreen.SetApp(p, x.Package, x.Label, x.Off, off), x => { x.Off = off; return off ? "✓ Devre dışı bırakıldı" : "✓ Yeniden açıldı"; });
        }

        /// "Geri al" icin
        string PhoneAppBack(string id, string pkg, bool off)
        {
            string error = PhoneBack(id, () => PhoneScreen.RestoreApp(id, pkg));
            PhoneApp a = error != null || id != phoneListId || phoneAppList == null ? null : phoneAppList.Find(x => x.Package == pkg);
            if (a != null) { a.Off = off; ShowPhoneApps(); }
            return error;
        }

        void RemovePhoneApp(PhoneApp a)
        {
            if (a == null || !a.User) return;
            if (!Ask(a.Label + " telefondan kaldırılsın mı?\n\nUygulama ve içindeki veriler silinir; geri alınamaz. Yeniden kurmak istersen önce sağ tıklayıp \"APK'sını bilgisayara kaydet…\" diyebilirsin.")) return;
            PhoneAppJob(a, "Kaldırılıyor…", (p, x) => PhoneScreen.Uninstall(p, x.Package), x =>
            {
                phoneAppList.Remove(x);
                Note("Telefondan uygulama kaldırıldı › " + x.Label, x.Package + (x.Version == "" ? "" : " " + x.Version) + "; geri getirmek için yeniden kurmak gerekir.");
                return "✓ Kaldırıldı: " + x.Label;
            });
        }

        void ClearPhoneApp(PhoneApp a)
        {
            if (a == null || a.Needed || !Ask(a.Label + " uygulamasının telefondaki bütün verileri silinsin mi?\n\nHesabı, ayarları ve kayıtları gider; uygulama yeni kurulmuş gibi olur. Geri alınamaz.")) return;
            PhoneAppJob(a, "Veriler siliniyor…", (p, x) => PhoneScreen.ClearApp(p, x.Package), x => { Note("Telefonda uygulama verileri silindi › " + x.Label, x.Package); return "✓ Verileri silindi"; });
        }

        void SavePhoneApk(PhoneApp a)
        {
            string folder = ChooseFolder(a.Label + " APK'sı nereye kaydedilsin?"), made = null;
            if (folder == null) return;
            PhoneAppJob(a, "Kaydediliyor…", (p, x) => PhoneScreen.SaveApk(p, x, folder, out made), x => { PhoneShow(made); return "✓ Kaydedildi"; });
        }

        void PhoneShow(string path) { if (Launch != null) Launch("explorer.exe", path); else ShowInExplorer(path); }

        string[] PhoneFilesPick(bool apk)
        {
            if (PhoneFilesAnswer != null) return PhoneFilesAnswer(apk);
            using (OpenFileDialog d = new OpenFileDialog { Title = apk ? "Telefona yüklenecek APK dosyasını seç" : "Telefona gönderilecek dosyaları seç", Filter = apk ? "Android uygulaması (*.apk)|*.apk" : "Bütün dosyalar|*.*", Multiselect = true, CheckFileExists = true })
                return d.ShowDialog(this) == DialogResult.OK ? d.FileNames : null;
        }

        void InstallApk()
        {
            string[] files = PhoneFilesPick(true);
            if (files == null || files.Length == 0) return;
            if (!Ask("Telefona yüklensin mi?\n\n" + string.Join("\n", files.Take(12).Select(Path.GetFileName)) + "\n\nYalnızca güvendiğin yerden indirdiğin APK'yı yükle; Play Store'un denetiminden geçmez. Uygulama telefonda varsa üstüne yüklenir, verileri kalır.")) return;
            List<string> bad = new List<string>(), good = new List<string>();
            PhoneJob("Yükleniyor…", false, p =>
            {
                for (int i = 0; i < files.Length; i++)
                {
                    PhoneTell("Yükleniyor " + (i + 1) + " / " + files.Length + "…");
                    string error = PhoneScreen.Install(p, files[i]);
                    if (error == null) good.Add(Path.GetFileName(files[i])); else bad.Add(Path.GetFileName(files[i]) + ": " + error);
                }
                return " ";
            }, () =>
            {
                foreach (string g in good) Note("Telefona uygulama yüklendi › " + g, "Kaldırmak için: Telefon > Telefondaki uygulamalar.");
                string text = bad.Count == 0 ? "✓ Yüklendi: " + good.Count + " uygulama" : good.Count + " yüklendi, " + bad.Count + " yüklenemedi";
                phoneReread = good.Count > 0 ? text : null;
                PhoneSays(text);
                if (bad.Count > 0) Say("Yüklenemedi:\n\n" + string.Join("\n\n", bad.ToArray()));
            });
        }
        string phoneReread;     // yukleme bitti: baglanti bosalinca liste yeniden okunur

        // ---- Dosya, goruntu, yeniden baslatma ----
        void PhoneShot()
        {
            string error = null, made = null;
            PhoneJob("Ekran görüntüsü alınıyor…", false, p => { error = PhoneScreen.Shot(p, PhoneShots, out made); return error == null ? "✓ Resimler\\Telefon klasörüne kaydedildi" : "Ekran görüntüsü alınamadı."; },
                () => { if (error != null) Say(error); else if (made != null) PhoneShow(made); });
        }

        void SendToPhone()
        {
            string[] files = PhoneFilesPick(false);
            if (files == null || files.Length == 0) return;
            List<string> there = null;
            PhoneJob("Bakılıyor…", false, p => { there = PhoneScreen.Existing(p, files); return " "; }, () =>
            {
                if (there == null) return;
                string[] go = files;
                if (there.Count > 0 && !Ask("Telefonun Download klasöründe aynı adlı dosya var:\n\n" + string.Join("\n", there.Take(12).ToArray()) + "\n\nÜstlerine yazılsın mı? Hayır dersen yalnızca ötekiler gönderilir.")) go = files.Where(f => !there.Contains(Path.GetFileName(f))).ToArray();
                if (go.Length > 0) phoneNext = () => SendNow(go);
            });
        }
        Action phoneNext;       // baglanti bosalinca yapilacak ikinci adim

        void SendNow(string[] files)
        {
            List<string> bad = new List<string>();
            int good = 0;
            PhoneJob("Gönderiliyor…", true, p =>
            {
                for (int i = 0; i < files.Length && !phoneCancelled; i++)
                {
                    PhoneTell("Gönderiliyor " + (i + 1) + " / " + files.Length + "…");
                    string error = PhoneScreen.Send(p, files[i]);
                    if (error == null) good++; else if (!phoneCancelled) bad.Add(Path.GetFileName(files[i]) + ": " + error);
                }
                return phoneCancelled ? "Durduruldu; " + good + " dosya gönderildi" : bad.Count == 0 ? "✓ " + good + " dosya Download klasöründe" : good + " gönderildi, " + bad.Count + " gönderilemedi";
            }, () => { if (bad.Count > 0) Say("Gönderilemedi:\n\n" + string.Join("\n\n", bad.Take(8).ToArray())); });
        }

        void PhonePhotos()
        {
            string folder = ChooseFolder("Telefondaki fotoğraf ve videolar nereye kopyalansın?"), error = null, made = null;
            if (folder == null) return;
            PhoneFact size = phoneFactList == null ? null : phoneFactList.Find(x => x.Name == PhoneScreen.PhotoFact);
            if (!Ask("Telefonun kamera klasörü (DCIM) şuraya kopyalansın mı?\n" + folder + (size == null ? "" : "\n\nBoyutu: " + size.Value) + "\n\nTelefondakiler silinmez. Çok fotoğraf varsa uzun sürebilir; \"Kopyalamayı durdur\" ile kesebilirsin.")) return;
            PhoneJob("Kopyalanıyor…", true, p =>
            {
                error = PhoneScreen.GetPhotos(p, folder, out made);
                return phoneCancelled ? "Durduruldu; kopyalananlar klasörde" : error == null ? "✓ Fotoğraflar kopyalandı" : "Kopyalanamadı.";
            }, () => { if (error != null && !phoneCancelled) Say(error); else if (made != null && (Launch != null || Directory.Exists(made))) PhoneShow(made); });
        }

        void RebootPhone()
        {
            if (!Ask("Telefon yeniden başlatılsın mı?\n\nKaydedilmemiş işler kaybolur." + (phoneWant != null ? " Kablosuz bağlantı kapanır; yeniden açmak için kabloyu bir kez takıp \"Ekranı aç\"a basman gerekir." : "") + " Telefonun ekranında görüntü sorunu varsa kilidini açman zor olabilir.")) return;
            PhoneJob("Yeniden başlatılıyor…", false, p => { PhoneScreen.Reboot(p); return "✓ Telefon yeniden başlıyor"; }, () => { });
        }

        /// Baglanti bosaldi: bekleyen ikinci adim
        void PhoneFree()
        {
            Action next = phoneNext;
            string again = phoneReread;
            phoneNext = null;
            phoneReread = null;
            if (phoneQuit) return;
            if (next != null) next();
            else if (again != null) ReadPhone(again);
        }
    }
}
