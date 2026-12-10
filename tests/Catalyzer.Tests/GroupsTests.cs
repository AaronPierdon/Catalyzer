using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Catalyzer.Lab;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>Groups (2026-12-09): a folder with its own notes and roadmap; projects hold the group's id; removing
    /// always zips and checks first, never touches GitHub, and keeps 5 years / 5 GB of removed backups.</summary>
    [Collection("LabSettings")]
    public class GroupsTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "groups-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private string Lab => Path.Combine(_tmp, "The Lab");
        public GroupsTests() { Directory.CreateDirectory(Lab); LabV2.Ensure(Lab); }
        public void Dispose() { try { Directory.Delete(_tmp, true); } catch { } }

        private LabV2.Item Project(string name, string type = "music", string group = null)
        {
            var r = LabV2.NewProject(Lab, name, type, "", null, group);
            Assert.True(r.Ok, r.Say);
            return r.Item;
        }

        [Fact]
        public void AGroupIsAFolderWithItsOwnNotesAndRoadmap()
        {
            var r = LabGroups.Create(Lab, "MAWP", "the player everywhere");
            Assert.True(r.Ok, r.Say);
            Assert.StartsWith(Path.Combine(LabV2.ProjectsDir(Lab), "▤ Groups"), r.Group.Folder);
            Assert.True(File.Exists(r.Group.Roadmap)); Assert.True(File.Exists(r.Group.Notes));
            var g = Assert.Single(LabGroups.List(Lab));
            Assert.Equal("MAWP", g.Name); Assert.Equal(r.Group.Id, g.Id);
            Assert.False(LabGroups.Create(Lab, "mawp").Ok);                    // no two groups with one name
            Assert.Empty(LabV2.Scan(Lab));                                    // a group folder is never a project
            LabV2.Ensure(Lab);
            Assert.False(Directory.Exists(Path.Combine(LabV2.ScrappedDir(Lab), "▤ Groups")));   // nor a category
        }

        [Fact]
        public void ProjectsKeepTheGroupsIdSoRenamingTouchesNoProject()
        {
            var g = LabGroups.Create(Lab, "MAWP").Group;
            var a = Project("Shield Player", "software", g.Id);
            var b = Project("Phone Player", "music");
            LabGroups.SetGroup(b, g.Id);
            var markerBefore = File.ReadAllText(a.MarkerPath);
            Assert.True(LabGroups.Rename(g, "MAWP Everywhere").Ok);
            Assert.Equal(markerBefore, File.ReadAllText(a.MarkerPath));
            Assert.Equal("MAWP Everywhere", LabGroups.List(Lab).Single().Name);
            Assert.Equal(new[] { "Phone Player", "Shield Player" }, LabGroups.Members(Lab, g.Id).Select(m => m.Name).OrderBy(x => x));
            LabGroups.SetGroup(b, null);
            Assert.Single(LabGroups.Members(Lab, g.Id));
        }

        [Fact]
        public void AnEmptyGroupGoesWithoutABackup()
        {
            var g = LabGroups.Create(Lab, "Oops").Group;
            Assert.True(LabGroups.IsEmpty(Lab, g));
            var r = LabGroups.Remove(Lab, g, false);
            Assert.True(r.Ok, r.Say);
            Assert.Empty(r.Zips);
            Assert.False(Directory.Exists(g.Folder));
        }

        [Fact]
        public void RemovingAGroupKeepsItsProjectsAndBacksUpItsNotes()
        {
            var g = LabGroups.Create(Lab, "MAWP").Group;
            File.AppendAllText(g.Notes, "every speaker in the apartment in sync\n");
            var a = Project("Shield Player", "music", g.Id);
            Assert.False(LabGroups.IsEmpty(Lab, g));
            var r = LabGroups.Remove(Lab, g, false);
            Assert.True(r.Ok, r.Say);
            Assert.False(Directory.Exists(g.Folder));
            Assert.True(Directory.Exists(a.Folder));                           // the project stays...
            Assert.Null(LabV2.Read(a.Folder).Group);                           // ...out of the group
            var zip = Assert.Single(r.Zips);
            using var z = ZipFile.OpenRead(zip);
            Assert.Contains(z.Entries, e => e.FullName == "NOTES.md");
            using var sr = new StreamReader(z.GetEntry("NOTES.md").Open());
            Assert.Contains("in sync", sr.ReadToEnd());
        }

        [Fact]
        public void RemovingAGroupAndItsProjectsZipsEachProjectFirst()
        {
            var g = LabGroups.Create(Lab, "Moss").Group;
            var a = Project("Pods", "music", g.Id);
            var b = Project("Cups", "art", g.Id);
            var other = Project("Elsewhere", "art");
            File.WriteAllText(Path.Combine(a.Folder, "big.bin"), new string('x', 50_000));
            var r = LabGroups.Remove(Lab, g, true);
            Assert.True(r.Ok, r.Say);
            Assert.False(Directory.Exists(a.Folder)); Assert.False(Directory.Exists(b.Folder));
            Assert.True(Directory.Exists(other.Folder));
            Assert.Equal(3, r.Zips.Count);                                     // two projects + the group
            Assert.All(r.Zips, f => Assert.StartsWith(LabGroups.RemovedDir(Lab), f));
            using var z = ZipFile.OpenRead(r.Zips.First(f => f.Contains("project-Pods")));
            Assert.Equal(50_000, z.GetEntry("big.bin").Length);
        }

        [Fact]
        public void RemovedBackupsKeepFiveYearsAndFiveGigabytes()
        {
            var dir = LabGroups.RemovedDir(Lab); Directory.CreateDirectory(dir);
            string Z(string n, int ageDays, int bytes) { var f = Path.Combine(dir, n); File.WriteAllBytes(f, new byte[bytes]); File.SetLastWriteTime(f, DateTime.Now.AddDays(-ageDays)); return f; }
            var ancient = Z("removed-group-a.zip", 365 * 6, 10);
            var old = Z("removed-group-b.zip", 400, 600);
            var mid = Z("removed-group-c.zip", 20, 600);
            var fresh = Z("removed-group-d.zip", 1, 600);
            var mine = Z("not-ours.zip", 365 * 9, 10);
            var keep = LabGroups.KeepBytes;
            try
            {
                LabGroups.KeepBytes = 1300;                                    // room for two of the three
                var gone = LabGroups.Prune(dir);
                Assert.Contains("removed-group-a.zip", gone);                 // too old
                Assert.Contains("removed-group-b.zip", gone);                 // over the size: the oldest goes
                Assert.True(File.Exists(mid)); Assert.True(File.Exists(fresh));
                Assert.True(File.Exists(mine));                               // never anything that isn't a removed-*.zip
            }
            finally { LabGroups.KeepBytes = keep; }
        }
    }
}
