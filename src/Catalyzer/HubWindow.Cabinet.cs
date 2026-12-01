using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Catalyzer.Cabinet;
using Catalyzer.Lab;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// The File Cabinet and The Warehouse tabs (spec revision 2026-11-30 20:49): plain files in plain folders, shown as
    /// lists you can search, open and add to. Ideas and Notes are one .md each (<see cref="CabinetFiles"/>); Lists are
    /// bare-bones for now; The Warehouse shows each category folder's contents. Google Tasks feeds Ideas and Notes
    /// (<see cref="GoogleTasks"/>). Thin on purpose: Catalyzer is one window onto these folders, not their owner.
    /// </summary>
    public sealed partial class HubWindow
    {
        private readonly StackPanel _pane = new StackPanel { Margin = new Thickness(28, 6, 28, 20) };
        private readonly ScrollViewer _paneScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Visibility = Visibility.Collapsed };
        private readonly Dictionary<string, (DateTime at, DateTime dirTime, List<CabinetFiles.Entry> list)> _cabCache = new Dictionary<string, (DateTime, DateTime, List<CabinetFiles.Entry>)>(StringComparer.OrdinalIgnoreCase);
        private bool _gtBusy;

        private void InitCabinet()
        {
            _paneScroll.Content = _pane;
            GoogleTasks.ClientId = Prefs.Value.GoogleClientId; GoogleTasks.ClientSecret = Prefs.Value.GoogleClientSecret;
        }

        /// <summary>--snapshot: show a main tab and sub-tab (in memory only; snapshots never write settings).</summary>
        internal void TabForSnapshot(string tab, string sub)
        {
            CloseGit(); CloseNotes(); CloseFeed(); ClosePrompt(); Drawer(false);
            Prefs.Save(x => { x.Tab = tab; if (tab == "cabinet") x.CabinetSub = sub; else if (tab == "lab") x.LabSub = sub; else x.WarehouseSub = sub; });
            BuildTabBar(); RebuildButtons(); Filter();
        }

        // ------------------------------------------------------------------ places

        private string PlacePath(Locations.Place p) => Locations.Get(p, LabNow.Local(), Prefs.Value.Places, OneDrive.LocalRoot(Prefs.Value.LabDrive ?? "personal"));
        private string WarehousePath => PlacePath(Locations.Place.Warehouse);

        private void ChoosePlace(Locations.Place p)
        {
            var cur = PlacePath(p);
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = p + ": choose its folder", InitialDirectory = cur != null && Directory.Exists(cur) ? cur : OneDrive.LocalRoot(Prefs.Value.LabDrive ?? "personal") ?? "" };
            if (dlg.ShowDialog(this) != true) return;
            var stored = Locations.ToStored(dlg.FolderName, OneDrive.LocalRoot(Prefs.Value.LabDrive ?? "personal"));
            Prefs.Save(x => x.Places[Locations.Key(p)] = stored);
            Say(p.ToString().ToUpperInvariant() + "  //  " + dlg.FolderName.ToUpperInvariant());
            _cabCache.Clear();
            if (_drawerOpen) BuildSettings();
            ShowTab();
        }

        // ------------------------------------------------------------------ which view shows

        /// <summary>The Lab tab shows cards; the File Cabinet and The Warehouse show their lists.</summary>
        private void ShowTab()
        {
            bool cards = Tab == "lab";
            _scroll.Visibility = cards ? Visibility.Visible : Visibility.Collapsed;
            _paneScroll.Visibility = cards ? Visibility.Collapsed : Visibility.Visible;
            if (!cards) BuildPane();
        }

        private void BuildPane()
        {
            _pane.Children.Clear();
            if (Tab == "cabinet")
            {
                var sub = Prefs.Value.CabinetSub ?? "ideas";
                if (sub == "notes") CabinetList(Locations.Place.Notes, "notes");
                else if (sub == "lists") CabinetList(Locations.Place.Lists, "lists");
                else CabinetList(Locations.Place.Ideas, "ideas");
            }
            else WarehouseList();
        }

        private List<CabinetFiles.Entry> Cached(string folder)
        {
            DateTime dirTime = DateTime.MinValue;
            try { dirTime = Directory.GetLastWriteTimeUtc(folder); } catch { }
            if (_cabCache.TryGetValue(folder, out var c) && c.dirTime == dirTime && DateTime.Now - c.at < TimeSpan.FromSeconds(20)) return c.list;
            var list = CabinetFiles.List(folder);
            _cabCache[folder] = (DateTime.Now, dirTime, list);
            return list;
        }

        private bool Hit(CabinetFiles.Entry e, string q) => q == "" || e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Body.Contains(q, StringComparison.OrdinalIgnoreCase) || (e.Category ?? "").Contains(q, StringComparison.OrdinalIgnoreCase);

        private void CabinetList(Locations.Place place, string what)
        {
            var folder = PlacePath(place);
            var bar = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) };
            if (place == Locations.Place.Ideas) bar.Children.Add(new CzButton("NEW IDEA", () => NewEntryDialog(true), "", primary: true, height: 30) { Margin = new Thickness(0, 0, 8, 6) });
            if (place == Locations.Place.Notes) bar.Children.Add(new CzButton("NEW NOTE", () => NewEntryDialog(false), "", primary: true, height: 30) { Margin = new Thickness(0, 0, 8, 6) });
            if (place != Locations.Place.Lists)
                bar.Children.Add(new CzButton(_gtBusy ? "GOOGLE TASKS..." : "FROM GOOGLE TASKS", () => _ = ImportFromTasks(place == Locations.Place.Ideas), "", height: 30, tip: "SAVE EACH TASK HERE, READ IT BACK, THEN MARK IT DONE IN GOOGLE TASKS") { Margin = new Thickness(0, 0, 8, 6), IsEnabled = !_gtBusy });
            if (folder != null) bar.Children.Add(new CzButton("OPEN FOLDER", () => { Directory.CreateDirectory(folder); PluginHost.I?.OpenFolder(folder); }, "", height: 30) { Margin = new Thickness(0, 0, 8, 6) });
            bar.Children.Add(new CzButton("FOLDER…", () => ChoosePlace(place), "", height: 30, tip: "WHERE " + what.ToUpperInvariant() + " LIVE") { Margin = new Thickness(0, 0, 8, 6) });
            _pane.Children.Add(bar);
            if (folder == null) { _pane.Children.Add(Cz.Text("Choose the folder for " + what + " first (FOLDER…), or set The Lab: " + what + " default to The File Cabinet\\" + place + " next to it.", 13.5, "CzTextFaintBrush")); return; }
            var all = Directory.Exists(folder) ? Cached(folder) : new List<CabinetFiles.Entry>();
            var q = _search.Text.Trim();
            var shown = all.Where(e => Hit(e, q)).ToList();
            _pane.Children.Add(Cz.Mono(folder.ToUpperInvariant() + "   //   " + (q == "" ? all.Count + " " + what.ToUpperInvariant() : shown.Count + " OF " + all.Count + " MATCH \"" + q.ToUpperInvariant() + "\""), 10, "CzTextFaintBrush").Also(t => { t.Margin = new Thickness(0, 0, 0, 8); t.TextTrimming = TextTrimming.CharacterEllipsis; }));
            if (all.Count == 0) { _pane.Children.Add(Cz.Text(place == Locations.Place.Lists ? "No lists here yet. Lists get their own view later (md and csv); for now this shows the folder's files." : "Nothing here yet: " + (place == Locations.Place.Ideas ? "NEW IDEA" : "NEW NOTE") + ", or bring them in FROM GOOGLE TASKS.", 13.5, "CzTextFaintBrush")); return; }
            foreach (var e in shown.Take(400)) _pane.Children.Add(EntryRow(e, place));
            if (shown.Count > 400) _pane.Children.Add(Cz.Mono("+" + (shown.Count - 400) + " MORE  //  SEARCH (CTRL+F) TO NARROW", 10, "CzTextFaintBrush").Also(t => t.Margin = new Thickness(0, 8, 0, 0)));
        }

        private FrameworkElement EntryRow(CabinetFiles.Entry e, Locations.Place place)
        {
            var g = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 1, 0, 1), MinHeight = 40 };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var title = Cz.Text(e.Title, 14, "CzTextBrush"); title.TextTrimming = TextTrimming.CharacterEllipsis;
            left.Children.Add(title);
            var preview = e.Body.Replace("\n", "  ").Trim();
            if (place == Locations.Place.Notes && preview.StartsWith(e.Title)) preview = preview.Substring(e.Title.Length).Trim();
            if (preview != "") left.Children.Add(Cz.Text(preview.Length > 160 ? preview.Substring(0, 160) + "…" : preview, 11.5, "CzTextFaintBrush").Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
            g.Children.Add(left);
            var meta = string.Join("  ·  ", new[] { e.Created.ToString("yyyy-MM-dd"), e.Category, e.Status, e.Source == "google-tasks" ? "TASKS" : null, e.IsMd ? null : Path.GetExtension(e.Path).TrimStart('.').ToUpperInvariant() }.Where(x => !string.IsNullOrEmpty(x))).ToUpperInvariant();
            var m = Cz.Mono(meta, 9.5, "CzTextFaintBrush"); m.VerticalAlignment = VerticalAlignment.Center; m.Margin = new Thickness(16, 0, 4, 0);
            Grid.SetColumn(m, 1); g.Children.Add(m);
            var line = new System.Windows.Shapes.Rectangle { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0.5 };
            line.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "CzLineBrush"); Grid.SetColumnSpan(line, 2); g.Children.Add(line);
            g.ToolTip = e.Path;
            g.MouseLeftButtonUp += (s, a) => Launch.Shell(e.Path, null);
            g.MouseRightButtonUp += (s, a) => Launch.Shell("explorer.exe", "/select,\"" + e.Path + "\"");
            return g;
        }

        private void NewEntryDialog(bool idea)
        {
            var place = idea ? Locations.Place.Ideas : Locations.Place.Notes;
            var folder = PlacePath(place);
            if (folder == null) { ChoosePlace(place); return; }
            var d = Dialog(idea ? "New idea" : "New note", 620, onEsc: null);
            d.Body.Children.Add(Para(idea ? "One small file in your Ideas folder: the title is its name; the rest is yours. It starts unsorted." : "One small file in your Notes folder, named from its first line. Windows search finds it by any word in it.", 13));
            TextBox title = null;
            if (idea) { d.Body.Children.Add(Caption("idea")); var (tr, tb) = Field("e.g. A kcal counter that reads receipts"); title = tb; d.Body.Children.Add(tr); }
            d.Body.Children.Add(Caption(idea ? "more (optional)" : "note"));
            var (br, body) = Field(idea ? "anything about it" : "e.g. Mom's favourite colour: teal", "", 140);
            body.AcceptsReturn = true; body.TextWrapping = TextWrapping.Wrap; body.VerticalContentAlignment = VerticalAlignment.Top; body.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            d.Body.Children.Add(br);
            var (st, set) = Step(""); st.Visibility = Visibility.Collapsed; d.Body.Children.Add(st);
            d.Buttons.Children.Add(Btn("CANCEL", d.Close));
            d.Buttons.Children.Add(Btn("SAVE", () =>
            {
                try
                {
                    var path = idea ? CabinetFiles.NewIdea(folder, title.Text, body.Text) : CabinetFiles.NewNote(folder, body.Text);
                    Say("SAVED  //  " + Path.GetFileName(path).ToUpperInvariant());
                    _cabCache.Remove(folder); d.Close(); ShowTab();
                }
                catch (Exception ex) { st.Visibility = Visibility.Visible; set(ex.Message.ToUpperInvariant(), Tone.Warn, false); }
            }, "", primary: true));
            Dispatcher.BeginInvoke(new Action(() => (title ?? body).Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }

        // ------------------------------------------------------------------ google tasks

        private static (string id, string title) ListPref(string v) { if (string.IsNullOrEmpty(v)) return (null, null); var i = v.IndexOf('|'); return i < 0 ? (v, v) : (v.Substring(0, i), v.Substring(i + 1)); }

        private async Task ImportFromTasks(bool ideas)
        {
            if (_gtBusy) return;
            var place = ideas ? Locations.Place.Ideas : Locations.Place.Notes;
            var folder = PlacePath(place);
            var (listId, listTitle) = ListPref(ideas ? Prefs.Value.GoogleIdeasList : Prefs.Value.GoogleNotesList);
            if (!GoogleTasks.Configured || !GoogleTasks.SignedIn || listId == null || folder == null)
            { Drawer(true); Say("SET UP GOOGLE TASKS FIRST  //  SETTINGS → GOOGLE TASKS (SIGN IN, PICK THE " + (ideas ? "IDEAS" : "NOTES") + " LIST)"); return; }
            _gtBusy = true; ShowTab();
            Say("READING " + listTitle.ToUpperInvariant() + " IN GOOGLE TASKS...");
            try
            {
                var tasks = await GoogleTasks.Tasks(listId);
                var r = await GoogleTasks.Import(tasks, folder, ideas, t => GoogleTasks.Complete(listId, t.Id));
                Log.Write("google tasks → " + place + ": " + r.Say + (r.Problems.Count > 0 ? "  //  " + string.Join(" | ", r.Problems.Take(3)) : ""), show: true);
            }
            catch (Exception ex) { Log.Write("google tasks: " + ex.Message, show: true); }
            finally { _gtBusy = false; _cabCache.Remove(folder ?? ""); ShowTab(); }
        }

        /// <summary>Settings → Locations and Google Tasks.</summary>
        private FrameworkElement CabinetSettings()
        {
            var box = new StackPanel();
            foreach (var p in new[] { Locations.Place.Ideas, Locations.Place.Notes, Locations.Place.Lists, Locations.Place.Warehouse })
            {
                var pp = p;
                var path = PlacePath(p);
                bool set = Prefs.Value.Places.ContainsKey(Locations.Key(p));
                box.Children.Add(Cz.Mono((p == Locations.Place.Warehouse ? "THE WAREHOUSE" : "FILE CABINET → " + p.ToString().ToUpperInvariant()), 10, "CzTextDimBrush").Also(t => t.Margin = new Thickness(0, 10, 0, 4)));
                var row = new WrapPanel();
                row.Children.Add(Cz.Mono(path == null ? "NOT SET" : path.ToUpperInvariant() + (set ? "" : "  (DEFAULT, NEXT TO THE LAB)") + (path != null && !Directory.Exists(path) ? "  //  NOT THERE YET" : ""), 10.5, path != null && Directory.Exists(path) ? "CzTextBrush" : "CzWarnBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = 380; t.Margin = new Thickness(0, 0, 10, 6); }));
                row.Children.Add(new CzButton("CHOOSE", () => ChoosePlace(pp), "", height: 26) { Margin = new Thickness(0, 0, 6, 6) });
                if (path != null && Directory.Exists(path)) row.Children.Add(new CzButton("OPEN", () => PluginHost.I?.OpenFolder(path), "", height: 26) { Margin = new Thickness(0, 0, 6, 6) });
                box.Children.Add(row);
            }
            return box;
        }

        private FrameworkElement GoogleSettings()
        {
            var box = new StackPanel();
            box.Children.Add(Note("Google Tasks is how ideas and notes get in from your phone's widget: Catalyzer saves each task as a file, reads it back, then marks it done in Tasks (still there under Completed). It needs your own free Google client, once: console.cloud.google.com → a new project → APIs & Services → enable the Google Tasks API → OAuth consent screen (External, add yourself as a test user) → Credentials → Create OAuth client ID → Desktop app → copy its ID and secret here."));
            var (idRow, id) = Field("client ID (….apps.googleusercontent.com)", Prefs.Value.GoogleClientId ?? "", 34);
            id.LostKeyboardFocus += (s, e) => { var v = id.Text.Trim(); if (v == (Prefs.Value.GoogleClientId ?? "")) return; Prefs.Save(x => x.GoogleClientId = v == "" ? null : v); GoogleTasks.ClientId = v; };
            box.Children.Add(idRow);
            var (secRow, sec) = Field("client secret", Prefs.Value.GoogleClientSecret ?? "", 34);
            sec.LostKeyboardFocus += (s, e) => { var v = sec.Text.Trim(); if (v == (Prefs.Value.GoogleClientSecret ?? "")) return; Prefs.Save(x => x.GoogleClientSecret = v == "" ? null : v); GoogleTasks.ClientSecret = v; };
            box.Children.Add(secRow);
            var acts = new WrapPanel { Margin = new Thickness(0, 6, 0, 4) };
            if (!GoogleTasks.SignedIn)
                acts.Children.Add(new CzButton("SIGN IN WITH GOOGLE", async () =>
                {
                    GoogleTasks.ClientId = id.Text.Trim(); GoogleTasks.ClientSecret = sec.Text.Trim();
                    Prefs.Save(x => { x.GoogleClientId = GoogleTasks.ClientId; x.GoogleClientSecret = GoogleTasks.ClientSecret; });
                    Say("SIGNING IN TO GOOGLE TASKS  //  FINISH IN THE BROWSER");
                    try { await GoogleTasks.SignIn(CancellationToken.None); Say("SIGNED IN TO GOOGLE TASKS"); }
                    catch (Exception ex) { Log.Write("google sign-in: " + ex.Message, show: true); }
                    if (_drawerOpen) BuildSettings();
                }, "", primary: true, height: 28) { Margin = new Thickness(0, 0, 8, 6) });
            else
            {
                acts.Children.Add(Cz.Mono("SIGNED IN   ", 10.5, "CzOkBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 4, 6); }));
                CzButton Pick(string label, bool ideas)
                {
                    var (_, title) = ListPref(ideas ? Prefs.Value.GoogleIdeasList : Prefs.Value.GoogleNotesList);
                    CzButton b = null;
                    b = new CzButton(label + ": " + (title ?? "PICK A LIST").ToUpperInvariant() + "  ▾", async () =>
                    {
                        try
                        {
                            var lists = await GoogleTasks.Lists();
                            var items = lists.Select(l => new CzMenu.Item { Text = l.Title, Click = () => { Prefs.Save(x => { var v = l.Id + "|" + l.Title; if (ideas) x.GoogleIdeasList = v; else x.GoogleNotesList = v; }); if (_drawerOpen) BuildSettings(); } }).ToList();
                            items.Add(new CzMenu.Item { Separator = true });
                            items.Add(new CzMenu.Item { Text = "None", Click = () => { Prefs.Save(x => { if (ideas) x.GoogleIdeasList = null; else x.GoogleNotesList = null; }); if (_drawerOpen) BuildSettings(); } });
                            new CzMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }.Show(b, "GOOGLE TASKS LISTS", items);
                        }
                        catch (Exception ex) { Log.Write("google lists: " + ex.Message, show: true); }
                    }, "", height: 26) { Margin = new Thickness(0, 0, 8, 6) };
                    return b;
                }
                acts.Children.Add(Pick("IDEAS FROM", true));
                acts.Children.Add(Pick("NOTES FROM", false));
                acts.Children.Add(new CzButton("SIGN OUT", () => { GoogleTasks.SignOut(); if (_drawerOpen) BuildSettings(); }, "", height: 26) { Margin = new Thickness(0, 0, 8, 6) });
            }
            box.Children.Add(acts);
            return box;
        }

        // ------------------------------------------------------------------ the warehouse

        private static IEnumerable<string> Categories(string root) =>
            root != null && Directory.Exists(root) ? Directory.GetDirectories(root).Select(Path.GetFileName).Where(n => !LabV2.Skip(n)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase) : Enumerable.Empty<string>();

        private void WarehouseList()
        {
            var root = WarehousePath;
            var bar = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) };
            if (root != null && Directory.Exists(root)) bar.Children.Add(new CzButton("OPEN FOLDER", () => PluginHost.I?.OpenFolder(Path.Combine(root, Prefs.Value.WarehouseSub ?? "")), "", height: 30) { Margin = new Thickness(0, 0, 8, 6) });
            bar.Children.Add(new CzButton("FOLDER…", () => ChoosePlace(Locations.Place.Warehouse), "", height: 30, tip: "WHERE THE WAREHOUSE IS") { Margin = new Thickness(0, 0, 8, 6) });
            _pane.Children.Add(bar);
            if (root == null || !Directory.Exists(root)) { _pane.Children.Add(Cz.Text("Choose The Warehouse's folder first (FOLDER…): where finished work and releases go, a folder per category.", 13.5, "CzTextFaintBrush")); return; }
            var cat = Prefs.Value.WarehouseSub;
            var dir = cat != null && Directory.Exists(Path.Combine(root, cat)) ? Path.Combine(root, cat) : root;
            var q = _search.Text.Trim();
            var entries = new List<FileSystemInfo>();
            try { entries = new DirectoryInfo(dir).EnumerateFileSystemInfos().Where(f => !LabV2.Skip(f.Name) && !f.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)).Where(f => q == "" || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f is DirectoryInfo).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList(); } catch { }
            _pane.Children.Add(Cz.Mono(dir.ToUpperInvariant() + "   //   " + entries.Count + " ITEM(S)", 10, "CzTextFaintBrush").Also(t => t.Margin = new Thickness(0, 0, 0, 8)));
            if (entries.Count == 0) { _pane.Children.Add(Cz.Text("Nothing here yet.", 13.5, "CzTextFaintBrush")); return; }
            foreach (var f in entries.Take(400))
            {
                var g = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, MinHeight = 34, Margin = new Thickness(0, 1, 0, 1) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(Cz.Icon(f is DirectoryInfo ? "" : "", 13, f is DirectoryInfo ? "CzAccentBrush" : "CzTextDimBrush").Also(i => i.VerticalAlignment = VerticalAlignment.Center));
                var n = Cz.Text(f.Name, 14, "CzTextBrush"); n.VerticalAlignment = VerticalAlignment.Center; n.TextTrimming = TextTrimming.CharacterEllipsis; Grid.SetColumn(n, 1); g.Children.Add(n);
                var w = Cz.Mono(f.LastWriteTime.ToString("yyyy-MM-dd") + (f is FileInfo fi ? "  ·  " + Vault.Size(fi.Length) : ""), 9.5, "CzTextFaintBrush"); w.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(w, 2); g.Children.Add(w);
                var line = new System.Windows.Shapes.Rectangle { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0.5 };
                line.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "CzLineBrush"); Grid.SetColumnSpan(line, 3); g.Children.Add(line);
                var path = f.FullName; bool isDir = f is DirectoryInfo;
                g.MouseLeftButtonUp += (s, a) => { if (isDir) PluginHost.I?.OpenFolder(path); else Launch.Shell(path, null); };
                _pane.Children.Add(g);
            }
        }
    }
}
