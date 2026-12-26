using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SmoothRig
{
    // Folders the cleaner must never empty as a whole, e.g. when %TEMP% points at a drive or the profile folder.
    public static class SafePaths
    {
        static readonly Regex UserFolder = new Regex(
            @"^[A-Za-z]:\\Users(\\[^\\]+(\\AppData(\\(Local|Roaming|LocalLow))?|\\(Desktop|Documents|Downloads|Pictures|Music|Videos|OneDrive|Favorites))?)?$",
            RegexOptions.IgnoreCase);

        public static bool IsSafeTarget(string path)
        {
            return IsSafeTarget(path, DefaultProtected());
        }

        public static bool IsSafeTarget(string path, IEnumerable<string> protectedDirs)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string p = path.Trim().Replace('/', '\\');
            if (!Regex.IsMatch(p, @"^([A-Za-z]:\\|\\\\[^\\]+\\[^\\]+)")) return false;   // absolute paths only
            if (Regex.IsMatch(p, @"\\\.\.?(\\|$)") || p.IndexOfAny(new[] { '*', '?' }) >= 0) return false;
            p = p.TrimEnd('\\');
            if (Regex.IsMatch(p, @"^[A-Za-z]:$") || Regex.IsMatch(p, @"^\\\\[^\\]+\\[^\\]+$")) return false;   // drive or share root
            if (UserFolder.IsMatch(p)) return false;
            foreach (string d in protectedDirs)
                if (!string.IsNullOrEmpty(d) && string.Equals(p, d.Trim().Replace('/', '\\').TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        static IEnumerable<string> DefaultProtected()
        {
            var list = new List<string>();
            foreach (Environment.SpecialFolder f in new[]
            {
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86,
                Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonProgramFiles,
                Environment.SpecialFolder.CommonProgramFilesX86, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.Desktop,
                Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.CommonDesktopDirectory,
                Environment.SpecialFolder.CommonDocuments, Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu
            })
            {
                try { list.Add(Environment.GetFolderPath(f)); } catch { }
            }
            list.Add(Environment.GetEnvironmentVariable("PUBLIC"));
            return list.Where(d => !string.IsNullOrEmpty(d)).ToList();
        }
    }
}
