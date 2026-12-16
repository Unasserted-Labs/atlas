using Atlas.Api.Integrations;

namespace Atlas.Api.Continuity;

internal static class HostEvents
{
    public static void MapHostEvents(RouteGroupBuilder group, ProjectRegistry projects)
    {
        group.MapPost("/host", async (HostEvent input, HttpContext context, CancellationToken ct) =>
        {
            var project = (Project)context.Items[typeof(Project)]!;
            if (!GitBinding.Contains(project.Root, input.Cwd)) throw Connections.Unauthorized();
            if (input.Kind == "edit" && !input.Replay)
            {
                var paths = ChangePaths.Relative(project.Root, input.Cwd, input.Paths);
                if (paths.Length == 0) return new HostReply();
                input = input with { Paths = paths };
            }
            var capture = project.CaptureText && project.Pin is null && !input.Replay && !input.IsContinuation && input.Kind != "start";
            var git = capture ? await GitBinding.ReadAsync(project.Root, ct) : null;
            return projects.Access(project, store =>
            {
                var reply = store.Hooks.Apply(input, project);
                if (git is not null)
                {
                    // Compatibility with private journal readers. Capture filters credentials and oversized text.
                    var kind = input.Kind switch
                    {
                        "prompt" => "UserPromptSubmit", "edit" => "PostToolUse", "interrupt" => "Interrupt", _ => "Stop"
                    };
                    store.Capture(new ProjectEvent(kind, input.Cwd, input.SessionId, input.TurnId,
                        input.Prompt, input.Answer, input.Paths), git);
                }
                return reply;
            });
        });
    }
}
