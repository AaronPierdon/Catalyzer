using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Catalyzer.Lab;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// BRING THEM ALL IN (2.18, Settings → Source folders): every software project in the source folders, into the Lab,
    /// and wired to GitHub, in one slide-up you review first.
    ///   GitHub, per project: its remote already (LINKED); else a repo of yours with the same name is looked up and its
    ///   history compared with this one (fetched into a throwaway place, nothing changes):
    ///     SAME PROJECT (they share history, or GitHub's is empty): LINK it (the remote is added; sync it from its card);
    ///     DIFFERENT PROJECT (no shared history): a warning, and CREATE under another name, off until you tick it;
    ///     NOT ON GITHUB: CREATE (on when "new code projects go on GitHub" is on).
    /// Nothing runs until GO; each project shows its own result, and one that fails doesn't stop the rest.
    /// </summary>
    public partial class HubWindow
    {
        private sealed class BringRow
        {
            public Project P;
            public bool InLab, AddLab, DoGitHub;
            public string State = "none";   // linked, other, same, empty, different, none, unknown, signedout
            public GitHub.Repo Match;
            public string GhName;
            public Action<string, Tone, bool> Set;
        }

        private static string RepoName(string name) => Regex.Replace(name ?? "", @"[^A-Za-z0-9._-]", "-");

        /// <summary>Does this repo share history with the GitHub one? (true, false), or null when it can't tell. Empty GitHub repo = "empty".</summary>
        internal static async Task<string> Compare(string folder, string url)
        {
            var refs = new List<string>();
            try
            {
                var f = await GitHub.Git(folder, "fetch -q --no-tags \"" + url + "\" \"+refs/heads/*:refs/cz-probe/*\"", 300000);
                if (f.code != 0) return "unknown";
                var list = await GitHub.Git(folder, "for-each-ref --format=%(refname) refs/cz-probe");
                refs = list.output.Split('\n').Select(x => x.Trim()).Where(x => x.StartsWith("refs/cz-probe/")).ToList();
                if (refs.Count == 0) return "empty";
                foreach (var r in refs)
                {
                    var mb = await GitHub.Git(folder, "merge-base HEAD " + r);
                    if (mb.code == 0 && mb.output.Trim().Length >= 7) return "same";
                }
                return "different";
            }
            catch { return "unknown"; }
            finally { foreach (var r in refs) { try { await GitHub.Git(folder, "update-ref -d " + r); } catch { } } }
        }

        private void BringThemIn()
        {
            var lab = LabNow.Local();
            bool labOk = lab != null && Directory.Exists(lab);
            var projects = _board.Items.Where(p => p.Origin != "lab" && IsRepo(p) && p.Git != null && p.Git.IsRepo).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (projects.Count == 0) { Say("NO SOFTWARE PROJECTS WITH GIT IN THE SOURCE FOLDERS YET"); return; }
            var S = LabSettings.Current;
            bool priv = S.PrivateRepos;
            var d = Dialog("Bring them all in", 980, onEsc: null);
            d.Body.Children.Add(Para(projects.Count + " software project(s) in your source folders. Each one can go into the Lab (its history saved in OneDrive) and onto GitHub. Look it over, change what you like, then GO." + (labOk ? "" : " The Lab folder isn't set, so only GitHub can be done here (Settings → The Lab)."), 13.5, "CzTextBrush"));
            var (lookRow, look) = Step("");
            d.Body.Children.Add(lookRow);
            var table = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            d.Body.Children.Add(table);
            d.Body.Children.Add(new CzToggle(priv, v => priv = v, "New repos are private") { Margin = new Thickness(0, 4, 0, 4) });
            d.Buttons.Children.Add(Btn("NOT NOW", d.Close));
            var go = Btn("GO", null, "", primary: true); go.IsEnabled = false;
            d.Buttons.Children.Add(go);
            var rows = projects.Select(p => new BringRow { P = p, InLab = LabItemOf(p) != null, GhName = RepoName(p.Name) }).ToList();

            void Table()
            {
                table.Children.Clear();
                var head = new Grid();
                foreach (var w in new[] { 220.0, 150, -1, 230 }) head.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
                int c = 0; foreach (var h in new[] { "PROJECT", "THE LAB", "GITHUB", "DO" }) { var t = Cz.Mono(h, 9.5, "CzTextFaintBrush"); Grid.SetColumn(t, c++); head.Children.Add(t); }
                table.Children.Add(head);
                foreach (var r in rows)
                {
                    var rr = r;
                    var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                    foreach (var w in new[] { 220.0, 150, -1, 230 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
                    g.Children.Add(Cz.Text(r.P.Name, 13.5, "CzTextBrush").Also(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = r.P.Folder; t.VerticalAlignment = VerticalAlignment.Center; }));
                    FrameworkElement labCell = r.InLab ? Cz.Mono("IN THE LAB", 10, "CzOkBrush") : labOk ? new CzToggle(r.AddLab, v => rr.AddLab = v, "Add") : Cz.Mono("LAB NOT SET", 10, "CzTextFaintBrush");
                    labCell.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(labCell, 1); g.Children.Add(labCell);
                    var (text, brush) = r.State switch
                    {
                        "linked" => ("ON GITHUB  ·  " + GitHub.Key(r.P.Git.Remote), "CzOkBrush"),
                        "other" => ("ITS REMOTE ISN'T GITHUB  ·  LEFT ALONE", "CzTextFaintBrush"),
                        "same" => ("FOUND " + r.Match.FullName + "  ·  SAME PROJECT", "CzAccentBrush"),
                        "empty" => ("FOUND " + r.Match.FullName + "  ·  EMPTY", "CzAccentBrush"),
                        "different" => ("CONFLICT: " + r.Match.FullName + " IS A DIFFERENT PROJECT (NO SHARED HISTORY)", "CzWarnBrush"),
                        "unknown" => ("FOUND " + r.Match?.FullName + "  ·  COULDN'T COMPARE", "CzWarnBrush"),
                        "signedout" => ("NOT SIGNED IN TO GITHUB", "CzTextFaintBrush"),
                        "checking" => ("CHECKING...", "CzTextFaintBrush"),
                        _ => ("NOT ON GITHUB", "CzTextDimBrush"),
                    };
                    var gh = Cz.Mono(text.ToUpperInvariant(), 9.5, brush).Also(t => { t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 10, 0); });
                    Grid.SetColumn(gh, 2); g.Children.Add(gh);
                    FrameworkElement act = r.State switch
                    {
                        "same" or "empty" => new CzToggle(r.DoGitHub, v => rr.DoGitHub = v, "Link it"),
                        "none" => new CzToggle(r.DoGitHub, v => rr.DoGitHub = v, "Create " + r.GhName),
                        "different" => new CzToggle(r.DoGitHub, v => rr.DoGitHub = v, "Create as " + r.GhName),
                        _ => new TextBlock(),
                    };
                    act.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(act, 3); g.Children.Add(act);
                    table.Children.Add(g);
                    var (st, set) = Step(""); st.Visibility = Visibility.Collapsed; st.Margin = new Thickness(220, 0, 0, 0);
                    r.Set = (s, tone, busy) => { st.Visibility = Visibility.Visible; set(s, tone, busy); };
                    table.Children.Add(st);
                }
            }

            async Task Analyse()
            {
                foreach (var r in rows) { r.AddLab = labOk && !r.InLab; r.State = "checking"; }
                Table();
                look("LOOKING AT YOUR GITHUB REPOS...", Tone.Select, true);
                List<GitHub.Repo> mine = null;
                try { mine = await GitHub.Repos(); } catch (Exception ex) { look("GITHUB: " + ex.Message.ToUpperInvariant() + "  //  THE LAB PART STILL WORKS", Tone.Warn, false); }
                var taken = new HashSet<string>((mine ?? new List<GitHub.Repo>()).Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
                int i = 0;
                foreach (var r in rows)
                {
                    i++;
                    if (mine != null) look("COMPARING " + i + " OF " + rows.Count + "  ·  " + r.P.Name.ToUpperInvariant(), Tone.Select, true);
                    var remote = r.P.Git.Remote;
                    if (remote != null) r.State = GitHub.Key(remote) != null ? "linked" : "other";
                    else if (mine == null) r.State = "signedout";
                    else
                    {
                        var folderName = RepoName(Path.GetFileName(r.P.Folder.TrimEnd('\\')));
                        r.Match = mine.FirstOrDefault(x => string.Equals(x.Name, r.GhName, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Name, folderName, StringComparison.OrdinalIgnoreCase));
                        r.State = r.Match == null ? "none" : await Compare(r.P.Folder, r.Match.CloneUrl);
                        if (r.State == "different")
                        {
                            int n = 2; var b = r.GhName; while (taken.Contains(b + "-" + n)) n++;
                            r.GhName = b + "-" + n;
                        }
                    }
                    r.DoGitHub = r.State switch { "same" or "empty" => true, "none" => S.SoftwareOnGitHub, _ => false };
                    Table();
                }
                int conflicts = rows.Count(r => r.State == "different");
                if (mine != null) look(rows.Count(r => r.State == "linked") + " ON GITHUB  ·  " + rows.Count(r => r.State is "same" or "empty") + " TO LINK  ·  " + rows.Count(r => r.State == "none") + " TO CREATE" + (conflicts > 0 ? "  ·  " + conflicts + " NAME CONFLICT(S): CHECK THEM" : ""), conflicts > 0 ? Tone.Warn : Tone.Ok, false);
                go.IsEnabled = true;
            }

            go.Click = async () =>
            {
                go.IsEnabled = false; d.Buttons.Children.Clear();
                int nLab = 0, nGh = 0, nBad = 0;
                foreach (var r in rows)
                {
                    try
                    {
                        if (r.AddLab && !r.InLab)
                        {
                            r.Set("ADDING TO THE LAB...", Tone.Select, true);
                            LabV2.Result res = null;
                            await RunGit(r.P, "ADDING TO THE LAB", async _ => { res = await LabV2.AddRepo(r.P.Folder, LabNow.Local(), r.P.Description); return (res.Ok, res.Say); });
                            if (res == null || !res.Ok) { r.Set("THE LAB: " + (res?.Say ?? "BUSY, TRY AGAIN"), Tone.Danger, false); nBad++; continue; }
                            nLab++;
                        }
                        if (r.DoGitHub)
                        {
                            if (r.State is "same" or "empty")
                            {
                                r.Set("LINKING " + r.Match.FullName.ToUpperInvariant() + "...", Tone.Select, true);
                                var a = await GitHub.Git(r.P.Folder, "remote add origin \"" + r.Match.CloneUrl + "\"");
                                if (a.code != 0) throw new Exception(GitHub.First(a.output));
                                await GitHub.Git(r.P.Folder, "fetch -q origin", 300000);
                                if (r.State == "empty") { var ps = await GitHub.Git(r.P.Folder, "push --follow-tags origin HEAD", 300000); if (ps.code != 0) throw new Exception(GitHub.First(ps.output)); }
                            }
                            else
                            {
                                if (await GitHub.Has(r.GhName)) throw new Exception("GITHUB ALREADY HAS " + r.GhName.ToUpperInvariant());
                                if ((await GitHub.Git(r.P.Folder, "rev-parse --verify HEAD")).code != 0) throw new Exception("NO COMMITS YET: COMMIT ONCE, THEN PUBLISH IT FROM ITS CARD");
                                await PublishCore(r.P, r.GhName, priv, s => r.Set(s, Tone.Select, true));
                            }
                            nGh++;
                        }
                        r.Set(r.AddLab || r.DoGitHub ? "DONE" + (r.State == "same" ? "  //  LINKED: SYNC IT FROM ITS CARD" : "") : "LEFT AS IT IS", r.AddLab || r.DoGitHub ? Tone.Ok : Tone.Select, false);
                        await Projects.LoadGit(r.P); _board.Touch(r.P);
                    }
                    catch (Exception ex) { r.Set(ex.Message.ToUpperInvariant(), Tone.Danger, false); nBad++; }
                }
                look(nLab + " ADDED TO THE LAB  ·  " + nGh + " ON GITHUB NOW" + (nBad > 0 ? "  ·  " + nBad + " NEED A LOOK (SEE THEIR LINES)" : ""), nBad > 0 ? Tone.Warn : Tone.Ok, false);
                Log.Write("bring them all in: " + nLab + " to the Lab, " + nGh + " to GitHub, " + nBad + " problem(s)", show: true);
                _board.Rescan();
                d.Buttons.Children.Add(Btn("DONE", d.Close, primary: true));
            };
            _ = Analyse();
        }
    }
}
