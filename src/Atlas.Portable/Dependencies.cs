using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Atlas.Portable;

public sealed partial class Store
{
    private string Dependencies => Path.Join(directory, "dependencies");
    private const int PackageLimit = 32 * 1024 * 1024;

    // Atomic, readable Markdown copies. Boundaries use normalized UTF-16 lengths
    // so lesson prose can include arbitrary Markdown, even another front matter.
    private sealed record Package(int Schema, Dependency Pin, Specialist[] Specialists, Dictionary<string, int> Lengths);

    internal PortableCatalog Catalog() => Compose(LocalCatalog(),
        Files(Dependencies, ".md").Select(x => (x.Id, ReadUtf8(x.Path, PackageLimit))));

    internal static PortableCatalog Compose(PortableCatalog local, IEnumerable<(string Id, string Text)> packages)
    {
        var lessons = local.Lessons.ToList();
        var topics = local.Specialists.ToList();
        var pins = new List<Dependency>();
        foreach (var (alias, text) in packages)
        {
            var (header, records) = ParsePackage(alias, text);
            var pin = header.Pin;
            pins.Add(pin);
            string Qualify(string id) => $"{alias}@{pin.Revision}#{id}";
            topics.AddRange(header.Specialists.Select(x => x with
            {
                Id = Qualify(x.Id), ParentId = x.ParentId == null ? null : Qualify(x.ParentId)
            }));
            lessons.AddRange(records.Select(x => x with
            {
                Id = Qualify(x.Id), Specialists = x.Specialists?.Select(Qualify).ToArray(),
                Supersedes = x.Supersedes == null ? null : Qualify(x.Supersedes)
            }));
        }
        return new(lessons, topics, pins);
    }

    private static string Digest(Package header, string body)
    {
        var blank = header with { Pin = header.Pin with { Digest = "" } };
        var bytes = Utf8.GetBytes(JsonSerializer.Serialize(blank, Json) + "\n" + body);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static void CheckAlias(string alias)
    {
        ValidateSlug(alias, "dependency alias");
        if (alias == "local") throw new InvalidDataException("The alias local is reserved.");
    }

    private static void CheckPublication(Dependency pin, Specialist[] topics, int count)
    {
        if (topics.All(t => t.Source == null))
        {
            if (pin.Source != null || pin.Target != null)
                throw new InvalidDataException("Choose a published specialist that declares compatibility with this target.");
            return;
        }
        if (topics is not [var topic] || topic.Id != pin.SpecialistId || topic.Source != pin.Source)
            throw new InvalidDataException("Pin one published specialist from its declared source.");
        if (pin.Target == null || !topic.CompatibleWith!.Contains(pin.Target, StringComparer.Ordinal))
            throw new InvalidDataException("Provide an exact target listed in the specialist's compatibleWith field.");
        if (count == 0) throw new InvalidDataException("Cannot pin a published specialist with no lessons.");
    }

    private static (Package Header, Lesson[] Lessons) ParsePackage(string alias, string text)
    {
        CheckAlias(alias);
        text = text.TrimStart('\uFEFF').Replace("\r\n", "\n");
        var end = text.IndexOf("\n---\n", StringComparison.Ordinal);
        if (!text.StartsWith("---\n", StringComparison.Ordinal) || end < 5)
            throw new InvalidDataException("Missing dependency header.");
        Package? header;
        try { header = JsonSerializer.Deserialize<Package>(text[4..end], Json); }
        catch (JsonException) { throw new InvalidDataException("Invalid dependency header."); }
        if (header?.Schema != Schema || header.Pin?.Alias != alias || header.Specialists == null || header.Lengths == null)
            throw new InvalidDataException("Invalid dependency schema or alias.");
        GitHistory.RequireCommitId(header.Pin.Revision);
        var body = text[(end + 5)..];
        if (Digest(header, body) != header.Pin.Digest)
            throw new InvalidDataException($"Dependency {alias} changed. Restore its reviewed copy from Git.");
        var lessons = new List<Lesson>();
        int start = 0;
        foreach (var (id, length) in header.Lengths)
        {
            if (length <= 0 || length > body.Length - start) throw new InvalidDataException("Invalid pinned record length.");
            lessons.Add(Parse(body.Substring(start, length), id));
            start += length;
        }
        if (start != body.Length) throw new InvalidDataException("Unexpected trailing dependency data.");
        ValidateGraph(lessons, header.Specialists);
        if (header.Pin.SpecialistId is { } selected && (header.Specialists.Length != 1 ||
            header.Specialists[0].Id != selected || lessons.Any(l => l.Specialists is not [var id] || id != selected)))
            throw new InvalidDataException("A dependency exceeds the selected specialist.");
        CheckPublication(header.Pin, header.Specialists, lessons.Count);
        return (header, [.. lessons]);
    }

    public Dependency AddDependency(string alias, string source, string revision, string? specialistId = null,
        bool update = false, string? expected = null, string? target = null)
    {
        CheckAlias(alias);
        CheckManifest();
        if (expected != null && !update) throw new InvalidDataException("Only updates take an expected digest.");
        var path = Path.Join(Dependencies, alias + ".md");
        Dependency? previous = null;
        if (update)
        {
            if (!IsDirectory(Dependencies)) throw new InvalidDataException("Unknown dependency.");
            previous = CheckPin(path, alias, expected);
            // A routine refresh must never silently expand a single-topic pin
            // into the publisher's entire store. Recheck the same pin at publish.
            specialistId ??= previous.SpecialistId;
            target ??= previous.Target;
            expected = previous.Digest;
        }
        if (specialistId != null) ValidateId(specialistId);
        if (string.IsNullOrWhiteSpace(source) || source.StartsWith(@"\\") || source.StartsWith("//", StringComparison.Ordinal)
            || source.Contains("://", StringComparison.Ordinal) || !IsDirectory(Path.GetFullPath(source)))
            throw new InvalidDataException("Choose an existing local checkout.");
        // Resolve once, ignoring uncommitted content and transitive dependencies.
        var history = new GitHistory(Path.GetFullPath(source));
        var commit = history.Resolve(revision);
        var snapshot = history.ReadCatalogAt(commit, includeDependencies: false, required: true);
        var topics = snapshot.Specialists.ToArray();
        // Once a folder publishes specialists, a whole-store or sibling import
        // could bypass compatibility or copy internal decisions.
        var published = topics.Any(t => t.Source != null);
        if (specialistId != null)
        {
            var selected = topics.SingleOrDefault(s => s.Id == specialistId)
                ?? throw new InvalidDataException("Unknown specialist at the selected revision.");
            topics = [selected with { ParentId = null }];
        }
        if (published && (specialistId == null || topics[0].Source == null))
            throw new InvalidDataException("Select an explicitly published specialist and its target.");
        var requested = new Dependency(alias, commit, specialistId, "", published ? topics[0].Source : null, target);
        if (previous?.Source != null && (requested.Source != previous.Source || specialistId != previous.SpecialistId))
            throw new InvalidDataException("Publisher or specialist changed. Review the new source and use a separate pin.");
        var records = snapshot.Lessons
            .Where(l => specialistId == null || l.Specialists?.Contains(specialistId) == true)
            .Select(l => specialistId == null ? l : l with { Specialists = [specialistId] }).ToArray();
        CheckPublication(requested, topics, records.Length);
        // Narrowing the copy must not hide a conflicting choice elsewhere in the source.
        if (specialistId != null && Query.Check(snapshot.Lessons, null)
            .Any(f => f.Code == "conflict" && records.Any(l => l.Id == f.Id)))
            throw new InvalidDataException("Resolve conflicting decisions before pinning this specialist.");
        ValidateGraph(records, topics);
        var body = new StringBuilder();
        var lengths = new Dictionary<string, int>();
        foreach (var lesson in records)
        {
            var markdown = Render(lesson);
            lengths.Add(lesson.Id, markdown.Length);
            body.Append(markdown);
        }
        var data = body.ToString();
        var header = new Package(Schema, requested, topics, lengths);
        var pin = header.Pin with { Digest = Digest(header, data) };
        var text = "---\n" + JsonSerializer.Serialize(header with { Pin = pin }, Json) + "\n---\n" + data;
        if (!IsDirectory(Dependencies)) Directory.CreateDirectory(Dependencies);
        using var lease = GraphLease();
        Publish(path, text, update ? () => CheckPin(path, alias, expected) : null, PackageLimit);
        return pin;
    }

    private static Dependency CheckPin(string path, string alias, string? expected)
    {
        if (!IsFile(path)) throw new InvalidDataException("Unknown dependency.");
        var pin = ParsePackage(alias, ReadUtf8(path, PackageLimit)).Header.Pin;
        if (expected != null && pin.Digest != expected)
            throw new InvalidDataException("Dependency changed. Review its current digest before editing.");
        return pin;
    }

    public void RemoveDependency(string alias, string? expected = null)
    {
        CheckAlias(alias);
        CheckManifest();
        if (!IsDirectory(Dependencies)) throw new InvalidDataException("Unknown dependency.");
        var path = Path.Join(Dependencies, alias + ".md");
        using var lease = GraphLease();
        CheckPin(path, alias, expected);
        File.Delete(path);
    }
}
