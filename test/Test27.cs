// 2.8: Araçlar bolumleri ve Ag araclari. Gercek DNS ayarina dokunmaz, ping gondermez.
using System;
using System.Net;
using System.Windows.Forms;
using ArkaPlanBekcisi;

class FakeNet : NetAccess
{
    public string Id = "{deneme}", Saved = "192.168.1.1";
    public bool Exists = true, Names = true;
    public long Modem = 3, Internet = 20;
    public int Sets;
    public override string CurrentId() { return Exists ? Id : null; }
    public override int IndexOf(string id) { return Exists && id == Id ? 7 : -1; }
    public override string Dns(string id) { return id == Id ? Saved : ""; }
    public override void SetDns(int index, string[] servers) { Sets++; if (index != 7) throw new InvalidOperationException("yanlis baglanti"); Saved = servers == null ? "" : string.Join(",", servers); }
    public override long Ping(IPAddress a) { return a.Equals(Net.Internet) ? Internet : Modem; }
    public override bool Resolve(string name) { return Names; }
    public override string Renew(string name) { return ""; }
}

static partial class Test
{
    /// Gizli bolumdeki dugme: once bolumu acar
    static void Press(this Button b, MainForm f) { f.Reveal(b); b.PerformClick(); }

    static void Network(MainForm f, string temp)
    {
        NetAccess real = Net.Access;
        string kept = Kept.File;
        Func<bool> realDns = Handy.FlushDns;
        FakeNet n = new FakeNet();
        try
        {
            MainForm.PretendAdmin = true;
            Kept.File = temp + @"\ag\araclar.txt";
            Handy.FlushDns = () => true;
            Net.Access = n;
            f.SelectTab(MainForm.TabTools);
            Application.DoEvents();
            Button fast = Find<Button>(f, x => x.AccessibleName == "Hızlı DNS (Cloudflare 1.1.1.1)");
            Find<FlatTool>(f, x => x.Text == "Genel").PerformClick();
            Application.DoEvents();
            Check(!fast.Visible && !fast.Parent.Parent.Visible && Find<Button>(f, x => x.AccessibleName == "Klasik sağ tık menüsü").Visible, "ag araci kendi bolumunde, baska bolumde gorunmez");
            fast.Press(f);
            Check(fast.Visible && n.Saved == "1.1.1.1,1.0.0.1" && fast.Text == "Kapat" && Net.FastOurs(), "hizli DNS acilir");
            fast.Press(f);
            Check(n.Saved == "192.168.1.1" && !Net.FastOurs(), "elle yazilmis asil DNS aynen doner");
            n.Saved = "";
            fast.Press(f); fast.Press(f);
            Check(n.Saved == "" && n.Sets == 4, "otomatik DNS yine otomatik olur");
            fast.Press(f);
            n.Saved = "9.9.9.9"; // sonradan elle degistirilmis
            Find<Button>(f, x => x.Text == "Araçları eski haline getir").PerformClick();
            Check(n.Saved == "9.9.9.9" && !Net.FastOurs(), "sonradan yazilan DNS ezilmez");
            fast.Press(f);
            n.Exists = false; // baglanti kaldirilmis
            fast.Press(f);
            Check(!Net.FastOurs(), "baglanti yoksa kayit temizlenir, hata vermez");
            n.Exists = true;

            if (real.Current() != null) // bu bilgisayarda internete cikan bir baglanti varsa
            {
                Net.Access = new FakeNetReal(n);
                Check(Net.Test().StartsWith("✓ Bağlantı sağlam"), "baglanti saglam denir");
                n.Internet = -1; Check(Net.Test().StartsWith("Modeme ulaşılıyor"), "modem var internet yok");
                n.Internet = 20; n.Names = false; Check(Net.Test().Contains("site adları çözülmüyor"), "ad cozme sorunu");
                n.Modem = -1; n.Internet = -1; Check(Net.Test().StartsWith("Modem yanıt vermiyor"), "modem yok");
                Check(Net.Renew() == "✓ Yeni adres alındı.", "IP yenileme sonucu");
                Net.Access = real;
                Check(Net.Info().Contains("Modem:") && Net.Info().Contains("DNS:"), "ag bilgisi okunur");
            }
            Button tab = Find<FlatTool>(f, x => x.Text == "Ağ");
            tab.PerformClick();
            Application.DoEvents();
            Label info = Find<Label>(f, x => x.Text.StartsWith("Bağlantı:") || x.Text.Contains("bulunamadı") || x.Text == "Okunuyor…");
            Check(Find<Label>(f, x => x.Visible && x.ForeColor == Theme.Now.Text && (x.Text.StartsWith("Bağlantı:") || x.Text.Contains("bulunamadı"))) != null, "ag bolumu acilinca bilgi gorunur" + (info == null ? " (yazi yok)" : " (" + info.Visible + ", " + info.ForeColor.Name + ", " + info.Text.Split('\n')[0] + ")"));
            Print(f, shotStem + "19.png");
        }
        finally { Net.Access = real; Kept.File = kept; Handy.FlushDns = realDns; MainForm.PretendAdmin = false; }
    }
}

/// Gercek baglantiyi bulur ama ping, ad cozme ve yenileme sahtedir
class FakeNetReal : NetAccess
{
    readonly FakeNet fake;
    public FakeNetReal(FakeNet f) { fake = f; }
    public override long Ping(IPAddress a) { return fake.Ping(a); }
    public override bool Resolve(string name) { return fake.Resolve(name); }
    public override string Renew(string name) { return fake.Renew(name); }
}
