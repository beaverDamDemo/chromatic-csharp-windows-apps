using System.ComponentModel;
using System.Data;
using System.IO;
using System.Security;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Xml;
using ExcelDataReader.Exceptions;
using Microsoft.Win32;
using Reglet;

namespace ChromaticTables;

public partial class MainWindow : Window
{
    private WorkbookData? workbook;
    private string? filePath;
    private bool loading;
    private bool canSaveViewSettings = true;
    private readonly string viewSettingsDirectory;
    private SheetData? displayedSheet;
    private IReadOnlyList<DataRowView> currentRows = [];
    private readonly Dictionary<SheetData, SheetViewState> sheetViewStates = [];
    private readonly HashSet<SheetData> editedSheets = [];

    public MainWindow() : this(ViewSettingsStore.DefaultDirectory, Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChromaticTables", "theme.txt"))
    {
        Loaded += RunStartupTasks;
    }

    internal MainWindow(string settingsDirectory, string? themePath = null)
    {
        viewSettingsDirectory = settingsDirectory;
        this.themePath = themePath;
        InitializeComponent();
        LoadTheme();
        string[] args = Environment.GetCommandLineArgs();
        if (args.Length == 2)
            Loaded += async (_, _) => await OpenFileAsync(args[1]);
        else if (args.Length > 2)
            Loaded += (_, _) => new ErrorDialog(this, "Open one file at a time.").ShowDialog();
    }

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Supported files (*.csv;*.xlsx;*.ods)|*.csv;*.xlsx;*.ods|CSV files (*.csv)|*.csv|Excel files (*.xlsx)|*.xlsx|LibreOffice Calc files (*.ods)|*.ods",
            Title = "Open a table"
        };
        if (dialog.ShowDialog(this) != true) return;
        if (!ConfirmDiscardEdits()) return;
        await OpenFileAsync(dialog.FileName);
    }

    private async Task OpenFileAsync(string path)
    {
        loading = true;
        Workspace.IsEnabled = false;
        StatusText.Text = "Opening file...";
        try
        {
            WorkbookData loaded = await Task.Run(() => WorkbookLoader.Load(path));
            if (loaded.Sheets.Count == 0) throw new InvalidDataException("This file has no worksheets to display.");
            ApplyWorkbook(loaded, path);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or
                                   FormatException or ArgumentException or SecurityException or XmlException or
                                   DocumentValidationException or ExcelReaderException)
        {
            new ErrorDialog(this, $"Could not open this file:\n{ex.Message}").ShowDialog();
            ShowSheet();
        }
        finally
        {
            loading = false;
            Workspace.IsEnabled = true;
        }
    }

    internal void ApplyWorkbook(WorkbookData loaded, string path)
    {
        SaveCurrentViewSettings();
        Dictionary<string, SheetViewState> savedViews = LoadViewSettings(path);
        workbook = loaded;
        filePath = path;
        displayedSheet = null;
        sheetViewStates.Clear();
        editedSheets.Clear();
        var changedSheets = new List<string>();
        foreach (SheetData sheet in workbook.Sheets)
        {
            if (savedViews.TryGetValue(sheet.Name, out SheetViewState? state))
            {
                if (SanitizeViewState(sheet, state)) changedSheets.Add(sheet.Name);
                sheetViewStates[sheet] = state;
            }
            sheet.Table.RowChanged += (_, args) =>
            {
                if (args.Action != DataRowAction.Change) return;
                editedSheets.Add(sheet);
                UpdateEditStatus();
            };
        }
        bool wasLoading = loading;
        loading = true;
        try
        {
            SheetChoice.ItemsSource = workbook.Sheets;
            SheetChoice.DisplayMemberPath = nameof(SheetData.Name);
            SheetChoice.SelectedIndex = 0;
        }
        finally { loading = wasLoading; }
        ShowSheet();
        if (changedSheets.Count > 0)
            new ErrorDialog(this, $"Some saved view settings referenced columns or rows that no longer exist and were removed for: {string.Join(", ", changedSheets)}.").ShowDialog();
    }

    private void SheetChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loading) return;
        if (displayedSheet is not null && !CommitGridEdits())
        {
            loading = true;
            try { SheetChoice.SelectedItem = displayedSheet; }
            finally { loading = false; }
            return;
        }
        ShowSheet();
    }

    private void ShowSheet()
    {
        if (SheetChoice.SelectedItem is not SheetData sheet)
        {
            StatusText.Text = "No file open";
            return;
        }
        CaptureColumnWidths();
        displayedSheet = sheet;
        TableGrid.ItemsSource = null;
        TableGrid.FrozenColumnCount = 0;
        TableGrid.Columns.Clear();
        SheetViewState state = GetSheetViewState(sheet);
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
        style.Setters.Add(new Setter(TextBlock.MarginProperty, new Thickness(8, 5, 8, 5)));
        foreach (DataColumn column in sheet.Table.Columns)
        {
            string columnName = column.ColumnName;
            TableGrid.Columns.Add(new DataGridTextColumn
            {
                Header = columnName,
                SortMemberPath = columnName,
                Visibility = state.HiddenColumns.Contains(columnName) ? Visibility.Collapsed : Visibility.Visible,
                Binding = new Binding($"[{columnName}]") { Mode = BindingMode.TwoWay },
                Width = new DataGridLength(state.ColumnWidths.TryGetValue(columnName, out double width) ? width : 180),
                ElementStyle = style,
                CanUserSort = false
            });
        }
        ColumnsButton.IsEnabled = sheet.Table.Columns.Count > 0;
        HeaderCheck.IsEnabled = sheet.Table.Rows.Count > 0;
        HeaderCheck.IsChecked = state.FirstRowIsHeader;
        FreezeCheck.IsEnabled = sheet.Table.Columns.Count > 0;
        FreezeCheck.IsChecked = state.FreezeFirstColumn;
        FilterColumn.Items.Clear();
        FilterColumn.Items.Add(new ComboBoxItem { Content = "All columns" });
        foreach (DataColumn column in sheet.Table.Columns)
            FilterColumn.Items.Add(new ComboBoxItem { Content = ColumnMenuLabel(sheet.Table, column.ColumnName), Tag = column.ColumnName });
        FilterColumn.SelectedItem = FilterColumn.Items.Cast<ComboBoxItem>()
            .FirstOrDefault(item => Equals(item.Tag, state.FilterColumn)) ?? FilterColumn.Items[0];
        FilterText.Text = state.Filter;
        FilterColumn.IsEnabled = FilterText.IsEnabled = FilterButton.IsEnabled = sheet.Table.Columns.Count > 0;
        ExportButton.IsEnabled = PrintButton.IsEnabled = CopyButton.IsEnabled =
            SaveCopyButton.IsEnabled = sheet.Table.Columns.Count > 0;
        ApplyFreeze(state);
        UpdateSortView(sheet);
        UpdateEditStatus();
    }

    private SheetViewState GetSheetViewState(SheetData sheet)
    {
        if (!sheetViewStates.TryGetValue(sheet, out SheetViewState? state))
            sheetViewStates.Add(sheet, state = new SheetViewState());
        return state;
    }

    private void UpdateSortView(SheetData sheet)
    {
        SheetViewState state = GetSheetViewState(sheet);
        foreach (DataGridColumn column in TableGrid.Columns)
        {
            int priority = state.SortCriteria.FindIndex(criterion => criterion.ColumnName == column.SortMemberPath);
            string label = GetColumnHeader(sheet, state, column.SortMemberPath);
            if (priority < 0)
            {
                column.Header = label;
                column.SortDirection = null;
                continue;
            }
            TableSortCriterion criterion = state.SortCriteria[priority];
            column.SortDirection = criterion.Direction;
            string arrow = criterion.Direction == ListSortDirection.Ascending ? "↑" : "↓";
            column.Header = $"{label} {arrow}{priority + 1}";
        }

        ClearSortButton.IsEnabled = state.SortCriteria.Count > 0;
        SortDescription.Text = state.SortCriteria.Count == 0
            ? ""
            : "Sort: " + string.Join(" > ", state.SortCriteria.Select((criterion, index) =>
                $"{criterion.ColumnName} {(criterion.Direction == ListSortDirection.Ascending ? "ascending" : "descending")} ({index + 1})"));
        SortDescription.Visibility = state.SortCriteria.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        currentRows = TableViewData.GetRows(sheet.Table, state.SortCriteria, state.FirstRowIsHeader,
            state.FilterColumn, state.Filter);
        TableGrid.ItemsSource = currentRows;
        ClearFilterButton.IsEnabled = state.Filter.Length > 0;
        ActiveFilterChip.Visibility = state.Filter.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        string filterLabel = $"{state.FilterColumn ?? "All columns"}: {state.Filter}";
        ActiveFilterText.Text = filterLabel.Replace('\r', ' ').Replace('\n', ' ');
        ActiveFilterText.ToolTip = filterLabel;
        string warning = sheet.FormattingIncomplete ? "  |  Some number formats are not supported." : "";
        StatusText.Text = $"{Path.GetFileName(filePath)}  |  {currentRows.Count:N0} of " +
            $"{sheet.Table.Rows.Count - (state.FirstRowIsHeader && sheet.Table.Rows.Count > 0 ? 1 : 0):N0} rows  |  " +
            $"{sheet.Table.Columns.Count:N0} columns{warning}";
        StatusText.ToolTip = StatusText.Text;
        UpdateEmptyMessage(sheet);
    }

    private static string GetColumnHeader(SheetData sheet, SheetViewState state, string columnName)
    {
        if (!state.FirstRowIsHeader || sheet.Table.Rows.Count == 0) return columnName;
        string value = Convert.ToString(sheet.Table.Rows[0][columnName]) ?? "";
        return string.IsNullOrWhiteSpace(value) ? columnName : $"{columnName}: {value}";
    }

    private void UpdateEmptyMessage(SheetData sheet)
    {
        if (sheet.Table.Rows.Count == 0)
        {
            EmptyMessage.Text = "This sheet is empty.";
            EmptyMessage.Visibility = Visibility.Visible;
        }
        else if (TableGrid.Columns.All(column => column.Visibility != Visibility.Visible))
        {
            EmptyMessage.Text = "All columns are hidden. Use Columns to show them.";
            EmptyMessage.Visibility = Visibility.Visible;
        }
        else if (currentRows.Count == 0)
        {
            EmptyMessage.Text = GetSheetViewState(sheet).Filter.Length > 0
                ? "No rows match the filter." : "This sheet has no data rows.";
            EmptyMessage.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyMessage.Visibility = Visibility.Collapsed;
        }
    }

    private void TableGrid_ColumnHeader_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not DataGridColumnHeader { Column: DataGridColumn column } ||
            SheetChoice.SelectedItem is not SheetData sheet)
            return;

        e.Handled = true;
        if (!CommitGridEdits()) return;
        SheetViewState state = GetSheetViewState(sheet);
        int existing = state.SortCriteria.FindIndex(criterion => criterion.ColumnName == column.SortMemberPath);
        ListSortDirection direction = existing >= 0 &&
                                      state.SortCriteria[existing].Direction == ListSortDirection.Ascending
            ? ListSortDirection.Descending : ListSortDirection.Ascending;
        if (existing >= 0) state.SortCriteria.RemoveAt(existing);
        state.SortCriteria.Insert(0, new TableSortCriterion(column.SortMemberPath, direction));
        UpdateSortView(sheet);
    }

    private void ClearSort_Click(object sender, RoutedEventArgs e)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet) return;
        if (!CommitGridEdits()) return;
        GetSheetViewState(sheet).SortCriteria.Clear();
        UpdateSortView(sheet);
    }

    private void Columns_Click(object sender, RoutedEventArgs e)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet) return;
        SheetViewState state = GetSheetViewState(sheet);
        var menu = new ContextMenu
        {
            PlacementTarget = ColumnsButton,
            Placement = PlacementMode.Bottom,
            MaxHeight = 480
        };
        var showAll = new MenuItem { Header = "Show all columns" };
        showAll.Click += (_, _) =>
        {
            state.HiddenColumns.Clear();
            foreach (DataGridColumn column in TableGrid.Columns)
                column.Visibility = Visibility.Visible;
            ApplyFreeze(state);
            UpdateEmptyMessage(sheet);
        };
        menu.Items.Add(showAll);
        menu.Items.Add(new Separator());
        foreach (DataGridColumn column in TableGrid.Columns)
        {
            string columnName = column.SortMemberPath;
            var item = new MenuItem
            {
                Header = ColumnMenuLabel(sheet.Table, columnName),
                IsCheckable = true,
                IsChecked = column.Visibility == Visibility.Visible,
                StaysOpenOnClick = true,
                Tag = columnName
            };
            item.Click += ColumnVisibility_Click;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private static string ColumnMenuLabel(DataTable table, string columnName)
    {
        if (table.Rows.Count == 0) return $"Column {columnName}";
        string sample = Convert.ToString(table.Rows[0][columnName]) ?? "";
        if (sample.Length > 36) sample = sample[..33] + "...";
        return string.IsNullOrWhiteSpace(sample)
            ? $"Column {columnName}" : $"Column {columnName}  -  {sample}";
    }

    private void ColumnVisibility_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string columnName } item ||
            SheetChoice.SelectedItem is not SheetData sheet)
            return;

        SheetViewState state = GetSheetViewState(sheet);
        if (item.IsChecked) state.HiddenColumns.Remove(columnName);
        else state.HiddenColumns.Add(columnName);
        DataGridColumn? column = TableGrid.Columns.FirstOrDefault(candidate =>
            candidate.SortMemberPath == columnName);
        if (column is not null)
            column.Visibility = item.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        ApplyFreeze(state);
        UpdateEmptyMessage(sheet);
    }

    private void HeaderCheck_Click(object sender, RoutedEventArgs e)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet) return;
        if (!CommitGridEdits()) return;
        GetSheetViewState(sheet).FirstRowIsHeader = HeaderCheck.IsChecked == true;
        UpdateSortView(sheet);
    }

    private void Filter_Click(object sender, RoutedEventArgs e) => ApplyFilter();

    private void FilterText_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (SheetChoice.SelectedItem is not SheetData sheet) return;
        if (!CommitGridEdits()) return;
        SheetViewState state = GetSheetViewState(sheet);
        state.Filter = FilterText.Text;
        state.FilterColumn = (FilterColumn.SelectedItem as ComboBoxItem)?.Tag as string;
        UpdateSortView(sheet);
    }

    private void ClearFilter_Click(object sender, RoutedEventArgs e)
    {
        FilterText.Clear();
        ApplyFilter();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ApplicationCommands.Copy.CanExecute(null, TableGrid))
                ApplicationCommands.Copy.Execute(null, TableGrid);
        }
        catch (ExternalException ex)
        {
            new ErrorDialog(this, $"Could not copy the selected cells:\n{ex.Message}").ShowDialog();
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || filePath is null) return;
        if (!CommitGridEdits()) return;
        UpdateSortView(sheet);
        string[] columns = VisibleColumnNames();
        if (columns.Length == 0)
        {
            new ErrorDialog(this, "Show at least one column before exporting.").ShowDialog();
            return;
        }
        var dialog = new SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv",
            FileName = Path.GetFileNameWithoutExtension(filePath) + "-view.csv",
            DefaultExt = ".csv",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        WriteCsvCopy(dialog.FileName, columns, currentRows,
            GetSheetViewState(sheet).FirstRowIsHeader ? sheet.Table.Rows[0] : null);
    }

    private string[] VisibleColumnNames() => TableGrid.Columns
        .Where(column => column.Visibility == Visibility.Visible)
        .OrderBy(column => column.DisplayIndex)
        .Select(column => column.SortMemberPath).ToArray();

    private void PrintPreview_Click(object sender, RoutedEventArgs e)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet) return;
        if (!CommitGridEdits()) return;
        UpdateSortView(sheet);
        DataGridColumn[] visibleColumns = TableGrid.Columns
            .Where(column => column.Visibility == Visibility.Visible)
            .OrderBy(column => column.DisplayIndex).ToArray();
        if (visibleColumns.Length == 0)
        {
            new ErrorDialog(this, "Show at least one column before printing.").ShowDialog();
            return;
        }
        SheetViewState state = GetSheetViewState(sheet);
        string[] names = visibleColumns.Select(column => column.SortMemberPath).ToArray();
        string[] headers = names.Select(name => GetColumnHeader(sheet, state, name)).ToArray();
        double[] widths = visibleColumns.Select(column => Math.Max(1, column.ActualWidth)).ToArray();
        new PrintPreviewWindow(this, currentRows, names, headers, widths,
            $"{Path.GetFileName(filePath)} - {sheet.Name}").ShowDialog();
    }

    private void TableGrid_LoadingRow(object sender, DataGridRowEventArgs e)
    {
        if (e.Row.Item is DataRowView row && SheetChoice.SelectedItem is SheetData sheet)
            e.Row.Header = (sheet.Table.Rows.IndexOf(row.Row) + 1).ToString();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control && OpenButton.IsEnabled)
        {
            e.Handled = true;
            Open_Click(sender, e);
        }
    }
}
