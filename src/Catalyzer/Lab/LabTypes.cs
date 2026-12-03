using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Catalyzer.Lab
{
    /// <summary>
    /// The Lab's project types (spec: docs/design/LAB.md). A type names the product, not the activity; its label is its
    /// category folder under Projects\ (flat), and it picks the starter folders. Pure data and rules, no UI.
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
        /// <summary>Starter folders inside the project's Lab folder.</summary>
        public IReadOnlyList<string> LabFolders { get; init; } = Array.Empty<string>();
        /// <summary>At most one project of this type in a Lab (Life: one per person, Aaron 2026-12-03).</summary>
        public bool OnePerLab { get; init; }
    }

    public static class LabTypes
    {
        public static readonly IReadOnlyList<LabType> All = new List<LabType>
        {
            new LabType { Id = "software", Label = "Software", Glyph = "", Hint = "an app, a tool, a library", CodeByDefault = true, LabFolders = new[] { "Assets", "Screenshots", "Releases" } },
            new LabType { Id = "hardware", Label = "Hardware", Glyph = "", Hint = "a physical build, a device", LabFolders = new[] { "Photos", "CAD", "Datasheets", "Test logs", "Parts" } },
            new LabType { Id = "literature", Label = "Literature", Glyph = "", Hint = "a book, a story, an essay", LabFolders = new[] { "Drafts", "Research", "Images", "Exports" } },
            new LabType { Id = "games", Label = "Games", Glyph = "\uE7FC", Hint = "a game, a mod", LabFolders = new[] { "Design", "Assets", "Builds" } },
            new LabType { Id = "photography", Label = "Photography", Glyph = "\uE722", Hint = "a shoot, a series, focus stacks", LabFolders = new[] { "Raw", "Stacks", "Edits", "Exports" } },
            new LabType { Id = "art", Label = "Art", Glyph = "", Hint = "visual art, designs", LabFolders = new[] { "Sketches", "Works", "References", "Exports" } },
            new LabType { Id = "video", Label = "Video", Glyph = "", Hint = "a film, a series, a channel", LabFolders = new[] { "Footage", "Audio", "Project files", "Exports" } },
            new LabType { Id = "music", Label = "Music", Glyph = "", Hint = "a track, an album", LabFolders = new[] { "Projects", "Stems", "Samples", "Exports" } },
            new LabType { Id = "business", Label = "Business", Glyph = "", Hint = "a venture; can hold other projects", LabFolders = new[] { "Branding", "Finance", "Legal", "Marketing" } },
            new LabType { Id = "organization", Label = "Organization", Glyph = "", Hint = "a group of people, a nonprofit", LabFolders = new[] { "People", "Meetings", "Documents" } },
            new LabType { Id = "life", Label = "Life", Glyph = "", Hint = "your life: plans, journal, health, money (one per person)", OnePerLab = true, LabFolders = new[] { "Journal" } },
            new LabType { Id = "records", Label = "Records", Glyph = "\uE7C3", Hint = "lists, data, logs, backups: a file cabinet AI can edit", LabFolders = new[] { "Backups", "Media" } },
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

        /// <summary>GitHub refuses files over 100 MB: they stay in the Lab folder, never in git.</summary>
        public const long GitHubFileLimit = 100L * 1024 * 1024;

        /// <summary>A Lab path (relative to the Lab root): one or more safe folder names, '/'-separated. Null if unsafe.</summary>
        public static string LabPath(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            var segs = v.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segs.Length == 0 || segs.Length > 6) return null;
            foreach (var g in segs) if (LabManifest.LabFolderName(g) == null) return null;
            return string.Join("/", segs);
        }
    }
}
