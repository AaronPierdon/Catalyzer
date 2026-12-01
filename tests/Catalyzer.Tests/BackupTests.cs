using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Catalyzer.Cabinet;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>Scheduled backups (2.6.0): the rotation keeps what Aaron asked for, and nothing else is ever touched.</summary>
    public class BackupTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "backups-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        public BackupTests() { Directory.CreateDirectory(_tmp); }
        public void Dispose() { try { Directory.Delete(_tmp, true); } catch { } }

        private static List<Rotation.Copy> Weekly(DateTime from, DateTime to)
        {
            var l = new List<Rotation.Copy>();
            for (var d = from; d <= to; d = d.AddDays(7)) l.Add(new Rotation.Copy { Path = d.ToString("s"), When = d, Bytes = 10 << 20 });
            return l;
        }

        [Fact]
        public void TheRotationKeepsWeeksThenMonthsThenEveryYearForever()
        {
            var now = new DateTime(2026, 12, 1, 12, 0, 0);
            var copies = Weekly(new DateTime(2021, 1, 4, 9, 0, 0), now);       // six years of weekly copies
            var p = new Rotation.Policy { Make = Rotation.Every.Week, Weeks = 12, Months = 36 };
            var r = Rotation.Plan(copies, p, now);
            Assert.Equal(copies.Count, r.Keep.Count + r.Remove.Count);
            foreach (var y in copies.GroupBy(c => c.When.Year))                // the first and last of every year stay
            {
                Assert.Contains(r.Keep, k => k.copy == y.First());
                Assert.Contains(r.Keep, k => k.copy == y.Last());
            }
            Assert.Equal(copies.Last(), r.Keep.First().copy);                    // the newest stays
            // one per month for the last 36 months, and no month there is missing
            var since = new DateTime(2024, 1, 1);
            Assert.Equal(copies.Where(c => c.When >= since).Select(c => c.When.ToString("yyyy-MM")).Distinct().Count(), r.Keep.Where(k => k.copy.When >= since).Select(k => k.copy.When.ToString("yyyy-MM")).Distinct().Count());
            // the last 12 weeks are all there
            Assert.True(r.Keep.Count(k => k.copy.When >= now.AddDays(-84)) >= 12);
            // 2021 and 2022 keep only their yearlies
            Assert.Equal(2, r.Keep.Count(k => k.copy.When.Year == 2021));
            Assert.Equal(2, r.Keep.Count(k => k.copy.When.Year == 2022));
            Assert.All(r.Keep.Where(k => k.copy.When.Year <= 2022), k => Assert.StartsWith("yearly", k.why));
        }

        [Fact]
        public void TheSpaceLimitDropsDailiesThenWeekliesButNeverAYearly()
        {
            var now = new DateTime(2026, 12, 1);
            var copies = new List<Rotation.Copy>();
            for (int i = 0; i < 30; i++) copies.Add(new Rotation.Copy { Path = "d" + i, When = now.AddDays(-i), Bytes = 100L << 20 });
            copies.Add(new Rotation.Copy { Path = "jan", When = new DateTime(2026, 1, 2), Bytes = 100L << 20 });
            var p = new Rotation.Policy { Make = Rotation.Every.Day, Days = 14, Weeks = 8, Months = 24, CapMb = 500 };
            var r = Rotation.Plan(copies, p, now);
            Assert.True(r.KeepBytes <= 500L << 20 || r.Keep.All(k => k.why.StartsWith("yearly") || k.why == "newest"));
            Assert.Contains(r.Keep, k => k.copy.Path == "jan");                  // the year's first copy
            Assert.Contains(r.Keep, k => k.copy.Path == "d0");                   // the newest
        }

        [Fact]
        public void ACopyIsDueOncePerPeriodAndAlwaysInANewYear()
        {
            var p = new Rotation.Policy { Make = Rotation.Every.Week };
            var mon = new DateTime(2026, 11, 30, 10, 0, 0);
            var one = new[] { new Rotation.Copy { When = mon } };
            Assert.True(Rotation.Due(new Rotation.Copy[0], p, mon));
            Assert.False(Rotation.Due(one, p, mon.AddDays(3)));
            Assert.True(Rotation.Due(one, p, mon.AddDays(7)));
            var dec = new[] { new Rotation.Copy { When = new DateTime(2026, 12, 30) } };
            Assert.True(Rotation.Due(dec, new Rotation.Policy { Make = Rotation.Every.Month }, new DateTime(2027, 1, 1, 0, 5, 0)));
            Assert.False(Rotation.Due(one, new Rotation.Policy { On = false }, mon.AddYears(1)));
            Assert.Contains("forever", p.Say());
        }

        private Backups.Source Writing(string name)
        {
            var f = Path.Combine(_tmp, name); Directory.CreateDirectory(f);
            return new Backups.Source { Kind = "writing", Name = name, What = f, Into = Path.Combine(f, Marks.ArchiveFolderName), Base = name };
        }

        [Fact]
        public void UnchangedGetsNoNewCopyExceptTheFirstOfAYear()
        {
            var s = Writing("Ideas");
            File.WriteAllText(Path.Combine(s.What, "One.md"), "one");
            var p = new Rotation.Policy { Make = Rotation.Every.Week, Weeks = 12 };
            var w1 = new DateTime(2026, 12, 21, 9, 0, 0);
            Assert.True(Backups.RunDue(s, p, w1).Made);
            Assert.Equal("not due", Backups.RunDue(s, p, w1.AddDays(1)).Say);
            Assert.Equal("unchanged since the last copy", Backups.RunDue(s, p, w1.AddDays(7)).Say);
            Assert.True(Backups.RunDue(s, p, new DateTime(2027, 1, 1, 9, 0, 0)).Made);   // a new year: made even unchanged
            File.WriteAllText(Path.Combine(s.What, "Two.md"), "two");
            Assert.True(Backups.RunDue(s, p, new DateTime(2027, 1, 8, 9, 0, 0)).Made);
            Assert.Equal(3, Backups.Copies(s).Count);
            Assert.Empty(Directory.GetFiles(s.Into, "*.part"));
        }

        [Fact]
        public void AnEmptyFolderGetsNoZip()
        {
            var s = Writing("Lists");
            var o = Backups.RunDue(s, new Rotation.Policy(), new DateTime(2026, 12, 1));
            Assert.False(o.Made); Assert.Equal("empty: nothing to back up", o.Say);
            Assert.False(Directory.Exists(s.Into));
        }

        [Fact]
        public void CleanUpRemovesOnlyItsOwnCopiesAndOnlyWhenAsked()
        {
            var s = Writing("Notes");
            Directory.CreateDirectory(s.Into);
            var p = new Rotation.Policy { Weeks = 2, Months = 0 };
            var now = new DateTime(2026, 12, 1);
            foreach (var d in new[] { now.AddDays(-60), now.AddDays(-50), now.AddDays(-40), now.AddDays(-3) })
                File.WriteAllText(Path.Combine(s.Into, "Notes " + d.ToString("yyyy-MM-dd HHmm") + ".zip"), "x");
            File.WriteAllText(Path.Combine(s.Into, "My own zip.zip"), "mine");
            var preview = Backups.CleanUp(s, p, now, false);
            Assert.NotEmpty(preview.Remove);
            Assert.Equal(5, Directory.GetFiles(s.Into).Length);                   // preview: nothing removed
            var done = Backups.CleanUp(s, p, now, true);
            var left = Directory.GetFiles(s.Into).Select(Path.GetFileName).ToList();
            Assert.Contains("My own zip.zip", left);                              // never someone else's file
            Assert.Equal(done.Keep.Count + 1, left.Count);
            Assert.DoesNotContain(done.Remove, c => File.Exists(c.Path));
        }

        [Fact]
        public void ProjectsLeaveOutBigFilesAndSkipWhatsTooBig()
        {
            var proj = Path.Combine(_tmp, "Proj"); Directory.CreateDirectory(Path.Combine(proj, "_Catalyzer", "monthly"));
            File.WriteAllText(Path.Combine(proj, "README.md"), "hi");
            File.WriteAllBytes(Path.Combine(proj, "big.wav"), new byte[3000]);
            File.WriteAllText(Path.Combine(proj, "_Catalyzer", "monthly", "old.bundle"), "skip me");
            var s = new Backups.Source { Kind = "projects", Name = "Proj", What = proj, Into = Path.Combine(proj, "_Catalyzer", Marks.ArchiveFolderName), Base = "Proj project", MaxFileBytes = 1000,
                SkipDir = d => Path.GetFileName(d) == "monthly" };
            var o = Backups.Zip(s, new DateTime(2026, 12, 1, 13, 0, 0));
            Assert.True(o.Made); Assert.Equal(1, o.Files); Assert.Single(o.LeftOut);
            var again = Backups.Zip(s, new DateTime(2026, 12, 1, 13, 0, 0));        // its own backups folder is never zipped in
            Assert.Equal(1, again.Files);
            s.MaxFileBytes = 0; s.MaxTotalBytes = 100;
            var big = Backups.Zip(s, new DateTime(2026, 12, 2));
            Assert.False(big.Made); Assert.StartsWith("too big", big.Say);
        }
    }
}
