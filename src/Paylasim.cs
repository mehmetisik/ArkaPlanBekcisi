// Ağ > "Paylaşılan klasörler" (2.15): agdaki baska cihazlarin gorebildigi klasorler ve kimin erisebildigi.
// Kapatmadan once paylasimin tamami (yol, aciklama, izinler, cevrimdisi ayari) araclar.txt'ye yazilir; "Yeniden paylaş" aynen geri kurar.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace ArkaPlanBekcisi
{
    public class Share
    {
        public string Name = "", Path = "", Remark = "", Access = "";
        public uint Type;
        public int Uses = -1;
        /// Bu programla kapatildi; yeniden paylasilabilir
        public bool Closed;
        /// C$, ADMIN$, IPC$ gibi Windows'un yonetim paylasimlari
        public bool Special { get { return (Type & 0x80000000) != 0; } }
        public bool Folder { get { return (Type & 0xFF) == 0; } }
    }

    /// Paylasimin tam kaydi
    public class ShareBackup
    {
        public string Name = "", Path = "", Remark = "", Sddl = "";
        public uint Type, Flags;
        public int MaxUses = -1;

        public string Encode()
        {
            string s = string.Join("\u001f", new[] { Name, Path, Remark, Sddl, Type.ToString(), Flags.ToString(), MaxUses.ToString() });
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        }

        public static ShareBackup Decode(string v)
        {
            string[] p = Encoding.UTF8.GetString(Convert.FromBase64String(v)).Split('\u001f');
            return new ShareBackup { Name = p[0], Path = p[1], Remark = p[2], Sddl = p[3], Type = uint.Parse(p[4]), Flags = uint.Parse(p[5]), MaxUses = int.Parse(p[6]) };
        }
    }

    /// Windows paylasimlarina erisim; testler gercek paylasimlara dokunmasin diye degistirilebilir
    public class ShareAccess
    {
        public virtual List<Share> List()
        {
            List<Share> all = new List<Share>();
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, Path, Type, Description FROM Win32_Share"))
                foreach (ManagementBaseObject o in s.Get())
                    using (o) all.Add(new Share { Name = Convert.ToString(o["Name"]) ?? "", Path = Convert.ToString(o["Path"]) ?? "", Remark = Convert.ToString(o["Description"]) ?? "", Type = Convert.ToUInt32(o["Type"] ?? 0u) });
            return all;
        }

        /// Paylasimin tam kaydi (yonetici izni ister); izin yoksa null
        public virtual ShareBackup Save(string name, out int uses)
        {
            uses = -1;
            IntPtr p;
            int e = NetShareGetInfo(null, name, 502, out p);
            if (e == 5) return null;
            Check(e);
            ShareBackup b;
            try
            {
                SHARE_INFO_502 i = (SHARE_INFO_502)Marshal.PtrToStructure(p, typeof(SHARE_INFO_502));
                b = new ShareBackup { Name = i.netname ?? name, Path = i.path ?? "", Remark = i.remark ?? "", Type = i.type, MaxUses = i.max_uses };
                uses = i.current_uses;
                if (i.security_descriptor != IntPtr.Zero)
                {
                    byte[] sd = new byte[GetSecurityDescriptorLength(i.security_descriptor)];
                    Marshal.Copy(i.security_descriptor, sd, 0, sd.Length);
                    b.Sddl = new RawSecurityDescriptor(sd, 0).GetSddlForm(AccessControlSections.All);
                }
            }
            finally { NetApiBufferFree(p); }
            IntPtr f;
            if (NetShareGetInfo(null, name, 1005, out f) == 0)
                try { b.Flags = (uint)Marshal.ReadInt32(f); }
                finally { NetApiBufferFree(f); }
            return b;
        }

        public virtual void Delete(string name) { Check(NetShareDel(null, name, 0)); }

        public virtual void Add(ShareBackup b)
        {
            IntPtr sd = IntPtr.Zero;
            try
            {
                if (b.Sddl != "")
                {
                    RawSecurityDescriptor raw = new RawSecurityDescriptor(b.Sddl);
                    byte[] bytes = new byte[raw.BinaryLength];
                    raw.GetBinaryForm(bytes, 0);
                    sd = Marshal.AllocHGlobal(bytes.Length);
                    Marshal.Copy(bytes, 0, sd, bytes.Length);
                }
                SHARE_INFO_502 i = new SHARE_INFO_502 { netname = b.Name, type = b.Type, remark = b.Remark, max_uses = b.MaxUses, path = b.Path, security_descriptor = sd };
                uint bad;
                Check(NetShareAdd(null, 502, ref i, out bad));
                uint flags = b.Flags;
                if (flags != 0) NetShareSetInfo(null, b.Name, 1005, ref flags, out bad);
            }
            finally { if (sd != IntPtr.Zero) Marshal.FreeHGlobal(sd); }
        }

        static void Check(int e)
        {
            if (e == 0) return;
            if (e == 5) throw new UnauthorizedAccessException();
            if (e == 2310) throw new InvalidOperationException("Bu adla bir paylaşım yok.");
            if (e == 2118) throw new InvalidOperationException("Bu adla bir paylaşım zaten var.");
            if (e == 2116) throw new InvalidOperationException("Paylaşılan klasör artık yok.");
            throw new Win32Exception(e);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHARE_INFO_502
        {
            public string netname;
            public uint type;
            public string remark;
            public uint permissions;
            public int max_uses, current_uses;
            public string path, passwd;
            public uint reserved;
            public IntPtr security_descriptor;
        }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetShareGetInfo(string server, string name, uint level, out IntPtr buffer);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetShareAdd(string server, uint level, ref SHARE_INFO_502 buffer, out uint bad);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetShareSetInfo(string server, string name, uint level, ref uint buffer, out uint bad);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetShareDel(string server, string name, uint reserved);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr buffer);
        [DllImport("advapi32.dll")] static extern uint GetSecurityDescriptorLength(IntPtr sd);
    }

    public static class Shares
    {
        public static ShareAccess Access = new ShareAccess();
        const string Prefix = "paylasim|";

        /// Acik paylasimlar ve bu programla kapatilanlar; yonetici ise kimlerin erisebildigi de
        public static List<Share> Read()
        {
            List<Share> all = Access.List();
            foreach (Share s in all)
            {
                if (s.Special || !s.Folder) continue;
                int uses;
                ShareBackup b = Access.Save(s.Name, out uses);
                s.Uses = uses;
                s.Access = b == null ? "Görmek için yönetici olarak aç" : Who(b.Sddl);
            }
            foreach (KeyValuePair<string, string> k in Kept.Starting(Prefix))
            {
                string name = k.Key.Substring(Prefix.Length);
                if (all.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                ShareBackup b = ShareBackup.Decode(k.Value);
                all.Add(new Share { Name = name, Path = b.Path, Remark = b.Remark, Type = b.Type, Closed = true, Access = Who(b.Sddl) });
            }
            return all;
        }

        /// Paylasim izinleri okunur yaziyla: "Herkes: okuma; mehme: tam denetim"
        public static string Who(string sddl)
        {
            if (sddl == "") return "Herkes: tam denetim";
            RawSecurityDescriptor sd = new RawSecurityDescriptor(sddl);
            if (sd.DiscretionaryAcl == null) return "Herkes: tam denetim";
            List<string> parts = new List<string>();
            foreach (GenericAce a in sd.DiscretionaryAcl)
            {
                CommonAce c = a as CommonAce;
                if (c == null) continue;
                string who;
                if (c.SecurityIdentifier.IsWellKnown(WellKnownSidType.WorldSid)) who = "Herkes";
                else try { who = c.SecurityIdentifier.Translate(typeof(NTAccount)).Value; int i = who.IndexOf('\\'); if (i >= 0) who = who.Substring(i + 1); }
                    catch (IdentityNotMappedException) { who = c.SecurityIdentifier.Value; }
                int m = c.AccessMask;
                string what = (m & 0x1F01FF) == 0x1F01FF ? "tam denetim" : (m & 0x1301BF) == 0x1301BF ? "değiştirme" : (m & 0x1200A9) == 0x1200A9 ? "okuma" : "özel izin";
                parts.Add(who + ": " + (c.AceQualifier == AceQualifier.AccessDenied ? "yasak" : what));
            }
            return parts.Count == 0 ? "Kimse" : string.Join("; ", parts.ToArray());
        }

        public static bool Ours(string name) { return Kept.Get(Prefix + name) != null; }

        /// Paylasimi kapatir; asil kaydi once saklanir
        public static void Close(Share s)
        {
            if (s.Special || !s.Folder) throw new InvalidOperationException("Windows'un kendi paylaşımı; buradan kapatılmaz.");
            int uses;
            ShareBackup b = Access.Save(s.Name, out uses);
            if (b == null) throw new UnauthorizedAccessException();
            Kept.Keep(Prefix + s.Name, b.Encode());
            Access.Delete(s.Name);
        }

        public static void Reopen(string name)
        {
            string v = Kept.Get(Prefix + name);
            if (v == null) return;
            try { Access.Add(ShareBackup.Decode(v)); }
            catch (InvalidOperationException e) { if (!e.Message.Contains("zaten var")) throw; } // elle yeniden paylasilmis
            Kept.Drop(Prefix + name);
        }

        public static int OursCount() { return Kept.Starting(Prefix).Count; }
    }

    public partial class MainForm
    {
        readonly Grid sharesGrid = new Grid(0, false, "Paylaşım", 170, "Klasör", 280, "Kimler erişebilir", 330, "Durum", 150);
        List<Share> shareList;
        Button shareRefresh, shareToggle, shareOpen;
        bool shareBusy;

        void SetupShares()
        {
            sharesGrid.Sections = new[] { new Section("Ağa açık klasörler", Tone.Warn), new Section("Buradan kapatılanlar", Tone.Idle), new Section("Windows'un yönetim paylaşımları", Tone.Good) };
            sharesGrid.Empty = "Sayfa açılınca okunur…";
            shareRefresh = Tool("Yenile", LoadShares);
            shareToggle = Tool("Paylaşımı kapat", ToggleShare);
            shareToggle.AccessibleName = "Paylaşım";
            shareOpen = Tool("Klasörü aç", () => { Share s = sharesGrid.Selected as Share; if (s != null && s.Path != "") OpenFolder(s.Path); });
            AddTab(TabShares, "Paylaşılan klasörler", sharesGrid, shareRefresh, shareToggle, shareOpen);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabShares && shareList == null && !shareBusy) LoadShares(); };
        }

        public bool SharesLoaded { get { return shareList != null && !shareBusy; } }

        void LoadShares()
        {
            if (shareBusy) return;
            shareBusy = true;
            shareRefresh.Enabled = false;
            List<Share> got = null;
            Background(() => { got = Shares.Read(); }, () =>
            {
                shareBusy = false;
                shareRefresh.Enabled = true;
                shareList = got ?? new List<Share>();
                sharesGrid.Empty = "Paylaşılan klasör yok.";
                ShowShares();
            });
        }

        void ShowShares()
        {
            if (shareList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Share s in shareList)
            {
                int rank = s.Special ? 2 : s.Closed ? 1 : 0;
                string state = s.Special ? "Windows'un" : s.Closed ? "Kapatıldı" : !s.Folder ? "Açık (yazıcı/aygıt)" : "Açık" + (s.Uses > 0 ? ", " + s.Uses + " bağlı" : "");
                rows.Add(Grid.In(rank, Grid.Row("p|" + s.Name, s, s.Name, s.Path == "" ? "–" : s.Path, s.Special ? "Yalnızca yöneticiler" : s.Access == "" ? "–" : s.Access, state)));
            }
            sharesGrid.Show(rows);
            Describe();
        }

        void ToggleShare()
        {
            Share s = sharesGrid.Selected as Share;
            if (s == null || s.Special || !s.Folder) return;
            if (!IsAdmin && !PretendAdmin) { Denied("Paylaşımı kapatıp açmak yönetici izni istiyor."); return; }
            if (s.Closed)
            {
                if (!Ask("\"" + s.Name + "\" (" + s.Path + ") yeniden paylaşılsın mı?\n\nEski izinleriyle aynen geri gelir.")) return;
                Try(() => Shares.Reopen(s.Name));
            }
            else
            {
                if (!Ask("\"" + s.Name + "\" (" + s.Path + ") paylaşımı kapatılsın mı?\n\nAğdaki öteki cihazlar bu klasörü göremez" + (s.Uses > 0 ? "; şu an bağlı " + s.Uses + " bağlantı kesilir" : "") + ". Klasöre ve içindekilere dokunulmaz.\nİzinleri saklanır; \"Yeniden paylaş\" ile aynen geri gelir.")) return;
                Try(() => Shares.Close(s));
            }
            LoadShares();
        }

        string SharesText()
        {
            Share s = sharesGrid.Selected as Share;
            shareToggle.Enabled = s != null && !s.Special && s.Folder && !shareBusy;
            shareToggle.Text = s != null && s.Closed ? "Yeniden paylaş" : "Paylaşımı kapat";
            shareOpen.Enabled = s != null && s.Path != "" && !s.Closed;
            if (s != null)
            {
                if (s.Special) return s.Name + ": Windows'un yönetim paylaşımı. Yalnızca bu bilgisayarın yönetici şifresini bilen bağlanabilir; Windows kendisi açar, kapatılmaz.";
                string t = s.Name + " → " + s.Path + (s.Closed ? "\nBuradan kapatıldı; \"Yeniden paylaş\" ile eski izinleriyle geri gelir." : "\nAğdaki cihazlar \\\\" + Environment.MachineName + "\\" + s.Name + " adresinden bu klasörü görebilir.") +
                    (s.Access != "" ? "\nPaylaşım izni: " + s.Access + ". Ayrıca klasörün kendi izinleri de geçerlidir." : "");
                if (s.Name.Equals("Users", StringComparison.OrdinalIgnoreCase)) t += "\n\"Users\", Windows'ta \"Ortak klasör paylaşımı\" açılınca oluşur; başkaları genellikle yalnızca Ortak (Public) klasörü açabilir.";
                return t;
            }
            if (shareBusy || shareList == null) return "Okunuyor…";
            int open = shareList.Count(x => !x.Special && !x.Closed);
            return (open == 0 ? "✓ Ağa açık klasör yok." : open + " klasör ağdaki öteki cihazlara açık.") + (IsAdmin ? "" : " Kimlerin erişebildiğini görmek için yönetici olarak aç.") +
                "\nTanımadığın ya da artık gerek olmayan paylaşımı seçip \"Paylaşımı kapat\"a bas; izinleri saklanır, aynen geri açılır.";
        }
    }
}
