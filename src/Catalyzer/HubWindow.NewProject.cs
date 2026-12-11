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
    /// NEW CODE PROJECT: a repo in the source folder from the principles' templates, its first commit, GitHub if asked,
    /// then ADD TO THE LAB if switched on (<see cref="LabV2.AddRepo"/>). <see cref="LabCreate"/> does the work: every
    /// check first. Then the Claude hand-off: project instructions and the kickoff prompt, with COPY. Projects that
    /// aren't code are made with NEW LAB PROJECT (HubWindow.LabV2.cs).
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

        /// <summary>NEW CODE PROJECT. 2.19.1: NEW LAB PROJECT's SOFTWARE hands over here with what was already typed.</summary>
        private void NewProject() => NewProject(null, null, null);
        private void NewProject(string startName, string startDesc, string startGroup)
        {
            var d = Dialog("New code project", 680, onEsc: null);
            d.Body.Children.Add(Para("A software project in the source folder, made from the principles' templates, with a kickoff for a chat. Add it to The Lab to keep its history in OneDrive. For anything that isn't code, use New Lab project.", 13.5));
            var lab = LabNow;
            bool labHere = lab.IsSet && lab.Local() is string ll && Directory.Exists(ll);
            var plan = new LabCreate.Plan { Type = "software", Code = true, Private = true, GitHub = LabSettings.Current.GitHubDefault("software") };
            bool addToLab = labHere;
            string groupId = startGroup;

            d.Body.Children.Add(Caption("name (its folder)"));
            var (nameRow, name) = Field("e.g. MOSS Controller", startName ?? "");
            d.Body.Children.Add(nameRow);
            d.Body.Children.Add(Caption("what it's for (one line)"));
            var (descRow, desc) = Field("e.g. Runs the moss pods: fans, mist, light", startDesc ?? "");
            d.Body.Children.Add(descRow);
            var toggles = new WrapPanel { Margin = new Thickness(0, 6, 0, 8) };
            d.Body.Children.Add(toggles);
            if (labHere) { d.Body.Children.Add(Caption("group (in the lab)")); d.Body.Children.Add(GroupPickButton(() => groupId, id => groupId = id)); }
            var where = Cz.Mono("", 10, "CzTextFaintBrush"); where.TextWrapping = TextWrapping.Wrap; where.Margin = new Thickness(0, 0, 0, 8);
            d.Body.Children.Add(where);
            var steps = new StackPanel(); d.Body.Children.Add(steps);

            void Refresh()
            {
                toggles.Children.Clear();
                if (labHere) toggles.Children.Add(new CzToggle(addToLab, v => { addToLab = v; Refresh(); }, "Add to The Lab") { Margin = new Thickness(0, 0, 24, 8), ToolTip = "ITS HISTORY IN ONEDRIVE: THE LAB\\PROJECTS\\SOFTWARE\\<NAME>" });
                toggles.Children.Add(new CzToggle(plan.GitHub, v => { plan.GitHub = v; Refresh(); }, "Also on GitHub") { Margin = new Thickness(0, 0, 24, 8), ToolTip = "ONLY TO PUBLISH IT  //  YOU CAN PUBLISH LATER FROM ITS GIT WINDOW" });
                if (plan.GitHub) toggles.Children.Add(new CzToggle(plan.Private, v => plan.Private = v, "Private") { Margin = new Thickness(0, 0, 24, 8) });
                var n = string.IsNullOrWhiteSpace(name.Text) ? "<NAME>" : name.Text.Trim();
                where.Text = "HERE  " + Path.Combine(ProjectsRoot, n).ToUpperInvariant() +
                    "\nLAB   " + (addToLab && labHere ? "THE LAB \\ PROJECTS \\ " + LabV2.CategoryPath("software").ToUpperInvariant() + " \\ " + n.ToUpperInvariant() + "  (ITS HISTORY IN ONEDRIVE)" : labHere ? "NOT IN THE LAB (ADD IT LATER FROM ITS CARD)" : "NOT IN THE LAB  //  SETTINGS → THE LAB SETS ONE UP");
            }
            name.TextChanged += (s, e) => Refresh();
            Refresh();

            d.Buttons.Children.Add(Btn("CANCEL", d.Close));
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
                        if (!lines.TryGetValue(key, out var set)) { var (row, st) = Step(""); steps.Children.Add(row); lines[key] = set = st; }
                        set(text, tone, busy);
                    });
                }
                plan.Name = name.Text.Trim(); plan.Description = desc.Text.Trim();
                plan.SourceRoot = ProjectsRoot; plan.PrinciplesDir = PrinciplesDir();
                _creating = true; go.IsEnabled = false;
                try
                {
                    if (plan.GitHub && Prefs.Value.GitHubLogin == null)
                    {
                        Show("check", "CHECKING GITHUB...", Tone.Select, true);
                        try { var login = await GitHub.Login(); Prefs.Save(p => p.GitHubLogin = login); }
                        catch (Exception ex) { Show("check", "GITHUB: " + ex.Message.ToUpperInvariant() + "  //  OR SWITCH 'ALSO ON GITHUB' OFF", Tone.Warn, false); return; }
                    }
                    var o = await new LabCreate(plan, Show).Run(GitHub.Has, GitHub.Create);
                    foreach (var w in o.Warnings) Log.Write("new project " + plan.Name + ": " + w);
                    if (!o.Ok)
                    {
                        if (o.Folder != null && Directory.Exists(o.Folder))
                            steps.Children.Add(Para("What's done stays done (nothing is undone or deleted). Fix the cause, then finish by hand or ask a chat; the folder is " + o.Folder + ".", 12, "CzTextFaintBrush"));
                        return;
                    }
                    Log.Write("new code project " + plan.Name + " at " + o.Folder + (o.GitHubUrl != null ? " / " + o.GitHubUrl : ""), show: true);
                    Prefs.Save(x => { if (!x.Extra.Contains(o.Folder, StringComparer.OrdinalIgnoreCase)) x.Extra.Add(o.Folder); });
                    if (addToLab && LabNow.Local() is string lroot && Directory.Exists(lroot))
                    {
                        Show("lab", "ADDING IT TO THE LAB...", Tone.Select, true);
                        var ar = await LabV2.AddRepo(o.Folder, lroot, plan.Description, "software", groupId);
                        Show("lab", ar.Say, ar.Ok ? Tone.Ok : Tone.Warn, false);
                        if (!ar.Ok) o.Warnings.Add("The Lab: " + ar.Say);
                    }
                    _board.Rescan();
                    d.Close();
                    Handoff(plan.Name, plan.Description, o.Folder, o.GitHubUrl, o.Version, o.Warnings);
                }
                catch (Exception ex) { Show("error", ex.Message.ToUpperInvariant(), Tone.Danger, false); }
                finally { _creating = false; go.IsEnabled = true; }
            };
        }

        /// <summary>After NEW PROJECT: what to paste into Claude, with COPY buttons, and the few clicks that remain.</summary>
        private void Handoff(string name, string what, string dir, string url, string version, IList<string> warnings = null)
        {
            const bool code = true;
            var gh = url != null ? url.Replace("https://", "") : "(not on GitHub yet)";
            var instructions =
                "Project repo: " + gh + " (PC: " + dir + ")\n" +
                "Rules: Catalyzer Development Principles, github.com/AaronPierdon/Catalyzer/tree/main/principles\n" +
                "(PC: " + Path.Combine(ProjectsRoot, "Catalyzer", "principles") + ")\n\n" +
                "Read CLAUDE.md first and follow it: it's this project's instructions." + (code ? " Check the Catalyzer link before running anything." : "") + " " +
                "End every piece of work by updating HANDOFF (and SUMMARY" + (code ? " / ARCHITECTURE" : "") + " / ROADMAP if they changed), committing and pushing. " +
                "Never edit docs/NOTES.md: it's mine.";
            var kickoff =
                  "This is the first chat for " + name + ": " + (what == "" ? "(tell Claude what it's for)" : what) + "\n" +
                  "Catalyzer made the repo from the principles' templates (" + version + ")" + (url != null ? " and pushed it to " + gh : "") + ", and gave it a card.\n" +
                  "- Read the principles: README, 04-WORKFLOW, 05-RULES, 07-APP-REPO (\"Wiring an app to Catalyzer\").\n" +
                  "- Fill in SUMMARY from what I said (ask me what you need), then CLAUDE.md, ARCHITECTURE, ROADMAP and the tools\\ scripts for the stack we pick.\n" +
                  "- Ask me to click LINK on the " + name + " card, check it with --status, and run the first build through it.\n" +
                  "- Update HANDOFF and commit. If it's in The Lab, push only to GitHub with git push origin HEAD (if there is one); Catalyzer saves to OneDrive.\n" +
                  "- Then give me the Morning brief to schedule from inside this project (principles PROMPTS → Morning brief).";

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
