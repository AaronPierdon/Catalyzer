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
    /// <summary>The Lab's settings (per type, sync), the allowlist they drive, Records, and GitHub's 100 MB limit.
    /// LabSettings.Current is global, so these run one at a time (the collection) and put it back.</summary>
    [Collection("LabSettings")]
    public class SettingsTests : IDisposable
    {
        private readonly LabSettings _was = LabSettings.Current;
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "labset-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        public SettingsTests() { Directory.CreateDirectory(_tmp); LabSettings.Current = new LabSettings(); }
        public void Dispose() { LabSettings.Current = _was; try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { } }

        [Fact]
        public void DefaultsMatchTheTypes()
        {
            var s = new LabSettings();
            Assert.True(s.Grouped("music")); Assert.True(s.Grouped("literature")); Assert.False(s.Grouped("software")); Assert.True(s.Grouped("records")); Assert.Equal("all", s.Kind("records"));
            Assert.Equal("year", s.Kind("music")); Assert.Equal("misc", s.Kind("literature"));
            Assert.Equal(LabTypes.Find("hardware").LabFolders, s.Folders("hardware"));
            Assert.Contains("*.bwproject", s.Tracked("music"));
            Assert.Equal(10, s.SyncMinutes); Assert.True(s.SyncAtStart);
            Assert.True(s.ClosingTriggers("Bitwig Studio")); Assert.True(s.ClosingTriggers("BitwigStudio")); Assert.False(s.ClosingTriggers("explorer"));
        }

        [Fact]
        public void RoundTripAndTolerance()
        {
            var s = new LabSettings();
            s.Edit("music").Storage = "repo"; s.Edit("music").Kind = "album"; s.Edit("music").Tracked = new List<string> { "*.als", "*.bwproject" };
            s.Edit("hardware").Folders = new List<string> { "Photos", "Firmware dumps" };
            s.SyncMinutes = 30; s.SyncAtStart = false; s.SyncApps = new List<string> { "Bitwig", "Ableton Live" };
            var back = LabSettings.FromJson(JsonNode.Parse(s.ToJson().ToJsonString()));
            Assert.False(back.Grouped("music")); Assert.Equal("album", back.Kind("music")); Assert.Equal(new[] { "*.als", "*.bwproject" }, back.Tracked("music"));
            Assert.Equal(new[] { "Photos", "Firmware dumps" }, back.Folders("hardware"));
            Assert.Equal(30, back.SyncMinutes); Assert.False(back.SyncAtStart); Assert.True(back.ClosingTriggers("Ableton Live 12 Suite"));
            // junk is ignored, never trusted
            var junk = LabSettings.FromJson(JsonNode.Parse("{\"types\":{\"spaceship\":{},\"music\":{\"storage\":\"cloud\",\"kind\":\"planet\",\"tracked\":[\"../../x\",\"!evil\",\"*.ok\"]},\"art\":{\"folders\":[\"..\",\"a/b\",\"_hidden\",\"Good\"]}},\"sync\":{\"minutes\":-5,\"atStart\":\"yes\",\"apps\":\"Bitwig\"}}"));
            Assert.True(junk.Grouped("music")); Assert.Equal("year", junk.Kind("music")); Assert.Equal(new[] { "*.ok" }, junk.Tracked("music"));
            Assert.Equal(new[] { "Good" }, junk.Folders("art"));
            Assert.Equal(10, junk.SyncMinutes); Assert.True(junk.SyncAtStart); Assert.Equal(new[] { "Bitwig" }, junk.SyncApps);
            Assert.NotNull(LabSettings.FromJson(null));
            Assert.Equal(new[] { "a", "b c" }, LabSettings.Split(" a, b c ,, "));
        }

        [Fact]
        public async Task TrackedPatternsReachTheAllowlistAndYourLinesSurviveARefresh()
        {
            LabSettings.Current.Edit("music").Tracked = new List<string> { "*.als" };
            var src = Path.Combine(_tmp, "repos"); var lab = Path.Combine(_tmp, "lab"); Directory.CreateDirectory(src); Directory.CreateDirectory(lab);
            var m = await GroupRepo.Create(new GroupRepo.Spec { Type = "music", Group = "2026", Kind = "year", SourceRoot = src, Lab = new LabRoot { LocalOverride = lab }, TestRemote = Path.Combine(_tmp, "r.git") }, null);
            Assert.True(m.Ok, m.Error);
            var g = new GroupRepo(m.WorkTree);
            var gi = Path.Combine(m.WorkTree, ".gitignore");
            Assert.Contains("!/*/*.als", File.ReadAllText(gi)); Assert.DoesNotContain("bwproject", File.ReadAllText(gi));
            var (_, _, dir, _) = await g.AddMember("Song", "", new string[0]);
            File.WriteAllText(Path.Combine(dir, "Song.bwproject"), "x"); File.WriteAllText(Path.Combine(dir, "Song.als"), "y");
            Directory.CreateDirectory(Path.Combine(dir, "mix")); File.WriteAllText(Path.Combine(dir, "mix", "keep.pdf"), "z");
            Assert.Equal(1, g.Track(new[] { "Song/mix/keep.pdf" }));
            await g.Sync(null, 50);
            var files = GroupTests.Git(m.WorkTree, "ls-files");
            Assert.Contains("Song/Song.als", files); Assert.DoesNotContain("Song.bwproject", files); Assert.Contains("Song/mix/keep.pdf", files);
            // change the setting, refresh: the Lab's part changes, the TRACK FILES lines stay
            LabSettings.Current.Edit("music").Tracked = new List<string> { "*.als", "*.bwproject" };
            Assert.True(g.RefreshAllowlist("music"));
            Assert.False(g.RefreshAllowlist("music"));   // nothing new the second time
            var text = File.ReadAllText(gi);
            Assert.Contains("!/*/*.bwproject", text); Assert.Contains("!/Song/mix/keep.pdf", text);
            Assert.Single(text.Split('\n').Where(l => l == LabTypes.AllowlistMarker));
            var r = await g.Sync(null, 50);
            Assert.True(r.Committed, r.Say);
            Assert.Contains("Song/Song.bwproject", GroupTests.Git(m.WorkTree, "ls-files"));
        }

        [Fact]
        public async Task AFileOverGitHubsLimitStaysOutOfGit()
        {
            var src = Path.Combine(_tmp, "repos"); var lab = Path.Combine(_tmp, "lab"); Directory.CreateDirectory(src); Directory.CreateDirectory(lab);
            var m = await GroupRepo.Create(new GroupRepo.Spec { Type = "music", Group = "Big", Kind = "misc", SourceRoot = src, Lab = new LabRoot { LocalOverride = lab }, TestRemote = Path.Combine(_tmp, "big.git") }, null);
            Assert.True(m.Ok, m.Error);
            var g = new GroupRepo(m.WorkTree);
            var (_, _, dir, _) = await g.AddMember("Huge", "", new string[0]);
            using (var fs = File.Create(Path.Combine(dir, "Huge.bwproject"))) fs.SetLength(LabTypes.GitHubFileLimit + 1024);
            File.WriteAllText(Path.Combine(dir, "notes.md"), "# Huge\nchanged\n");
            var r = await g.Sync(null, 50);
            Assert.True(r.Ok, r.Say); Assert.True(r.Committed); Assert.True(r.Pushed);
            Assert.Contains("LEFT OUT", r.Warn);
            var files = GroupTests.Git(m.WorkTree, "ls-files");
            Assert.DoesNotContain("Huge.bwproject", files); Assert.Contains("Huge/notes.md", files);
        }

        [Fact]
        public async Task RecordsIsAPlainDocsRepoWithBackupsInItsLabFolder()
        {
            var src = Path.Combine(_tmp, "repos"); var lab = Path.Combine(_tmp, "lab"); Directory.CreateDirectory(src); Directory.CreateDirectory(lab);
            var o = await new LabCreate(new LabCreate.Plan
            {
                Name = "FileCabinet", Type = "records", Code = false, SourceRoot = src, PrinciplesDir = LabCreateTests.Principles(),
                Lab = new LabRoot { LocalOverride = lab }, TestRemote = Path.Combine(_tmp, "fc.git"),
            }, null).Run(null, null, null);
            Assert.True(o.Ok, o.Error);
            Assert.True(Directory.Exists(Path.Combine(lab, "Records", "FileCabinet", "Backups")));
            Assert.Equal("records", (string)JsonNode.Parse(File.ReadAllText(Path.Combine(src, "FileCabinet", "catalyzer.json")))["type"]);
        }

        [Fact]
        public void TheLabRepoKeepsTheSettings()
        {
            var s = new LabSettings(); s.SyncMinutes = 5;
            var text = LabRepo.LabJson("x", new List<LabRepo.Entry>(), s);
            var dir = Path.Combine(_tmp, "repos", LabRepo.Name); Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Path.Combine(dir, ".git"));
            File.WriteAllText(Path.Combine(dir, "lab.json"), text);
            Assert.Equal(5, LabRepo.ReadSettings(Path.Combine(_tmp, "repos")).SyncMinutes);
            Assert.Null(LabRepo.ReadSettings(Path.Combine(_tmp, "nowhere")));
        }
    }

    [CollectionDefinition("LabSettings", DisableParallelization = true)]
    public class LabSettingsCollection { }
}
