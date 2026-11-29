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
        /// <summary>A Lab path ("Hardware/MOSS-HW") on this PC.</summary>
        public string LocalOf(string rel) => Local() is string l ? OneDrive.ToLocal(l, rel) : null;
        public bool Cloud => LocalOverride == null;
        public override string ToString() => LocalOverride ?? ("OneDrive/" + Rel);
    }

    /// <summary>A project's Lab folder: made in the cloud through Graph when signed in (the OneDrive client then brings
    /// it down, pinned like its parent), else made in the synced local folder (the client takes it up).</summary>
    public static class LabFolder
    {
        public sealed class Result { public string How, WebUrl, Local; public bool Existed; }

        /// <summary>The note in a project's Lab folder (README.md): what it is, its type, where its repo is. OneDrive's search
        /// finds a project by the words in it ("moss propagation") and shows its folder. Never replaces one that's there.</summary>
        public static string Note(string name, string type, string description, string repo, string parent) =>
            "# " + name + "\n\n" + (string.IsNullOrWhiteSpace(description) ? "" : description.Trim() + "\n\n") +
            "A " + (LabTypes.LabelOf(type) ?? "Lab").ToLowerInvariant() + " project in The Lab" + (parent != null ? ", inside " + parent : "") + ". This folder holds its files of every kind;\n" +
            "its documents (plans, notes, roadmap) are in its repo: " + (repo ?? "(not on GitHub yet)") + ".\n\nStarted " + DateTime.Now.ToString("yyyy-MM-dd") + ".\n";

        public static async Task WriteNote(LabRoot lab, string rel, string text, bool signedIn, CancellationToken ct = default)
        {
            if (lab.Cloud && signedIn)
            {
                var it = await OneDrive.ItemByPath(OneDrive.Join(lab.Rel, rel), ct);
                if (it != null) { await OneDrive.UploadTextIfMissing(it.Id, "README.md", text, ct); return; }
            }
            var local = lab.LocalOf(rel);
            if (local != null && Directory.Exists(local) && !File.Exists(Path.Combine(local, "README.md")))
                File.WriteAllText(Path.Combine(local, "README.md"), text, new UTF8Encoding(false));
        }

        /// <summary>Is there something by that name in the Lab already? Cloud when signed in, local otherwise.</summary>
        public static async Task<bool> Exists(LabRoot lab, string name, bool signedIn, CancellationToken ct = default)
        {
            if (lab.LocalOf(name) is string l && (Directory.Exists(l) || File.Exists(l))) return true;
            if (lab.Cloud && signedIn) return await OneDrive.ItemByPath(OneDrive.Join(lab.Rel, name), ct) != null;
            return false;
        }

        /// <summary>Make &lt;Lab&gt;/&lt;rel&gt; ("Hardware/MOSS-HW", parents included) and its starter folders. An existing
        /// folder is reused (so a retry after a half-finished run completes it); nothing is deleted or overwritten.</summary>
        public static async Task<Result> Create(LabRoot lab, string name, IEnumerable<string> subfolders, bool signedIn, CancellationToken ct = default)
        {
            if (!lab.IsSet) throw new InvalidOperationException("no Lab folder set (Settings → The Lab)");
            if (LabTypes.LabPath(name) is not string rel) throw new ArgumentException("not a Lab path: " + name);
            name = rel;
            var subs = (subfolders ?? Enumerable.Empty<string>()).Where(s => LabManifest.LabFolderName(s) != null).ToList();

            if (lab.Cloud && signedIn)
            {
                var root = await OneDrive.ItemByPath(lab.Rel, ct) ?? throw new IOException("the Lab folder isn't in OneDrive: " + lab.Rel);
                if (!root.IsFolder) throw new IOException(lab.Rel + " is a file in OneDrive, not a folder");
                OneDrive.Item item = root; bool existed = true;
                foreach (var seg in OneDrive.Segments(rel)) (item, existed) = await OneDrive.CreateFolder(item.Id, seg, reuse: true, ct);
                foreach (var s in subs) await OneDrive.CreateFolder(item.Id, s, reuse: true, ct);
                return new Result { How = "cloud", WebUrl = item.WebUrl, Local = lab.LocalOf(name), Existed = existed };
            }

            var local = lab.LocalOf(name) ?? throw new IOException("OneDrive isn't set up on this PC, and you're not signed in to it");
            if (!Directory.Exists(lab.Local())) throw new IOException("the Lab folder isn't on this PC: " + lab.Local());
            if (File.Exists(local)) throw new IOException(name + " is a file in the Lab, not a folder");
            bool had = Directory.Exists(local);
            Directory.CreateDirectory(local);
            foreach (var s in subs) Directory.CreateDirectory(Path.Combine(local, s));
            return new Result { How = "local", Local = local, Existed = had };
        }
    }

    /// <summary>
    /// NEW PROJECT, without the UI: check everything first, then make the repo from the principles' templates (by
    /// type), the first commit, the GitHub repo and push, its topics, and its Lab folder. What's done stays done if a
    /// later step fails (nothing is undone or deleted); the result says what happened. The dialog and the --labtest run
    /// both drive this.
    /// </summary>
    public sealed class LabCreate
    {
        public sealed class Plan
        {
            public string Name, Description = "", Type = "software", Parent;
            public bool Code = true, Private = true, GitHub = true, LabFolder = true;
            /// <summary>Where the repo folder goes (the source folder, e.g. source\repos).</summary>
            public string SourceRoot;
            public string PrinciplesDir;
            public LabRoot Lab;
            /// <summary>Ids already used on the board, and the ids a parent may be (with their names).</summary>
            public IReadOnlyCollection<string> TakenIds = Array.Empty<string>();
            public IReadOnlyDictionary<string, string> Parents = new Dictionary<string, string>();
            public bool SignedInToOneDrive;
            /// <summary>For tests: push to this local bare repo instead of creating one on GitHub.</summary>
            public string TestRemote;
        }

        /// <summary>One line of progress: a step key (same key = same line), its text, and how it went.</summary>
        public delegate void Progress(string step, string text, Tone tone, bool busy);

        public sealed class Outcome
        {
            public bool Ok;
            public string Id, Folder, GitHubUrl, LabLocal, LabWeb, LabHow, Version, Error;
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
            if (_p.Parent != null && !_p.Parents.ContainsKey(_p.Parent)) return "THE PARENT ISN'T ON THE BOARD ANY MORE";
            if (_p.LabFolder && (_p.Lab == null || !_p.Lab.IsSet)) return "SET THE LAB FOLDER FIRST (SETTINGS → THE LAB), OR SWITCH 'LAB FOLDER' OFF";
            return null;
        }

        /// <summary>The checks that ask GitHub and OneDrive: the repo name is free, the Lab folder name is free.</summary>
        public async Task<string> CheckRemote(Func<string, Task<bool>> gitHubHas, CancellationToken ct = default)
        {
            if (_p.GitHub && _p.TestRemote == null && gitHubHas != null)
            {
                _say("check", "CHECKING GITHUB...", Tone.Select, true);
                try { if (await gitHubHas(_p.Name)) return "GITHUB ALREADY HAS A REPO CALLED " + _p.Name.ToUpperInvariant(); }
                catch (Exception ex) { return "GITHUB: " + ex.Message.ToUpperInvariant() + "  //  OR SWITCH 'GITHUB' OFF"; }
            }
            if (_p.LabFolder)
            {
                _say("check", "CHECKING THE LAB...", Tone.Select, true);
                try { if (await LabFolder.Exists(_p.Lab, LabTypes.LabPathFor(_p.Type, _p.Name), _p.SignedInToOneDrive, ct)) return "THE LAB ALREADY HAS " + LabTypes.LabPathFor(_p.Type, _p.Name).ToUpperInvariant() + "  //  PICK ANOTHER NAME"; }
                catch (OneDrive.NotSignedInException) { }
                catch (Exception ex) { return "ONEDRIVE: " + ex.Message.ToUpperInvariant(); }
            }
            return null;
        }

        // ------------------------------------------------------------------ 2. making it

        public async Task<Outcome> Run(Func<string, Task<bool>> gitHubHas, Func<string, string, bool, Task<GitHub.Repo>> gitHubCreate,
                                       Func<string, IList<string>, Task> gitHubTopics, CancellationToken ct = default)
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
                    [LabManifest.KeyParent] = _p.Parent,
                    [LabManifest.KeyLab] = _p.LabFolder ? LabTypes.LabPathFor(type.Id, _p.Name) : null,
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
                    if (gitHubTopics != null)
                    {
                        try { await gitHubTopics(repo.FullName, LabTypes.Topics(type.Id, _p.Parent)); }
                        catch (Exception ex) { o.Warnings.Add("GitHub topics: " + ex.Message); }
                    }
                }
            }
            catch (Exception ex)
            {
                o.Error = ex.Message;
                _say("error", ex.Message.ToUpperInvariant(), Tone.Danger, false);
                return o;
            }

            // the Lab folder: last, and a problem here doesn't undo the project (the LAB chip can make it later)
            if (_p.LabFolder)
            {
                _say("lab", "MAKING THE LAB FOLDER" + (_p.Lab.Cloud && _p.SignedInToOneDrive ? " IN ONEDRIVE" : "") + "...", Tone.Select, true);
                try
                {
                    // its type folder may be a type-wide group (Business, Hardware, Records): this project has its own
                    // history, so its Lab folder stays out of the group's
                    if (_p.Lab.LocalOf(LabTypes.Container(type.Id)) is string tc && File.Exists(Path.Combine(tc, ".git")))
                        new GroupRepo(tc).ExcludeFolder(_p.Name);
                    var r = await LabFolder.Create(_p.Lab, LabTypes.LabPathFor(type.Id, _p.Name), LabSettings.Current.Folders(type.Id), _p.SignedInToOneDrive, ct);
                    o.LabLocal = r.Local; o.LabWeb = r.WebUrl; o.LabHow = r.How;
                    try { await LabFolder.WriteNote(_p.Lab, LabTypes.LabPathFor(type.Id, _p.Name), LabFolder.Note(_p.Name, type.Id, _p.Description, o.GitHubUrl, _p.Parent != null && _p.Parents.TryGetValue(_p.Parent, out var pn) ? pn : null), _p.SignedInToOneDrive, ct); }
                    catch (Exception ex) { o.Warnings.Add("Lab folder note: " + ex.Message); }
                    _say("lab", "LAB FOLDER READY  //  " + (r.How == "cloud" ? "ONEDRIVE: " + OneDrive.Join(_p.Lab.Rel, LabTypes.LabPathFor(type.Id, _p.Name)).ToUpperInvariant() + "  (SYNCS DOWN IN A MOMENT)" : r.Local.ToUpperInvariant()), Tone.Ok, false);
                }
                catch (Exception ex)
                {
                    o.Warnings.Add("Lab folder: " + ex.Message);
                    _say("lab", "LAB FOLDER NOT MADE: " + ex.Message.ToUpperInvariant() + "  //  THE CARD'S LAB CHIP CAN MAKE IT LATER", Tone.Warn, false);
                }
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
            var labShown = p.LabFolder && p.Lab != null && p.Lab.IsSet ? p.Lab + "/" + LabTypes.LabPathFor(type.Id, name) : "(none yet)";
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
            Copy(p.Code ? "CLAUDE.md" : "CLAUDE.docs.md", "CLAUDE.md");
            if (!File.Exists(Path.Combine(dir, "CLAUDE.md"))) Copy("CLAUDE.md", "CLAUDE.md");   // older principles: no docs variant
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
                "A " + type.Label.ToLowerInvariant() + " project in The Lab, started on " + DateTime.Now.ToString("yyyy-MM-dd") + ". Follows the Catalyzer Development Principles " + version + ".\n" +
                (p.Code ? "How to build, install and run: see CLAUDE.md (Build / install / run).\n" : "Its documents are in `docs/`; its other files are in its Lab folder in OneDrive.\n"), utf8);
            var notes = new Notes(dir);
            if (!notes.Exists) notes.Create(name);
        }
    }
}
