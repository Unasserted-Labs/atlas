using Atlas.Api.Integrations;
using Atlas.Api.Research;

namespace Atlas.Api.Continuity;

internal static class KnowledgeEndpoints
{
    public sealed record ForkRequest(string Name, string Pin);
    public sealed record ImportRequest(string ExpectedHead, bool DryRun = true, string? Fingerprint = null);
    public sealed record WorktreeRequest(string Root, string Branch, string Pin, bool Existing = false);
    private static readonly string[] Reads = ["open", "find", "read", "history"];

    private static string OwnerPin(Project p, KnowledgeRepository repo, string? requested)
    {
        var pin = requested ?? p.Pin;
        return pin is null or "latest" ? repo.Head(p.Branch) : repo.Resolve(pin);
    }

    private static async Task<object> Read(ProjectRegistry projects, Project p, string operation, KnowledgeQuery input,
        bool owner, CancellationToken ct)
    {
        if (input.Limit is < 1 or > 50 || input.Offset < 0)
            throw AtlasProblem.Invalid("Use a non-negative offset and a limit from 1 to 50.");
        var git = operation == "open" ? await GitBinding.ReadAsync(p.Root, ct) : null;
        return projects.WithKnowledge<object>(p.Id, owner ? null : p, (project, store, repo) =>
        {
            if (!owner) store.Hooks.Session(input.Handle, project);
            var head = owner ? OwnerPin(project, repo, input.Pin)
                : repo.Resolve(input.Pin, project.Pin ?? repo.Head(project.Branch));
            if (operation == "open")
            {
                var result = repo.Open(head, project, git!, input, owner ? store.Hooks.Health(project) : null, owner);
                if (!owner) store.Hooks.Fetched(input.Handle, project);
                return result;
            }
            return operation == "history" ? repo.History(head, input) : repo.Search(head, input, operation == "read");
        });
    }

    private static async Task<CheckpointResult> Write(ProjectRegistry projects, Project p, CheckpointRequest input,
        bool owner, CancellationToken ct)
    {
        if (input.Changes?.Length > 32) throw AtlasProblem.Invalid("Send at most 32 changes.");
        var git = await GitBinding.ReadAsync(p.Root, ct);
        return projects.WithKnowledge(p.Id, owner ? null : p, (project, store, repo) =>
        {
            if (p != project) throw AtlasProblem.Conflict("Project binding changed. Refresh before writing.");
            if (project.Pin != null || !owner && !project.Writable)
                throw new AtlasProblem(403, "Read only", "This connection is pinned or read only.");
            var author = owner ? "owner" : project.Id + "/" + (store.Hooks.Session(input.Handle, project) ?? "mcp");
            var result = repo.Commit(project.Branch, author, git, input);
            if (!owner) store.Hooks.Cover(input.Handle, project, input.RetryKey);
            return result;
        });
    }

    internal static void MapAgent(RouteGroupBuilder group, ProjectRegistry projects)
    {
        static Project Grant(HttpContext http) => (Project)http.Items[typeof(Project)]!;
        foreach (var name in Reads)
            group.MapPost("/" + name, (KnowledgeQuery input, HttpContext http, CancellationToken ct) =>
                Read(projects, Grant(http), name, input, false, ct));
        group.MapPost("/checkpoint", (CheckpointRequest input, HttpContext http, CancellationToken ct) =>
            Write(projects, Grant(http), input, false, ct));
    }

    internal static void MapOwner(RouteGroupBuilder group)
    {
        static Project Binding(ProjectRegistry projects, string id) =>
            projects.List().SingleOrDefault(p => p.Id == id) ?? throw AtlasProblem.NotFound("Project");
        foreach (var name in Reads)
            group.MapPost("/{id}/" + name, (string id, KnowledgeQuery input, ProjectRegistry projects, CancellationToken ct) =>
                Read(projects, Binding(projects, id), name, input, true, ct));
        group.MapPost("/{id}/checkpoint", (string id, CheckpointRequest input, ProjectRegistry projects, CancellationToken ct) =>
            Write(projects, Binding(projects, id), input, true, ct));
        group.MapPost("/{id}/options", (string id, ProjectOptions input, ProjectRegistry projects) => projects.Configure(id, input));
        group.MapPost("/{id}/fork", (string id, ForkRequest input, ProjectRegistry projects) =>
            projects.WithKnowledge(id, null, (_, _, repo) =>
            {
                repo.Fork(input.Name, input.Pin);
                return new { Head = input.Pin };
            }));
        group.MapPost("/{id}/merge", async (string id, MergeRequest input, ProjectRegistry projects, CancellationToken ct) =>
        {
            var project = Binding(projects, id);
            var git = await GitBinding.ReadAsync(project.Root, ct);
            return projects.WithKnowledge(id, null, (p, _, repo) => p == project && p.Pin == null
                ? repo.Merge(p.Branch, input, git) : throw AtlasProblem.Conflict("Unpin the project and refresh before merging."));
        });
        group.MapPost("/{id}/worktree", async (string id, WorktreeRequest input, ProjectRegistry projects, AgentApiHost host, CancellationToken ct) =>
        {
            await host.EnsureStartedAsync(ct);
            return await projects.WorktreeAsync(id, input.Root, input.Branch, input.Pin, input.Existing, host.Url, ct);
        });
        group.MapPost("/{id}/clear-journal", (string id, ProjectRegistry projects) =>
            projects.Owner(id, store => new { Deleted = store.ClearJournal() }));
        group.MapPost("/{id}/import", async (string id, ImportRequest input, ProjectRegistry projects, CancellationToken ct) =>
        {
            var project = Binding(projects, id);
            var git = await GitBinding.ReadAsync(project.Root, ct);
            return projects.WithKnowledge(id, null, (p, store, repo) => p == project && (p.Pin == null || input.DryRun)
                ? LegacyMigration.Import(store, repo, p, git, input.DryRun, input.ExpectedHead, input.Fingerprint)
                : throw AtlasProblem.Conflict("Unpin the project and refresh before importing."));
        });
        group.MapGet("/{id}/export", (string id, string? pin, ProjectRegistry projects) =>
            projects.WithKnowledge(id, null, (p, store, repo) =>
                Results.Text(LegacyMigration.Export(repo, OwnerPin(p, repo, pin), p, store), "text/markdown")));
    }
}
