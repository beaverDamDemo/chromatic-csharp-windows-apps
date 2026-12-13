using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using ChromaticTables;
using Reglet;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string directory = Path.Combine(Path.GetTempPath(), "ChromaticTablesTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
string csv = Path.Combine(directory, "sample.csv");
string semicolonCsv = Path.Combine(directory, "semicolon.csv");
string xlsx = Path.Combine(directory, "sample.xlsx");
string ods = Path.Combine(directory, "sample.ods");
string repeatedOds = Path.Combine(directory, "repeated.ods");
string oversizedOds = Path.Combine(directory, "oversized.ods");
string invalid = Path.Combine(directory, "invalid.xlsx");
string oversizedCsv = Path.Combine(directory, "wide.csv");
string boundaryCsv = Path.Combine(directory, "boundary.csv");
string tallCsv = Path.Combine(directory, "tall.csv");
string emptyCsv = Path.Combine(directory, "empty.csv");

try
{
    File.WriteAllText(csv, "Name,Note\r\n\"  Alice  \",\"one,two\"\r\nBob,\"line 1\nline 2\"\r\n", new UTF8Encoding(true));
    var before = SHA256.HashData(File.ReadAllBytes(csv));
    WorkbookData csvData = WorkbookLoader.Load(csv);
    Check(csvData.Sheets.Count == 1, "CSV sheet count");
    var csvTable = csvData.Sheets[0].Table;
    Check(csvTable.Rows.Count == 3 && csvTable.Columns.Count == 2, "CSV dimensions and first row");
    Check((string)csvTable.Rows[1][0] == "  Alice  ", "CSV preserves spaces");
    Check((string)csvTable.Rows[1][1] == "one,two", "CSV quoted separator");
    Check(((string)csvTable.Rows[2][1]).Replace("\r\n", "\n") == "line 1\nline 2", "CSV multiline field");
    Check(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(csv))), "reading does not alter source");

    File.WriteAllText(semicolonCsv, "Name;Amount\nOne;12\n", new UTF8Encoding(false));
    Check(WorkbookLoader.Load(semicolonCsv).Sheets[0].Table.Columns.Count == 2, "semicolon CSV");
    File.WriteAllText(emptyCsv, "");
    Check(WorkbookLoader.Load(emptyCsv).Sheets[0].Table.Rows.Count == 0, "empty CSV");

    var source = new Workbook();
    var first = source.AddWorksheet("People");
    first.Cell(1, 1).Value = "  Alice  ";
    first.Cell(3, 3).Value = 0.125;
    first.Cell(3, 3).Style = first.Cell(3, 3).Style with { NumberFormat = "0.0%" };
    var second = source.AddWorksheet("Other");
    second.Cell(1, 1).Value = "Second sheet";
    await using (var stream = File.Create(xlsx))
        await new XlsxWorkbookWriter().WriteAsync(source, stream);
    await using (var stream = File.Create(ods))
        await new OdsWorkbookWriter().WriteAsync(source, stream);

    foreach (string path in new[] { xlsx, ods })
    {
        before = SHA256.HashData(File.ReadAllBytes(path));
        var workbook = WorkbookLoader.Load(path);
        Check(workbook.Sheets.Count == 2 && workbook.Sheets[1].Name == "Other", $"{Path.GetExtension(path)} sheet selection");
        var table = workbook.Sheets[0].Table;
        Check(table.Rows.Count == 3 && table.Columns.Count == 3, $"{Path.GetExtension(path)} sparse dimensions");
        Check((string)table.Rows[0][0] == "  Alice  ", $"{Path.GetExtension(path)} preserves text spaces");
        Check(((string)table.Rows[2][2]).Contains('%'), $"{Path.GetExtension(path)} formats percentage");
        Check((string)workbook.Sheets[1].Table.Rows[0][0] == "Second sheet", $"{Path.GetExtension(path)} second sheet");
        Check(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))), $"{Path.GetExtension(path)} remains unchanged");
    }

    var repeated = new Workbook();
    var repeatedSheet = repeated.AddWorksheet("Repeated");
    repeatedSheet.Cell(1, 1).Value = "Repeat";
    repeatedSheet.Cell(1, 2).Value = "Next";
    await using (var stream = File.Create(repeatedOds))
        await new OdsWorkbookWriter().WriteAsync(repeated, stream);
    using (var archive = ZipFile.Open(repeatedOds, ZipArchiveMode.Update))
    {
        var entry = archive.GetEntry("content.xml") ?? throw new Exception("ODS content missing");
        XDocument xml;
        using (var stream = entry.Open()) xml = XDocument.Load(stream);
        XNamespace table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
        XElement row = xml.Descendants(table + "table-row").First();
        row.SetAttributeValue(table + "number-rows-repeated", "2");
        row.Elements(table + "table-cell").First().SetAttributeValue(table + "number-columns-repeated", "2");
        entry.Delete();
        using var output = archive.CreateEntry("content.xml").Open();
        xml.Save(output);
    }
    var repeatedTable = WorkbookLoader.Load(repeatedOds).Sheets[0].Table;
    Check(repeatedTable.Rows.Count == 2 && repeatedTable.Columns.Count == 3, "ODS repeated rows and cells");
    Check((string)repeatedTable.Rows[1][0] == "Repeat" && (string)repeatedTable.Rows[1][1] == "Repeat" &&
          (string)repeatedTable.Rows[1][2] == "Next", "ODS repeated content");

    var oversized = new Workbook();
    oversized.AddWorksheet("Far away").Cell(50_001, 1).Value = "out of range";
    await using (var stream = File.Create(oversizedOds))
        await new OdsWorkbookWriter().WriteAsync(oversized, stream);
    ExpectInvalid(oversizedOds);
    File.WriteAllText(invalid, "not an Excel file");
    ExpectInvalid(invalid);
    File.WriteAllText(oversizedCsv, string.Join(",", Enumerable.Repeat("x", 513)));
    ExpectTooLarge(oversizedCsv);
    File.WriteAllText(boundaryCsv, string.Join(",", Enumerable.Repeat("x", 512)));
    Check(WorkbookLoader.Load(boundaryCsv).Sheets[0].Table.Columns.Count == 512, "512 columns allowed");
    File.WriteAllLines(tallCsv, Enumerable.Repeat("x", 50_000));
    Check(WorkbookLoader.Load(tallCsv).Sheets[0].Table.Rows.Count == 50_000, "50,000 rows allowed");
    File.AppendAllText(tallCsv, "x\n");
    ExpectTooLarge(tallCsv);
    Check(WorkbookLoader.ColumnName(0) == "A" && WorkbookLoader.ColumnName(25) == "Z" &&
          WorkbookLoader.ColumnName(26) == "AA" && WorkbookLoader.ColumnName(701) == "ZZ", "column names");

    var sortTable = new DataTable();
    sortTable.Columns.Add("A", typeof(string));
    sortTable.Columns.Add("B", typeof(string));
    sortTable.Columns.Add("Row", typeof(string));
    sortTable.Rows.Add("2", "x", "first");
    sortTable.Rows.Add("1", "x", "second");
    sortTable.Rows.Add("2", "y", "third");
    sortTable.Rows.Add("1", "y", "fourth");
    sortTable.Rows.Add("1", "x", "fifth");
    var sortedRows = TableSorter.Sort(sortTable,
    [
        new TableSortCriterion("B", ListSortDirection.Ascending),
        new TableSortCriterion("A", ListSortDirection.Ascending)
    ]);
    Check(string.Join(",", sortedRows.Select(row => row["Row"])) == "second,fifth,first,fourth,third",
        "newest sort key takes priority, previous keys break ties, and equal rows stay stable");

    var numberTable = new DataTable();
    numberTable.Columns.Add("A", typeof(string));
    numberTable.Rows.Add("10");
    numberTable.Rows.Add("2");
    numberTable.Rows.Add("-1");
    numberTable.Rows.Add("1E100");
    var numberRows = TableSorter.Sort(numberTable,
        [new TableSortCriterion("A", ListSortDirection.Ascending)]);
    Check(string.Join(",", numberRows.Select(row => row["A"])) == "-1,2,10,1E100",
        "numeric columns sort by numeric value");

    var dateTable = new DataTable();
    dateTable.Columns.Add("A", typeof(string));
    dateTable.Rows.Add("2024-10-01");
    dateTable.Rows.Add("2023-12-31");
    dateTable.Rows.Add("2024-02-01");
    var dateRows = TableSorter.Sort(dateTable,
        [new TableSortCriterion("A", ListSortDirection.Ascending)]);
    Check(string.Join(",", dateRows.Select(row => row["A"])) == "2023-12-31,2024-02-01,2024-10-01",
        "date columns sort by date value");

    var viewTable = new DataTable();
    viewTable.Columns.Add("A", typeof(string));
    viewTable.Columns.Add("B", typeof(string));
    viewTable.Columns.Add("C", typeof(string));
    viewTable.Rows.Add("Name", "Value", "Note");
    viewTable.Rows.Add("alice", "10", "x,\"quoted\"");
    viewTable.Rows.Add("ALICE", "2", "line1\nline2");
    viewTable.Rows.Add("Bob", "1", "other");
    var filtered = TableViewData.GetRows(viewTable,
        [new TableSortCriterion("B", ListSortDirection.Ascending)], true, "A", "Alice");
    Check(filtered.Count == 2 && (string)filtered[0]["B"] == "2" && (string)filtered[1]["B"] == "10",
        "filter is case-insensitive, excludes headers, and sorts numerically");
    Check(TableViewData.GetRows(viewTable, [], true, null, "other").Count == 1,
        "all-column filter finds matching values");
    Check(TableViewData.GetRows(viewTable, [], false, "A", "missing").Count == 0,
        "filter with no matching rows");
    var mixedTable = new DataTable();
    mixedTable.Columns.Add("A", typeof(string));
    mixedTable.Columns.Add("B", typeof(string));
    mixedTable.Rows.Add("2", "keep");
    mixedTable.Rows.Add("10", "keep");
    mixedTable.Rows.Add("text", "other");
    var mixedRows = TableViewData.GetRows(mixedTable,
        [new TableSortCriterion("A", ListSortDirection.Ascending)], false, "B", "keep");
    Check(string.Join(",", mixedRows.Select(row => row["A"])) == "10,2",
        "filtering retains the ordering inferred from all data rows");
    using (var csvOutput = new StringWriter())
    {
        TableViewData.WriteCsv(csvOutput, ["A", "C"], filtered, viewTable.Rows[0]);
        Check(csvOutput.ToString() == "Name,Note\r\nALICE,\"line1\nline2\"\r\nalice,\"x,\"\"quoted\"\"\"\r\n",
            "CSV export respects columns, filtered sort order, header and CSV escaping");
    }
    PrintPaginatorChecks.Run(directory);
    Console.WriteLine("Format, editing, view settings, sorting and printing checks passed.");
}
finally
{
    foreach (string path in new[] { csv, semicolonCsv, xlsx, ods, repeatedOds, oversizedOds, invalid, oversizedCsv, boundaryCsv, tallCsv, emptyCsv })
        if (File.Exists(path)) File.Delete(path);
    Directory.Delete(directory);
}

static void Check(bool condition, string description)
{
    if (!condition) throw new Exception($"Failed: {description}");
}

static void ExpectInvalid(string path)
{
    try { WorkbookLoader.Load(path); }
    catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or FormatException or NotSupportedException or Reglet.DocumentValidationException or ExcelDataReader.Exceptions.ExcelReaderException) { return; }
    throw new Exception($"Invalid file was accepted: {path}");
}

static void ExpectTooLarge(string path)
{
    try { WorkbookLoader.Load(path); }
    catch (InvalidDataException ex) when (ex.Message.Contains("too large", StringComparison.Ordinal)) { return; }
    throw new Exception($"Oversized file was accepted: {path}");
}
