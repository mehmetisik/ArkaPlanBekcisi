// Gizlilik ve erişim > "Kullanıcı hesapları" (2.15): bilgisayardaki yerel hesaplar ve dikkat edilecekleri. Yalnizca okur.
// Kaynak: NetUserEnum (duzey 2: yetki, bayraklar, son giris) ve NetUserGetInfo (duzey 24: Microsoft hesabi, SID). Yonetici izni istemez.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public class Account
    {
        public string Name = "", Full = "", Comment = "";
        public int Rid;
        public bool Enabled, Admin, Guest, NoPassword, Hidden, Microsoft, Me;
        public DateTime Last;
        public bool Windows { get { return Rid > 0 && Rid < 1000 || Name.Equals("WsiAccount", StringComparison.OrdinalIgnoreCase) || Name.StartsWith("defaultuser", StringComparison.OrdinalIgnoreCase); } }

        /// Dikkat edilecekler; bossa sorun yok
        public List<string> Warnings()
        {
            List<string> w = new List<string>();
            if (!Enabled) return w;
            if (Rid == 500) w.Add("Windows'un gizli Yönetici hesabı açık");
            if (Rid == 501 || Guest) w.Add("Misafir hesabı açık: şifresiz giriş yapılabilir");
            if (Hidden) w.Add(Admin ? "Giriş ekranında görünmeyen yönetici hesabı" : "Giriş ekranında görünmüyor");
            if (NoPassword && !Microsoft) w.Add("Şifre zorunlu değil; şifresi boş olabilir");
            return w;
        }
    }

    public static class Accounts
    {
        /// Testler sahte hesap verir
        public static Func<List<Account>> Fake;
        const string HiddenKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList";

        public static List<Account> Read()
        {
            if (Fake != null) return Fake();
            List<Account> all = new List<Account>();
            IntPtr buffer;
            uint read, total, resume = 0;
            int e = NetUserEnum(null, 2, 2, out buffer, 0xFFFFFFFF, out read, out total, ref resume); // 2: FILTER_NORMAL_ACCOUNT
            if (e != 0 && e != 234) throw new System.ComponentModel.Win32Exception(e);
            try
            {
                int size = Marshal.SizeOf(typeof(USER_INFO_2));
                for (int i = 0; i < read; i++)
                {
                    USER_INFO_2 u = (USER_INFO_2)Marshal.PtrToStructure(new IntPtr(buffer.ToInt64() + i * size), typeof(USER_INFO_2));
                    Account a = new Account
                    {
                        Name = u.name ?? "", Full = u.full_name ?? "", Comment = u.comment ?? "",
                        Enabled = (u.flags & 0x2) == 0, NoPassword = (u.flags & 0x20) != 0, // UF_ACCOUNTDISABLE, UF_PASSWD_NOTREQD
                        Admin = u.priv == 2, Guest = u.priv == 0,
                        Last = u.last_logon == 0 ? DateTime.MinValue : new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(u.last_logon).ToLocalTime()
                    };
                    Identity(a);
                    all.Add(a);
                }
            }
            finally { if (buffer != IntPtr.Zero) NetApiBufferFree(buffer); }
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(HiddenKey))
                if (k != null)
                    foreach (Account a in all) { object v = k.GetValue(a.Name); a.Hidden = v is int && (int)v == 0; }
            string me = Environment.UserName;
            foreach (Account a in all) a.Me = a.Name.Equals(me, StringComparison.OrdinalIgnoreCase);
            return all;
        }

        /// Microsoft hesabi mi ve SID'in son parcasi (500 Yonetici, 501 Misafir...)
        static void Identity(Account a)
        {
            IntPtr p;
            if (NetUserGetInfo(null, a.Name, 24, out p) == 0)
                try
                {
                    USER_INFO_24 u = (USER_INFO_24)Marshal.PtrToStructure(p, typeof(USER_INFO_24));
                    a.Microsoft = u.internet_identity;
                    if (u.user_sid != IntPtr.Zero) a.Rid = Rid(new SecurityIdentifier(u.user_sid));
                }
                finally { NetApiBufferFree(p); }
            if (a.Rid == 0)
                try { a.Rid = Rid((SecurityIdentifier)new NTAccount(Environment.MachineName, a.Name).Translate(typeof(SecurityIdentifier))); }
                catch (IdentityNotMappedException) { }
                catch (SystemException) { }
        }

        static int Rid(SecurityIdentifier s)
        {
            string v = s.Value;
            int i = v.LastIndexOf('-');
            int r;
            return i > 0 && int.TryParse(v.Substring(i + 1), out r) ? r : 0;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct USER_INFO_2
        {
            public string name, password;
            public uint password_age, priv;
            public string home_dir, comment;
            public uint flags;
            public string script_path;
            public uint auth_flags;
            public string full_name, usr_comment, parms, workstations;
            public uint last_logon, last_logoff, acct_expires, max_storage, units_per_week;
            public IntPtr logon_hours;
            public uint bad_pw_count, num_logons;
            public string logon_server;
            public uint country_code, code_page;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct USER_INFO_24
        {
            [MarshalAs(UnmanagedType.Bool)] public bool internet_identity;
            public uint flags;
            public string provider_name, principal_name;
            public IntPtr user_sid;
        }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserEnum(string server, uint level, uint filter, out IntPtr buffer, uint max, out uint read, out uint total, ref uint resume);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserGetInfo(string server, string user, uint level, out IntPtr buffer);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr buffer);
    }

    public partial class MainForm
    {
        readonly Grid accounts = new Grid(0, false, "Hesap", 260, "Tür", 100, "Durum", 80, "Son giriş", 130, "Not", 420);
        List<Account> accountList;
        Button accountRefresh, accountSettings;
        bool accountBusy;

        void SetupAccounts()
        {
            accounts.Sections = new[] { new Section("Dikkat", Tone.Warn), new Section("Açık hesaplar", Tone.Good), new Section("Kapalı hesaplar", Tone.Idle) };
            accounts.Empty = "Sayfa açılınca okunur…";
            accountRefresh = Tool("Yenile", LoadAccounts);
            accountSettings = Tool("Hesap ayarları", () => OpenProgram("ms-settings:otherusers", ""));
            AddTab(TabAccounts, "Kullanıcı hesapları", accounts, accountRefresh, accountSettings);
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == TabAccounts && accountList == null && !accountBusy) LoadAccounts(); };
        }

        public bool AccountsLoaded { get { return accountList != null && !accountBusy; } }

        void LoadAccounts()
        {
            if (accountBusy) return;
            accountBusy = true;
            accountRefresh.Enabled = false;
            List<Account> got = null;
            Background(() => { got = Accounts.Read(); }, () =>
            {
                accountBusy = false;
                accountRefresh.Enabled = true;
                accountList = got ?? new List<Account>();
                accounts.Empty = "Hesap okunamadı.";
                ShowAccounts();
            });
        }

        static string AccountName(Account a) { return a.Name + (a.Full != "" && a.Full != a.Name ? " (" + a.Full + ")" : "") + (a.Me ? " – sen" : ""); }

        void ShowAccounts()
        {
            if (accountList == null) return;
            List<ListViewItem> rows = new List<ListViewItem>();
            foreach (Account a in accountList)
            {
                List<string> w = a.Warnings();
                int rank = w.Count > 0 ? 0 : a.Enabled ? 1 : 2;
                string note = w.Count > 0 ? string.Join("; ", w.ToArray()) : a.Microsoft ? "Microsoft hesabıyla giriş" : a.Windows ? "Windows'un kendi hesabı" : a.Comment;
                rows.Add(Grid.In(rank, Grid.Row("h|" + a.Name, a, AccountName(a), a.Admin ? "Yönetici" : a.Guest ? "Misafir" : "Standart", a.Enabled ? "Açık" : "Kapalı",
                    Cell(a.Last.Ticks, a.Last == DateTime.MinValue ? "hiç" : Day(a.Last)), note)));
            }
            accounts.Show(rows);
            Describe();
        }

        string AccountsText()
        {
            Account a = accounts.Selected as Account;
            if (a != null)
            {
                List<string> w = a.Warnings();
                string s = AccountName(a) + ": " + (a.Admin ? "yönetici" : a.Guest ? "misafir" : "standart") + " hesap, " + (a.Enabled ? "açık" : "kapalı") + ". Son giriş: " + (a.Last == DateTime.MinValue ? "hiç" : Day(a.Last)) + "." +
                    (a.Comment != "" ? "\n" + a.Comment : "");
                if (w.Count > 0) s += "\nDikkat: " + string.Join("; ", w.ToArray()) + ". Bu hesabı sen açmadıysan \"Hesap ayarları\"ndan kaldır ya da şifre ver.";
                else if (!a.Enabled && a.Windows) s += "\nWindows'un kendi hesabı; kapalı durması normal.";
                return s;
            }
            if (accountBusy || accountList == null) return "Okunuyor…";
            int open = accountList.Count(x => x.Enabled), admins = accountList.Count(x => x.Enabled && x.Admin), warn = accountList.Count(x => x.Warnings().Count > 0);
            return open + " açık hesap, " + admins + " tanesi yönetici." + (warn > 0 ? " " + warn + " hesapta dikkat edilecek bir şey var." : " ✓ Dikkat edilecek bir şey yok.") +
                "\nTanımadığın açık bir hesap varsa biri bilgisayarına erişim bırakmış olabilir. Bu sayfa yalnızca okur; hesapları \"Hesap ayarları\"ndan yönetirsin.";
        }
    }
}
