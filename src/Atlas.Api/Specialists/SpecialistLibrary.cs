using Atlas.Api.Research;
using static Atlas.Api.Specialists.LibraryText;

namespace Atlas.Api.Specialists;

/// <summary>Conversation and task views over the existing specialists-v1 objects and publication manifest.</summary>
public sealed partial class SpecialistLibrary(SpecialistStore store)
{
    private object Gate => store.Sync;

    private Snapshot Resolve(string id, string? project = null)
    {
        id = Required(id, 64);
        if (Guid.TryParse(id, out _))
            id = store.List(project, true).SingleOrDefault(h => h.SpecialistId == id)?.SnapshotId ?? throw AtlasProblem.NotFound("Specialist");
        var revision = store.Snapshot(id, project).Snapshot;
        var artifacts = revision.Artifacts.Select(a => store.Artifact(a, project)).ToArray();
        var first = artifacts.First();
        var item = first.Item;
        var sources = item.Sources.Select((s, index) => new Reference(s.Title, s.Url, s.Excerpt,
            item.OriginalIds?.ElementAtOrDefault(index), item.Origins?.ElementAtOrDefault(index))).ToList();
        var findings = item.Findings?.ToList() ?? [];
        // Earlier v1 writers store each finding as its own artifact. Preserve its provenance and source links.
        foreach (var extra in artifacts.Skip(1))
        {
            var indexes = extra.Item.Sources.Select(s =>
            {
                var reference = new Reference(s.Title, s.Url, s.Excerpt);
                var i = sources.IndexOf(reference);
                if (i >= 0) return i;
                sources.Add(reference);
                return sources.Count - 1;
            }).ToArray();
            if (extra.Item.Findings is { Length: > 0 } claims)
                findings.AddRange(claims.Select(c => c with { SourceIndexes = c.SourceIndexes.Select(i => indexes[i]).ToArray() }));
            else findings.Add(new(extra.Item.Text, indexes, extra.Item.Provenance, Kind: extra.Item.Kind));
        }
        var added = new Contribution(item.Findings is null ? $"{item.Kind} · {first.Origin}" : first.Origin,
            item.Text, item.Provenance, item.Constraints, [.. findings], [.. sources]);
        return new(id, new(revision.SpecialistId, revision.Name, revision.Description, revision.Instructions,
            revision.Revision, revision.Previous, revision.Parents.FirstOrDefault(), revision.Basis ?? [],
            revision.CreatedAt, first.Actor, added, revision.Parents, revision.Artifacts,
            artifacts.Select((a, i) => new RecordView(revision.Artifacts[i], a.Item)).ToArray(), revision.Project));
    }

    public Specialist[] Heads(string? project = null, bool archived = false)
    {
        lock (Gate) return store.List(project, archived).Select(h =>
        {
            var r = store.Snapshot(h.SnapshotId, project).Snapshot;
            var parentId = r.Parents.FirstOrDefault();
            var parent = parentId is null ? null : store.Snapshot(parentId, project).Snapshot;
            return (r.CreatedAt, Head: new Specialist(h.SpecialistId, h.Name, h.Revision, h.SnapshotId, parentId,
                h.Description, parent?.Name, parent?.Revision, parent?.SpecialistId, h.Project, h.Catalog));
        }).OrderByDescending(x => x.CreatedAt).Select(x => x.Head).ToArray();
    }

    internal object InspectRecord(string id, string? project = null)
    {
        id = Required(id, 64);
        if (!Guid.TryParse(id, out _) && store.FindArtifact(id, project) is { } artifact)
            return new { ArtifactId = id, Artifact = artifact };
        return Inspect(id, project);
    }

    public Inspection Inspect(string id, string? project = null)
    {
        lock (Gate)
        {
            var snapshot = Resolve(id, project);
            var heads = Heads(project, true);
            var self = heads.Single(x => x.SpecialistId == snapshot.Revision.SpecialistId);
            var related = heads.Where(h => h.Catalog?.ParentId == self.SpecialistId || self.Catalog?.Related?.Contains(h.SpecialistId) == true ||
                h.Catalog?.Related?.Contains(self.SpecialistId) == true || store.Snapshot(h.Current, project).Snapshot.Parents.Any(parent =>
                    store.Snapshot(parent, project).Snapshot.SpecialistId == self.SpecialistId)).Select(h => h.Current);
            var history = store.Lineage(self.Current, project).Select(v => v.SnapshotId).ToArray();
            var earlier = history.SkipWhile(x => x != snapshot.Id).Skip(1).Take(8).Select(x => Resolve(x, project))
                .Select(s => new Change(s.Id, s.Revision.Version, s.Revision.Added.Kind, Clip(s.Revision.Added.Text, 240)));
            return new(snapshot, self, [.. related], history, [.. earlier]);
        }
    }

    public object Export(string? project = null)
    {
        lock (Gate)
        {
            var catalog = store.List(project, true);
            var snapshots = catalog.SelectMany(h => store.Lineage(h.SnapshotId, project)).ToArray();
            var artifacts = snapshots.SelectMany(s => s.Snapshot.Artifacts).Distinct().ToDictionary(id => id, id => store.Artifact(id, project));
            return new { Format = "specialists-v1", Snapshots = snapshots, Artifacts = artifacts, Catalog = catalog };
        }
    }

    private static string Key(string name) => name.Trim().ToUpperInvariant();

    private const string DefaultInstructions =
        "Preserve conflicting evidence and its conditions. Distinguish measurements, inferences and proposed tests.";

    private Snapshot Append(string key, string fingerprint, string name, string? parent, string[] basis, string actor, Contribution added)
    {
        Validate(added);
        var item = new KnowledgeItem(added.Kind switch
        {
            "external report" or "user report" => "observation",
            "imported research" => "source",
            _ => "interpretation"
        }, added.Text, added.Provenance, added.Limitations,
            added.Sources.Select(s => new EvidenceSource(s.Title, s.Url, s.Excerpt)).ToArray(),
            added.Findings, added.Sources.Select(s => s.OriginalId).ToArray(), added.Sources.Select(s => s.Origin).ToArray());
        var saved = store.Publish(key, actor, fingerprint, name, null, parent is null ? [] : [parent],
            Clip(added.Text, 260), DefaultInstructions,
            [item], added.Kind, basis);
        return Resolve(saved.SnapshotId);
    }

    // Import has no conversation or provider side effects. Re-importing identical material returns its first publication.
    public Snapshot Import(string name, Contribution added)
    {
        lock (Gate)
        {
            var fingerprint = Hash(Encode(new { name, added }));
            return Append("import:" + fingerprint, fingerprint, name, null, [], "owner", added);
        }
    }

    private static void Validate(Contribution added)
    {
        Check(added.Text); Check(added.Provenance); Check(added.Limitations);
        foreach (var source in added.Sources)
        {
            Check(source.Title); Check(source.Url); Check(source.Excerpt);
            Check(source.OriginalId ?? ""); Check(source.Origin ?? "");
        }
        foreach (var claim in added.Findings)
        {
            Check(claim.Text); Check(claim.Confidence); Check(claim.OriginalId ?? ""); Check(claim.Kind ?? "");
            if (claim.SourceIndexes.Any(i => i < 0 || i >= added.Sources.Length))
                throw AtlasProblem.Invalid("Invalid source reference.");
        }
        if (Encode(added).Length > 512_000)
            throw AtlasProblem.Invalid("This contribution exceeds 512,000 JSON characters. Select a smaller topic.");
    }
}
