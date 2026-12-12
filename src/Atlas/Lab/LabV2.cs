using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Atlas.Lab
{
    /// <summary>
    /// The Lab (spec "Atlas spec: idea → project → product", revised 2026-11-30 20:49). The Lab folder holds Projects,
    /// _Catalyzer and _Scrapped; ideas live in the File Cabinet, finished work in The Warehouse. A project is any folder under Projects\ with _Catalyzer\catalyzer.json; its history (a git
    /// bundle), doc copies and zip backups sit in that same _Catalyzer folder, so copying the folder copies the project.
    /// Nothing enters The Lab on its own: a repo is added on purpose (<see cref="AddRepo"/>), a non-code project is made
    /// on purpose (<see cref="NewProject"/>). Pure file and git work, no UI, so it's tested on its own.
    /// </summary>
    public static class LabV2
    {
        public const string Meta = "_Catalyzer";
        public const string Marker = "catalyzer.json";
        public const string Scrapped = "_Scrapped";
        public static readonly string[] TopFolders = { "Projects", Meta, Scrapped };   // 2.1.0: ideas live in the File Cabinet, products in The Warehouse

        public sealed class Item
        {
            public string Id = "", Name = "", Type = "software", Description = "", Created = "";
            /// <summary>The project's folder in The Lab (this PC's path).</summary>
            public string Folder = "";
            /// <summary>Code projects: the repo's folder name in the source folder (the same on every PC).</summary>
            public string Repo;
            public bool Git;
            /// <summary>The id of the group it's in (LabGroups), or null.</summary>
            public string Group;
            /// <summary>The project's own Atlas folder: <c>⌬ Catalyzer</c> (2.21), or <c>_Catalyzer</c> from before.</summary>
            public string MetaDir => MetaDirOf(Folder);
            public string MarkerPath => Path.Combine(MetaDir, Marker);
            public string Bundle => Path.Combine(MetaDir, Vault.SafeName(Name) + ".bundle");
            public bool IsCode => Repo != null;
        }

        public sealed class Result { public bool Ok; public string Say = ""; public Item Item; public List<string> Made = new List<string>(); }

        // ------------------------------------------------------------------ layout

        /// <summary>
        /// One of The Lab's own top folders (Projects, _Catalyzer, _Scrapped). Aaron can give them a folder mark
        /// (2026-12: <c>▤ Projects</c>, <c>⌬ Catalyzer</c>, <c>⌬ Scrapped</c>; the leading <c>_</c> drops): a marked one
        /// that exists wins, else the plain name. So renaming them by hand never splits The Lab in two.
        /// </summary>
        public static string Top(string labRoot, string name)
        {
            var plain = Path.Combine(labRoot, name);
            var word = name.TrimStart('_');
            try
            {
                foreach (var d in Directory.EnumerateDirectories(labRoot))
                {
                    var n = Path.GetFileName(d);
                    int sp = n.IndexOf(' ');
                    if (sp > 0 && string.Equals(n.Substring(sp + 1), word, StringComparison.OrdinalIgnoreCase) && Cabinet.Marks.IsMark(n.Substring(0, sp))) return d;
                }
            }
            catch { }
            return plain;
        }
        public static string ProjectsDir(string labRoot) => Top(labRoot, "Projects");

        /// <summary>2.21: a project's own folder is <c>&lt;app-data mark&gt; Catalyzer</c> (<c>⌬ Catalyzer</c>), like the Lab's top
        /// folders; <c>_Catalyzer</c> from before still reads. A new project gets the marked name.</summary>
        public static string MarkedMeta => Cabinet.Marks.Of(Cabinet.Marks.Kind.AppData) + " Catalyzer";
        public static string MetaDirOf(string projectFolder)
        {
            if (string.IsNullOrEmpty(projectFolder)) return projectFolder;
            var t = Top(projectFolder, Meta);   // a marked "… Catalyzer" that exists wins, else the plain _Catalyzer
            if (Directory.Exists(t)) return t;
            return Path.Combine(projectFolder, MarkedMeta);
        }
        /// <summary>Is this a project's own folder's name (<c>_Catalyzer</c> or a marked <c>… Catalyzer</c>)?</summary>
        public static bool IsMetaName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (string.Equals(name, Meta, StringComparison.OrdinalIgnoreCase)) return true;
            int sp = name.IndexOf(' ');
            return sp > 0 && string.Equals(name.Substring(sp + 1), "Catalyzer", StringComparison.OrdinalIgnoreCase) && Cabinet.Marks.IsMark(name.Substring(0, sp));
        }

        /// <summary>2.21, once: every Lab project's <c>_Catalyzer</c> folder becomes <c>⌬ Catalyzer</c> (renamed in place; a
        /// repo's OneDrive link follows its history file on the next rescan). Returns the projects renamed.</summary>
        public static List<string> TidyMeta(string labRoot)
        {
            var done = new List<string>();
            foreach (var it in Scan(labRoot))
            {
                var plain = Path.Combine(it.Folder, Meta); var marked = Path.Combine(it.Folder, MarkedMeta);
                if (!Directory.Exists(plain) || Directory.Exists(marked)) continue;
                try { Directory.Move(plain, marked); done.Add(it.Name); } catch (Exception ex) { done.Add(it.Name + " (NOT RENAMED: " + ex.Message + ")"); }
            }
            return done;
        }
        public static string ScrappedDir(string labRoot) => Top(labRoot, Scrapped);

        /// <summary>Projects, _Catalyzer and _Scrapped, nothing else; and Projects' category folders mirrored into _Scrapped.
        /// The Warehouse is Aaron's own (its folders are his names): Atlas never makes folders there. Never backs
        /// anything up, moves or deletes anything.</summary>
        public static List<string> Ensure(string labRoot)
        {
            var made = new List<string>();
            if (labRoot == null || !Directory.Exists(labRoot)) return made;
            foreach (var d in TopFolders)
            {
                var p = Top(labRoot, d);   // a marked one (▤ Projects) counts: never a second, plain one beside it
                if (!Directory.Exists(p)) { Directory.CreateDirectory(p); made.Add(d); }
            }
            // _Scrapped gets the same category folders as Projects (Aaron's flat list), never the other way round
            var scrapped = ScrappedDir(labRoot);
            foreach (var c in Directory.GetDirectories(ProjectsDir(labRoot)).Select(Path.GetFileName).Where(n => !Skip(n)))
            {
                var p = Path.Combine(scrapped, c);
                if (!Directory.Exists(p)) { Directory.CreateDirectory(p); made.Add(Path.GetFileName(scrapped) + "\\" + c); }
            }
            return made;
        }

        /// <summary>_Scrapped's size, and whether to suggest a clean-up: past 2% of the drive the Lab is on (at least
        /// 1 GB). Scrapped projects are only ever deleted by Aaron.</summary>
        public static (long bytes, bool suggest, long limit) ScrappedSize(string labRoot)
        {
            var dir = labRoot == null ? null : ScrappedDir(labRoot);
            if (dir == null || !Directory.Exists(dir)) return (0, false, 0);
            long n = 0;
            try { foreach (var f in Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })) try { n += new FileInfo(f).Length; } catch { } } catch { }
            long total = 0;
            try { total = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).TotalSize; } catch { }
            var limit = Math.Max(1L << 30, total / 50);
            return (n, n > limit, limit);
        }

        /// <summary>Where a type's projects go under Projects\: one flat folder per category (Art, Business, Games,
        /// Literature, Music, Photography, Software, Video, and the rest when first used).</summary>
        public static string CategoryPath(string type)
        {
            var t = LabTypes.Find(type) ?? LabTypes.Find("software");
            return t.Label;
        }

        // ------------------------------------------------------------------ the marker

        public static Item Read(string projectFolder)
        {
            var f = Path.Combine(MetaDirOf(projectFolder), Marker);
            if (!File.Exists(f)) return null;
            try
            {
                var o = JsonNode.Parse(File.ReadAllText(f), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })?.AsObject();
                if (o == null) return null;
                string S(string k) { try { return o[k]?.GetValue<string>(); } catch { return null; } }
                bool B(string k) { try { return o[k]?.GetValue<bool>() == true; } catch { return false; } }
                var it = new Item
                {
                    Folder = projectFolder, Id = S("id") ?? "", Name = S("name") ?? Path.GetFileName(projectFolder),
                    Type = LabTypes.Find(S("type"))?.Id ?? "software", Description = S("description") ?? "", Created = S("created") ?? "",
                    Repo = string.IsNullOrWhiteSpace(S("repo")) ? null : S("repo"), Git = B("git"),
                    Group = string.IsNullOrWhiteSpace(S("group")) ? null : S("group"),
                };
                return it.Id == "" ? null : it;
            }
            catch (Exception ex) { Log.Write("lab marker " + f + ": " + ex.Message); return null; }
        }

        public static void Write(Item it)
        {
            Directory.CreateDirectory(it.MetaDir);
            var o = new JsonObject
            {
                ["schema"] = 1,
                ["id"] = it.Id,
                ["name"] = it.Name,
                ["type"] = it.Type,
                ["description"] = it.Description,
                ["created"] = it.Created,
                ["git"] = it.Git || it.IsCode,
            };
            if (it.IsCode) o["repo"] = it.Repo;
            if (!string.IsNullOrWhiteSpace(it.Group)) o["group"] = it.Group;
            LabManifest.WriteAtomic(it.MarkerPath, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }

        public static string NewId(string name)
        {
            var slug = new string((name ?? "").ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
            while (slug.Contains("--")) slug = slug.Replace("--", "-");
            slug = slug.Trim('-'); if (slug.Length > 40) slug = slug.Substring(0, 40).Trim('-');
            return (slug == "" ? "project" : slug) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        // ------------------------------------------------------------------ finding projects

        /// <summary>Every project under &lt;Lab&gt;\Projects (folders with _Catalyzer\catalyzer.json), sub-projects too.
        /// Folders starting with _ or . are never projects and never searched.</summary>
        public static List<Item> Scan(string labRoot, int maxDepth = 6)
        {
            var list = new List<Item>();
            var top = labRoot == null ? null : ProjectsDir(labRoot);
            if (top == null || !Directory.Exists(top)) return list;
            void Walk(string dir, int depth)
            {
                if (depth > maxDepth) return;
                string[] subs;
                try { subs = Directory.GetDirectories(dir); } catch { return; }
                foreach (var d in subs)
                {
                    var n = Path.GetFileName(d);
                    if (Skip(n)) continue;
                    try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                    if (Read(d) is Item it) list.Add(it);
                    Walk(d, depth + 1);
                }
            }
            Walk(top, 1);
            return list;
        }

        /// <summary>Never a project, never searched: Atlas's own folders (_), hidden ones (.), and app inboxes like
        /// Music\Bitwig\↓ Unsorted where DAWs drop new projects (folder marks, principles 07).</summary>
        public static bool Skip(string name) => Cabinet.Marks.Skip(name);   // _, . and the folder marks (⌬ ↑ ↓ ▤ ⧌, Settings)

        // ------------------------------------------------------------------ add a repo

        /// <summary>ADD TO THE LAB: &lt;Lab&gt;\Projects\Software\&lt;Name&gt; with its marker and starter folders, the repo's
        /// whole history as _Catalyzer\&lt;Name&gt;.bundle, read-only doc copies, and the repo's "vault" remote pointing at
        /// the bundle as its upstream. GitHub stays: each push saves to OneDrive, then GitHub. Nothing tracked in the
        /// repo changes (only .git/config gets the remote).</summary>
        public static async Task<Result> AddRepo(string repoFolder, string labRoot, string description = "", string type = "software", string groupId = null)
        {
            type = LabTypes.Find(type)?.Id ?? "software";
            var r = new Result();
            if (labRoot == null || !Directory.Exists(labRoot)) { r.Say = "SET THE LAB FOLDER FIRST  //  SETTINGS → THE LAB"; return r; }
            if (!Directory.Exists(Path.Combine(repoFolder, ".git"))) { r.Say = "NOT A PLAIN GIT FOLDER"; return r; }
            var repo = Path.GetFileName(repoFolder.TrimEnd('\\', '/'));
            var existing = Scan(labRoot).FirstOrDefault(x => string.Equals(x.Repo, repo, StringComparison.OrdinalIgnoreCase));
            var it = existing ?? new Item
            {
                Id = NewId(repo), Name = repo, Type = type, Description = description ?? "", Repo = repo, Git = true, Group = groupId,
                Created = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
                Folder = Path.Combine(ProjectsDir(labRoot), CategoryPath(type), Vault.SafeName(repo)),
            };
            if (existing == null && Directory.Exists(it.Folder) && Directory.EnumerateFileSystemEntries(it.Folder).Any())
            { r.Say = "THE LAB ALREADY HAS A FOLDER CALLED " + Path.GetFileName(it.Folder).ToUpperInvariant() + " THAT ISN'T THIS PROJECT  //  RENAME ONE FIRST"; return r; }
            foreach (var d in new[] { "", Path.GetFileName(it.MetaDir) }.Concat((LabTypes.Find(it.Type)?.LabFolders ?? Array.Empty<string>()).Where(x => x != "Backups")))
            {
                var p = Path.Combine(it.Folder, d);
                if (!Directory.Exists(p)) { Directory.CreateDirectory(p); r.Made.Add(d == "" ? Path.GetFileName(it.Folder) : d); }
            }
            Write(it);
            WriteReadme(it);
            var (ok, say) = await Vault.AdoptBundle(repoFolder, it.Bundle);
            r.Item = it;
            if (!ok) { r.Say = "THE FOLDER IS MADE, BUT THE HISTORY ISN'T SAVED YET: " + say; return r; }
            r.Ok = true;
            r.Say = (existing != null ? "ALREADY IN THE LAB, RECONNECTED" : "ADDED TO THE LAB") + "  //  " + RelTo(labRoot, it.Folder).ToUpperInvariant();
            return r;
        }

        // ------------------------------------------------------------------ a new (non-code) project

        /// <summary>NEW PROJECT for anything that isn't code: its folder under Projects\&lt;category&gt;, the marker, the type's
        /// starter folders and docs (README, ROADMAP, NOTES). Git is off.</summary>
        public static Result NewProject(string labRoot, string name, string type, string description, string parentFolder = null, string groupId = null)
        {
            var r = new Result();
            name = (name ?? "").Trim();
            if (labRoot == null || !Directory.Exists(labRoot)) { r.Say = "SET THE LAB FOLDER FIRST  //  SETTINGS → THE LAB"; return r; }
            if (name == "" || Vault.SafeName(name) != name) { r.Say = "GIVE IT A NAME (NO \\ / : * ? \" < > |)"; return r; }
            var t = LabTypes.Find(type) ?? LabTypes.Find("business");
            if (t.OnePerLab && Scan(labRoot).FirstOrDefault(i => i.Type == t.Id) is Item have) { r.Say = "THERE'S ALREADY A " + t.Label.ToUpperInvariant() + " PROJECT (" + have.Name.ToUpperInvariant() + "): ONE PER PERSON"; return r; }
            var parent = parentFolder ?? Path.Combine(ProjectsDir(labRoot), CategoryPath(t.Id));
            var it = new Item { Id = NewId(name), Name = name, Type = t.Id, Description = description ?? "", Group = groupId, Folder = Path.Combine(parent, name), Created = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz") };
            if (Directory.Exists(it.Folder) && Directory.EnumerateFileSystemEntries(it.Folder).Any()) { r.Say = "THERE'S ALREADY A FOLDER CALLED " + name.ToUpperInvariant() + " THERE"; return r; }
            Directory.CreateDirectory(it.Folder);
            foreach (var d in t.LabFolders ?? Array.Empty<string>()) { Directory.CreateDirectory(Path.Combine(it.Folder, d)); r.Made.Add(d); }
            Write(it);
            WriteReadme(it);
            void Doc(string file, string text) { var f = Path.Combine(it.Folder, file); if (!File.Exists(f)) { File.WriteAllText(f, text, new UTF8Encoding(false)); r.Made.Add(file); } }
            Doc("ROADMAP.md", "# " + name + " roadmap\n\n## Now\n\n## Next\n\n## Later\n");
            Doc("NOTES.md", "# " + name + " notes\n\n");
            r.Ok = true; r.Item = it;
            r.Say = "MADE " + RelTo(labRoot, it.Folder).ToUpperInvariant();
            return r;
        }

        private static void WriteReadme(Item it)
        {
            var f = Path.Combine(it.Folder, "README.md");
            if (File.Exists(f)) return;
            var t = LabTypes.LabelOf(it.Type) ?? it.Type;
            File.WriteAllText(f, "# " + it.Name + "\n\n" + (it.Description != "" ? it.Description + "\n\n" : "") +
                "A " + t.ToLowerInvariant() + " project in The Lab." + (it.IsCode ? " Its code is the software project `" + it.Repo + "` in the source folder; its whole history is `" + Path.GetFileName(it.MetaDir) + "\\" + Path.GetFileName(it.Bundle) + "` (restore anywhere: `git clone`). The docs in `" + Path.GetFileName(it.MetaDir) + "\\docs` are copies: edit the real ones in the project." : "") + "\n",
                new UTF8Encoding(false));
        }

        // ------------------------------------------------------------------ GitHub: zip, break the link

        /// <summary>A dated zip of the whole repo (history included; build output and scratch left out) in _Catalyzer\backups.</summary>
        public static (bool ok, string say, string zip) Zip(string repoFolder, Item it)
        {
            try
            {
                var dir = Path.Combine(it.MetaDir, "backups");
                Directory.CreateDirectory(dir);
                var zip = Path.Combine(dir, Vault.SafeName(it.Name) + "-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".zip");
                var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "node_modules", "_devSpace", ".vs" };
                var tmp = zip + ".part";
                using (var fs = File.Create(tmp))
                using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    void Add(string d)
                    {
                        foreach (var f in Directory.GetFiles(d))
                        {
                            var rel = Path.GetRelativePath(repoFolder, f);
                            try { z.CreateEntryFromFile(f, rel.Replace('\\', '/'), CompressionLevel.Optimal); } catch (IOException) { }
                        }
                        foreach (var s in Directory.GetDirectories(d)) if (!skip.Contains(Path.GetFileName(s))) Add(s);
                    }
                    Add(repoFolder);
                }
                File.Move(tmp, zip);
                return (true, "ZIPPED  //  " + Path.GetFileName(zip).ToUpperInvariant() + " (" + Vault.Size(new FileInfo(zip).Length) + ")", zip);
            }
            catch (Exception ex) { return (false, "ZIP FAILED: " + ex.Message, null); }
        }

        /// <summary>BREAK THE GITHUB LINK: a zip first, then every remote but the vault is removed. The repo on GitHub is
        /// left as it is (retire or delete it there yourself).</summary>
        public static async Task<(bool ok, string say)> BreakGitHub(string repoFolder, Item it, bool zipFirst = true)
        {
            var (_, up) = await GitHub.Git(repoFolder, "rev-parse --abbrev-ref --symbolic-full-name @{u}", 15000);
            if (!up.Trim().StartsWith(Vault.Remote + "/")) return (false, "ONEDRIVE ISN'T THIS PROJECT'S UPSTREAM YET  //  ADD IT TO THE LAB FIRST");
            string said = "";
            if (zipFirst) { var z = Zip(repoFolder, it); if (!z.ok) return (false, z.say); said = z.say + "  //  "; }
            var (_, remotes) = await GitHub.Git(repoFolder, "remote", 15000);
            var gone = new List<string>();
            foreach (var rm in remotes.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x != "" && x != Vault.Remote))
            {
                var (c, o) = await GitHub.Git(repoFolder, "remote remove \"" + rm + "\"", 15000);
                if (c != 0) return (false, said + "COULDN'T REMOVE " + rm.ToUpperInvariant() + ": " + GitHub.First(o));
                gone.Add(rm);
            }
            return (true, said + (gone.Count == 0 ? "NO GITHUB LINK TO BREAK" : "GITHUB LINK BROKEN  //  PUSHES GO TO ONEDRIVE ONLY  //  THE GITHUB REPO IS LEFT AS IT IS"));
        }

        // ------------------------------------------------------------------ the other PC

        /// <summary>GET: a code project that isn't on this PC, cloned from its bundle into the source folder.</summary>
        public static Task<(bool ok, string say)> Get(Item it, string sourceRoot) =>
            !File.Exists(it.Bundle) ? Task.FromResult((false, "NO HISTORY FILE IN ITS _CATALYZER FOLDER YET")) : Vault.Get(it.Bundle, Path.Combine(sourceRoot, it.Repo));

        public static string RelTo(string root, string path) => Path.GetRelativePath(root, path);
    }
}
