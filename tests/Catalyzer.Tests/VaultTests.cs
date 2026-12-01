using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Catalyzer.Lab;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>The bundle itself: one file per project holding its whole history, refreshed only when it changes.</summary>
    [Collection("LabSettings")]
    public class VaultTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "labvault-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private string Vlt => Path.Combine(_tmp, "OneDrive", "Lab", "_Vault");
        public VaultTests() { Directory.CreateDirectory(_tmp); }
        public void Dispose() { try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { } }

        private static string Git(string dir, string args) => TestGit.Run(dir, args);

        private string Repo(string name, int commits = 2)
        {
            var d = Path.Combine(_tmp, "repos", name);
            Directory.CreateDirectory(Path.Combine(d, "docs"));
            Git(Path.GetDirectoryName(d), "init -q -b main \"" + d + "\"");
            File.WriteAllText(Path.Combine(d, "README.md"), "# " + name);
            File.WriteAllText(Path.Combine(d, "docs", "ROADMAP.md"), "# Roadmap");
            File.WriteAllText(Path.Combine(d, "secret.bin"), "not a doc");
            for (int i = 0; i < commits; i++) { File.WriteAllText(Path.Combine(d, "code.cs"), "// v" + i); Git(d, "add -A"); Git(d, "commit -q -m c" + i); }
            return d;
        }

        [Fact]
        public async Task BackupWritesOneBundleAndRestoresEveryCommit()
        {
            var d = Repo("Catalyzer", 3);
            Git(d, "branch side"); Git(d, "tag v1");
            var r = await Vault.BackupTo(d, Path.Combine(Vlt, "Catalyzer"), "Catalyzer");
            Assert.True(r.Ok, r.Say); Assert.True(r.Written);
            var b = Path.Combine(Vlt, "Catalyzer", "Catalyzer.bundle");
            Assert.True(File.Exists(b));
            Assert.Single(Directory.GetFiles(Path.Combine(Vlt, "Catalyzer", "monthly"), "*.bundle"));
            Assert.Equal("# Roadmap", File.ReadAllText(Path.Combine(Vlt, "Catalyzer", "docs", "docs", "ROADMAP.md")));
            Assert.False(File.Exists(Path.Combine(Vlt, "Catalyzer", "docs", "secret.bin")));          // docs only
            Assert.Contains("git clone", File.ReadAllText(Path.Combine(Vlt, "Catalyzer", "vault.txt")));

            var back = Path.Combine(_tmp, "restored", "Catalyzer");
            var (ok, say) = await Vault.Restore(b, back);
            Assert.True(ok, say);
            Assert.Equal(Git(d, "rev-parse HEAD"), Git(back, "rev-parse HEAD"));
            Assert.Equal("3", Git(back, "rev-list --count HEAD"));
            Assert.Contains("side", Git(back, "branch -a")); Assert.Equal("v1", Git(back, "tag"));
            Assert.False((await Vault.Restore(b, back)).ok);                                             // never into a full folder
        }

        [Fact]
        public async Task UnchangedIsSkippedAndAChangeIsWritten()
        {
            var d = Repo("MAWP");
            Assert.True((await Vault.BackupTo(d, Path.Combine(Vlt, "MAWP"), "MAWP")).Written);
            var b = Path.Combine(Vlt, "MAWP", "MAWP.bundle");
            var t1 = File.GetLastWriteTimeUtc(b);
            var again = await Vault.BackupTo(d, Path.Combine(Vlt, "MAWP"), "MAWP");
            Assert.True(again.Ok && again.Skipped && !again.Written);
            Assert.Equal(t1, File.GetLastWriteTimeUtc(b));
            File.WriteAllText(Path.Combine(d, "docs", "ROADMAP.md"), "# Roadmap v2");
            Git(d, "commit -qam more");
            var third = await Vault.BackupTo(d, Path.Combine(Vlt, "MAWP"), "MAWP");
            Assert.True(third.Written, third.Say);
            Assert.Equal("# Roadmap v2", File.ReadAllText(Path.Combine(Vlt, "MAWP", "docs", "docs", "ROADMAP.md")));
            var back = Path.Combine(_tmp, "r2");
            Assert.True((await Vault.Restore(b, back)).ok);
            Assert.Equal(Git(d, "rev-parse HEAD"), Git(back, "rev-parse HEAD"));
        }

        [Fact]
        public async Task OldMonthsAreTrimmedAndEdgeCasesSaySo()
        {
            var d = Repo("Nexus");
            var monthly = Path.Combine(Vlt, "Nexus", "monthly"); Directory.CreateDirectory(monthly);
            for (int m = 1; m <= 14; m++) File.WriteAllText(Path.Combine(monthly, "Nexus-2025-" + m.ToString("00") + ".bundle"), "old");
            var was = Vault.KeepMonthly; Vault.KeepMonthly = 12;
            try { Assert.True((await Vault.BackupTo(d, Path.Combine(Vlt, "Nexus"), "Nexus")).Ok); }
            finally { Vault.KeepMonthly = was; }
            var left = Directory.GetFiles(monthly).Select(Path.GetFileName).OrderBy(x => x).ToList();
            Assert.Equal(12, left.Count);
            Assert.Contains("Nexus-" + DateTime.Now.ToString("yyyy-MM") + ".bundle", left);           // this month is kept

            var notRepo = Path.Combine(_tmp, "plain"); Directory.CreateDirectory(notRepo);
            Assert.False((await Vault.BackupTo(notRepo, Path.Combine(Vlt, "plain"), "plain")).Ok);
            var empty = Path.Combine(_tmp, "repos", "Empty"); Git(_tmp, "init -q \"" + empty + "\"");
            var e = await Vault.BackupTo(empty, Path.Combine(Vlt, "Empty"), "Empty");
            Assert.True(e.Ok && e.Skipped);
            Assert.Equal("a-b", Vault.SafeName("a:b"));

            var bad = Path.Combine(_tmp, "bad.bundle"); File.WriteAllText(bad, "not a bundle");
            var (ok, say) = await Vault.Restore(bad, Path.Combine(_tmp, "r3"));
            Assert.False(ok); Assert.Contains("DAMAGED", say);
            Assert.False(Directory.Exists(Path.Combine(_tmp, "r3", ".git")));
        }

        [Fact]
        public void TheGitHubSettingRoundTrips()
        {
            var b = LabSettings.FromJson(JsonNode.Parse(new LabSettings { SoftwareOnGitHub = true }.ToJson().ToJsonString()));
            Assert.True(b.SoftwareOnGitHub);
            var d = new LabSettings();
            Assert.False(d.GitHubDefault("software"));   // OneDrive is the truth, GitHub only for publishing
            Assert.True(b.GitHubDefault("software")); Assert.False(b.GitHubDefault("music"));
            var old = LabSettings.FromJson(JsonNode.Parse("{\"types\":{\"music\":{\"storage\":\"group\"}},\"vaultOn\":true,\"softwareOnGitHub\":false}"));   // 1.x keys are ignored
            Assert.False(old.SoftwareOnGitHub);
        }
    }
}
