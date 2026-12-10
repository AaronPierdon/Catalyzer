using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Catalyzer.Lab;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>The Remote Inbox (2026-12-09), with a local bare repo standing in for GitHub: a project started remotely
    /// arrives as remote/&lt;name&gt;, ADD claims it atomically, makes it a Lab project with its history in OneDrive and
    /// clears the branch; a second PC can't claim it too; DISCARD keeps 30 days and can be undone.</summary>
    [Collection("LabSettings")]
    public class RemoteInboxTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "inbox-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private string Url => Path.Combine(_tmp, "github", "atlas-remote-inbox.git");
        private string Lab => Path.Combine(_tmp, "OneDrive", "The Lab");
        private string Src => Path.Combine(_tmp, "repos");

        public RemoteInboxTests()
        {
            Directory.CreateDirectory(Lab); Directory.CreateDirectory(Src); LabV2.Ensure(Lab);
            Directory.CreateDirectory(Url); TestGit.Run(Url, "init -q --bare -b main");
            RemoteInbox.CacheOverride = Path.Combine(_tmp, "cache.git");
            // the rulebook on main, as Ensure would make it
            var m = Path.Combine(_tmp, "setup"); Directory.CreateDirectory(m);
            TestGit.Run(m, "init -q -b main"); File.WriteAllText(Path.Combine(m, "CLAUDE.md"), RemoteInbox.Rulebook);
            TestGit.Run(m, "add -A"); TestGit.Run(m, "commit -q -m rules"); TestGit.Run(m, "push -q \"" + Url + "\" main");
        }

        public void Dispose()
        {
            RemoteInbox.CacheOverride = null;
            try { foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(_tmp, true); } catch { }
        }

        /// <summary>What a cloud Claude session does: an orphan branch remote/&lt;key&gt; with catalyzer.json, pushed.</summary>
        private void StartRemotely(string key, string name, string category = "software", string group = null)
        {
            var w = Path.Combine(_tmp, "phone-" + key); Directory.CreateDirectory(w);
            TestGit.Run(w, "init -q -b remote/" + key);
            File.WriteAllText(Path.Combine(w, "catalyzer.json"), "{ \"name\": \"" + name + "\", \"category\": \"" + category + "\", \"description\": \"made on the phone\"" + (group != null ? ", \"group\": \"" + group + "\"" : "") + " }");
            File.WriteAllText(Path.Combine(w, "app.cs"), "// v1\n");
            TestGit.Run(w, "add -A"); TestGit.Run(w, "commit -q -m start");
            File.AppendAllText(Path.Combine(w, "app.cs"), "// v2\n");
            TestGit.Run(w, "commit -q -am more");
            TestGit.Run(w, "push -q \"" + Url + "\" remote/" + key);
        }

        private RemoteInbox.AddPlan Plan(RemoteInbox.Entry e, string name = null) => new RemoteInbox.AddPlan { Name = name ?? RemoteInbox.SuggestName(e.Title), Category = e.Category, Description = e.Description };

        [Fact]
        public async Task ARemoteProjectShowsUpWithItsManifest()
        {
            StartRemotely("meal-planner", "Meal Planner");
            var all = await RemoteInbox.Look(Url);
            var e = Assert.Single(all);                                          // main isn't an entry
            Assert.Equal(RemoteInbox.Kind.New, e.Kind);
            Assert.Equal("meal-planner", e.Key); Assert.Equal("Meal Planner", e.Title);
            Assert.Equal("software", e.Category); Assert.Equal("made on the phone", e.Description);
            Assert.NotNull(e.When);
        }

        [Fact]
        public async Task AddMakesALabProjectWithItsHistoryAndClearsTheInbox()
        {
            StartRemotely("meal-planner", "Meal Planner");
            var e = (await RemoteInbox.Look(Url)).Single();
            var r = await RemoteInbox.Add(Url, e, Plan(e), Lab, Src, null, null);
            Assert.True(r.Ok, r.Say);
            var dir = Path.Combine(Src, "MealPlanner");
            Assert.Equal("main", TestGit.Run(dir, "rev-parse --abbrev-ref HEAD").Trim());
            Assert.Equal("2", TestGit.Run(dir, "rev-list --count HEAD").Trim());                  // the whole history came
            Assert.DoesNotContain("origin", TestGit.Run(dir, "remote"));                          // no link back to the inbox
            Assert.True(File.Exists(r.Item.Bundle));                                                // OneDrive has its history
            Assert.Equal(Path.Combine(LabV2.ProjectsDir(Lab), "Software", "MealPlanner"), r.Item.Folder);
            Assert.Equal("MealPlanner", RemoteInbox.SuggestName("meal planner!"));
            Assert.Empty(await RemoteInbox.Heads(Url));                                             // nothing left but main
        }

        [Fact]
        public async Task TwoPCsNeverBothAddIt()
        {
            StartRemotely("meal-planner", "Meal Planner");
            var pc1 = (await RemoteInbox.Look(Url)).Single();
            var pc2 = (await RemoteInbox.Look(Url)).Single();
            Assert.True((await RemoteInbox.Claim(Url, pc1)).ok);
            Assert.False((await RemoteInbox.Claim(Url, pc2)).ok);                                  // already taken
            var r = await RemoteInbox.Add(Url, pc2, Plan(pc2), Lab, Src, null, null);
            Assert.False(r.Ok);
            Assert.False(Directory.Exists(Path.Combine(Src, "MealPlanner")));
        }

        [Fact]
        public async Task NameClashesStopBeforeAnythingHappens()
        {
            StartRemotely("moss", "Moss");
            Directory.CreateDirectory(Path.Combine(Src, "Moss"));
            var e = (await RemoteInbox.Look(Url)).Single();
            var r = await RemoteInbox.Add(Url, e, Plan(e), Lab, Src, null, null);
            Assert.False(r.Ok);
            Assert.Equal(RemoteInbox.Kind.New, (await RemoteInbox.Heads(Url)).Single().Kind);       // not even claimed
        }

        [Fact]
        public async Task DiscardKeepsItThirtyDaysAndCanBeUndone()
        {
            StartRemotely("bad-idea", "Bad Idea");
            var e = (await RemoteInbox.Look(Url)).Single();
            Assert.True((await RemoteInbox.Discard(Url, e, new DateTime(2026, 12, 1))).ok);
            var d = (await RemoteInbox.Heads(Url)).Single();
            Assert.Equal(RemoteInbox.Kind.Discarded, d.Kind); Assert.Equal("bad-idea", d.Key); Assert.Equal(new DateTime(2026, 12, 1), d.DiscardedOn);
            Assert.Empty(await RemoteInbox.PruneDiscarded(Url, new[] { d }, new DateTime(2026, 12, 20)));   // still within 30 days
            Assert.True((await RemoteInbox.Undo(Url, d)).ok);
            Assert.Equal(RemoteInbox.Kind.New, (await RemoteInbox.Heads(Url)).Single().Kind);
            var again = (await RemoteInbox.Look(Url)).Single();
            Assert.True((await RemoteInbox.Discard(Url, again, new DateTime(2026, 11, 1))).ok);
            var old = (await RemoteInbox.Heads(Url)).Single();
            Assert.Single(await RemoteInbox.PruneDiscarded(Url, new[] { old }, new DateTime(2026, 12, 10)));
            Assert.Empty(await RemoteInbox.Heads(Url));
        }

        [Fact]
        public async Task ACategoryAndGroupFromTheDialogAreUsed()
        {
            StartRemotely("drum-kit", "Drum Kit", "music");
            var g = LabGroups.Create(Lab, "Studio").Group;
            var e = (await RemoteInbox.Look(Url)).Single();
            Assert.Equal("music", e.Category);
            var p = Plan(e); p.Group = g.Id;
            var r = await RemoteInbox.Add(Url, e, p, Lab, Src, null, null);
            Assert.True(r.Ok, r.Say);
            Assert.Equal(Path.Combine(LabV2.ProjectsDir(Lab), "Music", "DrumKit"), r.Item.Folder);
            Assert.Equal(g.Id, LabV2.Read(r.Item.Folder).Group);
        }
    }
}
