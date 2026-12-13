namespace ChromaticEditor;

public sealed record Theme(
    string Name, string ShellBackground, string ShellForeground, string MutedForeground,
    string ButtonBackground, string ButtonBorder, string Accent, string EditorBackground,
    string HeaderBackground, string EditorForeground, string SecondaryAccent, string Selection);

public static class Themes
{
    public static IReadOnlyList<Theme> All { get; } = Array.AsReadOnly(new[]
    {
        new Theme("Lemon Pop", "#FFF9D8", "#242138", "#665F73", "#FFFFFF", "#E9DE9D",
            "#F8E63A", "#242138", "#312D47", "#FFFDF2", "#6CE4E4", "#C348A2"),
        new Theme("Cyan Current", "#DDF9F8", "#17343B", "#48646A", "#FFFFFF", "#9DDAD8",
            "#68E7E0", "#142D3B", "#1D4050", "#F2FFFF", "#F8E771", "#DB5C9B"),
        new Theme("Magenta Bloom", "#FCE5F2", "#3B2038", "#705469", "#FFFFFF", "#E9B6D3",
            "#FF96CF", "#382339", "#4A2C48", "#FFF5FB", "#8CEFE5", "#D84C9C"),
        new Theme("Mint Garden", "#E5FAE8", "#20392D", "#4E6857", "#FFFFFF", "#B6DFC0",
            "#A5E983", "#1E342B", "#294738", "#F5FFF6", "#F9E67A", "#D55A9E"),
        new Theme("Peach Sunset", "#FFF0E1", "#3B2C32", "#705C60", "#FFFFFF", "#ECCAB6",
            "#FFC38B", "#382A35", "#4B3743", "#FFF9F2", "#8DE8E1", "#CE579C")
    });

    public static Theme ChooseDifferent(string? previousName, Random random)
    {
        int previous = -1;
        for (int i = 0; i < All.Count; i++)
            if (All[i].Name == previousName) { previous = i; break; }

        int choice = random.Next(previous < 0 ? All.Count : All.Count - 1);
        if (previous >= 0 && choice >= previous) choice++;
        return All[choice];
    }
}
