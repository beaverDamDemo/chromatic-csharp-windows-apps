using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Threading;

namespace ChromaticEditor;

public partial class MainWindow
{
    private static readonly string RecoveryDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChromaticEditor", "recovery");
    private DispatcherTimer? recoveryTimer;
    private bool suppressRecovery;

    private bool IsDirty => activeDocument?.IsDirty == true;

    private void InitializeRecovery()
    {
        recoveryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        recoveryTimer.Tick += (_, _) =>
        {
            foreach (EditorDocument document in documents)
                SaveRecoveryForDocument(document);
        };
        recoveryTimer.Start();
        Loaded += (_, _) => OfferRecovery();
    }

    private void OfferRecovery()
    {
        bool restoredAny = false;
        try
        {
            foreach (string path in Directory.EnumerateFiles(RecoveryDirectory, "draft-*.json").ToArray())
            {
                RecoveryStore? candidate = null;
                try
                {
                    candidate = RecoveryStore.TryOpen(path);
                    if (candidate is null || !File.Exists(path)) continue;
                    RecoveryDraft draft = candidate.Read();
                    string? name = draft.OriginalPath is null ? null : Path.GetFileName(draft.OriginalPath);
                    string description = string.IsNullOrEmpty(name) ? "an untitled document" : $"'{name}'";
                    MessageBoxResult result = NoticeDialog.ShowRecovery(this,
                        $"An unsaved draft of {description} was found. Restore it as a new document? The original file will not be changed.");
                    if (result == MessageBoxResult.Cancel) return;
                    if (result == MessageBoxResult.No)
                    {
                        candidate.Clear();
                        continue;
                    }

                    EditorDocument document;
                    if (!restoredAny && activeDocument is { FilePath: null, IsDirty: false })
                    {
                        document = activeDocument;
                        SetDocumentText(draft.Text);
                    }
                    else
                    {
                        document = CreateDocument(draft.Text);
                    }
                    document.RecoveryStore = candidate;
                    candidate = null;
                    document.HasRecoverySnapshot = true;
                    document.IsRecovered = true;
                    document.RecoverySuggestedName = name;
                    document.FilePath = null;
                    document.Format = document.SavedFormat = TextFileFormat.Default;
                    document.RecoveryPending = false;
                    restoredAny = true;
                    UpdateStatus();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or SecurityException)
                {
                    NoticeDialog.Show(this, $"Could not read or discard recovery draft '{Path.GetFileName(path)}'. It has been kept.\n{ex.Message}",
                        "Recovery error");
                }
                finally { candidate?.Dispose(); }
            }
        }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            NoticeDialog.Show(this, $"Could not check for recovery drafts:\n{ex.Message}", "Recovery error");
        }
    }

    private void SaveRecoveryForDocument(EditorDocument document)
    {
        if (!document.RecoveryPending) return;
        if (!document.IsDirty)
        {
            ClearRecovery(document);
            return;
        }
        try
        {
            document.RecoveryStore ??= RecoveryStore.Create(RecoveryDirectory);
            document.RecoveryStore.Save(new RecoveryDraft(
                document.Editor.Text, document.FilePath ?? document.RecoverySuggestedName));
            document.HasRecoverySnapshot = true;
            document.RecoveryPending = false;
            document.RecoveryWarningShown = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            if (!document.RecoveryWarningShown)
            {
                document.RecoveryWarningShown = true;
                NoticeDialog.Show(this, $"Could not save a recovery draft. Your document is still open; save it manually.\n{ex.Message}",
                    "Recovery error");
            }
        }
    }

    private void ClearRecovery(EditorDocument document)
    {
        document.RecoveryPending = false;
        if (document.RecoveryStore is null || !document.HasRecoverySnapshot) return;
        try
        {
            document.RecoveryStore.Clear();
            document.HasRecoverySnapshot = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            NoticeDialog.Show(this, $"Could not remove the old recovery draft; it may be offered again next time.\n{ex.Message}",
                "Recovery error");
        }
    }

    private void CloseRecovery()
    {
        recoveryTimer?.Stop();
        foreach (EditorDocument document in documents)
        {
            ClearRecovery(document);
            document.RecoveryStore?.Dispose();
            document.RecoveryStore = null;
        }
    }
}
