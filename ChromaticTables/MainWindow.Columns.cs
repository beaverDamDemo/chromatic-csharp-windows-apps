using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ChromaticTables;

/// <summary>
/// Whole-column selection: Ctrl+click a header to add or remove a column, Shift+click to select a range, and
/// Ctrl+Space to select the columns of the selected cells. Selected columns are drawn highlighted instead of
/// selecting each of their cells, which stays fast on sheets with many rows.
/// </summary>
public partial class MainWindow
{
    private readonly List<DataGridColumn> selectedColumns = [];
    private DataGridColumn? columnAnchor;

    internal IReadOnlyList<string> SelectedColumnNames => selectedColumns.Select(column => column.SortMemberPath).ToArray();

    /// <summary>Handles a Ctrl or Shift click on a column header.</summary>
    private void SelectColumnFromHeader(DataGridColumn column, ModifierKeys modifiers)
    {
        if (!CommitGridEdits()) return;
        bool ctrl = modifiers.HasFlag(ModifierKeys.Control);
        DataGridColumn[] visible = VisibleColumns();
        int anchor = columnAnchor is null ? -1 : Array.IndexOf(visible, columnAnchor);
        int clicked = Array.IndexOf(visible, column);
        if (clicked < 0) return;
        var next = new List<DataGridColumn>(ctrl ? selectedColumns : []);
        if (modifiers.HasFlag(ModifierKeys.Shift) && anchor >= 0)
        {
            next.AddRange(visible[Math.Min(anchor, clicked)..(Math.Max(anchor, clicked) + 1)]);
        }
        else
        {
            if (!next.Remove(column)) next.Add(column);
            columnAnchor = column;
        }
        SetSelectedColumns(next);
    }

    /// <summary>Ctrl+Space: selects the whole columns of the selected cells.</summary>
    private void SelectColumnsOfSelectedCells()
    {
        DataGridColumn[] columns = TableGrid.SelectedCells.Select(cell => cell.Column)
            .Append(TableGrid.CurrentCell.Column).OfType<DataGridColumn>().ToArray();
        if (columns.Length == 0 || !CommitGridEdits()) return;
        columnAnchor = TableGrid.CurrentCell.Column ?? columns[0];
        SetSelectedColumns(columns);
    }

    /// <summary>Selects these columns, by name, as Ctrl+click on their headers would.</summary>
    internal void SelectColumns(params string[] names) => SetSelectedColumns(
        TableGrid.Columns.Where(column => names.Contains(column.SortMemberPath)));

    private void SetSelectedColumns(IEnumerable<DataGridColumn> columns)
    {
        DataGridColumn[] chosen = columns.Distinct().Where(column => column.Visibility == Visibility.Visible).ToArray();
        // Cell and column selection are separate: picking columns clears the cell selection, and the reverse.
        if (chosen.Length > 0) TableGrid.UnselectAllCells();
        selectedColumns.Clear();
        selectedColumns.AddRange(chosen);
        ShowColumnSelection();
    }

    private void ClearColumnSelection()
    {
        if (selectedColumns.Count == 0) return;
        selectedColumns.Clear();
        ShowColumnSelection();
    }

    private void ShowColumnSelection()
    {
        var header = (Style)FindResource("SelectedColumnHeader");
        var cell = (Style)FindResource("SelectedColumnCell");
        foreach (DataGridColumn column in TableGrid.Columns)
        {
            bool selected = selectedColumns.Contains(column);
            column.HeaderStyle = selected ? header : null;
            column.CellStyle = selected ? cell : null;
        }
        UpdateDeleteButtons();
        if (selectedColumns.Count > 0)
        {
            SelectionStats.Text = selectedColumns.Count == 1 ? "1 column selected" : $"{selectedColumns.Count:N0} columns selected";
            SelectionStats.Visibility = Visibility.Visible;
        }
        else UpdateSelectionStats();
    }

    private void UpdateDeleteButtons()
    {
        bool cells = TableGrid.SelectedCells.Count > 0;
        DeleteRowsButton.IsEnabled = DeleteRowsMenuItem.IsEnabled = cells;
        DeleteColumnsButton.IsEnabled = DeleteColumnsMenuItem.IsEnabled = cells || selectedColumns.Count > 0;
    }

    private void DeleteColumns_Click(object sender, RoutedEventArgs e) => DeleteSelectedColumns();

    /// <summary>
    /// Removes the selected columns, or, when no whole column is selected, every column that has a selected cell.
    /// Ctrl+Z brings them back. The source file is never changed.
    /// </summary>
    internal bool DeleteSelectedColumns(bool confirm = true) =>
        DeleteColumns(selectedColumns.Count > 0
            ? selectedColumns
            : TableGrid.SelectedCells.Select(cell => cell.Column).OfType<DataGridColumn>(), confirm);

    private bool DeleteColumns(IEnumerable<DataGridColumn> chosen, bool confirm)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || !CommitGridEdits()) return false;
        string[] names = chosen.Distinct().OrderBy(column => column.DisplayIndex)
            .Select(column => column.SortMemberPath).Where(sheet.Table.Columns.Contains).ToArray();
        if (names.Length == 0)
        {
            new ErrorDialog(this, "Select the columns to delete first: Ctrl+click or Shift+click column headers, " +
                                  "or select cells in those columns.").ShowDialog();
            return false;
        }
        SheetViewState state = GetSheetViewState(sheet);
        string list = string.Join(", ", names.Take(8).Select(name => GetColumnHeader(sheet, state, name))) +
                      (names.Length > 8 ? $" and {names.Length - 8:N0} more" : "");
        string what = names.Length == 1 ? $"column {list}" : $"these {names.Length:N0} columns ({list})";
        if (confirm && MessageBox.Show(this,
                $"Delete {what} from the sheet?\n\nYou can undo this with Ctrl+Z. The original file is not changed.",
                "Delete columns", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return false;

        CaptureColumnWidths();
        TableGrid.UnselectAllCells();
        selectedColumns.Clear();
        columnAnchor = null;
        TableGrid.ItemsSource = null; // the grid must not render cells of removed columns
        histories[sheet].DeleteColumns(names);
        RefreshAfterDataChange(sheet, columnsChanged: true);
        return true;
    }
}
