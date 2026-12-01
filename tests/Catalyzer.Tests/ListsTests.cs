using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Catalyzer.Cabinet;
using Catalyzer.Data;
using ClosedXML.Excel;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>Lists (2.8.0): .md lists, .csv columnar lists with style files, sub-folders as groups, and Excel through the shared sheet component.</summary>
    public class ListsTests : IDisposable
    {
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "lists-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        private string L => Path.Combine(_tmp, "Lists");
        public ListsTests() { Directory.CreateDirectory(Path.Combine(_tmp, "Lists")); }
        public void Dispose() { try { Directory.Delete(_tmp, true); } catch { } }

        [Fact]
        public void ASimpleListKeepsEverythingAroundItsItems()
        {
            var text = "# Shopping\n\nfor Saturday\n\n- [ ] eggs\n  the brown ones\n- [x] milk\n* bread\n\nthanks!\n";
            var s = Lists.ParseSimple(text);
            Assert.Equal(new[] { "eggs", "milk", "bread" }, s.Items.Select(i => i.Text));
            Assert.Equal(new[] { false, true, false }, s.Items.Select(i => i.Done));
            Assert.Equal("the brown ones", s.Items[0].Note);
            var back = Lists.ParseSimple(Lists.ToText(s));
            Assert.Equal(s.Items.Select(i => (i.Text, i.Done, i.Note)), back.Items.Select(i => (i.Text, i.Done, i.Note)));
            Assert.StartsWith("# Shopping\n\nfor Saturday\n", Lists.ToText(s));
            Assert.Contains("thanks!", Lists.ToText(s));
            var p = Lists.NewSimple(L, "Mom's favourite things");
            Lists.EditSimple(p, x => { x.Items.Add(new Lists.Item { Text = "teal" }); x.Items.Add(new Lists.Item { Text = "gardenias" }); });
            Lists.EditSimple(p, x => x.Items[0].Done = true);
            Assert.Equal("# Mom's favourite things\n\n- [x] teal\n- [ ] gardenias\n", File.ReadAllText(p));
        }

        [Theory]
        [InlineData("a,b\r\n1,2\r\n", 1, "2")]
        [InlineData("a,b\n\"x, y\",\"say \"\"hi\"\"\"\n", 1, "say \"hi\"")]
        [InlineData("a,b\n\"two\nlines\",z\n\n", 1, "z")]
        [InlineData("\uFEFFa,b\n1\n", 1, "")]
        public void CsvFollowsTheStandard(string csv, int rows, string lastCell)
        {
            var t = Lists.ParseCsv(csv);
            Assert.Equal(new[] { "a", "b" }, t.Header); Assert.Equal(rows, t.Rows.Count); Assert.Equal(lastCell, t.Rows[^1][1]);
            var again = Lists.ParseCsv(Lists.ToCsv(t));
            Assert.Equal(t.Rows.Select(r => string.Join("|", r)), again.Rows.Select(r => string.Join("|", r)));
        }

        [Fact]
        public void SubFoldersAreGroupsAndMovedStylesFollowTheirCsv()
        {
            Lists.NewSimple(L, "Shopping");
            var movies = Lists.NewColumns(L, "My Movies", new[] { "Title", "Year", "Rating" });
            Lists.WriteStyle(movies, new Lists.Style { Columns = { ["Rating"] = new Lists.ColumnStyle { Type = "number", Width = 8 } } });
            Directory.CreateDirectory(Path.Combine(L, "Media"));
            Directory.CreateDirectory(Path.Combine(L, "⧌ Backups")); File.WriteAllText(Path.Combine(L, "⧌ Backups", "Old.csv"), "x\n");
            var moved = Path.Combine(L, "Media", "My Movies.csv");
            File.Move(movies, moved);                                                 // Aaron drags the CSV into a sub-folder; its style is left behind
            var all = Lists.All(L);
            Assert.Equal(2, all.Count);                                                // the backups folder is never listed
            Assert.Equal("Media", all.Single(i => i.Name == "My Movies").Group);
            Assert.Equal("", all.Single(i => i.Name == "Shopping").Group);
            Assert.Single(Lists.RepairStyles(L));
            Assert.True(File.Exists(Path.Combine(L, "Media", "My Movies.style.json")));
            Assert.Equal("number", Lists.ReadStyle(moved).Columns["Rating"].Type);
            Assert.Empty(Lists.RepairStyles(L));                                       // nothing left to fix
        }

        [Fact]
        public void ACsvOpensAsASheetEditsAndExportsToExcel()
        {
            var p = Lists.NewColumns(L, "My Shows", new[] { "Show", "Seasons", "Cost" });
            Lists.WriteStyle(p, new Lists.Style { Columns = { ["Cost"] = new Lists.ColumnStyle { Type = "money" } } });
            Sheets.AddRow(p, 0, new[] { "Severance", "2", "12.5" });
            Sheets.AddRow(p, 0, new[] { "Dark, the series", "3", "" });
            Sheets.SetCell(p, 0, 1, 1, "3 (done)");
            var s = Sheets.Open(p);
            Assert.Equal(Sheets.Kind.Csv, s.Kind); Assert.Equal(3, s.Tabs[0].Rows.Count);
            Assert.Equal("Dark, the series", s.Tabs[0].Rows[2][0].Text); Assert.Equal("3 (done)", s.Tabs[0].Rows[2][1].Value);
            Sheets.DeleteRow(p, 0, 0);
            Assert.Single(Lists.ReadTable(p).Rows);
            var x = Sheets.ExportXlsx(p, Path.Combine(_tmp, "My Shows.xlsx"));
            using var wb = new XLWorkbook(x);
            var ws = wb.Worksheet(1);
            Assert.Equal("Show", ws.Cell(1, 1).GetString()); Assert.True(ws.Cell(1, 1).Style.Font.Bold);
            Assert.Equal("Dark, the series", ws.Cell(2, 1).GetString());
            Assert.Equal(1, ws.SheetView.SplitRow);
        }

        private string Budget()
        {
            var p = Path.Combine(L, "Finances.xlsx");
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Budget");
            ws.Cell(1, 1).Value = "Item"; ws.Cell(1, 2).Value = "Cost"; ws.Cell(1, 3).Value = "With tax";
            ws.Cell(2, 1).Value = "Rent"; ws.Cell(2, 2).Value = 1000; ws.Cell(2, 3).FormulaA1 = "B2*1.1";
            ws.Cell(3, 1).Value = "Food"; ws.Cell(3, 2).Value = 300; ws.Cell(3, 3).FormulaA1 = "B3*1.1";
            wb.Worksheets.Add("Notes").Cell(1, 1).Value = "hi";
            wb.SaveAs(p);
            return p;
        }

        [Fact]
        public void AnExcelBookKeepsItsFormulasAndIsBackedUpFirst()
        {
            var p = Budget();
            var s = Sheets.Open(p);
            Assert.Equal(Sheets.Kind.Xlsx, s.Kind); Assert.False(s.ReadOnly);
            Assert.Equal(new[] { "Budget", "Notes" }, s.Tabs.Select(t => t.Name));
            Assert.Equal("=B2*1.1", s.Tabs[0].Rows[1][2].Formula);
            Assert.Throws<InvalidOperationException>(() => Sheets.SetCell(p, 0, 0, 2, "5"));     // a formula cell isn't changed here
            Sheets.SetCell(p, 0, 0, 1, "1200");
            Sheets.AddRow(p, 0, new[] { "Gas", "80", "" });                                       // the column's formula carries down
            using (var wb = new XLWorkbook(p))
            {
                var ws = wb.Worksheet("Budget");
                Assert.Equal(1200, ws.Cell(2, 2).GetDouble());
                Assert.True(ws.Cell(4, 3).HasFormula); Assert.Equal("B4*1.1", ws.Cell(4, 3).FormulaA1);
                Assert.Equal("Notes", wb.Worksheet(2).Name);
            }
            Assert.Single(Directory.GetFiles(Path.Combine(L, Marks.ArchiveFolderName), "Finances *.zip"));   // backed up before the first change
            Assert.Empty(Directory.GetFiles(L, "*.part*"));
        }

        [Fact]
        public void AWorkbookWithChartsIsReadOnly()
        {
            var p = Budget();
            using (var z = ZipFile.Open(p, ZipArchiveMode.Update)) z.CreateEntry("xl/charts/chart1.xml");
            var s = Sheets.Open(p);
            Assert.True(s.ReadOnly); Assert.Contains("charts", s.ReadOnlyWhy);
            Assert.Throws<InvalidOperationException>(() => Sheets.AddRow(p, 0, new[] { "x" }));
        }
    }
}
