using Atlas.Api.Integrations;
using Atlas.Api.Research;

namespace Atlas.Api.Specialists;

public static class LibraryEndpoints
{
    public static void MapSpecialists(this WebApplication app)
    {
        var group = app.MapGroup("/api/library");
        group.MapGet("/", (SpecialistLibrary library, SpecialistStore store, IResearchEngine engine, WorkRuntime limits) =>
            new { Specialists = library.Heads(archived: true), Provider = engine.Info, store.Policy, limits.Concurrency, limits.TimeoutSeconds });
        group.MapPost("/policy", (LearningPolicy policy, SpecialistStore store) => store.SetPolicy(policy));
        group.MapPost("/catalog/{id}", (string id, CatalogEntry entry, SpecialistStore store) => store.Organize(id, entry));
        group.MapGet("/snapshot/{id}", (string id, SpecialistLibrary library) => library.Inspect(id));
        group.MapPost("/context", (Lookup lookup, SpecialistLibrary library) => library.Context(lookup));
        group.MapPost("/turns", (TurnRequest request, SpecialistWorker worker) => worker.Submit(request));
        group.MapGet("/turns/{id}", (string id, SpecialistLibrary library) => library.Status(id));
        group.MapPost("/turns/{id}/cancel", (string id, SpecialistWorker worker) => worker.Cancel(id));
        group.MapGet("/sessions/{id}", (string id, int? offset, SpecialistLibrary library) => library.Session(id, offset ?? 0));
        group.MapGet("/activity", (int? offset, SpecialistLibrary library) => library.Activity(offset ?? 0));
        group.MapGet("/export", (SpecialistLibrary library) => Results.File(
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(library.Export(), LibraryText.Json),
            "application/json", "atlas-specialists.json"));
    }

    public sealed record ToolRequest(Lookup? Lookup = null, TurnRequest? Turn = null, string? Id = null, int Offset = 0);

    public static void MapSpecialistTools(this WebApplication app, Connections connections,
        SpecialistLibrary library, SpecialistWorker worker)
    {
        app.MapPost("/agent/v1/library/{operation}", (string operation, ToolRequest body, HttpContext context) =>
        {
            var actor = ((Connection)context.Items[typeof(Connection)]!).Actor;
            return connections.WithAccess<object>(actor, operation, grant =>
            {
                var scope = grant.Readable;
                return operation switch
                {
                    "context" when body.Lookup is not null => library.Context(body.Lookup, scope),
                    "consult" when body.Lookup is not null => library.Consult(body.Lookup, scope),
                    "inspect" when body.Id is not null => library.InspectRecord(body.Id, scope),
                    "inspect" => library.Heads(scope).Skip(Math.Max(0, body.Offset)).Take(30).ToArray(),
                    "learn" or "remember" or "ask" when body.Turn is { SessionId: null, Parent: null, Specialist: null } turn =>
                        worker.Submit(turn with { Mode = operation }, actor, scope, grant.Permissions.ContributeTo),
                    "status" when body.Id is not null => library.Status(body.Id, actor),
                    "cancel" when body.Id is not null => worker.Cancel(body.Id, actor),
                    _ => throw AtlasProblem.Invalid("Use one of the six ATLAS tools with the required arguments.")
                };
            });
        });
    }
}
