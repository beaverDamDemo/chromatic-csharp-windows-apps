using System.Data;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Chromatic.Updates;
using Microsoft.Win32;

namespace ChromaticTables;

public partial class MainWindow
{
    private readonly Dictionary<SheetData, TableHistory> histories = [];
    private bool headerDragging;
    private DateTime headerDragEnded;

    // ---- History ----------------------------------------------------------------------------------------

    private void CreateHistories()
    {
        histories.Clear();
        foreach (SheetData sheet in workbook?.Sheets ?? [])
        {
            var history = new TableHistory(sheet.Table);
            history.Changed += () =>
            {
                editedSheets.Add(sheet);
                UpdateEditStatus();
                UpdateUndoButtons();
            };
            histories[sheet] = history;
        }
        UpdateUndoButtons();
    }

    internal TableHistory? CurrentHistory =>
        SheetChoice.SelectedItem is SheetData sheet && histories.TryGetValue(sheet, out TableHistory? history) ? history : null;

    private void UpdateUndoButtons()
    {
        TableHistory? history = CurrentHistory;
        UndoButton.IsEnabled = history?.CanUndo == true;
        RedoButton.IsEnabled = history?.CanRedo == true;
        UndoButton.ToolTip = history?.UndoName is string undo ? $"Undo {undo.ToLowerInvariant()} (Ctrl+Z)" : "Undo (Ctrl+Z)";
        RedoButton.ToolTip = history?.RedoName is string redo ? $"Redo {redo.ToLowerInvariant()} (Ctrl+Y)" : "Redo (Ctrl+Y)";
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => UndoOrRedo(undo: true);
    private void Redo_Click(object sender, RoutedEventArgs e) => UndoOrRedo(undo: false);

    internal bool UndoOrRedo(bool undo)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || CurrentHistory is not TableHistory history ||
            !CommitGridEdits())
            return false;
        TableGrid.UnselectAllCells();
        TableGrid.ItemsSource = null; // rows may be removed; the grid must not render them meanwhile
        bool done = undo ? history.Undo() : history.Redo();
        RefreshAfterDataChange(sheet, done && history.LastChangeAffectedColumns);
        return done;
    }

    /// <summary>Redraws the sheet after rows or columns were added, removed or restored.</summary>
    private void RefreshAfterDataChange(SheetData sheet, bool columnsChanged)
    {
        SheetViewState state = GetSheetViewState(sheet);
        if (sheet.Table.Rows.Count == 0) state.FirstRowIsHeader = false;
        if (columnsChanged)
        {
            SanitizeViewState(sheet, state);
            ShowSheet();
        }
        else
        {
            HeaderCheck.IsEnabled = sheet.Table.Rows.Count > 0;
            HeaderCheck.IsChecked = state.FirstRowIsHeader;
            UpdateSortView(sheet);
        }
        UpdateUndoButtons();
    }

    /// <summary>In a short window the big heading is hidden so the table keeps its room; the title bar still names the app.</summary>
    private void Workspace_SizeChanged(object sender, SizeChangedEventArgs e) =>
        TitleBar.Visibility = e.NewSize.Height < 520 ? Visibility.Collapsed : Visibility.Visible;

    // ---- Selection totals -------------------------------------------------------------------------------

    private void UpdateSelectionStats()
    {
        IList<DataGridCellInfo> cells = TableGrid.SelectedCells;
        if (cells.Count < 2)
        {
            SelectionStats.Visibility = Visibility.Collapsed;
            return;
        }
        CultureInfo culture = CultureInfo.CurrentCulture;
        int count = 0, numbers = 0;
        double sum = 0, min = double.MaxValue, max = double.MinValue;
        foreach (DataGridCellInfo cell in cells)
        {
            if (cell.Item is not DataRowView row || cell.Column is null) continue;
            string text = Convert.ToString(row[cell.Column.SortMemberPath], culture) ?? "";
            if (string.IsNullOrWhiteSpace(text)) continue;
            count++;
            if (!TableFilter.TryParseNumber(text, culture, out double value)) continue;
            numbers++;
            sum += value;
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }
        string Format(double value) => value.ToString("#,##0.##########", culture);
        SelectionStats.Text = numbers == 0
            ? $"Count {count:N0}"
            : $"Sum {Format(sum)}    Average {(sum / numbers).ToString("#,##0.####", culture)}    Min {Format(min)}    Max {Format(max)}    Count {count:N0}";
        SelectionStats.Visibility = Visibility.Visible;
    }

    // ---- Paste and fill down ----------------------------------------------------------------------------

    private DataGridColumn[] VisibleColumns() => TableGrid.Columns
        .Where(column => column.Visibility == Visibility.Visible)
        .OrderBy(column => column.DisplayIndex).ToArray();

    /// <summary>Selected cells as (row position in the view, column position among visible columns).</summary>
    private List<(int Row, int Column)> SelectedPositions(DataGridColumn[] columns)
    {
        var rowIndex = new Dictionary<DataRowView, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < currentRows.Count; i++) rowIndex[currentRows[i]] = i;
        var positions = new List<(int, int)>();
        IEnumerable<DataGridCellInfo> cells = TableGrid.SelectedCells.Count > 0
            ? TableGrid.SelectedCells
            : TableGrid.CurrentCell.IsValid ? [TableGrid.CurrentCell] : [];
        foreach (DataGridCellInfo cell in cells)
        {
            int column = Array.IndexOf(columns, cell.Column);
            if (cell.Item is DataRowView row && rowIndex.TryGetValue(row, out int index) && column >= 0)
                positions.Add((index, column));
        }
        return positions;
    }

    private void Paste_Click(object sender, RoutedEventArgs e) => PasteFromClipboard();

    private void PasteFromClipboard()
    {
        string text;
        try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
        catch (ExternalException ex)
        {
            new ErrorDialog(this, $"Could not read the clipboard:\n{ex.Message}").ShowDialog();
            return;
        }
        if (text.Length > 0) PasteText(text);
    }

    /// <summary>
    /// Pastes tab-separated text at the selection. One copied value fills every selected cell; a block starts at
    /// the top-left selected cell and adds rows and columns at the end when it doesn't fit.
    /// </summary>
    internal bool PasteText(string text)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || CurrentHistory is not TableHistory history ||
            !CommitGridEdits())
            return false;
        List<string[]> block = TableViewData.ParseTabSeparated(text);
        if (block.Count == 0) return false;
        DataGridColumn[] columns = VisibleColumns();
        List<(int Row, int Column)> selected = SelectedPositions(columns);
        bool columnsAdded = false, rowsAdded = false;
        using (history.BeginBatch("Paste"))
        {
            if (block is [[string single]] && selected.Count > 1)
            {
                foreach (var (row, column) in selected)
                    currentRows[row][columns[column].SortMemberPath] = single;
            }
            else
            {
                int top = selected.Count > 0 ? selected.Min(item => item.Row) : 0;
                int left = selected.Count > 0 ? selected.Min(item => item.Column) : 0;
                var targetColumns = columns.Select(column => column.SortMemberPath).ToList();
                int width = block.Max(row => row.Length);
                while (left + width > targetColumns.Count)
                {
                    targetColumns.Add(history.AddColumn(NextColumnName(sheet.Table)).ColumnName);
                    columnsAdded = true;
                }
                var targetRows = currentRows.Skip(top).Take(block.Count).Select(view => view.Row).ToList();
                if (targetRows.Count < block.Count)
                {
                    targetRows.AddRange(history.InsertRows(sheet.Table.Rows.Count, block.Count - targetRows.Count));
                    rowsAdded = true;
                }
                for (int r = 0; r < block.Count; r++)
                    for (int c = 0; c < block[r].Length; c++)
                        targetRows[r][targetColumns[left + c]] = block[r][c];
            }
        }
        if (columnsAdded || rowsAdded) RefreshAfterDataChange(sheet, columnsAdded);
        UpdateSelectionStats();
        return true;
    }

    private static string NextColumnName(DataTable table)
    {
        for (int index = table.Columns.Count; ; index++)
        {
            string name = WorkbookLoader.ColumnName(index);
            if (!table.Columns.Contains(name)) return name;
        }
    }

    private void FillDown_Click(object sender, RoutedEventArgs e) => FillDown();

    /// <summary>
    /// Ctrl+D: in each column, copies the top selected cell into the selected cells below it. With one cell
    /// selected in a column, copies the cell above it, as Excel does.
    /// </summary>
    internal bool FillDown()
    {
        if (SheetChoice.SelectedItem is null || CurrentHistory is not TableHistory history || !CommitGridEdits())
            return false;
        DataGridColumn[] columns = VisibleColumns();
        var groups = SelectedPositions(columns).GroupBy(item => item.Column).ToArray();
        if (groups.Length == 0) return false;
        using (history.BeginBatch("Fill down"))
        {
            foreach (var group in groups)
            {
                int[] rows = group.Select(item => item.Row).Distinct().Order().ToArray();
                int source = rows.Length == 1 ? rows[0] - 1 : rows[0];
                if (source < 0) continue;
                string column = columns[group.Key].SortMemberPath;
                object value = currentRows[source][column];
                foreach (int row in rows.Where(row => row != source))
                    currentRows[row][column] = value;
            }
        }
        UpdateSelectionStats();
        return true;
    }

    // ---- Insert rows and columns ------------------------------------------------------------------------

    private void Insert_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = InsertButton, Placement = PlacementMode.Bottom };
        menu.Items.Add(MenuItemFor("Insert row above", () => InsertRow(below: false)));
        menu.Items.Add(MenuItemFor("Insert row below", () => InsertRow(below: true)));
        menu.Items.Add(MenuItemFor("Add row at the end", () => InsertRow(below: true, atEnd: true)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItemFor("Add column at the end", () => AddColumn()));
        menu.IsOpen = true;
    }

    private void InsertRowAbove_Click(object sender, RoutedEventArgs e) => InsertRow(below: false);
    private void InsertRowBelow_Click(object sender, RoutedEventArgs e) => InsertRow(below: true);

    /// <summary>Inserts an empty row next to the current cell's row, or at the end of the sheet.</summary>
    internal DataRow? InsertRow(bool below, bool atEnd = false)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || CurrentHistory is not TableHistory history ||
            !CommitGridEdits())
            return null;
        DataRow? anchor = (TableGrid.CurrentCell.Item as DataRowView)?.Row ??
                          (TableGrid.SelectedCells.FirstOrDefault().Item as DataRowView)?.Row;
        int index = atEnd || anchor is null ? sheet.Table.Rows.Count : sheet.Table.Rows.IndexOf(anchor) + (below ? 1 : 0);
        TableGrid.UnselectAllCells();
        DataRow row = history.InsertRows(index, 1)[0];
        RefreshAfterDataChange(sheet, columnsChanged: false);
        DataRowView? view = currentRows.FirstOrDefault(item => ReferenceEquals(item.Row, row));
        if (view is not null && VisibleColumns().FirstOrDefault() is DataGridColumn first) SelectCell(view, first);
        else StatusText.Text += "  |  The new row is hidden by the filters or the header row setting.";
        return row;
    }

    internal DataColumn? AddColumn()
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || CurrentHistory is not TableHistory history ||
            !CommitGridEdits())
            return null;
        DataColumn column = history.AddColumn(NextColumnName(sheet.Table));
        RefreshAfterDataChange(sheet, columnsChanged: true);
        if (TableGrid.Columns.FirstOrDefault(item => item.SortMemberPath == column.ColumnName) is DataGridColumn added)
            TableGrid.ScrollIntoView(currentRows.FirstOrDefault(), added);
        return column;
    }

    // ---- Column width and order -------------------------------------------------------------------------

    /// <summary>Sizes a column to its contents (at most 600 pixels), like double-clicking a column edge in Excel.</summary>
    internal void AutoFitColumn(DataGridColumn column)
    {
        column.Width = new DataGridLength(1, DataGridLengthUnitType.Auto);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            double width = column.ActualWidth;
            if (double.IsFinite(width) && width > 0)
                column.Width = new DataGridLength(Math.Clamp(width + 4, 40, 600));
        });
    }

    private void TableGrid_ColumnHeaderDragStarted(object sender, DragStartedEventArgs e) => headerDragging = true;

    private void TableGrid_ColumnHeaderDragCompleted(object sender, DragCompletedEventArgs e)
    {
        headerDragging = false;
        headerDragEnded = DateTime.UtcNow;
    }

    /// <summary>True right after a column was dragged, so the header's click doesn't also sort.</summary>
    private bool HeaderWasDragged => headerDragging || DateTime.UtcNow - headerDragEnded < TimeSpan.FromMilliseconds(400);

    private void TableGrid_ColumnReordered(object? sender, DataGridColumnEventArgs e)
    {
        headerDragEnded = DateTime.UtcNow;
        if (displayedSheet is null) return;
        SheetViewState state = GetSheetViewState(displayedSheet);
        state.ColumnOrder = TableGrid.Columns.OrderBy(column => column.DisplayIndex)
            .Select(column => column.SortMemberPath).ToList();
        ApplyFreeze(state);
    }

    private void ApplyColumnOrder(SheetViewState state)
    {
        if (state.ColumnOrder.Count == 0) return;
        var byName = TableGrid.Columns.ToDictionary(column => column.SortMemberPath);
        var ordered = state.ColumnOrder.Where(byName.ContainsKey).Select(name => byName[name])
            .Concat(TableGrid.Columns.Where(column => !state.ColumnOrder.Contains(column.SortMemberPath))).ToList();
        for (int i = 0; i < ordered.Count; i++) ordered[i].DisplayIndex = i;
    }

    // ---- Find and replace -------------------------------------------------------------------------------

    private void Find_Click(object sender, RoutedEventArgs e) => ShowFindPanel(replace: false);

    private void ShowFindPanel(bool replace)
    {
        if (displayedSheet is null) return;
        FindPanel.Visibility = Visibility.Visible;
        TextBox target = replace && TableFindText.Text.Length > 0 ? TableReplaceText : TableFindText;
        target.Focus();
        target.SelectAll();
    }

    private void CloseFind_Click(object sender, RoutedEventArgs e) => CloseFindPanel();

    private void CloseFindPanel()
    {
        FindPanel.Visibility = Visibility.Collapsed;
        FindStatus.Text = "";
        TableGrid.Focus();
    }

    private void TableFindText_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        FindInTable(forward: Keyboard.Modifiers != ModifierKeys.Shift);
    }

    private void FindNext_Click(object sender, RoutedEventArgs e) => FindInTable(forward: true);
    private void FindPrevious_Click(object sender, RoutedEventArgs e) => FindInTable(forward: false);
    private void Replace_Click(object sender, RoutedEventArgs e) => ReplaceCurrent();
    private void ReplaceAll_Click(object sender, RoutedEventArgs e) => ReplaceAllInTable();

    private StringComparison FindComparison =>
        FindMatchCase.IsChecked == true ? StringComparison.CurrentCulture : StringComparison.CurrentCultureIgnoreCase;

    private bool CellMatches(string cell, string query) => FindWholeCell.IsChecked == true
        ? string.Equals(cell.Trim(), query.Trim(), FindComparison)
        : cell.Contains(query, FindComparison);

    private static string CellText(DataRowView row, DataGridColumn column) =>
        Convert.ToString(row[column.SortMemberPath], CultureInfo.CurrentCulture) ?? "";

    /// <summary>Moves to the next (or previous) visible cell containing the search text, wrapping around.</summary>
    internal bool FindInTable(bool forward)
    {
        string query = TableFindText.Text;
        if (query.Length == 0)
        {
            FindStatus.Text = "Enter text to find.";
            return false;
        }
        if (!CommitGridEdits()) return false;
        DataGridColumn[] columns = VisibleColumns();
        int total = currentRows.Count * columns.Length;
        if (total == 0)
        {
            FindStatus.Text = "No visible cells.";
            return false;
        }
        int start = forward ? -1 : total;
        if (TableGrid.CurrentCell is { IsValid: true, Item: DataRowView currentRow } current)
        {
            int row = IndexOfRow(currentRow);
            int column = Array.IndexOf(columns, current.Column);
            if (row >= 0 && column >= 0) start = row * columns.Length + column;
        }
        for (int step = 1; step <= total; step++)
        {
            int position = ((start + (forward ? step : -step)) % total + total) % total;
            DataRowView row = currentRows[position / columns.Length];
            DataGridColumn column = columns[position % columns.Length];
            if (!CellMatches(CellText(row, column), query)) continue;
            SelectCell(row, column);
            bool wrapped = forward ? position <= start : position >= start;
            FindStatus.Text = wrapped && start is >= 0 && start < total ? "Wrapped around." : "";
            return true;
        }
        FindStatus.Text = "No matches in the visible cells.";
        return false;
    }

    private int IndexOfRow(DataRowView row)
    {
        for (int i = 0; i < currentRows.Count; i++)
            if (ReferenceEquals(currentRows[i], row)) return i;
        return -1;
    }

    private string ReplaceInCell(string cell, string query) => FindWholeCell.IsChecked == true
        ? TableReplaceText.Text
        : cell.Replace(query, TableReplaceText.Text, FindComparison);

    internal bool ReplaceCurrent()
    {
        string query = TableFindText.Text;
        if (query.Length == 0 || CurrentHistory is not TableHistory history || !CommitGridEdits()) return false;
        if (TableGrid.CurrentCell is { IsValid: true, Item: DataRowView row, Column: DataGridColumn column } &&
            CellMatches(CellText(row, column), query))
        {
            using (history.BeginBatch("Replace"))
                row[column.SortMemberPath] = ReplaceInCell(CellText(row, column), query);
            UpdateSelectionStats();
        }
        return FindInTable(forward: true);
    }

    /// <summary>Replaces the search text in every visible cell (filtered-out rows and hidden columns are left alone).</summary>
    internal int ReplaceAllInTable()
    {
        string query = TableFindText.Text;
        if (query.Length == 0)
        {
            FindStatus.Text = "Enter text to find.";
            return 0;
        }
        if (SheetChoice.SelectedItem is not SheetData sheet || CurrentHistory is not TableHistory history ||
            !CommitGridEdits())
            return 0;
        DataGridColumn[] columns = VisibleColumns();
        int changed = 0;
        using (history.BeginBatch("Replace all"))
        {
            foreach (DataRowView row in currentRows)
                foreach (DataGridColumn column in columns)
                {
                    string text = CellText(row, column);
                    if (!CellMatches(text, query)) continue;
                    string replaced = ReplaceInCell(text, query);
                    if (replaced == text) continue;
                    row[column.SortMemberPath] = replaced;
                    changed++;
                }
        }
        if (changed > 0) UpdateSortView(sheet);
        FindStatus.Text = changed == 0 ? "No matches in the visible cells." : $"Replaced in {changed:N0} cell{(changed == 1 ? "" : "s")}.";
        return changed;
    }

    private void SelectCell(DataRowView row, DataGridColumn column)
    {
        var cell = new DataGridCellInfo(row, column);
        TableGrid.UnselectAllCells();
        TableGrid.CurrentCell = cell;
        TableGrid.SelectedCells.Add(cell);
        TableGrid.ScrollIntoView(row, column);
    }

    // ---- Value-list filter ------------------------------------------------------------------------------

    /// <summary>Excel-style checkbox list of a column's distinct values.</summary>
    private void ShowValueFilter(SheetData sheet, string columnName)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        SheetViewState state = GetSheetViewState(sheet);
        IEnumerable<DataRow> rows = sheet.Table.Rows.Cast<DataRow>().Skip(state.FirstRowIsHeader ? 1 : 0);
        Dictionary<string, int> counts = rows.GroupBy(row => TableFilter.CellKey(row[columnName], culture), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        List<string> values = SortValues(counts.Keys, culture);
        TableFilter? existing = state.Filters.FirstOrDefault(filter =>
            filter.Operator == FilterOperator.IsOneOf && filter.ColumnName == columnName);
        var chosen = new HashSet<string>(existing?.Values ?? values, StringComparer.Ordinal);

        const int MaxShown = 1000;
        var search = new TextBox { Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 12, 0, 6) };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search values");
        var list = new StackPanel();
        var note = new TextBlock { FontSize = 11, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
        note.SetResourceReference(TextBlock.ForegroundProperty, "MutedForeground");
        List<string> Matching() => values.Where(value =>
            search.Text.Length == 0 || (value.Length == 0 ? "(Empty)" : value).Contains(search.Text, StringComparison.CurrentCultureIgnoreCase)).ToList();
        void Rebuild()
        {
            list.Children.Clear();
            List<string> matching = Matching();
            foreach (string value in matching.Take(MaxShown))
            {
                var box = new CheckBox
                {
                    Content = $"{(value.Length == 0 ? "(Empty)" : value)}   ({counts[value]:N0})",
                    IsChecked = chosen.Contains(value), Margin = new Thickness(0, 2, 0, 2)
                };
                box.SetResourceReference(Control.ForegroundProperty, "ShellForeground");
                box.Checked += (_, _) => chosen.Add(value);
                box.Unchecked += (_, _) => chosen.Remove(value);
                list.Children.Add(box);
            }
            note.Text = matching.Count > MaxShown
                ? $"Showing {MaxShown:N0} of {matching.Count:N0} values. Type to narrow the list."
                : $"{counts.Count:N0} distinct value{(counts.Count == 1 ? "" : "s")}.";
        }
        search.TextChanged += (_, _) => Rebuild();
        Rebuild();

        Button LinkButton(string text, bool check)
        {
            var button = new Button { Content = text, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 6) };
            button.Click += (_, _) =>
            {
                foreach (string value in Matching()) { if (check) chosen.Add(value); else chosen.Remove(value); }
                Rebuild();
            };
            return button;
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(LinkButton("Select all", true));
        buttons.Children.Add(LinkButton("Select none", false));
        var panel = new StackPanel();
        panel.Children.Add(search);
        panel.Children.Add(buttons);
        panel.Children.Add(new ScrollViewer { Content = list, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        panel.Children.Add(note);
        search.Loaded += (_, _) => search.Focus();

        string label = GetColumnHeader(sheet, state, columnName);
        if (ThemedDialog.Show(this, ApplyDialogTheme, $"Filter {label}",
                "Show only rows whose value is checked. Search, then use Select all or Select none to change many at once.",
                panel, "Cancel", "Apply") != 1)
            return;
        if (chosen.Count == 0)
        {
            new ErrorDialog(this, "Check at least one value, or use Clear all to remove the filters.").ShowDialog();
            return;
        }
        if (!CommitGridEdits()) return;
        if (existing is not null) state.Filters.Remove(existing);
        if (counts.Keys.All(chosen.Contains)) UpdateSortView(sheet); // everything checked: no filter needed
        else AddFilter(TableFilter.OneOf(columnName, values.Where(chosen.Contains)));
    }

    private static List<string> SortValues(IEnumerable<string> values, CultureInfo culture)
    {
        List<string> list = values.ToList();
        var numbers = new Dictionary<string, double>(StringComparer.Ordinal);
        bool allNumbers = list.Where(value => value.Length > 0).All(value =>
        {
            bool ok = TableFilter.TryParseNumber(value, culture, out double number);
            numbers[value] = number;
            return ok;
        });
        return allNumbers
            ? list.OrderBy(value => value.Length > 0).ThenBy(value => value.Length == 0 ? 0 : numbers[value]).ToList()
            : list.OrderBy(value => value.Length > 0).ThenBy(value => value, StringComparer.Create(culture, true)).ToList();
    }

    // ---- Save as Excel ----------------------------------------------------------------------------------

    private void SaveExcel_Click(object sender, RoutedEventArgs e)
    {
        if (workbook is null || filePath is null || !CommitGridEdits()) return;
        var dialog = new SaveFileDialog
        {
            Title = "Save all sheets as a new Excel workbook",
            Filter = "Excel workbook (*.xlsx)|*.xlsx",
            FileName = Path.GetFileNameWithoutExtension(filePath) + "-edited.xlsx",
            DefaultExt = ".xlsx",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        SaveWorkbookAsExcel(dialog.FileName);
    }

    internal bool SaveWorkbookAsExcel(string path)
    {
        if (workbook is null) return false;
        IReadOnlyList<SheetData> sheets = workbook.Sheets;
        CultureInfo culture = CultureInfo.CurrentCulture;
        bool saved = WriteNewFile(path, stream =>
            Task.Run(() => XlsxExport.WriteAsync(sheets, stream, culture)).GetAwaiter().GetResult(), requireNew: false);
        if (saved)
        {
            editedSheets.Clear();
            UpdateEditStatus();
        }
        return saved;
    }
}
