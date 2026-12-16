using Atlas.Api.Research;
using static Atlas.Api.Specialists.LibraryText;

namespace Atlas.Api.Specialists;

/// <summary>Conversation and task views over the specialist objects and publication manifest.</summary>
public sealed partial class SpecialistLibrary(SpecialistStore store)
{
    private object Gate => store.Sync;

    private Snapshot Resolve(string id, string[]? scope = null)
    {
        id = Required(id, 64);
        if (Guid.TryParse(id, out _))
            id = store.List(scope, true).SingleOrDefault(h => h.SpecialistId == id)?.SnapshotId ?? throw AtlasProblem.NotFound("Specialist");
        var revision = store.Snapshot(id, scope).Snapshot;
        var artifacts = revision.Artifacts.Select(a => store.Artifact(a, scope)).ToArray();
        var first = artifacts.First();
        var item = first.Item;
        var sources = item.Sources.Select(s => new Reference(s.Title, s.Url, s.Excerpt)).ToList();
        var findings = item.Findings?.ToList() ?? [];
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
        var parents = revision.Parents.Where(pin => CanRead(pin, scope)).ToArray();
        var basis = (revision.Basis ?? []).Where(pin => CanRead(pin, scope)).ToArray();
        return new(id, new(revision.SpecialistId, revision.Name, revision.Description, revision.Instructions,
            revision.Revision, revision.Previous, parents.FirstOrDefault(), basis,
            revision.CreatedAt, first.Actor, added, parents, revision.Artifacts,
            artifacts.Select((a, i) => new RecordView(revision.Artifacts[i], a.Item)).ToArray()));
    }

    private bool CanRead(string pin, string[]? scope) =>
        scope is null || SpecialistStore.Visible(store.Snapshot(pin).Snapshot.SpecialistId, scope);

    public Specialist[] Heads(string[]? scope = null, bool archived = false)
    {
        lock (Gate) return store.List(scope, archived).Select(h =>
        {
            var r = store.Snapshot(h.SnapshotId, scope).Snapshot;
            var parentId = r.Parents.FirstOrDefault(pin => CanRead(pin, scope));
            var parent = parentId is null ? null : store.Snapshot(parentId, scope).Snapshot;
            var entry = h.Catalog!;
            var catalog = entry with
            {
                ParentId = entry.ParentId is { } id && SpecialistStore.Visible(id, scope) ? id : null,
                Related = entry.Related?.Where(id => SpecialistStore.Visible(id, scope)).ToArray()
            };
            return (r.CreatedAt, Head: new Specialist(h.SpecialistId, h.Name, h.Revision, h.SnapshotId, parentId,
                h.Description, parent?.Name, parent?.Revision, parent?.SpecialistId, catalog));
        }).OrderByDescending(x => x.CreatedAt).Select(x => x.Head).ToArray();
    }

    internal object InspectRecord(string id, string[]? scope = null)
    {
        id = Required(id, 64);
        if (!Guid.TryParse(id, out _) && store.FindArtifact(id, scope) is { } artifact)
            return new { ArtifactId = id, Artifact = artifact };
        return Inspect(id, scope);
    }

    public Inspection Inspect(string id, string[]? scope = null)
    {
        lock (Gate)
        {
            var snapshot = Resolve(id, scope);
            var heads = Heads(scope, true);
            var self = heads.Single(x => x.SpecialistId == snapshot.Revision.SpecialistId);
            var related = heads.Where(h => h.Catalog?.ParentId == self.SpecialistId || self.Catalog?.Related?.Contains(h.SpecialistId) == true ||
                h.Catalog?.Related?.Contains(self.SpecialistId) == true || store.Snapshot(h.Current, scope).Snapshot.Parents.Any(parent =>
                    CanRead(parent, scope) && store.Snapshot(parent, scope).Snapshot.SpecialistId == self.SpecialistId)).Select(h => h.Current);
            var history = store.Lineage(self.Current, scope).Select(v => v.SnapshotId).ToArray();
            var earlier = history.SkipWhile(x => x != snapshot.Id).Skip(1).Take(8).Select(x => Resolve(x, scope))
                .Select(s => new Change(s.Id, s.Revision.Version, s.Revision.Added.Kind, Clip(s.Revision.Added.Text, 240)));
            return new(snapshot, self, [.. related], history, [.. earlier]);
        }
    }

    public object Export(string[]? scope = null)
    {
        lock (Gate)
        {
            var catalog = store.List(scope, true);
            var snapshots = catalog.SelectMany(h => store.Lineage(h.SnapshotId, scope)).ToArray();
            var artifacts = snapshots.SelectMany(s => s.Snapshot.Artifacts).Distinct().ToDictionary(id => id, id => store.Artifact(id, scope));
            return new { Format = "specialists-v2", Snapshots = snapshots, Artifacts = artifacts, Catalog = catalog };
        }
    }

    private static string Key(string name) => name.Trim().ToUpperInvariant();

    private const string DefaultInstructions =
        "Preserve conflicting evidence and its conditions. Distinguish measurements, inferences and proposed tests.";

    private static void Validate(Contribution added)
    {
        Check(added.Text); Check(added.Provenance); Check(added.Limitations);
        foreach (var source in added.Sources)
        {
            Check(source.Title); Check(source.Url); Check(source.Excerpt);
        }
        foreach (var claim in added.Findings)
        {
            Check(claim.Text); Check(claim.Confidence); Check(claim.Kind ?? "");
            if (claim.SourceIndexes.Any(i => i < 0 || i >= added.Sources.Length))
                throw AtlasProblem.Invalid("Invalid source reference.");
        }
        if (Encode(added).Length > 512_000)
            throw AtlasProblem.Invalid("This contribution exceeds 512,000 JSON characters. Submit a smaller contribution.");
    }
}
