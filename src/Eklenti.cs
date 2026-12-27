// Tarayici eklentileri: kurulu olanlar, yapabildikleri ve kaynaklari. Tarayicinin kendi ayar dosyalari yalnizca okunur.
// Kapatmak icin tarayicinin resmi "engellenen eklentiler" ilkesi kullanilir; eklenti silinmez, ilke kalkinca geri acilir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public static class Extensions
    {
        internal class Browser { public string Name, Folder, Policy; }

        // Testler gercek tarayicilara ve ilkelere dokunmasin diye degistirilebilir
        public static string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static RegistryKey PolicyRoot = Registry.LocalMachine;
        public static string PolicyPath = @"SOFTWARE\Policies\";

        // Policy bos: bu tarayicida ilkenin calistigi bilinmiyor, yalnizca gosterilir
        internal static List<Browser> Browsers()
        {
            return new List<Browser>
            {
                new Browser { Name = "Chrome", Folder = Local + @"\Google\Chrome\User Data", Policy = @"Google\Chrome" },
                new Browser { Name = "Edge", Folder = Local + @"\Microsoft\Edge\User Data", Policy = @"Microsoft\Edge" },
                new Browser { Name = "Brave", Folder = Local + @"\BraveSoftware\Brave-Browser\User Data", Policy = @"BraveSoftware\Brave" },
                new Browser { Name = "Vivaldi", Folder = Local + @"\Vivaldi\User Data" },
                new Browser { Name = "Yandex", Folder = Local + @"\Yandex\YandexBrowser\User Data" },
                new Browser { Name = "Opera", Folder = Roaming + @"\Opera Software" },
            };
        }

        // ---- JSON yardimcilari ----
        static Dictionary<string, object> Map(object o, string key) { Dictionary<string, object> d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(key, out v) ? v as Dictionary<string, object> : null; }
        static object Get(object o, string key) { Dictionary<string, object> d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(key, out v) ? v : null; }
        static string Str(object o, string key) { return Get(o, key) as string ?? ""; }
        static List<string> Strings(object o)
        {
            List<string> l = new List<string>();
            object[] a = o as object[];
            if (a != null) foreach (object x in a) if (x is string) l.Add((string)x);
            return l;
        }

        static object Json(string file)
        {
            try
            {
                // Tarayici acikken de okunabilsin
                using (FileStream s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                    return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 1000 }.DeserializeObject(r.ReadToEnd());
            }
            catch (IOException) { return null; }                // o an yaziliyor ya da yok
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }          // bozuk ya da yarim yazilmis
            catch (InvalidOperationException) { return null; }
        }

        // ---- Listeleme ----
        public static List<Entry> List()
        {
            List<Entry> all = new List<Entry>();
            foreach (Browser b in Browsers())
            {
                if (!Directory.Exists(b.Folder)) continue;
                foreach (string profile in Directory.GetDirectories(b.Folder))
                {
                    Dictionary<string, object> found = new Dictionary<string, object>();
                    foreach (string f in new[] { "Preferences", "Secure Preferences" })
                    {
                        Dictionary<string, object> s = File.Exists(profile + "\\" + f) ? Map(Map(Json(profile + "\\" + f), "extensions"), "settings") : null;
                        if (s != null) foreach (KeyValuePair<string, object> x in s) if (x.Value is Dictionary<string, object>) found[x.Key] = x.Value;
                    }
                    foreach (KeyValuePair<string, object> x in found)
                    {
                        Entry e = Make(b, profile, x.Key, x.Value);
                        if (e != null) all.Add(e);
                    }
                }
            }
            Firefox(all);
            return all;
        }

        static Entry Make(Browser b, string profile, string id, object x)
        {
            object place = Get(x, "location");
            int location = place is int ? (int)place : 0;
            // 5 ve 10: tarayicinin kendi parcalari. 0: kaldirilmis eklentinin kalintisi.
            if (location == 0 || location == 5 || location == 10) return null;
            string path = Str(x, "path");
            if (path != "" && !Path.IsPathRooted(path)) path = profile + @"\Extensions\" + path;
            object manifest = Map(x, "manifest") ?? (path == "" ? null : Json(path + @"\manifest.json"));
            if (manifest == null) return null;

            string update = Str(manifest, "update_url"), source;
            List<string> alarms = new List<string>();
            bool store = update.StartsWith("https://clients2.google.com/", StringComparison.OrdinalIgnoreCase) || update.StartsWith("https://edge.microsoft.com/", StringComparison.OrdinalIgnoreCase) || true.Equals(Get(x, "from_webstore"));
            if (location == 4 || location == 8) { source = "Klasörden yüklenmiş"; alarms.Add("Mağazadan değil, bilgisayardaki bir klasörden yüklenmiş"); }
            else if (location == 7 || location == 9) { source = "İlkeyle zorla kurulmuş"; alarms.Add("Ayar zorlanarak kurulmuş; tarayıcıdan kaldırılamaz"); }
            else if (location == 6 && store) source = "Mağaza (bir program ekledi)";
            else if (location == 1 && store) source = "Mağaza";
            else { source = "Bir program ekledi"; alarms.Add("Mağazadan değil, bilgisayardaki bir program eklemiş"); }

            object active = Map(x, "active_permissions") ?? Map(x, "granted_permissions");
            List<string> hosts = Strings(Get(active, "explicit_host"));
            hosts.AddRange(Strings(Get(active, "scriptable_host")));
            bool blocked = Blocked(b, id), off = blocked || OffByUser(x);
            Entry e = Create(b.Name, Path.GetFileName(profile), id, Text(Str(manifest, "name"), manifest, path), Str(manifest, "version"), source, Strings(Get(active, "api")), hosts, off, alarms);
            if (b.Policy == null) e.Locked = "Bu eklenti buradan kapatılamaz; " + b.Name + " içinde eklentiler sayfasından kapat.";
            else if (off && !blocked) e.Locked = "Bu eklenti " + b.Name + " içinden kapatılmış; açmak istersen oradan aç.";
            return e;
        }

        // Kapatma nedenleri tarayicida sayi ya da sayi listesidir. 65536 "ilke engelledi": onu ilkeden okuyoruz.
        static bool OffByUser(object x)
        {
            object r = Get(x, "disable_reasons"), state = Get(x, "state");
            object[] list = r as object[] ?? (r is int ? new[] { r } : new object[0]);
            foreach (object o in list) if (o is int && ((int)o & ~65536) != 0) return true;
            return r == null && state is int && (int)state == 0;
        }

        /// "__MSG_appName__" gibi adlar eklentinin dil dosyasindadir
        static string Text(string name, object manifest, string path)
        {
            Match m = Regex.Match(name, "^__MSG_(.+)__$");
            if (!m.Success || path == "") return name;
            Dictionary<string, object> all = Json(path + @"\_locales\" + Str(manifest, "default_locale") + @"\messages.json") as Dictionary<string, object>;
            if (all != null) foreach (KeyValuePair<string, object> x in all) if (x.Key.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) return Str(x.Value, "message");
            return name;
        }

        static readonly string[][] Powers =
        {
            new[] { "debugger", "tarayıcıyı tamamen yönetebilir" },
            new[] { "cookies", "çerezleri (açık oturumlarını) okuyabilir" },
            new[] { "webRequest", "internet trafiğini görebilir" },
            new[] { "proxy", "internet trafiğini başka yere yönlendirebilir" },
            new[] { "nativeMessaging", "bilgisayardaki bir programla konuşabilir" },
            new[] { "clipboardRead", "panoyu okuyabilir" },
            new[] { "history", "gezinti geçmişini okuyabilir" },
            new[] { "management", "diğer eklentileri yönetebilir" },
            new[] { "desktopCapture", "ekranı kaydedebilir" },
            new[] { "tabCapture", "sekmeyi kaydedebilir" },
            new[] { "tabs", "açık sekmelerin adresini görebilir" },
            new[] { "downloads", "dosya indirebilir" },
        };

        static bool Everywhere(string host) { return host == "<all_urls>" || Regex.IsMatch(host, @"^(\*|https?)://\*/"); }

        static Entry Create(string browser, string profile, string id, string name, string version, string source, List<string> api, List<string> hosts, bool off, List<string> alarms)
        {
            bool every = hosts.Exists(Everywhere);
            List<string> can = new List<string>();
            if (every) can.Add("bütün sitelerde gördüklerini ve yazdıklarını okuyabilir");
            foreach (string[] p in Powers) if (api.Contains(p[0])) can.Add(p[1]);
            List<string> some = new List<string>();
            if (!every) foreach (string h in hosts) { string s = Regex.Replace(h, @"^[^:]+://|/.*$", ""); if (s != "" && !some.Contains(s)) some.Add(s); }
            some.Sort(StringComparer.Ordinal);
            if (some.Count > 0) can.Add("şu sitelere erişebilir: " + string.Join(", ", some.ToArray()));
            int power = api.Contains("debugger") || api.Contains("proxy") || every && api.Contains("cookies") ? 3 : every || api.Contains("cookies") && some.Count > 0 ? 2 : 1;
            return new Entry
            {
                Kind = Kind.Eklenti, Id = browser + "|" + profile + "|" + id, Name = name == "" ? id : name, Publisher = source, Signed = true, Power = power, When = browser + (profile == "Default" ? "" : " (" + profile + ")"),
                Command = can.Count == 0 ? "Özel bir izni yok" : char.ToUpper(can[0][0]) + string.Join(", ", can.ToArray()).Substring(1),
                State = off ? States.Kapali : States.Acik, Alarms = off ? new List<string>() : alarms,
                Info = new Info
                {
                    Advice = Advice.SanaBagli,
                    Text = (power == 3 ? "Çok güçlü izinleri var: kötü niyetli olsa hesaplarına girebilirdi. Yalnızca güvendiğin ve kullandığın eklenti açık kalsın." : power == 2 ? "Sitelerde yazdıklarını görebilir. Kullanmıyorsan kapat." : "İzinleri sınırlı.") +
                        (version == "" ? "" : " Sürüm " + version + ".") + " Kaynak: " + source + "."
                }
            };
        }

        static void Firefox(List<Entry> all)
        {
            string root = Roaming + @"\Mozilla\Firefox\Profiles";
            if (!Directory.Exists(root)) return;
            foreach (string profile in Directory.GetDirectories(root))
            {
                object[] addons = Get(Json(profile + @"\extensions.json"), "addons") as object[];
                if (addons == null) continue;
                foreach (object x in addons)
                {
                    if (Str(x, "type") != "extension" || !Str(x, "location").StartsWith("app-profile") && !Str(x, "location").StartsWith("winreg")) continue;
                    object p = Map(x, "userPermissions"), signed = Get(x, "signedState");
                    List<string> alarms = new List<string>();
                    if (!(signed is int) || (int)signed <= 0) alarms.Add("Mozilla onayı yok");
                    if (Str(x, "location").StartsWith("winreg")) alarms.Add("Mağazadan değil, bilgisayardaki bir program eklemiş");
                    Entry e = Create("Firefox", Path.GetFileName(profile), Str(x, "id"), Str(Map(x, "defaultLocale"), "name"), Str(x, "version"), alarms.Count == 0 ? "Mağaza" : "Mağaza dışı", Strings(Get(p, "permissions")), Strings(Get(p, "origins")), !true.Equals(Get(x, "active")), alarms);
                    e.When = "Firefox";
                    e.Locked = "Bu eklenti buradan kapatılamaz; Firefox içinde eklentiler sayfasından kapat.";
                    all.Add(e);
                }
            }
        }

        // ---- Acma kapama ----
        static string Place(Browser b) { return PolicyPath + b.Policy + @"\ExtensionInstallBlocklist"; }

        static bool Blocked(Browser b, string id)
        {
            if (b.Policy == null) return false;
            using (RegistryKey k = PolicyRoot.OpenSubKey(Place(b)))
                return k != null && Array.Exists(k.GetValueNames(), n => id.Equals(k.GetValue(n) as string));
        }

        public static string Read(string id) { Entry e = List().Find(x => x.Id == id); return e == null ? States.Yok : e.State; }

        /// Ilke butun profillere uygulanir. Baskasinin yazdigi satirlara dokunulmaz.
        public static void Write(string id, string state)
        {
            string[] p = id.Split('|');
            Browser b = Browsers().Find(x => x.Name == p[0]);
            if (b == null || b.Policy == null || !Regex.IsMatch(p[2], "^[a-p]{32}$")) throw new InvalidOperationException("Bu eklenti buradan değiştirilemez; tarayıcının eklentiler sayfasını kullan.");
            string place = Place(b);
            if (state == States.Kapali)
            {
                if (Blocked(b, p[2])) return;
                using (RegistryKey k = PolicyRoot.CreateSubKey(place))
                {
                    int n = 1;
                    while (k.GetValue(n.ToString()) != null) n++;
                    k.SetValue(n.ToString(), p[2], RegistryValueKind.String);
                }
                if (!Blocked(b, p[2])) throw new InvalidOperationException("Windows değişikliği kabul etmedi.");
                return;
            }
            if (!Blocked(b, p[2])) throw new InvalidOperationException("Bu eklenti " + b.Name + " içinden kapatılmış; oradan aç.");
            bool empty;
            using (RegistryKey k = PolicyRoot.OpenSubKey(place, true))
            {
                foreach (string n in k.GetValueNames()) if (p[2].Equals(k.GetValue(n) as string)) k.DeleteValue(n);
                empty = k.ValueCount == 0 && k.SubKeyCount == 0;
            }
            if (empty) PolicyRoot.DeleteSubKey(place, false);
        }
    }
}
