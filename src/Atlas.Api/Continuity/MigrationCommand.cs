using System.Text.Json;
using System.Text.Json.Serialization;
using Atlas.Portable;

namespace Atlas.Api.Continuity;

internal static class MigrationCommand
{
    internal const string Help = """

        Atlas migrate --from <bare expertise.git> --to <new private folder> [--snapshot <pin>] [--apply]
        Use absolute paths. Preview validates all v0.5 checkpoints. Add --apply to publish a new repository.
        Use --snapshot only for a shallow attachment at its exact pin. Keep the source for rollback.
        """;

    internal const string MapFile = "atlas-migration.json";
    internal sealed record Branch(string Previous, string? Current, int Specialists, int Records, int Proposed,
        int Superseded, int Shared, int Conditional);
    internal sealed record Attachment(string Alias, string Pin, string StoreId);
    internal sealed record Binding(string Id, string Branch, string? Pin, Attachment[] Attachments);
    internal sealed record Report(string Mode, bool SnapshotOnly, int Checkpoints, Dictionary<string, Branch> Branches,
        Binding[] Bindings, Dictionary<string, string>? Pins, string Notice,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        Dictionary<string, string>? OriginalSpecialists = null);

    // Read only the fields needed to direct an owner to an older library.
    private sealed record ProjectInfo(string Id, string? Name, string? Root);
    private sealed record SourceInfo(ProjectInfo? Project);

    internal static object Sources(AtlasData data)
    {
        var projects = Path.Join(data.DataDirectory, "projects");
        var bindings = Path.Join(projects, "bindings.json");
        var result = new List<object>();
        if (Store.IsDirectory(projects) && Store.IsFile(bindings))
        {
            if (new FileInfo(bindings).Length is 0 or > 32 * 1024 * 1024)
                throw AtlasProblem.Invalid("Invalid v0.5 project registry size.");
            var entries = JsonSerializer.Deserialize<SourceInfo?[]>(File.ReadAllBytes(bindings), RegistryJson) ?? [];
            foreach (var entry in entries)
            {
                if (entry?.Project is not { } project || !Guid.TryParseExact(project.Id, "N", out _)) continue;
                var folder = Path.Join(projects, project.Id);
                var source = Path.Join(folder, "expertise.git");
                if (Store.IsDirectory(folder) && Store.IsDirectory(source))
                    result.Add(new { project.Name, project.Root, Source = source });
            }
        }
        return new { Projects = result };
    }

    public static int Run(string[] args)
    {
        if (args is ["migrate", "--help" or "-h"]) { Console.WriteLine(Help); return 0; }
        try
        {
            string? from = null, to = null, snapshot = null;
            var apply = false;
            for (var i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--from" when from == null && i + 1 < args.Length: from = args[++i]; break;
                    case "--to" when to == null && i + 1 < args.Length: to = args[++i]; break;
                    case "--snapshot" when snapshot == null && i + 1 < args.Length: snapshot = args[++i]; break;
                    case "--apply" when !apply: apply = true; break;
                    default: throw new InvalidDataException(Help);
                }
            if (args.FirstOrDefault() != "migrate" || from == null || to == null ||
                !Path.IsPathFullyQualified(from) || !Path.IsPathFullyQualified(to))
                throw new InvalidDataException(Help);
            var report = Execute(from, to, apply, snapshot);
            Console.WriteLine(LibraryText.Encode(report));
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e is InvalidDataException or AtlasProblem ? e.Message :
                "Migration failed. Check the source, private registry, destination and permissions. Keep the original for rollback.");
            return 1;
        }
    }

    internal static Report Execute(string from, string to, bool apply = false, string? snapshot = null)
    {
        var source = GitBinding.ValidateClonePath(from);
        var target = GitBinding.NewWorktreePath(to);
        var parent = Path.GetDirectoryName(target)!;
        for (var dir = new DirectoryInfo(parent); dir != null; dir = dir.Parent)
            if (GitBinding.HasGitMarker(dir.FullName) || Path.Exists(Path.Join(dir.FullName, ".atlas")) ||
                File.Exists(Path.Join(dir.FullName, "HEAD")) && Directory.Exists(Path.Join(dir.FullName, "objects")))
                throw new InvalidDataException("Choose a new private directory outside other Git repositories and ATLAS stores.");

        var git = new GitHistory(source);
        if (GitBinding.HasGitMarker(source) || git.GitRead("rev-parse", "--is-bare-repository").Trim() != "true" ||
            !Path.GetFullPath(git.GitRead("rev-parse", "--absolute-git-dir").TrimEnd('\r', '\n'))
                .Equals(source, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            Path.Exists(Path.Join(source, "info", "grafts")) || Path.Exists(Path.Join(source, "commondir")))
            throw new InvalidDataException("Choose the trusted v0.5 bare repository, without grafts or shared Git metadata.");

        var heads = Branches(git);
        var shallow = git.GitRead("rev-parse", "--is-shallow-repository").Trim() == "true";
        if (shallow != (snapshot != null) || snapshot != null && (heads.Count != 1 || heads["main"] != snapshot))
            throw new InvalidDataException("A shallow attachment requires --snapshot with the exact main pin. Omit it for full history.");
        git.GitRead("fsck", "--connectivity-only", "--no-dangling", "--no-reflogs");
        var history = git.GitRead("rev-list", "--reverse", "--topo-order", "--parents", "--branches")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (shallow && history is not [_])
            throw new InvalidDataException("Only one-checkpoint attachments support snapshot migration.");
        var bindings = ReadBindings(source, target);
        var stage = Path.Join(parent, ".atlas-migrate-" + Guid.NewGuid().ToString("N"));
        if (apply)
        {
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(stage);
            else Directory.CreateDirectory(stage, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        try
        {
            var writer = apply ? new MigrationWriter(stage) : null;
            var pins = new Dictionary<string, string>();
            var originalSpecialists = new Dictionary<string, string>();
            var branches = new Dictionary<string, Branch>();
            var names = heads.ToLookup(pair => pair.Value, pair => pair.Key);
            foreach (var line in history)
            {
                var ids = line.Split(' ');
                var pin = ids[0];
                if (!IsPin(pin) || ids.Skip(1).Any(parentId => !pins.ContainsKey(parentId)))
                    throw new InvalidDataException("Missing checkpoint parent.");
                var tree = MigrationSnapshot.Read(git, pin, originalSpecialists);
                var next = writer?.Commit(tree, ids.Skip(1).Select(parentId => pins[parentId]));
                pins.Add(pin, next ?? "");
                foreach (var name in names[pin])
                    branches.Add(name, new(pin, next, tree.Specialists.Length, tree.Lessons.Length,
                        tree.Lessons.Count(x => x.Status == "proposed"), tree.Lessons.Count(x => x.Status == "superseded"),
                        tree.Lessons.Count(x => x.Specialists?.Length > 1), tree.Lessons.Count(x => x.When != null)));
            }
            if (branches.Count != heads.Count || !heads.SequenceEqual(Branches(git)) ||
                LibraryText.Encode(bindings) != LibraryText.Encode(ReadBindings(source, target)))
                throw new InvalidDataException("The source changed during migration. Close v0.5 and try again.");
            if (bindings.Any(x => !heads.ContainsKey(x.Branch) ||
                x.Pin is not (null or "empty") && !pins.ContainsKey(x.Pin)))
                throw new InvalidDataException("A v0.5 binding refers to a missing branch or checkpoint.");
            var report = new Report(apply ? "applied" : "preview", shallow, pins.Count, branches, bindings,
                apply ? pins : null, "Review proposals before acceptance. Credentials, permissions, receipts and attachments remain in v0.5. " +
                "Convert attachments separately. Keep the original data for rollback.");
            if (apply)
            {
                if (pins.Values.Distinct().Count() != pins.Count)
                    throw new InvalidDataException("Distinct source checkpoints would collapse. No repository published.");
                writer!.Checkout(heads, pins);
                AtlasData.WritePrivate(Path.Join(stage, ".git", MapFile),
                    LibraryText.Encode(report with { OriginalSpecialists = originalSpecialists }));
                Directory.Move(stage, target);
            }
            return report;
        }
        finally
        {
            if (apply && Directory.Exists(stage))
            {
                if (OperatingSystem.IsWindows())
                    foreach (var file in new DirectoryInfo(stage).EnumerateFiles("*", new EnumerationOptions
                    { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                        if (file.IsReadOnly) file.IsReadOnly = false;
                Directory.Delete(stage, recursive: true);
            }
        }
    }

    private static bool IsPin(string id) => id is { Length: 40 } && id.All(char.IsAsciiHexDigitLower);

    private static Dictionary<string, string> Branches(GitHistory git)
    {
        var heads = new Dictionary<string, string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const string prefix = "refs/heads/";
        foreach (var row in git.GitRead("for-each-ref", "--format=%(refname) %(objecttype) %(objectname)")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (row.Split(' ') is not [var reference, "commit", var pin] || !IsPin(pin) ||
                !reference.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException("Expected only v0.5 branch refs and full checkpoint IDs.");
            var name = reference[prefix.Length..];
            if (name.Length is 0 or > 80 || !char.IsAsciiLetterOrDigit(name[0]) || Store.IsDeviceName(name) ||
                name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')) ||
                name.Equals("HEAD", StringComparison.OrdinalIgnoreCase) || !names.Add(name))
                throw new InvalidDataException("Unsupported or duplicate v0.5 branch name.");
            LibraryText.Check(name);
            heads.Add(name, pin);
        }
        if (!heads.ContainsKey("main"))
            throw new InvalidDataException("No main checkpoint found. An empty v0.5 project has no history to migrate.");
        return heads;
    }

    // Read only the pin projection of a recognized v0.5 registry. Skip credentials, grants and host settings.
    private sealed record LegacyProject(string Id, string Branch = "main", string? Pin = null, string? RepositoryId = null);
    private sealed record LegacyEntry(LegacyProject Project, Attachment[]? Stores = null);
    private static readonly JsonSerializerOptions RegistryJson = new(JsonSerializerDefaults.Strict)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip
    };

    private static Binding[] ReadBindings(string source, string target)
    {
        var owner = Directory.GetParent(source)!;
        if (owner.Parent?.Name == "attachments") owner = owner.Parent.Parent!;
        if (owner.Parent?.Name != "projects" || !Guid.TryParseExact(owner.Name, "N", out _)) return [];
        GitBinding.EnsureSeparateData(target, owner.Parent.Parent!.FullName);
        var registry = Path.Join(owner.Parent.FullName, "bindings.json");
        if (Directory.GetParent(source)!.Parent?.Name == "attachments" || !Store.IsFile(registry)) return [];
        if (new FileInfo(registry).Length is 0 or > 32 * 1024 * 1024)
            throw new InvalidDataException("Invalid v0.5 project registry size.");
        var entries = JsonSerializer.Deserialize<LegacyEntry[]>(File.ReadAllBytes(registry), RegistryJson)
            ?? throw new InvalidDataException("Invalid v0.5 project registry.");
        var result = new List<Binding>();
        foreach (var entry in entries)
        {
            var p = entry.Project;
            if ((p.RepositoryId ?? p.Id) != owner.Name) continue;
            var attachments = entry.Stores ?? [];
            if (!Guid.TryParseExact(p.Id, "N", out _) || attachments.Any(a =>
                a.Alias is not { Length: > 0 and <= 40 } || !char.IsAsciiLetterLower(a.Alias[0]) ||
                a.Alias.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c is not ('-' or '_')) ||
                !IsPin(a.Pin) || !Guid.TryParseExact(a.StoreId, "N", out _)))
                throw new InvalidDataException("Invalid v0.5 binding or attachment reference.");
            foreach (var a in attachments) LibraryText.Check(a.Alias);
            result.Add(new(p.Id, p.Branch, p.Pin, attachments));
        }
        return [.. result];
    }
}
