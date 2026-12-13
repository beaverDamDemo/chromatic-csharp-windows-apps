using System.IO;
using System.Text;
using System.Text.Json;

namespace ChromaticEditor;

public sealed record RecoveryDraft(string Text, string? OriginalPath);

public sealed class RecoveryStore : IDisposable
{
    private readonly FileStream ownership;
    public string SnapshotPath { get; }

    private RecoveryStore(string path, FileStream ownership)
    {
        SnapshotPath = path;
        this.ownership = ownership;
    }

    public static RecoveryStore Create(string directory)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"draft-{Guid.NewGuid():N}.json");
        return TryOpen(path) ?? throw new IOException("Could not lock the new recovery draft.");
    }

    public static RecoveryStore? TryOpen(string path)
    {
        try
        {
            var handle = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new RecoveryStore(path, handle);
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
        {
            return null;
        }
    }

    public RecoveryDraft Read()
    {
        try
        {
            var draft = JsonSerializer.Deserialize<RecoveryDraft>(File.ReadAllText(SnapshotPath));
            if (draft?.Text is null) throw new InvalidDataException("The recovery draft has no text.");
            return draft;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The recovery draft is not valid JSON.", ex);
        }
    }

    public void Save(RecoveryDraft draft)
    {
        string temporary = SnapshotPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true))
                {
                    writer.Write(JsonSerializer.Serialize(draft));
                    writer.Flush();
                }
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, SnapshotPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public void Clear() => File.Delete(SnapshotPath);
    public void Dispose() => ownership.Dispose();
}
