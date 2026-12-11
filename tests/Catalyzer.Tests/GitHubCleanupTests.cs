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
