// Araçlar sekmesinin kayit defteri disindaki ayarlari: guc plani ve hazirda bekletme.
// Asil durum once araclar.txt'ye yazilir; "eski haline getir" onu aynen geri getirir.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    /// Asil durumlar: kimlik ve deger, sekmeyle ayrilmis
    public static class Kept
    {
        public static string File = Path.Combine(Watch.Folder, "araclar.txt");

        static Dictionary<string, string> Load()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            if (System.IO.File.Exists(File))
                foreach (string line in System.IO.File.ReadAllLines(File, Encoding.UTF8)) { string[] p = line.Split('\t'); if (p.Length == 2) d[p[0]] = p[1]; }
            return d;
        }

        static void Save(Dictionary<string, string> d)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File));
            List<string> l = new List<string>();
            foreach (KeyValuePair<string, string> x in d) l.Add(x.Key + "\t" + x.Value);
            System.IO.File.WriteAllLines(File, l.ToArray(), Encoding.UTF8);
            Yedek.Save(File);
        }

        // Telefon isleri arka plandan yazarken pencere okuyabilir: dosya ayni anda iki kez acilmasin (2.30)
        static readonly object gate = new object();
        public static string Get(string id) { string v; lock (gate) return Load().TryGetValue(id, out v) ? v : null; }
        /// Ilk saklanan asil deger korunur
        public static void Keep(string id, string value) { lock (gate) { Dictionary<string, string> d = Load(); if (d.ContainsKey(id)) return; d[id] = value; Save(d); } }
        /// Var olanin yerine yazar (2.42)
        public static void Put(string id, string value) { lock (gate) { Dictionary<string, string> d = Load(); d[id] = value; Save(d); } }
        public static void Drop(string id) { lock (gate) { Dictionary<string, string> d = Load(); if (d.Remove(id)) Save(d); } }
        /// Adi boyle baslayan saklanmis degerler (2.14)
        public static List<KeyValuePair<string, string>> Starting(string prefix) { lock (gate) return Load().Where(x => x.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList(); }
    }

    /// Guc ayarlarina erisim; testler gercek ayarlara dokunmasin diye degistirilebilir
    public class PowerAccess
    {
        public virtual Guid Active()
        {
            IntPtr p;
            Check(PowerGetActiveScheme(IntPtr.Zero, out p));
            try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); }
            finally { LocalFree(p); }
        }

        public virtual void SetActive(Guid g) { Check(PowerSetActiveScheme(IntPtr.Zero, ref g)); }

        public virtual bool Has(Guid g)
        {
            byte[] buffer = new byte[16];
            for (uint i = 0; ; i++)
            {
                uint size = 16;
                uint e = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16, i, buffer, ref size); // 16: guc planlari
                if (e == 259) return false; // liste bitti
                Check(e);
                if (new Guid(buffer) == g) return true;
            }
        }

        /// [0] destekliyor mu, [1] acik mi (hiberfil.sys var)
        public virtual bool[] Hibernate()
        {
            byte[] c = new byte[256];
            if (!GetPwrCapabilities(c)) throw new Win32Exception();
            return new[] { c[6] != 0 || c[8] != 0, c[8] != 0 };
        }

        public virtual void SetHibernate(bool on) { PowerCfg(on ? "/hibernate on" : "/hibernate off"); }

        /// HiberFileType: 1 kucuk, 2 tam; yoksa -1
        public virtual int HiberType()
        {
            object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power", "HiberFileType", null);
            return v is int ? (int)v : -1;
        }

        public virtual void SetHiberType(int type) { if (type == 1 || type == 2) PowerCfg("/hibernate /type " + (type == 1 ? "reduced" : "full")); }

        public virtual long HiberSize()
        {
            try { FileInfo f = new FileInfo(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "hiberfil.sys")); return f.Exists ? f.Length : 0; }
            catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException) return 0; throw; }
        }

        static void PowerCfg(string args)
        {
            using (Process p = Process.Start(new ProcessStartInfo("powercfg.exe", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
            {
                string said = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("Windows güç ayarını değiştirmedi. " + said.Trim());
            }
        }

        static void Check(uint e) { if (e != 0) throw new Win32Exception((int)e); }

        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")] static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr sub, uint access, uint index, byte[] buffer, ref uint size);
        [DllImport("powrprof.dll")] static extern bool GetPwrCapabilities([Out] byte[] caps);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    }

    public static class Power
    {
        public static PowerAccess Access = new PowerAccess();
        public static readonly Guid High = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        const string PlanId = "guc-plani", HiberId = "hazirda-bekletme";

        // ---- Yuksek performans ----
        public static bool HighUsable() { return Access.Has(High); }
        public static bool HighOn() { return Access.Active() == High; }
        public static bool HighOurs() { return Kept.Get(PlanId) != null; }

        public static void SetHigh(bool on)
        {
            if (on)
            {
                Guid now = Access.Active();
                if (now == High) return;
                Kept.Keep(PlanId, now.ToString());
                Access.SetActive(High);
            }
            else
            {
                string s = Kept.Get(PlanId);
                Guid back = s == null ? Balanced : new Guid(s);
                if (!Access.Has(back)) back = Balanced; // asil plan sonradan silinmis
                if (Access.Active() == High) Access.SetActive(back); // sonradan elle secilen plani ezme
                Kept.Drop(PlanId);
            }
            if (HighOn() != on) throw new InvalidOperationException("Windows güç planını değiştirmedi.");
        }

        // ---- Hazirda bekletme: "acik" burada dosyanin kaldirilmis olmasidir ----
        public static bool HiberUsable() { return Access.Hibernate()[0] || HiberOurs(); }
        public static bool HiberRemoved() { return !Access.Hibernate()[1]; }
        public static bool HiberOurs() { return Kept.Get(HiberId) != null; }

        public static void SetHiberRemoved(bool removed)
        {
            if (removed)
            {
                if (HiberRemoved()) return;
                Kept.Keep(HiberId, Access.HiberType().ToString());
                Access.SetHibernate(false);
            }
            else
            {
                string s = Kept.Get(HiberId);
                int type;
                if (HiberRemoved()) Access.SetHibernate(true);
                if (s != null && int.TryParse(s, out type) && type != Access.HiberType()) Access.SetHiberType(type); // tam ya da kucuk: asli neyse
                Kept.Drop(HiberId);
            }
            if (HiberRemoved() != removed) throw new InvalidOperationException("Windows hazırda bekletme ayarını değiştirmedi.");
        }
    }
}
