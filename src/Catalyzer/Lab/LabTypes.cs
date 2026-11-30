using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Catalyzer.Lab
{
    /// <summary>
    /// The Lab's project types. A type names the product (not the activity): it picks the starter docs and the starter
    /// folders inside the project's Lab folder. Pure data and rules, no UI, so it's tested on its own.
    /// </summary>
    public sealed class LabType
    {
        public string Id { get; init; } = "";
        public string Label { get; init; } = "";
        /// <summary>A Segoe Fluent Icons glyph.</summary>
        public string Glyph { get; init; } = "";
        /// <summary>One line for the picker.</summary>
        public string Hint { get; init; } = "";
        /// <summary>New projects of this type start with code (src, tools, ARCHITECTURE...). Others can switch it on.</summary>
        public bool CodeByDefault { get; init; }
        /// <summary>A container: it holds other projects and has no starter folders of its own.</summary>
        public bool Container { get; init; }
        /// <summary>Content types keep many small projects as folders in group repos (R29); NEW PROJECT defaults to a group.</summary>
        public bool Grouped { get; init; }
        /// <summary>The kinds of group this type offers (year, album...); "misc" is always added.</summary>
        public IReadOnlyList<string> GroupKinds { get; init; } = Array.Empty<string>();
        /// <summary>Besides catalyzer.json and *.md, what git tracks in a member's folder (R30's allowlist).</summary>
        public IReadOnlyList<string> Tracked { get; init; } = Array.Empty<string>();
        /// <summary>Starter folders inside the project's Lab folder.</summary>
        public IReadOnlyList<string> LabFolders { get; init; } = Array.Empty<string>();
        /// <summary>Where the type's projects live in the Lab unless Settings says otherwise (a Lab path). Category folders
        /// sit straight under Projects, flat (Aaron, 2026-11-30 17:59): Art, Business, Games, Literature, Music, Photography,
        /// Software, Video. Null = the label.</summary>
        public string DefaultHome { get; init; }
    }

    public static class LabTypes
    {
        public static readonly IReadOnlyList<LabType> All = new List<LabType>
        {
            new LabType { Id = "software", Label = "Software", Glyph = "", Hint = "an app, a tool, a library", CodeByDefault = true, LabFolders = new[] { "Assets", "Screenshots", "Releases", "Backups" } },
            new LabType { Id = "hardware", Label = "Hardware", Glyph = "", Hint = "a physical build, a device", LabFolders = new[] { "Photos", "CAD", "Datasheets", "Test logs", "Parts" }, Grouped = true, GroupKinds = new[] { "all" }, Tracked = new[] { "*.txt" } },
            new LabType { Id = "literature", Label = "Literature", Glyph = "", Hint = "a book, a story, an essay", LabFolders = new[] { "Drafts", "Research", "Images", "Exports" }, Grouped = true, GroupKinds = new[] { "series", "universe", "genre", "year", "area" }, Tracked = new[] { "*.txt", "*.docx", "*.odt", "*.rtf", "*.fountain" } },
            new LabType { Id = "games", Label = "Games", Glyph = "\uE7FC", Hint = "a game, a mod", LabFolders = new[] { "Design", "Assets", "Builds" } },
            new LabType { Id = "photography", Label = "Photography", Glyph = "\uE722", Hint = "a shoot, a series, focus stacks", LabFolders = new[] { "Raw", "Stacks", "Edits", "Exports" } },
            new LabType { Id = "art", Label = "Art", Glyph = "", Hint = "visual art, designs", LabFolders = new[] { "Sketches", "Works", "References", "Exports" }, Grouped = true, GroupKinds = new[] { "series", "genre", "year", "area" }, Tracked = new[] { "*.txt", "*.svg" } },
            new LabType { Id = "video", Label = "Video", Glyph = "", Hint = "a film, a series, a channel", LabFolders = new[] { "Footage", "Audio", "Project files", "Exports" }, Grouped = true, GroupKinds = new[] { "series", "channel", "year", "area" }, Tracked = new[] { "*.txt", "*.srt", "*.fountain" } },
            new LabType { Id = "music", Label = "Music", Glyph = "", Hint = "a track, an album", LabFolders = new[] { "Projects", "Stems", "Samples", "Exports" }, Grouped = true, GroupKinds = new[] { "year", "album", "genre" }, Tracked = new[] { "*.bwproject", "*.txt" } },
            new LabType { Id = "business", Label = "Business", Glyph = "", Hint = "a venture; can hold other projects", LabFolders = new[] { "Branding", "Finance", "Legal", "Marketing" }, Grouped = true, GroupKinds = new[] { "all" }, Tracked = new[] { "*.txt" } },
            new LabType { Id = "organization", Label = "Organization", Glyph = "", Hint = "a group of people, a nonprofit", LabFolders = new[] { "People", "Meetings", "Documents" } },
            new LabType { Id = "records", Label = "Records", Glyph = "\uE7C3", Hint = "lists, data, logs, backups: a file cabinet AI can edit", LabFolders = new[] { "Backups", "Media" }, Grouped = true, GroupKinds = new[] { "all" }, Tracked = new[] { "*.txt", "*.json", "*.csv" } },
            new LabType { Id = "collection", Label = "Collection", Glyph = "", Hint = "a bare container for related projects", Container = true },
        };

        public static LabType Find(string id) => All.FirstOrDefault(t => string.Equals(t.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>The label of a type id, or null for an unknown / missing one.</summary>
        public static string LabelOf(string id) => Find(id)?.Label;

        // ------------------------------------------------------------------ names and ids

        /// <summary>A project name is its folder and its GitHub repo name: letters, digits, '.', '_', '-' (GitHub's
        /// own rule), 1..80, and not '.' or '..'. Returns null when it's fine, else why not (capitals, for the UI).</summary>
        public static string NameProblem(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "TYPE A NAME";
            if (!Regex.IsMatch(name, @"^[A-Za-z0-9._-]{1,80}$")) return "NAME: LETTERS, DIGITS, . _ - ONLY (NO SPACES)";
            if (name.Trim('.').Length == 0) return "NAME CAN'T BE ONLY DOTS";
            if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) return "NAME CAN'T END IN .GIT";
            if (name.StartsWith(RetirePrefix, StringComparison.OrdinalIgnoreCase)) return "RETIRE-- IS FOR RETIRED PROJECTS";
            if (name.StartsWith("_") || name.StartsWith(".")) return "NAMES CAN'T START WITH _ OR . (THOSE ARE THE LAB'S OWN)";
            var reserved = new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
            if (reserved.Contains(name.Split('.')[0].ToUpperInvariant())) return "WINDOWS RESERVES THAT NAME";
            return null;
        }

        /// <summary>A project inside a group is only a folder (no GitHub repo of its own), so spaces are fine: "Song A".
        /// Any name OneDrive and Windows allow, up to 80 characters, not RETIRE-- / _ / . at the start.</summary>
        public static string MemberNameProblem(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "TYPE A NAME";
            name = name.Trim();
            if (name.Length > 80) return "NAME: 80 CHARACTERS AT MOST";
            if (LabManifest.LabFolderName(name) == null) return "NAME: NO \\ / : * ? \" < > | AND NO DOT AT THE END";
            if (name.StartsWith(RetirePrefix, StringComparison.OrdinalIgnoreCase)) return "RETIRE-- IS FOR RETIRED PROJECTS";
            if (name.StartsWith("_") || name.StartsWith(".")) return "NAMES CAN'T START WITH _ OR . (THOSE ARE THE LAB'S OWN)";
            var reserved = new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
            if (reserved.Contains(name.Split('.')[0].Trim().ToUpperInvariant())) return "WINDOWS RESERVES THAT NAME";
            return null;
        }

        /// <summary>The prefix every retired repo and branch gets (principles 05): RETIRE--MOSS.</summary>
        public const string RetirePrefix = "RETIRE--";

        /// <summary>"MOSS Oven_v2" → "moss-oven-v2": lower case, a-z 0-9 and single hyphens. Never empty.</summary>
        public static string Slug(string name)
        {
            var sb = new StringBuilder();
            foreach (var ch in (name ?? "").Normalize(NormalizationForm.FormKD))
            {
                var c = char.ToLowerInvariant(ch);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
                else if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            }
            var s = sb.ToString().Trim('-');
            if (s.Length > 40) s = s.Substring(0, 40).Trim('-');
            return s.Length == 0 ? "project" : s;
        }

        /// <summary>A project id that isn't taken yet: the slug, then slug-2, slug-3...</summary>
        public static string NewId(string name, IEnumerable<string> taken)
        {
            var used = new HashSet<string>(taken.Where(t => t != null), StringComparer.OrdinalIgnoreCase);
            var b = Slug(name);
            if (!used.Contains(b)) return b;
            for (int i = 2; ; i++) if (!used.Contains(b + "-" + i)) return b + "-" + i;
        }

        /// <summary>A valid id as written in a manifest (what <see cref="Slug"/> could produce).</summary>
        public static bool IsId(string id) => id != null && Regex.IsMatch(id, @"^[a-z0-9]+(-[a-z0-9]+)*$") && id.Length <= 40;

        // ------------------------------------------------------------------ the tree (ids → parent ids)

        /// <summary>
        /// Would giving <paramref name="child"/> the parent <paramref name="parent"/> make a loop? True when the parent
        /// is the child itself or one of its descendants. <paramref name="parentOf"/> maps id → parent id as it is now.
        /// </summary>
        public static bool MakesLoop(string child, string parent, IReadOnlyDictionary<string, string> parentOf)
        {
            if (parent == null) return false;
            if (string.Equals(child, parent, StringComparison.OrdinalIgnoreCase)) return true;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var p = parent; p != null && seen.Add(p); p = parentOf.TryGetValue(p, out var up) ? up : null)
                if (string.Equals(p, child, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The chain above a project, nearest first (stops at a missing parent or a loop already on disk).</summary>
        public static List<string> Ancestors(string id, IReadOnlyDictionary<string, string> parentOf)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { id };
            for (var p = parentOf.TryGetValue(id, out var x) ? x : null; p != null && seen.Add(p); p = parentOf.TryGetValue(p, out var up) ? up : null) list.Add(p);
            return list;
        }

        // ------------------------------------------------------------------ groups and the layout (R28-R30)

        /// <summary>The group kinds a type offers. "all" (Business, Hardware, Records) = ONE repo for the whole type, one folder
        /// per project (Aaron, 2026-11-29: as few repos as possible); those types get no "misc".</summary>
        public static IReadOnlyList<string> KindsOf(string type)
        {
            var k = Find(type)?.GroupKinds ?? Array.Empty<string>();
            return k.Contains("all") ? k.ToList() : k.Concat(new[] { "misc" }).ToList();
        }

        /// <summary>"Music" for music: the type container under the Lab root (R28).</summary>
        public static string Container(string type) => Find(type)?.Label ?? "Other";

        /// <summary>The Lab path (relative to the Lab root) of a project with its own repo: "Hardware/MOSS-HW".</summary>
        public static string LabPathFor(string type, string name) => Home(type) + "/" + name;

        /// <summary>The type's home folder under the Lab root (Settings → The Lab; default its label): "Media/Music".</summary>
        public static string Home(string type) => LabSettings.Current.Home(type);

        /// <summary>Which type's home holds this Lab path (the deepest home wins), or null.</summary>
        public static string TypeOfHome(string rel)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            string best = null; int len = -1;
            foreach (var t in All.Where(x => !x.Container))
            {
                var h = Home(t.Id);
                if ((rel.Equals(h, StringComparison.OrdinalIgnoreCase) || rel.StartsWith(h + "/", StringComparison.OrdinalIgnoreCase)) && h.Length > len) { best = t.Id; len = h.Length; }
            }
            return best;
        }

        /// <summary>The folder a group's kind lives in: year → "Years", album → "Albums"; misc has none (it IS "Misc").</summary>
        public static string KindFolder(string kind) => kind switch
        {
            "year" => "Years", "album" => "Albums", "genre" => "Genres", "series" => "Series", "universe" => "Universes",
            "channel" => "Channels", "area" => "Areas", _ => null,
        };

        /// <summary>A group's Lab path (Aaron, 2026-11-29: set in stone for Music): Music/Years/2026, Music/Albums/Ambient,
        /// Music/Misc. Folders a person can browse; each one is one group repo.</summary>
        public static string GroupPath(string type, string kind, string group) =>
            kind == "all" ? Home(type) : kind == "misc" || KindFolder(kind) == null ? Home(type) + "/Misc" : Home(type) + "/" + KindFolder(kind) + "/" + group;

        /// <summary>A group's repo name on GitHub (GitHub has no folders, so the name carries the path): Music-2026 (a year),
        /// Music-Album-Ambient, Music-Genre-Techno, Music-Misc.</summary>
        public static string GroupRepoName(string type, string kind, string group) => kind switch
        {
            "year" => Container(type) + "-" + group,
            "misc" => Container(type) + "-Misc",
            "all" => Container(type),
            _ => Container(type) + "-" + char.ToUpperInvariant(kind[0]) + kind.Substring(1) + "-" + group,
        };

        /// <summary>Why a group's name won't do for its kind (null = fine): a year is 4 digits, maybe a split letter (2027a).</summary>
        public static string GroupNameProblem(string kind, string group)
        {
            if (kind == "misc" || kind == "all") return null;
            if (NameProblem(group) is string np) return np;
            if (kind == "year" && !Regex.IsMatch(group, @"^(19|20)\d\d[a-z]?$")) return "A YEAR GROUP IS NAMED LIKE 2026 (OR 2027A WHEN SPLIT)";
            return null;
        }

        /// <summary>The .gitignore allowlist for a group (R30): ignore everything, then let in the group's own files
        /// (README, catalyzer.json, docs) and, in each member folder, catalyzer.json, *.md and the type's own files.</summary>
        public static string Allowlist(string type, IEnumerable<string> extra = null)
        {
            var lines = new List<string>
            {
                "# The Lab (R30): git tracks only what's listed here; everything else in this folder stays a OneDrive file.",
                "# More files: the project's TRACK FILES, or by hand: !/<member>/<path> or !/*/<pattern>.",
                "/*",
                "!/.gitignore", "!/README.md", "!/catalyzer.json", "!/lab-review.json", "!/docs/", "/docs/*", "!/docs/*.md",
                "!/*/",
                "/*/*",
                "!/*/catalyzer.json", "!/*/*.md",
            };
            foreach (var t in LabSettings.Current.Tracked(type)) lines.Add("!/*/" + t);
            lines.Add(AllowlistMarker);
            foreach (var x in extra ?? Enumerable.Empty<string>()) if (!string.IsNullOrWhiteSpace(x)) lines.Add(x.Trim());
            return string.Join("\n", lines) + "\n";
        }

        /// <summary>Lines below this one in a group's .gitignore are yours (TRACK FILES or by hand): The Lab keeps them when it
        /// rewrites the list above (Settings → The Lab → what git tracks → APPLY TO EXISTING GROUPS).</summary>
        public const string AllowlistMarker = "# --- yours: TRACK FILES adds here; The Lab keeps these when it updates the list above ---";

        /// <summary>GitHub refuses files over 100 MB; The Lab never commits one.</summary>
        public const long GitHubFileLimit = 100L * 1024 * 1024;

        public static int RepoWarn = 50, RepoRed = 100;
        public static long GroupWarnBytes = 800L * 1024 * 1024, GroupRedBytes = 1024L * 1024 * 1024;

        /// <summary>Guardrail state for a number of repos: 0 fine, 1 warn, 2 red (R33).</summary>
        public static int RepoLevel(int count) => count >= RepoRed ? 2 : count >= RepoWarn ? 1 : 0;
        public static int SizeLevel(long bytes) => bytes >= GroupRedBytes ? 2 : bytes >= GroupWarnBytes ? 1 : 0;

        /// <summary>A Lab path (relative to the Lab root): one or more safe folder names, '/'-separated. Null if unsafe.</summary>
        public static string LabPath(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            var segs = v.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segs.Length == 0 || segs.Length > 6) return null;
            foreach (var g in segs) if (LabManifest.LabFolderName(g) == null) return null;
            return string.Join("/", segs);
        }

        /// <summary>GitHub topics for a project: lab-&lt;type&gt; and lab-in-&lt;parent&gt; (lower case, ≤ 50 chars).</summary>
        public static List<string> Topics(string type, string parent)
        {
            var t = new List<string>();
            if (Find(type) is LabType lt) t.Add("lab-" + lt.Id);
            if (IsId(parent)) t.Add(("lab-in-" + parent).Length <= 50 ? "lab-in-" + parent : ("lab-in-" + parent).Substring(0, 50).Trim('-'));
            return t;
        }
    }
}
