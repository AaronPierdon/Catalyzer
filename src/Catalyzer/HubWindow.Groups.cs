using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Catalyzer.Lab;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// Group repos on the board (ROADMAP R29-R33): groups are cards (found in &lt;Lab&gt;/&lt;Type&gt;/*), their members are listed
    /// on the GROUP chip; group sync runs at start, every 10 minutes, and when Bitwig closes; the Lab repo is kept
    /// current; REMOVE shows one summary and runs it.
    /// </summary>
    public sealed partial class HubWindow
    {
        private readonly Dictionary<string, GroupRepo.SyncResult> _groupSync = new Dictionary<string, GroupRepo.SyncResult>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _groupBusy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private DispatcherTimer _groupTimer, _bitwigTimer, _labRepoSoon;
        private bool _bitwigWasOpen, _groupsStarted;

        /// <summary>The board's source for groups: every &lt;Lab&gt;/&lt;Type&gt;/&lt;group&gt; with a catalyzer.json naming a group kind.</summary>
        private sealed class LabGroupSource : IProjectSource
        {
            public string Name => "lab";
            public IEnumerable<string> Folders()
            {
                var local = LabNow.Local();
                if (local == null || !Directory.Exists(local)) yield break;
                foreach (var t in LabTypes.All)
                {
                    var c = Path.Combine(local, t.Label);
                    if (!Directory.Exists(c)) continue;
                    string[] dirs; try { dirs = Directory.GetDirectories(c); } catch { continue; }
                    foreach (var d in dirs)
                    {
                        var n = Path.GetFileName(d);
                        if (n.StartsWith("_") || n.StartsWith(".") || n.StartsWith(LabTypes.RetirePrefix, StringComparison.OrdinalIgnoreCase)) continue;
                        if (File.Exists(Path.Combine(d, ".git")) && LabManifest.Read(GroupRepo.ReadExtra(d)).Group != null) yield return d;
                    }
                }
            }
        }

        private void InitGroups()
        {
            PluginHost.I?.AddSource(new LabGroupSource());
            PluginHost.I?.AddBadge(new ProjectBadge
            {
                Id = "group", Order = -19,
                AppliesTo = p => FactsOf(p).Group != null,
                State = GroupBadge,
                Menu = GroupEntries,
            });
            if (Prefs.Offline) return;
            _board.Changed += () =>
            {
                if (!_groupsStarted) { _groupsStarted = true; if (LabSettings.Current.SyncAtStart) Dispatcher.BeginInvoke(new Action(() => _ = SyncGroups("start", null)), DispatcherPriority.Background); }
                LabRepoSoon();
            };
            _groupTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
            _groupTimer.Tick += (s, e) => _ = SyncGroups("timer", null);
            ApplySyncSettings();
            _bitwigTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _bitwigTimer.Tick += (s, e) =>
            {
                bool open;
                if (LabSettings.Current.SyncApps.Count == 0) { _bitwigWasOpen = false; return; }
                try { open = Process.GetProcesses().Any(x => { try { return LabSettings.Current.ClosingTriggers(x.ProcessName); } catch { return false; } }); }
                catch { return; }
                if (_bitwigWasOpen && !open)
                {
                    Log.Write("a sync app closed (" + string.Join(", ", LabSettings.Current.SyncApps) + "): syncing the groups");
                    var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };   // let it finish writing
                    t.Tick += (s2, e2) => { t.Stop(); _ = SyncGroups("app closed", null); };
                    t.Start();
                }
                _bitwigWasOpen = open;
            };
            _bitwigTimer.Start();
        }

        /// <summary>The interval from the settings (0 = off).</summary>
        private void ApplySyncSettings()
        {
            if (_groupTimer == null) return;
            _groupTimer.Stop();
            if (LabSettings.Current.SyncMinutes > 0) { _groupTimer.Interval = TimeSpan.FromMinutes(LabSettings.Current.SyncMinutes); _groupTimer.Start(); }
        }

        private IEnumerable<Project> Groups(string type = null) => _board.Items.Where(p => FactsOf(p) is var f && f.Group != null && (type == null || f.Type == type));

        private static string Noun(string type) => type switch { "music" => "SONGS", "literature" => "BOOKS", "art" => "WORKS", "video" => "VIDEOS", _ => "PROJECTS" };

        private BadgeState GroupBadge(Project p)
        {
            var g = new GroupRepo(p.Folder);
            var f = FactsOf(p);
            int n = g.Members().Count;
            var head = n + " " + Noun(f.Type);
            if (!g.Attached) return new BadgeState { Text = head + "  ·  ATTACH", Tone = Tone.Warn, Tip = "THIS GROUP'S GIT FOLDER ISN'T ON THIS PC  //  CLICK → ATTACH" };
            if (_groupBusy.Contains(p.Folder)) return new BadgeState { Text = head + "  ·  SYNCING", Tone = Tone.Select, Pulse = true, Card = CardMood.Working };
            if (_groupSync.TryGetValue(p.Folder, out var r))
            {
                var ago = DateTime.Now - r.When;
                var when = ago.TotalMinutes < 1 ? "NOW" : ago.TotalHours < 1 ? (int)ago.TotalMinutes + "M" : (int)ago.TotalHours + "H";
                if (!r.Ok) return new BadgeState { Text = head + "  ·  SYNC ✗", Tone = Tone.Warn, Tip = r.Say };
                return new BadgeState { Text = head + "  ·  ✓ " + when + (r.Offline ? " OFFLINE" : ""), Tone = r.Offline ? Tone.Warn : Tone.Ok, Tip = "LAST SYNC  //  " + r.Say };
            }
            return new BadgeState { Text = head, Tone = Tone.Accent, Tip = "A GROUP REPO  //  CLICK FOR ITS PROJECTS AND SYNC" };
        }

        private IEnumerable<MenuEntry> GroupEntries(Project p)
        {
            var g = new GroupRepo(p.Folder);
            var f = FactsOf(p);
            var list = new List<MenuEntry>();
            if (!g.Attached) list.Add(new MenuEntry { Text = "Attach on this PC", Glyph = "", Hint = "from GitHub", Run = () => _ = AttachGroup(p) });
            else list.Add(new MenuEntry { Text = "Sync now", Glyph = "", Hint = "commit + push what changed", Run = () => _ = SyncGroup(p, "manual") });
            list.Add(new MenuEntry { Text = "New " + (LabTypes.LabelOf(f.Type) ?? "project").ToLowerInvariant() + " here", Glyph = "", Run = () => NewProject(p) });
            list.Add(new MenuEntry { Text = "Track files…", Glyph = "", Hint = "add files to git", Run = () => TrackFiles(p) });
            list.Add(new MenuEntry { Separator = true });
            foreach (var m in g.Members().Take(25))
            {
                var dir = m;
                list.Add(new MenuEntry { Text = Path.GetFileName(m), Glyph = LabTypes.Find(f.Type)?.Glyph ?? "", Hint = "open · right-click the card to remove", Run = () => MemberMenu(p, dir) });
            }
            var all = g.Members().Count;
            if (all > 25) list.Add(new MenuEntry { Text = "… and " + (all - 25) + " more (open the folder)", Glyph = "", Run = () => PluginHost.I?.OpenFolder(p.Folder) });
            if (all == 0) list.Add(new MenuEntry { Text = "Nothing in it yet", Glyph = "" });
            return list;
        }

        private void MemberMenu(Project group, string dir)
        {
            var name = Path.GetFileName(dir);
            new CzMenu().Show(this, name, new List<CzMenu.Item>
            {
                new CzMenu.Item { Text = "Open its folder", Glyph = "", Hint = PluginHost.I?.FolderOpenerName, Click = () => PluginHost.I?.OpenFolder(dir) },
                new CzMenu.Item { Text = "Open its notes", Glyph = "", Click = () => { var n = Path.Combine(dir, "notes.md"); if (File.Exists(n)) Launch.Shell(n, null); } },
                new CzMenu.Item { Separator = true },
                new CzMenu.Item { Text = "Retire or remove…", Glyph = "", Danger = true, Click = () => RemoveDialog(null, group, dir) },
            });
        }

        private async Task SyncGroups(string why, string type)
        {
            foreach (var p in Groups(type).ToList()) await SyncGroup(p, why);
        }

        private async Task SyncGroup(Project p, string why)
        {
            if (!_groupBusy.Add(p.Folder)) return;
            PluginHost.I?.UpdateBadges();
            GroupRepo.SyncResult r;
            try
            {
                var g = new GroupRepo(p.Folder);
                if (!g.Attached) { _groupBusy.Remove(p.Folder); PluginHost.I?.UpdateBadges(); return; }
                r = await g.Sync(null);
                // the 1 GB guardrail (R33), quietly checked after each sync
                var size = await g.Size();
                var lv = LabTypes.SizeLevel(size);
                if (lv > 0) r.Warn = (r.Warn != null ? r.Warn + "  //  " : "") + p.Name.ToUpperInvariant() + " IS " + (size >> 20) + " MB" + (lv == 2 ? ": OVER 1 GB, SPLIT IT (E.G. 2027A / 2027B)" : ": NEARING 1 GB");
            }
            catch (Exception ex) { r = new GroupRepo.SyncResult { Ok = false, Say = ex.Message, Warn = ex.Message }; }
            _groupBusy.Remove(p.Folder);
            _groupSync[p.Folder] = r;
            Log.Write(p.Name + " group sync (" + why + "): " + r.Say + (r.Warn != null ? "  //  " + r.Warn : ""), show: why == "manual" || (r.Warn != null && !r.Offline));
            PluginHost.I?.UpdateBadges();
            if (r.Committed) { await Projects.LoadGit(p); _board.Touch(p); }
        }

        private async Task AttachGroup(Project p)
        {
            var url = p.GitHub;
            if (url == null) { Say(p.Name.ToUpperInvariant() + " HAS NO GITHUB ADDRESS IN ITS CATALYZER.JSON"); return; }
            var clone = url.EndsWith(".git") ? url : url + ".git";
            var (ok, say) = await new GroupRepo(p.Folder).Attach(GroupRepo.GitDirFor(ProjectsRoot, Path.GetFileName(url.TrimEnd('/'))), clone);
            Log.Write(p.Name + ": " + say, show: true);
            if (ok) { await Projects.LoadGit(p); _board.Touch(p); await SyncGroup(p, "attach"); }
        }

        private void TrackFiles(Project p)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Files git should keep for " + p.Name, InitialDirectory = p.Folder, Multiselect = true };
            if (dlg.ShowDialog(this) != true) return;
            var rel = dlg.FileNames.Select(f => OneDrive.ToRel(f, p.Folder)).Where(x => !string.IsNullOrEmpty(x)).ToList();
            if (rel.Count != dlg.FileNames.Length) Say("ONLY FILES INSIDE " + p.Name.ToUpperInvariant() + " CAN BE TRACKED");
            var n = new GroupRepo(p.Folder).Track(rel);
            Say(n + " FILE(S) ADDED TO " + p.Name.ToUpperInvariant() + "'S TRACKED FILES");
            _ = SyncGroup(p, "manual");
        }

        // ------------------------------------------------------------------ the Lab repo (R31)

        private void LabRepoSoon()
        {
            if (Prefs.Offline || !LabRepo.Exists(ProjectsRoot)) return;
            _labRepoSoon ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _labRepoSoon.Stop();
            _labRepoSoon.Tick -= LabRepoTick; _labRepoSoon.Tick += LabRepoTick;
            _labRepoSoon.Start();
        }
        private async void LabRepoTick(object s, EventArgs e) { _labRepoSoon.Stop(); await UpdateLabRepo(false); }

        private List<LabRepo.Entry> LabEntriesNow()
        {
            var lab = LabNow; var labLocal = lab.Local();
            var roots = Prefs.Value.Roots.Select(r => Path.GetFullPath(r).TrimEnd('\\')).ToList();
            string Where(string folder)
            {
                if (labLocal != null && OneDrive.ToRel(folder, labLocal) is string r && r != "") return "lab:" + r;
                foreach (var root in roots) if (OneDrive.ToRel(folder, root) is string s && s != "") return "source:" + s;
                return "other:" + Path.GetFileName(folder);
            }
            var list = new List<LabRepo.Entry>();
            foreach (var p in _board.Items)
            {
                var f = FactsOf(p);
                if (f.Id == null) continue;
                list.Add(new LabRepo.Entry { Id = f.Id, Name = p.Name, Type = f.Type, Parent = f.Parent, Group = f.Group, Where = Where(p.Folder), GitHub = p.GitHub, Changed = p.Git?.LastWhen });
                if (f.Group != null)
                    foreach (var m in new GroupRepo(p.Folder).Members())
                    {
                        var mf = LabManifest.Read(GroupRepo.ReadExtra(m));
                        if (mf.Id != null) list.Add(new LabRepo.Entry { Id = mf.Id, Name = Path.GetFileName(m), Type = mf.Type, Parent = mf.Parent, Where = Where(m), Changed = Directory.GetLastWriteTime(m) });
                    }
            }
            return list;
        }

        private async Task UpdateLabRepo(bool loud)
        {
            try
            {
                var e = LabEntriesNow();
                var say = await LabRepo.Update(ProjectsRoot, LabRepo.LabJson(Prefs.Value.LabPath, e, LabSettings.Current), LabRepo.IndexJson(e));
                if (say != null || loud) Log.Write(say ?? "THE LAB REPO IS UP TO DATE", show: loud);
            }
            catch (Exception ex) { Log.Write("lab repo: " + ex.Message, show: loud); }
        }

        private async Task CreateLabRepo()
        {
            try
            {
                if (Prefs.Value.GitHubLogin == null) { var login = await GitHub.Login(); Prefs.Save(x => x.GitHubLogin = login); }
                if (await GitHub.Has(LabRepo.Name)) { Say("GITHUB ALREADY HAS " + LabRepo.Name.ToUpperInvariant() + "  //  CLONE IT FROM THE GITHUB PANEL"); return; }
                var e = LabEntriesNow();
                var why = await LabRepo.Create(ProjectsRoot, LabRepo.LabJson(Prefs.Value.LabPath, e, LabSettings.Current), LabRepo.IndexJson(e), GitHub.Create);
                Log.Write(why ?? "THE LAB REPO IS MADE (PRIVATE, " + LabRepo.Name + ")", show: true);
            }
            catch (Exception ex) { Log.Write("lab repo: " + ex.Message, show: true); }
            if (_drawerOpen) BuildSettings();
        }

        // ------------------------------------------------------------------ remove (R32)

        /// <summary>REMOVE: a project on the board (<paramref name="p"/>), or a member folder of <paramref name="group"/>.</summary>
        private void RemoveDialog(Project p, Project group = null, string memberDir = null)
        {
            var t = new LabRemove.Target();
            if (memberDir != null)
            {
                t.Name = Path.GetFileName(memberDir); t.Folder = memberDir; t.GroupWorkTree = group.Folder;
                t.Facts = LabManifest.Read(GroupRepo.ReadExtra(memberDir));
            }
            else
            {
                var f = FactsOf(p);
                t.Name = p.Name; t.Folder = p.Folder; t.Facts = f; t.GitHubKey = GitHub.Key(p.GitHub);
                t.IsGroup = f.Group != null;
                if (t.IsGroup) t.Members = new GroupRepo(p.Folder).Members(retiredToo: true).Count;
                if (f.Id != null) t.Children = _board.Items.Where(x => x != p && string.Equals(FactsOf(x).Parent, f.Id, StringComparison.OrdinalIgnoreCase)).Select(x => (x.Name, x.Folder)).ToList();
            }
            var o = new LabRemove.Options { RemoveLabFolder = t.Facts.Lab != null, RemoveClone = true };
            var rm = new LabRemove(t, o);

            var d = Dialog((memberDir != null ? "Retire or remove " : "Remove ") + t.Name, 680, onEsc: null);
            d.Body.Children.Add(Para(memberDir != null
                ? "It's a folder in " + group.Name + ". Retire keeps it (renamed " + LabTypes.RetirePrefix + t.Name + "); remove sends it to the recycle bin. Either way the group commits it, so its history stays."
                : "Retire is the safe default: GitHub keeps the repo, renamed " + LabTypes.RetirePrefix + t.Name + " and archived (you can undo both). Nothing happens until you press the button; here's everything that will.", 13.5));
            var opts = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            d.Body.Children.Add(opts);
            var (typedRow, typed) = Field("type " + t.Name + " to confirm");
            d.Body.Children.Add(typedRow);
            d.Body.Children.Add(Caption("what will happen"));
            var sum = new StackPanel(); d.Body.Children.Add(sum);
            var steps = new StackPanel(); d.Body.Children.Add(steps);
            var go = Btn(memberDir != null ? "RETIRE" : "REMOVE", null, "", primary: true);

            void Refresh()
            {
                opts.Children.Clear();
                if (memberDir != null)
                {
                    opts.Children.Add(new CzButton("RETIRE", () => { o.RetireMember = true; Refresh(); }, "", primary: o.RetireMember) { Margin = new Thickness(0, 0, 8, 8) });
                    opts.Children.Add(new CzButton("REMOVE", () => { o.RetireMember = false; Refresh(); }, "", primary: !o.RetireMember) { Margin = new Thickness(0, 0, 8, 8) });
                }
                else
                {
                    if (t.GitHubKey != null)
                        foreach (var (way, label) in new[] { (LabRemove.GitHubWay.Retire, "GITHUB: RETIRE"), (LabRemove.GitHubWay.Delete, "GITHUB: DELETE"), (LabRemove.GitHubWay.Keep, "GITHUB: KEEP") })
                        { var w = way; opts.Children.Add(new CzButton(label, () => { o.GitHub = w; Refresh(); }, null, primary: o.GitHub == w) { Margin = new Thickness(0, 0, 8, 8) }); }
                    opts.Children.Add(new CzToggle(o.RemoveClone, v => { o.RemoveClone = v; Refresh(); }, t.IsGroup ? "Its git folder to the Recycle Bin" : "The folder on this PC to the Recycle Bin") { Margin = new Thickness(0, 4, 24, 8) });
                    if (t.Facts.Lab != null) opts.Children.Add(new CzToggle(o.RemoveLabFolder, v => { o.RemoveLabFolder = v; Refresh(); }, t.IsGroup ? "The group's OneDrive folder (all its projects)" : "Its Lab folder in OneDrive") { Margin = new Thickness(0, 4, 24, 8) });
                    if (t.Children.Count > 0) opts.Children.Add(new CzToggle(o.TakeChildrenOut, v => { o.TakeChildrenOut = v; Refresh(); }, "Take its " + t.Children.Count + " project(s) out of it") { Margin = new Thickness(0, 4, 24, 8) });
                }
                typedRow.Visibility = memberDir == null && (o.GitHub == LabRemove.GitHubWay.Delete || (t.IsGroup && o.RemoveLabFolder && t.Members > 0)) ? Visibility.Visible : Visibility.Collapsed;
                sum.Children.Clear();
                foreach (var line in rm.Summary()) sum.Children.Add(Para("•  " + line, 12.5, line.StartsWith("GitHub: DELETE") || line.Contains("ALL ") ? "CzWarnBrush" : "CzTextBrush"));
                if (sum.Children.Count == 0) sum.Children.Add(Para("Nothing chosen.", 12.5, "CzTextFaintBrush"));
                go.SetLabel(memberDir != null ? (o.RetireMember ? "RETIRE" : "REMOVE") : "REMOVE");
            }
            Refresh();
            typed.TextChanged += (s, e) => o.Typed = typed.Text;

            d.Buttons.Children.Add(Btn("CANCEL", d.Close));
            d.Buttons.Children.Add(go);
            go.Click = async () =>
            {
                o.Typed = typed.Text;
                if (t.IsGroup && o.RemoveLabFolder && t.Members > 0 && !rm.DeleteConfirmed) { Say("TYPE " + t.Name.ToUpperInvariant() + " TO SEND THE GROUP AND ITS " + t.Members + " PROJECT(S) TO THE RECYCLE BIN"); return; }
                if (rm.Problem() is string why) { Say(why); return; }
                go.IsEnabled = false;
                var lab = LabNow;
                var world = new LabRemove.World
                {
                    GitHubRetire = GitHub.Retire,
                    GitHubDelete = GitHub.Delete,
                    CloudDeleteLabPath = OneDriveOn && lab.IsSet ? (rel => OneDrive.DeleteByPath(OneDrive.Join(lab.Rel, rel))) : null,
                    Recycle = f => Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin),
                    Unsaved = f => Task.Run(() => { var st = new Repo(f).Read(fetch: true); return (st.Changes.Count, st.Ahead, (string)null); }),
                    CommitManifest = async (folder, msg) => { var x = _board.Items.FirstOrDefault(i => string.Equals(i.Folder, folder, StringComparison.OrdinalIgnoreCase)); if (x != null) await CommitManifest(x, msg); },
                    GroupSync = (wt, msg) => new GroupRepo(wt).Sync(msg),
                    Lab = lab,
                };
                var done = await rm.Run(world);
                steps.Children.Clear();
                foreach (var st in done) { var (row, set) = Step(""); steps.Children.Add(row); set(st.Say.ToUpperInvariant(), st.Ok ? Tone.Ok : Tone.Danger, false); }
                var failed = done.FirstOrDefault(x => !x.Ok);
                if (failed != null && failed.What == "github" && o.GitHub == LabRemove.GitHubWay.Delete && p?.GitHub != null) Launch.Url(p.GitHub.TrimEnd('/') + "/settings");
                Log.Write("remove " + t.Name + ": " + string.Join(" | ", done.Select(x => (x.Ok ? "" : "FAILED ") + x.Say)), show: true);
                if (memberDir == null && failed == null && !Directory.Exists(t.Folder))
                    Prefs.Save(x =>
                    {
                        x.Order.RemoveAll(i => string.Equals(i, t.Folder, StringComparison.OrdinalIgnoreCase));
                        x.Extra.RemoveAll(i => string.Equals(i, t.Folder, StringComparison.OrdinalIgnoreCase));
                        x.CardColors.Remove(t.Folder.ToLowerInvariant());
                    });
                _board.Rescan();
                go.IsEnabled = true; go.Click = d.Close; go.SetLabel("CLOSE");
            };
        }
    }
}
