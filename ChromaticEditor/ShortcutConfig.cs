using System.Text.Json;
using System.Windows.Input;

namespace ChromaticEditor;

public readonly record struct Shortcut(Key Key, ModifierKeys Modifiers);

public static class ShortcutConfig
{
    private static readonly HashSet<string> Commands =
    [
        "workbench.action.files.newUntitledFile",
        "workbench.action.files.openFile",
        "workbench.action.files.save",
        "workbench.action.files.saveAs",
        "workbench.action.files.close",
        "workbench.action.files.print",
        "workbench.action.files.pageSetup",
        "actions.find",
        "editor.action.startFindReplaceAction",
        "editor.action.toggleWordWrap",
        "workbench.action.zoomIn",
        "workbench.action.zoomOut",
        "workbench.action.zoomReset",
        "workbench.action.gotoLine",
        "editor.action.nextMatchFindAction",
        "editor.action.previousMatchFindAction"
    ];

    public static Dictionary<Shortcut, string> Defaults() => new()
    {
        [new(Key.N, ModifierKeys.Control)] = "workbench.action.files.newUntitledFile",
        [new(Key.O, ModifierKeys.Control)] = "workbench.action.files.openFile",
        [new(Key.S, ModifierKeys.Control)] = "workbench.action.files.save",
        [new(Key.S, ModifierKeys.Control | ModifierKeys.Shift)] = "workbench.action.files.saveAs",
        [new(Key.W, ModifierKeys.Control)] = "workbench.action.files.close",
        [new(Key.P, ModifierKeys.Control)] = "workbench.action.files.print",
        [new(Key.P, ModifierKeys.Control | ModifierKeys.Shift)] = "workbench.action.files.pageSetup",
        [new(Key.F, ModifierKeys.Control)] = "actions.find",
        [new(Key.H, ModifierKeys.Control)] = "editor.action.startFindReplaceAction",
        [new(Key.Z, ModifierKeys.Alt)] = "editor.action.toggleWordWrap",
        [new(Key.OemPlus, ModifierKeys.Control)] = "workbench.action.zoomIn",
        [new(Key.OemPlus, ModifierKeys.Control | ModifierKeys.Shift)] = "workbench.action.zoomIn",
        [new(Key.Add, ModifierKeys.Control)] = "workbench.action.zoomIn",
        [new(Key.OemMinus, ModifierKeys.Control)] = "workbench.action.zoomOut",
        [new(Key.Subtract, ModifierKeys.Control)] = "workbench.action.zoomOut",
        [new(Key.D0, ModifierKeys.Control)] = "workbench.action.zoomReset",
        [new(Key.G, ModifierKeys.Control)] = "workbench.action.gotoLine",
        [new(Key.F3, ModifierKeys.None)] = "editor.action.nextMatchFindAction",
        [new(Key.F3, ModifierKeys.Shift)] = "editor.action.previousMatchFindAction"
    };

    public static Dictionary<Shortcut, string> Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Invalid JSON: {ex.Message}", ex);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new FormatException("The shortcuts file must contain a JSON array.");
            var bindings = Defaults();
            int index = 0;
            foreach (JsonElement entry in document.RootElement.EnumerateArray())
            {
                index++;
                if (entry.ValueKind != JsonValueKind.Object)
                    throw new FormatException($"Shortcut {index} must be an object.");
                foreach (JsonProperty property in entry.EnumerateObject())
                    if (property.Name is not ("key" or "command"))
                        throw new FormatException($"Shortcut {index}: '{property.Name}' is not supported. Only 'key' and 'command' are supported.");
                if (!entry.TryGetProperty("key", out JsonElement keyValue) || keyValue.ValueKind != JsonValueKind.String ||
                    !entry.TryGetProperty("command", out JsonElement commandValue) || commandValue.ValueKind != JsonValueKind.String)
                    throw new FormatException($"Shortcut {index} needs string 'key' and 'command' fields.");
                string keyText = keyValue.GetString()!;
                string command = commandValue.GetString()!;
                bool remove = command.StartsWith("-", StringComparison.Ordinal);
                if (remove) command = command[1..];
                if (!Commands.Contains(command))
                    throw new FormatException($"Shortcut {index}: unsupported command '{command}'.");
                Shortcut shortcut = ParseKey(keyText, index);
                if (remove)
                {
                    if (bindings.TryGetValue(shortcut, out string? existing) && existing == command)
                        bindings.Remove(shortcut);
                }
                else bindings[shortcut] = command;
            }
            return bindings;
        }
    }

    private static Shortcut ParseKey(string text, int index)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsWhiteSpace))
            throw new FormatException($"Shortcut {index}: provide one key combination; chords are not supported.");
        string[] parts = text.Split('+');
        ModifierKeys modifiers = ModifierKeys.None;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            ModifierKeys modifier = parts[i].ToLowerInvariant() switch
            {
                "ctrl" => ModifierKeys.Control,
                "shift" => ModifierKeys.Shift,
                "alt" => ModifierKeys.Alt,
                "win" => ModifierKeys.Windows,
                _ => throw new FormatException($"Shortcut {index}: unknown modifier '{parts[i]}'.")
            };
            if ((modifiers & modifier) != 0)
                throw new FormatException($"Shortcut {index}: duplicate modifier '{parts[i]}'.");
            modifiers |= modifier;
        }
        try
        {
            var converter = new KeyConverter();
            object? converted = converter.ConvertFromInvariantString(parts[^1]);
            if (converted is Key key && key != Key.None && key is not (Key.LeftCtrl or Key.RightCtrl or
                Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin))
                return new Shortcut(key, modifiers);
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException)
        {
            throw new FormatException($"Shortcut {index}: unknown key '{parts[^1]}'.", ex);
        }
        throw new FormatException($"Shortcut {index}: unknown key '{parts[^1]}'.");
    }
}
