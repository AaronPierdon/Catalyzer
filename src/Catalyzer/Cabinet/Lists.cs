using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// Lists (2.8.0): plain files in the Lists folder and any sub-folders Aaron makes (a sub-folder is a group; marked,
    /// <c>_</c> and <c>.</c> folders are skipped). Two shapes:
    /// <list type="bullet">
    /// <item><b>List</b>: <c>Shopping.md</c>, checkbox lines (<c>- [ ] eggs</c>, <c>- [x] milk</c>); lines indented under an
    /// item are its note. Anything else in the file (a title, text) is kept as it is.</item>
    /// <item><b>Columnar list</b>: <c>My Movies.csv</c> (RFC 4180, UTF-8 with a BOM so Excel reads it right) and, optionally,
    /// <c>My Movies.style.json</c> beside it (column widths, types, number formats, alignment, colours, keyed by the
    /// column's header so a reordered column keeps its look). Excel files (.xlsx) show here too, through the shared sheet
    /// component (<see cref="Data.Sheets"/>).</item>
    /// </list>
    /// There's no separate index to break: the files are the index, scanned fresh (cheaply) every time. A style file left
    /// behind when its CSV was moved is found and moved after it (<see cref="RepairStyles"/>). Every write reads the file
    /// fresh, changes it, writes it atomically and reads it back, so two devices never work from a stale copy.
    /// </summary>
    public static class Lists
    {
        public enum Shape { Simple, Columns, Excel }
        public sealed class Info { public string Path = "", Name = "", Group = ""; public Shape Shape; public int Count; public DateTime Modified; }

        public const string StyleExt = ".style.json";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false), Utf8Bom = new UTF8Encoding(true);

        private static bool SkipFile(string n) => n.StartsWith(".") || n.StartsWith("~$") || n.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || n.EndsWith(StyleExt, StringComparison.OrdinalIgnoreCase);

        /// <summary>Every list in the folder and its sub-folders (up to 6 deep), newest first; <c>Group</c> is the
        /// sub-folder it's in ("" at the top).</summary>
        public static List<Info> All(string folder, int maxDepth = 6)
        {
            var list = new List<Info>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return list;
            void Walk(string dir, string group, int depth)
            {
                foreach (var f in Directory.GetFiles(dir))
                {
                    var n = Path.GetFileName(f);
                    if (SkipFile(n)) continue;
                    var info = new Info { Path = f, Group = group, Name = Path.GetFileNameWithoutExtension(n), Modified = File.GetLastWriteTime(f) };
                    try
                    {
                        if (n.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) { info.Shape = Shape.Simple; info.Count = ReadSimple(f).Items.Count(i => !i.Done); }
                        else if (n.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) { info.Shape = Shape.Columns; info.Count = ReadTable(f).Rows.Count; }
                        else if (n.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) { info.Shape = Shape.Excel; info.Count = -1; }
                        else continue;
                    }
                    catch (Exception ex) { Log.Write("lists: " + n + ": " + ex.Message); continue; }
                    list.Add(info);
                }
                if (depth >= maxDepth) return;
                foreach (var d in Directory.GetDirectories(dir))
                {
                    var n = Path.GetFileName(d);
                    if (Marks.Skip(n)) continue;
                    Walk(d, group == "" ? n : group + "\\" + n, depth + 1);
                }
            }
            Walk(folder, "", 0);
            return list.OrderBy(i => i.Group, StringComparer.OrdinalIgnoreCase).ThenByDescending(i => i.Modified).ToList();
        }

        /// <summary>A style file whose CSV isn't beside it any more (the CSV was moved or renamed by hand) is moved next to
        /// the CSV of the same name, if exactly one such CSV without a style file exists. Returns what was moved.</summary>
        public static List<string> RepairStyles(string folder)
        {
            var moved = new List<string>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return moved;
            var all = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Where(f => !Path.GetRelativePath(folder, Path.GetDirectoryName(f)).Split(Path.DirectorySeparatorChar).Any(p => p != "." && p != "" && Marks.Skip(p))).ToList();
            var csvs = all.Where(f => f.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var st in all.Where(f => f.EndsWith(StyleExt, StringComparison.OrdinalIgnoreCase)))
            {
                var name = Path.GetFileName(st).Substring(0, Path.GetFileName(st).Length - StyleExt.Length);
                if (File.Exists(Path.Combine(Path.GetDirectoryName(st), name + ".csv"))) continue;      // still with its CSV
                var homes = csvs.Where(c => string.Equals(Path.GetFileNameWithoutExtension(c), name, StringComparison.OrdinalIgnoreCase) && !File.Exists(StylePath(c))).ToList();
                if (homes.Count != 1) continue;
                var to = StylePath(homes[0]);
                File.Move(st, to);
                moved.Add(Path.GetRelativePath(folder, st) + " → " + Path.GetRelativePath(folder, to));
            }
            return moved;
        }

        // ------------------------------------------------------------------ simple lists (.md)

        public sealed class Item { public bool Done; public string Text = ""; public string Note = ""; }
        public sealed class Simple { public List<string> Before = new List<string>(); public List<Item> Items = new List<Item>(); public List<string> After = new List<string>(); }

        public static Simple ParseSimple(string text)
        {
            var s = new Simple();
            var lines = (text ?? "").Replace("\r\n", "\n").Split('\n').ToList();
            while (lines.Count > 0 && lines[^1] == "") lines.RemoveAt(lines.Count - 1);
            int i = 0;
            for (; i < lines.Count && !IsItem(lines[i]); i++) s.Before.Add(lines[i]);
            for (; i < lines.Count; i++)
            {
                var l = lines[i];
                if (IsItem(l)) { var t = l.TrimStart().Substring(2); bool done = false; if (t.StartsWith("[ ] ")) t = t.Substring(4); else if (t.StartsWith("[x] ") || t.StartsWith("[X] ")) { done = true; t = t.Substring(4); } s.Items.Add(new Item { Done = done, Text = t.Trim() }); }
                else if (s.Items.Count > 0 && (l.StartsWith("  ") || l.StartsWith("\t")) && l.Trim() != "") s.Items[^1].Note += (s.Items[^1].Note == "" ? "" : "\n") + l.Trim();
                else if (l.Trim() == "" && i + 1 < lines.Count && IsItem(lines[i + 1])) continue;
                else { for (; i < lines.Count; i++) s.After.Add(lines[i]); }
            }
            return s;
        }

        private static bool IsItem(string l) { var t = l.TrimStart(); return l.Length - t.Length < 2 && (t.StartsWith("- ") || t.StartsWith("* ")); }

        public static string ToText(Simple s)
        {
            var sb = new StringBuilder();
            foreach (var l in s.Before) sb.Append(l).Append('\n');
            if (s.Before.Count > 0 && s.Before[^1].Trim() != "" && s.Items.Count > 0) sb.Append('\n');   // a blank line between the title and the items
            foreach (var it in s.Items)
            {
                sb.Append("- [").Append(it.Done ? 'x' : ' ').Append("] ").Append(OneLine(it.Text)).Append('\n');
                foreach (var n in (it.Note ?? "").Split('\n').Where(n => n.Trim() != "")) sb.Append("  ").Append(n.Trim()).Append('\n');
            }
            if (s.After.Count > 0) { sb.Append('\n'); foreach (var l in s.After) sb.Append(l).Append('\n'); }
            return sb.ToString();
        }

        public static Simple ReadSimple(string path) => ParseSimple(File.ReadAllText(path));

        /// <summary>Change a simple list: read fresh, edit, write atomically, read back.</summary>
        public static Simple EditSimple(string path, Action<Simple> edit)
        {
            var s = File.Exists(path) ? ReadSimple(path) : new Simple();
            edit(s);
            WriteChecked(path, ToText(s), Utf8);
            return s;
        }

        public static string NewSimple(string folder, string name)
        {
            var p = FreeName(folder, name, ".md");
            WriteChecked(p, "# " + OneLine(name) + "\n\n", Utf8);
            return p;
        }

        // ------------------------------------------------------------------ column lists (.csv)

        public sealed class Table { public List<string> Header = new List<string>(); public List<List<string>> Rows = new List<List<string>>(); }

        /// <summary>RFC 4180: commas, quotes ("" inside quotes), and line breaks inside quoted fields.</summary>
        public static Table ParseCsv(string text)
        {
            text = (text ?? "").TrimStart('﻿');
            var rows = new List<List<string>>(); var row = new List<string>(); var cell = new StringBuilder();
            bool q = false, any = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (q)
                {
                    if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else q = false; }
                    else cell.Append(c);
                    continue;
                }
                if (c == '"' && cell.Length == 0) { q = true; any = true; }
                else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); any = true; }
                else if (c == '\r') { }
                else if (c == '\n') { row.Add(cell.ToString()); cell.Clear(); rows.Add(row); row = new List<string>(); any = false; }
                else { cell.Append(c); any = true; }
            }
            if (any || cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
            var t = new Table();
            if (rows.Count == 0) return t;
            t.Header = rows[0];
            foreach (var r in rows.Skip(1))
            {
                if (r.Count == 1 && r[0] == "") continue;                     // a blank line
                while (r.Count < t.Header.Count) r.Add("");
                t.Rows.Add(r);
            }
            return t;
        }

        public static string ToCsv(Table t)
        {
            var sb = new StringBuilder();
            void Row(IEnumerable<string> cells) { sb.Append(string.Join(",", cells.Select(Field))).Append("\r\n"); }
            Row(t.Header);
            foreach (var r in t.Rows) Row(r.Concat(Enumerable.Repeat("", Math.Max(0, t.Header.Count - r.Count))).Take(Math.Max(t.Header.Count, r.Count)));
            return sb.ToString();
        }

        private static string Field(string s)
        {
            s ??= "";
            return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 || s != s.Trim() ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        public static Table ReadTable(string path) => ParseCsv(File.ReadAllText(path));

        public static Table EditTable(string path, Action<Table> edit)
        {
            var t = File.Exists(path) ? ReadTable(path) : new Table();
            edit(t);
            WriteChecked(path, ToCsv(t), Utf8Bom);
            return t;
        }

        public static string NewColumns(string folder, string name, IEnumerable<string> columns)
        {
            var cols = columns.Select(c => OneLine(c)).Where(c => c != "").ToList();
            if (cols.Count == 0) cols.Add("Name");
            var p = FreeName(folder, name, ".csv");
            WriteChecked(p, ToCsv(new Table { Header = cols }), Utf8Bom);
            return p;
        }

        // ------------------------------------------------------------------ the style file

        public sealed class ColumnStyle
        {
            public double? Width { get; set; }
            /// <summary>text, number, money, percent, date, bool.</summary>
            public string Type { get; set; }
            /// <summary>An Excel number format, e.g. <c>#,##0.00</c> or <c>yyyy-mm-dd</c>.</summary>
            public string Format { get; set; }
            public string Align { get; set; }
            public string Color { get; set; }
            public string Fill { get; set; }
            public bool? Bold { get; set; }
            public bool? Wrap { get; set; }
            /// <summary>From an Excel import: the column's formula (first data row), for the record; the CSV holds values.</summary>
            public string Formula { get; set; }
        }

        public sealed class Style
        {
            public int Schema { get; set; } = 1;
            public Dictionary<string, ColumnStyle> Columns { get; set; } = new Dictionary<string, ColumnStyle>();
            public bool HeaderBold { get; set; } = true;
            public string HeaderFill { get; set; }
            public string HeaderColor { get; set; }
            public bool FreezeHeader { get; set; } = true;
            public int Formulas { get; set; }
        }

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

        public static string StylePath(string csv) => Path.Combine(Path.GetDirectoryName(csv), Path.GetFileNameWithoutExtension(csv) + StyleExt);
        public static Style ReadStyle(string csv)
        {
            var p = StylePath(csv);
            try { return File.Exists(p) ? JsonSerializer.Deserialize<Style>(File.ReadAllText(p), Json) ?? new Style() : new Style(); }
            catch { return new Style(); }
        }
        public static void WriteStyle(string csv, Style s) => WriteChecked(StylePath(csv), JsonSerializer.Serialize(s, Json), Utf8);

        // ------------------------------------------------------------------ plumbing

        private static string OneLine(string s) => string.Join(" ", (s ?? "").Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Trim();

        public static string FreeName(string folder, string name, string ext)
        {
            Directory.CreateDirectory(folder);
            var safe = CabinetFiles.SafeName(name);
            var p = Path.Combine(folder, safe + ext);
            for (int i = 2; File.Exists(p); i++) p = Path.Combine(folder, safe + " " + i + ext);
            return p;
        }

        private static void WriteChecked(string path, string text, Encoding enc)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var part = path + ".part";
            File.WriteAllText(part, text, enc);
            File.Move(part, path, true);
            var back = File.ReadAllText(path);
            if (back.TrimStart('﻿') != text) throw new IOException("wrote " + path + " but it didn't read back the same");
        }
    }
}
