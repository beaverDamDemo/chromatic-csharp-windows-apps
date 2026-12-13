using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Chromatic.Updates;

/// <summary>
/// The installer always creates Desktop and Start menu shortcuts. On the first run after
/// installing, this lets the user keep or remove each one. Velopack does not re-create
/// shortcuts the user removed when it applies updates.
/// </summary>
public static class ShortcutSetup
{
    private static bool firstRun;

    /// <summary>Called from Velopack's first-run hook in Main.</summary>
    public static void MarkFirstRun() => firstRun = true;

    /// <param name="appTitle">Must match --packTitle in scripts/release.ps1; Velopack names the shortcuts after it.</param>
    /// <param name="applyTheme">The app's own dialog theming (sets Owner and copies the theme brushes).</param>
    public static void OfferChoice(Window owner, string appTitle, Action<Window, Window> applyTheme)
    {
        if (!firstRun) return;
        firstRun = false;

        string fileName = appTitle + ".lnk";
        var shortcuts = new (string Label, string Path)[]
        {
            ("Desktop", System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), fileName)),
            ("Start menu", System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), fileName)),
        };
        var existing = shortcuts.Where(s => File.Exists(s.Path)).ToList();
        if (existing.Count == 0) return;

        var dialog = new Window
        {
            Title = appTitle,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            FontFamily = new FontFamily("Segoe UI"),
        };
        applyTheme(owner, dialog);
        dialog.SetResourceReference(Control.BackgroundProperty, "ShellBackground");
        dialog.SetResourceReference(Control.ForegroundProperty, "ShellForeground");

        var panel = new StackPanel { Margin = new Thickness(24) };
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        var accent = new Border { Width = 10, Height = 30, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 12, 0) };
        accent.SetResourceReference(Border.BackgroundProperty, "Accent");
        heading.Children.Add(accent);
        heading.Children.Add(new TextBlock { Text = "Shortcuts", FontSize = 20, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(heading);
        panel.Children.Add(new TextBlock { Text = $"Where should {appTitle} have shortcuts?", FontSize = 14, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap });

        var boxes = new List<(CheckBox Box, string Path)>();
        foreach (var (label, path) in existing)
        {
            var box = new CheckBox { Content = label, IsChecked = true, FontSize = 14, Margin = new Thickness(0, 4, 0, 4) };
            box.SetResourceReference(Control.ForegroundProperty, "ShellForeground");
            boxes.Add((box, path));
            panel.Children.Add(box);
        }

        var ok = new Button
        {
            Content = "OK", IsDefault = true, MinWidth = 80, Padding = new Thickness(16, 8, 16, 8),
            FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0),
        };
        ok.SetResourceReference(Control.BackgroundProperty, "Accent");
        ok.SetResourceReference(Control.ForegroundProperty, "ShellForeground");
        ok.SetResourceReference(Control.BorderBrushProperty, "ButtonBorder");
        ok.Click += (_, _) => { dialog.DialogResult = true; };
        panel.Children.Add(ok);
        dialog.Content = panel;

        // Closing the dialog without OK keeps every shortcut, matching the checked defaults.
        if (dialog.ShowDialog() != true) return;
        foreach (var (box, path) in boxes)
        {
            if (box.IsChecked == true) continue;
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
