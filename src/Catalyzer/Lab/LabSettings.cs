using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Catalyzer.Lab
{
    /// <summary>
    /// The Lab's own settings (Settings → The Lab): per type (own repo or a group, the default group kind, starter
    /// folders, what git tracks in a group) and sync (interval, at start, which apps closing trigger it). Kept in
    /// lab.json in the TheLab repo so they follow Aaron to other PCs (a copy in settings.json covers a PC without it).
    /// Anything not set falls back to the type's built-in default (LabTypes).
    /// </summary>
    public sealed class LabSettings
    {
        public sealed class TypeSet
        {
            /// <summary>"group" or "repo" (null = the type's default).</summary>
            public string Storage, Kind;
            public List<string> Folders, Tracked;
        }

        public Dictionary<string, TypeSet> Types = new Dictionary<string, TypeSet>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Each type's home folder under the Lab root (Aaron, 2026-11-30): "Media/Music" for music. Where new projects
        /// of that type go, and where a type change offers to move a Lab folder. Unset = the type's label ("Music").</summary>
        public Dictionary<string, string> Homes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Group sync every N minutes (0 = off).</summary>
        public int SyncMinutes = 10;
        public bool SyncAtStart = true;
        /// <summary>Apps whose closing triggers a sync of the groups (matched against process names, spaces ignored).</summary>
        public List<string> SyncApps = new List<string> { "Bitwig" };
        /// <summary>The vault: every project's history bundled into &lt;Lab&gt;/_Vault (on by default), and how many monthly copies to keep.</summary>
        public bool VaultOn = true;
        public int VaultMonths = 12;
        /// <summary>OneDrive first, GitHub second (Aaron, 2026-11-29): GitHub is for code. New Software projects go on GitHub by
        /// default (switch per project); other types with code can opt in; everything else never touches GitHub.</summary>
        public bool SoftwareOnGitHub = false;   // OneDrive is the truth; GitHub is for publishing (Aaron, 2026-11-30)

        /// <summary>Can a new project of this type go on GitHub at all, and is it on by default?</summary>
        public static bool GitHubAllowed(string type, bool code) => type == "software" || code;
        public bool GitHubDefault(string type) => type == "software" && SoftwareOnGitHub;

        public static LabSettings Current { get; set; } = new LabSettings();

        // ------------------------------------------------------------------ what callers ask

        private TypeSet T(string type) => type != null && Types.TryGetValue(type, out var t) ? t : null;

        /// <summary>Do new projects of this type go in a group by default? Only content types can (they have kinds).</summary>
        public bool Grouped(string type) => LabTypes.Find(type) is LabType lt && lt.Grouped && (T(type)?.Storage ?? "group") == "group";

        /// <summary>The default kind for a new group of this type.</summary>
        public string Kind(string type)
        {
            var k = T(type)?.Kind;
            var kinds = LabTypes.KindsOf(type);
            if (k != null && kinds.Contains(k)) return k;
            return kinds.Contains("all") ? "all" : type == "music" ? "year" : "misc";
        }

        /// <summary>The type's home folder (a Lab path), never empty.</summary>
        public string Home(string type)
        {
            var id = LabTypes.Find(type)?.Id;
            if (id != null && Homes.TryGetValue(id, out var h) && CleanHome(h) is string ok) return ok;
            return LabTypes.Find(type) is LabType t ? (t.DefaultHome ?? t.Label) : "Other";
        }

        /// <summary>A home must be a safe Lab path whose folders aren't the Lab's own (_x, .x, [+] x).</summary>
        public static string CleanHome(string v)
        {
            var p = LabTypes.LabPath(v);
            if (p == null) return null;
            foreach (var seg in p.Split('/')) if (LabIndex.Skipped(seg)) return null;
            return p;
        }

        public IReadOnlyList<string> Folders(string type) => Clean(T(type)?.Folders) ?? LabTypes.Find(type)?.LabFolders ?? Array.Empty<string>();
        public IReadOnlyList<string> Tracked(string type) => Clean(T(type)?.Tracked, pattern: true) ?? LabTypes.Find(type)?.Tracked ?? Array.Empty<string>();

        public bool ClosingTriggers(string processName)
        {
            var p = (processName ?? "").Replace(" ", "");
            return p.Length > 0 && SyncApps.Any(a => !string.IsNullOrWhiteSpace(a) && p.StartsWith(a.Replace(" ", ""), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Only safe values: folder names (no paths), or simple patterns like *.als (no slashes, no '!').</summary>
        private static List<string> Clean(List<string> v, bool pattern = false)
        {
            if (v == null) return null;
            var o = new List<string>();
            foreach (var x in v.Select(s => (s ?? "").Trim()).Where(s => s.Length > 0))
            {
                if (pattern) { if (x.IndexOfAny(new[] { '/', '\\', '!', '#' }) < 0 && x.Length <= 60) o.Add(x); }
                else if (LabManifest.LabFolderName(x) != null && !x.StartsWith("_")) o.Add(x);
            }
            return o.Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
        }

        /// <summary>"Photos, CAD,  Test logs" → the list (for the settings fields).</summary>
        public static List<string> Split(string text) => (text ?? "").Split(',', ';', '\n').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

        // ------------------------------------------------------------------ JSON (lab.json → "settings")

        public JsonObject ToJson()
        {
            var types = new JsonObject();
            foreach (var kv in Types.OrderBy(k => k.Key))
            {
                var o = new JsonObject();
                if (kv.Value.Storage != null) o["storage"] = kv.Value.Storage;
                if (kv.Value.Kind != null) o["kind"] = kv.Value.Kind;
                if (kv.Value.Folders != null) o["folders"] = new JsonArray(kv.Value.Folders.Select(x => (JsonNode)x).ToArray());
                if (kv.Value.Tracked != null) o["tracked"] = new JsonArray(kv.Value.Tracked.Select(x => (JsonNode)x).ToArray());
                if (o.Count > 0) types[kv.Key] = o;
            }
            var homes = new JsonObject();
            foreach (var kv in Homes.OrderBy(k => k.Key)) if (CleanHome(kv.Value) is string h) homes[kv.Key] = h;
            return new JsonObject
            {
                ["types"] = types,
                ["homes"] = homes,
                ["sync"] = new JsonObject { ["minutes"] = SyncMinutes, ["atStart"] = SyncAtStart, ["apps"] = new JsonArray(SyncApps.Select(x => (JsonNode)x).ToArray()) },
                ["vault"] = new JsonObject { ["on"] = VaultOn, ["months"] = VaultMonths },
                ["softwareOnGitHub"] = SoftwareOnGitHub,
            };
        }

        /// <summary>Read tolerantly: anything missing or malformed keeps its default.</summary>
        public static LabSettings FromJson(JsonNode n)
        {
            var s = new LabSettings();
            if (n is not JsonObject o) return s;
            static List<string> L(JsonNode a) => a is JsonArray arr ? arr.Select(x => x?.GetValueKind() == System.Text.Json.JsonValueKind.String ? x.GetValue<string>() : null).Where(x => x != null).ToList() : null;
            static string S(JsonNode x) => x?.GetValueKind() == System.Text.Json.JsonValueKind.String ? x.GetValue<string>() : null;
            if (o["types"] is JsonObject types)
                foreach (var kv in types)
                {
                    if (LabTypes.Find(kv.Key) == null || kv.Value is not JsonObject t) continue;
                    var st = S(t["storage"]);
                    s.Types[LabTypes.Find(kv.Key).Id] = new TypeSet
                    {
                        Storage = st == "group" || st == "repo" ? st : null,
                        Kind = S(t["kind"]),
                        Folders = L(t["folders"]),
                        Tracked = L(t["tracked"]),
                    };
                }
            if (o["homes"] is JsonObject hs)
                foreach (var kv in hs)
                    if (LabTypes.Find(kv.Key) is LabType ht && CleanHome(S(kv.Value)) is string h) s.Homes[ht.Id] = h;
            if (o["sync"] is JsonObject sy)
            {
                try { if (sy["minutes"] is JsonValue m && m.TryGetValue<int>(out var mi) && mi >= 0 && mi <= 1440) s.SyncMinutes = mi; } catch { }
                try { if (sy["atStart"] is JsonValue a && a.TryGetValue<bool>(out var ab)) s.SyncAtStart = ab; } catch { }
                if (L(sy["apps"]) is List<string> apps) s.SyncApps = apps.Where(x => x.Trim().Length > 0).Take(20).ToList();
            }
            if (o["vault"] is JsonObject v)
            {
                try { if (v["on"] is JsonValue on && on.TryGetValue<bool>(out var b)) s.VaultOn = b; } catch { }
                try { if (v["months"] is JsonValue mo && mo.TryGetValue<int>(out var m) && m >= 1 && m <= 120) s.VaultMonths = m; } catch { }
            }
            try { if (o["softwareOnGitHub"] is JsonValue gh && gh.TryGetValue<bool>(out var g)) s.SoftwareOnGitHub = g; } catch { }
            return s;
        }

        public LabSettings Clone() => FromJson(ToJson());

        public TypeSet Edit(string type)
        {
            var id = LabTypes.Find(type)?.Id ?? throw new ArgumentException("unknown type " + type);
            if (!Types.TryGetValue(id, out var t)) Types[id] = t = new TypeSet();
            return t;
        }
    }
}
