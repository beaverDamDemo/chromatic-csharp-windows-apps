using ChromaticEditor;

namespace ChromaticTables;

internal static class TableThemes
{
    public static IReadOnlyList<Theme> All { get; } = Array.AsReadOnly(Themes.All.Concat(new[]
    {
        Create("Sky Studio", "#C6E3EE", "#182D37", "#435E69", "#8FB7C8", "#91D6F0", "#203E4D"),
        Create("Coral Canvas", "#FFE6DC", "#402522", "#70534E", "#E6B8A7", "#FFB39B", "#50302C"),
        Create("Lilac Type", "#EEE5FA", "#302640", "#625574", "#CBB5E1", "#D5B8F4", "#403153"),
        Create("Sage Paper", "#E3EEDF", "#25382B", "#506754", "#B3CEAE", "#B5DEAA", "#304B37"),
        Create("Apricot Ink", "#FFEBD5", "#3B2C23", "#705C50", "#E8C8A6", "#FFC886", "#4A382C"),
        Create("Blueberry", "#DFE9FA", "#202C43", "#526077", "#B4C7E4", "#A9C9FA", "#2B3D5A"),
        Create("Rose Quartz", "#F8E3E8", "#3D2830", "#70545F", "#E1B7C4", "#F2B1C6", "#50333E"),
        Create("Sea Glass", "#DDF2EC", "#203A34", "#4C6961", "#A4D3C5", "#9FE0CB", "#2B5046"),
        Create("Buttercream", "#F9F0D8", "#383022", "#6A5D48", "#E0D0A7", "#F1D77E", "#4B3E29"),
        Create("Orchid", "#F4E2F3", "#3C263D", "#705470", "#DEB5DA", "#EAB3E4", "#503450"),
        Create("Pistachio", "#EDF2D7", "#303A23", "#5C694B", "#C8D6A5", "#C8DF91", "#3D4D2C"),
        Create("Powder Blue", "#E4F0F6", "#24333C", "#51636D", "#B2CEDD", "#A6D3E9", "#304652"),
        Create("Terracotta", "#F8E3DA", "#3E2A25", "#71564E", "#DDB8A9", "#EFAE95", "#51382F"),
        Create("Lavender Mist", "#E8E8F7", "#2D2B40", "#5E5B72", "#C2C0DF", "#C4BDF0", "#3B3955"),
        Create("Lime Sorbet", "#F0F5DB", "#323A22", "#626B4C", "#D0DDA4", "#D5E993", "#414C2B")
    }).ToArray());

    private static Theme Create(string name, string background, string foreground, string muted,
        string border, string accent, string header) =>
        new(name, background, foreground, muted, "#FFFFFF", border, accent,
            header, header, "#FFFFFF", accent, accent);
}
