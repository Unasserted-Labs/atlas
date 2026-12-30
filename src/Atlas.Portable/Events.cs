using System.Text.Json;

namespace Atlas.Portable;

public sealed record Signal(string Id, string Kind, int? Passed = null, int? Failed = null, int? Skipped = null);

public sealed class Events(string root)
{
    private readonly string folder = Path.GetFullPath(root);
    private string DirectoryPath => Path.Join(folder, ".atlas", ".pending");
    private string SignalPath(string id) => Path.Join(DirectoryPath, id + ".json");

    public Signal Observe(string kind, string id) => Observe(new Signal(id, kind));

    public Signal Observe(Signal signal)
    {
        Validate(signal);
        new Store(folder).CheckManifest();
        if (!Store.IsDirectory(DirectoryPath)) Directory.CreateDirectory(DirectoryPath);
        // An old clone or a customized store may lack the shared ignore rules.
        var ignore = Path.Join(DirectoryPath, ".gitignore");
        if (!Store.TryCreate(ignore, "*\n") && Store.ReadText(ignore).TrimEnd('\r', '\n') != "*")
            throw new InvalidDataException("Expected .atlas/.pending/.gitignore to contain only *.");
        var path = SignalPath(signal.Id);
        if (!Store.TryCreate(path, JsonSerializer.Serialize(signal, Store.Json) + "\n") && Read(path) != signal)
            throw new InvalidDataException("Another pending event uses this ID.");
        return signal;
    }

    public IReadOnlyList<Signal> Pending()
    {
        new Store(folder).CheckManifest();
        if (!Store.IsDirectory(DirectoryPath)) return [];
        return Directory.EnumerateFiles(DirectoryPath, "*.json").Select(Read)
            .OrderBy(signal => signal.Id, StringComparer.Ordinal).ToArray();
    }

    public void Acknowledge(string id)
    {
        Store.ValidateId(id);
        new Store(folder).CheckManifest();
        var path = SignalPath(id);
        if (!Store.IsDirectory(DirectoryPath) || !Store.IsFile(path)) return;
        Read(path); // Never delete unrelated or malformed files.
        File.Delete(path);
    }

    private static void Validate(Signal signal)
    {
        Store.ValidateId(signal.Id);
        Store.ValidateSlug(signal.Kind, "event kind");
        if (signal is not { Passed: null, Failed: null, Skipped: null } and
            not { Passed: >= 0, Failed: >= 0, Skipped: >= 0 })
            throw new InvalidDataException("Invalid event counts.");
    }

    private static Signal Read(string path)
    {
        if (!Store.IsFile(path)) throw new InvalidDataException("Missing event.");
        Signal? signal;
        try { signal = JsonSerializer.Deserialize<Signal>(Store.ReadText(path), Store.Json); }
        catch (JsonException) { throw new InvalidDataException("Invalid pending event."); }
        if (signal == null || Path.GetFileName(path) != signal.Id + ".json")
            throw new InvalidDataException("Pending event ID must match its filename.");
        Validate(signal);
        return signal;
    }
}
