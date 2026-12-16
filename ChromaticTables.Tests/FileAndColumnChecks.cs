using System.Data;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ChromaticEditor;
using ChromaticTables;
using Reglet;

/// <summary>
/// CSV format round trips, keeping a spreadsheet's formatting when saving, copying and inserting columns,
/// selecting columns by dragging, new tables and recovery copies.
/// </summary>
internal static class FileAndColumnChecks
{
    public static void Run(string directory)
    {
        string work = Path.Combine(directory, "file-checks");
        Directory.CreateDirectory(work);
        try
        {
            CheckCsvFormats(work);
            CheckKeepFormatting(work);
            CheckColumns(work);
            CheckNewTableAndRecovery(work);
        }
        finally { Directory.Delete(work, recursive: true); }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Files and columns: " + message);
    }

    private static MainWindow Window(string work) => new(Path.Combine(work, "views"))
    {
        WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000,
        ShowActivated = false, ShowInTaskbar = false
    };

    private static void CheckCsvFormats(string work)
    {
        // Semicolons, the Windows code page, Unix line breaks and no byte order mark are all kept.
        string path = Path.Combine(work, "semicolon.csv");
        Encoding ansi = Encoding.GetEncoding(1252);
        File.WriteAllBytes(path, ansi.GetBytes("Name;Note\nCafé;12,5\nBob;x\n"));
        WorkbookData loaded = WorkbookLoader.Load(path);
        CsvFormat format = loaded.Source!.Csv!;
        Check(format.Separator == ';' && format.CodePage == 1252 && !format.ByteOrderMark && format.NewLine == "\n",
            $"CSV format detected (got {format})");
        Check((string)loaded.Sheets[0].Table.Rows[1][0] == "Café", "ANSI text read with the Windows code page");
        var window = Window(work);
        window.ApplyWorkbook(loaded, path);
        loaded.Sheets[0].Table.Rows[2][1] = "a;b";
        Check(window.SaveTo(path, SaveFormat.Csv), "save CSV over itself");
        Check(ansi.GetString(File.ReadAllBytes(path)) == "Name;Note\nCafé;12,5\nBob;\"a;b\"\n",
            "CSV written back with the same separator, encoding and line breaks");
        window.Close();

        // An unchanged UTF-8 file with a byte order mark is written back byte for byte.
        string utf8 = Path.Combine(work, "utf8.csv");
        byte[] original = [.. new UTF8Encoding(true).GetPreamble(), .. Encoding.UTF8.GetBytes("a,b\r\nč,2\r\n")];
        File.WriteAllBytes(utf8, original);
        window = Window(work);
        window.ApplyWorkbook(WorkbookLoader.Load(utf8), utf8);
        Check(window.SaveTo(utf8, SaveFormat.Csv) && File.ReadAllBytes(utf8).SequenceEqual(original), "UTF-8 CSV round trip");
        window.Close();

        // Text the Windows code page can't hold is never changed: the file is saved as UTF-8 instead.
        string ansi2 = Path.Combine(work, "ansi.csv");
        File.WriteAllBytes(ansi2, ansi.GetBytes("Name;Note\nCafé;1\n"));
        WorkbookData ansiData = WorkbookLoader.Load(ansi2);
        window = Window(work);
        window.Show();
        window.ApplyWorkbook(ansiData, ansi2);
        ansiData.Sheets[0].Table.Rows[1][0] = "Čaša";
        AutoCloseDialogs(window, () => Check(window.SaveTo(ansi2, SaveFormat.Csv), "save text outside the code page"));
        Check(new UTF8Encoding(true).GetString(File.ReadAllBytes(ansi2)).Contains("Čaša;1") &&
              File.ReadAllBytes(ansi2).Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }), "saved as UTF-8 without losing Č");
        window.Close();

        // A header without the separator, and decimal commas, don't hide the real separator.
        string oneHeader = Path.Combine(work, "one-header.csv");
        File.WriteAllText(oneHeader, "Amounts\nA;1,5\nB;2,5\n");
        Check(WorkbookLoader.Load(oneHeader).Source!.Csv!.Separator == ';', "separator found below a one-column header");

        string tab = Path.Combine(work, "tab.csv");
        File.WriteAllText(tab, "a\tb\tc\n1\t2\t3\n");
        Check(WorkbookLoader.Load(tab).Source!.Csv!.Separator == '\t' &&
              WorkbookLoader.Load(tab).Sheets[0].Table.Columns.Count == 3, "tab-separated CSV");
    }

    private static void CheckKeepFormatting(string work)
    {
        string source = Path.Combine(work, "styled.xlsx");
        var book = new Workbook();
        Worksheet sheet = book.AddWorksheet("Data");
        sheet.Cell(1, 1).Value = "Name";
        sheet.Cell(1, 1).Style = sheet.Cell(1, 1).Style with { Font = sheet.Cell(1, 1).Style.Font with { Bold = true } };
        sheet.Cell(1, 2).Value = "Amount";
        sheet.Cell(2, 1).Value = "x";
        sheet.Cell(2, 2).Value = 10.0;
        sheet.Cell(2, 2).Style = sheet.Cell(2, 2).Style with { NumberFormat = "0.00" };
        sheet.Cell(3, 1).Value = "y";
        sheet.Cell(3, 2).Value = 20.0;
        sheet.Cell(4, 2).Formula = "SUM(B2:B3)";
        sheet.Cell(1, 4).Value = "Merged";
        sheet.Merge("D1:E1");
        sheet.ColumnWidths[1] = 30;
        Worksheet sparse = book.AddWorksheet("Sparse");
        sparse.Cell(3, 2).Value = "B3 only";
        sparse.Cell(5, 2).Formula = "Data!B3"; // points into the sheet where a row is deleted below
        using (var stream = File.Create(source)) new XlsxWorkbookWriter().WriteAsync(book, stream).GetAwaiter().GetResult();

        WorkbookData loaded = WorkbookLoader.Load(source);
        Check((string)loaded.Sheets[1].Table.Rows[2][1] == "B3 only", "cells keep their place when the first rows are empty");
        DataTable table = loaded.Sheets[0].Table;
        var window = Window(work);
        window.Show();
        window.ApplyWorkbook(loaded, source);
        table.Rows[1][0] = "changed";

        // Unchanged layout: formatting, formulas, merges and widths are all kept; the edit is saved.
        string saved = Path.Combine(work, "saved.xlsx");
        Check(window.SaveTo(saved, SaveFormat.Xlsx), "save keeping formatting");
        Worksheet result = Read(saved).Worksheets[0];
        Check(result.Cell(1, 1).Style.Font.Bold, "bold heading kept");
        Check(result.Cell(2, 2).Style.NumberFormat == "0.00", "number format kept");
        Check((string?)result.Cell(2, 1).Value == "changed", "edited value saved");
        Check(result.Cell(4, 2).Formula == "SUM(B2:B3)", "formula kept");
        Check(result.MergedRanges.Any(range => range.ToString() == "D1:E1"), "merged cells kept");
        Check(result.ColumnWidths.TryGetValue(1, out double width) && Math.Abs(width - 30) < 0.01, "column width kept");
        Check((string?)Read(saved).Worksheets[1].Cell(3, 2).Value == "B3 only", "second sheet in place");
        Check(Read(saved).Worksheets[1].Cell(5, 2).Formula == "Data!B3", "formula into another sheet kept while nothing moved");

        // Deleting a row moves the formatting with the cells; formulas become values so they don't point wrong.
        var grid = (DataGrid)window.FindName("TableGrid");
        grid.UpdateLayout();
        grid.SelectedCells.Add(new DataGridCellInfo(grid.Items[2], grid.Columns[0])); // row 3 ("y")
        Check(window.DeleteSelectedRows(confirm: false), "delete a row");
        Check(window.SaveTo(saved, SaveFormat.Xlsx), "save after deleting a row");
        result = Read(saved).Worksheets[0];
        Check(result.Cell(1, 1).Style.Font.Bold && result.Cell(2, 2).Style.NumberFormat == "0.00", "formatting kept after a delete");
        Check(result.Cell(3, 2).Formula is null && !result.Cells.Any(cell => cell.Row == 4 && cell.Value is not null), "formula row moved up and saved as a value");
        Check(result.MergedRanges.Any(range => range.ToString() == "D1:E1"), "merge outside the change kept");
        Check(Read(saved).Worksheets[1].Cell(5, 2).Formula is null, "a formula into a sheet whose rows moved is not kept");

        // Converting to LibreOffice Calc keeps the formatting as well.
        string ods = Path.Combine(work, "converted.ods");
        Check(window.SaveTo(ods, SaveFormat.Ods), "save as ODS keeping formatting");
        using (var stream = File.OpenRead(ods))
            Check(new OdsWorkbookReader().Read(stream).Worksheets[0].Cell(1, 1).Style.Font.Bold, "bold kept in ODS");
        window.Close();

        static Workbook Read(string path)
        {
            using var stream = File.OpenRead(path);
            return new XlsxWorkbookReader().Read(stream);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (DependencyObject descendant in Descendants(child)) yield return descendant;
        }
    }

    private static void CheckColumns(string work)
    {
        var table = new DataTable();
        foreach (string name in new[] { "A", "B", "C" }) table.Columns.Add(name, typeof(string));
        table.Rows.Add("Name", "Amount", "Note");
        table.Rows.Add("Alice", "10", "tab\there");
        table.Rows.Add("Bob", "2", "y");
        var sheet = new SheetData("Sheet", table);
        var window = Window(work);
        window.Show();
        window.ApplyWorkbook(new WorkbookData([sheet]), Path.Combine(work, "columns.csv"));
        var grid = (DataGrid)window.FindName("TableGrid");
        DataGridColumn Column(string name) => grid.Columns.First(column => column.SortMemberPath == name);

        // Dragging across headers from A to C selects A, B and C.
        window.BeginColumnDrag(Column("A"), keepSelection: false);
        window.ExtendColumnDrag(Column("C"));
        window.EndColumnDrag();
        Check(window.SelectedColumnNames.Order().SequenceEqual(["A", "B", "C"]), "drag selects a range of columns");

        // Copy whole columns as tab-separated text.
        window.SelectColumns("A", "C");
        Check(window.SelectedColumnsText() == "Name\tNote\r\nAlice\t\"tab\there\"\r\nBob\ty\r\n", "copy selected columns");

        // A header click selects only that column; the header's sort button sorts and keeps the selection.
        grid.UpdateLayout();
        DataGridColumnHeader header = Descendants(grid).OfType<DataGridColumnHeader>().First(item => item.Column == Column("B"));
        header.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(window.SelectedColumnNames.SequenceEqual(["B"]), "header click selects only its column");
        grid.UpdateLayout();
        Button sort = Descendants(header).OfType<Button>().Single();
        sort.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(Column("B").Header?.ToString()?.EndsWith("↑1") == true && window.SelectedColumnNames.SequenceEqual(["B"]),
            "sort button sorts the column");
        sort.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(Column("B").Header?.ToString()?.EndsWith("↓1") == true, "second sort click reverses");

        // Insert a column left of B; undo removes it.
        DataColumn? inserted = window.InsertColumn(Column("B"), right: false);
        Check(inserted is not null && table.Columns.IndexOf(inserted) == 1 && table.Columns.Count == 4, "insert column left");
        Check(grid.Columns.OrderBy(column => column.DisplayIndex).Select(column => column.SortMemberPath).SequenceEqual(["A", "D", "B", "C"]),
            "the new column is shown where it was inserted");
        window.InsertColumn(Column("C"), right: true);
        Check(string.Join(",", table.Columns.Cast<DataColumn>().Select(column => column.ColumnName)) == "A,D,B,C,E", "insert column right");
        window.UndoOrRedo(undo: true);
        window.UndoOrRedo(undo: true);
        Check(table.Columns.Count == 3, "undo the inserted columns");
        window.SaveTo(Path.Combine(work, "columns.csv"), SaveFormat.Csv); // so closing doesn't ask to save
        window.Close();
    }

    private static void CheckNewTableAndRecovery(string work)
    {
        var window = Window(work);
        window.Show();
        window.NewTable();
        var grid = (DataGrid)window.FindName("TableGrid");
        Check(grid.Columns.Count == 8 && grid.Items.Count == 30 && window.Title.StartsWith("Untitled"), "new empty table");
        var table = ((SheetData)((ComboBox)window.FindName("SheetChoice")).SelectedItem).Table;
        table.Rows[0][0] = "first";
        Check(window.Title.Contains('*'), "a new table with edits is unsaved");

        // A recovery copy brings back the values and which sheets were unsaved.
        TableRecoveryDraft draft = window.BuildRecoveryDraft();
        string storeDirectory = Path.Combine(work, "recovery");
        using (RecoveryStore store = RecoveryStore.Create(storeDirectory))
        {
            store.Save(draft);
            draft = store.Read<TableRecoveryDraft>();
            store.Clear();
        }
        Check(Directory.GetFiles(storeDirectory).Length == 0, "a cleared recovery copy leaves no files behind");
        var restored = Window(work);
        restored.Show();
        restored.ApplyRecoveredDraft(draft);
        var restoredTable = ((SheetData)((ComboBox)restored.FindName("SheetChoice")).SelectedItem).Table;
        Check((string)restoredTable.Rows[0][0] == "first" && restoredTable.Columns.Count == 8 && restored.Title.Contains('*'),
            "recovered edits are restored as unsaved");

        // Saving a new table gives the window that file's name.
        string path = Path.Combine(work, "new.xlsx");
        Check(window.SaveTo(path, SaveFormat.Xlsx) && window.Title.StartsWith("new.xlsx") && !window.Title.Contains('*'),
            "saving a new table names the window after the file");
        window.Close();
        restored.ApplyWorkbook(WorkbookLoader.Load(path), path); // discards the recovered edits without asking
        restored.Close();
        Check(JsonSerializer.Serialize(new CsvFormat(';', 1252, false, "\n")).Contains("\";\""), "CSV format serializes");
    }

    /// <summary>
    /// Runs <paramref name="action"/> and closes the first dialog it opens (such as a notice). The check is queued
    /// on the dispatcher, so it runs inside the dialog's own message loop once the dialog is up.
    /// </summary>
    private static void AutoCloseDialogs(Window owner, Action action)
    {
        int tries = 0;
        bool done = false;
        void Poll()
        {
            if (done) return;
            if (owner.OwnedWindows.OfType<Window>().FirstOrDefault(window => window.IsVisible) is Window dialog)
            {
                done = true;
                dialog.Close();
            }
            else if (++tries < 1000) owner.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, Poll);
        }
        owner.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, Poll);
        try { action(); }
        finally { done = true; }
        if (tries >= 1000) throw new Exception("Files and columns: the expected dialog did not appear.");
    }
}
