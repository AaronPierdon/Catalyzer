using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Catalyzer.Lab;
using Xunit;
using GitRepo = Catalyzer.Repo;

namespace Catalyzer.Tests
{
    /// <summary>OneDrive is the source of truth (Aaron, 2026-11-30): the vault's bundle is the git remote two PCs share.
    /// "PC" and "Laptop" are two clones; the vault folder stands in for the OneDrive Lab.</summary>
    [Collection("LabSettings")]
    public class VaultSyncTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "labsync-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private string Vlt => Path.Combine(_tmp, "OneDrive", "Lab", "_Vault");
        public VaultSyncTests() { Directory.CreateDirectory(_tmp); }
        public void Dispose() { try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { } }

        private static string Git(string dir, string args) => GroupTests.Git(dir, args);

        private string NewRepo(string pc, string name)
        {
            var d = Path.Combine(_tmp, pc, name);
            Directory.CreateDirectory(d);
            Git(Path.GetDirectoryName(d), "init -q -b main \"" + d + "\"");
            Commit(d, "first");
            return d;
        }

        private static void Commit(string d, string what)
        {
            File.AppendAllText(Path.Combine(d, "code.cs"), "// " + what + "\n");
            Git(d, "add -A"); Git(d, "commit -q -m \"" + what + "\"");
        }

        private string Bundle(string name) => Vault.BundleOf(Vlt, name);

        [Fact]
        public async Task ARepoWithoutGitHubTracksItsBundle()
        {
            var pc = NewRepo("PC", "Synth");
            var (ok, say) = await Vault.Attach(pc, "Synth", Vlt);
            Assert.True(ok, say);
            Assert.True(File.Exists(Bundle("Synth")));                                   // the first bundle was written
            Assert.Equal("vault/main", Git(pc, "rev-parse --abbrev-ref main@{u}"));
            var s = new GitRepo(pc).Read(fetch: true);
            Assert.True(s.OnVault);
            Assert.Equal(GitRepo.Kind.InStep, s.Kind);
            Assert.Contains("ONEDRIVE", s.Why);
            Assert.DoesNotContain("GITHUB", s.Why);
            Assert.Equal("repo", File.ReadAllText(Path.Combine(Vlt, "Synth", ".kind")).Trim());
        }

        [Fact]
        public async Task TwoPcsShareWorkThroughOneDriveAlone()
        {
            var pc = NewRepo("PC", "Synth");
            Assert.True((await Vault.Attach(pc, "Synth", Vlt)).ok);

            // the laptop gets it from OneDrive
            var lap = Path.Combine(_tmp, "Laptop", "Synth");
            var (gok, gsay) = await Vault.Get(Bundle("Synth"), lap);
            Assert.True(gok, gsay);
            Assert.Equal("vault", Git(lap, "remote"));
            Assert.Equal("vault/main", Git(lap, "rev-parse --abbrev-ref main@{u}"));
            Assert.Equal(Git(pc, "rev-parse HEAD"), Git(lap, "rev-parse HEAD"));
            Assert.Single(Vault.List(Vlt));

            // laptop: commit, PUSH writes the bundle
            Commit(lap, "on the laptop");
            var ls = new GitRepo(lap).Read(fetch: false);
            Assert.Equal(GitRepo.Kind.Push, ls.Kind); Assert.Equal(1, ls.Ahead); Assert.True(ls.CanPush);
            var (pok, psay) = await new GitRepo(lap).Push();
            Assert.True(pok, psay);
            Assert.Contains("ONEDRIVE", psay);
            Assert.Equal(GitRepo.Kind.InStep, new GitRepo(lap).Read(fetch: false).Kind);

            // PC: checking OneDrive shows it, PULL brings it in
            var ps = new GitRepo(pc).Read(fetch: true);
            Assert.Equal(GitRepo.Kind.Pull, ps.Kind); Assert.Equal(1, ps.Behind); Assert.True(ps.CanPull);
            Assert.Equal("on the laptop", ps.Incoming.Single().Subject);
            var (lok, lsay) = await new GitRepo(pc).Pull();
            Assert.True(lok, lsay);
            Assert.Equal(Git(lap, "rev-parse HEAD"), Git(pc, "rev-parse HEAD"));
        }

        [Fact]
        public async Task AStalePcNeverOverwritesTheOtherPcsWork()
        {
            var pc = NewRepo("PC", "Synth");
            Assert.True((await Vault.Attach(pc, "Synth", Vlt)).ok);
            var lap = Path.Combine(_tmp, "Laptop", "Synth");
            Assert.True((await Vault.Get(Bundle("Synth"), lap)).ok);
            Commit(lap, "laptop work");
            Assert.True((await new GitRepo(lap).Push()).ok);
            var saved = Git(lap, "rev-parse HEAD");

            // the PC commits without pulling: both the timer backup and PUSH must refuse
            Commit(pc, "pc work");
            var b = await Vault.Backup(pc, "Synth", Vlt);
            Assert.False(b.Ok); Assert.True(b.Behind); Assert.Contains("PULL FIRST", b.Say);
            var s = new GitRepo(pc).Read(fetch: true);
            Assert.Equal(GitRepo.Kind.Diverged, s.Kind);
            Assert.Contains("PCS MOVED", s.Why);
            Assert.False(s.CanPush);
            Assert.False((await new GitRepo(pc).Push()).ok);
            Assert.Contains(saved, Git(lap, "bundle list-heads \"" + Bundle("Synth") + "\""));   // the laptop's work is still the bundle
        }

        [Fact]
        public async Task VersionsGoIntoTheBundle()
        {
            var pc = NewRepo("PC", "Synth");
            Assert.True((await Vault.Attach(pc, "Synth", Vlt)).ok);
            var (ok, say) = await new GitRepo(pc).MakeTag("v1.0.0", "Synth v1.0.0");
            Assert.True(ok, say);
            Assert.Contains("IN ONEDRIVE", say);
            Assert.Contains("refs/tags/v1.0.0", Git(pc, "bundle list-heads \"" + Bundle("Synth") + "\""));
            Assert.False((await new GitRepo(pc).MakeTag("v1.0.0", null)).ok);           // never moves a version
            Assert.False((await new GitRepo(pc).MakeTag("bad name", null)).ok);
            Commit(pc, "after");
            var s = new GitRepo(pc).Read(fetch: false);
            Assert.Equal("v1.0.0", s.Tags.Single().Name);
            Assert.Equal(1, s.SinceTag);
        }

        [Fact]
        public async Task OneDriveFirstKeepsGitHubAsTheShareCopy()
        {
            var gh = Path.Combine(_tmp, "github", "Synth.git");
            Directory.CreateDirectory(gh);
            Git(gh, "init -q --bare -b main");
            var pc = NewRepo("PC", "Synth");
            Git(pc, "remote add origin \"" + gh + "\""); Git(pc, "push -q -u origin main");
            Assert.Equal("origin/main", Git(pc, "rev-parse --abbrev-ref main@{u}"));

            // attaching alone never takes a GitHub repo over
            Assert.True((await Vault.Attach(pc, "Synth", Vlt)).ok);
            Assert.Equal("origin/main", Git(pc, "rev-parse --abbrev-ref main@{u}"));

            var (aok, asay) = await Vault.Adopt(pc, "Synth", Vlt);
            Assert.True(aok, asay);
            Assert.Equal("vault/main", Git(pc, "rev-parse --abbrev-ref main@{u}"));
            Commit(pc, "both");
            var s = new GitRepo(pc).Read(fetch: false);
            Assert.True(s.OnVault); Assert.Contains("origin", s.Others);
            var (pok, psay) = await new GitRepo(pc).Push();
            Assert.True(pok, psay);
            Assert.Contains("GITHUB TOO", psay);
            Assert.Equal(Git(pc, "rev-parse HEAD"), Git(gh, "rev-parse main"));
            Assert.Contains(Git(pc, "rev-parse HEAD"), Git(pc, "bundle list-heads \"" + Bundle("Synth") + "\""));
        }

        [Fact]
        public void CategoryFoldersSitStraightUnderTheLab()
        {
            foreach (var t in LabTypes.All)
            {
                var h = LabTypes.Home(t.Id);
                Assert.DoesNotContain("Development", h);
                Assert.True(h.Split('/').Length <= 2, h);
            }
            Assert.Equal("Software", LabTypes.Home("software"));
            Assert.Equal("Video", LabTypes.Home("video"));
            Assert.Equal("Photography", LabTypes.Home("photography"));
        }
    }
}
