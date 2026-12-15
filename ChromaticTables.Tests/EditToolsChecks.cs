using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ChromaticTables;

/// <summary>Undo/redo, paste, fill down, insert, totals, find and replace, value filters, column order and Excel export.</summary>
internal static class EditToolsChecks
{
    public static void Run(string directory)
    {
        CheckParsing();
        string views = Path.Combine(directory, "tools-views");
        string xlsx = Path.Combine(directory, "tools-export.xlsx");
        string ods = Path.Combine(directory, "tools-export.ods");
        try { CheckWindow(directory, views, xlsx, ods); }
        finally
        {
            if (File.Exists(xlsx)) File.Delete(xlsx);
            if (File.Exists(ods)) File.Delete(ods);
            if (Directory.Exists(views)) Directory.Delete(views, recursive: true);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Edit tools: " + message);
    }

    private static void CheckParsing()
    {
        var rows = TableViewData.ParseTabSeparated("a\tb\r\n\"two\nlines\"\t\"say \"\"hi\"\"\"\r\n");
        Check(rows.Count == 2 && rows[0].SequenceEqual(["a", "b"]) && rows[1][0] == "two\nlines" && rows[1][1] == "say \"hi\"",
            "clipboard text with quotes and line breaks");
        Check(TableViewData.ParseTabSeparated("x").Single().Single() == "x", "single clipboard value");
        Check(TableViewData.ParseTabSeparated("a\t\r\n").Single().SequenceEqual(["a", ""]), "trailing empty cell");
        Check(WorkbookExport.FormatFor(@"C:\x\Data.ODS") == SaveFormat.Ods && WorkbookExport.FormatFor("a.txt") is null,
            "save format comes from the extension");
        Check(WorkbookExport.TryGetNumber("12.5", CultureInfo.InvariantCulture, out double n) && n == 12.5, "plain number exported as number");
        Check(!WorkbookExport.TryGetNumber("007", CultureInfo.InvariantCulture, out _), "leading zeros stay text");
        Check(!WorkbookExport.TryGetNumber("1,234", CultureInfo.InvariantCulture, out _), "thousands separators stay text");
    }

    private static DataTable Table()
    {
        var table = new DataTable();
        foreach (string name in new[] { "A", "B", "C" }) table.Columns.Add(name, typeof(string));
        table.Rows.Add("Name", "Amount", "Note");
        table.Rows.Add("Alice", "10", "x");
        table.Rows.Add("Bob", "2", "y");
        table.Rows.Add("Cara", "5", "x");
        return table;
    }

    private static string Column(DataTable table, string column) =>
        string.Join(",", table.Rows.Cast<DataRow>().Select(row => Convert.ToString(row[column])));

    private static void Select(DataGrid grid, params (int Row, int Column)[] cells)
    {
        grid.UnselectAllCells();
        grid.UpdateLayout();
        foreach (var (row, column) in cells)
            grid.SelectedCells.Add(new DataGridCellInfo(grid.Items[row], grid.Columns[column]));
        grid.CurrentCell = new DataGridCellInfo(grid.Items[cells[0].Row], grid.Columns[cells[0].Column]);
    }

    private static void CheckWindow(string directory, string views, string xlsx, string ods)
    {
        string source = Path.Combine(directory, "tools.csv");
        DataTable table = Table();
        var sheet = new SheetData("Sheet", table);
        ViewSettingsStore.Save(views, source, new()
        {
            [sheet.Name] = new SheetViewState { FirstRowIsHeader = true, ColumnOrder = ["C", "A", "B"] }
        });
        var window = new MainWindow(views)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000,
            ShowActivated = false, ShowInTaskbar = false
        };
        window.Show();
        window.ApplyWorkbook(new WorkbookData([sheet]), source);
        var grid = (DataGrid)window.FindName("TableGrid");
        Check(grid.Columns[2].DisplayIndex == 0 && grid.Columns[0].DisplayIndex == 1, "saved column order is restored");
        Check(grid.Items.Count == 3, "header row excluded");

        // Undo and redo a cell edit.
        table.Rows[1]["B"] = "99";
        Check(window.CurrentHistory!.CanUndo, "a cell edit can be undone");
        window.UndoOrRedo(undo: true);
        Check((string)table.Rows[1]["B"] == "10", "undo restores the cell");
        window.UndoOrRedo(undo: false);
        Check((string)table.Rows[1]["B"] == "99", "redo reapplies the cell");
        window.UndoOrRedo(undo: true);

        // Delete a row, undo puts it back in place, and later edits of it still undo correctly.
        Select(grid, (1, 0));
        Check(window.DeleteSelectedRows(confirm: false), "delete row");
        Check(Column(table, "A") == "Name,Alice,Cara", "row deleted");
        window.UndoOrRedo(undo: true);
        Check(Column(table, "A") == "Name,Alice,Bob,Cara", "undo restores the deleted row in place");
        table.Rows[2]["A"] = "Bobby";
        window.UndoOrRedo(undo: true);
        Check((string)table.Rows[2]["A"] == "Bob", "editing a restored row can be undone");
        window.UndoOrRedo(undo: false);
        Check((string)table.Rows[2]["A"] == "Bobby", "redo the edit of a restored row");
        window.UndoOrRedo(undo: true);
        Check(!window.CurrentHistory!.CanUndo, "a new edit after undo clears the redo history");
        Select(grid, (1, 0));
        window.DeleteSelectedRows(confirm: false);
        window.UndoOrRedo(undo: true);
        window.UndoOrRedo(undo: false);
        Check(Column(table, "A") == "Name,Alice,Cara", "redo deletes the row again");
        window.UndoOrRedo(undo: true);

        // Insert a row and add a column.
        Select(grid, (0, 0));
        Check(window.InsertRow(below: true) is not null && table.Rows.Count == 5 && (string)table.Rows[2]["A"] == "",
            "insert row below");
        window.UndoOrRedo(undo: true);
        Check(table.Rows.Count == 4, "undo insert row");
        Check(window.AddColumn()?.ColumnName == "D" && grid.Columns.Count == 4, "add column");
        window.UndoOrRedo(undo: true);
        Check(table.Columns.Count == 3 && grid.Columns.Count == 3, "undo add column");

        // Columns are shown in the saved order C, A, B; paste follows what the user sees.
        // Paste a 2x2 block at Alice/A: fills A and B of Alice and Bob, as one undo step.
        Select(grid, (0, 0));
        window.PasteText("p\tq\r\nr\ts\r\n");
        Check(Column(table, "A") == "Name,p,r,Cara" && Column(table, "B") == "Amount,q,s,5", "paste block");
        window.UndoOrRedo(undo: true);
        Check(Column(table, "A") == "Name,Alice,Bob,Cara" && Column(table, "B") == "Amount,10,2,5", "undo paste in one step");

        // A block that doesn't fit adds a row and a column; undo removes both.
        Select(grid, (2, 1)); // Cara/B, the last column shown
        window.PasteText("1\t2\r\n3\t4");
        Check(table.Rows.Count == 5 && table.Columns.Count == 4 && (string)table.Rows[4]["D"] == "4", "paste grows the sheet");
        window.UndoOrRedo(undo: true);
        Check(table.Rows.Count == 4 && table.Columns.Count == 3, "undo paste that grew the sheet");

        // One value pasted into several selected cells fills them all.
        Select(grid, (0, 2), (1, 2));
        window.PasteText("z");
        Check(Column(table, "C") == "Note,z,z,x", "single value fills the selection");
        window.UndoOrRedo(undo: true);

        // Fill down.
        Select(grid, (0, 1), (1, 1), (2, 1));
        window.FillDown();
        Check(Column(table, "B") == "Amount,10,10,10", "fill down copies the top cell");
        window.UndoOrRedo(undo: true);
        Select(grid, (1, 1));
        window.FillDown();
        Check(Column(table, "B") == "Amount,10,10,5", "fill down with one cell copies the cell above");
        window.UndoOrRedo(undo: true);

        // Totals of the selection.
        Select(grid, (0, 1), (1, 1), (2, 1), (0, 0));
        var stats = (TextBlock)window.FindName("SelectionStats");
        Check(stats.Visibility == Visibility.Visible && stats.Text.Contains("Sum 17") && stats.Text.Contains("Count 4") &&
              stats.Text.Contains("Average 5.6667"), $"selection totals: '{stats.Text}'");

        // Find and replace across visible cells.
        ((TextBox)window.FindName("TableFindText")).Text = "x";
        Select(grid, (0, 0));
        // From Alice/A the next cells are Alice/B, then Bob's row, then Cara/C (column C is shown first).
        Check(window.FindInTable(forward: true) && grid.CurrentCell.Item == grid.Items[2] && grid.CurrentCell.Column == grid.Columns[2],
            "find next moves to the matching cell");
        Check(window.FindInTable(forward: true) && grid.CurrentCell.Item == grid.Items[0] &&
              ((TextBlock)window.FindName("FindStatus")).Text.Contains("Wrapped"), "find next wraps around");
        Check(window.FindInTable(forward: false) && grid.CurrentCell.Item == grid.Items[2], "find previous");
        ((TextBox)window.FindName("TableReplaceText")).Text = "done";
        Check(window.ReplaceAllInTable() == 2 && Column(table, "C") == "Note,done,y,done", "replace all");
        window.UndoOrRedo(undo: true);
        Check(Column(table, "C") == "Note,x,y,x", "undo replace all");
        ((CheckBox)window.FindName("FindWholeCell")).IsChecked = true;
        ((TextBox)window.FindName("TableFindText")).Text = "Al";
        Check(!window.FindInTable(forward: true), "whole cell does not match part of a cell");

        // Value-list filter.
        window.AddFilter(TableFilter.OneOf("C", ["x"]));
        Check(grid.Items.Count == 2, "value filter keeps chosen values");
        Click((Button)window.FindName("ClearFilterButton"));

        // Select whole columns and delete them; undo brings them back in place with their values.
        window.SelectColumns("A", "C");
        Check(window.SelectedColumnNames.Order().SequenceEqual(["A", "C"]), "select two columns");
        Check(grid.Columns.First(column => column.SortMemberPath == "A").CellStyle is not null, "selected columns are highlighted");
        Check(window.DeleteSelectedColumns(confirm: false), "delete selected columns");
        Check(table.Columns.Count == 1 && table.Columns[0].ColumnName == "B" && window.SelectedColumnNames.Count == 0,
            "two columns deleted");
        window.UndoOrRedo(undo: true);
        Check(string.Join(",", table.Columns.Cast<DataColumn>().Select(column => column.ColumnName)) == "A,B,C" &&
              Column(table, "A") == "Name,Alice,Bob,Cara" && Column(table, "C") == "Note,x,y,x",
            "undo restores deleted columns with their values");
        window.UndoOrRedo(undo: false);
        Check(table.Columns.Count == 1, "redo deletes the columns again");
        window.UndoOrRedo(undo: true);
        Select(grid, (0, 0));
        Check(window.DeleteSelectedColumns(confirm: false), "delete the column of the selected cell");
        Check(table.Columns.Count == 2 && !table.Columns.Contains("A"), "one column deleted from a cell selection");
        window.UndoOrRedo(undo: true);
        Check(table.Columns.Count == 3, "undo the single column delete");

        // Excel export of all edits.
        table.Rows[2]["B"] = "3.5";
        File.WriteAllText(xlsx, "an older file");
        Check(window.SaveTo(xlsx, SaveFormat.Xlsx), "save as Excel replaces an existing file");
        DataTable exported = WorkbookLoader.Load(xlsx).Sheets[0].Table;
        Check(exported.Rows.Count == 4 && (string)exported.Rows[2]["B"] == "3.5" && (string)exported.Rows[1]["A"] == "Alice",
            "Excel export contains the edited values");
        Check(!((TextBlock)window.FindName("EditStatus")).Text.Contains("UNSAVED"), "saving the workbook clears unsaved edits");

        // Ctrl+S saves again to the same file, now as LibreOffice Calc.
        Check(window.SaveTo(ods, SaveFormat.Ods), "save as ODS");
        table.Rows[1]["B"] = "42";
        Check(((TextBlock)window.FindName("EditStatus")).Text.Contains("UNSAVED"), "a new edit is unsaved");
        Check(window.Save(), "Ctrl+S saves to the last file");
        DataTable fromOds = WorkbookLoader.Load(ods).Sheets[0].Table;
        Check((string)fromOds.Rows[1]["B"] == "42" && (string)fromOds.Rows[2]["B"] == "3.5", "ODS holds the edited values");
        Check(((TextBlock)window.FindName("EditStatus")).Text == "SAVED TO tools-export.ods", "status names the saved file");
        window.Close();
    }

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
}
