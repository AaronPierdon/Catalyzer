using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using ClosedXML.Excel;
using Catalyzer.Cabinet;

namespace Catalyzer.Data
{
    /// <summary>
    /// Column data for every module (2.8.0): one model for a CSV (with its style file) and an Excel workbook (.xlsx, an
    /// open ISO standard, read and written with ClosedXML). The File Cabinet's columnar lists use it today; anything
    /// else that needs to show or edit a table (dev feedback, The Lab) uses the same thing.
    /// Excel files: formulas are kept (Catalyzer never edits a formula cell; Excel recalculates when it opens the file),
    /// a checked backup is made before the first change of a session, and a workbook with parts ClosedXML can't keep
    /// (charts, pivot tables, pictures, macros…) is shown read-only so nothing is ever lost: open it in Excel to edit.
    /// </summary>
    public static class Sheets
    {
        public enum Kind { Csv, Xlsx }

        public sealed class Cell
        {
            public string Text = "", Value = "", Formula, Format, Fill, Color, Align;
            public bool Bold;
        }

        public sealed class Tab
        {
            public string Name = "";
            /// <summary>Row 0 is the header.</summary>
            public List<List<Cell>> Rows = new List<List<Cell>>();
            public List<double?> Widths = new List<double?>();
            public int Columns => Rows.Count == 0 ? 0 : Rows.Max(r => r.Count);
        }

        public sealed class Sheet
        {
            public string Path = ""; public Kind Kind; public List<Tab> Tabs = new List<Tab>();
            public bool ReadOnly; public string ReadOnlyWhy;
        }

        // ------------------------------------------------------------------ opening

        public static Sheet Open(string path, int maxRows = 5000)
        {
            if (path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) return OpenXlsx(path, maxRows);
            var t = Lists.ReadTable(path); var st = Lists.ReadStyle(path);
            var tab = new Tab { Name = System.IO.Path.GetFileNameWithoutExtension(path) };
            var header = t.Header.Select(h => new Cell { Text = h, Value = h, Bold = st.HeaderBold, Fill = st.HeaderFill, Color = st.HeaderColor }).ToList();
            tab.Rows.Add(header);
            foreach (var r in t.Rows.Take(maxRows))
                tab.Rows.Add(r.Select((v, i) =>
                {
                    var cs = i < t.Header.Count && st.Columns.TryGetValue(t.Header[i], out var c) ? c : null;
                    return new Cell { Text = Display(v, cs), Value = v, Format = cs?.Format, Align = cs?.Align ?? (IsNumber(v) ? "right" : null), Bold = cs?.Bold ?? false, Fill = cs?.Fill, Color = cs?.Color };
                }).ToList());
            foreach (var h in t.Header) tab.Widths.Add(st.Columns.TryGetValue(h, out var c) ? c.Width : null);
            return new Sheet { Path = path, Kind = Kind.Csv, Tabs = { tab } };
        }

        private static bool IsNumber(string v) => double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out _);

        private static string Display(string v, Lists.ColumnStyle cs)
        {
            if (cs == null || string.IsNullOrEmpty(v)) return v;
            if (!double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out var d)) return v;
            return cs.Type switch
            {
                "money" => d.ToString("C2", CultureInfo.CurrentCulture),
                "percent" => (d * 100).ToString("0.##", CultureInfo.CurrentCulture) + " %",
                "number" => d.ToString("#,##0.##", CultureInfo.CurrentCulture),
                _ => v,
            };
        }

        /// <summary>Workbook parts ClosedXML would drop on save: if any, Catalyzer shows the file read-only.</summary>
        public static List<string> Unsupported(string xlsx)
        {
            var found = new List<string>();
            using var z = ZipFile.OpenRead(xlsx);
            var names = z.Entries.Select(e => e.FullName.ToLowerInvariant()).ToList();
            void Check(string prefix, string what) { if (names.Any(n => n.StartsWith(prefix))) found.Add(what); }
            Check("xl/charts/", "charts"); Check("xl/pivottables/", "pivot tables"); Check("xl/pivotcache", "pivot tables");
            Check("xl/media/", "pictures"); Check("xl/drawings/", "drawings"); Check("xl/slicers/", "slicers"); Check("xl/externallinks/", "links to other workbooks");
            if (names.Any(n => n.EndsWith("vbaproject.bin"))) found.Add("macros");
            Check("xl/threadedcomments/", "threaded comments");
            return found.Distinct().ToList();
        }

        private static Sheet OpenXlsx(string path, int maxRows)
        {
            var sheet = new Sheet { Path = path, Kind = Kind.Xlsx };
            var missing = Unsupported(path);
            if (missing.Count > 0) { sheet.ReadOnly = true; sheet.ReadOnlyWhy = "it has " + string.Join(", ", missing) + ", which Catalyzer can't keep when saving: open it in Excel to edit"; }
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var wb = new XLWorkbook(fs);
            foreach (var ws in wb.Worksheets)
            {
                var tab = new Tab { Name = ws.Name };
                var used = ws.RangeUsed();
                if (used != null)
                {
                    int r0 = used.FirstRow().RowNumber(), r1 = Math.Min(used.LastRow().RowNumber(), r0 + maxRows), c0 = used.FirstColumn().ColumnNumber(), c1 = used.LastColumn().ColumnNumber();
                    for (int c = c0; c <= c1; c++) tab.Widths.Add(ws.Column(c).Width);
                    for (int r = r0; r <= r1; r++)
                    {
                        var row = new List<Cell>();
                        for (int c = c0; c <= c1; c++)
                        {
                            var x = ws.Cell(r, c);
                            string text; try { text = x.GetFormattedString(); } catch { text = x.CachedValue.ToString(CultureInfo.CurrentCulture); }
                            row.Add(new Cell
                            {
                                Text = text, Value = Raw(x), Formula = x.HasFormula ? "=" + x.FormulaA1 : null, Format = x.Style.NumberFormat.Format,
                                Bold = x.Style.Font.Bold, Fill = Hex(x.Style.Fill.BackgroundColor), Color = Hex(x.Style.Font.FontColor),
                                Align = x.Style.Alignment.Horizontal == XLAlignmentHorizontalValues.Right ? "right" : x.Style.Alignment.Horizontal == XLAlignmentHorizontalValues.Center ? "center" : null,
                            });
                        }
                        tab.Rows.Add(row);
                    }
                }
                sheet.Tabs.Add(tab);
            }
            return sheet;
        }

        private static string Raw(IXLCell x)
        {
            var v = x.HasFormula ? x.CachedValue : x.Value;
            if (v.IsBlank) return "";
            if (v.IsNumber) return v.GetNumber().ToString("R", CultureInfo.InvariantCulture);
            if (v.IsDateTime) return v.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture).Replace(" 00:00:00", "");
            if (v.IsBoolean) return v.GetBoolean() ? "TRUE" : "FALSE";
            return v.ToString(CultureInfo.InvariantCulture);
        }

        private static string Hex(XLColor c)
        {
            try { if (c == null || c.ColorType != XLColorType.Color) return null; var k = c.Color; return k.A == 0 ? null : $"#{k.R:X2}{k.G:X2}{k.B:X2}"; }
            catch { return null; }
        }

        // ------------------------------------------------------------------ editing (rows are data rows: 0 = the first under the header)

        public static void SetCell(string path, int tab, int row, int col, string text)
        {
            if (Csv(path)) { Lists.EditTable(path, t => { while (t.Rows[row].Count <= col) t.Rows[row].Add(""); t.Rows[row][col] = text ?? ""; }); return; }
            EditXlsx(path, ws =>
            {
                var (r0, c0) = Origin(ws);
                var x = ws.Cell(r0 + 1 + row, c0 + col);
                if (x.HasFormula) throw new InvalidOperationException("that cell is a formula: change it in Excel");
                Put(x, text);
            }, tab);
        }

        public static void AddRow(string path, int tab, IList<string> values)
        {
            if (Csv(path)) { Lists.EditTable(path, t => t.Rows.Add(values.Select(v => v ?? "").Concat(Enumerable.Repeat("", Math.Max(0, t.Header.Count - values.Count))).ToList())); return; }
            EditXlsx(path, ws =>
            {
                var (r0, c0) = Origin(ws);
                int last = ws.RangeUsed()?.LastRow().RowNumber() ?? r0;
                for (int i = 0; i < values.Count; i++)
                {
                    var above = ws.Cell(last, c0 + i);
                    var x = ws.Cell(last + 1, c0 + i);
                    if (above.HasFormula && string.IsNullOrEmpty(values[i])) { x.FormulaR1C1 = above.FormulaR1C1; }   // carry the column's formula down
                    else Put(x, values[i]);
                    x.Style = above.Style;
                }
            }, tab);
        }

        public static void DeleteRow(string path, int tab, int row)
        {
            if (Csv(path)) { Lists.EditTable(path, t => t.Rows.RemoveAt(row)); return; }
            EditXlsx(path, ws => { var (r0, _) = Origin(ws); ws.Row(r0 + 1 + row).Delete(); }, tab);
        }

        private static bool Csv(string path) => path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);

        private static (int r0, int c0) Origin(IXLWorksheet ws) { var u = ws.RangeUsed(); return u == null ? (1, 1) : (u.FirstRow().RowNumber(), u.FirstColumn().ColumnNumber()); }

        private static void Put(IXLCell x, string text)
        {
            text ??= "";
            if (text == "") x.Clear(XLClearOptions.Contents);
            else if (double.TryParse(text, NumberStyles.Any, CultureInfo.CurrentCulture, out var d)) x.Value = d;
            else if (DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out var dt) && text.Any(char.IsDigit) && (text.Contains('-') || text.Contains('/'))) x.Value = dt;
            else x.Value = text;
        }

        private static readonly HashSet<string> BackedUp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Change a workbook safely: refuse if it has parts that would be lost; a checked backup before the first
        /// change of a session; saved to .part, opened again, then swapped in. Excel recalculates when it opens it.</summary>
        private static void EditXlsx(string path, Action<IXLWorksheet> edit, int tab)
        {
            var missing = Unsupported(path);
            if (missing.Count > 0) throw new InvalidOperationException("it has " + string.Join(", ", missing) + ": open it in Excel to edit");
            if (BackedUp.Add(path))
            {
                var dir = System.IO.Path.GetDirectoryName(path);
                Backups.Zip(new Backups.Source { Kind = "sheet", Name = System.IO.Path.GetFileName(path), What = path, IsFile = true, Into = System.IO.Path.Combine(dir, Marks.ArchiveFolderName), Base = System.IO.Path.GetFileNameWithoutExtension(path) }, DateTime.Now);
            }
            var part = path + ".part.xlsx";
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var wb = new XLWorkbook(fs))
                {
                    edit(wb.Worksheet(tab + 1));
                    wb.FullCalculationOnLoad = true;     // Excel recalculates every formula when it opens the file
                    wb.SaveAs(part);
                }
                using (var check = new XLWorkbook(part)) { if (check.Worksheets.Count == 0) throw new IOException("the saved workbook didn't open again"); }
                File.Move(part, path, true);
            }
            catch (IOException ex) when (ex.HResult == unchecked((int)0x80070020)) { try { File.Delete(part); } catch { } throw new IOException("it's open in Excel: close it there first"); }
            catch { try { File.Delete(part); } catch { } throw; }
        }

        // ------------------------------------------------------------------ to Excel

        /// <summary>A columnar list as a real .xlsx with its style: bold header, frozen header row, widths, number formats,
        /// colours; numbers and dates written as numbers so Excel can calculate with them.</summary>
        public static string ExportXlsx(string csv, string xlsx)
        {
            var t = Lists.ReadTable(csv); var st = Lists.ReadStyle(csv);
            using var wb = new XLWorkbook();
            var name = new string(System.IO.Path.GetFileNameWithoutExtension(csv).Where(c => "[]:*?/\\\\".IndexOf(c) < 0).ToArray());
            var ws = wb.Worksheets.Add(name.Length > 31 ? name.Substring(0, 31) : name.Length == 0 ? "List" : name);
            for (int c = 0; c < t.Header.Count; c++)
            {
                var h = ws.Cell(1, c + 1); h.Value = t.Header[c]; h.Style.Font.Bold = st.HeaderBold;
                if (st.HeaderFill != null) h.Style.Fill.BackgroundColor = XLColor.FromHtml(st.HeaderFill);
                if (st.HeaderColor != null) h.Style.Font.FontColor = XLColor.FromHtml(st.HeaderColor);
            }
            for (int r = 0; r < t.Rows.Count; r++)
                for (int c = 0; c < t.Header.Count; c++)
                {
                    var v = c < t.Rows[r].Count ? t.Rows[r][c] : "";
                    var x = ws.Cell(r + 2, c + 1);
                    st.Columns.TryGetValue(t.Header[c], out var cs);
                    if (v == "") continue;
                    if (double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) && cs?.Type != "text") x.Value = d;
                    else if (cs?.Type == "date" && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) x.Value = dt;
                    else x.Value = v;
                    if (cs != null)
                    {
                        if (cs.Format != null) x.Style.NumberFormat.Format = cs.Format;
                        else if (cs.Type == "money") x.Style.NumberFormat.Format = "$#,##0.00";
                        else if (cs.Type == "percent") x.Style.NumberFormat.Format = "0.0%";
                        else if (cs.Type == "date") x.Style.NumberFormat.Format = "yyyy-mm-dd";
                        if (cs.Bold == true) x.Style.Font.Bold = true;
                        if (cs.Fill != null) x.Style.Fill.BackgroundColor = XLColor.FromHtml(cs.Fill);
                        if (cs.Color != null) x.Style.Font.FontColor = XLColor.FromHtml(cs.Color);
                        if (cs.Align == "right") x.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                        else if (cs.Align == "center") x.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        if (cs.Wrap == true) x.Style.Alignment.WrapText = true;
                    }
                }
            for (int c = 0; c < t.Header.Count; c++)
                if (st.Columns.TryGetValue(t.Header[c], out var cs) && cs.Width is double w) ws.Column(c + 1).Width = w; else ws.Column(c + 1).AdjustToContents(1, Math.Min(t.Rows.Count + 1, 500), 8, 60);
            if (st.FreezeHeader) ws.SheetView.FreezeRows(1);
            if (t.Rows.Count > 0 && t.Header.Count > 0) ws.Range(1, 1, t.Rows.Count + 1, t.Header.Count).SetAutoFilter();
            var part = xlsx + ".part.xlsx";
            wb.SaveAs(part);
            using (var check = new XLWorkbook(part)) { if (check.Worksheet(1).LastRowUsed()?.RowNumber() != Math.Max(1, t.Rows.Count + 1)) throw new IOException("the exported workbook didn't check out"); }
            File.Move(part, xlsx, true);
            return xlsx;
        }
    }
}
