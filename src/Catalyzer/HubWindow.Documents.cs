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
    /// CODEX → DOCUMENTS (2026-12-10): your own files, browsed inside Atlas with Nexus Explorer's browser (SDK API 8,
    /// the Nexus plugin). Opening a file: inside Atlas when an editor handles it (Glyph: notes as pages, text, PDFs), a
    /// Glyph window from the right-click menu, else its Windows app. Without the Nexus plugin: Atlas's own FILES list.
    /// </summary>
    public partial class HubWindow
    {
        private Grid _browse;
        private IFileBrowser _browser;
        private bool _browserTried;

        private Grid MakeBrowseLayer() => _browse = new Grid { Visibility = Visibility.Collapsed, Margin = new Thickness(28, 4, 28, 8) };

        private bool DocsTab => Tab == "cabinet" && Prefs.Value.CabinetSub == "documents";

        private void ShowDocuments(bool on)
        {
            if (_browse == null) return;
            _browse.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on) return;
            EnsureBrowser();
        }

        private IEnumerable<(string name, string path, string glyph)> DocPlaces()
        {
            var list = new List<(string, string, string)>();
            void Add(string n, string p, string g) { if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) list.Add((n, p, g)); }
            Add("Me", MeFolder(), "");
            Add("Codex", CodexRoot() ?? PlacePath(Locations.Place.Notes), "");
            Add("The Lab", LabNow.Local(), "");
            Add("The Warehouse", WarehousePath, "");
            try { Add("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), ""); } catch { }
            return list;
        }

        private string DocStart()
        {
            var last = Prefs.Value.DocsFolder;
            if (!string.IsNullOrEmpty(last) && Directory.Exists(last)) return last;
            return MeFolder() ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        private void EnsureBrowser()
        {
            if (_browser != null || _browserTried) return;
            _browserTried = true;
            var prov = PluginHost.I?.Browser;
            if (prov == null) { NoBrowser(); return; }
            try
            {
                var b = prov.Create();
                b.SetLook(() => Col("CzTextBrush"), () => Col("CzAccentBrush"), () => Col("CzSelectBrush"), () => Col("CzTextFaintBrush"), () => Col("CzWarnBrush"));
                b.Opens = p => OpensInside(p) ? (OpensReadOnly(p) ? "ATLAS · VIEW" : "ATLAS", true) : ("OUTSIDE ↗", false);
                b.Menu = DocMenu;
                b.Opened += p => OpenDoc(p);
                b.Navigated += p => Prefs.Save(x => x.DocsFolder = p);
                b.Notice += m => Say(m);
                b.SetPlaces(DocPlaces());
                _browser = b;
                _browse.Children.Clear();
                _browse.Children.Add(b.View);
                b.Navigate(DocStart());
                ThemeService.I.Changed += () => { try { b.SetLook(() => Col("CzTextBrush"), () => Col("CzAccentBrush"), () => Col("CzSelectBrush"), () => Col("CzTextFaintBrush"), () => Col("CzWarnBrush")); } catch { } };
            }
            catch (Exception ex) { Log.Write("documents browser: " + ex.Message); NoBrowser(); }
        }

        private IEnumerable<(string label, Action run)> DocMenu(string path)
        {
            if (Directory.Exists(path)) yield break;
            var prov = PluginHost.I?.EditorFor(path);
            if (prov == null) yield break;
            yield return ("Open in Atlas", () => OpenDoc(path));
            if (prov.PopOut != null) yield return ("Open in a " + prov.Name + " window", () => { try { prov.PopOut(path); } catch (Exception ex) { Say("COULDN'T POP IT OUT: " + ex.Message.ToUpperInvariant()); } });
        }

        /// <summary>No Nexus plugin: say so, and offer Atlas's own list (CODEX → FILES).</summary>
        private void NoBrowser()
        {
            _browse.Children.Clear();
            var sp = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(Cz.Head("DOCUMENTS", 22, "CzTextBrush"));
            sp.Children.Add(Para("DOCUMENTS uses Nexus Explorer's browser, which comes with the Nexus plugin. Turn the plugin on in Settings → Plugins (Nexus has to be installed), or use Atlas's own list of the Codex meanwhile.", 13.5).Also(t => t.Margin = new Thickness(0, 8, 0, 10)));
            sp.Children.Add(new CzButton("CODEX → FILES", () => { Prefs.Save(x => x.CabinetSub = "files"); BuildTabBar(); }, "", primary: true, height: 30) { HorizontalAlignment = HorizontalAlignment.Left });
            _browse.Children.Add(sp);
        }
    }
}
