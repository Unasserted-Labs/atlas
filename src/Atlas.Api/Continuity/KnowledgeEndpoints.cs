using Atlas.Api.Integrations;

namespace Atlas.Api.Continuity;

internal static class KnowledgeEndpoints
{
    public sealed record Reference(string Path);
    internal static readonly string[] AgentReads = ["context", "search", "inspect", "history"];
    private static readonly string[] OwnerReads = ["open", "snapshot", "tip", "find", "read", "history"];

    internal static async Task<object> Read(ProjectRegistry projects, Project p, string operation, KnowledgeQuery input,
        bool owner, CancellationToken ct)
    {
        if (input.Limit is < 1 or > 50 || input.Offset < 0)
            throw AtlasProblem.Invalid("Use a non-negative offset and a limit from 1 to 50.");
        var git = operation is "open" or "read" or "context" or "inspect" ? await GitBinding.ReadAsync(p.Root, ct) : null;
        return projects.WithKnowledge<object>(p.Id, owner ? null : p, (project, hooks, repo, roots) =>
        {
            if (!owner) hooks.Session(input.Handle, project);
            var head = repo.Resolve(input.Pin);
            if (operation == "history" && input.From == null) head = repo.HistoryTip(head);
            if (!owner || operation == "context")
            {
                var result = repo.AgentPage(head, project, git, operation, input, roots);
                if (!owner && operation == "context") hooks.Fetched(input.Handle, project);
                return result;
            }
            if (operation == "snapshot") return repo.SnapshotPage(head, input);
            if (operation == "tip") return new { Head = head };
            if (operation == "open") return repo.Open(head, project, git!, hooks.Health(project));
            return operation == "history" ? repo.History(head, input) : repo.Search(head, input, operation == "read", project.Root, git?.Revision, roots);
        });
    }

    internal static async Task<SaveResult> Write(ProjectRegistry projects, Project p, SaveRequest input,
        bool owner, CancellationToken ct)
    {
        if (input.Changes?.Length > 32) throw AtlasProblem.Invalid("Send at most 32 changes.");
        var git = await GitBinding.ReadAsync(p.Root, ct);
        return projects.WithKnowledge(p.Id, owner ? null : p, (project, hooks, repo, _) =>
        {
            if (p != project) throw AtlasProblem.Conflict("Project binding changed. Refresh before writing.");
            if (!owner && !project.Writable)
                throw new AtlasProblem(403, "Read only", "This connection is read only.");
            var scope = FormattableString.Invariant($"{project.Id}/{project.GrantVersion}");
            var author = owner ? $"owner/{scope}" : scope + "/" + (hooks.Session(input.Handle, project) ?? "mcp");
            var result = repo.Save(author, git, input);
            if (!owner) hooks.Cover(input.Handle, project, input.RetryKey, result.NoChange);
            return result;
        });
    }

    internal static void MapAgent(RouteGroupBuilder group, ProjectRegistry projects)
    {
        static Project Grant(HttpContext http) => (Project)http.Items[typeof(Project)]!;
        foreach (var name in AgentReads)
            group.MapPost("/" + name, (KnowledgeQuery input, HttpContext http, CancellationToken ct) =>
                Read(projects, Grant(http), name, input, false, ct));
        group.MapPost("/contribute", (SaveRequest input, HttpContext http, CancellationToken ct) =>
            Write(projects, Grant(http), input, false, ct));
    }

    internal static void MapOwner(RouteGroupBuilder group)
    {
        static Project Binding(ProjectRegistry projects, string id) =>
            projects.List().SingleOrDefault(p => p.Id == id) ?? throw AtlasProblem.NotFound("Project");
        foreach (var name in OwnerReads)
            group.MapPost("/{id}/" + name, (string id, KnowledgeQuery input, ProjectRegistry projects, CancellationToken ct) =>
                Read(projects, Binding(projects, id), name, input, true, ct));
        group.MapPost("/{id}/consult", (string id, KnowledgeQuery input, ProjectRegistry projects, CancellationToken ct) =>
            Read(projects, Binding(projects, id), "context", input, true, ct));
        group.MapPost("/{id}/evidence", (string id, Reference input, ProjectRegistry projects) =>
            projects.WithKnowledge(id, null, (project, _, _, roots) =>
            {
                if (string.IsNullOrWhiteSpace(input.Path) || input.Path.Length > 512 ||
                    Path.IsPathRooted(input.Path) || !ChangePaths.Candidate(input.Path) ||
                    EvidenceFiles.Missing(project.Root, [input.Path], roots, requireFile: true).Length != 0)
                    throw AtlasProblem.Invalid("Choose an accessible file inside this project.");
                return new { Available = true };
            }));
        group.MapPost("/{id}/save", (string id, SaveRequest input, ProjectRegistry projects, CancellationToken ct) =>
            Write(projects, Binding(projects, id), input, true, ct));
        group.MapPost("/{id}/options", (string id, ProjectOptions input, ProjectRegistry projects) => projects.Configure(id, input));
    }
}
