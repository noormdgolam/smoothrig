using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SmoothRig
{
    internal class PhysicalDiskInfo
    {
        public string Name;
        public string MediaType;
        public long SizeBytes;
        public string Health;
        public string Temperature;
        public string Wear;
        public string PowerOnHours;
    }

    internal class VolumeInfo
    {
        public string Drive;
        public string Label;
        public string FileSystem;
        public long FreeBytes;
        public long TotalBytes;
        public double FreePercent;
        public bool LowSpace;
        public string Status;
    }

    internal class BatteryInfo
    {
        public string Name;
        public long DesignedCapacity;
        public long FullChargedCapacity;
        public double HealthPercent;
        public double WearPercent;
    }

    internal class PcHealthReport
    {
        public string WindowsEdition;
        public string Processor;
        public string MemorySummary;
        public string Uptime;
        public List<PhysicalDiskInfo> Disks;
        public List<VolumeInfo> Volumes;
        public List<BatteryInfo> Batteries;
        public string Error;
    }

    internal static class PcHealthReader
    {
        internal static PcHealthReport Read()
        {
            var report = new PcHealthReport
            {
                WindowsEdition = "not reported",
                Processor = "not reported",
                MemorySummary = "not reported",
                Uptime = "not reported",
                Disks = new List<PhysicalDiskInfo>(),
                Volumes = new List<VolumeInfo>(),
                Batteries = new List<BatteryInfo>()
            };

            try { report.WindowsEdition = ReadWindowsEdition(); }
            catch (Exception ex) { AppendError(report, ex.Message); }

            try { report.Processor = ReadProcessor(); }
            catch (Exception ex) { AppendError(report, ex.Message); }

            try { report.MemorySummary = ReadMemory(); }
            catch (Exception ex) { AppendError(report, ex.Message); }

            try { report.Uptime = ReadUptime(); }
            catch (Exception ex) { AppendError(report, ex.Message); }

            try { report.Disks = ReadPhysicalDisks(); }
            catch (Exception ex) { AppendError(report, "Storage WMI: " + ex.Message); }

            try { report.Volumes = ReadVolumes(); }
            catch (Exception ex) { AppendError(report, "Volumes: " + ex.Message); }

            try { report.Batteries = ReadBatteries(); }
            catch (ManagementException ex)
            {
                // A PC without a battery often has no battery classes at all. That is not a fault.
                if (ex.ErrorCode != ManagementStatus.InvalidClass && ex.ErrorCode != ManagementStatus.NotSupported)
                    AppendError(report, "Battery WMI: " + ex.Message);
            }
            catch (Exception ex) { AppendError(report, "Battery WMI: " + ex.Message); }

            return report;
        }

        static void AppendError(PcHealthReport report, string msg)
        {
            if (string.IsNullOrWhiteSpace(msg)) return;
            report.Error = string.IsNullOrEmpty(report.Error) ? msg : report.Error + "; " + msg;
        }

        static object TryProp(ManagementBaseObject obj, string name)
        {
            try { return obj[name]; }
            catch { return null; }
        }

        static string ReadWindowsEdition()
        {
            string caption = null;
            string build = null;
            try
            {
                using (var searcher = new ManagementObjectSearcher(@"\\.\root\cimv2", "SELECT Caption, BuildNumber FROM Win32_OperatingSystem"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject os in results)
                    {
                        try
                        {
                            object c = TryProp(os, "Caption");
                            object b = TryProp(os, "BuildNumber");
                            if (c != null) caption = c.ToString().Trim();
                            if (b != null) build = b.ToString().Trim();
                            break;
                        }
                        finally { os.Dispose(); }
                    }
                }
            }
            catch { }

            string regPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string product = null;
            string displayVer = null;
            string ubr = null;
            try
            {
                object p = Util.Get(RegistryHive.LocalMachine, regPath, "ProductName");
                if (p != null) product = p.ToString().Trim();
                object dv = Util.Get(RegistryHive.LocalMachine, regPath, "DisplayVersion") ?? Util.Get(RegistryHive.LocalMachine, regPath, "ReleaseId");
                if (dv != null) displayVer = dv.ToString().Trim();
                if (string.IsNullOrEmpty(build))
                {
                    object bn = Util.Get(RegistryHive.LocalMachine, regPath, "CurrentBuildNumber") ?? Util.Get(RegistryHive.LocalMachine, regPath, "CurrentBuild");
                    if (bn != null) build = bn.ToString().Trim();
                }
                object u = Util.Get(RegistryHive.LocalMachine, regPath, "UBR");
                if (u != null) ubr = u.ToString().Trim();
            }
            catch { }

            string name = !string.IsNullOrEmpty(caption) ? caption : product;
            if (!string.IsNullOrEmpty(name) && name.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase))
                name = name.Substring("Microsoft ".Length).Trim();
            if (string.IsNullOrEmpty(name))
                name = Environment.OSVersion.VersionString;

            if (!string.IsNullOrEmpty(displayVer))
                name = name + " " + displayVer;
            if (!string.IsNullOrEmpty(build))
                name = name + "\nBuild " + build + (!string.IsNullOrEmpty(ubr) ? "." + ubr : "");

            return name;
        }

        static string ReadProcessor()
        {
            string cpu = null;
            try
            {
                using (var searcher = new ManagementObjectSearcher(@"\\.\root\cimv2", "SELECT Name FROM Win32_Processor"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject proc in results)
                    {
                        try
                        {
                            object n = TryProp(proc, "Name");
                            if (n != null && !string.IsNullOrWhiteSpace(n.ToString()))
                            {
                                cpu = n.ToString().Trim();
                                break;
                            }
                        }
                        finally { proc.Dispose(); }
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(cpu))
            {
                try
                {
                    object r = Util.Get(RegistryHive.LocalMachine, @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
                    if (r != null) cpu = r.ToString().Trim();
                }
                catch { }
            }

            if (string.IsNullOrEmpty(cpu))
                return Environment.ProcessorCount + " logical processors";

            return Regex.Replace(cpu, @"\s+", " ");
        }

        static string ReadMemory()
        {
            Native.MEMORYSTATUSEX m = Util.Memory();
            if (m == null || m.ullTotalPhys == 0) return "not reported";
            long total = m.ullTotalPhys > (ulong)long.MaxValue ? long.MaxValue : (long)m.ullTotalPhys;
            long avail = m.ullAvailPhys > (ulong)long.MaxValue ? long.MaxValue : (long)m.ullAvailPhys;
            long used = Math.Max(0L, total - avail);
            return Util.Size(used) + " / " + Util.Size(total) + " (" + m.dwMemoryLoad + "%)";
        }

        static string ReadUptime()
        {
            ulong ms;
            try { ms = Native.GetTickCount64(); }
            catch { ms = unchecked((ulong)(uint)Environment.TickCount); }
            TimeSpan ts = TimeSpan.FromMilliseconds(ms);
            if (ts.Days > 0) return ts.Days + "d " + ts.Hours + "h " + ts.Minutes + "m";
            if (ts.Hours > 0) return ts.Hours + "h " + ts.Minutes + "m";
            return ts.Minutes + "m";
        }

        static List<PhysicalDiskInfo> ReadPhysicalDisks()
        {
            var list = new List<PhysicalDiskInfo>();
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementObject disk in results)
                {
                    try
                    {
                        string name = SafeString(TryProp(disk, "FriendlyName"));
                        if (string.IsNullOrEmpty(name)) name = SafeString(TryProp(disk, "Model"));
                        if (string.IsNullOrEmpty(name))
                        {
                            string id = SafeString(TryProp(disk, "DeviceId"));
                            name = string.IsNullOrEmpty(id) ? "Unknown disk" : "Disk " + id;
                        }

                        var info = new PhysicalDiskInfo
                        {
                            Name = name,
                            MediaType = MapMediaType(TryProp(disk, "MediaType")),
                            SizeBytes = SafeSize(TryProp(disk, "Size")),
                            Health = MapHealth(TryProp(disk, "HealthStatus")),
                            Temperature = "not reported",
                            Wear = "not reported",
                            PowerOnHours = "not reported"
                        };

                        ReadReliability(disk, info);
                        list.Add(info);
                    }
                    finally { disk.Dispose(); }
                }
            }
            return list;
        }

        static void ReadReliability(ManagementObject disk, PhysicalDiskInfo info)
        {
            try
            {
                using (ManagementObjectCollection rels = disk.GetRelated("MSFT_StorageReliabilityCounter"))
                {
                    foreach (ManagementBaseObject rc in rels)
                    {
                        try
                        {
                            object temp = TryProp(rc, "Temperature");
                            if (temp != null && Convert.ToInt32(temp) > 0) info.Temperature = Convert.ToInt32(temp) + " \u00B0C";

                            object wear = TryProp(rc, "Wear");
                            if (wear != null) info.Wear = Convert.ToInt32(wear) + "%";

                            object hours = TryProp(rc, "PowerOnHours");
                            if (hours != null) info.PowerOnHours = Convert.ToInt64(hours).ToString("N0") + " h";

                            break;
                        }
                        finally { rc.Dispose(); }
                    }
                }
            }
            catch { }
        }

        static string SafeString(object val)
        {
            return val == null ? "" : val.ToString().Trim();
        }

        static long SafeSize(object val)
        {
            if (val == null) return -1;
            try
            {
                ulong u = Convert.ToUInt64(val);
                return u > (ulong)long.MaxValue ? long.MaxValue : (long)u;
            }
            catch { return -1; }
        }

        static string MapMediaType(object val)
        {
            if (val == null) return "Unknown";
            try
            {
                int code = Convert.ToInt32(val);
                if (code == 3) return "HDD";
                if (code == 4) return "SSD";
                if (code == 5) return "SCM";
                return "Unknown";
            }
            catch { return "Unknown"; }
        }

        static string MapHealth(object val)
        {
            if (val == null) return "Unknown";
            try
            {
                int code = Convert.ToInt32(val);
                if (code == 0) return "Healthy";
                if (code == 1) return "Warning";
                if (code == 2) return "Unhealthy";
                return "Unknown";
            }
            catch { return "Unknown"; }
        }

        static List<VolumeInfo> ReadVolumes()
        {
            var list = new List<VolumeInfo>();
            DriveInfo[] drives = DriveInfo.GetDrives();
            foreach (DriveInfo d in drives)
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    long total = d.TotalSize;
                    long free = d.AvailableFreeSpace;
                    double pct = total > 0 ? (free * 100.0) / total : 0.0;
                    bool low = total > 0 && pct < 10.0;
                    list.Add(new VolumeInfo
                    {
                        Drive = d.Name.TrimEnd('\\'),
                        Label = string.IsNullOrEmpty(d.VolumeLabel) ? "Local Disk" : d.VolumeLabel,
                        FileSystem = d.DriveFormat ?? "",
                        FreeBytes = free,
                        TotalBytes = total,
                        FreePercent = pct,
                        LowSpace = low,
                        Status = low ? "Warning: under 10% free" : "OK"
                    });
                }
                catch { }
            }
            return list;
        }

        static List<BatteryInfo> ReadBatteries()
        {
            var list = new List<BatteryInfo>();
            var designed = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var designedOrder = new List<KeyValuePair<string, long>>();
            var scope = new ManagementScope(@"\\.\root\wmi");

            using (var s1 = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName, DesignedCapacity FROM BatteryStaticData")))
            using (ManagementObjectCollection r1 = s1.Get())
            {
                foreach (ManagementBaseObject o in r1)
                {
                    try
                    {
                        string inst = SafeString(TryProp(o, "InstanceName"));
                        object capObj = TryProp(o, "DesignedCapacity");
                        if (capObj == null) continue;
                        long cap = Convert.ToInt64(capObj);
                        if (!string.IsNullOrEmpty(inst) && !designed.ContainsKey(inst))
                            designed.Add(inst, cap);
                        designedOrder.Add(new KeyValuePair<string, long>(inst, cap));
                    }
                    finally { o.Dispose(); }
                }
            }

            if (designedOrder.Count == 0) return list;

            var fullOrder = new List<KeyValuePair<string, long>>();
            using (var s2 = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName, FullChargedCapacity FROM BatteryFullChargedCapacity")))
            using (ManagementObjectCollection r2 = s2.Get())
            {
                foreach (ManagementBaseObject o in r2)
                {
                    try
                    {
                        string inst = SafeString(TryProp(o, "InstanceName"));
                        object capObj = TryProp(o, "FullChargedCapacity");
                        if (capObj == null) continue;
                        fullOrder.Add(new KeyValuePair<string, long>(inst, Convert.ToInt64(capObj)));
                    }
                    finally { o.Dispose(); }
                }
            }

            for (int i = 0; i < fullOrder.Count; i++)
            {
                string inst = fullOrder[i].Key;
                long fullCap = fullOrder[i].Value;
                long desCap = 0;
                bool found = !string.IsNullOrEmpty(inst) && designed.TryGetValue(inst, out desCap);
                if (!found && designedOrder.Count == fullOrder.Count)
                {
                    desCap = designedOrder[i].Value;
                    found = true;
                }
                if (!found || desCap <= 0) continue;

                double health = (fullCap * 100.0) / desCap;
                double wear = Math.Max(0.0, 100.0 - health);
                list.Add(new BatteryInfo
                {
                    Name = fullOrder.Count == 1 ? "Battery" : "Battery " + (i + 1),
                    DesignedCapacity = desCap,
                    FullChargedCapacity = fullCap,
                    HealthPercent = health,
                    WearPercent = wear
                });
            }

            return list;
        }
    }
}
