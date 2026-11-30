using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Catalyzer.Lab
{
    /// <summary>
    /// Every project in the Lab folder, found by its marker, not by its path (Aaron, 2026-11-30: "any folder with a lab
    /// file in it is a project"). Folders are containers; a folder holding a marker is a project; everything under it is
    /// its assets or its subprojects. Markers:
    /// - <c>project.lab</c> in the Lab folder of a project with its own repo (the repo's catalyzer.json stays the truth;
    ///   this file just says "this folder is that project", by id);
    /// - <c>catalyzer.json</c> with an id: a group member, or a group's root.
    /// Folders the Lab owns are skipped: _Inbox, _Archive, _Vault (a leading _), dot-folders, and [+] folders.
    /// Read-only and pure, so it's tested on its own.
    /// </summary>
    public sealed class LabIndex
    {
        public const string MarkerName = "project.lab";

        public sealed class Entry
        {
            public string Id, Name, Type, Repo;
            /// <summary>Lab path, '/'-separated, relative to the Lab root.</summary>
            public string Rel;
            public string Dir;
            /// <summary>A group's root (its work tree), or a folder inside a group.</summary>
            public bool IsGroup, InGroup;
            /// <summary>"marker" (project.lab) or "manifest" (catalyzer.json).</summary>
            public string Kind;
            public override string ToString() => Id + " @ " + Rel;
        }

        public string Root { get; private set; }
        public List<Entry> Entries { get; } = new List<Entry>();
        /// <summary>The scan stopped early (too many folders): what's listed is still right, just not everything.</summary>
        public bool Truncated { get; private set; }

        /// <summary>The Lab's own folders and anything hidden: never a project, never searched.</summary>
        public static bool Skipped(string folderName) =>
            string.IsNullOrEmpty(folderName) || folderName.StartsWith("_") || folderName.StartsWith(".") || folderName.StartsWith("[+]");

        public static LabIndex Scan(string root, int maxFolders = 30000, int maxDepth = 12)
        {
            var ix = new LabIndex { Root = root };
            if (root == null || !Directory.Exists(root)) return ix;
            int seen = 0;
            var stack = new Stack<(string dir, string rel, int depth, bool inGroup)>();
            stack.Push((root, "", 0, false));
            while (stack.Count > 0)
            {
                var (dir, rel, depth, inGroup) = stack.Pop();
                bool groupHere = inGroup;
                if (rel != "")
                {
                    var e = Read(dir, rel, inGroup);
                    if (e != null) { ix.Entries.Add(e); if (e.IsGroup) groupHere = true; }
                }
                if (depth >= maxDepth) continue;
                string[] subs;
                try { subs = Directory.GetDirectories(dir); } catch { continue; }
                foreach (var s in subs.OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var name = Path.GetFileName(s);
                    if (Skipped(name)) continue;
                    try { if (new DirectoryInfo(s).LinkTarget != null) continue; } catch { continue; }   // symlinks / junctions: never follow
                    if (++seen > maxFolders) { ix.Truncated = true; stack.Clear(); break; }
                    stack.Push((s, rel == "" ? name : rel + "/" + name, depth + 1, groupHere));
                }
            }
            ix.Entries.Sort((a, b) => string.Compare(a.Rel, b.Rel, StringComparison.OrdinalIgnoreCase));
            return ix;
        }

        /// <summary>The entry for one folder, or null when it isn't a project (no marker, or a marker without a valid id).</summary>
        public static Entry Read(string dir, string rel, bool inGroup)
        {
            try
            {
                var marker = Path.Combine(dir, MarkerName);
                if (File.Exists(marker))
                {
                    var o = JsonNode.Parse(File.ReadAllText(marker), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject;
                    var id = S(o?["id"]);
                    if (LabTypes.IsId(id))
                        return new Entry { Id = id, Name = S(o["name"]) ?? Path.GetFileName(dir), Type = LabTypes.Find(S(o["type"]))?.Id, Repo = S(o["repo"]), Rel = rel, Dir = dir, InGroup = inGroup, Kind = "marker" };
                }
                if (File.Exists(LabManifest.PathIn(dir)))
                {
                    var o = LabManifest.Load(dir);
                    var id = S(o["id"]);
                    var group = S(o["group"]);
                    bool isGroup = File.Exists(Path.Combine(dir, ".git")) && group != null;
                    if (LabTypes.IsId(id) || isGroup)
                        return new Entry { Id = LabTypes.IsId(id) ? id : null, Name = S(o["name"]) ?? Path.GetFileName(dir), Type = LabTypes.Find(S(o["type"]))?.Id, Rel = rel, Dir = dir, IsGroup = isGroup, InGroup = inGroup, Kind = "manifest" };
                }
            }
            catch { }   // a file we can't read is simply not a marker
            return null;
        }

        private static string S(JsonNode n) { try { return n?.GetValueKind() == JsonValueKind.String ? n.GetValue<string>()?.Trim() : null; } catch { return null; } }

        /// <summary>The project with this id (a project's own folder: never a group's root).</summary>
        public Entry ById(string id) => id == null ? null : Entries.FirstOrDefault(e => !e.IsGroup && string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));

        public List<Entry> AllById(string id) => Entries.Where(e => !e.IsGroup && string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase)).ToList();

        /// <summary>Ids that two or more folders claim (a copied folder carries its marker along).</summary>
        public List<List<Entry>> Duplicates() =>
            Entries.Where(e => !e.IsGroup && e.Id != null).GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.ToList()).ToList();

        /// <summary>The nearest project folder that holds this Lab path (not the path itself), or null.</summary>
        public Entry Enclosing(string rel)
        {
            Entry best = null;
            foreach (var e in Entries)
                if (rel.StartsWith(e.Rel + "/", StringComparison.OrdinalIgnoreCase) && (best == null || e.Rel.Length > best.Rel.Length)) best = e;
            return best;
        }

        public Entry At(string rel) => Entries.FirstOrDefault(e => string.Equals(e.Rel, rel, StringComparison.OrdinalIgnoreCase));

        /// <summary>"a/b/c" → "a/b" ("" at the top).</summary>
        public static string ParentOf(string rel) { var i = (rel ?? "").LastIndexOf('/'); return i < 0 ? "" : rel.Substring(0, i); }
        public static string LeafOf(string rel) { var i = (rel ?? "").LastIndexOf('/'); return i < 0 ? rel : rel.Substring(i + 1); }
        public static string Join(string a, string b) => string.IsNullOrEmpty(a) ? b : string.IsNullOrEmpty(b) ? a : a + "/" + b;
        public static bool Inside(string rel, string folder) => !string.IsNullOrEmpty(folder) && (rel ?? "").StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

        /// <summary>A path under the root as a Lab path ("a/b"), "" for the root itself, null when it's outside.</summary>
        public static string RelOf(string root, string path)
        {
            try
            {
                var r = Path.GetFullPath(root).TrimEnd('\\', '/');
                var p = Path.GetFullPath(path).TrimEnd('\\', '/');
                if (p.Equals(r, StringComparison.OrdinalIgnoreCase)) return "";
                if (!p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
                return p.Substring(r.Length + 1).Replace('\\', '/');
            }
            catch { return null; }
        }
    }

    /// <summary>The <c>project.lab</c> marker in a project's Lab folder.</summary>
    public static class LabMarker
    {
        /// <summary>Write the marker when the folder has none. Never touches one that's there (returns false).</summary>
        public static bool Stamp(string dir, string id, string name, string type, string repo)
        {
            if (!LabTypes.IsId(id) || !Directory.Exists(dir)) return false;
            var f = Path.Combine(dir, LabIndex.MarkerName);
            if (File.Exists(f)) return false;
            LabManifest.WriteAtomic(f, Json(id, name, type, repo));
            return true;
        }

        /// <summary>Rewrite the marker's id (a copy that becomes its own project) and its name; keeps nothing else.</summary>
        public static void Restamp(string dir, string newId, string name, string type) => LabManifest.WriteAtomic(Path.Combine(dir, LabIndex.MarkerName), Json(newId, name, type, null));

        /// <summary>The marker's id, or null.</summary>
        public static string IdIn(string dir) => File.Exists(Path.Combine(dir, LabIndex.MarkerName)) ? LabIndex.Read(dir, "", false)?.Id : null;

        private static string Json(string id, string name, string type, string repo)
        {
            var o = new JsonObject
            {
                ["about"] = "The Lab: this folder is a project. Keep this file in the folder; The Lab finds the project by its id wherever the folder goes.",
                ["id"] = id,
                ["name"] = name,
            };
            if (type != null) o["type"] = type;
            if (repo != null) o["repo"] = repo;
            return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";
        }
    }

    /// <summary>
    /// Moving a project's Lab folder (Aaron, 2026-11-30): when its type or parent changes, the folder follows, only with
    /// his OK. A plain rename inside the synced OneDrive folder, so OneDrive records a move (history and share links
    /// survive). Groups and anything inside a group don't move here: their history lives in a git folder that points at
    /// them (Stage 2, R23). Every move is logged with an undo.
    /// </summary>
    public static class LabMove
    {
        public sealed class Plan
        {
            public string FromRel, ToRel, Problem;
            public bool Ok => Problem == null;
        }

        public sealed class Record
        {
            public DateTime When;
            public string Id, Name, From, To, Why;
            public bool Undone;
        }

        /// <summary>Where the log lives (tests point it elsewhere).</summary>
        public static string StatePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Catalyzer", "lab-moves.json");

        /// <summary>Is this Lab path a group, or inside one? Returns the group's Lab path, or null.</summary>
        public static string GroupAround(string root, string rel)
        {
            var segs = (rel ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
            var cur = root;
            var path = "";
            foreach (var s in segs)
            {
                cur = Path.Combine(cur, s); path = LabIndex.Join(path, s);
                if (File.Exists(Path.Combine(cur, ".git")) || Directory.Exists(Path.Combine(cur, ".git"))) return path;
            }
            return null;
        }

        /// <summary>Check a move of <paramref name="fromRel"/> into the folder <paramref name="toParentRel"/> (keeping its name).</summary>
        public static Plan Make(string root, string fromRel, string toParentRel)
        {
            var p = new Plan { FromRel = fromRel };
            string Fail(string why) { p.Problem = why; return why; }
            if (root == null || !Directory.Exists(root)) { Fail("THE LAB FOLDER ISN'T ON THIS PC"); return p; }
            if (LabTypes.LabPath(fromRel) == null) { Fail("NOT A LAB PATH: " + fromRel); return p; }
            if (toParentRel != "" && LabTypes.LabPath(toParentRel) == null) { Fail("NOT A LAB PATH: " + toParentRel); return p; }
            p.ToRel = LabIndex.Join(toParentRel, LabIndex.LeafOf(fromRel));
            if (LabTypes.LabPath(p.ToRel) == null) { Fail("TOO DEEP (6 FOLDERS AT MOST): " + p.ToRel); return p; }
            var from = Local(root, fromRel); var to = Local(root, p.ToRel);
            if (!Directory.Exists(from)) { Fail(fromRel.ToUpperInvariant() + " ISN'T THERE"); return p; }
            if (string.Equals(fromRel, p.ToRel, StringComparison.OrdinalIgnoreCase)) { Fail("IT'S ALREADY THERE"); return p; }
            if (LabIndex.Inside(toParentRel, fromRel) || string.Equals(toParentRel, fromRel, StringComparison.OrdinalIgnoreCase)) { Fail("A FOLDER CAN'T MOVE INTO ITSELF"); return p; }
            if (GroupAround(root, fromRel) is string g) { Fail("IT'S IN A GROUP (" + g.ToUpperInvariant() + "): GROUPS AND THEIR SONGS / STORIES MOVE IN STAGE 2"); return p; }
            if (toParentRel != "" && GroupAround(root, toParentRel) is string g2) { Fail("THE DESTINATION IS INSIDE A GROUP (" + g2.ToUpperInvariant() + ")"); return p; }
            foreach (var seg in p.ToRel.Split('/')) if (LabIndex.Skipped(seg)) { Fail("THE DESTINATION IS ONE OF THE LAB'S OWN FOLDERS"); return p; }
            if (Directory.Exists(to) || File.Exists(to)) { Fail(p.ToRel.ToUpperInvariant() + " IS ALREADY THERE: RENAME ONE OF THEM FIRST"); return p; }
            return p;
        }

        /// <summary>Do it (a rename on disk) and log it. Null = done, else why not (nothing moved).</summary>
        public static string Run(string root, Plan p, string id, string name, string why)
        {
            if (!p.Ok) return p.Problem;
            var again = Make(root, p.FromRel, LabIndex.ParentOf(p.ToRel));   // the disk may have changed since the plan
            if (!again.Ok) return again.Problem;
            var from = Local(root, p.FromRel); var to = Local(root, p.ToRel);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                Directory.Move(from, to);
            }
            catch (IOException ex) { return "SOMETHING HAS A FILE IN IT OPEN (FL STUDIO, BITWIG, EXPLORER?)  //  CLOSE IT AND TRY AGAIN  //  " + ex.Message.ToUpperInvariant(); }
            catch (UnauthorizedAccessException ex) { return "WINDOWS REFUSED THE MOVE (A FILE IN USE, OR READ-ONLY)  //  " + ex.Message.ToUpperInvariant(); }
            Log(new Record { When = DateTime.Now, Id = id, Name = name, From = p.FromRel, To = p.ToRel, Why = why });
            return null;
        }

        /// <summary>The last move of this project that hasn't been undone.</summary>
        public static Record Last(string id) => id == null ? null : Read().Where(r => !r.Undone && string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase)).OrderByDescending(r => r.When).FirstOrDefault();

        /// <summary>Move it back to where it was. Null = done.</summary>
        public static string Undo(string root, Record r)
        {
            var back = Make(root, r.To, LabIndex.ParentOf(r.From));
            if (back.Ok && !string.Equals(back.ToRel, r.From, StringComparison.OrdinalIgnoreCase)) return "IT WAS RENAMED SINCE: MOVE IT BY HAND";
            if (!back.Ok) return back.Problem;
            var from = Local(root, r.To); var to = Local(root, r.From);
            try { Directory.CreateDirectory(Path.GetDirectoryName(to)); Directory.Move(from, to); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return "SOMETHING HAS A FILE IN IT OPEN  //  CLOSE IT AND TRY AGAIN  //  " + ex.Message.ToUpperInvariant(); }
            var all = Read();
            foreach (var x in all) if (x.When == r.When && x.Id == r.Id && x.To == r.To) x.Undone = true;
            all.Add(new Record { When = DateTime.Now, Id = r.Id, Name = r.Name, From = r.To, To = r.From, Why = "undo", Undone = true });
            Write(all);
            return null;
        }

        // ------------------------------------------------------------------ declined offers ("leave it here" is remembered)

        public static bool Declined(string id, string toRel) => id != null && ReadState()["declined"] is JsonObject d && d[id.ToLowerInvariant()]?.ToString() is string t && string.Equals(t, toRel, StringComparison.OrdinalIgnoreCase);

        public static void Decline(string id, string toRel)
        {
            if (id == null) return;
            var s = ReadState();
            if (s["declined"] is not JsonObject d) s["declined"] = d = new JsonObject();
            d[id.ToLowerInvariant()] = toRel;
            Save(s);
        }

        // ------------------------------------------------------------------ the file

        public static string Local(string root, string rel) => Path.Combine(new[] { root }.Concat(rel.Split('/', StringSplitOptions.RemoveEmptyEntries)).ToArray());

        public static List<Record> Read()
        {
            var list = new List<Record>();
            if (ReadState()["moves"] is not JsonArray a) return list;
            foreach (var n in a.OfType<JsonObject>())
            {
                try
                {
                    list.Add(new Record
                    {
                        When = DateTime.TryParse(n["when"]?.ToString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out var w) ? w : DateTime.MinValue,
                        Id = n["id"]?.ToString(), Name = n["name"]?.ToString(), From = n["from"]?.ToString(), To = n["to"]?.ToString(), Why = n["why"]?.ToString(),
                        Undone = n["undone"] is JsonValue u && u.TryGetValue<bool>(out var ub) && ub,
                    });
                }
                catch { }
            }
            return list;
        }

        private static void Log(Record r) { var all = Read(); all.Add(r); Write(all); }

        private static void Write(List<Record> all)
        {
            var s = ReadState();
            s["moves"] = new JsonArray(all.OrderBy(r => r.When).TakeLast(300).Select(r => (JsonNode)new JsonObject
            {
                ["when"] = r.When.ToString("o"), ["id"] = r.Id, ["name"] = r.Name, ["from"] = r.From, ["to"] = r.To, ["why"] = r.Why, ["undone"] = r.Undone,
            }).ToArray());
            Save(s);
        }

        private static JsonObject ReadState()
        {
            try { if (File.Exists(StatePath)) return JsonNode.Parse(File.ReadAllText(StatePath)) as JsonObject ?? new JsonObject(); }
            catch { }
            return new JsonObject();
        }

        private static void Save(JsonObject s)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
            LabManifest.WriteAtomic(StatePath, s.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
    }
}
