using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Catalyzer.Lab
{
    /// <summary>
    /// The Remote Inbox (Atlas Remote, 2026-12-09): projects started away from Atlas (the phone, a cloud Claude session)
    /// arrive as branches <c>remote/&lt;name&gt;</c> of one private GitHub repo, <c>atlas-remote-inbox</c>. Catalyzer
    /// lists them, and on ADD: claims the branch (one atomic push, so two PCs never both add it), makes it a repo in the
    /// source folder, adds it to The Lab (its history saved to OneDrive and checked), makes its GitHub repo only if asked,
    /// then deletes the branch. DISCARD keeps it 30 days as <c>discarded/&lt;yyyyMMdd&gt;-&lt;name&gt;</c>. A local bare
    /// cache (%LOCALAPPDATA%\Catalyzer\remote-inbox.git) holds what was fetched. Pure git work, no UI.
    /// </summary>
    public static class RemoteInbox
    {
        public const string RepoName = "atlas-remote-inbox";
        public const string New = "remote/", Claimed = "claimed/", Discarded = "discarded/";
        public static TimeSpan KeepDiscarded = TimeSpan.FromDays(30);
        /// <summary>For tests: another cache folder.</summary>
        public static string CacheOverride;
        public static string Cache => CacheOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Catalyzer", "remote-inbox.git");

        public enum Kind { New, Claimed, Discarded }

        public sealed class Entry
        {
            public string Branch = "", Sha = "", Key = "";
            public Kind Kind;
            public string Title = "", Category = "software", Description = "", Group;
            public DateTime? When;
            public DateTime? DiscardedOn;
        }

        /// <summary>A code project's folder name from a title: "Meal Planner" → "MealPlanner" (letters, digits, . _ - only).</summary>
        public static string SuggestName(string title)
        {
            var sb = new StringBuilder(); bool up = true;
            foreach (var ch in (title ?? "").Trim())
            {
                if (char.IsLetterOrDigit(ch) && ch < 128) { sb.Append(up ? char.ToUpperInvariant(ch) : ch); up = false; }
                else if (ch == '-' || ch == '_' || ch == '.') { sb.Append(ch); up = false; }
                else up = true;
            }
            return sb.Length == 0 ? "Project" : sb.ToString();
        }

        public delegate void Progress(string step, string text, bool ok, bool busy);

        public sealed class Result { public bool Ok; public string Say = ""; public LabV2.Item Item; public string Folder, GitHubUrl; }

        private static Task<(int code, string output)> Git(string dir, string args, int ms = 120000) => GitHub.Git(dir, args, ms);
        private static string Q(string s) => "\"" + s + "\"";

        // ------------------------------------------------------------------ looking

        /// <summary>The inbox's branches (no download). Throws with git's words if the inbox can't be reached.</summary>
        public static async Task<List<Entry>> Heads(string url)
        {
            var (c, o) = await Git(null, "ls-remote --heads " + Q(url), 60000);
            if (c != 0) throw new Exception(GitHub.First(o));
            var list = new List<Entry>();
            foreach (var line in o.Replace("\r", "").Split('\n'))
            {
                var parts = line.Split('\t');
                if (parts.Length != 2 || !parts[1].StartsWith("refs/heads/")) continue;
                var br = parts[1].Substring(11);
                var e = new Entry { Branch = br, Sha = parts[0].Trim() };
                if (br.StartsWith(New)) { e.Kind = Kind.New; e.Key = br.Substring(New.Length); }
                else if (br.StartsWith(Claimed)) { e.Kind = Kind.Claimed; e.Key = br.Substring(Claimed.Length); }
                else if (br.StartsWith(Discarded))
                {
                    e.Kind = Kind.Discarded; var rest = br.Substring(Discarded.Length);
                    if (rest.Length > 9 && rest[8] == '-' && DateTime.TryParseExact(rest.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) { e.DiscardedOn = d; e.Key = rest.Substring(9); }
                    else e.Key = rest;
                }
                else continue;
                e.Title = e.Key;
                list.Add(e);
            }
            return list;
        }

        private static async Task EnsureCache()
        {
            if (Directory.Exists(Path.Combine(Cache, "objects"))) return;
            Directory.CreateDirectory(Cache);
            var (c, o) = await Git(null, "init -q --bare " + Q(Cache));
            if (c != 0) throw new Exception("cache: " + GitHub.First(o));
        }

        /// <summary>Everything in the inbox, with each project's catalyzer.json read (one fetch when something is new).</summary>
        public static async Task<List<Entry>> Look(string url)
        {
            var heads = await Heads(url);
            if (heads.Count == 0) return heads;
            await EnsureCache();
            bool missing = false;
            foreach (var h in heads) { var (c, _) = await Git(Cache, "cat-file -e " + h.Sha + "^{commit}", 15000); if (c != 0) { missing = true; break; } }
            if (missing)
            {
                var (c, o) = await Git(Cache, "fetch -q --prune " + Q(url) + " \"+refs/heads/*:refs/heads/*\"", 300000);
                if (c != 0) throw new Exception("fetch: " + GitHub.First(o));
            }
            foreach (var h in heads)
            {
                var (c, json) = await Git(Cache, "show " + h.Sha + ":catalyzer.json", 15000);
                if (c == 0)
                {
                    try
                    {
                        var j = JsonNode.Parse(json)?.AsObject();
                        string S(string k) { try { return j?[k]?.GetValue<string>(); } catch { return null; } }
                        h.Title = S("name") ?? h.Key; h.Description = S("description") ?? ""; h.Group = S("group");
                        h.Category = LabTypes.Find(S("category") ?? S("type"))?.Id ?? "software";
                    }
                    catch { }
                }
                var (c2, when) = await Git(Cache, "log -1 --format=%cI " + h.Sha, 15000);
                if (c2 == 0 && DateTimeOffset.TryParse(when.Trim(), out var w)) h.When = w.LocalDateTime;
            }
            return heads;
        }

        // ------------------------------------------------------------------ moving branches (atomic, with a lease)

        /// <summary>Rename a branch on the inbox in one push, only if it's still at the sha we saw (false = someone else moved it).</summary>
        private static async Task<(bool ok, string say)> Move(string url, Entry e, string toBranch)
        {
            await EnsureCache();
            var (c, o) = await Git(Cache, "push -q --atomic --force-with-lease=refs/heads/" + e.Branch + ":" + e.Sha + " " + Q(url) + " " + e.Sha + ":refs/heads/" + toBranch + " :refs/heads/" + e.Branch, 120000);
            return c == 0 ? (true, "") : (false, GitHub.First(o));
        }

        private static async Task<(bool ok, string say)> Delete(string url, string branch)
        {
            var (c, o) = await Git(null, "push -q " + Q(url) + " :refs/heads/" + branch, 120000);
            return c == 0 ? (true, "") : (false, GitHub.First(o));
        }

        public static Task<(bool ok, string say)> Claim(string url, Entry e) => Move(url, e, Claimed + e.Key);
        public static Task<(bool ok, string say)> Discard(string url, Entry e, DateTime? now = null) => Move(url, e, Discarded + (now ?? DateTime.Now).ToString("yyyyMMdd") + "-" + e.Key);
        public static Task<(bool ok, string say)> Undo(string url, Entry e) => Move(url, e, New + e.Key);
        /// <summary>A claim that never finished (a PC crashed mid-add): back to new.</summary>
        public static Task<(bool ok, string say)> Release(string url, Entry e) => Move(url, e, New + e.Key);

        /// <summary>Discarded more than 30 days ago: deleted from the inbox.</summary>
        public static async Task<List<string>> PruneDiscarded(string url, IEnumerable<Entry> entries, DateTime? now = null)
        {
            var gone = new List<string>();
            var t = now ?? DateTime.Now;
            foreach (var e in entries.Where(x => x.Kind == Kind.Discarded && x.DiscardedOn is DateTime d && t - d > KeepDiscarded))
                if ((await Delete(url, e.Branch)).ok) gone.Add(e.Branch);
            return gone;
        }

        // ------------------------------------------------------------------ adding to The Lab

        public sealed class AddPlan
        {
            public string Name = "", Category = "software", Description = "", Group;
            public bool GitHub;
            public string GitHubName;
            public bool Private = true;
        }

        /// <summary>
        /// ADD TO LAB, in order (OneDrive first): every check, the claim, the repo in the source folder, The Lab (history
        /// saved and checked), GitHub only if asked, then the inbox branch is deleted. A failure after the claim leaves
        /// the claimed branch in the inbox (RELEASE puts it back) and nothing is deleted.
        /// </summary>
        public static async Task<Result> Add(string url, Entry e, AddPlan p, string labRoot, string sourceRoot,
            Func<string, Task<bool>> gitHubHas, Func<string, string, bool, Task<GitHub.Repo>> gitHubCreate, Progress say = null)
        {
            say ??= (a, b, c, d) => { };
            var r = new Result();
            p.Name = (p.Name ?? "").Trim();
            if (LabTypes.NameProblem(p.Name) is string np) { r.Say = np; return r; }
            if (labRoot == null || !Directory.Exists(labRoot)) { r.Say = "SET THE LAB FOLDER FIRST  //  SETTINGS → THE LAB"; return r; }
            if (sourceRoot == null || !Directory.Exists(sourceRoot)) { r.Say = "THE SOURCE FOLDER ISN'T THERE"; return r; }
            var dir = Path.Combine(sourceRoot, p.Name);
            if (Directory.Exists(dir) || File.Exists(dir)) { r.Say = "A FOLDER CALLED " + p.Name.ToUpperInvariant() + " IS ALREADY IN " + sourceRoot.ToUpperInvariant(); return r; }
            var labDir = Path.Combine(LabV2.ProjectsDir(labRoot), LabV2.CategoryPath(p.Category), Vault.SafeName(p.Name));
            if (Directory.Exists(labDir) && Directory.EnumerateFileSystemEntries(labDir).Any()) { r.Say = "THE LAB ALREADY HAS " + LabV2.RelTo(labRoot, labDir).ToUpperInvariant(); return r; }
            var ghName = string.IsNullOrWhiteSpace(p.GitHubName) ? p.Name : p.GitHubName.Trim();
            if (p.GitHub && gitHubHas != null)
            {
                say("check", "CHECKING GITHUB...", true, true);
                try { if (await gitHubHas(ghName)) { r.Say = "GITHUB ALREADY HAS A REPO CALLED " + ghName.ToUpperInvariant(); return r; } }
                catch (Exception ex) { r.Say = "GITHUB: " + ex.Message.ToUpperInvariant(); return r; }
            }
            say("check", "CHECKS PASSED", true, false);

            // the claim
            if (e.Kind == Kind.New)
            {
                say("claim", "CLAIMING IT IN THE INBOX...", true, true);
                var (ok, why) = await Claim(url, e);
                if (!ok) { r.Say = "SOMEONE ELSE GOT IT FIRST (ANOTHER PC?)  //  " + why.ToUpperInvariant(); say("claim", r.Say, false, false); return r; }
                e.Kind = Kind.Claimed; e.Branch = Claimed + e.Key;
                say("claim", "CLAIMED", true, false);
            }

            // the repo on this PC, from the cache
            say("repo", "MAKING " + dir.ToUpperInvariant() + "...", true, true);
            foreach (var a in new[] { "clone -q --no-checkout " + Q(Cache) + " " + Q(dir), null })
            {
                if (a == null) break;
                var (c, o) = await Git(null, a, 300000);
                if (c != 0) { r.Say = "CLONE: " + GitHub.First(o).ToUpperInvariant(); say("repo", r.Say, false, false); return r; }
            }
            foreach (var a in new[] { "checkout -q -B main " + e.Sha, "remote remove origin" })
            {
                var (c, o) = await Git(dir, a, 120000);
                if (c != 0) { r.Say = "GIT " + a.Split(' ')[0].ToUpperInvariant() + ": " + GitHub.First(o).ToUpperInvariant(); say("repo", r.Say, false, false); return r; }
            }
            var (_, others) = await Git(dir, "for-each-ref --format=%(refname:short) refs/heads", 15000);
            foreach (var b in others.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x != "" && x != "main")) await Git(dir, "branch -q -D " + Q(b), 15000);
            r.Folder = dir;
            say("repo", "ON THIS PC  //  " + dir.ToUpperInvariant(), true, false);

            // The Lab: OneDrive first
            say("lab", "ADDING IT TO THE LAB (ITS HISTORY TO ONEDRIVE)...", true, true);
            var ar = await LabV2.AddRepo(dir, labRoot, string.IsNullOrWhiteSpace(p.Description) ? e.Description : p.Description, p.Category, p.Group);
            if (!ar.Ok) { r.Say = ar.Say; say("lab", r.Say, false, false); return r; }
            r.Item = ar.Item;
            say("lab", ar.Say, true, false);

            // GitHub, only if asked (never the upstream: OneDrive stays first)
            if (p.GitHub && gitHubCreate != null)
            {
                say("github", "CREATING " + ghName.ToUpperInvariant() + " ON GITHUB" + (p.Private ? " (PRIVATE)" : "") + "...", true, true);
                try
                {
                    var repo = await gitHubCreate(ghName, p.Description ?? "", p.Private);
                    var (c1, o1) = await Git(dir, "remote add origin " + Q(repo.CloneUrl), 15000);
                    if (c1 != 0) throw new Exception(GitHub.First(o1));
                    var (c2, o2) = await Git(dir, "push -q origin main", 300000);
                    if (c2 != 0) throw new Exception(GitHub.First(o2));
                    r.GitHubUrl = repo.HtmlUrl;
                    say("github", "ON GITHUB  //  " + repo.HtmlUrl.ToUpperInvariant(), true, false);
                }
                catch (Exception ex) { say("github", "GITHUB: " + ex.Message.ToUpperInvariant() + "  //  IT'S IN THE LAB; PUBLISH LATER FROM ITS GIT WINDOW", false, false); }
            }

            // done: the inbox branch goes
            say("inbox", "CLEARING IT FROM THE INBOX...", true, true);
            var (dok, dwhy) = await Delete(url, e.Branch);
            say("inbox", dok ? "CLEARED FROM THE INBOX" : "STILL IN THE INBOX (" + dwhy.ToUpperInvariant() + ")  //  REMOVE IT THERE LATER", dok, false);
            r.Ok = true;
            r.Say = "ADDED  //  " + LabV2.RelTo(labRoot, ar.Item.Folder).ToUpperInvariant();
            return r;
        }

        // ------------------------------------------------------------------ setting up the inbox

        public const string Rulebook =
@"# Atlas Remote Inbox: rules for any Claude session

This repo is Aaron's **Remote Inbox**. Projects started away from his PC (the phone, a cloud chat) land here, and
Catalyzer on his PC adds them to The Lab in OneDrive. Follow these rules exactly.

1. **A new project = a new branch** named `remote/<kebab-case-name>` (for example `remote/meal-planner`), started from
   an empty history (`git checkout --orphan remote/meal-planner`, then remove everything this README branch had).
2. **Never push to `main`.** `main` holds only this rulebook.
3. **Put a `catalyzer.json` at the project's root:**
   ```json
   { ""name"": ""Meal Planner"", ""category"": ""software"", ""description"": ""one line: what it is"", ""group"": null }
   ```
   `category` is one of: software, hardware, literature, games, photography, art, video, music, business, life.
4. Follow the Catalyzer Development Principles (github.com/AaronPierdon/Catalyzer/tree/main/principles) for the
   project's layout and docs.
5. **Never commit secrets** (keys, tokens, passwords) and nothing over 50 MB.
6. Keep working on the same branch until Aaron adds it to The Lab; after that the branch disappears and the project
   lives in The Lab.
";

        /// <summary>The inbox repo exists (private) with its rulebook on main; made if it's missing. Returns its clone URL.</summary>
        public static async Task<string> Ensure(Func<string, Task<bool>> gitHubHas, Func<string, string, bool, Task<GitHub.Repo>> gitHubCreate, Func<Task<string>> login, string tempRoot = null)
        {
            var who = await login();
            var url = "https://github.com/" + who + "/" + RepoName + ".git";
            if (await gitHubHas(RepoName)) return url;
            var repo = await gitHubCreate(RepoName, "Atlas Remote: projects started away from the PC, waiting to be added to The Lab", true);
            var tmp = Path.Combine(tempRoot ?? Path.GetTempPath(), "atlas-inbox-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(tmp);
            try
            {
                File.WriteAllText(Path.Combine(tmp, "CLAUDE.md"), Rulebook.Replace("\r\n", "\n"), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(tmp, "README.md"), "# Atlas Remote Inbox\n\nSee CLAUDE.md. Projects arrive as `remote/<name>` branches; Catalyzer adds them to The Lab.\n", new UTF8Encoding(false));
                foreach (var a in new[] { "init -q -b main", "add -A", "commit -q -m \"The Remote Inbox's rulebook\"", "remote add origin " + Q(repo.CloneUrl), "push -q -u origin main" })
                {
                    var (c, o) = await Git(tmp, a, 120000);
                    if (c != 0) throw new Exception("inbox setup (" + a.Split(' ')[0] + "): " + GitHub.First(o));
                }
            }
            finally { try { foreach (var f in Directory.GetFiles(tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(tmp, true); } catch { } }
            return repo.CloneUrl;
        }
    }
}
