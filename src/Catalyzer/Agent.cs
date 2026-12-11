using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Catalyzer.Lab;
using Microsoft.Win32;

namespace Catalyzer
{
    /// <summary>
    /// The Atlas agent (2.17): <c>Catalyzer.exe --agent</c>. Catalyzer with no window, started when you sign in to Windows
    /// (a Run key, never a Windows service: a service runs before you sign in and can't see your OneDrive, your GitHub
    /// sign-in or your screen). Every 3 minutes it reads the settings again, writes this computer's status file
    /// (AtlasStatus.cs: the mesh) and looks at the Remote Inbox:
    ///   - with "add from Atlas Remote automatically" on, it adds each new project to the Lab with its defaults
    ///     (OneDrive first, GitHub as the Lab's GitHub settings say), exactly as ADD TO LAB does;
    ///   - discarded projects past 30 days are deleted from the inbox.
    /// It never writes settings.json (the app owns that file): what it did goes to agent.json, which the app reads and
    /// shows, and its log is agent-log.txt. One agent per PC (a named mutex); the app or the installer stops it with a
    /// named event. When no agent runs, the app does the same auto-add itself (the inbox's atomic claim means two PCs, or
    /// an app and an agent, never both add one).
    /// </summary>
    public static class Agent
    {
        public const string MutexName = @"Local\Catalyzer.Agent", StopName = @"Local\Catalyzer.AgentStop";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Catalyzer.Agent";
        public static readonly TimeSpan Every = TimeSpan.FromMinutes(3);
        public static string StateFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Catalyzer", "agent.json");

        // ------------------------------------------------------------------ the agent process

        public static int Run()
        {
            using var one = new Mutex(true, MutexName, out bool mine);
            if (!mine) return 0;
            using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName);
            Log.UseFile("agent-log.txt");
            Environment.SetEnvironmentVariable("GCM_INTERACTIVE", "never");   // never a sign-in window from a background job
            Environment.SetEnvironmentVariable("GIT_TERMINAL_PROMPT", "0");
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            Log.Write("agent: start (pid " + Environment.ProcessId + ")");
            var st = ReadState();
            st["pid"] = Environment.ProcessId; st["started"] = DateTime.Now.ToString("o");
            WriteState(st);
            while (true)
            {
                try { Tick(st).GetAwaiter().GetResult(); }
                catch (Exception ex) { Log.Write("agent: " + ex.Message); st["error"] = ex.Message; }
                st["at"] = DateTime.Now.ToString("o");
                WriteState(st);
                if (stop.WaitOne(Every)) break;
            }
            st["pid"] = 0; st["stopped"] = DateTime.Now.ToString("o"); WriteState(st);
            Log.Write("agent: stop");
            return 0;
        }

        private static async Task Tick(JsonObject st)
        {
            Prefs.Reload();
            var url = string.IsNullOrWhiteSpace(Prefs.Value.RemoteInbox) ? null : Prefs.Value.RemoteInbox;
            st["autoAdd"] = Prefs.Value.RemoteAutoAdd;
            if (url == null) { st["waiting"] = 0; st["error"] = null; await AtlasStatus.Write(agent: true, 0); return; }
            var list = await RemoteInbox.Look(url);
            var gone = await RemoteInbox.PruneDiscarded(url, list);
            if (gone.Count > 0) Log.Write("agent: deleted " + gone.Count + " discarded project(s) older than 30 days from the inbox");
            list = list.Where(e => !gone.Contains(e.Branch)).ToList();
            if (Prefs.Value.RemoteAutoAdd)
            {
                var added = await AutoAdd(url, list, s => Log.Write("agent: " + s));
                if (added.Count > 0)
                {
                    var arr = st["added"] as JsonArray ?? new JsonArray();
                    foreach (var a in added) arr.Add(new JsonObject { ["name"] = a.name, ["folder"] = a.folder, ["github"] = a.github, ["at"] = DateTime.Now.ToString("o") });
                    while (arr.Count > 50) arr.RemoveAt(0);
                    st["added"] = arr;
                    st["addedCount"] = (st["addedCount"]?.GetValue<int>() ?? 0) + added.Count;
                    list = await RemoteInbox.Look(url);
                }
            }
            st["waiting"] = list.Count(e => e.Kind == RemoteInbox.Kind.New);
            st["error"] = null;
            await AtlasStatus.Write(agent: true, list.Count(e => e.Kind == RemoteInbox.Kind.New));   // this computer's line in the mesh
        }

        /// <summary>
        /// Every new project in the inbox, added to the Lab with its defaults (name from its title, its category,
        /// description and group; GitHub when it's code and the Lab's settings say phone projects go on GitHub).
        /// A project whose name is taken is left for you. Used by the agent, and by the app when no agent runs.
        /// </summary>
        public static async Task<List<(string name, string folder, string github)>> AutoAdd(string url, List<RemoteInbox.Entry> list, Action<string> say)
        {
            var done = new List<(string, string, string)>();
            var lab = new LabRoot { Rel = Prefs.Value.LabPath, Drive = Prefs.Value.LabDrive ?? "personal" }.Local();
            if (lab == null || !Directory.Exists(lab)) { say?.Invoke("auto-add skipped: the Lab folder isn't set or isn't there"); return done; }
            var source = Prefs.Value.Roots.FirstOrDefault(Directory.Exists) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "source", "repos");
            var S = LabSettings.FromJson(SafeParse(Prefs.Value.LabSettings));
            List<LabGroups.Group> groups; try { groups = LabGroups.List(lab); } catch { groups = new List<LabGroups.Group>(); }
            foreach (var e in list.Where(e => e.Kind == RemoteInbox.Kind.New).ToList())
            {
                var name = RemoteInbox.SuggestName(e.Title);
                bool code = string.Equals(e.Category, "software", StringComparison.OrdinalIgnoreCase);
                var p = new RemoteInbox.AddPlan
                {
                    Name = name, Category = e.Category, Description = e.Description,
                    Group = groups.FirstOrDefault(g => string.Equals(g.Name, e.Group, StringComparison.OrdinalIgnoreCase) || g.Id == e.Group)?.Id,
                    GitHub = code && S.PhoneOnGitHub && S.SoftwareOnGitHub, GitHubName = name, Private = S.PrivateRepos,
                };
                try
                {
                    var r = await RemoteInbox.Add(url, e, p, lab, source, GitHub.Has, GitHub.Create, (step, text, ok, busy) => { if (!busy) say?.Invoke(name + ": " + text); });
                    if (r.Ok) { done.Add((name, r.Item?.Folder ?? r.Folder, r.GitHubUrl)); say?.Invoke("added " + name + " → " + (r.Item?.Folder ?? r.Folder) + (r.GitHubUrl != null ? " / " + r.GitHubUrl : "")); }
                    else say?.Invoke("left " + name + " in the inbox: " + r.Say);
                }
                catch (Exception ex) { say?.Invoke("left " + name + " in the inbox: " + ex.Message); }
            }
            return done;
        }

        private static JsonNode SafeParse(string s) { try { return string.IsNullOrWhiteSpace(s) ? null : JsonNode.Parse(s); } catch { return null; } }

        // ------------------------------------------------------------------ the app's side

        /// <summary>Is an agent running on this PC (for this user)?</summary>
        public static bool Alive()
        {
            try { if (Mutex.TryOpenExisting(MutexName, out var m)) { m.Dispose(); return true; } } catch (UnauthorizedAccessException) { return true; } catch { }
            return false;
        }

        public static bool Start()
        {
            if (Alive()) return true;
            try { Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--agent") { UseShellExecute = false, CreateNoWindow = true })?.Dispose(); return true; }
            catch (Exception ex) { Log.Write("agent start: " + ex.Message); return false; }
        }

        /// <summary>Ask it to stop (it finishes what it's doing first).</summary>
        public static void Stop() { try { using var ev = EventWaitHandle.OpenExisting(StopName); ev.Set(); } catch { } }

        /// <summary>Starts when you sign in to Windows (HKCU Run: Catalyzer.Agent).</summary>
        public static bool AtSignIn
        {
            get { try { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(RunName) != null; } catch { return false; } }
            set
            {
                try
                {
                    using var k = Registry.CurrentUser.CreateSubKey(RunKey);
                    if (value) k.SetValue(RunName, "\"" + Environment.ProcessPath + "\" --agent"); else k.DeleteValue(RunName, false);
                }
                catch (Exception ex) { Log.Write("agent run key: " + ex.Message, show: true); }
            }
        }

        public static JsonObject ReadState()
        {
            try { if (File.Exists(StateFile)) return JsonNode.Parse(File.ReadAllText(StateFile)) as JsonObject ?? new JsonObject(); } catch { }
            return new JsonObject();
        }

        private static void WriteState(JsonObject st)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StateFile));
                var tmp = StateFile + ".tmp";
                File.WriteAllText(tmp, st.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tmp, StateFile, true);
            }
            catch { }
        }
    }
}
