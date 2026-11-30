using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Catalyzer.Lab;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>Group repos (R29, R30) against throwaway folders: the work tree stands in for OneDrive, a second work tree
    /// for another PC's OneDrive copy, bare repos for GitHub.</summary>
    public class GroupTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "labgroup-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private string Src => Path.Combine(_tmp, "repos");
        private string LabDir => Path.Combine(_tmp, "OneDrive", "[+] Me", "Lab");
        private string Remote(string n) => Path.Combine(_tmp, "remotes", n + ".git");
        public GroupTests() { Directory.CreateDirectory(Src); Directory.CreateDirectory(LabDir); Directory.CreateDirectory(Path.Combine(_tmp, "remotes")); }
        public void Dispose() { try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { } }

        public static string Git(string dir, string args)
        {
            var psi = new ProcessStartInfo("git", "-C \"" + dir + "\" " + args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi); var o = p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit();
            return o.Trim();
        }

        private async Task<GroupRepo.Made> MakeGroup(string type = "music", string name = "2026", string kind = "year")
        {
            var m = await GroupRepo.Create(new GroupRepo.Spec { Type = type, Group = name, Kind = kind, SourceRoot = Src, Lab = new LabRoot { LocalOverride = LabDir }, TestRemote = Remote(LabTypes.GroupRepoName(type, kind, name)) }, null);
            Assert.True(m.Ok, m.Error);
            return m;
        }

        private static void W(string path, string text) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, text); }

        [Fact]
        public async Task CreateKeepsGitOutOfTheWorkTree()
        {
            var m = await MakeGroup();
            Assert.Equal(Path.Combine(LabDir, "Media", "Music", "Years", "2026"), m.WorkTree);
            Assert.Equal(Path.Combine(Src, ".lab", "Music-2026.git"), m.GitDir);
            var g = new GroupRepo(m.WorkTree);
            Assert.True(File.Exists(g.PointerPath)); Assert.False(Directory.Exists(g.PointerPath));   // a pointer file, not a .git folder
            var ptr = File.ReadAllText(g.PointerPath);
            Assert.StartsWith("gitdir: ../", ptr);                                                    // relative: portable between PCs
            Assert.True(g.Attached);
            Assert.Equal(Path.GetFullPath(m.GitDir), g.GitDir());
            var mf = JsonNode.Parse(File.ReadAllText(Path.Combine(m.WorkTree, "catalyzer.json"))).AsObject();
            Assert.Equal("music", (string)mf["type"]); Assert.Equal("year", (string)mf["group"]); Assert.Equal("Media/Music/Years/2026", (string)mf["lab"]); Assert.Equal("music-2026", (string)mf["id"]);
            Assert.Contains(GroupRepo.FrontDoorStart, File.ReadAllText(Path.Combine(m.WorkTree, "README.md")));
            Assert.True(File.Exists(Path.Combine(m.WorkTree, "docs", "NOTES.md")));
            Assert.Equal(Git(m.WorkTree, "rev-parse HEAD"), Git(Remote("Music-2026"), "rev-parse main"));
            Assert.Equal("", Git(m.WorkTree, "status --porcelain"));
        }

        [Fact]
        public async Task GroupChecksMakeNothingOnFailure()
        {
            await MakeGroup();
            var again = await GroupRepo.Create(new GroupRepo.Spec { Type = "music", Group = "2026", Kind = "year", SourceRoot = Src, Lab = new LabRoot { LocalOverride = LabDir }, TestRemote = Remote("x") }, null);
            Assert.False(again.Ok); Assert.Contains("ALREADY", again.Error);
            var badKind = await GroupRepo.Create(new GroupRepo.Spec { Type = "music", Group = "Ambient", Kind = "universe", SourceRoot = Src, Lab = new LabRoot { LocalOverride = LabDir } }, null);
            Assert.False(badKind.Ok);
            Assert.False(Directory.Exists(Path.Combine(LabDir, "Music", "Ambient")));
            var misc = await GroupRepo.Create(new GroupRepo.Spec { Type = "literature", Group = "Unsorted", Kind = "misc", SourceRoot = Src, Lab = new LabRoot { LocalOverride = LabDir }, TestRemote = Remote("Literature-Misc") }, null);
            Assert.True(misc.Ok, misc.Error);
            Assert.Equal("Literature-Misc", misc.RepoName); Assert.Equal(Path.Combine(LabDir, "Literature", "Misc"), misc.WorkTree);
            var badYear = await GroupRepo.Create(new GroupRepo.Spec { Type = "music", Group = "Twenty", Kind = "year", SourceRoot = Src, Lab = new LabRoot { LocalOverride = LabDir } }, null);
            Assert.False(badYear.Ok); Assert.Contains("2026", badYear.Error);
        }

        [Fact]
        public async Task TheAllowlistTracksOnlyWhatBelongsInGit()
        {
            var m = await MakeGroup();
            var g = new GroupRepo(m.WorkTree);
            var (ok, id, dir, _) = await g.AddMember("Song A", "a test song", new[] { "music-2026" });
            Assert.True(ok); Assert.Equal("song-a", id);
            Assert.Equal("music-2026", (string)JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "catalyzer.json")))["parent"]);
            W(Path.Combine(dir, "Song A.bwproject"), "bitwig");
            W(Path.Combine(dir, ".bitwig-project"), "");
            W(Path.Combine(dir, "recordings", "take1.wav"), "big audio");
            W(Path.Combine(dir, "samples", "kick.wav"), "kick");
            W(Path.Combine(dir, "mix.wav"), "bounce");
            W(Path.Combine(m.WorkTree, "stray.txt"), "x");
            var r = await g.Sync(null, 50);
            Assert.True(r.Ok, r.Say); Assert.True(r.Committed); Assert.True(r.Pushed);
            var files = Git(m.WorkTree, "ls-files").Split('\n').Select(x => x.Trim().Trim('"')).OrderBy(x => x).ToList();
            Assert.Equal(new[] { ".gitignore", "README.md", "Song A/Song A.bwproject", "Song A/catalyzer.json", "Song A/notes.md", "catalyzer.json", "docs/NOTES.md" }.OrderBy(x => x), files);
            Assert.Contains("Song A", Git(m.WorkTree, "log -1 --format=%s"));
            var again = await g.Sync(null, 50);
            Assert.False(again.Committed); Assert.StartsWith("NOTHING NEW", again.Say);
            Assert.False((await g.AddMember("Song A", "", new string[0])).ok);   // already there
        }

        [Fact]
        public async Task TrackFilesBringsInOneFileNotItsFolder()
        {
            var m = await MakeGroup();
            var g = new GroupRepo(m.WorkTree);
            var (_, _, dir, _) = await g.AddMember("Song B", "", new string[0]);
            W(Path.Combine(dir, "mix", "notes [v2].pdf"), "pdf");
            W(Path.Combine(dir, "mix", "huge.wav"), "audio");
            Assert.Equal(1, g.Track(new[] { "Song B/mix/notes [v2].pdf" }));
            Assert.Equal(0, g.Track(new[] { "Song B/mix/notes [v2].pdf" }));   // once is enough
            await g.Sync(null, 50);
            var files = Git(m.WorkTree, "ls-files");
            Assert.Contains("Song B/mix/notes [v2].pdf", files);
            Assert.DoesNotContain("huge.wav", files);
        }

        /// <summary>Another PC: its own git directory, its own copy of the OneDrive folder (OneDrive keeps the files equal).</summary>
        private async Task<GroupRepo> SecondPc(GroupRepo.Made m)
        {
            var wt2 = Path.Combine(_tmp, "pc2", "OneDrive", "Music", "2026");
            CopyDir(m.WorkTree, wt2, skipPointer: true);
            var g2 = new GroupRepo(wt2);
            Assert.False(g2.Attached);
            var (ok, say) = await g2.Attach(Path.Combine(_tmp, "pc2", "repos", ".lab", "Music-2026.git"), Remote("Music-2026"));
            Assert.True(ok, say);
            Assert.True(g2.Attached);
            Assert.Equal("", Git(wt2, "status --porcelain"));                 // attach touched no file and sees no change
            return g2;
        }

        private static void CopyDir(string from, string to, bool skipPointer)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(from, f);
                if (skipPointer && rel == ".git") continue;
                var dest = Path.Combine(to, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(f, dest, true);
            }
        }

        [Fact]
        public async Task APcThatIsBehindCatchesUpWithoutADuplicateCommit()
        {
            var m = await MakeGroup();
            var g1 = new GroupRepo(m.WorkTree);
            await g1.AddMember("Song A", "", new string[0]);
            var g2 = await SecondPc(m);

            W(Path.Combine(m.WorkTree, "Song A", "notes.md"), "# Song A\nv2 from pc1\n");
            var r1 = await g1.Sync(null, 50); Assert.True(r1.Pushed);
            File.Copy(Path.Combine(m.WorkTree, "Song A", "notes.md"), Path.Combine(g2.WorkTree, "Song A", "notes.md"), true);   // OneDrive syncs it

            var r2 = await g2.Sync(null, 50);
            Assert.True(r2.Ok, r2.Say); Assert.True(r2.MovedToRemote); Assert.False(r2.Committed); Assert.False(r2.KeptBackup);
            Assert.Equal(Git(m.WorkTree, "rev-parse HEAD"), Git(g2.WorkTree, "rev-parse HEAD"));

            // and the other way round
            W(Path.Combine(g2.WorkTree, "Song A", "Song A.bwproject"), "from pc2");
            var r3 = await g2.Sync(null, 50); Assert.True(r3.Committed && r3.Pushed);
            File.Copy(Path.Combine(g2.WorkTree, "Song A", "Song A.bwproject"), Path.Combine(m.WorkTree, "Song A", "Song A.bwproject"), true);
            var r4 = await g1.Sync(null, 50);
            Assert.True(r4.MovedToRemote); Assert.False(r4.Committed);
            Assert.Equal(Git(g2.WorkTree, "rev-parse HEAD"), Git(m.WorkTree, "rev-parse HEAD"));
        }

        [Fact]
        public async Task ADivergedHistoryIsKeptAndTheFilesWin()
        {
            var m = await MakeGroup();
            var g1 = new GroupRepo(m.WorkTree);
            await g1.AddMember("Song A", "", new string[0]);
            var g2 = await SecondPc(m);
            // pc2 commits while offline (never pushed)
            W(Path.Combine(g2.WorkTree, "Song A", "notes.md"), "pc2 offline idea\n");
            Git(g2.WorkTree, "add -A"); Git(g2.WorkTree, "commit -q -m offline-pc2");
            // pc1 pushes something else
            W(Path.Combine(m.WorkTree, "Song A", "Song A.bwproject"), "pc1 project");
            await g1.Sync(null, 50);
            // OneDrive brings pc1's file to pc2 (pc2's notes.md stays as it is on its disk)
            File.Copy(Path.Combine(m.WorkTree, "Song A", "Song A.bwproject"), Path.Combine(g2.WorkTree, "Song A", "Song A.bwproject"), true);
            var r = await g2.Sync(null, 50);
            Assert.True(r.Ok, r.Say); Assert.True(r.KeptBackup); Assert.True(r.MovedToRemote); Assert.True(r.Committed); Assert.True(r.Pushed);
            Assert.NotEqual("", Git(g2.WorkTree, "for-each-ref refs/lab-backup"));
            Assert.Equal("pc2 offline idea", Git(g2.WorkTree, "show HEAD:\"Song A/notes.md\""));   // the files won
            Assert.Equal("pc1 project", Git(g2.WorkTree, "show HEAD:\"Song A/Song A.bwproject\""));
        }

        [Fact]
        public async Task OfflineCommitsLocallyAndPushesLater()
        {
            var m = await MakeGroup();
            var g = new GroupRepo(m.WorkTree);
            var remote = Remote("Music-2026");
            Directory.Move(remote, remote + ".away");
            W(Path.Combine(m.WorkTree, "docs", "NOTES.md"), "# NOTES\n\n## Notes\n- offline\n");
            var r = await g.Sync(null, 50);
            Assert.True(r.Ok, r.Say); Assert.True(r.Offline); Assert.True(r.Committed); Assert.False(r.Pushed);
            Directory.Move(remote + ".away", remote);
            var r2 = await g.Sync(null, 50);
            Assert.True(r2.Pushed, r2.Say);
            Assert.Equal(Git(m.WorkTree, "rev-parse HEAD"), Git(remote, "rev-parse main"));
        }

        [Fact]
        public async Task ABrokenPointerIsNotAttached()
        {
            var m = await MakeGroup();
            var g = new GroupRepo(m.WorkTree);
            File.SetAttributes(g.PointerPath, FileAttributes.Normal);
            File.WriteAllText(g.PointerPath, "gitdir: ../../nowhere.git\n");
            Assert.True(g.HasPointer); Assert.False(g.Attached);
            var r = await g.Sync(null, 50);
            Assert.False(r.Ok); Assert.Contains("NOT ATTACHED", r.Say);
            Assert.False((await g.AddMember("X", "", new string[0])).ok);
        }

        [Theory]
        [InlineData("Song/Song.bwproject", 200_000, GroupRepo.Advice.Include)]
        [InlineData("Song/cover.png", 300_000, GroupRepo.Advice.Include)]
        [InlineData("Song/lyrics.txt", 2_000, GroupRepo.Advice.Include)]
        [InlineData("Song/take1.wav", 9_000_000, GroupRepo.Advice.Skip)]
        [InlineData("Song/recordings/x.json", 100, GroupRepo.Advice.Skip)]
        [InlineData("Song/Thumbs.db", 100, GroupRepo.Advice.Skip)]
        [InlineData("Song/~$draft.docx", 100, GroupRepo.Advice.Skip)]
        [InlineData("Song/huge.pdf", 60_000_000, GroupRepo.Advice.Skip)]
        [InlineData("Song/photo.JPG", 8_000_000, GroupRepo.Advice.Exclude)]
        [InlineData("Song/old.zip", 1_000, GroupRepo.Advice.Exclude)]
        [InlineData("Song/thing.xyz", 1_000, GroupRepo.Advice.Ask)]
        public void JudgingNewFiles(string rel, long size, GroupRepo.Advice want) => Assert.Equal(want, GroupRepo.Judge(rel, size).advice);

        [Fact]
        public async Task NewFilesAreFoundJudgedAndRemembered()
        {
            var m = await MakeGroup();
            var g = new GroupRepo(m.WorkTree);
            var (_, _, dir, _) = await g.AddMember("Song A", "", new string[0]);
            W(Path.Combine(dir, "cover.png"), "png");
            W(Path.Combine(dir, "thing.xyz"), "?");
            W(Path.Combine(dir, "old.zip"), "zip");
            W(Path.Combine(dir, "take.wav"), "audio");                      // skipped: never asked
            W(Path.Combine(m.WorkTree, "loose.txt"), "root file");          // not in a project folder: not asked
            var nf = await g.NewFiles();
            Assert.Equal(new[] { "Song A/cover.png", "Song A/old.zip", "Song A/thing.xyz" }, nf.Select(f => f.Path).OrderBy(x => x));
            var r = await g.Review(new[] { "Song A/cover.png" }, new[] { "Song A/old.zip" }, 50);
            Assert.True(r.Committed && r.Pushed, r.Say);
            var files = Git(m.WorkTree, "ls-files");
            Assert.Contains("Song A/cover.png", files); Assert.Contains("lab-review.json", files); Assert.DoesNotContain("old.zip", files);
            var left = await g.NewFiles();
            Assert.Equal(new[] { "Song A/thing.xyz" }, left.Select(f => f.Path));    // LATER: asked again
            Assert.Contains("Song A/old.zip", g.Excluded());
        }

        [Fact]
        public async Task GroupsAreFoundAtEveryDepthButNotInsideProjects()
        {
            await MakeGroup("music", "2026", "year");
            await MakeGroup("music", "Ambient", "album");
            await MakeGroup("music", "x", "misc");
            Directory.CreateDirectory(Path.Combine(LabDir, "Business", "MOSS", "Photos"));
            File.WriteAllText(Path.Combine(LabDir, "Business", "MOSS", "catalyzer.json"), "{}");
            Directory.CreateDirectory(Path.Combine(LabDir, "_Inbox", "x"));
            var found = GroupRepo.FindGroups(LabDir).Select(d => Path.GetRelativePath(LabDir, d).Replace('\\', '/')).OrderBy(x => x).ToList();
            Assert.Equal(new[] { "Media/Music/Albums/Ambient", "Media/Music/Misc", "Media/Music/Years/2026" }, found);
            Assert.Empty(GroupRepo.FindGroups(Path.Combine(_tmp, "nowhere")));
        }

        [Fact]
        public async Task SizeIsReported() { var m = await MakeGroup(); Assert.True(await new GroupRepo(m.WorkTree).Size() >= 0); }

        // ------------------------------------------------------------------ the Lab repo

        [Fact]
        public async Task TheLabRepoWritesOnlyWhenSomethingChanged()
        {
            var entries = new List<LabRepo.Entry>
            {
                new LabRepo.Entry { Id = "music-2026", Name = "Music-2026", Type = "music", Group = "year", Where = "lab:Music/2026", GitHub = "https://github.com/x/Music-2026" },
                new LabRepo.Entry { Id = "moss", Name = "MOSS", Type = "business", Where = "source:MOSS", Changed = new DateTime(2026, 11, 29) },
            };
            var lab = LabRepo.LabJson("[+] Me/Lab", entries); var idx = LabRepo.IndexJson(entries);
            Assert.Null(await LabRepo.Create(Src, lab, idx, null, Remote("TheLab")));
            Assert.NotNull(await LabRepo.Create(Src, lab, idx, null, Remote("TheLab2")));   // there already
            var dir = LabRepo.Folder(Src);
            Assert.Equal("true", (string)JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "catalyzer.json")))["hidden"]);
            Assert.Null(await LabRepo.Update(Src, lab, idx));                              // nothing changed: no commit
            var n = Git(dir, "rev-list --count HEAD");
            entries.Add(new LabRepo.Entry { Id = "song-a", Name = "Song A", Type = "music", Parent = "music-2026", Where = "lab:Music/2026/Song A" });
            var say = await LabRepo.Update(Src, LabRepo.LabJson("[+] Me/Lab", entries), LabRepo.IndexJson(entries));
            Assert.Contains("PUSHED", say);
            Assert.Equal(int.Parse(n) + 1, int.Parse(Git(dir, "rev-list --count HEAD")));
            Assert.Equal(Git(dir, "rev-parse HEAD"), Git(Remote("TheLab"), "rev-parse main"));
            var text = File.ReadAllText(Path.Combine(dir, "index.json")) + File.ReadAllText(Path.Combine(dir, "lab.json"));
            Assert.DoesNotContain(":\\\\", text); Assert.DoesNotContain("Users", text);    // nothing personal (05 rule 12)
            Assert.Contains("\"kind\": \"year\"", File.ReadAllText(Path.Combine(dir, "lab.json")));
        }

        // ------------------------------------------------------------------ remove

        private sealed class FakeWorld
        {
            public List<string> Calls = new List<string>();
            public string Trash;
            public (int, int, string) UnsavedAnswer = (0, 0, null);
            public LabRemove.World W(LabRoot lab, Func<string, string, Task<GroupRepo.SyncResult>> sync = null) => new LabRemove.World
            {
                GitHubRetire = k => { Calls.Add("retire " + k); return Task.FromResult(LabRemove.Retired(k)); },
                GitHubDelete = k => { Calls.Add("delete " + k); return Task.CompletedTask; },
                CloudDeleteLabPath = null,
                Recycle = f => { Calls.Add("recycle " + Path.GetFileName(f)); Directory.CreateDirectory(Trash); Directory.Move(f, Path.Combine(Trash, Guid.NewGuid().ToString("N"))); },
                Unsaved = f => Task.FromResult(UnsavedAnswer),
                CommitManifest = (f, m) => { Calls.Add("commit " + Path.GetFileName(f)); return Task.CompletedTask; },
                GroupSync = sync,
                Lab = lab,
            };
        }

        [Fact]
        public async Task RemoveRetiresByDefaultAndSaysEverythingFirst()
        {
            var proj = Path.Combine(Src, "Old"); Directory.CreateDirectory(proj);
            var child = Path.Combine(Src, "Kid"); Directory.CreateDirectory(child);
            File.WriteAllText(Path.Combine(child, "catalyzer.json"), "{ \"id\": \"kid\", \"parent\": \"old\" }");
            var labF = Path.Combine(LabDir, "Software", "Old"); Directory.CreateDirectory(labF);
            var t = new LabRemove.Target { Name = "Old", Folder = proj, GitHubKey = "me/Old", Facts = new LabManifest.Facts { Id = "old", Lab = "Software/Old" }, Children = { ("Kid", child) } };
            var rm = new LabRemove(t, new LabRemove.Options());
            var sum = rm.Summary();
            Assert.Equal(4, sum.Count);
            Assert.Contains("RETIRE--Old", sum[1]); Assert.Contains("archive", sum[1]);
            var fw = new FakeWorld { Trash = Path.Combine(_tmp, "trash") };
            var steps = await rm.Run(fw.W(new LabRoot { LocalOverride = LabDir }));
            Assert.All(steps, s => Assert.True(s.Ok, s.Say));
            Assert.Equal(new[] { "commit Kid", "retire me/Old", "recycle Old", "recycle Old" }, fw.Calls);
            Assert.False(JsonNode.Parse(File.ReadAllText(Path.Combine(child, "catalyzer.json"))).AsObject().ContainsKey("parent"));
            Assert.False(Directory.Exists(proj)); Assert.False(Directory.Exists(labF));
        }

        [Fact]
        public async Task RemoveRefusesWhatWouldLoseWork()
        {
            var proj = Path.Combine(Src, "Busy"); Directory.CreateDirectory(proj);
            var t = new LabRemove.Target { Name = "Busy", Folder = proj, GitHubKey = "me/Busy" };
            var fw = new FakeWorld { Trash = Path.Combine(_tmp, "trash"), UnsavedAnswer = (2, 1, null) };
            var steps = await new LabRemove(t, new LabRemove.Options()).Run(fw.W(null));
            Assert.Single(steps); Assert.False(steps[0].Ok); Assert.Contains("UNPUSHED", steps[0].Say);
            Assert.Empty(fw.Calls); Assert.True(Directory.Exists(proj));
            // GitHub delete needs the typed name
            var del = new LabRemove(t, new LabRemove.Options { GitHub = LabRemove.GitHubWay.Delete, RemoveClone = false });
            Assert.NotNull(del.Problem());
            del.O.Typed = "busy"; Assert.NotNull(del.Problem());   // exact, case and all
            del.O.Typed = "Busy"; Assert.Null(del.Problem());
            // children not taken out: stop
            t.Children.Add(("Kid", proj));
            Assert.NotNull(new LabRemove(t, new LabRemove.Options { TakeChildrenOut = false }).Problem());
            // typed name lets an unsaved clone go
            t.Children.Clear();
            var forced = await new LabRemove(t, new LabRemove.Options { Typed = "Busy" }).Run(fw.W(null));
            Assert.All(forced, s => Assert.True(s.Ok, s.Say));
            Assert.False(Directory.Exists(proj));
        }

        [Fact]
        public async Task RemoveAGroupMemberCommitsInTheGroup()
        {
            var m = await MakeGroup();
            var g = new GroupRepo(m.WorkTree);
            var (_, _, a, _) = await g.AddMember("Song A", "", new string[0]);
            var (_, _, b, _) = await g.AddMember("Song B", "", new string[0]);
            var fw = new FakeWorld { Trash = Path.Combine(_tmp, "trash") };
            var world = fw.W(new LabRoot { LocalOverride = LabDir }, (wt, msg) => new GroupRepo(wt).Sync(msg, 50));

            var retire = await new LabRemove(new LabRemove.Target { Name = "Song A", Folder = a, GroupWorkTree = m.WorkTree }, new LabRemove.Options()).Run(world);
            Assert.All(retire, s => Assert.True(s.Ok, s.Say));
            Assert.True(Directory.Exists(Path.Combine(m.WorkTree, "RETIRE--Song A")));
            Assert.Contains("RETIRE--Song A/catalyzer.json", Git(m.WorkTree, "ls-files"));
            Assert.Single(g.Members());                                          // retired ones aren't listed
            Assert.Equal(2, g.Members(retiredToo: true).Count);

            var remove = await new LabRemove(new LabRemove.Target { Name = "Song B", Folder = b, GroupWorkTree = m.WorkTree }, new LabRemove.Options { RetireMember = false }).Run(world);
            Assert.All(remove, s => Assert.True(s.Ok, s.Say));
            Assert.DoesNotContain("Song B/", Git(m.WorkTree, "ls-files"));
            Assert.Contains("Song B", Git(m.WorkTree, "log --all --format=%s"));   // history keeps it
            Assert.Equal(Git(m.WorkTree, "rev-parse HEAD"), Git(Remote("Music-2026"), "rev-parse main"));
        }

        [Fact]
        public async Task RemoveAWholeGroup()
        {
            var m = await MakeGroup();
            await new GroupRepo(m.WorkTree).AddMember("Song A", "", new string[0]);
            var t = new LabRemove.Target { Name = "Music-2026", Folder = m.WorkTree, IsGroup = true, Members = 1, GitHubKey = "me/Music-2026", Facts = new LabManifest.Facts { Lab = "Music/2026" } };
            var rm = new LabRemove(t, new LabRemove.Options());
            Assert.Contains(rm.Summary(), l => l.Contains("ALL 1 project"));
            var fw = new FakeWorld { Trash = Path.Combine(_tmp, "trash") };
            var steps = await rm.Run(fw.W(new LabRoot { LocalOverride = LabDir }));
            Assert.All(steps, s => Assert.True(s.Ok, s.Say));
            Assert.False(Directory.Exists(m.WorkTree)); Assert.False(Directory.Exists(m.GitDir));
            Assert.Equal("retire me/Music-2026", fw.Calls[0]);
        }

        [Fact]
        public void RetiredNames()
        {
            Assert.Equal("me/RETIRE--MOSS", LabRemove.Retired("me/MOSS"));
            Assert.Equal("me/RETIRE--MOSS", LabRemove.Retired("me/RETIRE--MOSS"));
        }

        // ------------------------------------------------------------------ layout and guardrails

        [Theory]
        [InlineData("Hardware/MOSS-HW", "Hardware/MOSS-HW")]
        [InlineData("Music\\2026\\Song A", "Music/2026/Song A")]
        [InlineData("MOSS", "MOSS")]
        [InlineData("Music/../x", null)]
        [InlineData("a/b/c/d/e/f/g", null)]
        [InlineData("C:/x", null)]
        public void LabPaths(string v, string want) => Assert.Equal(want, LabTypes.LabPath(v));

        [Fact]
        public void Guardrails()
        {
            Assert.Equal(0, LabTypes.RepoLevel(49)); Assert.Equal(1, LabTypes.RepoLevel(50)); Assert.Equal(2, LabTypes.RepoLevel(100));
            Assert.Equal(0, LabTypes.SizeLevel(100L << 20)); Assert.Equal(1, LabTypes.SizeLevel(800L << 20)); Assert.Equal(2, LabTypes.SizeLevel(1L << 30));
            Assert.Equal("Hardware/MOSS", LabTypes.LabPathFor("hardware", "MOSS"));
            Assert.Equal("Music-2026", LabTypes.GroupRepoName("music", "year", "2026"));
            Assert.Equal("Music-Album-Ambient", LabTypes.GroupRepoName("music", "album", "Ambient"));
            Assert.Equal("Music-Misc", LabTypes.GroupRepoName("music", "misc", "whatever"));
            Assert.Equal("Media/Music/Years/2026", LabTypes.GroupPath("music", "year", "2026"));
            Assert.Equal("Media/Music/Albums/Ambient", LabTypes.GroupPath("music", "album", "Ambient"));
            Assert.Equal("Media/Music/Misc", LabTypes.GroupPath("music", "misc", "x"));
            Assert.Null(LabTypes.GroupNameProblem("year", "2027a")); Assert.NotNull(LabTypes.GroupNameProblem("year", "27"));
            Assert.Contains("misc", LabTypes.KindsOf("music")); Assert.Contains("year", LabTypes.KindsOf("music"));
            Assert.Equal(new[] { "misc" }, LabTypes.KindsOf("software"));
            Assert.NotNull(LabTypes.NameProblem("_LabTest"));
        }
    }
}
