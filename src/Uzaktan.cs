// Bilgisayara uzaktan baglanma yollari: Windows'un kendi ozellikleri ve bilinen programlar
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ArkaPlanBekcisi
{
    public class RemoteWay
    {
        public string Key, Name, Text, Status, Type;
        public bool Open, Off;
        public Tweak Tweak;         // Windows ozelligi
        public Entry Entry;         // programin servisi, gorevi ya da acilis kaydi
        public ProgramRow Program;  // yalnizca su an calisan program
    }

    public static class Remote
    {
        // Program tanitmak icin satir ekleyin: ad, dosya ya da servis adinda aranan
        static readonly string[][] Known =
        {
            new[] { "Chrome Uzaktan Masaüstü", @"chromoting|\\remoting_|chrome remote desktop" }, new[] { "AnyDesk", "anydesk" }, new[] { "TeamViewer", "teamviewer" }, new[] { "RustDesk", "rustdesk" },
            new[] { "VNC", @"tvnserver|tightvnc|winvnc|uvnc|vncserver|realvnc" }, new[] { "Parsec", @"\bparsec" }, new[] { "Splashtop", @"splashtop|\\srserver" }, new[] { "ScreenConnect", "screenconnect|connectwisecontrol" },
            new[] { "Radmin", @"rserver3|radmin" }, new[] { "Supremo", "supremo" }, new[] { "UltraViewer", "ultraviewer" }, new[] { "LogMeIn", @"logmein|lmiguardian" }, new[] { "Ammyy Admin", "ammyy" }, new[] { "NetSupport", "client32\\.exe|netsupport" },
            new[] { "Remote Utilities", @"\\rutserv|remote utilities" }, new[] { "DWService", "dwagent|dwservice" }, new[] { "HopToDesk", "hoptodesk" }, new[] { "Atera", "ateraagent" }
        };

        public static string NameOf(string text)
        {
            foreach (string[] k in Known) if (Regex.IsMatch(text, k[1], RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return k[0];
            return null;
        }

        public static List<RemoteWay> List(List<Entry> entries, List<ProgramRow> running, WindowsStore store)
        {
            List<RemoteWay> all = new List<RemoteWay>();
            foreach (Tweak t in Tweaks.All)
            {
                if (!t.Remote) continue;
                string s = store.Read(Kind.Ayar, t.Id);
                if (s == States.Yok) continue;
                RemoteWay w = new RemoteWay { Key = t.Id, Tweak = t, Name = t.Name, Text = t.Text, Type = "Windows özelliği", Off = s == States.Kapali, Open = s != States.Kapali };
                if (t.Services != null)
                {
                    // "Elle" ve duruyor: kimse baglanamaz, gosterme
                    if (w.Open) w.Open = Tweaks.Services.Running(t.Services[0]) || Tweaks.Services.Read(t.Services[0]) != States.Elle;
                    if (!w.Open && !Tweaks.Ours(t)) continue;
                }
                else if (t.Id == "uzak-masaustu")
                {
                    w.Open = Hidden.RemoteDesktop() != null; // ilke varsa ayardan once gelir
                    if (w.Open && w.Off) w.Text = "Bu özellik bir ilkeyle açılmış; buradan kapatılamaz. Sen yapmadıysan güvendiğin birinden yardım al.";
                }
                w.Status = w.Open ? "Açık" : "Kapalı";
                all.Add(w);
            }
            HashSet<string> named = new HashSet<string>();
            foreach (Entry e in entries)
            {
                if (e.Kind == Kind.Eklenti || e.Kind == Kind.Gizli || e.Missing) continue;
                string name = NameOf(e.Id + " " + e.Name + " " + e.File);
                if (name == null) continue;
                bool off = e.State == States.Kapali, open = e.Running || !off && e.State != States.Elle;
                all.Add(new RemoteWay { Key = e.Kind + "|" + e.Id, Entry = e, Name = name, Type = MainForm.KindText(e), Text = e.Info.Text + "\n" + e.Command, Off = off, Open = open, Status = e.Running ? "Açık (çalışıyor)" : off ? "Kapalı" : open ? "Açık" : "Gerektiğinde çalışır" });
                named.Add(name);
            }
            foreach (ProgramRow r in running)
            {
                string name = r.Path == null ? null : NameOf(r.Path);
                if (name == null || all.Exists(w => w.Entry != null && w.Entry.Running && w.Name == name)) continue;
                all.Add(new RemoteWay { Key = "program|" + r.Key, Program = r, Name = name, Type = "Çalışan program", Text = "Şu an çalışıyor. Sen açmadıysan kapat ve kaldır.\n" + r.Path, Open = true, Status = "Açık (çalışıyor)" });
            }
            return all;
        }
    }
}
