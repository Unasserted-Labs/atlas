using System.Text.Json.Serialization;

namespace Atlas.Portable;

public sealed record Lesson(string Id, string Kind, string Scope, string Title,
    string Body, string Evidence, string Origin,
    string? Key = null, string? Choice = null, string? Path = null,
    string? Revision = null, string? EventId = null,
    string[]? Specialists = null, string? Supersedes = null, Dictionary<string, string[]>? When = null,
    string[]? Sources = null, string? Limitations = null, string? AppliesWhen = null, string? Check = null,
    string? Author = null, DateTime? Created = null, bool? Dirty = null, string? SourceOrigin = null);

public sealed record Finding(string Id, string Code, string Detail);

public sealed record Specialist(string Id, string Name, string Description,
    string[] Aliases, string[] Paths, string? ParentId = null,
    string? Source = null, string[]? CompatibleWith = null);

public sealed record Dependency(string Alias, string Revision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? SpecialistId, string Digest,
    string? Source = null, string? Target = null);

public sealed record PortableCatalog(IReadOnlyList<Lesson> Lessons, IReadOnlyList<Specialist> Specialists,
    IReadOnlyList<Dependency> Dependencies);
