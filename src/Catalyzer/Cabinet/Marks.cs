using System;
using System.Collections.Generic;
using System.Linq;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// Folder marks (principles 07, 9.2.0): a short tag in square brackets at the start of a top-level or key container
    /// folder's name that says what the folder is. Aaron's set (2026-12-01):
    /// <c>[▤]</c> drawer (stays put, the folders inside move; used when drawers have loose sibling folders and should sort
    /// on top), <c>[→]</c> incoming (unsorted, things coming in), <c>[←]</c> leaving (exports), <c>[⏣]</c> archives and
    /// backups, <c>[⌬]</c> app data, temp and dev space. Marked folders, and folders starting with <c>_</c> or <c>.</c>
    /// (inside repos and The Lab's own folders), are never projects, categories or entries. Each mark is a setting; a mark
    /// used before (and the 2.2.0 marks <c>[+]</c> and <c>[=]</c>) keeps being skipped, so renaming never surfaces old folders.
    /// </summary>
    public static class Marks
    {
        public enum Kind { Drawer, Incoming, Leaving, Archives, AppData }
        public static readonly IReadOnlyDictionary<Kind, string> Defaults = new Dictionary<Kind, string>
        { [Kind.Drawer] = "[▤]", [Kind.Incoming] = "[→]", [Kind.Leaving] = "[←]", [Kind.Archives] = "[⏣]", [Kind.AppData] = "[⌬]" };
        /// <summary>Marks Catalyzer used before 2.2.2: always skipped.</summary>
        public static readonly string[] Legacy = { "[+]", "[=]" };

        private static Dictionary<Kind, string> _now = new Dictionary<Kind, string>(Defaults);
        private static HashSet<string> _skip = Build(null);

        public static string Of(Kind k) => _now[k];
        public static string Archive => _now[Kind.Archives];

        public static void Set(IDictionary<string, string> chosen, IEnumerable<string> older = null)
        {
            _now = Defaults.ToDictionary(kv => kv.Key, kv => chosen != null && chosen.TryGetValue(kv.Key.ToString(), out var v) && Valid(v) ? v : kv.Value);
            _skip = Build(older);
        }

        private static HashSet<string> Build(IEnumerable<string> older) =>
            new HashSet<string>(Defaults.Values.Concat(_now?.Values ?? Enumerable.Empty<string>()).Concat(Legacy).Concat((older ?? Enumerable.Empty<string>()).Where(Valid)), StringComparer.Ordinal);

        /// <summary>A mark: 1–6 characters, nothing Windows refuses in names (&lt; &gt; : " / \ | ? *), no spaces, no
        /// trailing dot.</summary>
        public static bool Valid(string m) =>
            !string.IsNullOrEmpty(m) && m.Length <= 6 && m.IndexOfAny("<>:\"/\\|?* \t".ToCharArray()) < 0 && !m.EndsWith(".");

        /// <summary>Never a project, a category or an entry.</summary>
        public static bool Skip(string name) =>
            string.IsNullOrEmpty(name) || name.StartsWith("_") || name.StartsWith(".") || _skip.Any(m => name.StartsWith(m, StringComparison.Ordinal));

        public static string ArchiveFolderName => Archive + " Archives";
        /// <summary>Where an idea's or note's pictures and files live: <c>&lt;folder&gt;\[⌬] Attachments\&lt;id&gt;\</c>
        /// (Aaron, 2026-12-01), linked from the .md as <c>![x](&lt;[⌬] Attachments/&lt;id&gt;/a.png&gt;)</c>.</summary>
        public static string AttachmentsFolderName => Of(Kind.AppData) + " Attachments";

        /// <summary>An archives folder (this mark, the default, or 2.2.0's <c>[=]</c>): BACK UP never zips these into a new
        /// backup. Everything else in the folder, attachments included, goes in.</summary>
        public static bool IsArchives(string name) =>
            new[] { Archive, Defaults[Kind.Archives], "[=]" }.Any(m => name.StartsWith(m, StringComparison.Ordinal));
        public static IEnumerable<string> Known => _skip;
    }
}
