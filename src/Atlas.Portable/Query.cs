using System.Text;
using Atlas.Search;
using static Atlas.Portable.Store;

namespace Atlas.Portable;

public sealed class Query(string root, IHistoryAdapter? history = null, ISourceAdapter? sources = null)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly Func<string, string, int, int, bool>? ignorePart =
        sources is ISearchAdapter search ? search.IgnorePart : null;

    private readonly IHistoryAdapter HistoryProvider = history ?? new GitHistory(root);

    public string History(string id)
    {
        ValidateId(id);
        return HistoryProvider.History(id);
    }

    private PortableCatalog Read(string? revision) => revision == null ? new Store(root).Catalog()
        : HistoryProvider is GitHistory git ? git.ReadCatalogAt(revision)
        : new(HistoryProvider.ReadAt(revision), [], []);

    public PortableCatalog Catalog(string? at = null) => Read(at == null ? null : HistoryProvider.Resolve(at));

    public IReadOnlyList<Lesson> All(string? at = null) => Catalog(at).Lessons;
    public IReadOnlyList<Specialist> Specialists(string? at = null) => Catalog(at).Specialists;
    public IReadOnlyList<Dependency> Dependencies(string? at = null) => Catalog(at).Dependencies;

    public IReadOnlyList<Lesson> Search(string term, string? at = null) => Search(Catalog(at), term);

    private IReadOnlyList<Lesson> Search(PortableCatalog catalog, string term)
    {
        var ranked = Rank(catalog, term);
        if (string.IsNullOrWhiteSpace(term)) return ranked;
        // Keep both the original evidence and its latest correction discoverable.
        var replacements = Replacements(catalog.Lessons, proposals: true);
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

    // Raw inspection may show historical records and drafts. Only Context is a recommendation.
    public (IReadOnlyList<Lesson> Records, IReadOnlyList<Finding> Findings) Inspect(string term, string? at = null,
        IReadOnlyDictionary<string, string>? facts = null, string? specialist = null)
    {
        var revision = at == null ? null : HistoryProvider.Resolve(at);
        var catalog = Read(revision);
        var rows = Filter(catalog, Search(catalog, term), specialist);
        return (rows, Check(catalog.Lessons, revision, verifyDrafts: false, Facts(facts)));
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

    private IReadOnlyList<Lesson> Rank(PortableCatalog catalog, string term)
    {
        var records = catalog.Lessons.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        if (string.IsNullOrWhiteSpace(term)) return records;
        var words = KeywordIndex.Terms(term, ignorePart);
        if (words.Length == 0) return [];
        var topics = catalog.Specialists.ToDictionary(s => s.Id, s =>
            $"{s.Name} {s.Description} {string.Join(' ', s.Aliases)} {string.Join(' ', s.Paths)}");
        string Metadata(Lesson l) => $"{l.Id} {l.Title} {l.Scope} {l.Kind} {l.Key} {l.Choice} {l.Path} " +
            string.Join(' ', (l.Specialists ?? []).Select(id => topics.GetValueOrDefault(id)));
        var index = new KeywordIndex(records.ToDictionary(x => x.Id, x =>
                $"{x.Body} {x.Evidence} {x.Limitations} {x.Check} {x.AppliesWhen} {string.Join(' ', x.Sources ?? [])}"),
            records.ToDictionary(x => x.Id, Metadata), ignorePart);
        double Score(Lesson x)
        {
            var (body, topic) = index.Score(x.Id, x.Id, words);
            var path = x.Path != null && words.Contains(x.Path, Names);
            return body + 2 * topic + (path ? 10 : 0);
        }
        return records.Select(x => (Record: x, Score: Score(x))).Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).Select(x => x.Record).ToArray();
    }

    public (bool Bootstrap, string Context, string[] Drafts) Start(string task, IReadOnlyDictionary<string, string>? facts = null)
    {
        var catalog = Read(null);
        var drafts = Search(catalog, task).Where(x => x.Status == "proposed").Take(5).Select(x => x.Id).ToArray();
        return (catalog.Lessons.Count == 0, Context(catalog, task, 4096, null, Facts(facts), null), drafts);
    }

    public string Context(string task, int budget, string? at = null, IReadOnlyDictionary<string, string>? facts = null,
        string? specialist = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        var revision = at == null ? null : HistoryProvider.Resolve(at);
        return Context(Read(revision), task, budget, revision, Facts(facts), specialist);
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

    // A failed condition excludes the rule even if another fact is missing.
    private static bool Possible(Lesson lesson, Dictionary<string, string> facts) =>
        lesson.When == null || lesson.When.All(condition => !facts.TryGetValue(condition.Key, out var value)
            || condition.Value.Contains(value, Names));

    private static IEnumerable<string> Missing(Lesson lesson, Dictionary<string, string> facts) =>
        lesson.When?.Keys.Where(k => !facts.ContainsKey(k)) ?? [];

    private static Dictionary<string, Lesson> Replacements(IEnumerable<Lesson> rows, bool proposals = false) =>
        rows.Where(r => r.Supersedes != null && (r.Status is "accepted" or "superseded" or "challenged" or "archived" ||
            proposals && r.Status == "proposed"))
            .GroupBy(r => r.Supersedes!)
            .ToDictionary(g => g.Key, g => g.OrderBy(r => r.Status == "archived").First());

    private string Context(PortableCatalog catalog, string task, int budget, string? revision,
        Dictionary<string, string> facts, string? specialist)
    {
        var rows = catalog.Lessons;
        var replacements = Replacements(rows);
        Lesson Follow(Lesson record)
        {
            while (replacements.TryGetValue(record.Id, out var next)) record = next;
            return record;
        }
        // A predecessor can supply the search words, never the answer. Apply
        // conditions and scope to the final correction, including shared links.
        var candidates = catalog with { Lessons = rows.Where(x => x.Status is "accepted" or "superseded").ToArray() };
        var hits = Rank(candidates, task).Select(Follow)
            .Where(x => x.Status == "accepted" && Possible(x, facts)).DistinctBy(x => x.Id).ToArray();
        var ranked = Filter(catalog, hits, specialist);
        if (ranked.Count == 0) return "";
        var issues = Inspect(rows, ranked, revision, facts).ToLookup(x => x.Id);
        var result = new StringBuilder();
        bool Append(string line)
        {
            var cost = Utf8.GetByteCount(line) + 1;
            if (cost > budget) return false;
            result.Append(line).Append('\n');
            budget -= cost;
            return true;
        }

        static string Flatten(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        foreach (var record in ranked)
        {
            var findings = issues[record.Id].ToArray();
            foreach (var issue in findings)
            {
                var warning = $"! {issue.Code} [{issue.Id}]";
                if (!Append($"{warning} {issue.Detail}")) Append(warning);
            }
            if (findings.Any(x => x.Code != "duplicate")) continue;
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

    public IReadOnlyList<Finding> Audit(string? at = null) => Check(at, verifyDrafts: false);
    public IReadOnlyList<Finding> Verify(string? at = null) => Check(at, verifyDrafts: true);

    private IReadOnlyList<Finding> Check(string? at, bool verifyDrafts)
    {
        var revision = at == null ? null : HistoryProvider.Resolve(at);
        return Check(Read(revision).Lessons, revision, verifyDrafts, null);
    }

    private IReadOnlyList<Finding> Check(IReadOnlyList<Lesson> rows, string? revision, bool verifyDrafts,
        Dictionary<string, string>? facts)
    {
        var replacements = Replacements(rows);
        var accepted = rows.Where(x => x.Status == "accepted" && !replacements.ContainsKey(x.Id) &&
            (facts == null || Possible(x, facts))).ToArray();
        var findings = Inspect(rows, accepted, revision, facts);
        if (verifyDrafts && sources != null)
        {
            var drafts = rows.Where(x => x.Status == "proposed" && HasSource(x)).ToArray();
            if (drafts.Length > 0) findings = findings.Concat(sources.CheckSources(drafts, revision));
        }
        return findings.OrderBy(x => x.Id, StringComparer.Ordinal)
            .ThenBy(x => x.Code, StringComparer.Ordinal).ToArray();
    }

    // Desktop captures the current checkout even for a lesson based on a conversation.
    // That timestamp-like provenance alone makes no claim about a file or commit.
    private static bool HasSource(Lesson x) => x.Path != null || x.Revision != null &&
        !(x.Created != null && x.Author is "owner" or "agent" && x.Origin is "desktop" or "mcp" or "migration");

    // An audit with no fact environment checks possible overlap, without
    // labeling an otherwise valid conditional rule as broken.
    private static bool Overlap(Lesson a, Lesson b) => a.When == null || b.When == null ||
        !a.When.Any(x => b.When.Any(y => Names.Equals(x.Key, y.Key) && !x.Value.Intersect(y.Value, Names).Any()));

    private IEnumerable<Finding> Inspect(IReadOnlyList<Lesson> rows, IReadOnlyList<Lesson> selected, string? revision,
        Dictionary<string, string>? facts)
    {
        static (string, string?) Decision(Lesson l) => (l.Scope.ToUpperInvariant(), l.Key?.ToUpperInvariant());
        var replacements = Replacements(rows);
        var all = rows.Where(x => x.Status == "accepted" && !replacements.ContainsKey(x.Id) &&
            (facts == null || Possible(x, facts))).ToArray();
        var proposals = rows.Where(x => x.Status == "proposed").ToArray();
        var drafts = proposals.Where(x => x.Key != null).ToLookup(Decision);
        var corrections = proposals.Where(x => x.Supersedes != null).ToLookup(x => x.Supersedes!);
        var decisions = all.Where(x => x.Key != null).ToLookup(Decision);
        var duplicates = all.ToLookup(x => (x.Scope, x.Body));
        foreach (var record in selected)
        {
            var decision = Decision(record);
            var change = corrections[record.Id].FirstOrDefault() ?? drafts[decision].FirstOrDefault(x =>
                !Names.Equals(x.Choice, record.Choice) && (facts == null ? Overlap(x, record) : Possible(x, facts)));
            if (change != null)
                yield return new(record.Id, "pending-change", $"Review proposed alternative [{change.Id}] before use.");
            var peers = decisions[decision];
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

        // Never resolve another store's source names against this checkout.
        var linked = selected.Where(HasSource).ToArray();
        var local = new List<Lesson>();
        foreach (var lesson in linked)
        {
            if (lesson.Id.Contains('#'))
                yield return new(lesson.Id, "unverified-source", "Check the evidence in the publisher's checkout.");
            else if (sources == null)
                yield return new(lesson.Id, "unverified-source", "Select a source adapter to check the evidence.");
            else local.Add(lesson);
        }
        if (local.Count != 0)
            foreach (var finding in sources!.CheckSources(local, revision)) yield return finding;
    }
}
