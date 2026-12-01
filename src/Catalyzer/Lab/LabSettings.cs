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

        public bool GitHubDefault(string type) => type == "software" && SoftwareOnGitHub;

        public static LabSettings Current { get; set; } = new LabSettings();

        public JsonObject ToJson() => new JsonObject { ["v"] = 2, ["softwareOnGitHub"] = SoftwareOnGitHub };

        public static LabSettings FromJson(JsonNode n)
        {
            var s = new LabSettings();
            if (n is not JsonObject o) return s;
            try { if (o["softwareOnGitHub"] is JsonValue gh && gh.TryGetValue<bool>(out var g)) s.SoftwareOnGitHub = g; } catch { }
            return s;
        }
    }
}
