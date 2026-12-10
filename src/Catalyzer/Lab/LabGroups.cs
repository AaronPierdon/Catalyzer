using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Catalyzer.Lab
{
    /// <summary>
    /// Groups (Aaron, 2026-12-09): projects stay separate (their own folder, history, GitHub repo if any); a group ties
    /// them together. A group is a folder, <c>&lt;Lab&gt;\▤ Projects\▤ Groups\&lt;Name&gt;\</c>, holding group.json (a
    /// permanent id, the name, a description) and its own ROADMAP.md and NOTES.md for ideas that span its projects. Each
    /// project's marker keeps the group's id (not its name), so renaming a group touches one file and a project restored
    /// from a backup rejoins its group. Removing a group (or a group and its projects) zips everything into the Lab's
    /// removed-backups first, checks the zip, and only then removes; GitHub is never touched. Pure file work, no UI.
    /// </summary>
    public static class LabGroups
    {
        public const string File = "group.json";
        public const string Word = "Groups";
        public const string RemovedFolder = "removed";
        public static long KeepBytes = 5L << 30;                      // removed backups: 5 GB...
        public static TimeSpan KeepAge = TimeSpan.FromDays(365 * 5);  // ...or 5 years, whichever first

        public sealed class Group
        {
            public string Id = "", Name = "", Description = "", Created = "";
            public string Folder = "";
            public string Roadmap => Path.Combine(Folder, "ROADMAP.md");
            public string Notes => Path.Combine(Folder, "NOTES.md");
        }

        public sealed class Result { public bool Ok; public string Say = ""; public Group Group; public List<string> Zips = new List<string>(); public List<string> LeftAlone = new List<string>(); }

        // ------------------------------------------------------------------ where

        /// <summary>The groups folder inside Projects: a marked one (▤ Groups) if there is one, else made with the drawer mark.</summary>
        public static string Dir(string labRoot, bool make = false)
        {
            var top = LabV2.ProjectsDir(labRoot);
            try
            {
                if (Directory.Exists(top))
                    foreach (var d in Directory.EnumerateDirectories(top))
                    {
                        var n = Path.GetFileName(d); int sp = n.IndexOf(' ');
                        if (sp > 0 && string.Equals(n.Substring(sp + 1), Word, StringComparison.OrdinalIgnoreCase) && Cabinet.Marks.IsMark(n.Substring(0, sp))) return d;
                    }
            }
            catch { }
            var p = Path.Combine(top, Cabinet.Marks.Of(Cabinet.Marks.Kind.Drawer) + " " + Word);
            if (make) Directory.CreateDirectory(p);
            return p;
        }

        /// <summary>Where removed groups and projects are kept: the Lab's own Catalyzer folder → removed.</summary>
        public static string RemovedDir(string labRoot) => Path.Combine(LabV2.Top(labRoot, LabV2.Meta), RemovedFolder);

        // ------------------------------------------------------------------ read

        public static List<Group> List(string labRoot)
        {
            var list = new List<Group>();
            var dir = labRoot == null ? null : Dir(labRoot);
            if (dir == null || !Directory.Exists(dir)) return list;
            foreach (var d in Directory.GetDirectories(dir)) if (Read(d) is Group g) list.Add(g);
            return list.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static Group Read(string folder)
        {
            var f = Path.Combine(folder, File);
            if (!System.IO.File.Exists(f)) return null;
            try
            {
                var o = JsonNode.Parse(System.IO.File.ReadAllText(f))?.AsObject();
                string S(string k) { try { return o?[k]?.GetValue<string>(); } catch { return null; } }
                var g = new Group { Folder = folder, Id = S("id") ?? "", Name = S("name") ?? Path.GetFileName(folder), Description = S("description") ?? "", Created = S("created") ?? "" };
                return g.Id == "" ? null : g;
            }
            catch (Exception ex) { Log.Write("group " + f + ": " + ex.Message); return null; }
        }

        private static void Write(Group g)
        {
            Directory.CreateDirectory(g.Folder);
            var o = new JsonObject { ["schema"] = 1, ["id"] = g.Id, ["name"] = g.Name, ["description"] = g.Description, ["created"] = g.Created };
            LabManifest.WriteAtomic(Path.Combine(g.Folder, File), o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }

        /// <summary>The Lab projects in this group.</summary>
        public static List<LabV2.Item> Members(string labRoot, string groupId, IEnumerable<LabV2.Item> scanned = null) =>
            (scanned ?? LabV2.Scan(labRoot)).Where(i => string.Equals(i.Group, groupId, StringComparison.Ordinal)).ToList();

        // ------------------------------------------------------------------ make, rename, join

        private static string RoadmapText(string name) => "# " + name + " roadmap\n\nIdeas and plans that span the projects in this group.\n\n## Now\n\n## Next\n\n## Later\n";
        private static string NotesText(string name) => "# " + name + " notes\n\n";

        public static Result Create(string labRoot, string name, string description = "")
        {
            var r = new Result();
            name = (name ?? "").Trim();
            if (labRoot == null || !Directory.Exists(labRoot)) { r.Say = "SET THE LAB FOLDER FIRST  //  SETTINGS → THE LAB"; return r; }
            if (name == "" || Vault.SafeName(name) != name) { r.Say = "GIVE IT A NAME (NO \\ / : * ? \" < > |)"; return r; }
            if (List(labRoot).Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))) { r.Say = "THERE'S ALREADY A GROUP CALLED " + name.ToUpperInvariant(); return r; }
            var g = new Group { Id = "g-" + LabV2.NewId(name), Name = name, Description = description ?? "", Created = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"), Folder = Path.Combine(Dir(labRoot, true), name) };
            if (Directory.Exists(g.Folder) && Directory.EnumerateFileSystemEntries(g.Folder).Any()) { r.Say = "THERE'S ALREADY A FOLDER CALLED " + name.ToUpperInvariant() + " IN GROUPS"; return r; }
            Write(g);
            var utf8 = new UTF8Encoding(false);
            if (!System.IO.File.Exists(g.Roadmap)) System.IO.File.WriteAllText(g.Roadmap, RoadmapText(name), utf8);
            if (!System.IO.File.Exists(g.Notes)) System.IO.File.WriteAllText(g.Notes, NotesText(name), utf8);
            r.Ok = true; r.Group = g; r.Say = "GROUP " + name.ToUpperInvariant() + " MADE";
            return r;
        }

        /// <summary>A new name: the folder and group.json change; no project changes (they keep the id).</summary>
        public static Result Rename(Group g, string newName)
        {
            var r = new Result { Group = g };
            newName = (newName ?? "").Trim();
            if (newName == "" || Vault.SafeName(newName) != newName) { r.Say = "GIVE IT A NAME (NO \\ / : * ? \" < > |)"; return r; }
            if (string.Equals(newName, g.Name, StringComparison.Ordinal)) { r.Ok = true; return r; }
            var to = Path.Combine(Path.GetDirectoryName(g.Folder) ?? "", newName);
            if (!string.Equals(to, g.Folder, StringComparison.OrdinalIgnoreCase) && Directory.Exists(to)) { r.Say = "THERE'S ALREADY A GROUP FOLDER CALLED " + newName.ToUpperInvariant(); return r; }
            if (!string.Equals(to, g.Folder, StringComparison.Ordinal)) Directory.Move(g.Folder, to);
            g.Folder = to; g.Name = newName;
            Write(g);
            r.Ok = true; r.Say = "RENAMED TO " + newName.ToUpperInvariant();
            return r;
        }

        /// <summary>Put a project in a group (null = no group). Writes only its marker.</summary>
        public static void SetGroup(LabV2.Item it, string groupId)
        {
            it.Group = string.IsNullOrWhiteSpace(groupId) ? null : groupId;
            LabV2.Write(it);
        }

        /// <summary>Nothing in it: no projects, and its notes and roadmap are as they were made (no other files).</summary>
        public static bool IsEmpty(string labRoot, Group g, IEnumerable<LabV2.Item> scanned = null)
        {
            if (Members(labRoot, g.Id, scanned).Count > 0) return false;
            try
            {
                foreach (var f in Directory.EnumerateFileSystemEntries(g.Folder))
                {
                    var n = Path.GetFileName(f);
                    if (n.Equals(File, StringComparison.OrdinalIgnoreCase)) continue;
                    if (n.Equals("ROADMAP.md", StringComparison.OrdinalIgnoreCase) && Same(f, RoadmapText(g.Name))) continue;
                    if (n.Equals("NOTES.md", StringComparison.OrdinalIgnoreCase) && Same(f, NotesText(g.Name))) continue;
                    if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    return false;
                }
            }
            catch { return false; }
            return true;
        }

        private static bool Same(string file, string text)
        {
            try { return System.IO.File.ReadAllText(file).Replace("\r\n", "\n").Trim() == text.Replace("\r\n", "\n").Trim(); } catch { return false; }
        }

        // ------------------------------------------------------------------ remove (always zipped and checked first)

        /// <summary>
        /// Remove a group. <paramref name="withProjects"/> false (the normal case): its projects stay exactly where they
        /// are (their group id is cleared); the group folder is zipped into removed-backups, the zip checked, then the
        /// folder removed. True: each project's Lab folder is zipped and checked too, then removed. A code project's
        /// working copy in the source folder and its GitHub repo are never touched (listed in LeftAlone). An empty group
        /// is removed without a zip. Stops at the first zip that doesn't check out, with nothing of that item removed.
        /// </summary>
        public static Result Remove(string labRoot, Group g, bool withProjects, string sourceRoot = null)
        {
            var r = new Result { Group = g };
            var scanned = LabV2.Scan(labRoot);
            var members = Members(labRoot, g.Id, scanned);
            bool empty = IsEmpty(labRoot, g, scanned);
            var keep = RemovedDir(labRoot);
            try
            {
                if (withProjects)
                    foreach (var m in members)
                    {
                        var (ok, say, zip) = ZipChecked(m.Folder, keep, "project", m.Name);
                        if (!ok) { r.Say = "STOPPED AT " + m.Name.ToUpperInvariant() + ": " + say + "  //  NOTHING OF IT WAS REMOVED"; return r; }
                        r.Zips.Add(zip);
                        Directory.Delete(m.Folder, true);
                        if (m.IsCode && sourceRoot != null && Directory.Exists(Path.Combine(sourceRoot, m.Repo))) r.LeftAlone.Add(Path.Combine(sourceRoot, m.Repo));
                    }
                else
                    foreach (var m in members) SetGroup(m, null);

                if (!empty || withProjects)
                {
                    var (ok, say, zip) = ZipChecked(g.Folder, keep, "group", g.Name);
                    if (!ok) { r.Say = "THE GROUP'S NOTES AND ROADMAP COULDN'T BE BACKED UP: " + say + "  //  THE GROUP FOLDER STAYS"; return r; }
                    r.Zips.Add(zip);
                }
                Directory.Delete(g.Folder, true);
            }
            catch (Exception ex) { r.Say = "REMOVE FAILED: " + ex.Message; return r; }
            Prune(keep);
            r.Ok = true;
            r.Say = (withProjects ? "GROUP AND " + members.Count + " PROJECT(S) REMOVED" : "GROUP REMOVED  //  ITS " + members.Count + " PROJECT(S) STAY") +
                    (r.Zips.Count > 0 ? "  //  KEPT IN " + RemovedFolder.ToUpperInvariant() + " BACKUPS" : "");
            return r;
        }

        /// <summary>A folder into one zip (removed-&lt;kind&gt;-&lt;name&gt;-&lt;time&gt;.zip), then checked: it opens, and every
        /// file is in it at its full size.</summary>
        public static (bool ok, string say, string zip) ZipChecked(string folder, string intoDir, string kind, string name)
        {
            try
            {
                Directory.CreateDirectory(intoDir);
                var zip = Path.Combine(intoDir, "removed-" + kind + "-" + Vault.SafeName(name) + "-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".zip");
                var files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint }).ToList();
                var tmp = zip + ".part";
                using (var fs = System.IO.File.Create(tmp))
                using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
                    foreach (var f in files) z.CreateEntryFromFile(f, Path.GetRelativePath(folder, f).Replace('\\', '/'), CompressionLevel.Optimal);
                using (var z = ZipFile.OpenRead(tmp))
                {
                    var byName = z.Entries.ToDictionary(e => e.FullName, e => e.Length, StringComparer.Ordinal);
                    foreach (var f in files)
                    {
                        var rel = Path.GetRelativePath(folder, f).Replace('\\', '/');
                        if (!byName.TryGetValue(rel, out var len) || len != new FileInfo(f).Length) { System.IO.File.Delete(tmp); return (false, "THE ZIP DIDN'T CHECK OUT (" + rel + ")", null); }
                    }
                }
                System.IO.File.Move(tmp, zip);
                return (true, "ZIPPED", zip);
            }
            catch (Exception ex) { return (false, ex.Message, null); }
        }

        /// <summary>Keep removed-backups to 5 years and 5 GB in total (oldest go first). Only removed-*.zip are touched.</summary>
        public static List<string> Prune(string dir, DateTime? now = null)
        {
            var gone = new List<string>();
            if (!Directory.Exists(dir)) return gone;
            var t = now ?? DateTime.Now;
            var zips = new DirectoryInfo(dir).GetFiles("removed-*.zip").OrderBy(f => f.LastWriteTime).ToList();
            foreach (var f in zips.Where(f => t - f.LastWriteTime > KeepAge).ToList()) { try { f.Delete(); gone.Add(f.Name); zips.Remove(f); } catch { } }
            long total = zips.Sum(f => f.Length);
            foreach (var f in zips.ToList())
            {
                if (total <= KeepBytes) break;
                try { total -= f.Length; f.Delete(); gone.Add(f.Name); } catch { }
            }
            return gone;
        }
    }
}
