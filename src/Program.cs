using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SmoothRig
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // /auto = scheduled weekly clean: no window, cleans the ticked items, writes a log.
            if (args.Any(a => a.Equals("/auto", StringComparison.OrdinalIgnoreCase))) { AutoClean(); return; }

            int page = 1;
            int i = Array.FindIndex(args, a => a.Equals("/page", StringComparison.OrdinalIgnoreCase));
            if (i >= 0 && i + 1 < args.Length) int.TryParse(args[i + 1], out page);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(page));
        }

        static void AutoClean()
        {
            var enabled = CleanCatalog.Build().Where(x => x.Enabled).ToList();
            var items = enabled.Where(x => !x.SkipInAuto).ToList();
            var skipped = enabled.Where(x => x.SkipInAuto).ToList();
            Directory.CreateDirectory(Settings.Dir);
            using (var w = new StreamWriter(Path.Combine(Settings.Dir, "last-auto-clean.log"), false))
            {
                w.WriteLine(App.Name + " automatic clean, " + DateTime.Now);
                foreach (CleanItem s in skipped)
                    w.WriteLine("  - " + s.Group + " › " + s.Name + ": left alone (skipped in automatic clean)");
                OneClick.Run(items, new List<Tweak>(), false, w.WriteLine, null);
            }
        }
    }
}
