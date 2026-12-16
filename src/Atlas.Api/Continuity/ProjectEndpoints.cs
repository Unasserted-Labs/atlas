using System.Text.Json.Serialization;
using Atlas.Api.Integrations;
using Atlas.Api.Research;

namespace Atlas.Api.Continuity;

public sealed record ProjectEvent(string Kind, string Cwd, string SessionId, string? TurnId = null,
    string? Prompt = null, string? Answer = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Paths = null);
public sealed record HookReply(string? Receipt = null, int Count = 0);

public static class ProjectEndpoints
{
    public sealed record Create(string Name, string Root, bool Writable = false, bool AutoContinue = false, bool CaptureText = false);
    public sealed record Pause(bool Paused);
    public sealed record Recall(string Receipt);

    public static void MapProjects(this WebApplication app)
    {
        var group = app.MapGroup("/api/projects");
        group.AddEndpointFilter(async (ctx, next) =>
        {
            ctx.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(ctx);
        });
        KnowledgeEndpoints.MapOwner(group);
        group.MapGet("", (ProjectRegistry projects, AgentApiHost host) =>
            new { Projects = projects.List(), AgentUrl = host.Url });
        group.MapPost("", async (Create input, ProjectRegistry projects, AgentApiHost host, CancellationToken ct) =>
        {
            await host.EnsureStartedAsync(ct);
            return projects.Create(input.Name, input.Root, host.Url, new(input.Writable, input.AutoContinue, input.CaptureText));
        });
        group.MapPost("/{id}/rotate", async (string id, ProjectRegistry projects, AgentApiHost host, CancellationToken ct) =>
        {
            await host.EnsureStartedAsync(ct);
            return projects.Rotate(id, host.Url);
        });
        group.MapPost("/{id}/pause", (string id, Pause input, ProjectRegistry projects) => projects.Pause(id, input.Paused));
        group.MapPost("/{id}/delete", (string id, ProjectRegistry projects) =>
        {
            projects.Delete(id);
            return new { Deleted = true };
        });
        group.MapGet("/{id}/specialists", (string id, ProjectRegistry projects) =>
            projects.Owner(id, store => store.Tree.View()));
        group.MapPost("/{id}/specialists", (string id, EditSpecialist input, ProjectRegistry projects) =>
            projects.Owner(id, store => store.Tree.Edit(input)));
        group.MapGet("/{id}/turns/{turnId}", (string id, string turnId, ProjectRegistry projects) =>
            projects.Owner(id, store => store.Find(turnId)));
        group.MapPost("/{id}/turns/{turnId}/relation", (string id, string turnId, TurnRelation link, ProjectRegistry projects) =>
            projects.Owner(id, store => store.Tree.Relate(turnId, link)));
        group.MapGet("/{id}/timeline", (string id, ProjectRegistry projects) => new { Turns = projects.Owner(id, store => store.Timeline()) });
    }

    public static void MapProjectAdapter(this WebApplication app, ProjectRegistry projects)
    {
        var group = app.MapGroup("/agent/v1/project");
        HostEvents.MapHostEvents(group, projects);
        KnowledgeEndpoints.MapAgent(group, projects);
        group.MapPost("/event", async (ProjectEvent input, HttpContext http, CancellationToken ct) =>
        {
            var project = (Project)http.Items[typeof(Project)]!;
            if (!GitBinding.Contains(project.Root, input.Cwd)) throw Connections.Unauthorized();
            if (!project.CaptureText || project.Pin != null) throw Connections.Unauthorized();
            if (input.Kind == "SessionStart") return new HookReply();
            if (input.Kind == "PostToolUse")
            {
                var paths = ChangePaths.Relative(project.Root, input.Cwd, input.Paths);
                if (paths.Length == 0) return new HookReply();
                input = input with { Paths = paths };
            }
            else if (input.Kind is not ("UserPromptSubmit" or "Stop" or "Interrupt"))
                throw AtlasProblem.Invalid("Unsupported hook event.");
            var state = await GitBinding.ReadAsync(project.Root, ct);
            return projects.Access(project, store => store.Capture(input, state));
        });
        group.MapPost("/recall", (Recall input, HttpContext http) =>
        {
            var project = (Project)http.Items[typeof(Project)]!;
            if (!project.CaptureText || project.Pin != null) throw Connections.Unauthorized();
            return projects.Access(project, store => store.Fetch(input.Receipt));
        });
    }
}
