// Açılış programını gecikmeli başlatma (2.13). Açılış kaydı her zamanki gibi kapatılır (Geri al'da görünür),
// yerine Windows Görev Zamanlayıcısı'na "oturum açılınca 1 dakika sonra" görevi eklenir. Programın kendi süreci yok; görevi Windows çalıştırır.
// Kayıt: gecikmeli.txt (görev yolu, açılış kimliği, dosya, saniye). Görev yalnızca bu kayıtla ve dosyası tutuyorsa listede gizlenir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class Delayed { public string Task = "", Entry = "", File = "", Name = ""; public int Seconds; }

    public class Delays
    {
        public const string Prefix = @"\Arka Plan Bekçisi - gecikmeli - ";
        readonly string file;
        public readonly List<Delayed> Items = new List<Delayed>();
        /// Testler gercek gorev olusturmasin: (gorev yolu, xml) ; silmede xml null
        public static Action<string, string> Scheduler;

        public Delays(string file)
        {
            this.file = file;
            try
            {
                if (File.Exists(file))
                    foreach (string l in File.ReadAllLines(file))
                    {
                        string[] p = l.Split('\t');
                        int s;
                        if (p.Length >= 5 && int.TryParse(p[3], out s)) Items.Add(new Delayed { Task = p[0], Entry = p[1], File = p[2], Seconds = s, Name = p[4] });
                    }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, Items.Select(d => d.Task + "\t" + d.Entry + "\t" + d.File + "\t" + d.Seconds + "\t" + d.Name.Replace("\t", " ")).ToArray(), Encoding.UTF8);
        }

        public Delayed Of(string entryId) { return Items.Find(d => d.Entry == entryId); }

        /// Bizim gorevimiz mi: kayitta var, dosyasi ayni ve tek islemli
        public bool Ours(Entry task)
        {
            return task.Kind == Kind.Gorev && task.Commands.Count == 1 && Items.Exists(d => d.Task.Equals(task.Id, StringComparison.OrdinalIgnoreCase) && d.File.Equals(task.File, StringComparison.OrdinalIgnoreCase));
        }

        /// Komutu dosya ve parametreye ayirir
        public static string[] Split(string command)
        {
            string c = command.Trim();
            if (c.StartsWith("\""))
            {
                int end = c.IndexOf('"', 1);
                return end < 0 ? new[] { c.Trim('"'), "" } : new[] { c.Substring(1, end - 1), c.Substring(end + 1).Trim() };
            }
            int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe > 0) return new[] { c.Substring(0, exe + 4), c.Substring(exe + 4).Trim() };
            int sp = c.IndexOf(' ');
            return sp < 0 ? new[] { c, "" } : new[] { c.Substring(0, sp), c.Substring(sp + 1).Trim() };
        }

        static string X(string s) { return SecurityElement.Escape(s ?? ""); }

        public static string Xml(string command, int seconds, string name)
        {
            string[] p = Split(command);
            string exe = Environment.ExpandEnvironmentVariables(p[0]), user = WindowsIdentity.GetCurrent().Name, dir = "";
            try { dir = Path.GetDirectoryName(exe) ?? ""; } catch (ArgumentException) { }
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<RegistrationInfo><Author>Arka Plan Bekçisi</Author><Description>" + X(name + " açılıştan " + seconds + " saniye sonra başlasın. Geri almak için Arka Plan Bekçisi > Açılışta başlayanlar > \"Hemen başlasın\".") + "</Description></RegistrationInfo>" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + X(user) + "</UserId><Delay>PT" + seconds + "S</Delay></LogonTrigger></Triggers>" +
                "<Principals><Principal id=\"Author\"><UserId>" + X(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<AllowHardTerminate>false</AllowHardTerminate><StartWhenAvailable>false</StartWhenAvailable><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority><Enabled>true</Enabled></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + X(exe) + "</Command>" + (p[1] == "" ? "" : "<Arguments>" + X(p[1]) + "</Arguments>") + (dir == "" ? "" : "<WorkingDirectory>" + X(dir) + "</WorkingDirectory>") + "</Exec></Actions></Task>";
        }

        public static string TaskPath(Entry e)
        {
            string n = new string(e.Name.Where(c => !"\\/:*?\"<>|".Contains(c)).ToArray()).Trim();
            if (n.Length > 60) n = n.Substring(0, 60);
            return Prefix + (n == "" ? "program" : n) + " (" + (e.Id.GetHashCode() & 0xFFFF).ToString("x4") + ")";
        }

        /// Gorevi olusturur ve kaydeder (acilis kaydini kapatmak cagiranin isi)
        public Delayed Add(Entry e, int seconds)
        {
            string path = TaskPath(e), xml = Xml(e.Command, seconds, e.Name);
            if (Scheduler != null) Scheduler(path, xml);
            else
            {
                dynamic root = WindowsStore.Scheduler().GetFolder("\\");
                root.RegisterTask(path.Substring(1), xml, 6, null, null, 3, null); // 6: olustur ya da guncelle, 3: oturum acan kullanici
            }
            Items.RemoveAll(d => d.Entry == e.Id);
            Delayed x = new Delayed { Task = path, Entry = e.Id, File = Environment.ExpandEnvironmentVariables(Split(e.Command)[0]), Seconds = seconds, Name = e.Name };
            Items.Add(x);
            Save();
            return x;
        }

        public void Remove(Delayed d)
        {
            if (Scheduler != null) Scheduler(d.Task, null);
            else
                try { WindowsStore.Scheduler().GetFolder("\\").DeleteTask(d.Task.Substring(1), 0); }
                catch (FileNotFoundException) { } // zaten silinmis
            Items.Remove(d);
            Save();
        }

        /// Acilis kaydi yeniden acildiysa ya da program kaldirildiysa gorevi siler (iki kez baslamasin)
        public int Tidy(IStore store)
        {
            int n = 0;
            foreach (Delayed d in Items.ToList())
            {
                string state = store.Read(Kind.Acilis, d.Entry);
                if (state == States.Kapali) continue;
                Remove(d);
                n++;
            }
            return n;
        }
    }

    public partial class MainForm
    {
        Delays delays;
        Button startLater;

        void DelayEntry(Entry e)
        {
            if (e == null || e.Kind != Kind.Acilis || !Ready()) return;
            string no = e.Refuse();
            if (no != null) { Say(no); return; }
            if (e.Missing) { Say("Bu kaydın çalıştıracağı dosya artık yok; geciktirmek yerine kapatabilirsin."); return; }
            if (!Ask("\"" + e.Name + "\" açılışta 1 dakika sonra başlasın mı?\n\nWindows açılınca önce masaüstü gelir, bu program bir dakika sonra kendiliğinden açılır. Açılış kaydı kapatılır, yerine Windows'un Görev Zamanlayıcısı'na bir görev eklenir." +
                (e.Id.StartsWith("HKLM") ? "\n\nBu kayıt bütün kullanıcılar içindi; gecikmeli hali yalnızca senin kullanıcında çalışır." : "") + "\n\nGeri almak için \"Hemen başlasın\"a bas.")) return;
            Delayed d = null;
            Try(() => { d = delays.Add(e, 60); });
            if (d == null) return;
            SetState(e, States.Kapali);
            if (e.State != States.Kapali) Try(() => delays.Remove(d)); // kapatilamadiysa iki kez baslamasin
            ShowEntries();
        }

        void UndelayEntry(Entry e)
        {
            Delayed d = e == null ? null : delays.Of(e.Id);
            if (d == null) return;
            Try(() => delays.Remove(d));
            if (e.State == States.Kapali) SetState(e, States.Acik);
            ShowEntries();
        }

        /// Acilis kaydi baska bir yoldan acildiysa gecikmeli gorevi kaldir
        void TidyDelays()
        {
            Try(() => delays.Tidy(store));
        }
    }
}
