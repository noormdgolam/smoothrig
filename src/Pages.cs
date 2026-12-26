using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SmoothRig
{
    partial class MainForm
    {
        // ───────── PC Health (read only) ─────────
        readonly Label[] pcStatValues = new Label[4];
        ListView pcDisks, pcVolumes;
        Label pcBattery, pcStatus;
        FlatButton pcRefreshBtn;
        bool pcLoading;

        Control BuildPcHealth()
        {
            Control stats = StatRow(pcStatValues, "Windows", "Processor", "Memory (used / total)", "Uptime");
            for (int i = 0; i < pcStatValues.Length; i++)
            {
                pcStatValues[i].Font = Theme.Semi(10f);
                pcStatValues[i].Height = S(46);
            }

            pcRefreshBtn = new FlatButton("Refresh", true);
            pcRefreshBtn.Click += delegate { LoadPcHealth(); };
            pcStatus = NewLabel("Loading system health\u2026", 28);
            pcBattery = NewLabel("", 24);

            pcDisks = NewList(false, false,
                "Disk", 220, "Type", 65, "Size", 90, "Health", 95, "Temperature", 100, "Wear", 75, "Power-on hours", 120);
            pcVolumes = NewList(false, false,
                "Volume", 70, "Label", 140, "File system", 85, "Free", 90, "Total", 90, "Free %", 75, "Status", 215);

            var lists = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0)
            };
            lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            lists.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            lists.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

            var disksWrap = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, S(6)) };
            Stack(disksWrap, Card(pcDisks, 1), new Control[] { NewLabel("Physical disks", 22) }, new Control[0]);

            var volsWrap = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, S(4), 0, 0) };
            Stack(volsWrap, Card(pcVolumes, 1), new Control[] { NewLabel("Volumes", 22) }, new Control[0]);

            lists.Controls.Add(disksWrap, 0, 0);
            lists.Controls.Add(volsWrap, 0, 1);

            return Page("PC Health", "Hardware, disk reliability, volume space, and battery wear (read-only).",
                new Control[] { Toolbar(pcRefreshBtn), Spacer(10), stats, Spacer(12) },
                lists, Spacer(6), pcBattery, pcStatus);
        }

        async void LoadPcHealth()
        {
            if (pcLoading) return;
            pcLoading = true;
            pcRefreshBtn.Enabled = false;
            pcStatus.ForeColor = Theme.Muted;
            pcStatus.Text = "Loading system health\u2026";

            PcHealthReport report = null;
            string err = null;
            try
            {
                report = await Task.Run(() => PcHealthReader.Read());
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }

            if (report == null)
            {
                pcStatus.ForeColor = Color.FromArgb(190, 40, 40);
                pcStatus.Text = "Could not read PC health: " + (err ?? "Unknown error");
                pcRefreshBtn.Enabled = true;
                pcLoading = false;
                return;
            }

            pcStatValues[0].Text = report.WindowsEdition;
            pcStatValues[1].Text = report.Processor;
            pcStatValues[2].Text = report.MemorySummary;
            pcStatValues[3].Text = report.Uptime;

            pcDisks.BeginUpdate();
            pcDisks.Items.Clear();
            if (report.Disks.Count == 0)
            {
                pcDisks.Items.Add(new ListViewItem("No physical disks reported by Windows.") { ForeColor = Theme.Muted });
            }
            else
            {
                foreach (PhysicalDiskInfo d in report.Disks)
                {
                    var li = new ListViewItem(d.Name) { UseItemStyleForSubItems = false };
                    li.SubItems.Add(d.MediaType);
                    li.SubItems.Add(Util.Size(d.SizeBytes));
                    ListViewItem.ListViewSubItem healthSub = li.SubItems.Add(d.Health);
                    if (d.Health == "Healthy") healthSub.ForeColor = Theme.Good;
                    else if (d.Health == "Warning") healthSub.ForeColor = Color.FromArgb(180, 110, 0);
                    else if (d.Health == "Unhealthy") healthSub.ForeColor = Color.FromArgb(190, 40, 40);
                    else healthSub.ForeColor = Theme.Muted;
                    li.SubItems.Add(d.Temperature);
                    li.SubItems.Add(d.Wear);
                    li.SubItems.Add(d.PowerOnHours);
                    pcDisks.Items.Add(li);
                }
            }
            pcDisks.EndUpdate();

            pcVolumes.BeginUpdate();
            pcVolumes.Items.Clear();
            if (report.Volumes.Count == 0)
            {
                pcVolumes.Items.Add(new ListViewItem("No fixed volumes found.") { ForeColor = Theme.Muted });
            }
            else
            {
                foreach (VolumeInfo v in report.Volumes)
                {
                    var li = new ListViewItem(v.Drive) { UseItemStyleForSubItems = false };
                    li.SubItems.Add(v.Label);
                    li.SubItems.Add(v.FileSystem);
                    li.SubItems.Add(Util.Size(v.FreeBytes));
                    li.SubItems.Add(Util.Size(v.TotalBytes));
                    li.SubItems.Add(v.FreePercent.ToString("0.0") + "%");
                    ListViewItem.ListViewSubItem statusSub = li.SubItems.Add(v.Status);
                    statusSub.ForeColor = v.LowSpace ? Color.FromArgb(190, 40, 40) : Theme.Good;
                    pcVolumes.Items.Add(li);
                }
            }
            pcVolumes.EndUpdate();

            if (report.Batteries.Count == 0)
            {
                pcBattery.Text = "Battery: No battery detected.";
            }
            else
            {
                var parts = new List<string>();
                foreach (BatteryInfo b in report.Batteries)
                {
                    parts.Add(b.Name + ": " + b.HealthPercent.ToString("0") + "% health (" +
                        b.WearPercent.ToString("0") + "% wear, " +
                        b.FullChargedCapacity.ToString("N0") + " / " +
                        b.DesignedCapacity.ToString("N0") + " mWh)");
                }
                pcBattery.Text = string.Join("   ·   ", parts.ToArray());
            }

            if (!string.IsNullOrEmpty(report.Error))
            {
                pcStatus.ForeColor = Color.FromArgb(180, 110, 0);
                pcStatus.Text = "Loaded with warnings: " + report.Error;
            }
            else
            {
                pcStatus.ForeColor = Theme.Muted;
                pcStatus.Text = "Last refreshed at " + DateTime.Now.ToShortTimeString() + ".";
            }

            pcRefreshBtn.Enabled = true;
            pcLoading = false;
        }

        // ───────── Disk Space (read only) ─────────
        ComboBox diskPath;
        FlatButton diskScanBtn, diskOpenBtn;
        ListView diskFolders, diskFiles, diskLastActive;
        ProgressBar diskBar;
        Label diskSummary;
        CancellationTokenSource diskCts;

        Control BuildDiskSpace()
        {
            diskPath = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown, Width = S(340), Font = Theme.Regular(10f),
                Margin = new Padding(0, S(6), S(8), 0)
            };
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                    if (d.DriveType == DriveType.Fixed && d.IsReady) diskPath.Items.Add(d.Name);
            }
            catch { }
            string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(userHome)) diskPath.Items.Add(userHome);
            if (diskPath.Items.Count > 0) diskPath.SelectedIndex = 0;
            else diskPath.Text = Util.SystemDrive;

            var browse = new FlatButton("Browse\u2026", false);
            browse.Click += delegate
            {
                using (var d = new FolderBrowserDialog { SelectedPath = diskPath.Text })
                    if (d.ShowDialog(this) == DialogResult.OK) diskPath.Text = d.SelectedPath;
            };

            diskScanBtn = new FlatButton("Scan", true);
            diskScanBtn.Click += delegate { ScanDiskSpace(); };

            diskOpenBtn = new FlatButton("Open location", false);
            diskOpenBtn.Click += delegate { OpenSelectedDiskItem(); };

            diskFolders = NewList(false, true, "Folder", 230, "Size", 100, "Share", 80, "Files", 80, "Path", 360);
            diskFolders.MultiSelect = false;
            diskFolders.Enter += delegate { diskLastActive = diskFolders; };
            diskFolders.SelectedIndexChanged += delegate { diskLastActive = diskFolders; };
            diskFolders.DoubleClick += delegate { OpenDiskListItem(diskFolders); };

            diskFiles = NewList(false, true, "File", 230, "Size", 100, "Share", 80, "Folder", 440);
            diskFiles.MultiSelect = false;
            diskFiles.Enter += delegate { diskLastActive = diskFiles; };
            diskFiles.SelectedIndexChanged += delegate { diskLastActive = diskFiles; };
            diskFiles.DoubleClick += delegate { OpenDiskListItem(diskFiles); };

            var split = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0)
            };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 46f));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 54f));

            var foldersWrap = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, S(6)) };
            Stack(foldersWrap, Card(diskFolders, 1), new Control[] { NewLabel("Largest folders", 22) }, new Control[0]);

            var filesWrap = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, S(4), 0, 0) };
            Stack(filesWrap, Card(diskFiles, 1), new Control[] { NewLabel("200 largest files", 22) }, new Control[0]);

            split.Controls.Add(foldersWrap, 0, 0);
            split.Controls.Add(filesWrap, 0, 1);

            diskBar = new ProgressBar { Height = S(8) };
            diskSummary = NewLabel("Pick a drive or folder and press Scan to see what takes up space.", 28);

            return Page("Disk Space", "Find the largest folders and 200 largest files in any drive or folder. Read-only; junctions and links are skipped.",
                new Control[] { Toolbar(diskPath, browse, diskScanBtn, diskOpenBtn), Spacer(12) },
                split, Spacer(10), diskBar, diskSummary);
        }

        async void ScanDiskSpace()
        {
            if (diskCts != null) { diskCts.Cancel(); return; }
            string root = diskPath.Text.Trim();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                Info("That drive or folder doesn't exist.");
                return;
            }

            diskCts = new CancellationTokenSource();
            CancellationToken token = diskCts.Token;
            diskScanBtn.Text = "Stop";
            diskOpenBtn.Enabled = false;
            diskBar.Style = ProgressBarStyle.Marquee;
            diskFolders.Items.Clear();
            diskFiles.Items.Clear();
            diskSummary.ForeColor = Theme.Muted;
            diskSummary.Text = "Scanning\u2026";

            IProgress<string> progress = new Progress<string>(s => { if (diskCts != null) diskSummary.Text = s; });
            DiskSpaceResult res = null;
            string err = null;
            bool canceled = false;

            try
            {
                res = await Task.Run(() => DiskSpaceAnalyzer.Scan(root, progress.Report, token));
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }

            diskCts = null;
            diskScanBtn.Text = "Scan";
            diskOpenBtn.Enabled = true;
            diskBar.Style = ProgressBarStyle.Blocks;

            if (canceled)
            {
                diskSummary.Text = "Scan stopped.";
                return;
            }
            if (err != null || res == null)
            {
                diskSummary.ForeColor = Color.FromArgb(190, 40, 40);
                diskSummary.Text = "Could not scan: " + (err ?? "Unknown error");
                return;
            }

            diskFolders.BeginUpdate();
            diskFolders.ListViewItemSorter = null;
            if (res.LargestFolders.Count == 0)
            {
                diskFolders.Items.Add(new ListViewItem("No subfolders found.") { ForeColor = Theme.Muted });
            }
            else
            {
                foreach (DiskFolderEntry f in res.LargestFolders)
                {
                    double share = res.TotalBytes > 0 ? (f.SizeBytes * 100.0) / res.TotalBytes : 0.0;
                    var li = new ListViewItem(f.Name) { Tag = f.FullPath };
                    li.SubItems.Add(Util.Size(f.SizeBytes)).Tag = f.SizeBytes;
                    li.SubItems.Add(share.ToString("0.0") + "%").Tag = f.SizeBytes;
                    li.SubItems.Add(f.FileCount.ToString("N0")).Tag = f.FileCount;
                    li.SubItems.Add(f.FullPath);
                    diskFolders.Items.Add(li);
                }
            }
            diskFolders.EndUpdate();

            diskFiles.BeginUpdate();
            diskFiles.ListViewItemSorter = null;
            if (res.LargestFiles.Count == 0)
            {
                diskFiles.Items.Add(new ListViewItem("No files found.") { ForeColor = Theme.Muted });
            }
            else
            {
                foreach (DiskFileEntry f in res.LargestFiles)
                {
                    double share = res.TotalBytes > 0 ? (f.SizeBytes * 100.0) / res.TotalBytes : 0.0;
                    var li = new ListViewItem(f.Name) { Tag = f.FullPath };
                    li.SubItems.Add(Util.Size(f.SizeBytes)).Tag = f.SizeBytes;
                    li.SubItems.Add(share.ToString("0.0") + "%").Tag = f.SizeBytes;
                    li.SubItems.Add(f.Directory);
                    diskFiles.Items.Add(li);
                }
            }
            diskFiles.EndUpdate();

            string skippedText = res.SkippedFolders > 0
                ? "  \u00B7  " + res.SkippedFolders.ToString("N0") + " unreadable folder(s) skipped"
                : "";
            diskSummary.Text = res.TotalFiles == 0
                ? "No files found in this folder." + skippedText
                : "Total: " + Util.Size(res.TotalBytes) + " across " + res.TotalFiles.ToString("N0") + " files" + skippedText + ".";
        }

        void OpenSelectedDiskItem()
        {
            ListView target = diskLastActive;
            if (target == null || target.SelectedItems.Count == 0)
                target = diskFiles.SelectedItems.Count > 0 ? diskFiles : diskFolders;
            OpenDiskListItem(target);
        }

        void OpenDiskListItem(ListView lv)
        {
            if (lv == null || lv.SelectedItems.Count == 0)
            {
                Info("Select a file or folder first.");
                return;
            }
            string path = lv.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(path)) return;
            try { Util.OpenLocation(path); }
            catch (Exception ex) { Info("Could not open location: " + ex.Message); }
        }

        // ───────── Repair ─────────
        List<RepairTask> repairTasks;
        readonly List<FlatButton> repairButtons = new List<FlatButton>();
        TextBox repairLog;
        Label repairStatus;
        bool repairRunning;

        Control BuildRepair()
        {
            repairTasks = RepairCatalog.Build();
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 4, RowCount = repairTasks.Count, Margin = new Padding(0),
                BackColor = Color.White
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(215)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(115)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(92)));

            if (repairTasks.Count == 0)
            {
                table.RowCount = 1;
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));
                table.Controls.Add(NewLabel("No repair actions configured.", 32), 0, 0);
            }
            else
            {
                for (int i = 0; i < repairTasks.Count; i++)
                {
                    RepairTask task = repairTasks[i];
                    table.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));

                    var nameLbl = new Label
                    {
                        Text = task.Name, Font = Theme.Semi(9.5f), ForeColor = Theme.Text,
                        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(8), 0, S(6), 0)
                    };
                    var descLbl = new Label
                    {
                        Text = task.Description, ForeColor = Theme.Muted, AutoEllipsis = true,
                        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 0, S(6), 0)
                    };
                    var restartLbl = new Label
                    {
                        Text = task.RestartNeeded ? "Restart needed" : "No restart",
                        ForeColor = task.RestartNeeded ? Color.FromArgb(180, 110, 0) : Theme.Muted,
                        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft
                    };
                    var btn = new FlatButton("Run", true)
                    {
                        Width = S(74), Height = S(28), Margin = new Padding(S(4), S(6), S(8), S(6))
                    };
                    btn.Click += delegate { RunRepair(task); };
                    repairButtons.Add(btn);

                    table.Controls.Add(nameLbl, 0, i);
                    table.Controls.Add(descLbl, 1, i);
                    table.Controls.Add(restartLbl, 2, i);
                    table.Controls.Add(btn, 3, i);
                }
            }

            Control listCard = Card(table, 6);
            listCard.Height = S(Math.Max(1, repairTasks.Count) * 40 + 14);

            repairLog = NewLog();
            repairLog.Text = "Choose a repair above to run it. Output will appear here." + Environment.NewLine;
            repairStatus = NewLabel("Only one repair runs at a time. You will be asked to confirm before anything starts.", 26);

            return Page("Repair", "Built-in Windows repair commands. Only one repair can run at a time.",
                new Control[] { listCard, Spacer(12) },
                Card(repairLog, 10), Spacer(6), repairStatus);
        }

        async void RunRepair(RepairTask task)
        {
            if (repairRunning) return;
            if (!Confirm(task.ConfirmMessage, task.Name)) return;

            repairRunning = true;
            foreach (FlatButton b in repairButtons) b.Enabled = false;
            repairLog.Clear();
            repairStatus.ForeColor = Theme.Muted;
            repairStatus.Text = "Running " + task.Name + "\u2026";
            Log(repairLog, "Starting: " + task.Name);

            IProgress<string> log = new Progress<string>(s => Log(repairLog, s));
            int code = -1;
            string err = null;
            try
            {
                code = await Task.Run(() => RepairRunner.Run(task, log.Report));
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }

            if (err != null)
            {
                Log(repairLog, "Failed: " + err);
                repairStatus.ForeColor = Color.FromArgb(190, 40, 40);
                repairStatus.Text = task.Name + " failed: " + err;
            }
            else if (code == 0)
            {
                Log(repairLog, "Completed successfully (exit code 0).");
                if (task.RestartNeeded) Log(repairLog, "Please restart Windows to finish applying this change.");
                repairStatus.ForeColor = Theme.Good;
                repairStatus.Text = task.Name + " completed (exit code 0)." + (task.RestartNeeded ? " Restart Windows to finish." : "");
            }
            else
            {
                Log(repairLog, "Repair failed (exit code " + code + ").");
                repairStatus.ForeColor = Color.FromArgb(190, 40, 40);
                repairStatus.Text = task.Name + " failed (exit code " + code + ").";
            }

            foreach (FlatButton b in repairButtons) b.Enabled = true;
            repairRunning = false;
        }

        // ───────── Toolbox ─────────
        List<ToolboxEntry> toolboxEntries;
        ListView toolboxList;
        TextBox toolboxLog;
        Label toolboxStatus;
        FlatButton toolboxInstallBtn, toolboxLaunchBtn, toolboxOpenBtn, toolboxRefreshBtn;
        bool toolboxBusy;
        CancellationTokenSource toolboxCts;

        Control BuildToolbox()
        {
            toolboxEntries = ToolboxCatalog.Build();
            toolboxList = NewList(false, true,
                "Name", 175, "What it is for", 300, "Licence", 95, "Winget ID", 220, "Status", 110);
            toolboxList.MultiSelect = false;
            toolboxList.SelectedIndexChanged += delegate { UpdateToolboxButtons(); };

            if (toolboxEntries.Count == 0)
            {
                toolboxList.Items.Add(new ListViewItem("No tools configured.") { ForeColor = Theme.Muted });
            }
            else
            {
                foreach (ToolboxEntry e in toolboxEntries)
                {
                    var li = new ListViewItem(e.Name) { Tag = e, UseItemStyleForSubItems = false };
                    li.SubItems.Add(e.Purpose);
                    li.SubItems.Add(e.Licence);
                    li.SubItems.Add(string.IsNullOrEmpty(e.Id) ? "\u2014" : e.Id);
                    li.SubItems.Add(e.Status).ForeColor = Theme.Muted;
                    toolboxList.Items.Add(li);
                }
            }

            toolboxInstallBtn = new FlatButton("Download", true);
            toolboxInstallBtn.Text = "Install";
            toolboxInstallBtn.Click += delegate { InstallToolboxSelected(); };
            toolboxLaunchBtn = new FlatButton("Open", false);
            toolboxLaunchBtn.Click += delegate { LaunchToolboxSelected(); };
            toolboxOpenBtn = new FlatButton("Open project page", false);
            toolboxOpenBtn.Click += delegate { OpenToolboxPage(); };
            toolboxRefreshBtn = new FlatButton("Refresh", false);
            toolboxRefreshBtn.Click += delegate { LoadToolbox(); };

            toolboxLog = NewLog();
            toolboxLog.Text = "Nothing here is bundled. Clicking Install uses winget; OmniDL is downloaded from its official GitHub release only when you confirm." + Environment.NewLine;
            Control logCard = Card(toolboxLog, 10);
            logCard.Height = S(115);
            toolboxStatus = NewLabel("", 24);

            UpdateToolboxButtons();

            return Page("Toolbox", "Well-known open-source tools for jobs this program does not do itself, installed on demand via winget or official GitHub releases.",
                new Control[] { Toolbar(toolboxInstallBtn, toolboxLaunchBtn, toolboxOpenBtn, toolboxRefreshBtn), Spacer(12) },
                Card(toolboxList, 1), Spacer(10), logCard, Spacer(4), toolboxStatus);
        }

        ToolboxEntry SelectedToolboxEntry()
        {
            if (toolboxList == null || toolboxList.SelectedItems.Count == 0) return null;
            return toolboxList.SelectedItems[0].Tag as ToolboxEntry;
        }

        void UpdateToolboxButtons()
        {
            if (toolboxCts != null)
            {
                toolboxInstallBtn.Text = "Cancel";
                toolboxInstallBtn.Enabled = true;
                toolboxLaunchBtn.Enabled = false;
                toolboxOpenBtn.Enabled = false;
                toolboxRefreshBtn.Enabled = false;
                return;
            }
            toolboxInstallBtn.Enabled = !toolboxBusy;
            toolboxOpenBtn.Enabled = !toolboxBusy;
            toolboxRefreshBtn.Enabled = !toolboxBusy;

            ToolboxEntry entry = SelectedToolboxEntry();
            bool isGitHub = ToolboxCatalog.IsGitHub(entry);
            toolboxInstallBtn.Text = isGitHub ? "Download" : "Install";
            string target = isGitHub ? ToolboxCatalog.TargetPath(entry) : null;
            toolboxLaunchBtn.Enabled = !toolboxBusy && isGitHub && !string.IsNullOrEmpty(target) && File.Exists(target);
        }

        void UpdateToolboxListStatuses()
        {
            foreach (ListViewItem li in toolboxList.Items)
            {
                var entry = li.Tag as ToolboxEntry;
                if (entry == null) continue;
                ListViewItem.ListViewSubItem sub = li.SubItems[4];
                sub.Text = entry.Status;
                if (entry.Status == "Installed") sub.ForeColor = Theme.Good;
                else if (entry.Status == "Not installed") sub.ForeColor = Theme.Muted;
                else sub.ForeColor = Color.FromArgb(180, 110, 0);
            }
        }

        void SetToolboxBusy(bool busy)
        {
            toolboxBusy = busy;
            UpdateToolboxButtons();
        }

        async void LoadToolbox()
        {
            if (toolboxBusy) return;
            SetToolboxBusy(true);
            Log(toolboxLog, "Checking installed tools\u2026");
            foreach (ListViewItem li in toolboxList.Items)
            {
                if (li.Tag is ToolboxEntry) li.SubItems[4].Text = "\u2026";
            }

            IProgress<string> log = new Progress<string>(s => Log(toolboxLog, s));
            string err = null;
            try
            {
                await Task.Run(() => ToolboxCatalog.RefreshStatuses(toolboxEntries, log.Report));
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }

            UpdateToolboxListStatuses();

            if (err != null) Log(toolboxLog, "Error: " + err);
            else Log(toolboxLog, "Status updated.");
            SetToolboxBusy(false);
        }

        async void InstallToolboxSelected()
        {
            if (toolboxCts != null) { toolboxCts.Cancel(); return; }
            if (toolboxBusy) return;
            ToolboxEntry entry = SelectedToolboxEntry();
            if (entry == null) { Info("Select a tool in the list first."); return; }

            if (ToolboxCatalog.IsGitHub(entry))
            {
                await DownloadGitHubEntry(entry);
                return;
            }

            string msg = "Install " + entry.Name + "?\n\n" +
                         "Licence: " + entry.Licence + "\n" +
                         "Winget ID: " + entry.Id + "\n" +
                         "Source: winget";
            if (!Confirm(msg, "Install " + entry.Name)) return;

            SetToolboxBusy(true);
            Log(toolboxLog, "Installing " + entry.Name + " (" + entry.Id + ")\u2026");
            IProgress<string> log = new Progress<string>(s => Log(toolboxLog, s));
            int code = -1;
            string err = null;
            try
            {
                code = await Task.Run(() => ToolboxCatalog.Install(entry.Id, log.Report));
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }

            if (err != null)
            {
                Log(toolboxLog, "Install failed: " + err);
            }
            else if (code == 0)
            {
                Log(toolboxLog, entry.Name + " installed (exit code 0).");
            }
            else
            {
                Log(toolboxLog, entry.Name + " install failed (exit code " + code + ").");
            }

            SetToolboxBusy(false);
            LoadToolbox();
        }

        async Task DownloadGitHubEntry(ToolboxEntry entry)
        {
            string targetPath = ToolboxCatalog.TargetPath(entry);
            toolboxCts = new CancellationTokenSource();
            CancellationToken token = toolboxCts.Token;
            SetToolboxBusy(true);
            toolboxStatus.ForeColor = Theme.Muted;
            toolboxStatus.Text = "Checking latest GitHub release for " + entry.Name + "\u2026";
            Log(toolboxLog, "Checking latest GitHub release for " + entry.Name + " (" + entry.Repo + ")\u2026");

            try
            {
                GitHubReleaseAsset asset = await Task.Run(() => GitHubDownload.GetLatestAsset(entry.Repo, entry.Asset, token));

                string sizeMb = (asset.Size / (1024.0 * 1024.0)).ToString("0.0") + " MB";
                string confirmMsg = "Download " + entry.Name + "?\n\n" +
                                    "Licence: " + entry.Licence + "\n" +
                                    "Size: " + sizeMb + "\n" +
                                    "Source: Official GitHub release (" + entry.Url + ")\n" +
                                    "Save to: " + targetPath + "\n\n" +
                                    entry.Name + " is a separate program and is not code-signed.";

                if (!Confirm(confirmMsg, "Download " + entry.Name))
                {
                    Log(toolboxLog, "Download cancelled.");
                    toolboxStatus.ForeColor = Theme.Muted;
                    toolboxStatus.Text = "Download cancelled.";
                    return;
                }

                Log(toolboxLog, "Downloading " + entry.Asset + " (" + sizeMb + ") to " + targetPath + "\u2026");
                IProgress<string> progress = new Progress<string>(s => { if (toolboxCts != null) toolboxStatus.Text = s; });

                await Task.Run(() => GitHubDownload.DownloadAsset(asset, targetPath, delegate(long done, long total)
                {
                    double doneMb = done / (1024.0 * 1024.0);
                    double totalMb = total / (1024.0 * 1024.0);
                    progress.Report("Downloading " + entry.Asset + ": " + doneMb.ToString("0.0") + " / " + totalMb.ToString("0.0") + " MB");
                }, token));

                Log(toolboxLog, entry.Name + " downloaded and verified (SHA-256).");
                toolboxStatus.ForeColor = Theme.Good;
                toolboxStatus.Text = entry.Name + " downloaded and verified (" + sizeMb + ").";
            }
            catch (OperationCanceledException)
            {
                Log(toolboxLog, entry.Name + " download cancelled.");
                toolboxStatus.ForeColor = Theme.Muted;
                toolboxStatus.Text = "Download cancelled.";
            }
            catch (Exception ex)
            {
                Log(toolboxLog, "Download failed: " + ex.Message);
                toolboxStatus.ForeColor = Color.FromArgb(190, 40, 40);
                toolboxStatus.Text = "Download failed: " + ex.Message;
            }
            finally
            {
                if (toolboxCts != null) { toolboxCts.Dispose(); toolboxCts = null; }
                entry.Status = File.Exists(targetPath) ? "Installed" : "Not installed";
                UpdateToolboxListStatuses();
                SetToolboxBusy(false);
            }
        }

        void LaunchToolboxSelected()
        {
            ToolboxEntry entry = SelectedToolboxEntry();
            if (!ToolboxCatalog.IsGitHub(entry)) return;
            string path = ToolboxCatalog.TargetPath(entry);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                Info(entry.Name + " is not installed yet.");
                UpdateToolboxButtons();
                return;
            }
            try
            {
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                Info("Could not open " + entry.Name + ": " + ex.Message);
            }
        }

        void OpenToolboxPage()
        {
            ToolboxEntry entry = SelectedToolboxEntry();
            if (entry == null) { Info("Select a tool in the list first."); return; }
            if (string.IsNullOrEmpty(entry.Url)) return;
            if (!entry.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
            try { Process.Start(entry.Url); }
            catch (Exception ex) { Info("Could not open browser: " + ex.Message); }
        }
    }
}
