using System.Globalization;
using System.Text.Json;
using System.Xml;

namespace Atlas.Portable;

public sealed record Signal(string Id, string Kind, int? Passed = null, int? Failed = null, int? Skipped = null);

public sealed class Events(string root)
{
    private readonly string project = Path.GetFullPath(root);
    private string DirectoryPath => Path.Join(project, ".atlas", ".pending");
    private string SignalPath(string id) => Path.Join(DirectoryPath, id + ".json");

    public Signal Observe(string kind, string id) => Save(new(id, kind));

    public Signal Commit()
    {
        new Store(project).CheckManifest();
        return Observe("commit", new Query(project).GitRead("rev-parse", "--verify", "HEAD").Trim());
    }

    public Signal Tests(string id, string file)
    {
        Store.ValidateId(id);
        new Store(project).CheckManifest();
        if (!Store.IsFile(file)) throw new InvalidDataException("Expected a TRX result file.");
        try
        {
            // Stream past names, output and stack traces. Combine run counts with explicit skipped results.
            using var stream = File.OpenRead(file);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
            });
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "TestRun")
                throw new InvalidDataException("Expected a TRX TestRun.");
            var ns = reader.NamespaceURI;
            Signal? result = null;
            bool inSummary = false, inResults = false;
            int skipped = 0;
            while (reader.Read())
            {
                if (reader.Depth == 1)
                {
                    var section = reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == ns;
                    inSummary = section && reader.LocalName == "ResultSummary";
                    inResults = section && reader.LocalName == "Results";
                }
                // VSTest can emit notExecuted="0" even when xUnit has skipped cases.
                // Count direct result rows only. Nested children may repeat their parent.
                if (inResults && reader.Depth == 2 && reader.NodeType == XmlNodeType.Element &&
                    reader.LocalName == "UnitTestResult" && reader.NamespaceURI == ns &&
                    reader.GetAttribute("outcome") == "NotExecuted") skipped++;
                if (!inSummary || reader.Depth != 2 || reader.NodeType != XmlNodeType.Element ||
                    reader.LocalName != "Counters" || reader.NamespaceURI != ns) continue;
                if (result != null) throw new InvalidDataException("Ambiguous TRX counters.");
                int Count(string name) => int.TryParse(reader.GetAttribute(name), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var value) ? value : throw new InvalidDataException("Invalid TRX counters.");
                result = new(id, "test", Count("passed"), Count("failed"), Count("notExecuted"));
            }
            if (result == null) throw new InvalidDataException("Missing TRX counters.");
            // A partial export may contain fewer rows than the summary. Never double-count.
            return Save(result with { Skipped = Math.Max(skipped, result.Skipped.GetValueOrDefault()) });
        }
        catch (XmlException) { throw new InvalidDataException("Invalid TRX document."); }
    }

    public IReadOnlyList<Signal> Pending()
    {
        new Store(project).CheckManifest();
        if (!Store.IsDirectory(DirectoryPath)) return [];
        return Directory.EnumerateFiles(DirectoryPath, "*.json").Select(Read)
            .OrderBy(signal => signal.Id, StringComparer.Ordinal).ToArray();
    }

    public void Acknowledge(string id)
    {
        Store.ValidateId(id);
        new Store(project).CheckManifest();
        var path = SignalPath(id);
        if (!Store.IsDirectory(DirectoryPath) || !Store.IsFile(path)) return;
        Read(path); // Never delete unrelated or malformed files.
        File.Delete(path);
    }

    private static void Validate(Signal signal)
    {
        Store.ValidateId(signal.Id);
        if (signal.Kind is not ("conversation" or "commit" or "review" or "test" or "edit"))
            throw new InvalidDataException("Unknown event kind.");
        if (signal is not { Passed: null, Failed: null, Skipped: null } and
            not { Kind: "test", Passed: >= 0, Failed: >= 0, Skipped: >= 0 })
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

    private Signal Save(Signal signal)
    {
        Validate(signal);
        new Store(project).CheckManifest();
        if (!Store.IsDirectory(DirectoryPath)) Directory.CreateDirectory(DirectoryPath);
        var ignore = Path.Join(DirectoryPath, ".gitignore");
        if (!Create(ignore, "*\n") && Store.ReadText(ignore).TrimEnd('\r', '\n') != "*")
            throw new InvalidDataException("Expected .atlas/.pending/.gitignore to contain only *.");
        var path = SignalPath(signal.Id);
        if (!Create(path, JsonSerializer.Serialize(signal, Store.Json) + "\n") && Read(path) != signal)
            throw new InvalidDataException("Another pending event uses this ID.");
        return signal;
    }

    // A concurrent producer may win publication. Always validate the winner before reusing it.
    private static bool Create(string path, string text)
    {
        if (Store.IsFile(path)) return false;
        try { Store.Publish(path, text); return true; }
        catch (Exception e) when ((e is IOException or InvalidDataException) && Store.IsFile(path)) { return false; }
    }
}
