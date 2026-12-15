using Chromatic.Updates;
using Velopack;

namespace ChromaticTables;

public static class Program
{
    private const string ProgId = "ChromaticTables.Table";
    private static readonly string[] Extensions = [".csv", ".xlsx", ".ods"];

    [STAThread]
    public static void Main()
    {
        // Must be first: handles Velopack's install, update and uninstall hooks, then returns.
        VelopackApp.Build()
            .OnFirstRun(_ => ShortcutSetup.MarkFirstRun())
            .OnAfterInstallFastCallback(_ => { RegisterFileTypes(); ShellIcons.Refresh(); })
            // Versions before 1.0.4 had no icon; without a refresh Windows keeps showing the generic one.
            .OnAfterUpdateFastCallback(_ => { RegisterFileTypes(); ShellIcons.Refresh(); })
            .OnBeforeUninstallFastCallback(_ => FileAssociations.Unregister(ProgId, Extensions))
            .Run();
        // Also on every start of an installed copy, so each user of a machine-wide install gets "Open with".
        if (AppUpdater.IsInstalled) RegisterFileTypes();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    private static void RegisterFileTypes() =>
        FileAssociations.Register(ProgId, "Chromatic Tables", "Table file", Extensions);
}
