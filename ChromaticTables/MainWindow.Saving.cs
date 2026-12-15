using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using System.Windows;
using Chromatic.Updates;
using Microsoft.Win32;

namespace ChromaticTables;

public partial class MainWindow
{
    /// <summary>Where Ctrl+S saves, once Save as has been used. A CSV target holds one sheet.</summary>
    private sealed record SaveTarget(string Path, SaveFormat Format, SheetData? CsvSheet);

    private SaveTarget? saveTarget;

    // Order of the formats in the Save as dialog's type list.
    private static readonly SaveFormat[] SaveFormats = [SaveFormat.Xlsx, SaveFormat.Ods, SaveFormat.Csv];

    private const string SaveFilter =
        "Excel workbook, all sheets (*.xlsx)|*.xlsx|" +
        "LibreOffice Calc spreadsheet, all sheets (*.ods)|*.ods|" +
        "CSV, current sheet only (*.csv)|*.csv";

    private static string ExtensionOf(SaveFormat format) => "." + format.ToString().ToLowerInvariant();

    private void Save_Click(object sender, RoutedEventArgs e) => Save();
    private void SaveAs_Click(object sender, RoutedEventArgs e) => SaveAs();

    /// <summary>
    /// Ctrl+S: saves again to the file chosen with Save as. The first time, and when a CSV target would leave
    /// edits in other sheets unsaved, it asks where to save instead.
    /// </summary>
    internal bool Save()
    {
        if (workbook is null || !CommitGridEdits()) return false;
        if (saveTarget is { } target &&
            (target.Format != SaveFormat.Csv || editedSheets.All(sheet => ReferenceEquals(sheet, target.CsvSheet))))
            return SaveTo(target.Path, target.Format, target.CsvSheet);
        return SaveAs();
    }

    /// <summary>Ctrl+Shift+S: asks for a file and a format, then saves. Replacing a file is confirmed first.</summary>
    internal bool SaveAs()
    {
        if (workbook is null || filePath is null || SheetChoice.SelectedItem is not SheetData sheet ||
            !CommitGridEdits())
            return false;
        string suggested = saveTarget?.Path ?? filePath;
        SaveFormat format = saveTarget?.Format ?? WorkbookExport.FormatFor(filePath) ?? SaveFormat.Xlsx;
        var dialog = new SaveFileDialog
        {
            Title = "Save as",
            Filter = SaveFilter,
            FilterIndex = Array.IndexOf(SaveFormats, format) + 1,
            InitialDirectory = Path.GetDirectoryName(suggested),
            FileName = Path.GetFileNameWithoutExtension(suggested),
            DefaultExt = ExtensionOf(format),
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return false;

        string path = dialog.FileName;
        SaveFormat? typed = WorkbookExport.FormatFor(path);
        SaveFormat chosen = typed ?? SaveFormats[Math.Clamp(dialog.FilterIndex - 1, 0, SaveFormats.Length - 1)];
        if (typed is null)
        {
            // A name like "report.txt": the dialog kept it, so add the chosen type's extension.
            path += ExtensionOf(chosen);
            if (File.Exists(path) && !ConfirmReplace(path, $"{Path.GetFileName(path)} already exists. Do you want to replace it?"))
                return false;
        }
        if (chosen != SaveFormat.Csv && IsOpenedFile(path) &&
            !ConfirmReplace(path, $"{Path.GetFileName(path)} is the file you opened. Only cell values are saved, as they " +
                                  "are shown here: formulas, formatting, merged cells, column widths and charts in it will be lost."))
            return false;
        return SaveTo(path, chosen, chosen == SaveFormat.Csv ? sheet : null);
    }

    /// <summary>Saves all sheets (.xlsx, .ods) or one sheet (.csv), replacing the file if it exists.</summary>
    internal bool SaveTo(string path, SaveFormat format, SheetData? csvSheet = null)
    {
        if (workbook is null || !CommitGridEdits()) return false;
        if (format == SaveFormat.Csv)
        {
            csvSheet ??= SheetChoice.SelectedItem as SheetData;
            if (csvSheet is null || !SaveSheetCopy(csvSheet, path)) return false;
        }
        else
        {
            IReadOnlyList<SheetData> sheets = workbook.Sheets;
            CultureInfo culture = CultureInfo.CurrentCulture;
            if (!WriteNewFile(path, stream =>
                    Task.Run(() => WorkbookExport.WriteAsync(sheets, stream, culture, format)).GetAwaiter().GetResult()))
                return false;
            editedSheets.Clear();
        }
        saveTarget = new SaveTarget(Path.GetFullPath(path), format, format == SaveFormat.Csv ? csvSheet : null);
        UpdateEditStatus();
        return true;
    }

    private bool IsOpenedFile(string path) => filePath is not null &&
        string.Equals(Path.GetFullPath(path), Path.GetFullPath(filePath), StringComparison.OrdinalIgnoreCase);

    private bool ConfirmReplace(string path, string message) =>
        ThemedDialog.Show(this, ApplyDialogTheme, "Replace file?", message, null, "Cancel", "Replace") == 1;

    /// <summary>Before closing or opening another file: offers to save unsaved edits. False means stay.</summary>
    private bool ConfirmDiscardEdits()
    {
        if (!CommitGridEdits()) return false;
        // Saving one sheet as CSV can leave edits in other sheets, so ask again until none are left.
        while (editedSheets.Count > 0)
        {
            string sheets = string.Join(", ", editedSheets.Select(sheet => sheet.Name));
            int choice = ThemedDialog.Show(this, ApplyDialogTheme, "Unsaved changes",
                $"Do you want to save your changes to {Path.GetFileName(filePath)}?\n\nUnsaved edits in: {sheets}.",
                null, "Cancel", "Don't save", "Save");
            if (choice == 1) return true;
            if (choice != 2 || !Save()) return false;
        }
        return true;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (loading)
        {
            e.Cancel = true;
            return;
        }
        if (!ConfirmDiscardEdits())
        {
            e.Cancel = true;
            return;
        }
        SaveCurrentViewSettings();
    }

    /// <summary>Writes every row and column of one sheet (ignoring the view's filters, sort and hidden columns).</summary>
    internal bool SaveSheetCopy(SheetData sheet, string path)
    {
        string[] columns = sheet.Table.Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToArray();
        if (WriteCsvCopy(path, columns, sheet.Table.DefaultView.Cast<DataRowView>(), null))
        {
            editedSheets.Remove(sheet);
            UpdateEditStatus();
            return true;
        }
        return false;
    }

    private bool WriteCsvCopy(string path, IReadOnlyList<string> columns, IEnumerable<DataRowView> rows, DataRow? header) =>
        WriteNewFile(path, stream =>
        {
            using var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true);
            TableViewData.WriteCsv(writer, columns, rows, header);
        });

    /// <summary>
    /// Writes to a temporary file next to <paramref name="path"/> and then moves it into place, so a failed save
    /// never leaves a half-written file. An existing file is replaced; callers ask the user first.
    /// </summary>
    private bool WriteNewFile(string path, Action<Stream> write)
    {
        string? temporary = null;
        try
        {
            string destination = Path.GetFullPath(path);
            temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".chromatic-{Guid.NewGuid():N}.tmp");
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                write(stream);
            File.Move(temporary, destination, overwrite: true);
            temporary = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                                   NotSupportedException or SecurityException or InvalidOperationException)
        {
            new ErrorDialog(this, $"Could not save the file:\n{ex.Message}").ShowDialog();
            return false;
        }
        finally
        {
            if (temporary is not null)
            {
                try { File.Delete(temporary); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    new ErrorDialog(this, $"Could not remove temporary file '{temporary}':\n{ex.Message}").ShowDialog();
                }
            }
        }
    }
}
