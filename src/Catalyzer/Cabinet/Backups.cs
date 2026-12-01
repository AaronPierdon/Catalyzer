using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// Scheduled backups (2.6.0): checked zips on a rotation (<see cref="Rotation"/>). Four kinds, each with its own
    /// policy in Settings: <b>writing</b> (Ideas, Notes, Lists → each folder's <c>⧌ Backups</c>), <b>history</b> (each Lab code
    /// project's git bundle → <c>_Catalyzer\⧌ Backups</c>), <b>projects</b> (each Lab project's folder, big files left out,
    /// too-big projects skipped and reported → <c>_Catalyzer\⧌ Backups</c>), <b>warehouse</b> (off unless Aaron picks a
    /// folder for it, a cold drive say). Every zip is written as .part, opened again and checked, then renamed. An
    /// unchanged source gets no new copy, except the first of each year. Clean-up removes only Catalyzer's own copies,
    /// never a yearly one, and only when CLEAN UP is on; until then it's a preview. Originals are never touched.
    /// </summary>
    public static class Backups
    {
        public sealed class Source
        {
            public string Kind = "", Name = "", What = "", Into = "", Base = "";
            /// <summary>A single file to zip (the git bundle) instead of a folder.</summary>
            public bool IsFile;
            public long MaxFileBytes;      // files bigger than this are left out (0 = all)
            public long MaxTotalBytes;     // a source bigger than this (after that) is skipped and reported (0 = no limit)
            public Func<string, bool> SkipDir;
        }

        public sealed class Outcome
        {
            public Source Source; public string Zip, Say; public int Files; public long Bytes; public bool Made; public List<string> LeftOut = new List<string>();
        }

        public const string StateFile = ".backups.json";

        // ------------------------------------------------------------------ the sources

        public static List<Source> Sources(IEnumerable<(string name, string folder)> writing, string labRoot, string warehouse, string warehouseInto, Dictionary<string, Rotation.Policy> policies)
        {
            var list = new List<Source>();
            foreach (var (name, folder) in writing)
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                    list.Add(new Source { Kind = "writing", Name = name, What = folder, Into = Path.Combine(folder, Marks.ArchiveFolderName), Base = Path.GetFileName(folder.TrimEnd('\\', '/')) });
            if (!string.IsNullOrEmpty(labRoot) && Directory.Exists(labRoot))
                foreach (var it in Lab.LabV2.Scan(labRoot))
                {
                    var into = Path.Combine(it.MetaDir, Marks.ArchiveFolderName);
                    if (it.IsCode && File.Exists(it.Bundle))
                        list.Add(new Source { Kind = "history", Name = it.Name, What = it.Bundle, IsFile = true, Into = into, Base = Lab.Vault.SafeName(it.Name) + " history" });
                    list.Add(new Source
                    {
                        Kind = "projects", Name = it.Name, What = it.Folder, Into = into, Base = Lab.Vault.SafeName(it.Name) + " project",
                        MaxFileBytes = 100L << 20, MaxTotalBytes = 1L << 30,
                        SkipDir = d => string.Equals(Path.GetFileName(d), "monthly", StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetFileName(Path.GetDirectoryName(d)), Lab.LabV2.Meta, StringComparison.OrdinalIgnoreCase),
                    });
                }
            if (!string.IsNullOrEmpty(warehouse) && Directory.Exists(warehouse) && !string.IsNullOrEmpty(warehouseInto))
                foreach (var cat in Directory.GetDirectories(warehouse).Where(d => !Marks.Skip(Path.GetFileName(d))).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                    list.Add(new Source { Kind = "warehouse", Name = Path.GetFileName(cat), What = cat, Into = Path.Combine(warehouseInto, Path.GetFileName(cat)), Base = Path.GetFileName(cat) });
            return list;
        }

        // ------------------------------------------------------------------ copies on disk

        private static Regex Pattern(string b) => new Regex("^" + Regex.Escape(b) + @" (\d{4}-\d{2}-\d{2} \d{4})(?: \(\d+\))?\.zip$", RegexOptions.IgnoreCase);

        public static List<Rotation.Copy> Copies(Source s)
        {
            var list = new List<Rotation.Copy>();
            if (!Directory.Exists(s.Into)) return list;
            var re = Pattern(s.Base);
            foreach (var f in Directory.GetFiles(s.Into, "*.zip"))
            {
                var m = re.Match(Path.GetFileName(f));
                if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HHmm", null, System.Globalization.DateTimeStyles.None, out var when))
                    list.Add(new Rotation.Copy { Path = f, When = when, Bytes = new FileInfo(f).Length });
            }
            return list.OrderBy(c => c.When).ToList();
        }

        // ------------------------------------------------------------------ making one

        private static List<(string full, string rel, long size)> Gather(Source s, List<string> leftOut)
        {
            var files = new List<(string, string, long)>();
            if (s.IsFile) { var fi = new FileInfo(s.What); files.Add((fi.FullName, fi.Name, fi.Length)); return files; }
            void Walk(string dir, string rel)
            {
                foreach (var f in Directory.GetFiles(dir))
                {
                    var n = Path.GetFileName(f);
                    if (n.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || n.StartsWith("~$") || n == StateFile) continue;
                    var len = new FileInfo(f).Length;
                    if (s.MaxFileBytes > 0 && len > s.MaxFileBytes) { leftOut.Add(rel + n + " (" + Lab.Vault.Size(len) + ")"); continue; }
                    files.Add((f, rel + n, len));
                }
                foreach (var d in Directory.GetDirectories(dir))
                {
                    var n = Path.GetFileName(d);
                    if (n.StartsWith(".") || Marks.IsArchives(n) || (s.SkipDir?.Invoke(d) ?? false)) continue;
                    Walk(d, rel + n + "/");
                }
            }
            Walk(s.What, "");
            return files;
        }

        /// <summary>What the source looks like now: names, sizes and times. Same fingerprint = nothing changed.</summary>
        public static string Fingerprint(IEnumerable<(string full, string rel, long size)> files)
        {
            var sb = new StringBuilder();
            foreach (var f in files.OrderBy(f => f.rel, StringComparer.Ordinal)) sb.Append(f.rel).Append('|').Append(f.size).Append('|').Append(File.GetLastWriteTimeUtc(f.full).Ticks).Append('\n');
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).Substring(0, 24);
        }

        private static Dictionary<string, string> State(string into)
        {
            try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(into, StateFile))) ?? new Dictionary<string, string>(); }
            catch { return new Dictionary<string, string>(); }
        }

        private static void SaveState(string into, Dictionary<string, string> st)
        {
            var p = Path.Combine(into, StateFile);
            File.WriteAllText(p + ".part", JsonSerializer.Serialize(st, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(p + ".part", p, true);
            try { File.SetAttributes(p, File.GetAttributes(p) | FileAttributes.Hidden); } catch { }
        }

        /// <summary>One checked zip of the source, named <c>&lt;Base&gt; yyyy-MM-dd HHmm.zip</c> in <c>Into</c>.</summary>
        public static Outcome Zip(Source s, DateTime when)
        {
            var o = new Outcome { Source = s };
            if (s.IsFile ? !File.Exists(s.What) : !Directory.Exists(s.What)) throw new FileNotFoundException("it isn't there: " + s.What);
            var files = Gather(s, o.LeftOut);
            if (files.Count == 0) { o.Say = "empty: nothing to back up"; return o; }
            var total = files.Sum(f => f.size);
            if (s.MaxTotalBytes > 0 && total > s.MaxTotalBytes)
            { o.Say = "too big for a zip here (" + Lab.Vault.Size(total) + "; files over " + Lab.Vault.Size(s.MaxFileBytes) + " already left out): skipped, a cold backup covers it"; return o; }
            Directory.CreateDirectory(s.Into);
            var stamp = when.ToString("yyyy-MM-dd HHmm");
            var zip = Path.Combine(s.Into, s.Base + " " + stamp + ".zip");
            for (int k = 2; File.Exists(zip); k++) zip = Path.Combine(s.Into, s.Base + " " + stamp + " (" + k + ").zip");
            var part = zip + ".part";
            try
            {
                using (var z = ZipFile.Open(part, ZipArchiveMode.Create))
                    foreach (var f in files)
                    {
                        var e = z.CreateEntry(f.rel, CompressionLevel.Optimal);
                        e.LastWriteTime = File.GetLastWriteTime(f.full);
                        using var src = new FileStream(f.full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        using var dst = e.Open();
                        src.CopyTo(dst);
                    }
                using (var z = ZipFile.OpenRead(part))
                {
                    var got = z.Entries.ToDictionary(e => e.FullName, e => e.Length, StringComparer.Ordinal);
                    if (got.Count != files.Count || files.Any(f => !got.TryGetValue(f.rel, out var len) || len != f.size))
                        throw new IOException("the backup didn't check out; nothing was kept");
                }
                File.Move(part, zip);
            }
            catch { try { File.Delete(part); } catch { } throw; }
            o.Zip = zip; o.Files = files.Count; o.Bytes = new FileInfo(zip).Length; o.Made = true;
            o.Say = "backed up " + files.Count + " file(s), " + Lab.Vault.Size(o.Bytes) + (o.LeftOut.Count > 0 ? "; left out " + o.LeftOut.Count + " big file(s)" : "");
            var st = State(s.Into); st[s.Base] = Fingerprint(files); SaveState(s.Into, st);
            return o;
        }

        /// <summary>The scheduled run for one source: a copy only when one is due and something changed (the first copy of
        /// a year is made even when nothing did).</summary>
        public static Outcome RunDue(Source s, Rotation.Policy p, DateTime now, bool force = false)
        {
            var copies = Copies(s);
            if (!force && !Rotation.Due(copies, p, now)) return new Outcome { Source = s, Say = "not due" };
            if (!force && copies.Count > 0 && !Rotation.FirstOfYear(copies, now))
            {
                var fp = Fingerprint(Gather(s, new List<string>()));
                if (State(s.Into).TryGetValue(s.Base, out var last) && last == fp) return new Outcome { Source = s, Say = "unchanged since the last copy" };
            }
            return Zip(s, now);
        }

        // ------------------------------------------------------------------ cleaning up

        /// <summary>The rotation's plan for a source; with <paramref name="apply"/>, the copies it doesn't keep are deleted
        /// (only zips named like Catalyzer's own, in the source's own backups folder; yearlies are always kept).</summary>
        public static Rotation.Result CleanUp(Source s, Rotation.Policy p, DateTime now, bool apply)
        {
            var plan = Rotation.Plan(Copies(s), p, now);
            if (apply)
                foreach (var c in plan.Remove)
                    if (string.Equals(Path.GetDirectoryName(c.Path), s.Into, StringComparison.OrdinalIgnoreCase) && Pattern(s.Base).IsMatch(Path.GetFileName(c.Path)))
                        try { File.Delete(c.Path); } catch (Exception ex) { Log.Write("backup clean-up " + Path.GetFileName(c.Path) + ": " + ex.Message); }
            return plan;
        }
    }
}
