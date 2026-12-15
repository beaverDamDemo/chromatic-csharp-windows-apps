using System.Data;
using System.IO;
using System.Security;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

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
        EditStatus.Text = editedSheets.Count > 0 ? "UNSAVED EDITS"
            : saveTarget is not null ? $"SAVED TO {Path.GetFileName(saveTarget.Path)}" : "EDITABLE COPY";
        EditStatus.ToolTip = saveTarget is null ? null : $"Ctrl+S saves to {saveTarget.Path}";
        Title = $"{DisplayName}{(editedSheets.Count > 0 ? " *" : "")} - Chromatic Tables";
        NoteEditsForRecovery();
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

    private Dictionary<string, SheetViewState> LoadViewSettings(string? path)
    {
        canSaveViewSettings = true;
        if (path is null) return [];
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
        // Widths and column order of missing columns are dropped without a warning: nothing visible changes
        // (a saved new table, for example, loses its empty columns).
        foreach (string column in state.ColumnWidths.Keys.Where(column => !columns.Contains(column)).ToArray())
            state.ColumnWidths.Remove(column);
        state.ColumnOrder.RemoveAll(column => !columns.Contains(column));
        int previousSortCount = state.SortCriteria.Count;
        state.SortCriteria = state.SortCriteria
            .Where(item => columns.Contains(item.ColumnName))
            .DistinctBy(item => item.ColumnName).ToList();
        changed |= previousSortCount != state.SortCriteria.Count;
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
