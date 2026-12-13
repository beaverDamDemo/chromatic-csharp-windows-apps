using System.Diagnostics;
using System.Windows;
using Velopack;
using Velopack.Sources;

namespace Chromatic.Updates;

/// <summary>
/// Checks GitHub Releases for a newer version and downloads it. A downloaded update is
/// installed when the app exits, or straight away if the user chooses to restart.
/// </summary>
public static class AppUpdater
{
    public const string RepositoryUrl = "https://github.com/beaverDamDemo/chromatic-csharp-windows-apps";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static UpdateManager? manager;
    private static VelopackAsset? pending;
    private static bool restartAfterExit;

    private static UpdateManager Manager =>
        manager ??= new UpdateManager(new GithubSource(RepositoryUrl, accessToken: null, prerelease: false));

    /// <summary>False when started from Visual Studio or <c>dotnet run</c>: only installed copies update.</summary>
    public static bool IsInstalled => Manager.IsInstalled;

    public static string? CurrentVersion => Manager.CurrentVersion?.ToString();

    /// <summary>
    /// Returns the version that is downloaded and ready to install, or null when already up to date
    /// or not installed. Throws if GitHub can't be reached.
    /// </summary>
    public static async Task<string?> CheckAndDownloadAsync()
    {
        if (!Manager.IsInstalled) return null;
        await Gate.WaitAsync();
        try
        {
            if (pending is null)
            {
                UpdateInfo? update = await Manager.CheckForUpdatesAsync();
                if (update is null) return null;
                await Manager.DownloadUpdatesAsync(update);
                pending = update.TargetFullRelease;
                Application.Current.Exit += (_, _) =>
                    Manager.WaitExitThenApplyUpdates(pending, silent: true, restart: restartAfterExit);
            }
            return pending.Version.ToString();
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Like <see cref="CheckAndDownloadAsync"/>, but returns null instead of throwing.</summary>
    public static async Task<string?> TryCheckAndDownloadAsync()
    {
        try
        {
            return await CheckAndDownloadAsync();
        }
        catch (Exception ex)
        {
            // Being offline or rate-limited by GitHub must never break the app.
            Debug.WriteLine($"Update check failed: {ex}");
            return null;
        }
    }

    /// <summary>
    /// Closes the window, which runs its usual unsaved-changes prompts. If it closes,
    /// the downloaded update is installed and the app starts again.
    /// </summary>
    public static void RestartToUpdate(Window window)
    {
        restartAfterExit = true;
        window.Close();
        if (window.IsVisible) restartAfterExit = false; // the user cancelled closing
    }
}
