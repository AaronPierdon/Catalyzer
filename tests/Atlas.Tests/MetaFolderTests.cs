using System;
using System.IO;
using System.Linq;
using Atlas.Lab;
using Xunit;

namespace Atlas.Tests
{
    /// <summary>2.21: a Lab project's own folder is "⌬ Catalyzer"; "_Catalyzer" from before still reads, and TidyMeta renames it once.</summary>
    [Collection("LabSettings")]
    public class MetaFolderTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "meta-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        public void Dispose() { try { Directory.Delete(_tmp, true); } catch { } }

        [Fact]
        public void NewProjectsGetTheMarkedFolderAndOldOnesAreTidied()
        {
            var lab = Path.Combine(_tmp, "Lab"); Directory.CreateDirectory(lab); LabV2.Ensure(lab);
            var r = LabV2.NewProject(lab, "Moss", "business", "pods");
            Assert.True(r.Ok, r.Say);
            Assert.Equal(LabV2.MarkedMeta, Path.GetFileName(r.Item.MetaDir));
            Assert.True(File.Exists(Path.Combine(r.Item.Folder, LabV2.MarkedMeta, LabV2.Marker)));

            // one from before: _Catalyzer
            var old = Path.Combine(LabV2.ProjectsDir(lab), "Business", "Old");
            Directory.CreateDirectory(old);
            var it = new LabV2.Item { Id = "old-1", Name = "Old", Type = "business", Folder = old };
            Directory.CreateDirectory(Path.Combine(old, "_Catalyzer"));
            File.Copy(Path.Combine(r.Item.Folder, LabV2.MarkedMeta, LabV2.Marker), Path.Combine(old, "_Catalyzer", LabV2.Marker));
            Assert.NotNull(LabV2.Read(old));                                   // still reads
            Assert.Equal("_Catalyzer", Path.GetFileName(LabV2.MetaDirOf(old)));
            Assert.Contains(LabV2.Scan(lab), i => i.Folder == old);

            var tidied = LabV2.TidyMeta(lab);
            Assert.Single(tidied);
            Assert.False(Directory.Exists(Path.Combine(old, "_Catalyzer")));
            Assert.Equal(LabV2.MarkedMeta, Path.GetFileName(LabV2.MetaDirOf(old)));
            Assert.NotNull(LabV2.Read(old));
            Assert.Empty(LabV2.TidyMeta(lab));                                 // once
            Assert.True(LabV2.IsMetaName("_Catalyzer")); Assert.True(LabV2.IsMetaName(LabV2.MarkedMeta)); Assert.False(LabV2.IsMetaName("Catalyzer"));
        }
    }
}
