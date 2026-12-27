// 2.7: Kolaylik, hiz ve sorun giderme araclari. Gercek ayarlara dokunmaz: kayit defteri deneme anahtarina, guc ayarlari sahtesine yonlendirilir.
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using ArkaPlanBekcisi;
using Microsoft.Win32;

class FakePower : PowerAccess
{
    public Guid Now;
    public HashSet<Guid> Plans = new HashSet<Guid>();
    public bool Supported = true, HiberOn = true;
    public int Type = 1;
    public override Guid Active() { return Now; }
    public override void SetActive(Guid g) { if (!Plans.Contains(g)) throw new InvalidOperationException("plan yok"); Now = g; }
    public override bool Has(Guid g) { return Plans.Contains(g); }
    public override bool[] Hibernate() { return new[] { Supported, HiberOn }; }
    public override void SetHibernate(bool on) { HiberOn = on; if (on) Type = 2; } // powercfg acarken turu varsayilana cekebilir
    public override int HiberType() { return Type; }
    public override void SetHiberType(int t) { Type = t; }
}

static partial class Test
{
    static void MoreTools(MainForm f, string temp)
    {
        const string root = @"Software\ArkaPlanBekcisiTestArac2";
        Tweak[] all = { Handy.Clipboard, Handy.ThisPc, Handy.Hidden, Handy.Mouse, Handy.FullShutdown };
        List<RegValue> values = new List<RegValue>();
        foreach (Tweak t in all) values.AddRange(t.Values);
        string[] paths = values.ConvertAll(v => v.Path).ToArray(), hives = values.ConvertAll(v => v.Hive).ToArray();
        string before = Tweaks.OriginalsFile, kept = Kept.File;
        PowerAccess realPower = Power.Access;
        Action realMouse = Handy.ApplyMouse;
        Func<bool> realDns = Handy.FlushDns;
        int mouse = 0, dns = 0;
        try
        {
            MainForm.PretendAdmin = true; // yonetici sorusu yeniden baslatmayi onerir; testte istenmez
            Tweaks.OriginalsFile = temp + @"\arac2\asil.txt";
            Kept.File = temp + @"\arac2\araclar.txt";
            Handy.ApplyMouse = () => mouse++;
            Handy.FlushDns = () => { dns++; return true; };
            foreach (RegValue v in values) { v.Hive = "HKCU"; v.Path = root + @"\" + v.Path.Replace('\\', '_'); }
            // Asil degerler Windows'un varsayilanindan farkli: aynen geri gelmeli
            Action<RegValue, object> put = (v, x) => { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(v.Path)) k.SetValue(v.Name, x); };
            put(Handy.ThisPc.Values[0], 3); put(Handy.Hidden.Values[0], 2); put(Handy.FullShutdown.Values[0], 1);
            put(Handy.Mouse.Values[0], "2"); put(Handy.Mouse.Values[1], "4"); put(Handy.Mouse.Values[2], "8");
            FakePower power = new FakePower { Now = new Guid("11111111-1111-1111-1111-111111111111") };
            power.Plans.Add(power.Now); power.Plans.Add(Power.High); power.Plans.Add(Power.Balanced);
            Power.Access = power;

            f.SelectTab(MainForm.TabUndo);
            f.SelectTab(MainForm.TabTools);
            Application.DoEvents();
            Func<string, Button> button = n => Find<Button>(f, x => x.AccessibleName == n);
            string[] names = { "Pano geçmişi (Win+V)", "Gezgin \"Bu bilgisayar\"da açılsın", "Gizli dosya ve klasörleri göster", "Fare ivmesini kapat", "Tam kapanma (hızlı başlatma kapalı)" };
            WindowsStore w = new WindowsStore();
            foreach (string n in names) button(n).Press(f);
            Check(Array.TrueForAll(all, t => Handy.IsOn(t, w) && Tweaks.Ours(t)) && Array.TrueForAll(names, n => button(n).Text == "Kapat") && mouse == 1, "kayit defteri araclari tek tikla acilir, fare ayari oturuma uygulanir");
            foreach (string n in names) button(n).Press(f);
            Func<RegValue, object> now = v => v.Now;
            Check(now(Handy.Clipboard.Values[0]) == null && 3.Equals(now(Handy.ThisPc.Values[0])) && 2.Equals(now(Handy.Hidden.Values[0])) && 1.Equals(now(Handy.FullShutdown.Values[0])), "kapatinca asil degerler aynen doner, olmayan yine yok");
            Check("2".Equals(now(Handy.Mouse.Values[0])) && "4".Equals(now(Handy.Mouse.Values[1])) && "8".Equals(now(Handy.Mouse.Values[2])) && mouse == 2, "farenin uc degeri de asli gibi doner");

            Button plan = button("Yüksek performans güç planı");
            plan.Press(f);
            Check(power.Now == Power.High && plan.Text == "Kapat", "yuksek performans secilir");
            plan.Press(f);
            Check(power.Now == new Guid("11111111-1111-1111-1111-111111111111") && !Power.HighOurs(), "onceki guc plani geri gelir");
            plan.Press(f);
            power.Plans.Remove(new Guid("11111111-1111-1111-1111-111111111111"));
            plan.Press(f);
            Check(power.Now == Power.Balanced, "asil plan silinmisse Dengeli secilir");
            plan.Press(f);
            power.Now = Power.Balanced; // sonradan elle baska plan secilmis
            Find<Button>(f, x => x.Text == "Araçları eski haline getir").Press(f);
            Check(power.Now == Power.Balanced && !Power.HighOurs(), "elle secilen plan ezilmez");

            Button hiber = button("Hazırda bekletme dosyasını kaldır");
            hiber.Press(f);
            Check(!power.HiberOn && hiber.Text == "Geri getir" && Find<Label>(f, x => x.Text == "✓ Kaldırıldı") != null, "hazirda bekletme kaldirilir");
            hiber.Press(f);
            Check(power.HiberOn && power.Type == 1 && !Power.HiberOurs(), "geri gelir, kucuk dosya turu de korunur");
            power.HiberOn = false;
            f.SelectTab(MainForm.TabUndo);
            f.SelectTab(MainForm.TabTools);
            Check(Find<Label>(f, x => x.Text == "✓ Kaldırıldı (Windows'ta zaten böyleydi)") != null, "onceden kapali olan belirtilir");
            Find<Button>(f, x => x.Text == "Araçları eski haline getir").Press(f);
            Check(!power.HiberOn, "toplu geri alma onceden kapali olani acmaz");
            power.Supported = false;
            f.SelectTab(MainForm.TabUndo);
            f.SelectTab(MainForm.TabTools);
            Check(!hiber.Enabled, "desteklenmiyorsa dugme kapali");

            button("İnternet adres önbelleği").Press(f);
            Check(dns == 1 && Find<Label>(f, x => x.Text.StartsWith("✓ Temizlendi")) != null, "adres onbellegi temizlenir");
        }
        finally
        {
            for (int i = 0; i < values.Count; i++) { values[i].Path = paths[i]; values[i].Hive = hives[i]; }
            Tweaks.OriginalsFile = before; Kept.File = kept; Power.Access = realPower; Handy.ApplyMouse = realMouse; Handy.FlushDns = realDns;
            MainForm.PretendAdmin = false;
            Registry.CurrentUser.DeleteSubKeyTree(root, false);
        }
    }
}
