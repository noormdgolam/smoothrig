using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SmoothRig
{
    class Target
    {
        public string Path, Pattern;
        public bool Recursive;
        public Target(string path, string pattern, bool recursive) { Path = path; Pattern = pattern; Recursive = recursive; }
    }

    class CleanStats
    {
        public long Bytes;          // -1 = not measurable (DNS cache, clipboard…)
        public int Files, Failed;
        public string Message;
        public void Add(CleanStats o) { if (o.Bytes > 0) Bytes += o.Bytes; Files += o.Files; Failed += o.Failed; }
    }

    class CleanItem
    {
        public string Group, Name, Note = "";
        public bool Default;
        public bool SkipInAuto;
        public int MinAgeHours;
        public List<Target> Targets = new List<Target>();
        public string[] Processes = new string[0];   // warn when running (files will be locked)
        public string[] Services = new string[0];    // stopped while cleaning, restarted afterwards
        public Func<CleanStats> CustomAnalyze, CustomClean;
        public string Key { get { return Group + "|" + Name; } }
        public bool Enabled
        {
            get { return Settings.GetBool("clean:" + Key, Default); }
            set { Settings.SetBool("clean:" + Key, value); }
        }
    }

    static class CleanEngine
    {
        static readonly string[] SkipDirs = { "Content.Outlook" };

        // Files under a target. Never follows junctions or symlinks out of the folder, and never lists a protected folder.
        public static IEnumerable<FileInfo> Files(Target t, int minAgeHours)
        {
            if (!SafePaths.IsSafeTarget(t.Path)) yield break;
            if (File.Exists(t.Path)) { yield return new FileInfo(t.Path); yield break; }
            if (!Directory.Exists(t.Path)) yield break;
            DateTime cutoff = DateTime.Now.AddHours(-minAgeHours);
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(t.Path));
            while (stack.Count > 0)
            {
                DirectoryInfo dir = stack.Pop();
                foreach (FileInfo f in SafeFiles(dir, t.Pattern))
                    if (minAgeHours <= 0 || IsOlder(f, cutoff)) yield return f;
                if (!t.Recursive) continue;
                foreach (DirectoryInfo sub in SafeDirs(dir))
                    if ((sub.Attributes & FileAttributes.ReparsePoint) == 0 && Array.IndexOf(SkipDirs, sub.Name) < 0) stack.Push(sub);
            }
        }

        // A file unpacked a minute ago keeps the old write time from its archive, so the creation time counts too.
        // Without it a running installer could lose the files it has just unpacked into the temp folder.
        static bool IsOlder(FileInfo f, DateTime cutoff) { return f.LastWriteTime < cutoff && f.CreationTime < cutoff; }

        static FileInfo[] SafeFiles(DirectoryInfo d, string pattern) { try { return d.GetFiles(pattern); } catch { return new FileInfo[0]; } }
        static DirectoryInfo[] SafeDirs(DirectoryInfo d) { try { return d.GetDirectories(); } catch { return new DirectoryInfo[0]; } }

        public static CleanStats Analyze(CleanItem item)
        {
            if (item.CustomAnalyze != null) return item.CustomAnalyze();
            var s = new CleanStats();
            foreach (Target t in item.Targets)
                foreach (FileInfo f in Files(t, item.MinAgeHours)) { s.Files++; s.Bytes += f.Length; }
            return s;
        }

        public static CleanStats Clean(CleanItem item)
        {
            string running = item.Processes.FirstOrDefault(Util.IsRunning);
            List<string> stopped = Util.StopServices(item.Services);
            var s = new CleanStats();
            try
            {
                if (item.CustomClean != null) s = item.CustomClean();
                foreach (Target t in item.Targets)
                {
                    if (!SafePaths.IsSafeTarget(t.Path)) { s.Message = "Skipped " + t.Path + " (a protected folder)"; continue; }
                    foreach (FileInfo f in Files(t, item.MinAgeHours).ToList())
                    {
                        try
                        {
                            long len = f.Length;
                            if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes = FileAttributes.Normal;
                            f.Delete();
                            s.Files++; s.Bytes += len;
                        }
                        catch { s.Failed++; }
                    }
                    if (t.Recursive && Directory.Exists(t.Path))
                        RemoveEmptyDirs(new DirectoryInfo(t.Path), item.MinAgeHours <= 0 ? DateTime.MaxValue : DateTime.Now.AddHours(-item.MinAgeHours));
                }
            }
            finally { Util.StartServices(stopped); }
            if (running != null && s.Failed > 0) s.Message = "Close " + item.Group + " for a full clean";
            return s;
        }

        static void RemoveEmptyDirs(DirectoryInfo root, DateTime cutoff)
        {
            if (!SafePaths.IsSafeTarget(root.FullName)) return;
            foreach (DirectoryInfo sub in SafeDirs(root))
            {
                if ((sub.Attributes & FileAttributes.ReparsePoint) != 0 || Array.IndexOf(SkipDirs, sub.Name) >= 0) continue;
                RemoveEmptyDirs(sub, cutoff);
                try { if (sub.CreationTime < cutoff && !sub.EnumerateFileSystemInfos().Any()) sub.Delete(); } catch { }
            }
        }

        public static string Describe(CleanStats s)
        {
            string text = s.Bytes < 0 && s.Files == 0 ? "done" : s.Files.ToString("N0") + " files, " + Util.Size(Math.Max(0, s.Bytes));
            if (s.Failed > 0) text += ", " + s.Failed.ToString("N0") + " in use (skipped)";
            if (s.Message != null) text += " — " + s.Message;
            return text;
        }
    }

    static class CleanCatalog
    {
        static string C(params string[] parts) { return Path.Combine(parts); }
        static Target T(string path) { return new Target(path, "*", true); }
        static Target T(string path, string pattern, bool recursive) { return new Target(path, pattern, recursive); }

        static DirectoryInfo[] Dirs(string path)
        {
            try { return Directory.Exists(path) ? new DirectoryInfo(path).GetDirectories() : new DirectoryInfo[0]; }
            catch { return new DirectoryInfo[0]; }
        }

        static CleanItem Files(string group, string name, bool def, string note, int minAge, params Target[] targets)
        {
            var it = new CleanItem { Group = group, Name = name, Default = def, Note = note, MinAgeHours = minAge };
            it.Targets.AddRange(targets);
            return it;
        }

        static CleanStats NotMeasured() { return new CleanStats { Bytes = -1 }; }

        public static List<CleanItem> Build()
        {
            string local = Util.Local, roaming = Util.Roaming, win = Util.WinDir, pd = Util.ProgramData;
            var L = new List<CleanItem>();

            const string W = "Windows";
            L.Add(Files(W, "Temporary files (your account)", true, "Files older than 24 hours", 24, T(Path.GetTempPath())));
            L.Add(Files(W, "Temporary files (Windows)", true, "Files older than 24 hours", 24, T(C(win, "Temp"))));
            L.Add(new CleanItem { Group = W, Name = "Recycle Bin", Default = true, SkipInAuto = true, Note = "Empties the Recycle Bin on all drives",
                CustomAnalyze = () => RecycleBin(false), CustomClean = () => RecycleBin(true) });
            L.Add(Files(W, "Internet cache (Windows)", true, "Temporary Internet Files used by Windows and apps", 0,
                T(C(local, @"Microsoft\Windows\INetCache"))));
            L.Add(Files(W, "Thumbnail cache", true, "Explorer rebuilds thumbnails when needed", 0,
                T(C(local, @"Microsoft\Windows\Explorer"), "thumbcache_*.db", false)));
            L.Add(Files(W, "Error reports", true, "Windows Error Reporting files", 0,
                T(C(pd, @"Microsoft\Windows\WER\ReportArchive")), T(C(pd, @"Microsoft\Windows\WER\ReportQueue")),
                T(C(pd, @"Microsoft\Windows\WER\Temp")), T(C(local, @"Microsoft\Windows\WER"))));
            L.Add(Files(W, "Memory dumps", true, "Crash dump files", 0,
                T(C(win, "MEMORY.DMP")), T(C(win, "Minidump")), T(C(win, "LiveKernelReports"), "*.dmp", true), T(C(local, "CrashDumps"))));
            L.Add(Files(W, "Windows log files", true, "Setup and servicing logs older than 24 hours", 24,
                T(C(win, "Logs"), "*.log", true), T(C(win, "Logs"), "*.etl", true), T(C(win, @"Logs\CBS"), "*.cab", false), T(C(win, "Debug"), "*.log", false)));
            var dosvc = Files(W, "Delivery Optimization files", true, "Update pieces cached for sharing with other PCs", 0,
                T(C(win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache")));
            dosvc.Services = new[] { "DoSvc" };
            L.Add(dosvc);
            L.Add(new CleanItem { Group = W, Name = "DNS cache", Default = true, Note = "Forgets cached website addresses",
                CustomAnalyze = NotMeasured, CustomClean = () => { Native.DnsFlushResolverCache(); return NotMeasured(); } });

            AddChromium(L, "Google Chrome", C(local, @"Google\Chrome\User Data"), "chrome", null);
            AddChromium(L, "Microsoft Edge", C(local, @"Microsoft\Edge\User Data"), "msedge", null);
            AddChromium(L, "Brave", C(local, @"BraveSoftware\Brave-Browser\User Data"), "brave", null);
            AddChromium(L, "Vivaldi", C(local, @"Vivaldi\User Data"), "vivaldi", null);
            AddChromium(L, "Opera", C(roaming, @"Opera Software\Opera Stable"), "opera", C(local, @"Opera Software\Opera Stable"));
            AddChromium(L, "Opera GX", C(roaming, @"Opera Software\Opera GX Stable"), "opera", C(local, @"Opera Software\Opera GX Stable"));
            AddFirefox(L, roaming, local);

            AddApp(L, "Discord cache", true, "Discord", C(roaming, "discord"), "Cache", "Code Cache", "GPUCache");
            AddApp(L, "Spotify cache", false, "Spotify", C(local, "Spotify"), "Data", "Storage");
            AddApp(L, "VS Code cache", false, "Code", C(roaming, "Code"), "Cache", "CachedData", "Code Cache", "GPUCache", "logs");
            AddApp(L, "npm cache", false, null, C(local, "npm-cache"), "_cacache");
            AddApp(L, "pip cache", false, null, C(local, "pip"), "Cache");
            AddApp(L, "DirectX shader cache", false, null, local, "D3DSCache", @"NVIDIA\DXCache", @"NVIDIA\GLCache", @"AMD\DxCache", @"AMD\DxcCache", @"AMD\GLCache");

            const string P = "Windows privacy";
            L.Add(Files(P, "Recent documents list", false, "Recent files shown in Explorer and Start", 0,
                T(C(roaming, @"Microsoft\Windows\Recent"), "*.lnk", false)));
            L.Add(Files(P, "Jump lists", false, "Taskbar jump lists, including items pinned in them", 0,
                T(C(roaming, @"Microsoft\Windows\Recent\AutomaticDestinations")), T(C(roaming, @"Microsoft\Windows\Recent\CustomDestinations"))));
            L.Add(new CleanItem { Group = P, Name = "Run box history", Default = false, Note = "Commands typed in Win+R",
                CustomAnalyze = () => RunHistory(false), CustomClean = () => RunHistory(true) });
            L.Add(new CleanItem { Group = P, Name = "Clipboard", Default = false, Note = "Whatever is currently copied",
                CustomAnalyze = NotMeasured, CustomClean = ClearClipboard });

            const string X = "Advanced";
            var wu = Files(X, "Windows Update downloads", false, "Installed update files; Windows downloads again if needed", 0,
                T(C(win, @"SoftwareDistribution\Download")));
            wu.Services = new[] { "wuauserv", "bits" };
            L.Add(wu);
            var fc = Files(X, "Font cache", false, "Rebuilt automatically", 0,
                T(C(win, @"ServiceProfiles\LocalService\AppData\Local\FontCache"), "*.dat", false));
            fc.Services = new[] { "FontCache" };
            L.Add(fc);
            L.Add(Files(X, "Old Prefetch data", false, "App launch data older than 30 days", 24 * 30, T(C(win, "Prefetch"), "*.pf", false)));
            L.Add(new CleanItem { Group = X, Name = "Windows event logs", Default = false, Note = "Clears every event log",
                CustomAnalyze = () => EventLogs(false), CustomClean = () => EventLogs(true) });
            L.Add(new CleanItem { Group = X, Name = "Component store cleanup (DISM)", Default = false, Note = "Removes superseded Windows components. Takes several minutes",
                CustomAnalyze = NotMeasured, CustomClean = Dism });
            return L;
        }

        static void AddChromium(List<CleanItem> L, string browser, string userData, string proc, string extraCache)
        {
            if (!Directory.Exists(userData)) return;
            var profiles = Dirs(userData).Where(d => d.Name == "Default" || d.Name.StartsWith("Profile ")).Select(d => d.FullName).ToList();
            if (profiles.Count == 0) profiles.Add(userData);   // Opera keeps its single profile in the root folder
            var procs = new[] { proc };
            var cache = new CleanItem { Group = browser, Name = "Internet cache", Default = true, Note = "Cached pages, images and scripts", Processes = procs };
            var cookies = new CleanItem { Group = browser, Name = "Cookies", Default = false, Note = "Signs you out of websites", Processes = procs };
            var history = new CleanItem { Group = browser, Name = "History", Default = false, Note = "Visited pages and download list", Processes = procs };
            var session = new CleanItem { Group = browser, Name = "Last session", Default = false, Note = "Tabs reopened at startup", Processes = procs };
            foreach (string p in profiles)
            {
                foreach (string s in new[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage", @"Service Worker\ScriptCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache" })
                    cache.Targets.Add(T(C(p, s)));
                foreach (string s in new[] { @"Network\Cookies", @"Network\Cookies-journal", "Cookies", "Cookies-journal" })
                    cookies.Targets.Add(T(C(p, s)));
                foreach (string s in new[] { "History", "History-journal", "Visited Links", "Top Sites", "Top Sites-journal", "Shortcuts", "Shortcuts-journal" })
                    history.Targets.Add(T(C(p, s)));
                foreach (string s in new[] { "Sessions", "Current Session", "Current Tabs", "Last Session", "Last Tabs" })
                    session.Targets.Add(T(C(p, s)));
            }
            foreach (string s in new[] { "ShaderCache", "GrShaderCache", "GraphiteDawnCache" }) cache.Targets.Add(T(C(userData, s)));
            if (extraCache != null) { cache.Targets.Add(T(C(extraCache, "Cache"))); cache.Targets.Add(T(C(extraCache, "System Cache"))); }
            L.Add(cache); L.Add(cookies); L.Add(history); L.Add(session);
        }

        static void AddFirefox(List<CleanItem> L, string roaming, string local)
        {
            string r = C(roaming, @"Mozilla\Firefox\Profiles"), l = C(local, @"Mozilla\Firefox\Profiles");
            if (!Directory.Exists(r) && !Directory.Exists(l)) return;
            const string B = "Mozilla Firefox";
            var procs = new[] { "firefox" };
            var cache = new CleanItem { Group = B, Name = "Internet cache", Default = true, Note = "Cached pages, images and scripts", Processes = procs };
            var cookies = new CleanItem { Group = B, Name = "Cookies", Default = false, Note = "Signs you out of websites", Processes = procs };
            var session = new CleanItem { Group = B, Name = "Last session", Default = false, Note = "Tabs reopened at startup", Processes = procs };
            foreach (DirectoryInfo d in Dirs(l))
                foreach (string s in new[] { "cache2", "startupCache", "thumbnails" }) cache.Targets.Add(T(C(d.FullName, s)));
            foreach (DirectoryInfo d in Dirs(r))
            {
                foreach (string s in new[] { "cookies.sqlite", "cookies.sqlite-wal", "cookies.sqlite-shm" }) cookies.Targets.Add(T(C(d.FullName, s)));
                session.Targets.Add(T(C(d.FullName, "sessionstore.jsonlz4")));
                session.Targets.Add(T(C(d.FullName, "sessionstore-backups")));
            }
            L.Add(cache); L.Add(cookies); L.Add(session);
        }

        static void AddApp(List<CleanItem> L, string name, bool def, string proc, string baseDir, params string[] subs)
        {
            var paths = subs.Select(s => C(baseDir, s)).Where(p => Directory.Exists(p) || File.Exists(p)).ToList();
            if (paths.Count == 0) return;
            var it = Files("Applications", name, def, "Rebuilt automatically", 0);
            it.Processes = proc == null ? new string[0] : new[] { proc };
            foreach (string p in paths) it.Targets.Add(T(p));
            L.Add(it);
        }

        static CleanStats RecycleBin(bool empty)
        {
            var info = new Native.SHQUERYRBINFO();
            info.cbSize = Marshal.SizeOf(typeof(Native.SHQUERYRBINFO));
            Native.SHQueryRecycleBin(null, ref info);
            var s = new CleanStats { Bytes = info.i64Size, Files = (int)info.i64NumItems };
            if (empty && s.Files > 0) Native.SHEmptyRecycleBin(IntPtr.Zero, null, 7);   // no confirmation, no progress, no sound
            return s;
        }

        const string RunMru = @"Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU";

        static CleanStats RunHistory(bool clear)
        {
            var s = new CleanStats { Bytes = -1 };
            using (RegistryKey k = Util.Key(RegistryHive.CurrentUser, RunMru, false))
            {
                if (k == null) return s;
                s.Files = k.GetValueNames().Length;
            }
            if (clear && s.Files > 0)
                using (RegistryKey k = Util.Key(RegistryHive.CurrentUser, RunMru, true))
                    foreach (string v in k.GetValueNames()) k.DeleteValue(v, false);
            return s;
        }

        static CleanStats ClearClipboard()
        {
            var t = new Thread(() => { try { Clipboard.Clear(); } catch { } });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            return NotMeasured();
        }

        static CleanStats EventLogs(bool clear)
        {
            var s = new CleanStats();
            using (var session = new EventLogSession())
            {
                foreach (string name in session.GetLogNames())
                {
                    try
                    {
                        EventLogInformation info = session.GetLogInformation(name, PathType.LogName);
                        if (!(info.RecordCount > 0)) continue;
                        s.Files++;
                        s.Bytes += info.FileSize ?? 0;
                        if (clear) session.ClearLog(name);
                    }
                    catch { if (clear) s.Failed++; }
                }
            }
            return s;
        }

        static CleanStats Dism()
        {
            long before = Util.FreeSpace();
            Util.Run("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup", null);
            return new CleanStats { Bytes = Math.Max(0, Util.FreeSpace() - before) };
        }
    }

    class OneClickResult
    {
        public long Bytes, DiskFreed, RamFreed;
        public int Files, Failed, Tweaks;
    }

    // The Health Check "one click": clean the ticked items, then apply the ticked optimizations.
    static class OneClick
    {
        public static OneClickResult Run(List<CleanItem> items, List<Tweak> tweaks, bool restorePoint, Action<string> log, Action<int> percent)
        {
            var r = new OneClickResult();
            long disk0 = Util.FreeSpace(), ram0 = Util.AvailableRam();
            int total = Math.Max(1, items.Count + tweaks.Count + (restorePoint ? 1 : 0)), done = 0;
            Action step = () => { done++; if (percent != null) percent(done * 100 / total); };

            if (restorePoint)
            {
                log("Creating a restore point…");
                log("  " + Util.CreateRestorePoint());
                step();
            }

            if (items.Count > 0) log("Cleaning " + items.Count + " items…");
            foreach (CleanItem it in items)
            {
                try
                {
                    CleanStats s = CleanEngine.Clean(it);
                    if (s.Bytes > 0) r.Bytes += s.Bytes;
                    r.Files += s.Files;
                    r.Failed += s.Failed;
                    log("  ✓ " + it.Group + " › " + it.Name + ": " + CleanEngine.Describe(s));
                }
                catch (Exception ex) { log("  ✗ " + it.Group + " › " + it.Name + ": " + ex.Message); }
                step();
            }

            if (tweaks.Count > 0) log("Optimizing…");
            foreach (Tweak t in tweaks.OrderBy(x => x.IsAction))
            {
                try
                {
                    if (!t.IsAction && t.IsApplied()) log("  ✓ " + t.Name + ": already on");
                    else { log("  ✓ " + t.Apply()); r.Tweaks++; }
                }
                catch (Exception ex) { log("  ✗ " + t.Name + ": " + ex.Message); }
                step();
            }

            r.DiskFreed = Util.FreeSpace() - disk0;
            r.RamFreed = Math.Max(0, Util.AvailableRam() - ram0);
            log("");
            log("Finished. Freed " + Util.Size(Math.Max(r.Bytes, r.DiskFreed)) + " of disk space" +
                (r.RamFreed > 0 ? " and " + Util.Size(r.RamFreed) + " of RAM" : "") + ".");
            if (r.Failed > 0) log(r.Failed.ToString("N0") + " files were in use and were skipped. Close open programs and run again to remove them.");
            return r;
        }
    }
}
