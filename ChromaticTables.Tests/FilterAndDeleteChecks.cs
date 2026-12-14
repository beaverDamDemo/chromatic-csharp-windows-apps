using System.Data;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ChromaticTables;

internal static class FilterAndDeleteChecks
{
    public static void Run(string directory)
    {
        CheckFilterLogic();
        try { CheckWindow(directory); }
        finally
        {
            string copy = Path.Combine(directory, "filters-deleted.csv");
            if (File.Exists(copy)) File.Delete(copy);
            string views = Path.Combine(directory, "filter-views");
            if (Directory.Exists(views)) Directory.Delete(views, recursive: true);
        }
    }

    private static DataTable SampleTable()
    {
        var table = new DataTable();
        foreach (string name in new[] { "A", "B", "C" })
            table.Columns.Add(name, typeof(string));
        table.Rows.Add("Name", "Amount", "Note");
        table.Rows.Add("Alice", "10", "");
        table.Rows.Add("Bob", "-2", "late");
        table.Rows.Add("Cara", "0", "  ");
        table.Rows.Add("Dan", "0.5", "ok");
        table.Rows.Add("Eve", "n/a", "ok");
        return table;
    }

    private static string Names(IEnumerable<DataRowView> rows) => string.Join(",", rows.Select(row => row["A"]));

    private static void Expect(DataTable table, string expected, string message, params TableFilter[] filters)
    {
        string actual = Names(TableViewData.GetRows(table, [], true, filters));
        if (actual != expected) throw new Exception($"{message}: expected '{expected}', got '{actual}'.");
    }

    private static void CheckFilterLogic()
    {
        DataTable table = SampleTable();
        Expect(table, "Alice,Dan", "greater than 0 compares numbers and skips text",
            new TableFilter("B", FilterOperator.GreaterThan, "0"));
        Expect(table, "Bob,Cara,Dan", "less than 1",
            new TableFilter("B", FilterOperator.LessThan, "1"));
        Expect(table, "Cara,Dan", "several filters all apply",
            new TableFilter("B", FilterOperator.GreaterOrEqual, "0"),
            new TableFilter("B", FilterOperator.LessThan, "1"));
        Expect(table, "Cara", "equals compares numbers", new TableFilter("B", FilterOperator.EqualTo, "0.0"));
        Expect(table, "Alice,Bob,Dan,Eve", "not equal", new TableFilter("B", FilterOperator.NotEqualTo, "0"));
        Expect(table, "Alice,Cara", "whitespace counts as empty", new TableFilter("C", FilterOperator.IsEmpty));
        Expect(table, "Bob,Dan,Eve", "not empty", new TableFilter("C", FilterOperator.IsNotEmpty));
        Expect(table, "Alice,Bob,Cara", "does not contain", new TableFilter("C", FilterOperator.NotContains, "OK"));
        Expect(table, "Eve", "any column contains", new TableFilter(null, FilterOperator.Contains, "n/a"));
        Expect(table, "Alice,Cara,Dan,Eve", "any-column negation means no column matches",
            new TableFilter(null, FilterOperator.NotContains, "late"));
        Expect(table, "Cara,Dan,Eve", "text comparison when the value is not a number",
            new TableFilter("A", FilterOperator.GreaterOrEqual, "c"));
        if (!TableFilter.TryParseNumber("12.5%", CultureInfo.InvariantCulture, out double percent) || percent != 0.125)
            throw new Exception("Percent values are not read as numbers.");
    }

    private static void Click(ButtonBase button) =>
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void CheckWindow(string directory)
    {
        var window = new MainWindow(Path.Combine(directory, "filter-views"))
        {
            // Cell selection needs a realized grid, so show the window, off screen.
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000,
            ShowActivated = false, ShowInTaskbar = false
        };
        window.Show();
        string source = Path.Combine(directory, "filters.csv");
        window.ApplyWorkbook(new WorkbookData([new SheetData("Sheet", SampleTable())]), source);
        var grid = (DataGrid)window.FindName("TableGrid");
        ((CheckBox)window.FindName("HeaderCheck")).IsChecked = true;
        Click((CheckBox)window.FindName("HeaderCheck"));
        if (grid.Items.Count != 5) throw new Exception("Header row was not excluded.");

        // Filter bar: column B, "> greater than", value 0.
        var column = (ComboBox)window.FindName("FilterColumn");
        column.SelectedItem = column.Items.Cast<ComboBoxItem>().First(item => Equals(item.Tag, "B"));
        var op = (ComboBox)window.FindName("FilterOperatorChoice");
        op.SelectedItem = op.Items.Cast<ComboBoxItem>().First(item => Equals(item.Tag, FilterOperator.GreaterThan));
        ((TextBox)window.FindName("FilterText")).Text = "0";
        Click((Button)window.FindName("FilterButton"));
        if (grid.Items.Count != 2) throw new Exception($"Filter bar '> 0' showed {grid.Items.Count} rows.");

        // A quick button adds a second filter on the same column.
        Button lessThanOne = ((WrapPanel)window.FindName("FilterBar")).Children.OfType<Button>()
            .First(button => Equals(button.Tag, "LessThan|1"));
        Click(lessThanOne);
        if (grid.Items.Count != 1 || ((DataRowView)grid.Items[0])["A"].ToString() != "Dan")
            throw new Exception("Two filters did not combine.");

        // "is empty" disables the value box.
        op.SelectedItem = op.Items.Cast<ComboBoxItem>().First(item => Equals(item.Tag, FilterOperator.IsEmpty));
        if (((TextBox)window.FindName("FilterText")).IsEnabled)
            throw new Exception("The value box should be disabled for 'is empty'.");

        var chips = (WrapPanel)window.FindName("ActiveFilterChips");
        if (chips.Children.OfType<Border>().Count() != 2) throw new Exception("Each filter should have its own chip.");
        var removeFirst = (Button)((StackPanel)(chips.Children.OfType<Border>().First()).Child).Children[1];
        Click(removeFirst);
        if (grid.Items.Count != 3 || chips.Children.OfType<Border>().Count() != 1)
            throw new Exception("Removing one filter chip did not keep the other filter.");
        Click((Button)window.FindName("ClearFilterButton"));
        if (grid.Items.Count != 5) throw new Exception("Clear all did not remove every filter.");

        // Hide a column directly (as the header's right-click menu does).
        SheetData sheet = (SheetData)((ComboBox)window.FindName("SheetChoice")).SelectedItem;
        window.SetColumnHidden(sheet, "C", true);
        if (grid.Columns[2].Visibility != Visibility.Collapsed) throw new Exception("Column was not hidden.");

        // Delete rows: select a cell in two different rows.
        grid.UpdateLayout();
        grid.SelectedCells.Add(new DataGridCellInfo(grid.Items[0], grid.Columns[0]));
        grid.SelectedCells.Add(new DataGridCellInfo(grid.Items[2], grid.Columns[0]));
        if (!((Button)window.FindName("DeleteRowsButton")).IsEnabled)
            throw new Exception("Delete rows should be enabled with a selection.");
        if (!window.DeleteSelectedRows(confirm: false)) throw new Exception("Deleting rows failed.");
        if (sheet.Table.Rows.Count != 4 || grid.Items.Count != 3 ||
            string.Join(",", grid.Items.Cast<DataRowView>().Select(row => row["A"])) != "Bob,Dan,Eve")
            throw new Exception("The selected rows were not deleted.");
        if (!((TextBlock)window.FindName("EditStatus")).Text.Contains("UNSAVED"))
            throw new Exception("Deleting rows was not marked as an unsaved edit.");
        string copy = Path.Combine(directory, "filters-deleted.csv");
        if (!window.SaveSheetCopy(sheet, copy) || File.ReadAllLines(copy).Length != 4)
            throw new Exception("The saved copy does not reflect the deleted rows.");
        window.Close();
    }
}
