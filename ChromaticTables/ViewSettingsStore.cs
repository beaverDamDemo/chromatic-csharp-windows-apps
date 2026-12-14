using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChromaticTables;

internal sealed class SheetViewState
{
    public List<TableSortCriterion> SortCriteria { get; set; } = [];
    public HashSet<string> HiddenColumns { get; set; } = [];
    public Dictionary<string, double> ColumnWidths { get; set; } = [];
    public bool FirstRowIsHeader { get; set; }
    public bool FreezeFirstColumn { get; set; }
    public List<TableFilter> Filters { get; set; } = [];
    /// <summary>Column names in the order the user dragged them into; empty means the file's order.</summary>
    public List<string> ColumnOrder { get; set; } = [];

    // Settings saved before multiple filters existed held a single "contains" filter. Load migrates it into Filters.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FilterColumn { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Filter { get; set; }
}

internal static class ViewSettingsStore
{
    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChromaticTables", "views");

    internal static string SettingsPath(string directory, string filePath)
    {
        string normalized = Path.GetFullPath(filePath).ToUpperInvariant();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
        return Path.Combine(directory, hash + ".json");
    }

    public static Dictionary<string, SheetViewState> Load(string directory, string filePath)
    {
        string path = SettingsPath(directory, filePath);
        string json;
        try { json = File.ReadAllText(path); }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        var result = JsonSerializer.Deserialize<Dictionary<string, SheetViewState>>(json)
            ?? throw new InvalidDataException("The view settings are empty.");
        foreach (SheetViewState state in result.Values)
        {
            if (state is null || state.SortCriteria is null || state.HiddenColumns is null ||
                state.ColumnWidths is null || state.Filters is null ||
                state.Filters.Any(item => item is null || item.Value is null || !Enum.IsDefined(item.Operator) ||
                    item.ColumnName is { Length: 0 } ||
                    (item.Operator == FilterOperator.IsOneOf && (item.ColumnName is null || item.Values is null ||
                        item.Values.Any(value => value is null)))) ||
                state.ColumnOrder is null || state.ColumnOrder.Any(string.IsNullOrEmpty) ||
                state.SortCriteria.Any(item => item is null || string.IsNullOrEmpty(item.ColumnName) ||
                    item.Direction is not (ListSortDirection.Ascending or ListSortDirection.Descending)) ||
                state.ColumnWidths.Any(item => string.IsNullOrEmpty(item.Key) ||
                    !double.IsFinite(item.Value) || item.Value < 1 || item.Value > 10000))
                throw new InvalidDataException("The view settings contain invalid values.");
            if (!string.IsNullOrEmpty(state.Filter))
                state.Filters.Insert(0, new TableFilter(state.FilterColumn, FilterOperator.Contains, state.Filter));
            state.Filter = null;
            state.FilterColumn = null;
        }
        return result;
    }

    public static void Save(string directory, string filePath, Dictionary<string, SheetViewState> states)
    {
        Directory.CreateDirectory(directory);
        string destination = SettingsPath(directory, filePath);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(states), new UTF8Encoding(false));
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
