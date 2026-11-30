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
        /// <summary>New files waiting for an include / exclude answer, per group (found after each sync).</summary>
        private readonly Dictionary<string, List<GroupRepo.NewFile>> _groupNew = new Dictionary<string, List<GroupRepo.NewFile>>(StringComparer.OrdinalIgnoreCase);
        private DispatcherTimer _groupTimer, _bitwigTimer, _labRepoSoon, _vaultTimer;
        /// <summary>The projects inside groups (not cards), as Projects so they can be parents and be found by id.</summary>
        private List<Project> _members = new List<Project>();
        private bool _vaultBusy;
        private string _vaultSaid;
        private DateTime? _vaultWhen;

        private void RefreshMembers()
        {
            var list = new List<Project>();
            foreach (var g in Groups().ToList())
                foreach (var m in new GroupRepo(g.Folder).Members())
                {
                    var ex = GroupRepo.ReadExtra(m);
                    list.Add(new Project { Id = m.ToLowerInvariant(), Folder = m, Name = ex.TryGetValue("name", out var n) && !string.IsNullOrWhiteSpace(n) ? n : Path.GetFileName(m), Extra = ex, Origin = "member" });
                }
            _members = list;
        }
        private bool _bitwigWasOpen, _groupsStarted;

        /// <summary>The board's source for groups: every &lt;Lab&gt;/&lt;Type&gt;/&lt;group&gt; with a catalyzer.json naming a group kind.</summary>
        private sealed class LabGroupSource : IProjectSource
        {
            public string Name => "lab";
            public IEnumerable<string> Folders() => GroupRepo.FindGroups(LabNow.Local());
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
                RefreshMembers();
                if (!_groupsStarted)
                {
                    _groupsStarted = true;
                    if (LabSettings.Current.SyncAtStart) Dispatcher.BeginInvoke(new Action(() => _ = SyncGroups("start", null)), DispatcherPriority.Background);
                    var first = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };   // after start-up settles
                    first.Tick += (s, e) => { first.Stop(); _ = BackupAll(false); };
                    first.Start();
                }
                LabRepoSoon();
            };
            _groupTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
            _groupTimer.Tick += (s, e) => _ = SyncGroups("timer", null);
            ApplySyncSettings();
            _vaultTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
            _vaultTimer.Tick += (s, e) => _ = BackupAll(false);
            _vaultTimer.Start();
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
            var head = n + " " + Noun(f.Type) + (_groupNew.TryGetValue(p.Folder, out var nf) && nf.Count > 0 ? "  ·  " + nf.Count + " NEW" : "");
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
            if (_groupNew.TryGetValue(p.Folder, out var nf) && nf.Count > 0)
                list.Insert(0, new MenuEntry { Text = "Review " + nf.Count + " new file(s)…", Glyph = "\uE8FD", Hint = "include in git or not", Run = () => ReviewDialog(p) });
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
            int had = _groupNew.TryGetValue(p.Folder, out var before) ? before.Count : 0;
            try { _groupNew[p.Folder] = await new GroupRepo(p.Folder).NewFiles(); } catch (Exception ex) { Log.Write(p.Name + " new files: " + ex.Message); }
            _groupBusy.Remove(p.Folder);
            _groupSync[p.Folder] = r;
            var now = _groupNew.TryGetValue(p.Folder, out var nl) ? nl.Count : 0;
            if (now > had) Say(now + " NEW FILE(S) IN " + p.Name.ToUpperInvariant() + "  //  CLICK ITS GROUP CHIP → REVIEW (INCLUDE IN GIT OR NOT)");
            Log.Write(p.Name + " group sync (" + why + "): " + r.Say + (r.Warn != null ? "  //  " + r.Warn : ""), show: why == "manual" || (r.Warn != null && !r.Offline));
            PluginHost.I?.UpdateBadges();
            if (r.Committed) { await Projects.LoadGit(p); _board.Touch(p); _ = BackupOne(p); }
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

        /// <summary>New files: one row each with the suggestion (INCLUDE / EXCLUDE / LATER), then APPLY.</summary>
        private void ReviewDialog(Project p)
        {
            var files = _groupNew.TryGetValue(p.Folder, out var nf) ? nf.ToList() : new List<GroupRepo.NewFile>();
            if (files.Count == 0) { Say("NOTHING NEW IN " + p.Name.ToUpperInvariant()); return; }
            var choice = files.ToDictionary(f => f.Path, f => f.Advice == GroupRepo.Advice.Include ? "in" : f.Advice == GroupRepo.Advice.Exclude ? "out" : "later");
            var d = Dialog("New files in " + p.Name, 760, onEsc: null);
            d.Body.Children.Add(Para("Files that showed up in its projects' folders. INCLUDE puts one in git (versioned, on GitHub); EXCLUDE keeps it a OneDrive file and stops asking; LATER asks again next time. The suggestions are a start: change any of them.", 13));
            var rows = new StackPanel(); d.Body.Children.Add(rows);
            void Build()
            {
                rows.Children.Clear();
                foreach (var f in files.Take(60))
                {
                    var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                    g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var left = new StackPanel();
                    left.Children.Add(Cz.Mono(f.Path, 11, "CzTextBrush").Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
                    left.Children.Add(Cz.Mono(Size(f.Size) + "  //  " + f.Why.ToUpperInvariant(), 9.5, f.Advice == GroupRepo.Advice.Ask ? "CzWarnBrush" : "CzTextFaintBrush"));
                    g.Children.Add(left);
                    var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    foreach (var (key, label) in new[] { ("in", "INCLUDE"), ("out", "EXCLUDE"), ("later", "LATER") })
                    { var k = key; var path = f.Path; btns.Children.Add(new CzButton(label, () => { choice[path] = k; Build(); }, null, primary: choice[f.Path] == k, height: 24) { Margin = new Thickness(6, 0, 0, 0) }); }
                    Grid.SetColumn(btns, 1); g.Children.Add(btns);
                    rows.Children.Add(g);
                }
                if (files.Count > 60) rows.Children.Add(Para("… and " + (files.Count - 60) + " more: they'll be here next time.", 12, "CzTextFaintBrush"));
            }
            Build();
            d.Buttons.Children.Add(Btn("LATER", d.Close));
            var go = Btn("APPLY", null, "\uE73E", primary: true);
            d.Buttons.Children.Add(go);
            go.Click = async () =>
            {
                go.IsEnabled = false;
                var inc = choice.Where(kv => kv.Value == "in").Select(kv => kv.Key).ToList();
                var exc = choice.Where(kv => kv.Value == "out").Select(kv => kv.Key).ToList();
                if (inc.Count + exc.Count == 0) { d.Close(); return; }
                var r = await new GroupRepo(p.Folder).Review(inc, exc);
                Log.Write(p.Name + ": " + inc.Count + " file(s) included, " + exc.Count + " excluded  //  " + r.Say, show: true);
                d.Close();
                await SyncGroup(p, "review");
            };
        }

        // ------------------------------------------------------------------ the vault (folders first)

        /// <summary>A project's name in the vault: a group's repo name (Music-2026), else its folder's name.</summary>
        private static string VaultName(Project p) => FactsOf(p).Group != null ? p.Name : Path.GetFileName(p.Folder);

        private static bool HasHistory(string folder) => Directory.Exists(Path.Combine(folder, ".git")) || File.Exists(Path.Combine(folder, ".git"));

        private async Task BackupOne(Project p)
        {
            if (!LabSettings.Current.VaultOn || Vault.Root(LabNow) is not string root || !Directory.Exists(LabNow.Local())) return;
            Vault.KeepMonthly = LabSettings.Current.VaultMonths;
            var r = await Vault.Backup(p.Folder, VaultName(p), root);
            if (!r.Ok) Log.Write("vault " + p.Name + ": " + r.Say, show: true);
        }

        private readonly HashSet<string> _vaultAttached = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Once per run per repo: a repo with no GitHub (or already on the vault) gets its "vault" remote pointed
        /// at this PC's copy of its bundle, and tracks it. Repos on GitHub are left as they are until ONEDRIVE FIRST.</summary>
        private async Task AttachVault(Project p)
        {
            if (Prefs.Offline || !LabSettings.Current.VaultOn || Vault.Root(LabNow) is not string root || !Directory.Exists(LabNow.Local())) return;
            if (!Directory.Exists(Path.Combine(p.Folder, ".git")) || !_vaultAttached.Add(p.Folder)) return;
            var (rc, remotes) = await GitHub.Git(p.Folder, "remote", 15000);
            var list = remotes.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x != "").ToList();
            if (rc != 0 || list.Any(x => x != Vault.Remote) && !list.Contains(Vault.Remote)) return;
            var (ok, say) = await Vault.Attach(p.Folder, VaultName(p), root);
            if (!ok) Log.Write("vault " + p.Name + ": " + say);
            await RefreshRepo(p.Folder, fetch: false);
        }

        /// <summary>ONEDRIVE FIRST on a GitHub repo (the git drawer).</summary>
        private async void AdoptVault(Project p)
        {
            if (Vault.Root(LabNow) is not string root || !Directory.Exists(LabNow.Local())) { Say("SET THE LAB FOLDER FIRST  //  SETTINGS → THE LAB"); return; }
            _vaultAttached.Add(p.Folder);
            await RunGit(p, "MOVING TO ONEDRIVE FIRST", _ => Vault.Adopt(p.Folder, VaultName(p), root));
        }

        /// <summary>GET FROM ONEDRIVE: a project in the vault that isn't on this PC, cloned into the source folder.</summary>
        private async void GetFromVault(string name, string bundle)
        {
            var dest = Path.Combine(ProjectsRoot, name);
            if (Directory.Exists(dest) && Directory.EnumerateFileSystemEntries(dest).Any()) { Say(dest.ToUpperInvariant() + " IS ALREADY THERE"); return; }
            Say("GETTING " + name.ToUpperInvariant() + " FROM ONEDRIVE...");
            var (ok, say) = await Vault.Get(bundle, dest);
            Log.Write(name + ": " + say, show: true);
            if (ok) { Prefs.Save(x => { if (!x.Extra.Contains(dest, StringComparer.OrdinalIgnoreCase)) x.Extra.Add(dest); }); _board.Rescan(); }
            if (_drawerOpen) BuildSettings();
        }

        /// <summary>Every project with history into the vault (unchanged ones are skipped in a moment each).</summary>
        private async Task BackupAll(bool loud)
        {
            if (_vaultBusy || Prefs.Offline) return;
            if (!LabSettings.Current.VaultOn) { if (loud) Say("THE VAULT IS OFF  //  SETTINGS → THE LAB"); return; }
            var root = Vault.Root(LabNow);
            if (root == null || !Directory.Exists(LabNow.Local())) { if (loud) Say("SET THE LAB FOLDER FIRST  //  SETTINGS → THE LAB"); return; }
            _vaultBusy = true;
            Vault.KeepMonthly = LabSettings.Current.VaultMonths;
            int done = 0, wrote = 0, failed = 0, waiting = 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var todo = _board.Items.Where(p => HasHistory(p.Folder)).Select(p => (folder: p.Folder, name: VaultName(p))).ToList();
            if (LabRepo.Exists(ProjectsRoot)) todo.Add((LabRepo.Folder(ProjectsRoot), LabRepo.Name));
            if (loud) Say("BACKING UP " + todo.Count + " PROJECT(S) INTO THE VAULT...");
            foreach (var (folder, name0) in todo)
            {
                var name = name0;
                for (int i = 2; !names.Add(name); i++) name = name0 + "-" + i;   // two projects with one name never share a bundle
                try
                {
                    var r = await Vault.Backup(folder, name, root);
                    done++; if (r.Written) wrote++;
                    if (r.Behind) { waiting++; Log.Write("vault " + name + ": " + r.Say); }
                    else if (!r.Ok && !r.Say.StartsWith("NOT A GIT")) { failed++; Log.Write("vault " + name + ": " + r.Say); }
                }
                catch (Exception ex) { failed++; Log.Write("vault " + name + ": " + ex.Message); }
            }
            _vaultBusy = false;
            _vaultWhen = DateTime.Now;
            _vaultSaid = done + " CHECKED  //  " + wrote + " NEW BACKUP(S)" + (waiting > 0 ? "  //  " + waiting + " WAIT FOR A PULL (THE OTHER PC SAVED NEWER WORK)" : "") + (failed > 0 ? "  //  " + failed + " FAILED (SEE THE LOG)" : "");
            Log.Write("vault: " + _vaultSaid, show: loud || failed > 0);
            if (_drawerOpen) BuildSettings();
        }

        /// <summary>Settings → The Lab → the vault.</summary>
        private FrameworkElement VaultSettings()
        {
            var box = new StackPanel();
            var S = LabSettings.Current;
            box.Children.Add(Cz.Mono("THE VAULT (BACKUPS IN ONEDRIVE)", 10, "CzTextDimBrush").Also(t => t.Margin = new Thickness(0, 12, 0, 6)));
            box.Children.Add(new CzToggle(S.VaultOn, v => { S.VaultOn = v; SaveLabSettings(); BuildSettings(); }, "Back up every project's history into the vault") { Margin = new Thickness(0, 2, 0, 8) });
            var row = new WrapPanel();
            foreach (var m in new[] { 6, 12, 24, 60 }) { var mm = m; row.Children.Add(new CzButton("KEEP " + m + " MONTHS", () => { S.VaultMonths = mm; SaveLabSettings(); BuildSettings(); }, null, primary: S.VaultMonths == m, height: 26) { Margin = new Thickness(0, 0, 6, 6) }); }
            box.Children.Add(row);
            var acts = new WrapPanel();
            acts.Children.Add(new CzButton(_vaultBusy ? "BACKING UP..." : "BACK UP NOW", () => _ = BackupAll(true), "\uE8F7", primary: true, height: 28) { Margin = new Thickness(0, 0, 8, 8) });
            if (Vault.Root(LabNow) is string vr && Directory.Exists(LabNow.Local())) acts.Children.Add(new CzButton("OPEN", () => { Directory.CreateDirectory(vr); PluginHost.I?.OpenFolder(vr); }, "\uE838", height: 28) { Margin = new Thickness(0, 0, 8, 8) });
            box.Children.Add(acts);
            if (_vaultSaid != null) box.Children.Add(Cz.Mono("LAST: " + _vaultWhen?.ToString("HH:mm") + "  //  " + _vaultSaid, 10, "CzTextFaintBrush").Also(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 6); }));
            box.Children.Add(Note("OneDrive is the source of truth. Each project's whole history is ONE file (a git bundle) in The Lab\\_Vault, plus a copy each month, plus its docs as plain copies you can read anywhere. A repo that isn't on GitHub pulls from and pushes to its bundle, so the PC and the laptop share work through OneDrive alone. GitHub is only for publishing."));
            if (Vault.Root(LabNow) is string vroot && Directory.Exists(LabNow.Local()))
            {
                var here = new HashSet<string>(_board.Items.Select(VaultName), StringComparer.OrdinalIgnoreCase);
                var missing = Vault.List(vroot).Where(v => !here.Contains(v.name) && v.name != LabRepo.Name && !Directory.Exists(Path.Combine(ProjectsRoot, v.name))).ToList();
                if (missing.Count > 0)
                {
                    box.Children.Add(Cz.Mono("IN ONEDRIVE, NOT ON THIS PC  ·  " + missing.Count, 10, "CzTextDimBrush").Also(t => t.Margin = new Thickness(0, 10, 0, 4)));
                    foreach (var v in missing.Take(40))
                    {
                        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                        g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        var l = new StackPanel();
                        l.Children.Add(Cz.Text(v.name, 13.5, "CzTextBrush", "CzFontHead"));
                        l.Children.Add(Cz.Mono("SAVED " + Cz.Ago(v.when.ToUniversalTime()).ToUpperInvariant() + "  //  " + Vault.Size(v.size), 9.5, "CzTextFaintBrush"));
                        g.Children.Add(l);
                        var vv = v;
                        var b = new CzButton("GET", () => GetFromVault(vv.name, vv.bundle), "\uE896", height: 26, tip: "CLONE IT INTO " + Path.Combine(ProjectsRoot, v.name).ToUpperInvariant());
                        b.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(b, 1); g.Children.Add(b);
                        box.Children.Add(g);
                    }
                }
            }
            box.Children.Add(new CzToggle(S.SoftwareOnGitHub, v => { S.SoftwareOnGitHub = v; SaveLabSettings(); }, "New software projects go on GitHub too") { Margin = new Thickness(0, 6, 0, 4), ToolTip = "OFF BY DEFAULT: ONEDRIVE IS THE TRUTH  //  PUBLISH ANY CODE PROJECT LATER FROM ITS GIT WINDOW" });
            return box;
        }

        // ------------------------------------------------------------------ the Lab repo (R31)

        private void LabRepoSoon()
        {
            if (Prefs.Offline || (!LabRepo.Exists(ProjectsRoot) && !LabNow.IsSet)) return;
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
                var labJson = LabRepo.LabJson(Prefs.Value.LabPath, e, LabSettings.Current);
                var index = LabRepo.IndexJson(e);
                LoosIndex(labJson, index);
                var say = await LabRepo.Update(ProjectsRoot, labJson, index);
                if (say != null || loud) Log.Write(say ?? "THE LAB REPO IS UP TO DATE", show: loud);
            }
            catch (Exception ex) { Log.Write("lab repo: " + ex.Message, show: loud); }
        }

        /// <summary>The phone's view (R19): lab.json and index.json as plain files in The Lab\_Vault, so anything that can read
        /// OneDrive (the phone app through Graph, OneDrive's own app, Claude) sees every project without git.</summary>
        private static void LoosIndex(string labJson, string index)
        {
            try
            {
                if (Vault.Root(LabNow) is not string vr || !Directory.Exists(LabNow.Local())) return;
                Directory.CreateDirectory(vr);
                foreach (var (f, t) in new[] { ("lab.json", labJson), ("index.json", index) })
                {
                    var p = Path.Combine(vr, f);
                    if (!File.Exists(p) || File.ReadAllText(p) != t) LabManifest.WriteAtomic(p, t);
                }
            }
            catch (Exception ex) { Log.Write("lab index: " + ex.Message); }
        }

        private async Task CreateLabRepo()
        {
            try
            {

                var e = LabEntriesNow();
                var why = await LabRepo.Create(ProjectsRoot, LabRepo.LabJson(Prefs.Value.LabPath, e, LabSettings.Current), LabRepo.IndexJson(e), null);   // folders first: local + the vault
                Log.Write(why ?? "THE LAB REPO IS MADE (" + LabRepo.Name + ", ON THIS PC + THE VAULT)", show: true);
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
