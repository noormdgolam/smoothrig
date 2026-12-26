using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SmoothRig
{
    class PhoneResult
    {
        public string Device;
        public long CacheFreed, RamFreed, StorageFree;
    }

    // Cleans an Android phone over ADB (USB debugging on). Nothing is uninstalled, so it is safe to run often.
    static class PhoneCleaner
    {
        public const string MissingAdbMessage = "Android platform-tools is needed to clean a phone, available from https://developer.android.com/tools/releases/platform-tools";

        public static string Adb
        {
            get
            {
                string custom = Settings.GetString("adbPath", null);
                if (!string.IsNullOrWhiteSpace(custom))
                {
                    string trimmed = custom.Trim().Trim('"');
                    if (File.Exists(trimmed)) return trimmed;
                }
                string dir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                if (!string.IsNullOrEmpty(dir))
                {
                    string beside = Path.Combine(dir, @"platform-tools\adb.exe");
                    if (File.Exists(beside)) return beside;
                    string parent = Path.GetFullPath(Path.Combine(dir, @"..\platform-tools\adb.exe"));
                    if (File.Exists(parent)) return parent;
                }
                string sdk = Path.Combine(Util.Local, @"Android\Sdk\platform-tools\adb.exe");
                if (File.Exists(sdk)) return sdk;
                string pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrEmpty(pathEnv))
                {
                    foreach (string entry in pathEnv.Split(';'))
                    {
                        string folder = entry.Trim().Trim('"');
                        if (folder.Length == 0) continue;
                        try
                        {
                            string candidate = Path.Combine(folder, "adb.exe");
                            if (File.Exists(candidate)) return candidate;
                        }
                        catch { }
                    }
                }
                return null;
            }
        }

        static string Run(string args)
        {
            string adb = Adb;
            if (adb == null) return "";
            var sb = new StringBuilder();
            Util.Run(adb, args, l => sb.AppendLine(l));
            return sb.ToString();
        }

        static string Shell(string serial, string cmd) { return Run("-s " + serial + " shell " + cmd).Trim(); }

        // Each entry is { serial, state } where state is "device", "unauthorized" or "offline".
        static List<string[]> Devices()
        {
            return Run("devices").Split('\n').Select(l => l.Trim().Split('\t')).Where(p => p.Length == 2).ToList();
        }

        // A ready phone: USB first, then the Wi-Fi address remembered from the last clean. Null if none.
        static string FindDevice(Action<string> log)
        {
            List<string[]> devices = Devices();
            string[] ready = devices.FirstOrDefault(d => d[1] == "device" && !d[0].Contains(":")) ?? devices.FirstOrDefault(d => d[1] == "device");
            if (ready != null) return ready[0];
            if (devices.Any(d => d[1] == "unauthorized"))
            {
                log("The phone is asking for permission. Tap \"Always allow from this computer\" and OK on the phone, then press Clean Phone again.");
                return null;
            }
            string ip = Settings.GetString("phoneIp", null);
            if (ip != null)
            {
                log("No phone on USB. Trying Wi-Fi at " + ip + "…");
                Run("connect " + ip + ":5555");
                ready = Devices().FirstOrDefault(d => d[1] == "device");
                if (ready != null) return ready[0];
                log("Could not reach the phone over Wi-Fi (it resets after a restart).");
            }
            log("No phone found. Connect it with a USB cable and turn on USB debugging:");
            log("  Settings > About phone > tap Software version 7 times, then");
            log("  Settings > More settings > Developer options > USB debugging.");
            return null;
        }

        public static string Describe()
        {
            string[] ready = Devices().FirstOrDefault(d => d[1] == "device");
            if (ready == null) return "No phone connected. Connect it by USB with USB debugging on.";
            return Model(ready[0]) + " connected over " + (ready[0].Contains(":") ? "Wi-Fi" : "USB");
        }

        static string Model(string serial)
        {
            return Shell(serial, "getprop ro.product.model") + " (Android " + Shell(serial, "getprop ro.build.version.release") + ")";
        }

        static long MemAvailable(string serial)
        {
            Match m = Regex.Match(Shell(serial, "cat /proc/meminfo"), @"MemAvailable:\s+(\d+)");
            return m.Success ? long.Parse(m.Groups[1].Value) * 1024 : 0;
        }

        static long DataFree(string serial)
        {
            string last = Shell(serial, "df -k /data").Split('\n').LastOrDefault() ?? "";
            string[] cols = Regex.Split(last.Trim(), @"\s+");
            long kb;
            return cols.Length >= 4 && long.TryParse(cols[3], out kb) ? kb * 1024 : 0;
        }

        public static PhoneResult Clean(bool restart, bool wifi, Action<string> log)
        {
            string serial = FindDevice(log);
            if (serial == null) return null;
            var r = new PhoneResult { Device = Model(serial) };
            log("Connected: " + r.Device + " over " + (serial.Contains(":") ? "Wi-Fi" : "USB"));
            long ram0 = MemAvailable(serial), free0 = DataFree(serial);

            log("Clearing app caches…");
            Shell(serial, "pm trim-caches 999G");
            log("Closing background apps…");
            Shell(serial, "am kill-all");
            Thread.Sleep(1500);

            r.StorageFree = DataFree(serial);
            r.CacheFreed = Math.Max(0, r.StorageFree - free0);
            r.RamFreed = Math.Max(0, MemAvailable(serial) - ram0);
            log("Cleared " + Util.Size(r.CacheFreed) + " of cache and freed " + Util.Size(r.RamFreed) + " of RAM. " + Util.Size(r.StorageFree) + " of storage free.");

            if (restart)
            {
                log("Restarting the phone…");
                Run("-s " + serial + " reboot");
            }
            else if (wifi && !serial.Contains(":"))
            {
                EnableWifi(serial, log);
            }
            log("Done.");
            return r;
        }

        // Lets the next clean run without the cable. Android 10 forgets this when the phone restarts.
        static void EnableWifi(string serial, Action<string> log)
        {
            Match m = Regex.Match(Shell(serial, "ip -f inet addr show wlan0"), @"inet (\d+\.\d+\.\d+\.\d+)");
            if (!m.Success) { log("The phone is not on Wi-Fi, so it can only be cleaned over USB."); return; }
            string ip = m.Groups[1].Value;
            Run("-s " + serial + " tcpip 5555");
            Thread.Sleep(3000);
            string res = Run("connect " + ip + ":5555");
            if (res.Contains("connected"))
            {
                Settings.SetString("phoneIp", ip);
                log("Wi-Fi is ready: next time you can clean without the cable, until the phone restarts.");
            }
            else log("Could not switch to Wi-Fi: " + res.Trim());
        }
    }
}
