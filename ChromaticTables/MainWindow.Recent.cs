using System.IO;
using System.Security;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ChromaticEditor;

namespace ChromaticTables;

/// <summary>Recently opened and saved files, under the arrow next to Open (kept in %APPDATA%\ChromaticTables\recent.json).</summary>
public partial class MainWindow
{
    private RecentFiles? recentFiles;

    private void InitializeRecentFiles(string storePath)
    {
        recentFiles = new RecentFiles(storePath);
        try { recentFiles.Load(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or SecurityException)
        {
            // A damaged or unreadable list only means no recent files are shown.
            System.Diagnostics.Debug.WriteLine($"Recent files could not be loaded: {ex}");
        }
        RecentButton.IsEnabled = recentFiles.Paths.Count > 0;
    }

    private void AddRecentFile(string path)
    {
        if (recentFiles is null) return;
        try { recentFiles.Add(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or JsonException)
        {
            System.Diagnostics.Debug.WriteLine($"Recent files could not be saved: {ex}");
        }
        RecentButton.IsEnabled = recentFiles.Paths.Count > 0;
    }

    private void Recent_Click(object sender, RoutedEventArgs e)
    {
        if (recentFiles is null) return;
        var menu = new ContextMenu { PlacementTarget = RecentButton, Placement = PlacementMode.Bottom, MaxHeight = 480 };
        foreach (string path in recentFiles.Paths)
        {
            var item = new MenuItem { Header = Path.GetFileName(path), ToolTip = path, InputGestureText = ShortFolder(path) };
            item.Click += async (_, _) => await OpenRecentAsync(path);
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "No recent files", IsEnabled = false });
        else
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItemFor("Clear list", () =>
            {
                try { recentFiles.Clear(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    new ErrorDialog(this, $"Could not clear the list:\n{ex.Message}").ShowDialog();
                }
                RecentButton.IsEnabled = recentFiles.Paths.Count > 0;
            }));
        }
        menu.IsOpen = true;
    }

    /// <summary>The folder, shortened to its last two parts, so long paths fit in the menu.</summary>
    private static string ShortFolder(string path)
    {
        string folder = Path.GetDirectoryName(path) ?? "";
        string[] parts = folder.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 2 ? folder : "…\\" + string.Join("\\", parts[^2..]);
    }

    private async Task OpenRecentAsync(string path)
    {
        if (loading) return;
        if (!File.Exists(path))
        {
            new ErrorDialog(this, $"This file no longer exists, so it was removed from the list:\n{path}").ShowDialog();
            try { recentFiles?.Remove(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { }
            RecentButton.IsEnabled = recentFiles?.Paths.Count > 0;
            return;
        }
        if (!ConfirmDiscardEdits()) return;
        await OpenFileAsync(path);
    }
}
