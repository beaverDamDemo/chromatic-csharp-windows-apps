using System.Diagnostics;
using Velopack;
using Velopack.Sources;

namespace Chromatic.Updates;

/// <summary>
/// Checks GitHub Releases for a newer version, downloads it in the background,
/// and installs it after the app closes. The app is never restarted while the
/// user is working, so unsaved documents are not interrupted.
/// </summary>
public static class AppUpdater
{
    public const string RepositoryUrl = "https://github.com/beaverDamDemo/chromatic-csharp-windows-apps";

    /// <summary>
    /// Returns the version that will be installed when the app exits, or null when
    /// there is no update, the app is not an installed copy (e.g. run from Visual Studio
    /// or <c>dotnet run</c>), or the check failed. Never throws.
    /// </summary>
    public static async Task<string?> DownloadUpdateAsync()
    {
        try
        {
            var manager = new UpdateManager(new GithubSource(RepositoryUrl, accessToken: null, prerelease: false));
            if (!manager.IsInstalled) return null;

            UpdateInfo? update = await manager.CheckForUpdatesAsync();
            if (update is null) return null;

            await manager.DownloadUpdatesAsync(update);
            manager.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: true, restart: false);
            return update.TargetFullRelease.Version.ToString();
        }
        catch (Exception ex)
        {
            // Being offline or rate-limited by GitHub must never break the app.
            Debug.WriteLine($"Update check failed: {ex}");
            return null;
        }
    }
}
