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

    public static async Task WriteAsync(IReadOnlyList<SheetData> sheets, Stream destination, CultureInfo culture,
        SaveFormat format)
    {
        if (format == SaveFormat.Csv) throw new ArgumentException("A CSV file holds one sheet; write it with TableViewData.WriteCsv.", nameof(format));
        var workbook = new Workbook();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SheetData sheet in sheets)
        {
            Worksheet worksheet = workbook.AddWorksheet(SheetName(sheet.Name, usedNames));
            DataTable table = sheet.Table;
            for (int r = 0; r < table.Rows.Count; r++)
            {
                DataRow row = table.Rows[r];
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    string text = Convert.ToString(row[c], culture) ?? "";
                    if (text.Length == 0) continue;
                    WorksheetCell cell = worksheet.Cell(r + 1, c + 1);
                    if (TryGetNumber(text, culture, out double number)) cell.Value = number;
                    else cell.Value = text;
                }
            }
        }
        if (format == SaveFormat.Ods) await new OdsWorkbookWriter().WriteAsync(workbook, destination);
        else await new XlsxWorkbookWriter().WriteAsync(workbook, destination);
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
