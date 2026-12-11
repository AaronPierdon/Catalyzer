using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Catalyzer.Cabinet;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// CODEX → FILES (2.15): your own files, browsed inside Atlas with Nexus Explorer's browser (SDK API 8, the Nexus
    /// plugin). The rail's first section, ATLAS, is Atlas's own places (the ones in Settings: Ideas, Notes, Lists, the
    /// Warehouse, plus Me and the Lab) wherever they really are; Nexus's sections (quick folders, pins, drives) follow.
    /// Opening a file: inside Atlas when an editor handles it, a Glyph window from the right-click menu, else its
    /// Windows app. Without the Nexus plugin FILES is Atlas's own list (HubWindow.CodexFiles.cs).
    /// </summary>
    public partial class HubWindow
    {
        private Grid _browse;
        private IFileBrowser _browser;
        private bool _browserFailed;

        private Grid MakeBrowseLayer()
        {
            if (Prefs.Value.CabinetSub == "documents") Prefs.Value.CabinetSub = "files";   // 2.15.0's tab, merged into FILES
            return _browse = new Grid { Visibility = Visibility.Collapsed, Margin = new Thickness(28, 4, 28, 8) };
        }

        /// <summary>FILES shows the browser (the Nexus plugin is on and it started).</summary>
        private bool BrowserOn => !_browserFailed && PluginHost.I?.Browser != null;
        private bool FilesBrowserTab => Tab == "cabinet" && Prefs.Value.CabinetSub == "files" && BrowserOn;

        private void ShowDocuments(bool on)
        {
            if (_browse == null) return;
            if (on) EnsureBrowser();
            _browse.Visibility = on && _browser != null ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Atlas's rail: its standard places, by where they really are (no duplicates, missing ones left out).</summary>
        private IEnumerable<(string name, string path, string glyph)> AtlasPlaces()
        {
            var list = new List<(string, string, string)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string n, string p, string g)
            {
                if (string.IsNullOrEmpty(p)) return;
                try { p = Path.GetFullPath(p).TrimEnd('\\'); } catch { return; }
                if (Directory.Exists(p) && seen.Add(p)) list.Add((n, p, g));
            }
            Add("Me", MeFolder(), "");
            Add("Ideas", PlacePath(Locations.Place.Ideas), "");
            Add("Notes", PlacePath(Locations.Place.Notes), "");
            Add("Lists", PlacePath(Locations.Place.Lists), "");
            Add("The Lab", LabNow.Local(), "");
            Add("The Warehouse", WarehousePath, "");
            return list;
        }

        private string DocStart()
        {
            var last = Prefs.Value.DocsFolder;
            if (!string.IsNullOrEmpty(last) && Directory.Exists(last)) return last;
            return MeFolder() ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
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
                b.Opens = p => OpensInside(p) ? (OpensReadOnly(p) ? "ATLAS · VIEW" : "ATLAS", true) : ("OUTSIDE ↗", false);
                b.Menu = DocMenu;
                b.Opened += p => OpenDoc(p);
                b.Navigated += p => Prefs.Save(x => x.DocsFolder = p);
                b.Notice += m => Say(m);
                b.SetPlaces(AtlasPlaces(), "ATLAS");
                _browser = b;
                _browse.Children.Clear();
                _browse.Children.Add(b.View);
                b.Navigate(DocStart());
                ThemeService.I.Changed += () => { try { LookBrowser(b); } catch { } };
            }
            catch (Exception ex) { Log.Write("files browser: " + ex.Message); _browserFailed = true; _browser = null; ShowTab(); }
        }

        /// <summary>Places changed in Settings: the rail follows.</summary>
        private void RefreshAtlasRail() { try { _browser?.SetPlaces(AtlasPlaces(), "ATLAS"); } catch { } }

        private IEnumerable<(string label, Action run)> DocMenu(string path)
        {
            if (Directory.Exists(path)) yield break;
            var prov = PluginHost.I?.EditorFor(path);
            if (prov == null) yield break;
            yield return ("Open in Atlas", () => OpenDoc(path));
            if (prov.PopOut != null) yield return ("Open in a " + prov.Name + " window", () => { try { prov.PopOut(path); } catch (Exception ex) { Say("COULDN'T POP IT OUT: " + ex.Message.ToUpperInvariant()); } });
        }
    }
}
