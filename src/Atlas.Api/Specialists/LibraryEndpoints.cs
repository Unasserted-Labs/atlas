using Atlas.Api.Campaigns;
using Atlas.Api.Data;
using Atlas.Api.Integrations;
using Atlas.Api.Research;
using Atlas.Api.Workspaces;
using Microsoft.EntityFrameworkCore;

namespace Atlas.Api.Specialists;

public static class LibraryEndpoints
{
    public static void MapSpecialists(this WebApplication app)
    {
        var group = app.MapGroup("/api/library");
        group.MapGet("/", (string? project, SpecialistLibrary library, SpecialistStore store, IResearchEngine engine) =>
            new { Specialists = library.Heads(project, true), Provider = engine.Info, Policy = store.Policy(project) });
        group.MapPost("/policy", async (string? project, LearningPolicy policy, SpecialistStore store, AtlasDb db, CancellationToken ct) =>
        {
            await ActiveProject(project, db, ct);
            return store.SetPolicy(project, policy);
        });
        group.MapPost("/catalog/{id}", (string id, string? project, CatalogEntry entry, SpecialistStore store) =>
            store.Organize(id, project, entry));
        group.MapGet("/snapshot/{id}", (string id, string? project, SpecialistLibrary library) => library.Inspect(id, project));
        group.MapPost("/context", (Lookup lookup, SpecialistLibrary library) => library.Context(lookup));
        group.MapPost("/turns", async (TurnRequest request, SpecialistWorker worker, AtlasDb db, CancellationToken ct) =>
        {
            await ActiveProject(request.Project, db, ct);
            return worker.Submit(request);
        });
        group.MapGet("/turns/{id}", (string id, SpecialistLibrary library) => library.Status(id));
        group.MapPost("/turns/{id}/cancel", (string id, SpecialistWorker worker) => worker.Cancel(id));
        group.MapGet("/sessions/{id}", (string id, int? offset, SpecialistLibrary library) => library.Session(id, offset ?? 0));
        group.MapGet("/activity", (int? offset, string? project, SpecialistLibrary library) => library.Activity(offset ?? 0, project));
        group.MapGet("/export", (string? project, SpecialistLibrary library) => Results.File(
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(library.Export(project), LibraryText.Json),
            "application/json", "atlas-specialists.json"));
        group.MapPost("/import/{nodeId}", ImportAsync);
    }

    private static async Task ActiveProject(string? project, AtlasDb db, CancellationToken ct)
    {
        if (project is not null && !await db.Workspaces.AnyAsync(w => w.Id == project && w.ArchivedAt == null, ct))
            throw AtlasProblem.NotFound("Active project");
    }

    private static async Task<Snapshot> ImportAsync(string nodeId, WorkspaceScope scope, AtlasDb db,
        SpecialistLibrary library, CancellationToken ct)
    {
        var node = await scope.RequireNodeAsync(nodeId, ct);
        var originals = await db.Sources.AsNoTracking().Where(s => s.NodeId == node.Id).OrderBy(s => s.Id).ToListAsync(ct);
        var findings = await db.Findings.AsNoTracking().Where(f => f.NodeId == node.Id).OrderBy(f => f.Id).ToListAsync(ct);
        var experiments = await (from spec in db.Set<CampaignExperimentSpecification>()
            join report in db.Set<CampaignExperimentResult>() on spec.Id equals report.ExperimentId
            where spec.NodeId == node.Id orderby report.Id select new { spec, report }).AsNoTracking().ToListAsync(ct);
        if (findings.Count == 0 && experiments.Count == 0 && string.IsNullOrWhiteSpace(node.Summary))
            throw AtlasProblem.Invalid("Choose a topic with a summary, findings or experiment results.");
        var claims = findings.Select(f => new Claim(f.Text,
            f.SourceIds.Select(id => originals.FindIndex(s => s.Id == id)).Where(i => i >= 0).ToArray(),
            f.Confidence, f.Id, f.Kind)).ToList();
        foreach (var item in experiments)
        {
            var r = item.report;
            claims.Add(new($"{item.spec.Title}\n{item.spec.Setup}\n{item.spec.Procedure}\n{r.ObservedOutcome}\n" +
                $"Code {r.CodeRevision}. Limits: {r.Limitations}\n{string.Join("\n", r.ArtifactUrls)}", [],
                "externally reported", r.Id, $"experiment {r.ExperimentId}"));
        }
        return library.Import(node.Title, new("imported research", node.Question + "\n" + node.Summary,
            $"Workspace {node.WorkspaceId}, topic {node.Id}",
            "Imported from one topic. No revalidation. References outside this topic remain in the workspace.",
            [.. claims], originals.Select(s => new Reference(s.Title, s.Url, s.Excerpt, s.Id, s.Origin)).ToArray()));
    }

    public sealed record ToolRequest(Lookup? Lookup = null, TurnRequest? Turn = null, string? Id = null, int Offset = 0, string? Project = null);

    public static void MapSpecialistTools(this WebApplication app, IServiceScopeFactory scopes)
    {
        app.MapPost("/agent/v1/library/{operation}", async Task<object> (string operation, ToolRequest body,
            HttpContext context, CancellationToken ct) =>
        {
            var grant = (IntegrationGrant)context.Items[typeof(IntegrationGrant)]!;
            var project = body.Project;
            var capability = operation switch
            {
                "context" or "consult" or "inspect" => project is null ? "readSpecialists" : "readProject",
                "remember" when project is not null => "contributeProject",
                _ => GrantTokens.ControlCapability
            };
            GrantAuthorization.RequireCapability(grant, capability);
            using var scope = scopes.CreateScope();
            var services = scope.ServiceProvider;
            var library = services.GetRequiredService<SpecialistLibrary>();
            var worker = services.GetRequiredService<SpecialistWorker>();
            var actor = "agent:" + grant.Id;
            var runtime = services.GetRequiredService<WorkRuntime>();
            await runtime.Writes.WaitAsync(ct);
            try
            {
                var auth = services.GetRequiredService<GrantAuthorization>();
                var current = await auth.RequireCurrentCapabilityAsync(grant, capability, ct);
                if (project is not null)
                {
                    if (project != current.WorkspaceId || project != grant.WorkspaceId)
                        throw new AtlasProblem(403, "Project denied", "Select this connection's project.");
                    await auth.ScopeAsync(grant, ct);
                    GrantAuthorization.RequireCapability(current, "readProject");
                }
                // Only the checked envelope may define scope. Never trust nested request scope.
                if (body.Lookup?.Project is not null || body.Turn?.Project is not null)
                    throw AtlasProblem.Invalid("Specify project only on the request envelope.");
                if (operation is "status" or "cancel" && body.Id is not null &&
                    library.Status(body.Id, actor).Plan.Project != project)
                    throw AtlasProblem.NotFound("Execution");
                return operation switch
                {
                    "context" when body.Lookup is not null => library.Context(body.Lookup with { Project = project }),
                    "consult" when body.Lookup is not null => library.Consult(body.Lookup with { Project = project }),
                    "inspect" when body.Id is not null => library.InspectRecord(body.Id, project),
                    "inspect" => library.Heads(project).Skip(Math.Max(0, body.Offset)).Take(30).ToArray(),
                    "learn" or "remember" or "ask" when body.Turn is { SessionId: null } turn =>
                        worker.Submit(turn with { Mode = operation, Project = project,
                            Routine = turn.Routine || !GrantTokens.HasFullControl(current) }, actor),
                    "status" when body.Id is not null => library.Status(body.Id, actor),
                    "cancel" when body.Id is not null => worker.Cancel(body.Id, actor),
                    _ => throw AtlasProblem.Invalid("Choose a supported specialist operation and supply its arguments.")
                };
            }
            finally { runtime.Writes.Release(); }
        });
    }
}
