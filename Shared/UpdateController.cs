using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Chromatic.Updates;

/// <summary>The update UI shared by both apps: the status-bar label and the "Check for updates" button.</summary>
public sealed class UpdateController
{
    private readonly Window owner;
    private readonly TextBlock label;
    private readonly Action<Window, Window> applyTheme;
    private string? readyVersion;

    public UpdateController(Window owner, TextBlock label, Action<Window, Window> applyTheme)
    {
        this.owner = owner;
        this.label = label;
        this.applyTheme = applyTheme;
        label.Cursor = Cursors.Hand;
        label.MouseLeftButtonUp += (_, _) => { if (readyVersion is not null) OfferRestart(); };
    }

    /// <summary>Runs at startup: downloads any update quietly and shows the label when it is ready.</summary>
    public async Task CheckInBackgroundAsync() => ShowReady(await AppUpdater.TryCheckAndDownloadAsync());

    public async Task CheckNowAsync(Button button)
    {
        if (!AppUpdater.IsInstalled)
        {
            Notify("Check for updates", "Only installed copies of the app can update. This copy was started from a development build.");
            return;
        }

        button.IsEnabled = false;
        if (readyVersion is null) ShowLabel("Checking for updates…", null);
        string? version;
        try
        {
            version = await AppUpdater.CheckAndDownloadAsync();
        }
        catch (Exception ex)
        {
            if (readyVersion is null) label.Visibility = Visibility.Collapsed;
            Notify("Update check failed", $"Could not check for updates. Check your internet connection and try again.\n\n{ex.Message}");
            return;
        }
        finally
        {
            button.IsEnabled = true;
        }

        if (version is null)
        {
            label.Visibility = Visibility.Collapsed;
            Notify("Up to date", $"You have the latest version ({AppUpdater.CurrentVersion}).");
            return;
        }
        ShowReady(version);
        OfferRestart();
    }

    private void ShowReady(string? version)
    {
        if (version is null) return;
        readyVersion = version;
        ShowLabel($"Update {version} ready: restart", $"Click to restart and install version {version} now. Otherwise it installs when you close the app.");
    }

    private void ShowLabel(string text, string? toolTip)
    {
        label.Text = text;
        label.ToolTip = toolTip;
        label.Visibility = Visibility.Visible;
    }

    private void OfferRestart()
    {
        int choice = ThemedDialog.Show(owner, applyTheme, "Update ready",
            $"Version {readyVersion} has been downloaded. Restart now to install it? Otherwise it installs when you close the app.",
            null, "Later", "Restart now");
        if (choice == 1) AppUpdater.RestartToUpdate(owner);
    }

    private void Notify(string heading, string message) =>
        ThemedDialog.Show(owner, applyTheme, heading, message, null, "OK");
}
