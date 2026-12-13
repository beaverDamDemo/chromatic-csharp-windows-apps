using System.Windows;
using System.Windows.Controls;
using Chromatic.Updates;

namespace ChromaticEditor;

public partial class MainWindow
{
    private UpdateController? updates;
    private UpdateController Updates => updates ??= new UpdateController(this, UpdateLabel, DialogTheme.Apply);

    private async void RunStartupTasks(object? sender, RoutedEventArgs e)
    {
        ShortcutSetup.OfferChoice(this, "Chromatic Editor", DialogTheme.Apply);
        await Updates.CheckInBackgroundAsync();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await Updates.CheckNowAsync((Button)sender);
}
