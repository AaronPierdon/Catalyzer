using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Catalyzer
{
    /// <summary>
    /// The mouse's side buttons and side wheel (2.15.1; an MX Master's thumb buttons and thumb wheel).
    ///   BACK:    closes the top thing (a menu, a dialog, a prompt, a panel, an open document, the drawer); with nothing
    ///            open, CODEX → FILES goes back a folder, then to its cards.
    ///   FORWARD: CODEX → FILES goes forward a folder.
    ///   Side wheel: scrolls whatever is under the pointer sideways (WPF never sees WM_MOUSEHWHEEL on its own).
    /// </summary>
    public partial class HubWindow
    {
        private const int WM_MOUSEHWHEEL = 0x020E;

        private void InitMouse()
        {
            AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler(OnSideButton), true);
            SourceInitialized += (s, e) =>
            {
                if (PresentationSource.FromVisual(this) is HwndSource src) src.AddHook(SideWheel);
            };
        }

        private void OnSideButton(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.XButton1)
            {
                if (CloseTop()) { e.Handled = true; return; }
                if (FilesBrowserTab && _browser != null) { try { FilesBack(); } catch { } e.Handled = true; }   // folders back, then FILES's cards
            }
            else if (e.ChangedButton == MouseButton.XButton2)
            {
                if (FilesBrowserTab && _browser != null && !DocShown) { try { _browser.Forward(); } catch { } e.Handled = true; }
            }
        }

        private bool DocShown => _doc != null && _doc.Visibility == Visibility.Visible;

        /// <summary>Close whatever is on top, the way Esc does (without clearing the search). False when nothing was open.</summary>
        private bool CloseTop()
        {
            if (CzMenu.CloseOpen()) return true;
            if (_noteEditCancel != null) { _noteEditCancel(); return true; }
            if (DialogOpen) { _dialogEsc?.Invoke(); return true; }
            if (PromptOpen) { ClosePrompt(); return true; }
            if (GitHubOpen) { CloseGitHub(); return true; }
            if (FeedOpen) { CloseFeed(); return true; }
            if (GitOpen) { CloseGit(); return true; }
            if (NotesOpen) { CloseNotes(); return true; }
            if (DocShown) { CloseDoc(); return true; }
            if (_drawerOpen) { Drawer(false); return true; }
            return false;
        }

        private IntPtr SideWheel(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg != WM_MOUSEHWHEEL) return IntPtr.Zero;
            int delta = (short)((long)wp >> 16 & 0xFFFF);
            var sv = Sideways(Mouse.DirectlyOver as DependencyObject);
            if (sv == null) return IntPtr.Zero;
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset + delta * 0.6);
            handled = true;
            return (IntPtr)1;
        }

        /// <summary>The nearest ScrollViewer above <paramref name="d"/> that can scroll sideways.</summary>
        private static ScrollViewer Sideways(DependencyObject d)
        {
            while (d != null)
            {
                if (d is ScrollViewer sv && sv.ScrollableWidth > 0) return sv;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }
    }
}
