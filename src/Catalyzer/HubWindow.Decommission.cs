using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Catalyzer.Lab;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// DECOMMISSION (2.17): a Lab project is done.
    ///   1. A code project on this PC syncs once, so the Lab's history file has its latest work.
    ///   2. Its Lab folder moves to _Scrapped (same category folders). Catalyzer never deletes _Scrapped; the code on this
    ///      PC stays in the source folder (its OneDrive link follows the move).
    ///   3. GitHub, as Settings → GitHub says (LabSettings.OnDecommission):
    ///      ask (default): archive the repo (read-only, undoable), then ask right there: delete it for good? with
    ///        "remember this for every project";
    ///      delete: archive, then delete once the Lab's backup is checked to hold everything GitHub has;
    ///      archive: archive only;  never: GitHub untouched.
    ///   Deleting needs a token with delete_repo (git's sign-in doesn't have it), kept in Windows' Credential Manager.
    ///   No token yet: the slide-up offers to paste one, or opens the repo's settings to delete it by hand.
    /// </summary>
    public partial class HubWindow
    {
        private static string ModeText(string m) => m switch
        {
            "delete" => "ARCHIVED, THEN DELETED ONCE THE LAB'S BACKUP IS CHECKED",
            "archive" => "ARCHIVED (READ-ONLY, UNDOABLE)",
            "never" => "LEFT ALONE",
            _ => "ARCHIVED, THEN YOU'RE ASKED ABOUT DELETING IT",
        };

        private void DecommissionDialog(Project p, LabV2.Item it)
        {
            var lab = LabNow.Local();
            if (lab == null || !Directory.Exists(it.Folder)) { Say("ITS LAB FOLDER ISN'T THERE"); return; }
            bool here = it.IsCode && IsRepo(p);
            var remote = here ? p.Git.Remote : null;
            var full = remote != null ? GitHub.Key(remote) : null;
            var S = LabSettings.Current;
            var d = Dialog("Decommission " + it.Name, 680, onEsc: null);
            d.Body.Children.Add(Para("It leaves the Lab for _Scrapped, with its whole history. Catalyzer never deletes _Scrapped; clean it up when you like." + (here ? " Its code on this PC stays in your source folder." : ""), 13.5, "CzTextBrush"));
            d.Body.Children.Add(Caption("github"));
            d.Body.Children.Add(Cz.Mono(full == null ? (it.IsCode && !here ? "NOT ON THIS PC: GITHUB CAN'T BE CHECKED FROM HERE" : "NO GITHUB REPO") : full.ToUpperInvariant() + "  //  " + ModeText(S.OnDecommission), 10.5, full == null ? "CzTextFaintBrush" : "CzAccentBrush").Also(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 10); }));
            var steps = new StackPanel(); d.Body.Children.Add(steps);
            var lines = new Dictionary<string, Action<string, Tone, bool>>();
            void Show(string key, string text, Tone tone, bool busy)
            {
                if (!lines.TryGetValue(key, out var s)) { var (row, st) = Step(""); steps.Children.Add(row); lines[key] = s = st; }
                s(text, tone, busy);
            }
            d.Buttons.Children.Add(Btn("CANCEL", d.Close));
            var go = Btn("DECOMMISSION", null, "", primary: true);
            go.Click = async () =>
            {
                go.IsEnabled = false; d.Buttons.Children.Clear();
                try
                {
                    // 1. the latest work into the Lab's history file
                    if (here)
                    {
                        Show("sync", "SYNCING ITS LATEST WORK INTO THE LAB...", Tone.Select, true);
                        var (ok, say) = await new Repo(p.Folder).Sync();
                        Show("sync", ok ? "SYNCED" : "NOT SYNCED: " + say.ToUpperInvariant() + "  //  GOING ON (GITHUB WON'T BE DELETED UNLESS THE BACKUP HAS EVERYTHING)", ok ? Tone.Ok : Tone.Warn, false);
                    }
                    // 2. the Lab folder → _Scrapped
                    Show("move", "MOVING IT TO _SCRAPPED...", Tone.Select, true);
                    var to = await Task.Run(() => MoveToScrapped(lab, it));
                    Show("move", "IN _SCRAPPED  //  " + LabV2.RelTo(lab, to).ToUpperInvariant(), Tone.Ok, false);
                    var moved = LabV2.Read(to);
                    if (here && moved != null) { var b = moved.Bundle; _ = Task.Run(() => Vault.Follow(p.Folder, b)); }
                    Log.Write("decommissioned " + it.Name + " → " + to, show: false);
                    _board.Rescan();
                    // 3. GitHub
                    if (full == null || S.OnDecommission == "never") { Finish(); return; }
                    Show("gh", "ARCHIVING " + full.ToUpperInvariant() + " ON GITHUB...", Tone.Select, true);
                    try { full = await GitHub.Archive(full); Show("gh", "ARCHIVED ON GITHUB (READ-ONLY; UNDO IN ITS SETTINGS)", Tone.Ok, false); }
                    catch (Exception ex) { Show("gh", "COULDN'T ARCHIVE: " + ex.Message.ToUpperInvariant(), Tone.Warn, false); Finish(); return; }
                    if (S.OnDecommission == "archive") { Finish(); return; }
                    if (S.OnDecommission == "delete") { await DeleteRepo(d, p, full, remote, moved?.Bundle, Show); return; }
                    // ask
                    bool remember = false;
                    d.Body.Children.Add(Para("Delete " + full + " from GitHub for good? The Lab keeps its whole history; issues, releases and PR comments aren't in it.", 13.5, "CzTextBrush").Also(t => t.Margin = new Thickness(0, 12, 0, 6)));
                    d.Body.Children.Add(new CzToggle(false, v => remember = v, "Remember this for every project") { Margin = new Thickness(0, 0, 0, 4), ToolTip = "CHANGE IT ANY TIME: SETTINGS → GITHUB" });
                    d.Buttons.Children.Add(Btn("KEEP IT ARCHIVED", () => { if (remember) { LabSettings.Current.OnDecommission = "archive"; SaveLabSettings(); } d.Close(); }));
                    d.Buttons.Children.Add(Btn("DELETE FROM GITHUB", async () =>
                    {
                        if (remember) { LabSettings.Current.OnDecommission = "delete"; SaveLabSettings(); }
                        d.Buttons.Children.Clear();
                        await DeleteRepo(d, p, full, remote, moved?.Bundle, Show);
                    }, "", primary: true));
                }
                catch (Exception ex) { Show("err", ex.Message.ToUpperInvariant(), Tone.Danger, false); Finish(); }
            };
            d.Buttons.Children.Add(go);

            void Finish() { d.Buttons.Children.Clear(); d.Buttons.Children.Add(Btn("DONE", d.Close, primary: true)); }
        }

        /// <summary>The Lab folder → _Scrapped\&lt;same path under Projects&gt; (a date on the end if that's taken). Returns where it went.</summary>
        private static string MoveToScrapped(string lab, LabV2.Item it)
        {
            var projects = LabV2.ProjectsDir(lab);
            var rel = Path.GetRelativePath(projects, it.Folder);
            if (rel.StartsWith("..") || Path.IsPathRooted(rel)) rel = Path.Combine(LabV2.CategoryPath(it.Type), Path.GetFileName(it.Folder.TrimEnd('\\')));
            var to = Path.Combine(LabV2.ScrappedDir(lab), rel);
            if (Directory.Exists(to)) to += " " + DateTime.Now.ToString("yyyy-MM-dd HHmm");
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            Directory.Move(it.Folder, to);
            return to;
        }

        /// <summary>Delete the repo: only once the Lab's backup is checked to hold every branch and tag GitHub has.</summary>
        private async Task DeleteRepo(DialogParts d, Project p, string full, string remote, string bundle, Action<string, string, Tone, bool> show)
        {
            show("check", "CHECKING THE LAB'S BACKUP AGAINST GITHUB...", Tone.Select, true);
            var (ok, say) = await GitHubCleanup.BackupHasEverything(bundle, remote);
            show("check", say, ok ? Tone.Ok : Tone.Warn, false);
            if (!ok) { show("del", "KEPT ARCHIVED ON GITHUB: NOTHING IS DELETED UNTIL THE BACKUP HAS EVERYTHING", Tone.Warn, false); Done(); return; }
            var token = GitHubKeys.Read();
            if (token == null) { AskToken(); return; }
            await Go(token);

            async Task Go(string tk)
            {
                show("del", "DELETING " + full.ToUpperInvariant() + " FROM GITHUB...", Tone.Select, true);
                try
                {
                    await GitHub.DeleteWith(full, tk);
                    show("del", "DELETED FROM GITHUB  //  THE LAB'S _SCRAPPED KEEPS IT", Tone.Ok, false);
                    Log.Write("deleted " + full + " from GitHub (decommissioned; the Lab's backup checked first)", show: true);
                    if (p != null && Directory.Exists(p.Folder)) { await GitHub.Git(p.Folder, "remote remove origin"); await Projects.LoadGit(p); _board.Touch(p); }
                    Done();
                }
                catch (Exception ex) { show("del", ex.Message.ToUpperInvariant(), Tone.Danger, false); AskToken(); }
            }
            void AskToken()
            {
                d.Body.Children.Add(Para("Deleting needs a GitHub token with delete_repo (git's own sign-in can't delete). Make one, paste it here, and Catalyzer keeps it in Windows' Credential Manager for next time.", 13, "CzTextBrush").Also(t => t.Margin = new Thickness(0, 12, 0, 6)));
                var (row, box) = Field("ghp_... or github_pat_...");
                d.Body.Children.Add(row);
                d.Buttons.Children.Clear();
                d.Buttons.Children.Add(Btn("MAKE A TOKEN", () => Launch.Url(GitHubKeys.NewTokenUrl), ""));
                d.Buttons.Children.Add(Btn("DELETE BY HAND", () => Launch.Url("https://github.com/" + full + "/settings"), "", tip: "ITS SETTINGS → DANGER ZONE"));
                d.Buttons.Children.Add(Btn("SAVE AND DELETE", async () =>
                {
                    var tk = box.Text.Trim(); if (tk == "") return;
                    if (!GitHubKeys.Save(tk)) { show("del", "COULDN'T SAVE THE TOKEN IN CREDENTIAL MANAGER", Tone.Danger, false); return; }
                    box.Text = ""; d.Buttons.Children.Clear();
                    await Go(tk);
                }, "", primary: true));
            }
            void Done() { d.Buttons.Children.Clear(); d.Buttons.Children.Add(Btn("DONE", d.Close, primary: true)); }
        }
    }
}
