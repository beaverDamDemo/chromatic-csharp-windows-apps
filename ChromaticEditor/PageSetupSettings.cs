using System.Windows;

namespace ChromaticEditor;

internal enum PaperKind
{
    A4,
    A3,
    Letter,
    Legal
}

internal sealed record PageSetupSettings(
    PaperKind Paper,
    bool Landscape,
    double LeftMargin,
    double TopMargin,
    double RightMargin,
    double BottomMargin)
{
    public static PageSetupSettings Default { get; } =
        new(PaperKind.A4, false, 1, 1, 1, 1);

    public Size PageSize
    {
        get
        {
            (double width, double height) = Paper switch
            {
                PaperKind.A3 => (11.69, 16.54),
                PaperKind.Letter => (8.5, 11),
                PaperKind.Legal => (8.5, 14),
                _ => (8.27, 11.69)
            };
            if (Landscape) (width, height) = (height, width);
            return new Size(width * 96, height * 96);
        }
    }

    public Thickness PagePadding => new(
        LeftMargin * 96, TopMargin * 96, RightMargin * 96, BottomMargin * 96);
}
