using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Catalyzer.Lab;
using Catalyzer.Sdk;

namespace Catalyzer
{
    /// <summary>
    /// The app's side of the Atlas agent (Agent.cs, 2.17): Settings → Atlas agent (running or not, start at sign-in,
    /// add from Atlas Remote automatically, START / STOP), what it did (agent.json → a toast and a rescan), and the
    /// stand-in: with auto-add on and no agent running, this app adds new inbox projects itself on its 3-minute check.
    /// </summary>
    public partial class HubWindow
    {
        /// <summary>Called on each inbox check: what the agent added since this app last looked.</summary>
        private void AgentNews()
        {
            var st = Agent.ReadState();
            int count = 0; try { count = st["addedCount"]?.GetValue<int>() ?? 0; } catch { }
            int seen = Prefs.Value.AgentAddedSeen;
            if (count < seen) { Prefs.Save(x => x.AgentAddedSeen = count); return; }   // a fresh agent.json
            if (count == seen) return;
            var names = (st["added"] as JsonArray)?.Skip(Math.Max(0, ((st["added"] as JsonArray)?.Count ?? 0) - (count - seen))).Select(n => n?["name"]?.GetValue<string>()).Where(n => n != null).ToList();
            Prefs.Save(x => x.AgentAddedSeen = count);
            Say("THE ATLAS AGENT ADDED " + (count - seen) + " PROJECT(S) FROM ATLAS REMOTE" + (names != null && names.Count > 0 ? "  //  " + string.Join(", ", names).ToUpperInvariant() : ""));
            Log.Write("agent added " + (count - seen) + " project(s): " + string.Join(", ", names ?? new System.Collections.Generic.List<string>()), show: true);
            _board.Rescan();
        }

        /// <summary>No agent running and auto-add on: this app adds them (the inbox's claim keeps it to one adder).</summary>
        private async Task<bool> StandInAutoAdd(string url)
        {
            if (!Prefs.Value.RemoteAutoAdd || Agent.Alive() || _inbox.All(e => e.Kind != RemoteInbox.Kind.New)) return false;
            var done = await Agent.AutoAdd(url, _inbox.ToList(), s => Log.Write("auto-add: " + s));
            if (done.Count == 0) return false;
            Say("ADDED " + done.Count + " PROJECT(S) FROM ATLAS REMOTE  //  " + string.Join(", ", done.Select(x => x.name)).ToUpperInvariant());
            _board.Rescan();
            return true;
        }

        private FrameworkElement AgentSettings()
        {
            var box = new StackPanel();
            bool alive = Agent.Alive();
            var st = Agent.ReadState();
            string at = null; try { at = st["at"]?.GetValue<string>(); } catch { }
            string err = null; try { err = st["error"]?.GetValue<string>(); } catch { }
            var line = alive ? "RUNNING" + (DateTime.TryParse(at, out var t) ? "  //  LAST LOOKED " + t.ToString("HH:mm") : "") : "NOT RUNNING";
            box.Children.Add(Cz.Mono(line, 10.5, alive ? "CzOkBrush" : "CzTextFaintBrush").Also(x => x.Margin = new Thickness(0, 6, 0, 4)));
            if (alive && !string.IsNullOrEmpty(err)) box.Children.Add(Cz.Mono("LAST PROBLEM: " + err.ToUpperInvariant(), 9.5, "CzWarnBrush").Also(x => { x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 0, 0, 4); }));
            box.Children.Add(Note("Catalyzer with no window, for the PC that's always on (Reactor): it watches the Remote Inbox every 3 minutes and does the Lab's background jobs even when this window is closed or updating. It starts when you sign in to Windows (not a Windows service: a service can't see your OneDrive or your GitHub sign-in)."));
            box.Children.Add(new CzToggle(Agent.AtSignIn, v => { Agent.AtSignIn = v; if (v) Agent.Start(); BuildSettings(); }, "Start the agent when I sign in") { Margin = new Thickness(0, 4, 0, 4) });
            box.Children.Add(new CzToggle(Prefs.Value.RemoteAutoAdd, v => { Prefs.Save(x => x.RemoteAutoAdd = v); BuildSettings(); }, "Add projects from Atlas Remote automatically") { Margin = new Thickness(0, 4, 0, 4), ToolTip = "NO QUESTIONS: NAME FROM ITS TITLE, ITS CATEGORY AND GROUP, GITHUB AS SETTINGS → GITHUB SAYS  //  A NAME THAT'S TAKEN IS LEFT FOR YOU" });
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            if (alive) row.Children.Add(new CzButton("STOP IT", () => { Agent.Stop(); Say("THE AGENT STOPS ONCE IT FINISHES WHAT IT'S DOING"); Dispatcher.BeginInvoke(new Action(() => { if (_drawerOpen) BuildSettings(); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle); }, "", height: 26) { Margin = new Thickness(0, 0, 8, 6) });
            else row.Children.Add(new CzButton("START IT", () => { Say(Agent.Start() ? "THE ATLAS AGENT IS RUNNING" : "COULDN'T START THE AGENT  //  SEE THE LOG"); _ = Task.Delay(1200).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() => { if (_drawerOpen) BuildSettings(); }))); }, "", height: 26) { Margin = new Thickness(0, 0, 8, 6) });
            row.Children.Add(new CzButton("ITS LOG", () => Launch.Shell(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Catalyzer", "agent-log.txt"), null), "", height: 26) { Margin = new Thickness(0, 0, 8, 6) });
            box.Children.Add(row);
            return box;
        }
    }
}
