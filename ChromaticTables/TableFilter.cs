using System.Data;
using System.Globalization;

namespace ChromaticTables;

public enum FilterOperator
{
    Contains,
    NotContains,
    EqualTo,
    NotEqualTo,
    GreaterThan,
    GreaterOrEqual,
    LessThan,
    LessOrEqual,
    IsEmpty,
    IsNotEmpty,
    /// <summary>The cell is one of <see cref="TableFilter.Values"/>, like Excel's checkbox list.</summary>
    IsOneOf
}

/// <summary>
/// One filter condition. A null <see cref="ColumnName"/> means "any column": the row matches when
/// any cell matches, and for the negated operators (does not contain, not equal, is empty) when no cell
/// matches the positive form. All active filters must match (AND).
/// </summary>
public sealed record TableFilter(string? ColumnName, FilterOperator Operator, string Value = "",
    IReadOnlyList<string>? Values = null)
{
    /// <summary>A filter that keeps rows whose cell in <paramref name="columnName"/> is one of the values ("" is empty).</summary>
    public static TableFilter OneOf(string columnName, IEnumerable<string> values) =>
        new(columnName, FilterOperator.IsOneOf, "", values.Distinct(StringComparer.Ordinal).ToArray());

    /// <summary>The text a value list compares: whitespace-only cells count as empty.</summary>
    public static string CellKey(object? value, CultureInfo culture)
    {
        string text = Convert.ToString(value, culture) ?? "";
        return string.IsNullOrWhiteSpace(text) ? "" : text;
    }

    private const NumberStyles NumberStyle =
        NumberStyles.Number | NumberStyles.AllowExponent | NumberStyles.AllowCurrencySymbol;

    public static IReadOnlyList<(FilterOperator Operator, string Label)> Operators { get; } =
    [
        (FilterOperator.Contains, "contains"),
        (FilterOperator.NotContains, "does not contain"),
        (FilterOperator.EqualTo, "= equals"),
        (FilterOperator.NotEqualTo, "≠ not equal to"),
        (FilterOperator.GreaterThan, "> greater than"),
        (FilterOperator.GreaterOrEqual, "≥ at least"),
        (FilterOperator.LessThan, "< less than"),
        (FilterOperator.LessOrEqual, "≤ at most"),
        (FilterOperator.IsEmpty, "is empty"),
        (FilterOperator.IsNotEmpty, "is not empty")
    ];

    public static bool NeedsValue(FilterOperator op) =>
        op is not (FilterOperator.IsEmpty or FilterOperator.IsNotEmpty or FilterOperator.IsOneOf);

    public string Describe(string columnLabel) => Operator switch
    {
        FilterOperator.Contains => $"{columnLabel} contains “{Value}”",
        FilterOperator.NotContains => $"{columnLabel} does not contain “{Value}”",
        FilterOperator.EqualTo => $"{columnLabel} = {Value}",
        FilterOperator.NotEqualTo => $"{columnLabel} ≠ {Value}",
        FilterOperator.GreaterThan => $"{columnLabel} > {Value}",
        FilterOperator.GreaterOrEqual => $"{columnLabel} ≥ {Value}",
        FilterOperator.LessThan => $"{columnLabel} < {Value}",
        FilterOperator.LessOrEqual => $"{columnLabel} ≤ {Value}",
        FilterOperator.IsEmpty => $"{columnLabel} is empty",
        FilterOperator.IsNotEmpty => $"{columnLabel} is not empty",
        FilterOperator.IsOneOf when Values is [string only] => only.Length == 0 ? $"{columnLabel} is empty" : $"{columnLabel} = {only}",
        FilterOperator.IsOneOf => $"{columnLabel}: {Values?.Count ?? 0:N0} chosen values",
        _ => columnLabel
    };

    public Func<DataRowView, bool> CreatePredicate(DataTable table, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (ColumnName is not null && !table.Columns.Contains(ColumnName))
            throw new ArgumentException($"The filter column '{ColumnName}' does not exist.");
        string[] columns = ColumnName is null
            ? table.Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToArray()
            : [ColumnName];

        if (Operator == FilterOperator.IsOneOf)
        {
            var allowed = new HashSet<string>(Values ?? [], StringComparer.Ordinal);
            return row => columns.Any(column => allowed.Contains(CellKey(row[column], culture)));
        }
        bool negate = Operator is FilterOperator.NotContains or FilterOperator.NotEqualTo or FilterOperator.IsEmpty;
        Func<string, bool> test = Operator switch
        {
            FilterOperator.Contains or FilterOperator.NotContains =>
                cell => cell.Contains(Value, StringComparison.CurrentCultureIgnoreCase),
            FilterOperator.EqualTo or FilterOperator.NotEqualTo => CreateEquals(culture),
            FilterOperator.IsEmpty or FilterOperator.IsNotEmpty => cell => !string.IsNullOrWhiteSpace(cell),
            _ => CreateComparison(culture)
        };
        return row => columns.Any(column => test(Convert.ToString(row[column], culture) ?? "")) != negate;
    }

    private Func<string, bool> CreateEquals(CultureInfo culture)
    {
        string expected = Value.Trim();
        if (TryParseNumber(expected, culture, out double number))
            return cell => TryParseNumber(cell, culture, out double actual)
                ? actual == number
                : string.Equals(cell.Trim(), expected, StringComparison.CurrentCultureIgnoreCase);
        return cell => string.Equals(cell.Trim(), expected, StringComparison.CurrentCultureIgnoreCase);
    }

    private Func<string, bool> CreateComparison(CultureInfo culture)
    {
        Func<int, bool> accept = Operator switch
        {
            FilterOperator.GreaterThan => sign => sign > 0,
            FilterOperator.GreaterOrEqual => sign => sign >= 0,
            FilterOperator.LessThan => sign => sign < 0,
            _ => sign => sign <= 0
        };
        string expected = Value.Trim();
        // Compare as numbers when the filter value is a number, otherwise as dates, otherwise as text.
        // Cells that are empty or of a different kind never match a comparison.
        if (TryParseNumber(expected, culture, out double number))
            return cell => TryParseNumber(cell, culture, out double actual) && accept(actual.CompareTo(number));
        if (DateTime.TryParse(expected, culture, DateTimeStyles.None, out DateTime date))
            return cell => DateTime.TryParse(cell.Trim(), culture, DateTimeStyles.None, out DateTime actual) &&
                           accept(actual.CompareTo(date));
        return cell => !string.IsNullOrWhiteSpace(cell) &&
                       accept(Math.Sign(culture.CompareInfo.Compare(cell.Trim(), expected, CompareOptions.IgnoreCase)));
    }

    internal static bool TryParseNumber(string text, CultureInfo culture, out double value)
    {
        string trimmed = text.Trim();
        if (trimmed.EndsWith('%') && double.TryParse(trimmed[..^1], NumberStyle, culture, out double percent))
        {
            value = percent / 100;
            return true;
        }
        return double.TryParse(trimmed, NumberStyle, culture, out value) ||
               double.TryParse(trimmed, NumberStyle, CultureInfo.InvariantCulture, out value);
    }
}
