// 2.30: bagli telefonun bilgileri, uygulamalari ve dosyalari (adb). Arayuz: TelefonSayfa.cs, baglanti ve ekran: Telefon.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ArkaPlanBekcisi
{
    public class PhoneApp
    {
        public string Package = "", Name = "", Version = "", Path = "";
        public long Size;                   // yalnizca ana APK; bilinmiyorsa 0
        public DateTime Installed;
        public bool User, Off, Menu;        // kullanici kurmus; devre disi; uygulama menusunde gorunuyor
        public bool Needed;                 // onsuz telefon acilmayabilir ya da kullanilamaz: dokunulmaz
        /// Kullanicinin taniyacagi bir uygulama; degilse sistem parcasi
        public bool Familiar { get { return User || Menu || Name != "" && !Needed; } }
        public string Label { get { return Name != "" ? Name : Package; } }
    }

    public class PhoneFact { public string Name = "", Value = ""; }

    public static partial class PhoneScreen
    {
        /// Bekci'nin durumunu degistirdigi uygulama: "telefon-uygulama|seri|paket" = acik/kapali (asil hali)|ad|model
        public const string AppId = "telefon-uygulama|";

        static readonly Dictionary<string, string> Known = new Dictionary<string, string>
        {
            { "com.android.vending", "Google Play Store" }, { "com.google.android.youtube", "YouTube" }, { "com.google.android.gm", "Gmail" }, { "com.google.android.apps.maps", "Google Haritalar" },
            { "com.google.android.apps.photos", "Google Fotoğraflar" }, { "com.google.android.apps.docs", "Google Drive" }, { "com.google.android.googlequicksearchbox", "Google" }, { "com.google.android.music", "Google Play Müzik" },
            { "com.google.android.videos", "Google Play Filmler" }, { "com.google.android.talk", "Google Hangouts" }, { "com.google.android.feedback", "Google geri bildirim" }, { "com.google.android.webview", "Android System WebView" },
            { "com.google.android.printservice.recommendation", "Google yazdırma önerisi" }, { "com.google.android.gms", "Google Play Hizmetleri" }, { "com.google.android.tts", "Google metin okuma" }, { "com.android.chrome", "Chrome" },
            { "com.android.contacts", "Kişiler (Android)" }, { "com.android.calendar", "Takvim (Android)" }, { "com.android.mms", "Mesajlar (Android)" }, { "com.android.printspooler", "Yazdırma" },
            { "com.android.dreams.basic", "Ekran koruyucu" }, { "com.android.dreams.phototable", "Ekran koruyucu (fotoğraf)" },
            { "com.facebook.katana", "Facebook" }, { "com.facebook.appmanager", "Facebook uygulama yöneticisi" }, { "com.facebook.system", "Facebook yükleyici" }, { "com.facebook.services", "Facebook hizmetleri" }, { "com.instagram.android", "Instagram" }, { "com.whatsapp", "WhatsApp" },
            { "com.skype.raider", "Skype" }, { "com.microsoft.office.excel", "Microsoft Excel" }, { "com.microsoft.office.word", "Microsoft Word" }, { "com.microsoft.office.powerpoint", "Microsoft PowerPoint" }, { "com.microsoft.office.onenote", "Microsoft OneNote" }, { "com.microsoft.skydrive", "Microsoft OneDrive" }, { "com.linkedin.android", "LinkedIn" },
            { "com.netflix.mediaclient", "Netflix" }, { "com.netflix.partner.activation", "Netflix kurulumu" }, { "com.spotify.music", "Spotify" }, { "com.deezer.android.partner", "Deezer" }, { "flipboard.boxer.app", "Briefing (Flipboard)" },
            { "com.sec.android.app.samsungapps", "Galaxy Store" }, { "com.sec.android.widgetapp.samsungapps", "Galaxy Store araç takımı" }, { "com.sec.android.app.sbrowser", "Samsung İnternet" }, { "com.sec.android.app.shealth", "Samsung Health" }, { "com.sec.android.app.dictionary", "Samsung Sözlük" },
            { "com.sec.android.daemonapp", "Hava durumu araç takımı" }, { "com.samsung.android.weather", "Hava durumu" }, { "com.samsung.android.email.provider", "Samsung E-posta" }, { "com.samsung.android.app.memo", "Samsung Notlar (Memo)" }, { "com.samsung.android.app.notes", "Samsung Notes" }, { "com.samsung.android.scloud", "Samsung Cloud" },
            { "com.samsung.android.samsungpass", "Samsung Pass" }, { "com.samsung.android.spayfw", "Samsung Pay" }, { "com.samsung.android.spay", "Samsung Pay" }, { "com.samsung.android.voicewakeup", "Sesle uyandırma" }, { "com.samsung.voiceserviceplatform", "S Voice" }, { "com.samsung.svoice.sync", "S Voice eşitleme" },
            { "com.samsung.android.bixby.agent", "Bixby" }, { "com.samsung.android.game.gamehome", "Game Launcher" }, { "com.samsung.android.game.gametools", "Game Tools" }, { "com.enhance.gameservice", "Samsung oyun hizmeti" }, { "com.samsung.knox.securefolder", "Güvenli Klasör" }, { "com.samsung.android.app.mirrorlink", "MirrorLink" },
            { "com.samsung.android.app.watchmanagerstub", "Galaxy Wearable" }, { "com.samsung.android.beaconmanager", "Samsung yakındaki cihazlar" }, { "com.samsung.storyservice", "Galeri hikâyeleri" }, { "com.samsung.upsmtheme", "Ultra güç tasarrufu teması" }, { "com.sec.android.emergencylauncher", "Acil durum modu ekranı" }, { "com.sec.app.samsungprintservice", "Samsung yazdırma" },
            { "com.dsi.ant.service.socket", "ANT+ hizmeti" }, { "com.dsi.ant.plugins.antplus", "ANT+ eklentileri" }, { "com.osp.app.signin", "Samsung hesabı" }, { "com.samsung.android.themestore", "Galaxy Themes" }, { "com.samsung.android.oneconnect", "SmartThings" }, { "com.samsung.android.fmm", "Telefonumu Bul" },
            { "com.android.settings", "Ayarlar" }, { "com.android.systemui", "Sistem arayüzü" }, { "com.wssyncmldm", "Yazılım güncelleme" }
        };

        // Kapatilirsa telefon acilmayabilir, dokunulamayabilir ya da bilgisayardan bir daha ulasilamaz
        static readonly HashSet<string> Vital = new HashSet<string>
        {
            "android", "com.android.systemui", "com.android.settings", "com.android.shell", "com.android.phone", "com.android.server.telecom", "com.android.packageinstaller", "com.google.android.packageinstaller",
            "com.android.permissioncontroller", "com.google.android.permissioncontroller", "com.google.android.gms", "com.google.android.gsf", "com.android.externalstorage", "com.android.mtp", "com.android.bluetooth", "com.android.nfc", "com.android.keychain", "com.android.certinstaller",
            "com.android.inputdevices", "com.android.location.fused", "com.android.incallui", "com.samsung.android.incallui", "com.android.defcontainer", "com.android.se", "com.android.vpndialogs", "com.android.documentsui", "com.google.android.documentsui",
            "com.samsung.android.framework.res", "com.samsung.android.MtpApplication", "com.sec.usbsettings", "com.sec.phone", "com.samsung.android.fingerprint.service", "com.samsung.android.biometrics.app.setting", "com.samsung.sec.android.application.csc", "com.google.android.setupwizard", "com.sec.android.app.SecSetupWizard"
        };
        static readonly string[] VitalStarts =
        {
            "com.android.providers.", "com.google.android.providers.", "com.samsung.android.provider", "com.sec.android.provider", "com.samsung.android.knox.", "com.android.networkstack", "com.google.android.networkstack", "com.android.wifi", "com.google.android.wifi",
            "com.android.modulemetadata", "com.google.android.modulemetadata", "com.android.internal.", "com.android.overlay", "com.qualcomm.", "com.qti.", "com.mediatek.", "com.sec.epdg", "com.sec.ims"
        };

        static bool IsPackage(string s) { return Regex.IsMatch(s, @"^[A-Za-z0-9_]+(\.[A-Za-z0-9_]+)*$"); }

        /// "@ad" satirlariyla ayrilmis cikti
        static Dictionary<string, string[]> Parts(string text)
        {
            Dictionary<string, List<string>> all = new Dictionary<string, List<string>>();
            List<string> now = null;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (Regex.IsMatch(line, @"^@[a-z0-9]+$")) { all[line.Substring(1)] = now = new List<string>(); continue; }
                if (now != null && line.Trim() != "") now.Add(line);
            }
            return all.ToDictionary(x => x.Key, x => x.Value.ToArray());
        }

        static string[] Of(Dictionary<string, string[]> d, string key) { string[] v; return d.TryGetValue(key, out v) ? v : new string[0]; }

        static IEnumerable<string> Packages(string[] lines) { return lines.Select(x => x.Trim()).Where(x => x.StartsWith("package:")).Select(x => x.Substring(8)); }

        /// Uygulamalarin hepsi (yavas); okunamadiysa null
        public static List<PhoneApp> ReadApps(Phone p)
        {
            Dictionary<string, string[]> d = Parts(Shell(p,
                "P='cmd package'; [ $(getprop ro.build.version.sdk) -lt 24 ] && P=pm; echo @u; $P list packages --user 0 -3; echo @d; $P list packages --user 0 -d; echo @f; $P list packages --user 0 -f; " +
                "echo @h; $P resolve-activity --brief -c android.intent.category.HOME -a android.intent.action.MAIN 2>/dev/null; echo @i; settings get secure default_input_method; " +
                "echo @s; $P list packages --user 0 -f | sed 's/^package://;s/=[^=]*$//' | xargs stat -c '%s %n' 2>/dev/null; " +
                "echo @v; dumpsys package packages | grep -E '^  Package .|versionName=|firstInstallTime='; echo @son", 60000));
            if (!d.ContainsKey("son") || Of(d, "f").Length == 0) return null;
            Dictionary<string, PhoneApp> all = new Dictionary<string, PhoneApp>();
            foreach (string s in Packages(Of(d, "f")))
            {
                int cut = s.LastIndexOf('=');       // yeni Android'de yolda da "=" olur
                string pkg = cut < 0 ? "" : s.Substring(cut + 1);
                if (IsPackage(pkg)) all[pkg] = new PhoneApp { Package = pkg, Path = s.Substring(0, cut) };
            }
            PhoneApp a;
            foreach (string s in Packages(Of(d, "u"))) if (all.TryGetValue(s, out a)) a.User = true;
            foreach (string s in Packages(Of(d, "d"))) if (all.TryGetValue(s, out a)) a.Off = true;
            Dictionary<string, long> sizes = new Dictionary<string, long>();
            foreach (string s in Of(d, "s"))
            {
                int sp = s.IndexOf(' ');
                long n;
                if (sp > 0 && long.TryParse(s.Substring(0, sp), out n)) sizes[s.Substring(sp + 1).Trim()] = n;
            }
            HashSet<string> done = new HashSet<string>();
            a = null;
            foreach (string s in Of(d, "v"))
            {
                Match m = Regex.Match(s, @"^  Package \[(.+?)\]");
                if (m.Success) { if (!all.TryGetValue(m.Groups[1].Value, out a) || !done.Add(a.Package)) a = null; continue; }  // sonda guncellenmis sistem uygulamalarinin eski hali yinelenir
                if (a == null) continue;
                string t = s.Trim();
                DateTime when;
                if (t.StartsWith("versionName=") && a.Version == "") a.Version = t.Substring(12);
                if (t.StartsWith("firstInstallTime=") && DateTime.TryParse(t.Substring(17), CultureInfo.InvariantCulture, DateTimeStyles.None, out when)) a.Installed = when;
            }
            string home = Of(d, "h").Select(x => x.Trim()).LastOrDefault(x => x.Contains("/")) ?? "", keys = Of(d, "i").FirstOrDefault() ?? "";
            bool known = Regex.IsMatch(home.Trim(), @"^[\w.]+/[\w.$]+$");     // eski Android ana ekrani soylemez
            foreach (PhoneApp x in all.Values)
            {
                sizes.TryGetValue(x.Path, out x.Size);
                Known.TryGetValue(x.Package, out x.Name);
                if (x.Name == null) x.Name = "";
                x.Needed = Vital.Contains(x.Package) || !x.User && VitalStarts.Any(v => x.Package.StartsWith(v, StringComparison.Ordinal)) || (known ? home.Trim().StartsWith(x.Package + "/") : !x.User && x.Package.Contains("launcher")) || keys.Trim().StartsWith(x.Package + "/");
            }
            foreach (KeyValuePair<string, string> n in ParseNames(Run("--serial=\"" + p.Serial + "\" --list-apps", true, 60000, false, true), new HashSet<string>(all.Keys)))
            {
                all[n.Key].Name = n.Value;
                all[n.Key].Menu = true;
            }
            foreach (PhoneApp x in all.Values.Where(x => x.Name == ""))
            {
                string kept = Kept.Get(AppId + p.Id + "|" + x.Package);
                if (kept != null) x.Name = kept.Split('|')[1];
            }
            return all.Values.ToList();
        }

        /// scrcpy --list-apps: " - Ad   paket"; ad uzunsa paket alt satirda
        public static Dictionary<string, string> ParseNames(string text, HashSet<string> packages)
        {
            Dictionary<string, string> names = new Dictionary<string, string>();
            string open = null;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd();
                Match m = Regex.Match(line, @"^ [*-] (.+)$");
                if (m.Success)
                {
                    string body = m.Groups[1].Value;
                    int cut = body.LastIndexOf(' ');
                    open = null;
                    if (cut > 0 && packages.Contains(body.Substring(cut + 1))) names[body.Substring(cut + 1)] = body.Substring(0, cut).Trim();
                    else open = body.Trim();
                }
                else if (open != null && packages.Contains(line.Trim())) { names[line.Trim()] = open; open = null; }
            }
            return names;
        }

        // ---- Telefon bilgisi ----
        /// Okunamadiysa null
        public static List<PhoneFact> ReadFacts(Phone p)
        {
            Dictionary<string, string[]> d = Parts(Shell(p, "echo @marka; getprop ro.product.manufacturer; echo @model; getprop ro.product.model; echo @android; getprop ro.build.version.release; echo @yama; getprop ro.build.version.security_patch; " +
                "echo @pil; dumpsys battery; echo @yer; df -k /data 2>/dev/null || df /data; echo @ekran; wm size; echo @acik; cat /proc/uptime; echo @bellek; grep -E 'MemTotal|MemAvailable' /proc/meminfo; echo @foto; du -sk /sdcard/DCIM 2>/dev/null; echo @son", 40000));
            if (!d.ContainsKey("son") || Of(d, "model").Length == 0) return null;
            List<PhoneFact> all = new List<PhoneFact>();
            Action<string, string> add = (n, v) => { if (!string.IsNullOrEmpty(v)) all.Add(new PhoneFact { Name = n, Value = v }); };
            string brand = (Of(d, "marka").FirstOrDefault() ?? "").Trim(), model = Of(d, "model")[0].Trim();
            add("Telefon", (brand == "" ? "" : char.ToUpper(brand[0], CultureInfo.InvariantCulture) + brand.Substring(1) + " ") + model);
            add("Bağlantı", p.Wireless ? "Kablosuz (" + p.Serial.Split(':')[0] + ")" : "USB kablosu");
            string patch = (Of(d, "yama").FirstOrDefault() ?? "").Trim();
            DateTime day;
            add("Android sürümü", (Of(d, "android").FirstOrDefault() ?? "").Trim() + (DateTime.TryParseExact(patch, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) ? " (son güvenlik yaması " + day.ToString("dd.MM.yyyy") + ")" : ""));
            string battery = string.Join("\n", Of(d, "pil"));
            int level = Number(battery, "level"), heat = Number(battery, "temperature"), state = Number(battery, "status");
            string source = Regex.IsMatch(battery, @"AC powered: true") ? "prizde" : Regex.IsMatch(battery, @"USB powered: true") ? "USB'de" : Regex.IsMatch(battery, @"Wireless powered: true") ? "kablosuz şarjda" : "şarja takılı değil";
            if (level >= 0) add("Pil", "%" + level + ", " + source + (state == 2 ? ", şarj oluyor" : state == 5 ? ", dolu" : "") + (heat > 0 ? ", " + (heat / 10.0).ToString("0.0") + " °C" : ""));
            Match disk = Regex.Match(Of(d, "yer").LastOrDefault() ?? "", @"\s(\d+)\s+(\d+)\s+(\d+)\s+\d+%");
            if (disk.Success)
            {
                double total = double.Parse(disk.Groups[1].Value) * 1024, free = double.Parse(disk.Groups[3].Value) * 1024;
                add("Depolama", Recycle.Size((long)free) + " boş, toplam " + Recycle.Size((long)total) + (total > 0 && free / total < 0.1 ? "  (az kalmış)" : ""));
            }
            string mem = string.Join("\n", Of(d, "bellek"));
            Match whole = Regex.Match(mem, @"MemTotal:\s+(\d+)"), spare = Regex.Match(mem, @"MemAvailable:\s+(\d+)");
            if (whole.Success) add("Bellek", Recycle.Size(long.Parse(whole.Groups[1].Value) * 1024) + (spare.Success ? ", " + Recycle.Size(long.Parse(spare.Groups[1].Value) * 1024) + " kullanılabilir" : ""));
            Match photos = Regex.Match(Of(d, "foto").LastOrDefault() ?? "", @"^(\d+)\s");
            if (photos.Success) add(PhotoFact, Recycle.Size(long.Parse(photos.Groups[1].Value) * 1024));
            Match size = Regex.Match(Of(d, "ekran").LastOrDefault() ?? "", @"(\d+)x(\d+)");
            if (size.Success) add("Ekran", size.Groups[1].Value + " × " + size.Groups[2].Value);
            double up;
            if (double.TryParse((Of(d, "acik").FirstOrDefault() ?? "").Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out up))
                add("Ne zamandır açık", up >= 86400 ? (int)(up / 86400) + " gün" : up >= 3600 ? (int)(up / 3600) + " saat" : (int)(up / 60) + " dakika");
            return all;
        }
        public const string PhotoFact = "Kamera klasörü";

        // ---- Uygulama isleri. Hepsi: null = oldu, degilse kullaniciya soylenecek sebep ----
        const string Lost = "Telefon yanıt vermedi; bağlantıya bak, yeniden dene.";

        public static string SetApp(Phone p, string pkg, string label, bool wasOff, bool off)
        {
            string key = AppId + p.Id + "|" + pkg, old = Kept.Get(key);
            // Once kaydedilir: arada program kapansa da asil hali bilinsin
            if (old == null) Kept.Keep(key, (wasOff ? "kapali" : "acik") + "|" + Plain(label) + "|" + Plain(p.Model));
            string r = Shell(p, (off ? "pm disable-user --user 0 " : "pm enable --user 0 ") + pkg + " 2>&1", 30000);
            bool done = Regex.IsMatch(r, "new state: " + (off ? "disabled" : "enabled"));
            if (!done && old == null || done && old != null && old.StartsWith(off ? "kapali|" : "acik|")) Kept.Drop(key);
            return done ? null : r.Trim() == "" ? Lost : off ? "Telefon bu uygulamanın kapatılmasına izin vermedi." : "Telefon bu uygulamayı açmadı.";
        }

        static string Plain(string s) { return s.Replace('|', ' ').Replace('\t', ' '); }

        /// "Geri al" icin: uygulama asil haline. null: oldu
        public static string RestoreApp(string id, string pkg)
        {
            string v = Kept.Get(AppId + id + "|" + pkg);
            if (v == null) return null;
            string error;
            Phone p = Locate(id, out error);
            if (p == null) return error;
            string[] k = v.Split('|');
            bool off = k[0] == "kapali";
            p.Model = k[2];
            return SetApp(p, pkg, k[1], !off, off);
        }

        public static string Uninstall(Phone p, string pkg)
        {
            string r = Run("-s " + p.Serial + " uninstall " + pkg, true, 120000, true);
            if (!Regex.IsMatch(r, @"(?m)^Success")) return Explain(r);
            Kept.Drop(AppId + p.Id + "|" + pkg);
            return null;
        }

        public static string Install(Phone p, string file)
        {
            string r = Run("-s " + p.Serial + " install -r \"" + file + "\"", true, 900000, true);
            return Regex.IsMatch(r, @"(?m)^Success") ? null : Explain(r);
        }

        static readonly string[] Reasons =
        {
            "OLDER_SDK", "Uygulama, telefondakinden daha yeni bir Android istiyor.",
            "UPDATE_INCOMPATIBLE", "Telefonda aynı uygulamanın başka bir yayıncının imzaladığı hali var. Yüklemek için önce onu kaldırman gerekir (verileri silinir).",
            "VERSION_DOWNGRADE", "Telefondaki sürüm daha yeni; eskisi üzerine yüklenmez.",
            "INSUFFICIENT_STORAGE", "Telefonda yer kalmamış.",
            "NO_MATCHING_ABIS", "Bu APK telefonun işlemcisi için değil; başka çeşidini indir.",
            "MISSING_SPLIT", "Bu dosya uygulamanın yalnızca bir parçası; tek parça APK bulman gerekir.",
            "USER_RESTRICTED", "Telefon bilgisayardan yüklemeye izin vermiyor. Geliştirici seçenekleri'nde \"USB ile yükleme\"yi aç.",
            "VERIFICATION_FAILURE", "Telefonun güvenlik denetimi (Play Protect) bu uygulamayı engelledi.",
            "DEVICE_POLICY_MANAGER", "Bu uygulama telefonda \"cihaz yöneticisi\". Önce telefonda Ayarlar > Güvenlik > Cihaz yöneticileri'nden yetkisini kaldır.",
            "INVALID_APK", "Dosya bozuk ya da APK değil.", "PARSE_FAILED", "Dosya bozuk ya da APK değil."
        };

        public static string Explain(string text)
        {
            for (int i = 0; i < Reasons.Length; i += 2) if (text.Contains(Reasons[i])) return Reasons[i + 1];
            string last = text.Split('\n').Select(x => x.Trim()).LastOrDefault(x => x != "");
            return last == null ? Lost : "Telefonun yanıtı: " + last;
        }

        public static string StartApp(Phone p, string pkg)
        {
            string r = Shell(p, "C=$(cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.LAUNCHER " + pkg + " | tail -n 1); case $C in */*) am start -n $C 2>&1;; *) echo yok;; esac");
            return r.Trim() == "yok" ? "Bu uygulamanın açılacak bir ekranı yok." : r.Contains("Starting:") && !r.Contains("Error") ? null : Lost;
        }

        public static string StopApp(Phone p, string pkg) { return Shell(p, "am force-stop " + pkg + "; echo tamam").Contains("tamam") ? null : Lost; }

        public static string ClearApp(Phone p, string pkg) { return Shell(p, "pm clear --user 0 " + pkg + " 2>&1", 60000).Contains("Success") ? null : "Telefon verilerin silinmesine izin vermedi."; }

        static bool Copied(string result) { return Regex.IsMatch(result, @"\d+ files? (pushed|pulled)") && !result.Contains("error:"); }

        /// APK'yi (parcaliysa hepsini) bilgisayara kopyalar; made: olusan dosya ya da klasor
        public static string SaveApk(Phone p, PhoneApp a, string folder, out string made)
        {
            made = null;
            string[] paths = Packages(Shell(p, "pm path " + a.Package).Split('\n')).Select(x => x.Trim()).ToArray();
            if (paths.Length == 0) return Lost;
            string name = string.Join("_", (a.Label + (a.Version == "" ? "" : " " + a.Version)).Split(Path.GetInvalidFileNameChars())).Trim();
            string target = Free(Path.Combine(folder, name + (paths.Length == 1 ? ".apk" : "")));
            if (paths.Length > 1) Directory.CreateDirectory(target);
            foreach (string x in paths)
            {
                string r = Run("-s " + p.Serial + " pull \"" + x + "\" \"" + (paths.Length == 1 ? target : Path.Combine(target, x.Substring(x.LastIndexOf('/') + 1))) + "\"", true, 900000, true);
                if (!Copied(r)) return Explain(r);
            }
            made = target;
            return null;
        }

        /// Var olanin ustune yazmayan ad
        static string Free(string path)
        {
            string ext = path.EndsWith(".apk") || path.EndsWith(".png") ? path.Substring(path.Length - 4) : "", bare = path.Substring(0, path.Length - ext.Length);
            for (int i = 2; File.Exists(path) || Directory.Exists(path); i++) path = bare + " (" + i + ")" + ext;
            return path;
        }

        // ---- Dosyalar, ekran goruntusu ----
        const string Inbox = "/sdcard/Download/";

        static string Quote(string s) { return "'" + s.Replace("'", "'\\''") + "'"; }

        /// Telefonun "Download" klasorunde ayni adla duranlar
        public static List<string> Existing(Phone p, IEnumerable<string> files)
        {
            List<string> names = files.Select(Path.GetFileName).ToList(), there = new List<string>();
            foreach (string n in names) if (Shell(p, "[ -e " + Quote(Inbox + n) + " ] && echo var").Contains("var")) there.Add(n);
            return there;
        }

        public static string Send(Phone p, string file)
        {
            string r = Run("-s " + p.Serial + " push \"" + file + "\" \"" + Inbox + Path.GetFileName(file) + "\"", true, 7200000, true);
            return Copied(r) ? null : Explain(r);
        }

        public static string GetPhotos(Phone p, string folder, out string made)
        {
            made = Free(Path.Combine(folder, "Telefon fotoğrafları " + DateTime.Now.ToString("yyyy-MM-dd")));
            string r = Run("-s " + p.Serial + " pull -a /sdcard/DCIM \"" + made + "\"", true, 7200000, true);
            return Copied(r) ? null : Explain(r);
        }

        public static string Shot(Phone p, string folder, out string made)
        {
            const string temp = "/data/local/tmp/bekci-ekran.png";
            made = null;
            if (!Shell(p, "screencap -p " + temp + " && echo tamam", 30000).Contains("tamam")) return Lost;
            Directory.CreateDirectory(folder);
            string file = Free(Path.Combine(folder, "Telefon " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".png"));
            string r = Run("-s " + p.Serial + " pull " + temp + " \"" + file + "\"", true, 60000, true);
            Shell(p, "rm -f " + temp);
            if (!Copied(r)) return Explain(r);
            made = file;
            return null;
        }

        public static string Reboot(Phone p) { Run("-s " + p.Serial + " reboot", true, 30000); return null; }
    }
}
