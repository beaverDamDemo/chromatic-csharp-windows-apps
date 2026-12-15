using System.Data;
using System.Globalization;
using System.IO;
using Reglet;

namespace ChromaticTables;

public enum SaveFormat { Csv, Xlsx, Ods }

/// <summary>Writes every sheet, as currently edited, to a new .xlsx or .ods workbook of values.</summary>
public static class WorkbookExport
{
    /// <summary>The format for a file name's extension, or null for an extension the app cannot save.</summary>
    public static SaveFormat? FormatFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".csv" => SaveFormat.Csv,
        ".xlsx" => SaveFormat.Xlsx,
        ".ods" => SaveFormat.Ods,
        _ => null
    };

    /// <summary>Writes the cell values only.</summary>
    public static Task WriteAsync(IReadOnlyList<SheetData> sheets, Stream destination, CultureInfo culture,
        SaveFormat format) => WriteAsync(sheets, destination, culture, format, original: null);

    /// <summary>
    /// With <paramref name="original"/> (the opened .xlsx or .ods), each sheet keeps the file's cell formatting,
    /// column widths, row heights, merged cells, images and page setup, moved along with inserted and deleted
    /// rows and columns. Unchanged cells keep their formulas, unless rows or columns of their sheet were
    /// inserted or deleted: references in the formulas would then point at the wrong cells, so the last
    /// calculated values are saved instead. Edited cells get the new value and keep their formatting.
    /// </summary>
    /// <returns>True when the original's formatting was used; false when only values were written.</returns>
    public static async Task<bool> WriteAsync(IReadOnlyList<SheetData> sheets, Stream destination, CultureInfo culture,
        SaveFormat format, WorkbookSource? original)
    {
        if (format == SaveFormat.Csv) throw new ArgumentException("A CSV file holds one sheet; write it with TableViewData.WriteCsv.", nameof(format));
        Workbook? source = null;
        if (original is { Bytes: byte[] bytes, Format: SaveFormat.Xlsx or SaveFormat.Ods })
        {
            using var stream = new MemoryStream(bytes, writable: false);
            source = original.Format == SaveFormat.Ods ? new OdsWorkbookReader().Read(stream) : new XlsxWorkbookReader().Read(stream);
        }
        var workbook = new Workbook();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool preserved = false;
        // A formula in one sheet may point into another sheet whose rows or columns moved.
        bool anySheetMoved = sheets.Any(sheet => SourcePositions.Of(sheet.Table) is SourcePositions positions &&
                                                 HasMoved(sheet.Table, positions));
        foreach (SheetData sheet in sheets)
        {
            Worksheet worksheet = workbook.AddWorksheet(SheetName(sheet.Name, usedNames));
            Worksheet? old = source?.Worksheets.FirstOrDefault(item =>
                string.Equals(item.Name, sheet.Name, StringComparison.OrdinalIgnoreCase));
            if (old is not null && SourcePositions.Of(sheet.Table) is SourcePositions positions)
            {
                CopySheet(old, worksheet, sheet.Table, positions, culture, anySheetMoved);
                preserved = true;
            }
            else WriteValues(worksheet, sheet.Table, culture);
        }
        if (format == SaveFormat.Ods) await new OdsWorkbookWriter().WriteAsync(workbook, destination);
        else await new XlsxWorkbookWriter().WriteAsync(workbook, destination);
        return preserved;
    }

    private static void WriteValues(Worksheet worksheet, DataTable table, CultureInfo culture)
    {
        for (int r = 0; r < table.Rows.Count; r++)
        {
            DataRow row = table.Rows[r];
            for (int c = 0; c < table.Columns.Count; c++)
                SetText(worksheet, r + 1, c + 1, Convert.ToString(row[c], culture) ?? "", culture);
        }
    }

    private static void SetText(Worksheet worksheet, int row, int column, string text, CultureInfo culture)
    {
        if (text.Length == 0) return;
        WorksheetCell cell = worksheet.Cell(row, column);
        if (TryGetNumber(text, culture, out double number)) cell.Value = number;
        else cell.Value = text;
    }

    /// <summary>
    /// True when a row or column from the file was deleted or now sits elsewhere. Rows and columns added after
    /// the last one move nothing, so formulas stay correct.
    /// </summary>
    private static bool HasMoved(DataTable table, SourcePositions positions)
    {
        int rows = 0, columns = 0;
        for (int r = 0; r < table.Rows.Count; r++)
            if (positions.RowOf(table.Rows[r]) is int from && (++rows != r + 1 || from != r + 1)) return true;
        for (int c = 0; c < table.Columns.Count; c++)
            if (positions.ColumnOf(table.Columns[c]) is int from && (++columns != c + 1 || from != c + 1)) return true;
        return rows != positions.RowCount || columns != positions.ColumnCount;
    }

    private static void CopySheet(Worksheet old, Worksheet target, DataTable table, SourcePositions positions, CultureInfo culture,
        bool anySheetMoved)
    {
        int rowCount = table.Rows.Count, columnCount = table.Columns.Count;
        var rowTo = new Dictionary<int, int>();
        for (int r = 0; r < rowCount; r++)
            if (positions.RowOf(table.Rows[r]) is int from) rowTo[from] = r + 1;
        var columnTo = new Dictionary<int, int>();
        for (int c = 0; c < columnCount; c++)
            if (positions.ColumnOf(table.Columns[c]) is int from) columnTo[from] = c + 1;
        bool moved = HasMoved(table, positions);

        // Formatting past the end of the data (empty but styled cells, widths) follows the last row or column.
        int? MapRow(int row) => row > positions.RowCount ? row - positions.RowCount + rowCount :
            rowTo.TryGetValue(row, out int to) ? to : null;
        int? MapColumn(int column) => column > positions.ColumnCount ? column - positions.ColumnCount + columnCount :
            columnTo.TryGetValue(column, out int to) ? to : null;
        string Now(int row, int column) => row <= rowCount && column <= columnCount
            ? Convert.ToString(table.Rows[row - 1][column - 1], culture) ?? "" : "";

        var written = new HashSet<(int, int)>();
        foreach (WorksheetCell cell in old.Cells.ToList())
        {
            if (MapRow(cell.Row) is not int row || MapColumn(cell.Column) is not int column) continue;
            string text = Now(row, column);
            WorksheetCell copy = target.Cell(row, column);
            if (text == positions.OriginalText(cell.Row, cell.Column))
            {
                if (cell.Formula is not null && !moved && !(anySheetMoved && cell.Formula.Contains('!')))
                    copy.Formula = cell.Formula;
                else if (cell.Value is not null) copy.Value = cell.Value;
                // A formula saved without its result: keep what the app showed for it.
                else if (text.Length > 0) SetText(target, row, column, text, culture);
            }
            else if (text.Length > 0)
            {
                if (TryGetNumber(text, culture, out double number)) copy.Value = number;
                else copy.Value = text;
            }
            if (cell.Style is not null) copy.Style = cell.Style;
            written.Add((row, column));
        }
        for (int r = 1; r <= rowCount; r++)
            for (int c = 1; c <= columnCount; c++)
                if (!written.Contains((r, c))) SetText(target, r, c, Now(r, c), culture);

        foreach (var (column, width) in old.ColumnWidths)
            if (MapColumn(column) is int to) target.ColumnWidths[to] = width;
        foreach (var (row, height) in old.RowHeights)
            if (MapRow(row) is int to) target.RowHeights[to] = height;
        foreach (CellRange range in old.MergedRanges)
        {
            // Kept only while the merged block is still in one piece.
            if (MapRow(range.First.Item1) is int top && MapColumn(range.First.Item2) is int left &&
                MapRow(range.Last.Item1) is int bottom && MapColumn(range.Last.Item2) is int right &&
                bottom - top == range.Last.Item1 - range.First.Item1 && right - left == range.Last.Item2 - range.First.Item2)
            {
                try { target.Merge(new CellRange((top, left), (bottom, right)).ToString()); }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
        }
        foreach (WorksheetImage image in old.Images)
        {
            if (MapRow(image.Row) is not int row || MapColumn(image.Column) is not int column) continue;
            target.Images.Add(new WorksheetImage(image.Data, row, column)
            {
                WidthPixels = image.WidthPixels, HeightPixels = image.HeightPixels, AlternativeText = image.AlternativeText
            });
        }
        if (!moved) target.PageSetup = old.PageSetup; // a print area or repeated rows would point at moved cells
    }

    /// <summary>
    /// Plain numbers become spreadsheet numbers so they can be summed. Text that only looks numeric, such as "007"
    /// or "1,234" in a language that uses "," as the thousands separator, stays text so nothing is lost.
    /// </summary>
    internal static bool TryGetNumber(string text, CultureInfo culture, out double number)
    {
        number = 0;
        if (text.Length > 15 || text != text.Trim()) return false;
        string digits = text.TrimStart('-');
        if (digits.Length > 1 && digits[0] == '0' && char.IsDigit(digits[1])) return false;
        return double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, culture, out number) &&
               double.IsFinite(number);
    }

    private static string SheetName(string name, HashSet<string> used)
    {
        // Excel sheet names: at most 31 characters, none of : \ / ? * [ ], unique ignoring case.
        string clean = new string(name.Select(ch => ":\\/?*[]".Contains(ch) ? '_' : ch).ToArray()).Trim('\'').Trim();
        if (clean.Length == 0) clean = "Sheet";
        if (clean.Length > 31) clean = clean[..31];
        string candidate = clean;
        for (int i = 2; !used.Add(candidate); i++)
        {
            string suffix = $" ({i})";
            candidate = (clean.Length + suffix.Length > 31 ? clean[..(31 - suffix.Length)] : clean) + suffix;
        }
        return candidate;
    }
}
