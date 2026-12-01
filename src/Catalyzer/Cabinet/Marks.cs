using System;
using System.Collections.Generic;
using System.Linq;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// Folder marks (2.2.0): a short tag in square brackets at the start of a folder's name that says what the folder is.
    /// <c>[+]</c> = a drawer (Aaron's word: a cabinet's drawers never move; the folders and things inside them do:
    /// <c>[+] Me</c>, <c>Music\Bitwig\[+] Unsorted</c>); <c>[=]</c> = archives (settled copies: <c>Ideas\[=] Archives</c>).
    /// <c>_Name</c> is dev, temp, coding and app stuff. All sort above letters in Explorer. Marked folders, and folders
    /// starting with <c>_</c> or <c>.</c>, are never projects, categories or entries. Aaron picks the marks in Settings; a mark he used
    /// before keeps being skipped, so renaming never makes old folders show up as projects.
    /// </summary>
    public static class Marks
    {
        public const string DefaultInbox = "[+]", DefaultArchive = "[=]";
        public static string Inbox { get; private set; } = DefaultInbox;
        public static string Archive { get; private set; } = DefaultArchive;
        private static HashSet<string> _skip = new HashSet<string>(StringComparer.Ordinal) { DefaultInbox, DefaultArchive };

        public static void Set(string inbox, string archive, IEnumerable<string> older = null)
        {
            Inbox = Valid(inbox) ? inbox : DefaultInbox;
            Archive = Valid(archive) ? archive : DefaultArchive;
            _skip = new HashSet<string>(new[] { DefaultInbox, DefaultArchive, Inbox, Archive }.Concat((older ?? Enumerable.Empty<string>()).Where(Valid)), StringComparer.Ordinal);
        }

        /// <summary>A mark: 1–6 characters, no characters Windows refuses in names, no spaces, not ending in a dot.</summary>
        public static bool Valid(string m) =>
            !string.IsNullOrEmpty(m) && m.Length <= 6 && m.IndexOfAny("<>:\"/\\|?* \t".ToCharArray()) < 0 && !m.EndsWith(".");

        /// <summary>Never a project, a category or an entry.</summary>
        public static bool Skip(string name) =>
            string.IsNullOrEmpty(name) || name.StartsWith("_") || name.StartsWith(".") || _skip.Any(m => name.StartsWith(m, StringComparison.Ordinal));

        public static string ArchiveFolderName => Archive + " Archives";
        public static IEnumerable<string> Known => _skip;
    }
}
