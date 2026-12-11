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
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// CODEX → FILES (2.15, cards 2.16): your own files.
    ///   HOME: a card per Codex item (Settings → Codex), The Lab, The Warehouse, and the folder you were last in.
    ///   A CARD: Nexus Explorer's bare browser (SDK API 8, the Nexus plugin) in that folder. Its rail is Atlas's only:
    ///   the Codex items, The Lab, The Warehouse (no quick folders, pins or drives), and folds to icons. The bar always
    ///   shows; its home button (or the mouse's back button with no history left, or clicking FILES again) is HOME.
    /// Opening a file: inside Atlas when an editor handles it, a Glyph window from the right-click menu, else its
    /// Windows app. Right-click a Lab project's folder → Open in Catalyzer. Without the Nexus plugin FILES is Atlas's own
    /// list (HubWindow.CodexFiles.cs).
    /// </summary>
    public partial class HubWindow
    {
        private Grid _browse;
        private IFileBrowser _browser;
        private bool _browserFailed;
        /// <summary>FILES shows its cards (true) or the browser.</summary>
        private bool _filesHome = true;

        private Grid MakeBrowseLayer()
        {
            if (Prefs.Value.CabinetSub == "documents") Prefs.Value.CabinetSub = "files";   // 2.15.0's tab, merged into FILES
            return _browse = new Grid { Visibility = Visibility.Collapsed, Margin = new Thickness(28, 4, 28, 8) };
        }

        /// <summary>FILES can use the browser (the Nexus plugin is on and it started).</summary>
        private bool BrowserOn => !_browserFailed && PluginHost.I?.Browser != null;
        private bool FilesBrowserTab => Tab == "cabinet" && Prefs.Value.CabinetSub == "files" && BrowserOn && !_filesHome;

        private void ShowDocuments(bool on)
        {
            if (_browse == null) return;
            if (on) EnsureBrowser();
            _browse.Visibility = on && _browser != null ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Atlas's rail: the Codex items, The Lab, The Warehouse (no duplicates, missing ones left out).</summary>
        private IEnumerable<(string name, string path, string glyph)> AtlasPlaces()
        {
            var list = new List<(string, string, string)>(CodexItems());
            var seen = new HashSet<string>(list.Select(x => x.Item2), StringComparer.OrdinalIgnoreCase);
            void Add(string n, string p, string g)
            {
                if (string.IsNullOrEmpty(p)) return;
                try { p = System.IO.Path.GetFullPath(p).TrimEnd('\\'); } catch { return; }
                if (Directory.Exists(p) && seen.Add(p)) list.Add((n, p, g));
            }
            Add("The Lab", LabNow.Local(), "");
            Add("The Warehouse", WarehousePath, "");
            return list;
        }

        private void LookBrowser(IFileBrowser b) => b.SetLook(() => Col("CzTextBrush"), () => Col("CzAccentBrush"), () => Col("CzSelectBrush"), () => Col("CzTextFaintBrush"), () => Col("CzWarnBrush"));

        private void EnsureBrowser()
        {
            if (_browser != null || _browserFailed) return;
            var prov = PluginHost.I?.Browser;
            if (prov == null) return;
            try
            {
                var b = prov.Create();
                LookBrowser(b);
                b.SetRail(quick: false, pins: false, drives: false);   // Atlas's rail only
                b.RailCollapsed = Prefs.Value.FilesRailSmall;
                b.RailToggled += small => Prefs.Save(x => x.FilesRailSmall = small);
                b.Home = GoFilesHome;
                b.Opens = p => OpensInside(p) ? (OpensReadOnly(p) ? "ATLAS · VIEW" : "ATLAS", true) : ("OUTSIDE ↗", false);
                b.AddMenu("atlas", AtlasMenu);
                b.Opened += p => OpenDoc(p);
                b.Navigated += p => Prefs.Save(x => x.DocsFolder = p);
                b.Notice += m => Say(m);
                b.SetPlaces(AtlasPlaces(), "ATLAS");
                _browser = b;
                _browse.Children.Clear();
                _browse.Children.Add(b.View);
                ThemeService.I.Changed += () => { try { LookBrowser(b); } catch { } };
            }
            catch (Exception ex) { Log.Write("files browser: " + ex.Message); _browserFailed = true; _browser = null; ShowTab(); }
        }

        /// <summary>Codex items or places changed: the rail follows.</summary>
        private void RefreshAtlasRail() { try { _browser?.SetPlaces(AtlasPlaces(), "ATLAS"); } catch { } }

        /// <summary>FILES's cards.</summary>
        internal void GoFilesHome()
        {
            _filesHome = true;
            if (Tab == "cabinet" && Prefs.Value.CabinetSub == "files") ShowTab();
        }

        /// <summary>From a card: the browser, in that folder.</summary>
        private void BrowseFrom(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { Say("NOT THERE: " + (folder ?? "?").ToUpperInvariant()); return; }
            _filesHome = false;
            ShowTab();
            if (_browser == null) { _filesHome = true; ShowTab(); return; }
            _browser.Navigate(folder);
            _browser.FocusIn();
        }

        internal void BrowseForSnapshot() => BrowseFrom(LabNow.Local());

        /// <summary>The mouse's back button in FILES: back through the folders, then home.</summary>
        private void FilesBack()
        {
            if (_browser != null && _browser.CanBack) _browser.Back();
            else GoFilesHome();
        }

        // ------------------------------------------------------------------ the cards

        private void FilesHome()
        {
            var head = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
            head.Children.Add(Cz.Head("Files", 24, "CzTextBrush"));
            head.Children.Add(Cz.Mono("PICK A PLACE  //  THE BAR'S HOME BUTTON, FILES, OR THE MOUSE'S BACK BUTTON BRING YOU HERE", 10, "CzAccentBrush"));
            _pane.Children.Add(head);

            var last = Prefs.Value.DocsFolder;
            if (!string.IsNullOrEmpty(last) && Directory.Exists(last))
            {
                var resume = new CzButton("PICK UP WHERE YOU LEFT OFF  ·  " + System.IO.Path.GetFileName(last.TrimEnd('\\')).ToUpperInvariant(), () => BrowseFrom(last), "", primary: true, height: 32, tip: last.ToUpperInvariant())
                { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
                _pane.Children.Add(resume);
            }

            void Group(string title, IEnumerable<(string name, string path, string glyph)> items, string empty)
            {
                _pane.Children.Add(Cz.Mono(title, 11, "CzSelectBrush").Also(t => t.Margin = new Thickness(0, 10, 0, 8)));
                var row = new WrapPanel();
                foreach (var (name, path, glyph) in items) row.Children.Add(FilesCard(name, path, glyph));
                if (row.Children.Count == 0) _pane.Children.Add(Cz.Text(empty, 12.5, "CzTextFaintBrush"));
                else _pane.Children.Add(row);
            }
            Group("CODEX", CodexItems(), Prefs.Value.CodexAuto ? "The Codex folder isn't there yet: Settings → Codex." : "No Codex folders yet: Settings → Codex.");
            var more = new List<(string, string, string)>();
            if (LabNow.Local() is string lab && Directory.Exists(lab)) more.Add(("The Lab", lab, ""));
            if (WarehousePath is string wh && Directory.Exists(wh)) more.Add(("The Warehouse", wh, ""));
            Group("CATALYZER  ·  WAREHOUSE", more, "The Lab and The Warehouse aren't set: Settings.");
        }

        private FrameworkElement FilesCard(string name, string path, string glyph)
        {
            var g = new Grid { Width = 250, Height = 88, Margin = new Thickness(0, 0, 12, 12), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = path.ToUpperInvariant() };
            g.Children.Add(new Glass { Cut = 10 });
            var hl = new System.Windows.Shapes.Path { Opacity = 0, IsHitTestVisible = false };
            g.SizeChanged += (s, e) => { hl.Data = Cz.Chamfer(e.NewSize.Width, e.NewSize.Height, 10); hl.Fill = Cz.T.Accent.A(0.12).Brush(); hl.Stroke = Cz.T.Accent.A(0.55).Brush(); };
            g.Children.Add(hl);
            var sp = new StackPanel { Margin = new Thickness(16, 14, 14, 10) };
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(Cz.Icon(glyph, 16, "CzAccentBrush").Also(t => t.VerticalAlignment = VerticalAlignment.Center));
            top.Children.Add(Cz.Text(name, 16, "CzTextBrush").Also(t => { t.Margin = new Thickness(10, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = 190; }));
            sp.Children.Add(top);
            sp.Children.Add(Cz.Mono(System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path) ?? "").ToUpperInvariant() + "  ▸  " + System.IO.Path.GetFileName(path).ToUpperInvariant(), 9, "CzTextFaintBrush").Also(t => { t.Margin = new Thickness(0, 12, 0, 0); t.TextTrimming = TextTrimming.CharacterEllipsis; }));
            g.Children.Add(sp);
            g.MouseEnter += (s, e) => hl.Opacity = 1;
            g.MouseLeave += (s, e) => hl.Opacity = 0;
            g.MouseLeftButtonUp += (s, e) => BrowseFrom(path);
            g.MouseRightButtonUp += (s, e) =>
            {
                new CzMenu().Show(g, name, new List<CzMenu.Item>
                {
                    new CzMenu.Item { Text = "Open in File Explorer", Glyph = "", Click = () => PluginHost.I?.OpenFolder(path) },
                    new CzMenu.Item { Text = "Copy path", Glyph = "", Click = () => { try { Clipboard.SetText(path); Say("COPIED  " + path.ToUpperInvariant()); } catch { } } },
                });
                e.Handled = true;
            };
            return g;
        }

        // ------------------------------------------------------------------ the browser's right-click (Atlas's own entries)

        private IEnumerable<(string label, Action run)> AtlasMenu(string path, bool isDir)
        {
            var list = new List<(string, Action)>();
            if (!isDir && PluginHost.I?.EditorFor(path) is DocEditorProvider prov)
            {
                list.Add(("Open in Atlas", () => OpenDoc(path)));
                if (prov.PopOut != null) list.Add(("Open in a " + prov.Name + " window", () => { try { prov.PopOut(path); } catch (Exception ex) { Say("COULDN'T POP IT OUT: " + ex.Message.ToUpperInvariant()); } }));
            }
            if (LabItemAt(path) is Lab.LabV2.Item it) list.Add(("Open in Catalyzer  ·  " + it.Name, () => RevealLabProject(it)));
            if (isDir && !Prefs.Value.CodexAuto && !Inside(path, LabNow.Local() ?? "\0") && !CodexItems().Any(i => string.Equals(i.path, path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
                list.Add(("Add to the Codex", () => AddCodexFolder(path)));
            return list;
        }
    }
}
