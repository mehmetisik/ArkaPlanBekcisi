// Yapilan her degisikligin kaydi ve geri alinmasi
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ArkaPlanBekcisi
{
    public class Change
    {
        public DateTime Time;
        public Kind Kind;
        public string Id, Name, Old, New;
        public bool Undone;
    }

    public class ChangeLog
    {
        readonly string file;
        readonly IStore store;
        public readonly List<Change> Items = new List<Change>(); // eskiden yeniye

        public ChangeLog(string file, IStore store)
        {
            this.file = file;
            this.store = store;
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                DateTime time;
                Kind kind;
                if (p.Length != 7 || !Enum.TryParse(p[1], out kind) || !DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out time)) continue;
                Items.Add(new Change { Time = time, Kind = kind, Id = p[2], Name = p[3], Old = p[4], New = p[5], Undone = p[6] == "1" });
            }
        }

        public void Apply(Kind kind, string id, string name, string state)
        {
            string old = store.Read(kind, id);
            if (old == state) return;
            Change c = new Change { Time = DateTime.Now, Kind = kind, Id = id, Name = name.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '), Old = old, New = state };
            // Once kayit: degisiklik yapilip da geri alinamaz kalmasin
            Items.Add(c);
            try { Save(); }
            catch { Items.Remove(c); throw; }
            try { store.Write(kind, id, state); }
            catch
            {
                Items.Remove(c);
                Save();
                throw;
            }
        }

        /// Ayni ogenin daha yeni degisikligi duruyorsa once o geri alinmali
        public bool HasNewer(Change c)
        {
            for (int i = Items.IndexOf(c) + 1; i < Items.Count; i++)
                if (!Items[i].Undone && Items[i].Kind == c.Kind && Items[i].Id == c.Id) return true;
            return false;
        }

        public void Undo(Change c)
        {
            if (c.Undone) return;
            if (HasNewer(c)) throw new InvalidOperationException("Önce aynı öğenin daha yeni değişikliğini geri al.");
            store.Write(c.Kind, c.Id, c.Old);
            c.Undone = true;
            Save();
            Journal.Undid(c); // 2.17: ne zaman geri alindigi
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            List<string> lines = new List<string>();
            foreach (Change c in Items)
                lines.Add(string.Join("\t", c.Time.ToString("s", CultureInfo.InvariantCulture), c.Kind.ToString(), c.Id, c.Name, c.Old, c.New, c.Undone ? "1" : "0"));
            string temp = file + ".yeni";
            File.WriteAllLines(temp, lines.ToArray(), Encoding.UTF8);
            if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
            Yedek.Save(file);
        }
    }
}
