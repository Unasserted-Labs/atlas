namespace Atlas.Portable;

public sealed record Lesson(string Id, string Kind, string Scope, string Title,
    string Body, string Evidence, string Origin, string Status = "proposed",
    string? Key = null, string? Choice = null, string? Path = null,
    string? Revision = null, string? EventId = null);

public sealed record Finding(string Id, string Code, string Detail);
