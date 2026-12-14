using System.ComponentModel;
using System.Data;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ChromaticTables;

internal static class EditingWorkflowChecks
{
    public static void Run(string directory)
    {
        string source = Path.Combine(directory, "editing.csv");
        string copy = Path.Combine(directory, "edited-copy.csv");
        string settings = Path.Combine(directory, "views");
        string settingsPath = ViewSettingsStore.SettingsPath(settings, source);
        const string original = "Name,Amount\r\nAlice,10\r\nBob,2\r\n";
        try
        {
            File.WriteAllText(source, original);
            WorkbookData loaded = WorkbookLoader.Load(source);
            SheetData sheet = loaded.Sheets[0];
            ViewSettingsStore.Save(settings, source, new()
            {
                [sheet.Name] = new SheetViewState
                {
                    FirstRowIsHeader = true,
                    FreezeFirstColumn = true,
                    // The single-filter format saved by older versions; loading migrates it.
                    FilterColumn = "A",
                    Filter = "alice",
                    HiddenColumns = ["A"],
                    ColumnWidths = new() { ["B"] = 250 },
                    SortCriteria = [new TableSortCriterion("B", ListSortDirection.Descending)]
                }
            });
            var window = new MainWindow(settings);
            window.ApplyWorkbook(loaded, source);
            var grid = (DataGrid)window.FindName("TableGrid");
            if (grid.Items.Count != 1 || grid.Columns[0].Visibility != Visibility.Collapsed ||
                grid.FrozenColumnCount != 2 || grid.Columns[1].Width.Value != 250 ||
                grid.Columns[1].SortDirection != ListSortDirection.Descending)
                throw new Exception($"Saved sheet view was not restored: rows={grid.Items.Count}, visibility={grid.Columns[0].Visibility}, frozen={grid.FrozenColumnCount}, index={grid.Columns[1].DisplayIndex}, check={((CheckBox)window.FindName("FreezeCheck")).IsChecked}, width={grid.Columns[1].Width.Value}.");
            var row = (DataRowView)grid.Items[0];
            row.BeginEdit();
            row["B"] = "cancelled";
            row.CancelEdit();
            if (((TextBlock)window.FindName("EditStatus")).Text.Contains("UNSAVED"))
                throw new Exception("Cancelling an edit incorrectly marked the sheet unsaved.");
            row.BeginEdit();
            var editBox = new TextBox { DataContext = grid.Items[0] };
            BindingOperations.SetBinding(editBox, TextBox.TextProperty, ((DataGridTextColumn)grid.Columns[1]).Binding);
            editBox.Text = "99";
            editBox.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            row.EndEdit();
            if ((string)sheet.Table.Rows[1]["B"] != "99")
                throw new Exception("Editing did not update the cell value.");
            if (!((TextBlock)window.FindName("EditStatus")).Text.Contains("UNSAVED"))
                throw new Exception("A cell edit was not marked unsaved.");
            if (!window.SaveSheetCopy(sheet, copy))
                throw new Exception("Saving an edited sheet copy failed.");
            WorkbookData copied = WorkbookLoader.Load(copy);
            DataTable copyTable = copied.Sheets[0].Table;
            if (copyTable.Rows.Count != 3 || copyTable.Columns.Count != 2 ||
                (string)copyTable.Rows[1]["B"] != "99" || File.ReadAllText(source) != original)
                throw new Exception("Sheet copy did not preserve all rows and columns or changed the source.");
            if (((TextBlock)window.FindName("EditStatus")).Text.Contains("UNSAVED"))
                throw new Exception("Saving the sheet copy did not clear its unsaved indicator.");
            grid.Columns[1].Width = new DataGridLength(310);
            window.Close();

            var reopened = new MainWindow(settings);
            reopened.ApplyWorkbook(WorkbookLoader.Load(source), source);
            var restoredGrid = (DataGrid)reopened.FindName("TableGrid");
            if (restoredGrid.Items.Count != 1 || restoredGrid.Columns[0].Visibility != Visibility.Collapsed ||
                restoredGrid.FrozenColumnCount != 2 || restoredGrid.Columns[1].Width.Value != 310 ||
                ((WrapPanel)reopened.FindName("ActiveFilterChips")).Children.OfType<Border>().Count() != 1)
                throw new Exception("View settings did not survive reopening.");
            reopened.Close();
            VerifySpreadsheetCopy(directory, settings, "sample.xlsx");
            VerifySpreadsheetCopy(directory, settings, "sample.ods");
        }
        finally
        {
            if (File.Exists(copy)) File.Delete(copy);
            if (File.Exists(source)) File.Delete(source);
            if (File.Exists(settingsPath)) File.Delete(settingsPath);
            if (Directory.Exists(settings)) Directory.Delete(settings);
        }
    }

    private static void VerifySpreadsheetCopy(string directory, string settings, string fileName)
    {
        string source = Path.Combine(directory, fileName);
        string copy = Path.Combine(directory, fileName + "-edited.csv");
        string copy2 = Path.Combine(directory, fileName + "-second.csv");
        string settingsPath = ViewSettingsStore.SettingsPath(settings, source);
        byte[] before = SHA256.HashData(File.ReadAllBytes(source));
        try
        {
            WorkbookData loaded = WorkbookLoader.Load(source);
            SheetData sheet = loaded.Sheets[0];
            var window = new MainWindow(settings);
            window.ApplyWorkbook(loaded, source);
            sheet.Table.Rows[0]["A"] = "Edited value";
            SheetData otherSheet = loaded.Sheets[1];
            otherSheet.Table.Rows[0]["A"] = "Second edit";
            if (!window.SaveSheetCopy(sheet, copy) ||
                (string)WorkbookLoader.Load(copy).Sheets[0].Table.Rows[0]["A"] != "Edited value" ||
                !before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source))) ||
                !((TextBlock)window.FindName("EditStatus")).Text.Contains("UNSAVED"))
                throw new Exception($"{fileName}: edited CSV copy was incorrect or the source changed.");
            if (!window.SaveSheetCopy(otherSheet, copy2) ||
                (string)WorkbookLoader.Load(copy2).Sheets[0].Table.Rows[0]["A"] != "Second edit" ||
                ((TextBlock)window.FindName("EditStatus")).Text.Contains("UNSAVED"))
                throw new Exception($"{fileName}: saving separate sheets did not preserve their edits.");
            window.Close();
        }
        finally
        {
            if (File.Exists(copy)) File.Delete(copy);
            if (File.Exists(copy2)) File.Delete(copy2);
            if (File.Exists(settingsPath)) File.Delete(settingsPath);
        }
    }
}
