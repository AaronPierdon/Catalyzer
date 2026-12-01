using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Catalyzer.Cabinet;
using Microsoft.Extensions.AI;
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
            Assert.NotEqual(p, again); Assert.EndsWith("A kcal counter reads receipts [2026-11-30 2105].md", again);
            Assert.Throws<ArgumentException>(() => CabinetFiles.NewIdea(Ideas, "  ", "x"));
        }

        [Fact]
        public void ANoteIsNamedFromItsFirstLine()
        {
            var p = CabinetFiles.NewNote(Notes, "Mom's favourite colour: teal\nNot mint.");
            Assert.Equal("Mom's favourite colour teal.md", Path.GetFileName(p));
            var e = CabinetFiles.Read(p);
            Assert.Contains("Not mint.", e.Body); Assert.Equal("catalyzer", e.Source); Assert.Equal("unsorted", e.Category);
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
                foreach (var n in new[] { "▤ Media", "↓ Unsorted", "↑ Exports", "⧌ Backups", "⌬ Cache", "[▤] Media", "[→] Unsorted", "⧌ Backups", "[+] Unsorted", "[=] Archives", "_attachments", ".git" })
                    Assert.True(Marks.Skip(n), n);
                Assert.False(Marks.Skip("Software")); Assert.False(Marks.Skip("[WIP] Song"));
                Marks.Set(new Dictionary<string, string> { ["Backups"] = "[#]" }, new[] { "⧌" });
                Assert.Equal("[#] Backups", Marks.ArchiveFolderName);
                Assert.True(Marks.Skip("⧌ Backups"));           // renamed mark: old folders still skipped
                Assert.False(Marks.Valid("[->]")); Assert.False(Marks.Valid("[a b]")); Assert.False(Marks.Valid("toolong!")); Assert.True(Marks.Valid("↓"));
                Marks.Set(new Dictionary<string, string> { ["Drawer"] = "bad mark" });
                Assert.Equal("▤", Marks.Of(Marks.Kind.Drawer));
            }
            finally { Marks.Set(null); }
        }

        [Fact]
        public void BackUpZipsEverythingChecksItAndMovesNothing()
        {
            var when = new DateTime(2026, 12, 1, 9, 41, 0);
            var p = CabinetFiles.NewIdea(Ideas, "Solar pods", "sketch below");
            Directory.CreateDirectory(Path.Combine(Ideas, "⌬ Attachments", "idea-x"));
            File.WriteAllBytes(Path.Combine(Ideas, "⌬ Attachments", "idea-x", "sketch.png"), new byte[3000]);
            Assert.Equal("⌬ Attachments", Marks.AttachmentsFolderName);
            File.WriteAllText(Path.Combine(Ideas, "half.md.part"), "skip me");
            var r = CabinetFiles.Backup(Ideas, when);
            Assert.Equal(Path.Combine(Ideas, "⧌ Backups", "Ideas 2026-12-01 0941.zip"), r.Zip);
            Assert.Equal(2, r.Files);
            using (var z = ZipFile.OpenRead(r.Zip))
                Assert.Equal(new[] { "Solar pods.md", "⌬ Attachments/idea-x/sketch.png" }, z.Entries.Select(e => e.FullName).OrderBy(x => x, StringComparer.Ordinal));
            Assert.True(File.Exists(p));                                        // originals stay
            var r2 = CabinetFiles.Backup(Ideas, when);                          // same minute: a new name, and the archives folder isn't zipped into itself
            Assert.EndsWith("Ideas 2026-12-01 0941 (2).zip", r2.Zip); Assert.Equal(2, r2.Files);
            Assert.Empty(Directory.GetFiles(Path.Combine(Ideas, "⧌ Backups"), "*.part"));
            Assert.Single(CabinetFiles.List(Ideas), e => e.Title == "Solar pods");  // the archive folder is never listed as an idea
        }

        [Theory]
        [InlineData("Woodpecker Percussion", "Woodpecker Percussion")]
        [InlineData("Title: \"woodpecker percussion.\"", "Woodpecker Percussion")]
        [InlineData("Note: use a woodpecker -> Woodpecker Beat", "Woodpecker Beat")]
        [InlineData("the story of a bird in the forest that sings", "The Story of a")]
        [InlineData("NASA style DVD releaser", "NASA Style DVD Releaser")]
        [InlineData("walk through the forest at night", "Walk through the Forest")]
        [InlineData("into the void from above", "Into the Void from")]
        [InlineData("Supercalifragilisticexpialidocious Engine", "Supercalifragilisticexpialidoc")]
        [InlineData("  \n  ", null)]
        public void TitlesFollowTheRule(string raw, string want)
        {
            var t = Titles.Clean(raw);
            Assert.Equal(want, t);
            if (t != null) { Assert.True(t.Length <= 30); Assert.True(t.Split(' ').Length <= 4); }
        }

        [Theory]
        [InlineData("a cancerous story", "A Cancerous Story")]
        [InlineData("Why the fish evolved to land... the real story", "Why the Fish Evolved to Land... the Real Story")]
        [InlineData("Half-Life (like) Game", "Half-Life (Like) Game")]
        [InlineData("findDifferenceBetweenTwoFiles", "findDifferenceBetweenTwoFiles")]
        [InlineData("Google Proposal (For You For Free)", "Google Proposal (For You for Free)")]
        [InlineData("Why I Don_t Do Right (Answer to Peggy Lee)", "Why I Don_t Do Right (Answer to Peggy Lee)")]
        [InlineData("DVD Releaser", "DVD Releaser")]
        public void TitleCaseKeepsAaronsWords(string t, string want) => Assert.Equal(want, Titles.TitleCase(t));

        [Fact]
        public void RenameChangesOnlyTheTitleAndTheFileName()
        {
            var p = CabinetFiles.NewIdea(Ideas, "frak venus", "terraform venus by smashing it", "import");
            var before = File.ReadAllText(p);
            var np = CabinetFiles.Rename(p, Titles.TitleCase("frak venus"));
            Assert.Equal("Frak Venus.md", Path.GetFileName(np));
            var e = CabinetFiles.Read(np);
            Assert.Equal("Frak Venus", e.Title); Assert.Equal("terraform venus by smashing it", e.Body); Assert.Equal("import", e.Source);
            Assert.Equal(before.Split("\n---\n")[1], File.ReadAllText(np).Split("\n---\n")[1]);   // the body is byte for byte the same
        }

        private sealed class FakeChat : IChatClient
        {
            public string Answer; public bool Fail; public int Calls;
            public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> m, ChatOptions o = null, System.Threading.CancellationToken ct = default)
            { Calls++; if (Fail) throw new Exception("no model"); return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, Answer))); }
            public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> m, ChatOptions o = null, System.Threading.CancellationToken ct = default) => throw new NotSupportedException();
            public object GetService(Type t, object k = null) => null;
            public void Dispose() { }
        }

        [Fact]
        public async Task TheModelNamesItAndAFailureFallsBack()
        {
            var ok = await Titles.Name(new FakeChat { Answer = "  \"Last Bird Song.\"\nextra line" }, "m1", "A bird who calls every day and one day gets no reply");
            Assert.Equal(("Last Bird Song", "ai", "m1"), (ok.Title, ok.By, ok.Model));
            var off = await Titles.Name(new FakeChat { Fail = true }, "m1", "Use the sound of a woodpecker as percussion");
            Assert.Equal(("Use the Sound of", "auto"), (off.Title, off.By));
            Assert.Equal("auto", (await Titles.Name(null, "m1", "anything")).By);
        }

        [Fact]
        public async Task TasksImportGetsAShortTitleAndKeepsTheWholeText()
        {
            var long1 = "Make a song called cuz when I'm with you I kind of feel like a girl, slow and dreamy with tape hiss";
            var r = await GoogleTasks.Import(new[] { new GoogleTasks.GTask { Id = "t1", Title = long1 } }, Ideas, true, t => Task.CompletedTask, x => Task.FromResult(new Titles.Named { Title = "Dreamy Girl Song", By = "ai", Model = "m1" }));
            Assert.Equal(1, r.Saved);
            var e = CabinetFiles.List(Ideas).Single();
            Assert.Equal("Dreamy Girl Song", e.Title); Assert.Equal("ai", e.TitleBy); Assert.Equal(long1, e.Body);
            Assert.Equal("Dreamy Girl Song.md", Path.GetFileName(e.Path));
        }

        [Fact]
        public void RetitleMovesTheOldTitleIntoTheBodyRenamesAndKeepsTheId()
        {
            // a 2.1 import: the whole text in the title, nothing in the body
            var text = "Glue rocks together to make pre built cairns and cave formations to sell to aquarium shops";
            var p = CabinetFiles.NewIdea(Ideas, text, "", "google-tasks", new DateTime(2025, 3, 1, 10, 0, 0), "t7");
            var before = CabinetFiles.Read(p);
            Assert.True(CabinetFiles.NeedsTitle(before));
            var np = CabinetFiles.Retitle(p, new Titles.Named { Title = "Aquarium Rock Formations", By = "ai", Model = "m1" });
            Assert.Equal("Aquarium Rock Formations.md", Path.GetFileName(np)); Assert.False(File.Exists(p));
            var after = CabinetFiles.Read(np);
            Assert.Equal(text, after.Body); Assert.Equal(before.Id, after.Id); Assert.Equal("t7", after.Task); Assert.Equal("ai", after.TitleBy);
            Assert.False(CabinetFiles.NeedsTitle(after));
            // with notes: title text + notes both kept, once
            var p2 = CabinetFiles.NewIdea(Ideas, "Box fan filter patent", "Insert a home AC filter", "google-tasks", null, "t8");
            var np2 = CabinetFiles.Retitle(p2, new Titles.Named { Title = "Filter Box Fan", By = "auto" });
            Assert.Equal("Box fan filter patent\n\nInsert a home AC filter", CabinetFiles.Read(np2).Body);
            var np3 = CabinetFiles.Retitle(np2, new Titles.Named { Title = "Box Fan Air Filter", By = "ai", Model = "m1" });   // a stand-in retitled later: no duplicated text
            Assert.Equal("Box fan filter patent\n\nInsert a home AC filter", CabinetFiles.Read(np3).Body);
            // only the capitals change: renamed straight, no date added
            var p5 = CabinetFiles.NewIdea(Ideas, "glass onion", "", "google-tasks", new DateTime(2022, 11, 22, 8, 46, 0), "t9");
            var np5 = CabinetFiles.Retitle(p5, new Titles.Named { Title = "Glass Onion", By = "ai", Model = "m1" });
            Assert.Equal("Glass Onion.md", Path.GetFileName(np5));
            Assert.Contains("Glass Onion.md", Directory.GetFiles(Ideas).Select(Path.GetFileName));
            // imports from Aaron's own files keep their titles
            var p4 = CabinetFiles.NewIdea(Ideas, "Planet Creature", "a creature the size of a planet", "import");
            Assert.False(CabinetFiles.NeedsTitle(CabinetFiles.Read(p4)));
            Assert.Empty(Directory.GetFiles(Ideas, "*.part"));
        }

        [Fact]
        public void MovingANoteToIdeasTakesItsAttachmentsAndBack()
        {
            var n = CabinetFiles.NewNote(Notes, "Floating rock\nlike Avatar, in a terrarium", "google-tasks", new DateTime(2025, 5, 1, 9, 30, 0), "t1", new Titles.Named { Title = "Floating Rock", By = "ai", Model = "m1" });
            var id = CabinetFiles.Read(n).Id;
            var att = Path.Combine(Notes, Marks.AttachmentsFolderName, id); Directory.CreateDirectory(att);
            File.WriteAllBytes(Path.Combine(att, "sketch.png"), new byte[2000]);
            File.AppendAllText(n, "\n![sketch](<" + Marks.AttachmentsFolderName + "/" + id + "/sketch.png>)\n");
            var ip = CabinetFiles.MoveTo(n, Ideas, true);
            Assert.False(File.Exists(n)); Assert.False(Directory.Exists(att));
            var e = CabinetFiles.Read(ip);
            Assert.StartsWith("idea-", e.Id); Assert.Equal("Floating Rock", e.Title); Assert.Equal("t1", e.Task); Assert.Equal("raw", e.Status);
            Assert.Contains("was: " + id, File.ReadAllText(ip));
            var moved = Path.Combine(Ideas, Marks.AttachmentsFolderName, e.Id, "sketch.png");
            Assert.True(File.Exists(moved)); Assert.Equal(2000, new FileInfo(moved).Length);
            Assert.Contains(Marks.AttachmentsFolderName + "/" + e.Id + "/sketch.png", e.Body);
            Assert.Contains("like Avatar, in a terrarium", e.Body);
            var back = CabinetFiles.MoveTo(ip, Notes, false);                      // and back again
            var b = CabinetFiles.Read(back);
            Assert.Equal(id, b.Id); Assert.True(File.Exists(Path.Combine(Notes, Marks.AttachmentsFolderName, id, "sketch.png")));
            Assert.Empty(Directory.GetFiles(Ideas, "*.md")); Assert.Empty(Directory.GetFiles(Notes, "*.part"));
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
            var e = CabinetFiles.List(Ideas).Single(x => x.Task == "t1");   // no AI here: a stand-in title, the whole text in the body
            Assert.Equal("google-tasks", e.Source); Assert.Equal("Space Amoeba", e.Title); Assert.Equal("auto", e.TitleBy); Assert.Equal("Space amoeba\n\neats worlds", e.Body);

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
