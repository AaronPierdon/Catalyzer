using System;
using System.Text.Json.Nodes;

namespace Catalyzer.Lab
{
    /// <summary>
    /// The Lab's settings (2.0.0): only what the spec still needs. Kept as JSON in this PC's prefs. Older keys (per-type
    /// storage, homes, group sync, the vault switch) are ignored when read and dropped at the next save.
    /// </summary>
    public sealed class LabSettings
    {
        /// <summary>New code projects also go on GitHub. Off: OneDrive is the truth, GitHub is for publishing.</summary>
        public bool SoftwareOnGitHub = false;

        /// <summary>2.17: projects from Atlas Remote get a GitHub repo when they're code (and SoftwareOnGitHub's rule applies).</summary>
        public bool PhoneOnGitHub = true;
        /// <summary>2.17: new repos are private.</summary>
        public bool PrivateRepos = true;
        /// <summary>2.17: a decommissioned project's GitHub repo: "ask" (archive, then ask about deleting), "delete" (archive,
        /// then delete once the Lab's backup is checked), "archive" (archive only), "never" (GitHub untouched).</summary>
        public string OnDecommission = "ask";
        /// <summary>2.17: the GitHub defaults have been reviewed once (the slide-up after signing in).</summary>
        public bool GitHubSetupDone;

        public bool GitHubDefault(string type) => type == "software" && SoftwareOnGitHub;

        public static LabSettings Current { get; set; } = new LabSettings();

        public JsonObject ToJson() => new JsonObject
        {
            ["v"] = 2, ["softwareOnGitHub"] = SoftwareOnGitHub, ["phoneOnGitHub"] = PhoneOnGitHub, ["privateRepos"] = PrivateRepos,
            ["onDecommission"] = OnDecommission, ["gitHubSetupDone"] = GitHubSetupDone,
        };

        public static LabSettings FromJson(JsonNode n)
        {
            var s = new LabSettings();
            if (n is not JsonObject o) return s;
            try { if (o["softwareOnGitHub"] is JsonValue gh && gh.TryGetValue<bool>(out var g)) s.SoftwareOnGitHub = g; } catch { }
            try { if (o["phoneOnGitHub"] is JsonValue v1 && v1.TryGetValue<bool>(out var b1)) s.PhoneOnGitHub = b1; } catch { }
            try { if (o["privateRepos"] is JsonValue v2 && v2.TryGetValue<bool>(out var b2)) s.PrivateRepos = b2; } catch { }
            try { if (o["onDecommission"] is JsonValue v3 && v3.TryGetValue<string>(out var s3) && s3 is "ask" or "delete" or "archive" or "never") s.OnDecommission = s3; } catch { }
            try { if (o["gitHubSetupDone"] is JsonValue v4 && v4.TryGetValue<bool>(out var b4)) s.GitHubSetupDone = b4; } catch { }
            return s;
        }
    }
}
