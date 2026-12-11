using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Catalyzer.Lab;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>2.17: a repo is only deleted from GitHub when the Lab's backup holds every branch and tag GitHub has
    /// (a local bare repo stands in for GitHub), and the GitHub settings survive a save.</summary>
    public class GitHubCleanupTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "ghclean-" + Guid.NewGuid().ToString("N").Substring(0, 8));

        public void Dispose()
        {
            try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { }
        }

        [Fact]
        public async Task OnlyAFullBackupPasses()
        {
            var work = Path.Combine(_tmp, "work"); Directory.CreateDirectory(work);
            var gh = Path.Combine(_tmp, "github.git"); Directory.CreateDirectory(gh);
            TestGit.Run(gh, "init -q --bare -b main");
            TestGit.Run(work, "init -q -b main");
            File.WriteAllText(Path.Combine(work, "a.txt"), "1");
            TestGit.Run(work, "add -A"); TestGit.Run(work, "commit -q -m one");
            TestGit.Run(work, "tag v1");
            TestGit.Run(work, "push -q \"" + gh + "\" main --tags");
            var bundle = Path.Combine(_tmp, "p.bundle");
            TestGit.Run(work, "bundle create -q \"" + bundle + "\" --all");

            var (ok, say) = await GitHubCleanup.BackupHasEverything(bundle, gh);
            Assert.True(ok, say);

            // GitHub gets a commit the backup doesn't have: no delete
            File.WriteAllText(Path.Combine(work, "a.txt"), "2");
            TestGit.Run(work, "commit -q -am two");
            TestGit.Run(work, "push -q \"" + gh + "\" main");
            (ok, say) = await GitHubCleanup.BackupHasEverything(bundle, gh);
            Assert.False(ok);
            Assert.Contains("MAIN", say);

            // no backup at all: no delete
            (ok, _) = await GitHubCleanup.BackupHasEverything(Path.Combine(_tmp, "missing.bundle"), gh);
            Assert.False(ok);
        }

        [Fact]
        public async Task BringInTellsSameFromDifferentProjects()
        {
            var mine = Path.Combine(_tmp, "mine"); Directory.CreateDirectory(mine);
            TestGit.Run(mine, "init -q -b main"); File.WriteAllText(Path.Combine(mine, "a.txt"), "1");
            TestGit.Run(mine, "add -A"); TestGit.Run(mine, "commit -q -m one");
            var same = Path.Combine(_tmp, "same.git"); Directory.CreateDirectory(same); TestGit.Run(same, "init -q --bare -b main");
            TestGit.Run(mine, "push -q \"" + same + "\" main");
            File.WriteAllText(Path.Combine(mine, "a.txt"), "2"); TestGit.Run(mine, "commit -q -am two");   // ahead of GitHub: still the same project
            var other = Path.Combine(_tmp, "other"); Directory.CreateDirectory(other);
            TestGit.Run(other, "init -q -b main"); File.WriteAllText(Path.Combine(other, "b.txt"), "x");
            TestGit.Run(other, "add -A"); TestGit.Run(other, "commit -q -m elsewhere");
            var diff = Path.Combine(_tmp, "diff.git"); Directory.CreateDirectory(diff); TestGit.Run(diff, "init -q --bare -b main");
            TestGit.Run(other, "push -q \"" + diff + "\" main");
            var empty = Path.Combine(_tmp, "empty.git"); Directory.CreateDirectory(empty); TestGit.Run(empty, "init -q --bare -b main");

            Assert.Equal("same", await HubWindow.Compare(mine, same));
            Assert.Equal("different", await HubWindow.Compare(mine, diff));
            Assert.Equal("empty", await HubWindow.Compare(mine, empty));
            Assert.Equal("", TestGit.Run(mine, "for-each-ref refs/cz-probe").Trim());   // nothing left behind
        }

        [Fact]
        public void GitHubSettingsRoundTrip()
        {
            var s = new LabSettings { SoftwareOnGitHub = true, PhoneOnGitHub = false, PrivateRepos = false, OnDecommission = "delete", GitHubSetupDone = true };
            var back = LabSettings.FromJson(JsonNode.Parse(s.ToJson().ToJsonString()));
            Assert.True(back.SoftwareOnGitHub); Assert.False(back.PhoneOnGitHub); Assert.False(back.PrivateRepos);
            Assert.Equal("delete", back.OnDecommission); Assert.True(back.GitHubSetupDone);
            var fresh = LabSettings.FromJson(JsonNode.Parse("{\"v\":2,\"softwareOnGitHub\":false,\"onDecommission\":\"bogus\"}"));
            Assert.Equal("ask", fresh.OnDecommission); Assert.True(fresh.PhoneOnGitHub); Assert.True(fresh.PrivateRepos); Assert.False(fresh.GitHubSetupDone);
        }
    }
}
