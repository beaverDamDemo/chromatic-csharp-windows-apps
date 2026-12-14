using System.ComponentModel;
using System.Data;
using System.IO;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ChromaticTables;

public partial class MainWindow
{
    private bool CommitGridEdits()
    {
        if (TableGrid.CommitEdit(DataGridEditingUnit.Cell, true) &&
            TableGrid.CommitEdit(DataGridEditingUnit.Row, true)) return true;
        new ErrorDialog(this, "Finish or cancel the current cell edit first.").ShowDialog();
        return false;
    }

    private void TableGrid_RowEditEnding(object sender, DataGridRowEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit || displayedSheet is not SheetData sheet) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (TableGrid.CurrentItem is object current &&
                TableGrid.ItemContainerGenerator.ContainerFromItem(current) is DataGridRow { IsEditing: true })
                return;
            if (ReferenceEquals(displayedSheet, sheet) && ReferenceEquals(SheetChoice.SelectedItem, sheet))
                UpdateSortView(sheet);
        });
    }

    private void UpdateEditStatus()
    {
        EditStatus.Text = editedSheets.Count > 0 ? "UNSAVED EDITS" : "EDITABLE COPY";
        Title = $"{Path.GetFileName(filePath)}{(editedSheets.Count > 0 ? " *" : "")} - Chromatic Tables";
    }

    private bool ConfirmDiscardEdits()
    {
        if (!CommitGridEdits()) return false;
        if (editedSheets.Count == 0) return true;
        string sheets = string.Join(", ", editedSheets.Select(sheet => sheet.Name));
        return MessageBox.Show(this,
            $"Unsaved edits in: {sheets}.\n\nDiscard them? Choose No to return and save a sheet copy.",
            "Unsaved edits", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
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

    private void SaveCopy_Click(object sender, RoutedEventArgs e)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet || filePath is null || !CommitGridEdits()) return;
        var dialog = new SaveFileDialog
        {
            Title = "Save the current sheet as a new CSV of displayed values",
            Filter = "CSV files (*.csv)|*.csv",
            FileName = Path.GetFileNameWithoutExtension(filePath) + "-" +
                string.Concat(sheet.Name.Select(character =>
                    Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)) + "-edited.csv",
            DefaultExt = ".csv",
            AddExtension = true,
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true) return;
        SaveSheetCopy(sheet, dialog.FileName);
    }

    internal bool SaveSheetCopy(SheetData sheet, string path)
    {
        string[] columns = sheet.Table.Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToArray();
        if (WriteCsvCopy(path, columns, sheet.Table.DefaultView.Cast<DataRowView>(), null, requireNew: true))
        {
            editedSheets.Remove(sheet);
            UpdateEditStatus();
            return true;
        }
        return false;
    }

    private bool WriteCsvCopy(string path, IReadOnlyList<string> columns, IEnumerable<DataRowView> rows,
        DataRow? header, bool requireNew = false) =>
        WriteNewFile(path, stream =>
        {
            using var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true);
            TableViewData.WriteCsv(writer, columns, rows, header);
        }, requireNew);

    /// <summary>
    /// Writes to a temporary file next to <paramref name="path"/> and then moves it into place, so a failed save
    /// never leaves a half-written file. The opened source file can never be the destination.
    /// </summary>
    private bool WriteNewFile(string path, Action<Stream> write, bool requireNew)
    {
        string? temporary = null;
        try
        {
            string destination = Path.GetFullPath(path);
            if (filePath is not null &&
                string.Equals(destination, Path.GetFullPath(filePath), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a different file; the opened source cannot be overwritten.");
            temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".chromatic-{Guid.NewGuid():N}.tmp");
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                write(stream);
            File.Move(temporary, destination, overwrite: !requireNew);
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

    private void FreezeCheck_Click(object sender, RoutedEventArgs e)
    {
        if (SheetChoice.SelectedItem is not SheetData sheet) return;
        SheetViewState state = GetSheetViewState(sheet);
        state.FreezeFirstColumn = FreezeCheck.IsChecked == true;
        ApplyFreeze(state);
    }

    private void ApplyFreeze(SheetViewState state)
    {
        DataGridColumn? first = TableGrid.Columns
            .Where(column => column.Visibility == Visibility.Visible)
            .OrderBy(column => column.DisplayIndex).FirstOrDefault();
        int index = first is null ? -1 :
            first.DisplayIndex >= 0 ? first.DisplayIndex : TableGrid.Columns.IndexOf(first);
        TableGrid.FrozenColumnCount = state.FreezeFirstColumn ? index + 1 : 0;
    }

    private void CaptureColumnWidths()
    {
        if (displayedSheet is null) return;
        SheetViewState state = GetSheetViewState(displayedSheet);
        foreach (DataGridColumn column in TableGrid.Columns)
        {
            double width = column.Width.IsAbsolute ? column.Width.Value : column.ActualWidth;
            if (double.IsFinite(width) && width >= 1 && width <= 10000)
                state.ColumnWidths[column.SortMemberPath] = width;
        }
    }

    private Dictionary<string, SheetViewState> LoadViewSettings(string path)
    {
        canSaveViewSettings = true;
        try { return ViewSettingsStore.Load(viewSettingsDirectory, path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                                   InvalidDataException or ArgumentException or SecurityException)
        {
            canSaveViewSettings = false;
            new ErrorDialog(this, $"Could not load view settings; they will not be overwritten:\n{ex.Message}").ShowDialog();
            return [];
        }
    }

    private void SaveCurrentViewSettings()
    {
        if (filePath is null || !canSaveViewSettings) return;
        CaptureColumnWidths();
        try
        {
            var states = sheetViewStates.ToDictionary(item => item.Key.Name, item => item.Value);
            ViewSettingsStore.Save(viewSettingsDirectory, filePath, states);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                                   ArgumentException or SecurityException or NotSupportedException)
        {
            new ErrorDialog(this, $"Could not save view settings:\n{ex.Message}").ShowDialog();
        }
    }

    private static bool SanitizeViewState(SheetData sheet, SheetViewState state)
    {
        var columns = sheet.Table.Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToHashSet();
        bool changed = state.HiddenColumns.RemoveWhere(column => !columns.Contains(column)) > 0;
        string[] missingWidths = state.ColumnWidths.Keys.Where(column => !columns.Contains(column)).ToArray();
        changed |= missingWidths.Length > 0;
        foreach (string column in missingWidths)
            state.ColumnWidths.Remove(column);
        int previousSortCount = state.SortCriteria.Count;
        state.SortCriteria = state.SortCriteria
            .Where(item => columns.Contains(item.ColumnName))
            .DistinctBy(item => item.ColumnName).ToList();
        changed |= previousSortCount != state.SortCriteria.Count;
        changed |= state.ColumnOrder.RemoveAll(column => !columns.Contains(column)) > 0;
        changed |= state.Filters.RemoveAll(filter =>
            filter.ColumnName is not null && !columns.Contains(filter.ColumnName)) > 0;
        if (sheet.Table.Rows.Count == 0 && state.FirstRowIsHeader)
        {
            state.FirstRowIsHeader = false;
            changed = true;
        }
        return changed;
    }
}
