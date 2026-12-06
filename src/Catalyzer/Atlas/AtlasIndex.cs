using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Catalyzer.Atlas
{
    /// <summary>One of Me's homes: Codex (ideas, notes, lists), The Lab, The Warehouse, the code on this PC.</summary>
    public sealed class AtlasHome
    {
        public string Name = "", Group = "", Path = "";
        /// <summary>Names only (no file text is read for search): the code folders and anything huge.</summary>
        public bool NamesOnly;
    }

    public sealed class AtlasFile
    {
        public string Path = "", Name = "", Home = "", Group = "";
        public long Size;
        public DateTime Modified;
        /// <summary>Only in OneDrive (not downloaded): never opened by Atlas (opening it would download it).</summary>
        public bool CloudOnly;
        public bool NamesOnly;
        public string Ext => System.IO.Path.GetExtension(Path).ToLowerInvariant();
    }

    public sealed class AtlasHit
    {
        public AtlasFile File;
        public bool InName;
        /// <summary>The line around the first text match ("…" trimmed), or null for a name hit.</summary>
        public string Snippet;
    }

    public sealed class HomeHealth
    {
        public string Name = "", Group = "", Path = "";
        public bool Exists;
        public int Files, CloudFiles;
        public long Bytes, CloudBytes;
        public DateTime Newest;
        /// <summary>The newest backup zip in its ⧌ Backups folder (Codex homes), or null.</summary>
        public DateTime? LastBackup;
        public long LocalBytes => Bytes - CloudBytes;
    }

    public sealed class DupGroup { public long Size; public List<AtlasFile> Files = new List<AtlasFile>(); public long Wasted => Size * (Files.Count - 1); }

    /// <summary>
    /// Atlas, the front end to Me: one index of every home's files (names, sizes, dates, cloud or local), and from it
    /// FIND ANYTHING (names, plus the text inside notes and lists), BROWSE and STORAGE HEALTH (sizes, what's only in the
    /// cloud, newest backups, possible duplicates). Pure file work, no UI. It never reads a cloud-only file (that would
    /// make OneDrive download it), never follows links, and skips build output and git internals.
    /// </summary>
    public static class AtlasIndex
    {
        private static readonly HashSet<string> SkipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".git", ".vs", "bin", "obj", "node_modules", "packages", "_devSpace", ".gradle", "build", ".idea" };
        private static readonly HashSet<string> TextExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".md", ".txt", ".csv" };
        public const long TextLimit = 2L << 20;   // text search reads files up to 2 MB

        public static bool IsCloudOnly(FileAttributes a) =>
            (a & (FileAttributes)0x400000) != 0 /* RECALL_ON_DATA_ACCESS */ || (a & (FileAttributes)0x40000) != 0 /* RECALL_ON_OPEN */ || (a & FileAttributes.Offline) != 0;

        /// <summary>Every file in every home (up to <paramref name="max"/>).</summary>
        public static List<AtlasFile> Scan(IEnumerable<AtlasHome> homes, CancellationToken ct = default, int max = 400000)
        {
            var list = new List<AtlasFile>();
            var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System, RecurseSubdirectories = false, ReturnSpecialDirectories = false };
            foreach (var h in homes.Where(h => !string.IsNullOrEmpty(h.Path) && Directory.Exists(h.Path)))
            {
                var stack = new Stack<string>(); stack.Push(h.Path);
                while (stack.Count > 0 && list.Count < max)
                {
                    ct.ThrowIfCancellationRequested();
                    var dir = stack.Pop();
                    try
                    {
                        foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", opts))
                        {
                            if (e is DirectoryInfo d) { if (!SkipDirs.Contains(d.Name)) stack.Push(d.FullName); continue; }
                            if (e is not FileInfo f) continue;
                            list.Add(new AtlasFile { Path = f.FullName, Name = f.Name, Home = h.Name, Group = h.Group, Size = f.Length, Modified = f.LastWriteTime, CloudOnly = IsCloudOnly(f.Attributes), NamesOnly = h.NamesOnly });
                            if (list.Count >= max) break;
                        }
                    }
                    catch (Exception) { }
                }
            }
            return list;
        }

        /// <summary>
        /// FIND ANYTHING: every word must match. Name hits first (newest first), then text hits inside .md / .txt / .csv
        /// (not cloud-only, not names-only homes, up to 2 MB) with the line around the first match.
        /// </summary>
        public static List<AtlasHit> Find(IReadOnlyList<AtlasFile> files, string query, int max = 200, CancellationToken ct = default)
        {
            var words = (query ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim()).Where(w => w.Length > 0).ToArray();
            var hits = new List<AtlasHit>();
            if (words.Length == 0) return hits;
            bool All(string s) => words.All(w => s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            foreach (var f in files.Where(f => All(f.Name)).OrderByDescending(f => f.Modified))
            {
                hits.Add(new AtlasHit { File = f, InName = true });
                if (hits.Count >= max) return hits;
            }
            var named = new HashSet<string>(hits.Select(h => h.File.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var f in files.Where(f => !f.NamesOnly && !f.CloudOnly && f.Size <= TextLimit && TextExt.Contains(f.Ext) && !named.Contains(f.Path)).OrderByDescending(f => f.Modified))
            {
                ct.ThrowIfCancellationRequested();
                string text;
                try { text = File.ReadAllText(f.Path); } catch { continue; }
                if (!All(text)) continue;
                hits.Add(new AtlasHit { File = f, Snippet = Snippet(text, words[0]) });
                if (hits.Count >= max) break;
            }
            return hits;
        }

        /// <summary>The line around the first match, trimmed to about 140 characters.</summary>
        public static string Snippet(string text, string word)
        {
            int i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            int a = text.LastIndexOf('\n', Math.Max(0, i - 1)) + 1, b = text.IndexOf('\n', i); if (b < 0) b = text.Length;
            var line = text.Substring(a, b - a).Trim();
            int at = line.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (line.Length > 140) { int s = Math.Max(0, at - 50); line = (s > 0 ? "…" : "") + line.Substring(s, Math.Min(140, line.Length - s)).Trim() + (s + 140 < line.Length ? "…" : ""); }
            return line;
        }

        /// <summary>STORAGE HEALTH per home: files, bytes, how much is only in the cloud, the newest change, the newest backup.</summary>
        public static List<HomeHealth> Health(IReadOnlyList<AtlasFile> files, IEnumerable<AtlasHome> homes)
        {
            var by = files.GroupBy(f => f.Home).ToDictionary(g => g.Key, g => g.ToList());
            var list = new List<HomeHealth>();
            foreach (var h in homes)
            {
                var hh = new HomeHealth { Name = h.Name, Group = h.Group, Path = h.Path, Exists = !string.IsNullOrEmpty(h.Path) && Directory.Exists(h.Path) };
                if (by.TryGetValue(h.Name, out var fs))
                {
                    hh.Files = fs.Count; hh.Bytes = fs.Sum(f => f.Size);
                    hh.CloudFiles = fs.Count(f => f.CloudOnly); hh.CloudBytes = fs.Where(f => f.CloudOnly).Sum(f => f.Size);
                    hh.Newest = fs.Count > 0 ? fs.Max(f => f.Modified) : DateTime.MinValue;
                    var zips = fs.Where(f => f.Ext == ".zip" && IsBackupDir(System.IO.Path.GetDirectoryName(f.Path))).ToList();
                    if (zips.Count > 0) hh.LastBackup = zips.Max(f => f.Modified);
                }
                list.Add(hh);
            }
            return list;
        }

        private static bool IsBackupDir(string dir)
        {
            var n = System.IO.Path.GetFileName(dir ?? "");
            return n.EndsWith(" Backups", StringComparison.OrdinalIgnoreCase) || n.Equals("Backups", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// POSSIBLE DUPLICATES: files on this PC (never cloud-only) of at least <paramref name="minSize"/> with the same
        /// size, confirmed by a fingerprint of their first and last 64 KB (fast on big media). Biggest waste first.
        /// Files inside backup folders, history files and app data are left out (copies there are on purpose).
        /// </summary>
        public static List<DupGroup> Duplicates(IReadOnlyList<AtlasFile> files, long minSize = 1L << 20, int maxGroups = 60, CancellationToken ct = default)
        {
            var groups = new List<DupGroup>();
            var cands = files.Where(f => !f.CloudOnly && f.Size >= minSize && !OnPurpose(f.Path)).GroupBy(f => f.Size).Where(g => g.Count() > 1);
            foreach (var g in cands.OrderByDescending(g => g.Key * (g.Count() - 1)))
            {
                ct.ThrowIfCancellationRequested();
                foreach (var same in g.GroupBy(f => Fingerprint(f.Path)).Where(x => x.Key != null && x.Count() > 1))
                {
                    groups.Add(new DupGroup { Size = g.Key, Files = same.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList() });
                    if (groups.Count >= maxGroups) return groups;
                }
            }
            return groups.OrderByDescending(x => x.Wasted).ToList();
        }

        private static bool OnPurpose(string path)
        {
            foreach (var part in path.Split(System.IO.Path.DirectorySeparatorChar))
                if (part == "_Catalyzer" || part.EndsWith(" Backups", StringComparison.OrdinalIgnoreCase) || part.StartsWith("⧌") || part.StartsWith("⌬") && part.Contains("Catalyzer")) return true;
            return path.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase);
        }

        public static string Fingerprint(string path)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536);
                const int chunk = 65536;
                using var sha = SHA256.Create();
                var buf = new byte[chunk];
                int n = fs.Read(buf, 0, chunk); sha.TransformBlock(buf, 0, n, null, 0);
                if (fs.Length > chunk * 2) { fs.Seek(-chunk, SeekOrigin.End); n = fs.Read(buf, 0, chunk); sha.TransformBlock(buf, 0, n, null, 0); }
                var len = BitConverter.GetBytes(fs.Length); sha.TransformFinalBlock(len, 0, len.Length);
                return Convert.ToHexString(sha.Hash);
            }
            catch { return null; }
        }

        /// <summary>"1.2 GB".</summary>
        public static string Size(long b)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" }; double v = b; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return (i == 0 ? v.ToString("0") : v.ToString(v < 10 ? "0.0" : "0")) + " " + u[i];
        }
    }
}
