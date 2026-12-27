// Bilinen programlar icin oneri ve aciklama. Yeni program tanitmak icin Table'a satir ekleyin.
using System;

namespace ArkaPlanBekcisi
{
    public enum Advice { Bilinmiyor, Dokunma, Kalsin, SanaBagli, Kapatilabilir }

    public class Info
    {
        public Advice Advice;
        public string Text;

        public string Short
        {
            get
            {
                switch (Advice)
                {
                    case Advice.Dokunma: return "Dokunma";
                    case Advice.Kalsin: return "Kalsın";
                    case Advice.SanaBagli: return "Sana bağlı";
                    case Advice.Kapatilabilir: return "Kapatılabilir";
                    default: return "Tanımıyorum";
                }
            }
        }
    }

    public static class Knowledge
    {
        struct Row { public string[] Words; public Advice Advice; public string Text; }
        static Row R(string words, Advice a, string text) { return new Row { Words = words.Split('|'), Advice = a, Text = text }; }

        // Ilk eslesen satir gecerlidir. Aranan sozcukler kucuk harfle, "ad + dosya yolu" icinde aranir.
        static readonly Row[] Table =
        {
            // Guvenlik programlari ve suruculer
            R(@"securityhealth|\windows defender\", Advice.Dokunma, "Windows Güvenliği (antivirüs). Açık kalmalı."),
            R(@"\avast|\avg\|kaspersky|bitdefender|\eset\|malwarebytes|norton|mcafee", Advice.Dokunma, "Antivirüs programı. Kapatmak yerine, istemiyorsan Windows ayarlarından kaldır."),
            R("intelgraphicssoftware|intelarcsoftware", Advice.SanaBagli, "Intel ekran kartının ayar programı. Ekran kartı bu olmadan da çalışır; yalnızca Intel ayar penceresi ve oradaki özel ayarlar etkilenir."),
            R("rtkbtman", Advice.Dokunma, "Realtek Bluetooth sürücüsünün parçası. Kapatılırsa Bluetooth aygıtların sorun çıkarabilir."),
            R(@"\driverstore\|\system32\drivers\", Advice.Dokunma, "Donanım sürücüsünün parçası. Kapatmak donanımı ya da korumalı video oynatmayı bozabilir, kazancı da azdır."),
            R("rtkaud|realtek|nvdisplay|nvcontainer|amdfendr|atiesrxx", Advice.Dokunma, "Ses ya da ekran kartı sürücüsünün parçası."),

            // Mehmet Isik'in programlari
            R("arkaplanbekcisi", Advice.Kalsin, "Bu program."),
            R("lhm-panel", Advice.Kalsin, "LHM Panel. Kapatırsan donanım bilgileri telefona gitmez."),
            R("sesmerkezi", Advice.Kalsin, "Ses Merkezi: ses ayarlarını yöneten program."),
            R("scyroxprofil", Advice.Kalsin, "Scyrox Profil. Kapatırsan mouse profili oyuna göre değişmez."),
            R(@"\indirici\", Advice.SanaBagli, "İndirici adlı indirme programı."),

            R("librehardwaremonitor", Advice.Kalsin, "Sıcaklık ve donanım bilgilerini okur. LHM Panel bilgileri buradan alır."),

            // Guncelleyiciler
            R("googleupdater|googleupdate", Advice.Kalsin, "Chrome'u güncel tutar. Kısa çalışıp kapanır; güvenlik güncellemeleri için açık kalması iyi olur."),
            R("googlechromeelevation", Advice.Kalsin, "Chrome'un güncelleme ve şifre koruma yardımcısı. Yalnızca gerektiğinde çalışır."),
            R("platformexperiencehelper|platform_experience", Advice.Kapatilabilir, "Tarayıcının öneri ve tanıtım yardımcısı. Tarayıcının çalışması için gerekmez."),
            R("jusched|java update", Advice.Kapatilabilir, "Java güncelleyicisi. Kapatırsan Java'yı ara sıra elle güncelle; Java kullanmıyorsan tamamen kaldırabilirsin."),
            R("logilda|logi_download|logidownload", Advice.Kapatilabilir, "Logitech'in program indirme önerisi. Mouse ve klavye bunsuz çalışır."),

            // Uygulamalar
            R("chrome remote desktop|remoting_host|chromoting", Advice.SanaBagli, "Chrome Uzaktan Masaüstü: bu bilgisayara uzaktan bağlanmayı sağlar. Uzaktan bağlanmıyorsan kapat; hem güvenlik hem bellek kazanırsın."),
            R("utorrent|bittorrent", Advice.Kapatilabilir, "Torrent programı. Açılışta başlaması gerekmez, gerektiğinde açarsın."),
            R("steamservice", Advice.Kalsin, "Steam'in yardımcı servisi. Yalnızca Steam açıkken çalışır; oyun kurarken gerekir."),
            R(@"\steam\", Advice.SanaBagli, "Steam. Açılışta başlaması gerekmez; oyun açınca kendisi başlar."),
            R("discordsystemhelper", Advice.Kalsin, "Discord'un yardımcı servisi. Yalnızca gerektiğinde çalışır."),
            R("discord", Advice.SanaBagli, "Discord. Açılışta başlamazsa, sen açana kadar mesaj bildirimi gelmez."),
            R("googledrivefs", Advice.SanaBagli, "Google Drive. Kapalıyken dosyalar eşitlenmez."),
            R("onedrive", Advice.SanaBagli, "OneDrive. Kapalıyken dosyalar eşitlenmez ve yedeklenmez."),
            R("idman|idmmsghost|internet download manager", Advice.SanaBagli, "Internet Download Manager. Kapalıyken indirmeleri yakalamayabilir; gerektiğinde açarsın."),
            R("bluestacks", Advice.Kapatilabilir, "BlueStacks'in (Android oyun programı) arka plan yardımcısı. BlueStacks açılınca kendi parçalarını başlatır."),
            R("ubisoft", Advice.SanaBagli, "Ubisoft oyun programının parçası. Ubisoft oyunu oynamıyorsan gerekmez."),
            R("epicgames|easyanticheat|battleye", Advice.SanaBagli, "Oyun programı ya da hile koruması. Koruma servisleri yalnızca oyun açıkken çalışır; kapatırsan oyun açılmayabilir."),
            R("spotify", Advice.SanaBagli, "Spotify. Açılışta başlaması gerekmez."),
            R("whatsapp", Advice.SanaBagli, "WhatsApp. Kapalıyken bilgisayarda mesaj bildirimi gelmez."),
            R("voicemeeter", Advice.Kalsin, "Ses karıştırıcı. Ses ayarların buna bağlıysa kapatınca ses gelmeyebilir."),
            R("inputdirector", Advice.SanaBagli, "Klavye ve mouse'u iki bilgisayarda birden kullanma programı. Kullanmıyorsan gerekmez."),
            R("teams", Advice.SanaBagli, "Microsoft Teams. Kullanmıyorsan açılışta başlaması gerekmez."),
            R("msedge", Advice.SanaBagli, "Microsoft Edge tarayıcısı."),
            R(@"\chrome.exe", Advice.SanaBagli, "Google Chrome. Her sekme ve eklenti ayrı yer tutar; kullanmadığın sekmeleri ve eklentileri kapatmak en büyük kazançtır."),
            R(@"\python", Advice.SanaBagli, "Python ile yazılmış bir program çalışıyor. Hangisi olduğunu bilmiyorsan kapatmadan önce açık programlarına bak."),
            R(@"\claude", Advice.SanaBagli, "Claude yapay zekâ programı."),
            R(@"\.vscode\|\microsoft vs code\", Advice.SanaBagli, "Visual Studio Code'un ya da eklentilerinin parçası. VS Code kapanınca o da kapanır."),
        };

        public static Info Find(string name, string file, string command)
        {
            string text = (name + " " + file + " " + command).ToLowerInvariant();
            foreach (Row r in Table)
                foreach (string w in r.Words)
                    if (text.Contains(w)) return new Info { Advice = r.Advice, Text = r.Text };
            return new Info { Advice = Advice.Bilinmiyor, Text = "Bu programı tanımıyorum. Kapatmadan önce adını internette araştır ya da bir yapay zekâya sor." };
        }
    }
}
