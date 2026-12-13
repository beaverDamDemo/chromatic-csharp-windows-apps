using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ChromaticEditor;

public partial class MainWindow : Window
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly string ShortcutsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ChromaticEditor", "keybindings.json");
    private static readonly string ThemePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ChromaticEditor", "last-theme.txt");

    private Dictionary<Shortcut, string> shortcuts = ShortcutConfig.Defaults();
    private readonly List<EditorDocument> documents = [];
    private EditorDocument? activeDocument;
    private TextBox Editor => activeDocument?.Editor ?? throw new InvalidOperationException("No document is active.");
    private string? currentTheme;
    private string lastDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public MainWindow()
    {
        InitializeComponent();
        CreateDocument();
        UpdateStatus();
        LoadInitialTheme();
        LoadPreferences();
        LoadShortcuts(showSuccess: false);
        InitializeRecovery();
        Editor.Focus();
        Loaded += RunStartupTasks;
    }

    private void LoadInitialTheme()
    {
        try
        {
            currentTheme = File.ReadAllText(ThemePath).Trim();
            if (!Themes.All.Any(theme => theme.Name == currentTheme))
            {
                NoticeDialog.Show(this, "The saved theme is not recognized. A new theme will be chosen.",
                    "Theme error");
                currentTheme = null;
            }
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            NoticeDialog.Show(this, $"Could not read the previous theme:\n{ex.Message}", "Theme error");
        }
        ChangeTheme();
    }

    private void ChangeTheme()
    {
        Theme theme = Themes.ChooseDifferent(currentTheme, Random.Shared);
        currentTheme = theme.Name;
        SetThemeBrush("ShellBackground", theme.ShellBackground);
        SetThemeBrush("ShellForeground", theme.ShellForeground);
        SetThemeBrush("MutedForeground", theme.MutedForeground);
        SetThemeBrush("ButtonBackground", theme.ButtonBackground);
        SetThemeBrush("ButtonBorder", theme.ButtonBorder);
        SetThemeBrush("Accent", theme.Accent);
        SetThemeBrush("EditorBackground", theme.EditorBackground);
        SetThemeBrush("HeaderBackground", theme.HeaderBackground);
        SetThemeBrush("EditorForeground", theme.EditorForeground);
        SetThemeBrush("SecondaryAccent", theme.SecondaryAccent);
        SetThemeBrush("Selection", theme.Selection);
        ThemeButton.ToolTip = $"Change theme. Current theme: {theme.Name}.";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ThemePath)!);
            File.WriteAllText(ThemePath, theme.Name, StrictUtf8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            NoticeDialog.Show(this, $"The theme changed, but could not be remembered for next time:\n{ex.Message}",
                "Theme error");
        }
    }

    private void SetThemeBrush(string key, string color)
    {
        Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }

    private void UpdateStatus()
    {
        if (DocumentLabel is null || PositionLabel is null) return;
        foreach (EditorDocument item in documents)
        {
            string tabName = GetDocumentName(item);
            item.TabTitle.Text = tabName + (item.IsDirty ? " *" : "");
        }
        if (activeDocument is null) return;
        EditorDocument currentDocument = activeDocument;
        bool dirty = currentDocument.IsDirty;
        string name = GetDocumentName(currentDocument);
        DocumentLabel.Text = name + (dirty ? "  *" : "");
        Title = $"{name}{(dirty ? " *" : "")} - Chromatic Editor";
        int index = Editor.CaretIndex;
        int line = Editor.GetLineIndexFromCharacterIndex(index);
        int column = line < 0 ? 0 : index - Editor.GetCharacterIndexFromLineIndex(line);
        PositionLabel.Text = $"Ln {Math.Max(0, line) + 1}, Col {column + 1}";
    }

    private string GetDocumentName(EditorDocument document)
    {
        if (document.IsRecovered)
            return string.IsNullOrEmpty(document.RecoverySuggestedName)
                ? "Recovered document" : $"Recovered: {document.RecoverySuggestedName}";
        if (document.FilePath is not null) return Path.GetFileName(document.FilePath);
        int index = 0;
        foreach (EditorDocument untitled in documents.Where(item => item.FilePath is null && !item.IsRecovered))
        {
            index++;
            if (ReferenceEquals(untitled, document)) return index == 1 ? "Untitled" : $"Untitled {index}";
        }
        return "Untitled";
    }

    private bool ConfirmDiscard()
    {
        if (!IsDirty) return true;

        MessageBoxResult result = NoticeDialog.Show(this, "Save your changes first?", "Unsaved changes",
            MessageBoxButton.YesNoCancel);
        return result == MessageBoxResult.No || (result == MessageBoxResult.Yes && SaveDocument(false));
    }

    private void NewDocument()
    {
        CreateDocument();
        Editor.Focus();
    }

    private void OpenDocument()
    {
        var dialog = new FileBrowserDialog(this, saving: false, InitialDirectory(), "");
        if (dialog.ShowDialog() != true) return;
        try
        {
            string selectedPath = dialog.SelectedPath!;
            lastDirectory = Path.GetDirectoryName(selectedPath)!;
            string fullPath = Path.GetFullPath(selectedPath);
            EditorDocument? existing = documents.FirstOrDefault(document =>
                document.FilePath is not null &&
                string.Equals(Path.GetFullPath(document.FilePath), fullPath, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                DocumentTabs.SelectedItem = existing.Tab;
                Editor.Focus();
                return;
            }
            byte[] bytes = File.ReadAllBytes(selectedPath);
            bool hasBom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
            string text = StrictUtf8.GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
            CreateDocument(text, selectedPath, hasBom);
            Editor.Focus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException or ArgumentException or NotSupportedException or SecurityException)
        {
            NoticeDialog.Show(this, $"Could not open this UTF-8 file:\n{ex.Message}", "Open failed");
        }
    }

    private void SetDocumentText(string text)
    {
        suppressRecovery = true;
        try
        {
            Editor.IsUndoEnabled = false;
            Editor.Text = text;
            Editor.IsUndoEnabled = true;
        }
        finally { suppressRecovery = false; }
    }

    private bool SaveDocument(bool saveAs)
    {
        EditorDocument document = activeDocument ?? throw new InvalidOperationException("No document is active.");
        string? destination = document.FilePath;
        if (saveAs || destination is null)
        {
            string directory = destination is null ? InitialDirectory() : Path.GetDirectoryName(destination)!;
            var dialog = new FileBrowserDialog(this, saving: true, directory,
                destination is null ? document.RecoverySuggestedName ?? "Untitled.txt" : Path.GetFileName(destination));
            if (dialog.ShowDialog() != true) return false;
            destination = dialog.SelectedPath!;
            lastDirectory = Path.GetDirectoryName(destination)!;
        }
        try
        {
            File.WriteAllText(destination, Editor.Text, new UTF8Encoding(document.IncludeBom, true));
            document.FilePath = destination;
            document.SavedText = Editor.Text;
            document.IsRecovered = false;
            document.RecoverySuggestedName = null;
            ClearRecovery(document);
            UpdateStatus();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EncoderFallbackException or ArgumentException or NotSupportedException or SecurityException)
        {
            NoticeDialog.Show(this, $"Could not save the file:\n{ex.Message}", "Save failed");
            return false;
        }
    }

    private void LoadShortcuts(bool showSuccess)
    {
        try
        {
            if (!File.Exists(ShortcutsPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ShortcutsPath)!);
                File.WriteAllText(ShortcutsPath, "[\n]\n", StrictUtf8);
            }
            shortcuts = ShortcutConfig.Parse(File.ReadAllText(ShortcutsPath));
            if (showSuccess)
                NoticeDialog.Show(this, "Shortcuts reloaded.", "Shortcuts");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            NoticeDialog.Show(this, $"Could not load shortcuts. Existing shortcuts are still active.\n\n{ex.Message}",
                "Shortcuts error");
        }
    }

    private void EditShortcuts_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(ShortcutsPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ShortcutsPath)!);
                File.WriteAllText(ShortcutsPath, "[\n]\n", StrictUtf8);
            }
            Process.Start(new ProcessStartInfo(ShortcutsPath) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            NoticeDialog.Show(this, $"Could not open shortcuts:\n{ex.Message}", "Shortcuts error");
        }
    }

    private string InitialDirectory() =>
        Directory.Exists(lastDirectory) ? lastDirectory : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (!shortcuts.TryGetValue(new Shortcut(key, Keyboard.Modifiers), out string? command)) return;
        e.Handled = true;
        switch (command)
        {
            case "workbench.action.files.newUntitledFile": NewDocument(); break;
            case "workbench.action.files.openFile": OpenDocument(); break;
            case "workbench.action.files.save": SaveDocument(false); break;
            case "workbench.action.files.saveAs": SaveDocument(true); break;
            case "workbench.action.files.close": CloseCurrentTab(); break;
            case "workbench.action.files.print": PrintActiveDocument(); break;
            case "workbench.action.files.pageSetup": ShowPageSetup(); break;
            case "actions.find": ShowFind(false); break;
            case "editor.action.startFindReplaceAction": ShowFind(true); break;
            case "editor.action.toggleWordWrap": ToggleWrap(); break;
            case "workbench.action.zoomIn": ChangeZoom(1); break;
            case "workbench.action.zoomOut": ChangeZoom(-1); break;
            case "workbench.action.zoomReset": ResetZoom(); break;
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        foreach (EditorDocument document in documents.ToArray())
        {
            DocumentTabs.SelectedItem = document.Tab;
            if (!ConfirmDiscard())
            {
                e.Cancel = true;
                return;
            }
        }
        CloseRecovery();
    }
    private void Editor_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        UpdateStatus();
        if (!suppressRecovery && activeDocument is not null && recoveryTimer is not null)
            activeDocument.RecoveryPending = true;
    }
    private void Editor_SelectionChanged(object sender, RoutedEventArgs e) => UpdateStatus();
    private void New_Click(object sender, RoutedEventArgs e) => NewDocument();
    private void Open_Click(object sender, RoutedEventArgs e) => OpenDocument();
    private void Save_Click(object sender, RoutedEventArgs e) => SaveDocument(false);
    private void SaveAs_Click(object sender, RoutedEventArgs e) => SaveDocument(true);
    private void ReloadShortcuts_Click(object sender, RoutedEventArgs e) => LoadShortcuts(showSuccess: true);
    private void ChangeTheme_Click(object sender, RoutedEventArgs e) => ChangeTheme();

    private EditorDocument CreateDocument(string text = "", string? path = null, bool hasBom = false)
    {
        var editor = new TextBox
        {
            Style = (Style)FindResource("DocumentEditor"),
            FontFamily = new FontFamily(preferences.FontFamily),
            FontSize = preferences.FontSize,
            TextWrapping = preferences.WordWrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            HorizontalScrollBarVisibility = preferences.WordWrap
                ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
            Text = text
        };
        editor.TextChanged += Editor_TextChanged;
        editor.SelectionChanged += Editor_SelectionChanged;
        var document = new EditorDocument(editor)
        {
            FilePath = path,
            SavedText = editor.Text,
            IncludeBom = hasBom
        };
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        document.TabTitle = new TextBlock
        {
            Text = path is null ? "Untitled" : Path.GetFileName(path),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        header.Children.Add(document.TabTitle);
        var closeButton = new Button
        {
            Content = "x",
            Tag = document,
            Padding = new Thickness(4, 0, 4, 0),
            MinWidth = 20,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            ToolTip = "Close tab"
        };
        System.Windows.Automation.AutomationProperties.SetName(closeButton, "Close tab");
        closeButton.Click += CloseTab_Click;
        header.Children.Add(closeButton);
        document.Tab = new TabItem { Header = header, Tag = document };
        documents.Add(document);
        DocumentTabs.Items.Add(document.Tab);
        DocumentTabs.SelectedItem = document.Tab;
        if (activeDocument != document) SetActiveDocument(document);
        return document;
    }

    private void SetActiveDocument(EditorDocument document)
    {
        if (ReferenceEquals(activeDocument, document)) return;
        if (activeDocument is not null)
        {
            SaveRecoveryForDocument(activeDocument);
            EditorHost.Children.Remove(activeDocument.Editor);
        }
        activeDocument = document;
        EditorHost.Children.Add(document.Editor);
        UpdateStatus();
        document.Editor.Focus();
    }

    private void DocumentTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DocumentTabs.SelectedItem is TabItem { Tag: EditorDocument document })
            SetActiveDocument(document);
    }

    private void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: EditorDocument document }) return;
        CloseDocument(document);
    }

    private void CloseCurrentTab()
    {
        if (activeDocument is not null) CloseDocument(activeDocument);
    }

    private void CloseDocument(EditorDocument document)
    {
        DocumentTabs.SelectedItem = document.Tab;
        if (!ConfirmDiscard()) return;
        ClearRecovery(document);
        document.RecoveryStore?.Dispose();
        documents.Remove(document);
        DocumentTabs.Items.Remove(document.Tab);
        if (ReferenceEquals(activeDocument, document))
        {
            EditorHost.Children.Clear();
            activeDocument = null;
        }
        if (documents.Count == 0) CreateDocument();
    }

    private void Print_Click(object sender, RoutedEventArgs e) => PrintActiveDocument();
    private void PageSetup_Click(object sender, RoutedEventArgs e) => ShowPageSetup();
}
