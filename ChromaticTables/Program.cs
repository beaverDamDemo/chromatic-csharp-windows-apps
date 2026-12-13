using Chromatic.Updates;
using Velopack;

namespace ChromaticTables;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Must be first: handles Velopack's install, update and uninstall hooks, then returns.
        VelopackApp.Build().OnFirstRun(_ => ShortcutSetup.MarkFirstRun()).Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
