using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SmoothRig
{
    internal class DiskFileEntry
    {
        public string Name;
        public string FullPath;
        public string Directory;
        public long SizeBytes;
    }

    internal class DiskFolderEntry
    {
        public string Name;
        public string FullPath;
        public long SizeBytes;
        public long FileCount;
    }

    internal class DiskSpaceResult
    {
        public string RootPath;
        public long TotalBytes;
        public long TotalFiles;
        public int SkippedFolders;
        public List<DiskFileEntry> LargestFiles;
        public List<DiskFolderEntry> LargestFolders;
    }

    internal static class DiskSpaceAnalyzer
    {
        const int MaxFiles = 200;
        const int MaxFolders = 200;
        const int PruneAt = 2000;

        struct Frame
        {
            public DirectoryInfo Dir;
            public int TopFolderIndex;
        }

        internal static DiskSpaceResult Scan(string root, Action<string> status, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                throw new DirectoryNotFoundException("That folder or drive does not exist.");

            var rootInfo = new DirectoryInfo(root);
            var topFolders = new List<DiskFolderEntry>();
            var topFiles = new List<DiskFileEntry>(PruneAt + 16);
            long minTopSize = 0;
            long totalBytes = 0;
            long totalFiles = 0;
            int skippedFolders = 0;

            var stack = new Stack<Frame>();
            stack.Push(new Frame { Dir = rootInfo, TopFolderIndex = -1 });

            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                Frame cur = stack.Pop();
                DirectoryInfo d = cur.Dir;

                bool unreadable = false;
                FileInfo[] files;
                DirectoryInfo[] dirs;
                try { files = d.GetFiles(); }
                catch { files = new FileInfo[0]; unreadable = true; }

                try { dirs = d.GetDirectories(); }
                catch { dirs = new DirectoryInfo[0]; unreadable = true; }

                if (unreadable) skippedFolders++;

                for (int i = 0; i < files.Length; i++)
                {
                    FileInfo f = files[i];
                    long len;
                    try { len = f.Length; }
                    catch { continue; }

                    totalBytes += len;
                    totalFiles++;

                    if (cur.TopFolderIndex >= 0)
                    {
                        DiskFolderEntry folder = topFolders[cur.TopFolderIndex];
                        folder.SizeBytes += len;
                        folder.FileCount++;
                    }

                    if (len > minTopSize || topFiles.Count < MaxFiles)
                    {
                        topFiles.Add(new DiskFileEntry
                        {
                            Name = f.Name,
                            FullPath = f.FullName,
                            Directory = f.DirectoryName ?? "",
                            SizeBytes = len
                        });
                        if (topFiles.Count >= PruneAt)
                        {
                            SortFiles(topFiles);
                            topFiles.RemoveRange(MaxFiles, topFiles.Count - MaxFiles);
                            minTopSize = topFiles[MaxFiles - 1].SizeBytes;
                        }
                    }

                    if (status != null && totalFiles % 1000 == 0)
                        status("Scanning\u2026 " + totalFiles.ToString("N0") + " files (" + Util.Size(totalBytes) + ")");
                }

                for (int i = 0; i < dirs.Length; i++)
                {
                    DirectoryInfo sub = dirs[i];
                    try
                    {
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    }
                    catch
                    {
                        skippedFolders++;
                        continue;
                    }

                    int idx = cur.TopFolderIndex;
                    if (idx < 0)
                    {
                        idx = topFolders.Count;
                        topFolders.Add(new DiskFolderEntry
                        {
                            Name = sub.Name,
                            FullPath = sub.FullName,
                            SizeBytes = 0,
                            FileCount = 0
                        });
                    }
                    stack.Push(new Frame { Dir = sub, TopFolderIndex = idx });
                }
            }

            SortFiles(topFiles);
            if (topFiles.Count > MaxFiles) topFiles.RemoveRange(MaxFiles, topFiles.Count - MaxFiles);

            SortFolders(topFolders);
            if (topFolders.Count > MaxFolders) topFolders.RemoveRange(MaxFolders, topFolders.Count - MaxFolders);

            return new DiskSpaceResult
            {
                RootPath = rootInfo.FullName,
                TotalBytes = totalBytes,
                TotalFiles = totalFiles,
                SkippedFolders = skippedFolders,
                LargestFiles = topFiles,
                LargestFolders = topFolders
            };
        }

        static void SortFiles(List<DiskFileEntry> files)
        {
            files.Sort(delegate(DiskFileEntry a, DiskFileEntry b)
            {
                int cmp = b.SizeBytes.CompareTo(a.SizeBytes);
                return cmp != 0 ? cmp : string.Compare(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase);
            });
        }

        static void SortFolders(List<DiskFolderEntry> folders)
        {
            folders.Sort(delegate(DiskFolderEntry a, DiskFolderEntry b)
            {
                int cmp = b.SizeBytes.CompareTo(a.SizeBytes);
                return cmp != 0 ? cmp : string.Compare(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase);
            });
        }
    }
}
