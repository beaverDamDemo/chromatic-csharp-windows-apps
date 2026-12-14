using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace Chromatic.Updates;

/// <summary>
/// Lists the app under right-click → "Open with" for its file types, for the current user. It does not
/// take over the default app: Windows only lets the user change that. Velopack installs don't register
/// file types themselves, so the app does it on install, on update and on every start (which also covers
/// other users of a machine-wide install), and removes it on uninstall.
/// </summary>
public static class FileAssociations
{
    private const string ClassesKey = @"Software\Classes";

    /// <param name="progId">A unique name, such as "ChromaticTables.Table".</param>
    /// <param name="appTitle">Shown in the "Open with" menu.</param>
    /// <param name="extensions">With the leading dot, such as ".csv".</param>
    public static void Register(string progId, string appTitle, string typeName, IReadOnlyList<string> extensions,
        string? exePath = null)
    {
        exePath ??= Environment.ProcessPath;
        if (exePath is null) return;
        string command = $"\"{exePath}\" \"%1\"";
        try
        {
            using RegistryKey classes = Registry.CurrentUser.CreateSubKey(ClassesKey);
            using (RegistryKey? existing = classes.OpenSubKey($@"{progId}\shell\open\command"))
                if (existing?.GetValue("") as string == command &&
                    extensions.All(ext => HasOpenWith(classes, ext, progId)))
                    return; // already registered for this exe

            using (RegistryKey prog = classes.CreateSubKey(progId))
            {
                prog.SetValue("", typeName);
                prog.SetValue("FriendlyTypeName", typeName);
                using (RegistryKey icon = prog.CreateSubKey("DefaultIcon")) icon.SetValue("", $"\"{exePath}\",0");
                using (RegistryKey open = prog.CreateSubKey(@"shell\open"))
                    open.SetValue("FriendlyAppName", appTitle);
                using (RegistryKey cmd = prog.CreateSubKey(@"shell\open\command")) cmd.SetValue("", command);
            }

            using (RegistryKey app = classes.CreateSubKey($@"Applications\{Path.GetFileName(exePath)}"))
            {
                app.SetValue("FriendlyAppName", appTitle);
                using (RegistryKey cmd = app.CreateSubKey(@"shell\open\command")) cmd.SetValue("", command);
                using RegistryKey types = app.CreateSubKey("SupportedTypes");
                foreach (string ext in extensions) types.SetValue(ext, "");
            }

            foreach (string ext in extensions)
            {
                using RegistryKey openWith = classes.CreateSubKey($@"{ext}\OpenWithProgids");
                openWith.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);
            }
            NotifyShell();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            // Never stop the app from starting because the registry is locked down.
            System.Diagnostics.Debug.WriteLine($"File association failed: {ex}");
        }
    }

    public static void Unregister(string progId, IReadOnlyList<string> extensions, string? exePath = null)
    {
        exePath ??= Environment.ProcessPath;
        try
        {
            using RegistryKey? classes = Registry.CurrentUser.OpenSubKey(ClassesKey, writable: true);
            if (classes is null) return;
            classes.DeleteSubKeyTree(progId, throwOnMissingSubKey: false);
            if (exePath is not null)
                classes.DeleteSubKeyTree($@"Applications\{Path.GetFileName(exePath)}", throwOnMissingSubKey: false);
            foreach (string ext in extensions)
            {
                using RegistryKey? openWith = classes.OpenSubKey($@"{ext}\OpenWithProgids", writable: true);
                openWith?.DeleteValue(progId, throwOnMissingValue: false);
            }
            NotifyShell();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            System.Diagnostics.Debug.WriteLine($"Removing file association failed: {ex}");
        }
    }

    private static bool HasOpenWith(RegistryKey classes, string ext, string progId)
    {
        using RegistryKey? key = classes.OpenSubKey($@"{ext}\OpenWithProgids");
        return key?.GetValueNames().Contains(progId) == true;
    }

    private static void NotifyShell() => SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
