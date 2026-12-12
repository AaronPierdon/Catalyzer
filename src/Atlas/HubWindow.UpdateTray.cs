using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Atlas.Sdk;

namespace Atlas
{
    /// <summary>
    /// Updates in the tray (Aaron, 2026-12-05: "a button or indicator on the tray icon showing an update is ready, and I
    /// click it to update"). Whenever Atlas itself or an installed app (any card with tools\install.ps1) has a newer
    /// version in its repo than the one installed, the tray icon shows (even with the window open) with a dot, its tip
    /// says how many, and a notice says which (once per set). A click opens the menu: UPDATE ALL, or one app at a time.
    /// Apps update first; Atlas updates itself last (that restarts it). On a second PC the repos arrive from OneDrive
    /// by themselves (sync), so a change made on one PC turns into an update offer on the other without a click.
    /// </summary>
    public sealed partial class HubWindow
    {
        private System.Drawing.Icon _trayPlain, _trayDot;
        private int _pendingUpdates;
        private bool _selfAfter;
        private readonly HashSet<string> _announced = new HashSet<string>();

        private sealed class Pending { public string Name, From, To; public bool Self; public Project Project; }

        private void InitUpdateTray()
        {
            if (PluginHost.I != null) PluginHost.I.BadgesChanged += () => Dispatcher.BeginInvoke(new Action(UpdateTray), System.Windows.Threading.DispatcherPriority.Background);
            Dispatcher.BeginInvoke(new Action(UpdateTray), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            // 2.22 (Aaron's note): the tray icon is always there, window open or not: its menu can always power Atlas off
            if (!Prefs.Offline) Loaded += (s, e) => { EnsureTray(); if (_tray != null) { _tray.Text = Tip(); _tray.Visible = true; } };
        }

        /// <summary>What has an update ready: installed apps whose repo version is newer, then Atlas itself.</summary>
        private List<Pending> PendingUpdates()
        {
            var l = new List<Pending>();
            foreach (var p in _board.Items.ToList())
            {
                if (IsSelf(p.Folder)) continue;
                if (_installs.TryGetValue(p.Folder, out var r) && r.Code == null) continue;   // installing right now
                var a = ReadApp(p);
                if (a?.Repo == null || !a.Exists) continue;                                     // only apps on this PC
                if (a.Installed == null || Norm(a.Repo) > Norm(a.Installed))
                    l.Add(new Pending { Name = p.Name, From = a.Installed != null ? V3(a.Installed) : "?", To = V3(a.Repo), Project = p });
            }
            var self = SelfProject(); var have = RunningVersion(); var repo = self != null ? RepoVersion(self.Folder) : null;
            if (!_updating && repo != null && repo > new Version(have.Major, have.Minor, Math.Max(0, have.Build)))
                l.Add(new Pending { Name = "Atlas", From = V3(have), To = V3(repo), Self = true });
            return l;
        }

        private void UpdateTray()
        {
            if (Prefs.Offline || _board == null) return;
            List<Pending> ups;
            try { ups = PendingUpdates(); } catch (Exception ex) { Log.Write("update tray: " + ex.Message); return; }
            _pendingUpdates = ups.Count;
            EnsureTray();
            if (_tray == null) return;
            if (ups.Count > 0)
            {
                _tray.Icon = DotIcon() ?? _trayPlain;
                _tray.Visible = true;
                var key = string.Join("|", ups.Select(u => u.Name + " " + u.To));
                if (_announced.Add(key))
                {
                    var names = string.Join(", ", ups.Select(u => u.Name + " " + u.To));
                    try { _tray.ShowBalloonTip(6000, ups.Count == 1 ? "An update is ready" : ups.Count + " updates are ready", names + "\nClick to update.", System.Windows.Forms.ToolTipIcon.None); } catch { }
                    Log.Write("updates ready: " + names);
                }
            }
            else
            {
                if (_trayPlain != null) _tray.Icon = _trayPlain;   // 2.22: it stays (always in the tray now)
            }
            _tray.Text = Tip();
        }

        /// <summary>The tray menu's update rows (empty when nothing is waiting).</summary>
        private List<CzMenu.Item> UpdateItems()
        {
            var ups = PendingUpdates();
            var items = new List<CzMenu.Item>();
            if (ups.Count == 0) return items;
            if (ups.Count > 1) items.Add(new CzMenu.Item { Text = "Update all (" + ups.Count + ")", Glyph = "", Hint = ups.Any(u => u.Self) ? "apps first, then Atlas restarts" : "one after another", Click = () => UpdateAll(ups) });
            foreach (var u in ups)
            {
                var uu = u;
                items.Add(new CzMenu.Item { Text = "Update " + u.Name + "  " + u.From + " → " + u.To, Glyph = "", Hint = u.Self ? "Atlas restarts" : "build, close, install, restart it", Click = () => UpdateOne(uu) });
            }
            items.Add(new CzMenu.Item { Separator = true });
            return items;
        }

        private void UpdateOne(Pending u)
        {
            if (u.Self) RunUpdate(); else RunInstall(u.Project);
            Dispatcher.BeginInvoke(new Action(UpdateTray), System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>Every app now; Atlas itself once they've all finished (its update restarts it).</summary>
        private void UpdateAll(List<Pending> ups)
        {
            foreach (var u in ups.Where(x => !x.Self)) RunInstall(u.Project);
            _selfAfter = ups.Any(x => x.Self);
            AfterInstall();
        }

        /// <summary>An install finished (or UPDATE ALL started): Atlas's own turn once no app is installing.</summary>
        private void AfterInstall()
        {
            Dispatcher.BeginInvoke(new Action(UpdateTray), System.Windows.Threading.DispatcherPriority.Background);
            if (!_selfAfter || _installs.Values.Any(r => r.Code == null)) return;
            _selfAfter = false;
            if (PendingUpdates().Any(u => u.Self)) RunUpdate();
        }

        /// <summary>Atlas's icon with a lit dot in the corner (made once).</summary>
        private System.Drawing.Icon DotIcon()
        {
            if (_trayDot != null || _trayPlain == null) return _trayDot;
            try
            {
                using var bmp = _trayPlain.ToBitmap();
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var c = (TryFindResource("CzSelectBrush") as SolidColorBrush)?.Color ?? Color.FromRgb(0x3C, 0xC8, 0xFF);
                    float d = bmp.Width * 0.46f, x = bmp.Width - d - 0.5f, y = bmp.Height - d - 0.5f;
                    using var ring = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 8, 12, 16));
                    using var dot = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, c.R, c.G, c.B));
                    g.FillEllipse(ring, x - 1, y - 1, d + 2, d + 2);
                    g.FillEllipse(dot, x, y, d, d);
                }
                _trayDot = System.Drawing.Icon.FromHandle(bmp.GetHicon());
            }
            catch (Exception ex) { Log.Write("tray dot: " + ex.Message); }
            return _trayDot;
        }
    }
}
