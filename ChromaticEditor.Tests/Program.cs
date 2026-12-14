using System.Windows.Input;
using System.IO;
using ChromaticEditor;

const string Save = "workbench.action.files.save";
const string Open = "workbench.action.files.openFile";

var defaults = ShortcutConfig.Parse("[]");
Check(defaults[new Shortcut(Key.S, ModifierKeys.Control)] == Save, "default save");

var customized = ShortcutConfig.Parse("""
    [
      // Remove the old binding and add a new one.
      { "key": "ctrl+s", "command": "-workbench.action.files.save" },
      { "key": "ctrl+alt+s", "command": "workbench.action.files.save", },
      { "key": "ctrl+o", "command": "workbench.action.files.save" }
    ]
    """);
Check(!customized.ContainsKey(new Shortcut(Key.S, ModifierKeys.Control)), "removed default");
Check(customized[new Shortcut(Key.S, ModifierKeys.Control | ModifierKeys.Alt)] == Save, "new shortcut");
Check(customized[new Shortcut(Key.O, ModifierKeys.Control)] == Save, "last binding wins");
Check(defaults[new Shortcut(Key.O, ModifierKeys.Control)] == Open, "defaults remain independent");

ExpectInvalid("""[{"key":"ctrl+k ctrl+s","command":"workbench.action.files.save"}]""");
ExpectInvalid("""[{"key":"ctrl+s","command":"workbench.action.files.save","when":"editorTextFocus"}]""");
ExpectInvalid("""[{"key":"ctrl+s","command":"unknown.command"}]""");
ExpectInvalid("""[{"key":"ctrl+ctrl+s","command":"workbench.action.files.save"}]""");
ExpectInvalid("""[{"key":"ctrl+notakey","command":"workbench.action.files.save"}]""");
ExpectInvalid("{");

var random = new Random(42);
foreach (Theme theme in Themes.All)
{
    for (int i = 0; i < 100; i++)
        Check(Themes.ChooseDifferent(theme.Name, random).Name != theme.Name, "new theme differs from previous");
}
Check(Themes.All.Contains(Themes.ChooseDifferent(null, random)), "first launch selects a known theme");
Check(Themes.All.Contains(Themes.ChooseDifferent("unknown", random)), "unknown previous theme selects a known theme");

Check(TextSearch.FindNext("One one", "one", 0, false) == 0, "case-insensitive find");
Check(TextSearch.FindNext("One one", "one", 1, true) == 4, "case-sensitive find");
Check(TextSearch.FindNext("abc", "abc", 1, false) == 0, "wrapped match crossing the starting position");
Check(TextSearch.FindNext("abc", "", 0, false) == -1, "empty search");
Check(TextSearch.ReplaceAll("one ONE one", "one", "two", false) == ("two two two", 3), "replace all ignoring case");
Check(TextSearch.ReplaceAll("one ONE", "one", "oneone", true) == ("oneone ONE", 1), "replace all does not reprocess replacements");
Check(TextSearch.ReplaceAll("text", "", "x", false) == ("text", 0), "empty replace");
Check(defaults[new Shortcut(Key.F, ModifierKeys.Control)] == "actions.find", "find shortcut");
Check(defaults[new Shortcut(Key.H, ModifierKeys.Control)] == "editor.action.startFindReplaceAction", "replace shortcut");
Check(defaults[new Shortcut(Key.W, ModifierKeys.Control)] == "workbench.action.files.close", "close-tab shortcut");
Check(defaults[new Shortcut(Key.P, ModifierKeys.Control)] == "workbench.action.files.print", "print shortcut");
Check(defaults[new Shortcut(Key.P, ModifierKeys.Control | ModifierKeys.Shift)] ==
      "workbench.action.files.pageSetup", "page-setup shortcut");
var editingBindings = ShortcutConfig.Parse("""
    [
      { "key": "ctrl+f", "command": "-actions.find" },
      { "key": "ctrl+alt+f", "command": "actions.find" },
      { "key": "ctrl+oemplus", "command": "workbench.action.zoomIn" }
    ]
    """);
Check(!editingBindings.ContainsKey(new Shortcut(Key.F, ModifierKeys.Control)), "remove find shortcut");
Check(editingBindings[new Shortcut(Key.F, ModifierKeys.Control | ModifierKeys.Alt)] == "actions.find", "remap find shortcut");
Check(editingBindings[new Shortcut(Key.OemPlus, ModifierKeys.Control)] == "workbench.action.zoomIn", "configure zoom shortcut");

Check(TextSearch.FindNext("cat concat cat", "cat", 1, false, wholeWord: true) == 11, "whole word skips 'concat'");
Check(TextSearch.FindPrevious("one two one", "one", 8, false) == 0, "find previous");
Check(TextSearch.FindPrevious("one two one", "one", 2, false) == 8, "find previous wraps to the end");
Check(TextSearch.FindPrevious("a_cat cat", "cat", 9, true, wholeWord: true) == 6, "find previous whole word");
Check(TextSearch.ReplaceAll("cat concat", "cat", "dog", false, wholeWord: true) == ("dog concat", 1), "replace whole words only");
Check(TextSearch.IsMatchAt("Cat", "cat", 0, false, false) && !TextSearch.IsMatchAt("Cat", "cat", 0, true, false), "match at position");
Check(defaults[new Shortcut(Key.G, ModifierKeys.Control)] == "workbench.action.gotoLine", "go-to-line shortcut");
Check(defaults[new Shortcut(Key.F3, ModifierKeys.None)] == "editor.action.nextMatchFindAction", "F3 shortcut");
Check(defaults[new Shortcut(Key.F3, ModifierKeys.Shift)] == "editor.action.previousMatchFindAction", "Shift+F3 shortcut");

var (lfText, lfFormat) = TextFileCodec.Decode(System.Text.Encoding.UTF8.GetBytes("a\nb\n"));
Check(lfText == "a\r\nb\r\n" && lfFormat == new TextFileFormat(TextEncodingKind.Utf8, LineEnding.Lf), "LF file is detected and shown with CRLF");
Check(System.Text.Encoding.UTF8.GetString(TextFileCodec.Encode(lfText, lfFormat)) == "a\nb\n", "LF file saves back as LF");
var (_, bomFormat) = TextFileCodec.Decode([0xEF, 0xBB, 0xBF, (byte)'x']);
Check(bomFormat.Encoding == TextEncodingKind.Utf8Bom, "UTF-8 BOM detected");
byte[] utf16 = [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("Žaba\r\n")];
var (utf16Text, utf16Format) = TextFileCodec.Decode(utf16);
Check(utf16Text == "Žaba\r\n" && utf16Format.Encoding == TextEncodingKind.Utf16LittleEndian, "UTF-16 LE read");
Check(TextFileCodec.Encode(utf16Text, utf16Format).SequenceEqual(utf16), "UTF-16 LE round trip");
byte[] ansi = TextFileCodec.AnsiEncoding.GetBytes("caf\u00e9");
var (ansiText, ansiFormat) = TextFileCodec.Decode(ansi);
Check(ansiFormat.Encoding == TextEncodingKind.Ansi && ansiText == "caf\u00e9", "invalid UTF-8 opens as ANSI");
Check(TextFileCodec.Encode(ansiText, ansiFormat).SequenceEqual(ansi), "ANSI round trip");
Check(TextFileCodec.FirstUnencodable("ok \U0001F600", TextEncodingKind.Ansi) is not null, "emoji can't be saved as ANSI");
Check(TextFileCodec.FirstUnencodable("ok \U0001F600", TextEncodingKind.Utf8) is null, "UTF-8 stores everything");
Check(TextFileCodec.DetectLineEnding("a\rb\rc") == LineEnding.Cr && TextFileCodec.DetectLineEnding("abc") == LineEnding.CrLf,
    "CR and no-line-break detection");
Check(TextFileCodec.CountCharacters("ab\r\nc") == 4, "a line break counts as one character");

string recentDirectory = Path.Combine(Path.GetTempPath(), "ChromaticEditorRecent-" + Guid.NewGuid().ToString("N"));
try
{
    string recentPath = Path.Combine(recentDirectory, "recent.json");
    var recent = new RecentFiles(recentPath);
    recent.Load();
    Check(recent.Paths.Count == 0, "recent files start empty");
    for (int i = 0; i < RecentFiles.Limit + 3; i++) recent.Add(Path.Combine(recentDirectory, $"f{i}.txt"));
    recent.Add(Path.Combine(recentDirectory, "F5.TXT"));
    var reloaded = new RecentFiles(recentPath);
    reloaded.Load();
    Check(reloaded.Paths.Count == RecentFiles.Limit && reloaded.Paths[0].EndsWith("F5.TXT") &&
          reloaded.Paths.Count(path => path.EndsWith("f5.txt", StringComparison.OrdinalIgnoreCase)) == 1,
        "recent files are capped, newest first, without duplicates");
    reloaded.Clear();
    Check(reloaded.Paths.Count == 0, "recent files clear");
}
finally
{
    if (Directory.Exists(recentDirectory)) Directory.Delete(recentDirectory, recursive: true);
}

string directory = Path.Combine(Path.GetTempPath(), "ChromaticEditorTests-" + Guid.NewGuid().ToString("N"));
string? snapshot = null;
try
{
    using (var store = RecoveryStore.Create(directory))
    {
        snapshot = store.SnapshotPath;
        store.Save(new RecoveryDraft("first draft", @"C:\original.txt"));
        store.Save(new RecoveryDraft("", @"C:\original.txt"));
        Check(store.Read() == new RecoveryDraft("", @"C:\original.txt"), "latest draft and empty text survive");
        using var concurrent = RecoveryStore.TryOpen(snapshot);
        Check(concurrent is null, "active draft cannot be recovered by another instance");
    }
    using (var recovered = RecoveryStore.TryOpen(snapshot) ?? throw new Exception("Recovery lock remained after exit"))
    {
        Check(recovered.Read().Text == "", "draft remains after unexpected exit");
        File.WriteAllText(snapshot, "{");
        try { recovered.Read(); throw new Exception("Corrupt recovery data was accepted"); }
        catch (InvalidDataException) { }
        recovered.Clear();
        Check(!File.Exists(snapshot), "discard removes recovery snapshot");
    }
}
finally
{
    if (snapshot is not null)
    {
        if (File.Exists(snapshot)) File.Delete(snapshot);
        if (File.Exists(snapshot + ".lock")) File.Delete(snapshot + ".lock");
    }
    if (Directory.Exists(directory)) Directory.Delete(directory);
}

Console.WriteLine("Shortcut, theme, search, encoding, recent files and recovery checks passed.");

static void Check(bool condition, string description)
{
    if (!condition) throw new Exception($"Failed: {description}");
}

static void ExpectInvalid(string json)
{
    try { ShortcutConfig.Parse(json); }
    catch (FormatException) { return; }
    throw new Exception($"Expected an invalid configuration: {json}");
}
