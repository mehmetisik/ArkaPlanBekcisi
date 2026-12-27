// 2.6: gecici dosya ve yazici kuyrugu temizligi. Gercek klasorlere ve servise dokunmaz.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using ArkaPlanBekcisi;

static partial class Test
{
    static void Cleaning(MainForm f, string temp)
    {
        List<string> places = Cleaner.Places;
        string queue = PrintQueue.Folder;
        ServiceAccess real = Tweaks.Services;
        DateTime old = DateTime.Now.AddDays(-3);
        string t = temp + @"\deneme-temp", keep = temp + @"\korunan";
        try
        {
            Directory.CreateDirectory(t + @"\eski\ic");
            Directory.CreateDirectory(keep);
            Action<string, bool> make = (file, aged) => { File.WriteAllText(file, new string('x', 1000)); if (aged) File.SetLastWriteTime(file, old); };
            make(t + @"\a.tmp", true); make(t + @"\eski\ic\b.tmp", true); make(t + @"\yeni.tmp", false); make(keep + @"\degerli.txt", true); make(t + @"\acik.tmp", true);
            File.SetAttributes(t + @"\a.tmp", FileAttributes.ReadOnly);
            foreach (string d in new[] { t + @"\eski\ic", t + @"\eski" }) Directory.SetCreationTime(d, old);
            using (Process p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + t + "\\baglanti\" \"" + keep + "\"") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit();
            Check(Directory.Exists(t + @"\baglanti"), "deneme baglantisi kuruldu");
            Cleaner.Places = new List<string> { t, temp + @"\yok", "C:\\" };
            Button clean = Find<Button>(f, x => x.AccessibleName == "Geçici dosyaları temizle");
            using (FileStream open = new FileStream(t + @"\acik.tmp", FileMode.Open, FileAccess.Read, FileShare.None))
            {
                clean.Press(f);
                Wait(() => Find<Label>(f, x => x.Text.StartsWith("✓ ")  && x.Text.Contains("dosya silindi")) != null, 10000);
            }
            Label said = Find<Label>(f, x => x.Text.Contains("dosya silindi"));
            Check(said != null && said.Text.StartsWith("✓ 2 dosya silindi") && said.Text.Contains("1 dosya atlandı"), "eski dosyalar silinir, kullanilan atlanir: " + (said == null ? "" : said.Text));
            Check(!File.Exists(t + @"\a.tmp") && !Directory.Exists(t + @"\eski") && File.Exists(t + @"\yeni.tmp") && File.Exists(t + @"\acik.tmp"), "salt okunur da silinir, bosalan klasor gider, yeni dosya kalir");
            Check(File.Exists(keep + @"\degerli.txt") && Directory.Exists(t), "baglantinin gosterdigi yere ve klasorun kendisine dokunulmaz");
            Check(Cleaner.Scan().Files.Count == 1, "surucu koku ve adinda temp gecmeyen yer taranmaz");

            FakeServices s = new FakeServices();
            Tweaks.Services = s;
            PrintQueue.Folder = temp + @"\spool";
            Directory.CreateDirectory(PrintQueue.Folder);
            Button print = Find<Button>(f, x => x.Text == "Kuyruğu temizle");
            print.Press(f);
            Check(Find<Label>(f, x => x.Text == "✓ Kuyrukta bekleyen iş yok.") != null, "bos kuyrukta bir sey yapmaz");
            File.WriteAllText(PrintQueue.Folder + @"\00001.SPL", "x"); File.WriteAllText(PrintQueue.Folder + @"\00001.SHD", "x");
            s.Start_[PrintQueue.Service] = States.Kapali;
            Check(Throws<InvalidOperationException>(() => PrintQueue.Clear(s)) && PrintQueue.Count() == 2, "servis kapaliysa dokunmaz");
            s.Start_[PrintQueue.Service] = States.Otomatik; s.On.Add(PrintQueue.Service);
            print.Press(f);
            Wait(() => Find<Label>(f, x => x.Text.StartsWith("✓ Kuyruk temizlendi")) != null, 5000);
            Check(PrintQueue.Count() == 0 && s.Order == "-Spooler+Spooler" && s.On.Contains(PrintQueue.Service), "kuyruk temizlenir, servis yeniden baslar");
        }
        finally
        {
            Cleaner.Places = places; PrintQueue.Folder = queue; Tweaks.Services = real;
            if (File.Exists(t + @"\a.tmp")) File.SetAttributes(t + @"\a.tmp", FileAttributes.Normal); // test yarida kalirsa klasor silinebilsin
            if (Directory.Exists(t + @"\baglanti")) Directory.Delete(t + @"\baglanti"); // yalnizca baglanti, icindekiler degil
        }
    }
}
