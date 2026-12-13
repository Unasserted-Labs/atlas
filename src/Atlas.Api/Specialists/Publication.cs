using Atlas.Api.Research;

namespace Atlas.Api.Specialists;

public sealed partial class SpecialistStore
{
    public LearningPolicy Policy(string? project)
    {
        lock (gate) return Manifest().Policies.GetValueOrDefault(project ?? "shared") ?? new();
    }

    public LearningPolicy SetPolicy(string? project, LearningPolicy policy)
    {
        lock (gate)
        {
            if (policy.RoutineReports && (!policy.Enabled || project is null))
                throw AtlasProblem.Invalid("Routine reporting requires an enabled project.");
            var manifest = Manifest();
            manifest.Policies[project ?? "shared"] = policy;
            Write(ManifestPath, manifest);
            return policy;
        }
    }

    internal void RequireLearning(string? project, bool routine)
    {
        var policy = Policy(project);
        if (!policy.Enabled || (routine && (!policy.RoutineReports || project is null)))
            throw new AtlasProblem(403, "Learning disabled", "Check learning permissions for this scope.");
    }

    public CatalogEntry Organize(string id, string? project, CatalogEntry entry)
    {
        lock (gate)
        {
            var manifest = Manifest();
            var heads = Catalog(manifest).Where(h => Visible(h.Project, project)).ToDictionary(h => h.SpecialistId);
            if (!heads.TryGetValue(id, out var self) || self.Project != project) throw AtlasProblem.NotFound("Specialist");
            var name = ExpertiseRouter.Name(entry.Name);
            if (heads.Values.Any(h => h.Project == project && h.SpecialistId != id && Same(h.Name, name)))
                throw AtlasProblem.Conflict("This name is already in use.");
            var links = entry.Related ?? [];
            if (links.Length > 12 || links.Distinct().Count() != links.Length ||
                links.Any(x => x is null || x == id || !heads.ContainsKey(x)))
                throw AtlasProblem.Invalid("Select distinct related specialists.");
            HashSet<string> seen = [id];
            for (var next = entry.ParentId; next is not null; next = heads[next].Catalog!.ParentId)
                if (!heads.ContainsKey(next) || !seen.Add(next)) throw AtlasProblem.Invalid("Invalid or circular grouping.");
            manifest.Catalog[id] = entry with { Name = name };
            Write(ManifestPath, manifest);
            return manifest.Catalog[id];
        }
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private KnowledgeItem ValidateItem(KnowledgeItem item, SpecialistRevision? previous, string? project,
        string origin, HashSet<string> revised)
    {
        if (!Kinds.Contains(item.Kind)) throw AtlasProblem.Invalid("Unknown knowledge kind.");
        if (item.Sources.Length > (origin == "imported research" ? 500 : 12)) throw AtlasProblem.Invalid("Too many sources.");
        foreach (var source in item.Sources)
        {
            Check(source.Title, 500, "Source title");
            Check(source.Url, 2000, "Source URL");
            Check(source.Excerpt, 3500, "Source excerpt", false);
        }
        var meta = item.Record;
        if (meta?.Project != project) throw AtlasProblem.Invalid("Inconsistent record scope.");
        if (meta is not null)
        {
            LibraryText.Check(Serialize(meta));
            if (meta.Supersedes is not null && meta.Contradicts is not null)
                throw AtlasProblem.Invalid("Choose one relationship per record.");
            if ((meta.Supersedes ?? meta.Contradicts) is { } link)
            {
                // Only records in the target's own chain may be replaced. Inherited records belong to another identity.
                var found = false;
                for (var node = previous; node is not null; node = node.Previous is { } prior ? Snapshot(prior, project).Snapshot : null)
                {
                    if (node.Artifacts.Contains(link)) { found = true; break; }
                    if (meta.Supersedes is not null && node.Artifacts.Any(a => Artifact(a, project).Item.Record?.Supersedes == link))
                        throw AtlasProblem.Conflict("Already corrected. Review the current record before revising it.");
                }
                if (!found) throw AtlasProblem.Invalid("Link a record from this specialist.");
                if (meta.Supersedes is not null)
                {
                    if (!revised.Add(link)) throw AtlasProblem.Conflict("Two replacements for one record.");
                    var original = Artifact(link, project).Item.Record;
                    meta = meta with { Id = original?.Id ?? link, Version = (original?.Version ?? 1) + 1 };
                }
            }
        }
        return item with { Text = Check(item.Text, 20000, "Knowledge"), Record = meta,
            Provenance = Check(item.Provenance, 2000, "Provenance"),
            Constraints = Check(item.Constraints, 6000, "Constraints", false) };
    }

    internal Publication[] PublishMany(string key, string actor, string fingerprint, Delta[] changes, string? project, bool routine)
    {
        lock (gate)
        {
            var receiptId = RunId(actor, key);
            var manifest = Manifest();
            if (manifest.Receipts.TryGetValue(receiptId, out var receipt))
            {
                if (receipt.Fingerprint != fingerprint) throw AtlasProblem.Conflict("The publication key was already used for different content.");
                return receipt.Changes ?? [receipt.Result];
            }
            RequireLearning(project, routine);
            if (changes.Length is < 1 or > 6 || changes.Sum(c => c.Items.Length) > 16)
                throw AtlasProblem.Invalid("Publish up to six specialists and sixteen records.");
            var heads = Catalog(manifest).Where(h => h.Project == project).ToArray();
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> revised = [];
            var prepared = changes.Select(c =>
            {
                var name = ExpertiseRouter.Name(c.Name);
                var head = heads.SingleOrDefault(x => Same(x.Name, name));
                if (!names.Add(name) || head?.Catalog?.Archived == true ||
                    (c.SpecialistId is not null && head?.SpecialistId != c.SpecialistId))
                    throw AtlasProblem.Conflict("Target duplicated, archived or renamed. Check current specialist names.");
                var previous = head is null ? null : Snapshot(head.SnapshotId, project).Snapshot;
                if (c.Items.Length == 0 || c.Parents.Length > 4 || c.Parents.Distinct().Count() != c.Parents.Length)
                    throw AtlasProblem.Invalid("Supply records and at most four distinct pinned parents.");
                if (previous is not null && c.Parents.Length > 0 && !c.Parents.SequenceEqual(previous.Parents))
                    throw AtlasProblem.Conflict("Existing inheritance is pinned.");
                foreach (var pin in c.Parents.Concat(c.Basis ?? [])) Snapshot(pin, project);
                var items = c.Items.Select(item => ValidateItem(item, previous, project, c.Origin, revised)).ToArray();
                var revision = new SpecialistRevision(previous?.SpecialistId ?? Guid.NewGuid().ToString(), name,
                    previous?.Description ?? Check(c.Description, 1000, "Description", false),
                    previous?.Instructions ?? Check(c.Instructions, 2000, "Instructions", false),
                    head?.SnapshotId, previous?.Parents ?? c.Parents, [], (previous?.Revision ?? 0) + 1,
                    DateTime.UtcNow, c.Basis, project);
                return (revision, items, c.Origin);
            }).ToArray();

            List<Publication> results = [];
            foreach (var (revision, items, origin) in prepared)
            {
                var artifacts = items.Select(item => Put("artifacts", new KnowledgeArtifact(item, origin, actor, revision.CreatedAt))).ToArray();
                var snapshotId = Put("snapshots", revision with { Artifacts = artifacts });
                manifest.Heads[revision.SpecialistId] = snapshotId;
                if (revision.Previous is null && revision.Parents.FirstOrDefault() is { } parent)
                    manifest.Catalog[revision.SpecialistId] = new(revision.Name, ParentId: Snapshot(parent, project).Snapshot.SpecialistId);
                results.Add(new(snapshotId, revision.SpecialistId, revision.Revision));
            }
            manifest.Receipts[receiptId] = new(fingerprint, results[0], [.. results]);
            Write(ManifestPath, manifest);
            return [.. results];
        }
    }
}
