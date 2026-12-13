using System.Windows;

namespace ChromaticEditor;

internal static class DialogTheme
{
    private static readonly string[] BrushKeys =
    [
        "ShellBackground", "ShellForeground", "MutedForeground", "ButtonBackground",
        "ButtonBorder", "Accent", "EditorBackground", "HeaderBackground",
        "EditorForeground", "SecondaryAccent", "Selection"
    ];

    public static void Apply(Window owner, Window dialog)
    {
        dialog.Owner = owner;
        foreach (string key in BrushKeys)
            dialog.Resources[key] = owner.FindResource(key);
    }
}
