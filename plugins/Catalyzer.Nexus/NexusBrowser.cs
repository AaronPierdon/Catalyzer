using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Catalyzer.Sdk;
using Nexus.UI.Wpf;

namespace Catalyzer.Nexus
{
    /// <summary>API 8: Nexus Explorer's browser (the kit's NxFileBrowser) inside Atlas, for Codex → FILES.</summary>
    internal sealed class NexusBrowser : IFileBrowser
    {
        public static FileBrowserProvider Provider() => new FileBrowserProvider { Name = "Nexus Explorer", Create = () => new NexusBrowser() };

        private readonly NxFileBrowser _b = new NxFileBrowser();

        public NexusBrowser()
        {
            _b.Opened += p => Opened?.Invoke(p);
            _b.Navigated += p => Navigated?.Invoke(p);
            _b.Notice += m => Notice?.Invoke(m);
        }

        public FrameworkElement View => _b;
        public string Current => _b.Current;
        public void Navigate(string folder) => _b.Navigate(folder);
        public void SetPlaces(IEnumerable<(string name, string path, string glyph)> places, string title = null)
        {
            _b.PlacesTitle = title ?? "PLACES";
            _b.Places.Clear();
            foreach (var p in places) _b.Places.Add(p);
            _b.ApplyLook();
        }
        public Func<string, (string text, bool lit)?> Opens { set { _b.Opens = value; _b.ApplyLook(); } }
        public Func<string, IEnumerable<(string label, Action run)>> Menu { set => _b.Menu = value; }
        public event Action<string> Opened;
        public event Action<string> Navigated;
        public event Action<string> Notice;

        public void SetLook(Func<Color> ink, Func<Color> accent, Func<Color> select, Func<Color> faint, Func<Color> warn)
        {
            _b.Look = new NxFileBrowser.BrowserLook { Ink = ink, Accent = accent, Select = select, Faint = faint, Warn = warn };
            _b.ApplyLook();
        }

        public void Back() => _b.BackOrUp();
        public bool CanBack => _b.CanBack;
        public void SetRail(bool quick, bool pins, bool drives) { _b.ShowQuick = quick; _b.ShowNexusPins = pins; _b.ShowDrives = drives; _b.ApplyLook(); }
        public bool RailCollapsed { get => _b.RailCollapsed; set => _b.RailCollapsed = value; }
        public event Action<bool> RailToggled { add => _b.RailToggled += value; remove => _b.RailToggled -= value; }
        public Action Home { set => _b.Home = value; }
        public void AddMenu(string key, Func<string, bool, IEnumerable<(string label, Action run)>> items) => _b.AddMenu(key, items);
        public void RemoveMenu(string key) => _b.RemoveMenu(key);
        public void Forward() => _b.Forward();

        public void FocusIn() { try { _b.Focus(); } catch { } }
    }
}
