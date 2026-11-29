using System;
using System.Collections.Concurrent;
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
    /// <summary>
    /// A group repo (ROADMAP R29, R30): many small content projects (songs, books...) as folders in one repo, whose work
    /// tree is the group's OneDrive folder (&lt;Lab&gt;/Music/2026). The git directory lives outside OneDrive
    /// (source\repos\.lab\Music-2026.git); OneDrive holds only a one-line ".git" pointer with a relative path, so
    /// OneDrive never syncs git's own files and nothing is copied. A .gitignore allowlist decides what git tracks.
    ///
    /// Sync treats the work tree as the truth (OneDrive already brings files between PCs): fetch → if GitHub is ahead,
    /// move HEAD to it without touching files (reset --mixed; a diverged local history is kept under refs/lab-backup)
    /// → commit what differs → push. Files OneDrive has locked mid-sync are retried before anything is reported.
    /// </summary>
    public sealed class GroupRepo
    {
        public string WorkTree { get; }
        public GroupRepo(string workTree) { WorkTree = Path.GetFullPath(workTree).TrimEnd('\\'); }

        public string PointerPath => Path.Combine(WorkTree, ".git");

        /// <summary>source\repos\.lab\Music-2026.git (a dot-folder: the board's scan skips it).</summary>
        public static string GitDirFor(string sourceRoot, string repoName) => Path.Combine(sourceRoot, ".lab", repoName + ".git");

        /// <summary>Where the ".git" pointer leads (null if there's no pointer). Relative paths are relative to the work tree.</summary>
        public string GitDir()
        {
            try
            {
                if (!File.Exists(PointerPath)) return null;
                var line = File.ReadAllText(PointerPath).Trim();
                if (!line.StartsWith("gitdir:", StringComparison.OrdinalIgnoreCase)) return null;
                var p = line.Substring(7).Trim();
                return Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(WorkTree, p));
            }
            catch { return null; }
        }

        /// <summary>The pointer leads to a real git directory on this PC.</summary>
        public bool Attached => GitDir() is string g && File.Exists(Path.Combine(g, "HEAD"));

        /// <summary>A folder that has a ".git" pointer: a group's work tree, attached here or not.</summary>
        public bool HasPointer => File.Exists(PointerPath);

        /// <summary>Point the work tree at a git directory, relatively when both are on the same drive (portable across
        /// PCs with the same layout under the user profile).</summary>
        public void WritePointer(string gitDir)
        {
            gitDir = Path.GetFullPath(gitDir).TrimEnd('\\');
            string target = gitDir;
            if (string.Equals(Path.GetPathRoot(gitDir), Path.GetPathRoot(WorkTree), StringComparison.OrdinalIgnoreCase))
                target = Path.GetRelativePath(WorkTree, gitDir);
            var text = "gitdir: " + target.Replace('\\', '/') + "\n";
            if (File.Exists(PointerPath)) File.SetAttributes(PointerPath, FileAttributes.Normal);
            File.WriteAllText(PointerPath, text, new UTF8Encoding(false));
            File.SetAttributes(PointerPath, FileAttributes.Hidden);
        }

        private Task<(int code, string output)> G(string args, int ms = 120000) => GitHub.Git(WorkTree, args, ms);

        /// <summary>The member projects: sub-folders with a catalyzer.json (not RETIRE-- ones unless asked).</summary>
        public List<string> Members(bool retiredToo = false)
        {
            try
            {
                return Directory.GetDirectories(WorkTree)
                    .Where(d => File.Exists(Path.Combine(d, LabManifest.FileName)))
                    .Where(d => retiredToo || !Path.GetFileName(d).StartsWith(LabTypes.RetirePrefix, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch { return new List<string>(); }
        }

        /// <summary>The packed size of the git directory (bytes), for the 1 GB guardrail.</summary>
        public async Task<long> Size()
        {
            var (c, o) = await G("count-objects -v", 30000);
            if (c != 0) return 0;
            long kb = 0;
            foreach (var l in o.Split('\n'))
            {
                var kv = l.Split(':'); if (kv.Length != 2) continue;
                if ((kv[0].Trim() == "size" || kv[0].Trim() == "size-pack") && long.TryParse(kv[1].Trim(), out var v)) kb += v;
            }
            return kb * 1024;
        }

        // ------------------------------------------------------------------ making a group

        public sealed class Spec
        {
            public string Type, Group, Kind = "misc", Description = "", SourceRoot;
            public LabRoot Lab;
            public bool GitHub = true, Private = true;
            public IReadOnlyCollection<string> TakenIds = Array.Empty<string>();
            /// <summary>For tests: a bare repo path instead of GitHub.</summary>
            public string TestRemote;
        }

        public sealed class Made { public bool Ok; public string Id, RepoName, WorkTree, GitDir, GitHubUrl, Error; public List<string> Warnings = new List<string>(); }

        /// <summary>Checks (nothing is made unless they pass), then: the OneDrive folder, the git directory beside the
        /// repos with the pointer, the allowlist, catalyzer.json, README, docs/NOTES.md, the first commit, GitHub + push.</summary>
        public static async Task<Made> Create(Spec s, LabCreate.Progress say, Func<string, Task<bool>> gitHubHas = null,
            Func<string, string, bool, Task<GitHub.Repo>> gitHubCreate = null, Func<string, IList<string>, Task> topics = null)
        {
            say ??= (a, b, c, d) => { };
            var m = new Made();
            var type = LabTypes.Find(s.Type);
            string Fail(string why) { say("group", why, Tone.Warn, false); m.Error = why; return why; }
            if (type == null) { Fail("PICK A TYPE"); return m; }
            if (LabTypes.NameProblem(s.Group) is string np) { Fail("GROUP " + np); return m; }
            if (!LabTypes.KindsOf(type.Id).Contains(s.Kind)) { Fail("PICK WHAT KIND OF GROUP"); return m; }
            if (s.Lab == null || !s.Lab.IsSet || s.Lab.Local() is not string labLocal || !Directory.Exists(labLocal)) { Fail("THE LAB FOLDER ISN'T ON THIS PC (SETTINGS → THE LAB)"); return m; }
            if (string.IsNullOrEmpty(s.SourceRoot) || !Directory.Exists(s.SourceRoot)) { Fail("THE SOURCE FOLDER ISN'T THERE"); return m; }
            m.RepoName = LabTypes.GroupRepoName(type.Id, s.Group);
            var rel = LabTypes.LabPathFor(type.Id, s.Group);
            m.WorkTree = s.Lab.LocalOf(rel);
            m.GitDir = GitDirFor(s.SourceRoot, m.RepoName);
            if (Directory.Exists(m.WorkTree) && Directory.EnumerateFileSystemEntries(m.WorkTree).Any()) { Fail("THE LAB ALREADY HAS " + rel.ToUpperInvariant()); return m; }
            if (Directory.Exists(m.GitDir)) { Fail("A GIT FOLDER FOR " + m.RepoName.ToUpperInvariant() + " IS ALREADY IN SOURCE\\REPOS\\.LAB"); return m; }
            if (s.GitHub && s.TestRemote == null && gitHubHas != null)
            {
                try { if (await gitHubHas(m.RepoName)) { Fail("GITHUB ALREADY HAS " + m.RepoName.ToUpperInvariant()); return m; } }
                catch (Exception ex) { Fail("GITHUB: " + ex.Message.ToUpperInvariant()); return m; }
            }
            m.Id = LabTypes.NewId(m.RepoName, s.TakenIds);

            try
            {
                say("group", "MAKING THE GROUP " + rel.ToUpperInvariant() + "...", Tone.Select, true);
                Directory.CreateDirectory(m.WorkTree);
                Directory.CreateDirectory(Path.GetDirectoryName(m.GitDir));
                var init = await GitHub.Git(null, "init -q -b main --separate-git-dir \"" + m.GitDir + "\" \"" + m.WorkTree + "\"");
                if (init.code != 0) throw new Exception("git init: " + GitHub.First(init.output));
                var g = new GroupRepo(m.WorkTree);
                g.WritePointer(m.GitDir);
                var utf8 = new UTF8Encoding(false);
                File.WriteAllText(Path.Combine(m.WorkTree, ".gitignore"), LabTypes.Allowlist(type.Id), utf8);
                LabManifest.Set(m.WorkTree, new Dictionary<string, JsonNode>
                {
                    ["name"] = m.RepoName,
                    ["description"] = string.IsNullOrWhiteSpace(s.Description) ? type.Label + " group: " + s.Group + " (" + s.Kind + ")" : s.Description.Trim(),
                    [LabManifest.KeyId] = m.Id, [LabManifest.KeyType] = type.Id, [LabManifest.KeyGroup] = s.Kind, [LabManifest.KeyLab] = rel,
                });
                File.WriteAllText(Path.Combine(m.WorkTree, "README.md"),
                    "# " + m.RepoName + "\n\n" + type.Label + " projects grouped by " + s.Kind + ": **" + s.Group + "**. A group repo in The Lab: each project is a\n" +
                    "folder here; git keeps only its documents and project files (see `.gitignore`), and everything else stays in\n" +
                    "OneDrive.\n\n" + FrontDoorStart + "\n" + FrontDoorEnd + "\n", utf8);
                var notes = new Notes(m.WorkTree);
                if (!notes.Exists) notes.Create(m.RepoName);
                say("group", "GROUP FOLDER READY  //  " + rel.ToUpperInvariant(), Tone.Ok, false);

                var c1 = await g.G("add -A"); if (c1.code != 0) throw new Exception("git add: " + GitHub.First(c1.output));
                var c2 = await g.G("commit -q -m \"" + m.RepoName + ": a new " + type.Label.ToLowerInvariant() + " group in The Lab (" + s.Kind + ")\"");
                if (c2.code != 0) throw new Exception("git commit: " + GitHub.First(c2.output));

                string remote = null;
                if (s.TestRemote != null)
                {
                    var b = await GitHub.Git(null, "init -q --bare \"" + s.TestRemote + "\"");
                    if (b.code != 0) throw new Exception("test remote: " + GitHub.First(b.output));
                    remote = s.TestRemote;
                }
                else if (s.GitHub && gitHubCreate != null)
                {
                    say("github", "CREATING " + m.RepoName.ToUpperInvariant() + " ON GITHUB" + (s.Private ? " (PRIVATE)" : "") + "...", Tone.Select, true);
                    var repo = await gitHubCreate(m.RepoName, type.Label + " group: " + s.Group, s.Private);
                    remote = repo.CloneUrl; m.GitHubUrl = repo.HtmlUrl;
                    LabManifest.Set(m.WorkTree, new Dictionary<string, JsonNode> { ["github"] = repo.HtmlUrl });
                    await g.G("add catalyzer.json"); await g.G("commit -q -m \"" + m.RepoName + ": its GitHub address\"");
                    if (topics != null) { try { await topics(repo.FullName, new List<string> { "lab-" + type.Id, "lab-group" }); } catch (Exception ex) { m.Warnings.Add("topics: " + ex.Message); } }
                }
                if (remote != null)
                {
                    var ra = await g.G("remote add origin \"" + remote + "\""); if (ra.code != 0) throw new Exception("remote: " + GitHub.First(ra.output));
                    var pu = await g.G("push -q -u origin main", 300000); if (pu.code != 0) throw new Exception("push: " + GitHub.First(pu.output));
                    say("github", remote == s.TestRemote ? "PUSHED TO THE TEST REMOTE" : "ON GITHUB  //  " + m.GitHubUrl.ToUpperInvariant(), Tone.Ok, false);
                }
                m.Ok = true;
            }
            catch (Exception ex) { m.Error = ex.Message; say("error", ex.Message.ToUpperInvariant(), Tone.Danger, false); }
            return m;
        }

        public const string FrontDoorStart = "<!-- lab:members:start (The Lab keeps this list; edit outside it) -->";
        public const string FrontDoorEnd = "<!-- lab:members:end -->";

        // ------------------------------------------------------------------ members

        /// <summary>A new project inside the group: its folder, catalyzer.json (parent = the group), notes.md; then sync.</summary>
        public async Task<(bool ok, string id, string folder, string say)> AddMember(string name, string description, IReadOnlyCollection<string> takenIds)
        {
            name = name?.Trim();
            if (LabTypes.MemberNameProblem(name) is string np) return (false, null, null, np);
            if (!Attached) return (false, null, null, "THIS GROUP ISN'T ATTACHED ON THIS PC  //  ATTACH IT FIRST");
            var gf = LabManifest.Read(ReadExtra(WorkTree));
            if (gf.Id == null || gf.Type == null) return (false, null, null, "THE GROUP'S CATALYZER.JSON HAS NO ID OR TYPE");
            var dir = Path.Combine(WorkTree, name);
            if (Directory.Exists(dir) || File.Exists(dir)) return (false, null, null, name.ToUpperInvariant() + " IS ALREADY IN THIS GROUP");
            var id = LabTypes.NewId(name, takenIds);
            Directory.CreateDirectory(dir);
            LabManifest.Set(dir, new Dictionary<string, JsonNode>
            {
                ["name"] = name, ["description"] = description ?? "",
                [LabManifest.KeyId] = id, [LabManifest.KeyType] = gf.Type, [LabManifest.KeyParent] = gf.Id,
            });
            var notes = Path.Combine(dir, "notes.md");
            if (!File.Exists(notes))
                File.WriteAllText(notes, "# " + name + "\n\n" + (string.IsNullOrWhiteSpace(description) ? "" : description.Trim() + "\n\n") +
                    "Started in The Lab on " + DateTime.Now.ToString("yyyy-MM-dd") + ".\n", new UTF8Encoding(false));
            var r = await Sync(Path.GetFileName(WorkTree) + ": + " + name + " (The Lab)");
            return (true, id, dir, r.Say);
        }

        /// <summary>Raw key → value of a folder's catalyzer.json, like Projects.Read keeps (for LabManifest.Read).</summary>
        public static Dictionary<string, string> ReadExtra(string folder)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var kv in LabManifest.Load(folder))
                    if (kv.Value != null) d[kv.Key] = kv.Value.GetValueKind() == System.Text.Json.JsonValueKind.String ? kv.Value.GetValue<string>() : kv.Value.ToJsonString();
            }
            catch { }
            return d;
        }

        // ------------------------------------------------------------------ sync

        public sealed class SyncResult
        {
            public bool Ok, Committed, Pushed, Offline, MovedToRemote, KeptBackup;
            public string Say = "", Warn;
            public DateTime When = DateTime.Now;
        }

        private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        /// <summary>One sync at a time per group. <paramref name="retryDelayMs"/> is how long to wait when OneDrive has a
        /// file locked (tests make it short).</summary>
        public async Task<SyncResult> Sync(string message = null, int retryDelayMs = 15000)
        {
            var gate = Locks.GetOrAdd(WorkTree, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try { return await SyncCore(message, retryDelayMs, pushRetry: true); }
            finally { gate.Release(); }
        }

        private async Task<SyncResult> SyncCore(string message, int retryDelayMs, bool pushRetry)
        {
            var r = new SyncResult();
            if (!Attached) { r.Warn = r.Say = "NOT ATTACHED ON THIS PC"; return r; }
            if (File.Exists(Path.Combine(GitDir(), "index.lock")))
            {
                var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(Path.Combine(GitDir(), "index.lock"));
                if (age < TimeSpan.FromMinutes(10)) { r.Warn = r.Say = "GIT IS BUSY IN THIS GROUP (INDEX.LOCK)"; return r; }
            }
            bool hasRemote = (await G("remote")).output.Split('\n').Any(l => l.Trim() == "origin");
            bool hasUpstream = false;

            // 1. GitHub first: if it's ahead, move HEAD there without touching a file (OneDrive already has them)
            if (hasRemote)
            {
                var f = await G("fetch -q origin", 120000);
                if (f.code != 0) { r.Offline = true; r.Warn = "GITHUB UNREACHABLE: " + GitHub.First(f.output); }
                hasUpstream = (await G("rev-parse --abbrev-ref --symbolic-full-name @{u}")).code == 0;
                if (!r.Offline && hasUpstream)
                {
                    var (cc, lr) = await G("rev-list --left-right --count HEAD...@{u}");
                    var parts = cc == 0 ? lr.Trim().Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
                    int ahead = parts.Length == 2 ? int.Parse(parts[0]) : 0, behind = parts.Length == 2 ? int.Parse(parts[1]) : 0;
                    if (behind > 0)
                    {
                        if (ahead > 0)
                        {
                            var bk = await G("update-ref refs/lab-backup/" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + " HEAD");
                            r.KeptBackup = bk.code == 0;
                        }
                        var rs = await G("reset -q --mixed @{u}");
                        if (rs.code != 0) { r.Warn = r.Say = "COULDN'T CATCH UP WITH GITHUB: " + GitHub.First(rs.output); return r; }
                        r.MovedToRemote = true;
                    }
                }
            }

            // 2. commit what differs (the allowlist decides what's seen); OneDrive locks are retried
            (int code, string output) add = (1, "");
            for (int i = 0; i < 4; i++)
            {
                add = await G("add -A");
                if (add.code == 0) break;
                await Task.Delay(retryDelayMs);
            }
            if (add.code != 0) { r.Warn = r.Say = "FILES STAYED LOCKED (ONEDRIVE STILL SYNCING?): " + GitHub.First(add.output); return r; }
            // GitHub refuses files over 100 MB: never commit one (it stays a OneDrive file), and say so
            var staged = (await G("diff --cached --name-only -z")).output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
            var tooBig = staged.Where(f => { try { var fi = new FileInfo(Path.Combine(WorkTree, f)); return fi.Exists && fi.Length > LabTypes.GitHubFileLimit; } catch { return false; } }).ToList();
            foreach (var f in tooBig) await G("reset -q -- \"" + f + "\"");
            if (tooBig.Count > 0) r.Warn = "LEFT OUT (OVER 100 MB, GITHUB'S LIMIT): " + string.Join(", ", tooBig.Take(3));
            var changed = (await G("diff --cached --name-only -z")).output.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (changed.Count > 0)
            {
                var msg = message ?? AutoMessage(changed);
                var tmp = Path.Combine(Path.GetTempPath(), "lab-msg-" + Guid.NewGuid().ToString("N") + ".txt");
                try
                {
                    File.WriteAllText(tmp, msg + "\n", new UTF8Encoding(false));
                    var c = await G("commit -q -F \"" + tmp + "\"");
                    if (c.code != 0) { r.Warn = r.Say = "COMMIT FAILED: " + GitHub.First(c.output); return r; }
                    r.Committed = true;
                }
                finally { try { File.Delete(tmp); } catch { } }
            }

            // 3. push what's ahead (only the plain case; GitHub moving meanwhile → one more round)
            if (hasRemote && !r.Offline)
            {
                var (cc, ah) = await G(hasUpstream ? "rev-list --count @{u}..HEAD" : "rev-list --count HEAD");
                if (cc == 0 && int.TryParse(ah.Trim(), out var n) && n > 0)
                {
                    var p = await G(hasUpstream ? "push -q" : "push -q -u origin HEAD", 300000);
                    if (p.code == 0) r.Pushed = true;
                    else if (pushRetry && (p.output.Contains("rejected") || p.output.Contains("fetch first") || p.output.Contains("non-fast-forward")))
                    {
                        var again = await SyncCore(message, retryDelayMs, pushRetry: false);
                        again.KeptBackup |= r.KeptBackup; again.Committed |= r.Committed;
                        return again;
                    }
                    else { r.Warn = "PUSH FAILED: " + GitHub.First(p.output); }
                }
            }
            r.Ok = r.Warn == null || r.Offline || r.Warn.StartsWith("LEFT OUT");
            r.Say = (r.Committed ? "COMMITTED" : "NOTHING NEW") + (r.Pushed ? " + PUSHED" : "") + (r.MovedToRemote ? "  //  CAUGHT UP WITH GITHUB" : "") +
                    (r.KeptBackup ? "  //  OLD LOCAL HISTORY KEPT (REFS/LAB-BACKUP)" : "") + (r.Offline ? "  //  OFFLINE: PUSHES NEXT TIME" : "") + (r.Warn != null && !r.Offline ? "  //  " + r.Warn : "");
            return r;
        }

        /// <summary>"Music-2026: Song A, Song B changed (The Lab)".</summary>
        public string AutoMessage(IList<string> paths)
        {
            var who = paths.Select(p => p.Trim('"').Replace('\\', '/')).Select(p => p.Contains('/') ? p.Substring(0, p.IndexOf('/')) : "(group)").Distinct().ToList();
            return Path.GetFileName(WorkTree) is var g && who.Count > 0
                ? LabTypes.Slug(g) + ": " + string.Join(", ", who.Take(4)) + (who.Count > 4 ? " and " + (who.Count - 4) + " more" : "") + " changed (The Lab sync)"
                : "The Lab sync";
        }

        // ------------------------------------------------------------------ another PC

        /// <summary>On a PC where the pointer leads nowhere: make the git directory from GitHub and point at it, then move
        /// HEAD to GitHub without touching the files OneDrive already brought (reset --mixed).</summary>
        public async Task<(bool ok, string say)> Attach(string gitDir, string remoteUrl)
        {
            if (Attached) return (true, "ALREADY ATTACHED");
            if (string.IsNullOrWhiteSpace(remoteUrl)) return (false, "THE GROUP'S CATALYZER.JSON HAS NO GITHUB ADDRESS");
            if (Directory.Exists(gitDir) && Directory.EnumerateFileSystemEntries(gitDir).Any()) return (false, "SOMETHING IS ALREADY AT " + gitDir.ToUpperInvariant());
            Directory.CreateDirectory(Path.GetDirectoryName(gitDir));
            var b = await GitHub.Git(null, "init -q --bare \"" + gitDir + "\"");
            if (b.code != 0) return (false, "GIT INIT: " + GitHub.First(b.output));
            await GitHub.Git(gitDir, "config core.bare false");
            WritePointer(gitDir);
            foreach (var a in new[] { "remote add origin \"" + remoteUrl + "\"", "fetch -q origin" })
            {
                var x = await G(a, 300000);
                if (x.code != 0) return (false, "ATTACH: " + GitHub.First(x.output));
            }
            var head = (await G("symbolic-ref --short refs/remotes/origin/HEAD")).output.Trim();
            var branch = head.StartsWith("origin/") ? head.Substring(7) : "main";
            var steps = new[] { "update-ref refs/heads/" + branch + " origin/" + branch, "symbolic-ref HEAD refs/heads/" + branch, "branch -q -u origin/" + branch, "reset -q --mixed origin/" + branch };
            foreach (var a in steps)
            {
                var x = await G(a);
                if (x.code != 0) return (false, "ATTACH: " + GitHub.First(x.output));
            }
            return (true, "ATTACHED  //  " + gitDir.ToUpperInvariant());
        }

        private static string Esc(string seg) => seg.Replace("\\", "\\\\").Replace("[", "\\[").Replace("]", "\\]").Replace("*", "\\*").Replace("?", "\\?");

        /// <summary>Rewrite the Lab's part of the allowlist from the current settings, keeping every line below the marker
        /// (and, in a list made before the marker existed, every line that isn't the Lab's own). True if it changed.</summary>
        public bool RefreshAllowlist(string type)
        {
            var gi = Path.Combine(WorkTree, ".gitignore");
            var old = File.Exists(gi) ? File.ReadAllLines(gi).ToList() : new List<string>();
            var head = LabTypes.Allowlist(type).TrimEnd('\n').Split('\n').ToList();
            int at = old.IndexOf(LabTypes.AllowlistMarker);
            List<string> tail;
            if (at >= 0) tail = old.Skip(at + 1).ToList();
            else
            {
                var labOwn = new HashSet<string>(head);
                tail = old.Where(l => l.Trim().Length > 0 && !l.StartsWith("#") && !labOwn.Contains(l) && !(l.StartsWith("!/*/") && !l.Substring(4).Contains('/'))).ToList();
            }
            var text = string.Join("\n", head.Concat(tail)) + "\n";
            if (File.Exists(gi) && File.ReadAllText(gi).Replace("\r\n", "\n") == text) return false;
            File.WriteAllText(gi, text, new UTF8Encoding(false));
            return true;
        }

        /// <summary>Add lines to the allowlist (TRACK FILES): "!/Song A/mix notes.pdf". Returns how many were new.</summary>
        public int Track(IEnumerable<string> relFiles)
        {
            var gi = Path.Combine(WorkTree, ".gitignore");
            var have = File.Exists(gi) ? File.ReadAllLines(gi).ToList() : new List<string>();
            int n = 0;
            foreach (var f in relFiles)
            {
                var rel = f.Replace('\\', '/').Trim('/');
                if (rel.Length == 0 || rel.Contains("..")) continue;
                var segs = rel.Split('/');
                // git can't re-include a file inside an excluded folder: re-include each folder below the member's own,
                // and exclude its other contents again, so only this file comes in
                for (int i = 2; i < segs.Length; i++)
                {
                    var dir = "/" + string.Join("/", segs.Take(i).Select(Esc));
                    foreach (var l in new[] { "!" + dir + "/", dir + "/*" }) if (!have.Contains(l)) have.Add(l);
                }
                var line = "!/" + string.Join("/", segs.Select(Esc));
                if (!have.Contains(line)) { have.Add(line); n++; }
            }
            if (n > 0) File.WriteAllText(gi, string.Join("\n", have) + "\n", new UTF8Encoding(false));
            return n;
        }
    }
}
