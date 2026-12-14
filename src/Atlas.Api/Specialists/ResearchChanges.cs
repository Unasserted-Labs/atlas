using System.Text.RegularExpressions;
using Atlas.Api.Research;

namespace Atlas.Api.Specialists;

public sealed partial class SpecialistLibrary
{
    // The structured comparison handles semantic paraphrases. This conservative local
    // fallback catches near-copies even when the provider labels everything "add".
    private static bool Restates(string left, string right, bool allowNearCopy = true)
    {
        static string[] Words(string text) => Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{N}]+(?:[.,]\d+)?|[-+<>=%]")
            .Select(m => m.Value).Where(w => w is not ("a" or "an" or "the")).ToArray();
        var a = Words(left);
        var b = Words(right);
        if (a.SequenceEqual(b)) return true;
        if (!allowNearCopy || Math.Min(a.Length, b.Length) < 8) return false;
        static bool Critical(string word) => word.Any(char.IsDigit) || word is "never" or "no" or "not" or "without" or
            "only" or "unless" or "before" or "after" or "except" or "if" or "when" or "always" or "may" or "must" ||
            !char.IsLetter(word[0]);
        if (!a.Where(Critical).SequenceEqual(b.Where(Critical))) return false;
        // Keep ordering significant ("A blocks B" vs "B blocks A").
        static IEnumerable<(string, string)> Pairs(string[] words) => words.Zip(words.Skip(1));
        var pairs = Pairs(a).ToHashSet();
        var other = Pairs(b).ToHashSet();
        return pairs.Intersect(other).Count() >= .85 * pairs.Union(other).Count();
    }

    private static string SourceKey(EvidenceSource source) => source.Url.Split('#')[0].TrimEnd('/');

    private static KnowledgeItem WithSources(KnowledgeItem item, EvidenceSource[] sources)
    {
        var finding = item.Findings!.Single() with { SourceIndexes = Enumerable.Range(0, sources.Length).ToArray() };
        return item with { Sources = sources, Findings = [finding] };
    }

    private List<KnowledgeItem> Consolidate(SpecialistRun run, SpecialistHead? head, List<KnowledgeItem> proposals)
    {
        var scope = run.Plan.Readable;
        var candidates = head is null ? [] : store.Lineage(head.SnapshotId, scope).Take(64)
            .SelectMany(v => v.Snapshot.Artifacts).Select(id => new RecordView(id, store.Artifact(id, scope).Item)).ToArray();
        var stale = candidates.Select(c => c.Item.Record?.Supersedes).OfType<string>().ToHashSet();
        var current = candidates.Where(c => !stale.Contains(c.ArtifactId) && c.Item.Findings is { Length: > 0 }).ToArray();
        var seen = run.Context?.ArtifactIds ?? [];
        List<KnowledgeItem> changes = [];
        foreach (var proposal in proposals)
        {
            var claim = proposal.Findings!.Single();
            var action = claim.Action;
            var id = claim.ArtifactId;
            var next = proposal;
            if (action == "add")
            {
                if (id is not null) throw AtlasProblem.Invalid("An addition cannot replace a record.");
                var duplicate = changes.FindIndex(i => i.Kind == proposal.Kind && Restates(i.Text, proposal.Text));
                if (duplicate >= 0)
                {
                    var item = changes[duplicate];
                    var combined = item.Sources.Concat(proposal.Sources).DistinctBy(SourceKey).ToArray();
                    changes[duplicate] = WithSources(item, combined);
                    continue;
                }
                // Never use fuzzy overlap alone to attach a different source to an old claim.
                var match = current.FirstOrDefault(c => Restates(c.Item.Text, proposal.Text,
                    allowNearCopy: proposal.Sources.All(s => c.Item.Sources.Any(old => SourceKey(old) == SourceKey(s)))));
                if (match is null)
                {
                    // Repeating an already corrected statement must not revive it as a new record.
                    if (!candidates.Any(c => stale.Contains(c.ArtifactId) && Restates(c.Item.Text, proposal.Text)))
                        changes.Add(next);
                    continue;
                }
                // Never synthesize a replacement for something the worker did not see.
                if (!seen.Contains(match.ArtifactId))
                {
                    if (proposal.Sources.All(s => match.Item.Sources.Any(old => SourceKey(old) == SourceKey(s)))) continue;
                    throw AtlasProblem.Conflict("Review the latest evidence before adding support.");
                }
                action = "support";
                id = match.ArtifactId;
            }
            if (action is not ("support" or "refine" or "supersede") || id is null || !seen.Contains(id))
                throw AtlasProblem.Invalid("A change must reference a supplied research artifact.");
            var original = current.SingleOrDefault(c => c.ArtifactId == id)?.Item
                ?? throw AtlasProblem.Conflict("The referenced record is stale or belongs to a different specialist.");
            if (action == "support" || Restates(original.Text, proposal.Text, allowNearCopy: false))
            {
                // Keep the statement and its qualifications verbatim. A different title,
                // paraphrased excerpt or fragment of the same URL is not new evidence.
                var same = changes.FindIndex(i => i.Record?.Change == "support" && i.Record.Supersedes == id);
                var accumulated = same < 0 ? original : changes[same];
                var sources = accumulated.Sources.Concat(proposal.Sources).DistinctBy(SourceKey).ToArray();
                if (sources.Length == accumulated.Sources.DistinctBy(SourceKey).Count()) continue;
                if (same >= 0)
                {
                    changes[same] = WithSources(accumulated, sources);
                    continue;
                }
                action = "support";
                next = WithSources(original, sources);
            }
            var metadata = proposal.Record! with
            {
                Change = action, Supersedes = id,
                Confidence = action == "support" ? original.Record!.Confidence : proposal.Record!.Confidence
            };
            changes.Add(next with { Record = metadata, Findings = [next.Findings!.Single() with { Action = action, ArtifactId = id }] });
        }
        return changes;
    }
}
