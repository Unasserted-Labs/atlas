namespace Atlas.Api.Continuity;

internal sealed record AttachRequest(string Alias, string ClonePath, string Pin, string? ExpectedPin = null);
internal sealed record DetachRequest(string Alias, string ExpectedPin);
internal sealed record AttachmentInfo(string Alias, string Pin);
internal sealed record MountedStore(string Alias, string Pin, KnowledgeRepository Repository);

public sealed partial class ProjectRegistry
{
    // Store IDs are generated locally. Do not persist donor paths or put a mount in knowledge history.
    private sealed record StoredAttachment(string Alias, string Pin, string StoreId);
    private readonly Dictionary<string, (int GrantVersion, MountedStore[] Stores)> mounted = [];

    private static void ValidateAlias(string alias)
    {
        if (alias is not { Length: > 0 and <= 40 } or "local" || !char.IsAsciiLetterLower(alias[0]) ||
            alias.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c is not ('-' or '_')))
            throw AtlasProblem.Invalid("Use up to 40 lowercase letters, digits, hyphens or underscores, starting with a letter. The name local is reserved.");
        LibraryText.Check(alias);
    }

    private string StorePath(string id, StoredAttachment store)
    {
        if (!Guid.TryParseExact(store.StoreId, "N", out _)) throw AtlasProblem.Conflict("Invalid local attachment.");
        return Path.Combine(directory, id, "attachments", store.StoreId);
    }

    private static AttachmentInfo[] Describe(Entry entry) =>
        (entry.Stores ?? []).Select(a => new AttachmentInfo(a.Alias, a.Pin)).ToArray();

    internal AttachmentInfo[] ListAttachments(string id)
    {
        lock (gate)
        {
            var entries = Load();
            return Describe(entries[Find(entries, id)]);
        }
    }

    // Called in WithKnowledge. Separate stdio processes can change the registry between tool calls.
    internal MountedStore[] Attachments(Project project)
    {
        lock (gate)
        {
            var entries = Load();
            var entry = entries[Find(entries, project.Id)];
            if (entry.Project != project) throw AtlasProblem.Unauthorized();
            if (!mounted.TryGetValue(project.Id, out var cache) || cache.GrantVersion != project.GrantVersion)
            {
                var stores = (entry.Stores ?? []).Select(a => new MountedStore(a.Alias, a.Pin,
                    new KnowledgeRepository(StorePath(project.Id, a), a.StoreId))).ToArray();
                mounted[project.Id] = cache = (project.GrantVersion, stores);
            }
            foreach (var store in cache.Stores)
                if (!File.Exists(Path.Combine(store.Repository.RepositoryPath, "HEAD")))
                    throw AtlasProblem.Conflict("An attached store is unavailable. Have the owner detach or replace it.");
            return cache.Stores;
        }
    }

    private static StoredAttachment? Expected(Entry entry, string alias, string? pin)
    {
        var prior = entry.Stores?.SingleOrDefault(a => a.Alias == alias);
        if (prior?.Pin != pin)
            throw AtlasProblem.Conflict("Attachment changed. Refresh the attachment list and supply the existing pin for a replacement.");
        return prior;
    }

    internal AttachmentInfo[] Attach(string id, AttachRequest request)
    {
        ValidateAlias(request.Alias);
        if (!GitExpertiseStore.IsOid(request.Pin) || request.ExpectedPin != null && !GitExpertiseStore.IsOid(request.ExpectedPin))
            throw AtlasProblem.Invalid("Use a complete lowercase ATLAS checkpoint ID.");
        var source = GitBinding.ValidateClonePath(request.ClonePath);
        Project project;
        lock (gate)
        {
            var entries = Load();
            var entry = entries[Find(entries, id)];
            Expected(entry, request.Alias, request.ExpectedPin);
            project = entry.Project;
        }

        // Stage outside the live project directory and registry lock. A deleted binding, concurrent
        // update or invalid historical checkpoint must leave both the old pin and grants unchanged.
        var store = new StoredAttachment(request.Alias, request.Pin, Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "pending-" + store.StoreId);
        try
        {
            var staged = new KnowledgeRepository(path, store.StoreId);
            new GitExpertiseStore(staged.RepositoryPath).FetchPinned(source, store.Pin);
            if (staged.Head("main") != store.Pin) throw AtlasProblem.Invalid("Checkpoint did not match the requested pin.");
            _ = staged.Revision(store.Pin); // decode and validate every record at the selected pin
            return Replace(project, store.Alias, request.ExpectedPin, store, path);
        }
        finally { RemoveTree(path); }
    }

    internal AttachmentInfo[] Detach(string id, DetachRequest request)
    {
        ValidateAlias(request.Alias);
        if (!GitExpertiseStore.IsOid(request.ExpectedPin))
            throw AtlasProblem.Invalid("Provide the current attachment pin to remove it.");
        lock (gate)
        {
            var entries = Load();
            return Replace(entries[Find(entries, id)].Project, request.Alias, request.ExpectedPin, null, null);
        }
    }

    private AttachmentInfo[] Replace(Project project, string alias, string? expectedPin, StoredAttachment? next, string? stage)
    {
        lock (gate)
        {
            var entries = Load();
            var index = Find(entries, project.Id);
            var entry = entries[index];
            if (entry.Project != project) throw AtlasProblem.Conflict("Binding changed. Refresh and retry.");
            var old = Expected(entry, alias, expectedPin);
            var stores = (entry.Stores ?? []).Where(a => a.Alias != alias).ToList();
            if (next != null)
            {
                stores.Add(next);
                var destination = StorePath(project.Id, next);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                Directory.Move(stage!, destination);
            }
            entries[index] = entry with
            {
                Project = project with { GrantVersion = project.GrantVersion + 1 },
                Stores = stores.OrderBy(a => a.Alias, StringComparer.Ordinal).ToArray()
            };
            try { Save(entries); }
            catch
            {
                if (next != null) RemoveTree(StorePath(project.Id, next));
                throw;
            }
            mounted.Remove(project.Id);
            // The registry change revokes old access before local cleanup.
            if (old != null) RemoveTree(StorePath(project.Id, old));
            return Describe(entries[index]);
        }
    }
}
