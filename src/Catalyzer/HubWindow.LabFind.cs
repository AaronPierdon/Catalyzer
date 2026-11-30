using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Catalyzer.Lab;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// Folders and projects (Aaron, 2026-11-30; docs/design/MANIFEST.md → The Lab → Folders and projects):
    /// - the Lab is indexed by marker (<c>project.lab</c> / a member's catalyzer.json), so a project is found by its id
    ///   wherever its folder goes: moved by hand inside the Lab, the card follows by itself (a watcher plus every rescan);
    /// - not found: the LAB chip says MISSING, with LOCATE (browse to it) and FORGET;
    /// - a copied folder (two folders, one id): asks which is the copy and gives it its own id;
    /// - nesting is parentage: a project's Lab folder inside another project's is its subproject (the folder wins);
    /// - moved into another type's home: asks whether the type changes too;
    /// - a type or parent change offers to move the Lab folder to match (approved, logged, undoable).
    /// </summary>
    public sealed partial class HubWindow
    {
        private LabIndex _labIndex;
        private readonly HashSet<string> _labMissing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _labAsked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private FileSystemWatcher _labWatch;
        private string _labWatchRoot;
        private DispatcherTimer _labSoon;
        private bool _labResolving, _labAgain;

        private void InitLabFind()
        {
            if (Prefs.Offline) return;   // --snapshot never writes, and this pass can
            _labSoon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _labSoon.Tick += (s, e) => { _labSoon.Stop(); _ = LabResolve(); };
            _board.Changed += () => LabResolveSoon();
            LabResolveSoon();
        }

        private void LabResolveSoon() { if (_labSoon == null) return; _labSoon.Stop(); _labSoon.Start(); }

        /// <summary>Watch the Lab folder for folders appearing, vanishing or renamed (a move is a delete + create in
        /// another place, or a rename); re-armed when the Lab folder changes.</summary>
        private void LabWatch(string root)
        {
            if (string.Equals(root, _labWatchRoot, StringComparison.OrdinalIgnoreCase) && _labWatch != null) return;
            try { _labWatch?.Dispose(); } catch { }
            _labWatch = null; _labWatchRoot = root;
            if (root == null || !Directory.Exists(root)) return;
            try
            {
                var w = new FileSystemWatcher(root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName, InternalBufferSize = 64 * 1024 };
                void On(object s, FileSystemEventArgs e)
                {
                    var n = e.Name ?? "";
                    if (n.Contains("\\.") || n.StartsWith(".")) return;                    // .git and friends
                    if (e.ChangeType == WatcherChangeTypes.Created && !Directory.Exists(e.FullPath) && !n.EndsWith(LabIndex.MarkerName, StringComparison.OrdinalIgnoreCase)) return;   // a new ordinary file: no
                    Dispatcher.BeginInvoke(new Action(LabResolveSoon));
                }
                w.Created += On; w.Deleted += On; w.Renamed += (s, e) => On(s, e);
                w.Error += (s, e) => Dispatcher.BeginInvoke(new Action(LabResolveSoon));
                w.EnableRaisingEvents = true;
                _labWatch = w;
            }
            catch (Exception ex) { Log.Write("lab watch: " + ex.Message); }
        }

        /// <summary>Index the Lab and reconcile every card with it. Quiet unless something changed.</summary>
        private async Task LabResolve()
        {
            if (Prefs.Offline) return;
            if (_labResolving) { _labAgain = true; return; }
            _labResolving = true;
            try
            {
                var lab = LabNow;
                var root = lab.IsSet ? lab.Local() : null;
                LabWatch(root);
                if (root == null || !Directory.Exists(root)) { if (_labMissing.Count > 0) { _labMissing.Clear(); PluginHost.I?.UpdateBadges(); } return; }
                var ix = await Task.Run(() => LabIndex.Scan(root));
                _labIndex = ix;
                if (ix.Truncated) Log.Write("lab index: stopped early (too many folders)");
                bool badges = false;
                var missingNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var p in _board.Items.ToList())
                {
                    var f = FactsOf(p);
                    if (f.Lab == null || f.Group != null) continue;   // groups are found by their own scan
                    var local = lab.LocalOf(f.Lab);
                    if (local != null && Directory.Exists(local))
                    {
                        if (f.Id != null)
                        {
                            try { if (LabMarker.Stamp(local, f.Id, p.Name, f.Type, p.GitHub ?? Path.GetFileName(p.Folder))) Log.Write(p.Name + ": its Lab folder now carries project.lab"); }
                            catch (Exception ex) { Log.Write(p.Name + " stamp: " + ex.Message); }
                            await LabNestCheck(p, f, ix);
                        }
                        continue;
                    }
                    // gone from where the manifest says: look for it by id
                    var hits = f.Id != null ? ix.AllById(f.Id).Where(e => !e.InGroup).ToList() : new List<LabIndex.Entry>();
                    if (hits.Count == 1)
                    {
                        var e = hits[0];
                        if (await SetLabKeys(p, new Dictionary<string, JsonNode> { [LabManifest.KeyLab] = e.Rel }, p.Name + ": its Lab folder moved to " + e.Rel + " (The Lab)"))
                        {
                            Say("FOUND " + p.Name.ToUpperInvariant() + "'S LAB FOLDER  //  " + e.Rel.ToUpperInvariant());
                            badges = true;
                            LabTypeHomeCheck(p, f, e.Rel);
                        }
                        continue;
                    }
                    missingNow.Add(p.Folder);
                }
                if (!missingNow.SetEquals(_labMissing)) { _labMissing.Clear(); _labMissing.UnionWith(missingNow); badges = true; }

                // copies: two folders say they're the same project
                foreach (var dup in ix.Duplicates())
                {
                    var id = dup[0].Id;
                    var owner = _board.Items.FirstOrDefault(x => string.Equals(FactsOf(x).Id, id, StringComparison.OrdinalIgnoreCase));
                    var real = owner != null ? dup.FirstOrDefault(e => string.Equals(e.Rel, FactsOf(owner).Lab, StringComparison.OrdinalIgnoreCase)) : null;
                    foreach (var copy in dup.Where(e => e != (real ?? dup[0]) && e.Kind == "marker"))
                        if (_labAsked.Add("dup:" + copy.Rel)) { AskCopy(copy, real ?? dup[0], owner?.Name ?? copy.Name); break; }
                }
                if (badges) PluginHost.I?.UpdateBadges();
            }
            catch (Exception ex) { Log.Write("lab resolve: " + ex.Message); }
            finally
            {
                _labResolving = false;
                if (_labAgain) { _labAgain = false; LabResolveSoon(); }
            }
        }

        /// <summary>Nesting is parentage: a Lab folder inside another project's folder makes it that project's subproject.</summary>
        private async Task LabNestCheck(Project p, LabManifest.Facts f, LabIndex ix)
        {
            var enc = ix.Enclosing(f.Lab);
            if (enc == null || enc.IsGroup || enc.InGroup || enc.Id == null) return;
            if (string.Equals(enc.Id, f.Id, StringComparison.OrdinalIgnoreCase) || string.Equals(enc.Id, f.Parent, StringComparison.OrdinalIgnoreCase)) return;
            if (LabTypes.MakesLoop(f.Id, enc.Id, ParentMap())) return;
            if (await SetLabKeys(p, new Dictionary<string, JsonNode> { [LabManifest.KeyParent] = enc.Id }, p.Name + ": inside " + enc.Name + " (its Lab folder is in " + enc.Name + "'s; The Lab)"))
                Say(p.Name.ToUpperInvariant() + " IS NOW INSIDE " + enc.Name.ToUpperInvariant() + "  //  ITS LAB FOLDER IS IN " + enc.Name.ToUpperInvariant() + "'S");
        }

        /// <summary>Moved into another type's home: ask whether the type changes too.</summary>
        private void LabTypeHomeCheck(Project p, LabManifest.Facts f, string rel)
        {
            var t = LabTypes.TypeOfHome(rel);
            if (t == null || t == f.Type || DialogOpen || !_labAsked.Add("type:" + p.Folder + ":" + rel)) return;
            var d = Dialog("Is " + p.Name + " " + LabTypes.LabelOf(t) + " now?", 560, onEsc: null);
            d.Body.Children.Add(Para("You moved its Lab folder to " + rel + ", which is the " + LabTypes.LabelOf(t) + " home. It's " + (LabTypes.LabelOf(f.Type)?.ToLowerInvariant() ?? "no type") + " today. Change its type to match?", 13.5));
            d.Buttons.Children.Add(Btn("KEEP " + (LabTypes.LabelOf(f.Type)?.ToUpperInvariant() ?? "AS IT IS"), () => d.Close()));
            d.Buttons.Children.Add(Btn("MAKE IT " + LabTypes.LabelOf(t).ToUpperInvariant(), () => { d.Close(); _ = ApplyLab(p, t, null, false, offerMove: false); }, LabTypes.Find(t)?.Glyph, primary: true));
            _dialogEsc = d.Close;
        }

        private void AskCopy(LabIndex.Entry copy, LabIndex.Entry real, string name)
        {
            if (DialogOpen) { _labAsked.Remove("dup:" + copy.Rel); return; }
            var d = Dialog("A copy of " + name + "?", 600, onEsc: null);
            d.Body.Children.Add(Para("Two folders say they're the same project:", 13.5));
            d.Body.Children.Add(Para("  " + real.Rel + "   (the one the card uses)\n  " + copy.Rel, 13, "CzTextBrush"));
            d.Body.Children.Add(Para("If the second is a copy, it gets its own id so the two never get mixed up. Nothing else changes; you can delete it yourself if you don't want it.", 13));
            d.Buttons.Children.Add(Btn("NOT NOW", () => d.Close()));
            d.Buttons.Children.Add(Btn("GIVE THE COPY ITS OWN ID", () =>
            {
                d.Close();
                try
                {
                    var taken = (_labIndex?.Entries.Select(e => e.Id) ?? Enumerable.Empty<string>()).Concat(_board.Items.Concat(_members).Select(x => FactsOf(x).Id)).Where(x => x != null);
                    var nid = LabTypes.NewId(LabIndex.LeafOf(copy.Rel), taken);
                    LabMarker.Restamp(copy.Dir, nid, LabIndex.LeafOf(copy.Rel), copy.Type);
                    Say(copy.Rel.ToUpperInvariant() + " IS ITS OWN PROJECT NOW  //  ID " + nid.ToUpperInvariant());
                    LabResolveSoon();
                }
                catch (Exception ex) { Log.Write("lab copy: " + ex.Message, show: true); }
            }, "", primary: true));
            _dialogEsc = d.Close;
        }

        /// <summary>Write Lab keys, commit catalyzer.json alone, push, rescan. False = not written.</summary>
        private async Task<bool> SetLabKeys(Project p, Dictionary<string, JsonNode> changes, string message)
        {
            try
            {
                if (!Confirmable(p)) return false;
                LabManifest.Set(p.Folder, changes);
                await CommitManifest(p, message);
                _board.Rescan();
                return true;
            }
            catch (Exception ex) { Log.Write(p.Name + " lab keys: " + ex.Message, show: true); return false; }
        }

        // ------------------------------------------------------------------ LOCATE / FORGET

        private bool LabMissing(Project p) => _labMissing.Contains(p.Folder);

        private void LocateLab(Project p)
        {
            var lab = LabNow; var root = lab.Local();
            if (root == null || !Directory.Exists(root)) { Say("THE LAB FOLDER ISN'T ON THIS PC  //  SETTINGS → THE LAB"); return; }
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Where is " + p.Name + "'s Lab folder now?", InitialDirectory = root };
            if (dlg.ShowDialog(this) != true) return;
            var rel = LabIndex.RelOf(root, dlg.FolderName);
            if (rel == null) { Say("THAT'S OUTSIDE THE LAB FOLDER  //  MOVE IT INTO " + root.ToUpperInvariant() + " FIRST, THEN LOCATE IT"); return; }
            if (rel == "") { Say("THAT'S THE LAB FOLDER ITSELF  //  PICK THE PROJECT'S OWN FOLDER INSIDE IT"); return; }
            if (LabTypes.LabPath(rel) == null) { Say("THAT FOLDER IS TOO DEEP OR HAS AN ODD NAME (6 FOLDERS AT MOST, NO \\ / : * ? \" < > |)"); return; }
            if (rel.Split('/').Any(LabIndex.Skipped)) { Say("THAT'S INSIDE ONE OF THE LAB'S OWN FOLDERS (_ . [+])  //  MOVE IT OUT FIRST"); return; }
            if (LabMove.GroupAround(root, rel) != null) { Say("THAT'S INSIDE A GROUP  //  A PROJECT WITH ITS OWN REPO KEEPS ITS LAB FOLDER OUT OF GROUPS"); return; }
            var f = FactsOf(p);
            var there = LabMarker.IdIn(dlg.FolderName);
            if (there != null && !string.Equals(there, f.Id, StringComparison.OrdinalIgnoreCase)) { Say("THAT FOLDER IS ANOTHER PROJECT (" + there.ToUpperInvariant() + ")"); return; }
            if (File.Exists(LabManifest.PathIn(dlg.FolderName))) { Say("THAT FOLDER HAS ITS OWN CATALYZER.JSON: IT'S A PROJECT OR A GROUP ALREADY"); return; }
            _ = LocateApply(p, f, rel, dlg.FolderName);
        }

        private async Task LocateApply(Project p, LabManifest.Facts f, string rel, string dir)
        {
            var id = f.Id ?? LabTypes.NewId(p.Name, _board.Items.Concat(_members).Select(x => FactsOf(x).Id).Where(x => x != null));
            if (!await SetLabKeys(p, new Dictionary<string, JsonNode> { [LabManifest.KeyLab] = rel, [LabManifest.KeyId] = id }, p.Name + ": its Lab folder is " + rel + " (The Lab)")) return;
            try { LabMarker.Stamp(dir, id, p.Name, f.Type, p.GitHub ?? Path.GetFileName(p.Folder)); } catch (Exception ex) { Log.Write("stamp: " + ex.Message); }
            _labMissing.Remove(p.Folder); PluginHost.I?.UpdateBadges();
            Say(p.Name.ToUpperInvariant() + "  //  LAB FOLDER: " + rel.ToUpperInvariant());
        }

        private async Task ForgetLab(Project p)
        {
            if (await SetLabKeys(p, new Dictionary<string, JsonNode> { [LabManifest.KeyLab] = null }, p.Name + ": no Lab folder (The Lab)"))
            { _labMissing.Remove(p.Folder); PluginHost.I?.UpdateBadges(); Say(p.Name.ToUpperInvariant() + " HAS NO LAB FOLDER NOW  //  THE LAB CHIP CAN MAKE ONE"); }
        }

        // ------------------------------------------------------------------ moves that follow the Lab file

        /// <summary>Where its Lab folder should be: inside its parent's Lab folder when the parent has one, else its type's home.</summary>
        private string LabHomeOf(Project p, LabManifest.Facts f)
        {
            if (f.Parent != null && ById(f.Parent) is Project par && FactsOf(par).Lab is string pl && FactsOf(par).Group == null) return pl;
            return f.Type != null ? LabTypes.Home(f.Type) : null;
        }

        /// <summary>Is its Lab folder where its type and parent say? (Anywhere under the home counts: you can nest.)</summary>
        private bool LabAtHome(Project p, LabManifest.Facts f)
        {
            var home = LabHomeOf(p, f);
            return home == null || f.Lab == null || LabIndex.Inside(f.Lab, home);
        }

        /// <summary>Offer to move a project's Lab folder into <paramref name="toParent"/> (a summary, then the move).</summary>
        private void OfferLabMove(Project p, string toParent, string why, bool force = false)
        {
            var f = FactsOf(p); var lab = LabNow; var root = lab.Local();
            if (f.Lab == null || root == null || toParent == null || f.Group != null) return;
            if (!force && LabMove.Declined(f.Id, toParent)) return;
            var plan = LabMove.Make(root, f.Lab, toParent);
            if (!plan.Ok) { if (force) Say("CAN'T MOVE IT  //  " + plan.Problem); return; }
            if (DialogOpen) return;
            var d = Dialog("Move its Lab folder?", 620, onEsc: null);
            d.Body.Children.Add(Para(why + " Its Lab folder can follow:", 13.5));
            d.Body.Children.Add(Para("  from   " + plan.FromRel + "\n  to       " + plan.ToRel, 13, "CzTextBrush"));
            d.Body.Children.Add(Para("A rename inside OneDrive, so its files' history and share links stay. Close FL Studio, Bitwig or anything else that has a file from it open. You can undo it from the LAB chip.", 13));
            d.Buttons.Children.Add(Btn("LEAVE IT HERE", () =>
            {
                d.Close(); LabMove.Decline(f.Id, toParent);
                // nesting is parentage: a folder left inside another project's folder stays that project's subproject
                if (_labIndex?.Enclosing(f.Lab) is LabIndex.Entry enc && !enc.IsGroup && !enc.InGroup && enc.Id != null && !string.Equals(enc.Id, FactsOf(p).Parent, StringComparison.OrdinalIgnoreCase))
                    Say("LEFT WHERE IT IS  //  IT'S STILL IN " + enc.Name.ToUpperInvariant() + "'S FOLDER, SO IT STAYS INSIDE " + enc.Name.ToUpperInvariant() + " (FOLDERS INSIDE A PROJECT ARE ITS SUBPROJECTS)");
                else Say("LEFT WHERE IT IS  //  THE LAB CHIP CAN STILL MOVE IT");
            }));
            d.Buttons.Children.Add(Btn("MOVE IT", () => { d.Close(); _ = DoLabMove(p, plan, why); }, "", primary: true));
            _dialogEsc = d.Close;
        }

        private async Task DoLabMove(Project p, LabMove.Plan plan, string why)
        {
            var f = FactsOf(p); var root = LabNow.Local();
            var err = await Task.Run(() => LabMove.Run(root, plan, f.Id, p.Name, why));
            if (err != null) { Say("NOT MOVED  //  " + err); return; }
            if (await SetLabKeys(p, new Dictionary<string, JsonNode> { [LabManifest.KeyLab] = plan.ToRel }, p.Name + ": its Lab folder moved to " + plan.ToRel + " (The Lab)"))
                Say("MOVED  //  " + plan.FromRel.ToUpperInvariant() + "  →  " + plan.ToRel.ToUpperInvariant());
            else Say("MOVED ON DISK, BUT CATALYZER.JSON WASN'T UPDATED  //  THE LAB WILL FIND IT BY ITS ID");
            LabResolveSoon();
        }

        private async Task UndoLabMove(Project p, LabMove.Record r)
        {
            var root = LabNow.Local();
            var err = await Task.Run(() => LabMove.Undo(root, r));
            if (err != null) { Say("NOT UNDONE  //  " + err); return; }
            await SetLabKeys(p, new Dictionary<string, JsonNode> { [LabManifest.KeyLab] = r.From }, p.Name + ": its Lab folder moved back to " + r.From + " (The Lab)");
            Say("MOVED BACK  //  " + r.From.ToUpperInvariant());
            LabResolveSoon();
        }

        /// <summary>The LAB chip's extra lines: LOCATE / FORGET when missing; move home; undo the last move.</summary>
        private IEnumerable<MenuEntry> LabFindEntries(Project p)
        {
            var f = FactsOf(p);
            if (f.Group != null) yield break;
            if (LabMissing(p))
            {
                yield return new MenuEntry { Text = "Locate its Lab folder…", Glyph = "", Hint = "browse to where it went", Run = () => LocateLab(p) };
                yield return new MenuEntry { Text = "Forget its Lab folder", Glyph = "", Hint = "the card keeps going without one", Run = () => _ = ForgetLab(p) };
                yield break;
            }
            if (f.Lab != null && LabNow.IsSet && !LabAtHome(p, f) && LabHomeOf(p, f) is string home)
                yield return new MenuEntry { Text = "Move its Lab folder to " + home, Glyph = "", Hint = "where its type / parent says", Run = () => OfferLabMove(p, home, "It isn't in " + home + ".", force: true) };
            if (LabMove.Last(f.Id) is LabMove.Record r)
                yield return new MenuEntry { Text = "Undo the move to " + r.To, Glyph = "", Hint = "back to " + r.From, Run = () => _ = UndoLabMove(p, r) };
        }
    }
}
