using Atlas.Api.Research;

namespace Atlas.Api.Specialists;

public sealed partial class SpecialistStore
{
    public LearningPolicy Policy { get { lock (gate) return Manifest().Policy; } }

    public LearningPolicy SetPolicy(LearningPolicy policy)
    {
        lock (gate)
        {
            Write(ManifestPath, Manifest() with { Policy = policy });
            return policy;
        }
    }

    internal void RequireLearning()
    {
        if (!Policy.Enabled)
            throw new AtlasProblem(403, "Learning disabled", "The owner disabled learning in Settings.");
    }

    public CatalogEntry Organize(string id, CatalogEntry entry)
    {
        lock (gate)
        {
            var manifest = Manifest();
            var heads = Catalog(manifest).ToDictionary(h => h.SpecialistId);
            if (!heads.TryGetValue(id, out var self)) throw AtlasProblem.NotFound("Specialist");
            var name = ExpertiseRouter.Name(entry.Name);
            if (heads.Values.Any(h => h.SpecialistId != id && Same(h.Name, name)))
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

    private KnowledgeItem ValidateItem(KnowledgeItem item, SpecialistRevision? previous, HashSet<string> revised)
    {
        if (!Kinds.Contains(item.Kind)) throw AtlasProblem.Invalid("Unknown knowledge kind.");
        if (item.Sources.Length > 12) throw AtlasProblem.Invalid("Too many sources.");
        foreach (var source in item.Sources)
        {
            Check(source.Title, 500, "Source title");
            Check(source.Url, 2000, "Source URL");
            Check(source.Excerpt, 3500, "Source excerpt", false);
        }
        var meta = item.Record;
        if (meta is not null)
        {
            LibraryText.Check(Serialize(meta));
            if (meta.Supersedes is not null && meta.Contradicts is not null)
                throw AtlasProblem.Invalid("Choose one relationship per record.");
            if ((meta.Supersedes ?? meta.Contradicts) is { } link)
            {
                // Only records in the target's own chain may be replaced. Inherited records belong to another identity.
                var found = false;
                for (var node = previous; node is not null; node = node.Previous is { } prior ? Snapshot(prior).Snapshot : null)
                {
                    if (node.Artifacts.Contains(link)) { found = true; break; }
                    if (meta.Supersedes is not null && node.Artifacts.Any(a => Artifact(a).Item.Record?.Supersedes == link))
                        throw AtlasProblem.Conflict("Already corrected. Review the current record before revising it.");
                }
                if (!found) throw AtlasProblem.Invalid("Link a record from this specialist.");
                if (meta.Supersedes is not null)
                {
                    if (!revised.Add(link)) throw AtlasProblem.Conflict("Two replacements for one record.");
                    var original = Artifact(link).Item.Record;
                    meta = meta with { Id = original?.Id ?? link, Version = (original?.Version ?? 1) + 1 };
                }
            }
        }
        return item with { Text = Check(item.Text, 20000, "Knowledge"), Record = meta,
            Provenance = Check(item.Provenance, 2000, "Provenance"),
            Constraints = Check(item.Constraints, 6000, "Constraints", false) };
    }

    internal Publication[] PublishMany(string key, string actor, string fingerprint, Delta[] changes, string? destination, ChangeSummary? knowledge)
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
            RequireLearning();
            if (changes.Length is < 1 or > 6 || changes.Sum(c => c.Items.Length) > 16)
                throw AtlasProblem.Invalid("Publish up to six specialists and sixteen records.");
            var heads = Catalog(manifest).ToArray();
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> revised = [];
            var prepared = changes.Select(c =>
            {
                var name = ExpertiseRouter.Name(c.Name);
                var head = heads.SingleOrDefault(x => Same(x.Name, name));
                if (destination is not null && head?.SpecialistId != destination)
                    throw new AtlasProblem(403, "Contribution denied", "Select the authorized specialist.");
                if (!names.Add(name) || head?.Catalog?.Archived == true ||
                    (c.SpecialistId is not null && head?.SpecialistId != c.SpecialistId))
                    throw AtlasProblem.Conflict("Target duplicated, archived or renamed. Check current specialist names.");
                var previous = head is null ? null : Snapshot(head.SnapshotId).Snapshot;
                if (c.Items.Length == 0 || c.Parents.Length > 4 || c.Parents.Distinct().Count() != c.Parents.Length)
                    throw AtlasProblem.Invalid("Supply records and at most four distinct pinned parents.");
                if (previous is not null && c.Parents.Length > 0 && !c.Parents.SequenceEqual(previous.Parents))
                    throw AtlasProblem.Conflict("Existing inheritance is pinned.");
                foreach (var pin in c.Parents.Concat(c.Basis ?? [])) Snapshot(pin);
                var items = c.Items.Select(item => ValidateItem(item, previous, revised)).ToArray();
                var revision = new SpecialistRevision(previous?.SpecialistId ?? Guid.NewGuid().ToString(), name,
                    previous?.Description ?? Check(c.Description, 1000, "Description", false),
                    previous?.Instructions ?? Check(c.Instructions, 2000, "Instructions", false),
                    head?.SnapshotId, previous?.Parents ?? c.Parents, [], (previous?.Revision ?? 0) + 1,
                    DateTime.UtcNow, c.Basis);
                var entry = head?.Catalog ?? new CatalogEntry(name);
                if (previous is null && c.GroupUnderParent && c.Parents.FirstOrDefault() is { } parent)
                    entry = entry with { ParentId = Snapshot(parent).Snapshot.SpecialistId };
                if (c.RelatedId is { } related)
                {
                    if (actor != "owner" || related == revision.SpecialistId ||
                        !heads.Any(h => h.SpecialistId == related && h.Catalog?.Archived != true))
                        throw AtlasProblem.Invalid("Choose an active related specialist.");
                    var links = (entry.Related ?? []).Append(related).Distinct().ToArray();
                    if (links.Length > 12) throw AtlasProblem.Conflict("Review existing catalog links.");
                    entry = entry with { Related = links };
                }
                return (revision, items, c.Origin, entry);
            }).ToArray();

            List<Publication> results = [];
            foreach (var (revision, items, origin, entry) in prepared)
            {
                var artifacts = items.Select(item => Put("artifacts", new KnowledgeArtifact(revision.SpecialistId, item, origin, actor, revision.CreatedAt))).ToArray();
                var snapshotId = Put("snapshots", revision with { Artifacts = artifacts });
                manifest.Heads[revision.SpecialistId] = snapshotId;
                manifest.Catalog[revision.SpecialistId] = entry;
                results.Add(new(snapshotId, revision.SpecialistId, revision.Revision));
            }
            manifest.Receipts[receiptId] = new(fingerprint, results[0], [.. results], knowledge);
            Write(ManifestPath, manifest);
            return [.. results];
        }
    }
}
