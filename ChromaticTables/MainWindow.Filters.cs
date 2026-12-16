using System.ComponentModel;
using System.Data;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace ChromaticTables;

public partial class MainWindow
{
    private void FillFilterOperators()
    {
        if (FilterOperatorChoice.Items.Count > 0) return;
        foreach (var (op, label) in TableFilter.Operators)
            FilterOperatorChoice.Items.Add(new ComboBoxItem { Content = label, Tag = op });
        FilterOperatorChoice.SelectedIndex = 0;
    }

    private FilterOperator SelectedOperator =>
        (FilterOperatorChoice.SelectedItem as ComboBoxItem)?.Tag is FilterOperator op ? op : FilterOperator.Contains;

    private string? SelectedFilterColumn => (FilterColumn.SelectedItem as ComboBoxItem)?.Tag as string;

    private void FilterOperator_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateFilterInputs();

    private void UpdateFilterInputs()
    {
        bool hasColumns = displayedSheet is { Table.Columns.Count: > 0 };
        FilterColumn.IsEnabled = FilterOperatorChoice.IsEnabled = FilterButton.IsEnabled = hasColumns;
        foreach (Button quick in FilterBar.Children.OfType<Button>().Where(button => button.Tag is string))
            quick.IsEnabled = hasColumns;
        FilterText.IsEnabled = hasColumns && TableFilter.NeedsValue(SelectedOperator);
    }

    private void Filter_Click(object sender, RoutedEventArgs e) => AddFilterFromInputs();

    private void FilterText_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        AddFilterFromInputs();
    }

    private void AddFilterFromInputs()
    {
        FilterOperator op = SelectedOperator;
        string value = TableFilter.NeedsValue(op) ? FilterText.Text : "";
        if (TableFilter.NeedsValue(op) && value.Trim().Length == 0)
        {
            FilterText.Focus();
            return;
        }
        if (AddFilter(new TableFilter(SelectedFilterColumn, op, value)))
            FilterText.Clear();
    }

    private void QuickFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        string[] parts = tag.Split('|', 2);
        if (!Enum.TryParse(parts[0], out FilterOperator op)) return;
        AddFilter(new TableFilter(SelectedFilterColumn, op, parts.Length > 1 ? parts[1] : ""));
    }

    /// <summary>Adds a filter to the current sheet. All filters must match for a row to show.</summary>
    internal bool AddFilter(TableFilter filter)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || !CommitGridEdits()) return false;
        SheetViewState state = GetSheetViewState(sheet);
        if (!state.Filters.Contains(filter)) state.Filters.Add(filter);
        UpdateSortView(sheet);
        return true;
    }

    private void RemoveFilter(TableFilter filter)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || !CommitGridEdits()) return;
        GetSheetViewState(sheet).Filters.Remove(filter);
        UpdateSortView(sheet);
    }

    private void ClearFilter_Click(object sender, RoutedEventArgs e)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || !CommitGridEdits()) return;
        GetSheetViewState(sheet).Filters.Clear();
        UpdateSortView(sheet);
    }

    private void UpdateFilterChips(SheetData sheet, SheetViewState state)
    {
        foreach (Border chip in ActiveFilterChips.Children.OfType<Border>().ToArray())
            ActiveFilterChips.Children.Remove(chip);
        int insertAt = ActiveFilterChips.Children.IndexOf(ClearFilterButton);
        foreach (TableFilter filter in state.Filters)
        {
            string column = filter.ColumnName is null ? "Any column" : GetColumnHeader(sheet, state, filter.ColumnName);
            string text = filter.Describe(column).Replace('\r', ' ').Replace('\n', ' ');
            var remove = new Button
            {
                Content = "×", Margin = new Thickness(5, 0, 0, 0), Padding = new Thickness(5, 0, 5, 0),
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
                Foreground = ChipForeground, ToolTip = "Remove this filter"
            };
            AutomationProperties.SetName(remove, "Remove filter " + text);
            remove.Click += (_, _) => RemoveFilter(filter);
            ActiveFilterChips.Children.Insert(insertAt++, new Border
            {
                Background = ChipBackground, BorderBrush = ChipBorder, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(9, 2, 3, 2),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = text, ToolTip = text, MaxWidth = 220, VerticalAlignment = VerticalAlignment.Center,
                            Foreground = ChipForeground, TextTrimming = TextTrimming.CharacterEllipsis
                        },
                        remove
                    }
                }
            });
        }
        ClearFilterButton.IsEnabled = state.Filters.Count > 0;
        ActiveFilterChips.Visibility = state.Filters.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static readonly Brush ChipBackground = Frozen("#EDE5F7");
    private static readonly Brush ChipBorder = Frozen("#C8B9DA");
    private static readonly Brush ChipForeground = Frozen("#44345F");

    private static Brush Frozen(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    private void TableGrid_ColumnHeader_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGridColumnHeader { Column: DataGridColumn column } header ||
            SheetChoice.SelectedItem is not SheetData sheet)
            return;
        e.Handled = true; // keeps the grid's own Copy/Delete menu from opening
        string columnName = column.SortMemberPath;
        var menu = new ContextMenu { PlacementTarget = header, Placement = PlacementMode.MousePoint };

        menu.Items.Add(MenuItemFor("Sort ascending", () => SortByColumn(sheet, column, ListSortDirection.Ascending)));
        menu.Items.Add(MenuItemFor("Sort descending", () => SortByColumn(sheet, column, ListSortDirection.Descending)));
        menu.Items.Add(new Separator());
        bool inSelection = selectedColumns.Contains(column);
        if (inSelection && selectedColumns.Count > 1)
            menu.Items.Add(MenuItemFor($"Delete {selectedColumns.Count} selected columns", () => DeleteSelectedColumns()));
        else
        {
            if (!inSelection)
                menu.Items.Add(MenuItemFor("Select this column", () =>
                {
                    columnAnchor = column;
                    SetSelectedColumns(selectedColumns.Append(column));
                }));
            menu.Items.Add(MenuItemFor("Delete this column", () => DeleteColumns([column], confirm: true)));
        }
        if (selectedColumns.Count > 0)
            menu.Items.Add(MenuItemFor(selectedColumns.Count == 1 ? "Copy selected column" : $"Copy {selectedColumns.Count} selected columns",
                CopySelectedColumns));
        menu.Items.Add(MenuItemFor("Insert column left", () => InsertColumn(column, right: false)));
        menu.Items.Add(MenuItemFor("Insert column right", () => InsertColumn(column, right: true)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItemFor("Filter by values...", () => ShowValueFilter(sheet, columnName)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItemFor("Hide this column", () => SetColumnHidden(sheet, columnName, true)));
        if (GetSheetViewState(sheet).HiddenColumns.Count > 0)
            menu.Items.Add(MenuItemFor("Show all columns", () => ShowAllColumns(sheet)));
        menu.Items.Add(MenuItemFor("Auto-fit width", () => AutoFitColumn(column)));
        menu.Items.Add(MenuItemFor("Auto-fit all columns", () =>
        {
            foreach (DataGridColumn each in TableGrid.Columns.Where(item => item.Visibility == Visibility.Visible))
                AutoFitColumn(each);
        }));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItemFor("Show only rows where this is empty",
            () => AddFilter(new TableFilter(columnName, FilterOperator.IsEmpty))));
        menu.Items.Add(MenuItemFor("Show only rows where this is not empty",
            () => AddFilter(new TableFilter(columnName, FilterOperator.IsNotEmpty))));
        menu.Items.Add(MenuItemFor("Greater than 0",
            () => AddFilter(new TableFilter(columnName, FilterOperator.GreaterThan, "0"))));
        menu.Items.Add(MenuItemFor("Less than 0",
            () => AddFilter(new TableFilter(columnName, FilterOperator.LessThan, "0"))));
        menu.Items.Add(MenuItemFor("Other filter on this column...", () =>
        {
            FilterColumn.SelectedItem = FilterColumn.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(item => Equals(item.Tag, columnName)) ?? FilterColumn.SelectedItem;
            (FilterText.IsEnabled ? FilterText : (Control)FilterOperatorChoice).Focus();
        }));
        menu.IsOpen = true;
    }

    private static MenuItem MenuItemFor(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void TableGrid_SelectedCellsChanged(object sender, SelectedCellsChangedEventArgs e)
    {
        if (e.AddedCells.Count > 0 && selectedColumns.Count > 0)
        {
            // Clicking cells ends a whole-column selection.
            selectedColumns.Clear();
            ShowColumnSelection();
            return;
        }
        UpdateDeleteButtons();
        if (selectedColumns.Count == 0) UpdateSelectionStats();
    }

    private void TableGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || Keyboard.Modifiers != ModifierKeys.None) return;
        // While a cell is being edited, Delete edits the text as usual.
        if (e.OriginalSource is TextBox) return;
        e.Handled = true;
        DeleteSelectedRows();
    }

    private void DeleteRows_Click(object sender, RoutedEventArgs e) => DeleteSelectedRows();

    /// <summary>Removes every row that has a selected cell. The source file is never changed.</summary>
    internal bool DeleteSelectedRows(bool confirm = true)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || !CommitGridEdits()) return false;
        DataRow[] rows = TableGrid.SelectedCells
            .Select(cell => cell.Item).OfType<DataRowView>()
            .Select(view => view.Row).Where(row => row.RowState != DataRowState.Detached)
            .Distinct().ToArray();
        if (rows.Length == 0)
        {
            new ErrorDialog(this, "Select the rows to delete first: click a row number, or select cells in those rows.").ShowDialog();
            return false;
        }
        string what = rows.Length == 1 ? "this row" : $"these {rows.Length:N0} rows";
        if (confirm && MessageBox.Show(this,
                $"Delete {what} from the sheet?\n\nYou can undo this with Ctrl+Z. The original file is not changed.",
                "Delete rows", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return false;

        TableGrid.UnselectAllCells();
        TableGrid.ItemsSource = null; // the grid must not render rows while they are being removed
        histories[sheet].DeleteRows(rows); // Ctrl+Z brings them back
        RefreshAfterDataChange(sheet, columnsChanged: false);
        return true;
    }
}
