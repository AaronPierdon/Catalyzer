using System;
using System.IO;
using System.Linq;
using Catalyzer.Atlas;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>Atlas, the front end to Me: find anything, storage health, possible duplicates (2026-12-06).</summary>
    public class AtlasTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "atlas-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        public AtlasTests() { Directory.CreateDirectory(_tmp); }
        public void Dispose() { try { Directory.Delete(_tmp, true); } catch { } }

        private string W(string rel, string text) { var p = Path.Combine(_tmp, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text); return p; }
        private string B(string rel, byte[] bytes) { var p = Path.Combine(_tmp, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, bytes); return p; }
        private AtlasHome H(string name, string group, string rel, bool namesOnly = false) => new AtlasHome { Name = name, Group = group, Path = Path.Combine(_tmp, rel), NamesOnly = namesOnly };

        [Fact]
        public void ScanSkipsBuildOutputAndGit()
        {
            W("Code/App/src/a.cs", "x"); W("Code/App/bin/Debug/a.dll", "x"); W("Code/App/.git/config", "x"); W("Code/App/obj/x.json", "x");
            var files = AtlasIndex.Scan(new[] { H("CODE", "CODIFIER", "Code", namesOnly: true) });
            Assert.Equal(new[] { "a.cs" }, files.Select(f => f.Name));
            Assert.All(files, f => Assert.True(f.NamesOnly));
        }

        [Fact]
        public void FindMatchesNamesFirstThenTextInsideNotes()
        {
            W("Notes/Cairn trip.md", "# Cairn trip\nstacked stones by the river");
            W("Notes/Garden.md", "# Garden\nbuild a cairn near the ferns\nmore");
            W("Notes/Other.md", "nothing here");
            W("Warehouse/Images/cairn.jpg", "jpg");
            W("Code/repo/cairn.md", "cairn in code");   // names-only home: its text is never read
            var files = AtlasIndex.Scan(new[] { H("NOTES", "CODEX", "Notes"), H("THE WAREHOUSE", "WAREHOUSE", "Warehouse"), H("CODE", "CODIFIER", "Code", namesOnly: true) });
            var hits = AtlasIndex.Find(files, "cairn");
            Assert.Equal(new[] { "Cairn trip.md", "cairn.jpg", "cairn.md", "Garden.md" }.OrderBy(x => x), hits.Select(h => h.File.Name).OrderBy(x => x));
            Assert.True(hits.Take(3).All(h => h.InName));                     // names first
            var garden = hits.Single(h => h.File.Name == "Garden.md");
            Assert.False(garden.InName);
            Assert.Equal("build a cairn near the ferns", garden.Snippet);
            Assert.Empty(AtlasIndex.Find(files, "cairn ferns zebra"));         // every word must match
            Assert.Single(AtlasIndex.Find(files, "CAIRN FERNS"));             // case-blind, across name + text
        }

        [Fact]
        public void CloudOnlyFilesAreNeverRead()
        {
            var p = W("Notes/Cloud.md", "secret cairn");
            var files = AtlasIndex.Scan(new[] { H("NOTES", "CODEX", "Notes") });
            files.Single().CloudOnly = true;                                  // as OneDrive reports a file it hasn't downloaded
            Assert.Empty(AtlasIndex.Find(files, "secret"));
            Assert.Empty(AtlasIndex.Duplicates(files, minSize: 1));
            Assert.True(AtlasIndex.IsCloudOnly((FileAttributes)0x400000));
            Assert.True(AtlasIndex.IsCloudOnly(FileAttributes.Offline));
            Assert.False(AtlasIndex.IsCloudOnly(FileAttributes.Archive));
        }

        [Fact]
        public void HealthCountsSizesCloudAndBackups()
        {
            W("Notes/a.md", "12345"); W("Notes/b.md", "123");
            B("Notes/⧌ Backups/Notes 2026-12-01.zip", new byte[10]);
            var files = AtlasIndex.Scan(new[] { H("NOTES", "CODEX", "Notes"), H("MISSING", "CODEX", "Nope") });
            files.First(f => f.Name == "b.md").CloudOnly = true;
            var h = AtlasIndex.Health(files, new[] { H("NOTES", "CODEX", "Notes"), H("MISSING", "CODEX", "Nope") });
            var notes = h.Single(x => x.Name == "NOTES");
            Assert.True(notes.Exists);
            Assert.Equal(3, notes.Files); Assert.Equal(18, notes.Bytes);
            Assert.Equal(1, notes.CloudFiles); Assert.Equal(3, notes.CloudBytes); Assert.Equal(15, notes.LocalBytes);
            Assert.NotNull(notes.LastBackup);
            Assert.False(h.Single(x => x.Name == "MISSING").Exists);
        }

        [Fact]
        public void DuplicatesNeedTheSameContentNotJustTheSameSize()
        {
            var a = new byte[200_000]; new Random(1).NextBytes(a);
            var c = (byte[])a.Clone(); c[150_000] ^= 0xFF;                      // same size, different tail
            B("Warehouse/Music/song.flac", a); B("Warehouse/Old/song copy.flac", a); B("Warehouse/Music/other.flac", c);
            B("Lab/P/_Catalyzer/P.bundle", a);                                // history files are copies on purpose
            var files = AtlasIndex.Scan(new[] { H("THE WAREHOUSE", "WAREHOUSE", "Warehouse"), H("THE LAB", "CATALYZER", "Lab") });
            var d = AtlasIndex.Duplicates(files, minSize: 1000);
            var g = Assert.Single(d);
            Assert.Equal(new[] { "song copy.flac", "song.flac" }, g.Files.Select(f => f.Name).OrderBy(x => x));
            Assert.Equal(200_000, g.Wasted);
        }

        [Fact]
        public void SnippetsAreShortAndCentred()
        {
            var line = new string('a', 300) + " cairn " + new string('b', 300);
            var s = AtlasIndex.Snippet("x\n" + line + "\ny", "cairn");
            Assert.Contains("cairn", s);
            Assert.True(s.Length <= 145);
            Assert.StartsWith("…", s);
            Assert.Equal("1.5 KB", AtlasIndex.Size(1536));
        }
    }
}
