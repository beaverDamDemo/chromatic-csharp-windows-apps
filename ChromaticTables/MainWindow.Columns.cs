using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace ChromaticTables;

/// <summary>
/// Whole-column selection: Ctrl+click a header to add or remove a column, Shift+click to select a range,
/// Ctrl+drag or Shift+drag across headers, and Ctrl+Space to select the columns of the selected cells. Selected columns are drawn highlighted instead of
/// selecting each of their cells, which stays fast on sheets with many rows.
/// </summary>
public partial class MainWindow
{
    private readonly List<DataGridColumn> selectedColumns = [];
    private DataGridColumn? columnAnchor;

    internal IReadOnlyList<string> SelectedColumnNames => selectedColumns.Select(column => column.SortMemberPath).ToArray();

    // Pressing on a header selects its column and dragging across headers extends the selection, as in Excel.
    // Ctrl adds to the selection, Shift selects from the anchor. Pressing on a column that is already selected
    // is left to the grid, so the column can be dragged to a new place. Sorting has its own button in the header.
    private List<DataGridColumn>? dragBase;
    private DataGridColumn? dragAnchor, dragLast;
    private double dragHeaderY;

    private void TableGrid_ColumnHeader_MouseDown(object sender, MouseButtonEventArgs e)
    {
        ModifierKeys modifiers = Keyboard.Modifiers;
        bool ctrl = modifiers.HasFlag(ModifierKeys.Control), shift = modifiers.HasFlag(ModifierKeys.Shift);
        if (sender is not DataGridColumnHeader { Column: DataGridColumn column } header ||
            IsInside<Thumb>(e.OriginalSource as DependencyObject, header) || // the edge of a header resizes the column
            IsSortButton(e.OriginalSource, header))
            return;
        if (!(ctrl || shift) && selectedColumns.Contains(column))
            return; // a press on a selected column may start moving it; a plain click then selects only it
        e.Handled = true; // no column move
        if (!CommitGridEdits()) return;
        DataGridColumn[] visible = VisibleColumns();
        if (shift && columnAnchor is not null && visible.Contains(columnAnchor))
        {
            dragAnchor = columnAnchor;
            dragBase = ctrl ? [.. selectedColumns] : [];
        }
        else if (ctrl && selectedColumns.Contains(column))
        {
            columnAnchor = column;
            SetSelectedColumns(selectedColumns.Where(item => item != column).ToArray());
            return;
        }
        else
        {
            columnAnchor = dragAnchor = column;
            dragBase = ctrl ? [.. selectedColumns] : [];
        }
        dragLast = null;
        ExtendColumnDrag(column);
        dragHeaderY = header.TranslatePoint(new Point(0, header.ActualHeight / 2), TableGrid).Y;
        TableGrid.CaptureMouse();
    }

    private void TableGrid_MouseMove(object sender, MouseEventArgs e)
    {
        if (dragBase is null) return;
        // Only the horizontal position matters, so the pointer may wander below the headers.
        Point point = e.GetPosition(TableGrid);
        if (FindAncestor<DataGridColumnHeader>(TableGrid.InputHitTest(new Point(point.X, dragHeaderY)) as DependencyObject)
            is { Column: DataGridColumn column })
            ExtendColumnDrag(column);
    }

    private void TableGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (dragBase is null) return;
        e.Handled = true;
        TableGrid.ReleaseMouseCapture();
        EndColumnDrag();
    }

    internal void EndColumnDrag() => dragBase = null;

    /// <summary>Selects the columns from the drag's anchor to <paramref name="column"/>, plus the ones held with Ctrl.</summary>
    internal void ExtendColumnDrag(DataGridColumn column)
    {
        if (dragBase is null || dragAnchor is null || column == dragLast) return;
        DataGridColumn[] visible = VisibleColumns();
        int from = Array.IndexOf(visible, dragAnchor), to = Array.IndexOf(visible, column);
        if (from < 0 || to < 0) return;
        dragLast = column;
        SetSelectedColumns(dragBase.Concat(visible[Math.Min(from, to)..(Math.Max(from, to) + 1)]));
    }

    /// <summary>For tests: starts a header drag as a Ctrl+press on <paramref name="column"/> would.</summary>
    internal void BeginColumnDrag(DataGridColumn column, bool keepSelection)
    {
        columnAnchor = dragAnchor = column;
        dragBase = keepSelection ? [.. selectedColumns] : [];
        dragLast = null;
        ExtendColumnDrag(column);
    }

    // The header template's only Button is its sort button (the header itself is a ButtonBase, not a Button).
    private static bool IsSortButton(object? source, DependencyObject header) =>
        IsInside<Button>(source as DependencyObject, header);

    /// <summary>A click on a header that the mouse-down handler let through: a selected column that wasn't moved.</summary>
    private void SelectOnlyColumn(DataGridColumn column)
    {
        if (HeaderWasDragged || !CommitGridEdits()) return;
        columnAnchor = column;
        SetSelectedColumns([column]);
    }

    private static bool IsInside<T>(DependencyObject? element, DependencyObject stop) where T : DependencyObject
    {
        for (; element is not null && element != stop; element = VisualTreeHelper.GetParent(element))
            if (element is T) return true;
        return false;
    }

    private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
    {
        for (; element is not null; element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
            if (element is T found) return found;
        return null;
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
            // Clear rather than set null: a null local value also hides the window's header style and the
            // grid's cell style, which carry the header's click handlers and the cell look.
            if (selected) column.HeaderStyle = header; else column.ClearValue(DataGridColumn.HeaderStyleProperty);
            if (selected) column.CellStyle = cell; else column.ClearValue(DataGridColumn.CellStyleProperty);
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

    // ---- Copy whole columns -----------------------------------------------------------------------------

    /// <summary>The selected columns as tab-separated text: the header row (when shown as header) and the visible rows.</summary>
    internal string SelectedColumnsText()
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || selectedColumns.Count == 0) return "";
        string[] names = selectedColumns.OrderBy(column => column.DisplayIndex).Select(column => column.SortMemberPath).ToArray();
        IEnumerable<DataRow> rows = currentRows.Select(view => view.Row);
        if (GetSheetViewState(sheet).FirstRowIsHeader && sheet.Table.Rows.Count > 0) rows = rows.Prepend(sheet.Table.Rows[0]);
        return TableViewData.ToTabSeparated(rows.Select(row => names.Select(name => Convert.ToString(row[name]) ?? "")));
    }

    private void CopySelectedColumns()
    {
        if (!CommitGridEdits()) return;
        try { Clipboard.SetText(SelectedColumnsText()); }
        catch (ExternalException ex)
        {
            new ErrorDialog(this, $"Could not copy the selected columns:\n{ex.Message}").ShowDialog();
        }
    }

    // ---- Insert a column next to another ----------------------------------------------------------------

    /// <summary>
    /// Inserts an empty column left or right of <paramref name="anchor"/> (default: the current cell's column).
    /// Column letters are names, not positions, so the new column takes the next unused letter.
    /// </summary>
    internal DataColumn? InsertColumn(DataGridColumn? anchor, bool right)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || CurrentHistory is not TableHistory history ||
            !CommitGridEdits())
            return null;
        anchor ??= TableGrid.CurrentCell.Column ?? TableGrid.SelectedCells.FirstOrDefault().Column;
        if (anchor is null) return AddColumn();
        DataTable table = sheet.Table;
        int ordinal = table.Columns.IndexOf(anchor.SortMemberPath);
        if (ordinal < 0) return null;
        string name = NextColumnName(table);
        SheetViewState state = GetSheetViewState(sheet);
        int order = state.ColumnOrder.IndexOf(anchor.SortMemberPath);
        if (order >= 0) state.ColumnOrder.Insert(order + (right ? 1 : 0), name); // keeps a reordered layout
        CaptureColumnWidths();
        TableGrid.UnselectAllCells();
        TableGrid.ItemsSource = null;
        DataColumn column = history.AddColumn(name, ordinal + (right ? 1 : 0));
        RefreshAfterDataChange(sheet, columnsChanged: true);
        ShowNewColumn(column);
        return column;
    }
}
