using System.Data;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using ChromaticEditor;
using ChromaticTables;

internal static class ThemeChecks
{
    public static void Run(string directory)
    {
        if (TableThemes.All.Count < 20 || TableThemes.All.Select(theme => theme.Name).Distinct().Count() != TableThemes.All.Count)
            throw new Exception("The table themes must have at least 20 unique names.");
        foreach (Theme theme in TableThemes.All.Skip(Themes.All.Count))
        {
            CheckContrast(theme.Name, theme.ShellForeground, theme.ShellBackground);
            CheckContrast(theme.Name, theme.MutedForeground, theme.ShellBackground);
            CheckContrast(theme.Name, theme.MutedForeground, theme.ButtonBackground);
            CheckContrast(theme.Name, theme.ShellForeground, theme.Accent);
            CheckContrast(theme.Name, theme.Accent, theme.HeaderBackground);
            CheckContrast(theme.Name, theme.EditorForeground, theme.HeaderBackground);
        }
        string path = Path.Combine(directory, "theme-check.txt");
        string settings = Path.Combine(directory, "theme-views");
        try
        {
            var window = new MainWindow(settings, path);
            var table = new DataTable();
            table.Columns.Add("A");
            table.Rows.Add("original");
            var sheetChoice = (ComboBox)window.FindName("SheetChoice");
            sheetChoice.ItemsSource = new[] { new SheetData("Sheet", table) };
            sheetChoice.SelectedIndex = 0;
            var grid = (DataGrid)window.FindName("TableGrid");
            var themeButton = (Button)window.FindName("ThemeButton");
            var openButton = (Button)window.FindName("OpenButton");
            Color initialBackground = ((SolidColorBrush)window.Background).Color;
            Color initialButton = ((SolidColorBrush)openButton.Background).Color;
            themeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Color changedBackground = ((SolidColorBrush)window.Background).Color;
            if (initialBackground == changedBackground ||
                initialButton == ((SolidColorBrush)openButton.Background).Color ||
                grid.Items.Count != 1 || ((DataRowView)grid.Items[0])["A"].ToString() != "original")
                throw new Exception("Changing theme did not update the window and button or preserve the table.");
            var colors = new HashSet<Color> { initialBackground, changedBackground };
            for (int i = 0; i < TableThemes.All.Count - 2; i++)
            {
                themeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                colors.Add(((SolidColorBrush)window.Background).Color);
            }
            if (colors.Count != TableThemes.All.Count)
                throw new Exception("The theme button did not cycle through all palettes.");
            themeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if (((SolidColorBrush)window.Background).Color != initialBackground)
                throw new Exception("Theme cycling did not return to the first palette.");
            for (int i = 0; i < Themes.All.Count; i++)
                themeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Color savedBackground = ((SolidColorBrush)window.Background).Color;
            foreach (string name in new[] { "OpenButton", "SaveButton", "SaveAsButton", "ExportButton", "DeleteColumnsButton",
                         "ColumnsButton", "CopyButton", "PrintButton", "ThemeButton" })
            {
                var button = (Button)window.FindName(name);
                if (button.Content is string || button.ToolTip is not string ||
                    string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)) ||
                    !ToolTipService.GetShowOnDisabled(button))
                    throw new Exception($"{name} is missing its icon, accessible name, or tooltip.");
            }

            var rows = table.DefaultView.Cast<DataRowView>().ToArray();
            new WindowInteropHelper(window).EnsureHandle();
            var preview = new PrintPreviewWindow(window, rows, ["A"], ["A"], [100], "Test");
            if (((SolidColorBrush)preview.Background).Color != savedBackground)
                throw new Exception("Print preview did not use the selected theme.");
            preview.Close();
            window.Close();

            var restored = new MainWindow(settings, path);
            if (((SolidColorBrush)restored.Background).Color != savedBackground ||
                !((string)((Button)restored.FindName("ThemeButton")).ToolTip).Contains(File.ReadAllText(path)))
                throw new Exception("The selected theme was not restored.");
            restored.Close();
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void CheckContrast(string name, string foreground, string background)
    {
        static double Luminance(string value)
        {
            var color = (Color)ColorConverter.ConvertFromString(value);
            static double Linear(byte channel)
            {
                double value = channel / 255.0;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        }

        double first = Luminance(foreground);
        double second = Luminance(background);
        double ratio = (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
        if (ratio < 4.5)
            throw new Exception($"{name} has insufficient text contrast ({ratio:F2}:1).");
    }
}
