using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Chromatic.Updates;

/// <summary>
/// Windows caches icons by file path. Updates keep the exe at the same path (...\current\App.exe), so when a
/// release changes the icon, shortcuts, pinned taskbar buttons and Explorer keep showing the old one. Called
/// after install and update to make Windows read the icon again.
/// </summary>
public static class ShellIcons
{
    public static void Refresh()
    {
        try
        {
            SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
            // Rebuilds the icon cache for the current user; it's the documented way since Windows 10.
            string tool = Path.Combine(Environment.SystemDirectory, "ie4uinit.exe");
            if (File.Exists(tool))
                Process.Start(new ProcessStartInfo(tool, "-show") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // A stale icon is cosmetic; never fail an install or update because of it.
            Debug.WriteLine($"Icon refresh failed: {ex}");
        }
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
