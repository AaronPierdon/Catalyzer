using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// The board is yours (1.11.0, "a fresh start"): it no longer fills itself from source\repos. It shows the projects you
    /// added, the ones made in The Lab, and the Lab's groups. This is the one-time pick (and IMPORT in Settings, and
    /// "Add an existing folder" on a folder of projects): every repo in a folder, ticked or not. Nothing on disk changes;
    /// a project left out is only off the board.
    /// </summary>
    public sealed partial class HubWindow
    {
        private void ImportDialog(string folder)
        {
            var roots = folder != null ? new List<string> { folder } : Prefs.Value.Roots.Where(Directory.Exists).ToList();
            var found = new List<string>();
            foreach (var r in roots)
            {
                try
                {
                    foreach (var d in Directory.GetDirectories(r).OrderBy(x => Path.GetFileName(x), StringComparer.OrdinalIgnoreCase))
                    {
                        var n = Path.GetFileName(d);
                        if (n.StartsWith(".") || n.Equals("archives", StringComparison.OrdinalIgnoreCase) || n.Equals("archive", StringComparison.OrdinalIgnoreCase) || n.Equals(Lab.LabRepo.Name, StringComparison.OrdinalIgnoreCase)) continue;
                        if (Directory.Exists(Path.Combine(d, ".git")) || File.Exists(Path.Combine(d, ".git")) || File.Exists(Path.Combine(d, Projects.ManifestName))) found.Add(d);
                    }
                }
                catch (Exception ex) { Log.Write("import " + r + ": " + ex.Message); }
            }
            var first = folder == null && !Prefs.Value.BoardImportDone;
            var on = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in found)
            {
                bool onBoard = Prefs.Value.Extra.Contains(d, StringComparer.OrdinalIgnoreCase);
                // a fresh start: only Catalyzer (its card carries the LINK) unless you'd already added it by hand
                if (onBoard || (first && Path.GetFileName(d).Equals("Catalyzer", StringComparison.OrdinalIgnoreCase))) on.Add(d);
            }

            var d0 = Dialog(first ? "A fresh start" : "Projects on the board", 700, onEsc: null);
            d0.Body.Children.Add(Para(first
                ? "The board is yours now: it shows only the projects you pick, the ones you make in The Lab, and your Lab groups. Tick the ones that belong. The rest stay exactly where they are on disk, just off the board (+ → Add an existing folder, or Settings → IMPORT, brings any of them back)."
                : "Tick the projects that belong on the board. Nothing on disk changes.", 13.5));
            if (found.Count == 0) d0.Body.Children.Add(Para("No repos found in " + string.Join(", ", roots) + ".", 12.5, "CzTextFaintBrush"));
            var list = new StackPanel(); d0.Body.Children.Add(list);
            var count = Cz.Mono("", 10, "CzTextFaintBrush"); count.Margin = new Thickness(0, 8, 0, 0);
            d0.Body.Children.Add(count);
            void Build()
            {
                list.Children.Clear();
                foreach (var d in found)
                {
                    var dir = d;
                    var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new ColumnDefinition());
                    row.Children.Add(new CzToggle(on.Contains(dir), v => { if (v) on.Add(dir); else on.Remove(dir); count.Text = on.Count + " OF " + found.Count + " ON THE BOARD"; }) { VerticalAlignment = VerticalAlignment.Center });
                    var txt = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
                    txt.Children.Add(Cz.Text(Path.GetFileName(dir), 13.5, "CzTextBrush"));
                    txt.Children.Add(Cz.Mono(dir.ToUpperInvariant(), 9.5, "CzTextFaintBrush"));
                    Grid.SetColumn(txt, 1); row.Children.Add(txt);
                    list.Children.Add(row);
                }
                count.Text = on.Count + " OF " + found.Count + " ON THE BOARD";
            }
            Build();
            d0.Buttons.Children.Add(Btn("ALL", () => { foreach (var x in found) on.Add(x); Build(); }));
            d0.Buttons.Children.Add(Btn("NONE", () => { on.Clear(); Build(); }));
            d0.Buttons.Children.Add(Btn(first ? "LATER" : "CANCEL", d0.Close, tip: first ? "ASKED AGAIN NEXT START (THE BOARD STAYS AS IT IS)" : null));
            d0.Buttons.Children.Add(Btn("DONE", () =>
            {
                Prefs.Save(p =>
                {
                    foreach (var x in found)
                    {
                        p.Extra.RemoveAll(e => string.Equals(e, x, StringComparison.OrdinalIgnoreCase));
                        if (on.Contains(x)) { p.Extra.Add(x); p.Hidden.RemoveAll(h => string.Equals(h, x, StringComparison.OrdinalIgnoreCase)); }
                    }
                    if (folder == null) { p.ScanRoots = false; p.BoardImportDone = true; }
                });
                d0.Close();
                _board.Rescan();
                Say(on.Count + " PROJECT(S) ON THE BOARD  //  + → ADD AN EXISTING FOLDER BRINGS OTHERS IN");
            }, "", primary: true));
        }
    }
}
