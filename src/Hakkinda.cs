// "Hakkında" penceresi. Program her geliştirildiğinde burası da güncellenir: Surum, Tarih ve GecmisPage().
// (App.cs içindeki AssemblyVersion ve DERLE.bat içindeki dosya adı da aynı sürüme getirilir.)
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class AboutForm : Form
    {
        const string Program = "Arka Plan Bekçisi";
        public const string Surum = "2.43";
        const string Tarih = "28.12.2026";
        const string Gelistiren = "Mehmet Işık";
        const string Kodlayan = "Claude (Anthropic'in yapay zekâ asistanı)";

        static AboutForm current;
        public static AboutForm Current { get { return current; } }

        readonly Font normal = new Font("Segoe UI", 9.5f), bold = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            heading = new Font("Segoe UI", 11f, FontStyle.Bold), title = new Font("Segoe UI", 15f, FontStyle.Bold);
        readonly Bitmap picture = LoadPicture();
        static Bitmap LoadPicture() { using (Icon i = MainForm.LoadIcon(128)) return i.ToBitmap(); }

        // Zaten açıksa öne getirir. Ana pencereyi kilitlemez; ana pencere gizlenince kapanır.
        public static void Open(Form owner)
        {
            if (current != null) { current.Activate(); return; }
            current = new AboutForm(owner);
            current.Show(owner);
        }

        AboutForm(Form owner)
        {
            SuspendLayout();
            Text = "Hakkında — " + Program;
            Font = new Font("Segoe UI", 9f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(780, 580);
            MinimumSize = new Size(600, 420);
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;

            PictureBox pic = new PictureBox { Image = picture, SizeMode = PictureBoxSizeMode.Zoom };
            pic.SetBounds(14, 12, 64, 64);
            Controls.Add(pic);
            AddLabel(Program, title, false, 90, 8, 670, 30);
            AddLabel("Sürüm " + Surum + " · " + Tarih, normal, true, 92, 38, 670, 20);
            AddLabel(Gelistiren + " için Claude ile birlikte geliştirildi", normal, false, 92, 58, 670, 20);

            Pages tabs = new Pages(160);
            tabs.SetBounds(12, 88, 756, 440);
            tabs.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(tabs);
            ProgramPage(AddPage(tabs, "Ne işe yarar?"));
            KullanimPage(AddPage(tabs, "Nasıl kullanılır?"));
            NasilPage(AddPage(tabs, "Nasıl yapıldı"));
            EmekPage(AddPage(tabs, "Emeği geçenler"));
            GecmisPage(AddPage(tabs, "Sürüm geçmişi"));
            GelistirmePage(AddPage(tabs, "Geliştirme"));
            foreach (Page p in tabs.TabPages) ((RichTextBox)p.Controls[0]).Select(0, 0);

            Button source = new FlatTool { AutoSize = false, Text = "Kılavuz ve kaynak kodu kaydet…" };
            source.SetBounds(12, 538, 250, 32);
            source.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            source.Click += delegate { SaveSource(); };
            Controls.Add(source);

            Button close = new FlatTool { AutoSize = false, Text = "Kapat" };
            close.SetBounds(668, 538, 100, 32);
            close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close; // Esc ile de kapanır
            ActiveControl = close;

            EventHandler ownerHidden = delegate { if (!owner.Visible) Close(); };
            owner.VisibleChanged += ownerHidden;
            FormClosed += delegate { owner.VisibleChanged -= ownerHidden; current = null; };
            Theme.Attach(this);
            ResumeLayout(false);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing) return;
            picture.Dispose(); normal.Dispose(); bold.Dispose(); heading.Dispose(); title.Dispose();
        }

        void SaveSource()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog { Description = "Kılavuz ve kaynak kodu nereye kaydedilsin?" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string dir = ExportSource(d.SelectedPath);
                    Process.Start("explorer.exe", "\"" + dir + "\"");
                }
                catch (Exception e)
                {
                    if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                    MessageBox.Show(this, "Kaydedilemedi:\n" + e.Message, Program, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        /// DERLE.bat kaynak dosyalarini exe'ye gomer; burada ayni klasor duzeniyle disari yazilir
        public static string ExportSource(string parent)
        {
            string dir = Path.Combine(parent, "ArkaPlanBekcisi-" + Surum + "-kaynak");
            if (Directory.Exists(dir)) throw new IOException("Bu klasör zaten var: " + dir);
            Assembly a = typeof(AboutForm).Assembly;
            foreach (string name in a.GetManifestResourceNames())
            {
                string file = Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using (Stream s = a.GetManifestResourceStream(name))
                using (FileStream f = File.Create(file)) s.CopyTo(f);
            }
            return dir;
        }

        public static string Guide()
        {
            using (StreamReader r = new StreamReader(typeof(AboutForm).Assembly.GetManifestResourceStream("AGENTS.md"), Encoding.UTF8)) return r.ReadToEnd();
        }

        void GelistirmePage(RichTextBox r)
        {
            Head(r, "Programı ileride geliştirmek");
            Para(r, "Programın kaynak kodu ve geliştirme kılavuzu bu exe'nin içindedir. Başka bir yapay zekâyla devam etmek için:");
            Steps(r,
                "Aşağıdaki \"Kılavuz ve kaynak kodu kaydet…\" düğmesine basın, bir klasör seçin.",
                "Çıkan klasörü yapay zekâya açın ya da içindeki dosyaları ona verin.",
                "Şöyle yazın: \"Önce AGENTS.md dosyasını oku. Sonra şunu yapmanı istiyorum: …\"");
            Para(r, "Derlemek için ek program gerekmez; klasördeki DERLE.bat yeni exe'yi Program klasörüne çıkarır.");
            Head(r, "Kılavuzun tamamı");
            Para(r, Guide().Replace("\r\n", "\n"));
        }

        void ProgramPage(RichTextBox r)
        {
            Para(r, "Arka Plan Bekçisi, bilgisayarını neyin zorladığını ve Microsoft dışında nelerin arka planda çalıştığını tek pencerede gösterir; " +
                    "gereksiz olanları kapatmanı sağlar.");
            Head(r, "Sol menü");
            Para(r, "Solda konular durur. Birine tıklayınca o konunun sayfaları sağda, üstte düğme olarak çıkar. Aradığın sayfanın yerini bilmiyorsan arama kutusuna adını yaz (ör. \"kamera\"), Enter'a bas.");
            Pair(r, "Durum", "Bugün (bakman gerekenler tek listede), Oyun modu, Neden yavaşladı?");
            Pair(r, "Programlar", "Çalışan ve kurulu programlar, program ve Windows güncellemeleri");
            Pair(r, "Açılış ve arka plan", "kendiliğinden çalışan her şey: açılışta başlayanlar, görevler, servisler; açılış süresi");
            Pair(r, "Hafiflet", "Windows'un gereksiz özelliklerini kapatır ve tek tuşla geri açar");
            Pair(r, "Araçlar", "tek tıkla bir kez çalışan kolaylık, hız ve sorun giderme araçları");
            Pair(r, "Ağ", "interneti kim kullanıyor, bağlantılar ve portlar, ağ trafiği, ağdaki cihazlar, internet kesintileri, paylaşılan klasörler");
            Pair(r, "Uzak bilgisayar", "yanındaki bilgisayarı izle: programları, durumu, ağ akışı ve disk etkinliği");
            Pair(r, "Telefon", "Android telefonun ekranını bilgisayarda kullan, uygulamalarını yönet, dosya aktar");
            Pair(r, "Güvenlik", "yeni ve şüpheli kayıtlar, güvenlik denetimi, şüpheli etkinlik, Ne değişti, virüs bulguları, tarayıcı nöbeti ve eklentiler");
            Pair(r, "Gizlilik ve erişim", "şifrelerinin durduğu yerler, kamera ve mikrofon, uzaktan erişim, hesaplar, USB geçmişi, sertifikalar, hosts dosyası");
            Pair(r, "Bilgisayarım", "cihaz özellikleri, sürücüler, mavi ekran, uygulama çökmeleri, uyku ve uyanma");
            Pair(r, "Diskler", "sağlığı, neyin yer kapladığı ve hangi programın hangi dosyayı okuyup yazdığı");
            Pair(r, "Geri al", "yaptığın her değişikliği eski haline döndürür");
            Head(r, "Ne zaman \"zorluyor\" der?");
            Items(r,
                "İşlemci: son 30 saniyenin ortalaması %" + Sampler.CpuLimit + " ya da üstüyse. Kısa sıçramalar sayılmaz.",
                "Bellek: istediği bellek, toplam belleğin %" + Sampler.MemoryLimit * 100 + "'u ya da üstüyse.",
                "Disk: son 30 saniyede saniyede ortalama 10 MB'tan fazla okuyup yazıyorsa.");
            Head(r, "Güvenlik");
            Items(r,
                "Kendiliğinden hiçbir şey silinmez. Silen ya da kaldıran işler (geçici dosyalar, program kaldırma) önce ne olacağını söyleyip sorar.",
                "Antivirüs ve Windows'un kendi servisleri buradan değiştirilemez. Sürücü yalnızca sen \"Yedekle ve kur\" dersen değişir; BIOS, disk, yonga seti ve ekran kartı için yalnızca bilgi verilir.",
                "Çarpıya basıp \"Saatin yanına küçült\" dersen ölçüm durur, yalnızca yarım saatte bir kısa bir denetim yapılır. \"Kapat\" dersen tamamen kapanır.",
                "Kendiliğinden internete hiçbir şey gönderilmez. Yalnızca Araçlar > Ağ > \"Bağlantıyı dene\"ye basınca modeme ve 1.1.1.1'e ping gider, \"Uzak durum\"da \"İnternet ping'ini başlat\"a basınca izlenen bilgisayardan 1.1.1.1'e ping gider (bağlıyken modeme kendiliğinden); \"Ağı tara\"ya basınca yalnızca evindeki ağa (cihazlara ve modeme) soru gider; \"İnternet kesintileri\"nde yalnızca sen \"Kaydı başlat\" dersen, durdurana kadar 5 saniyede bir modeme ve 1.1.1.1'e ping gider.",
                "Ağ trafiği yalnızca \"İzlemeyi başlat\"a basınca izlenir; yakalanan içerik yalnızca bellekte durur. Diske yalnızca sen \"Wireshark dosyası kaydet\" dersen yazılır.",
                "Disk etkinliği de yalnızca \"İzlemeyi başlat\"a basınca izlenir; dosyaların içine bakılmaz, yalnızca adı, boyutu ve programı görülür ve yalnızca bellekte durur.",
                "Uzak izleme yalnızca evindeki ağda çalışır (internetten bağlanılamaz) ve yalnızca izler: öbür bilgisayara komut gönderilmez, orada hiçbir şey değiştirilemez. Bağlantı eşleşme koduyla kurulur ve şifrelidir; kod bu bilgisayarda Windows'un korumasıyla saklanır.",
                "Cihaz üreticileri programın içindeki listeden bulunur; internete sorulmaz. Kurulu programlar, hosts dosyası ve disk sağlığı sayfaları yalnızca okur.",
                "Sürücüler sayfasında yalnızca \"Yeni sürüm ara\"ya basınca aygıtın model kodu Microsoft'un sürücü kataloğuna sorulur (seri numarası gönderilmez); \"Katalogda ara\" aynı kodu tarayıcıda açar; \"İnternette ara\" tarayıcıda aygıtın ya da bilgisayarın modelini Google'da aratır.",
                "Güncellemeler yalnızca \"Denetle\"ye basınca winget ile Microsoft'un program deposuna sorulur; kurulu program bilgisi gönderilmez, yalnızca güncel sürümler indirilir.",
                "Format yedeğinde Wi-Fi şifreleri düz yazıyla durur (formattan sonra lazım olsun diye). Yedeği kimseyle paylaşma; işin bitince silebilirsin.",
                "Sağlık raporu bilgisayarın adını, kullanıcı adını, seri numarasını, ürün anahtarını ve MAC adreslerini yazmaz; göndermeden önce okuyabilirsin.",
                "\"Hızları ölç\"e basınca modeme, 1.1.1.1'e, 8.8.8.8'e ve 9.9.9.9'a yalnızca bilinen site adları (google, wikipedia gibi) sorulur; bu bilgisayarla ilgili bir şey gönderilmez.",
                "Kamera ve mikrofon, USB geçmişi, Uyku ve Windows güncellemeleri sayfaları yalnızca okur. Kısayol ve klasörler silinmez, sorulduktan sonra Geri Dönüşüm Kutusu'na taşınır.",
                "Virüs bulguları, Kullanıcı hesapları ve Sertifikalar sayfaları yalnızca okur (sertifikayı sen kaldırmadıkça). Kapattığın paylaşım, kaldırdığın sertifika, PATH ve geri yükleme alanının asıl hali saklanır, aynen geri gelir.",
                "Gizlilik izleri silinmeden önce sayıları gösterilip sorulur; bu silme geri alınamaz. \"Tehdit hakkında\" yalnızca tehdidin adıyla Microsoft'un sayfasını açar.");
        }

        void KullanimPage(RichTextBox r)
        {
            Head(r, "Sistemi ne zorluyor?");
            Steps(r,
                "\"Çalışan programlar\" sekmesinde yarım dakika bekle.",
                "Renkli satırlar sistemi zorlayanlardır. Sıralamak için sütun başlığına tıkla.",
                "Satırı seçince altta ne olduğu ve onu neyin başlattığı yazar.",
                "\"Programı kapat\" onu şimdilik kapatır. Yeniden başlıyorsa, başlatan kaydı öteki sekmelerden kapat.");
            Head(r, "Arkada bir şey açık mı kaldı?");
            Para(r, "Başlattığın izleme, bağlantı ve taramalar sen durdurana kadar sürer; başka sayfaya geçsen de üstteki \"Çalışıyor:\" satırında adı ve süresi yazar. Ada tıkla: sayfası açılır. Yanındaki \"✕\" düğmesi: durdurur. Satır yoksa çalışan bir şey yoktur. Tarayıcı nöbeti orada yazmaz; o, Bekçi kapalıyken de geçerli bir Windows ayarıdır.");
            Head(r, "Açılışta başlamasını engellemek");
            Steps(r,
                "\"Açılış ve arka plan\" > \"Açılışta başlayanlar\"da programı seç.",
                "\"Açılışta başlamasın\"a bas. Programı istediğin zaman elle açabilirsin.");
            Head(r, "İnterneti kim kullanıyor?");
            Steps(r,
                "\"Yönetici olarak aç\"a bas; Windows program başına hızı yalnızca yöneticiye gösterir.",
                "\"Ağ\" > \"Ağ akışı\"nı aç. Mavi satırlar o anda interneti belirgin kullananlardır (saniyede 50 KB ve üstü).",
                "İndirilen ve yüklenen miktarlar yalnızca bu sekme açıkken sayılır.");
            Para(r, "Yönetici olmadan da toplam hız, bağlantılar ve portlar görünür. Alttaki liste seçtiğin programın bağlantılarını gösterir; seçim yoksa hepsini.");
            Pair(r, "Karşı port", "bağlandığı hizmetin kapı numarası; \"Ne için\" sütunu yaygın anlamını yazar, kesin bilgi değildir");
            Pair(r, "Dinliyor", "program bağlantı bekliyor; kimin ulaşabildiği \"Erişim\" sütununda yazar");
            Pair(r, "Dinliyor (yalnızca bu bilgisayar)", "dışarıdan ulaşılamaz");
            Head(r, "Windows'u hafifletmek");
            Steps(r,
                "\"Hafiflet\" sekmesinde bir satır seç; altta ne işe yaradığı ve kapatınca ne kaybedeceğin yazar.",
                "\"Devre dışı bırak\"a bas. Hepsini tek tek seçmek istemiyorsan \"Önerilenleri kapat\"ı kullan.",
                "Sık değiştirdiklerine sağ tıkla, \"Favorilere ekle\"yi seç. \"Favorileri durdur\" ve \"Favorileri başlat\" hepsini birlikte değiştirir; başlatmak yalnızca bu programla durdurduklarını açar.",
                "\"Tekrar aç\" o ayarı, \"Hepsini eski haline getir\" kapattıklarının tümünü ilk haline döndürür.");
            Items(r,
                "Hiçbir uygulama kaldırılmaz, hiçbir Windows dosyası değişmez.",
                "Antivirüs, güvenlik duvarı ve Windows güncellemeleri bilerek burada yoktur; kapatmak bilgisayarı korumasız bırakır.");
            Items(r, "Windows güncellemesi kapattığın bir ayarı geri açarsa program açılışta sorar; satırında \"Yeniden açılmış\" yazar.");
            Head(r, "Tarayıcı eklentileri");
            Steps(r,
                "\"Güvenlik\" > \"Eklentiler\"de Gücü \"Yüksek\" olanlardan başla: bunlar açık oturumlarını okuyabilir.",
                "Tanımadığın ya da kullanmadığın eklentiyi \"Devre dışı bırak\". Eklenti silinmez, yönetici izni gerekir.",
                "Tarayıcıyı kapatıp aç. \"Tekrar aç\" engeli kaldırır.");
            Items(r, "Chrome, Edge ve Brave eklentileri kapatılabilir; Firefox, Opera, Vivaldi ve Yandex eklentileri yalnızca gösterilir.", "Tarayıcı ayarlarında \"kuruluşunuz yönetiyor\" yazması normaldir.");
            Head(r, "Güvenlik sekmesi");
            Steps(r,
                "İlk açılışta var olan kayıtlar başlangıç listesi olur. Sonradan eklenen ya da değişen her kayıt burada görünür.",
                "Tanıdığın kayıtta \"Bunu tanıyorum\"a bas; \"Tanıdıklarım\" bölümüne geçer. Değişirse yeniden gösterilir. Fikrini değiştirirsen \"Artık tanımıyorum\"a bas.",
                "Tanımadığında \"Çalışmasını engelle\"ye bas ve araştır. Bu, kaydı silmez ve o an çalışan programı kapatmaz.",
                "\"Uyarıyı aç\" dersen yeni kayıt eklendiğinde sana sorulur.");
            Items(r,
                "Şüpheli sayılanlar: imzası olmayan, geçici klasörden çalışan, gizli ya da kodlanmış komut kullanan, Windows dosyası gibi adlandırılmış kayıtlar.",
                "Şüpheli, zararlı demek değildir; küçük ve ev yapımı programların çoğunun imzası yoktur.",
                "Bu sekme antivirüsün yerini tutmaz. Bir kez çalışıp kendini silen zararlı yazılımı göstermez.");
            Head(r, "Saatin yanında çalıştırmak");
            Items(r,
                "Küçültme düğmesi (_) pencereyi görev çubuğunda bırakır. Çarpıya basıp \"Saatin yanına küçült\" dersen görev çubuğundan kalkar, saatin yanında simge olur. Göremezsen oradaki yukarı oka (^) bas; simgeyi sürükleyip dışarı çıkarabilirsin.",
                "Simgeye tıklayınca pencere geri gelir; sağ tıklayınca \"Şimdi denetle\" ve \"Programı kapat\" çıkar.",
                "Yarım saatte bir denetler; yeni ya da değişmiş bir kayıt varsa bildirim gösterir. Tarayıcı nöbetinin bildirimi için program yönetici olarak açılmış olmalı.",
                "Üstteki \"Windows açılınca başlasın\" kutusunu işaretlersen oturum açılınca pencere açmadan saatin yanında başlar. İşareti kaldırınca kaydı da silinir.",
                "Pencereyi kapatırken küçültmek mi kapatmak mı istediğin sorulur.");
            Head(r, "Saatin yanındaki gizli simgeler (Windows 11)");
            Steps(r,
                "\"Araçlar\" sekmesinde \"Hepsini göster\"e bas.",
                "Yeni program kurunca onu bir kez aç, sonra düğmeye yeniden bas; Windows yeni simgeleri gizli başlatır.",
                "\"Eski haline getir\" yalnızca buradan açılan simgeleri yeniden gizler.");
            Head(r, "Araçlar sekmesindeki öteki kolaylıklar");
            Items(r,
                "\"Aç\" kolaylığı açar, aynı düğme \"Kapat\"a dönüşür ve Windows'u ilk haline getirir.",
                "Klasik sağ tık menüsü için görev çubuğunun yeniden başlaması gerekir; program sorar.",
                "Ayar Windows'ta zaten öyleyse \"(Windows'ta zaten böyleydi)\" yazar; \"Araçları eski haline getir\" ona dokunmaz.",
                "Hazırda bekletme ve tam kapanma yönetici izni ister.",
                "Uzantılar açık klasörde hemen görünmezse F5'e bas.",
                "Geçici dosya ve yazıcı kuyruğu temizliği geri alınamaz; bu yüzden önce ne silineceğini söyleyip sorar.");
            Head(r, "Mavi ekranın sebebini bulmak");
            Steps(r,
                "\"Bilgisayarım\" > \"Mavi ekran\"ı aç; kayıtlar en yeniden eskiye sıralanır.",
                "Bir satır seç: hata kodunun anlamı ve ne yapabileceğin altta yazar.",
                "\"Sebep olabilecek\" sütunu Minidump dosyasından bulunur; dosyayı okumak için \"Yönetici olarak aç\"a bas.");
            Items(r,
                "\"Beklenmedik kapanma\" mavi ekran değildir: elektrik kesilmiş, güç düğmesine basılı tutulmuş ya da bilgisayar donmuştur.",
                "Sürücü adı bir tahmindir (BlueScreenView gibi): \"ntoskrnl.exe\" yazıyorsa asıl sebep başka bir sürücü ya da bellek olabilir.");
            Head(r, "Ağdaki cihazlar");
            Steps(r,
                "\"Ağı tara\"ya bas; birkaç saniye sürer.",
                "Tanıdığın cihazı seçip \"Ad ver…\"e bas (ör. \"Annemin telefonu\"). Ad MAC adresine bağlanır; IP değişse de kalır.",
                "Sonraki taramalarda ilk kez görülen cihaz \"Yeni\" bölümünde çıkar. Tanımıyorsan modemin Wi-Fi şifresini değiştir.");
            Items(r, "Telefonlar uykudayken görünmeyebilir. Bazı telefonlar her ağa rastgele bir MAC adresiyle bağlanır; \"Ne olabilir\" sütunu bunu yazar.");
            Head(r, "Bağlantılar ve ağ trafiği");
            Items(r,
                "\"Bağlantılar\"daki \"Erişim\" sütunu dinlenen adrese ve Windows Güvenlik Duvarı kurallarına bakar. \"Dışarıya açık\" ve \"Ev ağına açık\" olanlara ağındaki cihazlar bağlanabilir; \"Duvar engelliyor\" yazana bağlanamaz.",
                "\"Dışarıya kapat\" yalnızca seçtiğin programa ağdan gelen bağlantıları engeller; internete çıkışına dokunmaz. Güvenlik duvarına tek bir kural ekler, \"Engeli kaldır\" ya da \"Geri al\" o kuralı siler. Yönetici izni ister. Program güncellenince başka klasöre taşınırsa yeniden kapatman gerekir.",
                "\"Bağlantılar\" iki saniyede bir yenilenir: yeni bağlantılar mavi, kapananlar kırmızı görünür. \"Yenilemeyi durdur\" listeyi dondurur.",
                "\"Bağlantıyı kes\" programı kapatmaz; çoğu program yeniden bağlanır. Yönetici izni ister, yalnızca IPv4.",
                "\"Ağ trafiği\" yönetici ister: \"İzlemeyi başlat\"a bas, bir konuşma seç, içeriği altta görünür. Şifreli (HTTPS) bağlantıların yalnızca site adı okunur.",
                "Yalnızca gelen paketler görünmüyorsa Windows Güvenlik Duvarı bu programa izin vermiyordur; izleme yine giden paketleri gösterir.");
            Head(r, "Program kaldırmak");
            Steps(r,
                "\"Programlar\" > \"Kurulu programlar\"ı aç. Son 30 günde kurulanlar üstte ayrıca gösterilir.",
                "Tanımadığın programın yayıncısına ve kurulum tarihine bak; kendiliğinden gelmiş olabilir.",
                "\"Kaldır…\" sorduktan sonra programın kendi kaldırıcısını açar; adımları oradan sen onaylarsın. Bitince \"Yenile\"ye bas.");
            Head(r, "Bilgisayar neden yavaş açılıyor?");
            Steps(r,
                "\"Yönetici olarak aç\"a bas; Windows açılış sürelerini yalnızca yöneticiye gösterir.",
                "\"Açılış ve arka plan\" > \"Açılış süresi\"ni aç. Üstte açılışı yavaşlatan programlar, servisler ve sürücüler çıkar.",
                "Gerekmeyen programı \"Açılışta başlayanlar\"dan kapat.");
            Items(r, "Süre yalnızca tam açılışlarda ölçülür; hızlı başlatma açıksa \"Kapat\"tan sonraki açılışlar sayılmaz, \"Yeniden başlat\" sayılır.");
            Head(r, "Yanındaki bilgisayarı izlemek (Uzak bilgisayar)");
            Items(r,
                "İzlenecek bilgisayara (örneğin oyun bilgisayarı) \"BekciYayinci\" programını kopyala ve aç. Ağ akışı ve disk etkinliği için \"Yönetici olarak aç\"a bas. Güvenlik duvarı sorarsa yalnızca \"Özel ağ\"a izin ver. Pencerede 6 haneli eşleşme kodu yazar.",
                "Bu bilgisayarda \"Uzak bilgisayar\" > \"Uzak bilgisayar\"ı aç; ağ kendiliğinden taranır. Bilgisayarı seçip \"Bağlan\"a bas, kodu bir kez yaz. Bulunamazsa \"Adresle bağlan…\" ile IP adresini yaz.",
                "Çalışan programlar \"Uzak bilgisayar\"da, ağ akışı \"Uzak ağ akışı\"nda, disk etkinliği \"Uzak disk etkinliği\"nde görünür. Disk izlemesi yalnızca orada \"İzlemeyi başlat\"a basınca başlar.",
                "\"Uzak durum\": o bilgisayarın aygıtları ve şarjları, diskleri, ping ve paket kaybı. Modem iyi ama internet kötüyse sorun internet sağlayıcındadır; modemde de kayıp varsa Wi-Fi'a ya da kabloya bak. İnternet ping'i yalnızca \"İnternet ping'ini başlat\"a basınca ölçülür.",
                "Bağlıyken üst şeritte o bilgisayarın işlemci ve belleği yeşil noktayla görünür. İki liste arasındaki çizgiyi sürükleyerek program listesini büyütebilirsin.",
                "Yayıncı simge durumuna küçültülünce saatin yanına geçer. Yalnızca biri izlerken ölçer; kimse izlemiyorsa beklemekten başka bir şey yapmaz. Penceresini kapatınca tamamen kapanır; Windows açılışında kendiliğinden başlamaz.",
                "İki bilgisayardaki sürüm aynı olmalı.");
            Head(r, "Telefonu bilgisayardan kullanmak");
            Steps(r,
                "Telefonda Ayarlar > Telefon hakkında > \"Yapı numarası\"na 7 kez dokun; sonra Geliştirici seçenekleri'nde \"USB hata ayıklama\"yı aç, kabloyu tak.",
                "\"Telefon\" > \"Bağlantı ve ekran\" > \"Ekranı aç\". İlk seferde telefondaki soruda \"Bu bilgisayardan her zaman izin ver\"i işaretleyip onayla.",
                "Sol tık dokunur, basılı tutup sürüklemek kaydırır, sağ tık geri gider, tekerleğe basmak ana ekrana döner. Alt+P güç tuşu, Alt+S açık uygulamalar, F11 tam ekrandır. Türkçe harf çıkmazsa yazıyı bilgisayarda kopyalayıp Alt+V ile yapıştır.",
                "\"Karartarak aç\" telefonun kendi ekranını kapalı tutar; görüntü bilgisayarda sürer.");
            Items(r, "Kablosuz: telefon yeniden başlarsa kabloyu bir kez takıp \"Ekranı aç\"a bas, kablosuz kendiliğinden yeniden açılır. Bağlantı şifreli değildir; yalnızca ev ağında kullan. \"Kablosuzu kapat\" telefonu yalnızca kabloya döndürür.");
            Items(r, "Birden çok telefon: her birini kabloyla takıp bir kez \"Kablosuza geç\"e bas; sonra \"Bağlantı ve ekran\"daki kutudan hangisini kullanacağını seç. Yeni bir telefonu yalnızca kabloyla kullanmak için \"Kablodaki telefon\"u seç.");
            Items(r, "\"Ekranı canlandır\" yalnızca ekranında bu sorun bilinen modelde (Samsung SM-A710F) açılır. Soğukta ekrana görüntü gelmiyorsa \"Ekranı canlandır\"a bas ve telefona bak; görüntü gelince \"Geldi, durdur\"a bas. En çok 8 dakika dener; ısıtma pil 38 °C olunca durur. Önce \"Ekranı aç\"a basarsan bu sırada telefonu bilgisayardan da görürsün.");
            Items(r, "USB hata ayıklama, izin verdiğin bilgisayara telefonda geniş yetki verir; işin bitince kapat. Tanımadığın bilgisayara izin verme.");
            Head(r, "Telefondaki uygulamalar");
            Steps(r,
                "\"Telefon\" > \"Telefondaki uygulamalar\" > \"Uygulamaları oku\". Liste 10-15 saniyede gelir.",
                "Kendi kurduğun uygulamayı \"Telefondan kaldır…\" ile silersin; verileri de gider, geri alınamaz. Saklamak istersen önce sağ tıklayıp \"APK'sını bilgisayara kaydet…\" de.",
                "Telefonla gelen uygulama silinemez; \"Devre dışı bırak\" onu gizler ve çalıştırmaz. \"Tekrar aç\" ya da \"Geri al\" sayfası aynen geri getirir.",
                "\"APK yükle…\" bilgisayardaki APK dosyasını telefona kurar. Yalnızca güvendiğin yerden indirdiğini yükle.");
            Items(r,
                "\"Sistem parçaları\" bölümü kapalı gelir; ne olduğunu bilmediğin satırı kapatma. Telefonun açılması için gerekenler (sistem arayüzü, ana ekran, klavye gibi) buradan kapatılamaz.",
                "\"Bağlantı ve ekran\"da telefonun bilgileri, ekran görüntüsü (Resimler\\Telefon klasörüne), telefona dosya gönderme (Download klasörüne) ve kamera fotoğraflarını bilgisayara kopyalama da var.");
            Head(r, "Disk dolu ya da bozuluyor mu?");
            Items(r,
                "\"Diskler\" > \"Disk etkinliği\" (yönetici ister): \"İzlemeyi başlat\"a bas; hangi programın hangi dosyayı okuduğu, yazdığı, oluşturduğu, sildiği ya da adını değiştirdiği, ne kadar ve ne zaman olduğu listelenir. Disk durmadan çalışıyorsa \"Yazılan\"a göre sırala. \"Windows'un kendi işlerini gizle\" kutusunu kaldırınca Windows'un iç işleri de görünür.",
                "\"Diskler\" > \"Disk alanı\": diski seçip \"Taramayı başlat\"a bas. Yeri en çok kaplayan klasör ve dosyalar çıkar; satırı seçince ne yapabileceğin yazar. \"Yinelenenleri de bul\"u işaretlersen aynı dosyanın kopyaları da çıkar. Tarama hiçbir şey silmez.",
                "Aynı sayfada yer açmak: önce \"Gereksizleri temizle\". Sonra \"Sen karar ver\" bölümlerinden satır seç (Ctrl ile birden çok): \"Sil\" Geri Dönüşüm Kutusu'na gönderir, \"Taşı\" başka diske taşır, \"Kalsın\" bir daha sordurmaz. Silinenin yeri, kutu boşaltılınca açılır.",
                "\"Dokunma\" bölümü kapalı gelir; başlığına tıklayınca neyin neden kilitli olduğu görünür. Korumak istediğin bir klasöre sağ tıklayıp \"Bulunduğu klasör kalsın\" diyebilirsin.",
                "\"Disk sağlığı\": SSD yıpranması, sıcaklık ve hata sayıları. Ayrıntılar yönetici ister. Kırmızı bir değer görürsen önce yedeğini al.",
                "\"Uygulama çökmeleri\": son 90 günde çöken ya da donan programlar ve çöken parça. \"Sürücüler\": aygıt sürücülerinin sürümü ve tarihi.");
            Head(r, "Sorun çıkaran aygıtın sürücüsünü yenilemek");
            Steps(r,
                "\"Bilgisayarım\" > \"Sürücüler\"de aygıtı seç (ör. sık kopan Bluetooth), \"Yeni sürüm ara\"ya bas.",
                "Yenisi varsa \"Yedekle ve kur\": şimdiki sürücü yedeklenir, yenisi Microsoft'tan iner, imzası denetlenir ve kurulur. Yönetici izni ister; bazen yeniden başlatma gerekir.",
                "Daha kötü olduysa \"Eski sürücüye dön\" ya da \"Geri al\".");
            Items(r, "Sorunsuz çalışan aygıtın sürücüsünü yenilemen gerekmez.", "Kendin aramak istersen aygıta sağ tıkla: \"Kimliği kopyala\" ya da \"Katalogda ara\". Buradan elle indirdiğin sürücüyü Bekçi yedeklemez.", "En üstteki BIOS satırı yalnızca bilgi verir; BIOS buradan güncellenmez, yarıda kalırsa bilgisayar açılmayabilir.");
            Head(r, "Format atmadan önce");
            Steps(r,
                "USB belleği tak. \"Araçlar\" > \"Yedek\" > \"Yedekle…\"ye bas ve USB belleği seç (yönetici izni ister).",
                "İçinde \"Format yedeği\" adlı bir klasör olur: sürücüler, Wi-Fi ağları ve şifreleri, programların listesi, Windows lisans bilgisi. Belgelerini ayrıca kopyala; bu yedek onları almaz.",
                "Formattan sonra Arka Plan Bekçisi'ni USB'den aç, \"Geri yükle…\"ye bas ve o klasörü seç. Sürücüler kurulur, Wi-Fi ağları eklenir; istersen programlar da winget ile yeniden kurulur.");
            Head(r, "Geri yükleme noktası");
            Para(r, "Büyük bir program ya da sürücü kurmadan önce \"Araçlar\" > \"Yedek\" > \"Oluştur\"a bas. Bir şey bozulursa \"Geri dön…\" Windows'un kendi penceresini açar; belgelerine dokunmaz. Windows günde en fazla bir nokta yazar.");
            Head(r, "Programları güncellemek");
            Para(r, "\"Programlar\" > \"Güncellemeler\" > \"Denetle\". Satırı seçip \"Güncelle…\" ya da \"Hepsini güncelle…\" de; güncelleme siyah bir pencerede yapılır, bitince kapatabilirsin.");
            Head(r, "\"Bu dosya kullanımda\" diyorsa");
            Para(r, "\"Araçlar\" > \"Gezgin\" > \"Dosya seç…\" ya da \"Klasör seç…\". Dosyayı tutan program çıkar; istersen önce kibarca, olmazsa zorla kapatılır. Windows'un kendi parçalarına dokunulmaz.");
            Head(r, "Açılışı hızlandırmak: 1 dk sonra başlasın");
            Para(r, "\"Açılış ve arka plan\" > \"Açılışta başlayanlar\"da programı seçip \"1 dk sonra başlasın\"a bas. Windows açılırken başlamaz, bir dakika sonra Görev Zamanlayıcı başlatır. \"Hemen başlasın\" ya da \"Geri al\" eski haline döndürür.");
            Head(r, "Sağlık raporu");
            Para(r, "\"Bilgisayarım\" > \"Cihaz özellikleri\" > \"Sağlık raporu\": disk, mavi ekran, çöken programlar, açılış ve lisans durumu tek sayfada. ⚠ olan satırlara bak. Birinden yardım isteyeceksen \"Kopyala\" ile gönder.");
            Head(r, "Kamerayı ya da mikrofonu kim kullandı?");
            Para(r, "\"Gizlilik ve erişim\" > \"Kamera ve mikrofon\". Şu an kullanan program en üstte, sarı \"Şu an\" etiketiyle görünür. Tanımadığın bir program varsa satırı seçip \"Windows izin ayarları\"ndan iznini kapat.");
            Head(r, "USB geçmişi");
            Para(r, "\"Gizlilik ve erişim\" > \"USB geçmişi\": bu bilgisayara bugüne kadar takılmış USB bellek, disk ve telefonlar. Tanımadığın bir cihaz varsa senden habersiz biri bir şey takmış olabilir.");
            Head(r, "Temizlik");
            Steps(r,
                "\"Araçlar\" > \"Temizlik\" > \"Sağ tık menüsünü sadeleştir\" > \"Düzenle…\": görmek istemediğin satırın işaretini kaldır, \"Kaydet\" de. Geri getirmek için işaretle ya da \"Araçları eski haline getir\".",
                "\"Bozuk kısayollar\" > \"Bul…\": artık hiçbir yere gitmeyen kısayollar Geri Dönüşüm Kutusu'na taşınır.",
                "\"Kaldırılan programlardan kalan klasörler\" > \"Bul…\": liste boş işaretli gelir; yalnızca emin olduklarını işaretle. Kaydettiğin oyunlar ya da ayarlar olabilir. Herkesin klasörleri (Program Files) için yönetici olarak aç.");
            Head(r, "Güvenlik denetimi: şifrelerim güvende mi?");
            Steps(r,
                "\"Güvenlik\" > \"Güvenlik denetimi\" sayfasını aç; denetim kendiliğinden yapılır. Önce kırmızı \"Düzelt\" bölümüne bak, satırı seçince nedeni altta yazar.",
                "\"Çözüme git\" ilgili Windows ayarını, sayfayı ya da dosyanın klasörünü açar; program kendisi bir şey değiştirmez. Düzelttikten sonra \"Yeniden denetle\" de.",
                "İki adımlı doğrulamayı program göremez: hesabın sayfasında açık olduğuna kendin bak, sonra \"Yaptım\" de.",
                "Şifre, çerez ve belge dosyalarının içi açılmaz. Hepsi yeşil olsa da kesin güvence değildir.");
            Head(r, "Şifrelerim nerede duruyor, kim bakıyor?");
            Steps(r,
                "\"Gizlilik ve erişim\" > \"Hassas yerler\": bu bilgisayarda şifrenin ya da açık oturumunun olduğu veya olabileceği yerler. \"Düz yazı\" olanlara önce bak; satırı seçince ne yapacağın yazar. Dosyaları elle silme.",
                "\"Güvenlik\" > \"Şüpheli etkinlik\" > \"İzlemeyi başlat\": o yerleri açan yabancı programlar, imzasız programların internet bağlantıları, açılışa eklenenler ve dosyalarını topluca değiştirenler. Disk için yönetici olarak aç; yoksa yalnızca internet izlenir.",
                "Bildiğin bir programsa \"Bunu tanıyorum\" de; programın dosyası değişirse yeniden gösterilir. Engellemez, haber verir.",
                "Yalnızca pencere açıkken izler. Program kapalıyken de kayıt tutulsun istersen \"Tarayıcı nöbeti\"ni aç.");
            Head(r, "Virüs bulguları, hesaplar, sertifikalar");
            Steps(r,
                "\"Güvenlik\" > \"Virüs bulguları\": Windows Güvenliği'nin yakaladıkları. \"Dosyası hâlâ duruyor\" bölümündekilere bak: sen izin vermediysen \"Windows Güvenliği'nde aç\" > Koruma geçmişi'nden kaldır.",
                "\"Gizlilik ve erişim\" > \"Kullanıcı hesapları\": tanımadığın açık bir hesap, açık Misafir ya da gizli yönetici hesabı \"Dikkat\" bölümünde görünür. Hesapları \"Hesap ayarları\"ndan yönetirsin.",
                "\"Gizlilik ve erişim\" > \"Sertifikalar\": Microsoft'un listesinde olmayanlar en üstte. Tanımadığını seçip \"Kaldır…\" de; kopyası saklanır, \"Geri koy\" ile aynen döner. Antivirüs ve şirket sertifikalarını kaldırma.");
            Head(r, "Ağa açık klasörler");
            Para(r, "\"Ağ\" > \"Paylaşılan klasörler\": ağdaki öteki cihazların görebildiği klasörler ve kimlerin erişebildiği (yönetici olarak açınca). Gerek olmayanı seçip \"Paylaşımı kapat\" de; izinleri saklanır, \"Yeniden paylaş\" ile aynen geri gelir.");
            Head(r, "PATH, gizlilik izleri, geri yükleme alanı");
            Steps(r,
                "\"Araçlar\" > \"Temizlik\" > \"Bozuk PATH kayıtları\" > \"Bul…\": artık olmayan ya da iki kez yazılmış klasörler PATH'ten çıkarılır. \"Geri al\" eski haline getirir.",
                "\"Araçlar\" > \"Gezgin\" > \"Gizlilik izlerini temizle\": son kullanılan dosyalar, Çalıştır geçmişi, Gezgin adres ve arama geçmişi. Sayılar gösterilip sorulur; geri alınamaz.",
                "\"Araçlar\" > \"Yedek\" > \"Geri yükleme noktalarının yeri\" > \"Bak…\": kapladığı yeri gösterir, istersen sınırı diskin %5'ine indirir. Kullanılan yer yeni sınırdan fazlaysa en eski noktalar silinir; sorulurken söylenir.");
            Head(r, "Bilgisayar kendi kendine uyanıyor ya da uyumuyor");
            Para(r, "\"Bilgisayarım\" > \"Uyku ve uyanma\": son uyanmalar ve onları uyandıran şey, uyandırabilen cihazlar ve görevler. Fare ya da ağ kartı uyandırıyorsa satırı seçip \"Uyandırmasın\"a bas; aynı düğme geri açar. Uykuyu engelleyen programları görmek için yönetici olarak aç.");
            Head(r, "Windows güncellemeleri");
            Para(r, "\"Programlar\" > \"Windows güncellemeleri\": başarısız olanlar kırmızıyla en üstte. \"Bu güncellemeden beri sorun var\" diyorsan tarihine buradan bak. Her gün gelen Defender ve Mağaza güncellemeleri gizlidir; kutuyu işaretleyince görünür.");
            Head(r, "Windows onarımı");
            Steps(r,
                "\"Araçlar\" > \"Onarım\"da önce \"Sistem dosyalarını onar (SFC)\"ye bas; siyah bir pencerede çalışır, sonucu orada yazar.",
                "SFC düzeltemedim derse \"Windows görüntüsünü onar (DISM)\", sonra SFC'yi yeniden çalıştır.",
                "Sık mavi ekran varsa \"Bellek testi\"ni dene. \"Diski denetle\" yalnızca okur, hiçbir şeyi değiştirmez.");
            Head(r, "hosts dosyası");
            Items(r,
                "\"Gizlilik ve erişim\" > \"hosts dosyası\": site adlarını başka adrese yönlendiren satırlar. Banka gibi önemli bir sitenin yönlendirilmesi ya da antivirüs sitelerinin engellenmesi kırmızı görünür.",
                "Son bakıştan beri eklenen satırlar ayrıca gösterilir. Sayfa dosyaya yazmaz; silmek istediğin satırı Not Defteri'ni yönetici olarak açıp sil.");
            Head(r, "Tarayıcı nöbeti");
            Steps(r,
                "Yukarıdan \"Yönetici olarak aç\"a bas, \"Tarayıcı nöbeti\" sekmesinde \"Nöbeti başlat\" de.",
                "Nöbet program kapalıyken de sürer. Kayıtları görmek için ara sıra yönetici olarak aç.",
                "\"Şüpheli\" bölümünde bir program varsa ve sen çalıştırmadıysan: hesaplarından çıkış yap, şifrelerini değiştir, antivirüs taraması yap.");
            Items(r,
                "Yalnızca haber verir, engellemez. Tarayıcı dosyalarının içine bakılmaz.",
                "Kötü bir eklenti ya da ele geçirilmiş tarayıcı üzerinden yapılan hırsızlık burada görünmez.",
                "Kayıtlar Windows'un Güvenlik günlüğünde tutulur; dolunca en eskileri silinir. Çok uzun süre açmazsan eski kayıtlar kaçabilir.",
                "\"Nöbeti durdur\" Windows'un ayarını ve dosyalardaki işaretleri eski haline getirir.");
            Head(r, "Ne değişti");
            Para(r, "Program her açılışta önceki taramayla karşılaştırır. Senin bu programdan yaptıkların burada değil, \"Geri al\" sekmesinde görünür.");
            Head(r, "Aramak");
            Para(r, "Sağ üstteki kutuya yaz ya da Ctrl+F'ye bas. Bütün listelerde birden arar. Yazdığın bir sayfanın adıysa üstte o sayfaya giden düğme de çıkar; Enter ilkini açar. Esc aramayı temizler.");
            Head(r, "Başka bilgisayarda kullanmak");
            Items(r,
                "Windows 10 ve 11'in 64 bit sürümlerinde çalışır. Kurulum gerekmez; exe dosyasını kopyalaman yeter.",
                "Her bilgisayarın ayarları, favorileri ve asıl değerleri kendi içinde saklanır (%APPDATA%\\ArkaPlanBekcisi). Bu klasörü bilgisayarlar arasında kopyalama ve silme. Asıl değerlerin yedeği kayıt defterindedir; klasör silinirse kendiliğinden geri gelir.",
                "Windows \"bilgisayarınızı korudu\" diye uyarabilir, çünkü programın dijital imzası yoktur.",
                "İşin bittiğinde programı silmeden önce \"Hafiflet\"te \"Hepsini eski haline getir\", \"Araçlar\"da \"Araçları eski haline getir\" de, uyarıyı kapat, nöbeti durdur ve \"Windows açılınca başlasın\" işaretini kaldır.");
            Head(r, "Renkler ve bölümler");
            Items(r,
                "Listeler önem sırasına göre bölümlere ayrılır: bakman gerekenler üstte, kapalı olanlar altta.",
                "Bölüm başlığına tıklayınca o bölüm gizlenir, yeniden tıklayınca açılır.",
                "Dolu yeşil etiket açık, içi boş gri etiket kapalı, sarı dikkat et, kırmızı riskli demektir.",
                "Sütun başlığına tıklayınca sıralama her bölümün kendi içinde yapılır.");
            Head(r, "Koyu tema");
            Para(r, "Sağ üstteki düğme koyu ve açık tema arasında geçiş yapar; seçimin hatırlanır. Hiç seçmediysen Windows'un kendi tercihi kullanılır.");
            Head(r, "Sağ tık");
            Items(r,
                "Program: kapat, yeniden başlat, dosyanın yerini aç.",
                "Servis: başlat, durdur, yeniden başlat, başlama türünü değiştir.",
                "Görev: şimdi çalıştır, durdur, kapat ya da aç.",
                "Bağlantı: adresi kopyala, bağlantıyı kes, programını kapat.",
                "Cihaz: ad ver, tanıyorum, adresleri kopyala, listeden sil.",
                "O an yapılamayacak işlem soluk görünür.");
            Head(r, "Servis kapatmak");
            Steps(r,
                "Yukarıdan \"Yönetici olarak aç\"a bas.",
                "Servisi seç, önce \"Gerektiğinde başlasın (Elle)\" seçeneğini dene.",
                "Bilgisayarı yeniden başlat; bir sorun yoksa öyle kalsın.");
            Head(r, "Öneri sütunu");
            Pair(r, "Dokunma", "sürücü ya da güvenlik programı; düğmeler kapalıdır");
            Pair(r, "Kalsın", "kapatmanın yararı az ya da zararı olabilir");
            Pair(r, "Sana bağlı", "kullanıyorsan kalsın, kullanmıyorsan kapat");
            Pair(r, "Kapatılabilir", "açılışta başlaması gerekmez");
            Pair(r, "Artık dosya", "çalıştıracağı program silinmiş, kaydı kalmış");
            Pair(r, "Tanımıyorum", "program bunu bilmiyor; kapatmadan önce araştır");
            Head(r, "Bir şey bozulursa");
            Para(r, "\"Geri al\" sekmesinde değişikliği seçip \"Seçileni geri al\"a bas ya da \"Hepsini geri al\"ı kullan. Geri alınan satır silinmez, \"✓ Geri alındı\" ve saati yazar. Program hemen başlamaz; yalnızca ayar eski haline döner. Bu programla yapılan her iş (geri alınamayanlar da) burada saatiyle kayıtlıdır.");
        }

        void NasilPage(RichTextBox r)
        {
            Head(r, "Kullanılan teknolojiler");
            Pair(r, "C# ve .NET Framework 4", "programlama dili ve altyapı; Windows'ta hazır gelir, ek kurulum gerekmez");
            Pair(r, "Windows Forms", "pencere, menü, listeler");
            Head(r, "Kullanılan yöntemler");
            Pair(r, "Microsoft ayrımı", "programın adına değil dijital imzasına bakılır, çünkü ad taklit edilebilir");
            Pair(r, "Ölçüm", "bütün programlar iki saniyede bir tek sorguyla okunur; işlemciyi yormaz");
            Pair(r, "Ağ akışı", "Windows'un ağ olaylarından yalnızca program numarası, adres ve boyut okunur; gönderilen içeriğe bakılmaz");
            Pair(r, "Açılış programları", "Görev Yöneticisi ile aynı ayar kullanılır; biri değişince öteki de değişir");
            Head(r, "Bilinmesi gerekenler");
            Items(r,
                "\"Disk\" sütunu programın bütün okuma ve yazmalarını sayar; ağ gibi disk dışı işler de karışabilir.",
                "\"Bellek\" programın Windows'tan istediği bellektir; Görev Yöneticisi'ndeki sayı daha küçük olabilir, çünkü Windows kullanılmayan kısmı sıkıştırır.",
                "Ekran kartı kullanımı yalnızca uzak bilgisayar için gösterilir.",
                "Sürücüler ve bazı nadir gizli başlama yerleri listelenmez.",
                "Öneriler hazır bir listeden gelir; son karar senindir.");
        }
        void EmekPage(RichTextBox r)
        {
            Head(r, "Emeği geçenler");
            Pair(r, "Fikir, istekler, tasarım kararları ve testler", Gelistiren);
            Pair(r, "Programlama", Kodlayan);
            Pair(r, "Telefon ekranı", "scrcpy (Genymobile, açık kaynak, Apache 2.0) ve Android Debug Bridge (Google); birlikte gelen FFmpeg, SDL ve libusb kitaplıklarıyla");
            Head(r, "Nasıl geliştirildi?");
            Para(r, "Program, " + Gelistiren + " ile Claude arasındaki sohbette adım adım geliştirildi. " + Gelistiren +
                    " neye ihtiyacı olduğunu anlattı ve programı kendi bilgisayarında deniyor; Claude kodu yazdı ve düzeltti.");
        }

        // En yeni en üstte
        void GecmisPage(RichTextBox r)
        {
            Head(r, "Sürüm 2.43 — 28.12.2026");
            Items(r, "\"Sürücüler\" bütün aygıtları gösterir ve yanlarında donanım kimlikleri yazar; sürücüsü olmayan ya da çalışmayanlar ayrı bölümde.",
                "Sağ tık: \"Kimliği kopyala\" ve \"Katalogda ara\" (tarayıcıda Microsoft'un kataloğunu o kimlikle açar).");
            Head(r, "Sürüm 2.42 — 27.12.2026");
            Items(r, "\"Sürücüler\" sayfasında artık seçtiğin aygıt için Microsoft'un kataloğunda yeni sürüm aranabiliyor (\"Yeni sürüm ara\").",
                "\"Yedekle ve kur\": önce şimdiki sürücü yedeklenir; yedek alınamazsa ya da Microsoft imzası yoksa kurulmaz. \"Eski sürücüye dön\" ve \"Geri al\" eskisini geri getirir.",
                "BIOS sürümü ve tarihi en üstte; yenisi var mı diye bakılabilir ama buradan güncellenmez.");
            Head(r, "Sürüm 2.41 — 27.12.2026");
            Items(r, "\"Diskler\" > \"Disk alanı\" artık yalnızca göstermiyor: bulduklarını \"Gereksiz\", \"Sen karar ver\" ve \"Dokunma\" diye ayırır.",
                "\"Gereksizleri temizle\": geçici dosyalar, tarayıcı önbelleği ve eski hata raporları tek pencereden silinir. Şifre, çerez ve geçmişe dokunulmaz.",
                "\"Sil\" (Geri Dönüşüm Kutusu'na), \"Taşı\" (USB diske ya da başka klasöre; kopya denetlenmeden eskisi silinmez) ve \"Kalsın\" (bir daha sorulmaz). Taşınan dosya \"Geri al\"dan eski yerine döner.",
                "Windows, kurulu programlar, program ayarları ve çalışan programların klasörleri kilitlidir.");
            Head(r, "Sürüm 2.40 — 27.12.2026");
            Items(r, "Düzeltme: \"Dışarıya kapat\" dedikten sonra satır \"Dışarıya açık\" kalabiliyordu. Artık sonuç hemen yazılır, satır gözden kaybolmaz.");
            Head(r, "Sürüm 2.39 — 25.12.2026");
            Items(r, "Sol menü yeniden düzenlendi: \"Uzak bilgisayar\", \"Gizlilik ve erişim\" ve \"Diskler\" ayrı satır oldu. Üstteki düğmeler azaldı, konular ince çizgiyle ayrıldı.",
                "Arama kutusuna bir sayfanın adını yazınca o sayfaya giden düğme çıkar; Enter ilkini açar.",
                "\"Güvenlik\" altındaki ilk sayfanın adı \"Yeni kayıtlar\" oldu.");
            Head(r, "Sürüm 2.38 — 25.12.2026");
            Items(r, "\"Bağlantılar\"daki \"Erişim\" sütunu artık Windows Güvenlik Duvarı'na da bakar: gerçekten ulaşılabilen programlarla duvarın engelledikleri ayrı bölümlerde.",
                "Yeni \"Dışarıya kapat\" düğmesi: seçtiğin programa ağdan bağlanılmasını tek tıkla engeller; \"Engeli kaldır\" ya da \"Geri al\" eski haline döndürür.",
                "Durum > Bugün: son baktığından beri dışarıya yeni port açan program olursa yazar. Arkada bir şey çalışmaz, yalnızca sayfa açılınca bakılır.");
            Head(r, "Sürüm 2.37 — 25.12.2026");
            Items(r, "\"Bağlantılar\" ve \"Ağ akışı\"nda yeni \"Erişim\" sütunu: porta yalnızca bu bilgisayar mı ulaşabilir, dışarıya mı açık; kurulmuş bağlantının karşı tarafı ev ağında mı, internette mi. Yalnızca bu bilgisayarı dinleyen programlar artık listede hep görünür.");
            Head(r, "Sürüm 2.36 — 25.12.2026");
            Items(r,
                "Yeni sayfa \"Ağ\" > \"İnternet kesintileri\": sen \"Kaydı başlat\" deyince internetin ne zaman kesildiğini ya da yavaşladığını, sorunun modemde mi, sağlayıcıda mı olduğunu yazar. Liste kopyalanıp sağlayıcıya verilebilir. Kendiliğinden başlamaz; saatin yanına küçültünce ve Bekçi kapanınca durur.",
                "\"Ağı tara\" artık \"Bugün\" sayfasında da var; ağında ilk kez görülen bir cihaz çıkarsa orada yazar. Kendiliğinden tarama yapılmaz.",
                "Bastığın bir düğmenin başlattığı iş bir iki saniyeden uzun sürerse adı pencerenin üstündeki \"Çalışıyor:\" satırında yazar, bitince kalkar.");
            Head(r, "Sürüm 2.35 — 25.12.2026");
            Items(r,
                "Yeni açılış sayfası \"Durum\" > \"Bugün\": az kalan disk alanı, disk sağlığı, koruma, çökmeler, mavi ekran, azalan şarj, bekleyen güncelleme, yeni ya da şüpheli kayıtlar tek listede. Satıra tıklayınca ilgili sayfa açılır; \"Gördüm\" dediğin bir daha uyarmaz.",
                "\"Oyun modu\": seçtiğin programları ve servisleri tek düğmeyle kapatır, oyun bitince yeniden açar. Hiçbir ayar değişmez; Bekçi kapansa da ne kapatıldığını unutmaz.",
                "\"Neden yavaşladı?\": işlemciyi, belleği ya da diski neyin, ne zaman ve ne kadar zorladığını hatırlar. Bekçi görev çubuğundayken de kaydeder; kayıt yalnızca bellekte durur, Bekçi kapanınca silinir.");
            Head(r, "Sürüm 2.34 — 24.12.2026");
            Items(r, "Telefon sayfasındaki seçim kutusu artık altındaki \"Telefonu oku\" düğmesine binmez.");
            Head(r, "Sürüm 2.33 — 24.12.2026");
            Items(r,
                "Başlattığın ve sen durdurana kadar süren işler (ağ trafiği, disk etkinliği, şüpheli etkinlik izleme, uzak bilgisayar bağlantısı, telefon ekranı gibi) pencerenin üstünde \"Çalışıyor:\" satırında görünür. Ada tıklayınca sayfası açılır, yanındaki düğme durdurur.",
                "Telefon ve Disk alanı sayfalarındaki seçim kutuları ve Ağ trafiğindeki içerik kutusunun kaydırma çubuğu temaya uyar.");
            Head(r, "Sürüm 2.32 — 24.12.2026");
            Items(r,
                "Birden çok telefon kablosuz hatırlanır; \"Telefon\" > \"Bağlantı ve ekran\"daki kutudan seçilir. Kayıtlı telefonun olduğu gibi kalır.",
                "Kabloya yeni bir telefon takılıysa Bekçi onu kullanmak isteyip istemediğini sorar.",
                "\"Ekranı canlandır\" yalnızca ekranı soğukta açılmayan modelde (Samsung SM-A710F) basılabilir.");
            Head(r, "Sürüm 2.31 — 24.12.2026");
            Items(r, "Küçültme düğmesi artık pencereyi görev çubuğunda bırakır. Saatin yanına göndermek için çarpıya basıp \"Saatin yanına küçült\" de.");
            Head(r, "Sürüm 2.30 — 24.12.2026");
            Items(r,
                "Sol menüde yeni bölüm \"Telefon\". \"Telefon ekranı\" Araçlar'dan buraya taşındı.",
                "Telefondaki uygulamalar: kaldır, devre dışı bırak, yeniden aç, çalıştır, durdur, APK yükle, APK'sını bilgisayara kaydet, verilerini sil. Devre dışı bırakılanlar \"Geri al\" sayfasında da görünür.",
                "Telefonun pili, depolaması ve Android sürümü; ekran görüntüsü, dosya gönderme, fotoğrafları kopyalama, yeniden başlatma.",
                "Telefon araçları artık programın içinde: \"TelefonEkrani\" klasörünü exe'nin yanında tutman gerekmez. İlk kullanımda yaklaşık 26 MB'lık dosyalar %LOCALAPPDATA%\\ArkaPlanBekcisi klasörüne çıkarılır.");
            Head(r, "Sürüm 2.29 — 23.12.2026");
            Items(r,
                "Süzgeç artık Çalışan programlar, Ağ akışı, Bağlantılar, Ağ trafiği, Şüpheli etkinlik, Uzak bilgisayar ve Uzak ağ akışında da var: satıra sağ tıklayıp yalnızca o programı göster ya da şimdilik gizle. Bağlantılar ve Ağ trafiğinde tek bir adres de seçilebilir.",
                "Düzeltme: disk etkinliği gibi çok satırlı listeler yenilenirken pencere donuyordu.");
            Head(r, "Sürüm 2.28 — 23.12.2026");
            Items(r, "Düzeltme: uzak bilgisayara Bluetooth ile bağlı kulaklıkların şarjı \"Uzak durum\"da görünmüyordu. Yayıncı da 2.28 olmalı.");
            Head(r, "Sürüm 2.27 — 23.12.2026");
            Items(r,
                "Telefon ekranına \"Ekranı canlandır\" düğmesi: soğukta görüntü vermeyen ekran için telefonu birkaç dakika ısıtır, tam parlaklıkta ekranını kapatıp açar. Görüntü gelince \"Geldi, durdur\"a bas.",
                "Canlandırılan telefonun ekranı şarjdayken hep açık kalır, parlaklığı yaklaşık %70 olur. \"Geri al\" sayfası telefonun önceki ayarlarını geri koyar.");
            Head(r, "Sürüm 2.26 — 23.12.2026");
            Items(r,
                "Telefon ekranı kablosuz da açılır: kablo takılıyken bir kez \"Kablosuza geç\"e bas. Sonra \"Ekranı aç\" kablo varsa kabloyla, yoksa Wi-Fi'dan açar; telefonda onay istemez.",
                "Düzeltme: telefon penceresi kapatılıp hemen yeniden açılınca adb arka planda kalabiliyordu.");
            Head(r, "Sürüm 2.25 — 23.12.2026");
            Items(r,
                "Yeni araç \"Araçlar\" > \"Genel\" > \"Telefon ekranı\": USB ile takılı Android telefonun ekranı bilgisayarda açılır, fare ve klavyeyle kullanılır. Ekranı bozuk telefonlarda işe yarar.",
                "Telefona uygulama kurulmaz; pencere kapanınca arka planda bir şey kalmaz. \"TelefonEkrani\" klasörü exe ile aynı yerde durmalı.");
            Head(r, "Sürüm 2.24 — 23.12.2026");
            Items(r,
                "Yeni sayfa \"Ağ\" > \"Uzak durum\": bağlı bilgisayara takılı aygıtlar ve şarjları, disklerin doluluğu ve sağlığı, ping ve paket kaybı.",
                "\"Uzak bilgisayar\" program listesinde \"Ekran kartı\" sütunu: ekran kartını hangi programın kullandığı görünür.",
                "Şarj yalnızca aygıt Windows'a bildirirse görünür: Bluetooth aygıtların çoğu yüzde, Xbox uyumlu kollar dört basamak bildirir. Kendi USB alıcısıyla çalışanların çoğu bildirmez.",
                "İki bilgisayarda da 2.24 kullan.");
            Head(r, "Sürüm 2.23 — 23.12.2026");
            Items(r,
                "Yeni sayfa \"Güvenlik\" > \"Hassas yerler\": tarayıcılar, Windows kasası, Wi-Fi, Steam, Ubisoft, Discord, Yapışkan Notlar, Not Defteri sekmeleri, komut geçmişi gibi şifrenin ya da oturumunun durduğu yerler. Dosyaların içi açılmaz.",
                "Yeni sayfa \"Güvenlik\" > \"Şüpheli etkinlik\": hassas yerlere dokunan yabancı programlar ve şüpheli internet bağlantıları. Yalnızca düğmeyle başlar, pencere kapanınca ya da küçülünce durur; engellemez, haber verir.");
            Head(r, "Sürüm 2.22 — 23.12.2026");
            Items(r,
                "Yeni sayfa \"Güvenlik\" > \"Güvenlik denetimi\": şifrelerinin ve hesaplarının çalınmasını kolaylaştıran açıkları tek listede gösterir. Virüs koruması, güvenlik duvarı, yönetici onayı, disk şifreleme, tarayıcının şifre kaydetmesi, adı şifre içeren belgeler ve daha fazlası.",
                "Steam, Ubisoft, e-posta gibi hesaplarda iki adımlı doğrulama için hatırlatma: \"Çözüme git\" sayfasını açar, bitince \"Yaptım\" dersin.",
                "Yalnızca okur; hiçbir ayarı değiştirmez, şifre ve çerez dosyalarını açmaz.");
            Head(r, "Sürüm 2.21 — 23.12.2026");
            Items(r,
                "Uzak bilgisayara bağlıyken üst şeritte, bu bilgisayarın işlemci ve belleğinin altında yeşil noktayla o bilgisayarınki de görünür; bağlı olduğun hemen anlaşılır. Tıklayınca \"Uzak bilgisayar\" sayfası açılır.",
                "\"Uzak bilgisayar\" listesinde, Durum'un yanında o bilgisayarın toplamları: işlemci, bellek, ekran kartı, indirme, yükleme ve disk.",
                "İki liste arasındaki çizgi sürüklenir: aşağıdaki program listesini yukarı çekip büyütebilirsin. Ağ akışı ve Ağ trafiği sayfalarında da aynı.",
                "Bekçi Yayıncı simge durumuna küçültülünce görev çubuğundan kalkar, saatin yanına geçer; tıklayınca geri gelir.");
            Head(r, "Sürüm 2.20 — 23.12.2026");
            Items(r,
                "Yeni: Uzak izleme. Yanındaki bilgisayarda (örneğin oyun oynarken) arka planda ne döndüğünü bu bilgisayardan izle: çalışan programlar, ağ akışı ve disk etkinliği. \"Ağ\" > \"Uzak bilgisayar\", \"Uzak ağ akışı\", \"Uzak disk etkinliği\".",
                "Öbür bilgisayarda küçük \"Bekçi Yayıncı\" programı açılır. Yalnızca izlenir, komut gönderilmez; yalnızca evdeki ağda, eşleşme koduyla ve şifreli bağlanır. Yalnızca biri izlerken ölçer, kapatınca tamamen kapanır.");
            Head(r, "Sürüm 2.19 — 23.12.2026");
            Items(r,
                "Disk etkinliğinde süzgeç: satıra sağ tıklayıp \"Yalnızca bu programı izle\", \"Yalnızca bu klasörü izle\", \"Şimdilik gizle\" ya da \"Güven (hep gizle)\". Gizlenenlerin yaptıkları toplanmaya devam eder; \"Süzgeç…\" düğmesinden işareti kaldırınca geçmişleriyle birlikte yeniden görünür.",
                "Güvenilen programlar Geri al sayfasında da görünür, oradan da geri alınabilir.",
                "Sağ tıkta \"Kopyala\" altında ne kopyalanacağı seçilir: dosya adı, tam yol, klasör yolu, yeni adı, program adı, satırın bütün bilgisi ya da listedeki bütün satırlar.");
            Head(r, "Sürüm 2.18 — 23.12.2026");
            Items(r,
                "Yeni sayfa \"Bilgisayarım\" > \"Disk etkinliği\": Ağ trafiğindeki gibi, bu kez disk için. Hangi program hangi dosyayı okuyor, yazıyor, oluşturuyor, siliyor ya da adını değiştiriyor; ne kadar, kaç kez, ilk ve son ne zaman.",
                "Windows'un kendi dosya olaylarını dinler (yönetici ister); dosya içeriğine bakmaz. Yalnızca düğmeye basınca ve pencere açıkken çalışır; pencere küçülünce ya da kapanınca durur.");
            Head(r, "Sürüm 2.17 — 23.12.2026");
            Items(r,
                "Geri al sayfası artık bir işlem defteri: programda yapılan her şey saatiyle yazılır. Hangi düğmeyle yapılırsa yapılsın \"yapıldı\", hangi düğmeyle (Araçlar'daki kendi düğmesi ya da Geri al) geri alınırsa alınsın \"geri alındı\" olarak kaydedilir.",
                "Yürürlükteki satırlarda ne zaman yapıldığı, geri alınanlarda ne zaman geri alındığı görünür; satırı seçince ikisi birden yazar.",
                "Geri alınamayan işler (geçici dosya ve yazıcı kuyruğu temizliği, gizlilik izleri, program ve bağlantı kapatma, servisi durdurma/başlatma, DNS temizleme, IP yenileme, onarım, güncelleme, yedek, geri yükleme noktası, Geri Dönüşüm Kutusu'na taşınanlar) en altta \"Geri alınamayan işler\" bölümünde yalnızca kayıt olarak durur.",
                "Kayıt bilgisayarda kalır (islemler.txt); arka planda hiçbir şey çalışmaz, yalnızca program açıkken yazılır.");
            Head(r, "Sürüm 2.16 — 23.12.2026");
            Items(r,
                "Geri al sayfası artık her şeyi gösterir: Araçlar'daki ayarlar, saatin yanındaki simgeler, sağ tık menüsü, cihaz uyandırma, paylaşımlar, sertifikalar, PATH, geri yükleme alanı, tarayıcı nöbeti ve yeni kayıt uyarısı da burada.",
                "Her biri tek tek (\"Seçileni geri al\") ya da hepsi birden (\"Hepsini geri al\") geri alınır; geri aldıktan sonra program gerçekten eski haline döndü mü diye yeniden bakar, sonucu yazar ve \"Geri alınanlar\"a ekler.",
                "Yeni kayıt uyarısı için açılan Windows görev geçmişi artık saklanır ve geri alınabilir.",
                "Gizlilik izleri silindikten sonra Gezgin yeniden başlatılır; yoksa eski listeyi geri yazabiliyordu.");
            Head(r, "Sürüm 2.15 — 23.12.2026");
            Items(r,
                "Güvenlik > Virüs bulguları: Windows Güvenliği'nin yakaladıkları; dosyası hâlâ duranlar en üstte.",
                "Güvenlik > Kullanıcı hesapları: açık Yönetici/Misafir hesabı, giriş ekranında gizli ya da şifresi zorunlu olmayan hesaplar uyarılır.",
                "Güvenlik > Sertifikalar: Microsoft'un listesinde olmayan kök sertifikalar; kaldırılabilir, kopyası saklanır, aynen geri konur.",
                "Ağ > Paylaşılan klasörler: ağa açık klasörler ve izinleri; paylaşım kapatılıp aynen geri açılabilir.",
                "Araçlar > Temizlik > Bozuk PATH kayıtları; Araçlar > Gezgin > Gizlilik izlerini temizle; Araçlar > Yedek > Geri yükleme noktalarının yeri.");
            Head(r, "Sürüm 2.14 — 23.12.2026");
            Items(r,
                "Güvenlik > Kamera ve mikrofon: kamera, mikrofon ve konumu hangi programın ne zaman kullandığı; şu an kullanan en üstte.",
                "Güvenlik > USB geçmişi: bilgisayara takılmış USB bellek, disk ve telefonlar, ilk ve son takılma tarihiyle.",
                "Araçlar > Temizlik: sağ tık menüsünü sadeleştirme (tek tıkla geri gelir), bozuk kısayollar, kaldırılan programlardan kalan klasörler (Geri Dönüşüm Kutusu'na).",
                "Bilgisayarım > Uyku ve uyanma: bilgisayarı neyin uyandırdığı, uykuyu neyin engellediği; bir cihazın uyandırmasını kapatıp açma.",
                "Programlar > Windows güncellemeleri: hangi güncelleme ne zaman kuruldu, hangisi başarısız oldu.",
                "Araçlar > Ağ > Hızlı DNS: \"Hızları ölç\" modem, Cloudflare, Google ve Quad9'u karşılaştırır.");
            Head(r, "Sürüm 2.13 — 22.12.2026");
            Items(r,
                "Araçlar > Yedek: format öncesi yedek (sürücüler, Wi-Fi ağları ve şifreleri, program listesi, lisans anahtarı), formattan sonra yedeği geri yükleme, geri yükleme noktası oluşturma ve ona dönme.",
                "Programlar > Güncellemeler: güncellenebilir programları listeler, istersen tek tek ya da hepsini günceller (winget).",
                "Araçlar > Gezgin: \"Bu dosya kullanımda\" çözücü; silinemeyen dosyayı hangi programın tuttuğunu söyler, istersen kapatır.",
                "Açılışta başlayanlar: \"1 dk sonra başlasın\"; program açılışı yavaşlatmadan bir dakika sonra başlar.",
                "Disk alanı: \"Yinelenenleri de bul\" aynı dosyanın kopyalarını gösterir (silmez).",
                "Cihaz özellikleri: Windows etkinleştirme durumu ve \"Sağlık raporu\" (tek sayfada özet, kopyalanıp gönderilebilir).");
            Head(r, "Sürüm 2.12 — 22.12.2026");
            Items(r,
                "Araçlar daha düzenli: her araç kendi kutusunda, düğmeler her bölümde sağda aynı hizada ve aynı genişlikte.",
                "Açık/kapalı durumu renkli etiketle gösterilir.");
            Head(r, "Sürüm 2.11 — 22.12.2026");
            Items(r,
                "Yeni sayfalar: Kurulu programlar (son kurulanlar, kaldır), Açılış süresi, hosts dosyası, Uygulama çökmeleri, Disk sağlığı, Disk alanı, Sürücüler.",
                "Araçlar'a \"Onarım\" bölümü: SFC, DISM, disk denetimi (yalnızca okur) ve bellek testi.",
                "Mavi ekran: sebep olan sürücünün bilgisayardaki sürümü ve tarihi.",
                "Ağdaki cihazlar: üretici adı MAC adresinden bulunur (liste programın içinde).",
                "Ağ trafiği Wireshark dosyası (.pcap) olarak kaydedilebilir.",
                "Pencere önde değilken ölçüm 5 saniyede bir yapılır; işlemciyi daha az yorar.");
            Head(r, "Sürüm 2.10 — 22.12.2026");
            Items(r,
                "Sol menü 18 satırdan 8 satıra indi: Açılış ve arka plan, Ağ, Güvenlik ve Bilgisayarım kendi sayfalarını üstteki çubukta topluyor.",
                "Her bölüm en son açtığın sayfayı hatırlar.");
            Head(r, "Sürüm 2.9 — 22.12.2026");
            Items(r,
                "Yeni sekme \"Bilgisayarım\": cihaz özellikleri; kopyalanabilir ve dosyaya kaydedilebilir.",
                "Yeni sekme \"Mavi ekran\": olay günlüğü ve Minidump dosyalarından çökmeler, Türkçe açıklama ve sebep olabilecek sürücü.",
                "Yeni sekme \"Ağdaki cihazlar\": ağ taraması, cihazlara ad verme, yeni gelen cihazı işaretleme.",
                "Yeni sekme \"Bağlantılar\": bütün bağlantılar ve portlar, karşı adresin adı, bağlantıyı kesme.",
                "Yeni sekme \"Ağ trafiği\": paket izleme, konuşmalar, içerik (yazı ve onaltılık), HTTPS site adları.",
                "Sol menü pencereye göre sıkışır; on sekiz sekme kaydırmadan sığar.");
            Head(r, "Sürüm 2.8 — 22.12.2026");
            Items(r,
                "Araçlar sekmesi Genel, Gezgin, Sistem, Hız ve disk, Ağ bölümlerine ayrıldı; satırlar sıkılaştı, kaydırma gerekmiyor.",
                "Yeni Ağ araçları: ağ bilgisi, bağlantıyı dene, IP adresini yenile, hızlı DNS (asıl DNS ayarı saklanır ve aynen döner).");
            Head(r, "Sürüm 2.7 — 22.12.2026");
            Items(r,
                "Yeni araçlar: pano geçmişi, Gezgin'in \"Bu bilgisayar\"da açılması, gizli dosyaları gösterme, fare ivmesini kapatma.",
                "Yeni hız araçları: yüksek performans güç planı, hazırda bekletme dosyasını kaldırma, tam kapanma.",
                "Yeni: internet adres önbelleğini temizleme.",
                "Araçlar sekmesi Kolaylık, Hız ve Sorun giderme bölümlerine ayrıldı.");
            Head(r, "Sürüm 2.6 — 22.12.2026");
            Items(r, "Yeni araçlar: geçici dosyaları temizleme ve yazıcı kuyruğunu temizleme. İkisi de önce ne silineceğini gösterip sorar.");
            Head(r, "Sürüm 2.5 — 21.12.2026");
            Items(r,
                "Yeni araçlar: klasik sağ tık menüsü, dosya uzantılarını gösterme, görev çubuğunda \"Görevi sonlandır\". Hepsi aynı düğmeyle kapanıp ilk haline döner.",
                "Yeni araç: görev çubuğunu yeniden başlatma.",
                "Yeni: \"Araçları eski haline getir\" düğmesi, bu sekmede açtıklarının hepsini geri alır.");
            Head(r, "Sürüm 2.4 — 21.12.2026");
            Items(r, "Yeni: Araçlar sekmesi. İlk araç, Windows 11'de saatin yanında gizlenen simgelerin hepsini tek tıkla gösterir; arka planda çalışmaz.");
            Head(r, "Sürüm 2.3 — 21.12.2026");
            Items(r, "Yeni: İsteğe bağlı \"Windows açılınca başlasın\" seçeneği. Pencere açmadan saatin yanında başlar.");
            Head(r, "Sürüm 2.2 — 21.12.2026");
            Items(r,
                "Yeni: Küçültünce saatin yanında çalışır; ölçümü durdurur, yarım saatte bir denetler ve yeni bir şey bulursa bildirir.",
                "Yeni: Kapatırken küçültmek mi kapatmak mı istediğini sorar.");
            Head(r, "Sürüm 2.1 — 21.12.2026");
            Items(r,
                "Yeni: Tarayıcı nöbeti. Oturum ve şifre dosyalarını hangi programın açtığını gösterir; varsayılan olarak kapalıdır.",
                "Yeni: Ne değişti sekmesi. Son açtığından beri olanları özetler.",
                "Yeni: Güvenlik sekmesinde \"Tanıdıklarım\" bölümü ve \"Artık tanımıyorum\".",
                "Yeni: Bütün sekmelerde arama.",
                "Hızlandı: Açılışta son taramanın listesi hemen görünür, denetim arkada daha az yük bindirerek yapılır.");
            Head(r, "Sürüm 2.0 — 21.12.2026");
            Items(r,
                "Yeni: Açık, kapalı ve riskli durumlar renkli etiketlerle gösterilir.",
                "Yeni: Listeler önem sırasına göre açılıp kapanabilen bölümlere ayrıldı.");
            Head(r, "Sürüm 1.9 — 21.12.2026");
            Items(r,
                "Yeni: Koyu tema. Sağ üstteki düğmeyle açılıp kapanır.",
                "Yeni görünüm: sekmeler sol menüye taşındı, işlemci ve bellek için gösterge çubuğu eklendi, listeler ferahladı.");
            Head(r, "Sürüm 1.8 — 21.12.2026");
            Items(r,
                "Yeni: Eklentiler sekmesi. Tarayıcı eklentilerinin izinlerini gösterir, silmeden kapatır; yeni eklenen ve izni artan Güvenlik sekmesinde görünür.",
                "Yeni: Uzaktan erişim sekmesi.",
                "Yeni: Gizli başlama yerleri (RunOnce, WMI, Winlogon ve benzerleri) Güvenlik sekmesinde denetlenir.",
                "Yeni: Windows'un geri açtığı ayarları fark eder ve yeniden kapatmayı sorar.",
                "Yeni: Asıl değerlerin ikinci kopyası kayıt defterinde saklanır.",
                "Hızlandı: İmzalar birkaç dosyada birden denetlenir. Servis durdurup başlatırken pencere donmaz.",
                "Düzeltme: Program açıkken değişen dosyanın imzasına yeniden bakılmıyordu.");
            Head(r, "Sürüm 1.7 — 21.12.2026");
            Items(r,
                "Yeni: Hafiflet sekmesine Uzak Masaüstü ve 6 Windows servisi ayarı eklendi.",
                "Yeni: Başka bilgisayarlarda da kullanılabilir. O bilgisayarda bulunmayan özellikler listede görünmez.",
                "Düzeltme: Yarım kalan bir kapatma denemesi, daha önce saklanan asıl değeri silebiliyordu.");
            Head(r, "Sürüm 1.6 — 21.12.2026");
            Items(r, "Yeni: Hafiflet sekmesinde favoriler. Sağ tıkla ekle, hepsini tek tuşla durdur ve başlat.");
            Head(r, "Sürüm 1.5 — 21.12.2026");
            Items(r,
                "Yeni: Hafiflet sekmesi. Windows özelliklerini ve mağaza uygulamalarının arka plan iznini kapatır; asıl değerleri saklar ve aynen geri getirir.");
            Head(r, "Sürüm 1.4 — 21.12.2026");
            Items(r,
                "Yeni: Güvenlik sekmesi. Son kontrolden beri eklenen ve değişen kayıtları gösterir, şüphelileri nedeniyle işaretler.",
                "Yeni: İsteğe bağlı uyarı. Yeni kayıt eklenince sorar; varsayılan olarak kapalıdır.",
                "Düzeltme: Birden çok işlemi olan görevlerin yalnızca ilk işlemine bakılıyordu.",
                "Düzeltme: Windows bileşeni (COM) çalıştıran görevler ve kısayolların seçenekleri görünmüyordu.");
            Head(r, "Sürüm 1.3 — 20.12.2026");
            Items(r,
                "Yeni: Sağ tık menüsü. Duruma göre kapat, durdur, başlat, yeniden başlat, şimdi çalıştır.",
                "Yeni: Ağ akışında bağlantı listesi: karşı adres, port numaraları, portun ne için kullanıldığı ve durumu.");
            Head(r, "Sürüm 1.2 — 20.12.2026");
            Items(r,
                "Yeni: Ağ akışı sekmesi. Programların indirme ve yükleme hızı, toplamı ve bağlantıları.",
                "Yeni: Zamanlanmış görevler kendi sekmesinde; ne zaman çalıştıkları ve son çalışmaları da görünür.");
            Head(r, "Sürüm 1.1 — 20.12.2026");
            Items(r,
                "Geri alınca sonucu ve öğenin şu anki durumu altta yazar; sekme başlığı yürürlükteki değişiklik sayısını gösterir.",
                "Düzeltme: Yalnızca yöneticinin görebildiği görevlerde \"kayıt artık yok\" denmesi yerine yönetici izni istenir.",
                "Düzeltme: Tarama sürerken yapılan değişiklik listede eski haliyle kalabiliyordu.");
            Head(r, "Sürüm 1.0 — 20.12.2026");
            Items(r, "İlk sürüm: çalışan programlar, açılışta başlayanlar, servisler ve geri alma.");
        }
        void AddLabel(string text, Font f, bool pale, int x, int y, int w, int h)
        {
            Label l = new Label { Text = text, Font = f, Tag = pale ? "soluk" : null };
            l.SetBounds(x, y, w, h);
            Controls.Add(l);
        }

        static RichTextBox AddPage(Pages tabs, string name)
        {
            Page p = new Page(name) { Padding = new Padding(12, 0, 0, 0) };
            RichTextBox r = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Theme.Now.Surface, ForeColor = Theme.Now.Text, BorderStyle = BorderStyle.None, DetectUrls = false, LanguageOption = RichTextBoxLanguageOptions.UIFonts };
            p.Controls.Add(r);
            r.HandleCreated += delegate { Theme.Scrollbars(r); };
            tabs.Add(p);
            return r;
        }

        static void Add(RichTextBox r, string text, Font f) { r.Select(r.TextLength, 0); r.SelectionFont = f; r.SelectedText = text; }
        void Head(RichTextBox r, string text) { Add(r, (r.TextLength > 0 ? "\n" : "") + text + "\n", heading); }
        void Para(RichTextBox r, string text) { Add(r, text + "\n", normal); }
        void Items(RichTextBox r, params string[] items) { foreach (string s in items) Add(r, "•  " + s + "\n", normal); }
        void Steps(RichTextBox r, params string[] items) { for (int i = 0; i < items.Length; i++) Add(r, (i + 1) + ".  " + items[i] + "\n", normal); }
        void Pair(RichTextBox r, string key, string value) { Add(r, key + ": ", bold); Add(r, value + "\n", normal); }
    }
}
