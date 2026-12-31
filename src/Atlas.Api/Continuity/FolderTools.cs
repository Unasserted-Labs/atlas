using Atlas.Portable;

namespace Atlas.Api.Continuity;

internal static class FolderTools
{
    private sealed record Consult(string Task, Dictionary<string,string>? Facts = null, string? Specialist = null, int Budget = 4096);
    private sealed record EditSpecialist(Specialist Specialist, string? Version = null);
    private sealed record PinDependency(string Alias, string Source, string Revision, string? SpecialistId = null,
        bool Update = false, string? Expected = null, string? Target = null);
    private sealed record UnpinDependency(string Alias, string Expected);

    internal static void MapTools(this RouteGroupBuilder group)
    {
        group.MapPost("/{id}/catalog", (FolderBookmarks folders, string id) => folders.Access(id, root =>
        {
            var catalog = new Store(root).Catalog();
            var specialists = catalog.Specialists.Where(t => !t.Id.Contains('#')).ToArray();
            var pinned = catalog.Specialists.Where(t => t.Id.Contains('#')).Select(t => new { t.Id, t.Name });
            return new { Specialists = specialists, PinnedSpecialists = pinned, catalog.Dependencies,
                Versions = specialists.ToDictionary(t => t.Id, Store.Version) };
        }));
        group.MapPost("/{id}/consult", (FolderBookmarks folders, string id, Consult input) =>
            folders.Access(id, root =>
            {
                if (input.Task == null || input.Task.Length > 1000 || input.Budget is < 256 or > 64000)
                    throw AtlasProblem.Invalid("Provide a task and a budget of 256–64000 bytes.");
                return new { Context = new Query(root).Context(input.Task, input.Budget, null, input.Facts, input.Specialist) };
            }));
        group.MapPost("/{id}/specialist", (FolderBookmarks folders, string id, EditSpecialist input) =>
            folders.Access(id, root =>
            {
                new Store(root).SaveSpecialist(input.Specialist ?? throw AtlasProblem.Invalid("Provide a specialist."), input.Version);
                return new { Saved = true };
            }));
        group.MapPost("/{id}/dependency", (FolderBookmarks folders, string id, PinDependency input) =>
            folders.Access(id, root =>
            {
                var source = GitBinding.ValidateRoot(input.Source);
                FolderBookmarks.CheckHistoryRoot(source);
                if (input.Update && string.IsNullOrEmpty(input.Expected)) throw AtlasProblem.Conflict("Refresh the pin first.");
                return new Store(root).AddDependency(input.Alias, source, input.Revision, input.SpecialistId,
                    input.Update, input.Expected, input.Target);
            }));
        group.MapPost("/{id}/dependency/remove", (FolderBookmarks folders, string id, UnpinDependency input) =>
            folders.Access(id, root =>
            {
                if (string.IsNullOrEmpty(input.Expected)) throw AtlasProblem.Conflict("Refresh the pin first.");
                new Store(root).RemoveDependency(input.Alias, input.Expected);
                return new { Removed = true };
            }));
    }
}
