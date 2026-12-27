// Gizlilik ve erişim > "Sertifikalar" (2.15): Windows'un guvendigi kok sertifikalardan Microsoft'un listesinde olmayanlar.
// Microsoft listesi: Windows'un kendi indirdigi authroot.stl (AuthRoot\AutoUpdate\EncodedCtl). Kaldirmadan once sertifikanin tam kopyasi
// araclar.txt'ye yazilir; "Geri koy" aynen geri ekler. Microsoft listesindekilere ve Windows'un kendi eski sertifikalarina dokunulmaz.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class RootCert
    {
        public string Thumb = "", Name = "", Issuer = "", Store = "Root";
        public bool User, Policy, Listed, Windows, Removed;
        public DateTime NotAfter;
        public byte[] Blob;
        public bool Removable { get { return !Listed && !Windows && !Policy; } }
        public string Key { get { return "sertifika|" + (User ? "U" : "M") + "|" + Store + "|" + Thumb; } }
    }

    /// Sertifika depolarina erisim; testler gercek depolara dokunmasin diye degistirilebilir
    public class CertAccess
    {
        static readonly object[][] Places =
        {
            new object[] { true, "Root", false, @"HKEY_CURRENT_USER\Software\Microsoft\SystemCertificates\Root\Certificates" },
            new object[] { false, "Root", false, @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\SystemCertificates\Root\Certificates" },
            new object[] { false, "AuthRoot", false, @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\SystemCertificates\AuthRoot\Certificates" },
            new object[] { false, "Root", true, @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\SystemCertificates\Root\Certificates" },
            new object[] { true, "Root", true, @"HKEY_CURRENT_USER\Software\Policies\Microsoft\SystemCertificates\Root\Certificates" },
            new object[] { false, "Root", true, @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\EnterpriseCertificates\Root\Certificates" },
        };

        public virtual List<RootCert> List()
        {
            List<RootCert> all = new List<RootCert>();
            foreach (object[] p in Places)
            {
                string path = (string)p[3];
                RegistryKey root = path.StartsWith("HKEY_CURRENT_USER") ? Registry.CurrentUser : Registry.LocalMachine;
                using (RegistryKey k = Open(root, path.Substring(path.IndexOf('\\') + 1)))
                {
                    if (k == null) continue;
                    foreach (string n in k.GetSubKeyNames())
                        using (RegistryKey c = Open(k, n))
                        {
                            byte[] blob = c == null ? null : c.GetValue("Blob") as byte[];
                            if (blob == null) continue;
                            try
                            {
                                using (X509Certificate2 x = new X509Certificate2(blob))
                                    all.Add(new RootCert { Thumb = x.Thumbprint, Name = Shown(x), Issuer = x.GetNameInfo(X509NameType.SimpleName, true), NotAfter = x.NotAfter, User = (bool)p[0], Store = (string)p[1], Policy = (bool)p[2], Blob = blob });
                            }
                            catch (CryptographicException) { }
                        }
                }
            }
            return all;
        }

        static string Shown(X509Certificate2 x)
        {
            string n = x.FriendlyName;
            if (string.IsNullOrEmpty(n)) n = x.GetNameInfo(X509NameType.SimpleName, false);
            return string.IsNullOrEmpty(n) ? x.Subject : n;
        }

        static RegistryKey Open(RegistryKey k, string path)
        {
            try { return k.OpenSubKey(path); }
            catch (System.Security.SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// Microsoft'un guvenilen kok listesindeki parmak izleri; liste yoksa bos
        public virtual HashSet<string> MicrosoftList()
        {
            HashSet<string> r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            byte[] data = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\SystemCertificates\AuthRoot\AutoUpdate", "EncodedCtl", null) as byte[];
            if (data == null) return r;
            IntPtr c = CertCreateCTLContext(0x10001, data, (uint)data.Length); // X509_ASN_ENCODING | PKCS_7_ASN_ENCODING
            if (c == IntPtr.Zero) return r;
            try
            {
                CTL_CONTEXT ctx = (CTL_CONTEXT)Marshal.PtrToStructure(c, typeof(CTL_CONTEXT));
                CTL_INFO info = (CTL_INFO)Marshal.PtrToStructure(ctx.pCtlInfo, typeof(CTL_INFO));
                int size = Marshal.SizeOf(typeof(CTL_ENTRY));
                for (int i = 0; i < info.cCTLEntry; i++)
                {
                    CTL_ENTRY e = (CTL_ENTRY)Marshal.PtrToStructure(new IntPtr(info.rgCTLEntry.ToInt64() + i * size), typeof(CTL_ENTRY));
                    byte[] id = new byte[e.SubjectIdentifier.cbData];
                    Marshal.Copy(e.SubjectIdentifier.pbData, id, 0, id.Length);
                    r.Add(BitConverter.ToString(id).Replace("-", ""));
                }
            }
            finally { CertFreeCTLContext(c); }
            return r;
        }

        static X509Store Open(RootCert c) { return new X509Store(c.Store, c.User ? StoreLocation.CurrentUser : StoreLocation.LocalMachine); }

        /// Kullanici deposunda Windows ayrica onay sorar; vazgecilirse false
        public virtual bool Remove(RootCert c)
        {
            X509Store s = Open(c);
            try
            {
                s.Open(OpenFlags.ReadWrite);
                X509Certificate2Collection found = s.Certificates.Find(X509FindType.FindByThumbprint, c.Thumb, false);
                if (found.Count == 0) return true;
                s.Remove(found[0]);
            }
            catch (CryptographicException e) { if (IsDenied(e)) throw new UnauthorizedAccessException(); return false; }
            finally { s.Close(); }
            return !Has(c);
        }

        public virtual bool Add(RootCert c, byte[] blob)
        {
            X509Store s = Open(c);
            try
            {
                s.Open(OpenFlags.ReadWrite);
                using (X509Certificate2 x = new X509Certificate2(blob)) s.Add(x);
            }
            catch (CryptographicException e) { if (IsDenied(e)) throw new UnauthorizedAccessException(); return false; }
            finally { s.Close(); }
            return Has(c);
        }

        static bool IsDenied(CryptographicException e) { return e.HResult == unchecked((int)0x80070005) || e.Message.Contains("0x80070005"); }

        /// Sertifika kendi fiziksel deposunda duruyor mu
        static bool Has(RootCert c)
        {
            string path = (c.User ? @"Software\Microsoft\SystemCertificates\" : @"SOFTWARE\Microsoft\SystemCertificates\") + c.Store + @"\Certificates\" + c.Thumb;
            using (RegistryKey k = (c.User ? Registry.CurrentUser : Registry.LocalMachine).OpenSubKey(path)) return k != null;
        }

        [StructLayout(LayoutKind.Sequential)] struct BLOB { public uint cbData; public IntPtr pbData; }
        [StructLayout(LayoutKind.Sequential)] struct CTL_CONTEXT { public uint dwMsgAndCertEncodingType; public IntPtr pbCtlEncoded; public uint cbCtlEncoded; public IntPtr pCtlInfo; public IntPtr hCertStore; public IntPtr hCryptMsg; public IntPtr pbCtlContent; public uint cbCtlContent; }
        [StructLayout(LayoutKind.Sequential)] struct FILETIME { public uint low, high; }
        [StructLayout(LayoutKind.Sequential)] struct CTL_USAGE { public uint cUsageIdentifier; public IntPtr rgpszUsageIdentifier; }
        [StructLayout(LayoutKind.Sequential)] struct ALGORITHM { public IntPtr pszObjId; public BLOB Parameters; }
        [StructLayout(LayoutKind.Sequential)] struct CTL_INFO { public uint dwVersion; public CTL_USAGE SubjectUsage; public BLOB ListIdentifier; public BLOB SequenceNumber; public FILETIME ThisUpdate, NextUpdate; public ALGORITHM SubjectAlgorithm; public uint cCTLEntry; public IntPtr rgCTLEntry; public uint cExtension; public IntPtr rgExtension; }
        [StructLayout(LayoutKind.Sequential)] struct CTL_ENTRY { public BLOB SubjectIdentifier; public uint cAttribute; public IntPtr rgAttribute; }
        [DllImport("crypt32.dll", SetLastError = true)] static extern IntPtr CertCreateCTLContext(uint encoding, byte[] data, uint size);
        [DllImport("crypt32.dll")] static extern bool CertFreeCTLContext(IntPtr ctl);
    }

    public static class RootCerts
    {
        public static CertAccess Access = new CertAccess();
        const string Prefix = "sertifika|";
        /// Windows'un calismasi icin gereken eski Microsoft/VeriSign kokleri: Microsoft listesinde olmasalar da dokunulmaz
        public static readonly HashSet<string> Builtin = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "A43489159A520F0D93D032CCAF37E7FE20A8B419", "CDD4EEAE6000AC7F40C3802C171E30148030C072", "245C97DF7514E7CF2DF8BE72AE957B9E04741E85",
            "7F88CD7223F3C813818C994614A89C99FA3B5247", "18F7C1FCC3090203FD5BAA2F861A754976C8DD25", "BE36A4562FB2EE05DBB3D32323ADF445084ED656",
            "742C3192E607E424EB4549542BE1BBC53E6174E2", "3B1EFD3A66EA28B16697394703A72CA340A05BD5", "8F43288AD272F3103B6FB1428485EA3014C0BCFE",
        };
        /// Microsoft listesi bu bilgisayarda var mi (son okumada)
        public static bool HasList = true;

        public static List<RootCert> Read()
        {
            HashSet<string> list = Access.MicrosoftList();
            HasList = list.Count > 0;
            List<RootCert> all = Access.List();
            foreach (RootCert c in all) { c.Listed = list.Contains(c.Thumb); c.Windows = Builtin.Contains(c.Thumb); }
            // Ayni sertifika hem kullanici hem bilgisayar deposundaysa ikisi de gosterilir (ayri kaldirilir)
            foreach (KeyValuePair<string, string> k in Kept.Starting(Prefix))
            {
                if (all.Any(c => c.Key == k.Key)) continue;
                string[] p = k.Key.Split('|');
                if (p.Length != 4) continue;
                byte[] blob = Convert.FromBase64String(k.Value);
                RootCert r = new RootCert { User = p[1] == "U", Store = p[2], Thumb = p[3], Removed = true, Blob = blob, Name = p[3] };
                try { using (X509Certificate2 x = new X509Certificate2(blob)) { r.Name = string.IsNullOrEmpty(x.FriendlyName) ? x.GetNameInfo(X509NameType.SimpleName, false) : x.FriendlyName; r.Issuer = x.GetNameInfo(X509NameType.SimpleName, true); r.NotAfter = x.NotAfter; } }
                catch (CryptographicException) { }
                all.Add(r);
            }
            return all;
        }

        /// Kaldirir; kopyasi once saklanir. false: Windows'un onay penceresinde vazgecildi
        public static bool Remove(RootCert c)
        {
            if (!c.Removable) throw new InvalidOperationException("Bu sertifika Windows'un ya da Microsoft listesinin; buradan kaldırılmaz.");
            Kept.Keep(c.Key, Convert.ToBase64String(c.Blob));
            bool ok = false;
            try { ok = Access.Remove(c); }
            finally { if (!ok) Kept.Drop(c.Key); }
            return ok;
        }

        public static bool Restore(RootCert c)
        {
            string v = Kept.Get(c.Key);
            if (v == null) return true;
            if (!Access.Add(c, Convert.FromBase64String(v))) return false;
            Kept.Drop(c.Key);
            return true;
        }

        public static int OursCount() { return Kept.Starting(Prefix).Count; }
    }

    public partial class MainForm
    {
        readonly Grid certs = new Grid(0, false, "Sertifika", 300, "Kim verdi", 220, "Nerede", 150, "Bitiş", 90, "Durum", 280);
        List<RootCert> certList;
        Button certRefresh, certToggle, certManager;
        bool certBusy;

        void SetupCerts()
        {
            certs.Sections = new[] { new Section("Microsoft listesinde olmayanlar", Tone.Warn), new Section("Buradan kaldırılanlar", Tone.Idle), new Section("Windows'un ve Microsoft listesindekiler", Tone.Good) };
            certs.Empty = "Sayfa açılınca okunur…";
            certRefresh = Tool("Yenile", LoadCerts);
            certToggle = Tool("Kaldır…", ToggleCert);
            certToggle.AccessibleName = "Sertifika";
            certManager = Tool("Sertifika yöneticisi", () => { RootCert c = certs.Selected as RootCert; OpenProgram(c != null && !c.User ? "certlm.msc" : "certmgr.msc", ""); });
            AddTab(TabCerts, "Sertifikalar", certs, certRefresh, certToggle, certManager);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabCerts && certList == null && !certBusy) LoadCerts(); };
        }

        public bool CertsLoaded { get { return certList != null && !certBusy; } }

        void LoadCerts()
        {
            if (certBusy) return;
            certBusy = true;
            certRefresh.Enabled = false;
            List<RootCert> got = null;
            Background(() => { got = RootCerts.Read(); }, () =>
            {
                certBusy = false;
                certRefresh.Enabled = true;
                certList = got ?? new List<RootCert>();
                certs.Empty = "Sertifika okunamadı.";
                ShowCerts();
            });
        }

        static string CertPlace(RootCert c) { return (c.User ? "Bu kullanıcı" : "Bilgisayar") + (c.Policy ? " (ilke)" : c.Store == "AuthRoot" ? " (otomatik)" : ""); }

        static string CertState(RootCert c)
        {
            if (c.Removed) return "Buradan kaldırıldı";
            if (c.Windows) return "Windows'un kendi eski sertifikası";
            if (c.Listed) return "Microsoft listesinde";
            string s = c.Policy ? "Kurum ilkesiyle eklenmiş" : "Microsoft listesinde yok";
            if (c.Name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) s += " · bu bilgisayarın adıyla";
            if (c.NotAfter != DateTime.MinValue && c.NotAfter < DateTime.Now) s += " · süresi dolmuş";
            return s;
        }

        void ShowCerts()
        {
            if (certList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (RootCert c in certList)
            {
                int rank = c.Removed ? 1 : !RootCerts.HasList || c.Listed || c.Windows ? 2 : 0;
                rows.Add(Grid.In(rank, Grid.Row(c.Key + (c.Policy ? "|ilke" : ""), c, c.Name, c.Issuer == "" ? "–" : c.Issuer, CertPlace(c), Cell(c.NotAfter.Ticks, c.NotAfter == DateTime.MinValue ? "–" : c.NotAfter.ToString("dd.MM.yyyy")), CertState(c))));
            }
            certs.Show(rows);
            Describe();
        }

        void ToggleCert()
        {
            RootCert c = certs.Selected as RootCert;
            if (c == null || !c.Removed && !c.Removable) return;
            if (!c.User && !IsAdmin && !PretendAdmin) { Denied("Bilgisayar deposundaki sertifikayı değiştirmek yönetici izni istiyor."); return; }
            bool ok = true;
            if (c.Removed)
            {
                if (!Ask("\"" + c.Name + "\" sertifikası geri konsun mu?" + (c.User ? "\n\nWindows ayrıca bir onay penceresi açar; orada \"Evet\" de." : ""))) return;
                Try(() => { ok = RootCerts.Restore(c); });
                if (!ok) Say("Sertifika geri konmadı (Windows'un penceresinde vazgeçilmiş olabilir). Kopyası saklı; yeniden deneyebilirsin.");
            }
            else
            {
                if (!Ask("\"" + c.Name + "\" sertifikası kaldırılsın mı?\n\nBu sertifikaya güvenen program ya da site (antivirüsün web koruması, şirket ağı, geliştirme aracı) hata verebilir. Kopyası saklanır; \"Geri koy\" ile aynen döner." +
                    (c.User ? "\n\nWindows ayrıca bir onay penceresi açar; orada \"Evet\" de." : ""))) return;
                Try(() => { ok = RootCerts.Remove(c); });
                if (!ok) Say("Sertifika kaldırılmadı (Windows'un penceresinde vazgeçilmiş olabilir).");
            }
            LoadCerts();
        }

        string CertsText()
        {
            RootCert c = certs.Selected as RootCert;
            certToggle.Enabled = c != null && (c.Removed || c.Removable) && !certBusy;
            certToggle.Text = c != null && c.Removed ? "Geri koy" : "Kaldır…";
            if (c != null)
            {
                string s = c.Name + (c.Issuer != "" && c.Issuer != c.Name ? " (veren: " + c.Issuer + ")" : "") + ": " + CertPlace(c).ToLowerInvariant() + " deposunda. " + (c.NotAfter == DateTime.MinValue ? "" : c.NotAfter.ToString("dd.MM.yyyy") + " tarihine kadar geçerli. ") + "Parmak izi " + c.Thumb + ".";
                if (c.Removed) return s + "\nBuradan kaldırıldı; \"Geri koy\" ile aynen geri gelir.";
                if (c.Windows) return s + "\nWindows'un kendi eski sertifikası; eski programların imzası için gerekir, dokunulmaz.";
                if (c.Listed) return s + "\nMicrosoft'un güvendiği sertifikalardan; dokunmaya gerek yok.";
                if (c.Policy) return s + "\nKurum ilkesiyle (okul, şirket) eklenmiş; buradan kaldırılmaz.";
                return s + "\nMicrosoft listesinde yok. Antivirüs web koruması, şirket ağı, uzaktan erişim ya da geliştirme araçları kendi sertifikasını ekler. Tanımıyorsan adını internette ara; kaldırırsan kopyası saklanır." +
                    (c.Name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? "\nBu bilgisayarın adıyla oluşturulmuş: genellikle bu bilgisayarda çalışan bir program (medya sunucusu, uzaktan erişim, yerel web sunucusu) kendisi üretir." : "");
            }
            if (certBusy || certList == null) return "Okunuyor…";
            if (!RootCerts.HasList) return "Microsoft'un güvenilen sertifika listesi bu bilgisayarda bulunamadı; karşılaştırma yapılamadı. Windows Update çalışınca liste iner.";
            int odd = certList.Count(x => !x.Removed && !x.Listed && !x.Windows);
            return (odd == 0 ? "✓ Bütün sertifikalar Microsoft'un listesinde ya da Windows'un kendisinin." : odd + " sertifika Microsoft'un güvenilen listesinde değil; seçip bak.") +
                "\nKötü niyetli programlar şifreli siteleri izlemek için buraya kendi sertifikasını ekleyebilir. Microsoft listesindekilere ve Windows'unkilere dokunulmaz.";
        }
    }
}
