using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace SmoothRig
{
    internal class ToolboxEntry
    {
        public string Name;
        public string Id;
        public string Licence;
        public string Purpose;
        public string Url;
        public string Repo;
        public string Asset;
        public string Status;
    }

    internal static class ToolboxCatalog
    {
        internal static List<ToolboxEntry> Build()
        {
            return new List<ToolboxEntry>
            {
                Entry("OmniDL", "", "GPL-3.0", "Downloads videos and files from many sites", "https://github.com/noormdgolam/OmniDL", "noormdgolam/OmniDL", "OmniDL-Pro.exe"),
                Entry("Bulk Crap Uninstaller", "Klocman.BulkCrapUninstaller", "Apache-2.0", "Removes many programs at once, with leftovers", "https://github.com/BCUninstaller/Bulk-Crap-Uninstaller"),
                Entry("UniGetUI", "Devolutions.UniGetUI", "MIT", "Installs and updates programs from many sources", "https://github.com/Devolutions/UniGetUI"),
                Entry("WinDirStat", "WinDirStat.WinDirStat", "GPL-3.0", "Shows what fills a drive as a map", "https://github.com/windirstat/windirstat"),
                Entry("Krokiet (Czkawka)", "qarmin.krokiet", "see project", "Finds duplicates, similar pictures and empty folders", "https://github.com/qarmin/czkawka"),
                Entry("CrystalDiskInfo", "CrystalDewWorld.CrystalDiskInfo", "MIT", "Reads the full SMART data of a disk", "https://github.com/hiyohiyo/CrystalDiskInfo"),
                Entry("LibreHardwareMonitor", "LibreHardwareMonitor.LibreHardwareMonitor", "MPL-2.0", "Temperatures, fans, voltages and loads", "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor"),
                Entry("System Informer", "WinsiderSS.SystemInformer", "MIT", "A deeper Task Manager", "https://github.com/winsiderss/systeminformer"),
                Entry("Driver Store Explorer", "lostindark.DriverStoreExplorer", "GPL-2.0", "Lists and removes old driver packages", "https://github.com/lostindark/DriverStoreExplorer"),
                Entry("BleachBit", "BleachBit.BleachBit", "GPL-3.0", "Cleans many more programs than this one", "https://github.com/bleachbit/bleachbit"),
                Entry("PowerToys", "Microsoft.PowerToys", "MIT", "Microsoft's own tools for power users", "https://github.com/microsoft/PowerToys")
            };
        }

        static ToolboxEntry Entry(string name, string id, string licence, string purpose, string url, string repo = null, string asset = null)
        {
            return new ToolboxEntry
            {
                Name = name,
                Id = id,
                Licence = licence,
                Purpose = purpose,
                Url = url,
                Repo = repo,
                Asset = asset,
                Status = "Unknown"
            };
        }

        internal static bool IsGitHub(ToolboxEntry e)
        {
            return e != null && !string.IsNullOrEmpty(e.Repo) && !string.IsNullOrEmpty(e.Asset);
        }

        internal static string TargetPath(ToolboxEntry e)
        {
            if (!IsGitHub(e)) return null;
            return Path.Combine(Path.Combine(Util.Local, "Programs"), Path.Combine(e.Name, e.Asset));
        }

        internal static bool ContainsPackageId(string output, string id)
        {
            if (string.IsNullOrEmpty(output) || string.IsNullOrEmpty(id)) return false;
            return Regex.IsMatch(output, @"(?:^|\s)" + Regex.Escape(id) + @"(?=\s|$)", RegexOptions.IgnoreCase);
        }

        internal static string BuildInstallArgs(string id)
        {
            return "install --id " + id + " --exact --source winget --accept-package-agreements --accept-source-agreements";
        }

        internal static void RefreshStatuses(List<ToolboxEntry> entries, Action<string> log)
        {
            foreach (ToolboxEntry e in entries)
            {
                if (IsGitHub(e))
                    e.Status = File.Exists(TargetPath(e)) ? "Installed" : "Not installed";
            }

            var sb = new StringBuilder();
            var lines = new List<string>();
            int code = Util.Run(Winget.Exe, "list --accept-source-agreements", l =>
            {
                lines.Add(l);
                sb.AppendLine(l);
            }, Encoding.UTF8);

            if (code == -1)
            {
                foreach (ToolboxEntry e in entries)
                    if (!IsGitHub(e)) e.Status = "Unknown";
                throw new Exception("winget is not installed. Install \"App Installer\" from the Microsoft Store.");
            }

            if (code != 0)
            {
                foreach (ToolboxEntry e in entries)
                    if (!IsGitHub(e)) e.Status = "Unknown";
                if (log != null)
                {
                    foreach (string l in lines)
                        if (!Winget.Noise(l)) log(l.Trim());
                }
                throw new Exception("winget list failed with exit code " + code + ".");
            }

            string all = sb.ToString();
            foreach (ToolboxEntry e in entries)
            {
                if (!IsGitHub(e))
                    e.Status = ContainsPackageId(all, e.Id) ? "Installed" : "Not installed";
            }
        }

        internal static int Install(string id, Action<string> log)
        {
            return Util.Run(Winget.Exe, BuildInstallArgs(id), l =>
            {
                if (!Winget.Noise(l) && log != null) log("  " + l.Trim());
            }, Encoding.UTF8);
        }
    }
}
