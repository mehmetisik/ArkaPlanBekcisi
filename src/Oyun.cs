// 2.35: Durum > "Oyun modu". Kullanicinin sectigi program ve servisleri tek tusla kapatir, bitince yeniden acar.
// Hicbir ayar degismez: servislerin baslama ayarina dokunulmaz. Neyin kapatildigi, kapatilmadan once "oyun-modu.txt"ye yazilir; Bekci kapansa da geri acilabilir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    /// Listedeki ya da kapatilmis bir oge. Id: programin yolu ya da servisin adi
    public class GameItem
    {
        public bool Service, ByHand;    // ByHand: nasil acildigi bilinmiyor, kullanici kendisi acar
        public string Id = "", Name = "", Options = "";

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
        public string Line { get { return string.Join("\t", Service ? "servis" : "program", Clean(Id), Clean(Name), ByHand ? "elle" : "", Clean(Options)); } }

        public static GameItem Parse(string line)
        {
            string[] p = line.Split('\t');
            if (p.Length != 5 || p[0] != "servis" && p[0] != "program" || p[1] == "") return null;
            return new GameItem { Service = p[0] == "servis", Id = p[1], Name = p[2], ByHand = p[3] == "elle", Options = p[4] };
        }

        public static List<GameItem> Load(string file)
        {
            List<GameItem> l = new List<GameItem>();
            try { if (File.Exists(file)) l.AddRange(File.ReadAllLines(file, Encoding.UTF8).Select(Parse).Where(x => x != null)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return l;
        }

        public static void Save(string file, List<GameItem> l)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, l.Select(x => x.Line).ToArray(), Encoding.UTF8);
            Yedek.Save(file);
        }

        /// Discord gibi programlarin klasoru her surumde degisir: ayni exe adi ve ayni ust klasor de sayilir
        public static bool Same(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || !string.Equals(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase)) return false;
            string x = Path.GetDirectoryName(a), y = Path.GetDirectoryName(b);
            // Yalnizca surum numarali klasorlerde ("app-1.0.9001"): iki ayri programin ortak ust klasoru yetmez
            return x != null && y != null && Path.GetFileName(x).Any(char.IsDigit) && Path.GetFileName(y).Any(char.IsDigit) && string.Equals(Path.GetDirectoryName(x), Path.GetDirectoryName(y), StringComparison.OrdinalIgnoreCase);
        }
    }

    public partial class MainForm
    {
        readonly Grid game = new Grid(1, false, "Ad", 210, "Tür", 80, "Şu an", 130, "Bellek", -90, "Oyun bitince", 290);
        List<GameItem> gameList = new List<GameItem>(), gameDone = new List<GameItem>();
        string gameListFile, gameDoneFile, gameResult = "";
        Button gameStart, gameEdit, gameRemove;
        bool gameBusy;

        public bool GameOn { get { return gameDone.Count > 0; } }
        public bool GameBusy { get { return gameBusy; } }

        void SetupGame(string folder)
        {
            gameListFile = Path.Combine(folder, "oyun-listesi.txt");
            gameDoneFile = Path.Combine(folder, "oyun-modu.txt");
            gameList = GameItem.Load(gameListFile);
            gameDone = GameItem.Load(gameDoneFile);
            game.Empty = "Liste boş. \"Listeyi düzenle…\" ile oyundayken kapanmasını istediklerini seç.";
            game.Near("Şu an");
            gameStart = Tool("Oyun modunu başlat", ToggleGame);
            gameEdit = Tool("Listeyi düzenle…", EditGame);
            gameRemove = Tool("Listeden çıkar", () => { GameItem i = game.Selected as GameItem; if (i != null) SetGame(i, false); });
            AddTab(TabGame, "Oyun modu", game, gameStart, gameEdit, gameRemove);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabGame) ShowGame(); };
        }

        static bool SameItem(GameItem a, GameItem b) { return a.Service == b.Service && (a.Service ? a.Id.Equals(b.Id, StringComparison.OrdinalIgnoreCase) : GameItem.Same(a.Id, b.Id)); }
        bool InGame(GameItem i) { return gameList.Exists(x => SameItem(x, i)); }
        ProgramRow RowOf(GameItem i) { return i.Service ? null : running.Find(r => r.Path != null && GameItem.Same(r.Path, i.Id)); }

        /// null: boyle bir servis yok
        static bool? ServiceOn(string id) { try { return Tweaks.Services.Running(id); } catch (InvalidOperationException) { return null; } }

        void SetGame(GameItem i, bool add)
        {
            List<GameItem> next = gameList.FindAll(x => !SameItem(x, i));
            if (add) next.Add(i);
            Try(() => { GameItem.Save(gameListFile, next); gameList = next; });
            gameResult = "";
            ShowGame();
        }

        GameItem ItemOf(ProgramRow r) { return new GameItem { Id = r.Path, Name = Bare(r) }; }
        static GameItem ItemOf(Entry e) { return new GameItem { Service = true, Id = e.Id, Name = e.Name }; }

        /// Sag tik: program ya da servis satiri
        void GameMenu(ContextMenuStrip m, GameItem i, bool can)
        {
            bool has = InGame(i);
            Item(m, i.Service ? "Oyun modunda durdur" : "Oyun modunda kapat", can || has, () => SetGame(i, !has)).Checked = has;
        }

        static bool Mine(ProgramRow r)
        {
            int me;
            using (System.Diagnostics.Process p = System.Diagnostics.Process.GetCurrentProcess()) me = p.SessionId;
            return r.Sessions.Values.All(s => s == me);
        }

        void EditGame()
        {
            if (gameBusy || !Ready()) return;
            Measure(); // az once acilan program da listede olsun
            List<PickItem> items = new List<PickItem>();
            List<GameItem> seen = new List<GameItem>();
            foreach (ProgramRow r in running.OrderByDescending(x => x.Memory))
            {
                if (r.Path == null || !Mine(r) || Closer.Refuse(r, InfoOf(r)) != null) continue;
                GameItem i = ItemOf(r);
                string by = Restarter.Refuse(r);
                seen.Add(i);
                items.Add(new PickItem { Text = i.Name + "   (program, " + SizeText(r.Memory) + (by == null ? "" : "; sonra kendin açarsın") + ")", Checked = InGame(i), Tag = i });
            }
            foreach (Entry e in entries.Where(x => x.Kind == Kind.Servis && x.Running && x.Refuse() == null).OrderBy(x => x.Name))
            {
                GameItem i = ItemOf(e);
                seen.Add(i);
                items.Add(new PickItem { Text = i.Name + "   (servis)", Checked = InGame(i), Tag = i });
            }
            foreach (GameItem i in gameList)
                if (!seen.Exists(x => SameItem(x, i))) items.Add(new PickItem { Text = i.Name + (i.Service ? "   (servis, şu an durmuş)" : "   (program, şu an kapalı)"), Checked = true, Tag = i });
            if (!PickForm.Choose(this, "Oyun modunda kapanacaklar", "Oyundayken gerekmeyenleri işaretle. Oyunun kendisini, oyun mağazasını (Steam gibi) ve sesli konuştuğun programı işaretleme. Servis seçersen Bekçi'nin yönetici olarak açılması gerekir. Bir program listede yoksa önce onu aç.", items, "Kaydet")) return;
            List<GameItem> next = items.Where(x => x.Checked).Select(x => (GameItem)x.Tag).ToList();
            Try(() => { GameItem.Save(gameListFile, next); gameList = next; });
            gameResult = "";
            ShowGame();
        }

        /// Olcum surerken satirlar degisir; arka plandaki is sabit bir kopyayla calisir
        static ProgramRow Still(ProgramRow r)
        {
            return new ProgramRow { Key = r.Key, Name = r.Name, Path = r.Path, Memory = r.Memory, Pids = new List<int>(r.Pids), Started = new Dictionary<int, long>(r.Started), Parents = new Dictionary<int, int>(r.Parents), Sessions = new Dictionary<int, int>(r.Sessions) };
        }

        void ToggleGame() { if (GameOn) EndGame(); else StartGame(); }

        void StartGame()
        {
            if (gameBusy || GameOn || !Ready()) return;
            if (gameList.Count == 0) { SelectTab(TabGame); EditGame(); if (gameList.Count == 0) return; }
            Measure();
            List<ProgramRow> close = new List<ProgramRow>();
            List<GameItem> stop = new List<GameItem>();
            foreach (GameItem i in gameList)
            {
                if (i.Service)
                {
                    Entry e = entries.Find(x => x.Kind == Kind.Servis && x.Id.Equals(i.Id, StringComparison.OrdinalIgnoreCase));
                    if ((e == null || e.Refuse() == null) && ServiceOn(i.Id) == true) stop.Add(i);
                    continue;
                }
                ProgramRow r = RowOf(i);
                if (r != null && Closer.Refuse(r, InfoOf(r)) == null && !close.Exists(x => x.Key == r.Key)) close.Add(Still(r));
            }
            if (close.Count + stop.Count == 0) { Say("Listendekilerin hiçbiri şu an çalışmıyor; kapatılacak bir şey yok."); return; }
            if (stop.Count > 0 && !IsAdmin && !PretendAdmin) { Denied("Listendeki servisleri durdurmak yönetici izni istiyor."); return; }
            if (!Ask("Oyun modu başlasın mı? Şunlar kapanacak:\n\n• " + string.Join("\n• ", close.Select(NameOf).Concat(stop.Select(x => x.Name + " (servis)")).ToArray()) +
                "\n\nKaydetmediğin işler varsa önce programın kendisinden kaydet. \"Oyun modunu bitir\" hepsini yeniden açar.")) return;

            Dictionary<ProgramRow, GameItem> made = close.ToDictionary(r => r, r => ItemOf(r));
            List<GameItem> done = new List<GameItem>();
            List<ProgramRow> stubborn = new List<ProgramRow>();
            List<string> failed = new List<string>();
            GameWork(true);
            Background(() =>
            {
                foreach (ProgramRow r in close)
                {
                    GameItem i = made[r];
                    Restarter again = null;
                    if (Restarter.Refuse(r) == null)
                        try { again = Restarter.Prepare(r); }
                        catch (System.Management.ManagementException) { }
                    i.ByHand = again == null || again.Options.IndexOf('\t') >= 0;
                    i.Options = again == null ? "" : again.Options;
                    if (!Recorded(done, i, failed)) return; // once kayit, sonra kapatma
                    if (Closer.Close(r, false) > 0) stubborn.Add(r);
                }
                foreach (GameItem s in stop)
                {
                    if (!Recorded(done, s, failed)) return;
                    try { Tweaks.Services.Stop(s.Id); }
                    catch (Exception x)
                    {
                        if (!Expected(x)) throw;
                        done.Remove(s);
                        failed.Add(s.Name + ": " + (IsDenied(x) ? "Windows izin vermedi" : x.Message));
                    }
                }
            }, () =>
            {
                if (stubborn.Count == 0) { GameStarted(done, failed); return; }
                UseWaitCursor = false;
                if (!Ask("Şunlar kendiliğinden kapanmadı (bazıları saatin yanında çalışmayı sürdürür):\n\n• " + string.Join("\n• ", stubborn.Select(NameOf).ToArray()) + "\n\nZorla kapatılsın mı? Kaydedilmemiş işler kaybolur."))
                {
                    running = sampler.Sample(); // soru beklerken kendisi kapanmis olabilir
                    foreach (ProgramRow r in stubborn) if (RowOf(made[r]) != null) done.Remove(made[r]);
                    GameStarted(done, failed);
                    return;
                }
                UseWaitCursor = true;
                Background(() =>
                {
                    foreach (ProgramRow r in stubborn) if (Closer.Close(r, true) > 0) { done.Remove(made[r]); failed.Add(made[r].Name + ": kapatılamadı"); }
                }, () => GameStarted(done, failed));
            });
        }

        /// Kayit yazilamazsa hicbir sey kapatilmaz: sonra neyin acilacagi bilinemez
        bool Recorded(List<GameItem> done, GameItem i, List<string> failed)
        {
            done.Add(i);
            try { GameItem.Save(gameDoneFile, done); return true; }
            catch (Exception x)
            {
                if (!Expected(x)) throw;
                done.Remove(i);
                failed.Add(i.Name + ": kaydı yazılamadığı için durduruldu (" + x.Message + ")");
                return false;
            }
        }

        void GameWork(bool on)
        {
            gameBusy = on;
            UseWaitCursor = on;
            Describe();
        }

        void GameStarted(List<GameItem> done, List<string> failed)
        {
            gameDone = done;
            Try(() => GameItem.Save(gameDoneFile, done));
            GameWork(false);
            gameResult = done.Count == 0 ? "" : "✓ Oyun modu açık: " + done.Count + " iş kapatıldı. İyi oyunlar!";
            Measure();
            ShowGame();
            if (failed.Count > 0) Say("Şunlar kapatılamadı, çalışmaya devam ediyor:\n\n" + string.Join("\n", failed.ToArray()));
        }

        bool GameNeedsAdmin() { return gameDone.Exists(x => x.Service && ServiceOn(x.Id) == false); }

        void EndGame()
        {
            if (gameBusy || !GameOn) return;
            if (GameNeedsAdmin() && !IsAdmin && !PretendAdmin) { Denied("Durdurulan servisleri yeniden başlatmak yönetici izni istiyor."); return; }
            List<GameItem> back = new List<GameItem>(gameDone), keep = new List<GameItem>();
            List<string> failed = new List<string>();
            GameWork(true);
            Background(() => GameServices(back, keep, failed), () =>
            {
                List<string> byHand = GamePrograms(back, failed);
                GameEnded(keep);
                if (byHand.Count + failed.Count > 0)
                    Say((byHand.Count == 0 ? "" : "Şunları kendin aç (nasıl açıldıkları bilinmiyor):\n\n• " + string.Join("\n• ", byHand.ToArray())) + (byHand.Count > 0 && failed.Count > 0 ? "\n\n" : "") +
                        (failed.Count == 0 ? "" : "Şunlar yeniden açılamadı:\n\n" + string.Join("\n", failed.ToArray())));
            });
        }

        /// Izin yoksa kayit kalir (yonetici olunca yeniden denenir); baska hatalar soylenir ve birakilir
        static void GameServices(List<GameItem> back, List<GameItem> keep, List<string> failed)
        {
            foreach (GameItem s in back.Where(x => x.Service))
                try { if (!Tweaks.Services.Running(s.Id)) Tweaks.Services.Start(s.Id); }
                catch (Exception x)
                {
                    if (!Expected(x)) throw;
                    if (IsDenied(x)) keep.Add(s);
                    failed.Add(s.Name + ": " + (IsDenied(x) ? "Windows izin vermedi" : x.Message));
                }
        }

        /// Donen: kullanicinin kendisinin acacaklari
        List<string> GamePrograms(List<GameItem> back, List<string> failed)
        {
            List<string> byHand = new List<string>();
            running = sampler.Sample();
            foreach (GameItem i in back.Where(x => !x.Service))
            {
                if (RowOf(i) != null) continue; // bu arada acilmis
                if (i.ByHand) { byHand.Add(i.Name); continue; }
                if (!File.Exists(i.Id)) { failed.Add(i.Name + ": dosyası yerinde yok (güncellenmiş olabilir), kendin aç"); continue; }
                try { Restarter.From(i.Id, i.Options).Start(7); } // 7: kucultulmus, one gelmesin
                catch (Exception x) { if (!Expected(x)) throw; failed.Add(i.Name + ": " + x.Message); }
            }
            return byHand;
        }

        void GameEnded(List<GameItem> keep)
        {
            gameDone = keep;
            Try(() => GameItem.Save(gameDoneFile, keep));
            GameWork(false);
            gameResult = keep.Count == 0 ? "✓ Oyun modu bitti, kapatılanlar yeniden açıldı." : "";
            ShowGame();
        }

        /// "Geri al" sayfasi: beklemeden, ayni isi yapar
        void GameUndo()
        {
            if (gameBusy) throw new InvalidOperationException("Oyun modu şu an başka bir iş yapıyor.");
            List<GameItem> back = new List<GameItem>(gameDone), keep = new List<GameItem>();
            List<string> failed = new List<string>();
            GameServices(back, keep, failed);
            List<string> byHand = GamePrograms(back, failed);
            GameEnded(keep);
            failed.AddRange(byHand.Select(x => x + ": kendin aç"));
            if (failed.Count > 0) Say("Şunlar kendiliğinden açılamadı:\n\n" + string.Join("\n", failed.ToArray()));
        }

        void ShowGame()
        {
            List<ListViewItem> rows = new List<ListViewItem>();
            List<GameItem> all = new List<GameItem>(gameList);
            all.AddRange(gameDone.FindAll(x => !InGame(x)));
            foreach (GameItem i in all)
            {
                GameItem off = gameDone.Find(x => SameItem(x, i));
                ProgramRow r = RowOf(i);
                bool? on = i.Service ? ServiceOn(i.Id) : r != null;
                string by = i.Service || r == null ? null : Restarter.Refuse(r);
                Badge state = on == true ? new Badge("Çalışıyor", Tone.Idle) : off != null ? new Badge(i.Service ? "✓ Durduruldu" : "✓ Kapatıldı", Tone.Good) : new Badge(on == null ? "Bulunamadı" : i.Service ? "Zaten durmuş" : "Zaten kapalı", Tone.Idle);
                string then = off != null ? (off.ByHand ? "Kendin açarsın" : i.Service ? "Yeniden başlatılır" : "Yeniden açılır")
                    : on != true ? "" : i.Service ? "Yeniden başlatılır" : by == null ? "Yeniden açılır" : "Kendin açarsın (" + by + ")";
                rows.Add(Grid.Row((i.Service ? "s|" : "p|") + i.Id, i, i.Name, i.Service ? "Servis" : "Program", state, r == null ? Cell(0, "") : Cell(r.Memory, SizeText(r.Memory)), then));
            }
            game.Show(rows);
            Describe();
        }

        string GameText()
        {
            GameItem i = game.Selected as GameItem;
            gameStart.Text = GameOn ? "Oyun modunu bitir" : "Oyun modunu başlat";
            gameStart.Enabled = !gameBusy;
            gameEdit.Enabled = !gameBusy;
            gameRemove.Enabled = i != null && !gameBusy && InGame(i);
            if (gameBusy) return "Yapılıyor… Birkaç saniye sürebilir.";
            string s = gameResult == "" ? (GameOn ? "Oyun modu açık: " + gameDone.Count + " iş kapatılmış durumda." : gameList.Count == 0 ? "Oyundayken gerekmeyen programları ve servisleri bir kez seç; sonra tek düğmeyle kapanır ve geri açılırlar." : "Oyun modu kapalı. Listede " + gameList.Count + " iş var.") : gameResult;
            return s + "\nHiçbir şey kaldırılmaz, hiçbir ayar değişmez; servislerin başlama ayarı aynı kalır. Bekçi kapansa da ne kapatıldığını unutmaz, sonra \"Oyun modunu bitir\" diyebilirsin.\nÇalışan bir programa ya da servise sağ tıklayıp \"Oyun modunda kapat\" da diyebilirsin.";
        }
    }
}