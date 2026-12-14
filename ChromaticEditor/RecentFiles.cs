using System.IO;
using System.Text;
using System.Text.Json;

namespace ChromaticEditor;

/// <summary>The most recently opened or saved files, newest first, kept in a small JSON file.</summary>
public sealed class RecentFiles
{
    public const int Limit = 12;
    private readonly string storePath;
    private List<string> paths = [];

    public RecentFiles(string storePath) => this.storePath = storePath;

    public IReadOnlyList<string> Paths => paths;

    /// <exception cref="IOException">and other file errors; the list stays empty.</exception>
    public void Load()
    {
        try
        {
            var loaded = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(storePath));
            paths = (loaded ?? []).Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(Limit).ToList();
        }
        catch (FileNotFoundException) { paths = []; }
        catch (DirectoryNotFoundException) { paths = []; }
        catch (JsonException ex) { paths = []; throw new InvalidDataException("The recent files list is damaged.", ex); }
    }

    public void Add(string path)
    {
        string full = Path.GetFullPath(path);
        paths.RemoveAll(item => string.Equals(item, full, StringComparison.OrdinalIgnoreCase));
        paths.Insert(0, full);
        if (paths.Count > Limit) paths.RemoveRange(Limit, paths.Count - Limit);
        Save();
    }

    public void Remove(string path)
    {
        if (paths.RemoveAll(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase)) > 0) Save();
    }

    public void Clear()
    {
        paths.Clear();
        Save();
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(storePath)!);
        File.WriteAllText(storePath, JsonSerializer.Serialize(paths), new UTF8Encoding(false));
    }
}
