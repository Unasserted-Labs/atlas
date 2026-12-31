using System.Text;
using Atlas.Search;
using static Atlas.Portable.Store;

namespace Atlas.Portable;

public sealed class Query(string root)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly GitHistory history = new(root);

    public string History(string id) => history.History(id);

    public PortableCatalog Catalog(string? at = null) => at == null
        ? new Store(root).Catalog()
        : history.ReadCatalogAt(history.Resolve(at));

    public IReadOnlyList<Lesson> All(string? at = null) => Catalog(at).Lessons;
    public IReadOnlyList<Specialist> Specialists(string? at = null) => Catalog(at).Specialists;
    public IReadOnlyList<Dependency> Dependencies(string? at = null) => Catalog(at).Dependencies;

    public IReadOnlyList<Lesson> Search(string term, string? at = null) => Search(Catalog(at), term);

    private static IReadOnlyList<Lesson> Search(PortableCatalog catalog, string term)
    {
        var ranked = Rank(catalog, term);
        if (string.IsNullOrWhiteSpace(term)) return ranked;
        // Keep both the original evidence and its latest correction discoverable.
        var replacements = Replacements(catalog.Lessons);
        var matches = new List<Lesson>();
        var visited = new HashSet<string>();
        foreach (var hit in ranked)
        {
            var chain = new Stack<Lesson>();
            for (Lesson? row = hit; row != null && visited.Add(row.Id); row = replacements.GetValueOrDefault(row.Id))
                chain.Push(row);
            matches.AddRange(chain);
        }
        return matches;
    }

    // Raw inspection includes old evidence, questions and hypotheses. Only Context is a recommendation.
    public (IReadOnlyList<Lesson> Records, IReadOnlyList<Finding> Findings) Inspect(string term, string? at = null,
        IReadOnlyDictionary<string, string>? facts = null, string? specialist = null)
    {
        var known = Facts(facts);
        var catalog = Applicable(Catalog(at), known, out var warnings);
        var rows = Filter(catalog, Search(catalog, term), specialist);
        return (rows, [.. warnings, .. Check(catalog.Lessons, known)]);
    }

    private static IReadOnlyList<Lesson> Filter(PortableCatalog catalog, IReadOnlyList<Lesson> rows, string? specialist)
    {
        if (specialist == null) return rows;
        var topic = catalog.Specialists.FirstOrDefault(t => t.Id == specialist);
        if (topic == null)
        {
            var matches = catalog.Specialists.Where(t => Names.Equals(t.Name, specialist) ||
                t.Aliases.Contains(specialist, Names)).Take(2).ToArray();
            if (matches.Length != 1) throw new InvalidDataException("Unknown or ambiguous specialist. Specify its ID.");
            topic = matches[0];
        }
        return rows.Where(l => l.Specialists?.Contains(topic.Id) == true).ToArray();
    }

    private static IReadOnlyList<Lesson> Rank(PortableCatalog catalog, string term)
    {
        var records = catalog.Lessons.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        if (string.IsNullOrWhiteSpace(term)) return records;
        var words = KeywordIndex.Terms(term);
        if (words.Length == 0) return [];
        var topics = catalog.Specialists.ToDictionary(s => s.Id, s =>
            $"{s.Name} {s.Description} {string.Join(' ', s.Aliases)} {string.Join(' ', s.Paths)}");
        string Metadata(Lesson l) => $"{l.Id} {l.Title} {l.Scope} {l.Kind} {l.Key} {l.Choice} {l.Path} " +
            string.Join(' ', (l.Specialists ?? []).Select(id => topics.GetValueOrDefault(id)));
        var index = new KeywordIndex(records.ToDictionary(x => x.Id, x =>
                $"{x.Body} {x.Evidence} {x.Limitations} {x.Check} {x.AppliesWhen} {string.Join(' ', x.Sources ?? [])}"),
            records.ToDictionary(x => x.Id, Metadata));
        double Score(Lesson x)
        {
            var (body, topic) = index.Score(x.Id, x.Id, words);
            var path = x.Path != null && words.Contains(x.Path, Names);
            return body + 2 * topic + (path ? 10 : 0);
        }
        return records.Select(x => (Record: x, Score: Score(x))).Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).Select(x => x.Record).ToArray();
    }

    public string Context(string task, int budget, string? at = null, IReadOnlyDictionary<string, string>? facts = null,
        string? specialist = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        return Context(Catalog(at), task, budget, Facts(facts), specialist);
    }

    private static Dictionary<string, string> Facts(IReadOnlyDictionary<string, string>? input)
    {
        var facts = new Dictionary<string, string>(Names);
        if (input == null) return facts;
        if (input.Count > 64) throw new InvalidDataException("Supply up to 64 facts.");
        foreach (var (key, value) in input)
        {
            ValidateFact(key, value);
            if (!facts.TryAdd(key, value)) throw new InvalidDataException("Specify each fact only once.");
        }
        return facts;
    }

    // An explicit fact about the consumer wins over a previously copied target.
    // Drop the entire incompatible copy before ranking, following corrections or
    // checking conflicts. Its specialist ID remains valid for a scoped warning.
    private static PortableCatalog Applicable(PortableCatalog catalog, Dictionary<string, string> facts,
        out List<Finding> warnings)
    {
        warnings = [];
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pin in catalog.Dependencies)
        {
            if (pin.Target == null) continue;
            var key = pin.Alias + ".version";
            if (facts.TryAdd(key, pin.Target) || facts[key] == pin.Target) continue;
            excluded.Add(pin.Alias);
            warnings.Add(new(pin.Alias, "target-mismatch",
                $"Pinned for {pin.Target}. Check {key} and refresh the copy before use."));
        }
        if (excluded.Count == 0) return catalog;
        bool Compatible(Lesson row)
        {
            var separator = row.Id.IndexOf('@');
            return separator < 0 || !excluded.Contains(row.Id[..separator]);
        }
        return catalog with { Lessons = catalog.Lessons.Where(Compatible).ToArray() };
    }

    // A failed condition excludes the rule even if another fact is missing.
    private static bool Possible(Lesson lesson, Dictionary<string, string> facts) =>
        lesson.When == null || lesson.When.All(condition => !facts.TryGetValue(condition.Key, out var value)
            || condition.Value.Contains(value, FactValues(condition.Key)));

    private static IEnumerable<string> Missing(Lesson lesson, Dictionary<string, string> facts) =>
        lesson.When?.Keys.Where(k => !facts.ContainsKey(k)) ?? [];

    private static Dictionary<string, Lesson> Replacements(IEnumerable<Lesson> rows) =>
        rows.Where(r => r.Supersedes != null).ToDictionary(r => r.Supersedes!);

    private static string Context(PortableCatalog catalog, string task, int budget,
        Dictionary<string, string> facts, string? specialist)
    {
        catalog = Applicable(catalog, facts, out var warnings);
        var rows = catalog.Lessons;
        var replacements = Replacements(rows);
        Lesson Follow(Lesson record)
        {
            while (replacements.TryGetValue(record.Id, out var next)) record = next;
            return record;
        }
        // A predecessor can supply the search words, never the answer. Apply
        // conditions and scope to the final correction, including shared links.
        var hits = Rank(catalog, task).Select(Follow).Where(IsGuidance)
            .Where(x => Possible(x, facts)).DistinctBy(x => x.Id).ToArray();
        var ranked = Filter(catalog, hits, specialist);
        if (ranked.Count == 0 && warnings.Count == 0) return "";
        var issues = Inspect(rows, ranked, facts).ToLookup(x => x.Id);
        var result = new StringBuilder();
        bool Append(string line)
        {
            var cost = Utf8.GetByteCount(line) + 1;
            if (cost > budget) return false;
            result.Append(line).Append('\n');
            budget -= cost;
            return true;
        }

        foreach (var warning in warnings)
            if (!Append($"! {warning.Code} [{warning.Id}] {warning.Detail}"))
                Append($"! {warning.Code} [{warning.Id}]");

        static string Flatten(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        foreach (var record in ranked)
        {
            var findings = issues[record.Id].ToArray();
            foreach (var issue in findings)
            {
                var warning = $"! {issue.Code} [{issue.Id}]";
                if (!Append($"{warning} {issue.Detail}")) Append(warning);
            }
            if (findings.Any(x => x.Code is "conflict" or "needs-facts")) continue;
            var path = record.Path == null ? "" : $" ({record.Path})";
            var choice = record.Key == null ? "" : $" {record.Key}={record.Choice}.";
            var body = Flatten(record.Body);
            var qualifications = (record.AppliesWhen == null ? "" : $" Applies when {Flatten(record.AppliesWhen)}.") +
                (record.Limitations == null ? "" : $" Limits: {Flatten(record.Limitations)}.") +
                (record.Check == null ? "" : $" Check: {Flatten(record.Check)}.") +
                (record.When == null ? "" : $" Given {string.Join(", ", record.When.Keys.Select(k => $"{k}={facts[k]}"))}.");
            var lead = $"[{record.Id}] {record.Scope} | {record.Title}{choice}";
            if (!Append($"{lead} — {body}{qualifications} | {Flatten(record.Evidence)}{path}"))
                Append($"[{record.Id}] {record.Scope}{choice} — {body}{qualifications}{path}");
        }
        return result.ToString();
    }

    public IReadOnlyList<Finding> Verify(string? at = null) => Check(Catalog(at).Lessons, null);

    internal static IReadOnlyList<Finding> Check(IReadOnlyList<Lesson> rows, Dictionary<string, string>? facts) =>
        Inspect(rows, null, facts).OrderBy(x => x.Id, StringComparer.Ordinal)
            .ThenBy(x => x.Code, StringComparer.Ordinal).ToArray();

    // Older hosts stamped the current checkout on lessons imported from conversations.
    // That timestamp-like provenance alone makes no claim about a file or commit.
    private static bool HasSource(Lesson x) => x.Path != null || x.Revision != null &&
        !(x.Created != null && x.Author is "owner" or "agent" && x.Origin is "desktop" or "mcp" or "migration");

    // Verification without facts checks possible overlap, without
    // labeling an otherwise valid conditional rule as broken.
    private static bool Overlap(Lesson a, Lesson b) => a.When == null || b.When == null ||
        !a.When.Any(x => b.When.Any(y => Names.Equals(x.Key, y.Key) &&
            !x.Value.Intersect(y.Value, FactValues(x.Key)).Any()));

    private static IEnumerable<Finding> Inspect(IReadOnlyList<Lesson> rows, IReadOnlyList<Lesson>? selected,
        Dictionary<string, string>? facts)
    {
        static (string, string?) Decision(Lesson l) => (l.Scope.ToUpperInvariant(), l.Key?.ToUpperInvariant());
        var replacements = Replacements(rows);
        var all = rows.Where(x => IsGuidance(x) && !replacements.ContainsKey(x.Id) &&
            (facts == null || Possible(x, facts))).ToArray();
        selected ??= all;
        var decisions = all.Where(x => x.Key != null).ToLookup(Decision);
        var duplicates = all.ToLookup(x => (x.Scope, x.Body));
        foreach (var record in selected)
        {
            var peers = decisions[Decision(record)];
            var alternatives = peers.Where(x => !Names.Equals(x.Choice, record.Choice) &&
                (facts != null || Overlap(record, x))).ToArray();
            var conflict = alternatives.FirstOrDefault(x => facts == null ||
                !Missing(x, facts).Any() && !Missing(record, facts).Any());
            if (conflict != null)
                yield return new(record.Id, "conflict", $"Review [{conflict.Id}] before use.");
            else if (facts != null)
            {
                var missing = alternatives.Prepend(record).SelectMany(x => Missing(x, facts))
                    .Distinct(Names).Order(Names).ToArray();
                if (missing.Length > 0)
                    yield return new(record.Id, "needs-facts", $"Establish {string.Join(", ", missing)} before use.");
            }
            var duplicate = duplicates[(record.Scope, record.Body)].Concat(peers.Where(x => Names.Equals(x.Choice, record.Choice)))
                .FirstOrDefault(x => x.Id != record.Id && Overlap(x, record));
            if (duplicate != null)
                yield return new(record.Id, "duplicate", $"Check overlap with [{duplicate.Id}].");
        }

        // Lesson source labels are data. Never resolve them against the working directory.
        foreach (var lesson in selected.Where(HasSource))
            yield return new(lesson.Id, "unverified-source", lesson.Id.Contains('#')
                ? "Check the evidence in the publisher's checkout."
                : "Check the evidence at the cited source.");
    }
}
