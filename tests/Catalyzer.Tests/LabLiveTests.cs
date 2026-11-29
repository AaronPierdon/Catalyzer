using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Catalyzer.Lab;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>
    /// On Aaron's PC only, against the real thing, throwaway names only:
    /// - LAB_ONEDRIVE_TEST = a folder inside OneDrive (e.g. "[+] Me/The New Lab/_LabTest"): a group repo whose work tree is
    ///   really in OneDrive, with a local bare repo for GitHub.
    /// - LAB_GITHUB_TEST=1: creates a private repo "LabTest-&lt;time&gt;" on the signed-in account, retires it
    ///   (RETIRE--, archived), then tries to delete it (fine either way: git's sign-in usually can't delete).
    /// </summary>
    public class LabLiveTests
    {
        [Fact]
        public async Task LabLive_GroupWorkTreeInOneDrive()
        {
            var rel = Environment.GetEnvironmentVariable("LAB_ONEDRIVE_TEST");
            if (string.IsNullOrWhiteSpace(rel)) return;
            var root = OneDrive.LocalRoot("personal");
            Assert.NotNull(root);
            var runLab = Path.Combine(OneDrive.ToLocal(root, rel), "run-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(runLab);
            var tmp = Path.Combine(Path.GetTempPath(), "lablive-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(Path.Combine(tmp, "repos"));
            var m = await GroupRepo.Create(new GroupRepo.Spec { Type = "music", Group = "2026", Kind = "year", SourceRoot = Path.Combine(tmp, "repos"), Lab = new LabRoot { LocalOverride = runLab }, TestRemote = Path.Combine(tmp, "Music-2026.git") }, null);
            Assert.True(m.Ok, m.Error);
            Assert.False(m.GitDir.StartsWith(root, StringComparison.OrdinalIgnoreCase));          // git's own files never in OneDrive
            Assert.True(m.WorkTree.StartsWith(root, StringComparison.OrdinalIgnoreCase));
            var g = new GroupRepo(m.WorkTree);
            var (ok, _, dir, _) = await g.AddMember("Song [+] One", "a live test", new string[0]);
            Assert.True(ok);
            File.WriteAllText(Path.Combine(dir, "Song [+] One.bwproject"), "bitwig " + DateTime.Now);
            Directory.CreateDirectory(Path.Combine(dir, "recordings"));
            File.WriteAllText(Path.Combine(dir, "recordings", "take1.wav"), new string('x', 200_000));
            var r = await g.Sync(null, 2000);
            Assert.True(r.Ok && r.Committed && r.Pushed, r.Say);
            var files = GroupTests.Git(m.WorkTree, "ls-files");
            Assert.Contains("Song [+] One/Song [+] One.bwproject", files);
            Assert.DoesNotContain("take1.wav", files);
            Assert.True((File.GetAttributes(g.PointerPath) & FileAttributes.Hidden) != 0);
            // again, as after Bitwig closes: a changed project file, nothing else
            File.WriteAllText(Path.Combine(dir, "Song [+] One.bwproject"), "bitwig v2");
            var r2 = await g.Sync(null, 2000);
            Assert.True(r2.Committed && r2.Pushed, r2.Say);
        }

        [Fact]
        public async Task LabLive_RetireAThrowawayRepoOnGitHub()
        {
            if (Environment.GetEnvironmentVariable("LAB_GITHUB_TEST") != "1") return;
            var name = "LabTest-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            Assert.False(await GitHub.Has(name));
            var repo = await GitHub.Create(name, "The Lab's own test (safe to delete)", true);
            Assert.True(await GitHub.Has(name));
            var now = await GitHub.Retire(repo.FullName);
            Assert.EndsWith("/RETIRE--" + name, now);
            Assert.True(await GitHub.Has("RETIRE--" + name));
            Assert.Equal(now, await GitHub.Retire(now));                                        // again: no double prefix
            var list = await GitHub.Repos();
            Assert.Contains(list, x => x.FullName == now);
            try { await GitHub.Delete(now); Assert.False(await GitHub.Has("RETIRE--" + name)); }
            catch (Exception ex) { Assert.Contains("DELETE PERMISSION", ex.Message); }          // the expected answer with git's sign-in
        }
    }
}
