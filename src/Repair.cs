using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace SmoothRig
{
    internal class RepairStep
    {
        public string Exe;
        public string Args;
        public Encoding OutputEncoding;
    }

    internal class RepairTask
    {
        public string Id;
        public string Name;
        public string Description;
        public string ConfirmMessage;
        public bool RestartNeeded;
        public bool IsRestartExplorer;
        public List<RepairStep> Steps;
    }

    internal static class RepairCatalog
    {
        internal static string System32(string exeName)
        {
            string sys32 = Path.Combine(Util.WinDir, "System32");
            return Path.Combine(sys32, exeName);
        }

        internal static string SystemDriveArg()
        {
            string d = (Util.SystemDrive ?? "").TrimEnd('\\');
            return string.IsNullOrEmpty(d) ? "C:" : d;
        }

        internal static List<RepairTask> Build()
        {
            string drive = SystemDriveArg();
            return new List<RepairTask>
            {
                new RepairTask
                {
                    Id = "sfc",
                    Name = "Check Windows files",
                    Description = "Scans protected Windows system files and repairs corrupted ones (sfc /scannow).",
                    ConfirmMessage = "Scans all protected Windows system files and replaces corrupted files from the local cache.\n\nNo restart is needed (unless Windows asks for one to finish replacing an in-use file).",
                    RestartNeeded = false,
                    Steps = new List<RepairStep>
                    {
                        new RepairStep { Exe = System32("sfc.exe"), Args = "/scannow", OutputEncoding = Encoding.Unicode }
                    }
                },
                new RepairTask
                {
                    Id = "dism",
                    Name = "Repair the Windows image",
                    Description = "Checks the Windows component store and repairs damaged files using Windows Update (DISM).",
                    ConfirmMessage = "Checks the Windows system image for corruption and downloads clean replacement files from Windows Update if needed.\n\nThis can take several minutes. No restart is usually needed.",
                    RestartNeeded = false,
                    Steps = new List<RepairStep>
                    {
                        new RepairStep { Exe = System32("DISM.exe"), Args = "/Online /Cleanup-Image /RestoreHealth" }
                    }
                },
                new RepairTask
                {
                    Id = "chkdsk",
                    Name = "Check the system drive for errors",
                    Description = "Checks the file system on " + drive + " while Windows keeps running (chkdsk /scan).",
                    ConfirmMessage = "Checks drive " + drive + " for file system errors while Windows stays running (online scan). Small problems may be repaired straight away; larger ones are only reported.\n\nNo restart is needed.",
                    RestartNeeded = false,
                    Steps = new List<RepairStep>
                    {
                        new RepairStep { Exe = System32("chkdsk.exe"), Args = drive + " /scan" }
                    }
                },
                new RepairTask
                {
                    Id = "flushdns",
                    Name = "Forget old DNS answers",
                    Description = "Clears the Windows DNS resolver cache (ipconfig /flushdns).",
                    ConfirmMessage = "Clears cached website address lookups so Windows asks your DNS server for fresh addresses.\n\nNo restart is needed.",
                    RestartNeeded = false,
                    Steps = new List<RepairStep>
                    {
                        new RepairStep { Exe = System32("ipconfig.exe"), Args = "/flushdns" }
                    }
                },
                new RepairTask
                {
                    Id = "netreset",
                    Name = "Reset the network stack",
                    Description = "Resets Winsock and TCP/IP settings back to Windows defaults (netsh).",
                    ConfirmMessage = "Resets Windows Winsock and TCP/IP network settings to defaults. Useful when internet connections break after VPN or firewall changes.\n\nA Windows restart IS needed afterwards for the reset to take full effect.",
                    RestartNeeded = true,
                    Steps = new List<RepairStep>
                    {
                        new RepairStep { Exe = System32("netsh.exe"), Args = "winsock reset" },
                        new RepairStep { Exe = System32("netsh.exe"), Args = "int ip reset" }
                    }
                },
                new RepairTask
                {
                    Id = "explorer",
                    Name = "Restart Explorer",
                    Description = "Ends explorer.exe and starts it again if Windows does not relaunch it automatically.",
                    ConfirmMessage = "Closes and restarts Windows Explorer (your taskbar and open Explorer windows will briefly disappear).\n\nNo Windows restart is needed.",
                    RestartNeeded = false,
                    IsRestartExplorer = true,
                    Steps = new List<RepairStep>()
                }
            };
        }
    }

    internal static class RepairRunner
    {
        internal static int Run(RepairTask task, Action<string> log)
        {
            if (task == null) return -1;
            if (task.IsRestartExplorer) return RestartExplorer(log);
            if (task.Steps == null || task.Steps.Count == 0) return -1;

            int finalCode = 0;
            foreach (RepairStep step in task.Steps)
            {
                if (log != null) log("> " + step.Exe + " " + step.Args);
                int code = Util.Run(step.Exe, step.Args, log, step.OutputEncoding);
                if (code != 0)
                {
                    if (finalCode == 0) finalCode = code;
                    if (log != null) log("Step failed with exit code " + code + ".");
                }
            }
            return finalCode;
        }

        static int RestartExplorer(Action<string> log)
        {
            Process[] procs = Process.GetProcessesByName("explorer");
            if (procs.Length == 0)
            {
                if (log != null) log("explorer.exe is not currently running.");
            }
            else
            {
                if (log != null) log("Ending explorer.exe (" + procs.Length + " process(es))...");
                foreach (Process p in procs)
                {
                    try
                    {
                        p.Kill();
                        p.WaitForExit(3000);
                    }
                    catch (Exception ex)
                    {
                        if (log != null) log("Could not end explorer.exe: " + ex.Message);
                    }
                    finally { p.Dispose(); }
                }
            }

            if (log != null) log("Waiting 3 seconds to see if Windows restarts Explorer automatically...");
            Thread.Sleep(3000);

            if (Util.IsRunning("explorer"))
            {
                if (log != null) log("Explorer came back automatically.");
                return 0;
            }

            string explorerPath = Path.Combine(Util.WinDir, "explorer.exe");
            if (!File.Exists(explorerPath)) explorerPath = "explorer.exe";
            if (log != null) log("Starting " + explorerPath + "...");
            try
            {
                Process.Start(explorerPath);
                return 0;
            }
            catch (Exception ex)
            {
                if (log != null) log("Failed to start Explorer: " + ex.Message);
                return -1;
            }
        }
    }
}
