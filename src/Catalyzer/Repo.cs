using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Catalyzer
{
    /// <summary>
    /// Git for the whole repo, the safe one-click cases only (Catalyzer is a hub, not a git client):
    /// where a repo stands against GitHub, what to do next, and pull / push / commit when that's safe.
    /// - <b>Pull</b> is fetch + fast-forward only, never with uncommitted tracked changes.
    /// - <b>Push</b> never forces, never runs while GitHub is ahead, and fetches again first.
    /// - <b>Commit</b> commits exactly the files chosen, nothing else that happens to be staged.
    /// Anything odd (a conflict, a merge or rebase in progress, diverged branches, a detached HEAD, git busy, a link
    /// request running) blocks the buttons and points to Visual Studio's Git window.
    /// </summary>
    public sealed class Repo
    {
        public enum Kind { NotRepo, Busy, Conflict, Detached, Gone, Diverged, Pull, Push, Changes, NoRemote, NoUpstream, InStep }

        public sealed class Change
        {
            public string Path;
            /// <summary>The two-letter porcelain code ("M ", " M", "??", "UU"...).</summary>
            public string Code;
            public bool Untracked => Code == "??";
            public bool Conflict;
            /// <summary>Why it shouldn't go in without a look (a secret, a big file, scratch, only line endings), or null.</summary>
            public string Risk;
            /// <summary>What the drawer pre-ticks: tracked and not risky.</summary>
            public bool Suggested => !Untracked && Risk == null && !Conflict;
            public string What => Conflict ? "CONFLICT" : Untracked ? "NEW" : Code.Contains('D') ? "DELETED" : Code.Contains('R') ? "RENAMED" : Code.Contains('A') ? "ADDED" : "CHANGED";
        }

        public sealed class Commit { public string Hash, Subject, When; }

        /// <summary>A version: a tag, newest first.</summary>
        public sealed class Tag { public string Name, Hash, When; }

        public sealed class State
        {
            public Kind Kind = Kind.NotRepo;
            public string Branch, Upstream, InProgress;
            public bool HasOrigin, HasUpstream;
            /// <summary>The GitHub remote: the one this branch tracks, else "origin", else the only one (Nexus calls its "Nexus").</summary>
            public string Remote;
            /// <summary>The upstream is the OneDrive vault (a bundle), not GitHub: PUSH writes the bundle.</summary>
            public bool OnVault => Remote == Lab.Vault.Remote;
            /// <summary>Where this repo's other side is, for the words: ONEDRIVE or GITHUB.</summary>
            public string Where => OnVault ? "ONEDRIVE" : "GITHUB";
            public int Ahead, Behind;
            public List<Change> Changes = new List<Change>();
            public List<Commit> Incoming = new List<Commit>(), Outgoing = new List<Commit>();
            /// <summary>When GitHub was last asked (FETCH_HEAD), or null.</summary>
            public DateTime? Fetched;
            public DateTime When = DateTime.Now;
            /// <summary>A chat (the link) or Catalyzer itself is running something in this repo.</summary>
            public string LockedBy;
            public bool CanPull, CanPush, CanCommit;
            /// <summary>One line: where things stand and what to do.</summary>
            public string Why = "";
            /// <summary>Why pull / push are off (shown as the button's tip).</summary>
            public string PullBlock, PushBlock;
            public int Tracked => Changes.Count(c => !c.Untracked);
            /// <summary>Changes under _devSpace: never listed, never committed.</summary>
            public int ScratchHidden;
            /// <summary>The versions (tags), newest first (up to 8), and how many commits came after the newest.</summary>
            public List<Tag> Tags = new List<Tag>();
            public int SinceTag;
            /// <summary>The other remotes besides the upstream's (a vault repo published to GitHub has "origin" here).</summary>
            public List<string> Others = new List<string>();
        }

        public string Folder { get; }
        public Repo(string folder) { Folder = folder; }

        // ================================================================== reading

        /// <summary>Where the repo stands. <paramref name="fetch"/> asks GitHub first (network). <paramref name="lockedBy"/>
        /// is set by the caller when something else is running in the repo.</summary>
        public State Read(bool fetch, string lockedBy = null)
        {
            var s = new State { LockedBy = lockedBy ?? LinkBusy() };
            if (Git("rev-parse --is-inside-work-tree").output.Trim() != "true") { s.Kind = Kind.NotRepo; s.Why = "NOT A GIT REPO"; return s; }
            var remotes = Git("remote").output.Split('\n').Select(r => r.Trim()).Where(r => r != "").ToList();
            s.HasOrigin = remotes.Count > 0;
            if (File.Exists(GitPath("index.lock"))) { s.Kind = Kind.Busy; s.Why = "GIT IS BUSY (INDEX.LOCK)  //  SOMETHING ELSE IS USING THIS REPO"; return Finish(s); }
            Exclude();
            if (fetch && s.HasOrigin) Git("fetch --quiet --all", 45000);
            var fh = GitPath("FETCH_HEAD"); if (File.Exists(fh)) s.Fetched = File.GetLastWriteTime(fh);

            foreach (var (file, name) in new[] { ("MERGE_HEAD", "A MERGE"), ("rebase-merge", "A REBASE"), ("rebase-apply", "A REBASE"), ("CHERRY_PICK_HEAD", "A CHERRY-PICK"), ("REVERT_HEAD", "A REVERT"), ("BISECT_LOG", "A BISECT") })
                if (File.Exists(GitPath(file)) || Directory.Exists(GitPath(file))) { s.InProgress = name; break; }

            var st = Git("status --porcelain=v1 -b -z --untracked-files=all");
            var parts = st.output.Split('\0');
            for (int i = 0; i < parts.Length; i++)
            {
                var e = parts[i]; if (e.Length < 3) continue;
                if (e.StartsWith("## ")) { Head(e.Substring(3), s); continue; }
                var code = e.Substring(0, 2); var path = e.Substring(3);
                if (code[0] == 'R' || code[0] == 'C') i++;   // -z: the rename's source path follows
                bool conflict = code == "DD" || code == "AU" || code == "UD" || code == "UA" || code == "DU" || code == "AA" || code == "UU";
                if (IsScratch(path)) { s.ScratchHidden++; continue; }   // _devSpace never reaches a commit (principles 05)
                s.Changes.Add(new Change { Path = path, Code = code, Conflict = conflict });
            }
            if (Git("symbolic-ref -q HEAD").code != 0 && s.InProgress == null) s.Branch = null;
            var tracked = s.Branch != null ? Git("config --get \"branch." + s.Branch + ".remote\"").output.Trim() : "";
            s.Remote = remotes.Contains(tracked) ? tracked : remotes.Contains("origin") ? "origin" : remotes.FirstOrDefault();
            s.Others = remotes.Where(r => r != s.Remote).ToList();
            Risks(s);
            Versions(s);
            if (s.HasUpstream)
            {
                if (s.Behind > 0) s.Incoming = Log("HEAD..@{u}");
                if (s.Ahead > 0) s.Outgoing = Log("@{u}..HEAD");
            }
            else if (s.Branch != null) s.Outgoing = Log("HEAD --not --remotes", 20);
            return Finish(s);
        }

        private void Versions(State s)
        {
            var o = Git("for-each-ref refs/tags --sort=-creatordate --count=8 --format=%(refname:short)%1f%(objectname:short)%1f%(creatordate:relative)").output;
            s.Tags = o.Split('\n').Where(l => l.Contains('\x1f')).Select(l => l.Trim().Split('\x1f')).Select(f => new Tag { Name = f[0], Hash = f[1], When = f.Length > 2 ? f[2] : "" }).ToList();
            if (s.Tags.Count > 0 && int.TryParse(Git("rev-list --count \"" + s.Tags[0].Name + "\"..HEAD").output.Trim(), out var n)) s.SinceTag = n;
        }

        /// <summary>A tag name git accepts and Catalyzer suggests: v1.2.3, 2026-11 release...</summary>
        public static bool GoodTag(string t) => !string.IsNullOrWhiteSpace(t) && System.Text.RegularExpressions.Regex.IsMatch(t, @"^[A-Za-z0-9][A-Za-z0-9._-]{0,60}$");

        /// <summary>Mark HEAD as a version (an annotated tag), then send it where the history lives: the vault (a new
        /// bundle) or GitHub (that one tag). Never moves an existing tag.</summary>
        public Task<(bool ok, string say)> MakeTag(string name, string message) => Task.Run(() =>
        {
            name = (name ?? "").Trim();
            if (!GoodTag(name)) return (false, "NOT A VERSION NAME: LETTERS, DIGITS, . _ - (LIKE V1.2.0)");
            var s = Read(fetch: false);
            if (s.Kind == Kind.Busy || s.Kind == Kind.Conflict || s.LockedBy != null) return (false, "NOT TAGGED  //  " + (s.LockedBy ?? s.Why));
            if (Git("rev-parse -q --verify \"refs/tags/" + name + "\"").code == 0) return (false, "THERE'S ALREADY A VERSION CALLED " + name.ToUpperInvariant());
            if (Git("rev-parse -q --verify HEAD").code != 0) return (false, "NO COMMITS YET");
            var tmp = Path.Combine(Path.GetTempPath(), "catalyzer-" + Guid.NewGuid().ToString("N") + ".msg");
            try
            {
                File.WriteAllText(tmp, (string.IsNullOrWhiteSpace(message) ? name : message.Trim()) + "\n", new UTF8Encoding(false));
                var t = Git("tag -a \"" + name + "\" -F \"" + tmp + "\"");
                if (t.code != 0) return (false, "TAG FAILED  //  " + First(t.output));
            }
            finally { try { File.Delete(tmp); } catch { } }
            var said = "VERSION " + name.ToUpperInvariant() + " MARKED" + (s.Changes.Count > 0 ? " (UNCOMMITTED CHANGES AREN'T IN IT)" : "");
            if (s.OnVault)
            {
                var (ok, say) = Lab.Vault.Push(Folder).GetAwaiter().GetResult();
                said += ok ? "  //  IN ONEDRIVE" : "  //  ONEDRIVE: " + say;
            }
            foreach (var r in s.OnVault ? s.Others : (s.Remote != null ? new List<string> { s.Remote } : new List<string>()))
            {
                var p = Git("push --quiet \"" + r + "\" \"refs/tags/" + name + "\"", 90000);
                said += p.code == 0 ? "  //  ON GITHUB" : "  //  GITHUB: " + First(p.output);
            }
            return (true, said);
        });

        private void Head(string h, State s)
        {
            // "main...origin/main [ahead 1, behind 2]" · "main" · "No commits yet on main" · "HEAD (no branch)" · "main...origin/main [gone]"
            if (h.StartsWith("No commits yet on ")) { s.Branch = h.Substring(18).Split(new[] { "...", " " }, StringSplitOptions.None)[0]; return; }
            if (h.StartsWith("HEAD (no branch)")) { s.Branch = null; return; }
            var sp = h.Split(new[] { "..." }, 2, StringSplitOptions.None);
            s.Branch = sp[0].Split(' ')[0];
            if (sp.Length < 2) return;
            var rest = sp[1];
            s.Upstream = rest.Split(' ')[0];
            s.HasUpstream = !rest.Contains("[gone]");
            if (!s.HasUpstream) s.Upstream += " (GONE)";
            s.Ahead = Num(rest, "ahead "); s.Behind = Num(rest, "behind ");
        }

        /// <summary>The scratch folder: any path with a `_devSpace` segment (case-insensitive). Never committed.</summary>
        public static bool IsScratch(string path) =>
            ("/" + (path ?? "").Replace('\\', '/').Trim('"')).IndexOf("/_devspace/", StringComparison.OrdinalIgnoreCase) >= 0
            || (path ?? "").TrimEnd('/').Equals("_devSpace", StringComparison.OrdinalIgnoreCase);

        private static readonly HashSet<string> _excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Every repo Catalyzer reads gets `_devSpace/` in .git/info/exclude (local, untracked), so git itself
        /// skips it even where the repo's .gitignore forgot.</summary>
        private void Exclude()
        {
            lock (_excluded) { if (!_excluded.Add(Folder)) return; }
            try
            {
                var f = GitPath("info/exclude");
                var lines = File.Exists(f) ? File.ReadAllLines(f) : Array.Empty<string>();
                if (lines.Any(l => l.Trim().TrimStart('/').Equals("_devSpace/", StringComparison.OrdinalIgnoreCase) || l.Trim().TrimStart('/').Equals("_devSpace", StringComparison.OrdinalIgnoreCase))) return;
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.AppendAllText(f, (lines.Length > 0 && lines[^1].Trim() != "" ? "\n" : "") + "# Catalyzer: scratch is never committed (principles 05)\n_devSpace/\n");
            }
            catch (Exception ex) { Catalyzer.Log.Write("exclude " + Folder + ": " + ex.Message); }
        }

        private static readonly string[] SecretNames = { ".env", "id_rsa", "id_ed25519", "credentials.json", "secrets.json", "appsettings.secrets.json" };
        private static readonly string[] SecretExt = { ".pfx", ".p12", ".pem", ".key", ".snk", ".publishsettings", ".keystore", ".jks" };
        public const long BigFile = 50L * 1024 * 1024;

        private void Risks(State s)
        {
            int eolChecks = 0;
            foreach (var c in s.Changes)
            {
                if (c.Conflict) continue;
                var name = Path.GetFileName(c.Path).ToLowerInvariant();
                var full = Path.Combine(Folder, c.Path.Replace('/', Path.DirectorySeparatorChar));
                if (SecretNames.Contains(name) || name.StartsWith(".env.") || SecretExt.Any(x => name.EndsWith(x)) || name.Contains("secret") || name.Contains("password")) c.Risk = "MIGHT HOLD A SECRET";
                else if (File.Exists(full) && new FileInfo(full).Length > Lab.LabTypes.GitHubFileLimit) c.Risk = "TOO BIG FOR GITHUB (" + (new FileInfo(full).Length >> 20) + " MB, LIMIT 100): KEEP IT IN THE LAB FOLDER";
                else if (File.Exists(full) && new FileInfo(full).Length > BigFile) c.Risk = "BIG FILE (" + (new FileInfo(full).Length >> 20) + " MB)";
                else if (c.Code == " M" && eolChecks++ < 150 && Git("diff --ignore-cr-at-eol --quiet -- \"" + c.Path + "\"").code == 0) c.Risk = "ONLY LINE ENDINGS CHANGED";
            }
        }

        private State Finish(State s)
        {
            bool tracked = s.Tracked > 0;
            bool conflict = s.InProgress != null || s.Changes.Any(c => c.Conflict);
            string pullNo = null, pushNo = null;
            if (s.Kind == Kind.Busy) { pullNo = pushNo = "GIT IS BUSY"; }
            else if (conflict) { s.Kind = Kind.Conflict; s.Why = (s.InProgress != null ? s.InProgress + " IS IN PROGRESS" : "CONFLICTS") + "  //  FINISH IT IN VISUAL STUDIO'S GIT WINDOW"; pullNo = pushNo = "RESOLVE THE CONFLICT FIRST"; }
            else if (s.Branch == null) { s.Kind = Kind.Detached; s.Why = "NOT ON A BRANCH (DETACHED HEAD)  //  PICK A BRANCH IN VISUAL STUDIO"; pullNo = pushNo = "NOT ON A BRANCH"; }
            else if (!s.HasOrigin) { s.Kind = tracked || s.Changes.Count > 0 ? Kind.Changes : Kind.NoRemote; s.Why = "NOT IN ONEDRIVE YET  //  SET THE LAB FOLDER AND TURN THE VAULT ON (SETTINGS → THE LAB)"; pullNo = pushNo = "NO VAULT YET"; }
            else if (s.Upstream != null && !s.HasUpstream && s.Outgoing.Count == 0)
            {
                // GitHub had this branch and deleted it (say, merged), and nothing here is new: pushing would bring it back
                s.Kind = Kind.Gone; s.Why = "THIS BRANCH WAS DELETED ON GITHUB  //  SWITCH BRANCH IN VISUAL STUDIO"; pullNo = pushNo = "THE BRANCH IS GONE ON GITHUB";
            }
            else if (!s.HasUpstream)
            {
                s.Kind = s.Changes.Count > 0 ? Kind.Changes : Kind.NoUpstream;
                s.Why = "BRANCH " + s.Branch.ToUpperInvariant() + " ISN'T ON GITHUB YET  //  PUSH PUBLISHES IT";
                pullNo = "NOTHING TO PULL: THE BRANCH ISN'T ON GITHUB";
            }
            else if (s.Ahead > 0 && s.Behind > 0)
            {
                s.Kind = Kind.Diverged; s.Why = "BOTH SIDES MOVED (" + s.Ahead + " HERE, " + s.Behind + " ON GITHUB)  //  MERGE IN VISUAL STUDIO'S GIT WINDOW";
                pullNo = pushNo = "DIVERGED: MERGE IN VISUAL STUDIO";
            }
            else if (s.Behind > 0)
            {
                s.Kind = Kind.Pull;
                s.Why = s.Behind + " NEW ON GITHUB" + (tracked ? "  //  COMMIT OR UNDO YOUR " + s.Tracked + " CHANGE(S) FIRST, THEN PULL" : "  //  PULL");
                pushNo = "GITHUB IS AHEAD: PULL FIRST";
                if (tracked) pullNo = "UNCOMMITTED CHANGES: COMMIT THEM FIRST";
            }
            else if (s.Ahead > 0) { s.Kind = Kind.Push; s.Why = s.Ahead + " TO PUSH" + (s.Changes.Count > 0 ? "  //  " + s.Changes.Count + " CHANGE(S) STAY LOCAL" : "  //  PUSH"); pullNo = "NOTHING TO PULL"; }
            else if (s.Changes.Count > 0) { s.Kind = Kind.Changes; s.Why = s.Changes.Count + " CHANGE(S) NOT COMMITTED  //  COMMIT"; pullNo = "NOTHING TO PULL"; pushNo = "NOTHING TO PUSH: COMMIT FIRST"; }
            else { s.Kind = Kind.InStep; s.Why = "IN STEP WITH GITHUB"; pullNo = "NOTHING TO PULL"; pushNo = "NOTHING TO PUSH"; }

            if (s.Kind == Kind.NoUpstream || (s.Kind == Kind.Changes && !s.HasUpstream && s.HasOrigin && s.Branch != null && !conflict))
                pushNo = s.Outgoing.Count == 0 ? "NOTHING TO PUSH: COMMIT FIRST" : null;
            if (s.Kind == Kind.Changes && s.HasUpstream && s.Behind == 0 && s.Ahead == 0) pushNo = "NOTHING TO PUSH: COMMIT FIRST";
            if (s.OnVault)
            {
                // the same states, said for OneDrive (the other side is the vault's bundle, maybe written by the other PC)
                static string V(string t) => t?.Replace("SIDES MOVED", "PCS MOVED").Replace("ON GITHUB", "IN ONEDRIVE").Replace("GITHUB", "ONEDRIVE").Replace("PUSH PUBLISHES IT", "PUSH SAVES IT");
                s.Why = V(s.Why); pullNo = V(pullNo); pushNo = V(pushNo);
            }
            if (s.LockedBy != null) { pullNo = s.LockedBy; pushNo = s.LockedBy; }

            s.PullBlock = pullNo; s.PushBlock = pushNo;
            s.CanPull = pullNo == null && s.Kind == Kind.Pull;
            s.CanPush = pushNo == null && s.Branch != null && s.HasOrigin;
            s.CanCommit = s.Changes.Count > 0 && s.Kind != Kind.Busy && !conflict && s.Branch != null && s.LockedBy == null;
            return s;
        }

        /// <summary>A link request still running in this repo (a chat is working), as a block reason, or null.</summary>
        public string LinkBusy()
        {
            try
            {
                var outDir = Path.Combine(Folder, ".catalyzer", "link", "out");
                if (!Directory.Exists(outDir)) return null;
                foreach (var log in Directory.GetFiles(outDir, "*.log"))
                    if (!File.Exists(Path.ChangeExtension(log, ".done")) && DateTime.Now - File.GetLastWriteTime(log) < TimeSpan.FromHours(2))
                        return "A CHAT IS RUNNING SOMETHING THROUGH THE LINK  //  WAIT FOR IT";
            }
            catch { }
            return null;
        }

        private List<Commit> Log(string range, int max = 30)
        {
            var o = Git("log " + range + " -n " + max + " --format=%h%x1f%s%x1f%cr").output;
            return o.Split('\n').Where(l => l.Contains('\x1f')).Select(l => l.Split('\x1f')).Select(f => new Commit { Hash = f[0], Subject = f[1], When = f.Length > 2 ? f[2] : "" }).ToList();
        }

        // ================================================================== doing (each one re-reads first and refuses if it isn't safe)

        /// <summary>Fetch, then fast-forward to GitHub. Refuses anything but the plain "GitHub is ahead, I'm clean" case.</summary>
        public Task<(bool ok, string say)> Pull() => Task.Run(() =>
        {
            var s = Read(fetch: true);
            if (!s.CanPull) return (false, "NOT PULLED  //  " + (s.PullBlock ?? s.Why));
            var m = Git("merge --ff-only --quiet @{u}", 60000);
            if (m.code != 0) return (false, "PULL STOPPED, NOTHING CHANGED  //  " + First(m.output));
            return (true, "PULLED " + s.Behind + " COMMIT(S)");
        });

        /// <summary>Fetch, then push what's ahead (publishing the branch if GitHub doesn't have it). Never forces.</summary>
        public Task<(bool ok, string say)> Push() => Task.Run(() =>
        {
            var s = Read(fetch: true);
            if (!s.CanPush) return (false, "NOT PUSHED  //  " + (s.PushBlock ?? s.Why));
            if (s.OnVault)
            {
                // OneDrive: a new bundle, never git push. A published project goes to GitHub too, after (OneDrive first).
                var (ok, say) = Lab.Vault.Push(Folder).GetAwaiter().GetResult();
                if (!ok) return (false, say);
                foreach (var r in s.Others)
                {
                    var g = Git("push --quiet --follow-tags \"" + r + "\" \"" + s.Branch + "\"", 90000);
                    say += g.code == 0 ? "  //  GITHUB TOO" : "  //  GITHUB DIDN'T TAKE IT: " + First(g.output);
                }
                return (true, say);
            }
            if (s.HasUpstream)
            {
                var p = Git("push --quiet --follow-tags", 90000);
                return p.code == 0 ? (true, "PUSHED " + s.Ahead + " COMMIT(S)") : (false, "PUSH FAILED  //  " + First(p.output));
            }
            // a new branch: only if GitHub really doesn't have one by that name (never overwrite)
            var ls = Git("ls-remote --heads \"" + s.Remote + "\" \"" + s.Branch + "\"", 30000);
            if (ls.code != 0) return (false, "GITHUB UNREACHABLE  //  " + First(ls.output));
            if (ls.output.Trim() != "") return (false, "NOT PUSHED  //  GITHUB ALREADY HAS A BRANCH CALLED " + s.Branch.ToUpperInvariant() + ": SORT IT OUT IN VISUAL STUDIO");
            var pu = Git("push --quiet --follow-tags -u \"" + s.Remote + "\" \"" + s.Branch + "\"", 90000);
            return pu.code == 0 ? (true, "PUBLISHED BRANCH " + s.Branch.ToUpperInvariant() + " TO GITHUB") : (false, "PUSH FAILED  //  " + First(pu.output));
        });

        /// <summary>Commit exactly <paramref name="paths"/> (new, changed or deleted), whatever else is staged.</summary>
        public Task<(bool ok, string say)> CommitFiles(IList<string> paths, string message) => Task.Run(() =>
        {
            message = (message ?? "").Trim();
            if (message == "") return (false, "WRITE A COMMIT MESSAGE FIRST");
            if (paths == null || paths.Count == 0) return (false, "TICK THE FILES TO COMMIT FIRST");
            var s = Read(fetch: false);
            if (!s.CanCommit) return (false, "NOT COMMITTED  //  " + (s.LockedBy ?? s.Why));
            var known = new HashSet<string>(s.Changes.Select(c => c.Path), StringComparer.Ordinal);
            var list = paths.Where(p => known.Contains(p) && !IsScratch(p)).Distinct().ToList();
            var tooBig = list.Where(p => { try { var fi = new FileInfo(Path.Combine(Folder, p)); return fi.Exists && fi.Length > Lab.LabTypes.GitHubFileLimit; } catch { return false; } }).ToList();
            if (tooBig.Count > 0) return (false, "NOT COMMITTED  //  OVER 100 MB, GITHUB WOULD REFUSE IT: " + string.Join(", ", tooBig.Take(2)).ToUpperInvariant() + "  //  KEEP IT IN THE LAB FOLDER");
            if (list.Count == 0) return (false, "THOSE FILES HAVE NO CHANGES ANY MORE  //  REFRESH");
            var tmp = Path.Combine(Path.GetTempPath(), "catalyzer-" + Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllText(tmp + ".paths", string.Join("\0", list) + "\0", new UTF8Encoding(false));
                File.WriteAllText(tmp + ".msg", message + "\n", new UTF8Encoding(false));
                var a = Git("add -A --pathspec-from-file=\"" + tmp + ".paths\" --pathspec-file-nul");
                if (a.code != 0) return (false, "COULDN'T STAGE THE FILES  //  " + First(a.output));
                var c = Git("commit --quiet -F \"" + tmp + ".msg\" --pathspec-from-file=\"" + tmp + ".paths\" --pathspec-file-nul");
                if (c.code != 0) return (false, "COMMIT FAILED  //  " + First(c.output));
                return (true, "COMMITTED " + list.Count + " FILE(S)");
            }
            finally { try { File.Delete(tmp + ".paths"); File.Delete(tmp + ".msg"); } catch { } }
        });

        /// <summary>"Update Notes.cs, Prefs.cs and 3 more" from the chosen files (Aaron edits it).</summary>
        public static string SuggestMessage(IList<string> paths)
        {
            if (paths == null || paths.Count == 0) return "";
            var names = paths.Select(p => Path.GetFileName(p.TrimEnd('/'))).Distinct().ToList();
            var head = string.Join(", ", names.Take(3));
            return "Update " + head + (names.Count > 3 ? " and " + (names.Count - 3) + " more" : "");
        }

        // ================================================================== git

        private string GitPath(string name)
        {
            var r = Git("rev-parse --git-path \"" + (name == "" ? "." : name) + "\"").output.Trim();
            return r == "" ? Path.Combine(Folder, ".git", name) : Path.IsPathRooted(r) ? r : Path.Combine(Folder, r);
        }

        private static int Num(string s, string key)
        {
            int i = s.IndexOf(key, StringComparison.Ordinal);
            return i >= 0 && int.TryParse(new string(s.Substring(i + key.Length).TakeWhile(char.IsDigit).ToArray()), out var n) ? n : 0;
        }

        private static string First(string s) => (s ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0 && !x.StartsWith("hint:")) ?? "";

        private (int code, string output) Git(string args, int ms = 15000)
        {
            try
            {
                var psi = new ProcessStartInfo("git", "-C \"" + Folder + "\" " + args)
                {
                    RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                };
                psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
                psi.Environment["GCM_INTERACTIVE"] = "never";
                using var p = Process.Start(psi);
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(ms)) { try { p.Kill(true); } catch { } return (124, "timed out"); }
                return (p.ExitCode, o.Result + (p.ExitCode != 0 ? e.Result : ""));
            }
            catch (Exception ex) { return (127, ex.Message); }
        }
    }
}
