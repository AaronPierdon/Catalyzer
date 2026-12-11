using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Catalyzer
{
    /// <summary>
    /// COMPUTERS on Atlas Home (2.19): every computer's status file (AtlasStatus.cs), so the Reactor, the laptop and the file
    /// server see each other. With no agent running, this app writes this computer's file itself every 3 minutes.
    /// </summary>
    public partial class HubWindow
    {
        private DispatcherTimer _statusTimer;

        private void InitMachines()
        {
            if (Prefs.Offline) return;
            _statusTimer = new DispatcherTimer(TimeSpan.FromMinutes(3), DispatcherPriority.Background, async (s, e) => await WriteMyStatus(), Dispatcher);
            _statusTimer.Start();
            var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            first.Tick += async (s, e) => { first.Stop(); await WriteMyStatus(); };
            first.Start();
        }

        private async Task WriteMyStatus()
        {
            if (Agent.Alive()) return;   // the agent writes it
            int waiting = InboxNew;
            await Task.Run(() => AtlasStatus.Write(agent: false, waiting, _inboxErr));
            if (Tab == "atlas") BuildPane();
        }

        private static string AgoCaps(DateTime t)
        {
            var d = DateTime.Now - t;
            return d.TotalMinutes < 1 ? "JUST NOW" : d.TotalMinutes < 60 ? (int)d.TotalMinutes + " MIN AGO" : d.TotalHours < 48 ? (int)d.TotalHours + " H AGO" : (int)d.TotalDays + " DAYS AGO";
        }

        /// <summary>Atlas Home's COMPUTERS: one line each, newest first; quiet ones (over 15 minutes) dimmed.</summary>
        private void MachinesSection()
        {
            var peers = AtlasStatus.Read();
            _pane.Children.Add(Cz.Mono("COMPUTERS", 11, "CzSelectBrush").Also(t => t.Margin = new Thickness(0, 14, 0, 8)));
            if (peers.Count == 0)
            {
                _pane.Children.Add(Cz.Text("No computer has checked in yet. Each one running Catalyzer (or its agent) writes a small status file next to the Lab every few minutes.", 12.5, "CzTextFaintBrush").Also(t => t.TextWrapping = TextWrapping.Wrap));
                return;
            }
            var row = new WrapPanel();
            foreach (var p in peers)
            {
                bool fresh = (DateTime.Now - p.At).TotalMinutes < 15;
                var g = new Grid { Width = 300, Margin = new Thickness(0, 0, 12, 12), Opacity = fresh ? 1 : 0.55 };
                g.Children.Add(new Glass { Cut = 10 });
                var sp = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
                var top = new StackPanel { Orientation = Orientation.Horizontal };
                top.Children.Add(Cz.Icon(p.Me ? "" : "", 15, fresh ? "CzAccentBrush" : "CzTextFaintBrush").Also(t => t.VerticalAlignment = VerticalAlignment.Center));
                top.Children.Add(Cz.Text(p.Machine + (p.Me ? "  (THIS ONE)" : ""), 14.5, "CzTextBrush").Also(t => { t.Margin = new Thickness(8, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; }));
                sp.Children.Add(top);
                sp.Children.Add(Cz.Mono((fresh ? "SEEN " : "LAST SEEN ") + AgoCaps(p.At) + "  ·  " + (p.Agent ? "AGENT" : "APP") + (p.App != null ? " " + p.App : ""), 9.5, fresh ? "CzOkBrush" : "CzTextFaintBrush").Also(t => t.Margin = new Thickness(0, 8, 0, 2)));
                var bits = p.Projects + " PROJECTS  ·  " + p.Here + " ON IT" + (p.Changed > 0 ? "  ·  " + p.Changed + " WITH CHANGES" : "") + (p.Ahead > 0 ? "  ·  " + p.Ahead + " TO PUSH" : "") + (p.Behind > 0 ? "  ·  " + p.Behind + " TO PULL" : "") + (p.InboxWaiting > 0 ? "  ·  INBOX " + p.InboxWaiting : "");
                sp.Children.Add(Cz.Mono(bits, 9.5, "CzTextDimBrush").Also(t => t.TextWrapping = TextWrapping.Wrap));
                if (!string.IsNullOrEmpty(p.Error)) sp.Children.Add(Cz.Mono("PROBLEM: " + p.Error.ToUpperInvariant(), 9, "CzWarnBrush").Also(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 4, 0, 0); }));
                g.Children.Add(sp);
                row.Children.Add(g);
            }
            _pane.Children.Add(row);
        }
    }
}
