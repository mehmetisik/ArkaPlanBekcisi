// Istege bagli: programin Windows acilinca saatin yaninda baslamasi. Kayit, kullanicinin kendi "Run" anahtarindadir.
using System;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ArkaPlanBekcisi
{
    public static class AutoStart
    {
        public const string Name = "ArkaPlanBekcisi", Option = "/saat", Id = "HKCU|Run|" + Name;
        static string Place { get { return WindowsStore.BasePath + @"\Run"; } }
        static string Command { get { return "\"" + Application.ExecutablePath + "\" " + Option; } }

        public static bool Enabled(WindowsStore store) { return store.Read(Kind.Acilis, Id) == States.Acik; }

        public static void Set(WindowsStore store, bool on)
        {
            if (on)
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Place)) k.SetValue(Name, Command);
                if (!Enabled(store)) store.Write(Kind.Acilis, Id, States.Acik); // Gorev Yoneticisi'nden kapatilmis olabilir
                return;
            }
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Place, true)) if (k != null) k.DeleteValue(Name, false);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(WindowsStore.BasePath + @"\Explorer\StartupApproved\Run", true)) if (k != null) k.DeleteValue(Name, false);
        }

        /// Exe'nin adi her surumde degisir: secenek aciksa kayit son acilan surumu gosterir
        public static void Refresh()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Place, true))
                    if (k != null && k.GetValue(Name) != null && !Command.Equals(k.GetValue(Name))) k.SetValue(Name, Command);
            }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            catch (IOException) { }
        }

        /// Kendi kaydimiz mi? Ada guvenilmez: calistirdigi dosyanin icerigi de bizimki olmali
        public static bool IsOwn(Entry e)
        {
            return e.Kind == Kind.Acilis && e.Id.Equals(Id, StringComparison.OrdinalIgnoreCase) && e.Command.Equals("\"" + e.File + "\" " + Option, StringComparison.OrdinalIgnoreCase) && Watch.SameContent(e.File, Application.ExecutablePath);
        }
    }

    public partial class MainForm
    {
        readonly CheckBox autoStart = new CheckBox { Text = "Windows açılınca başlasın", AutoSize = true, Margin = new Padding(3, 5, 14, 3) };
        bool syncing, hiddenStart;

        void SetupAutoStart()
        {
            SyncAutoStart();
            autoStart.CheckedChanged += delegate
            {
                if (syncing) return;
                bool on = autoStart.Checked;
                Try(() =>
                {
                    AutoStart.Set(store, on);
                    if (!on) { diary.Gone(Kind.Acilis, AutoStart.Id); diary.Flush(); }
                });
                SyncAutoStart();
                if (refresh.Enabled && Loaded) LoadEntries(); // "Açılışta başlayanlar" listesi de guncel kalsin
            };
        }

        void SyncAutoStart()
        {
            syncing = true;
            autoStart.Checked = AutoStart.Enabled(store);
            syncing = false;
        }

        /// Ilk gosterimde pencere yerine saatin yanindaki simgeyle baslar
        public void StartInTray() { hiddenStart = true; }

        protected override void SetVisibleCore(bool value)
        {
            if (value && hiddenStart)
            {
                hiddenStart = false;
                if (!IsHandleCreated) CreateHandle();
                told = true; // her acilista ayni bildirimi gosterme
                tray.Visible = true;
                quiet.Interval = 2 * 60 * 1000; // Windows acilirken yuk bindirme
                quiet.Start();
                base.SetVisibleCore(false);
                Shrink();
                return;
            }
            base.SetVisibleCore(value);
        }
    }
}
