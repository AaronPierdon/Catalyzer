using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Catalyzer.Cabinet;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>The File Cabinet (2.1.0): one .md per idea and note, locations, and Google Tasks' import rules.</summary>
    public class CabinetTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "cabinet-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private string Ideas => Path.Combine(_tmp, "The File Cabinet", "Ideas");
        private string Notes => Path.Combine(_tmp, "The File Cabinet", "Notes");
        public CabinetTests() { Directory.CreateDirectory(_tmp); }
        public void Dispose() { try { Directory.Delete(_tmp, true); } catch { } }

        [Fact]
        public void AnIdeaIsOneMdWithTheSpecsHeader()
        {
            var when = new DateTime(2026, 11, 30, 21, 5, 0);
            var p = CabinetFiles.NewIdea(Ideas, "A kcal counter: \"reads\" receipts", "Photo of a receipt → calories.", created: when);
            Assert.Equal(Path.Combine(Ideas, "A kcal counter reads receipts.md"), p);
            var text = File.ReadAllText(p);
            Assert.StartsWith("---\nschema: 1\nid: idea-20261130-2105-a-kcal-counter-reads-receipts\n", text);
            foreach (var k in new[] { "category: unsorted", "tags: []", "status: raw", "source: catalyzer", "became: " }) Assert.Contains(k, text);
            var e = CabinetFiles.Read(p);
            Assert.Equal("A kcal counter: \"reads\" receipts", e.Title);
            Assert.Equal(when, e.Created); Assert.Equal("unsorted", e.Category); Assert.Equal("raw", e.Status);
            Assert.Equal("Photo of a receipt → calories.", e.Body);
            Assert.Empty(Directory.GetFiles(Ideas, "*.part"));
            var again = CabinetFiles.NewIdea(Ideas, "A kcal counter: \"reads\" receipts", "", created: when);   // a clash never overwrites
            Assert.NotEqual(p, again); Assert.Contains("(2026-11-30 2105)", again);
            Assert.Throws<ArgumentException>(() => CabinetFiles.NewIdea(Ideas, "  ", "x"));
        }

        [Fact]
        public void ANoteIsNamedFromItsFirstLine()
        {
            var p = CabinetFiles.NewNote(Notes, "Mom's favourite colour: teal\nNot mint.");
            Assert.Equal("Mom's favourite colour teal.md", Path.GetFileName(p));
            var e = CabinetFiles.Read(p);
            Assert.Contains("Not mint.", e.Body); Assert.Equal("catalyzer", e.Source);
            Assert.Single(CabinetFiles.List(Notes));
        }

        [Theory]
        [InlineData("CON", "Untitled CON")]
        [InlineData("a/b\\\\c?", "a b c")]
        [InlineData("trailing dots...", "trailing dots")]
        [InlineData("", "Untitled")]
        public void FileNamesAreSafe(string title, string name) => Assert.Equal(name, CabinetFiles.SafeName(title));

        [Fact]
        public void ListShowsOtherFilesAndNewestFirst()
        {
            Directory.CreateDirectory(Ideas);
            File.WriteAllText(Path.Combine(Ideas, "Old idea.txt"), "from the old folder");
            File.SetLastWriteTime(Path.Combine(Ideas, "Old idea.txt"), new DateTime(2012, 1, 1));
            File.WriteAllText(Path.Combine(Ideas, "desktop.ini"), "x");
            CabinetFiles.NewIdea(Ideas, "Fresh", "");
            var list = CabinetFiles.List(Ideas);
            Assert.Equal(new[] { "Fresh", "Old idea" }, list.Select(e => e.Title));
            Assert.Equal("from the old folder", list[1].Body);
        }

        [Fact]
        public void PlacesDefaultNextToTheLabAndStoreOneDriveRelative()
        {
            var od = Path.Combine(_tmp, "OneDrive");
            var lab = Path.Combine(od, "[+] Me", "The Lab");
            Assert.Equal(Path.Combine(od, "[+] Me", "The File Cabinet", "Ideas"), Locations.Get(Locations.Place.Ideas, lab, new Dictionary<string, string>(), od));
            Assert.Equal(Path.Combine(od, "[+] Me", "The Warehouse"), Locations.Get(Locations.Place.Warehouse, lab, null, od));
            var stored = Locations.ToStored(Path.Combine(od, "Elsewhere", "Notes"), od);
            Assert.Equal("od:Elsewhere/Notes", stored);
            Assert.Equal(Path.Combine(od, "Elsewhere", "Notes"), Locations.Get(Locations.Place.Notes, lab, new Dictionary<string, string> { ["notes"] = stored }, od));
            Assert.Equal(@"D:\Lists", Locations.Get(Locations.Place.Lists, lab, new Dictionary<string, string> { ["lists"] = Locations.ToStored(@"D:\Lists", od) }, od));
            Assert.Null(Locations.Get(Locations.Place.Ideas, null, null, od));
        }

        [Fact]
        public void GoogleAnswersParse()
        {
            var lists = GoogleTasks.ParseLists("{\"items\":[{\"id\":\"L1\",\"title\":\"Ideas\"},{\"id\":\"L2\",\"title\":\"Downloads\"}]}");
            Assert.Equal(new[] { "Ideas", "Downloads" }, lists.Select(l => l.Title));
            var tasks = GoogleTasks.ParseTasks("{\"nextPageToken\":\"p2\",\"items\":[{\"id\":\"t1\",\"title\":\" Space amoeba \",\"notes\":\"eats worlds\",\"updated\":\"2026-11-30T20:00:00.000Z\",\"status\":\"needsAction\"},{\"id\":\"t2\",\"title\":\"done\",\"status\":\"completed\"},{\"id\":\"t3\",\"title\":\"gone\",\"deleted\":true}]}", out var next);
            Assert.Equal("p2", next);
            Assert.Equal("Space amoeba", tasks.Single().Title); Assert.Equal("eats worlds", tasks.Single().Notes); Assert.NotNull(tasks.Single().Updated);
            GoogleTasks.ParseTasks("{}", out var none); Assert.Null(none);
        }

        [Fact]
        public void MarkedFoldersAreNeverEntriesAndOldMarksStaySkipped()
        {
            try
            {
                foreach (var n in new[] { "[▤] Media", "[→] Unsorted", "[←] Exports", "[⏣] Archives", "[⌬] Cache", "[+] Unsorted", "[=] Archives", "_attachments", ".git" })
                    Assert.True(Marks.Skip(n), n);
                Assert.False(Marks.Skip("Software")); Assert.False(Marks.Skip("[WIP] Song"));
                Marks.Set(new Dictionary<string, string> { ["Archives"] = "[#]" }, new[] { "[⏣]" });
                Assert.Equal("[#] Archives", Marks.ArchiveFolderName);
                Assert.True(Marks.Skip("[⏣] Archives"));           // renamed mark: old folders still skipped
                Assert.False(Marks.Valid("[->]")); Assert.False(Marks.Valid("[a b]")); Assert.False(Marks.Valid("toolong!")); Assert.True(Marks.Valid("[→]"));
                Marks.Set(new Dictionary<string, string> { ["Drawer"] = "bad mark" });
                Assert.Equal("[▤]", Marks.Of(Marks.Kind.Drawer));
            }
            finally { Marks.Set(null); }
        }

        [Fact]
        public void BackUpZipsEverythingChecksItAndMovesNothing()
        {
            var when = new DateTime(2026, 12, 1, 9, 41, 0);
            var p = CabinetFiles.NewIdea(Ideas, "Solar pods", "sketch below");
            Directory.CreateDirectory(Path.Combine(Ideas, "[⌬] Attachments", "idea-x"));
            File.WriteAllBytes(Path.Combine(Ideas, "[⌬] Attachments", "idea-x", "sketch.png"), new byte[3000]);
            Assert.Equal("[⌬] Attachments", Marks.AttachmentsFolderName);
            File.WriteAllText(Path.Combine(Ideas, "half.md.part"), "skip me");
            var r = CabinetFiles.Backup(Ideas, when);
            Assert.Equal(Path.Combine(Ideas, "[⏣] Archives", "Ideas 2026-12-01 0941.zip"), r.Zip);
            Assert.Equal(2, r.Files);
            using (var z = ZipFile.OpenRead(r.Zip))
                Assert.Equal(new[] { "Solar pods.md", "[⌬] Attachments/idea-x/sketch.png" }, z.Entries.Select(e => e.FullName).OrderBy(x => x, StringComparer.Ordinal));
            Assert.True(File.Exists(p));                                        // originals stay
            var r2 = CabinetFiles.Backup(Ideas, when);                          // same minute: a new name, and the archives folder isn't zipped into itself
            Assert.EndsWith("Ideas 2026-12-01 0941 (2).zip", r2.Zip); Assert.Equal(2, r2.Files);
            Assert.Empty(Directory.GetFiles(Path.Combine(Ideas, "[⏣] Archives"), "*.part"));
            Assert.Single(CabinetFiles.List(Ideas).Where(e => e.Title == "Solar pods"));  // the archive folder is never listed as an idea
        }

        [Fact]
        public void AChosenListIsLockedInByItsId()
        {
            var lists = new[] { new GoogleTasks.TaskList { Id = "L1", Title = "Ideas 2" }, new GoogleTasks.TaskList { Id = "L2", Title = "Ideas" } };
            Assert.Equal((GoogleTasks.Link.Ok, "Ideas"), GoogleTasks.Check("L2", "Ideas", lists));
            Assert.Equal((GoogleTasks.Link.Renamed, "Ideas 2"), GoogleTasks.Check("L1", "Ideas", lists));   // a list renamed to another's name never fools it
            Assert.Equal(GoogleTasks.Link.Gone, GoogleTasks.Check("L9", "Ideas", lists).state);
        }

        [Fact]
        public async Task ImportSavesReadsBackThenCompletesAndNeverDuplicates()
        {
            var tasks = new List<GoogleTasks.GTask>
            {
                new GoogleTasks.GTask { Id = "t1", Title = "Space amoeba", Notes = "eats worlds" },
                new GoogleTasks.GTask { Id = "t2", Title = "", Notes = "" },
                new GoogleTasks.GTask { Id = "t3", Title = "Solar pods" },
            };
            var completed = new List<string>();
            var r = await GoogleTasks.Import(tasks, Ideas, true, t => { completed.Add(t.Id); return Task.CompletedTask; });
            Assert.Equal(2, r.Saved); Assert.Equal(1, r.Skipped); Assert.Equal(0, r.Failed);
            Assert.Equal(new[] { "t1", "t3" }, completed);                          // the empty one stays in Tasks
            var e = CabinetFiles.List(Ideas).Single(x => x.Title == "Space amoeba");
            Assert.Equal("google-tasks", e.Source); Assert.Equal("t1", e.Task); Assert.Equal("eats worlds", e.Body);

            // a re-run after a crash (Tasks still shows them): no duplicates, they're only marked done
            completed.Clear();
            var r2 = await GoogleTasks.Import(tasks, Ideas, true, t => { completed.Add(t.Id); return Task.CompletedTask; });
            Assert.Equal(0, r2.Saved); Assert.Equal(2, r2.AlreadyHere);
            Assert.Equal(2, CabinetFiles.List(Ideas).Count);

            // completing fails: the file is kept, the task stays open, it's reported
            var r3 = await GoogleTasks.Import(new[] { new GoogleTasks.GTask { Id = "t9", Title = "Offline one" } }, Notes, false, t => throw new Exception("no network"));
            Assert.Equal(1, r3.Failed); Assert.Single(CabinetFiles.List(Notes));
        }

        [Fact]
        public async Task NothingIsCompletedWhenTheFolderCantBeWritten()
        {
            var blocked = Path.Combine(_tmp, "blocked");
            File.WriteAllText(blocked, "a file where the folder should be");
            var completed = new List<string>();
            var r = await GoogleTasks.Import(new[] { new GoogleTasks.GTask { Id = "t1", Title = "Keep me" } }, blocked, true, t => { completed.Add(t.Id); return Task.CompletedTask; });
            Assert.Equal(1, r.Failed); Assert.Empty(completed);
        }
    }
}
