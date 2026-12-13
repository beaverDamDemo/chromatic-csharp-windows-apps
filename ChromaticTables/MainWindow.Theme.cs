using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Media;
using ChromaticEditor;

namespace ChromaticTables;

public partial class MainWindow
{
    private readonly string? themePath;
    private int themeIndex;
    private static readonly string[] ThemeBrushKeys =
    [
        "ShellBackground", "ShellForeground", "MutedForeground", "ButtonBackground",
        "ButtonBorder", "Accent", "HeaderBackground", "EditorForeground"
    ];

    private void LoadTheme()
    {
        if (themePath is not null)
        {
            try
            {
                string name = File.ReadAllText(themePath).Trim();
                int index = TableThemes.All.ToList().FindIndex(theme => theme.Name == name);
                if (index < 0)
                    throw new InvalidDataException("The saved theme is not recognized.");
                themeIndex = index;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or SecurityException)
            {
                string message = $"Could not load the saved theme:\n{ex.Message}";
                Loaded += (_, _) => new ErrorDialog(this, message).ShowDialog();
            }
        }
        ApplyTheme(TableThemes.All[themeIndex]);
    }

    private void ChangeTheme_Click(object sender, RoutedEventArgs e)
    {
        themeIndex = (themeIndex + 1) % TableThemes.All.Count;
        Theme theme = TableThemes.All[themeIndex];
        ApplyTheme(theme);
        if (themePath is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(themePath)!);
            File.WriteAllText(themePath, theme.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            new ErrorDialog(this, $"The theme changed, but could not be saved:\n{ex.Message}").ShowDialog();
        }
    }

    private void ApplyTheme(Theme theme)
    {
        string[] colors =
        [
            theme.ShellBackground, theme.ShellForeground, theme.MutedForeground, theme.ButtonBackground,
            theme.ButtonBorder, theme.Accent, theme.HeaderBackground, theme.EditorForeground
        ];
        for (int i = 0; i < ThemeBrushKeys.Length; i++)
            Resources[ThemeBrushKeys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
        ThemeButton.ToolTip = $"Change theme. Current theme: {theme.Name}.";
    }

    internal static void ApplyDialogTheme(Window owner, Window dialog)
    {
        dialog.Owner = owner;
        foreach (string key in ThemeBrushKeys)
            if (owner.TryFindResource(key) is object brush)
                dialog.Resources[key] = brush;
    }
}
