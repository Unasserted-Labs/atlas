using System.Text.RegularExpressions;
using Atlas.Api.Research;
using static Atlas.Api.Specialists.LibraryText;

namespace Atlas.Api.Specialists;

public sealed partial class SpecialistLibrary
{
    private static void ValidateReport(TurnRequest request)
    {
        if (request.Code is { } code)
        {
            Required(code.Repository, 300);
            Required(code.Revision, 160);
            Required(code.Tests, 2000);
            if (code.Path is not null) Required(code.Path, 500);
        }
        if (request.Lessons is not { } lessons) return;
        if (lessons.Length > 16 || Encode(lessons).Length > 50000) throw AtlasProblem.Invalid("Report too large.");
        foreach (var lesson in lessons)
        {
            if (lesson is null || lesson.Kind is not ("observation" or "fact" or "procedure" or "failure" or
                "decision" or "correction" or "hypothesis" or "benchmark" or "limitation"))
                throw AtlasProblem.Invalid("Choose a supported lesson type.");
            Required(lesson.Text, 8000);
            if (lesson.Topic is not null) ExpertiseRouter.Name(lesson.Topic);
            if (lesson.Constraints is not null) Required(lesson.Constraints, 2000);
            if (lesson.Kind == "correction" && lesson.Supersedes is null)
                throw AtlasProblem.Invalid("Identify the record being corrected.");
            foreach (var edge in new[] { lesson.Supersedes, lesson.Contradicts }.OfType<string>())
                if (edge.Length != 64 || !edge.All(char.IsAsciiHexDigitLower)) throw AtlasProblem.Invalid("Invalid artifact reference.");
        }
    }

    private static bool Trivial(string text) => Regex.IsMatch(text.Trim(),
        @"^(?:(?:fixed?|corrected?) (?:a )?typo|done|ok|thanks|no (?:changes?|findings|lessons)|tests passed|task completed|nothing new)[.!]?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private Delta[] Curate(SpecialistRun run, Contribution contribution)
    {
        Validate(contribution);
        var p = run.Plan;
        var heads = store.List(p.Readable);
        var report = p.Mode == "remember";
        var target = p.Target;
        if (!report && target is null && ExpertiseRouter.IsName(contribution.Subject))
        {
            // Research proposes a durable concept in its structured response. It cannot name a hidden target.
            var proposal = ExpertiseRouter.Name(contribution.Subject);
            var match = heads.FirstOrDefault(h => ExpertiseRouter.Equivalent(h.Name, proposal));
            // An existing name may have advanced during research. Publish against that identity's
            // latest head while retaining the exact evidence snapshots the worker started with.
            target = match?.Name ?? proposal;
        }
        var groups = new Dictionary<string, List<KnowledgeItem>>(StringComparer.OrdinalIgnoreCase);
        var status = report ? "reported, unverified" : contribution.Kind == "simulated research"
            ? "simulation" : "provider-observed URL, unverified interpretation";

        void Add(string topic, Lesson lesson, Claim? claim)
        {
            if (Trivial(lesson.Text)) return;
            var sources = claim?.SourceIndexes.Select(i => contribution.Sources[i])
                .Select(s => new EvidenceSource(s.Title, s.Url, s.Excerpt)).ToArray() ?? [];
            var metadata = new RecordMetadata(Guid.NewGuid().ToString(), 1, run.Id,
                p.Text, p.Provider, p.Model, status, claim?.Confidence ?? "unrated",
                lesson.Supersedes, lesson.Contradicts, p.Code);
            var record = new KnowledgeItem(lesson.Kind, lesson.Text, contribution.Provenance,
                lesson.Constraints ?? contribution.Limitations, sources, claim is null ? null :
                    [claim with { SourceIndexes = Enumerable.Range(0, sources.Length).ToArray(), Topic = topic }], Record: metadata);
            if (!groups.TryGetValue(topic, out var list)) groups.Add(topic, list = []);
            if (!list.Any(x => x.Text == record.Text && x.Kind == record.Kind && x.Constraints == record.Constraints &&
                x.Record?.Supersedes == lesson.Supersedes && x.Record?.Contradicts == lesson.Contradicts &&
                x.Sources.SequenceEqual(sources))) list.Add(record);
        }

        if (report)
        {
            foreach (var lesson in p.Lessons ?? [new(p.Text)])
            {
                var topic = lesson.Topic ?? target;
                if (topic is null) continue;
                if (run.Actor != "owner" && !ExpertiseRouter.Equivalent(target!, topic))
                    throw new AtlasProblem(403, "Contribution denied", "A lesson cannot change the connection destination.");
                Add(heads.FirstOrDefault(h => ExpertiseRouter.Equivalent(h.Name, topic))?.Name ?? topic, lesson, null);
            }
        }
        else
        {
            var topics = contribution.Findings.Where(c => ExpertiseRouter.IsName(c.Topic))
                .GroupBy(c => c.Topic!.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(c => c.Text).Distinct().Count(), StringComparer.OrdinalIgnoreCase);
            foreach (var claim in contribution.Findings)
            {
                var kind = claim.Kind is "procedure" or "decision" or "hypothesis" or "failure" or "limitation"
                    ? claim.Kind : "interpretation";
                var subject = target;
                if (!p.Named && p.Pins.Length == 0 && claim.Topic?.Trim() is { } topic && topics.TryGetValue(topic, out var count))
                {
                    var selected = heads.FirstOrDefault(h => Key(h.Name) == Key(topic));
                    if ((selected is null ? count >= 2 && topics.Count > 1 : p.Basis.Contains(selected.SnapshotId)) &&
                        ExpertiseRouter.Terms(topic).Intersect(ExpertiseRouter.Terms(claim.Text)).Any())
                        subject = selected?.Name ?? topic;
                }
                if (subject is not null) Add(subject, new(claim.Text, kind), claim);
            }
        }

        List<Delta> deltas = [];
        foreach (var (name, items) in groups)
        {
            var existing = heads.FirstOrDefault(h => Key(h.Name) == Key(name));
            var main = target is not null && Key(target) == Key(name);
            var parent = main ? p.Parent : null;
            if (existing is not null)
            {
                var recent = store.Lineage(existing.SnapshotId, p.Readable).Take(64)
                    .SelectMany(x => x.Snapshot.Artifacts).Select(a => store.Artifact(a, p.Readable)).ToArray();
                items.RemoveAll(i => i.Record?.Supersedes is null && i.Record?.Contradicts is null && recent.Any(a =>
                    a.Actor == run.Actor && a.Item.Kind == i.Kind && a.Item.Text == i.Text && a.Item.Constraints == i.Constraints &&
                    a.Item.Provenance == i.Provenance && a.Item.Record?.Code == i.Record?.Code && a.Item.Sources.SequenceEqual(i.Sources)));
            }
            if (items.Count > 0)
                deltas.Add(new(name, main ? p.TargetId ?? existing?.SpecialistId : existing?.SpecialistId,
                    parent is null ? [] : [parent], name, DefaultInstructions, [.. items], contribution.Kind, p.Basis));
        }
        return [.. deltas];
    }
}
