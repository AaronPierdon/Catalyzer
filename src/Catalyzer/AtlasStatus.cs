using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Catalyzer.Cabinet;
using Catalyzer.Lab;

namespace Catalyzer
{
    /// <summary>
    /// The mesh (2.19): every computer publishes what it sees, nobody shares a file.
    /// Each PC (its agent, or the app when no agent runs) writes <c>&lt;Atlas&gt;\⌬ Status\&lt;COMPUTER&gt;.json</c> every few
    /// minutes: when, which app version, whether its agent runs, what's waiting in the Remote Inbox, and every Lab project
    /// with its state on that PC (on this PC or not, branch, changes, ahead / behind its backup, its GitHub repo).
    /// &lt;Atlas&gt; is the folder that holds the Lab (and the Codex, the Warehouse). One file per computer, so OneDrive never
    /// sees two writers on one file; Atlas Remote and every Catalyzer read them all and merge. No database, no server:
    /// a rebuildable cache, like every index in Atlas. A computer that's off just shows when it last checked in.
    /// </summary>
    public static class AtlasStatus
    {
        public const int Version = 1;

        public static string AtlasRoot()
        {
            var lab = new LabRoot { Rel = Prefs.Value.LabPath, Drive = Prefs.Value.LabDrive ?? "personal" }.Local();
            return string.IsNullOrEmpty(lab) ? null : Path.GetDirectoryName(lab.TrimEnd('\\'));
        }

        /// <summary>The Status folder next to the Lab: an existing one whatever its mark ("⌬ Status", "Status"), else made with the app-data mark.</summary>
        public static string Folder(bool make)
        {
            var root = AtlasRoot();
            if (root == null || !Directory.Exists(root)) return null;
            try
            {
                foreach (var d in Directory.EnumerateDirectories(root))
                {
                    var n = Path.GetFileName(d);
                    var plain = new string(n.SkipWhile(c => !char.IsLetterOrDigit(c)).ToArray()).Trim();
                    if (string.Equals(plain, "Status", StringComparison.OrdinalIgnoreCase)) return d;
                }
            }
            catch { }
            if (!make) return null;
            string mark; try { Marks.Set(Prefs.Value.FolderMarks, Prefs.Value.OldMarks); mark = Marks.Of(Marks.Kind.AppData); } catch { mark = "⌬"; }
            var dir = Path.Combine(root, (string.IsNullOrEmpty(mark) ? "" : mark + " ") + "Status");
            try { Directory.CreateDirectory(dir); return dir; } catch { return null; }
        }

        public static string Machine => Environment.MachineName.ToUpperInvariant();

        /// <summary>Write this computer's file. Never throws; returns the path written, or null.</summary>
        public static async Task<string> Write(bool agent, int inboxWaiting, string error = null)
        {
            try
            {
                var dir = Folder(make: true);
                if (dir == null) return null;
                var lab = new LabRoot { Rel = Prefs.Value.LabPath, Drive = Prefs.Value.LabDrive ?? "personal" }.Local();
                var items = lab != null && Directory.Exists(lab) ? LabV2.Scan(lab) : new List<LabV2.Item>();
                var roots = Prefs.Value.Roots.Where(Directory.Exists).ToList();
                var projects = new JsonArray();
                foreach (var it in items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var o = new JsonObject
                    {
                        ["name"] = it.Name, ["id"] = it.Id, ["type"] = it.Type, ["group"] = it.Group,
                        ["lab"] = lab != null ? LabV2.RelTo(lab, it.Folder) : it.Folder,
                    };
                    if (it.IsCode)
                    {
                        o["repo"] = it.Repo;
                        var here = roots.Select(r => Path.Combine(r, it.Repo)).FirstOrDefault(d => Directory.Exists(Path.Combine(d, ".git")));
                        o["here"] = here != null;
                        if (here != null) await Git(here, o);
                    }
                    projects.Add(o);
                }
                var st = new JsonObject
                {
                    ["v"] = Version, ["machine"] = Machine, ["at"] = DateTime.Now.ToString("o"),
                    ["app"] = typeof(AtlasStatus).Assembly.GetName().Version?.ToString(3), ["agent"] = agent,
                    ["inboxWaiting"] = inboxWaiting, ["error"] = error, ["projects"] = projects,
                };
                var file = Path.Combine(dir, Machine + ".json");
                var tmp = Path.Combine(dir, "." + Machine + ".json.tmp");
                File.WriteAllText(tmp, st.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tmp, file, true);
                return file;
            }
            catch (Exception ex) { Log.Write("atlas status: " + ex.Message); return null; }
        }

        /// <summary>Branch, changed files, ahead / behind its upstream (no fetch: what this PC knows), GitHub repo.</summary>
        private static async Task Git(string dir, JsonObject o)
        {
            try
            {
                var s = await GitHub.Git(dir, "status --porcelain=v2 --branch", 15000);
                if (s.code != 0) return;
                int changed = 0, ahead = 0, behind = 0; string branch = null;
                foreach (var l in s.output.Split('\n').Select(x => x.TrimEnd('\r')))
                {
                    if (l.StartsWith("# branch.head ")) branch = l.Substring(14);
                    else if (l.StartsWith("# branch.ab "))
                    {
                        var p = l.Substring(12).Split(' ');
                        if (p.Length == 2) { int.TryParse(p[0].TrimStart('+'), out ahead); int.TryParse(p[1].TrimStart('-'), out behind); }
                    }
                    else if (l.Length > 0 && !l.StartsWith("#")) changed++;
                }
                o["branch"] = branch; o["changed"] = changed; o["ahead"] = ahead; o["behind"] = behind;
                var url = await GitHub.Git(dir, "config --get remote.origin.url", 5000);
                if (url.code == 0) o["github"] = GitHub.Key(url.output.Trim());
            }
            catch { }
        }

        /// <summary>One computer's file, read.</summary>
        public sealed class Peer
        {
            public string Machine, App, Error, File;
            public DateTime At;
            public bool Agent;
            public int InboxWaiting, Projects, Here, Changed, Ahead, Behind;
            public bool Me => string.Equals(Machine, AtlasStatus.Machine, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Every computer's file in the Status folder (newest first). Bad files are skipped.</summary>
        public static List<Peer> Read()
        {
            var list = new List<Peer>();
            var dir = Folder(make: false);
            if (dir == null) return list;
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir, "*.json"))
                {
                    try
                    {
                        if (JsonNode.Parse(System.IO.File.ReadAllText(f)) is not JsonObject o) continue;
                        var p = new Peer { File = f, Machine = o["machine"]?.GetValue<string>() ?? Path.GetFileNameWithoutExtension(f), App = o["app"]?.GetValue<string>(), Error = o["error"]?.GetValue<string>() };
                        DateTime.TryParse(o["at"]?.GetValue<string>(), out p.At);
                        try { p.Agent = o["agent"]?.GetValue<bool>() ?? false; } catch { }
                        try { p.InboxWaiting = o["inboxWaiting"]?.GetValue<int>() ?? 0; } catch { }
                        if (o["projects"] is JsonArray a)
                        {
                            p.Projects = a.Count;
                            foreach (var x in a.OfType<JsonObject>())
                            {
                                if (x["here"]?.GetValue<bool>() == true) p.Here++;
                                try { if ((x["changed"]?.GetValue<int>() ?? 0) > 0) p.Changed++; } catch { }
                                try { if ((x["ahead"]?.GetValue<int>() ?? 0) > 0) p.Ahead++; } catch { }
                                try { if ((x["behind"]?.GetValue<int>() ?? 0) > 0) p.Behind++; } catch { }
                            }
                        }
                        list.Add(p);
                    }
                    catch { }
                }
            }
            catch { }
            return list.OrderByDescending(p => p.At).ToList();
        }
    }
}
