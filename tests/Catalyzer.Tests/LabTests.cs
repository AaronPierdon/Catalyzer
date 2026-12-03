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
        public void EveryTypeIsWellFormed()
        {
            Assert.Equal(12, LabTypes.All.Count);   // 2.0.1: + Games, Photography; 2.0.3: no Collection; 2.9.0: + Life
            Assert.Equal(LabTypes.All.Count, LabTypes.All.Select(t => t.Id).Distinct().Count());
            foreach (var t in LabTypes.All)
            {
                Assert.True(LabTypes.IsId(t.Id));
                Assert.All(t.LabFolders, f => Assert.NotNull(LabManifest.LabFolderName(f)));
                Assert.NotEmpty(t.LabFolders);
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
            LabManifest.Set(_dir, new Dictionary<string, JsonNode> { ["code"] = true, ["type"] = "software", ["id"] = "x" });
            var o = JsonNode.Parse(File.ReadAllText(F)).AsObject();
            Assert.Equal(new[] { "name", "id", "type", "code", "accent", "actions" }, o.Select(kv => kv.Key).ToArray());
            Assert.Equal("Build", o["actions"][0]["label"].GetValue<string>());
            LabManifest.Set(_dir, new Dictionary<string, JsonNode> { ["code"] = null });
            Assert.False(JsonNode.Parse(File.ReadAllText(F)).AsObject().ContainsKey("code"));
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

    /// <summary>NEW CODE PROJECT against throwaway folders and a local bare repo instead of GitHub.</summary>
    public class LabCreateTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "labtest-" + Guid.NewGuid().ToString("N").Substring(0, 10));
        private string Src => Path.Combine(_tmp, "repos");
        private string Remotes => Path.Combine(_tmp, "remotes");
        public LabCreateTests() { Directory.CreateDirectory(Src); Directory.CreateDirectory(Remotes); }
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

        private LabCreate.Plan Plan(string name) => new LabCreate.Plan
        {
            Name = name, Description = "A test app", SourceRoot = Src, PrinciplesDir = Principles(),
            GitHub = true, TestRemote = Path.Combine(Remotes, name + ".git"),
        };

        private static string Git(string dir, string args)
        {
            var psi = new ProcessStartInfo("git", "-C \"" + dir + "\" " + args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi); var o = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            return o.Trim();
        }

        private static Task<LabCreate.Outcome> Run(LabCreate c) => c.Run(null, null);

        [Fact]
        public async Task ACodeProjectGetsTheFullTemplateAndIsPushed()
        {
            var lines = new List<string>();
            var o = await Run(new LabCreate(Plan("GlassThing"), (k, t, tone, b) => lines.Add(k + ": " + t)));
            Assert.True(o.Ok, o.Error);
            var dir = Path.Combine(Src, "GlassThing");
            foreach (var f in new[] { "README.md", "CLAUDE.md", "catalyzer.json", ".gitignore", ".catalyzer-principles", "docs/NOTES.md", "docs/SUMMARY.md", "docs/HANDOFF.md", "docs/ROADMAP.md", "docs/ARCHITECTURE.md", "tools/install.ps1" })
                Assert.True(File.Exists(Path.Combine(dir, f)), f);
            var mf = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "catalyzer.json"))).AsObject();
            Assert.True(mf.ContainsKey("actions"));
            Assert.Equal("software", (string)mf["type"]); Assert.True((bool)mf["code"]);
            Assert.False(mf.ContainsKey("parent")); Assert.False(mf.ContainsKey("lab"));
            Assert.Contains("Build / install / run", File.ReadAllText(Path.Combine(dir, "CLAUDE.md")));
            foreach (var f in Directory.GetFiles(dir, "*.md", SearchOption.AllDirectories)) { Assert.DoesNotContain("<App>", File.ReadAllText(f)); Assert.DoesNotContain("<Lab>", File.ReadAllText(f)); }
            Assert.Equal("", Git(dir, "status --porcelain"));
            Assert.Equal(Git(dir, "rev-parse HEAD"), Git(Path.Combine(Remotes, "GlassThing.git"), "rev-parse main"));
            Assert.Contains(lines, l => l.StartsWith("check: CHECKS PASSED"));
        }

        [Fact]
        public async Task NothingIsMadeWhenACheckFails()
        {
            Directory.CreateDirectory(Path.Combine(Src, "Taken"));
            var o = await Run(new LabCreate(Plan("Taken"), null));
            Assert.False(o.Ok); Assert.Contains("ALREADY IN", o.Error);
            o = await Run(new LabCreate(Plan("bad name"), null));
            Assert.False(o.Ok);
            Assert.False(Directory.Exists(Path.Combine(Src, "bad name")));
            var p = Plan("NoTemplates"); p.PrinciplesDir = Path.Combine(_tmp, "nowhere");
            o = await Run(new LabCreate(p, null));
            Assert.False(o.Ok); Assert.Contains("TEMPLATES", o.Error);
            Assert.False(Directory.Exists(Path.Combine(Src, "NoTemplates")));
        }

        [Fact]
        public async Task GitHubOffMeansNoRemote()
        {
            var p = Plan("Quiet"); p.GitHub = false; p.TestRemote = null;
            var o = await Run(new LabCreate(p, null));
            Assert.True(o.Ok, o.Error);
            Assert.Equal("", Git(Path.Combine(Src, "Quiet"), "remote"));
        }

        [Fact]
        public async Task IdsDontCollide()
        {
            var p = Plan("Moss"); p.TakenIds = new[] { "moss" };
            var o = await Run(new LabCreate(p, null));
            Assert.True(o.Ok, o.Error);
            Assert.Equal("moss-2", o.Id);
        }
    }
}
