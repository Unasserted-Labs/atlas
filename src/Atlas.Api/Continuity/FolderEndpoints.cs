using Atlas.Portable;

namespace Atlas.Api.Continuity;

internal static class FolderEndpoints
{
    internal sealed record Select(string Root, bool Initialize = false);
    internal sealed record Browse(string? Search = null, int Offset = 0, string? At = null, string? Status = null, string? Id = null);
    internal sealed record Proposal(Lesson Lesson, string? Version = null);
    internal sealed record Review(string Id, string Status, string Version);

    internal static void MapFolders(this WebApplication app)
    {
        var group = app.MapGroup("/api/folders");
        group.MapTools();
        group.MapGet("", (FolderBookmarks folders) => folders.List());
        group.MapPost("", (FolderBookmarks folders, Select input) => folders.Add(input.Root, input.Initialize));
        group.MapPost("/{id}/remove", (FolderBookmarks folders, string id) => folders.Remove(id));
        group.MapPost("/{id}/open", (FolderBookmarks folders, string id, Browse input) =>
            folders.Access(id, root => Open(root, input)));
        group.MapPost("/{id}/history", (FolderBookmarks folders, string id) => folders.Access(id, History));
        group.MapPost("/{id}/propose", (FolderBookmarks folders, string id, Proposal input) =>
            folders.Access(id, root => Propose(root, input)));
        group.MapPost("/{id}/review", (FolderBookmarks folders, string id, Review input) =>
            folders.Access(id, root =>
            {
                Store.ValidateId(input.Id);
                if (string.IsNullOrEmpty(input.Version)) throw AtlasProblem.Invalid("Review the current version first.");
                return new Contributions(root).Review(input.Id, input.Status, input.Version);
            }));
    }

    private static object Open(string root, Browse input)
    {
        if (input.Offset < 0 || input.Search?.Length > 256) throw AtlasProblem.Invalid("Invalid search or offset.");
        if (input.Id != null) Store.ValidateId(input.Id);
        if (input.At != null)
        {
            GitHistory.RequireCommitId(input.At);
            FolderBookmarks.CheckHistoryRoot(root);
        }
        var (records, findings) = new Query(root).Inspect(input.Search ?? "", input.At);
        var matches = records.Where(r => !r.Id.Contains('#') && (input.Id == null || r.Id == input.Id) &&
            (input.Status == null || r.Status == input.Status)).ToArray();
        return new
        {
            Total = matches.Length,
            Records = matches.Skip(input.Offset).Take(50).Select(lesson => new { Lesson = lesson, Version = Store.Version(lesson) }),
            Findings = findings
        };
    }

    private static object History(string root)
    {
        FolderBookmarks.CheckHistoryRoot(root);
        var lines = new GitHistory(root).StoreHistory().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var commits = lines.Select(line =>
        {
            var parts = line.TrimEnd('\r').Split(' ', 3);
            if (parts.Length < 2 || !GitHistory.IsCommitId(parts[0])) throw AtlasProblem.Invalid("Invalid Git history.");
            return new { Revision = parts[0], Date = parts[1], Summary = parts.Length == 3 ? parts[2] : "" };
        }).ToArray();
        return new { Commits = commits };
    }

    private static Lesson Propose(string root, Proposal input)
    {
        var lesson = input.Lesson ?? throw AtlasProblem.Invalid("Supply a proposal.");
        if (input.Version == null)
            lesson = lesson with { Origin = "desktop", EventId = null };
        else
        {
            // An amendment is a new event. Keep the source and never reuse a
            // host's idempotency key for different content.
            var current = new Store(root).ReadAll().SingleOrDefault(r => r.Id == lesson.Id)
                ?? throw AtlasProblem.Invalid("Record was removed. Reload before editing.");
            lesson = lesson with
            {
                Origin = current.Origin,
                EventId = current.EventId == null ? null : "desktop-" + Guid.NewGuid().ToString("N")
            };
        }
        return new Contributions(root).Contribute(lesson, input.Version, draftOnly: true);
    }
}
