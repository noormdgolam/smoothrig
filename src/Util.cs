using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace SmoothRig
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint flags);

        [DllImport("dnsapi.dll")]
        public static extern bool DnsFlushResolverCache();

        [DllImport("psapi.dll")]
        public static extern bool EmptyWorkingSet(IntPtr hProcess);

        [StructLayout(LayoutKind.Sequential)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength = 64;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX m);

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    }

    static class Util
    {
        public const string TaskName = App.Id + " Weekly";

        public static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public static string Roaming { get { return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } }
        public static string WinDir { get { return Environment.GetFolderPath(Environment.SpecialFolder.Windows); } }
        public static string ProgramData { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); } }
        public static string SystemDrive { get { return Path.GetPathRoot(WinDir); } }

        public static string Size(long bytes)
        {
            if (bytes < 0) return "—";
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double v = bytes; int i = 0;
            while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
            return i == 0 ? bytes + " B" : v.ToString(v >= 100 ? "0" : "0.0") + " " + units[i];
        }

        public static long FreeSpace()
        {
            try { return new DriveInfo(SystemDrive).AvailableFreeSpace; } catch { return 0; }
        }

        public static Native.MEMORYSTATUSEX Memory()
        {
            var m = new Native.MEMORYSTATUSEX();
            Native.GlobalMemoryStatusEx(m);
            return m;
        }

        public static long AvailableRam() { return (long)Memory().ullAvailPhys; }

        // Runs a console program hidden and streams each output line to onLine. Returns the exit code (-1 if it could not start).
        public static int Run(string exe, string args, Action<string> onLine, Encoding enc = null)
        {
            var psi = new ProcessStartInfo(exe, args ?? "")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            if (enc != null) { psi.StandardOutputEncoding = enc; psi.StandardErrorEncoding = enc; }
            try
            {
                using (var p = new Process { StartInfo = psi })
                {
                    object gate = new object();
                    DataReceivedEventHandler h = (s, e) => { if (e.Data != null && onLine != null) lock (gate) onLine(e.Data); };
                    p.OutputDataReceived += h;
                    p.ErrorDataReceived += h;
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                if (onLine != null) onLine(ex.Message);
                return -1;
            }
        }

        public static string Capture(string exe, string args)
        {
            var sb = new StringBuilder();
            Run(exe, args, l => sb.AppendLine(l));
            return sb.ToString();
        }

        // ---- registry ----
        public static RegistryKey Key(RegistryHive hive, string path, bool write)
        {
            RegistryKey root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            return write ? root.CreateSubKey(path) : root.OpenSubKey(path);
        }

        public static object Get(RegistryHive hive, string path, string name)
        {
            using (RegistryKey k = Key(hive, path, false)) return k == null ? null : k.GetValue(name);
        }

        public static int GetInt(RegistryHive hive, string path, string name, int def)
        {
            object o = Get(hive, path, name);
            if (o is int) return (int)o;
            int r;
            return o != null && int.TryParse(o.ToString(), out r) ? r : def;
        }

        public static void SetInt(RegistryHive hive, string path, string name, int value)
        {
            using (RegistryKey k = Key(hive, path, true)) k.SetValue(name, value, RegistryValueKind.DWord);
        }

        public static void SetStr(RegistryHive hive, string path, string name, string value)
        {
            using (RegistryKey k = Key(hive, path, true)) k.SetValue(name, value, RegistryValueKind.String);
        }

        public static void DeleteValue(RegistryHive hive, string path, string name)
        {
            using (RegistryKey k = Key(hive, path, true)) k.DeleteValue(name, false);
        }

        // ---- services ----
        public static bool ServiceExists(string name)
        {
            using (RegistryKey k = Key(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\" + name, false)) return k != null;
        }

        // 2 = automatic, 3 = manual, 4 = disabled, -1 = missing
        public static int ServiceStartType(string name)
        {
            return GetInt(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\" + name, "Start", -1);
        }

        public static void ConfigureService(string name, string startType, bool running)
        {
            Run("sc.exe", "config " + name + " start= " + startType, null);
            Run("sc.exe", (running ? "start " : "stop ") + name, null);
        }

        public static List<string> StopServices(string[] names)
        {
            var stopped = new List<string>();
            foreach (string n in names)
            {
                try
                {
                    using (var sc = new ServiceController(n))
                    {
                        if (sc.Status != ServiceControllerStatus.Running) continue;
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                        stopped.Add(n);
                    }
                }
                catch { }
            }
            return stopped;
        }

        public static void StartServices(IEnumerable<string> names)
        {
            foreach (string n in names)
            {
                try { using (var sc = new ServiceController(n)) sc.Start(); } catch { }
            }
        }

        // ---- commands and files ----
        public static void SplitCommand(string cmd, out string exe, out string args)
        {
            cmd = Environment.ExpandEnvironmentVariables((cmd ?? "").Trim());
            if (cmd.StartsWith("\""))
            {
                int end = cmd.IndexOf('"', 1);
                if (end > 0) { exe = cmd.Substring(1, end - 1); args = cmd.Substring(end + 1).Trim(); return; }
            }
            int i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (i > 0) { exe = cmd.Substring(0, i + 4); args = cmd.Substring(i + 4).Trim(); return; }
            if (File.Exists(cmd)) { exe = cmd; args = ""; return; }
            int sp = cmd.IndexOf(' ');
            if (sp > 0) { exe = cmd.Substring(0, sp); args = cmd.Substring(sp + 1).Trim(); }
            else { exe = cmd; args = ""; }
        }

        public static string ExePath(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            string exe, args;
            SplitCommand(cmd, out exe, out args);
            return exe;
        }

        public static void OpenLocation(string path)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) { Process.Start("explorer.exe", "/select,\"" + path + "\""); return; }
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) { Process.Start("explorer.exe", "\"" + path + "\""); return; }
            string dir = string.IsNullOrEmpty(path) ? null : Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) { Process.Start("explorer.exe", "\"" + dir + "\""); return; }
            throw new FileNotFoundException("The file no longer exists.");
        }

        public static bool IsRunning(string processName)
        {
            Process[] ps = Process.GetProcessesByName(processName);
            foreach (Process p in ps) p.Dispose();
            return ps.Length > 0;
        }

        // ---- restore point and schedule ----
        public static string CreateRestorePoint()
        {
            var sb = new StringBuilder();
            int code = Run("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"Checkpoint-Computer -Description '" + App.Name.Replace("'", "''") + "' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop\"",
                l => sb.AppendLine(l));
            if (code == 0) return "Restore point created (Windows skips this if one was made in the last 24 hours)";
            string first = sb.ToString().Trim().Split('\n').FirstOrDefault() ?? "";
            return "Could not create a restore point (is System Restore turned on?) " + first.Trim();
        }

        public static bool TaskExists()
        {
            return Run("schtasks.exe", "/Query /TN \"" + TaskName + "\"", null) == 0;
        }

        // Returns null on success, otherwise the error text.
        public static string SetWeeklyTask(bool on)
        {
            string running = Path.GetFullPath(System.Reflection.Assembly.GetExecutingAssembly().Location);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (string.IsNullOrEmpty(pf)) return "Could not locate the Program Files folder.";
            string installDir = Path.Combine(pf, App.Id);
            string targetExe = Path.GetFullPath(Path.Combine(installDir, App.Id + ".exe"));
            bool sameLocation = string.Equals(running, targetExe, StringComparison.OrdinalIgnoreCase);

            if (on)
            {
                if (!sameLocation)
                {
                    try
                    {
                        Directory.CreateDirectory(installDir);
                        File.Copy(running, targetExe, true);
                    }
                    catch (Exception ex)
                    {
                        return "Could not copy " + App.Id + ".exe to " + targetExe + ": " + ex.Message;
                    }
                }
                string createArgs = "/Create /F /TN \"" + TaskName + "\" /SC WEEKLY /D SUN /ST 12:00 /RL HIGHEST /TR \"\\\"" + targetExe + "\\\" /auto\"";
                var sb = new StringBuilder();
                int code = Run("schtasks.exe", createArgs, l => sb.AppendLine(l));
                if (code == 0) return null;
                string err = sb.ToString().Trim();
                return err.Length > 0 ? err : "schtasks.exe failed with exit code " + code + ".";
            }
            else
            {
                var sb = new StringBuilder();
                int code = Run("schtasks.exe", "/Delete /F /TN \"" + TaskName + "\"", l => sb.AppendLine(l));
                if (code != 0)
                {
                    string err = sb.ToString().Trim();
                    return err.Length > 0 ? err : "schtasks.exe failed with exit code " + code + ".";
                }
                try
                {
                    if (!sameLocation && File.Exists(targetExe)) File.Delete(targetExe);
                    if (Directory.Exists(installDir) && !Directory.EnumerateFileSystemEntries(installDir).Any())
                        Directory.Delete(installDir);
                }
                catch { }
                return null;
            }
        }
    }

    // Remembers which items are ticked, in %APPDATA%\<App.Id>\settings.ini
    static class Settings
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), App.Id);
        static readonly string FilePath = Path.Combine(Dir, "settings.ini");
        static Dictionary<string, string> values;

        static void Load()
        {
            if (values != null) return;
            values = new Dictionary<string, string>();
            try
            {
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) values[line.Substring(0, i)] = line.Substring(i + 1);
                }
            }
            catch { }
        }

        public static bool GetBool(string key, bool def)
        {
            string v = GetString(key, null);
            return v != null ? v == "1" : def;
        }

        public static void SetBool(string key, bool value) { SetString(key, value ? "1" : "0"); }

        public static string GetString(string key, string def)
        {
            Load();
            string v;
            return values.TryGetValue(key, out v) ? v : def;
        }

        public static void SetString(string key, string v)
        {
            Load();
            string old;
            if (values.TryGetValue(key, out old) && old == v) return;
            values[key] = v;
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, values.Select(kv => kv.Key + "=" + kv.Value).ToArray());
            }
            catch { }
        }
    }
}
