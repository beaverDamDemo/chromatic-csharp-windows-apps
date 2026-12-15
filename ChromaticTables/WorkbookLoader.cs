using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using ExcelDataReader;
using ExcelNumberFormat;
using Reglet;

namespace ChromaticTables;

public sealed record SheetData(string Name, DataTable Table, bool FormattingIncomplete = false);
public sealed record WorkbookData(IReadOnlyList<SheetData> Sheets, WorkbookSource? Source = null);

public static class WorkbookLoader
{
    private const int MaxRows = 50_000;
    private const int MaxColumns = 512;
    private const int MaxCells = 2_000_000;

    public static WorkbookData Load(string path)
    {
        SaveFormat format = WorkbookExport.FormatFor(path) ?? throw new NotSupportedException("Choose a .csv, .xlsx, or .ods file.");
        byte[] bytes;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            // Spreadsheets are kept in memory so a save can carry over their formatting; the size limit below
            // applies to cells, so this only refuses files no table here could show anyway.
            if (file.Length > 256L * 1024 * 1024) throw SizeLimit();
            var buffer = new MemoryStream();
            file.CopyTo(buffer);
            bytes = buffer.ToArray();
        }
        using var stream = new MemoryStream(bytes, writable: false);
        WorkbookData loaded = format switch
        {
            SaveFormat.Csv => ReadExcelOrCsv(stream, csv: true, Path.GetFileName(path), DetectCsvFormat(bytes)),
            SaveFormat.Xlsx => ReadExcelOrCsv(stream, csv: false, Path.GetFileName(path)),
            _ => ReadOds(stream)
        };
        foreach (SheetData sheet in loaded.Sheets) SourcePositions.Attach(sheet.Table);
        return loaded with { Source = format == SaveFormat.Csv ? loaded.Source : new WorkbookSource(format, bytes) };
    }

    /// <summary>
    /// The separator (of , ; tab |, the one found in the most of the first lines, outside quotes), the encoding (from the
    /// byte order mark, else UTF-8 when the bytes are valid UTF-8, else the Windows code page of the user's
    /// language) and the line break. Reading uses the same choices, so a save writes the file back the same way.
    /// </summary>
    internal static CsvFormat DetectCsvFormat(byte[] bytes)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        int codePage;
        bool bom = true;
        int skip = 0;
        if (bytes is [0xEF, 0xBB, 0xBF, ..]) (codePage, skip) = (65001, 3);
        else if (bytes is [0xFF, 0xFE, ..]) (codePage, skip) = (1200, 2);
        else if (bytes is [0xFE, 0xFF, ..]) (codePage, skip) = (1201, 2);
        else
        {
            bom = false;
            try
            {
                new UTF8Encoding(false, throwOnInvalidBytes: true).GetCharCount(bytes);
                codePage = 65001;
            }
            catch (DecoderFallbackException)
            {
                codePage = CultureInfo.CurrentCulture.TextInfo.ANSICodePage;
            }
        }
        var format = new CsvFormat(',', codePage, bom, "\r\n");
        string text = format.Encoding.GetString(bytes, skip, Math.Min(bytes.Length - skip, 64 * 1024));

        // Count each candidate per record (outside quotes) in the first 50 records. The separator is the one found
        // in the most records, so a header without one, or decimal commas in some rows, don't mislead it.
        var records = new List<Dictionary<char, int>>();
        var counts = CsvFormat.Separators.ToDictionary(separator => separator, _ => 0);
        bool quoted = false;
        for (int index = 0; index < text.Length && records.Count < 50; index++)
        {
            char ch = text[index];
            if (ch == '"') quoted = !quoted;
            else if (!quoted && ch == '\n')
            {
                records.Add(counts);
                counts = CsvFormat.Separators.ToDictionary(separator => separator, _ => 0);
            }
            else if (!quoted && counts.ContainsKey(ch)) counts[ch]++;
        }
        if (counts.Values.Any(count => count > 0)) records.Add(counts);
        char[] preference = ['\t', ';', ',', '|']; // on a tie: what rarely appears inside values comes first
        char best = preference
            .OrderByDescending(separator => records.Count(record => record[separator] > 0))
            .ThenByDescending(separator => records.Sum(record => record[separator]))
            .First();
        int newLine = text.IndexOf('\n');
        return format with
        {
            Separator = records.Any(record => record[best] > 0) ? best : ',',
            NewLine = newLine > 0 && text[newLine - 1] == '\r' || newLine < 0 ? "\r\n" : "\n"
        };
    }

    private static WorkbookData ReadExcelOrCsv(Stream stream, bool csv, string fileName, CsvFormat? csvFormat = null)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var options = new ExcelReaderConfiguration { TrimWhiteSpace = false };
        if (csvFormat is not null)
        {
            options.AutodetectSeparators = [csvFormat.Separator];
            options.FallbackEncoding = csvFormat.Encoding;
        }
        using IExcelDataReader reader = csv
            ? ExcelReaderFactory.CreateCsvReader(stream, options)
            : ExcelReaderFactory.CreateOpenXmlReader(stream, options);
        var sheets = new List<SheetData>();
        var formats = new Dictionary<string, NumberFormat>();
        do
        {
            var builder = new TableBuilder();
            bool formattingIncomplete = false;
            int rowNumber = 0;
            while (reader.Read())
            {
                rowNumber++;
                if (csv && (rowNumber > MaxRows || reader.FieldCount > MaxColumns))
                    throw SizeLimit();
                var values = new List<string>();
                for (int column = 0; column < reader.FieldCount; column++)
                {
                    object? value = reader.GetValue(column);
                    if (value is null or DBNull) continue;
                    if (column >= MaxColumns || rowNumber > MaxRows) throw SizeLimit();
                    while (values.Count <= column) values.Add("");
                    values[column] = FormatValue(reader, column, value, csv, formats, ref formattingIncomplete);
                }
                if (csv) builder.EnsureSize(rowNumber, reader.FieldCount);
                if (values.Count > 0) builder.SetRow(rowNumber, values);
            }
            AddSheet(sheets, new SheetData(csv ? fileName : reader.Name, builder.Table, formattingIncomplete));
        } while (!csv && reader.NextResult());
        return new WorkbookData(sheets, csvFormat is null ? null : new WorkbookSource(SaveFormat.Csv, Csv: csvFormat));
    }

    private static string FormatValue(IExcelDataReader reader, int column, object value, bool csv,
        Dictionary<string, NumberFormat> formats, ref bool formattingIncomplete)
    {
        if (!csv && value is double or DateTime or TimeSpan)
        {
            string? formatString = reader.GetNumberFormatString(column);
            if (!string.IsNullOrEmpty(formatString) && !formatString.Equals("General", StringComparison.OrdinalIgnoreCase))
            {
                if (!formats.TryGetValue(formatString, out NumberFormat? format))
                    formats[formatString] = format = new NumberFormat(formatString);
                if (format.IsValid) return format.Format(value, CultureInfo.CurrentCulture);
                formattingIncomplete = true;
            }
        }
        return Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
    }

    private static WorkbookData ReadOds(Stream stream)
    {
        Workbook workbook = new OdsWorkbookReader().Read(stream);
        var sheets = new List<SheetData>();
        foreach (Worksheet sheet in workbook.Worksheets)
        {
            var cells = sheet.Cells.Where(cell => cell.Value is not null || cell.Formula is not null).ToList();
            int rows = cells.Count == 0 ? 0 : cells.Max(cell => cell.Row);
            int columns = cells.Count == 0 ? 0 : cells.Max(cell => cell.Column);
            var builder = new TableBuilder();
            builder.EnsureSize(rows, columns);
            foreach (WorksheetCell cell in cells)
                builder.Table.Rows[cell.Row - 1][cell.Column - 1] =
                    cell.Formula is not null && cell.Value is null ? "(not calculated)" : cell.GetFormattedText();
            AddSheet(sheets, new SheetData(sheet.Name, builder.Table));
        }
        return new WorkbookData(sheets);
    }

    private static void AddSheet(List<SheetData> sheets, SheetData sheet)
    {
        long total = (long)sheet.Table.Rows.Count * sheet.Table.Columns.Count;
        foreach (SheetData existing in sheets)
            total += (long)existing.Table.Rows.Count * existing.Table.Columns.Count;
        if (total > MaxCells) throw SizeLimit();
        sheets.Add(sheet);
    }

    private static InvalidDataException SizeLimit() =>
        new($"This file is too large to display. The current limit is {MaxRows:N0} rows and {MaxColumns:N0} columns per sheet, and {MaxCells:N0} cells across the file.");

    private sealed class TableBuilder
    {
        public DataTable Table { get; } = new();

        public void EnsureSize(int rows, int columns)
        {
            int requiredRows = Math.Max(rows, Table.Rows.Count);
            int requiredColumns = Math.Max(columns, Table.Columns.Count);
            if (requiredRows > MaxRows || requiredColumns > MaxColumns || (long)requiredRows * requiredColumns > MaxCells)
                throw SizeLimit();
            while (Table.Columns.Count < requiredColumns)
                Table.Columns.Add(ColumnName(Table.Columns.Count), typeof(string));
            while (Table.Rows.Count < requiredRows)
                Table.Rows.Add(Table.NewRow());
        }

        public void SetRow(int row, IReadOnlyList<string> values)
        {
            EnsureSize(row, values.Count);
            for (int column = 0; column < values.Count; column++)
                Table.Rows[row - 1][column] = values[column];
        }
    }

    public static string ColumnName(int zeroBased)
    {
        if (zeroBased < 0) throw new ArgumentOutOfRangeException(nameof(zeroBased));
        string result = "";
        for (int value = zeroBased; value >= 0; value = value / 26 - 1)
            result = (char)('A' + value % 26) + result;
        return result;
    }
}
