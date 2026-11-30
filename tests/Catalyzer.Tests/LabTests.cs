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
    public class LabTypesTests
    {
        [Theory]
        [InlineData("MOSS", null)]
        [InlineData("moss-oven_v2.1", null)]
        [InlineData("", "TYPE A NAME")]
        [InlineData("has space", "NAME: LETTERS, DIGITS, . _ - ONLY (NO SPACES)")]
        [InlineData("..", "NAME CAN'T BE ONLY DOTS")]
        [InlineData("repo.git", "NAME CAN'T END IN .GIT")]
        [InlineData("CON", "WINDOWS RESERVES THAT NAME")]
        [InlineData("con.txt", "WINDOWS RESERVES THAT NAME")]
        [InlineData("RETIRE--MOSS", "RETIRE-- IS FOR RETIRED PROJECTS")]
        public void NameRules(string name, string problem) => Assert.Equal(problem, LabTypes.NameProblem(name));

        [Fact]
        public void NameTooLong() => Assert.NotNull(LabTypes.NameProblem(new string('a', 81)));

        [Theory]
        [InlineData("MOSS", "moss")]
        [InlineData("MOSS Oven_v2", "moss-oven-v2")]
        [InlineData("--weird--", "weird")]
        [InlineData("Café Déjà", "cafe-deja")]
        [InlineData("___", "project")]
        [InlineData("MAWP_AndroidTV", "mawp-androidtv")]
        public void Slugs(string name, string slug) => Assert.Equal(slug, LabTypes.Slug(name));

        [Fact]
        public void SlugIsAlwaysAnId()
        {
            foreach (var n in new[] { "a", "A-B", "x.y.z", new string('q', 90) + "-tail", "0" }) Assert.True(LabTypes.IsId(LabTypes.Slug(n)), n);
        }

        [Fact]
        public void NewIdAvoidsTaken()
        {
            Assert.Equal("moss", LabTypes.NewId("MOSS", new string[0]));
            Assert.Equal("moss-2", LabTypes.NewId("MOSS", new[] { "moss" }));
            Assert.Equal("moss-3", LabTypes.NewId("Moss", new[] { "MOSS", "moss-2", null }));
        }

        [Fact]
        public void Loops()
        {
            var parentOf = new Dictionary<string, string> { ["fw"] = "hw", ["hw"] = "moss" };
            Assert.True(LabTypes.MakesLoop("moss", "moss", parentOf));     // itself
            Assert.True(LabTypes.MakesLoop("moss", "fw", parentOf));       // a grandchild
            Assert.True(LabTypes.MakesLoop("hw", "fw", parentOf));         // a child
            Assert.False(LabTypes.MakesLoop("fw", "moss", parentOf));      // moving up is fine
            Assert.False(LabTypes.MakesLoop("other", "fw", parentOf));
            Assert.False(LabTypes.MakesLoop("fw", null, parentOf));
            var broken = new Dictionary<string, string> { ["a"] = "b", ["b"] = "a" };   // a loop already on disk: still terminates
            Assert.False(LabTypes.MakesLoop("c", "a", broken));
            Assert.Equal(new[] { "hw", "moss" }, LabTypes.Ancestors("fw", parentOf));
            Assert.Equal(new[] { "b" }, LabTypes.Ancestors("a", broken));
        }

        [Fact]
        public void Topics()
        {
            Assert.Equal(new[] { "lab-hardware", "lab-in-moss" }, LabTypes.Topics("Hardware", "moss"));
            Assert.Equal(new[] { "lab-business" }, LabTypes.Topics("business", null));
            Assert.Empty(LabTypes.Topics("nope", "Not An Id"));
            Assert.True(LabTypes.Topics("software", new string('a', 40))[1].Length <= 50);
        }

        [Fact]
        public void EveryTypeIsWellFormed()
        {
            Assert.Equal(12, LabTypes.All.Count);   // 2.0.1: + Games, Photography
            Assert.Equal(LabTypes.All.Count, LabTypes.All.Select(t => t.Id).Distinct().Count());
            foreach (var t in LabTypes.All)
            {
                Assert.True(LabTypes.IsId(t.Id));
                Assert.All(t.LabFolders, f => Assert.NotNull(LabManifest.LabFolderName(f)));
                Assert.Equal(t.Container, t.LabFolders.Count == 0);
            }
            Assert.Equal("software", LabTypes.Find(" SOFTWARE ").Id);
            Assert.Null(LabTypes.Find(null));
        }
    }

    public class LabManifestTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "labtest-mf-" + Guid.NewGuid().ToString("N"));
        public LabManifestTests() { Directory.CreateDirectory(_dir); }
        public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
        private string F => Path.Combine(_dir, "catalyzer.json");

        [Fact]
        public void SetKeepsOtherKeysAndOrders()
        {
            File.WriteAllText(F, "{ \"accent\": \"#24F0C6\", \"name\": \"X\", \"actions\": [ { \"label\": \"Build\" } ], }");
            LabManifest.Set(_dir, new Dictionary<string, JsonNode> { ["type"] = "hardware", ["id"] = "x", ["parent"] = "moss" });
            var o = JsonNode.Parse(File.ReadAllText(F)).AsObject();
            Assert.Equal(new[] { "name", "id", "type", "parent", "accent", "actions" }, o.Select(kv => kv.Key).ToArray());
            Assert.Equal("Build", o["actions"][0]["label"].GetValue<string>());
            LabManifest.Set(_dir, new Dictionary<string, JsonNode> { ["parent"] = null });
            Assert.False(JsonNode.Parse(File.ReadAllText(F)).AsObject().ContainsKey("parent"));
            Assert.Empty(Directory.GetFiles(_dir, "*.tmp-*"));
        }

        [Fact]
        public void CreatesWhenMissing()
        {
            LabManifest.Set(_dir, new Dictionary<string, JsonNode> { ["id"] = "new", ["code"] = false });
            var o = JsonNode.Parse(File.ReadAllText(F)).AsObject();
            Assert.Equal("new", (string)o["id"]); Assert.False((bool)o["code"]);
        }

        [Fact]
        public void RefusesWhatItCantRead()
        {
            File.WriteAllText(F, "{ this is not json");
            Assert.ThrowsAny<Exception>(() => LabManifest.Set(_dir, new Dictionary<string, JsonNode> { ["id"] = "x" }));
            Assert.Equal("{ this is not json", File.ReadAllText(F));   // untouched
            File.WriteAllText(F, "[1,2]");
            Assert.ThrowsAny<Exception>(() => LabManifest.Load(_dir));
        }

        [Fact]
        public void SeesComments()
        {
            File.WriteAllText(F, "{ \"url\": \"https://x//y\" }");
            Assert.False(LabManifest.HasComments(_dir));
            File.WriteAllText(F, "{ \"a\": 1 // why\n }");
            Assert.True(LabManifest.HasComments(_dir));
            File.WriteAllText(F, "{ \"a\": \"q\\\"//\" /* c */ }");
            Assert.True(LabManifest.HasComments(_dir));
        }

        [Fact]
        public void ReadsFactsTolerantly()
        {
            var f = LabManifest.Read(new Dictionary<string, string> { ["id"] = "moss", ["type"] = "HARDWARE", ["parent"] = "Not Valid", ["lab"] = "..\\evil", ["code"] = "false" });
            Assert.Equal("moss", f.Id); Assert.Equal("hardware", f.Type); Assert.Null(f.Parent); Assert.Null(f.Lab); Assert.False(f.Code);
            var g = LabManifest.Read(new Dictionary<string, string>());
            Assert.Null(g.Id); Assert.Null(g.Type); Assert.Null(g.Code);
        }

        [Theory]
        [InlineData("MOSS", "MOSS")]
        [InlineData("Test logs", "Test logs")]
        [InlineData("a/b", null)]
        [InlineData("..", null)]
        [InlineData("C:", null)]
        [InlineData("trailing.", null)]
        [InlineData("  ", null)]
        public void LabFolderNames(string v, string want) => Assert.Equal(want, LabManifest.LabFolderName(v));
    }

    public class OneDrivePathTests
    {
        [Fact]
        public void EncodesSegments()
        {
            Assert.Equal("%5B%2B%5D%20Me/The%20New%20Lab", OneDrive.EncodePath("[+] Me/The New Lab"));
            Assert.Equal("a/b", OneDrive.EncodePath("\\a\\\\b/"));
            Assert.Equal("", OneDrive.EncodePath(""));
            Assert.Equal("%23%25%26", OneDrive.EncodePath("#%&"));
        }

        [Fact]
        public void MapsLocalAndRelative()
        {
            var root = @"C:\Users\me\OneDrive";
            Assert.Equal("[+] Me/The New Lab", OneDrive.ToRel(@"C:\Users\me\OneDrive\[+] Me\The New Lab\", root));
            Assert.Equal("", OneDrive.ToRel(root, root));
            Assert.Null(OneDrive.ToRel(@"C:\Users\me\OneDriveX\a", root));      // a sibling with the same prefix
            Assert.Null(OneDrive.ToRel(@"D:\elsewhere", root));
            Assert.Equal(@"C:\Users\me\OneDrive\[+] Me\The New Lab\MOSS", OneDrive.ToLocal(root, "[+] Me/The New Lab", "MOSS"));
            Assert.Null(OneDrive.ToLocal(null, "x"));
            Assert.Equal("[+] Me/The New Lab/MOSS", OneDrive.Join("[+] Me/The New Lab", "MOSS"));
        }
    }

    /// <summary>The whole NEW PROJECT flow against throwaway folders and a local bare repo instead of GitHub.</summary>
    public class LabCreateTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "labtest-" + Guid.NewGuid().ToString("N").Substring(0, 10));
        private string Src => Path.Combine(_tmp, "repos");
        private string LabDir => Path.Combine(_tmp, "lab");
        private string Remotes => Path.Combine(_tmp, "remotes");
        public LabCreateTests() { Directory.CreateDirectory(Src); Directory.CreateDirectory(LabDir); Directory.CreateDirectory(Remotes); }
        public void Dispose()
        {
            try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { }
        }

        public static string Principles()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            {
                var p = Path.Combine(d.FullName, "principles");
                if (File.Exists(Path.Combine(p, "VERSION")) && Directory.Exists(Path.Combine(p, "templates"))) return p;
            }
            throw new Exception("principles not found above " + AppContext.BaseDirectory);
        }

        private LabCreate.Plan Plan(string name, string type, bool code, string parent = null, IDictionary<string, string> parents = null) => new LabCreate.Plan
        {
            Name = name, Description = "A test " + type, Type = type, Code = code, Parent = parent,
            Parents = new Dictionary<string, string>(parents ?? new Dictionary<string, string>()),
            TakenIds = new List<string>(parents?.Keys ?? Enumerable.Empty<string>()),
            SourceRoot = Src, PrinciplesDir = Principles(), Lab = new LabRoot { LocalOverride = LabDir },
            GitHub = true, LabFolder = true, TestRemote = Path.Combine(Remotes, name + ".git"),
        };

        private static string Git(string dir, string args)
        {
            var psi = new ProcessStartInfo("git", "-C \"" + dir + "\" " + args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi); var o = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            return o.Trim();
        }

        private static Task<LabCreate.Outcome> Run(LabCreate c) => c.Run(null, null, null);

        [Fact]
        public async Task DocsOnlyHardwareProject()
        {
            var lines = new List<string>();
            var o = await Run(new LabCreate(Plan("MOSS-HW", "hardware", false, "moss", new Dictionary<string, string> { ["moss"] = "MOSS" }), (k, t, tone, b) => lines.Add(k + ": " + t)));
            Assert.True(o.Ok, o.Error);
            var dir = Path.Combine(Src, "MOSS-HW");
            foreach (var f in new[] { "README.md", "CLAUDE.md", "catalyzer.json", ".gitignore", ".catalyzer-principles", "docs/NOTES.md", "docs/SUMMARY.md", "docs/HANDOFF.md", "docs/ROADMAP.md" })
                Assert.True(File.Exists(Path.Combine(dir, f)), f);
            Assert.False(File.Exists(Path.Combine(dir, "docs/ARCHITECTURE.md")));
            Assert.False(Directory.Exists(Path.Combine(dir, "tools")));
            var claude = File.ReadAllText(Path.Combine(dir, "CLAUDE.md"));
            Assert.Contains("**Hardware** project", claude);
            Assert.DoesNotContain("<App>", claude); Assert.DoesNotContain("<Lab>", claude);
            var mf = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "catalyzer.json"))).AsObject();
            Assert.Equal("moss-hw", (string)mf["id"]); Assert.Equal("hardware", (string)mf["type"]); Assert.Equal("moss", (string)mf["parent"]);
            Assert.Equal("Hardware/MOSS-HW", (string)mf["lab"]); Assert.False((bool)mf["code"]);
            Assert.False(mf.ContainsKey("actions"));
            // committed and pushed, nothing left over
            Assert.Equal("", Git(dir, "status --porcelain"));
            Assert.Equal(Git(dir, "rev-parse HEAD"), Git(Path.Combine(Remotes, "MOSS-HW.git"), "rev-parse main"));
            // the Lab folder with Hardware's starter folders
            foreach (var s in LabTypes.Find("hardware").LabFolders) Assert.True(Directory.Exists(Path.Combine(LabDir, "Hardware", "MOSS-HW", s)), s);
            var note = File.ReadAllText(Path.Combine(LabDir, "Hardware", "MOSS-HW", "README.md"));   // what OneDrive's search finds
            Assert.Contains("A test hardware", note); Assert.Contains("inside MOSS", note);
            Assert.Equal("local", o.LabHow);
            Assert.Contains(lines, l => l.StartsWith("check: CHECKS PASSED"));
        }

        [Fact]
        public async Task SoftwareProjectKeepsTheFullTemplate()
        {
            var o = await Run(new LabCreate(Plan("GlassThing", "software", true), null));
            Assert.True(o.Ok, o.Error);
            var dir = Path.Combine(Src, "GlassThing");
            Assert.True(File.Exists(Path.Combine(dir, "docs/ARCHITECTURE.md")));
            Assert.True(File.Exists(Path.Combine(dir, "tools/install.ps1")));
            var mf = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "catalyzer.json"))).AsObject();
            Assert.True(mf.ContainsKey("actions"));
            Assert.Equal("software", (string)mf["type"]); Assert.True((bool)mf["code"]); Assert.False(mf.ContainsKey("parent"));
            Assert.Contains("Build / install / run", File.ReadAllText(Path.Combine(dir, "CLAUDE.md")));
            foreach (var f in Directory.GetFiles(dir, "*.md", SearchOption.AllDirectories)) Assert.DoesNotContain("<App>", File.ReadAllText(f));
        }

        [Fact]
        public async Task CollectionHasNoStarterFolders()
        {
            var o = await Run(new LabCreate(Plan("MAWP-Family", "collection", false), null));
            Assert.True(o.Ok, o.Error);
            Assert.True(Directory.Exists(Path.Combine(LabDir, "Collection", "MAWP-Family")));
            Assert.Empty(Directory.GetDirectories(Path.Combine(LabDir, "Collection", "MAWP-Family")));
        }

        [Fact]
        public async Task NothingIsMadeWhenACheckFails()
        {
            Directory.CreateDirectory(Path.Combine(Src, "Taken"));
            var o = await Run(new LabCreate(Plan("Taken", "art", false), null));
            Assert.False(o.Ok); Assert.Contains("ALREADY IN", o.Error);
            Assert.False(Directory.Exists(Path.Combine(LabDir, "Art", "Taken")));

            Directory.CreateDirectory(Path.Combine(LabDir, "Art", "InLab"));
            o = await Run(new LabCreate(Plan("InLab", "art", false), null));
            Assert.False(o.Ok); Assert.Contains("THE LAB ALREADY HAS", o.Error);
            Assert.False(Directory.Exists(Path.Combine(Src, "InLab")));

            o = await Run(new LabCreate(Plan("Orphan", "art", false, parent: "gone"), null));
            Assert.False(o.Ok); Assert.Contains("PARENT", o.Error);
            Assert.False(Directory.Exists(Path.Combine(Src, "Orphan")));

            var p = Plan("NoLab", "art", false); p.Lab = null;
            o = await Run(new LabCreate(p, null));
            Assert.False(o.Ok); Assert.Contains("LAB FOLDER FIRST", o.Error);
            Assert.False(Directory.Exists(Path.Combine(Src, "NoLab")));

            o = await Run(new LabCreate(Plan("bad name", "art", false), null));
            Assert.False(o.Ok);
            o = await Run(new LabCreate(Plan("NoType", "spaceship", false), null));
            Assert.False(o.Ok); Assert.Equal("PICK A TYPE", o.Error);
        }

        [Fact]
        public async Task LabFolderOffAndGitHubOff()
        {
            var p = Plan("Quiet", "literature", false); p.LabFolder = false; p.Lab = null; p.GitHub = false; p.TestRemote = null;
            var o = await Run(new LabCreate(p, null));
            Assert.True(o.Ok, o.Error);
            var mf = JsonNode.Parse(File.ReadAllText(Path.Combine(Src, "Quiet", "catalyzer.json"))).AsObject();
            Assert.False(mf.ContainsKey("lab"));
            Assert.Equal("", Git(Path.Combine(Src, "Quiet"), "remote"));
        }

        [Fact]
        public async Task IdsDontCollide()
        {
            var p = Plan("Moss", "business", false); p.TakenIds = new[] { "moss" };
            var o = await Run(new LabCreate(p, null));
            Assert.True(o.Ok, o.Error);
            Assert.Equal("moss-2", o.Id);
        }

        [Fact]
        public async Task ALabFolderProblemDoesntUndoTheProject()
        {
            var p = Plan("Brave", "music", false); p.Lab = new LabRoot { LocalOverride = Path.Combine(_tmp, "no-such-lab") };
            var o = await Run(new LabCreate(p, null));
            Assert.True(o.Ok, o.Error);
            Assert.Single(o.Warnings);
            Assert.True(Directory.Exists(Path.Combine(Src, "Brave", ".git")));
        }

        [Fact]
        public async Task TheLabFolderIsReusedOnARetry()
        {
            // a half-finished earlier run made the folder in the Lab, then failed: the check stops a clash, but
            // LabFolder.Create itself reuses what's there (never errors, never deletes)
            Directory.CreateDirectory(Path.Combine(LabDir, "Again", "Drafts"));
            File.WriteAllText(Path.Combine(LabDir, "Again", "Drafts", "keep.txt"), "mine");
            var r = await LabFolder.Create(new LabRoot { LocalOverride = LabDir }, "Again", LabTypes.Find("literature").LabFolders, false);
            Assert.True(r.Existed);
            Assert.Equal("mine", File.ReadAllText(Path.Combine(LabDir, "Again", "Drafts", "keep.txt")));
            Assert.True(Directory.Exists(Path.Combine(LabDir, "Again", "Research")));
        }
    }
}
