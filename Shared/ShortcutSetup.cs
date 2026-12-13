using System.IO;
using System.Windows;
using System.Windows.Controls;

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
            ("Desktop", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), fileName)),
            ("Start menu", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), fileName)),
        };

        var boxes = new List<(CheckBox Box, string Path)>();
        var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (label, path) in shortcuts.Where(s => File.Exists(s.Path)))
        {
            var box = new CheckBox { Content = label, IsChecked = true, FontSize = 14, Margin = new Thickness(0, 4, 0, 4) };
            box.SetResourceReference(Control.ForegroundProperty, "ShellForeground");
            boxes.Add((box, path));
            list.Children.Add(box);
        }
        if (boxes.Count == 0) return;

        // Closing the dialog without OK keeps every shortcut, matching the checked defaults.
        if (ThemedDialog.Show(owner, applyTheme, "Shortcuts", $"Where should {appTitle} have shortcuts?", list, "OK") != 0)
            return;
        foreach (var (box, path) in boxes)
        {
            if (box.IsChecked == true) continue;
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
