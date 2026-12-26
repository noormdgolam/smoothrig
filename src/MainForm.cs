using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

namespace SmoothRig
{
    partial class MainForm : Form
    {
        class NavEntry { public NavButton Button; public Control Page; public Action FirstShow; public bool Shown; }

        readonly List<CleanItem> cleanItems;
        readonly List<Tweak> tweaks;
        readonly List<NavEntry> nav = new List<NavEntry>();
        readonly Panel host;
        bool cleaning;

        public MainForm(int startPage)
        {
            using (Graphics g = CreateGraphics()) Theme.Scale = g.DpiX / 96f;
            AutoScaleMode = AutoScaleMode.None;
            Text = App.Name;
            Font = Theme.Regular(9.75f);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(S(1180), S(760));
            MinimumSize = new Size(S(960), S(620));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            cleanItems = CleanCatalog.Build();
            tweaks = TweakCatalog.Build();

            host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            var side = new Panel { Dock = DockStyle.Left, Width = S(240), BackColor = Theme.Sidebar };
            Controls.Add(host);
            Controls.Add(side);

            AddPage("\uE9D9", "PC Health", BuildPcHealth(), LoadPcHealth);
            AddPage("", "Clean & Optimize", BuildHealth(), HealthFirstShow);
            AddPage("", "Custom Clean", BuildCustomClean(), null);
            AddPage("", "Performance", BuildPerformance(), RefreshTweakStatus);
            AddPage("", "Startup Manager", BuildStartup(), LoadStartup);
            AddPage("", "Uninstaller", BuildUninstaller(), LoadPrograms);
            AddPage("", "Software Updater", BuildUpdater(), null);
            AddPage("", "Driver Updater", BuildDrivers(), null);
            AddPage("\uE9F9", "Disk Space", BuildDiskSpace(), null);
            AddPage("", "Duplicate Finder", BuildDuplicates(), null);
            AddPage("\uE90F", "Repair", BuildRepair(), null);
            AddPage("", "Phone Cleaner", BuildPhone(), UpdatePhoneInfo);
            AddPage("\uE7B8", "Toolbox", BuildToolbox(), LoadToolbox);

            var brand = new Label
            {
                Text = App.Name, Font = Theme.Semi(13f), ForeColor = Color.White, Dock = DockStyle.Top,
                Height = S(66), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(24), 0, 0, 0)
            };
            var footer = new Label
            {
                Text = "Running as administrator", Font = Theme.Regular(8.5f), ForeColor = Theme.SidebarMuted, Dock = DockStyle.Bottom,
                Height = S(38), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(24), 0, 0, 0)
            };
            var navScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Sidebar };
            for (int i = nav.Count - 1; i >= 0; i--) navScroll.Controls.Add(nav[i].Button);   // docking stacks the last-added on top
            side.Controls.Add(navScroll);
            side.Controls.Add(brand);
            side.Controls.Add(footer);

            Load += delegate { ShowPage(nav[Math.Max(0, Math.Min(startPage, nav.Count - 1))]); };
        }

        void AddPage(string glyph, string title, Control page, Action firstShow)
        {
            var e = new NavEntry { Button = new NavButton(glyph, title), Page = page, FirstShow = firstShow };
            e.Button.Dock = DockStyle.Top;
            e.Button.Click += delegate { ShowPage(e); };
            page.Visible = false;
            host.Controls.Add(page);
            nav.Add(e);
        }

        void ShowPage(NavEntry e)
        {
            foreach (NavEntry n in nav)
            {
                n.Button.Active = n == e;
                n.Button.Invalidate();
                n.Page.Visible = n == e;
            }
            if (!e.Shown)
            {
                e.Shown = true;
                if (e.FirstShow != null) e.FirstShow();
            }
        }

        // ───────── layout helpers ─────────
        static int S(int px) { return Theme.S(px); }

        // Lays out tops (in order, from the top), the fill control, then bottoms (in order, towards the bottom edge).
        static void Stack(Control parent, Control fill, Control[] tops, Control[] bottoms)
        {
            if (fill != null) { fill.Dock = DockStyle.Fill; parent.Controls.Add(fill); }
            for (int i = tops.Length - 1; i >= 0; i--) { tops[i].Dock = DockStyle.Top; parent.Controls.Add(tops[i]); }
            foreach (Control b in bottoms) { b.Dock = DockStyle.Bottom; parent.Controls.Add(b); }
        }

        static Control Page(string title, string subtitle, Control[] tops, Control body, params Control[] bottoms)
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(S(32), S(20), S(32), S(20)) };
            var all = new List<Control>
            {
                new Label { Text = title, Font = Theme.Semi(18f), ForeColor = Theme.Text, Height = S(46), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false },
                new Label { Text = subtitle, ForeColor = Theme.Muted, Height = S(40), UseMnemonic = false }
            };
            all.AddRange(tops);
            Stack(page, body, all.ToArray(), bottoms);
            return page;
        }

        static Control Spacer(int h) { return new Panel { Height = S(h) }; }

        static FlowLayoutPanel Toolbar(params Control[] controls)
        {
            var f = new FlowLayoutPanel { Height = S(38), WrapContents = false, Margin = new Padding(0) };
            f.Controls.AddRange(controls);
            return f;
        }

        static Control Card(Control inner, int pad)
        {
            var p = new BorderPanel { Padding = new Padding(S(pad)) };
            inner.Dock = DockStyle.Fill;
            p.Controls.Add(inner);
            return p;
        }

        static Label NewLabel(string text, int height)
        {
            return new Label { Text = text, ForeColor = Theme.Muted, Height = S(height), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        }

        static CheckBox NewCheck(string text, bool on)
        {
            return new CheckBox { Text = text, Checked = on, AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, S(3), 0, S(3)) };
        }

        static TextBox NewLog()
        {
            return new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                BackColor = Color.White, Font = new Font("Consolas", 9.5f)
            };
        }

        static TextBox NewTextBox(int width)
        {
            return new TextBox { Width = S(width), Font = Theme.Regular(10.5f), Margin = new Padding(0, S(5), S(8), 0) };
        }

        static void Log(TextBox tb, string s) { tb.AppendText(s + Environment.NewLine); }

        static FlatButton BigButton(string text)
        {
            return new FlatButton(text, true) { Font = Theme.Semi(12.5f), Size = new Size(S(260), S(58)), Radius = -1, Margin = new Padding(0) };
        }

        // The big one-click button with its option checkboxes stacked beside it.
        static Control ActionRow(FlatButton button, params CheckBox[] options)
        {
            var checks = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new Padding(S(28), S(6), 0, 0) };
            checks.Controls.AddRange(options);
            var row = new FlowLayoutPanel { Height = S(64), WrapContents = false };
            row.Controls.Add(button);
            row.Controls.Add(checks);
            return row;
        }

        // A row of result cards; values[i] receives the label showing each number.
        static Control StatRow(Label[] values, params string[] captions)
        {
            int n = captions.Length;
            var row = new TableLayoutPanel { Height = S(92), ColumnCount = n, RowCount = 1, Margin = new Padding(0) };
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            for (int i = 0; i < n; i++)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / n));
                values[i] = new Label { Text = "—", Font = Theme.Semi(17f), ForeColor = Theme.Text, Height = S(40), TextAlign = ContentAlignment.MiddleLeft };
                var card = new BorderPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16), S(10), S(12), S(8)), Margin = new Padding(0, 0, i < n - 1 ? S(12) : 0, 0) };
                Stack(card, null, new Control[] { values[i], NewLabel(captions[i], 22) }, new Control[0]);
                row.Controls.Add(card, i, 0);
            }
            return row;
        }

        ListView NewList(bool checkboxes, bool sortable, params object[] columns)
        {
            var lv = new BufferedListView
            {
                View = View.Details, FullRowSelect = true, CheckBoxes = checkboxes, HideSelection = false,
                BorderStyle = BorderStyle.None, Font = Theme.Regular(9.75f)
            };
            for (int i = 0; i < columns.Length; i += 2) lv.Columns.Add((string)columns[i], S((int)columns[i + 1]));
            if (sortable) lv.ColumnClick += SortColumn;
            else lv.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            return lv;
        }

        static void SortColumn(object sender, ColumnClickEventArgs e)
        {
            var lv = (ListView)sender;
            var s = lv.ListViewItemSorter as ListSorter ?? new ListSorter { Column = -1 };
            if (s.Column == e.Column) s.Ascending = !s.Ascending;
            else { s.Column = e.Column; s.Ascending = true; }
            lv.ListViewItemSorter = s;
            lv.Sort();
        }

        static void SetChecks(ListView lv, Func<ListViewItem, bool> on)
        {
            foreach (ListViewItem li in lv.Items) li.Checked = on(li);
        }

        void Info(string message)
        {
            MessageBox.Show(this, message, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        bool Confirm(string message, string title)
        {
            return MessageBox.Show(this, message, title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        // ───────── Health Check (one click) ─────────
        FlatButton oneClickBtn;
        CheckBox chkRestore, chkWeekly;
        ProgressBar healthBar;
        TextBox healthLog;
        Label sysInfo;
        readonly Label[] statValue = new Label[4];
        bool settingWeekly;

        Control BuildHealth()
        {
            oneClickBtn = BigButton("Clean & Optimize");
            oneClickBtn.Click += delegate { RunOneClick(); };
            chkRestore = NewCheck("Create a restore point first", Settings.GetBool("restorePoint", true));
            chkRestore.CheckedChanged += delegate { Settings.SetBool("restorePoint", chkRestore.Checked); };
            chkWeekly = NewCheck("Clean automatically every week (Sunday 12:00)", false);
            chkWeekly.CheckedChanged += delegate { if (!settingWeekly) ToggleWeekly(chkWeekly.Checked); };
            Control action = ActionRow(oneClickBtn, chkRestore, chkWeekly);
            Control stats = StatRow(statValue, "Disk space freed", "Files removed", "RAM freed", "Optimizations applied");
            sysInfo = NewLabel("", 24);
            healthBar = new ProgressBar { Height = S(8) };
            healthLog = NewLog();
            healthLog.Text = "Press Clean & Optimize to clean junk files and speed up Windows in one go." + Environment.NewLine +
                             "Choose what it cleans on the Custom Clean page and what it optimizes on the Performance page." + Environment.NewLine;
            return Page("Clean & Optimize", "One click cleans junk files and applies the optimizations you picked on the Custom Clean and Performance pages.",
                new Control[] { sysInfo, Spacer(12), action, Spacer(18), stats, Spacer(16), healthBar, Spacer(12) }, Card(healthLog, 12));
        }

        async void HealthFirstShow()
        {
            UpdateSysInfo();
            bool exists = await Task.Run(() => Util.TaskExists());
            settingWeekly = true;
            chkWeekly.Checked = exists;
            settingWeekly = false;
        }

        async void UpdateSysInfo()
        {
            sysInfo.Text = await Task.Run(() =>
            {
                var d = new DriveInfo(Util.SystemDrive);
                Native.MEMORYSTATUSEX m = Util.Memory();
                int startup = 0;
                try { startup = StartupManager.Load().Count(x => x.Enabled); } catch { }
                return string.Format("Drive {0}  {1} free of {2}     ·     Memory {3}% in use     ·     {4} startup programs enabled",
                    d.Name.TrimEnd('\\'), Util.Size(d.AvailableFreeSpace), Util.Size(d.TotalSize), m.dwMemoryLoad, startup);
            });
        }

        void ToggleWeekly(bool on)
        {
            string err = Util.SetWeeklyTask(on);
            if (err == null) return;
            Info("Could not change the schedule: " + err);
            settingWeekly = true;
            chkWeekly.Checked = !on;
            settingWeekly = false;
        }

        async void RunOneClick()
        {
            if (cleaning) return;
            cleaning = true;
            oneClickBtn.Enabled = analyzeBtn.Enabled = cleanBtn.Enabled = false;
            oneClickBtn.Text = "Working…";
            healthLog.Clear();
            healthBar.Value = 0;
            var items = cleanItems.Where(i => i.Enabled).ToList();
            var tw = tweaks.Where(t => t.Enabled).ToList();
            bool restore = chkRestore.Checked;
            IProgress<string> log = new Progress<string>(s => Log(healthLog, s));
            IProgress<int> pct = new Progress<int>(v => healthBar.Value = Math.Max(0, Math.Min(100, v)));
            OneClickResult r = null;
            try { r = await Task.Run(() => OneClick.Run(items, tw, restore, log.Report, pct.Report)); }
            catch (Exception ex) { Log(healthLog, "Error: " + ex.Message); }
            if (r != null)
            {
                statValue[0].Text = Util.Size(Math.Max(r.Bytes, r.DiskFreed));
                statValue[1].Text = r.Files.ToString("N0");
                statValue[2].Text = Util.Size(r.RamFreed);
                statValue[3].Text = r.Tweaks.ToString();
                healthBar.Value = 100;
            }
            oneClickBtn.Text = "Clean & Optimize";
            oneClickBtn.Enabled = analyzeBtn.Enabled = cleanBtn.Enabled = true;
            cleaning = false;
            UpdateSysInfo();
            if (nav[3].Shown) RefreshTweakStatus();
        }

        // ───────── Custom Clean ─────────
        ListView cleanList;
        FlatButton analyzeBtn, cleanBtn;
        Label cleanSummary;
        ProgressBar cleanBar;

        Control BuildCustomClean()
        {
            cleanList = NewList(true, false, "Item", 290, "Files", 90, "Size", 100, "Details", 330);
            var groups = new Dictionary<string, ListViewGroup>();
            foreach (CleanItem it in cleanItems)
            {
                ListViewGroup g;
                if (!groups.TryGetValue(it.Group, out g))
                {
                    g = new ListViewGroup(it.Group, it.Group);
                    groups.Add(it.Group, g);
                    cleanList.Groups.Add(g);
                }
                var li = new ListViewItem(it.Name, g) { Tag = it, Checked = it.Enabled, UseItemStyleForSubItems = false };
                li.SubItems.Add("");
                li.SubItems.Add("");
                li.SubItems.Add(it.Note).ForeColor = Theme.Muted;
                cleanList.Items.Add(li);
            }
            cleanList.ItemChecked += (s, e) => ((CleanItem)e.Item.Tag).Enabled = e.Item.Checked;

            analyzeBtn = new FlatButton("Analyze", true);
            analyzeBtn.Click += delegate { AnalyzeOrClean(false); };
            cleanBtn = new FlatButton("Run Cleaner", false);
            cleanBtn.Click += delegate { AnalyzeOrClean(true); };
            var recommended = new FlatButton("Recommended", false);
            recommended.Click += delegate { SetChecks(cleanList, li => ((CleanItem)li.Tag).Default); };
            var all = new FlatButton("Check all", false);
            all.Click += delegate { SetChecks(cleanList, li => true); };
            var none = new FlatButton("Uncheck all", false);
            none.Click += delegate { SetChecks(cleanList, li => false); };
            cleanSummary = NewLabel("Checked items are also cleaned by the one-click button on the Clean & Optimize page.", 30);
            cleanBar = new ProgressBar { Height = S(8) };
            return Page("Custom Clean", "Choose exactly what to clean. Analyze first to see how much space each item takes.",
                new Control[] { Toolbar(analyzeBtn, cleanBtn, recommended, all, none), Spacer(14) },
                Card(cleanList, 1), Spacer(10), cleanBar, cleanSummary);
        }

        async void AnalyzeOrClean(bool clean)
        {
            if (cleaning) return;
            var rows = cleanList.CheckedItems.Cast<ListViewItem>().ToList();
            if (rows.Count == 0) { Info("Tick at least one item first."); return; }
            if (clean && !Confirm("Permanently delete the files for the " + rows.Count + " checked items?", "Run Cleaner")) return;
            cleaning = true;
            analyzeBtn.Enabled = cleanBtn.Enabled = oneClickBtn.Enabled = false;
            foreach (ListViewItem li in rows) { li.SubItems[1].Text = "…"; li.SubItems[2].Text = ""; }
            cleanBar.Maximum = rows.Count;
            cleanBar.Value = 0;
            cleanSummary.Text = clean ? "Cleaning…" : "Analyzing…";
            var total = new CleanStats();
            IProgress<Tuple<ListViewItem, CleanStats>> progress = new Progress<Tuple<ListViewItem, CleanStats>>(t =>
            {
                ShowStats(t.Item1, t.Item2, clean);
                cleanBar.Value = Math.Min(cleanBar.Maximum, cleanBar.Value + 1);
            });
            var work = rows.Select(li => Tuple.Create(li, (CleanItem)li.Tag)).ToList();
            await Task.Run(() =>
            {
                foreach (var w in work)
                {
                    CleanStats s;
                    try { s = clean ? CleanEngine.Clean(w.Item2) : CleanEngine.Analyze(w.Item2); }
                    catch (Exception ex) { s = new CleanStats { Failed = 1, Message = ex.Message }; }
                    total.Add(s);
                    progress.Report(Tuple.Create(w.Item1, s));
                }
            });
            cleanSummary.Text = clean
                ? "Done. Removed " + total.Files.ToString("N0") + " files and freed " + Util.Size(total.Bytes) + "."
                : "Found " + total.Files.ToString("N0") + " files taking " + Util.Size(total.Bytes) + ". Press Run Cleaner to remove them.";
            analyzeBtn.Enabled = cleanBtn.Enabled = oneClickBtn.Enabled = true;
            cleaning = false;
            if (clean) UpdateSysInfo();
        }

        static void ShowStats(ListViewItem li, CleanStats s, bool cleaned)
        {
            li.SubItems[1].Text = s.Bytes < 0 && s.Files == 0 ? "—" : s.Files.ToString("N0");
            li.SubItems[2].Text = s.Bytes < 0 ? (cleaned ? "Done" : "—") : Util.Size(s.Bytes);
            string note = ((CleanItem)li.Tag).Note;
            if (cleaned) note = s.Failed > 0 ? s.Failed.ToString("N0") + " files in use, skipped" : "Cleaned";
            if (s.Message != null) note = s.Message;
            li.SubItems[3].Text = note;
        }

        // ───────── Performance ─────────
        ListView tweakList;
        FlatButton applyBtn, undoBtn;
        Label perfSummary;

        Control BuildPerformance()
        {
            tweakList = NewList(true, false, "Optimization", 290, "Status", 130, "What it does", 580);
            foreach (Tweak t in tweaks)
            {
                var li = new ListViewItem(t.Name) { Tag = t, Checked = t.Enabled, UseItemStyleForSubItems = false };
                li.SubItems.Add("…");
                li.SubItems.Add(t.Description).ForeColor = Theme.Muted;
                tweakList.Items.Add(li);
            }
            tweakList.ItemChecked += (s, e) => ((Tweak)e.Item.Tag).Enabled = e.Item.Checked;

            applyBtn = new FlatButton("Apply checked", true);
            applyBtn.Click += delegate { ApplyTweaks(false); };
            undoBtn = new FlatButton("Undo checked", false);
            undoBtn.Click += delegate { ApplyTweaks(true); };
            var recommended = new FlatButton("Recommended", false);
            recommended.Click += delegate { SetChecks(tweakList, li => ((Tweak)li.Tag).Default); };
            var refresh = new FlatButton("Refresh", false);
            refresh.Click += delegate { RefreshTweakStatus(); };
            perfSummary = NewLabel("Checked optimizations also run with the one-click button. Some take effect after you sign out.", 30);
            return Page("Performance Optimizer", "Speed-ups for Windows. Everything except the one-time actions can be undone.",
                new Control[] { Toolbar(applyBtn, undoBtn, recommended, refresh), Spacer(14) },
                Card(tweakList, 1), Spacer(8), perfSummary);
        }

        async void RefreshTweakStatus()
        {
            var rows = tweakList.Items.Cast<ListViewItem>().ToList();
            var list = rows.Select(li => (Tweak)li.Tag).ToList();
            List<int> states = await Task.Run(() => list.Select(t =>
            {
                if (t.IsAction) return 2;
                try { return t.IsApplied() ? 1 : 0; } catch { return 0; }
            }).ToList());
            for (int i = 0; i < rows.Count; i++)
            {
                ListViewItem.ListViewSubItem sub = rows[i].SubItems[1];
                sub.Text = states[i] == 2 ? "One-time action" : states[i] == 1 ? "✓ Applied" : "Not applied";
                sub.ForeColor = states[i] == 1 ? Theme.Good : Theme.Muted;
            }
        }

        async void ApplyTweaks(bool undo)
        {
            var list = tweakList.CheckedItems.Cast<ListViewItem>().Select(li => (Tweak)li.Tag).Where(t => !undo || !t.IsAction).ToList();
            if (list.Count == 0) { Info(undo ? "Tick the optimizations you want to undo." : "Tick at least one optimization."); return; }
            applyBtn.Enabled = undoBtn.Enabled = false;
            perfSummary.Text = undo ? "Undoing…" : "Applying…";
            List<string> messages = await Task.Run(() => list.Select(t =>
            {
                try { return "• " + (undo ? t.Revert() : t.Apply()); }
                catch (Exception ex) { return "• " + t.Name + ": failed (" + ex.Message + ")"; }
            }).ToList());
            applyBtn.Enabled = undoBtn.Enabled = true;
            perfSummary.Text = "Done. Some changes take effect after you sign out.";
            RefreshTweakStatus();
            Info(string.Join(Environment.NewLine, messages));
        }

        // ───────── Startup Manager ─────────
        ListView startList;
        Label startSummary;

        Control BuildStartup()
        {
            startList = NewList(false, true, "Program", 230, "Status", 90, "Publisher", 190, "Location", 210, "Command", 480);
            var disable = new FlatButton("Disable", true);
            disable.Click += delegate { StartupAction("disable"); };
            var enable = new FlatButton("Enable", false);
            enable.Click += delegate { StartupAction("enable"); };
            var delete = new FlatButton("Delete", false);
            delete.Click += delegate { StartupAction("delete"); };
            var open = new FlatButton("Open file location", false);
            open.Click += delegate { StartupAction("open"); };
            var refresh = new FlatButton("Refresh", false);
            refresh.Click += delegate { LoadStartup(); };
            startSummary = NewLabel("", 30);
            return Page("Startup Manager", "Programs that start with Windows slow down sign-in. Disabling one stops it starting automatically; it stays installed.",
                new Control[] { Toolbar(disable, enable, delete, open, refresh), Spacer(14) },
                Card(startList, 1), Spacer(8), startSummary);
        }

        async void LoadStartup()
        {
            startSummary.Text = "Loading…";
            List<StartupEntry> list = await Task.Run(() => StartupManager.Load());
            startList.BeginUpdate();
            startList.Items.Clear();
            foreach (StartupEntry e in list)
            {
                var li = new ListViewItem(e.Name) { Tag = e, UseItemStyleForSubItems = false };
                li.SubItems.Add(e.Enabled ? "Enabled" : "Disabled").ForeColor = e.Enabled ? Theme.Good : Theme.Muted;
                li.SubItems.Add(e.Publisher);
                li.SubItems.Add(e.Location);
                li.SubItems.Add(e.Command);
                startList.Items.Add(li);
            }
            startList.EndUpdate();
            startSummary.Text = list.Count + " startup programs, " + list.Count(x => x.Enabled) + " enabled. Select one or more, then choose an action.";
        }

        void StartupAction(string action)
        {
            var selected = startList.SelectedItems.Cast<ListViewItem>().Select(li => (StartupEntry)li.Tag).ToList();
            if (selected.Count == 0) { Info("Select a program in the list first."); return; }
            if (action == "delete" && !Confirm("Remove " + selected.Count + " startup entries? The programs stay installed but will no longer start with Windows. This can't be undone here; use Disable if you might want them back.", "Delete startup entries")) return;
            var errors = new List<string>();
            foreach (StartupEntry e in selected)
            {
                try
                {
                    if (action == "disable") StartupManager.SetEnabled(e, false);
                    else if (action == "enable") StartupManager.SetEnabled(e, true);
                    else if (action == "delete") StartupManager.Delete(e);
                    else Util.OpenLocation(Util.ExePath(e.Command));
                }
                catch (Exception ex) { errors.Add(e.Name + ": " + ex.Message); }
            }
            if (errors.Count > 0) Info(string.Join(Environment.NewLine, errors));
            if (action != "open") { LoadStartup(); UpdateSysInfo(); }
        }

        // ───────── Uninstaller ─────────
        ListView progList;
        TextBox progSearch;
        Label progSummary;
        List<InstalledProgram> programs = new List<InstalledProgram>();

        Control BuildUninstaller()
        {
            progList = NewList(false, true, "Program", 340, "Publisher", 210, "Version", 130, "Size", 90, "Installed", 100);
            progList.MultiSelect = false;
            progList.DoubleClick += delegate { UninstallSelected(); };
            progSearch = NewTextBox(260);
            progSearch.HandleCreated += delegate { Native.SendMessage(progSearch.Handle, 0x1501, (IntPtr)1, "Search programs"); };
            progSearch.TextChanged += delegate { FillPrograms(); };
            var uninstall = new FlatButton("Uninstall", true);
            uninstall.Click += delegate { UninstallSelected(); };
            var refresh = new FlatButton("Refresh", false);
            refresh.Click += delegate { LoadPrograms(); };
            progSummary = NewLabel("", 30);
            return Page("Uninstaller", "Remove programs you no longer use. Each program's own uninstaller runs, just like in Settings.",
                new Control[] { Toolbar(progSearch, uninstall, refresh), Spacer(14) },
                Card(progList, 1), Spacer(8), progSummary);
        }

        async void LoadPrograms()
        {
            progSummary.Text = "Loading…";
            programs = await Task.Run(() => ProgramList.Load());
            FillPrograms();
        }

        void FillPrograms()
        {
            string q = progSearch.Text.Trim();
            var shown = programs.Where(p => q.Length == 0 ||
                p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.Publisher.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            progList.BeginUpdate();
            progList.ListViewItemSorter = null;
            progList.Items.Clear();
            foreach (InstalledProgram p in shown)
            {
                var li = new ListViewItem(p.Name) { Tag = p };
                li.SubItems.Add(p.Publisher);
                li.SubItems.Add(p.Version);
                li.SubItems.Add(p.SizeBytes > 0 ? Util.Size(p.SizeBytes) : "").Tag = p.SizeBytes;
                li.SubItems.Add(p.InstallDate);
                progList.Items.Add(li);
            }
            progList.EndUpdate();
            progSummary.Text = shown.Count + " programs" + (q.Length > 0 ? " match" : " installed") + ", " +
                               Util.Size(shown.Sum(p => p.SizeBytes)) + " in total. Double-click a program to uninstall it.";
        }

        async void UninstallSelected()
        {
            if (progList.SelectedItems.Count == 0) { Info("Select a program in the list first."); return; }
            var p = (InstalledProgram)progList.SelectedItems[0].Tag;
            if (!Confirm("Uninstall " + p.Name + "?\n\nIts own uninstaller will open; follow its steps.", "Uninstall")) return;
            progSummary.Text = "Waiting for the " + p.Name + " uninstaller to finish…";
            try { await Task.Run(() => ProgramList.Uninstall(p)); }
            catch (Exception ex) { Info("Could not start the uninstaller: " + ex.Message); }
            LoadPrograms();
        }

        // ───────── Software Updater ─────────
        ListView updList;
        TextBox updLog;
        FlatButton updCheck, updSelected, updAll;

        Control BuildUpdater()
        {
            updList = NewList(true, true, "Name", 270, "Id", 250, "Installed", 120, "Available", 120, "Source", 80);
            updCheck = new FlatButton("Check for updates", true);
            updCheck.Click += delegate { CheckUpdates(); };
            updSelected = new FlatButton("Update checked", false);
            updSelected.Click += delegate { RunUpdates(false); };
            updAll = new FlatButton("Update all", false);
            updAll.Click += delegate { RunUpdates(true); };
            updLog = NewLog();
            updLog.Text = "Uses Windows Package Manager (winget) to find and install newer versions of your programs." + Environment.NewLine;
            Control logCard = Card(updLog, 10);
            logCard.Height = S(170);
            return Page("Software Updater", "Keep programs up to date. Updates come from each publisher through winget.",
                new Control[] { Toolbar(updCheck, updSelected, updAll), Spacer(14) },
                Card(updList, 1), Spacer(12), logCard);
        }

        void SetUpdatesBusy(bool busy) { updCheck.Enabled = updSelected.Enabled = updAll.Enabled = !busy; }

        async void CheckUpdates()
        {
            SetUpdatesBusy(true);
            updList.Items.Clear();
            Log(updLog, "Checking for updates…");
            IProgress<string> p = new Progress<string>(s => Log(updLog, s));
            List<WingetPackage> list = null;
            try { list = await Task.Run(() => Winget.ListUpgrades(p.Report)); }
            catch (Exception ex) { Log(updLog, ex.Message); }
            if (list != null)
            {
                updList.BeginUpdate();
                foreach (WingetPackage w in list)
                {
                    var li = new ListViewItem(w.Name) { Tag = w, Checked = true };
                    li.SubItems.Add(w.Id);
                    li.SubItems.Add(w.Version);
                    li.SubItems.Add(w.Available);
                    li.SubItems.Add(w.Source);
                    updList.Items.Add(li);
                }
                updList.EndUpdate();
                Log(updLog, list.Count == 0 ? "No updates found." : list.Count + " update(s) available.");
            }
            SetUpdatesBusy(false);
        }

        async void RunUpdates(bool all)
        {
            var ids = updList.CheckedItems.Cast<ListViewItem>().Select(li => ((WingetPackage)li.Tag).Id).ToList();
            if (!all && ids.Count == 0) { Info("Press Check for updates, then tick the programs to update."); return; }
            SetUpdatesBusy(true);
            IProgress<string> p = new Progress<string>(s => Log(updLog, s));
            await Task.Run(() =>
            {
                if (all)
                {
                    p.Report("Updating everything…");
                    int code = Winget.UpgradeAll(p.Report);
                    p.Report(code == 0 ? "All updates installed." : "winget finished with code " + code + ". Some updates may need the program closed first.");
                    return;
                }
                foreach (string id in ids)
                {
                    p.Report("Updating " + id + "…");
                    int code = Winget.Upgrade(id, p.Report);
                    p.Report(code == 0 ? "  ✓ " + id + " updated" : "  ✗ " + id + " failed (code " + code + "). Close the program and try again.");
                }
            });
            SetUpdatesBusy(false);
            CheckUpdates();
        }

        // ───────── Driver Updater ─────────
        ListView drvList;
        TextBox drvLog;
        FlatButton drvScan, drvInstall;

        Control BuildDrivers()
        {
            drvList = NewList(true, true, "Driver", 430, "Type", 130, "Provider", 180, "Date", 100);
            drvScan = new FlatButton("Scan for driver updates", true);
            drvScan.Click += delegate { ScanDrivers(); };
            drvInstall = new FlatButton("Install checked", false);
            drvInstall.Click += delegate { InstallDrivers(); };
            var devices = new FlatButton("Device Manager", false);
            devices.Click += delegate { Process.Start("devmgmt.msc"); };
            drvLog = NewLog();
            drvLog.Text = "Finds newer drivers that hardware makers publish through Microsoft's Windows Update." + Environment.NewLine;
            Control logCard = Card(drvLog, 10);
            logCard.Height = S(150);
            return Page("Driver Updater", "Update drivers from Windows Update: signed and tested by Microsoft, no third-party downloads.",
                new Control[] { Toolbar(drvScan, drvInstall, devices), Spacer(14) },
                Card(drvList, 1), Spacer(12), logCard);
        }

        async void ScanDrivers()
        {
            drvScan.Enabled = drvInstall.Enabled = false;
            drvList.Items.Clear();
            Log(drvLog, "Searching Windows Update for driver updates. This can take a few minutes…");
            try
            {
                List<DriverUpdate> list = await Task.Run(() => DriverUpdater.Search());
                drvList.BeginUpdate();
                foreach (DriverUpdate d in list)
                {
                    var li = new ListViewItem(d.Title) { Tag = d, Checked = true };
                    li.SubItems.Add(d.Class);
                    li.SubItems.Add(d.Provider);
                    li.SubItems.Add(d.Date);
                    drvList.Items.Add(li);
                }
                drvList.EndUpdate();
                Log(drvLog, list.Count == 0 ? "Your drivers are up to date." : list.Count + " driver update(s) found.");
            }
            catch (Exception ex) { Log(drvLog, "Search failed: " + ex.Message); }
            drvScan.Enabled = drvInstall.Enabled = true;
        }

        async void InstallDrivers()
        {
            var list = drvList.CheckedItems.Cast<ListViewItem>().Select(li => (DriverUpdate)li.Tag).ToList();
            if (list.Count == 0) { Info("Scan first, then tick the drivers to install."); return; }
            drvScan.Enabled = drvInstall.Enabled = false;
            IProgress<string> p = new Progress<string>(s => Log(drvLog, s));
            try { await Task.Run(() => DriverUpdater.Install(list, p.Report)); }
            catch (Exception ex) { Log(drvLog, "Install failed: " + ex.Message); }
            drvScan.Enabled = drvInstall.Enabled = true;
        }

        // ───────── Duplicate Finder ─────────
        ListView dupList;
        TextBox dupFolder;
        ComboBox dupMin;
        FlatButton dupScan, dupSelect, dupDelete;
        Label dupSummary;
        ProgressBar dupBar;
        CancellationTokenSource dupCts;
        static readonly long[] MinSizes = { 1, 100L * 1024, 1024L * 1024, 10L * 1024 * 1024, 100L * 1024 * 1024 };
        const int MaxGroupsShown = 1500;

        Control BuildDuplicates()
        {
            dupFolder = NewTextBox(300);
            dupFolder.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var browse = new FlatButton("Browse…", false);
            browse.Click += delegate
            {
                using (var d = new FolderBrowserDialog { SelectedPath = dupFolder.Text })
                    if (d.ShowDialog(this) == DialogResult.OK) dupFolder.Text = d.SelectedPath;
            };
            dupMin = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(110), Font = Theme.Regular(10f), Margin = new Padding(0, S(6), S(8), 0) };
            dupMin.Items.AddRange(new object[] { "Any size", "100 KB +", "1 MB +", "10 MB +", "100 MB +" });
            dupMin.SelectedIndex = 2;
            dupScan = new FlatButton("Scan", true);
            dupScan.Click += delegate { ScanDuplicates(); };
            dupSelect = new FlatButton("Select extra copies", false);
            dupSelect.Click += delegate
            {
                foreach (ListViewGroup g in dupList.Groups)
                    for (int i = 0; i < g.Items.Count; i++) g.Items[i].Checked = i > 0;
            };
            dupDelete = new FlatButton("Delete checked", false);
            dupDelete.Click += delegate { DeleteDuplicates(); };
            dupList = NewList(true, false, "File", 260, "Folder", 460, "Size", 90, "Modified", 140);
            dupSummary = NewLabel("Hidden and system files are skipped. Deleted files go to the Recycle Bin.", 30);
            dupBar = new ProgressBar { Height = S(8) };
            return Page("Duplicate Finder", "Find identical files (compared by content, not just name) and send the extra copies to the Recycle Bin.",
                new Control[] { Toolbar(dupFolder, browse, dupMin, dupScan), Spacer(10), Toolbar(dupSelect, dupDelete), Spacer(14) },
                Card(dupList, 1), Spacer(10), dupBar, dupSummary);
        }

        async void ScanDuplicates()
        {
            if (dupCts != null) { dupCts.Cancel(); return; }
            string root = dupFolder.Text.Trim();
            if (!Directory.Exists(root)) { Info("That folder doesn't exist."); return; }
            long min = MinSizes[Math.Max(0, dupMin.SelectedIndex)];
            dupCts = new CancellationTokenSource();
            CancellationToken token = dupCts.Token;
            dupScan.Text = "Stop";
            dupSelect.Enabled = dupDelete.Enabled = false;
            dupBar.Style = ProgressBarStyle.Marquee;
            dupList.Items.Clear();
            dupList.Groups.Clear();
            dupSummary.Text = "Scanning…";
            IProgress<string> p = new Progress<string>(s => { if (dupCts != null) dupSummary.Text = s; });
            List<DupGroup> groups = null;
            try { groups = await Task.Run(() => DuplicateFinder.Find(root, min, p.Report, token)); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Info(ex.Message); }
            dupCts = null;
            dupScan.Text = "Scan";
            dupSelect.Enabled = dupDelete.Enabled = true;
            dupBar.Style = ProgressBarStyle.Blocks;
            if (groups == null) { dupSummary.Text = "Scan stopped."; return; }

            dupList.BeginUpdate();
            foreach (DupGroup g in groups.Take(MaxGroupsShown))
            {
                var lg = new ListViewGroup(g.Files.Count + " copies  ·  " + Util.Size(g.Size) + " each");
                dupList.Groups.Add(lg);
                foreach (FileInfo f in g.Files)
                {
                    var li = new ListViewItem(f.Name, lg) { Tag = f.FullName };
                    li.SubItems.Add(f.DirectoryName);
                    li.SubItems.Add(Util.Size(f.Length));
                    li.SubItems.Add(f.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                    dupList.Items.Add(li);
                }
            }
            dupList.EndUpdate();
            long wasted = groups.Sum(g => g.Size * (g.Files.Count - 1));
            dupSummary.Text = groups.Count == 0 ? "No duplicates found."
                : groups.Count.ToString("N0") + " sets of duplicates. Removing the extra copies would free " + Util.Size(wasted) + "." +
                  (groups.Count > MaxGroupsShown ? " Showing the " + MaxGroupsShown.ToString("N0") + " largest." : "");
        }

        void DeleteDuplicates()
        {
            var rows = dupList.CheckedItems.Cast<ListViewItem>().ToList();
            if (rows.Count == 0) { Info("Tick the files to delete, or press Select extra copies."); return; }
            foreach (ListViewGroup g in dupList.Groups)
            {
                if (g.Items.Count > 0 && g.Items.Cast<ListViewItem>().All(li => li.Checked))
                {
                    Info("Every copy in \"" + g.Header + "\" is ticked. Leave at least one copy unticked.");
                    return;
                }
            }
            if (!Confirm("Move " + rows.Count + " files to the Recycle Bin?", "Delete duplicates")) return;
            Cursor = Cursors.WaitCursor;
            int failed = 0;
            foreach (ListViewItem li in rows)
            {
                try
                {
                    FileSystem.DeleteFile((string)li.Tag, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    li.Remove();
                }
                catch { failed++; }
            }
            Cursor = Cursors.Default;
            dupSummary.Text = "Moved " + (rows.Count - failed) + " files to the Recycle Bin" + (failed > 0 ? "; " + failed + " could not be moved." : ".");
        }

        // ───────── Phone Cleaner (Android over ADB) ─────────
        FlatButton phoneBtn;
        CheckBox chkPhoneRestart, chkPhoneWifi;
        TextBox phoneLog;
        Label phoneInfo;
        readonly Label[] phoneStat = new Label[3];

        Control BuildPhone()
        {
            phoneBtn = BigButton("Clean Phone");
            phoneBtn.Click += delegate { RunPhoneClean(); };
            chkPhoneRestart = NewCheck("Restart the phone afterwards", Settings.GetBool("phoneRestart", false));
            chkPhoneRestart.CheckedChanged += delegate { Settings.SetBool("phoneRestart", chkPhoneRestart.Checked); };
            chkPhoneWifi = NewCheck("Allow cleaning over Wi-Fi next time (no cable)", Settings.GetBool("phoneWifi", true));
            chkPhoneWifi.CheckedChanged += delegate { Settings.SetBool("phoneWifi", chkPhoneWifi.Checked); };
            phoneInfo = NewLabel("", 40);
            phoneLog = NewLog();
            phoneLog.Text = "Press Clean Phone to clear app caches and close background apps on your Android phone." + Environment.NewLine +
                            "The first time, connect the phone with a USB cable and turn on USB debugging (Developer options)." + Environment.NewLine +
                            "Nothing is uninstalled, so it is safe to run as often as you like." + Environment.NewLine;
            return Page("Phone Cleaner", "One click cleans an Android phone connected by USB or on the same Wi-Fi.",
                new Control[] { phoneInfo, Spacer(12), ActionRow(phoneBtn, chkPhoneRestart, chkPhoneWifi), Spacer(18),
                                StatRow(phoneStat, "Cache cleared", "RAM freed", "Storage free"), Spacer(16) },
                Card(phoneLog, 12));
        }

        async void UpdatePhoneInfo()
        {
            if (PhoneCleaner.Adb == null) { phoneInfo.Text = PhoneCleaner.MissingAdbMessage; return; }
            phoneInfo.Text = "Looking for a phone…";
            phoneInfo.Text = await Task.Run(() => PhoneCleaner.Describe());
        }

        async void RunPhoneClean()
        {
            if (PhoneCleaner.Adb == null) { Info(PhoneCleaner.MissingAdbMessage); return; }
            phoneBtn.Enabled = false;
            phoneBtn.Text = "Cleaning…";
            phoneLog.Clear();
            bool restart = chkPhoneRestart.Checked, wifi = chkPhoneWifi.Checked;
            IProgress<string> log = new Progress<string>(s => Log(phoneLog, s));
            PhoneResult r = null;
            try { r = await Task.Run(() => PhoneCleaner.Clean(restart, wifi, log.Report)); }
            catch (Exception ex) { Log(phoneLog, "Error: " + ex.Message); }
            if (r != null)
            {
                phoneStat[0].Text = Util.Size(r.CacheFreed);
                phoneStat[1].Text = Util.Size(r.RamFreed);
                phoneStat[2].Text = Util.Size(r.StorageFree);
            }
            phoneBtn.Text = "Clean Phone";
            phoneBtn.Enabled = true;
            if (!restart) UpdatePhoneInfo();
        }
    }
}
