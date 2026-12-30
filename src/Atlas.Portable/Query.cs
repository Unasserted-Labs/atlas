using System.Text;
using Atlas.Search;

namespace Atlas.Portable;

public sealed class Query(string root, IHistoryAdapter? history = null, ISourceAdapter? sources = null)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly Func<string, string, int, int, bool>? ignorePart =
        sources is ISearchAdapter search ? search.IgnorePart : null;

    private readonly IHistoryAdapter HistoryProvider = history ?? new GitHistory(root);

    public string History(string id)
    {
        Store.ValidateId(id);
        return HistoryProvider.History(id);
    }

    private IReadOnlyList<Lesson> Read(string? revision) =>
        revision == null ? new Store(root).ReadAll() : HistoryProvider.ReadAt(revision);

    public IReadOnlyList<Lesson> All(string? at = null) => Read(at == null ? null : HistoryProvider.Resolve(at));

    public IReadOnlyList<Lesson> Search(string term, string? at = null) => Rank(All(at), term);

    // Inspect an entire snapshot once. A caller can page or filter the ranked
    // matches without hiding conflicting guidance outside the displayed page.
    public (IReadOnlyList<Lesson> Records, IReadOnlyList<Finding> Findings) Inspect(string term, string? at = null)
    {
        var revision = at == null ? null : HistoryProvider.Resolve(at);
        var rows = Read(revision);
        return (Rank(rows, term), Check(rows, revision, verifyDrafts: false));
    }

    private IReadOnlyList<Lesson> Rank(IEnumerable<Lesson> source, string term)
    {
        var records = source.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        if (string.IsNullOrWhiteSpace(term)) return records;
        var words = KeywordIndex.Terms(term, ignorePart);
        if (words.Length == 0) return [];
        var index = new KeywordIndex(
            records.ToDictionary(x => x.Id, x => $"{x.Body} {x.Evidence}"),
            records.ToDictionary(x => x.Id, x => $"{x.Id} {x.Title} {x.Scope} {x.Kind} {x.Key} {x.Choice} {x.Path}"), ignorePart);

        double Score(Lesson x)
        {
            var (body, topic) = index.Score(x.Id, x.Id, words);
            var path = x.Path != null && words.Contains(x.Path, StringComparer.OrdinalIgnoreCase);
            return body + 2 * topic + (path ? 10 : 0);
        }

        return records.Select(x => (Record: x, Score: Score(x))).Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).Select(x => x.Record).ToArray();
    }

    // Rank drafts separately. Never mix unreviewed text into authoritative context.
    public (bool Bootstrap, string Context, string[] Drafts) Start(string task)
    {
        var rows = Read(null);
        var drafts = Rank(rows, task).Where(x => x.Status == "proposed").Take(5).Select(x => x.Id).ToArray();
        return (rows.Count == 0, Context(rows, task, 4096, null), drafts);
    }

    public string Context(string task, int budget, string? at = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        var revision = at == null ? null : HistoryProvider.Resolve(at);
        return Context(Read(revision), task, budget, revision);
    }

    private string Context(IReadOnlyList<Lesson> rows, string task, int budget, string? revision)
    {
        var accepted = rows.Where(x => x.Status == "accepted").ToArray();
        var ranked = Rank(accepted, task);
        if (ranked.Count == 0) return "";
        // Check competing choices against the entire accepted set even when the
        // task only names one side. Never truncate advice or its qualifications.
        var issues = Inspect(rows, ranked, revision).ToLookup(x => x.Id);
        var result = new StringBuilder();
        bool Append(string line)
        {
            var cost = Utf8.GetByteCount(line) + 1;
            if (cost > budget) return false;
            result.Append(line).Append('\n');
            budget -= cost;
            return true;
        }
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
            var body = string.Join(' ', record.Body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var lead = $"[{record.Id}] {record.Scope} | {record.Title}{choice}";
            if (!Append($"{lead} — {body} | {record.Evidence}{path}"))
                Append($"[{record.Id}] {record.Scope}{choice} — {body}{path}");
        }
        return result.ToString();
    }

    public IReadOnlyList<Finding> Audit(string? at = null) => Check(at, verifyDrafts: false);

    // Validate hand-written draft links before review. A draft finding must never
    // change the accepted-only reconciliation set or silently promote a proposal.
    public IReadOnlyList<Finding> Verify(string? at = null) => Check(at, verifyDrafts: true);

    private IReadOnlyList<Finding> Check(string? at, bool verifyDrafts)
    {
        var revision = at == null ? null : HistoryProvider.Resolve(at);
        return Check(Read(revision), revision, verifyDrafts);
    }

    private IReadOnlyList<Finding> Check(IReadOnlyList<Lesson> rows, string? revision, bool verifyDrafts)
    {
        var accepted = rows.Where(x => x.Status == "accepted").ToArray();
        var findings = Inspect(rows, accepted, revision);
        if (verifyDrafts && sources != null)
        {
            var drafts = rows.Where(x => x.Status == "proposed" && (x.Path != null || x.Revision != null)).ToArray();
            if (drafts.Length > 0) findings = findings.Concat(sources.CheckSources(drafts, revision));
        }
        return findings.OrderBy(x => x.Id, StringComparer.Ordinal)
            .ThenBy(x => x.Code, StringComparer.Ordinal).ToArray();
    }

    private IEnumerable<Finding> Inspect(IReadOnlyList<Lesson> rows, IReadOnlyList<Lesson> selected, string? revision)
    {
        var all = rows.Where(x => x.Status == "accepted").ToArray();
        var drafts = rows.Where(x => x.Status == "proposed" && x.Key != null).ToLookup(x => (x.Scope, x.Key));
        var decisions = all.Where(x => x.Key != null).ToLookup(x => (x.Scope, x.Key));
        var duplicates = all.ToLookup(x => (x.Scope, x.Body));
        foreach (var record in selected)
        {
            var change = drafts[(record.Scope, record.Key)].FirstOrDefault(x => x.Choice != record.Choice);
            if (change != null)
                yield return new(record.Id, "pending-change", $"Review proposed alternative [{change.Id}] before use.");
            var peers = decisions[(record.Scope, record.Key)];
            var conflict = peers.FirstOrDefault(x => x.Choice != record.Choice);
            if (conflict != null)
                yield return new(record.Id, "conflict", $"Review {record.Scope} / {record.Key} with [{conflict.Id}] before use.");
            var duplicate = duplicates[(record.Scope, record.Body)].Concat(peers.Where(x => x.Choice == record.Choice))
                .FirstOrDefault(x => x.Id != record.Id);
            if (duplicate != null)
                yield return new(record.Id, "duplicate", $"Check overlap with [{duplicate.Id}].");
        }
        var linked = selected.Where(x => x.Path != null || x.Revision != null).ToArray();
        if (linked.Length == 0) yield break;
        if (sources == null)
        {
            foreach (var lesson in linked)
                yield return new(lesson.Id, "unverified-source", "Select a source adapter to check the evidence.");
            yield break;
        }
        foreach (var finding in sources.CheckSources(linked, revision)) yield return finding;
    }
}
