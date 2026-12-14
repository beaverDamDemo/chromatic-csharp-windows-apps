using System.Data;
using System.Globalization;
using System.IO;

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
