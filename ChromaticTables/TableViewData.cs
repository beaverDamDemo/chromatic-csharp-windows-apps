using System.Data;
using System.Globalization;
using System.IO;

namespace ChromaticTables;

public static class TableViewData
{
    public static IReadOnlyList<DataRowView> GetRows(DataTable table,
        IReadOnlyList<TableSortCriterion> sort, bool firstRowIsHeader, string? filterColumn, string filter)
    {
        IEnumerable<DataRowView> rows = table.DefaultView.Cast<DataRowView>();
        if (firstRowIsHeader) rows = rows.Skip(1);
        IReadOnlyList<DataRowView> ordered = TableSorter.Sort(table, sort, rows);
        if (string.IsNullOrEmpty(filter)) return ordered;
        if (filterColumn is not null && !table.Columns.Contains(filterColumn))
            throw new ArgumentException("The filter column does not exist.", nameof(filterColumn));
        DataColumn[] columns = filterColumn is null
            ? table.Columns.Cast<DataColumn>().ToArray()
            : [table.Columns[filterColumn]!];
        return ordered.Where(row => columns.Any(column =>
            (Convert.ToString(row[column.ColumnName], CultureInfo.CurrentCulture) ?? "")
            .Contains(filter, StringComparison.CurrentCultureIgnoreCase))).ToArray();
    }

    public static void WriteCsv(TextWriter writer, IReadOnlyList<string> columns,
        IEnumerable<DataRowView> rows, DataRow? header = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (header is not null)
            WriteRow(columns.Select(column => Convert.ToString(header[column], CultureInfo.CurrentCulture) ?? ""));
        foreach (DataRowView row in rows)
            WriteRow(columns.Select(column => Convert.ToString(row[column], CultureInfo.CurrentCulture) ?? ""));

        void WriteRow(IEnumerable<string> cells)
        {
            bool first = true;
            foreach (string cell in cells)
            {
                if (!first) writer.Write(',');
                first = false;
                if (cell.IndexOfAny([',', '"', '\r', '\n']) >= 0)
                {
                    writer.Write('"');
                    writer.Write(cell.Replace("\"", "\"\""));
                    writer.Write('"');
                }
                else writer.Write(cell);
            }
            writer.Write("\r\n");
        }
    }
}
