using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Catalyzer.Lab;
using Xunit;
using GitRepo = Catalyzer.Repo;

namespace Catalyzer.Tests
{
    /// <summary>
    /// The one sync (Aaron, 2026-12-05): local only = commit; GitHub only = pull + push; in The Lab = OneDrive is the
    /// truth, GitHub mirrors and anything that lands there first is folded in. "PC" and "Laptop" are two clones, the
    /// vault folder stands in for OneDrive, a bare repo for GitHub, and "Phone" for anything writing to GitHub directly.
    /// </summary>
    [Collection("LabSettings")]
    public class SyncTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "sync-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        public SyncTests() { Directory.CreateDirectory(_tmp); }
        public void Dispose() { try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { } }

        private static string Git(string dir, string args) => TestGit.Run(dir, args);
        private string Bundle => Path.Combine(_tmp, "OneDrive", "Lab", "Synth", "_Catalyzer", "Synth.bundle");
        private string Hub => Path.Combine(_tmp, "github", "Synth.git");

        private string NewRepo(string pc)
        {
            var d = Path.Combine(_tmp, pc, "Synth");
            Directory.CreateDirectory(d);
            Git(Path.GetDirectoryName(d), "init -q -b main \"" + d + "\"");
            Git(d, "config user.email t@example.com"); Git(d, "config user.name T");
            Write(d, "code.cs", "a\nb\nc\n"); Commit(d, "first");
            return d;
        }
        private static void Write(string d, string file, string text) { var p = Path.Combine(d, file); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text); }
        private static void Commit(string d, string what) { Git(d, "add -A"); Git(d, "commit -q -m \"" + what + "\""); }
        private static string Head(string d) => Git(d, "rev-parse HEAD");
        private string BundleHeads(string anyRepo) => Git(anyRepo, "bundle list-heads \"" + Bundle + "\"");

        private string WithGitHub(string d)
        {
            Directory.CreateDirectory(Hub); Git(Hub, "init -q --bare -b main");
            Git(d, "remote add origin \"" + Hub + "\""); Git(d, "push -q -u origin main");
            return d;
        }
        private async Task<string> Clone(string pc, bool fromVault)
        {
            var d = Path.Combine(_tmp, pc, "Synth");
            if (fromVault) Assert.True((await Vault.Get(Bundle, d)).ok);
            else { Directory.CreateDirectory(Path.GetDirectoryName(d)); Git(Path.GetDirectoryName(d), "clone -q \"" + Hub + "\" Synth"); }
            Git(d, "config user.email t@example.com"); Git(d, "config user.name T");
            return d;
        }

        [Fact]
        public async Task LocalOnlyJustCommits()
        {
            var pc = NewRepo("PC");
            var (ok, say) = await new GitRepo(pc).Sync();
            Assert.True(ok, say);
            Assert.Contains("LOCAL ONLY", say);
        }

        [Fact]
        public async Task GitHubOnlyPullsAndPushes()
        {
            var pc = WithGitHub(NewRepo("PC"));
            var lap = await Clone("Laptop", fromVault: false);
            Write(lap, "lap.txt", "x"); Commit(lap, "laptop");
            var (ok, say) = await new GitRepo(lap).Sync();
            Assert.True(ok, say);
            Assert.Equal(Head(lap), Git(Hub, "rev-parse main"));
            (ok, say) = await new GitRepo(pc).Sync();
            Assert.True(ok, say);
            Assert.Equal(Head(lap), Head(pc));
        }

        [Fact]
        public async Task TwoPcsThatBothMovedAreMergedThroughOneDrive()
        {
            var pc = NewRepo("PC");
            Assert.True((await Vault.AttachBundle(pc, Bundle)).ok);
            var lap = await Clone("Laptop", fromVault: true);
            Write(lap, "lap.txt", "laptop"); Commit(lap, "laptop work");
            Assert.True((await new GitRepo(lap).Sync()).ok);
            Write(pc, "pc.txt", "pc"); Commit(pc, "pc work");                  // the PC never pulled: both moved
            var s = new GitRepo(pc).Read(fetch: true);
            Assert.Equal(GitRepo.Kind.Diverged, s.Kind); Assert.True(s.CanPull);
            var (ok, say) = await new GitRepo(pc).Sync();
            Assert.True(ok, say);
            Assert.Contains("MERGED", say);
            Assert.True(File.Exists(Path.Combine(pc, "lap.txt")) && File.Exists(Path.Combine(pc, "pc.txt")));
            Assert.Contains(Head(pc), BundleHeads(pc));                           // OneDrive has the merge
            Assert.True((await new GitRepo(lap).Sync()).ok);
            Assert.Equal(Head(pc), Head(lap));                                    // and the laptop gets it
        }

        [Fact]
        public async Task TheSameLinesChangedStopsWithNothingTouched()
        {
            var pc = NewRepo("PC");
            Assert.True((await Vault.AttachBundle(pc, Bundle)).ok);
            var lap = await Clone("Laptop", fromVault: true);
            Write(lap, "code.cs", "a\nLAPTOP\nc\n"); Commit(lap, "laptop edit");
            Assert.True((await new GitRepo(lap).Sync()).ok);
            var saved = Head(lap);
            Write(pc, "code.cs", "a\nPC\nc\n"); Commit(pc, "pc edit");
            var mine = Head(pc);
            var (ok, say) = await new GitRepo(pc).Sync();
            Assert.False(ok);
            Assert.Contains("SAME LINES", say);
            Assert.Equal(mine, Head(pc));                                         // nothing half-merged
            Assert.Equal("", Git(pc, "status --porcelain"));
            Assert.Equal("a\nPC\nc\n", File.ReadAllText(Path.Combine(pc, "code.cs")).Replace("\r\n", "\n"));
            Assert.Contains(saved, BundleHeads(pc));                              // the laptop's work is still OneDrive's
        }

        [Fact]
        public async Task GitHubExtrasAreFoldedIntoOneDrive()
        {
            var pc = WithGitHub(NewRepo("PC"));
            Assert.True((await Vault.AdoptBundle(pc, Bundle)).ok);
            // the phone (or a chat in the cloud) adds a note straight to GitHub
            var phone = await Clone("Phone", fromVault: false);
            Write(phone, "docs/NOTES.md", "# Notes\n- from the phone\n"); Commit(phone, "Notes: +1 (phone)");
            Git(phone, "push -q origin main");
            var s = new GitRepo(pc).Read(fetch: true);
            Assert.True(s.OnVault);
            Assert.Equal(1, s.MirrorBehind);
            Assert.NotEqual(GitRepo.Kind.InStep, s.Kind);                         // no more "in step" while GitHub has more
            var (ok, say) = await new GitRepo(pc).Sync();
            Assert.True(ok, say);
            Assert.Contains("FROM GITHUB", say);
            Assert.True(File.Exists(Path.Combine(pc, "docs", "NOTES.md")));
            Assert.Contains(Head(pc), BundleHeads(pc));                           // now OneDrive has it too
            Assert.Equal(GitRepo.Kind.InStep, new GitRepo(pc).Read(fetch: true).Kind);
        }

        [Fact]
        public async Task OneDriveStaysTheTruthWhenTheBranchTracksGitHub()
        {
            // a script (Nexus's Update Nexus.cmd) resets the branch to track GitHub: OneDrive is still the other side
            var pc = WithGitHub(NewRepo("PC"));
            Assert.True((await Vault.AdoptBundle(pc, Bundle)).ok);
            Git(pc, "branch -q --set-upstream-to origin/main main");
            Write(pc, "more.txt", "m"); Commit(pc, "more");
            var s = new GitRepo(pc).Read(fetch: true);
            Assert.True(s.OnVault);
            Assert.Equal(1, s.Ahead);
            var (ok, say) = await new GitRepo(pc).Sync();
            Assert.True(ok, say);
            Assert.Contains(Head(pc), BundleHeads(pc));
            Assert.Equal(Head(pc), Git(Hub, "rev-parse main"));
        }

        [Fact]
        public async Task NotesSyncOnALabRepoReachesOneDriveAndGitHubAndBringsInThePhone()
        {
            var pc = WithGitHub(NewRepo("PC"));
            Write(pc, "docs/NOTES.md", "# Notes\n"); Commit(pc, "notes file"); Git(pc, "push -q origin main");
            Assert.True((await Vault.AdoptBundle(pc, Bundle)).ok);
            var phone = await Clone("Phone", fromVault: false);
            Write(phone, "docs/NOTES.md", "# Notes\n- from the phone\n"); Commit(phone, "Notes: phone"); Git(phone, "push -q origin main");

            var n = new Notes(pc);
            var st = n.Status(fetch: true);
            Assert.Equal(Notes.SyncKind.Incoming, st.Kind);                       // GitHub's note is seen on a Lab repo
            Assert.NotNull(await n.PullIfSafe());
            Assert.Contains("from the phone", File.ReadAllText(n.Path));

            File.AppendAllText(n.Path, "- from the PC\n");
            Assert.Equal(Notes.SyncKind.Unsynced, n.Status(fetch: false).Kind);
            var (ok, say) = await n.Sync("+1", auto: false);
            Assert.True(ok, say);
            Assert.Contains(Head(pc), BundleHeads(pc));                           // OneDrive
            Assert.Equal(Head(pc), Git(Hub, "rev-parse main"));                   // and GitHub
            Assert.Equal(Notes.SyncKind.Synced, n.Status(fetch: true).Kind);
        }

        [Fact]
        public async Task ARepoFollowsItsRenamedLabFolder()
        {
            // what happened to MAWP: added to The Lab, then Aaron marked the folders ([+] Me -> ▤ Me, Projects -> ▤ Projects)
            var lab = Path.Combine(_tmp, "OneDrive", "Me", "The Lab");
            Directory.CreateDirectory(lab); LabV2.Ensure(lab);
            var pc = NewRepo("PC");
            Assert.True((await LabV2.AddRepo(pc, lab)).Ok);
            var old = Git(pc, "remote get-url vault");
            Directory.Move(Path.Combine(lab, "Projects"), Path.Combine(lab, "▤ Projects"));
            Assert.False(File.Exists(old));
            var it = LabV2.Scan(lab).Single();
            Assert.True(File.Exists(it.Bundle));
            Assert.True(await Vault.Follow(pc, it.Bundle));
            Assert.Equal(it.Bundle, Git(pc, "remote get-url vault"));
            Assert.False(await Vault.Follow(pc, it.Bundle));                       // nothing to do the second time
            Write(pc, "after.txt", "a"); Commit(pc, "after the move");
            var (ok, say) = await new GitRepo(pc).Sync();
            Assert.True(ok, say);
            Assert.Contains(Head(pc), Git(pc, "bundle list-heads \"" + it.Bundle + "\""));
        }

        [Fact]
        public async Task ALaptopsOldCloneJoinsTheLabAndCatchesUp()
        {
            // REACTOR put the repo in The Lab and kept working; the laptop still has an old clone from GitHub
            var lab = Path.Combine(_tmp, "OneDrive", "Me", "The Lab");
            Directory.CreateDirectory(lab); LabV2.Ensure(lab);
            var pc = WithGitHub(NewRepo("PC"));
            var lap = await Clone("Laptop", fromVault: false);                    // the old clone
            Assert.True((await LabV2.AddRepo(pc, lab)).Ok);
            Write(pc, "newer.txt", "n"); Commit(pc, "newer on the PC");
            Assert.True((await new GitRepo(pc).Sync()).ok);                        // OneDrive (and GitHub) have it
            var reactor = Head(pc);

            // on the laptop: Add to The Lab finds the project by its repo name and connects the old clone
            var r = await LabV2.AddRepo(lap, lab);
            Assert.True(r.Ok, r.Say);
            Assert.Contains("CONNECTED", r.Say);
            Assert.Contains(reactor, Git(lap, "bundle list-heads \"" + r.Item.Bundle + "\""));   // OneDrive untouched
            var (ok, say) = await new GitRepo(lap).Sync();
            Assert.True(ok, say);
            Assert.Equal(reactor, Head(lap));                                       // caught up from OneDrive

            // then the laptop works: OneDrive first, and the PC gets it
            Write(lap, "lap.txt", "l"); Commit(lap, "laptop work");
            Assert.True((await new GitRepo(lap).Sync()).ok);
            Assert.True((await new GitRepo(pc).Sync()).ok);
            Assert.Equal(Head(lap), Head(pc));
            Assert.Equal(Head(pc), Git(Hub, "rev-parse main"));                    // and REACTOR mirrored it to GitHub
        }

        [Fact]
        public async Task ANewLabBranchIsSavedToOneDrive()
        {
            var pc = NewRepo("PC");
            Assert.True((await Vault.AttachBundle(pc, Bundle)).ok);
            Git(pc, "switch -q -c feature"); Write(pc, "f.txt", "f"); Commit(pc, "feature");
            var (ok, say) = await new GitRepo(pc).Sync();
            Assert.True(ok, say);
            Assert.Contains("refs/heads/feature", BundleHeads(pc));
        }
    }
}
