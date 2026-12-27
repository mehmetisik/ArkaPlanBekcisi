// Son taramanin kopyasi. Iki isi vardir: acilista listeleri hemen gostermek ve o zamandan beri ne degistigini bulmak.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace ArkaPlanBekcisi
{
    /// Satirlari sekmeyle ayrilmis alanlardan okuyup yazar; alanin icindeki sekme ve satir sonu bozulmaz
    public static class Fields
    {
        public static string Join(params string[] all) { return string.Join("\t", Array.ConvertAll(all, s => (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n"))); }

        public static string[] Split(string line)
        {
            return Array.ConvertAll(line.Split('\t'), s =>
            {
                if (s.IndexOf('\\') < 0) return s;
                StringBuilder b = new StringBuilder();
                for (int i = 0; i < s.Length; i++)
                {
                    if (s[i] != '\\' || i + 1 == s.Length) { b.Append(s[i]); continue; }
                    char c = s[++i];
                    b.Append(c == 't' ? '\t' : c == 'r' ? '\r' : c == 'n' ? '\n' : c);
                }
                return b.ToString();
            });
        }

        /// Yarim yazilmis dosya kalmasin
        public static void Save(string file, List<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + "." + Process.GetCurrentProcess().Id + ".yeni";
            File.WriteAllLines(temp, lines.ToArray(), Encoding.UTF8);
            if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
        }

        public static string Time(DateTime t) { return t.ToString("s", CultureInfo.InvariantCulture); }
        public static DateTime Time(string s) { DateTime t; return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }
    }

    public class Happening
    {
        public const string Added = "Eklendi", Reopened = "Yeniden açıldı", Opened = "Açıldı", Changed = "Değişti", Closed = "Kapandı", Removed = "Silindi";
        public DateTime Seen;
        public string What, Id, Name, Detail, Publisher;
        public Kind Kind;
        public bool Microsoft;
        /// Bir sey calisir hale gelmis: bakmaya deger
        public bool Important { get { return What != Closed && What != Removed; } }
        public double Order { get { return Array.IndexOf(new[] { Removed, Closed, Changed, Opened, Reopened, Added }, What); } }
    }

    public class Diary
    {
        class Row { public Entry E; public bool Normal; } // Normal: yonetici olmadan da goruluyor

        readonly string file, eventsFile;
        readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
        readonly Dictionary<string, string> tweaks = new Dictionary<string, string>();
        readonly HashSet<string> kinds = new HashSet<string>();
        bool adminSeen, dirty;
        public DateTime Before;                       // onceki taramanin zamani; yoksa MinValue
        public readonly DateTime Started = DateTime.Now.AddSeconds(-1);
        public readonly List<Happening> Events = new List<Happening>(); // eskiden yeniye
        const int Most = 1000;

        public Diary(string folder)
        {
            file = Path.Combine(folder, "son-tarama.txt");
            eventsFile = Path.Combine(folder, "olanlar.txt");
            try { Load(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// Denetlenmemis eski liste: yalnizca gosterilir, islem yapilmaz
        public List<Entry> Last(bool admin)
        {
            List<Entry> l = new List<Entry>();
            foreach (Row r in rows.Values) if (admin || r.Normal) l.Add(r.E);
            return l;
        }

        static string Shown(Entry e) { return e.Kind == Kind.Eklenti ? "İzinleri değişti: " : "Çalıştırdığı şey değişti: "; }

        /// Yeni taramayi eskisiyle karsilastirir, farklari olanlar listesine ekler
        public void Compare(List<Entry> now, Dictionary<string, string> tweaksNow, Predicate<string> ours, bool admin)
        {
            bool first = rows.Count == 0;
            HashSet<string> seen = new HashSet<string>(), readable = new HashSet<string>();
            foreach (Entry e in now)
            {
                string key = Baseline.Key(e);
                seen.Add(key);
                if (e.Kind == Kind.Eklenti) readable.Add(Profile(e));
                Row old;
                bool have = rows.TryGetValue(key, out old);
                if (!first && !Watch.IsOwn(e))
                {
                    // Yeni surumle gelen tur ya da ilk yonetici taramasi topluca "Eklendi" gorunmesin
                    if (!have) { if (kinds.Contains(e.Kind.ToString()) && (!admin || adminSeen)) Add(Happening.Added, e, e.Command); }
                    else
                    {
                        string what = null, detail = "";
                        if (old.E.State != e.State)
                        {
                            what = e.State == States.Kapali ? Happening.Closed : old.E.State == States.Kapali ? Happening.Opened : Happening.Changed;
                            detail = States.Text(old.E.State) + " → " + States.Text(e.State);
                        }
                        if (Baseline.NoVersion(old.E.Command) != Baseline.NoVersion(e.Command))
                        {
                            if (what == null || what == Happening.Closed && e.State != States.Kapali) what = Happening.Changed;
                            detail += (detail == "" ? "" : ". ") + Shown(e) + e.Command;
                        }
                        if (what != null) Add(what, e, detail);
                    }
                }
                rows[key] = new Row { E = e, Normal = !admin || have && old.Normal };
            }
            foreach (string key in new List<string>(rows.Keys))
            {
                Row r = rows[key];
                if (seen.Contains(key) || !admin && !r.Normal) continue; // yalnizca yonetici gorebiliyor
                if (r.E.Kind == Kind.Eklenti && !readable.Contains(Profile(r.E)) && !first) continue; // tarayici dosyasini o an yaziyor olabilir
                Add(Happening.Removed, r.E, r.E.Command);
                rows.Remove(key);
            }
            foreach (KeyValuePair<string, string> t in tweaksNow)
            {
                string old;
                Tweak x = Tweaks.Find(t.Key);
                if (tweaks.TryGetValue(t.Key, out old) && old != t.Value && x != null && old != States.Yok && t.Value != States.Yok)
                    Events.Add(new Happening
                    {
                        Seen = DateTime.Now, Kind = Kind.Ayar, Id = t.Key, Name = x.Name, Publisher = "Windows ayarı", Detail = States.Text(old) + " → " + States.Text(t.Value),
                        What = t.Value == States.Kapali ? Happening.Closed : ours(t.Key) ? Happening.Reopened : Happening.Opened
                    });
                tweaks[t.Key] = t.Value;
            }
            kinds.UnionWith(Enum.GetNames(typeof(Kind)));
            adminSeen |= admin;
            if (Events.Count > Most) Events.RemoveRange(0, Events.Count - Most);
            Save(DateTime.Now);
        }

        static string Profile(Entry e) { string[] p = e.Id.Split('|'); return p[0] + "|" + (p.Length > 1 ? p[1] : ""); }

        void Add(string what, Entry e, string detail)
        {
            Events.Add(new Happening { Seen = DateTime.Now, What = what, Kind = e.Kind, Id = e.Id, Name = e.Name, Detail = detail, Publisher = e.Publisher, Microsoft = e.Microsoft });
        }

        // ---- Kullanicinin bu programla yaptigi degisiklik "olay" sayilmaz ----
        public void Mine(Kind kind, string id, string state)
        {
            if (kind == Kind.Ayar) { if (tweaks.ContainsKey(id)) { tweaks[id] = state; dirty = true; } return; }
            foreach (Row r in rows.Values) if (r.E.Kind == kind && r.E.Id == id) { r.E.State = state; dirty = true; }
        }

        public void Gone(Kind kind, string id)
        {
            foreach (string key in new List<string>(rows.Keys)) if (rows[key].E.Kind == kind && rows[key].E.Id == id) { rows.Remove(key); dirty = true; }
        }

        public void Flush() { if (dirty) Save(Before); }

        // ---- Dosya ----
        void Save(DateTime time)
        {
            List<string> l = new List<string> { "#zaman\t" + Fields.Time(time) };
            if (adminSeen) l.Add("#yonetici");
            foreach (string k in kinds) l.Add("#tur\t" + k);
            foreach (KeyValuePair<string, string> t in tweaks) l.Add(Fields.Join("#ayar", t.Key, t.Value));
            foreach (Row r in rows.Values)
            {
                Entry e = r.E;
                string flags = (e.Microsoft ? "M" : "") + (e.Missing ? "X" : "") + (e.Running ? "R" : "") + (e.TrustedHost ? "T" : "") + (e.Signed ? "S" : "") + (e.Host ? "H" : "") + (e.Rare ? "G" : "") + (r.Normal ? "N" : "");
                l.Add(Fields.Join(e.Kind.ToString(), e.Id, e.Name, e.Command, e.File, e.State, e.Publisher, flags, e.When, Fields.Time(e.LastRun), Fields.Time(e.NextRun), e.Power.ToString(),
                    e.Locked, string.Join("\n", e.Alarms.ToArray()), string.Join("\n", e.Commands.ToArray()), e.Info.Advice.ToString(), e.Info.Text));
            }
            Fields.Save(file, l);
            Fields.Save(eventsFile, Events.ConvertAll(h => Fields.Join(Fields.Time(h.Seen), h.What, h.Kind.ToString(), h.Id, h.Name, h.Detail, h.Publisher, h.Microsoft ? "1" : "0")));
            dirty = false;
        }

        static List<string> Lines(string s) { return s == "" ? new List<string>() : new List<string>(s.Split('\n')); }

        void Load()
        {
            if (File.Exists(eventsFile))
                foreach (string line in File.ReadAllLines(eventsFile, Encoding.UTF8))
                {
                    string[] p = Fields.Split(line);
                    Kind kind;
                    if (p.Length == 8 && Enum.TryParse(p[2], out kind)) Events.Add(new Happening { Seen = Fields.Time(p[0]), What = p[1], Kind = kind, Id = p[3], Name = p[4], Detail = p[5], Publisher = p[6], Microsoft = p[7] == "1" });
                }
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] p = Fields.Split(line);
                if (p[0] == "#zaman" && p.Length == 2) { Before = Fields.Time(p[1]); continue; }
                if (p[0] == "#yonetici") { adminSeen = true; continue; }
                if (p[0] == "#tur" && p.Length == 2) { kinds.Add(p[1]); continue; }
                if (p[0] == "#ayar" && p.Length == 3) { tweaks[p[1]] = p[2]; continue; }
                Kind kind;
                Advice advice;
                int power;
                if (p.Length != 17 || !Enum.TryParse(p[0], out kind) || !Enum.TryParse(p[15], out advice) || !int.TryParse(p[11], out power)) continue;
                Entry e = new Entry
                {
                    Kind = kind, Id = p[1], Name = p[2], Command = p[3], File = p[4], State = p[5], Publisher = p[6], When = p[8], LastRun = Fields.Time(p[9]), NextRun = Fields.Time(p[10]), Power = power,
                    Locked = p[12] == "" ? null : p[12], Alarms = Lines(p[13]), Commands = Lines(p[14]), Info = new Info { Advice = advice, Text = p[16] },
                    Microsoft = p[7].Contains("M"), Missing = p[7].Contains("X"), Running = p[7].Contains("R"), TrustedHost = p[7].Contains("T"), Signed = p[7].Contains("S"), Host = p[7].Contains("H"), Rare = p[7].Contains("G")
                };
                rows[Baseline.Key(e)] = new Row { E = e, Normal = p[7].Contains("N") };
            }
        }
    }
}
