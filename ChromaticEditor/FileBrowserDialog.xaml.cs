using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ChromaticEditor;

public partial class FileBrowserDialog : Window
{
    private readonly bool saving;
    private string currentDirectory = "";

    public string? SelectedPath { get; private set; }
    public string CurrentDirectory => currentDirectory;

    public FileBrowserDialog(Window owner, bool saving, string initialDirectory, string fileName)
    {
        InitializeComponent();
        DialogTheme.Apply(owner, this);
        this.saving = saving;
        Title = saving ? "Save file" : "Open file";
        Heading.Text = Title;
        ConfirmButton.Content = saving ? "Save" : "Open";
        FileNameBox.Text = fileName;
        Loaded += (_, _) => Navigate(initialDirectory);
    }

    private void Navigate(string path)
    {
        try
        {
            string directory = Path.GetFullPath(path);
            var items = new DirectoryInfo(directory).EnumerateFileSystemInfos()
                .Where(item => item is DirectoryInfo || FileTypeBox.SelectedIndex == 1 ||
                               item.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item is not DirectoryInfo)
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(item => new FileEntry(item.Name, item.FullName, item is DirectoryInfo))
                .ToList();
            currentDirectory = directory;
            LocationBox.Text = directory;
            Entries.ItemsSource = items;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            NoticeDialog.Show(this, $"Could not open this folder:\n{ex.Message}", "Folder unavailable");
            LocationBox.Text = currentDirectory;
        }
    }

    private void Confirm()
    {
        try
        {
            string name = FileNameBox.Text.Trim();
            if (name.Length == 0)
            {
                NoticeDialog.Show(this, "Enter a file name or select a file.", "File name required");
                return;
            }
            if (currentDirectory.Length == 0)
            {
                NoticeDialog.Show(this, "Choose an available folder first.", "Folder required");
                return;
            }
            string path = Path.GetFullPath(name, currentDirectory);
            if (Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("The file name contains invalid characters.");
            if (Directory.Exists(path))
            {
                Navigate(path);
                FileNameBox.Clear();
                return;
            }
            if (saving && !Path.HasExtension(path)) path += ".txt";
            if (!Directory.Exists(Path.GetDirectoryName(path)))
            {
                NoticeDialog.Show(this, "The destination folder does not exist.", "Folder unavailable");
                return;
            }
            if (!saving && !File.Exists(path))
            {
                NoticeDialog.Show(this, "The selected file does not exist.", "File not found");
                return;
            }
            if (saving && File.Exists(path) &&
                NoticeDialog.Show(this, $"A file named '{Path.GetFileName(path)}' already exists. Replace it?",
                    "Replace file?", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            SelectedPath = path;
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            NoticeDialog.Show(this, $"Could not use this file name:\n{ex.Message}", "Invalid file name");
        }
    }

    private void OpenSelected()
    {
        if (Entries.SelectedItem is not FileEntry entry) return;
        if (entry.IsDirectory)
        {
            Navigate(entry.FullPath);
            FileNameBox.Clear();
        }
        else
        {
            FileNameBox.Text = entry.Name;
            Confirm();
        }
    }

    private void Entries_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Entries.SelectedItem is FileEntry { IsDirectory: false } entry)
            FileNameBox.Text = entry.Name;
    }

    private void Entries_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(Entries, source) is ListBoxItem)
            OpenSelected();
    }
    private void Entries_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; OpenSelected(); }
    }
    private void FileNameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; Confirm(); }
    }
    private void LocationBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; Navigate(LocationBox.Text); }
    }
    private void Go_Click(object sender, RoutedEventArgs e) => Navigate(LocationBox.Text);
    private void Up_Click(object sender, RoutedEventArgs e)
    {
        if (currentDirectory.Length == 0) return;
        string? parent = Directory.GetParent(currentDirectory)?.FullName;
        if (parent is not null) Navigate(parent);
    }
    private void Confirm_Click(object sender, RoutedEventArgs e) => Confirm();
    private void FileTypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (currentDirectory.Length != 0) Navigate(currentDirectory);
    }

    private sealed record FileEntry(string Name, string FullPath, bool IsDirectory)
    {
        public string Kind => IsDirectory ? "FOLDER" : "FILE";
    }
}
