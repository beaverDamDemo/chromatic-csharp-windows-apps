using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ChromaticEditor;

public partial class MainWindow
{
    private static readonly string PreferencesPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ChromaticEditor", "editor-settings.json");
    private EditorPreferences preferences = new("Consolas", 16, false);

    private sealed record EditorPreferences(string FontFamily, double FontSize, bool WordWrap);

    private void LoadPreferences()
    {
        try
        {
            var loaded = JsonSerializer.Deserialize<EditorPreferences>(File.ReadAllText(PreferencesPath));
            if (loaded is null || string.IsNullOrWhiteSpace(loaded.FontFamily) ||
                !double.IsFinite(loaded.FontSize) || loaded.FontSize < 8 || loaded.FontSize > 72)
                throw new FormatException("The font or size is invalid.");
            _ = new FontFamily(loaded.FontFamily);
            preferences = loaded;
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException)
        {
            NoticeDialog.Show(this, $"Could not load editor settings; defaults will be used.\n{ex.Message}", "Settings error");
        }
        ApplyPreferences();
    }

    private void ApplyPreferences()
    {
        foreach (EditorDocument document in documents)
        {
            document.Editor.FontFamily = new FontFamily(preferences.FontFamily);
            document.Editor.FontSize = preferences.FontSize;
            document.Editor.TextWrapping = preferences.WordWrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
            document.Editor.HorizontalScrollBarVisibility = preferences.WordWrap
                ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        }
        WrapButton.Content = preferences.WordWrap ? "Wrap: on" : "Wrap: off";
        ZoomLabel.Text = $"{preferences.FontSize / 16 * 100:0}%";
    }

    private void SavePreferences()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesPath)!);
            File.WriteAllText(PreferencesPath, JsonSerializer.Serialize(preferences), StrictUtf8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            NoticeDialog.Show(this, $"The setting changed, but could not be saved:\n{ex.Message}", "Settings error");
        }
    }

    private void ShowFind(bool replace)
    {
        SearchPanel.Visibility = Visibility.Visible;
        if (Editor.SelectionLength > 0 && !Editor.SelectedText.Contains('\n') && !Editor.SelectedText.Contains('\r'))
            FindBox.Text = Editor.SelectedText;
        if (replace && FindBox.Text.Length > 0) ReplaceBox.Focus();
        else { FindBox.Focus(); FindBox.SelectAll(); }
    }

    private void FindNext()
    {
        if (FindBox.Text.Length == 0)
        {
            SearchStatus.Text = "Enter text to find.";
            return;
        }
        int start = Editor.SelectionStart + Editor.SelectionLength;
        int index = TextSearch.FindNext(Editor.Text, FindBox.Text, start, MatchCaseBox.IsChecked == true);
        if (index < 0)
        {
            SearchStatus.Text = "No matches.";
            return;
        }
        Editor.Select(index, FindBox.Text.Length);
        Editor.ScrollToLine(Editor.GetLineIndexFromCharacterIndex(index));
        SearchStatus.Text = "";
    }

    private void ReplaceOne()
    {
        string query = FindBox.Text;
        var comparison = MatchCaseBox.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (query.Length == 0) { SearchStatus.Text = "Enter text to find."; return; }
        if (!Editor.SelectedText.Equals(query, comparison))
        {
            FindNext();
            return;
        }
        Editor.SelectedText = ReplaceBox.Text;
        FindNext();
    }

    private void ReplaceAll()
    {
        if (FindBox.Text.Length == 0) { SearchStatus.Text = "Enter text to find."; return; }
        var (text, count) = TextSearch.ReplaceAll(Editor.Text, FindBox.Text, ReplaceBox.Text, MatchCaseBox.IsChecked == true);
        if (count > 0)
        {
            Editor.SelectAll();
            Editor.SelectedText = text;
        }
        SearchStatus.Text = count == 0 ? "No matches." : $"Replaced {count}.";
    }

    private void ToggleWrap()
    {
        preferences = preferences with { WordWrap = !preferences.WordWrap };
        ApplyPreferences();
        SavePreferences();
    }

    private void ChangeZoom(double amount)
    {
        preferences = preferences with { FontSize = Math.Clamp(preferences.FontSize + amount, 8, 72) };
        ApplyPreferences();
        SavePreferences();
    }

    private void ResetZoom()
    {
        preferences = preferences with { FontSize = 16 };
        ApplyPreferences();
        SavePreferences();
    }

    private void Find_Click(object sender, RoutedEventArgs e) => ShowFind(false);
    private void FindNext_Click(object sender, RoutedEventArgs e) => FindNext();
    private void Replace_Click(object sender, RoutedEventArgs e) => ReplaceOne();
    private void ReplaceAll_Click(object sender, RoutedEventArgs e) => ReplaceAll();
    private void CloseFind_Click(object sender, RoutedEventArgs e) { SearchPanel.Visibility = Visibility.Collapsed; Editor.Focus(); }
    private void FindBox_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; FindNext(); } }
    private void Wrap_Click(object sender, RoutedEventArgs e) => ToggleWrap();
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => ChangeZoom(-1);
    private void ZoomIn_Click(object sender, RoutedEventArgs e) => ChangeZoom(1);
    private void Font_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new FontDialog(this, preferences.FontFamily, preferences.FontSize);
        if (dialog.ShowDialog() != true) return;
        preferences = preferences with { FontFamily = dialog.SelectedFont, FontSize = dialog.SelectedSize };
        ApplyPreferences();
        SavePreferences();
        Editor.Focus();
    }
}
