using System.Security.Cryptography;
using System.Text.Json;

namespace Atlas.Portable;

public sealed partial class Store
{
    private string Specialists => Path.Join(directory, "specialists");

    public static void Validate(Specialist specialist)
    {
        ValidateId(specialist.Id);
        CheckText(specialist.Name, "specialist name", 100);
        if (specialist.Name.Trim() != specialist.Name)
            throw new InvalidDataException("Trim the specialist name.");
        if (specialist.Description != "") CheckText(specialist.Description, "description", 1000, multiline: true);
        if (specialist.Aliases is not { Length: <= 20 } || specialist.Paths == null)
            throw new InvalidDataException("Provide paths and up to 20 aliases.");
        foreach (var alias in specialist.Aliases) CheckText(alias, "alias", 100);
        References(specialist.Paths, 32, 300);
        if (specialist.ParentId != null) ValidateId(specialist.ParentId);

        if (specialist.Source == null && specialist.CompatibleWith == null) return;
        if (specialist.Source is not { } source || specialist.CompatibleWith is not { Length: > 0 and <= 64 } targets)
            throw new InvalidDataException("Publish a specialist with a source and 1–64 exact compatibility labels.");

        // A stable label for comparison and inspection. Never fetch it or persist a local checkout path.
        CheckText(source, "publisher source", 512);
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            source != uri.AbsoluteUri || uri.HostNameType != UriHostNameType.Dns || uri.IsLoopback ||
            source.Contains('@') || uri.Query != "" || uri.Fragment != "" ||
            uri.AbsolutePath.Split('/').Skip(1).Any(part => part is "" or "." or ".." ||
                part.Any(c => !char.IsAsciiLetterOrDigit(c) && !"-._~".Contains(c))))
            throw new InvalidDataException("Use a canonical HTTPS repository URL without credentials, query, fragment or trailing slash.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var target in targets)
        {
            CheckText(target, "compatibility label", 80);
            if (!char.IsAsciiLetterOrDigit(target[0]) ||
                target.Any(c => !char.IsAsciiLetterOrDigit(c) && !"-._+".Contains(c)) || !seen.Add(target))
                throw new InvalidDataException("Use distinct labels starting with an ASCII letter or digit, followed by letters, digits, dots, underscores, hyphens or plus signs.");
        }
    }

    public static string Render(Specialist specialist)
    {
        Validate(specialist);
        return JsonSerializer.Serialize(specialist, Json) + "\n";
    }

    public static string Version(Specialist specialist) =>
        Convert.ToHexStringLower(SHA256.HashData(Utf8.GetBytes(Render(specialist))));

    internal static Specialist ParseSpecialist(string text, string id)
    {
        if (Utf8.GetByteCount(text) > FileLimit) throw new InvalidDataException("Specialist exceeds 64 KiB.");
        try
        {
            var specialist = JsonSerializer.Deserialize<Specialist>(text.TrimStart('\uFEFF'), Json);
            if (specialist == null || specialist.Id != id)
                throw new InvalidDataException("Specialist ID must match its filename.");
            Validate(specialist);
            return specialist;
        }
        catch (JsonException) { throw new InvalidDataException("Invalid specialist metadata."); }
    }

    public static void ValidateGraph(IReadOnlyList<Lesson> lessons, IReadOnlyList<Specialist> specialists)
    {
        var parents = new Dictionary<string, string?>();
        var labels = new HashSet<string>(Names);
        foreach (var topic in specialists)
        {
            if (topic == null) throw new InvalidDataException("Missing specialist.");
            Validate(topic);
            if (!parents.TryAdd(topic.Id, topic.ParentId) || !labels.Add(topic.Name))
                throw new InvalidDataException("Duplicate specialist ID or name.");
        }
        ValidateLinks(parents, "specialist parent");
        var previous = new Dictionary<string, string?>();
        foreach (var record in lessons)
        {
            Validate(record);
            if (!previous.TryAdd(record.Id, record.Supersedes))
                throw new InvalidDataException("Duplicate lesson ID.");
            if (record.Specialists?.Any(id => !parents.ContainsKey(id)) == true)
                throw new InvalidDataException($"Unknown specialist for lesson {record.Id}.");
        }
        ValidateLinks(previous, "correction");
        var byId = lessons.ToDictionary(x => x.Id);
        var replaced = new HashSet<string>();
        foreach (var record in lessons.Where(r => r.Supersedes != null))
        {
            var prior = byId[record.Supersedes!];
            if (!replaced.Add(prior.Id))
                throw new InvalidDataException("Conflicting corrections. Resolve the existing correction first.");
            if (!Names.Equals(prior.Scope, record.Scope) || prior.Key != null && !Names.Equals(prior.Key, record.Key))
                throw new InvalidDataException("Keep the original scope and key when correcting a decision.");
            if (!SameConditions(prior, record))
                throw new InvalidDataException("A correction must cover the same conditions. Save a separate rule for a different case.");
            if ((prior.Specialists ?? []).Except(record.Specialists ?? []).Any())
                throw new InvalidDataException("Include every specialist that shares the corrected lesson.");
        }
    }

    private static bool SameConditions(Lesson a, Lesson b) =>
        a.When?.Count == b.When?.Count && (a.When == null || a.When.All(left =>
            b.When!.Any(right => Names.Equals(left.Key, right.Key) &&
                left.Value.ToHashSet(FactValues(left.Key)).SetEquals(right.Value))));

    private static void ValidateLinks(Dictionary<string, string?> links, string name)
    {
        var complete = new HashSet<string>();
        foreach (var start in links.Keys)
        {
            if (complete.Contains(start)) continue;
            var path = new HashSet<string>();
            for (string? next = start; next != null && !complete.Contains(next);)
                if (!path.Add(next) || !links.TryGetValue(next, out next))
                    throw new InvalidDataException($"Missing or cyclic {name}.");
            complete.UnionWith(path);
        }
    }

    public IReadOnlyList<Specialist> ReadSpecialists() => LocalCatalog().Specialists;

    public void SaveSpecialist(Specialist value, string? expectedVersion = null)
    {
        var text = Render(value);
        CheckManifest();
        if (!IsDirectory(Specialists)) Directory.CreateDirectory(Specialists);
        var path = Path.Join(Specialists, value.Id + ".json");
        using var lease = GraphLease();
        var catalog = LocalCatalog();
        ValidateGraph(catalog.Lessons, [.. catalog.Specialists.Where(x => x.Id != value.Id), value]);
        Publish(path, text, expectedVersion == null ? null : () =>
        {
            if (!IsFile(path) || Version(ParseSpecialist(ReadText(path), value.Id)) != expectedVersion)
                throw new InvalidDataException("Specialist changed or was removed. Read it again before editing.");
        });
    }

    // A correction or parent edit can conflict across distinct record IDs.
    private FileStream GraphLease() => new(Path.Join(directory, "graph.lock"), FileMode.CreateNew, FileAccess.Write,
        FileShare.None, 1, FileOptions.DeleteOnClose);
}
