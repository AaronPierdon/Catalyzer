using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Atlas.Lab;
using Xunit;
using GitRepo = Atlas.Repo;

namespace Atlas.Tests
{
    /// <summary>Atlas 2.0.0, the spec's Lab 1.0: Ideas / Projects / Products, a project's history in its own
    /// _Catalyzer folder, ADD TO THE LAB, NEW LAB PROJECT, BREAK THE GITHUB LINK, GET on another PC.</summary>
    [Collection("LabSettings")]
    public class LabV2Tests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "labv2-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private string Lab => Path.Combine(_tmp, "OneDrive", "The Lab");
        private string Src => Path.Combine(_tmp, "repos");
        public LabV2Tests() { Directory.CreateDirectory(Lab); Directory.CreateDirectory(Src); }
        public void Dispose() { try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { } }

        private static string Git(string dir, string args) => TestGit.Run(dir, args);

        private string NewRepo(string name, bool github = false)
        {
            var d = Path.Combine(Src, name);
            Directory.CreateDirectory(Path.Combine(d, "docs"));
            Git(Src, "init -q -b main \"" + d + "\"");
            File.WriteAllText(Path.Combine(d, "README.md"), "# " + name);
            File.WriteAllText(Path.Combine(d, "docs", "ROADMAP.md"), "# Roadmap");
            Commit(d, "first");
            if (github)
            {
                var gh = Path.Combine(_tmp, "github", name + ".git");
                Directory.CreateDirectory(gh); Git(gh, "init -q --bare -b main");
                Git(d, "remote add origin \"" + gh + "\""); Git(d, "push -q -u origin main");
            }
            return d;
        }

        private static void Commit(string d, string what) { File.AppendAllText(Path.Combine(d, "code.cs"), "// " + what + "\n"); Git(d, "add -A"); Git(d, "commit -q -m \"" + what + "\""); }

        [Fact]
        public void MarkedTopFoldersAreTheLabsOwn()
        {
            // Aaron renamed them by hand (2026-12): ▤ Projects, ⌬ Catalyzer, ⌬ Scrapped
            Directory.CreateDirectory(Path.Combine(Lab, "▤ Projects", "Software"));
            Directory.CreateDirectory(Path.Combine(Lab, "⌬ Catalyzer"));
            Directory.CreateDirectory(Path.Combine(Lab, "⌬ Scrapped"));
            Assert.DoesNotContain(LabV2.Ensure(Lab), m => LabV2.TopFolders.Contains(m));   // no plain Projects / _Catalyzer / _Scrapped beside them
            Assert.False(Directory.Exists(Path.Combine(Lab, "_Catalyzer")));
            Assert.False(Directory.Exists(Path.Combine(Lab, "Projects")));
            Assert.False(Directory.Exists(Path.Combine(Lab, "_Scrapped")));
            Assert.True(Directory.Exists(Path.Combine(Lab, "⌬ Scrapped", "Software")));   // categories mirrored into the marked one
            Assert.Equal(Path.Combine(Lab, "▤ Projects"), LabV2.ProjectsDir(Lab));
            var r = LabV2.NewProject(Lab, "Moss", "photography", "");
            Assert.True(r.Ok, r.Say);
            Assert.Equal(Path.Combine(Lab, "▤ Projects", "Photography", "Moss"), r.Item.Folder);
            Assert.Single(LabV2.Scan(Lab));
        }

        [Fact]
        public void PlainTopFoldersStillWorkAndAnUnknownPrefixIsNotAMark()
        {
            Directory.CreateDirectory(Path.Combine(Lab, "Old Projects"));   // "Old" isn't a mark
            Assert.Equal(Path.Combine(Lab, "Projects"), LabV2.ProjectsDir(Lab));
            LabV2.Ensure(Lab);
            Assert.True(Directory.Exists(Path.Combine(Lab, "Projects")));
        }

        [Fact]
        public void OneLifeProjectPerPerson()
        {
            LabV2.Ensure(Lab);
            var life = LabTypes.Find("life");
            Assert.NotNull(life); Assert.True(life.OnePerLab); Assert.Equal("Life", life.Label);
            var a = LabV2.NewProject(Lab, "Life-Force", "life", "plans, journal, health");
            Assert.True(a.Ok, a.Say);
            Assert.Equal(Path.Combine(Lab, "Projects", "Life", "Life-Force"), a.Item.Folder);
            Assert.True(Directory.Exists(Path.Combine(a.Item.Folder, "Journal")));
            Assert.Equal("life", LabV2.Read(a.Item.Folder).Type);
            var b = LabV2.NewProject(Lab, "Another-Life", "life", "");
            Assert.False(b.Ok);
            Assert.Contains("ONE PER PERSON", b.Say);
            Assert.False(Directory.Exists(Path.Combine(Lab, "Projects", "Life", "Another-Life")));
            Assert.True(LabV2.NewProject(Lab, "Shoot", "photography", "").Ok);   // other types aren't limited
        }

        [Fact]
        public void ChoosingTheLabMakesOnlyTheTopFolders()
        {
            var made = LabV2.Ensure(Lab);
            Assert.Equal(new[] { "Projects", "_Catalyzer", "_Scrapped" }, made);      // 2.1.0: no Ideas, no Products
            Assert.Equal(3, Directory.GetDirectories(Lab).Length);
            Assert.Empty(Directory.GetFiles(Lab, "*", SearchOption.AllDirectories));
            Assert.Empty(LabV2.Ensure(Lab));   // again: nothing new
            foreach (var c in new[] { "Art", "Music", "Software" }) Directory.CreateDirectory(Path.Combine(Lab, "Projects", c));
            Assert.Equal(new[] { "_Scrapped\\Art", "_Scrapped\\Music", "_Scrapped\\Software" }, LabV2.Ensure(Lab).OrderBy(x => x, StringComparer.Ordinal));
            Assert.False(Directory.Exists(Path.Combine(_tmp, "OneDrive", "The Warehouse")));   // never touches The Warehouse
            File.WriteAllBytes(Path.Combine(Lab, "_Scrapped", "Art", "old.bin"), new byte[4096]);
            var (bytes, suggest, limit) = LabV2.ScrappedSize(Lab);
            Assert.Equal(4096, bytes); Assert.False(suggest); Assert.True(limit >= 1L << 30);
        }

        [Fact]
        public async Task AddToTheLabKeepsGitHubAndSavesTheHistoryInTheProjectFolder()
        {
            LabV2.Ensure(Lab);
            var repo = NewRepo("ChronoLog", github: true);
            var other = NewRepo("Untouched");
            var before = File.ReadAllText(Path.Combine(other, ".git", "config"));

            var r = await LabV2.AddRepo(repo, Lab, "a time log");
            Assert.True(r.Ok, r.Say);
            var folder = Path.Combine(Lab, "Projects", "Software", "ChronoLog");
            Assert.Equal(folder, r.Item.Folder);
            Assert.True(File.Exists(Path.Combine(LabV2.MetaDirOf(folder), "catalyzer.json")));
            Assert.True(File.Exists(Path.Combine(LabV2.MetaDirOf(folder), "ChronoLog.bundle")));
            Assert.Equal("# Roadmap", File.ReadAllText(Path.Combine(LabV2.MetaDirOf(folder), "docs", "docs", "ROADMAP.md")));
            Assert.True(Directory.Exists(Path.Combine(folder, "Assets")));
            Assert.False(Directory.Exists(Path.Combine(folder, ".git")));                            // never git inside OneDrive
            Assert.Equal("vault/main", Git(repo, "rev-parse --abbrev-ref main@{u}"));
            Assert.Equal("", Git(repo, "status --porcelain"));                                        // nothing tracked changed
            Assert.Equal(before, File.ReadAllText(Path.Combine(other, ".git", "config")));           // the other repo: untouched

            var found = LabV2.Scan(Lab).Single();
            Assert.Equal("ChronoLog", found.Repo); Assert.Equal("software", found.Type); Assert.Equal("a time log", found.Description);

            Commit(repo, "more");
            var (ok, say) = await new GitRepo(repo).Push();
            Assert.True(ok, say); Assert.Contains("GITHUB TOO", say);
            Assert.Equal(Git(repo, "rev-parse HEAD"), Git(Path.Combine(_tmp, "github", "ChronoLog.git"), "rev-parse main"));
            Assert.Contains(Git(repo, "rev-parse HEAD"), Git(repo, "bundle list-heads \"" + found.Bundle + "\""));

            var again = await LabV2.AddRepo(repo, Lab);                                                // no duplicate
            Assert.True(again.Ok, again.Say); Assert.Contains("RECONNECTED", again.Say);
            Assert.Single(LabV2.Scan(Lab));
        }

        [Fact]
        public async Task AddToTheLabRefusesAFolderThatIsSomethingElse()
        {
            LabV2.Ensure(Lab);
            var repo = NewRepo("Taken");
            Directory.CreateDirectory(Path.Combine(Lab, "Projects", "Software", "Taken", "stuff"));
            var r = await LabV2.AddRepo(repo, Lab);
            Assert.False(r.Ok); Assert.Contains("ALREADY HAS A FOLDER", r.Say);
            Assert.Equal("", Git(repo, "remote"));
            Assert.False((await LabV2.AddRepo(repo, Path.Combine(_tmp, "nowhere"))).Ok);
        }

        [Fact]
        public void NewLabProjectIsAFolderWithDocsAndNoGit()
        {
            LabV2.Ensure(Lab);
            var r = LabV2.NewProject(Lab, "MOSS", "business", "an automated moss lab");
            Assert.True(r.Ok, r.Say);
            var f = Path.Combine(Lab, "Projects", "Business", "MOSS");
            Assert.Equal(f, r.Item.Folder);
            foreach (var x in new[] { "README.md", "ROADMAP.md", "NOTES.md", LabV2.MarkedMeta + "\\catalyzer.json", "Branding", "Finance" }) Assert.True(File.Exists(Path.Combine(f, x)) || Directory.Exists(Path.Combine(f, x)), x);
            Assert.False(Directory.Exists(Path.Combine(f, ".git")));
            var it = LabV2.Read(f);
            Assert.False(it.Git); Assert.Null(it.Repo); Assert.Equal("business", it.Type);

            var song = LabV2.NewProject(Lab, "First Light", "music", "");
            Assert.Equal(Path.Combine(Lab, "Projects", "Music", "First Light"), song.Item.Folder);   // flat categories
            Assert.Equal(Path.Combine(Lab, "Projects", "Photography", "Moss Stack"), LabV2.NewProject(Lab, "Moss Stack", "photography", "").Item.Folder);
            var sub = LabV2.NewProject(Lab, "MOSS Pods", "hardware", "", parentFolder: f);
            Assert.Equal(Path.Combine(f, "MOSS Pods"), sub.Item.Folder);
            Assert.Equal(4, LabV2.Scan(Lab).Count);                                                   // sub-projects too
            Assert.False(LabV2.NewProject(Lab, "MOSS", "business", "").Ok);                            // never over a folder
            Assert.False(LabV2.NewProject(Lab, "bad:name", "business", "").Ok);
        }

        [Fact]
        public void ScanSkipsUnderscoreAndDotFoldersAndBadMarkers()
        {
            LabV2.Ensure(Lab);
            LabV2.NewProject(Lab, "Real", "business", "");
            var hidden = Path.Combine(Lab, "Projects", "_Old", "X", "_Catalyzer"); Directory.CreateDirectory(hidden);
            File.WriteAllText(Path.Combine(hidden, "catalyzer.json"), "{\"id\":\"x\"}");
            var bad = Path.Combine(Lab, "Projects", "Business", "Broken", "_Catalyzer"); Directory.CreateDirectory(bad);
            File.WriteAllText(Path.Combine(bad, "catalyzer.json"), "{ not json");
            var inbox = Path.Combine(Lab, "Projects", "Music", "Bitwig", "[+] Unsorted", "Jam 1", "_Catalyzer"); Directory.CreateDirectory(inbox);
            File.WriteAllText(Path.Combine(inbox, "catalyzer.json"), "{\"id\":\"jam\"}");
            Assert.Equal("Real", LabV2.Scan(Lab).Single().Name);
        }

        [Fact]
        public async Task BreakingTheGitHubLinkZipsFirstAndKeepsOneDrive()
        {
            LabV2.Ensure(Lab);
            var repo = NewRepo("Synth", github: true);
            Assert.False((await LabV2.BreakGitHub(repo, new LabV2.Item { Name = "Synth", Folder = Path.Combine(Lab, "x") })).ok);   // not in the Lab yet
            var r = await LabV2.AddRepo(repo, Lab);
            Assert.True(r.Ok, r.Say);
            var (ok, say) = await LabV2.BreakGitHub(repo, r.Item);
            Assert.True(ok, say);
            Assert.Equal("vault", Git(repo, "remote"));
            var zip = Directory.GetFiles(Path.Combine(r.Item.MetaDir, "backups"), "*.zip").Single();
            using (var z = ZipFile.OpenRead(zip)) { Assert.Contains(z.Entries, e => e.FullName == ".git/HEAD"); Assert.Contains(z.Entries, e => e.FullName == "code.cs"); }
            Commit(repo, "after");
            var (pok, psay) = await new GitRepo(repo).Push();
            Assert.True(pok, psay); Assert.DoesNotContain("GITHUB", psay);
        }

        [Fact]
        public async Task TheOtherPcGetsItFromTheProjectFolder()
        {
            LabV2.Ensure(Lab);
            var repo = NewRepo("Synth");
            var r = await LabV2.AddRepo(repo, Lab);
            Assert.True(r.Ok, r.Say);
            var laptop = Path.Combine(_tmp, "laptop-repos"); Directory.CreateDirectory(laptop);
            var it = LabV2.Scan(Lab).Single();
            var (ok, say) = await LabV2.Get(it, laptop);
            Assert.True(ok, say);
            var lap = Path.Combine(laptop, "Synth");
            Assert.Equal(Git(repo, "rev-parse HEAD"), Git(lap, "rev-parse HEAD"));
            Assert.Equal("vault/main", Git(lap, "rev-parse --abbrev-ref main@{u}"));
            Commit(lap, "laptop");
            Assert.True((await new GitRepo(lap).Push()).ok);
            Assert.Equal(GitRepo.Kind.Pull, new GitRepo(repo).Read(fetch: true).Kind);
        }

        [Fact]
        public void TheBoardReadsALabFoldersMarker()
        {
            LabV2.Ensure(Lab);
            var r = LabV2.NewProject(Lab, "MOSS", "business", "an automated moss lab");
            var p = Projects.Read(r.Item.Folder);
            Assert.Equal("MOSS", p.Name); Assert.Equal("an automated moss lab", p.Description); Assert.True(p.HasManifest);
        }
    }
}
