using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// The File Cabinet's files: one .md per idea and per note, a short YAML header on top (spec: Ideas, the file and the
    /// tags). Plain files in plain folders: Windows search, OneDrive and any app read them without Catalyzer. Writes are
    /// atomic (a temp file, then moved in) and read back before anyone relies on them.
    /// </summary>
    public static class CabinetFiles
    {
        public sealed class Entry
        {
            public string Path = "", Title = "", Category, Status, Source, Task, Id, TitleBy;
            public DateTime Created, Modified;
            public bool IsMd;
            public string Body = "";
            public long Size;
        }

        // ------------------------------------------------------------------ reading

        /// <summary>Every file in the folder (not sub-folders): .md files with their header read, others listed by name.
        /// Newest first. Bodies are read for files up to 64 KB, so search can look inside.</summary>
        public static List<Entry> List(string folder)
        {
            var list = new List<Entry>();
            if (folder == null || !Directory.Exists(folder)) return list;
            foreach (var f in Directory.EnumerateFiles(folder))
            {
                var name = System.IO.Path.GetFileName(f);
                if (name.StartsWith(".") || name.StartsWith("~$") || name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                try { list.Add(Read(f)); } catch (Exception ex) { Log.Write("cabinet " + f + ": " + ex.Message); }
            }
            return list.OrderByDescending(e => e.Created).ThenBy(e => e.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static Entry Read(string path)
        {
            var fi = new FileInfo(path);
            var e = new Entry { Path = path, Title = System.IO.Path.GetFileNameWithoutExtension(path), Modified = fi.LastWriteTime, Created = fi.LastWriteTime, Size = fi.Length, IsMd = path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) };
            bool text = e.IsMd || path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
            if (!text || fi.Length > 64 * 1024) return e;
            var all = File.ReadAllText(path);
            var (head, body) = Split(all);
            e.Body = body.Trim();
            if (head != null)
            {
                if (head.TryGetValue("title", out var t) && t != "") e.Title = t;
                if (head.TryGetValue("created", out var c) && DateTimeOffset.TryParse(c, out var dc)) e.Created = dc.LocalDateTime;
                head.TryGetValue("category", out e.Category);
                head.TryGetValue("status", out e.Status);
                head.TryGetValue("source", out e.Source);
                head.TryGetValue("task", out e.Task);
                head.TryGetValue("id", out e.Id);
                head.TryGetValue("title_by", out e.TitleBy);
            }
            if (!e.IsMd || head == null) { var first = e.Body.Split('\n').FirstOrDefault(l => l.Trim() != "")?.Trim(); if (!string.IsNullOrEmpty(first) && e.Title == "") e.Title = first; }
            return e;
        }

        /// <summary>The YAML front matter as key → value (null when there is none), and the rest.</summary>
        public static (Dictionary<string, string> head, string body) Split(string text)
        {
            text = (text ?? "").Replace("\r\n", "\n");
            if (!text.StartsWith("---\n")) return (null, text);
            int end = text.IndexOf("\n---", 4, StringComparison.Ordinal);
            if (end < 0) return (null, text);
            var head = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in text.Substring(4, end - 4).Split('\n'))
            {
                int i = line.IndexOf(':');
                if (i <= 0) continue;
                var v = line.Substring(i + 1).Trim();
                if (v.Length >= 2 && v.StartsWith("\"") && v.EndsWith("\"")) v = v.Substring(1, v.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
                head[line.Substring(0, i).Trim()] = v;
            }
            int bodyStart = text.IndexOf('\n', end + 4);
            return (head, bodyStart < 0 ? "" : text.Substring(bodyStart + 1));
        }

        // ------------------------------------------------------------------ writing

        /// <summary>A new idea: &lt;title&gt;.md with the spec's header (category unsorted, status raw). Returns its path.</summary>
        public static string NewIdea(string folder, string title, string body, string source = "catalyzer", DateTime? created = null, string task = null, Titles.Named named = null)
        {
            title = OneLine(title);
            if (title == "") throw new ArgumentException("an idea needs a title");
            var when = created ?? DateTime.Now;
            var head = new List<(string, string)>
            {
                ("schema", "1"), ("id", "idea-" + when.ToString("yyyyMMdd-HHmm") + "-" + Slug(title)), ("title", Q(title)),
                ("created", Stamp(when)), ("updated", Stamp(DateTime.Now)), ("category", "unsorted"), ("tags", "[]"),
                ("status", "raw"), ("source", source), ("became", ""),
            };
            if (task != null) head.Add(("task", task));
            if (named?.By != null) head.Add(("title_by", named.By));
            if (named?.Model != null) head.Add(("model", named.Model));
            return Write(folder, title, when, head, body);
        }

        /// <summary>A new note: named from its first line, a light header (id, created, source). Returns its path.</summary>
        public static string NewNote(string folder, string text, string source = "catalyzer", DateTime? created = null, string task = null, Titles.Named named = null)
        {
            text = (text ?? "").Replace("\r\n", "\n").Trim();
            if (text == "") throw new ArgumentException("a note needs some text");
            var first = named?.Title != null ? OneLine(named.Title) : OneLine(text.Split('\n')[0]);
            var when = created ?? DateTime.Now;
            var head = new List<(string, string)> { ("schema", "1"), ("id", "note-" + when.ToString("yyyyMMdd-HHmmss") + "-" + Slug(first)) };
            if (named?.Title != null) head.Add(("title", Q(first)));
            head.Add(("created", Stamp(when))); head.Add(("category", "unsorted")); head.Add(("source", source));   // Notes is the catch-all: unsorted until sorted
            if (task != null) head.Add(("task", task));
            if (named?.By != null) head.Add(("title_by", named.By));
            if (named?.Model != null) head.Add(("model", named.Model));
            return Write(folder, first, when, head, text);
        }

        private static string Write(string folder, string title, DateTime when, List<(string k, string v)> head, string body)
        {
            Directory.CreateDirectory(folder);
            var sb = new StringBuilder("---\n");
            foreach (var (k, v) in head) sb.Append(k).Append(": ").Append(v).Append('\n');
            sb.Append("---\n\n").Append((body ?? "").Replace("\r\n", "\n").Trim()).Append('\n');
            var text = sb.ToString();
            var path = FreePath(folder, title, when);
            var part = path + ".part";
            File.WriteAllText(part, text, new UTF8Encoding(false));
            File.Move(part, path);
            if (File.ReadAllText(path) != text) throw new IOException("wrote " + path + " but it didn't read back the same");
            return path;
        }

        /// <summary>A file name from a title that Windows and OneDrive accept, up to 80 characters. Two ideas may share a
        /// title (Aaron, 2026-12-01): a clash gets its date and time in square brackets, <c>Title [2026-12-01 1114].md</c>,
        /// then a number inside them if even that is taken.</summary>
        public static string FreePath(string folder, string title, DateTime when)
        {
            var name = SafeName(title);
            var p = System.IO.Path.Combine(folder, name + ".md");
            if (!File.Exists(p)) return p;
            p = System.IO.Path.Combine(folder, name + " [" + when.ToString("yyyy-MM-dd HHmm") + "].md");
            for (int i = 2; File.Exists(p); i++) p = System.IO.Path.Combine(folder, name + " [" + when.ToString("yyyy-MM-dd HHmm") + " " + i + "].md");
            return p;
        }

        private static readonly string[] Reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

        public static string SafeName(string title)
        {
            var bad = System.IO.Path.GetInvalidFileNameChars().Concat(new[] { '"', '*', ':', '<', '>', '?', '/', '\\', '|', '#', '%' }).ToHashSet();
            var s = new string(OneLine(title).Select(c => bad.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray());
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            s = s.Trim();
            if (s.Length > 80) s = s.Substring(0, 80).TrimEnd();
            s = s.TrimEnd('.', ' ');
            if (s == "" || Reserved.Contains(s.Split('.')[0].ToUpperInvariant())) s = "Untitled " + s;
            return s.Trim();
        }

        private static string OneLine(string s) => string.Join(" ", (s ?? "").Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        private static string Q(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        private static string Stamp(DateTime d) => new DateTimeOffset(d).ToString("yyyy-MM-ddTHH:mm:sszzz");
        private static string Slug(string s)
        {
            var t = new string((s ?? "").ToLowerInvariant().Select(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' ? c : '-').ToArray());
            while (t.Contains("--")) t = t.Replace("--", "-");
            t = t.Trim('-'); if (t.Length > 30) t = t.Substring(0, 30).Trim('-');
            return t == "" ? "x" : t;
        }

        // ------------------------------------------------------------------ retitle

        /// <summary>Should RETITLE look at this file? Ideas and notes that came from Google Tasks and weren't titled by the
        /// model yet (imports from files keep the titles Aaron gave them).</summary>
        public static bool NeedsTitle(Entry e) => e.IsMd && e.Source == "google-tasks" && e.TitleBy != "ai";

        /// <summary>The text a title should be made from: the body, or the old title when the body is empty (a task typed
        /// into the widget's one box has only a title).</summary>
        public static string TextOf(Entry e)
        {
            if (e.TitleBy == "ai" || e.TitleBy == "auto") return string.IsNullOrWhiteSpace(e.Body) ? e.Title : e.Body;   // already moved in
            if (string.IsNullOrWhiteSpace(e.Body)) return e.Title;
            return e.Body.StartsWith(e.Title, StringComparison.OrdinalIgnoreCase) ? e.Body : e.Title + "\n\n" + e.Body;
        }

        /// <summary>RETITLE one file: the old title moves into the body first when it isn't there (nothing Aaron wrote is
        /// lost), the header gets the new title, <c>title_by</c>, <c>model</c> and <c>updated</c>; the file is rewritten
        /// atomically, read back, then renamed to the new title (a clash gets the date added). The id never changes, so
        /// attachments stay linked. Returns the new path.</summary>
        public static string Retitle(string path, Titles.Named named)
        {
            var e = Read(path);
            var raw = File.ReadAllText(path).Replace("\r\n", "\n");
            if (!raw.StartsWith("---\n")) throw new InvalidDataException("no header: " + path);
            var end = raw.IndexOf("\n---\n", 4, StringComparison.Ordinal);
            if (end < 0) throw new InvalidDataException("header not closed: " + path);
            var lines = raw.Substring(4, end - 4).Split('\n').ToList();
            var body = raw.Substring(end + 5).Trim();
            var keep = TextOf(e);
            if (string.IsNullOrWhiteSpace(body) || keep != body) body = keep;
            void Set(string k, string v)
            {
                var i = lines.FindIndex(l => l.StartsWith(k + ":", StringComparison.Ordinal));
                if (i >= 0) lines[i] = k + ": " + v; else lines.Add(k + ": " + v);
            }
            var title = OneLine(named.Title);
            if (title == "") throw new ArgumentException("no title");
            Set("title", Q(title)); Set("updated", Stamp(DateTime.Now)); Set("title_by", named.By ?? "auto");
            if (named.Model != null) Set("model", named.Model);
            var text = "---\n" + string.Join("\n", lines) + "\n---\n\n" + body + "\n";
            var part = path + ".part";
            File.WriteAllText(part, text, new UTF8Encoding(false));
            File.Move(part, path, true);
            if (File.ReadAllText(path) != text) throw new IOException("retitled " + path + " but it didn't read back the same");
            var folder = System.IO.Path.GetDirectoryName(path);
            var oldName = System.IO.Path.GetFileNameWithoutExtension(path);
            if (string.Equals(oldName, SafeName(title), StringComparison.Ordinal)) return path;
            // only the capitals change: Windows sees the file itself as a clash, so rename it straight (no date added)
            var dest = string.Equals(oldName, SafeName(title), StringComparison.OrdinalIgnoreCase)
                ? System.IO.Path.Combine(folder, SafeName(title) + ".md")
                : FreePath(folder, title, e.Created);
            File.Move(path, dest);
            return dest;
        }

        /// <summary>A new title only: the header's title and <c>updated</c> change, the file is renamed (a clash gets the
        /// date in square brackets); the body, the id and everything else stay exactly as they are.</summary>
        public static string Rename(string path, string title)
        {
            title = OneLine(title);
            if (title == "") throw new ArgumentException("no title");
            var e = Read(path);
            var raw = File.ReadAllText(path).Replace("\r\n", "\n");
            if (!raw.StartsWith("---\n")) throw new InvalidDataException("no header: " + path);
            var end = raw.IndexOf("\n---\n", 4, StringComparison.Ordinal);
            var lines = raw.Substring(4, end - 4).Split('\n').ToList();
            void Set(string k, string v) { var j = lines.FindIndex(l => l.StartsWith(k + ":", StringComparison.Ordinal)); if (j >= 0) lines[j] = k + ": " + v; else lines.Add(k + ": " + v); }
            Set("title", Q(title)); Set("updated", Stamp(DateTime.Now));
            var text = "---\n" + string.Join("\n", lines) + raw.Substring(end);
            var part = path + ".part";
            File.WriteAllText(part, text, new UTF8Encoding(false));
            File.Move(part, path, true);
            if (File.ReadAllText(path) != text) throw new IOException("renamed " + path + " but it didn't read back the same");
            var folder = System.IO.Path.GetDirectoryName(path);
            var oldName = System.IO.Path.GetFileNameWithoutExtension(path);
            if (string.Equals(oldName, SafeName(title), StringComparison.Ordinal)) return path;
            var dest = string.Equals(oldName, SafeName(title), StringComparison.OrdinalIgnoreCase)
                ? System.IO.Path.Combine(folder, SafeName(title) + ".md")
                : FreePath(folder, title, e.Created);
            File.Move(path, dest);
            return dest;
        }

        // ------------------------------------------------------------------ moving between Ideas and Notes

        /// <summary>MOVE TO IDEAS / MOVE TO NOTES (2.7.0): the file, its header and its attachments go together. The id
        /// gets the new kind's prefix (<c>note-</c> ⇄ <c>idea-</c>, the rest kept) and the old one is kept as <c>was:</c>;
        /// an idea gets the idea fields it lacks (tags, status, became); nothing else in the header or the body changes
        /// except the attachment links, which follow the folder <c>⌬ Attachments\&lt;id&gt;\</c> to its new place. Order:
        /// attachments copied and checked, the new file written atomically and read back, and only then the old file and
        /// the old attachments removed. A name clash gets the date in square brackets. Returns the new path.</summary>
        public static string MoveTo(string path, string destFolder, bool asIdea)
        {
            var e = Read(path);
            var raw = File.ReadAllText(path).Replace("\r\n", "\n");
            if (!raw.StartsWith("---\n")) throw new InvalidDataException("no header: " + path);
            var end = raw.IndexOf("\n---\n", 4, StringComparison.Ordinal);
            if (end < 0) throw new InvalidDataException("header not closed: " + path);
            var lines = raw.Substring(4, end - 4).Split('\n').ToList();
            var body = raw.Substring(end + 5);
            string Get(string k) => lines.FirstOrDefault(l => l.StartsWith(k + ":", StringComparison.Ordinal))?.Substring(k.Length + 1).Trim();
            void Set(string k, string v) { var j = lines.FindIndex(l => l.StartsWith(k + ":", StringComparison.Ordinal)); if (j >= 0) lines[j] = k + ": " + v; else lines.Add(k + ": " + v); }
            var oldId = Get("id") ?? "";
            var rest = oldId.StartsWith("idea-") || oldId.StartsWith("note-") ? oldId.Substring(5) : e.Created.ToString("yyyyMMdd-HHmm") + "-" + Slug(e.Title);
            var newId = (asIdea ? "idea-" : "note-") + rest;
            Set("id", newId);
            if (oldId != "" && oldId != newId) Set("was", oldId);
            if (Get("title") == null) Set("title", Q(e.Title));
            if (asIdea) { if (Get("category") == null) Set("category", "unsorted"); if (Get("tags") == null) Set("tags", "[]"); if (Get("status") == null) Set("status", "raw"); if (Get("became") == null) Set("became", ""); }
            Set("updated", Stamp(DateTime.Now));
            var srcFolder = System.IO.Path.GetDirectoryName(path);
            var srcAtt = System.IO.Path.Combine(srcFolder, Marks.AttachmentsFolderName, oldId);
            var dstAtt = System.IO.Path.Combine(destFolder, Marks.AttachmentsFolderName, newId);
            bool hasAtt = oldId != "" && Directory.Exists(srcAtt);
            if (hasAtt)
            {
                if (Directory.Exists(dstAtt)) throw new IOException("attachments are already there: " + dstAtt);
                foreach (var f in Directory.GetFiles(srcAtt, "*", SearchOption.AllDirectories))
                {
                    var to = System.IO.Path.Combine(dstAtt, System.IO.Path.GetRelativePath(srcAtt, f));
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to));
                    File.Copy(f, to + ".part"); File.Move(to + ".part", to);
                    if (new FileInfo(to).Length != new FileInfo(f).Length) throw new IOException("an attachment didn't copy right: " + f);
                }
                var a = Marks.AttachmentsFolderName + "/";
                body = body.Replace(a + oldId + "/", a + newId + "/").Replace(Marks.AttachmentsFolderName + "\\" + oldId + "\\", Marks.AttachmentsFolderName + "\\" + newId + "\\");
            }
            var text = "---\n" + string.Join("\n", lines) + "\n---\n" + body;
            Directory.CreateDirectory(destFolder);
            var dest = FreePath(destFolder, e.Title, e.Created);
            File.WriteAllText(dest + ".part", text, new UTF8Encoding(false));
            File.Move(dest + ".part", dest);
            if (File.ReadAllText(dest) != text) throw new IOException("moved " + path + " but the new file didn't read back the same");
            try { File.SetLastWriteTime(dest, File.GetLastWriteTime(path)); } catch { }
            File.Delete(path);
            if (hasAtt) Directory.Delete(srcAtt, true);
            return dest;
        }

        // ------------------------------------------------------------------ backup

        public sealed class BackupResult { public string Zip; public int Files; public long Bytes; }

        /// <summary>BACK UP: the whole folder (every file, sub-folders like <c>⌬ Attachments</c> included) into one zip in
        /// <c>&lt;folder&gt;\⧌ Backups\&lt;Folder&gt; yyyy-MM-dd HHmm.zip</c>. Skips archives folders (so archives never
        /// nest), dot folders, half-written <c>.part</c> files and desktop.ini. Written as .part, opened again and checked
        /// (same files, same sizes), then renamed. Nothing is moved or deleted: the originals stay where they are.</summary>
        public static BackupResult Backup(string folder, DateTime? when = null)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) throw new DirectoryNotFoundException("the folder isn't there: " + folder);
            var src = new Backups.Source { Kind = "writing", Name = System.IO.Path.GetFileName(folder.TrimEnd('\\', '/')), What = folder, Into = System.IO.Path.Combine(folder, Marks.ArchiveFolderName), Base = System.IO.Path.GetFileName(folder.TrimEnd('\\', '/')) };
            var o = Backups.Zip(src, when ?? DateTime.Now);
            return new BackupResult { Zip = o.Zip, Files = o.Files, Bytes = o.Bytes };
        }
    }
}
