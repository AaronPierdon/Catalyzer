using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Catalyzer.Lab;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// NEW PROJECT: every project starts here. One dialog (type, name, what it's for, what it sits inside, code or not,
    /// Lab folder, GitHub), then <see cref="LabCreate"/> does the work: every check first, then the repo from the
    /// principles' templates (by type), the first commit, the private GitHub repo and push, its topics, and its Lab
    /// folder in OneDrive. Then the Claude handoff: project instructions and the kickoff prompt, with COPY.
    /// </summary>
    public sealed partial class HubWindow
    {
        /// <summary>The principles folder: bundled with the install, or the Catalyzer repo's own (dev).</summary>
        private string PrinciplesDir()
        {
            var here = Path.Combine(AppContext.BaseDirectory, "principles");
            if (File.Exists(Path.Combine(here, "VERSION"))) return here;
            foreach (var p in _board.Items)
            {
                var d = Path.Combine(p.Folder, "principles");
                if (File.Exists(Path.Combine(d, "VERSION")) && Directory.Exists(Path.Combine(d, "templates"))) return d;
            }
            return null;
        }

        private bool _creating;

        private void NewProject() => NewProject(null);

        /// <summary>The dialog; <paramref name="inside"/> pre-picks the parent (from a card's menu).</summary>
        private void NewProject(Project inside)
        {
            var d = Dialog("New code project", 680, onEsc: null);
            d.Body.Children.Add(Para("A repo in the source folder, made from the principles' templates, with a kickoff for a chat. Add it to The Lab to keep its history in OneDrive. For anything that isn't code, use New Lab project.", 13.5));

            var lab = LabNow;
            var plan = new LabCreate.Plan { Type = "software", Code = true, Private = true, GitHub = LabSettings.Current.GitHubDefault("software"), LabFolder = false };   // 2.0.0: the Lab folder comes from ADD TO THE LAB
            bool addToLab = lab.IsSet && lab.Local() is string ll && Directory.Exists(ll);
            Project parent = inside;
            // R29: content types go in a group repo by default
            bool inGroup = false; Project grp = null; string newKind = null; bool overrideRed = false;
            if (inside != null && FactsOf(inside).Group != null) { grp = inside; parent = null; inGroup = true; plan.Type = FactsOf(inside).Type ?? plan.Type; plan.Code = false; }
            void DefaultGroup()
            {
                var t0 = LabTypes.Find(plan.Type);
                if (!LabSettings.Current.Grouped(t0.Id) || LabNow.Local() == null) { inGroup = false; grp = null; newKind = null; return; }
                inGroup = true;
                var groups = Groups(t0.Id).ToList();
                var dk = LabSettings.Current.Kind(t0.Id);
                grp = dk == "year" ? groups.FirstOrDefault(g => FactsOf(g).Group == "year" && Path.GetFileName(g.Folder) == DateTime.Now.Year.ToString())
                    : dk == "misc" ? groups.FirstOrDefault(g => FactsOf(g).Group == "misc")
                    : groups.OrderByDescending(g => g.Git?.LastWhen ?? DateTime.MinValue).FirstOrDefault();
                newKind = grp == null ? LabSettings.Current.Kind(t0.Id) : null;
            }

            // type
            var typeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed };   // 2.0.0: code projects are Software
            d.Body.Children.Add(typeRow);
            var typeHint = Para("", 12, "CzTextFaintBrush"); typeHint.Visibility = Visibility.Collapsed;
            d.Body.Children.Add(typeHint);

            // name, description
            d.Body.Children.Add(Caption("name (the repo's folder)"));
            var (nameRow, name) = Field("e.g. MOSS");
            d.Body.Children.Add(nameRow);
            d.Body.Children.Add(Caption("what it's for (one line)"));
            var (descRow, desc) = Field("e.g. An automated moss lab: sealed pods, cups as the product");
            d.Body.Children.Add(descRow);

            // where it's stored (content types): a group repo or its own
            var storeCap = Caption("stored");
            d.Body.Children.Add(storeCap);
            var storeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            d.Body.Children.Add(storeRow);
            var (groupNameRow, groupName) = Field("the group's name, e.g. Ambient");
            d.Body.Children.Add(groupNameRow);

            // parent
            var insideCap = Caption("inside");
            d.Body.Children.Add(insideCap);
            var parentBtn = new CzButton("", null, "", height: 30) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
            d.Body.Children.Add(parentBtn);

            // switches
            var toggles = new WrapPanel { Margin = new Thickness(0, 6, 0, 8) };
            d.Body.Children.Add(toggles);
            var where = Cz.Mono("", 10, "CzTextFaintBrush"); where.TextWrapping = TextWrapping.Wrap; where.Margin = new Thickness(0, 0, 0, 8);
            d.Body.Children.Add(where);
            var steps = new StackPanel(); d.Body.Children.Add(steps);

            void Refresh()
            {
                var t = LabTypes.Find(plan.Type);
                typeRow.Children.Clear();
                foreach (var lt in LabTypes.All)
                {
                    var x = lt;
                    typeRow.Children.Add(new CzButton(lt.Label.ToUpperInvariant(), () =>
                    {
                        plan.Type = x.Id; plan.Code = x.CodeByDefault; plan.GitHub = LabSettings.Current.GitHubDefault(x.Id);
                        DefaultGroup();
                        Refresh();
                    }, lt.Glyph, primary: lt.Id == plan.Type, height: 30, tip: lt.Hint.ToUpperInvariant()) { Margin = new Thickness(0, 0, 8, 8) });
                }
                var sf = LabSettings.Current.Folders(t.Id);
                typeHint.Text = t.Label + ": " + t.Hint + "." + (t.Container ? " It holds other projects; its own repo keeps their shared notes and plans." : sf.Count > 0 ? " Its Lab folder starts with " + string.Join(", ", sf) + "." : "");
                parentBtn.SetLabel(parent == null ? "NOT INSIDE ANOTHER PROJECT  ▾" : "INSIDE " + parent.Name.ToUpperInvariant() + "  ▾");
                // storage
                storeRow.Children.Clear();
                bool canGroup = t.Grouped && LabNow.Local() != null;
                storeCap.Visibility = storeRow.Visibility = canGroup ? Visibility.Visible : Visibility.Collapsed;
                if (canGroup)
                {
                    storeRow.Children.Add(new CzButton("IN A GROUP", () => { if (!inGroup) { DefaultGroup(); } Refresh(); }, "\uE8F1", primary: inGroup, height: 30, tip: "A FOLDER IN A GROUP REPO (NO REPO OF ITS OWN)") { Margin = new Thickness(0, 0, 8, 8) });
                    storeRow.Children.Add(new CzButton("ITS OWN REPO", () => { inGroup = false; grp = null; newKind = null; Refresh(); }, "\uE8B7", primary: !inGroup, height: 30) { Margin = new Thickness(0, 0, 16, 8) });
                    if (inGroup)
                    {
                        var gb = new CzButton(grp != null ? grp.Name.ToUpperInvariant() + "  ▾" : "NEW " + newKind.ToUpperInvariant() + " GROUP  ▾", null, LabTypes.Find(plan.Type).Glyph, height: 30) { Margin = new Thickness(0, 0, 8, 8) };
                        gb.Click = () =>
                        {
                            var items = Groups(t.Id).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Select(g => { var gg = g; return new CzMenu.Item { Text = g.Name, Glyph = t.Glyph, Hint = FactsOf(g).Group, Check = grp == g, Click = () => { grp = gg; newKind = null; Refresh(); } }; }).ToList();
                            items.Add(new CzMenu.Item { Separator = true });
                            foreach (var k in LabTypes.KindsOf(t.Id)) { var kk = k; items.Add(new CzMenu.Item { Text = "New " + k + " group", Glyph = "\uE710", Hint = k == "year" ? DateTime.Now.Year.ToString() : k == "misc" ? "Misc (one per type)" : "name it below", Check = grp == null && newKind == k, Click = () => { grp = null; newKind = kk; groupName.Text = kk == "year" ? DateTime.Now.Year.ToString() : kk == "misc" ? "Misc" : ""; Refresh(); } }); }
                            new CzMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }.Show(gb, "GROUP", items);
                        };
                        storeRow.Children.Add(gb);
                    }
                }
                if (inGroup && grp == null && newKind != null && groupName.Text == "") groupName.Text = newKind == "year" ? DateTime.Now.Year.ToString() : newKind == "misc" ? "Misc" : "";
                groupNameRow.Visibility = inGroup && grp == null && newKind != "misc" ? Visibility.Visible : Visibility.Collapsed;
                insideCap.Visibility = parentBtn.Visibility = Visibility.Collapsed;   // 2.0.0: parents live in The Lab's folders
                toggles.Children.Clear();
                if (inGroup)
                {
                    var gn = string.IsNullOrWhiteSpace(groupName.Text) ? "<GROUP>" : groupName.Text.Trim();
                    var gname = grp?.Name ?? LabTypes.GroupRepoName(t.Id, newKind ?? "misc", gn);
                    var n0 = string.IsNullOrWhiteSpace(name.Text) ? "<NAME>" : name.Text.Trim();
                    var gpath = grp != null ? FactsOf(grp).Lab : LabTypes.GroupPath(t.Id, newKind ?? "misc", gn);
                    where.Text = "FOLDER  ONEDRIVE / " + string.Join(" / ", OneDrive.Segments(lab.Rel)).ToUpperInvariant() + " / " + (gpath ?? "").ToUpperInvariant().Replace("/", " / ") + " / " + n0.ToUpperInvariant() +
                                 "\nREPO    " + gname.ToUpperInvariant() + (grp == null ? "  (NEW, PRIVATE ON GITHUB)" : "") + "  //  GIT KEEPS ITS NOTES AND PROJECT FILES; EVERYTHING ELSE STAYS IN ONEDRIVE";
                    return;
                }
                if (t.Id != "software") toggles.Children.Add(new CzToggle(plan.Code, v => { plan.Code = v; if (!v) plan.GitHub = false; Refresh(); }, "Has code") { Margin = new Thickness(0, 0, 24, 8), ToolTip = "ADDS SRC, TOOLS, ARCHITECTURE AND THE BUILD / INSTALL BUTTONS" });
                if (lab.IsSet) toggles.Children.Add(new CzToggle(addToLab, v => { addToLab = v; Refresh(); }, "Add to The Lab") { Margin = new Thickness(0, 0, 24, 8), ToolTip = "ITS HISTORY IN ONEDRIVE  //  THE LAB\\PROJECTS\\SOFTWARE\\<NAME>" });
                if (LabSettings.GitHubAllowed(t.Id, plan.Code)) toggles.Children.Add(new CzToggle(plan.GitHub, v => { plan.GitHub = v; Refresh(); }, "Also on GitHub") { Margin = new Thickness(0, 0, 24, 8), ToolTip = "CODE ONLY: TO SHOW IT OFF OR WORK ON IT FROM THE CLOUD  //  THE VAULT BACKS IT UP EITHER WAY" });
                else plan.GitHub = false;
                if (plan.GitHub) toggles.Children.Add(new CzToggle(plan.Private, v => plan.Private = v, "Private") { Margin = new Thickness(0, 0, 24, 8) });
                var n = string.IsNullOrWhiteSpace(name.Text) ? "<NAME>" : name.Text.Trim().ToUpperInvariant();
                where.Text = "REPO  " + Path.Combine(ProjectsRoot, n).ToUpperInvariant() +
                    "\nLAB   " + (addToLab ? "THE LAB \\ PROJECTS \\ " + LabV2.CategoryPath("software").ToUpperInvariant() + " \\ " + n + "  (ITS HISTORY IN ONEDRIVE)" : lab.IsSet ? "NOT IN THE LAB (ADD IT LATER FROM ITS CARD)" : "NOT IN THE LAB  //  SETTINGS → THE LAB SETS ONE UP");
                var own = _board.Items.Count(x => FactsOf(x) is var xf && string.Equals(xf.Type, t.Id) && xf.Group == null && Directory.Exists(Path.Combine(x.Folder, ".git"))) + Groups(t.Id).Count();
                var lvl = LabTypes.RepoLevel(own + 1);
                if (lvl > 0)
                {
                    where.Text += "\n" + (lvl == 2 ? "RED: " : "HEADS UP: ") + (own + 1) + " " + t.Label.ToUpperInvariant() + " REPOS" + (t.Grouped ? "  //  PUT IT IN A GROUP INSTEAD" : "");
                    if (lvl == 2) toggles.Children.Add(new CzToggle(overrideRed, v => overrideRed = v, "Make it anyway") { Margin = new Thickness(0, 0, 24, 8), ToolTip = "PAST " + LabTypes.RepoRed + " REPOS OF ONE TYPE: A DELIBERATE OVERRIDE" });
                }
            }
            name.TextChanged += (s, e) => Refresh();
            groupName.TextChanged += (s, e) => Refresh();
            if (!inGroup) DefaultGroup();
            parentBtn.Click = () =>
            {
                var items = new List<CzMenu.Item> { new CzMenu.Item { Text = "Not inside another project", Glyph = "", Check = parent == null, Click = () => { parent = null; Refresh(); } } };
                foreach (var x in _board.Items.Where(x => FactsOf(x).Group == null).Concat(_members).OrderBy(x => LabTypes.Find(FactsOf(x).Type) is LabType lt && (lt.Container || lt.Id == "business" || lt.Id == "organization") ? 0 : 1).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var target = x; var xf = FactsOf(x);
                    items.Add(new CzMenu.Item { Text = x.Name, Glyph = LabTypes.Find(xf.Type)?.Glyph ?? "", Hint = LabTypes.LabelOf(xf.Type)?.ToLowerInvariant(), Check = parent == x, Click = () => { parent = target; Refresh(); } });
                }
                new CzMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }.Show(parentBtn, "INSIDE", items);
            };
            Refresh();

            d.Buttons.Children.Add(Btn("CANCEL", () => { if (!_creating) d.Close(); }));
            var go = Btn("CREATE", null, "", primary: true);
            d.Buttons.Children.Add(go);
            Dispatcher.BeginInvoke(new Action(() => name.Focus()), System.Windows.Threading.DispatcherPriority.Input);

            go.Click = async () =>
            {
                if (_creating) return;
                steps.Children.Clear();
                var lines = new Dictionary<string, Action<string, Tone, bool>>();
                void Show(string key, string text, Tone tone, bool busy)
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (!lines.TryGetValue(key, out var set)) { var (row, s) = Step(""); steps.Children.Add(row); lines[key] = set = s; }
                        set(text, tone, busy);
                    });
                }
                plan.Name = name.Text.Trim(); plan.Description = desc.Text.Trim();
                plan.SourceRoot = ProjectsRoot; plan.PrinciplesDir = PrinciplesDir(); plan.Lab = lab;
                plan.SignedInToOneDrive = OneDriveOn;
                plan.TakenIds = _board.Items.Select(x => FactsOf(x).Id).Where(x => x != null).ToList();
                if (plan.Type == "software") plan.Code = true;
                if (!LabSettings.GitHubAllowed(plan.Type, plan.Code)) plan.GitHub = false;

                if (!inGroup && toggles.Children.OfType<CzToggle>().Any() && LabTypes.RepoLevel(_board.Items.Count(x => FactsOf(x) is var xf && xf.Type == plan.Type && xf.Group == null) + Groups(plan.Type).Count() + 1) == 2 && !overrideRed)
                { Show("check", "PAST " + LabTypes.RepoRed + " " + LabTypes.LabelOf(plan.Type).ToUpperInvariant() + " REPOS  //  PUT IT IN A GROUP, OR SWITCH 'MAKE IT ANYWAY' ON", Tone.Warn, false); return; }
                _creating = true; go.IsEnabled = false;
                if (inGroup)
                {
                    try { await CreateInGroup(plan, grp, newKind, groupName.Text.Trim(), Show, d); }
                    catch (Exception ex) { Show("error", ex.Message.ToUpperInvariant(), Tone.Danger, false); }
                    finally { _creating = false; go.IsEnabled = true; }
                    return;
                }
                try
                {
                    // the parent needs an id before the child can name it
                    plan.Parent = null;
                    if (parent != null)
                    {
                        var pf = FactsOf(parent);
                        if (pf.Id == null)
                        {
                            if (!Confirmable(parent)) { Show("check", "CAN'T GIVE " + parent.Name.ToUpperInvariant() + " A LAB ID (SEE THE FOOTER)", Tone.Warn, false); return; }
                            var pid = LabTypes.NewId(parent.Name, plan.TakenIds.Append(LabTypes.Slug(plan.Name)));
                            LabManifest.Set(parent.Folder, new Dictionary<string, JsonNode> { [LabManifest.KeyId] = pid });
                            Show("parent", "GAVE " + parent.Name.ToUpperInvariant() + " ITS LAB ID: " + pid.ToUpperInvariant(), Tone.Ok, false);
                            await CommitManifest(parent, parent.Name + ": a Lab id (" + pid + ")");
                            pf.Id = pid;
                            plan.TakenIds = plan.TakenIds.Append(pid).ToList();
                        }
                        plan.Parent = pf.Id;
                    }
                    plan.Parents = _board.Items.Concat(_members).Select(x => (x, f: FactsOf(x))).Where(t => t.f.Id != null).GroupBy(t => t.f.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().x.Name, StringComparer.OrdinalIgnoreCase);
                    if (plan.Parent != null && !plan.Parents.ContainsKey(plan.Parent)) ((Dictionary<string, string>)plan.Parents)[plan.Parent] = parent.Name;

                    if (plan.GitHub && Prefs.Value.GitHubLogin == null)
                    {
                        Show("check", "CHECKING GITHUB...", Tone.Select, true);
                        try { var login = await GitHub.Login(); Prefs.Save(p => p.GitHubLogin = login); }
                        catch (Exception ex) { Show("check", "GITHUB: " + ex.Message.ToUpperInvariant() + "  //  OR SWITCH 'ON GITHUB' OFF", Tone.Warn, false); return; }
                    }

                    var run = new LabCreate(plan, Show);
                    var o = await run.Run(GitHub.Has, GitHub.Create, GitHub.SetLabTopics);
                    foreach (var w in o.Warnings) Log.Write("new project " + plan.Name + ": " + w);
                    if (!o.Ok)
                    {
                        if (o.Folder != null && Directory.Exists(o.Folder))
                            steps.Children.Add(Para("What's done stays done (nothing is undone or deleted). Fix the cause, then finish by hand or ask a chat; the folder is " + o.Folder + ".", 12, "CzTextFaintBrush"));
                        return;
                    }
                    Log.Write("new project " + plan.Name + " (" + plan.Type + ") at " + o.Folder + (o.GitHubUrl != null ? " / " + o.GitHubUrl : "") + (o.LabHow != null ? " / lab " + o.LabHow : ""), show: true);
                    Prefs.Save(x => { if (!x.Extra.Contains(o.Folder, StringComparer.OrdinalIgnoreCase)) x.Extra.Add(o.Folder); });   // it's yours: on the board
                    _board.Rescan();
                    if (addToLab && LabNow.Local() is string lroot && Directory.Exists(lroot))
                    {
                        var ar = await LabV2.AddRepo(o.Folder, lroot, plan.Description);
                        Log.Write(plan.Name + ": " + ar.Say, show: true);
                        _board.Rescan();
                    }
                    d.Close();
                    Handoff(plan.Name, plan.Description, o.Folder, o.GitHubUrl, o.Version, plan.Code, LabTypes.LabelOf(plan.Type), o.Warnings);
                }
                catch (Exception ex) { Show("error", ex.Message.ToUpperInvariant(), Tone.Danger, false); }
                finally
                {
                    _creating = false;
                    if (steps.Children.Count > 0 && _dialogHost.Visibility == Visibility.Visible) { go.IsEnabled = true; }
                }
            };
        }

        /// <summary>NEW PROJECT in a group (R29): make the group first if it's new (its OneDrive folder, git directory, GitHub
        /// repo), then the member folder, then sync (commit + push).</summary>
        private async Task CreateInGroup(LabCreate.Plan plan, Project grp, string newKind, string groupName, LabCreate.Progress show, DialogParts d)
        {
            if (LabTypes.MemberNameProblem(plan.Name) is string np) { show("check", np, Tone.Warn, false); return; }
            var t = LabTypes.Find(plan.Type);
            string work = grp?.Folder;
            var taken = plan.TakenIds.ToList();
            foreach (var g in Groups()) foreach (var m in new GroupRepo(g.Folder).Members(true)) if (LabManifest.Read(GroupRepo.ReadExtra(m)).Id is string mid) taken.Add(mid);
            if (grp == null)
            {
                var made = await GroupRepo.Create(new GroupRepo.Spec { Type = t.Id, Group = groupName, Kind = newKind, SourceRoot = ProjectsRoot, Lab = LabNow, TakenIds = taken, GitHub = false }, show);   // OneDrive first: groups never go on GitHub
                if (!made.Ok) return;
                work = made.WorkTree; taken.Add(made.Id);
                foreach (var w in made.Warnings) Log.Write("group " + made.RepoName + ": " + w);
            }
            show("member", "ADDING " + plan.Name.ToUpperInvariant() + "...", Tone.Select, true);
            var (ok, id, dir, say) = await new GroupRepo(work).AddMember(plan.Name, plan.Description, taken);
            if (!ok) { show("member", say, Tone.Warn, false); return; }
            show("member", plan.Name.ToUpperInvariant() + " IS IN " + Path.GetFileName(work).ToUpperInvariant() + "  //  " + say, Tone.Ok, false);
            Log.Write("new " + t.Id + " " + plan.Name + " in " + work + ": " + say, show: true);
            var gp = _board.Items.FirstOrDefault(x => string.Equals(x.Folder, work, StringComparison.OrdinalIgnoreCase));
            if (gp != null) _ = BackupOne(gp);
            _board.Rescan();
            LabRepoSoon();
            d.Close();
            PluginHost.I?.OpenFolder(dir);
        }

        /// <summary>After NEW PROJECT: what to paste into Claude, with COPY buttons, and the few clicks that remain.</summary>
        private void Handoff(string name, string what, string dir, string url, string version, bool code = true, string type = "Software", IList<string> warnings = null)
        {
            var gh = url != null ? url.Replace("https://", "") : "(not on GitHub yet)";
            var instructions =
                "Project repo: " + gh + " (PC: " + dir + ")\n" +
                "Rules: Catalyzer Development Principles, github.com/AaronPierdon/Catalyzer/tree/main/principles\n" +
                "(PC: " + Path.Combine(ProjectsRoot, "Catalyzer", "principles") + ")\n\n" +
                "Read CLAUDE.md first and follow it: it's this project's instructions." + (code ? " Check the Catalyzer link before running anything." : "") + " " +
                "End every piece of work by updating HANDOFF (and SUMMARY" + (code ? " / ARCHITECTURE" : "") + " / ROADMAP if they changed), committing and pushing. " +
                "Never edit docs/NOTES.md: it's mine.";
            var kickoff = code
                ? "This is the first chat for " + name + ": " + (what == "" ? "(tell Claude what it's for)" : what) + "\n" +
                  "The Lab already made the repo from the principles' templates (" + version + "), pushed it" + (url != null ? " to " + gh : "") + ", and gave it a card.\n" +
                  "- Read the principles: README, 04-WORKFLOW, 05-RULES, 07-APP-REPO (\"Wiring an app to Catalyzer\").\n" +
                  "- Fill in SUMMARY from what I said (ask me what you need), then CLAUDE.md, ARCHITECTURE, ROADMAP and the tools\\ scripts for the stack we pick.\n" +
                  "- Ask me to click LINK on the " + name + " card, check it with --status, and run the first build through it.\n" +
                  "- Update HANDOFF, commit and push.\n" +
                  "- Then give me the Morning brief to schedule from inside this project (principles PROMPTS → Morning brief)."
                : "This is the first chat for " + name + ", a " + type?.ToLowerInvariant() + " project in The Lab: " + (what == "" ? "(tell Claude what it's for)" : what) + "\n" +
                  "The Lab made its repo from the principles' templates (" + version + "), pushed it" + (url != null ? " to " + gh : "") + ", and gave it a Lab folder in OneDrive for files.\n" +
                  "- Read CLAUDE.md, then the principles README and 05-RULES.\n" +
                  "- Fill in SUMMARY and ROADMAP from what I said (ask me what you need); if I've got notes or a Claude doc about it, I'll paste or link them and you distill them in.\n" +
                  "- Update HANDOFF, commit and push (ask me to click LINK on the " + name + " card for git).";

            var d = Dialog(name + " is ready", 720, onEsc: null);
            d.Body.Children.Add(Para("The repo, the docs and the first commit are done" + (url != null ? ", and it's on GitHub" : "") + ". Now Claude, in about a minute:", 13.5, "CzTextBrush"));
            if (warnings != null) foreach (var w in warnings) d.Body.Children.Add(Para("Heads up: " + w, 12.5, "CzWarnBrush"));
            var how = new[]
            {
                "In the Claude desktop app on this PC: Projects → New project → name it " + name + " → add the folder " + dir + ".",
                "Paste the PROJECT INSTRUCTIONS below into the project's instructions.",
                "Start a chat in the project, paste the KICKOFF, send.",
                "Click LINK on the " + name + " card when the chat asks.",
            };
            for (int i = 0; i < how.Length; i++) d.Body.Children.Add(Para((i + 1) + ".  " + how[i], 13));
            void Block(string label, string text)
            {
                var head = new Grid { Margin = new Thickness(0, 10, 0, 6) };
                head.Children.Add(Caption(label));
                var copy = new CzButton("COPY", null, "", height: 26) { HorizontalAlignment = HorizontalAlignment.Right };
                copy.Click = () => { try { Clipboard.SetText(text); copy.SetLabel("COPIED"); Say(label.ToUpperInvariant() + " COPIED"); } catch (Exception ex) { Log.Write("copy: " + ex.Message, show: true); } };
                head.Children.Add(copy);
                d.Body.Children.Add(head);
                var box = Cz.Mono(text, 10.5, "CzTextBrush"); box.TextWrapping = TextWrapping.Wrap; box.Margin = new Thickness(10, 0, 0, 6);
                d.Body.Children.Add(box);
            }
            Block("project instructions", instructions);
            Block("kickoff", kickoff);
            d.Buttons.Children.Add(Btn("OPEN FOLDER", () => Launch.Shell("explorer.exe", "\"" + dir + "\""), ""));
            if (url != null) d.Buttons.Children.Add(Btn("GITHUB", () => Launch.Url(url), ""));
            d.Buttons.Children.Add(Btn("DONE", d.Close, primary: true));
        }
    }
}
