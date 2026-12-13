using System.ComponentModel;
using System.Data;
using System.Globalization;

namespace ChromaticTables;

public sealed record TableSortCriterion(string ColumnName, ListSortDirection Direction);

public static class TableSorter
{
    private enum SortValueKind
    {
        Text,
        Decimal,
        FloatingPoint,
        Date
    }

    public static IReadOnlyList<DataRowView> Sort(
        DataTable table, IReadOnlyList<TableSortCriterion> criteria, IEnumerable<DataRowView>? source = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(criteria);

        List<DataRowView> rows = (source ?? table.DefaultView.Cast<DataRowView>()).ToList();
        if (criteria.Count == 0) return rows;

        CultureInfo culture = CultureInfo.CurrentCulture;
        var sortKeys = criteria.Select(criterion =>
        {
            if (!table.Columns.Contains(criterion.ColumnName))
                throw new ArgumentException($"Unknown column '{criterion.ColumnName}'.", nameof(criteria));
            return (criterion, kind: GetSortValueKind(rows, criterion.ColumnName, culture));
        }).ToArray();

        var comparer = Comparer<DataRowView>.Create((left, right) =>
        {
            foreach (var (criterion, kind) in sortKeys)
            {
                string leftValue = Convert.ToString(left[criterion.ColumnName], culture) ?? "";
                string rightValue = Convert.ToString(right[criterion.ColumnName], culture) ?? "";
                int comparison = CompareValues(leftValue, rightValue, kind, culture);
                if (comparison != 0)
                    return criterion.Direction == ListSortDirection.Ascending
                        ? Math.Sign(comparison) : -Math.Sign(comparison);
            }
            return 0;
        });

        return rows.OrderBy(row => row, comparer).ToArray();
    }

    private static SortValueKind GetSortValueKind(IEnumerable<DataRowView> rows, string column, CultureInfo culture)
    {
        string[] values = rows
            .Select(row => Convert.ToString(row[column], culture) ?? "")
            .Where(value => value.Length > 0)
            .ToArray();
        if (values.Length == 0) return SortValueKind.Text;

        const NumberStyles numberStyles = NumberStyles.Number | NumberStyles.AllowExponent;
        if (values.All(value => decimal.TryParse(value, numberStyles, culture, out _)))
            return SortValueKind.Decimal;
        if (values.All(value => double.TryParse(value, numberStyles, culture, out _)))
            return SortValueKind.FloatingPoint;
        if (values.All(value => DateTime.TryParse(value, culture, DateTimeStyles.None, out _)))
            return SortValueKind.Date;
        return SortValueKind.Text;
    }

    private static int CompareValues(
        string left, string right, SortValueKind kind, CultureInfo culture)
    {
        if (left.Length == 0) return right.Length == 0 ? 0 : -1;
        if (right.Length == 0) return 1;

        return kind switch
        {
            SortValueKind.Decimal => decimal.Parse(left, NumberStyles.Number | NumberStyles.AllowExponent, culture)
                .CompareTo(decimal.Parse(right, NumberStyles.Number | NumberStyles.AllowExponent, culture)),
            SortValueKind.FloatingPoint => double.Parse(left, NumberStyles.Number | NumberStyles.AllowExponent, culture)
                .CompareTo(double.Parse(right, NumberStyles.Number | NumberStyles.AllowExponent, culture)),
            SortValueKind.Date => DateTime.Parse(left, culture, DateTimeStyles.None)
                .CompareTo(DateTime.Parse(right, culture, DateTimeStyles.None)),
            _ => culture.CompareInfo.Compare(left, right, CompareOptions.IgnoreCase)
        };
    }
}
