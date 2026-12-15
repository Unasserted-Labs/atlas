using Atlas.Api.Integrations;
using Atlas.Api.Research;

namespace Atlas.Api.Continuity;

public sealed record ProjectEvent(string Kind, string Cwd, string SessionId, string? TurnId = null,
    string? Prompt = null, string? Answer = null);
public sealed record HookReply(string? Receipt = null, int Count = 0);

public static class ProjectEndpoints
{
    public sealed record Create(string Name, string Root);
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
        group.MapGet("", (ProjectRegistry projects, AgentApiHost host) =>
            new { Projects = projects.List(), AgentUrl = host.Url });
        group.MapPost("", async (Create input, ProjectRegistry projects, AgentApiHost host, CancellationToken ct) =>
        {
            await host.EnsureStartedAsync(ct);
            return projects.Create(input.Name, input.Root, host.Url);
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
        group.MapGet("/{id}/timeline", (string id, ProjectRegistry projects) => new { Turns = projects.Timeline(id) });
    }

    public static void MapProjectAdapter(this WebApplication app, ProjectRegistry projects)
    {
        var group = app.MapGroup("/agent/v1/project");
        group.MapPost("/event", async (ProjectEvent input, HttpContext http, CancellationToken ct) =>
        {
            var project = (Project)http.Items[typeof(Project)]!;
            if (!GitBinding.Contains(project.Root, input.Cwd)) throw Connections.Unauthorized();
            if (input.Kind == "SessionStart") return new HookReply();
            if (input.Kind is not ("UserPromptSubmit" or "Stop" or "Interrupt"))
                throw AtlasProblem.Invalid("Unsupported hook event.");
            var state = await GitBinding.ReadAsync(project.Root, ct);
            return projects.Access(project, store => store.Capture(input, state));
        });
        group.MapPost("/recall", (Recall input, HttpContext http) =>
            projects.Access((Project)http.Items[typeof(Project)]!, store => store.Fetch(input.Receipt)));
    }
}
