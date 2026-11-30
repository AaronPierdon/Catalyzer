using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Catalyzer.Lab;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// The Lab, on the board (docs/design/MANIFEST.md → The Lab):
    /// - OneDrive: sign in (MSAL, system browser), the Lab folder (a folder inside OneDrive), shown in Settings → The Lab
    ///   and the welcome;
    /// - the LAB button: the project's Lab folder in Nexus Explorer (API 5 folder opener) or File Explorer, or OneDrive on
    ///   the web while sync hasn't brought it down yet;
    /// - the LAB chip: a project's type and parent; its menu changes the type, sets or clears the parent, makes the Lab
    ///   folder. Every change writes catalyzer.json, commits that file alone and pushes it, and retags the repo on GitHub.
    /// </summary>
    public sealed partial class HubWindow
    {
        private string _odUser;
        private bool _odBusy;
        private bool OneDriveOn => _odUser != null;

        private static LabRoot LabNow => new LabRoot { Rel = Prefs.Value.LabPath, Drive = Prefs.Value.LabDrive ?? "personal" };
        private static LabManifest.Facts FactsOf(Project p) => LabManifest.Read(p?.Extra);

        private void InitLab()
        {
            if (Prefs.Value.OneDriveClientId is string cid && Guid.TryParse(cid, out _)) OneDrive.ClientId = cid;
            PluginHost.I?.AddAction(new ProjectAction
            {
                Id = "lab", Label = "LAB", Glyph = "", Order = -5, Tip = "ITS LAB FOLDER (ONEDRIVE): ASSETS, FILES, DOCS",
                AppliesTo = p => LabNow.IsSet && LabItemOf(p) != null,
                Run = p => { if (LabItemOf(p) is Lab.LabV2.Item it) OpenLabFolder(it); },
            });
            PluginHost.I?.AddBadge(new ProjectBadge
            {
                Id = "lab", Order = -20,
                AppliesTo = p => false,   // 2.0.0: the old LAB chip (type, parent, moves) is off; the lab2 chip replaces it
                State = LabBadge,
                Menu = LabEntries,
            });
            LoadLabSettings();
            if (!Prefs.Offline) EnsureLabRoot();
            // 2.0.0: group repos, their sync, the 30-minute backup of every repo, the Lab repo and the folder watcher with
            // its move offers are switched off (spec: nothing enters The Lab on its own). Their code stays for now.
            _odUser = Prefs.Value.OneDriveUser;   // shown at once; confirmed (or cleared) quietly below
            if (!Prefs.Offline) _ = CheckOneDrive();
        }

        private async Task CheckOneDrive()
        {
            try
            {
                var who = await OneDrive.SignedInAs();
                _odUser = who;
                if (who != Prefs.Value.OneDriveUser) Prefs.Save(p => p.OneDriveUser = who);
            }
            catch (Exception ex) { Log.Write("onedrive check: " + ex.Message); }
        }

        // ------------------------------------------------------------------ the chip and its menu

        private BadgeState LabBadge(Project p)
        {
            var f = FactsOf(p);
            var type = LabTypes.LabelOf(f.Type)?.ToUpperInvariant() ?? "LAB";
            if (LabMissing(p))
                return new BadgeState
                {
                    Text = "LAB MISSING", Tone = Tone.Warn,
                    Tip = "ITS LAB FOLDER " + f.Lab.ToUpperInvariant() + " ISN'T THERE, AND NO FOLDER IN THE LAB CARRIES ITS ID  //  CLICK → LOCATE IT (OR FORGET IT)",
                };
            string parent = null;
            if (f.Parent != null) parent = ById(f.Parent)?.Name ?? f.Parent;
            return new BadgeState
            {
                Text = type + (parent != null ? "  ↑ " + parent.ToUpperInvariant() : ""),
                Tone = Tone.Accent,
                Tip = "THE LAB  //  " + type + (parent != null ? " IN " + parent.ToUpperInvariant() : "") + (f.Lab != null ? "  //  LAB FOLDER " + f.Lab.ToUpperInvariant() : "  //  NO LAB FOLDER") + (f.Lab != null && f.Group == null && !LabAtHome(p, f) ? "  //  NOT IN ITS HOME (" + LabHomeOf(p, f).ToUpperInvariant() + ")" : "") + "  //  CLICK TO CHANGE",
            };
        }

        private Project ById(string id) => id == null ? null : _board.Items.Concat(_members).FirstOrDefault(x => string.Equals(FactsOf(x).Id, id, StringComparison.OrdinalIgnoreCase));

        /// <summary>Id → parent id for every project on the board (for loop checks and the tree).</summary>
        private Dictionary<string, string> ParentMap()
        {
            var m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in _board.Items.Concat(_members)) { var f = FactsOf(x); if (f.Id != null && f.Parent != null) m[f.Id] = f.Parent; }
            return m;
        }

        private IEnumerable<MenuEntry> LabEntries(Project p)
        {
            var f = FactsOf(p);
            var list = new List<MenuEntry>
            {
                new MenuEntry { Text = "Type: " + (LabTypes.LabelOf(f.Type) ?? "none"), Glyph = LabTypes.Find(f.Type)?.Glyph ?? "", Hint = "change", Run = () => PickType(p) },
                new MenuEntry { Text = f.Parent != null ? "Parent: " + (ById(f.Parent)?.Name ?? f.Parent) : "Put it inside a project", Glyph = "", Hint = f.Parent != null ? "change" : "a parent", Run = () => PickParent(p) },
            };
            if (f.Parent != null) list.Add(new MenuEntry { Text = "Take it out of " + (ById(f.Parent)?.Name ?? f.Parent), Glyph = "", Hint = "no parent", Run = () => _ = ApplyLab(p, null, null, clearParent: true) });
            var kids = _board.Items.Concat(_members).Where(x => f.Id != null && string.Equals(FactsOf(x).Parent, f.Id, StringComparison.OrdinalIgnoreCase)).Select(x => x.Name).ToList();
            if (kids.Count > 0) list.Add(new MenuEntry { Text = "Holds " + kids.Count + ": " + string.Join(", ", kids.Take(4)) + (kids.Count > 4 ? "…" : ""), Glyph = "" });
            list.Add(new MenuEntry { Text = "New project inside " + p.Name, Glyph = "\uE710", Hint = "type, repo, Lab folder", Run = () => NewProject(p) });
            list.Add(new MenuEntry { Separator = true });
            list.AddRange(LabFindEntries(p));
            if (f.Lab != null && LabNow.IsSet && !LabMissing(p)) list.Add(new MenuEntry { Text = "Open its Lab folder", Glyph = "", Hint = PluginHost.I?.FolderOpenerName, Run = () => OpenLab(p) });
            else list.Add(new MenuEntry { Text = "Make its Lab folder", Glyph = "", Hint = LabNow.IsSet ? "in OneDrive" : "set the Lab folder first", Run = () => _ = MakeLabFolder(p) });
            return list;
        }

        /// <summary>The Lab's lines for the card's right-click menu.</summary>
        private List<CzMenu.Item> LabMenuItems(Project p)
        {
            var items = CzMenu.From(LabEntries(p), "lab");
            items.Add(new CzMenu.Item { Separator = true });
            items.Add(new CzMenu.Item { Text = "Retire or remove…", Glyph = "\uE74D", Hint = "a summary first", Danger = true, Click = () => RemoveDialog(p) });
            return items;
        }

        private void PickType(Project p)
        {
            var cur = FactsOf(p).Type;
            var items = LabTypes.All.Select(t => new CzMenu.Item { Text = t.Label, Glyph = t.Glyph, Hint = t.Hint, Check = t.Id == cur, Click = () => { if (t.Id != cur) _ = ApplyLab(p, t.Id, null, false); } }).ToList();
            new CzMenu().Show(this, "TYPE OF " + p.Name, items);
        }

        private void PickParent(Project p)
        {
            var f = FactsOf(p);
            var map = ParentMap();
            var items = new List<CzMenu.Item>();
            foreach (var x in _board.Items.Concat(_members).Where(x => x != p && !string.Equals(x.Folder, p.Folder, StringComparison.OrdinalIgnoreCase)).OrderBy(x => LabTypes.Find(FactsOf(x).Type)?.Container == true || FactsOf(x).Type == "business" ? 0 : 1).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var xf = FactsOf(x);
                if (f.Id != null && xf.Id != null && LabTypes.MakesLoop(f.Id, xf.Id, map)) continue;   // it's inside this project
                var target = x;
                items.Add(new CzMenu.Item
                {
                    Text = x.Name, Glyph = LabTypes.Find(xf.Type)?.Glyph ?? "", Hint = LabTypes.LabelOf(xf.Type)?.ToLowerInvariant(),
                    Check = f.Parent != null && string.Equals(xf.Id, f.Parent, StringComparison.OrdinalIgnoreCase),
                    Click = () => _ = ApplyLab(p, null, target, false),
                });
            }
            if (items.Count == 0) { Say("NO OTHER PROJECT CAN HOLD " + p.Name.ToUpperInvariant()); return; }
            new CzMenu().Show(this, "PUT " + p.Name + " INSIDE", items);
        }

        /// <summary>Change a project's type and / or parent: make sure both have ids, refuse loops, write
        /// catalyzer.json, commit that file alone + push, retag on GitHub, rescan.</summary>
        private async Task ApplyLab(Project p, string type, Project parent, bool clearParent, bool offerMove = true)
        {
            try
            {
                if (!Confirmable(p)) return;
                var f = FactsOf(p);
                var taken = _board.Items.Concat(_members).Select(x => FactsOf(x).Id).Where(x => x != null).ToList();
                var id = f.Id ?? LabTypes.NewId(p.Name, taken);
                string parentId = f.Parent;
                if (clearParent) parentId = null;
                if (parent != null)
                {
                    var pf = FactsOf(parent);
                    if (pf.Id == null)
                    {
                        if (!Confirmable(parent)) return;
                        var pid = LabTypes.NewId(parent.Name, taken.Append(id));
                        LabManifest.Set(parent.Folder, new Dictionary<string, JsonNode> { [LabManifest.KeyId] = pid });
                        await CommitManifest(parent, parent.Name + ": a Lab id (" + pid + ")");
                        pf.Id = pid;
                    }
                    if (LabTypes.MakesLoop(id, pf.Id, ParentMap())) { Say(parent.Name.ToUpperInvariant() + " IS INSIDE " + p.Name.ToUpperInvariant() + "  //  NOTHING CHANGED"); return; }
                    parentId = pf.Id;
                }
                var newType = type ?? f.Type;
                var changes = new Dictionary<string, JsonNode> { [LabManifest.KeyId] = id, [LabManifest.KeyParent] = parentId };
                if (newType != null) changes[LabManifest.KeyType] = newType;
                LabManifest.Set(p.Folder, changes);
                var what = type != null && type != f.Type ? "type " + LabTypes.LabelOf(type)?.ToLowerInvariant() : null;
                var where = parentId != f.Parent ? (parentId == null ? "no parent" : "inside " + (parent?.Name ?? parentId)) : null;
                var msg = p.Name + ": " + string.Join(", ", new[] { what, where }.Where(x => x != null).DefaultIfEmpty("Lab keys")) + " (The Lab)";
                await CommitManifest(p, msg);
                if (GitHub.Key(p.GitHub) is string key && Prefs.Value.GitHubLogin != null)
                {
                    try { await GitHub.SetLabTopics(key, LabTypes.Topics(newType, parentId)); }
                    catch (Exception ex) { Log.Write(p.Name + " topics: " + ex.Message); }
                }
                _board.Rescan();
                // the folder follows the Lab file, with Aaron's OK (2026-11-30)
                if (offerMove && f.Lab != null && f.Group == null && (what != null || where != null))
                {
                    var nf = FactsOf(p); nf.Type = newType; nf.Parent = parentId; nf.Lab = f.Lab; nf.Id = id;
                    if (!LabAtHome(p, nf) && LabHomeOf(p, nf) is string home)
                        OfferLabMove(p, home, where != null && parentId != null ? p.Name + " is inside " + (parent?.Name ?? parentId) + " now." : p.Name + " is " + (LabTypes.LabelOf(newType) ?? "untyped") + " now.");
                }
            }
            catch (Exception ex) { Log.Write(p.Name + " lab: " + ex.Message, show: true); }
        }

        /// <summary>An edit rewrites catalyzer.json: if it has comments (which would be dropped) say so and stop.</summary>
        private bool Confirmable(Project p)
        {
            try
            {
                if (LabManifest.HasComments(p.Folder))
                {
                    Say(p.Name.ToUpperInvariant() + "'S CATALYZER.JSON HAS // COMMENTS: AN EDIT WOULD DROP THEM  //  REMOVE THEM (RIGHT-CLICK → EDIT CATALYZER.JSON), THEN TRY AGAIN");
                    return false;
                }
                LabManifest.Load(p.Folder);   // throws on a file it can't read: never overwrite that
                return true;
            }
            catch (Exception ex) { Say(p.Name.ToUpperInvariant() + "'S CATALYZER.JSON CAN'T BE READ  //  " + ex.Message.ToUpperInvariant()); return false; }
        }

        /// <summary>Commit catalyzer.json alone and push it (only the safe cases; anything odd is left for Visual Studio).</summary>
        private async Task CommitManifest(Project p, string message)
        {
            if (!Directory.Exists(Path.Combine(p.Folder, ".git")) && !File.Exists(Path.Combine(p.Folder, ".git"))) return;
            bool ok = await RunGit(p, "SAVING THE LAB KEYS", r => r.CommitFiles(new[] { LabManifest.FileName }, message));
            if (!ok) { Say(p.Name.ToUpperInvariant() + ": CATALYZER.JSON CHANGED BUT ISN'T COMMITTED  //  THE GIT CHIP CAN DO IT"); return; }
            var st = new Repo(p.Folder).Read(fetch: false);
            if (st.HasUpstream || st.HasOrigin) await RunGit(p, "PUSHING", r => r.Push());
        }

        // ------------------------------------------------------------------ the Lab folder

        private async void OpenLab(Project p)
        {
            var f = FactsOf(p); var lab = LabNow;
            if (f.Lab == null || !lab.IsSet) { Say("NO LAB FOLDER  //  RIGHT-CLICK THE CARD → MAKE ITS LAB FOLDER"); return; }
            var local = lab.LocalOf(f.Lab);
            if (local != null && Directory.Exists(local)) { PluginHost.I?.OpenFolder(local); return; }
            if (OneDriveOn)
            {
                try
                {
                    var it = await OneDrive.ItemByPath(OneDrive.Join(lab.Rel, f.Lab));
                    if (it != null) { Launch.Url(it.WebUrl); Say("NOT ON THIS PC YET (ONEDRIVE IS STILL SYNCING)  //  OPENED IT IN ONEDRIVE ON THE WEB"); return; }
                }
                catch (Exception ex) { Log.Write("lab open: " + ex.Message); }
            }
            Say("THE LAB FOLDER " + f.Lab.ToUpperInvariant() + " ISN'T THERE  //  RIGHT-CLICK THE CARD → MAKE ITS LAB FOLDER");
        }

        private async Task MakeLabFolder(Project p)
        {
            var lab = LabNow;
            if (!lab.IsSet) { Drawer(true); Say("SET THE LAB FOLDER FIRST  //  SETTINGS → THE LAB"); return; }
            var f = FactsOf(p);
            var name = f.Lab ?? LabTypes.LabPathFor(f.Type, LabManifest.LabFolderName(p.Name) ?? LabTypes.Slug(p.Name));
            Say("MAKING THE LAB FOLDER FOR " + p.Name.ToUpperInvariant() + "...");
            try
            {
                var r = await LabFolder.Create(lab, name, f.Type != null ? LabSettings.Current.Folders(f.Type) : Array.Empty<string>(), OneDriveOn);
                try { await LabFolder.WriteNote(lab, name, LabFolder.Note(p.Name, f.Type, p.Description, p.GitHub, f.Parent != null ? ById(f.Parent)?.Name : null), OneDriveOn); } catch (Exception ex) { Log.Write("lab note: " + ex.Message); }
                if (f.Lab == null && Confirmable(p))
                {
                    LabManifest.Set(p.Folder, new Dictionary<string, JsonNode> { [LabManifest.KeyLab] = name, [LabManifest.KeyId] = f.Id ?? LabTypes.NewId(p.Name, _board.Items.Select(x => FactsOf(x).Id).Where(x => x != null)) });
                    await CommitManifest(p, p.Name + ": its Lab folder (" + name + ")");
                }
                Say((r.Existed ? "LAB FOLDER WAS ALREADY THERE" : "LAB FOLDER MADE") + "  //  " + (r.How == "cloud" ? "ONEDRIVE: " + OneDrive.Join(lab.Rel, name).ToUpperInvariant() : r.Local.ToUpperInvariant()));
                _board.Rescan();
            }
            catch (Exception ex) { Log.Write(p.Name + " lab folder: " + ex.Message, show: true); }
        }

        // ------------------------------------------------------------------ setup (Settings → The Lab, and the welcome)

        /// <summary>OneDrive sign-in + the Lab folder, as a panel the settings drawer and the welcome both show.</summary>
        private FrameworkElement LabSetup(Action changed)
        {
            var box = new StackPanel();
            var (accRow, accSet) = Step("");
            void Acc()
            {
                if (_odBusy) accSet("SIGNING IN  //  FINISH IN YOUR BROWSER (CANCEL BELOW)", Tone.Select, true);
                else if (OneDriveOn) accSet("ONEDRIVE  //  SIGNED IN AS " + _odUser.ToUpperInvariant() + "  (" + (Prefs.Value.LabDrive ?? "personal").ToUpperInvariant() + ")", Tone.Ok, false);
                else accSet("ONEDRIVE  //  NOT SIGNED IN", Tone.Dim, false);
            }
            Acc();
            box.Children.Add(accRow);
            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) };
            CancellationTokenSource cts = null;
            if (!OneDriveOn)
            {
                var sign = new CzButton(_odBusy ? "CANCEL" : "SIGN IN WITH MICROSOFT", null, "", primary: !_odBusy) { Margin = new Thickness(0, 0, 8, 8) };
                sign.Click = async () =>
                {
                    if (_odBusy) { cts?.Cancel(); return; }
                    _odBusy = true; Acc(); sign.SetLabel("CANCEL");
                    cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                    try
                    {
                        var who = await OneDrive.SignIn(cts.Token);
                        string drive = "personal";
                        try { drive = await OneDrive.DriveType() == "business" ? "business" : "personal"; } catch (Exception ex) { Log.Write("drive type: " + ex.Message); }
                        _odUser = who;
                        Prefs.Save(x => { x.OneDriveUser = who; if (x.LabPath == null || x.LabDrive != drive) { x.LabDrive = drive; } });
                        Say("ONEDRIVE  //  SIGNED IN AS " + who.ToUpperInvariant());
                    }
                    catch (OperationCanceledException) { Say("ONEDRIVE SIGN-IN CANCELLED"); }
                    catch (Exception ex) { Log.Write("onedrive sign-in: " + ex.Message, show: true); }
                    finally { _odBusy = false; cts?.Dispose(); cts = null; }
                    changed?.Invoke();
                };
                btns.Children.Add(sign);
            }
            else
            {
                btns.Children.Add(new CzButton("SIGN OUT", async () =>
                {
                    try { await OneDrive.SignOut(); } catch (Exception ex) { Log.Write("onedrive sign-out: " + ex.Message); }
                    _odUser = null; Prefs.Save(x => x.OneDriveUser = null); Say("ONEDRIVE  //  SIGNED OUT ON THIS PC"); changed?.Invoke();
                }, "") { Margin = new Thickness(0, 0, 8, 8) });
            }
            box.Children.Add(btns);

            // the Lab folder
            var lab = LabNow;
            var local = lab.Local();
            box.Children.Add(Cz.Mono("LAB FOLDER", 10, "CzTextDimBrush").Also(t => t.Margin = new Thickness(0, 10, 0, 6)));
            var where = lab.IsSet ? "ONEDRIVE / " + string.Join(" / ", OneDrive.Segments(lab.Rel)).ToUpperInvariant() : "NOT SET";
            box.Children.Add(Cz.Mono(where, 11.5, lab.IsSet ? "CzTextBrush" : "CzTextFaintBrush").Also(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 8); }));
            var lb = new WrapPanel();
            lb.Children.Add(new CzButton(lab.IsSet ? "CHANGE" : "CHOOSE", () => { ChooseLabFolder(); changed?.Invoke(); }, "", primary: !lab.IsSet) { Margin = new Thickness(0, 0, 8, 8) });
            if (local != null && Directory.Exists(local)) lb.Children.Add(new CzButton("OPEN", () => PluginHost.I?.OpenFolder(local), "") { Margin = new Thickness(0, 0, 8, 8) });
            box.Children.Add(lb);
            string state;
            if (!lab.IsSet) state = "Pick a folder inside OneDrive (make a new one in the picker if you like). Choosing it makes Ideas, Projects, Products, _Inbox, _Archive and _Catalyzer inside, and nothing else: no project goes in until you add it.";
            else if (local == null) state = "OneDrive isn't set up on this PC, so the Lab works through the cloud only (sign in above).";
            else if (!Directory.Exists(local)) state = "It isn't on this PC (yet): OneDrive may still be syncing it.";
            else if (!Pinned(local)) state = "Tip: in File Explorer, right-click it → Always keep on this device, so every project folder made in the cloud lands here too.";
            else state = "Kept on this device: project folders made in the cloud land here by themselves.";
            box.Children.Add(Note(state + (OneDriveOn ? "" : " Without sign-in, new Lab folders are made in the synced copy here and OneDrive takes them up.")));
            return box;
        }

        // ------------------------------------------------------------------ the Lab's settings and its root

        /// <summary>The settings: the TheLab repo's lab.json when it has them (they follow you across PCs), else this PC's copy.</summary>
        private void LoadLabSettings()
        {
            LabSettings s = null;
            try { s = LabRepo.ReadSettings(ProjectsRoot); } catch { }
            if (s == null && Prefs.Value.LabSettings is string j)
                try { s = LabSettings.FromJson(System.Text.Json.Nodes.JsonNode.Parse(j)); } catch (Exception ex) { Log.Write("lab settings: " + ex.Message); }
            LabSettings.Current = s ?? new LabSettings();
        }

        /// <summary>Keep a change: this PC's copy now, the TheLab repo at its next update (half a minute).</summary>
        private void SaveLabSettings()
        {
            Prefs.Save(x => x.LabSettings = LabSettings.Current.ToJson().ToJsonString());
            ApplySyncSettings();
            LabRepoSoon();
        }

        /// <summary>_Inbox (drop anything, sort later) and _Archive (retired and frozen projects) at the Lab's root.</summary>
        private void EnsureLabRoot()
        {
            var local = LabNow.Local();
            if (local == null || !Directory.Exists(local)) return;
            try { var made = Lab.LabV2.Ensure(local); if (made.Count > 0) Log.Write("the lab: made " + string.Join(", ", made), show: true); }
            catch (Exception ex) { Log.Write("lab root: " + ex.Message, show: true); }
        }

        /// <summary>Settings → The Lab → per type and sync.</summary>
        private string _labTypeShown = "music";
        private FrameworkElement LabSettingsEditor()
        {
            var box = new StackPanel();
            var S = LabSettings.Current;
            box.Children.Add(Cz.Mono("PER TYPE", 10, "CzTextDimBrush").Also(t => t.Margin = new Thickness(0, 12, 0, 6)));
            var chips = new WrapPanel();
            foreach (var lt in LabTypes.All.Where(x => !x.Container))
            {
                var id = lt.Id;
                chips.Children.Add(new CzButton(lt.Label.ToUpperInvariant(), () => { _labTypeShown = id; BuildSettings(); }, lt.Glyph, primary: _labTypeShown == id, height: 26) { Margin = new Thickness(0, 0, 6, 6) });
            }
            box.Children.Add(chips);
            var type = LabTypes.Find(_labTypeShown) ?? LabTypes.Find("music");
            box.Children.Add(Cz.Mono("HOME FOLDER IN THE LAB (E.G. MEDIA/MUSIC)", 10, "CzTextFaintBrush").Also(t => t.Margin = new Thickness(0, 8, 0, 4)));
            var (hRow, hBox) = Field("e.g. Media/Music", S.Home(type.Id), 34);
            hBox.LostKeyboardFocus += (s, e) =>
            {
                var v = hBox.Text.Trim().Replace('\\', '/').Trim('/');
                if (v == S.Home(type.Id)) return;
                if (v == "") { S.Homes.Remove(type.Id); SaveLabSettings(); Say(type.Label.ToUpperInvariant() + ": HOME BACK TO " + S.Home(type.Id).ToUpperInvariant()); return; }
                if (LabSettings.CleanHome(v) is not string ok) { Say("NOT A HOME FOLDER: UP TO 6 FOLDERS, NO \\ : * ? \" < > |, AND NONE STARTING WITH _ . [+]"); hBox.Text = S.Home(type.Id); return; }
                S.Homes[type.Id] = ok; SaveLabSettings();
                Say(type.Label.ToUpperInvariant() + " HOME  //  " + ok.ToUpperInvariant() + "  //  NEW PROJECTS GO HERE; MOVED ONES ARE OFFERED A MOVE");
            };
            box.Children.Add(hRow);
            if (type.Grouped)
            {
                var st = new WrapPanel { Margin = new Thickness(0, 6, 0, 2) };
                st.Children.Add(Cz.Mono("NEW ONES GO   ", 10, "CzTextFaintBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 6, 6); }));
                st.Children.Add(new CzButton("IN A GROUP", () => { S.Edit(type.Id).Storage = "group"; SaveLabSettings(); BuildSettings(); }, null, primary: S.Grouped(type.Id), height: 26) { Margin = new Thickness(0, 0, 6, 6) });
                st.Children.Add(new CzButton("IN THEIR OWN REPO", () => { S.Edit(type.Id).Storage = "repo"; SaveLabSettings(); BuildSettings(); }, null, primary: !S.Grouped(type.Id), height: 26) { Margin = new Thickness(0, 0, 6, 6) });
                box.Children.Add(st);
                var kd = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
                kd.Children.Add(Cz.Mono("NEW GROUPS BY   ", 10, "CzTextFaintBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 6, 6); }));
                foreach (var k in LabTypes.KindsOf(type.Id)) { var kk = k; kd.Children.Add(new CzButton(k.ToUpperInvariant(), () => { S.Edit(type.Id).Kind = kk; SaveLabSettings(); BuildSettings(); }, null, primary: S.Kind(type.Id) == k, height: 26) { Margin = new Thickness(0, 0, 6, 6) }); }
                box.Children.Add(kd);
            }
            box.Children.Add(Cz.Mono("STARTER FOLDERS (COMMAS)", 10, "CzTextFaintBrush").Also(t => t.Margin = new Thickness(0, 8, 0, 4)));
            var (fRow, fBox) = Field("e.g. Photos, CAD, Test logs", string.Join(", ", S.Folders(type.Id)), 34);
            fBox.LostKeyboardFocus += (s, e) => { var v = LabSettings.Split(fBox.Text); if (!v.SequenceEqual(S.Folders(type.Id))) { S.Edit(type.Id).Folders = v; SaveLabSettings(); Say(type.Label.ToUpperInvariant() + ": STARTER FOLDERS SAVED (NEW PROJECTS)"); } };
            box.Children.Add(fRow);
            if (type.Grouped)
            {
                box.Children.Add(Cz.Mono("GIT KEEPS, IN A GROUP (PATTERNS, COMMAS; ALWAYS: CATALYZER.JSON, *.MD)", 10, "CzTextFaintBrush").Also(t => t.Margin = new Thickness(0, 4, 0, 4)));
                var (tRow, tBox) = Field("e.g. *.bwproject, *.als, *.txt", string.Join(", ", S.Tracked(type.Id)), 34);
                tBox.LostKeyboardFocus += (s, e) => { var v = LabSettings.Split(tBox.Text); if (!v.SequenceEqual(S.Tracked(type.Id))) { S.Edit(type.Id).Tracked = v; SaveLabSettings(); Say(type.Label.ToUpperInvariant() + ": TRACKED FILES SAVED (NEW GROUPS; APPLY BELOW FOR EXISTING ONES)"); } };
                box.Children.Add(tRow);
                var existing = Groups(type.Id).ToList();
                if (existing.Count > 0)
                    box.Children.Add(new CzButton("APPLY TO " + existing.Count + " EXISTING GROUP(S)", async () =>
                    {
                        foreach (var g in existing)
                        {
                            var gr = new GroupRepo(g.Folder);
                            if (gr.RefreshAllowlist(type.Id)) await SyncGroup(g, "manual");
                        }
                        Say(type.Label.ToUpperInvariant() + ": TRACKED FILES UPDATED IN " + existing.Count + " GROUP(S) (YOUR OWN LINES KEPT)");
                    }, "\uE895", height: 28) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) });
            }
            box.Children.Add(new CzButton("RESET " + type.Label.ToUpperInvariant() + " TO DEFAULTS", () => { S.Types.Remove(type.Id); SaveLabSettings(); BuildSettings(); }, "\uE777", height: 26) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 8) });

            box.Children.Add(Cz.Mono("GROUP SYNC", 10, "CzTextDimBrush").Also(t => t.Margin = new Thickness(0, 12, 0, 6)));
            var every = new WrapPanel();
            foreach (var (m, label) in new[] { (0, "OFF"), (5, "5 MIN"), (10, "10 MIN"), (30, "30 MIN"), (60, "1 HOUR") })
            { var mm = m; every.Children.Add(new CzButton(label, () => { S.SyncMinutes = mm; SaveLabSettings(); BuildSettings(); }, null, primary: S.SyncMinutes == m, height: 26) { Margin = new Thickness(0, 0, 6, 6) }); }
            box.Children.Add(every);
            box.Children.Add(new CzToggle(S.SyncAtStart, v => { S.SyncAtStart = v; SaveLabSettings(); }, "Sync when The Lab starts (catches up after a crash)") { Margin = new Thickness(0, 6, 0, 6) });
            box.Children.Add(Cz.Mono("APPS WHOSE CLOSING TRIGGERS A SYNC (COMMAS)", 10, "CzTextFaintBrush").Also(t => t.Margin = new Thickness(0, 4, 0, 4)));
            var (aRow, aBox) = Field("e.g. Bitwig, Ableton, REAPER", string.Join(", ", S.SyncApps), 34);
            aBox.LostKeyboardFocus += (s, e) => { var v = LabSettings.Split(aBox.Text); if (!v.SequenceEqual(S.SyncApps)) { S.SyncApps = v; SaveLabSettings(); Say("SYNC APPS SAVED: " + string.Join(", ", v).ToUpperInvariant()); } };
            box.Children.Add(aRow);
            box.Children.Add(Note("These follow you to other PCs through the TheLab repo (when it exists). Starter folders apply to new projects; tracked files to new groups, and to existing ones with APPLY."));
            return box;
        }

        /// <summary>OneDrive's "Always keep on this device" (FILE_ATTRIBUTE_PINNED).</summary>
        private static bool Pinned(string dir) { try { return ((int)File.GetAttributes(dir) & 0x80000) != 0; } catch { return false; } }

        private void ChooseLabFolder()
        {
            var drive = Prefs.Value.LabDrive ?? "personal";
            var root = OneDrive.LocalRoot(drive);
            if (root == null) { Say("ONEDRIVE ISN'T SET UP ON THIS PC  //  INSTALL OR SIGN IN TO THE ONEDRIVE APP, THEN TRY AGAIN"); return; }
            var cur = LabNow.Local();
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "The Lab folder: a folder inside OneDrive", InitialDirectory = cur != null && Directory.Exists(cur) ? cur : root };
            if (dlg.ShowDialog(this) != true) return;
            var rel = OneDrive.ToRel(dlg.FolderName, root);
            if (rel == null) { Say("PICK A FOLDER INSIDE ONEDRIVE  //  " + root.ToUpperInvariant()); return; }
            if (rel == "") { Say("PICK (OR MAKE) A FOLDER INSIDE ONEDRIVE, NOT ONEDRIVE ITSELF"); return; }
            if (_board.Items.Any(x => dlg.FolderName.StartsWith(x.Folder + "\\", StringComparison.OrdinalIgnoreCase) || string.Equals(dlg.FolderName, x.Folder, StringComparison.OrdinalIgnoreCase)))
            { Say("THAT'S INSIDE A PROJECT'S REPO  //  THE LAB FOLDER MUST NOT BE IN A GIT REPO"); return; }
            Prefs.Save(x => x.LabPath = rel);
            EnsureLabRoot();
            Say("LAB FOLDER  //  ONEDRIVE / " + rel.ToUpperInvariant());
            _ = VerifyLabInCloud(rel);
            _board.Rescan();
        }

        private async Task VerifyLabInCloud(string rel)
        {
            if (!OneDriveOn) return;
            try
            {
                var it = await OneDrive.ItemByPath(rel);
                if (it == null) Say("THE LAB FOLDER ISN'T IN ONEDRIVE'S CLOUD YET  //  IS THE ONEDRIVE APP SYNCING?");
                else if (!it.IsFolder) Say("THAT'S A FILE IN ONEDRIVE, NOT A FOLDER");
            }
            catch (Exception ex) { Log.Write("lab verify: " + ex.Message); }
        }
    }
}
