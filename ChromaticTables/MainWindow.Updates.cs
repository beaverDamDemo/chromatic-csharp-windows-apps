using System.Windows;
using System.Windows.Controls;
using Chromatic.Updates;

namespace ChromaticTables;

public partial class MainWindow
{
    private UpdateController? updates;
    private UpdateController Updates => updates ??= new UpdateController(this, UpdateLabel, ApplyDialogTheme);

    private async void RunStartupTasks(object? sender, RoutedEventArgs e)
    {
        ShortcutSetup.OfferChoice(this, "Chromatic Tables", ApplyDialogTheme);
        bool restored = OfferRecovery();
        string[] args = Environment.GetCommandLineArgs();
        if (args.Length > 2) new ErrorDialog(this, "Open one file at a time.").ShowDialog();
        else if (args.Length == 2 && (!restored || ConfirmDiscardEdits())) await OpenFileAsync(args[1]);
        await Updates.CheckInBackgroundAsync();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await Updates.CheckNowAsync((Button)sender);
}
