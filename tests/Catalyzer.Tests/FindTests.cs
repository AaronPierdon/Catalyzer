using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Catalyzer.Lab;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>Folders and projects (2026-11-30): the Lab index, the project.lab marker, homes, and moves with undo.</summary>
    [Collection("LabSettings")]
    public class FindTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "cz-find-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private readonly LabSettings _was = LabSettings.Current;
        private readonly string _stateWas = LabMove.StatePath;

        public FindTests()
        {
            Directory.CreateDirectory(_root);
            LabSettings.Current = new LabSettings();
            LabMove.StatePath = Path.Combine(_root, "_state", "lab-moves.json");
        }

        public void Dispose()
        {
            LabSettings.Current = _was; LabMove.StatePath = _stateWas;
            try { foreach (var f in Directory.GetFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_root, true); } catch { }
        }

        private string Dir(string rel) { var d = LabMove.Local(_root, rel); Directory.CreateDirectory(d); return d; }
        private void Project(string rel, string id, string type = null) => Assert.True(LabMarker.Stamp(Dir(rel), id, LabIndex.LeafOf(rel), type, "repo-" + id));
        private void Member(string rel, string id) => File.WriteAllText(Path.Combine(Dir(rel), "catalyzer.json"), new JsonObject { ["name"] = LabIndex.LeafOf(rel), ["id"] = id, ["type"] = "music" }.ToJsonString());
        private void Group(string rel)
        {
            File.WriteAllText(Path.Combine(Dir(rel), "catalyzer.json"), new JsonObject { ["name"] = "g", ["type"] = "music", ["group"] = "year" }.ToJsonString());
            File.WriteAllText(Path.Combine(Dir(rel), ".git"), "gitdir: ../../x.git\n");
        }

        // ------------------------------------------------------------------ the index

        [Fact]
        public void FindsProjectsAnywhereAndSkipsTheLabsOwnFolders()
        {
            Project("Software/PC/MAWP", "mawp", "software");
            Project("Media/Music/FL Studio/Blade Strider", "blade-strider", "music");
            Project("_Archive/Old", "old");
            Project("[+] Assets/Kit", "kit");
            Project(".hidden/X", "x");
            Dir("Media/Music/FL Studio/Audio");   // a container, not a project
            var ix = LabIndex.Scan(_root);
            Assert.Equal(new[] { "Media/Music/FL Studio/Blade Strider", "Software/PC/MAWP" }, ix.Entries.Select(e => e.Rel).ToArray());
            Assert.Equal("music", ix.ById("blade-strider").Type);
            Assert.Equal("repo-mawp", ix.ById("mawp").Repo);
            Assert.Null(ix.ById("old"));
        }

        [Fact]
        public void AMovedFolderIsFoundByItsId()
        {
            Project("Software/Thing", "thing", "software");
            Directory.Move(LabMove.Local(_root, "Software/Thing"), Path.Combine(Dir("Media/Apps"), "Thing"));
            var ix = LabIndex.Scan(_root);
            Assert.Equal("Media/Apps/Thing", ix.ById("thing").Rel);
        }

        [Fact]
        public void NestingAndGroups()
        {
            Project("Businesses/MOSS", "moss", "business");
            Project("Businesses/MOSS/Hardware", "moss-hw", "hardware");
            Group("Media/Music/Years/2026");
            Member("Media/Music/Years/2026/Song A", "song-a");
            var ix = LabIndex.Scan(_root);
            Assert.Equal("moss", ix.Enclosing("Businesses/MOSS/Hardware").Id);
            Assert.Null(ix.Enclosing("Businesses/MOSS"));
            var g = ix.At("Media/Music/Years/2026"); Assert.True(g.IsGroup); Assert.False(g.InGroup);
            var m = ix.ById("song-a"); Assert.True(m.InGroup); Assert.Equal("manifest", m.Kind);
            Assert.True(ix.Enclosing(m.Rel).IsGroup);
        }

        [Fact]
        public void CopiesAreDuplicates()
        {
            Project("Software/A", "a");
            Directory.CreateDirectory(Dir("Software/A - Copy"));
            File.Copy(Path.Combine(LabMove.Local(_root, "Software/A"), LabIndex.MarkerName), Path.Combine(LabMove.Local(_root, "Software/A - Copy"), LabIndex.MarkerName));
            var d = LabIndex.Scan(_root).Duplicates();
            Assert.Single(d);
            Assert.Equal(2, d[0].Count);
            LabMarker.Restamp(LabMove.Local(_root, "Software/A - Copy"), "a-copy", "A - Copy", null);
            Assert.Empty(LabIndex.Scan(_root).Duplicates());
            Assert.Equal("a-copy", LabMarker.IdIn(LabMove.Local(_root, "Software/A - Copy")));
        }

        [Fact]
        public void BadMarkersAreIgnoredNotFatal()
        {
            File.WriteAllText(Path.Combine(Dir("Software/Broken"), LabIndex.MarkerName), "{ not json");
            File.WriteAllText(Path.Combine(Dir("Software/NoId"), LabIndex.MarkerName), "{\"id\":\"Has Spaces\"}");
            File.WriteAllText(Path.Combine(Dir("Software/BadManifest"), "catalyzer.json"), "[1,2]");
            Project("Software/Fine", "fine");
            Assert.Equal(new[] { "fine" }, LabIndex.Scan(_root).Entries.Select(e => e.Id).ToArray());
        }

        [Fact]
        public void StampNeverOverwrites()
        {
            Project("Software/A", "a");
            Assert.False(LabMarker.Stamp(LabMove.Local(_root, "Software/A"), "b", "B", null, null));
            Assert.Equal("a", LabMarker.IdIn(LabMove.Local(_root, "Software/A")));
            Assert.False(LabMarker.Stamp(LabMove.Local(_root, "Nope"), "c", "C", null, null));
            Assert.False(LabMarker.Stamp(Dir("Software/Q"), "Not An Id", "Q", null, null));
        }

        [Fact]
        public void ScanStopsAtTheCapWithoutThrowing()
        {
            for (int i = 0; i < 30; i++) Dir("Many/F" + i);
            var ix = LabIndex.Scan(_root, maxFolders: 10);
            Assert.True(ix.Truncated);
            Assert.Empty(LabIndex.Scan(Path.Combine(_root, "missing")).Entries);
        }

        [Theory]
        [InlineData("a\\b", "a/b")]
        [InlineData("", "")]
        public void RelOfInside(string sub, string rel) => Assert.Equal(rel, LabIndex.RelOf(_root, Path.Combine(_root, sub)));

        [Fact]
        public void RelOfOutsideIsNull()
        {
            Assert.Null(LabIndex.RelOf(_root, Path.GetTempPath()));
            Assert.Null(LabIndex.RelOf(_root, _root + "-other\\x"));   // a sibling that shares the prefix
        }

        [Fact]
        public void GroupsAreFoundUnderAnyHome()
        {
            Group("Media/Music/Years/2026");
            Group("Music/Misc");
            Group("Media/Music/RETIRE--Old");
            Group("Media/Music/Years/2026/Inner");   // a group inside a group isn't one
            Project("Software/A", "a");
            var found = GroupRepo.FindGroups(_root).Select(d => LabIndex.RelOf(_root, d)).OrderBy(x => x).ToArray();
            Assert.Equal(new[] { "Media/Music/Years/2026", "Music/Misc" }, found);
        }

        // ------------------------------------------------------------------ homes

        [Fact]
        public void HomesDefaultToTheLabelAndCanMove()
        {
            Assert.Equal("Media/Music", LabTypes.Home("music"));   // category folders straight under the Lab
            Assert.Equal("Software", LabTypes.Home("software"));
            Assert.Equal("Business", LabTypes.Home("business"));
            Assert.Equal("Media/Music/Song", LabTypes.LabPathFor("music", "Song"));
            LabSettings.Current.Homes["music"] = "Music";
            Assert.Equal("Music/Song", LabTypes.LabPathFor("music", "Song"));
            LabSettings.Current.Homes["music"] = "Media/Music";
            Assert.Equal("Media/Music/Song", LabTypes.LabPathFor("music", "Song"));
            Assert.Equal("Media/Music/Years/2026", LabTypes.GroupPath("music", "year", "2026"));
            Assert.Equal("Music-2026", LabTypes.GroupRepoName("music", "year", "2026"));   // repo names don't change
            LabSettings.Current.Homes["video"] = "Media";
            Assert.Equal("music", LabTypes.TypeOfHome("Media/Music/FL Studio/X"));   // the deepest home wins
            Assert.Equal("video", LabTypes.TypeOfHome("Media/Films/X"));
            Assert.Null(LabTypes.TypeOfHome("College/X"));
        }

        [Theory]
        [InlineData("Media/Music", "Media/Music")]
        [InlineData("Media\\Music", "Media/Music")]
        [InlineData("_Inbox/Music", null)]
        [InlineData("[+] Me/Music", null)]
        [InlineData("a/b/c/d/e/f/g", null)]
        [InlineData("Bad:Name", null)]
        [InlineData("", null)]
        public void HomeRules(string v, string ok) => Assert.Equal(ok, LabSettings.CleanHome(v));

        [Fact]
        public void HomesRoundTripAndBadOnesAreDropped()
        {
            var s = new LabSettings();
            s.Homes["music"] = "Media/Music"; s.Homes["art"] = "_Bad";
            var back = LabSettings.FromJson(s.ToJson());
            Assert.Equal("Media/Music", back.Home("music"));
            Assert.Equal("Media/Art", back.Home("art"));
            var j = JsonNode.Parse("{\"homes\":{\"music\":\"Media/Music\",\"nope\":\"X\",\"art\":5}}");
            var t = LabSettings.FromJson(j);
            Assert.Equal("Media/Music", t.Home("music"));
            Assert.Single(t.Homes);
        }

        // ------------------------------------------------------------------ moves

        [Fact]
        public void MoveLogUndo()
        {
            Project("Software/Synth", "synth", "software");
            File.WriteAllText(Path.Combine(LabMove.Local(_root, "Software/Synth"), "notes.md"), "hi");
            var plan = LabMove.Make(_root, "Software/Synth", "Media/Music");
            Assert.True(plan.Ok, plan.Problem);
            Assert.Equal("Media/Music/Synth", plan.ToRel);
            Assert.Null(LabMove.Run(_root, plan, "synth", "Synth", "type music"));
            Assert.True(File.Exists(Path.Combine(LabMove.Local(_root, "Media/Music/Synth"), "notes.md")));
            Assert.False(Directory.Exists(LabMove.Local(_root, "Software/Synth")));
            var r = LabMove.Last("synth");
            Assert.Equal("Software/Synth", r.From);
            Assert.Null(LabMove.Undo(_root, r));
            Assert.True(File.Exists(Path.Combine(LabMove.Local(_root, "Software/Synth"), "notes.md")));
            Assert.Null(LabMove.Last("synth"));   // undone moves aren't offered again
        }

        [Fact]
        public void MoveRefusals()
        {
            Project("Software/A", "a");
            Project("Media/A", "a2");
            Group("Media/Music/Years/2026");
            Member("Media/Music/Years/2026/Song", "song");
            Assert.Contains("ISN'T THERE", LabMove.Make(_root, "Software/Nope", "Media").Problem);
            Assert.Contains("ALREADY THERE", LabMove.Make(_root, "Software/A", "Media").Problem);           // a name clash
            Assert.Contains("ALREADY THERE", LabMove.Make(_root, "Software/A", "Software").Problem);        // no-op
            Assert.Contains("INTO ITSELF", LabMove.Make(_root, "Software/A", "Software/A/Sub").Problem);
            Assert.Contains("IN A GROUP", LabMove.Make(_root, "Media/Music/Years/2026/Song", "Media").Problem);
            Assert.Contains("IN A GROUP", LabMove.Make(_root, "Media/Music/Years/2026", "Media").Problem);
            Assert.Contains("INSIDE A GROUP", LabMove.Make(_root, "Software/A", "Media/Music/Years/2026").Problem);
            Assert.Contains("LAB'S OWN", LabMove.Make(_root, "Software/A", "_Archive").Problem);
            Assert.Contains("TOO DEEP", LabMove.Make(_root, "Software/A", "a/b/c/d/e/f").Problem);
            Assert.NotNull(LabMove.Make(_root, "../x", "Media").Problem);
            Assert.NotNull(LabMove.Make(null, "Software/A", "Media").Problem);
        }

        [Fact]
        public void AnOpenFileStopsTheMoveAndNothingChanges()
        {
            Project("Software/Busy", "busy");
            var f = Path.Combine(LabMove.Local(_root, "Software/Busy"), "song.flp");
            File.WriteAllText(f, "x");
            var plan = LabMove.Make(_root, "Software/Busy", "Media");
            using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var err = LabMove.Run(_root, plan, "busy", "Busy", "test");
                if (OperatingSystem.IsWindows()) Assert.NotNull(err);
                else return;   // Linux renames under an open file: Windows is what matters
            }
            Assert.True(File.Exists(f));
            Assert.Null(LabMove.Last("busy"));
        }

        [Fact]
        public void TheDiskIsCheckedAgainAtRunTime()
        {
            Project("Software/A", "a");
            var plan = LabMove.Make(_root, "Software/A", "Media");
            Dir("Media/A");   // someone made it in the meantime
            Assert.Contains("ALREADY THERE", LabMove.Run(_root, plan, "a", "A", "test"));
            Assert.True(Directory.Exists(LabMove.Local(_root, "Software/A")));
        }

        [Fact]
        public void UndoRefusesWhenTheOldPlaceIsTaken()
        {
            Project("Software/A", "a");
            Assert.Null(LabMove.Run(_root, LabMove.Make(_root, "Software/A", "Media"), "a", "A", "t"));
            Dir("Software/A");   // something new took its old place
            Assert.NotNull(LabMove.Undo(_root, LabMove.Last("a")));
            Assert.True(Directory.Exists(LabMove.Local(_root, "Media/A")));
        }

        [Fact]
        public void DeclinedOffersAreRemembered()
        {
            Assert.False(LabMove.Declined("a", "Media"));
            LabMove.Decline("a", "Media");
            Assert.True(LabMove.Declined("A", "media"));
            Assert.False(LabMove.Declined("a", "Software"));
            LabMove.Decline(null, "x");
        }
    }
}
