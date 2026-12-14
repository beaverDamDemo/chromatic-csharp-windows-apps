using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Chromatic.Updates;

namespace ChromaticEditor;

public partial class MainWindow
{
    private readonly RecentFiles recentFiles = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChromaticEditor", "recent-files.json"));

    private void LoadRecentFiles()
    {
        try { recentFiles.Load(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or SecurityException)
        {
            NoticeDialog.Show(this, $"Could not read the recent files list; it starts empty.\n{ex.Message}", "Recent files");
        }
    }

    private void AddRecentFile(string path)
    {
        try { recentFiles.Add(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            // The file itself opened or saved fine; only the history couldn't be written.
            System.Diagnostics.Debug.WriteLine($"Could not update recent files: {ex}");
        }
    }

    private void Recent_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
        if (recentFiles.Paths.Count == 0)
            menu.Items.Add(new MenuItem { Header = "No recent files", IsEnabled = false });
        foreach (string path in recentFiles.Paths)
        {
            bool exists = File.Exists(path);
            var item = new MenuItem
            {
                // Underscores would otherwise become access keys.
                Header = Path.GetFileName(path).Replace("_", "__") + (exists ? "" : "  (missing)"),
                ToolTip = path,
                InputGestureText = Path.GetDirectoryName(path)
            };
            item.Click += (_, _) =>
            {
                if (File.Exists(path)) OpenFile(path);
                else if (NoticeDialog.Show(this, $"'{path}' no longer exists. Remove it from the list?",
                             "File not found", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    RunRecentChange(() => recentFiles.Remove(path));
            };
            menu.Items.Add(item);
        }
        if (recentFiles.Paths.Count > 0)
        {
            menu.Items.Add(new Separator());
            var clear = new MenuItem { Header = "Clear list" };
            clear.Click += (_, _) => RunRecentChange(recentFiles.Clear);
            menu.Items.Add(clear);
        }
        menu.IsOpen = true;
    }

    private void RunRecentChange(Action change)
    {
        try { change(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            NoticeDialog.Show(this, $"Could not update the recent files list:\n{ex.Message}", "Recent files");
        }
    }

    private void Window_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void Window_PreviewDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        e.Handled = true;
        OpenFiles(paths.Where(File.Exists));
    }

    private void Encoding_Click(object sender, RoutedEventArgs e)
    {
        if (activeDocument is not EditorDocument document) return;
        var menu = new ContextMenu { PlacementTarget = EncodingButton, Placement = PlacementMode.Top };
        menu.Items.Add(new MenuItem { Header = "Save with encoding", IsEnabled = false });
        foreach (TextEncodingKind kind in TextFileFormat.Encodings)
        {
            var item = new MenuItem
            {
                Header = TextFileFormat.EncodingLabel(kind), IsCheckable = true, IsChecked = document.Format.Encoding == kind
            };
            item.Click += (_, _) =>
            {
                if (TextFileCodec.FirstUnencodable(document.Editor.Text, kind) is char bad)
                {
                    NoticeDialog.Show(this, $"This document contains '{bad}', which {TextFileFormat.EncodingLabel(kind)} can't store.",
                        "Encoding");
                    return;
                }
                document.Format = document.Format with { Encoding = kind };
                UpdateStatus();
            };
            menu.Items.Add(item);
        }
        if (document.FilePath is not null)
        {
            menu.Items.Add(new Separator());
            var reopen = new MenuItem { Header = "Reopen as ANSI", ToolTip = "If the file's accented letters look wrong" };
            reopen.Click += (_, _) => ReopenAsAnsi(document);
            reopen.IsEnabled = document.SavedFormat.Encoding != TextEncodingKind.Ansi;
            menu.Items.Add(reopen);
        }
        menu.IsOpen = true;
    }

    private void ReopenAsAnsi(EditorDocument document)
    {
        if (document.FilePath is null) return;
        if (document.Editor.Text != document.SavedText &&
            NoticeDialog.Show(this, "Reopening discards your unsaved changes in this tab.", "Reopen as ANSI",
                MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        try
        {
            byte[] bytes = File.ReadAllBytes(document.FilePath);
            string text = TextFileCodec.ToCrLf(System.Text.Encoding.GetEncoding(TextFileCodec.AnsiEncoding.CodePage).GetString(bytes));
            SetDocumentText(text);
            document.SavedText = document.Editor.Text;
            document.Format = document.SavedFormat = document.SavedFormat with { Encoding = TextEncodingKind.Ansi };
            UpdateStatus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            NoticeDialog.Show(this, $"Could not reopen the file:\n{ex.Message}", "Reopen failed");
        }
    }

    private void LineEnding_Click(object sender, RoutedEventArgs e)
    {
        if (activeDocument is not EditorDocument document) return;
        var menu = new ContextMenu { PlacementTarget = LineEndingButton, Placement = PlacementMode.Top };
        menu.Items.Add(new MenuItem { Header = "Save line breaks as", IsEnabled = false });
        foreach (LineEnding ending in Enum.GetValues<LineEnding>())
        {
            var item = new MenuItem
            {
                Header = TextFileFormat.LineEndingLabel(ending), IsCheckable = true, IsChecked = document.Format.LineEnding == ending
            };
            item.Click += (_, _) =>
            {
                document.Format = document.Format with { LineEnding = ending };
                UpdateStatus();
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void GoToLine()
    {
        int lines = Math.Max(1, Editor.LineCount);
        int current = Editor.GetLineIndexFromCharacterIndex(Editor.CaretIndex) + 1;
        var box = new TextBox { Text = Math.Max(1, current).ToString(), Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(6, 4, 6, 4), FontSize = 14 };
        box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        System.Windows.Automation.AutomationProperties.SetName(box, "Line number");
        if (ThemedDialog.Show(this, DialogTheme.Apply, "Go to line", $"Line number (1 - {lines:N0}):", box, "Cancel", "Go") != 1)
            return;
        if (!int.TryParse(box.Text.Trim(), out int target) || target < 1)
        {
            NoticeDialog.Show(this, "Enter a line number.", "Go to line");
            return;
        }
        MoveToLine(Math.Min(target, lines));
    }

    internal void MoveToLine(int oneBasedLine)
    {
        int index = Editor.GetCharacterIndexFromLineIndex(Math.Clamp(oneBasedLine, 1, Math.Max(1, Editor.LineCount)) - 1);
        if (index < 0) index = 0;
        Editor.Focus();
        Editor.Select(index, 0);
        Editor.ScrollToLine(oneBasedLine - 1);
        UpdateStatus();
    }

    private void GoToLine_Click(object sender, RoutedEventArgs e) => GoToLine();
}
