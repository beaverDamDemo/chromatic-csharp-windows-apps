using Chromatic.Updates;
using Velopack;

namespace ChromaticEditor;

public static class Program
{
    private const string ProgId = "ChromaticEditor.Text";
    // Listed under right-click > Open with. This does not change the user's default app.
    private static readonly string[] Extensions =
        [".txt", ".log", ".md", ".ini", ".cfg", ".conf", ".json", ".xml", ".yaml", ".yml", ".csv", ".tsv"];

    [STAThread]
    public static void Main()
    {
        // Must be first: handles Velopack's install, update and uninstall hooks, then returns.
        VelopackApp.Build()
            .OnFirstRun(_ => ShortcutSetup.MarkFirstRun())
            .OnAfterInstallFastCallback(_ => RegisterFileTypes())
            .OnAfterUpdateFastCallback(_ => RegisterFileTypes())
            .OnBeforeUninstallFastCallback(_ => FileAssociations.Unregister(ProgId, Extensions))
            .Run();
        // Also on every start of an installed copy, so each user of a machine-wide install gets "Open with".
        if (AppUpdater.IsInstalled) RegisterFileTypes();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    private static void RegisterFileTypes() =>
        FileAssociations.Register(ProgId, "Chromatic Editor", "Text file", Extensions);
}
