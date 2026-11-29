using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Catalyzer.Lab
{
    /// <summary>
    /// The Lab repo (ROADMAP R31): one small private repo, "TheLab" in the source folder, for The Lab itself.
    /// - lab.json: the groups per type (repo, Lab path, GitHub address: what another PC needs to attach them), and
    ///   Lab-wide settings that follow Aaron across PCs (the Lab root, guardrails).
    /// - index.json: every project's id, name, type, parent, group, where it lives, its GitHub address and when it last
    ///   changed: the phone's cache (R19).
    /// Neither is ever the truth for who belongs where (each project's own catalyzer.json is); both are rebuilt from the
    /// board, written only when something changed, and committed alone (the two files) and pushed.
    /// Nothing personal in it (principles 05 rule 12): places are "source:&lt;folder&gt;" or "lab:&lt;path&gt;", never C:\Users\...
    /// </summary>
    public static class LabRepo
    {
        public const string Name = "TheLab";
        public const string Id = "the-lab";
        private static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static string Folder(string sourceRoot) => Path.Combine(sourceRoot, Name);
        public static bool Exists(string sourceRoot) => Directory.Exists(Path.Combine(Folder(sourceRoot), ".git"));

        public sealed class Entry
        {
            public string Id, Name, Type, Parent, Group, Where, GitHub;
            public DateTime? Changed;
        }

        /// <summary>lab.json's text (stable: sorted, no timestamps, so an unchanged Lab writes the same bytes).</summary>
        /// <summary>The settings kept in lab.json (null if there's no Lab repo or no settings in it yet).</summary>
        public static LabSettings ReadSettings(string sourceRoot)
        {
            try
            {
                var f = Path.Combine(Folder(sourceRoot), "lab.json");
                if (!File.Exists(f)) return null;
                return JsonNode.Parse(File.ReadAllText(f)) is JsonObject o && o["settings"] is JsonObject s ? LabSettings.FromJson(s) : null;
            }
            catch { return null; }
        }

        public static string LabJson(string labRel, IEnumerable<Entry> all, LabSettings settings = null)
        {
            var groups = new JsonArray();
            foreach (var g in all.Where(e => e.Group != null).OrderBy(e => e.Type).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                groups.Add(new JsonObject { ["id"] = g.Id, ["name"] = g.Name, ["type"] = g.Type, ["kind"] = g.Group, ["lab"] = g.Where?.StartsWith("lab:") == true ? g.Where.Substring(4) : null, ["github"] = g.GitHub });
            var o = new JsonObject
            {
                ["about"] = "The Lab's own settings and group list. A cache, rebuilt from each project's catalyzer.json; never the truth.",
                ["labRoot"] = labRel,
                ["guardrails"] = new JsonObject { ["reposWarn"] = LabTypes.RepoWarn, ["reposRed"] = LabTypes.RepoRed, ["groupWarnMB"] = LabTypes.GroupWarnBytes / (1024 * 1024), ["groupRedMB"] = LabTypes.GroupRedBytes / (1024 * 1024) },
                ["groups"] = groups,
                ["settings"] = (settings ?? LabSettings.Current).ToJson(),
            };
            return o.ToJsonString(Opt) + "\n";
        }

        public static string IndexJson(IEnumerable<Entry> all)
        {
            var arr = new JsonArray();
            foreach (var e in all.OrderBy(e => e.Id, StringComparer.Ordinal))
                arr.Add(new JsonObject
                {
                    ["id"] = e.Id, ["name"] = e.Name, ["type"] = e.Type, ["parent"] = e.Parent, ["group"] = e.Group,
                    ["where"] = e.Where, ["github"] = e.GitHub, ["changed"] = e.Changed?.ToUniversalTime().ToString("yyyy-MM-dd"),
                });
            return new JsonObject { ["about"] = "Every project in The Lab (a cache for the phone; rebuilt from the files).", ["projects"] = arr }.ToJsonString(Opt) + "\n";
        }

        /// <summary>Make TheLab: folder, README, catalyzer.json, the two files, first commit, the remote (GitHub, or a
        /// test bare repo) and push. Returns null when fine, else why not.</summary>
        public static async Task<string> Create(string sourceRoot, string labJson, string indexJson, Func<string, string, bool, Task<GitHub.Repo>> gitHubCreate, string testRemote = null)
        {
            var dir = Folder(sourceRoot);
            if (Directory.Exists(dir)) return "A FOLDER CALLED " + Name.ToUpperInvariant() + " IS ALREADY IN " + sourceRoot.ToUpperInvariant();
            Directory.CreateDirectory(dir);
            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(Path.Combine(dir, "README.md"), "# The Lab\n\nThe Lab's own repo: `lab.json` (its groups and settings that follow you across PCs) and `index.json`\n(every project, for the phone). Both are written by The Lab and rebuilt from each project's `catalyzer.json`:\nnever edit them by hand, never treat them as the truth.\n", utf8);
            LabManifest.Set(dir, new Dictionary<string, JsonNode> { ["name"] = "The Lab", ["description"] = "The Lab's own repo: groups, settings, the index", [LabManifest.KeyId] = Id, ["hidden"] = "true" });
            File.WriteAllText(Path.Combine(dir, "lab.json"), labJson, utf8);
            File.WriteAllText(Path.Combine(dir, "index.json"), indexJson, utf8);
            foreach (var a in new[] { "init -q -b main", "add -A", "commit -q -m \"The Lab: its own repo (groups, settings, index)\"" })
            {
                var (c, o) = await GitHub.Git(dir, a);
                if (c != 0) return "GIT " + a.Split(' ')[0].ToUpperInvariant() + ": " + GitHub.First(o).ToUpperInvariant();
            }
            string remote = testRemote;
            if (testRemote != null) { var b = await GitHub.Git(null, "init -q --bare \"" + testRemote + "\""); if (b.code != 0) return "TEST REMOTE: " + GitHub.First(b.output); }
            else if (gitHubCreate != null) remote = (await gitHubCreate(Name, "The Lab's own repo: groups, settings, the index", true)).CloneUrl;
            if (remote != null)
            {
                var ra = await GitHub.Git(dir, "remote add origin \"" + remote + "\""); if (ra.code != 0) return "REMOTE: " + GitHub.First(ra.output);
                var pu = await GitHub.Git(dir, "push -q -u origin main", 300000); if (pu.code != 0) return "PUSH: " + GitHub.First(pu.output);
            }
            return null;
        }

        /// <summary>Write the two files if they changed; commit just them; fast-forward from GitHub first and push only
        /// the plain case. Returns what happened (null = nothing to do).</summary>
        public static async Task<string> Update(string sourceRoot, string labJson, string indexJson)
        {
            var dir = Folder(sourceRoot);
            if (!Exists(sourceRoot)) return null;
            bool hasRemote = (await GitHub.Git(dir, "remote")).output.Split('\n').Any(l => l.Trim() == "origin");
            if (hasRemote)
            {
                await GitHub.Git(dir, "fetch -q origin", 60000);
                await GitHub.Git(dir, "merge -q --ff-only @{u}", 60000);   // a refusal is fine: we push only the plain case below
            }
            var utf8 = new UTF8Encoding(false);
            bool changed = false;
            foreach (var (f, text) in new[] { ("lab.json", labJson), ("index.json", indexJson) })
            {
                var p = Path.Combine(dir, f);
                if (File.Exists(p) && File.ReadAllText(p) == text) continue;
                LabManifest.WriteAtomic(p, text);
                changed = true;
            }
            if (!changed) return null;
            var c = await GitHub.Git(dir, "commit -q -m \"The Lab: index and groups updated\" -- lab.json index.json");
            if (c.code != 0)
            {
                var add = await GitHub.Git(dir, "add -- lab.json index.json");
                c = add.code == 0 ? await GitHub.Git(dir, "commit -q -m \"The Lab: index and groups updated\" -- lab.json index.json") : add;
                if (c.code != 0) return "THE LAB REPO: COMMIT FAILED: " + GitHub.First(c.output);
            }
            if (!hasRemote) return "THE LAB REPO UPDATED";
            var p2 = await GitHub.Git(dir, "push -q", 120000);
            return p2.code == 0 ? "THE LAB REPO UPDATED + PUSHED" : "THE LAB REPO UPDATED (NOT PUSHED: " + GitHub.First(p2.output) + ")";
        }
    }
}
