using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Catalyzer.Data
{
    /// <summary>
    /// The shared table view (2.8.0) for any <see cref="Sheets.Sheet"/> tab, in the Nexus look: a header row, rows with
    /// thin lines, the sheet's own fills, colours, bold and alignment where it has them, our own theme everywhere else.
    /// It only draws; the host decides what a click on a cell or the ✕ on a row does, so every module can use it.
    /// </summary>
    public static class SheetView
    {
        public static FrameworkElement Build(Sheets.Tab tab, Action<int, int> onCell = null, Action<int> onDeleteRow = null, string filter = null, int maxRows = 600)
        {
            var cols = tab.Columns;
            var g = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            for (int c = 0; c < cols; c++)
            {
                double w = c < tab.Widths.Count && tab.Widths[c] is double ew ? Math.Clamp(ew * 7.5 + 12, 60, 420) : 160;
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            }
            if (onDeleteRow != null) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            int shownRow = 0;
            for (int r = 0; r < tab.Rows.Count && shownRow <= maxRows; r++)
            {
                var row = tab.Rows[r];
                if (r > 0 && !string.IsNullOrEmpty(filter) && !row.Any(x => (x.Text ?? "").Contains(filter, StringComparison.OrdinalIgnoreCase))) continue;
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                int gr = g.RowDefinitions.Count - 1, dataRow = r - 1;
                for (int c = 0; c < cols; c++)
                {
                    var cell = c < row.Count ? row[c] : new Sheets.Cell();
                    var b = new Border { Padding = new Thickness(8, 5, 8, 5), Background = Brushes.Transparent, Cursor = r > 0 && onCell != null ? Cursors.Hand : Cursors.Arrow };
                    if (cell.Fill != null && TryColor(cell.Fill, out var fill)) b.Background = new SolidColorBrush(Color.FromArgb(r == 0 ? (byte)90 : (byte)60, fill.R, fill.G, fill.B));
                    var t = Cz.Text(string.IsNullOrEmpty(cell.Text) ? "" : cell.Text, r == 0 ? 11.5 : 12.5, r == 0 ? "CzTextBrush" : "CzTextBrush", r == 0 ? "CzFontMono" : "CzFontUi", r == 0 || cell.Bold ? FontWeights.SemiBold : (FontWeight?)null);
                    t.TextTrimming = TextTrimming.CharacterEllipsis;
                    if (r == 0) t.Text = t.Text.ToUpperInvariant();
                    if (cell.Color != null && TryColor(cell.Color, out var fg) && (fg.R + fg.G + fg.B) > 180) t.Foreground = new SolidColorBrush(fg);   // keep dark sheet text readable on our dark glass
                    if (cell.Formula != null) { t.SetResourceReference(TextBlock.ForegroundProperty, "CzAccentBrush"); b.ToolTip = cell.Formula; }
                    t.TextAlignment = cell.Align == "right" ? TextAlignment.Right : cell.Align == "center" ? TextAlignment.Center : TextAlignment.Left;
                    b.Child = t;
                    if (r > 0 && onCell != null) { int cc = c; b.MouseLeftButtonUp += (s, e) => onCell(dataRow, cc); }
                    Grid.SetRow(b, gr); Grid.SetColumn(b, c); g.Children.Add(b);
                }
                if (onDeleteRow != null && r > 0)
                {
                    var x = Cz.Mono("✕", 11, "CzTextFaintBrush"); x.Cursor = Cursors.Hand; x.VerticalAlignment = VerticalAlignment.Center; x.HorizontalAlignment = HorizontalAlignment.Center; x.ToolTip = "REMOVE THIS ROW";
                    x.MouseLeftButtonUp += (s, e) => onDeleteRow(dataRow);
                    Grid.SetRow(x, gr); Grid.SetColumn(x, cols); g.Children.Add(x);
                }
                var line = new Rectangle { Height = r == 0 ? 1.5 : 1, VerticalAlignment = VerticalAlignment.Bottom, Opacity = r == 0 ? 0.9 : 0.4 };
                line.SetResourceReference(Shape.FillProperty, r == 0 ? "CzAccentBrush" : "CzLineBrush");
                Grid.SetRow(line, gr); Grid.SetColumnSpan(line, Math.Max(1, g.ColumnDefinitions.Count)); g.Children.Add(line);
                if (r > 0) shownRow++;
            }
            return new ScrollViewer { Content = g, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        }

        private static bool TryColor(string hex, out Color c)
        {
            c = default;
            try { c = (Color)ColorConverter.ConvertFromString(hex); return true; } catch { return false; }
        }
    }
}
