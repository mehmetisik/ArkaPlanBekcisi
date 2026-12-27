// Programlar > "Windows güncellemeleri" (2.14): Windows Update gecmisi; hangisi ne zaman kuruldu, hangisi basarisiz oldu. Yalnizca okur.
// Windows Update ayarlarina dokunulmaz (kullanicinin kurali).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class WinUpdate
    {
        public DateTime Date;
        public string Title = "", Kb = "";
        public int Result, Operation = 1, HResult;
        public bool Frequent; // Defender tanimlari ve Magaza uygulamalari: her gun gelir
        public bool Failed { get { return Result == 4 || Result == 5; } }
    }

    public static class WinUpdates
    {
        /// Testler sahte gecmis verir
        public static Func<List<WinUpdate>> Fake;

        public static List<WinUpdate> Read()
        {
            if (Fake != null) return Fake();
            List<WinUpdate> all = new List<WinUpdate>();
            dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
            try
            {
                dynamic searcher = session.CreateUpdateSearcher();
                int total = searcher.GetTotalHistoryCount();
                if (total <= 0) return all;
                dynamic history = searcher.QueryHistory(0, Math.Min(total, 500));
                foreach (dynamic h in history)
                {
                    WinUpdate u = new WinUpdate();
                    try
                    {
                        u.Title = ((string)h.Title ?? "").Trim();
                        u.Date = ((DateTime)h.Date).ToLocalTime();
                        u.Result = (int)h.ResultCode;
                        u.Operation = (int)h.Operation;
                        u.HResult = (int)h.HResult;
                    }
                    catch (COMException) { continue; }
                    if (u.Title == "") continue;
                    Fill(u);
                    all.Add(u);
                }
            }
            finally { Marshal.ReleaseComObject(session); }
            return all;
        }

        public static void Fill(WinUpdate u)
        {
            Match m = Regex.Match(u.Title, @"KB\d{6,8}");
            u.Kb = m.Success ? m.Value : "";
            u.Frequent = u.Kb == "KB2267602" || u.Kb == "KB4052623" || Regex.IsMatch(u.Title, @"^9[A-Z0-9]{11}-") || u.Title.Contains("Security Intelligence") || u.Title.Contains("Güvenlik Zekası");
        }

        public static string Result(WinUpdate u)
        {
            string op = u.Operation == 2 ? "Kaldırıldı" : "Yüklendi";
            return u.Result == 2 ? op : u.Result == 3 ? op + " (hatalarla)" : u.Result == 4 ? "Başarısız" : u.Result == 5 ? "Yarıda kesildi" : u.Result == 1 ? "Sürüyor" : "Bilinmiyor";
        }
    }

    public partial class MainForm
    {
        readonly Grid winUpdates = new Grid(2, true, "Güncelleme", 470, "Sonuç", 140, "Tarih", 130, "KB", 100);
        List<WinUpdate> winUpdateList;
        Button wuRefresh, wuOpen;
        CheckBox wuAll;
        bool wuBusy;

        void SetupWinUpdates()
        {
            winUpdates.Sections = new[] { new Section("Başarısız olanlar (son 90 gün)", Tone.Bad), new Section("Son 30 gün", Tone.Good), new Section("Daha eskiler", Tone.Idle) };
            winUpdates.Empty = "Sayfa açılınca okunur…";
            wuRefresh = Tool("Yenile", LoadWinUpdates);
            wuOpen = Tool("Windows Update geçmişi", () => OpenProgram("ms-settings:windowsupdate-history", ""));
            wuAll = new CheckBox { Text = "Defender ve Mağaza güncellemelerini de göster", AccessibleName = "Sık gelen güncellemeleri de göster", AutoSize = true, Margin = new Padding(8, 8, 3, 3) };
            wuAll.CheckedChanged += delegate { ShowWinUpdates(); };
            AddTab(TabWinUpdates, "Windows güncellemeleri", winUpdates, wuRefresh, wuOpen);
            wuRefresh.Parent.Controls.Add(wuAll);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabWinUpdates && winUpdateList == null && !wuBusy) LoadWinUpdates(); };
        }

        public bool WinUpdatesLoaded { get { return winUpdateList != null && !wuBusy; } }

        void LoadWinUpdates()
        {
            if (wuBusy) return;
            wuBusy = true;
            wuRefresh.Enabled = false;
            List<WinUpdate> got = null;
            Background(() => { got = WinUpdates.Read(); }, () =>
            {
                wuBusy = false;
                wuRefresh.Enabled = true;
                winUpdateList = got ?? new List<WinUpdate>();
                winUpdates.Empty = "Windows Update geçmişi boş.";
                ShowWinUpdates();
            });
        }

        void ShowWinUpdates()
        {
            if (winUpdateList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            int i = 0;
            foreach (WinUpdate u in winUpdateList)
            {
                i++;
                if (u.Frequent && !wuAll.Checked && !u.Failed) continue;
                double age = (DateTime.Now - u.Date).TotalDays;
                int rank = u.Failed && age <= 90 ? 0 : age <= 30 ? 1 : 2;
                object result = u.Failed ? (object)new Badge(WinUpdates.Result(u), Tone.Bad) : u.Result == 3 ? new Badge(WinUpdates.Result(u), Tone.Warn) : (object)WinUpdates.Result(u);
                rows.Add(Grid.In(rank, Grid.Row("w|" + i, u, u.Title, result, Cell(u.Date.Ticks, u.Date.ToString("dd.MM.yyyy HH:mm")), u.Kb == "" ? "–" : u.Kb)));
            }
            winUpdates.Show(rows);
            Describe();
        }

        void OpenKb(WinUpdate u) { if (u.Kb != "") OpenProgram("https://support.microsoft.com/help/" + u.Kb.Substring(2), ""); }

        string WinUpdatesText()
        {
            WinUpdate u = winUpdates.Selected as WinUpdate;
            if (u != null)
                return u.Title + "\n" + WinUpdates.Result(u) + ", " + u.Date.ToString("dd.MM.yyyy HH:mm") + "." + (u.Failed && u.HResult != 0 ? " Hata kodu 0x" + u.HResult.ToString("X8") + "." : "") +
                    (u.Failed ? " Windows genellikle sonra yeniden dener; aynı güncelleme defalarca başarısız oluyorsa \"Araçlar\" > \"Onarım\"daki DISM ve SFC'yi dene." : "") + (u.Kb != "" ? " Açıklaması için sağ tıkla." : "");
            if (wuBusy || winUpdateList == null) return "Okunuyor…";
            int failed = winUpdateList.Count(x => x.Failed && (DateTime.Now - x.Date).TotalDays <= 90), frequent = winUpdateList.Count(x => x.Frequent);
            return winUpdateList.Count + " kayıt" + (wuAll.Checked || frequent == 0 ? "" : ", sık gelen " + frequent + " Defender/Mağaza güncellemesi gizli") + "." + (failed > 0 ? " Son 90 günde " + failed + " güncelleme başarısız oldu." : " Son 90 günde başarısız güncelleme yok.") +
                "\n\"Bu güncellemeden beri sorun var\" diyorsan tarihine buradan bak. Bu sayfa yalnızca okur; Windows Update ayarlarına dokunmaz.";
        }
    }
}
