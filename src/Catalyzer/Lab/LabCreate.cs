using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Catalyzer.Sdk;

namespace Catalyzer.Lab
{
    /// <summary>Where The Lab keeps project files: a folder inside OneDrive (path relative to the OneDrive root).</summary>
    public sealed class LabRoot
    {
        /// <summary>"[+] Me/The New Lab" (forward slashes, relative to the OneDrive root).</summary>
        public string Rel;
        /// <summary>"personal" or "business".</summary>
        public string Drive = "personal";
        /// <summary>For tests: a plain local folder used instead of OneDrive (no Graph, no registry).</summary>
        public string LocalOverride;

        public bool IsSet => LocalOverride != null || !string.IsNullOrWhiteSpace(Rel);
        public string Local() => LocalOverride ?? (Rel == null ? null : OneDrive.ToLocal(OneDrive.LocalRoot(Drive), Rel));
        public override string ToString() => LocalOverride ?? ("OneDrive/" + Rel);
    }

    /// <summary>
    /// NEW CODE PROJECT, without the UI: check everything first, then make the repo from the principles' templates,
    /// the first commit, and the GitHub repo and push if asked. What's done stays done if a later step fails (nothing
    /// is undone or deleted); the result says what happened. Adding it to The Lab is <see cref="LabV2.AddRepo"/>.
    /// </summary>
    public sealed class LabCreate
    {
        public sealed class Plan
        {
            public string Name, Description = "", Type = "software";
            public bool Code = true, Private = true, GitHub = false;
            /// <summary>Where the repo folder goes (the source folder, e.g. source\repos).</summary>
            public string SourceRoot;
            public string PrinciplesDir;
            /// <summary>Ids already used (the new one avoids them).</summary>
            public IReadOnlyCollection<string> TakenIds = Array.Empty<string>();
            /// <summary>For tests: push to this local bare repo instead of creating one on GitHub.</summary>
            public string TestRemote;
        }

        /// <summary>One line of progress: a step key (same key = same line), its text, and how it went.</summary>
        public delegate void Progress(string step, string text, Tone tone, bool busy);

        public sealed class Outcome
        {
            public bool Ok;
            public string Id, Folder, GitHubUrl, Version, Error;
            public List<string> Warnings = new List<string>();
        }

        private readonly Plan _p;
        private readonly Progress _say;
        public LabCreate(Plan plan, Progress say) { _p = plan; _say = say ?? ((a, b, c, d) => { }); }

        public string Folder => Path.Combine(_p.SourceRoot ?? "", _p.Name ?? "");

        // ------------------------------------------------------------------ 1. checks (nothing is made until all pass)

        /// <summary>Every check that doesn't need the network. Null when fine, else what's wrong (capitals).</summary>
        public string CheckLocal()
        {
            var name = _p.Name?.Trim();
            if (LabTypes.NameProblem(name) is string np) return np;
            if (LabTypes.Find(_p.Type) == null) return "PICK A TYPE";
            if (string.IsNullOrEmpty(_p.SourceRoot) || !Directory.Exists(_p.SourceRoot)) return "THE SOURCE FOLDER ISN'T THERE: " + (_p.SourceRoot ?? "(NOT SET)").ToUpperInvariant();
            if (Directory.Exists(Folder) || File.Exists(Folder)) return "A FOLDER CALLED " + name.ToUpperInvariant() + " IS ALREADY IN " + _p.SourceRoot.ToUpperInvariant();
            if (_p.PrinciplesDir == null || !File.Exists(Path.Combine(_p.PrinciplesDir, "VERSION"))) return "CAN'T FIND THE PRINCIPLES' TEMPLATES (REINSTALL CATALYZER)";
            return null;
        }

        /// <summary>The check that asks GitHub: the repo name is free.</summary>
        public async Task<string> CheckRemote(Func<string, Task<bool>> gitHubHas, CancellationToken ct = default)
        {
            if (_p.GitHub && _p.TestRemote == null && gitHubHas != null)
            {
                _say("check", "CHECKING GITHUB...", Tone.Select, true);
                try { if (await gitHubHas(_p.Name)) return "GITHUB ALREADY HAS A REPO CALLED " + _p.Name.ToUpperInvariant(); }
                catch (Exception ex) { return "GITHUB: " + ex.Message.ToUpperInvariant() + "  //  OR SWITCH 'GITHUB' OFF"; }
            }
            return null;
        }

        // ------------------------------------------------------------------ 2. making it

        public async Task<Outcome> Run(Func<string, Task<bool>> gitHubHas, Func<string, string, bool, Task<GitHub.Repo>> gitHubCreate, CancellationToken ct = default)
        {
            var o = new Outcome();
            _p.Name = _p.Name?.Trim();
            _p.Description = (_p.Description ?? "").Trim();
            var type = LabTypes.Find(_p.Type);
            if (CheckLocal() is string bad) { _say("check", bad, Tone.Warn, false); o.Error = bad; return o; }
            if (await CheckRemote(gitHubHas, ct) is string bad2) { _say("check", bad2, Tone.Warn, false); o.Error = bad2; return o; }
            _say("check", "CHECKS PASSED", Tone.Ok, false);

            var dir = Folder;
            o.Folder = dir;
            o.Id = LabTypes.NewId(_p.Name, _p.TakenIds);
            try
            {
                // the folder, from the templates
                _say("folder", "MAKING THE FOLDER FROM THE TEMPLATES...", Tone.Select, true);
                o.Version = File.ReadAllText(Path.Combine(_p.PrinciplesDir, "VERSION")).Trim();
                Scaffold(dir, _p, type, o.Version);
                LabManifest.Set(dir, new Dictionary<string, JsonNode>
                {
                    [LabManifest.KeyId] = o.Id,
                    [LabManifest.KeyType] = type.Id,
                    [LabManifest.KeyCode] = _p.Code,
                });
                _say("folder", "FOLDER READY  //  " + dir.ToUpperInvariant(), Tone.Ok, false);

                // the first commit
                _say("commit", "FIRST COMMIT...", Tone.Select, true);
                var msg = _p.Name + ": a new " + type.Label.ToLowerInvariant() + " project, started in The Lab from the principles' templates (" + o.Version + ")";
                foreach (var a in new[] { "init -q -b main", "add -A", "commit -q -m \"" + msg.Replace("\"", "'") + "\"" })
                {
                    var (c, outp) = await GitHub.Git(dir, a);
                    if (c != 0) throw new Exception("git " + a.Split(' ')[0] + ": " + GitHub.First(outp));
                }
                _say("commit", "FIRST COMMIT DONE", Tone.Ok, false);

                // GitHub (or the test remote)
                if (_p.TestRemote != null)
                {
                    _say("github", "PUSHING TO THE TEST REMOTE...", Tone.Select, true);
                    var init = await GitHub.Git(null, "init -q --bare \"" + _p.TestRemote + "\"");
                    if (init.code != 0) throw new Exception("test remote: " + GitHub.First(init.output));
                    await Push(dir, _p.TestRemote);
                    _say("github", "PUSHED TO THE TEST REMOTE", Tone.Ok, false);
                }
                else if (_p.GitHub)
                {
                    _say("github", "CREATING " + _p.Name.ToUpperInvariant() + " ON GITHUB" + (_p.Private ? " (PRIVATE)" : "") + "...", Tone.Select, true);
                    var repo = await gitHubCreate(_p.Name, _p.Description, _p.Private);
                    o.GitHubUrl = repo.HtmlUrl;
                    await Push(dir, repo.CloneUrl);
                    _say("github", "ON GITHUB  //  " + repo.HtmlUrl.ToUpperInvariant(), Tone.Ok, false);
                }
            }
            catch (Exception ex)
            {
                o.Error = ex.Message;
                _say("error", ex.Message.ToUpperInvariant(), Tone.Danger, false);
                return o;
            }

            o.Ok = true;
            return o;
        }

        private static async Task Push(string dir, string remote)
        {
            var add = await GitHub.Git(dir, "remote add origin \"" + remote + "\"");
            if (add.code != 0) throw new Exception("remote: " + GitHub.First(add.output));
            var push = await GitHub.Git(dir, "push -q -u origin main", 300000);
            if (push.code != 0) throw new Exception("push: " + GitHub.First(push.output));
        }

        // ------------------------------------------------------------------ the templates

        /// <summary>
        /// The new repo from the principles' templates. Every type: README, CLAUDE.md, catalyzer.json, .gitignore,
        /// .catalyzer-principles, docs/NOTES, SUMMARY, HANDOFF, ROADMAP. With code: the software template's CLAUDE.md
        /// and catalyzer.json (build / install buttons), ARCHITECTURE, tools\ and src\.
        /// </summary>
        public static void Scaffold(string dir, Plan p, LabType type, string version)
        {
            var t = Path.Combine(p.PrinciplesDir, "templates");
            var name = p.Name; var what = string.IsNullOrWhiteSpace(p.Description) ? name : p.Description.Trim();
            const string labShown = "(added from its card: right-click → Add to The Lab)";
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Path.Combine(dir, "docs"));
            if (p.Code) { Directory.CreateDirectory(Path.Combine(dir, "tools")); Directory.CreateDirectory(Path.Combine(dir, "src")); }
            string Fill(string s) => s.Replace("<App>", name).Replace("<Type>", type.Label).Replace("<Lab>", labShown)
                                     .Replace("<one line: what it is>", what)
                                     .Replace("<one paragraph. The full feature list is in docs/SUMMARY.md>", what + " The full feature list is in docs/SUMMARY.md.")
                                     .Replace("<one paragraph. The full picture is in docs/SUMMARY.md>", what + " The full picture is in docs/SUMMARY.md.")
                                     .Replace("<who it's for, the problem it solves, what using it is like>", what);
            var utf8 = new UTF8Encoding(false);
            void Copy(string from, string to)
            {
                var src = Path.Combine(t, from);
                if (File.Exists(src)) File.WriteAllText(Path.Combine(dir, to), Fill(File.ReadAllText(src)), utf8);
            }
            Copy("CLAUDE.md", "CLAUDE.md");
            Copy(".gitignore", ".gitignore");
            if (p.Code) Copy("catalyzer.json", "catalyzer.json");
            else LabManifest.WriteAtomic(Path.Combine(dir, "catalyzer.json"), new JsonObject { ["name"] = name, ["description"] = what }.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
            var docs = p.Code ? new[] { "SUMMARY", "ARCHITECTURE", "HANDOFF", "ROADMAP" } : new[] { "SUMMARY", "HANDOFF", "ROADMAP" };
            foreach (var d in docs) Copy(d + ".md", Path.Combine("docs", d + ".md"));
            if (p.Code && Directory.Exists(Path.Combine(t, "tools")))
                foreach (var f in Directory.GetFiles(Path.Combine(t, "tools")))
                    File.WriteAllText(Path.Combine(dir, "tools", Path.GetFileName(f)), Fill(File.ReadAllText(f)), utf8);
            File.WriteAllText(Path.Combine(dir, ".catalyzer-principles"), version + "\n", utf8);
            File.WriteAllText(Path.Combine(dir, "README.md"),
                "# " + name + "\n\n" + (string.IsNullOrWhiteSpace(p.Description) ? "" : p.Description.Trim() + "\n\n") +
                "A " + type.Label.ToLowerInvariant() + " project, started on " + DateTime.Now.ToString("yyyy-MM-dd") + ". Follows the Catalyzer Development Principles " + version + ".\n" +
                (p.Code ? "How to build, install and run: see CLAUDE.md (Build / install / run).\n" : "Its documents are in `docs/`.\n"), utf8);
            var notes = new Notes(dir);
            if (!notes.Exists) notes.Create(name);
        }
    }
}
