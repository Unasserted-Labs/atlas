using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

internal sealed partial class KnowledgeRepository
{
    public CheckpointResult Merge(string branch, MergeRequest request, GitState git)
    {
        return Publish(branch, "owner", request.ExpectedHead, request.RetryKey, request, (state, head) =>
        {
            var source = Head(Label(request.Source));
            if (request.SourceHead != null && request.SourceHead != source ||
                request.Resolutions?.Count > 0 && request.SourceHead == null)
                throw AtlasProblem.Conflict("Review the current source head before resolving a merge.");
            var ancestors = Walk(head).Select(x => x.Id).ToHashSet();
            if (source == Empty || ancestors.Contains(source)) return new(head, true, []);
            if (head == Empty) return new(source, false, []);
            var shared = Walk(source).Where(x => ancestors.Contains(x.Id)).ToArray();
            var baseId = shared.FirstOrDefault().Id ?? Empty;
            // If there are independent common ancestors, choosing either silently can drop a resolution.
            var lineage = Walk(baseId).Select(x => x.Id).ToHashSet();
            if (shared.Any(x => !lineage.Contains(x.Id)))
                throw AtlasProblem.Conflict("Multiple merge bases. Reconcile the branches on a new fork.");
            var basis = At(baseId).Topics;
            var ours = At(head).Topics;
            var theirs = At(source).Topics;
            var conflicts = new List<string>();
            foreach (var (id, incoming) in theirs)
            {
                var original = basis.GetValueOrDefault(id);
                var local = ours.GetValueOrDefault(id);
                if (incoming == original || incoming == local) continue;
                var other = Get<Topic>(incoming);
                var collision = ours.FirstOrDefault(t => t.Key != id && Names.Equals(Get<Topic>(t.Value).Name, other.Name));
                if (collision.Key == null)
                {
                    if (original == local) { ours[id] = incoming; continue; }
                    if (original != null && local != null && Combine(original, local, other) is { } combined)
                    {
                        ours[id] = combined;
                        continue;
                    }
                }
                switch (request.Resolutions?.GetValueOrDefault(other.Name))
                {
                    case "ours": break;
                    case "theirs":
                        if (collision.Key != null) ours.Remove(collision.Key);
                        ours[id] = incoming;
                        break;
                    default: conflicts.Add(other.Name); break;
                }
            }
            if (conflicts.Count != 0) return new(head, false, conflicts.ToArray());
            var merged = new Snapshot(project, [head,source], DateTime.UtcNow, "owner", $"Merge {request.Source}", SafeGit(git), ours);
            ValidateTree(Topics(merged));
            return new(Put(merged), false, []);
        });
    }
    private string? Combine(string original, string local, Topic incoming)
    {
        var before = Get<Topic>(original);
        var current = Get<Topic>(local);
        static string Metadata(Topic value) => LibraryText.Hash(LibraryText.Encode(value with { Records = [] }));
        var result = current;
        if (Metadata(current) == Metadata(before)) result = incoming;
        else if (Metadata(incoming) != Metadata(before) && Metadata(current) != Metadata(incoming)) return null;
        var records = current.Records.Union(incoming.Records).ToArray();
        if (records.Select(r => Get<KnowledgeRecord>(r).Supersedes).OfType<string>().GroupBy(x => x).Any(g => g.Count() > 1))
            return null;
        return Put(result with { Records = records });
    }
}
