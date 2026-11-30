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
    /// <summary>Folders first: the vault (one bundle per project in OneDrive), type-wide groups, hand-made folders.</summary>
    [Collection("LabSettings")]
    public class VaultTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "labvault-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private string Vlt => Path.Combine(_tmp, "OneDrive", "Lab", "_Vault");
        public VaultTests() { Directory.CreateDirectory(_tmp); }
        public void Dispose() { try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { } }

        private static string Git(string dir, string args) => GroupTests.Git(dir, args);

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
            var r = await Vault.Backup(d, "Catalyzer", Vlt);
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
            Assert.True((await Vault.Backup(d, "MAWP", Vlt)).Written);
            var b = Path.Combine(Vlt, "MAWP", "MAWP.bundle");
            var t1 = File.GetLastWriteTimeUtc(b);
            var again = await Vault.Backup(d, "MAWP", Vlt);
            Assert.True(again.Ok && again.Skipped && !again.Written);
            Assert.Equal(t1, File.GetLastWriteTimeUtc(b));
            File.WriteAllText(Path.Combine(d, "docs", "ROADMAP.md"), "# Roadmap v2");
            Git(d, "commit -qam more");
            var third = await Vault.Backup(d, "MAWP", Vlt);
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
            try { Assert.True((await Vault.Backup(d, "Nexus", Vlt)).Ok); }
            finally { Vault.KeepMonthly = was; }
            var left = Directory.GetFiles(monthly).Select(Path.GetFileName).OrderBy(x => x).ToList();
            Assert.Equal(12, left.Count);
            Assert.Contains("Nexus-" + DateTime.Now.ToString("yyyy-MM") + ".bundle", left);           // this month is kept

            var notRepo = Path.Combine(_tmp, "plain"); Directory.CreateDirectory(notRepo);
            Assert.False((await Vault.Backup(notRepo, "plain", Vlt)).Ok);
            var empty = Path.Combine(_tmp, "repos", "Empty"); Git(_tmp, "init -q \"" + empty + "\"");
            var e = await Vault.Backup(empty, "Empty", Vlt);
            Assert.True(e.Ok && e.Skipped);
            Assert.False((await Vault.Backup(d, "Nexus", null)).Ok);
            Assert.Equal("a-b", Vault.SafeName("a:b"));

            var bad = Path.Combine(_tmp, "bad.bundle"); File.WriteAllText(bad, "not a bundle");
            var (ok, say) = await Vault.Restore(bad, Path.Combine(_tmp, "r3"));
            Assert.False(ok); Assert.Contains("DAMAGED", say);
            Assert.False(Directory.Exists(Path.Combine(_tmp, "r3", ".git")));
        }

        [Fact]
        public async Task AGroupBacksUpThroughItsPointer()
        {
            var src = Path.Combine(_tmp, "repos"); var lab = Path.Combine(_tmp, "OneDrive", "Lab"); Directory.CreateDirectory(src); Directory.CreateDirectory(lab);
            var m = await GroupRepo.Create(new GroupRepo.Spec { Type = "music", Group = "2026", Kind = "year", SourceRoot = src, Lab = new LabRoot { LocalOverride = lab }, GitHub = false }, null);
            Assert.True(m.Ok, m.Error);
            await new GroupRepo(m.WorkTree).AddMember("Song A", "", new string[0]);
            var r = await Vault.Backup(m.WorkTree, m.RepoName, Vlt);
            Assert.True(r.Written, r.Say);
            var back = Path.Combine(_tmp, "rg");
            Assert.True((await Vault.Restore(r.Bundle, back)).ok);
            Assert.Contains("Song A/catalyzer.json", Git(back, "ls-files"));
            Assert.True(File.Exists(Path.Combine(Vlt, "Music-2026", "docs", "README.md")));
        }

        // ------------------------------------------------------------------ type-wide groups (Business, Hardware, Records)

        [Fact]
        public async Task BusinessIsOneHistoryWithAFolderPerIdea()
        {
            var src = Path.Combine(_tmp, "repos"); var lab = Path.Combine(_tmp, "OneDrive", "Lab"); Directory.CreateDirectory(src);
            // the Business folder already holds an own-repo project's Lab folder and a loose file
            var old = Path.Combine(lab, "Business", "OldVenture"); Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old, "README.md"), "its own repo's Lab note");
            File.WriteAllText(Path.Combine(lab, "Business", "loose.txt"), "x");
            var m = await GroupRepo.Create(new GroupRepo.Spec { Type = "business", Group = "ignored", Kind = "all", SourceRoot = src, Lab = new LabRoot { LocalOverride = lab }, GitHub = false }, null);
            Assert.True(m.Ok, m.Error);
            Assert.Equal("Business", m.RepoName); Assert.Equal(Path.Combine(lab, "Business"), m.WorkTree);
            var g = new GroupRepo(m.WorkTree);
            var (ok, id, dir, _) = await g.AddMember("MOSS", "moss propagation: sealed pods, cups as the product", new string[0]);
            Assert.True(ok); Assert.Equal("moss", id);
            File.WriteAllText(Path.Combine(dir, "plan.md"), "# MOSS plan");
            await g.Sync(null, 50);
            var files = Git(m.WorkTree, "ls-files");
            Assert.Contains("MOSS/plan.md", files); Assert.Contains("MOSS/notes.md", files);
            Assert.DoesNotContain("OldVenture", files); Assert.DoesNotContain("loose.txt", files);   // left exactly as it was
            Assert.True(File.Exists(Path.Combine(old, "README.md")));
            Assert.DoesNotContain((await g.NewFiles()), f => f.Path.StartsWith("OldVenture"));        // and never asked about
            // a second "all" group for the same type can't be made
            var again = await GroupRepo.Create(new GroupRepo.Spec { Type = "business", Kind = "all", SourceRoot = src, Lab = new LabRoot { LocalOverride = lab }, GitHub = false }, null);
            Assert.False(again.Ok);
            Assert.Equal(new[] { "all" }, LabTypes.KindsOf("business"));
        }

        [Fact]
        public async Task AFolderMadeByHandIsOfferedAndAdopted()
        {
            var src = Path.Combine(_tmp, "repos"); var lab = Path.Combine(_tmp, "OneDrive", "Lab"); Directory.CreateDirectory(src);
            Directory.CreateDirectory(lab);
            var m = await GroupRepo.Create(new GroupRepo.Spec { Type = "hardware", Kind = "all", SourceRoot = src, Lab = new LabRoot { LocalOverride = lab }, GitHub = false }, null);
            Assert.True(m.Ok, m.Error);
            var g = new GroupRepo(m.WorkTree);
            Directory.CreateDirectory(Path.Combine(m.WorkTree, "Moss Oven v2"));
            File.WriteAllText(Path.Combine(m.WorkTree, "Moss Oven v2", "parts.txt"), "fan, peltier");
            Directory.CreateDirectory(Path.Combine(m.WorkTree, "Junk"));
            var nf = await g.NewFiles();
            Assert.Contains(nf, f => f.Path == "Moss Oven v2/" && f.Advice == GroupRepo.Advice.Include);
            Assert.Contains(nf, f => f.Path == "Junk/");
            var r = await g.Review(new[] { "Moss Oven v2/" }, new[] { "Junk/" }, 50);
            Assert.True(r.Committed, r.Say);
            var mf = JsonNode.Parse(File.ReadAllText(Path.Combine(m.WorkTree, "Moss Oven v2", "catalyzer.json"))).AsObject();
            Assert.Equal("hardware", (string)mf["type"]); Assert.Equal(m.Id, (string)mf["parent"]);
            var files = Git(m.WorkTree, "ls-files");
            Assert.Contains("Moss Oven v2/parts.txt", files); Assert.Contains("Moss Oven v2/notes.md", files);
            Assert.DoesNotContain("Junk", files);
            Assert.Empty((await g.NewFiles()).Where(f => f.Path.EndsWith("/")));                       // both answered: never asked again
            Assert.Null(g.Adopt("Moss Oven v2"));                                                        // already a project
        }

        [Fact]
        public async Task AnOwnRepoProjectsLabFolderStaysOutOfItsTypesHistory()
        {
            var src = Path.Combine(_tmp, "repos"); var lab = Path.Combine(_tmp, "OneDrive", "Lab"); Directory.CreateDirectory(src);
            Directory.CreateDirectory(lab);
            var m = await GroupRepo.Create(new GroupRepo.Spec { Type = "business", Kind = "all", SourceRoot = src, Lab = new LabRoot { LocalOverride = lab }, GitHub = false }, null);
            Assert.True(m.Ok, m.Error);
            var o = await new LabCreate(new LabCreate.Plan
            {
                Name = "BigCo", Type = "business", Code = true, SourceRoot = src, PrinciplesDir = LabCreateTests.Principles(),
                Lab = new LabRoot { LocalOverride = lab }, GitHub = false,
            }, null).Run(null, null, null);
            Assert.True(o.Ok, o.Error);
            Assert.True(Directory.Exists(Path.Combine(lab, "Business", "BigCo", "Branding")));
            var g = new GroupRepo(m.WorkTree);
            await g.Sync(null, 50);
            Assert.DoesNotContain("BigCo", Git(m.WorkTree, "ls-files"));
            Assert.DoesNotContain(await g.NewFiles(), f => f.Path.StartsWith("BigCo"));
            Assert.Contains("/BigCo/", File.ReadAllText(Path.Combine(m.WorkTree, ".gitignore")));
        }

        [Fact]
        public void TheVaultAndGitHubSettingsRoundTrip()
        {
            var s = new LabSettings { VaultOn = false, VaultMonths = 24, SoftwareOnGitHub = false };
            var b = LabSettings.FromJson(JsonNode.Parse(s.ToJson().ToJsonString()));
            Assert.False(b.VaultOn); Assert.Equal(24, b.VaultMonths); Assert.False(b.SoftwareOnGitHub);
            var d = new LabSettings();
            Assert.True(d.VaultOn);
            // OneDrive is the truth, GitHub only for publishing (2026-11-30): off by default, and code-only when switched on
            Assert.False(d.GitHubDefault("software"));
            Assert.True(new LabSettings { SoftwareOnGitHub = true }.GitHubDefault("software")); Assert.False(d.GitHubDefault("business")); Assert.False(d.GitHubDefault("music"));
            Assert.True(LabSettings.GitHubAllowed("software", false)); Assert.True(LabSettings.GitHubAllowed("hardware", true));
            Assert.False(LabSettings.GitHubAllowed("music", false)); Assert.False(LabSettings.GitHubAllowed("records", false));
            Assert.True(d.Grouped("business")); Assert.Equal("all", d.Kind("business"));
            Assert.False(d.Grouped("software"));
        }
    }
}
