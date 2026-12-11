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
        public void Forward() => _b.Forward();

        public void FocusIn() { try { _b.Focus(); } catch { } }
    }
}
