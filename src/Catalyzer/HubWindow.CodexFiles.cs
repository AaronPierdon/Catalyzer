using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Catalyzer.Cabinet;
using Catalyzer.Lab;

namespace Catalyzer
{
    /// <summary>
    /// CODEX → FILES (2026-12-06): every file and folder of the Codex (ideas, notes, lists and their attachments) in a
    /// details list like MAWP's file browser: a path you climb by its pieces, folders first, and on each file a chip
    /// that says where it opens: ATLAS (inside, lit) or OUTSIDE (its Windows app). Never deletes or moves anything.
    /// </summary>
    public partial class HubWindow
    {
        private string _codexDir;

        /// <summary>The Codex's top: the folder that holds Ideas, Notes and Lists (when they share one), else null.</summary>
        private string CodexRoot()
        {
            if (Prefs.Value.CodexAuto) return CodexMaster() is string m && Directory.Exists(m) ? m : null;
            var ps = new[] { Locations.Place.Ideas, Locations.Place.Notes, Locations.Place.Lists }.Select(PlacePath).Where(p => !string.IsNullOrEmpty(p)).ToList();
            if (ps.Count == 0) return null;
            var parents = ps.Select(p => System.IO.Path.GetDirectoryName(p.TrimEnd('\\'))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return parents.Count == 1 && Directory.Exists(parents[0]) ? parents[0] : null;
        }

        private IEnumerable<(string name, string path)> CodexHomes()
        {
            foreach (var (p, n) in new[] { (Locations.Place.Ideas, "IDEAS"), (Locations.Place.Notes, "NOTES"), (Locations.Place.Lists, "LISTS") })
            {
                var path = PlacePath(p);
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) yield return (n, path);
            }
        }

        private bool InCodex(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            var root = CodexRoot();
            bool Under(string top) => dir.Equals(top, StringComparison.OrdinalIgnoreCase) || dir.StartsWith(top.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            return root != null ? Under(root) : CodexHomes().Any(h => Under(h.path));
        }

        private void CodexGo(string dir) { _codexDir = dir; BuildPane(); _paneScroll.ScrollToTop(); }

        private void CodexFiles()
        {
            var root = CodexRoot();
            if (_codexDir != null && (!Directory.Exists(_codexDir) || !InCodex(_codexDir))) _codexDir = null;
            var dir = _codexDir ?? root;

            // ---- the path, climbed by its pieces
            var crumbs = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            void Crumb(string label, string to, bool here)
            {
                crumbs.Children.Add(new CzButton(label, () => CodexGo(to), null, primary: here, height: 26) { Margin = new Thickness(0, 0, 4, 6) });
                if (!here) crumbs.Children.Add(Cz.Mono("▸", 11, "CzTextFaintBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 4, 6); }));
            }
            Crumb("CODEX", null, dir == null || (root != null && dir.Equals(root, StringComparison.OrdinalIgnoreCase)));
            if (dir != null && root != null && !dir.Equals(root, StringComparison.OrdinalIgnoreCase))
            {
                var rel = dir.Substring(root.TrimEnd('\\').Length).Trim('\\').Split('\\');
                var acc = root;
                for (int i = 0; i < rel.Length; i++) { acc = System.IO.Path.Combine(acc, rel[i]); Crumb(rel[i].ToUpperInvariant(), acc, i == rel.Length - 1); }
            }
            else if (dir != null && root == null)
            {
                var home = CodexHomes().FirstOrDefault(h => dir.StartsWith(h.path, StringComparison.OrdinalIgnoreCase));
                if (home.path != null)
                {
                    Crumb(home.name, home.path, dir.Equals(home.path, StringComparison.OrdinalIgnoreCase));
                    var rel = dir.Substring(home.path.TrimEnd('\\').Length).Trim('\\');
                    if (rel.Length > 0) { var acc = home.path; var parts = rel.Split('\\'); for (int i = 0; i < parts.Length; i++) { acc = System.IO.Path.Combine(acc, parts[i]); Crumb(parts[i].ToUpperInvariant(), acc, i == parts.Length - 1); } }
                }
            }
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 6) };
            if (dir != null && !(root != null && dir.Equals(root, StringComparison.OrdinalIgnoreCase)))
            {
                var up = System.IO.Path.GetDirectoryName(dir.TrimEnd('\\'));
                tools.Children.Add(new CzButton("UP", () => CodexGo(InCodex(up) ? up : null), "", height: 26) { Margin = new Thickness(0, 0, 6, 0) });
            }
            if (dir != null) tools.Children.Add(new CzButton("OPEN FOLDER", () => PluginHost.I?.OpenFolder(dir), "", height: 26));
            crumbs.Children.Add(tools);
            _pane.Children.Add(crumbs);

            // ---- what the chips mean
            var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            legend.Children.Add(OpensChip("x.md"));
            legend.Children.Add(Cz.Mono("OPENS INSIDE ATLAS", 9, "CzTextFaintBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(8, 0, 18, 0); }));
            legend.Children.Add(OpensChip("x.zzz"));
            legend.Children.Add(Cz.Mono("OPENS IN ITS WINDOWS APP", 9, "CzTextFaintBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(8, 0, 0, 0); }));
            if (PluginHost.I?.EditorFor("x.md") == null)
                legend.Children.Add(Cz.Mono("   //   TURN ON THE NEXUS PLUGIN TO OPEN NOTES AND PDFS HERE", 9, "CzWarnBrush").Also(t => t.VerticalAlignment = VerticalAlignment.Center));
            _pane.Children.Add(legend);

            // ---- the entries
            var q = _search.Text.Trim();
            var rows = new List<(string name, string path, bool isDir, long size, DateTime when)>();
            if (dir == null)
                foreach (var h in CodexHomes()) rows.Add((h.name, h.path, true, 0, SafeTime(h.path)));
            else
            {
                try
                {
                    var di = new DirectoryInfo(dir);
                    foreach (var f in di.EnumerateFileSystemInfos())
                    {
                        if (f.Name.StartsWith(".") || f.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;   // a browser shows the marked folders too (⌬ Attachments, ▤ ...)
                        if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        rows.Add((f.Name, f.FullName, f is DirectoryInfo, f is FileInfo fi ? fi.Length : 0, f.LastWriteTime));
                    }
                }
                catch (Exception ex) { _pane.Children.Add(Cz.Text("Can't read this folder: " + ex.Message, 13.5, "CzWarnBrush")); return; }
            }
            if (q != "") rows = rows.Where(r => r.name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            rows = rows.OrderByDescending(r => r.isDir).ThenBy(r => r.name, StringComparer.CurrentCultureIgnoreCase).ToList();
            int nDirs = rows.Count(r => r.isDir), nFiles = rows.Count - nDirs, nIn = rows.Count(r => !r.isDir && OpensInside(r.path));
            _pane.Children.Add(Cz.Mono((dir ?? "CODEX").ToUpperInvariant() + "   //   " + nDirs + " FOLDER(S)  ·  " + nFiles + " FILE(S)  ·  " + nIn + " OPEN IN ATLAS" + (q != "" ? "   //   MATCHING \"" + q.ToUpperInvariant() + "\"" : ""), 10, "CzTextFaintBrush").Also(t => t.Margin = new Thickness(0, 0, 0, 8)));
            if (rows.Count == 0) { _pane.Children.Add(Cz.Text(dir == null ? "Choose the folders for Ideas, Notes and Lists first (their FOLDER… buttons)." : "Nothing here.", 13.5, "CzTextFaintBrush")); return; }

            // column heads
            var heads = RowGrid(); heads.MinHeight = 22;
            void H(string t, int col, HorizontalAlignment al = HorizontalAlignment.Left) { var h = Cz.Mono(t, 9, "CzTextFaintBrush"); h.HorizontalAlignment = al; h.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(h, col); heads.Children.Add(h); }
            H("NAME", 2); H("OPENS", 3); H("SIZE", 4, HorizontalAlignment.Right); H("CHANGED", 5, HorizontalAlignment.Right);
            _pane.Children.Add(heads);

            foreach (var r in rows.Take(600)) _pane.Children.Add(CodexRow(r.name, r.path, r.isDir, r.size, r.when));
            if (rows.Count > 600) _pane.Children.Add(Cz.Mono("+" + (rows.Count - 600) + " MORE  //  SEARCH (CTRL+F) TO NARROW", 10, "CzTextFaintBrush").Also(t => t.Margin = new Thickness(0, 8, 0, 0)));
        }

        private static DateTime SafeTime(string p) { try { return Directory.GetLastWriteTime(p); } catch { return DateTime.MinValue; } }

        private static Grid RowGrid()
        {
            var g = new Grid { Background = Brushes.Transparent, MinHeight = 34, Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });     // lit edge
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });    // icon
            g.ColumnDefinitions.Add(new ColumnDefinition());                                 // name
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });   // opens
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });    // size
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });   // changed
            return g;
        }

        private static string IconFor(string path, bool isDir)
        {
            if (isDir) return System.IO.Path.GetFileName(path).Equals("⌬ Attachments", StringComparison.OrdinalIgnoreCase) ? "" : "";
            switch (System.IO.Path.GetExtension(path).ToLowerInvariant())
            {
                case ".md": case ".markdown": return "";
                case ".txt": case ".log": return "";
                case ".pdf": return "";
                case ".csv": case ".xlsx": case ".xls": return "";
                case ".png": case ".jpg": case ".jpeg": case ".gif": case ".webp": case ".bmp": return "";
                case ".zip": case ".7z": case ".rar": return "";
                case ".mp3": case ".flac": case ".wav": case ".m4a": return "";
                case ".mp4": case ".mkv": case ".mov": case ".avi": return "";
                case ".docx": case ".doc": return "";
                default: return "";
            }
        }

        private FrameworkElement CodexRow(string name, string path, bool isDir, long size, DateTime when)
        {
            var g = RowGrid(); g.Cursor = Cursors.Hand; g.ToolTip = path;
            bool inside = !isDir && OpensInside(path);
            var edge = new Rectangle { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 6), Opacity = inside ? 0.9 : 0 };
            edge.SetResourceReference(Shape.FillProperty, "CzAccentBrush");
            g.Children.Add(edge);
            var icon = Cz.Icon(IconFor(path, isDir), 14, isDir ? "CzAccentBrush" : inside ? "CzSelectBrush" : "CzTextDimBrush");
            icon.VerticalAlignment = VerticalAlignment.Center; icon.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(icon, 1); g.Children.Add(icon);
            var n = Cz.Text(name, 14, "CzTextBrush"); n.VerticalAlignment = VerticalAlignment.Center; n.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(n, 2); g.Children.Add(n);
            var chip = OpensChip(path, isDir); ((FrameworkElement)chip).HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(chip, 3); g.Children.Add(chip);
            var sz = Cz.Mono(isDir ? "" : Vault.Size(size), 9.5, "CzTextFaintBrush"); sz.HorizontalAlignment = HorizontalAlignment.Right; sz.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(sz, 4); g.Children.Add(sz);
            var wt = Cz.Mono(when == DateTime.MinValue ? "" : when.ToString("yyyy-MM-dd HH:mm"), 9.5, "CzTextFaintBrush"); wt.HorizontalAlignment = HorizontalAlignment.Right; wt.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(wt, 5); g.Children.Add(wt);
            var line = new Rectangle { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0.45 };
            line.SetResourceReference(Shape.FillProperty, "CzLineBrush"); Grid.SetColumnSpan(line, 6); g.Children.Add(line);
            var hover = new Rectangle { Opacity = 0, IsHitTestVisible = false };
            hover.SetResourceReference(Shape.FillProperty, "CzAccentSoftBrush"); Grid.SetColumnSpan(hover, 6); g.Children.Insert(0, hover);
            g.MouseEnter += (s, e) => hover.Opacity = 0.35;
            g.MouseLeave += (s, e) => hover.Opacity = 0;
            g.MouseLeftButtonUp += (s, e) => { if (isDir) CodexGo(path); else OpenDoc(path); };
            g.MouseRightButtonUp += (s, e) =>
            {
                var items = new List<CzMenu.Item>();
                if (isDir) items.Add(new CzMenu.Item { Text = "Open", Click = () => CodexGo(path) });
                else
                {
                    items.Add(new CzMenu.Item { Text = inside ? "Open in Atlas" : "Open", Click = () => OpenDoc(path) });
                    if (inside) items.Add(new CzMenu.Item { Text = "Open in its Windows app", Click = () => Launch.Shell(path, null) });
                }
                items.Add(new CzMenu.Item { Text = "Show in Explorer", Click = () => Launch.Shell("explorer.exe", "/select,\"" + path + "\"") });
                items.Add(new CzMenu.Item { Text = "Copy path", Click = () => { try { Clipboard.SetText(path); } catch { } } });
                new CzMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint }.Show(g, name.ToUpperInvariant(), items);
                e.Handled = true;
            };
            return g;
        }
    }
}
