using System.Data;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text.Json;
using System.Windows.Threading;
using ChromaticEditor;
using Chromatic.Updates;

namespace ChromaticTables;

public sealed record RecoveredSheet(string Name, string[] Columns, string[][] Rows, bool Edited);
public sealed record TableRecoveryDraft(string? OriginalPath, CsvFormat? Csv, List<RecoveredSheet> Sheets);

/// <summary>
/// While there are unsaved edits, a copy of every sheet is written to %APPDATA%\ChromaticTables\recovery every
/// few seconds. Saving, discarding or closing normally removes it; after a crash the next start offers it back.
/// A lock file per draft keeps another open window from offering a draft that is still in use.
/// </summary>
public partial class MainWindow
{
    private string? recoveryDirectory;
    private DispatcherTimer? recoveryTimer;
    private RecoveryStore? recoveryStore;
    private bool recoveryPending, recoverySaved, recoveryBusy, recoveryWarningShown;
    private int recoveryGeneration;
    private Task? recoveryWrite;

    private void InitializeRecovery(string directory)
    {
        recoveryDirectory = directory;
        recoveryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        recoveryTimer.Tick += RecoveryTimer_Tick;
        recoveryTimer.Start();
    }

    /// <summary>Called whenever the unsaved state changes.</summary>
    private void NoteEditsForRecovery()
    {
        if (recoveryDirectory is null) return;
        if (editedSheets.Count > 0) recoveryPending = true;
        else ClearRecovery();
    }

    private async void RecoveryTimer_Tick(object? sender, EventArgs e)
    {
        if (recoveryBusy || !recoveryPending || loading || editedSheets.Count == 0 || workbook is null ||
            recoveryDirectory is null)
            return;
        recoveryBusy = true;
        recoveryPending = false;
        int generation = recoveryGeneration;
        try
        {
            TableRecoveryDraft draft = BuildRecoveryDraft(); // copied here; written in the background
            recoveryStore ??= RecoveryStore.Create(recoveryDirectory);
            RecoveryStore store = recoveryStore;
            recoveryWrite = Task.Run(() => store.Save(draft));
            await recoveryWrite;
            recoverySaved = true;
            recoveryWarningShown = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or
                                   NotSupportedException or InvalidOperationException or JsonException)
        {
            if (!recoveryWarningShown)
            {
                recoveryWarningShown = true;
                new ErrorDialog(this, $"Could not keep a recovery copy of your edits. They are still open here; save them to be safe.\n{ex.Message}").ShowDialog();
            }
        }
        finally { recoveryBusy = false; }
        // The edits were saved or discarded while the copy was being written: it must not be offered later.
        if (generation != recoveryGeneration) DeleteRecoveryCopy();
    }

    internal TableRecoveryDraft BuildRecoveryDraft() => new(filePath, workbook?.Source?.Csv,
        (workbook?.Sheets ?? []).Select(sheet => new RecoveredSheet(
            sheet.Name,
            sheet.Table.Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToArray(),
            sheet.Table.Rows.Cast<DataRow>().Select(row => row.ItemArray
                .Select(value => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "").ToArray()).ToArray(),
            editedSheets.Contains(sheet))).ToList());

    private void ClearRecovery()
    {
        recoveryGeneration++;
        recoveryPending = false;
        DeleteRecoveryCopy();
    }

    private void DeleteRecoveryCopy()
    {
        if (recoveryBusy || !recoverySaved || recoveryStore is null) return;
        try
        {
            recoveryStore.Clear();
            recoverySaved = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            new ErrorDialog(this, $"Could not remove the recovery copy; it may be offered again next time.\n{ex.Message}").ShowDialog();
        }
    }

    /// <summary>On a normal close, after the user saved or chose not to.</summary>
    private void CloseRecovery()
    {
        recoveryTimer?.Stop();
        recoveryGeneration++;
        recoveryPending = false;
        // A copy may still be being written; it must not outlive a close where the user saved or discarded.
        try { recoveryWrite?.Wait(TimeSpan.FromSeconds(30)); }
        catch (AggregateException) { } // a failed write leaves nothing to remove
        if (recoveryStore is not null)
        {
            try { recoveryStore.Clear(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                new ErrorDialog(this, $"Could not remove the recovery copy; it may be offered again next time.\n{ex.Message}").ShowDialog();
            }
            recoveryStore.Dispose();
            recoveryStore = null;
        }
        recoverySaved = false;
    }

    /// <summary>At start: offers drafts left by a window that did not close normally. True when one was restored.</summary>
    private bool OfferRecovery()
    {
        if (recoveryDirectory is null || !Directory.Exists(recoveryDirectory)) return false;
        string[] drafts;
        try { drafts = Directory.GetFiles(recoveryDirectory, "draft-*.json"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { return false; }
        foreach (string path in drafts.OrderByDescending(File.GetLastWriteTime))
        {
            RecoveryStore? candidate = null;
            try
            {
                candidate = RecoveryStore.TryOpen(path);
                if (candidate is null) continue; // another window is using it
                TableRecoveryDraft draft = candidate.Read<TableRecoveryDraft>();
                string name = draft.OriginalPath is null ? "a new table" : Path.GetFileName(draft.OriginalPath);
                string sheets = string.Join(", ", draft.Sheets.Where(sheet => sheet.Edited).Select(sheet => sheet.Name));
                int choice = ThemedDialog.Show(this, ApplyDialogTheme, "Restore unsaved edits?",
                    $"Chromatic Tables closed before your edits to {name} were saved" +
                    (sheets.Length > 0 ? $" (sheets: {sheets})" : "") +
                    $". The copy is from {File.GetLastWriteTime(path):g}.\n\nRestore them now? \"Later\" keeps the copy for next time.",
                    null, "Later", "Discard", "Restore");
                if (choice == 2)
                {
                    ApplyRecoveredDraft(draft);
                    recoveryStore = candidate;
                    recoverySaved = true;
                    candidate = null;
                    return true;
                }
                if (choice == 1) candidate.Clear();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                       SecurityException or NotSupportedException)
            {
                new ErrorDialog(this, $"Could not read the recovery copy '{Path.GetFileName(path)}'. It has been kept.\n{ex.Message}").ShowDialog();
            }
            finally { candidate?.Dispose(); }
        }
        return false;
    }

    internal void ApplyRecoveredDraft(TableRecoveryDraft draft)
    {
        var sheets = new List<SheetData>();
        foreach (RecoveredSheet recovered in draft.Sheets)
        {
            var table = new DataTable();
            foreach (string column in recovered.Columns) table.Columns.Add(column, typeof(string));
            foreach (string[] values in recovered.Rows)
            {
                DataRow row = table.NewRow();
                for (int i = 0; i < Math.Min(values.Length, table.Columns.Count); i++) row[i] = values[i];
                table.Rows.Add(row);
            }
            sheets.Add(new SheetData(recovered.Name, table));
        }
        if (sheets.Count == 0) throw new InvalidDataException("The recovery copy has no sheets.");
        WorkbookSource? source = draft.Csv is null ? null : new WorkbookSource(SaveFormat.Csv, Csv: draft.Csv);
        ApplyWorkbook(new WorkbookData(sheets, source), draft.OriginalPath);
        foreach (SheetData sheet in sheets.Where((_, index) => draft.Sheets[index].Edited)) editedSheets.Add(sheet);
        UpdateEditStatus();
    }
}
