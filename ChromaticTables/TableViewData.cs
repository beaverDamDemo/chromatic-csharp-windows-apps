using System.Data;
using System.Globalization;
using System.IO;
using System.Text;

namespace ChromaticTables;

public static class TableViewData
{
    /// <summary>A single "contains" text filter; an empty filter shows every row.</summary>
    public static IReadOnlyList<DataRowView> GetRows(DataTable table,
        IReadOnlyList<TableSortCriterion> sort, bool firstRowIsHeader, string? filterColumn, string filter) =>
        GetRows(table, sort, firstRowIsHeader,
            string.IsNullOrEmpty(filter) ? [] : [new TableFilter(filterColumn, FilterOperator.Contains, filter)]);

    /// <summary>Rows that match every filter, in sort order.</summary>
    public static IReadOnlyList<DataRowView> GetRows(DataTable table,
        IReadOnlyList<TableSortCriterion> sort, bool firstRowIsHeader, IReadOnlyList<TableFilter> filters)
    {
        IEnumerable<DataRowView> rows = table.DefaultView.Cast<DataRowView>();
        if (firstRowIsHeader) rows = rows.Skip(1);
        IReadOnlyList<DataRowView> ordered = TableSorter.Sort(table, sort, rows);
        if (filters.Count == 0) return ordered;
        Func<DataRowView, bool>[] predicates = filters
            .Select(filter => filter.CreatePredicate(table, CultureInfo.CurrentCulture)).ToArray();
        return ordered.Where(row => predicates.All(predicate => predicate(row))).ToArray();
    }

    /// <summary>
    /// Reads cells copied from Excel or another table: tab-separated, one row per line, with cells that contain
    /// tabs, line breaks or quotes wrapped in quotes. A trailing line break doesn't add an empty row.
    /// </summary>
    public static List<string[]> ParseTabSeparated(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false, cellStarted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else cell.Append(ch);
                continue;
            }
            if (ch == '"' && !cellStarted) { quoted = true; cellStarted = true; continue; }
            if (ch == '\t') { row.Add(cell.ToString()); cell.Clear(); cellStarted = false; continue; }
            if (ch is '\r' or '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString());
                rows.Add([.. row]);
                row.Clear(); cell.Clear(); cellStarted = false;
                continue;
            }
            cell.Append(ch);
            cellStarted = true;
        }
        if (cellStarted || cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add([.. row]);
        }
        return rows;
    }

    public static void WriteCsv(TextWriter writer, IReadOnlyList<string> columns,
        IEnumerable<DataRowView> rows, DataRow? header = null, char separator = ',', string newLine = "\r\n")
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (header is not null)
            WriteRow(columns.Select(column => Convert.ToString(header[column], CultureInfo.CurrentCulture) ?? ""));
        foreach (DataRowView row in rows)
            WriteRow(columns.Select(column => Convert.ToString(row[column], CultureInfo.CurrentCulture) ?? ""));

        void WriteRow(IEnumerable<string> cells) => WriteDelimitedRow(writer, cells, separator, newLine);
    }

    /// <summary>Tab-separated text, as Excel puts on the clipboard; cells with tabs, quotes or line breaks are quoted.</summary>
    public static string ToTabSeparated(IEnumerable<IEnumerable<string>> rows)
    {
        var writer = new StringWriter(CultureInfo.InvariantCulture);
        foreach (IEnumerable<string> row in rows) WriteDelimitedRow(writer, row, '\t', "\r\n");
        return writer.ToString();
    }

    private static void WriteDelimitedRow(TextWriter writer, IEnumerable<string> cells, char separator, string newLine)
    {
        bool first = true;
        foreach (string cell in cells)
        {
            if (!first) writer.Write(separator);
            first = false;
            if (cell.IndexOfAny([separator, '"', '\r', '\n']) >= 0)
            {
                writer.Write('"');
                writer.Write(cell.Replace("\"", "\"\""));
                writer.Write('"');
            }
            else writer.Write(cell);
        }
        writer.Write(newLine);
    }
}
