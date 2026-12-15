using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace ChromaticTables;

/// <summary>How a CSV file was written, so saving it again keeps its separator, encoding and line breaks.</summary>
public sealed record CsvFormat(char Separator, int CodePage, bool ByteOrderMark, string NewLine)
{
    public static readonly char[] Separators = [',', ';', '\t', '|'];

    /// <summary>
    /// For CSV files the app creates: UTF-8 with a byte order mark (so Excel reads accents correctly) and the
    /// list separator of the user's language, which is what Excel expects there (";" in much of Europe).
    /// </summary>
    public static CsvFormat Default(CultureInfo culture)
    {
        string list = culture.TextInfo.ListSeparator;
        char separator = list.Length == 1 && Separators.Contains(list[0]) ? list[0] : ',';
        return new CsvFormat(separator, 65001, true, "\r\n");
    }

    [JsonIgnore]
    public Encoding Encoding => CodePage switch
    {
        65001 => new UTF8Encoding(ByteOrderMark),
        1200 => new UnicodeEncoding(bigEndian: false, byteOrderMark: ByteOrderMark),
        1201 => new UnicodeEncoding(bigEndian: true, byteOrderMark: ByteOrderMark),
        _ => Encoding.GetEncoding(CodePage)
    };
}

/// <summary>The opened file: its type, its bytes (for spreadsheets, to keep formatting when saving) and its CSV format.</summary>
public sealed record WorkbookSource(SaveFormat Format, byte[]? Bytes = null, CsvFormat? Csv = null);

/// <summary>
/// Remembers where each row and column of a loaded sheet was in the file and what each cell showed, so a save
/// can carry the file's formatting and formulas to wherever the cells are now. Kept in the table's
/// <see cref="DataTable.ExtendedProperties"/>; rows and columns added in the app have no source position.
/// </summary>
internal sealed class SourcePositions
{
    private const string Key = "Chromatic.SourcePositions";
    private readonly Dictionary<DataRow, int> rows = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<DataColumn, int> columns = new(ReferenceEqualityComparer.Instance);
    private readonly string[][] text;

    private SourcePositions(DataTable table)
    {
        for (int r = 0; r < table.Rows.Count; r++) rows[table.Rows[r]] = r + 1;
        for (int c = 0; c < table.Columns.Count; c++) columns[table.Columns[c]] = c + 1;
        text = table.Rows.Cast<DataRow>()
            .Select(row => row.ItemArray.Select(value => Convert.ToString(value, CultureInfo.CurrentCulture) ?? "").ToArray())
            .ToArray();
        RowCount = table.Rows.Count;
        ColumnCount = table.Columns.Count;
    }

    /// <summary>The sheet's size in the file (its used range).</summary>
    public int RowCount { get; }
    public int ColumnCount { get; }

    public static void Attach(DataTable table) => table.ExtendedProperties[Key] = new SourcePositions(table);
    public static SourcePositions? Of(DataTable table) => table.ExtendedProperties[Key] as SourcePositions;

    /// <summary>The 1-based row in the file, or null for a row added in the app.</summary>
    public int? RowOf(DataRow row) => rows.TryGetValue(row, out int index) ? index : null;
    public int? ColumnOf(DataColumn column) => columns.TryGetValue(column, out int index) ? index : null;

    /// <summary>What the cell showed when the file was opened (1-based position in the file).</summary>
    public string OriginalText(int row, int column) =>
        row >= 1 && row <= text.Length && column >= 1 && column <= text[row - 1].Length ? text[row - 1][column - 1] : "";

    /// <summary>A deleted row that undo restores is a new <see cref="DataRow"/>; it keeps the old one's position.</summary>
    public void MoveRow(DataRow from, DataRow to)
    {
        if (rows.Remove(from, out int index)) rows[to] = index;
    }
}
