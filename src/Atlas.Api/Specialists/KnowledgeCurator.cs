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
        // A model may choose only the exact roots selected for this execution. Explicit
        // pins, the user's destination and a connection's fixed scope take precedence.
        SpecialistHead? Selected(string? snapshot)
        {
            if (string.IsNullOrWhiteSpace(snapshot)) return null;
            if (!p.Basis.Contains(snapshot)) throw AtlasProblem.Invalid("Select a consulted snapshot.");
            var id = store.Snapshot(snapshot, p.Readable).Snapshot.SpecialistId;
            return heads.SingleOrDefault(h => h.SpecialistId == id)
                ?? throw AtlasProblem.Conflict("The selected specialist is archived.");
        }
        var organize = !report && run.Actor == "owner" && p.Pins.Length == 0 && p.Parent is null && !p.Named;
        var reuse = organize ? Selected(contribution.ReuseSnapshot) : null;
        var target = p.Target ?? reuse?.Name;
        if (!report && target is null && ExpertiseRouter.IsName(contribution.Subject))
        {
            var proposal = ExpertiseRouter.Name(contribution.Subject);
            target = heads.FirstOrDefault(h => ExpertiseRouter.Equivalent(h.Name, proposal))?.Name ?? proposal;
        }
        var parentPin = p.Parent;
        var related = organize ? Selected(contribution.RelatedSnapshot) : null;
        if (organize && !heads.Any(h => h.Name.Equals(target, StringComparison.OrdinalIgnoreCase)) &&
            Selected(contribution.InheritSnapshot) is not null)
            parentPin = contribution.InheritSnapshot;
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
                lesson.Supersedes, lesson.Contradicts, p.Code, claim?.Action);
            var record = new KnowledgeItem(lesson.Kind, lesson.Text, contribution.Provenance,
                lesson.Constraints ?? contribution.Limitations, sources, claim is null ? null :
                    [claim with { SourceIndexes = Enumerable.Range(0, sources.Length).ToArray(), Topic = topic }], Record: metadata);
            if (!groups.TryGetValue(topic, out var list)) groups.Add(topic, list = []);
            if (claim is not null || !list.Any(x => x.Text == record.Text && x.Kind == record.Kind && x.Constraints == record.Constraints &&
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
            var topics = contribution.Findings.Where(c => c.Action == "add" && ExpertiseRouter.IsName(c.Topic))
                .GroupBy(c => c.Topic!.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(c => c.Text).Distinct().Count(), StringComparer.OrdinalIgnoreCase);
            foreach (var claim in contribution.Findings)
            {
                if (claim.Action == "unchanged") continue;
                var kind = claim.Kind switch
                {
                    "decision" or "recommendation" => "recommendation",
                    "failure" or "risk" => "risk",
                    "procedure" or "hypothesis" or "limitation" => claim.Kind,
                    _ => "interpretation"
                };
                var subject = target;
                if (organize && claim.Action == "add" && claim.Topic?.Trim() is { } topic && topics.TryGetValue(topic, out var count))
                {
                    var selected = heads.FirstOrDefault(h => Key(h.Name) == Key(topic));
                    if ((selected is null ? count >= 2 && topics.Count > 1 : p.Basis.Contains(selected.SnapshotId)) &&
                        ExpertiseRouter.Terms(topic).Intersect(ExpertiseRouter.Terms(claim.Text)).Any())
                        subject = selected?.Name ?? topic;
                }
                if (subject is not null) Add(subject, new(claim.Text, kind), claim with { Kind = kind });
            }
        }

        List<Delta> deltas = [];
        foreach (var (name, proposals) in groups)
        {
            var items = proposals;
            var existing = heads.FirstOrDefault(h => Key(h.Name) == Key(name));
            var main = target is not null && Key(target) == Key(name);
            var parent = main ? parentPin : null;
            if (!report)
                items = Consolidate(run, existing, items);
            else if (existing is not null)
            {
                var recent = store.Lineage(existing.SnapshotId, p.Readable).Take(64)
                    .SelectMany(x => x.Snapshot.Artifacts).Select(a => store.Artifact(a, p.Readable)).ToArray();
                items.RemoveAll(i => i.Record?.Supersedes is null && i.Record?.Contradicts is null && recent.Any(a =>
                    a.Actor == run.Actor && a.Item.Kind == i.Kind && a.Item.Text == i.Text && a.Item.Constraints == i.Constraints &&
                    a.Item.Provenance == i.Provenance && a.Item.Record?.Code == i.Record?.Code && a.Item.Sources.SequenceEqual(i.Sources)));
            }
            if (items.Count > 0)
                deltas.Add(new(name, main ? p.TargetId ?? existing?.SpecialistId : existing?.SpecialistId,
                    parent is null ? [] : [parent], name, DefaultInstructions, [.. items], contribution.Kind, p.Basis,
                    main && related?.SpecialistId != existing?.SpecialistId ? related?.SpecialistId : null,
                    main && p.Parent is not null));
        }
        return [.. deltas];
    }
}
