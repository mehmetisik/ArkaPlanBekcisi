// Araçlar > Yedek (2.15): geri yukleme noktalarinin diskte kapladigi yer ve ust siniri.
// Sinir kucultulmeden once asil deger araclar.txt'ye yazilir; "Geri al" aynen geri koyar (silinen eski noktalar geri gelmez; sorulurken soylenir).
using System;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class ShadowInfo
    {
        public string Drive = "C:";
        public long Used, Max, Capacity;
        public bool Unbounded;
        public int Points;
    }

    /// Golge kopya alanina erisim (yonetici izni ister); testler sahtesini koyar
    public class ShadowAccess
    {
        /// null: bu diskte sistem korumasi kapali (alan yok)
        public virtual ShadowInfo Read()
        {
            string drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\');
            ShadowInfo i = new ShadowInfo { Drive = drive };
            string id = null;
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceID, Capacity FROM Win32_Volume WHERE DriveLetter = '" + drive + "'"))
                foreach (ManagementBaseObject o in s.Get()) using (o) { id = Convert.ToString(o["DeviceID"]); i.Capacity = Convert.ToInt64(o["Capacity"] ?? 0L); }
            if (id == null) return null;
            string guid = Guid(id);
            bool found = false;
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Volume, DiffVolume, UsedSpace, MaxSpace FROM Win32_ShadowStorage"))
                foreach (ManagementBaseObject o in s.Get())
                    using (o)
                    {
                        if (Guid(Convert.ToString(o["Volume"])) != guid) continue;
                        found = true;
                        i.Used = Convert.ToInt64(o["UsedSpace"] ?? 0L);
                        ulong max = Convert.ToUInt64(o["MaxSpace"] ?? 0UL);
                        i.Unbounded = max >= long.MaxValue;
                        i.Max = i.Unbounded ? i.Capacity : (long)max;
                    }
            if (!found) return null;
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT VolumeName FROM Win32_ShadowCopy"))
                foreach (ManagementBaseObject o in s.Get()) using (o) if (Guid(Convert.ToString(o["VolumeName"])) == guid) i.Points++;
            return i;
        }

        static string Guid(string s)
        {
            if (s == null) return "";
            int a = s.IndexOf("Volume{", StringComparison.OrdinalIgnoreCase);
            if (a < 0) return s;
            int b = s.IndexOf('}', a);
            return b < 0 ? s : s.Substring(a, b - a + 1).ToLowerInvariant();
        }

        /// max: bayt sayisi ya da "UNBOUNDED"
        public virtual void Resize(string drive, string max)
        {
            using (Process p = Process.Start(new ProcessStartInfo(Migration.System32("vssadmin.exe"), "Resize ShadowStorage /For=" + drive + " /On=" + drive + " /MaxSize=" + max) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
            {
                string said = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("Windows sınırı değiştirmedi. " + said.Trim());
            }
        }
    }

    public static class Shadow
    {
        public static ShadowAccess Access = new ShadowAccess();
        public const string KeptId = "geri-yukleme-alani";
        const string Id = KeptId;

        /// Onerilen sinir: diskin %5'i, en az 2 GB
        public static long Target(ShadowInfo i) { return Math.Max(2L << 30, i.Capacity / 20); }
        public static bool Small(ShadowInfo i) { return !i.Unbounded && i.Max <= Target(i) * 21 / 20; }
        public static bool Ours() { return Kept.Get(Id) != null; }

        public static void Shrink(ShadowInfo i)
        {
            bool had = Ours();
            Kept.Keep(Id, i.Drive + "|" + (i.Unbounded ? "UNBOUNDED" : i.Max.ToString()));
            try { Access.Resize(i.Drive, Target(i).ToString()); }
            catch { if (!had) Kept.Drop(Id); throw; }
        }

        public static bool Restore()
        {
            string v = Kept.Get(Id);
            if (v == null) return false;
            string[] p = v.Split('|');
            Access.Resize(p[0], p[1]);
            Kept.Drop(Id);
            return true;
        }

        public static string Text(ShadowInfo i)
        {
            return Recycle.Size(i.Used) + " kullanılıyor, sınır " + (i.Unbounded ? "yok (diskin tamamı)" : Recycle.Size(i.Max) + " (diskin %" + Math.Round(100.0 * i.Max / Math.Max(1, i.Capacity)) + "'i)") + ", " + i.Points + " geri yükleme noktası.";
        }
    }

    public partial class MainForm
    {
        Label shadowState;
        Button shadowButton, shadowBack;
        public bool ShadowBusy { get; private set; }

        void SetupShadowTool()
        {
            shadowButton = Tool("Bak…", CheckShadow);
            shadowButton.AccessibleName = "Geri yükleme alanı";
            shadowBack = Tool("Geri al", RestoreShadow);
            shadowBack.AccessibleName = "Geri yükleme alanını geri al";
            shadowState = AddTool("Geri yükleme noktalarının yeri", "Geri yükleme noktalarının diskte ne kadar yer kapladığını gösterir. İstersen üst sınırı diskin %5'ine indirir; eski sınır saklanır, \"Geri al\" ile aynen döner. Yönetici izni ister.", shadowButton, shadowBack);
            ShowShadowBack();
        }

        void ShowShadowBack() { bool ours = false; Try(() => { ours = Shadow.Ours(); }); shadowBack.Enabled = ours && !ShadowBusy; }

        void CheckShadow()
        {
            if (!IsAdmin && !PretendAdmin) { Denied("Geri yükleme noktalarının yerini görmek yönetici izni istiyor."); return; }
            ShadowBusy = true;
            shadowButton.Enabled = false;
            shadowState.Text = "Okunuyor…";
            ShadowInfo info = null;
            Background(() => { info = Shadow.Access.Read(); }, () =>
            {
                ShadowBusy = false;
                shadowButton.Enabled = true;
                if (info == null) { shadowState.Text = "Bu diskte geri yükleme noktaları kapalı; yer kaplamıyor."; ShowShadowBack(); return; }
                shadowState.Text = Shadow.Text(info);
                if (Shadow.Small(info)) { shadowState.Text += " ✓ Sınır zaten küçük."; ShowShadowBack(); return; }
                long target = Shadow.Target(info);
                string question = "Geri yükleme noktalarının sınırı " + (info.Unbounded ? "diskin tamamından" : Recycle.Size(info.Max) + "'tan") + " " + Recycle.Size(target) + "'a indirilsin mi?\n\n" +
                    (info.Used > target ? "Dikkat: şu an " + Recycle.Size(info.Used) + " kullanılıyor. Sınırı aşan kısım için Windows " + info.Points + " noktanın EN ESKİLERİNDEN bazılarını siler. Silinen noktalar geri gelmez; sınırı geri almak yalnızca yeri büyütür."
                        : "Şu an " + Recycle.Size(info.Used) + " kullanılıyor; var olan " + info.Points + " noktanın hepsi kalır. Yeni noktalar yer açmak için eskileri daha erken siler.") +
                    "\n\nEski sınır saklanır; \"Geri al\" ile aynen döner.";
                if (!Ask(question)) { ShowShadowBack(); return; }
                bool done = false;
                Try(() => { Shadow.Shrink(info); done = true; });
                if (done)
                {
                    ShadowInfo now = null;
                    Try(() => { now = Shadow.Access.Read(); });
                    shadowState.Text = "✓ Sınır küçültüldü. " + (now != null ? Shadow.Text(now) : "");
                }
                ShowShadowBack();
            });
        }

        void RestoreShadow()
        {
            if (!IsAdmin && !PretendAdmin) { Denied("Geri yükleme noktalarının sınırını geri almak yönetici izni istiyor."); return; }
            if (!Ask("Geri yükleme noktalarının eski sınırı geri gelsin mi?\n\nSilinmiş eski noktalar geri gelmez; yalnızca yer sınırı eski haline döner.")) return;
            bool done = false;
            Try(() => { done = Shadow.Restore(); });
            if (done) shadowState.Text = "✓ Eski sınır geri geldi.";
            ShowShadowBack();
        }
    }
}
