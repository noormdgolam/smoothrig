using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace SmoothRig
{
    // ───────── Startup Manager ─────────
    class StartupEntry
    {
        public string Name, Command, Location, Publisher, FilePath;
        public bool Enabled;
        public RegistryHive Hive;
        public string RunKey;        // null for startup-folder items
        public string ApprovedKey;   // where Windows (and Task Manager) stores enabled/disabled
        public string ApprovedName { get { return FilePath != null ? Path.GetFileName(FilePath) : Name; } }
    }

    static class StartupManager
    {
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        public static List<StartupEntry> Load()
        {
            var list = new List<StartupEntry>();
            AddRun(list, RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "Run", "Registry (this user)");
            AddRun(list, RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run", "Registry (all users)");
            AddRun(list, RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32", "Registry (all users, 32-bit)");
            AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), RegistryHive.CurrentUser, "Startup folder (this user)");
            AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), RegistryHive.LocalMachine, "Startup folder (all users)");
            return list;
        }

        static void AddRun(List<StartupEntry> list, RegistryHive hive, string key, string approved, string location)
        {
            using (RegistryKey k = Util.Key(hive, key, false))
            {
                if (k == null) return;
                foreach (string name in k.GetValueNames())
                {
                    if (name.Length == 0) continue;
                    var e = new StartupEntry { Name = name, Command = Convert.ToString(k.GetValue(name)), Location = location, Hive = hive, RunKey = key, ApprovedKey = Approved + approved };
                    Finish(e);
                    list.Add(e);
                }
            }
        }

        static void AddFolder(List<StartupEntry> list, string dir, RegistryHive hive, string location)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir))
            {
                if (Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                var e = new StartupEntry { Name = Path.GetFileNameWithoutExtension(f), Command = f, FilePath = f, Location = location, Hive = hive, ApprovedKey = Approved + "StartupFolder" };
                Finish(e);
                list.Add(e);
            }
        }

        static void Finish(StartupEntry e)
        {
            byte[] b = Util.Get(e.Hive, e.ApprovedKey, e.ApprovedName) as byte[];
            e.Enabled = b == null || b.Length == 0 || (b[0] & 1) == 0;
            e.Publisher = "";
            try
            {
                string exe = Util.ExePath(e.Command);
                if (exe != null && File.Exists(exe)) e.Publisher = FileVersionInfo.GetVersionInfo(exe).CompanyName ?? "";
            }
            catch { }
        }

        public static void SetEnabled(StartupEntry e, bool on)
        {
            var data = new byte[12];
            data[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(data, 4);
            using (RegistryKey k = Util.Key(e.Hive, e.ApprovedKey, true)) k.SetValue(e.ApprovedName, data, RegistryValueKind.Binary);
            e.Enabled = on;
        }

        public static void Delete(StartupEntry e)
        {
            if (e.RunKey != null)
            {
                using (RegistryKey k = Util.Key(e.Hive, e.RunKey, true)) k.DeleteValue(e.Name, false);
            }
            else
            {
                FileSystem.DeleteFile(e.FilePath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
            using (RegistryKey k = Util.Key(e.Hive, e.ApprovedKey, true)) k.DeleteValue(e.ApprovedName, false);
        }
    }

    // ───────── Uninstaller ─────────
    class InstalledProgram
    {
        public string Name, Publisher, Version, InstallDate, UninstallString;
        public long SizeBytes;
    }

    static class ProgramList
    {
        const string Uninst = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        public static List<InstalledProgram> Load()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<InstalledProgram>();
            Read(list, seen, RegistryHive.LocalMachine, RegistryView.Registry64);
            Read(list, seen, RegistryHive.LocalMachine, RegistryView.Registry32);
            Read(list, seen, RegistryHive.CurrentUser, RegistryView.Registry64);
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        static void Read(List<InstalledProgram> list, HashSet<string> seen, RegistryHive hive, RegistryView view)
        {
            using (RegistryKey root = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey k = root.OpenSubKey(Uninst))
            {
                if (k == null) return;
                foreach (string sub in k.GetSubKeyNames())
                {
                    try
                    {
                        using (RegistryKey s = k.OpenSubKey(sub))
                        {
                            if (s == null) continue;
                            string name = s.GetValue("DisplayName") as string, un = s.GetValue("UninstallString") as string;
                            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(un)) continue;
                            if (Convert.ToInt32(s.GetValue("SystemComponent", 0)) == 1 || s.GetValue("ParentKeyName") != null) continue;
                            string rel = s.GetValue("ReleaseType") as string;
                            if (rel != null && (rel.Contains("Update") || rel == "Hotfix")) continue;
                            string ver = Convert.ToString(s.GetValue("DisplayVersion") ?? "");
                            if (!seen.Add(name + "|" + ver)) continue;
                            object size = s.GetValue("EstimatedSize");
                            string date = s.GetValue("InstallDate") as string ?? "";
                            if (date.Length == 8) date = date.Substring(0, 4) + "-" + date.Substring(4, 2) + "-" + date.Substring(6, 2);
                            list.Add(new InstalledProgram
                            {
                                Name = name.Trim(), Publisher = Convert.ToString(s.GetValue("Publisher") ?? ""), Version = ver,
                                InstallDate = date, UninstallString = un, SizeBytes = size is int ? (int)size * 1024L : 0
                            });
                        }
                    }
                    catch { }
                }
            }
        }

        public static void Uninstall(InstalledProgram p)
        {
            string exe, args;
            Util.SplitCommand(p.UninstallString, out exe, out args);
            string file = Path.GetFileName(exe);
            if (file.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || file.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
                args = Regex.Replace(args, @"/I(\s*\{)", "/X$1", RegexOptions.IgnoreCase);   // some entries say "install" but mean "remove"
            using (Process proc = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true }))
                if (proc != null) proc.WaitForExit();
        }
    }

    // ───────── Software Updater (winget) ─────────
    class WingetPackage { public string Name, Id, Version, Available, Source; }

    static class Winget
    {
        public static string Exe
        {
            get
            {
                string p = Path.Combine(Util.Local, @"Microsoft\WindowsApps\winget.exe");
                return File.Exists(p) ? p : "winget.exe";
            }
        }

        // Progress bars and spinners come through as short or block-character lines.
        public static bool Noise(string l)
        {
            string t = l.Trim();
            return t.Length < 3 || t.IndexOf('█') >= 0 || t.IndexOf('▒') >= 0;
        }

        public static List<WingetPackage> ListUpgrades(Action<string> log)
        {
            var lines = new List<string>();
            int code = Util.Run(Exe, "upgrade --accept-source-agreements", l => lines.Add(l), Encoding.UTF8);
            var list = new List<WingetPackage>();
            int id = -1, ver = -1, avail = -1, src = -1;
            bool inTable = false;
            foreach (string raw in lines)
            {
                string l = raw.TrimEnd();
                if (l.Contains(" Id ") && l.Contains("Version") && l.Contains("Available"))
                {
                    id = l.IndexOf(" Id ") + 1; ver = l.IndexOf("Version"); avail = l.IndexOf("Available"); src = l.IndexOf("Source");
                    inTable = false;
                    continue;
                }
                if (id > 0 && !inTable && l.StartsWith("---")) { inTable = true; continue; }
                if (!inTable) continue;
                if (l.Length <= avail || Regex.IsMatch(l, @"^\d+ (upgrade|package)")) { inTable = false; continue; }
                var p = new WingetPackage
                {
                    Name = l.Substring(0, id).Trim(),
                    Id = Cut(l, id, ver),
                    Version = Cut(l, ver, avail),
                    Available = Cut(l, avail, src > avail ? src : l.Length),
                    Source = src > avail && l.Length > src ? l.Substring(src).Trim() : ""
                };
                if (p.Id.Length > 0) list.Add(p);
            }
            if (list.Count == 0)
                foreach (string l in lines) if (!Noise(l)) log(l.Trim());
            if (code == -1) throw new Exception("winget is not installed. Install \"App Installer\" from the Microsoft Store.");
            return list;
        }

        static string Cut(string s, int from, int to)
        {
            if (from >= s.Length) return "";
            return s.Substring(from, Math.Min(to, s.Length) - from).Trim();
        }

        public static int Upgrade(string id, Action<string> log)
        {
            return Util.Run(Exe, "upgrade --id \"" + id + "\" --exact --silent --accept-package-agreements --accept-source-agreements",
                l => { if (!Noise(l)) log("  " + l.Trim()); }, Encoding.UTF8);
        }

        public static int UpgradeAll(Action<string> log)
        {
            return Util.Run(Exe, "upgrade --all --silent --accept-package-agreements --accept-source-agreements",
                l => { if (!Noise(l)) log("  " + l.Trim()); }, Encoding.UTF8);
        }
    }

    // ───────── Driver Updater (Windows Update) ─────────
    class DriverUpdate { public string Title, Class, Provider, Date; public object Update; }

    static class DriverUpdater
    {
        static dynamic NewSession()
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
            s.ClientApplicationID = App.Name;
            return s;
        }

        public static List<DriverUpdate> Search()
        {
            var list = new List<DriverUpdate>();
            dynamic result = NewSession().CreateUpdateSearcher().Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
            dynamic updates = result.Updates;
            int n = updates.Count;
            for (int i = 0; i < n; i++)
            {
                dynamic u = updates.Item(i);
                var d = new DriverUpdate { Update = u, Title = Convert.ToString(u.Title), Class = Convert.ToString(u.DriverClass), Provider = Convert.ToString(u.DriverProvider), Date = "" };
                try { d.Date = ((DateTime)u.DriverVerDate).ToString("yyyy-MM-dd"); } catch { }
                list.Add(d);
            }
            return list;
        }

        public static void Install(List<DriverUpdate> items, Action<string> log)
        {
            dynamic session = NewSession();
            dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl"));
            foreach (DriverUpdate d in items)
            {
                dynamic u = d.Update;
                if (!(bool)u.EulaAccepted) u.AcceptEula();
                coll.Add(u);
            }
            log("Downloading " + items.Count + " driver(s)…");
            dynamic dl = session.CreateUpdateDownloader();
            dl.Updates = coll;
            dl.Download();
            log("Installing…");
            dynamic inst = session.CreateUpdateInstaller();
            inst.Updates = coll;
            dynamic res = inst.Install();
            for (int i = 0; i < items.Count; i++)
            {
                int rc = res.GetUpdateResult(i).ResultCode;
                log((rc == 2 ? "  ✓ " : rc == 3 ? "  ✓ (with warnings) " : "  ✗ ") + items[i].Title);
            }
            if ((bool)res.RebootRequired) log("Restart Windows to finish installing.");
        }
    }

    // ───────── Duplicate Finder ─────────
    class DupGroup { public long Size; public List<FileInfo> Files; }

    static class DuplicateFinder
    {
        const int QuickBytes = 64 * 1024;

        public static List<DupGroup> Find(string root, long minSize, Action<string> status, CancellationToken ct)
        {
            var bySize = new Dictionary<long, List<FileInfo>>();
            int count = 0;
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(root));
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                DirectoryInfo d = stack.Pop();
                FileInfo[] files; DirectoryInfo[] dirs;
                try { files = d.GetFiles(); } catch { files = new FileInfo[0]; }
                try { dirs = d.GetDirectories(); } catch { dirs = new DirectoryInfo[0]; }
                foreach (FileInfo f in files)
                {
                    if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || f.Length < Math.Max(1, minSize)) continue;
                    List<FileInfo> l;
                    if (!bySize.TryGetValue(f.Length, out l)) bySize[f.Length] = l = new List<FileInfo>();
                    l.Add(f);
                    if (++count % 2000 == 0) status("Scanning… " + count.ToString("N0") + " files");
                }
                foreach (DirectoryInfo s in dirs)
                    if ((s.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System)) == 0) stack.Push(s);
            }

            var candidates = bySize.Where(kv => kv.Value.Count > 1).ToList();
            var groups = new List<DupGroup>();
            int done = 0;
            foreach (var kv in candidates)
            {
                ct.ThrowIfCancellationRequested();
                if (++done % 25 == 0) status("Comparing contents… " + done.ToString("N0") + " / " + candidates.Count.ToString("N0"));
                foreach (var quick in kv.Value.GroupBy(f => Hash(f, QuickBytes)).Where(g => g.Key != null && g.Count() > 1))
                {
                    if (kv.Key <= QuickBytes)
                        groups.Add(new DupGroup { Size = kv.Key, Files = quick.OrderBy(f => f.FullName).ToList() });
                    else
                        foreach (var full in quick.GroupBy(f => Hash(f, long.MaxValue)).Where(g => g.Key != null && g.Count() > 1))
                            groups.Add(new DupGroup { Size = kv.Key, Files = full.OrderBy(f => f.FullName).ToList() });
                }
            }
            return groups.OrderByDescending(g => g.Size * (g.Files.Count - 1)).ToList();
        }

        static string Hash(FileInfo f, long limit)
        {
            try
            {
                using (MD5 md5 = MD5.Create())
                using (FileStream s = f.OpenRead())
                {
                    if (limit >= f.Length) return Convert.ToBase64String(md5.ComputeHash(s));
                    var buf = new byte[limit];
                    int n = 0, r;
                    while (n < buf.Length && (r = s.Read(buf, n, buf.Length - n)) > 0) n += r;
                    return Convert.ToBase64String(md5.ComputeHash(buf, 0, n));
                }
            }
            catch { return null; }
        }
    }
}
