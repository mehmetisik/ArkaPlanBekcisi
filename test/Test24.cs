// 2.4 ve 2.5: Araçlar sekmesi. Gercek simge ayarina dokunmaz, deneme anahtari kullanir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using ArkaPlanBekcisi;
using Microsoft.Win32;

static partial class Test
{
    static object IconValue(string name) { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(TrayIcons.Key + "\\" + name)) return k.GetValue("IsPromoted"); }

    static void Tools(MainForm f, string stem, string temp)
    {
        // Butun arac ayarlari deneme anahtarina yonlendirilir
        const string root = @"Software\ArkaPlanBekcisiTestArac";
        string before = Tweaks.OriginalsFile;
        Func<bool> real = Handy.RestartShell;
        Tweak[] all = { Handy.Menu, Handy.Extensions, Handy.EndTask };
        string[] paths = Array.ConvertAll(all, t => t.Values[0].Path);
        int restarts = 0;
        try
        {
            Tweaks.OriginalsFile = temp + @"\arac\asil.txt";
            Handy.RestartShell = () => { restarts++; return true; };
            Handy.Menu.Values[0].Path = root + @"\{x}\InprocServer32";
            Handy.Extensions.Values[0].Path = root + @"\gelismis";
            Handy.EndTask.Values[0].Path = root + @"\gelismis\sonlandir";
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root + @"\gelismis")) k.SetValue("HideFileExt", 1);
            Icons(f, stem);
            f.SelectTab(MainForm.TabUndo);
            f.SelectTab(MainForm.TabTools);
            Application.DoEvents();
            WindowsStore w = new WindowsStore();
            List<Button> b = new List<Button>();
            foreach (string n in new[] { "Klasik sağ tık menüsü", "Dosya uzantılarını göster", "Görev çubuğunda \"Görevi sonlandır\"" }) { string x = n; b.Add(Find<Button>(f, y => y.AccessibleName == x)); }
            Check(b.TrueForAll(x => x.Text == "Aç") && Array.TrueForAll(all, t => !Handy.IsOn(t, w)), "kolayliklar kapali baslar");
            for (int i = 0; i < 3; i++) if (b[i].Enabled) b[i].Press(f); else Handy.Set(all[i], true, w);
            Wait(() => false, 300);
            Check(Array.TrueForAll(all, t => Handy.IsOn(t, w)) && (!b[0].Enabled || b[0].Text == "Kapat" && restarts == 1), "tek tikla acilir, yalnizca klasik menu yeniden baslatma sorar");
            Print(f, stem + "17.png");
            for (int i = 0; i < 3; i++) if (b[i].Enabled) b[i].Press(f); else Handy.Set(all[i], false, w);
            Wait(() => false, 300);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root)) using (RegistryKey g = k.OpenSubKey("gelismis"))
                Check(1.Equals(g.GetValue("HideFileExt")) && g.OpenSubKey("sonlandir") == null && k.OpenSubKey("{x}") == null && Array.TrueForAll(all, t => !Tweaks.Ours(t)), "ayni dugme ilk haline getirir, bos anahtar kalmaz");
            // Onceden acik olan: kapatilip acilabilir, toplu geri alma ona dokunmaz
            Registry.CurrentUser.CreateSubKey(root + @"\gelismis\sonlandir").SetValue("TaskbarEndTask", 1);
            Handy.Set(Handy.Extensions, true, w);
            Handy.Set(Handy.Menu, true, w);
            Find<Button>(f, x => x.Text == "Araçları eski haline getir").Press(f);
            Wait(() => false, 300);
            Check(!Handy.IsOn(Handy.Extensions, w) && !Handy.IsOn(Handy.Menu, w) && Handy.IsOn(Handy.EndTask, w), "toplu geri alma yalnizca buradan acilanlari kapatir");
            Handy.Set(Handy.EndTask, false, w);
            Check(!Handy.IsOn(Handy.EndTask, w), "onceden acik olan da kapatilabilir");
            Handy.Set(Handy.EndTask, true, w);
            Check(Handy.IsOn(Handy.EndTask, w), "sonra yeniden acilabilir");
            int r = restarts;
            Find<Button>(f, x => x.Text == "Yeniden başlat").Press(f);
            Wait(() => Find<Label>(f, x => x.Text == "✓ Yeniden başlatıldı.") != null, 3000);
            Check(restarts == r + 1 && Find<Label>(f, x => x.Text == "✓ Yeniden başlatıldı.") != null, "gorev cubugu dugmesi calisir");
            System.Drawing.Size old = f.Size;
            f.Size = f.MinimumSize;
            Application.DoEvents();
            Print(f, stem + "18.png");
            Button last = Find<Button>(f, x => x.Text == "Yeniden başlat");
            f.Reveal(last);
            Panel box = Find<Panel>(f, x => x.AutoScroll && x.Contains(last));
            bool wide = box.HorizontalScroll.Visible;
            box.ScrollControlIntoView(last);
            Application.DoEvents();
            Check(!wide && box.RectangleToScreen(box.ClientRectangle).Contains(last.RectangleToScreen(last.ClientRectangle)), "kucuk pencerede araclar yana tasmaz, gerekirse asagi kaydirilir");
            f.Size = old;
        }
        finally
        {
            for (int i = 0; i < all.Length; i++) all[i].Values[0].Path = paths[i];
            Handy.RestartShell = real;
            Tweaks.OriginalsFile = before;
            Registry.CurrentUser.DeleteSubKeyTree(root, false);
        }
    }

    static void Icons(MainForm f, string stem)
    {
        const string root = @"Software\ArkaPlanBekcisiTestSimge";
        string before = TrayIcons.Key;
        try
        {
            TrayIcons.Key = root;
            Button show = Find<Button>(f, x => x.Text == "Hepsini göster"), back = Find<Button>(f, x => x.Text == "Eski haline getir");
            f.SelectTab(MainForm.TabTools);
            Application.DoEvents();
            Check(TrayIcons.Hidden() == -1 && !show.Enabled && !back.Enabled, "simge ayari olmayan Windows'ta dugmeler kapali");
            foreach (string n in new[] { "acik", "gizli", "yeni", "silinen", "elle" })
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root + "\\" + n)) if (n != "yeni") k.SetValue("IsPromoted", n == "acik" ? 1 : 0);
            f.SelectTab(MainForm.TabUndo);
            f.SelectTab(MainForm.TabTools);
            Application.DoEvents();
            Check(show.Enabled && !back.Enabled && TrayIcons.Hidden() == 4, "gizli simgeler sayilir");
            Print(f, stem + "16.png");
            show.Press(f);
            Check(TrayIcons.Hidden() == 0 && !show.Enabled && back.Enabled && Find<Label>(f, x => x.Text.StartsWith("✓ 4 simge açıldı")) != null, "tek tikla hepsi acilir");
            // Sonradan kurulan program: ikinci basis ilk saklananlari unutmaz
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(root + @"\sonradan")) { }
            Registry.CurrentUser.DeleteSubKeyTree(root + @"\silinen");
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\elle", true)) k.SetValue("IsPromoted", 2);
            f.SelectTab(MainForm.TabUndo);
            f.SelectTab(MainForm.TabTools);
            Check(show.Enabled, "yeni programin simgesi fark edilir");
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\elle", true)) k.SetValue("IsPromoted", 1);
            show.Press(f);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(root + @"\elle", true)) k.SetValue("IsPromoted", 2);
            back.Press(f);
            Check(0.Equals(IconValue("gizli")) && IconValue("yeni") == null && IconValue("sonradan") == null && 1.Equals(IconValue("acik")), "asil degerler aynen doner, onceden acik olan acik kalir");
            Check(2.Equals(IconValue("elle")) && Registry.CurrentUser.OpenSubKey(root + @"\silinen") == null, "sonradan degisene ve kaldirilan programa dokunulmaz");
            Check(!back.Enabled && show.Enabled, "geri alininca dugmeler guncellenir");
            Application.DoEvents();
            foreach (Button b in new[] { show, back }) Check(b.Parent.Right <= b.Parent.Parent.ClientSize.Width && b.Right <= b.Parent.Width, "arac dugmesi sigar: " + b.Text);
        }
        finally { TrayIcons.Key = before; Registry.CurrentUser.DeleteSubKeyTree(root, false); }
    }
}
