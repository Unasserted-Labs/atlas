using Atlas.Portable;

namespace Atlas.Api.Continuity;

// Only the local owner can opt in. A grant on a managed checkpoint never grants
// access to the working folder's portable lessons, in either direction.
internal static class PortableEndpoints
{
    internal sealed record Browse(string? Search = null, int Offset = 0);
    internal sealed record Proposal(string Id, string Scope, string Title, string Body, string Evidence,
        string? Key = null, string? Choice = null);

    internal static void MapOwner(RouteGroupBuilder projects)
    {
        var group = projects.MapGroup("/{id}/portable");
        group.MapPost("/open", (ProjectRegistry registry, string id, Browse input) =>
            InFolder(registry, id, root =>
            {
                if (input.Offset < 0 || input.Search?.Length > 256) throw AtlasProblem.Invalid("Invalid search or offset.");
                if (!Store.IsFile(Path.Join(root, ".atlas", "atlas.json"))) return new { Initialized = false };
                var records = new Query(root).Search(input.Search ?? "");
                return new { Initialized = true, Total = records.Count, Records = records.Skip(input.Offset).Take(20).ToArray() };
            }));
        group.MapPost("/init", (ProjectRegistry registry, string id) =>
            InFolder(registry, id, root => Guidance.Initialize(root, Guidance.DefaultGuides(root), automatic: true,
                git => registry.ProtectLocalConfigs(root, git))));
        group.MapPost("/propose", (ProjectRegistry registry, string id, Proposal input) =>
            InFolder(registry, id, root => new Contributions(root).Contribute(
                new Lesson(input.Id, "decision", input.Scope, input.Title, input.Body, input.Evidence, "desktop",
                    Key: input.Key, Choice: input.Choice), draftOnly: true)));
    }

    internal static void CheckBoundary(string root, IReadOnlySet<string> registered)
    {
        var store = Path.Join(root, ".atlas");
        foreach (var folder in new[] { store, Path.Join(store, "records"), Path.Join(store, "specialists"), Path.Join(store, "dependencies") })
            if (registered.Contains(folder) || Store.IsDirectory(folder) && !GitBinding.Contains(root, folder, registered))
                throw AtlasProblem.Invalid("Portable expertise must stay within the selected folder, outside nested projects.");
    }

    private static object InFolder(ProjectRegistry registry, string id, Func<string, object> action) =>
        registry.WithKnowledge(id, null, (project, _, _, registered) =>
        {
            var root = GitBinding.ValidateRoot(project.Root);
            try
            {
                CheckBoundary(root, registered);
                return action(root);
            }
            catch (InvalidDataException error) { throw AtlasProblem.Invalid(error.Message); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw AtlasProblem.Invalid("Cannot access the portable store. Check folder permissions and Git availability.");
            }
        });
}
