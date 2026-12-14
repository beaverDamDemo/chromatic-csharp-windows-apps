using System.Windows.Controls;

namespace ChromaticEditor;

internal sealed class EditorDocument
{
    public TextBox Editor { get; }
    public TabItem Tab { get; set; } = null!;
    public TextBlock TabTitle { get; set; } = null!;
    public string? FilePath { get; set; }
    public string SavedText { get; set; } = "";
    /// <summary>The encoding and line breaks used when saving.</summary>
    public TextFileFormat Format { get; set; } = TextFileFormat.Default;
    /// <summary>The format the file had when it was last opened or saved.</summary>
    public TextFileFormat SavedFormat { get; set; } = TextFileFormat.Default;
    public bool IsRecovered { get; set; }
    public string? RecoverySuggestedName { get; set; }
    public RecoveryStore? RecoveryStore { get; set; }
    public bool RecoveryPending { get; set; }
    public bool HasRecoverySnapshot { get; set; }
    public bool RecoveryWarningShown { get; set; }

    public EditorDocument(TextBox editor)
    {
        Editor = editor;
    }

    public bool IsDirty => IsRecovered || Editor.Text != SavedText || Format != SavedFormat;
}
