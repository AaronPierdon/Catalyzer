using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Catalyzer.Lab
{
    /// <summary>
    /// Clean up and remove (ROADMAP R32): one plan, one summary approved first, then each step with its result. Retire
    /// is the default (reversible); nothing is deleted outright except a GitHub repo, and only on a typed name. Files
    /// go to the Recycle Bin (this PC) or OneDrive's recycle bin (~30 days). No UI here: the dialog and the tests use it.
    /// </summary>
    public sealed class LabRemove
    {
        public enum GitHubWay { Retire, Delete, Keep }

        public sealed class Target
        {
            public string Name, Folder, GitHubKey;   // GitHubKey: "owner/repo" (null = not on GitHub)
            public LabManifest.Facts Facts = new LabManifest.Facts();
            /// <summary>A member of a group repo: its folder is inside the group's work tree.</summary>
            public string GroupWorkTree;
            /// <summary>This is a group: its work tree is <see cref="Folder"/>, its git directory is beside the repos.</summary>
            public bool IsGroup;
            public int Members;
            public List<(string name, string folder)> Children = new List<(string, string)>();
        }

        public sealed class Options
        {
            public GitHubWay GitHub = GitHubWay.Retire;
            public bool RemoveClone = true, RemoveLabFolder = true, TakeChildrenOut = true;
            /// <summary>For a group member: true = retire (rename the folder RETIRE--name), false = remove it.</summary>
            public bool RetireMember = true;
            /// <summary>The typed name (needed for a GitHub delete, and to drop a clone with unpushed work).</summary>
            public string Typed = "";
        }

        /// <summary>What the steps need from the outside world (GitHub, OneDrive, the Recycle Bin, git). Tests fake them.</summary>
        public sealed class World
        {
            public Func<string, Task<string>> GitHubRetire;              // owner/repo → new owner/repo
            public Func<string, Task> GitHubDelete;
            public Func<string, Task<bool>> CloudDeleteLabPath;         // Lab path → true if it was there (to OneDrive's recycle bin)
            public Action<string> Recycle;                              // folder → Recycle Bin
            public Func<string, Task<(int changes, int ahead, string why)>> Unsaved;   // repo folder → uncommitted / unpushed
            public Func<string, string, Task> CommitManifest;           // folder, message: commit catalyzer.json alone + push
            public Func<string, string, Task<GroupRepo.SyncResult>> GroupSync;   // work tree, message
            public LabRoot Lab;
        }

        public Target T { get; }
        public Options O { get; }
        public LabRemove(Target t, Options o) { T = t; O = o; }

        public bool IsMember => T.GroupWorkTree != null;
        public bool DeleteConfirmed => string.Equals((O.Typed ?? "").Trim(), T.Name, StringComparison.Ordinal);

        /// <summary>Every line the summary shows, in the order they'll run. Empty = nothing to do.</summary>
        public List<string> Summary(string labLocal = null)
        {
            var s = new List<string>();
            if (T.Children.Count > 0)
                s.Add(O.TakeChildrenOut ? "Take " + T.Children.Count + " project(s) out of it (their parent is cleared): " + string.Join(", ", T.Children.Select(c => c.name))
                                        : "STOP: it holds " + T.Children.Count + " project(s): " + string.Join(", ", T.Children.Select(c => c.name)));
            if (IsMember)
            {
                s.Add(O.RetireMember ? "Rename its folder to " + LabTypes.RetirePrefix + Path.GetFileName(T.Folder) + " in its group, and commit that"
                                     : "Send its folder to the recycle bin (OneDrive keeps it ~30 days) and commit the removal in its group (history keeps it)");
                return s;
            }
            if (T.GitHubKey != null)
                s.Add(O.GitHub switch
                {
                    GitHubWay.Retire => "GitHub: rename " + T.GitHubKey + " to " + Retired(T.GitHubKey) + " and archive it (read-only; reversible)",
                    GitHubWay.Delete => "GitHub: DELETE " + T.GitHubKey + " for good (can't be undone)",
                    _ => "GitHub: keep " + T.GitHubKey,
                });
            if (T.Facts.Lab != null && O.RemoveLabFolder && !T.IsGroup)
                s.Add("OneDrive: send the Lab folder " + T.Facts.Lab + " to the recycle bin (~30 days)");
            if (T.IsGroup)
            {
                if (O.RemoveLabFolder) s.Add("OneDrive: send the group's folder " + (T.Facts.Lab ?? T.Folder) + " to the recycle bin, with ALL " + T.Members + " project(s) in it (~30 days)");
                if (O.RemoveClone) s.Add("This PC: send its git folder to the Recycle Bin");
            }
            else if (O.RemoveClone) s.Add("This PC: send " + T.Folder + " to the Recycle Bin");
            return s;
        }

        /// <summary>Why it can't run as chosen (null = it can).</summary>
        public string Problem()
        {
            if (T.Children.Count > 0 && !O.TakeChildrenOut) return "IT HOLDS OTHER PROJECTS: TAKE THEM OUT, OR REMOVE THEM FIRST";
            if (!IsMember && O.GitHub == GitHubWay.Delete && !DeleteConfirmed) return "TYPE " + T.Name.ToUpperInvariant() + " TO DELETE IT ON GITHUB";
            if (!IsMember && O.GitHub == GitHubWay.Keep && !O.RemoveClone && !O.RemoveLabFolder && T.Children.Count == 0) return "NOTHING CHOSEN";
            return null;
        }

        public static string Retired(string key)
        {
            var i = key.IndexOf('/');
            var name = i >= 0 ? key.Substring(i + 1) : key;
            var owner = i >= 0 ? key.Substring(0, i + 1) : "";
            return owner + (name.StartsWith(LabTypes.RetirePrefix, StringComparison.OrdinalIgnoreCase) ? name : LabTypes.RetirePrefix + name);
        }

        public sealed class Step { public string What; public bool Ok; public string Say; }

        /// <summary>Run it. Stops at the first step that fails (what's done stays done); a clone with unsaved work is
        /// refused unless the name was typed.</summary>
        public async Task<List<Step>> Run(World w)
        {
            var done = new List<Step>();
            if (Problem() is string bad) { done.Add(new Step { What = "check", Ok = false, Say = bad }); return done; }
            async Task<bool> Do(string what, Func<Task<string>> act)
            {
                try { var say = await act(); done.Add(new Step { What = what, Ok = true, Say = say }); return true; }
                catch (Exception ex) { done.Add(new Step { What = what, Ok = false, Say = ex.Message }); return false; }
            }

            // safety first: never lose unpushed work by surprise
            if (!IsMember && O.RemoveClone && !T.IsGroup && w.Unsaved != null && Directory.Exists(T.Folder))
            {
                var (changes, ahead, why) = await w.Unsaved(T.Folder);
                if ((changes > 0 || ahead > 0) && !DeleteConfirmed)
                {
                    done.Add(new Step { What = "check", Ok = false, Say = T.Name.ToUpperInvariant() + " HAS " + (changes > 0 ? changes + " UNCOMMITTED CHANGE(S)" : "") + (changes > 0 && ahead > 0 ? " AND " : "") + (ahead > 0 ? ahead + " UNPUSHED COMMIT(S)" : "") + "  //  TYPE ITS NAME TO REMOVE IT ANYWAY" + (why != null ? " (" + why + ")" : "") });
                    return done;
                }
            }

            foreach (var (name, folder) in T.Children)
            {
                if (!O.TakeChildrenOut) break;
                if (!await Do("child " + name, async () =>
                {
                    LabManifest.Set(folder, new Dictionary<string, JsonNode> { [LabManifest.KeyParent] = null });
                    if (w.CommitManifest != null) await w.CommitManifest(folder, name + ": out of " + T.Name + " (The Lab)");
                    return "TOOK " + name.ToUpperInvariant() + " OUT";
                })) return done;
            }

            if (IsMember)
            {
                var leaf = Path.GetFileName(T.Folder);
                if (O.RetireMember)
                {
                    var to = Path.Combine(Path.GetDirectoryName(T.Folder), leaf.StartsWith(LabTypes.RetirePrefix, StringComparison.OrdinalIgnoreCase) ? leaf : LabTypes.RetirePrefix + leaf);
                    if (!await Do("retire", () => { if (!string.Equals(to, T.Folder, StringComparison.OrdinalIgnoreCase)) { if (Directory.Exists(to)) throw new IOException(Path.GetFileName(to) + " IS ALREADY THERE"); Directory.Move(T.Folder, to); } return Task.FromResult("RENAMED TO " + Path.GetFileName(to).ToUpperInvariant()); })) return done;
                }
                else if (!await Do("remove", () => { w.Recycle(T.Folder); return Task.FromResult("SENT TO THE RECYCLE BIN"); })) return done;
                if (w.GroupSync != null)
                    await Do("commit", async () => { var r = await w.GroupSync(T.GroupWorkTree, Path.GetFileName(T.GroupWorkTree) + ": " + (O.RetireMember ? "retired " : "removed ") + leaf + " (The Lab)"); if (!r.Ok) throw new Exception(r.Say); return r.Say; });
                return done;
            }

            if (T.GitHubKey != null && O.GitHub == GitHubWay.Retire)
            { if (!await Do("github", async () => "RETIRED ON GITHUB AS " + (await w.GitHubRetire(T.GitHubKey)).ToUpperInvariant())) return done; }
            else if (T.GitHubKey != null && O.GitHub == GitHubWay.Delete)
            { if (!await Do("github", async () => { await w.GitHubDelete(T.GitHubKey); return "DELETED ON GITHUB"; })) return done; }

            if (O.RemoveLabFolder && T.Facts.Lab != null && !T.IsGroup)
            {
                if (!await Do("lab", async () =>
                {
                    if (w.CloudDeleteLabPath != null) return await w.CloudDeleteLabPath(T.Facts.Lab) ? "LAB FOLDER SENT TO ONEDRIVE'S RECYCLE BIN" : "NO LAB FOLDER IN ONEDRIVE";
                    var local = w.Lab?.LocalOf(T.Facts.Lab);
                    if (local == null || !Directory.Exists(local)) return "NO LAB FOLDER ON THIS PC";
                    w.Recycle(local); return "LAB FOLDER SENT TO THE RECYCLE BIN (ONEDRIVE TAKES THE REMOVAL UP)";
                })) return done;
            }

            if (T.IsGroup)
            {
                var gitDir = new GroupRepo(T.Folder).GitDir();
                if (O.RemoveLabFolder && !await Do("lab", async () =>
                {
                    if (w.CloudDeleteLabPath != null && T.Facts.Lab != null && await w.CloudDeleteLabPath(T.Facts.Lab)) return "GROUP FOLDER SENT TO ONEDRIVE'S RECYCLE BIN";
                    if (Directory.Exists(T.Folder)) w.Recycle(T.Folder);
                    return "GROUP FOLDER SENT TO THE RECYCLE BIN";
                })) return done;
                if (O.RemoveClone && gitDir != null && Directory.Exists(gitDir)) await Do("clone", () => { w.Recycle(gitDir); return Task.FromResult("GIT FOLDER SENT TO THE RECYCLE BIN"); });
                return done;
            }

            if (O.RemoveClone && Directory.Exists(T.Folder)) await Do("clone", () => { w.Recycle(T.Folder); return Task.FromResult("SENT " + T.Folder.ToUpperInvariant() + " TO THE RECYCLE BIN"); });
            return done;
        }
    }
}
