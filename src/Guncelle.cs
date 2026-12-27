// "Programlar" > "Güncellemeler" (2.13): Windows'un kendi paket yöneticisi winget ile eski programları bulur.
// Yalnızca "Denetle"ye basınca internete bakılır. Güncelleme sorulduktan sonra görünür bir pencerede winget ile yapılır.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class Upgrade
    {
        public string Name = "", Id = "", Version = "", Available = "", Source = "";
    }

    public static class Upgrades
    {
        /// Testler sahte cikti verir
        public static Func<string> Fake;
        public static bool Missing;

        public static List<Upgrade> Read()
        {
            Missing = false;
            string text;
            if (Fake != null) text = Fake();
            else
            {
                if (!File.Exists(Migration.Winget)) { Missing = true; return new List<Upgrade>(); }
                ProcessStartInfo i = new ProcessStartInfo(Migration.Winget, "upgrade --include-unknown --accept-source-agreements --disable-interactivity") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
                using (Process p = Process.Start(i))
                {
                    text = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(180000);
                }
            }
            return Parse(text);
        }

        /// winget tablosu: baslik satiri, altinda tirelerden cizgi, sonra satirlar. Sutunlar basliktaki kelimelerin yerinden ayrilir (dil fark etmez).
        public static List<Upgrade> Parse(string text)
        {
            List<Upgrade> all = new List<Upgrade>();
            string[] lines = text.Replace("\r\n", "\n").Split('\n').Select(l => { int r = l.LastIndexOf('\r'); return r >= 0 ? l.Substring(r + 1) : l; }).ToArray();
            for (int h = 0; h + 1 < lines.Length; h++)
            {
                if (!lines[h + 1].StartsWith("---")) continue;
                List<int> starts = Regex.Matches(lines[h], @"\S+").Cast<Match>().Select(m => m.Index).ToList();
                if (starts.Count < 4) continue;
                for (int i = h + 2; i < lines.Length; i++)
                {
                    string l = lines[i];
                    if (l.Trim() == "" || l.Length < starts[3]) break;
                    Func<int, string> col = c => c >= starts.Count || starts[c] >= l.Length ? "" : (c + 1 < starts.Count ? l.Substring(starts[c], Math.Min(l.Length, starts[c + 1]) - starts[c]) : l.Substring(starts[c])).Trim();
                    Upgrade u = new Upgrade { Name = col(0).TrimEnd('…'), Id = col(1), Version = col(2), Available = col(3), Source = col(4) };
                    if (u.Id == "" || u.Available == "") continue;
                    all.Add(u);
                }
            }
            return all;
        }
    }

    public partial class MainForm
    {
        readonly Grid updates = new Grid(0, false, "Program", 300, "Kurulu sürüm", 150, "Yeni sürüm", 150, "Kimlik", 280);
        List<Upgrade> updateList;
        Button updCheck, updOne, updAll;
        bool updBusy;
        DateTime updAt;

        void SetupUpdates()
        {
            updates.Empty = "\"Denetle\"ye bas; kurulu programlardan hangisinin yeni sürümü olduğuna winget ile bakılır (internet ister).";
            updCheck = Tool("Denetle", CheckUpdates);
            updOne = Tool("Güncelle…", () => { Upgrade u = updates.Selected as Upgrade; if (u != null) RunUpgrade(u); });
            updAll = Tool("Hepsini güncelle…", () => RunUpgrade(null));
            AddTab(TabUpdates, "Güncellemeler", updates, updCheck, updOne, updAll);
        }

        public bool UpdatesBusy { get { return updBusy; } }

        void CheckUpdates()
        {
            if (updBusy) return;
            updBusy = true;
            updCheck.Enabled = false;
            updates.Empty = "Bakılıyor; bir dakika kadar sürebilir…";
            updates.Invalidate();
            List<Upgrade> got = null;
            Background(() => { got = Upgrades.Read(); }, () =>
            {
                updBusy = false;
                updCheck.Enabled = true;
                updateList = got ?? new List<Upgrade>();
                updAt = DateTime.Now;
                updates.Empty = Upgrades.Missing ? "Bu bilgisayarda winget yok. Microsoft Store'dan \"Uygulama Yükleyici\"yi (App Installer) kurunca çalışır." : "Bütün programlar güncel görünüyor.";
                ShowUpdates();
            });
            Describe();
        }

        void ShowUpdates()
        {
            if (updateList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Upgrade u in updateList)
                rows.Add(Grid.Row("u|" + u.Id, u, u.Name, u.Version, new Badge(u.Available, Tone.Good), u.Id));
            updates.Show(rows);
            Describe();
        }

        void RunUpgrade(Upgrade u)
        {
            if (updateList == null || updateList.Count == 0) return;
            string what = u == null ? updateList.Count + " program" : "\"" + u.Name + "\"";
            if (!Ask(what + " güncellensin mi?\n\nSiyah bir pencerede winget indirip kurar; bazı programlar kendi kurulum penceresini açabilir. Güncellenen program açıksa önce kapat." + (u == null ? "\n\nTek tek güncellemek istersen bir satır seçip \"Güncelle…\"ye bas." : ""))) return;
            OpenConsole("winget upgrade " + (u == null ? "--all --include-unknown" : "--id \"" + u.Id + "\" --exact") + " --accept-package-agreements --accept-source-agreements", false);
            updResult = "Güncelleme penceresi açıldı. Bitince \"Denetle\"ye yeniden bas.";
            Note("Güncelleme başlatıldı › " + (u == null ? "Hepsi (" + updateList.Count + " program)" : u.Name), "winget ile; programın eski sürümüne dönmek için eski sürümü yeniden kurmak gerekir.");
            Describe();
        }

        string updResult = "";

        string UpdatesText()
        {
            Upgrade u = updates.Selected as Upgrade;
            updOne.Enabled = u != null && !updBusy;
            updAll.Enabled = updateList != null && updateList.Count > 0 && !updBusy;
            string head = updResult == "" ? "" : updResult + "\n";
            if (u != null) return head + u.Name + ": kurulu " + u.Version + ", yeni sürüm " + u.Available + (u.Source == "" ? "" : " (" + u.Source + ")") + ".\nGüncellemeler güvenlik açıklarını kapatır; özellikle tarayıcı, Java ve sık kullandığın programları güncel tut.";
            if (updBusy) return "winget ile bakılıyor…";
            if (updateList == null) return "Programlarının yeni sürümü var mı, Windows'un kendi aracı winget ile bakılır. Yalnızca \"Denetle\"ye basınca internete bağlanılır; kurulu program listesi gönderilmez, Microsoft'un listesiyle bu bilgisayarda karşılaştırılır.";
            return head + (updateList.Count == 0 ? "Güncellenecek program bulunamadı." : updateList.Count + " programın yeni sürümü var.") + " Son bakış: " + updAt.ToString("HH:mm") + ".\nwinget'in tanımadığı programlar burada görünmez; onları kendi ayarlarından güncelle.";
        }
    }
}
