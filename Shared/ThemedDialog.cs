using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Chromatic.Updates;

/// <summary>A small dialog built in code, so both apps can share it; it uses the app's theme brushes.</summary>
internal static class ThemedDialog
{
    /// <param name="buttons">Left to right. The first cancels (Esc), the last is the default (Enter).</param>
    /// <returns>The index of the clicked button, or -1 if the dialog was closed another way.</returns>
    public static int Show(Window owner, Action<Window, Window> applyTheme, string heading, string message,
        UIElement? extra, params string[] buttons)
    {
        var dialog = new Window
        {
            Title = heading,
            Width = 440,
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
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        var accent = new Border { Width = 10, Height = 30, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 12, 0) };
        accent.SetResourceReference(Border.BackgroundProperty, "Accent");
        title.Children.Add(accent);
        title.Children.Add(new TextBlock { Text = heading, FontSize = 20, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(title);
        panel.Children.Add(new TextBlock { Text = message, FontSize = 14, LineHeight = 21, TextWrapping = TextWrapping.Wrap });
        if (extra is not null) panel.Children.Add(extra);

        int result = -1;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            bool isDefault = i == buttons.Length - 1;
            var button = new Button
            {
                Content = buttons[i], MinWidth = 80, Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(8, 0, 0, 0),
                FontWeight = FontWeights.SemiBold, IsDefault = isDefault, IsCancel = i == 0,
            };
            button.SetResourceReference(Control.BackgroundProperty, isDefault ? "Accent" : "ButtonBackground");
            button.SetResourceReference(Control.ForegroundProperty, "ShellForeground");
            button.SetResourceReference(Control.BorderBrushProperty, "ButtonBorder");
            button.Click += (_, _) => { result = index; dialog.Close(); };
            actions.Children.Add(button);
        }
        panel.Children.Add(actions);
        dialog.Content = panel;
        dialog.ShowDialog();
        return result;
    }
}
