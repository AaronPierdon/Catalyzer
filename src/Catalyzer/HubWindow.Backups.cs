using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Catalyzer.Cabinet;
using Catalyzer.Lab;

namespace Catalyzer
{
    /// <summary>Scheduled backups (2.6.0): runs a few minutes after start, then every hour; Settings → Backups explains
    /// and edits each kind's rotation, previews the clean-up, and has BACK UP NOW.</summary>
    public partial class HubWindow
    {
        private DispatcherTimer _backupTimer;
        private bool _backupBusy;
        private static readonly (string kind, string label, string what)[] BackupKinds =
        {
            ("writing", "Ideas, notes and lists", "each folder's ⧌ Backups"),
            ("history", "Git history (Lab code projects)", "the project's _Catalyzer\\⧌ Backups"),
            ("projects", "Lab projects (the whole folder)", "the project's _Catalyzer\\⧌ Backups; files over 100 MB left out, projects over 1 GB skipped (a cold backup covers them)"),
            ("warehouse", "The Warehouse", "the folder you choose (a cold drive is best: media is big)"),
        };

        private Rotation.Policy PolicyOf(string kind)
        {
            if (Prefs.Value.BackupPolicies.TryGetValue(kind, out var p) && p != null) return p;
            return Rotation.Defaults()[kind];
        }

        private void InitBackups()
        {
            _backupTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
            _backupTimer.Tick += (s, e) => { _backupTimer.Interval = TimeSpan.FromHours(1); _ = RunBackups(false); };
            _backupTimer.Start();
        }

        private List<Backups.Source> BackupSources() =>
            Backups.Sources(new[] { ("Ideas", PlacePath(Locations.Place.Ideas)), ("Notes", PlacePath(Locations.Place.Notes)), ("Lists", PlacePath(Locations.Place.Lists)) },
                LabNow.Local(), WarehousePath, Prefs.Value.WarehouseBackupTo, null);

        /// <summary>Every source that's due gets its copy; then the clean-up (preview unless CLEAN UP is on).</summary>
        private async Task RunBackups(bool force, bool show = false)
        {
            if (_backupBusy || Prefs.Offline) return;
            _backupBusy = true;
            try
            {
                var now = DateTime.Now; int made = 0; var say = new List<string>();
                var sources = await Task.Run(BackupSources);
                foreach (var s in sources)
                {
                    var p = PolicyOf(s.Kind);
                    if (!p.On) continue;
                    try
                    {
                        var o = await Task.Run(() => Backups.RunDue(s, p, now, force));
                        if (o.Made) { made++; Log.Write("backup " + s.Kind + " " + s.Name + ": " + o.Say); }
                        else if (o.Say != null && o.Say.StartsWith("too big")) say.Add(s.Name + " " + o.Say);
                        if (o.LeftOut.Count > 0) Log.Write("backup " + s.Name + " left out: " + string.Join(", ", o.LeftOut.Take(5)) + (o.LeftOut.Count > 5 ? " +" + (o.LeftOut.Count - 5) : ""));
                        await Task.Run(() => Backups.CleanUp(s, p, now, Prefs.Value.BackupCleanUp));
                    }
                    catch (Exception ex) { Log.Write("backup " + s.Name + ": " + ex.Message, show: true); }
                }
                Prefs.Save(x => x.BackupLastRun = now);
                foreach (var x in say) Log.Write("backup " + x);
                if (show || made > 0) Say("BACKUPS  //  " + (made == 0 ? "NOTHING DUE OR CHANGED" : made + " NEW COP" + (made == 1 ? "Y" : "IES") + ", CHECKED"));
            }
            finally { _backupBusy = false; }
        }

        /// <summary>Settings → Backups.</summary>
        private FrameworkElement BackupSettings()
        {
            var box = new StackPanel();
            box.Children.Add(Note("How it works, in plain words: Catalyzer makes a copy on a schedule, but only when something changed. It keeps the newest copies close together and the older ones further apart: every day for a while, then one a week, then one a month. The first and the last copy of every year are kept forever. Each copy is a zip that's opened again and checked before it counts. Your originals are never touched."));
            foreach (var (kind, label, where) in BackupKinds)
            {
                var k = kind; var p = PolicyOf(k);
                box.Children.Add(Cz.Mono(label.ToUpperInvariant() + "  //  " + (p.On ? "ON" : "OFF"), 10, p.On ? "CzTextBrush" : "CzTextDimBrush").Also(t => t.Margin = new Thickness(0, 12, 0, 2)));
                box.Children.Add(Cz.Text(p.Say() + ". Saved in " + where + ".", 12, "CzTextDimBrush").Also(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 4); }));
                var row = new WrapPanel();
                void Num(string name, int v, Action<Rotation.Policy, int> set)
                {
                    var (r, tb) = Field(name, v.ToString(), 30); r.Width = 120; r.Margin = new Thickness(0, 0, 8, 6);
                    tb.LostKeyboardFocus += (s, e) => { if (int.TryParse(tb.Text.Trim(), out var n) && n >= 0 && n != v) { var q = PolicyOf(k).Clone(); set(q, n); Prefs.Save(x => x.BackupPolicies[k] = q); if (_drawerOpen) BuildSettings(); } };
                    row.Children.Add(r);
                }
                Num("days", p.Days, (q, n) => q.Days = n);
                Num("weeks", p.Weeks, (q, n) => q.Weeks = n);
                Num("months", p.Months, (q, n) => q.Months = n);
                Num("max MB (0 = none)", p.CapMb, (q, n) => q.CapMb = n);
                row.Children.Add(new CzButton("EVERY " + (p.Make == Rotation.Every.Day ? "DAY" : p.Make == Rotation.Every.Week ? "WEEK" : "MONTH") + " ▾", () =>
                {
                    var q = PolicyOf(k).Clone(); q.Make = (Rotation.Every)(((int)q.Make + 1) % 3);
                    Prefs.Save(x => x.BackupPolicies[k] = q); if (_drawerOpen) BuildSettings();
                }, "", height: 26, tip: "HOW OFTEN A NEW COPY IS MADE (CLICK TO CHANGE)") { Margin = new Thickness(0, 0, 8, 6) });
                row.Children.Add(new CzButton(p.On ? "TURN OFF" : "TURN ON", () =>
                {
                    if (k == "warehouse" && !p.On && string.IsNullOrEmpty(Prefs.Value.WarehouseBackupTo)) { ChooseWarehouseBackup(); return; }
                    var q = PolicyOf(k).Clone(); q.On = !q.On; Prefs.Save(x => x.BackupPolicies[k] = q); if (_drawerOpen) BuildSettings();
                }, "", height: 26) { Margin = new Thickness(0, 0, 8, 6) });
                if (k == "warehouse")
                    row.Children.Add(new CzButton(string.IsNullOrEmpty(Prefs.Value.WarehouseBackupTo) ? "CHOOSE WHERE…" : "TO: " + Prefs.Value.WarehouseBackupTo.ToUpperInvariant(), ChooseWarehouseBackup, "", height: 26) { Margin = new Thickness(0, 0, 8, 6) });
                box.Children.Add(row);
            }
            box.Children.Add(Cz.Mono("CLEAN-UP  //  " + (Prefs.Value.BackupCleanUp ? "ON: OLD COPIES ARE REMOVED BY THE RULES ABOVE" : "PREVIEW ONLY: NOTHING IS REMOVED"), 10, Prefs.Value.BackupCleanUp ? "CzTextBrush" : "CzWarnBrush").Also(t => t.Margin = new Thickness(0, 14, 0, 4)));
            var acts = new WrapPanel();
            acts.Children.Add(new CzButton("BACK UP NOW", () => _ = RunBackups(false, true), "", primary: true, height: 28, tip: "EVERYTHING THAT'S DUE AND CHANGED") { Margin = new Thickness(0, 0, 8, 6) });
            acts.Children.Add(new CzButton("PREVIEW CLEAN-UP", () => _ = PreviewCleanUp(), "", height: 28, tip: "WHAT THE RULES KEEP AND WHAT THEY WOULD REMOVE") { Margin = new Thickness(0, 0, 8, 6) });
            acts.Children.Add(new CzButton(Prefs.Value.BackupCleanUp ? "CLEAN-UP OFF" : "CLEAN-UP ON", () => { Prefs.Save(x => x.BackupCleanUp = !x.BackupCleanUp); if (_drawerOpen) BuildSettings(); }, "", height: 28, tip: "ON: COPIES THE RULES DON'T KEEP ARE DELETED (NEVER A YEARLY ONE, NEVER YOUR ORIGINALS)") { Margin = new Thickness(0, 0, 8, 6) });
            if (Prefs.Value.BackupLastRun is DateTime last) acts.Children.Add(Cz.Mono("LAST CHECK " + last.ToString("yyyy-MM-dd HH:mm"), 10, "CzTextDimBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(4, 0, 0, 6); }));
            box.Children.Add(acts);
            return box;
        }

        private void ChooseWarehouseBackup()
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Where should Warehouse backups go? (a cold drive is best)" };
            if (dlg.ShowDialog(this) != true) return;
            var w = WarehousePath;
            if (w != null && dlg.FolderName.StartsWith(w, StringComparison.OrdinalIgnoreCase)) { Say("NOT INSIDE THE WAREHOUSE ITSELF  //  PICK ANOTHER FOLDER"); return; }
            Prefs.Save(x => { x.WarehouseBackupTo = dlg.FolderName; var q = PolicyOf("warehouse").Clone(); q.On = true; x.BackupPolicies["warehouse"] = q; });
            if (_drawerOpen) BuildSettings();
        }

        private async Task PreviewCleanUp()
        {
            var now = DateTime.Now;
            var rows = await Task.Run(() => BackupSources().Select(s => (s, plan: Backups.CleanUp(s, PolicyOf(s.Kind), now, false))).Where(x => x.plan.Keep.Count + x.plan.Remove.Count > 0).ToList());
            var d = Dialog("Backups: what's kept, what would go", 720, onEsc: null);
            d.Body.Children.Add(Para(rows.Count == 0 ? "No backups yet." : "By the rules in Settings. " + (Prefs.Value.BackupCleanUp ? "CLEAN-UP is on: the copies marked GOES are removed on the next check." : "CLEAN-UP is off, so nothing is removed; this is what it would do."), 13));
            foreach (var (s, plan) in rows)
            {
                d.Body.Children.Add(Cz.Mono((s.Kind + "  //  " + s.Name + "  //  " + plan.Keep.Count + " KEPT (" + Vault.Size(plan.KeepBytes) + ")" + (plan.Remove.Count > 0 ? ", " + plan.Remove.Count + " GO (" + Vault.Size(plan.RemoveBytes) + ")" : "")).ToUpperInvariant(), 10, "CzTextBrush").Also(t => t.Margin = new Thickness(0, 10, 0, 2)));
                foreach (var (c, why) in plan.Keep.Take(12)) d.Body.Children.Add(Cz.Text("  ✓ " + c + "  " + why, 11.5, "CzTextDimBrush"));
                foreach (var c in plan.Remove.Take(12)) d.Body.Children.Add(Cz.Text("  ✕ " + c + "  goes", 11.5, "CzWarnBrush"));
            }
            d.Buttons.Children.Add(Btn("CLOSE", d.Close, "", primary: true));
        }
    }
}
